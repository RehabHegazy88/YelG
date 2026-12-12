using YelG.Model.Enums;

namespace YelG.BLL.ViewModel
{
    /// <param name="ReviewerIds">Ignored for regular users: they always evaluate the company themselves.</param>
    public sealed record CreateCompanyRequest(string Name, long ActivityId, IReadOnlyList<long> ReviewerIds);

    public sealed record UpdateCompanyRequest(string Name, long ActivityId);

    /// <param name="Title">What the new evaluation is called; empty for "إعادة تقييم — شهر سنة".</param>
    public sealed record StartRoundRequest(string? Title, IReadOnlyList<long> ReviewerIds);

    public sealed record ReviewerSummary(
        long UserId, string UserName, string DisplayName, bool IsActive, long EvaluationId, EvaluationStatus Status);

    public sealed record CompanyListItem(
        long Id, string Name, long ActivityId, string ActivityName, IReadOnlyList<ReviewerSummary> Reviewers,
        DateTimeOffset? UpdatedAt, CompanyStatus Status = CompanyStatus.UnderAssessment, bool IsArchived = false);

    /// <summary>The tabs of the companies list.</summary>
    public static class CompanyTabs
    {
        public const string All = "all";
        public const string Assessment = "assessment";
        public const string Clients = "clients";
        public const string Rejected = "rejected";
        public const string Archive = "archive";

        public static readonly IReadOnlyList<(string Key, string Label)> Items = new[]
        {
            (All, "الكل"), (Assessment, "تحت التقييم"), (Clients, "عملاء حاليون"), (Rejected, "مرفوضة"), (Archive, "الأرشيف")
        };

        public static string Normalize(string? tab) => Items.Any(t => t.Key == tab) ? tab! : All;
    }

    /// <summary>The ways the companies list can be ordered.</summary>
    public static class CompanySorts
    {
        public const string Name = "name";
        public const string Updated = "updated";
        public const string Newest = "newest";

        public static readonly IReadOnlyList<(string Key, string Label)> Items = new[]
        {
            (Name, "الاسم"), (Updated, "آخر تحديث"), (Newest, "الأحدث إضافة")
        };

        public static string Normalize(string? sort) => Items.Any(s => s.Key == sort) ? sort! : Name;
    }

    public sealed record CompanyFilter(string? Search, string? Tab, long? ActivityId, string? Sort, int Page);

    /// <param name="Counts">How many companies each tab holds for the same search and activity.</param>
    public sealed record CompanyPage(
        IReadOnlyList<CompanyListItem> Items, int Total, int Page, int PageSize, int PageCount,
        string Search, string Tab, long? ActivityId, string Sort, IReadOnlyDictionary<string, int> Counts);

    public sealed record SkippedReviewer(long UserId, string Reason);

    public sealed record ReviewerAssignmentResult(
        long CompanyId,
        IReadOnlyList<long> AddedUserIds,
        IReadOnlyList<long> RemovedUserIds,
        IReadOnlyList<long> LockedUserIds,
        IReadOnlyList<SkippedReviewer> Skipped);
}
