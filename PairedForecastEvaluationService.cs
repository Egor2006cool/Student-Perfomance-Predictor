using System;
using System.Collections.Generic;
using System.Linq;
using StudentPerformancePredictor.Models;

namespace StudentPerformancePredictor.Services
{
    /// <summary>
    /// Метрики алгоритма, рассчитанные на общей выборке сравнительных случаев.
    /// Для всех трёх алгоритмов используется один и тот же набор фактических оценок.
    /// </summary>
    public class PairedForecastEvaluation
    {
        public PredictionAlgorithm Algorithm { get; set; }
        public string AlgorithmName { get; set; }
        public int SampleCount { get; set; }

        public double? MAE { get; set; }
        public double? RMSE { get; set; }
        public double? R2 { get; set; }
        public double? MeanActualGrade { get; set; }

        public bool IsR2Defined
        {
            get { return R2.HasValue; }
        }
    }

    /// <summary>
    /// Рассчитывает внешние метрики трёх алгоритмов по парным прогнозам.
    /// Каждый PairedForecastRecord содержит один фактический результат и
    /// прогнозы всех алгоритмов для одного и того же набора входных данных.
    /// Сервис не переобучает модели и не изменяет сохранённые записи.
    /// </summary>
    public class PairedForecastEvaluationService
    {
        private const double VarianceTolerance = 1e-12;

        public List<PairedForecastEvaluation> Evaluate(
            IEnumerable<PairedForecastRecord> records)
        {
            if (records == null)
                throw new ArgumentNullException("records");

            List<PairedForecastRecord> evaluatedRecords = records
                .Where(record => record != null && record.HasActualFinalGrade)
                .ToList();

            ValidateRecords(evaluatedRecords);

            var results = new List<PairedForecastEvaluation>
            {
                CalculateForAlgorithm(
                    PredictionAlgorithm.ExpertFormula,
                    evaluatedRecords,
                    record => record.ExpertFormulaPrediction),

                CalculateForAlgorithm(
                    PredictionAlgorithm.SDCA,
                    evaluatedRecords,
                    record => record.SDCAPrediction),

                CalculateForAlgorithm(
                    PredictionAlgorithm.FastForest,
                    evaluatedRecords,
                    record => record.FastForestPrediction)
            };

            return results;
        }

        private static void ValidateRecords(IList<PairedForecastRecord> records)
        {
            foreach (PairedForecastRecord record in records)
            {
                if (!IsFinite(record.ActualFinalGrade) ||
                    record.ActualFinalGrade < 0f || record.ActualFinalGrade > 10f)
                {
                    throw new InvalidOperationException(
                        "В сравнительной записи №" + record.Id +
                        " фактическая оценка должна находиться в диапазоне от 0 до 10.");
                }

                ValidatePrediction(record.Id, "экспертной формулы", record.ExpertFormulaPrediction);
                ValidatePrediction(record.Id, "SDCA", record.SDCAPrediction);
                ValidatePrediction(record.Id, "FastForest", record.FastForestPrediction);
            }
        }

        private static void ValidatePrediction(int id, string algorithmName, float prediction)
        {
            if (!IsFinite(prediction) || prediction < 0f || prediction > 10f)
            {
                throw new InvalidOperationException(
                    "В сравнительной записи №" + id + " прогноз алгоритма " + algorithmName +
                    " должен находиться в диапазоне от 0 до 10.");
            }
        }

        private static PairedForecastEvaluation CalculateForAlgorithm(
            PredictionAlgorithm algorithm,
            IList<PairedForecastRecord> records,
            Func<PairedForecastRecord, float> predictionSelector)
        {
            var result = new PairedForecastEvaluation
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

            foreach (PairedForecastRecord record in records)
            {
                double actual = record.ActualFinalGrade;
                double predicted = predictionSelector(record);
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

            // R² не определён для одного наблюдения или нулевой вариации факта.
            // Отрицательное значение допустимо и сохраняется без искусственного ограничения.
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
