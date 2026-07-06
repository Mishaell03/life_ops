def tg_auth_code_key(device_id: str) -> str:
    return f"auth:tg:device:{device_id}"

def qr_auth_key(qr_token: str) -> str:
    return f"auth:qr:{qr_token}"
