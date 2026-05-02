from fastapi import APIRouter

from app.api.routes.auth import router as auth_router
from app.api.routes.system import router as system_router


api_router = APIRouter(prefix="/api")
api_router.include_router(system_router)
api_router.include_router(auth_router)
