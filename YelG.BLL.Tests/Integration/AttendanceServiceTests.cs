using ClosedXML.Excel;
using Microsoft.EntityFrameworkCore;
using YelG.BLL.Common;
using YelG.BLL.ViewModel;
using YelG.Model.Enums;

namespace YelG.BLL.Tests.Integration
{
    /// <summary>
    /// Each test works on its own far-away day (a fixed clock), so the tests of this class and the shared
    /// database's other tests never see each other's attendance.
    /// </summary>
    [Collection(ServiceDatabaseCollection.Name)]
    public class AttendanceServiceTests
    {
        private const long ManufacturingActivityId = 2;
        private readonly ServiceDatabase _db;

        public AttendanceServiceTests(ServiceDatabase db) => _db = db;

        private sealed class Clock : TimeProvider
        {
            public DateTimeOffset Now { get; set; }
            public override DateTimeOffset GetUtcNow() => Now;
        }

        /// <summary>09:00 Cairo time (UTC+2 in January) of the given day.</summary>
        private static Clock At(DateOnly day) => new() { Now = new DateTimeOffset(day.ToDateTime(new TimeOnly(7, 0)), TimeSpan.Zero) };

        private static CheckInRequest Office(string? note = null) => new(30.0444, 31.2357, 15, WorkPlaceKind.Office, null, null, note);
        private static readonly CheckOutRequest Leave = new(30.05, 31.24, 30);

        private async Task<long> NewCompanyAsync(string name)
        {
            await using var admin = _db.AsAdmin();
            return (await admin.Companies.CreateAsync(new CreateCompanyRequest(name, ManufacturingActivityId, Array.Empty<long>()))).CompanyId;
        }

        [LocalDbFact]
        public async Task An_employee_checks_in_and_out_several_times_a_day_with_the_place_of_work()
        {
            var day = new DateOnly(2031, 1, 5);
            var clock = At(day);
            var companyId = await NewCompanyAsync("شركة حضور " + Guid.NewGuid().ToString("N")[..6]);

            await using var reviewer = _db.AsReviewer();
            var attendance = reviewer.AttendanceAt(clock);

            var before = await attendance.GetMineAsync(null, null);
            Assert.Null(before.Open);
            Assert.Contains(before.Companies, c => c.Id == companyId);

            // the morning at the office
            await attendance.CheckInAsync(Office("اجتماع الفريق"));
            await Assert.ThrowsAsync<BusinessRuleException>(() => attendance.CheckInAsync(Office()));   // already in

            clock.Now = clock.Now.AddHours(3);
            var mine = await attendance.GetMineAsync(null, null);
            Assert.Equal((WorkPlaceKind.Office, "المكتب", "اجتماع الفريق"), (mine.Open!.Place, mine.Open.PlaceLabel, mine.Open.Note));
            Assert.Equal(TimeSpan.FromHours(3), mine.WorkedToday);                                     // the open period counts so far
            await attendance.CheckOutAsync(Leave);
            await Assert.ThrowsAsync<BusinessRuleException>(() => attendance.CheckOutAsync(Leave));    // nothing open

            // then an assignment at a client
            clock.Now = clock.Now.AddHours(1);
            await attendance.CheckInAsync(new CheckInRequest(30.1, 31.3, 8, WorkPlaceKind.ClientCompany, companyId, null, null));
            clock.Now = clock.Now.AddHours(2.5);
            await attendance.CheckOutAsync(Leave);

            mine = await attendance.GetMineAsync(day.Year, day.Month);
            Assert.Null(mine.Open);
            Assert.Equal(2, mine.TodayRecords.Count);
            Assert.Equal(TimeSpan.FromHours(5.5), mine.WorkedToday);
            Assert.Equal((1, TimeSpan.FromHours(5.5), 1, 0), (mine.Month.Days, mine.Month.Worked, mine.Month.Assignments, mine.Month.Incomplete));
            Assert.StartsWith("مأمورية — شركة حضور", mine.Month.Records[0].PlaceLabel);                // newest first
            Assert.Equal(30.1, mine.Month.Records[0].CheckInLocation!.Value.Latitude);

            // the other reviewer sees none of it
            await using var other = _db.AsReviewer2();
            Assert.Empty((await other.AttendanceAt(clock).GetMineAsync(day.Year, day.Month)).Month.Records);

            Assert.Equal(new[] { "ATTENDANCE_CHECK_IN", "ATTENDANCE_CHECK_OUT", "ATTENDANCE_CHECK_IN", "ATTENDANCE_CHECK_OUT" },
                await reviewer.Context.ActivityLogs.Where(l => l.UserId == _db.ReviewerId && l.OccurredAt >= At(day).Now && l.OccurredAt < At(day.AddDays(1)).Now)
                    .OrderBy(l => l.OccurredAt).Select(l => l.Action).ToListAsync());
        }

