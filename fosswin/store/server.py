"""Local web UI ("fosswin store") for fosswin.

Serves a Microsoft Store-style single-page app and a small JSON API on
loopback only. Installs go through the exact same verified pipeline as the
CLI (resolve -> download -> SHA-256 verify -> install). Nothing is exposed
to the network: the server refuses non-loopback hosts unless explicitly
allowed.
"""

from __future__ import annotations

import contextlib
import json
import threading
import uuid
import webbrowser
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, urlparse

from .. import core, manifest as manifest_mod
from ..errors import FosswinError

STATIC_DIR = Path(__file__).resolve().parent / "static"

CONTENT_TYPES = {
    ".html": "text/html; charset=utf-8",
    ".css": "text/css; charset=utf-8",
    ".js": "text/javascript; charset=utf-8",
    ".svg": "image/svg+xml",
    ".png": "image/png",
    ".json": "application/json; charset=utf-8",
}

LOOPBACK = {"127.0.0.1", "localhost", "::1", "0:0:0:0:0:0:0:1"}


class Job:
    def __init__(self, kind: str, pid: str):
        self.id = uuid.uuid4().hex[:12]
        self.kind = kind
        self.pid = pid
        self.status = "running"
        self.ok = False
        self.log: list = []

    def line(self, text: str) -> None:
        for part in text.splitlines():
            if part.strip():
                self.log.append(part)


class _LogWriter:
    def __init__(self, job: Job):
        self.job = job

    def write(self, text: str) -> None:
        self.job.line(text)

    def flush(self) -> None:
        pass


class StoreState:
    def __init__(self, opts: core.Options):
        self.opts = opts
        self.jobs: dict = {}
        self.lock = threading.Lock()

    def entries(self) -> dict:
        return core.load_entries(self.opts)

    def package_view(self, e) -> dict:
        src = e.source
        repo = src.get("repo", "")
        owner = repo.split("/")[0] if repo else ""
        icon = f"https://github.com/{owner}.png?size=128" if repo else None
        og = f"https://opengraph.githubassets.com/1/{repo}" if repo else None
        pinned = any(spec.sha256 for spec in e.assets.values()) or bool(src.get("sha256"))
        release_file = bool(src.get("checksum_asset") or src.get("sha256_url"))
        record = manifest_mod.get(manifest_mod.load(), e.id)
        return {
            "id": e.id,
            "name": e.name,
            "summary": e.summary,
            "replaces": e.replaces,
            "category": e.category,
            "license": e.license,
            "homepage": e.homepage,
            "notes": e.notes,
            "repo": repo,
            "tag": src.get("tag"),
            "install_type": e.install_type(),
            "icon": icon,
            "og": og,
            "checksum": "pinned sha256" if pinned else ("release checksum file" if release_file else "none"),
            "installed": record is not None,
            "installed_tag": record.get("tag") if record else None,
        }

    def start_install(self, pid: str) -> Job:
        job = Job("install", pid)
        with self.lock:
            self.jobs[job.id] = job

        def target():
            writer = _LogWriter(job)
            try:
                entry = self.entries().get(pid)
                if entry is None:
                    raise FosswinError(f"unknown package {pid!r}")
                with contextlib.redirect_stdout(writer), contextlib.redirect_stderr(writer):
                    record = core.install_one(entry, self.opts)
                if record and not self.opts.dry_run:
                    m = manifest_mod.load()
                    manifest_mod.save(manifest_mod.add(m, pid, record))
                job.ok = bool(record)
            except Exception as exc:
                job.line(f"error: {exc}")
                job.ok = False
            finally:
                job.status = "done"

        threading.Thread(target=target, daemon=True).start()
        return job

    def start_uninstall(self, pid: str) -> Job:
        job = Job("uninstall", pid)
        with self.lock:
            self.jobs[job.id] = job

        def target():
            writer = _LogWriter(job)
            try:
                entries = self.entries()
                m = manifest_mod.load()
                record = manifest_mod.get(m, pid)
                if record is None:
                    raise FosswinError(f"{pid} is not installed")
                entry = entries.get(pid)
                from .. import installer
                with contextlib.redirect_stdout(writer), contextlib.redirect_stderr(writer):
                    if entry is not None:
                        installer.uninstall(entry, record, self.opts)
                    else:
                        installer.uninstall_by_record(record, self.opts)
                manifest_mod.save(manifest_mod.remove(m, pid))
                job.ok = True
                job.line(f"OK {record.get('name', pid)} uninstalled.")
            except Exception as exc:
                job.line(f"error: {exc}")
                job.ok = False
            finally:
                job.status = "done"

        threading.Thread(target=target, daemon=True).start()
        return job


