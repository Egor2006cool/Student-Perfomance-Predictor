using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace StudentPerformance.Web.Services;

public static class WorkspacePageErrors
{
    public static string UserMessage(HttpContext context, Exception exception)
    {
        var logger = context.RequestServices.GetRequiredService<ILoggerFactory>()
            .CreateLogger("StudentPerformance.Web.PageHandlers");
        logger.LogError(exception, "Page operation failed for {Path}.", context.Request.Path);

        // These InvalidOperationExceptions are deliberate domain/validation messages.
        // Provider, IO, ML and unexpected runtime exceptions are never exposed to users.
        if (exception is InvalidOperationException && !string.IsNullOrWhiteSpace(exception.Message))
            return exception.Message;

        return "Не удалось выполнить операцию. Проверьте введённые данные и повторите попытку. "
            + "Подробности записаны в журнал приложения.";
    }
}
