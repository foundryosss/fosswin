"""Installing and uninstalling resolved packages.

Install types:
  msi     - run msiexec /i <file> /qn (Windows only)
  exe     - run the installer with its silent args (Windows only)
  zip     - extract into <data>/apps/<id>, optionally add to the user PATH
  binary  - copy a single-file executable into <data>/bin and add it to PATH
  msix    - Add-AppxPackage (Windows only)

Every download is verified against a SHA-256 before anything is executed:
either a pinned hash from the catalog, or a checksum file published in the
same GitHub release. Installs without any checksum are refused unless
--allow-unverified is given.
"""

from __future__ import annotations

import shutil
import subprocess
import sys
import tempfile
import urllib.request
import zipfile
from pathlib import Path

from . import paths
from .checksum import parse_checksum_text, sha256_file
from .errors import (ChecksumMismatch, InstallError, UnsupportedPlatform,
                     VerificationUnavailable)
from .github import ResolvedAsset

WINDOWS = sys.platform == "win32"


def _fetch_text(url: str) -> str:
    req = urllib.request.Request(url, headers={"User-Agent": "fosswin/1.0"})
    with urllib.request.urlopen(req, timeout=30) as resp:
        return resp.read().decode("utf-8", errors="replace")


def expected_sha256(resolved: ResolvedAsset, allow_unverified: bool = False) -> str | None:
    """Determine the expected SHA-256 for a resolved asset."""
    if resolved.pinned_sha256:
        return resolved.pinned_sha256
    if resolved.checksum_url:
        text = _fetch_text(resolved.checksum_url)
        found = parse_checksum_text(text, resolved.asset_name)
        if found:
            return found
    if allow_unverified:
        return None
    raise VerificationUnavailable(
        f"no SHA-256 available for {resolved.asset_name}; use --allow-unverified to skip verification")


def verify_file(path: Path, resolved: ResolvedAsset, allow_unverified: bool = False) -> str:
    expected = expected_sha256(resolved, allow_unverified)
    actual = sha256_file(path)
    if expected is not None and actual != expected:
        raise ChecksumMismatch(
            f"SHA-256 mismatch for {path.name}: expected {expected}, got {actual}")
    return actual


def _run(cmd: list, dry_run: bool, cwd: Path | None = None) -> None:
    printable = " ".join(f'"{c}"' if " " in c else c for c in cmd)
    if dry_run:
        print(f"  [dry-run] would run: {printable}")
        return
    if not WINDOWS and cmd[0].lower() not in ("powershell", "pwsh"):
        raise UnsupportedPlatform(
            f"cannot execute {cmd[0]!r} on {sys.platform}; use --dry-run to preview")
    proc = subprocess.run(cmd, cwd=cwd, capture_output=True, text=True)
    if proc.returncode != 0:
        tail = (proc.stdout + proc.stderr).strip().splitlines()[-5:]
        raise InstallError(f"command failed ({proc.returncode}): {printable}\n" + "\n".join(tail))


def _user_path_get() -> str:
    if not WINDOWS:
        return ""
    import winreg
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment") as key:
        try:
            value, _ = winreg.QueryValueEx(key, "Path")
        except FileNotFoundError:
            value = ""
    return value or ""


def _user_path_set(value: str) -> bool:
    if not WINDOWS:
        return False
    import winreg
    with winreg.OpenKey(winreg.HKEY_CURRENT_USER, "Environment", 0, winreg.KEY_SET_VALUE) as key:
        winreg.SetValueEx(key, "Path", 0, winreg.REG_EXPAND_SZ, value)
    return True


def add_to_user_path(directory: Path) -> bool:
    current = _user_path_get()
    parts = [p for p in current.split(";") if p]
    target = str(directory)
    if target.lower() in (p.lower() for p in parts):
        return True
    parts.append(target)
    return _user_path_set(";".join(parts))


def remove_from_user_path(directory: Path) -> bool:
    current = _user_path_get()
    target = str(directory).lower()
    parts = [p for p in current.split(";") if p and p.lower() != target]
    return _user_path_set(";".join(parts))


def _find_uninstall_string(display_name: str) -> str | None:
    if not WINDOWS:
        return None
    import winreg
    roots = [
        (winreg.HKEY_CURRENT_USER, r"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        (winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"),
        (winreg.HKEY_LOCAL_MACHINE, r"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"),
    ]
    needle = display_name.lower()
    for root, sub in roots:
        try:
            with winreg.OpenKey(root, sub) as key:
                for i in range(winreg.QueryInfoKey(key)[0]):
                    try:
                        subkey = winreg.EnumKey(key, i)
                        with winreg.OpenKey(key, subkey) as app:
                            name, _ = winreg.QueryValueEx(app, "DisplayName")
                            if needle in str(name).lower():
                                try:
                                    return winreg.QueryValueEx(app, "UninstallString")[0]
                                except FileNotFoundError:
                                    pass
                    except OSError:
                        continue
        except OSError:
            continue
    return None


