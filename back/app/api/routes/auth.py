import secrets
from datetime import datetime, timezone

from fastapi import APIRouter, Depends, HTTPException, status
from sqlalchemy import select
from sqlalchemy.orm import Session, joinedload

from app.api.dependencies import get_db
from app.db.models import RegistrationSession
from app.schemas.auth import LoginRequest, LoginResponse

router = APIRouter(prefix="/auth", tags=["auth"])


@router.post("/login", response_model=LoginResponse)
def login(payload: LoginRequest, db: Session = Depends(get_db)) -> LoginResponse:
    stmt = (
        select(RegistrationSession)
        .where(
            RegistrationSession.code == payload.code,
            RegistrationSession.device_id == payload.device_id,
        )
        .order_by(RegistrationSession.id.desc())
        .with_for_update()
    )
    registration_session = db.execute(stmt).scalars().first()

    if registration_session is None:
        raise HTTPException(
            status_code=status.HTTP_401_UNAUTHORIZED,
            detail="Неверный код подтверждения",
        )

    if registration_session.expires_at <= datetime.now(timezone.utc):
        raise HTTPException(
            status_code=status.HTTP_401_UNAUTHORIZED,
            detail="Код просрочен",
        )

    if registration_session.session is not None:
        raise HTTPException(
            status_code=status.HTTP_409_CONFLICT,
            detail= 'Код уже был использован'
        )

    user = registration_session.user
    if user is None:
        raise HTTPException(
            status_code=status.HTTP_404_NOT_FOUND,
            detail="Пользователь не найден",
        )

    if user.is_blocked:
        raise HTTPException(
            status_code=status.HTTP_403_FORBIDDEN,
            detail="Пользователь заблокирован",
        )

    registration_session.public_key = payload.public_key

    session_token = secrets.token_urlsafe(32)
    registration_session.session = session_token

    registration_session.code = secrets.token_urlsafe(16)
    registration_session.expires_at = datetime.now(timezone.utc)

    db.commit()
    db.refresh(registration_session)

    return LoginResponse(
        session=registration_session.session or "",
        user_id=user.user_id,
        name=user.name,
        is_admin=user.is_admin,
        is_blocked=user.is_blocked,
    )