"""Filesystem locations used by fosswin.

On Windows everything lives under %LOCALAPPDATA%\\fosswin. On other
platforms (used mainly for development and testing) the XDG data home is
used. FOSSWIN_HOME overrides everything.
"""

from __future__ import annotations

import os
import sys
from pathlib import Path

APP_NAME = "fosswin"


def data_dir() -> Path:
    override = os.environ.get("FOSSWIN_HOME")
    if override:
        return Path(override).expanduser()
    if sys.platform == "win32":
        base = os.environ.get("LOCALAPPDATA") or str(Path.home() / "AppData" / "Local")
        return Path(base) / APP_NAME
    base = os.environ.get("XDG_DATA_HOME") or str(Path.home() / ".local" / "share")
    return Path(base) / APP_NAME


def cache_dir() -> Path:
    return data_dir() / "cache"


def apps_dir() -> Path:
    return data_dir() / "apps"


def bin_dir() -> Path:
    return data_dir() / "bin"


def manifest_path() -> Path:
    return data_dir() / "installed.json"


def default_catalog_dir() -> Path:
    packaged = Path(__file__).resolve().parent / "catalog"
    if packaged.is_dir():
        return packaged
    return Path(__file__).resolve().parent.parent / "catalog"


def ensure_dirs() -> None:
    for d in (data_dir(), cache_dir(), apps_dir(), bin_dir()):
        d.mkdir(parents=True, exist_ok=True)
