import asyncio
import base64
import secrets
from contextlib import suppress
from datetime import timedelta, datetime, timezone
from fastapi import APIRouter, WebSocket, WebSocketDisconnect, Depends
from sqlalchemy.exc import SQLAlchemyError
from sqlalchemy.orm import Session

from app.db import get_db
from app.core.ws.ws_manager import ws_manager
from app.db.models import DeviceTransfer, RegistrationSessions
from app.core.errors import send_ws_backend_error
from app.core.user_event_logs import user_event_logs
from app.core.ws.pg_listener import pg_listener

router = APIRouter()

def b64(value: bytes | None) -> str | None:
    if value is None:
        return None
    return base64.b64encode(value).decode('utf-8')

def is_device_transfer_used(device_transfer: DeviceTransfer) -> bool:
    return (
        device_transfer.user_id is not None
        or device_transfer.salt is not None
        or device_transfer.encrypted_master_key is not None
        or device_transfer.nonce is not None
        or device_transfer.tag is not None
    )

@router.websocket("/qr")
async def qr_ws(
    websocket: WebSocket,
    code: str,
    db: Session = Depends(get_db)
):
    now = datetime.now(timezone.utc)

    device_transfer: DeviceTransfer = (
        db.query(DeviceTransfer)
        .filter(DeviceTransfer.code == code)
        .first()
    )

    if not device_transfer:
        await send_ws_backend_error(
            db=db,
            websocket=websocket,
            code="DEVICE_QR_WS",
            language="en",
        )
        await ws_manager.disconnect(code)
        return


    if device_transfer.expires_at <= now:
        await send_ws_backend_error(
            db=db,
            websocket=websocket,
            code="EXPIRES_QR_WS",
            language=device_transfer.language,
            device_id=device_transfer.device_id
        )
        await ws_manager.disconnect(code)
        return

    if is_device_transfer_used(device_transfer):
        await send_ws_backend_error(
            db=db,
            websocket=websocket,
            code="INVALID_QR_WS",
            language=device_transfer.language,
            device_id=device_transfer.device_id,
        )
        return

    await ws_manager.connect(code, websocket)

    user_event_logs(
        db,
        request=websocket,
        event="QR_WS_CONNECTED",
        status_code=101,
        device_id=device_transfer.device_id,
    )

    remaining_seconds = (device_transfer.expires_at - now).total_seconds()
    notify_done = asyncio.Event()
    success_done = False

    async def notify_callback(data: dict):
        if data.get("type") != "DEVICE_TRANSFER_READY":
            return

        if data.get("code") != code:
            return

        try:
            db.refresh(device_transfer)
            device_transfer.expires_at = now
            session_token = secrets.token_urlsafe(32)

            new_session = RegistrationSessions(
                device_id=device_transfer.device_id,
                user_id=device_transfer.user_id,
                public_key=device_transfer.public_key,
                session=session_token,
                language=device_transfer.language,
                provider="qr",
                is_verified=True,
                expires_at=now + timedelta(days=180)
            )

            db.add(new_session)
            db.commit()
            db.refresh(new_session)

            payload = {
                "session": session_token,
                "salt": b64(device_transfer.salt),
                "encrypted_master_key": b64(device_transfer.encrypted_master_key),
                "nonce": b64(device_transfer.nonce),
                "tag": b64(device_transfer.tag),
            }

            user_event_logs(
                db,
                request=websocket,
                event="SUCCESS_QR_WS",
                status_code=200,
                device_id=device_transfer.device_id,
                user_id=device_transfer.user_id,
                session_id=new_session.id,
                platform = None
            )

            nonlocal success_done
            success_done = True
            await ws_manager.send(code, payload)

        except SQLAlchemyError:
            db.rollback()

            await send_ws_backend_error(
                db=db,
                websocket=websocket,
                code="INVALID_QR_WS",
                language=device_transfer.language,
                device_id=device_transfer.device_id,
            )

        finally:
            notify_done.set()

    pg_listener.add_callback(notify_callback)

    try:
        notify_task = asyncio.create_task(notify_done.wait())
        timeout_task = asyncio.create_task(asyncio.sleep(remaining_seconds))
        disconnect_task = asyncio.create_task(websocket.receive())

        done, pending = await asyncio.wait(
            {
                notify_task,
                timeout_task,
                disconnect_task
            },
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
                language=device_transfer.language,
                device_id=device_transfer.device_id,
            )
            return

        if disconnect_task in done and not success_done:
            user_event_logs(
                db,
                request=websocket,
                event="QR_WS_DISCONNECTED",
                status_code=1000,
                device_id=device_transfer.device_id,
                user_id=device_transfer.user_id,
                platform=None,
            )
            return

        if notify_task in done:
            return

    except WebSocketDisconnect:
        if not success_done:
            user_event_logs(
                db,
                request=websocket,
                event="QR_WS_DISCONNECTED",
                status_code=1000,
                device_id=device_transfer.device_id,
                user_id=device_transfer.user_id,
                platform=None,
            )
    finally:
        pg_listener.remove_callback(notify_callback)
        await ws_manager.disconnect(code)