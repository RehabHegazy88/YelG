using YelG.BLL.Common;
using YelG.BLL.Services.Attendance;
using YelG.BLL.ViewModel;
using YelG.Model.Attendance;
using YelG.Model.Enums;

namespace YelG.BLL.Tests
{
    public class AttendanceTests
    {
        private const long Employee = 10, Admin = 20, Company = 7;

        // 09:00 in Cairo (UTC+2 in December).
        private static readonly DateTimeOffset Morning = new(2026, 12, 13, 7, 0, 0, TimeSpan.Zero);
        private static readonly DateOnly Day = new(2026, 12, 13);
        private static readonly GeoPoint Cairo = new(30.0444, 31.2357, 12);

        private static AttendanceRecord CheckIn(WorkPlaceKind place = WorkPlaceKind.Office, long? companyId = null, string? name = null) =>
            AttendanceRecord.CheckIn(Employee, Day, Morning, Cairo, place, companyId, name, null);

        [Fact]
        public void Check_in_then_check_out_gives_the_worked_time()
        {
            var record = CheckIn();
            Assert.Equal(AttendanceState.Open, record.StateOn(Day));
            Assert.Null(record.Duration);

            record.CheckOut(Day, Morning.AddHours(7.5), new GeoPoint(30.05, 31.24, 20));

            Assert.Equal(AttendanceState.Closed, record.StateOn(Day));
            Assert.Equal(TimeSpan.FromHours(7.5), record.Duration);
            Assert.Equal(30.05, record.CheckOutLocation!.Value.Latitude);
            Assert.Equal(Cairo, record.CheckInLocation);
        }

        [Fact]
        public void Check_in_needs_a_real_position()
        {
            foreach (var point in new[] { new GeoPoint(0, 0, 5), new GeoPoint(95, 31, 5), new GeoPoint(30, 190, 5), new GeoPoint(30, 31, -1) })
                Assert.Throws<InvalidOperationException>(() =>
                    AttendanceRecord.CheckIn(Employee, Day, Morning, point, WorkPlaceKind.Office, null, null, null));
        }

        [Fact]
        public void An_assignment_needs_its_destination()
        {
            Assert.Throws<InvalidOperationException>(() => CheckIn(WorkPlaceKind.ClientCompany));
            Assert.Throws<InvalidOperationException>(() => CheckIn(WorkPlaceKind.OtherDestination, name: " "));

            var atClient = CheckIn(WorkPlaceKind.ClientCompany, Company, "ignored");
            Assert.Equal(Company, atClient.CompanyId);
            Assert.Equal(string.Empty, atClient.PlaceName);

            var elsewhere = CheckIn(WorkPlaceKind.OtherDestination, Company, "  بنك مصر ");
            Assert.Null(elsewhere.CompanyId);
            Assert.Equal("بنك مصر", elsewhere.PlaceName);
        }

        [Fact]
        public void The_office_keeps_no_company_or_destination_name()
        {
            var record = CheckIn(WorkPlaceKind.Office, Company, "بنك مصر");

            Assert.Null(record.CompanyId);
            Assert.Equal(string.Empty, record.PlaceName);
        }

        [Fact]
        public void Cannot_check_out_twice()
        {
            var record = CheckIn();
            record.CheckOut(Day, Morning.AddHours(1), Cairo);

            Assert.Throws<InvalidOperationException>(() => record.CheckOut(Day, Morning.AddHours(2), Cairo));
        }

        [Fact]
        public void A_period_left_open_becomes_incomplete_the_next_day_and_cannot_be_checked_out()
        {
            var record = CheckIn();
            var nextDay = Day.AddDays(1);

            Assert.Equal(AttendanceState.Incomplete, record.StateOn(nextDay));
            Assert.Throws<InvalidOperationException>(() => record.CheckOut(nextDay, Morning.AddDays(1), Cairo));
            Assert.Null(record.CheckOutAt);
        }

        [Fact]
        public void Check_out_needs_a_position()
        {
            var record = CheckIn();

            Assert.Throws<InvalidOperationException>(() => record.CheckOut(Day, Morning.AddHours(1), new GeoPoint(0, 0, null)));
            Assert.Equal(AttendanceState.Open, record.StateOn(Day));
        }

        [Fact]
        public void Admin_correction_closes_a_forgotten_period_and_keeps_the_reason()
        {
            var record = CheckIn();
            var now = Morning.AddDays(1);

            record.Correct(Admin, now, Day, Morning, Morning.AddHours(8), " نسي تسجيل الانصراف ");

            Assert.Equal(AttendanceState.Closed, record.StateOn(Day.AddDays(1)));
            Assert.Equal(TimeSpan.FromHours(8), record.Duration);
            Assert.True(record.IsCorrected);
            Assert.Equal(Admin, record.CorrectedById);
            Assert.Equal("نسي تسجيل الانصراف", record.CorrectionReason);
            Assert.Null(record.CheckOutLocation);          // a check-out typed by an Admin has no position
            Assert.Equal(Cairo, record.CheckInLocation);   // the recorded one stays
        }

        [Fact]
        public void Correction_is_refused_without_a_reason_or_with_impossible_times()
        {
            var record = CheckIn();
            var now = Morning.AddDays(2);

            Assert.Throws<InvalidOperationException>(() => record.Correct(Admin, now, Day, Morning, Morning.AddHours(8), " "));
            Assert.Throws<InvalidOperationException>(() => record.Correct(Admin, now, Day, Morning, Morning.AddHours(-1), "سبب"));
            Assert.Throws<InvalidOperationException>(() => record.Correct(Admin, now, Day, Morning, Morning.AddHours(25), "سبب"));
            Assert.Throws<InvalidOperationException>(() => record.Correct(Admin, now, Day, now.AddHours(1), null, "سبب"));
            Assert.False(record.IsCorrected);
            Assert.Null(record.CheckOutAt);
        }

        [Fact]
        public void Report_range_defaults_to_the_current_month_and_is_ordered_and_capped()
        {
            var today = new DateOnly(2026, 12, 13);

            Assert.Equal((new DateOnly(2026, 12, 1), today), AttendanceService.Range(new AttendanceFilter(null, null, null), today));

            var swapped = AttendanceService.Range(new AttendanceFilter(new DateOnly(2026, 11, 30), new DateOnly(2026, 11, 1), null), today);
            Assert.Equal((new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 30)), swapped);

            var (from, to) = AttendanceService.Range(new AttendanceFilter(new DateOnly(2020, 1, 1), today, null), today);
            Assert.Equal(today, to);
            Assert.Equal(AttendanceService.MaxReportDays, to.DayNumber - from.DayNumber + 1);
        }

        [Fact]
        public void Labels_show_the_place_and_the_duration()
        {
            Assert.Equal("المكتب", AttendanceService.PlaceLabel(WorkPlaceKind.Office, null, ""));
            Assert.Equal("مأمورية — شركة النيل", AttendanceService.PlaceLabel(WorkPlaceKind.ClientCompany, "شركة النيل", ""));
            Assert.Equal("مأمورية — بنك مصر", AttendanceService.PlaceLabel(WorkPlaceKind.OtherDestination, null, "بنك مصر"));
            Assert.Equal("7:05", Labels.Duration(new TimeSpan(7, 5, 0)));
            Assert.Equal("26:30", Labels.Duration(new TimeSpan(1, 2, 30, 0)));
            Assert.Equal("—", Labels.Duration(null));
            Assert.Equal("https://www.google.com/maps?q=30.0444,31.2357", Labels.MapLink(Cairo));
        }
    }
}
