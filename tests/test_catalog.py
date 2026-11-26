import json
import tempfile
import unittest
from pathlib import Path

from fosswin import catalog, paths
from fosswin.errors import CatalogError


class BundledCatalogTest(unittest.TestCase):
    def test_bundled_catalog_loads(self):
        entries = catalog.load_catalog([paths.default_catalog_dir()])
        self.assertGreaterEqual(len(entries), 14)
        for e in entries.values():
            self.assertTrue(e.assets or e.source["type"] == "url")
            self.assertIn(e.install_type(), catalog.INSTALL_TYPES)

    def test_every_entry_has_replaces_or_note(self):
        entries = catalog.load_catalog([paths.default_catalog_dir()])
        for e in entries.values():
            self.assertTrue(e.replaces, f"{e.id} should name what it replaces")

    def test_asset_spec_fallback(self):
        entries = catalog.load_catalog([paths.default_catalog_dir()])
        git = entries["git"]
        self.assertEqual(git.asset_spec("arm64").arch, "x64")
        self.assertEqual(git.asset_spec("x64").arch, "x64")
        ytdlp = entries["yt-dlp"]
        self.assertEqual(ytdlp.asset_spec("arm64").arch, "any")
        self.assertTrue(ytdlp.asset_spec("x64").matches("yt-dlp.exe"))
        self.assertFalse(ytdlp.asset_spec("x64").matches("yt-dlp_win.zip"))


class ValidationTest(unittest.TestCase):
    def _write(self, data):
        tmp = Path(tempfile.mkdtemp())
        (tmp / "bad.json").write_text(json.dumps(data), encoding="utf-8")
        return tmp

    def _base(self):
        return {
            "id": "demo", "name": "Demo", "summary": "s", "replaces": ["Paid"],
            "category": "misc", "license": "MIT", "homepage": "https://example.com",
            "source": {"type": "github-release", "repo": "a/b",
                       "assets": {"x64": {"pattern": "^demo\\.exe$"}}},
            "install": {"type": "exe"},
        }

    def test_valid_entry_loads(self):
        d = self._write(self._base())
        entries = catalog.load_catalog([d])
        self.assertIn("demo", entries)

    def test_missing_key_rejected(self):
        data = self._base()
        del data["license"]
        with self.assertRaises(CatalogError):
            catalog.load_catalog([self._write(data)])

    def test_bad_id_rejected(self):
        data = self._base()
        data["id"] = "Not A Slug!"
        with self.assertRaises(CatalogError):
            catalog.load_catalog([self._write(data)])

    def test_bad_sha256_rejected(self):
        data = self._base()
        data["source"]["assets"]["x64"]["sha256"] = "xyz"
        with self.assertRaises(CatalogError):
            catalog.load_catalog([self._write(data)])

    def test_bad_install_type_rejected(self):
        data = self._base()
        data["install"]["type"] = "dmg"
        with self.assertRaises(CatalogError):
            catalog.load_catalog([self._write(data)])

    def test_bad_regex_rejected(self):
        data = self._base()
        data["source"]["assets"]["x64"]["pattern"] = "([unclosed"
        with self.assertRaises(CatalogError):
            catalog.load_catalog([self._write(data)])

    def test_missing_dir_rejected(self):
        with self.assertRaises(CatalogError):
            catalog.load_catalog(["/nonexistent/dir"])

    def test_invalid_json_rejected(self):
        tmp = Path(tempfile.mkdtemp())
        (tmp / "x.json").write_text("{not json", encoding="utf-8")
        with self.assertRaises(CatalogError):
            catalog.load_catalog([tmp])

    def test_later_catalog_dir_wins(self):
        d1 = self._write(self._base())
        data2 = self._base()
        data2["summary"] = "overridden"
        d2 = Path(tempfile.mkdtemp())
        (d2 / "demo.json").write_text(json.dumps(data2), encoding="utf-8")
        entries = catalog.load_catalog([d1, d2])
        self.assertEqual(entries["demo"].summary, "overridden")


if __name__ == "__main__":
    unittest.main()
