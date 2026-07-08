import base64
import binascii
from sqlalchemy.orm import Session
from app.core.errors import raise_backend_error


def decode_base64_field(
        value: str,
        db: Session,
        language: str,
) -> bytes:
    try:
        return base64.b64decode(value, validate=True)

    except (binascii.Error, ValueError, UnicodeEncodeError):
        raise_backend_error(
            db=db,
            code="INVALID_BASE64",
            language=language,
        )

def ws_decode_base64(value: bytes | None) -> str | None:
    if value is None:
        return None
    return base64.b64encode(value).decode('utf-8')

def encode_base64_field(
    value: bytes,
    db: Session,
    language: str,
) -> str:
    try:
        return base64.b64encode(value).decode("ascii")
    except TypeError:
        raise_backend_error(
            db=db,
            code="INVALID_BINARY_DATA",
            language=language,
        )