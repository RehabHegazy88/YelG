using Microsoft.AspNetCore.Identity;
using YelG.BLL.Common;
using YelG.BLL.IRepository;
using YelG.BLL.ViewModel;
using YelG.DAL.Abstractions;
using YelG.Model.Auth;
using YelG.Model.Companies;

namespace YelG.BLL.Services.Companies
{
    /// <summary>
    /// Admin: the accounts of a client company's own people. Such an account signs in to the client portal
    /// only and sees, of its company's file, only what its permissions allow.
    /// </summary>
    public interface ICompanyUserService
    {
        Task<List<CompanyUserItem>> ListAsync(long companyId, CancellationToken ct = default);

        Task<long> CreateAsync(long companyId, SaveCompanyUserRequest request, CancellationToken ct = default);

        /// <summary>Name, permissions, active flag and optionally a new temporary password. Returns the company's id.</summary>
        Task<long> UpdateAsync(long userId, SaveCompanyUserRequest request, CancellationToken ct = default);
    }

    public sealed class CompanyUserService : ICompanyUserService
    {
        private readonly UserManager<User> _userManager;
        private readonly IUserRepository _users;
        private readonly ICompanyRepository _companies;
        private readonly IActivityLogRepository _log;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public CompanyUserService(UserManager<User> userManager, IUserRepository users, ICompanyRepository companies,
            IActivityLogRepository log, IUnitOfWork unitOfWork, ICurrentUser currentUser)
        {
            _userManager = userManager;
            _users = users;
            _companies = companies;
            _log = log;
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        public async Task<List<CompanyUserItem>> ListAsync(long companyId, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            return (await _users.ListByCompanyAsync(companyId, ct)).Select(u => new CompanyUserItem(
                u.Id, u.UserName ?? string.Empty, u.DisplayName, u.IsActive, u.MustChangePassword,
                u.ClientCanViewMeetings, u.ClientCanViewDocuments, u.ClientCanUploadDocuments)).ToList();
        }

        public async Task<long> CreateAsync(long companyId, SaveCompanyUserRequest request, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var company = await _companies.GetAsync(companyId, ct) ?? throw new NotFoundException("الشركة المطلوبة غير موجودة.");

            var userName = Text.Clean(request.UserName, 80);
            var displayName = Text.Clean(request.DisplayName, 100);
            if (userName.Length < 2) throw new BusinessRuleException("اسم المستخدم يجب أن يكون حرفين على الأقل.");
            if (string.IsNullOrEmpty(request.Password)) throw new BusinessRuleException("أدخلي كلمة مرور مبدئية؛ يغيّرها المستخدم عند أول دخول.");
            RequireSomePermission(request);

            var user = new User
            {
                UserName = userName,
                DisplayName = displayName.Length > 0 ? displayName : userName,
                IsActive = request.IsActive,
                MustChangePassword = true,   // the admin chose this password
                CompanyId = companyId,
                ClientCanViewMeetings = request.CanViewMeetings,
                ClientCanViewDocuments = request.CanViewDocuments || request.CanUploadDocuments,
                ClientCanUploadDocuments = request.CanUploadDocuments
            };
            IdentityErrors.ThrowIfFailed(await _userManager.CreateAsync(user, request.Password));
            IdentityErrors.ThrowIfFailed(await _userManager.AddToRoleAsync(user, AppRoles.Client));

            _log.Add("COMPANY_USER_SAVED", $"إضافة مستخدم عميل لشركة {company.Name}: {userName} ({Describe(user)})");
            await _unitOfWork.SaveChangesAsync(ct);
            return user.Id;
        }

        public async Task<long> UpdateAsync(long userId, SaveCompanyUserRequest request, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var user = await _userManager.FindByIdAsync(userId.ToString());
            if (user?.CompanyId is not { } companyId) throw new NotFoundException("مستخدم العميل المطلوب غير موجود.");
            RequireSomePermission(request);

            var accessChanged = user.IsActive != request.IsActive;
            var displayName = Text.Clean(request.DisplayName, 100);
            if (displayName.Length > 0) user.DisplayName = displayName;
            user.IsActive = request.IsActive;
            user.ClientCanViewMeetings = request.CanViewMeetings;
            user.ClientCanViewDocuments = request.CanViewDocuments || request.CanUploadDocuments;
            user.ClientCanUploadDocuments = request.CanUploadDocuments;
            IdentityErrors.ThrowIfFailed(await _userManager.UpdateAsync(user));

            if (!string.IsNullOrEmpty(request.Password))
            {
                user.MustChangePassword = true;
                var token = await _userManager.GeneratePasswordResetTokenAsync(user);
                IdentityErrors.ThrowIfFailed(await _userManager.ResetPasswordAsync(user, token, request.Password));
                await _userManager.SetLockoutEndDateAsync(user, null);
                await _userManager.ResetAccessFailedCountAsync(user);
            }

            // Ends open sessions of a deactivated account at the next validation; permissions are read on every request.
            if (accessChanged) IdentityErrors.ThrowIfFailed(await _userManager.UpdateSecurityStampAsync(user));

            _log.Add("COMPANY_USER_SAVED", $"تعديل مستخدم عميل: {user.UserName} ({Describe(user)})؛ نشط: {(user.IsActive ? "نعم" : "لا")}");
            await _unitOfWork.SaveChangesAsync(ct);
            return companyId;
        }

        private static void RequireSomePermission(SaveCompanyUserRequest request)
        {
            if (!request.CanViewMeetings && !request.CanViewDocuments && !request.CanUploadDocuments)
                throw new BusinessRuleException("اختاري صلاحية واحدة على الأقل لهذا المستخدم.");
        }

        private static string Describe(User user) => string.Join("، ", new[]
        {
            user.ClientCanViewMeetings ? "محاضر الاجتماعات" : null,
            user.ClientCanViewDocuments ? "المستندات" : null,
            user.ClientCanUploadDocuments ? "رفع مستندات" : null
        }.Where(x => x is not null));
    }

