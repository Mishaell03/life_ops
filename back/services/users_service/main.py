from fastapi import FastAPI

from app.router import router_v1
from app.core.config import settings
app = FastAPI(
    title="Life Ops Users Service",
    description="Users API base URL: /api",
    version="1.0.0",
    docs_url="/users_service/docs",
    redoc_url="/users_service/redoc",
    openapi_url="/users_service/openapi.json",
)

app.include_router(router_v1)

if __name__ == "__main__":
    import uvicorn

    uvicorn.run(
        "main:app",
        host=settings.api_host,
        port=settings.api_port,
        reload=settings.api_reload,
    )