using Microsoft.Extensions.Configuration;
using StudentPerformance.Web.Data;
using StudentPerformance.Web.Services;
using StudentPerformancePredictor.Models;
using StudentPerformancePredictor.Services;
using Xunit;

namespace StudentPerformance.Web.Tests;

public sealed class PredictionFeatureTests
{
    [Fact]
    public void MaturedAssignmentRates_IgnoreFutureAndUndatedTasks_AndCountUnmarkedSubmissionAsSubmitted()
    {
        var today = new DateTime(2026, 12, 15);
        var assignments = new[]
        {
            new JournalAssignmentFeatureInput("2026-12-15", true, true, true),
            new JournalAssignmentFeatureInput("2026-12-14", true, false, false),
            new JournalAssignmentFeatureInput("2026-12-12", false, false, false),
            new JournalAssignmentFeatureInput("2026-12-18", true, true, true),
            new JournalAssignmentFeatureInput(null, true, true, true)
        };

        var result = JournalPredictionFeatureCalculator.Calculate(assignments, 4, 3, today);

        Assert.Equal(3, result.MaturedDueDateAssignments);
        Assert.Equal(2, result.SubmittedDueDateAssignments);
        Assert.Equal(1, result.PendingGradingTasks);
        Assert.Equal(1, result.OnTimeSubmissions);
        Assert.Equal(75f, result.AttendanceRate, 3);
        Assert.Equal(100f * 2f / 3f, result.AssignmentCompletionRate, 3);
        Assert.Equal(100f / 3f, result.OnTimeCompletionRate, 3);
        Assert.True(result.HasMinimumData);
        Assert.True(result.IsPreliminary);
    }

    [Fact]
    public void PredictionRequiresMinimumMaturedTasksAndMarkedSessions()
    {
        var tooFewTasks = JournalPredictionFeatureCalculator.Calculate(
            new[] { new JournalAssignmentFeatureInput("2026-12-14", true, true, true) },
            markedSessions: 4, attendedSessions: 4, today: new DateTime(2026, 12, 15));

        var tooFewSessions = JournalPredictionFeatureCalculator.Calculate(
            Enumerable.Range(0, 3).Select(_ => new JournalAssignmentFeatureInput("2026-12-14", true, true, true)),
            markedSessions: 1, attendedSessions: 1, today: new DateTime(2026, 12, 15));

        Assert.False(tooFewTasks.HasMinimumData);
        Assert.False(tooFewSessions.HasMinimumData);
    }

    [Fact]
    public void ExpertFormula_NormalizesWeightsWhenPreviousGradeIsMissing()
    {
        var withPrevious = new AcademicObservation
        {
            CurrentAverageGrade = 8f,
            AttendanceRate = 80f,
            AssignmentCompletionRate = 60f,
            OnTimeCompletionRate = 70f,
            PreviousFinalGrade = 6f,
            HasPreviousFinalGrade = 1f
        };
        var withoutPrevious = new AcademicObservation
        {
            CurrentAverageGrade = 8f,
            AttendanceRate = 80f,
            AssignmentCompletionRate = 60f,
            OnTimeCompletionRate = 70f,
            PreviousFinalGrade = 0f,
            HasPreviousFinalGrade = 0f
        };

        Assert.Equal(7.3f, AcademicPredictionMath.CalculateExpertFormula(withPrevious), 3);
        Assert.Equal(7.529f, AcademicPredictionMath.CalculateExpertFormula(withoutPrevious), 3);
    }

