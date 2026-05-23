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

    except (binascii.Error, ValueError):
        raise_backend_error(
            db=db,
            code="INVALID_BASE64",
            language=language,
        )