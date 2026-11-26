# fosswin

**Free, open-source alternatives to paid Windows software — installed straight
from the projects' official GitHub releases, with SHA-256 verification before
anything runs.**

fosswin is a small, dependency-free package manager for Windows. Instead of
paying for WinRAR, Adobe Audition, 1Password, IDM or CCleaner Professional,
search fosswin for the paid tool you want to replace and install the
open-source equivalent with one command:

```
C:\> python fosswin.py search winrar
7zip           7-Zip                  replaces: WinRAR, WinZip, paid archivers
peazip         PeaZip                 replaces: WinRAR, WinZip, Bandizip

C:\> python fosswin.py install 7zip
```

## Native Windows apps (C#) and per-OS releases

A full C# port lives in [`src/`](src/) — same verified engine, same catalog:

- **WinUI 3 store app** (`src/Fosswin.WinUI`) for **Windows 10 (1809+) and Windows 11** — Fluent NavigationView, card grid, GitHub avatar tiles, detail pages with screenshots, one-click verified installs
- **WPF store app on .NET Framework 4.8** (`src/Fosswin.Wpf`) for **Windows 7 SP1 / 8 / 8.1 / 10** (install [.NET 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48) on Win7/8)
- **C# console CLI** (`src/Fosswin.Cli`, net8.0 + net48) with the same commands as the Python CLI

Prebuilt artifacts for every Windows version are attached to each
[GitHub Release](https://github.com/foundryosss/fosswin/releases) (built by
`.github/workflows/release.yml` on `v*` tags) — see [docs/RELEASES.md](docs/RELEASES.md)
for the pick-your-Windows matrix. Build from source on Windows with
`dotnet build src/Fosswin.sln -c Release`; C# tests:
`dotnet run --project src/Fosswin.Core.Tests -c Release`.

## fosswin store — the GUI (Microsoft Store style)

```
C:\> python fosswin.py store
fosswin store running at http://127.0.0.1:8734/ (loopback only)
```

Opens a local web UI designed like the Microsoft Store (Fluent design:
acrylic top bar, navigation rail, card grid, dark/light theme):

- **Home** with a featured-alternative hero banner and per-category shelves
- **Search** that also matches the paid app you want to replace (`winrar`, `photoshop`, `ccleaner`…)
- **App cards** with the project's GitHub avatar tile, license, and a *Free / ✓ Installed* badge
- **Detail pages** with screenshots (GitHub OpenGraph images), "replaces paid software" chips,
  license, source repo, and the SHA-256 verification status of the installer
- **One-click Get/Uninstall** with a Fluent progress bar and live install log —
  installs run through the exact same verified pipeline as the CLI
- **Installed** library view

The server binds to `127.0.0.1` only (it refuses non-loopback hosts unless you
explicitly pass `--allow-public`), so it is never exposed to the network.
Options: `--port`, `--host`, `--no-browser`.

## What's in the catalog

