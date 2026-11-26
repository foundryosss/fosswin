"""Record of installed packages (installed.json in the data dir)."""

from __future__ import annotations

import json
import os
from datetime import datetime, timezone
from pathlib import Path

from . import paths


def _empty() -> dict:
    return {"version": 1, "packages": {}}


def load(path: Path | None = None) -> dict:
    path = Path(path) if path else paths.manifest_path()
    if not path.exists():
        return _empty()
    try:
        data = json.loads(path.read_text(encoding="utf-8"))
    except (json.JSONDecodeError, OSError):
        return _empty()
    if not isinstance(data, dict) or "packages" not in data:
        return _empty()
    return data


def save(data: dict, path: Path | None = None) -> None:
    path = Path(path) if path else paths.manifest_path()
    path.parent.mkdir(parents=True, exist_ok=True)
    tmp = path.with_suffix(".json.tmp")
    tmp.write_text(json.dumps(data, indent=2, sort_keys=True), encoding="utf-8")
    os.replace(tmp, path)


def add(manifest: dict, entry_id: str, record: dict) -> dict:
    record = dict(record)
    record["installed_at"] = datetime.now(timezone.utc).isoformat(timespec="seconds")
    manifest.setdefault("packages", {})[entry_id] = record
    return manifest


def remove(manifest: dict, entry_id: str) -> dict:
    manifest.setdefault("packages", {}).pop(entry_id, None)
    return manifest


def get(manifest: dict, entry_id: str) -> dict | None:
    return manifest.get("packages", {}).get(entry_id)
