using YelG.BLL.Scoring;
using YelG.BLL.ViewModel;

namespace YelG.BLL.Services.Scope
{
    public interface IScopeService
    {
        /// <summary>
        /// Owner or admin: what one evaluation's answers call for, on their own. The company's scope of work is
        /// <see cref="GetCompanyScopeAsync"/>; this is one evaluation's share of it.
        /// </summary>
        Task<ScopeResult?> GenerateAsync(long evaluationId, CancellationToken ct = default);

        /// <summary>
        /// Admins and the company's reviewers: the company's one scope of work, built on its latest evaluation
        /// round. A task that any approved evaluation of the round calls for is in (submitted evaluations count,
        /// as a provisional scope, while none is approved). Reviewers do not read other reviewers' answers.
        /// </summary>
        Task<CompanyScope> GetCompanyScopeAsync(long companyId, CancellationToken ct = default);

        /// <summary>
        /// Admin only, once the latest round has a submitted or approved evaluation: owner, due date, status and
        /// evidence note of a task, leaving a task out of the scope, or including an optional service.
        /// </summary>
        Task UpdateItemAsync(long companyId, UpdateScopeItemRequest request, CancellationToken ct = default);

        /// <summary>
        /// First-year price of the generated tasks, or null while rates are not set or some task has no hours yet
        /// (a partial price would look final when it is not).
        /// </summary>
        Task<decimal?> PriceAsync(ScopeResult scope, CancellationToken ct = default);

        /// <summary>First-year price of the tasks the company's scope includes (left-out tasks do not count).</summary>
        Task<decimal?> PriceAsync(CompanyScope scope, CancellationToken ct = default);
    }
}
