using YelG.BLL.Common;
using YelG.BLL.IRepository;
using YelG.BLL.Scoring;
using YelG.BLL.ViewModel;
using YelG.DAL.Abstractions;
using YelG.Model.Enums;
using YelG.Model.Evaluations;
using YelG.Model.Scope;

namespace YelG.BLL.Services.Scope
{
    public sealed class ScopeService : IScopeService
    {
        private const int MaxEvidenceNote = 2000;
        private const string AnotherReviewer = "مقيّم آخر";
        private const string AnotherReviewerSource = "إجابة في تقييم مقيّم آخر";

        private readonly IEvaluationRepository _evaluations;
        private readonly IQuestionBankRepository _questionBank;
        private readonly IScopeRepository _scope;
        private readonly IActivityLogRepository _log;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;

        public ScopeService(
            IEvaluationRepository evaluations,
            IQuestionBankRepository questionBank,
            IScopeRepository scope,
            IActivityLogRepository log,
            IUnitOfWork unitOfWork,
            ICurrentUser currentUser)
        {
            _evaluations = evaluations;
            _questionBank = questionBank;
            _scope = scope;
            _log = log;
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
        }

        public async Task<ScopeResult?> GenerateAsync(long evaluationId, CancellationToken ct = default)
        {
            var userId = _currentUser.RequireUserId();
            var evaluation = await _evaluations.GetWithAnswersAsync(evaluationId, ct);
            if (evaluation is null) return null;
            if (evaluation.ReviewerId != userId && !_currentUser.IsAdmin) throw new ForbiddenException();

            var generator = await GeneratorAsync(ct);
            return await generator.GenerateAsync(evaluation, await StatesAsync(evaluation.RoundId, ct), ct);
        }

        public async Task<decimal?> PriceAsync(ScopeResult scope, CancellationToken ct = default) =>
            ScopeEngine.FirstYearPrice(scope.Tasks, await _scope.GetPricingSettingsAsync(ct));

        public async Task<decimal?> PriceAsync(CompanyScope scope, CancellationToken ct = default) =>
            ScopeEngine.FirstYearPrice(scope.Included.Select(t => t.Task).ToList(), await _scope.GetPricingSettingsAsync(ct));

        public async Task<CompanyScope> GetCompanyScopeAsync(long companyId, CancellationToken ct = default)
        {
            var userId = _currentUser.RequireUserId();
            var isAdmin = _currentUser.IsAdmin;
            var evaluations = await _evaluations.ListByCompanyAsync(companyId, null, ct);
            if (evaluations.Count == 0) throw new NotFoundException("الشركة المطلوبة غير موجودة.");
            if (!isAdmin && evaluations.All(e => e.ReviewerId != userId))
                throw new ForbiddenException("نطاق عمل هذه الشركة متاح للـAdmin ولمقيميها فقط.");

            var rounds = evaluations.GroupBy(e => e.Round.Number).OrderByDescending(g => g.Key).Select(g => g.ToList()).ToList();
            var current = rounds[0];
            var round = current[0].Round;
            var company = current[0].Company;
            var (basis, provisional) = BasisOf(current);

            var generator = await GeneratorAsync(ct);
            var merged = await MergeAsync(generator, basis, await StatesAsync(round.Id, ct), ct);

            // What the latest earlier round with a scope called for, to tell what the re-evaluation added and dropped.
            var previousRound = rounds.Skip(1).FirstOrDefault(r => BasisOf(r).Basis.Count > 0);
            HashSet<long>? before = null;
            var dropped = new List<TaskTemplate>();
            if (previousRound is not null && basis.Count > 0)
            {
                var previous = await MergeAsync(generator, BasisOf(previousRound).Basis, await StatesAsync(previousRound[0].RoundId, ct), ct);
                var kept = previous.Tasks.Where(t => !t.Task.State.Excluded).ToList();
                before = kept.Select(t => t.Task.Template.Id).ToHashSet();
                var now = merged.Tasks.Select(t => t.Task.Template.Id).ToHashSet();
                dropped = kept.Where(t => !now.Contains(t.Task.Template.Id)).Select(t => t.Task.Template).ToList();
            }

            var names = evaluations.GroupBy(e => e.ReviewerId).ToDictionary(g => g.Key, g => g.First().Reviewer.DisplayName);
            string Name(long reviewerId) => isAdmin || reviewerId == userId ? names[reviewerId] : AnotherReviewer;
            List<string> Names(IEnumerable<long> ids) => ids.Select(Name).Distinct().ToList();
            // Other reviewers' answers stay theirs: a reviewer reads the reasons that came from their own evaluation.
            string Source(string text, IReadOnlyList<long> ids) =>
                isAdmin || ids.Contains(userId) || text == ScopeEngine.BaseProgramSource ? text : AnotherReviewerSource;

            var tasks = merged.Tasks.Select(t => new CompanyScopeTask(
                    t.Task,
                    t.Sources.GroupBy(s => Source(s.Text, s.ReviewerIds))
                        .Select(g => new ScopeSourceLine(g.Key, Names(g.SelectMany(s => s.ReviewerIds)))).ToList(),
                    Names(t.ReviewerIds),
                    t.ReviewerIds.Count == basis.Count,
                    before is not null && !before.Contains(t.Task.Template.Id)))
                .ToList();

            return new CompanyScope(
                companyId, company.Name, company.Activity.ArabicName, round.Number, round.Title,
                previousRound?[0].Round.Title,
                provisional,
                isAdmin && basis.Count > 0,
                basis.Select(e => new ScopeBasisItem(e.Id, e.ReviewerId, Name(e.ReviewerId), e.Status, true)).ToList(),
                current.Except(basis).Select(e => new ScopeBasisItem(e.Id, e.ReviewerId, Name(e.ReviewerId), e.Status, false)).ToList(),
                tasks,
                merged.Recommendations.GroupBy(r => (r.Recommendation.Text, Source: Source(r.Recommendation.Source, r.ReviewerIds)))
                    .Select(g => new CompanyScopeRecommendation(g.First().Recommendation with { Source = g.Key.Source },
                        Names(g.SelectMany(r => r.ReviewerIds)))).ToList(),
                merged.OptionalServices.Select(o => new CompanyScopeOptionalService(
                    o.Service with { Source = Source(o.Service.Source, o.ReviewerIds) }, Names(o.ReviewerIds))).ToList(),
                dropped);
        }

