using YelG.BLL.Common;
using YelG.BLL.IRepository;
using YelG.BLL.ViewModel;
using YelG.DAL.Abstractions;
using YelG.Model.Attendance;
using YelG.Model.Enums;

namespace YelG.BLL.Services.Attendance
{
    public sealed class AttendanceService : IAttendanceService
    {
        /// <summary>Longest range of one report.</summary>
        public const int MaxReportDays = 366;

        private readonly IAttendanceRepository _attendance;
        private readonly IActivityLogRepository _log;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;
        private readonly TimeProvider _clock;

        public AttendanceService(
            IAttendanceRepository attendance,
            IActivityLogRepository log,
            IUnitOfWork unitOfWork,
            ICurrentUser currentUser,
            TimeProvider clock)
        {
            _attendance = attendance;
            _log = log;
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
            _clock = clock;
        }

        // ---------------- the employee ----------------

        public async Task<MyAttendance> GetMineAsync(int? year, int? month, CancellationToken ct = default)
        {
            var userId = _currentUser.RequireUserId();
            var now = _clock.GetUtcNow();
            var today = Labels.CairoToday(now);

            var thisMonth = new DateOnly(today.Year, today.Month, 1);
            var first = year is >= 2000 and <= 2100 && month is >= 1 and <= 12 ? new DateOnly(year.Value, month.Value, 1) : thisMonth;
            if (first > thisMonth) first = thisMonth;

            // Today is read with the month when it is the current one; otherwise on its own.
            var monthRecords = ToItems(await _attendance.ListAsync(first, first.AddMonths(1).AddDays(-1), userId, ct), today);
            var todayRecords = first == thisMonth
                ? monthRecords.Where(r => r.WorkDay == today).ToList()
                : ToItems(await _attendance.ListAsync(today, today, userId, ct), today);

            var open = todayRecords.LastOrDefault(r => r.State == AttendanceState.Open);
            var companies = (await _attendance.ListCompaniesAsync(ct))
                .Select(c => new CompanyChoice(c.Id, c.Name, c.Status == CompanyStatus.CurrentClient))
                .OrderByDescending(c => c.IsCurrentClient).ThenBy(c => c.Name)
                .ToList();

            return new MyAttendance(
                today, now, open, todayRecords,
                Worked(todayRecords) + (open is null ? TimeSpan.Zero : now - open.CheckInAt),
                companies,
                await _attendance.CountIncompleteAsync(userId, today, ct),
                new AttendanceMonth(
                    first,
                    monthRecords.OrderByDescending(r => r.CheckInAt).ToList(),
                    monthRecords.Select(r => r.WorkDay).Distinct().Count(),
                    Worked(monthRecords),
                    monthRecords.Count(r => r.IsAssignment),
                    monthRecords.Count(r => r.State == AttendanceState.Incomplete),
                    first == thisMonth));
        }

        public async Task<AttendanceItem> CheckInAsync(CheckInRequest request, CancellationToken ct = default)
        {
            var userId = _currentUser.RequireUserId();
            var now = _clock.GetUtcNow();
            var today = Labels.CairoToday(now);

            if (await _attendance.GetOpenAsync(userId, today, ct) is not null)
                throw new BusinessRuleException("حضورك مسجل بالفعل. سجّلي الانصراف أولًا قبل بدء فترة جديدة.");

            var location = RequireLocation(request.Latitude, request.Longitude, request.Accuracy);
            var place = request.Place ?? throw new BusinessRuleException("اختاري جهة العمل.");

            string? companyName = null;
            if (place == WorkPlaceKind.ClientCompany)
            {
                if (request.CompanyId is not { } companyId)
                    throw new BusinessRuleException("اختاري الشركة التي تتم المأمورية عندها.");
                var company = await _attendance.FindCompanyAsync(companyId, ct)
                    ?? throw new NotFoundException("الشركة المختارة غير موجودة أو مؤرشفة.");
                companyName = company.Name;
            }

            var record = Guard(() => AttendanceRecord.CheckIn(
                userId, today, now, location, place, request.CompanyId,
                Text.Clean(request.PlaceName, AttendanceRecord.MaxPlaceName),
                Text.CleanMultiline(request.Note, AttendanceRecord.MaxNote)));

            _attendance.Add(record);
            _log.Add("ATTENDANCE_CHECK_IN", $"تسجيل حضور: {PlaceLabel(place, companyName, record.PlaceName)}");
            await _unitOfWork.SaveChangesAsync(ct);

            return ToItem(record, _currentUser.UserName ?? string.Empty, companyName, today);
        }

