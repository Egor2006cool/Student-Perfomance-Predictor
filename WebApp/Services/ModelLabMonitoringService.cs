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

public sealed class ModelLabMonitoringService
{
    private const int MinimumFeatureWindowSize = 10;
    private const int MinimumLabeledWindowSize = 5;

    private sealed class ErrorSet
    {
        public double Mae { get; init; }
        public double Rmse { get; init; }
        public double Bias { get; init; }
    }

    public ModelLabMonitoringResult Analyze(IEnumerable<ForecastSnapshotHistoryRow> source)
    {
        ArgumentNullException.ThrowIfNull(source);

        var records = source
            .Where(x => x is not null)
            .OrderBy(x => x.CreatedAt, StringComparer.Ordinal)
            .ThenBy(x => x.Id)
            .ToList();

        if (records.Count == 0)
        {
            return new ModelLabMonitoringResult
            {
                MethodologyNotice = "В веб-журналах пока нет сохранённых снимков прогнозов. Сначала сформируйте прогнозы в журнале. Для анализа ошибок дополнительно внесите фактические итоговые оценки."
            };
        }

        // All students calculated in one journal operation share SnapshotBatchId.
        // Keep each batch together so that the time split never divides one operation.
        var batches = records
            .GroupBy(x => x.SnapshotBatchId)
            .Select(g => new
            {
                FirstCreatedAt = g.Select(x => x.CreatedAt).OrderBy(x => x, StringComparer.Ordinal).First(),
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
                records.Count, batches.Count, baseline.Count, recent.Count,
                allEvaluated.Count, baselineEvaluated.Count, recentEvaluated.Count)
        };
    }

    private static IReadOnlyList<ModelLabFeatureShift> BuildFeatureShifts(
        IReadOnlyList<ForecastSnapshotHistoryRow> baseline,
        IReadOnlyList<ForecastSnapshotHistoryRow> recent)
    {
        var result = new List<ModelLabFeatureShift>();
        AddFeature(result, "Посещаемость, %",
            baseline.Select(x => (double)x.AttendanceRate),
            recent.Select(x => (double)x.AttendanceRate));
        AddFeature(result, "Текущий средний балл",
            baseline.Select(x => (double)x.CurrentAverageGrade),
            recent.Select(x => (double)x.CurrentAverageGrade));
        AddFeature(result, "Выполнение заданий, %",
            baseline.Select(x => (double)x.AssignmentCompletionRate),
            recent.Select(x => (double)x.AssignmentCompletionRate));
        AddFeature(result, "Своевременность сдачи, %",
            baseline.Select(x => (double)x.OnTimeCompletionRate),
            recent.Select(x => (double)x.OnTimeCompletionRate));
        AddFeature(result, "Предыдущая итоговая оценка",
            baseline.Where(x => x.PreviousFinalGrade.HasValue).Select(x => (double)x.PreviousFinalGrade!.Value),
            recent.Where(x => x.PreviousFinalGrade.HasValue).Select(x => (double)x.PreviousFinalGrade!.Value));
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
        IReadOnlyList<ForecastSnapshotHistoryRow> baseline,
        IReadOnlyList<ForecastSnapshotHistoryRow> recent)
    {
        return new[]
        {
            BuildTrend("Экспертная формула", baseline, recent,
                x => x.ExpertFormulaPrediction),
            BuildTrend("SDCA", baseline, recent, x => x.SdcaPrediction),
            BuildTrend("FastForest", baseline, recent, x => x.FastForestPrediction)
        };
    }

    private static ModelLabErrorTrend BuildTrend(
        string modelName,
        IReadOnlyList<ForecastSnapshotHistoryRow> baseline,
        IReadOnlyList<ForecastSnapshotHistoryRow> recent,
        Func<ForecastSnapshotHistoryRow, float> prediction)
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
        IReadOnlyList<ForecastSnapshotHistoryRow> rows,
        Func<ForecastSnapshotHistoryRow, float> prediction)
    {
        double absolute = 0d;
        double squared = 0d;
        double bias = 0d;

        foreach (var row in rows)
        {
            double error = (double)row.ActualFinalGrade!.Value - prediction(row);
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
        int total, int batches, int baseline, int recent,
        int evaluated, int baselineEvaluated, int recentEvaluated)
    {
        return "Мониторинг использует только снимки прогнозов, сохранённые в веб-журналах. Записи одной операции расчёта (SnapshotBatchId) не разделяются между временными окнами. " +
            "Более ранняя и более поздняя части определяются по времени создания снимка. " +
            "Сдвиг признаков рассчитывается при наличии не менее 10 наблюдений в каждом окне; ошибки прогнозов — при наличии не менее 5 фактических оценок в каждом окне. " +
            "MAE и RMSE измеряются в баллах; положительное изменение означает рост ошибки в позднем окне. Смещение — факт минус прогноз: положительное значение указывает на недооценку, отрицательное — на переоценку. " +
            "Результат является описательным мониторингом, а не формальным статистическим тестом и не переобучает модели. " +
            $"Всего снимков: {total}; партий: {batches}; раннее/позднее окна: {baseline}/{recent}; фактических оценок: {evaluated} (раннее {baselineEvaluated}, позднее {recentEvaluated}).";
    }
}
