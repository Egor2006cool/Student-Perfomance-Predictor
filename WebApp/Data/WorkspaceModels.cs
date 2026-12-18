namespace StudentPerformance.Web.Data;

public sealed class DashboardSummary
{
    public DatabaseStatus Database { get; set; } = new();
    public int Groups { get; set; }
    public int Students { get; set; }
    public int Disciplines { get; set; }
    public int Journals { get; set; }
    public int StudyPeriods { get; set; }
    public int Categories { get; set; }
    public int TaskTemplates { get; set; }
}

public sealed class DatabaseStatus
{
    public bool Exists { get; set; }
    public bool Ready { get; set; }
    public string Message { get; set; } = "";
    public string DisplayPath { get; set; } = "";
}

public sealed class GroupRow
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int StudentCount { get; set; }
}

public sealed class MembershipRow
{
    public string StudentId { get; set; } = "";
    public int GroupId { get; set; }
    public string FullName { get; set; } = "";
    public string PeriodName { get; set; } = "";
    public string CreatedAt { get; set; } = "";
}

public sealed class YearRow
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string StartDate { get; set; } = "";
    public string EndDate { get; set; } = "";
}

public sealed class PeriodRow
{
    public int Id { get; set; }
    public int AcademicYearId { get; set; }
    public string YearName { get; set; } = "";
    public string Name { get; set; } = "";
    public string StartDate { get; set; } = "";
    public string EndDate { get; set; } = "";
    public bool IsClosed { get; set; }
}

public sealed class LookupRow
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
}

public sealed class DisciplineRow
{
    public int Id { get; set; }
    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
}

public sealed class CategoryRow
{
    public int Id { get; set; }
    public int DisciplineId { get; set; }
    public string Name { get; set; } = "";
}

public sealed class TaskTemplateRow
{
    public int Id { get; set; }
    public int DisciplineId { get; set; }
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = "";
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public int Importance { get; set; }
}

public sealed class JournalRow
{
    public int Id { get; set; }
    public string DisciplineName { get; set; } = "";
    public string GroupCode { get; set; } = "";
    public string PeriodName { get; set; } = "";
    public int StudentCount { get; set; }
    public string SettingsMode { get; set; } = "";
}


public sealed class JournalDetailHeader
{
    public int Id { get; set; }
    public int DisciplineId { get; set; }
    public int GroupId { get; set; }
    public int StudyPeriodId { get; set; }
    public string DisciplineName { get; set; } = "";
    public string GroupCode { get; set; } = "";
    public string PeriodName { get; set; } = "";
    public string SettingsModeText { get; set; } = "";
    public bool IsIndependentSettings { get; set; }
    public int StudentCount { get; set; }
}

public sealed class JournalStudentRow
{
    public string StudentId { get; set; } = "";
    public string FullName { get; set; } = "";
}

public sealed class CategoryWeightRow
{
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = "";
    public int WeightPercent { get; set; }
}

public sealed class JournalAssignmentRow
{
    public int Id { get; set; }
    public string StudentId { get; set; } = "";
    public string StudentName { get; set; } = "";
    public int CategoryId { get; set; }
    public string CategoryName { get; set; } = "";
    public string TaskTitle { get; set; } = "";
    public int Importance { get; set; }
    public string DueDate { get; set; } = "";
    public int? SelectedGrade { get; set; }
    public int AttemptCount { get; set; }
    public int SelectedAttemptNumber { get; set; }
    public string SelectedSubmittedAt { get; set; } = "";
}

public sealed class JournalStudentSummaryRow
{
    public string StudentId { get; set; } = "";
    public string FullName { get; set; } = "";
    public string CurrentAverageText { get; set; } = "—";
    public int GradedTasks { get; set; }
    public int AssignedTasks { get; set; }
    public decimal CoveragePercent { get; set; }
    public decimal? CurrentAverageValue { get; set; }
}

