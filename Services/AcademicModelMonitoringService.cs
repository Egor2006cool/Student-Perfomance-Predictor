using System;
using System.Collections.Generic;
using System.Linq;
using StudentPerformancePredictor.Models;

namespace StudentPerformancePredictor.Services
{
    public sealed class AcademicFeatureShiftItem
    {
        public string FeatureName { get; set; }
        public int BaselineSampleCount { get; set; }
        public int RecentSampleCount { get; set; }
        public double? BaselineMean { get; set; }
        public double? RecentMean { get; set; }
        public double? MeanDifference { get; set; }
        public double? StandardizedMeanDifference { get; set; }
        public bool IsAvailable { get; set; }
    }

    public sealed class AcademicPredictionErrorTrend
    {
        public string ModelName { get; set; }
        public int BaselineSampleCount { get; set; }
        public int RecentSampleCount { get; set; }
        public double? BaselineMAE { get; set; }
        public double? RecentMAE { get; set; }
        public double? MAEChange { get; set; }
        public double? BaselineRMSE { get; set; }
        public double? RecentRMSE { get; set; }
        public double? RMSEChange { get; set; }
        public double? BaselineBias { get; set; }
        public double? RecentBias { get; set; }
        public bool IsAvailable { get; set; }
    }

    public sealed class AcademicModelMonitoringResult
    {
        public int TotalCaseCount { get; set; }
        public int BaselineCaseCount { get; set; }
        public int RecentCaseCount { get; set; }
        public int EvaluatedCaseCount { get; set; }
        public int BaselineEvaluatedCount { get; set; }
        public int RecentEvaluatedCount { get; set; }
        public int BaselineFirstId { get; set; }
        public int BaselineLastId { get; set; }
        public int RecentFirstId { get; set; }
        public int RecentLastId { get; set; }
        public IList<AcademicFeatureShiftItem> FeatureShifts { get; set; }
        public IList<AcademicPredictionErrorTrend> ErrorTrends { get; set; }
        public string MethodologyNotice { get; set; }
    }

    /// <summary>
    /// Сопоставляет более раннюю и более позднюю части истории парных прогнозов.
    /// Использует только входные признаки и фактические оценки, не переобучает модели.
    /// </summary>
    public sealed class AcademicModelMonitoringService
    {
        private const int MinimumFeatureWindowSize = 10;
        private const int MinimumLabeledWindowSize = 5;
        private const double VarianceTolerance = 1e-12;

        private sealed class ErrorMetrics
        {
            public double MAE { get; set; }
            public double RMSE { get; set; }
            public double Bias { get; set; }
        }

        public AcademicModelMonitoringResult Analyze(
            IEnumerable<PairedForecastRecord> sourceRecords)
        {
            if (sourceRecords == null)
                throw new ArgumentNullException("sourceRecords");

            List<PairedForecastRecord> records = sourceRecords
                .Where(record => record != null)
                .OrderBy(record => record.Id)
                .ToList();

            if (records.Count == 0)
            {
                return new AcademicModelMonitoringResult
                {
                    FeatureShifts = new List<AcademicFeatureShiftItem>(),
                    ErrorTrends = new List<AcademicPredictionErrorTrend>(),
                    MethodologyNotice =
                        "В истории пока нет парных прогнозов. Сначала сохраните несколько сравнительных случаев, " +
                        "а после появления итоговых оценок вернитесь к мониторингу."
                };
            }

            ValidateInputRecords(records);

            int baselineCount = records.Count / 2;
            List<PairedForecastRecord> baseline = records.Take(baselineCount).ToList();
            List<PairedForecastRecord> recent = records.Skip(baselineCount).ToList();

            List<PairedForecastRecord> baselineEvaluated =
                baseline.Where(record => record.HasActualFinalGrade).ToList();
            List<PairedForecastRecord> recentEvaluated =
                recent.Where(record => record.HasActualFinalGrade).ToList();

            List<PairedForecastRecord> allEvaluated =
                records.Where(record => record.HasActualFinalGrade).ToList();

            return new AcademicModelMonitoringResult
            {
                TotalCaseCount = records.Count,
                BaselineCaseCount = baseline.Count,
                RecentCaseCount = recent.Count,
                EvaluatedCaseCount = allEvaluated.Count,
                BaselineEvaluatedCount = baselineEvaluated.Count,
                RecentEvaluatedCount = recentEvaluated.Count,
                BaselineFirstId = baseline.Count > 0 ? baseline[0].Id : 0,
                BaselineLastId = baseline.Count > 0 ? baseline[baseline.Count - 1].Id : 0,
                RecentFirstId = recent.Count > 0 ? recent[0].Id : 0,
                RecentLastId = recent.Count > 0 ? recent[recent.Count - 1].Id : 0,
                FeatureShifts = BuildFeatureShifts(baseline, recent),
                ErrorTrends = BuildErrorTrends(baselineEvaluated, recentEvaluated),
                MethodologyNotice = BuildMethodologyNotice(
                    records.Count,
                    baseline.Count,
                    recent.Count,
                    allEvaluated.Count,
                    baselineEvaluated.Count,
                    recentEvaluated.Count)
            };
        }

