import secrets
from datetime import datetime, timedelta, timezone

from fastapi import APIRouter, Request, Depends
from sqlalchemy.orm import Session

from app.db import get_db
from app.db.models import (
    AuthChallenges,
    RegistrationSessions,
    User,
    UserRecoveryKeys,
    DeviceTransfer,
)

from app.utilit.base64 import decode_base64_field
from app.utilit.client_ip import get_client_ip
from app.core.errors import raise_backend_error
from app.core.session import get_verified_session
from app.core.user_event_logs import user_event_logs
from app.api.v1.schemas.auth import (
    CodeVerifRequest,
    CodeVerifResponse,
    QrCodeRequest,
    QrCodeResponse,
    DeviceTransferRequest,
    DeviceTransferResponse
)

router = APIRouter(prefix="/login", tags=["Login"])


@router.post("/tg", response_model=CodeVerifResponse)
async def login(
        request: Request,
        request_data: CodeVerifRequest,
        db: Session = Depends(get_db),
):
    now = datetime.now(timezone.utc)
    max_failed_attempts = 5

    client_ip = get_client_ip(request)

    if client_ip is None:
        raise_backend_error(
            db=db,
            request=request,
            code="IP_NOT_FOUND",
            language=request_data.language,
        )

    challenge = (
        db.query(AuthChallenges)
        .filter(
            AuthChallenges.device_id == request_data.device_id,
            AuthChallenges.consumed_at.is_(None),
            AuthChallenges.expires_at > now,
        )
        .with_for_update()
        .first()
    )

    if challenge is None:
        raise_backend_error(
            db=db,
            code="INVALID_CODE",
            request=request,
            language=request_data.language,
            device_id=request_data.device_id,
        )

    failed_attempt = challenge.failed_attempts or 0

    if failed_attempt >= max_failed_attempts:
        challenge.consumed_at = now
        db.commit()

        raise_backend_error(
            db=db,
            code="TOO_MANY_ATTEMPTS",
            request=request,
            language=request_data.language,
            device_id=request_data.device_id,
        )

    if challenge.code != request_data.code:
        challenge.failed_attempts = failed_attempt + 1

        db.commit()

        raise_backend_error(
            db=db,
            code="INVALID_CODE",
            request=request,
            language=request_data.language,
            device_id=request_data.device_id,
        )

    user = (
        db.query(User)
        .filter(User.user_id == challenge.user_id)
        .first()
    )

    if user is None:
        raise_backend_error(
            db=db,
            code="USER_NOT_FOUND",
            request=request,
            language=request_data.language,
            device_id=request_data.device_id,
        )

    if user.is_blocked:
        raise_backend_error(
            db=db,
            code="USER_BLOCKED",
            request=request,
            language=request_data.language,
            device_id=request_data.device_id,
            user_id=user.user_id
        )

    session_token = secrets.token_urlsafe(32)

    existing_sessions = (
        db.query(RegistrationSessions)
        .filter(
            RegistrationSessions.device_id == request_data.device_id,
            RegistrationSessions.revoked_at.is_(None),
        )
        .all()
    )

    for session in existing_sessions:
        session.revoked_at = now

    trusted_sessions = (
        db.query(RegistrationSessions)
        .filter(
            RegistrationSessions.user_id == user.user_id,
            RegistrationSessions.is_verified.is_(True),
            RegistrationSessions.revoked_at.is_(None),
            RegistrationSessions.expires_at > now,
            RegistrationSessions.device_id != request_data.device_id,
        )
        .all()
    )

    has_trusted_devices = bool(trusted_sessions)

    has_recovery_key = (
            db.query(UserRecoveryKeys)
            .filter(UserRecoveryKeys.user_id == user.user_id)
            .first()
            is not None
    )

    is_new_account = not has_recovery_key

    registration_session = RegistrationSessions(
        device_id=request_data.device_id,
        user_id=user.user_id,
        public_key=request_data.public_key,
        session=session_token,
        ip=client_ip,
        language=request_data.language,
        provider="tg",
        is_verified=False,
        expires_at=now + timedelta(days=180),
    )

    challenge.consumed_at = now
    db.add(challenge)
    db.add(registration_session)
    db.commit()
    db.refresh(registration_session)

    user_event_logs(
        db,
        request=request,
        event="LOGIN_SUCCESS",
        status_code=200,
        user_id=user.user_id,
        session_id=registration_session.id,
        device_id=request_data.device_id,
    )

    return CodeVerifResponse(
        session=session_token,
        has_trusted_devices=has_trusted_devices,
        is_new_account=is_new_account,
    )


