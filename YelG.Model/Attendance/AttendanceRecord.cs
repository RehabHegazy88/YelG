using YelG.Model.Auth;
using YelG.Model.Basic;
using YelG.Model.Enums;
using YelG.Model.Evaluations;

namespace YelG.Model.Attendance
{
    /// <summary>Where the phone was when the employee pressed the button, as the browser reported it.</summary>
    /// <param name="AccuracyMeters">Radius the browser is confident about; large values mean a rough position.</param>
    public readonly record struct GeoPoint(double Latitude, double Longitude, double? AccuracyMeters)
    {
        public bool IsValid =>
            Latitude is >= -90 and <= 90 && Longitude is >= -180 and <= 180
            && !(Latitude == 0 && Longitude == 0)
            && AccuracyMeters is null or >= 0;
    }

    /// <summary>
    /// One period of work of one employee: a check-in, where they work (office, a client company, another
    /// destination, home) and the check-out. An employee can have several periods in a day, one open at a time.
    /// The times are the server's; <see cref="WorkDay"/> is the Cairo calendar day of the check-in.
    /// </summary>
    public class AttendanceRecord : MainBaseEntity<User>
    {
        public const int MaxPlaceName = 150;
        public const int MaxNote = 500;
        public const int MaxReason = 300;

        private AttendanceRecord()
        {
        }

        public long UserId { get; private set; }
        public User User { get; private set; } = null!;

        public DateOnly WorkDay { get; private set; }

        public WorkPlaceKind Place { get; private set; }

        /// <summary>The client company of an assignment; null for the other kinds.</summary>
        public long? CompanyId { get; private set; }
        public Company? Company { get; private set; }

        /// <summary>The destination's name for <see cref="WorkPlaceKind.OtherDestination"/>; empty otherwise.</summary>
        public string PlaceName { get; private set; } = string.Empty;

        public DateTimeOffset CheckInAt { get; private set; }
        public double? CheckInLatitude { get; private set; }
        public double? CheckInLongitude { get; private set; }
        public double? CheckInAccuracy { get; private set; }

        public DateTimeOffset? CheckOutAt { get; private set; }
        public double? CheckOutLatitude { get; private set; }
        public double? CheckOutLongitude { get; private set; }
        public double? CheckOutAccuracy { get; private set; }

        /// <summary>Set when an Admin changed the times by hand, with the reason they gave.</summary>
        public long? CorrectedById { get; private set; }
        public DateTimeOffset? CorrectedAt { get; private set; }
        public string? CorrectionReason { get; private set; }

        public bool IsCorrected => CorrectedAt is not null;

        public TimeSpan? Duration => CheckOutAt - CheckInAt;

        public GeoPoint? CheckInLocation => Point(CheckInLatitude, CheckInLongitude, CheckInAccuracy);
        public GeoPoint? CheckOutLocation => Point(CheckOutLatitude, CheckOutLongitude, CheckOutAccuracy);

        /// <param name="workDay">The Cairo calendar day of <paramref name="now"/>.</param>
        /// <param name="companyId">Required for <see cref="WorkPlaceKind.ClientCompany"/>, ignored otherwise.</param>
        /// <param name="placeName">Required for <see cref="WorkPlaceKind.OtherDestination"/>, ignored otherwise.</param>
        public static AttendanceRecord CheckIn(long userId, DateOnly workDay, DateTimeOffset now, GeoPoint location,
            WorkPlaceKind place, long? companyId, string? placeName, string? note)
        {
            if (!Enum.IsDefined(place))
                throw new InvalidOperationException("اختاري جهة العمل.");
            if (!location.IsValid)
                throw new InvalidOperationException("تعذر قراءة موقعك. فعّلي خدمة الموقع ثم حاولي مرة أخرى.");
            if (place == WorkPlaceKind.ClientCompany && companyId is null)
                throw new InvalidOperationException("اختاري الشركة التي تتم المأمورية عندها.");

            var name = place == WorkPlaceKind.OtherDestination ? (placeName ?? string.Empty).Trim() : string.Empty;
            if (place == WorkPlaceKind.OtherDestination && name.Length < 2)
                throw new InvalidOperationException("اكتبي اسم جهة المأمورية.");

            return new AttendanceRecord
            {
                UserId = userId,
                WorkDay = workDay,
                Place = place,
                CompanyId = place == WorkPlaceKind.ClientCompany ? companyId : null,
                PlaceName = Cut(name, MaxPlaceName),
                CheckInAt = now,
                CheckInLatitude = location.Latitude,
                CheckInLongitude = location.Longitude,
                CheckInAccuracy = location.AccuracyMeters,
                Notes = Cut((note ?? string.Empty).Trim(), MaxNote)
            };
        }

