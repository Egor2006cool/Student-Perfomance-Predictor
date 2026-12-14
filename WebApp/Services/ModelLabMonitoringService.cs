using System;
using System.Collections.Generic;
using System.Linq;
using StudentPerformance.Web.Data;

namespace StudentPerformance.Web.Services;

public sealed class ModelLabFeatureShift
{
    public string FeatureName { get; set; } = "";
    public int BaselineCount { get; set; }
    public int RecentCount { get; set; }
    public double? BaselineMean { get; set; }
    public double? RecentMean { get; set; }
    public double? Difference { get; set; }
    public double? StandardizedDifference { get; set; }
    public bool IsAvailable { get; set; }
}

public sealed class ModelLabErrorTrend
{
    public string ModelName { get; set; } = "";
    public int BaselineCount { get; set; }
    public int RecentCount { get; set; }
    public double? BaselineMae { get; set; }
    public double? RecentMae { get; set; }
    public double? MaeChange { get; set; }
    public double? BaselineRmse { get; set; }
    public double? RecentRmse { get; set; }
    public double? RmseChange { get; set; }
    public double? BaselineBias { get; set; }
    public double? RecentBias { get; set; }
    public bool IsAvailable { get; set; }
}

public sealed class ModelLabMonitoringResult
{
    public int TotalSnapshotCount { get; set; }
    public int WebSnapshotCount { get; set; }
    public int LegacyPairedCount { get; set; }
    public int BatchCount { get; set; }
    public int BaselineBatchCount { get; set; }
    public int RecentBatchCount { get; set; }
    public int BaselineSnapshotCount { get; set; }
    public int RecentSnapshotCount { get; set; }
    public int EvaluatedSnapshotCount { get; set; }
    public int BaselineEvaluatedCount { get; set; }
    public int RecentEvaluatedCount { get; set; }
    public IReadOnlyList<ModelLabFeatureShift> FeatureShifts { get; set; } = Array.Empty<ModelLabFeatureShift>();
    public IReadOnlyList<ModelLabErrorTrend> ErrorTrends { get; set; } = Array.Empty<ModelLabErrorTrend>();
    public string MethodologyNotice { get; set; } = "";
}

/// <summary>
/// Descriptive monitoring over both new journal snapshots and paired forecasts
/// stored by the former desktop laboratory. It does not retrain any model.
/// </summary>
public sealed class ModelLabMonitoringService
{
    private const int MinimumFeatureWindowSize = 10;
    private const int MinimumLabeledWindowSize = 5;

    private sealed class Observation
    {
        public string BatchKey { get; init; } = "";
        public string CreatedAt { get; init; } = "";
        public int Id { get; init; }
        public bool IsLegacy { get; init; }
        public double AttendanceRate { get; init; }
        public double CurrentAverageGrade { get; init; }
        public double AssignmentCompletionRate { get; init; }
        public double OnTimeCompletionRate { get; init; }
        public double? PreviousFinalGrade { get; init; }
        public float ExpertPrediction { get; init; }
        public float SdcaPrediction { get; init; }
        public float ForestPrediction { get; init; }
        public double? ActualFinalGrade { get; init; }
    }

    private sealed class ErrorSet
    {
        public double Mae { get; init; }
        public double Rmse { get; init; }
        public double Bias { get; init; }
    }

