import geoip2.database
from geoip2.errors import AddressNotFoundError
from typing import Optional
from app.core.config import settings


def get_geoip(ip: str) -> tuple[Optional[str], Optional[bool]]:

    try:
        with geoip2.database.Reader(settings.geoip_db_path) as reader:
            response = reader.country(ip)

            country_code = (
               response.country.iso_code
                if response.country
                else None
            )

            traits = response.traits

            is_proxy = any([
                traits.is_public_proxy,
                traits.is_satellite_provider,
                traits.is_tor_exit_node,
                traits.is_public_proxy,
                traits.is_hosting_provider,
            ])

            return country_code, is_proxy
    except AddressNotFoundError:
        return None, None

    except Exception as e:
        print(e)
        return None, None