using YelG.BLL.Scoring;
using YelG.BLL.ViewModel;

namespace YelG.AdminPortal.Models
{
    /// <param name="AwaitingApproval">Submitted evaluations waiting for an Admin (empty for other users).</param>
    /// <param name="Companies">How many companies each stage and the archive hold, by <see cref="CompanyTabs"/> key.</param>
    public sealed record HomeViewModel(IReadOnlyList<EvaluationListItem> MyEvaluations, IReadOnlyList<EvaluationListItem> AwaitingApproval,
        IReadOnlyDictionary<string, int> Companies);

    /// <param name="Users">For the reviewer pickers; empty for non-admins.</param>
    public sealed record CompaniesViewModel(
        CompanyPage Page, IReadOnlyList<UserListItem> Users, IReadOnlyList<ActivityItem> Activities);

    public sealed record MyEvaluationsViewModel(IReadOnlyList<EvaluationListItem> Evaluations, IReadOnlyList<ActivityItem> Activities);

    /// <param name="Initial">Visibility and score of the saved answers, so the page renders without a flash.</param>
    public sealed record EvaluationPageViewModel(EvaluationDetails Evaluation, QuestionBankForm Form, EvaluationPreview Initial);

    public sealed record QuestionBankPageViewModel(QuestionBankOverview Overview, QuestionBankEditor Editor);

    /// <param name="Price">First-year price, or null while rates are missing or some task has no hours.</param>
    /// <param name="Suggestions">Tasks the AI module suggests adding; decided by Admins, never changing the generated tasks.</param>
    /// <param name="Ai">The prompts linked to evaluations, with what they wrote about this one.</param>
    public sealed record ScopePageViewModel(EvaluationDetails Evaluation, ScopeResult Scope, bool CanEdit, decimal? Price,
        IReadOnlyList<ScopeSuggestionItem> Suggestions, PromptPanel Ai);

    /// <summary>The company's one scope of work.</summary>
    /// <param name="AcceptedSuggestions">Tasks the AI module suggested on the counted evaluations and an Admin accepted.</param>
    public sealed record CompanyScopePageViewModel(CompanyScope Scope, decimal? Price, IReadOnlyList<ScopeSuggestionItem> AcceptedSuggestions);

    public sealed record PromptsViewModel(IReadOnlyList<PromptTemplateItem> Templates, IReadOnlyList<PromptRunItem> Runs, AiSettingsView Settings);

    /// <param name="Template">Null for a new prompt.</param>
    public sealed record PromptEditViewModel(PromptTemplateItem? Template, IReadOnlyList<DatasetItem> Datasets,
        IReadOnlyList<YelG.BLL.Services.Ai.AiModel> Models);

    /// <param name="ReturnUrl">Where a run goes back to (the record's own screen).</param>
    public sealed record PromptPanelViewModel(PromptPanel Panel, string ReturnUrl);

    public sealed class PromptForm
    {
        public string? Title { get; set; }
        public string? Description { get; set; }
        public string? Dataset { get; set; }
        public YelG.Model.Enums.PromptOutputKind OutputKind { get; set; }
        public string? Model { get; set; }
        public string? SystemPrompt { get; set; }
        public string? Instructions { get; set; }
        public bool IsActive { get; set; }
    }

    public sealed class AiSettingsForm
    {
        public string? ApiKey { get; set; }
        public bool RemoveKey { get; set; }
        public string? Model { get; set; }
        public int MaxTokens { get; set; } = 16000;
    }

    /// <summary>Posted by the company forms (create / edit / reviewers).</summary>
    public sealed class CompanyForm
    {
        public string Name { get; set; } = string.Empty;
        public long ActivityId { get; set; }
        public List<long> ReviewerIds { get; set; } = new();
    }

    /// <summary>Posted by the user form (create / edit).</summary>
    public sealed class UserForm
    {
        public string UserName { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public bool IsAdmin { get; set; }
        public bool IsActive { get; set; } = true;
        public string? Password { get; set; }
    }

    /// <summary>JSON body for preview and save on the evaluation screen.</summary>
    public sealed class EvaluationInput
    {
        public Dictionary<string, List<string>> Answers { get; set; } = new();
        public YelG.Model.Enums.ConfidenceGrade? ProfessionalJudgment { get; set; }
        public string? Note { get; set; }
        public string? RowVersion { get; set; }

        public IReadOnlyDictionary<string, IReadOnlyList<string>> AnswersMap() =>
            Answers.ToDictionary(p => p.Key, p => (IReadOnlyList<string>)(p.Value ?? new List<string>()));
    }

    public sealed class RowVersionInput
    {
        public string? RowVersion { get; set; }
    }
}

namespace YelG.AdminPortal.Models
{
    using YelG.Model.Enums;

