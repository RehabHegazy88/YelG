using Microsoft.EntityFrameworkCore;
using YelG.BLL.Common;
using YelG.BLL.Scoring;
using YelG.BLL.ViewModel;
using YelG.Model.Enums;

namespace YelG.BLL.Tests.Integration
{
    /// <summary>The company's one scope of work, built on every counted evaluation of its latest round.</summary>
    [Collection(ServiceDatabaseCollection.Name)]
    public class CompanyScopeTests : IAsyncLifetime
    {
        private readonly ServiceDatabase _db;
        private readonly List<long> _rules = new();

        public CompanyScopeTests(ServiceDatabase db) => _db = db;

        public Task InitializeAsync() => Task.CompletedTask;

        /// <summary>The database is shared: the rules a test adds must not shape the scopes of other tests.</summary>
        public async Task DisposeAsync()
        {
            await using var admin = _db.AsAdmin();
            foreach (var id in _rules) await admin.TaskLibrary.DeleteRuleAsync(id);
        }

        private static string NewCode(string prefix) => prefix + "-" + Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();

        private static SaveTemplateRequest Template(string code, RoleHoursInput hours, string? driver = null) => new(
            code, "مهمة نطاق " + code, "Internal Audit", "دليل الإنجاز", "مهمة", TaskOwner.YelgTeam, null,
            hours, driver, driver is null ? 1 : 5, driver is null ? 1 : 4, TaskFrequency.Monthly, TaskPriority.Medium,
            DefaultIncluded: false, IsActive: true, BasisStatus.Approved, "Timesheet تجريبي");

        private static SaveRuleRequest Rule(string question, string value, long templateId, TaskPriority priority = TaskPriority.Medium) =>
            new(null, question, RuleOperator.Equals, value, RuleEffectType.AddProcedure, templateId, null, null, null, priority, true);

        private async Task<long> NewCompanyAsync(params long[] reviewers)
        {
            await using var admin = _db.AsAdmin();
            return (await admin.Companies.CreateAsync(new CreateCompanyRequest("نطاق شركة " + Guid.NewGuid().ToString("N")[..8], 1, reviewers))).CompanyId;
        }

        /// <summary>The user's evaluation in the company's latest round.</summary>
        private async Task<long> EvaluationIdAsync(long companyId, long reviewerId)
        {
            await using var admin = _db.AsAdmin();
            return await admin.Context.Evaluations.Where(e => e.CompanyId == companyId && e.ReviewerId == reviewerId)
                .OrderByDescending(e => e.Round.Number).Select(e => e.Id).FirstAsync();
        }

        private static async Task AnswerAsync(Session session, long evaluationId, Dictionary<string, IReadOnlyList<string>> answers, bool submit = true)
        {
            var opened = await session.Evaluations.GetAsync(evaluationId);
            var saved = await session.Evaluations.SaveAsync(evaluationId, new SaveEvaluationRequest(answers, null, null, opened.RowVersion));
            if (submit) await session.Evaluations.SubmitAsync(evaluationId, saved.RowVersion);
        }

