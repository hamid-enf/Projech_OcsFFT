// =====================================================================
// ENF OcsFFT — Core / Workbench.cs
// ---------------------------------------------------------------------------
// Stage 3.9: the workbench shell — instrument registry, live BUSY states
// and resource arbitration (the WaveForms pattern: an instrument that owns
// a resource is visibly busy; conflicting starts are refused with the
// owner's name, never silently queued).
//
// Design rules (all test-verified):
//   * The hub is NOT thread-safe by design — callers report from the UI
//     thread (recording completion arrives via Dispatcher, scope timers
//     are UI timers). Documented contract, like the rest of the app.
//   * SetBusy fires BusyChanged ONLY on a real change (a reason update
//     while staying busy counts as a change — live "recording 45 %" text).
//   * Claims are exclusive: one owner per resource; the SAME owner may
//     re-claim (idempotent start); only the owner may release.
//   * Today's real resource: CAPTURE RECORDING (one background recorder
//     at a time — 200 M-sample ceiling, honest refusal otherwise). The
//     Phase 7 transport claims hardware channels through the same hub.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core
{
    /// <summary>R175: Honest connectivity &amp; provenance tier for every
    /// workbench instrument so synthetic demo windows never masquerade as live
    /// STM32H7 silicon measurements.</summary>
    public enum WorkbenchInstrumentTier
    {
        /// <summary>Talks directly to STM32H743 silicon via BoardSession / EnfDevice.</summary>
        HardwareBoard = 0,
        /// <summary>Streams live data from ScopeTapHub, SerialService, or PC soundcard.</summary>
        LiveTapOrSerial = 1,
        /// <summary>Processes real engineering capture / log files (.enfcap, .wav, .csv, .dbc).</summary>
        FileAnalysis = 2,
        /// <summary>Synthetic / design demo only — no live board or capture input wired yet.</summary>
        SimulationDemo = 3,
        /// <summary>Development-only lab; visible but never counted as a real instrument.</summary>
        DevelopmentLab = 4
    }

    /// <summary>Stable instrument ids for the workbench rail.</summary>
    public static class WorkbenchInstruments
    {
        public const string Console = "console";
        public const string Dashboard = "dashboard";
        public const string SignalLab = "signal-lab";
        public const string ArbEditor = "arb-editor";
        public const string Oscilloscope = "oscilloscope";
        public const string DigitalScope = "digital-scope";
        public const string MixedSignal = "mixed-signal";
        public const string MeasurementSuite = "measurement-suite";
        public const string PatternOut = "pattern-out";
        public const string FftAnalyzer = "fft-analyzer";
        public const string Spectrogram = "spectrogram";
        public const string EyeJitter = "eye-jitter";
        public const string FraBode = "fra-bode";
        public const string LogicAnalyzer = "logic-analyzer";
        public const string TestSequences = "test-sequences";
        /// <summary>The single power and motion laboratory Instrument.</summary>
        public const string Aetherion = "aetherion";
        /// <summary>Retired sub-instrument IDs; kept as aliases for saved workspaces and automation.</summary>
        public const string PowerProfiler = "power-profiler";
        public const string AcPower = "ac-power";
        public const string PolyPhase = "poly-phase";
        public const string Motor = "motor";
        public const string Can = "can";
        public const string LabPlayer = "lab-player";
        /// <summary>Retired duplicate of DspLab Tab 9 (Audio &amp; Acoustic Lab); kept as alias for saved workspaces.</summary>
        public const string AudioAnalyzer = "audio-analyzer";
        /// <summary>Full 2D/3D/AR-VR Robotics Lab (6-DOF D-H, Yoshikawa, 360-deg LiDAR, ISO/TS 15066, Pure-Pursuit &amp; PID).</summary>
        public const string RoboticsLab = "robotics-lab";
        public const string NativeChartLab = "native-chart-lab";
        /// <summary>R193 (A6) retired into DSP Digital Lab; kept as an alias for saved workspaces.</summary>
        public const string FilterDesigner = "filter-designer";
        /// <summary>Retired combined DSP Lab ID; legacy launches route to the Digital DSP Lab.</summary>
        public const string DspLab = "dsp-lab";
        /// <summary>Continuous-time circuits, active analog, HIL, instrumentation and mixed-signal bridge lab.</summary>
        public const string DspAnalogLab = "dsp-analog";
        /// <summary>Discrete-time signal processing, filters, spectral analysis, audio DSP and FPGA lab.</summary>
        public const string DspDigitalLab = "dsp-digital";
        /// <summary>RF design, simulation and guided-learning workbench.</summary>
        public const string RfLab = "rf-lab";
        /// <summary>Independent board-backed VNA measurement, calibration and Touchstone workbench.</summary>
        public const string RfVna = "rf-vna";
        /// <summary>Stable shortcut aliases; `rf:*` remains the RF Lab module deep-link namespace.</summary>
        public const string RfLabAlias = "rf";
        public const string RfVnaAlias = "vna";
        /// <summary>Parts Vault: electronic component inventory, warehouse bins, resistor colour-band decoder &amp; BOM verification.</summary>
        public const string PartsVault = "parts-vault";
        /// <summary>R193 (A8): the correlation / coherence / cepstrum window.</summary>
        public const string Correlation = "correlation";
        /// <summary>R200 (the scan's B9): the modulation analyzer.</summary>
        public const string Modulation = "modulation";
        /// <summary>R196 (B2): the impedance / LCR analyzer window.</summary>
        public const string Impedance = "impedance";
        /// <summary>R196 (B4): the Morlet scalogram window.</summary>
        public const string Scalogram = "scalogram";
        /// <summary>R286: the simulated ENF board. It sits under ENF Chart Lab
        /// because it belongs to the same family — an instrument that stands in
        /// for hardware so the software can be tested without it — but it plays
        /// a different role: Chart Lab is synthetic DATA, this is a synthetic
        /// BOARD (control protocol, stream format, rate and all).</summary>
        public const string Simulator = "board-simulator";

        /// <summary>R297: the Circuit Lab 3D. A real connectivity graph, a
        /// real MNA solver and one fully-3D scene in metres — it is the
        /// instrument the handbook's circuit chapters are taught in, and it is
        /// NOT a second scope (the Scope reads what the Lab's runs produce).</summary>
        public const string CircuitLab = "circuit-lab";

        /// <summary>The Power Lab: a 2D schematic instrument for designing
        /// and simulating power supplies (linear, switching, transformer)
        /// on an Altium-style sheet. Separate instrument, separate document
        /// (.pslab), no breadboard and no 3D — the Circuit Lab 3D keeps
        /// that world.</summary>
        public const string PowerLab = "power-lab";

        /// <summary>One rail entry.</summary>
        public sealed class Instrument
        {
            public string Id;
            public string Label;

            public Instrument(string id, string label)
            {
                Id = id;
                Label = label;
            }
        }

        /// <summary>The rail order: console first, then instruments.</summary>
        public static readonly Instrument[] All =
        {
            new Instrument(Console, "Serial Console"),
            new Instrument(Dashboard, "Serial Dashboard"),
            new Instrument(SignalLab, "Signal Lab"),
            new Instrument(ArbEditor, "Arb Waveform Editor"),
            new Instrument(Oscilloscope, "Oscilloscope CH1..CH2"),
            // R237 (ENF: the name was BACKWARDS): this instrument GENERATES
            // the D-bus patterns (per-line PWM / counter / walking-one /
            // random) — it is the OUTPUT side. The inputs live in the Logic
            // Analyzer. The stale "D0..D9" (the pre-R72 ten-lane era) is
            // corrected to the sixteen-line bench standard too.
            new Instrument(DigitalScope, "Digital Output — PWM"),
            new Instrument(MixedSignal, "Mixed Signal MSO"),
            new Instrument(MeasurementSuite, "Measurement Suite"),
            // R170 (his order, verbatim: «کلا این آپشن پترن اوت از توی لیست‌ها
            // برداشته بشه»): Pattern Out leaves the instrument rail. Its whole
            // useful surface — an arbitrary table (Formula) and serial text
            // (UART) on the real pins — has lived inside Digital Output since
            // R152/R153, so the second window is not a second instrument any
            // more. The ID stays (a saved workspace naming it must still
            // resolve, never crash), it simply is no longer offered.
            new Instrument(FftAnalyzer, "FFT Analyzer"),
            new Instrument(Spectrogram, "STFT Spectrogram"),
            new Instrument(EyeJitter, "Eye & Jitter"),
            new Instrument(FraBode, "FRA / Bode"),
            new Instrument(DspAnalogLab, "DSP Analog Lab"),
            new Instrument(DspDigitalLab, "DSP Digital Lab"),
            new Instrument(RfLab, "RF Lab"),
            new Instrument(RfVna, "RF VNA Bench — Measurement"),
            new Instrument(PartsVault, "Parts Vault — Inventory"),
            new Instrument(Correlation, "Correlation · Coherence"),
            new Instrument(Modulation, "Modulation EVM · Constellation"),
            new Instrument(Impedance, "Impedance / LCR"),
            new Instrument(Scalogram, "Morlet Scalogram"),
            new Instrument(LogicAnalyzer, "Logic Analyzer"),
            new Instrument(TestSequences, "Test Sequences"),
            new Instrument(Aetherion, "Aetherion — Power & Motion Lab"),
            new Instrument(Can, "CAN Analyzer"),
            new Instrument(LabPlayer, "Lab Player"),
            new Instrument(RoboticsLab, "Robotics Lab (2D/3D/AR)"),
            new Instrument(NativeChartLab, "ENF Chart Lab"),
            // R286 (his order): a second synthetic instrument under Chart Lab,
            // this one standing in for the board and its Ethernet so the scope
            // can be run above 10 MS/s where the bench has no hardware.
            new Instrument(Simulator, "ENF Simulated Board"),
            new Instrument(CircuitLab, "Circuit Lab 3D"),
            new Instrument(PowerLab, "Power Lab"),
        };

        public static bool IsKnown(string id)
        {
            return Find(id) != null;
        }

        public static string LabelOf(string id)
        {
            Instrument found = Find(id);
            return found == null ? null : found.Label;
        }

        /// <summary>Redirects retired instrument IDs to the active instrument that
        /// owns their surface. Power sub-lab IDs remain valid aliases for saved
        /// workspaces, launcher commands and automation payloads.</summary>
        public static string ResolveActiveId(string id)
        {
            if (id == RfLabAlias) return RfLab;
            if (id == RfVnaAlias) return RfVna;
            if (id == PatternOut) return DigitalScope;
            if (id == DspLab || id == FilterDesigner || id == AudioAnalyzer) return DspDigitalLab;
            if (id == PowerProfiler || id == AcPower || id == PolyPhase || id == Motor) return Aetherion;
            return id;
        }

        /// <summary>R175 / R176 / R177: Ground-truth provenance tier of each workbench instrument.</summary>
        public static WorkbenchInstrumentTier TierOf(string id)
        {
            string resolved = ResolveActiveId(id);
            switch (resolved)
            {
                case Oscilloscope:
                case LogicAnalyzer:
                case DigitalScope:
                case FftAnalyzer:
                case ArbEditor:
                case SignalLab:
                case MixedSignal:
                case DspAnalogLab:
                case DspDigitalLab:
                case RfLab:
                case RfVna:
                    return WorkbenchInstrumentTier.HardwareBoard;

                case Console:
                case Dashboard:
                case Spectrogram:
                case TestSequences:
                case MeasurementSuite:
                case Aetherion:
                    return WorkbenchInstrumentTier.LiveTapOrSerial;

                case EyeJitter:
                case Scalogram:
                case Can:
                case LabPlayer:
                case PartsVault:
                    return WorkbenchInstrumentTier.FileAnalysis;

                case RoboticsLab:
                case NativeChartLab:
                case Simulator:
                case CircuitLab:
                case PowerLab:
                    return WorkbenchInstrumentTier.DevelopmentLab;

                case FraBode:
                case Correlation:
                case Modulation:
                case Impedance:
                default:
                    return WorkbenchInstrumentTier.SimulationDemo;
            }
        }

        /// <summary>R175: Compact 2–4 letter provenance badge shown on the rail.</summary>
        public static string BadgeOf(string id)
        {
            switch (TierOf(id))
            {
                case WorkbenchInstrumentTier.HardwareBoard: return "HW";
                case WorkbenchInstrumentTier.LiveTapOrSerial: return "LIVE";
                case WorkbenchInstrumentTier.FileAnalysis: return "FILE";
                case WorkbenchInstrumentTier.DevelopmentLab: return "LAB";
                default: return "SIM";
            }
        }

        /// <summary>R175: Honest human-readable provenance summary for rail status &amp; tooltips.</summary>
        public static string TierDescriptionOf(string id)
        {
            switch (TierOf(id))
            {
                case WorkbenchInstrumentTier.HardwareBoard: return "STM32H7 hardware";
                case WorkbenchInstrumentTier.LiveTapOrSerial: return "live tap / serial";
                case WorkbenchInstrumentTier.FileAnalysis: return "capture / file";
                case WorkbenchInstrumentTier.DevelopmentLab: return "experimental · synthetic only";
                default: return "synthetic demo";
            }
        }

        /// <summary>R175: True when an instrument operates purely on synthetic/demo math today.</summary>
        public static bool IsSimulationOnly(string id)
        {
            return TierOf(id) == WorkbenchInstrumentTier.SimulationDemo;
        }

        /// <summary>R175: Counts shipped rail entries in a given provenance tier.</summary>
        public static int CountInTier(WorkbenchInstrumentTier tier)
        {
            int count = 0;
            foreach (Instrument instrument in All)
            {
                if (TierOf(instrument.Id) == tier) count++;
            }
            return count;
        }

        private static Instrument Find(string id)
        {
            id = ResolveActiveId(id);
            foreach (Instrument instrument in All)
            {
                if (instrument.Id == id) return instrument;
            }
            return null;
        }
    }

    /// <summary>Shared resources that arbitration protects.</summary>
    public static class WorkbenchResources
    {
        /// <summary>One capture recording at a time (background recorder).</summary>
        public const string CaptureRecording = "capture-recording";
        /// <summary>Physical GPIO Port H/D + TIM4 + DMA2 logic capture hardware.</summary>
        public const string BoardLogicHardware = "board-logic-hardware";
    }

    /// <summary>Busy-state change notification (always fired on change only).</summary>
    public sealed class BusyChangedEventArgs : EventArgs
    {
        public string InstrumentId;
        public bool Busy;
        public string Reason;
    }

    /// <summary>
    /// The workbench hub: live busy states + exclusive resource claims.
    /// UI-thread contract (see file header). Tests construct their own
    /// instance — no shared state.
    /// </summary>
    public sealed class WorkbenchHub
    {
        private readonly Dictionary<string, bool> _busy = new Dictionary<string, bool>();
        private readonly Dictionary<string, string> _reason = new Dictionary<string, string>();
        // R174.10: a HELD-DOWN instrument (the max-performance LA's doing).
        // Busy is "doing something right now"; disabled is "not allowed to
        // touch the board while this holds it". Different facts, different
        // rail readings — a held instrument is not busy, it is blocked.
        private readonly Dictionary<string, bool> _disabled = new Dictionary<string, bool>();
        private readonly Dictionary<string, string> _disabledReason = new Dictionary<string, string>();
        private readonly Dictionary<string, string> _claims = new Dictionary<string, string>();
        private readonly object _claimsGate = new object();

        /// <summary>Fired only when an instrument's busy state or reason really changes.</summary>
        public event EventHandler<BusyChangedEventArgs> BusyChanged;

        public bool IsBusy(string instrumentId)
        {
            bool busy;
            return _busy.TryGetValue(instrumentId, out busy) && busy;
        }

        /// <summary>The live reason text (null when idle).</summary>
        public string BusyReason(string instrumentId)
        {
            string reason;
            return IsBusy(instrumentId) && _reason.TryGetValue(instrumentId, out reason) ? reason : null;
        }

        /// <summary>
        /// Report a busy state. Returns true when anything changed (state or
        /// reason); the event fires only then. Throws on unknown instruments
        /// and on busy-without-reason — silent typos must not exist.
        /// </summary>
        public bool SetBusy(string instrumentId, bool busy, string reason)
        {
            if (!WorkbenchInstruments.IsKnown(instrumentId))
            {
                throw new ArgumentException("Unknown instrument id '" + instrumentId + "'.");
            }
            if (busy && string.IsNullOrWhiteSpace(reason))
            {
                throw new ArgumentException("A busy instrument needs a reason ('" + instrumentId + "').");
            }

            bool wasBusy = IsBusy(instrumentId);
            string wasReason = BusyReason(instrumentId);
            string newReason = busy ? reason : null;

            if (wasBusy == busy && wasReason == newReason)
            {
                return false;   // idempotent report — no event
            }

            _busy[instrumentId] = busy;
            if (busy) _reason[instrumentId] = reason;
            else _reason[instrumentId] = null;

            EventHandler<BusyChangedEventArgs> handler = BusyChanged;
            if (handler != null)
            {
                handler(this, new BusyChangedEventArgs
                {
                    InstrumentId = instrumentId,
                    Busy = busy,
                    Reason = newReason
                });
            }
            return true;
        }

        /// <summary>R174.10: fired only when an instrument's held-down state
        /// or its reason really changes.</summary>
        public event EventHandler<BusyChangedEventArgs> DisabledChanged;

        /// <summary>R174.10: is this instrument held down (not allowed to
        /// touch the board while the max-performance LA holds it)?</summary>
        public bool IsDisabled(string instrumentId)
        {
            bool disabled;
            return _disabled.TryGetValue(instrumentId, out disabled) && disabled;
        }

        /// <summary>R174.10: the live held-down reason (null when free).</summary>
        public string DisabledReason(string instrumentId)
        {
            string reason;
            return IsDisabled(instrumentId)
                && _disabledReason.TryGetValue(instrumentId, out reason) ? reason : null;
        }

        /// <summary>R174.10: hold an instrument down or release it. Throws on
        /// unknown instruments and on a hold without a reason — silent typos
        /// must not exist.</summary>
        public bool SetDisabled(string instrumentId, bool disabled, string reason)
        {
            if (!WorkbenchInstruments.IsKnown(instrumentId))
            {
                throw new ArgumentException("Unknown instrument id '" + instrumentId + "'.");
            }
            if (disabled && string.IsNullOrWhiteSpace(reason))
            {
                throw new ArgumentException(
                    "A held-down instrument needs a reason ('" + instrumentId + "').");
            }

            bool wasDisabled = IsDisabled(instrumentId);
            string wasReason = DisabledReason(instrumentId);
            string newReason = disabled ? reason : null;

            if (wasDisabled == disabled && wasReason == newReason)
            {
                return false;   // idempotent report — no event
            }

            _disabled[instrumentId] = disabled;
            if (disabled) _disabledReason[instrumentId] = reason;
            else _disabledReason[instrumentId] = null;

            EventHandler<BusyChangedEventArgs> handler = DisabledChanged;
            if (handler != null)
            {
                handler(this, new BusyChangedEventArgs
                {
                    InstrumentId = instrumentId,
                    Busy = disabled,
                    Reason = newReason
                });
            }
            return true;
        }

        // ------------------------------------------------------------------
        // Resource claims (exclusive, owner-tracked)
        // ------------------------------------------------------------------
        /// <summary>Who currently holds the resource (null when free).</summary>
        public string ClaimOwner(string resource)
        {
            if (resource == null) throw new ArgumentNullException("resource");
            lock (_claimsGate)
            {
                string owner;
                return _claims.TryGetValue(resource, out owner) ? owner : null;
            }
        }

        /// <summary>
        /// Try to take the resource. False + the current owner's id when
        /// someone else holds it. The SAME owner may re-claim (idempotent
        /// start). Unknown owner instruments throw.
        /// </summary>
        public bool TryClaim(string resource, string ownerInstrumentId, out string currentOwner)
        {
            if (resource == null) throw new ArgumentNullException("resource");
            if (!WorkbenchInstruments.IsKnown(ownerInstrumentId))
            {
                throw new ArgumentException("Unknown owner instrument '" + ownerInstrumentId + "'.");
            }

            lock (_claimsGate)
            {
                string held;
                if (_claims.TryGetValue(resource, out held) && held != ownerInstrumentId)
                {
                    currentOwner = held;
                    return false;
                }
                _claims[resource] = ownerInstrumentId;
                currentOwner = null;
                return true;
            }
        }

        /// <summary>
        /// Release the resource. Only the owner may release (a wrong-owner
        /// release returns false and changes nothing — defensive, no throw).
        /// </summary>
        public bool Release(string resource, string ownerInstrumentId)
        {
            if (resource == null) throw new ArgumentNullException("resource");
            lock (_claimsGate)
            {
                string held;
                if (!_claims.TryGetValue(resource, out held) || held != ownerInstrumentId)
                {
                    return false;
                }
                _claims.Remove(resource);
                return true;
            }
        }
    }

    /// <summary>
    /// The application-wide hub instance. UI code reports through this;
    /// tests build their own WorkbenchHub (no shared state in the suite).
    /// </summary>
    public static class Workbench
    {
        public static readonly WorkbenchHub Current = new WorkbenchHub();
    }
}
