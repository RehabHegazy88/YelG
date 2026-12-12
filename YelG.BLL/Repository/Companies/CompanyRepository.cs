using YelG.DAL.Data;
using Microsoft.EntityFrameworkCore;
using YelG.BLL.IRepository;
using YelG.DAL;
using YelG.Model.Evaluations;

namespace YelG.BLL.Repository.Companies
{
    public sealed class CompanyRepository : ICompanyRepository
    {
        private readonly YelgDbContext _context;

        public CompanyRepository(YelgDbContext context)
        {
            _context = context;
        }

        public Task<Company?> GetForUpdateAsync(long companyId, CancellationToken ct = default)
        {
            return _context.Companies
                .AsSplitQuery()
                .Include(c => c.Evaluations).ThenInclude(e => e.Answers)
                .Include(c => c.Rounds)
                .FirstOrDefaultAsync(c => c.Id == companyId && c.IsActive, ct);
        }

        public Task<Company?> FindAsync(string name, long activityId, CancellationToken ct = default)
        {
            return _context.Companies
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.Name == name && c.ActivityId == activityId, ct);
        }

        public Task<List<Company>> ListAsync(CancellationToken ct = default)
        {
            return _context.Companies
                .AsNoTracking()
                .AsSplitQuery()
                .Include(c => c.Activity)
                .Include(c => c.Evaluations).ThenInclude(e => e.Reviewer)
                .Where(c => c.IsActive)
                .OrderBy(c => c.Name)
                .ToListAsync(ct);
        }

        public async Task<CompanySearchResult> SearchAsync(CompanyQuery query, CancellationToken ct = default)
        {
            var scope = _context.Companies.AsNoTracking().Where(c => c.IsActive);
            if (query.ReviewerId is { } reviewerId) scope = scope.Where(c => c.Evaluations.Any(e => e.ReviewerId == reviewerId));
            if (!string.IsNullOrWhiteSpace(query.Search)) scope = scope.Where(c => c.Name.Contains(query.Search));
            if (query.ActivityId is { } activityId) scope = scope.Where(c => c.ActivityId == activityId);

            // the tabs' counts, before the tab itself narrows the list
            var groups = await scope.GroupBy(c => new { c.Status, c.IsArchived })
                .Select(g => new { g.Key.Status, g.Key.IsArchived, Count = g.Count() }).ToListAsync(ct);
            var byStatus = groups.Where(g => !g.IsArchived).ToDictionary(g => g.Status, g => g.Count);
            var archived = groups.Where(g => g.IsArchived).Sum(g => g.Count);

            var filtered = scope.Where(c => c.IsArchived == query.Archived);
            if (!query.Archived && query.Status is { } status) filtered = filtered.Where(c => c.Status == status);

            var total = await filtered.CountAsync(ct);
            var ordered = query.Sort switch
            {
                "updated" => filtered.OrderByDescending(c => c.LastModifiedDate).ThenBy(c => c.Name),
                "newest" => filtered.OrderByDescending(c => c.Id),
                _ => filtered.OrderBy(c => c.Name)
            };
            var rows = await ordered.Skip(query.Skip).Take(query.Take)
                .AsSplitQuery()
                .Include(c => c.Activity)
                .Include(c => c.Evaluations).ThenInclude(e => e.Reviewer)
                .ToListAsync(ct);

            return new CompanySearchResult(rows, total, byStatus, archived);
        }

        public Task<Company?> GetAsync(long companyId, CancellationToken ct = default) =>
            _context.Companies.FirstOrDefaultAsync(c => c.Id == companyId && c.IsActive, ct);

        public void Add(Company company) => _context.Companies.Add(company);

        /// <summary>Soft delete: the company and its evaluations are flagged, not removed.</summary>
        public void Remove(Company company)
        {
            SoftDelete.MarkDeleted(company);
            foreach (var evaluation in company.Evaluations) SoftDelete.MarkDeleted(evaluation);
        }
    }
}
