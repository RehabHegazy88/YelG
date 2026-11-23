namespace YelG.DAL.Abstractions
{
    /// <summary>The signed-in user, implemented by the web project from HttpContext.</summary>
    public interface ICurrentUser
    {
        long? UserId { get; }
        string? UserName { get; }
        bool IsAdmin { get; }

        /// <summary>A client account (a person from a client company): the client portal only.</summary>
        bool IsClient { get; }

        /// <summary>The client account's company; null for YelG's own users.</summary>
        long? CompanyId { get; }
    }
}
