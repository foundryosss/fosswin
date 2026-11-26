import unittest
from unittest import mock

from fosswin import catalog, github
from fosswin.errors import ResolutionError, VerificationUnavailable


def fake_release(tag="v1.2.3", assets=()):
    return {
        "tag_name": tag,
        "assets": [
            {"name": n, "browser_download_url": f"https://example.test/dl/{n}", "size": 1234}
            for n in assets
        ],
    }


def make_entry(**src_overrides):
    data = {
        "id": "demo", "name": "Demo", "summary": "s", "replaces": ["Paid"],
        "category": "misc", "license": "MIT", "homepage": "https://example.com",
        "source": {
            "type": "github-release", "repo": "owner/demo", "tag": None,
            "assets": {"x64": {"pattern": "^demo-x64\\.exe$"},
                       "arm64": {"pattern": "^demo-arm64\\.exe$"}},
            **src_overrides,
        },
        "install": {"type": "exe"},
    }
    catalog.validate_entry(data, "test")
    return catalog.entry_from_data(data, None)


class ResolveTest(unittest.TestCase):
    def test_selects_arch_asset_and_checksum(self):
        entry = make_entry(checksum_asset="SHA2-256SUMS")
        rel = fake_release(assets=["demo-x64.exe", "demo-arm64.exe", "SHA2-256SUMS"])
        with mock.patch.object(github, "get_release", return_value=rel) as gr:
            r = github.resolve(entry, "x64")
        gr.assert_called_once_with("owner/demo", None)
        self.assertEqual(r.asset_name, "demo-x64.exe")
        self.assertEqual(r.tag, "v1.2.3")
        self.assertEqual(r.checksum_url, "https://example.test/dl/SHA2-256SUMS")
        self.assertIsNone(r.pinned_sha256)

    def test_arm64_preferred_for_arm64(self):
        entry = make_entry()
        rel = fake_release(assets=["demo-x64.exe", "demo-arm64.exe"])
        with mock.patch.object(github, "get_release", return_value=rel):
            self.assertEqual(github.resolve(entry, "arm64").asset_name, "demo-arm64.exe")
            self.assertEqual(github.resolve(entry, "x64").asset_name, "demo-x64.exe")

    def test_pinned_tag_used(self):
        entry = make_entry(tag="v9.9.9")
        rel = fake_release(tag="v9.9.9", assets=["demo-x64.exe"])
        with mock.patch.object(github, "get_release", return_value=rel) as gr:
            github.resolve(entry, "x64")
        gr.assert_called_once_with("owner/demo", "v9.9.9")

    def test_pinned_sha256_carried(self):
        data = {
            "id": "demo", "name": "Demo", "summary": "s", "replaces": [],
            "category": "misc", "license": "MIT", "homepage": "https://example.com",
            "source": {"type": "github-release", "repo": "owner/demo", "tag": "v1",
                       "assets": {"x64": {"pattern": "^demo\\.exe$", "sha256": "a" * 64}}},
            "install": {"type": "exe"},
        }
        catalog.validate_entry(data, "test")
        entry = catalog.entry_from_data(data, None)
        rel = fake_release(assets=["demo.exe"])
        with mock.patch.object(github, "get_release", return_value=rel):
            r = github.resolve(entry, "x64")
        self.assertEqual(r.pinned_sha256, "a" * 64)
        self.assertIsNone(r.checksum_url)

    def test_checksum_asset_placeholder(self):
        entry = make_entry(checksum_asset="{asset}.sha256")
        rel = fake_release(assets=["demo-x64.exe", "demo-x64.exe.sha256"])
        with mock.patch.object(github, "get_release", return_value=rel):
            r = github.resolve(entry, "x64")
        self.assertEqual(r.checksum_url, "https://example.test/dl/demo-x64.exe.sha256")

    def test_no_asset_match_raises(self):
        entry = make_entry()
        rel = fake_release(assets=["demo-linux.tar.gz"])
        with mock.patch.object(github, "get_release", return_value=rel):
            with self.assertRaises(ResolutionError):
                github.resolve(entry, "x64")

    def test_no_checksum_resolves_but_marks_unverifiable(self):
        from fosswin import installer
        entry = make_entry()
        rel = fake_release(assets=["demo-x64.exe"])
        with mock.patch.object(github, "get_release", return_value=rel):
            r = github.resolve(entry, "x64")
        self.assertIsNone(r.pinned_sha256)
        self.assertIsNone(r.checksum_url)
        with self.assertRaises(VerificationUnavailable):
            installer.expected_sha256(r)
        self.assertIsNone(installer.expected_sha256(r, allow_unverified=True))

    def test_url_source(self):
        data = {
            "id": "demo", "name": "Demo", "summary": "s", "replaces": [],
            "category": "misc", "license": "MIT", "homepage": "https://example.com",
            "source": {"type": "url", "url": "https://example.test/dl/demo-{arch}.zip",
                       "sha256": "b" * 64},
            "install": {"type": "zip"},
        }
        catalog.validate_entry(data, "test")
        entry = catalog.entry_from_data(data, None)
        r = github.resolve(entry, "arm64")
        self.assertEqual(r.asset_name, "demo-arm64.zip")
        self.assertEqual(r.pinned_sha256, "b" * 64)


if __name__ == "__main__":
    unittest.main()
