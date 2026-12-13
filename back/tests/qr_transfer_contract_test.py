"""Offline reference-vector check of key_pair.dart's existing wire cryptography.

Uses published RFC 7748 Alice/Bob test keys, a fixed nonce and synthetic 32-byte
master key ONLY for this test. Production clients must use their own keys and
fresh random nonces. No real accounts, credentials or network connections.
Run with Python and the cryptography package; this is not a Flutter runtime test.
"""
import base64
import json
from pathlib import Path
import unittest

from cryptography.exceptions import InvalidTag
from cryptography.hazmat.primitives import hashes, serialization
from cryptography.hazmat.primitives.asymmetric.x25519 import X25519PrivateKey, X25519PublicKey
from cryptography.hazmat.primitives.ciphers.aead import AESGCM
from cryptography.hazmat.primitives.kdf.hkdf import HKDF


class TransferContractTest(unittest.TestCase):
    def setUp(self):
        self.vector = json.loads(Path(__file__).with_name("qr_transfer_vector.json").read_text())
        self.sender = X25519PrivateKey.from_private_bytes(bytes.fromhex(
            "77076d0a7318a57d3c16c17251b26645df4c2f87ebc0992ab177fba51db92c2a"))
        self.recipient = X25519PrivateKey.from_private_bytes(bytes.fromhex(
            "5dab087e624a8a4b79e17f8b83800ee66f3bb1292618b6fd1c2f8b27ff88e0eb"))
        self.envelope = self.vector["device_transfer"]
        self.nonce = base64.b64decode(self.envelope["nonce"], validate=True)
        self.box = base64.b64decode(self.envelope["encrypted_master_key"], validate=True) + base64.b64decode(self.envelope["tag"], validate=True)

    def derive(self, secret, nonce):
        return HKDF(algorithm=hashes.SHA256(), length=32, salt=nonce,
                    info=b"lifeops-ecdh-aes-gcm-v1").derive(secret)

    def test_existing_flutter_envelope_vector_roundtrip(self):
        raw = lambda key: key.public_bytes(serialization.Encoding.Raw, serialization.PublicFormat.Raw)
        self.assertEqual(raw(self.recipient.public_key()), base64.b64decode(self.vector["recipient_public_key"]))
        self.assertEqual(raw(self.sender.public_key()), base64.b64decode(self.envelope["sender_public_key"]))
        encrypt_key = self.derive(self.sender.exchange(self.recipient.public_key()), self.nonce)
        decrypt_key = self.derive(self.recipient.exchange(self.sender.public_key()), self.nonce)
        self.assertEqual(encrypt_key, decrypt_key)
        self.assertEqual(AESGCM(encrypt_key).encrypt(self.nonce, bytes(range(32)), None), self.box)
        self.assertEqual(AESGCM(decrypt_key).decrypt(self.nonce, self.box, None), bytes(range(32)))

    def test_substituted_sender_and_tampered_envelope_fail_authentication(self):
        substituted = X25519PrivateKey.generate().public_key()
        bad_key = self.derive(self.recipient.exchange(substituted), self.nonce)
        with self.assertRaises(InvalidTag):
            AESGCM(bad_key).decrypt(self.nonce, self.box, None)
        sender = X25519PublicKey.from_public_bytes(base64.b64decode(self.envelope["sender_public_key"]))
        key = self.derive(self.recipient.exchange(sender), self.nonce)
        tampered = bytes([self.box[0] ^ 1]) + self.box[1:]
        with self.assertRaises(InvalidTag):
            AESGCM(key).decrypt(self.nonce, tampered, None)


if __name__ == "__main__":
    unittest.main(verbosity=2)
