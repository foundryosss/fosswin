"""Command orchestration shared by the CLI and the tests."""

from __future__ import annotations

import sys
from dataclasses import dataclass, field
from pathlib import Path

from . import catalog as catalog_mod
from . import installer, manifest as manifest_mod, paths
from .download import download
from .errors import FosswinError
from .github import resolve


@dataclass
class Options:
    yes: bool = False
    dry_run: bool = False
    allow_unverified: bool = False
    arch: str = "x64"
    extra_catalogs: list = field(default_factory=list)
    verbose: bool = False
    quiet_progress: bool = False


def load_entries(opts: Options) -> dict:
    dirs = [paths.default_catalog_dir(), *opts.extra_catalogs]
    return catalog_mod.load_catalog(dirs)


def _confirm(question: str, opts: Options) -> bool:
    if opts.yes or opts.dry_run:
        return True
    answer = input(f"{question} [y/N] ").strip().lower()
    return answer in ("y", "yes")


def install_one(entry, opts: Options) -> dict:
    resolved = resolve(entry, opts.arch)
    print(f"-> {entry.name} ({resolved.repo}@{resolved.tag})" if resolved.repo
          else f"-> {entry.name}")
    print(f"   asset: {resolved.asset_name}"
          + (f" ({resolved.size // (1 << 20)} MiB)" if resolved.size else ""))
    checksum_src = "pinned sha256" if resolved.pinned_sha256 else (
        f"release checksum file" if resolved.checksum_url else "NONE")
    print(f"   checksum source: {checksum_src}")
    if not _confirm(f"Install {entry.name}?", opts):
        print("   skipped.")
        return {}
    paths.ensure_dirs()
    dest = paths.cache_dir() / resolved.asset_name
    expected = installer.expected_sha256(resolved, opts.allow_unverified)
    if dest.exists() and expected is not None:
        from .checksum import sha256_file
        if sha256_file(dest) == expected:
            print(f"   using cached {dest.name} (checksum ok)")
            installer.verify_file(dest, resolved, opts.allow_unverified)
            return installer.install(entry, resolved, dest, opts)
    print(f"   downloading {resolved.download_url}")
    download(resolved.download_url, dest, expected_sha256=expected,
             show_progress=not opts.quiet_progress)
    installer.verify_file(dest, resolved, opts.allow_unverified)
    print("   checksum verified")
    record = installer.install(entry, resolved, dest, opts)
    record["id"] = entry.id
    return record


def cmd_install(ids: list, opts: Options) -> int:
    entries = load_entries(opts)
    manifest = manifest_mod.load()
    failures = []
    for pid in ids:
        entry = entries.get(pid)
        if entry is None:
            print(f"!! unknown package {pid!r} (see `fosswin list`)", file=sys.stderr)
            failures.append(pid)
            continue
        try:
            record = install_one(entry, opts)
            if record and not opts.dry_run:
                manifest = manifest_mod.add(manifest, pid, record)
                manifest_mod.save(manifest)
            if record:
                print(f"OK {entry.name} installed." + (" (dry-run, nothing changed)" if opts.dry_run else ""))
        except FosswinError as exc:
            print(f"!! {pid}: {exc}", file=sys.stderr)
            failures.append(pid)
    return 1 if failures else 0


def cmd_uninstall(ids: list, opts: Options) -> int:
    entries = load_entries(opts)
    manifest = manifest_mod.load()
    failures = []
    for pid in ids:
        record = manifest_mod.get(manifest, pid)
        if record is None:
            print(f"!! {pid} is not installed", file=sys.stderr)
            failures.append(pid)
            continue
        entry = entries.get(pid)
        try:
            if entry is not None:
                installer.uninstall(entry, record, opts)
            else:
                installer.uninstall_by_record(record, opts)
            manifest = manifest_mod.remove(manifest, pid)
            manifest_mod.save(manifest)
            print(f"OK {record.get('name', pid)} uninstalled.")
        except FosswinError as exc:
            print(f"!! {pid}: {exc}", file=sys.stderr)
            failures.append(pid)
    return 1 if failures else 0


