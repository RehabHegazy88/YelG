using YelG.BLL.Services.Ai;
using YelG.Model.Enums;

namespace YelG.BLL.ViewModel
{
    // ---------------- settings ----------------

    /// <param name="HasKey">A key is available (saved here, or set in the server's configuration).</param>
    /// <param name="KeyHint">The saved key's last characters ("…a1B2"); empty when the key comes from the configuration.</param>
    /// <param name="KeyFromConfig">No key is saved here; the one in the server's configuration is used.</param>
    /// <param name="CanStoreKey">The system's encryption key is set, so a key can be saved here.</param>
    public sealed record AiSettingsView(
        bool HasKey, string KeyHint, bool KeyFromConfig, bool CanStoreKey, string Model, int MaxTokens, IReadOnlyList<AiModel> Models);

    /// <param name="ApiKey">A new key; null or empty keeps the saved one.</param>
    /// <param name="RemoveKey">Deletes the saved key (AI stops working unless the configuration has one).</param>
    public sealed record SaveAiSettingsRequest(string? ApiKey, bool RemoveKey, string? Model, int MaxTokens);

    // ---------------- prompts ----------------

    public sealed record DatasetItem(string Key, string Title, string Description, bool SupportsScopeTasks);

    /// <param name="IsChanged">A built-in prompt whose wording differs from what the system shipped with.</param>
    public sealed record PromptTemplateItem(
        string Key, string Title, string Description, string Dataset, string DatasetTitle, PromptOutputKind OutputKind, string? Model,
        string SystemPrompt, string Instructions, bool IsActive, bool IsBuiltIn, bool IsChanged, DateTimeOffset UpdatedAt);

    /// <param name="Model">Null or empty uses the model of the AI settings.</param>
    public sealed record SavePromptRequest(
        string? Title, string? Description, string? Dataset, PromptOutputKind OutputKind, string? Model,
        string? SystemPrompt, string? Instructions, bool IsActive);

    public sealed record PromptRunItem(
        long Id, string TemplateTitle, string EntityType, long EntityId, string UserName, string Model,
        PromptRunStatus Status, long InputTokens, long OutputTokens, int DurationMs, DateTimeOffset StartedAt, string? Error);

    // ---------------- on a record's screen ----------------

    public sealed record PromptResultItem(long Id, string Text, string ByName, DateTimeOffset At);

    /// <param name="Results">What this prompt wrote about the record, newest first (text prompts only).</param>
    public sealed record PromptPanelItem(
        string Key, string Title, string Description, PromptOutputKind OutputKind, IReadOnlyList<PromptResultItem> Results);

    /// <summary>The prompts linked to a dataset, for the record open on its screen.</summary>
    /// <param name="IsAvailable">An API key is set, so prompts can run.</param>
    /// <param name="CanRun">This user may run prompts (Admins: every run costs money).</param>
    public sealed record PromptPanel(string Dataset, long EntityId, bool IsAvailable, bool CanRun, IReadOnlyList<PromptPanelItem> Items);

    // ---------------- scope suggestions ----------------

    public sealed record ScopeSuggestionItem(
        long Id, string Title, string Rationale, string ServiceLine, TaskFrequency Frequency, TaskPriority Priority,
        TaskOwner Owner, ScopeSuggestionStatus Status, string? DecidedByName, DateTimeOffset? DecidedAt, DateTimeOffset CreatedAt);
}
