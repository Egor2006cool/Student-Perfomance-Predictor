using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Data;
using StudentPerformance.Web.Services;

namespace StudentPerformance.Web.Pages;

public sealed class ForecastHistoryModel : PageModel
{
    private readonly WorkspaceDb _db;
    private readonly LegacyForecastHistoryService _legacy;
    private readonly WorkspaceAuditService _audit;

    public ForecastHistoryModel(
        WorkspaceDb db,
        LegacyForecastHistoryService legacy,
        WorkspaceAuditService audit)
    {
        _db = db;
        _legacy = legacy;
        _audit = audit;
    }

    public string Search { get; private set; } = "";
    public List<ForecastSnapshotHistoryRow> Snapshots { get; private set; } = new();
    public List<LegacyForecastHistoryRow> LegacyRows { get; private set; } = new();
    public ForecastEvaluationSummary ExpertMetrics { get; private set; } = new();
    public ForecastEvaluationSummary SdcaMetrics { get; private set; } = new();
    public ForecastEvaluationSummary FastForestMetrics { get; private set; } = new();
    public Dictionary<string, ForecastEvaluationSummary> LegacyMetrics { get; private set; } = new();

    public IActionResult OnGet(string? q = null)
    {
        Load(q);
        return Page();
    }

    public IActionResult OnPostSaveLegacyGrade(int id, decimal? actualGrade, string? q)
    {
        try
        {
            if (!actualGrade.HasValue)
                throw new InvalidOperationException("Введите фактическую оценку от 0 до 10.");

            _legacy.RecordActualGrade(id, actualGrade.Value);
            _audit.Record("forecast.legacy_actual_saved", "legacy_forecast", id.ToString(),
                "Внесена фактическая оценка для прогноза прежней настольной версии.");
            TempData["ForecastHistoryNotice"] = "Фактическая оценка сохранена.";
        }
        catch (Exception ex)
        {
            TempData["ForecastHistoryError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
        }

        return RedirectToPage(new { q });
    }

    public IActionResult OnPostClearLegacyGrade(int id, string? q)
    {
        try
        {
            _legacy.ClearActualGrade(id);
            _audit.Record("forecast.legacy_actual_cleared", "legacy_forecast", id.ToString(),
                "Удалена фактическая оценка для прогноза прежней настольной версии.");
            TempData["ForecastHistoryNotice"] = "Фактическая оценка удалена; сама запись прогноза сохранена.";
        }
        catch (Exception ex)
        {
            TempData["ForecastHistoryError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
        }

        return RedirectToPage(new { q });
    }

    public IActionResult OnPostDeleteLegacy(int id, string? q)
    {
        try
        {
            _legacy.Delete(id);
            _audit.Record("forecast.legacy_deleted", "legacy_forecast", id.ToString(),
                "Удалена запись истории прежней настольной версии.");
            TempData["ForecastHistoryNotice"] = "Старая запись прогноза удалена.";
        }
        catch (Exception ex)
        {
            TempData["ForecastHistoryError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
        }

        return RedirectToPage(new { q });
    }

    public IActionResult OnGetExportCsv(string? q = null)
    {
        var snapshots = FilterSnapshots(_db.GetForecastSnapshotHistory(), q);
        var legacyRows = _legacy.GetRecords(q);
        var builder = new StringBuilder();
        builder.AppendLine(string.Join(",", new[]
        {
            "Источник", "Дата", "Студент", "Дисциплина", "Группа", "Период",
            "Алгоритм", "Прогноз", "Фактическая оценка", "Посещаемость",
            "Текущая средняя", "Выполнение заданий", "Своевременность",
            "Предыдущая оценка"
        }));

        foreach (var row in snapshots)
        {
            AppendCsvRow(builder, "Веб-журнал", row.CreatedAt, row.StudentName,
                row.DisciplineName, row.GroupCode, row.PeriodName, "Экспертная формула",
                Number(row.ExpertFormulaPrediction), NullableNumber(row.ActualFinalGrade),
                Number(row.AttendanceRate), Number(row.CurrentAverageGrade),
                Number(row.AssignmentCompletionRate), Number(row.OnTimeCompletionRate),
                NullableNumber(row.PreviousFinalGrade));
            AppendCsvRow(builder, "Веб-журнал", row.CreatedAt, row.StudentName,
                row.DisciplineName, row.GroupCode, row.PeriodName, "SDCA",
                Number(row.SdcaPrediction), NullableNumber(row.ActualFinalGrade),
                Number(row.AttendanceRate), Number(row.CurrentAverageGrade),
                Number(row.AssignmentCompletionRate), Number(row.OnTimeCompletionRate),
                NullableNumber(row.PreviousFinalGrade));
            AppendCsvRow(builder, "Веб-журнал", row.CreatedAt, row.StudentName,
                row.DisciplineName, row.GroupCode, row.PeriodName, "FastForest",
                Number(row.FastForestPrediction), NullableNumber(row.ActualFinalGrade),
                Number(row.AttendanceRate), Number(row.CurrentAverageGrade),
                Number(row.AssignmentCompletionRate), Number(row.OnTimeCompletionRate),
                NullableNumber(row.PreviousFinalGrade));
        }

        foreach (var row in legacyRows)
        {
            AppendCsvRow(builder, "Старая настольная версия", row.CreatedAt, row.StudentName,
                "", "", "", row.AlgorithmName, Number(row.PredictedGrade),
                row.HasActualFinalGrade ? NullableNumber(row.ActualFinalGrade) : "",
                "", Number(row.CurrentAverageGrade), Number(row.AssignmentCompletion),
                Number(row.OnTimeCompletion), NullableNumber(row.PreviousGrade));
        }

        string fileName = "forecast-history-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) + ".csv";
        return File(new UTF8Encoding(true).GetBytes(builder.ToString()), "text/csv; charset=utf-8", fileName);
    }

    private void Load(string? query)
    {
        Search = (query ?? "").Trim();
        Snapshots = FilterSnapshots(_db.GetForecastSnapshotHistory(), Search);
        LegacyRows = _legacy.GetRecords(Search);
        ExpertMetrics = Evaluate(Snapshots.Select(x => (x.ActualFinalGrade, (decimal)x.ExpertFormulaPrediction)));
        SdcaMetrics = Evaluate(Snapshots.Select(x => (x.ActualFinalGrade, (decimal)x.SdcaPrediction)));
        FastForestMetrics = Evaluate(Snapshots.Select(x => (x.ActualFinalGrade, (decimal)x.FastForestPrediction)));

        LegacyMetrics = LegacyRows
            .GroupBy(x => x.AlgorithmName)
            .OrderBy(x => x.Key, StringComparer.CurrentCulture)
            .ToDictionary(
                group => group.Key,
                group => Evaluate(group.Select(x => (
                    x.HasActualFinalGrade ? x.ActualFinalGrade : null,
                    x.PredictedGrade))),
                StringComparer.CurrentCulture);
    }

    private static List<ForecastSnapshotHistoryRow> FilterSnapshots(
        IEnumerable<ForecastSnapshotHistoryRow> source,
        string? query)
    {
        string normalized = (query ?? "").Trim();
        if (normalized.Length == 0)
            return source.ToList();

        return source.Where(row =>
                row.StudentName.Contains(normalized, StringComparison.CurrentCultureIgnoreCase)
                || row.DisciplineName.Contains(normalized, StringComparison.CurrentCultureIgnoreCase)
                || row.GroupCode.Contains(normalized, StringComparison.CurrentCultureIgnoreCase)
                || row.PeriodName.Contains(normalized, StringComparison.CurrentCultureIgnoreCase)
                || row.CreatedAt.Contains(normalized, StringComparison.CurrentCultureIgnoreCase))
            .ToList();
    }

    private static ForecastEvaluationSummary Evaluate(
        IEnumerable<(decimal? Actual, decimal Predicted)> source)
    {
        var values = source.Where(x => x.Actual.HasValue).ToList();
        var result = new ForecastEvaluationSummary { SampleCount = values.Count };
        if (values.Count == 0)
            return result;

        double mean = values.Average(x => (double)x.Actual!.Value);
        double absoluteError = 0d;
        double squaredError = 0d;
        double totalSumSquares = 0d;

        foreach (var item in values)
        {
            double actual = (double)item.Actual!.Value;
            double error = actual - (double)item.Predicted;
            absoluteError += Math.Abs(error);
            squaredError += error * error;
            double deviation = actual - mean;
            totalSumSquares += deviation * deviation;
        }

        result.Mae = absoluteError / values.Count;
        result.Rmse = Math.Sqrt(squaredError / values.Count);
        if (values.Count >= 2 && totalSumSquares > 1e-12)
            result.R2 = 1d - squaredError / totalSumSquares;
        return result;
    }

    private static void AppendCsvRow(StringBuilder builder, params string[] values)
        => builder.AppendLine(string.Join(",", values.Select(CsvText)));

    private static string CsvText(string? value)
    {
        string text = value ?? "";
        if (text.Length > 0 && (text[0] == '=' || text[0] == '+' || text[0] == '-' || text[0] == '@' || text[0] == '\t' || text[0] == '\r'))
            text = "'" + text;
        return "\"" + text.Replace("\"", "\"\"") + "\"";
    }

    private static string Number(float value)
        => value.ToString("0.####", CultureInfo.InvariantCulture);

    private static string Number(decimal value)
        => value.ToString("0.####", CultureInfo.InvariantCulture);

    private static string NullableNumber(decimal? value)
        => value.HasValue ? Number(value.Value) : "";
}