        public async Task UpdateItemAsync(long companyId, UpdateScopeItemRequest request, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var evaluations = await _evaluations.ListByCompanyAsync(companyId, null, ct);
            if (evaluations.Count == 0) throw new NotFoundException("الشركة المطلوبة غير موجودة.");

            var current = evaluations.GroupBy(e => e.Round.Number).OrderByDescending(g => g.Key).First().ToList();
            var round = current[0].Round;
            if (BasisOf(current).Basis.Count == 0)
                throw new BusinessRuleException($"نطاق العمل يُبنى على التقييمات المرسلة أو المعتمدة، ولا يوجد أي منها في «{round.Title}» بعد.");

            var template = await _scope.GetTemplateAsync(request.TaskTemplateId, ct)
                ?? throw new NotFoundException("المهمة المطلوبة غير موجودة.");

            var item = await _scope.GetItemForUpdateAsync(round.Id, template.Id, request.IsOptionalService, ct);
            if (item is null)
            {
                item = new ScopeItem
                {
                    RoundId = round.Id,
                    TaskTemplateId = template.Id,
                    IsOptionalService = request.IsOptionalService
                };
                _scope.AddItem(item);
            }

            var excludedBefore = item.IsExcluded;
            item.Status = request.Status;
            item.Owner = request.Owner;
            item.DueDate = request.DueDate;
            var note = Text.CleanMultiline(request.EvidenceNote, MaxEvidenceNote);
            item.EvidenceNote = note.Length == 0 ? null : note;
            item.OptionalIncluded = request.IsOptionalService && request.OptionalIncluded;
            item.IsExcluded = !request.IsOptionalService && request.Excluded;

            var company = current[0].Company.Name;
            _log.Add("SCOPE_ITEM_UPDATED", item.IsExcluded != excludedBefore
                ? $"{(item.IsExcluded ? "استبعاد" : "إعادة")} مهمة {template.Code} {(item.IsExcluded ? "من" : "إلى")} نطاق عمل: {company}"
                : $"تحديث مهمة {template.Code} في نطاق عمل: {company}");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        /// <summary>
        /// The evaluations a round's scope is built on: the approved ones; while none is approved, the submitted
        /// ones, as a provisional scope. Drafts and returned evaluations never count.
        /// </summary>
        private static (List<Evaluation> Basis, bool Provisional) BasisOf(List<Evaluation> round)
        {
            var approved = round.Where(e => e.Status == EvaluationStatus.Approved).ToList();
            if (approved.Count > 0) return (approved, false);
            return (round.Where(e => e.Status == EvaluationStatus.Submitted).ToList(), true);
        }

        private static async Task<MergedScope> MergeAsync(Generator generator, List<Evaluation> basis,
            IReadOnlyDictionary<(long, bool), ScopeItemState> states, CancellationToken ct)
        {
            if (basis.Count == 0) return MergedScope.Empty;
            var scopes = new List<(long, ScopeResult)>(basis.Count);
            foreach (var e in basis) scopes.Add((e.ReviewerId, await generator.GenerateAsync(e, states, ct)));
            return ScopeEngine.Merge(scopes);
        }

        private async Task<IReadOnlyDictionary<(long, bool), ScopeItemState>> StatesAsync(long roundId, CancellationToken ct) =>
            (await _scope.GetScopeItemsAsync(roundId, ct)).ToDictionary(s => (s.TaskTemplateId, s.IsOptionalService), ScopeItemState.From);

        private async Task<Generator> GeneratorAsync(CancellationToken ct) =>
            new(_questionBank, await _scope.GetTemplatesAsync(ct), await _scope.GetRulesAsync(ct));

        /// <summary>Generates scopes with the task library read once and each question bank version loaded once.</summary>
        private sealed class Generator
        {
            private readonly IQuestionBankRepository _questionBank;
            private readonly List<TaskTemplate> _templates;
            private readonly List<AnswerRule> _rules;
            private readonly Dictionary<long, ScoringModel> _models = new();

            public Generator(IQuestionBankRepository questionBank, List<TaskTemplate> templates, List<AnswerRule> rules)
            {
                _questionBank = questionBank;
                _templates = templates;
                _rules = rules;
            }

            public async Task<ScopeResult> GenerateAsync(Evaluation evaluation, IReadOnlyDictionary<(long, bool), ScopeItemState> states, CancellationToken ct)
            {
                if (!_models.TryGetValue(evaluation.QuestionBankVersionId, out var model))
                {
                    var version = await _questionBank.GetVersionAsync(evaluation.QuestionBankVersionId, ct)
                        ?? throw new InvalidOperationException("نسخة بنك الأسئلة المطلوبة غير موجودة.");
                    _models[evaluation.QuestionBankVersionId] = model = version.ToScoringModel();
                }
                return ScopeEngine.Generate(model, evaluation.Answers.ToAnswerSet(), _templates, _rules, states);
            }
        }
    }
}
