using StudentPerformance.Web.Data;

namespace StudentPerformance.Web.Services;

/// <summary>
/// Facade for the expert recommendation module. Rule definitions are held in a
/// separate knowledge base and evaluated by a deterministic forward-chaining engine.
/// Thresholds are internal analytical indicators, not formal university rules.
/// </summary>
public sealed class AcademicRecommendationService
{
    private readonly AcademicRecommendationRuleEngine _ruleEngine;

    public AcademicRecommendationService()
        : this(new AcademicRecommendationRuleEngine())
    {
    }

    public AcademicRecommendationService(AcademicRecommendationRuleEngine ruleEngine)
    {
        _ruleEngine = ruleEngine ?? throw new ArgumentNullException(nameof(ruleEngine));
    }

    public List<AcademicRecommendationRow> Build(JournalPredictionInputRow input)
    {
        return _ruleEngine.Evaluate(input);
    }
}