    public ModelLabMonitoringResult Analyze(
        IEnumerable<ForecastSnapshotHistoryRow> webSource,
        IEnumerable<LegacyPairedForecastRow> legacySource)
    {
        ArgumentNullException.ThrowIfNull(webSource);
        ArgumentNullException.ThrowIfNull(legacySource);

        var webRecords = webSource
            .Where(x => x is not null)
            .Select(x => new Observation
            {
                BatchKey = "web:" + x.SnapshotBatchId,
                CreatedAt = x.CreatedAt,
                Id = x.Id,
                IsLegacy = false,
                AttendanceRate = x.AttendanceRate,
                CurrentAverageGrade = (double)x.CurrentAverageGrade,
                AssignmentCompletionRate = x.AssignmentCompletionRate,
                OnTimeCompletionRate = x.OnTimeCompletionRate,
                PreviousFinalGrade = x.PreviousFinalGrade.HasValue
                    ? (double)x.PreviousFinalGrade.Value
                    : null,
                ExpertPrediction = x.ExpertFormulaPrediction,
                SdcaPrediction = x.SdcaPrediction,
                ForestPrediction = x.FastForestPrediction,
                ActualFinalGrade = x.ActualFinalGrade.HasValue
                    ? (double)x.ActualFinalGrade.Value
                    : null
            });

        // Each old paired forecast is one indivisible historical case. The legacy
        // table has no batch id, so use its row id as a unique batch key.
        var legacyRecords = legacySource
            .Where(x => x is not null)
            .Select(x => new Observation
            {
                BatchKey = "legacy:" + x.Id,
                CreatedAt = x.CreatedAt,
                Id = x.Id,
                IsLegacy = true,
                AttendanceRate = x.AttendanceRate,
                CurrentAverageGrade = (double)x.CurrentAverageGrade,
                AssignmentCompletionRate = x.AssignmentCompletionRate,
                OnTimeCompletionRate = x.OnTimeCompletionRate,
                PreviousFinalGrade = x.PreviousFinalGrade.HasValue
                    ? (double)x.PreviousFinalGrade.Value
                    : null,
                ExpertPrediction = x.ExpertFormulaPrediction,
                SdcaPrediction = x.SdcaPrediction,
                ForestPrediction = x.FastForestPrediction,
                ActualFinalGrade = x.ActualFinalGrade.HasValue
                    ? (double)x.ActualFinalGrade.Value
                    : null
            });

        var records = webRecords.Concat(legacyRecords)
            .OrderBy(x => x.CreatedAt, StringComparer.Ordinal)
            .ThenBy(x => x.IsLegacy ? 0 : 1)
            .ThenBy(x => x.Id)
            .ToList();

        if (records.Count == 0)
        {
            return new ModelLabMonitoringResult
            {
                FeatureShifts = Array.Empty<ModelLabFeatureShift>(),
                ErrorTrends = Array.Empty<ModelLabErrorTrend>(),
                MethodologyNotice =
                    "История пока не содержит сравнительных прогнозов. Мониторинг начнёт рассчитываться после появления снимков веб-журналов или парных прогнозов старой настольной лаборатории."
            };
        }

        // All students calculated in one web journal operation share SnapshotBatchId.
        // Keep each batch together so the time split never divides one operation.
        var batches = records
            .GroupBy(x => x.BatchKey, StringComparer.Ordinal)
            .Select(g => new
            {
                FirstCreatedAt = g.Select(x => x.CreatedAt)
                    .OrderBy(x => x, StringComparer.Ordinal)
                    .First(),
                FirstId = g.Min(x => x.Id),
                Rows = g.OrderBy(x => x.Id).ToList()
            })
            .OrderBy(x => x.FirstCreatedAt, StringComparer.Ordinal)
            .ThenBy(x => x.FirstId)
            .ToList();

        int split = batches.Count / 2;
        var baseline = batches.Take(split).SelectMany(x => x.Rows).ToList();
        var recent = batches.Skip(split).SelectMany(x => x.Rows).ToList();
        var allEvaluated = records.Where(x => x.ActualFinalGrade.HasValue).ToList();
        var baselineEvaluated = baseline.Where(x => x.ActualFinalGrade.HasValue).ToList();
        var recentEvaluated = recent.Where(x => x.ActualFinalGrade.HasValue).ToList();

        return new ModelLabMonitoringResult
        {
            TotalSnapshotCount = records.Count,
            WebSnapshotCount = records.Count(x => !x.IsLegacy),
            LegacyPairedCount = records.Count(x => x.IsLegacy),
            BatchCount = batches.Count,
            BaselineBatchCount = split,
            RecentBatchCount = batches.Count - split,
            BaselineSnapshotCount = baseline.Count,
            RecentSnapshotCount = recent.Count,
            EvaluatedSnapshotCount = allEvaluated.Count,
            BaselineEvaluatedCount = baselineEvaluated.Count,
            RecentEvaluatedCount = recentEvaluated.Count,
            FeatureShifts = BuildFeatureShifts(baseline, recent),
            ErrorTrends = BuildErrorTrends(baselineEvaluated, recentEvaluated),
            MethodologyNotice = BuildNotice(
                records.Count,
                records.Count(x => !x.IsLegacy),
                records.Count(x => x.IsLegacy),
                batches.Count,
                baseline.Count,
                recent.Count,
                allEvaluated.Count,
                baselineEvaluated.Count,
                recentEvaluated.Count)
        };
    }

