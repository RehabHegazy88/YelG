using Microsoft.EntityFrameworkCore;
using YelG.BLL.Common;
using YelG.BLL.ViewModel;
using YelG.Model.Enums;
using YelG.Model.Evaluations;

namespace YelG.BLL.Tests.Integration
{
    /// <summary>Evaluation rounds (re-evaluating a company), comparing them, and each user's assignments.</summary>
    [Collection(ServiceDatabaseCollection.Name)]
    public class EvaluationRoundsTests
    {
        private const long ManufacturingActivityId = 2;
        private readonly ServiceDatabase _db;

        public EvaluationRoundsTests(ServiceDatabase db) => _db = db;

        private static string NewName() => "جولة " + Guid.NewGuid().ToString("N")[..8];

        private async Task<long> NewCompanyAsync(params long[] reviewers)
        {
            await using var admin = _db.AsAdmin();
            return (await admin.Companies.CreateAsync(new CreateCompanyRequest(NewName(), ManufacturingActivityId, reviewers))).CompanyId;
        }

        /// <summary>The user's evaluation in the company's latest round.</summary>
        private async Task<long> EvaluationIdAsync(long companyId, long reviewerId)
        {
            await using var admin = _db.AsAdmin();
            return await admin.Context.Evaluations.Where(e => e.CompanyId == companyId && e.ReviewerId == reviewerId)
                .OrderByDescending(e => e.Round.Number).Select(e => e.Id).FirstAsync();
        }

        private static async Task AnswerAsync(Session session, long evaluationId, string c01, bool submit)
        {
            var opened = await session.Evaluations.GetAsync(evaluationId);
            var answers = new Dictionary<string, IReadOnlyList<string>> { ["C01"] = new[] { c01 } };
            var saved = await session.Evaluations.SaveAsync(evaluationId, new SaveEvaluationRequest(answers, null, null, opened.RowVersion));
            if (submit) await session.Evaluations.SubmitAsync(evaluationId, saved.RowVersion);
        }

        [LocalDbFact]
        public async Task A_new_company_opens_its_first_round_and_a_new_round_follows_its_rules()
        {
            var companyId = await NewCompanyAsync(_db.ReviewerId);
            await using var admin = _db.AsAdmin();

            var first = await admin.Context.EvaluationRounds.SingleAsync(r => r.CompanyId == companyId);
            Assert.Equal((1, EvaluationRound.FirstTitle), (first.Number, first.Title));
            Assert.Equal(2, await admin.Context.Evaluations.CountAsync(e => e.RoundId == first.Id));      // reviewer 1 and the admin

            // nobody started the first evaluation yet: a second one would only duplicate it
            var early = await Assert.ThrowsAsync<BusinessRuleException>(() =>
                admin.Companies.StartRoundAsync(companyId, new StartRoundRequest("مراجعة نصف سنوية", new[] { _db.ReviewerId })));
            Assert.Contains("لم يبدأ", early.Message);

            await using (var reviewer = _db.AsReviewer())
            {
                await AnswerAsync(reviewer, await EvaluationIdAsync(companyId, _db.ReviewerId), "نعم", submit: true);
                await Assert.ThrowsAsync<ForbiddenException>(() =>
                    reviewer.Companies.StartRoundAsync(companyId, new StartRoundRequest("غير مسموح", Array.Empty<long>())));
            }

            await Assert.ThrowsAsync<BusinessRuleException>(() =>
                admin.Companies.StartRoundAsync(companyId, new StartRoundRequest(EvaluationRound.FirstTitle, Array.Empty<long>())));   // same name

            var result = await admin.Companies.StartRoundAsync(companyId,
                new StartRoundRequest("  مراجعة نصف سنوية ", new[] { _db.Reviewer2Id, _db.InactiveId }));
            Assert.Equal(new[] { _db.Reviewer2Id, _db.AdminId }.OrderBy(x => x), result.AddedUserIds.OrderBy(x => x));
            Assert.Equal(_db.InactiveId, Assert.Single(result.Skipped).UserId);

            var rounds = await admin.Context.EvaluationRounds.Where(r => r.CompanyId == companyId).OrderBy(r => r.Number).ToListAsync();
            Assert.Equal(new[] { (1, EvaluationRound.FirstTitle), (2, "مراجعة نصف سنوية") }, rounds.Select(r => (r.Number, r.Title)));

            // the earlier evaluation is untouched, and the new ones start empty
            var old = await admin.Evaluations.GetAsync(await admin.Context.Evaluations
                .Where(e => e.RoundId == rounds[0].Id && e.ReviewerId == _db.ReviewerId).Select(e => e.Id).SingleAsync());
            Assert.Equal((EvaluationStatus.Submitted, 1, EvaluationRound.FirstTitle), (old.Status, old.RoundNumber, old.RoundTitle));
            var fresh = await admin.Context.Evaluations.Where(e => e.RoundId == rounds[1].Id).ToListAsync();
            Assert.All(fresh, e => Assert.Equal(EvaluationStatus.Draft, e.Status));
            Assert.DoesNotContain(fresh, e => e.ReviewerId == _db.ReviewerId);

            // an unnamed round is named after its month, and an archived company takes no new evaluation
            await AnswerAsync(admin, fresh.Single(e => e.ReviewerId == _db.AdminId).Id, "لا", submit: false);
            await admin.Companies.StartRoundAsync(companyId, new StartRoundRequest(null, Array.Empty<long>()));
            Assert.StartsWith("إعادة تقييم — ", (await admin.Context.EvaluationRounds.SingleAsync(r => r.CompanyId == companyId && r.Number == 3)).Title);

            await admin.Companies.SetArchivedAsync(companyId, true);
            var archived = await Assert.ThrowsAsync<BusinessRuleException>(() =>
                admin.Companies.StartRoundAsync(companyId, new StartRoundRequest("بعد الأرشفة", Array.Empty<long>())));
            Assert.Contains("مؤرشفة", archived.Message);
        }

