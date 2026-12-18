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

        var blockedStudent = new JournalPredictionInputRow
        {
            CurrentAverageValue = 8.5m,
            DueDateAssignments = 1,
            AttendanceSessions = 1
        };
        Assert.Contains("1/3", blockedStudent.PredictionBlockReason);
        Assert.Contains("1/2", blockedStudent.PredictionBlockReason);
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


    [Fact]
    public void RecommendationKnowledgeBase_HasUniqueIdsAndTenSubjectRules()
    {
        var rules = AcademicRecommendationKnowledgeBase.Rules;

        Assert.Equal(11, rules.Count);
        Assert.Equal(10, rules.Count(x => !x.IsFallback));
        Assert.Single(rules.Where(x => x.IsFallback));
        Assert.Equal(rules.Count, rules.Select(x => x.Id).Distinct(StringComparer.Ordinal).Count());
        Assert.All(rules, rule =>
        {
            Assert.False(string.IsNullOrWhiteSpace(rule.Id));
            Assert.False(string.IsNullOrWhiteSpace(rule.ConditionDescription));
            Assert.False(string.IsNullOrWhiteSpace(rule.MessageTemplate));
        });
    }

    [Theory]
    [InlineData("attendance", 59.9, "R-ATT-01", "Критично", true)]
    [InlineData("attendance", 60.0, "R-ATT-02", "Важно", false)]
    [InlineData("attendance", 80.0, "R-GEN-01", "Совет", false)]
    [InlineData("average", 3.9, "R-AVG-01", "Критично", true)]
    [InlineData("average", 4.0, "R-AVG-02", "Важно", false)]
    [InlineData("average", 6.0, "R-GEN-01", "Совет", false)]
    [InlineData("completion", 59.9, "R-TASK-01", "Критично", true)]
    [InlineData("completion", 60.0, "R-TASK-02", "Важно", false)]
    [InlineData("completion", 80.0, "R-GEN-01", "Совет", false)]
    [InlineData("ontime", 59.9, "R-ONTIME-01", "Критично", true)]
    [InlineData("ontime", 60.0, "R-ONTIME-02", "Важно", false)]
    [InlineData("ontime", 80.0, "R-GEN-01", "Совет", false)]
    [InlineData("previous", 3.9, "R-PREV-01", "Важно", false)]
    [InlineData("previous", 4.0, "R-PREV-02", "Совет", false)]
    [InlineData("previous", 6.0, "R-GEN-01", "Совет", false)]
    public void RecommendationRuleEngine_PreservesThresholdBoundariesAndPriorities(
        string feature,
        double value,
        string expectedRuleId,
        string expectedPriority,
        bool expectedCritical)
    {
        var input = new JournalPredictionInputRow();

        switch (feature)
        {
            case "attendance":
                input.AttendanceSessions = 3;
                input.AttendanceRate = (float)value;
                break;
            case "average":
                input.CurrentAverageValue = (decimal)value;
                break;
            case "completion":
                input.DueDateAssignments = 3;
                input.AssignmentCompletionRate = (float)value;
                input.OnTimeCompletionRate = 100f;
                break;
            case "ontime":
                input.DueDateAssignments = 3;
                input.AssignmentCompletionRate = 100f;
                input.OnTimeCompletionRate = (float)value;
                break;
            case "previous":
                input.PreviousFinalGrade = (decimal)value;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(feature), feature, "Unknown test feature.");
        }

        var recommendations = new AcademicRecommendationRuleEngine().Evaluate(input);
        var recommendation = Assert.Single(recommendations);

        Assert.Equal(expectedRuleId, recommendation.RuleId);
        Assert.Equal(expectedPriority, recommendation.Priority);
        Assert.Equal(expectedCritical, recommendation.IsCritical);
        Assert.False(string.IsNullOrWhiteSpace(recommendation.RuleCondition));
    }

    [Fact]
    public void RecommendationRuleEngine_DoesNotApplyAttendanceOrTaskRulesWithoutSourceData()
    {
        var input = new JournalPredictionInputRow
        {
            AttendanceRate = 10f,
            AssignmentCompletionRate = 10f,
            OnTimeCompletionRate = 10f,
            AttendanceSessions = 0,
            DueDateAssignments = 0
        };

        var recommendation = Assert.Single(new AcademicRecommendationRuleEngine().Evaluate(input));

        Assert.Equal(AcademicRecommendationKnowledgeBase.FallbackRuleId, recommendation.RuleId);
    }

    [Fact]
    public void RecommendationRuleEngine_CanReturnSeveralIndependentRecommendations()
    {
        var input = new JournalPredictionInputRow
        {
            AttendanceSessions = 4,
            AttendanceRate = 50f,
            CurrentAverageValue = 3.5m,
            DueDateAssignments = 4,
            AssignmentCompletionRate = 30f,
            OnTimeCompletionRate = 25f,
            PreviousFinalGrade = 3m
        };

        var result = new AcademicRecommendationRuleEngine().Evaluate(input);

        Assert.Equal(5, result.Count);
        Assert.Equal(5, result.Select(x => x.RuleId).Distinct(StringComparer.Ordinal).Count());
        Assert.All(result, item => Assert.False(string.IsNullOrWhiteSpace(item.RuleCondition)));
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