        private static IList<AcademicFeatureShiftItem> BuildFeatureShifts(
            IList<PairedForecastRecord> baseline,
            IList<PairedForecastRecord> recent)
        {
            List<AcademicFeatureShiftItem> result = new List<AcademicFeatureShiftItem>();

            AddFeatureShift(result, "Посещаемость, %",
                baseline.Select(record => (double)record.Input.AttendanceRate),
                recent.Select(record => (double)record.Input.AttendanceRate));

            AddFeatureShift(result, "Текущий средний балл",
                baseline.Select(record => (double)record.Input.CurrentAverageGrade),
                recent.Select(record => (double)record.Input.CurrentAverageGrade));

            AddFeatureShift(result, "Выполнение заданий, %",
                baseline.Select(record => (double)record.Input.AssignmentCompletion),
                recent.Select(record => (double)record.Input.AssignmentCompletion));

            AddFeatureShift(result, "Своевременность, %",
                baseline.Select(record => (double)record.Input.OnTimeCompletion),
                recent.Select(record => (double)record.Input.OnTimeCompletion));

            AddFeatureShift(result, "Предыдущая итоговая оценка",
                baseline.Where(record => record.Input.HasPreviousFinalGrade)
                    .Select(record => (double)record.Input.PreviousGrade),
                recent.Where(record => record.Input.HasPreviousFinalGrade)
                    .Select(record => (double)record.Input.PreviousGrade));

            AddFeatureShift(result, "Наличие предыдущей оценки, %",
                baseline.Select(record => record.Input.HasPreviousFinalGrade ? 100.0 : 0.0),
                recent.Select(record => record.Input.HasPreviousFinalGrade ? 100.0 : 0.0));

            return result;
        }

        private static void AddFeatureShift(
            IList<AcademicFeatureShiftItem> destination,
            string featureName,
            IEnumerable<double> baselineSource,
            IEnumerable<double> recentSource)
        {
            List<double> baseline = baselineSource.ToList();
            List<double> recent = recentSource.ToList();
            bool available = baseline.Count >= MinimumFeatureWindowSize &&
                recent.Count >= MinimumFeatureWindowSize;

            AcademicFeatureShiftItem item = new AcademicFeatureShiftItem
            {
                FeatureName = featureName,
                BaselineSampleCount = baseline.Count,
                RecentSampleCount = recent.Count,
                IsAvailable = available
            };

            if (available)
            {
                double baselineMean = baseline.Average();
                double recentMean = recent.Average();
                double baselineVariance = SampleVariance(baseline);
                double recentVariance = SampleVariance(recent);

                double pooledVariance =
                    ((baseline.Count - 1) * baselineVariance +
                     (recent.Count - 1) * recentVariance) /
                    (baseline.Count + recent.Count - 2);

                double pooledStandardDeviation = Math.Sqrt(Math.Max(0.0, pooledVariance));
                double difference = recentMean - baselineMean;

                item.BaselineMean = baselineMean;
                item.RecentMean = recentMean;
                item.MeanDifference = difference;

                if (pooledStandardDeviation > VarianceTolerance)
                    item.StandardizedMeanDifference = difference / pooledStandardDeviation;
                else if (Math.Abs(difference) <= VarianceTolerance)
                    item.StandardizedMeanDifference = 0.0;
            }

            destination.Add(item);
        }

        private static IList<AcademicPredictionErrorTrend> BuildErrorTrends(
            IList<PairedForecastRecord> baseline,
            IList<PairedForecastRecord> recent)
        {
            Func<PairedForecastRecord, float>[] selectors =
            {
                record => record.ExpertFormulaPrediction,
                record => record.SDCAPrediction,
                record => record.FastForestPrediction
            };

            string[] names =
            {
                "Экспертная формула",
                "Линейная регрессия SDCA",
                "FastForest"
            };

            List<AcademicPredictionErrorTrend> result =
                new List<AcademicPredictionErrorTrend>();

            for (int i = 0; i < names.Length; i++)
            {
                AcademicPredictionErrorTrend item = new AcademicPredictionErrorTrend
                {
                    ModelName = names[i],
                    BaselineSampleCount = baseline.Count,
                    RecentSampleCount = recent.Count,
                    IsAvailable = baseline.Count >= MinimumLabeledWindowSize &&
                        recent.Count >= MinimumLabeledWindowSize
                };

                if (item.IsAvailable)
                {
                    ErrorMetrics oldMetrics = CalculateErrorMetrics(baseline, selectors[i]);
                    ErrorMetrics newMetrics = CalculateErrorMetrics(recent, selectors[i]);

                    item.BaselineMAE = oldMetrics.MAE;
                    item.RecentMAE = newMetrics.MAE;
                    item.MAEChange = newMetrics.MAE - oldMetrics.MAE;
                    item.BaselineRMSE = oldMetrics.RMSE;
                    item.RecentRMSE = newMetrics.RMSE;
                    item.RMSEChange = newMetrics.RMSE - oldMetrics.RMSE;
                    item.BaselineBias = oldMetrics.Bias;
                    item.RecentBias = newMetrics.Bias;
                }

                result.Add(item);
            }

            return result;
        }

