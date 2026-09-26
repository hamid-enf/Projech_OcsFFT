// =====================================================================
// ENF OcsFFT — Core / SelfTest / SelfTest.cs
// ---------------------------------------------------------------------------
// The in-app self-test runner. The core test suite lives inside the Core
// library so the application itself can run it (Tools -> Run self-test):
// industrial self-diagnostics, per the ENF brief ("a Test button that runs
// the tests so we can watch the behaviour"). The console test exe wraps
// the same suite and adds licensing/transport integration tests.
//
// Output goes through an Action<string> so both console and UI consumers
// receive the same live stream; results are also accumulated in a
// SelfTestResult (counts + failure labels).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core
{
    /// <summary>Outcome of a self-test run.</summary>
    public sealed class SelfTestResult
    {
        public int Passed;
        public int Failed;
        public List<string> Failures = new List<string>();

        public bool AllPassed
        {
            get { return Failed == 0; }
        }
    }

    public static class SelfTest
    {
        private static Action<string> _log;
        private static int _passed;
        private static int _failed;
        private static List<string> _failures;

        // R116d (ENF directive): the run-end FAILURES block — only the
        // failing lines (with their sections and details) so a human can
        // paste THAT back instead of the whole 1200-line log.
        private static string _section = "";
        private static string _failureBlockSection;
        private static List<string> _failureLines;

        /// <summary>
        /// Run the whole core self-test suite. Log lines are streamed to
        /// <paramref name="log"/> (never null-safe: a null delegate is fine).
        /// </summary>
        // R113 (E2.2): sections registered from OTHER assemblies (the App
        // composes them — Core itself never references those projects).
        // Registered by name: re-registering replaces, never duplicates.
        private static readonly object ExternalGate = new object();
        private static readonly List<KeyValuePair<string, Action>> Externals =
            new List<KeyValuePair<string, Action>>();

        public static void RegisterExternal(string name, Action run)
        {
            if (string.IsNullOrEmpty(name) || run == null)
            {
                throw new ArgumentException("External self-test sections need a name and a body.");
            }
            lock (ExternalGate)
            {
                for (int i = 0; i < Externals.Count; i++)
                {
                    if (Externals[i].Key == name)
                    {
                        Externals[i] = new KeyValuePair<string, Action>(name, run);
                        return;
                    }
                }
                Externals.Add(new KeyValuePair<string, Action>(name, run));
            }
        }

        public static SelfTestResult RunAll(Action<string> log)
        {
            _log = log ?? delegate(string s) { };
            _passed = 0;
            _failed = 0;
            _failures = new List<string>();
            _section = "";
            _failureBlockSection = null;
            _failureLines = new List<string>();

            _log("ENF OcsFFT — core self-test");
            _log("build " + BuildInfo.Tag);
            _log(new string('=', 60));

            // Each case class runs in its own guard: one crashing case must
            // never hide the results of the sections after it (round-17
            // lesson -- one uncaught .enfcap failure silenced a third of
            // the suite, including sections that had never run before).
            RunCase("Codec", CodecTests.Run);
            RunCase("Enums", EnumTests.Run);
            RunCase("Send history", HistoryTests.Run);
            RunCase("RxAggregator", AggregatorTests.Run);
            RunCase("TerminalBuffer", BufferTests.Run);
            RunCase("TerminalRenderer", RendererTests.Run);
            RunCase("CommandButton", CommandButtonTests.Run);
            RunCase("Profiles", ProfileTests.Run);
            RunCase("ConfigStore", ConfigTests.Run);
            RunCase("Stats", StatsTests.Run);
            RunCase("Performance", PerformanceTests.Run);
            RunCase("Signals/SignalGenerator", SignalGeneratorTests.Run);
            RunCase("Signals/shapes", SignalSourceTests.Run);
            RunCase("Capture", CaptureTests.Run);
            RunCase("CaptureRecorder", CaptureRecorderTests.Run);
            RunCase("Channels/recipes", DigitalAndRecipeTests.Run);
            RunCase("Scope", ScopeViewTests.Run);
            RunCase("Trigger", TriggerTests.Run);
            RunCase("FFT", FftTests.Run);
            RunCase("FFT editor", FftEditorTests.Run);
            RunCase("FFTA native", FftaNativeTests.Run);
            RunCase("STFT", FftStftTests.Run);
            RunCase("STFT streaming", StftStreamerTests.Run);
            RunCase("FFT export", FftExportTests.Run);
            RunCase("Arb editor", ArbWaveTests.Run);
            RunCase("Signal Lab v2", SignalLabV2Tests.Run);
            RunCase("Workbench shell", WorkbenchTests.Run);
            RunCase("Advanced triggers", AdvancedTriggerTests.Run);
            RunCase("Digital triggers", DigitalTriggerTests.Run);
            RunCase("Cursor math", CursorMathTests.Run);
            RunCase("Display modes", DisplayModeTests.Run);
            RunCase("DeepMeasure", DeepMeasureTests.Run);
            RunCase("Deep memory", DeepMemoryTests.Run);
            RunCase("Serial tap", SerialTapTests.Run);
            RunCase("Scope export", ScopeExportTests.Run);
            RunCase("Logic analyzer", LogicAnalyzerTests.Run);
            RunCase("UART decoder", UartTests.Run);
            RunCase("I2C decoder", I2cTests.Run);
            RunCase("SPI decoder", SpiTests.Run);
            RunCase("Pattern trigger", LogicTriggerTests.Run);
            RunCase("UX foundation", UxFoundationTests.Run);
            RunCase("Navigation model", NavigationModelTests.Run);
            RunCase("Streams/FrameCodec", FrameCodecTests.Run);
            RunCase("Streams/StreamSimulator", StreamSimulatorTests.Run);
            RunCase("Hardening/decoder fuzz", DecoderFuzzTests.Run);
            RunCase("Hardening/soak", SoakTests.Run);
            RunCase("Hardening/error-proofing", ErrorProofingTests.Run);
            RunCase("Hardening/responsiveness", ResponsivenessTests.Run);
            RunCase("Hardening/accuracy audit", AccuracyTests.Run);
            RunCase("Data/unified capture v2", UnifiedCaptureTests.Run);
            RunCase("Data/event database (E1.2)", EventDatabaseTests.Run);
            RunCase("Data/event timeline (E1.2)", TimelineModelTests.Run);
            RunCase("Math engine (E1.3)", MathEngineTests.Run);
            RunCase("Measurements (E1.4)", MeasurementTests.Run);
            RunCase("Data/history store (E1.5)", HistoryStoreTests.Run);
            RunCase("Data/segmented acquisition (E1.5)", SegmentedCollectorTests.Run);
            RunCase("Data/session container (E1.6)", SessionFileTests.Run);
            RunCase("Data/golden capture corpus (A2)", GoldenCorpusTests.Run);
            RunCase("Devices/acquisition border (E2.1)", DeviceBackendTests.Run);
            RunCase("Devices/stream bridge (R115)", DeviceBridgeTests.Run);
            RunCase("Automation/SCPI engine (E2.4)", ScpiTests.Run);
            RunCase("Protocols/search + auto-detect (E2.5)", ProtocolTests.Run);
            RunCase("Pass/fail engine (E3.1)", PassFailTests.Run);
            RunCase("Automation/test sequences (E3.2)", SequenceTests.Run);
            RunCase("Automation/HTML report (E3.3)", ReportTests.Run);
            RunCase("Automation/Python notebook (E3.4)", PythonNotebookTests.Run);
            RunCase("Exports/MATLAB mat (E3.5)", MatExportTests.Run);
            RunCase("Exports/VCD (E3.5)", VcdExportTests.Run);
            RunCase("Power/AC analysis (E4.1)", PowerAnalysisTests.Run);
            RunCase("Power/three-phase + Clarke-Park (E4.1)", PolyPhaseTests.Run);
            RunCase("Power/efficiency (E4.1)", EfficiencyTests.Run);
            RunCase("Power/Class C+D (E4.1)", PowerClassCDTests.Run);
            RunCase("Motor/tach + orders (E4.2)", MotorTests.Run);
            RunCase("Motor/order waterfall (E4.2)", MotorWaterfallTests.Run);
            RunCase("Can/DBC + decode (E4.3)", CanTests.Run);
            RunCase("Can/Event DB bridge (E4.3)", CanEventBridgeTests.Run);
            RunCase("Education/lab template + grader (E4.4)", EducationTests.Run);
            RunCase("Education/lab report card (E4.4)", LabReportTests.Run);
            RunCase("Audio/weighting + octave (E4.5)", AudioTests.Run);
            RunCase("Static I/O — virtual GPIO (D13)", StaticIoTests.Run);
            RunCase("Waveform rules — trigger & search (E4.7)", WaveformRulesTests.Run);
            RunCase("Scope triggers - streams, combo & zones (E4.7)", ScopeTriggerTests.Run);
            RunCase("Search & Mark - events on the timeline (E4.7)", SearchAndMarkTests.Run);
            RunCase("LA adoption - lane rules + measurements (E4.7)", LaneRulesTests.Run);
            RunCase("Decoder wave 1 - Modbus + parallel bus (E4.7)", ModbusTests.Run);
            RunCase("Decoder wave 1 - LIN + 1-Wire (E4.7)", LinOneWireTests.Run);
            RunCase("CAN from lanes - the wire-level bridge (E4.7)", CanWireTests.Run);
            RunCase("Decoder wave 2 - I2S + Manchester + SMBus (E4.7)", DecoderWave2Tests.Run);
            RunCase("The script host - C# scripting over SCPI (E3.7)", ScriptHostTests.Run);
            RunCase("Signal modulation family + list sweep (E4.7)", ModulationFamilyTests.Run);
            RunCase("Spectrum markers - prominence, deltas, hold (E4.7)", SpectrumMarkerTests.Run);
            RunCase("Sequence + burst - the playlist engine (E4.7)", SequenceBurstTests.Run);
            RunCase("Pulse + the arb library (E4.7)", PulseLibraryTests.Run);
            RunCase("Trigger-on-decode + console checksums (E4.7)", TriggerDecodeChecksumTests.Run);
            RunCase("The EMC pack - CISPR detectors, limit lines, channel math (E4.7)", EmcPackTests.Run);
            RunCase("PRBS + bandwidth noise + the harmonic editor (E4.7)", PrbsNoiseHarmonicTests.Run);
            RunCase("The frame dashboard - name=value channels (E4.7)", FrameDashboardTests.Run);
            RunCase("Dual-channel coherent output (E4.7)", DualChannelTests.Run);
            RunCase("Capture to AWG one-click replay (E4.7)", CaptureToRecipeTests.Run);
            RunCase("The mixed-signal view - one timebase (E4.7)", MixedSignalTests.Run);
            RunCase("The measurement suite - thresholds, histograms, logging (E4.7)", MeasurementSuiteTests.Run);
            RunCase("The digital pattern output - 16-lane instrument (E4.7)", PatternOutTests.Run);
            RunCase("The S1 completion - rise/fall-time + delay-by-events (E4.7)", S1CompletionTests.Run);
            RunCase("The trigger proof pack - the reference waveform + the golden fire table (E4.7)", TriggerProofTests.Run);
            RunCase("The average-hold trace function - the F-row closure (E4.7)", AverageHoldTests.Run);
            RunCase("The send/expect wire steps - the C-row closure (E4.7)", SendExpectTests.Run);
            RunCase("The XMODEM file transfer over the console (C4/E4.7)", XmodemTests.Run);
            RunCase("The expect-macros - captured responses as named values (C3/E4.7)", ExpectMacroTests.Run);
            RunCase("The trigger coupling - noise/HF reject (R180)", TriggerCouplingTests.Run);
            RunCase("The LA session container (L9/R180)", LaSessionFileTests.Run);
            RunCase("The dock layout store (R180)", DockLayoutTests.Run);
            RunCase("The multi-monitor containment math (R181)", ScreenMathTests.Run);
            RunCase("The video trigger - PAL/NTSC line sync (S7/R182)", VideoTriggerTests.Run);
            RunCase("The demo composite video source (R182b)", PalVideoSourceTests.Run);
            RunCase("The eye diagram + TIE jitter (S8/R183)", JitterAnalysisTests.Run);
            RunCase("The filter formula language (R185)", FilterFormulaTests.Run);
            RunCase("The mask actions (R186)", MaskActionTests.Run);
            RunCase("The decoder tail wave 1 - PS/2 + NEC-IR (R188)", DecoderTailTests.Run);
            RunCase("The decoder tail wave 2 - DMX512 + JTAG (R189)", DecoderTail2Tests.Run);
            RunCase("The small debt ledger, closed - the mask log rides the session (R190)", DebtLedgerTests.Run);
            RunCase("The FRA / Bode analyzer - the sine fit, gain and phase (R191)", FraAnalyzerTests.Run);
            RunCase("The measurement trend - per-cycle values vs index (R191)", TrendSeriesTests.Run);
            RunCase("CAN FD from lanes - the two-rate wire decoder (R192)", CanFdWireDecoderTests.Run);
            RunCase("The DMM face - the always-on meter (R192)", DmmAnalysisTests.Run);
            RunCase("The disk logger - long-duration CSV with rotation (R192)", DiskLoggerTests.Run);
            RunCase("Filter design - windowed FIR, RBJ biquads, b/a (R193)", FilterDesignTests.Run);
            RunCase("Correlation, coherence and cepstrum (R193)", CorrelationMathTests.Run);
            RunCase("The WAV container - write + read (R193)", WavFileTests.Run);
            RunCase("The spectrum presets - IP3, SNR, -3 dB width (R194)", SpectrumPresetsTests.Run);
            RunCase("The mask library + run statistics (R194)", MaskLibraryTests.Run);
            RunCase("The distortion suite - THD+N, SINAD, SFDR, IMD (R195)", DistortionMetricsTests.Run);
            RunCase("The jitter decomposition - RJ/PJ split (R195)", JitterDecompositionTests.Run);
            RunCase("The rainflow cycle count (R195)", RainflowTests.Run);
            RunCase("The impedance math - RLC, V/I, the model readout (R196)", ImpedanceTests.Run);
            RunCase("The Morlet scalogram (R196)", CwtTests.Run);
            RunCase("The I2C/SPI packet builders - the round trips (R196)", PacketPatternTests.Run);
            RunCase("The spectrum mask (R197)", SpectrumMaskTests.Run);
            RunCase("The room-acoustics metrics - Schroeder (R197)", RoomAcousticsTests.Run);
            RunCase("The engineering unit formatter (R198)", EngineeringFormatTests.Run);
            RunCase("The digital modulation analysis (R200)", ModulationMathTests.Run);
            RunCase("The stepped-distortion campaign (R201)", SteppedDistortionTests.Run);
            RunCase("The speech transmission index (R202)", SpeechIntelligibilityTests.Run);
            RunCase("The Thiele-Small identification (R203)", ThieleSmallTests.Run);
            RunCase("The Rub & Buzz detector (R204)", RubAndBuzzTests.Run);
            RunCase("The PSK/APSK modulation families (R205)", PskApskTests.Run);
            RunCase("The run-until campaign engine (R206)", RunUntilTests.Run);
            RunCase("The mask run-until campaign (R207)", MaskRunCampaignTests.Run);
            RunCase("The output rack (R212/SL-1)", OutputRackTests.Run);
            RunCase("Power/compliance gate (E4.1)", PowerComplianceTests.Run);
            RunCase("Power/IoT profiler (E3.6)", PowerProfilerTests.Run);

            // R113 (E2.2): the registered external sections (Licensing's
            // policy suite) run under the same per-case crash guard.
            List<KeyValuePair<string, Action>> externals;
            lock (ExternalGate)
            {
                externals = new List<KeyValuePair<string, Action>>(Externals);
            }
            foreach (KeyValuePair<string, Action> external in externals)
            {
                RunCase(external.Key, external.Value);
            }

            var result = new SelfTestResult
            {
                Passed = _passed,
                Failed = _failed,
                Failures = _failures
            };
            _log(new string('=', 60));
            _log("Core self-test — Passed: " + _passed + "   Failed: " + _failed);
            if (_failed > 0)
            {
                // R116d: the compact paste-back block (ENF directive — the
                // full log costs more tokens than the answer needs).
                _log(new string('=', 60));
                _log("FAILURES (" + _failed + ") — copy this block back instead of the whole log");
                foreach (string line in _failureLines) _log(line);
                _log(new string('=', 60));
            }
            return result;
        }

        // ------------------------------------------------------------------
        // Per-case isolation: one crashing case class must never hide the
        // results of the sections after it.
        // ------------------------------------------------------------------
        private static void RunCase(string name, Action run)
        {
            try
            {
                run();
            }
            catch (Exception ex)
            {
                Fail("UNCAUGHT in " + name, ex.ToString());
            }
        }

        // ------------------------------------------------------------------
        // Assert helpers (same semantics as the former console Program)
        // ------------------------------------------------------------------
        public static void Check(bool condition, string name, string detail = null)
        {
            if (condition)
            {
                _passed++;
                _log("  [PASS] " + name);
            }
            else
            {
                _failed++;
                _failures.Add(name);
                string line = "  [FAIL] " + name + (detail == null ? "" : " — " + detail);
                _log(line);
                RememberFailure(line);
            }
        }

        public static void CheckEqual<T>(T expected, T actual, string name)
        {
            bool equal = EqualityComparer<T>.Default.Equals(expected, actual);
            Check(equal, name, equal ? null : "expected <" + expected + "> got <" + actual + ">");
        }

        public static void CheckThrows<TException>(Action action, string name) where TException : Exception
        {
            try
            {
                action();
                Check(false, name, "no exception thrown");
            }
            catch (TException)
            {
                Check(true, name);
            }
            catch (Exception ex)
            {
                Check(false, name, "wrong exception: " + ex.GetType().Name);
            }
        }

        public static void Fail(string name, string detail)
        {
            _failed++;
            _failures.Add(name);
            string line = "  [FAIL] " + name + " — " + detail;
            _log(line);
            RememberFailure(line);
        }

        public static void Section(string title)
        {
            _section = title ?? "";
            _log("");
            _log("— " + title);
        }

        /// <summary>R116d: collect the failure line for the run-end block,
        /// prefixed by its section header the first time it appears.</summary>
        private static void RememberFailure(string line)
        {
            if (_failureBlockSection != _section)
            {
                _failureLines.Add("— " + _section);
                _failureBlockSection = _section;
            }
            _failureLines.Add(line);
        }
    }
}
