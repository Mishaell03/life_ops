using System.Diagnostics;
using System.Globalization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging;
using Shared.Infrastructure.Errors;
using Shared.Infrastructure.Logging;
using Shared.Infrastructure.Logging.Models;

namespace Shared.Web.Middleware;

public sealed class ExceptionHandlingMiddleware(
    RequestDelegate next,
    ILogger<ExceptionHandlingMiddleware> logger)
{
    public async Task InvokeAsync(
        HttpContext context,
        IErrorCatalog errorCatalog,
        IEventLogger eventLogger)
    {
        try
        {
            await next(context);
        }
        catch (Exception exception)
            when (!context.RequestAborted.IsCancellationRequested)
        {
            var traceId = Activity.Current?.TraceId.ToString() ?? ActivityTraceId.CreateRandom().ToString();
            var language = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            var error = new BackendError(
                "INTERNAL_ERROR",
                500,
                language == "ru"
                    ? "Внутренняя ошибка сервера"
                    : "Internal server error");

            Exception logException = exception;

            // Resolve known application errors
            if (exception is BackendException backendException)
            {
                // Preserve an infrastructure outage even when platform_db/error localization is the failed dependency.
                if (backendException.Code == "SERVICE_UNAVAILABLE")
                    error = new BackendError("SERVICE_UNAVAILABLE", 503,
                        language == "ru" ? "Сервис временно недоступен" : "Service unavailable");
                try
                {
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
                    timeout.CancelAfter(TimeSpan.FromSeconds(2));

                    var resolved = await errorCatalog.GetAsync(
                        backendException.Code,
                        language,
                        timeout.Token);

                    if (resolved is not null) error = resolved;
                }
                catch (Exception catalogException)
                {
                    logException = catalogException;
                }
            }

            // Reuse safe action metadata when a caller opts into user-event auditing.
            context.Items[typeof(BackendError)] = error;
            if (context.Items[typeof(UserEvent)] is UserEvent template)
            {
                context.Items["LifeOps.UserEventWritten"] = true;
                try
                {
                    using var auditTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                    await eventLogger.LogUserEventAsync(template with
                    {
                        Event = error.Code, ErrorCode = error.Code,
                        HttpStatusCode = (short)(context.Response.HasStarted ? context.Response.StatusCode : error.HttpStatus), TraceId = traceId
                    }, auditTimeout.Token).WaitAsync(auditTimeout.Token);
                }
                catch (Exception) { logger.LogWarning("Failed to persist user error event. TraceId: {TraceId}", traceId); }
            }

            // Log internal server errors
            if (error.HttpStatus >= 500 ||
                context.Response.HasStarted)
            {
                await LogServerErrorAsync(
                    context,
                    eventLogger,
                    logException,
                    error,
                    traceId);
            }

            // Cannot replace an already started response
            if (context.Response.HasStarted)
                throw;

            context.Response.Clear();
            context.Response.StatusCode = error.HttpStatus;

            await context.Response.WriteAsJsonAsync(new
            {
                error = new
                {
                    code = error.Code,
                    message = error.Message,
                    trace_id = traceId
                }
            }, cancellationToken: context.RequestAborted);
        }
    }

    private async Task LogServerErrorAsync(
        HttpContext context,
        IEventLogger eventLogger,
        Exception exception,
        BackendError error,
        string traceId)
    {
        try
        {
            using var timeout = new CancellationTokenSource(
                TimeSpan.FromSeconds(2));

            await eventLogger.LogServerErrorAsync(
                new ServerError
                {
                    TraceId = traceId,
                    ErrorCode = error.Code,

                    ExceptionType = exception.GetType().Name,

                    Message = "Unhandled backend exception",

                    StackTrace = new StackTrace(exception, false).ToString(),

                    Severity = "error",

                    RequestMethod = context.Request.Method,

                    RequestPath = (context.GetEndpoint() as RouteEndpoint)
                        ?.RoutePattern.RawText
                },
                timeout.Token).WaitAsync(timeout.Token);
        }
        catch
        {
            // Emergency fallback if events_db is unavailable
            logger.LogError("Failed to persist server error. TraceId: {TraceId}", traceId);
        }
    }
}
