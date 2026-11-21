using YelG.Model.Enums;

namespace YelG.BLL.ViewModel
{
    /// <param name="IsChanged">The wording differs from what the system shipped with.</param>
    public sealed record PromptTemplateItem(
        string Key, string Title, string Module, string Description, string SystemPrompt, string Instructions,
        bool IsActive, bool IsChanged, DateTimeOffset UpdatedAt);

    public sealed record UpdatePromptTemplateRequest(string? SystemPrompt, string? Instructions, bool IsActive);

    public sealed record PromptRunItem(
        long Id, string TemplateTitle, string EntityType, long EntityId, string UserName, string Model,
        PromptRunStatus Status, long InputTokens, long OutputTokens, int DurationMs, DateTimeOffset StartedAt, string? Error);

    public sealed record ScopeSuggestionItem(
        long Id, string Title, string Rationale, string ServiceLine, TaskFrequency Frequency, TaskPriority Priority,
        TaskOwner Owner, ScopeSuggestionStatus Status, string? DecidedByName, DateTimeOffset? DecidedAt, DateTimeOffset CreatedAt);

    /// <param name="IsAvailable">The AI provider is configured.</param>
    /// <param name="CanRun">This user may ask for suggestions and decide on them (Admins).</param>
    public sealed record ScopeSuggestions(bool IsAvailable, bool CanRun, IReadOnlyList<ScopeSuggestionItem> Items);
}
