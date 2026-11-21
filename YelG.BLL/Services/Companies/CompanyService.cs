using YelG.BLL.Common;
using YelG.BLL.IRepository;
using YelG.BLL.ViewModel;
using YelG.DAL.Abstractions;
using YelG.Model.Enums;
using YelG.Model.Evaluations;
using YelG.Model.QuestionBank;

namespace YelG.BLL.Services.Companies
{
    public sealed class CompanyService : ICompanyService
    {
        private const int MaxReviewers = 250;

        private readonly ICompanyRepository _companies;
        private readonly IEvaluationRepository _evaluations;
        private readonly IQuestionBankRepository _questionBank;
        private readonly IUserRepository _users;
        private readonly IActivityLogRepository _log;
        private readonly IUnitOfWork _unitOfWork;
        private readonly ICurrentUser _currentUser;
        private readonly TimeProvider _clock;

        public CompanyService(
            ICompanyRepository companies,
            IEvaluationRepository evaluations,
            IQuestionBankRepository questionBank,
            IUserRepository users,
            IActivityLogRepository log,
            IUnitOfWork unitOfWork,
            ICurrentUser currentUser,
            TimeProvider clock)
        {
            _companies = companies;
            _evaluations = evaluations;
            _questionBank = questionBank;
            _users = users;
            _log = log;
            _unitOfWork = unitOfWork;
            _currentUser = currentUser;
            _clock = clock;
        }

        public async Task<ReviewerAssignmentResult> CreateAsync(CreateCompanyRequest request, CancellationToken ct = default)
        {
            var actorId = _currentUser.RequireUserId();
            var (name, activity) = await ValidateCompanyAsync(request.Name, request.ActivityId, ct);

            if (await _companies.FindAsync(name, activity.Id, ct) is not null)
                throw new BusinessRuleException("الشركة موجودة بالفعل بنفس الاسم والنشاط. استخدمي «إدارة المقيمين» لإضافة مقيمين لها.");

            var versionId = await RequirePublishedVersionAsync(ct);
            var company = new Company { Name = name, ActivityId = activity.Id };
            var round = OpenRound(company, EvaluationRound.FirstTitle);

            var requested = _currentUser.IsAdmin
                ? request.ReviewerIds.Append(actorId)
                : new[] { actorId };

            var (added, skipped) = await AddEvaluationsAsync(company, round, requested, versionId, ct);
            if (added.Count == 0)
                throw new BusinessRuleException("اختاري مستخدمًا نشطًا واحدًا على الأقل لتقييم الشركة.");

            _companies.Add(company);
            _log.Add("COMPANY_CREATED", $"إنشاء وإسناد شركة: {name}؛ عدد المقيمين: {added.Count}");
            await _unitOfWork.SaveChangesAsync(ct);

            return new ReviewerAssignmentResult(company.Id, added, Array.Empty<long>(), Array.Empty<long>(), skipped);
        }