        public async Task<AttendanceItem> CheckOutAsync(CheckOutRequest request, CancellationToken ct = default)
        {
            var userId = _currentUser.RequireUserId();
            var now = _clock.GetUtcNow();
            var today = Labels.CairoToday(now);

            var record = await _attendance.GetOpenAsync(userId, today, ct)
                ?? throw new BusinessRuleException("لا يوجد حضور مفتوح اليوم لتسجيل الانصراف منه.");
            var location = RequireLocation(request.Latitude, request.Longitude, request.Accuracy);

            Guard(() => record.CheckOut(today, now, location));

            _log.Add("ATTENDANCE_CHECK_OUT", $"تسجيل انصراف بعد {Labels.Duration(record.Duration)} ساعة");
            await _unitOfWork.SaveChangesAsync(ct);

            return ToItem(record, _currentUser.UserName ?? string.Empty, null, today);
        }

        // ---------------- Admins ----------------

        public async Task<AttendanceBoard> GetBoardAsync(DateOnly? day, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var now = _clock.GetUtcNow();
            var today = Labels.CairoToday(now);
            var date = day is { } d && d <= today ? d : today;

            var records = ToItems(await _attendance.ListAsync(date, date, null, ct), today);
            var staff = await _attendance.ListStaffAsync(ct);

            // Everyone active, plus anyone with a period that day who has been deactivated since.
            var names = staff.ToDictionary(u => u.Id, u => u.DisplayName);
            foreach (var record in records) names.TryAdd(record.UserId, record.UserName);

            var rows = names
                .Select(person =>
                {
                    var mine = records.Where(r => r.UserId == person.Key).ToList();
                    var open = mine.LastOrDefault(r => r.State == AttendanceState.Open);
                    var status = mine.Count == 0 ? BoardStatus.NotYet
                        : open is not null ? BoardStatus.Present
                        : mine.Any(r => r.State == AttendanceState.Incomplete) ? BoardStatus.Incomplete
                        : BoardStatus.Left;
                    return new BoardRow(person.Key, person.Value, status, mine,
                        Worked(mine) + (open is null ? TimeSpan.Zero : now - open.CheckInAt));
                })
                .OrderBy(r => r.Status == BoardStatus.NotYet).ThenBy(r => r.UserName)
                .ToList();

            return new AttendanceBoard(
                date, today, rows, rows.Count,
                rows.Count(r => r.Status == BoardStatus.Present),
                rows.Count(r => r.Status == BoardStatus.Present && r.Records.Last(x => x.State == AttendanceState.Open).IsAssignment),
                rows.Count(r => r.Status is BoardStatus.Left or BoardStatus.Incomplete),
                rows.Count(r => r.Status == BoardStatus.NotYet));
        }

        public async Task<AttendanceReport> GetReportAsync(AttendanceFilter filter, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var today = Labels.CairoToday(_clock.GetUtcNow());
            var (from, to) = Range(filter, today);

            var records = ToItems(await _attendance.ListAsync(from, to, filter.UserId, ct), today);
            var users = (await _attendance.ListStaffAsync(ct)).Select(u => new UserChoice(u.Id, u.DisplayName)).ToList();

            var summary = records
                .GroupBy(r => (r.UserId, r.UserName))
                .Select(g => new AttendanceSummaryRow(
                    g.Key.UserId, g.Key.UserName,
                    g.Select(r => r.WorkDay).Distinct().Count(),
                    Worked(g),
                    g.Count(r => r.IsAssignment),
                    g.Count(r => r.State == AttendanceState.Incomplete)))
                .OrderBy(s => s.UserName)
                .ToList();

            return new AttendanceReport(from, to, filter.UserId, summary, records.OrderByDescending(r => r.CheckInAt).ToList(), users);
        }

