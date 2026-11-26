# Building & Testing ENF OcsFFT

> **Current acquisition status:** The ENF2 experimental window is not the
> live board path. See [acquisition handoff](ACQUISITION_HANDOFF_FA.md) and
> [R24 status](R24_IMPLEMENTATION_STATUS.md). A successful build or self-test
> does not establish board throughput or losslessness.

> **خلاصه (فارسی):** برنامه WPF برای `net10.0-windows` و آزمون Core برای
> `net10.0` است؛ به SDK دات‌نت ۱۰ و بازیابی بسته‌های NuGet نیاز دارد.


### "Unable to delete file … being used by another process / locked by MSBuild.exe"

A zombie MSBuild node (or a still-running test exe) is holding a DLL in
`bin\Debug\net10.0-windows`. Recovery:

1. Close Visual Studio.
2. Close the related OcsFFT/test processes and identify any remaining MSBuild
   process holding the file before stopping it; avoid terminating unrelated work.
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
- **.NET 10 SDK**, plus Windows WPF/desktop targeting support. If using Visual
  Studio, use a version that supports .NET 10 and the .NET desktop workload.
- NuGet restore or an already-populated package cache: the Core and Transport
  projects reference packages including `System.Management`,
  `System.IO.Ports` and `System.Security.Cryptography.ProtectedData`.
  SciChart binaries are referenced from `libs/`.

## Build & run

**Visual Studio with .NET 10 WPF support**

1. Open `OcsFFT_Solution/OcsFFT.sln`
2. Press **F5** (or Ctrl+Shift+B to build only)

The startup project is **OcsFFT.App** (`Enf.OcsFFT.App.exe`, WPF).

**Command line (Developer PowerShell / dotnet)**

```powershell
cd OcsFFT_Solution
dotnet build OcsFFT.sln -c Release
dotnet run --project src/OcsFFT.App/OcsFFT.App.csproj -c Release
```

## Run the test suite

The tests are a plain console executable (no test framework, no runner):

```powershell
cd OcsFFT_Solution
dotnet run --project tests/OcsFFT.Core.Tests/OcsFFT.Core.Tests.csproj -c Release
```

or run `tests/run-tests.bat`, or set `OcsFFT.Core.Tests` as the startup
project in VS and F5.

**Expected:** every line `[PASS]`, ending with `Failed: 0`,
exit code 0. (The count grows as phases add cases; the exact number is
whatever the suite reports — what matters is `Failed: 0`.)

## Static check suite

Before every commit, run the repository static checks (no build needed —
plain Python, runs anywhere):

```powershell
python tools\static_checks.py
```

The number of checks may change; use the exit code and actual results. The suite encodes the real
build/run traps this project has hit (BOM, XAML comment `--`,
cross-assembly clr-namespace, SciChart xmlns/StrokeThickness/usings,
themed window roots, handler stubs, licence-key sync against
`RuntimeLicense.txt` and the `License.json` KeyCode witness, …).

## Troubleshooting

| Symptom | Fix |
| --- | --- |
| **"The tag 'SimpleLineChart'/'DigitalLaneChart' does not exist in XML namespace '…Enf.OcsFFT.Charting'"** (build of the App fails; tests still pass) | **The working copy is stale or torn.** The test exe builds only Core/Licensing/Transport — the App and Charting projects can be several rounds behind while tests stay green. Verify the version fingerprint: `git log --oneline -1` must show the newest commit and `git status` must be clean (a mismatched OscilloscopeWindow.xaml from an older round puts the chart tag on a different line number — that is how a stale copy is detected). Recovery: inspect `git status` and the active branch, fetch its remote, and use a fast-forward update only after preserving local changes; do not reset or switch branches blindly. Then, if appropriate, delete the `.vs` folder and **Clean + Rebuild the whole solution** (not just the test project). If an error remains, send the FIRST error from the **Output pane** (Build), not the Error List. |
| **SciChart warning: "The runtime license key is not valid"** | Open **Tools → SciChart licence diagnostics…** and press *Copy details* — it shows the key source, length and SHA-256 actually in use. To swap the key without rebuilding, place the runtime-key FILE (one bare token, copied byte-exact — never retyped) next to `OcsFFT.exe` as `SciChartRuntimeLicense.txt`, or replace `libs/SciChart/RuntimeLicense.txt` in the repo, and restart. The startup log records the chosen source and SHA-256. |
| `NETSDK` or targeting pack errors | Install the .NET 10 SDK and compatible Windows desktop tooling |
| **`NU1105: Unable to find project information for …OcsFFT.Charting.csproj`** (or "not part of the current solution") | The working copy is out of sync: the `OcsFFT.sln` on disk is older than the `App.csproj`. Inspect `git status` and the active branch, update it safely without discarding local work, then reopen and rebuild. Check that the solution includes the projects referenced by the app. |
| "The tag 'SciChartSurface' does not exist in XML namespace" | Same root cause as NU1105 (stale VS project cache) — verify the active checkout and restore, reopen, rebuild. **Never add SciChart references manually**: all references (incl. the SciChart DLLs under `libs/SciChart`) are declared in the `.csproj` files in git. |
| OcsFFT.Charting missing in Solution Explorer | Compare the solution to the active checkout and restore it safely without discarding local changes. |
| XAML markup compile errors | Ensure your Visual Studio version supports .NET 10 WPF; a clean rebuild (`Ctrl+Shift+B` twice or delete `bin`/`obj`) fixes stale generated files |
| `IOException`/`UnauthorizedAccessException` on connect | The port is in use by another app (Arduino Serial Monitor, another terminal) — close it |
| No COM ports listed | Plug the device in, press ⟳ (Ctrl+R); check the driver in Device Manager |
| Dark theme looks off after switching | View → Theme toggles re-render the terminal; a restart also applies it cleanly |

## Where the app writes data

- `%APPDATA%\ENF\OcsFFT\config.json` — settings, profiles, command buttons
- `%APPDATA%\ENF\OcsFFT\logs\` — daily rotating logs (7 days kept)
- Tools → *Open logs folder* / *Open config folder* jumps there directly
- Portable mode: create `portable.marker` next to the exe → data moves to `<exe>\data\`
