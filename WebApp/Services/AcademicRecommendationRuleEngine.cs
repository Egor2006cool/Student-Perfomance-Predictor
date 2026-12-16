using System.Globalization;
using StudentPerformance.Web.Data;

namespace StudentPerformance.Web.Services;

/// <summary>
/// Deterministic forward-chaining inference engine for the academic recommendation
/// knowledge base. It evaluates facts from the current journal and records the
/// identifier and condition of each fired rule for a basic explanation trace.
/// </summary>
public sealed class AcademicRecommendationRuleEngine
{
    public List<AcademicRecommendationRow> Evaluate(JournalPredictionInputRow input)
    {
        ArgumentNullException.ThrowIfNull(input);

        var recommendations = new List<AcademicRecommendationRow>();
        var firedFeatures = new HashSet<AcademicRecommendationFeature>();

        foreach (var rule in AcademicRecommendationKnowledgeBase.Rules
                     .Where(x => !x.IsFallback)
                     .OrderBy(x => x.Order))
        {
            if (rule.Feature is not AcademicRecommendationFeature feature
                || rule.Comparison is not AcademicRecommendationComparison comparison
                || rule.Threshold is not decimal threshold)
            {
                throw new InvalidOperationException(
                    $"Правило {rule.Id} не содержит полного описания условия.");
            }

            // Preserve the previous else-if behaviour: at most one rule may fire
            // for a single feature, with the most severe threshold evaluated first.
            if (firedFeatures.Contains(feature) || !IsApplicable(rule, input))
                continue;

            decimal? actualValue = GetFeatureValue(feature, input);
            if (!actualValue.HasValue || !Matches(actualValue.Value, comparison, threshold))
                continue;

            firedFeatures.Add(feature);
            recommendations.Add(CreateRecommendation(rule, actualValue.Value));
        }

        if (recommendations.Count == 0)
        {
            var fallback = AcademicRecommendationKnowledgeBase.Rules
                .Single(x => x.IsFallback);
            recommendations.Add(CreateRecommendation(fallback, null));
        }

        return recommendations;
    }

    private static bool IsApplicable(
        AcademicRecommendationRuleDefinition rule,
        JournalPredictionInputRow input)
    {
        if (rule.RequiresAttendanceData && !input.HasAttendanceData)
            return false;

        if (rule.RequiresMaturedAssignments && input.DueDateAssignments <= 0)
            return false;

        return true;
    }

    private static decimal? GetFeatureValue(
        AcademicRecommendationFeature feature,
        JournalPredictionInputRow input)
    {
        return feature switch
        {
            AcademicRecommendationFeature.AttendanceRate =>
                ToDecimalOrNull(input.AttendanceRate),
            AcademicRecommendationFeature.CurrentAverageGrade =>
                input.CurrentAverageValue,
            AcademicRecommendationFeature.AssignmentCompletionRate =>
                ToDecimalOrNull(input.AssignmentCompletionRate),
            AcademicRecommendationFeature.OnTimeCompletionRate =>
                ToDecimalOrNull(input.OnTimeCompletionRate),
            AcademicRecommendationFeature.PreviousFinalGrade =>
                input.PreviousFinalGrade,
            _ => null
        };
    }

    private static decimal? ToDecimalOrNull(float value)
    {
        if (!float.IsFinite(value))
            return null;

        try
        {
            return (decimal)value;
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    private static bool Matches(
        decimal actualValue,
        AcademicRecommendationComparison comparison,
        decimal threshold)
    {
        return comparison switch
        {
            AcademicRecommendationComparison.LessThan => actualValue < threshold,
            AcademicRecommendationComparison.LessThanOrEqual => actualValue <= threshold,
            AcademicRecommendationComparison.GreaterThan => actualValue > threshold,
            AcademicRecommendationComparison.GreaterThanOrEqual => actualValue >= threshold,
            AcademicRecommendationComparison.Equal => actualValue == threshold,
            _ => false
        };
    }

    private static AcademicRecommendationRow CreateRecommendation(
        AcademicRecommendationRuleDefinition rule,
        decimal? actualValue)
    {
        // Supplying an unused format argument is valid for the fallback template,
        // which contains no numeric placeholder.
        string message = string.Format(
            CultureInfo.CurrentCulture,
            rule.MessageTemplate,
            actualValue ?? 0m);

        return new AcademicRecommendationRow
        {
            RuleId = rule.Id,
            RuleCondition = rule.ConditionDescription,
            Title = rule.Title,
            Text = message,
            Priority = rule.Priority,
            IsCritical = rule.IsCritical
        };
    }
}
