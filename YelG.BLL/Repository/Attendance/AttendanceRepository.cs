using Microsoft.EntityFrameworkCore;
using YelG.BLL.IRepository;
using YelG.DAL.Data;
using YelG.Model.Attendance;
using YelG.Model.Auth;
using YelG.Model.Evaluations;

namespace YelG.BLL.Repository.Attendance
{
    public sealed class AttendanceRepository : IAttendanceRepository
    {
        private readonly YelgDbContext _context;

        public AttendanceRepository(YelgDbContext context)
        {
            _context = context;
        }

        public Task<AttendanceRecord?> GetOpenAsync(long userId, DateOnly day, CancellationToken ct = default) =>
            _context.AttendanceRecords
                .FirstOrDefaultAsync(r => r.UserId == userId && r.WorkDay == day && r.CheckOutAt == null, ct);

        public Task<AttendanceRecord?> GetAsync(long recordId, CancellationToken ct = default) =>
            _context.AttendanceRecords
                .Include(r => r.User)
                .Include(r => r.Company)
                .FirstOrDefaultAsync(r => r.Id == recordId, ct);

        public Task<List<AttendanceRecord>> ListAsync(DateOnly from, DateOnly to, long? userId, CancellationToken ct = default)
        {
            var records = _context.AttendanceRecords
                .AsNoTracking()
                .Include(r => r.User)
                .Include(r => r.Company)
                .Where(r => r.WorkDay >= from && r.WorkDay <= to);
            if (userId is { } id) records = records.Where(r => r.UserId == id);
            return records.OrderBy(r => r.CheckInAt).ThenBy(r => r.Id).ToListAsync(ct);
        }

        public Task<int> CountIncompleteAsync(long userId, DateOnly today, CancellationToken ct = default) =>
            _context.AttendanceRecords.CountAsync(r => r.UserId == userId && r.WorkDay < today && r.CheckOutAt == null, ct);

        public Task<List<Company>> ListCompaniesAsync(CancellationToken ct = default) =>
            _context.Companies
                .AsNoTracking()
                .Where(c => c.IsActive && !c.IsArchived)
                .OrderBy(c => c.Name)
                .ToListAsync(ct);

        public Task<Company?> FindCompanyAsync(long companyId, CancellationToken ct = default) =>
            _context.Companies.AsNoTracking().FirstOrDefaultAsync(c => c.Id == companyId && c.IsActive && !c.IsArchived, ct);

        public Task<List<User>> ListStaffAsync(CancellationToken ct = default) =>
            _context.Users
                .AsNoTracking()
                .Where(u => u.IsActive && !u.IsBuiltIn && u.CompanyId == null)
                .OrderBy(u => u.DisplayName)
                .ToListAsync(ct);

        public void Add(AttendanceRecord record) => _context.AttendanceRecords.Add(record);
    }
}
