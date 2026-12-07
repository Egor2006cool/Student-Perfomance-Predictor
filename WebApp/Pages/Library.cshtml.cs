using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Data;

namespace StudentPerformance.Web.Pages;

public sealed class LibraryModel : PageModel
{
    private readonly WorkspaceDb _db;

    public LibraryModel(WorkspaceDb db) => _db = db;

    public DashboardSummary Summary { get; private set; } = new();
    public List<DisciplineRow> Disciplines { get; private set; } = new();
    public List<CategoryRow> Categories { get; private set; } = new();
    public List<TaskTemplateRow> Templates { get; private set; } = new();
    public int SelectedDisciplineId { get; private set; }

    [BindProperty] public int DisciplineId { get; set; }
    [BindProperty] public string? DisciplineName { get; set; }
    [BindProperty] public string? DisciplineDescription { get; set; }
    [BindProperty] public string? CategoryName { get; set; }
    [BindProperty] public int CategoryId { get; set; }
    [BindProperty] public string? TaskTitle { get; set; }
    [BindProperty] public string? TaskDescription { get; set; }
    [BindProperty] public int Importance { get; set; } = 50;

    public void OnGet(int? disciplineId)
    {
        LoadData(disciplineId ?? 0);
    }

    public IActionResult OnPostCreateDiscipline()
    {
        if (string.IsNullOrWhiteSpace(DisciplineName))
            ModelState.AddModelError(nameof(DisciplineName), "Укажите название дисциплины.");
        if (!ModelState.IsValid) { LoadData(); return Page(); }

        try
        {
            _db.CreateDiscipline(DisciplineName, DisciplineDescription ?? string.Empty);
            var created = _db.GetDisciplines().FirstOrDefault(d => string.Equals(d.Name, DisciplineName.Trim(), StringComparison.OrdinalIgnoreCase));
            TempData["Success"] = "Дисциплина создана.";
            return RedirectToPage(new { disciplineId = created?.Id });
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, "Не удалось создать дисциплину: " + ex.Message);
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
            TempData["Success"] = "Категория добавлена.";
            return RedirectToPage(new { disciplineId = DisciplineId });
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, "Не удалось создать категорию: " + ex.Message);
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
            TempData["Success"] = "Шаблон задания создан.";
            return RedirectToPage(new { disciplineId = DisciplineId });
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, "Не удалось создать шаблон: " + ex.Message);
            LoadData(DisciplineId);
            return Page();
        }
    }

    private void LoadData(int disciplineId = 0)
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
        }
    }
}
