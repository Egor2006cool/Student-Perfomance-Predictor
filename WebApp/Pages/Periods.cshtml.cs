using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Data;
using StudentPerformance.Web.Services;

namespace StudentPerformance.Web.Pages;

public sealed class PeriodsModel : PageModel
{
    private readonly WorkspaceDb _db;
    private readonly WorkspaceAuditService _audit;

    public PeriodsModel(WorkspaceDb db, WorkspaceAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public DashboardSummary Summary { get; private set; } = new();
    public List<YearRow> Years { get; private set; } = new();
    public List<PeriodRow> Periods { get; private set; } = new();

    [BindProperty] public string YearName { get; set; } = "";
    [BindProperty] public DateTime YearStart { get; set; } = new(2026, 9, 1);
    [BindProperty] public DateTime YearEnd { get; set; } = new(2027, 8, 31);
    [BindProperty] public int AcademicYearId { get; set; }
    [BindProperty] public string PeriodName { get; set; } = "";
    [BindProperty] public DateTime PeriodStart { get; set; } = new(2026, 9, 1);
    [BindProperty] public DateTime PeriodEnd { get; set; } = new(2026, 12, 31);

    public void OnGet(int? academicYearId = null)
    {
        LoadData();
        if (academicYearId.HasValue && Years.Any(x => x.Id == academicYearId.Value))
            AcademicYearId = academicYearId.Value;
    }

    public IActionResult OnPostCreateYear()
    {
        // Both forms share this PageModel; ignore validation for fields not posted by this handler.
        ModelState.Remove(nameof(PeriodName));

        if (string.IsNullOrWhiteSpace(YearName)) ModelState.AddModelError(nameof(YearName), "Укажите название учебного года.");
        if (YearEnd < YearStart) ModelState.AddModelError(nameof(YearEnd), "Дата окончания должна быть позже даты начала.");
        if (!ModelState.IsValid) { LoadData(); return Page(); }

        try
        {
            _db.CreateAcademicYear(YearName, YearStart, YearEnd);
            var createdYearId = _db.GetYears().OrderByDescending(x => x.Id).FirstOrDefault()?.Id;
            _audit.Record("academic_year.created", "academic_year", createdYearId?.ToString(), "Создан учебный год.");
            TempData["Success"] = "Учебный год создан.";
            return RedirectToPage(new { academicYearId = createdYearId });
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, "Не удалось создать учебный год: " + StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex));
            LoadData();
            return Page();
        }
    }

    public IActionResult OnPostCreatePeriod()
    {
        // The academic-year name belongs to the other form and is not posted here.
        ModelState.Remove(nameof(YearName));

        if (AcademicYearId <= 0) ModelState.AddModelError(nameof(AcademicYearId), "Выберите учебный год.");
        if (string.IsNullOrWhiteSpace(PeriodName)) ModelState.AddModelError(nameof(PeriodName), "Укажите название периода.");
        if (PeriodEnd < PeriodStart) ModelState.AddModelError(nameof(PeriodEnd), "Дата окончания должна быть позже даты начала.");
        if (!ModelState.IsValid) { LoadData(); return Page(); }

        try
        {
            _db.CreateStudyPeriod(AcademicYearId, PeriodName, PeriodStart, PeriodEnd);
            _audit.Record("study_period.created", "academic_year", AcademicYearId.ToString(), "Создан учебный период.");
            TempData["Success"] = "Учебный период создан.";
            return RedirectToPage(new { academicYearId = AcademicYearId });
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, "Не удалось создать период: " + StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex));
            LoadData();
            return Page();
        }
    }

    private void LoadData()
    {
        Summary = _db.GetDashboard();
        if (!Summary.Database.Ready) return;
        Years = _db.GetYears();
        Periods = _db.GetPeriods();
        if (AcademicYearId <= 0) AcademicYearId = Years.FirstOrDefault()?.Id ?? 0;
    }
}
