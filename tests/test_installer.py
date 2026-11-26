import tempfile
import unittest
from pathlib import Path
from unittest import mock

from fosswin import catalog, installer, paths
from fosswin.errors import (ChecksumMismatch, UnsupportedPlatform,
                            VerificationUnavailable)
from fosswin.github import ResolvedAsset
from fosswin.core import Options
from tests.helpers import TempHomeMixin, make_zip, sha256_bytes


def make_entry(install=None, source=None):
    data = {
        "id": "demo", "name": "Demo", "summary": "s", "replaces": ["Paid"],
        "category": "misc", "license": "MIT", "homepage": "https://example.com",
        "source": source or {"type": "github-release", "repo": "owner/demo", "tag": None,
                             "assets": {"any": {"pattern": "^demo\\.zip$"}}},
        "install": install or {"type": "zip"},
    }
    catalog.validate_entry(data, "test")
    return catalog.entry_from_data(data, None)


def resolved(name="demo.zip", url="https://example.test/demo.zip", sha=None, sums=None):
    return ResolvedAsset(asset_name=name, download_url=url, size=1, tag="v1",
                         repo="owner/demo", pinned_sha256=sha, checksum_url=sums)


class ExpectedShaTest(unittest.TestCase):
    def test_pinned_wins(self):
        r = resolved(sha="a" * 64, sums="https://x/SUMS")
        self.assertEqual(installer.expected_sha256(r), "a" * 64)

    def test_checksum_file(self):
        r = resolved(sums="https://x/SUMS")
        with mock.patch.object(installer, "_fetch_text",
                               return_value=f"{'b' * 64}  demo.zip\n"):
            self.assertEqual(installer.expected_sha256(r), "b" * 64)

    def test_no_checksum_refused_unless_allowed(self):
        r = resolved()
        with self.assertRaises(VerificationUnavailable):
            installer.expected_sha256(r)
        self.assertIsNone(installer.expected_sha256(r, allow_unverified=True))


class VerifyFileTest(TempHomeMixin, unittest.TestCase):
    def test_ok_and_mismatch(self):
        p = self.home / "f.bin"
        p.write_bytes(b"data")
        r = resolved(sha=sha256_bytes(b"data"))
        self.assertEqual(installer.verify_file(p, r), sha256_bytes(b"data"))
        r2 = resolved(sha="0" * 64)
        with self.assertRaises(ChecksumMismatch):
            installer.verify_file(p, r2)


class InstallFlowTest(TempHomeMixin, unittest.TestCase):
    def setUp(self):
        super().setUp()
        self.opts = Options(yes=True)
        self.zip_path = make_zip(self.home / "demo.zip",
                                 {"demo/tool.txt": "hello", "demo/bin/run.sh": "#!/bin/sh\n"})

    def test_zip_install_extracts_and_records(self):
        entry = make_entry(install={"type": "zip", "add_to_path": "demo/bin"})
        r = resolved(sha=sha256_bytes(self.zip_path.read_bytes()))
        rec = installer.install(entry, r, self.zip_path, self.opts)
        dest = paths.apps_dir() / "demo"
        self.assertEqual((dest / "demo" / "tool.txt").read_text(), "hello")
        self.assertEqual(rec["path"], str(dest))
        self.assertEqual(rec["type"], "zip")
        self.assertEqual(rec["sha256"], sha256_bytes(self.zip_path.read_bytes()))

    def test_zip_uninstall_removes_dir(self):
        entry = make_entry(install={"type": "zip"})
        r = resolved(sha=sha256_bytes(self.zip_path.read_bytes()))
        rec = installer.install(entry, r, self.zip_path, self.opts)
        self.assertTrue(Path(rec["path"]).exists())
        installer.uninstall(entry, rec, self.opts)
        self.assertFalse(Path(rec["path"]).exists())

    def test_binary_install_copies_to_bin(self):
        exe = self.home / "tool.exe"
        exe.write_bytes(b"MZ fake")
        entry = make_entry(install={"type": "binary"})
        r = resolved(name="tool.exe", sha=sha256_bytes(b"MZ fake"))
        rec = installer.install(entry, r, exe, self.opts)
        self.assertTrue((paths.bin_dir() / "tool.exe").exists())
        self.assertEqual(rec["path"], str(paths.bin_dir() / "tool.exe"))
        installer.uninstall(entry, rec, self.opts)
        self.assertFalse((paths.bin_dir() / "tool.exe").exists())

    def test_msi_on_non_windows_requires_dry_run(self):
        entry = make_entry(install={"type": "msi"})
        r = resolved(name="demo.msi", sha="a" * 64)
        with self.assertRaises(UnsupportedPlatform):
            installer.install(entry, r, self.zip_path, self.opts)
        rec = installer.install(entry, r, self.zip_path, Options(yes=True, dry_run=True))
        self.assertEqual(rec["type"], "msi")

    def test_uninstall_by_record(self):
        entry = make_entry(install={"type": "zip"})
        r = resolved(sha=sha256_bytes(self.zip_path.read_bytes()))
        rec = installer.install(entry, r, self.zip_path, self.opts)
        installer.uninstall_by_record(rec, self.opts)
        self.assertFalse(Path(rec["path"]).exists())


if __name__ == "__main__":
    unittest.main()