def cmd_update(ids: list | None, opts: Options) -> int:
    entries = load_entries(opts)
    manifest = manifest_mod.load()
    installed = manifest.get("packages", {})
    targets = ids or sorted(installed)
    if not targets:
        print("nothing installed yet.")
        return 0
    failures = []
    for pid in targets:
        record = installed.get(pid)
        if record is None:
            print(f"!! {pid} is not installed", file=sys.stderr)
            failures.append(pid)
            continue
        entry = entries.get(pid)
        if entry is None:
            print(f"!! {pid} is no longer in the catalog; skipping", file=sys.stderr)
            continue
        try:
            resolved = resolve(entry, opts.arch)
            if resolved.tag == (record.get("tag") or ""):
                print(f"= {entry.name} already up to date ({resolved.tag or 'pinned'})")
                continue
            print(f"^ {entry.name}: {record.get('tag', '?')} -> {resolved.tag or '?'}")
            rec = install_one(entry, opts)
            if rec:
                manifest = manifest_mod.add(manifest, pid, rec)
                manifest_mod.save(manifest)
        except FosswinError as exc:
            print(f"!! {pid}: {exc}", file=sys.stderr)
            failures.append(pid)
    return 1 if failures else 0


def cmd_list(opts: Options) -> int:
    entries = load_entries(opts)
    for e in sorted(entries.values(), key=lambda e: e.category):
        replaces = ", ".join(e.replaces) if e.replaces else "-"
        print(f"{e.id:<14} {e.name:<22} [{e.category}] replaces: {replaces}")
    print(f"\n{len(entries)} packages. `fosswin info <id>` for details.")
    return 0


def cmd_search(query: str, opts: Options) -> int:
    entries = load_entries(opts)
    q = query.lower()
    hits = [e for e in entries.values()
            if q in e.id or q in e.name.lower() or q in e.summary.lower()
            or any(q in r.lower() for r in e.replaces)]
    if not hits:
        print(f"no packages matching {query!r}")
        return 1
    for e in sorted(hits, key=lambda e: e.id):
        replaces = ", ".join(e.replaces) if e.replaces else "-"
        print(f"{e.id:<14} {e.name:<22} replaces: {replaces}")
        print(f"               {e.summary}")
    return 0


def cmd_info(pid: str, opts: Options) -> int:
    entries = load_entries(opts)
    e = entries.get(pid)
    if e is None:
        print(f"unknown package {pid!r}", file=sys.stderr)
        return 1
    print(f"{e.name}  (id: {e.id})")
    print(f"  summary:   {e.summary}")
    print(f"  replaces:  {', '.join(e.replaces) if e.replaces else '-'}")
    print(f"  category:  {e.category}")
    print(f"  license:   {e.license}")
    print(f"  homepage:  {e.homepage}")
    src = e.source
    if src["type"] == "github-release":
        print(f"  source:    github.com/{src['repo']}"
              + (f" @ {src['tag']}" if src.get("tag") else " (latest release)"))
        for arch, spec in e.assets.items():
            print(f"    {arch:<6} asset /{spec.pattern}/" + (f"  sha256 pinned" if spec.sha256 else ""))
        if src.get("checksum_asset"):
            print(f"    checksum asset: {src['checksum_asset']}")
    else:
        print(f"  source:    {src['url']}")
    print(f"  install:   type={e.install_type()}"
          + (f" silent_args={e.silent_args()!r}" if e.silent_args() else ""))
    if e.notes:
        print(f"  notes:     {e.notes}")
    return 0


def cmd_installed(opts: Options) -> int:
    manifest = manifest_mod.load()
    pkgs = manifest.get("packages", {})
    if not pkgs:
        print("nothing installed.")
        return 0
    for pid in sorted(pkgs):
        r = pkgs[pid]
        print(f"{pid:<14} {r.get('name', ''):<22} {r.get('tag', '?'):<16} {r.get('type', '')}")
    return 0


def cmd_doctor(opts: Options) -> int:
    print(f"platform:  {sys.platform} ({sys.version.split()[0]})")
    print(f"data dir:  {paths.data_dir()}")
    print(f"cache dir: {paths.cache_dir()}")
    print(f"catalog:   {paths.default_catalog_dir()}"
          f" (+{len(opts.extra_catalogs)} extra)")
    try:
        entries = load_entries(opts)
        print(f"catalog entries loaded: {len(entries)}")
    except FosswinError as exc:
        print(f"catalog ERROR: {exc}")
        return 1
    return 0
