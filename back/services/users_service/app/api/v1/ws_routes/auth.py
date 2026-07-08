import asyncio
import json
import logging
import secrets
from contextlib import suppress
from datetime import timedelta, datetime, timezone

from fastapi import APIRouter, WebSocket, WebSocketDisconnect, Depends
from sqlalchemy.exc import SQLAlchemyError
from sqlalchemy.orm import Session
from redis.asyncio import Redis
from app.db.redis import get_redis

from app.core import session
from app.db import get_db
from app.core.ws.ws_manager import ws_manager
from app.db.models import RegistrationSessions
from app.core.errors import send_ws_backend_error
from app.core.user_event_logs import user_event_logs

from app.db.redis.challenges.auth import get_qr_challenge, delete_qr_challenge

from app.db.redis.models import qr_auth_code_key

router = APIRouter()

@router.websocket("/qr")
async def qr_ws(
        websocket: WebSocket,
        code: str,
        language: str,
        db: Session = Depends(get_db),
        redis: Redis = Depends(get_redis),
):
    now = datetime.now(timezone.utc)

    challenge = await get_qr_challenge(
        redis,
        code=code
    )

    if challenge.status != 'success':
        await send_ws_backend_error(
            db=db,
            websocket=websocket,
            code=challenge.status,
            language=language,
        )
        return

    await ws_manager.connect(code, websocket)

    user_event_logs(
        db,
        request=websocket,
        event="QR_WS_CONNECTED",
        status_code=101,
        device_id=challenge.device_id,
    )

    success_done = False

    pubsub = redis.pubsub()
    await pubsub.subscribe("device_transfer")

    async def wait_for_notify():
        async for message in pubsub.listen():
            if message["type"] != "message":
                continue
            try:
                data = json.loads(message["data"])
            except (TypeError, ValueError):
                continue
            if data.get("type") != "DEVICE_TRANSFER_READY":
                continue
            if data.get("code") != code:
                continue
            return

    try:
        notify_task = asyncio.create_task(wait_for_notify())

        # ttl = await redis.ttl(code and qr_auth_code_key())
        # timeout_seconds = ttl if ttl and ttl > 0 else 900
        timeout_task = asyncio.create_task(asyncio.sleep(800))

        disconnect_task = asyncio.create_task(websocket.receive())

        done, pending = await asyncio.wait(
            {notify_task, timeout_task, disconnect_task},
            return_when=asyncio.FIRST_COMPLETED,
        )

        for task in pending:
            task.cancel()
        for task in pending:
            with suppress(asyncio.CancelledError):
                await task

        if timeout_task in done:
            await send_ws_backend_error(
                db=db,
                websocket=websocket,
                code="EXPIRES_QR_WS",
                language=language,
                device_id=challenge.device_id,
            )
            user_event_logs(
                db,
                request=websocket,
                event="QR_WS_DISCONNECTED",
                status_code=1000,
                device_id=challenge.device_id,
                platform=None,
            )
            return

        if disconnect_task in done and not success_done:
            user_event_logs(
                db,
                request=websocket,
                event="QR_WS_DISCONNECTED",
                status_code=1000,
                device_id=challenge.device_id,
                user_id=challenge.user_id,
                platform=None,
            )
            return

        if notify_task in done:
            updated = await get_qr_challenge(redis, code=code)

            if updated.status != 'success':
                await send_ws_backend_error(
                    db=db,
                    websocket=websocket,
                    code=updated.status,
                    language=language,
                    device_id=challenge.device_id,
                )
                return

            try:
                session_token = secrets.token_urlsafe(32)

                new_session = RegistrationSessions(
                    device_id=challenge.device_id,
                    user_id=updated.user_id,
                    public_key=challenge.public_key,
                    session=session_token,
                    language=language,
                    provider="qr",
                    is_verified=True,
                    expires_at=now + timedelta(days=180)
                )

                db.add(new_session)
                db.commit()
                db.refresh(new_session)

                payload = {
                    "session": session_token,
                    "salt": updated.salt,
                    "encrypted_master_key": updated.encrypted_master_key,
                    "nonce": updated.nonce,
                    "tag": updated.tag,
                }

                user_event_logs(
                    db=db,
                    request=websocket,
                    event="SUCCESS_QR_WS",
                    status_code=200,
                    device_id=challenge.device_id,
                    user_id=updated.user_id,
                    session_id=new_session.id,
                    platform=None,
                )

                success_done = True
                await ws_manager.send(code, payload)

                await delete_qr_challenge(
                    redis,
                    code=code,
                    device_id=challenge.device_id
                )
            except SQLAlchemyError as e:
                db.rollback()
                logging.error(f"SQLAlchemyError in qr_ws: {e}")
                await send_ws_backend_error(
                    db=db,
                    websocket=websocket,
                    code="INVALID_QR_WS",
                    language=language,
                    device_id=challenge.device_id,
                )
            return

    except WebSocketDisconnect:
        if not success_done:
            user_event_logs(
                db,
                request=websocket,
                event="QR_WS_DISCONNECTED",
                status_code=1000,
                device_id=challenge.device_id,
                user_id=challenge.user_id,
                platform=None,
            )
    finally:
        await pubsub.unsubscribe("device_transfer")
        await pubsub.close()
        await ws_manager.disconnect(code)
