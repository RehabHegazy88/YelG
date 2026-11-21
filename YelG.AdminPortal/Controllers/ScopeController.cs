using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YelG.AdminPortal.Infrastructure;
using YelG.AdminPortal.Models;
using YelG.BLL.Common;
using YelG.BLL.Services.Ai;
using YelG.BLL.Services.Evaluations;
using YelG.BLL.Services.Scope;
using YelG.BLL.ViewModel;
using YelG.Model.Enums;
using YelG.Model.Auth;

namespace YelG.AdminPortal.Controllers
{
    public class ScopeController : Controller
    {
        private readonly IScopeService _scope;
        private readonly IEvaluationService _evaluations;
        private readonly IScopeAdvisorService _advisor;
        private readonly IPromptService _prompts;

        public ScopeController(IScopeService scope, IEvaluationService evaluations, IScopeAdvisorService advisor, IPromptService prompts)
        {
            _scope = scope;
            _evaluations = evaluations;
            _advisor = advisor;
            _prompts = prompts;
        }

        public async Task<IActionResult> Index(long id, CancellationToken ct)
        {
            var evaluation = await _evaluations.GetAsync(id, ct);
            var scope = await _scope.GenerateAsync(id, ct) ?? throw new NotFoundException("التقييم المطلوب غير موجود.");

            // Mirrors ScopeService.UpdateItemAsync so the page only offers what the server will accept.
            var canEdit = User.IsAdmin()
                && (evaluation.ReviewerId == User.UserId()
                    || evaluation.Status is EvaluationStatus.Submitted or EvaluationStatus.Approved);

            return View(new ScopePageViewModel(evaluation, scope, canEdit, await _scope.PriceAsync(scope, ct),
                await _advisor.ListAsync(id, ct), await _prompts.PanelAsync(EvaluationDataset.DatasetKey, id, ct)));
        }

        /// <summary>Admin: asks the AI module for extra tasks. The generated tasks are never changed.</summary>
        [Authorize(Roles = AppRoles.Admin)]
        [HttpPost]
        public async Task<IActionResult> Suggest(long id, string? key, CancellationToken ct)
        {
            var added = await _advisor.SuggestAsync(id, key, ct);
            TempData[Alerts.Success] = added == 0
                ? "راجع النموذج التقييم ولم يجد مهامًا إضافية يوصي بها."
                : $"أضاف النموذج {added} توصية بمهام إضافية. راجعيها واقبلي المناسب منها.";
            return Redirect(Url.Action(nameof(Index), new { id }) + "#ai");
        }

        [Authorize(Roles = AppRoles.Admin)]
        [HttpPost]
        public async Task<IActionResult> Decide(long id, ScopeSuggestionStatus status, CancellationToken ct)
        {
            var evaluationId = await _advisor.DecideAsync(id, status, ct);
            return Redirect(Url.Action(nameof(Index), new { id = evaluationId }) + "#ai");
        }

        [Authorize(Roles = AppRoles.Admin)]
        [HttpPost]
        public async Task<IActionResult> UpdateItem(long id, [FromBody] UpdateScopeItemRequest request, CancellationToken ct)
        {
            await _scope.UpdateItemAsync(id, request, ct);
            return Json(new { saved = true });
        }
    }
}
