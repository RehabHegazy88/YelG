using YelG.Model.Auth;
using YelG.Model.Basic;
using YelG.Model.Companies;
using YelG.Model.Enums;
using YelG.Model.QuestionBank;

namespace YelG.Model.Evaluations
{
    /// <summary>
    /// The company registry. Written once; each assigned reviewer gets an independent
    /// <see cref="Evaluation"/> (replaces the Companies sheet and ReviewerKeysJSON).
    /// </summary>
    public class Company : MainBaseEntity<User>
    {
        public string Name { get; set; } = string.Empty;
        public long ActivityId { get; set; }
        public Activity Activity { get; set; } = null!;
        public bool IsActive { get; set; } = true;

        /// <summary>The company's stage: under assessment, a current client, or rejected.</summary>
        public CompanyStatus Status { get; set; } = CompanyStatus.UnderAssessment;
        public DateTimeOffset? StatusChangedAt { get; set; }

        /// <summary>Why the stage was changed (e.g. the reason for a rejection).</summary>
        public string StatusNote { get; set; } = string.Empty;

        /// <summary>Archived companies leave the working lists; their file stays as it is.</summary>
        public bool IsArchived { get; set; }
        public DateTimeOffset? ArchivedAt { get; set; }

        // ---- the company's file (profile); all optional

        /// <summary>"شركة مساهمة", "ذات مسئولية محدودة"…</summary>
        public string LegalForm { get; set; } = string.Empty;
        public string CommercialRegistrationNo { get; set; } = string.Empty;
        public string TaxRegistrationNo { get; set; } = string.Empty;
        public int? FoundedYear { get; set; }
        public string Address { get; set; } = string.Empty;
        public string Website { get; set; } = string.Empty;

        /// <summary>The person YelG deals with at the company.</summary>
        public string ContactName { get; set; } = string.Empty;
        public string ContactPhone { get; set; } = string.Empty;
        public string ContactEmail { get; set; } = string.Empty;

        /// <summary>A few lines about the company and what it does.</summary>
        public string Overview { get; set; } = string.Empty;

        public ICollection<Evaluation> Evaluations { get; set; } = new List<Evaluation>();

        /// <summary>The company's evaluation rounds, oldest first by <see cref="EvaluationRound.Number"/>.</summary>
        public ICollection<EvaluationRound> Rounds { get; set; } = new List<EvaluationRound>();
        public ICollection<CompanyPartner> Partners { get; set; } = new List<CompanyPartner>();
        public ICollection<CompanyDocument> Documents { get; set; } = new List<CompanyDocument>();
        public ICollection<CompanyIssue> Issues { get; set; } = new List<CompanyIssue>();
        public ICollection<Meeting> Meetings { get; set; } = new List<Meeting>();
    }
}
