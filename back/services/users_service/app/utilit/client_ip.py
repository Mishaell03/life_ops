from ipaddress import ip_address
from typing import Optional

from fastapi import Request

from app.core.config import settings

def is_trusted_proxy(ip: str) -> bool:
    parsed_ip = ip_address(ip)

    return any(
        parsed_ip in network
        for network in settings.trusted_proxies
    )


def get_client_ip(request: Request) -> Optional[str]:

    if request.client is None:
        return None

    proxy_ip = request.client.host

    # nginx и docker proxy
    if is_trusted_proxy(proxy_ip):

        forwarded_for = request.headers.get("x-forwarded-for")

        if forwarded_for:
            return forwarded_for.split(",")[0].strip()

        real_ip = request.headers.get("x-real-ip")

        if real_ip:
            return real_ip.strip()

    # direct socket ip
    return proxy_ip