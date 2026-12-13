using StudentPerformance.Web.Data;

namespace StudentPerformance.Web.Services;

/// <summary>
/// Creates transparent, rule-based study suggestions from the current journal.
/// Thresholds are internal analytical indicators, not formal university rules.
/// </summary>
public sealed class AcademicRecommendationService
{
    public List<AcademicRecommendationRow> Build(JournalPredictionInputRow input)
    {
        ArgumentNullException.ThrowIfNull(input);
        var result = new List<AcademicRecommendationRow>();

        if (input.HasAttendanceData)
        {
            if (input.AttendanceRate < 60f)
            {
                Add(result, "Посещаемость", "Критично",
                    $"Отмеченная посещаемость составляет {input.AttendanceRate:0.#}%. Сначала проверьте корректность отметок и уважительные причины отсутствия. Затем определите темы пропущенных занятий и согласуйте с преподавателем способ их восполнения.",
                    true);
            }
            else if (input.AttendanceRate < 80f)
            {
                Add(result, "Посещаемость", "Важно",
                    $"Отмеченная посещаемость составляет {input.AttendanceRate:0.#}%. Проверьте, какие темы были пропущены, и составьте перечень материалов и занятий, которые нужно восполнить.");
            }
        }

        if (input.CurrentAverageValue.HasValue)
        {
            decimal average = input.CurrentAverageValue.Value;
            if (average < 4m)
            {
                Add(result, "Текущая успеваемость", "Критично",
                    $"Текущая средняя оценка — {average:0.00} из 10. Разберите задания с наибольшим снижением среднего балла и обсудите с преподавателем доступные способы исправить пробелы.",
                    true);
            }
            else if (average < 6m)
            {
                Add(result, "Текущая успеваемость", "Важно",
                    $"Текущая средняя оценка — {average:0.00} из 10. Выделите темы с самыми низкими результатами и запланируйте их повторение до конца периода.");
            }
        }

        if (input.AssignedTasks > 0)
        {
            if (input.AssignmentCompletionRate < 60f)
            {
                Add(result, "Выполнение заданий", "Критично",
                    $"По журналу закрыто {input.AssignmentCompletionRate:0.#}% назначенных заданий. Составьте список оставшихся работ и уточните, какие из них ещё можно выполнить или пересдать.",
                    true);
            }
            else if (input.AssignmentCompletionRate < 80f)
            {
                Add(result, "Выполнение заданий", "Важно",
                    $"По журналу закрыто {input.AssignmentCompletionRate:0.#}% назначенных заданий. Распределите оставшиеся работы по срокам и начните с тех, которые сильнее влияют на итоговую оценку.");
            }
        }

        if (input.CompletedDueDateAssignments > 0)
        {
            if (input.OnTimeCompletionRate < 60f)
            {
                Add(result, "Своевременность", "Критично",
                    $"В срок сдано {input.OnTimeCompletionRate:0.#}% учтённых завершённых заданий со сроком сдачи. Проверьте календарь работ, разбейте крупные задания на этапы и установите внутренние сроки раньше официальных.",
                    true);
            }
            else if (input.OnTimeCompletionRate < 80f)
            {
                Add(result, "Своевременность", "Важно",
                    $"В срок сдано {input.OnTimeCompletionRate:0.#}% учтённых завершённых заданий со сроком сдачи. Проверьте, не совпадают ли дедлайны нескольких крупных работ, и планируйте сдачу заранее.");
            }
        }

        if (input.PreviousFinalGrade.HasValue && input.PreviousFinalGrade.Value < 4m)
        {
            Add(result, "Предыдущая успеваемость", "Важно",
                $"Предыдущая итоговая оценка — {input.PreviousFinalGrade.Value:0.##} из 10. Проверьте, какие темы или дисциплины дали наибольшие трудности, и уделите им внимание в текущем периоде.");
        }
        else if (input.PreviousFinalGrade.HasValue && input.PreviousFinalGrade.Value < 6m)
        {
            Add(result, "Предыдущая успеваемость", "Совет",
                $"Предыдущая итоговая оценка — {input.PreviousFinalGrade.Value:0.##} из 10. Полезно просмотреть прошлые контрольные и задания, чтобы не повторять те же ошибки.");
        }

        if (result.Count == 0)
        {
            Add(result, "Общая оценка", "Совет",
                "По текущим данным журнала не выявлено показателей, достигших порогов формирования рекомендаций. Продолжайте следить за заданиями и сроками, а также проверяйте актуальность отметок.");
        }

        return result;
    }

    private static void Add(
        ICollection<AcademicRecommendationRow> target,
        string title,
        string priority,
        string text,
        bool isCritical = false)
    {
        target.Add(new AcademicRecommendationRow
        {
            Title = title,
            Priority = priority,
            Text = text,
            IsCritical = isCritical
        });
    }
}
