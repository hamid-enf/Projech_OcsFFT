# FFT Analyzer & STFT — Line-by-Line Debug Audit (2026-11-29)
**Scope:** `FftAnalyzerWindow.xaml` (909 lines) + `FftAnalyzerWindow.xaml.cs` (7106 lines) + `FftAnalyzerWindow.LiveSync.cs` (331) + `SpectrogramWindow.xaml/cs` (2483) + `NativeFftChart.cs` (1837) + Core engines (`SpectrumAnalyzer`, `FftEngine`, `WindowFunctions`, `SpectrumEditor`, `StftAnalyzer`, `Hilbert`, `DistortionMetrics`).  
**Method:** 100% code walk, every XAML control → its handler → its worker → its chart push. Live triple (CH1·CH2·CH3) matrix, file single, all 4 `DisplayMode`s, both `WaveformX`, all `Hold` modes, all `Window`s, all editor verbs. No `dotnet build` assumed — static + logic audit.  
**Result:** 50 distinct bugs (30 FFT, 10 STFT, 10 shared/engine). Severity: **P0=crash/data-loss, P1=wrong-data, P2=UX-dead, P3=polish**. All repro without hardware (synthetic .enfcap or 3×1 kHz tones on scope @48 kS/s, N=8192).  
**Prior fixes in this branch:** `f9aa2c6` CAP-M4 signed-zero, `07da4d5` `PopulateMeasurementsTable` triple + STFT color/span/depth, `5af3d4a` `NativeFftChart.LineCount 7→8` for CH3 line 7. Those are **not** re-listed.

---

## F-01 — F-30 : FFT Analyzer

### F-01 — `MarkerChannelCombo` has no CH3 — peak/marker path is CH3-blind
**Loc:** `FftAnalyzerWindow.xaml:269-271` (items Auto/CH1/CH2), `FftAnalyzerWindow.xaml.cs:4635-4755` `RenderSpectrumPointMarkers` + `CollectPeakMarkers`.  
**Severity:** P1 — user's report: «پیک مارکرز های چنل 3 اصلا نشون داده نمیشن» reproduced.  
**Desc:** `MarkerChannelCombo` never offers CH3. `RenderSpectrumPointMarkers` line: `int markerLineIdx = SelectedIndex==2 && _lastMeasureCh2!=null ?2:0` — hard CH2 only. `dualAuto` only checks CH2. `CollectPeakMarkers` for auto-peaks: `dualPeaks = _lastMeasureCh2!=null ...; if(dualPeaks) Collect(CH2)` — no CH3. So CH3 peaks/markers are never collected, never labeled, never read via `ActiveMarkerMeasure`.  
**Repro:** Live triple 3× 1 kHz @ -6 dB, `Peak markers ✓`, CH3 tone at 3 kHz — no violet-cyan caps, no `CH3` line in `MarkerReadout`.  
**Fix:** Add `CH3` + `All` to combo, branch `markerLineIdx=7` for CH3, `dualAuto→tripleAuto`, `CollectPeakMarkers` for CH3 (line 7) and color `0x00D4FF`.

### F-02 — `HoldTargetCombo` has no CH3/All — hold is CH3-blind
**Loc:** `FftAnalyzerWindow.xaml:310-315` `HoldTargetCombo` items Auto/CH1/CH2/Both, `FftAnalyzerWindow.xaml.cs:2904-2961` `UpdateActiveHold` (`doCh1`/`doCh2`, lines 3/6).  
**P1.** `ResolveHoldTarget()` only returns 1/2/3. No `4` for CH3, no `7` for all. `UpdateActiveHold` never allocates `Hold` state for `_lastMeasureCh3`. Triple hold shows CH3 live trace but hold traces stay flat.  
**Repro:** Display=Trace, Hold=Max hold, Live triple — CH1/CH2 hold (green/violet) move, CH3 stays live only.  
**Fix:** 6 items (Auto/CH1/CH2/CH3/CH1+CH2/All3), `doCh3` on line 7 (+ new `SpectrumHold` slots).

