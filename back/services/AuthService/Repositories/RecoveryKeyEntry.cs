namespace AuthService.Repositories;

public sealed record RecoveryKeyEntry(
    byte[] Salt,
    byte[] EncryptedMasterKey,
    byte[] Nonce,
    byte[] Tag
);