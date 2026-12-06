﻿using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using StudentPerformancePredictor.Models;

namespace StudentPerformancePredictor.Services
{
    public class DatabaseService
    {
        private readonly string _dbPath;
        private readonly string _connectionString;

        public DatabaseService()
        {
            _dbPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "StudentPerformancePredictor",
                "students.db");

            Directory.CreateDirectory(Path.GetDirectoryName(_dbPath));
            _connectionString = $"Data Source={_dbPath};";
            MigrateDatabase();
        }

        /// <summary>
        /// Создаёт таблицу при первом запуске и безопасно добавляет новые столбцы
        /// в уже существующую таблицу. Существующие записи не удаляются.
        /// </summary>
        private void MigrateDatabase()
        {
            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        CREATE TABLE IF NOT EXISTS Students (
                            Id                      INTEGER PRIMARY KEY AUTOINCREMENT,
                            StudentName             TEXT    NOT NULL DEFAULT '',
                            CreatedAt               TEXT    NOT NULL DEFAULT '',
                            Absences                REAL    NOT NULL DEFAULT 0,
                            PreviousGrade           REAL    NOT NULL DEFAULT 0,
                            AssignmentCompletion    REAL    NOT NULL DEFAULT 0,
                            OnTimeCompletion        REAL    NOT NULL DEFAULT 0,
                            Conferences             REAL    NOT NULL DEFAULT 0,
                            SocialActivity          REAL    NOT NULL DEFAULT 0,
                            SleepHours              REAL    NOT NULL DEFAULT 0,
                            FamilySupport           REAL    NOT NULL DEFAULT 0,
                            Motivation              REAL    NOT NULL DEFAULT 0,
                            UsePreviousGrade        INTEGER NOT NULL DEFAULT 1,
                            UseAssignmentCompletion INTEGER NOT NULL DEFAULT 1,
                            UseOnTimeCompletion     INTEGER NOT NULL DEFAULT 1,
                            UseConferences          INTEGER NOT NULL DEFAULT 1,
                            UseSocialActivity       INTEGER NOT NULL DEFAULT 1,
                            UseSleepHours           INTEGER NOT NULL DEFAULT 1,
                            UseFamilySupport        INTEGER NOT NULL DEFAULT 1,
                            UseMotivation           INTEGER NOT NULL DEFAULT 1,
                            PredictedGPA            REAL    NOT NULL DEFAULT 0,
                            ModelR2                 REAL    NOT NULL DEFAULT 0,
                            ModelMAE                REAL    NOT NULL DEFAULT 0,
                            Conclusion              TEXT    NOT NULL DEFAULT '',
                            TotalClasses            INTEGER NOT NULL DEFAULT 0,
                            CurrentAverageGrade     REAL    NOT NULL DEFAULT 0,
                            HasPreviousFinalGrade   INTEGER NOT NULL DEFAULT 1,
                            Algorithm               INTEGER NOT NULL DEFAULT 0,
                            ModelRMSE               REAL    NOT NULL DEFAULT 0,
                            HasActualFinalGrade     INTEGER NOT NULL DEFAULT 0,
                            ActualFinalGrade        REAL    NOT NULL DEFAULT 0,
                            ActualFinalGradeRecordedAt TEXT NOT NULL DEFAULT ''
                        );";
                    cmd.ExecuteNonQuery();
                }

                // Отдельная таблица для попарного сравнения алгоритмов.
                // Одна строка содержит один набор входных данных, три прогноза
                // и одну общую фактическую оценку. Таблица Students не изменяется.
                using (var pairedCmd = conn.CreateCommand())
                {
                    pairedCmd.CommandText = @"
                        CREATE TABLE IF NOT EXISTS PairedForecasts (
                            Id                          INTEGER PRIMARY KEY AUTOINCREMENT,
                            CreatedAt                   TEXT    NOT NULL DEFAULT '',
                            StudentName                 TEXT    NOT NULL DEFAULT '',
                            TotalClasses                INTEGER NOT NULL DEFAULT 0,
                            Absences                    REAL    NOT NULL DEFAULT 0,
                            CurrentAverageGrade         REAL    NOT NULL DEFAULT 0,
                            AssignmentCompletion        REAL    NOT NULL DEFAULT 0,
                            OnTimeCompletion            REAL    NOT NULL DEFAULT 0,
                            HasPreviousFinalGrade       INTEGER NOT NULL DEFAULT 0,
                            PreviousGrade               REAL    NOT NULL DEFAULT 0,
                            Conferences                 REAL    NOT NULL DEFAULT 0,
                            SocialActivity              REAL    NOT NULL DEFAULT 0,
                            SleepHours                  REAL    NOT NULL DEFAULT 0,
                            FamilySupport               REAL    NOT NULL DEFAULT 0,
                            Motivation                  REAL    NOT NULL DEFAULT 0,
                            UsePreviousGrade            INTEGER NOT NULL DEFAULT 1,
                            UseAssignmentCompletion     INTEGER NOT NULL DEFAULT 1,
                            UseOnTimeCompletion         INTEGER NOT NULL DEFAULT 1,
                            UseConferences              INTEGER NOT NULL DEFAULT 1,
                            UseSocialActivity           INTEGER NOT NULL DEFAULT 1,
                            UseSleepHours               INTEGER NOT NULL DEFAULT 1,
                            UseFamilySupport            INTEGER NOT NULL DEFAULT 1,
                            UseMotivation               INTEGER NOT NULL DEFAULT 1,
                            ExpertFormulaPrediction     REAL    NOT NULL DEFAULT 0,
                            SDCAPrediction              REAL    NOT NULL DEFAULT 0,
                            FastForestPrediction        REAL    NOT NULL DEFAULT 0,
                            HasActualFinalGrade         INTEGER NOT NULL DEFAULT 0,
                            ActualFinalGrade            REAL    NOT NULL DEFAULT 0,
                            ActualFinalGradeRecordedAt  TEXT    NOT NULL DEFAULT ''
                        );

                        CREATE INDEX IF NOT EXISTS IX_PairedForecasts_ActualGrade
                        ON PairedForecasts (HasActualFinalGrade, Id);";
                    pairedCmd.ExecuteNonQuery();
                }