| Paid software you can drop | Free open-source replacement (installed by fosswin) |
|---|---|
| WinRAR / WinZip / Bandizip | [7-Zip](https://www.7-zip.org/), PeaZip |
| Sublime Text / paid editors | Notepad++, VSCodium |
| JetBrains IDEs / proprietary VS Code | VSCodium |
| Internet Download Manager (IDM) / paid downloaders | yt-dlp, aria2 |
| uTorrent Pro / BitTorrent Premium | qBittorrent |
| Adobe Audition / GoldWave | Audacity |
| 1Password / LastPass Premium | KeePassXC |
| CCleaner Professional | BleachBit |
| Paid bootable-USB / flashing tools | Rufus, Ventoy, balenaEtcher |
| Paid version-control clients | Git for Windows |

All packages are downloaded from the **official release assets of the
upstream GitHub repositories** listed in `fosswin/catalog/*.json`.

## Requirements

- Windows 10/11 (the install commands target Windows; browsing the catalog
  works on any OS)
- Python 3.10+ (`python --version`) — already present on many systems, or
  install it free from [python.org](https://www.python.org/downloads/)

No pip packages are required — the tool uses only the Python standard library.

## Quick start

```
python fosswin.py list                  # all packages
python fosswin.py search <paid-app>     # find free replacements, e.g. "search ccleaner"
python fosswin.py info 7zip             # details, source repo, checksum info
python fosswin.py install 7zip peazip   # download, verify, silent-install
python fosswin.py installed             # what fosswin installed
python fosswin.py update                # update all to latest GitHub releases
python fosswin.py uninstall 7zip
python fosswin.py doctor                # environment & catalog health
```

Useful options (put them before the command):

```
-y, --yes                 skip the confirmation prompt
--dry-run                 show exactly what would be downloaded/run, change nothing
--arch arm64              install the ARM64 build instead of x64
--catalog DIR             add a custom catalog directory (repeatable)
--allow-unverified        install an asset with no published SHA-256 (not recommended)
--quiet-progress          hide the progress bar
```

Or install as a command: `pip install .` then use `fosswin install 7zip`.
To ship a standalone `fosswin.exe` for users without Python:

```
pip install pyinstaller
pyinstaller --onefile --name fosswin fosswin.py
```

## How it works

1. **Resolve** — the catalog entry names a GitHub repo, an optional pinned
   tag, and a regex for the Windows asset per CPU arch. fosswin queries the
   GitHub releases API (`/releases/latest` or `/releases/tags/<tag>`) and
   picks the matching asset. Set `GITHUB_TOKEN` if you hit API rate limits.
2. **Download** — the asset is streamed to `%LOCALAPPDATA%\fosswin\cache`
   while its SHA-256 is computed.
3. **Verify** — the hash must match either a pinned `sha256` in the catalog
   or a checksum file published in the same GitHub release (`SHA2-256SUMS`,
   `*.sha256`, `*.DIGEST`, ...). If no checksum exists at all, the install is
   **refused** unless you explicitly pass `--allow-unverified`.
4. **Install** — silently, by type:
   - `msi` → `msiexec /i <file> /qn`
   - `exe` → installer run with its silent flags (`/S`, `/VERYSILENT ...`)
   - `zip` → extracted to `%LOCALAPPDATA%\fosswin\apps\<id>` (added to the
     user PATH when the entry says so)
   - `binary` → copied to `%LOCALAPPDATA%\fosswin\bin` (added to user PATH)
   - `msix` → `Add-AppxPackage`
5. **Record** — the install is written to
   `%LOCALAPPDATA%\fosswin\installed.json` so `uninstall`/`update` work.
   `uninstall` uses `msiexec /x` for MSIs, the registry uninstall string for
   EXE installers, and removes extracted/copied files for zip/binary.

## Security model

- Only official upstream GitHub release assets are downloaded; the catalog
  pins the repo, tag and/or asset regex.
- SHA-256 verification is mandatory by default (pinned hash or the release's
  own checksum file). Tampered or corrupted downloads abort the install.
- `--allow-unverified` exists for rare projects that publish no checksums;
  fosswin prints a clear warning when it is used.
- No credentials are stored; an optional `GITHUB_TOKEN` env var is only used
  to raise GitHub API rate limits.

## Adding packages

See [CONTRIBUTING.md](CONTRIBUTING.md) and the catalog format in
[docs/CATALOG.md](docs/CATALOG.md). Custom catalogs can be layered on top with
`--catalog DIR`.

## Development

```
python -m unittest discover -s tests -v     # test suite (offline, stdlib only)
python fosswin.py doctor
python fosswin.py store --no-browser        # try the store UI locally
```

## License

[MIT](LICENSE) — free to use, modify and distribute, including commercially.
The software installed by fosswin belongs to its own projects and licenses
(shown by `fosswin info <id>`).
