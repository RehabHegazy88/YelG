using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using YelG.BLL.Common;
using YelG.BLL.Services.Ai;
using YelG.BLL.ViewModel;
using YelG.Model.Enums;

namespace YelG.BLL.Tests.Integration
{
    /// <summary>
    /// The AI module against a scripted model (no real calls): prompts, the run log, and the scope suggestions.
    /// The tests share one scripted client, so they run one at a time.
    /// </summary>
    [Collection(ServiceDatabaseCollection.Name)]
    public class PromptModuleTests : IDisposable
    {
        private const long ManufacturingActivityId = 2;
        private readonly ServiceDatabase _db;

        public PromptModuleTests(ServiceDatabase db)
        {
            _db = db;
            _db.Ai.IsConfigured = true;
            lock (_db.Ai.Requests) _db.Ai.Requests.Clear();
        }

        public void Dispose()
        {
            _db.Ai.IsConfigured = true;
            _db.Ai.Answer = _ => new AiJsonResult("{\"suggestions\":[]}", false, "test-model", 10, 5);
        }

        private static string Suggestions(params (string Title, string Priority)[] items) => JsonSerializer.Serialize(new
        {
            suggestions = items.Select(i => new
            {
                title = i.Title, rationale = "بناءً على إجابة [C05].", service_line = "المراجعة الداخلية",
                frequency = "Quarterly", priority = i.Priority, owner = "Shared"
            })
        });

        private void ModelAnswers(string json) => _db.Ai.Answer = _ => new AiJsonResult(json, false, "test-model", 1200, 300);

        /// <summary>A company with a secret name, evaluated by reviewer 1 with a few answers; returns that evaluation.</summary>
        private async Task<(long EvaluationId, string CompanyName)> EvaluatedCompanyAsync(bool withAnswers = true)
        {
            var name = "شركة سرية " + Guid.NewGuid().ToString("N")[..8];
            long evaluationId;
            await using (var admin = _db.AsAdmin())
            {
                var company = await admin.Companies.CreateAsync(new CreateCompanyRequest(name, ManufacturingActivityId, new[] { _db.ReviewerId }));
                evaluationId = await admin.Context.Evaluations
                    .Where(e => e.CompanyId == company.CompanyId && e.ReviewerId == _db.ReviewerId).Select(e => e.Id).SingleAsync();
            }
            if (withAnswers)
            {
                await using var reviewer = _db.AsReviewer();
                var opened = await reviewer.Evaluations.GetAsync(evaluationId);
                await reviewer.Evaluations.SaveAsync(evaluationId, new SaveEvaluationRequest(
                    new Dictionary<string, IReadOnlyList<string>> { ["C05"] = new[] { "فصل كامل" }, ["C01"] = new[] { "نعم" } },
                    ConfidenceGrade.Medium, "العميل يخطط للتوسع", opened.RowVersion));
            }
            return (evaluationId, name);
        }

