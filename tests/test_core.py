import contextlib
import io
import json
import tempfile
import unittest
from pathlib import Path

from fosswin import core, manifest, paths
from tests.helpers import TempHomeMixin, make_zip, sha256_bytes, write_catalog


def demo_entry(asset_path: Path, itype="zip"):
    return {
        "id": "demozip", "name": "DemoZip", "summary": "test package",
        "replaces": ["PaidTool"], "category": "misc", "license": "MIT",
        "homepage": "https://example.com",
        "source": {"type": "url", "url": f"file://{asset_path}",
                   "sha256": sha256_bytes(asset_path.read_bytes())},
        "install": {"type": itype},
    }


class CoreFlowTest(TempHomeMixin, unittest.TestCase):
    def setUp(self):
        super().setUp()
        self.catdir = write_catalog(Path(tempfile.mkdtemp()) / "cat", [])
        self.opts = core.Options(yes=True, extra_catalogs=[self.catdir], quiet_progress=True)
        self.asset = make_zip(self.home / "demo.zip", {"pkg/readme.txt": "hi"})
        write_catalog(self.catdir, [demo_entry(self.asset)])

    def _run(self, fn, *args):
        buf = io.StringIO()
        with contextlib.redirect_stdout(buf), contextlib.redirect_stderr(buf):
            code = fn(*args, self.opts)
        return code, buf.getvalue()

    def test_install_list_uninstall_zip(self):
        code, out = self._run(core.cmd_install, ["demozip"])
        self.assertEqual(code, 0, out)
        self.assertIn("checksum verified", out)
        m = manifest.load()
        self.assertIn("demozip", m["packages"])
        self.assertTrue((paths.apps_dir() / "demozip" / "pkg" / "readme.txt").exists())
        code, out = self._run(core.cmd_installed)
        self.assertEqual(code, 0)
        self.assertIn("demozip", out)
        code, _ = self._run(core.cmd_uninstall, ["demozip"])
        self.assertEqual(code, 0)
        self.assertNotIn("demozip", manifest.load()["packages"])
        self.assertFalse((paths.apps_dir() / "demozip").exists())

    def test_install_unknown_id_fails(self):
        code, _ = self._run(core.cmd_install, ["does-not-exist"])
        self.assertEqual(code, 1)

    def test_search_and_info(self):
        code, out = self._run(core.cmd_search, "paidtool")
        self.assertEqual(code, 0)
        self.assertIn("demozip", out)
        code, out = self._run(core.cmd_info, "demozip")
        self.assertEqual(code, 0)
        self.assertIn("DemoZip", out)
        code, _ = self._run(core.cmd_info, "nope")
        self.assertEqual(code, 1)

    def test_dry_run_installs_nothing(self):
        opts = core.Options(yes=True, dry_run=True, extra_catalogs=[self.catdir],
                            quiet_progress=True)
        buf = io.StringIO()
        with contextlib.redirect_stdout(buf), contextlib.redirect_stderr(buf):
            code = core.cmd_install(["demozip"], opts)
        self.assertEqual(code, 0)
        self.assertIn("[dry-run]", buf.getvalue())
        self.assertEqual(manifest.load()["packages"], {})
        self.assertFalse((paths.apps_dir() / "demozip").exists())

    def test_update_noop_when_tag_same(self):
        code, _ = self._run(core.cmd_install, ["demozip"])
        self.assertEqual(code, 0)
        code, out = self._run(core.cmd_update, None)
        self.assertEqual(code, 0)
        self.assertIn("up to date", out)

    def test_checksum_mismatch_aborts_install(self):
        bad = demo_entry(self.asset)
        bad["source"]["sha256"] = "0" * 64
        write_catalog(self.catdir, [bad])
        code, out = self._run(core.cmd_install, ["demozip"])
        self.assertEqual(code, 1)
        self.assertEqual(manifest.load()["packages"], {})

    def test_doctor(self):
        code, out = self._run(core.cmd_doctor)
        self.assertEqual(code, 0)
        self.assertIn("catalog entries loaded", out)


if __name__ == "__main__":
    unittest.main()
