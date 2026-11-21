using System.Text;
using System.Text.Json;
using YelG.BLL.Common;
using YelG.BLL.IRepository;
using YelG.BLL.Services.Evaluations;
using YelG.BLL.ViewModel;
using YelG.DAL.Abstractions;
using YelG.Model.Ai;
using YelG.Model.Enums;

namespace YelG.BLL.Services.Ai
{
    /// <summary>
    /// The AI module's first use: it reads an evaluation (answers, score, the tasks already generated) and
    /// suggests extra tasks for the scope of work. Suggestions wait for an Admin's decision and never change
    /// or remove a generated task.
    /// </summary>
    public interface IScopeAdvisorService
    {
        /// <summary>The evaluation's suggestions, for whoever may see its scope of work.</summary>
        Task<List<ScopeSuggestionItem>> ListAsync(long evaluationId, CancellationToken ct = default);

        /// <summary>
        /// Admin: asks the model for suggestions. Suggestions nobody decided on are replaced; accepted and
        /// dismissed ones stay. Returns how many new suggestions were added.
        /// </summary>
        /// <param name="promptKey">A prompt that suggests scope tasks; null for the built-in one.</param>
        Task<int> SuggestAsync(long evaluationId, string? promptKey = null, CancellationToken ct = default);

        /// <summary>Admin: accepts or dismisses a suggestion (or puts a decided one back to waiting). Returns the evaluation's id.</summary>
        Task<long> DecideAsync(long suggestionId, ScopeSuggestionStatus status, CancellationToken ct = default);
    }

    public sealed class ScopeAdvisorService : IScopeAdvisorService
    {
        public const int MaxSuggestions = 6;

        /// <summary>The shape of the model's answer (JSON Schema).</summary>
        public const string Schema = """
            {
              "type": "object",
              "properties": {
                "suggestions": {
                  "type": "array",
                  "items": {
                    "type": "object",
                    "properties": {
                      "title": { "type": "string", "description": "عنوان المهمة في سطر واحد" },
                      "rationale": { "type": "string", "description": "سبب التوصية مع رموز الأسئلة التي بُنيت عليها" },
                      "service_line": { "type": "string", "description": "خط الخدمة، مثل: المحاسبة، الخزينة، المراجعة الداخلية" },
                      "frequency": { "type": "string", "enum": ["OneTime", "Weekly", "BiWeekly", "Monthly", "Quarterly", "SemiAnnual", "Annual", "AsNeeded"] },
                      "priority": { "type": "string", "enum": ["Low", "Medium", "High"] },
                      "owner": { "type": "string", "enum": ["YelgTeam", "Client", "Shared"] }
                    },
                    "required": ["title", "rationale", "service_line", "frequency", "priority", "owner"],
                    "additionalProperties": false
                  }
                }
              },
              "required": ["suggestions"],
              "additionalProperties": false
            }
            """;

        private readonly IPromptService _prompts;
        private readonly IPromptRepository _repository;
        private readonly IEvaluationService _evaluations;
        private readonly EvaluationDataset _dataset;
        private readonly IActivityLogRepository _log;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;
        private readonly TimeProvider _clock;

        public ScopeAdvisorService(IPromptService prompts, IPromptRepository repository, IEvaluationService evaluations,
            EvaluationDataset dataset, IActivityLogRepository log, IUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider clock)
        {
            _prompts = prompts;
            _repository = repository;
            _evaluations = evaluations;
            _dataset = dataset;
            _log = log;
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
            _clock = clock;
        }

        public async Task<List<ScopeSuggestionItem>> ListAsync(long evaluationId, CancellationToken ct = default)
        {
            await _evaluations.GetAsync(evaluationId, ct);   // refuses users who may not see this evaluation
            return (await _repository.ListSuggestionsAsync(evaluationId, ct))
                .OrderBy(s => s.Status).ThenByDescending(s => s.Priority).ThenBy(s => s.Id)
                .Select(s => new ScopeSuggestionItem(s.Id, s.Title, s.Rationale, s.ServiceLine, s.Frequency, s.Priority, s.Owner,
                    s.Status, s.DecidedBy?.DisplayName, s.DecidedAt, s.AddedDate.AsUtc()))
                .ToList();
        }