        [LocalDbFact]
        public async Task The_scope_is_the_cautious_union_of_the_counted_evaluations()
        {
            long onlyFirst, both, sized;
            await using (var admin = _db.AsAdmin())
            {
                onlyFirst = await admin.TaskLibrary.SaveTemplateAsync(null, Template(NewCode("U"), new RoleHoursInput(1, 0, 0, 0)));
                both = await admin.TaskLibrary.SaveTemplateAsync(null, Template(NewCode("U"), new RoleHoursInput(2, 0, 0, 0)));
                sized = await admin.TaskLibrary.SaveTemplateAsync(null, Template(NewCode("U"), new RoleHoursInput(1, 0, 0, 0), driver: "A08"));
                _rules.Add(await admin.TaskLibrary.SaveRuleAsync(null, Rule("C05", "فصل جزئي", onlyFirst, TaskPriority.High)));
                _rules.Add(await admin.TaskLibrary.SaveRuleAsync(null, Rule("C09", "غير منطبق", both)));
                _rules.Add(await admin.TaskLibrary.SaveRuleAsync(null, Rule("C09", "غير منطبق", sized)));
            }

            var companyId = await NewCompanyAsync(_db.ReviewerId, _db.Reviewer2Id);
            var first = await EvaluationIdAsync(companyId, _db.ReviewerId);
            var second = await EvaluationIdAsync(companyId, _db.Reviewer2Id);

            // nothing is submitted yet: no scope, and nothing to track
            await using (var admin = _db.AsAdmin())
            {
                var empty = await admin.Scope.GetCompanyScopeAsync(companyId);
                Assert.True(empty is { CanEdit: false, IsProvisional: true } && empty.Tasks.Count == 0 && empty.Basis.Count == 0);
                Assert.Equal(3, empty.Waiting.Count);                                          // both reviewers and the admin
            }

            await using (var reviewer = _db.AsReviewer())
                await AnswerAsync(reviewer, first, new() { ["C05"] = new[] { "فصل جزئي" }, ["C09"] = new[] { "غير منطبق" }, ["A08"] = new[] { "4" } });
            await using (var reviewer2 = _db.AsReviewer2())
                await AnswerAsync(reviewer2, second, new() { ["C09"] = new[] { "غير منطبق" }, ["A08"] = new[] { "12" } });

            await using (var admin = _db.AsAdmin())
            {
                var scope = await admin.Scope.GetCompanyScopeAsync(companyId);
                Assert.True(scope is { IsProvisional: true, CanEdit: true, RoundNumber: 1 });
                Assert.Equal(new[] { _db.ReviewerId, _db.Reviewer2Id }.OrderBy(x => x), scope.Basis.Select(b => b.ReviewerId).OrderBy(x => x));
                Assert.Equal(_db.AdminId, Assert.Single(scope.Waiting).ReviewerId);            // the admin's draft does not count

                var one = scope.Tasks.Single(t => t.Task.Template.Id == onlyFirst);            // one reviewer's answer is enough
                Assert.True(one is { FromAll: false, IsNew: false } && one.Reviewers.Count == 1);
                Assert.Equal(TaskPriority.High, one.Task.Priority);
                Assert.Contains(one.Sources, s => s.Text.Contains("فصل جزئي") && s.Reviewers.Count == 1);

                var shared = scope.Tasks.Single(t => t.Task.Template.Id == both);
                Assert.True(shared.FromAll);
                Assert.Equal(2, Assert.Single(shared.Sources).Reviewers.Count);                // the same reason, from both

                // 4 employees give factor 1, 12 give factor 3: the wider version is the one planned
                Assert.Equal(3, scope.Tasks.Single(t => t.Task.Template.Id == sized).Task.VolumeFactor);

                // once one evaluation is approved, the scope is built on approved evaluations only
                await admin.Evaluations.ApproveAsync(second, null);
                var approved = await admin.Scope.GetCompanyScopeAsync(companyId);
                Assert.False(approved.IsProvisional);
                Assert.Equal(_db.Reviewer2Id, Assert.Single(approved.Basis).ReviewerId);
                Assert.DoesNotContain(approved.Tasks, t => t.Task.Template.Id == onlyFirst);
                Assert.Contains(approved.Waiting, w => w.ReviewerId == _db.ReviewerId && w.Status == EvaluationStatus.Submitted);

                await admin.Evaluations.ApproveAsync(first, null);
                Assert.Contains((await admin.Scope.GetCompanyScopeAsync(companyId)).Tasks, t => t.Task.Template.Id == onlyFirst);
            }

            // a reviewer reads the scope without the other reviewer's answers or name; an outsider reads nothing
            await using (var reviewer2 = _db.AsReviewer2())
            {
                var mine = await reviewer2.Scope.GetCompanyScopeAsync(companyId);
                Assert.False(mine.CanEdit);
                var foreign = mine.Tasks.Single(t => t.Task.Template.Id == onlyFirst);
                Assert.DoesNotContain(foreign.Sources, s => s.Text.Contains("فصل جزئي"));
                Assert.Equal("مقيّم آخر", Assert.Single(foreign.Reviewers));
                Assert.Contains(mine.Tasks.Single(t => t.Task.Template.Id == both).Sources, s => s.Text.Contains("غير منطبق"));
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer2.Scope.UpdateItemAsync(companyId,
                    new UpdateScopeItemRequest(both, false, ScopeItemStatus.Completed, TaskOwner.Client, null, null, false)));
            }
            var elsewhere = await NewCompanyAsync();
            await using (var reviewer = _db.AsReviewer())
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer.Scope.GetCompanyScopeAsync(elsewhere));
        }

        [LocalDbFact]
        public async Task Tracking_and_leaving_a_task_out_belong_to_the_company_and_price_follows()
        {
            long kept, left;
            await using (var admin = _db.AsAdmin())
            {
                kept = await admin.TaskLibrary.SaveTemplateAsync(null, Template(NewCode("K"), new RoleHoursInput(1, 0, 0, 0)));
                left = await admin.TaskLibrary.SaveTemplateAsync(null, Template(NewCode("K"), new RoleHoursInput(4, 0, 0, 0)));
                _rules.Add(await admin.TaskLibrary.SaveRuleAsync(null, Rule("C01", "لا", kept)));
                _rules.Add(await admin.TaskLibrary.SaveRuleAsync(null, Rule("C01", "لا", left)));
            }
            var companyId = await NewCompanyAsync(_db.ReviewerId);
            var evaluationId = await EvaluationIdAsync(companyId, _db.ReviewerId);
            await using (var reviewer = _db.AsReviewer()) await AnswerAsync(reviewer, evaluationId, new() { ["C01"] = new[] { "لا" } });

            await using var session = _db.AsAdmin();
            var before = await session.Scope.GetCompanyScopeAsync(companyId);
            var hoursBefore = before.Included.Sum(t => t.Task.AnnualHours);

            await session.Scope.UpdateItemAsync(companyId, new UpdateScopeItemRequest(kept, false, ScopeItemStatus.InProgress, TaskOwner.Client,
                new DateOnly(2027, 1, 31), "خطاب الارتباط", false));
            await session.Scope.UpdateItemAsync(companyId, new UpdateScopeItemRequest(left, false, ScopeItemStatus.Planned, TaskOwner.YelgTeam,
                null, null, false, Excluded: true));

            var after = await session.Scope.GetCompanyScopeAsync(companyId);
            var tracked = after.Tasks.Single(t => t.Task.Template.Id == kept).Task.State;
            Assert.Equal((ScopeItemStatus.InProgress, TaskOwner.Client, new DateOnly(2027, 1, 31), "خطاب الارتباط"),
                (tracked.Status, tracked.Owner, tracked.DueDate!.Value, tracked.EvidenceNote));
            Assert.True(after.Tasks.Single(t => t.Task.Template.Id == left).Task.State.Excluded);     // still listed
            Assert.DoesNotContain(after.Included, t => t.Task.Template.Id == left);
            Assert.Equal(hoursBefore - 4m * 12, after.Included.Sum(t => t.Task.AnnualHours));         // 4 hours a month left out

            // the evaluation's own view reads the same tracking
            Assert.Equal(ScopeItemStatus.InProgress,
                (await session.Scope.GenerateAsync(evaluationId))!.Tasks.Single(t => t.Template.Id == kept).State.Status);

            var row = await session.Context.ScopeItems.SingleAsync(s => s.TaskTemplateId == left && s.Round.CompanyId == companyId);
            Assert.True(row.IsExcluded);
            await session.Scope.UpdateItemAsync(companyId, new UpdateScopeItemRequest(left, false, ScopeItemStatus.Planned, TaskOwner.YelgTeam, null, null, false));
            Assert.Contains((await session.Scope.GetCompanyScopeAsync(companyId)).Included, t => t.Task.Template.Id == left);
        }

        [LocalDbFact]
        public async Task A_re_evaluation_builds_a_new_scope_and_tells_what_it_added_and_dropped()
        {
            long old, added;
            await using (var admin = _db.AsAdmin())
            {
                old = await admin.TaskLibrary.SaveTemplateAsync(null, Template(NewCode("R"), new RoleHoursInput(1, 0, 0, 0)));
                added = await admin.TaskLibrary.SaveTemplateAsync(null, Template(NewCode("R"), new RoleHoursInput(1, 0, 0, 0)));
                _rules.Add(await admin.TaskLibrary.SaveRuleAsync(null, Rule("C01", "لا", old)));
                _rules.Add(await admin.TaskLibrary.SaveRuleAsync(null, Rule("C05", "فصل جزئي", added)));
            }
            var companyId = await NewCompanyAsync(_db.ReviewerId);
            var firstId = await EvaluationIdAsync(companyId, _db.ReviewerId);
            await using (var reviewer = _db.AsReviewer()) await AnswerAsync(reviewer, firstId, new() { ["C01"] = new[] { "لا" } });

            await using (var admin = _db.AsAdmin())
            {
                await admin.Evaluations.ApproveAsync(firstId, null);
                await admin.Scope.UpdateItemAsync(companyId, new UpdateScopeItemRequest(old, false, ScopeItemStatus.Completed, TaskOwner.YelgTeam, null, "تم", false));
                await admin.Companies.StartRoundAsync(companyId, new StartRoundRequest("بعد المعالجة", new[] { _db.ReviewerId }));

                // the new round has no counted evaluation yet: its scope is empty, and the old tracking stays with the old round
                var open = await admin.Scope.GetCompanyScopeAsync(companyId);
                Assert.True(open is { RoundNumber: 2, CanEdit: false } && open.Tasks.Count == 0);
            }

            var secondId = await EvaluationIdAsync(companyId, _db.ReviewerId);
            await using (var reviewer = _db.AsReviewer())
                await AnswerAsync(reviewer, secondId, new() { ["C01"] = new[] { "نعم" }, ["C05"] = new[] { "فصل جزئي" } });

            await using var session = _db.AsAdmin();
            var scope = await session.Scope.GetCompanyScopeAsync(companyId);
            Assert.Equal(("بعد المعالجة", YelG.Model.Evaluations.EvaluationRound.FirstTitle), (scope.RoundTitle, scope.PreviousRoundTitle));
            Assert.True(scope.Tasks.Single(t => t.Task.Template.Id == added).IsNew);
            Assert.DoesNotContain(scope.Tasks, t => t.Task.Template.Id == old);
            Assert.Contains(scope.Dropped, t => t.Id == old);
            Assert.All(scope.Tasks.Where(t => t.Task.Sources.Contains(ScopeEngine.BaseProgramSource)), t => Assert.False(t.IsNew));
            Assert.All(scope.Tasks, t => Assert.Equal(ScopeItemStatus.Planned, t.Task.State.Status));   // tracking starts again
        }
    }
}
