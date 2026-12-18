using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Data;
using StudentPerformance.Web.Services;
using StudentPerformancePredictor.Services;

namespace StudentPerformance.Web.Pages;

public sealed class ModelLabModel : PageModel
{
    private readonly ModelLabRunManager _runs;
    private readonly ModelLabMonitoringService _monitoring;
    private readonly ModelLabExportService _exports;
    private readonly ModelLabChartService _charts;
    private readonly LegacyForecastHistoryService _legacy;
    private readonly WorkspaceDb _db;

    public ModelLabModel(
        ModelLabRunManager runs,
        ModelLabMonitoringService monitoring,
        ModelLabExportService exports,
        ModelLabChartService charts,
        LegacyForecastHistoryService legacy,
        WorkspaceDb db)
    {
        _runs = runs;
        _monitoring = monitoring;
        _exports = exports;
        _charts = charts;
        _legacy = legacy;
        _db = db;
    }

    public ModelLabRunSnapshot? CurrentRun { get; private set; }
    public ModelLabMonitoringResult Monitoring { get; private set; } = new();
    public string? ActualVsPredictedChart { get; private set; }
    public string? ResidualsChart { get; private set; }

    public AcademicModelExperimentResult? ExperimentResult
        => CurrentRun?.Result as AcademicModelExperimentResult;

    public AcademicRobustnessResult? RobustnessResult
        => CurrentRun?.Result as AcademicRobustnessResult;

    public AcademicCrossValidationResult? CrossValidationResult
        => CurrentRun?.Result as AcademicCrossValidationResult;

    public AcademicIndependentValidationResult? IndependentValidationResult
        => CurrentRun?.Result as AcademicIndependentValidationResult;

    public string SelectedScenario { get; private set; } = nameof(SyntheticAcademicScenario.WeightedControl);

    public void OnGet(Guid? runId = null, string? scenario = null)
    {
        if (Enum.TryParse<SyntheticAcademicScenario>(scenario, out var selected)
            && Enum.IsDefined(typeof(SyntheticAcademicScenario), selected))
        {
            SelectedScenario = selected.ToString();
        }

        CurrentRun = _runs.Get(runId, CurrentUser);
        Monitoring = _monitoring.Analyze(
            _db.GetForecastSnapshotHistory(),
            _legacy.GetPairedForecasts());

        if (CurrentRun?.Status == "Completed"
            && CurrentRun.Result is AcademicModelExperimentResult experiment
            && experiment.PredictionComparisons is not null)
        {
            ActualVsPredictedChart = _charts.RenderActualVsPredicted(experiment.PredictionComparisons);
            ResidualsChart = _charts.RenderResiduals(experiment.PredictionComparisons);
        }
    }

    public IActionResult OnPostRunExperiment(string? scenario)
        => StartRun(scenario, isCrossValidation: false);

    public IActionResult OnPostRunCrossValidation(string? scenario)
        => StartRun(scenario, isCrossValidation: true);

    public IActionResult OnPostRunRobustness()
    {
        try
        {
            Guid id = _runs.StartRobustness(CurrentUser);
            return RedirectToPage(new { runId = id });
        }
        catch (Exception ex)
        {
            TempData["ModelLabError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
            return RedirectToPage();
        }
    }

    public IActionResult OnPostRunIndependentValidation()
    {
        try
        {
            Guid id = _runs.StartIndependentValidation(CurrentUser);
            return RedirectToPage(new { runId = id });
        }
        catch (Exception ex)
        {
            TempData["ModelLabError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
            return RedirectToPage();
        }
    }

    public IActionResult OnPostCancel(Guid runId)
    {
        bool canceled = _runs.Cancel(runId, CurrentUser);
        TempData["ModelLabNotice"] = canceled
            ? "Запрос на остановку проверки отправлен."
            : "Не удалось остановить проверку: она уже завершена или недоступна.";
        return RedirectToPage(new { runId });
    }

    public IActionResult OnGetExport(Guid runId)
    {
        var run = _runs.Get(runId, CurrentUser);
        if (run is null || run.Status != "Completed" || run.Result is null)
            return NotFound();

        try
        {
            byte[] workbook = _exports.Export(run.Result);
            string fileName = "model-lab-" + run.Kind + "-" +
                run.StartedAt.ToString("yyyyMMdd-HHmm") + ".xlsx";
            return File(
                workbook,
                "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
                fileName);
        }
        catch (Exception ex)
        {
            TempData["ModelLabError"] = "Не удалось сформировать Excel-отчёт: " + StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
            return RedirectToPage(new { runId });
        }
    }

    public IActionResult OnGetStatus(Guid runId)
    {
        Response.Headers["Cache-Control"] = "no-store, no-cache, max-age=0";
        Response.Headers["Pragma"] = "no-cache";

        var run = _runs.Get(runId, CurrentUser);
        if (run is null)
            return NotFound();

        return new JsonResult(new
        {
            id = run.Id,
            status = run.Status,
            progressPercent = run.ProgressPercent,
            message = run.Message,
            error = run.Error,
            finished = run.Status != "Running"
        });
    }

    private IActionResult StartRun(string? scenario, bool isCrossValidation)
    {
        if (!Enum.TryParse<SyntheticAcademicScenario>(scenario, out var selected)
            || !Enum.IsDefined(typeof(SyntheticAcademicScenario), selected))
        {
            TempData["ModelLabError"] = "Выберите корректный сценарий эксперимента.";
            return RedirectToPage();
        }

        try
        {
            Guid id = isCrossValidation
                ? _runs.StartCrossValidation(CurrentUser, selected)
                : _runs.StartExperiment(CurrentUser, selected);

            return RedirectToPage(new { runId = id, scenario = selected.ToString() });
        }
        catch (Exception ex)
        {
            TempData["ModelLabError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
            return RedirectToPage(new { scenario = selected.ToString() });
        }
    }

    private string CurrentUser
        => User.Identity?.Name ?? throw new InvalidOperationException("Не удалось определить текущего пользователя.");
}
