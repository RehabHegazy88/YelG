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
    /// The generic part of the AI module. Admins manage prompts: each has a role, instructions, the dataset it
    /// reads (evaluation, company file…) and what its answer becomes. A prompt then shows on its dataset's
    /// screen and runs on the record open there. Every call is written to the run log.
    /// </summary>
    public interface IPromptService
    {
        /// <summary>Admin: every prompt, with the built-in ones added the first time.</summary>
        Task<List<PromptTemplateItem>> ListTemplatesAsync(CancellationToken ct = default);

        /// <summary>The kinds of data a prompt can be linked to.</summary>
        IReadOnlyList<DatasetItem> Datasets { get; }

        /// <summary>Admin: adds a prompt; returns its key.</summary>
        Task<string> CreateAsync(SavePromptRequest request, CancellationToken ct = default);

        /// <summary>Admin: changes a prompt. A built-in prompt keeps its dataset and output kind.</summary>
        Task UpdateAsync(string key, SavePromptRequest request, CancellationToken ct = default);

        /// <summary>Admin: deletes a prompt Admins added. What it already wrote stays with its records.</summary>
        Task DeleteAsync(string key, CancellationToken ct = default);

        /// <summary>Admin: puts a built-in prompt's wording back to what the system shipped with.</summary>
        Task ResetAsync(string key, CancellationToken ct = default);

        /// <summary>Admin: the latest calls, newest first.</summary>
        Task<List<PromptRunItem>> ListRunsAsync(CancellationToken ct = default);

        /// <summary>For a record's screen: the active prompts of its dataset with what each already wrote about it.</summary>
        Task<PromptPanel> PanelAsync(string dataset, long entityId, CancellationToken ct = default);

        /// <summary>Admin: runs a text prompt on a record and keeps the answer with it.</summary>
        Task RunTextAsync(string key, long entityId, CancellationToken ct = default);

        /// <summary>
        /// For features with their own answer shape (the scope suggestions): runs the prompt on
        /// <paramref name="data"/> and returns the JSON answer and the id of the logged run.
        /// </summary>
        Task<(string Json, long RunId)> RunJsonAsync(string key, PromptOutputKind kind, long entityId, string data, string jsonSchema,
            CancellationToken ct = default);
    }

    public sealed class PromptService : IPromptService
    {
        private const int RunsShown = 50;
        private const int ResultsShown = 5;

        private readonly IPromptRepository _prompts;
        private readonly IAiClient _client;
        private readonly IAiSettingsService _settings;
        private readonly IReadOnlyList<IPromptDataset> _datasets;
        private readonly IActivityLogRepository _log;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;
        private readonly TimeProvider _clock;

        public PromptService(IPromptRepository prompts, IAiClient client, IAiSettingsService settings, IEnumerable<IPromptDataset> datasets,
            IActivityLogRepository log, IUnitOfWork unitOfWork, ICurrentUser currentUser, TimeProvider clock)
        {
            _prompts = prompts;
            _client = client;
            _settings = settings;
            _datasets = datasets.ToList();
            _log = log;
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
            _clock = clock;
        }

        public IReadOnlyList<DatasetItem> Datasets =>
            _datasets.Select(d => new DatasetItem(d.Key, d.Title, d.Description, d.SupportsScopeTasks)).ToList();

        // ---------------- managing prompts ----------------

        public async Task<List<PromptTemplateItem>> ListTemplatesAsync(CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            foreach (var builtIn in PromptCatalog.Defaults) await EnsureAsync(builtIn.Key, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            return (await _prompts.ListTemplatesAsync(ct))
                .OrderBy(t => t.Dataset).ThenByDescending(t => t.IsBuiltIn).ThenBy(t => t.Title)
                .Select(t => new PromptTemplateItem(
                    t.Key, t.Title, t.Description, t.Dataset, _datasets.FirstOrDefault(d => d.Key == t.Dataset)?.Title ?? t.Dataset,
                    t.OutputKind, t.Model, t.SystemPrompt, t.Instructions, t.IsActive, t.IsBuiltIn, IsChanged(t), t.LastModifiedDate.AsUtc()))
                .ToList();
        }

        public async Task<string> CreateAsync(SavePromptRequest request, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var template = new PromptTemplate { Key = "custom-" + Guid.NewGuid().ToString("N")[..12] };
            Apply(template, request, isNew: true);
            _prompts.Add(template);
            _log.Add("PROMPT_TEMPLATE_CREATE", $"إضافة prompt: {template.Title} (على {DatasetOf(template.Dataset).Title})");
            await _unitOfWork.SaveChangesAsync(ct);
            return template.Key;
        }

        public async Task UpdateAsync(string key, SavePromptRequest request, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var template = await EnsureAsync(key, ct) ?? throw NoTemplate();
            Apply(template, request, isNew: false);
            _log.Add("PROMPT_TEMPLATE_UPDATE", $"تعديل prompt: {template.Title}{(template.IsActive ? "" : " (موقوف)")}");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        public async Task DeleteAsync(string key, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var template = await _prompts.GetTemplateAsync(key, ct) ?? throw NoTemplate();
            if (template.IsBuiltIn)
                throw new BusinessRuleException("هذا prompt أساسي في النظام ولا يُحذف. يمكنك إيقافه أو إعادة نصه الأصلي.");
            _prompts.Remove(template);
            _log.Add("PROMPT_TEMPLATE_DELETE", $"حذف prompt: {template.Title}");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        public async Task ResetAsync(string key, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var builtIn = PromptCatalog.Default(key) ?? throw NoTemplate();
            var template = await EnsureAsync(key, ct) ?? throw NoTemplate();

            template.Title = builtIn.Title;
            template.Description = builtIn.Description;
            template.SystemPrompt = builtIn.SystemPrompt;
            template.Instructions = builtIn.Instructions;
            _log.Add("PROMPT_TEMPLATE_UPDATE", $"إعادة prompt إلى نصه الأصلي: {template.Title}");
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

        // ---------------- on a record's screen ----------------

        public async Task<PromptPanel> PanelAsync(string dataset, long entityId, CancellationToken ct = default)
        {
            _currentUser.RequireUserId();
            await DatasetOf(dataset).EnsureAccessAsync(entityId, ct);

            foreach (var builtIn in PromptCatalog.Defaults.Where(t => t.Dataset == dataset)) await EnsureAsync(builtIn.Key, ct);
            await _unitOfWork.SaveChangesAsync(ct);

            var results = (await _prompts.ListResultsAsync(dataset, entityId, ct)).ToLookup(r => r.TemplateKey);
            var items = (await _prompts.ListTemplatesAsync(ct))
                .Where(t => t.Dataset == dataset && t.IsActive)
                .OrderByDescending(t => t.IsBuiltIn).ThenBy(t => t.Title)
                .Select(t => new PromptPanelItem(t.Key, t.Title, t.Description, t.OutputKind,
                    results[t.Key].Take(ResultsShown)
                        .Select(r => new PromptResultItem(r.Id, r.Text, r.AddedBy.DisplayName, r.AddedDate.AsUtc())).ToList()))
                .ToList();

            return new PromptPanel(dataset, entityId, await _settings.ResolveAsync(ct) is not null, _currentUser.IsAdmin, items);
        }

        public async Task RunTextAsync(string key, long entityId, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var template = await EnsureAsync(key, ct) ?? throw NoTemplate();
            if (template.OutputKind != PromptOutputKind.Text)
                throw new BusinessRuleException("هذا prompt يقترح مهامًا لنطاق العمل؛ يُشغَّل من صفحة نطاق العمل.");

            var data = await DatasetOf(template.Dataset).BuildAsync(entityId, ct);
            var (text, runId) = await ExecuteAsync(template, entityId, data.Text, jsonSchema: null, ct);

            _prompts.Add(new PromptResult
            {
                TemplateKey = template.Key, PromptTitle = template.Title, Dataset = template.Dataset, EntityId = entityId,
                Text = Text.CleanMultiline(text, 20000), PromptRunId = runId
            });
            _log.Add("AI_PROMPT_RUN", $"تشغيل prompt «{template.Title}» على {data.Label}");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        public async Task<(string Json, long RunId)> RunJsonAsync(string key, PromptOutputKind kind, long entityId, string data, string jsonSchema,
            CancellationToken ct = default)
        {
            _currentUser.RequireUserId();
            var template = await EnsureAsync(key, ct) ?? throw NoTemplate();
            if (template.OutputKind != kind) throw new BusinessRuleException($"«{template.Title}» لا يصلح لهذا الاستخدام.");
            return await ExecuteAsync(template, entityId, data, jsonSchema, ct);
        }

        // ---------------- the call ----------------

        /// <summary>One call to the model, logged whatever happens. Returns the answer and the run's id.</summary>
        private async Task<(string Text, long RunId)> ExecuteAsync(PromptTemplate template, long entityId, string data, string? jsonSchema,
            CancellationToken ct)
        {
            var userId = _currentUser.RequireUserId();
            var credentials = await _settings.ResolveAsync(ct)
                ?? throw new BusinessRuleException("خدمة الذكاء الاصطناعي غير مفعّلة بعد: يضيف الـAdmin مفتاح الخدمة من «إعدادات الذكاء الاصطناعي».");
            if (!template.IsActive)
                throw new BusinessRuleException($"«{template.Title}» موقوف. يفعّله الـAdmin من صفحة إدارة الـprompts.");

            var model = AiModels.IsKnown(template.Model) ? template.Model! : credentials.Model;
            var run = new PromptRun
            {
                TemplateKey = template.Key, EntityType = template.Dataset, EntityId = entityId, UserId = userId,
                Model = model, StartedAt = _clock.GetUtcNow()
            };
            _prompts.Add(run);

            var watch = Stopwatch.StartNew();
            AiCallResult result;
            try
            {
                result = await _client.CompleteAsync(new AiCallRequest(credentials.ApiKey, model, credentials.MaxTokens,
                    template.SystemPrompt, template.Instructions + "\n\n" + data, jsonSchema), ct);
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

            run.Model = Cut(result.Model.Length > 0 ? result.Model : model, 80);
            run.InputTokens = result.InputTokens;
            run.OutputTokens = result.OutputTokens;
            run.DurationMs = (int)watch.ElapsedMilliseconds;

            if (result.Refused || string.IsNullOrWhiteSpace(result.Text))
            {
                run.Status = PromptRunStatus.Refused;
                run.Error = "النموذج لم يُجب على الطلب.";
                await _unitOfWork.SaveChangesAsync(ct);
                throw new BusinessRuleException("لم يُجب النموذج على هذا الطلب. راجعي نص الـprompt، أو حاولي مرة أخرى.");
            }

            run.Status = PromptRunStatus.Succeeded;
            await _unitOfWork.SaveChangesAsync(ct);
            return (result.Text, run.Id);
        }

        // ---------------- helpers ----------------

        private void Apply(PromptTemplate template, SavePromptRequest request, bool isNew)
        {
            var title = Text.Clean(request.Title, 150);
            if (title.Length < 3) throw new BusinessRuleException("اكتبي اسمًا للـprompt.");
            var system = Text.CleanMultiline(request.SystemPrompt, 4000);
            var instructions = Text.CleanMultiline(request.Instructions, 8000);
            if (system.Length < 20) throw new BusinessRuleException("اكتبي دور النموذج (من هو وكيف يتصرف) في 20 حرفًا على الأقل.");
            if (instructions.Length < 20) throw new BusinessRuleException("اكتبي التعليمات (المطلوب من النموذج) في 20 حرفًا على الأقل.");

            var model = string.IsNullOrWhiteSpace(request.Model) ? null : request.Model.Trim();
            if (model is not null && !AiModels.IsKnown(model)) throw new BusinessRuleException("اختاري نموذجًا من القائمة.");

            if (!template.IsBuiltIn)
            {
                // A built-in prompt's dataset and output are part of the feature that uses it.
                var dataset = DatasetOf(request.Dataset);
                if (!Enum.IsDefined(request.OutputKind)) throw new BusinessRuleException("نوع الناتج غير صالح.");
                if (request.OutputKind == PromptOutputKind.ScopeTasks && !dataset.SupportsScopeTasks)
                    throw new BusinessRuleException($"اقتراح مهام لنطاق العمل متاح مع بيانات التقييم فقط، وليس مع «{dataset.Title}».");
                template.Dataset = dataset.Key;
                template.OutputKind = request.OutputKind;
                template.Module = dataset.Title;
            }

            template.Title = title;
            template.Description = Text.Clean(request.Description, 500);
            template.SystemPrompt = system;
            template.Instructions = instructions;
            template.Model = model;
            template.IsActive = request.IsActive;
        }

        private IPromptDataset DatasetOf(string? key) =>
            _datasets.FirstOrDefault(d => d.Key == key) ?? throw new BusinessRuleException("اختاري البيانات التي يعمل عليها الـprompt.");

        /// <summary>The stored prompt; a built-in one is copied to the database the first time (saved by the caller).</summary>
        private async Task<PromptTemplate?> EnsureAsync(string key, CancellationToken ct)
        {
            var template = await _prompts.GetTemplateAsync(key, ct);
            var builtIn = PromptCatalog.Default(key);
            if (template is null && builtIn is null) return null;

            if (template is null)
            {
                template = new PromptTemplate
                {
                    Key = builtIn!.Key, Title = builtIn.Title, Description = builtIn.Description,
                    SystemPrompt = builtIn.SystemPrompt, Instructions = builtIn.Instructions
                };
                _prompts.Add(template);
            }
            if (builtIn is not null)
            {
                // Also brings a row stored before prompts had datasets up to date.
                template.IsBuiltIn = true;
                template.Dataset = builtIn.Dataset;
                template.OutputKind = builtIn.OutputKind;
                template.Module = builtIn.Module;
            }
            return template;
        }

        private static bool IsChanged(PromptTemplate template) =>
            PromptCatalog.Default(template.Key) is { } builtIn
            && (builtIn.SystemPrompt != template.SystemPrompt || builtIn.Instructions != template.Instructions || builtIn.Title != template.Title);

        private static string Cut(string value, int max) => value.Length <= max ? value : value[..max];

        private static NotFoundException NoTemplate() => new("الـprompt المطلوب غير موجود.");
    }
}
