# Releases — which build for which Windows

fosswin ships several native builds (see the
[Releases](https://github.com/foundryosss/fosswin/releases) page, produced by
`.github/workflows/release.yml` on every `v*` tag):

| Artifact | Runs on | Notes |
|---|---|---|
| `fosswin-store-winui3-win10-11-x64.zip` | Windows 10 1809+, Windows 11 | WinUI 3 store GUI (unpackaged, self-contained). Extract and run `fosswin-store.exe`. |
| `fosswin-cli-win10-11-x64.zip` | Windows 10, Windows 11 | C# console CLI, self-contained (no .NET install needed): `fosswin.exe install 7zip` |
| `fosswin-py311-win10-11-x64.zip` | Windows 10, Windows 11 | Python CLI as `fosswin.exe` (PyInstaller, Python 3.11) — no Python install needed |
| `fosswin-store-wpf-net48-win7-8-10.zip` | Windows 7 SP1, 8, 8.1, 10 | WPF store GUI on .NET Framework 4.8 — install [.NET 4.8](https://dotnet.microsoft.com/download/dotnet-framework/net48) first on Win7/8 |
| `fosswin-cli-net48-win7-8-10.zip` | Windows 7 SP1, 8, 8.1, 10 | C# console CLI on .NET Framework 4.8 |

Source / any OS: `git clone` + `python fosswin.py ...` (Python 3.10+; the
`store` web UI works anywhere) or `dotnet run --project src/Fosswin.Cli`.

## Source layout (C#)

```
src/
  Fosswin.Core/        engine (net8.0 + netstandard2.0 + net48): GitHub release
                       resolution, SHA-256 verification, MSI/EXE/zip/binary/MSIX
                       install, manifest, registry uninstall, user PATH
  Fosswin.Cli/         console CLI (net8.0 + net48) — same commands as Python
  Fosswin.Core.Tests/  dependency-free test runner (net8.0)
  Fosswin.WinUI/       WinUI 3 store app (Windows 10/11)
  Fosswin.Wpf/         WPF store app on .NET Framework 4.8 (Windows 7/8/10)
```

Build on Windows: `dotnet build src/Fosswin.sln -c Release`
Tests: `dotnet run --project src/Fosswin.Core.Tests -c Release`

## Security

Every package asset is downloaded from the upstream project's official GitHub
release and verified against a SHA-256 (pinned in `fosswin/catalog/*.json` or
the release's own checksum file) before any installer runs. Assets without a
published checksum are refused unless `--allow-unverified` is passed.
