# AGENTS.md

WPods: Windows app bringing AirPods features to Windows 10/11. .NET 10, x64, WinForms.

## Build

- Full build: `./build.ps1` (PowerShell). Builds native DLLs, web UI, both .NET projects, and the Inno Setup installer -> `dist/WPods-Setup.exe`. Takes several minutes first run.
- Skip native: `./build.ps1 -SkipNative` (reuses `.build/native/bin`).
- Requires: MSYS2 at `C:\msys64`, MSVC x64 toolset, Node.js, .NET SDK 10.0.402 (see `global.json`), Inno Setup 6 (for installer).
- Version is defined only in `build.ps1` (`$Version`). Release tag must be `v$Version` (CI checks this).
- Native build failures on deep paths (ffmpeg `tests/ref/fate`) are a known Windows long-path issue; clean `.build` with `cmd /c "if exist .build rmdir /s /q .build"`.

## Projects

- `src/WPods/WPods.csproj` - WinForms UI + core (tray app, AAP session, audio).
- `src/WPods.Service/WPods.Service.csproj` - background Windows service.
- `ui/` - TypeScript/JS frontend built with `node build.mjs` into `src/WPods/web` (generated, gitignored).
- `native/` - C++ DLLs and mic models; built by scripts in `native/`.

## Generated / ignored (do not commit)

`.build/`, `dist/`, `src/WPods/web/`, `ui/node_modules/`. `CLAUDE.md`, `ERRORS.md`, etc. are gitignored.

## Code style

- `Directory.Build.props`: `TreatWarningsAsErrors=true`, `EnforceCodeStyleInBuild=true`, nullable enabled, implicit usings. Code must compile cleanly.
- `global.json` pins SDK 10.0.402; do not change it.

## Architecture notes

- Single-instance app via mutex `Local\WPods`; second instance activates the first.
- Args: `--startup`, `--register-startup`.
- UI thread marshalling: core events set dirty flags; one posted `Flush()` per burst (see `TrayApp`).
- Tray icon: `Ui/TrayIconRenderer.cs` draws the glyph; `TrayApp.UpdateTray()`/`Tooltip()` build tooltip text.
- Heart rate (AirPods Pro 3) state lives in `Core/DeviceState` (`HeartRate`, `HeartRateBpm`, `HeartRateSource` carry-over).
- Locales: `src/WPods/locales/*.json`; `Localization.Load` reads them from `locales/` next to the exe.

## Logs

- Service: `C:\ProgramData\WPods\logs`
- App: `%LOCALAPPDATA%\WPods\logs`

## CI

- `.github/workflows/release.yml`: on tag `v*`, builds and creates a draft release. Runs on self-hosted Windows runner.