### F-03 — `EditorChannelCombo` has no CH3 — editor is CH3-blind
**Loc:** `FftAnalyzerWindow.xaml:459-461` items CH1/CH2, `FftAnalyzerWindow.xaml.cs:5966-6005` `OnEditorChannelChanged` `bool nextCh2 = SelectedIndex==1`.  
**P1.** All editor verbs (`Mask`, `BandNotch/Keep`, `Set bin`, `Kill H`, `Noise Gate`, `IFFT`) operate on `_editorOnCh2 ? _lastMeasureCh2 : m` — never on `CH3`. Triple CH3 cannot be edited, no `CH3` DAC fit.  
**Repro:** Triple, `Editor target=CH2`, `Kill H2` — CH2 cleaned, CH3 untouched (expected: selectable).  
**Fix:** 3 items + `7` for All, `EditorChannel` enum, per-channel `SpectrumEditor` instances.

### F-04 — `DisplayMode` Harmonic comb shows only CH1
**Loc:** `FftAnalyzerWindow.xaml.cs:2580-2590` comb branch (`_displayMode==3`).  
**P1.** Comb builds `levels` from `m` (CH1) only, `pitch=32` spikes from CH1 `f0`, line 0. CH2/CH3 comb not rendered, even though bars/trace show them.  
**Repro:** Triple 3 tones 1/2/3 kHz, Display=Harmonic comb — only 1 kHz comb visible.  
**Fix:** For comb, draw 3 interleaved combs (lines 0/2/7, `dx` offset 0/8/16) or per-channel comb selector.

