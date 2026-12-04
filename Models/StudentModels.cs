using Microsoft.ML.Data;

namespace StudentPerformancePredictor.Models
{
    /// <summary>
    /// Алгоритм, который пользователь выбирает для расчёта прогноза.
    /// </summary>
    public enum PredictionAlgorithm
    {
        ExpertFormula = 0,
        SDCA = 1,
        FastForest = 2
    }

    // Старая структура данных ML.NET.
    // Сохраняется для совместимости с прежними компонентами проекта.
    public class StudentData
    {
        [LoadColumn(0)] public float Absences { get; set; }
        [LoadColumn(1)] public float PreviousGrade { get; set; }
        [LoadColumn(2)] public float AssignmentCompletion { get; set; }
        [LoadColumn(3)] public float OnTimeCompletion { get; set; }
        [LoadColumn(4)] public float Conferences { get; set; }
        [LoadColumn(5)] public float SocialActivity { get; set; }
        [LoadColumn(6)] public float SleepHours { get; set; }
        [LoadColumn(7)] public float FamilySupport { get; set; }
        [LoadColumn(8)] public float Motivation { get; set; }

        [ColumnName("Label")]
        [LoadColumn(9)]
        public float GPA { get; set; }
    }

    public class GPAPrediction
    {
        [ColumnName("Score")]
        public float PredictedGPA { get; set; }
    }

    // Настройки использования дополнительных показателей.
    // Предыдущая оценка дополнительно контролируется признаком наличия.
    public class FieldSettings
    {
        public bool UsePreviousGrade { get; set; } = true;
        public bool UseAssignmentCompletion { get; set; } = true;
        public bool UseOnTimeCompletion { get; set; } = true;
        public bool UseConferences { get; set; } = true;
        public bool UseSocialActivity { get; set; } = true;
        public bool UseSleepHours { get; set; } = true;
        public bool UseFamilySupport { get; set; } = true;
        public bool UseMotivation { get; set; } = true;
    }

    // Данные, вводимые пользователем для анализа и прогнозирования.
    // Фактическая итоговая оценка сюда не входит: она фиксируется позднее,
    // когда результат учебного периода уже известен.
    public class StudentInput
    {
        public string StudentName { get; set; } = "Студент";

        // Данные для расчёта посещаемости.
        public int TotalClasses { get; set; }
        public float Absences { get; set; }

        // Посещаемость вычисляется программой.
        public float AttendanceRate => TotalClasses > 0
            ? (TotalClasses - Absences) / TotalClasses * 100f
            : 0f;

        // Основные академические показатели.
        public float CurrentAverageGrade { get; set; }
        public float AssignmentCompletion { get; set; }
        public float OnTimeCompletion { get; set; }

        // Предыдущая итоговая оценка необязательна.
        public bool HasPreviousFinalGrade { get; set; }
        public float PreviousGrade { get; set; }

        // Дополнительные показатели для профиля и рекомендаций.
        public float Conferences { get; set; }
        public float SocialActivity { get; set; }
        public float SleepHours { get; set; }
        public float FamilySupport { get; set; }
        public float Motivation { get; set; }

        // Выбранный пользователем алгоритм прогнозирования.
        public PredictionAlgorithm SelectedAlgorithm { get; set; } = PredictionAlgorithm.SDCA;

        public FieldSettings Settings { get; set; } = new FieldSettings();
    }

    // Результат прогнозирования. Метрики относятся к тестовой выборке модели,
    // а не к точности прогноза для конкретного студента.
    public class PredictionResult
    {
        public float PredictedGPA { get; set; }
        public float ModelR2 { get; set; }
        public float ModelMAE { get; set; }
        public float ModelRMSE { get; set; }
        public PredictionAlgorithm Algorithm { get; set; } = PredictionAlgorithm.ExpertFormula;
    }

    // Запись истории прогнозов.
    // Один StudentRecord соответствует одному сохранённому прогнозу.
    // Фактическая оценка заполняется позднее, после завершения учебного периода.
    public class StudentRecord
    {
        public int Id { get; set; }
        public string StudentName { get; set; }
        public string CreatedAt { get; set; }

        public int TotalClasses { get; set; }
        public float Absences { get; set; }
        public float AttendanceRate => TotalClasses > 0
            ? (TotalClasses - Absences) / TotalClasses * 100f
            : 0f;

        public float CurrentAverageGrade { get; set; }
        public float PreviousGrade { get; set; }
        public bool HasPreviousFinalGrade { get; set; }
        public float AssignmentCompletion { get; set; }
        public float OnTimeCompletion { get; set; }
        public float Conferences { get; set; }
        public float SocialActivity { get; set; }
        public float SleepHours { get; set; }
        public float FamilySupport { get; set; }
        public float Motivation { get; set; }

        public bool UsePreviousGrade { get; set; }
        public bool UseAssignmentCompletion { get; set; }
        public bool UseOnTimeCompletion { get; set; }
        public bool UseConferences { get; set; }
        public bool UseSocialActivity { get; set; }
        public bool UseSleepHours { get; set; }
        public bool UseFamilySupport { get; set; }
        public bool UseMotivation { get; set; }

        public PredictionAlgorithm Algorithm { get; set; } = PredictionAlgorithm.ExpertFormula;
        public float PredictedGPA { get; set; }
        public float ModelR2 { get; set; }
        public float ModelMAE { get; set; }
        public float ModelRMSE { get; set; }
        public string Conclusion { get; set; }

        // Фактическая оценка появляется после того, как она стала известна.
        // HasActualFinalGrade позволяет отличить отсутствующие данные от оценки 0.
        public bool HasActualFinalGrade { get; set; }
        public float ActualFinalGrade { get; set; }
        public string ActualFinalGradeRecordedAt { get; set; }
    }

    /// <summary>
    /// Результаты одновременного расчёта всех трёх алгоритмов
    /// для одного и того же набора входных данных.
    /// </summary>
    public class PairedPredictionSet
    {
        public PredictionResult ExpertFormula { get; set; }
        public PredictionResult Sdca { get; set; }
        public PredictionResult FastForest { get; set; }
    }

    /// <summary>
    /// Сравнительный случай: один набор входных данных, три прогноза
    /// и одна общая фактическая итоговая оценка.
    /// Используется для корректного попарного сравнения алгоритмов.
    /// </summary>
    public class PairedForecastRecord
    {
        public int Id { get; set; }
        public string CreatedAt { get; set; }

        // Исходные данные сохраняются целиком, чтобы сравнение можно было
        // воспроизвести и проверить позднее.
        public StudentInput Input { get; set; } = new StudentInput();

        // Прогнозы всех алгоритмов рассчитаны для одного Input.
        public float ExpertFormulaPrediction { get; set; }
        public float SDCAPrediction { get; set; }
        public float FastForestPrediction { get; set; }

        // Одна фактическая оценка применяется ко всем трём прогнозам.
        public bool HasActualFinalGrade { get; set; }
        public float ActualFinalGrade { get; set; }
        public string ActualFinalGradeRecordedAt { get; set; }
    }

}
