import asyncio
import asyncpg
import json
from app.core.config import settings


class PostgresListener:
    def __init__(self, dsn: str):
        self.dsn = dsn
        self._callbacks = []
        self._conn = None

    def add_callback(self, callback):
        if callback not in self._callbacks:
            self._callbacks.append(callback)

    def remove_callback(self, callback):
        if callback in self._callbacks:
            self._callbacks.remove(callback)

    async def listen(self, channel: str):
        self._conn = await asyncpg.connect(dsn=self.dsn)
        await self._conn.add_listener(channel, self._handle_notify)

        await asyncio.Event().wait()

    def _handle_notify(self, connection, pid, channel, payload):
        try:
            data = json.loads(payload)
        except json.JSONDecodeError:
            return

        asyncio.create_task(self._dispatch(data))

    async def _dispatch(self, data: dict):
        for callback in list(self._callbacks):
            await callback(data)


pg_listener = PostgresListener(settings.database_dsn)