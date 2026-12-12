using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YelG.AdminPortal.Infrastructure;
using YelG.AdminPortal.Models;
using YelG.BLL.Services.Users;
using YelG.BLL.ViewModel;
using YelG.Model.Auth;

namespace YelG.AdminPortal.Controllers
{
    /// <summary>
    /// The team: accounts (Admins), and each user's assignments - what they were asked to evaluate, when, and
    /// where each evaluation stands. Every user can open their own assignments.
    /// </summary>
    public class UsersController : Controller
    {
        private readonly IUserAdminService _users;
        private readonly YelG.BLL.Services.Evaluations.IEvaluationInsightsService _insights;

        public UsersController(IUserAdminService users, YelG.BLL.Services.Evaluations.IEvaluationInsightsService insights)
        {
            _users = users;
            _insights = insights;
        }

        [Authorize(Roles = AppRoles.Admin)]
        public async Task<IActionResult> Index(CancellationToken ct) =>
            View(new UsersViewModel(await _users.ListAsync(ct), await _insights.CountAssignmentsAsync(ct)));

        /// <summary>Admin: a user's assignments.</summary>
        [Authorize(Roles = AppRoles.Admin)]
        public async Task<IActionResult> Details(long id, CancellationToken ct) =>
            View(new UserAssignmentsViewModel(await _insights.GetAssignmentsAsync(id, ct), id == User.UserId()));

        /// <summary>The signed-in user's own assignments.</summary>
        public async Task<IActionResult> Mine(CancellationToken ct) =>
            View("Details", new UserAssignmentsViewModel(await _insights.GetAssignmentsAsync(User.UserId() ?? 0, ct), true));

        [Authorize(Roles = AppRoles.Admin)]
        [HttpPost]
        public async Task<IActionResult> Create(UserForm form, CancellationToken ct)
        {
            await _users.CreateAsync(ToRequest(form), ct);
            TempData[Alerts.Success] = $"تمت إضافة المستخدم {form.UserName}.";
            return RedirectToAction(nameof(Index));
        }

        [Authorize(Roles = AppRoles.Admin)]
        [HttpPost]
        public async Task<IActionResult> Edit(long id, UserForm form, CancellationToken ct)
        {
            await _users.UpdateAsync(id, ToRequest(form), ct);
            TempData[Alerts.Success] = "تم حفظ المستخدم.";
            return RedirectToAction(nameof(Index));
        }

        [Authorize(Roles = AppRoles.Admin)]
        [HttpPost]
        public async Task<IActionResult> ResetPassword(long id, string? password, string? confirm, CancellationToken ct)
        {
            if (password != confirm)
            {
                TempData[Alerts.Error] = "كلمتا المرور غير متطابقتين. لم يتغير شيء.";
                return RedirectToAction(nameof(Index));
            }
            await _users.ResetPasswordAsync(id, password, ct);
            TempData[Alerts.Success] = "أُعيد تعيين كلمة المرور. أبلغي المستخدم بها؛ سيُطلب منه تغييرها عند أول دخول، وجلساته المفتوحة ستنتهي.";
            return RedirectToAction(nameof(Index));
        }

        private static SaveUserRequest ToRequest(UserForm form) =>
            new(form.UserName, form.DisplayName, form.IsAdmin, form.IsActive, form.Password);
    }
}