def install(entry, resolved: ResolvedAsset, downloaded: Path, opts) -> dict:
    """Install a downloaded+verified file according to the entry. Returns a manifest record."""
    itype = entry.install_type()
    silent = entry.silent_args()
    paths.ensure_dirs()
    record = {
        "name": entry.name,
        "type": itype,
        "repo": resolved.repo,
        "tag": resolved.tag,
        "asset": resolved.asset_name,
        "sha256": sha256_file(downloaded),
        "source_file": str(downloaded),
    }
    if itype == "msi":
        cmd = ["msiexec", "/i", str(downloaded), "/qn"]
        if silent:
            cmd += silent.split()
        _run(cmd, opts.dry_run)
    elif itype == "exe":
        cmd = [str(downloaded)]
        if silent:
            cmd += silent.split()
        _run(cmd, opts.dry_run)
    elif itype == "zip":
        dest = paths.apps_dir() / entry.id
        if opts.dry_run:
            print(f"  [dry-run] would extract {downloaded.name} to {dest}")
        else:
            if dest.exists():
                shutil.rmtree(dest)
            dest.mkdir(parents=True, exist_ok=True)
            with zipfile.ZipFile(downloaded) as zf:
                zf.extractall(dest)
        record["path"] = str(dest)
        sub = entry.install.get("add_to_path")
        if sub:
            target = dest / sub if sub is not True else dest
            record["path_entry"] = str(target)
            if not opts.dry_run and add_to_user_path(target):
                print(f"  added to user PATH: {target}")
    elif itype == "binary":
        dest = paths.bin_dir() / resolved.asset_name
        if not opts.dry_run:
            shutil.copyfile(downloaded, dest)
            dest.chmod(0o755)
        record["path"] = str(dest)
        record["path_entry"] = str(paths.bin_dir())
        if not opts.dry_run and add_to_user_path(paths.bin_dir()):
            print(f"  added to user PATH: {paths.bin_dir()}")
    elif itype == "msix":
        _run(["powershell", "-NoProfile", "-Command",
              f"Add-AppxPackage -Path '{downloaded}'"], opts.dry_run)
    else:
        raise InstallError(f"unknown install type {itype!r}")
    return record


def uninstall_by_record(record: dict, opts) -> None:
    """Uninstall using only the manifest record (catalog entry no longer available)."""
    class _Stub:
        id = record.get("id", "unknown")
        name = record.get("name", "unknown")
        install = {"type": record.get("type", "exe"), "silent_args": record.get("silent_args", "")}
    uninstall(_Stub(), record, opts)


def uninstall(entry, record: dict, opts) -> None:
    itype = record.get("type", "exe")
    if itype == "msi":
        msi = Path(record.get("source_file", ""))
        if opts.dry_run:
            print(f"  [dry-run] would run: msiexec /x {msi} /qn")
            return
        if msi.exists():
            _run(["msiexec", "/x", str(msi), "/qn"], dry_run=False)
            return
        cmd_str = _find_uninstall_string(record.get("name", entry.id))
        if cmd_str:
            _run([cmd_str], dry_run=False)
            return
        raise InstallError(f"cannot uninstall {entry.id}: cached MSI missing and no registry entry found")
    if itype == "exe":
        cmd_str = _find_uninstall_string(record.get("name", entry.id))
        if not cmd_str:
            raise InstallError(f"cannot uninstall {entry.id}: no registry uninstall entry found")
        args = record.get("uninstall_args") or entry.install.get("silent_args") or "/S"
        if opts.dry_run:
            print(f"  [dry-run] would run: {cmd_str} {args}")
            return
        _run([cmd_str] + args.split(), dry_run=False)
        return
    if itype == "zip":
        dest = Path(record.get("path", str(paths.apps_dir() / entry.id)))
        if opts.dry_run:
            print(f"  [dry-run] would remove {dest}")
        else:
            shutil.rmtree(dest, ignore_errors=True)
        entry_path = record.get("path_entry")
        if entry_path:
            remove_from_user_path(Path(entry_path))
        return
    if itype == "binary":
        dest = Path(record.get("path", ""))
        if opts.dry_run:
            print(f"  [dry-run] would remove {dest}")
        else:
            dest.unlink(missing_ok=True)
        return
    if itype == "msix":
        _run(["powershell", "-NoProfile", "-Command",
              f"Get-AppxPackage *{record.get('name', entry.id)}* | Remove-AppxPackage"], opts.dry_run)
        return
    raise InstallError(f"unknown install type {itype!r}")
