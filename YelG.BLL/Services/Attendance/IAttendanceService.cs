using YelG.BLL.ViewModel;

namespace YelG.BLL.Services.Attendance
{
    /// <summary>
    /// Check-in and check-out from the phone, with the place of work. Every YelG user records their own
    /// attendance; Admins see everyone's and correct mistakes. Client accounts have no access.
    /// </summary>
    public interface IAttendanceService
    {
        /// <summary>The signed-in employee's screen: today, and the log of one month (the current one when null).</summary>
        Task<MyAttendance> GetMineAsync(int? year, int? month, CancellationToken ct = default);

        /// <summary>Starts a period now. Refused without a position, or while another period of today is open.</summary>
        Task<AttendanceItem> CheckInAsync(CheckInRequest request, CancellationToken ct = default);

        /// <summary>Ends today's open period now.</summary>
        Task<AttendanceItem> CheckOutAsync(CheckOutRequest request, CancellationToken ct = default);

        /// <summary>Admin: every employee on one day (today when null) - who is in, where, and who has not come yet.</summary>
        Task<AttendanceBoard> GetBoardAsync(DateOnly? day, CancellationToken ct = default);

        /// <summary>Admin: totals per employee and every period of a range of days.</summary>
        Task<AttendanceReport> GetReportAsync(AttendanceFilter filter, CancellationToken ct = default);

        /// <summary>Admin: sets a period's times by hand, with a reason that is kept and logged.</summary>
        Task CorrectAsync(long recordId, CorrectAttendanceRequest request, CancellationToken ct = default);
    }
}
