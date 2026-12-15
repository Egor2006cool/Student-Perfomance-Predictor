using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Services;

namespace StudentPerformance.Web.Pages;

public sealed class UsersModel : PageModel
{
    private readonly LocalAuthenticationService _authentication;
    private readonly WorkspaceAuditService _audit;

    public UsersModel(LocalAuthenticationService authentication, WorkspaceAuditService audit)
    {
        _authentication = authentication;
        _audit = audit;
    }

    public List<WorkspaceUserSummary> Users { get; private set; } = new();

    [BindProperty] public string NewUserName { get; set; } = "";
    [BindProperty] public string NewPassword { get; set; } = "";
    [BindProperty] public string NewUserRole { get; set; } = "Teacher";
    [BindProperty] public int TargetUserId { get; set; }
    [BindProperty] public string ResetPasswordValue { get; set; } = "";
    public string? SuccessMessage { get; private set; }

    public void OnGet() => LoadUsers();

    public IActionResult OnPostCreateUser()
    {
        ModelState.Remove(nameof(TargetUserId));
        ModelState.Remove(nameof(ResetPasswordValue));

        try
        {
            var user = _authentication.CreateUser(NewUserName, NewPassword, NewUserRole);
            _audit.Record("security.user_created", "user", user.Id.ToString(), user.Role == "Administrator" ? "Создана учётная запись администратора." : "Создана учётная запись преподавателя.");
            TempData["UsersNotice"] = "Учётная запись создана.";
            return RedirectToPage();
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex));
            LoadUsers();
            return Page();
        }
    }

    public IActionResult OnPostToggleActive()
    {
        ModelState.Remove(nameof(NewUserName));
        ModelState.Remove(nameof(NewPassword));
        ModelState.Remove(nameof(NewUserRole));
        ModelState.Remove(nameof(ResetPasswordValue));

        int actorId = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out int parsedId) ? parsedId : 0;
        var target = _authentication.GetUsers().FirstOrDefault(x => x.Id == TargetUserId);
        if (target is null)
        {
            ModelState.AddModelError(string.Empty, "Учётная запись не найдена.");
            LoadUsers();
            return Page();
        }

        try
        {
            _authentication.ChangeUserActive(TargetUserId, !target.IsActive, actorId);
            _audit.Record(
                target.IsActive ? "security.user_disabled" : "security.user_enabled",
                "user",
                TargetUserId.ToString(),
                target.IsActive ? "Учётная запись отключена." : "Учётная запись включена.");
            TempData["UsersNotice"] = target.IsActive
                ? "Учётная запись отключена. Её текущие сеансы будут завершены."
                : "Учётная запись включена.";
            return RedirectToPage();
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex));
            LoadUsers();
            return Page();
        }
    }

    public IActionResult OnPostResetPassword()
    {
        ModelState.Remove(nameof(NewUserName));
        ModelState.Remove(nameof(NewPassword));
        ModelState.Remove(nameof(NewUserRole));

        try
        {
            _authentication.ResetPassword(TargetUserId, ResetPasswordValue);
            _audit.Record("security.password_reset", "user", TargetUserId.ToString(), "Администратор установил новый пароль учётной записи.");
            TempData["UsersNotice"] = "Пароль обновлён.";
            return RedirectToPage();
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex));
            LoadUsers();
            return Page();
        }
    }

    private void LoadUsers()
    {
        Users = _authentication.GetUsers();
    }
}