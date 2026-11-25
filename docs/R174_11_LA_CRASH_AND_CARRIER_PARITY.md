# R174.11 — Logic Analyzer Startup Crash Fix, Pure Rate State Machine & Carrier Parity

- **Stamp:** `0.1.288` (`OcsFFT.App.csproj`) == `R282.288` (`BuildInfo.cs`)
- **Date:** `2026-10-24`
- **Branch:** `arena/ffea5d39-projech-ocsfft`
- **Behavioral Mirror:** `tools/mirrors/mirror_r174_11_rate_and_init.py` (`8/8` laws passed)
- **Static Guard:** `check_r174_11_crash_and_carrier_parity` in `tools/static_checks.py` (`451/451` checks passed)

---

## 1. Root Cause of `error.txt` & Three Latent Sibling Bugs

Inspection of `error.txt` (`System.NullReferenceException` at `Enf.OcsFFT.App.Views.LogicAnalyzerWindow.OnRateChanged` line `880` during `InitializeComponent()` line `225`) alongside the `R174.4` and `R174.10` rate/hold additions uncovered **four** coupled defects in `LogicAnalyzerWindow`:

1. **Bug 1 — Immediate Startup Crash (`error.txt`):**
   - `LogicAnalyzerWindow.xaml` declared `<ComboBox x:Name="RateCombo" SelectedIndex="0" SelectionChanged="OnRateChanged">` at line `167` while `<TextBlock x:Name="HintText">` was declared later at line `234`, and `LaneChart` is allocated in C# **after** `InitializeComponent()` returns (`ctor` line `227`).
   - During `InitializeComponent()`, WPF parsed `RateCombo` and synchronously fired `OnRateChanged`, which checked only `if (RateCombo == null) return;` and then evaluated `HintText.Text = ...` (`HintText == null` → `NullReferenceException` before the Logic Analyzer window could ever open).

2. **Bug 2 — Latent `StackOverflowException` in `IndexOfRate(double)` During Live Mode:**
   - `R174.10` added `IndexOfRate(double rate)` (`LogicAnalyzerWindow.xaml.cs:1079-1088`), which mutated `RateCombo.SelectedIndex = i;` inside a `for (i = 0; i < 9; i++)` loop to read `SelectedRate()`.
   - When `_liveRunning == true` and `_captureRate != 1 MS/s` (e.g., `10 MS/s`), attempting to change `RateCombo` entered `OnRateChanged` → live-refusal branch → `RateCombo.SelectedIndex = IndexOfRate(_captureRate)` → `RateCombo.SelectedIndex = 0` → synchronous re-entry into `OnRateChanged` → `IndexOfRate(_captureRate)` → **infinite recursion (`StackOverflowException`)**.
   - Even when `_liveRunning == false`, ticking `MaxPerfCheck` (`OnMaxPerfChecked`) invoked `IndexOfRate(10000000.0)` and fired `OnRateChanged` redundantly during loop probing.

3. **Bug 3 — Custom-Rate Clobber in `OnRateBoxTextChanged`:**
   - Typing a valid custom rate in `RateBox` (e.g. `1.5M` = `1,500,000 S/s`) set `_captureRate = wanted;` and then assigned `RateCombo.SelectedIndex = nearest;` **without** suppressing `OnRateChanged`.
   - `OnRateChanged` immediately fired and overwrote `_captureRate` and `RateBox.Text` with the nearest preset (`1 MS/s`), defeating custom non-preset sample rates whenever `RateCombo` changed index.

4. **Bug 4 — Permanent Rail Hold-Down Leak on Window Close (`OnAnalyzerClosed`):**
   - Ticking `MaxPerfCheck` calls `Workbench.Current.SetDisabled("oscilloscope" / "digital-scope", true, ...)` to hold sibling instruments off the serial bus.
   - Closing `LogicAnalyzerWindow` while `MaxPerfCheck` was checked ran `OnAnalyzerClosed` (`StopLive(false)`), which did **not** call `ReleaseAllHeld()`, leaving **Oscilloscope** and **Digital Output** permanently disabled (`held`) on `MainWindow` for the rest of the application session.

---

## 2. Structural Fixes Applied

1. **Post-`InitializeComponent()` Event Wiring + Defense-in-Depth Guard:**
   - Removed `SelectionChanged="OnRateChanged"` from `RateCombo` in `LogicAnalyzerWindow.xaml`.
   - Wired `RateCombo.SelectionChanged += OnRateChanged;` in `LogicAnalyzerWindow` constructor **after** `InitializeComponent()` and `LaneChart` creation (matching `SourceCombo.SelectionChanged += OnSourceChanged;`).
   - Added `_rateComboGuard`, `SetRateComboIndexSilently(int index)`, and an explicit guard at the top of `OnRateChanged`:
     `if (_rateComboGuard || RateCombo == null || HintText == null || LaneChart == null) return;`

2. **Pure Rate Preset Table & Lookup in `OcsFFT.Core` (`LogicLaws`):**
   - Added `DefaultRateHz`, `PresetRatesHz` (`10M, 5M, 2M, 1M, 500k, 250k, 100k, 50k, 10k, 1k`), `PresetRateAt(int)`, `ExactPresetIndex(double)`, and `NearestPresetIndex(double)` (log-ratio distance) to `OcsFFT.Core/Signals/LogicLaws.cs`.
   - `SelectedRateAt`, `SelectedRate`, and `IndexOfRate` in `LogicAnalyzerWindow.xaml.cs` now delegate purely to `LogicLaws` with **zero** UI mutation.
   - Added `R174.11` self-test coverage in `SelfTestCases.cs`.

3. **Non-Clobbering Custom Rate & Silent Max-Perf Sync:**
   - `OnRateBoxTextChanged` updates `RateCombo` via `SetRateComboIndexSilently(nearest)` so custom rates (`1.5 MS/s`, `250 kS/s`, etc.) remain intact in `_captureRate` and `RateBox`.
   - `OnMaxPerfChecked` / `OnMaxPerfUnchecked` synchronize `RateCombo` silently without recursive side-effects.

4. **Guaranteed Rail Unhold on Close:**
   - `OnAnalyzerClosed` now unconditionally calls `ReleaseAllHeld()` before releasing the session/workbench registration.

---

## 3. Tooling & Permanent Regression Guards

- **Global XAML `InitializeComponent()` Order Guard (`check_r174_11_crash_and_carrier_parity`):** Scans every `.xaml` + `.xaml.cs` pair in `OcsFFT_Solution/` to ensure no XAML control with an initial property (`SelectedIndex`, `Value`, `Text`, `IsChecked`) and inline event attribute (`SelectionChanged`, `ValueChanged`, `TextChanged`, `Checked`) dereferences a later-declared XAML element without an init guard.
- **Permanent Carrier Parity (`0.1.N == R282.N`):** `BuildInfo.cs` had drifted behind `OcsFFT.App.csproj` by 61 rounds (`R282.226` vs `0.1.287`). Both are now synchronized at `0.1.288` / `R282.288`, and `static_checks.py` enforces strict numeric equality on every future round.
- **`tools/triage_log.py` Runtime Stacktrace Support:** Extended `triage_log.py` to parse `.NET` runtime exception stacktraces (`System.*Exception` + `in <path>:line <N>`) in addition to MSBuild `CSxxxx` errors, proving `error.txt` is now `VERDICT: STALE`.
- **`tools/mirrors/mirror_r141_app_readiness.py` Shallow-Clone Safety:** Checks commit reachability (`git cat-file -e`) before running historical `4596bd6..ae0858ae` diff checks in shallow clones.
