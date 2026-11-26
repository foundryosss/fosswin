import tempfile
import unittest
from pathlib import Path

from fosswin import manifest


class ManifestTest(unittest.TestCase):
    def test_roundtrip(self):
        with tempfile.TemporaryDirectory() as d:
            path = Path(d) / "installed.json"
            m = manifest.load(path)
            self.assertEqual(m["packages"], {})
            m = manifest.add(m, "7zip", {"name": "7-Zip", "tag": "26.06"})
            m = manifest.add(m, "yt-dlp", {"name": "yt-dlp", "tag": "2026.11.23"})
            manifest.save(m, path)
            m2 = manifest.load(path)
            self.assertEqual(set(m2["packages"]), {"7zip", "yt-dlp"})
            self.assertEqual(m2["packages"]["7zip"]["tag"], "26.06")
            self.assertIn("installed_at", m2["packages"]["7zip"])
            m2 = manifest.remove(m2, "7zip")
            manifest.save(m2, path)
            self.assertEqual(set(manifest.load(path)["packages"]), {"yt-dlp"})

    def test_missing_file_is_empty(self):
        with tempfile.TemporaryDirectory() as d:
            m = manifest.load(Path(d) / "nope.json")
            self.assertEqual(m, {"version": 1, "packages": {}})

    def test_corrupt_file_is_empty(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "installed.json"
            p.write_text("{broken", encoding="utf-8")
            self.assertEqual(manifest.load(p)["packages"], {})

    def test_get(self):
        m = manifest.add(manifest._empty(), "x", {"name": "X"})
        self.assertEqual(manifest.get(m, "x")["name"], "X")
        self.assertIsNone(manifest.get(m, "y"))


if __name__ == "__main__":
    unittest.main()
