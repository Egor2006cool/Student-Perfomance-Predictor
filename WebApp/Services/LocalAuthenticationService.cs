using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;

namespace StudentPerformance.Web.Services;

public sealed class LocalAuthenticationService
{
    private const int Iterations = 210_000;
    private const int SaltBytes = 16;
    private const int HashBytes = 32;
    private static readonly TimeSpan FailureWindow = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(10);
    private const int MaxFailures = 5;

    private readonly WorkspaceSecurityStore _store;
    private readonly ILogger<LocalAuthenticationService> _logger;
    private readonly ConcurrentDictionary<string, LoginFailureState> _failures = new();
    private readonly string _dummyHash = CreatePasswordHash(Guid.NewGuid().ToString("N"));

    public LocalAuthenticationService(WorkspaceSecurityStore store, ILogger<LocalAuthenticationService> logger)
    {
        _store = store;
        _logger = logger;
    }

    public bool HasUsers => _store.HasUsers();

    public WorkspaceUserRecord CreateInitialAdministrator(string userName, string password)
    {
        ValidateCredentials(userName, password);
        return _store.CreateInitialAdministrator(userName.Trim(), CreatePasswordHash(password));
    }

    public WorkspaceUserRecord CreateUser(string userName, string password, string role)
    {
        ValidateCredentials(userName, password);
        if (role != "Administrator" && role != "Teacher")
            throw new InvalidOperationException("Выбрана неизвестная роль пользователя.");

        try
        {
            return _store.CreateUser(userName.Trim(), CreatePasswordHash(password), role);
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
        var key = (remoteIp ?? "") + "|" + safeUserName.ToUpperInvariant();
        var now = DateTimeOffset.UtcNow;

        if (_failures.TryGetValue(key, out var state) && state.LockedUntil > now)
        {
            lockedOut = true;
            return null;
        }

        var user = validUserName ? _store.FindUserByName(normalized) : null;
        var safePassword = (password ?? "").Length <= 256 ? (password ?? "") : "";
        var validHash = VerifyPassword(user?.PasswordHash ?? _dummyHash, safePassword);
        if (user is not null && user.IsActive && validHash)
        {
            _failures.TryRemove(key, out _);
            _store.UpdateLastLogin(user.Id);
            WriteAudit(user.Id, user.UserName, user.Role, "auth.login_succeeded",
                "authentication", user.Id.ToString(), "Успешный вход в кабинет.", remoteIp ?? string.Empty);
            lockedOut = false;
            return user;
        }

        _failures.AddOrUpdate(key,
            _ => new LoginFailureState(1, now, DateTimeOffset.MinValue),
            (_, previous) =>
            {
                // Start a fresh failure window after a lockout has expired.
                // Otherwise the old count would immediately trigger another lockout.
                if (now - previous.FirstFailure > FailureWindow
                    || (previous.LockedUntil != DateTimeOffset.MinValue && previous.LockedUntil <= now))
                    return new LoginFailureState(1, now, DateTimeOffset.MinValue);

                int count = previous.Count + 1;
                return new LoginFailureState(
                    count,
                    previous.FirstFailure,
                    count >= MaxFailures ? now.Add(LockoutDuration) : DateTimeOffset.MinValue);
            });

        WriteAudit(user?.Id, safeUserName, user?.Role ?? "", "auth.login_failed",
            "authentication", user?.Id.ToString(), "Неудачная попытка входа.", remoteIp ?? string.Empty);
        lockedOut = _failures.TryGetValue(key, out var current) && current.LockedUntil > now;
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
        _store.UpdatePassword(userId, CreatePasswordHash(password));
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

    private static string CreatePasswordHash(string password)
    {
        byte[] salt = RandomNumberGenerator.GetBytes(SaltBytes);
        byte[] hash = Rfc2898DeriveBytes.Pbkdf2(password, salt, Iterations, HashAlgorithmName.SHA256, HashBytes);
        return $"pbkdf2-sha256:{Iterations}:{Convert.ToBase64String(salt)}:{Convert.ToBase64String(hash)}";
    }

    private static bool VerifyPassword(string encoded, string password)
    {
        try
        {
            var parts = encoded.Split(':');
            if (parts.Length != 4 || parts[0] != "pbkdf2-sha256") return false;
            if (!int.TryParse(parts[1], out int iterations) || iterations < 100_000 || iterations > 1_000_000) return false;

            byte[] salt = Convert.FromBase64String(parts[2]);
            byte[] expected = Convert.FromBase64String(parts[3]);
            if (salt.Length < 16 || expected.Length < 24 || expected.Length > 64) return false;

            byte[] actual = Rfc2898DeriveBytes.Pbkdf2(password, salt, iterations, HashAlgorithmName.SHA256, expected.Length);
            return CryptographicOperations.FixedTimeEquals(actual, expected);
        }
        catch
        {
            return false;
        }
    }

    private sealed record LoginFailureState(int Count, DateTimeOffset FirstFailure, DateTimeOffset LockedUntil);
}