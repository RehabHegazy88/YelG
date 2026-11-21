using YelG.BLL.ViewModel;

namespace YelG.BLL.Services.Users
{
    public interface IUserAdminService
    {
        /// <summary>Admin: every account. Regular users get the active ones only (for display names).</summary>
        Task<List<UserListItem>> ListAsync(CancellationToken ct = default);

        Task<long> CreateAsync(SaveUserRequest request, CancellationToken ct = default);

        /// <summary>
        /// Admin: name, role, active flag and optionally a new password. An admin cannot deactivate
        /// or demote their own account. Role or status changes sign the user out within a minute.
        /// </summary>
        Task UpdateAsync(long userId, SaveUserRequest request, CancellationToken ct = default);

        /// <summary>
        /// Admin: gives a staff user a new temporary password (they choose their own at the next sign-in), lifts a
        /// lockout from failed attempts, and ends the user's open sessions. Not for one's own account: that is
        /// "change password".
        /// </summary>
        Task ResetPasswordAsync(long userId, string? newPassword, CancellationToken ct = default);
    }
}