def make_handler(state: StoreState):
    class Handler(BaseHTTPRequestHandler):
        server_version = "fosswin-store/1.0"

        def log_message(self, *args):
            pass

        def _send_json(self, obj, code=200):
            body = json.dumps(obj).encode("utf-8")
            self.send_response(code)
            self.send_header("Content-Type", "application/json; charset=utf-8")
            self.send_header("Content-Length", str(len(body)))
            self.send_header("Cache-Control", "no-store")
            self.end_headers()
            self.wfile.write(body)

        def _send_file(self, path: Path):
            if not path.is_file():
                self._send_json({"error": "not found"}, 404)
                return
            body = path.read_bytes()
            self.send_response(200)
            self.send_header("Content-Type", CONTENT_TYPES.get(path.suffix, "application/octet-stream"))
            self.send_header("Content-Length", str(len(body)))
            self.end_headers()
            self.wfile.write(body)

        def _read_json(self):
            length = int(self.headers.get("Content-Length") or 0)
            raw = self.rfile.read(length) if length else b""
            if not raw:
                return {}
            try:
                return json.loads(raw.decode("utf-8"))
            except json.JSONDecodeError:
                raise FosswinError("request body is not valid JSON")

        def do_GET(self):
            url = urlparse(self.path)
            path = url.path
            if path == "/" or path == "/index.html":
                self._send_file(STATIC_DIR / "index.html")
                return
            if path.startswith("/static/"):
                name = path[len("/static/"):]
                if "/" in name or ".." in name:
                    self._send_json({"error": "bad path"}, 400)
                    return
                self._send_file(STATIC_DIR / name)
                return
            if path == "/api/health":
                self._send_json({"ok": True, "app": "fosswin store"})
                return
            if path == "/api/packages":
                entries = state.entries()
                q = parse_qs(url.query).get("q", [""])[0].lower()
                pkgs = [state.package_view(e) for e in entries.values()]
                if q:
                    pkgs = [p for p in pkgs if q in p["id"] or q in p["name"].lower()
                            or q in p["summary"].lower()
                            or any(q in r.lower() for r in p["replaces"])]
                pkgs.sort(key=lambda p: (p["category"], p["id"]))
                cats = sorted({p["category"] for p in pkgs})
                self._send_json({"packages": pkgs, "categories": cats})
                return
            if path.startswith("/api/package/"):
                pid = path[len("/api/package/"):]
                e = state.entries().get(pid)
                if e is None:
                    self._send_json({"error": f"unknown package {pid!r}"}, 404)
                    return
                self._send_json(state.package_view(e))
                return
            if path == "/api/installed":
                m = manifest_mod.load()
                self._send_json({"packages": m.get("packages", {})})
                return
            if path.startswith("/api/jobs/"):
                jid = path[len("/api/jobs/"):]
                with state.lock:
                    job = state.jobs.get(jid)
                if job is None:
                    self._send_json({"error": "unknown job"}, 404)
                    return
                self._send_json({"id": job.id, "kind": job.kind, "pid": job.pid,
                                 "status": job.status, "ok": job.ok, "log": job.log})
                return
            self._send_json({"error": "not found"}, 404)

        def do_POST(self):
            url = urlparse(self.path)
            try:
                body = self._read_json()
            except FosswinError as exc:
                self._send_json({"error": str(exc)}, 400)
                return
            if url.path == "/api/install":
                pid = body.get("id")
                if not pid:
                    self._send_json({"error": "missing 'id'"}, 400)
                    return
                job = state.start_install(str(pid))
                self._send_json({"job": job.id}, 202)
                return
            if url.path == "/api/uninstall":
                pid = body.get("id")
                if not pid:
                    self._send_json({"error": "missing 'id'"}, 400)
                    return
                job = state.start_uninstall(str(pid))
                self._send_json({"job": job.id}, 202)
                return
            self._send_json({"error": "not found"}, 404)

    return Handler


def make_server(host: str, port: int, opts: core.Options) -> ThreadingHTTPServer:
    return ThreadingHTTPServer((host, port), make_handler(StoreState(opts)))


def serve(host: str = "127.0.0.1", port: int = 8734, opts: core.Options | None = None,
          open_browser: bool = True, allow_public: bool = False) -> str:
    if host not in LOOPBACK and not allow_public:
        raise FosswinError(
            f"refusing to bind non-loopback host {host!r}; pass --allow-public to override")
    opts = opts or core.Options()
    server = make_server(host, port, opts)
    actual_host, actual_port = server.server_address[:2]
    url = f"http://{actual_host}:{actual_port}/"
    print(f"fosswin store running at {url} (loopback only)")
    print("Press Ctrl+C to stop.")
    if open_browser:
        webbrowser.open(url)
    try:
        server.serve_forever()
    except KeyboardInterrupt:
        pass
    finally:
        server.server_close()
    return url