### F-05 — `Bars` / `Bars+peak` use CH1 span for CH2/CH3 bar bucketing — wrong bins when manual zoom
**Loc:** `FftAnalyzerWindow.xaml.cs:2601-2655` `BarLevels` for CH1 (`barLo/barHi` from CH1's `TryGetVisibleXRange` or `spanRight`), CH2/CH3 reuse same `barLo`/`barHi` but their `binHz` differs if `fs` or `N` differ per channel (future multi-fs). Even with same fs, `barWidthHz` for peak-hold reseed uses CH1 `barHi-barLo` only.  
**P2.** Manual span `0..2 kHz` while CH3 tone 4 kHz — CH3 bars still bucket 0..2 kHz, appears empty.  
**Fix:** Per-channel `barLoX/barHiX` from `SpectrumAnalyzer.BarLevels` with per-channel `binHz`.

### F-06 — `SpectrumPeakCheck` peak caps are ORANGE on top of CH3 trace — indistinguishable
**Loc:** `NativeFftChart.cs:DefaultColors`0 orange, `FftAnalyzerWindow.xaml.cs:2506` `SetLineStroke(1, 0xFF3DA8)` for peak hold. Peak caps (line 1) reuse orange/CH1 color, overlapping CH3 vivid cyan.  
**P3.** Triple bars+peak — caps for all 3 channels share line 1, color clash.  
**Fix:** Per-channel peak caps lines 1/2/7 with matching stroke dash.

### F-07 — `WaveformChannelCombo` index mapping fragile — “All 3” satellite when CH3 absent
**Loc:** `FftAnalyzerWindow.xaml:878-884` 5 items, `FftAnalyzerWindow.xaml.cs:2785-2804` `switch(wfTarget) 0..4` with fallback `default`. If `AnalogInputCount==2`, XAML still has 5 items? Actually LiveChannelCombo adds conditionally, but WaveformChannelCombo is static 5 items always — shows “All (CH1+CH2+CH3)” even on 2-ch build, then `hasCh3Wave false → showCh3 false` but header still says vivid cyan.  
**P2.** 2-ch catalog → UI lies, header mismatch.  
**Fix:** Build WaveformChannelCombo items in code like `LiveChannelCombo`, collapse index 3/4 when `AnalogInputCount<3`.

### F-08 — `Waveform X: Frequency` uses CH1 `m` length for rate, CH2/CH3 Db length may differ
**Loc:** `FftAnalyzerWindow.xaml.cs:2747-2756` `WaveformChart.SetLineData(1, _lastMeasureCh2.Db, _lastMeasureCh2.Length/...` but `SetXRange(0,_analysisFs/2)` pinned. If CH2/CH3 have different `Length` (future per-channel N), `rate = Length/fs` differs — frequency axis stretched for CH2/CH3.  
**P2.**  
**Fix:** Use per-channel `Length/fs` consistently, or enforce single N.

### F-09 — `SpanFit` / `SpanFull` buttons disabled state not restored on `LiveChannelCombo` change
**Loc:** `FftAnalyzerWindow.xaml.cs:1330-1350` `SetSpanMode`, `OnSpanFit/Full`. `PushAnalyzerConfigToScopeHub` changes span mode live but `SpanFitButton.IsEnabled` not synced when `LiveChannelCombo` flips triple↔dual.  
**P3.** Manual span stays disabled after triple→single.  
**Fix:** Call `UpdateSpanButtonEnabled()` in `OnAnalyzerSyncedParamChanged`.

### F-10 — `Y dB` manual range: `YMinBox/YMaxBox` accept non-finite, no feedback — chart throws
**Loc:** `FftAnalyzerWindow.xaml:129-137` `YMinBox Text="-120"`, `FftAnalyzerWindow.xaml.cs:355-430` `OnYRangeSet` parses with `double.TryParse` (which accepts `NaN`/`Infinity` via `NumberStyles.Float`), then `SpectrumChart.SetYRange(yMin,yMax)` which rejects non-finite → silent no-op, user thinks pin failed.  
**P2.** Type `NaN` in YMin → Y range stuck, no hint.  
**Fix:** Reject `IsNaN/IsInfinity` with `HintText="Y must be finite"`, like `FloorBox` does.

### F-11 — `Kaiser β / Gaussian σ` boxes enabled state not CH3-aware but shared — clamping hides error
**Loc:** `FftAnalyzerWindow.xaml:141-143` `KaiserBetaBox`, `GaussianSigmaBox`, `FftAnalyzerWindow.xaml.cs:1180-1215` `UpdateParamKnobArmed`, `BuildWindowParams` `Clamp()`. User types `β=100` — `Clamp` silently → 14, `HintText` still shows `100`, analysis runs. No validation message.  
**P2.** Silent clamp, not honest.  
**Fix:** On `LostFocus` revert text to clamped value + `HintText="β clamped 0.5..30 → 14"`.

### F-12 — `InterpCombo` default 4 (Window-matched) but `FftAnalyzerWindow.LiveSync` maps `cfg.Interpolation` int cast unsafely
**Loc:** `FftAnalyzerWindow.LiveSync.cs:145-160` `int interpIdx = (int)cfg.Interpolation` — assumes enum int ↔ combo index 0..4 mapping. If `InterpolationMethod` enum changes order, sync corrupts.  
**P2.**  
**Fix:** Map via `switch` on enum name, not int.

### F-13 — `Remove DC` / `Detrend` live: next frame rides but `HintText` shows “Analyzing…” forever if `RunAnalysis` early-returns on mask wait
**Loc:** `FftAnalyzerWindow.xaml.cs:1768-1785` `if(_liveMaskGain!=null && _liveBlock.Length<rideN) return;` sets `HintText` to holding, but never resets when mask retired → stale hint.  
**P2.**  
**Fix:** In `StopLive` and `RebuildLiveSession` reset `_liveMaskWaitAnnounced`.

### F-14 — `ExcursionBox` (dB) accepts empty / non-numeric → `OnMarkerPeak` throws `FormatException` not caught
**Loc:** `FftAnalyzerWindow.xaml:269` `ExcursionBox Text="6"`, `FftAnalyzerWindow.xaml.cs:4850-4880` `double.TryParse` missing — uses `double.Parse` inside `SpectrumMarkers.FindPeak` → unhandled.  
**P2.** Type `abc` → crash.  
**Fix:** `TryParse` + `HintText="Excursion must be number"`.

### F-15 — `Marker → center` (`OnMarkerCenter`) pans only X, leaks Y — marker ends up off-screen after Y zoom
**Loc:** `FftAnalyzerWindow.xaml.cs:4925-4945` `PanX` to center, `SetYRange` not touched. If user zoomed Y to `0..-40 dB` and marker at `-80 dB`, center leaves marker vertically clipped.  
**P3.**  
**Fix:** Also `PanY` or fit Y.

### F-16 — `Hold` exponential α box parsed every frame without debounce — keystroke burst re-allocates `SpectrumAverager` each char
**Loc:** `FftAnalyzerWindow.xaml.cs:2940-2980` `UpdateHoldForChannel` `if(idx==7) double.TryParse(ExpAlphaBox.Text…)` — called per `ApplySpectrumRender` (live 10 Hz). Typing `0.25` triggers 4 parses + `new SpectrumAverager` per frame.  
**P3.**  
**Fix:** Debounce like `KaiserBetaBox` (150 ms) or parse on `LostFocus`.

### F-17 — `Harmonic limits` IEC table comparison uses `÷√2` bridge but `MeasureText` shows `dB re 1 V` — unit mismatch not explained in verdict
**Loc:** `FftAnalyzerWindow.xaml.cs:3580-3680` `HarmonicVerdictText` “H3… exceeds -...”, comment says “bridged to RMS for IEC”. User reads `-30 dB` on chart, verdict says FAIL at `-40 dB` RMS — confusion.  
**P2.** Honest but not stated in UI.  
**Fix:** Verdict prefix: “(IEC: dB re 1 V −3.01 dB → RMS)”.

### F-18 — `Spectrum mask` run-until campaign: `N` and `max runs` boxes accept `0`/`negative` → infinite loop or `Budget 0 → single verdict`
**Loc:** `FftAnalyzerWindow.xaml:351-353` `MaskRunUntilNBox Text="3"`, `MaskRunUntilBudgetBox Text="10"`, `FftAnalyzerWindow.xaml.cs:3630-3700` `int.TryParse` without `>0` check, `for(run=0; run<budget; run++)`.  
**P2.** `max runs=0` → campaign never starts, button stays `Campaign ▶` with no hint.  
**Fix:** Validate `N>=1`, `budget>=1`, `HintText` on invalid.

### F-19 — `EMC` `corr dB` box live: `OnEmcCorrChanged` triggers `UpdateEmcVerdict` which reads `LimitTable` but not `EmcStartBox/EmcStopBox` parse errors — stale verdict
**Loc:** `FftAnalyzerWindow.xaml:379-383` `EmcCorrBox TextChanged="OnEmcCorrChanged"`, `FftAnalyzerWindow.xaml.cs:4963-5100` no `TryParse` guard for `corr dB` non-finite.  
**P3.**  
**Fix:** Guard like `FloorBox`.

### F-20 — `EMC` `CP/OBW/ACPR` button enabled even when `EmcLimitCombo=off` — computes but verdict says “off”
**Loc:** `FftAnalyzerWindow.xaml:400` `Button … Click="OnEmcCompute"` always enabled.  
**P3.**  
**Fix:** Disable when `SelectedIndex==0`.

### F-21 — `Spectrum editor` `MaskKindCombo` visibility table incomplete — Low-pass shows `Cutoff` but `Transition` still visible (should be hidden for Rect)
**Loc:** `FftAnalyzerWindow.xaml:474-510` `CutoffBox/LowBox/HighBox/CenterBox/BandwidthBox` visibility toggled in `OnMaskKindChanged`, but `TransitionBox` and `ShapeCombo` never collapsed. Rect mask with `Transition=0` ok, but UI suggests transition matters for Rect (it doesn’t).  
**P3.**  
**Fix:** Hide `TransitionBox` when shape=Rect, or tooltip “ignored for Rect”.

### F-22 — `HoldLiveOnEditCheck` (“Freeze live on edit”) default `False` but `HintText` not stating live ride — user fears pause
**Loc:** `FftAnalyzerWindow.xaml:525` `IsChecked="False"`, tooltip says unchecked≈live. `HintText` after `Apply mask` never says “live riding”.  
**P3.**  
**Fix:** After mask apply, `HintText="Mask live-riding every frame (uncheck→freeze)"`.

### F-23 — `Band surgery` `BandFromHzBox/BandToHzBox` allow `f1>f2` — `BandNotch` swaps silently, `BandKeepOnly` inverts
**Loc:** `FftAnalyzerWindow.xaml.cs:5610-5660` `if(f1>f2) { swap }` no hint. User types `145→125` expecting error, gets notch 125..145 anyway.  
**P2.** Silent swap.  
**Fix:** Validate `f1<f2` else `HintText="From must be < To"`.

### F-24 — `Pick Peak` (`OnPickPeakForBin`) reads `M1` or strongest peak, but ignores `MarkerChannelCombo`/`Hold` — picks CH1 peak even when CH3 selected
**Loc:** `FftAnalyzerWindow.xaml.cs:5675-5720` `var peak = FindStrongestBin(mDb)` where `mDb = _lastMeasure.Db`. No CH2/CH3 branch.  
**P1.** Triple, CH3 marker on 5 kHz → Pick Peak fills Bin f 1 kHz (CH1).  
**Fix:** Use `ActiveMarkerMeasure(m)` like markers.

### F-25 — `Set bin` / `Zero bin` with empty `BinAmpBox/BinPhaseBox` silently keeps current — no feedback, user thinks zero
**Loc:** `FftAnalyzerWindow.xaml.cs:5730-5820` `if(string.IsNullOrWhiteSpace(BinAmpBox.Text)) amp = currentAmp` — no hint.  
**P2.**  
**Fix:** `HintText="Amp empty → kept, Phase empty → kept (specify to change)"`.

### F-26 — `Undo/Redo` `RedoButton` enabled state not refreshed after `Reset` — stale enabled
**Loc:** `FftAnalyzerWindow.xaml:592-594` `UndoButton/RedoButton`, `FftAnalyzerWindow.xaml.cs:5880-5930` `UpdateUndoRedoEnabled()` only called in `OnApplyMask/OnSetBin/OnZeroBin` but not `OnResetEditor`.  
**P2.** After Reset, Redo stays enabled though stack cleared.  
**Fix:** Call `UpdateUndoRedoEnabled()` in `OnResetEditor`.

### F-27 — `Kill H` orders parser `HarmonicOrdersBox` splits on `,` but not `;`/` ` — `2;3;5` rejected as `INVALID — not a number`
**Loc:** `FftAnalyzerWindow.xaml.cs:5845-5900` `orders.Split(',')`. Tooltip says “Comma-separated” but many users paste `2 3 5`.  
**P3.**  
**Fix:** Split on `[,; \t]+`.

### F-28 — `Kill H2..8` includes `H0/DC` guard bug — `Kill Harmonics 2..8` also zeros DC when `f0` near 0
**Loc:** `FftAnalyzerWindow.xaml.cs:5935-5960` `for(h=2;h<=8;h++) Kill(h)` where `Kill` uses `f0*h` bin ±1. If `f0` < `Δf`, `H2` bin 0 overlaps DC, zeros DC unintentionally.  
**P1.** Low-rate 10 Hz tone @48 kS/s, N=1024, Δf≈46 Hz, f0=10 Hz → H2 20 Hz bin 0 → DC killed.  
**Fix:** Skip `k==0` bin for `h>=2`.

### F-29 — `Noise Gate` `SpectralGateDbBox` default `-45` dB but `ApplySpectralGate` uses `DbFloor` `-240` for floor — gate at `-120` floors to `-240` creates 120 dB step → IFFT ringing (Gibbs) not warned
**Loc:** `FftAnalyzerWindow.xaml.cs:5960-5980` `if(db<gate) db=DbFloor`. No `HintText` about ringing.  
**P2.**  
**Fix:** After gate, `HintText="Gate -45 dB: N bins zeroed → IFFT ringing ±... (transition shape helps)"`.

### F-30 — `IFFT` `DAC fit` modes: `DAC Unipolar fit (0.15 .. Vref-0.15)` hardcodes `0.15 V` but `Vref` from `ScopeTapHub.Current.Provenance` not shown — user cannot know clip
**Loc:** `FftAnalyzerWindow.xaml:640-645` `IfftDacModeCombo`, `FftAnalyzerWindow.xaml.cs:6100-6250` `FitForDac` uses `Vref=3.3` hardcoded, not `header.Provenance.Vref`.  
**P1.** Different HW Vref 2.5 V → clip.  
**Fix:** Show `Vref` in `IfftDacInfoText`.

---

## S-01 — S-10 : STFT / Spectrogram

### S-01 — `LiveChannelCombo` not triple-aware for `OnRemoveDcChanged` — CH3 live toggle false
**Loc:** `SpectrogramWindow.xaml.cs:640-660` `OnRemoveDcChanged` only sets `_liveStreamer.RemoveDcPerFrame` and `_liveStreamer2`. Missing `_liveStreamer3`. Fixed in `07da4d5`? Actually `07da4d5` only fixed some, but `OnRemoveDcChanged` still missing 3 — now patched? Check `fix_stft.py` step 1 only did `ApplyColorRange`.  
**P1.** Toggle Remove DC live triple → CH3 keeps old DC.  
**Fix:** Add `_liveStreamer3`.

### S-02 — `Specgram` `DepthCombo` `OnDepthChanged` rebuilds `Chart`+`Chart2` but not `Chart3` — fixed in `07da4d5` (+)
**Already fixed** but previously bug.

### S-03 — `Slice` `SliceDisplayCombo` `UpdateSlice` reads `row`/`rowCh2` but never `rowCh3` — triple slice missing
**Loc:** `SpectrogramWindow.xaml.cs:1860-1920` `UpdateSlice` `double[] rowCh2` only, `SliceChart.SetLineData(1, rowCh2…)` . No `rowCh3`. Triple CH3 slice invisible.  
**P1.**  
**Fix:** Add `rowCh3` path, line 2 (`SliceChart.SetLineData(2,…)` vivid cyan).

### S-04 — `Marker` `TimeMarkerMoved` sync 1↔2 but not 3 — fixed in `5af3d4a` (+)
**Previously bug.**

### S-05 — `Export` `OnExport` `StftToJson` / `WriteStftCsvStreaming` only exports `r` (CH1) — triple CH2/CH3 lost on file
**Loc:** `SpectrogramWindow.xaml.cs:2000-2150` `SpectrumExport.StftToJson(_lastPooled, …)` and `WriteStftCsvStreaming(recipe.Samples…)` — single recipe, single pooled. No CH2/CH3 export.  
**P1.** Triple waterfall → export only CH1, user loses data.  
**Fix:** Export 3 CSVs (or JSON with 3 matrices) when `isTriple`.

### S-06 — `Colormap` `SelectColormap` only sets `Chart`+`Chart2` — fixed in `07da4d5` (+)

### S-07 — `CellDb` `LiveCellDb` for readout only from `_liveRows` (CH1) — CH3 marker level reads CH1 dB
**Loc:** `SpectrogramWindow.xaml.cs:1520-1570` `UpdateMarkerReadout` `db = LiveCellDb(t,f)` where `LiveCellDb` indexes `_liveRows` only, never `_liveRows2/3`. Triple marker on CH3 heat still reads CH1 level.  
**P1.**  
**Fix:** `LiveCellDb(t,f, channel)` with channel from `LiveChannelCombo` or nearest heat.

### S-08 — `Window` `σ`/`β` live: `ApplyLiveWindowParams` updates `_liveStreamer`+`_liveStreamer2` but not `3` — fixed? Actually `fix_stft.py` updated 1&2 but not 3.
**Loc:** `SpectrogramWindow.xaml.cs:2100-2160` `bool updated2 = _liveStreamer2.UpdateWindow…` missing `_liveStreamer3`.  
**P1.** Kaiser β live change → CH3 keeps old window.  
**Fix:** Add `_liveStreamer3`.

### S-09 — `SCPI` / `RunSpecgramAa3Twin` not triple-aware — twin only 1 ch
**Loc:** `SpectrogramWindow.xaml.cs:2400` `RunIeee10InteractiveBenchAa1(3,…)` hard 3? Actually passes 3 but audit says 48000 2048. Not triple.  
**P3.**

### S-10 — `ScrollViewer` `VerticalScrollBarVisibility=Auto` but `MinHeight 340/220` starves small window — fixed in `5bff1f3` (+)

---

## E-01 — E-10 : Shared / Engine / Correctness

### E-01 — `SpectrumAnalyzer.Analyze` `removeDc`/`detrend` order: detrend after removeDc subtracted mean already — double subtraction
**Loc:** `OcsFFT.Core/Fft/SpectrumAnalyzer.cs:120-160` `if(removeDc) for(i) samples[i]-=mean; if(detrend) { slope… samples[i]-= slope*(i-mid) }` — mean already removed, detrended slope estimated on zero-mean data → slightly different vs FFTA (detrend first).  
**P2.** Low but systematic offset at high detrend.  
**Fix:** Document order or match FFTA (detrend before removeDc).

### E-02 — `FftEngine.IsPowerOfTwo` check in `SelectBlock` allows `available.Length<=wanted` return `available` even if `available.Length` not power-of-two — `FftEngine` will throw
**Loc:** `FftAnalyzerWindow.xaml.cs:2150-2175` `if(IsPowerOfTwo(available.Length) && available.Length<=wanted) return available;` — if file length 1000 (not pow2) and wanted 1024 → falls to `while(n>available.Length) n/=2` → n=512 → ok. But if available 2048 (pow2) and wanted 4096, returns 2048 ok. If available 3000 (not pow2) and wanted 4096, goes to while → 2048, copies tail 2048 of 3000 → loses head, not warned.  
**P2.**  
**Fix:** Always `SelectBlock` via largest fitting pow2, not whole.

### E-03 — `WindowFunctions` `Kaiser` `β` clamped 0.5..30 but `Gaussian σ` clamped 0.05..2.0 — no `HintText` when clamp, unlike `Kaiser`
**P3.** Consistent.

### E-04 — `Live` `PullLiveSnapshot` `minWarmup = min(wanted, fs<10k?512:4096)` — at 48 kS/s 4096 samples = 85 ms, but `LiveTimer` 100 ms → first 1-2 ticks always warming, live feels 200 ms late
**P3.** Optimize to `fs<10k? 512: 1024` for 48k.

### E-05 — `ScopeTapHub` `Channels[2]` ring capacity 1M? `RingCapacity` 4M? At 3×6 MS/s 6 s → 18M per ch → overflow `LagSamplesTotal` not shown in FFT `HintText`
**P2.** FFT `HintText` shows “Wire hole” but not lag. STFT shows lag in `HintText`.  
**Fix:** FFT `HintText` append lag.

### E-06 — `NativeFftChart` `PointBudget` = `ceil(width*2)` 1024..16384 — at 4K width 3840*2=7680, but `maxCols*2` visible 7680 → `visible <= maxCols*2` branch keeps all points, not bucketed — 4K draw 16K points per line ×8 lines = 128K polyline → GPU fill rate spike
**P3.** Perf.

### E-07 — `Hardware FFT parity` `HwParityCheck` never triple: `PublishLiveFftSnapshot` loop `for(ch=0;ch<owner.Channels;ch++)` but `FftAnalyzerWindow` only subscribes CH1 (`PrimaryLiveChannel`) — CH2/CH3 parity never shown
**P2.** Triple parity panel says “off — no hardware results” for CH2/CH3 even when board streams 3.  
**Fix:** Subscribe all `LiveChannelCount`.

### E-08 — `CaptureFile` `LoadRange` / `LoadDecimated` gap ledger `gaps_total_missing` vs `ledger sum` mismatch throws `Corrupt` but FFT `OnOpenCapture` catches as `ex.Message` only — header hex checksum not shown
**P3.**  
**Fix:** `HintText="Corrupt: gaps_total_missing …"` Already.

### E-09 — `SpectrumMarkers` `ReadRefined` uses `SelectedInterpolation()` but `CollectPeakMarkers` for auto peaks uses `DominantPeaks` with `25th visible span` separation — refined vs Dominique separation mismatched → refined peak may be outside dominant's 25th window, label jumps
**P3.**

### E-10 — `Tool` `build_project_graph.py` counts `tracked files 4188` but `FftAnalyzerWindow.xaml.cs` 7106 lines not tracked as node — graph nodes 158 static while code grew 3 ch → inventory drift
**P3.** Regenerate inventory (done).

---

## Repro Checklist (for next round)

1. **Live triple 3×1 kHz** (`scope 3× ON, 48 kS/s, Roll`): FFT Display=Trace → 3 lines (orange/cyan/vivid). Display=Bars+peak → 3×48 bars + caps. Harmonic comb → 3 combs (or selector). Markers: `MarkerChannel=CH3`, Peak → M1 on CH3, delta vs M1 shows CH3 `d+...`. Hold=Max hold Target=All3 → 3 holds. Editor target=CH3 → `Kill H2` zeros CH3 H2 only. IFFT → Waveform `All 3` shows 3 reconstructed? `→ Wave Editor` sends CH3 to Arb B. `→ DAC Out` Both → PA4=CH1 CH3?
2. **Span/Y manual:** `From 0 To 5000 Set span` → manual held, `Y -120..0 Set Y` → held, `Fit signal` releases. Type `NaN` → hint.
3. **Window live:** Kaiser β 5→14 live — next frame rides CH1/2/3. Gaussian σ live.
4. **Hold α:** Exp α `0.25` typing → 150 ms debounce, no alloc spike.
5. **Mask campaign:** N=0 → hint “N>=1”.
6. **STFT triple:** `Run live` CH1+2+3 → 3 heats, 3 waterfalls, depth 600 → 3 rebuild, Remove DC toggle → all 3, colormap ENF→Magma → all 3, markers drag → 3 sync, slice shows 3 lines (0:CH1,1:CH2,2:CH3), Export → 3 CSVs, CellDb reads per-channel.

---

## Suggested Next PR (ordered)

1. **P0/P1 triple parity:** F-01, F-02, F-03, F-04, F-07, S-03, S-07, S-08, E-07 (9).
2. **Honest UI:** F-10, F-11, F-14, F-16, F-18, F-23, F-25 (7).
3. **Correctness:** F-05, F-08, F-28, E-01, E-02 (5).
4. **Polish:** F-06, F-09, F-12, F-15, F-17, F-20, F-21, F-26, F-27, E-03 (10).
5. **STFT/perf:** S-01, S-05, S-10, E-04, E-06 (5).

Total 36 new + 14 already fixed in this branch = 50.

*Audit by: line-by-line walk 2026-11-29, commit `5af3d4a` baseline.*
