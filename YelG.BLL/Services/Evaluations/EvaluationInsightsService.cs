using YelG.BLL.Common;
using YelG.BLL.IRepository;
using YelG.BLL.Scoring;
using YelG.BLL.ViewModel;
using YelG.DAL.Abstractions;
using YelG.Model.Enums;
using YelG.Model.Evaluations;

namespace YelG.BLL.Services.Evaluations
{
    /// <summary>
    /// Reading across evaluations: a company's rounds side by side (how its result moved over time), and a
    /// user's assignments (what they were asked to evaluate, when, and where each stands).
    /// </summary>
    public interface IEvaluationInsightsService
    {
        /// <summary>
        /// The company's rounds, oldest first, with each category's result per round. Admins see every
        /// reviewer's evaluations; other users see their own.
        /// </summary>
        Task<CompanyComparison> CompareAsync(long companyId, CancellationToken ct = default);

        /// <summary>A user's assignments, newest first. Admins: anyone's; other users: their own.</summary>
        Task<UserAssignments> GetAssignmentsAsync(long userId, CancellationToken ct = default);

        /// <summary>For the menu: evaluations waiting for this user, and (Admins) evaluations waiting for approval.</summary>
        Task<(int MyOpen, int AwaitingApproval)> NavCountsAsync(CancellationToken ct = default);

        /// <summary>Admin: for the users list, how many evaluations each user has and how many are finished.</summary>
        Task<IReadOnlyDictionary<long, (int Assigned, int Open, int Done)>> CountAssignmentsAsync(CancellationToken ct = default);
    }

    public sealed class EvaluationInsightsService : IEvaluationInsightsService
    {
        private readonly IEvaluationRepository _evaluations;
        private readonly IQuestionBankRepository _questionBank;
        private readonly IUserRepository _users;
        private readonly ICurrentUser _currentUser;

        public EvaluationInsightsService(IEvaluationRepository evaluations, IQuestionBankRepository questionBank, IUserRepository users,
            ICurrentUser currentUser)
        {
            _evaluations = evaluations;
            _questionBank = questionBank;
            _users = users;
            _currentUser = currentUser;
        }

        public async Task<CompanyComparison> CompareAsync(long companyId, CancellationToken ct = default)
        {
            var userId = _currentUser.RequireUserId();
            var scored = await ScoreAsync(await _evaluations.ListByCompanyAsync(companyId, _currentUser.IsAdmin ? null : userId, ct), ct);
            if (scored.Count == 0 && !_currentUser.IsAdmin)
                throw new ForbiddenException("تقييمات هذه الشركة متاحة للـAdmin ولمقيميها فقط.");

            var rounds = scored.GroupBy(x => x.Evaluation.Round.Number).OrderBy(g => g.Key).ToList();
            var summaries = new List<RoundSummary>();
            var perRound = new List<Dictionary<string, double?>>();
            var titles = new Dictionary<string, string>();
            var order = new List<string>();

            foreach (var round in rounds)
            {
                // The round's result comes from what was approved; until then, from whatever has answers.
                var answered = round.Where(x => x.Score.Answered > 0).ToList();
                var approved = answered.Where(x => x.Evaluation.Status == EvaluationStatus.Approved).ToList();
                var basis = approved.Count > 0 ? approved : answered;
                double? confidence = basis.Count == 0 ? null : basis.Average(x => x.Score.Confidence);

                var first = round.First().Evaluation.Round;
                summaries.Add(new RoundSummary(
                    first.Number, first.Title, first.OpenedAt,
                    round.Select(x => x.Item).OrderBy(i => i.ReviewerName).ToList(),
                    confidence,
                    confidence is null ? null : basis.OrderByDescending(x => x.Score.Confidence).ElementAt(basis.Count / 2).Score.Grade,
                    approved.Count > 0,
                    basis.Count == 0 ? 0 : basis.Max(x => x.Score.Breaches.Count)));

                var categories = new Dictionary<string, double?>();
                foreach (var group in basis.SelectMany(x => x.Score.Categories).GroupBy(c => c.Code))
                {
                    if (!titles.ContainsKey(group.Key))
                    {
                        titles[group.Key] = group.First().Title;
                        order.Add(group.Key);
                    }
                    var values = group.Where(c => c.Confidence is not null).Select(c => c.Confidence!.Value).ToList();
                    categories[group.Key] = values.Count == 0 ? null : values.Average();
                }
                perRound.Add(categories);
            }

            var trends = order.Select(code => new CategoryTrend(code, titles[code],
                perRound.Select(r => r.GetValueOrDefault(code)).ToList())).ToList();
            return new CompanyComparison(companyId, summaries, trends);
        }