    [Fact]
    public void SyntheticGenerator_IsDeterministicForSameSeedAndScenario()
    {
        var options = new SyntheticAcademicDataOptions
        {
            RecordCount = 100,
            Seed = 12345,
            Scenario = SyntheticAcademicScenario.Nonlinear
        };

        var first = new SyntheticAcademicDataGenerator(options).Generate();
        var second = new SyntheticAcademicDataGenerator(options).Generate();

        Assert.Equal(first.Count, second.Count);
        Assert.Equal(
            first.Select(x => new { x.AttendanceRate, x.CurrentAverageGrade, x.AssignmentCompletionRate,
                x.OnTimeCompletionRate, x.PreviousFinalGrade, x.HasPreviousFinalGrade, x.FinalGrade }),
            second.Select(x => new { x.AttendanceRate, x.CurrentAverageGrade, x.AssignmentCompletionRate,
                x.OnTimeCompletionRate, x.PreviousFinalGrade, x.HasPreviousFinalGrade, x.FinalGrade }));
    }

    [Fact]
    public void Recommendations_MarkCriticalAttendanceAndPerformance()
    {
        var input = new JournalPredictionInputRow
        {
            AttendanceSessions = 4,
            AttendanceRate = 50f,
            CurrentAverageValue = 3.5m,
            AssignedTasks = 4,
            DueDateAssignments = 4,
            AssignmentCompletionRate = 30f,
            CompletedDueDateAssignments = 2,
            OnTimeCompletionRate = 25f,
            PreviousFinalGrade = 3m
        };

        var recommendations = new AcademicRecommendationService().Build(input);

        Assert.Contains(recommendations, x => x.Title == "Посещаемость" && x.IsCritical);
        Assert.Contains(recommendations, x => x.Title == "Текущая успеваемость" && x.IsCritical);
        Assert.Contains(recommendations, x => x.Title == "Выполнение заданий" && x.IsCritical);
    }
}

public sealed class SecurityAndExportTests
{
    [Fact]
    public void PasswordHasher_VerifiesCorrectPasswordAndRejectsWrongPassword()
    {
        var hash = WorkspacePasswordHasher.CreateHash("Strong-test-password-2026");
        Assert.StartsWith("pbkdf2-sha256:210000:", hash);
        Assert.True(WorkspacePasswordHasher.Verify(hash, "Strong-test-password-2026"));
        Assert.False(WorkspacePasswordHasher.Verify(hash, "wrong-password"));
    }

    [Theory]
    [InlineData("=SUM(1,1)", "\"'=SUM(1,1)\"")]
    [InlineData("+cmd", "\"'+cmd\"")]
    [InlineData("@formula", "\"'@formula\"")]
    [InlineData("normal text", "\"normal text\"")]
    [InlineData("a\"b", "\"a\"\"b\"")]
    public void CsvSanitizer_QuotesCellsAndNeutralizesSpreadsheetFormulas(string input, string expected)
    {
        Assert.Equal(expected, CsvExportSanitizer.EscapeCell(input));
    }

    [Fact]
    public void LoginLockout_PersistsAcrossStoreInstances_AndIgnoresClientIp()
    {
        var directory = Path.Combine(Path.GetTempPath(), "spp-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "security.db");
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Workspace"] = "Data Source=" + path
            })
            .Build();

        try
        {
            var now = new DateTimeOffset(2026, 12, 15, 12, 0, 0, TimeSpan.Zero);
            var firstProcessStore = new WorkspaceSecurityStore(configuration);
            bool locked = false;
            for (int i = 0; i < 5; i++)
                locked = firstProcessStore.RegisterFailedLogin(
                    "TEACHER", now.AddSeconds(i), 5, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(10));

            Assert.True(locked);

            // A new store instance simulates an application restart. The lockout key
            // contains only the normalized username, so an IP address change is irrelevant.
            var restartedStore = new WorkspaceSecurityStore(configuration);
            Assert.NotNull(restartedStore.GetLoginLockout("TEACHER", now.AddSeconds(6)));

            Assert.False(restartedStore.RegisterFailedLogin(
                "TEACHER", now.AddMinutes(11), 5, TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(10)));
            Assert.Null(restartedStore.GetLoginLockout("TEACHER", now.AddMinutes(11)));
        }
        finally
        {
            try { Directory.Delete(directory, recursive: true); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }
}
