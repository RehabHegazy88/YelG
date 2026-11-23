using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using YelG.Model.Auth;

namespace YelG.AdminPortal.Infrastructure
{
    /// <summary>
    /// Keeps client accounts (people from a client company) inside the client portal: any other page sends
    /// them back to it, and staff are kept out of the portal. The services refuse client accounts as well
    /// (RequireUserId), so this is the first of two locks, not the only one.
    /// </summary>
    public sealed class ClientAreaFilter : IAuthorizationFilter
    {
        public const string PortalController = "ClientPortal";

        private static readonly HashSet<string> AccountActions =
            new(StringComparer.OrdinalIgnoreCase) { "ChangePassword", "Logout", "Login", "AccessDenied" };

        public void OnAuthorization(AuthorizationFilterContext context)
        {
            var user = context.HttpContext.User;
            if (user.Identity?.IsAuthenticated != true) return;

            var controller = context.RouteData.Values["controller"] as string ?? string.Empty;
            var action = context.RouteData.Values["action"] as string ?? string.Empty;
            var inPortal = string.Equals(controller, PortalController, StringComparison.OrdinalIgnoreCase);
            var inAccount = string.Equals(controller, "Account", StringComparison.OrdinalIgnoreCase) && AccountActions.Contains(action);

            if (user.IsClient())
            {
                if (inPortal || inAccount) return;
                context.Result = context.HttpContext.Request.IsAjax()
                    ? new JsonResult(new { error = "هذه الصفحة لفريق YelG فقط." }) { StatusCode = StatusCodes.Status403Forbidden }
                    : new RedirectToActionResult("Index", PortalController, null);
            }
            else if (inPortal)
            {
                context.Result = new RedirectToActionResult("Index", "Home", null);
            }
        }
    }
}