public sealed class JournalAttemptRow
{
    public int Id { get; set; }
    public int AttemptNumber { get; set; }
    public string SubmittedAt { get; set; } = "";
    public int? Grade { get; set; }
    public string Feedback { get; set; } = "";
    public bool IsSelected { get; set; }
}


public sealed class AttendanceSessionRow
{
    public int Id { get; set; }
    public string SessionDate { get; set; } = "";
    public string SessionType { get; set; } = "";
    public string Topic { get; set; } = "";
    public int TotalStudents { get; set; }
    public int MarkedCount { get; set; }
    public int PresentCount { get; set; }
    public int AbsentCount { get; set; }
    public int LateCount { get; set; }
    public int ExcusedCount { get; set; }
}

public sealed class AttendanceStudentRow
{
    public string StudentId { get; set; } = "";
    public string FullName { get; set; } = "";
    public string Status { get; set; } = "";
    public string StatusText => Status switch
    {
        "present" => "Присутствовал",
        "absent" => "Отсутствовал",
        "late" => "Опоздал",
        "excused" => "Уважительная причина",
        _ => "Не отмечено"
    };
}

public sealed class AttendanceRecordUpdate
{
    public string StudentId { get; set; } = "";
    public string Status { get; set; } = "";
}


public sealed class HistoryGradeRow
{
    public string StudentId { get; set; } = "";
    public string FullName { get; set; } = "";
    public decimal? FinalGrade { get; set; }
    public string SourceType { get; set; } = "";
    public string SourceDetails { get; set; } = "";
    public string RecordedAt { get; set; } = "";
    public string SourceTypeText => SourceType switch
    {
        "journal" => "Учебный журнал",
        "transcript" => "Ведомость / выписка",
        "import" => "Перенос из другой системы",
        "teacher" => "Внесено преподавателем",
        "other" => "Другой источник",
        _ => "Источник не указан"
    };
}

public sealed class FinalGradeUpdate
{
    public string StudentId { get; set; } = "";
    public decimal? FinalGrade { get; set; }
    public string SourceType { get; set; } = "teacher";
    public string SourceDetails { get; set; } = "";
}

public sealed class PreviousFinalGradeRow
{
    public string StudentId { get; set; } = "";
    public string FullName { get; set; } = "";
    public decimal? FinalGrade { get; set; }
    public string PeriodName { get; set; } = "";
    public string SourceType { get; set; } = "";
    public string SourceDetails { get; set; } = "";
    public string SourceTypeText => SourceType switch
    {
        "journal" => "Учебный журнал",
        "transcript" => "Ведомость / выписка",
        "import" => "Перенос из другой системы",
        "teacher" => "Внесено преподавателем",
        "other" => "Другой источник",
        _ => ""
    };
}


public sealed class JournalPredictionInputRow
{
    public string StudentId { get; set; } = "";
    public string FullName { get; set; } = "";
    public decimal? CurrentAverageValue { get; set; }
    public decimal CoveragePercent { get; set; }
    public int GradedTasks { get; set; }
    public int AssignedTasks { get; set; }

    public float AttendanceRate { get; set; }
    public int AttendanceSessions { get; set; }
    public int AttendedSessions { get; set; }

    public float AssignmentCompletionRate { get; set; }
    public float OnTimeCompletionRate { get; set; }
    public int CompletedTasks { get; set; }
    public int DueDateAssignments { get; set; }
    public int CompletedDueDateAssignments { get; set; }
    public int OnTimeCompletedDueDateAssignments { get; set; }
    public int PendingGradingTasks { get; set; }

    public decimal? PreviousFinalGrade { get; set; }
    public string PreviousPeriodName { get; set; } = "";
    public string FeatureRangeWarning { get; set; } = "";

