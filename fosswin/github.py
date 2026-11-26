"""Resolution of official release assets from GitHub.

Catalog entries of type ``github-release`` name a repository, an optional
pinned tag (``null`` = latest release), a per-arch asset name regex, and an
optional checksum asset (name or regex, ``{asset}`` is replaced with the
chosen asset name). Checksums published by the project itself are preferred
over pinned hashes; pinned hashes are used when the project publishes none.
"""

from __future__ import annotations

import json
import os
import re
import urllib.error
import urllib.request
from dataclasses import dataclass
from typing import Optional

from .errors import ResolutionError

API = "https://api.github.com"
UA = "fosswin/1.0 (+https://github.com/fosswin/fosswin)"


@dataclass
class ResolvedAsset:
    asset_name: str
    download_url: str
    size: int
    tag: str
    repo: str
    pinned_sha256: Optional[str] = None
    checksum_url: Optional[str] = None


def _api_get(url: str, accept: str = "application/vnd.github+json", token: str | None = "__unset__") -> object:
    if token == "__unset__":
        token = os.environ.get("GITHUB_TOKEN")
    headers = {"User-Agent": UA, "Accept": accept}
    if token:
        headers["Authorization"] = f"Bearer {token}"
    req = urllib.request.Request(url, headers=headers)
    try:
        with urllib.request.urlopen(req, timeout=30) as resp:
            return json.load(resp)
    except urllib.error.HTTPError as exc:
        if exc.code == 401 and token:
            return _api_get(url, accept, token=None)
        if exc.code == 404:
            raise ResolutionError(f"not found on GitHub: {url}") from exc
        if exc.code in (403, 429):
            remaining = exc.headers.get("X-RateLimit-Remaining") if exc.headers else None
            reset = exc.headers.get("X-RateLimit-Reset") if exc.headers else None
            if remaining == "0":
                raise ResolutionError(
                    f"GitHub API rate limit exceeded for {url} (resets at unix {reset}); "
                    f"set a valid GITHUB_TOKEN to raise the limit") from exc
            hint = " (invalid GITHUB_TOKEN? unset it or replace it with a valid one)" if token else ""
            raise ResolutionError(f"GitHub API error {exc.code} for {url}{hint}") from exc
        raise ResolutionError(f"GitHub API error {exc.code} for {url}") from exc
    except urllib.error.URLError as exc:
        raise ResolutionError(f"cannot reach GitHub API: {exc.reason}") from exc


def get_release(repo: str, tag: Optional[str]) -> dict:
    if tag:
        return _api_get(f"{API}/repos/{repo}/releases/tags/{tag}")
    return _api_get(f"{API}/repos/{repo}/releases/latest")


def _find_asset(assets: list, pattern: str) -> Optional[dict]:
    rx = re.compile(pattern, re.IGNORECASE)
    matches = [a for a in assets if rx.search(a.get("name", ""))]
    if not matches:
        return None
    return sorted(matches, key=lambda a: a["name"])[0]


def resolve(entry, arch: str = "x64") -> ResolvedAsset:
    """Resolve a catalog entry to a concrete downloadable release asset."""
    src = entry.source
    if src["type"] == "url":
        url = src["url"]
        if "{arch}" in url:
            url = url.replace("{arch}", arch)
        return ResolvedAsset(
            asset_name=url.rsplit("/", 1)[-1],
            download_url=url,
            size=0,
            tag=src.get("tag") or "",
            repo="",
            pinned_sha256=src.get("sha256"),
            checksum_url=src.get("sha256_url"),
        )
    repo = src["repo"]
    release = get_release(repo, src.get("tag"))
    tag = release.get("tag_name", "")
    assets = release.get("assets", [])
    spec = entry.asset_spec(arch)
    asset = _find_asset(assets, spec.pattern)
    if asset is None:
        available = ", ".join(a.get("name", "?") for a in assets[:10]) or "(none)"
        raise ResolutionError(
            f"no asset matching /{spec.pattern}/ in {repo}@{tag}. Available: {available}")
    name = asset["name"]
    checksum_url = None
    pattern = src.get("checksum_asset")
    if pattern:
        pattern = pattern.replace("{asset}", re.escape(name))
        sums = _find_asset(assets, pattern) or _find_asset(assets, re.escape(pattern))
        if sums is not None:
            checksum_url = sums["browser_download_url"]
    return ResolvedAsset(
        asset_name=name,
        download_url=asset["browser_download_url"],
        size=asset.get("size", 0),
        tag=tag,
        repo=repo,
        pinned_sha256=spec.sha256,
        checksum_url=checksum_url,
    )

