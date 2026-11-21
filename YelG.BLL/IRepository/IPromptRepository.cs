using YelG.Model.Ai;

namespace YelG.BLL.IRepository
{
    public interface IPromptRepository
    {
        /// <summary>Tracked.</summary>
        Task<PromptTemplate?> GetTemplateAsync(string key, CancellationToken ct = default);

        Task<List<PromptTemplate>> ListTemplatesAsync(CancellationToken ct = default);

        /// <summary>The latest runs with their users, newest first.</summary>
        Task<List<PromptRun>> ListRunsAsync(int take, CancellationToken ct = default);

        /// <summary>An evaluation's suggestions (tracked), oldest first.</summary>
        Task<List<ScopeSuggestion>> ListSuggestionsAsync(long evaluationId, CancellationToken ct = default);

        Task<ScopeSuggestion?> GetSuggestionAsync(long suggestionId, CancellationToken ct = default);

        /// <summary>The single settings row (tracked), or null before anything was saved.</summary>
        Task<AiSettings?> GetSettingsAsync(CancellationToken ct = default);

        /// <summary>What text prompts wrote about one record, newest first, with who ran them.</summary>
        Task<List<PromptResult>> ListResultsAsync(string dataset, long entityId, CancellationToken ct = default);

        void Add(AiSettings settings);
        void Add(PromptResult result);
        void Remove(PromptTemplate template);

        void Add(PromptTemplate template);
        void Add(PromptRun run);
        void Add(ScopeSuggestion suggestion);

        /// <summary>Physical delete: a suggestion nobody decided on is replaced by the next run's.</summary>
        void Remove(ScopeSuggestion suggestion);
    }
}