        public async Task<UserAssignments> GetAssignmentsAsync(long userId, CancellationToken ct = default)
        {
            var me = _currentUser.RequireUserId();
            if (userId != me) _currentUser.RequireAdmin();

            var user = (await _users.GetByIdsAsync(new[] { userId }, ct)).FirstOrDefault(u => u.CompanyId is null)
                ?? throw new NotFoundException("المستخدم المطلوب غير موجود.");
            var roles = (await _users.ListWithRolesAsync(ct)).FirstOrDefault(x => x.User.Id == userId).Roles ?? new List<string>();

            var scored = await ScoreAsync(await _evaluations.ListAsync(userId, ct), ct);
            var assigners = (await _users.GetByIdsAsync(scored.Where(x => x.Evaluation.AssignedById is not null)
                .Select(x => x.Evaluation.AssignedById!.Value), ct)).ToDictionary(u => u.Id, u => u.DisplayName);

            var items = scored
                .OrderByDescending(x => x.Evaluation.AssignedAt ?? x.Evaluation.AddedDate.AsUtc())
                .Select(x => new AssignmentItem(
                    x.Evaluation.Id, x.Evaluation.CompanyId, x.Evaluation.Company.Name, x.Evaluation.Round.Number, x.Evaluation.Round.Title,
                    x.Evaluation.Status,
                    x.Evaluation.AssignedAt ?? x.Evaluation.AddedDate.AsUtc(),
                    x.Evaluation.AssignedById is { } by ? assigners.GetValueOrDefault(by) : null,
                    x.Evaluation.SubmittedAt, x.Evaluation.ReviewedAt,
                    x.Score.Answered > 0 ? x.Score.Confidence : null,
                    x.Score.Answered > 0 ? x.Score.Grade : null,
                    x.Score.Answered, x.Score.VisibleCount))
                .ToList();

            return new UserAssignments(user.Id, user.UserName ?? string.Empty, user.DisplayName,
                roles.Contains(YelG.Model.Auth.AppRoles.Admin), user.IsActive, items);
        }

        public async Task<(int MyOpen, int AwaitingApproval)> NavCountsAsync(CancellationToken ct = default)
        {
            var userId = _currentUser.RequireUserId();
            var statuses = await _evaluations.ListStatusesAsync(ct);
            return (
                statuses.Count(x => x.ReviewerId == userId && x.Status is EvaluationStatus.Draft or EvaluationStatus.Returned),
                _currentUser.IsAdmin ? statuses.Count(x => x.Status == EvaluationStatus.Submitted) : 0);
        }

        public async Task<IReadOnlyDictionary<long, (int Assigned, int Open, int Done)>> CountAssignmentsAsync(CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            return (await _evaluations.ListStatusesAsync(ct))
                .GroupBy(x => x.ReviewerId)
                .ToDictionary(g => g.Key, g => (
                    g.Count(),
                    g.Count(x => x.Status is EvaluationStatus.Draft or EvaluationStatus.Returned),
                    g.Count(x => x.Status is EvaluationStatus.Submitted or EvaluationStatus.Approved)));
        }

        private async Task<List<(Evaluation Evaluation, EvaluationScore Score, EvaluationListItem Item)>> ScoreAsync(
            List<Evaluation> evaluations, CancellationToken ct)
        {
            var models = new Dictionary<long, ScoringModel>();
            var result = new List<(Evaluation, EvaluationScore, EvaluationListItem)>(evaluations.Count);
            foreach (var e in evaluations)
            {
                if (!models.TryGetValue(e.QuestionBankVersionId, out var model))
                {
                    var version = await _questionBank.GetVersionAsync(e.QuestionBankVersionId, ct)
                        ?? throw new InvalidOperationException("نسخة بنك الأسئلة المطلوبة غير موجودة.");
                    models[e.QuestionBankVersionId] = model = version.ToScoringModel();
                }
                var score = ScoringEngine.Score(model, e.Company.ActivityId, e.Answers.ToAnswerSet());
                result.Add((e, score, new EvaluationListItem(
                    e.Id, e.CompanyId, e.Company.Name, e.Company.Activity.ArabicName, e.ReviewerId, e.Reviewer.DisplayName, e.Status,
                    score.Confidence, score.Grade, score.Answered, score.VisibleCount, score.Breaches.Count,
                    e.ProfessionalJudgment, e.LastModifiedDate.AsUtc(),
                    e.Round.Number, e.Round.Title, e.AssignedAt, e.AssignedById, e.SubmittedAt, e.ReviewedAt)));
            }
            return result;
        }
    }
}
