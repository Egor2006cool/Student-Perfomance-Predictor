using System.Globalization;
using Microsoft.Data.Sqlite;

namespace StudentPerformance.Web.Data;

/// <summary>
/// Data access and non-destructive schema initialization for the teacher workspace.
/// Uses the same SQLite file as the desktop ML application.
/// Existing Workspace data is preserved; only missing tables and indexes are created.
/// </summary>
public sealed class WorkspaceDb
{
    private readonly string _connectionString;
    private readonly string _databasePath;
    private readonly ILogger<WorkspaceDb> _logger;

    public WorkspaceDb(IConfiguration configuration, ILogger<WorkspaceDb> logger)
    {
        _logger = logger;
        var configured = configuration.GetConnectionString("Workspace");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var parsed = new SqliteConnectionStringBuilder(configured);
            _databasePath = parsed.DataSource;
            parsed.Mode = SqliteOpenMode.ReadWriteCreate;
            parsed.ForeignKeys = true;
            parsed.DefaultTimeout = 10;
            _connectionString = parsed.ToString();
        }
        else
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            _databasePath = Path.Combine(appData, "StudentPerformancePredictor", "students.db");

            var builder = new SqliteConnectionStringBuilder
            {
                DataSource = _databasePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Cache = SqliteCacheMode.Shared,
                ForeignKeys = true,
                DefaultTimeout = 10
            };
            _connectionString = builder.ToString();
        }

        if (!string.IsNullOrWhiteSpace(_databasePath)
            && _databasePath != ":memory:"
            && !_databasePath.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(_databasePath));
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }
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

    /// <summary>
    /// Creates missing Workspace tables without deleting or resetting existing data.
    /// </summary>
    private void EnsureSchema()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = @"