@router.post("/qr", response_model=QrCodeResponse)
async def create_qr(
        request: Request,
        request_data: QrCodeRequest,
        db: Session = Depends(get_db),
):
    code = secrets.token_urlsafe(10)
    now = datetime.now(timezone.utc)

    device_transfer = (
        db.query(DeviceTransfer)
        .filter(
            DeviceTransfer.device_id == request_data.device_id,
            DeviceTransfer.expires_at > now
        )
        .with_for_update()
        .first()
    )

    if device_transfer is not None:
        if timedelta(minutes=5) > device_transfer.expires_at - now:
            user_event_logs(
                db,
                request=request,
                event="RETURNED_EXISTING_QR",
                status_code=200,
                device_id=request_data.device_id,
            )

            db.commit()

            return QrCodeResponse(
                code=device_transfer.code,
                expires_in=int((device_transfer.expires_at - now).total_seconds())
            )
        else:
            device_transfer.expires_at = now

    device_transfer = DeviceTransfer(
        code=code,
        device_id=request_data.device_id,
        public_key=request_data.public_key,
        language=request_data.language,
        expires_at=now + timedelta(minutes=20)
    )

    db.add(device_transfer)
    db.commit()
    db.refresh(device_transfer)

    user_event_logs(
        db,
        request=request,
        event="CREATED_QR",
        status_code=200,
        device_id=request_data.device_id,
    )

    return QrCodeResponse(
        code=device_transfer.code,
        expires_in=int((device_transfer.expires_at - now).total_seconds())
    )


@router.post('/qr/device-transfer', response_model=DeviceTransferResponse)
async def qr_device_transfer(
        request: Request,
        request_data: DeviceTransferRequest,
        session: RegistrationSessions = Depends(get_verified_session),
        db: Session = Depends(get_db),
):
    now = datetime.now(timezone.utc)

    device_transfer = (
        db.query(DeviceTransfer)
        .filter(
            DeviceTransfer.code == request_data.code,
            DeviceTransfer.expires_at > now
        )
        .with_for_update()
        .first()
    )

    if not device_transfer:
        raise_backend_error(
            db=db,
            code="DEVICE_TRANSFER_NOT_FOUND",
            request=request,
            language=session.language,
            session_id=session.id,
            device_id=session.device_id,
            user_id=session.user_id,
            platform=session.platform
        )

    if (device_transfer.salt
            or device_transfer.encrypted_master_key
            or device_transfer.nonce
            or device_transfer.tag):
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

    device_transfer.user_id = session.user_id,
    device_transfer.salt = decode_base64_field(
        value=request_data.salt,
        db=db,
        language=session.language,
    )
    device_transfer.encrypted_master_key = decode_base64_field(
        value=request_data.encrypted_master_key,
        db=db,
        language=session.language
    )
    device_transfer.nonce = decode_base64_field(
        value=request_data.nonce,
        db=db,
        language=session.language
    )
    device_transfer.tag = decode_base64_field(
        value=request_data.tag,
        db=db,
        language=session.language
    )

    db.commit()
    db.refresh(device_transfer)

    user_event_logs(
        db,
        request=request,
        event="SUCCESS_DEVICE_TRANSFER",
        status_code=200,
        device_id=device_transfer.device_id,
        user_id=device_transfer.user_id,
        session_id=session.id,
        platform=session.platform
    )

    return DeviceTransferResponse(
        success=True
    )
