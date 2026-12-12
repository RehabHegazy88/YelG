namespace YelG.Model.Auth
{
    /// <summary>Role names used by [Authorize] and the seeder; each maps to a <see cref="RoleType"/>.</summary>
    public static class AppRoles
    {
        public const string Admin = "Admin";
        public const string User = "User";

        /// <summary>A person from a client company: the client portal only, never the staff screens.</summary>
        public const string Client = "Client";

        public static RoleType TypeOf(string roleName) => roleName switch
        {
            Admin => RoleType.Admin,
            Client => RoleType.Viewer,
            _ => RoleType.Auditor
        };
    }

    /// <summary>Accounts the system creates itself; they never sign in.</summary>
    public static class BuiltInUsers
    {
        /// <summary>Owner of rows written without a signed-in user (seeding, startup).</summary>
        public const long SystemId = 1;
        public const string SystemUserName = "system";
    }
}
