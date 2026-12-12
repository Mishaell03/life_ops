from pathlib import Path


def ensure_proxy_isolation() -> None:
    """Reject wrong Compose networks before any Redis or Telegram operation."""
    failure = "Proxy network isolation is missing. Check BOT_USE_PROXY and Docker Compose networks."
    try:
        interfaces = [p.name for p in Path("/sys/class/net").iterdir() if p.name != "lo"]
        if len(interfaces) != 2:
            raise ValueError(failure)
        for line in Path("/proc/net/route").read_text().splitlines()[1:]:
            fields = line.split()
            if fields[0] != "lo" and fields[1] == "00000000" and int(fields[3], 16) & 1:
                raise ValueError(failure)
        for line in Path("/proc/net/ipv6_route").read_text().splitlines():
            fields = line.split()
            if fields[-1] != "lo" and fields[0] == "0" * 32 and fields[1] == "00":
                raise ValueError(failure)
        for interface in ("all", "default", *interfaces):
            if Path(f"/proc/sys/net/ipv6/conf/{interface}/disable_ipv6").read_text().strip() != "1":
                raise ValueError(failure)
        resolver = Path("/etc/resolv.conf").read_text().splitlines()
        nameservers = [line.split()[1] for line in resolver
                       if line.startswith("nameserver ")]
        if nameservers != ["127.0.0.11"]:
            raise ValueError(failure)
        # Docker does not forward host DNS on internal-only networks. Aiogram uses
        # remote DNS through SOCKS; do not depend on Docker's resolver comments.
    except (OSError, IndexError):
        raise ValueError(failure) from None


async def wait_for_socks(proxy_host: str = "xray", proxy_port: int = 10808) -> None:
    """Verify the local SOCKS5 listener; never connect directly to Telegram."""
    import asyncio

    writer = None
    try:
        reader, writer = await asyncio.wait_for(asyncio.open_connection(proxy_host, proxy_port), timeout=5)
        writer.write(b"\x05\x01\x00")
        await writer.drain()
        response = await asyncio.wait_for(reader.readexactly(2), timeout=5)
        if response != b"\x05\x00":
            raise OSError("Xray SOCKS5 listener is not ready.")
    except (OSError, asyncio.IncompleteReadError, TimeoutError):
        raise OSError("Xray SOCKS5 listener is not ready.") from None
    finally:
        if writer is not None:
            writer.close()
            await writer.wait_closed()
