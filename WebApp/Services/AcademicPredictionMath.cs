namespace StudentPerformance.Web.Services;

/// <summary>Deterministic expert baseline used by prediction service and unit tests.</summary>
public static class AcademicPredictionMath
{
    public static float CalculateExpertFormula(StudentPerformancePredictor.Models.AcademicObservation input)
    {
        ArgumentNullException.ThrowIfNull(input);

        float weightedSum =
            0.45f * (input.CurrentAverageGrade / 10f) +
            0.15f * (input.AttendanceRate / 100f) +
            0.15f * (input.AssignmentCompletionRate / 100f) +
            0.10f * (input.OnTimeCompletionRate / 100f);

        float totalWeight = 0.85f;
        if (input.HasPreviousFinalGrade >= 0.5f)
        {
            weightedSum += 0.15f * (input.PreviousFinalGrade / 10f);
            totalWeight += 0.15f;
        }

        return Math.Clamp((weightedSum / totalWeight) * 10f, 0f, 10f);
    }
}
