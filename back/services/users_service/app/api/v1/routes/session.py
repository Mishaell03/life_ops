import secrets
from datetime import datetime, timezone, timedelta

from fastapi import APIRouter, Request, Depends
from sqlalchemy.orm import Session

from app.db import get_db
from app.db.models import (
    RegistrationSessions,
    AppVersions
)
from app.core.session import get_current_session
from app.core.errors import raise_backend_error
from app.core.user_event_logs import user_event_logs
from app.api.v1.schemas.session import (
    DeviceRequest,
    DeviceResponse,
    SessionRequest,
    SessionResponse,
    RefreshSessionResponse
)

router = APIRouter(prefix="/session", tags=["Session"])

def get_supported_app_version(
    *,
    db: Session,
    request: Request,
    session: RegistrationSessions,
    platform: str,
    app_version: str,
) -> AppVersions:
    version = (
        db.query(AppVersions)
        .filter(
            AppVersions.platform == platform,
            AppVersions.app_version == app_version,
        )
        .first()
    )

    if not version:
        raise_backend_error(
            db=db,
            request=request,
            code="APP_VERSION_NOT_FOUND",
            language=session.language,
            user_id=session.user_id,
            session_id=session.id,
            device_id=session.device_id,
            platform=platform,
        )

    if version.is_force_update:
        raise_backend_error(
            db=db,
            request=request,
            code="APP_VERSION_IS_NOT_SUPPORTED",
            language=session.language,
            user_id=session.user_id,
            session_id=session.id,
            device_id=session.device_id,
            platform=platform,
        )

    return version

@router.post("/device", response_model=DeviceResponse)
async def fill_device_info(
        request: Request,
        request_data: DeviceRequest,
        session: RegistrationSessions = Depends(get_current_session),
        db: Session = Depends(get_db),
):
    if session.app_version and session.device_name and session.platform:
        raise_backend_error(
            db=db,
            request=request,
            code="DEVICE_INFO_ALREADY_FILED",
            language=session.language,
            user_id=session.user_id,
            session_id=session.id,
            device_id=session.device_id,
            platform=request_data.platform
        )

    get_supported_app_version(
        db=db,
        request=request,
        session=session,
        platform=request_data.platform,
        app_version=request_data.app_version,
    )

    session.app_version = request_data.app_version
    session.device_name = request_data.device_name
    session.platform = request_data.platform

    db.commit()
    db.refresh(session)

    user_event_logs(
        db,
        request=request,
        event="FILLED_DEVICE_INFO",
        status_code=200,
        user_id=session.user_id,
        session_id=session.id,
        device_id=session.device_id,
        platform=request_data.platform
    )

    return DeviceResponse(
        success=True
    )


@router.post('/bootstrap', response_model=SessionResponse)
async def bootstrap_session(
        request: Request,
        request_data: SessionRequest,
        session: RegistrationSessions = Depends(get_current_session),
        db: Session = Depends(get_db)
):
    if not session.app_version or not session.device_name or not session.platform:
        raise_backend_error(
            db=db,
            request=request,
            code="DEVICE_INFO_NOT_FOUND",
            language=session.language,
            user_id=session.user_id,
            session_id=session.id,
            device_id=session.device_id,
            platform=session.platform
        )

    version = get_supported_app_version(
        db=db,
        request=request,
        session=session,
        platform=session.platform,
        app_version=request_data.app_version,
    )

    now = datetime.now(timezone.utc)
    is_session_need_update = (session.expires_at <= now + timedelta(days=90))

    is_updated = session.app_version != version.app_version

    release_notes = None
    event = "SUCCESS_BOOTSTRAP_SESSION"

    if is_updated:
        release_notes = version.user_release_notes
        event = "SUCCESS_UPDATE_BOOTSTRAP_SESSION"

    user_event_logs(
        db,
        request=request,
        event=event,
        status_code=200,
        user_id=session.user_id,
        session_id=session.id,
        device_id=session.device_id,
        platform=session.platform
    )

    return SessionResponse(
        is_session_need_update=is_session_need_update,
        is_updated=is_updated,
        release_notes=release_notes
    )

@router.post('/refresh', response_model=RefreshSessionResponse)
async def refresh_session_token(
        request: Request,
        session: RegistrationSessions = Depends(get_current_session),
        db: Session = Depends(get_db)
):
    if not session.is_verified:
        raise_backend_error(
            db=db,
            request=request,
            code="SESSION_NOT_VERIFIED",
            language=session.language,
            user_id=session.user_id,
            session_id=session.id,
            device_id=session.device_id,
            platform=session.platform
        )

    now = datetime.now(timezone.utc)

    if session.expires_at > now + timedelta(days=90):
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

    session_token = secrets.token_urlsafe(32)

    session.session = session_token
    session.expires_at = now + timedelta(days=180)

    db.commit()
    db.refresh(session)

    user_event_logs(
        db,
        request=request,
        event='SUCCESS_UPDATE_SESSION',
        status_code=200,
        user_id=session.user_id,
        session_id=session.id,
        device_id=session.device_id,
        platform=session.platform
    )

    return RefreshSessionResponse(
        session=session_token
    )