    /// <summary>
    /// The client portal: what a client account sees of its own company's file. Nothing here takes a company
    /// id from the request: the company is the signed-in account's, and the permissions are read from the
    /// database on every call, so an Admin's change applies at once.
    /// </summary>
    public interface IClientPortalService
    {
        Task<ClientPortalView> GetAsync(CancellationToken ct = default);

        Task<MeetingMinutes> GetMinutesAsync(long meetingId, CancellationToken ct = default);

        Task<DocumentDownload> OpenDocumentAsync(long documentId, CancellationToken ct = default);

        /// <param name="content">The uploaded file; must be seekable.</param>
        Task UploadDocumentAsync(AddDocumentRequest request, Stream content, CancellationToken ct = default);
    }

    public sealed class ClientPortalService : IClientPortalService
    {
        private readonly ICompanyFileRepository _files;
        private readonly IUserRepository _users;
        private readonly ICompanyFileStore _store;
        private readonly IActivityLogRepository _log;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public ClientPortalService(ICompanyFileRepository files, IUserRepository users, ICompanyFileStore store,
            IActivityLogRepository log, IUnitOfWork unitOfWork, ICurrentUser currentUser)
        {
            _files = files;
            _users = users;
            _store = store;
            _log = log;
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        public async Task<ClientPortalView> GetAsync(CancellationToken ct = default)
        {
            var (account, companyId) = await AccountAsync(ct);
            var company = await _files.GetFileAsync(companyId, ct) ?? throw NoCompany();

            return new ClientPortalView(
                company.Name, account.DisplayName, account.ClientCanViewMeetings, account.ClientCanViewDocuments, account.ClientCanUploadDocuments,
                !account.ClientCanViewMeetings
                    ? Array.Empty<ClientMeetingItem>()
                    : company.Meetings.Where(m => m.IsSharedWithClient).OrderByDescending(m => m.HeldAt)
                        .Select(m => new ClientMeetingItem(m.Id, m.Number, m.HeldAt, m.Subject, m.Place)).ToList(),
                !account.ClientCanViewDocuments
                    ? Array.Empty<ClientDocumentItem>()
                    : company.Documents.Where(d => d.IsSharedWithClient).OrderByDescending(d => d.AddedDate)
                        .Select(d => new ClientDocumentItem(d.Id, d.Title, d.Kind, d.FileName, d.SizeBytes, d.UploadedByClient, d.AddedDate.AsUtc())).ToList());
        }

        public async Task<MeetingMinutes> GetMinutesAsync(long meetingId, CancellationToken ct = default)
        {
            var (account, companyId) = await AccountAsync(ct);
            if (!account.ClientCanViewMeetings) throw NoPermission();
            var meeting = await _files.GetMeetingAsync(meetingId, ct);
            // Another company's meeting, or one not shared, looks exactly like one that does not exist.
            if (meeting is null || meeting.CompanyId != companyId || !meeting.IsSharedWithClient)
                throw new NotFoundException("محضر الاجتماع المطلوب غير موجود.");

            return new MeetingMinutes(companyId, meeting.Company.Name, meeting.Company.Activity.ArabicName,
                CompanyFileService.ToItem(meeting), CanEdit: false, CanSend: false);
        }

        public async Task<DocumentDownload> OpenDocumentAsync(long documentId, CancellationToken ct = default)
        {
            var (account, companyId) = await AccountAsync(ct);
            if (!account.ClientCanViewDocuments) throw NoPermission();
            var document = await _files.GetDocumentAsync(documentId, ct);
            if (document is null || document.CompanyId != companyId || !document.IsSharedWithClient)
                throw new NotFoundException("المستند المطلوب غير موجود.");

            var stream = _store.OpenRead(document.StoredName) ?? throw new NotFoundException("ملف المستند غير متاح الآن. تواصلوا مع فريق YELG.");
            _log.Add("CLIENT_DOCUMENT_DOWNLOADED", $"تنزيل مستند من بوابة العميل ({document.Company.Name}): {document.Title}");
            await _unitOfWork.SaveChangesAsync(ct);
            return new DocumentDownload(stream, document.FileName, document.ContentType);
        }

        public async Task UploadDocumentAsync(AddDocumentRequest request, Stream content, CancellationToken ct = default)
        {
            var (account, companyId) = await AccountAsync(ct);
            if (!account.ClientCanUploadDocuments) throw NoPermission();
            var company = await _files.GetCompanyAsync(companyId, ct) ?? throw NoCompany();

            // The same checks as the staff upload; what a client uploads is theirs to see.
            var (document, stored) = await CompanyFileService.PrepareDocumentAsync(companyId, request, content, _store, ct);
            document.IsSharedWithClient = true;
            document.UploadedByClient = true;
            try
            {
                _files.Add(document);
                _log.Add("CLIENT_DOCUMENT_UPLOADED", $"رفع مستند من بوابة العميل ({company.Name}): {document.Title}");
                await _unitOfWork.SaveChangesAsync(ct);
            }
            catch
            {
                _store.Delete(stored);
                throw;
            }
        }

        /// <summary>The signed-in client account as it is now in the database (active, its company, its permissions).</summary>
        private async Task<(User Account, long CompanyId)> AccountAsync(CancellationToken ct)
        {
            var (userId, companyId) = _currentUser.RequireClient();
            var account = (await _users.GetByIdsAsync(new[] { userId }, ct)).FirstOrDefault();
            if (account is null || !account.IsActive || account.CompanyId != companyId)
                throw new ForbiddenException("هذا الحساب غير متاح. تواصلوا مع فريق YELG.");
            return (account, companyId);
        }

        private static ForbiddenException NoPermission() => new("هذا الجزء غير متاح لحسابك.");
        private static NotFoundException NoCompany() => new("ملف الشركة غير متاح الآن.");
    }
}
