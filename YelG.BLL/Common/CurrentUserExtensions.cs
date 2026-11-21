using YelG.DAL.Abstractions;

namespace YelG.BLL.Common
{
    public static class CurrentUserExtensions
    {
        /// <summary>
        /// A signed-in YELG user (staff). Client accounts are refused: every staff service starts here, so a
        /// client can reach nothing but the client portal even if a screen were opened to them by mistake.
        /// </summary>
        public static long RequireUserId(this ICurrentUser user)
        {
            var id = user.RequireSignedIn();
            return user.IsClient ? throw new ForbiddenException("هذه الصفحة لفريق YELG فقط.") : id;
        }

        /// <summary>Anyone signed in, staff or client (changing one's own password).</summary>
        public static long RequireSignedIn(this ICurrentUser user) =>
            user.UserId ?? throw new ForbiddenException("انتهت الجلسة. سجّلي الدخول مرة أخرى.");

        /// <summary>A signed-in client account; returns its user id and its company.</summary>
        public static (long UserId, long CompanyId) RequireClient(this ICurrentUser user)
        {
            var id = user.RequireSignedIn();
            return user.IsClient && user.CompanyId is { } companyId
                ? (id, companyId)
                : throw new ForbiddenException("هذه الصفحة لحسابات العملاء فقط.");
        }

        public static long RequireAdmin(this ICurrentUser user)
        {
            var id = user.RequireUserId();
            return user.IsAdmin ? id : throw new ForbiddenException("هذه العملية متاحة للـAdmin فقط.");
        }
    }
}
