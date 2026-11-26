import io
import os
import unittest
import urllib.error
from email.message import Message
from unittest import mock

from fosswin import github
from fosswin.errors import ResolutionError


def http_error(code, headers=None):
    hdrs = Message()
    for k, v in (headers or {}).items():
        hdrs[k] = v
    return urllib.error.HTTPError("https://api.github.com/x", code, "err", hdrs, io.BytesIO(b"{}"))


class ApiGetTest(unittest.TestCase):
    def test_404_raises_not_found(self):
        with mock.patch.object(github.urllib.request, "urlopen", side_effect=http_error(404)):
            with self.assertRaises(ResolutionError) as cm:
                github._api_get("https://api.github.com/x", token=None)
        self.assertIn("not found", str(cm.exception))

    def test_401_with_token_retries_unauthenticated(self):
        calls = []

        def fake_urlopen(req, timeout=30):
            calls.append(req)
            if len(calls) == 1:
                assert req.headers.get("Authorization") == "Bearer bad"
                raise http_error(401)
            assert "Authorization" not in req.headers
            return io.BytesIO(b'{"ok": true}')

        with mock.patch.dict(os.environ, {"GITHUB_TOKEN": "bad"}), \
                mock.patch.object(github.urllib.request, "urlopen", side_effect=fake_urlopen):
            # urlopen must be used as a context manager; wrap BytesIO
            class Resp(io.BytesIO):
                def __enter__(self):
                    return self

                def __exit__(self, *a):
                    return False

            def fake_urlopen2(req, timeout=30):
                calls.append(req)
                if len(calls) == 1:
                    raise http_error(401)
                return Resp(b'{"ok": true}')

            with mock.patch.object(github.urllib.request, "urlopen", side_effect=fake_urlopen2):
                result = github._api_get("https://api.github.com/x")
        self.assertEqual(result, {"ok": True})
        self.assertEqual(len(calls), 2)

    def test_403_rate_limit_message(self):
        err = http_error(403, {"X-RateLimit-Remaining": "0", "X-RateLimit-Reset": "1700000000"})
        with mock.patch.object(github.urllib.request, "urlopen", side_effect=err):
            with self.assertRaises(ResolutionError) as cm:
                github._api_get("https://api.github.com/x", token=None)
        self.assertIn("rate limit exceeded", str(cm.exception))
        self.assertIn("GITHUB_TOKEN", str(cm.exception))

    def test_403_with_token_mentions_token(self):
        err = http_error(403, {"X-RateLimit-Remaining": "59"})
        with mock.patch.object(github.urllib.request, "urlopen", side_effect=err):
            with self.assertRaises(ResolutionError) as cm:
                github._api_get("https://api.github.com/x", token="abc")
        self.assertIn("invalid GITHUB_TOKEN", str(cm.exception))

    def test_429_rate_limit(self):
        err = http_error(429, {"X-RateLimit-Remaining": "0", "X-RateLimit-Reset": "1"})
        with mock.patch.object(github.urllib.request, "urlopen", side_effect=err):
            with self.assertRaises(ResolutionError) as cm:
                github._api_get("https://api.github.com/x", token=None)
        self.assertIn("rate limit", str(cm.exception))

    def test_url_error(self):
        with mock.patch.object(github.urllib.request, "urlopen",
                               side_effect=urllib.error.URLError("no route")):
            with self.assertRaises(ResolutionError) as cm:
                github._api_get("https://api.github.com/x", token=None)
        self.assertIn("cannot reach GitHub API", str(cm.exception))


if __name__ == "__main__":
    unittest.main()
