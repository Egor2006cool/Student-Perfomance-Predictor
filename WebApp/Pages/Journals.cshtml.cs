using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Data;
using StudentPerformance.Web.Services;

namespace StudentPerformance.Web.Pages;

public sealed class JournalsModel : PageModel
{
    private readonly WorkspaceDb _db;
    private readonly WorkspaceAuditService _audit;

    public JournalsModel(WorkspaceDb db, WorkspaceAuditService audit)
    {
        _db = db;
        _audit = audit;
    }

    public DashboardSummary Summary { get; private set; } = new();
    public List<JournalRow> Journals { get; private set; } = new();
    public List<DisciplineRow> Disciplines { get; private set; } = new();
    public List<LookupRow> Groups { get; private set; } = new();
    public List<LookupRow> Periods { get; private set; } = new();

    [BindProperty] public int JournalDisciplineId { get; set; }
    [BindProperty] public int JournalGroupId { get; set; }
    [BindProperty] public int JournalStudyPeriodId { get; set; }
    [BindProperty] public bool UseIndependentSettings { get; set; }

    public void OnGet() => LoadData();

    public IActionResult OnPostCreateJournal()
    {
        if (JournalDisciplineId <= 0)
            ModelState.AddModelError(nameof(JournalDisciplineId), "Выберите дисциплину.");
        if (JournalGroupId <= 0)
            ModelState.AddModelError(nameof(JournalGroupId), "Выберите учебную группу.");
        if (JournalStudyPeriodId <= 0)
            ModelState.AddModelError(nameof(JournalStudyPeriodId), "Выберите учебный период.");

        if (!ModelState.IsValid)
        {
            LoadData();
            return Page();
        }

        try
        {
            int journalId = _db.CreateJournal(
                JournalDisciplineId,
                JournalGroupId,
                JournalStudyPeriodId,
                UseIndependentSettings);

            _audit.Record(
                "journal.created",
                "journal",
                journalId.ToString(),
                "Создан учебный журнал.");

            TempData["JournalNotice"] = "Учебный журнал создан. Теперь можно добавлять задания, оценки и посещаемость.";
            return RedirectToPage("/Journal", new { id = journalId });
        }
        catch (Exception ex)
        {
            ModelState.AddModelError(string.Empty, "Не удалось создать журнал: " + StudentPerformance.Web.Services.WorkspacePageErrors.UserMessage(HttpContext, ex));
            LoadData();
            return Page();
        }
    }

    private void LoadData()
    {
        Summary = _db.GetDashboard();
        if (!Summary.Database.Ready) return;

        Journals = _db.GetJournals();
        Disciplines = _db.GetDisciplines();
        Groups = _db.GetActiveGroups();
        Periods = _db.GetActivePeriods();
    }
}
