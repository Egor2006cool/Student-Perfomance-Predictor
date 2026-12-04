using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using StudentPerformancePredictor.Models;

namespace StudentPerformancePredictor.Services
{
    public enum Priority
    {
        Critical = 0,
        Important = 1,
        Suggestion = 2
    }

    /// <summary>
    /// Раздел, к которому относится рекомендация.
    /// Это позволяет отдельно показывать учебные вопросы и развитие портфолио.
    /// </summary>
    public enum RecommendationSection
    {
        Academic = 0,
        Portfolio = 1
    }

    public class Recommendation
    {
        public string Category { get; set; }
        public string Text { get; set; }
        public Priority Priority { get; set; }
        public RecommendationSection Section { get; set; }
    }

    /// <summary>
    /// Формирует учебные рекомендации и отдельно — необязательные возможности
    /// для развития портфолио. Пороговые значения являются аналитическими
    /// ориентирами, а не официальными правилами университета.
    /// </summary>
    public class RecommendationService
    {
        public List<Recommendation> Analyze(StudentInput s, float gpa)
        {
            if (s == null)
                throw new ArgumentNullException("s");

            if (s.Settings == null)
                throw new ArgumentException(
                    "Не заданы настройки используемых показателей.", "s");

            ValidateScore(gpa, "gpa");
            ValidateInputValues(s);

            var cfg = s.Settings;
            var recommendations = new List<Recommendation>();

            // 1. Учебная деятельность.
            // Посещаемость определяется относительно общего количества занятий.
            float attendance = s.AttendanceRate;
            string attendanceInfo = "Посещаемость составляет " + Format(attendance, "F1") +
                "% (" + Format(s.Absences, "F0") + " " + AbsenceWord(s.Absences) + " из " +
                s.TotalClasses + " " + ClassWord(s.TotalClasses) + "). ";

            if (attendance < 60f)
            {
                Add(recommendations, "Посещаемость", Priority.Critical,
                    attendanceInfo +
                    "Сверьте сведения с расписанием и проверьте, корректно ли учтены " +
                    "уважительные причины. Затем обсудите с куратором, какие пропущенные " +
                    "темы необходимо восполнить. Это аналитическое предупреждение, а не " +
                    "вывод об отчислении.");
            }
            else if (attendance < 80f)
            {
                Add(recommendations, "Посещаемость", Priority.Important,
                    attendanceInfo +
                    "Проверьте, какие темы были пропущены, и составьте список занятий или " +
                    "материалов, которые нужно восполнить. При необходимости заранее " +
                    "согласуйте с преподавателями способы восполнения.");
            }

            if (s.CurrentAverageGrade < 4f)
            {
                Add(recommendations, "Текущая успеваемость", Priority.Critical,
                    "Текущая средняя оценка — " + Format(s.CurrentAverageGrade, "F1") +
                    " из 10. Определите задания и темы, снизившие средний балл, и обсудите с " +
                    "преподавателями, какие работы можно пересдать или выполнить дополнительно.");
            }
            else if (s.CurrentAverageGrade < 6f)
            {
                Add(recommendations, "Текущая успеваемость", Priority.Important,
                    "Текущая средняя оценка — " + Format(s.CurrentAverageGrade, "F1") +
                    " из 10. Выделите темы с самыми низкими оценками и запланируйте время на " +
                    "их повторение до конца периода.");
            }

            if (cfg.UseAssignmentCompletion)
            {
                if (s.AssignmentCompletion < 60f)
                {
                    Add(recommendations, "Выполнение заданий", Priority.Critical,
                        "Выполнено " + Format(s.AssignmentCompletion, "F0") + "% заданий. " +
                        "Составьте перечень невыполненных работ, уточните у преподавателей, " +
                        "какие из них ещё можно сдать, и начните с работ с ближайшим сроком " +
                        "или наибольшим влиянием на итоговую оценку.");
                }
                else if (s.AssignmentCompletion < 80f)
                {
                    Add(recommendations, "Выполнение заданий", Priority.Important,
                        "Выполнено " + Format(s.AssignmentCompletion, "F0") + "% заданий. " +
                        "Поставьте цель закрыть оставшиеся работы: выпишите их, распределите " +
                        "по срокам и отмечайте выполненные. Ориентир 80% является внутренним " +
                        "аналитическим порогом системы, а не официальным нормативом.");
                }
            }

            if (cfg.UseOnTimeCompletion)
            {
                if (s.OnTimeCompletion < 60f)
                {
                    Add(recommendations, "Своевременность", Priority.Critical,
                        "В установленный срок выполняется " +
                        Format(s.OnTimeCompletion, "F0") + "% заданий. " +
                        "Составьте календарь оставшихся работ, разбейте крупные задания на " +
                        "этапы и назначьте внутренние сроки раньше официальных дат сдачи.");
                }
                else if (s.OnTimeCompletion < 80f)
                {
                    Add(recommendations, "Своевременность", Priority.Important,
                        "В срок выполняется " + Format(s.OnTimeCompletion, "F0") +
                        "% заданий. Попробуйте заранее фиксировать даты сдачи и начинать " +
                        "работу за несколько дней до дедлайна. Проверьте, не совпадают ли " +
                        "сроки нескольких крупных заданий.");
                }
            }

            // Наличие оценки — отдельный признак; ноль при отсутствии оценки
            // не интерпретируется как фактически полученный балл.
            if (cfg.UsePreviousGrade && s.HasPreviousFinalGrade)
            {
                if (s.PreviousGrade < 4f)
                {
                    Add(recommendations, "Предыдущая успеваемость", Priority.Important,
                        "Предыдущий итоговый балл — " + Format(s.PreviousGrade, "F1") +
                        " из 10. Определите дисциплины и темы, по которым результат был " +
                        "самым низким, и уточните у преподавателей, какие пробелы стоит " +
                        "устранить в первую очередь.");
                }
                else if (s.PreviousGrade < 6f)
                {
                    Add(recommendations, "Предыдущая успеваемость", Priority.Suggestion,
                        "Предыдущий итоговый балл — " + Format(s.PreviousGrade, "F1") +
                        " из 10. Просмотрите прошлые контрольные и задания, выделите повторяющиеся " +
                        "ошибки и уделите этим темам дополнительное время.");
                }
            }

            if (cfg.UseSleepHours && s.SleepHours < 6f)
            {
                Add(recommendations, "Режим дня", Priority.Suggestion,
                    "Указанная продолжительность сна — " + Format(s.SleepHours, "F1") +
                    " ч/сутки. Если это ваш обычный режим, попробуйте оценить распределение " +
                    "учебной нагрузки и время отдыха. По одному этому показателю система не " +
                    "делает выводов о здоровье и не устанавливает причин успеваемости.");
            }

            if (cfg.UseMotivation && s.Motivation <= 3f)
            {
                Add(recommendations, "Учебная мотивация", Priority.Suggestion,
                    "Самооценка учебной мотивации составляет " +
                    Format(s.Motivation, "F0") + " из 10. Можно начать с одной конкретной " +
                    "цели на ближайшую неделю и разбить её на небольшие действия. Если трудно " +
                    "определить приоритеты, обсудите учебную нагрузку с куратором.");
            }

            // Поддержка семьи не используется для негативных выводов или оценки
            // личных обстоятельств студента.

            if (gpa < 4f)
            {
                Add(recommendations, "Общий результат", Priority.Critical,
                    "Прогнозируемый балл ниже 4 из 10. Это оценка модели, а не установленная " +
                    "итоговая отметка. Сначала проверьте исходные данные, затем разберите с " +
                    "преподавателями дисциплины и задания, которые сильнее всего влияют на " +
                    "текущий результат, и составьте план улучшения.");
            }
            else if (gpa < 5f)
            {
                Add(recommendations, "Общий результат", Priority.Important,
                    "Прогнозируемый балл ниже 5 из 10. Это сигнал внимательно проверить " +
                    "текущую успеваемость. Сосредоточьтесь на невыполненных заданиях и темах, " +
                    "по которым есть пробелы; итоговые действия лучше согласовать с преподавателями.");
            }

            // 2. Развитие портфолио. Нулевые значения не считаются недостатком
            // успеваемости; формируется одно объединённое необязательное предложение.
            bool noConferenceActivity = cfg.UseConferences && s.Conferences == 0f;
            bool noSocialActivity = cfg.UseSocialActivity && s.SocialActivity == 0f;

            if (noConferenceActivity || noSocialActivity)
            {
                string opportunitiesText;
                if (noConferenceActivity && noSocialActivity)
                {
                    opportunitiesText =
                        "участие в научных конференциях или научных кружках, а также " +
                        "в студенческих проектах или общественных мероприятиях";
                }
                else if (noConferenceActivity)
                {
                    opportunitiesText = "участие в научных конференциях или научных кружках";
                }
                else
                {
                    opportunitiesText = "участие в студенческих проектах или общественных мероприятиях";
                }

                Add(recommendations, "Развитие портфолио", Priority.Suggestion,
                    "В текущих данных не отмечено " + opportunitiesText + ". Это не является " +
                    "признаком низкой успеваемости и не требует обязательных действий. Если " +
                    "развитие портфолио актуально для ваших целей, можно выбрать подходящую " +
                    "активность с учётом интересов и учебной нагрузки. При рассмотрении на " +
                    "поощрения заранее проверьте официальные критерии университета.",
                    RecommendationSection.Portfolio);
            }

            if (gpa >= 9f)
            {
                Add(recommendations, "Дополнительные возможности", Priority.Suggestion,
                    "Прогнозируемый балл высокий. При наличии интереса можно рассмотреть " +
                    "олимпиады, научные проекты или конкурсы. Проверьте официальные критерии " +
                    "участия и поощрения: прогноз системы сам по себе не подтверждает право " +
                    "на получение поддержки.",
                    RecommendationSection.Portfolio);
            }

            if (recommendations.Count == 0)
            {
                Add(recommendations, "Общая оценка", Priority.Suggestion,
                    "По введённым данным не выявлено показателей, достигших порогов " +
                    "формирования рекомендаций. Это не гарантирует отсутствия учебных " +
                    "трудностей: проверяйте актуальность данных и учитывайте обратную связь " +
                    "преподавателей.");
            }

            return recommendations
                .OrderBy(x => x.Section)
                .ThenBy(x => x.Priority)
                .ToList();
        }