        [LocalDbFact]
        public async Task Reviewers_are_managed_on_the_latest_round_only()
        {
            var companyId = await NewCompanyAsync(_db.ReviewerId);
            await using (var reviewer = _db.AsReviewer())
                await AnswerAsync(reviewer, await EvaluationIdAsync(companyId, _db.ReviewerId), "نعم", submit: true);

            await using var admin = _db.AsAdmin();
            await admin.Companies.StartRoundAsync(companyId, new StartRoundRequest("الجولة الثانية", Array.Empty<long>()));
            await admin.Companies.SetReviewersAsync(companyId, new[] { _db.AdminId, _db.Reviewer2Id });

            var byRound = (await admin.Context.Evaluations.Where(e => e.CompanyId == companyId)
                    .Select(e => new { e.Round.Number, e.ReviewerId }).ToListAsync())
                .GroupBy(x => x.Number).ToDictionary(g => g.Key, g => g.Select(x => x.ReviewerId).OrderBy(x => x).ToArray());
            Assert.Equal(new[] { _db.AdminId, _db.ReviewerId }.OrderBy(x => x), byRound[1]);        // the first round keeps its reviewers
            Assert.Equal(new[] { _db.AdminId, _db.Reviewer2Id }.OrderBy(x => x), byRound[2]);
        }

        [LocalDbFact]
        public async Task Comparison_lists_rounds_oldest_first_with_the_approved_result_and_category_trends()
        {
            var companyId = await NewCompanyAsync(_db.ReviewerId);
            var firstId = await EvaluationIdAsync(companyId, _db.ReviewerId);
            await using (var reviewer = _db.AsReviewer()) await AnswerAsync(reviewer, firstId, "لا", submit: true);

            await using (var admin = _db.AsAdmin())
            {
                await admin.Evaluations.ApproveAsync(firstId, null);
                await admin.Companies.StartRoundAsync(companyId, new StartRoundRequest("بعد المعالجة", new[] { _db.ReviewerId }));
            }
            var secondId = await EvaluationIdAsync(companyId, _db.ReviewerId);
            await using (var reviewer = _db.AsReviewer()) await AnswerAsync(reviewer, secondId, "نعم", submit: false);

            await using (var admin = _db.AsAdmin())
            {
                var cmp = await admin.Insights.CompareAsync(companyId);
                Assert.Equal(new[] { EvaluationRound.FirstTitle, "بعد المعالجة" }, cmp.Rounds.Select(r => r.Title));
                Assert.Equal(new[] { 2, 2 }, cmp.Rounds.Select(r => r.Evaluations.Count));           // reviewer 1 and the admin, each round
                Assert.True(cmp.Rounds[0].IsFinal);                                                  // approved
                Assert.False(cmp.Rounds[1].IsFinal);                                                 // still being filled: a provisional result
                Assert.NotNull(cmp.Rounds[0].Confidence);
                Assert.NotNull(cmp.Rounds[1].Confidence);
                Assert.True(cmp.Rounds[1].Confidence > cmp.Rounds[0].Confidence);                    // "yes" where it was "no"

                var c = Assert.Single(cmp.Categories, x => x.Confidence.Any(v => v is not null));
                Assert.Equal(2, c.Confidence.Count);
                Assert.True(c.Confidence[1] > c.Confidence[0]);
                Assert.All(cmp.Categories, x => Assert.Equal(2, x.Confidence.Count));
            }

            // a reviewer sees their own evaluations only; someone outside the company sees nothing
            await using (var reviewer = _db.AsReviewer())
            {
                var mine = await reviewer.Insights.CompareAsync(companyId);
                Assert.All(mine.Rounds.SelectMany(r => r.Evaluations), e => Assert.Equal(_db.ReviewerId, e.ReviewerId));
                Assert.Equal(2, mine.Rounds.Count);
            }
            await using (var other = _db.AsReviewer2())
                await Assert.ThrowsAsync<ForbiddenException>(() => other.Insights.CompareAsync(companyId));
        }