        /// <summary>Open today, closed, or left open on an earlier day (incomplete).</summary>
        public AttendanceState StateOn(DateOnly today) =>
            CheckOutAt is not null ? AttendanceState.Closed
            : WorkDay == today ? AttendanceState.Open
            : AttendanceState.Incomplete;

        /// <param name="today">The Cairo calendar day of <paramref name="now"/>.</param>
        public void CheckOut(DateOnly today, DateTimeOffset now, GeoPoint location)
        {
            switch (StateOn(today))
            {
                case AttendanceState.Closed:
                    throw new InvalidOperationException("تم تسجيل الانصراف لهذه الفترة من قبل.");
                case AttendanceState.Incomplete:
                    throw new InvalidOperationException("انتهى يوم هذا الحضور دون انصراف. اطلبي من الـAdmin تصحيحه.");
            }
            if (!location.IsValid)
                throw new InvalidOperationException("تعذر قراءة موقعك. فعّلي خدمة الموقع ثم حاولي مرة أخرى.");

            CheckOutAt = now < CheckInAt ? CheckInAt : now;
            CheckOutLatitude = location.Latitude;
            CheckOutLongitude = location.Longitude;
            CheckOutAccuracy = location.AccuracyMeters;
        }

        /// <summary>
        /// An Admin sets the times by hand (a forgotten check-out, a wrong press). The recorded positions stay
        /// as they were; a check-out added here has none.
        /// </summary>
        /// <param name="workDay">The Cairo calendar day of <paramref name="checkInAt"/>.</param>
        public void Correct(long adminId, DateTimeOffset now, DateOnly workDay, DateTimeOffset checkInAt, DateTimeOffset? checkOutAt,
            string? reason)
        {
            var why = (reason ?? string.Empty).Trim();
            if (why.Length < 3)
                throw new InvalidOperationException("اكتبي سبب التصحيح.");
            if (checkInAt > now || checkOutAt > now)
                throw new InvalidOperationException("لا يمكن تسجيل وقت في المستقبل.");
            if (checkOutAt is { } checkOut && checkOut < checkInAt)
                throw new InvalidOperationException("وقت الانصراف يجب أن يكون بعد وقت الحضور.");
            if (checkOutAt is { } end && end - checkInAt > TimeSpan.FromHours(24))
                throw new InvalidOperationException("فترة الحضور الواحدة لا تزيد على 24 ساعة.");

            if (checkOutAt != CheckOutAt)
            {
                CheckOutLatitude = null;
                CheckOutLongitude = null;
                CheckOutAccuracy = null;
            }
            WorkDay = workDay;
            CheckInAt = checkInAt;
            CheckOutAt = checkOutAt;
            CorrectedById = adminId;
            CorrectedAt = now;
            CorrectionReason = Cut(why, MaxReason);
        }

        private static GeoPoint? Point(double? latitude, double? longitude, double? accuracy) =>
            latitude is { } lat && longitude is { } lng ? new GeoPoint(lat, lng, accuracy) : null;

        private static string Cut(string value, int max) => value.Length > max ? value[..max] : value;
    }
}
