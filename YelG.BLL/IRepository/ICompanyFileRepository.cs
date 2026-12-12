using YelG.Model.Companies;
using YelG.Model.Evaluations;

namespace YelG.BLL.IRepository
{
    public interface ICompanyFileRepository
    {
        /// <summary>
        /// Read-only company with everything in its file: activity, partners, documents, problems, and
        /// meetings with their attendees. Null when the company does not exist (or was deleted).
        /// </summary>
        Task<Company?> GetFileAsync(long companyId, CancellationToken ct = default);

        /// <summary>Tracked company alone, for edits of its profile.</summary>
        Task<Company?> GetCompanyAsync(long companyId, CancellationToken ct = default);

        /// <summary>The user has an evaluation of this company (is one of its reviewers).</summary>
        Task<bool> IsReviewerAsync(long companyId, long userId, CancellationToken ct = default);

        Task<List<CompanyPartner>> GetPartnersAsync(long companyId, CancellationToken ct = default);

        Task<CompanyPartner?> GetPartnerAsync(long partnerId, CancellationToken ct = default);

        Task<CompanyDocument?> GetDocumentAsync(long documentId, CancellationToken ct = default);

        Task<CompanyIssue?> GetIssueAsync(long issueId, CancellationToken ct = default);

        /// <summary>Tracked meeting with its attendees and its company.</summary>
        Task<Meeting?> GetMeetingAsync(long meetingId, CancellationToken ct = default);

        /// <summary>The number of the company's next meeting; deleted meetings keep theirs.</summary>
        Task<int> NextMeetingNumberAsync(long companyId, CancellationToken ct = default);

        void Add(CompanyPartner partner);
        void Add(CompanyDocument document);
        void Add(CompanyIssue issue);
        void Add(Meeting meeting);

        /// <summary>Soft delete.</summary>
        void Remove(CompanyPartner partner);
        void Remove(CompanyDocument document);
        void Remove(CompanyIssue issue);
        void Remove(Meeting meeting);
    }
}
