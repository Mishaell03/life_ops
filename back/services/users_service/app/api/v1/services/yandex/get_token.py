import httpx
import logging
from app.api.v1.services.schemas.yandex import YandexGetTokenResponse
from app.core.config import Settings


async def get_yandex_token(
        *,
        code: str,
        code_private: str,
) -> YandexGetTokenResponse:
    try:
        async with httpx.AsyncClient(timeout=20.0) as client:
            response = await client.post(
                Settings.yandex_token_url,
                data={
                    "grant_type": "authorization_code",
                    "code": code,
                    "client_id": Settings.yandex_client_id,
                    "client_secret": Settings.yandex_client_secret,
                    "code_verifier": code_private,
                },
                headers={
                    "Content-Type": "application/x-www-form-urlencoded",
                },
            )

        data = response.json()

        if response.is_error:
            yandex_error = data.get("error")
            yandex_description = data.get("error_description", "")

            if yandex_error == "invalid_grant":
                if "expired" in yandex_description.lower():
                    return YandexGetTokenResponse(
                        status="CODE_EXPIRED",
                    )

                return YandexGetTokenResponse(
                    status="INVALID_CODE",
                )

            return YandexGetTokenResponse(
                status="HTTP_ERROR",
            )

        access_token = data.get("access_token")

        if not access_token:
            return YandexGetTokenResponse(
                status="UNKNOWN_ERROR",
            )

        return YandexGetTokenResponse(
            status="success",
            access_token=access_token,
        )

    except httpx.TimeoutException:
        return YandexGetTokenResponse(
            status="TIMEOUT",
        )

    except Exception as e:
        logging.error(f"Yandex error get_yandex_token: {e}")

        return YandexGetTokenResponse(
            status="UNKNOWN_ERROR",
        )