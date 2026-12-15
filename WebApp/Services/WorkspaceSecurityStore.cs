using Microsoft.Data.Sqlite;

namespace StudentPerformance.Web.Services;

public sealed class WorkspaceSecurityStore
{
    private readonly string _connectionString;

    public WorkspaceSecurityStore(IConfiguration configuration)
    {
        var configured = configuration.GetConnectionString("Workspace");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var builder = new SqliteConnectionStringBuilder(configured)
            {
                Mode = SqliteOpenMode.ReadWriteCreate,
                ForeignKeys = true,
                DefaultTimeout = 10
            };
            _connectionString = builder.ToString();
        }
        else
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "StudentPerformancePredictor",
                "students.db");

            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            _connectionString = new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Cache = SqliteCacheMode.Shared,
                ForeignKeys = true,
                DefaultTimeout = 10
            }.ToString();
        }

        EnsureSchema();
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var pragma = connection.CreateCommand();
        pragma.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 10000;";
        pragma.ExecuteNonQuery();
        return connection;
    }

    private void EnsureSchema()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
CREATE TABLE IF NOT EXISTS WorkspaceUsers (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    UserName TEXT NOT NULL COLLATE NOCASE UNIQUE,
    PasswordHash TEXT NOT NULL,
    Role TEXT NOT NULL CHECK(Role IN ('Administrator', 'Teacher')),
    IsActive INTEGER NOT NULL DEFAULT 1 CHECK(IsActive IN (0, 1)),
    CreatedAt TEXT NOT NULL,
    LastLoginAt TEXT NULL,
    SecurityStamp TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS WorkspaceAuditLog (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    UserId INTEGER NULL,
    UserName TEXT NOT NULL DEFAULT '',
    Role TEXT NOT NULL DEFAULT '',
    ActionKey TEXT NOT NULL,
    EntityType TEXT NOT NULL DEFAULT '',
    EntityId TEXT NULL,
    Details TEXT NOT NULL DEFAULT '',
    RemoteIp TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    FOREIGN KEY(UserId) REFERENCES WorkspaceUsers(Id) ON DELETE SET NULL
);
CREATE INDEX IF NOT EXISTS IX_WorkspaceAuditLog_CreatedAt
    ON WorkspaceAuditLog(CreatedAt DESC, Id DESC);
CREATE INDEX IF NOT EXISTS IX_WorkspaceAuditLog_User
    ON WorkspaceAuditLog(UserId, CreatedAt DESC);
CREATE TABLE IF NOT EXISTS WorkspaceLoginFailures (
    UserNameKey TEXT PRIMARY KEY COLLATE NOCASE,
    FailureCount INTEGER NOT NULL,
    FirstFailureAt TEXT NOT NULL,
    LockedUntil TEXT NULL,
    UpdatedAt TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_WorkspaceLoginFailures_UpdatedAt
    ON WorkspaceLoginFailures(UpdatedAt);
";
        command.ExecuteNonQuery();

        bool hasSecurityStamp = false;
        using (var columns = connection.CreateCommand())
        {
            columns.CommandText = "PRAGMA table_info(WorkspaceUsers);";
            using var reader = columns.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), "SecurityStamp", StringComparison.OrdinalIgnoreCase))
                    hasSecurityStamp = true;
            }
        }

        // Keep the schema change and backfill atomic. If the process is interrupted,
        // a later start must not leave existing accounts with an empty session stamp.
        using (var migrationTransaction = connection.BeginTransaction())
        {
            if (!hasSecurityStamp)
            {
                using var addColumn = connection.CreateCommand();
                addColumn.Transaction = migrationTransaction;
                addColumn.CommandText = "ALTER TABLE WorkspaceUsers ADD COLUMN SecurityStamp TEXT NOT NULL DEFAULT '';";
                addColumn.ExecuteNonQuery();
            }

            using var backfill = connection.CreateCommand();
            backfill.Transaction = migrationTransaction;
            backfill.CommandText = @"
UPDATE WorkspaceUsers
SET SecurityStamp = lower(hex(randomblob(16)))
WHERE SecurityStamp IS NULL OR SecurityStamp = '';";
            backfill.ExecuteNonQuery();
            migrationTransaction.Commit();
        }
    }


    public DateTimeOffset? GetLoginLockout(string userNameKey, DateTimeOffset now)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT LockedUntil FROM WorkspaceLoginFailures WHERE UserNameKey = @key LIMIT 1;";
        command.Parameters.AddWithValue("@key", userNameKey);
        var value = command.ExecuteScalar();
        if (value is null || value is DBNull) return null;
        return DateTimeOffset.TryParse(Convert.ToString(value), System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.RoundtripKind, out var lockedUntil) && lockedUntil > now
            ? lockedUntil
            : null;
    }

    public bool RegisterFailedLogin(
        string userNameKey,
        DateTimeOffset now,
        int maxFailures,
        TimeSpan failureWindow,
        TimeSpan lockoutDuration)
    {
        string nowText = now.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        int count = 0;
        DateTimeOffset firstFailure = now;
        DateTimeOffset? previousLockout = null;
        using (var read = connection.CreateCommand())
        {
            read.Transaction = transaction;
            read.CommandText = @"
SELECT FailureCount, FirstFailureAt, LockedUntil
FROM WorkspaceLoginFailures
WHERE UserNameKey = @key;";
            read.Parameters.AddWithValue("@key", userNameKey);
            using var reader = read.ExecuteReader();
            if (reader.Read())
            {
                count = reader.GetInt32(0);
                if (DateTimeOffset.TryParse(reader.GetString(1), System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.RoundtripKind, out var parsedFirst))
                    firstFailure = parsedFirst;
                if (!reader.IsDBNull(2) && DateTimeOffset.TryParse(reader.GetString(2),
                    System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind,
                    out var parsedLockout))
                    previousLockout = parsedLockout;
            }
        }

        if (previousLockout.HasValue && previousLockout.Value > now)
        {
            transaction.Commit();
            return true;
        }

        if (now - firstFailure > failureWindow || (previousLockout.HasValue && previousLockout.Value <= now))
        {
            count = 0;
            firstFailure = now;
        }

        count++;
        DateTimeOffset? lockedUntil = count >= maxFailures ? now.Add(lockoutDuration) : null;

        using (var write = connection.CreateCommand())
        {
            write.Transaction = transaction;
            write.CommandText = @"
INSERT INTO WorkspaceLoginFailures(UserNameKey, FailureCount, FirstFailureAt, LockedUntil, UpdatedAt)
VALUES(@key, @count, @first, @locked, @updated)
ON CONFLICT(UserNameKey) DO UPDATE SET
    FailureCount = excluded.FailureCount,
    FirstFailureAt = excluded.FirstFailureAt,
    LockedUntil = excluded.LockedUntil,
    UpdatedAt = excluded.UpdatedAt;";
            write.Parameters.AddWithValue("@key", userNameKey);
            write.Parameters.AddWithValue("@count", count);
            write.Parameters.AddWithValue("@first", firstFailure.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            write.Parameters.AddWithValue("@locked", lockedUntil.HasValue
                ? lockedUntil.Value.ToString("O", System.Globalization.CultureInfo.InvariantCulture)
                : DBNull.Value);
            write.Parameters.AddWithValue("@updated", nowText);
            write.ExecuteNonQuery();
        }

        // Old throttle rows contain no credentials and can be safely pruned after one day.
        using (var cleanup = connection.CreateCommand())
        {
            cleanup.Transaction = transaction;
            cleanup.CommandText = "DELETE FROM WorkspaceLoginFailures WHERE UpdatedAt < @cutoff;";
            cleanup.Parameters.AddWithValue("@cutoff",
                now.AddDays(-1).ToString("O", System.Globalization.CultureInfo.InvariantCulture));
            cleanup.ExecuteNonQuery();
        }

        transaction.Commit();
        return lockedUntil.HasValue && lockedUntil.Value > now;
    }

    public void ClearLoginFailures(string userNameKey)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM WorkspaceLoginFailures WHERE UserNameKey = @key;";
        command.Parameters.AddWithValue("@key", userNameKey);
        command.ExecuteNonQuery();
    }

    public bool HasUsers()
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT EXISTS(SELECT 1 FROM WorkspaceUsers LIMIT 1);";
        return Convert.ToInt32(command.ExecuteScalar()) == 1;
    }

    public WorkspaceUserRecord? FindUserByName(string userName)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT Id, UserName, PasswordHash, Role, IsActive, CreatedAt, COALESCE(LastLoginAt, ''), SecurityStamp
