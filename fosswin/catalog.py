"""Loading and validation of the package catalog.

The catalog is a set of JSON files (one per package) shipped in the
``catalog/`` directory, plus any extra directories passed with
``--catalog``. Each file describes one open-source package, which paid
products it replaces, where its official Windows build lives (a GitHub
release by default), and how to install it.
"""

from __future__ import annotations

import json
import re
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any, Optional

from .errors import CatalogError

INSTALL_TYPES = {"msi", "exe", "zip", "binary", "msix"}
SOURCE_TYPES = {"github-release", "url"}
ARCH_KEYS = {"x64", "arm64", "x86", "any"}
ARCH_FALLBACK = ["x64", "any"]


@dataclass
class AssetSpec:
    arch: str
    pattern: str
    sha256: Optional[str] = None
    _rx: re.Pattern = field(init=False, repr=False)

    def __post_init__(self) -> None:
        try:
            self._rx = re.compile(self.pattern, re.IGNORECASE)
        except re.error as exc:
            raise CatalogError(f"invalid asset pattern {self.pattern!r}: {exc}") from exc

    def matches(self, name: str) -> bool:
        return self._rx.search(name) is not None


@dataclass
class Entry:
    id: str
    name: str
    summary: str
    replaces: list
    category: str
    license: str
    homepage: str
    source: dict
    install: dict
    notes: str = ""
    path: Optional[Path] = None
    assets: dict = field(default_factory=dict)

    def asset_spec(self, arch: str = "x64") -> AssetSpec:
        for key in [arch, *ARCH_FALLBACK]:
            if key in self.assets:
                return self.assets[key]
        if self.assets:
            return next(iter(self.assets.values()))
        raise CatalogError(f"entry {self.id!r} defines no assets")

    def install_type(self) -> str:
        return self.install.get("type", "exe")

    def silent_args(self) -> str:
        return self.install.get("silent_args", "")


def _require(cond: bool, msg: str, where: str) -> None:
    if not cond:
        raise CatalogError(f"{where}: {msg}")


def validate_entry(data: Any, where: str) -> None:
    _require(isinstance(data, dict), "entry must be a JSON object", where)
    for key in ("id", "name", "summary", "category", "license", "homepage", "source", "install"):
        _require(key in data, f"missing required key {key!r}", where)
    _require(isinstance(data["id"], str) and re.fullmatch(r"[a-z0-9][a-z0-9-]*", data["id"]),
             "id must be a lowercase slug", where)
    _require(isinstance(data["replaces"], list) and all(isinstance(r, str) for r in data["replaces"]),
             "replaces must be a list of strings", where)
    src = data["source"]
    _require(isinstance(src, dict) and src.get("type") in SOURCE_TYPES, "source.type must be one of "
             + ", ".join(sorted(SOURCE_TYPES)), where)
    if src["type"] == "github-release":
        _require(isinstance(src.get("repo"), str) and re.fullmatch(r"[\w.-]+/[\w.-]+", src["repo"]),
                 "source.repo must look like 'owner/name'", where)
        _require("assets" in src and isinstance(src["assets"], dict) and src["assets"],
                 "github-release source needs a non-empty 'assets' map of arch -> {pattern, sha256?}", where)
        for arch, spec in src["assets"].items():
            _require(arch in ARCH_KEYS, f"unknown arch key {arch!r}", where)
            _require(isinstance(spec, dict) and isinstance(spec.get("pattern"), str),
                     f"assets.{arch} needs a 'pattern'", where)
            if "sha256" in spec:
                _require(re.fullmatch(r"[0-9a-fA-F]{64}", str(spec["sha256"])),
                         f"assets.{arch}.sha256 must be 64 hex chars", where)
    else:
        _require(isinstance(src.get("url"), str) and src["url"].startswith(("http://", "https://", "file://")),
                 "url source needs a 'url'", where)
    inst = data["install"]
    _require(isinstance(inst, dict) and inst.get("type") in INSTALL_TYPES,
             "install.type must be one of " + ", ".join(sorted(INSTALL_TYPES)), where)


def entry_from_data(data: dict, path: Path) -> Entry:
    src = data["source"]
    assets = {}
    if src["type"] == "github-release":
        for arch, spec in src["assets"].items():
            assets[arch] = AssetSpec(arch=arch, pattern=spec["pattern"],
                                     sha256=spec.get("sha256"))
    return Entry(
        id=data["id"],
        name=data["name"],
        summary=data["summary"],
        replaces=list(data.get("replaces", [])),
        category=data["category"],
        license=data["license"],
        homepage=data["homepage"],
        source=src,
        install=data["install"],
        notes=data.get("notes", ""),
        path=path,
        assets=assets,
    )


def load_catalog(dirs: list) -> dict:
    """Load all entries from the given catalog directories (later dirs win)."""
    entries: dict = {}
    for d in dirs:
        d = Path(d)
        if not d.is_dir():
            raise CatalogError(f"catalog directory not found: {d}")
        for file in sorted(d.glob("*.json")):
            where = str(file)
            try:
                data = json.loads(file.read_text(encoding="utf-8"))
            except json.JSONDecodeError as exc:
                raise CatalogError(f"{where}: invalid JSON: {exc}") from exc
            validate_entry(data, where)
            entry = entry_from_data(data, file)
            entries[entry.id] = entry
    return entries
