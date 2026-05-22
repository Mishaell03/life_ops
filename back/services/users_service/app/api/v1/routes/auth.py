import secrets
from datetime import datetime, timedelta, timezone

from fastapi import APIRouter, Request, Depends
from sqlalchemy.orm import Session

from app.db import get_db
from app.db.models import (
    AuthChallenges,
    RegistrationSessions,
    User,
)
from app.core.client_ip import get_client_ip

from app.core.errors import raise_backend_error
from app.api.v1.schemas.auth import (
    CodeVerif,
    CodeVerifResponse,
)

router = APIRouter(prefix="/login", tags=["login"])


@router.post("/", response_model=CodeVerifResponse)
async def login(
        request_data: CodeVerif,
        request: Request,
        db: Session = Depends(get_db),
):
    now = datetime.now(timezone.utc)
    max_failed_attempts = 5

    challenge = (
        db.query(AuthChallenges)
        .filter(
            AuthChallenges.device_id == request_data.device_id,
            AuthChallenges.consumed_at.is_(None),
            AuthChallenges.expires_at > now,
        )
        .first()
    )

    if challenge is None:
        raise_backend_error(
            db=db,
            code="INVALID_CODE",
            language=request_data.language,
        )

    failed_attempt = challenge.failed_attempts or 0

    if failed_attempt >= max_failed_attempts:
        challenge.consumed_at = now
        db.commit()

        raise_backend_error(
            db=db,
            code="TOO_MANY_ATTEMPTS",
            language=request_data.language,
        )

    if challenge.code != request_data.code:
        challenge.failed_attempts = failed_attempt + 1

        db.commit()

        raise_backend_error(
            db=db,
            code="INVALID_CODE",
            language=request_data.language,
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
            language=request_data.language,
        )

    if user.is_blocked:
        raise_backend_error(
            db=db,
            code="USER_BLOCKED",
            language=request_data.language,
        )

    session_token = secrets.token_urlsafe(64)

    client_ip = get_client_ip(request)

    if client_ip is None:
        raise_backend_error(
            db=db,
            code="IP_NOT_FOUND",
            language=request_data.language,
        )

    registration_session = RegistrationSessions(
        device_id=request_data.device_id,
        user_id=user.user_id,
        session=session_token,
        ip=client_ip,
        language=request_data.language,
        provider="tg",
        expires_at=now + timedelta(days=30),
    )

    challenge.consumed_at = now

    db.add(registration_session)
    db.commit()
    db.refresh(registration_session)

    return CodeVerifResponse(
        session=session_token,
    )