FROM WorkspaceUsers
WHERE UserName = @userName COLLATE NOCASE
LIMIT 1;";
        command.Parameters.AddWithValue("@userName", userName.Trim());
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadUser(reader) : null;
    }

    public WorkspaceUserRecord? GetUserById(int userId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT Id, UserName, PasswordHash, Role, IsActive, CreatedAt, COALESCE(LastLoginAt, ''), SecurityStamp
FROM WorkspaceUsers WHERE Id = @id LIMIT 1;";
        command.Parameters.AddWithValue("@id", userId);
        using var reader = command.ExecuteReader();
        return reader.Read() ? ReadUser(reader) : null;
    }

    public WorkspaceUserRecord CreateInitialAdministrator(string userName, string passwordHash)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        using (var count = connection.CreateCommand())
        {
            count.Transaction = transaction;
            count.CommandText = "SELECT COUNT(*) FROM WorkspaceUsers;";
            if (Convert.ToInt32(count.ExecuteScalar()) != 0)
                throw new InvalidOperationException("Первоначальная настройка уже выполнена. Войдите в систему под существующей учётной записью.");
        }

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = @"
INSERT INTO WorkspaceUsers(UserName, PasswordHash, Role, IsActive, CreatedAt, SecurityStamp)
VALUES(@userName, @passwordHash, 'Administrator', 1, @createdAt, @stamp);";
            insert.Parameters.AddWithValue("@userName", userName.Trim());
            insert.Parameters.AddWithValue("@passwordHash", passwordHash);
            insert.Parameters.AddWithValue("@createdAt", Now());
            insert.Parameters.AddWithValue("@stamp", Guid.NewGuid().ToString("N"));
            insert.ExecuteNonQuery();
        }

        int id;
        using (var identity = connection.CreateCommand())
        {
            identity.Transaction = transaction;
            identity.CommandText = "SELECT last_insert_rowid();";
            id = Convert.ToInt32(identity.ExecuteScalar());
        }

        transaction.Commit();
        return GetUserById(id) ?? throw new InvalidOperationException("Не удалось прочитать созданную учётную запись.");
    }

    public WorkspaceUserRecord CreateUser(string userName, string passwordHash, string role)
    {
        int id;
        using (var connection = Open())
        {
            using (var insert = connection.CreateCommand())
            {
                insert.CommandText = @"
INSERT INTO WorkspaceUsers(UserName, PasswordHash, Role, IsActive, CreatedAt, SecurityStamp)
VALUES(@userName, @passwordHash, @role, 1, @createdAt, @stamp);";
                insert.Parameters.AddWithValue("@userName", userName.Trim());
                insert.Parameters.AddWithValue("@passwordHash", passwordHash);
                insert.Parameters.AddWithValue("@createdAt", Now());
                insert.Parameters.AddWithValue("@role", role);
                insert.Parameters.AddWithValue("@stamp", Guid.NewGuid().ToString("N"));
                insert.ExecuteNonQuery();
            }

            using var identity = connection.CreateCommand();
            identity.CommandText = "SELECT last_insert_rowid();";
            id = Convert.ToInt32(identity.ExecuteScalar());
        }

        return GetUserById(id) ?? throw new InvalidOperationException("Не удалось прочитать созданную учётную запись.");
    }

    public void UpdateLastLogin(int userId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE WorkspaceUsers SET LastLoginAt = @at WHERE Id = @id;";
        command.Parameters.AddWithValue("@at", Now());
        command.Parameters.AddWithValue("@id", userId);
        command.ExecuteNonQuery();
    }

    public bool IsUserActive(int userId, string role, string securityStamp)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT EXISTS(
    SELECT 1 FROM WorkspaceUsers
    WHERE Id = @id AND IsActive = 1 AND Role = @role AND SecurityStamp = @stamp
);";
        command.Parameters.AddWithValue("@id", userId);
        command.Parameters.AddWithValue("@role", role);
        command.Parameters.AddWithValue("@stamp", securityStamp);
        return Convert.ToInt32(command.ExecuteScalar()) == 1;
    }

    public void UpdatePassword(int userId, string passwordHash)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "UPDATE WorkspaceUsers SET PasswordHash = @hash, SecurityStamp = @stamp WHERE Id = @id;";
        command.Parameters.AddWithValue("@hash", passwordHash);
        command.Parameters.AddWithValue("@stamp", Guid.NewGuid().ToString("N"));
        command.Parameters.AddWithValue("@id", userId);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Учётная запись не найдена.");
    }

    public void SetUserActive(int userId, bool isActive, int actorUserId)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        string role;
        using (var user = connection.CreateCommand())
        {
            user.Transaction = transaction;
            user.CommandText = "SELECT Role FROM WorkspaceUsers WHERE Id = @id;";
            user.Parameters.AddWithValue("@id", userId);
            role = Convert.ToString(user.ExecuteScalar()) ?? "";
            if (string.IsNullOrEmpty(role))
                throw new InvalidOperationException("Учётная запись не найдена.");
        }

        if (!isActive && userId == actorUserId)
            throw new InvalidOperationException("Нельзя отключить собственную учётную запись во время работы.");

        if (!isActive && role == "Administrator")
        {
            using var admins = connection.CreateCommand();
            admins.Transaction = transaction;
            admins.CommandText = "SELECT COUNT(*) FROM WorkspaceUsers WHERE Role = 'Administrator' AND IsActive = 1;";
            if (Convert.ToInt32(admins.ExecuteScalar()) <= 1)
                throw new InvalidOperationException("Нельзя отключить последнюю активную учётную запись администратора.");
        }

        using (var update = connection.CreateCommand())
        {
            update.Transaction = transaction;
            update.CommandText = "UPDATE WorkspaceUsers SET IsActive = @active, SecurityStamp = @stamp WHERE Id = @id;";
            update.Parameters.AddWithValue("@active", isActive ? 1 : 0);
            update.Parameters.AddWithValue("@stamp", Guid.NewGuid().ToString("N"));
            update.Parameters.AddWithValue("@id", userId);
            update.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public List<WorkspaceUserSummary> GetUsers()
    {
        var rows = new List<WorkspaceUserSummary>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT Id, UserName, Role, IsActive, CreatedAt, COALESCE(LastLoginAt, '')
FROM WorkspaceUsers
ORDER BY CASE Role WHEN 'Administrator' THEN 0 ELSE 1 END, UserName;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new WorkspaceUserSummary
            {
                Id = reader.GetInt32(0),
                UserName = reader.GetString(1),
                Role = reader.GetString(2),
                IsActive = reader.GetInt32(3) == 1,
                CreatedAt = reader.GetString(4),
                LastLoginAt = reader.GetString(5)
            });
        }
        return rows;
    }

    public void AddAuditEntry(
        int? userId,
        string userName,
        string role,
        string actionKey,
        string entityType,
        string? entityId,
        string details,
        string remoteIp)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
