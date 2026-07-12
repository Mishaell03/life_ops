import secrets
from datetime import datetime, timedelta, timezone

from fastapi import APIRouter, Request, Depends
from redis.asyncio import Redis
from app.db.redis import get_redis
from sqlalchemy.orm import Session

from app.api.v1.services.yandex.build import build_auth_url
from app.api.v1.services.yandex.get_token import get_yandex_token
from app.api.v1.services.yandex.get_profile import get_yandex_profile
from app.core.config import Settings
from app.db import get_db
from app.db.models import (
    RegistrationSessions,
    User,
    UserRecoveryKeys,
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
    DeviceTransferResponse,
    YandexCreatLinkResponse,
    YandexCreatLinkRequest,
    YandexLoginCallbackRequest,
    YandexLoginCallbackResponse,
)
from app.db.redis.challenges.auth import (
    verify_tg_auth_challenge,
    create_qr_challenge,
    update_qr_challenge,
    create_yandex_challenge,
    get_yandex_challenge
)

from app.utilit.phone import normalize_phone, make_hash, make_encryption

router = APIRouter(prefix="/login", tags=["Login"])


@router.post("/tg", response_model=CodeVerifResponse)
async def login(
        request: Request,
        request_data: CodeVerifRequest,
        db: Session = Depends(get_db),
        redis: Redis = Depends(get_redis)
):
    """Authorization with Telegram code"""
    now = datetime.now(timezone.utc)

    client_ip = get_client_ip(request)

    if client_ip is None:
        raise_backend_error(
            db=db,
            request=request,
            code="IP_NOT_FOUND",
            language=request_data.language,
        )

    challenge = await verify_tg_auth_challenge(
        redis,
        device_id=request_data.device_id,
        code=request_data.code,
        max_attempts=5
    )

    if challenge.status != 'success':
        raise_backend_error(
            db=db,
            code=challenge.status,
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
        redis: Redis = Depends(get_redis),
):
    """Create QR-code on new device (login in old account)"""

    challenge = await create_qr_challenge(
        redis,
        device_id=request_data.device_id,
        public_key=request_data.public_key,
        ttl_seconds=900,
        min_ttl_seconds=200,
    )

    if challenge.status != 'success':
        if challenge.status == 'reused':
            user_event_logs(
                db,
                request=request,
                event="RETURNED_EXISTING_QR",
                status_code=200,
                device_id=request_data.device_id,
            )

            return QrCodeResponse(
                code=challenge.code,
                expires_in=int(challenge.ttl_seconds)
            )

        raise_backend_error(
            db=db,
            request=request,
            code=challenge.status,
            language=request_data.language,
            device_id=request_data.device_id,
        )

    user_event_logs(
        db,
        request=request,
        event="CREATED_QR",
        status_code=200,
        device_id=request_data.device_id,
    )

    return QrCodeResponse(
        code=challenge.code,
        expires_in=int(challenge.ttl_seconds)
    )


@router.post('/qr/device-transfer', response_model=DeviceTransferResponse)
async def qr_device_transfer(
        request: Request,
        request_data: DeviceTransferRequest,
        session: RegistrationSessions = Depends(get_verified_session),
        db: Session = Depends(get_db),
        redis: Redis = Depends(get_redis),
):
    """Push encryption key from old device to new device (after skan QR)"""
    challenge = await update_qr_challenge(
        redis,
        code=request_data.code,
        user_id=session.user_id,
        salt=request_data.salt,
        encrypted_master_key=request_data.encrypted_master_key,
        nonce=request_data.nonce,
        tag=request_data.tag,
    )

    if challenge.status != 'success':
        raise_backend_error(
            db=db,
            code=challenge.status,
            request=request,
            language=session.language,
            session_id=session.id,
            device_id=session.device_id,
            user_id=session.user_id,
            platform=session.platform
        )

    user_event_logs(
        db,
        request=request,
        event="SUCCESS_DEVICE_TRANSFER",
        status_code=200,
        device_id=session.device_id,
        user_id=session.user_id,
        session_id=session.id,
        platform=session.platform
    )

    return DeviceTransferResponse(
        success=True
    )

