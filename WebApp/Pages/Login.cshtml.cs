using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Services;

namespace StudentPerformance.Web.Pages;

public sealed class LoginModel : PageModel
{
    private readonly LocalAuthenticationService _authentication;
    private readonly WorkspaceAuditService _audit;

    public LoginModel(LocalAuthenticationService authentication, WorkspaceAuditService audit)
    {
        _authentication = authentication;
        _audit = audit;
    }

    [BindProperty] public string UserName { get; set; } = "";
    [BindProperty] public string Password { get; set; } = "";
    [BindProperty] public bool RememberMe { get; set; }

    public string? ErrorMessage { get; private set; }

    public IActionResult OnGet()
    {
        if (!_authentication.HasUsers) return RedirectToPage("/Setup");
        if (User.Identity?.IsAuthenticated == true) return RedirectToPage("/Index");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!_authentication.HasUsers) return RedirectToPage("/Setup");

        var remoteIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "";
        var user = _authentication.Authenticate(UserName, Password, remoteIp, out bool lockedOut);
        if (user is null)
        {
            ErrorMessage = lockedOut
                ? "Слишком много неудачных попыток. Повторите вход через 10 минут."
                : "Неверный логин или пароль, либо учётная запись отключена.";
            Password = "";
            return Page();
        }

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName),
            new(ClaimTypes.Role, user.Role),
            new("spp:security_stamp", user.SecurityStamp)
        };
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        var principal = new ClaimsPrincipal(identity);
        var properties = new AuthenticationProperties
        {
            IsPersistent = RememberMe,
            AllowRefresh = true
        };

        if (RememberMe)
            properties.ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8);

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal, properties);
        return RedirectToPage("/Index");
    }

    public async Task<IActionResult> OnPostLogoutAsync()
    {
        int? userId = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out int parsedId)
            ? parsedId
            : null;
        _authentication.RecordLogout(
            userId,
            User.Identity?.Name ?? "",
            User.FindFirstValue(ClaimTypes.Role) ?? "",
            HttpContext.Connection.RemoteIpAddress?.ToString() ?? "");

        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToPage("/Login");
    }
}