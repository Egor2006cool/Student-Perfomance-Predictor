namespace StudentPerformancePredictor.Services;

/// <summary>
/// A WebApp-local copy of the shared academic model settings.
/// The source generator is linked from the desktop project so both applications
/// use the same deterministic synthetic training data and feature schema.
/// </summary>
public static class AcademicModelConfiguration
{
    public const int DefaultRecordCount = 2500;
    public const int DefaultDataSeed = 42;
    public const int DefaultSplitSeed = 42;
    public const double DefaultTestFraction = 0.20;

    public const double MissingPreviousGradeProbability = 0.08;
    public const double NoiseStandardDeviation = 0.45;
    public const SyntheticAcademicScenario ProductionScenario = SyntheticAcademicScenario.Nonlinear;
    public const SyntheticAcademicScenario DefaultExperimentScenario = SyntheticAcademicScenario.WeightedControl;

    public const float SdcaL2Regularization = 0.01f;
    public const int SdcaMaximumNumberOfIterations = 100;
    public const bool SdcaShuffle = false;
    public const int SdcaNumberOfThreads = 1;

    public const int FastForestNumberOfTrees = 200;
    public const int FastForestNumberOfLeaves = 50;
    public const int FastForestMinimumExampleCountPerLeaf = 5;

    private static readonly string[] FeatureColumns =
    {
        nameof(StudentPerformancePredictor.Models.AcademicObservation.AttendanceRate),
        nameof(StudentPerformancePredictor.Models.AcademicObservation.CurrentAverageGrade),
        nameof(StudentPerformancePredictor.Models.AcademicObservation.AssignmentCompletionRate),
        nameof(StudentPerformancePredictor.Models.AcademicObservation.OnTimeCompletionRate),
        nameof(StudentPerformancePredictor.Models.AcademicObservation.PreviousFinalGrade),
        nameof(StudentPerformancePredictor.Models.AcademicObservation.HasPreviousFinalGrade)
    };

    private static readonly string[] FeatureDisplayNames =
    {
        "Посещаемость (%)",
        "Текущий средний балл",
        "Выполнение заданий (%)",
        "Своевременность сдачи (%)",
        "Предыдущий итоговый балл",
        "Наличие предыдущей оценки"
    };

    public static string[] GetFeatureColumnNames() => (string[])FeatureColumns.Clone();
    public static string[] GetFeatureDisplayNames() => (string[])FeatureDisplayNames.Clone();
}
