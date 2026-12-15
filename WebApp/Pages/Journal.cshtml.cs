using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Data;
using StudentPerformance.Web.Services;

namespace StudentPerformance.Web.Pages;

public sealed class JournalModel : PageModel
{
    private readonly WorkspaceDb _db;
    private readonly IServiceProvider _services;
    private readonly WorkspaceAuditService _audit;
    private readonly AcademicRecommendationService _recommendations;
    private readonly JournalReportService _reports;

    public JournalModel(WorkspaceDb db, IServiceProvider services, WorkspaceAuditService audit, AcademicRecommendationService recommendations, JournalReportService reports)
    {
        _db = db;
        _services = services;
        _audit = audit;
        _recommendations = recommendations;
        _reports = reports;
    }

    public JournalDetailHeader? Journal { get; private set; }
    public List<JournalStudentRow> Students { get; private set; } = new();
    public List<JournalStudentSummaryRow> StudentSummaries { get; private set; } = new();
    public List<PreviousFinalGradeRow> PreviousFinalGrades { get; private set; } = new();
    public List<JournalPredictionInputRow> PredictionInputs { get; private set; } = new();
    public List<AcademicPredictionRow> Predictions { get; private set; } = new();
    public Dictionary<string, List<AcademicRecommendationRow>> RecommendationsByStudent { get; private set; } = new(StringComparer.Ordinal);
    public AcademicPredictionMetrics? PredictionMetrics { get; private set; }
    public string? PredictionLoadError { get; private set; }
    public List<CategoryWeightRow> CategoryWeightsForView { get; private set; } = new();
    public List<LookupRow> Categories { get; private set; } = new();
    public List<TaskTemplateRow> Templates { get; private set; } = new();
    public List<JournalAssignmentRow> Assignments { get; private set; } = new();
    public Dictionary<int, List<JournalAttemptRow>> Attempts { get; private set; } = new();
    public string? StudentFilter { get; private set; }
    public string? LoadError { get; private set; }

    [BindProperty]
    public List<CategoryWeightInput> CategoryWeights { get; set; } = new();

    [BindProperty]
    public AssignmentInput Assignment { get; set; } = new();

    [BindProperty]
    public AttemptInput Attempt { get; set; } = new();

    [BindProperty]
    public GradeInput Grade { get; set; } = new();

    [BindProperty]
    public SelectionInput Selection { get; set; } = new();

    public IActionResult OnGet(int id, string? studentId = null)
    {
        return LoadPage(id, studentId);
    }

