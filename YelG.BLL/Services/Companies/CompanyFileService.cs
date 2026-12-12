using System.Net.Mail;
using YelG.BLL.Common;
using YelG.BLL.IRepository;
using YelG.BLL.Services.Evaluations;
using YelG.BLL.ViewModel;
using YelG.DAL.Abstractions;
using YelG.Model.Companies;
using YelG.Model.Enums;
using YelG.Model.Evaluations;

namespace YelG.BLL.Services.Companies
{
    public sealed class CompanyFileService : ICompanyFileService
    {
        private const int MaxAttendees = 40;
        private const int MaxRecipients = 20;

        private readonly ICompanyFileRepository _files;
        private readonly IEvaluationService _evaluations;
        private readonly ICompanyFileStore _store;
        private readonly IMinutesMailer _mailer;
        private readonly IActivityLogRepository _log;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;
        private readonly TimeProvider _clock;

        public CompanyFileService(
            ICompanyFileRepository files,
            IEvaluationService evaluations,
            ICompanyFileStore store,
            IMinutesMailer mailer,
            IActivityLogRepository log,
            IUnitOfWork unitOfWork,
            ICurrentUser currentUser,
            TimeProvider clock)
        {
            _files = files;
            _evaluations = evaluations;
            _store = store;
            _mailer = mailer;
            _log = log;
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
            _clock = clock;
        }

        // ---------------- reading ----------------

        public async Task<CompanyFile> GetAsync(long companyId, CancellationToken ct = default)
        {
            await RequireAccessAsync(companyId, ct);
            var company = await _files.GetFileAsync(companyId, ct) ?? throw NoCompany();

            // The evaluation service already limits a reviewer to their own evaluations.
            var evaluations = _currentUser.IsAdmin ? await _evaluations.ListAllAsync(ct) : await _evaluations.ListMineAsync(ct);

            var partners = company.Partners
                .OrderByDescending(p => p.SharePercent ?? 0).ThenBy(p => p.Name)
                .Select(p => new PartnerItem(p.Id, p.Name, p.Position, p.IsFounder, p.SharePercent, p.Notes))
                .ToList();

            return new CompanyFile(
                company.Id, company.Name, company.ActivityId, company.Activity.ArabicName,
                new CompanyProfile(company.LegalForm, company.CommercialRegistrationNo, company.TaxRegistrationNo, company.FoundedYear,
                    company.Address, company.Website, company.ContactName, company.ContactPhone, company.ContactEmail, company.Overview),
                partners,
                partners.Sum(p => p.SharePercent ?? 0),
                company.Documents
                    .OrderBy(d => d.Kind).ThenByDescending(d => d.AddedDate)
                    .Select(d => new DocumentItem(d.Id, d.Title, d.Kind, d.FileName, d.SizeBytes, d.Notes, d.AddedBy.DisplayName, d.AddedDate.AsUtc(),
                        d.IsSharedWithClient, d.UploadedByClient))
                    .ToList(),
                company.Issues
                    .OrderBy(i => i.Status).ThenByDescending(i => i.AddedDate)
                    .Select(i => new IssueItem(i.Id, i.Problem, i.Recommendation, i.Status, i.LastModifiedDate.AsUtc()))
                    .ToList(),
                company.Meetings.OrderByDescending(m => m.HeldAt).Select(ToItem).ToList(),
                evaluations.Where(e => e.CompanyId == companyId).ToList(),
                CanEdit: true,
                CanDelete: _currentUser.IsAdmin,
                CanSendMinutes: _mailer.IsConfigured,
                company.Status, company.StatusChangedAt, company.StatusNote, company.IsArchived);
        }

        public async Task<MeetingMinutes> GetMinutesAsync(long meetingId, CancellationToken ct = default)
        {
            var meeting = await _files.GetMeetingAsync(meetingId, ct) ?? throw NoMeeting();
            await RequireAccessAsync(meeting.CompanyId, ct);
            return ToMinutes(meeting);
        }

        // ---------------- profile ----------------