    private static IReadOnlyList<ModelLabFeatureShift> BuildFeatureShifts(
        IReadOnlyList<Observation> baseline,
        IReadOnlyList<Observation> recent)
    {
        var result = new List<ModelLabFeatureShift>();
        AddFeature(result, "Посещаемость, %",
            baseline.Select(x => x.AttendanceRate),
            recent.Select(x => x.AttendanceRate));
        AddFeature(result, "Текущий средний балл",
            baseline.Select(x => x.CurrentAverageGrade),
            recent.Select(x => x.CurrentAverageGrade));
        AddFeature(result, "Выполнение заданий, %",
            baseline.Select(x => x.AssignmentCompletionRate),
            recent.Select(x => x.AssignmentCompletionRate));
        AddFeature(result, "Своевременность сдачи, %",
            baseline.Select(x => x.OnTimeCompletionRate),
            recent.Select(x => x.OnTimeCompletionRate));
        AddFeature(result, "Предыдущая итоговая оценка",
            baseline.Where(x => x.PreviousFinalGrade.HasValue).Select(x => x.PreviousFinalGrade!.Value),
            recent.Where(x => x.PreviousFinalGrade.HasValue).Select(x => x.PreviousFinalGrade!.Value));
        AddFeature(result, "Наличие предыдущей оценки, %",
            baseline.Select(x => x.PreviousFinalGrade.HasValue ? 100d : 0d),
            recent.Select(x => x.PreviousFinalGrade.HasValue ? 100d : 0d));
        return result;
    }

    private static void AddFeature(
        ICollection<ModelLabFeatureShift> target,
        string name,
        IEnumerable<double> baselineSource,
        IEnumerable<double> recentSource)
    {
        var baseline = baselineSource.ToList();
        var recent = recentSource.ToList();
        bool available = baseline.Count >= MinimumFeatureWindowSize
            && recent.Count >= MinimumFeatureWindowSize;

        var item = new ModelLabFeatureShift
        {
            FeatureName = name,
            BaselineCount = baseline.Count,
            RecentCount = recent.Count,
            IsAvailable = available
        };

        if (available)
        {
            double baselineMean = baseline.Average();
            double recentMean = recent.Average();
            double baselineVariance = SampleVariance(baseline);
            double recentVariance = SampleVariance(recent);
            double pooledVariance =
                ((baseline.Count - 1) * baselineVariance + (recent.Count - 1) * recentVariance)
                / (baseline.Count + recent.Count - 2);
            double pooledSd = Math.Sqrt(Math.Max(0d, pooledVariance));
            double difference = recentMean - baselineMean;

            item.BaselineMean = baselineMean;
            item.RecentMean = recentMean;
            item.Difference = difference;
            if (pooledSd > 1e-12)
                item.StandardizedDifference = difference / pooledSd;
            else if (Math.Abs(difference) <= 1e-12)
                item.StandardizedDifference = 0d;
        }

        target.Add(item);
    }

