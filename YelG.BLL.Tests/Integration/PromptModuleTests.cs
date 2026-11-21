using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YelG.BLL.Common;
using YelG.BLL.Services.Ai;
using YelG.BLL.ViewModel;
using YelG.Model.Enums;

namespace YelG.BLL.Tests.Integration
{
    /// <summary>
    /// The AI module against a scripted model (no real calls): settings, managing prompts, running them on a
    /// dataset, the run log, and the scope suggestions. The tests share one scripted client and one settings
    /// row, so they run one at a time (same collection) and each starts with a saved key.
    /// </summary>
    [Collection(ServiceDatabaseCollection.Name)]
    public class PromptModuleTests : IAsyncLifetime
    {
        private const long ManufacturingActivityId = 2;
        private const string ApiKey = "sk-ant-test-0123456789abcdefWXYZ";
        private readonly ServiceDatabase _db;

        public PromptModuleTests(ServiceDatabase db) => _db = db;

        public async Task InitializeAsync()
        {
            if (!OperatingSystem.IsWindows() || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("YELG_SKIP_LOCALDB"))) return;
            lock (_db.Ai.Requests) _db.Ai.Requests.Clear();
            _db.AiConfig.ApiKey = null;
            await using var admin = _db.AsAdmin();
            await admin.AiSettings.UpdateAsync(new SaveAiSettingsRequest(ApiKey, false, AiModels.Default, 16000));
        }

        public Task DisposeAsync()
        {
            _db.Ai.Answer = _ => new AiCallResult("{\"suggestions\":[]}", false, "test-model", 10, 5);
            _db.AiConfig.ApiKey = null;
            return Task.CompletedTask;
        }

        private static string Suggestions(params (string Title, string Priority)[] items) => JsonSerializer.Serialize(new
        {
            suggestions = items.Select(i => new
            {
                title = i.Title, rationale = "بناءً على إجابة [C05].", service_line = "المراجعة الداخلية",
                frequency = "Quarterly", priority = i.Priority, owner = "Shared"
            })
        });

        private void ModelAnswers(string text) => _db.Ai.Answer = r => new AiCallResult(text, false, r.Model, 1200, 300);

        private AiCallRequest LastRequest()
        {
            lock (_db.Ai.Requests) return _db.Ai.Requests.Last();
        }

        /// <summary>A company with a secret name, evaluated by reviewer 1 with a few answers.</summary>
        private async Task<(long EvaluationId, long CompanyId, string CompanyName)> EvaluatedCompanyAsync(bool withAnswers = true)
        {
            var name = "شركة سرية " + Guid.NewGuid().ToString("N")[..8];
            long evaluationId, companyId;
            await using (var admin = _db.AsAdmin())
            {
                companyId = (await admin.Companies.CreateAsync(new CreateCompanyRequest(name, ManufacturingActivityId, new[] { _db.ReviewerId }))).CompanyId;
                evaluationId = await admin.Context.Evaluations
                    .Where(e => e.CompanyId == companyId && e.ReviewerId == _db.ReviewerId).Select(e => e.Id).SingleAsync();
            }
            if (withAnswers)
            {
                await using var reviewer = _db.AsReviewer();
                var opened = await reviewer.Evaluations.GetAsync(evaluationId);
                await reviewer.Evaluations.SaveAsync(evaluationId, new SaveEvaluationRequest(
                    new Dictionary<string, IReadOnlyList<string>> { ["C05"] = new[] { "فصل كامل" }, ["C01"] = new[] { "نعم" } },
                    ConfidenceGrade.Medium, "العميل يخطط للتوسع", opened.RowVersion));
            }
            return (evaluationId, companyId, name);
        }

        private static SavePromptRequest NewPrompt(string title, string dataset = EvaluationDataset.DatasetKey,
            PromptOutputKind kind = PromptOutputKind.Text, string? model = null, bool active = true) => new(
            title, "وصف", dataset, kind, model, "أنت محلل مالي في YELG Advisory تكتب بإيجاز ووضوح.", "لخّص أهم ثلاثة مخاطر في نقاط قصيرة.", active);