        public async Task UpdateProfileAsync(long companyId, SaveProfileRequest request, CancellationToken ct = default)
        {
            await RequireAccessAsync(companyId, ct);
            var company = await _files.GetCompanyAsync(companyId, ct) ?? throw NoCompany();

            var year = Labels.CairoToday(_clock.GetUtcNow()).Year;
            if (request.FoundedYear is { } founded && (founded < 1800 || founded > year))
                throw new BusinessRuleException($"سنة التأسيس يجب أن تكون بين 1800 و{year}.");

            var website = Text.Clean(request.Website, 200);
            if (website.Length > 0 && !IsHttpLink(website))
                throw new BusinessRuleException("اكتبي عنوان الموقع كاملًا، مثل https://example.com.");

            var email = Text.Clean(request.ContactEmail, 200);
            if (email.Length > 0 && !IsEmail(email))
                throw new BusinessRuleException("البريد الإلكتروني لمسؤول التواصل غير صحيح.");

            company.LegalForm = Text.Clean(request.LegalForm, 80);
            company.CommercialRegistrationNo = Text.Clean(request.CommercialRegistrationNo, 40);
            company.TaxRegistrationNo = Text.Clean(request.TaxRegistrationNo, 40);
            company.FoundedYear = request.FoundedYear;
            company.Address = Text.Clean(request.Address, 300);
            company.Website = website;
            company.ContactName = Text.Clean(request.ContactName, 120);
            company.ContactPhone = Text.Clean(request.ContactPhone, 40);
            company.ContactEmail = email;
            company.Overview = Text.CleanMultiline(request.Overview, 2000);

            _log.Add("COMPANY_PROFILE_UPDATED", $"تحديث بيانات ملف الشركة: {company.Name}");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        // ---------------- founders and shareholders ----------------

        public async Task SavePartnerAsync(long companyId, long? partnerId, SavePartnerRequest request, CancellationToken ct = default)
        {
            await RequireAccessAsync(companyId, ct);
            var company = await _files.GetCompanyAsync(companyId, ct) ?? throw NoCompany();

            var name = Text.Clean(request.Name, 150);
            if (name.Length < 2) throw new BusinessRuleException("اكتبي اسم المؤسس أو المساهم.");
            if (request.SharePercent is { } share && (share <= 0 || share > 100))
                throw new BusinessRuleException("نسبة الملكية يجب أن تكون أكبر من صفر ولا تزيد على 100%.");
            if (!request.IsFounder && request.SharePercent is null)
                throw new BusinessRuleException("حددي أنه مؤسس، أو اكتبي نسبة ملكيته.");

            var partners = await _files.GetPartnersAsync(companyId, ct);
            CompanyPartner partner;
            if (partnerId is { } id)
            {
                partner = partners.FirstOrDefault(p => p.Id == id) ?? throw new NotFoundException("هذا الاسم غير موجود في ملف الشركة.");
            }
            else
            {
                partner = new CompanyPartner { CompanyId = companyId };
                _files.Add(partner);
            }

            var others = partners.Where(p => !ReferenceEquals(p, partner)).Sum(p => p.SharePercent ?? 0);
            if (others + (request.SharePercent ?? 0) > 100)
                throw new BusinessRuleException($"مجموع نسب الملكية سيتجاوز 100% (المسجل لباقي المساهمين {others:0.##}%).");

            partner.Name = name;
            partner.Position = Text.Clean(request.Position, 120);
            partner.IsFounder = request.IsFounder;
            partner.SharePercent = request.SharePercent is { } value ? Math.Round(value, 2) : null;
            partner.Notes = Text.CleanMultiline(request.Notes, 1000);

            _log.Add("COMPANY_PARTNER_SAVED", $"{(partnerId is null ? "إضافة" : "تعديل")} مؤسس/مساهم في {company.Name}: {name}");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        public async Task<long> DeletePartnerAsync(long partnerId, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var partner = await _files.GetPartnerAsync(partnerId, ct) ?? throw new NotFoundException("هذا الاسم غير موجود في ملف الشركة.");
            _files.Remove(partner);
            _log.Add("COMPANY_PARTNER_DELETED", $"حذف مؤسس/مساهم: {partner.Name}");
            await _unitOfWork.SaveChangesAsync(ct);
            return partner.CompanyId;
        }

        // ---------------- documents ----------------

        public async Task AddDocumentAsync(long companyId, AddDocumentRequest request, Stream content, CancellationToken ct = default)
        {
            await RequireAccessAsync(companyId, ct);
            var company = await _files.GetCompanyAsync(companyId, ct) ?? throw NoCompany();

            var (document, stored) = await PrepareDocumentAsync(companyId, request, content, _store, ct);
            document.IsSharedWithClient = request.ShareWithClient;
            try
            {
                _files.Add(document);
                _log.Add("COMPANY_DOCUMENT_ADDED", $"إرفاق مستند في ملف {company.Name}: {document.Title}" +
                    (document.IsSharedWithClient ? " (متاح للعميل)" : ""));
                await _unitOfWork.SaveChangesAsync(ct);
            }
            catch
            {
                _store.Delete(stored);
                throw;
            }
        }

        /// <summary>
        /// Checks an upload (size, real type), stores the file and returns the document row, not yet added.
        /// Shared with the client portal's upload. The caller deletes <c>Stored</c> if saving the row fails.
        /// </summary>
        internal static async Task<(CompanyDocument Document, string Stored)> PrepareDocumentAsync(
            long companyId, AddDocumentRequest request, Stream content, ICompanyFileStore store, CancellationToken ct)
        {
            if (request.Length <= 0) throw new BusinessRuleException("اختاري الملف المراد إرفاقه.");
            if (request.Length > CompanyFileType.MaxBytes)
                throw new BusinessRuleException($"حجم الملف أكبر من {CompanyFileType.MaxBytes / (1024 * 1024)} ميجابايت.");
            if (!Enum.IsDefined(request.Kind)) throw new BusinessRuleException("نوع المستند غير صالح.");

            var head = new byte[8];
            var read = await content.ReadAtLeastAsync(head, head.Length, throwOnEndOfStream: false, ct);
            content.Position = 0;
            var type = CompanyFileType.Detect(head.AsSpan(0, read), request.FileName)
                ?? throw new BusinessRuleException("نوع الملف غير مسموح. المقبول: PDF و Word و Excel و PowerPoint وصور JPG/PNG.");

            var fileName = CleanFileName(request.FileName, type.Extension);
            var title = Text.Clean(request.Title, 200);
            if (title.Length == 0) title = Path.GetFileNameWithoutExtension(fileName);

            var stored = await store.SaveAsync(content, type.Extension, ct);
            return (new CompanyDocument
            {
                CompanyId = companyId, Title = title, Kind = request.Kind, FileName = fileName, StoredName = stored,
                ContentType = type.ContentType, SizeBytes = request.Length, Notes = Text.CleanMultiline(request.Notes, 1000)
            }, stored);
        }

        /// <summary>Lets the company's own users see a document (client portal), or hides it from them again.</summary>
        public async Task<long> ShareDocumentAsync(long documentId, bool share, CancellationToken ct = default)
        {
            var document = await _files.GetDocumentAsync(documentId, ct) ?? throw NoDocument();
            await RequireAccessAsync(document.CompanyId, ct);
            document.IsSharedWithClient = share;
            _log.Add("COMPANY_SHARE", $"{(share ? "إتاحة مستند للعميل" : "حجب مستند عن العميل")} ({document.Company.Name}): {document.Title}");
            await _unitOfWork.SaveChangesAsync(ct);
            return document.CompanyId;
        }

        /// <summary>Lets the company's own users read a meeting's minutes (client portal), or hides them again.</summary>
        public async Task ShareMeetingAsync(long meetingId, bool share, CancellationToken ct = default)
        {
            var meeting = await _files.GetMeetingAsync(meetingId, ct) ?? throw NoMeeting();
            await RequireAccessAsync(meeting.CompanyId, ct);
            meeting.IsSharedWithClient = share;
            _log.Add("COMPANY_SHARE", $"{(share ? "إتاحة محضر للعميل" : "حجب محضر عن العميل")}: رقم {meeting.Number} مع {meeting.Company.Name}");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        public async Task<DocumentDownload> OpenDocumentAsync(long documentId, CancellationToken ct = default)
        {
            var document = await _files.GetDocumentAsync(documentId, ct) ?? throw NoDocument();
            await RequireAccessAsync(document.CompanyId, ct);
            var stream = _store.OpenRead(document.StoredName)
                ?? throw new NotFoundException("ملف المستند غير موجود على الخادم. أعيدي إرفاقه.");

            _log.Add("COMPANY_DOCUMENT_DOWNLOADED", $"تنزيل مستند من ملف {document.Company.Name}: {document.Title}");
            await _unitOfWork.SaveChangesAsync(ct);
            return new DocumentDownload(stream, document.FileName, document.ContentType);
        }

        public async Task<long> DeleteDocumentAsync(long documentId, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var document = await _files.GetDocumentAsync(documentId, ct) ?? throw NoDocument();
            _files.Remove(document);   // the file stays in the store, like every soft-deleted row
            _log.Add("COMPANY_DOCUMENT_DELETED", $"حذف مستند من ملف {document.Company.Name}: {document.Title}");
            await _unitOfWork.SaveChangesAsync(ct);
            return document.CompanyId;
        }

        // ---------------- problems and recommendations ----------------

        public async Task SaveIssueAsync(long companyId, long? issueId, SaveIssueRequest request, CancellationToken ct = default)
        {
            await RequireAccessAsync(companyId, ct);
            var company = await _files.GetCompanyAsync(companyId, ct) ?? throw NoCompany();

            var problem = Text.CleanMultiline(request.Problem, 2000);
            if (problem.Length < 3) throw new BusinessRuleException("اكتبي المشكلة أو الملاحظة.");
            if (!Enum.IsDefined(request.Status)) throw new BusinessRuleException("حالة غير صالحة.");

            CompanyIssue issue;
            if (issueId is { } id)
            {
                issue = await _files.GetIssueAsync(id, ct) ?? throw NoIssue();
                if (issue.CompanyId != companyId) throw NoIssue();
            }
            else
            {
                issue = new CompanyIssue { CompanyId = companyId };
                _files.Add(issue);
            }

            issue.Problem = problem;
            issue.Recommendation = Text.CleanMultiline(request.Recommendation, 2000);
            issue.Status = request.Status;

            _log.Add("COMPANY_ISSUE_SAVED", $"{(issueId is null ? "إضافة" : "تعديل")} مشكلة/توصية في ملف {company.Name}");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        public async Task<long> DeleteIssueAsync(long issueId, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var issue = await _files.GetIssueAsync(issueId, ct) ?? throw NoIssue();
            _files.Remove(issue);
            _log.Add("COMPANY_ISSUE_DELETED", $"حذف مشكلة/توصية من ملف {issue.Company.Name}");
            await _unitOfWork.SaveChangesAsync(ct);
            return issue.CompanyId;
        }

        // ---------------- meetings ----------------

        public async Task<long> SaveMeetingAsync(long companyId, long? meetingId, SaveMeetingRequest request, CancellationToken ct = default)
        {
            await RequireAccessAsync(companyId, ct);
            var company = await _files.GetCompanyAsync(companyId, ct) ?? throw NoCompany();

            if (request.HeldAtCairo is not { } local) throw new BusinessRuleException("حددي تاريخ الاجتماع ووقته.");
            var heldAt = Labels.FromCairo(local);
            if (heldAt > _clock.GetUtcNow().AddDays(1))
                throw new BusinessRuleException("المحضر يُسجَّل لاجتماع انعقد بالفعل؛ التاريخ المدخل في المستقبل.");

            var subject = Text.Clean(request.Subject, 200);
            if (subject.Length < 3) throw new BusinessRuleException("اكتبي موضوع الاجتماع.");
            var summary = Text.CleanMultiline(request.Summary, 8000);
            if (summary.Length < 10) throw new BusinessRuleException("اكتبي ملخص ما دار في الاجتماع.");

            var attendees = new List<MeetingAttendee>();
            foreach (var input in request.Attendees.Take(MaxAttendees))
            {
                var name = Text.Clean(input.Name, 150);
                if (name.Length == 0) continue;   // an empty row of the form
                if (!Enum.IsDefined(input.Side)) throw new BusinessRuleException("جهة الحضور غير صالحة.");
                var email = Text.Clean(input.Email, 200);
                if (email.Length > 0 && !IsEmail(email))
                    throw new BusinessRuleException($"البريد الإلكتروني للحاضر «{name}» غير صحيح.");
                attendees.Add(new MeetingAttendee
                {
                    Side = input.Side, Name = name, Title = Text.Clean(input.Title, 120), Email = email, SortOrder = attendees.Count + 1
                });
            }
            if (attendees.All(a => a.Side != MeetingSide.Company))
                throw new BusinessRuleException("أضيفي حاضرًا واحدًا على الأقل من الشركة.");
            if (attendees.All(a => a.Side != MeetingSide.Yelg))
                throw new BusinessRuleException("أضيفي حاضرًا واحدًا على الأقل من فريق YelG.");

            Meeting meeting;
            if (meetingId is { } id)
            {
                meeting = await _files.GetMeetingAsync(id, ct) ?? throw NoMeeting();
                if (meeting.CompanyId != companyId) throw NoMeeting();
                meeting.Attendees.Clear();   // replaced as a whole; the rows are deleted on save
            }
            else
            {
                meeting = new Meeting { CompanyId = companyId, Number = await _files.NextMeetingNumberAsync(companyId, ct) };
                _files.Add(meeting);
            }

            meeting.HeldAt = heldAt;
            meeting.Place = Text.Clean(request.Place, 200);
            meeting.Subject = subject;
            meeting.Summary = summary;
            meeting.Decisions = Text.CleanMultiline(request.Decisions, 4000);
            foreach (var attendee in attendees) meeting.Attendees.Add(attendee);

            _log.Add("MEETING_SAVED", $"{(meetingId is null ? "تسجيل" : "تعديل")} محضر اجتماع رقم {meeting.Number} مع {company.Name}: {subject}");
            await _unitOfWork.SaveChangesAsync(ct);
            return meeting.Id;
        }

        public async Task<long> DeleteMeetingAsync(long meetingId, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var meeting = await _files.GetMeetingAsync(meetingId, ct) ?? throw NoMeeting();
            _files.Remove(meeting);
            _log.Add("MEETING_DELETED", $"حذف محضر اجتماع رقم {meeting.Number} مع {meeting.Company.Name}");
            await _unitOfWork.SaveChangesAsync(ct);
            return meeting.CompanyId;
        }

        public async Task SendMinutesAsync(long meetingId, IReadOnlyList<string> recipients, CancellationToken ct = default)
        {
            var meeting = await _files.GetMeetingAsync(meetingId, ct) ?? throw NoMeeting();
            await RequireAccessAsync(meeting.CompanyId, ct);
            if (!_mailer.IsConfigured)
                throw new BusinessRuleException("خادم البريد غير مُعَدّ بعد، فلا يمكن إرسال المحضر. يمكنك طباعته أو حفظه PDF.");

            var to = recipients
                .SelectMany(r => (r ?? string.Empty).Split(new[] { ',', ';', '\n', ' ' }, StringSplitOptions.RemoveEmptyEntries))
                .Select(r => r.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();
            if (to.Count == 0) throw new BusinessRuleException("حددي مستلمًا واحدًا على الأقل.");
            if (to.Count > MaxRecipients) throw new BusinessRuleException($"الحد الأقصى {MaxRecipients} مستلمًا في المرة الواحدة.");
            if (to.FirstOrDefault(r => !IsEmail(r)) is { } bad)
                throw new BusinessRuleException($"عنوان بريد غير صحيح: {bad}");

            await _mailer.SendAsync(MinutesEmailBuilder.Build(ToMinutes(meeting), to), ct);

            meeting.SentAt = _clock.GetUtcNow();
            meeting.SentTo = string.Join("; ", to);
            _log.Add("MEETING_MINUTES_SENT", $"إرسال محضر اجتماع رقم {meeting.Number} مع {meeting.Company.Name} إلى {to.Count} مستلم");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        // ---------------- helpers ----------------

        /// <summary>Admins, and users who evaluate this company.</summary>
        private async Task RequireAccessAsync(long companyId, CancellationToken ct)
        {
            var userId = _currentUser.RequireUserId();
            if (_currentUser.IsAdmin) return;
            if (!await _files.IsReviewerAsync(companyId, userId, ct))
                throw new ForbiddenException("ملف هذه الشركة متاح للـAdmin ولمقيمي الشركة فقط.");
        }

        private MeetingMinutes ToMinutes(Meeting meeting) => new(
            meeting.CompanyId, meeting.Company.Name, meeting.Company.Activity.ArabicName, ToItem(meeting),
            CanEdit: true, CanSend: _mailer.IsConfigured);

        internal static MeetingItem ToItem(Meeting m) => new(
            m.Id, m.Number, m.HeldAt, m.Place, m.Subject, m.Summary, m.Decisions,
            m.Attendees.OrderBy(a => a.Side).ThenBy(a => a.SortOrder)
                .Select(a => new AttendeeItem(a.Side, a.Name, a.Title, a.Email)).ToList(),
            m.SentAt, m.SentTo, m.IsSharedWithClient);

        private static bool IsEmail(string value) =>
            value.Length <= 200 && !value.Contains(' ') && MailAddress.TryCreate(value, out var address)
            && address.Address == value && address.Host.Contains('.');

        private static bool IsHttpLink(string value) =>
            Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp);

        /// <summary>The name without folders or characters that break a download header; keeps the real extension.</summary>
        private static string CleanFileName(string fileName, string extension)
        {
            var name = Path.GetFileNameWithoutExtension(fileName.Replace('\\', '/').Split('/')[^1]);
            name = new string(name.Where(c => !char.IsControl(c) && c is not '"' and not ';').ToArray()).Trim();
            if (name.Length > 200) name = name[..200];
            return (name.Length == 0 ? "document" : name) + extension;
        }

        private static NotFoundException NoCompany() => new("الشركة المطلوبة غير موجودة.");
        private static NotFoundException NoMeeting() => new("محضر الاجتماع المطلوب غير موجود.");
        private static NotFoundException NoDocument() => new("المستند المطلوب غير موجود.");
        private static NotFoundException NoIssue() => new("هذه الملاحظة غير موجودة في ملف الشركة.");
    }
}