    private static IReadOnlyList<ModelLabErrorTrend> BuildErrorTrends(
        IReadOnlyList<Observation> baseline,
        IReadOnlyList<Observation> recent)
    {
        return new[]
        {
            BuildTrend("Экспертная формула", baseline, recent, x => x.ExpertPrediction),
            BuildTrend("SDCA", baseline, recent, x => x.SdcaPrediction),
            BuildTrend("FastForest", baseline, recent, x => x.ForestPrediction)
        };
    }

    private static ModelLabErrorTrend BuildTrend(
        string modelName,
        IReadOnlyList<Observation> baseline,
        IReadOnlyList<Observation> recent,
        Func<Observation, float> prediction)
    {
        var oldValues = baseline.Where(x => x.ActualFinalGrade.HasValue).ToList();
        var newValues = recent.Where(x => x.ActualFinalGrade.HasValue).ToList();
        bool available = oldValues.Count >= MinimumLabeledWindowSize
            && newValues.Count >= MinimumLabeledWindowSize;

        var result = new ModelLabErrorTrend
        {
            ModelName = modelName,
            BaselineCount = oldValues.Count,
            RecentCount = newValues.Count,
            IsAvailable = available
        };

        if (available)
        {
            var oldMetrics = CalculateErrors(oldValues, prediction);
            var newMetrics = CalculateErrors(newValues, prediction);
            result.BaselineMae = oldMetrics.Mae;
            result.RecentMae = newMetrics.Mae;
            result.MaeChange = newMetrics.Mae - oldMetrics.Mae;
            result.BaselineRmse = oldMetrics.Rmse;
            result.RecentRmse = newMetrics.Rmse;
            result.RmseChange = newMetrics.Rmse - oldMetrics.Rmse;
            result.BaselineBias = oldMetrics.Bias;
            result.RecentBias = newMetrics.Bias;
        }

        return result;
    }

    private static ErrorSet CalculateErrors(
        IReadOnlyList<Observation> rows,
        Func<Observation, float> prediction)
    {
        double absolute = 0d;
        double squared = 0d;
        double bias = 0d;

        foreach (var row in rows)
        {
            double error = row.ActualFinalGrade!.Value - prediction(row);
            absolute += Math.Abs(error);
            squared += error * error;
            bias += error;
        }

        return new ErrorSet
        {
            Mae = absolute / rows.Count,
            Rmse = Math.Sqrt(squared / rows.Count),
            Bias = bias / rows.Count
        };
    }

    private static double SampleVariance(IReadOnlyList<double> values)
    {
        if (values.Count < 2)
            return 0d;

        double mean = values.Average();
        return values.Sum(x => (x - mean) * (x - mean)) / (values.Count - 1);
    }

    private static string BuildNotice(
        int total,
        int webCount,
        int legacyCount,
        int batches,
        int baseline,
        int recent,
        int evaluated,
        int baselineEvaluated,
        int recentEvaluated)
    {
        return "Мониторинг объединяет снимки веб-журналов и сравнительные записи старой настольной лаборатории. " +
            "Пакеты одного веб-расчёта (SnapshotBatchId) и отдельные парные случаи старой версии не делятся между временными окнами. " +
            "Более ранняя и более поздняя части определяются по времени создания записи. " +
            "Сдвиг признаков рассчитывается при наличии не менее 10 наблюдений в каждом окне; ошибки прогнозов — при наличии не менее 5 фактических оценок в каждом окне. " +
            "MAE и RMSE измеряются в баллах; положительное изменение означает рост ошибки в позднем окне. Смещение — факт минус прогноз: положительное значение указывает на недооценку, отрицательное — на переоценку. " +
            "Результат является описательным мониторингом, а не формальным статистическим тестом и не переобучает модели. " +
            $"Всего записей: {total} (веб: {webCount}, старая лаборатория: {legacyCount}); групп времени: {batches}; раннее/позднее окна: {baseline}/{recent}; фактических оценок: {evaluated} (раннее {baselineEvaluated}, позднее {recentEvaluated}).";
    }
}
