from urllib.parse import urlencode
import base64
import hashlib
from app.core.config import Settings


def make_hash_code_verifier(code_verifier) -> str:
    digest = hashlib.sha256(
        code_verifier.encode('ascii')
    ).digest()

    return (
        base64.urlsafe_b64encode(digest)
        .replace(b"=", b"")
        .decode('ascii')
    )


def build_auth_url(
    *,
    redirect_uri: str,
    state: str,
    code_public: str,
) -> str:

    params = {
        "response_type": "code",
        "client_id": Settings.yandex_client_id,
        "redirect_uri": redirect_uri,
        "state": state,
        "code_challenge": code_public,
        "code_challenge_method": "S256",
    }

    return (
        "https://oauth.yandex.ru/authorize?"
        + urlencode(params)
    )