CREATE TABLE IF NOT EXISTS WorkspaceGroups (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Code TEXT NOT NULL COLLATE NOCASE UNIQUE,
    Name TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    IsArchived INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS WorkspaceAcademicYears (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL COLLATE NOCASE UNIQUE,
    StartDate TEXT NOT NULL,
    EndDate TEXT NOT NULL,
    CreatedAt TEXT NOT NULL
);
CREATE TABLE IF NOT EXISTS WorkspaceStudyPeriods (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    AcademicYearId INTEGER NOT NULL,
    Name TEXT NOT NULL,
    StartDate TEXT NOT NULL,
    EndDate TEXT NOT NULL,
    IsClosed INTEGER NOT NULL DEFAULT 0,
    CreatedAt TEXT NOT NULL,
    FOREIGN KEY(AcademicYearId) REFERENCES WorkspaceAcademicYears(Id) ON DELETE RESTRICT,
    UNIQUE(AcademicYearId, Name)
);
CREATE TABLE IF NOT EXISTS WorkspaceStudents (
    Id TEXT PRIMARY KEY,
    FullName TEXT NOT NULL COLLATE NOCASE,
    CreatedAt TEXT NOT NULL,
    IsArchived INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS WorkspaceGroupMemberships (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    StudentId TEXT NOT NULL,
    GroupId INTEGER NOT NULL,
    StudyPeriodId INTEGER NOT NULL,
    CreatedAt TEXT NOT NULL,
    FOREIGN KEY(StudentId) REFERENCES WorkspaceStudents(Id) ON DELETE RESTRICT,
    FOREIGN KEY(GroupId) REFERENCES WorkspaceGroups(Id) ON DELETE RESTRICT,
    FOREIGN KEY(StudyPeriodId) REFERENCES WorkspaceStudyPeriods(Id) ON DELETE RESTRICT,
    UNIQUE(StudentId, StudyPeriodId)
);
CREATE TABLE IF NOT EXISTS WorkspaceDisciplines (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    Name TEXT NOT NULL COLLATE NOCASE UNIQUE,
    Description TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    IsArchived INTEGER NOT NULL DEFAULT 0
);
CREATE TABLE IF NOT EXISTS WorkspaceCategories (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    DisciplineId INTEGER NOT NULL,
    Name TEXT NOT NULL COLLATE NOCASE,
    CreatedAt TEXT NOT NULL,
    IsArchived INTEGER NOT NULL DEFAULT 0,
    FOREIGN KEY(DisciplineId) REFERENCES WorkspaceDisciplines(Id) ON DELETE RESTRICT,
    UNIQUE(DisciplineId, Name)
);
CREATE TABLE IF NOT EXISTS WorkspaceTaskTemplates (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    DisciplineId INTEGER NOT NULL,
    CategoryId INTEGER NULL,
    Title TEXT NOT NULL,
    Description TEXT NOT NULL DEFAULT '',
    DefaultImportance INTEGER NOT NULL DEFAULT 50,
    CreatedAt TEXT NOT NULL,
    IsArchived INTEGER NOT NULL DEFAULT 0,
    FOREIGN KEY(DisciplineId) REFERENCES WorkspaceDisciplines(Id) ON DELETE RESTRICT,
    FOREIGN KEY(CategoryId) REFERENCES WorkspaceCategories(Id) ON DELETE RESTRICT,
    CHECK(DefaultImportance BETWEEN 1 AND 100)
);
CREATE TABLE IF NOT EXISTS WorkspaceJournals (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    DisciplineId INTEGER NOT NULL,
    GroupId INTEGER NOT NULL,
    StudyPeriodId INTEGER NOT NULL,
    SettingsMode INTEGER NOT NULL DEFAULT 0,
    CreatedAt TEXT NOT NULL,
    IsArchived INTEGER NOT NULL DEFAULT 0,
    FOREIGN KEY(DisciplineId) REFERENCES WorkspaceDisciplines(Id) ON DELETE RESTRICT,
    FOREIGN KEY(GroupId) REFERENCES WorkspaceGroups(Id) ON DELETE RESTRICT,
    FOREIGN KEY(StudyPeriodId) REFERENCES WorkspaceStudyPeriods(Id) ON DELETE RESTRICT,
    UNIQUE(DisciplineId, GroupId, StudyPeriodId)
);
CREATE INDEX IF NOT EXISTS IX_WorkspaceMemberships_GroupPeriod ON WorkspaceGroupMemberships(GroupId, StudyPeriodId);
CREATE INDEX IF NOT EXISTS IX_WorkspaceTaskTemplates_Discipline ON WorkspaceTaskTemplates(DisciplineId, CategoryId);
CREATE INDEX IF NOT EXISTS IX_WorkspaceJournals_Period ON WorkspaceJournals(StudyPeriodId);

CREATE TABLE IF NOT EXISTS WorkspaceSharedCategoryWeights (
    DisciplineId INTEGER NOT NULL,
    StudyPeriodId INTEGER NOT NULL,
    CategoryId INTEGER NOT NULL,
    WeightPercent INTEGER NOT NULL CHECK(WeightPercent BETWEEN 0 AND 100),
    UpdatedAt TEXT NOT NULL,
    PRIMARY KEY(DisciplineId, StudyPeriodId, CategoryId),
    FOREIGN KEY(DisciplineId) REFERENCES WorkspaceDisciplines(Id) ON DELETE RESTRICT,
    FOREIGN KEY(StudyPeriodId) REFERENCES WorkspaceStudyPeriods(Id) ON DELETE RESTRICT,
    FOREIGN KEY(CategoryId) REFERENCES WorkspaceCategories(Id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS WorkspaceJournalCategoryWeights (
    JournalId INTEGER NOT NULL,
    CategoryId INTEGER NOT NULL,
    WeightPercent INTEGER NOT NULL CHECK(WeightPercent BETWEEN 0 AND 100),
    UpdatedAt TEXT NOT NULL,
    PRIMARY KEY(JournalId, CategoryId),
    FOREIGN KEY(JournalId) REFERENCES WorkspaceJournals(Id) ON DELETE CASCADE,
    FOREIGN KEY(CategoryId) REFERENCES WorkspaceCategories(Id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS WorkspaceAssignedTasks (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    BatchId TEXT NOT NULL,
    JournalId INTEGER NOT NULL,
    StudentId TEXT NOT NULL,
    TemplateId INTEGER NULL,
    CategoryId INTEGER NOT NULL,
    TitleSnapshot TEXT NOT NULL,
    DescriptionSnapshot TEXT NOT NULL DEFAULT '',
    Importance INTEGER NOT NULL CHECK(Importance BETWEEN 1 AND 100),
    DueDate TEXT NULL,
    CreatedAt TEXT NOT NULL,
    SelectedAttemptId INTEGER NULL,
    FOREIGN KEY(JournalId) REFERENCES WorkspaceJournals(Id) ON DELETE CASCADE,
    FOREIGN KEY(StudentId) REFERENCES WorkspaceStudents(Id) ON DELETE RESTRICT,
    FOREIGN KEY(TemplateId) REFERENCES WorkspaceTaskTemplates(Id) ON DELETE SET NULL,
    FOREIGN KEY(CategoryId) REFERENCES WorkspaceCategories(Id) ON DELETE RESTRICT
);
CREATE TABLE IF NOT EXISTS WorkspaceTaskAttempts (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    AssignedTaskId INTEGER NOT NULL,
    AttemptNumber INTEGER NOT NULL,
    SubmittedAt TEXT NOT NULL,
    Grade INTEGER NULL CHECK(Grade IS NULL OR Grade BETWEEN 0 AND 10),
    Feedback TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    UNIQUE(AssignedTaskId, AttemptNumber),
    FOREIGN KEY(AssignedTaskId) REFERENCES WorkspaceAssignedTasks(Id) ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS IX_WorkspaceAssignedTasks_JournalStudent ON WorkspaceAssignedTasks(JournalId, StudentId);
CREATE INDEX IF NOT EXISTS IX_WorkspaceTaskAttempts_Assignment ON WorkspaceTaskAttempts(AssignedTaskId, AttemptNumber);

CREATE TABLE IF NOT EXISTS WorkspaceJournalSessions (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    JournalId INTEGER NOT NULL,
    SessionDate TEXT NOT NULL,
    SessionType TEXT NOT NULL,
    Topic TEXT NOT NULL DEFAULT '',
    CreatedAt TEXT NOT NULL,
    FOREIGN KEY(JournalId) REFERENCES WorkspaceJournals(Id) ON DELETE CASCADE
);
CREATE INDEX IF NOT EXISTS IX_WorkspaceJournalSessions_JournalDate
    ON WorkspaceJournalSessions(JournalId, SessionDate DESC, Id DESC);

CREATE TABLE IF NOT EXISTS WorkspaceAttendanceRecords (
    SessionId INTEGER NOT NULL,
    StudentId TEXT NOT NULL,
    Status TEXT NOT NULL DEFAULT '' CHECK(Status IN ('', 'present', 'absent', 'late', 'excused')),
    UpdatedAt TEXT NOT NULL,
    PRIMARY KEY(SessionId, StudentId),
    FOREIGN KEY(SessionId) REFERENCES WorkspaceJournalSessions(Id) ON DELETE CASCADE,
    FOREIGN KEY(StudentId) REFERENCES WorkspaceStudents(Id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS IX_WorkspaceAttendanceRecords_Student
    ON WorkspaceAttendanceRecords(StudentId, SessionId);

CREATE TABLE IF NOT EXISTS WorkspaceStudentFinalGrades (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    StudentId TEXT NOT NULL,
    DisciplineId INTEGER NOT NULL,
    StudyPeriodId INTEGER NOT NULL,
    FinalGrade REAL NOT NULL CHECK(FinalGrade >= 0 AND FinalGrade <= 10),
    SourceType TEXT NOT NULL CHECK(SourceType IN ('journal', 'transcript', 'import', 'teacher', 'other')),
    SourceDetails TEXT NOT NULL DEFAULT '',
    RecordedAt TEXT NOT NULL,
    UNIQUE(StudentId, DisciplineId, StudyPeriodId),
    FOREIGN KEY(StudentId) REFERENCES WorkspaceStudents(Id) ON DELETE RESTRICT,
    FOREIGN KEY(DisciplineId) REFERENCES WorkspaceDisciplines(Id) ON DELETE RESTRICT,
    FOREIGN KEY(StudyPeriodId) REFERENCES WorkspaceStudyPeriods(Id) ON DELETE RESTRICT
);
CREATE INDEX IF NOT EXISTS IX_WorkspaceStudentFinalGrades_DisciplinePeriod
    ON WorkspaceStudentFinalGrades(DisciplineId, StudyPeriodId, StudentId);

CREATE TABLE IF NOT EXISTS WorkspaceForecastSnapshots (
    Id INTEGER PRIMARY KEY AUTOINCREMENT,
    SnapshotBatchId TEXT NOT NULL,
    JournalId INTEGER NOT NULL,
    StudentId TEXT NOT NULL,
    CreatedAt TEXT NOT NULL,
    AttendanceRate REAL NOT NULL,
    CurrentAverageGrade REAL NOT NULL,
    AssignmentCompletionRate REAL NOT NULL,
    OnTimeCompletionRate REAL NOT NULL,
    PreviousFinalGrade REAL NULL,
    ExpertFormulaPrediction REAL NOT NULL,
    SdcaPrediction REAL NOT NULL,
    FastForestPrediction REAL NOT NULL,
    FOREIGN KEY(JournalId) REFERENCES WorkspaceJournals(Id) ON DELETE RESTRICT,
    FOREIGN KEY(StudentId) REFERENCES WorkspaceStudents(Id) ON DELETE RESTRICT,
    UNIQUE(SnapshotBatchId, StudentId)
);
CREATE INDEX IF NOT EXISTS IX_WorkspaceForecastSnapshots_Journal
    ON WorkspaceForecastSnapshots(JournalId, CreatedAt DESC);
CREATE INDEX IF NOT EXISTS IX_WorkspaceForecastSnapshots_Student
    ON WorkspaceForecastSnapshots(StudentId, Id DESC);
";
        command.ExecuteNonQuery();
        transaction.Commit();
    }

    public DatabaseStatus GetDatabaseStatus()
    {
        var status = new DatabaseStatus
        {
            Exists = File.Exists(_databasePath),
            DisplayPath = _databasePath
        };

        if (!status.Exists)
        {
            status.Message = "Файл базы данных не найден. Учебная структура будет создана автоматически при следующем запуске.";
            return status;
        }

        try
        {
            using var connection = Open();
            using var command = connection.CreateCommand();
            command.CommandText = @"
SELECT COUNT(*)
FROM sqlite_master
WHERE type = 'table'
  AND name IN (
    'WorkspaceGroups', 'WorkspaceAcademicYears', 'WorkspaceStudyPeriods',
    'WorkspaceStudents', 'WorkspaceGroupMemberships', 'WorkspaceDisciplines',
    'WorkspaceCategories', 'WorkspaceTaskTemplates', 'WorkspaceJournals',
    'WorkspaceSharedCategoryWeights', 'WorkspaceJournalCategoryWeights',
    'WorkspaceAssignedTasks', 'WorkspaceTaskAttempts',
    'WorkspaceJournalSessions', 'WorkspaceAttendanceRecords',
    'WorkspaceStudentFinalGrades', 'WorkspaceForecastSnapshots'
  );";
            var found = Convert.ToInt32(command.ExecuteScalar());
            status.Ready = found == 17;
            status.Message = status.Ready
                ? "Подключена существующая учебная база данных."
                : "В учебной базе отсутствует часть необходимых таблиц.";
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unable to read workspace database status for {DatabasePath}.", _databasePath);
            status.Message = "Не удалось проверить доступность базы данных. Подробности записаны в журнал приложения.";
        }

        return status;
    }

    public DashboardSummary GetDashboard()
    {
        var result = new DashboardSummary { Database = GetDatabaseStatus() };
        if (!result.Database.Ready) return result;

        using var connection = Open();
        result.Groups = Count(connection, "SELECT COUNT(*) FROM WorkspaceGroups WHERE IsArchived = 0;");
        result.Students = Count(connection, "SELECT COUNT(*) FROM WorkspaceStudents WHERE IsArchived = 0;");
        result.Disciplines = Count(connection, "SELECT COUNT(*) FROM WorkspaceDisciplines WHERE IsArchived = 0;");
        result.Journals = Count(connection, "SELECT COUNT(*) FROM WorkspaceJournals WHERE IsArchived = 0;");
        result.StudyPeriods = Count(connection, "SELECT COUNT(*) FROM WorkspaceStudyPeriods;");
        result.Categories = Count(connection, "SELECT COUNT(*) FROM WorkspaceCategories WHERE IsArchived = 0;");
        result.TaskTemplates = Count(connection, "SELECT COUNT(*) FROM WorkspaceTaskTemplates WHERE IsArchived = 0;");
        return result;
    }

    private static int Count(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return Convert.ToInt32(command.ExecuteScalar());
    }

    public List<GroupRow> GetGroups()
    {
        var rows = new List<GroupRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT g.Id, g.Code, g.Name, COUNT(DISTINCT s.Id)
FROM WorkspaceGroups g
LEFT JOIN WorkspaceGroupMemberships m ON m.GroupId = g.Id
LEFT JOIN WorkspaceStudents s ON s.Id = m.StudentId AND s.IsArchived = 0
WHERE g.IsArchived = 0
GROUP BY g.Id, g.Code, g.Name
ORDER BY g.Code;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new GroupRow
            {
                Id = reader.GetInt32(0),
                Code = reader.GetString(1),
                Name = reader.GetString(2),
                StudentCount = reader.GetInt32(3)
            });
        }
        return rows;
    }

    public List<MembershipRow> GetMemberships(int groupId)
    {
        var rows = new List<MembershipRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT s.Id, m.GroupId, s.FullName, p.Name || ' · ' || y.Name, m.CreatedAt
FROM WorkspaceGroupMemberships m
JOIN WorkspaceStudents s ON s.Id = m.StudentId
JOIN WorkspaceStudyPeriods p ON p.Id = m.StudyPeriodId
JOIN WorkspaceAcademicYears y ON y.Id = p.AcademicYearId
WHERE m.GroupId = @groupId
ORDER BY p.StartDate DESC, s.FullName;";
        command.Parameters.AddWithValue("@groupId", groupId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new MembershipRow
            {
                StudentId = reader.GetString(0),
                GroupId = reader.GetInt32(1),
                FullName = reader.GetString(2),
                PeriodName = reader.GetString(3),
                CreatedAt = reader.GetString(4)
            });
        }
        return rows;
    }

    public List<YearRow> GetYears()
    {
        var rows = new List<YearRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Name, StartDate, EndDate FROM WorkspaceAcademicYears ORDER BY StartDate DESC;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new YearRow
            {
                Id = reader.GetInt32(0),
                Name = reader.GetString(1),
                StartDate = reader.GetString(2),
                EndDate = reader.GetString(3)
            });
        }
        return rows;
    }

    public List<PeriodRow> GetPeriods()
    {
        var rows = new List<PeriodRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT p.Id, p.AcademicYearId, y.Name, p.Name, p.StartDate, p.EndDate, p.IsClosed
FROM WorkspaceStudyPeriods p
JOIN WorkspaceAcademicYears y ON y.Id = p.AcademicYearId
ORDER BY p.StartDate DESC;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new PeriodRow
            {
                Id = reader.GetInt32(0),
                AcademicYearId = reader.GetInt32(1),
                YearName = reader.GetString(2),
                Name = reader.GetString(3),
                StartDate = reader.GetString(4),
                EndDate = reader.GetString(5),
                IsClosed = reader.GetInt32(6) == 1
            });
        }
        return rows;
    }

    public List<LookupRow> GetActiveGroups()
    {
        var rows = new List<LookupRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Code || CASE WHEN Name = '' THEN '' ELSE ' — ' || Name END FROM WorkspaceGroups WHERE IsArchived = 0 ORDER BY Code;";
        using var reader = command.ExecuteReader();
        while (reader.Read()) rows.Add(new LookupRow { Id = reader.GetInt32(0), Name = reader.GetString(1) });
        return rows;
    }

    public List<LookupRow> GetActivePeriods()
    {
        var rows = new List<LookupRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT p.Id, p.Name || ' · ' || y.Name FROM WorkspaceStudyPeriods p JOIN WorkspaceAcademicYears y ON y.Id = p.AcademicYearId WHERE p.IsClosed = 0 ORDER BY p.StartDate DESC;";
        using var reader = command.ExecuteReader();
        while (reader.Read()) rows.Add(new LookupRow { Id = reader.GetInt32(0), Name = reader.GetString(1) });
        return rows;
    }

    public List<DisciplineRow> GetDisciplines()
    {
        var rows = new List<DisciplineRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, Name, Description FROM WorkspaceDisciplines WHERE IsArchived = 0 ORDER BY Name;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new DisciplineRow
            {
                Id = reader.GetInt32(0),
                Name = reader.GetString(1),
                Description = reader.GetString(2)
            });
        }
        return rows;
    }

    public List<CategoryRow> GetCategories(int disciplineId)
    {
        var rows = new List<CategoryRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT Id, DisciplineId, Name FROM WorkspaceCategories WHERE DisciplineId = @discipline AND IsArchived = 0 ORDER BY Name;";
        command.Parameters.AddWithValue("@discipline", disciplineId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new CategoryRow
            {
                Id = reader.GetInt32(0),
                DisciplineId = reader.GetInt32(1),
                Name = reader.GetString(2)
            });
        }
        return rows;
    }

    public List<TaskTemplateRow> GetTaskTemplates(int disciplineId)
    {
        var rows = new List<TaskTemplateRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT t.Id, t.DisciplineId, IFNULL(t.CategoryId, 0), IFNULL(c.Name, 'Без категории'),
       t.Title, t.Description, t.DefaultImportance
FROM WorkspaceTaskTemplates t
LEFT JOIN WorkspaceCategories c ON c.Id = t.CategoryId
WHERE t.DisciplineId = @discipline AND t.IsArchived = 0
ORDER BY c.Name, t.Title;";
        command.Parameters.AddWithValue("@discipline", disciplineId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new TaskTemplateRow
            {
                Id = reader.GetInt32(0),
                DisciplineId = reader.GetInt32(1),
                CategoryId = reader.GetInt32(2),
                CategoryName = reader.GetString(3),
                Title = reader.GetString(4),
                Description = reader.GetString(5),
                Importance = reader.GetInt32(6)
            });
        }
        return rows;
    }

    public List<JournalRow> GetJournals()
    {
        var rows = new List<JournalRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT j.Id, d.Name, g.Code, p.Name || ' · ' || y.Name,
       COUNT(DISTINCT s.Id),
       CASE WHEN j.SettingsMode = 1 THEN 'Независимые' ELSE 'Общие' END
FROM WorkspaceJournals j
JOIN WorkspaceDisciplines d ON d.Id = j.DisciplineId
JOIN WorkspaceGroups g ON g.Id = j.GroupId
JOIN WorkspaceStudyPeriods p ON p.Id = j.StudyPeriodId
JOIN WorkspaceAcademicYears y ON y.Id = p.AcademicYearId
LEFT JOIN WorkspaceGroupMemberships m ON m.GroupId = j.GroupId AND m.StudyPeriodId = j.StudyPeriodId
LEFT JOIN WorkspaceStudents s ON s.Id = m.StudentId AND s.IsArchived = 0
WHERE j.IsArchived = 0
GROUP BY j.Id, d.Name, g.Code, p.Name, y.Name, j.SettingsMode
ORDER BY y.Name DESC, p.StartDate DESC, d.Name, g.Code;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new JournalRow
            {
                Id = reader.GetInt32(0),
                DisciplineName = reader.GetString(1),
                GroupCode = reader.GetString(2),
                PeriodName = reader.GetString(3),
                StudentCount = reader.GetInt32(4),
                SettingsMode = reader.GetString(5)
            });
        }
        return rows;
    }

    public int CreateJournal(int disciplineId, int groupId, int studyPeriodId, bool independentSettings)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        using (var context = connection.CreateCommand())
        {
            context.Transaction = transaction;
            context.CommandText = @"
SELECT COUNT(*)
FROM WorkspaceDisciplines d
JOIN WorkspaceGroups g ON g.Id = @group
JOIN WorkspaceStudyPeriods p ON p.Id = @period
WHERE d.Id = @discipline
  AND d.IsArchived = 0
  AND g.IsArchived = 0
  AND p.IsClosed = 0;";
            context.Parameters.AddWithValue("@discipline", disciplineId);
            context.Parameters.AddWithValue("@group", groupId);
            context.Parameters.AddWithValue("@period", studyPeriodId);

            if (Convert.ToInt32(context.ExecuteScalar()) != 1)
                throw new InvalidOperationException("Выберите действующую дисциплину, группу и открытый учебный период.");
        }

        using (var existing = connection.CreateCommand())
        {
            existing.Transaction = transaction;
            existing.CommandText = @"
SELECT Id, IsArchived
FROM WorkspaceJournals
WHERE DisciplineId = @discipline
  AND GroupId = @group
  AND StudyPeriodId = @period
LIMIT 1;";
            existing.Parameters.AddWithValue("@discipline", disciplineId);
            existing.Parameters.AddWithValue("@group", groupId);
            existing.Parameters.AddWithValue("@period", studyPeriodId);

            using var reader = existing.ExecuteReader();
            if (reader.Read())
            {
                int existingId = reader.GetInt32(0);
                bool isArchived = reader.GetInt32(1) == 1;
                reader.Close();

                if (!isArchived)
                    throw new InvalidOperationException("Для этой дисциплины, группы и периода учебный журнал уже существует.");

                using var restore = connection.CreateCommand();
                restore.Transaction = transaction;
                restore.CommandText = @"
UPDATE WorkspaceJournals
SET IsArchived = 0, SettingsMode = @settingsMode
WHERE Id = @id AND IsArchived = 1;";
                restore.Parameters.AddWithValue("@settingsMode", independentSettings ? 1 : 0);
                restore.Parameters.AddWithValue("@id", existingId);
                restore.ExecuteNonQuery();

                transaction.Commit();
                return existingId;
            }
        }

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = @"
INSERT INTO WorkspaceJournals(DisciplineId, GroupId, StudyPeriodId, SettingsMode, CreatedAt)
VALUES(@discipline, @group, @period, @settingsMode, @createdAt);";
            insert.Parameters.AddWithValue("@discipline", disciplineId);
            insert.Parameters.AddWithValue("@group", groupId);
            insert.Parameters.AddWithValue("@period", studyPeriodId);
            insert.Parameters.AddWithValue("@settingsMode", independentSettings ? 1 : 0);
            insert.Parameters.AddWithValue("@createdAt", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            insert.ExecuteNonQuery();
        }

        using var identity = connection.CreateCommand();
        identity.Transaction = transaction;
        identity.CommandText = "SELECT last_insert_rowid();";
        int journalId = Convert.ToInt32(identity.ExecuteScalar());

        transaction.Commit();
        return journalId;
    }

    public void CreateGroup(string code, string name)
    {
        string normalizedCode = (code ?? string.Empty).Trim();
        string normalizedName = (name ?? string.Empty).Trim();
        if (normalizedCode.Length is < 1 or > 50)
            throw new InvalidOperationException("Код группы должен содержать от 1 до 50 символов.");
        if (normalizedName.Length > 150)
            throw new InvalidOperationException("Название группы не должно превышать 150 символов.");

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO WorkspaceGroups(Code, Name, CreatedAt) VALUES(@code, @name, @created);";
        command.Parameters.AddWithValue("@code", normalizedCode);
        command.Parameters.AddWithValue("@name", normalizedName);
        command.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        command.ExecuteNonQuery();
    }

    public void AddStudentToGroup(string fullName, int groupId, int periodId, bool reuseExisting)
    {
        string normalizedName = (fullName ?? string.Empty).Trim();
        if (normalizedName.Length is < 2 or > 150)
            throw new InvalidOperationException("ФИО студента должно содержать от 2 до 150 символов.");

        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        using (var context = connection.CreateCommand())
        {
            context.Transaction = transaction;
            context.CommandText = @"
SELECT COUNT(*)
FROM WorkspaceGroups g
JOIN WorkspaceStudyPeriods p ON p.Id = @period
WHERE g.Id = @group AND g.IsArchived = 0 AND p.IsClosed = 0;";
            context.Parameters.AddWithValue("@group", groupId);
            context.Parameters.AddWithValue("@period", periodId);
            if (Convert.ToInt32(context.ExecuteScalar()) != 1)
                throw new InvalidOperationException("Выбранная группа или учебный период недоступны для зачисления.");
        }

        string? studentId = null;
        if (reuseExisting)
        {
            var matches = new List<string>();
            using var find = connection.CreateCommand();
            find.Transaction = transaction;
            find.CommandText = @"
SELECT Id
FROM WorkspaceStudents
WHERE FullName = @name COLLATE NOCASE AND IsArchived = 0
ORDER BY CreatedAt, Id
LIMIT 2;";
            find.Parameters.AddWithValue("@name", normalizedName);
            using (var reader = find.ExecuteReader())
            {
                while (reader.Read())
                    matches.Add(reader.GetString(0));
            }

            if (matches.Count > 1)
                throw new InvalidOperationException("Найдено несколько активных карточек с таким ФИО. Чтобы не связать записи разных студентов, выберите карточку однозначно или создайте новую.");
            if (matches.Count == 1)
                studentId = matches[0];
        }

        if (string.IsNullOrWhiteSpace(studentId))
        {
            studentId = Guid.NewGuid().ToString("D");
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO WorkspaceStudents(Id, FullName, CreatedAt) VALUES(@id, @name, @created);";
            insert.Parameters.AddWithValue("@id", studentId);
            insert.Parameters.AddWithValue("@name", normalizedName);
            insert.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            insert.ExecuteNonQuery();
        }

        using var existing = connection.CreateCommand();
        existing.Transaction = transaction;
        existing.CommandText = "SELECT GroupId FROM WorkspaceGroupMemberships WHERE StudentId = @student AND StudyPeriodId = @period;";
        existing.Parameters.AddWithValue("@student", studentId);
        existing.Parameters.AddWithValue("@period", periodId);
        var previousGroup = existing.ExecuteScalar();

        if (previousGroup is not null && previousGroup != DBNull.Value)
        {
            int oldGroupId = Convert.ToInt32(previousGroup);
            if (oldGroupId == groupId)
                throw new InvalidOperationException("Этот студент уже состоит в выбранной группе за указанный учебный период.");

            using (var existingHistory = connection.CreateCommand())
            {
                existingHistory.Transaction = transaction;
                existingHistory.CommandText = @"
SELECT
    EXISTS (
        SELECT 1
        FROM WorkspaceAssignedTasks a
        JOIN WorkspaceJournals j ON j.Id = a.JournalId
        WHERE a.StudentId = @student
          AND j.GroupId = @oldGroup
          AND j.StudyPeriodId = @period
    )
    OR EXISTS (
        SELECT 1
        FROM WorkspaceJournalSessions s
        JOIN WorkspaceJournals j ON j.Id = s.JournalId
        JOIN WorkspaceAttendanceRecords r ON r.SessionId = s.Id
        WHERE r.StudentId = @student
          AND j.GroupId = @oldGroup
          AND j.StudyPeriodId = @period
    )
    OR EXISTS (
        SELECT 1
        FROM WorkspaceForecastSnapshots f
        JOIN WorkspaceJournals j ON j.Id = f.JournalId
        WHERE f.StudentId = @student
          AND j.GroupId = @oldGroup
          AND j.StudyPeriodId = @period
    );";
                existingHistory.Parameters.AddWithValue("@student", studentId);
                existingHistory.Parameters.AddWithValue("@oldGroup", oldGroupId);
                existingHistory.Parameters.AddWithValue("@period", periodId);
                if (Convert.ToInt32(existingHistory.ExecuteScalar()) == 1)
                    throw new InvalidOperationException("Нельзя перенести студента: в прежней группе уже есть его задания, посещаемость или сохранённые прогнозы. Это защитит историю от потери связи с группой.");
            }

            using var move = connection.CreateCommand();
            move.Transaction = transaction;
            move.CommandText = "UPDATE WorkspaceGroupMemberships SET GroupId = @group, CreatedAt = @created WHERE StudentId = @student AND StudyPeriodId = @period;";
            move.Parameters.AddWithValue("@group", groupId);
            move.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            move.Parameters.AddWithValue("@student", studentId);
            move.Parameters.AddWithValue("@period", periodId);
            move.ExecuteNonQuery();
        }
        else
        {
            using var membership = connection.CreateCommand();
            membership.Transaction = transaction;
            membership.CommandText = "INSERT INTO WorkspaceGroupMemberships(StudentId, GroupId, StudyPeriodId, CreatedAt) VALUES(@student, @group, @period, @created);";
            membership.Parameters.AddWithValue("@student", studentId);
            membership.Parameters.AddWithValue("@group", groupId);
            membership.Parameters.AddWithValue("@period", periodId);
            membership.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            membership.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void CreateAcademicYear(string name, DateTime start, DateTime end)
    {
        string normalizedName = (name ?? string.Empty).Trim();
        if (normalizedName.Length is < 1 or > 100)
            throw new InvalidOperationException("Название учебного года должно содержать от 1 до 100 символов.");
        if (start.Date > end.Date)
            throw new InvalidOperationException("Дата окончания учебного года должна быть не раньше даты начала.");

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
INSERT INTO WorkspaceAcademicYears(Name, StartDate, EndDate, CreatedAt)
VALUES(@name, @start, @end, @created);";
        command.Parameters.AddWithValue("@name", normalizedName);
        command.Parameters.AddWithValue("@start", start.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("@end", end.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        command.ExecuteNonQuery();
    }

    public void CreateStudyPeriod(int yearId, string name, DateTime start, DateTime end)
    {
        string normalizedName = (name ?? string.Empty).Trim();
        if (normalizedName.Length is < 1 or > 100)
            throw new InvalidOperationException("Название учебного периода должно содержать от 1 до 100 символов.");
        if (start.Date > end.Date)
            throw new InvalidOperationException("Дата окончания учебного периода должна быть не раньше даты начала.");

        string startText = start.ToString("yyyy-MM-dd");
        string endText = end.ToString("yyyy-MM-dd");

        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        string yearStart;
        string yearEnd;
        using (var year = connection.CreateCommand())
        {
            year.Transaction = transaction;
            year.CommandText = "SELECT StartDate, EndDate FROM WorkspaceAcademicYears WHERE Id = @year;";
            year.Parameters.AddWithValue("@year", yearId);
            using var reader = year.ExecuteReader();
            if (!reader.Read())
                throw new InvalidOperationException("Выбранный учебный год не найден.");
            yearStart = reader.GetString(0);
            yearEnd = reader.GetString(1);
        }

        if (string.CompareOrdinal(startText, yearStart) < 0
            || string.CompareOrdinal(endText, yearEnd) > 0)
            throw new InvalidOperationException("Даты учебного периода должны полностью находиться внутри выбранного учебного года.");

        using (var overlap = connection.CreateCommand())
        {
            overlap.Transaction = transaction;
            overlap.CommandText = @"
SELECT Name
FROM WorkspaceStudyPeriods
WHERE AcademicYearId = @year
  AND NOT (@end < StartDate OR @start > EndDate)
LIMIT 1;";
            overlap.Parameters.AddWithValue("@year", yearId);
            overlap.Parameters.AddWithValue("@start", startText);
            overlap.Parameters.AddWithValue("@end", endText);
            var conflictingName = Convert.ToString(overlap.ExecuteScalar());
            if (!string.IsNullOrWhiteSpace(conflictingName))
                throw new InvalidOperationException($"Новый период пересекается с существующим периодом «{conflictingName}». Выберите даты без пересечения.");
        }

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = @"
INSERT INTO WorkspaceStudyPeriods(AcademicYearId, Name, StartDate, EndDate, CreatedAt)
VALUES(@year, @name, @start, @end, @created);";
            insert.Parameters.AddWithValue("@year", yearId);
            insert.Parameters.AddWithValue("@name", normalizedName);
            insert.Parameters.AddWithValue("@start", startText);
            insert.Parameters.AddWithValue("@end", endText);
            insert.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void CreateDiscipline(string name, string description)
    {
        string normalizedName = (name ?? string.Empty).Trim();
        string normalizedDescription = (description ?? string.Empty).Trim();
        if (normalizedName.Length is < 1 or > 150)
            throw new InvalidOperationException("Название дисциплины должно содержать от 1 до 150 символов.");
        if (normalizedDescription.Length > 2000)
            throw new InvalidOperationException("Описание дисциплины не должно превышать 2000 символов.");

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO WorkspaceDisciplines(Name, Description, CreatedAt) VALUES(@name, @description, @created);";
        command.Parameters.AddWithValue("@name", normalizedName);
        command.Parameters.AddWithValue("@description", normalizedDescription);
        command.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        command.ExecuteNonQuery();
    }

    public void CreateCategory(int disciplineId, string name)
    {
        string normalizedName = (name ?? string.Empty).Trim();
        if (normalizedName.Length is < 1 or > 100)
            throw new InvalidOperationException("Название категории должно содержать от 1 до 100 символов.");

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
INSERT INTO WorkspaceCategories(DisciplineId, Name, CreatedAt)
SELECT @discipline, @name, @created
WHERE EXISTS (
    SELECT 1 FROM WorkspaceDisciplines
    WHERE Id = @discipline AND IsArchived = 0
);";
        command.Parameters.AddWithValue("@discipline", disciplineId);
        command.Parameters.AddWithValue("@name", normalizedName);
        command.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Дисциплина не найдена или архивирована.");
    }

    public void CreateTaskTemplate(int disciplineId, int categoryId, string title, string description, int importance)
    {
        string normalizedTitle = (title ?? string.Empty).Trim();
        string normalizedDescription = (description ?? string.Empty).Trim();
        if (normalizedTitle.Length is < 1 or > 200)
            throw new InvalidOperationException("Название шаблона должно содержать от 1 до 200 символов.");
        if (normalizedDescription.Length > 5000)
            throw new InvalidOperationException("Описание шаблона не должно превышать 5000 символов.");
        if (importance is < 1 or > 100)
            throw new ArgumentOutOfRangeException(nameof(importance), "Важность должна быть от 1 до 100.");

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
INSERT INTO WorkspaceTaskTemplates(DisciplineId, CategoryId, Title, Description, DefaultImportance, CreatedAt)
SELECT @discipline, @category, @title, @description, @importance, @created
WHERE EXISTS (
    SELECT 1
    FROM WorkspaceCategories c
    JOIN WorkspaceDisciplines d ON d.Id = c.DisciplineId
    WHERE c.Id = @category
      AND c.DisciplineId = @discipline
      AND c.IsArchived = 0
      AND d.IsArchived = 0
);";
        command.Parameters.AddWithValue("@discipline", disciplineId);
        command.Parameters.AddWithValue("@category", categoryId);
        command.Parameters.AddWithValue("@title", normalizedTitle);
        command.Parameters.AddWithValue("@description", normalizedDescription);
        command.Parameters.AddWithValue("@importance", importance);
        command.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Выбранная категория или дисциплина не найдена либо архивирована.");
    }

    public void UpdateTaskTemplate(int disciplineId, int templateId, int categoryId, string title, string description, int importance)
    {
        string normalizedTitle = (title ?? string.Empty).Trim();
        string normalizedDescription = (description ?? string.Empty).Trim();
        if (normalizedTitle.Length is < 1 or > 200)
            throw new InvalidOperationException("Название шаблона должно содержать от 1 до 200 символов.");
        if (normalizedDescription.Length > 5000)
            throw new InvalidOperationException("Описание шаблона не должно превышать 5000 символов.");
        if (importance is < 1 or > 100)
            throw new InvalidOperationException("Важность должна быть от 1 до 100.");

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
UPDATE WorkspaceTaskTemplates
SET CategoryId = @category,
    Title = @title,
    Description = @description,
    DefaultImportance = @importance
WHERE Id = @template
  AND DisciplineId = @discipline
  AND IsArchived = 0
  AND EXISTS (
      SELECT 1 FROM WorkspaceCategories
      WHERE Id = @category AND DisciplineId = @discipline AND IsArchived = 0
  );";
        command.Parameters.AddWithValue("@category", categoryId);
        command.Parameters.AddWithValue("@title", normalizedTitle);
        command.Parameters.AddWithValue("@description", normalizedDescription);
        command.Parameters.AddWithValue("@importance", importance);
        command.Parameters.AddWithValue("@template", templateId);
        command.Parameters.AddWithValue("@discipline", disciplineId);

        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Шаблон не найден, архивирован или выбранная категория не относится к этой дисциплине.");
    }


    // Journal workspace methods operate on the shared Workspace tables.
    public JournalDetailHeader? GetJournal(int journalId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT j.Id, j.DisciplineId, j.GroupId, j.StudyPeriodId,
       d.Name, g.Code, p.Name || ' · ' || y.Name,
       CASE WHEN j.SettingsMode = 1 THEN 'Независимые настройки' ELSE 'Общие настройки' END,
       j.SettingsMode,
       COUNT(DISTINCT s.Id)
FROM WorkspaceJournals j
JOIN WorkspaceDisciplines d ON d.Id = j.DisciplineId
JOIN WorkspaceGroups g ON g.Id = j.GroupId
JOIN WorkspaceStudyPeriods p ON p.Id = j.StudyPeriodId
JOIN WorkspaceAcademicYears y ON y.Id = p.AcademicYearId
LEFT JOIN WorkspaceGroupMemberships m
       ON m.GroupId = j.GroupId AND m.StudyPeriodId = j.StudyPeriodId
LEFT JOIN WorkspaceStudents s ON s.Id = m.StudentId AND s.IsArchived = 0
WHERE j.Id = @journal AND j.IsArchived = 0
GROUP BY j.Id, j.DisciplineId, j.GroupId, j.StudyPeriodId,
         d.Name, g.Code, p.Name, y.Name, j.SettingsMode;";
        command.Parameters.AddWithValue("@journal", journalId);
        using var reader = command.ExecuteReader();
        if (!reader.Read()) return null;

        return new JournalDetailHeader
        {
            Id = reader.GetInt32(0),
            DisciplineId = reader.GetInt32(1),
            GroupId = reader.GetInt32(2),
            StudyPeriodId = reader.GetInt32(3),
            DisciplineName = reader.GetString(4),
            GroupCode = reader.GetString(5),
            PeriodName = reader.GetString(6),
            SettingsModeText = reader.GetString(7),
            IsIndependentSettings = reader.GetInt32(8) == 1,
            StudentCount = reader.GetInt32(9)
        };
    }

    public List<JournalStudentRow> GetJournalStudents(int journalId)
    {
        var rows = new List<JournalStudentRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT s.Id, s.FullName
FROM WorkspaceJournals j
JOIN WorkspaceGroupMemberships m
  ON m.GroupId = j.GroupId AND m.StudyPeriodId = j.StudyPeriodId
JOIN WorkspaceStudents s ON s.Id = m.StudentId
WHERE j.Id = @journal AND j.IsArchived = 0 AND s.IsArchived = 0
ORDER BY s.FullName;";
        command.Parameters.AddWithValue("@journal", journalId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
            rows.Add(new JournalStudentRow { StudentId = reader.GetString(0), FullName = reader.GetString(1) });
        return rows;
    }

    public List<LookupRow> GetJournalCategories(int journalId)
    {
        var rows = new List<LookupRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT c.Id, c.Name
FROM WorkspaceJournals j
JOIN WorkspaceCategories c ON c.DisciplineId = j.DisciplineId
WHERE j.Id = @journal AND j.IsArchived = 0 AND c.IsArchived = 0
ORDER BY c.Name;";
        command.Parameters.AddWithValue("@journal", journalId);
        using var reader = command.ExecuteReader();
        while (reader.Read()) rows.Add(new LookupRow { Id = reader.GetInt32(0), Name = reader.GetString(1) });
        return rows;
    }

    public List<TaskTemplateRow> GetJournalTemplates(int journalId)
    {
        var rows = new List<TaskTemplateRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT t.Id, t.DisciplineId, IFNULL(t.CategoryId, 0), IFNULL(c.Name, 'Без категории'),
       t.Title, t.Description, t.DefaultImportance
FROM WorkspaceJournals j
JOIN WorkspaceTaskTemplates t ON t.DisciplineId = j.DisciplineId
LEFT JOIN WorkspaceCategories c ON c.Id = t.CategoryId
WHERE j.Id = @journal AND j.IsArchived = 0 AND t.IsArchived = 0
ORDER BY c.Name, t.Title;";
        command.Parameters.AddWithValue("@journal", journalId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new TaskTemplateRow
            {
                Id = reader.GetInt32(0),
                DisciplineId = reader.GetInt32(1),
                CategoryId = reader.GetInt32(2),
                CategoryName = reader.GetString(3),
                Title = reader.GetString(4),
                Description = reader.GetString(5),
                Importance = reader.GetInt32(6)
            });
        }
        return rows;
    }

    private static Dictionary<int, int> ReadWeights(
        SqliteConnection connection,
        string tableName,
        Action<SqliteCommand> addParameters)
    {
        var weights = new Dictionary<int, int>();
        using var command = connection.CreateCommand();

        // Identifiers cannot be SQL parameters. Select from a closed whitelist and
        // keep all user-supplied values in ordinary SQL parameters.
        command.CommandText = tableName switch
        {
            "WorkspaceJournalCategoryWeights" =>
                "SELECT CategoryId, WeightPercent FROM WorkspaceJournalCategoryWeights WHERE JournalId = @journal;",
            "WorkspaceSharedCategoryWeights" =>
                "SELECT CategoryId, WeightPercent FROM WorkspaceSharedCategoryWeights WHERE DisciplineId = @discipline AND StudyPeriodId = @period;",
            _ => throw new ArgumentOutOfRangeException(nameof(tableName), "Неизвестный источник весов категорий.")
        };

        addParameters(command);
        using var reader = command.ExecuteReader();
        while (reader.Read()) weights[reader.GetInt32(0)] = reader.GetInt32(1);
        return weights;
    }

    private static Dictionary<int, int> CreateEqualWeights(IReadOnlyList<LookupRow> categories)
    {
        var result = new Dictionary<int, int>();
        if (categories.Count == 0) return result;

        int baseWeight = 100 / categories.Count;
        int remainder = 100 % categories.Count;
        for (int i = 0; i < categories.Count; i++)
            result[categories[i].Id] = baseWeight + (i < remainder ? 1 : 0);

        return result;
    }

    public List<CategoryWeightRow> GetJournalCategoryWeights(int journalId)
    {
        var journal = GetJournal(journalId)
            ?? throw new InvalidOperationException("Учебный журнал не найден.");
        var categories = GetJournalCategories(journalId);

        using var connection = Open();
        Dictionary<int, int> weights;

        if (journal.IsIndependentSettings)
        {
            weights = ReadWeights(connection, "WorkspaceJournalCategoryWeights",
                command => command.Parameters.AddWithValue("@journal", journalId));

            bool hasAnyActive = categories.Any(category => weights.ContainsKey(category.Id));
            if (!hasAnyActive)
            {
                var shared = ReadWeights(connection, "WorkspaceSharedCategoryWeights",
                    command =>
                    {
                        command.Parameters.AddWithValue("@discipline", journal.DisciplineId);
                        command.Parameters.AddWithValue("@period", journal.StudyPeriodId);
                    });

                bool hasShared = categories.Any(category => shared.ContainsKey(category.Id));
                weights = hasShared ? shared : CreateEqualWeights(categories);
            }
        }
        else
        {
            weights = ReadWeights(connection, "WorkspaceSharedCategoryWeights",
                command =>
                {
                    command.Parameters.AddWithValue("@discipline", journal.DisciplineId);
                    command.Parameters.AddWithValue("@period", journal.StudyPeriodId);
                });

            if (!categories.Any(category => weights.ContainsKey(category.Id)))
                weights = CreateEqualWeights(categories);
        }

        return categories.Select(category => new CategoryWeightRow
        {
            CategoryId = category.Id,
            CategoryName = category.Name,
            WeightPercent = weights.TryGetValue(category.Id, out int weight) ? weight : 0
        }).ToList();
    }

    public void SaveJournalCategoryWeights(int journalId, IReadOnlyList<CategoryWeightRow> values)
    {
        if (values is null || values.Count == 0)
            throw new InvalidOperationException("В дисциплине пока нет категорий. Сначала создайте категории в библиотеке.");

        int total = 0;
        var supplied = new HashSet<int>();
        foreach (var value in values)
        {
            if (value.WeightPercent < 0 || value.WeightPercent > 100)
                throw new InvalidOperationException("Вес каждой категории должен находиться от 0 до 100%.");
            total += value.WeightPercent;
            if (!supplied.Add(value.CategoryId))
                throw new InvalidOperationException("Одна и та же категория указана несколько раз.");
        }
        if (total != 100)
            throw new InvalidOperationException($"Сумма весов категорий должна составлять ровно 100%. Сейчас: {total}%.");

        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        int disciplineId;
        int periodId;
        bool independent;
        using (var info = connection.CreateCommand())
        {
            info.Transaction = transaction;
            info.CommandText = "SELECT DisciplineId, StudyPeriodId, SettingsMode FROM WorkspaceJournals WHERE Id = @id AND IsArchived = 0;";
            info.Parameters.AddWithValue("@id", journalId);
            using var reader = info.ExecuteReader();
            if (!reader.Read()) throw new InvalidOperationException("Учебный журнал не найден или архивирован.");
            disciplineId = reader.GetInt32(0);
            periodId = reader.GetInt32(1);
            independent = reader.GetInt32(2) == 1;
        }

        var activeCategoryIds = new HashSet<int>();
        using (var categories = connection.CreateCommand())
        {
            categories.Transaction = transaction;
            categories.CommandText = "SELECT Id FROM WorkspaceCategories WHERE DisciplineId = @discipline AND IsArchived = 0;";
            categories.Parameters.AddWithValue("@discipline", disciplineId);
            using var reader = categories.ExecuteReader();
            while (reader.Read()) activeCategoryIds.Add(reader.GetInt32(0));
        }

        if (supplied.Count != activeCategoryIds.Count || supplied.Any(id => !activeCategoryIds.Contains(id)))
            throw new InvalidOperationException("Нужно указать вес для каждой активной категории этой дисциплины.");

        using (var delete = connection.CreateCommand())
        {
            delete.Transaction = transaction;
            delete.CommandText = independent
                ? "DELETE FROM WorkspaceJournalCategoryWeights WHERE JournalId = @journal;"
                : "DELETE FROM WorkspaceSharedCategoryWeights WHERE DisciplineId = @discipline AND StudyPeriodId = @period;";
            if (independent)
                delete.Parameters.AddWithValue("@journal", journalId);
            else
            {
                delete.Parameters.AddWithValue("@discipline", disciplineId);
                delete.Parameters.AddWithValue("@period", periodId);
            }
            delete.ExecuteNonQuery();
        }

        foreach (var value in values)
        {
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = independent
                ? @"INSERT INTO WorkspaceJournalCategoryWeights(JournalId, CategoryId, WeightPercent, UpdatedAt)
                    VALUES(@journal, @category, @weight, @updated);"
                : @"INSERT INTO WorkspaceSharedCategoryWeights(DisciplineId, StudyPeriodId, CategoryId, WeightPercent, UpdatedAt)
                    VALUES(@discipline, @period, @category, @weight, @updated);";

            if (independent)
                insert.Parameters.AddWithValue("@journal", journalId);
            else
            {
                insert.Parameters.AddWithValue("@discipline", disciplineId);
                insert.Parameters.AddWithValue("@period", periodId);
            }
            insert.Parameters.AddWithValue("@category", value.CategoryId);
            insert.Parameters.AddWithValue("@weight", value.WeightPercent);
            insert.Parameters.AddWithValue("@updated", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public List<JournalAssignmentRow> GetJournalAssignments(int journalId, string? studentId = null)
    {
        var rows = new List<JournalAssignmentRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT a.Id, a.StudentId, s.FullName, a.CategoryId, c.Name, a.TitleSnapshot,
       a.Importance, IFNULL(a.DueDate, ''), selected.Grade,
       (SELECT COUNT(*) FROM WorkspaceTaskAttempts allAttempts WHERE allAttempts.AssignedTaskId = a.Id),
       IFNULL(selected.AttemptNumber, 0), IFNULL(selected.SubmittedAt, '')
FROM WorkspaceAssignedTasks a
JOIN WorkspaceStudents s ON s.Id = a.StudentId
JOIN WorkspaceCategories c ON c.Id = a.CategoryId
LEFT JOIN WorkspaceTaskAttempts selected
       ON selected.Id = a.SelectedAttemptId AND selected.AssignedTaskId = a.Id
WHERE a.JournalId = @journal
  AND (@student IS NULL OR a.StudentId = @student)
ORDER BY s.FullName, c.Name, a.CreatedAt, a.TitleSnapshot;";
        command.Parameters.AddWithValue("@journal", journalId);
        command.Parameters.AddWithValue("@student", string.IsNullOrWhiteSpace(studentId) ? DBNull.Value : studentId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new JournalAssignmentRow
            {
                Id = reader.GetInt32(0),
                StudentId = reader.GetString(1),
                StudentName = reader.GetString(2),
                CategoryId = reader.GetInt32(3),
                CategoryName = reader.GetString(4),
                TaskTitle = reader.GetString(5),
                Importance = reader.GetInt32(6),
                DueDate = reader.GetString(7),
                SelectedGrade = reader.IsDBNull(8) ? null : reader.GetInt32(8),
                AttemptCount = reader.GetInt32(9),
                SelectedAttemptNumber = reader.GetInt32(10),
                SelectedSubmittedAt = reader.GetString(11)
            });
        }
        return rows;
    }

    public List<JournalStudentSummaryRow> GetJournalStudentSummaries(int journalId)
    {
        var students = GetJournalStudents(journalId);
        var weights = GetJournalCategoryWeights(journalId).ToDictionary(x => x.CategoryId, x => x.WeightPercent);
        var assignments = GetJournalAssignments(journalId);
        var result = new List<JournalStudentSummaryRow>();

        foreach (var student in students)
        {
            var studentTasks = assignments.Where(x => x.StudentId == student.StudentId).ToList();
            var numerators = new Dictionary<int, decimal>();
            var denominators = new Dictionary<int, decimal>();
            int graded = 0;

            foreach (var task in studentTasks)
            {
                if (!task.SelectedGrade.HasValue || task.Importance <= 0) continue;

                if (!numerators.ContainsKey(task.CategoryId))
                {
                    numerators[task.CategoryId] = 0m;
                    denominators[task.CategoryId] = 0m;
                }

                decimal importance = task.Importance;
                numerators[task.CategoryId] += task.SelectedGrade.Value * importance;
                denominators[task.CategoryId] += importance;
                graded++;
            }

            decimal weightedTotal = 0m;
            decimal availableCategoryWeight = 0m;
            foreach (var pair in numerators)
            {
                int categoryWeight = weights.TryGetValue(pair.Key, out int value) ? value : 0;
                if (categoryWeight <= 0 || denominators[pair.Key] <= 0) continue;

                decimal categoryAverage = pair.Value / denominators[pair.Key];
                weightedTotal += categoryAverage * categoryWeight;
                availableCategoryWeight += categoryWeight;
            }

            string average = availableCategoryWeight > 0
                ? (weightedTotal / availableCategoryWeight).ToString("0.00")
                : "—";

            result.Add(new JournalStudentSummaryRow
            {
                StudentId = student.StudentId,
                FullName = student.FullName,
                CurrentAverageText = average,
                CurrentAverageValue = availableCategoryWeight > 0 ? weightedTotal / availableCategoryWeight : (decimal?)null,
                GradedTasks = graded,
                AssignedTasks = studentTasks.Count,
                CoveragePercent = availableCategoryWeight
            });
        }

        return result;
    }


    public List<JournalPredictionInputRow> GetJournalPredictionInputs(int journalId)
    {
        var students = GetJournalStudents(journalId);
        var summaries = GetJournalStudentSummaries(journalId)
            .ToDictionary(x => x.StudentId, StringComparer.Ordinal);
        var assignments = GetJournalAssignments(journalId)
            .GroupBy(x => x.StudentId)
            .ToDictionary(x => x.Key, x => x.ToList());
        var previousGrades = GetPreviousFinalGradesForJournal(journalId)
            .ToDictionary(x => x.StudentId, StringComparer.Ordinal);

        // Build feature inputs from actual submissions, not only from selected graded attempts.
        var assignmentFeatures = new Dictionary<string, List<JournalAssignmentFeatureInput>>(StringComparer.Ordinal);
        using (var connection = Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = @"
SELECT a.StudentId,
       a.DueDate,
       EXISTS (
           SELECT 1 FROM WorkspaceTaskAttempts submitted
           WHERE submitted.AssignedTaskId = a.Id
       ) AS HasSubmission,
       EXISTS (
           SELECT 1 FROM WorkspaceTaskAttempts graded
           WHERE graded.AssignedTaskId = a.Id AND graded.Grade IS NOT NULL
       ) AS HasGradedSubmission,
       EXISTS (
           SELECT 1 FROM WorkspaceTaskAttempts onTime
           WHERE onTime.AssignedTaskId = a.Id
             AND substr(onTime.SubmittedAt, 1, 10) <= a.DueDate
       ) AS HasOnTimeSubmission
FROM WorkspaceAssignedTasks a
WHERE a.JournalId = @journal AND a.DueDate IS NOT NULL;";
            command.Parameters.AddWithValue("@journal", journalId);
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                string studentId = reader.GetString(0);
                if (!assignmentFeatures.TryGetValue(studentId, out var rows))
                {
                    rows = new List<JournalAssignmentFeatureInput>();
                    assignmentFeatures[studentId] = rows;
                }

                rows.Add(new JournalAssignmentFeatureInput(
                    reader.IsDBNull(1) ? null : reader.GetString(1),
                    reader.GetInt64(2) != 0,
                    reader.GetInt64(3) != 0,
                    reader.GetInt64(4) != 0));
            }
        }

        // Only completed and marked sessions up to the current date are used.
        // Excused absences are excluded from the attendance denominator.
        var attendance = new Dictionary<string, int[]>(StringComparer.Ordinal);
        using (var connection = Open())
        using (var command = connection.CreateCommand())
        {
            command.CommandText = @"
SELECT a.StudentId,
       SUM(CASE WHEN a.Status IN ('present', 'absent', 'late') THEN 1 ELSE 0 END) AS EligibleSessions,
       SUM(CASE WHEN a.Status IN ('present', 'late') THEN 1 ELSE 0 END) AS AttendedSessions
FROM WorkspaceJournalSessions session
JOIN WorkspaceAttendanceRecords a ON a.SessionId = session.Id
WHERE session.JournalId = @journal
  AND session.SessionDate <= @today
GROUP BY a.StudentId;";
            command.Parameters.AddWithValue("@journal", journalId);
            command.Parameters.AddWithValue("@today", DateTime.Today.ToString("yyyy-MM-dd"));
            using var reader = command.ExecuteReader();
            while (reader.Read())
            {
                attendance[reader.GetString(0)] = new[]
                {
                    reader.IsDBNull(1) ? 0 : reader.GetInt32(1),
                    reader.IsDBNull(2) ? 0 : reader.GetInt32(2)
                };
            }
        }

        var result = new List<JournalPredictionInputRow>(students.Count);
        foreach (var student in students)
        {
            summaries.TryGetValue(student.StudentId, out var summary);
            assignments.TryGetValue(student.StudentId, out var studentAssignments);
            previousGrades.TryGetValue(student.StudentId, out var previous);
            attendance.TryGetValue(student.StudentId, out var attendanceCounts);
            assignmentFeatures.TryGetValue(student.StudentId, out var studentFeatureAssignments);

            studentAssignments ??= new List<JournalAssignmentRow>();
            studentFeatureAssignments ??= new List<JournalAssignmentFeatureInput>();
            int assignedCount = studentAssignments.Count;
            int eligibleSessions = attendanceCounts == null ? 0 : attendanceCounts[0];
            int attendedSessions = attendanceCounts == null ? 0 : attendanceCounts[1];

            var featureMetrics = JournalPredictionFeatureCalculator.Calculate(
                studentFeatureAssignments,
                eligibleSessions,
                attendedSessions,
                DateTime.Today);

            result.Add(new JournalPredictionInputRow
            {
                StudentId = student.StudentId,
                FullName = student.FullName,
                CurrentAverageValue = summary?.CurrentAverageValue,
                CoveragePercent = summary?.CoveragePercent ?? 0m,
                GradedTasks = summary?.GradedTasks ?? 0,
                AssignedTasks = assignedCount,
                AttendanceSessions = featureMetrics.MarkedSessions,
                AttendedSessions = featureMetrics.AttendedSessions,
                AttendanceRate = featureMetrics.AttendanceRate,
                CompletedTasks = featureMetrics.SubmittedDueDateAssignments,
                AssignmentCompletionRate = featureMetrics.AssignmentCompletionRate,
                DueDateAssignments = featureMetrics.MaturedDueDateAssignments,
                CompletedDueDateAssignments = featureMetrics.SubmittedDueDateAssignments,
                OnTimeCompletedDueDateAssignments = featureMetrics.OnTimeSubmissions,
                PendingGradingTasks = featureMetrics.PendingGradingTasks,
                OnTimeCompletionRate = featureMetrics.OnTimeCompletionRate,
                PreviousFinalGrade = previous?.FinalGrade,
                PreviousPeriodName = previous?.PeriodName ?? ""
            });
        }

        return result;
    }

    public List<JournalAttemptRow> GetTaskAttempts(int journalId, int assignedTaskId)
    {
        var rows = new List<JournalAttemptRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT a.Id, a.AttemptNumber, a.SubmittedAt, a.Grade, a.Feedback,
       CASE WHEN t.SelectedAttemptId = a.Id THEN 1 ELSE 0 END
FROM WorkspaceTaskAttempts a
JOIN WorkspaceAssignedTasks t ON t.Id = a.AssignedTaskId
WHERE a.AssignedTaskId = @assignment AND t.JournalId = @journal
ORDER BY a.AttemptNumber;";
        command.Parameters.AddWithValue("@assignment", assignedTaskId);
        command.Parameters.AddWithValue("@journal", journalId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new JournalAttemptRow
            {
                Id = reader.GetInt32(0),
                AttemptNumber = reader.GetInt32(1),
                SubmittedAt = reader.GetString(2),
                Grade = reader.IsDBNull(3) ? null : reader.GetInt32(3),
                Feedback = reader.GetString(4),
                IsSelected = reader.GetInt32(5) == 1
            });
        }
        return rows;
    }

    public void AssignTaskToStudents(
        int journalId,
        int categoryId,
        int? templateId,
        string title,
        string description,
        int importance,
        DateTime? dueDate,
        IReadOnlyCollection<string> studentIds,
        bool saveToLibrary)
    {
        string normalizedTitle = (title ?? string.Empty).Trim();
        string normalizedDescription = (description ?? string.Empty).Trim();
        if (normalizedTitle.Length is < 1 or > 200)
            throw new InvalidOperationException("Название задания должно содержать от 1 до 200 символов.");
        if (normalizedDescription.Length > 5000)
            throw new InvalidOperationException("Описание задания не должно превышать 5000 символов.");
        if (importance is < 1 or > 100)
            throw new InvalidOperationException("Важность задания должна быть от 1 до 100.");
        if (categoryId <= 0)
            throw new InvalidOperationException("Выберите категорию задания.");
        if (studentIds is null)
            throw new InvalidOperationException("Выберите хотя бы одного студента.");

        var normalizedStudentIds = studentIds
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (normalizedStudentIds.Count == 0)
            throw new InvalidOperationException("Выберите хотя бы одного студента.");

        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        int disciplineId;
        int groupId;
        int periodId;
        string periodStart;
        string periodEnd;
        using (var journalCommand = connection.CreateCommand())
        {
            journalCommand.Transaction = transaction;
            journalCommand.CommandText = @"
SELECT j.DisciplineId, j.GroupId, j.StudyPeriodId, p.StartDate, p.EndDate
FROM WorkspaceJournals j
JOIN WorkspaceStudyPeriods p ON p.Id = j.StudyPeriodId
WHERE j.Id = @journal AND j.IsArchived = 0;";
            journalCommand.Parameters.AddWithValue("@journal", journalId);
            using var reader = journalCommand.ExecuteReader();
            if (!reader.Read()) throw new InvalidOperationException("Учебный журнал не найден или архивирован.");
            disciplineId = reader.GetInt32(0);
            groupId = reader.GetInt32(1);
            periodId = reader.GetInt32(2);
            periodStart = reader.GetString(3);
            periodEnd = reader.GetString(4);
        }

        if (dueDate.HasValue)
        {
            string dueDateText = dueDate.Value.ToString("yyyy-MM-dd");
            if (string.CompareOrdinal(dueDateText, periodStart) < 0
                || string.CompareOrdinal(dueDateText, periodEnd) > 0)
                throw new InvalidOperationException("Срок сдачи задания должен находиться внутри учебного периода.");
        }

        using (var categoryCommand = connection.CreateCommand())
        {
            categoryCommand.Transaction = transaction;
            categoryCommand.CommandText = "SELECT COUNT(*) FROM WorkspaceCategories WHERE Id = @category AND DisciplineId = @discipline AND IsArchived = 0;";
            categoryCommand.Parameters.AddWithValue("@category", categoryId);
            categoryCommand.Parameters.AddWithValue("@discipline", disciplineId);
            if (Convert.ToInt32(categoryCommand.ExecuteScalar()) != 1)
                throw new InvalidOperationException("Выбранная категория не относится к дисциплине этого журнала.");
        }

        if (templateId.HasValue && !saveToLibrary)
        {
            using var templateCheck = connection.CreateCommand();
            templateCheck.Transaction = transaction;
            templateCheck.CommandText = "SELECT COUNT(*) FROM WorkspaceTaskTemplates WHERE Id = @id AND DisciplineId = @discipline AND IsArchived = 0;";
            templateCheck.Parameters.AddWithValue("@id", templateId.Value);
            templateCheck.Parameters.AddWithValue("@discipline", disciplineId);
            if (Convert.ToInt32(templateCheck.ExecuteScalar()) != 1)
                throw new InvalidOperationException("Выбранный шаблон не относится к дисциплине этого журнала.");
        }

        if (saveToLibrary)
        {
            using var templateInsert = connection.CreateCommand();
            templateInsert.Transaction = transaction;
            templateInsert.CommandText = @"
INSERT INTO WorkspaceTaskTemplates(DisciplineId, CategoryId, Title, Description, DefaultImportance, CreatedAt)
VALUES(@discipline, @category, @title, @description, @importance, @created);";
            templateInsert.Parameters.AddWithValue("@discipline", disciplineId);
            templateInsert.Parameters.AddWithValue("@category", categoryId);
            templateInsert.Parameters.AddWithValue("@title", normalizedTitle);
            templateInsert.Parameters.AddWithValue("@description", normalizedDescription);
            templateInsert.Parameters.AddWithValue("@importance", importance);
            templateInsert.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            templateInsert.ExecuteNonQuery();

            using var getId = connection.CreateCommand();
            getId.Transaction = transaction;
            getId.CommandText = "SELECT last_insert_rowid();";
            templateId = Convert.ToInt32(getId.ExecuteScalar());
        }

        string batchId = Guid.NewGuid().ToString("D");
        foreach (string studentId in normalizedStudentIds)
        {
            using var membershipCheck = connection.CreateCommand();
            membershipCheck.Transaction = transaction;
            membershipCheck.CommandText = @"
SELECT COUNT(*)
FROM WorkspaceGroupMemberships m
JOIN WorkspaceStudents s ON s.Id = m.StudentId AND s.IsArchived = 0
JOIN WorkspaceGroups g ON g.Id = m.GroupId AND g.IsArchived = 0
WHERE m.StudentId = @student AND m.GroupId = @group AND m.StudyPeriodId = @period;";
            membershipCheck.Parameters.AddWithValue("@student", studentId);
            membershipCheck.Parameters.AddWithValue("@group", groupId);
            membershipCheck.Parameters.AddWithValue("@period", periodId);
            if (Convert.ToInt32(membershipCheck.ExecuteScalar()) != 1)
                throw new InvalidOperationException("Один из выбранных студентов не состоит в группе этого журнала.");

            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = @"
INSERT INTO WorkspaceAssignedTasks
(BatchId, JournalId, StudentId, TemplateId, CategoryId, TitleSnapshot, DescriptionSnapshot, Importance, DueDate, CreatedAt)
VALUES(@batch, @journal, @student, @template, @category, @title, @description, @importance, @due, @created);";
            insert.Parameters.AddWithValue("@batch", batchId);
            insert.Parameters.AddWithValue("@journal", journalId);
            insert.Parameters.AddWithValue("@student", studentId);
            insert.Parameters.AddWithValue("@template", templateId.HasValue ? templateId.Value : DBNull.Value);
            insert.Parameters.AddWithValue("@category", categoryId);
            insert.Parameters.AddWithValue("@title", normalizedTitle);
            insert.Parameters.AddWithValue("@description", normalizedDescription);
            insert.Parameters.AddWithValue("@importance", importance);
            insert.Parameters.AddWithValue("@due", dueDate.HasValue ? dueDate.Value.ToString("yyyy-MM-dd") : DBNull.Value);
            insert.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void AddTaskAttempt(int journalId, int assignedTaskId, DateTime submittedAt, int? grade, string feedback)
    {
        if (grade.HasValue && grade.Value is < 0 or > 10)
            throw new InvalidOperationException("Оценка должна быть целым числом от 0 до 10.");
        if ((feedback ?? string.Empty).Length > 4000)
            throw new InvalidOperationException("Комментарий к попытке не должен превышать 4000 символов.");

        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        using (var taskCheck = connection.CreateCommand())
        {
            taskCheck.Transaction = transaction;
            taskCheck.CommandText = @"
SELECT COUNT(*)
FROM WorkspaceAssignedTasks a
JOIN WorkspaceJournals j ON j.Id = a.JournalId
WHERE a.Id = @task AND a.JournalId = @journal AND j.IsArchived = 0;";
            taskCheck.Parameters.AddWithValue("@task", assignedTaskId);
            taskCheck.Parameters.AddWithValue("@journal", journalId);
            if (Convert.ToInt32(taskCheck.ExecuteScalar()) != 1)
                throw new InvalidOperationException("Задание не найдено в выбранном журнале.");
        }

        // A submission may legitimately arrive after the academic period ends.
        // Keep the real submission date so the on-time metric can classify it as late.
        string submittedDate = submittedAt.ToString("yyyy-MM-dd");

        int nextNumber;
        using (var number = connection.CreateCommand())
        {
            number.Transaction = transaction;
            number.CommandText = "SELECT COALESCE(MAX(AttemptNumber), 0) + 1 FROM WorkspaceTaskAttempts WHERE AssignedTaskId = @id;";
            number.Parameters.AddWithValue("@id", assignedTaskId);
            nextNumber = Convert.ToInt32(number.ExecuteScalar());
        }

        using (var insert = connection.CreateCommand())
        {
            insert.Transaction = transaction;
            insert.CommandText = @"
INSERT INTO WorkspaceTaskAttempts(AssignedTaskId, AttemptNumber, SubmittedAt, Grade, Feedback, CreatedAt)
VALUES(@assignment, @number, @submitted, @grade, @feedback, @created);";
            insert.Parameters.AddWithValue("@assignment", assignedTaskId);
            insert.Parameters.AddWithValue("@number", nextNumber);
            insert.Parameters.AddWithValue("@submitted", submittedDate);
            insert.Parameters.AddWithValue("@grade", grade.HasValue ? grade.Value : DBNull.Value);
            insert.Parameters.AddWithValue("@feedback", feedback ?? "");
            insert.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            insert.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public void UpdateTaskAttemptGrade(int journalId, int attemptId, int grade, string feedback)
    {
        if (grade is < 0 or > 10)
            throw new InvalidOperationException("Оценка должна быть целым числом от 0 до 10.");
        if ((feedback ?? string.Empty).Length > 4000)
            throw new InvalidOperationException("Комментарий к попытке не должен превышать 4000 символов.");

        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
UPDATE WorkspaceTaskAttempts
SET Grade = @grade, Feedback = @feedback
WHERE Id = @attempt
  AND EXISTS (
      SELECT 1
      FROM WorkspaceAssignedTasks t
      JOIN WorkspaceJournals j ON j.Id = t.JournalId
      WHERE t.Id = WorkspaceTaskAttempts.AssignedTaskId
        AND t.JournalId = @journal
        AND j.IsArchived = 0
  );";
        command.Parameters.AddWithValue("@grade", grade);
        command.Parameters.AddWithValue("@feedback", feedback ?? "");
        command.Parameters.AddWithValue("@attempt", attemptId);
        command.Parameters.AddWithValue("@journal", journalId);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Попытка не найдена в выбранном журнале.");
    }

    public void SelectTaskAttempt(int journalId, int assignedTaskId, int attemptId)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
UPDATE WorkspaceAssignedTasks
SET SelectedAttemptId = @attempt
WHERE Id = @assignment AND JournalId = @journal
  AND EXISTS (
      SELECT 1 FROM WorkspaceJournals j
      WHERE j.Id = @journal AND j.IsArchived = 0
  )
  AND EXISTS (
      SELECT 1 FROM WorkspaceTaskAttempts a
      WHERE a.Id = @attempt
        AND a.AssignedTaskId = @assignment
        AND a.Grade IS NOT NULL
  );";
        command.Parameters.AddWithValue("@attempt", attemptId);
        command.Parameters.AddWithValue("@assignment", assignedTaskId);
        command.Parameters.AddWithValue("@journal", journalId);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Выбранная попытка не найдена или в ней ещё не выставлена оценка.");
    }


    public List<AttendanceSessionRow> GetJournalAttendanceSessions(int journalId)
    {
        var rows = new List<AttendanceSessionRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT s.Id, s.SessionDate, s.SessionType, s.Topic,
       (SELECT COUNT(*) FROM WorkspaceAttendanceRecords snapshot
        WHERE snapshot.SessionId = s.Id) AS TotalStudents,
       SUM(CASE WHEN a.Status <> '' THEN 1 ELSE 0 END) AS MarkedCount,
       SUM(CASE WHEN a.Status = 'present' THEN 1 ELSE 0 END) AS PresentCount,
       SUM(CASE WHEN a.Status = 'absent' THEN 1 ELSE 0 END) AS AbsentCount,
       SUM(CASE WHEN a.Status = 'late' THEN 1 ELSE 0 END) AS LateCount,
       SUM(CASE WHEN a.Status = 'excused' THEN 1 ELSE 0 END) AS ExcusedCount
FROM WorkspaceJournalSessions s
LEFT JOIN WorkspaceAttendanceRecords a ON a.SessionId = s.Id
WHERE s.JournalId = @journal
GROUP BY s.Id, s.SessionDate, s.SessionType, s.Topic
ORDER BY s.SessionDate DESC, s.Id DESC;";
        command.Parameters.AddWithValue("@journal", journalId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new AttendanceSessionRow
            {
                Id = reader.GetInt32(0),
                SessionDate = reader.GetString(1),
                SessionType = reader.GetString(2),
                Topic = reader.GetString(3),
                TotalStudents = reader.GetInt32(4),
                MarkedCount = reader.GetInt32(5),
                PresentCount = reader.GetInt32(6),
                AbsentCount = reader.GetInt32(7),
                LateCount = reader.GetInt32(8),
                ExcusedCount = reader.GetInt32(9)
            });
        }
        return rows;
    }

    public List<AttendanceStudentRow> GetAttendanceForSession(int journalId, int sessionId)
    {
        var rows = new List<AttendanceStudentRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT s.Id, s.FullName, a.Status
FROM WorkspaceAttendanceRecords a
JOIN WorkspaceJournalSessions session ON session.Id = a.SessionId
JOIN WorkspaceJournals j ON j.Id = session.JournalId
JOIN WorkspaceStudents s ON s.Id = a.StudentId
WHERE a.SessionId = @session AND session.JournalId = @journal AND j.IsArchived = 0
ORDER BY s.FullName;";
        command.Parameters.AddWithValue("@session", sessionId);
        command.Parameters.AddWithValue("@journal", journalId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new AttendanceStudentRow
            {
                StudentId = reader.GetString(0),
                FullName = reader.GetString(1),
                Status = reader.GetString(2)
            });
        }
        return rows;
    }

    public int CreateAttendanceSession(int journalId, DateTime sessionDate, string sessionType, string topic)
    {
        string[] allowedTypes =
        {
            "Лекция",
            "Практическое занятие",
            "Лабораторная работа",
            "Семинар",
            "Консультация",
            "Другое"
        };
        string type = (sessionType ?? "").Trim();
        if (!allowedTypes.Contains(type, StringComparer.Ordinal))
            throw new InvalidOperationException("Выберите корректный тип занятия.");

        string cleanTopic = (topic ?? "").Trim();
        if (cleanTopic.Length > 250)
            throw new InvalidOperationException("Тема занятия не должна превышать 250 символов.");

        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        int groupId;
        int periodId;
        string startDate;
        string endDate;
        using (var periodCommand = connection.CreateCommand())
        {
            periodCommand.Transaction = transaction;
            periodCommand.CommandText = @"
SELECT j.GroupId, j.StudyPeriodId, p.StartDate, p.EndDate
FROM WorkspaceJournals j
JOIN WorkspaceStudyPeriods p ON p.Id = j.StudyPeriodId
WHERE j.Id = @journal AND j.IsArchived = 0;";
            periodCommand.Parameters.AddWithValue("@journal", journalId);
            using var reader = periodCommand.ExecuteReader();
            if (!reader.Read())
                throw new InvalidOperationException("Учебный журнал не найден.");
            groupId = reader.GetInt32(0);
            periodId = reader.GetInt32(1);
            startDate = reader.GetString(2);
            endDate = reader.GetString(3);
        }

        string dateText = sessionDate.Date.ToString("yyyy-MM-dd");
        if (string.CompareOrdinal(dateText, startDate) < 0 || string.CompareOrdinal(dateText, endDate) > 0)
            throw new InvalidOperationException("Дата занятия должна входить в границы учебного периода.");

        using var insert = connection.CreateCommand();
        insert.Transaction = transaction;
        insert.CommandText = @"
INSERT INTO WorkspaceJournalSessions(JournalId, SessionDate, SessionType, Topic, CreatedAt)
VALUES(@journal, @date, @type, @topic, @created);";
        insert.Parameters.AddWithValue("@journal", journalId);
        insert.Parameters.AddWithValue("@date", dateText);
        insert.Parameters.AddWithValue("@type", type);
        insert.Parameters.AddWithValue("@topic", cleanTopic);
        insert.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        insert.ExecuteNonQuery();

        using var getId = connection.CreateCommand();
        getId.Transaction = transaction;
        getId.CommandText = "SELECT last_insert_rowid();";
        int sessionId = Convert.ToInt32(getId.ExecuteScalar());

        using (var snapshot = connection.CreateCommand())
        {
            snapshot.Transaction = transaction;
            snapshot.CommandText = @"
INSERT INTO WorkspaceAttendanceRecords(SessionId, StudentId, Status, UpdatedAt)
SELECT @session, m.StudentId, '', @updated
FROM WorkspaceGroupMemberships m
JOIN WorkspaceStudents s ON s.Id = m.StudentId
WHERE m.GroupId = @group AND m.StudyPeriodId = @period AND s.IsArchived = 0;";
            snapshot.Parameters.AddWithValue("@session", sessionId);
            snapshot.Parameters.AddWithValue("@updated", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            snapshot.Parameters.AddWithValue("@group", groupId);
            snapshot.Parameters.AddWithValue("@period", periodId);
            snapshot.ExecuteNonQuery();
        }

        transaction.Commit();
        return sessionId;
    }

    public void SaveAttendance(int journalId, int sessionId, IReadOnlyList<AttendanceRecordUpdate> records)
    {
        if (records is null || records.Count == 0)
            throw new InvalidOperationException("В журнале нет студентов для отметки посещаемости.");

        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        using (var sessionCommand = connection.CreateCommand())
        {
            sessionCommand.Transaction = transaction;
            sessionCommand.CommandText = @"
SELECT COUNT(*)
FROM WorkspaceJournalSessions s
JOIN WorkspaceJournals j ON j.Id = s.JournalId
WHERE s.Id = @session AND s.JournalId = @journal AND j.IsArchived = 0;";
            sessionCommand.Parameters.AddWithValue("@session", sessionId);
            sessionCommand.Parameters.AddWithValue("@journal", journalId);
            if (Convert.ToInt32(sessionCommand.ExecuteScalar()) != 1)
                throw new InvalidOperationException("Занятие не найдено в выбранном журнале.");
        }

        var roster = new HashSet<string>(StringComparer.Ordinal);
        using (var rosterCommand = connection.CreateCommand())
        {
            rosterCommand.Transaction = transaction;
            rosterCommand.CommandText = "SELECT StudentId FROM WorkspaceAttendanceRecords WHERE SessionId = @session;";
            rosterCommand.Parameters.AddWithValue("@session", sessionId);
            using var reader = rosterCommand.ExecuteReader();
            while (reader.Read()) roster.Add(reader.GetString(0));
        }

        if (records.Count != roster.Count)
            throw new InvalidOperationException("Нужно сохранить отметку для каждого студента, включённого в занятие. Обновите страницу и повторите попытку.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        string updatedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        foreach (var record in records)
        {
            if (string.IsNullOrWhiteSpace(record.StudentId) || !roster.Contains(record.StudentId) || !seen.Add(record.StudentId))
                throw new InvalidOperationException("Список студентов для отметки не соответствует составу занятия.");

            if (record.Status is not ("present" or "absent" or "late" or "excused"))
                throw new InvalidOperationException("Выберите статус посещаемости для каждого студента.");

            using var update = connection.CreateCommand();
            update.Transaction = transaction;
            update.CommandText = @"
UPDATE WorkspaceAttendanceRecords
SET Status = @status, UpdatedAt = @updated
WHERE SessionId = @session AND StudentId = @student;";
            update.Parameters.AddWithValue("@session", sessionId);
            update.Parameters.AddWithValue("@student", record.StudentId);
            update.Parameters.AddWithValue("@status", record.Status);
            update.Parameters.AddWithValue("@updated", updatedAt);
            if (update.ExecuteNonQuery() != 1)
                throw new InvalidOperationException("Не удалось обновить отметку одного из студентов.");
        }

        transaction.Commit();
    }


    public List<HistoryGradeRow> GetHistoryStudents(int studyPeriodId, int disciplineId)
    {
        var rows = new List<HistoryGradeRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT s.Id, s.FullName, g.FinalGrade, COALESCE(g.SourceType, ''),
       COALESCE(g.SourceDetails, ''), COALESCE(g.RecordedAt, '')
FROM WorkspaceGroupMemberships m
JOIN WorkspaceStudents s ON s.Id = m.StudentId
LEFT JOIN WorkspaceStudentFinalGrades g
       ON g.StudentId = s.Id
      AND g.DisciplineId = @discipline
      AND g.StudyPeriodId = m.StudyPeriodId
WHERE m.StudyPeriodId = @period
  AND s.IsArchived = 0
ORDER BY s.FullName;";
        command.Parameters.AddWithValue("@period", studyPeriodId);
        command.Parameters.AddWithValue("@discipline", disciplineId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new HistoryGradeRow
            {
                StudentId = reader.GetString(0),
                FullName = reader.GetString(1),
                FinalGrade = reader.IsDBNull(2) ? null : Convert.ToDecimal(reader.GetDouble(2)),
                SourceType = reader.GetString(3),
                SourceDetails = reader.GetString(4),
                RecordedAt = reader.GetString(5)
            });
        }
        return rows;
    }

    public void SaveFinalGrades(int studyPeriodId, int disciplineId, IReadOnlyList<FinalGradeUpdate> records)
    {
        if (records is null || records.Count == 0)
            throw new InvalidOperationException("В выбранном учебном периоде нет студентов для сохранения итоговых оценок.");

        using var connection = Open();
        using var transaction = connection.BeginTransaction();

        using (var context = connection.CreateCommand())
        {
            context.Transaction = transaction;
            context.CommandText = @"
SELECT
    (SELECT COUNT(*) FROM WorkspaceStudyPeriods WHERE Id = @period),
    (SELECT COUNT(*) FROM WorkspaceDisciplines WHERE Id = @discipline AND IsArchived = 0);";
            context.Parameters.AddWithValue("@period", studyPeriodId);
            context.Parameters.AddWithValue("@discipline", disciplineId);
            using var reader = context.ExecuteReader();
            if (!reader.Read() || reader.GetInt32(0) != 1 || reader.GetInt32(1) != 1)
                throw new InvalidOperationException("Выбранный учебный период или дисциплина не найдены.");
        }

        var roster = new HashSet<string>(StringComparer.Ordinal);
        using (var rosterCommand = connection.CreateCommand())
        {
            rosterCommand.Transaction = transaction;
            rosterCommand.CommandText = @"
SELECT m.StudentId
FROM WorkspaceGroupMemberships m
JOIN WorkspaceStudents s ON s.Id = m.StudentId
WHERE m.StudyPeriodId = @period AND s.IsArchived = 0;";
            rosterCommand.Parameters.AddWithValue("@period", studyPeriodId);
            using var reader = rosterCommand.ExecuteReader();
            while (reader.Read()) roster.Add(reader.GetString(0));
        }

        if (records.Count != roster.Count)
            throw new InvalidOperationException("Список студентов изменился. Обновите страницу и повторите сохранение.");

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var record in records)
        {
            if (string.IsNullOrWhiteSpace(record.StudentId)
                || !roster.Contains(record.StudentId)
                || !seen.Add(record.StudentId))
            {
                throw new InvalidOperationException("Список студентов для итоговых оценок не соответствует выбранному периоду.");
            }

            if (!record.FinalGrade.HasValue)
            {
                using var delete = connection.CreateCommand();
                delete.Transaction = transaction;
                delete.CommandText = @"
DELETE FROM WorkspaceStudentFinalGrades
WHERE StudentId = @student AND DisciplineId = @discipline AND StudyPeriodId = @period;";
                delete.Parameters.AddWithValue("@student", record.StudentId);
                delete.Parameters.AddWithValue("@discipline", disciplineId);
                delete.Parameters.AddWithValue("@period", studyPeriodId);
                delete.ExecuteNonQuery();
                continue;
            }

            if (record.FinalGrade.Value < 0m || record.FinalGrade.Value > 10m
                || decimal.Round(record.FinalGrade.Value, 2) != record.FinalGrade.Value)
            {
                throw new InvalidOperationException("Итоговая оценка должна быть от 0 до 10 и содержать не более двух знаков после запятой.");
            }

            string[] allowedSources = { "journal", "transcript", "import", "teacher", "other" };
            if (!allowedSources.Contains(record.SourceType, StringComparer.Ordinal))
                throw new InvalidOperationException("Выберите корректный источник итоговой оценки.");

            string sourceDetails = (record.SourceDetails ?? "").Trim();
            if (sourceDetails.Length > 500)
                throw new InvalidOperationException("Описание источника не должно превышать 500 символов.");

            using var upsert = connection.CreateCommand();
            upsert.Transaction = transaction;
            upsert.CommandText = @"
INSERT INTO WorkspaceStudentFinalGrades
(StudentId, DisciplineId, StudyPeriodId, FinalGrade, SourceType, SourceDetails, RecordedAt)
VALUES(@student, @discipline, @period, @grade, @source, @details, @recorded)
ON CONFLICT(StudentId, DisciplineId, StudyPeriodId) DO UPDATE SET
    FinalGrade = excluded.FinalGrade,
    SourceType = excluded.SourceType,
    SourceDetails = excluded.SourceDetails,
    RecordedAt = excluded.RecordedAt;";
            upsert.Parameters.AddWithValue("@student", record.StudentId);
            upsert.Parameters.AddWithValue("@discipline", disciplineId);
            upsert.Parameters.AddWithValue("@period", studyPeriodId);
            upsert.Parameters.AddWithValue("@grade", Convert.ToDouble(record.FinalGrade.Value));
            upsert.Parameters.AddWithValue("@source", record.SourceType);
            upsert.Parameters.AddWithValue("@details", sourceDetails);
            upsert.Parameters.AddWithValue("@recorded", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            upsert.ExecuteNonQuery();
        }

        transaction.Commit();
    }

    public List<PreviousFinalGradeRow> GetPreviousFinalGradesForJournal(int journalId)
    {
        var rows = new List<PreviousFinalGradeRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
WITH RankedHistory AS (
    SELECT
        g.StudentId,
        g.FinalGrade,
        p.Name || ' · ' || y.Name AS PeriodName,
        g.SourceType,
        g.SourceDetails,
        ROW_NUMBER() OVER (
            PARTITION BY g.StudentId
            ORDER BY p.EndDate DESC, p.Id DESC, g.RecordedAt DESC, g.Id DESC
        ) AS RowNumber
    FROM WorkspaceJournals j
    JOIN WorkspaceStudyPeriods currentPeriod ON currentPeriod.Id = j.StudyPeriodId
    JOIN WorkspaceStudentFinalGrades g ON g.DisciplineId = j.DisciplineId
    JOIN WorkspaceStudyPeriods p ON p.Id = g.StudyPeriodId
    JOIN WorkspaceAcademicYears y ON y.Id = p.AcademicYearId
    WHERE j.Id = @journal
      AND j.IsArchived = 0
      AND p.EndDate < currentPeriod.StartDate
)
SELECT s.Id, s.FullName, history.FinalGrade, COALESCE(history.PeriodName, ''),
       COALESCE(history.SourceType, ''), COALESCE(history.SourceDetails, '')
FROM WorkspaceJournals j
JOIN WorkspaceGroupMemberships m
  ON m.GroupId = j.GroupId AND m.StudyPeriodId = j.StudyPeriodId
JOIN WorkspaceStudents s ON s.Id = m.StudentId
LEFT JOIN RankedHistory history
       ON history.StudentId = s.Id AND history.RowNumber = 1
WHERE j.Id = @journal AND j.IsArchived = 0 AND s.IsArchived = 0
ORDER BY s.FullName;";
        command.Parameters.AddWithValue("@journal", journalId);
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new PreviousFinalGradeRow
            {
                StudentId = reader.GetString(0),
                FullName = reader.GetString(1),
                FinalGrade = reader.IsDBNull(2) ? null : Convert.ToDecimal(reader.GetDouble(2)),
                PeriodName = reader.GetString(3),
                SourceType = reader.GetString(4),
                SourceDetails = reader.GetString(5)
            });
        }
        return rows;
    }


    public int SaveForecastSnapshot(int journalId, IReadOnlyList<ForecastSnapshotWriteRow> rows)
    {
        if (journalId <= 0) throw new ArgumentOutOfRangeException(nameof(journalId));
        if (rows is null || rows.Count == 0)
            throw new InvalidOperationException("Нет доступных прогнозов для сохранения.");

        var journal = GetJournal(journalId);
        if (journal is null)
            throw new InvalidOperationException("Учебный журнал не найден.");

        var seenStudents = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (row is null || string.IsNullOrWhiteSpace(row.StudentId) || !seenStudents.Add(row.StudentId))
                throw new InvalidOperationException("Список прогнозов содержит пустого или повторяющегося студента.");
            if (!IsFinite(row.AttendanceRate) || row.AttendanceRate < 0f || row.AttendanceRate > 100f
                || !IsFinite(row.AssignmentCompletionRate) || row.AssignmentCompletionRate < 0f || row.AssignmentCompletionRate > 100f
                || !IsFinite(row.OnTimeCompletionRate) || row.OnTimeCompletionRate < 0f || row.OnTimeCompletionRate > 100f)
                throw new InvalidOperationException("Показатели посещаемости и выполнения должны находиться в диапазоне от 0 до 100.");
            if (row.CurrentAverageGrade < 0m || row.CurrentAverageGrade > 10m
                || (row.PreviousFinalGrade.HasValue && (row.PreviousFinalGrade.Value < 0m || row.PreviousFinalGrade.Value > 10m)))
                throw new InvalidOperationException("Текущая и предыдущая оценки должны находиться в диапазоне от 0 до 10.");
            if (!IsValidGradePrediction(row.ExpertFormulaPrediction)
                || !IsValidGradePrediction(row.SdcaPrediction)
                || !IsValidGradePrediction(row.FastForestPrediction))
                throw new InvalidOperationException("Каждый прогноз должен находиться в диапазоне от 0 до 10.");
        }

        string batchId = Guid.NewGuid().ToString("N");
        string createdAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        int inserted = 0;

        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        foreach (var row in rows)
        {
            using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = @"
INSERT INTO WorkspaceForecastSnapshots
(SnapshotBatchId, JournalId, StudentId, CreatedAt, AttendanceRate, CurrentAverageGrade,
 AssignmentCompletionRate, OnTimeCompletionRate, PreviousFinalGrade,
 ExpertFormulaPrediction, SdcaPrediction, FastForestPrediction)
SELECT @batch, @journal, @student, @created, @attendance, @average,
       @completion, @onTime, @previous, @expert, @sdca, @forest
WHERE EXISTS (
    SELECT 1
    FROM WorkspaceJournals j
    JOIN WorkspaceGroupMemberships m
      ON m.GroupId = j.GroupId AND m.StudyPeriodId = j.StudyPeriodId
    JOIN WorkspaceStudents s ON s.Id = m.StudentId
    WHERE j.Id = @journal AND j.IsArchived = 0
      AND s.IsArchived = 0 AND m.StudentId = @student
);";
            command.Parameters.AddWithValue("@batch", batchId);
            command.Parameters.AddWithValue("@journal", journalId);
            command.Parameters.AddWithValue("@student", row.StudentId);
            command.Parameters.AddWithValue("@created", createdAt);
            command.Parameters.AddWithValue("@attendance", row.AttendanceRate);
            command.Parameters.AddWithValue("@average", Convert.ToDouble(row.CurrentAverageGrade, CultureInfo.InvariantCulture));
            command.Parameters.AddWithValue("@completion", row.AssignmentCompletionRate);
            command.Parameters.AddWithValue("@onTime", row.OnTimeCompletionRate);
            command.Parameters.AddWithValue("@previous", row.PreviousFinalGrade.HasValue
                ? (object)Convert.ToDouble(row.PreviousFinalGrade.Value, CultureInfo.InvariantCulture)
                : DBNull.Value);
            command.Parameters.AddWithValue("@expert", row.ExpertFormulaPrediction);
            command.Parameters.AddWithValue("@sdca", row.SdcaPrediction);
            command.Parameters.AddWithValue("@forest", row.FastForestPrediction);
            int affected = command.ExecuteNonQuery();
            if (affected != 1)
                throw new InvalidOperationException("Состав группы изменился. Обновите журнал и повторите сохранение прогнозов.");
            inserted += affected;
        }

        transaction.Commit();
        return inserted;
    }

    public List<ForecastSnapshotHistoryRow> GetForecastSnapshotHistory()
    {
        var rows = new List<ForecastSnapshotHistoryRow>();
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT f.Id, f.SnapshotBatchId, f.CreatedAt, f.JournalId, f.StudentId,
       s.FullName, d.Name, g.Code, p.Name || ' · ' || y.Name,
       f.AttendanceRate, f.CurrentAverageGrade, f.AssignmentCompletionRate,
       f.OnTimeCompletionRate, f.PreviousFinalGrade,
       f.ExpertFormulaPrediction, f.SdcaPrediction, f.FastForestPrediction,
       final.FinalGrade
FROM WorkspaceForecastSnapshots f
JOIN WorkspaceJournals j ON j.Id = f.JournalId
JOIN WorkspaceStudents s ON s.Id = f.StudentId
JOIN WorkspaceDisciplines d ON d.Id = j.DisciplineId
JOIN WorkspaceGroups g ON g.Id = j.GroupId
JOIN WorkspaceStudyPeriods p ON p.Id = j.StudyPeriodId
JOIN WorkspaceAcademicYears y ON y.Id = p.AcademicYearId
LEFT JOIN WorkspaceStudentFinalGrades final
       ON final.StudentId = f.StudentId
      AND final.DisciplineId = j.DisciplineId
      AND final.StudyPeriodId = j.StudyPeriodId
ORDER BY f.CreatedAt DESC, f.SnapshotBatchId DESC, s.FullName COLLATE NOCASE;";
        using var reader = command.ExecuteReader();
        while (reader.Read())
        {
            rows.Add(new ForecastSnapshotHistoryRow
            {
                Id = reader.GetInt32(0),
                SnapshotBatchId = reader.GetString(1),
                CreatedAt = reader.GetString(2),
                JournalId = reader.GetInt32(3),
                StudentId = reader.GetString(4),
                StudentName = reader.GetString(5),
                DisciplineName = reader.GetString(6),
                GroupCode = reader.GetString(7),
                PeriodName = reader.GetString(8),
                AttendanceRate = Convert.ToSingle(reader.GetDouble(9), CultureInfo.InvariantCulture),
                CurrentAverageGrade = Convert.ToDecimal(reader.GetDouble(10), CultureInfo.InvariantCulture),
                AssignmentCompletionRate = Convert.ToSingle(reader.GetDouble(11), CultureInfo.InvariantCulture),
                OnTimeCompletionRate = Convert.ToSingle(reader.GetDouble(12), CultureInfo.InvariantCulture),
                PreviousFinalGrade = reader.IsDBNull(13) ? null : Convert.ToDecimal(reader.GetDouble(13), CultureInfo.InvariantCulture),
                ExpertFormulaPrediction = Convert.ToSingle(reader.GetDouble(14), CultureInfo.InvariantCulture),
                SdcaPrediction = Convert.ToSingle(reader.GetDouble(15), CultureInfo.InvariantCulture),
                FastForestPrediction = Convert.ToSingle(reader.GetDouble(16), CultureInfo.InvariantCulture),
                ActualFinalGrade = reader.IsDBNull(17) ? null : Convert.ToDecimal(reader.GetDouble(17), CultureInfo.InvariantCulture)
            });
        }
        return rows;
    }

    private static bool IsFinite(float value)
        => !float.IsNaN(value) && !float.IsInfinity(value);

    private static bool IsValidGradePrediction(float value)
        => IsFinite(value) && value >= 0f && value <= 10f;


}
