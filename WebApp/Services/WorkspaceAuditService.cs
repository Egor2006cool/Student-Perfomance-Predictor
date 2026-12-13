using System.Security.Claims;
using StudentPerformance.Web.Services;

namespace StudentPerformance.Web.Services;

public sealed class WorkspaceAuditService
{
    private readonly WorkspaceSecurityStore _store;
    private readonly IHttpContextAccessor _httpContextAccessor;

    public WorkspaceAuditService(WorkspaceSecurityStore store, IHttpContextAccessor httpContextAccessor)
    {
        _store = store;
        _httpContextAccessor = httpContextAccessor;
    }

    public void Record(string actionKey, string entityType, string? entityId, string details)
    {
        var context = _httpContextAccessor.HttpContext;
        var principal = context?.User;
        int? userId = int.TryParse(principal?.FindFirstValue(ClaimTypes.NameIdentifier), out int parsedId)
            ? parsedId
            : null;

        var userName = principal?.Identity?.Name ?? "";
        var role = principal?.FindFirstValue(ClaimTypes.Role) ?? "";
        var remoteIp = context?.Connection.RemoteIpAddress?.ToString() ?? "";

        _store.AddAuditEntry(userId, userName, role, actionKey, entityType, entityId, details, remoteIp);
    }
}