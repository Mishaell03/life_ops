using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Localization;

namespace Shared.Web.Extensions;

public static class LocalizationExtensions
{
    public static WebApplication UseLifeOpsLocalization(
        this WebApplication app)
    {
        var options = new RequestLocalizationOptions()
            .SetDefaultCulture("en")
            .AddSupportedCultures("en", "ru")
            .AddSupportedUICultures("en", "ru");

        options.RequestCultureProviders =
        [
            new CustomRequestCultureProvider(context =>
            {
                if (context.User.Identity?.IsAuthenticated != true)
                {
                    return Task.FromResult<ProviderCultureResult?>(null);
                }

                var language = context.User.FindFirst("lang")?.Value;

                if (language is not ("ru" or "en"))
                {
                    return Task.FromResult<ProviderCultureResult?>(null);
                }

                return Task.FromResult<ProviderCultureResult?>(
                    new ProviderCultureResult(language));
            }),

            new AcceptLanguageHeaderRequestCultureProvider()
        ];

        app.UseRequestLocalization(options);

        return app;
    }
}