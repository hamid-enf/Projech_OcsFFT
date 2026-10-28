# Three-phase and efficiency file-safety probe (POWER-P6..P10)

On Windows from the repository root, with the .NET SDK and the .NET Framework
4.7.2 targeting pack:

```powershell
dotnet run --project tools/PolyPhaseCaptureProbe -c Debug
```

Expected: `POWER-P6..P10 PASS`. The runner executes the Core power area, 260
focused Core checks and 27 checks using extracted window handlers with fake
controls and synthetic capture files. It uses a private temporary directory
and tries to clean it up. It is not a full-app build, WPF interaction,
physical-alignment proof, board test, calibration or IEC certification.

After editing an extracted method or the template, regenerate and verify:

```text
python tools/PolyPhaseCaptureProbe/check_window_fixture.py
python tools/PolyPhaseCaptureProbe/check_window_fixture.py --verify
```

See `docs/POWER_POLYPHASE_FILE_INTEGRITY_2026-10-29.md` for scope, independent
numerical checks, reproduced failures and remaining limitations.
