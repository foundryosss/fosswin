"""Downloading with streaming SHA-256 and atomic replace.

Supports https://, http://, file:// and plain local paths (the last two are
mainly used by the test-suite and by offline mirrors).
"""

from __future__ import annotations

import hashlib
import os
import shutil
import sys
import urllib.request
from pathlib import Path

from .checksum import normalize_expected
from .errors import ChecksumMismatch, DownloadError


def _progress(done: int, total: int, name: str) -> None:
    if total > 0:
        pct = done * 100 // total
        sys.stderr.write(f"\r  {name}: {pct:3d}% ({done // (1 << 20)}/{total // (1 << 20)} MiB)   ")
        sys.stderr.flush()
    elif done and done % (5 << 20) == 0:
        sys.stderr.write(f"\r  {name}: {done // (1 << 20)} MiB   ")
        sys.stderr.flush()


def download(url: str, dest: Path, expected_sha256: str | None = None,
             show_progress: bool = True) -> Path:
    dest = Path(dest)
    dest.parent.mkdir(parents=True, exist_ok=True)
    tmp = dest.with_suffix(dest.suffix + ".part")
    h = hashlib.sha256()
    try:
        if url.startswith("file://"):
            src = Path(url[7:])
            total = src.stat().st_size
            with open(src, "rb") as fin, open(tmp, "wb") as fout:
                while True:
                    chunk = fin.read(1 << 20)
                    if not chunk:
                        break
                    h.update(chunk)
                    fout.write(chunk)
                    if show_progress:
                        _progress(fout.tell(), total, dest.name)
        elif os.path.exists(url):
            shutil.copyfile(url, tmp)
            h.update(tmp.read_bytes())
            total = tmp.stat().st_size
        else:
            req = urllib.request.Request(url, headers={"User-Agent": "fosswin/1.0"})
            with urllib.request.urlopen(req, timeout=60) as resp:
                total = int(resp.headers.get("Content-Length") or 0)
                with open(tmp, "wb") as fout:
                    while True:
                        chunk = resp.read(1 << 20)
                        if not chunk:
                            break
                        h.update(chunk)
                        fout.write(chunk)
                        if show_progress:
                            _progress(fout.tell(), total, dest.name)
    except ChecksumMismatch:
        raise
    except Exception as exc:
        tmp.unlink(missing_ok=True)
        raise DownloadError(f"failed to download {url}: {exc}") from exc
    if show_progress:
        sys.stderr.write("\n")
    actual = h.hexdigest()
    if expected_sha256 is not None:
        expected = normalize_expected(expected_sha256)
        if actual != expected:
            tmp.unlink(missing_ok=True)
            raise ChecksumMismatch(
                f"SHA-256 mismatch for {dest.name}: expected {expected}, got {actual}")
    os.replace(tmp, dest)
    return dest
