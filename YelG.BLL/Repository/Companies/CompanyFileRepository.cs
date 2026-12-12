using Microsoft.EntityFrameworkCore;
using YelG.BLL.IRepository;
using YelG.DAL.Data;
using YelG.Model.Companies;
using YelG.Model.Evaluations;

namespace YelG.BLL.Repository.Companies
{
    public sealed class CompanyFileRepository : ICompanyFileRepository
    {
        private readonly YelgDbContext _context;

        public CompanyFileRepository(YelgDbContext context)
        {
            _context = context;
        }

        public Task<Company?> GetFileAsync(long companyId, CancellationToken ct = default)
        {
            return _context.Companies
                .AsNoTracking()
                .AsSplitQuery()
                .Include(c => c.Activity)
                .Include(c => c.Partners)
                .Include(c => c.Documents).ThenInclude(d => d.AddedBy)
                .Include(c => c.Issues)
                .Include(c => c.Meetings).ThenInclude(m => m.Attendees)
                .FirstOrDefaultAsync(c => c.Id == companyId && c.IsActive, ct);
        }

        public Task<Company?> GetCompanyAsync(long companyId, CancellationToken ct = default) =>
            _context.Companies.FirstOrDefaultAsync(c => c.Id == companyId && c.IsActive, ct);

        public Task<bool> IsReviewerAsync(long companyId, long userId, CancellationToken ct = default) =>
            _context.Evaluations.AnyAsync(e => e.CompanyId == companyId && e.ReviewerId == userId, ct);

        public Task<List<CompanyPartner>> GetPartnersAsync(long companyId, CancellationToken ct = default) =>
            _context.CompanyPartners.Where(p => p.CompanyId == companyId).ToListAsync(ct);

        public Task<CompanyPartner?> GetPartnerAsync(long partnerId, CancellationToken ct = default) =>
            _context.CompanyPartners.FirstOrDefaultAsync(p => p.Id == partnerId, ct);

        public Task<CompanyDocument?> GetDocumentAsync(long documentId, CancellationToken ct = default) =>
            _context.CompanyDocuments.Include(d => d.Company).FirstOrDefaultAsync(d => d.Id == documentId, ct);

        public Task<CompanyIssue?> GetIssueAsync(long issueId, CancellationToken ct = default) =>
            _context.CompanyIssues.Include(i => i.Company).FirstOrDefaultAsync(i => i.Id == issueId, ct);

        public Task<Meeting?> GetMeetingAsync(long meetingId, CancellationToken ct = default)
        {
            return _context.Meetings
                .Include(m => m.Attendees)
                .Include(m => m.Company).ThenInclude(c => c.Activity)
                .FirstOrDefaultAsync(m => m.Id == meetingId, ct);
        }

        public async Task<int> NextMeetingNumberAsync(long companyId, CancellationToken ct = default)
        {
            var last = await _context.Meetings.IgnoreQueryFilters()
                .Where(m => m.CompanyId == companyId)
                .MaxAsync(m => (int?)m.Number, ct);
            return (last ?? 0) + 1;
        }

        public void Add(CompanyPartner partner) => _context.CompanyPartners.Add(partner);
        public void Add(CompanyDocument document) => _context.CompanyDocuments.Add(document);
        public void Add(CompanyIssue issue) => _context.CompanyIssues.Add(issue);
        public void Add(Meeting meeting) => _context.Meetings.Add(meeting);

        public void Remove(CompanyPartner partner) => SoftDelete.MarkDeleted(partner);
        public void Remove(CompanyDocument document) => SoftDelete.MarkDeleted(document);
        public void Remove(CompanyIssue issue) => SoftDelete.MarkDeleted(issue);
        public void Remove(Meeting meeting) => SoftDelete.MarkDeleted(meeting);
    }
}
