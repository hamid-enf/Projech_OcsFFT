# Building & Testing ENF OcsFFT (Phase 1)

> **خلاصه (فارسی):** راهنمای بیلد و اجرای تست روی ویندوز. نیازمند Visual Studio 2022 یا .NET SDK و .NET Framework 4.7.2 Developer Pack.


### "Unable to delete file … being used by another process / locked by MSBuild.exe"

A zombie MSBuild node (or a still-running test exe) is holding a DLL in
`bin\Debug\net472`. Recovery:

1. Close Visual Studio.
2. `taskkill /F /IM MSBuild.exe` (repeat until "not found"; also close any
   running OcsFFT/test consoles).
3. Reopen the solution → **Clean Solution** → **Rebuild Solution**.

The locked-file error alone produces the whole familiar cascade (missing
metadata files, "tag does not exist" in XAML) — check the **Output pane**,
not the Error List, and fix the FIRST error only.

### Enf.Ffta.dll — the native FFTA bridge (stage 5.3, optional)

The FFT Analyzer runs on the C# mirror engine by default. The native FFTA
bridge adds a self-test section comparing the C# engine against the real
FFTA library (agreement at the float32 rounding level). To enable it:

1. Open the **x64 Native Tools Command Prompt for VS 2022** (Start menu →
   Visual Studio 2022 folder).
2. Run `libs\FFT_lib\build\windows\build-ffta-dll.bat`.
3. It builds `Enf.Ffta.dll` and copies it next to the app exe.

Without the DLL everything still works — the self-test prints
`Enf.Ffta.dll not present — section SKIPPED`. An unavailable probe caused
by `BadImageFormatException` means a bitness mismatch (build from the x86
prompt for a 32-bit app run).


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

**Expected:** every line `[PASS]`, ending with `Passed: ~200  Failed: 0`,
exit code 0. (The count grows as phases add cases; the exact number is
whatever the suite reports — what matters is `Failed: 0`.)

## Static check suite

Before every commit, run the repository static checks (no build needed —
plain Python, runs anywhere):

```powershell
python tools\static_checks.py
```

**Expected:** `RESULT: all 14 checks passed`. The suite encodes the real
build/run traps this project has hit (BOM, XAML comment `--`,
cross-assembly clr-namespace, SciChart xmlns/StrokeThickness/usings,
themed window roots, handler stubs, licence-key sync against
`RuntimeLicense.txt` and the `License.json` KeyCode witness, …).

## Troubleshooting

| Symptom | Fix |
| --- | --- |
| **"The tag 'SimpleLineChart'/'DigitalLaneChart' does not exist in XML namespace '…Enf.OcsFFT.Charting'"** (build of the App fails; tests still pass) | **The working copy is stale or torn.** The test exe builds only Core/Licensing/Transport — the App and Charting projects can be several rounds behind while tests stay green. Verify the version fingerprint: `git log --oneline -1` must show the newest commit and `git status` must be clean (a mismatched OscilloscopeWindow.xaml from an older round puts the chart tag on a different line number — that is how a stale copy is detected). Recovery: run **`sync-workspace.bat`** in the repo root (or `git fetch origin` → `git checkout arena/01a0aa09-projech-ocsfft` → `git reset --hard origin/arena/01a0aa09-projech-ocsfft`), delete the `.vs` folder, then **Clean + Rebuild the whole solution** (not just the test project). If an error remains, send the FIRST error from the **Output pane** (Build), not the Error List. |
| **SciChart warning: "The runtime license key is not valid"** | Open **Tools → SciChart licence diagnostics…** and press *Copy details* — it shows the key source, length and SHA-256 actually in use. To swap the key without rebuilding, place the runtime-key FILE (one bare token, copied byte-exact — never retyped) next to `OcsFFT.exe` as `SciChartRuntimeLicense.txt`, or replace `libs/SciChart/RuntimeLicense.txt` in the repo, and restart. The startup log records the chosen source and SHA-256. |
| `NETSDK` or targeting pack errors | Install the ".NET desktop development" workload / 4.7.2 targeting pack |
| **`NU1105: Unable to find project information for …OcsFFT.Charting.csproj`** (or "not part of the current solution") | The working copy is out of sync: the `OcsFFT.sln` on disk is older than the `App.csproj`. Run **`sync-workspace.bat`** in the repo root (or: `git fetch origin` → `git checkout arena/01a0aa09-projech-ocsfft` → `git reset --hard origin/arena/01a0aa09-projech-ocsfft`), then delete `.vs`, reopen the solution, rebuild. The Solution Explorer must show **6 projects** (incl. OcsFFT.Charting). |
| "The tag 'SciChartSurface' does not exist in XML namespace" | Same root cause as NU1105 (stale VS project cache) — run `sync-workspace.bat`, reopen, rebuild. **Never add SciChart references manually**: all references (incl. the SciChart DLLs under `libs/SciChart`) are declared in the `.csproj` files in git. |
| Build shows only 5 projects / OcsFFT.Charting missing in Solution Explorer | The solution file is stale — run `sync-workspace.bat`. |
| XAML markup compile errors | Ensure VS 2022 (SDK-style WPF on net472 needs VS2019 16.3+); a clean rebuild (`Ctrl+Shift+B` twice or delete `bin`/`obj`) fixes stale generated files |
| `IOException`/`UnauthorizedAccessException` on connect | The port is in use by another app (Arduino Serial Monitor, another terminal) — close it |
| No COM ports listed | Plug the device in, press ⟳ (Ctrl+R); check the driver in Device Manager |
| Dark theme looks off after switching | View → Theme toggles re-render the terminal; a restart also applies it cleanly |

## Where the app writes data

- `%APPDATA%\ENF\OcsFFT\config.json` — settings, profiles, command buttons
- `%APPDATA%\ENF\OcsFFT\logs\` — daily rotating logs (7 days kept)
- Tools → *Open logs folder* / *Open config folder* jumps there directly
- Portable mode: create `portable.marker` next to the exe → data moves to `<exe>\data\`
