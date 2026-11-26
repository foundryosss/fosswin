import tempfile
import unittest
from pathlib import Path

from fosswin.download import download
from fosswin.errors import ChecksumMismatch, DownloadError
from tests.helpers import LocalServer, sha256_bytes


class DownloadTest(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.dir = Path(self._tmp.name)
        self.payload = b"fosswin download test payload" * 1000
        (self.dir / "pkg.zip").write_bytes(self.payload)
        self.expected = sha256_bytes(self.payload)

    def tearDown(self):
        self._tmp.cleanup()

    def test_http_download_and_verify(self):
        with LocalServer(self.dir) as base:
            dest = self.dir / "out" / "pkg.zip"
            download(f"{base}/pkg.zip", dest, expected_sha256=self.expected, show_progress=False)
            self.assertEqual(dest.read_bytes(), self.payload)

    def test_http_wrong_hash_rejected(self):
        with LocalServer(self.dir) as base:
            dest = self.dir / "out" / "pkg.zip"
            with self.assertRaises(ChecksumMismatch):
                download(f"{base}/pkg.zip", dest, expected_sha256="0" * 64, show_progress=False)
            self.assertFalse(dest.exists())
            self.assertFalse(Path(str(dest) + ".part").exists())

    def test_http_404_raises_download_error(self):
        with LocalServer(self.dir) as base:
            with self.assertRaises(DownloadError):
                download(f"{base}/missing.zip", self.dir / "x.zip", show_progress=False)

    def test_file_url(self):
        dest = self.dir / "out" / "pkg.zip"
        download(f"file://{self.dir / 'pkg.zip'}", dest, expected_sha256=self.expected,
                 show_progress=False)
        self.assertEqual(dest.read_bytes(), self.payload)

    def test_plain_path(self):
        dest = self.dir / "out" / "pkg.zip"
        download(str(self.dir / "pkg.zip"), dest, show_progress=False)
        self.assertEqual(dest.read_bytes(), self.payload)

    def test_unverified_allowed_when_no_hash(self):
        with LocalServer(self.dir) as base:
            dest = self.dir / "out" / "pkg.zip"
            download(f"{base}/pkg.zip", dest, expected_sha256=None, show_progress=False)
            self.assertTrue(dest.exists())


if __name__ == "__main__":
    unittest.main()
