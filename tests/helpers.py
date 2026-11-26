"""Shared helpers for the fosswin test-suite."""

from __future__ import annotations

import hashlib
import http.server
import json
import os
import shutil
import socketserver
import tempfile
import threading
import zipfile
from pathlib import Path


class TempHomeMixin:
    """Redirects FOSSWIN_HOME to a temp dir for the duration of a test."""

    def setUp(self):
        super().setUp()
        self._tmp = tempfile.mkdtemp(prefix="fosswin-test-")
        self._old_home = os.environ.get("FOSSWIN_HOME")
        os.environ["FOSSWIN_HOME"] = self._tmp
        self.home = Path(self._tmp)

    def tearDown(self):
        if self._old_home is None:
            os.environ.pop("FOSSWIN_HOME", None)
        else:
            os.environ["FOSSWIN_HOME"] = self._old_home
        shutil.rmtree(self._tmp, ignore_errors=True)
        super().tearDown()


def sha256_bytes(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def make_zip(path: Path, files: dict) -> Path:
    with zipfile.ZipFile(path, "w") as zf:
        for name, content in files.items():
            zf.writestr(name, content)
    return path


def write_catalog(dirpath: Path, entries: list) -> Path:
    dirpath.mkdir(parents=True, exist_ok=True)
    for e in entries:
        (dirpath / f"{e['id']}.json").write_text(json.dumps(e), encoding="utf-8")
    return dirpath


class LocalServer:
    """Tiny HTTP server serving one directory, for download tests."""

    def __init__(self, directory: Path):
        handler = lambda *a, **kw: http.server.SimpleHTTPRequestHandler(*a, directory=str(directory), **kw)
        self.httpd = socketserver.TCPServer(("127.0.0.1", 0), handler)
        self.port = self.httpd.server_address[1]
        self.thread = threading.Thread(target=self.httpd.serve_forever, daemon=True)

    def __enter__(self):
        self.thread.start()
        return f"http://127.0.0.1:{self.port}"

    def __exit__(self, *exc):
        self.httpd.shutdown()
        self.httpd.server_close()
        self.thread.join(timeout=5)
