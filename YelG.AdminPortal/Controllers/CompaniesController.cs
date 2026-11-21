using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YelG.AdminPortal.Infrastructure;
using YelG.AdminPortal.Models;
using YelG.BLL.Common;
using YelG.BLL.Services.Companies;
using YelG.BLL.Services.QuestionBank;
using YelG.BLL.Services.Users;
using YelG.BLL.ViewModel;
using YelG.Model.Auth;

namespace YelG.AdminPortal.Controllers
{
    public class CompaniesController : Controller
    {
        private readonly ICompanyService _companies;
        private readonly IUserAdminService _users;
        private readonly IQuestionBankService _questionBank;

        public CompaniesController(ICompanyService companies, IUserAdminService users, IQuestionBankService questionBank)
        {
            _companies = companies;
            _users = users;
            _questionBank = questionBank;
        }

        /// <summary>
        /// The companies list: searched, by stage (or the archive), ordered and paged. Admins see every company
        /// and manage it; other users see the companies they evaluate.
        /// </summary>
        public async Task<IActionResult> Index(string? q, string? tab, long? activity, string? sort, int page = 1, CancellationToken ct = default)
        {
            return View(new CompaniesViewModel(
                await _companies.SearchAsync(new CompanyFilter(q, tab, activity, sort, page), ct),
                User.IsAdmin() ? (await _users.ListAsync(ct)).Where(u => u.IsActive).ToList() : Array.Empty<UserListItem>(),
                await _questionBank.GetActivitiesAsync(ct)));
        }

        /// <summary>Admin: assign to the chosen reviewers. Regular user: their own evaluation only.</summary>
        [HttpPost]
        public async Task<IActionResult> Create(CompanyForm form, CancellationToken ct)
        {
            var result = await _companies.CreateAsync(new CreateCompanyRequest(form.Name, form.ActivityId, form.ReviewerIds), ct);

            var message = User.IsAdmin()
                ? $"تمت إضافة الشركة وإسنادها إلى {result.AddedUserIds.Count} مقيم."
                : "تمت إضافة الشركة إلى تقييماتك.";
            if (result.Skipped.Count > 0) message += $" تم تخطي {result.Skipped.Count} حساب غير متاح.";

            // Straight to the new company's file, to fill in its details.
            TempData[Alerts.Success] = message + " أكملي بيانات الشركة هنا.";
            return RedirectToAction("Index", "CompanyFile", new { id = result.CompanyId });
        }

        /// <summary>Admin: opens a new evaluation of the company (a re-evaluation) for the chosen reviewers.</summary>
        [Authorize(Roles = AppRoles.Admin)]
        [HttpPost]
        public async Task<IActionResult> StartRound(long id, StartRoundForm form, CancellationToken ct)
        {
            var result = await _companies.StartRoundAsync(id, new StartRoundRequest(form.Title, form.ReviewerIds), ct);
            var message = $"فُتح تقييم جديد للشركة وأُسند إلى {result.AddedUserIds.Count} مقيم. التقييمات السابقة باقية للمقارنة.";
            if (result.Skipped.Count > 0) message += $" تم تخطي {result.Skipped.Count} حساب غير متاح.";
            TempData[Alerts.Success] = message;
            return RedirectToAction("Index", "CompanyFile", new { id, tab = CompanyFileTabs.Evaluations });
        }

        [Authorize(Roles = AppRoles.Admin)]
        [HttpPost]
        public async Task<IActionResult> Status(long id, YelG.Model.Enums.CompanyStatus status, string? note, CancellationToken ct)
        {
            await _companies.SetStatusAsync(id, status, note, ct);
            TempData[Alerts.Success] = $"مرحلة الشركة الآن: {Labels.Of(status)}.";
            return RedirectToAction("Index", "CompanyFile", new { id });
        }

        [Authorize(Roles = AppRoles.Admin)]
        [HttpPost]
        public async Task<IActionResult> Archive(long id, bool archived, CancellationToken ct)
        {
            await _companies.SetArchivedAsync(id, archived, ct);
            TempData[Alerts.Success] = archived ? "أُرشفت الشركة. تجدينها في تبويب «الأرشيف»." : "أُعيدت الشركة من الأرشيف.";
            return RedirectToAction("Index", "CompanyFile", new { id });
        }

        [Authorize(Roles = AppRoles.Admin)]
        [HttpPost]
        public async Task<IActionResult> Edit(long id, CompanyForm form, CancellationToken ct)
        {
            await _companies.UpdateAsync(id, new UpdateCompanyRequest(form.Name, form.ActivityId), ct);
            TempData[Alerts.Success] = "تم تحديث الشركة لدى جميع المقيمين.";
            return RedirectToAction(nameof(Index));
        }

        [Authorize(Roles = AppRoles.Admin)]
        [HttpPost]
        public async Task<IActionResult> Reviewers(long id, CompanyForm form, CancellationToken ct)
        {
            var result = await _companies.SetReviewersAsync(id, form.ReviewerIds, ct);

            var parts = new List<string> { "تم حفظ المقيمين" };
            if (result.AddedUserIds.Count > 0) parts.Add($"إضافة {result.AddedUserIds.Count}");
            if (result.RemovedUserIds.Count > 0) parts.Add($"إزالة {result.RemovedUserIds.Count}");
            if (result.LockedUserIds.Count > 0) parts.Add($"تعذّرت إزالة {result.LockedUserIds.Count} لأنهم بدأوا التقييم");
            TempData[Alerts.Success] = string.Join("؛ ", parts) + ".";

            return RedirectToAction(nameof(Index));
        }
    }
}