        [LocalDbFact]
        public async Task Suggestions_are_added_beside_the_generated_tasks_and_wait_for_an_admins_decision()
        {
            var (evaluationId, companyName) = await EvaluatedCompanyAsync();
            await using var admin = _db.AsAdmin();

            var before = (await admin.Scope.GenerateAsync(evaluationId))!.Tasks.Select(t => t.Template.Id).ToList();
            var existingTitle = (await admin.Scope.GenerateAsync(evaluationId))!.Tasks[0].Template.Title;
            ModelAnswers(Suggestions(("مراجعة ربع سنوية لصلاحيات النظام المحاسبي", "High"), (existingTitle + ".", "Low"),
                ("إعداد دليل سياسات للخزينة", "Medium"), ("مراجعة ربع سنوية لصلاحيات النظام المحاسبي", "High")));

            Assert.Equal(2, await admin.Advisor.SuggestAsync(evaluationId));   // the repeated and the already-existing title are dropped

            AiJsonRequest sent;
            lock (_db.Ai.Requests) sent = _db.Ai.Requests.Single();
            Assert.Contains("[C05]", sent.User);
            Assert.Contains("فصل كامل", sent.User);
            Assert.Contains("العميل يخطط للتوسع", sent.User);
            Assert.Contains(existingTitle, sent.User);
            Assert.DoesNotContain(companyName, sent.User + sent.System);        // the company's name is not sent
            Assert.Contains("\"suggestions\"", sent.JsonSchema);

            var list = await admin.Advisor.ListAsync(evaluationId);
            Assert.True(list.CanRun);
            Assert.Equal(new[] { "مراجعة ربع سنوية لصلاحيات النظام المحاسبي", "إعداد دليل سياسات للخزينة" }, list.Items.Select(i => i.Title));   // high priority first
            Assert.All(list.Items, i => Assert.Equal(ScopeSuggestionStatus.Suggested, i.Status));
            Assert.Equal(TaskFrequency.Quarterly, list.Items[0].Frequency);
            Assert.Equal(TaskOwner.Shared, list.Items[0].Owner);

            // the tasks generated from the answers are untouched
            Assert.Equal(before, (await admin.Scope.GenerateAsync(evaluationId))!.Tasks.Select(t => t.Template.Id));

            // accept one, dismiss the other; a new run replaces nothing that was decided and repeats neither
            Assert.Equal(evaluationId, await admin.Advisor.DecideAsync(list.Items[0].Id, ScopeSuggestionStatus.Accepted));
            await admin.Advisor.DecideAsync(list.Items[1].Id, ScopeSuggestionStatus.Dismissed);
            ModelAnswers(Suggestions(("إعداد دليل سياسات للخزينة", "Medium"), ("جرد مفاجئ للخزينة", "Medium")));
            Assert.Equal(1, await admin.Advisor.SuggestAsync(evaluationId));

            list = await admin.Advisor.ListAsync(evaluationId);
            Assert.Equal(new[] { ScopeSuggestionStatus.Suggested, ScopeSuggestionStatus.Accepted, ScopeSuggestionStatus.Dismissed }, list.Items.Select(i => i.Status));
            Assert.Equal("جرد مفاجئ للخزينة", list.Items[0].Title);
            Assert.Equal("مدير النظام", list.Items[1].DecidedByName);
            lock (_db.Ai.Requests) Assert.Contains("(قُبلت)", _db.Ai.Requests.Last().User);   // the model is told what was decided

            // a third run replaces the suggestion still waiting
            ModelAnswers(Suggestions(("مطابقة شهرية لحسابات الموردين", "Low")));
            await admin.Advisor.SuggestAsync(evaluationId);
            Assert.Equal(new[] { "مطابقة شهرية لحسابات الموردين" },
                (await admin.Advisor.ListAsync(evaluationId)).Items.Where(i => i.Status == ScopeSuggestionStatus.Suggested).Select(i => i.Title));

            Assert.Equal(3, await admin.Context.PromptRuns.CountAsync(r => r.EntityId == evaluationId && r.Status == PromptRunStatus.Succeeded && r.InputTokens == 1200));
        }

        [LocalDbFact]
        public async Task Only_admins_ask_and_decide_and_reviewers_see_their_own_evaluations_suggestions()
        {
            var (evaluationId, _) = await EvaluatedCompanyAsync();
            ModelAnswers(Suggestions(("مراجعة عقود الموردين الرئيسيين", "Medium")));

            await using (var reviewer = _db.AsReviewer())
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.Advisor.SuggestAsync(evaluationId));

            long suggestionId;
            await using (var admin = _db.AsAdmin())
            {
                await admin.Advisor.SuggestAsync(evaluationId);
                suggestionId = (await admin.Advisor.ListAsync(evaluationId)).Items.Single().Id;
            }

            await using (var reviewer = _db.AsReviewer())
            {
                var list = await reviewer.Advisor.ListAsync(evaluationId);
                Assert.False(list.CanRun);
                Assert.Single(list.Items);
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.Advisor.DecideAsync(suggestionId, ScopeSuggestionStatus.Accepted));
            }

