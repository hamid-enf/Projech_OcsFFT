#!/usr/bin/env python3
# =====================================================================
# verify_checkout.py — R168: is the tree you are BUILDING the tree that has
# the fix?
# ---------------------------------------------------------------------------
# Three of his build logs in a row came from a checkout that predated the
# round that fixed the error, and the most recent one was the clearest case
# yet: the same CS1061 at the same line 164, after R167 had already turned that
# line into `if (block.Header.Samples == 0) break;`. The compiler was right;
# the folder was old.
#
# A log cannot tell you which commit built it, so this prints the answer
# BEFORE the build:
#
#   python tools\verify_checkout.py            (Windows, from the repo root)
#   python3 tools/verify_checkout.py --root .
#
# It reports the branch, HEAD, the app version, and one marker per recent
# round — a line that only exists once that round landed. Every marker missing
# is a round missing, named.
#
# Exit code 0 = this checkout carries every marker; 1 = it does not.
# =====================================================================
import os
import re
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_ROOT = os.path.dirname(HERE)

# (round, what the marker proves, path, needle that must be PRESENT, needle that must be ABSENT)
MARKERS = [
    ("CAP-R1", "file replay checks saved integrity before publishing frames",
     "OcsFFT_Solution/src/OcsFFT.Core/Devices/FileBackend.cs",
     "RequireReplayableIntegrity(capture);", None),
    ("CAP-R1", "the focused replay integrity checks are registered",
     "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTest.cs",
     "FileReplayIntegrityTests.Run", None),
    ("CAP-G2", "v1 gap projection rechecks its original ledger",
     "OcsFFT_Solution/src/OcsFFT.Core/Capture/UnifiedCapture.cs",
     "CheckV1GapSnapshot();", None),
    ("CAP-G2", "v1 gap projection returns an isolated typed array",
     "OcsFFT_Solution/src/OcsFFT.Core/Capture/UnifiedCapture.cs",
     "(CaptureGap[])_v1Gaps.Clone()", None),
    ("CAP-G1", "v1 gap sums reject Int64 overflow",
     "OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureFile.cs",
     "if (missing > long.MaxValue - sum)", None),
    ("CAP-G1", "unified v1 integrity preflight refuses unrepresentable state",
     "OcsFFT_Solution/src/OcsFFT.Core/Capture/CaptureFile.Unified.cs",
     "if (capture.HasUnserializableV1Integrity)", None),
    ("CAP-G1", "lazy Scope opens explicitly say checksum is unverified",
     "OcsFFT_Solution/src/OcsFFT.App/Views/OscilloscopeWindow.xaml.cs",
     "Opened the recording header only; payload checksum not verified.", None),
    ("S1P", "the derived one-port S11 formatter exists",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/TouchstoneOnePort.cs",
     "public static class TouchstoneOnePort", None),
    ("S1P", "export freezes the published sweep origin",
     "OcsFFT_Solution/src/OcsFFT.App/Views/ImpedanceAnalyzerWindow.xaml.cs",
     "ImpedanceSweepOrigin origin = _publishedOrigin;", None),
    ("S1P", "export creates a new destination without overwriting",
     "OcsFFT_Solution/src/OcsFFT.App/Views/ImpedanceAnalyzerWindow.xaml.cs",
     "new FileStream(dialog.FileName, FileMode.CreateNew, FileAccess.Write, FileShare.None)", None),
    ("R167", "the record pull reads the count off the block's header",
     "OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs",
     "block.Header.Samples", "block.Samples"),
    ("R167", "the member sweep exists",
     "tools/cs_member_model.py", "member_access_problems", None),
    ("R166", "the SDRAM section macro exists",
     "firmware/enf/enf.h", "ENF_SECTION_SDRAM", None),
    ("R166", "the record pool rides the section",
     "firmware/enf/enf_stm32_port.c", "la_pool[LA_POOL_BYTES / 2u] ENF_SECTION_SDRAM", None),
    ("R171", "the lane emit is range-explicit (the triangle's fix)",
     "OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs",
     "EmitLanesForRange(0, words.Length)", None),
    ("R171", "the preview grid has one home in Core",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/PreviewDensity.cs",
     "public static long StepFor(long windowWhole, double fastestTicks)", None),
    ("R171", "the preview window rides that law (not a private divisor)",
     "OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.xaml.cs",
     "PreviewDensity.StepFor(windowWhole, fastestTicks)", "const long maxPoints"),
    ("R171", "the ARM names its refusals (0x03 was every failure)",
     "firmware/enf/enf.h", "ENF_LOGIC_ERR_DMA_INIT", None),
    ("R171", "the arm un-wedges the DMA stream before HAL_DMA_Init",
     "firmware/enf/enf_stm32_port.c", "static void la_stream_clear_enable(DMA_HandleTypeDef *h)", None),
    ("R174.9", "the glass card follows the live door too",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "_liveRecord.LatestContiguous(LiveViewSamples)", None),
    ("R174.9", "the live tick re-measures the cards",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "RefreshMeasureCards();   // R174.9: the glass cards ride it too", None),
    ("R174.10", "the board's window range is named on screen",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "RateRangeText.Text = FormatRate(LogicLaws.MinRateHz)", None),
    ("R174.10", "the custom-rate box commits a rate inside the window",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "private void OnRateBoxTextChanged(object sender, TextChangedEventArgs e)", None),
    ("R174.10", "the max-performance LA holds the board's load-sharers down",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "private void OnMaxPerfChecked(object sender, RoutedEventArgs e)", None),
    ("R174.10", "a held-down instrument is blocked, not busy",
     "OcsFFT_Solution/src/OcsFFT.Core/Workbench.cs",
     "public bool SetDisabled(string instrumentId, bool disabled, string reason)", None),
    ("R174.10", "the rail reads the held-down state",
     "OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml.cs",
     "bool held = Workbench.Current.IsDisabled(instrument.Id);", None),
    ("R174.11", "RateCombo SelectionChanged wired post-InitializeComponent (error.txt NRE fix)",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "RateCombo.SelectionChanged += OnRateChanged;",
     None),
    ("R174.11", "LogicAnalyzerWindow.xaml no longer fires OnRateChanged mid-InitializeComponent",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml",
     'x:Name="RateCombo"',
     'SelectionChanged="OnRateChanged"'),
    ("R174.11", "pure preset lookup in LogicLaws (no ComboBox mutation loop)",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs",
     "public static int NearestPresetIndex(double rateHz)",
     None),
    ("R174.11", "closing Logic Analyzer releases Max-performance held instruments",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "ReleaseAllHeld();",
     None),
    ("R174.12", "13-pin STM32H743 map (PH10 = TIM5_CH1 excluded)",
     "firmware/enf/enf.h",
     "#define ENF_LOGIC_GROUP_LANES   13u",
     "#define ENF_LOGIC_GROUP_LANES   14u"),
    ("R174.12", "Port D latch survives disarm so ReadLogicBlock reads GPIOD",
     "firmware/enf/enf_stm32_port.c",
     "(la_captured_d != 0u) ? la_buf_d[from + i] : 0u;",
     None),
    ("R174.12", "DMAMUX1 separates Stream H (TIM4_UP) and Stream D (TIM4_CH1)",
     "firmware/enf/enf_stm32_port.c",
     "DMA_REQUEST_TIM4_CH1",
     None),
    ("R174.12", "Oscilloscope-style dual-slider sample-rate dial in LogicAnalyzerWindow",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml",
     'x:Name="RateDecadeSlider"',
     None),
    ("R174.12", "Hardware + Software Max Performance wire command (0x20)",
     "OcsFFT_Solution/src/OcsFFT.Transport/EnfProtocol.cs",
     "CmdLogicMaxPerf = 0x20",
     None),
    ("R175", "Honest Workbench provenance tiers (HW, LIVE, FILE, SIM) in Core",
     "OcsFFT_Solution/src/OcsFFT.Core/Workbench.cs",
     "public enum WorkbenchInstrumentTier",
     None),
    ("R175", "Default SIM quarantine toggle on MainWindow instrument rail",
     "OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml",
     'x:Name="ShowSimInstrumentsCheck"',
     None),
    ("R175", "Provenance badge brush on MainWindow rail",
     "OcsFFT_Solution/src/OcsFFT.App/MainWindow.xaml.cs",
     "TierBadgeBrush(",
     None),
    ("R176", "SignalLabDacPlanner zero-seam STM32H743 PA4/PA5 DAC planner",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalLabDacPlanner.cs",
     "public static SignalLabDacPlan Plan(",
     None),
    ("R176", "Signal Lab real STM32H743 DAC upload + SetDacSync UI controls",
     "OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml",
     'x:Name="SendBothSyncDacButton"',
     None),
    ("R177", "Mixed Signal board-profiled LA + ScopeTapHub + .enfcap alignment",
     "OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs",
     "MixedCapture.AlignStreams(",
     None),
    ("R177", "Measurement Suite real ScopeTapHub + .enfcap true-rate analysis",
     "OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs",
     "DeepMeasure.Analyze(_samples, _sampleRateHz)",
     None),
    ("R177a", "Whole-solution Charting facade call-arity static check (CS7036 guard)",
     "tools/static_checks.py",
     "def check_r177a_r178_charting_arity_and_sdk_v2():",
     None),
    ("R178", "Python SDK .enfcap v2 UnifiedCapture reader parity",
     "sdk/python/enf/reader.py",
     "def read_unified(path) -> UnifiedCapture:",
     None),
    ("R179", "Logic Analyzer contiguous live burst + ConfigureLogicLive session",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "ConfigureLogicLive(",
     None),
    ("R179", "Signal Lab 4-mode ChartViewCombo + Math engine + Seamless continuity",
     "OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml",
     'x:Name="ChartViewCombo"',
     None),
    ("R179", "Mixed Signal duration/samples depth + default-off Overview + MSO correlation",
     "OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs",
     "MixedCorrelationMath.Analyze(",
     None),
    ("R179", "Measurement Suite 3-column workbench + AnalyzeWithThresholds + SI Trend axis",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/DeepMeasure.cs",
     "public static DeepMeasureResult AnalyzeWithThresholds(",
     None),
    ("R179a", "SimpleLineChart EnableMouseDragPan checks _editMode (fixes CS0103 _editable)",
     "OcsFFT_Solution/src/OcsFFT.Charting/Views/SimpleLineChart.xaml.cs",
     "if (!_enableMouseDragPan || _editMode) return;",
     "_editable"),
    ("R179b", "SignalLabWindow SelectedMathOp/MathOpShortName use SignalLabMathOp.Sum/AmModulate/EnvelopeMax",
     "OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml.cs",
     "if (MathOperationCombo == null) return SignalLabMathOp.Sum;",
     "SignalLabMathOp.Add"),
    ("R179c", "SweepGenerator.AmplitudeAt preserves unidirectional t=T endpoint without 1.0%1.0 wrap",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/SweepGenerator.cs",
     "if (!_bidirectional)",
     "(timeSec * SampleRateHz / _periodSamples) % 1.0"),
    ("R180", "Firmware GET_INFO v2 advertises ENF_TAG_DAC_COUNT (0x43) and ENF_TAG_DAC_PIN_NAMES (0x44)",
     "firmware/enf/enf.h",
     "#define ENF_TAG_DAC_COUNT      0x43",
     None),
    ("R180", "Signal Lab 5-mode ChartViewCombo with real-time retained playback switching + DAC gating",
     "OcsFFT_Solution/src/OcsFFT.App/Views/SignalLabWindow.xaml",
     "All 3 (CH1 + CH2 + Math)",
     None),
    ("R180", "Unified 26-slot MSO chart (4 Analog + 16 Digital capacity + 6 Math + X/Y cursors)",
     "OcsFFT_Solution/src/OcsFFT.Charting/Views/MsoUnifiedChart.xaml.cs",
     "public partial class MsoUnifiedChart : UserControl",
     None),
    ("R180", "Dynamic cross-domain MSO math & delta-impact analytics engine",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoMathEngine.cs",
     "public static MsoMathResult Evaluate(",
     None),
    ("R180", "Logic Analyzer 1-pass bitwise EdgesOfAll + SetCaptureSegments NaN seam break + compact Quick Bar",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "LogicFilter.EdgesOfAll(",
     None),
    ("R180a", "SelfTestCases DeviceCapabilities.DacPinNames uses List<string> (fixes CS0029)",
     "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
     "DacPinNames = new List<string> { \"PA4\", \"PA5\" }",
     "DacPinNames = new string[] { \"PA4\", \"PA5\" }"),
    ("R180a", "MsoUnifiedChart uses ChartingBoot.SeriesAa without non-existent EnsureInitialised",
     "OcsFFT_Solution/src/OcsFFT.Charting/Views/MsoUnifiedChart.xaml.cs",
     "if (!ChartingBoot.SeriesAa)",
     "ChartingBoot.EnsureInitialised"),
    ("R181", "Core self-test GPT-F15 lock meter uses 16-lane segCap16 for lane 5 idle fast-path",
     "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
     "LaneMeasurementReport idleFast = LaneMeasurements.Measure(segCap16, 5, 0);",
     "LaneMeasurementReport idleFast = LaneMeasurements.Measure(segCap, 5, 0);"),
    ("R181", "Logic Analyzer LivePump snapshots WPF controls on UI thread + DigitalLaneChart sub-pixel rail alignment",
     "OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs",
     "Chart.Rendered += delegate { SyncRailToView(); };",
     None),
    ("R181", "Signal Lab lightweight 10-20 ms preview window + symmetrical 2x2 Switchboard + wall-clock Play/XY",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalLabDacPlanner.cs",
     "public static int ComputePreviewSampleCount(",
     None),
    ("R181", "MSO sub-pixel badge baseline alignment + segmented 4-pod acquisition header & footer dock pod",
     "OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml",
     'x:Name="FloatingExpandDockButton"',
     None),
    ("R181", "Single-pass IEEE Std 181-2011 / IEEE 1057 / JEDEC JESD65B Measurement Suite engine",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/IeeePulseMetrics.cs",
     "public static IeeePulseReport Analyze(",
     None),
    ("R182", "Seam-aware LiveRecord/LogicFilter/LaneMeasurements + LA QuickGlitchButton & 3-mode DockWorkspaceBar",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicFilter.cs",
     "public static int[] BuildSeamIndexArray(",
     None),
    ("R182", "MSO per-channel/math dashed midline ((Max+Min)/2) + Snap Align Midlines + fine uV/mV/V/div step selector",
     "OcsFFT_Solution/src/OcsFFT.Charting/Views/MsoUnifiedChart.xaml.cs",
     "public void SetSlotMidlineVisible(",
     None),
    ("R182", "IEEE 181/1057/1241/2414 Welford/CycleRms/OLS-TIE/SINAD-ENOB + lower right-edge StudioDockRibbon",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/IeeePulseMetrics.cs",
     "public static IeeeSpectralReport AnalyzeSpectralQuality(",
     None),
    ("R182a", "SelfTestCases R182 LiveRecord.Append + LogicAnalyzer.Statistics/Edges CS1061 fix",
     "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
     "liveSeamRec.Append(burst, burst.Length);",
     "liveSeamRec.Push("),
    ("R182a", "cs_member_model VAR_NEW_DECL infers var x = new T() against CS1061",
     "tools/cs_member_model.py",
     "VAR_NEW_DECL = re.compile(",
     None),
    ("R183", "Firmware GET_INFO v2 advertises 7-pin Port H LA capability tags (0x45..0x47) & 65,504-sample 1-byte DMA",
     "firmware/enf/enf_stm32_port.c",
     "#define LA_PORT_SAMPLES_H1B 65504u",
     None),
    ("R183", "LogicLaws auto-detects connected board digital lanes & 65,504 single-port depth ceiling",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicLaws.cs",
     "public static int DetectedBoardLanes(DeviceCapabilities caps)",
     None),
    ("R183", "Signal Lab universal multi-layer arbitrary-kind mixer (SignalLayerRecipe + LayeredSampleSource)",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalRecipe.cs",
     "public sealed class SignalLayerRecipe",
     None),
    ("R183", "Digital Output motors start disarmed with explicit pin/timer/DMA safety allocator",
     "OcsFFT_Solution/src/OcsFFT.Core/Motion/MotorPlanner.cs",
     "public MotorAllocation AllocateExplicit(",
     None),
    ("R183", "IEEE 181/1057 zero-phase filtfilt DSP conditioning, 4-param matrix sine-fit, settling & dual-channel phase/skew",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/IeeePulseMetrics.cs",
     "public static IeeeSineFitReport AnalyzeSineFit(",
     None),
    ("R183a", "SelfTestCases R183 uses SignalRecipe.Modulator/CarrierAmplitude/Depth, SignalLayerRecipe.Name, and PwmOutputInfo.PinCode/Channel/Flags",
     "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
     "new PwmOutputInfo { PinCode = 0x08, Timer = 1, Channel = 1, Flags = 0x18 }",
     "ModFreqHz"),
    ("R183a", "cs_member_model validates object initializers against CS0117 unknown members and CS0200 read-only properties",
     "tools/cs_member_model.py",
     "def _object_initializer_problems_in_text(",
     None),
    ("R183b", "MeasurementSuiteWindow ResolveReferenceWave reads ScopeTapHub.Current + ScopeTapHub.Channels[ch].SnapshotLatest",
     "OcsFFT_Solution/src/OcsFFT.App/Views/MeasurementSuiteWindow.xaml.cs",
     "int got = ScopeTapHub.Channels[ch].SnapshotLatest(buf);",
     "_tap.Snapshot("),
    ("R183b", "cs_member_model resolves qualified Outer.Inner declarations, method parameter scopes, and closed BCL interfaces",
     "tools/cs_member_model.py",
     "KNOWN_BCL_INTERFACES = {",
     None),
    ("R184", "End-to-End Hardware Calibration Engine (CalTable + VREFINT + .enfcal FNV-1a-64) exists in OcsFFT.Core",
     "OcsFFT_Solution/src/OcsFFT.Core/Calibration/HardwareCalibration.cs",
     "public sealed class CalTable",
     None),
    ("R184", "Bidirectional SignalLabWindow <-> ArbWaveEditorWindow waveform table hand-off",
     "OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs",
     "public void LoadExternalWave(",
     None),
    ("R184a", "HardwareCalibration.EnfCalFile uses Json.Read + Dicts.As* + G12 cross-runtime hash",
     "OcsFFT_Solution/src/OcsFFT.Core/Calibration/HardwareCalibration.cs",
     "Dicts.AsDouble(d, \"nominal_vref_v\"",
     "Json.ReadObject"),
    ("R184a", "SelfTestCases R184 uses ToneRecipe + Json.Write spacing",
     "OcsFFT_Solution/src/OcsFFT.Core/SelfTest/SelfTestCases.cs",
     "new ToneRecipe { FrequencyHz = 1000.0, Amplitude = 1.0, Shape = WaveShape.Sine }",
     "ToneComponent"),
    ("R184a", "ArbWaveEditorWindow LoadExternalWave/Pair call 2-arg ArbEditStack.Push",
     "OcsFFT_Solution/src/OcsFFT.App/Views/ArbWaveEditorWindow.xaml.cs",
     "_undoA.Push(_chA.Table, \"load Signal Lab wave\")",
     "_undoA.Push(_chA.Table)"),
    ("R185", "Firmware Shared TIM6_TRGO 3-ADC synchronous pacing & DMA_CIRCULAR Logic Stream (0x21/0x22/0x52)",
     "firmware/enf/enf.h",
     "ENF_CMD_LOGIC_STREAM_ARM",
     None),
    ("R185", "MSO Inverse Signal Peeler & Demod Studio (12-mode phase-locked AM/FM/Tone/Wiener/filtfilt/Costas)",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoSignalPeeler.cs",
     "public static class MsoSignalPeeler",
     None),
    ("R185", "LogicAnalyzerWindow circular-DMA gapless live streaming + PrepareLiveViewport single-pass emit",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "board.TryArmLogicStream(",
     None),
    ("R185", "Calibrated STM32H743 HardwareSweepRunner for FRA Bode & LCR Impedance analyzers",
     "OcsFFT_Solution/src/OcsFFT.App/Services/HardwareSweepRunner.cs",
     "public static HardwareSweepCapture RunCalibratedSweep(",
     None),
    ("R185", "EyeJitterWindow CDR auto-bitrate lock, Dual-Dirac RJ/DJ/TJ(1e-12), and interactive heatmap pan/zoom",
     "OcsFFT_Solution/src/OcsFFT.App/Views/EyeJitterWindow.xaml.cs",
     "JitterClockRecovery.DecomposeDualDirac(",
     "Enf.OcsFFT.Core.Logic"),
    ("R186", "Firmware Hardware Double-Buffer LA + .sdram RLE Queue + Autonomous UDP EvLogicStream (0x06 / 0x59)",
     "firmware/enf/enf_stm32_port.c",
     "HAL_DMAEx_MultiBufferStart(",
     None),
    ("R186", "Firmware Zero-Loss 384 KB .sdram ADC Staging Ring + Non-Destructive UDP TX Hold",
     "firmware/enf/enf_stream.c",
     "dev->pack_pos = n;",
     None),
    ("R186", "Host 16 MB UDP Socket + EvLogicStream Parser + WaitDequeueLogicStreamPush",
     "OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs",
     "public ushort[] WaitDequeueLogicStreamPush(",
     None),
    ("R186", "Capture-Grade VARPRO Joint Harmonic Gram + 8th-Order Zero-Phase FiltFiltButterworth4 MSO Peeler",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoSignalPeeler.cs",
     "public static double[] FiltFiltButterworth4(",
     None),
    ("R186a", "EnfDevice.Logic WaitDequeueLogicStreamPush parses up to 340 UDP pairs and reads blk.Header.First",
     "OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs",
     "LogicBlock.Parse(ev.BlockBytes, LogicBlock.MaxStreamPairs)",
     "FirstIndex"),
    ("R186a", "EyeJitterWindow Port H reads packed lanes 0..6 without nonexistent IsPortHSinglePortLogic",
     "OcsFFT_Solution/src/OcsFFT.App/Views/EyeJitterWindow.xaml.cs",
     "uint mask = 1u << Math.Min(15, laneIdx);",
     "IsPortHSinglePortLogic"),
    ("R186a", "cs_member_model resolves multi-hop .M1.M2 chains and var method return types",
     "tools/cs_member_model.py",
     "def _walk_chained_hops(",
     None),
    ("R186b", "MixedSignalWindow OnLoadPeelerCompositeDemo stops _liveTimer inline without nonexistent StopLiveMso",
     "OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs",
     "MsoChart.SetViewportRange(0.0, 0.016, MsoUnifiedChart.DefaultYMinDiv, MsoUnifiedChart.DefaultYMaxDiv);",
     "StopLiveMso"),
    ("R186b", "MixedSignalWindow calls MsoUnifiedChart.SetViewportRange (fixes CS1061 SetViewWindow)",
     "OcsFFT_Solution/src/OcsFFT.App/Views/MixedSignalWindow.xaml.cs",
     "MsoChart.SetViewportRange(0.0, 0.016, MsoUnifiedChart.DefaultYMinDiv, MsoUnifiedChart.DefaultYMaxDiv);",
     "MsoChart.SetViewWindow"),
    ("R186b", "cs_member_model enforces per-type XAML UserControl member/arity + whole-solution unqualified CS0103 guard",
     "tools/cs_member_model.py",
     "WPF_CONTROL_BASES = {",
     None),
    ("R187", "EnfDeviceSelfTest R186a frame uses flags=0 without timestamp mismatch",
     "OcsFFT_Solution/src/OcsFFT.Transport/EnfDeviceSelfTest.cs",
     "EnfProtocol.StreamHeader(0, 0, 100),",
     "EnfProtocol.StreamHeader(0, 1, 99),"),
    ("R187", "STM32H743 LA DMA uses Direct Mode <=2 MS/s and atomic NDTR==0 bank-wrap wpos",
     "firmware/enf/enf_stm32_port.c",
     "#define LA_DIRECT_MAX_RATE 2000000u",
     None),
    ("R187", "LogicBlock.BuildConfig supports maxPerf=true (20 MS/s + TLV 0x58) and EnfDevice restores DAC on MaxPerf exit",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicBlock.cs",
     "int groups, bool maxPerf)",
     None),
    ("R187", "LogicAnalyzerWindow locks STM32H743 to 7 Port H lanes and disables Port D",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "private int _liveGroups = LogicLaws.GroupH;",
     "private int _liveGroups = 3;"),
    ("R188", "MsoSignalPeeler parametric AM sideband Gram + Viterbi-Oblique ASK/BPSK peeler + AutoEstimateCarrierAndMod",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoSignalPeeler.cs",
     "public static bool AutoEstimateCarrierAndMod(",
     None),
    ("R188", "MsoUnifiedChart ResetMathSlot & MixedSignalWindow downstream SourceASlot re-link on card removal",
     "OcsFFT_Solution/src/OcsFFT.Charting/Views/MsoUnifiedChart.xaml.cs",
     "public void ResetMathSlot(int mathIndex)",
     None),
    ("R188", "SignalRecipe BaseEnabled mute law & SignalLabDacPlanner 512-cycle CombineHarmonically closure",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/SignalLabDacPlanner.cs",
     "for (int k = 1; k <= 512; k++)",
     "for (int k = 1; k <= 24; k++)"),
    ("R188", "LogicAnalyzerWindow Live-Zoom preservation (LastUserViewChangeWasPan) & async cancelable StartAsyncBoardCapture",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "private void StartAsyncBoardCapture(int depth)",
     None),
    ("R188a", "MsoSignalPeeler Radix-2 Welch spectrum + RefineClockedGateSlots & 5-arg SignalLabDacPlanner.Plan in SelfTestCases",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/MsoSignalPeeler.cs",
     "private static double[] ComputeHannWelchSpectrum(",
     None),
    ("R189", "LA QuickChannelStrip + Masked RLE 0x5A + Armed Port H D0..D6 Trigger + 11-Protocol DMA Encoders",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml",
     'x:Name="QuickChannelStrip"',
     None),
    ("R189b", "Zero-error 11-protocol encoder round-trip (SpiPattern spb=2, Philips I2S, Manchester resync, Modbus t3.5) + Timed TX Queue & Repeat Rate",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/ProtocolEncoderEngine.cs",
     "public static CompiledProtocolPlan CompileWithTiming(",
     "SpiPattern.ToWords(tx, 1,"),
    ("R190", "Cycle-accurate encoder Reference Clock + bit/cycle spans + responsive command queue + four external front-end design sheets",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/ProtocolEncoderEngine.cs",
     "public sealed class ProtocolBitCell",
     None),
    ("R174.8", "the measurement table follows the live door",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "_liveRecord.LatestContiguous(LiveViewSamples)", None),
    ("R174.8", "the live tick re-measures the table",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "FillLaneStatistics();   // R174.8: the table rides the live window too", None),
    ("R174.7", "a view change re-emits every lane from the new window",
     "OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs",
     "for (int lane = 0; lane < LaneCount; lane++)", None),
    ("R174.7", "the chart's X window is the record's own span",
     "OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs",
     "double spanSeconds = t0 + (n - 1) * dt;", None),
    ("R174.6", "the glass box measures with the table's own law",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/LaneMeasurements.cs",
     "public static LaneMeasurementReport MeasureRange(LogicCapture capture, int lane,", None),
    ("R174.6", "the card calls it (one law, two views)",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "LaneMeasurements.MeasureRange(source, lane, i0, i1)", None),
    ("R174.5", "the per-lane measurement table has one law and one file",
     "OcsFFT_Solution/src/OcsFFT.Core/Capture/LaneMeasurementExport.cs",
     "LaneMeasurements.Measure(capture, lane)", None),
    ("R174.5", "the table measures only the lanes that are read",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "if (lane < shown.Length && !shown[lane]) continue;", None),
    ("R174.4", "the analyzer's rate is the user's, not a constant",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "private double _captureRate = 1000000.0;", "private const double Fs = 1000000.0;"),
    ("R174.3", "the lane page reaches both exports",
     "OcsFFT_Solution/src/OcsFFT.Core/Capture/LogicCsvExport.cs",
     "public static int SaveRunLength(string path, LogicCapture capture, bool[] laneMask)", None),
    ("R174.3", "the pattern's own arithmetic has one home",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/PatternTruth.cs",
     "facts.UpdateHz = facts.CarrierHz;", None),
    ("R174.2", "the per-lane noise filter has ONE home in Core",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/LogicFilter.cs",
     "public static uint[] Apply(uint[] words, int laneCount, int[] minSamples, out int suppressed)", None),
    ("R174.2", "one publish door applies the lane page",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "uint[] shown = LogicFilter.Apply(words, ChannelCatalog.DigitalInputCount,", None),
    ("R174.1", "the pooled block ends INSIDE the range (his unsorted-series crash)",
     "OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs",
     "int eEnd = Math.Min(e, w1) - 1;", "Math.Min(e, w1) * dt"),
    ("R174.1", "the live paint lands at the samples' own absolute time",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "LaneChart.ShowCapture(tail, rate, t0);", None),
    ("R174.1", "the settle wait is abortable (his stop in 20 ms, not 4 s)",
     "OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs",
     "private static void SettleSleep(int ms, Func<bool> abort)", None),
    ("R174", "the repeats control multiplies a DESIGN UNIT (one home in Core)",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/PreviewDensity.cs", "public static long DesignUnit(", None),
    ("R174", "the window is exactly `periods` copies (the R152 stretch is gone)",
     "OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.xaml.cs",
     "double windowTicks = unitTicks * PreviewPeriods();", "Math.Ceiling(windowTicks / loopTicks)"),
    ("R174", "the pooled paint ends each block on its own level (no diagonal)",
     "OcsFFT_Solution/src/OcsFFT.Charting/Views/DigitalLaneChart.xaml.cs",
     "pointCount += blocks * 3;", None),
    ("R173", "the preview signature hashes the WHOLE pattern table",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/PatternSignature.cs", "public static uint Of(double[] duties)", None),
    ("R173", "and the window uses it (length/first/last was the collision)",
     "OcsFFT_Solution/src/OcsFFT.App/Views/DigitalScopeWindow.xaml.cs", "PatternSignature.Text(r.PatternDuties)", "PatternDuties.Length - 1"),
    ("R173", "a pulse train clamps to what a table can hold (never a flat high lane)",
     "OcsFFT_Solution/src/OcsFFT.Core/Signals/PwmPatterns.cs", "Math.Min(param, Math.Max(1, points / 2))", None),
    ("R171.2", "the refusal carries the port's raw code to the host",
     "firmware/enf/enf_ctl.c", "b[1] = (uint8_t)((int8_t)dev->logic_refusal)", None),
    ("R171.2", "the H and D streams are separate codes (0x06 was four faults)",
     "firmware/enf/enf.h", "#define ENF_LOGIC_ERR_DMA_D_INIT", None),
    ("R171.2", "every candidate is taken from a clean handle (DeInit first)",
     "firmware/enf/enf_stm32_port.c", "(void)HAL_DMA_DeInit(h);", None),
    ("R171.2", "a stream that still refuses is skipped (not one name cast in stone)",
     "firmware/enf/enf_stm32_port.c", "for (i = 0; i < la_cand_n && la_dma_h_on == 0u; i++)", None),
    ("R171.2", "the host names the failing call instead of a bare status",
     "OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs",
     "DescribeArmRefusal", None),
    ("R171b", "no DMA handle touches Instance directly (void * on the H7)",
     "firmware/enf/enf_stm32_port.c", "la_stream_clear_enable(&la_dma_d);", "Instance->CR"),
    ("R171b", "a closed decoder dock gives the chart its width",
     "OcsFFT_Solution/src/OcsFFT.App/Views/LogicAnalyzerWindow.xaml.cs",
     "DecodeColumn.Width = open", None),
    ("R164", "the duplicate ReadU32 helper is gone",
     "OcsFFT_Solution/src/OcsFFT.Transport/EnfDevice.Logic.cs",
     "private static EnfLogicEcho ParseLogicEcho", "public static uint ReadU32"),
]

VERSION_NEEDLE = re.compile(r"<Version>([0-9.]+)</Version>")


def read(path):
    try:
        return open(path, encoding="utf-8-sig", errors="replace").read()
    except OSError:
        return None


def git(root, *args):
    try:
        out = subprocess.run(["git", "-C", root] + list(args),
                             capture_output=True, text=True, timeout=20)
        return out.stdout.strip() if out.returncode == 0 else None
    except Exception:
        return None


def check(root):
    report = {"root": os.path.abspath(root), "problems": [], "markers": []}
    report["branch"] = git(root, "rev-parse", "--abbrev-ref", "HEAD")
    report["head"] = git(root, "rev-parse", "--short", "HEAD")
    report["dirty"] = bool(git(root, "status", "--porcelain"))

    csproj = read(os.path.join(root, "OcsFFT_Solution", "src", "OcsFFT.App",
                               "OcsFFT.App.csproj"))
    m = VERSION_NEEDLE.search(csproj or "")
    report["version"] = m.group(1) if m else None
    if report["version"] is None:
        report["problems"].append("the app version could not be read (is this the "
                                  "repository root?)")

    for round_name, why, rel, must_have, must_not in MARKERS:
        text = read(os.path.join(root, rel.replace("/", os.sep)))
        if text is None:
            report["markers"].append((round_name, rel, "FILE MISSING", why))
            report["problems"].append("%s: %s is missing" % (round_name, rel))
            continue
        if must_have not in text:
            report["markers"].append((round_name, rel, "MISSING", why))
            report["problems"].append("%s: this checkout does not carry %s (%s)"
                                      % (round_name, round_name, why))
            continue
        if must_not and must_not in text.replace(must_have, ""):
            report["markers"].append((round_name, rel, "OLD LINE STILL THERE", why))
            report["problems"].append("%s: the old line %r is still present" % (round_name, must_not))
            continue
        report["markers"].append((round_name, rel, "OK", why))
    return report


def main(argv):
    root = DEFAULT_ROOT
    for i, arg in enumerate(argv):
        if arg == "--root" and i + 1 < len(argv):
            root = argv[i + 1]
        elif arg.startswith("--root="):
            root = arg.split("=", 1)[1]
    report = check(root)

    print("checkout : %s" % report["root"])
    print("branch   : %s" % (report["branch"] or "(not a git checkout / git missing)"))
    print("HEAD     : %s%s" % (report["head"] or "(unknown)",
                               "  [uncommitted changes]" if report["dirty"] else ""))
    print("version  : %s" % (report["version"] or "(unknown)"))
    print("-" * 72)
    for round_name, rel, state, why in report["markers"]:
        print("%-6s %-12s %s" % (round_name, state, rel))
        if state != "OK":
            print("       %s" % why)
    print("-" * 72)
    if report["problems"]:
        print("VERDICT: STALE CHECKOUT — this folder does not carry every round.")
        for problem in report["problems"]:
            print("  - %s" % problem)
        print("")
        print("Inspect the current branch and local changes before updating:")
        print("  git status --short --branch")
        print("  git log -1 --oneline")
        print("Keep or back up local changes and update only the intended branch;")
        print("do not discard work automatically. Then verify again before building.")
        return 1
    print("VERDICT: CURRENT — every round's marker is here; a build of this "
          "folder is a build of the fix.")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