        // ---------------- settings ----------------

        [LocalDbFact]
        public async Task The_api_key_is_stored_encrypted_never_shown_and_the_model_is_chosen_on_the_settings_screen()
        {
            await using var admin = _db.AsAdmin();

            var view = await admin.AiSettings.GetAsync();
            Assert.True(view.HasKey);
            Assert.Equal("…WXYZ", view.KeyHint);                       // only the last characters
            Assert.True(view.CanStoreKey);
            Assert.Equal(AiModels.Default, view.Model);
            Assert.Contains(view.Models, m => m.Id == "claude-sonnet-5-5");

            var stored = await admin.Context.AiSettings.AsNoTracking().SingleAsync();
            Assert.DoesNotContain("sk-ant", stored.ApiKeyCipher);     // not readable in the database
            Assert.Equal(ApiKey, _db.Encryption.Decrypt(stored.ApiKeyCipher!));
            Assert.False(await admin.Context.ActivityLogs.AnyAsync(l => l.Details.Contains(ApiKey)));   // nor in the activity log

            // an empty key field keeps the saved key; the model and the length change
            await admin.AiSettings.UpdateAsync(new SaveAiSettingsRequest("  ", false, "claude-sonnet-5-5", 8000));
            var credentials = await admin.AiSettings.ResolveAsync();
            Assert.Equal(new AiCredentials(ApiKey, "claude-sonnet-5-5", 8000), credentials);

            Assert.Contains("Claude Sonnet 5.5", await admin.AiSettings.TestAsync());
            lock (_db.Ai.Verified) Assert.Contains((ApiKey, "claude-sonnet-5-5"), _db.Ai.Verified);

            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.AiSettings.UpdateAsync(new SaveAiSettingsRequest(null, false, "gpt-something", 8000)));
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.AiSettings.UpdateAsync(new SaveAiSettingsRequest("short", false, AiModels.Default, 8000)));
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.AiSettings.UpdateAsync(new SaveAiSettingsRequest(null, false, AiModels.Default, 10)));

            // a wrong key is reported by the test button
            await admin.AiSettings.UpdateAsync(new SaveAiSettingsRequest("bad-key-0123456789-abcdefgh", false, AiModels.Default, 16000));
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.AiSettings.TestAsync());

            // removing the key switches AI off, unless the server's configuration has one
            await admin.AiSettings.UpdateAsync(new SaveAiSettingsRequest(null, true, AiModels.Default, 16000));
            Assert.False((await admin.AiSettings.GetAsync()).HasKey);
            Assert.Null(await admin.AiSettings.ResolveAsync());
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.AiSettings.TestAsync());

            _db.AiConfig.ApiKey = "sk-ant-from-configuration-000000";
            var fromConfig = await admin.AiSettings.GetAsync();
            Assert.True(fromConfig is { HasKey: true, KeyFromConfig: true, KeyHint: "" });
            Assert.Equal("sk-ant-from-configuration-000000", (await admin.AiSettings.ResolveAsync())!.ApiKey);

            await using var reviewer = _db.AsReviewer();
            await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.AiSettings.GetAsync());
            await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.AiSettings.UpdateAsync(new SaveAiSettingsRequest(ApiKey, false, AiModels.Default, 16000)));
        }

        // ---------------- managing prompts and running them on a dataset ----------------

        [LocalDbFact]
        public async Task An_admin_adds_a_prompt_links_it_to_a_dataset_and_runs_it_on_a_record()
        {
            var (evaluationId, companyId, companyName) = await EvaluatedCompanyAsync();
            await using var admin = _db.AsAdmin();
            var marker = Guid.NewGuid().ToString("N")[..8];

            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Prompts.CreateAsync(NewPrompt("x")));                          // no name
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Prompts.CreateAsync(NewPrompt("على بيانات مجهولة", "no-such-data")));
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Prompts.CreateAsync(
                NewPrompt("مهام من ملف الشركة", CompanyDataset.DatasetKey, PromptOutputKind.ScopeTasks)));                              // tasks need an evaluation
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Prompts.CreateAsync(NewPrompt("نموذج غريب", model: "gpt-x")));

            var onEvaluation = await admin.Prompts.CreateAsync(NewPrompt("مخاطر التقييم " + marker, model: "claude-haiku-5-5"));
            var onCompany = await admin.Prompts.CreateAsync(NewPrompt("ملخص ملف الشركة " + marker, CompanyDataset.DatasetKey));
            var switchedOff = await admin.Prompts.CreateAsync(NewPrompt("موقوف " + marker, active: false));

            var listed = (await admin.Prompts.ListTemplatesAsync()).Single(t => t.Key == onCompany);
            Assert.True(listed is { DatasetTitle: "ملف الشركة", OutputKind: PromptOutputKind.Text, IsBuiltIn: false, Model: null });

            // ---- on the evaluation's screen: the active prompts of that dataset, run with the prompt's own model
            var panel = await admin.Prompts.PanelAsync(EvaluationDataset.DatasetKey, evaluationId);
            Assert.True(panel is { IsAvailable: true, CanRun: true });
            Assert.Contains(panel.Items, i => i.Key == onEvaluation && i.Results.Count == 0);
            Assert.Contains(panel.Items, i => i.Key == PromptCatalog.ScopeSuggestions && i.OutputKind == PromptOutputKind.ScopeTasks);   // the built-in one
            Assert.DoesNotContain(panel.Items, i => i.Key == onCompany || i.Key == switchedOff);

            ModelAnswers("١. فصل المهام\n٢. الإقفال الشهري");
            await admin.Prompts.RunTextAsync(onEvaluation, evaluationId);
            var sent = LastRequest();
            Assert.Equal((ApiKey, "claude-haiku-5-5", 16000), (sent.ApiKey, sent.Model, sent.MaxTokens));
            Assert.Null(sent.JsonSchema);                                      // a text prompt asks for plain text
            Assert.StartsWith("لخّص أهم ثلاثة مخاطر", sent.User);
            Assert.Contains("[C05]", sent.User);
            Assert.DoesNotContain(companyName, sent.User);

            ModelAnswers("تحليل ثانٍ");
            await admin.Prompts.RunTextAsync(onEvaluation, evaluationId);
            var results = (await admin.Prompts.PanelAsync(EvaluationDataset.DatasetKey, evaluationId)).Items.Single(i => i.Key == onEvaluation).Results;
            Assert.Equal(new[] { "تحليل ثانٍ", "١. فصل المهام\n٢. الإقفال الشهري" }, results.Select(r => r.Text));   // newest first, history kept
            Assert.Equal("مدير النظام", results[0].ByName);

            // ---- on the company's file: its own dataset, no names sent
            await admin.CompanyFiles.SavePartnerAsync(companyId, null, new SavePartnerRequest("منى فؤاد السرية", "رئيس مجلس الإدارة", true, 70m, null));
            await admin.CompanyFiles.SaveIssueAsync(companyId, null, new SaveIssueRequest("لا توجد تسويات بنكية", "تسوية شهرية", CompanyIssueStatus.Open));
            ModelAnswers("ملخص الملف");
            await admin.Prompts.RunTextAsync(onCompany, companyId);
            sent = LastRequest();
            Assert.Equal(AiModels.Default, sent.Model);                        // no model of its own: the settings' model
            Assert.Contains("رئيس مجلس الإدارة (مؤسس): 70%", sent.User);
            Assert.Contains("لا توجد تسويات بنكية", sent.User);
            Assert.DoesNotContain("منى فؤاد السرية", sent.User);
            Assert.DoesNotContain(companyName, sent.User);
            Assert.Equal("ملخص الملف", (await admin.Prompts.PanelAsync(CompanyDataset.DatasetKey, companyId)).Items.Single(i => i.Key == onCompany).Results.Single().Text);

            // ---- who may do what
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Prompts.RunTextAsync(switchedOff, evaluationId));
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Prompts.RunTextAsync(PromptCatalog.ScopeSuggestions, evaluationId));   // not a text prompt
            await using (var reviewer = _db.AsReviewer())
            {
                var seen = await reviewer.Prompts.PanelAsync(EvaluationDataset.DatasetKey, evaluationId);
                Assert.False(seen.CanRun);
                Assert.Equal(2, seen.Items.Single(i => i.Key == onEvaluation).Results.Count);   // a reviewer reads what was written
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.Prompts.RunTextAsync(onEvaluation, evaluationId));
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.Prompts.CreateAsync(NewPrompt("من مقيم")));
            }
            await using (var outsider = _db.AsReviewer2())
                await Assert.ThrowsAsync<ForbiddenException>(() => outsider.Prompts.PanelAsync(EvaluationDataset.DatasetKey, evaluationId));

            // ---- editing and deleting
            await admin.Prompts.UpdateAsync(onEvaluation, NewPrompt("مخاطر التقييم (معدل) " + marker, CompanyDataset.DatasetKey));
            Assert.DoesNotContain((await admin.Prompts.PanelAsync(EvaluationDataset.DatasetKey, evaluationId)).Items, i => i.Key == onEvaluation);   // moved to the other dataset

            await admin.Prompts.DeleteAsync(onCompany);
            await admin.Prompts.DeleteAsync(switchedOff);
            await admin.Prompts.DeleteAsync(onEvaluation);
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Prompts.DeleteAsync(PromptCatalog.ScopeSuggestions));   // built-in
            Assert.True(await admin.Context.PromptResults.AnyAsync(r => r.TemplateKey == onCompany && r.PromptTitle.Contains(marker)));   // what it wrote stays
        }

        // ---------------- scope suggestions ----------------

        [LocalDbFact]
        public async Task Suggestions_are_added_beside_the_generated_tasks_and_wait_for_an_admins_decision()
        {
            var (evaluationId, _, companyName) = await EvaluatedCompanyAsync();
            await using var admin = _db.AsAdmin();

            var before = (await admin.Scope.GenerateAsync(evaluationId))!.Tasks.Select(t => t.Template.Id).ToList();
            var existingTitle = (await admin.Scope.GenerateAsync(evaluationId))!.Tasks[0].Template.Title;
            ModelAnswers(Suggestions(("مراجعة ربع سنوية لصلاحيات النظام المحاسبي", "High"), (existingTitle + ".", "Low"),
                ("إعداد دليل سياسات للخزينة", "Medium"), ("مراجعة ربع سنوية لصلاحيات النظام المحاسبي", "High")));

            Assert.Equal(2, await admin.Advisor.SuggestAsync(evaluationId));   // the repeated and the already-existing title are dropped

            var sent = LastRequest();
            Assert.Contains("[C05]", sent.User);
            Assert.Contains("فصل كامل", sent.User);
            Assert.Contains("العميل يخطط للتوسع", sent.User);
            Assert.Contains(existingTitle, sent.User);
            Assert.DoesNotContain(companyName, sent.User + sent.System);        // the company's name is not sent
            Assert.Contains("\"suggestions\"", sent.JsonSchema);

            var list = await admin.Advisor.ListAsync(evaluationId);
            Assert.Equal(new[] { "مراجعة ربع سنوية لصلاحيات النظام المحاسبي", "إعداد دليل سياسات للخزينة" }, list.Select(i => i.Title));   // high priority first
            Assert.All(list, i => Assert.Equal(ScopeSuggestionStatus.Suggested, i.Status));
            Assert.Equal((TaskFrequency.Quarterly, TaskOwner.Shared), (list[0].Frequency, list[0].Owner));

            // the tasks generated from the answers are untouched
            Assert.Equal(before, (await admin.Scope.GenerateAsync(evaluationId))!.Tasks.Select(t => t.Template.Id));

            // accept one, dismiss the other; a new run replaces nothing that was decided and repeats neither
            Assert.Equal(evaluationId, await admin.Advisor.DecideAsync(list[0].Id, ScopeSuggestionStatus.Accepted));
            await admin.Advisor.DecideAsync(list[1].Id, ScopeSuggestionStatus.Dismissed);
            ModelAnswers(Suggestions(("إعداد دليل سياسات للخزينة", "Medium"), ("جرد مفاجئ للخزينة", "Medium")));
            Assert.Equal(1, await admin.Advisor.SuggestAsync(evaluationId));

            list = await admin.Advisor.ListAsync(evaluationId);
            Assert.Equal(new[] { ScopeSuggestionStatus.Suggested, ScopeSuggestionStatus.Accepted, ScopeSuggestionStatus.Dismissed }, list.Select(i => i.Status));
            Assert.Equal("جرد مفاجئ للخزينة", list[0].Title);
            Assert.Equal("مدير النظام", list[1].DecidedByName);
            Assert.Contains("(قُبلت)", LastRequest().User);                    // the model is told what was decided

            // a prompt the Admin wrote can suggest tasks too; it replaces the suggestion still waiting
            var own = await admin.Prompts.CreateAsync(NewPrompt("مهام الخزينة فقط", kind: PromptOutputKind.ScopeTasks));
            try
            {
                ModelAnswers(Suggestions(("مطابقة شهرية لحسابات الموردين", "Low")));
                await admin.Advisor.SuggestAsync(evaluationId, own);
                Assert.StartsWith("لخّص أهم ثلاثة مخاطر", LastRequest().User);
                Assert.Equal(new[] { "مطابقة شهرية لحسابات الموردين" },
                    (await admin.Advisor.ListAsync(evaluationId)).Where(i => i.Status == ScopeSuggestionStatus.Suggested).Select(i => i.Title));
            }
            finally
            {
                await admin.Prompts.DeleteAsync(own);
            }

            Assert.Equal(3, await admin.Context.PromptRuns.CountAsync(r => r.EntityId == evaluationId && r.Status == PromptRunStatus.Succeeded && r.InputTokens == 1200));
        }

        [LocalDbFact]
        public async Task Only_admins_ask_and_decide_and_reviewers_see_their_own_evaluations_suggestions()
        {
            var (evaluationId, _, _) = await EvaluatedCompanyAsync();
            ModelAnswers(Suggestions(("مراجعة عقود الموردين الرئيسيين", "Medium")));

            await using (var reviewer = _db.AsReviewer())
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.Advisor.SuggestAsync(evaluationId));

            long suggestionId;
            await using (var admin = _db.AsAdmin())
            {
                await admin.Advisor.SuggestAsync(evaluationId);
                suggestionId = (await admin.Advisor.ListAsync(evaluationId)).Single().Id;
            }

            await using (var reviewer = _db.AsReviewer())
            {
                Assert.Single(await reviewer.Advisor.ListAsync(evaluationId));
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.Advisor.DecideAsync(suggestionId, ScopeSuggestionStatus.Accepted));
            }

            await using var outsider = _db.AsReviewer2();
            await Assert.ThrowsAsync<ForbiddenException>(() => outsider.Advisor.ListAsync(evaluationId));
        }

        [LocalDbFact]
        public async Task Failures_are_explained_logged_and_leave_the_suggestions_as_they_were()
        {
            var (evaluationId, _, _) = await EvaluatedCompanyAsync();
            var (emptyId, _, _) = await EvaluatedCompanyAsync(withAnswers: false);
            await using var admin = _db.AsAdmin();

            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Advisor.SuggestAsync(emptyId));   // nothing to read yet

            ModelAnswers(Suggestions(("مهمة قائمة بانتظار القرار", "Medium")));
            await admin.Advisor.SuggestAsync(evaluationId);

            // no key: nothing is sent, and the screen is told AI is off
            await admin.AiSettings.UpdateAsync(new SaveAiSettingsRequest(null, true, AiModels.Default, 16000));
            Assert.False((await admin.Prompts.PanelAsync(EvaluationDataset.DatasetKey, evaluationId)).IsAvailable);
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Advisor.SuggestAsync(evaluationId));
            await admin.AiSettings.UpdateAsync(new SaveAiSettingsRequest(ApiKey, false, AiModels.Default, 16000));

            _db.Ai.Answer = _ => new AiCallResult(null, true, "test-model", 900, 0);                       // the model declined
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Advisor.SuggestAsync(evaluationId));

            _db.Ai.Answer = _ => throw new HttpRequestException("network down");                            // the provider is unreachable
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Advisor.SuggestAsync(evaluationId));

            ModelAnswers("{\"something\":\"else\"}");                                                       // not the agreed shape
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Advisor.SuggestAsync(evaluationId));

            Assert.Equal("مهمة قائمة بانتظار القرار", (await admin.Advisor.ListAsync(evaluationId)).Single().Title);

            var runs = await admin.Context.PromptRuns.Where(r => r.EntityId == evaluationId).OrderBy(r => r.Id).Select(r => r.Status).ToListAsync();
            Assert.Equal(new[] { PromptRunStatus.Succeeded, PromptRunStatus.Refused, PromptRunStatus.Failed, PromptRunStatus.Succeeded }, runs);
            Assert.Contains(await admin.Prompts.ListRunsAsync(), r => r.EntityId == evaluationId && r.Status == PromptRunStatus.Failed && r.UserName == "مدير النظام");
        }

        [LocalDbFact]
        public async Task The_built_in_prompt_can_be_reworded_switched_off_and_reset()
        {
            var (evaluationId, _, _) = await EvaluatedCompanyAsync();
            await using var admin = _db.AsAdmin();
            const string key = PromptCatalog.ScopeSuggestions;
            var builtIn = PromptCatalog.Default(key)!;
            SavePromptRequest Reworded(string system, string instructions, bool active) =>
                new(builtIn.Title, builtIn.Description, CompanyDataset.DatasetKey, PromptOutputKind.Text, null, system, instructions, active);

            await using (var reviewer = _db.AsReviewer())
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.Prompts.ListTemplatesAsync());

            var template = (await admin.Prompts.ListTemplatesAsync()).Single(t => t.Key == key);
            Assert.True(template is { IsBuiltIn: true, IsChanged: false, Dataset: EvaluationDataset.DatasetKey, OutputKind: PromptOutputKind.ScopeTasks });

            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Prompts.UpdateAsync(key, Reworded("قصير", builtIn.Instructions, true)));
            await Assert.ThrowsAsync<NotFoundException>(() => admin.Prompts.UpdateAsync("no.such.prompt", Reworded(builtIn.SystemPrompt, builtIn.Instructions, true)));

            try
            {
                var marker = "صياغة-" + Guid.NewGuid().ToString("N")[..8];
                await admin.Prompts.UpdateAsync(key, Reworded(builtIn.SystemPrompt + " " + marker, "ركّز على مخاطر الخزينة فقط. " + marker, true));
                template = (await admin.Prompts.ListTemplatesAsync()).Single(t => t.Key == key);
                Assert.True(template.IsChanged);
                // the form posted another dataset and output: a built-in prompt keeps its own
                Assert.Equal((EvaluationDataset.DatasetKey, PromptOutputKind.ScopeTasks), (template.Dataset, template.OutputKind));

                await admin.Advisor.SuggestAsync(evaluationId);
                var sent = LastRequest();
                Assert.EndsWith(marker, sent.System);
                Assert.StartsWith("ركّز على مخاطر الخزينة فقط. " + marker, sent.User);
                Assert.Contains("## الإجابات", sent.User);            // the evaluation's data follows the instructions

                await admin.Prompts.UpdateAsync(key, Reworded(builtIn.SystemPrompt, builtIn.Instructions + " " + marker, false));
                await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Advisor.SuggestAsync(evaluationId));   // switched off
            }
            finally
            {
                await admin.Prompts.UpdateAsync(key, Reworded(builtIn.SystemPrompt, builtIn.Instructions + " (معدل)", true));
                await admin.Prompts.ResetAsync(key);
            }
            Assert.False((await admin.Prompts.ListTemplatesAsync()).Single(t => t.Key == key).IsChanged);
        }
    }
}
