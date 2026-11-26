# Contributing to fosswin

Thanks for helping grow the catalog of free, open-source alternatives to paid
Windows software.

## Adding a package to the catalog

1. Find the project's **official GitHub repository** and confirm it publishes
   Windows builds as release assets (not just source tarballs).
2. Create `fosswin/catalog/<id>.json` following [docs/CATALOG.md](docs/CATALOG.md).
3. Prefer entries whose release ships a checksum file (`SHA2-256SUMS`,
   `*.sha256`, `*.DIGEST`, ...). If the project publishes no checksums, pin
   the exact asset with `tag` + `sha256` (compute it yourself from the official
   release asset; never from a third-party mirror).
4. Fill `replaces` with the paid products this package frees users from.
5. Run the tests and the doctor command:

   ```
   python -m unittest discover -s tests
   python fosswin.py doctor
   python fosswin.py info <id>
   ```

6. Open a pull request. Describe the package, its license, and where the
   installer asset comes from.

## Code changes

- Keep the tool dependency-free (Python standard library only) so it runs on
  any Windows machine with Python 3.10+.
- Every downloaded file must be SHA-256 verified before execution unless the
  user explicitly passes `--allow-unverified`.
- Add tests for new behavior (`tests/`, stdlib `unittest`, no network needed —
  use `file://` assets or a local HTTP server).
- Do not weaken verification, and never hardcode credentials or tokens.
