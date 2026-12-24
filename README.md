# XZip

A modern, fast, beautiful archive manager for Windows.

Built with **.NET 8** and **WinUI 3** (Windows App SDK 1.7+), powered by
[SharpCompress](https://github.com/adamhathcock/sharpcompress) for ZIP / 7z / RAR / TAR / GZ / BZ2.

---

## Features

| Area              | Status   | Notes                                                                  |
| ----------------- | -------- | ---------------------------------------------------------------------- |
| ZIP               | done     | Read + write, parallel deflate via TPL Dataflow                        |
| ZIP encryption    | done     | Password-protected ZIP creation with optional AES-256                  |
| 7z                | done     | Read + write via bundled 7-Zip CLI (`Tools/7z.exe`)                     |
| RAR               | done     | Read + write via bundled RAR CLI (`Tools/Rar.exe`)                     |
| TAR / TGZ / TBZ2  | done     | Read + write                                                           |
| GZ / BZ2          | partial  | Detected; single-stream extract                                        |
| Mica / Acrylic    | done     | Mica on Windows 11, Acrylic fallback on Windows 10                     |
| Light / Dark / Sys| done     | Switchable in Settings, persisted                                      |
| Drag & drop in    | done     | Drop archive to open; drop files into Create page to add               |
| Drag & drop out   | done     | Drag selected archive entries into Explorer / other apps               |
| Preview pane      | removed  | [Hidden by bugs] Archive list opens without side preview               |
| Localization      | done     | RU / EN .resw files, switchable in Settings                            |
| Recent archives   | done     | Persisted between sessions                                             |
| Shell extension   | done     | C++/WRL cascading `IExplorerCommand` menu (extract / compress / open)  |
| Installer         | done     | `XZip-Setup-<version>.exe` (Inno Setup), self-contained, per-user      |
| Auto-release      | done     | GitHub Actions publishes the `.exe` to GitHub Releases on push to main |
| CLI               | done     | `xzip-helper.exe extract|extract-here|extract-to|add|list|probe`        |

Archive creation supports `ZIP`, `7z`, `RAR`, `TAR`, `TAR.GZ`, `TAR.BZ2`.
Extraction supports `ZIP`, `7z`, `RAR`, `TAR`, `TAR.GZ`, `TAR.BZ2`, `GZ`, `BZ2`.

## Project layout

```
XZip/
├── src/
│   ├── XZip.Core/          # archive engine + abstractions, .NET 8 class lib
│   ├── XZip.App/           # WinUI 3 application
│   ├── XZip.Helper/        # headless xzip-helper.exe (used by shell extension)
│   └── XZip.ShellExt/      # C++/WRL IExplorerCommand DLL
├── tests/
│   └── XZip.Core.Tests/    # xUnit + FluentAssertions
├── assets/
├── docs/
└── .github/workflows/
```

## Architecture

```
┌────────────────┐      ┌──────────────────┐
│   XZip.App     │◄────►│   XZip.Core      │
│   (WinUI 3)    │      │ (Archive engine) │
└────────────────┘      └────────┬─────────┘
                                 │
┌────────────────┐               │   ┌──────────────────┐
│ XZip.ShellExt  │               ├──►│  SharpCompress   │
│ (C++/WRL DLL)  │               │   └──────────────────┘
└─────┬──────────┘               │   ┌──────────────────┐
      │                          └──►│  System.IO.Comp. │
      ▼                              └──────────────────┘
┌────────────────┐
│ xzip-helper.exe│
│  (CLI tool)    │
└────────────────┘
```

## Build

Prerequisites:

- Windows 10 1809 (build 17763) or newer
- **.NET 8 SDK** or newer with rollForward enabled (the projects target `net8.0`)
- Windows App SDK 1.7+ (pulled by NuGet)
- Visual Studio 2022 17.10+ with the **Windows application development** workload, or
  the equivalent MSBuild + Windows SDK 10.0.26100 + C++/v143 toolset

```powershell
# Engine + tests (any target)
dotnet build XZip.slnx -c Release
dotnet test  tests/XZip.Core.Tests -c Release

# WinUI 3 app (requires MSBuild)
msbuild src/XZip.App/XZip.App.csproj `
        -p:Configuration=Release -p:Platform=x64 -p:WindowsPackageType=None

# Shell extension DLL (C++ project)
msbuild src/XZip.ShellExt/XZip.ShellExt.vcxproj `
        -p:Configuration=Release -p:Platform=x64
```

## Download & install (Windows 10 / 11)

Download the latest **`XZip-Setup-<version>.exe`** from
[GitHub Releases](https://github.com/XxRaay/XZip/releases/latest) and run it.

- No PowerShell, MSIX sideloading or certificates — just a normal installer.
- Fully self-contained: .NET 8 runtime, Windows App SDK, `xzip-helper.exe`
  (with 7z/RAR tools) and `XZip.ShellExt.dll` are installed with the app.
- Installs per-user by default (no admin prompt) into
  `%LOCALAPPDATA%\Programs\XZip`; run as administrator to install to
  `Program Files\XZip`.
- Creates Start Menu shortcut, optional Desktop shortcut, `xzip://` protocol,
  file associations and the XZip Explorer context menu.
- Uninstall via *Settings → Apps*.

Pushes to `main` and `v*` tags automatically build and publish a new
`XZip-Setup-<version>.exe` to GitHub Releases via
`.github/workflows/release.yml`.

## Build

Prerequisites:

- Windows 10 1809 (build 17763) or newer
- **.NET 8 SDK** or newer with rollForward enabled (the projects target `net8.0`)
- Windows App SDK 1.7+ (pulled by NuGet)
- Visual Studio 2022 17.10+ with the **Windows application development** workload
  and C++ v143 toolset (or Build Tools with Windows SDK 10.0.26100)
- [Inno Setup 6](https://jrsoftware.org/isdl.php) for the installer

```powershell
# Engine + tests (any target)
dotnet build XZip.slnx -c Release
dotnet test  tests/XZip.Core.Tests -c Release

# WinUI 3 app (requires MSBuild)
msbuild src/XZip.App/XZip.App.csproj `
        -p:Configuration=Release -p:Platform=x64 -p:WindowsPackageType=None

# Shell extension DLL (C++ project)
msbuild src/XZip.ShellExt/XZip.ShellExt.vcxproj `
        -p:Configuration=Release -p:Platform=x64
```

## Installer (EXE)

Build the self-contained installer (publishes helper + app, builds the shell
extension, compiles the Inno Setup script):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build-installer.ps1
```

Output: `installer/output/XZip-Setup-<version>.exe`. The version comes from
`Directory.Build.props`; override with `-Version 0.3.1`, or pass
`-IsccPath <path to ISCC.exe>` if Inno Setup is not in the default location.

See [`installer/README.md`](installer/README.md) for what the installer
registers and how automatic releases work.

## CLI usage

```text
xzip-helper extract      <archive> <destination>
xzip-helper extract-here <archive>
xzip-helper extract-to   <archive>            (creates <name>/ next to archive)
xzip-helper add          <output.zip> <input...>
xzip-helper list         <archive>
xzip-helper probe        <archive>
```

## Roadmap

The plan is split into eight phases (see `docs/`):

| Phase | Topic                                            | Status |
| ----- | ------------------------------------------------ | ------ |
| 0     | Solution scaffold, packages, CI                  | ✅     |
| 1     | Core engine (ZIP) + tests                        | ✅     |
| 2     | WinUI 3 main window + Mica / Acrylic + nav       | ✅     |
| 3     | Create page + parallel TPL Dataflow pipeline     | ✅     |
| 4     | 7z / TAR / TGZ / TBZ2 providers                  | ✅     |
| 5     | Preview pane + drag & drop out                   | ✅     |
| 6     | Settings, themes, RU / EN resources              | ✅     |
| 7     | Shell extension + MSIX manifest         | ✅     |
| 8     | Icons, EXE installer, auto-release, polish | ✅   |

## License

MIT — see [LICENSE](LICENSE).