    public IActionResult OnPostSaveWeights(int id, string? studentId)
    {
        try
        {
            var values = CategoryWeights.Select(x => new CategoryWeightRow
            {
                CategoryId = x.CategoryId,
                WeightPercent = x.WeightPercent
            }).ToList();

            _db.SaveJournalCategoryWeights(id, values);
            _audit.Record("journal.category_weights_saved", "journal", id.ToString(), "Сохранены веса категорий журнала.");
            TempData["JournalNotice"] = "Веса категорий сохранены.";
        }
        catch (Exception ex)
        {
            TempData["JournalError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
        }

        return RedirectToPage(new { id, studentId });
    }

    public IActionResult OnPostAssignTask(int id, string? studentId)
    {
        try
        {
            _db.AssignTaskToStudents(
                id,
                Assignment.CategoryId,
                Assignment.TemplateId,
                Assignment.Title,
                Assignment.Description,
                Assignment.Importance,
                Assignment.DueDate,
                Assignment.StudentIds ?? new List<string>(),
                Assignment.SaveToLibrary);

            _audit.Record("journal.tasks_assigned", "journal", id.ToString(), "Назначено задание студентам.");
            TempData["JournalNotice"] = "Задание назначено выбранным студентам. Для каждого создан отдельный экземпляр со снимком условий.";
        }
        catch (Exception ex)
        {
            TempData["JournalError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
        }

        return RedirectToPage(new { id, studentId });
    }

    public IActionResult OnPostAddAttempt(int id, string? studentId)
    {
        try
        {
            _db.AddTaskAttempt(id, Attempt.AssignedTaskId, Attempt.SubmittedAt, Attempt.Grade, Attempt.Feedback);
            _audit.Record("journal.attempt_added", "assigned_task", Attempt.AssignedTaskId.ToString(), "Добавлена попытка сдачи задания.");
            TempData["JournalNotice"] = "Попытка сохранена. Она появится в истории; для включения оценки в расчёт выберите её отдельно.";
        }
        catch (Exception ex)
        {
            TempData["JournalError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
        }

        return RedirectToPage(new { id, studentId });
    }

    public IActionResult OnPostUpdateGrade(int id, string? studentId)
    {
        try
        {
            if (!Grade.Value.HasValue)
                throw new InvalidOperationException("Укажите целую оценку от 0 до 10.");

            _db.UpdateTaskAttemptGrade(id, Grade.AttemptId, Grade.Value.Value, Grade.Feedback);
            _audit.Record("journal.attempt_graded", "attempt", Grade.AttemptId.ToString(), "Обновлены оценка и комментарий попытки.");
            TempData["JournalNotice"] = "Оценка и комментарий сохранены.";
        }
        catch (Exception ex)
        {
            TempData["JournalError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
        }

        return RedirectToPage(new { id, studentId });
    }

    public IActionResult OnPostSelectAttempt(int id, string? studentId)
    {
        try
        {
            _db.SelectTaskAttempt(id, Selection.AssignedTaskId, Selection.AttemptId);
            _audit.Record("journal.attempt_selected", "assigned_task", Selection.AssignedTaskId.ToString(), "Изменена учитываемая попытка задания.");
            TempData["JournalNotice"] = "Выбранная попытка теперь участвует в расчёте текущей успеваемости.";
        }
        catch (Exception ex)
        {
            TempData["JournalError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
        }

        return RedirectToPage(new { id, studentId });
    }


    public IActionResult OnGetExportStudentExcel(int id, string studentId)
        => ExportStudentReport(id, studentId, pdf: false);

    public IActionResult OnGetExportStudentPdf(int id, string studentId)
        => ExportStudentReport(id, studentId, pdf: true);

    private IActionResult ExportStudentReport(int journalId, string studentId, bool pdf)
    {
        try
        {
            var journal = _db.GetJournal(journalId);
            if (journal is null)
                return NotFound();

            if (string.IsNullOrWhiteSpace(studentId))
                return BadRequest();

            var input = _db.GetJournalPredictionInputs(journalId)
                .FirstOrDefault(x => string.Equals(x.StudentId, studentId, StringComparison.Ordinal));
            if (input is null)
                return NotFound();
            if (!input.CanPredict)
                throw new InvalidOperationException("Для формирования отчёта по этому студенту пока недостаточно данных журнала.");

            var predictor = _services.GetRequiredService<AcademicPredictionService>();
            var prediction = predictor.Predict(input);
            var recommendations = _recommendations.Build(input);
            byte[] content = pdf
                ? _reports.CreatePdf(journal, input, prediction, predictor.Metrics, recommendations)
                : _reports.CreateExcel(journal, input, prediction, predictor.Metrics, recommendations);

            _audit.Record("journal.student_report_exported", "journal", journalId.ToString(),
                pdf ? "Сформирован PDF-отчёт по студенту." : "Сформирован Excel-отчёт по студенту.");

            string safeName = string.Concat(input.FullName.Select(ch =>
                Path.GetInvalidFileNameChars().Contains(ch) ? '_' : ch)).Trim();
            if (string.IsNullOrWhiteSpace(safeName)) safeName = "student";
            string extension = pdf ? ".pdf" : ".xlsx";
            string fileName = $"Отчёт_{safeName}_{DateTime.Now:yyyyMMdd_HHmm}{extension}";
            string contentType = pdf
                ? "application/pdf"
                : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";
            return File(content, contentType, fileName);
        }
        catch (Exception ex)
        {
            TempData["JournalError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
            return RedirectToPage(new { id = journalId, studentId });
        }
    }

    public IActionResult OnPostSaveForecastSnapshot(int id)
    {
        try
        {
            if (_db.GetJournal(id) is null)
                return NotFound();

            var predictor = _services.GetRequiredService<AcademicPredictionService>();
            var inputs = _db.GetJournalPredictionInputs(id)
                .Where(x => x.CanPredict)
                .ToList();

            if (inputs.Count == 0)
                throw new InvalidOperationException("Пока нет студентов с достаточными данными для сохранения прогноза.");

            var rows = inputs.Select(input =>
            {
                var prediction = predictor.Predict(input);
                return new ForecastSnapshotWriteRow
                {
                    StudentId = input.StudentId,
                    AttendanceRate = input.AttendanceRate,
                    CurrentAverageGrade = input.CurrentAverageValue!.Value,
                    AssignmentCompletionRate = input.AssignmentCompletionRate,
                    OnTimeCompletionRate = input.OnTimeCompletionRate,
                    PreviousFinalGrade = input.PreviousFinalGrade,
                    ExpertFormulaPrediction = prediction.ExpertFormulaPrediction,
                    SdcaPrediction = prediction.SdcaPrediction,
                    FastForestPrediction = prediction.FastForestPrediction
                };
            }).ToList();

            int saved = _db.SaveForecastSnapshot(id, rows);
            _audit.Record("forecast.snapshot_saved", "journal", id.ToString(),
                "Сохранён снимок прогнозов для студентов журнала.");
            TempData["JournalNotice"] = $"В историю сохранено прогнозов: {saved}.";
        }
        catch (Exception ex)
        {
            TempData["JournalError"] = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
        }

        return RedirectToPage(new { id });
    }

    private void LoadPredictions(int journalId)
    {
        PredictionInputs = _db.GetJournalPredictionInputs(journalId);
        RecommendationsByStudent = PredictionInputs.ToDictionary(
            x => x.StudentId,
            x => _recommendations.Build(x),
            StringComparer.Ordinal);

        try
        {
            // Resolve lazily: a model-initialization problem must not prevent
            // the teacher from opening and using the journal itself.
            var predictor = _services.GetRequiredService<AcademicPredictionService>();
            PredictionMetrics = predictor.Metrics;
            Predictions = PredictionInputs
                .Where(x => x.CanPredict)
                .Select(predictor.Predict)
                .ToList();
        }
        catch (Exception ex)
        {
            PredictionLoadError = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
        }
    }

    private IActionResult LoadPage(int id, string? studentId)
    {
        try
        {
            Journal = _db.GetJournal(id);
            if (Journal is null) return NotFound();

            Students = _db.GetJournalStudents(id);
            StudentSummaries = _db.GetJournalStudentSummaries(id);
            PreviousFinalGrades = _db.GetPreviousFinalGradesForJournal(id);
            LoadPredictions(id);
            CategoryWeightsForView = _db.GetJournalCategoryWeights(id);
            Categories = _db.GetJournalCategories(id);
            Templates = _db.GetJournalTemplates(id);

            StudentFilter = Students.Any(x => x.StudentId == studentId) ? studentId : null;
            Assignments = _db.GetJournalAssignments(id, StudentFilter);

            foreach (var assignment in Assignments)
                Attempts[assignment.Id] = _db.GetTaskAttempts(id, assignment.Id);
        }
        catch (Exception ex)
        {
            LoadError = StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex);
        }

        return Page();
    }
}

public sealed class CategoryWeightInput
{
    public int CategoryId { get; set; }
    public int WeightPercent { get; set; }
}

public sealed class AssignmentInput
{
    public int CategoryId { get; set; }
    public int? TemplateId { get; set; }
    public string Title { get; set; } = "";
    public string Description { get; set; } = "";
    public int Importance { get; set; } = 50;
    public DateTime? DueDate { get; set; }
    public List<string> StudentIds { get; set; } = new();
    public bool SaveToLibrary { get; set; }
}

public sealed class AttemptInput
{
    public int AssignedTaskId { get; set; }
    public DateTime SubmittedAt { get; set; } = DateTime.Today;
    public int? Grade { get; set; }
    public string Feedback { get; set; } = "";
}

public sealed class GradeInput
{
    public int AttemptId { get; set; }
    public int? Value { get; set; }
    public string Feedback { get; set; } = "";
}

public sealed class SelectionInput
{
    public int AssignedTaskId { get; set; }
    public int AttemptId { get; set; }
}
