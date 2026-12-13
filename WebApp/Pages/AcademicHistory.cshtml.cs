using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Data;

namespace StudentPerformance.Web.Pages;

public sealed class AcademicHistoryModel : PageModel
{
    private readonly WorkspaceDb _db;

    public AcademicHistoryModel(WorkspaceDb db) => _db = db;

    public List<PeriodRow> Periods { get; private set; } = new();
    public List<DisciplineRow> Disciplines { get; private set; } = new();
    public List<HistoryGradeRow> Students { get; private set; } = new();
    public PeriodRow? SelectedPeriod { get; private set; }
    public DisciplineRow? SelectedDiscipline { get; private set; }
    public int SelectedPeriodId { get; private set; }
    public int SelectedDisciplineId { get; private set; }
    public string? LoadError { get; private set; }

    [BindProperty]
    public List<FinalGradeInput> Grades { get; set; } = new();

    public IActionResult OnGet(int? periodId = null, int? disciplineId = null)
    {
        return LoadPage(periodId, disciplineId);
    }

    public IActionResult OnPostSave(int periodId, int disciplineId)
    {
        try
        {
            var updates = Grades.Select(x => new FinalGradeUpdate
            {
                StudentId = x.StudentId,
                FinalGrade = x.FinalGrade,
                SourceType = x.SourceType,
                SourceDetails = x.SourceDetails
            }).ToList();

            _db.SaveFinalGrades(periodId, disciplineId, updates);
            TempData["HistoryNotice"] = "Итоговые оценки сохранены. В следующих учебных периодах они будут доступны как предыдущие оценки этих студентов по данной дисциплине.";
        }
        catch (Exception ex)
        {
            TempData["HistoryError"] = ex.Message;
        }

        return RedirectToPage(new { periodId, disciplineId });
    }

    private IActionResult LoadPage(int? periodId, int? disciplineId)
    {
        try
        {
            Periods = _db.GetPeriods();
            Disciplines = _db.GetDisciplines();

            SelectedPeriodId = periodId.HasValue && Periods.Any(x => x.Id == periodId.Value)
                ? periodId.Value
                : Periods.FirstOrDefault()?.Id ?? 0;
            SelectedDisciplineId = disciplineId.HasValue && Disciplines.Any(x => x.Id == disciplineId.Value)
                ? disciplineId.Value
                : Disciplines.FirstOrDefault()?.Id ?? 0;

            SelectedPeriod = Periods.FirstOrDefault(x => x.Id == SelectedPeriodId);
            SelectedDiscipline = Disciplines.FirstOrDefault(x => x.Id == SelectedDisciplineId);

            if (SelectedPeriod is not null && SelectedDiscipline is not null)
            {
                Students = _db.GetHistoryStudents(SelectedPeriodId, SelectedDisciplineId);
                Grades = Students.Select(x => new FinalGradeInput
                {
                    StudentId = x.StudentId,
                    FinalGrade = x.FinalGrade,
                    SourceType = string.IsNullOrWhiteSpace(x.SourceType) ? "teacher" : x.SourceType,
                    SourceDetails = x.SourceDetails
                }).ToList();
            }
        }
        catch (Exception ex)
        {
            LoadError = ex.Message;
        }

        return Page();
    }
}

public sealed class FinalGradeInput
{
    public string StudentId { get; set; } = "";
    public decimal? FinalGrade { get; set; }
    public string SourceType { get; set; } = "teacher";
    public string SourceDetails { get; set; } = "";
}
