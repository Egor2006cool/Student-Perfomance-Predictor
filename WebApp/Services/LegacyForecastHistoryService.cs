using System.Globalization;
using Microsoft.Data.Sqlite;
using StudentPerformance.Web.Data;
using StudentPerformancePredictor.Services;

namespace StudentPerformance.Web.Services;

public sealed class LegacyPairedForecastRow
{
    public int Id { get; set; }
    public string CreatedAt { get; set; } = "";
    public float AttendanceRate { get; set; }
    public decimal CurrentAverageGrade { get; set; }
    public float AssignmentCompletionRate { get; set; }
    public float OnTimeCompletionRate { get; set; }
    public decimal? PreviousFinalGrade { get; set; }
    public float ExpertFormulaPrediction { get; set; }
    public float SdcaPrediction { get; set; }
    public float FastForestPrediction { get; set; }
    public decimal? ActualFinalGrade { get; set; }
}

/// <summary>
/// Read/write access to the prediction history created by the former WinForms workflow.
/// It deliberately keeps the legacy table and rows in place.
/// </summary>
public sealed class LegacyForecastHistoryService
{
    private readonly string _connectionString;

    public LegacyForecastHistoryService(IConfiguration configuration)
    {
        var configured = configuration.GetConnectionString("Workspace");
        if (!string.IsNullOrWhiteSpace(configured))
        {
            var parsed = new SqliteConnectionStringBuilder(configured)
            {
                Mode = SqliteOpenMode.ReadWriteCreate,
                ForeignKeys = true,
                DefaultTimeout = 10
            };
            _connectionString = parsed.ToString();
        }
        else
        {
            var path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "StudentPerformancePredictor",
                "students.db");
            var builder = new SqliteConnectionStringBuilder
            {
                DataSource = path,
                Mode = SqliteOpenMode.ReadWriteCreate,
                ForeignKeys = true,
                DefaultTimeout = 10
            };
            _connectionString = builder.ToString();
        }
    }

    public List<LegacyForecastHistoryRow> GetRecords(string? search = null)
    {
        var rows = new List<LegacyForecastHistoryRow>();
        using var connection = Open();
        if (!TableExists(connection, "Students"))
            return rows;

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT Id, StudentName, CreatedAt, Algorithm, PredictedGPA,
       ModelR2, ModelMAE, ModelRMSE, CurrentAverageGrade,
       TotalClasses, Absences, AssignmentCompletion, OnTimeCompletion,
       PreviousGrade, HasPreviousFinalGrade, HasActualFinalGrade,
       ActualFinalGrade, ActualFinalGradeRecordedAt, Conclusion
FROM Students
ORDER BY Id DESC;";
        using var reader = command.ExecuteReader();
        string normalizedSearch = (search ?? "").Trim();

        while (reader.Read())
        {
            int id = reader.GetInt32(0);
            string storedName = reader.IsDBNull(1) ? "" : reader.GetString(1);
            string name;
            bool nameUnavailable = false;
            try
            {
                name = StudentNameProtector.Unprotect(storedName);
                if (string.IsNullOrWhiteSpace(name))
                    name = "Студент";
            }
            catch
            {
                name = $"Студент №{id} (имя недоступно)";
                nameUnavailable = true;
            }

            var row = new LegacyForecastHistoryRow
            {
                Id = id,
                StudentName = name,
                NameUnavailable = nameUnavailable,
                CreatedAt = ReadString(reader, 2),
                AlgorithmValue = ReadInt(reader, 3),
                AlgorithmName = GetAlgorithmName(ReadInt(reader, 3)),
                PredictedGrade = ReadDecimal(reader, 4),
                ModelR2 = ReadDecimal(reader, 5),
                ModelMAE = ReadDecimal(reader, 6),
                ModelRMSE = ReadDecimal(reader, 7),
                CurrentAverageGrade = ReadDecimal(reader, 8),
                TotalClasses = ReadInt(reader, 9),
                Absences = ReadDecimal(reader, 10),
                AssignmentCompletion = ReadDecimal(reader, 11),
                OnTimeCompletion = ReadDecimal(reader, 12),
                PreviousGrade = ReadInt(reader, 14) == 1 ? ReadDecimal(reader, 13) : null,
                HasActualFinalGrade = ReadInt(reader, 15) == 1,
                ActualFinalGrade = ReadInt(reader, 15) == 1 ? ReadDecimal(reader, 16) : null,
                ActualFinalGradeRecordedAt = ReadString(reader, 17),
                Conclusion = ReadString(reader, 18)
            };

            if (normalizedSearch.Length == 0
                || row.StudentName.Contains(normalizedSearch, StringComparison.CurrentCultureIgnoreCase)
                || row.CreatedAt.Contains(normalizedSearch, StringComparison.CurrentCultureIgnoreCase)
                || row.AlgorithmName.Contains(normalizedSearch, StringComparison.CurrentCultureIgnoreCase))
            {
                rows.Add(row);
            }
        }

        return rows;
    }

    public List<LegacyPairedForecastRow> GetPairedForecasts()
    {
        var rows = new List<LegacyPairedForecastRow>();
        using var connection = Open();
        if (!TableExists(connection, "PairedForecasts"))
            return rows;

        using var command = connection.CreateCommand();
        command.CommandText = @"
SELECT Id, CreatedAt, TotalClasses, Absences, CurrentAverageGrade,
       AssignmentCompletion, OnTimeCompletion, HasPreviousFinalGrade,
       PreviousGrade, ExpertFormulaPrediction, SDCAPrediction,
       FastForestPrediction, HasActualFinalGrade, ActualFinalGrade
FROM PairedForecasts
ORDER BY CreatedAt, Id;";
        using var reader = command.ExecuteReader();

        while (reader.Read())
        {
            int totalClasses = ReadInt(reader, 2);
            decimal absences = ReadDecimal(reader, 3);
            float attendanceRate = totalClasses > 0
                ? (float)Math.Clamp((totalClasses - (double)absences) / totalClasses * 100d, 0d, 100d)
                : 0f;
            bool hasPreviousGrade = ReadInt(reader, 7) == 1;
            bool hasActualGrade = ReadInt(reader, 12) == 1;

            rows.Add(new LegacyPairedForecastRow
            {
                Id = ReadInt(reader, 0),
                CreatedAt = ReadString(reader, 1),
                AttendanceRate = attendanceRate,
                CurrentAverageGrade = ReadDecimal(reader, 4),
                AssignmentCompletionRate = (float)ReadDecimal(reader, 5),
                OnTimeCompletionRate = (float)ReadDecimal(reader, 6),
                PreviousFinalGrade = hasPreviousGrade ? ReadDecimal(reader, 8) : null,
                ExpertFormulaPrediction = (float)ReadDecimal(reader, 9),
                SdcaPrediction = (float)ReadDecimal(reader, 10),
                FastForestPrediction = (float)ReadDecimal(reader, 11),
                ActualFinalGrade = hasActualGrade ? ReadDecimal(reader, 13) : null
            });
        }

        return rows;
    }

    public void RecordActualGrade(int id, decimal actualGrade)
    {
        if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
        if (actualGrade < 0m || actualGrade > 10m || decimal.Round(actualGrade, 2) != actualGrade)
            throw new InvalidOperationException("Фактическая оценка должна быть от 0 до 10 и содержать не более двух знаков после запятой.");

        using var connection = Open();
        EnsureLegacyTable(connection);
        using var command = connection.CreateCommand();
        command.CommandText = @"
UPDATE Students
SET HasActualFinalGrade = 1,
    ActualFinalGrade = @grade,
    ActualFinalGradeRecordedAt = @recorded
WHERE Id = @id;";
        command.Parameters.AddWithValue("@grade", Convert.ToDouble(actualGrade, CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@recorded", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
        command.Parameters.AddWithValue("@id", id);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Старая запись прогноза не найдена.");
    }

    public void ClearActualGrade(int id)
    {
        if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
        using var connection = Open();
        EnsureLegacyTable(connection);
        using var command = connection.CreateCommand();
        command.CommandText = @"
UPDATE Students
SET HasActualFinalGrade = 0,
    ActualFinalGrade = 0,
    ActualFinalGradeRecordedAt = ''
WHERE Id = @id;";
        command.Parameters.AddWithValue("@id", id);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Старая запись прогноза не найдена.");
    }

    public void Delete(int id)
    {
        if (id <= 0) throw new ArgumentOutOfRangeException(nameof(id));
        using var connection = Open();
        EnsureLegacyTable(connection);
        using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Students WHERE Id = @id;";
        command.Parameters.AddWithValue("@id", id);
        if (command.ExecuteNonQuery() != 1)
            throw new InvalidOperationException("Старая запись прогноза не найдена.");
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 10000;";
        command.ExecuteNonQuery();
        return connection;
    }

    private static bool TableExists(SqliteConnection connection, string tableName)
    {
        using var command = connection.CreateCommand();
        command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=@name;";
        command.Parameters.AddWithValue("@name", tableName);
        return Convert.ToInt32(command.ExecuteScalar(), CultureInfo.InvariantCulture) > 0;
    }

    private static void EnsureLegacyTable(SqliteConnection connection)
    {
        if (!TableExists(connection, "Students"))
            throw new InvalidOperationException("История прогнозов прежней настольной версии отсутствует в этой базе данных.");
    }

    private static int ReadInt(SqliteDataReader reader, int ordinal)
        => reader.IsDBNull(ordinal) ? 0 : Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static decimal ReadDecimal(SqliteDataReader reader, int ordinal)
        => reader.IsDBNull(ordinal) ? 0m : Convert.ToDecimal(reader.GetValue(ordinal), CultureInfo.InvariantCulture);

    private static string ReadString(SqliteDataReader reader, int ordinal)
        => reader.IsDBNull(ordinal) ? "" : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture) ?? "";

    private static string GetAlgorithmName(int value) => value switch
    {
        0 => "Экспертная формула",
        1 => "SDCA",
        2 => "FastForest",
        _ => "Неизвестный алгоритм"
    };
}
