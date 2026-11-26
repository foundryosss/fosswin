import tempfile
import unittest
from pathlib import Path

from fosswin.checksum import normalize_expected, parse_checksum_text, sha256_file
from tests.helpers import sha256_bytes


class ParseTest(unittest.TestCase):
    HASH = "a" * 64

    def test_sha256sum_format(self):
        text = f"{self.HASH}  yt-dlp.exe\n{'b' * 64}  yt-dlp\n"
        self.assertEqual(parse_checksum_text(text, "yt-dlp.exe"), self.HASH)

    def test_star_format(self):
        text = f"SHA256 (yt-dlp.exe) = {self.HASH}\n"
        self.assertEqual(parse_checksum_text(text, "yt-dlp.exe"), self.HASH)

    def test_sha256_prefix(self):
        text = f"sha256:{self.HASH} yt-dlp.exe\n"
        self.assertEqual(parse_checksum_text(text, "yt-dlp.exe"), self.HASH)

    def test_audacity_table_format(self):
        text = ("Name                                                    Length         Hash\n"
                "----                                                    ------         ----\n"
                f"audacity-win-4.0.2-x86_64.msi                             123456789      {self.HASH}\n")
        self.assertEqual(parse_checksum_text(text, "audacity-win-4.0.2-x86_64.msi"), self.HASH)

    def test_missing_asset_returns_none(self):
        self.assertIsNone(parse_checksum_text(f"{self.HASH}  other.bin\n", "yt-dlp.exe"))

    def test_case_insensitive_hex(self):
        text = f"{'A' * 64}  yt-dlp.exe\n"
        self.assertEqual(parse_checksum_text(text, "yt-dlp.exe"), "a" * 64)


class FileHashTest(unittest.TestCase):
    def test_sha256_file(self):
        with tempfile.TemporaryDirectory() as d:
            p = Path(d) / "f.bin"
            p.write_bytes(b"hello fosswin")
            self.assertEqual(sha256_file(p), sha256_bytes(b"hello fosswin"))

    def test_normalize(self):
        self.assertEqual(normalize_expected("SHA256:ABCD"), "abcd")
        self.assertEqual(normalize_expected("  abcd  "), "abcd")


if __name__ == "__main__":
    unittest.main()