        /// <summary>
        /// Возвращает заключение только по прогнозируемому баллу.
        /// </summary>
        public string GetConclusion(float gpa)
        {
            ValidateScore(gpa, "gpa");

            if (gpa >= 9f)
                return "Высокий уровень прогнозируемой успеваемости.";
            if (gpa >= 7f)
                return "Хороший уровень прогнозируемой успеваемости.";
            if (gpa >= 5f)
                return "Удовлетворительный уровень прогнозируемой успеваемости.";
            if (gpa >= 4f)
                return "Прогнозируемый результат ниже среднего. Рекомендуется проверить проблемные показатели и текущие учебные задачи.";

            return "Прогнозируемый результат низкий. Необходимо проверить исходные данные и совместно с преподавателями определить меры по улучшению успеваемости.";
        }

        private static void ValidateInputValues(StudentInput s)
        {
            if (s.TotalClasses <= 0)
                throw new ArgumentOutOfRangeException("TotalClasses",
                    "Общее количество занятий должно быть больше нуля.");

            ValidateRange("Absences", s.Absences, 0f, s.TotalClasses);
            ValidateRange("CurrentAverageGrade", s.CurrentAverageGrade, 0f, 10f);
            ValidateRange("AssignmentCompletion", s.AssignmentCompletion, 0f, 100f);
            ValidateRange("OnTimeCompletion", s.OnTimeCompletion, 0f, 100f);

            if (s.HasPreviousFinalGrade && s.Settings.UsePreviousGrade)
                ValidateRange("PreviousGrade", s.PreviousGrade, 0f, 10f);

            FieldSettings cfg = s.Settings;
            if (cfg.UseConferences)
                ValidateRange("Conferences", s.Conferences, 0f, 5f);
            if (cfg.UseSocialActivity)
                ValidateRange("SocialActivity", s.SocialActivity, 0f, 20f);
            if (cfg.UseSleepHours)
                ValidateRange("SleepHours", s.SleepHours, 0f, 12f);
            if (cfg.UseFamilySupport)
                ValidateRange("FamilySupport", s.FamilySupport, 0f, 10f);
            if (cfg.UseMotivation)
                ValidateRange("Motivation", s.Motivation, 0f, 10f);
        }

