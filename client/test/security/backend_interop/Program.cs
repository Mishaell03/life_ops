using System.Reflection;
using System.Text.Json;
using AuthService.Models.Auth;
using AuthService.Services;
using AuthService.Verification;
using Shared.Web.Security.DPoP;
using StackExchange.Redis;

// Invoke production validators unchanged; no running service or Redis needed.
using var document = JsonDocument.Parse(File.ReadAllText(args[0]));
var root = document.RootElement;
var database = DispatchProxy.Create<IDatabase, ReplayStore>();
var validator = new DpopProofValidator(new DpopReplayProtection(database));
var thumbprint = JwkThumbprint.Decode(root.GetProperty("thumbprint").GetString()!);
var token = root.GetProperty("token").GetString()!;
var target = root.GetProperty("target").GetString()!;
var resourceTarget = root.GetProperty("resource_target").GetString()!;
var proof = root.GetProperty("proof").GetString()!;
var resource = root.GetProperty("resource").GetString()!;
var ws = root.GetProperty("ws").GetString()!;
void Check(bool condition, string name) {
    if (!condition) throw new Exception("Interop failed: " + name);
}
var parts = proof.Split('.');
var damaged = JwkThumbprint.Decode(parts[2]);
damaged[0] ^= 1;
Check(await validator.ValidateForTokenEndpointAsync($"{parts[0]}.{parts[1]}.{JwkThumbprint.Encode(damaged)}", "POST", target) is null, "signature tamper rejection");
Check((await validator.ValidateForTokenEndpointAsync(proof, "POST", target))?.SequenceEqual(thumbprint) == true, "token proof and thumbprint");
Check(await validator.ValidateForTokenEndpointAsync(proof, "POST", target) is null, "replay rejection");
Check(await validator.ValidateForResourceAsync(resource, "GET", resourceTarget, "wrong-token", thumbprint) is null, "ath rejection");
Check(await validator.ValidateForResourceAsync(resource, "POST", resourceTarget, token, thumbprint) is null, "method rejection");
Check(await validator.ValidateForResourceAsync(resource, "GET", resourceTarget + "/wrong", token, thumbprint) is null, "URI rejection");
Check(await validator.ValidateForResourceAsync(resource, "GET", resourceTarget, token, new byte[32]) is null, "key binding rejection");
Check((await validator.ValidateForResourceAsync(resource, "GET", resourceTarget, token, thumbprint))?.SequenceEqual(thumbprint) == true, "resource proof");
Check((await validator.ValidateForTokenEndpointAsync(ws, "GET", root.GetProperty("ws_target").GetString()!))?.SequenceEqual(thumbprint) == true, "WebSocket proof");
foreach (var name in new[] { "qr", "qr_vector" }) {
    var qr = root.GetProperty(name).Deserialize<QrApprovalRequest>()!;
    QrVerificationService.ValidateApproval(qr);
    try {
        QrVerificationService.ValidateApproval(qr with { DeviceTransfer = qr.DeviceTransfer with { Nonce = "invalid" } });
        throw new Exception("Invalid QR accepted");
    } catch (Shared.Infrastructure.Errors.BackendException) { }
}
var recovery = root.GetProperty("recovery").Deserialize<RecoveryKeyPayload>()!;
// Production recovery validator is intentionally private; invoke the exact body.
typeof(AuthenticationService).GetMethod("ValidateRecoveryPayload", BindingFlags.NonPublic | BindingFlags.Static)!
    .Invoke(null, [recovery]);
try {
    typeof(AuthenticationService).GetMethod("ValidateRecoveryPayload", BindingFlags.NonPublic | BindingFlags.Static)!
        .Invoke(null, [recovery with { Tag = new byte[15] }]);
    throw new Exception("Invalid recovery accepted");
} catch (TargetInvocationException e) when (e.InnerException is Shared.Infrastructure.Errors.BackendException) { }
Console.WriteLine("Production C# validators: token/resource/WebSocket DPoP, thumbprint, replay, QR and recovery passed.");

public class ReplayStore : DispatchProxy {
    private readonly HashSet<string> _used = [];
    protected override object? Invoke(MethodInfo? method, object?[]? args) {
        if (method?.Name == "StringSetAsync") return Task.FromResult(_used.Add(args![0]!.ToString()!));
        throw new NotSupportedException(method?.Name);
    }
}
