using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using YelG.AdminPortal.Infrastructure;
using YelG.AdminPortal.Models;
using YelG.BLL.Services.Companies;
using YelG.BLL.ViewModel;
using YelG.Model.Auth;

namespace YelG.AdminPortal.Controllers
{
    /// <summary>
    /// The client portal: a client account's view of its own company's file (shared minutes and documents,
    /// by permission). No action takes a company id: the company is always the signed-in account's.
    /// </summary>
    [Authorize(Roles = AppRoles.Client)]
    public class ClientPortalController : Controller
    {
        private readonly IClientPortalService _portal;

        public ClientPortalController(IClientPortalService portal) => _portal = portal;

        public async Task<IActionResult> Index(CancellationToken ct) => View(await _portal.GetAsync(ct));

        public async Task<IActionResult> Minutes(long id, CancellationToken ct) => View(await _portal.GetMinutesAsync(id, ct));

        public async Task<IActionResult> Download(long id, CancellationToken ct)
        {
            var document = await _portal.OpenDocumentAsync(id, ct);
            Response.Headers.XContentTypeOptions = "nosniff";
            return File(document.Content, document.ContentType, document.FileName);
        }

        [HttpPost]
        [RequestSizeLimit(CompanyFileType.MaxBytes + 1024 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = CompanyFileType.MaxBytes + 1024 * 1024)]
        public async Task<IActionResult> Upload(DocumentForm form, CancellationToken ct)
        {
            await using var stream = form.File?.OpenReadStream() ?? Stream.Null;
            await _portal.UploadDocumentAsync(
                new AddDocumentRequest(form.Title, form.Kind, form.Notes, form.File?.FileName ?? string.Empty, form.File?.Length ?? 0), stream, ct);
            TempData[Alerts.Success] = "تم رفع المستند ووصل إلى فريق YelG.";
            return RedirectToAction(nameof(Index));
        }
    }
}
