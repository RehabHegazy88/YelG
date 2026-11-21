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
        string AddedByName, DateTimeOffset AddedAt);

    public sealed record IssueItem(
        long Id, string Problem, string Recommendation, CompanyIssueStatus Status, DateTimeOffset UpdatedAt);

    public sealed record AttendeeItem(MeetingSide Side, string Name, string Title, string Email);

    public sealed record MeetingItem(
        long Id, int Number, DateTimeOffset HeldAt, string Place, string Subject, string Summary, string Decisions,
        IReadOnlyList<AttendeeItem> Attendees, DateTimeOffset? SentAt, string? SentTo);

    /// <param name="CanEdit">The user may change the file: an Admin, or one of the company's reviewers.</param>
    /// <param name="CanDelete">Deleting from the file is for Admins.</param>
    /// <param name="Evaluations">The company's evaluations this user may see (all of them for an Admin).</param>
    /// <param name="CanSendMinutes">The mail server is configured, so minutes can be emailed.</param>
    public sealed record CompanyFile(
        long Id, string Name, long ActivityId, string ActivityName, CompanyProfile Profile,
        IReadOnlyList<PartnerItem> Partners, decimal SharesTotal,
        IReadOnlyList<DocumentItem> Documents, IReadOnlyList<IssueItem> Issues, IReadOnlyList<MeetingItem> Meetings,
        IReadOnlyList<EvaluationListItem> Evaluations, bool CanEdit, bool CanDelete, bool CanSendMinutes);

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

    public sealed record AddDocumentRequest(string? Title, CompanyDocumentKind Kind, string? Notes, string FileName, long Length);

    public sealed record SaveIssueRequest(string? Problem, string? Recommendation, CompanyIssueStatus Status);

    public sealed record AttendeeInput(MeetingSide Side, string? Name, string? Title, string? Email);

    /// <param name="HeldAtCairo">The meeting's date and time on the Cairo clock.</param>
    public sealed record SaveMeetingRequest(
        DateTime? HeldAtCairo, string? Place, string? Subject, string? Summary, string? Decisions,
        IReadOnlyList<AttendeeInput> Attendees);

    /// <summary>The minutes as an email, built by the service and handed to the mailer.</summary>
    public sealed record MinutesEmail(IReadOnlyList<string> To, string Subject, string HtmlBody, string TextBody);
}
