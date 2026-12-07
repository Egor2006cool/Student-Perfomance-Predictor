using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Data;

namespace StudentPerformance.Web.Pages;

public sealed class IndexModel : PageModel
{
    private readonly WorkspaceDb _db;

    public IndexModel(WorkspaceDb db) => _db = db;

    public DashboardSummary Summary { get; private set; } = new();

    public void OnGet()
    {
        Summary = _db.GetDashboard();
    }
}
