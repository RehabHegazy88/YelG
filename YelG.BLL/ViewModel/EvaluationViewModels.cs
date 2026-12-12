using YelG.BLL.Scoring;
using YelG.Model.Enums;

namespace YelG.BLL.ViewModel
{
    public sealed record EvaluationListItem(
        long Id, long CompanyId, string CompanyName, string ActivityName,
        long ReviewerId, string ReviewerName, EvaluationStatus Status,
        double Confidence, ConfidenceGrade Grade, int Answered, int VisibleCount, int BreachCount,
        ConfidenceGrade? ProfessionalJudgment, DateTimeOffset? UpdatedAt,
        int RoundNumber = 1, string RoundTitle = "", DateTimeOffset? AssignedAt = null, long? AssignedById = null,
        DateTimeOffset? SubmittedAt = null, DateTimeOffset? ReviewedAt = null);

    // ---------------- a company's rounds side by side ----------------

    /// <param name="Confidence">The category's confidence in each round, in the order of <see cref="CompanyComparison.Rounds"/>; null where it has no score.</param>
    public sealed record CategoryTrend(string Code, string Title, IReadOnlyList<double?> Confidence);

    /// <param name="Confidence">The round's result: the average of its approved evaluations, or of all answered ones while none is approved; null when nobody answered yet.</param>
    /// <param name="IsFinal">The result comes from approved evaluations.</param>
    public sealed record RoundSummary(
        int Number, string Title, DateTimeOffset OpenedAt, IReadOnlyList<EvaluationListItem> Evaluations,
        double? Confidence, ConfidenceGrade? Grade, bool IsFinal, int Breaches);

    /// <summary>A company's evaluation rounds, oldest first, with each category's result per round.</summary>
    public sealed record CompanyComparison(long CompanyId, IReadOnlyList<RoundSummary> Rounds, IReadOnlyList<CategoryTrend> Categories);

    // ---------------- a user's assignments ----------------

    public sealed record AssignmentItem(
        long EvaluationId, long CompanyId, string CompanyName, int RoundNumber, string RoundTitle, EvaluationStatus Status,
        DateTimeOffset? AssignedAt, string? AssignedByName, DateTimeOffset? SubmittedAt, DateTimeOffset? ReviewedAt,
        double? Confidence, ConfidenceGrade? Grade, int Answered, int VisibleCount);

    /// <summary>What a user was asked to evaluate, when, and where each evaluation stands.</summary>
    public sealed record UserAssignments(
        long UserId, string UserName, string DisplayName, bool IsAdmin, bool IsActive, IReadOnlyList<AssignmentItem> Items);

    public sealed record EvaluationPermissions(bool CanEdit, bool CanSubmit, bool CanReview, bool CanDelete, string? LockMessage);

    public sealed record EvaluationDetails(
        long Id, long CompanyId, string CompanyName, long ActivityId, string ActivityName,
        long ReviewerId, string ReviewerName, long QuestionBankVersionId, EvaluationStatus Status,
        ConfidenceGrade? ProfessionalJudgment, string? Note,
        IReadOnlyDictionary<string, IReadOnlyList<string>> Answers,
        string RowVersion, EvaluationPermissions Permissions, EvaluationScore Score,
        DateTimeOffset? SubmittedAt, long? ReviewedById, DateTimeOffset? ReviewedAt,
        int RoundNumber = 1, string RoundTitle = "");

    /// <summary>
    /// The full set of answers (question code → values). Codes left out are cleared,
    /// like the old full-state save. RowVersion is the value returned when the evaluation was opened.
    /// </summary>
    public sealed record SaveEvaluationRequest(
        IReadOnlyDictionary<string, IReadOnlyList<string>> Answers,
        ConfidenceGrade? ProfessionalJudgment,
        string? Note,
        string? RowVersion);
}
