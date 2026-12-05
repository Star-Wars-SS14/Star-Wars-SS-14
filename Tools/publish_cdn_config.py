import os
from urllib.parse import urlsplit


def get_cdn_url() -> str:
    value = os.environ.get("ROBUST_CDN_URL", "")
    try:
        if not value or any(c.isspace() or ord(c) < 32 for c in value) or "\\" in value:
            raise ValueError
        parts = urlsplit(value)
        if (parts.scheme.lower() != "https" or not parts.hostname or parts.username is not None
                or parts.password is not None or "?" in value or "#" in value):
            raise ValueError
        _ = parts.port
    except ValueError:
        raise SystemExit("ROBUST_CDN_URL must be a valid HTTPS base URL without credentials, query, or fragment") from None
    return value.rstrip("/") + "/"
