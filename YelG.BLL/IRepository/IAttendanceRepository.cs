using YelG.Model.Attendance;
using YelG.Model.Auth;
using YelG.Model.Evaluations;

namespace YelG.BLL.IRepository
{
    public interface IAttendanceRepository
    {
        /// <summary>The employee's open period of that day (tracked), if any.</summary>
        Task<AttendanceRecord?> GetOpenAsync(long userId, DateOnly day, CancellationToken ct = default);

        /// <summary>Tracked record with its employee and company.</summary>
        Task<AttendanceRecord?> GetAsync(long recordId, CancellationToken ct = default);

        /// <summary>
        /// Read-only records of the days <paramref name="from"/>..<paramref name="to"/> (both inclusive) with employee
        /// and company, oldest first; one employee's, or everyone's when <paramref name="userId"/> is null.
        /// </summary>
        Task<List<AttendanceRecord>> ListAsync(DateOnly from, DateOnly to, long? userId, CancellationToken ct = default);

        /// <summary>How many of the employee's periods before <paramref name="today"/> were never checked out.</summary>
        Task<int> CountIncompleteAsync(long userId, DateOnly today, CancellationToken ct = default);

        /// <summary>The companies an assignment can be at: active and not archived, by name (read-only).</summary>
        Task<List<Company>> ListCompaniesAsync(CancellationToken ct = default);

        Task<Company?> FindCompanyAsync(long companyId, CancellationToken ct = default);

        /// <summary>YelG's own active users (no client accounts, no built-in user), by display name (read-only).</summary>
        Task<List<User>> ListStaffAsync(CancellationToken ct = default);

        void Add(AttendanceRecord record);
    }
}
