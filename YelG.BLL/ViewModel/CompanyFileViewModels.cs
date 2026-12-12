using YelG.Model.Enums;

namespace YelG.BLL.ViewModel
{
    // ---------------- what the screens show ----------------

    public sealed record CompanyProfile(
        string LegalForm, string CommercialRegistrationNo, string TaxRegistrationNo, int? FoundedYear,
        string Address, string Website, string ContactName, string ContactPhone, string ContactEmail, string Overview);

    public sealed record PartnerItem(long Id, string Name, string Position, bool IsFounder, decimal? SharePercent, string Notes);

    public sealed record DocumentItem(
        long Id, string Title, CompanyDocumentKind Kind, string FileName, long SizeBytes, string Notes,
        string AddedByName, DateTimeOffset AddedAt, bool IsSharedWithClient = false, bool UploadedByClient = false);

    public sealed record IssueItem(
        long Id, string Problem, string Recommendation, CompanyIssueStatus Status, DateTimeOffset UpdatedAt);

    public sealed record AttendeeItem(MeetingSide Side, string Name, string Title, string Email);

    public sealed record MeetingItem(
        long Id, int Number, DateTimeOffset HeldAt, string Place, string Subject, string Summary, string Decisions,
        IReadOnlyList<AttendeeItem> Attendees, DateTimeOffset? SentAt, string? SentTo, bool IsSharedWithClient = false);

    /// <param name="CanEdit">The user may change the file: an Admin, or one of the company's reviewers.</param>
    /// <param name="CanDelete">Deleting from the file is for Admins.</param>
    /// <param name="Evaluations">The company's evaluations this user may see (all of them for an Admin).</param>
    /// <param name="CanSendMinutes">The mail server is configured, so minutes can be emailed.</param>
    public sealed record CompanyFile(
        long Id, string Name, long ActivityId, string ActivityName, CompanyProfile Profile,
        IReadOnlyList<PartnerItem> Partners, decimal SharesTotal,
        IReadOnlyList<DocumentItem> Documents, IReadOnlyList<IssueItem> Issues, IReadOnlyList<MeetingItem> Meetings,
        IReadOnlyList<EvaluationListItem> Evaluations, bool CanEdit, bool CanDelete, bool CanSendMinutes,
        CompanyStatus Status = CompanyStatus.UnderAssessment, DateTimeOffset? StatusChangedAt = null, string StatusNote = "",
        bool IsArchived = false);

    // ---------------- the client's own accounts and portal ----------------

    public sealed record CompanyUserItem(
        long Id, string UserName, string DisplayName, bool IsActive, bool MustChangePassword,
        bool CanViewMeetings, bool CanViewDocuments, bool CanUploadDocuments);

    /// <param name="UserName">Used when creating; ignored on update.</param>
    /// <param name="Password">Required when creating; on update, empty keeps the current password.</param>
    public sealed record SaveCompanyUserRequest(
        string? UserName, string? DisplayName, string? Password, bool IsActive,
        bool CanViewMeetings, bool CanViewDocuments, bool CanUploadDocuments);

    public sealed record ClientMeetingItem(long Id, int Number, DateTimeOffset HeldAt, string Subject, string Place);

    public sealed record ClientDocumentItem(
        long Id, string Title, CompanyDocumentKind Kind, string FileName, long SizeBytes, bool UploadedByClient, DateTimeOffset AddedAt);

    /// <summary>What a client account sees: only its company, only what was shared, only what it is permitted.</summary>
    public sealed record ClientPortalView(
        string CompanyName, string UserName, bool CanViewMeetings, bool CanViewDocuments, bool CanUploadDocuments,
        IReadOnlyList<ClientMeetingItem> Meetings, IReadOnlyList<ClientDocumentItem> Documents);

    /// <summary>One meeting's minutes, for the printable page and the email.</summary>
    public sealed record MeetingMinutes(
        long CompanyId, string CompanyName, string ActivityName, MeetingItem Meeting, bool CanEdit, bool CanSend);

    /// <summary>A stored document ready to be sent to the browser; dispose the stream after use.</summary>
    public sealed record DocumentDownload(Stream Content, string FileName, string ContentType);

    // ---------------- what the forms post ----------------

    public sealed record SaveProfileRequest(
        string? LegalForm, string? CommercialRegistrationNo, string? TaxRegistrationNo, int? FoundedYear,
        string? Address, string? Website, string? ContactName, string? ContactPhone, string? ContactEmail, string? Overview);

    public sealed record SavePartnerRequest(string? Name, string? Position, bool IsFounder, decimal? SharePercent, string? Notes);

    /// <param name="ShareWithClient">Staff uploads only: the company's own users may see the document.</param>
    public sealed record AddDocumentRequest(string? Title, CompanyDocumentKind Kind, string? Notes, string FileName, long Length,
        bool ShareWithClient = false);

    public sealed record SaveIssueRequest(string? Problem, string? Recommendation, CompanyIssueStatus Status);

    public sealed record AttendeeInput(MeetingSide Side, string? Name, string? Title, string? Email);

    /// <param name="HeldAtCairo">The meeting's date and time on the Cairo clock.</param>
    public sealed record SaveMeetingRequest(
        DateTime? HeldAtCairo, string? Place, string? Subject, string? Summary, string? Decisions,
        IReadOnlyList<AttendeeInput> Attendees);

    /// <summary>The minutes as an email, built by the service and handed to the mailer.</summary>
    public sealed record MinutesEmail(IReadOnlyList<string> To, string Subject, string HtmlBody, string TextBody);
}
