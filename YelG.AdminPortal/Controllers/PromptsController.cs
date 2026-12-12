using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YelG.AdminPortal.Infrastructure;
using YelG.AdminPortal.Models;
using YelG.BLL.Common;
using YelG.BLL.Services.Ai;
using YelG.BLL.ViewModel;
using YelG.Model.Auth;
using YelG.Model.Enums;

namespace YelG.AdminPortal.Controllers
{
    /// <summary>
    /// Admin: the AI module. Its settings (API key, model), its prompts (add, edit, link to a dataset, delete)
    /// and the log of its calls. Running a prompt on a record is <see cref="Run"/>, posted from that record's screen.
    /// </summary>
    [Authorize(Roles = AppRoles.Admin)]
    public class PromptsController : Controller
    {
        private readonly IPromptService _prompts;
        private readonly IAiSettingsService _settings;

        public PromptsController(IPromptService prompts, IAiSettingsService settings)
        {
            _prompts = prompts;
            _settings = settings;
        }

        public async Task<IActionResult> Index(CancellationToken ct) => View(new PromptsViewModel(
            await _prompts.ListTemplatesAsync(ct), await _prompts.ListRunsAsync(ct), await _settings.GetAsync(ct)));

        // ---------------- prompts ----------------

        public async Task<IActionResult> New(CancellationToken ct) =>
            View("Edit", new PromptEditViewModel(null, _prompts.Datasets, (await _settings.GetAsync(ct)).Models));

        public async Task<IActionResult> Edit(string id, CancellationToken ct)
        {
            var template = (await _prompts.ListTemplatesAsync(ct)).FirstOrDefault(t => t.Key == id);
            if (template is null) return NotFound();
            return View(new PromptEditViewModel(template, _prompts.Datasets, (await _settings.GetAsync(ct)).Models));
        }

        [HttpPost]
        public async Task<IActionResult> Save(string? id, PromptForm form, CancellationToken ct)
        {
            var request = new SavePromptRequest(form.Title, form.Description, form.Dataset, form.OutputKind, form.Model,
                form.SystemPrompt, form.Instructions, form.IsActive);
            if (string.IsNullOrEmpty(id)) await _prompts.CreateAsync(request, ct);
            else await _prompts.UpdateAsync(id, request, ct);
            TempData[Alerts.Success] = "تم حفظ الـprompt. يظهر في شاشة بياناته ويُستخدم نصه من الطلب القادم.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> Delete(string id, CancellationToken ct)
        {
            await _prompts.DeleteAsync(id, ct);
            TempData[Alerts.Success] = "تم حذف الـprompt. ما كتبه سابقًا يبقى محفوظًا مع سجلاته.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> Reset(string id, CancellationToken ct)
        {
            await _prompts.ResetAsync(id, ct);
            TempData[Alerts.Success] = "أُعيد الـprompt إلى نصه الأصلي.";
            return RedirectToAction(nameof(Index));
        }

        /// <summary>Runs a text prompt on a record and returns to that record's screen.</summary>
        [HttpPost]
        public async Task<IActionResult> Run(string id, long entityId, string? returnUrl, CancellationToken ct)
        {
            await _prompts.RunTextAsync(id, entityId, ct);
            TempData[Alerts.Success] = "اكتمل التحليل وحُفظ مع السجل.";
            return Url.IsLocalUrl(returnUrl) ? Redirect(returnUrl!) : RedirectToAction(nameof(Index));
        }

        // ---------------- settings ----------------

        public async Task<IActionResult> Settings(CancellationToken ct) => View(await _settings.GetAsync(ct));

        [HttpPost]
        public async Task<IActionResult> Settings(AiSettingsForm form, CancellationToken ct)
        {
            await _settings.UpdateAsync(new SaveAiSettingsRequest(form.ApiKey, form.RemoveKey, form.Model, form.MaxTokens), ct);
            TempData[Alerts.Success] = "تم حفظ الإعدادات.";
            return RedirectToAction(nameof(Settings));
        }

        [HttpPost]
        public async Task<IActionResult> Test(CancellationToken ct)
        {
            TempData[Alerts.Success] = await _settings.TestAsync(ct);
            return RedirectToAction(nameof(Settings));
        }
    }
}
