using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace StudentPerformance.Web.Services;

public sealed class LocalAuthenticationService
{
    private static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(10);
    private const int MaxFailures = 5;

    private readonly WorkspaceSecurityStore _store;
    private readonly ILogger<LocalAuthenticationService> _logger;
    private readonly string _dummyHash = WorkspacePasswordHasher.CreateHash(Guid.NewGuid().ToString("N"));

    public LocalAuthenticationService(WorkspaceSecurityStore store, ILogger<LocalAuthenticationService> logger)
    {
        _store = store;
        _logger = logger;
    }

    public bool HasUsers => _store.HasUsers();

    public WorkspaceUserRecord CreateInitialAdministrator(string userName, string password)
    {
        ValidateCredentials(userName, password);
        return _store.CreateInitialAdministrator(userName.Trim(), WorkspacePasswordHasher.CreateHash(password));
    }

    public WorkspaceUserRecord CreateUser(string userName, string password, string role)
    {
        ValidateCredentials(userName, password);
        if (role != "Administrator" && role != "Teacher")
            throw new InvalidOperationException("Выбрана неизвестная роль пользователя.");

        try
        {
            return _store.CreateUser(userName.Trim(), WorkspacePasswordHasher.CreateHash(password), role);
        }
        catch (Microsoft.Data.Sqlite.SqliteException ex) when (ex.SqliteErrorCode == 19)
        {
            throw new InvalidOperationException("Пользователь с таким логином уже существует.");
        }
    }

    public WorkspaceUserRecord? Authenticate(string userName, string password, string? remoteIp, out bool lockedOut)
    {
        var normalized = (userName ?? "").Trim();
        var safeUserName = normalized.Length > 32 ? normalized[..32] : normalized;
        var validUserName = normalized.Length <= 32 &&
            Regex.IsMatch(normalized, @"^[A-Za-zА-Яа-яЁё0-9._-]{3,32}$");
        var key = safeUserName.ToUpperInvariant();
        var now = DateTimeOffset.UtcNow;

        // Persist account lockouts only for syntactically valid usernames.
        // Overlong/malformed names must not collide with a real account after truncation.
        if (validUserName && _store.GetLoginLockout(key, now).HasValue)
        {
            lockedOut = true;
            return null;
        }

        var user = validUserName ? _store.FindUserByName(normalized) : null;
        var safePassword = (password ?? "").Length <= 256 ? (password ?? "") : "";
        var validHash = WorkspacePasswordHasher.Verify(user?.PasswordHash ?? _dummyHash, safePassword);
        if (user is not null && user.IsActive && validHash)
        {
            _store.ClearLoginFailures(key);
            _store.UpdateLastLogin(user.Id);
            WriteAudit(user.Id, user.UserName, user.Role, "auth.login_succeeded",
                "authentication", user.Id.ToString(), "Успешный вход в кабинет.", remoteIp ?? string.Empty);
            lockedOut = false;
            return user;
        }

        lockedOut = validUserName &&
            _store.RegisterFailedLogin(key, now, MaxFailures, FailureWindow, LockoutDuration);

        WriteAudit(user?.Id, safeUserName, user?.Role ?? "", "auth.login_failed",
            "authentication", user?.Id.ToString(), "Неудачная попытка входа.", remoteIp ?? string.Empty);
        return null;
    }

    public void RecordLogout(int? userId, string userName, string role, string? remoteIp)
    {
        WriteAudit(userId, userName, role, "auth.logout",
            "authentication", userId?.ToString(), "Выход из кабинета.", remoteIp ?? string.Empty);
    }

    public bool IsUserActive(int userId, string role, string securityStamp) =>
        _store.IsUserActive(userId, role, securityStamp);
    public List<WorkspaceUserSummary> GetUsers() => _store.GetUsers();
    public void ChangeUserActive(int userId, bool isActive, int actorUserId) => _store.SetUserActive(userId, isActive, actorUserId);

    public void ResetPassword(int userId, string password)
    {
        if (string.IsNullOrWhiteSpace(password) || password.Length < 12)
            throw new InvalidOperationException("Пароль должен содержать не менее 12 символов.");
        if (password.Length > 256)
            throw new InvalidOperationException("Пароль не должен превышать 256 символов.");
        _store.UpdatePassword(userId, WorkspacePasswordHasher.CreateHash(password));
    }

    private void WriteAudit(
        int? userId,
        string userName,
        string role,
        string actionKey,
        string entityType,
        string? entityId,
        string details,
        string remoteIp)
    {
        try
        {
            _store.AddAuditEntry(userId, userName, role, actionKey, entityType, entityId, details, remoteIp);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write authentication audit entry {ActionKey}.", actionKey);
        }
    }

    private static void ValidateCredentials(string userName, string password)
    {
        if (string.IsNullOrWhiteSpace(userName) ||
            !Regex.IsMatch(userName.Trim(), @"^[A-Za-zА-Яа-яЁё0-9._-]{3,32}$"))
        {
            throw new InvalidOperationException("Логин должен содержать от 3 до 32 символов: буквы, цифры, точку, дефис или подчёркивание.");
        }

        if (string.IsNullOrWhiteSpace(password) || password.Length < 12)
            throw new InvalidOperationException("Пароль должен содержать не менее 12 символов.");
        if (password.Length > 256)
            throw new InvalidOperationException("Пароль не должен превышать 256 символов.");
    }


}