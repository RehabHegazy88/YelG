using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YelG.AdminPortal.Infrastructure;
using YelG.BLL.Services.Attendance;
using YelG.BLL.ViewModel;
using YelG.Model.Auth;

namespace YelG.AdminPortal.Controllers
{
    /// <summary>
    /// Attendance: every YelG user checks in and out from their phone and says where they work (office, a
    /// client company, another destination, home). Admins see the day board and the reports, and correct mistakes.
    /// </summary>
    public class AttendanceController : Controller
    {
        private readonly IAttendanceService _attendance;

        public AttendanceController(IAttendanceService attendance)
        {
            _attendance = attendance;
        }

        /// <summary>The signed-in employee's own screen.</summary>
        public async Task<IActionResult> Index(int? year, int? month, CancellationToken ct) =>
            View(await _attendance.GetMineAsync(year, month, ct));

        [HttpPost]
        public async Task<IActionResult> CheckIn([FromBody] CheckInRequest request, CancellationToken ct)
        {
            var record = await _attendance.CheckInAsync(request, ct);
            return Json(new { id = record.Id });
        }

        [HttpPost]
        public async Task<IActionResult> CheckOut([FromBody] CheckOutRequest request, CancellationToken ct)
        {
            var record = await _attendance.CheckOutAsync(request, ct);
            return Json(new { id = record.Id });
        }

        [Authorize(Roles = AppRoles.Admin)]
        public async Task<IActionResult> Board(DateOnly? day, CancellationToken ct) =>
            View(await _attendance.GetBoardAsync(day, ct));

        [Authorize(Roles = AppRoles.Admin)]
        public async Task<IActionResult> Report([FromQuery] AttendanceFilter filter, CancellationToken ct) =>
            View(await _attendance.GetReportAsync(filter, ct));

        /// <param name="returnUrl">The board or report the Admin corrected from.</param>
        [Authorize(Roles = AppRoles.Admin)]
        [HttpPost]
        public async Task<IActionResult> Correct(long id, CorrectAttendanceRequest form, string? returnUrl, CancellationToken ct)
        {
            await _attendance.CorrectAsync(id, form, ct);
            TempData[Alerts.Success] = "تم تصحيح سجل الحضور.";
            return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl!) : RedirectToAction(nameof(Board));
        }
    }
}
