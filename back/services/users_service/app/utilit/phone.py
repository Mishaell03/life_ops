import re
import logging
import hashlib
import hmac
from cryptography.fernet import Fernet
from app.core.config import Settings
from fastapi import Request
from sqlalchemy.orm import Session


def normalize_phone(
        *,
        phone: str,
        db: Session,
        request: Request,
        language: str = "en",
) -> str:

    phone = phone.strip()

    if not phone:
        raise_backend_error(
            db=db,
            request=request,
            code="PHONE_EMPTY",
            language=language,
        )

    if not phone.startswith("+"):
        raise_backend_error(
            db=db,
            request=request,
            code="PHONE_MUST_START_WITH_PLUS",
            language=language,
        )

    cleaned = re.sub(r"[^\d+]", "", phone)

    if not cleaned.startswith("+") or cleaned.count("+") != 1:
        raise_backend_error(
            db=db,
            request=request,
            code="INVALID_PHONE_FORMAT",
            language=language,
        )

    digits = cleaned[1:]

    if not digits.isdigit():
        raise_backend_error(
            db=db,
            request=request,
            code="PHONE_CONTAINS_INVALID_CHARACTERS",
            language=language,
        )

    if len(digits) < 8 or len(digits) > 15:
        raise_backend_error(
            db=db,
            request=request,
            code="INVALID_PHONE_LENGTH",
            language=language,
        )

    return digits


def make_hash(value: str) -> str:
    secret = Settings.hash_secret

    return hmac.new(
        key=secret.encode("utf-8"),
        msg=value.encode("utf-8"),
        digestmod=hashlib.sha256,
    ).hexdigest()


def _get_fernet() -> Fernet:
    key = Settings.encryption_key

    return Fernet(key.encode("utf-8"))


def make_encryption(value: str) -> bytes:
    fernet = _get_fernet()

    return fernet.encrypt(
        value.encode("utf-8")
    )

def make_decryption(
        value: bytes,
        db: Session,
        request: Request,
        language: str = "en",
) -> str:
    fernet = _get_fernet()

    try:
        return fernet.decrypt(value).decode("utf-8")

    except Exception as e:
        logging.error(f"make_decryption: {e}")

        raise_backend_error(
            db=db,
            request=request,
            code="INVALID_ENCRYPTED",
            language=language,
        )
