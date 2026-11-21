using YelG.Model.Enums;

namespace YelG.BLL.ViewModel
{
    /// <param name="IsOptionalService">True to switch an optional service in or out (OptionalIncluded).</param>
    /// <param name="Excluded">True to leave the task out of the company's scope (it stays listed, without hours or price).</param>
    public sealed record UpdateScopeItemRequest(
        long TaskTemplateId,
        bool IsOptionalService,
        ScopeItemStatus Status,
        TaskOwner Owner,
        DateOnly? DueDate,
        string? EvidenceNote,
        bool OptionalIncluded,
        bool Excluded = false);
}

namespace YelG.BLL.ViewModel
{
    using YelG.BLL.Scoring;
    using YelG.Model.Scope;

    /// <summary>Why a task is in the company's scope, and whose evaluations said so.</summary>
    public sealed record ScopeSourceLine(string Text, IReadOnlyList<string> Reviewers);

    /// <param name="Reviewers">The reviewers whose evaluations call for the task.</param>
    /// <param name="FromAll">Every evaluation the scope is built on calls for it.</param>
    /// <param name="IsNew">The previous evaluation round's scope did not have it.</param>
    public sealed record CompanyScopeTask(ScopeTask Task, IReadOnlyList<ScopeSourceLine> Sources, IReadOnlyList<string> Reviewers,
        bool FromAll, bool IsNew);

    public sealed record CompanyScopeRecommendation(ScopeRecommendation Recommendation, IReadOnlyList<string> Reviewers);

    public sealed record CompanyScopeOptionalService(ScopeOptionalService Service, IReadOnlyList<string> Reviewers);

    /// <param name="Counted">The scope is built on this evaluation.</param>
    public sealed record ScopeBasisItem(long EvaluationId, long ReviewerId, string ReviewerName, EvaluationStatus Status, bool Counted);

    /// <summary>The company's one scope of work, built on the evaluations of its latest round.</summary>
    /// <param name="PreviousRoundTitle">The earlier round the scope is compared with, when there is one.</param>
    /// <param name="IsProvisional">No evaluation of the round is approved yet: built on the submitted ones.</param>
    /// <param name="Basis">The evaluations the scope is built on.</param>
    /// <param name="Waiting">The round's other evaluations (drafts, returned; submitted ones once another is approved).</param>
    /// <param name="Tasks">Every task the evaluations call for, including the ones the Admin left out.</param>
    /// <param name="Dropped">Tasks the previous round's scope had that this one no longer calls for.</param>
    public sealed record CompanyScope(
        long CompanyId, string CompanyName, string ActivityName, int RoundNumber, string RoundTitle, string? PreviousRoundTitle,
        bool IsProvisional, bool CanEdit,
        IReadOnlyList<ScopeBasisItem> Basis, IReadOnlyList<ScopeBasisItem> Waiting,
        IReadOnlyList<CompanyScopeTask> Tasks,
        IReadOnlyList<CompanyScopeRecommendation> Recommendations,
        IReadOnlyList<CompanyScopeOptionalService> OptionalServices,
        IReadOnlyList<TaskTemplate> Dropped)
    {
        /// <summary>The tasks that count: hours and price come from these.</summary>
        public IEnumerable<CompanyScopeTask> Included => Tasks.Where(t => !t.Task.State.Excluded);
    }
}
