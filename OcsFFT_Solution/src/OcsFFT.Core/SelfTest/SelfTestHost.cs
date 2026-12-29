// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / SelfTestHost.cs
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
using System.Diagnostics;
using System.Text;

namespace Enf.OcsFFT.Core
{
    /// <summary>Outcome of a self-test run.</summary>
    public sealed class SelfTestResult
    {
        public int Passed;
        public int Failed;
        public List<string> Failures = new List<string>();

        /// <summary>R213: null = the master run; otherwise the section
        /// whose cases executed (the others were skipped).</summary>
        public string SectionFilter;

        /// <summary>All skipped cases, including section filters and product-scope exclusions.</summary>
        public int SkippedCases;
        public int SectionFilteredCoreCases;
        public int ScopeDeferredCoreCases;

        /// <summary>The workbench sections the run registered (core).</summary>
        public List<string> SectionsSeen = new List<string>();

        public bool AllPassed
        {
            get { return Failed == 0; }
        }
    }

    public static partial class SelfTestHost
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

        // R213 (the targeted run): every case declares its workbench
        // section; a filtered run executes only that section's cases.
        // The Sections array is the canonical menu (the meta case pins
        // that a run's seen-sections sequence equals it exactly).
        public static readonly string[] Sections = new string[]
        {
            "Signal Lab", "Oscilloscope", "FFT & spectrum",
            "Logic analyzer & decoders", "CAN bus", "Power & machines",
            "Audio & acoustics", "RF, modulation & FRA", "Automation",
            "Console & serial", "Capture & session", "Platform & system",
            "Sequencer",
            // R297: the Circuit Lab 3D. Its subject is the ONE circuit graph
            // and the solver built on it -- a domain, not an instrument -- so it
            // sits with the domains, before the R286 instrument section that has
            // to stay last on purpose.
            CircuitLabSection,
            // The Power Lab: the 2D schematic sheet, its catalog and the
            // netlist builder — a domain like the Circuit Lab 3D's, before
            // the R286 instrument section that has to stay last on purpose.
            PowerLabSection,
            // Round-82: the active-fix gates — the currently failing RG/SW
            // family. The targeted run focuses here in seconds; the master
            // run carries both Power Lab cases.
            PowerLabErrorsSection,
            // R286 (his order): the simulated ENF board is its own section, so
            // a run of the simulator never requires the 9,000-case master
            // suite. It sits LAST because its subject is an INSTRUMENT, not a
            // measurement, and because a section header is the last thing a
            // reader wants inserted in the middle of a bench run.
            SimulatedBoardSection
        };

        /// <summary>R297: the Circuit Lab 3D section. Named in one place so
        /// the runner's filter, the window's combo and this array cannot drift
        /// apart -- the R286 section had exactly that defect once.</summary>
        public const string CircuitLabSection = "Circuit Lab 3D";

        /// <summary>The Power Lab section, named in one place: the runner's
        /// filter, the window's combo and the Sections array cannot drift
        /// apart (the R286 lesson).</summary>
        public const string PowerLabSection = "Power Lab";

        /// <summary>Round-82: the Power Lab active-fix section — the
        /// currently failing RG/SW family, split out of the master case
        /// so the targeted run (R213) exercises just the new gates in
        /// seconds instead of the ~29-minute master case. Gates
        /// graduate back into the master case once they hold on the
        /// owner build. Named in one place like its siblings.</summary>
        public const string PowerLabErrorsSection = "Power Lab errors";

        /// <summary>The R286 section's name, in one place: the App registers
        /// its battery with it, the window's combo lists it, and a static
        /// check pins that the string is spelled the same at all three.</summary>
        public const string SimulatedBoardSection = "Simulated ENF board";

        private static string _area = "";
        private static string _sectionFilter;
        private static int _skippedCases;
        private static int _coreSkippedCases;
        private static int _sectionFilteredCoreCases;
        private static int _scopeDeferredCoreCases;
        private static int _coreCasesSeen;
        private static List<string> _sectionsSeen = new List<string>();
        private static Dictionary<string, int> _casesPerSection =
            new Dictionary<string, int>();
        private static List<KeyValuePair<string, long>> _caseTimings =
            new List<KeyValuePair<string, long>>();

        // R113 (E2.2): sections registered from OTHER assemblies (the App
        // composes them — Core itself never references those projects).
        // Registered by name: re-registering replaces, never duplicates.
        // R213: an external declares its workbench section too.
        private sealed class ExternalCase
        {
            public readonly string Name;
            public readonly string Section;
            public readonly Action Run;

            public ExternalCase(string name, string section, Action run)
            {
                Name = name;
                Section = section;
                Run = run;
            }
        }

        private static readonly object ExternalGate = new object();
        private static readonly List<ExternalCase> Externals = new List<ExternalCase>();

