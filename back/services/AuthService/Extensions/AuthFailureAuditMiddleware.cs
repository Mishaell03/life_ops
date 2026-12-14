using AuthService.Services;
using Shared.Infrastructure.Logging.Models;
using Microsoft.AspNetCore.Mvc.Controllers;
using Shared.Infrastructure.Errors;

namespace AuthService.Extensions;

public sealed class AuthFailureAuditMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, UserEventService events)
    {
        await next(context);
        // Authentication/authorization and automatic MVC validation can reject before an action filter runs.
        if (context.Response.StatusCode >= 400 && !context.Items.ContainsKey(typeof(UserEvent)) &&
            context.GetEndpoint()?.Metadata.GetMetadata<ControllerActionDescriptor>() is { ControllerName: not "Health" })
        {
            var code = (context.Items[typeof(BackendError)] as BackendError)?.Code ?? (context.Response.StatusCode switch
            {
                401 => "UNAUTHORIZED", 403 => "FORBIDDEN", 429 => "TOO_MANY_REQUESTS", 503 => "SERVICE_UNAVAILABLE",
                >= 500 => "INTERNAL_ERROR", _ => "VALIDATION_ERROR"
            });
            await events.WriteAsync(events.Context(context, code, (short)context.Response.StatusCode, error: code));
        }
    }
}
