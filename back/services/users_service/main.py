import asyncio
import logging
from contextlib import asynccontextmanager, suppress

from fastapi import FastAPI
from fastapi.staticfiles import StaticFiles
from redis.asyncio import Redis

from app.core.ws.pg_listener import pg_listener
from app.core import redis as redis_module
from app.router import router_v1, router_v1_ws
from app.core.config import settings


@asynccontextmanager
async def lifespan(app: FastAPI):
    try:
        redis = Redis.from_url(
            settings.redis_url,
            decode_responses=True,
        )
        await redis.ping()
        redis_module.redis_client = redis
        logging.info("✅ Redis connected")
    except Exception as e:
        logging.info(f"❌ Redis connection failed: {e}")
        raise

    listener_task = asyncio.create_task(
        pg_listener.listen("device_transfer")
    )
    logging.info("✅ PostgreSQL listener started")

    try:
        yield
    finally:
        if redis_module.redis_client is not None:
            await redis_module.redis_client.close()
            logging.info("❌ Redis disconnected")

        listener_task.cancel()
        with suppress(asyncio.CancelledError):
            await listener_task
        logging.info("❌ PostgreSQL listener stopped")


app = FastAPI(
    title="Life Ops Users Service",
    description="Users API base URL: /api",
    version="1.0.0",
    docs_url="/users_service/docs",
    redoc_url="/users_service/redoc",
    openapi_url="/users_service/openapi.json",
    lifespan=lifespan,
)

app.mount(
    "/users_service/docs/ws",
    StaticFiles(directory="app/docs", html=True),
    name="ws_docs",
)

app.include_router(router_v1)
app.include_router(router_v1_ws)


if __name__ == "__main__":
    import uvicorn

    uvicorn.run(
        "main:app",
        host=settings.api_host,
        port=settings.api_port,
        reload=settings.api_reload,
    )