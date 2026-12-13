using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace AuthService.Models.Auth;

public sealed record QrInitialization(
    [property: JsonPropertyName("device_id")] Guid DeviceId,
    [property: JsonPropertyName("language")] string Language,
    [property: JsonPropertyName("recipient_public_key")] string RecipientPublicKey,
    [property: JsonPropertyName("dpop")] string Dpop);

public sealed record DeviceTransferEnvelope(
    [Required] [property: JsonPropertyName("crypto_version")] string CryptoVersion,
    [Required, StringLength(44)] [property: JsonPropertyName("encrypted_master_key")] string EncryptedMasterKey,
    [Required, StringLength(16)] [property: JsonPropertyName("nonce")] string Nonce,
    [Required, StringLength(24)] [property: JsonPropertyName("tag")] string Tag,
    [Required, StringLength(44)] [property: JsonPropertyName("sender_public_key")] string SenderPublicKey);

public sealed record QrApprovalRequest(
    [Required, RegularExpression("^[A-Za-z0-9_-]{43}$")] [property: JsonPropertyName("challenge_id")] string ChallengeId,
    [Required, StringLength(44)] [property: JsonPropertyName("recipient_public_key")] string RecipientPublicKey,
    [Required] [property: JsonPropertyName("device_transfer")] DeviceTransferEnvelope DeviceTransfer);

public sealed record QrPayload(
    [property: JsonPropertyName("challenge_id")] string ChallengeId,
    [property: JsonPropertyName("device_id")] Guid DeviceId,
    [property: JsonPropertyName("jkt")] string Jkt,
    [property: JsonPropertyName("recipient_public_key")] string RecipientPublicKey,
    [property: JsonPropertyName("crypto_version")] string CryptoVersion);

// Derived from authenticated JWT/DPoP, never from request-body identity fields.
public sealed record QrApprover(Guid UserId, Guid SessionId, byte[] Thumbprint);
public sealed record QrApprovedChallenge(QrApprover Approver, DeviceTransferEnvelope DeviceTransfer);
