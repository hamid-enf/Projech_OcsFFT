# R175 — Honest Workbench Shell & Simulation Mode Quarantine (`0.1.290` / `R282.290`)

## Summary
Step 1.2 of the Master Campaign (`docs/CAMPAIGN_MASTER_PLAN.md`) establishes **100% provenance transparency** across all 27 workbench rail instruments so synthetic/demo windows never masquerade as live STM32H743 silicon measurements:

1. **Four Ground-Truth Provenance Tiers (`WorkbenchInstrumentTier` in `OcsFFT.Core/Workbench.cs`):**
   - **`HW` (`HardwareBoard`, 5 instruments):** `Oscilloscope`, `LogicAnalyzer`, `DigitalScope`, `FftAnalyzer`, `ArbEditor` — directly talk to STM32H743 silicon over `BoardSession` / `EnfDevice`.
   - **`LIVE` (`LiveTapOrSerial`, 5 instruments):** `Console`, `Dashboard`, `SignalLab`, `Spectrogram`, `TestSequences` — stream real live data from `SerialService`, `ScopeTapHub`, or PC audio.
   - **`FILE` (`FileAnalysis`, 9 instruments):** `EyeJitter`, `Scalogram`, `PowerProfiler`, `AcPower`, `PolyPhase`, `Motor`, `Can`, `LabPlayer`, `AudioAnalyzer` — analyze real `.enfcap`, `.wav`, `.csv`, and `.dbc` engineering captures.
   - **`SIM` (`SimulationDemo`, 8 instruments):** `MixedSignal`, `MeasurementSuite`, `FraBode`, `FilterDesigner`, `Correlation`, `Modulation`, `Impedance`, `StaticIo` — synthetic/design lab demos queued for hardware wiring in Steps 1.4 & 2.3.
2. **Default Rail Quarantine + Two-Way Toggle (`MainWindow.xaml` & `MainWindow.xaml.cs`):**
   - Out of the box (`INSTRUMENTS · 19 REAL`), the 8 `SIM`-only windows are quarantined from the left rail so every visible rail instrument represents real hardware, live serial/tap data, or real capture analysis.
   - `Show SIM / Lab demos (8)` (on the rail header and in `_View -> Show SIM / Lab demo instruments in rail`) reveals all 27 instruments with color-coded `HW` / `LIVE` / `FILE` / `SIM` pills and provenance subtitles.
   - Any `SIM` window explicitly opened from `_View` remains visible on the rail while open so an active window is never hidden.
3. **Retired `PatternOut` Redirection:**
   - `WorkbenchInstruments.ResolveActiveId("pattern-out")` resolves transparently to `DigitalScope` (`"digital-scope"`), ensuring legacy saved workspaces open the live STM32H743 hardware PWM/Pattern surface instead of the retired simulator.
