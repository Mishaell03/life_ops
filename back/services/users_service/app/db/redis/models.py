# AUTHORIZATION
def tg_auth_device_key(device_id: str) -> str:
    return f"auth:tg:device:{device_id}"

def qr_auth_code_key(code: str) -> str:
    return f"auth:qr:code:{code}"

def qr_auth_device_key(device_id: str) -> str:
    return f"auth:qr:device:{device_id}"

def ya_auth_device_key(device_id: str) -> str:
    return f"auth:ya:device:{device_id}"

def ya_auth_state_key(state: str) -> str:
    return f"auth:ya:state:{state}"