        public async Task UpdateAsync(long companyId, UpdateCompanyRequest request, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var company = await _companies.GetForUpdateAsync(companyId, ct)
                ?? throw new NotFoundException("الشركة المطلوبة غير موجودة.");
            var (name, activity) = await ValidateCompanyAsync(request.Name, request.ActivityId, ct);

            var duplicate = await _companies.FindAsync(name, activity.Id, ct);
            if (duplicate is not null && duplicate.Id != company.Id)
                throw new BusinessRuleException("توجد شركة أخرى بنفس الاسم والنشاط.");

            company.Name = name;
            company.ActivityId = activity.Id;
            _log.Add("COMPANY_UPDATED", $"تعديل بيانات الشركة: {name}؛ للمقيمين: {company.Evaluations.Count}");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        public async Task<ReviewerAssignmentResult> SetReviewersAsync(long companyId, IReadOnlyList<long> reviewerIds, CancellationToken ct = default)
        {
            var actorId = _currentUser.RequireAdmin();
            var company = await _companies.GetForUpdateAsync(companyId, ct)
                ?? throw new NotFoundException("الشركة المطلوبة غير موجودة.");

            var desired = Normalize(reviewerIds.Append(actorId));
            // Reviewers are managed for the current round; earlier rounds are history.
            var round = company.Rounds.OrderByDescending(r => r.Number).FirstOrDefault() ?? OpenRound(company, EvaluationRound.FirstTitle);
            var current = company.Evaluations.Where(e => ReferenceEquals(e.Round, round) || (round.Id != 0 && e.RoundId == round.Id)).ToList();

            var versionId = await RequirePublishedVersionAsync(ct);
            var toAdd = desired.Where(id => current.All(e => e.ReviewerId != id));
            var (added, skipped) = await AddEvaluationsAsync(company, round, toAdd, versionId, ct);

            var removed = new List<long>();
            var locked = new List<long>();
            foreach (var evaluation in current.Where(e => !desired.Contains(e.ReviewerId)))
            {
                if (evaluation.HasStarted)
                {
                    locked.Add(evaluation.ReviewerId);
                    continue;
                }
                _evaluations.Remove(evaluation);   // soft delete
                removed.Add(evaluation.ReviewerId);
            }

            _log.Add("COMPANY_REVIEWERS_UPDATE",
                $"تحديث مقيمي الشركة: {company.Name}؛ إضافة {added.Count}؛ إزالة {removed.Count}؛ تعذر إزالة {locked.Count}");
            await _unitOfWork.SaveChangesAsync(ct);

            return new ReviewerAssignmentResult(company.Id, added, removed, locked, skipped);
        }

        public async Task<ReviewerAssignmentResult> StartRoundAsync(long companyId, StartRoundRequest request, CancellationToken ct = default)
        {
            var actorId = _currentUser.RequireAdmin();
            var company = await _companies.GetForUpdateAsync(companyId, ct)
                ?? throw new NotFoundException("الشركة المطلوبة غير موجودة.");
            if (company.IsArchived) throw new BusinessRuleException("الشركة مؤرشفة. أعيديها من الأرشيف قبل فتح تقييم جديد.");

            var last = company.Rounds.OrderByDescending(r => r.Number).FirstOrDefault();
            if (last is not null && company.Evaluations.Where(e => e.RoundId == last.Id).All(e => !e.HasStarted))
                throw new BusinessRuleException($"«{last.Title}» لم يبدأ أحد في استيفائه بعد. استخدميه، أو عدّلي مقيميه من «المقيمون».");

            var title = Text.Clean(request.Title, 150);
            if (title.Length == 0)
                title = $"إعادة تقييم — {Labels.ToCairo(_clock.GetUtcNow()).ToString("MMMM yyyy", new System.Globalization.CultureInfo("ar-EG"))}";
            if (company.Rounds.Any(r => r.Title == title)) throw new BusinessRuleException("يوجد تقييم بنفس الاسم لهذه الشركة. اختاري اسمًا يميّزه.");

            var versionId = await RequirePublishedVersionAsync(ct);
            var round = OpenRound(company, title);
            var (added, skipped) = await AddEvaluationsAsync(company, round, request.ReviewerIds.Append(actorId), versionId, ct);

            _log.Add("EVALUATION_ROUND_OPENED", $"فتح تقييم جديد لشركة {company.Name}: {title} (رقم {round.Number})؛ عدد المقيمين: {added.Count}");
            await _unitOfWork.SaveChangesAsync(ct);
            return new ReviewerAssignmentResult(company.Id, added, Array.Empty<long>(), Array.Empty<long>(), skipped);
        }

        private EvaluationRound OpenRound(Company company, string title)
        {
            var round = new EvaluationRound
            {
                Company = company, Title = title, OpenedAt = _clock.GetUtcNow(),
                Number = company.Rounds.Count == 0 ? 1 : company.Rounds.Max(r => r.Number) + 1
            };
            company.Rounds.Add(round);
            return round;
        }

        public const int PageSize = 12;

        public async Task<CompanyPage> SearchAsync(CompanyFilter filter, CancellationToken ct = default)
        {
            var userId = _currentUser.RequireUserId();
            var search = Text.Clean(filter.Search, 100);
            var tab = CompanyTabs.Normalize(filter.Tab);
            var sort = CompanySorts.Normalize(filter.Sort);
            CompanyStatus? status = tab switch
            {
                CompanyTabs.Assessment => CompanyStatus.UnderAssessment,
                CompanyTabs.Clients => CompanyStatus.CurrentClient,
                CompanyTabs.Rejected => CompanyStatus.Rejected,
                _ => null
            };
            var page = Math.Max(1, filter.Page);

            CompanySearchResult Empty() => new(new List<Company>(), 0, new Dictionary<CompanyStatus, int>(), 0);
            Task<CompanySearchResult> Load(int p) => _companies.SearchAsync(new CompanyQuery(
                _currentUser.IsAdmin ? null : userId, search.Length == 0 ? null : search, status, tab == CompanyTabs.Archive,
                filter.ActivityId, sort, (p - 1) * PageSize, PageSize), ct);

            var result = await Load(page);
            var pageCount = Math.Max(1, (int)Math.Ceiling(result.Total / (double)PageSize));
            if (page > pageCount)
            {
                // a page past the end (the list shrank, or a typed number): show the last one
                page = pageCount;
                result = result.Total == 0 ? Empty() with { ByStatus = result.ByStatus, Archived = result.Archived } : await Load(page);
            }

            var counts = new Dictionary<string, int>
            {
                [CompanyTabs.All] = result.ByStatus.Values.Sum(),
                [CompanyTabs.Assessment] = result.ByStatus.GetValueOrDefault(CompanyStatus.UnderAssessment),
                [CompanyTabs.Clients] = result.ByStatus.GetValueOrDefault(CompanyStatus.CurrentClient),
                [CompanyTabs.Rejected] = result.ByStatus.GetValueOrDefault(CompanyStatus.Rejected),
                [CompanyTabs.Archive] = result.Archived
            };
            return new CompanyPage(result.Rows.Select(ToItem).ToList(), result.Total, page, PageSize, pageCount,
                search, tab, filter.ActivityId, sort, counts);
        }

        public async Task SetStatusAsync(long companyId, CompanyStatus status, string? note, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            if (!Enum.IsDefined(status)) throw new BusinessRuleException("مرحلة غير صالحة.");
            var company = await _companies.GetAsync(companyId, ct) ?? throw new NotFoundException("الشركة المطلوبة غير موجودة.");

            var reason = Text.Clean(note, 500);
            if (status == CompanyStatus.Rejected && reason.Length < 3)
                throw new BusinessRuleException("اكتبي سبب الرفض؛ يُحفظ في ملف الشركة.");
            if (company.Status == status && company.StatusNote == reason) return;

            _log.Add("COMPANY_STATUS", $"مرحلة {company.Name}: من «{Labels.Of(company.Status)}» إلى «{Labels.Of(status)}»" +
                (reason.Length > 0 ? $" — {reason}" : ""));
            company.Status = status;
            company.StatusNote = reason;
            company.StatusChangedAt = _clock.GetUtcNow();
            await _unitOfWork.SaveChangesAsync(ct);
        }

        public async Task SetArchivedAsync(long companyId, bool archived, CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var company = await _companies.GetAsync(companyId, ct) ?? throw new NotFoundException("الشركة المطلوبة غير موجودة.");
            if (company.IsArchived == archived) return;

            company.IsArchived = archived;
            company.ArchivedAt = archived ? _clock.GetUtcNow() : null;
            _log.Add("COMPANY_ARCHIVE", archived ? $"أرشفة الشركة: {company.Name}" : $"إعادة الشركة من الأرشيف: {company.Name}");
            await _unitOfWork.SaveChangesAsync(ct);
        }

        /// <summary>The evaluations of the company's latest round (the ones being worked on now).</summary>
        private static IEnumerable<Evaluation> CurrentRound(Company c)
        {
            if (c.Evaluations.Count == 0) return c.Evaluations;
            var latest = c.Evaluations.Max(e => e.RoundId);
            return c.Evaluations.Where(e => e.RoundId == latest);
        }

        private static CompanyListItem ToItem(Company c) => new(
            c.Id,
            c.Name,
            c.ActivityId,
            c.Activity.ArabicName,
            CurrentRound(c)
                .OrderBy(e => e.Reviewer.DisplayName)
                .Select(e => new ReviewerSummary(e.ReviewerId, e.Reviewer.UserName ?? string.Empty,
                    e.Reviewer.DisplayName, e.Reviewer.IsActive, e.Id, e.Status))
                .ToList(),
            c.LastModifiedDate.AsUtc(), c.Status, c.IsArchived);

        public async Task<List<CompanyListItem>> ListAsync(CancellationToken ct = default)
        {
            _currentUser.RequireAdmin();
            var companies = await _companies.ListAsync(ct);

            return companies.Select(c => new CompanyListItem(
                c.Id,
                c.Name,
                c.ActivityId,
                c.Activity.ArabicName,
                CurrentRound(c)
                    .OrderBy(e => e.Reviewer.DisplayName)
                    .Select(e => new ReviewerSummary(e.ReviewerId, e.Reviewer.UserName ?? string.Empty,
                        e.Reviewer.DisplayName, e.Reviewer.IsActive, e.Id, e.Status))
                    .ToList(),
                c.LastModifiedDate.AsUtc())).ToList();
        }

        private async Task<(List<long> Added, List<SkippedReviewer> Skipped)> AddEvaluationsAsync(
            Company company, EvaluationRound round, IEnumerable<long> reviewerIds, long versionId, CancellationToken ct)
        {
            var ids = Normalize(reviewerIds);
            var users = (await _users.GetByIdsAsync(ids, ct)).ToDictionary(u => u.Id);
            var actorId = _currentUser.RequireUserId();
            var now = _clock.GetUtcNow();
            var added = new List<long>();
            var skipped = new List<SkippedReviewer>();

            foreach (var id in ids)
            {
                if (!users.TryGetValue(id, out var user))
                {
                    skipped.Add(new SkippedReviewer(id, "المستخدم غير موجود."));
                    continue;
                }
                if (user.CompanyId is not null)
                {
                    skipped.Add(new SkippedReviewer(id, "حساب عميل، وليس من فريق YELG."));
                    continue;
                }
                if (!user.IsActive)
                {
                    skipped.Add(new SkippedReviewer(id, "الحساب غير متاح للتقييم."));
                    continue;
                }

                company.Evaluations.Add(new Evaluation
                {
                    Round = round,
                    ReviewerId = id,
                    QuestionBankVersionId = versionId,
                    // Self-created evaluations have no assigner, so their owner may delete them.
                    AssignedById = _currentUser.IsAdmin ? actorId : null,
                    AssignedAt = now
                });
                added.Add(id);
            }

            return (added, skipped);
        }

        private async Task<(string Name, Activity Activity)> ValidateCompanyAsync(string? rawName, long activityId, CancellationToken ct)
        {
            var name = Text.Clean(rawName, 150);
            if (name.Length < 2) throw new BusinessRuleException("اسم الشركة يجب أن يكون حرفين على الأقل.");

            var activity = (await _questionBank.GetActivitiesAsync(ct)).FirstOrDefault(a => a.Id == activityId)
                ?? throw new BusinessRuleException("النشاط المحدد غير صالح.");
            return (name, activity);
        }

        private async Task<long> RequirePublishedVersionAsync(CancellationToken ct) =>
            await _questionBank.GetPublishedVersionIdAsync(ct)
            ?? throw new BusinessRuleException("لا توجد نسخة منشورة من بنك الأسئلة.");

        private static List<long> Normalize(IEnumerable<long> ids) =>
            ids.Where(id => id > 0).Distinct().Take(MaxReviewers).ToList();
    }
}
