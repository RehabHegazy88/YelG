using YelG.BLL.ViewModel;
using YelG.Model.Enums;

namespace YelG.BLL.Services.Companies
{
    public interface ICompanyService
    {
        /// <summary>
        /// Creates the company once and an independent evaluation for every reviewer.
        /// Admin: the chosen reviewers plus the admin. Regular user: only that user.
        /// </summary>
        Task<ReviewerAssignmentResult> CreateAsync(CreateCompanyRequest request, CancellationToken ct = default);

        /// <summary>Admin: renames or re-classifies the company for all its reviewers; answers stay.</summary>
        Task UpdateAsync(long companyId, UpdateCompanyRequest request, CancellationToken ct = default);

        /// <summary>
        /// Admin: makes the reviewer list match <paramref name="reviewerIds"/> (the admin always stays).
        /// Reviewers who already started cannot be removed and are reported as locked.
        /// </summary>
        Task<ReviewerAssignmentResult> SetReviewersAsync(long companyId, IReadOnlyList<long> reviewerIds, CancellationToken ct = default);

        /// <summary>
        /// One page of the companies list: searched, filtered by stage or archive, ordered. Admins see every
        /// company; other users see the companies they evaluate.
        /// </summary>
        Task<CompanyPage> SearchAsync(CompanyFilter filter, CancellationToken ct = default);

        /// <summary>Admin: moves the company to another stage (under assessment, current client, rejected).</summary>
        Task SetStatusAsync(long companyId, CompanyStatus status, string? note, CancellationToken ct = default);

        /// <summary>Admin: archives the company (it leaves the working lists) or brings it back.</summary>
        Task SetArchivedAsync(long companyId, bool archived, CancellationToken ct = default);

        /// <summary>
        /// Admin: opens a new evaluation of a company (a re-evaluation): a new round with an independent, empty
        /// evaluation for every chosen reviewer and the admin, on the published question bank. Earlier rounds
        /// stay as they are, for comparison.
        /// </summary>
        Task<ReviewerAssignmentResult> StartRoundAsync(long companyId, StartRoundRequest request, CancellationToken ct = default);

        /// <summary>Admin: every company with its reviewers.</summary>
        Task<List<CompanyListItem>> ListAsync(CancellationToken ct = default);
    }
}
