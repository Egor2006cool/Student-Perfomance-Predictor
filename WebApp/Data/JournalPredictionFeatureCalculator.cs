namespace StudentPerformance.Web.Data;

/// <summary>
/// Pure calculation of journal-derived model features. All assignments without a
/// due date or with a due date in the future are excluded from both rates.
/// </summary>
public static class JournalPredictionFeatureCalculator
{
    public const int MinimumMaturedAssignments = 3;
    public const int MinimumMarkedSessions = 2;
    public const int ReliableMaturedAssignments = 5;
    public const int ReliableMarkedSessions = 4;

    public static JournalPredictionFeatureMetrics Calculate(
        IEnumerable<JournalAssignmentFeatureInput> assignments,
        int markedSessions,
        int attendedSessions,
        DateTime today)
    {
        ArgumentNullException.ThrowIfNull(assignments);

        string todayKey = today.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var matured = assignments
            .Where(x => !string.IsNullOrWhiteSpace(x.DueDate)
                && string.CompareOrdinal(x.DueDate, todayKey) <= 0)
            .ToList();

        int submitted = matured.Count(x => x.HasSubmission);
        int onTime = matured.Count(x => x.HasOnTimeSubmission);
        int pendingGrading = matured.Count(x => x.HasSubmission && !x.HasGradedSubmission);
        int safeSessions = Math.Max(0, markedSessions);
        int safeAttended = Math.Clamp(attendedSessions, 0, safeSessions);

        return new JournalPredictionFeatureMetrics(
            MaturedDueDateAssignments: matured.Count,
            SubmittedDueDateAssignments: submitted,
            PendingGradingTasks: pendingGrading,
            OnTimeSubmissions: onTime,
            MarkedSessions: safeSessions,
            AttendedSessions: safeAttended,
            AssignmentCompletionRate: matured.Count == 0 ? 0f : submitted * 100f / matured.Count,
            OnTimeCompletionRate: matured.Count == 0 ? 0f : onTime * 100f / matured.Count,
            AttendanceRate: safeSessions == 0 ? 0f : safeAttended * 100f / safeSessions);
    }
}

public sealed record JournalAssignmentFeatureInput(
    string? DueDate,
    bool HasSubmission,
    bool HasGradedSubmission,
    bool HasOnTimeSubmission);

public sealed record JournalPredictionFeatureMetrics(
    int MaturedDueDateAssignments,
    int SubmittedDueDateAssignments,
    int PendingGradingTasks,
    int OnTimeSubmissions,
    int MarkedSessions,
    int AttendedSessions,
    float AssignmentCompletionRate,
    float OnTimeCompletionRate,
    float AttendanceRate)
{
    public bool HasMinimumData =>
        MaturedDueDateAssignments >= JournalPredictionFeatureCalculator.MinimumMaturedAssignments
        && MarkedSessions >= JournalPredictionFeatureCalculator.MinimumMarkedSessions;

    public bool IsPreliminary =>
        HasMinimumData
        && (MaturedDueDateAssignments < JournalPredictionFeatureCalculator.ReliableMaturedAssignments
            || MarkedSessions < JournalPredictionFeatureCalculator.ReliableMarkedSessions);
}