            await using var outsider = _db.AsReviewer2();
            await Assert.ThrowsAsync<ForbiddenException>(() => outsider.Advisor.ListAsync(evaluationId));
        }

        [LocalDbFact]
        public async Task Failures_are_explained_logged_and_leave_the_suggestions_as_they_were()
        {
            var (evaluationId, _) = await EvaluatedCompanyAsync();
            var (emptyId, _) = await EvaluatedCompanyAsync(withAnswers: false);
            await using var admin = _db.AsAdmin();

            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Advisor.SuggestAsync(emptyId));   // nothing to read yet

            ModelAnswers(Suggestions(("مهمة قائمة بانتظار القرار", "Medium")));
            await admin.Advisor.SuggestAsync(evaluationId);

            _db.Ai.IsConfigured = false;
            Assert.False((await admin.Advisor.ListAsync(evaluationId)).IsAvailable);
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Advisor.SuggestAsync(evaluationId));
            _db.Ai.IsConfigured = true;

            _db.Ai.Answer = _ => new AiJsonResult(null, true, "test-model", 900, 0);                       // the model declined
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Advisor.SuggestAsync(evaluationId));

            _db.Ai.Answer = _ => throw new HttpRequestException("network down");                            // the provider is unreachable
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Advisor.SuggestAsync(evaluationId));

            ModelAnswers("{\"something\":\"else\"}");                                                       // not the agreed shape
            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Advisor.SuggestAsync(evaluationId));

            Assert.Equal("مهمة قائمة بانتظار القرار", (await admin.Advisor.ListAsync(evaluationId)).Items.Single().Title);

            var runs = await admin.Context.PromptRuns.Where(r => r.EntityId == evaluationId).OrderBy(r => r.Id).Select(r => r.Status).ToListAsync();
            Assert.Equal(new[] { PromptRunStatus.Succeeded, PromptRunStatus.Refused, PromptRunStatus.Failed, PromptRunStatus.Succeeded }, runs);
            Assert.Contains((await admin.Prompts.ListRunsAsync()), r => r.EntityId == evaluationId && r.Status == PromptRunStatus.Failed && r.UserName == "مدير النظام");
        }

        [LocalDbFact]
        public async Task Admins_edit_the_prompt_and_the_next_run_uses_the_new_wording()
        {
            var (evaluationId, _) = await EvaluatedCompanyAsync();
            await using var admin = _db.AsAdmin();
            const string key = PromptCatalog.ScopeSuggestions;
            var builtIn = PromptCatalog.Default(key)!;

            await using (var reviewer = _db.AsReviewer())
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.Prompts.ListTemplatesAsync());

            var template = (await admin.Prompts.ListTemplatesAsync()).Single(t => t.Key == key);
            Assert.False(template.IsChanged);

            await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Prompts.UpdateTemplateAsync(key, new UpdatePromptTemplateRequest("قصير", builtIn.Instructions, true)));
            await Assert.ThrowsAsync<NotFoundException>(() => admin.Prompts.UpdateTemplateAsync("no.such.prompt", new UpdatePromptTemplateRequest(builtIn.SystemPrompt, builtIn.Instructions, true)));

            try
            {
                var marker = "صياغة-" + Guid.NewGuid().ToString("N")[..8];
                await admin.Prompts.UpdateTemplateAsync(key, new UpdatePromptTemplateRequest(
                    builtIn.SystemPrompt + " " + marker, "ركّز على مخاطر الخزينة فقط. " + marker, true));
                Assert.True((await admin.Prompts.ListTemplatesAsync()).Single(t => t.Key == key).IsChanged);

                await admin.Advisor.SuggestAsync(evaluationId);
                AiJsonRequest sent;
                lock (_db.Ai.Requests) sent = _db.Ai.Requests.Last();
                Assert.EndsWith(marker, sent.System);
                Assert.StartsWith("ركّز على مخاطر الخزينة فقط. " + marker, sent.User);
                Assert.Contains("## الإجابات", sent.User);            // the evaluation's data follows the instructions

                // a switched-off prompt does not run
                await admin.Prompts.UpdateTemplateAsync(key, new UpdatePromptTemplateRequest(builtIn.SystemPrompt, builtIn.Instructions + " " + marker, false));
                await Assert.ThrowsAsync<BusinessRuleException>(() => admin.Advisor.SuggestAsync(evaluationId));
            }
            finally
            {
                await admin.Prompts.UpdateTemplateAsync(key, new UpdatePromptTemplateRequest(builtIn.SystemPrompt, builtIn.Instructions + " (معدل)", true));
                await admin.Prompts.ResetTemplateAsync(key);
            }
            Assert.False((await admin.Prompts.ListTemplatesAsync()).Single(t => t.Key == key).IsChanged);
        }
    }
}
