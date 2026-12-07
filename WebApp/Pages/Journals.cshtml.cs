using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Data;

namespace StudentPerformance.Web.Pages;

public sealed class JournalsModel : PageModel
{
    private readonly WorkspaceDb _db;

    public JournalsModel(WorkspaceDb db) => _db = db;

    public DashboardSummary Summary { get; private set; } = new();
    public List<JournalRow> Journals { get; private set; } = new();

    public void OnGet()
    {
        Summary = _db.GetDashboard();
        if (Summary.Database.Ready) Journals = _db.GetJournals();
    }
}