INSERT INTO WorkspaceAuditLog
(UserId, UserName, Role, ActionKey, EntityType, EntityId, Details, RemoteIp, CreatedAt)
VALUES(@userId, @userName, @role, @action, @entityType, @entityId, @details, @remoteIp, @createdAt);";
        command.Parameters.AddWithValue("@userId", userId.HasValue ? (object)userId.Value : DBNull.Value);
        command.Parameters.AddWithValue("@userName", Limit(userName, 100));
        command.Parameters.AddWithValue("@role", Limit(role, 40));
        command.Parameters.AddWithValue("@action", Limit(actionKey, 100));
        command.Parameters.AddWithValue("@entityType", Limit(entityType, 100));
        var safeEntityId = string.IsNullOrWhiteSpace(entityId) ? null : Limit(entityId, 100);
        command.Parameters.AddWithValue("@entityId", safeEntityId is null ? DBNull.Value : safeEntityId);
        command.Parameters.AddWithValue("@details", Limit(details, 500));
        command.Parameters.AddWithValue("@remoteIp", Limit(remoteIp, 64));
        command.Parameters.AddWithValue("@createdAt", Now());
        command.ExecuteNonQuery();
    }

    public List<WorkspaceAuditEntry> GetRecentAuditEntries(int limit = 300)
    {
        limit = Math.Clamp(limit, 1, 1000);
        var rows = new List<WorkspaceAuditEntry>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT Id, UserName, Role, ActionKey, EntityType, COALESCE(EntityId, ''),
       Details, RemoteIp, CreatedAt
FROM WorkspaceAuditLog
ORDER BY Id DESC
LIMIT @limit;";
        command.Parameters.AddWithValue("@limit", limit);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new WorkspaceAuditEntry
            {
                Id = reader.GetInt64(0),
                UserName = reader.GetString(1),
                Role = reader.GetString(2),
                ActionKey = reader.GetString(3),
                EntityType = reader.GetString(4),
                EntityId = reader.GetString(5),
                Details = reader.GetString(6),
                RemoteIp = reader.GetString(7),
                CreatedAt = reader.GetString(8)
            });
        }
        return rows;
    }

    private static WorkspaceUserRecord ReadUser(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        UserName = reader.GetString(1),
        PasswordHash = reader.GetString(2),
        Role = reader.GetString(3),
        IsActive = reader.GetInt32(4) == 1,
        CreatedAt = reader.GetString(5),
        LastLoginAt = reader.GetString(6),
        SecurityStamp = reader.GetString(7)
    };

    private static string Now() => DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
    private static string Limit(string? value, int maxLength)
    {
        value ??= "";
        return value.Length <= maxLength ? value : value[..maxLength];
    }
}

public sealed class WorkspaceUserRecord
{
    public int Id { get; set; }
    public string UserName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public string Role { get; set; } = "";
    public bool IsActive { get; set; }
    public string CreatedAt { get; set; } = "";
    public string LastLoginAt { get; set; } = "";
    public string SecurityStamp { get; set; } = "";
}

public sealed class WorkspaceUserSummary
{
    public int Id { get; set; }
    public string UserName { get; set; } = "";
    public string Role { get; set; } = "";
    public bool IsActive { get; set; }
    public string CreatedAt { get; set; } = "";
    public string LastLoginAt { get; set; } = "";
    public string RoleText => Role == "Administrator" ? "Администратор" : "Преподаватель";
}

public sealed class WorkspaceAuditEntry
{
    public long Id { get; set; }
    public string UserName { get; set; } = "";
    public string Role { get; set; } = "";
    public string ActionKey { get; set; } = "";
    public string EntityType { get; set; } = "";
    public string EntityId { get; set; } = "";
    public string Details { get; set; } = "";
    public string RemoteIp { get; set; } = "";
    public string CreatedAt { get; set; } = "";
}