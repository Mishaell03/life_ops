from fastapi import Depends, APIRouter
from sqlalchemy.orm import Session

from app.db import get_db
from app.db.models import (
    RegistrationSessions,
    UserRecoveryKeys,
)
from app.core.session import get_current_session
from app.core.errors import raise_backend_error
from app.utilit.base64 import decode_base64_field
from app.api.v1.schemas.recovery_key import (
    RecoveryKeyRequest,
    RecoveryKeyResponse
)

router = APIRouter(prefix="/recovery-key", tags=["Recovery Key"])

@router.post("/create", response_model=RecoveryKeyResponse)
async def recovery_key(
        request_data: RecoveryKeyRequest,
        session: RegistrationSessions = Depends(get_current_session),
        db: Session = Depends(get_db),
):
    existing_recovery_key = (
        db.query(UserRecoveryKeys)
        .filter(UserRecoveryKeys.user_id == session.user_id)
        .first()
    )

    if existing_recovery_key is not None:
        raise_backend_error(
            db=db,
            code="RECOVERY_KEY_ALREADY_EXISTS",
            language=session.language,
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
    db.add(recovery_key)
    db.commit()
    return RecoveryKeyResponse(
        success=True,
    )