from fastapi import APIRouter

from app.api.routes.system import router as system_router
from app.api.routes.users import router as users_router


api_router = APIRouter()
api_router.include_router(system_router)
api_router.include_router(users_router, prefix="/api/v1")