        [LocalDbFact]
        public async Task Check_in_is_refused_without_a_position_a_place_or_a_known_company()
        {
            var clock = At(new DateOnly(2031, 2, 3));
            await using var reviewer = _db.AsReviewer();
            var attendance = reviewer.AttendanceAt(clock);

            await Assert.ThrowsAsync<BusinessRuleException>(() => attendance.CheckInAsync(new CheckInRequest(null, null, null, WorkPlaceKind.Office, null, null, null)));
            await Assert.ThrowsAsync<BusinessRuleException>(() => attendance.CheckInAsync(new CheckInRequest(0, 0, 10, WorkPlaceKind.Office, null, null, null)));
            await Assert.ThrowsAsync<BusinessRuleException>(() => attendance.CheckInAsync(new CheckInRequest(30, 31, 10, null, null, null, null)));
            await Assert.ThrowsAsync<BusinessRuleException>(() => attendance.CheckInAsync(new CheckInRequest(30, 31, 10, WorkPlaceKind.ClientCompany, null, null, null)));
            await Assert.ThrowsAsync<NotFoundException>(() => attendance.CheckInAsync(new CheckInRequest(30, 31, 10, WorkPlaceKind.ClientCompany, long.MaxValue, null, null)));
            await Assert.ThrowsAsync<BusinessRuleException>(() => attendance.CheckInAsync(new CheckInRequest(30, 31, 10, WorkPlaceKind.OtherDestination, null, " ", null)));

            Assert.Empty((await attendance.GetMineAsync(null, null)).TodayRecords);

            await attendance.CheckInAsync(new CheckInRequest(30, 31, 10, WorkPlaceKind.OtherDestination, null, "بنك مصر — فرع المهندسين", null));
            Assert.Equal("مأمورية — بنك مصر — فرع المهندسين", (await attendance.GetMineAsync(null, null)).Open!.PlaceLabel);
            await Assert.ThrowsAsync<BusinessRuleException>(() => attendance.CheckOutAsync(new CheckOutRequest(null, null, null)));   // check-out needs it too
            await attendance.CheckOutAsync(Leave);
        }

        [LocalDbFact]
        public async Task A_forgotten_check_out_is_incomplete_the_next_day_until_an_admin_corrects_it()
        {
            var day = new DateOnly(2031, 3, 2);
            var clock = At(day);
            await using var reviewer = _db.AsReviewer();
            var attendance = reviewer.AttendanceAt(clock);
            await attendance.CheckInAsync(Office());

            // next morning: the old period is incomplete, and a new day starts normally
            clock.Now = At(day.AddDays(1)).Now;
            var mine = await attendance.GetMineAsync(null, null);
            Assert.Null(mine.Open);
            Assert.Equal(1, mine.IncompleteBefore);
            await Assert.ThrowsAsync<BusinessRuleException>(() => attendance.CheckOutAsync(Leave));
            await attendance.CheckInAsync(Office());
            await attendance.CheckOutAsync(Leave);

            await using var admin = _db.AsAdmin();
            var adminAttendance = admin.AttendanceAt(clock);
            var board = await adminAttendance.GetBoardAsync(day);
            var row = board.Rows.Single(r => r.UserId == _db.ReviewerId);
            Assert.Equal(BoardStatus.Incomplete, row.Status);
            var recordId = row.Records.Single().Id;

            // only Admins correct, and a reason is required
            var fix = new CorrectAttendanceRequest(day.ToDateTime(new TimeOnly(9, 0)), day.ToDateTime(new TimeOnly(17, 30)), "نسي تسجيل الانصراف");
            await Assert.ThrowsAsync<ForbiddenException>(() => attendance.CorrectAsync(recordId, fix));
            await Assert.ThrowsAsync<BusinessRuleException>(() => adminAttendance.CorrectAsync(recordId, fix with { Reason = " " }));
            await Assert.ThrowsAsync<BusinessRuleException>(() => adminAttendance.CorrectAsync(recordId, fix with { CheckOut = day.ToDateTime(new TimeOnly(8, 0)) }));
            await Assert.ThrowsAsync<NotFoundException>(() => adminAttendance.CorrectAsync(long.MaxValue, fix));
            await adminAttendance.CorrectAsync(recordId, fix);

            var corrected = (await adminAttendance.GetBoardAsync(day)).Rows.Single(r => r.UserId == _db.ReviewerId);
            Assert.Equal(BoardStatus.Left, corrected.Status);
            Assert.Equal(TimeSpan.FromHours(8.5), corrected.Worked);
            Assert.True(corrected.Records.Single().IsCorrected);
            Assert.Equal("نسي تسجيل الانصراف", corrected.Records.Single().CorrectionReason);
            Assert.Equal(0, (await attendance.GetMineAsync(null, null)).IncompleteBefore);
        }

