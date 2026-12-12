using Microsoft.EntityFrameworkCore;
using YelG.BLL.IRepository;
using YelG.DAL.Data;
using YelG.Model.Ai;

namespace YelG.BLL.Repository.Ai
{
    public sealed class PromptRepository : IPromptRepository
    {
        private readonly YelgDbContext _context;

        public PromptRepository(YelgDbContext context)
        {
            _context = context;
        }

        public Task<PromptTemplate?> GetTemplateAsync(string key, CancellationToken ct = default) =>
            _context.PromptTemplates.FirstOrDefaultAsync(t => t.Key == key, ct);

        public Task<List<PromptTemplate>> ListTemplatesAsync(CancellationToken ct = default) =>
            _context.PromptTemplates.OrderBy(t => t.Module).ThenBy(t => t.Title).ToListAsync(ct);

        public Task<List<PromptRun>> ListRunsAsync(int take, CancellationToken ct = default)
        {
            return _context.PromptRuns
                .AsNoTracking()
                .Include(r => r.User)
                .OrderByDescending(r => r.StartedAt)
                .Take(take)
                .ToListAsync(ct);
        }

        public Task<List<ScopeSuggestion>> ListSuggestionsAsync(long evaluationId, CancellationToken ct = default)
        {
            return _context.ScopeSuggestions
                .Include(s => s.DecidedBy)
                .Where(s => s.EvaluationId == evaluationId)
                .OrderBy(s => s.Id)
                .ToListAsync(ct);
        }

        public Task<ScopeSuggestion?> GetSuggestionAsync(long suggestionId, CancellationToken ct = default) =>
            _context.ScopeSuggestions.Include(s => s.Evaluation).FirstOrDefaultAsync(s => s.Id == suggestionId, ct);

        public Task<AiSettings?> GetSettingsAsync(CancellationToken ct = default) =>
            _context.AiSettings.OrderBy(s => s.Id).FirstOrDefaultAsync(ct);

        public Task<List<PromptResult>> ListResultsAsync(string dataset, long entityId, CancellationToken ct = default)
        {
            return _context.PromptResults
                .AsNoTracking()
                .Include(r => r.AddedBy)
                .Where(r => r.Dataset == dataset && r.EntityId == entityId)
                .OrderByDescending(r => r.Id)
                .ToListAsync(ct);
        }

        public void Add(AiSettings settings) => _context.AiSettings.Add(settings);
        public void Add(PromptResult result) => _context.PromptResults.Add(result);
        public void Remove(PromptTemplate template) => _context.PromptTemplates.Remove(template);

        public void Add(PromptTemplate template) => _context.PromptTemplates.Add(template);
        public void Add(PromptRun run) => _context.PromptRuns.Add(run);
        public void Add(ScopeSuggestion suggestion) => _context.ScopeSuggestions.Add(suggestion);

        public void Remove(ScopeSuggestion suggestion) => _context.ScopeSuggestions.Remove(suggestion);
    }
}