@router.post('/yandex', response_model=YandexCreatLinkResponse)
async def create_yandex_link(
        request: Request,
        request_data: YandexCreatLinkRequest,
        db: Session = Depends(get_db),
        redis: Redis = Depends(get_redis),
):
    """Create Yandex login link"""
    challenge = await create_yandex_challenge(
        redis,
        device_id=request_data.device_id,
        platform=request_data.platform,
        language=request_data.language,
        ttl_seconds=600,
        min_ttl_seconds=300,
    )

    if challenge.status != 'success':
        if challenge.status != 'reused':
            raise_backend_error(
                db=db,
                code=challenge.status,
                request=request,
                language=request_data.language,
                device_id=request_data.device_id,
                platform=request_data.platform
            )

        user_event_logs(
            db,
            request=request,
            event="RETURNED_EXISTING_QR",
            status_code=200,
            device_id=request_data.device_id,
        )

    else: user_event_logs(
            db,
            request=request,
            event="CREATED_YANDEX_LINK",
            status_code=200,
            device_id=request_data.device_id,
            platform=request_data.platform
        )

    if request_data.platform == 'web':
        redirect_url = Settings.yandex_redirect_url_web
    else:
        redirect_url = Settings.yandex_redirect_url_mobile

    link = build_auth_url(
        redirect_uri=redirect_url,
        state=challenge.state,
        code_public=challenge.code_public,
    )

    return YandexCreatLinkResponse(
        link=link,
    )

@router.post('/yandex/callback', response_model=YandexLoginCallbackResponse)
async def yandex_login_callback(
        request: Request,
        request_data: YandexLoginCallbackRequest,
        db: Session = Depends(get_db),
        redis: Redis = Depends(get_redis),
):
    """Yandex login and get session token"""
    now = datetime.now(timezone.utc)

    client_ip = get_client_ip(request)

    if not client_ip:
        raise_backend_error(
            db=db,
            request=request,
            code="IP_NOT_FOUND",
        )

    challenge = await get_yandex_challenge(
        redis,
        state=request_data.state,
    )

    if challenge.status != 'success':
        raise_backend_error(
            db=db,
            code=challenge.status,
            request=request,
        )

    token_result = await get_yandex_token(
        code=request_data.code,
        code_private=challenge.code_private,
    )

    if token_result.status != 'success':
        raise_backend_error(
            db=db,
            code=token_result.status,
            request=request,
            language=challenge.language,
            device_id=challenge.device_id,
            platform=challenge.platform,
        )

    profile_result = await get_yandex_profile(
        access_token=token_result.access_token
    )

    if profile_result.status != 'success':
        raise_backend_error(
            db=db,
            code=profile_result.status,
            request=request,
            language=challenge.language,
            device_id=challenge.device_id,
            platform=challenge.platform,
        )

    profile = profile_result.data

    phone = (
        profile.get('default_phone', {}).get('number')
        if profile
        else None
    )

    if not phone:
        raise_backend_error(
            db=db,
            code="YANDEX_NO_PHONE",
            request=request,
            language=challenge.language,
            device_id=challenge.device_id,
            platform=challenge.platform,
        )

    normalized_phone = normalize_phone(
        db=db,
        request=request,
        phone=phone,
        language=challenge.language,
    )
    phone_hash = make_hash(normalized_phone)
    phone_enc = make_encryption(phone)

    user = (
        db.query(User)
        .filter(User.phone_hash == phone_hash)
        .first()
    )

    is_new_account = False

    if not user:
        is_new_account = True

        user = User(
            phone_hash=phone_hash,
            phone_enc=phone_enc,
            name=(
                profile.get('display_name')
                or profile.get('real_name')
                or profile.get('first_name')
                if profile
                else None
            ),
        )

        # FIXME: image need download to minio
        avatar_id = profile.get('default_avatar_id') if profile else None
        if avatar_id:
            user.img = (
                f"https://avatars.yandex.net/get-yapic/"
                f"{avatar_id}/islands-200"
            )
        db.add(user)
        db.flush()

    if user.is_blocked:
        raise_backend_error(
            db=db,
            code="USER_BLOCKED",
            request=request,
            language=challenge.language,
            device_id=challenge.device_id,
            platform=challenge.platform,
            user_id=user.user_id,
        )

    existing_sessions = (
        db.query(RegistrationSessions)
        .filter(
            RegistrationSessions.device_id == challenge.device_id,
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
            RegistrationSessions.device_id != challenge.device_id,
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

    is_new_account = is_new_account or not has_recovery_key

    session_token = secrets.token_urlsafe(32)

    registration_session = RegistrationSessions(
        device_id=challenge.device_id,
        user_id=user.user_id,
        public_key=request_data.public_key,
        session=session_token,
        ip=client_ip,
        language=challenge.language,
        platform=challenge.platform,
        provider='ya',
        is_verified=False,
        expires_at=now + timedelta(days=180),
    )

    db.add(registration_session)
    db.commit()
    db.refresh(registration_session)

    user_event_logs(
        db,
        request=request,
        event="YANDEX_LOGIN_SUCCESS",
        status_code=200,
        user_id=user.user_id,
        session_id=registration_session.id,
        device_id=challenge.device_id,
    )

    return YandexLoginCallbackResponse(
        session=session_token,
        has_trusted_devices=has_trusted_devices,
        is_new_account=is_new_account,
    )
