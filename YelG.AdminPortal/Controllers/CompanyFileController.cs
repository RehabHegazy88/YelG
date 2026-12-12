using Microsoft.AspNetCore.Mvc;
using YelG.AdminPortal.Infrastructure;
using YelG.AdminPortal.Models;
using YelG.BLL.Services.Companies;
using YelG.BLL.ViewModel;

namespace YelG.AdminPortal.Controllers
{
    /// <summary>
    /// The company's file (profile, founders and shareholders, documents, evaluations, problems and
    /// recommendations) and its meetings with their minutes. The service decides who may open a company's
    /// file: Admins and the company's reviewers.
    /// </summary>
    public class CompanyFileController : Controller
    {
        private readonly ICompanyFileService _files;
        private readonly YelG.BLL.Services.Ai.IPromptService _prompts;
        private readonly ICompanyUserService _companyUsers;
        private readonly YelG.BLL.Services.Evaluations.IEvaluationInsightsService _insights;
        private readonly YelG.BLL.Services.Users.IUserAdminService _staff;

        public CompanyFileController(ICompanyFileService files, YelG.BLL.Services.Ai.IPromptService prompts, ICompanyUserService companyUsers,
            YelG.BLL.Services.Evaluations.IEvaluationInsightsService insights, YelG.BLL.Services.Users.IUserAdminService staff)
        {
            _files = files;
            _prompts = prompts;
            _companyUsers = companyUsers;
            _insights = insights;
            _staff = staff;
        }

        public async Task<IActionResult> Index(long id, string? tab, CancellationToken ct)
        {
            var file = await _files.GetAsync(id, ct);
            var current = CompanyFileTabs.Normalize(tab);
            var ai = current == CompanyFileTabs.Ai
                ? await _prompts.PanelAsync(YelG.BLL.Services.Ai.CompanyDataset.DatasetKey, id, ct)
                : null;
            if (current == CompanyFileTabs.Users && !User.IsAdmin()) current = CompanyFileTabs.Profile;
            var users = current == CompanyFileTabs.Users ? await _companyUsers.ListAsync(id, ct) : null;
            var comparison = current == CompanyFileTabs.Evaluations ? await _insights.CompareAsync(id, ct) : null;
            var staff = current == CompanyFileTabs.Evaluations && User.IsAdmin()
                ? (await _staff.ListAsync(ct)).Where(u => u.IsActive).ToList()
                : null;
            return View(new CompanyFilePageViewModel(file, current, ai, users, comparison, staff));
        }

        // ---------------- the client's own accounts (Admins) ----------------

        [HttpPost]
        public async Task<IActionResult> AddUser(long id, CompanyUserForm form, CancellationToken ct)
        {
            await _companyUsers.CreateAsync(id, ToRequest(form), ct);
            return Back(id, CompanyFileTabs.Users, "أُنشئ الحساب. أرسلي للمستخدم اسم الدخول وكلمة المرور المبدئية؛ سيُطلب منه تغييرها عند أول دخول.");
        }

        [HttpPost]
        public async Task<IActionResult> SaveUser(long id, CompanyUserForm form, CancellationToken ct) =>
            Back(await _companyUsers.UpdateAsync(id, ToRequest(form), ct), CompanyFileTabs.Users, "تم حفظ حساب المستخدم.");

        private static SaveCompanyUserRequest ToRequest(CompanyUserForm form) => new(
            form.UserName, form.DisplayName, form.Password, form.IsActive, form.CanViewMeetings, form.CanViewDocuments, form.CanUploadDocuments);

        // ---------------- what the client may see ----------------

        [HttpPost]
        public async Task<IActionResult> ShareDocument(long id, bool share, CancellationToken ct) =>
            Back(await _files.ShareDocumentAsync(id, share, ct), CompanyFileTabs.Documents, share ? "المستند متاح الآن لمستخدمي العميل." : "حُجب المستند عن العميل.");

