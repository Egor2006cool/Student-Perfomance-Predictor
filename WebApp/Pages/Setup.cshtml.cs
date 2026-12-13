using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Services;

namespace StudentPerformance.Web.Pages;

public sealed class SetupModel : PageModel
{
    private readonly LocalAuthenticationService _authentication;
    private readonly WorkspaceAuditService _audit;

    public SetupModel(LocalAuthenticationService authentication, WorkspaceAuditService audit)
    {
        _authentication = authentication;
        _audit = audit;
    }

    [BindProperty] public string UserName { get; set; } = "";
    [BindProperty] public string Password { get; set; } = "";
    [BindProperty] public string ConfirmPassword { get; set; } = "";

    public string? ErrorMessage { get; private set; }

    public IActionResult OnGet()
    {
        if (_authentication.HasUsers) return RedirectToPage("/Login");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (_authentication.HasUsers) return RedirectToPage("/Login");

        if (!string.Equals(Password, ConfirmPassword, StringComparison.Ordinal))
        {
            ErrorMessage = "Пароли не совпадают.";
            Password = "";
            ConfirmPassword = "";
            return Page();
        }

        try
        {
            var user = _authentication.CreateInitialAdministrator(UserName, Password);
            _audit.Record("auth.initial_admin_created", "user", user.Id.ToString(), "Создана первоначальная учётная запись администратора.");

            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, user.UserName),
                new(ClaimTypes.Role, user.Role)
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity),
                new AuthenticationProperties { IsPersistent = false });

            return RedirectToPage("/Index");
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            Password = "";
            ConfirmPassword = "";
            return Page();
        }
    }
}