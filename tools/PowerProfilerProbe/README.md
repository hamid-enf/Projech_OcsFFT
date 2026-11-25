# IoT power-profiler safety probe (POWER-P11..P15)

From the repository root on Windows, with the .NET SDK and .NET Framework
4.7.2 targeting pack:

```powershell
dotnet run --project tools/PowerProfilerProbe -c Debug
```

Expected: `POWER-P11..P15 PASS`. The five lines above it report separate
synthetic checks for file/input handling, Core integration, battery arithmetic,
Core A/B coverage and extracted display/state methods. The runner also executes
only the `Power & machines` self-test section; all other cases are skipped.

File tests create private temporary `.enfcap` files and exercise the real
checksum loader and Core guard. WPF controls, the file dialog and the chart are
synthetic; the extracted methods are production code. This is **not** a WPF or
Windows application build, real hardware, calibration, continuity proof, or a
full self-test. Rebuild/interaction on Windows and board tests remain open.

After editing the extracted methods or template, regenerate and verify:

```text
python tools/PowerProfilerProbe/check_window_fixture.py
python tools/PowerProfilerProbe/check_window_fixture.py --verify
```

`oracle.py` generates deterministic decimal-tenth currents, uses Python's
`Fraction` arithmetic as an independent classification/integration and battery
model oracle, and compares the runner's `--oracle` protocol. Supply an executable runner
command after `--`; the script appends the protocol argument. For example, if
`<runner>` is the built console executable:

```text
python tools/PowerProfilerProbe/oracle.py -- <runner>
```

`compile_codebehind_stub.py` can type-check the entire real code-behind using
fake WPF, chart and generated-field types, after the separate non-WPF
`tools/net472_compile_probe.py` has produced `Enf.OcsFFT.Core.dll`. Invoke it
with `--dotnet`, `--csc`, `--refs`, `--core` and an external scratch `--out`.
Neither compile probe performs MSBuild, XAML generation, WPF, or an application
build. Details, results and limitations:
`docs/POWER_PROFILER_FILE_NUMERIC_SAFETY_2026-10-29.md`.