        [HttpPost]
        public async Task<IActionResult> ShareMeeting(long id, bool share, CancellationToken ct)
        {
            await _files.ShareMeetingAsync(id, share, ct);
            TempData[Alerts.Success] = share ? "المحضر متاح الآن لمستخدمي العميل." : "حُجب المحضر عن العميل.";
            return RedirectToAction(nameof(Minutes), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> Profile(long id, ProfileForm form, CancellationToken ct)
        {
            await _files.UpdateProfileAsync(id, new SaveProfileRequest(form.LegalForm, form.CommercialRegistrationNo, form.TaxRegistrationNo,
                form.FoundedYear, form.Address, form.Website, form.ContactName, form.ContactPhone, form.ContactEmail, form.Overview), ct);
            return Back(id, CompanyFileTabs.Profile, "تم حفظ بيانات الشركة.");
        }

        // ---------------- founders and shareholders ----------------

        [HttpPost]
        public async Task<IActionResult> Partner(long id, long? partnerId, PartnerForm form, CancellationToken ct)
        {
            await _files.SavePartnerAsync(id, partnerId, new SavePartnerRequest(form.Name, form.Position, form.IsFounder, form.SharePercent, form.Notes), ct);
            return Back(id, CompanyFileTabs.Partners, "تم الحفظ.");
        }

        [HttpPost]
        public async Task<IActionResult> DeletePartner(long id, CancellationToken ct) =>
            Back(await _files.DeletePartnerAsync(id, ct), CompanyFileTabs.Partners, "تم الحذف.");

        // ---------------- documents ----------------

        [HttpPost]
        [RequestSizeLimit(CompanyFileType.MaxBytes + 1024 * 1024)]
        [RequestFormLimits(MultipartBodyLengthLimit = CompanyFileType.MaxBytes + 1024 * 1024)]
        public async Task<IActionResult> Upload(long id, DocumentForm form, CancellationToken ct)
        {
            await using var stream = form.File?.OpenReadStream() ?? Stream.Null;
            await _files.AddDocumentAsync(id,
                new AddDocumentRequest(form.Title, form.Kind, form.Notes, form.File?.FileName ?? string.Empty, form.File?.Length ?? 0,
                    form.ShareWithClient), stream, ct);
            return Back(id, CompanyFileTabs.Documents, "تم إرفاق المستند.");
        }

        /// <summary>The only way to a stored document: checked against the user, and always a download.</summary>
        public async Task<IActionResult> Download(long id, CancellationToken ct)
        {
            var document = await _files.OpenDocumentAsync(id, ct);
            Response.Headers.XContentTypeOptions = "nosniff";
            return File(document.Content, document.ContentType, document.FileName);
        }

        [HttpPost]
        public async Task<IActionResult> DeleteDocument(long id, CancellationToken ct) =>
            Back(await _files.DeleteDocumentAsync(id, ct), CompanyFileTabs.Documents, "تم حذف المستند.");

        // ---------------- problems and recommendations ----------------

        [HttpPost]
        public async Task<IActionResult> Issue(long id, long? issueId, IssueForm form, CancellationToken ct)
        {
            await _files.SaveIssueAsync(id, issueId, new SaveIssueRequest(form.Problem, form.Recommendation, form.Status), ct);
            return Back(id, CompanyFileTabs.Issues, "تم الحفظ.");
        }

        [HttpPost]
        public async Task<IActionResult> DeleteIssue(long id, CancellationToken ct) =>
            Back(await _files.DeleteIssueAsync(id, ct), CompanyFileTabs.Issues, "تم الحذف.");

        // ---------------- meetings ----------------

        /// <summary>The form for a new meeting (<paramref name="meetingId"/> null) or an existing one.</summary>
        public async Task<IActionResult> Meeting(long id, long? meetingId, CancellationToken ct)
        {
            var file = await _files.GetAsync(id, ct);
            MeetingItem? meeting = null;
            if (meetingId is { } existing)
            {
                meeting = file.Meetings.FirstOrDefault(m => m.Id == existing);
                if (meeting is null) return NotFound();
            }
            return View(new MeetingFormViewModel(file.Id, file.Name, meeting, file.Profile.ContactName, file.Profile.ContactEmail));
        }

        [HttpPost]
        public async Task<IActionResult> Meeting(long id, long? meetingId, MeetingForm form, CancellationToken ct)
        {
            var saved = await _files.SaveMeetingAsync(id, meetingId, new SaveMeetingRequest(
                form.HeldAt, form.Place, form.Subject, form.Summary, form.Decisions,
                form.Attendees.Select(a => new AttendeeInput(a.Side, a.Name, a.Title, a.Email)).ToList()), ct);
            TempData[Alerts.Success] = "تم حفظ محضر الاجتماع.";
            return RedirectToAction(nameof(Minutes), new { id = saved });
        }

        /// <summary>The minutes as a page made for printing (or saving as PDF from the browser).</summary>
        public async Task<IActionResult> Minutes(long id, CancellationToken ct) => View(await _files.GetMinutesAsync(id, ct));

        [HttpPost]
        public async Task<IActionResult> SendMinutes(long id, SendMinutesForm form, CancellationToken ct)
        {
            var recipients = form.Recipients.Append(form.More ?? string.Empty).ToList();
            await _files.SendMinutesAsync(id, recipients, ct);
            TempData[Alerts.Success] = "تم إرسال المحضر بالبريد الإلكتروني.";
            return RedirectToAction(nameof(Minutes), new { id });
        }

        [HttpPost]
        public async Task<IActionResult> DeleteMeeting(long id, CancellationToken ct) =>
            Back(await _files.DeleteMeetingAsync(id, ct), CompanyFileTabs.Meetings, "تم حذف محضر الاجتماع.");

        private IActionResult Back(long companyId, string tab, string message)
        {
            TempData[Alerts.Success] = message;
            return RedirectToAction(nameof(Index), new { id = companyId, tab });
        }
    }
}