    /// <summary>The tabs of the company file page (the "tab" query value).</summary>
    public static class CompanyFileTabs
    {
        public const string Profile = "profile";
        public const string Partners = "partners";
        public const string Documents = "documents";
        public const string Meetings = "meetings";
        public const string Evaluations = "evaluations";
        public const string Issues = "issues";
        public const string Ai = "ai";
        public const string Users = "users";

        public static readonly IReadOnlyList<(string Key, string Label)> All = new[]
        {
            (Profile, "البيانات الأساسية"), (Partners, "المؤسسون والمساهمون"), (Documents, "المستندات"),
            (Meetings, "الاجتماعات"), (Evaluations, "التقييمات"), (Issues, "المشاكل والتوصيات"), (Ai, "تحليلات الذكاء الاصطناعي"), (Users, "مستخدمو العميل")
        };

        public static string Normalize(string? tab) => All.Any(t => t.Key == tab) ? tab! : Profile;
    }

    /// <param name="Ai">The prompts linked to company files; loaded for the analysis tab only.</param>
    /// <param name="Users">The client's own accounts; loaded for their tab only (Admins).</param>
    /// <param name="Comparison">The company's evaluation rounds side by side; loaded for the evaluations tab.</param>
    /// <param name="Staff">For the reviewer picker of a new evaluation round (Admins, evaluations tab).</param>
    public sealed record CompanyFilePageViewModel(CompanyFile File, string Tab, PromptPanel? Ai, IReadOnlyList<CompanyUserItem>? Users = null,
        CompanyComparison? Comparison = null, IReadOnlyList<UserListItem>? Staff = null);

    public sealed class StartRoundForm
    {
        public string? Title { get; set; }
        public List<long> ReviewerIds { get; set; } = new();
    }

    /// <param name="Counts">Per user: evaluations assigned, still open, and finished (submitted or approved).</param>
    public sealed record UsersViewModel(
        IReadOnlyList<UserListItem> Users, IReadOnlyDictionary<long, (int Assigned, int Open, int Done)> Counts);

    /// <param name="IsMine">The signed-in user looking at their own assignments.</param>
    public sealed record UserAssignmentsViewModel(UserAssignments Data, bool IsMine);

    public sealed class CompanyUserForm
    {
        public string? UserName { get; set; }
        public string? DisplayName { get; set; }
        public string? Password { get; set; }
        public bool IsActive { get; set; } = true;
        public bool CanViewMeetings { get; set; }
        public bool CanViewDocuments { get; set; }
        public bool CanUploadDocuments { get; set; }
    }

    /// <param name="Meeting">Null for a new meeting.</param>
    public sealed record MeetingFormViewModel(long CompanyId, string CompanyName, MeetingItem? Meeting, string ContactName, string ContactEmail);

    public sealed class ProfileForm
    {
        public string? LegalForm { get; set; }
        public string? CommercialRegistrationNo { get; set; }
        public string? TaxRegistrationNo { get; set; }
        public int? FoundedYear { get; set; }
        public string? Address { get; set; }
        public string? Website { get; set; }
        public string? ContactName { get; set; }
        public string? ContactPhone { get; set; }
        public string? ContactEmail { get; set; }
        public string? Overview { get; set; }
    }

    public sealed class PartnerForm
    {
        public string? Name { get; set; }
        public string? Position { get; set; }
        public bool IsFounder { get; set; }
        public decimal? SharePercent { get; set; }
        public string? Notes { get; set; }
    }

    public sealed class DocumentForm
    {
        public string? Title { get; set; }
        public CompanyDocumentKind Kind { get; set; } = CompanyDocumentKind.Other;
        public string? Notes { get; set; }
        public IFormFile? File { get; set; }

        /// <summary>Staff uploads: let the company's own users see the document.</summary>
        public bool ShareWithClient { get; set; }
    }

    public sealed class IssueForm
    {
        public string? Problem { get; set; }
        public string? Recommendation { get; set; }
        public CompanyIssueStatus Status { get; set; }
    }

    public sealed class MeetingForm
    {
        /// <summary>From a datetime-local input: the Cairo wall-clock time.</summary>
        public DateTime? HeldAt { get; set; }
        public string? Place { get; set; }
        public string? Subject { get; set; }
        public string? Summary { get; set; }
        public string? Decisions { get; set; }
        public List<AttendeeForm> Attendees { get; set; } = new();
    }

    public sealed class AttendeeForm
    {
        public MeetingSide Side { get; set; }
        public string? Name { get; set; }
        public string? Title { get; set; }
        public string? Email { get; set; }
    }

    public sealed class SendMinutesForm
    {
        /// <summary>The ticked attendees' addresses.</summary>
        public List<string> Recipients { get; set; } = new();

        /// <summary>Other addresses, separated by commas or new lines.</summary>
        public string? More { get; set; }
    }
}
