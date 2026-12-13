using System;
using System.Collections.Generic;
using StudentPerformancePredictor.Models;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Сценарии формирования целевой итоговой оценки в синтетическом эксперименте.
    /// Во всех сценариях распределение входных характеристик при одинаковом Seed одинаково;
    /// меняется только правило формирования FinalGrade.
    /// </summary>
    public enum SyntheticAcademicScenario
    {
        /// <summary>
        /// Контрольный сценарий: целевая оценка формируется по той же экспертной формуле,
        /// которую использует базовый метод сравнения.
        /// </summary>
        WeightedControl = 0,

        /// <summary>
        /// Независимый линейный сценарий: целевая оценка формируется линейной формулой
        /// с коэффициентами, отличающимися от коэффициентов базового метода.
        /// </summary>
        IndependentLinear = 1,

        /// <summary>
        /// Нелинейный сценарий: базовая линейная часть дополняется пороговыми эффектами,
        /// взаимодействием факторов и условным бонусом за совместно высокие показатели.
        /// </summary>
        Nonlinear = 2
    }

    /// <summary>
    /// Параметры генерации синтетических академических данных.
    /// Все значения являются явно заданными допущениями эксперимента,
    /// а не эмпирическими оценками поведения реальных студентов.
    /// </summary>
    public class SyntheticAcademicDataOptions
    {
        public int RecordCount { get; set; }
        public int Seed { get; set; }
        public double MissingPreviousGradeProbability { get; set; }
        public double NoiseStandardDeviation { get; set; }
        public SyntheticAcademicScenario Scenario { get; set; }

        // Коэффициенты контрольного сценария. Их сумма должна равняться 1.
        public double CurrentAverageGradeWeight { get; set; }
        public double AttendanceWeight { get; set; }
        public double AssignmentCompletionWeight { get; set; }
        public double OnTimeCompletionWeight { get; set; }
        public double PreviousFinalGradeWeight { get; set; }

        public SyntheticAcademicDataOptions()
        {
            RecordCount = AcademicModelConfiguration.DefaultRecordCount;
            Seed = AcademicModelConfiguration.DefaultDataSeed;
            MissingPreviousGradeProbability = AcademicModelConfiguration.MissingPreviousGradeProbability;
            NoiseStandardDeviation = AcademicModelConfiguration.NoiseStandardDeviation;
            Scenario = AcademicModelConfiguration.DefaultExperimentScenario;

            CurrentAverageGradeWeight = 0.45;
            AttendanceWeight = 0.15;
            AssignmentCompletionWeight = 0.15;
            OnTimeCompletionWeight = 0.10;
            PreviousFinalGradeWeight = 0.15;
        }
    }

    /// <summary>
    /// Создаёт воспроизводимую синтетическую выборку с коррелированными академическими
    /// показателями. Данные не являются сведениями о реальных студентах.
    /// </summary>
    public class SyntheticAcademicDataGenerator
    {
        private readonly SyntheticAcademicDataOptions _options;

        public SyntheticAcademicDataGenerator()
            : this(new SyntheticAcademicDataOptions())
        {
        }

        public SyntheticAcademicDataGenerator(SyntheticAcademicDataOptions options)
        {
            if (options == null)
            {
                throw new ArgumentNullException("options");
            }

            ValidateOptions(options);
            _options = options;
        }

        public List<AcademicObservation> Generate()
        {
            return Generate(_options.RecordCount, _options.Seed);
        }

        public List<AcademicObservation> Generate(int count, int seed)
        {
            if (count <= 0)
            {
                throw new ArgumentOutOfRangeException("count", "Количество записей должно быть больше нуля.");
            }

            Random random = new Random(seed);
            List<AcademicObservation> observations = new List<AcademicObservation>(count);

            for (int i = 0; i < count; i++)
            {
                // Два скрытых фактора создают правдоподобные корреляции между наблюдаемыми показателями.
                double academicAbility = Clamp(NextStandardNormal(random), -2.3, 2.3);
                double studyDiscipline = Clamp(NextStandardNormal(random), -2.3, 2.3);

                double attendanceRate = Clamp(
                    78.0 + 5.0 * academicAbility + 10.0 * studyDiscipline + 9.0 * NextStandardNormal(random),
                    0.0, 100.0);

                double currentAverageGrade = Clamp(
                    6.0 + 1.25 * academicAbility + 0.35 * studyDiscipline + 0.75 * NextStandardNormal(random),
                    0.0, 10.0);

                double assignmentCompletionRate = Clamp(
                    70.0 + 9.0 * academicAbility + 8.0 * studyDiscipline + 11.0 * NextStandardNormal(random),
                    0.0, 100.0);

                double onTimeCompletionRate = Clamp(
                    66.0 + 6.0 * academicAbility + 12.0 * studyDiscipline + 12.0 * NextStandardNormal(random),
                    0.0, 100.0);

                bool hasPreviousGrade = random.NextDouble() >= _options.MissingPreviousGradeProbability;
                double previousFinalGrade = hasPreviousGrade
                    ? Clamp(
                        6.0 + 1.10 * academicAbility + 0.40 * studyDiscipline + 1.00 * NextStandardNormal(random),
                        0.0, 10.0)
                    : 0.0;

                double finalGrade = GenerateFinalGrade(
                    currentAverageGrade,
                    attendanceRate,
                    assignmentCompletionRate,
                    onTimeCompletionRate,
                    previousFinalGrade,
                    hasPreviousGrade,
                    random);

                observations.Add(new AcademicObservation
                {
                    AttendanceRate = (float)attendanceRate,
                    CurrentAverageGrade = (float)currentAverageGrade,
                    AssignmentCompletionRate = (float)assignmentCompletionRate,
                    OnTimeCompletionRate = (float)onTimeCompletionRate,
                    PreviousFinalGrade = (float)previousFinalGrade,
                    HasPreviousFinalGrade = hasPreviousGrade ? 1.0f : 0.0f,
                    FinalGrade = (float)finalGrade
                });
            }

            return observations;
        }

        /// <summary>
        /// Человекочитаемое название сценария для интерфейса и отчётов.
        /// </summary>
        public static string GetScenarioName(SyntheticAcademicScenario scenario)
        {
            switch (scenario)
            {
                case SyntheticAcademicScenario.WeightedControl:
                    return "Контрольная экспертная зависимость";
                case SyntheticAcademicScenario.IndependentLinear:
                    return "Независимая линейная зависимость";
                case SyntheticAcademicScenario.Nonlinear:
                    return "Нелинейная зависимость";
                default:
                    throw new ArgumentOutOfRangeException("scenario", "Неизвестный сценарий генерации данных.");
            }
        }

        /// <summary>
        /// Описание предположений, заложенных в сценарий.
        /// </summary>
        public static string GetScenarioDescription(SyntheticAcademicScenario scenario)
        {
            switch (scenario)
            {
                case SyntheticAcademicScenario.WeightedControl:
                    return "Контрольный сценарий. Итоговая оценка формируется по экспертной взвешенной формуле, совпадающей с формулой базового метода, с добавлением случайного шума.";
                case SyntheticAcademicScenario.IndependentLinear:
                    return "Целевая оценка формируется линейной зависимостью с коэффициентами, отличающимися от весов базовой экспертной модели. Этот сценарий проверяет способность обучаемой линейной регрессии восстановить другую линейную закономерность.";
                case SyntheticAcademicScenario.Nonlinear:
                    return "Целевая оценка формируется нелинейным правилом: линейная базовая часть дополнена пороговыми штрафами, взаимодействием текущего балла и выполнения заданий, а также условным бонусом за совместно высокие показатели.";
                default:
                    throw new ArgumentOutOfRangeException("scenario", "Неизвестный сценарий генерации данных.");
            }
        }

        /// <summary>
        /// Точная словесная запись целевой зависимости для описания эксперимента.
        /// Проценты в формулах предварительно переводятся в шкалу 0..10.
        /// </summary>
        public static string GetTargetFormulaDescription(SyntheticAcademicScenario scenario)
        {
            switch (scenario)
            {
                case SyntheticAcademicScenario.WeightedControl:
                    return "y = (0,45·G + 0,15·A + 0,15·D + 0,10·T + 0,15·P) / сумму активных весов + ε; при отсутствии P его слагаемое и вес исключаются.";
                case SyntheticAcademicScenario.IndependentLinear:
                    return "y = (0,25·G + 0,20·A + 0,20·D + 0,10·T + 0,25·P) / сумму активных весов + ε; при отсутствии P его слагаемое и вес исключаются.";
                case SyntheticAcademicScenario.Nonlinear:
                    return "y = B − 0,025·max(0; 70−A%) − 0,025·max(0; 60−D%) − 0,010·max(0; 55−T%) + 0,035·(G−5)·(D−5) + H + ε, где B — нормированная базовая сумма с весами 0,30/0,15/0,20/0,10/0,25, а H=0,25 при A%≥85, D%≥80 и T%≥75, иначе 0. При отсутствии P её вес исключается и сумма перенормируется.";
                default:
                    throw new ArgumentOutOfRangeException("scenario", "Неизвестный сценарий генерации данных.");
            }
        }

        private double GenerateFinalGrade(
            double currentAverageGrade,
            double attendanceRate,
            double assignmentCompletionRate,
            double onTimeCompletionRate,
            double previousFinalGrade,
            bool hasPreviousGrade,
            Random random)
        {
            switch (_options.Scenario)
            {
                case SyntheticAcademicScenario.WeightedControl:
                    return GenerateWeightedControlGrade(
                        currentAverageGrade, attendanceRate, assignmentCompletionRate,
                        onTimeCompletionRate, previousFinalGrade, hasPreviousGrade, random);

                case SyntheticAcademicScenario.IndependentLinear:
                    return GenerateIndependentLinearGrade(
                        currentAverageGrade, attendanceRate, assignmentCompletionRate,
                        onTimeCompletionRate, previousFinalGrade, hasPreviousGrade, random);

                case SyntheticAcademicScenario.Nonlinear:
                    return GenerateNonlinearGrade(
                        currentAverageGrade, attendanceRate, assignmentCompletionRate,
                        onTimeCompletionRate, previousFinalGrade, hasPreviousGrade, random);

                default:
                    throw new ArgumentOutOfRangeException("_options.Scenario", "Неизвестный сценарий генерации данных.");
            }
        }

        /// <summary>
        /// Сохранён без изменения вычислительной последовательности исходного эксперимента.
        /// При Seed=42 входные показатели и итоговые оценки контрольного сценария остаются воспроизводимыми.
        /// </summary>
        private double GenerateWeightedControlGrade(
            double currentAverageGrade,
            double attendanceRate,
            double assignmentCompletionRate,
            double onTimeCompletionRate,
            double previousFinalGrade,
            bool hasPreviousGrade,
            Random random)
        {
            double weightedSum =
                _options.CurrentAverageGradeWeight * currentAverageGrade +
                _options.AttendanceWeight * (attendanceRate / 10.0) +
                _options.AssignmentCompletionWeight * (assignmentCompletionRate / 10.0) +
                _options.OnTimeCompletionWeight * (onTimeCompletionRate / 10.0);

            double activeWeight =
                _options.CurrentAverageGradeWeight +
                _options.AttendanceWeight +
                _options.AssignmentCompletionWeight +
                _options.OnTimeCompletionWeight;

            if (hasPreviousGrade)
            {
                weightedSum += _options.PreviousFinalGradeWeight * previousFinalGrade;
                activeWeight += _options.PreviousFinalGradeWeight;
            }

            double expectedGrade = activeWeight > 0.0 ? weightedSum / activeWeight : 0.0;
            double noise = NextStandardNormal(random) * _options.NoiseStandardDeviation;
            return Clamp(expectedGrade + noise, 0.0, 10.0);
        }

        /// <summary>
        /// Независимая линейная зависимость. Её коэффициенты намеренно отличаются
        /// от коэффициентов взвешенного базового метода.
        /// </summary>
        private double GenerateIndependentLinearGrade(
            double currentAverageGrade,
            double attendanceRate,
            double assignmentCompletionRate,
            double onTimeCompletionRate,
            double previousFinalGrade,
            bool hasPreviousGrade,
            Random random)
        {
            const double currentGradeWeight = 0.25;
            const double attendanceWeight = 0.20;
            const double assignmentWeight = 0.20;
            const double onTimeWeight = 0.10;
            const double previousGradeWeight = 0.25;

            double weightedSum =
                currentGradeWeight * currentAverageGrade +
                attendanceWeight * (attendanceRate / 10.0) +
                assignmentWeight * (assignmentCompletionRate / 10.0) +
                onTimeWeight * (onTimeCompletionRate / 10.0);
            double activeWeight = currentGradeWeight + attendanceWeight + assignmentWeight + onTimeWeight;

            if (hasPreviousGrade)
            {
                weightedSum += previousGradeWeight * previousFinalGrade;
                activeWeight += previousGradeWeight;
            }

            double expectedGrade = activeWeight > 0.0 ? weightedSum / activeWeight : 0.0;
            double noise = NextStandardNormal(random) * _options.NoiseStandardDeviation;
            return Clamp(expectedGrade + noise, 0.0, 10.0);
        }

        /// <summary>
        /// Нелинейная зависимость с тремя пороговыми эффектами, одним взаимодействием
        /// показателей и условным бонусом. Все компоненты заданы явно для воспроизводимости.
        /// </summary>
        private double GenerateNonlinearGrade(
            double currentAverageGrade,
            double attendanceRate,
            double assignmentCompletionRate,
            double onTimeCompletionRate,
            double previousFinalGrade,
            bool hasPreviousGrade,
            Random random)
        {
            const double currentGradeWeight = 0.30;
            const double attendanceWeight = 0.15;
            const double assignmentWeight = 0.20;
            const double onTimeWeight = 0.10;
            const double previousGradeWeight = 0.25;

            double weightedSum =
                currentGradeWeight * currentAverageGrade +
                attendanceWeight * (attendanceRate / 10.0) +
                assignmentWeight * (assignmentCompletionRate / 10.0) +
                onTimeWeight * (onTimeCompletionRate / 10.0);
            double activeWeight = currentGradeWeight + attendanceWeight + assignmentWeight + onTimeWeight;

            if (hasPreviousGrade)
            {
                weightedSum += previousGradeWeight * previousFinalGrade;
                activeWeight += previousGradeWeight;
            }

            double baseGrade = activeWeight > 0.0 ? weightedSum / activeWeight : 0.0;

            // Пороговые штрафы: влияние показателя меняется после заданного порога.
            double attendancePenalty = 0.025 * Math.Max(0.0, 70.0 - attendanceRate);
            double assignmentPenalty = 0.025 * Math.Max(0.0, 60.0 - assignmentCompletionRate);
            double onTimePenalty = 0.010 * Math.Max(0.0, 55.0 - onTimeCompletionRate);

            // Взаимодействие двух факторов: вклад текущего балла зависит от выполнения заданий.
            double interaction = 0.035 * (currentAverageGrade - 5.0) *
                (assignmentCompletionRate / 10.0 - 5.0);

            // Дополнительный эффект возникает только при одновременном достижении трёх порогов.
            double highPerformanceBonus =
                attendanceRate >= 85.0 && assignmentCompletionRate >= 80.0 && onTimeCompletionRate >= 75.0
                    ? 0.25
                    : 0.0;

            double noise = NextStandardNormal(random) * _options.NoiseStandardDeviation;
            double finalGrade = baseGrade - attendancePenalty - assignmentPenalty - onTimePenalty +
                interaction + highPerformanceBonus + noise;

            return Clamp(finalGrade, 0.0, 10.0);
        }

        private static void ValidateOptions(SyntheticAcademicDataOptions options)
        {
            if (options.RecordCount <= 0)
            {
                throw new ArgumentOutOfRangeException("options.RecordCount");
            }

            if (options.MissingPreviousGradeProbability < 0.0 || options.MissingPreviousGradeProbability > 1.0 ||
                !IsFinite(options.MissingPreviousGradeProbability))
            {
                throw new ArgumentOutOfRangeException("options.MissingPreviousGradeProbability");
            }

            if (!IsFinite(options.NoiseStandardDeviation) || options.NoiseStandardDeviation < 0.0)
            {
                throw new ArgumentOutOfRangeException("options.NoiseStandardDeviation");
            }

            if (!Enum.IsDefined(typeof(SyntheticAcademicScenario), options.Scenario))
            {
                throw new ArgumentOutOfRangeException("options.Scenario", "Неизвестный сценарий генерации данных.");
            }

            double weightSum =
                options.CurrentAverageGradeWeight +
                options.AttendanceWeight +
                options.AssignmentCompletionWeight +
                options.OnTimeCompletionWeight +
                options.PreviousFinalGradeWeight;

            if (!IsFinite(options.CurrentAverageGradeWeight) ||
                !IsFinite(options.AttendanceWeight) ||
                !IsFinite(options.AssignmentCompletionWeight) ||
                !IsFinite(options.OnTimeCompletionWeight) ||
                !IsFinite(options.PreviousFinalGradeWeight) ||
                options.CurrentAverageGradeWeight < 0.0 ||
                options.AttendanceWeight < 0.0 ||
                options.AssignmentCompletionWeight < 0.0 ||
                options.OnTimeCompletionWeight < 0.0 ||
                options.PreviousFinalGradeWeight < 0.0)
            {
                throw new ArgumentOutOfRangeException("options", "Веса должны быть конечными неотрицательными числами.");
            }

            if (Math.Abs(weightSum - 1.0) > 0.000001)
            {
                throw new ArgumentException("Сумма весов контрольного сценария должна быть равна 1.", "options");
            }
        }

        private static double NextStandardNormal(Random random)
        {
            // Преобразование Бокса — Мюллера: две равномерные величины дают нормальную.
            double u1 = 1.0 - random.NextDouble();
            double u2 = 1.0 - random.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static double Clamp(double value, double minimum, double maximum)
        {
            if (value < minimum)
            {
                return minimum;
            }

            if (value > maximum)
            {
                return maximum;
            }

            return value;
        }
    }
}
