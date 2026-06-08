import asyncio
from fastapi import WebSocket


class WSManager:
    def __init__(self):
        self._connections: dict[str, WebSocket] = {}
        self._lock = asyncio.Lock()

    async def connect(self, key: str, websocket: WebSocket):
        await websocket.accept()

        async with self._lock:
            self._connections[key] = websocket

    async def disconnect(self, key: str):
        async with self._lock:
            self._connections.pop(key, None)

    async def has_connection(self, key: str) -> bool:
        async with self._lock:
            return key in self._connections

    async def send(self, key: str, payload: dict) -> bool:
        async with self._lock:
            ws = self._connections.pop(key, None)

        if ws is None:
            return False

        try:
            await ws.send_json(payload)
            await ws.close(code=1000)
            return True
        except Exception:
            return False


ws_manager = WSManager()