                // Миграция баз, созданных предыдущими версиями приложения.
                // ALTER TABLE добавляет только отсутствующие столбцы и сохраняет строки.
                EnsureColumn(conn, "TotalClasses", "INTEGER NOT NULL DEFAULT 0");
                EnsureColumn(conn, "CurrentAverageGrade", "REAL NOT NULL DEFAULT 0");
                EnsureColumn(conn, "HasPreviousFinalGrade", "INTEGER NOT NULL DEFAULT 1");
                EnsureColumn(conn, "Algorithm", "INTEGER NOT NULL DEFAULT 0");
                EnsureColumn(conn, "ModelRMSE", "REAL NOT NULL DEFAULT 0");

                // Фактическая оценка относится к уже сохранённому прогнозу.
                // Для старых записей она считается ещё не внесённой.
                EnsureColumn(conn, "HasActualFinalGrade", "INTEGER NOT NULL DEFAULT 0");
                EnsureColumn(conn, "ActualFinalGrade", "REAL NOT NULL DEFAULT 0");
                EnsureColumn(conn, "ActualFinalGradeRecordedAt", "TEXT NOT NULL DEFAULT ''");

                // Переводим ранее сохранённые имена на защиту DPAPI.
                // Обе таблицы мигрируют в одной транзакции.
                using (var transaction = conn.BeginTransaction())
                {
                    EncryptLegacyStudentNames(conn, transaction, "Students");
                    EncryptLegacyStudentNames(conn, transaction, "PairedForecasts");
                    transaction.Commit();
                }
            }
        }

        private static void EncryptLegacyStudentNames(
            SqliteConnection conn,
            SqliteTransaction transaction,
            string tableName)
        {
            if (tableName != "Students" && tableName != "PairedForecasts")
                throw new ArgumentOutOfRangeException("tableName");

            var pendingNames = new List<KeyValuePair<int, string>>();
            using (var select = conn.CreateCommand())
            {
                select.Transaction = transaction;
                select.CommandText = "SELECT Id, StudentName FROM " + tableName + ";";
                using (var reader = select.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        int id = Convert.ToInt32(reader.GetValue(0), CultureInfo.InvariantCulture);
                        string name = reader.IsDBNull(1) ? string.Empty : reader.GetString(1);
                        if (!StudentNameProtector.IsProtected(name))
                            pendingNames.Add(new KeyValuePair<int, string>(id, name));
                    }
                }
            }

            foreach (KeyValuePair<int, string> item in pendingNames)
            {
                using (var update = conn.CreateCommand())
                {
                    update.Transaction = transaction;
                    update.CommandText = "UPDATE " + tableName +
                        " SET StudentName = @name WHERE Id = @id;";
                    update.Parameters.AddWithValue("@name", StudentNameProtector.Protect(item.Value));
                    update.Parameters.AddWithValue("@id", item.Key);
                    update.ExecuteNonQuery();
                }
            }
        }

        private static void EnsureColumn(
            SqliteConnection conn,
            string columnName,
            string columnDefinition)
        {
            bool exists = false;

            using (var check = conn.CreateCommand())
            {
                check.CommandText = "PRAGMA table_info(Students);";
                using (var reader = check.ExecuteReader())
                {
                    while (reader.Read())
                    {
                        if (string.Equals(
                            reader.GetString(1),
                            columnName,
                            StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }
                }
            }

            if (!exists)
            {
                using (var alter = conn.CreateCommand())
                {
                    // Имена и определения передаются только из вызовов внутри этого класса.
                    alter.CommandText =
                        $"ALTER TABLE Students ADD COLUMN {columnName} {columnDefinition};";
                    alter.ExecuteNonQuery();
                }
            }
        }

        // Сохранение нового прогноза.
        // Фактическая оценка намеренно не задаётся: она появится позднее.
        public void SaveStudent(
            StudentInput input,
            PredictionResult result,
            string conclusion)
        {
            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        INSERT INTO Students (
                            StudentName, CreatedAt,
                            Absences, PreviousGrade, AssignmentCompletion,
                            OnTimeCompletion, Conferences, SocialActivity,
                            SleepHours, FamilySupport, Motivation,
                            UsePreviousGrade, UseAssignmentCompletion,
                            UseOnTimeCompletion, UseConferences,
                            UseSocialActivity, UseSleepHours,
                            UseFamilySupport, UseMotivation,
                            PredictedGPA, ModelR2, ModelMAE, Conclusion,
                            TotalClasses, CurrentAverageGrade,
                            HasPreviousFinalGrade, Algorithm, ModelRMSE
                        ) VALUES (
                            @name, @date,
                            @abs, @prev, @assign,
                            @ontime, @conf, @social,
                            @sleep, @family, @motiv,
                            @usePrev, @useAssign,
                            @useOntime, @useConf,
                            @useSocial, @useSleep,
                            @useFamily, @useMotiv,
                            @gpa, @r2, @mae, @conclusion,
                            @totalClasses, @currentAverageGrade,
                            @hasPreviousGrade, @algorithm, @rmse
                        );";

                    AddParams(cmd, input, result, conclusion);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        // Обновление существующего прогноза.
        // Поля фактической оценки здесь не обновляются, чтобы не потерять уже внесённый результат.
        public void UpdateStudent(
            int id,
            StudentInput input,
            PredictionResult result,
            string conclusion)
        {
            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        UPDATE Students SET
                            StudentName             = @name,
                            Absences                = @abs,
                            PreviousGrade           = @prev,
                            AssignmentCompletion    = @assign,
                            OnTimeCompletion        = @ontime,
                            Conferences             = @conf,
                            SocialActivity          = @social,
                            SleepHours              = @sleep,
                            FamilySupport           = @family,
                            Motivation              = @motiv,
                            UsePreviousGrade        = @usePrev,
                            UseAssignmentCompletion = @useAssign,
                            UseOnTimeCompletion     = @useOntime,
                            UseConferences          = @useConf,
                            UseSocialActivity       = @useSocial,
                            UseSleepHours           = @useSleep,
                            UseFamilySupport        = @useFamily,
                            UseMotivation           = @useMotiv,
                            PredictedGPA            = @gpa,
                            ModelR2                 = @r2,
                            ModelMAE                = @mae,
                            Conclusion              = @conclusion,
                            TotalClasses            = @totalClasses,
                            CurrentAverageGrade     = @currentAverageGrade,
                            HasPreviousFinalGrade   = @hasPreviousGrade,
                            Algorithm               = @algorithm,
                            ModelRMSE               = @rmse
                        WHERE Id = @id
                          AND HasActualFinalGrade = 0;";

                    AddParams(cmd, input, result, conclusion);
                    cmd.Parameters.AddWithValue("@id", id);
                    int affected = cmd.ExecuteNonQuery();
                    if (affected == 0)
                    {
                        // Условие в самом UPDATE защищает запись даже при одновременном
                        // внесении фактической оценки из другого окна или потока.
                        using (var check = conn.CreateCommand())
                        {
                            check.CommandText =
                                "SELECT HasActualFinalGrade FROM Students WHERE Id = @id;";
                            check.Parameters.AddWithValue("@id", id);
                            object actualGradeFlag = check.ExecuteScalar();

                            if (actualGradeFlag == null || actualGradeFlag == DBNull.Value)
                            {
                                throw new InvalidOperationException(
                                    "Запись для обновления не найдена.");
                            }

                            if (Convert.ToInt32(actualGradeFlag, CultureInfo.InvariantCulture) == 1)
                            {
                                throw new InvalidOperationException(
                                    "Нельзя изменить исходный прогноз: для этой записи уже внесена " +
                                    "фактическая итоговая оценка. Исправление фактической оценки " +
                                    "доступно отдельно, без изменения прогноза.");
                            }
                        }

                        throw new InvalidOperationException(
                            "Не удалось обновить запись. Возможно, она была удалена.");
                    }
                }
            }
        }

        private void AddParams(
            SqliteCommand cmd,
            StudentInput input,
            PredictionResult result,
            string conclusion)
        {
            if (input == null)
                throw new ArgumentNullException("input");
            if (result == null)
                throw new ArgumentNullException("result");

            var settings = input.Settings ?? new FieldSettings();

            cmd.Parameters.AddWithValue("@name", StudentNameProtector.Protect(
                string.IsNullOrWhiteSpace(input.StudentName) ? "Студент" : input.StudentName));
            cmd.Parameters.AddWithValue("@date", DateTime.Now.ToString(
                "dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture));
            cmd.Parameters.AddWithValue("@abs", input.Absences);
            cmd.Parameters.AddWithValue("@prev", input.PreviousGrade);
            cmd.Parameters.AddWithValue("@assign", input.AssignmentCompletion);
            cmd.Parameters.AddWithValue("@ontime", input.OnTimeCompletion);
            cmd.Parameters.AddWithValue("@conf", input.Conferences);
            cmd.Parameters.AddWithValue("@social", input.SocialActivity);
            cmd.Parameters.AddWithValue("@sleep", input.SleepHours);
            cmd.Parameters.AddWithValue("@family", input.FamilySupport);
            cmd.Parameters.AddWithValue("@motiv", input.Motivation);

            cmd.Parameters.AddWithValue("@usePrev", settings.UsePreviousGrade ? 1 : 0);
            cmd.Parameters.AddWithValue("@useAssign", settings.UseAssignmentCompletion ? 1 : 0);
            cmd.Parameters.AddWithValue("@useOntime", settings.UseOnTimeCompletion ? 1 : 0);
            cmd.Parameters.AddWithValue("@useConf", settings.UseConferences ? 1 : 0);
            cmd.Parameters.AddWithValue("@useSocial", settings.UseSocialActivity ? 1 : 0);
            cmd.Parameters.AddWithValue("@useSleep", settings.UseSleepHours ? 1 : 0);
            cmd.Parameters.AddWithValue("@useFamily", settings.UseFamilySupport ? 1 : 0);
            cmd.Parameters.AddWithValue("@useMotiv", settings.UseMotivation ? 1 : 0);

            cmd.Parameters.AddWithValue("@gpa", result.PredictedGPA);
            cmd.Parameters.AddWithValue("@r2", result.ModelR2);
            cmd.Parameters.AddWithValue("@mae", result.ModelMAE);
            cmd.Parameters.AddWithValue("@conclusion", conclusion ?? string.Empty);

            cmd.Parameters.AddWithValue("@totalClasses", input.TotalClasses);
            cmd.Parameters.AddWithValue("@currentAverageGrade", input.CurrentAverageGrade);
            cmd.Parameters.AddWithValue("@hasPreviousGrade", input.HasPreviousFinalGrade ? 1 : 0);
            cmd.Parameters.AddWithValue("@algorithm", (int)result.Algorithm);
            cmd.Parameters.AddWithValue("@rmse", result.ModelRMSE);
        }

        /// <summary>
        /// Сохраняет единый сравнительный случай: одни исходные данные и прогнозы
        /// всех трёх алгоритмов. Возвращает ID созданной записи.
        /// </summary>
        public int SavePairedForecast(
            StudentInput input,
            PairedPredictionSet predictions)
        {
            ValidatePairedForecastArguments(input, predictions);

            FieldSettings settings = input.Settings ?? new FieldSettings();

            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();

                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        INSERT INTO PairedForecasts (
                            CreatedAt, StudentName,
                            TotalClasses, Absences, CurrentAverageGrade,
                            AssignmentCompletion, OnTimeCompletion,
                            HasPreviousFinalGrade, PreviousGrade,
                            Conferences, SocialActivity, SleepHours,
                            FamilySupport, Motivation,
                            UsePreviousGrade, UseAssignmentCompletion,
                            UseOnTimeCompletion, UseConferences,
                            UseSocialActivity, UseSleepHours,
                            UseFamilySupport, UseMotivation,
                            ExpertFormulaPrediction, SDCAPrediction,
                            FastForestPrediction
                        ) VALUES (
                            @createdAt, @studentName,
                            @totalClasses, @absences, @currentAverageGrade,
                            @assignmentCompletion, @onTimeCompletion,
                            @hasPreviousFinalGrade, @previousGrade,
                            @conferences, @socialActivity, @sleepHours,
                            @familySupport, @motivation,
                            @usePreviousGrade, @useAssignmentCompletion,
                            @useOnTimeCompletion, @useConferences,
                            @useSocialActivity, @useSleepHours,
                            @useFamilySupport, @useMotivation,
                            @expertPrediction, @sdcaPrediction,
                            @fastForestPrediction
                        );";

                    cmd.Parameters.AddWithValue("@createdAt", DateTime.Now.ToString(
                        "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@studentName", StudentNameProtector.Protect(
                        string.IsNullOrWhiteSpace(input.StudentName) ? "Студент" : input.StudentName));
                    cmd.Parameters.AddWithValue("@totalClasses", input.TotalClasses);
                    cmd.Parameters.AddWithValue("@absences", input.Absences);
                    cmd.Parameters.AddWithValue("@currentAverageGrade", input.CurrentAverageGrade);
                    cmd.Parameters.AddWithValue("@assignmentCompletion", input.AssignmentCompletion);
                    cmd.Parameters.AddWithValue("@onTimeCompletion", input.OnTimeCompletion);
                    cmd.Parameters.AddWithValue("@hasPreviousFinalGrade", input.HasPreviousFinalGrade ? 1 : 0);
                    cmd.Parameters.AddWithValue("@previousGrade", input.PreviousGrade);
                    cmd.Parameters.AddWithValue("@conferences", input.Conferences);
                    cmd.Parameters.AddWithValue("@socialActivity", input.SocialActivity);
                    cmd.Parameters.AddWithValue("@sleepHours", input.SleepHours);
                    cmd.Parameters.AddWithValue("@familySupport", input.FamilySupport);
                    cmd.Parameters.AddWithValue("@motivation", input.Motivation);

                    cmd.Parameters.AddWithValue("@usePreviousGrade", settings.UsePreviousGrade ? 1 : 0);
                    cmd.Parameters.AddWithValue("@useAssignmentCompletion", settings.UseAssignmentCompletion ? 1 : 0);
                    cmd.Parameters.AddWithValue("@useOnTimeCompletion", settings.UseOnTimeCompletion ? 1 : 0);
                    cmd.Parameters.AddWithValue("@useConferences", settings.UseConferences ? 1 : 0);
                    cmd.Parameters.AddWithValue("@useSocialActivity", settings.UseSocialActivity ? 1 : 0);
                    cmd.Parameters.AddWithValue("@useSleepHours", settings.UseSleepHours ? 1 : 0);
                    cmd.Parameters.AddWithValue("@useFamilySupport", settings.UseFamilySupport ? 1 : 0);
                    cmd.Parameters.AddWithValue("@useMotivation", settings.UseMotivation ? 1 : 0);

                    cmd.Parameters.AddWithValue("@expertPrediction", predictions.ExpertFormula.PredictedGPA);
                    cmd.Parameters.AddWithValue("@sdcaPrediction", predictions.Sdca.PredictedGPA);
                    cmd.Parameters.AddWithValue("@fastForestPrediction", predictions.FastForest.PredictedGPA);

                    cmd.ExecuteNonQuery();
                }

                using (var idCmd = conn.CreateCommand())
                {
                    idCmd.CommandText = "SELECT last_insert_rowid();";
                    return Convert.ToInt32(idCmd.ExecuteScalar(), CultureInfo.InvariantCulture);
                }
            }
        }

        /// <summary>
        /// Вносит одну фактическую оценку для сравнительной записи.
        /// Эта оценка будет сопоставляться с прогнозами всех трёх алгоритмов.
        /// </summary>
        public void RecordPairedActualFinalGrade(int id, float actualGrade)
        {
            ValidateActualFinalGradeArguments(id, actualGrade);

            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        UPDATE PairedForecasts
                        SET HasActualFinalGrade = 1,
                            ActualFinalGrade = @actualGrade,
                            ActualFinalGradeRecordedAt = @recordedAt
                        WHERE Id = @id;";
                    cmd.Parameters.AddWithValue("@actualGrade", actualGrade);
                    cmd.Parameters.AddWithValue("@recordedAt", DateTime.Now.ToString(
                        "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@id", id);

                    if (cmd.ExecuteNonQuery() == 0)
                        throw new InvalidOperationException("Сравнительная запись не найдена.");
                }
            }
        }

        /// <summary>
        /// Удаляет фактическую оценку сравнительного случая, сохраняя три прогноза.
        /// </summary>
        public void ClearPairedActualFinalGrade(int id)
        {
            if (id <= 0)
                throw new ArgumentOutOfRangeException("id", "Идентификатор записи должен быть положительным.");

            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        UPDATE PairedForecasts
                        SET HasActualFinalGrade = 0,
                            ActualFinalGrade = 0,
                            ActualFinalGradeRecordedAt = ''
                        WHERE Id = @id;";
                    cmd.Parameters.AddWithValue("@id", id);

                    if (cmd.ExecuteNonQuery() == 0)
                        throw new InvalidOperationException("Сравнительная запись не найдена.");
                }
            }
        }

        /// <summary>
        /// Полностью удаляет сравнительный случай вместе с тремя прогнозами
        /// и связанной фактической оценкой. Используется, в частности,
        /// для удаления временных тестовых записей из исследовательской выборки.
        /// </summary>
        public void DeletePairedForecast(int id)
        {
            if (id <= 0)
                throw new ArgumentOutOfRangeException("id", "Идентификатор записи должен быть положительным.");

            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "DELETE FROM PairedForecasts WHERE Id = @id;";
                    cmd.Parameters.AddWithValue("@id", id);

                    if (cmd.ExecuteNonQuery() == 0)
                        throw new InvalidOperationException("Сравнительная запись не найдена.");
                }
            }
        }

        /// <summary>
        /// Возвращает все сравнительные случаи, начиная с последних.
        /// </summary>
        public List<PairedForecastRecord> GetAllPairedForecasts()
        {
            return GetPairedForecastsByFilter(string.Empty);
        }

        /// <summary>
        /// Возвращает сравнительные случаи с известной фактической оценкой.
        /// </summary>
        public List<PairedForecastRecord> GetEvaluatedPairedForecasts()
        {
            return GetPairedForecastsByFilter("WHERE HasActualFinalGrade = 1");
        }

        /// <summary>
        /// Возвращает сравнительные случаи, ожидающие фактическую оценку.
        /// </summary>
        public List<PairedForecastRecord> GetPendingPairedForecasts()
        {
            return GetPairedForecastsByFilter("WHERE HasActualFinalGrade = 0");
        }

        /// <summary>
        /// Возвращает один сравнительный случай по идентификатору.
        /// </summary>
        public PairedForecastRecord GetPairedForecastById(int id)
        {
            if (id <= 0)
                return null;

            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT * FROM PairedForecasts WHERE Id = @id;";
                    cmd.Parameters.AddWithValue("@id", id);
                    using (var reader = cmd.ExecuteReader())
                    {
                        if (reader.Read())
                            return ReadPairedForecastRecord(reader);
                    }
                }
            }

            return null;
        }

        private List<PairedForecastRecord> GetPairedForecastsByFilter(string filter)
        {
            var list = new List<PairedForecastRecord>();
            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    // filter формируется только из фиксированных условий внутри этого класса.
                    cmd.CommandText = "SELECT * FROM PairedForecasts " + filter + " ORDER BY Id DESC;";
                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                            list.Add(ReadPairedForecastRecord(reader));
                    }
                }
            }

            return list;
        }

        private static PairedForecastRecord ReadPairedForecastRecord(SqliteDataReader reader)
        {
            var settings = new FieldSettings
            {
                UsePreviousGrade = ReadInt(reader, "UsePreviousGrade") == 1,
                UseAssignmentCompletion = ReadInt(reader, "UseAssignmentCompletion") == 1,
                UseOnTimeCompletion = ReadInt(reader, "UseOnTimeCompletion") == 1,
                UseConferences = ReadInt(reader, "UseConferences") == 1,
                UseSocialActivity = ReadInt(reader, "UseSocialActivity") == 1,
                UseSleepHours = ReadInt(reader, "UseSleepHours") == 1,
                UseFamilySupport = ReadInt(reader, "UseFamilySupport") == 1,
                UseMotivation = ReadInt(reader, "UseMotivation") == 1
            };

            var input = new StudentInput
            {
                StudentName = StudentNameProtector.Unprotect(ReadString(reader, "StudentName")),
                TotalClasses = ReadInt(reader, "TotalClasses"),
                Absences = ReadFloat(reader, "Absences"),
                CurrentAverageGrade = ReadFloat(reader, "CurrentAverageGrade"),
                AssignmentCompletion = ReadFloat(reader, "AssignmentCompletion"),
                OnTimeCompletion = ReadFloat(reader, "OnTimeCompletion"),
                HasPreviousFinalGrade = ReadInt(reader, "HasPreviousFinalGrade") == 1,
                PreviousGrade = ReadFloat(reader, "PreviousGrade"),
                Conferences = ReadFloat(reader, "Conferences"),
                SocialActivity = ReadFloat(reader, "SocialActivity"),
                SleepHours = ReadFloat(reader, "SleepHours"),
                FamilySupport = ReadFloat(reader, "FamilySupport"),
                Motivation = ReadFloat(reader, "Motivation"),
                Settings = settings
            };

            return new PairedForecastRecord
            {
                Id = ReadInt(reader, "Id"),
                CreatedAt = ReadString(reader, "CreatedAt"),
                Input = input,
                ExpertFormulaPrediction = ReadFloat(reader, "ExpertFormulaPrediction"),
                SDCAPrediction = ReadFloat(reader, "SDCAPrediction"),
                FastForestPrediction = ReadFloat(reader, "FastForestPrediction"),
                HasActualFinalGrade = ReadInt(reader, "HasActualFinalGrade") == 1,
                ActualFinalGrade = ReadFloat(reader, "ActualFinalGrade"),
                ActualFinalGradeRecordedAt = ReadString(reader, "ActualFinalGradeRecordedAt")
            };
        }

        private static void ValidatePairedForecastArguments(
            StudentInput input,
            PairedPredictionSet predictions)
        {
            if (input == null)
                throw new ArgumentNullException("input");
            if (predictions == null || predictions.ExpertFormula == null ||
                predictions.Sdca == null || predictions.FastForest == null)
            {
                throw new ArgumentException(
                    "Для сохранения необходимы прогнозы всех трёх алгоритмов.",
                    "predictions");
            }

            ValidatePredictionResult(predictions.ExpertFormula, PredictionAlgorithm.ExpertFormula);
            ValidatePredictionResult(predictions.Sdca, PredictionAlgorithm.SDCA);
            ValidatePredictionResult(predictions.FastForest, PredictionAlgorithm.FastForest);

            if (input.TotalClasses < 0 || !IsFinite(input.Absences) ||
                !IsFinite(input.CurrentAverageGrade) ||
                !IsFinite(input.AssignmentCompletion) ||
                !IsFinite(input.OnTimeCompletion) ||
                !IsFinite(input.PreviousGrade) ||
                !IsFinite(input.Conferences) || !IsFinite(input.SocialActivity) ||
                !IsFinite(input.SleepHours) || !IsFinite(input.FamilySupport) ||
                !IsFinite(input.Motivation))
            {
                throw new ArgumentException(
                    "Исходные данные сравнительного случая содержат недопустимые числовые значения.",
                    "input");
            }
        }

        private static void ValidatePredictionResult(
            PredictionResult result,
            PredictionAlgorithm expectedAlgorithm)
        {
            if (result.Algorithm != expectedAlgorithm)
            {
                throw new ArgumentException(
                    "В наборе прогнозов нарушен порядок или тип алгоритмов.");
            }

            if (!IsFinite(result.PredictedGPA) ||
                result.PredictedGPA < 0f || result.PredictedGPA > 10f)
            {
                throw new ArgumentOutOfRangeException(
                    "predictions",
                    "Каждый прогноз должен находиться в диапазоне от 0 до 10.");
            }
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }

        // Внесение фактической итоговой оценки после завершения учебного периода.
        public void RecordActualFinalGrade(int id, float actualGrade)
        {
            ValidateActualFinalGradeArguments(id, actualGrade);

            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        UPDATE Students
                        SET HasActualFinalGrade = 1,
                            ActualFinalGrade = @actualGrade,
                            ActualFinalGradeRecordedAt = @recordedAt
                        WHERE Id = @id;";

                    cmd.Parameters.AddWithValue("@actualGrade", actualGrade);
                    cmd.Parameters.AddWithValue("@recordedAt", DateTime.Now.ToString(
                        "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture));
                    cmd.Parameters.AddWithValue("@id", id);

                    int affected = cmd.ExecuteNonQuery();
                    if (affected == 0)
                        throw new InvalidOperationException("Запись прогноза не найдена.");
                }
            }
        }

        // Удаление фактической оценки без удаления самого прогноза.
        public void ClearActualFinalGrade(int id)
        {
            if (id <= 0)
                throw new ArgumentOutOfRangeException("id", "Идентификатор записи должен быть положительным.");

            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        UPDATE Students
                        SET HasActualFinalGrade = 0,
                            ActualFinalGrade = 0,
                            ActualFinalGradeRecordedAt = ''
                        WHERE Id = @id;";
                    cmd.Parameters.AddWithValue("@id", id);

                    int affected = cmd.ExecuteNonQuery();
                    if (affected == 0)
                        throw new InvalidOperationException("Запись прогноза не найдена.");
                }
            }
        }

        private static void ValidateActualFinalGradeArguments(int id, float actualGrade)
        {
            if (id <= 0)
                throw new ArgumentOutOfRangeException("id", "Идентификатор записи должен быть положительным.");

            if (float.IsNaN(actualGrade) || float.IsInfinity(actualGrade) ||
                actualGrade < 0f || actualGrade > 10f)
            {
                throw new ArgumentOutOfRangeException(
                    "actualGrade",
                    "Фактическая итоговая оценка должна находиться в диапазоне от 0 до 10.");
            }
        }

        // Получение всех студентов.
        public List<StudentRecord> GetAllStudents()
        {
            return GetStudentsByFilter(string.Empty);
        }

        // Получение прогнозов, для которых уже внесена фактическая оценка.
        public List<StudentRecord> GetEvaluatedStudents()
        {
            return GetStudentsByFilter("WHERE HasActualFinalGrade = 1");
        }

        // Получение прогнозов, для которых фактическая оценка ещё не внесена.
        public List<StudentRecord> GetPendingActualGradeStudents()
        {
            return GetStudentsByFilter("WHERE HasActualFinalGrade = 0");
        }

        private List<StudentRecord> GetStudentsByFilter(string filter)
        {
            var list = new List<StudentRecord>();
            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    // filter формируется только из фиксированных условий внутри этого класса.
                    cmd.CommandText = "SELECT * FROM Students " + filter + " ORDER BY Id DESC;";
                    using (var reader = cmd.ExecuteReader())
                    {
                        while (reader.Read())
                            list.Add(ReadRecord(reader));
                    }
                }
            }
            return list;
        }

        // Поиск выполняется после расшифрования имени, потому что SQLite хранит его
        // в DPAPI-виде и не может выполнить LIKE по исходной строке.
        public List<StudentRecord> SearchStudents(string query)
        {
            string normalizedQuery = (query ?? string.Empty).Trim();
            List<StudentRecord> allRecords = GetAllStudents();

            if (normalizedQuery.Length == 0)
                return allRecords;

            var matches = new List<StudentRecord>();
            foreach (StudentRecord record in allRecords)
            {
                string name = record.StudentName ?? string.Empty;
                if (name.IndexOf(
                    normalizedQuery,
                    StringComparison.CurrentCultureIgnoreCase) >= 0)
                {
                    matches.Add(record);
                }
            }

            return matches;
        }

        // Получение одного студента по Id.
        public StudentRecord GetById(int id)
        {
            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "SELECT * FROM Students WHERE Id = @id;";
                    cmd.Parameters.AddWithValue("@id", id);
                    using (var reader = cmd.ExecuteReader())
                    {
                        if (reader.Read())
                            return ReadRecord(reader);
                    }
                }
            }
            return null;
        }

        // Удаление студента.
        public void DeleteStudent(int id)
        {
            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = "DELETE FROM Students WHERE Id = @id;";
                    cmd.Parameters.AddWithValue("@id", id);
                    cmd.ExecuteNonQuery();
                }
            }
        }

        // Статистика. Пустая таблица обрабатывается без попытки читать NULL как число.
        public (int Total, float AvgGPA, float MaxGPA, float MinGPA) GetStatistics()
        {
            using (var conn = new SqliteConnection(_connectionString))
            {
                conn.Open();
                using (var cmd = conn.CreateCommand())
                {
                    cmd.CommandText = @"
                        SELECT COUNT(*) AS Total,
                               AVG(PredictedGPA) AS AvgGPA,
                               MAX(PredictedGPA) AS MaxGPA,
                               MIN(PredictedGPA) AS MinGPA
                        FROM Students;";

                    using (var reader = cmd.ExecuteReader())
                    {
                        if (reader.Read())
                        {
                            int total = ReadInt(reader, "Total");
                            float average = ReadFloat(reader, "AvgGPA");
                            float maximum = ReadFloat(reader, "MaxGPA");
                            float minimum = ReadFloat(reader, "MinGPA");
                            return (total, average, maximum, minimum);
                        }
                    }
                }
            }
            return (0, 0f, 0f, 0f);
        }

        // Чтение записи по именам столбцов, а не по фиксированным позициям.
        private StudentRecord ReadRecord(SqliteDataReader reader)
        {
            return new StudentRecord
            {
                Id = ReadInt(reader, "Id"),
                StudentName = StudentNameProtector.Unprotect(ReadString(reader, "StudentName")),
                CreatedAt = ReadString(reader, "CreatedAt"),

                TotalClasses = ReadInt(reader, "TotalClasses"),
                Absences = ReadFloat(reader, "Absences"),
                CurrentAverageGrade = ReadFloat(reader, "CurrentAverageGrade"),
                PreviousGrade = ReadFloat(reader, "PreviousGrade"),
                HasPreviousFinalGrade = ReadInt(reader, "HasPreviousFinalGrade") == 1,
                AssignmentCompletion = ReadFloat(reader, "AssignmentCompletion"),
                OnTimeCompletion = ReadFloat(reader, "OnTimeCompletion"),
                Conferences = ReadFloat(reader, "Conferences"),
                SocialActivity = ReadFloat(reader, "SocialActivity"),
                SleepHours = ReadFloat(reader, "SleepHours"),
                FamilySupport = ReadFloat(reader, "FamilySupport"),
                Motivation = ReadFloat(reader, "Motivation"),

                UsePreviousGrade = ReadInt(reader, "UsePreviousGrade") == 1,
                UseAssignmentCompletion = ReadInt(reader, "UseAssignmentCompletion") == 1,
                UseOnTimeCompletion = ReadInt(reader, "UseOnTimeCompletion") == 1,
                UseConferences = ReadInt(reader, "UseConferences") == 1,
                UseSocialActivity = ReadInt(reader, "UseSocialActivity") == 1,
                UseSleepHours = ReadInt(reader, "UseSleepHours") == 1,
                UseFamilySupport = ReadInt(reader, "UseFamilySupport") == 1,
                UseMotivation = ReadInt(reader, "UseMotivation") == 1,

                Algorithm = (PredictionAlgorithm)ReadInt(reader, "Algorithm"),
                PredictedGPA = ReadFloat(reader, "PredictedGPA"),
                ModelR2 = ReadFloat(reader, "ModelR2"),
                ModelMAE = ReadFloat(reader, "ModelMAE"),
                ModelRMSE = ReadFloat(reader, "ModelRMSE"),
                Conclusion = ReadString(reader, "Conclusion"),

                HasActualFinalGrade = ReadInt(reader, "HasActualFinalGrade") == 1,
                ActualFinalGrade = ReadFloat(reader, "ActualFinalGrade"),
                ActualFinalGradeRecordedAt = ReadString(reader, "ActualFinalGradeRecordedAt")
            };
        }

        private static int ReadInt(SqliteDataReader reader, string columnName)
        {
            int ordinal = reader.GetOrdinal(columnName);
            if (reader.IsDBNull(ordinal))
                return 0;

            return Convert.ToInt32(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
        }

        private static float ReadFloat(SqliteDataReader reader, string columnName)
        {
            int ordinal = reader.GetOrdinal(columnName);
            if (reader.IsDBNull(ordinal))
                return 0f;

            return Convert.ToSingle(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
        }

        private static string ReadString(SqliteDataReader reader, string columnName)
        {
            int ordinal = reader.GetOrdinal(columnName);
            return reader.IsDBNull(ordinal)
                ? string.Empty
                : Convert.ToString(reader.GetValue(ordinal), CultureInfo.InvariantCulture);
        }
    }
}