        public async Task CorrectAsync(long recordId, CorrectAttendanceRequest request, CancellationToken ct = default)
        {
            var adminId = _currentUser.RequireAdmin();
            var record = await _attendance.GetAsync(recordId, ct) ?? throw new NotFoundException("سجل الحضور غير موجود.");

            var checkIn = request.CheckIn is { } start
                ? Labels.FromCairo(start)
                : throw new BusinessRuleException("اكتبي وقت الحضور.");
            DateTimeOffset? checkOut = request.CheckOut is { } end ? Labels.FromCairo(end) : null;

            Guard(() => record.Correct(adminId, _clock.GetUtcNow(), Labels.CairoToday(checkIn), checkIn, checkOut,
                Text.Clean(request.Reason, AttendanceRecord.MaxReason)));

            _log.Add("ATTENDANCE_CORRECTED",
                $"تصحيح حضور {record.User.DisplayName} يوم {record.WorkDay:yyyy-MM-dd}: " +
                $"{Labels.Time(record.CheckInAt)} – {(record.CheckOutAt is { } o ? Labels.Time(o) : "بدون انصراف")}. السبب: {record.CorrectionReason}");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        // ---------------- helpers ----------------

        /// <summary>The filter's days in order and capped; the current month up to today when it is empty.</summary>
        public static (DateOnly From, DateOnly To) Range(AttendanceFilter filter, DateOnly today)
        {
            var from = filter.From ?? (filter.To is { } end ? new DateOnly(end.Year, end.Month, 1) : new DateOnly(today.Year, today.Month, 1));
            var to = filter.To ?? today;
            if (from > to) (from, to) = (to, from);
            if (to.DayNumber - from.DayNumber >= MaxReportDays) from = to.AddDays(1 - MaxReportDays);
            return (from, to);
        }

        public static string PlaceLabel(WorkPlaceKind place, string? companyName, string placeName) => place switch
        {
            WorkPlaceKind.ClientCompany => $"مأمورية — {companyName ?? "شركة"}",
            WorkPlaceKind.OtherDestination => $"مأمورية — {placeName}",
            _ => Labels.Of(place)
        };

        /// <summary>Total of the closed periods.</summary>
        internal static TimeSpan Worked(IEnumerable<AttendanceItem> records) =>
            records.Aggregate(TimeSpan.Zero, (sum, r) => sum + (r.Duration ?? TimeSpan.Zero));

        private static List<AttendanceItem> ToItems(IEnumerable<AttendanceRecord> records, DateOnly today) =>
            records.Select(r => ToItem(r, r.User.DisplayName, r.Company?.Name, today)).ToList();

        private static AttendanceItem ToItem(AttendanceRecord r, string userName, string? companyName, DateOnly today) =>
            new(r.Id, r.UserId, userName, r.WorkDay, r.Place, PlaceLabel(r.Place, companyName ?? r.Company?.Name, r.PlaceName), r.CompanyId,
                r.CheckInAt, r.CheckOutAt, r.Duration, r.StateOn(today), r.CheckInLocation, r.CheckOutLocation,
                r.Notes, r.IsCorrected, r.CorrectionReason);

        private static GeoPoint RequireLocation(double? latitude, double? longitude, double? accuracy)
        {
            var point = latitude is { } lat && longitude is { } lng ? new GeoPoint(lat, lng, accuracy) : (GeoPoint?)null;
            return point is { IsValid: true } valid
                ? valid
                : throw new BusinessRuleException("لا يمكن التسجيل بدون الموقع. اسمحي للمتصفح باستخدام الموقع وفعّلي الـGPS ثم حاولي مرة أخرى.");
        }

        /// <summary>The rules live on the entity and throw InvalidOperationException; show them as business errors.</summary>
        private static T Guard<T>(Func<T> action)
        {
            try
            {
                return action();
            }
            catch (InvalidOperationException ex)
            {
                throw new BusinessRuleException(ex.Message);
            }
        }

        private static void Guard(Action action) => Guard(() => { action(); return true; });
    }
}