        [LocalDbFact]
        public async Task The_board_and_the_report_are_for_admins_and_list_everyone()
        {
            var day = new DateOnly(2031, 4, 6);
            var clock = At(day);
            await using var reviewer = _db.AsReviewer();
            await using var admin = _db.AsAdmin();
            var attendance = admin.AttendanceAt(clock);

            await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.AttendanceAt(clock).GetBoardAsync(null));
            await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.AttendanceAt(clock).GetReportAsync(new AttendanceFilter(null, null, null)));

            await reviewer.AttendanceAt(clock).CheckInAsync(new CheckInRequest(30, 31, 10, WorkPlaceKind.OtherDestination, null, "مصلحة الضرائب", null));
            clock.Now = clock.Now.AddHours(2);

            var board = await attendance.GetBoardAsync(null);
            Assert.Equal(day, board.Day);
            Assert.Equal((1, 1), (board.Present, board.OnAssignment));
            Assert.Equal(BoardStatus.Present, board.Rows.Single(r => r.UserId == _db.ReviewerId).Status);
            Assert.Equal(TimeSpan.FromHours(2), board.Rows.Single(r => r.UserId == _db.ReviewerId).Worked);
            Assert.Equal(BoardStatus.NotYet, board.Rows.Single(r => r.UserId == _db.Reviewer2Id).Status);
            Assert.DoesNotContain(board.Rows, r => r.UserId == _db.InactiveId);            // stopped accounts are not expected
            Assert.DoesNotContain(board.Rows, r => r.UserName == "النظام");                 // nor the built-in user
            Assert.True(board.Rows.First().Status != BoardStatus.NotYet);                   // those who came first

            await reviewer.AttendanceAt(clock).CheckOutAsync(Leave);

            var report = await attendance.GetReportAsync(new AttendanceFilter(day, day, null));
            var summary = Assert.Single(report.Summary);
            Assert.Equal((_db.ReviewerId, 1, TimeSpan.FromHours(2), 1, 0), (summary.UserId, summary.Days, summary.Worked, summary.Assignments, summary.Incomplete));
            Assert.Empty((await attendance.GetReportAsync(new AttendanceFilter(day, day, _db.Reviewer2Id))).Records);

            // the Excel file has the same rows
            await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.Exports.ExportAttendanceAsync(new AttendanceFilter(day, day, null)));
            var file = await admin.Exports.ExportAttendanceAsync(new AttendanceFilter(day, day, null));
            using var book = new XLWorkbook(new MemoryStream(file.Content));
            Assert.StartsWith("YelG-Attendance-", file.FileName);
            Assert.Equal(new[] { "ملخص الموظفين", "سجل الحضور" }, book.Worksheets.Select(s => s.Name));
            var line = book.Worksheet("سجل الحضور").Row(2);
            Assert.Equal(("مقيم أول", "مأمورية — مصلحة الضرائب", 2d), (line.Cell(2).GetString(), line.Cell(3).GetString(), line.Cell(6).GetDouble()));
            Assert.StartsWith("https://www.google.com/maps?q=30,31", line.Cell(8).GetString());
        }

        [LocalDbFact]
        public async Task Client_accounts_cannot_use_attendance()
        {
            var companyId = await NewCompanyAsync("شركة عميل حضور " + Guid.NewGuid().ToString("N")[..6]);
            await using var client = _db.AsClient(_db.Reviewer2Id, companyId);

            await Assert.ThrowsAsync<ForbiddenException>(() => client.Attendance.GetMineAsync(null, null));
            await Assert.ThrowsAsync<ForbiddenException>(() => client.Attendance.CheckInAsync(Office()));
            await Assert.ThrowsAsync<ForbiddenException>(() => client.Attendance.CheckOutAsync(Leave));
        }
    }
}