        [LocalDbFact]
        public async Task Assignments_show_when_each_evaluation_was_assigned_where_it_stands_and_its_result()
        {
            var submittedCompany = await NewCompanyAsync(_db.Reviewer2Id);
            var openCompany = await NewCompanyAsync(_db.Reviewer2Id);
            var submittedId = await EvaluationIdAsync(submittedCompany, _db.Reviewer2Id);
            var openId = await EvaluationIdAsync(openCompany, _db.Reviewer2Id);

            (int MyOpen, int AwaitingApproval) before;
            await using (var reviewer2 = _db.AsReviewer2())
            {
                before = await reviewer2.Insights.NavCountsAsync();
                await AnswerAsync(reviewer2, submittedId, "نعم", submit: true);

                var after = await reviewer2.Insights.NavCountsAsync();
                Assert.Equal((before.MyOpen - 1, 0), after);                                        // approvals are the admin's count

                var own = await reviewer2.Insights.GetAssignmentsAsync(_db.Reviewer2Id);
                var sent = own.Items.Single(i => i.EvaluationId == submittedId);
                Assert.True(sent is { Status: EvaluationStatus.Submitted, RoundNumber: 1, Answered: 1 } && sent.SubmittedAt is not null
                    && sent.AssignedAt is not null && sent.Confidence is not null && sent.Grade is not null);
                Assert.NotNull(sent.AssignedByName);                                                 // the admin assigned it
                var open = own.Items.Single(i => i.EvaluationId == openId);
                Assert.True(open is { Status: EvaluationStatus.Draft, Confidence: null, Grade: null, SubmittedAt: null });

                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer2.Insights.GetAssignmentsAsync(_db.ReviewerId));
                await Assert.ThrowsAsync<ForbiddenException>(() => reviewer2.Insights.CountAssignmentsAsync());
            }

            await using var admin = _db.AsAdmin();
            var seen = await admin.Insights.GetAssignmentsAsync(_db.Reviewer2Id);
            Assert.False(seen.IsAdmin);
            Assert.Contains(seen.Items, i => i.EvaluationId == submittedId);
            Assert.True((await admin.Insights.NavCountsAsync()).AwaitingApproval >= 1);

            var counts = await admin.Insights.CountAssignmentsAsync();
            var c = counts[_db.Reviewer2Id];
            Assert.Equal(seen.Items.Count, c.Assigned);
            Assert.Equal(seen.Items.Count(i => i.Status is EvaluationStatus.Draft or EvaluationStatus.Returned), c.Open);
            Assert.Equal(seen.Items.Count(i => i.Status is EvaluationStatus.Submitted or EvaluationStatus.Approved), c.Done);

            // a client's account is not a member of the team
            var client = await admin.CompanyUsers.CreateAsync(submittedCompany,
                new SaveCompanyUserRequest("c" + Guid.NewGuid().ToString("N")[..8], "client user", "client-pass1", true, true, true, false));
            await Assert.ThrowsAsync<NotFoundException>(() => admin.Insights.GetAssignmentsAsync(client));
        }
    }
}
