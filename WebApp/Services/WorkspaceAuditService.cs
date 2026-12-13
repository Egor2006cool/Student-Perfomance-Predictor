using System.Security.Claims;
using Microsoft.Extensions.Logging;
using StudentPerformance.Web.Services;

namespace StudentPerformance.Web.Services;

public sealed class WorkspaceAuditService
{
    private readonly WorkspaceSecurityStore _store;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly ILogger<WorkspaceAuditService> _logger;

    public WorkspaceAuditService(
        WorkspaceSecurityStore store,
        IHttpContextAccessor httpContextAccessor,
        ILogger<WorkspaceAuditService> logger)
    {
        _store = store;
        _httpContextAccessor = httpContextAccessor;
        _logger = logger;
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

        try
        {
            _store.AddAuditEntry(userId, userName, role, actionKey, entityType, entityId, details, remoteIp);
        }
        catch (Exception ex)
        {
            // A logging failure must not make an already committed teaching action
            // appear to have failed to the user.
            _logger.LogError(ex, "Failed to write audit entry {ActionKey}.", actionKey);
        }
    }
}