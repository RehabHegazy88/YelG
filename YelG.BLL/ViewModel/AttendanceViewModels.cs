using YelG.Model.Attendance;
using YelG.Model.Enums;

namespace YelG.BLL.ViewModel
{
    /// <summary>One period of work as the screens and the Excel export show it.</summary>
    /// <param name="PlaceLabel">"المكتب", "مأمورية — شركة النيل", "مأمورية — بنك مصر", "عمل من المنزل".</param>
    /// <param name="Duration">Null until the check-out.</param>
    public sealed record AttendanceItem(
        long Id, long UserId, string UserName, DateOnly WorkDay, WorkPlaceKind Place, string PlaceLabel, long? CompanyId,
        DateTimeOffset CheckInAt, DateTimeOffset? CheckOutAt, TimeSpan? Duration, AttendanceState State,
        GeoPoint? CheckInLocation, GeoPoint? CheckOutLocation, string Note, bool IsCorrected, string? CorrectionReason)
    {
        public bool IsAssignment => Place is WorkPlaceKind.ClientCompany or WorkPlaceKind.OtherDestination;
    }

    public sealed record CompanyChoice(long Id, string Name, bool IsCurrentClient);

    /// <summary>What the phone sends with a check-in. The position is required; the time is the server's.</summary>
    public sealed record CheckInRequest(
        double? Latitude, double? Longitude, double? Accuracy, WorkPlaceKind? Place, long? CompanyId, string? PlaceName, string? Note);

    public sealed record CheckOutRequest(double? Latitude, double? Longitude, double? Accuracy);

    /// <summary>One calendar month of an employee's log.</summary>
    /// <param name="First">The first day of the month.</param>
    /// <param name="Days">Days with at least one period.</param>
    /// <param name="Worked">Total of the closed periods.</param>
    /// <param name="IsCurrent">The month of today: there is no later month to move to.</param>
    public sealed record AttendanceMonth(
        DateOnly First, IReadOnlyList<AttendanceItem> Records, int Days, TimeSpan Worked, int Assignments, int Incomplete, bool IsCurrent);

    /// <summary>The employee's own screen: today's state, the form's choices and the month's log.</summary>
    /// <param name="Open">The period the employee is checked in to now, if any.</param>
    /// <param name="WorkedToday">Closed periods of today plus the time of the open one so far.</param>
    /// <param name="IncompleteBefore">Periods of earlier days that were never checked out.</param>
    public sealed record MyAttendance(
        DateOnly Today, DateTimeOffset Now, AttendanceItem? Open, IReadOnlyList<AttendanceItem> TodayRecords, TimeSpan WorkedToday,
        IReadOnlyList<CompanyChoice> Companies, int IncompleteBefore, AttendanceMonth Month);

    public enum BoardStatus
    {
        NotYet = 0,
        Present = 1,
        Left = 2,
        Incomplete = 3
    }

    /// <summary>One employee on the day board, with all their periods of that day.</summary>
    public sealed record BoardRow(long UserId, string UserName, BoardStatus Status, IReadOnlyList<AttendanceItem> Records, TimeSpan Worked);

    /// <param name="Present">Employees checked in right now.</param>
    /// <param name="OnAssignment">Of those, the ones at a client or another destination.</param>
    /// <param name="NotYet">Employees with no period that day.</param>
    public sealed record AttendanceBoard(
        DateOnly Day, DateOnly Today, IReadOnlyList<BoardRow> Rows, int Staff, int Present, int OnAssignment, int Left, int NotYet);

    /// <summary>Cairo calendar days, both inclusive; empty means the current month up to today.</summary>
    public sealed record AttendanceFilter(DateOnly? From, DateOnly? To, long? UserId);

    public sealed record AttendanceSummaryRow(long UserId, string UserName, int Days, TimeSpan Worked, int Assignments, int Incomplete);

    public sealed record AttendanceReport(
        DateOnly From, DateOnly To, long? UserId, IReadOnlyList<AttendanceSummaryRow> Summary, IReadOnlyList<AttendanceItem> Records,
        IReadOnlyList<UserChoice> Users);

    /// <summary>An Admin's correction. The times are Cairo wall-clock times, as typed on the screen.</summary>
    /// <param name="CheckOut">Null leaves the period without a check-out.</param>
    public sealed record CorrectAttendanceRequest(DateTime? CheckIn, DateTime? CheckOut, string? Reason);
}
