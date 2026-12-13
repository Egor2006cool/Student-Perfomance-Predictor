using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using StudentPerformance.Web.Services;

namespace StudentPerformance.Web.Security;

public sealed class WorkspaceCookieEvents : CookieAuthenticationEvents
{
    private readonly LocalAuthenticationService _authentication;

    public WorkspaceCookieEvents(LocalAuthenticationService authentication)
    {
        _authentication = authentication;
    }

    public override async Task ValidatePrincipal(CookieValidatePrincipalContext context)
    {
        var idValue = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var role = context.Principal?.FindFirstValue(ClaimTypes.Role) ?? "";
        var securityStamp = context.Principal?.FindFirstValue("spp:security_stamp") ?? "";

        if (!int.TryParse(idValue, out int userId) ||
            string.IsNullOrWhiteSpace(securityStamp) ||
            !_authentication.IsUserActive(userId, role, securityStamp))
        {
            context.RejectPrincipal();
            await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    }
}