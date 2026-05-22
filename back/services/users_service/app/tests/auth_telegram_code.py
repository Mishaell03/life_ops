from datetime import datetime, timedelta, timezone

from sqlalchemy.orm import Session

from app.db import SessionLocal
from app.db.models import AuthChallenges

# =========================
# TEST CONFIG
# =========================
DEVICE_ID = "test-device-123456789"
USER_ID = 1000000
CODE = "0000"
TTL_MINUTES = 10


def create_test_challenge():
    db: Session = SessionLocal()

    try:
        now = datetime.now(timezone.utc)

        # удалить старые challenge для устройства
        (
            db.query(AuthChallenges)
            .filter(AuthChallenges.device_id == DEVICE_ID)
            .delete()
        )

        challenge = AuthChallenges(
            user_id=USER_ID,
            device_id=DEVICE_ID,
            code=CODE,
            failed_attempts=0,
            expires_at=now + timedelta(minutes=TTL_MINUTES),
        )

        db.add(challenge)
        db.commit()

        print("===================================")
        print("TEST CHALLENGE CREATED")
        print(f"DEVICE_ID: {DEVICE_ID}")
        print(f"CODE: {CODE}")
        print("===================================")

    finally:
        db.close()


if __name__ == "__main__":
    create_test_challenge()