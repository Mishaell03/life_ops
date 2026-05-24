from datetime import datetime, timezone

from fastapi import Depends, Request
from fastapi.security import HTTPAuthorizationCredentials, HTTPBearer
from sqlalchemy.orm import Session

from app.db import get_db
from app.db.models import RegistrationSessions
from app.core.errors import raise_backend_error


security = HTTPBearer()


def get_current_session(
    request: Request,
    credentials: HTTPAuthorizationCredentials = Depends(security),
    db: Session = Depends(get_db),
) -> RegistrationSessions:

    session_token = credentials.credentials.strip()

    if not session_token:
        raise_backend_error(
            db=db,
            request=request,
            code="INVALID_SESSION",
            language="en",
        )

    now = datetime.now(timezone.utc)

    session: RegistrationSessions = (
        db.query(RegistrationSessions)
        .filter(
            RegistrationSessions.session == session_token,
            RegistrationSessions.revoked_at.is_(None),
            RegistrationSessions.expires_at > now,
        )
        .first()
    )

    if session is None:
        raise_backend_error(
            db=db,
            request=request,
            code="INVALID_SESSION",
            language="en",
        )

    return session

def get_verified_session(
    request: Request,
    session: RegistrationSessions = Depends(get_current_session),
    db: Session = Depends(get_db),
) -> RegistrationSessions:

    if not session.is_verified:
        raise_backend_error(
            db=db,
            request=request,
            code="SESSION_NOT_VERIFIED",
            language=session.language,
            session_id=session.id,
            user_id= session.user_id,
        )

    return session