        private static void ValidateScore(float value, string parameterName)
        {
            ValidateRange(parameterName, value, 0f, 10f);
        }

        private static void ValidateRange(
            string parameterName, float value, float minimum, float maximum)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) ||
                value < minimum || value > maximum)
            {
                throw new ArgumentOutOfRangeException(
                    parameterName,
                    "Показатель должен находиться в диапазоне от " +
                    Format(minimum, "F1") + " до " + Format(maximum, "F1") + ".");
            }
        }

        private static string AbsenceWord(float count)
        {
            int n = (int)Math.Round(count);
            int last2 = n % 100;
            int last = n % 10;
            if (last2 >= 11 && last2 <= 14) return "пропусков";
            if (last == 1) return "пропуск";
            if (last >= 2 && last <= 4) return "пропуска";
            return "пропусков";
        }

        private static string ClassWord(int count)
        {
            return (count % 10 == 1 && count % 100 != 11)
                ? "занятия" : "занятий";
        }

        private static string Format(float value, string format)
        {
            return value.ToString(format, CultureInfo.CurrentCulture);
        }

        private static void Add(
            ICollection<Recommendation> recommendations,
            string category,
            Priority priority,
            string text,
            RecommendationSection section = RecommendationSection.Academic)
        {
            recommendations.Add(new Recommendation
            {
                Category = category,
                Priority = priority,
                Text = text,
                Section = section
            });
        }
    }
}
