from datetime import timezone, datetime, timedelta

from fastapi import Depends, APIRouter, Request
from sqlalchemy.orm import Session

from app.db import get_db
from app.db.models import (
    RegistrationSessions,
    UserRecoveryKeys,
)
from app.core.session import get_current_session, get_verified_session
from app.core.errors import raise_backend_error
from app.utilit.base64 import decode_base64_field, encode_base64_field
from app.api.v1.schemas.recovery_key import (
    RecoveryKeyPayload,
    RecoveryKeyResponse
)
from app.core.user_event_logs import user_event_logs

router = APIRouter(prefix="/recovery-key", tags=["Recovery Key"])

@router.post("", response_model=RecoveryKeyResponse)
async def create_recovery_key(
        request: Request,
        request_data: RecoveryKeyPayload,
        session: RegistrationSessions = Depends(get_current_session),
        db: Session = Depends(get_db),
):
    existing_recovery_key = (
        db.query(UserRecoveryKeys)
        .filter(UserRecoveryKeys.user_id == session.user_id)
        .with_for_update()
        .first()
    )
    if existing_recovery_key is not None:
        raise_backend_error(
            db=db,
            request=request,
            code="RECOVERY_KEY_ALREADY_EXISTS",
            language=session.language,
            device_id=session.device_id,
            user_id=session.user_id,
            session_id=session.id,
            platform=session.platform
        )

    recovery_key = UserRecoveryKeys(
        user_id=session.user_id,
        salt=decode_base64_field(
            value=request_data.salt,
            db=db,
            language=session.language,
        ),
        encrypted_master_key=decode_base64_field(
            value=request_data.encrypted_master_key,
            db=db,
            language=session.language
        ),
        nonce=decode_base64_field(
            value=request_data.nonce,
            db=db,
            language=session.language
        ),
        tag=decode_base64_field(
            value=request_data.tag,
            db=db,
            language=session.language
        ),
    )

    # наличие доп сессий для верификации, если нет их, то апруфф
    now = datetime.now(timezone.utc)

    trusted_sessions = (
        db.query(RegistrationSessions)
        .filter(
            RegistrationSessions.user_id == session.user_id,
            RegistrationSessions.is_verified.is_(True),
            RegistrationSessions.revoked_at.is_(None),
            RegistrationSessions.expires_at > now,
            RegistrationSessions.device_id != session.device_id,
        )
        .all()
    )

    if not trusted_sessions:
        session.is_verified = True

    db.add(recovery_key)
    db.commit()

    user_event_logs(
        db,
        request=request,
        event="RECOVERY_KEY_CREATED",
        status_code=200,
        user_id=session.user_id,
        session_id=session.id,
        device_id=session.device_id,
        platform=session.platform,
    )

    return RecoveryKeyResponse(
        success=True,
    )

@router.get("", response_model=RecoveryKeyPayload)
async def recovery_key_get(
        request: Request,
        session: RegistrationSessions = Depends(get_current_session),
        db: Session = Depends(get_db),
):
    existing_recovery_key = (
        db.query(UserRecoveryKeys)
        .filter(
            UserRecoveryKeys.user_id == session.user_id
        )
        .first()
    )

    if existing_recovery_key is None:
        raise_backend_error(
            db=db,
            request=request,
            code="RECOVERY_KEY_NOT_FOUND",
            language=session.language,
            user_id=session.user_id,
            session_id=session.id,
            device_id=session.device_id,
            platform=session.platform
        )

    user_event_logs(
        db,
        request=request,
        event="RECOVERY_KEY_GET",
        status_code=200,
        user_id=session.user_id,
        session_id=session.id,
        device_id=session.device_id,
        platform=session.platform,
    )

    salt=encode_base64_field(
        value=existing_recovery_key.salt,
        db=db,
        language=session.language,
    )
    encrypted_master_key=encode_base64_field(
        value=existing_recovery_key.encrypted_master_key,
        db=db,
        language=session.language
    )
    nonce=encode_base64_field(
        value=existing_recovery_key.nonce,
        db=db,
        language=session.language
    )
    tag=encode_base64_field(
        value=existing_recovery_key.tag,
        db=db,
        language=session.language
    )


    return RecoveryKeyPayload(
        salt=salt,
        encrypted_master_key=encrypted_master_key,
        nonce=nonce,
        tag=tag
    )

@router.put("", response_model=RecoveryKeyResponse)
async def recovery_key_put(
        request: Request,
        request_data: RecoveryKeyPayload,
        session: RegistrationSessions = Depends(get_verified_session),
        db: Session = Depends(get_db),
):
    now = datetime.now(timezone.utc)

    existing_recovery_key = (
        db.query(UserRecoveryKeys)
        .filter(
            UserRecoveryKeys.user_id == session.user_id
        )
        .with_for_update()
        .first()
    )

    if existing_recovery_key is None:
        raise_backend_error(
            db=db,
            request=request,
            code="RECOVERY_KEY_NOT_FOUND",
            language=session.language,
            user_id=session.user_id,
            session_id=session.id,
            device_id=session.device_id,
            platform=session.platform
        )

    if session.created_at > now - timedelta(days=3):
        raise_backend_error(
            db=db,
            request=request,
            code="RECENT_SESSION",
            language=session.language,
            user_id=session.user_id,
            session_id=session.id,
            device_id=session.device_id,
            platform=session.platform
        )

    salt=decode_base64_field(
        value=request_data.salt,
        db=db,
        language=session.language,
    )
    encrypted_master_key=decode_base64_field(
        value=request_data.encrypted_master_key,
        db=db,
        language=session.language
    )
    nonce=decode_base64_field(
        value=request_data.nonce,
        db=db,
        language=session.language
    )
    tag=decode_base64_field(
        value=request_data.tag,
        db=db,
        language=session.language
    )

    existing_recovery_key.salt=salt
    existing_recovery_key.encrypted_master_key=encrypted_master_key
    existing_recovery_key.nonce=nonce
    existing_recovery_key.tag=tag

    db.commit()

    user_event_logs(
        db,
        request=request,
        event="RECOVERY_KEY_UPDATED",
        status_code=200,
        user_id=session.user_id,
        session_id=session.id,
        device_id=session.device_id,
        platform=session.platform,
    )

    return RecoveryKeyResponse(
        success=True,
    )