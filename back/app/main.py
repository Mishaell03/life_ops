from contextlib import asynccontextmanager

from fastapi import FastAPI

from app.api.router import api_router
from app.db.db import Base, engine, ensure_database_exists
from app.db import models  # noqa: F401


@asynccontextmanager
async def lifespan(_: FastAPI):
    ensure_database_exists()
    Base.metadata.create_all(bind=engine)
    yield


app = FastAPI(
    title="Life Ops API",
    description="Base API URL: `/api`",
    version="0.1.0",
    docs_url="/docs",
    redoc_url="/redoc",
    openapi_url="/openapi.json",
    lifespan=lifespan,
)
app.include_router(api_router)
