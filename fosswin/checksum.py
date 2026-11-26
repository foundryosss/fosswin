"""SHA-256 helpers and parsing of common checksum file formats.

Supported formats (auto-detected per line):
  <hex>  <filename>            (sha256sum / SHA2-256SUMS / *.DIGEST / sha256.txt)
  <hex> *<filename>            (sha256sum --tag style)
  sha256:<hex> <filename>
  <Name> <Length> <Hash>       (Audacity CHECKSUMS.txt style table)
"""

from __future__ import annotations

import hashlib
import re
from pathlib import Path

HEX64 = re.compile(r"[0-9a-fA-F]{64}")


def sha256_file(path, chunk_size: int = 1 << 20) -> str:
    h = hashlib.sha256()
    with open(path, "rb") as fh:
        while True:
            chunk = fh.read(chunk_size)
            if not chunk:
                break
            h.update(chunk)
    return h.hexdigest()


def parse_checksum_text(text: str, asset_name: str) -> str | None:
    """Return the 64-hex SHA-256 recorded for asset_name, or None."""
    for line in text.splitlines():
        if asset_name not in line:
            continue
        m = HEX64.search(line)
        if m:
            return m.group(0).lower()
    return None


def normalize_expected(value: str) -> str:
    return value.strip().lower().removeprefix("sha256:")