        public static void RegisterExternal(string name, string section, Action run)
        {
            if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(section) || run == null)
            {
                throw new ArgumentException(
                    "External self-test sections need a name, a section and a body.");
            }
            lock (ExternalGate)
            {
                for (int i = 0; i < Externals.Count; i++)
                {
                    if (Externals[i].Name == name)
                    {
                        Externals[i] = new ExternalCase(name, section, run);
                        return;
                    }
                }
                Externals.Add(new ExternalCase(name, section, run));
            }
        }

        /// <summary>
        /// Run the core self-test suite. Log lines stream to
        /// <paramref name="log"/> (a null delegate is fine).
        /// R213: <paramref name="sectionFilter"/> = null runs the MASTER
        /// suite (the acceptance gate); a section name runs only that
        /// section's cases (the targeted run).
        /// </summary>
        public static SelfTestResult RunAll(Action<string> log, string sectionFilter = null)
        {
            _log = log ?? delegate(string s) { };
            _passed = 0;
            _failed = 0;
            _failures = new List<string>();
            _section = "";
            _failureBlockSection = null;
            _failureLines = new List<string>();
            _area = "";
            _sectionFilter = sectionFilter;
            _skippedCases = 0;
            _coreSkippedCases = 0;
            _sectionFilteredCoreCases = 0;
            _scopeDeferredCoreCases = 0;
            _coreCasesSeen = 0;
            _sectionsSeen = new List<string>();
            _casesPerSection = new Dictionary<string, int>();
            _caseTimings = new List<KeyValuePair<string, long>>();

            _log("ENF Instrument Studio — core self-test");
            _log("build " + BuildInfo.Tag);
            if (sectionFilter != null)
            {
                _log("section filter: '" + sectionFilter +
                    "' — the targeted run (R213); the master run is the All-sections pass");
            }
            _log(new string('=', 60));

            // R213: a filter that matches no section would silently run
            // ZERO checks — that must never look like a pass. Unknown
            // filter = loud failure with the valid menu.
            if (sectionFilter != null && Array.IndexOf(Sections, sectionFilter) < 0)
            {
                Fail("Unknown section filter '" + sectionFilter + "'",
                    "valid sections: " + string.Join(", ", Sections));
                var empty = new SelfTestResult
                {
                    Passed = _passed,
                    Failed = _failed,
                    Failures = _failures,
                    SectionFilter = sectionFilter
                };
                _log(new string('=', 60));
                _log("Core self-test — Passed: " + _passed + "   Failed: " + _failed);
                return empty;
            }

            // Each case class runs in its own guard: one crashing case must
            // never hide the results of the sections after it (round-17
            // lesson -- one uncaught .enfcap failure silenced a third of
            // the suite, including sections that had never run before).
            //
            // R213 (ENF directive — the targeted run): every case declares
            // its WORKBENCH SECTION; a filtered run executes only the
            // active section's cases. The full master run (filter null)
            // stays the acceptance gate for the console runner and the
            // section-close cards.
            Area("Signal Lab");
            RunCase("Signals/SignalGenerator", SignalGeneratorTests.Run);
            RunCase("Signals/shapes", SignalSourceTests.Run);
            RunCase("Channels/recipes", DigitalAndRecipeTests.Run);
            RunCase("Arb editor", ArbWaveTests.Run);
            RunCase("Signal Lab v2", SignalLabV2Tests.Run);
            RunCase("Synthetic full-rate MSO sideband integrity", MsoSidebandIntegrityTests.Run);
            RunCase("AM/DSB sidebands at Nyquist (R541)", AmSidebandNyquistTests.Run);
            RunCase("Signal Lab math contract (R544)", SignalLabMathContractTests.Run);
            RunCase("Sweep phase origin and decimal period (R545)", SweepPhaseOriginTests.Run);
            RunCase("Filtered noise RMS, fixed seed and window (R547)", FilteredNoiseRmsTests.Run);
            RunCase("Numeric boundary guards (R548)", NumericGuardContractTests.Run);
            RunCase("Loop seam law and table grid (R549)", LoopSeamLawTests.Run);
            RunCase("Amplitude glide and filter guards (R550)", AmplitudeGlideAndFilterGuardTests.Run);
            RunCase("Seam grid, best length and cycle guards (R552/R553)", SeamGridAndCycleGuardTests.Run);
            RunCase("Display formatters (R554)", StatsFormatTests.Run);
            RunCase("Sweep constructor guards (R555)", SweepConstructorGuardTests.Run);
            RunCase("Rate counter and output rack (R557)", RateCounterAndOutputRackTests.Run);
            RunCase("Signal Lab math battery (R559)", MathOpBatteryTests.Run);
            RunCase("Sweep battery (R560)", SweepBatteryTests.Run);
            RunCase("Seam and grid battery (R561)", SeamGridBatteryTests.Run);
            RunCase("Noise and filter battery (R562)", NoiseFilterBatteryTests.Run);
            RunCase("Format, counter and rack battery (R563)", FormatRackBatteryTests.Run);
            RunCase("Bulk contract battery (R564-R568)", BulkContractBatteryTests.Run);
            RunCase("DC offset default and samples (R571)", DcOffsetContractTests.Run);
            RunCase("Spectral line coherence (R573)", SpectrumSynthesizerCoherenceTests.Run);
            RunCase("Frame decoder accounting (R574)", FrameDecoderAccountingTests.Run);
            RunCase("Logic preset rates and export mask (R575)", LogicPresetLawTests.Run);
            RunCase("Pattern plan truth (R579)", PatternTruthLawTests.Run);
            RunCase("Deep measurement, masks and block compaction (R582)", DeepMaskBlockTests.Run);
            RunCase("Five fronts: cursors, table ops, patterns, continuation (R584)", FiveFrontBatteryTests.Run);
            RunCase("Live ingest triple buffer (R588)", LiveIngestBufferTests.Run);
            RunCase("Recorder write pump: pumped == direct (R667/B5)", RecorderWritePumpTests.Run);
            RunCase("Raw ADC journal: bit-exact signed codes (8-16 bit)", RawAdcJournalTests.Run);
            RunCase("Raw ADC capture: asynchronous ordered writer and refusal", RawAdcCapturePumpTests.Run);
            RunCase("Conditioned metric provenance (R646/MM-01, MM-06)", ConditionedMetricTests.Run);
            RunCase("Seam-safe decoded rows (R646/A-PC-06, B-7)", SeamSafeRowsTests.Run);
            RunCase("Runs that crossed a capture gap (R651/A-PC-09)", SeamRunsTests.Run);
            RunCase("Loop grid, period and seam spur (R647/SL-09, SL-17, SL-04)", LoopGridTests.Run);
            RunCase("Carrier lock on a long record (R647/MS-03, MS-11)", PeelerLockTests.Run);
            RunCase("Lock quality and the manufactured midpoint (R648/MS-07)", LockQualityTests.Run);
            RunCase("Squaring-loop lock quality (R649/MS-07)", CostasQualityTests.Run);
            RunCase("FM discriminator lock quality (R650/MS-07)", FmQualityTests.Run);
            RunCase("DeepRing loss accounting (R589)", DeepRingLossTests.Run);
            RunCase("Lossless capture (R742)", LosslessCaptureTests.Run);
            RunCase("Decimation group geometry (R591)", DecimationGeometryTests.Run);
            RunCase("Triggered decimation below the board floor (R593/C04)", TriggeredDecimationTests.Run);
            RunCase("Signal modulation family + list sweep (E4.7)", ModulationFamilyTests.Run);
            RunCase("Sequence + burst - the playlist engine (E4.7)", SequenceBurstTests.Run);
            RunCase("Pulse + the arb library (E4.7)", PulseLibraryTests.Run);
            RunCase("PRBS + bandwidth noise + the harmonic editor (E4.7)", PrbsNoiseHarmonicTests.Run);
            RunCase("Dual-channel coherent output (E4.7)", DualChannelTests.Run);
            RunCase("Capture to AWG one-click replay (E4.7)", CaptureToRecipeTests.Run);
            RunCase("The digital pattern output - 16-lane instrument (E4.7)", PatternOutTests.Run);
            RunCase("The filter formula language (R185)", FilterFormulaTests.Run);
            RunCase("Filter design - windowed FIR, RBJ biquads, b/a (R193)", FilterDesignTests.Run);
            RunCase("DSP Lab - RC/RL/RLC HIL, Vivado Export & Verification, XFFT", DspLabTests.Run);
            RunCase("The output rack (R212/SL-1)", OutputRackTests.Run);
            RunCase("The speaker playback engine (R216/SL-2)", SpeakerPlaybackTests.Run);
            Area("Oscilloscope");
            RunCase("Planar acquisition primitives", NextGenAnalogEngineTests.Run);
            RunCase("Quick phase common-frequency sine fit", ScopeQuickPhaseTests.Run);
            RunCase("Scope", ScopeViewTests.Run);
            RunCase("Trigger", TriggerTests.Run);
            RunCase("Advanced triggers", AdvancedTriggerTests.Run);
            RunCase("Digital triggers", DigitalTriggerTests.Run);
            RunCase("Cursor math", CursorMathTests.Run);
            RunCase("Display modes", DisplayModeTests.Run);
            RunCase("DeepMeasure", DeepMeasureTests.Run);
            RunCase("Deep memory", DeepMemoryTests.Run);
            RunCase("Scope export", ScopeExportTests.Run);
            RunCase("Math engine (E1.3)", MathEngineTests.Run);
            RunCase("ERES offline block means and known discontinuities", EresFilterTests.Run);
            RunCase("Measurements (E1.4)", MeasurementTests.Run);
            RunCase("Waveform rules — trigger & search (E4.7)", WaveformRulesTests.Run);
            RunCase("Scope triggers - streams, combo & zones (E4.7)", ScopeTriggerTests.Run);
            RunCase("Zone trigger edge-case integrity (TRIG-Z38..Z45)", ZoneTriggerSafetyTests.Run);
            RunCase("Search & Mark - events on the timeline (E4.7)", SearchAndMarkTests.Run);
            RunCase("The mixed-signal view - one timebase (E4.7)", MixedSignalTests.Run);
            RunCase("The measurement suite - thresholds, histograms, logging (E4.7)", MeasurementSuiteTests.Run);
            RunCase("The S1 completion - rise/fall-time + delay-by-events (E4.7)", S1CompletionTests.Run);
            RunCase("The trigger proof pack - the reference waveform + the golden fire table (E4.7)", TriggerProofTests.Run);
            RunCase("Trigger feasibility diagnostics (F6)", TriggerFeasibilityTests.Run);
            RunCase("Parts Vault — electronics inventory, SI parser, resistor bands & BOM", PartsVaultTests.Run);
            RunCase("The trigger coupling - noise/HF reject (R180)", TriggerCouplingTests.Run);
            RunCase("The mask actions (R186)", MaskActionTests.Run);
            RunCase("The small debt ledger, closed - the mask log rides the session (R190)", DebtLedgerTests.Run);
            RunCase("The measurement trend - per-cycle values vs index (R191)", TrendSeriesTests.Run);
            RunCase("The DMM face - the always-on meter (R192)", DmmAnalysisTests.Run);
            RunCase("The disk logger - long-duration CSV with rotation (R192)", DiskLoggerTests.Run);
            RunCase("The mask library + run statistics (R194)", MaskLibraryTests.Run);
            Area("FFT & spectrum");
            RunCase("FFT", FftTests.Run);
            RunCase("Welch PSD and known discontinuities", WelchPsdTests.Run);
            RunCase("FFT editor", FftEditorTests.Run);
            RunCase("FFTA native", FftaNativeTests.Run);
            RunCase("STFT", FftStftTests.Run);
            RunCase("STFT streaming", StftStreamerTests.Run);
            RunCase("The acquisition provenance + spectrum eligibility (GPT-F05)", ProvenanceEligibilityTests.Run);
            RunCase("The teardown state machine (GPT-F06)", TeardownChainTests.Run);
            RunCase("The append point cap (GPT-F13)", AppendPointCapTests.Run);
            RunCase("The finite rate guards (GPT-F10)", NumericGuardTests.Run);
            RunCase("The custom window validation (GPT-F11)", StftWindowValidationTests.Run);
            RunCase("The metrics status law (GPT-F12)", FftMetricsStatusTests.Run);
            RunCase("The front-end provenance law (GPT-F14)", FrontEndProvenanceTests.Run);
            RunCase("The lock meter (GPT-F15)", LockMeterTests.Run);
            RunCase("The FFT/SFFT software parity (R240)", FftParityTests.Run);
            RunCase("The FFT full-parity closing set (R241)", FftFullParityTests.Run);
            RunCase("The board FFT readout guard (R711 / audit v2-5 C1)", BoardFftDcPocketTests.Run);
            RunCase("The live decode window bound (R712 / audit v2-3 C1)", LiveWindowBoundTests.Run);
            RunCase("Counted-warning ownership and the UART frame drop (R713 / audit v2-2 M-1, M-2)", CountedOwnershipTests.Run);
            RunCase("What the product says it drew, measured and refused (R714/R715 / audit v2 C/M1, C/M3, C/M4, E/M8)", ReportedBudgetTests.Run);
            RunCase("FFT export", FftExportTests.Run);
            RunCase("Spectrum markers - prominence, deltas, hold (E4.7)", SpectrumMarkerTests.Run);
            RunCase("The EMC pack - CISPR detectors, limit lines, channel math (E4.7)", EmcPackTests.Run);
            RunCase("The average-hold trace function - the F-row closure (E4.7)", AverageHoldTests.Run);
            RunCase("The spectrum presets - IP3, SNR, -3 dB width (R194)", SpectrumPresetsTests.Run);
            RunCase("The distortion suite - THD+N, SINAD, SFDR, IMD (R195)", DistortionMetricsTests.Run);
            RunCase("The Morlet scalogram (R196)", CwtTests.Run);
            RunCase("The spectrum mask (R197)", SpectrumMaskTests.Run);
            Area("Logic analyzer & decoders");
            RunCase("Logic analyzer", LogicAnalyzerTests.Run);
            RunCase("Agent v14 new LA regressions", AgentV14NewLogicTests.Run);
            RunCase("Logic Analyzer board profile and stored width", LogicBoardProfileTests.Run);
            RunCase("Gap length and the elapsed export axis (R647/B05)", GapAxisTests.Run);
            RunCase("UART decoder", UartTests.Run);
            RunCase("I2C decoder", I2cTests.Run);
            RunCase("SPI decoder", SpiTests.Run);
            RunCase("Pattern trigger", LogicTriggerTests.Run);
            RunCase("Deep-record decode planner (R603)", DeepDecodeTests.Run);
            RunCase("Digital wire: packed lanes and board decoders (R604)", DigitalWireTests.Run);
            RunCase("Decoder fleet on the board (R605)", DecoderFleetTests.Run);
            RunCase("Decode transport envelope (R606)", DecodeTransportTests.Run);
            RunCase("Hardening/decoder fuzz", DecoderFuzzTests.Run);
            RunCase("Protocols/search + auto-detect (E2.5)", ProtocolTests.Run);
            RunCase("LA adoption - lane rules + measurements (E4.7)", LaneRulesTests.Run);
            RunCase("Decoder wave 1 - Modbus + parallel bus (E4.7)", ModbusTests.Run);
            RunCase("Decoder wave 1 - LIN + 1-Wire (E4.7)", LinOneWireTests.Run);
            RunCase("Decoder wave 2 - I2S + Manchester + SMBus (E4.7)", DecoderWave2Tests.Run);
            RunCase("Trigger-on-decode + console checksums (E4.7)", TriggerDecodeChecksumTests.Run);
            RunCase("The LA session container (L9/R180)", LaSessionFileTests.Run);
            RunCase("The decoder tail wave 1 - PS/2 + NEC-IR (R188)", DecoderTailTests.Run);
            RunCase("The decoder tail wave 2 - DMX512 + JTAG (R189)", DecoderTail2Tests.Run);
            RunCase("The I2C/SPI packet builders - the round trips (R196)", PacketPatternTests.Run);
            Area("CAN bus");
            RunCase("Can/DBC + decode (E4.3)", CanTests.Run);
            RunCase("Can/DBC 64-bit and bounds", Can64Tests.Run);
            RunCase("Can/DBC standard multiplexing", CanMultiplexTests.Run);
            RunCase("Can/Event DB bridge (E4.3)", CanEventBridgeTests.Run);
            RunCase("CAN from lanes - the wire-level bridge (E4.7)", CanWireTests.Run);
            RunCase("CAN FD from lanes - the two-rate wire decoder (R192)", CanFdWireDecoderTests.Run);
            Area("Power & machines");
            RunCase("Power/AC analysis (E4.1)", PowerAnalysisTests.Run);
            RunCase("Power/three-phase + Clarke-Park (E4.1)", PolyPhaseTests.Run);
            RunCase("Power/efficiency (E4.1)", EfficiencyTests.Run);
            RunCase("Power/Class C+D (E4.1)", PowerClassCDTests.Run);
            RunCase("Motor/tach + orders (E4.2)", MotorTests.Run);
            RunCase("Motor/order waterfall (E4.2)", MotorWaterfallTests.Run);
            RunCase("The rainflow cycle count (R195)", RainflowTests.Run);
            RunCase("Power/compliance gate (E4.1)", PowerComplianceTests.Run);
            RunCase("Power/IoT profiler (E3.6)", PowerProfilerTests.Run);
            RunCase("Power/manual switching-window integration", SwitchingPowerTests.Run);
            RunCase("Power/AC cooperative cancellation", AcPowerCancellationTests.Run);
            RunCase("Power/profiler cooperative cancellation and bounded trace", ProfilerCancellationTests.Run);
            Area("Audio & acoustics");
            RunCase("Audio/weighting + octave (E4.5)", AudioTests.Run);
            RunCase("The WAV container - write + read (R193)", WavFileTests.Run);
            RunCase("The room-acoustics metrics - Schroeder (R197)", RoomAcousticsTests.Run);
            RunCase("The stepped-distortion campaign (R201)", SteppedDistortionTests.Run);
            RunCase("The speech transmission index (R202)", SpeechIntelligibilityTests.Run);
            RunCase("The Thiele-Small identification (R203)", ThieleSmallTests.Run);
            RunCase("The Rub & Buzz detector (R204)", RubAndBuzzTests.Run);
            Area("RF, modulation & FRA");
            RunCase("The eye diagram + TIE jitter (S8/R183)", JitterAnalysisTests.Run);
            RunCase("The FRA / Bode analyzer - the sine fit, gain and phase (R191)", FraAnalyzerTests.Run);
            RunCase("Correlation, coherence and cepstrum (R193)", CorrelationMathTests.Run);
            RunCase("The jitter decomposition - RJ/PJ split (R195)", JitterDecompositionTests.Run);
            RunCase("The impedance math - RLC, V/I, the model readout (R196)", ImpedanceTests.Run);
            RunCase("LCR divider transfer, conditioning and numeric range", ImpedanceDividerTests.Run);
            RunCase("One-port Touchstone export from impedance", TouchstoneOnePortTests.Run);
            RunCase("The digital modulation analysis (R200)", ModulationMathTests.Run);
            RunCase("The PSK/APSK modulation families (R205)", PskApskTests.Run);
            RunCase("RF Aref High-F Guards (Aref isolated, <1s)", RfArefHighFreqTests.Run);
            RunCase("RF audit numerical regressions", RfAuditRegressionTests.Run);
            // Round الف: the 52 audit rows that carried no "fixed" marker. Each
            // check below re-asserts the audit's own stated criterion against
            // the live engine, so a genuine fix is proven and a regression is
            // caught by the suite instead of by a customer.
            RunCase("RF audit closure (no-marker rows)", RfAuditClosureTests.Run);
            RunCase("RF Touchstone/TDR/zero-IF audit regressions", RfTouchstoneAuditTests.Run);
            RunCase("RF measurement record / GUM uncertainty", RfUncertaintyTests.Run);
            RunCase("RF VNA: error models + DAC/ADC measurement engine", RfVnaTests.Run);
            RunCase("RF VNA sweep axis (linear/log/segmented, seams, gaps)", RfVnaSweepAxisTests.Run);
            RunCase("RF VNA sweep type (log axis, unverified fallback, segmented refusal)", VnaSweepTypeTests.Run);
            RunCase("RF VNA end to end (captures -> calibration -> file)", RfVnaEndToEndTests.Run);
            RunCase("RF VNA calibration profile (save/load/integrity)", RfVnaProfileTests.Run);
            RunCase("RF VNA charts (Smith scaling, loss axis, labels)", RfVnaChartTests.Run);
            RunCase("RF VNA time gating (delay isolation, taper, altered device)", RfVnaTimeGatingTests.Run);
            RunCase("RF VNA two-port 12-term calibration", RfVnaTwoPortTests.Run);
            RunCase("RF VNA TRL calibration (exact solve, phase rule, refusals)", RfVnaTrlTests.Run);
            RunCase("RF VNA design vs measurement comparison", RfVnaDesignCompareTests.Run);
            RunCase("RF curriculum: shipped labs load and grade", RfLabCurriculumTests.Run);
            RunCase("RF calibration uncertainty from the check standard", RfCalibrationUncertaintyTests.Run);
            RunCase("SCPI client: driving an external instrument", ScpiClientTests.Run);
            RunCase("VNA SCPI dialect: sequence, staleness, honest axes", VnaScpiDialectTests.Run);
            Area("Automation");
            RunCase("Automation/SCPI engine (E2.4)", ScpiTests.Run);
            RunCase("Pass/fail engine (E3.1)", PassFailTests.Run);
            RunCase("Automation/test sequences (E3.2)", SequenceTests.Run);
            RunCase("Automation/HTML report (E3.3)", ReportTests.Run);
            RunCase("Automation/Python notebook (E3.4)", PythonNotebookTests.Run);
#if NET10_0_OR_GREATER
            RunCase("The script host - C# scripting over SCPI (E3.7)", delegate
            {
                SelfTestHost.Section("The script host - C# scripting over SCPI (E3.7)");
                SelfTestHost.Check(true, "SKIPPED on net10.0 - the in-box CodeDom compiler does not exist on .NET; the Script Lab feature-flags off in migration stage A (docs/MIGRATION_NET10.md)");
            });
#else
            RunCase("The script host - C# scripting over SCPI (E3.7)", ScriptHostTests.Run);
#endif
            RunCase("The send/expect wire steps - the C-row closure (E4.7)", SendExpectTests.Run);
            RunCase("The expect-macros - captured responses as named values (C3/E4.7)", ExpectMacroTests.Run);
            RunCase("The run-until campaign engine (R206)", RunUntilTests.Run);
            RunCase("The mask run-until campaign (R207)", MaskRunCampaignTests.Run);
            RunCase("Sequencer/isolated 8G full (no full suite)", SequencerIsolatedTests.Run);
            RunCase("Sequencer/pro market 8G loop/branch/delay", SequencerProMarketTests.Run);
            Area("Console & serial");
            RunCase("Codec", CodecTests.Run);
            RunCase("Send history", HistoryTests.Run);
            RunCase("RxAggregator", AggregatorTests.Run);
            RunCase("TerminalBuffer", BufferTests.Run);
            RunCase("TerminalRenderer", RendererTests.Run);
            RunCase("CommandButton", CommandButtonTests.Run);
            RunCase("Profiles", ProfileTests.Run);
            RunCase("Serial tap", SerialTapTests.Run);
            RunCase("The frame dashboard - name=value channels (E4.7)", FrameDashboardTests.Run);
            RunCase("The XMODEM file transfer over the console (C4/E4.7)", XmodemTests.Run);
            Area("Capture & session");
            RunCase("Capture", CaptureTests.Run);
            RunCase("Analog capture gap metadata", CaptureGapLedgerTests.Run);
            RunCase("Lazy capture reader integrity", LazyCaptureIntegrityTests.Run);
            RunCase("Capture trigger seam integrity", FileTriggerIntegrityTests.Run);
            RunCase("Capture reference read integrity", ReferenceReadIntegrityTests.Run);
            RunCase("Capture snapshot read integrity", CaptureSnapshotIntegrityTests.Run);
            RunCase("Reference lifecycle read integrity", ReferenceLifecycleIntegrityTests.Run);
            RunCase("Capture seam-preserving trace projection", CaptureTraceProjectionTests.Run);
            RunCase("Capture verified sparse envelope", CaptureSparseEnvelopeTests.Run);
            RunCase("Capture pyramid safety", PyramidCaptureTests.Run);
            RunCase("Capture pyramid lifecycle", PyramidSlotTests.Run);
            RunCase("Capture pyramid query cancellation", PyramidQueryTests.Run);
            RunCase("Capture pyramid snapshot integrity", PyramidIntegrityTests.Run);
            RunCase("Capture file zoom selection", CaptureZoomRangeTests.Run);
            RunCase("CAP-R1 replay integrity", FileReplayIntegrityTests.Run);
            RunCase("CAP-A1 direct analysis integrity", AnalysisCaptureIntegrityTests.Run);
            RunCase("CAP-M1 MSO file integrity", MsoFileIntegrityTests.Run);
            RunCase("CAP-M2 MSO export integrity", MsoExportIntegrityTests.Run);
            RunCase("CAP-M3 MSO numeric integrity", MsoNumericIntegrityTests.Run);
            RunCase("CAP-M4 MSO timebase integrity", MsoTimebaseIntegrityTests.Run);
            RunCase("Synthetic MSO domain and decoder index integrity", DerivedDomainAndTriggerIntegrityTests.Run);
            RunCase("CAP-M5 MSO tap integrity", MsoTapIntegrityTests.Run);
            RunCase("CAP-M6 Live MSO numeric integrity", MsoLiveNumericIntegrityTests.Run);
            RunCase("CAP-M7 MSO depth planning", MsoDepthIntegrityTests.Run);
            RunCase("CAP-M8 MSO single-shot output span", MsoOutputSpanIntegrityTests.Run);
            RunCase("CAP-M9 MSO fresh request planning", MsoFreshCaptureIntegrityTests.Run);
            RunCase("CaptureRecorder", CaptureRecorderTests.Run);
            RunCase("Data/unified capture v2", UnifiedCaptureTests.Run);
            RunCase("Data/event database (E1.2)", EventDatabaseTests.Run);
            RunCase("Data/event timeline (E1.2)", TimelineModelTests.Run);
            RunCase("Data/history store (E1.5)", HistoryStoreTests.Run);
            RunCase("Data/segmented acquisition (E1.5)", SegmentedCollectorTests.Run);
            RunCase("Data/session container (E1.6)", SessionFileTests.Run);
            RunCase("Data/golden capture corpus (A2)", GoldenCorpusTests.Run);
            RunCase("Exports/MATLAB mat (E3.5)", MatExportTests.Run);
            RunCase("Scope session multi-stream logger", ScopeSessionLogTests.Run);
            RunCase("Scope logger durability/dual-channel/FFT audit", ScopeSessionAuditTests.Run);
            RunCase("Exports/VCD (E3.5)", VcdExportTests.Run);
            Area("Platform & system");
            RunCase("Enums", EnumTests.Run);
            RunCase("ConfigStore", ConfigTests.Run);
            RunCase("Stats", StatsTests.Run);
            RunCase("Performance", PerformanceTests.Run);
            RunCase("Workbench shell", WorkbenchTests.Run);
            RunCase("UX foundation", UxFoundationTests.Run);
            RunCase("Navigation model", NavigationModelTests.Run);
            RunCase("Streams/EnvelopePyramid (snapshot index)", EnvelopePyramidTests.Run);
            // R682 (F1): the live envelope index left its package and entered
            // the product this round. Its 25 reference laws run here, beside
            // the pyramid, exactly where the integration spec asked.
            RunCase("Streams/LiveEnvelopeIndex (render-cost law)", LiveEnvelopeIndexTests.Run);
            // R682 (F8 / X1): the flight recorder is the only instrument that
            // can describe a NATIVE death, because it writes before the fault
            // rather than after it. Its laws run here; the App installs it.
            RunCase("Diagnostics/FlightRecorder (the black box)", FlightRecorderTests.Run);
            RunCase("Streams/FrameCodec", FrameCodecTests.Run);
            RunCase("Streams/StreamSimulator", StreamSimulatorTests.Run);
            RunCase("Hardening/soak", SoakTests.Run);
            RunCase("Hardening/error-proofing", ErrorProofingTests.Run);
            RunCase("Hardening/responsiveness", ResponsivenessTests.Run);
            RunCase("Hardening/accuracy audit", AccuracyTests.Run);
            RunCase("Devices/acquisition border (E2.1)", DeviceBackendTests.Run);
            RunCase("Devices/stream bridge (R115)", DeviceBridgeTests.Run);
            RunCase("Devices/ADC sampling-time table (R278)", AdcSampleTimeTests.Run);
            RunCase("Automation/SCPI over TCP (R282at-B24)", ScpiTcpTests.Run);
            RunCase("Signal Lab/fault injection (R282at-B24)", FaultInjectionTests.Run);
            RunCase("Oscilloscope/setup & hold trigger (R282at-B24)", SetupHoldTests.Run);
            RunCase("Education/lab template + grader (E4.4)", EducationTests.Run);
            RunCase("Education/lab report card (E4.4)", LabReportTests.Run);
            RunCase("R691 — student journey (evidence rule, hand-in gate, offline card)", LabJourneyTests.Run);
            RunCase("Lab Expansion/Phase A (LX-01..04, LX-07)", LabExpansionPhaseATests.Run);
            RunCase("Lab Expansion/Phase B (LX-10..11)", LabExpansionPhaseBTests.Run);
            RunCase("Lab Expansion/Phase C (LX-12, LX-13, LX-05)", LabExpansionPhaseCTests.Run);
            RunCase("Lab Expansion/Phase D (LX-20..22)", LabExpansionPhaseDTests.Run);
            RunCase("Lab Expansion/Phase E & F (LX-30, LX-06, LX-14)", LabExpansionPhaseEFTests.Run);
            RunCase("The dock layout store (R180)", DockLayoutTests.Run);
            RunCase("The multi-monitor containment math (R181)", ScreenMathTests.Run);
            RunCase("The engineering unit formatter (R198)", EngineeringFormatTests.Run);
            // The canonical section order (R213) puts Sequencer LAST — after
            // Platform & system, before the meta case that validates the seen
            // sequence. The legacy suite had registered it between Automation and
            // Console & serial, which broke the R198 sequence check.
            Area("Sequencer");
            RunCase("Sequencer/isolated battery (standalone)", SequencerIsolatedTests.Run);
            RunCase("Sequencer/pro market isolated", SequencerProMarketTests.Run);
            // R297: the laboratory's own sections. Registered here, before the
            // externals and before the section-map case, so the map sees them.
            Area(CircuitLabSection);
            RunCase("analog package coverage selection and explicit skip accounting", CircuitLabReleaseScopeTests.Run);
            RunCase("the one graph (Phase 1 step 1)", CircuitGraphTests.Run);
            RunCase("the project document (Phase 1 step 2)", LabProjectTests.Run);
            RunCase("the linear solver (Phase 1 step 3)", DenseLuTests.Run);
            RunCase("MNA and the RC step (Phase 1 step 4)", MnaAssemblerTests.Run);
            RunCase("the diode and Newton (Phase 1 step 5)", NewtonSolverTests.Run);
            RunCase("AC, the series RLC and the DC sweep (Phase 1 step 6)", AcAnalysisTests.Run);
            RunCase("probe loading and the scope adapter (steps 7-8)", ProbeAndAdapterTests.Run);
            RunCase("the window and its registration (steps 9-10)", LabRegistrationTests.Run);
            RunCase("editing, and an inductor at DC", LabEditorTests.Run);
            RunCase("external audit refused edits ground merge and bounded history", ExternalAuditAtomicityTests.Run);
            RunCase("the chart plots what the analysis returned", LabChartDataTests.Run);
            RunCase("what to measure, on a circuit that is not the fixture", LabMeasurementTargetTests.Run);
            RunCase("part values, the palette and the builder", LabValueTests.Run);
            RunCase("workbench geometry and independent breadboard jumpers", WorkbenchBoardTests.Run);
            RunCase("assembly movement and atomic footprint insertion", BreadboardInsertionTests.Run);
            RunCase("complete placement search, physical clearance and honest markings", WorkbenchGeometryRegressionTests.Run);
            RunCase("explicit physical starters, connection inspection and owner bundles", LabStarterCircuitTests.Run);
            RunCase("four-channel DC supply regulation and protection", DcPowerSupplyTests.Run);
            RunCase("PSU reservoir energy, setpoint noise and transient trips", DcSupplyTransientOutputTests.Run);
            RunCase("four-channel generator waveforms and circuit response", LabSignalGeneratorTests.Run);
            RunCase("generator output capacitance and clock-indexed noise", GeneratorNonidealTests.Run);
            RunCase("persistent clock and resumable C/L trajectories", TransientSessionTests.Run);
            RunCase("nonideal passive equivalent networks and persistence", PassiveNetworkTests.Run);
            RunCase("resistor thermal mass, feedback and shared-clock state", ResistorThermalTests.Run);
            RunCase("bench scope loading, common returns and triggered frames", BenchScopeInstrumentTests.Run);
            RunCase("scope physical loading, receiver noise and ADC trigger path", ScopeReceiverTests.Run);
            RunCase("scope independent sample rate and time/div instrument timebase", ScopeIndependentTimebaseTests.Run);
            RunCase("movable bench instrument layout and migration", BenchInstrumentLayoutTests.Run);
            RunCase("studio appearance settings and repairing migration", StudioAppearanceSettingsTests.Run);
            RunCase("accepted electrical graphics, passive currents and bounded visual publications", BenchElectricalVisualTests.Run);
            RunCase("static DC graphics, exact checkpoint differences and presentation inventory", BenchElectricalCheckpointTests.Run);
            RunCase("original electrical publication dots, symbolic marker cadence and explicit cursors", BenchElectricalHistoryTests.Run);
            RunCase("explicit signed V/I limits on pinned original publications and coverage refusals", BenchObservationTests.Run);
            RunCase("reverse depletion constitutive storage and compiled varactor", DepletionStorageTests.Run);
            RunCase("four-terminal RGB branches, evidence and physical seating", RgbLedTests.Run);
            RunCase("independent PIN carrier control, passivity, transport and coupled AC", PinCarrierTests.Run);
            RunCase("PN diffusion storage, physical binding and original-step extraction", DiffusionStorageTests.Run);
            RunCase("coupled magnetic matrices, dynamics and complete multi-lead seating", MagneticAssemblyTests.Run);
            RunCase("extended junction conduction, terminal Jacobian and explicit carrier fixtures", JunctionExtensionTests.Run);
            RunCase("main physical operating controls, explicit harnesses and represented conservation", ProjectPhysicalOperationTests.Run);
            RunCase("main-project retained physical catalog, topology authority, persistence and publication", ProjectPhysicalTests.Run);
            RunCase("retained nonlinear charge/flux, electrothermal and independent junction laws", PhysicalConstitutiveTests.Run);
            RunCase("shared dynamic junction populations, spectral optics and original mutual winding fields", PhysicalJunctionDynamicTests.Run);
            RunCase("independent three-stage instrumentation, actual gain ports and frozen local loading", InstrumentationStageTests.Run);
            RunCase("independent dielectric absorption, thermal feedback and real barrier displacement", DielectricPackageTests.Run);
            RunCase("compliant relay pressure contacts, passive work split and solved thermal feedback", RelayPressureContactTests.Run);
            RunCase("independent IC evidence catalogs and signed linear pass startup/thermal node behavior", IntegratedCircuitLibraryTests.Run);
            RunCase("finite-pin general IC hybrid events, actual branch heat and accepted clock logic", GeneralIcHybridTests.Run);
            RunCase("independent ADC DAC and SPI SRAM state contracts", PeripheralIcTests.RunDigital, scopeDeferred: Enf.OcsFFT.Core.Lab.Domain.CircuitLabScope.AnalogOnly);
            RunCase("analog PWM and finite bridge state network and persistence contracts", PeripheralIcTests.RunAnalogPower);
            RunCase("analog PWM hysteresis protection and bridge dead-time boundary contracts", PeripheralPowerBoundaryTests.Run);
            RunCase("functional centered signal integration and retained-window boundary contracts", FunctionalSignalBoundaryTests.Run);
            RunCase("functional retained edit history and rejected-edit atomicity", FunctionalGraphHistoryTests.Run);
            RunCase("functional parameter evidence and source edit boundaries", FunctionalGraphParameterTests.Run);
            RunCase("functional time-grid actuation source and motor support boundaries", FunctionalGraphTimeGridTests.Run);
            RunCase("functional independent lead geometry and persistence boundaries", FunctionalGraphGeometryTests.Run);
            RunCase("physical assembly infrastructure-preserving graph edits", PhysicalAssemblyEditPreservationTests.Run);
            RunCase("assembly drive right-sided timeline and ramp boundaries", AssemblyDriveBoundaryTests.Run);
            RunCase("physical review archive authority and deterministic restoration", PhysicalReviewPackageTests.Run);
            RunCase("physical review manifest schema digest and artifact inventory", PhysicalPackageManifestTests.Run);
            RunCase("physical portable component persistence and strict construction fields", PhysicalComponentPersistenceTests.Run);
            RunCase("physical export evidence and reader-budget symmetry", PhysicalExportBoundaryTests.Run);
            RunCase("physical review archive byte and expansion budgets", PhysicalPackageBudgetTests.Run);
            RunCase("physical edit terminal ownership and finite placement boundaries", PhysicalEditBoundaryTests.Run);
            RunCase("physical edit history transaction and reentrancy boundaries", PhysicalHistoryBoundaryTests.Run);
            RunCase("physical route geometry edit reconciliation", PhysicalRouteEditTests.Run);
            RunCase("physical external schedule text and clock boundaries", PhysicalScheduleBoundaryTests.Run);
            RunCase("physical iterable inventory early refusal and disposal", PhysicalEnumerableBudgetTests.Run);
            RunCase("physical explicit harness parser and atomic application", PhysicalHarnessBoundaryTests.Run);
            RunCase("physical timing initial conditions and reference edits", PhysicalSettingsEditTests.Run);
            RunCase("physical retained part identity and endpoint refusal", PhysicalPartIdentityTests.Run);
            RunCase("physical wire route appearance and graph authority", PhysicalWireRouteBoundaryTests.Run);
            RunCase("physical body plane placement and terminal geometry", PhysicalGeometryBoundaryTests.Run);
            RunCase("physical merge split duplicate and group edits", PhysicalNetEditBoundaryTests.Run);
            RunCase("physical operating control and declared source support", PhysicalOperatingBoundaryTests.Run);
            RunCase("workbench potentiometer keyboard document edits", WorkbenchPotentiometerEditTests.Run);
            RunCase("workbench reviewed legacy workspace history capture", WorkspaceCaptureTests.Run);
            RunCase("workbench native drag baseline and preview isolation", NativeDragSessionTests.Run);
            RunCase("workbench dedicated native actuator and layer reserves", NativeConstructionReserveTests.Run);
            RunCase("workbench educational amplifier artwork geometry", EducationalIcArtworkTests.Run);
            RunCase("workbench native bench detachment and rigid motion", NativeBenchMotionTests.Run);
            RunCase("all-package 45-degree rotation and explicit detachment", PackageRotationTests.Run);
            RunCase("configured native geometry eight-heading motion and reserve witnesses", NativeCompoundRotationTests.Run);
            RunCase("unfiltered native source retained and carrier 45-degree inventory", AllPackageHeadingTests.Run);
            RunCase("all-package diagonal rotation publication undo and redo", PackageHeadingHistoryTests.Run);
            RunCase("seated package exact headings confirmed alternatives and insertion history", SeatedPackageHeadingTests.Run);
            RunCase("potentiometer shaft controls at every package heading", PotentiometerHeadingControlTests.Run);
            RunCase("datum glyph 45-degree heading preserves actual contact and board-relative movement", ReferenceMarkerHeadingTests.Run);
            RunCase("workbench single-contact reference placement regression", ReferenceMarkerPlacementTests.Run);
            RunCase("workbench single-contact reference validation boundaries", ReferenceMarkerValidationBoundaryTests.Run);
            RunCase("workbench exact reference marker relocation and replay", ReferenceMarkerMotionTests.Run);
            RunCase("workbench closed exterior manifold geometry", PackageExteriorMeshTests.Run);
            RunCase("workbench closed exterior world transforms and markings", PackageExteriorTransformTests.Run);
            RunCase("workbench closed exterior capacitor physics separation", PackageExteriorCatalogTests.Run);
            RunCase("workbench closed exterior surface integrity", ExteriorSurfaceIntegrityTests.Run);
            RunCase("workbench bounded exact native placement search", BreadboardPlacementSearchTests.Run);
            RunCase("workbench bounded placement search stopping conditions", PlacementSearchBoundaryTests.Run);
            RunCase("workbench native addition continuation and recovery", NativePlacementContinuationTests.Run);
            RunCase("workbench exact native keyboard destination publication", NativeKeyboardMotionTests.Run);
            RunCase("workbench native rigid pose geometry", NativePoseGeometryTests.Run);
            RunCase("workbench package relative exterior leads", NativeLeadGeometryTests.Run);
            RunCase("workbench exact native rotation drafts", NativeRotationDraftTests.Run);
            RunCase("workbench exact native pose diagnostic evidence", NativePoseReviewTests.Run);
            RunCase("workbench exact native terminal occupancy diagnostics", NativePoseOccupancyTests.Run);
            RunCase("workbench native absolute rotation preview sessions", NativeRotationSessionTests.Run);
            RunCase("workbench native rotation preview lifecycle boundaries", NativeRotationSessionBoundaryTests.Run);
            RunCase("workbench native actual board coordinate helpers", NativeSeatGeometryTests.Run);
            RunCase("workbench native exterior contact evidence boundaries", NativeLeadContactBoundaryTests.Run);
            RunCase("workbench reported native family exact rotation regressions", NativeRotationFamilyTests.Run);
            RunCase("workbench bounded native pose report semantics", NativePoseReportBoundaryTests.Run);
            RunCase("workbench exact native rotation journal publication", NativeRotationPublicationTests.Run);
            RunCase("workbench native rotation publication recovery", NativeRotationRecoveryTests.Run);
            RunCase("workbench pot shaft and body history composition", NativeRotationPotHistoryTests.Run);
            RunCase("workbench declared native exterior lead style matrix", NativeLeadStyleTests.Run);
            RunCase("workbench native rotation unrelated owner preservation", NativeRotationMultiOwnerTests.Run);
            RunCase("workbench native actual aperture and copper diagnostics", NativePoseCopperTests.Run);
            RunCase("workbench native exact pose numerical boundaries", NativePosePrecisionTests.Run);
            RunCase("workbench actual seated native terminal preview publication", NativeSeatedRotationSessionTests.Run);
            RunCase("workbench native pose diagnostic independent board frames", NativeReviewBoardFrameTests.Run);
            RunCase("workbench pointer and instrument: DragInputBoundaryTests", DragInputBoundaryTests.Run);
            RunCase("workbench pointer and instrument: DragInputMotionTests", DragInputMotionTests.Run);
            RunCase("workbench pointer and instrument: DragInputLifecycleTests", DragInputLifecycleTests.Run);
            RunCase("workbench pointer and instrument: WorkbenchProjectionTests", WorkbenchProjectionTests.Run);
            RunCase("workbench pointer and instrument: WorkbenchProjectionBoundaryTests", WorkbenchProjectionBoundaryTests.Run);
            RunCase("workbench pointer and instrument: PointerProjectionInvariantTests", PointerProjectionInvariantTests.Run);
            RunCase("workbench pointer and instrument: PointerPackageCompositionTests", PointerPackageCompositionTests.Run);
            RunCase("workbench pointer and instrument: InstrumentMotionTests", InstrumentMotionTests.Run);
            RunCase("workbench pointer and instrument: InstrumentMotionBoundaryTests", InstrumentMotionBoundaryTests.Run);
            RunCase("workbench pointer and instrument: InstrumentDragTests", InstrumentDragTests.Run);
            RunCase("workbench pointer and instrument: InstrumentDragBoundaryTests", InstrumentDragBoundaryTests.Run);
            RunCase("workbench pointer and instrument: InstrumentDragIsolationTests", InstrumentDragIsolationTests.Run);
            RunCase("workbench pointer and instrument: InstrumentPointerFrameTests", InstrumentPointerFrameTests.Run);
            RunCase("workbench pointer and instrument: InstrumentPresentationTests", InstrumentPresentationTests.Run);
            RunCase("workbench pointer and instrument: InstrumentLiveReadbackTests", InstrumentLiveReadbackTests.Run);
            RunCase("workbench pointer and instrument: InstrumentContactPreservationTests", InstrumentContactPreservationTests.Run);
            RunCase("workbench pointer and instrument: InstrumentPublicationTests", InstrumentPublicationTests.Run);
            RunCase("workbench pointer and instrument: InstrumentPublicationRecoveryTests", InstrumentPublicationRecoveryTests.Run);
            RunCase("workbench pointer and instrument: InstrumentMixedHistoryTests", InstrumentMixedHistoryTests.Run);
            RunCase("workbench pointer and instrument: NativeInsertionRuntimeHistoryTests", NativeInsertionRuntimeHistoryTests.Run);
            RunCase("workbench pointer and instrument: InstrumentDragWorkflowTests", InstrumentDragWorkflowTests.Run);
            RunCase("authored wire path: WireAppearanceParsingTests", WireAppearanceParsingTests.Run);
            RunCase("authored wire path: WireControlDragBoundaryTests", WireControlDragBoundaryTests.Run);
            RunCase("authored wire path: WireControlDragLifecycleTests", WireControlDragLifecycleTests.Run);
            RunCase("authored wire path: WireControlDragTests", WireControlDragTests.Run);
            RunCase("authored wire path: WirePathArchiveTests", WirePathArchiveTests.Run);
            RunCase("authored wire path: WirePathBatchTests", WirePathBatchTests.Run);
            RunCase("authored wire path: WirePathControlEditTests", WirePathControlEditTests.Run);
            RunCase("authored wire path: WirePathControlPickingTests", WirePathControlPickingTests.Run);
            RunCase("authored wire path: WirePathDocumentPreservationTests", WirePathDocumentPreservationTests.Run);
            RunCase("authored wire path: WirePathDraftIsolationTests", WirePathDraftIsolationTests.Run);
            RunCase("authored wire path: WirePathGeometryInvariantTests", WirePathGeometryInvariantTests.Run);
            RunCase("authored wire path: WirePathInspectionTests", WirePathInspectionTests.Run);
            RunCase("authored wire path: WirePathInstructionContractTests", WirePathInstructionContractTests.Run);
            RunCase("authored wire path: WirePathLegPickingTests", WirePathLegPickingTests.Run);
            RunCase("authored wire path: WirePathLifecycleTests", WirePathLifecycleTests.Run);
            RunCase("authored wire path: WirePathMixedHistoryTests", WirePathMixedHistoryTests.Run);
            RunCase("authored wire path: WirePathPickRepairTests", WirePathPickRepairTests.Run);
            RunCase("authored wire path: WirePathPrecisionTests", WirePathPrecisionTests.Run);
            RunCase("authored wire path: WirePathPresentationTests", WirePathPresentationTests.Run);
            RunCase("authored wire path: WirePathPublicationTests", WirePathPublicationTests.Run);
            RunCase("authored wire path: WirePathRecoveryTests", WirePathRecoveryTests.Run);
            RunCase("authored wire path: WirePathSelectionAtomicityTests", WirePathSelectionAtomicityTests.Run);
            RunCase("authored wire path: WirePathSelectionRecoveryTests", WirePathSelectionRecoveryTests.Run);
            RunCase("authored wire path: WirePathSelectionTests", WirePathSelectionTests.Run);
            RunCase("authored wire path: WirePathSerializationTests", WirePathSerializationTests.Run);
            RunCase("authored wire path: WirePathSessionTests", WirePathSessionTests.Run);
            RunCase("authored wire path: WirePathWorkflowTests", WirePathWorkflowTests.Run);
            RunCase("authored wire path: WirePathWorkspaceTests", WirePathWorkspaceTests.Run);
            RunCase("authored wire path: WirePointerAppendTests", WirePointerAppendTests.Run);
            RunCase("workbench board assembly: BoardAttachedContactTests", BoardAttachedContactTests.Run);
            RunCase("workbench board assembly: BoardAuthorizationTests", BoardAuthorizationTests.Run);
            RunCase("workbench board assembly: BoardBodyClearanceTests", BoardBodyClearanceTests.Run);
            RunCase("workbench board assembly: BoardDocumentPreservationTests", BoardDocumentPreservationTests.Run);
            RunCase("workbench board assembly: BoardDraftIsolationTests", BoardDraftIsolationTests.Run);
            RunCase("workbench board assembly: BoardDragBoundaryTests", BoardDragBoundaryTests.Run);
            RunCase("workbench board assembly: BoardDragLifecycleTests", BoardDragLifecycleTests.Run);
            RunCase("workbench board assembly: BoardDragPreviewTests", BoardDragPreviewTests.Run);
            RunCase("workbench board assembly: BoardDragWorkflowTests", BoardDragWorkflowTests.Run);
            RunCase("workbench board assembly: BoardGeometryInvariantTests", BoardGeometryInvariantTests.Run);
            RunCase("workbench board assembly: BoardHistoryArchiveTests", BoardHistoryArchiveTests.Run);
            RunCase("workbench board assembly: BoardIndependentFrameTests", BoardIndependentFrameTests.Run);
            RunCase("workbench board assembly: BoardInventoryTests", BoardInventoryTests.Run);
            RunCase("workbench board assembly: BoardJumperTransformTests", BoardJumperTransformTests.Run);
            RunCase("workbench board assembly: BoardMalformedWorkspaceTests", BoardMalformedWorkspaceTests.Run);
            RunCase("workbench board assembly: BoardMixedHistoryTests", BoardMixedHistoryTests.Run);
            RunCase("workbench board assembly: BoardMotionBoundaryTests", BoardMotionBoundaryTests.Run);
            RunCase("workbench board assembly: BoardMotionPrecisionTests", BoardMotionPrecisionTests.Run);
            RunCase("workbench board assembly: BoardNativeFamilyTests", BoardNativeFamilyTests.Run);
            RunCase("workbench board assembly: BoardOwnershipTests", BoardOwnershipTests.Run);
            RunCase("workbench board assembly: BoardPublicationRecoveryTests", BoardPublicationRecoveryTests.Run);
            RunCase("workbench board assembly: BoardPublicationTests", BoardPublicationTests.Run);
            RunCase("workbench board assembly: BoardRotationTests", BoardRotationTests.Run);
            RunCase("workbench board assembly: BoardRouteTransformTests", BoardRouteTransformTests.Run);
            RunCase("workbench board assembly: BoardTranslationTests", BoardTranslationTests.Run);
            RunCase("workbench mouse-up owner kind and proposal dispatch guard", DropGestureGuardTests.Run);
            RunCase("workbench drop unrelated owner inventory preservation", DropIndependentOwnerTests.Run);
            RunCase("workbench frozen drop review integrity and numerical no-ops", DropReviewIntegrityTests.Run);
            RunCase("workbench mixed native datum measurement authoring workflow", DropWorkflowTests.Run);
            RunCase("workbench glyph drag lifecycle and stale workspace guards", GlyphDragBoundaryTests.Run);
            RunCase("workbench explicit datum and measurement glyph sessions", GlyphDragSessionTests.Run);
            RunCase("workbench measurement overlay explicit identity boundaries", MeasurementOverlayBoundaryTests.Run);
            RunCase("workbench measurement overlay mixed document history", MeasurementOverlayHistoryTests.Run);
            RunCase("workbench measurement overlay transactional pose motion", MeasurementOverlayMotionTests.Run);
            RunCase("workbench native drag review ownership and stale consent", NativeDragDropBoundaryTests.Run);
            RunCase("workbench native drag frozen drop completion", NativeDragDropSessionTests.Run);
            RunCase("workbench native drop independent board geometry", NativeDropBoardFrameTests.Run);
            RunCase("workbench native frozen drop consent boundaries", NativeDropConsentTests.Run);
            RunCase("workbench native named proposed drop contact evidence", NativeDropContactTests.Run);
            RunCase("workbench frozen native mouse-up draft preparation", NativeDropDraftTests.Run);
            RunCase("workbench reported native family complete drop evidence", NativeDropFamilyTests.Run);
            RunCase("workbench native frozen drop undo redo composition", NativeDropHistoryTests.Run);
            RunCase("workbench native frozen drop publication recovery", NativeDropRecoveryTests.Run);
            RunCase("workbench native mouse-up refusal preservation", NativeDropRefusalTests.Run);
            RunCase("workbench voltage datum chosen independent board frames", ReferenceDropBoardTests.Run);
            RunCase("workbench datum drag composed document history", ReferenceDropHistoryTests.Run);
            RunCase("workbench voltage datum drop physical occupancy", ReferenceDropOccupancyTests.Run);
            RunCase("workbench bounded actual voltage datum mouse drop", ReferenceMarkerDropTests.Run);
            RunCase("workbench native keyboard refusal and publication boundaries", NativeKeyboardBoundaryTests.Run);
            RunCase("workbench closed exterior composed authoring history", ExteriorAuthoringHistoryTests.Run);
            RunCase("workbench private native value drafts", WorkbenchValueDraftTests.Run);
            RunCase("workbench typed native nominal commands", WorkbenchNominalCommandTests.Run);
            RunCase("workbench typed diode and junction commands", WorkbenchDiodeCommandTests.Run);
            RunCase("workbench transactional reference markers", WorkbenchReferenceCommandTests.Run);
            RunCase("workbench transactional component removal", WorkbenchRemovalCommandTests.Run);
            RunCase("workbench rotated keyboard lattice quantization", WorkbenchLatticeStepTests.Run);
            RunCase("workbench immutable camera bookmark geometry", WorkbenchCameraPoseTests.Run);
            RunCase("workbench private native library additions", WorkbenchNativePlacementTests.Run);
            RunCase("workbench native and retained potentiometer document replay", WorkbenchPotentiometerDocumentTests.Run);
            RunCase("workbench reported native family relocation regression", WorkbenchNativeRelocationTests.Run);
            RunCase("workbench legacy capture failure and recovery guards", WorkspaceCaptureRecoveryTests.Run);
            RunCase("workbench composed authoring history workflow", WorkbenchAuthoringWorkflowTests.Run);
            RunCase("workbench dedicated construction safety boundaries", NativeConstructionSafetyTests.Run);
            RunCase("physical mechanical command text preservation", PhysicalCommandTextTests.Run);
            RunCase("physical immutable source timeline edge editing", PhysicalTimelineEditTests.Run);
            RunCase("physical conservative body envelope geometry boundaries", PhysicalEnvelopeBoundaryTests.Run);
            RunCase("physical edit history document and receipt memory budgets", PhysicalHistoryBudgetTests.Run);
            RunCase("physical project edit transactional refusal and compound history", PhysicalAtomicEditTests.Run);
            RunCase("physical infrastructure null inventory and legacy persistence boundaries", InfrastructurePersistenceBoundaryTests.Run);
            RunCase("actual external switched power stage fields sources rectifiers feedback and thermal work", SwitchedPowerStageTests.Run);
            RunCase("actual external functional circuits feedback physical leads source programs and conversion links", FunctionalCircuitTests.Run);
            RunCase("actual reciprocal motor independent shaft load fixed moving body and external power paths", BrushMotorTests.Run);
            RunCase("actual retained reciprocal motor interval work history and refinement", BrushMotorTests.RetainedTrajectory);
            RunCase("active-scope general IC physical circuit package coverage", IcCircuitPhysicalTests.PackageAndCoverage);
            RunCase("independent physical dielectric track hold and actual loaded ADC frontend", TrackHoldTests.Construction);
            RunCase("mux independent ten-pin finite gate charge construction", MuxTests.Construction);
            RunCase("optical coupler independent photon energy two die construction and loaded cascade", OpticalCouplerTests.Construction);
            RunCase("actual retained optical electrical thermal barrier and energy identities", OpticalCouplerTests.RetainedTrajectory);
            RunCase("differential link independent model bus topology geometry and inertial construction", DifferentialLinkTests.Construction, scopeDeferred: Enf.OcsFFT.Core.Lab.Domain.CircuitLabScope.AnalogOnly);
            RunCase("actual retained differential bus all-pin work decisions thermal and shared timing", DifferentialLinkTests.RetainedTrajectory, scopeDeferred: Enf.OcsFFT.Core.Lab.Domain.CircuitLabScope.AnalogOnly);
            RunCase("autonomous charge pump independent model external field geometry cascade and hybrid construction", ChargePumpTests.Construction);
            RunCase("actual retained autonomous pump charge work thermal clock and refinement", ChargePumpTests.RetainedTrajectory);
            RunCase("retained analog packages, charge stamps, transformer/lamp receipts and explicit SPI nodes", AssemblyAnalogTests.Run);
            RunCase("arbitrary physical graph, terminal KCL, storage, rank refusal and external RG", PhysicalAssemblyTests.Run);
            RunCase("independent sensor, connector, linear power and precision amplifier fixtures", InstrumentedFamilyTests.Run);
            RunCase("coupled relay, SCR TRIAC DIAC, photo-base optocoupler and latent fuse", CoupledFamilyOperatingTests.Run);
            RunCase("physical tracks, digital-pot protocol, lamp electrothermal and op-amp feedback", ExpandedAnalogFamilyTests.Run);
            RunCase("attributed transformer geometry, independent windings, full AC and accepted transient witnesses", TransformerConstructionTests.Run);
            RunCase("physical winding geometry, reference L/DCR and accepted electrical evidence", WoundInductorTests.Run);
            RunCase("physical two-foil film geometry, local field and uniform charging limits", FilmRollTests.Run);
            RunCase("physical layered capacitor inventory, material fields and accepted evidence", LayeredCapacitorTests.Run);
            RunCase("three-terminal semiconductor laws, connected history and strict experiment import", DeviceWorkbenchTests.Run);
            RunCase("finite switch contacts, moving geometry and connected characterization", SwitchWorkbenchTests.Run);
            RunCase("expanded component catalog evidence, independent records and strict import", ExpandedComponentCatalogTests.Run);
            RunCase("constructed core reluctance, printed conductor inventory and accepted endpoints", ConstructedInductorTests.Run);
            RunCase("double-layer construction, matched cells and accepted aggregate evidence", DoubleLayerCapacitorTests.Run);
            RunCase("physical effective oxide geometry, transport and accepted leakage evidence", OxideCapacitorTests.Run);
            RunCase("stationary spectral photodiode geometry, collection, photovoltaic map and accepted endpoint", PhotodiodeIlluminationTests.Run);
            RunCase("static mechanical tuning, field geometry, conductor loss and electrical evidence", MechanicalTuningTests.Run);
            RunCase("literal native RLC topology, byte receipts, private nodes and RMS power", DiscretePassiveNetworkTests.Run);
            RunCase("discrete technology families, supported source capacitor topology and polarity cues", DiscreteLibraryTests.Run);
            RunCase("source-bound exact discrete identities, atomic shelf and model comparisons", DiscreteSourceTests.Run);
            RunCase("rich discrete cards, family comparison and explicit junction-law previews", DiscretePresentationTests.Run);
            RunCase("saved circuit review immutable inventory and typed navigation", CircuitReviewSnapshotTests.Run);
            RunCase("saved circuit review literal query and deterministic ordering", CircuitReviewQueryTests.Run);
            RunCase("saved circuit review findings and original topology messages", CircuitReviewFindingTests.Run);
            RunCase("saved circuit review bounded exports and spreadsheet literals", CircuitReviewExportTests.Run);
            RunCase("saved circuit review selection history filters and reload", CircuitReviewWorkspaceTests.Run);
            RunCase("saved circuit review native boundaries labels and target contracts", CircuitReviewBoundaryTests.Run);
            RunCase("retained parameter engineering numbers and dimensional refusals", RetainedEngineeringNumberTests.Run);
            RunCase("retained parameter typed adapters, bounds and evidence", RetainedParameterEditorTests.Run);
            RunCase("retained parameter isolated drafts and recovery", RetainedParameterDraftTests.Run);
            RunCase("retained parameter validity restrictions and independent loads", RetainedParameterRestrictionTests.Run);
            RunCase("S10 EngineeringRepresentabilityTests", EngineeringRepresentabilityTests.Run);
            RunCase("S10 InstrumentedInputSnapshotTests", InstrumentedInputSnapshotTests.Run);
            RunCase("S10 InstrumentedSupportPersistenceTests", InstrumentedSupportPersistenceTests.Run);
            RunCase("S10 PrimitiveSupportPersistenceTests", PrimitiveSupportPersistenceTests.Run);
            RunCase("S10 RetainedDraftTransactionBoundaryTests", RetainedDraftTransactionBoundaryTests.Run);
            RunCase("S10 RetainedFieldSupportBoundaryTests", RetainedFieldSupportBoundaryTests.Run);
            RunCase("S10 RetainedInputBudgetTests", RetainedInputBudgetTests.Run);
            RunCase("S11 AnalogEnvelopeInventoryBudgetTests", AnalogEnvelopeInventoryBudgetTests.Run);
            RunCase("S11 AnalogInlinePackageBoundaryTests", AnalogInlinePackageBoundaryTests.Run);
            RunCase("S11 AnalogPinCoverageBoundaryTests", AnalogPinCoverageBoundaryTests.Run);
            RunCase("S11 ConnectorPathArithmeticBoundaryTests", ConnectorPathArithmeticBoundaryTests.Run);
            RunCase("S11 InstrumentedPackageConstructionBoundaryTests", InstrumentedPackageConstructionBoundaryTests.Run);
            RunCase("S11 InstrumentedPinContractBoundaryTests", InstrumentedPinContractBoundaryTests.Run);
            RunCase("S11 InstrumentedPinInventoryBudgetTests", InstrumentedPinInventoryBudgetTests.Run);
            RunCase("S11 PackageMaterializationBoundaryTests", PackageMaterializationBoundaryTests.Run);
            RunCase("S11 PhysicalEnvelopeClearanceBoundaryTests", PhysicalEnvelopeClearanceBoundaryTests.Run);
            RunCase("S11 PhysicalEnvelopePlacementBoundaryTests", PhysicalEnvelopePlacementBoundaryTests.Run);
            RunCase("S11 PhysicalEnvelopeSegmentBoundaryTests", PhysicalEnvelopeSegmentBoundaryTests.Run);
            RunCase("S11 PhysicalSettingsGraphBoundaryTests", PhysicalSettingsGraphBoundaryTests.Run);
            RunCase("S11 PhysicalSettingsIdentityBoundaryTests", PhysicalSettingsIdentityBoundaryTests.Run);
            RunCase("S11 PhysicalSettingsPortableBoundaryTests", PhysicalSettingsPortableBoundaryTests.Run);
            RunCase("S11 PhysicalSettingsStrictRecordTests", PhysicalSettingsStrictRecordTests.Run);
            RunCase("S11 PhysicalSettingsTimeSupportTests", PhysicalSettingsTimeSupportTests.Run);
            RunCase("S11 PhysicalReviewMarginCardinalityTests", PhysicalReviewMarginCardinalityTests.Run);
            RunCase("S12 ConnectorConstructionProducerTests", ConnectorConstructionProducerTests.Run);
            RunCase("S12 ConnectorSlopeSupportBoundaryTests", ConnectorSlopeSupportBoundaryTests.Run);
            RunCase("S12 CoupledFixtureSnapshotBoundaryTests", CoupledFixtureSnapshotBoundaryTests.Run);
            RunCase("S12 CoupledModelInventoryBoundaryTests", CoupledModelInventoryBoundaryTests.Run);
            RunCase("S12 CoupledPortableSupportTests", CoupledPortableSupportTests.Run);
            RunCase("S12 CoupledStrictInputRecordTests", CoupledStrictInputRecordTests.Run);
            RunCase("S12 CoupledStrictPackageRecordTests", CoupledStrictPackageRecordTests.Run);
            RunCase("S12 CoupledSupportBudgetBoundaryTests", CoupledSupportBudgetBoundaryTests.Run);
            RunCase("S12 IsolatedPackageGeometryBoundaryTests", IsolatedPackageGeometryBoundaryTests.Run);
            RunCase("S12 IsolatedPackageProducerBoundaryTests", IsolatedPackageProducerBoundaryTests.Run);
            RunCase("S12 RelayConstraintRetentionTests", RelayConstraintRetentionTests.Run);
            RunCase("S12 RelayConstructionSnapshotBoundaryTests", RelayConstructionSnapshotBoundaryTests.Run);
            RunCase("S12 SwitchPackageProducerBoundaryTests", SwitchPackageProducerBoundaryTests.Run);
            RunCase("S12 TransformerConstraintRetentionTests", TransformerConstraintRetentionTests.Run);
            RunCase("S12 TransformerPortableSupportTests", TransformerPortableSupportTests.Run);
            RunCase("S12 TransformerSnapshotSupportBoundaryTests", TransformerSnapshotSupportBoundaryTests.Run);
            RunCase("S12 TransformerStrictRecordBoundaryTests", TransformerStrictRecordBoundaryTests.Run);
            RunCase("S13 SwitchActionLifecycleBoundaryTests", SwitchActionLifecycleBoundaryTests.Run);
            RunCase("S13 SwitchAssemblyBindingBoundaryTests", SwitchAssemblyBindingBoundaryTests.Run);
            RunCase("S13 SwitchBounceProducerBoundaryTests", SwitchBounceProducerBoundaryTests.Run);
            RunCase("S13 SwitchCommandProducerBoundaryTests", SwitchCommandProducerBoundaryTests.Run);
            RunCase("S13 SwitchCommandValueBoundaryTests", SwitchCommandValueBoundaryTests.Run);
            RunCase("S13 SwitchDocumentRetentionBoundaryTests", SwitchDocumentRetentionBoundaryTests.Run);
            RunCase("S13 SwitchExperimentSettingBoundaryTests", SwitchExperimentSettingBoundaryTests.Run);
            RunCase("S13 SwitchMalformedDocumentBoundaryTests", SwitchMalformedDocumentBoundaryTests.Run);
            RunCase("S13 SwitchPortableAtomicityBoundaryTests", SwitchPortableAtomicityBoundaryTests.Run);
            RunCase("S13 SwitchPortableEvidenceBoundaryTests", SwitchPortableEvidenceBoundaryTests.Run);
            RunCase("S13 SwitchPortableSupportBoundaryTests", SwitchPortableSupportBoundaryTests.Run);
            RunCase("S13 SwitchRouteProducerBoundaryTests", SwitchRouteProducerBoundaryTests.Run);
            RunCase("S13 SwitchScalarConstraintBoundaryTests", SwitchScalarConstraintBoundaryTests.Run);
            RunCase("S13 SwitchScalarSnapshotBoundaryTests", SwitchScalarSnapshotBoundaryTests.Run);
            RunCase("S13 SwitchScheduleQueryBoundaryTests", SwitchScheduleQueryBoundaryTests.Run);
            RunCase("S13 SwitchStrictElectricalRecordTests", SwitchStrictElectricalRecordTests.Run);
            RunCase("S13 SwitchStrictPhysicalRecordTests", SwitchStrictPhysicalRecordTests.Run);
            RunCase("S13 SwitchStrictPlanRecordTests", SwitchStrictPlanRecordTests.Run);
            RunCase("S13 SwitchTopologyConstraintBoundaryTests", SwitchTopologyConstraintBoundaryTests.Run);
            RunCase("S15 AnalogMountCsvBoundaryTests", AnalogMountCsvBoundaryTests.Run);
            RunCase("S15 AnalogMountInventoryTests", AnalogMountInventoryTests.Run);
            RunCase("S15 MountBoardFrameIntegrationTests", MountBoardFrameIntegrationTests.Run);
            RunCase("S15 MountCandidateBudgetTests", MountCandidateBudgetTests.Run);
            RunCase("S15 MountCarrierConstructionTests", MountCarrierConstructionTests.Run);
            RunCase("S15 MountClearanceBoundaryTests", MountClearanceBoundaryTests.Run);
            RunCase("S15 MountDestinationBoundaryTests", MountDestinationBoundaryTests.Run);
            RunCase("S15 MountExactTargetTests", MountExactTargetTests.Run);
            RunCase("S15 MountFreeMotionTests", MountFreeMotionTests.Run);
            RunCase("S15 MountGeometryTransformTests", MountGeometryTransformTests.Run);
            RunCase("S15 MountInsertionDepthTests", MountInsertionDepthTests.Run);
            RunCase("S15 MountNudgeDirectionTests", MountNudgeDirectionTests.Run);
            RunCase("S15 MountOccupiedTargetTests", MountOccupiedTargetTests.Run);
            RunCase("S15 MountPersistenceMotionTests", MountPersistenceMotionTests.Run);
            RunCase("S15 MountPointerDropTests", MountPointerDropTests.Run);
            RunCase("S15 MountRotationBoundaryTests", MountRotationBoundaryTests.Run);
            RunCase("S15 MountSearchLimitTests", MountSearchLimitTests.Run);
            RunCase("S15 MountSeatedMotionTests", MountSeatedMotionTests.Run);
            RunCase("S15 MountUndoTransactionTests", MountUndoTransactionTests.Run);
            RunCase("S15 MountWireEndpointTests", MountWireEndpointTests.Run);
            RunCase("S15 MountWorkspaceBoundaryTests", MountWorkspaceBoundaryTests.Run);
            RunCase("S16 MixedBodyClearanceTests", MixedBodyClearanceTests.Run);
            RunCase("S16 MixedBodyTransactionTests", MixedBodyTransactionTests.Run);
            RunCase("S16 NativeBodyBoundsTests", NativeBodyBoundsTests.Run);
            RunCase("S16 NativeBodyCoverageMatrixTests", NativeBodyCoverageMatrixTests.Run);
            RunCase("S16 PhysicalBodySetTests", PhysicalBodySetTests.Run);
            RunCase("S16 PhysicalDragSessionTests", PhysicalDragSessionTests.Run);
            RunCase("S16 PhysicalDragStaleDocumentTests", PhysicalDragStaleDocumentTests.Run);
            RunCase("S16 PhysicalSceneBodyReviewTests", PhysicalSceneBodyReviewTests.Run);
            RunCase("S16 PhysicalTranslationReviewTests", PhysicalTranslationReviewTests.Run);
            RunCase("S16 PlanarBodyBoxTests", PlanarBodyBoxTests.Run);
            RunCase("S16 PlanarBodySweepTests", PlanarBodySweepTests.Run);
            RunCase("S16 PlanarRigidInvariantTests", PlanarRigidInvariantTests.Run);
            RunCase("S16 SceneBodyBudgetTests", SceneBodyBudgetTests.Run);
            RunCase("S16 SceneBodyCsvTests", SceneBodyCsvTests.Run);
            RunCase("S17 PlacementPolicyTests", PlacementPolicyTests.Run);
            RunCase("S17 PublicationFailureTests", PublicationFailureTests.Run);
            RunCase("S17 PublicationJournalTests", PublicationJournalTests.Run);
            RunCase("S17 PublicationPlanTests", PublicationPlanTests.Run);
            RunCase("S17 PublicationReplayFailureTests", PublicationReplayFailureTests.Run);
            RunCase("S17 SelectionBookmarkTests", SelectionBookmarkTests.Run);
            RunCase("S17 NativeInsertionPublicationTests", NativeInsertionPublicationTests.Run);
            RunCase("S17 DocumentChangeOwnerTests", DocumentChangeOwnerTests.Run);
            RunCase("S17 DocumentChangeContractTests", DocumentChangeContractTests.Run);
            RunCase("S17 DocumentChangeExportTests", DocumentChangeExportTests.Run);
            RunCase("S17 NativeDocumentHistoryTests", NativeDocumentHistoryTests.Run);
            RunCase("S17 NativeInsertionContractTests", NativeInsertionContractTests.Run);
            RunCase("S17 PublicationAuthorityBoundaryTests", PublicationAuthorityBoundaryTests.Run);
            RunCase("S17 PublicationHistoryReviewTests", PublicationHistoryReviewTests.Run);
            RunCase("S17 PublicationHistoryBudgetTests", PublicationHistoryBudgetTests.Run);
            RunCase("S18 NativeInsertionIsolationTests", NativeInsertionIsolationTests.Run);
            RunCase("S18 NativeEvidencePublicationTests", NativeEvidencePublicationTests.Run);
            RunCase("S18 HistoryArchiveEnvelopeTests", HistoryArchiveEnvelopeTests.Run);
            RunCase("S18 HistoryArchiveIntegrityTests", HistoryArchiveIntegrityTests.Run);
            RunCase("S18 HistoryArchiveReplayTests", HistoryArchiveReplayTests.Run);
            RunCase("S18 HistoryArchiveFileTests", HistoryArchiveFileTests.Run);
            RunCase("S18 HistoryPathReviewTests", HistoryPathReviewTests.Run);
            RunCase("S18 NativeInsertionBodyPolicyTests", NativeInsertionBodyPolicyTests.Run);
            RunCase("S18 NativeInlineEvidenceTests", NativeInlineEvidenceTests.Run);
            RunCase("S18 HistoryPathContractTests", HistoryPathContractTests.Run);
            RunCase("S18 HistoryAuthorityMatchTests", HistoryAuthorityMatchTests.Run);
            RunCase("S18 HistoryArchiveBoundaryTests", HistoryArchiveBoundaryTests.Run);
            RunCase("S18 HistoryRetainedRecoveryTests", HistoryRetainedRecoveryTests.Run);
            RunCase("S19 ConflictSectionClassificationTests", ConflictSectionClassificationTests.Run);
            RunCase("S19 ConflictKeyedRecordTests", ConflictKeyedRecordTests.Run);
            RunCase("S19 RecoveryApprovalTests", RecoveryApprovalTests.Run);
            RunCase("S19 RecoveryPublicationTests", RecoveryPublicationTests.Run);
            RunCase("S19 HistoryWorkspaceAlignmentTests", HistoryWorkspaceAlignmentTests.Run);
            RunCase("S19 RecoveryPolicyTests", RecoveryPolicyTests.Run);
            RunCase("S19 RecoveryReentryTests", RecoveryReentryTests.Run);
            RunCase("S19 ConflictExportBoundaryTests", ConflictExportBoundaryTests.Run);
            RunCase("S19 NativeRecoveryIntegrationTests", NativeRecoveryIntegrationTests.Run);
            RunCase("S19 RetainedRecoveryConflictTests", RetainedRecoveryConflictTests.Run);
            RunCase("S19 ArchiveRecoveryLifecycleTests", ArchiveRecoveryLifecycleTests.Run);
            RunCase("S19 RecoveryStateOwnershipTests", RecoveryStateOwnershipTests.Run);
            RunCase("S19 RecoverySnapshotBoundaryTests", RecoverySnapshotBoundaryTests.Run);
            RunCase("S19 RecoveryReadbackBoundaryTests", RecoveryReadbackBoundaryTests.Run);
            RunCase("Carrier editing boundaries", CarrierEditBoundaryTests.Run);
            RunCase("Carrier seating boundaries", CarrierSeatingBoundaryTests.Run);
            RunCase("Carrier mapping boundaries", CarrierMappingBoundaryTests.Run);
            RunCase("Carrier dimension boundaries", CarrierDimensionBoundaryTests.Run);
            RunCase("Carrier persistence boundaries", CarrierPersistenceBoundaryTests.Run);
            RunCase("S14 SwitchAuditExportReviewTests", SwitchAuditExportReviewTests.Run);
            RunCase("S14 SwitchClockPrecisionReviewTests", SwitchClockPrecisionReviewTests.Run);
            RunCase("S14 SwitchDwellPartitionReviewTests", SwitchDwellPartitionReviewTests.Run);
            RunCase("S14 SwitchEdgeIdentityReviewTests", SwitchEdgeIdentityReviewTests.Run);
            RunCase("S14 SwitchEdgeValueReviewTests", SwitchEdgeValueReviewTests.Run);
            RunCase("S14 SwitchExampleTimingReviewTests", SwitchExampleTimingReviewTests.Run);
            RunCase("S14 SwitchFactoryAuthorityReviewTests", SwitchFactoryAuthorityReviewTests.Run);
            RunCase("S14 SwitchGeometryAuthorityReviewTests", SwitchGeometryAuthorityReviewTests.Run);
            RunCase("S14 SwitchHorizonReviewTests", SwitchHorizonReviewTests.Run);
            RunCase("S14 SwitchInterpolationReviewTests", SwitchInterpolationReviewTests.Run);
            RunCase("S14 SwitchMagneticExampleReviewTests", SwitchMagneticExampleReviewTests.Run);
            RunCase("S14 SwitchMotionShapeReviewTests", SwitchMotionShapeReviewTests.Run);
            RunCase("S14 SwitchPhysicalExportReviewTests", SwitchPhysicalExportReviewTests.Run);
            RunCase("S14 SwitchPhysicalInspectionReviewTests", SwitchPhysicalInspectionReviewTests.Run);
            RunCase("S14 SwitchPinGeometryReviewTests", SwitchPinGeometryReviewTests.Run);
            RunCase("S14 SwitchPointArithmeticReviewTests", SwitchPointArithmeticReviewTests.Run);
            RunCase("S14 SwitchPortableAuthorityReviewTests", SwitchPortableAuthorityReviewTests.Run);
            RunCase("S14 SwitchPortableNullReviewTests", SwitchPortableNullReviewTests.Run);
            RunCase("S14 SwitchPortableScheduleReviewTests", SwitchPortableScheduleReviewTests.Run);
            RunCase("S14 SwitchPortableTypeReviewTests", SwitchPortableTypeReviewTests.Run);
            RunCase("S14 SwitchPoseValueReviewTests", SwitchPoseValueReviewTests.Run);
            RunCase("S14 SwitchTransferDwellReviewTests", SwitchTransferDwellReviewTests.Run);
            RunCase("S10 RetainedScalarAtomicEditorTests", RetainedScalarAtomicEditorTests.Run);
            RunCase("S10 ScalarFiniteBoundaryTests", ScalarFiniteBoundaryTests.Run);
            RunCase("S10 ScalarReplacementBoundaryTests", ScalarReplacementBoundaryTests.Run);
            RunCase("S10 ScalarSupportBoundaryTests", ScalarSupportBoundaryTests.Run);
            RunCase("S10 ScalarSupportMalformedRecordTests", ScalarSupportMalformedRecordTests.Run);
            RunCase("S10 ScalarValidityCodecTests", ScalarValidityCodecTests.Run);
            RunCase("S10 PrimitiveScalarContractBoundaryTests", PrimitiveScalarContractBoundaryTests.Run);
            RunCase("friendly actual terminal choices and atomic assignments", FriendlyTerminalWiringTests.Run);
            RunCase("friendly terminal route preservation and deterministic review", FriendlyTerminalRouteTests.Run);
            RunCase("unified analog catalog completeness, defaults, search and beginner routing", AnalogCatalogTests.Run);
            RunCase("direct analog library placement, identities, persistence and transaction isolation", AnalogLibraryPlacementTests.Run);
            RunCase("dense row SIMD and scalar-tail arithmetic contracts", DenseRowOperationsTests.Run);
            RunCase("unified catalog exact source defaults and snapshot isolation", AnalogCatalogSourceTests.Run);
            RunCase("physical aperture indexed lookup versus exact exhaustive support", PhysicalApertureIndexTests.Run);
            RunCase("exact-name source CAD references, package pin maps and release boundaries", PartNumberReferenceTests.Run);
            RunCase("local native reference import, atomic catalog adoption and conditioned evidence boundaries", PartReferenceImportTests.Run);
            RunCase("bounded obstacle-aware cable routing and crossing clearance", BenchCableRoutingTests.Run);
            RunCase("Restricted n=1 diode diffusion and Johnson noise equilibrium", DiodeDiffusionNoiseTests.Run);
            RunCase("Explicit diode depletion/diffusion charge paired AC", DiodeChargeAcTests.Run);
            RunCase("Junction charge two-channel white carrier and Johnson noise", JunctionNoiseTests.Run);
            RunCase("Saved jumper geometry transactions, frames and history", JumperGeometryEditTests.Run);
            RunCase("S09 JumperSnapshotBoundaryTests", JumperSnapshotBoundaryTests.Run);
            RunCase("S09 JumperOccupancyCallbackTests", JumperOccupancyCallbackTests.Run);
            RunCase("S09 BoardProfileSnapshotTests", BoardProfileSnapshotTests.Run);
            RunCase("S09 JumperConstructionBoundaryTests", JumperConstructionBoundaryTests.Run);
            RunCase("S09 JumperWorkspaceTransactionTests", JumperWorkspaceTransactionTests.Run);
            RunCase("S09 JumperHistoryBoundaryTests", JumperHistoryBoundaryTests.Run);
            RunCase("S09 JumperTextBoundaryTests", JumperTextBoundaryTests.Run);
            RunCase("S09 JumperBatchTextBoundaryTests", JumperBatchTextBoundaryTests.Run);
            RunCase("S09 JumperPreparationCallbackTests", JumperPreparationCallbackTests.Run);
            RunCase("S09 ParameterSnapshotBoundaryTests", ParameterSnapshotBoundaryTests.Run);
            RunCase("S09 JumperBendSnapshotTests", JumperBendSnapshotTests.Run);
            RunCase("S09 JumperContextBoundaryTests", JumperContextBoundaryTests.Run);
            RunCase("S09 JumperClearanceSnapshotInventoryTests", JumperClearanceSnapshotInventoryTests.Run);
            RunCase("S09 JumperConductorSnapshotBoundaryTests", JumperConductorSnapshotBoundaryTests.Run);
            RunCase("Typed jumper candidate clearance refusal and ledgers", JumperClearanceTests.Run);
            RunCase("Atomic jumper batch final-state contacts and history", JumperBatchEditTests.Run);
            RunCase("Captured jumper direct polylines, schema and draft commands", JumperPolylineTests.Run);
            RunCase("Attributed noise bands, power quantiles and grid diagnostics", NoiseBandAuditTests.Run);
            RunCase("Nested noise grids and repeated variance stability", NoiseRefinementTests.Run);
            RunCase("Loaded two-port series RLC power and transducer gain", LoadedTwoPortTests.Run);
            RunCase("Terminated circuit recomputed bias and AC derivatives", RebiasedTerminationTests.Run);
            RunCase("Diode lumped electrothermal DC and actual residual acceptance", DiodeThermalEquilibriumTests.Run);
            RunCase("Accepted diode thermal bias and paired frozen-temperature noise", DiodeThermalNoiseTests.Run);
            RunCase("Common resistor and diode electrothermal DC residuals", MixedElectrothermalTests.Run);
            RunCase("Explicit thermal conductance links and common heat conservation", ThermalConductionTests.Run);
            RunCase("Local electrothermal feedback derivatives and sufficient decay", MixedThermalLinearizationTests.Run);
            RunCase("Quasi-static electrical thermal pulse trajectory and energy", ThermalPulseEvolutionTests.Run);
            RunCase("Explicit radiation convection and shared thermal paths", ThermalSurfaceTests.Run);
            RunCase("Mixed electrothermal operating map and frozen-temperature AC", ElectrothermalMapTests.Run);
            RunCase("Mixed thermal noise maps and source transfer attribution", MixedNoiseMapTests.Run);
            RunCase("Quasi-static electrical thermal harmonic response", ThermalModulationTests.Run);
            RunCase("Mandatory authored wire body/peer clearance gate and capture identity", AuthoredWireClearanceGateTests.Run);
            RunCase("Persisted authored polyline bends and guarded geometry history", AuthoredWireBendTests.Run);
            RunCase("Explicit-tolerance two-port reference comparisons", TwoPortReferenceComparisonTests.Run);
            RunCase("Two-port sweeps and strict Touchstone 2 interchange", AcTwoPortSweepTests.Run);
            RunCase("Resistor two-output cross spectra and differential covariance", ResistorCrossNoiseTests.Run);
            RunCase("Local two-port normalized Z/Y/S characterization", AcTwoPortTests.Run);
            RunCase("Local AC branch current, complex power, KCL and residual audits", AcPowerAuditTests.Run);
            RunCase("Sampled AC trace phase, delay and half-power diagnostics", AcTraceDiagnosticsTests.Run);
            RunCase("Banded AC uncertainty, sampled masks and consistent resonance curves", AcBandUncertaintyTests.Run);
            RunCase("Local rebiasing AC sensitivity and descriptive rank diagnostics", AcSensitivityTests.Run);
            RunCase("Joint AC uncertainty sampling, material/diode bias and refusal accounting", AcUncertaintyCampaignTests.Run);
            RunCase("Cable profiles, circular tangent bends and guarded geometry previews", CableBendProfileTests.Run);
            RunCase("Cable self-clearance, spatial candidates and continuous reservations", CableSelfClearanceTests.Run);
            RunCase("Continuous cable clearance envelopes and budget diagnostics", CableClearanceAuditTests.Run);
            RunCase("Coupled resistor DC thermal equilibrium and hot Johnson noise", ElectrothermalDcTests.Run);
            RunCase("Finite-band resistor-noise spectrum and receiver integration", ResistorNoiseSpectrumTests.Run);
            RunCase("Whole-circuit AC effects, primary corners and Johnson noise", CircuitAcAuditTests.Run);
            RunCase("DC-biased diode/material AC tangents", BiasedAcDiodeTests.Run);
            RunCase("Independent complex AC source excitations", AcExcitationTests.Run);
            RunCase("Rebiased diode/material AC counterfactuals", BiasedAcEffectTests.Run);
            RunCase("Nonlinear storage constitutive laws and persistence", NonlinearStorageModelTests.Run);
            RunCase("Charge/flux companions and DC-biased AC tangents", NonlinearStorageCompanionTests.Run);
            RunCase("Nonlinear RC/RL trajectories, field energy and atomic refusal", NonlinearStorageTransientTests.Run);
            RunCase("Nonlinear materials with PSU/diodes and long shared batches", NonlinearStorageBenchTests.Run);
            RunCase("Passive one-at-a-time AC effect analysis", PassiveEffectAnalysisTests.Run);
            RunCase("Material-aware jumper resistance and inductance", JumperConductorTests.Run);
            RunCase("Unified mixed-instrument transient launch and live generator OFF", BenchTransientPlanTests.Run);
            RunCase("Scope cursor windows, captured metadata and export", ScopeCaptureMeasurementTests.Run);
            RunCase("Capacitor and inductor ambient temperature law", PassiveTemperatureTests.Run);
            RunCase("Scope one-pole receiver bandwidth and filtered trigger", ScopeBandwidthTests.Run);
            RunCase("Breadboard series inductance and contact coupling", BreadboardReactiveTests.Run);
            RunCase("PCB-style angular routes, endpoints and saved geometry", AngularCableRoutingTests.Run);
            // The Power Lab's own section: sheet, catalog, netlist and
            // document round-trip. Registered with the domains — before the
            // externals and the section map, so the map sees it.
            Area(PowerLabSection);
            RunCase("the Power Lab catalog, placement, netlist and document",
                PowerLabSelfTest.Run);
            // R82.14: the probe sampler gates — the analyzers' honest
            // fixed-cadence front end (uniform k/fs grid, SPSC ring,
            // honest drop counters).
            RunCase("the Power Lab probe sampler (grid cadence, sine "
                    + "recovery, honest drops)",
                PowerLabSelfTest.ProbeSamplerGates);
            // Round-82: the active fix gates — the currently failing RG/SW
            // family, in their own section so the targeted run (R213)
            // focuses on just the new gates in seconds. The master run
            // (no filter) carries both cases, so nothing loses coverage.
            Area(PowerLabErrorsSection);
            RunCase("the Power Lab active fix gates (RG-J/Q/R/S, SW-A/C/O)",
                PowerLabSelfTest.ActiveFixGates);
            // R113 (E2.2): the registered external sections (Licensing's
            // policy suite, the transport wire device) run under the same
            // per-case crash guard. R213: they declare their section too —
            // the filter applies to them exactly as to the core cases.
            //
            // R286: they run BEFORE the section-map case, not after it. The map
            // case reads the run's own section set, so an external that owns a
            // section (the simulated board) would be invisible to it — and the
            // failure would be reported against the map, in "Platform & system",
            // by a case about sections, for a battery registered elsewhere.
            List<ExternalCase> externals;
            lock (ExternalGate)
            {
                externals = new List<ExternalCase>(Externals);
            }
            foreach (ExternalCase external in externals)
            {
                RunExternal(external.Name, external.Section, external.Run);
            }

            Area("Platform & system");
            RunCase("Check-failure counting contract (F-01)", SelfTestContractTests.Run);
            RunCase("The test-section map (R213)", TestSectionMapTests.Run);

            var result = new SelfTestResult
            {
                Passed = _passed,
                Failed = _failed,
                Failures = _failures,
                SectionFilter = _sectionFilter,
                SkippedCases = _skippedCases,
                SectionFilteredCoreCases = _sectionFilteredCoreCases,
                ScopeDeferredCoreCases = _scopeDeferredCoreCases,
                SectionsSeen = new List<string>(_sectionsSeen)
            };
            _log(new string('=', 60));
            _log("Core self-test — Passed: " + _passed + "   Failed: " + _failed);
            if (_sectionFilter != null)
            {
                _log("Section '" + _sectionFilter + "' — " +
                    (_coreCasesSeen - _coreSkippedCases) + " of " + _coreCasesSeen +
                    " core cases ran; skipped: " + _coreSkippedCases + " core + " +
                    (_skippedCases - _coreSkippedCases) + " external" +
                    ".");
            }

            _log(CoreSkipSummary(_sectionFilteredCoreCases, _scopeDeferredCoreCases));

            // R213: the timing block — the slowest cases of THIS run.
            // Measured data for any performance work, never a guess.
            if (_caseTimings.Count > 0)
            {
                List<KeyValuePair<string, long>> slowest =
                    new List<KeyValuePair<string, long>>(_caseTimings);
                slowest.Sort(delegate(KeyValuePair<string, long> a, KeyValuePair<string, long> b)
                {
                    return b.Value.CompareTo(a.Value);
                });
                int shown = Math.Min(5, slowest.Count);
                StringBuilder timing = new StringBuilder();
                for (int i = 0; i < shown; i++)
                {
                    if (i > 0) timing.Append(" · ");
                    timing.Append(slowest[i].Key).Append(" ").Append(slowest[i].Value).Append(" ms");
                }
                _log("Slowest cases: " + timing);
            }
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
        internal static string CoreSkipSummary(int sectionFiltered, int scopeDeferred)
        {
            if(sectionFiltered<0||scopeDeferred<0)
                throw new ArgumentException("Nonnegative core skip counts required.");
            return "Core skip reasons — section filter: " + sectionFiltered + "; product scope: " + scopeDeferred
                + ". The master run removes the section filter, not product-scope exclusions.";
        }

        private static void RunCase(string name, Action run, bool scopeDeferred = false)
        {
            // R213: registration ALWAYS happens (the section map is the
            // inventory); execution follows the filter. A sectionless
            // case fails loudly — it could never be filtered correctly.
            if (_area.Length == 0)
            {
                Fail("UNCAUGHT — sectionless case: " + name,
                    "every case must declare its workbench section (R213)");
                return;
            }
            _coreCasesSeen++;
            if (_sectionFilter != null && _area != _sectionFilter)
            {
                _skippedCases++;
                _coreSkippedCases++;
                _sectionFilteredCoreCases++;
                return;
            }
            RegisterSection(_area);
            if (scopeDeferred)
            {
                _skippedCases++;
                _coreSkippedCases++;
                _scopeDeferredCoreCases++;
                _log("  [SKIP] " + _area + "/" + name + " — " + Enf.OcsFFT.Core.Lab.Domain.CircuitLabScope.DeferredReason);
                return;
            }
            _log("  [RUN] " + _area + "/" + name);
            Stopwatch watch = Stopwatch.StartNew();
            try
            {
                run();
            }
            catch (Exception ex)
            {
                Fail("UNCAUGHT in " + name, ex.ToString());
            }
            finally
            {
                watch.Stop();
                _caseTimings.Add(
                    new KeyValuePair<string, long>(name, watch.ElapsedMilliseconds));
            }
        }

        private static void RegisterSection(string area)
        {
            if (!_sectionsSeen.Contains(area)) _sectionsSeen.Add(area);
            int count;
            _casesPerSection.TryGetValue(area, out count);
            _casesPerSection[area] = count + 1;
        }

        /// <summary>An external case: the same crash guard and filter, but
        /// never part of the pinned CORE section map (hosts vary).</summary>
        private static void RunExternal(string name, string section, Action run)
        {
            if (_sectionFilter != null && section != _sectionFilter)
            {
                _skippedCases++;
                return;
            }
            // R286: an external that owns a section of its own must REGISTER
            // it, or the targeted run's section map is empty and the meta case
            // reports "the targeted section carried at least one case" as a
            // failure of the very battery it just ran.
            RegisterSection(section);
            _log("  [RUN] external " + section + "/" + name);
            Stopwatch watch = Stopwatch.StartNew();
            try
            {
                run();
            }
            catch (Exception ex)
            {
                Fail("UNCAUGHT in " + name, ex.ToString());
            }
            finally
            {
                watch.Stop();
                _caseTimings.Add(
                    new KeyValuePair<string, long>(name, watch.ElapsedMilliseconds));
            }
        }

        /// <summary>R213: declares the workbench section for the cases that
        /// follow — the targeted run's filter key.</summary>
        private static void Area(string name)
        {
            _area = name;
        }

        internal static List<string> SectionsSeenSnapshot()
        {
            return new List<string>(_sectionsSeen);
        }

        internal static string SectionFilterSnapshot()
        {
            return _sectionFilter;
        }

        internal static Dictionary<string, int> CasesPerSectionSnapshot()
        {
            return new Dictionary<string, int>(_casesPerSection);
        }

        // ------------------------------------------------------------------
        // Assert helpers (same semantics as the former console Program)
        // ------------------------------------------------------------------
        /// <summary>
        /// Reports an operation boundary without changing pass/fail/skip accounting.
        /// START without END localizes an exception or a still-running operation;
        /// it is deliberately not a percentage or a promise of forward solver progress.
        /// </summary>
        internal static void Operation(string message)
        {
            _log?.Invoke("[WORK] " + message);
        }

        /// <summary>Power Lab diagnostics: format one value for a
        /// failing check's detail. Evaluated inside try/catch so a
        /// guarded expression (a null short-circuit the condition
        /// survived) can never crash the run — it prints instead.</summary>
        public static string V<T>(System.Func<T> f)
        {
            try
            {
                object o = f();
                return o == null ? "null" : o.ToString();
            }
            catch (System.Exception)
            {
                return "<unavailable>";
            }
        }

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

        /// <summary>Round-31: the LAZY twin of the detail overload —
        /// the factory runs only when the check FAILS, inside
        /// try/catch. A passing check never evaluates its detail, so
        /// a detail that re-reads (or re-invokes) engine state can
        /// no longer mutate the run the way the eager string did
        /// (the TranslateWire double-move), and a short-circuited
        /// null guard can never crash the report.</summary>
        public static void Check(bool condition, string name,
            System.Func<string> detail)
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
                string d = null;
                try
                {
                    d = detail == null ? null : detail();
                }
                catch (System.Exception)
                {
                    d = "<detail unavailable>";
                }
                string line = "  [FAIL] " + name + (d == null ? "" : " — " + d);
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

        /// <summary>R57 (the bench compile-fix round): the BOOLEAN twin of
        /// CheckThrows — for a guard FAMILY reported as ONE Check (the
        /// && chain). Void cannot ride an operator: CheckThrows stays a
        /// statement, this answers whether the guard threw, and the one
        /// Check at the head of the chain carries the family's message.
        /// The wrong-exception case returns false too (the family's Check
        /// fails — the twin never swallows a wrong guard silently).</summary>
        public static bool Throws<TException>(Action action) where TException : Exception
        {
            try
            {
                action();
                return false;
            }
            catch (TException)
            {
                return true;
            }
            catch
            {
                return false;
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

        /// <summary>F-01 contract probe: one passing and one FAILED check,
        /// in the exact pattern an early-returning test uses (Check the
        /// prerequisite, return, never run the dependent assertions). The
        /// probe runs against its OWN counter state — log, counters, failure
        /// list, section and the run-end failure block are swapped out and
        /// restored in finally — so it can never pollute the real run it is
        /// part of, and cannot print fake [FAIL] lines into the report. The
        /// out flag proves the restoration actually happened.</summary>
        internal static SelfTestResult RunCheckContractProbe(out bool restoredLiveState)
        {
            Action<string> savedLog = _log;
            int savedPassed = _passed, savedFailed = _failed;
            List<string> savedFailures = _failures;
            string savedSection = _section;
            string savedBlockSection = _failureBlockSection;
            List<string> savedFailureLines = _failureLines;
            _log = delegate (string s) { };
            _passed = 0; _failed = 0; _failures = new List<string>();
            _section = "F-01 contract probe";
            _failureBlockSection = null; _failureLines = new List<string>();
            SelfTestResult probe;
            try
            {
                Check(true, "probe: a passing prerequisite counts");
                // The AcAnalysisTests pattern: the prerequisite fails, the
                // test method returns, the dependent assertions never run.
                Check(false, "probe: a failed prerequisite counts", "injected for F-01");
                probe = new SelfTestResult
                {
                    Passed = _passed,
                    Failed = _failed,
                    Failures = new List<string>(_failures)
                };
            }
            finally
            {
                _log = savedLog;
                _passed = savedPassed; _failed = savedFailed;
                _failures = savedFailures;
                _section = savedSection;
                _failureBlockSection = savedBlockSection;
                _failureLines = savedFailureLines;
            }
            restoredLiveState = _passed == savedPassed && _failed == savedFailed
                && ReferenceEquals(_failures, savedFailures)
                && ReferenceEquals(_failureLines, savedFailureLines)
                && _failureBlockSection == savedBlockSection
                && _section == savedSection
                && ReferenceEquals(_log, savedLog);
            return probe;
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

    // ------------------------------------------------------------------
    // R213: THE TEST-SECTION MAP — the meta case pinning the targeted
    // run's own integrity. It runs LAST (after every core case has
    // registered): the seen-sections sequence must equal the canonical
    // Sections array exactly, and every section carries at least one
    // case. Structural pins — no magic counts that drift when cases are
    // added.
    // ------------------------------------------------------------------
    internal static class TestSectionMapTests
    {
        public static void Run()
        {
            SelfTestHost.Section("The test-section map (R213)");
            string filter = SelfTestHost.SectionFilterSnapshot();
            List<string> seen = SelfTestHost.SectionsSeenSnapshot();
            Dictionary<string, int> perSection = SelfTestHost.CasesPerSectionSnapshot();

            if (filter == null)
            {
                // MASTER run: the seen sequence must equal the canonical
                // array exactly, and every section carries cases.
                bool order = seen.Count == SelfTestHost.Sections.Length;
                if (order)
                {
                    for (int i = 0; i < seen.Count; i++)
                    {
                        if (seen[i] != SelfTestHost.Sections[i]) { order = false; break; }
                    }
                }
                SelfTestHost.Check(order,
                    "the run's section sequence equals the canonical Sections array");

                bool populated = perSection.Count == SelfTestHost.Sections.Length;
                for (int i = 0; populated && i < SelfTestHost.Sections.Length; i++)
                {
                    int count;
                    if (!perSection.TryGetValue(SelfTestHost.Sections[i], out count) || count < 1)
                    {
                        populated = false;
                    }
                }
                SelfTestHost.Check(populated,
                    "every workbench section carries at least one case");
            }
            else
            {
                // TARGETED run: exactly the active section registered, and
                // it carries at least one case (this very case included).
                bool focused = seen.Count == 1 && seen[0] == filter;
                SelfTestHost.Check(focused,
                    "the targeted run registered exactly the section '" + filter + "'");

                int count;
                bool populated = perSection.TryGetValue(filter, out count) && count >= 1;
                SelfTestHost.Check(populated,
                    "the targeted section '" + filter + "' carried at least one case");
            }
        }
    }
}
