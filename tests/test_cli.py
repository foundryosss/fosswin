import contextlib
import io
import tempfile
import unittest
from pathlib import Path

from fosswin import cli
from tests.helpers import TempHomeMixin, make_zip, sha256_bytes, write_catalog


class CliTest(TempHomeMixin, unittest.TestCase):
    def _run(self, argv):
        out, err = io.StringIO(), io.StringIO()
        with contextlib.redirect_stdout(out), contextlib.redirect_stderr(err):
            code = cli.main(argv)
        return code, out.getvalue(), err.getvalue()

    def test_list(self):
        code, out, _ = self._run(["list"])
        self.assertEqual(code, 0)
        self.assertIn("7zip", out)
        self.assertIn("replaces: WinRAR", out)

    def test_search_paid_product(self):
        code, out, _ = self._run(["search", "ccleaner"])
        self.assertEqual(code, 0)
        self.assertIn("bleachbit", out)

    def test_search_no_match(self):
        code, _, _ = self._run(["search", "zzzznothing"])
        self.assertEqual(code, 1)

    def test_info(self):
        code, out, _ = self._run(["info", "keepassxc"])
        self.assertEqual(code, 0)
        self.assertIn("KeePassXC", out)
        self.assertIn("github.com/keepassxreboot/keepassxc", out)

    def test_info_unknown(self):
        code, _, err = self._run(["info", "nope"])
        self.assertEqual(code, 1)
        self.assertIn("unknown package", err)

    def test_installed_empty(self):
        code, out, _ = self._run(["installed"])
        self.assertEqual(code, 0)
        self.assertIn("nothing installed", out)

    def test_doctor(self):
        code, out, _ = self._run(["doctor"])
        self.assertEqual(code, 0)
        self.assertIn("platform:", out)

    def test_version(self):
        with self.assertRaises(SystemExit) as cm:
            self._run(["--version"])
        self.assertEqual(cm.exception.code, 0)

    def test_end_to_end_install_via_cli(self):
        catdir = Path(tempfile.mkdtemp()) / "cat"
        asset = make_zip(self.home / "tool.zip", {"tool/app.txt": "x"})
        write_catalog(catdir, [{
            "id": "clidemo", "name": "CliDemo", "summary": "s", "replaces": ["Paid"],
            "category": "misc", "license": "MIT", "homepage": "https://example.com",
            "source": {"type": "url", "url": f"file://{asset}",
                       "sha256": sha256_bytes(asset.read_bytes())},
            "install": {"type": "zip"},
        }])
        code, out, _ = self._run(["--catalog", str(catdir), "-y", "--quiet-progress",
                                  "install", "clidemo"])
        self.assertEqual(code, 0, out)
        self.assertIn("OK CliDemo installed.", out)
        code, out, _ = self._run(["installed"])
        self.assertEqual(code, 0)
        self.assertIn("clidemo", out)
        code, out, _ = self._run(["uninstall", "clidemo"])
        self.assertEqual(code, 0)
        self.assertIn("uninstalled", out)


if __name__ == "__main__":
    unittest.main()
