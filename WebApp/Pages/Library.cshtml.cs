using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Data;
using StudentPerformance.Web.Services;

namespace StudentPerformance.Web.Pages;

public sealed class LibraryModel : PageModel
{
    private readonly WorkspaceDb _db;
    private readonly WorkspaceAuditService _audit;

    public LibraryModel(WorkspaceDb db, WorkspaceAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public DashboardSummary Summary { get; private set; } = new();
    public List<DisciplineRow> Disciplines { get; private set; } = new();
    public List<CategoryRow> Categories { get; private set; } = new();
    public List<TaskTemplateRow> Templates { get; private set; } = new();
    public TaskTemplateRow? EditingTemplate { get; private set; }
    public int SelectedDisciplineId { get; private set; }

    [BindProperty] public int DisciplineId { get; set; }
    [BindProperty] public int TemplateId { get; set; }
    [BindProperty] public string? DisciplineName { get; set; }
    [BindProperty] public string? DisciplineDescription { get; set; }
    [BindProperty] public string? CategoryName { get; set; }
    [BindProperty] public int CategoryId { get; set; }
    [BindProperty] public string? TaskTitle { get; set; }
    [BindProperty] public string? TaskDescription { get; set; }
    [BindProperty] public int Importance { get; set; } = 50;

    public void OnGet(int? disciplineId, int? editTemplateId)
    {
        LoadData(disciplineId ?? 0, editTemplateId ?? 0);
    }

    public IActionResult OnPostCreateDiscipline()
    {
        if (string.IsNullOrWhiteSpace(DisciplineName))
            ModelState.AddModelError(nameof(DisciplineName), "Укажите название дисциплины.");
        if (!ModelState.IsValid) { LoadData(); return Page(); }

        var disciplineName = DisciplineName ?? string.Empty;

        try
        {
            _db.CreateDiscipline(disciplineName, DisciplineDescription ?? string.Empty);
            var created = _db.GetDisciplines().FirstOrDefault(d => string.Equals(d.Name, disciplineName.Trim(), StringComparison.OrdinalIgnoreCase));
            _audit.Record("discipline.created", "discipline", created?.Id.ToString(), "Создана дисциплина.");
            TempData["Success"] = "Дисциплина создана.";
            return RedirectToPage(new { disciplineId = created?.Id });
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, "Не удалось создать дисциплину: " + StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex));
            LoadData();
            return Page();
        }
    }

    public IActionResult OnPostCreateCategory()
    {
        if (DisciplineId <= 0) ModelState.AddModelError(nameof(DisciplineId), "Выберите дисциплину.");
        if (string.IsNullOrWhiteSpace(CategoryName)) ModelState.AddModelError(nameof(CategoryName), "Укажите название категории.");
        if (!ModelState.IsValid) { LoadData(DisciplineId); return Page(); }

        try
        {
            _db.CreateCategory(DisciplineId, CategoryName ?? string.Empty);
            _audit.Record("category.created", "discipline", DisciplineId.ToString(), "Создана категория оценивания.");
            TempData["Success"] = "Категория добавлена.";
            return RedirectToPage(new { disciplineId = DisciplineId });
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, "Не удалось создать категорию: " + StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex));
            LoadData(DisciplineId);
            return Page();
        }
    }

    public IActionResult OnPostCreateTemplate()
    {
        if (DisciplineId <= 0) ModelState.AddModelError(nameof(DisciplineId), "Выберите дисциплину.");
        if (CategoryId <= 0) ModelState.AddModelError(nameof(CategoryId), "Выберите категорию.");
        if (string.IsNullOrWhiteSpace(TaskTitle)) ModelState.AddModelError(nameof(TaskTitle), "Укажите название задания.");
        if (Importance is < 1 or > 100) ModelState.AddModelError(nameof(Importance), "Важность должна быть от 1 до 100.");
        if (!ModelState.IsValid) { LoadData(DisciplineId); return Page(); }

        try
        {
            _db.CreateTaskTemplate(DisciplineId, CategoryId, TaskTitle ?? string.Empty, TaskDescription ?? string.Empty, Importance);
            _audit.Record("task_template.created", "discipline", DisciplineId.ToString(), "Создан шаблон задания.");
            TempData["Success"] = "Шаблон задания создан.";
            return RedirectToPage(new { disciplineId = DisciplineId });
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, "Не удалось создать шаблон: " + StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex));
            LoadData(DisciplineId);
            return Page();
        }
    }

    public IActionResult OnPostUpdateTemplate()
    {
        if (DisciplineId <= 0) ModelState.AddModelError(nameof(DisciplineId), "Выберите дисциплину.");
        if (TemplateId <= 0) ModelState.AddModelError(nameof(TemplateId), "Не выбран шаблон для редактирования.");
        if (CategoryId <= 0) ModelState.AddModelError(nameof(CategoryId), "Выберите категорию.");
        if (string.IsNullOrWhiteSpace(TaskTitle)) ModelState.AddModelError(nameof(TaskTitle), "Укажите название задания.");
        if (Importance is < 1 or > 100) ModelState.AddModelError(nameof(Importance), "Важность должна быть от 1 до 100.");
        if (DisciplineId > 0 && CategoryId > 0 &&
            !_db.GetCategories(DisciplineId).Any(category => category.Id == CategoryId))
            ModelState.AddModelError(nameof(CategoryId), "Выбранная категория не относится к этой дисциплине.");

        if (!ModelState.IsValid)
        {
            LoadData(DisciplineId, TemplateId, populateEditor: false);
            return Page();
        }

        try
        {
            _db.UpdateTaskTemplate(
                DisciplineId,
                TemplateId,
                CategoryId,
                TaskTitle ?? string.Empty,
                TaskDescription ?? string.Empty,
                Importance);

            _audit.Record("task_template.updated", "task_template", TemplateId.ToString(), "Изменён шаблон задания.");
            TempData["Success"] = "Изменения шаблона сохранены. Уже назначенные задания не изменены.";
            return RedirectToPage(new { disciplineId = DisciplineId });
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, "Не удалось изменить шаблон: " + StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex));
            LoadData(DisciplineId, TemplateId, populateEditor: false);
            return Page();
        }
    }

    private void LoadData(int disciplineId = 0, int editTemplateId = 0, bool populateEditor = true)
    {
        Summary = _db.GetDashboard();
        if (!Summary.Database.Ready) return;

        Disciplines = _db.GetDisciplines();
        SelectedDisciplineId = Disciplines.Any(d => d.Id == disciplineId)
            ? disciplineId
            : Disciplines.FirstOrDefault()?.Id ?? 0;
        DisciplineId = SelectedDisciplineId;

        if (SelectedDisciplineId > 0)
        {
            Categories = _db.GetCategories(SelectedDisciplineId);
            Templates = _db.GetTaskTemplates(SelectedDisciplineId);
            if (CategoryId <= 0 || !Categories.Any(c => c.Id == CategoryId))
                CategoryId = Categories.FirstOrDefault()?.Id ?? 0;

            EditingTemplate = editTemplateId > 0
                ? Templates.FirstOrDefault(template => template.Id == editTemplateId)
                : null;

            if (EditingTemplate is not null && populateEditor)
            {
                TemplateId = EditingTemplate.Id;
                TaskTitle = EditingTemplate.Title;
                CategoryId = EditingTemplate.CategoryId;
                TaskDescription = EditingTemplate.Description;
                Importance = EditingTemplate.Importance;
            }
        }
    }
}
