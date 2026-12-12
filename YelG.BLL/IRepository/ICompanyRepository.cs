using YelG.Model.Evaluations;

namespace YelG.BLL.IRepository
{
    /// <param name="ReviewerId">Only companies this user evaluates; null for all.</param>
    /// <param name="Status">Only this stage (archived companies left out); null with <paramref name="Archived"/> false is every stage.</param>
    /// <param name="Archived">The archive instead of the working list.</param>
    public sealed record CompanyQuery(
        long? ReviewerId, string? Search, YelG.Model.Enums.CompanyStatus? Status, bool Archived, long? ActivityId,
        string Sort, int Skip, int Take);

    public sealed record CompanySearchResult(
        List<Company> Rows, int Total, Dictionary<YelG.Model.Enums.CompanyStatus, int> ByStatus, int Archived);

    public interface ICompanyRepository
    {
        /// <summary>Tracked company with its evaluations and their answers (for edits and reviewer changes).</summary>
        Task<Company?> GetForUpdateAsync(long companyId, CancellationToken ct = default);

        /// <summary>Same name (case and spacing already normalised by the caller) and activity.</summary>
        Task<Company?> FindAsync(string name, long activityId, CancellationToken ct = default);

        /// <summary>Read-only list with activity and each evaluation's reviewer.</summary>
        Task<List<Company>> ListAsync(CancellationToken ct = default);

        /// <summary>
        /// One page of the list (read-only, with activity and reviewers) and how many companies each stage and
        /// the archive hold for the same reviewer, search and activity.
        /// </summary>
        Task<CompanySearchResult> SearchAsync(CompanyQuery query, CancellationToken ct = default);

        /// <summary>Tracked company alone.</summary>
        Task<Company?> GetAsync(long companyId, CancellationToken ct = default);

        void Add(Company company);

        void Remove(Company company);
    }
}
