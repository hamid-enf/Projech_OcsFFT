# Manual switching-window probe (POWER-P16..P20)

From the updated repository root on Windows, with the .NET SDK and the
.NET Framework 4.7.2 targeting pack:

```powershell
dotnet run --project tools/SwitchingPowerProbe -c Debug -- --make-fixtures
```

Expected: `POWER-P16..P20 PASS`. The five groups cover explicit windows,
finite signed integration, labelled event pairs, capture/shunt guards and
extracted window handlers. The `Power & machines` self-test section also runs;
other cases are skipped. No board is required. The command optionally creates
a *separate* folder of two tiny synthetic `.enfcap` files in the system temp
directory, verifies them, and prints the full paths. Delete that folder when
finished. Omitting `-- --make-fixtures` runs the same automated tests without
keeping those files.

For a **separate real-WPF interaction test**, start the newly built app, open
View → AC Power Analyzer and load the printed voltage and current paths.
Leave shunt blank and acknowledge the assumption for these synthetic files.
Expand “Manual switching-window energy”, set ON first/last `4`/`7`, OFF
first/last `0`/`4`, repetition `100` Hz, and press “Integrate windows”. Expect
`sum 24.5 J` and `2450 W`, plus conditional/unverified warnings. Editing an
index or frequency must clear the result. These files are examples, not board
or physical-alignment evidence. Windows WPF is not exercised by the command.

Since SW-A1..A8, integration runs on a background worker and the section has
a Cancel button. This tiny fixture may finish before a click can cancel it;
the separate `tools/SwitchingAsyncProbe` covers selected cancellation races
with fake controls and does not itself test real WPF responsiveness.

After changing the window methods or their template, regenerate and verify:

```text
python tools/PowerCaptureProbe/check_window_fixture.py
python tools/PowerCaptureProbe/check_window_fixture.py --verify
```

`oracle.py -- <runner command>` drives the `--oracle` line protocol and
compares against Python `Fraction` trapezoids over 2,000 synthetic window
pairs. `compile_codebehind_stub.py` type-checks the whole PowerAnalyzer
code-behind against fake WPF/generated-field types after the non-WPF
`tools/net472_compile_probe.py` produces Core; pass `--dotnet`, `--csc`,
`--refs`, `--core` and a scratch `--out`. Neither check is MSBuild, real XAML,
WPF, a full self-test, calibration, synchronization or hardware acceptance.
Details and limitations: `docs/POWER_SWITCHING_WINDOWS_2026-10-29.md`.