        public async Task<int> SuggestAsync(long evaluationId, string? promptKey = null, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var (data, taskTitles) = await _dataset.ReadAsync(evaluationId, ct);
            var existing = await _repository.ListSuggestionsAsync(evaluationId, ct);
            var decided = existing.Where(s => s.Status != ScopeSuggestionStatus.Suggested).ToList();

            var text = new StringBuilder(data.Text);
            if (decided.Count > 0)
            {
                text.AppendLine().AppendLine("## توصيات سابقة حُسم أمرها (لا تكررها)");
                foreach (var s in decided) text.AppendLine($"- {s.Title} ({(s.Status == ScopeSuggestionStatus.Accepted ? "قُبلت" : "رُفضت")})");
            }

            var (json, runId) = await _prompts.RunJsonAsync(promptKey ?? PromptCatalog.ScopeSuggestions, PromptOutputKind.ScopeTasks,
                evaluationId, text.ToString(), Schema, ct);

            // Titles already in the scope or already decided on are not suggested again.
            var known = taskTitles.Select(Normalize).Concat(decided.Select(s => Normalize(s.Title))).ToHashSet();

            foreach (var waiting in existing.Where(s => s.Status == ScopeSuggestionStatus.Suggested)) _repository.Remove(waiting);

            var added = 0;
            foreach (var suggestion in Parse(json))
            {
                if (added == MaxSuggestions) break;
                if (!known.Add(Normalize(suggestion.Title))) continue;
                suggestion.EvaluationId = evaluationId;
                suggestion.PromptRunId = runId;
                _repository.Add(suggestion);
                added++;
            }

            _log.Add("AI_SCOPE_SUGGESTED", $"توصيات الذكاء الاصطناعي لنطاق عمل {data.Label}: {added} مهمة مقترحة");
            await _unitOfWork.SaveChangesAsync(ct);
            return added;
        }

        public async Task<long> DecideAsync(long suggestionId, ScopeSuggestionStatus status, CancellationToken ct = default)
        {
            var adminId = _currentUser.RequireAdmin();
            if (!Enum.IsDefined(status)) throw new BusinessRuleException("قرار غير صالح.");
            var suggestion = await _repository.GetSuggestionAsync(suggestionId, ct)
                ?? throw new NotFoundException("هذه التوصية غير موجودة.");

            suggestion.Status = status;
            suggestion.DecidedById = status == ScopeSuggestionStatus.Suggested ? null : adminId;
            suggestion.DecidedAt = status == ScopeSuggestionStatus.Suggested ? null : _clock.GetUtcNow();

            var verb = status switch
            {
                ScopeSuggestionStatus.Accepted => "قبول",
                ScopeSuggestionStatus.Dismissed => "رفض",
                _ => "إعادة للانتظار:"
            };
            _log.Add("AI_SCOPE_DECIDED", $"{verb} توصية بمهمة: {suggestion.Title}");
            await _unitOfWork.SaveChangesAsync(ct);
            return suggestion.EvaluationId;
        }

        /// <summary>The model's answer as suggestions; anything malformed is a business error, never a crash.</summary>
        internal static List<ScopeSuggestion> Parse(string json)
        {
            try
            {
                using var document = JsonDocument.Parse(json);
                var list = new List<ScopeSuggestion>();
                foreach (var item in document.RootElement.GetProperty("suggestions").EnumerateArray())
                {
                    var title = Text.Clean(item.GetProperty("title").GetString(), 300);
                    if (title.Length < 3) continue;
                    list.Add(new ScopeSuggestion
                    {
                        Title = title,
                        Rationale = Text.CleanMultiline(item.GetProperty("rationale").GetString(), 2000),
                        ServiceLine = Text.Clean(item.GetProperty("service_line").GetString(), 120),
                        Frequency = Enum.TryParse<TaskFrequency>(item.GetProperty("frequency").GetString(), out var f) ? f : TaskFrequency.AsNeeded,
                        Priority = Enum.TryParse<TaskPriority>(item.GetProperty("priority").GetString(), out var p) ? p : TaskPriority.Medium,
                        Owner = Enum.TryParse<TaskOwner>(item.GetProperty("owner").GetString(), out var o) ? o : TaskOwner.YelgTeam
                    });
                }
                return list;
            }
            catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException)
            {
                throw new BusinessRuleException("رد النموذج لم يكن بالشكل المتوقع. حاولي مرة أخرى.");
            }
        }

        private static string Normalize(string title) => Text.Clean(title, 300).TrimEnd('.', '،', ' ').ToLowerInvariant();
    }
}
