using AuthService.Models.Auth;
using AuthService.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Shared.Infrastructure.Logging.Models;

namespace AuthService.Extensions;

public sealed class UserEventFilter(UserEventService events) : IAsyncActionFilter, IAsyncResultFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var action = (ControllerActionDescriptor)context.ActionDescriptor;
        if (action.ControllerName == "Health" || action.ControllerName == "QrAuth" && action.ActionName == "Connect")
        { await next(); return; }
        var values = context.ActionArguments.Values;
        var intent = values.OfType<TelegramVerificationRequest>().FirstOrDefault()?.Intent ??
                     values.OfType<YandexAuthorizationRequest>().FirstOrDefault()?.Intent ??
                     values.OfType<YandexCallbackRequest>().FirstOrDefault()?.Intent;
        var renewal = values.OfType<RefreshRequest>().FirstOrDefault()?.RenewSession == true;
        var device = values.Select(value => value switch
        {
            TelegramVerificationRequest r => r.DeviceId.ToString("D"),
            YandexAuthorizationRequest r => r.DeviceId.ToString("D"),
            YandexCallbackRequest r => r.DeviceId.ToString("D"), _ => null
        }).FirstOrDefault(v => v is not null);
        var platform = values.OfType<DeviceInfoRequest>().FirstOrDefault()?.Platform;
        var name = (action.ControllerName, action.ActionName) switch
        {
            ("Auth", "Telegram") => intent == "link" ? "TELEGRAM_PROVIDER_LINKED" : "LOGIN_SUCCESS",
            ("Auth", "Yandex") => "CREATED_YANDEX_LINK",
            ("Auth", "YandexCallback") => intent == "link" ? "YANDEX_PROVIDER_LINKED" : "YANDEX_LOGIN_SUCCESS",
            ("Auth", "CreateRecoveryKey") => "RECOVERY_KEY_CREATED",
            ("Auth", "GetRecoveryKey") => "RECOVERY_KEY_GET",
            ("Auth", "UpdateRecoveryKey") => "RECOVERY_KEY_UPDATED",
            ("Auth", "Refresh") => renewal ? "SUCCESS_UPDATE_SESSION" : "ACCESS_TOKEN_REFRESHED",
            ("Auth", "Logout") => "SESSION_LOGOUT",
            ("Auth", "Profile") => "PROFILE_GET",
            ("Session", "Device") => "FILLED_DEVICE_INFO",
            ("Session", "Bootstrap") => "SUCCESS_BOOTSTRAP_SESSION",
            ("QrAuth", "Approve") => "SUCCESS_DEVICE_TRANSFER",
            ("Auth", "Start") => "VERIFICATION_STARTED",
            ("Auth", "Verify") => "LOGIN_SUCCESS",
            _ => "REQUEST_COMPLETED"
        };
        var template = events.Context(context.HttpContext, name, 200, device: device, platform: platform);
        context.HttpContext.Items[typeof(UserEvent)] = template; // Shared error handler reuses safe context, never a body.
        var executed = await next();
        if (executed.Exception is not null) return;
        var value = (executed.Result as ObjectResult)?.Value;
        if (value is AuthTokensResponse tokens) template = template with { UserId = tokens.UserId, SessionId = tokens.SessionId };
        if (value is VerifyResponse verified) template = template with { UserId = verified.UserId, SessionId = verified.SessionId };
        if (value is SessionBootstrapResponse { IsUpdated: true }) template = template with { Event = "SUCCESS_UPDATE_BOOTSTRAP_SESSION" };
        // Callback may derive link intent solely from Redis and return 204 even when the body omitted it.
        if (action.ActionName == "YandexCallback" && executed.Result is NoContentResult) template = template with { Event = "YANDEX_PROVIDER_LINKED" };
        context.HttpContext.Items[typeof(UserEvent)] = template;
    }

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        var executed = await next();
        if (executed.Exception is not null || context.HttpContext.Response.StatusCode >= 400 ||
            context.HttpContext.Items[typeof(UserEvent)] is not UserEvent template) return;
        context.HttpContext.Items["LifeOps.UserEventWritten"] = true;
        await events.WriteAsync(template with { HttpStatusCode = (short)context.HttpContext.Response.StatusCode });
    }
}
