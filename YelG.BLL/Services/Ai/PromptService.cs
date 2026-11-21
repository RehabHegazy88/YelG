using System.Diagnostics;
using YelG.BLL.Common;
using YelG.BLL.IRepository;
using YelG.BLL.ViewModel;
using YelG.DAL.Abstractions;
using YelG.Model.Ai;
using YelG.Model.Enums;

namespace YelG.BLL.Services.Ai
{
    /// <summary>
    /// The generic part of the AI module: the prompts Admins edit, and one way to run a prompt on some data
    /// and get a JSON answer back, with every call written to the run log. Features (the scope suggestions
    /// first) build their data and read the answer; they never call the provider themselves.
    /// </summary>
    public interface IPromptService
    {
        /// <summary>The provider is configured, so prompts can run.</summary>
        bool IsAvailable { get; }

        /// <summary>Admin: every prompt, with the built-in ones added the first time.</summary>
        Task<List<PromptTemplateItem>> ListTemplatesAsync(CancellationToken ct = default);

        Task UpdateTemplateAsync(string key, UpdatePromptTemplateRequest request, CancellationToken ct = default);

        /// <summary>Admin: puts a built-in prompt's wording back to what the system shipped with.</summary>
        Task ResetTemplateAsync(string key, CancellationToken ct = default);

        /// <summary>Admin: the latest calls, newest first.</summary>
        Task<List<PromptRunItem>> ListRunsAsync(CancellationToken ct = default);

        /// <summary>
        /// Runs the prompt <paramref name="key"/> on <paramref name="data"/> and returns the JSON answer and the
        /// id of the logged run. Throws a business exception when AI is not available, the prompt is switched
        /// off, the call fails, or the model declines.
        /// </summary>
        Task<(string Json, long RunId)> RunJsonAsync(string key, string entityType, long entityId, string data, string jsonSchema,
            CancellationToken ct = default);
    }

    public sealed class PromptService : IPromptService
    {
        private const int RunsShown = 50;

        private readonly IPromptRepository _prompts;
        private readonly IAiClient _client;
        private readonly IActivityLogRepository _log;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;
        private readonly TimeProvider _clock;

        public PromptService(IPromptRepository prompts, IAiClient client, IActivityLogRepository log, IUnitOfWork unitOfWork,
            ICurrentUser currentUser, TimeProvider clock)
        {
            _prompts = prompts;
            _client = client;
            _log = log;
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
            _clock = clock;
        }

        public bool IsAvailable => _client.IsConfigured;

