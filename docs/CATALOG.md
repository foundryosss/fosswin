# Catalog entry format

Each file in `fosswin/catalog/` is one JSON document describing a package.

```json
{
  "id": "yt-dlp",
  "name": "yt-dlp",
  "summary": "Download videos from YouTube and 1000+ sites. Single portable exe.",
  "replaces": ["Internet Download Manager (IDM)", "paid video downloaders"],
  "category": "downloads",
  "license": "Unlicense",
  "homepage": "https://github.com/yt-dlp/yt-dlp",
  "source": {
    "type": "github-release",
    "repo": "yt-dlp/yt-dlp",
    "tag": null,
    "assets": {
      "any": {"pattern": "^yt-dlp\\.exe$"}
    },
    "checksum_asset": "SHA2-256SUMS"
  },
  "install": {"type": "binary"},
  "notes": "Optional free-text shown by `fosswin info`."
}
```

## Fields

| Field | Meaning |
|---|---|
| `id` | lowercase slug, unique; file name must be `<id>.json` |
| `name` | display name |
| `summary` | one-line description |
| `replaces` | paid products this frees users from (used by `search`) |
| `category` | grouping for `list` |
| `license` | SPDX id of the project's license |
| `homepage` | project home page |
| `source` | where the Windows build comes from (see below) |
| `install` | how to install (see below) |
| `notes` | optional extra info |

## `source`

### `github-release` (preferred)

- `repo`: `owner/name` of the **official** upstream repository.
- `tag`: pinned release tag, or `null` for the latest release.
- `assets`: map of arch key (`x64`, `arm64`, `x86`, `any`) to
  `{ "pattern": "<regex matched against asset names>", "sha256": "<optional pinned hash>" }`.
  The arch of the current machine is tried first, then `x64`, then `any`.
- `checksum_asset`: optional name/regex of a checksum asset in the same
  release (e.g. `SHA2-256SUMS`, `sha256.txt`, `.*\\.checksums\\.sha256$`).
  `{asset}` is replaced with the chosen asset name, enabling per-asset files
  like `{asset}.sha256`.

### `url`

- `url`: direct download URL (`{arch}` is replaced with the arch key);
  `file://` also works (useful for offline mirrors and tests).
- `sha256`: optional pinned hash. `sha256_url`: optional URL of a checksum file.

## Verification rules

An install is allowed only if at least one of these holds:

1. the chosen asset spec has a pinned `sha256`, or
2. the release contains the `checksum_asset` and it lists the asset, or
3. a `url` source has `sha256` / `sha256_url`, or
4. the user passed `--allow-unverified`.

Checksum files are parsed tolerantly: standard `sha256sum` format
(`<hex>  <name>`), `sha256:<hex> <name>`, BSD `SHA256 (<name>) = <hex>`, and
column tables (`Name  Length  Hash`).

## `install`

- `type`: `msi` | `exe` | `zip` | `binary` | `msix`
- `silent_args`: optional arguments appended for `exe` installers and used as
  a base for uninstalling them (e.g. `/S`, `/VERYSILENT /SUPPRESSMSGBOXES /NORESTART`)
- `add_to_path`: for `zip` installs, `true` adds the extraction dir, a string
  adds that subdirectory, to the user PATH (Windows registry `HKCU\Environment`)
