import logging
import httpx
from app.api.v1.services.schemas.yandex import YandexGetProfileResponse
from app.core.config import Settings

async def get_yandex_profile(
        *,
        access_token: str,
) -> YandexGetProfileResponse:
    try:
        async with httpx.AsyncClient(timeout=20.0) as client:
            response = await client.get(
                Settings.yandex_info_url,
                headers={
                    "Authorization": f"OAuth {access_token}"
                },
                params={
                    "format": "json",
                }
            )

            if response.is_error:
                logging.error(f"Yandex error get_yandex_profile: {response.text}")
                return YandexGetTokenResponse(
                    status="HTTP_ERROR",
                )

            data = response.json()

            return YandexGetProfileResponse(
                status="success",
                data=data,
            )

    except httpx.TimeoutException:
        return YandexGetTokenResponse(
            status='TIMEOUT',
        )

    except Exception as e:
        logging.error(f"Yandex error get_yandex_profile: {e}")
        return YandexGetProfileResponse(
            status="UNKNOWN_ERROR",
        )