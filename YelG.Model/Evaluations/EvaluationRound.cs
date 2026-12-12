using YelG.Model.Auth;
using YelG.Model.Basic;

namespace YelG.Model.Evaluations
{
    /// <summary>
    /// One time a company is evaluated: its first evaluation when it is added, then every re-evaluation
    /// (e.g. the six-month review). Each assigned reviewer has one independent <see cref="Evaluation"/> in a
    /// round, so the rounds of a company can be compared over time.
    /// </summary>
    public class EvaluationRound : MainBaseEntity<User>
    {
        public const string FirstTitle = "التقييم الأولي";

        public long CompanyId { get; set; }
        public Company Company { get; set; } = null!;

        /// <summary>Counts the company's rounds from 1.</summary>
        public int Number { get; set; }

        /// <summary>What the round is called on the screens ("التقييم الأولي", "إعادة تقييم — مايو 2027").</summary>
        public string Title { get; set; } = string.Empty;

        public DateTimeOffset OpenedAt { get; set; }

        public ICollection<Evaluation> Evaluations { get; set; } = new List<Evaluation>();

        /// <summary>What was set on the tasks of the company's scope of work in this round.</summary>
        public ICollection<YelG.Model.Scope.ScopeItem> ScopeItems { get; set; } = new List<YelG.Model.Scope.ScopeItem>();
    }
}
