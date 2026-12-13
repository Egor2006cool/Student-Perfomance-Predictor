using Microsoft.AspNetCore.Mvc.RazorPages;
using StudentPerformance.Web.Services;

namespace StudentPerformance.Web.Pages;

public sealed class AuditLogModel : PageModel
{
    private readonly WorkspaceSecurityStore _store;

    public AuditLogModel(WorkspaceSecurityStore store) => _store = store;

    public List<WorkspaceAuditEntry> Entries { get; private set; } = new();

    public void OnGet()
    {
        Entries = _store.GetRecentAuditEntries(300);
    }
}