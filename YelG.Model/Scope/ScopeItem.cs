using YelG.Model.Auth;
using YelG.Model.Basic;
using YelG.Model.Enums;
using YelG.Model.Evaluations;

namespace YelG.Model.Scope
{
    /// <summary>
    /// What people set on a task of a company's scope of work in one evaluation round: its tracking
    /// (status, owner, date), an optional service switched in, or a task the Admin left out of the scope.
    /// The task list itself is generated from the answers of the round's evaluations.
    /// </summary>
    public class ScopeItem : MainBaseEntity<User>
    {
        public long RoundId { get; set; }
        public EvaluationRound Round { get; set; } = null!;
        public long TaskTemplateId { get; set; }
        public TaskTemplate TaskTemplate { get; set; } = null!;

        /// <summary>True for a row that tracks an optional service offered by a rule.</summary>
        public bool IsOptionalService { get; set; }
        public bool OptionalIncluded { get; set; }

        /// <summary>The Admin left this task out of the company's scope: it stays listed, without hours or price.</summary>
        public bool IsExcluded { get; set; }

        public ScopeItemStatus Status { get; set; } = ScopeItemStatus.Planned;
        public TaskOwner Owner { get; set; } = TaskOwner.YelgTeam;
        public DateOnly? DueDate { get; set; }
        public string? EvidenceNote { get; set; }
    }
}
