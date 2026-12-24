# Installer

XZip ships a regular Windows `.exe` installer (Inno Setup 6) — no PowerShell
scripts, MSIX sideloading or developer certificates are required.

## Files

- `XZip.iss` — Inno Setup script (app files, shortcuts, file associations,
  `xzip://` protocol, Explorer context menu registration, uninstaller)
- `output/` — generated `XZip-Setup-<version>.exe` (build output, ignored by git)

## What the installer does

- Installs XZip per-user (no UAC prompt needed) into
  `%LOCALAPPDATA%\Programs\XZip` when run without elevation, or into
  `Program Files\XZip` when run as administrator.
- Creates Start Menu shortcut and an optional Desktop shortcut.
- Optionally (enabled by default):
  - registers the `xzip://` protocol used by the Explorer context menu;
  - adds the cascading **XZip** Explorer context menu (`IExplorerCommand`,
    works in the classic Windows 10 menu and in Windows 11's "Show more options" /
    Windows 11 context menu);
  - associates `.zip`, `.7z`, `.rar`, `.tar`, `.gz`, `.tgz`, `.bz2`, `.tbz2`
    with XZip.
- Registers a standard uninstaller in *Settings → Apps*.

The payload is fully self-contained: .NET 8 runtime, Windows App SDK, the
`xzip-helper.exe` CLI (with bundled 7z/RAR tools) and `XZip.ShellExt.dll` are
all bundled next to `XZip.App.exe`.

## Build the installer locally

Prerequisites:

- .NET 8 SDK or newer
- Visual Studio 2022 / Build Tools with the C++ v143 toolset (for the shell extension)
- [Inno Setup 6](https://jrsoftware.org/isdl.php) (or pass `-IsccPath <path to ISCC.exe>`)

From the repository root:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1
```

The script:

1. Reads the version from `Directory.Build.props` (override with `-Version x.y.z`).
2. Publishes `xzip-helper.exe` self-contained for `win-x64`.
3. Publishes `XZip.App` self-contained for `win-x64`.
4. Overlays the helper into the app publish folder and builds `XZip.ShellExt.dll`.
5. Compiles `installer/XZip.iss` with Inno Setup.

Result: `installer/output/XZip-Setup-<version>.exe` (~46 MB).

## Automatic releases (GitHub Actions)

`.github/workflows/release.yml` runs on every push to `main`, on `v*` tags, and
manually via *Workflow dispatch*:

1. Resolves the version (tag name, `workflow_dispatch` input, or
   `Directory.Build.props`).
2. Runs core tests.
3. Builds helper, app, shell extension and the installer on `windows-latest`.
4. Creates/updates GitHub Release `v<version>` and uploads
   `XZip-Setup-<version>.exe` to it.

To release a new version, bump `<Version>` (and `FileVersion`/`AssemblyVersion`)
in `Directory.Build.props`, commit and push to `main` — or push a tag `v0.3.1`.
The `.exe` from the latest release is all end users need to download and run.