    public bool HasCurrentAverage => CurrentAverageValue.HasValue;
    public bool HasAttendanceData => AttendanceSessions > 0;
    public bool HasPreviousFinalGrade => PreviousFinalGrade.HasValue;
    public bool IsPreliminary =>
        CanPredict &&
        (DueDateAssignments < JournalPredictionFeatureCalculator.ReliableMaturedAssignments
            || AttendanceSessions < JournalPredictionFeatureCalculator.ReliableMarkedSessions);

    public bool CanPredict =>
        HasCurrentAverage &&
        DueDateAssignments >= JournalPredictionFeatureCalculator.MinimumMaturedAssignments &&
        AttendanceSessions >= JournalPredictionFeatureCalculator.MinimumMarkedSessions;

    public string PredictionBlockReason
    {
        get
        {
            var missing = new List<string>();
            if (!HasCurrentAverage) missing.Add("нет оценённых заданий для расчёта текущего среднего балла");
            if (DueDateAssignments < JournalPredictionFeatureCalculator.MinimumMaturedAssignments)
                missing.Add($"заданий с наступившим сроком сдачи: {DueDateAssignments}/{JournalPredictionFeatureCalculator.MinimumMaturedAssignments}");
            if (AttendanceSessions < JournalPredictionFeatureCalculator.MinimumMarkedSessions)
                missing.Add($"отмеченных занятий: {AttendanceSessions}/{JournalPredictionFeatureCalculator.MinimumMarkedSessions}");
            return missing.Count == 0 ? "" : string.Join(", ", missing);
        }
    }
}


public sealed class ForecastSnapshotWriteRow
{
    public string StudentId { get; set; } = "";
    public float AttendanceRate { get; set; }
    public decimal CurrentAverageGrade { get; set; }
    public float AssignmentCompletionRate { get; set; }
    public float OnTimeCompletionRate { get; set; }
    public decimal? PreviousFinalGrade { get; set; }
    public float ExpertFormulaPrediction { get; set; }
    public float SdcaPrediction { get; set; }
    public float FastForestPrediction { get; set; }
}

public sealed class ForecastSnapshotHistoryRow
{
    public int Id { get; set; }
    public string SnapshotBatchId { get; set; } = "";
    public string CreatedAt { get; set; } = "";
    public int JournalId { get; set; }
    public string StudentId { get; set; } = "";
    public string StudentName { get; set; } = "";
    public string DisciplineName { get; set; } = "";
    public string GroupCode { get; set; } = "";
    public string PeriodName { get; set; } = "";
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

public sealed class LegacyForecastHistoryRow
{
    public int Id { get; set; }
    public string StudentName { get; set; } = "";
    public bool NameUnavailable { get; set; }
    public string CreatedAt { get; set; } = "";
    public int AlgorithmValue { get; set; }
    public string AlgorithmName { get; set; } = "";
    public decimal PredictedGrade { get; set; }
    public decimal ModelR2 { get; set; }
    public decimal ModelMAE { get; set; }
    public decimal ModelRMSE { get; set; }
    public decimal CurrentAverageGrade { get; set; }
    public int TotalClasses { get; set; }
    public decimal Absences { get; set; }
    public decimal AssignmentCompletion { get; set; }
    public decimal OnTimeCompletion { get; set; }
    public decimal? PreviousGrade { get; set; }
    public bool HasActualFinalGrade { get; set; }
    public decimal? ActualFinalGrade { get; set; }
    public string ActualFinalGradeRecordedAt { get; set; } = "";
    public string Conclusion { get; set; } = "";
}

public sealed class ForecastEvaluationSummary
{
    public int SampleCount { get; set; }
    public double? Mae { get; set; }
    public double? Rmse { get; set; }
    public double? R2 { get; set; }
}


public sealed class AcademicRecommendationRow
{
    public string RuleId { get; set; } = "";
    public string RuleCondition { get; set; } = "";
    public string Title { get; set; } = "";
    public string Text { get; set; } = "";
    public string Priority { get; set; } = "Совет";
    public bool IsCritical { get; set; }
}