        private static ErrorMetrics CalculateErrorMetrics(
            IList<PairedForecastRecord> records,
            Func<PairedForecastRecord, float> predictionSelector)
        {
            double absoluteErrorSum = 0.0;
            double squaredErrorSum = 0.0;
            double signedErrorSum = 0.0;

            foreach (PairedForecastRecord record in records)
            {
                double error = record.ActualFinalGrade - predictionSelector(record);
                absoluteErrorSum += Math.Abs(error);
                squaredErrorSum += error * error;
                signedErrorSum += error;
            }

            double count = records.Count;
            return new ErrorMetrics
            {
                MAE = absoluteErrorSum / count,
                RMSE = Math.Sqrt(squaredErrorSum / count),
                Bias = signedErrorSum / count
            };
        }

        private static double SampleVariance(IList<double> values)
        {
            if (values == null || values.Count < 2)
                return 0.0;

            double mean = values.Average();
            double sum = 0.0;

            for (int i = 0; i < values.Count; i++)
            {
                double difference = values[i] - mean;
                sum += difference * difference;
            }

            return sum / (values.Count - 1);
        }

        private static void ValidateInputRecords(IList<PairedForecastRecord> records)
        {
            foreach (PairedForecastRecord record in records)
            {
                if (record.Input == null)
                    throw new InvalidOperationException(
                        "В сравнительной записи №" + record.Id + " отсутствуют входные данные.");

                StudentInput input = record.Input;

                EnsureRange(input.AttendanceRate, 0.0f, 100.0f,
                    "Посещаемость, запись №" + record.Id);
                EnsureRange(input.CurrentAverageGrade, 0.0f, 10.0f,
                    "Текущий средний балл, запись №" + record.Id);
                EnsureRange(input.AssignmentCompletion, 0.0f, 100.0f,
                    "Выполнение заданий, запись №" + record.Id);
                EnsureRange(input.OnTimeCompletion, 0.0f, 100.0f,
                    "Своевременность, запись №" + record.Id);

                if (input.HasPreviousFinalGrade)
                    EnsureRange(input.PreviousGrade, 0.0f, 10.0f,
                        "Предыдущая итоговая оценка, запись №" + record.Id);

                if (record.HasActualFinalGrade)
                {
                    EnsureRange(record.ActualFinalGrade, 0.0f, 10.0f,
                        "Фактическая оценка, запись №" + record.Id);
                    EnsureRange(record.ExpertFormulaPrediction, 0.0f, 10.0f,
                        "Прогноз экспертной формулы, запись №" + record.Id);
                    EnsureRange(record.SDCAPrediction, 0.0f, 10.0f,
                        "Прогноз SDCA, запись №" + record.Id);
                    EnsureRange(record.FastForestPrediction, 0.0f, 10.0f,
                        "Прогноз FastForest, запись №" + record.Id);
                }
            }
        }

        private static void EnsureRange(float value, float minimum, float maximum, string fieldName)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) ||
                value < minimum || value > maximum)
            {
                throw new InvalidOperationException(
                    fieldName + ": значение должно находиться в диапазоне от " +
                    minimum + " до " + maximum + ".");
            }
        }

        private static string BuildMethodologyNotice(
            int totalCount,
            int baselineCount,
            int recentCount,
            int evaluatedCount,
            int baselineEvaluatedCount,
            int recentEvaluatedCount)
        {
            string note =
                "История парных прогнозов отсортирована по возрастанию идентификатора записи и разделена " +
                "на две последовательные части: более раннюю и более позднюю. Сдвиг признаков рассчитывается " +
                "по средним значениям; стандартизированная разница средних (SMD) равна разности средних, " +
                "делённой на объединённое стандартное отклонение. Это описательный индикатор, а не формальный " +
                "статистический тест и не автоматическое доказательство ухудшения модели. " +
                "Для ошибок используются только случаи с внесённой фактической оценкой. В каждой временной " +
                "части все три алгоритма оцениваются на одинаковых парных случаях. " +
                "Для вывода по признаку требуется не менее " + MinimumFeatureWindowSize +
                " наблюдений в каждой части; для ошибки — не менее " +
                MinimumLabeledWindowSize + " размеченных случаев в каждой части.";

            return note + Environment.NewLine + Environment.NewLine +
                "Всего парных случаев: " + totalCount +
                " (ранняя часть: " + baselineCount +
                ", поздняя часть: " + recentCount +
                "). С фактическими оценками: " + evaluatedCount +
                " (ранняя часть: " + baselineEvaluatedCount +
                ", поздняя часть: " + recentEvaluatedCount + ").";
        }
    }
}