        public async Task<List<PromptTemplateItem>> ListTemplatesAsync(CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            foreach (var builtIn in PromptCatalog.Defaults) await EnsureAsync(builtIn.Key, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return (await _prompts.ListTemplatesAsync(ct)).Select(t => new PromptTemplateItem(
                t.Key, t.Title, t.Module, t.Description, t.SystemPrompt, t.Instructions, t.IsActive,
                IsChanged(t), t.LastModifiedDate.AsUtc())).ToList();
        }

        public async Task UpdateTemplateAsync(string key, UpdatePromptTemplateRequest request, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var template = await EnsureAsync(key, ct) ?? throw NoTemplate();

            var system = Text.CleanMultiline(request.SystemPrompt, 4000);
            var instructions = Text.CleanMultiline(request.Instructions, 8000);
            if (system.Length < 20) throw new BusinessRuleException("اكتبي دور النموذج (من هو وكيف يتصرف) في 20 حرفًا على الأقل.");
            if (instructions.Length < 20) throw new BusinessRuleException("اكتبي التعليمات (المطلوب من النموذج) في 20 حرفًا على الأقل.");

            template.SystemPrompt = system;
            template.Instructions = instructions;
            template.IsActive = request.IsActive;
            _log.Add("PROMPT_TEMPLATE_UPDATE", $"تعديل قالب الذكاء الاصطناعي: {template.Title}{(request.IsActive ? "" : " (موقوف)")}");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        public async Task ResetTemplateAsync(string key, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var builtIn = PromptCatalog.Default(key) ?? throw NoTemplate();
            var template = await EnsureAsync(key, ct) ?? throw NoTemplate();

            template.SystemPrompt = builtIn.SystemPrompt;
            template.Instructions = builtIn.Instructions;
            _log.Add("PROMPT_TEMPLATE_UPDATE", $"إعادة قالب الذكاء الاصطناعي إلى نصه الأصلي: {template.Title}");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        public async Task<List<PromptRunItem>> ListRunsAsync(CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var titles = (await _prompts.ListTemplatesAsync(ct)).ToDictionary(t => t.Key, t => t.Title);
            return (await _prompts.ListRunsAsync(RunsShown, ct)).Select(r => new PromptRunItem(
                r.Id, titles.GetValueOrDefault(r.TemplateKey, r.TemplateKey), r.EntityType, r.EntityId, r.User.DisplayName,
                r.Model, r.Status, r.InputTokens, r.OutputTokens, r.DurationMs, r.StartedAt, r.Error)).ToList();
        }

        public async Task<(string Json, long RunId)> RunJsonAsync(string key, string entityType, long entityId, string data, string jsonSchema,
            CancellationToken ct = default)
        {
            var userId = _currentUser.RequireUserId();
            if (!_client.IsConfigured)
                throw new BusinessRuleException("خدمة الذكاء الاصطناعي غير مفعّلة بعد: لم يُضبط مفتاح الخدمة في إعدادات النظام.");

            var template = await EnsureAsync(key, ct) ?? throw NoTemplate();
            if (!template.IsActive)
                throw new BusinessRuleException($"قالب «{template.Title}» موقوف. يفعّله الـAdmin من صفحة قوالب الذكاء الاصطناعي.");

            var run = new PromptRun
            {
                TemplateKey = key, EntityType = entityType, EntityId = entityId, UserId = userId, StartedAt = _clock.GetUtcNow()
            };
            _prompts.Add(run);

            var watch = Stopwatch.StartNew();
            AiJsonResult result;
            try
            {
                result = await _client.CompleteJsonAsync(
                    new AiJsonRequest(template.SystemPrompt, template.Instructions + "\n\n" + data, jsonSchema), ct);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // The failed call is still logged; the user sees the provider's plain message.
                run.Status = PromptRunStatus.Failed;
                run.DurationMs = (int)watch.ElapsedMilliseconds;
                run.Error = Cut(ex is YelgBusinessException ? ex.Message : ex.GetType().Name, 500);
                await _unitOfWork.SaveChangesAsync(ct);
                if (ex is YelgBusinessException) throw;
                throw new BusinessRuleException("تعذّر الحصول على رد من خدمة الذكاء الاصطناعي الآن. حاولي مرة أخرى بعد قليل.");
            }

            run.Model = Cut(result.Model, 80);
            run.InputTokens = result.InputTokens;
            run.OutputTokens = result.OutputTokens;
            run.DurationMs = (int)watch.ElapsedMilliseconds;

            if (result.Refused || string.IsNullOrWhiteSpace(result.Json))
            {
                run.Status = PromptRunStatus.Refused;
                run.Error = "النموذج لم يُجب على الطلب.";
                await _unitOfWork.SaveChangesAsync(ct);
                throw new BusinessRuleException("لم يُجب النموذج على هذا الطلب. راجعي نص القالب، أو حاولي مرة أخرى.");
            }

            run.Status = PromptRunStatus.Succeeded;
            await _unitOfWork.SaveChangesAsync(ct);
            return (result.Json, run.Id);
        }

        /// <summary>The stored prompt; a built-in one is copied to the database the first time (saved by the caller).</summary>
        private async Task<PromptTemplate?> EnsureAsync(string key, CancellationToken ct)
        {
            var template = await _prompts.GetTemplateAsync(key, ct);
            if (template is not null) return template;
            if (PromptCatalog.Default(key) is not { } builtIn) return null;

            template = new PromptTemplate
            {
                Key = builtIn.Key, Title = builtIn.Title, Module = builtIn.Module, Description = builtIn.Description,
                SystemPrompt = builtIn.SystemPrompt, Instructions = builtIn.Instructions
            };
            _prompts.Add(template);
            return template;
        }

        private static bool IsChanged(PromptTemplate template) =>
            PromptCatalog.Default(template.Key) is { } builtIn
            && (builtIn.SystemPrompt != template.SystemPrompt || builtIn.Instructions != template.Instructions);

        private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];

        private static NotFoundException NoTemplate() => new("قالب الذكاء الاصطناعي المطلوب غير موجود.");
    }
}
