# Building & Testing ENF OcsFFT (Phase 1)

> **خلاصه (فارسی):** راهنمای بیلد و اجرای تست روی ویندوز. نیازمند Visual Studio 2022 یا .NET SDK و .NET Framework 4.7.2 Developer Pack.

## Prerequisites

- Windows 10/11
- **Visual Studio 2022** with the **.NET desktop development** workload
  (includes .NET Framework 4.7.2 targeting pack), **or** the .NET SDK +
  .NET Framework 4.7.2 Developer Pack for `dotnet build`
- No NuGet packages, no internet connection required — everything the build
  needs is in the repo (`libs/` and the BCL)

## Build & run

**Visual Studio 2022**

1. Open `OcsFFT_Solution/OcsFFT.sln`
2. Press **F5** (or Ctrl+Shift+B to build only)

The startup project is **OcsFFT.App** (`Enf.OcsFFT.App.exe`, WPF).

**Command line (Developer PowerShell / dotnet)**

```powershell
cd OcsFFT_Solution
dotnet build -c Debug
dotnet run --project src/OcsFFT.App
```

## Run the test suite

The tests are a plain console executable (no test framework, no runner):

```powershell
cd OcsFFT_Solution
dotnet run --project tests/OcsFFT.Core.Tests
```

or run `tests/run-tests.bat`, or set `OcsFFT.Core.Tests` as the startup
project in VS and F5.

**Expected:** every line `[PASS]`, ending with `Passed: ~60  Failed: 0`,
exit code 0.

## Troubleshooting

| Symptom | Fix |
| --- | --- |
| `NETSDK` or targeting pack errors | Install the ".NET desktop development" workload / 4.7.2 targeting pack |
| XAML markup compile errors | Ensure VS 2022 (SDK-style WPF on net472 needs VS2019 16.3+); a clean rebuild (`Ctrl+Shift+B` twice or delete `bin`/`obj`) fixes stale generated files |
| `IOException`/`UnauthorizedAccessException` on connect | The port is in use by another app (Arduino Serial Monitor, another terminal) — close it |
| No COM ports listed | Plug the device in, press ⟳ (Ctrl+R); check the driver in Device Manager |
| Dark theme looks off after switching | View → Theme toggles re-render the terminal; a restart also applies it cleanly |

## Where the app writes data

- `%APPDATA%\ENF\OcsFFT\config.json` — settings, profiles, command buttons
- `%APPDATA%\ENF\OcsFFT\logs\` — daily rotating logs (7 days kept)
- Tools → *Open logs folder* / *Open config folder* jumps there directly
- Portable mode: create `portable.marker` next to the exe → data moves to `<exe>\data\`
