using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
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
    private readonly IConfiguration _configuration;

    public SetupModel(
        LocalAuthenticationService authentication,
        WorkspaceAuditService audit,
        IConfiguration configuration)
    {
        _authentication = authentication;
        _audit = audit;
        _configuration = configuration;
    }

    [BindProperty] public string UserName { get; set; } = "";
    [BindProperty] public string Password { get; set; } = "";
    [BindProperty] public string ConfirmPassword { get; set; } = "";
    [BindProperty] public string SetupKey { get; set; } = "";

    public string? ErrorMessage { get; private set; }

    public bool RequiresSetupKey =>
        string.Equals(_configuration["SPP_HOSTED"], "true", StringComparison.OrdinalIgnoreCase);

    public bool IsSetupAvailable =>
        !RequiresSetupKey || (_configuration["SPP_INITIAL_SETUP_KEY"]?.Length ?? 0) >= 32;

    public IActionResult OnGet()
    {
        if (_authentication.HasUsers) return RedirectToPage("/Login");

        if (!IsSetupAvailable)
        {
            ErrorMessage = "Первоначальная настройка пока отключена. Владелец сайта должен задать секрет SPP_INITIAL_SETUP_KEY в панели хостинга.";
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (_authentication.HasUsers) return RedirectToPage("/Login");

        if (!IsSetupAvailable)
        {
            ErrorMessage = "Первоначальная настройка пока отключена. Владелец сайта должен задать секрет SPP_INITIAL_SETUP_KEY в панели хостинга.";
            ClearPasswords();
            return Page();
        }

        if (RequiresSetupKey && !IsValidSetupKey())
        {
            ErrorMessage = "Неверный ключ первоначальной настройки.";
            SetupKey = "";
            ClearPasswords();
            ModelState.Remove(nameof(SetupKey));
            return Page();
        }

        if (RequiresSetupKey)
        {
            SetupKey = "";
            ModelState.Remove(nameof(SetupKey));
        }

        if (!string.Equals(Password, ConfirmPassword, StringComparison.Ordinal))
        {
            ErrorMessage = "Пароли не совпадают.";
            ClearPasswords();
            return Page();
        }

        try
        {
            var user = _authentication.CreateInitialAdministrator(UserName, Password);
            var claims = new List<Claim>
            {
                new(ClaimTypes.NameIdentifier, user.Id.ToString()),
                new(ClaimTypes.Name, user.UserName),
                new(ClaimTypes.Role, user.Role),
                new("spp:security_stamp", user.SecurityStamp)
            };
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);
            HttpContext.User = principal;
            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties { IsPersistent = false });
            _audit.Record("auth.initial_admin_created", "user", user.Id.ToString(), "Создана первоначальная учётная запись администратора.");

            return RedirectToPage("/Index");
        }
        catch (Exception ex)
        {
            ErrorMessage = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
            ClearPasswords();
            return Page();
        }
    }

    private bool IsValidSetupKey()
    {
        var expected = _configuration["SPP_INITIAL_SETUP_KEY"];
        if (string.IsNullOrEmpty(expected) || string.IsNullOrEmpty(SetupKey) || SetupKey.Length > 512)
            return false;

        var expectedBytes = Encoding.UTF8.GetBytes(expected);
        var suppliedBytes = Encoding.UTF8.GetBytes(SetupKey);
        return expectedBytes.Length == suppliedBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedBytes, suppliedBytes);
    }

    private void ClearPasswords()
    {
        Password = "";
        ConfirmPassword = "";
        ModelState.Remove(nameof(Password));
        ModelState.Remove(nameof(ConfirmPassword));
    }
}
