using System.Security.Claims;
using System.Text.Json;
using Shared.Infrastructure.Errors;
using Shared.Web.Security.DPoP;

namespace AuthService.Security;

// Created only after successful JWT + resource DPoP authentication. No proof is revalidated here.
public sealed record ProviderLinkSession(Guid UserId, Guid SessionId, byte[] Thumbprint)
{
    public static ProviderLinkSession FromPrincipal(ClaimsPrincipal principal)
    {
        try
        {
            if (principal.Identity?.IsAuthenticated != true) throw new BackendException("UNAUTHORIZED");
            using var cnf = JsonDocument.Parse(principal.FindFirst("cnf")!.Value);
            var user = Guid.Parse(principal.FindFirst("sub")!.Value);
            var session = Guid.Parse(principal.FindFirst("sid")!.Value);
            var thumbprint = JwkThumbprint.Decode(cnf.RootElement.GetProperty("jkt").GetString()!);
            if (user == Guid.Empty || session == Guid.Empty || thumbprint.Length != 32) throw new BackendException("UNAUTHORIZED");
            return new(user, session, thumbprint);
        }
        catch (Exception e) when (e is NullReferenceException or FormatException or JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new BackendException("UNAUTHORIZED");
        }
    }
}
