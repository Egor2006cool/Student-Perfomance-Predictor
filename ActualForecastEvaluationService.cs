using System;
using System.Collections.Generic;
using System.Linq;
using StudentPerformancePredictor.Models;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Метрики качества прогнозов, рассчитанные по фактическим итоговым оценкам.
    /// Значения относятся только к сохранённым прогнозам с известной фактической оценкой.
    /// </summary>
    public class ActualForecastEvaluation
    {
        public PredictionAlgorithm Algorithm { get; set; }
        public string AlgorithmName { get; set; }
        public int SampleCount { get; set; }

        public double? MAE { get; set; }
        public double? RMSE { get; set; }
        public double? R2 { get; set; }
        public double? MeanActualGrade { get; set; }

        /// <summary>
        /// R² не рассчитывается, если наблюдений меньше двух или фактические оценки
        /// не имеют разброса. В таком случае значение R2 остаётся null.
        /// </summary>
        public bool IsR2Defined
        {
            get { return R2.HasValue; }
        }
    }

    /// <summary>
    /// Сопоставляет сохранённые прогнозы с фактическими итоговыми оценками.
    /// Не обучает и не изменяет модели, а только рассчитывает внешние метрики.
    /// </summary>
    public class ActualForecastEvaluationService
    {
        private const double VarianceTolerance = 1e-12;

        /// <summary>
        /// Рассчитывает MAE, RMSE и R² отдельно для каждого алгоритма.
        /// В расчёт попадают только записи, у которых HasActualFinalGrade = true.
        /// Для алгоритма без размеченных наблюдений возвращается результат с SampleCount = 0
        /// и пустыми метриками.
        /// </summary>
        public List<ActualForecastEvaluation> Evaluate(
            IEnumerable<StudentRecord> records)
        {
            if (records == null)
                throw new ArgumentNullException("records");

            List<StudentRecord> evaluatedRecords = records
                .Where(record => record != null && record.HasActualFinalGrade)
                .ToList();

            ValidateRecords(evaluatedRecords);

            var results = new List<ActualForecastEvaluation>();
            Array algorithms = Enum.GetValues(typeof(PredictionAlgorithm));

            foreach (PredictionAlgorithm algorithm in algorithms)
            {
                List<StudentRecord> algorithmRecords = evaluatedRecords
                    .Where(record => record.Algorithm == algorithm)
                    .ToList();

                results.Add(CalculateForAlgorithm(algorithm, algorithmRecords));
            }

            return results;
        }

        private static void ValidateRecords(IList<StudentRecord> records)
        {
            foreach (StudentRecord record in records)
            {
                if (!Enum.IsDefined(typeof(PredictionAlgorithm), record.Algorithm))
                {
                    throw new InvalidOperationException(
                        "В записи №" + record.Id + " указан неизвестный алгоритм прогнозирования.");
                }

                if (!IsFinite(record.ActualFinalGrade) ||
                    record.ActualFinalGrade < 0f || record.ActualFinalGrade > 10f)
                {
                    throw new InvalidOperationException(
                        "В записи №" + record.Id +
                        " фактическая оценка должна находиться в диапазоне от 0 до 10.");
                }

                if (!IsFinite(record.PredictedGPA) ||
                    record.PredictedGPA < 0f || record.PredictedGPA > 10f)
                {
                    throw new InvalidOperationException(
                        "В записи №" + record.Id +
                        " прогнозируемая оценка должна находиться в диапазоне от 0 до 10.");
                }
            }
        }

        private static ActualForecastEvaluation CalculateForAlgorithm(
            PredictionAlgorithm algorithm,
            IList<StudentRecord> records)
        {
            var result = new ActualForecastEvaluation
            {
                Algorithm = algorithm,
                AlgorithmName = GetAlgorithmName(algorithm),
                SampleCount = records.Count
            };

            if (records.Count == 0)
                return result;

            double meanActual = records.Average(record => (double)record.ActualFinalGrade);
            double absoluteErrorSum = 0.0;
            double squaredErrorSum = 0.0;
            double totalSumSquares = 0.0;

            foreach (StudentRecord record in records)
            {
                double actual = record.ActualFinalGrade;
                double predicted = record.PredictedGPA;
                double error = actual - predicted;
                double centeredActual = actual - meanActual;

                absoluteErrorSum += Math.Abs(error);
                squaredErrorSum += error * error;
                totalSumSquares += centeredActual * centeredActual;
            }

            double count = records.Count;
            result.MeanActualGrade = meanActual;
            result.MAE = absoluteErrorSum / count;
            result.RMSE = Math.Sqrt(squaredErrorSum / count);

            // При постоянной фактической оценке SST = 0, поэтому R² не определён.
            // Отрицательное значение R² допустимо и не ограничивается диапазоном [0; 1].
            if (records.Count >= 2 && totalSumSquares > VarianceTolerance)
                result.R2 = 1.0 - squaredErrorSum / totalSumSquares;

            return result;
        }

        private static string GetAlgorithmName(PredictionAlgorithm algorithm)
        {
            switch (algorithm)
            {
                case PredictionAlgorithm.ExpertFormula:
                    return "Экспертная формула";
                case PredictionAlgorithm.SDCA:
                    return "Линейная регрессия SDCA";
                case PredictionAlgorithm.FastForest:
                    return "Случайный лес FastForest";
                default:
                    return algorithm.ToString();
            }
        }

        private static bool IsFinite(float value)
        {
            return !float.IsNaN(value) && !float.IsInfinity(value);
        }
    }
}
