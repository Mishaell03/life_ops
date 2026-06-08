import asyncio
from contextlib import asynccontextmanager, suppress

from fastapi import FastAPI
from fastapi.staticfiles import StaticFiles

from app.core.ws.pg_listener import pg_listener
from app.router import router_v1, router_v1_ws
from app.core.config import settings


@asynccontextmanager
async def lifespan(app: FastAPI):
    listener_task = asyncio.create_task(
        pg_listener.listen("device_transfer")
    )

    try:
        yield
    finally:
        listener_task.cancel()

        with suppress(asyncio.CancelledError):
            await listener_task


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