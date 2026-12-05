# AC power file-safety probe (POWER-P1..P5)

From the repository root on Windows, with the .NET SDK and the .NET Framework
4.7.2 targeting pack:

```powershell
dotnet run --project tools/PowerCaptureProbe -c Debug
```

Expected: `POWER-P1..P5 PASS`. The program runs the actual Core power area,
158 Core/guard checks and 37 checks of extracted AcPowerAnalyzerView methods
with synthetic files, controls, dialogs and phasor. It uses a private temporary
directory and tries to remove it. It does **not** run WPF, prove clock alignment,
calibrate shunts, test a board, or run the full self-test. It accepts a manually
assumed alignment only for synthetic pairs, never as physical evidence.

After changing the extracted methods or the template, regenerate and verify:

```text
python tools/PowerCaptureProbe/check_window_fixture.py
python tools/PowerCaptureProbe/check_window_fixture.py --verify
```

The fake controls exercise selected event wiring and method bodies; XML/static
checks also inspect declared XAML events. Neither replaces a Windows WPF build
or user interaction. Details and limitations:
`docs/POWER_AC_FILE_INTEGRITY_2026-10-28.md`.
