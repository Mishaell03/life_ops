from fastapi import HTTPException
from sqlalchemy.orm import Session
from app.db.models import BackendErrors, BackendErrorsLocalization


def raise_backend_error(
    db: Session,
    *,
    code: str,
    language: str = "en",
) -> None:

    backend_error = (
        db.query(BackendErrors)
        .filter(BackendErrors.code == code)
        .first()
    )

    # если ошибка не найдена в таблице
    if backend_error is None:
        raise HTTPException(
            status_code=500,
            detail={
                "code": "UNKNOWN_ERROR",
                "message": "Unknown backend error",
            }
        )

    localization = (
        db.query(BackendErrorsLocalization)
        .filter(
            BackendErrorsLocalization.code == code,
            BackendErrorsLocalization.language == language
        )
        .first()
    )

    if localization is None:
        localization = (
            db.query(BackendErrorsLocalization)
            .filter(
                BackendErrorsLocalization.code == code,
                BackendErrorsLocalization.language == "en"
            )
            .first()
        )

    raise HTTPException(
        status_code=backend_error.http_status,
        detail={
            "code": backend_error.code,
            "message": localization.message if localization else backend_error.code
        }
    )