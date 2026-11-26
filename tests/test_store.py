import json
import tempfile
import threading
import time
import unittest
import urllib.request
from pathlib import Path

from fosswin import core
from fosswin.store.server import make_server
from tests.helpers import TempHomeMixin, make_zip, sha256_bytes, write_catalog


def demo_entry(asset_path: Path):
    return {
        "id": "demozip", "name": "DemoZip", "summary": "store test package",
        "replaces": ["PaidTool"], "category": "misc", "license": "MIT",
        "homepage": "https://example.com",
        "source": {"type": "url", "url": f"file://{asset_path}",
                   "sha256": sha256_bytes(asset_path.read_bytes())},
        "install": {"type": "zip"},
    }


class StoreApiTest(TempHomeMixin, unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls._tmp = tempfile.mkdtemp()
        cls.asset = make_zip(Path(cls._tmp) / "demo.zip", {"pkg/readme.txt": "hi"})
        cls.catdir = write_catalog(Path(cls._tmp) / "cat", [demo_entry(cls.asset)])

    def setUp(self):
        super().setUp()
        opts = core.Options(yes=True, extra_catalogs=[self.catdir], quiet_progress=True)
        self.server = make_server("127.0.0.1", 0, opts)
        self.port = self.server.server_address[1]
        self.thread = threading.Thread(target=self.server.serve_forever, daemon=True)
        self.thread.start()
        self.base = f"http://127.0.0.1:{self.port}"

    def tearDown(self):
        self.server.shutdown()
        self.server.server_close()
        self.thread.join(timeout=5)
        super().tearDown()

    def get(self, path):
        with urllib.request.urlopen(self.base + path, timeout=10) as r:
            return r.status, r.headers.get("Content-Type"), r.read()

    def post(self, path, obj):
        req = urllib.request.Request(self.base + path, data=json.dumps(obj).encode(),
                                     headers={"Content-Type": "application/json"}, method="POST")
        with urllib.request.urlopen(req, timeout=10) as r:
            return r.status, json.load(r)

    def test_index_html(self):
        status, ctype, body = self.get("/")
        self.assertEqual(status, 200)
        self.assertIn("text/html", ctype)
        self.assertIn(b"fosswin", body)
        self.assertIn(b"/static/app.js", body)

    def test_static_assets(self):
        for name, ctype in [("style.css", "text/css"), ("app.js", "text/javascript")]:
            status, ct, body = self.get(f"/static/{name}")
            self.assertEqual(status, 200)
            self.assertIn(ctype, ct)
            self.assertGreater(len(body), 1000)

    def test_static_path_traversal_blocked(self):
        req = urllib.request.Request(self.base + "/static/../server.py")
        try:
            urllib.request.urlopen(req, timeout=10)
            code = 200
        except urllib.error.HTTPError as e:
            code = e.code
        self.assertIn(code, (400, 404))

    def test_health(self):
        status, _, body = self.get("/api/health")
        self.assertEqual(json.loads(body)["ok"], True)

    def test_packages_listing(self):
        status, _, body = self.get("/api/packages")
        data = json.loads(body)
        self.assertEqual(status, 200)
        ids = [p["id"] for p in data["packages"]]
        self.assertIn("demozip", ids)
        self.assertIn("7zip", ids)
        demo = next(p for p in data["packages"] if p["id"] == "demozip")
        self.assertEqual(demo["installed"], False)
        self.assertEqual(demo["checksum"], "pinned sha256")
        self.assertIn("misc", data["categories"])
        gh = next(p for p in data["packages"] if p["id"] == "yt-dlp")
        self.assertEqual(gh["icon"], "https://github.com/yt-dlp.png?size=128")
        self.assertEqual(gh["og"], "https://opengraph.githubassets.com/1/yt-dlp/yt-dlp")

    def test_search(self):
        _, _, body = self.get("/api/packages?q=paidtool")
        ids = [p["id"] for p in json.loads(body)["packages"]]
        self.assertEqual(ids, ["demozip"])

    def test_package_detail_and_404(self):
        status, _, body = self.get("/api/package/demozip")
        self.assertEqual(json.loads(body)["install_type"], "zip")
        req = urllib.request.Request(self.base + "/api/package/nope")
        try:
            urllib.request.urlopen(req, timeout=10)
            code = 200
        except urllib.error.HTTPError as e:
            code = e.code
        self.assertEqual(code, 404)

    def test_install_job_flow_and_uninstall(self):
        status, resp = self.post("/api/install", {"id": "demozip"})
        self.assertEqual(status, 202)
        job = resp["job"]
        for _ in range(100):
            _, _, body = self.get(f"/api/jobs/{job}")
            j = json.loads(body)
            if j["status"] == "done":
                break
            time.sleep(0.1)
        self.assertEqual(j["status"], "done")
        self.assertTrue(j["ok"], j["log"])
        self.assertTrue(any("checksum verified" in l for l in j["log"]))
        _, _, body = self.get("/api/installed")
        self.assertIn("demozip", json.loads(body)["packages"])
        _, _, body = self.get("/api/packages")
        demo = next(p for p in json.loads(body)["packages"] if p["id"] == "demozip")
        self.assertTrue(demo["installed"])
        status, resp = self.post("/api/uninstall", {"id": "demozip"})
        job = resp["job"]
        for _ in range(100):
            _, _, body = self.get(f"/api/jobs/{job}")
            j = json.loads(body)
            if j["status"] == "done":
                break
            time.sleep(0.1)
        self.assertTrue(j["ok"], j["log"])
        _, _, body = self.get("/api/installed")
        self.assertNotIn("demozip", json.loads(body)["packages"])

    def test_install_unknown_package_job_errors(self):
        _, resp = self.post("/api/install", {"id": "ghost"})
        job = resp["job"]
        for _ in range(100):
            _, _, body = self.get(f"/api/jobs/{job}")
            j = json.loads(body)
            if j["status"] == "done":
                break
            time.sleep(0.1)
        self.assertFalse(j["ok"])
        self.assertTrue(any("unknown package" in l for l in j["log"]))

    def test_post_bad_json(self):
        req = urllib.request.Request(self.base + "/api/install", data=b"{nope",
                                     headers={"Content-Type": "application/json"}, method="POST")
        try:
            urllib.request.urlopen(req, timeout=10)
            code = 200
        except urllib.error.HTTPError as e:
            code = e.code
        self.assertEqual(code, 400)

    def test_post_missing_id(self):
        try:
            self.post("/api/install", {})
            code = 200
        except urllib.error.HTTPError as e:
            code = e.code
        self.assertEqual(code, 400)

    def test_loopback_guard(self):
        from fosswin.store.server import serve
        from fosswin.errors import FosswinError
        with self.assertRaises(FosswinError):
            serve(host="0.0.0.0", port=0, opts=core.Options(), open_browser=False)


import urllib.error  # noqa: E402

if __name__ == "__main__":
    unittest.main()
