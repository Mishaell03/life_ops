class RecoveryKeyPayload {
  final String salt;
  final String encryptedMasterKey;
  final String nonce;
  final String tag;

  const RecoveryKeyPayload({
    required this.salt,
    required this.encryptedMasterKey,
    required this.nonce,
    required this.tag,
  });

  factory RecoveryKeyPayload.fromJson(Map<String, dynamic> json) {
    return RecoveryKeyPayload(
      salt: json['salt'] as String,
      encryptedMasterKey: (json['encrypted_master_key'] ?? json['encryptedMasterKey']) as String,
      nonce: json['nonce'] as String,
      tag: json['tag'] as String,
    );
  }

  Map<String, dynamic> toJson() => {
    'salt': salt,
    'encrypted_master_key': encryptedMasterKey,
    'nonce': nonce,
    'tag': tag,
  };
}
