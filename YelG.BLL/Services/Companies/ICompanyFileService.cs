using YelG.BLL.ViewModel;

namespace YelG.BLL.Services.Companies
{
    /// <summary>
    /// The company's file: its profile, founders and shareholders, important papers, problems and
    /// recommendations, and meetings with their minutes. Open to Admins and to the company's reviewers;
    /// deleting is for Admins.
    /// </summary>
    public interface ICompanyFileService
    {
        Task<CompanyFile> GetAsync(long companyId, CancellationToken ct = default);

        Task UpdateProfileAsync(long companyId, SaveProfileRequest request, CancellationToken ct = default);

        /// <summary>Adds a founder or shareholder, or changes one. The company's shares may not pass 100%.</summary>
        Task SavePartnerAsync(long companyId, long? partnerId, SavePartnerRequest request, CancellationToken ct = default);

        /// <returns>The company's id.</returns>
        Task<long> DeletePartnerAsync(long partnerId, CancellationToken ct = default);

        /// <param name="content">The uploaded file; must be seekable.</param>
        Task AddDocumentAsync(long companyId, AddDocumentRequest request, Stream content, CancellationToken ct = default);

        Task<DocumentDownload> OpenDocumentAsync(long documentId, CancellationToken ct = default);

        /// <summary>Lets the company's own users see a document in the client portal, or hides it again. Returns the company's id.</summary>
        Task<long> ShareDocumentAsync(long documentId, bool share, CancellationToken ct = default);

        /// <summary>Lets the company's own users read a meeting's minutes in the client portal, or hides them again.</summary>
        Task ShareMeetingAsync(long meetingId, bool share, CancellationToken ct = default);

        /// <returns>The company's id.</returns>
        Task<long> DeleteDocumentAsync(long documentId, CancellationToken ct = default);

        Task SaveIssueAsync(long companyId, long? issueId, SaveIssueRequest request, CancellationToken ct = default);

        /// <returns>The company's id.</returns>
        Task<long> DeleteIssueAsync(long issueId, CancellationToken ct = default);

        /// <summary>Records a meeting or changes one; returns its id.</summary>
        Task<long> SaveMeetingAsync(long companyId, long? meetingId, SaveMeetingRequest request, CancellationToken ct = default);

        Task<MeetingMinutes> GetMinutesAsync(long meetingId, CancellationToken ct = default);

        /// <returns>The company's id.</returns>
        Task<long> DeleteMeetingAsync(long meetingId, CancellationToken ct = default);

        /// <summary>Emails the minutes to the given addresses and notes when and to whom on the meeting.</summary>
        Task SendMinutesAsync(long meetingId, IReadOnlyList<string> recipients, CancellationToken ct = default);
    }
}
