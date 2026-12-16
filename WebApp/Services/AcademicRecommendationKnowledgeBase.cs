namespace StudentPerformance.Web.Services;

/// <summary>
/// Academic indicators consumed by the recommendation knowledge base.
/// </summary>
public enum AcademicRecommendationFeature
{
    AttendanceRate,
    CurrentAverageGrade,
    AssignmentCompletionRate,
    OnTimeCompletionRate,
    PreviousFinalGrade
}

/// <summary>
/// Comparison operations supported by the forward-chaining rule engine.
/// </summary>
public enum AcademicRecommendationComparison
{
    LessThan,
    LessThanOrEqual,
    GreaterThan,
    GreaterThanOrEqual,
    Equal
}

/// <summary>
/// Declarative production rule. The record contains the condition and conclusion
/// separately from the inference engine so the rule set can be reviewed and tested.
/// </summary>
public sealed record AcademicRecommendationRuleDefinition(
    string Id,
    string Title,
    AcademicRecommendationFeature? Feature,
    AcademicRecommendationComparison? Comparison,
    decimal? Threshold,
    string Priority,
    bool IsCritical,
    string ConditionDescription,
    string MessageTemplate,
    int Order,
    bool RequiresAttendanceData = false,
    bool RequiresMaturedAssignments = false,
    bool IsFallback = false);

/// <summary>
/// In-memory knowledge base for transparent academic recommendations.
/// Thresholds are analytical product settings, not formal academic standards.
/// </summary>
public static class AcademicRecommendationKnowledgeBase
{
    public const string FallbackRuleId = "R-GEN-01";

    private static readonly IReadOnlyList<AcademicRecommendationRuleDefinition> RuleSet =
        Array.AsReadOnly(new[]
        {
            new AcademicRecommendationRuleDefinition(
                "R-ATT-01", "Посещаемость",
                AcademicRecommendationFeature.AttendanceRate,
                AcademicRecommendationComparison.LessThan, 60m,
                "Критично", true,
                "Посещаемость < 60 %",
                "Отмеченная посещаемость составляет {0:0.#}%. Сначала проверьте корректность отметок и уважительные причины отсутствия. Затем определите темы пропущенных занятий и согласуйте с преподавателем способ их восполнения.",
                10,
                RequiresAttendanceData: true),

            new AcademicRecommendationRuleDefinition(
                "R-ATT-02", "Посещаемость",
                AcademicRecommendationFeature.AttendanceRate,
                AcademicRecommendationComparison.LessThan, 80m,
                "Важно", false,
                "Посещаемость < 80 %",
                "Отмеченная посещаемость составляет {0:0.#}%. Проверьте, какие темы были пропущены, и составьте перечень материалов и занятий, которые нужно восполнить.",
                11,
                RequiresAttendanceData: true),

            new AcademicRecommendationRuleDefinition(
                "R-AVG-01", "Текущая успеваемость",
                AcademicRecommendationFeature.CurrentAverageGrade,
                AcademicRecommendationComparison.LessThan, 4m,
                "Критично", true,
                "Текущая средняя оценка < 4",
                "Текущая средняя оценка — {0:0.00} из 10. Разберите задания с наибольшим снижением среднего балла и обсудите с преподавателем доступные способы исправить пробелы.",
                20),

            new AcademicRecommendationRuleDefinition(
                "R-AVG-02", "Текущая успеваемость",
                AcademicRecommendationFeature.CurrentAverageGrade,
                AcademicRecommendationComparison.LessThan, 6m,
                "Важно", false,
                "Текущая средняя оценка < 6",
                "Текущая средняя оценка — {0:0.00} из 10. Выделите темы с самыми низкими результатами и запланируйте их повторение до конца периода.",
                21),

            new AcademicRecommendationRuleDefinition(
                "R-TASK-01", "Выполнение заданий",
                AcademicRecommendationFeature.AssignmentCompletionRate,
                AcademicRecommendationComparison.LessThan, 60m,
                "Критично", true,
                "Выполнение заданий < 60 %",
                "Сдано {0:0.#}% заданий, срок сдачи которых наступил. Составьте список просроченных работ и уточните, какие из них ещё можно выполнить или пересдать.",
                30,
                RequiresMaturedAssignments: true),

            new AcademicRecommendationRuleDefinition(
                "R-TASK-02", "Выполнение заданий",
                AcademicRecommendationFeature.AssignmentCompletionRate,
                AcademicRecommendationComparison.LessThan, 80m,
                "Важно", false,
                "Выполнение заданий < 80 %",
                "Сдано {0:0.#}% заданий, срок сдачи которых наступил. Распределите оставшиеся работы по срокам и начните с тех, которые сильнее влияют на итоговую оценку.",
                31,
                RequiresMaturedAssignments: true),

            new AcademicRecommendationRuleDefinition(
                "R-ONTIME-01", "Своевременность",
                AcademicRecommendationFeature.OnTimeCompletionRate,
                AcademicRecommendationComparison.LessThan, 60m,
                "Критично", true,
                "Своевременность сдачи < 60 %",
                "В срок сдано {0:0.#}% заданий, срок сдачи которых наступил. Проверьте календарь работ, разбейте крупные задания на этапы и установите внутренние сроки раньше официальных.",
                40,
                RequiresMaturedAssignments: true),

            new AcademicRecommendationRuleDefinition(
                "R-ONTIME-02", "Своевременность",
                AcademicRecommendationFeature.OnTimeCompletionRate,
                AcademicRecommendationComparison.LessThan, 80m,
                "Важно", false,
                "Своевременность сдачи < 80 %",
                "В срок сдано {0:0.#}% заданий, срок сдачи которых наступил. Проверьте, не совпадают ли дедлайны нескольких крупных работ, и планируйте сдачу заранее.",
                41,
                RequiresMaturedAssignments: true),

            new AcademicRecommendationRuleDefinition(
                "R-PREV-01", "Предыдущая успеваемость",
                AcademicRecommendationFeature.PreviousFinalGrade,
                AcademicRecommendationComparison.LessThan, 4m,
                "Важно", false,
                "Предыдущая итоговая оценка < 4",
                "Предыдущая итоговая оценка — {0:0.##} из 10. Проверьте, какие темы или дисциплины дали наибольшие трудности, и уделите им внимание в текущем периоде.",
                50),

            new AcademicRecommendationRuleDefinition(
                "R-PREV-02", "Предыдущая успеваемость",
                AcademicRecommendationFeature.PreviousFinalGrade,
                AcademicRecommendationComparison.LessThan, 6m,
                "Совет", false,
                "Предыдущая итоговая оценка < 6",
                "Предыдущая итоговая оценка — {0:0.##} из 10. Полезно просмотреть прошлые контрольные и задания, чтобы не повторять те же ошибки.",
                51),

            new AcademicRecommendationRuleDefinition(
                FallbackRuleId, "Общая оценка",
                null, null, null,
                "Совет", false,
                "Ни одно из предметных правил не достигло порогового условия",
                "По текущим данным журнала не выявлено показателей, достигших порогов формирования рекомендаций. Продолжайте следить за заданиями и сроками, а также проверяйте актуальность отметок.",
                1000,
                IsFallback: true)
        });

    public static IReadOnlyList<AcademicRecommendationRuleDefinition> Rules => RuleSet;
}
