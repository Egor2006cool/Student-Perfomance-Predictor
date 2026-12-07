using Microsoft.Data.Sqlite;

namespace StudentPerformance.Web.Data;

/// <summary>
/// Compatibility data access for the current Workspace tables.
/// It deliberately uses the same SQLite file as the legacy WinForms workspace.
/// No schema reset or automatic destructive migration is performed here.
/// </summary>
public sealed class WorkspaceDb
{
    private readonly string _connectionString;
    private readonly string _databasePath;

    public WorkspaceDb(IConfiguration configuration)
    {
        var configured = configuration.GetConnectionString("Workspace");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var parsed = new SqliteConnectionStringBuilder(configured);
            _databasePath = parsed.DataSource;
            parsed.Mode = SqliteOpenMode.ReadWrite;
            parsed.ForeignKeys = true;
            parsed.DefaultTimeout = 10;
            _connectionString = parsed.ToString();
            return;
        }

        var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        _databasePath = Path.Combine(appData, "StudentPerformancePredictor", "students.db");

        var builder = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWrite,
            Cache = SqliteCacheMode.Shared,
            ForeignKeys = true,
            DefaultTimeout = 10
        };
        _connectionString = builder.ToString();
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

    public DatabaseStatus GetDatabaseStatus()
    {
        var status = new DatabaseStatus
        {
            Exists = File.Exists(_databasePath),
            DisplayPath = _databasePath
        };

        if (!status.Exists)
        {
            status.Message = "Файл базы данных не найден. Запустите прежнюю настольную программу один раз, чтобы она создала учебную структуру.";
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
    'WorkspaceCategories', 'WorkspaceTaskTemplates', 'WorkspaceJournals'
  );";
            var found = Convert.ToInt32(command.ExecuteScalar());
            status.Ready = found == 9;
            status.Message = status.Ready
                ? "Подключена существующая учебная база данных."
                : "Файл найден, но в нём отсутствует часть таблиц кабинета преподавателя. Схема не изменялась.";
        }
        catch (Exception ex)
        {
            status.Message = "Не удалось открыть базу данных: " + ex.Message;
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
SELECT g.Id, g.Code, g.Name, COUNT(DISTINCT m.StudentId)
FROM WorkspaceGroups g
LEFT JOIN WorkspaceGroupMemberships m ON m.GroupId = g.Id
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
       COUNT(DISTINCT m.StudentId),
       CASE WHEN j.SettingsMode = 1 THEN 'Независимые' ELSE 'Общие' END
FROM WorkspaceJournals j
JOIN WorkspaceDisciplines d ON d.Id = j.DisciplineId
JOIN WorkspaceGroups g ON g.Id = j.GroupId
JOIN WorkspaceStudyPeriods p ON p.Id = j.StudyPeriodId
JOIN WorkspaceAcademicYears y ON y.Id = p.AcademicYearId
LEFT JOIN WorkspaceGroupMemberships m ON m.GroupId = j.GroupId AND m.StudyPeriodId = j.StudyPeriodId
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

    public void CreateGroup(string code, string name)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO WorkspaceGroups(Code, Name, CreatedAt) VALUES(@code, @name, @created);";
        command.Parameters.AddWithValue("@code", code.Trim());
        command.Parameters.AddWithValue("@name", name.Trim());
        command.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        command.ExecuteNonQuery();
    }

    public void AddStudentToGroup(string fullName, int groupId, int periodId, bool reuseExisting)
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        string? studentId = null;

        if (reuseExisting)
        {
            using var find = connection.CreateCommand();
            find.Transaction = transaction;
            find.CommandText = "SELECT Id FROM WorkspaceStudents WHERE FullName = @name COLLATE NOCASE LIMIT 1;";
            find.Parameters.AddWithValue("@name", fullName.Trim());
            var value = find.ExecuteScalar();
            if (value is not null && value != DBNull.Value) studentId = Convert.ToString(value);
        }

        if (string.IsNullOrWhiteSpace(studentId))
        {
            studentId = Guid.NewGuid().ToString("D");
            using var insert = connection.CreateCommand();
            insert.Transaction = transaction;
            insert.CommandText = "INSERT INTO WorkspaceStudents(Id, FullName, CreatedAt) VALUES(@id, @name, @created);";
            insert.Parameters.AddWithValue("@id", studentId);
            insert.Parameters.AddWithValue("@name", fullName.Trim());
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
            var oldGroupId = Convert.ToInt32(previousGroup);
            if (oldGroupId == groupId)
                throw new InvalidOperationException("Этот студент уже состоит в выбранной группе за указанный учебный период.");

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
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO WorkspaceAcademicYears(Name, StartDate, EndDate, CreatedAt) VALUES(@name, @start, @end, @created);";
        command.Parameters.AddWithValue("@name", name.Trim());
        command.Parameters.AddWithValue("@start", start.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("@end", end.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        command.ExecuteNonQuery();
    }

    public void CreateStudyPeriod(int yearId, string name, DateTime start, DateTime end)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO WorkspaceStudyPeriods(AcademicYearId, Name, StartDate, EndDate, CreatedAt) VALUES(@year, @name, @start, @end, @created);";
        command.Parameters.AddWithValue("@year", yearId);
        command.Parameters.AddWithValue("@name", name.Trim());
        command.Parameters.AddWithValue("@start", start.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("@end", end.ToString("yyyy-MM-dd"));
        command.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        command.ExecuteNonQuery();
    }

    public void CreateDiscipline(string name, string description)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO WorkspaceDisciplines(Name, Description, CreatedAt) VALUES(@name, @description, @created);";
        command.Parameters.AddWithValue("@name", name.Trim());
        command.Parameters.AddWithValue("@description", description.Trim());
        command.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        command.ExecuteNonQuery();
    }

    public void CreateCategory(int disciplineId, string name)
    {
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = "INSERT INTO WorkspaceCategories(DisciplineId, Name, CreatedAt) VALUES(@discipline, @name, @created);";
        command.Parameters.AddWithValue("@discipline", disciplineId);
        command.Parameters.AddWithValue("@name", name.Trim());
        command.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        command.ExecuteNonQuery();
    }

    public void CreateTaskTemplate(int disciplineId, int categoryId, string title, string description, int importance)
    {
        if (importance is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(importance), "Важность должна быть от 1 до 100.");
        using var connection = Open();
        using var command = connection.CreateCommand();
        command.CommandText = @"
INSERT INTO WorkspaceTaskTemplates(DisciplineId, CategoryId, Title, Description, DefaultImportance, CreatedAt)
SELECT @discipline, @category, @title, @description, @importance, @created
WHERE EXISTS (SELECT 1 FROM WorkspaceCategories WHERE Id = @category AND DisciplineId = @discipline AND IsArchived = 0);";
        command.Parameters.AddWithValue("@discipline", disciplineId);
        command.Parameters.AddWithValue("@category", categoryId);
        command.Parameters.AddWithValue("@title", title.Trim());
        command.Parameters.AddWithValue("@description", description.Trim());
        command.Parameters.AddWithValue("@importance", importance);
        command.Parameters.AddWithValue("@created", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Выбранная категория не относится к этой дисциплине или уже архивирована.");
    }
}
