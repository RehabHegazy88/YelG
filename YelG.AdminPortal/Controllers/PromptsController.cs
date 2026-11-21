using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YelG.AdminPortal.Infrastructure;
using YelG.AdminPortal.Models;
using YelG.BLL.Services.Ai;
using YelG.BLL.ViewModel;
using YelG.Model.Auth;

namespace YelG.AdminPortal.Controllers
{
    /// <summary>Admin: the AI module's prompts (what each feature tells the model) and the log of its calls.</summary>
    [Authorize(Roles = AppRoles.Admin)]
    public class PromptsController : Controller
    {
        private readonly IPromptService _prompts;

        public PromptsController(IPromptService prompts) => _prompts = prompts;

        public async Task<IActionResult> Index(CancellationToken ct) =>
            View(new PromptsViewModel(await _prompts.ListTemplatesAsync(ct), await _prompts.ListRunsAsync(ct), _prompts.IsAvailable));

        [HttpPost]
        public async Task<IActionResult> Save(string key, PromptForm form, CancellationToken ct)
        {
            await _prompts.UpdateTemplateAsync(key, new UpdatePromptTemplateRequest(form.SystemPrompt, form.Instructions, form.IsActive), ct);
            TempData[Alerts.Success] = "تم حفظ القالب. يُستخدم النص الجديد من الطلب القادم.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> Reset(string key, CancellationToken ct)
        {
            await _prompts.ResetTemplateAsync(key, ct);
            TempData[Alerts.Success] = "أُعيد القالب إلى نصه الأصلي.";
            return RedirectToAction(nameof(Index));
        }
    }
}
