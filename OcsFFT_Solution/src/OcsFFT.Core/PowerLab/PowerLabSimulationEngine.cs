// =====================================================================
// PowerLabSimulationEngine — the simulation engine round.
//
// What this is: the Power Lab's transient engine. The owner's contract
// for this round, in his words: implement the engine with full
// accuracy, use efficient commands from the start so there are minimal
// time bottlenecks and less load on the system; Play/Stop, Pause,
// speed (x1/x10/x100/x1000) and a display time-unit field (default
// seconds) whose value multiplies into the speed; and every part and
// wire INHERITS the project-wide temperature and humidity — the wire
// heats itself over time from its own current, humidity has a small
// but real effect, and TIME is part of the model (a wire carrying
// current for a while warms up and can fail).
//
// Topology (deliberately finer than the SPICE deck): the deck unions
// wires into ideal nets, but a real wire is copper with resistance.
// So the engine's vertices are CELLS — every component pin, every free
// wire end, every tap point — and each wire is split into resistive
// sub-edges between the vertices that sit on its path. Two pins that
// touch are one vertex; a pin lying on a wire body splits that wire,
// exactly the T-tap law the netlist asserts. Components (R/C/L/V/I)
// stamp between their own pin cells. The deck is CONSUMED as the
// reference: Create() cross-checks every R/C/L/V/I line of the
// NetlistResult (same refs, same values after the same SPICE suffix
// parser) and reads the .temp echo for the ambient.
//
// Solve: modified nodal analysis per sub-step with backward-Euler
// companions for C and L (no branch unknowns for L — its companion is
// a conductance h/L plus the history current), voltage-source branch
// rows, DenseLu factorization. Efficiency choices, up front as the
// owner asked:
//   * topology and row indices are computed ONCE in Create();
//   * purely resistive circuits solve ONCE per Step (no sub-stepping
//     beyond the thermal cap);
//   * sub-steps are capped (MaxSubstepsPerStep) so one timer tick can
//     never blow the frame budget — a starved engine falls behind the
//     wall clock honestly instead of stalling the UI;
//   * the step ceiling h is the smallest of: the caller's dt, the
//     thermal cap (3 s = ThermalTimeConstantS/10, keeps the explicit
//     thermal Euler stable and accurate), tau/4 for the fastest R-C or
//     L/R time constant built from COMPONENT values (parasitic wire
//     R is not a time constant), and 1/(20 f) for the fastest sine
//     source (20 samples per cycle).
//
// Thermal loop (round-6 contract, consumed here): every wire carries
// a stress that follows PowerLabWirePhysics.ThermalStep with the
// engine's own sub-step dt — sustained overcurrent grows it past 0.6
// (Stressed), 0.9 (Overload) and 1.0 (Broken = a real open: the edge
// stops conducting, the simulation KEEPS RUNNING, exactly the owner's
// melt-and-pause-like rule). The wire's temperature for its R(T) is
// ambient + stress x DefaultTemperatureRiseC (at stress 1.0 the wire
// is at the IPC rating's 10 C rise — the documented anchor), and
// humidity enters through ResistanceOhm's HumidityMultiplier (small,
// real, never dropped).
//
// Waveforms: every Step appends one sample (time, all vertex
// voltages, every wire's current and stress) into a bounded history —
// the shared ingestion the scope and plots will read next round.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.PowerLab
{
    public sealed class PowerLabSimulationEngine
    {
        // ---------------------------------------------- efficiency knobs

        /// <summary>One Step() never runs more sub-steps than this —
        /// the per-tick work is bounded no matter what dt the speed
        /// button produces (the engine falls behind honestly rather
        /// than stalling the UI thread).</summary>
        /// <summary>Per-Step sub-step ceiling (round-34: raised
        /// 512→16384). The cap does double duty: it bounds the work
        /// a single Step() may do (deterministic — no wall clock
        /// anywhere in the engine) and, when a pathological time
        /// constant (a closed switch's mΩ Thevenin τ) demands more
        /// sub-steps than the cap, h is stretched to dt/cap — the
        /// stretch FLOORS the march, so the step always lands
        /// exactly on dt: real-time clock, working speed knob, and
        /// identical behaviour every run regardless of session
        /// order. 16384 ≈ one real-time tick (52 ms) at the
        /// accuracy grid (h ≈ 3 µs), so the floor never degrades
        /// the phase for normal benches.</summary>
        public const int MaxSubstepsPerStep = 16384;

        // Round-34 diagnostics (read by the window's SIMTICK log
        // line; never used to steer the solver — behaviour stays
        // deterministic, no wall-clock anywhere in the engine).
        public double LastStepH { get; private set; }
        public int LastStepSubsteps { get; private set; }
        public int LastStepDone { get; private set; }
        // Round-63 (the speed-compensation round): whole source
        // periods the march SKIPPED inside the last Step after a
        // periodicity-verified boundary pair -- the SIMTICK
        // skipCyc= field and the self-test oracle read these.
        public long LastStepSkippedPeriods { get; private set; }
        public bool LastStepCycleSkipArmed { get; private set; }
        // Round-63.2: the verified span length of the last
        // Step (0 = no skip armed). The window's feed tiles
        // skip gaps with the span pattern ending at the gap --
        // the display twin of the engine's replay.
        public double LastSkipSpanSeconds { get; private set; }
        // Round-63.3: marched-only wall time of the last Step
        // (total minus probe-replay callbacks). The costNow
        // ceilings divide by THIS: a skip tick's replay (up to
        // 400k callbacks) otherwise reads as ~19 us/step of
        // "march cost" against a true ~0.65 us and strangles
        // every budget (2026-12-7 log). MarchMs == LastStepMs
        // on every non-skip tick, so the pre-63.1 cost law --
        // and every self-test pinned to it -- is unchanged.
        public double LastStepMarchMs { get; private set; }
        private double _replayMsAcc;
        // Skip denial telemetry (SIMTICK skipWhy=): 0 jumped or
        // not armed, 1 stride, 2 drift, 3 clip, 4 burn/melt in
        // span, 5 eligibility, 6 too small to arm.
        public int LastSkipDenyReason { get; private set; }
        // Sticky skip (Round-63.3): once a bench has jumped,
        // the engine stays in skip mode across ticks -- the
        // planned h snaps to the verified stride grid and the
        // drift tolerance widens x3 (jump length still
        // drift-budgeted) -- until 3 consecutive armed Steps
        // fail to jump or the frequency changes. Kills the
        // tick-to-tick skip/march flapping (2026-12-9 log:
        // stepMs alternating 1 ms / 400 ms "randomly").
        private bool _skipSticky;
        private bool _skipJumpedLastStep;
        private int _skipMiss;
        private double _skipStickySpan;
        private double _skipStickyFreq;

        /// <summary>Round-59: the matrix row count — the SIMTICK
        /// rows= field that tells the cost analysis whether the
        /// dense solve, the stamp walk or the noise dominates.</summary>
        public int MatrixRows { get { return _rows; } }
        public double LastStepMs { get; private set; }
        /// <summary>Round-38: sub-step factorizations the matrix-reuse
        /// compare skipped this Step (SIMTICK's skip= field).</summary>
        public int LastStepFactorSkips { get; private set; }
        // Runtime trace (2027-01-01, owner's logging demand):
        // per-STEP aggregates banked by counters in the hot loop
        // (never a log line per sub-step — that would itself
        // become the freeze). The window publishes them every
        // tick / every second; transitions log immediately.
        /// <summary>March-pass histogram of the last Step, final
        /// iteration count per committed piece: "1:3200,2:500,14:9"
        /// (bucket 15 = 14+ / exhausted). The 14-pass tail is the
        /// LM2576 cost signature; empty until the first Step.</summary>
        public string LastPassHist { get; private set; }
        private readonly int[] _passHist = new int[16];
        /// <summary>Lifetime LU Factor() calls (all call sites).</summary>
        public long FactorCalls { get; private set; }
        /// <summary>Terse clamp witness of the last Step: why the
        /// granted dt/h differs from the pure physics plan
        /// ("landShort T/12.5", "capAbs=...", "edgeSnap", ...),
        /// empty when the plan ran unclamped.</summary>
        public string LastStepClamp { get; private set; }
        // Sub-phase split of the last Step (stamp / LU factor /
        // solve, microseconds per sub-step averaged over every
        // pass site) — separates stamp diet from LU cost.
        public double PhStampUs { get; private set; }
        public double PhFactorUs { get; private set; }
        public double PhSolveUs { get; private set; }
        private long _phStampAcc, _phFactorAcc, _phSolveAcc;
        // Switching-regulator witnesses (last reg commit):
        // foldback state, trip fraction, duty, peak switch current.
        public double RegFreqScale { get; private set; }
        public double RegTripFrac { get; private set; }
        public double RegDuty { get; private set; }
        public double RegIswPeak { get; private set; }
        // 2027-01-08: last completed boost-cycle diag latch
        // (mxvsw/il/mt/blk/ph) for SIMTRACE bdiag= / RUN_EVAL.
        public string RegBoostDiag { get; private set; }
        // 2027-01-11: diode-consistency guard witness, ridden on
        // bdiag= (dg=fires/evals dgmis= dgoff= mb= ms=). The
        // 2027-01-11 rerun of the 6786bc6 guard was bit-identical
        // to 01-10 and the log carried no fire witness -- it could
        // not distinguish guard-fired-but-ineffective, guard-never-
        // evaluated (march exit bypass), and stale binary. dg=
        // presence itself proves the new build; mb= (_marchBadN,
        // unconverged march commits) and ms= (_marchSingN, singular/
        // non-finite march aborts) name the bypass exits.
        private long _dgFires;
        private long _dgEvals;
        private double _dgMaxMis;
        private double _dgMaxOff;
        public double RegVfb { get; private set; }
        /// <summary>Honest final-solve residual (Round-49) of the
        /// last Step — the KCL equation error max |A x - b|.</summary>
        public double LastResid { get { return _lastResid; } }
        /// <summary>Resistor stamp-consistency residual (V) of the
        /// last Step: max over plain resistors of |dv - Iprev*R_eff|
        /// at the committed point. KVL/branch-law witness.</summary>
        public double LastResidR { get; private set; }
        private double _lastHLogged;

        /// <summary>Thermal sub-step ceiling: ThermalTimeConstantS/10
        /// — keeps the explicit thermal Euler both stable and accurate
        /// (10 % of the time constant per step).</summary>
        public const double MaxThermalStepSeconds =
            PowerLabWirePhysics.ThermalTimeConstantS / 10.0;

        /// <summary>Samples kept in the waveform history (bounded —
        /// the owner's "no bottlenecks" rule; the oldest fall off).</summary>
        public const int MaxSamples = 4096;

        /// <summary>Node leakage to the datum (siemens): 100 GΩ. A
        /// fully severed island — every wire melted — keeps a defined
        /// voltage instead of a singular matrix, so the run NEVER dies
        /// on topology (the owner's melt rule: the cut happens, the
        /// simulation keeps going). Against any real node conductance
        /// ≥ 1e-6 S the relative error stays ≤ 1e-5 — far under the
        /// 95 % physics floor.</summary>
        public const double GminSiemens = 1e-11;

        // ----------------------------------------------------- topology

        private sealed class Vertex
        {
            public string Key;          // "x,y" cell key
            public string DisplayName;  // "R1.1" when a pin sits here
            public int Row = -1;        // matrix row (-1 = datum/unused)
            public int Net;             // R82.7: probe-bus vertex this cell
                                        // belongs to (0 = none) — label nets
                                        // join through LEAD RESISTORS, so two
                                        // pins on one label net are distinct
                                        // vertices and a pin-vertex equality
                                        // test misses the net's own elements.
            public bool Used;           // stamped by copper or a part
        }

        private sealed class WireSub
        {
            public int A;
            public int B;
            public double LengthMm;
            // Round-29: the series-L companion's history current —
            // the wire is an RLC line, not an ideal short.
            public double IPrev;
            // Total terminal current of the RLC companion (series
            // branch plus shunt capacitance), committed with the solve.
            public double ITotalLast;
            // Round-33 (the owner's FPS bottleneck): the stamp
            // re-evaluated the full copper law (ρ(T), humidity)
            // for EVERY sub-edge of EVERY wire on EVERY sub-step —
            // with thousands of sub-steps per tick that physics was
            // the hot loop. Temperature moves ~0.01 °C per
            // sub-step, so the resistance is cached until it
            // drifts more than 0.25 °C (≈0.1 % R — below the
            // melt law's own tolerance).
            public double RCached;
            public double RCachedTempC = double.NaN;
            // Round-61: the wire's RLC parasitics are geometry-only
            // constants (1 nH/mm, 0.1 pF/mm) — cache them per
            // sub-edge at build instead of two multiplies on every
            // sub-step (bit-identical values, exact same products).
            public double LwH;
            public double CwF;
        }

        private sealed class WireEdge
        {
            public string WireId;
            public double DiameterMils;
            public readonly List<WireSub> Subs = new List<WireSub>();
            // Stress and Broken LIVE ON THE SHEET WIRE
            // (SchematicWire.ThermalStress / .Broken): the sheet's
            // AdvanceWireThermals is the single thermal authority —
            // the WirePanel reads it, the netlist honours it, and the
            // engine only feeds it the currents it solved for.
            // Round-34: the LIVE sheet-wire reference, resolved once
            // when the netlist is built. The stamp path consults it
            // EVERY sub-step (EdgeBroken / temperature) — a per-sub-
            // step FindWire(id) was an O(sheet-wires) string scan per
            // wire sub-segment per sub-step: ~10 µs of pure lookup
            // per solve on a drawn sheet (measured: sim ran 0.13x
            // real-time). The live reference reads the same fields
            // the lookup would return — identical semantics, O(1).
            public SchematicWire SheetWire;
        }

        private sealed class ElR
        { public int A, B; public double Ohm;
          public SchematicComponent Comp;    // live ref: burn reads it
          // Round-67: a named-ground tie (same-name gnd symbols
          // joined by a near-zero resistance). Comp is null; the
          // tau scan must skip it or 1 mOhm strangles the march
          // exactly like the round-66.6 diode-Rs poisoning.
          public bool IsGroundTie;
          // Round-67 fix: the rating-scaled thermal law cached per
          // element (recomputed only when its rating inputs move) —
          // a hot sub-step must not re-derive Sqrt/divides or chase
          // part-id strings (the 1 MHz cost bench caught it).
          public bool ThLawInit;
          // R83: relay contact element — the conductance is stamped
          // ONLY when the relay's armature state (plus its bounce
          // chatter) says closed; an open contact stamps nothing
          // (the honest air gap, exactly like the switch law).
          public bool RelayContact;
          public bool RelayClosed;
          public double RelayRonOhm;
          // R83: the 3-pin trimmer split (PotSplit 1 = A->wiper
          // carries pos, 2 = wiper->B carries 1-pos; 0 = plain).
          public int PotSplit;
          public double PotTotal;
          public double ThLawPr, ThLawSetRth, ThLawSetTau;
          public double ThRth, ThTau;
          public bool ThIsMeter;
          // Round-30e: which throw of a multi-throw switch this
          // contact element carries (0 = common–A, 1 = common–B);
          // 0 for every ordinary resistor.
          public int SwitchSlot;
          // Round-23 parasitics: series lead/body inductance (H) and
          // parallel body capacitance (F) — both model-driven, both
          // stamped every sub-step; IPrev is the L companion history.
          public double LsH; public double CpF; public double IPrev;
          // Round-27/28: AC-honest + spike-proof burn state. A
          // waveform's INSTANTANEOUS peak is 2x its average, and a
          // numerical spike is orders of magnitude over rating for
          // ONE sub-step — neither may burn a healthy part. The law
          // (docs/power-lab-transients.md): a 20 ms average when the
          // voltage flipped sign recently (alternating), a 5 ms
          // average on steady DC, and the burn only after the average
          // stays over the rating for a 10 ms HOLD — plus a 1000x
          // instantaneous catastrophic threshold (arcing class).
          public double AvgW;
          public double HoldS;
          // Round-82: sustained 1000x overpower hold
          public double InstHoldS;
          public double LastDvSign;
          public double LastFlipT;
          public bool Flipped;
          // Round-59: Johnson scale sqrt(2kT/R) snapshotted at Step
          // start (T mirrors once per Step) — the per-sub noise is
          // NoiseS0/sqrt(h), one shared sqrt per sub-step.
          public double NoiseS0; }
        private sealed class ElC
        {
            public int A, B;
            public double Farad;
            public double Vprev;   // capacitor state voltage (BE)
            public double Iprev;   // round-24: series-branch current
            public double PLast;   // round-24: last dissipated watt
            public double RthOhm;  // round-26: cached Thevenin (0 = not computed)
            public SchematicComponent Comp;
        }
        private sealed class ElL
        {
            public int A, B;
            public double Henry;
            public double Iprev;
            public double RthOhm;  // round-26: cached Thevenin (0 = not computed)
            public double CpF;     // round-28: winding self-capacitance
            // Round-64: Johnson scale sqrt(2kT/DCRhot) snapshotted
            // at Step start (the ElR.NoiseS0 law) -- the winding's
            // copper hisses like every other resistor in the sheet.
            public double NoiseS0;
            public SchematicComponent Comp;   // round-25: live fields
        }

        /// <summary>Round-29: the resistor's temperature-corrected
        /// value — film/wirewound TCR in ppm/°C against the 25 °C
        /// reference every other tempco in this engine uses. ONE
        /// helper shared by the stamp and the state commit (the
        /// duplicated-math law): at the 25 °C power-up state the
        /// factor is exactly 1, so no steady-state bar moves.</summary>
        private static double ResEffectiveOhm(ElR er)
        {
            double r = er.Ohm;
            SchematicComponent c = er.Comp;
            // Run-14: the two thermistor laws share this helper with
            // the stamp, the state commit and the readbacks — one
            // function, every path sees the same resistance.
            if (c != null && c.ResThermMode == 1)
            {
                // NTC: R = R25 · exp(B·(1/T − 1/298.15)), T in K —
                // the datasheet beta model (NTCLE100E3103:
                // B25/85 = 3977 K reproduces 10 k @ 25 °C and
                // 1070 Ω @ 85 °C exactly, the published table).
                double tK = c.ThermalTempC + 273.15;
                if (tK < 1.0) tK = 1.0;
                r = er.Ohm * Math.Exp(
                    c.ResThermB * (1.0 / tK - 1.0 / 298.15));
            }
            else if (c != null && c.ResThermMode == 2)
            {
                // PTC polymer: flat R25 below the switch
                // temperature, exponential knee above it — the
                // shape of a real PPTC R/T curve (the datasheet
                // graph is not tabulated; the knee is calibrated
                // so Ihold sits below Ts and Itrip above it).
                if (c.ThermalTempC > c.ResPtcTsC)
                {
                    r = er.Ohm * Math.Exp(c.ResPtcK
                        * (c.ThermalTempC - c.ResPtcTsC));
                }
            }
            else if (c != null && c.ResTcrPpm != 0.0)
            {
                r *= 1.0 + c.ResTcrPpm
                    * (c.ThermalTempC - 25.0) * 1e-6;
            }
            if (r < 1e-12) r = 1e-12;
            return r;
        }

        /// <summary>Round-82: switching-aware EMA time constant.
        /// For switching circuits (fsw > 1 kHz), use tau = 1/(20*fsw)
        /// to track the switching envelope. For linear/low-freq, use
        /// the standard 20ms (AC) or 5ms (DC) tau.</summary>
        private double GetSwitchingAwareTau(double h, double hintFreqHz)
        {
            // Detect switching frequency from source components
            double fsw = 0.0;
            for (int i = 0; i < _qs.Count; i++)
                if (_qs[i].Comp != null && _qs[i].Comp.RegFswHz > 0.0)
                    fsw = Math.Max(fsw, _qs[i].Comp.RegFswHz);
            for (int i = 0; i < _ms.Count; i++)
                if (_ms[i].Comp != null && _ms[i].Comp.RegFswHz > 0.0)
                    fsw = Math.Max(fsw, _ms[i].Comp.RegFswHz);
            for (int i = 0; i < _regs.Count; i++)
                if (_regs[i].Comp != null && _regs[i].Comp.RegFswHz > 0.0)
                    fsw = Math.Max(fsw, _regs[i].Comp.RegFswHz);

            if (fsw > 1000.0) // switching circuit detected (>1 kHz)
            {
                // Tau = 1/(20*fsw) tracks the switching envelope
                // e.g., 100 kHz -> 500 µs, 1 MHz -> 50 µs
                return 1.0 / (20.0 * fsw);
            }
            // Fallback to standard tau based on hint
            return hintFreqHz > 1000.0 ? 0.005 : 0.020;
        }

        /// <summary>Run-14: the ZnO varistor law and its small-signal
        /// conductance at one operating point — i = sign(V)·(IRef·
        /// (|V|/VRef)^α + gleak·|V|), g = di/dV. The ohmic gleak is
        /// budgeted so the TOTAL leakage equals the datasheet
        /// IR ≤ 50 µA at 83 % of VRef (the published test
        /// condition) and keeps g &gt; 0 at every voltage so the
        /// matrix never sees a zero pivot. One helper serves the
        /// stamp, the state commit, DetectBurns and the readback —
        /// the same one-math contract ResEffectiveOhm carries.</summary>
        private static void MovCurrentG(SchematicComponent c,
            double vd, out double i, out double g)
        {
            double vr = c.VaristorVRef;
            double ir = c.VaristorIRef;
            double al = c.VaristorAlpha;
            if (vr <= 0.0 || ir <= 0.0 || al <= 0.0)
            {
                i = vd * 1e-9; g = 1e-9;
                return;
            }
            double a = Math.Abs(vd);
            double s = vd < 0.0 ? -1.0 : 1.0;
            double iMov = a > 0.0 ? ir * Math.Pow(a / vr, al) : 0.0;
            double gMov = a > 0.0 ? al * iMov / a : 0.0;
            // Leakage budget: at 83 %·VRef the power law already
            // carries i_mov; the companion carries the REST of the
            // 50 µA spec so the sum lands on it exactly.
            double refV = 0.83 * vr;
            double iAtRef = ir * Math.Pow(0.83, al);
            double gleak = (c.VaristorLeakA - iAtRef) / refV;
            if (gleak < 1e-12) gleak = 1e-12;
            i = s * (iMov + gleak * a);
            g = gMov + gleak;
        }

        /// <summary>Round-25: the inductor's companion conductance g
        /// and history factor k — ONE implementation shared by the
        /// stamp and the state commit (duplicated math is how the
        /// two drift apart). Model: DCR in series, soft saturation
        /// L/(1+(I/Isat)²); with DCR=0 and Isat off this is exactly
        /// the old ideal-L pair (g=h/L, k=1).</summary>
        /// <summary>Round-64: the fixed-core turn-law factor
        /// x = √(L/RefH) (clamped [0.2, 5]) — the shelf quotes
        /// DCR/Isat at the package's reference inductance; a coil
        /// wound for 100× the inductance in the same package has
        /// ~10× the turns: DCR×x, Isat/x. RefH = 0 (direct field
        /// edits, legacy sheets) returns 1 — bit-identical to the
        /// pre-64 law.</summary>
        private static double IndScaleX(ElL l)
        {
            SchematicComponent cc = l.Comp;
            if (cc == null) return 1.0;
            // Round-64: ONE turn-law implementation, shared with
            // the Properties panel's effective-value display.
            return PowerLabInductorModels.TurnFactor(
                l.Henry, cc.IndRefH);
        }

        /// <summary>Round-64: the winding's series resistance the
        /// SOLVE sees — shelf DCR scaled by the turn law, then
        /// copper tempco (Round-29: the hot value, shared by the
        /// companion, the i²·DCR heat and the power readback --
        /// one law, three callers). At RefH = 0 this is exactly
        /// the pre-64 cold×tempco computation.</summary>
        private static double IndDcrHot(ElL l)
        {
            SchematicComponent cc = l.Comp;
            if (cc == null) return 0.0;
            double dcr = Math.Abs(cc.IndDcrOhm);
            double x = IndScaleX(l);
            if (x != 1.0) dcr *= x;
            if (dcr > 0.0 && cc.IndTempcoPpm != 0.0)
            {
                dcr *= 1.0 + cc.IndTempcoPpm
                    * (cc.ThermalTempC - 25.0) * 1e-6;
                if (dcr < 0.0) dcr = 0.0;
            }
            return dcr;
        }

        private static void LCompanion(ElL l, double h,
            out double g, out double k)
        {
            SchematicComponent cc = l.Comp;
            // Round-29 + Round-64: hot, turn-scaled DCR (see
            // IndDcrHot) -- the cold value alone once hid a real
            // coil's +39 % copper rise at 100 °C from the solve.
            double dcr = IndDcrHot(l);
            double isat = cc != null ? cc.IndIsatA : 0.0;
            if (isat > 0.0)
            {
                // Round-64: Isat scales inversely with turns.
                double xs = IndScaleX(l);
                if (xs != 1.0) isat /= xs;
            }
            double leff = l.Henry;
            if (isat > 0.0)
            {
                double x = Math.Abs(l.Iprev) / isat;
                leff = l.Henry / (1.0 + x * x);
                if (leff < l.Henry * 1e-4) leff = l.Henry * 1e-4;
            }
            if (leff <= 0.0) { g = 0.0; k = 1.0; return; }
            if (dcr > 0.0)
            {
                // Round-41: the series branch is DCR plus the BE
                // inductor's equivalent resistance leff/h — BOTH in
                // ohms. The old `h / leff` added siemens to ohms
                // and collapsed every modelled coil (the family
                // default applies DCR — PowerLabInductorModels)
                // into ~1/dcr ohms: a plain wire. That is the
                // owner's «سلف‌ها هیچ عملکردی ندارن» — m/µ looked
                // dead, nano only differed because h/L then
                // dominated the bogus sum.
                g = 1.0 / (dcr + leff / h);
                k = 1.0 - g * dcr;
            }
            else
            {
                g = h / leff;
                k = 1.0;
            }
        }
        /// <summary>Round-15: the extra waveform arguments and the
        /// stateful bits of the non-DC generators — duty/burst/
        /// poisson geometry, the white-noise filter memory and the
        /// Poisson spike scheduler. One instance per ElV/ElI; the
        /// args are set by ParseSourceValue, the state advances
        /// only when the stamp asks (readbacks evaluate without
        /// consuming randomness or moving the schedule).</summary>
        private sealed class WaveGen
        {
            // ---- arguments (parse fills these) ----
            public double DutyPct = 50.0;   // square/burst high fraction
            public double BurstN;           // pulses per burst (wave 5)
            public double BurstGapS;        // silence after each burst
            public double WidthS;           // poisson pulse width (wave 6)
            public double FcHz;             // white-noise corner (wave 7)
            public double SpikeRateHz;      // spike arrival rate (wave 8)
            public double SpikeDecayS;      // spike exponential decay
            // ---- runtime state (eval advances on the stamp path) ----
            public double NoiseY;           // one-pole filter memory
            public double NextSpikeT = -1.0;// next Poisson arrival (s)
            public double SpikeStartT = -1.0;
            public double SpikeAmp;
        }
        private sealed class ElV
        {
            public int A, B;
            public double Dc;
            public double Offset;
            public double Amp;
            public double FreqHz;
            public bool Sine;
            // Round-15: waveform kind — 0 DC, 1 sine, 2 square,
            // 3 triangle, 4 sawtooth, 5 burst, 6 poisson pulse
            // train, 7 white noise, 8 spikes. Sine stays the
            // "not DC" gate the ripple/variable paths trust; the
            // parser keeps the two in step.
            public int Wave;
            public WaveGen G = new WaveGen();
            public double RiseS;   // edge time from SourceRiseTimeS
            // Real-source layer (round-14), canonical SI:
            public double RsPos;        // series output Z, pos lead (ohm)
            public double RsNeg;        // series output Z, neg lead (ohm)
            public double CapF;         // differential output cap (F)
            public double NoiseRms;     // additive white noise (V rms)
            public double TempcoPpm;    // output tempco (ppm/C, ref 20 C)
            public double RippleVpp;    // DC ripple (V p-p), sine ignores
            public double RippleHz;
            public double LeakOhm;      // terminal leakage (ohm), humidity-scaled
            // Round-17: live component ref (variable + limit read it
            // every solve) and the CC-clamp state.
            public SchematicComponent Comp;
            public bool LimitNow;
            public double LimitAmp;
            public string LastValue;   // live static-Value edit (round-22)
        }
        private sealed class ElI
        {
            public int A, B;
            // Round-15 build fix: no Dc here — a current source's
            // DC value lives in Amp (the old parser wrote Dc only
            // on the SINE path and nothing ever read it: CS0649).
            public double Offset;
            public double Amp;
            public double FreqHz;
            public bool Sine;
            public int Wave;            // round-15: same kinds as ElV
            public WaveGen G = new WaveGen();
            public double RiseS;
            public double ShuntOhm;     // output impedance across terminals
            public double CapF;
            public double NoiseRms;     // additive white noise (A rms)
            public double TempcoPpm;
            public double RippleVpp;
            public double RippleHz;
            public double LeakOhm;
            public SchematicComponent Comp;   // round-17 live commands
            public string LastValue;   // live static-Value edit (round-22)
        }
        /// <summary>Round-23: the BJT branch — three nodes (C B E),
        /// the live component (β, burn rating, temperature) and the
        /// last operating point the companion was built from.</summary>
        private sealed class ElQ
        {
            public int C, B, E;
            public SchematicComponent Comp;
            public bool Npn;
            public double IcLast;   // collector current at the COMMITTED
                                    // operating point (round-65.1: refreshed
                                    // in CommitHistory from the stamped
                                    // Norton pair, the round-16 diode law —
                                    // the stamp-time value reads ~1e6 A on
                                    // the first-step jump and burned parts)
            // Round-65.2: the eq-NPN Norton pair + terminal
            // Jacobian for the committed-point refresh (the
            // round-65.1 fields superseded):
            //   ib_lin = Nb0 + J00·vbe' + J01·vbc'
            //   ic_lin = Nc0 + J10·vbe' + J11·vbc'
            // physical currents fold s at evaluation.
            public double Nb0, Nc0, J00, J01, J10, J11;
            // Round-65.1: pn-junction limited voltages (SPICE
            // pnjlim): the internal junction state each junction
            // last stamped at (raw, vcap-clamped — round-65.2).
            public double VbeLin, VbcLin;
            // Round-65.2: committed charge histories (C) for the
            // depletion + diffusion companions.
            public double QjeP, QjcP, QfP, QrP;
            // R82.18: the committed TIMEPOINT terminal voltages —
            // the BE companion anchors. The companion's anchor must
            // be FIXED across the substep's march passes (SPICE
            // semantics: the capacitor fights the step from the last
            // timepoint, and the device Newton converges against it);
            // anchored at the pass iterate it creeps with every pass,
            // the march converges to anchor+residual instead of the
            // honest substep solution, the ladder burns retries and
            // the damped commits halve the climb (the storage
            // fixture's ~50x-slowed turn-on: 37.4 mA at 1 us where
            // the honest charge-control rise takes ~20 ns).
            public double VbeTp, VbcTp;
        }

        /// <summary>Round-65: the MOSFET branch — drain, gate,
        /// source, bulk vertices as wired (the bulk may share the
        /// source vertex in every discrete hookup), the live
        /// component (Vth/Kp/lambda/caps/body diode) and the last
        /// drain current, physical into D. The capacitance
        /// histories are committed terminal voltages.</summary>
        private sealed class ElM
        {
            public int D, G, S, B;
            public SchematicComponent Comp;
            public bool Nch;
            public double IdLast;   // physical into D at the COMMITTED
                                    // point (round-65.1 refresh, as ElQ)
            // Round-65.1: channel + body-diode Norton pairs
            // (eq-drain coords): idch_lin = IdIeq + IdGm·vgs'
            // + IdGds·vds'; idio_lin = DiIeq + DiGd·vbd.
            public double IdIeq, IdGm, IdGds, DiIeq, DiGd;
            public double VbdLin;   // body-diode pnjlim point
            public double VgsPrev;   // Cgs linear companion history
            // Round-65.2: channel trust-region limiter state +
            // nonlinear charge histories (Cgd junction charge in
            // the reversed VG−VD variable, Cbd body junction).
            public double VgsLin, VdsLin, QgdP, QbdP;
        }

        /// <summary>Round-66: the IGBT branch — collector C, gate G,
        /// emitter E (SPICE order), the live component (IgVth/IgKp
        /// …, caps, co-pack diode) and the committed collector
        /// current. Channel math rides the MOSFET stamp in
        /// eq-drain coords with a pn-drop offset current
        /// channel = kp·VovE·VovE(clamped by vp) — Codazzi's
        /// square-law variant simplified to the level-1 law the
        /// mirror validated against the IRGB20B60PD1 VCE(on) point.
        /// The co-pack diode lives anode=E/cathode=C with its own
        /// pnjlim point VdLin; VgePrev/VcePrev are the linear-cap
        /// BE histories; QgcP is the Miller junction-charge
        /// history.</summary>
        private sealed class ElG
        {
            public int C, G, E;
            public SchematicComponent Comp;
            public double IcLast;   // channel current INTO C at the
                                    // COMMITTED point (without the
                                    // avalanche leak leg)
            public double IdIeq, IdGm, IdGds;   // channel Norton pair
            public double DiIeq, DiGd;          // co-pack diode pair
            public double VgeLin, VceLin;       // channel trust region
            public double VdLin;                // diode pnjlim point
            public double VgePrev, VcePrev;     // linear-cap histories
            public double QgcP;                 // Cgc charge history
        }

        /// <summary>Round-66: the TRIAC branch — MT2 (anode A),
        /// G, MT1 (cathode K): the live component (quadrant
        /// thresholds, Voff+rd slope, Ig0/gate law) and the
        /// latch state. On is the COMMITTED latch (drives the
        /// march's stamping decision via StampOn); Dir is the
        /// firing sign ±1; VakPrev is the committed voltage for
        /// the dV/dt retrigger; ItLast the committed on-current.
        /// GStamp/IeqStamp are the on-state Norton pair re-evaluated
        /// at commit (the round-16 diode law) so the committed
        /// current is the branch's own companion at the committed
        /// voltages — never the linearization point's.</summary>
        private sealed class ElT
        {
            public int A, G, K;
            public SchematicComponent Comp;
            public bool On;          // committed latch
            public bool Latched;     // IL reached since firing
            public bool StickOn;     // fired this sub-step (sticky)
            public bool StampOn;     // this sub-step's stamp decision
            public int Dir;          // +1 / -1 firing sign (on-state)
            public double VakPrev;   // committed Vak (dV/dt + cap)
            public double ItLast;    // committed |It|
            public double GStamp, IeqStamp;
            public double AvgW, HoldS;   // burn EMA state (on-state)
        }

        /// <summary>Round-66: the DIAC branch — symmetrical
        /// breakover switch: committed On/Dir, Vak history for
        /// the BE capacitor, ItLast signed toward A, plus the
        /// diode-mirror burn state (EMA τ=20 ms + 10 ms hold — the
        /// discharge pulses carry ~5 W instant vs ~6 mW average,
        /// so the instant law of the transistor families would
        /// false-burn every firing).</summary>
        private sealed class ElX
        {
            public int A, K;
            public SchematicComponent Comp;
            public bool On;
            public bool StickOn;
            public bool StampOn;
            public int Dir;
            public double VakPrev;
            public double ItLast;    // signed, into A
            public double GStamp, IeqStamp;
            public double AvgW, HoldS;
        }

        /// <summary>Round-66: the incandescent lamp branch — two
        /// terminals, the committed current, and the filament
        /// state lives on the component (ThermalTempC = filament
        /// temperature K, DiodeLight = glow, Burned = melted open).
        /// Stamps conductance 1/R(T) (+1e-12 when burned).</summary>
        private sealed class ElLamp
        {
            public int A, B;
            public SchematicComponent Comp;
            public double ItLast;   // committed branch current A->B
            public double MeltS;    // seconds at/above the melt temp
        }

        /// <summary>Round-67: the op-amp branch — five terminals
        /// (in+, in-, out, v+, v-), the dominant-pole output state
        /// (State, the unclamped drive voltage integrated per
        /// sub-step by AdvanceOpamps), and readback memory. The
        /// stamp is a Thevenin source: State clamped to the live
        /// rails behind Ro. Unpowered (rails below OpMinSupplyV)
        /// the drive collapses to the negative rail — there is NO
        /// ideal-gain path around the supply pins.</summary>
        private sealed class ElOp
        {
            public int Ip, In, Out, Vp, Vn;
            public SchematicComponent Comp;
            public double State;    // internal drive voltage (V)
            public double StampHist; // last stamp's history term
            public double StampG;    // last stamp's effective gain
            public double ItLast;   // output current (A, out of OUT)
            public double PLast;    // supply dissipation (W)
            public bool Powered;    // last advance: rails alive
        }

        /// <summary>Round-71: the linear regulator branch — the
        /// pass device between IN and OUT with an ADJ sense pin
        /// (fixed parts leave it open/unwired) and a ground
        /// return for Iq. No extra MNA row: the output side is a
        /// Norton (g, ihist) pair evaluated at the previous
        /// solve, replayed through the committed state — the
        /// op-amp/xfmr elimination discipline. Committed state:
        /// State = pass headroom (Vdrop state, the memory),
        /// Tripped = thermal-shutdown latch (hysteresis),
        /// Iin/Iout = terminal currents, PLast = dissipation.</summary>
        private sealed class ElReg
        {
            public int In, Out, Adj, Gnd;
            public SchematicComponent Comp;
            public double State;     // over-differential hold timer (s)
            public double StampG;    // output Norton conductance
            public double StampHist; // output Norton history (A)
            public double StampGin;  // input pass conductance (S)
            public bool StampAffine;
            public double StampInCoeff, StampAdjCoeff, StampGndCoeff;
            public double StampOutCoeff, StampConst;
            public double IinLast;   // input current (A, into IN)
            public double IoutLast;  // output current (A, out of OUT)
            public double IadjLast;  // adjust current (A, out of ADJ)
            public double PLast;     // pass dissipation (W)
            public bool Tripped;     // thermal shutdown latch
            // ---- Round-72 switching state (class 2, LM2596) ----
            public double Phase;     // oscillator phase 0..1
            public double Duty;      // committed duty cycle 0..1
            public double Integ;     // PI integrator (duty units)
            public double FreqScale; // current-limit freq foldback
            public bool FsHiSide = true; // FSCALE_CROSS witness side (2027-01-05)
            public double FbPrevCyc;   // vfb at last phase wrap (trend)
            public double FbTrend;     // EMA of per-cycle dvfb
            public bool FbRising;      // FbTrend > eps at last wrap
            public double IswPeak;   // peak switch A this cycle
            public double IswAvg;    // EMA switch current (A)
            public double IswLast;   // switch current last commit (A)
            // 2027-01-08 boost diag: max solved vsw while SwOn
            // this cycle + coil current / march passes / blanking
            // / phase at that commit (reset at wrap).
            public double DiagMxVsw;
            public double DiagMxIl;
            public int DiagMxMt;
            public double DiagMxBlk;
            public double DiagMxPh;
            // 2027-01-09: falling-edge capture (first off-commit
            // after on-time) + previous-commit SwOn tracker.
            public double DiagFallVsw;
            // 2027-01-12: capture-split witness fields (bdiag
            // fvd=/fvdl=/fva=/fmv=) -- the fvsw paradox (post-march
            // capture SW=25.27 vs dgmis=dgoff=0.00 at 1.1M breaks)
            // needs the diode state AT capture and the main-solve
            // SW stashed before the march.
            public double DiagMainVsw;
            public double DiagFallVd;
            public double DiagFallVdl;
            public double DiagFallVa;
            // 2027-01-14: capture-split v2 (fh=/fkx=/fdi=/fgs=/
            // fgj=/fsp=/fmvd=/fcv= orow=/arow= on bdiag).
            public double DiagFallH;
            public double DiagFallKx;
            public double DiagFallDi;
            public double DiagFallGs;
            public double DiagFallGj;
            public double DiagFallSp;
            public double DiagFallMvd;
            public double DiagFallCv;
            public int DiagFallOr;
            public int DiagFallAr;
            // 2027-01-15: capture-split v3 (fvl=/fadj=/fout=/
            // fcv2=/fwp=/woth=/fwl=/fwp2=/woth2=/krow=).
            public double DiagFallVl;
            public double DiagFallAdj;
            public double DiagFallOut;
            public double DiagFallCv2;
            public double DiagFallWIp;
            public double DiagFallWIp2;
            public double DiagFallWl;
            public int DiagFallWOth;
            public int DiagFallWOth2;
            public int DiagFallKrow;
            // 2027-01-17: boost FB sense filter state (the PI
            // reads the bandwidth-limited sense, not the raw
            // per-substep pin ripple).
            public double VfbFilt;
            // 2027-01-18: boost applied-duty tracker + the
            // previous commit's zero-above-ref state (release
            // edge reseeds Integ to DutyAvg; see CommitBoostReg).
            public double DutyAvg;
            public bool ZeroOff;
            public double DiagFallIl;
            public int DiagFallMt;
            public bool DiagPrevOn;
            public bool SwOn;        // switch state for next stamp
            public bool SwInit;      // integrator seeded
            public double SoftT;     // round-75 soft-start timer (s)
            // R82.8 (owner root A complement): time-weighted trip
            // fraction. TripN/CycN counts substeps, so TripFrac read
            // ~h/T — 0.042 at the design h but 0.0023 at the
            // collapsed h, which walked satOverload across its 0.001
            // gate and left SW-C at a shallow fscale=0.307 fold
            // (Vload 3.635, 35 mV above the window). Fractions of
            // CYCLE TIME are h-invariant.
            public double TripH;     // h accumulated while tripping
            public double CycH;      // h accumulated this cycle
            // R82.7.3: lifetime loop-belief witnesses. The owner's
            // R82.7.2 SW-O state (vout 1.53 = the DCM equilibrium of
            // duty 0.1098, integ 0.08892, err +0.417, soft fully
            // ramped, alive) is law-impossible — integ can only sit
            // there if the loop's BELIEF (vfbEff/err/ki) differed
            // from the printed endpoints. These four never reset:
            // they separate "vout was high and collapsed late" from
            // "the loop was CONTENT at vfb ~ 0.38" in one run.
            public double FbHi;      // max vfbEff the commit ever saw
            public double FbLo = 1e9; // min vfbEff the commit ever saw
            public double ErrLast;   // last err fed to the integrator
            public double KiLast;    // last ki actually used
            // R82.7.4: WHEN the extremes happened and what the loop
            // was doing then — converts the law-impossible endpoint
            // (integ 0.0902 + fbLo -0.4352 + alive-always) into a
            // trajectory: early startup transient vs late collapse.
            public double FbHiT = -1.0;  // engine time of the FbHi update
            public double FbLoT = -1.0;  // engine time of the FbLo update
            public double DutyLo;    // r.Duty at the FbLo moment
            public int BurstLo;      // r.BurstOn at the FbLo moment
            public int EdgesN;       // burst re-arm edge count (lifetime)
            public double IlMn = 1e9; // SwL.Iprev min (coil reversal?)
            public double IlMx = -1e9; // SwL.Iprev max
            // R82.7.5: WILD-SOLVE capture. The fbLo excursion (-1.74 V
            // on OUT at t=135us) cannot come from any element law —
            // suspect: numerically diverged march iterates committed
            // into COUT's history (one substep at ~-15 kA welds a -2 V
            // step into Vprev). Whenever a commit sees a vfbEff no
            // healthy loop could produce, snapshot the WHOLE stamp
            // configuration of that exact substep.
            public int WildN;        // commits with |vfbEff| out of band
            public double WildT = -1.0; // last wild event time
            public double WildVfb;   // vfbEff at the last wild event
            public double WildVsw;   // SW-node voltage then
            public double WildIl = double.NaN; // SwL.Iprev then
            public double WildGin;   // StampGin then (which branch)
            public double WildDuty;  // r.Duty then
            public int WildLs;       // LsStamped then
            public int WildHs;       // HsStamped then
            public int WildMarch;    // MarchIters of that substep
            public double WildDelta; // MarchDelta of that substep
            // R82.7.6: the FB sub-network's own truth. wildVout is the
            // RAIL (the coil's OUT-side vertex) at the wild moment and
            // wildKcl the FB node's KCL residual under the SW-O
            // fixture's 3k/1k divider: res = (vrail-vfb)/3k - vfb/1k
            // - whisper*(vfb-vgnd). |res| ~ nA = healthy matrix (the
            // RAIL itself dove); res ~ 10 uA = the FB matrix row is
            // provably mis-stamped. fbRowA/fbRowB dump the solved
            // matrix rows of the ADJ pin and the FB bus verbatim.
            public double OutMn = 1e9;  // Volts(r.Out) lifetime min
            public double OutMx = -1e9; // Volts(r.Out) lifetime max
            public double WildVout = double.NaN; // RAIL at the wild moment
            public double WildKcl = double.NaN;  // FB-node KCL residual
            public bool UvloOn;      // round-77 UVLO hysteresis state
            public bool BurstOn = true; // round-78 burst latch
            public double FaultT;    // round-78 hiccup arm timer (s)
            public double HiccupT;   // round-78 hiccup off remaining (s)
            public int Cs = -1;      // round-76 CS sense pin (-1: none)
            public int CompPin = -1; // R82.9: COMP (error-amp output /
                                     // opto pull-down) (-1: none)
            public double BlankT;    // R82.10: leading-edge CS blanking
                                     // remaining (s) — the leakage
                                     // companion spike at turn-on must
                                     // not latch the peak limiter (the
                                     // real UC3843 blanks ~200 ns).
            public double VacPeak;   // round-76 line-peak tracker (V)
            public bool CycTrip;     // peak-limit latch this cycle
            public int OnOff = -1;   // round-73 shutdown pin (-1: none)
            public int TripN;        // round-82: substeps over ilim this cycle
            public int CycN;         // round-82: substeps this cycle
            public double TripFrac;  // round-82: trip duty fraction (per cycle)
            public double LsI;       // R82.3: solved LS freewheel current (A, into SW)
            public bool LsStamped;   // R82.3: the LS Norton was this stamp's branch
            public bool HsStamped;   // R82.5: the HS Norton was this stamp's branch
            public ElL SwL;          // R82.6: the SW-net inductor (the true-iL
                                     // ZCD latch source; null for non-buck regs)
            public bool SwLChecked;  // R82.6: the lazy SwL lookup ran once
            public int SwLSign;      // R82.6: +1/-1 — the freewheel direction
                                     // in the coil's own current convention,
                                     // learned from the first HS pulse (the
                                     // netlist may register the coil either
                                     // way round; the freewheel always
                                     // follows an HS pulse, so its sign IS
                                     // the freewheel direction)
        }

        /// <summary>Round-77: the optocoupler branch — LED pair
        /// (A/K) gaining a transistor pair (C/E) across the
        /// barrier; CTR couples the commits.</summary>
        private sealed class ElOpto
        {
            public int A, K, C, E;
            public SchematicComponent Comp;
            public double StampGled;    // LED companion slope (S)
            public double StampHistLed; // LED Norton history (A)
            public double StampGo;      // output sink slope (S)
            public double StampHistO;   // output Norton history (A)
            public double IledLast;     // LED current last commit (A)
            public double IcolLast;     // collector current (A)
            public double State;        // over-current hold (s)
            public double VdLin;        // LED pnjlim walk point (V)
            public double StampVd;      // DEBUG
        }

        /// <summary>Round-69: the fuse branch — two terminals and
        /// the committed element current. The element temperature
        /// lives on the component (ThermalTempC, degC); the melt
        /// law is owned by AdvanceComponentThermals and a blown
        /// element reads Burned (open forever, like the lamp).</summary>
        private sealed class ElFuse
        {
            public int A, B;
            public SchematicComponent Comp;
            public double ItLast;   // committed current A->B (A)
        }

        /// <summary>Round-69: the transformer/choke branch — two
        /// windings (p1-p2, s1-s2) around ONE committed
        /// magnetizing-flux state: Imp, the magnetizing current
        /// whose integral is the linkage flux (the core's memory).
        /// I1Prev/I2Prev are the leakage-branch histories (the
        /// LCompanion k terms); Vp1Prev/Vp2Prev the winding-
        /// capacitance voltage histories; I1Last/I2Last/VmLast the
        /// committed readbacks the thermal law and DeviceDebug
        /// judge. No extra MNA rows: the magnetizing node is
        /// eliminated analytically in StampXfmr (the op-amp hist
        /// precedent), so _branches stays _vs.Count.</summary>
        private sealed class ElXf
        {
            public int A1, B1, A2, B2;
            public SchematicComponent Comp;
            public double Imp;       // magnetizing current state (A)
            public double I1Prev;    // primary branch history (A)
            public double I2Prev;    // secondary branch history (A)
            public double I1Last;    // committed primary current (A)
            public double I2Last;    // committed secondary current (A)
            public double VmLast;    // committed magnetizing volts (V)
            public double Vp1Prev;   // primary winding volts history
            public double Vp2Prev;   // secondary winding volts history
            public double HoldS;     // overvoltage puncture hold (s)
        }

        /// <summary>Round-30f (run-3): one diode JUNCTION — anode A,
        /// cathode K, plus the series-bulk node when DiodeRsOhm
        /// stamps a real ElR beside it. IfLast is the junction
        /// current at the last stamp (A, + = forward), Vprev the BE
        /// history for the depletion capacitance, AvgW/HoldS the
        /// fuse-style burn state (mirrors ElR's law). Pin0 is
        /// pins[0]'s vertex — the readback's reference terminal
        /// (the anode, or the bridge's + pin).</summary>
        private sealed class ElD
        {
            public int A, K;
            public int Pin0;
            public SchematicComponent Comp;
            public double IfLast;
            public double Vprev;
            public double AvgW;
            public double HoldS;
            /// <summary>The junction conductance at the previous
            /// stamp — the stored-charge carrier (round-4): the
            /// diffusion capacitance Cd = τ·GLast survives the flip
            /// that collapses the instantaneous g, so the recovery
            /// current has something to discharge.</summary>
            public double GLast;
            /// <summary>Round-16: the stamped Norton pair (g+gj,
            /// −ieq+icHist). CommitHistory re-evaluates the branch
            /// current at the COMMITTED voltages from these — IfLast
            /// used to be the junction current at the linearization
            /// point, and on the first-step jump that reads the
            /// capped exponential (~1e6 A): DetectBurns judged the
            /// transient an instant catastrophe, every forward
            /// diode burned at sub-step 2, and the whole junction
            /// test block read an open.</summary>
            public double GStamp;
            /// <summary>R82.8 (owner root B): the pnjlim walk point
            /// (the ElG.VdLin law) — the diode was the only
            /// exponential element without junction limiting; a
            /// reversed-then-forward flip jumped straight to the
            /// exp cap (5.4e13 S stamps, ~1e15 condition number)
            /// and the RG march oscillated between clamp and spike
            /// forever (march=14 d=251.9, nodeMn/Mx -608/+724).</summary>
            public double VdLin;
            public double IeqStamp;
            // Round-31 diagnostics: everything StampDiode decided at
            // its LAST evaluation, so DiodeDebug can show why a
            // fixture's readback disagrees with the datasheet law.
            public double LastVd;
            public double LastIsat;
            public double LastNv;
            // 2027-01-14: capture-split v2 witness -- last stamp's
            // cap-companion conductance + the Vprev it consumed +
            // the main-solve junction voltage (pre-march stash).
            public double LastGj;
            public double StampVprev;
            public double LastMainVd;
            public double LastBv;
            public double LastGleak;
            public double LastI;
            public double LastG;
            public int LastRegion;   // 0 normal, 1 breakdown
            /// <summary>SolveCount at the moment this junction was
            /// last stamped — DumpCircuit shows stamp-vs-solve
            /// staleness when a fixture's KCL looks impossible.</summary>
            public long StampAtSolve;
            // Round-82: sustained reverse-overvoltage EMA for honest burn detection
            public double RevAvg;
            public double RevHoldS;
            // Round-82: sustained 1000x overpower hold
            public double InstHoldS;
        }

        private readonly List<Vertex> _vertices = new List<Vertex>();
        private readonly Dictionary<string, int> _vertexByKey =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _vertexByPin =
            new Dictionary<string, int>(StringComparer.Ordinal);
        private readonly List<WireEdge> _wires = new List<WireEdge>();
        private static int _seedSerial;   // unique noise seeds (round-24)
        private readonly List<ElR> _rs = new List<ElR>();
        // Round-28 scope probes: the CH1..CH3 branches (each a real
        // 1 MΩ // 10 pF probe load) — they ARE the trace tap.
        private readonly ElR[] _chProbes = new ElR[3];

        // Round-54e (P6): the scope feed skips channels with no
        // probe — an unassigned channel traces constant zeros, and
        // at the owner's 100 MS/s setting that was two million dead
        // interpolations + ring writes per tick (the ~109 ms gap
        // between frameMs and stepMs his FPS lives in).
        public bool ChannelHasProbe(int ch)
        {
            return ch >= 0 && ch < 3 && _chProbes[ch] != null;
        }
        /// <summary>Per-sub-step probe trace (t, v1, v2, v3) in volts.
        /// The Power Lab window subscribes and feeds ScopeTapHub with
        /// it — the same hub the ethernet data enters, so the scope,
        /// the spectrum analyzer and every analyzer section see the
        /// bench. Null = nobody listening (zero cost).</summary>
        public Action<double, double, double, double> ProbeTrace;
        // R82.14: the fixed-cadence probe grid sampler (optional) —
        // when set, the per-substep probe hook also pushes the solved
        // states into it; it emits the exact k/fs grid into its SPSC
        // ring for the analyzers' honest-fs feed.
        public PowerLabProbeSampler ProbeSampler;

        // Round-63 cycle-skip state (armed per Step by SkipArm;
        // zero cost while disarmed apart from the per-sub-step
        // _skipArmed test). Snapshots hold one period-boundary's
        // fast state; accumulators hold the span's mean/crest
        // powers for the jump's burn/thermal laws.
        private bool _skipArmed;
        private bool _skipHasSnap;
        private bool _skipSpanInvalid;
        private int _skipSpanCount;
        private int _skipL;
        private int _skipM;
        private double _skipT;
        private double _skipTspan;
        // 2027-01-20: within-3% snap candidate from the last
        // SkipArm stride search (first-arm bootstrap; consumed
        // by Step, which replans h/steps and re-arms).
        private double _skipSnapH;
        private int _skipAccN;
        private long _skipReplayLeft;
        private int _skipSnapBurnPend;
        private double[] _skipSnapCapV;
        private double[] _skipSnapCapI;
        private double[] _skipSnapIndI;
        private double[] _skipSnapResI;
        private double[] _skipSnapDioV;
        private double[] _skipSnapTemp;
        // Round-86: switching-reg control state at the span
        // boundary (drift-judged in SkipDrift; the jump keeps the
        // boundary values, periodicity makes that exact).
        private double[] _skipSnapRegPhase;
        private double[] _skipSnapRegInteg;
        private double[] _skipSnapRegDuty;
        private double[] _skipSnapRegFreq;
        private double[] _skipSnapRegIAvg;
        private double[] _skipSnapRegSoft;
        private double[] _skipSnapRegFlags;
        private double[] _skipRegVacPeak;
        private double[] _skipRegFaultTime;
        private double[] _skipSnapXfImp;
        private double[] _skipSnapXfI1;
        private double[] _skipSnapXfI2;
        private double[] _skipSnapXfV1;
        private double[] _skipSnapXfV2;
        private double[] _skipSumR;
        private double[] _skipPeakR;
        private double[] _skipSumD;
        private double[] _skipPeakD;
        private double[] _skipPeakIf;
        private double[] _skipSumQ;
        private double[] _skipPeakQ;
        private System.Collections.Generic.Dictionary<string, double>
            _skipWirePeak;
        private System.Collections.Generic.List<double> _skipTrT;
        private System.Collections.Generic.List<double> _skipTr1;
        private System.Collections.Generic.List<double> _skipTr2;
        private System.Collections.Generic.List<double> _skipTr3;
        private readonly List<ElC> _cs = new List<ElC>();
        private readonly List<ElQ> _qs = new List<ElQ>();
        private readonly List<ElM> _ms = new List<ElM>();
        private readonly List<ElD> _ds = new List<ElD>();
        private readonly List<ElG> _gs = new List<ElG>();
        private readonly List<ElT> _ts = new List<ElT>();
        private readonly List<ElX> _xs = new List<ElX>();
        private readonly List<ElLamp> _lamps = new List<ElLamp>();
        private readonly List<ElOp> _ops = new List<ElOp>();
        private readonly List<ElFuse> _fuses = new List<ElFuse>();
        private readonly List<ElXf> _xfs = new List<ElXf>();
        private readonly List<ElReg> _regs = new List<ElReg>();
        private readonly List<ElOpto> _optos = new List<ElOpto>();
        // R83: the relay family — coil transient + hysteresis + bounce.
        private sealed class ElRelay
        {
            public SchematicComponent Comp;
            public ElR Rcoil;      // the coil series resistance
            public ElL Lcoil;      // the coil inductance (series)
            public ElR NoEl;       // C -> NO (normally open)
            public ElR NcEl;       // C -> NC (normally closed; null = Form A)
            public bool On;        // the armature latch (the memory)
            public double BounceT; // contact-bounce timer (s)
            public double ICoilLast;
        }
        private readonly List<ElRelay> _rls = new List<ElRelay>();
        private readonly List<ElL> _ls = new List<ElL>();
        private readonly List<ElV> _vs = new List<ElV>();
        private readonly List<ElI> _is = new List<ElI>();

        private int _rows;                // voltage rows (non-datum vertices)
        private int _branches;            // voltage-source branch rows
        private SchematicSheet _sheet;    // thermal authority + diameters
        // Structural snapshot: the UI may edit the live sheet while a
        // worker is solving.  Never iterate those mutable lists here;
        // the objects themselves remain shared so burn/thermal state
        // is still visible on the sheet.
        private List<SchematicComponent> _components =
            new List<SchematicComponent>();
        private List<SchematicWire> _sheetWires =
            new List<SchematicWire>();
        private readonly List<string> _pendingBroken = new List<string>();

        // -------------------------------------------------------- state

        /// <summary>Simulation time in seconds.</summary>
        public double TimeSeconds { get; private set; }

        /// <summary>The project-wide conditions this run inherited —
        /// temperature feeds R(T) and the thermal rating, humidity the
        /// documented multiplier. Snapshotted at Create().</summary>
        public double AmbientTemperatureC { get; private set; }
        public double AmbientHumidityPercent { get; private set; }

        /// <summary>LU factorizations performed — the honest work
        /// counter for the efficiency claim.</summary>
        public long SolveCount { get; private set; }
        // Round-44e: where a sub-step's microseconds GO (his
        // quality round: effective sample rate ~= budget/cost, so
        // the cost split names the hog — main = stamp/factor/solve,
        // march = the diode/transistor linearization loop, tail =
        // history/thermal/burn/probe). SIMTICK prints ph=.
        public double PhMainUs { get; private set; }
        public double PhMarchUs { get; private set; }
        public double PhStateUs { get; private set; }
        public double PhBurnUs { get; private set; }
        public double PhProbeUs { get; private set; }
        private long _phMainAcc, _phMarchAcc, _phStateAcc;
        private long _phBurnAcc, _phProbeAcc;
        // Round-52 (P6): how many sub-steps the phase clock actually
        // sampled (1 of 16) — phScale divides by THIS, so the per-
        // step microsecond averages stay honest.
        private long _phN;
        private double _burnPendingH;
        // Round-46: matrix fast path. _stampMatrix=false makes the
        // Stamp helpers skip every a-write (b is always rebuilt);
        // _matValid says the current a IS the factored matrix;
        // _matH is the hStep that matrix was stamped with. Round-54b
        // (P6): the fast path may trust `a` across a clip step too
        // while |hStep - _matH| stays inside the same 1e-6 the
        // factor compare accepts — an edge-march repeats its hStep
        // every pass, so Clear + matrix-Stamp + the N^2 compare drop
        // out of every pass after the first.
        private bool _stampMatrix = true;
        private bool _matValid;
        private double _matH;
        private int _stampAge;
        private bool _sheetHasSwitch;
        // Round-82: set per Step() from the ASSEMBLED element
        // lists — true when any stamp re-decides its conductance
        // inside the march (junctions, regulators, optos,
        // transistors, lamps, fuses, transformers). The fast path
        // reuses the sub-step-1 factorization; for those sheets
        // that factorization is permanently stale (the SW family
        // sat on vout = 1.25e-6*Vin*Rload — the pass never
        // entered the matrix), so the reuse is gated on this flag.
        private bool _sheetHasNonlinear;
        // Round-58: switch sheets now REACH the matrix fast path.
        // The gate used to exclude them outright (contact chatter
        // rewrites the matrix every sub-step), but the expensive
        // truth is narrower: only a LIVE bounce window redraws the
        // contact conductance per sub-step. _switchSig fingerprints
        // every A-affecting switch field; while a window is open
        // the fingerprint returns a fresh nonce so the gate stays
        // shut for exactly the chatter, and any flip / weld /
        // contact-R move re-opens the else path (full stamp plus
        // compare) for exactly one sub-step.
        private long _switchSig;
        private long _switchSigNonce;
        // Round-59b: MaxSourceHz snapshotted at Step start — the
        // cap stamp's TR/BE guard reads it per sub-step.
        private double _maxSrcHz;
        // Round-47: switch list rebuilt each Step (the scan the
        // fast-path already needs) + the wire-thermal 1 ms batch
        // (the per-sub-step closure in his log was the gc0 storm).
        private readonly System.Collections.Generic.List<SchematicComponent>
            _switchComps =
                new System.Collections.Generic.List<SchematicComponent>();
        private readonly Dictionary<string, double> _wirePeakScratch =
            new Dictionary<string, double>(StringComparer.Ordinal);
        private Func<SchematicWire, double> _wireThermFn;
        private double _wirePendingH;

        /// <summary>Set when the solver refuses a singular matrix; the
        /// engine stops stepping and says why.</summary>
        public bool Faulted { get; private set; }
        // R82.7.5: march/node witnesses (DeviceDebug)
        private int _rgTraceN;
        private int _rgFailN;
        private double _rgT0 = double.TryParse(Environment.GetEnvironmentVariable("RG_T0"), out double _rt) ? _rt : 0.0;
        // 2027-01-20 (engine audit R6/R14 FIND(HOT)): the RG_*
        // debug switches were re-read from the process
        // environment on EVERY march pass (rgDbg/RG_TRACE/
        // RG_KCL/RG_FTRACE) and EVERY opto stamp (RG_NOCOL) --
        // a global lock + string allocation per call, pure
        // waste at ~10^4-10^5 calls per Step. Cache them:
        // initialised once here, refreshed once per Step by
        // RefreshRgEnv (debug knobs are launch-time settings;
        // a mid-run change now applies at the next Step
        // instead of the next pass -- no physics consequence).
        private bool _rgTraceOn
            = Environment.GetEnvironmentVariable("RG_TRACE") == "1";
        private bool _rgKclOn
            = Environment.GetEnvironmentVariable("RG_KCL") == "1";
        private bool _rgFtraceOn
            = Environment.GetEnvironmentVariable("RG_FTRACE") == "1";
        private bool _rgNocolOn
            = Environment.GetEnvironmentVariable("RG_NOCOL") == "1";
        private string _rgRowEnv
            = Environment.GetEnvironmentVariable("RG_ROW");

        private void RefreshRgEnv()
        {
            _rgTraceOn = Environment.GetEnvironmentVariable("RG_TRACE") == "1";
            _rgKclOn = Environment.GetEnvironmentVariable("RG_KCL") == "1";
            _rgFtraceOn = Environment.GetEnvironmentVariable("RG_FTRACE") == "1";
            _rgNocolOn = Environment.GetEnvironmentVariable("RG_NOCOL") == "1";
            _rgRowEnv = Environment.GetEnvironmentVariable("RG_ROW");
        }
        private int _marchBadN;
        private double _marchMaxD;
        private int _commitSkipN;
        private int _retryN;      // R82.8.1: h/2 retry depth this substep
        private int _retryTotalN; // R82.8.1: lifetime retry attempts

        /// <summary>R82.11 (owner bug 4): snapshot/restore the
        /// STAMP-MUTATED device state (the walk/linearization
        /// points and the stamped Norton pairs). The stamps write
        /// these every pass; a retry attempt that kept the polluted
        /// points re-diverged forever. Controller/history state is
        /// commit-time only and needs no restore.</summary>
        private double[] WalkSnapshot()
        {
            // A linear R/C/source bench has no stamp-mutated device
            // state to roll back.  Avoid allocating (and collecting) an
            // empty array on every one of its hundreds of thousands of
            // substeps; the restore helpers treat null as a no-op.
            if (_ds.Count == 0 && _ms.Count == 0 && _qs.Count == 0
                && _gs.Count == 0 && _optos.Count == 0
                && _xfs.Count == 0) return null;
            var s = new double[2 * _ds.Count + 6 * _ms.Count
                + 2 * _qs.Count + 6 * _gs.Count
                + _optos.Count
                + 5 * _xfs.Count];
            int k = 0;
            for (int i = 0; i < _ds.Count; i++)
            {
                s[k++] = _ds[i].VdLin; s[k++] = _ds[i].GStamp;
            }
            for (int i = 0; i < _ms.Count; i++)
            {
                s[k++] = _ms[i].VgsLin; s[k++] = _ms[i].VdsLin;
                s[k++] = _ms[i].VbdLin; s[k++] = _ms[i].DiIeq;
                s[k++] = _ms[i].DiGd; s[k++] = _ms[i].IdLast;
            }
            for (int i = 0; i < _qs.Count; i++)
            {
                s[k++] = _qs[i].VbeLin; s[k++] = _qs[i].VbcLin;
            }
            for (int i = 0; i < _gs.Count; i++)
            {
                s[k++] = _gs[i].VgeLin; s[k++] = _gs[i].VceLin;
                s[k++] = _gs[i].VdLin; s[k++] = _gs[i].DiIeq;
                s[k++] = _gs[i].DiGd; s[k++] = _gs[i].IcLast;
            }
            for (int i = 0; i < _optos.Count; i++)
                s[k++] = _optos[i].VdLin;
            // R82.11.8: the transformer's flux/history state rides
            // the same snapshot — a hold-commit must not persist the
            // diverged iterate's Imp (the flux ratchet: each hold
            // stored garbage Imp, the next h/8 piece amplified it by
            // llk1/h, RG-R escalated to 1e12).
            for (int i = 0; i < _xfs.Count; i++)
            {
                s[k++] = _xfs[i].Imp; s[k++] = _xfs[i].I1Prev;
                s[k++] = _xfs[i].I2Prev; s[k++] = _xfs[i].Vp1Prev;
                s[k++] = _xfs[i].Vp2Prev;
            }
            return s;
        }

        private int _matBadN;
        private int _matBadRow = -1;
        private int _matBadCol = -1;
        private double _matBadVal;
        private double _matBadX;
        private string _matBadWhere = "";
        private double _matBadH;
        private double _matBadT;
        private string _matBadRowDump = "";
        private bool _stampBadPass;
        private int _solveBadN;
        private double _solveBadT = -1.0;
        private double _solveBadH;
        private double _matBadFirstT = -1.0;
        private double _matBadFirstH;
        private int _matBadFirstRow = -1;
        private string _matBadFirstDev = "";
        private double _matBadFirstVal;
        private int _marchSingN;
        private int _commitBadN;
        private int _mTopR1 = -1, _mTopR2 = -1, _mTopR3 = -1;
        private double _mTopV1, _mTopV2, _mTopV3;
        private string _mTopDev = "";
        private double _mFlipA, _mFlipB;

        /// <summary>R82.11.1: scan the freshly stamped system for
        /// NaN/infinite entries — DenseLu.SetMatrix throws an
        /// ArgumentException on them that the march/retry machinery
        /// cannot catch, and that UNCAUGHT throw killed the whole
        /// gates case (RG-R: matrix entry [18,18]). Records where/
        /// row/col/value + the linearization point and the bad row's
        /// stamp structure; the caller routes the substep into the
        /// retry ladder (hold + witnesses) instead of crashing.</summary>
        private bool StampNonFinite(double[,] a, double[] b, int n,
            double[] xs, string where, double hStep)
        {
            int br = -1, bc = -1;
            double bv = 0.0;
            for (int i = 0; i < n && br < 0; i++)
            {
                if (b != null && !double.IsFinite(b[i]))
                {
                    br = i; bc = -1; bv = b[i]; break;
                }
                for (int j = 0; j < n; j++)
                {
                    double v = a[i, j];
                    if (!double.IsFinite(v))
                    {
                        br = i; bc = j; bv = v; break;
                    }
                }
            }
            if (br < 0) return false;
            StampBadWitness(a, n, br, bc, bv, xs, where, hStep);
            return true;
        }

        // Witness tail shared by StampNonFinite and the
        // fused check below (2027-01-21 perf refactor --
        // extracted verbatim, semantics unchanged).
        private void StampBadWitness(double[,] a, int n,
            int br, int bc, double bv, double[] xs,
            string where, double hStep)
        {
            _matBadN++;
            _matBadRow = br; _matBadCol = bc; _matBadVal = bv;
            _matBadWhere = where; _matBadH = hStep;
            _matBadT = TimeSeconds;
            _matBadX = xs != null && br < xs.Length
                ? xs[br] : double.NaN;
            var d = new System.Text.StringBuilder();
            int nz = 0;
            for (int j = 0; j < n; j++)
            {
                double v = a[br, j];
                if (v == 0.0) continue;
                nz++;
                if (nz <= 10)
                    d.Append('c').Append(j).Append(':')
                        .Append(v.ToString("G3",
                            CultureInfo.InvariantCulture)).Append(' ');
            }
            d.Append("nz=").Append(nz);
            _matBadRowDump = d.ToString();
            if (_matBadFirstT < 0.0)
            {
                // FIRST hit — when did the disease start and which
                // device owns the bad row/col?
                _matBadFirstT = TimeSeconds;
                _matBadFirstH = hStep;
                _matBadFirstRow = br;
                _matBadFirstVal = bv;
                _matBadFirstDev = BadDeviceScan(br, bc);
            }
            _stampBadPass = true;
        }

        // 2027-01-21 (perf): ONE scan replacing the
        // former StampNonFinite + MatrixMatchesPrev pair
        // at the main/march factor-decision sites (two
        // O(N^2) scans per pass -> one). Traversal and
        // witness semantics match StampNonFinite exactly
        // (b[i] at each row start, first bad cell wins,
        // Bad outranks Mismatch as the old order
        // guaranteed); the compare verdict matches
        // MatrixMatchesPrev (1e-6 tolerance, bit-equal
        // shortcut) except that a known mismatch no
        // longer early-exits -- the finite check must
        // complete. Returns 0 = finite & matches prev
        // (reuse LU), 1 = finite & differs (refactor),
        // 2 = non-finite (witness recorded; caller
        // breaks to the retry ladder / abandons pass).
        private int FusedStampCheck(double[,] a, double[] b,
            int total, double[] prev, double[] xs,
            string where, double hStep)
        {
            bool differ = prev == null
                || prev.Length != total * total;
            const double eps = 1e-6;
            for (int r = 0; r < total; r++)
            {
                if (b != null && !double.IsFinite(b[r]))
                {
                    StampBadWitness(a, total, r, -1, b[r],
                        xs, where, hStep);
                    return 2;
                }
                int rb = r * total;
                for (int c = 0; c < total; c++)
                {
                    double cur = a[r, c];
                    if (!double.IsFinite(cur))
                    {
                        StampBadWitness(a, total, r, c, cur,
                            xs, where, hStep);
                        return 2;
                    }
                    if (differ) continue;
                    double pv = prev[rb + c];
                    if (cur == pv) continue;
                    double mag = Math.Abs(cur) > Math.Abs(pv)
                        ? Math.Abs(cur) : Math.Abs(pv);
                    double tol = mag * eps;
                    if (tol < 1e-15) tol = 1e-15;
                    if (Math.Abs(cur - pv) > tol)
                        differ = true;
                }
            }
            return differ ? 1 : 0;
        }

        /// <summary>R82.11.2: name the device that stamps the bad
        /// row/column — scans the multi-node device tables for
        /// endpoints on the bad rows (rows are stable within a
        /// Step).</summary>
        private int RowSafe(int v)
        {
            return v >= 0 && v < _vertices.Count
                ? _vertices[v].Row : -1;
        }

        /// <summary>R82.11.7: the display name of a matrix row —
        /// witness-only, scans the vertex table (rows are stable
        /// within a Step).</summary>
        private double RowVolt(int row)
        {
            if (row < 0 || _lastX == null || row >= _lastX.Length) return double.NaN;
            return _lastX[row];
        }

        private double[] _rgPre;
        private string[] _rgPreName;
        private int _rgPreN;
        private uint _rgStampNoise;
        private int _rgNoiseDraws;
        private int _rgNoiseCnt;
        private double[,] _rgPrevA;
        private double[] _rgPrevB;
        private int _rgPrevTot;

        private void RgDiffMatrix(double[,] a, double[] b, int total, int n, double hStep)
        {
            if (_rgPrevA == null || _rgPrevTot != total)
            {
                _rgPrevA = (double[,])a.Clone();
                _rgPrevB = (double[])b.Clone();
                _rgPrevTot = total;
                return;
            }
            double maxA = 0.0; int rA = -1, cA = -1;
            for (int r = 0; r < total; r++)
                for (int c = 0; c < total; c++)
                {
                    double dd = Math.Abs(a[r, c] - _rgPrevA[r, c]);
                    if (dd > maxA) { maxA = dd; rA = r; cA = c; }
                }
            double maxB = 0.0; int rB = -1;
            for (int r = 0; r < total; r++)
            {
                double dd = Math.Abs(b[r] - _rgPrevB[r]);
                if (dd > maxB) { maxB = dd; rB = r; }
            }
            Console.Error.WriteLine("RGMAT n=" + n + " hs=" + hStep.ToString("G3", CultureInfo.InvariantCulture)
                + " dA=" + maxA.ToString("G4", CultureInfo.InvariantCulture)
                + " at[" + rA + "," + cA + "](" + RowName(rA) + "," + RowName(cA) + ") a=" + a[rA, cA].ToString("G6", CultureInfo.InvariantCulture)
                + " prev=" + _rgPrevA[rA, cA].ToString("G6", CultureInfo.InvariantCulture)
                + " dB=" + maxB.ToString("G4", CultureInfo.InvariantCulture)
                + " atB[" + rB + "](" + RowName(rB) + ") b=" + b[rB].ToString("G6", CultureInfo.InvariantCulture)
                + " prev=" + _rgPrevB[rB].ToString("G6", CultureInfo.InvariantCulture));
            Array.Copy(a, _rgPrevA, a.Length);
            Array.Copy(b, _rgPrevB, b.Length);
        }

        private void RgSnapPre()
        {
            var names = new List<string>();
            var vals = new List<double>();
            void Add(string nm, double v) { names.Add(nm); vals.Add(v); }
            for (int i = 0; i < _ds.Count; i++)
            {
                ElD d = _ds[i];
                Add("d" + i + ".GStamp", d.GStamp); Add("d" + i + ".IeqStamp", d.IeqStamp);
                Add("d" + i + ".VdLin", d.VdLin); Add("d" + i + ".LastG", d.LastG);
                Add("d" + i + ".LastGleak", d.LastGleak); Add("d" + i + ".LastI", d.LastI);
            }
            for (int i = 0; i < _optos.Count; i++)
            {
                ElOpto o = _optos[i];
                Add("o" + i + ".Gled", o.StampGled); Add("o" + i + ".HistLed", o.StampHistLed);
                Add("o" + i + ".Go", o.StampGo); Add("o" + i + ".HistO", o.StampHistO);
            }
            for (int i = 0; i < _regs.Count; i++)
            {
                ElReg r = _regs[i];
                Add("r" + i + ".StampG", r.StampG); Add("r" + i + ".StampHist", r.StampHist);
                Add("r" + i + ".StampGin", r.StampGin);
            }
            for (int i = 0; i < _xfs.Count; i++)
            {
                ElXf x = _xfs[i];
                Add("x" + i + ".I1Prev", x.I1Prev); Add("x" + i + ".I2Prev", x.I2Prev);
                Add("x" + i + ".Vp1Prev", x.Vp1Prev); Add("x" + i + ".Vp2Prev", x.Vp2Prev);
            }
            for (int i = 0; i < _ms.Count; i++)
            {
                ElM m = _ms[i];
                Add("m" + i + ".VgsPrev", m.VgsPrev);
                Add("m" + i + ".IdIeq", m.IdIeq); Add("m" + i + ".IdGm", m.IdGm); Add("m" + i + ".IdGds", m.IdGds);
                Add("m" + i + ".DiIeq", m.DiIeq); Add("m" + i + ".DiGd", m.DiGd); Add("m" + i + ".VbdLin", m.VbdLin);
            }
            _rgPre = vals.ToArray();
            _rgPreName = names.ToArray();
            _rgPreN = vals.Count;
            _rgNoiseDraws = _rgNoiseCnt;
        }

        private void RgSnapDiff(int n, double hStep, bool quiet = false)
        {
            if (_rgPre == null) return;
            var names = new List<string>();
            var vals = new List<double>();
            void Add(string nm, double v) { names.Add(nm); vals.Add(v); }
            for (int i = 0; i < _ds.Count; i++)
            {
                ElD d = _ds[i];
                Add("d" + i + ".GStamp", d.GStamp); Add("d" + i + ".IeqStamp", d.IeqStamp);
                Add("d" + i + ".VdLin", d.VdLin); Add("d" + i + ".LastG", d.LastG);
                Add("d" + i + ".LastGleak", d.LastGleak); Add("d" + i + ".LastI", d.LastI);
            }
            for (int i = 0; i < _optos.Count; i++)
            {
                ElOpto o = _optos[i];
                Add("o" + i + ".Gled", o.StampGled); Add("o" + i + ".HistLed", o.StampHistLed);
                Add("o" + i + ".Go", o.StampGo); Add("o" + i + ".HistO", o.StampHistO);
            }
            for (int i = 0; i < _regs.Count; i++)
            {
                ElReg r = _regs[i];
                Add("r" + i + ".StampG", r.StampG); Add("r" + i + ".StampHist", r.StampHist);
                Add("r" + i + ".StampGin", r.StampGin);
            }
            for (int i = 0; i < _xfs.Count; i++)
            {
                ElXf x = _xfs[i];
                Add("x" + i + ".I1Prev", x.I1Prev); Add("x" + i + ".I2Prev", x.I2Prev);
                Add("x" + i + ".Vp1Prev", x.Vp1Prev); Add("x" + i + ".Vp2Prev", x.Vp2Prev);
            }
            for (int i = 0; i < _ms.Count; i++)
            {
                ElM m = _ms[i];
                Add("m" + i + ".VgsPrev", m.VgsPrev);
                Add("m" + i + ".IdIeq", m.IdIeq); Add("m" + i + ".IdGm", m.IdGm); Add("m" + i + ".IdGds", m.IdGds);
                Add("m" + i + ".DiIeq", m.DiIeq); Add("m" + i + ".DiGd", m.DiGd); Add("m" + i + ".VbdLin", m.VbdLin);
            }
            var sb = new System.Text.StringBuilder("RGD n=" + n + " hs=" + hStep.ToString("G3", CultureInfo.InvariantCulture)
                + " noise=" + _rgNoiseDraws.ToString("X8") + "->" + _rgNoiseCnt.ToString("X8"));
            int cnt = 0;
            for (int i = 0; i < vals.Count && i < _rgPreN; i++)
            {
                double a0 = _rgPre[i], b0 = vals[i];
                double diff = Math.Abs(a0 - b0);
                double rel = diff / (Math.Abs(a0) + Math.Abs(b0) + 1e-300);
                if (rel > 1e-9)
                {
                    cnt++;
                    if (cnt <= 24)
                        sb.Append(' ').Append(_rgPreName[i]).Append(':').Append(a0.ToString("G4", CultureInfo.InvariantCulture))
                          .Append("->").Append(b0.ToString("G4", CultureInfo.InvariantCulture));
                }
            }
            if (cnt > 0 && !quiet) Console.Error.WriteLine(sb.ToString() + "  [n=" + cnt + "]");
            else if (cnt > 0 && quiet && cnt <= 12)
                Console.Error.WriteLine("RGDQ " + sb.ToString() + "  [n=" + cnt + "]");
        }

        private string RowName(int row)
        {
            if (row < 0) return "datum";
            for (int i = 0; i < _vertices.Count; i++)
            {
                var v2 = _vertices[i];
                if (v2.Row == row
                    && !string.IsNullOrEmpty(v2.DisplayName))
                    return v2.DisplayName;
            }
            return "?";
        }

        private string BadDeviceScan(int br, int bc)
        {
            var found = new System.Text.StringBuilder();
            for (int i = 0; i < _ms.Count; i++)
            {
                var m = _ms[i];
                int g = RowSafe(m.G), dd = RowSafe(m.D),
                    ss = RowSafe(m.S);
                if (g == br || dd == br || ss == br)
                    found.Append("mos#").Append(i)
                        .Append("(g").Append(g).Append(" d").Append(dd)
                        .Append('s').Append(ss).Append(") ");
            }
            for (int i = 0; i < _xfs.Count; i++)
            {
                var x2 = _xfs[i];
                int a1 = RowSafe(x2.A1), b1 = RowSafe(x2.B1);
                int a2 = RowSafe(x2.A2), b2 = RowSafe(x2.B2);
                if (a1 == br || b1 == br || a2 == br || b2 == br)
                    found.Append("xfmr#").Append(i)
                        .Append("(a1").Append(a1).Append(" b1").Append(b1)
                        .Append(" a2").Append(a2).Append(" b2").Append(b2)
                        .Append(") ");
            }
            for (int i = 0; i < _ds.Count; i++)
            {
                var d2 = _ds[i];
                int aa = RowSafe(d2.A), kk = RowSafe(d2.K);
                if (aa == br || kk == br)
                    found.Append("diode#").Append(i)
                        .Append("(a").Append(aa).Append(" k").Append(kk)
                        .Append(") ");
            }
            for (int i = 0; i < _regs.Count; i++)
            {
                var r2 = _regs[i];
                int vi = RowSafe(r2.In), fb = RowSafe(r2.Adj),
                    gt = RowSafe(r2.Out), cs = RowSafe(r2.Cs);
                if (vi == br || fb == br || gt == br || cs == br)
                    found.Append("reg#").Append(i)
                        .Append("(vin").Append(vi).Append(" fb").Append(fb)
                        .Append(" cs").Append(cs).Append(" gt").Append(gt)
                        .Append(") ");
            }
            return found.Length > 0
                ? found.ToString() : "none (multi-pass row?)";
        }

        private void WalkRestore(double[] s)
        {
            if (s == null) return;
            int k = 0;
            for (int i = 0; i < _ds.Count; i++)
            {
                _ds[i].VdLin = s[k++]; _ds[i].GStamp = s[k++];
            }
            for (int i = 0; i < _ms.Count; i++)
            {
                _ms[i].VgsLin = s[k++]; _ms[i].VdsLin = s[k++];
                _ms[i].VbdLin = s[k++]; _ms[i].DiIeq = s[k++];
                _ms[i].DiGd = s[k++]; _ms[i].IdLast = s[k++];
            }
            for (int i = 0; i < _qs.Count; i++)
            {
                _qs[i].VbeLin = s[k++]; _qs[i].VbcLin = s[k++];
            }
            for (int i = 0; i < _gs.Count; i++)
            {
                _gs[i].VgeLin = s[k++]; _gs[i].VceLin = s[k++];
                _gs[i].VdLin = s[k++]; _gs[i].DiIeq = s[k++];
                _gs[i].DiGd = s[k++]; _gs[i].IcLast = s[k++];
            }
            for (int i = 0; i < _optos.Count; i++)
                _optos[i].VdLin = s[k++];
            for (int i = 0; i < _xfs.Count; i++)
            {
                _xfs[i].Imp = s[k++]; _xfs[i].I1Prev = s[k++];
                _xfs[i].I2Prev = s[k++]; _xfs[i].Vp1Prev = s[k++];
                _xfs[i].Vp2Prev = s[k++];
            }
        }

        /// <summary>R82.11.8: restore ONLY the transformer history
        /// (after a hold-commit re-integrated it from the damped
        /// iterate) — the flux stays continuous across a diverged
        /// substep instead of inheriting the garbage solve.</summary>
        private void XfmrRestore(double[] s)
        {
            if (s == null) return;
            int k = 2 * _ds.Count + 6 * _ms.Count
                + 2 * _qs.Count + 6 * _gs.Count + _optos.Count;
            for (int i = 0; i < _xfs.Count; i++)
            {
                _xfs[i].Imp = s[k++]; _xfs[i].I1Prev = s[k++];
                _xfs[i].I2Prev = s[k++]; _xfs[i].Vp1Prev = s[k++];
                _xfs[i].Vp2Prev = s[k++];
            }
        }
        private double[] _stepPrev;
        private double[] _stepDamp;
        private double _minNodeV = double.PositiveInfinity;
        private double _maxNodeV = double.NegativeInfinity;
        public string FailureDetail { get; private set; } = "";
        /// <summary>Round-31: how far the diode/BJT re-solve march
        /// got in the LAST sub-step (iterations used, final max
        /// node delta) — DiodeDebug reports it; a march that never
        /// meets 1e-7 is exactly the mid-descent state a failing
        /// fixture reads back.</summary>
        public int MarchIters { get; private set; }
        public double MarchDelta { get; private set; }
        // R82.17: the perf floor's diagnostics — the 2.171 us
        // baseline (round-68) predates the R82.8.1 retry ladder and
        // the damped-commit fallback; a cost drift the counters
        // explain is a changed solve plan, not machine variance.
        public int RetryTotalN { get { return _retryTotalN; } }
        public int CommitSkipN { get { return _commitSkipN; } }

        /// <summary>Honest build warnings (unsupported parts, missing
        /// ground, deck mismatches) — the deck's warnings plus the
        /// engine's own.</summary>
        public List<string> Warnings { get; } = new List<string>();

        // ---------------------------------------------------- waveforms

        private readonly List<double> _sampleTime = new List<double>();
        private readonly List<double[]> _sampleVolts = new List<double[]>();
        private readonly List<double[]> _sampleCurrents = new List<double[]>();
        private readonly List<double[]> _sampleStress = new List<double[]>();

        /// <summary>Stable orders for the waveform arrays (scope
        /// ingestion reads these names to label its channels).</summary>
        public string[] VertexNames { get; private set; } = Array.Empty<string>();
        public string[] WireIds { get; private set; } = Array.Empty<string>();

        public int SampleCount { get { return _sampleTime.Count; } }

        public double SampleTimeSeconds(int i) { return _sampleTime[i]; }
        public double[] SampleVoltages(int i) { return _sampleVolts[i]; }
        public double[] SampleCurrents(int i) { return _sampleCurrents[i]; }
        public double[] SampleStresses(int i) { return _sampleStress[i]; }

        // ------------------------------------------------------- create

        private PowerLabSimulationEngine() { }

        private SchematicComponent FindSheetComponent(string id)
        {
            if (id == null || _components == null) return null;
            for (int i = 0; i < _components.Count; i++)
                if (_components[i] != null && _components[i].Id == id)
                    return _components[i];
            return null;
        }

        private SchematicWire FindSheetWire(string id)
        {
            if (id == null || _sheetWires == null) return null;
            for (int i = 0; i < _sheetWires.Count; i++)
                if (_sheetWires[i] != null && _sheetWires[i].Id == id)
                    return _sheetWires[i];
            return null;
        }

        /// <summary>Build the engine from the sheet. `deck` may be
        /// null (no cross-check); when present every R/C/L/V/I line is
        /// matched against the engine's elements — the SPICE deck the
        /// builder promises is the reference this engine consumes.</summary>
        public static PowerLabSimulationEngine Create(SchematicSheet sheet,
            AmbientConditions ambient, NetlistResult deck)
        {
            if (sheet == null) throw new ArgumentNullException("sheet");
            var eng = new PowerLabSimulationEngine();
            // Round-24 fix: xorshift with state 0 STAYS 0 forever —
            // the "noise" was a constant. Seed uniquely per engine so
            // two identical runs really differ (and Johnson noise is
            // actually random) — asserted by the core self-test.
            eng._noiseState = 0x9E3779B9u
                + (uint)(++_seedSerial * 0x85EBCA6Bu)
                ^ (uint)Environment.TickCount;
            {
                string rgSeedEnv = Environment.GetEnvironmentVariable("RG_SEED");
                if (!string.IsNullOrEmpty(rgSeedEnv)
                    && uint.TryParse(rgSeedEnv, out uint rgSeedVal))
                    eng._noiseState = rgSeedVal;
            }
            if (eng._noiseState == 0u) eng._noiseState = 0xA341316Cu;
            eng._sheet = sheet;
            eng._components = sheet.Components != null
                ? new List<SchematicComponent>(sheet.Components)
                : new List<SchematicComponent>();
            eng._sheetWires = sheet.Wires != null
                ? new List<SchematicWire>(sheet.Wires)
                : new List<SchematicWire>();
            eng.AmbientTemperatureC = ambient != null
                ? ambient.TemperatureC
                : AmbientConditions.StandardTemperatureC;
            eng.AmbientHumidityPercent = ambient != null
                ? ambient.HumidityPercent
                : AmbientConditions.StandardHumidityPercent;
            var gndVertices = new List<int>();   // every Ground pin's vertex
            var gndNames = new List<string>();   // round-67: parallel net names

            // -- 1. vertices: every component pin cell and every free
            //    wire-end cell, keyed BY CELL so touching points are
            //    one vertex (the physical junction law).
            for (int c = 0; c < sheet.Components.Count; c++)
            {
                SchematicComponent comp = sheet.Components[c];
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null || part.Pins == null) continue;
                for (int p = 0; p < part.Pins.Length; p++)
                {
                    double wx, wy;
                    if (!comp.TryPinWorld(part, part.Pins[p].Id,
                            out wx, out wy)) continue;
                    GridPoint cell = PowerLabGeometry.Snap(wx, wy);
                    int vi = eng.VertexFor(cell, comp.Id + "."
                        + part.Pins[p].Id);
                    if (part.Id == "gnd")
                    {
                        gndVertices.Add(vi);
                        gndNames.Add(comp.GroundNameNormalized);
                    }
                }
            }
            for (int w = 0; w < sheet.Wires.Count; w++)
            {
                SchematicWire wire = sheet.Wires[w];
                if (wire.Broken) continue;
                double wx, wy;
                if (wire.Start != null
                    && sheet.TryResolveEndpoint(wire.Start, out wx, out wy))
                {
                    eng.VertexFor(PowerLabGeometry.Snap(wx, wy), null);
                }
                if (wire.End != null
                    && sheet.TryResolveEndpoint(wire.End, out wx, out wy))
                {
                    eng.VertexFor(PowerLabGeometry.Snap(wx, wy), null);
                }
            }
            if (eng._vertices.Count == 0)
            {
                eng.Warnings.Add("the sheet has no pins or wire ends — nothing to simulate");
                eng._rows = 0;
                eng._branches = 0;
                eng.Reset();
                return eng;
            }
            if (gndVertices.Count == 0)
            {
                // No ground symbol anywhere: the deck warns too
                // ("SPICE needs node 0"). Every island still gets a
                // local reference below (its first used node), so the
                // math never goes singular — but say it out loud.
                eng.Warnings.Add("no ground symbol — vertex '"
                    + eng._vertices[0].Key + "' used as the 0 V reference");
            }

            // -- 1b. probes (round-17): a net label's cell becomes a
            //    real vertex BEFORE the wire split, so a wire running
            //    through it splits there (the junction law) and the
            //    probe can bridge two circuits without a long wire.
            if (sheet.Labels != null)
            {
                for (int li = 0; li < sheet.Labels.Count; li++)
                {
                    NetLabel plabel = sheet.Labels[li];
                    if (plabel == null) continue;
                    eng.VertexFor(new GridPoint(plabel.X, plabel.Y),
                        "probe:" + plabel.Text);
                }
            }

            // -- 2. wire sub-edges: split each wire's path at every
            //    vertex cell that sits on it (endpoints, pin-on-segment
            //    taps, free-end taps) — the fine copper model.
            for (int w = 0; w < sheet.Wires.Count; w++)
            {
                SchematicWire wire = sheet.Wires[w];
                if (wire.Broken || wire.Points == null
                    || wire.Points.Count < 2) continue;
                var edge = new WireEdge
                {
                    WireId = wire.Id,
                    SheetWire = wire,
                    DiameterMils = sheet.WireDiameterMils(wire)
                };
                eng.SplitWire(wire.Points, edge);
                if (edge.Subs.Count > 0) eng._wires.Add(edge);
            }

            // -- 3. component elements: R/C/L/V/I between their pins.
            for (int c = 0; c < sheet.Components.Count; c++)
            {
                SchematicComponent comp = sheet.Components[c];
                LibraryPart part = PowerLabLibrary.Find(comp.PartId);
                if (part == null) continue;
                if (part.EmitsNothing)
                {
                    // The ideal voltmeter stamps NOTHING (an open by
                    // definition) but its pins are real nodes — mark
                    // them used so a wired meter reads the potential
                    // and an unwired one reads a plain 0 V instead
                    // of an NaN. Grounds keep their own path.
                    if (comp.PartId == "voltmeter" && part.Pins != null)
                    {
                        for (int p = 0; p < part.Pins.Length; p++)
                        {
                            double px, py;
                            if (!comp.TryPinWorld(part, part.Pins[p].Id,
                                out px, out py)) continue;
                            int pv = eng.VertexFor(
                                PowerLabGeometry.Snap(px, py),
                                comp.Id + "." + part.Pins[p].Id);
                            eng._vertices[pv].Used = true;
                        }
                    }
                    continue; // gnd: datum only
                }
                if (comp.IsOpamp)
                {
                    // Round-67: the op-amp intercepts BEFORE the
                    // template-letter dispatch (its deck line is an
                    // X subckt call; the engine law is StampOpamp).
                    // Five real pins resolved by id — order-free.
                    string[] pinIds = { "in+", "in-", "out", "v+", "v-" };
                    int[] pvOp = new int[5];
                    bool opFail = false;
                    for (int pi = 0; pi < pinIds.Length; pi++)
                    {
                        double px, py;
                        if (!comp.TryPinWorld(part, pinIds[pi],
                                out px, out py))
                        {
                            opFail = true;
                            break;
                        }
                        pvOp[pi] = eng.VertexFor(
                            PowerLabGeometry.Snap(px, py),
                            comp.Id + "." + pinIds[pi]);
                        eng._vertices[pvOp[pi]].Used = true;
                    }
                    if (opFail) continue;
                    for (int pi = 1; pi < pvOp.Length; pi++)
                    {
                        if (pvOp[pi] == pvOp[0])
                        {
                            eng.Warnings.Add(comp.Id + ": two pins land"
                                + " on the same cell — skipped");
                            opFail = true;
                        }
                    }
                    if (opFail) continue;
                    eng._ops.Add(new ElOp
                    {
                        Ip = pvOp[0], In = pvOp[1], Out = pvOp[2],
                        Vp = pvOp[3], Vn = pvOp[4],
                        Comp = comp
                    });
                    continue;
                }
                if (comp.IsXfmr)
                {
                    // Round-69: the transformer/choke intercepts
                    // BEFORE the template dispatch (its deck line
                    // is an X call; the engine law is StampXfmr).
                    // Four real pins resolved by id — order-free.
                    string[] pinIdsX = { "p1", "p2", "s1", "s2" };
                    int[] pvX = new int[4];
                    bool xfFail = false;
                    for (int pi = 0; pi < pinIdsX.Length; pi++)
                    {
                        double px, py;
                        if (!comp.TryPinWorld(part, pinIdsX[pi], out px, out py))
                        {
                            xfFail = true;
                            break;
                        }
                        pvX[pi] = eng.VertexFor(
                            PowerLabGeometry.Snap(px, py),
                            comp.Id + "." + pinIdsX[pi]);
                        eng._vertices[pvX[pi]].Used = true;
                    }
                    if (xfFail) continue;
                    for (int pi = 1; pi < pvX.Length; pi++)
                    {
                        if (pvX[pi] == pvX[0])
                        {
                            eng.Warnings.Add(comp.Id + ": two pins land"
                                + " on the same cell — skipped");
                            xfFail = true;
                        }
                    }
                    if (xfFail) continue;
                    eng._xfs.Add(new ElXf
                    {
                        A1 = pvX[0], B1 = pvX[1],
                        A2 = pvX[2], B2 = pvX[3],
                        Comp = comp
                    });
                    continue;
                }
                if (comp.IsOpto)
                {
                    // Round-77: the optocoupler intercepts
                    // BEFORE the template dispatch (its deck
                    // line would be two devices; the law is
                    // StampOpto + CTR in the commits).
                    string[] pinIdsO = new string[] { "a", "k", "c", "e" };
                    int[] pvO = new int[4];
                    bool optFail = false;
                    for (int pi = 0; pi < 4; pi++)
                    {
                        double px, py;
                        if (!comp.TryPinWorld(part, pinIdsO[pi],
                                out px, out py))
                        {
                            optFail = true;
                            break;
                        }
                        pvO[pi] = eng.VertexFor(
                            PowerLabGeometry.Snap(px, py),
                            comp.Id + "." + pinIdsO[pi]);
                        eng._vertices[pvO[pi]].Used = true;
                    }
                    if (!optFail)
                        eng._optos.Add(new ElOpto
                        {
                            A = pvO[0], K = pvO[1],
                            C = pvO[2], E = pvO[3], Comp = comp
                        });
                    continue;
                }
                if (comp.IsHeader)
                {
                    // R83: pure terminals — the copper is whatever the
                    // user wires between the pins; the wires and
                    // labels create the vertices. No elements.
                    continue;
                }
                if (comp.IsRelay)
                {
                    // R83: the relay (K) — the coil is L + R in series
                    // through an internal node (the real L/R pull-in
                    // transient), the contacts are state-driven switch
                    // elements (hysteresis + bounce in CommitRelay;
                    // the stamp law mirrors the switch's).
                    if (part.Pins == null || part.Pins.Length != 5)
                    {
                        eng.Warnings.Add(comp.Id
                            + ": needs five pins (a1 a2 c no nc)");
                        continue;
                    }
                    int[] rptr = new int[5];
                    bool relayOk = true;
                    string[] rpin = { "a1", "a2", "c", "no", "nc" };
                    for (int pi = 0; pi < 5; pi++)
                    {
                        double px, py;
                        if (!comp.TryPinWorld(part, rpin[pi],
                                out px, out py)) { relayOk = false; break; }
                        rptr[pi] = eng.VertexFor(
                            PowerLabGeometry.Snap(px, py),
                            comp.Id + "." + rpin[pi]);
                        eng._vertices[rptr[pi]].Used = true;
                        if (pi > 0 && rptr[pi] == rptr[pi - 1])
                            relayOk = false;
                    }
                    if (!relayOk)
                    {
                        eng.Warnings.Add(comp.Id
                            + ": relay pins overlap or are unwired");
                        continue;
                    }
                    int va1 = rptr[0], va2 = rptr[1], vc0 = rptr[2];
                    int vno = rptr[3], vnc = rptr[4];
                    // the internal coil node lives FAR off-grid (its
                    // key must stay a parseable cell for SplitWire's
                    // key law, but no real segment can reach it) —
                    // registered through VertexFor so nothing else
                    // can ever create a twin at that key.
                    int vcoil = eng.VertexFor(
                        new GridPoint(1000000, eng._vertices.Count),
                        comp.Id + ".coil");
                    eng._vertices[vcoil].Used = true;
                    double coilR = comp.RelayCoilROhm > 0.0
                        ? comp.RelayCoilROhm : 70.0;
                    double coilL = comp.RelayCoilH > 0.0
                        ? comp.RelayCoilH : 0.05;
                    ElL lEl = new ElL
                    { A = va1, B = vcoil, Henry = coilL, Comp = comp };
                    eng._ls.Add(lEl);
                    ElR rEl = new ElR
                    { A = vcoil, B = va2, Ohm = coilR, Comp = comp };
                    eng._rs.Add(rEl);
                    double conR = comp.RelayContactROhm > 0.0
                        ? comp.RelayContactROhm : 0.05;
                    ElR noEl = new ElR
                    {
                        A = vc0, B = vno, Comp = comp,
                        RelayContact = true, RelayClosed = false,
                        RelayRonOhm = conR
                    };
                    eng._rs.Add(noEl);
                    ElR ncEl = new ElR
                    {
                        A = vc0, B = vnc, Comp = comp,
                        RelayContact = true, RelayClosed = true,
                        RelayRonOhm = conR
                    };
                    eng._rs.Add(ncEl);
                    eng._rls.Add(new ElRelay
                    {
                        Comp = comp, Rcoil = rEl, Lcoil = lEl,
                        NoEl = noEl, NcEl = ncEl,
                        On = false, BounceT = 0.0
                    });
                    continue;
                }
                if (comp.IsPot3)
                {
                    // R83: the 3-terminal trimmer — the wiper splits
                    // the track by PotPosition; the panel slider moves
                    // it live through the PotSplit update law.
                    if (part.Pins == null || part.Pins.Length != 3)
                    {
                        eng.Warnings.Add(comp.Id
                            + ": needs three pins (a w b)");
                        continue;
                    }
                    double pax, pay, pwx, pwy, pbx, pby;
                    if (!comp.TryPinWorld(part, "a", out pax, out pay)
                        || !comp.TryPinWorld(part, "w", out pwx, out pwy)
                        || !comp.TryPinWorld(part, "b", out pbx, out pby))
                        continue;
                    int vpa = eng.VertexFor(
                        PowerLabGeometry.Snap(pax, pay), comp.Id + ".a");
                    int vpw = eng.VertexFor(
                        PowerLabGeometry.Snap(pwx, pwy), comp.Id + ".w");
                    int vpb = eng.VertexFor(
                        PowerLabGeometry.Snap(pbx, pby), comp.Id + ".b");
                    eng._vertices[vpa].Used = true;
                    eng._vertices[vpw].Used = true;
                    eng._vertices[vpb].Used = true;
                    double rtot = ParseSpiceValue(comp.Value);
                    if (double.IsNaN(rtot) || rtot <= 0.0) rtot = 10000.0;
                    double pos = comp.PotPosition;
                    if (!(pos > 0.0)) pos = 0.0;
                    if (pos > 1.0) pos = 1.0;
                    eng._rs.Add(new ElR
                    {
                        A = vpa, B = vpw, Comp = comp,
                        Ohm = Math.Max(1e-3, rtot * pos),
                        PotSplit = 1, PotTotal = rtot
                    });
                    eng._rs.Add(new ElR
                    {
                        A = vpw, B = vpb, Comp = comp,
                        Ohm = Math.Max(1e-3, rtot * (1.0 - pos)),
                        PotSplit = 2, PotTotal = rtot
                    });
                    continue;
                }
                if (comp.IsSwitch && part.Pins != null
                    && part.Pins.Length == 4)
                {
                    // R83: the 4-pin tact — pins 1-2 and 3-4 are
                    // internally common pairs; ONE contact element
                    // (the real switch machinery: press, bounce, arc,
                    // weld) rides between the pairs.
                    int[] tptr = new int[4];
                    string[] tpin = { "1", "2", "3", "4" };
                    bool tactOk = true;
                    for (int pi = 0; pi < 4; pi++)
                    {
                        double px, py;
                        if (!comp.TryPinWorld(part, tpin[pi],
                                out px, out py)) { tactOk = false; break; }
                        tptr[pi] = eng.VertexFor(
                            PowerLabGeometry.Snap(px, py),
                            comp.Id + "." + tpin[pi]);
                        eng._vertices[tptr[pi]].Used = true;
                    }
                    if (tactOk && tptr[0] != tptr[2])
                    {
                        eng._rs.Add(new ElR
                        { A = tptr[0], B = tptr[1], Ohm = 1e-3 });
                        eng._rs.Add(new ElR
                        { A = tptr[2], B = tptr[3], Ohm = 1e-3 });
                        eng._rs.Add(new ElR
                        {
                            A = tptr[0], B = tptr[2], Comp = comp,
                            SwitchSlot = 0
                        });
                        continue;
                    }
                }
                if (comp.IsReg)
                {
                    // Round-71: the linear regulator intercepts
                    // BEFORE the template dispatch (its deck line
                    // is an X call; the engine law is StampReg).
                    // Pins resolved by id: in / adj / out for the
                    // linear parts (ground return = node 0); the
                    // switching-infrastructure parts (class 2)
                    // resolve in / fb / sw / gnd (round-72: the
                    // real PWM buck stamp, StampSwReg).
                    int regCls = comp.RegTopologyClass;
                    bool regSw = regCls == 2;
                    string[] pinIdsR;
                    if (regCls == 2 || regCls == 3)
                        pinIdsR = new string[] { "in", "fb", "sw", "gnd" };
                    else if (regCls == 4)
                        pinIdsR = new string[] { "in", "gnd", "out" };
                    else if (regCls == 7)
                        pinIdsR = new string[] { "k", "ref", "a" };
                    else if (regCls == 8)
                        pinIdsR = new string[] { "in", "gnd", "out", "ognd" };
                    else if (regCls == 9)
                        pinIdsR = new string[] { "l", "n", "out", "ognd" };
                    else if (regCls == 10)
                        pinIdsR = new string[] { "vin", "fb", "gnd", "gate" };
                    else
                        pinIdsR = new string[] { "in", "adj", "out" };
                    int[] pvR = new int[pinIdsR.Length];
                    bool regFail = false;
                    for (int pi = 0; pi < pinIdsR.Length; pi++)
                    {
                        double px, py;
                        if (!comp.TryPinWorld(part, pinIdsR[pi],
                                out px, out py))
                        {
                            regFail = true;
                            break;
                        }
                        pvR[pi] = eng.VertexFor(
                            PowerLabGeometry.Snap(px, py),
                            comp.Id + "." + pinIdsR[pi]);
                        eng._vertices[pvR[pi]].Used = true;
                    }
                    if (regFail) continue;
                    for (int pi = 1; pi < pvR.Length; pi++)
                    {
                        // in==out is a dead short on the bench;
                        // adj may share the OUT cell on fixed
                        // parts (the classic SOT-223 pinout ties
                        // them), so only in/out are checked.
                        if (pvR[2] == pvR[0])
                        {
                            eng.Warnings.Add(comp.Id + ": in and out"
                                + " land on the same cell — skipped");
                            regFail = true;
                        }
                    }
                    if (regFail) continue;
                    int onOffV = -1;
                    if (regSw)
                    {
                        // Round-73: the ON/OFF pin is optional —
                        // left unwired its vertex reads 0 V = ON,
                        // exactly the datasheet's open-pin law.
                        double ox, oy;
                        if (comp.TryPinWorld(part, "onoff",
                                out ox, out oy))
                        {
                            onOffV = eng.VertexFor(
                                PowerLabGeometry.Snap(ox, oy),
                                comp.Id + ".onoff");
                            eng._vertices[onOffV].Used = true;
                        }
                    }
                    // Round-76: the flyback controller's CS
                    // sense pin is optional (unwired = no peak
                    // limit, open-loop duty only).
                    int csV = -1;
                    int compV = -1;
                    if (regCls == 10)
                    {
                        double cx, cy;
                        if (comp.TryPinWorld(part, "cs",
                                out cx, out cy))
                        {
                            csV = eng.VertexFor(
                                PowerLabGeometry.Snap(cx, cy),
                                comp.Id + ".cs");
                            eng._vertices[csV].Used = true;
                        }
                        // R82.9: the COMP pin resolves optionally —
                        // unwired (RowOf < 0) keeps the FB-input law.
                        if (comp.TryPinWorld(part, "comp",
                                out cx, out cy))
                        {
                            compV = eng.VertexFor(
                                PowerLabGeometry.Snap(cx, cy),
                                comp.Id + ".comp");
                            eng._vertices[compV].Used = true;
                        }
                    }
                    // Round-74: pin roles by class — 2/3 buck/boost
                    // (in/fb/sw/gnd), 4 inverting (in/gnd/out; Adj
                    // unused), 7 shunt (k/ref/a ride In/Adj/Out),
                    // 8 isolated (in/gnd/out/ognd; Adj = output
                    // return). Linear 0/1 (incl. negative) in/adj//out: the ADJ pin IS the part's reference node
                    // (on fixed parts it ties straight to the
                    // rail's ground in every fixture/example
                    // wiring; on adjustable parts it is the
                    // datasheet VREF node), so the ABSOLUTE
                    // checks (vin-abs, pass differential, Iq
                    // frame, the target rail) anchor there — NOT
                    // at vertex 0, which is an arbitrary sheet
                    // cell, not SPICE node 0.
                    int rIn = pvR[0], rAdj = pvR[1], rOut = pvR[2];
                    int rGnd = rAdj;
                    if (regCls == 2 || regCls == 3) rGnd = pvR[3];
                    else if (regCls == 4) { rGnd = pvR[1]; rAdj = 0; }
                    else if (regCls == 8 || regCls == 9)
                        { rGnd = pvR[1]; rAdj = pvR[3]; }
                    else if (regCls == 10)
                        { rGnd = pvR[2]; rOut = pvR[3]; }
                    ElReg swReg = new ElReg
                    {
                        In = rIn, Adj = rAdj, Out = rOut, Gnd = rGnd,
                        Comp = comp, FreqScale = 1.0, OnOff = onOffV,
                        Cs = csV,
                        CompPin = compV
                    };
                    // R82.6: the SW-net inductor is resolved LAZILY at
                    // the first stamp (SheetLFor below) — the sheet may
                    // wire the coil after the part, so the element lists
                    // are not complete at registration time.
                    eng._regs.Add(swReg);
                    continue;
                }
                if (string.IsNullOrEmpty(part.SpiceTemplate))
                {
                    eng.Warnings.Add(comp.Id + ": no netlist template yet — not simulated");
                    continue;
                }
                char letter = part.SpiceTemplate[0];
                if (letter != 'R' && letter != 'C' && letter != 'L'
                    && letter != 'V' && letter != 'I' && letter != 'Q'
                    && letter != 'D' && letter != 'M' && letter != 'G'
                    && letter != 'T')
                {
                    eng.Warnings.Add(comp.Id + ": element type '"
                        + letter + "' is not modelled by the engine yet");
                    continue;
                }
                if (letter == 'D')
                {
                    // Round-30f (run-3): the diode junction. Two-pin
                    // parts stamp ONE ElD (A → K) with the bulk Rs as
                    // a real series ElR behind an internal node; the
                    // bridge (d-bridge, pins + − AC AC) stamps FOUR
                    // junctions sharing the component — the same
                    // multi-element precedent as the multi-throw
                    // switch's two contact slots.
                    if (part.Pins == null
                        || (part.Pins.Length != 2
                            && part.Pins.Length != 4))
                    {
                        eng.Warnings.Add(comp.Id
                            + ": needs two pins (A K) — or four (P N AC AC)");
                        continue;
                    }
                    int[] pv = new int[part.Pins.Length];
                    double[] wx = new double[part.Pins.Length];
                    double[] wy = new double[part.Pins.Length];
                    bool pinFail = false;
                    for (int p = 0; p < part.Pins.Length; p++)
                    {
                        double px, py;
                        if (!comp.TryPinWorld(part, part.Pins[p].Id,
                                out px, out py))
                        {
                            pinFail = true;
                            break;
                        }
                        wx[p] = px;
                        wy[p] = py;
                        pv[p] = eng.VertexFor(
                            PowerLabGeometry.Snap(px, py),
                            comp.Id + "." + part.Pins[p].Id);
                        eng._vertices[pv[p]].Used = true;
                    }
                    if (pinFail) continue;
                    for (int p = 1; p < pv.Length; p++)
                    {
                        if (pv[p] == pv[0])
                        {
                            eng.Warnings.Add(comp.Id + ": two pins land"
                                + " on the same cell — skipped");
                            pinFail = true;
                        }
                    }
                    if (pinFail) continue;
                    if (pv.Length == 4)
                    {
                        // pins: 0 = P (+), 1 = N (−), 2 = AC1, 3 = AC2.
                        // The classic bridge: AC1/AC2 feed P through two
                        // junctions, N lifts AC1/AC2 through two more.
                        int vp = pv[0], vn = pv[1];
                        int vac1 = pv[2], vac2 = pv[3];
                        if (vp == vn || vac1 == vac2
                            || vp == vac1 || vp == vac2
                            || vn == vac1 || vn == vac2)
                        {
                            eng.Warnings.Add(comp.Id + ": two pins land"
                                + " on the same cell — skipped");
                            continue;
                        }
                        eng._ds.Add(new ElD
                        { A = vac1, K = vp, Pin0 = vp, Comp = comp });
                        eng._ds.Add(new ElD
                        { A = vac2, K = vp, Pin0 = vp, Comp = comp });
                        eng._ds.Add(new ElD
                        { A = vn, K = vac1, Pin0 = vp, Comp = comp });
                        eng._ds.Add(new ElD
                        { A = vn, K = vac2, Pin0 = vp, Comp = comp });
                        continue;
                    }
                    // Round-66: a DIAC rides the D template but is
                    // NOT a junction diode — intercept it here
                    // (comp.IsDiac) so the DIAC breakover law owns it
                    // (D-behind-1855 precedent; "diac-db3" never
                    // trips the diode gate anyway).
                    if (comp.IsDiac)
                    {
                        if (part.Pins.Length != 2)
                        {
                            eng.Warnings.Add(comp.Id
                                + ": needs two pins (A K)");
                            continue;
                        }
                        double dx, dy, kx, ky;
                        if (!comp.TryPinWorld(part, part.Pins[0].Id,
                                out dx, out dy)
                            || !comp.TryPinWorld(part, part.Pins[1].Id,
                                out kx, out ky))
                            continue;
                        int vd = eng.VertexFor(
                            PowerLabGeometry.Snap(dx, dy),
                            comp.Id + "." + part.Pins[0].Id);
                        int vk = eng.VertexFor(
                            PowerLabGeometry.Snap(kx, ky),
                            comp.Id + "." + part.Pins[1].Id);
                        if (vd == vk)
                        {
                            eng.Warnings.Add(comp.Id
                                + ": both pins land on the same cell — skipped");
                            continue;
                        }
                        eng._vertices[vd].Used = true;
                        eng._vertices[vk].Used = true;
                        eng._xs.Add(new ElX
                        { A = vd, K = vk, Comp = comp });
                        continue;
                    }
                    // Two-pin junction: A (anode) = pins[0],
                    // K (cathode) = pins[1]; bulk Rs becomes a real
                    // series resistor behind an internal node so the
                    // stamp keeps the pure Shockley law.
                    int vA = pv[0], vK = pv[1];
                    double rs = comp.DiodeRsOhm;
                    if (rs > 1e-6)
                    {
                        int vj = eng.VertexFor(
                            PowerLabGeometry.Snap(
                                (wx[0] + wx[1]) / 2.0,
                                (wy[0] + wy[1]) / 2.0),
                            comp.Id + ".d");
                        if (vj == vA || vj == vK)
                        {
                            eng.Warnings.Add(comp.Id + ": bulk-Rs node"
                                + " lands on a pin — skipped");
                            continue;
                        }
                        eng._vertices[vj].Used = true;
                        eng._ds.Add(new ElD
                        { A = vA, K = vj, Pin0 = vA, Comp = comp });
                        eng._rs.Add(new ElR
                        { A = vj, B = vK, Ohm = rs, Comp = comp });
                    }
                    else
                    {
                        eng._ds.Add(new ElD
                        { A = vA, K = vK, Pin0 = vA, Comp = comp });
                    }
                    continue;
                }
                if (letter == 'Q')
                {
                    // Round-23: the BJT — pins C B E, the value is the
                    // part number (BC547); the physics lives in
                    // StampBjt (Ebers-Moll DC, both junctions).
                    if (part.Pins == null || part.Pins.Length != 3)
                    {
                        eng.Warnings.Add(comp.Id
                            + ": needs three pins (C B E)");
                        continue;
                    }
                    double qcx, qcy, qbx, qby, qex, qey;
                    if (!comp.TryPinWorld(part, part.Pins[0].Id,
                            out qcx, out qcy)
                        || !comp.TryPinWorld(part, part.Pins[1].Id,
                            out qbx, out qby)
                        || !comp.TryPinWorld(part, part.Pins[2].Id,
                            out qex, out qey))
                        continue;
                    int vqc = eng.VertexFor(
                        PowerLabGeometry.Snap(qcx, qcy),
                        comp.Id + "." + part.Pins[0].Id);
                    int vqb = eng.VertexFor(
                        PowerLabGeometry.Snap(qbx, qby),
                        comp.Id + "." + part.Pins[1].Id);
                    int vqe = eng.VertexFor(
                        PowerLabGeometry.Snap(qex, qey),
                        comp.Id + "." + part.Pins[2].Id);
                    if (vqc == vqb || vqb == vqe || vqc == vqe)
                    {
                        eng.Warnings.Add(comp.Id + ": two pins land on"
                            + " the same cell — skipped");
                        continue;
                    }
                    eng._vertices[vqc].Used = true;
                    eng._vertices[vqb].Used = true;
                    eng._vertices[vqe].Used = true;
                    eng._qs.Add(new ElQ
                    {
                        C = vqc, B = vqb, E = vqe,
                        Comp = comp,
                        // Round-65: polarity is the exact part
                        // number's (q-2n3906, q-bc557 … are PNP).
                        Npn = !SchematicComponent
                            .TransistorIsPnpPartId(part.Id)
                    });
                    continue;
                }
                if (letter == 'M')
                {
                    // Resolve by pin role, not by array position: the
                    // IRLZ34N catalog symbol is G/D/S while the engine's
                    // internal convention is D/G/S/B.  A three-terminal
                    // discrete package has its bulk tied to the source.
                    PartPin dPin = part.FindPin("d");
                    PartPin gPin = part.FindPin("g");
                    PartPin sPin = part.FindPin("s");
                    if (part.Pins == null
                        || (part.Pins.Length != 3 && part.Pins.Length != 4)
                        || dPin == null || gPin == null || sPin == null)
                    {
                        eng.Warnings.Add(comp.Id
                            + ": needs D G S pins (and optional B)");
                        continue;
                    }
                    PartPin bPin = part.Pins.Length == 4
                        ? part.FindPin("b") : null;
                    if (part.Pins.Length == 4 && bPin == null)
                        bPin = part.Pins[3];
                    double mdx, mdy, mgx, mgy, msx, msy, mbx, mby;
                    if (!comp.TryPinWorld(part, dPin.Id, out mdx, out mdy)
                        || !comp.TryPinWorld(part, gPin.Id, out mgx, out mgy)
                        || !comp.TryPinWorld(part, sPin.Id, out msx, out msy))
                        continue;
                    int vmd = eng.VertexFor(
                        PowerLabGeometry.Snap(mdx, mdy), comp.Id + "." + dPin.Id);
                    int vmg = eng.VertexFor(
                        PowerLabGeometry.Snap(mgx, mgy), comp.Id + "." + gPin.Id);
                    int vms = eng.VertexFor(
                        PowerLabGeometry.Snap(msx, msy), comp.Id + "." + sPin.Id);
                    int vmb = vms;
                    if (bPin != null)
                    {
                        if (!comp.TryPinWorld(part, bPin.Id, out mbx, out mby))
                            continue;
                        vmb = eng.VertexFor(
                            PowerLabGeometry.Snap(mbx, mby), comp.Id + "." + bPin.Id);
                    }
                    if (vmd == vmg || vmg == vms || vmd == vms)
                    {
                        eng.Warnings.Add(comp.Id + ": two pins land on"
                            + " the same cell — skipped");
                        continue;
                    }
                    eng._vertices[vmd].Used = true;
                    eng._vertices[vmg].Used = true;
                    eng._vertices[vms].Used = true;
                    eng._vertices[vmb].Used = true;
                    eng._ms.Add(new ElM
                    {
                        D = vmd, G = vmg, S = vms, B = vmb,
                        Comp = comp,
                        Nch = !SchematicComponent
                            .TransistorIsPChannelPartId(part.Id)
                    });
                    continue;
                }
                if (letter == 'G' && comp.IsIgbt)
                {
                    // Round-66: the IGBT — pins C G E in the BJT
                    // layout. StampIgbt: MOSFET-core channel law
                    // (eq-drain coords, td = C physical) with a pn-
                    // drop offset, the co-pack freewheel diode
                    // (E→C) and the BV avalanche knee.
                    if (part.Pins == null || part.Pins.Length != 3)
                    {
                        eng.Warnings.Add(comp.Id
                            + ": needs three pins (C G E)");
                        continue;
                    }
                    double gcx, gcy, ggx, ggy, gex, gey;
                    if (!comp.TryPinWorld(part, part.Pins[0].Id,
                            out gcx, out gcy)
                        || !comp.TryPinWorld(part, part.Pins[1].Id,
                            out ggx, out ggy)
                        || !comp.TryPinWorld(part, part.Pins[2].Id,
                            out gex, out gey))
                        continue;
                    int vgc = eng.VertexFor(
                        PowerLabGeometry.Snap(gcx, gcy),
                        comp.Id + "." + part.Pins[0].Id);
                    int vgg = eng.VertexFor(
                        PowerLabGeometry.Snap(ggx, ggy),
                        comp.Id + "." + part.Pins[1].Id);
                    int vge = eng.VertexFor(
                        PowerLabGeometry.Snap(gex, gey),
                        comp.Id + "." + part.Pins[2].Id);
                    if (vgc == vgg || vgg == vge || vgc == vge)
                    {
                        eng.Warnings.Add(comp.Id + ": two pins land on"
                            + " the same cell — skipped");
                        continue;
                    }
                    eng._vertices[vgc].Used = true;
                    eng._vertices[vgg].Used = true;
                    eng._vertices[vge].Used = true;
                    eng._gs.Add(new ElG
                    { C = vgc, G = vgg, E = vge, Comp = comp });
                    continue;
                }
                if (letter == 'T' && comp.IsTriac)
                {
                    // Round-66: the TRIAC — pins MT2 G MT1 (the
                    // SPICE order A=MT2, G, K=MT1). StampTriac: off
                    // = leak + Cak companion; on = Norton of
                    // Vak = Dir·(VT0 + rd·I); the gate branch rides
                    // an Rg + fixed-drop operating point. Firing is
                    // sticky within a sub-step and the commit
                    // follows the stamp decision (mirror law).
                    if (part.Pins == null || part.Pins.Length != 3)
                    {
                        eng.Warnings.Add(comp.Id
                            + ": needs three pins (MT2 G MT1)");
                        continue;
                    }
                    double atx, aty, gtx, gty, ktx, kty;
                    if (!comp.TryPinWorld(part, part.Pins[0].Id,
                            out atx, out aty)
                        || !comp.TryPinWorld(part, part.Pins[1].Id,
                            out gtx, out gty)
                        || !comp.TryPinWorld(part, part.Pins[2].Id,
                            out ktx, out kty))
                        continue;
                    int vat = eng.VertexFor(
                        PowerLabGeometry.Snap(atx, aty),
                        comp.Id + "." + part.Pins[0].Id);
                    int vgt = eng.VertexFor(
                        PowerLabGeometry.Snap(gtx, gty),
                        comp.Id + "." + part.Pins[1].Id);
                    int vkt = eng.VertexFor(
                        PowerLabGeometry.Snap(ktx, kty),
                        comp.Id + "." + part.Pins[2].Id);
                    if (vat == vgt || vgt == vkt || vat == vkt)
                    {
                        eng.Warnings.Add(comp.Id + ": two pins land on"
                            + " the same cell — skipped");
                        continue;
                    }
                    eng._vertices[vat].Used = true;
                    eng._vertices[vgt].Used = true;
                    eng._vertices[vkt].Used = true;
                    eng._ts.Add(new ElT
                    { A = vat, G = vgt, K = vkt, Comp = comp });
                    continue;
                }
                // Round-30e: a multi-throw switch is THREE pins
                // (common C, throws A/B) and TWO contact elements —
                // the BJT branch above is the precedent for leaving
                // the two-pin path.
                if (comp.IsSwitch && part.Pins != null
                    && part.Pins.Length == 3)
                {
                    double ccx, ccy, aax, aay, bbx, bby;
                    if (!comp.TryPinWorld(part, part.Pins[0].Id,
                            out ccx, out ccy)
                        || !comp.TryPinWorld(part, part.Pins[1].Id,
                            out aax, out aay)
                        || !comp.TryPinWorld(part, part.Pins[2].Id,
                            out bbx, out bby))
                        continue;
                    int vcc = eng.VertexFor(
                        PowerLabGeometry.Snap(ccx, ccy),
                        comp.Id + "." + part.Pins[0].Id);
                    int vaa = eng.VertexFor(
                        PowerLabGeometry.Snap(aax, aay),
                        comp.Id + "." + part.Pins[1].Id);
                    int vbb = eng.VertexFor(
                        PowerLabGeometry.Snap(bbx, bby),
                        comp.Id + "." + part.Pins[2].Id);
                    if (vcc == vaa || vcc == vbb || vaa == vbb)
                    {
                        eng.Warnings.Add(comp.Id + ": two pins land on"
                            + " the same cell — skipped");
                        continue;
                    }
                    eng._vertices[vcc].Used = true;
                    eng._vertices[vaa].Used = true;
                    eng._vertices[vbb].Used = true;
                    string swValue = comp.Value;
                    if (string.IsNullOrWhiteSpace(swValue))
                        swValue = part.DefaultValue;
                    if (string.IsNullOrWhiteSpace(swValue))
                        swValue = "0.001";
                    double swOhm = ParseSpiceValue(swValue);
                    if (double.IsNaN(swOhm) || swOhm <= 0.0)
                        swOhm = Math.Max(comp.SwitchContactROhm, 1e-6);
                    // No parasitics/TCR/Johnson on contacts — the
                    // stamp gate owns the switch physics.
                    eng._rs.Add(new ElR
                    {
                        A = vcc, B = vaa, Ohm = swOhm,
                        Comp = comp, SwitchSlot = 0
                    });
                    eng._rs.Add(new ElR
                    {
                        A = vcc, B = vbb, Ohm = swOhm,
                        Comp = comp, SwitchSlot = 1
                    });
                    continue;
                }
                if (part.Pins == null || part.Pins.Length != 2)
                {
                    eng.Warnings.Add(comp.Id + ": needs exactly two pins");
                    continue;
                }
                double ax, ay, bx, by;
                if (!comp.TryPinWorld(part, part.Pins[0].Id, out ax, out ay)
                    || !comp.TryPinWorld(part, part.Pins[1].Id, out bx, out by))
                    continue;
                int va = eng.VertexFor(PowerLabGeometry.Snap(ax, ay),
                    comp.Id + "." + part.Pins[0].Id);
                int vb = eng.VertexFor(PowerLabGeometry.Snap(bx, by),
                    comp.Id + "." + part.Pins[1].Id);
                if (va == vb)
                {
                    eng.Warnings.Add(comp.Id + ": both pins land on the same cell — skipped");
                    continue;
                }
                eng._vertices[va].Used = true;
                eng._vertices[vb].Used = true;
                string value = comp.Value;
                if (string.IsNullOrWhiteSpace(value)) value = part.DefaultValue;
                if (string.IsNullOrWhiteSpace(value)) value = "0";

                if (letter == 'R' && comp.IsFuse)
                {
                    // Round-69: the fuse — an R-template intercepted
                    // by IsFuse: NO ElR, NO probe load (the element
                    // resistance IS the device law: StampFuse reads
                    // R(T) and the thermal advance owns the melt —
                    // the lamp precedent, a protective device here).
                    eng._fuses.Add(new ElFuse
                    { A = va, B = vb, Comp = comp });
                    continue;
                }
                if (letter == 'R' && comp.IsLamp)
                {
                    // Round-66: the lamp — an R-template intercepted
                    // by IsLamp: NO ElR, NO probe load (the filament
                    // resistance IS the device). The stamp reads
                    // 1/R(T) from the filament temperature the
                    // thermal advance owns (sub-step law τ/50).
                    eng._lamps.Add(new ElLamp
                    { A = va, B = vb, Comp = comp });
                    continue;
                }
                if (letter == 'R')
                {
                    double ohm = ParseSpiceValue(value);
                    if (double.IsNaN(ohm)) { ohm = 0.0; eng.Warnings.Add(comp.Id + ": bad resistance '" + value + "' — 0 used"); }
                    var elr = new ElR { A = va, B = vb, Ohm = ohm, Comp = comp };
                    // Round-23: MODEL-DRIVEN parasitics — the chosen
                    // package decides the physics (documented in
                    // docs/power-lab-resistor-fields.md):
                    //   Ls = 1 nH/mm of lead span (THT) or 0.5 nH (chip)
                    //   Cp = 0.7 pF axial / size-scaled chip capacitance
                    if (ohm > 0.0)
                    {
                        string mdl = comp.Model3D ?? "";
                        bool chip = string.Equals(comp.Mount, "SMD",
                            StringComparison.OrdinalIgnoreCase);
                        if (chip)
                        {
                            elr.LsH = 0.5e-9;
                            double cp = 0.3e-12;
                            if (mdl == "0201") cp = 0.15e-12;
                            else if (mdl == "0402") cp = 0.20e-12;
                            else if (mdl == "0603") cp = 0.25e-12;
                            else if (mdl == "0805") cp = 0.30e-12;
                            else if (mdl == "1206") cp = 0.40e-12;
                            else if (mdl == "1210") cp = 0.50e-12;
                            else if (mdl == "2010") cp = 0.60e-12;
                            else if (mdl == "2512") cp = 0.70e-12;
                            elr.CpF = cp;
                        }
                        else
                        {
                            double pitch = 10.0;
                            if (mdl == "0204") pitch = 6.5;
                            else if (mdl == "0207/13") pitch = 13.0;
                            else if (mdl == "0411") pitch = 15.0;
                            else if (mdl == "0515") pitch = 19.0;
                            else if (mdl == "0207" || mdl == "0207/10")
                                pitch = 10.0;
                            elr.LsH = pitch * 1e-9;
                            elr.CpF = 0.7e-12;
                        }
                    }
                    // The ammeter is an ideal instrument, not an axial
                    // resistor: its catalog contract is only the 1 mΩ
                    // series shunt.  Giving it a resistor package's lead
                    // L/C makes V/R differ from the solved branch current
                    // during transients and breaks the meter readback.
                    if (comp.PartId == "ammeter")
                    {
                        elr.LsH = 0.0;
                        elr.CpF = 0.0;
                    }
                    // Run-14: the MOV's real junction capacitance
                    // (300–430 pF disc) overrides the package
                    // default — the disc's C sits right across the
                    // clamp path.
                    if (comp.VaristorCjF > 0.0)
                        elr.CpF = comp.VaristorCjF;
                    eng._rs.Add(elr);
                    int probeCh = ProbeChannelIndex(comp.PartId);
                    if (probeCh >= 0)
                    {
                        // A PROBE is a real load, never an ideal open:
                        // the Value above stamps the 1 MΩ tip, and the
                        // body capacitance of a x1 probe (~10 pF) sits
                        // tip-to-clip. The branch doubles as the trace
                        // tap the scope feed reads.
                        elr.LsH = 0.0;
                        elr.CpF = 10e-12;
                        // Round-32 (the owner's probe rule): one
                        // probe per channel — a duplicate never
                        // steals the tap (the UI refuses placement;
                        // this is the belt for old sheets). The
                        // duplicate still loads the net like any
                        // probe; only the trace tap stays with the
                        // FIRST probe.
                        if (eng._chProbes[probeCh] != null)
                        {
                            eng.Warnings.Add(comp.Id + ": CH"
                                + (probeCh + 1).ToString(
                                    CultureInfo.InvariantCulture)
                                + " already has a probe — the duplicate"
                                + " keeps loading the net but the trace"
                                + " tap stays with the first probe"
                                + " (one probe per channel).");
                        }
                        else
                        {
                            eng._chProbes[probeCh] = elr;
                        }
                    }
                }
                else if (letter == 'C')
                {
                    double f = ParseSpiceValue(value);
                    if (double.IsNaN(f)) { f = 0.0; eng.Warnings.Add(comp.Id + ": bad capacitance '" + value + "' — 0 used"); }
                    eng._cs.Add(new ElC
                    {
                        A = va, B = vb, Farad = f, Comp = comp
                    });
                }
                else if (letter == 'L')
                {
                    double h = ParseSpiceValue(value);
                    if (double.IsNaN(h)) { h = 0.0; eng.Warnings.Add(comp.Id + ": bad inductance '" + value + "' — 0 used"); }
                    eng._ls.Add(new ElL
                    {
                        A = va, B = vb, Henry = h, Comp = comp,
                        CpF = comp.IndCpF
                    });
                }
                else if (letter == 'V')
                {
                    var el = new ElV { A = va, B = vb };
                    ParseSourceValue(value, el);
                    el.RsPos = comp.SourceRpOhm;
                    el.RsNeg = comp.SourceRnOhm;
                    el.CapF = comp.SourceCapF;
                    el.NoiseRms = comp.SourceNoise;
                    el.TempcoPpm = comp.SourceTempcoPpm;
                    el.RippleVpp = comp.SourceRipple;
                    el.RippleHz = comp.SourceRippleHz;
                    el.LeakOhm = comp.SourceLeakOhm;
                    el.RiseS = comp.SourceRiseTimeS;
                    el.Comp = comp;
                    eng._vs.Add(el);
                }
                else // I
                {
                    var el = new ElI { A = va, B = vb };
                    // Round-15: every waveform kind parses (was
                    // SINE-only); a bare number keeps its warning.
                    if (LooksLikeWaveformValue(value))
                    {
                        ParseSourceValue(value, el);
                    }
                    else
                    {
                        double a = ParseSpiceValue(value);
                        if (double.IsNaN(a))
                        {
                            a = 0.0;
                            eng.Warnings.Add(comp.Id + ": bad current '"
                                + value + "' \u2014 0 used");
                        }
                        el.Amp = a;
                    }
                    el.ShuntOhm = comp.SourceShuntOhm;
                    el.CapF = comp.SourceCapF;
                    el.NoiseRms = comp.SourceNoise;
                    el.TempcoPpm = comp.SourceTempcoPpm;
                    el.RippleVpp = comp.SourceRipple;
                    el.RippleHz = comp.SourceRippleHz;
                    el.LeakOhm = comp.SourceLeakOhm;
                    el.RiseS = comp.SourceRiseTimeS;
                    el.Comp = comp;
                    eng._is.Add(el);
                }
            }
            // R82.11.9 (local): the island graph never saw the DC
            // conductance paths inside active regulator parts, so
            // their driven pins became floating islands whose datum
            // became Row = -1, dropping AddRhs drive current (the root
            // cause of RG-R and the dominant mechanism in RG-S).
            // Only union paths that actually carry DC current:
            //   class 10 (regulator): GATE ↔ GND
            // -- 3b. probes (round-17): same-text labels share a
            //    virtual bus, and EACH label reaches it through its
            //    own lead resistance (length x diameter, the wire
            //    law at ambient). Two probes therefore play the wire
            //    between A and B — with honest copper in the math.
            if (sheet.Labels != null && sheet.Labels.Count > 0)
            {
                var probeGroups = new Dictionary<string, List<int>>(
                    StringComparer.Ordinal);
                var probeLeads = new Dictionary<string, List<NetLabel>>(
                    StringComparer.Ordinal);
                for (int li = 0; li < sheet.Labels.Count; li++)
                {
                    NetLabel plabel = sheet.Labels[li];
                    if (plabel == null
                        || string.IsNullOrWhiteSpace(plabel.Text)) continue;
                    string ptext = plabel.Text.Trim();
                    int pvi;
                    if (!eng._vertexByKey.TryGetValue(
                        CellKey(new GridPoint(plabel.X, plabel.Y)),
                        out pvi)) continue;
                    eng._vertices[pvi].Used = true;
                    List<int> group;
                    if (!probeGroups.TryGetValue(ptext, out group))
                    {
                        group = new List<int>();
                        probeGroups[ptext] = group;
                        probeLeads[ptext] = new List<NetLabel>();
                    }
                    if (!group.Contains(pvi))
                    {
                        group.Add(pvi);
                        probeLeads[ptext].Add(plabel);
                    }
                }
                foreach (KeyValuePair<string, List<int>> pg in probeGroups)
                {
                    if (pg.Value.Count < 2) continue; // one label = a name
                    int bus = eng._vertices.Count;
                    eng._vertices.Add(new Vertex
                    {
                        Key = "probe:" + pg.Key,
                        DisplayName = "probe " + pg.Key,
                        Used = true
                    });
                    eng._vertices[bus].Net = bus;   // R82.7: the bus too
                    for (int gi = 0; gi < pg.Value.Count; gi++)
                    {
                        // R82.7: tag every member (and the bus) with the
                        // net id — element lookups must match by NET, not
                        // by pin vertex (the leads separate them).
                        eng._vertices[pg.Value[gi]].Net = bus;
                        NetLabel lead = probeLeads[pg.Key][gi];
                        double leadR = PowerLabWirePhysics.ResistanceOhm(
                            lead.LengthMm, lead.DiameterMils,
                            eng.AmbientTemperatureC,
                            eng.AmbientHumidityPercent);
                        eng._rs.Add(new ElR
                        {
                            A = pg.Value[gi],
                            B = bus,
                            Ohm = leadR
                        });
                    }
                }
            }

            // -- 3b. Round-67 NAMED GROUND ties: ground symbols with
            //    the same name are one reference net even on separate
            //    islands (the SPICE node-0 law, without hand-wiring a
            //    bus across the sheet). Join each name group with a
            //    near-zero tie resistor (1 mOhm: 10 mV at 10 A, well
            //    inside every measurement band, and the island union
            //    below merges the group under ONE datum). Differently
            //    named grounds stay isolated references, exactly as
            //    the round-12 law had them. The glyphs never change;
            //    the Ground name property carries the identity.
            {
                var tieByName = new Dictionary<string, int>(
                    StringComparer.OrdinalIgnoreCase);
                for (int g = 0; g < gndVertices.Count; g++)
                {
                    int first;
                    if (!tieByName.TryGetValue(gndNames[g], out first))
                    {
                        tieByName[gndNames[g]] = gndVertices[g];
                        continue;
                    }
                    if (first != gndVertices[g])
                    {
                        eng._rs.Add(new ElR
                        {
                            A = first,
                            B = gndVertices[g],
                            Ohm = 0.001,
                            Comp = null,
                            IsGroundTie = true
                        });
                    }
                }
            }

            // -- 4. ISLANDS and rows. The sheet may hold galvanically
            //    separate domains — a transformer's primary and its
            //    secondary, PGND vs SGND — and each island needs its
            //    OWN 0 V reference (round-12's isolated-ground law):
            //    the island's Ground symbol when one sits on it,
            //    otherwise its first used node plus an honest warning.
            //    Grounds are never merged across islands; stock SPICE
            //    cannot express this (every ground there is node 0),
            //    but the datum here is per connected component.
            int[] islandParent = new int[eng._vertices.Count];
            for (int v = 0; v < islandParent.Length; v++) islandParent[v] = v;
            for (int w = 0; w < eng._wires.Count; w++)
            {
                List<WireSub> subs = eng._wires[w].Subs;
                for (int s = 0; s < subs.Count; s++)
                    IslandUnion(islandParent, subs[s].A, subs[s].B);
            }
            for (int i = 0; i < eng._rs.Count; i++)
                IslandUnion(islandParent, eng._rs[i].A, eng._rs[i].B);
            for (int i = 0; i < eng._cs.Count; i++)
                IslandUnion(islandParent, eng._cs[i].A, eng._cs[i].B);
            for (int i = 0; i < eng._ls.Count; i++)
                IslandUnion(islandParent, eng._ls[i].A, eng._ls[i].B);
            for (int i = 0; i < eng._vs.Count; i++)
                IslandUnion(islandParent, eng._vs[i].A, eng._vs[i].B);
            for (int i = 0; i < eng._is.Count; i++)
                IslandUnion(islandParent, eng._is[i].A, eng._is[i].B);
            // Round-30f: a junction is a DC path (forward) — it
            // belongs to the island graph like any two-pin element.
            // (The BJT skips this list because its pins are label-
            // wired by the pin law; diodes wire with real wires.)
            for (int i = 0; i < eng._ds.Count; i++)
                IslandUnion(islandParent, eng._ds[i].A, eng._ds[i].K);
            // The BJT's base-emitter and base-collector junctions are
            // DC paths as well.  Omitting them leaves isolated
            // transistor pins on unrelated datum islands.
            for (int i = 0; i < eng._qs.Count; i++)
            {
                IslandUnion(islandParent, eng._qs[i].B, eng._qs[i].E);
                IslandUnion(islandParent, eng._qs[i].B, eng._qs[i].C);
            }
            // MOSFET power terminals have DC paths through the
            // channel and body diode.  The gate is deliberately not
            // unioned: it is insulated from those power nodes.
            for (int i = 0; i < eng._ms.Count; i++)
            {
                IslandUnion(islandParent, eng._ms[i].D, eng._ms[i].S);
                IslandUnion(islandParent, eng._ms[i].D, eng._ms[i].B);
            }
            // Round-66: the new power families wire like the
            // diode (real wires); union their terminals into the
            // island graph so each pin shares its net's datum.
            for (int i = 0; i < eng._gs.Count; i++)
            {
                // C-E is the power path.  G is only coupled through
                // capacitance/control, not a DC galvanic path; merging
                // it here would give an isolated gate drive the wrong
                // power-domain datum.
                IslandUnion(islandParent, eng._gs[i].C, eng._gs[i].E);
            }
            for (int i = 0; i < eng._ts.Count; i++)
            {
                IslandUnion(islandParent, eng._ts[i].A, eng._ts[i].K);
                IslandUnion(islandParent, eng._ts[i].A, eng._ts[i].G);
                IslandUnion(islandParent, eng._ts[i].G, eng._ts[i].K);
            }
            for (int i = 0; i < eng._xs.Count; i++)
                IslandUnion(islandParent, eng._xs[i].A, eng._xs[i].K);
            for (int i = 0; i < eng._lamps.Count; i++)
                IslandUnion(islandParent, eng._lamps[i].A, eng._lamps[i].B);
            for (int i = 0; i < eng._fuses.Count; i++)
                IslandUnion(islandParent, eng._fuses[i].A, eng._fuses[i].B);
            for (int i = 0; i < eng._xfs.Count; i++)
            {
                IslandUnion(islandParent, eng._xfs[i].A1, eng._xfs[i].B1);
                IslandUnion(islandParent, eng._xfs[i].A2, eng._xfs[i].B2);
            }
            // R82.11.9 (local): the island graph never saw the DC
            // conductance paths inside active regulator parts, so
            // their driven pins became floating islands whose datum
            // was the pin itself (Row -1) — AddRhs into that pin was
            // dropped and the part could not drive its load:
            //   class 10 (UC3843): GATE driver Norton r.Out <-> r.Gnd
            //   class  7 (TL431):  cathode Norton   r.In  <-> r.Out (A)
            // Only union the pins joined by an actual stamp inside
            // the same galvanic domain; isolated classes stay split.
            for (int i = 0; i < eng._regs.Count; i++)
            {
                ElReg r = eng._regs[i];
                if (r.Comp == null) continue;
                if (r.Comp.RegTopologyClass == 10
                    && r.Out >= 0 && r.Gnd >= 0)
                    IslandUnion(islandParent, r.Out, r.Gnd);
                else if (r.Comp.RegTopologyClass == 7
                    && r.In >= 0 && r.Out >= 0)
                    IslandUnion(islandParent, r.In, r.Out);
                // Local RG-S fix: the UC3843's COMP pin carries the
                // part's own internal pull-up (StampCtrlReg stamps
                // 1e-4 S CompPin<->Gnd + the soft-start Norton). The
                // island graph never saw that path, so on the isolated
                // board the COMP net (COMP pin + opto collector, no
                // copper to ground) became its own island whose datum
                // was the COMP pin itself (Row -1): compMode stayed
                // false, the FB-based PI ran with the FB pin grounded
                // (err = 2.5*softF -> integrator railed to 48 % duty)
                // and the TL431+opto loop had no authority at all
                // (RG-S overshot to 16-30 V and the COMP node floated).
                // We do NOT union CompPin<->Gnd directly here: the
                // opto union below joins collector<->emitter, and in
                // RG-S the collector rides the COMP label net while
                // the emitter rides GND, so the phototransistor path
                // grounds COMP and gives it a row. In RG-R (where
                // COMP is left unwired, FB is the real sense) a direct
                // CompPin<->Gnd union would wrongly drag the unwired
                // COMP pin onto GND, giving it a row and flipping
                // compMode on -- killing the FB/PI loop (duty pinned
                // to the internal pull-up, MOSFET never turns on).
            }
            for (int i = 0; i < eng._optos.Count; i++)
            {
                ElOpto o = eng._optos[i];
                // The LED input is a DC junction too; without A-K the
                // input pins can become independent datum islands and
                // their RHS drive is discarded by RowOf == -1.
                if (o.A >= 0 && o.K >= 0)
                    IslandUnion(islandParent, o.A, o.K);
                if (o.C >= 0 && o.E >= 0)
                    IslandUnion(islandParent, o.C, o.E);
            }
            for (int i = 0; i < eng._ops.Count; i++)
            {
                IslandUnion(islandParent, eng._ops[i].Ip, eng._ops[i].In);
                IslandUnion(islandParent, eng._ops[i].Out, eng._ops[i].Vp);
                IslandUnion(islandParent, eng._ops[i].Vp, eng._ops[i].Vn);
            }

            // The datum of each island, among its USED vertices: a
            // Ground symbol wins over the first-seen node.
            var isGroundVertex = new bool[eng._vertices.Count];
            for (int g = 0; g < gndVertices.Count; g++)
                isGroundVertex[gndVertices[g]] = true;
            var datumOf = new Dictionary<int, int>();
            var islandHasGround = new HashSet<int>();
            for (int v = 0; v < eng._vertices.Count; v++)
            {
                if (!eng._vertices[v].Used) continue;
                int root = IslandFind(islandParent, v);
                int current;
                if (!datumOf.TryGetValue(root, out current))
                    datumOf[root] = v;
                else if (isGroundVertex[v] && !isGroundVertex[current])
                    datumOf[root] = v;
                if (isGroundVertex[v]) islandHasGround.Add(root);
            }
            // Round-67: two DIFFERENTLY named grounds wired onto one
            // copper island are shorted by the wiring — the names
            // promise isolation the copper does not keep. Say it.
            {
                var namesOfRoot = new Dictionary<int, List<string>>();
                for (int g = 0; g < gndVertices.Count; g++)
                {
                    int root = IslandFind(islandParent, gndVertices[g]);
                    List<string> list;
                    if (!namesOfRoot.TryGetValue(root, out list))
                    {
                        list = new List<string>();
                        namesOfRoot[root] = list;
                    }
                    bool dup = false;
                    for (int k = 0; k < list.Count; k++)
                        if (string.Equals(list[k], gndNames[g],
                            StringComparison.OrdinalIgnoreCase))
                            dup = true;
                    if (!dup) list.Add(gndNames[g]);
                }
                foreach (KeyValuePair<int, List<string>> pair in namesOfRoot)
                {
                    if (pair.Value.Count > 1)
                    {
                        eng.Warnings.Add("grounds "
                            + string.Join(", ", pair.Value.ToArray())
                            + " are wired together on one island — "
                            + "the copper shorts them; rename one "
                            + "ground or break the wire path");
                    }
                }
            }

            // An unused pin (an unsupported part, a broken wire's end)
            // gets no row — an all-zero row would be a singular
            // matrix, and it is honestly not simulated anyway. Each
            // island's datum also reads Row -1: it IS that island's
            // 0 V, and Volts() returns exactly 0 for it.
            for (int v = 0; v < eng._vertices.Count; v++)
            {
                if (!eng._vertices[v].Used)
                {
                    eng._vertices[v].Row = -1;
                    continue;
                }
                int root = IslandFind(islandParent, v);
                int datum;
                if (datumOf.TryGetValue(root, out datum) && datum == v)
                {
                    eng._vertices[v].Row = -1;
                    continue;
                }
                eng._vertices[v].Row = eng._rows++;
            }
            if (gndVertices.Count > 0)
            {
                foreach (KeyValuePair<int, int> pair in datumOf)
                {
                    if (islandHasGround.Contains(pair.Key)) continue;
                    Vertex reference = eng._vertices[pair.Value];
                    eng.Warnings.Add("island '" + reference.Key
                        + "' reaches no Ground symbol — '"
                        + (reference.DisplayName ?? reference.Key)
                        + "' is its local 0 V reference");
                }
            }
            eng._branches = eng._vs.Count;

            // -- 5. name arrays for waveform consumers.
            var names = new string[eng._vertices.Count];
            for (int v = 0; v < eng._vertices.Count; v++)
                names[v] = eng._vertices[v].DisplayName ?? eng._vertices[v].Key;
            eng.VertexNames = names;
            var ids = new string[eng._wires.Count];
            for (int w = 0; w < eng._wires.Count; w++)
                ids[w] = eng._wires[w].WireId;
            eng.WireIds = ids;

            // -- 6. the deck is the reference: consume it.
            if (deck != null && deck.ElementLines != null)
            {
                for (int i = 0; i < deck.ElementLines.Count; i++)
                {
                    string line = deck.ElementLines[i];
                    if (string.IsNullOrEmpty(line)) continue;
                    char t0 = line[0];
                    if (t0 == '*' || t0 == '.') continue;
                    if (t0 != 'R' && t0 != 'C' && t0 != 'L'
                        && t0 != 'V' && t0 != 'I') continue;
                    List<string> tokens = Tokenize(line);
                    if (tokens.Count < 4) continue;
                    string compId = tokens[0];
                    string deckValue = ExtractDeckValue(tokens);
                    // Round-26: an ideal AMMETER's deck line arrives
                    // as "RAM1 …" (the R template's letter) while its
                    // engine vertices are AM1.x — consume the
                    // template letter stripped off instead of
                    // spamming "deck line 'RAM1' has no engine
                    // element" three times after Stop (his run).
                    string engineId = compId;
                    if (!eng.HasComponent(engineId) && compId.Length > 1
                        && eng.HasComponent(compId.Substring(1)))
                        engineId = compId.Substring(1);
                    if (!eng.HasComponent(engineId))
                        eng.Warnings.Add("deck line '" + compId
                            + "' has no engine element");
                    else if (!eng.ValueMatches(engineId, deckValue))
                        eng.Warnings.Add(compId + ": engine value differs from the deck ('"
                            + deckValue + "')");
                }
                if (!string.IsNullOrEmpty(deck.TemperatureDirective))
                {
                    double deckTemp = ParseDeckTemp(deck.TemperatureDirective);
                    if (!double.IsNaN(deckTemp)
                        && Math.Abs(deckTemp - eng.AmbientTemperatureC) > 1e-9)
                        eng.Warnings.Add("deck .temp "
                            + deckTemp.ToString(CultureInfo.InvariantCulture)
                            + " differs from the document ambient "
                            + eng.AmbientTemperatureC.ToString(CultureInfo.InvariantCulture));
                }
            }

            eng.Reset();
            return eng;
        }

        // ------------------------------------------------------ build helpers

        private int VertexFor(GridPoint cell, string pinName)
        {
            string key = CellKey(cell);
            int vi;
            if (!_vertexByKey.TryGetValue(key, out vi))
            {
                vi = _vertices.Count;
                _vertices.Add(new Vertex { Key = key, DisplayName = pinName });
                _vertexByKey[key] = vi;
            }
            else if (pinName != null && _vertices[vi].DisplayName == null)
            {
                _vertices[vi].DisplayName = pinName;
            }
            if (pinName != null && !_vertexByPin.ContainsKey(pinName))
                _vertexByPin[pinName] = vi;
            return vi;
        }

        private static string CellKey(GridPoint c)
        {
            return c.X.ToString(CultureInfo.InvariantCulture) + ","
                + c.Y.ToString(CultureInfo.InvariantCulture);
        }

        /// <summary>Island (galvanic component) union-find — one root
        /// per connected domain, so EVERY island gets its own 0 V
        /// reference instead of all grounds merging into one.</summary>
        private static int IslandFind(int[] parent, int v)
        {
            while (parent[v] != v)
            {
                parent[v] = parent[parent[v]];
                v = parent[v];
            }
            return v;
        }

        private static void IslandUnion(int[] parent, int a, int b)
        {
            int ra = IslandFind(parent, a);
            int rb = IslandFind(parent, b);
            if (ra != rb) parent[rb] = ra;
        }

        /// <summary>Split the wire's path at every vertex cell lying on
        /// it; each piece becomes a resistive sub-edge with its real
        /// length. A tap in the middle is a real junction: the copper
        /// on both sides keeps its own length and resistance.</summary>
        private void SplitWire(List<GridPoint> path, WireEdge edge)
        {
            // Position of each vertex cell along the path (cell units).
            var attach = new List<KeyValuePair<double, int>>(); // pos -> vertex
            double cum = 0.0;
            for (int s = 0; s + 1 < path.Count; s++)
            {
                GridPoint a = path[s];
                GridPoint b = path[s + 1];
                double segLen = Math.Sqrt(
                    (double)(b.X - a.X) * (b.X - a.X)
                    + (double)(b.Y - a.Y) * (b.Y - a.Y));
                for (int v = 0; v < _vertices.Count; v++)
                {
                    GridPoint cell = KeyToCell(_vertices[v].Key);
                    if (!OnSegment(cell, a, b)) continue;
                    double at = cum + Math.Sqrt(
                        (double)(cell.X - a.X) * (cell.X - a.X)
                        + (double)(cell.Y - a.Y) * (cell.Y - a.Y));
                    attach.Add(new KeyValuePair<double, int>(at, v));
                }
                cum += segLen;
            }
            if (attach.Count < 2) return;
            attach.Sort(delegate(KeyValuePair<double, int> p,
                KeyValuePair<double, int> q)
            {
                return p.Key.CompareTo(q.Key);
            });

            // R83: the copper-length override — the properties field
            // is AUTHORITATIVE: the sub-edges scale so the wire's
            // total electrical length IS the typed length (R, Lw, Cw
            // and the thermal burn model all follow it); the routed
            // geometry stays the fallback when the field is cleared.
            double spanLen = attach[attach.Count - 1].Key
                - attach[0].Key;
            double lenScale = 1.0;
            if (edge.SheetWire != null
                && edge.SheetWire.LengthMmOverride > 0.0
                && spanLen > 1e-9)
            {
                lenScale = edge.SheetWire.LengthMmOverride / spanLen;
                if (lenScale < 1e-6) lenScale = 1e-6;
            }

            // Consecutive attachment points define the sub-paths.
            for (int i = 0; i + 1 < attach.Count; i++)
            {
                double p0 = attach[i].Key;
                double p1 = attach[i + 1].Key;
                if (p1 - p0 < 1e-9) continue;
                List<GridPoint> cells = CellsBetween(path, p0, p1);
                if (cells == null || cells.Count < 2) continue;
                double lenMm = PowerLabWirePhysics.LengthMm(cells);
                if (lenMm <= 0.0) continue;
                lenMm *= lenScale;
                edge.Subs.Add(new WireSub
                {
                    A = attach[i].Value,
                    B = attach[i + 1].Value,
                    LengthMm = lenMm,
                    LwH = PowerLabWirePhysics.InductanceHPerMm * lenMm,
                    CwF = PowerLabWirePhysics.CapacitanceFPerMm * lenMm
                });
                _vertices[attach[i].Value].Used = true;
                _vertices[attach[i + 1].Value].Used = true;
            }
        }

        /// <summary>The path cells strictly between two path positions
        /// (positions land on vertices or mid-segment taps).</summary>
        private static List<GridPoint> CellsBetween(List<GridPoint> path,
            double p0, double p1)
        {
            var cells = new List<GridPoint>();
            double cum = 0.0;
            bool started = false;
            for (int s = 0; s + 1 < path.Count; s++)
            {
                GridPoint a = path[s];
                GridPoint b = path[s + 1];
                double segLen = Math.Sqrt(
                    (double)(b.X - a.X) * (b.X - a.X)
                    + (double)(b.Y - a.Y) * (b.Y - a.Y));
                double segEnd = cum + segLen;
                if (!started)
                {
                    // p0 lands in [cum, segEnd] — start the slice here
                    // (on the vertex, or mid-segment at a tap cell).
                    if (p0 >= cum - 1e-9 && p0 <= segEnd + 1e-9)
                    {
                        cells.Add(p0 >= segEnd - 1e-9
                            ? b : CellAt(a, b, p0 - cum));
                        started = true;
                        if (p1 <= segEnd + 1e-9)
                        {
                            cells.Add(p1 >= segEnd - 1e-9
                                ? b : CellAt(a, b, p1 - cum));
                            break;
                        }
                    }
                }
                else if (p1 <= segEnd + 1e-9)
                {
                    cells.Add(p1 >= segEnd - 1e-9
                        ? b : CellAt(a, b, p1 - cum));
                    break;
                }
                else
                {
                    cells.Add(b);
                }
                cum = segEnd;
            }
            // De-duplicate consecutive repeats (a tap cell can equal a
            // path vertex).
            for (int i = cells.Count - 1; i > 0; i--)
            {
                if (cells[i].X == cells[i - 1].X
                    && cells[i].Y == cells[i - 1].Y)
                    cells.RemoveAt(i);
            }
            return cells;
        }

        private static GridPoint CellAt(GridPoint a, GridPoint b,
            double distFromA)
        {
            double len = Math.Sqrt(
                (double)(b.X - a.X) * (b.X - a.X)
                + (double)(b.Y - a.Y) * (b.Y - a.Y));
            if (len < 1e-12) return a;
            double t = distFromA / len;
            if (t < 0) t = 0;
            if (t > 1) t = 1;
            return PowerLabGeometry.Snap(a.X + (b.X - a.X) * t,
                a.Y + (b.Y - a.Y) * t);
        }

        private static bool OnSegment(GridPoint p, GridPoint a, GridPoint b)
        {
            return PowerLabGeometry.PointOnSegment(p.X, p.Y,
                a.X, a.Y, b.X, b.Y, 1e-9);
        }

        private static GridPoint KeyToCell(string key)
        {
            string[] parts = key.Split(',');
            return new GridPoint(
                int.Parse(parts[0], CultureInfo.InvariantCulture),
                int.Parse(parts[1], CultureInfo.InvariantCulture));
        }

        // ------------------------------------------------------ deck parsing

        /// <summary>SPICE value with suffixes: 1k, 4.7u, 10meg, 2.2n…
        /// NaN when the text is not a number.</summary>
        public static double ParseSpiceValue(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return double.NaN;
            string s = text.Trim();
            // Round-25: HUMAN unit spellings must parse — µ/μ (micro
            // sign / Greek mu), a trailing F after a scale suffix
            // ("10uF", "100nF"), Ω/ohm. Each of these used to fall
            // through to NaN and the caller silently kept 0: a 0 F
            // capacitor is an OPEN — zero current, zero heat, voltage
            // just follows the source (the live-run complaint).
            if (s.IndexOf('\u00b5') >= 0 || s.IndexOf('\u03bc') >= 0)
                s = s.Replace('\u00b5', 'u').Replace('\u03bc', 'u');
            if (s.EndsWith("\u03a9", StringComparison.Ordinal))
                s = s.Substring(0, s.Length - 1);
            else if (s.EndsWith("ohm", StringComparison.OrdinalIgnoreCase))
                s = s.Substring(0, s.Length - 3);
            // Round-40: a trailing H/h is the HENRY marker ("10mH",
            // "1H", "250uH", "1nH") — without this the value fell
            // through to TryParse -> NaN -> the L stamp silently
            // used 0 H: an inductor SHORT (output = input, 1uH vs
            // 1nH identical, models irrelevant — the owner's
            // «خانواده سلفا کاملا مشکل دارن»). Strip it like Ω/F.
            if (s.Length >= 1
                && (s[s.Length - 1] == 'H' || s[s.Length - 1] == 'h'))
                s = s.Substring(0, s.Length - 1);
            if (s.Length >= 2)
            {
                char tail = s[s.Length - 1];
                char prev = s[s.Length - 2];
                if ((tail == 'F' || tail == 'f')
                    && "uUnNpPmMkKgGtT".IndexOf(prev) >= 0)
                {
                    s = s.Substring(0, s.Length - 1);
                }
            }
            if (s.Length == 0) return double.NaN;   // "Ω" alone, etc.
            double mult = 1.0;
            string lower = s.ToLowerInvariant();
            if (lower.EndsWith("meg", StringComparison.Ordinal))
            {
                mult = 1e6;
                s = s.Substring(0, s.Length - 3);
            }
            else
            {
                char last = s[s.Length - 1];
                switch (last)
                {
                    case 't': case 'T': mult = 1e12; break;
                    case 'g': case 'G': mult = 1e9; break;
                    case 'k': case 'K': mult = 1e3; break;
                    case 'm': case 'M': mult = 1e-3; break;
                    case 'u': case 'U': mult = 1e-6; break;
                    case 'n': case 'N': mult = 1e-9; break;
                    case 'p': case 'P': mult = 1e-12; break;
                    case 'f': case 'F': mult = 1e-15; break;
                    default: break;
                }
                if (mult != 1.0) s = s.Substring(0, s.Length - 1);
            }
            double value;
            if (!double.TryParse(s, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value))
                return double.NaN;
            return value * mult;
        }

        /// <summary>The kinds a source Value may name (round-15) —
        /// the gate deck-matching and the netlist's DC-strip use,
        /// so a new kind only has to be added HERE and in
        /// ParseWaveValue.</summary>
        private static readonly string[] SourceWaveKinds = {
            "SINE", "SQUARE", "TRIANGLE", "SAWTOOTH", "BURST",
            "POISSON", "WHITE", "SPIKES" };

        private static bool LooksLikeWaveformValue(string value)
        {
            if (string.IsNullOrWhiteSpace(value)) return false;
            string s = value.Trim();
            if (s.IndexOf('(') >= 0) return true;
            for (int i = 0; i < SourceWaveKinds.Length; i++)
                if (s.StartsWith(SourceWaveKinds[i],
                    StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }

        /// <summary>Round-15: the ONE parser for every source Value
        /// kind — SINE(offset amp freq), SQUARE(o a f [duty]),
        /// TRIANGLE(o a f), SAWTOOTH(o a f), BURST(o a f duty n
        /// gap), POISSON(o a rate width), WHITE(rms fc),
        /// SPIKES(amp rate decay), plus plain DC. Voltage and
        /// current sources share it, so the grammars cannot drift
        /// apart (the one-math contract applied to syntax). Each
        /// kind's arg list is documented in docs/power-lab-sources.md.</summary>
        private static void ParseWaveValue(string value,
            out int wave, out double dc, out double offset,
            out double amp, out double freq, WaveGen g)
        {
            wave = 0;
            dc = 0.0;
            offset = 0.0;
            amp = 1.0;
            freq = 50.0;
            string v = value.Trim();
            int open = v.IndexOf('(');
            int close = v.LastIndexOf(')');
            if (open >= 0 && close > open)
            {
                string kind = v.Substring(0, open).Trim();
                string inner = v.Substring(open + 1, close - open - 1);
                string[] parts = inner.Split(new char[] { ' ', '\t' },
                    StringSplitOptions.RemoveEmptyEntries);
                double a0 = parts.Length > 0 ? ParseNumberOrZero(parts[0]) : 0.0;
                double a1 = parts.Length > 1 ? ParseNumberOrZero(parts[1]) : 0.0;
                double a2 = parts.Length > 2 ? ParseNumberOrZero(parts[2]) : 0.0;
                double a3 = parts.Length > 3 ? ParseNumberOrZero(parts[3]) : 0.0;
                double a4 = parts.Length > 4 ? ParseNumberOrZero(parts[4]) : 0.0;
                double a5 = parts.Length > 5 ? ParseNumberOrZero(parts[5]) : 0.0;
                if (kind.Equals("SINE", StringComparison.OrdinalIgnoreCase))
                {
                    wave = 1;
                    offset = a0;
                    amp = parts.Length > 1 ? a1 : 1.0;
                    freq = parts.Length > 2 ? a2 : 50.0;
                    return;
                }
                if (kind.Equals("SQUARE", StringComparison.OrdinalIgnoreCase))
                {
                    wave = 2;
                    offset = a0;
                    amp = parts.Length > 1 ? a1 : 1.0;
                    freq = parts.Length > 2 ? a2 : 50.0;
                    g.DutyPct = parts.Length > 3 ? a3 : 50.0;
                    return;
                }
                if (kind.Equals("TRIANGLE", StringComparison.OrdinalIgnoreCase))
                {
                    wave = 3;
                    offset = a0;
                    amp = parts.Length > 1 ? a1 : 1.0;
                    freq = parts.Length > 2 ? a2 : 50.0;
                    return;
                }
                if (kind.Equals("SAWTOOTH", StringComparison.OrdinalIgnoreCase))
                {
                    wave = 4;
                    offset = a0;
                    amp = parts.Length > 1 ? a1 : 1.0;
                    freq = parts.Length > 2 ? a2 : 50.0;
                    return;
                }
                if (kind.Equals("BURST", StringComparison.OrdinalIgnoreCase))
                {
                    wave = 5;
                    offset = a0;
                    amp = parts.Length > 1 ? a1 : 1.0;
                    freq = parts.Length > 2 && a2 > 0.0 ? a2 : 50.0;
                    g.DutyPct = parts.Length > 3 ? a3 : 50.0;
                    g.BurstN = parts.Length > 4 && a4 > 0.0 ? a4 : 4.0;
                    g.BurstGapS = parts.Length > 5 ? a5 : 1.0 / freq;
                    return;
                }
                if (kind.Equals("POISSON", StringComparison.OrdinalIgnoreCase))
                {
                    wave = 6;
                    offset = a0;
                    amp = parts.Length > 1 ? a1 : 1.0;
                    freq = parts.Length > 2 && a2 > 0.0 ? a2 : 100.0;
                    g.WidthS = parts.Length > 3 && a3 > 0.0 ? a3 : 1e-4;
                    return;
                }
                if (kind.Equals("WHITE", StringComparison.OrdinalIgnoreCase))
                {
                    // WHITE(rms fc): no offset — the Value box is
                    // the terminal RMS, the freq box the corner.
                    wave = 7;
                    offset = 0.0;
                    amp = parts.Length > 0 && a0 > 0.0 ? a0 : 0.01;
                    freq = 50.0;
                    g.FcHz = parts.Length > 1 && a1 > 0.0 ? a1 : 1000.0;
                    return;
                }
                if (kind.Equals("SPIKES", StringComparison.OrdinalIgnoreCase))
                {
                    // SPIKES(amp rate decay): Poisson arrivals,
                    // exponential tails — the EMI-burst generator.
                    wave = 8;
                    offset = 0.0;
                    amp = parts.Length > 0 ? a0 : 1.0;
                    freq = 50.0;
                    g.SpikeRateHz = parts.Length > 1 && a1 > 0.0 ? a1 : 100.0;
                    g.SpikeDecayS = parts.Length > 2 && a2 > 0.0 ? a2 : 1e-4;
                    return;
                }
                // Unknown group — fall through to the numeric path
                // (the parenthesised text parses as 0, like the old
                // parser did for anything that was not SINE).
            }
            if (v.StartsWith("DC", StringComparison.OrdinalIgnoreCase))
                v = v.Substring(2).Trim();
            wave = 0;
            dc = ParseNumberOrZero(v);
        }

        private static void ParseSourceValue(string value, ElV el)
        {
            int wave;
            double dc, off, amp, freq;
            ParseWaveValue(value, out wave, out dc, out off, out amp,
                out freq, el.G);
            el.Wave = wave;
            el.Sine = wave != 0;
            if (wave == 0)
            {
                el.Dc = dc;
                return;
            }
            el.Dc = 0.0;
            el.Offset = off;
            el.Amp = amp;
            el.FreqHz = freq;
        }

        /// <summary>UI-side source Value introspection (round-15):
        /// the SAME ParseWaveValue the engine runs, surfaced as a
        /// plain DTO so the Properties panel can fill its boxes
        /// from any Value string — one parser, no drift.</summary>
        public sealed class SourceValueInfo
        {
            public int Wave;               // 0 DC … 8 spikes
            public double Dc, Offset, Amp, FreqHz;
            public double DutyPct = 50.0;
            public double BurstN, BurstGapS, WidthS;
            public double FcHz, SpikeRateHz, SpikeDecayS;
        }

        public static SourceValueInfo ParseSourceInfo(string value)
        {
            var g = new WaveGen();
            int wave;
            double dc, off, amp, freq;
            ParseWaveValue(value, out wave, out dc, out off, out amp,
                out freq, g);
            return new SourceValueInfo
            {
                Wave = wave,
                Dc = dc,
                Offset = off,
                Amp = amp,
                FreqHz = freq,
                DutyPct = g.DutyPct,
                BurstN = g.BurstN,
                BurstGapS = g.BurstGapS,
                WidthS = g.WidthS,
                FcHz = g.FcHz,
                SpikeRateHz = g.SpikeRateHz,
                SpikeDecayS = g.SpikeDecayS
            };
        }

        /// <summary>Current sources parse through the SAME
        /// ParseWaveValue as voltage sources (round-15: every kind,
        /// not just SINE) — only the DC landing spot differs (the
        /// amp, where a current source's value has always lived).</summary>
        private static void ParseSourceValue(string value, ElI el)
        {
            int wave;
            double dc, off, amp, freq;
            ParseWaveValue(value, out wave, out dc, out off, out amp,
                out freq, el.G);
            el.Wave = wave;
            el.Sine = wave != 0;
            if (wave == 0)
            {
                el.Amp = dc;
                return;
            }
            el.Offset = off;
            el.Amp = amp;
            el.FreqHz = freq;
        }

        private static double ParseNumberOrZero(string s)
        {
            double d = ParseSpiceValue(s);
            return double.IsNaN(d) ? 0.0 : d;
        }

        /// <summary>Whitespace tokenizer that keeps SPICE's parenthesised
        /// groups ("SINE(0 5 1k)") as ONE token.</summary>
        private static List<string> Tokenize(string line)
        {
            var tokens = new List<string>();
            var buf = new System.Text.StringBuilder();
            int depth = 0;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (ch == '(') depth++;
                if (ch == ')') depth = Math.Max(0, depth - 1);
                if ((ch == ' ' || ch == '\t') && depth == 0)
                {
                    if (buf.Length > 0) { tokens.Add(buf.ToString()); buf.Clear(); }
                    continue;
                }
                buf.Append(ch);
            }
            if (buf.Length > 0) tokens.Add(buf.ToString());
            return tokens;
        }

        private static string ExtractDeckValue(List<string> tokens)
        {
            // R/C/L: last token. V/I: token after "DC", else the
            // SINE(...) group, else the last token.
            for (int i = 2; i < tokens.Count; i++)
            {
                if (tokens[i].Equals("DC", StringComparison.OrdinalIgnoreCase)
                    && i + 1 < tokens.Count)
                    return tokens[i + 1];
            }
            for (int i = 2; i < tokens.Count; i++)
            {
                // Round-15: every waveform kind (SINE…SPIKES) is
                // its own value token, not just SINE.
                if (LooksLikeWaveformValue(tokens[i]))
                    return tokens[i];
            }
            return tokens[tokens.Count - 1];
        }

        private static double ParseDeckTemp(string directive)
        {
            List<string> tokens = Tokenize(directive);
            for (int i = 0; i + 1 < tokens.Count; i++)
            {
                if (tokens[i] == ".temp")
                    return ParseNumberOrZero(tokens[i + 1]);
            }
            return double.NaN;
        }

        private bool HasComponent(string compId)
        {
            for (int v = 0; v < _vertices.Count; v++)
            {
                string n = _vertices[v].DisplayName;
                if (n != null && n.StartsWith(compId + ".",
                        StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        private bool ValueMatches(string compId, string deckValue)
        {
            // A waveform deck value compares as a source, not a
            // number (round-14 SINE-only; round-15: every kind —
            // the KIND and all its args must match, so a deck that
            // says SQUARE(…) cannot satisfy an engine on SINE(…)).
            if (LooksLikeWaveformValue(deckValue))
            {
                for (int i = 0; i < _vs.Count; i++)
                {
                    if (!PinOwned(_vs[i].A, compId)) continue;
                    var deckSource = new ElV();
                    ParseSourceValue(deckValue, deckSource);
                    ElV eng = _vs[i];
                    if (deckSource.Sine != eng.Sine) return false;
                    if (!eng.Sine) return Near(deckSource.Dc, eng.Dc);
                    return WaveArgsMatch(deckSource, eng);
                }
                for (int i = 0; i < _is.Count; i++)
                {
                    if (!PinOwned(_is[i].A, compId)) continue;
                    var deckSource = new ElI();
                    ParseSourceValue(deckValue, deckSource);
                    ElI eng = _is[i];
                    if (deckSource.Sine != eng.Sine) return false;
                    if (!eng.Sine) return Near(deckSource.Amp, eng.Amp);
                    return WaveArgsMatch(deckSource, eng);
                }
                return false;
            }
            double deck = ParseSpiceValue(deckValue);
            if (double.IsNaN(deck)) return false;
            double engine = double.NaN;
            for (int i = 0; i < _rs.Count; i++)
                if (PinOwned(_rs[i].A, compId)) { engine = _rs[i].Ohm; break; }
            if (double.IsNaN(engine))
                for (int i = 0; i < _cs.Count; i++)
                    if (PinOwned(_cs[i].A, compId)) { engine = _cs[i].Farad; break; }
            if (double.IsNaN(engine))
                for (int i = 0; i < _ls.Count; i++)
                    if (PinOwned(_ls[i].A, compId)) { engine = _ls[i].Henry; break; }
            if (double.IsNaN(engine))
                for (int i = 0; i < _vs.Count; i++)
                    if (PinOwned(_vs[i].A, compId))
                    {
                        engine = _vs[i].Sine
                            ? _vs[i].Amp : _vs[i].Dc;
                        break;
                    }
            if (double.IsNaN(engine))
                for (int i = 0; i < _is.Count; i++)
                    if (PinOwned(_is[i].A, compId)) { engine = _is[i].Amp; break; }
            if (double.IsNaN(engine)) return false;
            // A waveform deck value compares as a source, not a
            // number (the numeric path can still land here when the
            // engine side is AC — round-15: kind + args).
            for (int i = 0; i < _vs.Count; i++)
            {
                if (!PinOwned(_vs[i].A, compId)) continue;
                var deckSource = new ElV();
                ParseSourceValue(deckValue, deckSource);
                ElV eng = _vs[i];
                if (deckSource.Sine != eng.Sine) return false;
                if (eng.Sine) return WaveArgsMatch(deckSource, eng);
                return Near(deckSource.Dc, eng.Dc);
            }
            return Math.Abs(engine - deck)
                <= 1e-12 * Math.Max(1.0, Math.Abs(deck));
        }

        private static bool Near(double a, double b)
        {
            return Math.Abs(a - b)
                <= 1e-9 * Math.Max(1.0, Math.Abs(b));
        }

        /// <summary>Deck-vs-engine source equality (round-15): the
        /// waveform KIND and every argument must match — duty,
        /// burst geometry, poisson width, noise corner, spike
        /// rate/decay all count. Defaults are shared by both
        /// parsers, so omitted args compare equal.</summary>
        private static bool WaveArgsMatch(ElV d, ElV e)
        {
            return d.Wave == e.Wave
                && Near(d.Offset, e.Offset)
                && Near(d.Amp, e.Amp)
                && Near(d.FreqHz, e.FreqHz)
                && Near(d.G.DutyPct, e.G.DutyPct)
                && Near(d.G.BurstN, e.G.BurstN)
                && Near(d.G.BurstGapS, e.G.BurstGapS)
                && Near(d.G.WidthS, e.G.WidthS)
                && Near(d.G.FcHz, e.G.FcHz)
                && Near(d.G.SpikeRateHz, e.G.SpikeRateHz)
                && Near(d.G.SpikeDecayS, e.G.SpikeDecayS);
        }

        private static bool WaveArgsMatch(ElI d, ElI e)
        {
            return d.Wave == e.Wave
                && Near(d.Offset, e.Offset)
                && Near(d.Amp, e.Amp)
                && Near(d.FreqHz, e.FreqHz)
                && Near(d.G.DutyPct, e.G.DutyPct)
                && Near(d.G.BurstN, e.G.BurstN)
                && Near(d.G.BurstGapS, e.G.BurstGapS)
                && Near(d.G.WidthS, e.G.WidthS)
                && Near(d.G.FcHz, e.G.FcHz)
                && Near(d.G.SpikeRateHz, e.G.SpikeRateHz)
                && Near(d.G.SpikeDecayS, e.G.SpikeDecayS);
        }

        private bool PinOwned(int vertex, string compId)
        {
            if (vertex < 0 || vertex >= _vertices.Count) return false;
            string n = _vertices[vertex].DisplayName;
            return n != null
                && n.StartsWith(compId + ".", StringComparison.Ordinal);
        }

        // ------------------------------------------------------ control

        /// <summary>Refresh the resistance of ordinary R-template
        /// elements after a sheet edit.  Reset is used by the Physics
        /// fixtures as a fresh run, and a fresh run must solve the
        /// current Value text rather than a stale construction-time
        /// resistance.  Device-owned elements (diodes, MOVs, switches,
        /// relays including their coil, fuses, lamps, potentiometers
        /// and variable channels) keep their own laws.</summary>
        private void RefreshResistorValues()
        {
            for (int i = 0; i < _rs.Count; i++)
            {
                ElR er = _rs[i];
                SchematicComponent c = er.Comp;
                if (c == null || c.IsDiode || c.IsVaristor || c.IsSwitch
                    || c.IsRelay || c.IsFuse || c.IsLamp || c.IsPot3
                    || c.ResVariable || er.RelayContact
                    || er.PotSplit != 0) continue;
                LibraryPart part = PowerLabLibrary.Find(c.PartId);
                if (part == null || string.IsNullOrEmpty(part.SpiceTemplate)
                    || part.SpiceTemplate[0] != 'R') continue;
                string value = c.Value;
                if (string.IsNullOrWhiteSpace(value))
                    value = part.DefaultValue;
                double ohm = ParseSpiceValue(value);
                if (!double.IsNaN(ohm) && ohm > 0.0)
                    er.Ohm = ohm;
            }
        }

        /// <summary>Rewind to t = 0: zero electrical histories, wires
        /// back to virgin stress, waveform history cleared.</summary>
        public void Reset()
        {
            RefreshResistorValues();
            _skipSticky = false;
            _skipJumpedLastStep = false;
            _skipMiss = 0;
            _skipStickySpan = 0.0;
            _skipStickyFreq = 0.0;
            TimeSeconds = 0;
            SolveCount = 0;
            LastStepH = 0.0;
            LastStepSubsteps = 0;
            LastStepDone = 0;
            LastStepSkippedPeriods = 0;
            LastStepCycleSkipArmed = false;
            LastSkipSpanSeconds = 0.0;
            LastStepMarchMs = 0.0;
            LastSkipDenyReason = 0;
            LastStepMs = 0.0;
            LastStepFactorSkips = 0;
            _replayMsAcc = 0.0;
            Faulted = false;
            FailureDetail = "";
            _lastX = null;
            // Round-24: a fresh run gets FRESH noise — unique per
            // Reset (a constant seed made every engine's noise stream
            // identical, so two runs compared bit-equal).
            _noiseState = NoiseSeed
                ^ (uint)(++_seedSerial * 2654435761u)
                ^ (uint)Environment.TickCount;
            if (_noiseState == 0u) _noiseState = 0xA5A5A5A5u;
            _noiseSnap = _noiseState;
            for (int i = 0; i < _cs.Count; i++)
            {
                _cs[i].Vprev = 0;
                _cs[i].Iprev = 0;
                _cs[i].PLast = 0;
                _cs[i].RthOhm = 0;
            }
            for (int i = 0; i < _ls.Count; i++)
            {
                _ls[i].Iprev = 0;
                _ls[i].RthOhm = 0;
            }
            for (int i = 0; i < _wires.Count; i++)
                for (int s = 0; s < _wires[i].Subs.Count; s++)
                {
                    _wires[i].Subs[s].IPrev = 0.0;
                    _wires[i].Subs[s].ITotalLast = 0.0;
                }
            // Round-30f: a fresh run starts with dark, cold junctions.
            for (int i = 0; i < _ds.Count; i++)
            {
                _ds[i].AvgW = 0;
                _ds[i].HoldS = 0;
                _ds[i].IfLast = 0;
                _ds[i].Vprev = 0;
                _ds[i].GLast = 0;
                _ds[i].VdLin = 0;
                _ds[i].GStamp = 0;
                _ds[i].IeqStamp = 0;
                _ds[i].LastVd = 0;
                _ds[i].LastIsat = 0;
                _ds[i].LastNv = 0;
                _ds[i].LastBv = 0;
                _ds[i].LastGleak = 0;
                _ds[i].LastI = 0;
                _ds[i].LastG = 0;
                _ds[i].LastRegion = 0;
                _ds[i].StampAtSolve = 0;
                if (_ds[i].Comp != null) _ds[i].Comp.DiodeLight = 0;
                if (_ds[i].Comp != null) _ds[i].Comp.DiodeLightSmooth = 0;
            }
            // Round-66: the new power families start cold and
            // unlatched (a stale latch must not conduct at t=0).
            for (int i = 0; i < _gs.Count; i++)
            {
                _gs[i].IcLast = 0;
                _gs[i].IdIeq = 0; _gs[i].IdGm = 0; _gs[i].IdGds = 0;
                _gs[i].DiIeq = 0; _gs[i].DiGd = 0;
                _gs[i].VgeLin = 0; _gs[i].VceLin = 0;
                _gs[i].VdLin = 0;
                _gs[i].VgePrev = 0; _gs[i].VcePrev = 0;
                _gs[i].QgcP = 0;
            }
            for (int i = 0; i < _ts.Count; i++)
            {
                _ts[i].On = false;
                _ts[i].Latched = false;
                _ts[i].StickOn = false;
                _ts[i].StampOn = false;
                _ts[i].Dir = 0;
                _ts[i].VakPrev = 0;
                _ts[i].ItLast = 0;
                _ts[i].GStamp = 0;
                _ts[i].IeqStamp = 0;
                _ts[i].AvgW = 0;
                _ts[i].HoldS = 0;
            }
            for (int i = 0; i < _rls.Count; i++)
            {
                _rls[i].On = false;
                _rls[i].BounceT = 0.0;
                _rls[i].ICoilLast = 0.0;
                if (_rls[i].NoEl != null) _rls[i].NoEl.RelayClosed = false;
                if (_rls[i].NcEl != null) _rls[i].NcEl.RelayClosed = true;
            }
            for (int i = 0; i < _xs.Count; i++)
            {
                _xs[i].On = false;
                _xs[i].StickOn = false;
                _xs[i].StampOn = false;
                _xs[i].Dir = 0;
                _xs[i].VakPrev = 0;
                _xs[i].ItLast = 0;
                _xs[i].GStamp = 0;
                _xs[i].IeqStamp = 0;
                _xs[i].AvgW = 0;
                _xs[i].HoldS = 0;
            }
            for (int i = 0; i < _lamps.Count; i++)
            {
                _lamps[i].ItLast = 0;
                _lamps[i].MeltS = 0;
                if (_lamps[i].Comp != null)
                {
                    _lamps[i].Comp.DiodeLight = 0;
                    _lamps[i].Comp.DiodeLightSmooth = 0;
                }
            }
            for (int i = 0; i < _fuses.Count; i++)
                _fuses[i].ItLast = 0.0;
            for (int i = 0; i < _xfs.Count; i++)
            {
                _xfs[i].Imp = 0.0;
                _xfs[i].I1Prev = 0.0; _xfs[i].I2Prev = 0.0;
                _xfs[i].I1Last = 0.0; _xfs[i].I2Last = 0.0;
                _xfs[i].VmLast = 0.0;
                _xfs[i].Vp1Prev = 0.0; _xfs[i].Vp2Prev = 0.0;
                _xfs[i].HoldS = 0.0;
            }
            for (int i = 0; i < _ops.Count; i++)
            {
                _ops[i].State = 0.0;
                _ops[i].StampHist = 0.0;
                _ops[i].StampG = 0.0;
                _ops[i].ItLast = 0.0;
                _ops[i].PLast = 0.0;
                _ops[i].Powered = false;
            }
            // A fresh engine must not inherit another run's Newton
            // points, charge companions or controller timers. Keep
            // topology (pins, Comp, SwL) and component fault flags;
            // reset only the transient state of each device family.
            for (int i = 0; i < _qs.Count; i++)
            {
                ElQ q = _qs[i];
                q.IcLast = 0.0;
                q.Nb0 = 0.0; q.Nc0 = 0.0;
                q.J00 = 0.0; q.J01 = 0.0; q.J10 = 0.0; q.J11 = 0.0;
                q.VbeLin = 0.0; q.VbcLin = 0.0;
                q.QjeP = 0.0; q.QjcP = 0.0; q.QfP = 0.0; q.QrP = 0.0;
                q.VbeTp = 0.0; q.VbcTp = 0.0;
            }
            for (int i = 0; i < _ms.Count; i++)
            {
                ElM m = _ms[i];
                m.IdLast = 0.0;
                m.IdIeq = 0.0; m.IdGm = 0.0; m.IdGds = 0.0;
                m.DiIeq = 0.0; m.DiGd = 0.0;
                m.VbdLin = 0.0; m.VgsPrev = 0.0;
                m.VgsLin = 0.0; m.VdsLin = 0.0;
                m.QgdP = 0.0; m.QbdP = 0.0;
            }
            for (int i = 0; i < _regs.Count; i++)
            {
                ElReg r = _regs[i];
                r.State = 0.0;
                r.StampG = 0.0; r.StampHist = 0.0; r.StampGin = 0.0;
                r.IinLast = 0.0; r.IoutLast = 0.0; r.IadjLast = 0.0;
                r.PLast = 0.0; r.Tripped = false;
                r.Phase = 0.0; r.Duty = 0.0; r.Integ = 0.0;
                r.FreqScale = 1.0; r.FsHiSide = true;
                r.FbPrevCyc = 0.0; r.FbTrend = 0.0; r.FbRising = false;
                r.IswPeak = 0.0; r.IswAvg = 0.0; r.IswLast = 0.0;
                r.SwOn = false; r.SwInit = false; r.SoftT = 0.0;
                r.TripH = 0.0; r.CycH = 0.0;
                r.FbHi = 0.0; r.FbLo = 1e9; r.ErrLast = 0.0; r.KiLast = 0.0;
                r.FbHiT = -1.0; r.FbLoT = -1.0; r.DutyLo = 0.0;
                r.BurstLo = 0; r.EdgesN = 0;
                r.IlMn = 1e9; r.IlMx = -1e9;
                r.WildN = 0; r.WildT = -1.0; r.WildVfb = 0.0;
                r.WildVsw = 0.0; r.WildIl = double.NaN;
                r.WildGin = 0.0; r.WildDuty = 0.0;
                r.WildLs = 0; r.WildHs = 0; r.WildMarch = 0; r.WildDelta = 0.0;
                r.OutMn = 1e9; r.OutMx = -1e9;
                r.WildVout = double.NaN; r.WildKcl = double.NaN;
                r.UvloOn = false; r.BurstOn = true;
                r.FaultT = 0.0; r.HiccupT = 0.0; r.BlankT = 0.0; r.VacPeak = 0.0;
                r.CycTrip = false; r.TripN = 0; r.CycN = 0; r.TripFrac = 0.0;
                r.LsI = 0.0; r.LsStamped = false; r.HsStamped = false;
                r.SwLChecked = false; r.SwLSign = 0;
            }
            for (int i = 0; i < _optos.Count; i++)
            {
                ElOpto o = _optos[i];
                o.StampGled = 0.0; o.StampHistLed = 0.0;
                o.StampGo = 0.0; o.StampHistO = 0.0;
                o.IledLast = 0.0; o.IcolLast = 0.0;
                o.State = 0.0; o.VdLin = 0.0; o.StampVd = 0.0;
            }
            // Round-27: burn state restarts clean — a stale average
            // or a stale flip record from the previous run must not
            // misjudge a fresh circuit's first sub-steps.
            for (int i = 0; i < _rs.Count; i++)
            {
                _rs[i].IPrev = 0;
                _rs[i].ThLawInit = false;
                // P0 instruments: a fresh run starts with empty
                // meter windows (no stale mean across runs).
                if (_rs[i].Comp != null)
                {
                    _rs[i].Comp.MeterAccSum = 0.0;
                    _rs[i].Comp.MeterAccSq = 0.0;
                    _rs[i].Comp.MeterAccT = 0.0;
                    _rs[i].Comp.MeterMean = 0.0;
                    _rs[i].Comp.MeterRms = 0.0;
                }
                _rs[i].AvgW = 0;
                _rs[i].HoldS = 0;
                _rs[i].LastDvSign = 0;
                _rs[i].LastFlipT = 0;
                _rs[i].Flipped = false;
            }
            // Round-15: a fresh run gets fresh generator state —
            // the white filter memory and the Poisson schedules
            // must not leak across runs (a stale next-arrival time
            // would silence the first spikes of the new run).
            for (int i = 0; i < _vs.Count; i++) ResetWaveGen(_vs[i].G);
            for (int i = 0; i < _is.Count; i++) ResetWaveGen(_is[i].G);
            _pendingBroken.Clear();
            _pendingBurned.Clear();
            // A fresh run starts from virgin copper: the sheet's
            // per-wire stress is zeroed for the wires this engine
            // drives (their Broken flag is authoritative and only the
            // melt path sets it).
            if (_sheet != null)
            {
                for (int i = 0; i < _wires.Count; i++)
                {
                    SchematicWire w = FindSheetWire(_wires[i].WireId);
                    if (w != null) w.ThermalStress = 0;
                }
                // Round-21 memory contract: a full Stop (fresh engine
                // + Reset) returns every part body to ambient — heat
                // memory lives exactly as long as the run does.
                for (int i = 0; i < _components.Count; i++)
                {
                    SchematicComponent c = _components[i];
                    // Round-66: a lamp's ThermalTempC is the
                    // filament KELVIN temperature, not ambient °C.
                    if (c != null) c.ThermalTempC = c.IsLamp
                        ? 298.15 : AmbientTemperatureC;
                    // Round-30: the bounce/arc schedules live on the
                    // engine clock — a fresh run restarts it at 0,
                    // so stale schedules must not freeze a contact
                    // mid-window. Welded and ChatterCount survive:
                    // they are component state, like Burned.
                    if (c != null && c.IsSwitch)
                    {
                        c.SwitchNextFlipS = -1.0;
                        c.SwitchBounceEndS = -1.0;
                        c.SwitchArcFactor = 1.0;
                    }
                }
            }
            _sampleTime.Clear();
            _sampleVolts.Clear();
            _sampleCurrents.Clear();
            _sampleStress.Clear();
            RecordSample();
        }

        /// <summary>Advance the simulation by dtSeconds of SIMULATED
        /// time (the speed button multiplies the unit field into this).
        /// Bounded work: at most MaxSubstepsPerStep LU solves.</summary>
        public void Step(double dtSeconds)
        {
            Step(dtSeconds, MaxSubstepsPerStep);
        }

        /// <summary>Round-40: substep CAP chosen by the CALLER —
        /// the window derives it from its own wall-time budget, so
        /// the engine stays clock-free and deterministic (same dt +
        /// same cap = same march, every machine). The cap only ever
        /// shrinks work below MaxSubstepsPerStep: stiff circuits
        /// (tiny L/C, spike decays) trade march detail for
        /// real-time instead of drowning in 16384 LU solves per
        /// tick — the owner's SPARK report («1 ثانیه هر 2 ثانیه»).
        /// </summary>
        public void Step(double dtSeconds, int substepCap,
            bool allowPartialAdvance = false, int wallFitSteps = 0,
            int stepCeiling = 0, bool allowCycleSkip = false)
        {
            // Round-63: stepCeiling (>0) replaces the cost-derived
            // capAbs ceiling with the caller's -- the window's
            // compensation servo sizes it from measured cost;
            // 0 = the legacy Round-53/59/61 law bit-for-bit.
            // allowCycleSkip arms the periodicity-verified cycle
            // skip in the march loop (live timer only; default
            // off, so every self-test march is unchanged).
            if (Faulted) return;
            if (substepCap < 256) substepCap = 256;
            if (substepCap > MaxSubstepsPerStep)
                substepCap = MaxSubstepsPerStep;
            if (double.IsNaN(dtSeconds) || double.IsInfinity(dtSeconds)
                || dtSeconds <= 0.0) return;
            RefreshRgEnv();
            int total = _rows + _branches;
            if (total == 0)
            {
                LastStepSkippedPeriods = 0;
                LastStepCycleSkipArmed = false;
                TimeSeconds += dtSeconds;
                RecordSample();
                return;
            }

            double h = ChooseStep(dtSeconds);
            int steps = (int)Math.Ceiling(dtSeconds / h - 1e-9);
            if (steps < 1) steps = 1;
            // Round-34 (the owner's architecture mandate): the engine
            // is an EXTERNAL BOARD — no wall clock, no session, no
            // scope coupling anywhere in here. One deterministic law:
            //   * steps = ceil(dt/h), h refit to dt/steps — the tick
            //     lands EXACTLY on dt: real-time clock, working
            //     ×10/×100/×1000 speed, identical every run;
            //   * the count cap bounds the WORK of one tick and, when
            //     a pathological time constant (a closed switch's mΩ
            //     Thevenin τ → h ≈ 5 ns) demands more sub-steps than
            //     the cap, h stretches to dt/cap — the stretch
            //     FLOORS the march: the ns/µs pace of round-33 is
            //     unreachable by construction, and nothing depends
            //     on toggle order or machine load any more.
            if (steps > substepCap)
            {
                if (allowPartialAdvance)
                {
                    // Round-43 opt-in path (unused by the live
                    // timer since 44d): keep the physics h, march
                    // fewer sub-steps, let the clock lag.
                    steps = substepCap;
                    dtSeconds = steps * h;
                }
                else
                {
                    // Round-45 (the owner's physics-first mandate):
                    // the stretch still fills the FULL dt (the
                    // round-34 contract), but it is no longer
                    // unbounded —
                    //   * wall: 4x the fitted sub-step budget (FPS
                    //     may drop to 1/4; the clock stays ratio 1),
                    //   * quality: never coarser than 1/(25*fMax) —
                    //     25 points/period on the fastest source,
                    //     so a square stops degenerating above
                    //     ~30 kHz,
                    //   * survival: 1M sub-steps per call (a 1 MHz
                    //     source at x1 then runs ~46 ns steps —
                    //     slow frames, honest physics, no freeze).
                    // A DC bench (fMax = 0) keeps today's behavior
                    // exactly: the quality bound is +inf and only
                    // the 4x wall applies.
                    LastStepClamp = "";
                    double fMax = MaxSourceHz();
                    // 2027-01-02 trace finding: MaxSourceHz folds in
                    // FreqScale, so a regulator stuck in current-limit
                    // foldback (FreqScale at its 0.05 floor) loosened
                    // the LIVE quality floor to h=28.6us > the 25us
                    // switching period (MC34063 bench: output stuck at
                    // half voltage, TripFrac recovery in CommitSwReg
                    // is cycle-time based and needs real cycles).
                    // The live floor must honour the NOMINAL switching
                    // frequency. Live plan only — the exact march
                    // (self-tests) keeps ChooseStep's scaled law.
                    double fMaxLive = fMax;
                    for (int riLive = 0; riLive < _regs.Count; riLive++)
                    {
                        SchematicComponent rcLive = _regs[riLive].Comp;
                        if (rcLive != null && !rcLive.Burned
                            && (rcLive.RegTopologyClass == 2
                                || rcLive.RegTopologyClass == 3
                                || rcLive.RegTopologyClass == 10)
                            && rcLive.RegFswHz > fMaxLive)
                            fMaxLive = rcLive.RegFswHz;
                    }
                    double hQual = fMaxLive > 0.0
                        ? 1.0 / (25.0 * fMaxLive)
                        : double.PositiveInfinity;
                    double hWall = dtSeconds / (substepCap * 4.0);
                    double hNew = Math.Min(hWall, hQual);
                    // R82.8.1 (owner fix 3): the stretch must never
                    // REFINE below the physics h — the old min() let
                    // hWall (dt/65536) override a looser physics bound
                    // and multiplied the substep count (RG ran 1.31M
                    // substeps at 15.26 ns = the 2335 s section run).
                    if (hNew < h) hNew = h;
                    // Round-45b: 1M -> 100k. In the quality-lock
                    // regime the frame IS capAbs*cost, so the 1M
                    // ceiling made every anchored bench update once
                    // per ~1.8 s (his report) while h there equals
                    // cost REGARDLESS of the cap — lowering it buys
                    // FPS (5.5/s at cost 1.8us) with zero quality
                    // change, and it speeds the self-tests' long
                    // Steps by 10x (slowest case back from 9.6 s).
                    // Quality regime (Q=25 exact, normal FPS) now
                    // reaches ~80 kHz at a 50 ms frame.
                    // Round-53 (the accuracy mandate): the work
                    // ceiling follows the CALLER's wall-honest fit
                    // instead of a fixed 100k — the live timer passes
                    // fit = 0.75 x frame / cost, so the quality law
                    // (25 points/period) buys steps as the wall slot
                    // affords. Round-53b bounds that fit ABSOLUTELY
                    // at 200k: the first cut let the fit ratchet with
                    // the frame it inflated (measured on the owner's
                    // 200-300 kHz run: frame 380 -> 2000 ms as step
                    // work and the feed load grew together — FPS
                    // 2.6 -> 0.5). 200k steps x today's ~1.2 us cost
                    // = ~240 ms of wall, the pre-53 cadence, while
                    // still 2x the old 100k and h < period through
                    // ~450 kHz (thrash, skip=0 and the ratio dip
                    // stay gone). The self-test default
                    // (wallFitSteps = 0) still reduces to exactly
                    // the old capAbs = 100000. P6 re-opens the
                    // bound later: at a lower per-step cost the same
                    // wall slot simply carries more steps.
                    // Round-59 (the P6 wall law): the ceiling is
                    // cost-scaled — 0.25 s of wall per Step at the
                    // MEASURED cost (the pre-53 anchor), floored at
                    // today's 200k and capped at 4M. Cheap steps
                    // buy a bigger slot (the P6 promise), an
                    // expensive frame keeps the old protection, and
                    // the floor keeps explicit wallFitSteps self-
                    // tests deterministic (200k stays 200k, 0
                    // still reduces to exactly 100k).
                    // Round-61 (owner log ocsfft-2026-12-5): at
                    // 500-800 kHz the live fit ratcheted DOWN to
                    // the 100k floor (fewer steps -> shorter
                    // elapsed -> smaller fit -> floor), pinning
                    // ratio at ~0.10-0.15 even though a 200k-step
                    // frame costs ~150 ms at the measured step
                    // cost -- less wall than the 100 kHz frame
                    // already pays (~210 ms). The live floor is
                    // now cost-scaled (~0.15 s of steps at the
                    // measured cost, 100k..500k clamp): expensive
                    // circuits keep the old 100k protection, cheap
                    // fast benches buy the steps the wall slot
                    // already affords. Self-test default
                    // (wallFitSteps = 0) still reduces to exactly
                    // 100k; explicit 200k fits stay 200k (a fresh
                    // engine's costNow = 1e-6 puts the floor at
                    // 150k, below the fit).
                    // Round-63.3: the ORIGINAL Round-59/61
                    // formula restored, on marched-only time
                    // (see LastStepMarchMs) -- the Round-63.1
                    // >=1000-done gate is gone: it changed
                    // costNow for small warm-up ticks and
                    // disturbed the pinned live-law tests.
                    double costNow = LastStepMarchMs > 0.0
                        && LastStepDone > 0
                        ? LastStepMarchMs * 1e-3 / LastStepDone
                        : 1e-6;
                    double ceilWall = 0.25 / costNow;
                    if (ceilWall < 200000.0) ceilWall = 200000.0;
                    else if (ceilWall > 4000000.0) ceilWall = 4000000.0;
                    double liveFloor = wallFitSteps > 0
                        ? Math.Min(500000.0,
                            Math.Max(100000.0, 0.15 / costNow))
                        : 100000.0;
                    double capAbs = Math.Min(
                        Math.Max((double)wallFitSteps, liveFloor),
                        ceilWall);
                    // Round-63: the servo's ceiling wins over the
                    // cost-derived one (still absolutely bounded):
                    // when the clock is behind, the window buys
                    // back wall time with a bigger step budget --
                    // the quality laws below still own h, so this
                    // can only march MORE steps at the same h.
                    if (stepCeiling > 0)
                    {
                        // Round-63.1: the caller's ceiling is
                        // honoured only inside the engine's own
                        // measured wall bound (0.4 s of steps at
                        // the marched cost, floored at today's
                        // 200k) -- a stale window EMA after a
                        // bench switch used to buy a 745 ms tick
                        // (owner's 2026-12-7 log, x1000). The
                        // servo's boost still lifts the budget
                        // up to that bound; it cannot exceed it.
                        // Round-86: the 0.4 s slot is the WINDOW's
                        // x1 law (its wallCap); the engine clamp is
                        // only the hard safety now (4 s of steps at
                        // the measured cost) so speed > 1 ceilings
                        // pass through -- at x1 the window already
                        // caps at its 0.4 s slot, bit-identical.
                        double ceilServo = 4.0 / costNow;
                        if (ceilServo < 200000.0)
                            ceilServo = 200000.0;
                        capAbs = stepCeiling;
                        if (capAbs > ceilServo) capAbs = ceilServo;
                        if (capAbs < 256.0) capAbs = 256.0;
                        else if (capAbs > 4000000.0) capAbs = 4000000.0;
                    }
                    double stepsTry = dtSeconds / hNew;
                    if (stepsTry > capAbs)
                    {
                        hNew = dtSeconds / capAbs;
                        stepsTry = capAbs;
                        LastStepClamp = "capAbsStretch";
                    }
                    // Round-60 (1 MHz program, owner evidence): the
                    // capAbs stretch above silently broke the Round-45
                    // quality law on live benches -- h pinned at
                    // dt/capAbs (~1 us regardless of fMax: 3 steps per
                    // period at 300 kHz, waveform shape destroyed
                    // while ratio stayed a perfect 1.000). Restore the
                    // law in the RESOLVED band (hNew <= T): never
                    // coarser than 2*hQual = T/12.5; when the ceiling
                    // count cannot fill dt at that h, march capAbs
                    // steps and land SHORT -- honest slow-motion
                    // (SIMTICK adv/ratio show the dilation; the probe
                    // timestamps stay true). DC/stiff benches never
                    // bind (hQual = +inf or hWall finer -- the Round-44d
                    // tau-starvation path is untouched).
                    // Round-63.4 (owner's 2026-12-10 log): the floor
                    // now binds across the WHOLE live band, not only
                    // hNew <= T. Above ~500 kHz the ceiling stretch
                    // pushed h past T on march ticks (log rows:
                    // h=1.47e-6 at 700 kHz sine, why=1 stride-denied)
                    // -- one sample per period aliases to a strobe
                    // the owner watches as the signal connecting and
                    // disconnecting, worse with frequency. A smooth
                    // source has no edges to clip to, so nothing
                    // rescued the sampling. Landing short at T/12.5
                    // keeps every probe sample honest; the clock
                    // dilation is reported (ratio), the shape is
                    // never the payment. The 1 MHz overload contract
                    // re-derives accordingly (adv = capAbs*2*hQual);
                    // square-wave edge clipping still subdivides.
                    // Round-60 quality band: never coarser than
                    // 2*hQual = T/12.5. Live timer (wallFitSteps > 0)
                    // only -- self-tests keep the exact old march.
                    if (wallFitSteps > 0 && fMax > 0.0
                        && hNew > hQual * 2.0)
                    {
                        hNew = hQual * 2.0;
                        dtSeconds = stepsTry * hNew;
                        LastStepClamp = "landShort_T12.5";
                    }
                    // Round-53c (the ~400 kHz edge): the ceiling may
                    // stretch h past 2/3 of the fastest source's
                    // period — h >= period thrashes the solve
                    // (owner's 390 kHz rows: done = 2x plan, skip=0,
                    // ratio 0.89, duty 58.5%, amplitude 3.2 of 4 V)
                    // and the retries burn MORE wall than the extra
                    // steps they waste. Push the march to 1.5 steps
                    // per period (h = 2/3 T) when the ceiling broke
                    // that floor. Live timer only (wallFitSteps > 0)
                    // — self-tests keep the exact old march. Bounded
                    // by min(2x the wall fit, 1.5x capAbs): stepsP
                    // scales with dt, so without an ABSOLUTE bound
                    // its wall share feeds the frame back (measured
                    // at 400 kHz: frame 489 -> 952 ms and climbing,
                    // wall share ~0.96 of the frame). 1.5x capAbs =
                    // 300k steps caps the wall at ~480-580 ms and
                    // the frame with it; beyond reach stays beyond
                    // reach until P6.
                    if (wallFitSteps > 0 && fMax > 0.0
                        && hNew > 0.6666666666666666 / fMax)
                    {
                        double stepsP = Math.Ceiling(
                            1.5 * dtSeconds * fMax);
                        double stepsPWall = Math.Min(
                            wallFitSteps * 2.0, capAbs * 1.5);
                        if (stepsP > stepsTry && stepsP <= stepsPWall)
                        {
                            stepsTry = stepsP;
                            hNew = dtSeconds / stepsTry;
                        }
                    }
                    // Round-54d (P6): kill the near-T/2 zigzag. When
                    // h lands just under half a period (h >= 0.9*T/2)
                    // edge-landing walks h, T/2-h, h, T/2-h ... — two
                    // solves per half period with avg hStep = T/4
                    // (owner's P6c rows: done 395260 for 197640
                    // advancing steps at 200 kHz, 396560 for 198300
                    // at 300 kHz) — and the main/clip class flip
                    // forces a full stamp every pass. Snap the plan
                    // down to h >= T/2: the mid-step being dropped sat
                    // within 10% of the next edge (redundant with it),
                    // the march becomes one solver class so the fast
                    // path holds, and done halves. Above the band the
                    // 53c guard already owns h (2/3 T); below it the
                    // mid-plateau sampling is real and untouched;
                    // smooth sources only move h by <= 11 %. Live
                    // timer only — self-tests keep the exact march.
                    if (wallFitSteps > 0 && fMax > 0.0)
                    {
                        double stepsEdge = 2.0 * dtSeconds * fMax;
                        if (stepsTry > stepsEdge
                            && stepsTry
                                <= stepsEdge * 1.1111111111111112)
                        {
                            double stepsSnap =
                                Math.Floor(stepsEdge);
                            if (stepsSnap >= 1.0
                                && stepsSnap < stepsTry)
                            {
                                stepsTry = stepsSnap;
                                hNew = dtSeconds / stepsTry;
                                LastStepClamp = "edgeSnap";
                            }
                        }
                    }
                    steps = (int)Math.Ceiling(stepsTry - 1e-9);
                    if (steps < 1) steps = 1;
                    h = dtSeconds / steps;
                }
            }
            else
            {
                // Uniform sub-steps that land EXACTLY on dtSeconds —
                // ceil keeps this h <= the physics bound, so the
                // refit can only ever refine, never stretch.
                h = dtSeconds / steps;
            }
            // Round-63.3 sticky plan snap (before the watch):
            // when the previous Step jumped, align THIS plan to
            // the verified stride grid (within 3% of the
            // planned h, step count within +5%) so the stride
            // lottery from dtReq jitter cannot flap the bench
            // between skip and full-march ticks.
            if (allowCycleSkip && _skipSticky
                && _skipStickySpan > 0.0 && steps >= 1024)
            {
                long candL = (long)Math.Round(
                    _skipStickySpan / h);
                if (candL >= 8 && candL <= 8192)
                {
                    double hSnap = _skipStickySpan / candL;
                    if (hSnap > 0.0
                        && Math.Abs(hSnap - h) <= h * 0.03)
                    {
                        long snapped = (long)Math.Round(
                            dtSeconds / hSnap);
                        if (snapped >= 1
                            && snapped <= steps * 1.05 + 1024
                            && snapped <= int.MaxValue)
                        {
                            steps = (int)snapped;
                            h = hSnap;
                        }
                    }
                }
            }
            var diagWatch = System.Diagnostics.Stopwatch.StartNew();
            LastStepSkippedPeriods = 0;
            LastSkipDenyReason = 0;
            _replayMsAcc = 0.0;
            LastStepH = h;
            LastStepSubsteps = steps;
            LastStepDone = 0;
            LastStepFactorSkips = 0;
            // Runtime trace: H_DECIDE logs only when the planned
            // step CHANGES (>1%) — the moment a bench's physics
            // regime changes mid-run (the LM2576 h-lock at
            // T/12.5 vs the loosened MC34063 h), not per Step.
            if (_lastHLogged <= 0.0
                || Math.Abs(h - _lastHLogged)
                    > 0.01 * Math.Max(_lastHLogged, h))
            {
                _lastHLogged = h;
                Log.Info("H_DECIDE t=" + TimeSeconds.ToString("0.######",
                        System.Globalization.CultureInfo.InvariantCulture)
                    + " h=" + h.ToString("E3",
                        System.Globalization.CultureInfo.InvariantCulture)
                    + " dt=" + dtSeconds.ToString("E3",
                        System.Globalization.CultureInfo.InvariantCulture)
                    + " steps=" + steps.ToString(
                        System.Globalization.CultureInfo.InvariantCulture)
                    + " clamp=" + (LastStepClamp ?? "")
                    + " fscale=" + RegFreqScale.ToString("0.00",
                        System.Globalization.CultureInfo.InvariantCulture));
            }
            // Round-46: h belongs to THIS call — the previous
            // factorization is stale; sub-step 0 re-stamps. Switch
            // sheets used to opt out of the fast path entirely;
            // Round-58 fingerprints them instead (SwitchStampSig)
            // so only a live bounce window pays the full stamp.
            _matValid = false;
            _stampAge = 0;
            _switchComps.Clear();
            _sheetHasSwitch = false;
            // Round-82: any element whose stamp re-decides within
            // the march voids the sub-step-1 factorization.
            _sheetHasNonlinear = _ds.Count > 0 || _regs.Count > 0
                || _optos.Count > 0 || _qs.Count > 0 || _ms.Count > 0
                || _gs.Count > 0 || _lamps.Count > 0 || _ops.Count > 0
                || _xfs.Count > 0 || _fuses.Count > 0;
            // Round-59b: the resolved-band guard for the cap
            // integrator (TR only while h <= 1/(8 fMax)) — one
            // source-frequency snapshot per Step, beside the
            // component scan that already runs here.
            _maxSrcHz = MaxSourceHz();
            if (_sheet != null)
            {
                for (int ci = 0; ci < _components.Count; ci++)
                {
                    SchematicComponent scx = _components[ci];
                    if (scx == null) continue;
                    if (scx.IsSwitch)
                    {
                        _switchComps.Add(scx);
                        _sheetHasSwitch = true;
                    }
                }
            }

            // Round-63: arm the cycle skip for THIS call (the
            // eligibility law + stride live in SkipArm; disarmed
            // costs one boolean test per sub-step).
            SkipArm(dtSeconds, h, steps, allowCycleSkip);
            // 2027-01-20 (audit R17 first-arm bootstrap): if
            // the stride search missed the exact grid but found
            // a within-3% snap candidate, replan h/steps onto
            // it (same guards as the Round-63.3 sticky snap)
            // and re-arm. From then on the sticky snap keeps
            // the plan on-grid; SkipDrift still judges every
            // jump, so a settling loop is marched, never jumped.
            if (allowCycleSkip && LastSkipDenyReason == 1
                && _skipSnapH > 0.0)
            {
                double hSnap = _skipSnapH;
                _skipSnapH = 0.0;
                long snapped = (long)Math.Round(dtSeconds / hSnap);
                if (snapped >= 1024
                    && snapped <= steps * 1.05 + 1024
                    && snapped <= int.MaxValue)
                {
                    steps = (int)snapped;
                    h = hSnap;
                    LastStepH = h;
                    LastStepSubsteps = steps;
                    SkipArm(dtSeconds, h, steps, allowCycleSkip,
                        false);
                }
            }

            // Round-59: snapshot the Johnson scale sqrt(2kT/R) for
            // every resistor — the stamp then needs only the one
            // shared 1/sqrt(h) per sub-step instead of a sqrt+divide
            // per resistor (temperature mirrors once per Step, so
            // the snapshot tracks it exactly at Step granularity).
            for (int ri = 0; ri < _rs.Count; ri++)
            {
                ElR rr0 = _rs[ri];
                // Mirror the stamp's r exactly (same 1e-12 floor,
                // same draw count) so the RNG stream length never
                // changes — only the sigma math is hoisted.
                double r0 = ResEffectiveOhm(rr0);
                if (r0 <= 0.0) r0 = 1e-12;
                double tK0 = (rr0.Comp != null
                    ? rr0.Comp.ThermalTempC : AmbientTemperatureC)
                    + 273.15;
                if (tK0 < 1.0) tK0 = 1.0;
                rr0.NoiseS0 = Math.Sqrt(
                    2.0 * 1.380649e-23 * tK0 / r0);
            }
            // Round-64: the winding's Johnson scale, snapshotted
            // with the resistors' (body temperature mirrors once
            // per Step; the hot scaled DCR is the noise resistance).
            for (int li0 = 0; li0 < _ls.Count; li0++)
            {
                ElL ll0 = _ls[li0];
                SchematicComponent lc0 = ll0.Comp;
                double rn0 = IndDcrHot(ll0);
                double tkL0 = (lc0 != null
                    ? lc0.ThermalTempC : AmbientTemperatureC)
                    + 273.15;
                if (tkL0 < 1.0) tkL0 = 1.0;
                ll0.NoiseS0 = rn0 > 0.0
                    ? Math.Sqrt(2.0 * 1.380649e-23 * tkL0 / rn0)
                    : 0.0;
            }

            // Round-39: live variable channels (the shortcut/slider
            // driven passives) mirror into the elements once per
            // Step — stamps then see one stable value per step.
            // Sources already read their SourceVar channel per stamp.
            for (int vi = 0; vi < _cs.Count; vi++)
            {
                ElC vc = _cs[vi];
                if (vc.Comp != null && vc.Comp.CapVariable
                    && vc.Comp.CapVarValue > 0.0)
                    vc.Farad = vc.Comp.CapVarValue;
            }
            for (int vi = 0; vi < _rs.Count; vi++)
            {
                ElR vr = _rs[vi];
                if (vr.Comp == null) continue;
                // R83.2: the trimmer split refreshes off the
                // ELEMENT's PotSplit flag alone. Nesting it under
                // ResVariable (the 2-pin potentiometer's comp flag,
                // which a 3-pin trimmer never sets) froze the wiper
                // at its build-time position — RG-W2 read the 50 %
                // voltage after a 25 % slide.
                if (vr.PotSplit != 0)
                {
                    double potPos = vr.Comp.PotPosition;
                    if (!(potPos > 0.0)) potPos = 0.0;
                    if (potPos > 1.0) potPos = 1.0;
                    vr.Ohm = Math.Max(1e-3, vr.PotTotal
                        * (vr.PotSplit == 1 ? potPos : 1.0 - potPos));
                }
                else if (vr.Comp.ResVariable
                    && !vr.Comp.IsSwitch && vr.Comp.ResVarValue > 0.0)
                    vr.Ohm = vr.Comp.ResVarValue;
            }

            // Round-36: pooled per-Step buffers (grow-only, recreated
            // only when the system size changes) — a fresh dense system
            // every tick was thousands of gen0 arrays per second. Safe:
            // every assembly pass Array.Clear(a/b) before Stamp, every
            // solve fully overwrites x/againBuf, and the tick reads
            // state BEFORE it runs Step again (so the CommitHistory
            // _lastX alias over a pooled x stays valid).
            if (_stepA == null || _stepA.GetLength(0) != total)
            {
                _stepA = new double[total, total];
                _stepB = new double[total];
                _stepX = new double[total];
                _stepAgain = new double[total];
                _stepLu = new DenseLu(total);
            }
            if (_stepPrev == null || _stepPrev.Length != total)
            {
                _stepPrev = new double[total];
                _stepDamp = new double[total];
            }
            var a = _stepA;
            var b = _stepB;
            var lu = _stepLu;
            var x = _stepX;
            // Round-33: solve INTO caller-owned buffers — one
            // double[] per sub-step (thousands per tick) was pure
            // gen0 churn (the owner's GC pressure).
            var againBuf = _stepAgain;
            _phMainAcc = 0; _phMarchAcc = 0; _phN = 0;
            _phStateAcc = 0; _phBurnAcc = 0; _phProbeAcc = 0;
            _phStampAcc = 0; _phFactorAcc = 0; _phSolveAcc = 0;

            // Round-49 (P4): event-aware stepping — each sub-step
            // clips h to land EXACTLY on the next source/switch edge
            // (PWM duty, chatter flips, sweep steps), then the
            // quality h resumes. The clock law holds: the loop runs
            // until tEnd = t0 + h·steps — the same span the fixed
            // grid covered (clips only SUBDIVIDE it) — a final
            // clamp lands on tEnd and fp dust snaps instead of
            // stepping.
            // Round-63: long -- a verified cycle-skip jump adds
            // whole periods of sub-steps to the counter (an int
            // would wrap negative on a multi-minute skip).
            long step = 0;
            double tEndLoop = TimeSeconds + h * steps;
            while (step < steps * 2 + 16 && TimeSeconds < tEndLoop
                && !Faulted)
            {
                double hStep = h;
                double bp = NextBreakpoint(TimeSeconds, tEndLoop);
                if (bp > TimeSeconds && bp < TimeSeconds + hStep
                    && bp - TimeSeconds >= h * 1e-4)
                    hStep = bp - TimeSeconds;
                if (TimeSeconds + hStep > tEndLoop)
                    hStep = tEndLoop - TimeSeconds;
                if (hStep < h * 1e-4)
                {
                    TimeSeconds = tEndLoop;
                    break;
                }
                // Round-63: a clipped (edge-landing) sub-step
                // breaks the stride alignment a skip span needs.
                if (_skipArmed && hStep != h)
                {
                    _skipSpanInvalid = true;
                    if (LastSkipDenyReason == 0)
                        LastSkipDenyReason = 3;
                }
                // Round-54b (P6): the hStep change no longer drops
                // _matValid here — the fast path compares hStep to
                // _matH (1e-6 relative) instead, so an edge-march
                // pass whose hStep repeats keeps the fast path while
                // a real hStep change still forces the full stamp.
                // Round-52 (P6): the phase clock reads QPC six
                // times per sub-step (~0.1 us — near 10 % of the
                // whole 1.2 us budget). Sample 1 step in 16: the
                // per-step averages stay statistically honest (any
                // step, clipped or not, can land in the sample) at
                // 1/16 the clock cost.
                bool phSample = (step & 15) == 0;
                long phA = phSample
                    ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                ClearLimitFlags();
                _noiseSnap = _noiseState;   // round-65.3: freeze this sub-step's noise (see _noiseSnap)
                // R82.8.1 (owner fix 3): the h/2 retry ladder — see
                // the branch below for the activation rationale.
                bool committed = false;
                long phB = 0, phC = 0;   // profile stamps (retry-scoped)
                // R82.11 (owner bug 3): the retry ladder now BISECTS
                // the substep's span — every committed piece advances
                // the clock by its own length and the pieces always
                // sum to the full logical step. The old ladder
                // committed h/8 and dropped the remaining 7/8 of each
                // diverged substep, so 20x Step(0.001) covered only
                // 5.008 ms (2*steps+16 commits x h/8 — the owner's
                // exact math).
                double spanLeft = hStep;
                double advTotal = 0.0;
                double[] walkSnap = WalkSnapshot();
                int pieceGuard = 0;
                while (!committed && !Faulted && pieceGuard < 12)
                {
                    pieceGuard++;
                    int limitPass = 0;
                    bool solvedStep = false;
                    _stampBadPass = false;
                    _solveBadT = -1.0;
                    // R82.11 (owner bug 4): every attempt restores the
                    // pre-attempt walk/limiter state — the stamps
                    // MUTATE VdLin/VgsLin/... and a retry that kept
                    // the polluted points re-diverged forever.
                    WalkRestore(walkSnap);
                    ClearLimitFlags();
                    // the pre-attempt committed state, for the
                    // damped-commit fallback below.
                    Array.Copy(x, _stepPrev, total);
                    while (!solvedStep && !Faulted)
                    {
                        // Round-54c: solver-CLASS consistency — a dust
                        // clip (hStep != h but inside 1e-6 of it) must
                        // not reach the fast path on a main-class
                        // validity: it dispatches to _clipLu, which that
                        // exit never created (owner's first P6b run:
                        // NullReferenceException at solver.IsFactored,
                        // 188/1). Main steps need _matH == h (lu fresh),
                        // clip steps need _matH != h (clip exit created
                        // _clipLu); the second clause is the belt.
                        if (_matValid && _stampAge < 1024
                            && !_sheetHasNonlinear
                            && SwitchStampSig() == _switchSig
                            && (hStep == h) == (_matH == h)
                            && (hStep == h || _clipLu != null)
                            && Math.Abs(hStep - _matH)
                                <= Math.Abs(_matH) * 1e-6)
                        {
                            // Round-46: matrix fast path — a IS the
                            // factored matrix; rebuild only b (sources
                            // and histories) and skip Clear(a) + the
                            // matrix half of Stamp + the N^2 compare.
                            // Validity drops on Step start (h changed),
                            // limit clamps, burns/wire breaks, and every
                            // 1024 sub-steps (tempco drift bound).
                            Array.Clear(b, 0, b.Length);
                            _stampMatrix = false;
                            long phStR = phSample ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                            try { Stamp(a, b, hStep); }
                            finally { _stampMatrix = true; }
                            if (phSample) _phStampAcc += System.Diagnostics.Stopwatch.GetTimestamp() - phStR;
                            _stampAge++;
                            LastStepFactorSkips++;
                        }
                        else
                        {
                        Array.Clear(a, 0, a.Length);
                        Array.Clear(b, 0, b.Length);
                        long phStM = phSample ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                        Stamp(a, b, hStep);
                        if (phSample) _phStampAcc += System.Diagnostics.Stopwatch.GetTimestamp() - phStM;
                        // 2027-01-21: fused finite+compare --
                        // chk==2 breaks to the retry ladder
                        // exactly as the old StampNonFinite-first
                        // order did (R82.11.1 containment).
                        int stampChkMain = FusedStampCheck(a, b,
                            total, hStep != h ? _clipPrev : _matPrev,
                            x, "main", hStep);
                        if (stampChkMain == 2)
                            break;
                        // Round-37: reuse the factorization while the
                        // stamped matrix is bit-identical to the one already
                        // factored. Within one Step h is fixed, so linear,
                        // BE-companion and source stamps repeat every
                        // sub-step — the log's 16384-sub-step ticks skip
                        // SetMatrix+Factor on all but the first pass.
                        // Limits, diode conductance changes and topology
                        // edits fail the compare and refactor exactly as
                        // before; the RHS (b) still varies per sub-step and
                        // is solved fresh every time. Identical math.
                        if (hStep != h)
                        {
                            // Round-51 (P4.5): a clipped (edge-landing)
                            // step factors into the TRANSIENT clip LU —
                            // lu and _matPrev (the quality-h
                            // factorization) stay intact, so the return
                            // step reuses them with a cheap compare
                            // instead of a second O(N^3) factor per
                            // edge (300k edges/s at 150 kHz).
                            if (_clipLu == null || _clipLuTotal != total)
                            {
                                _clipLu = new DenseLu(total);
                                _clipLuTotal = total;
                                _clipPrev = null;
                            }
                            // Round-54 (P6): compare BEFORE factor — at
                            // 400-500 kHz every sub-step clips to the next
                            // source edge (planned h > T/2), so this
                            // stamped matrix repeats every pass while the
                            // unconditional SetMatrix+Factor paid O(N^3)
                            // on all of them (owner's 53d log: skip=0,
                            // done = steps*2+16 exactly, PhMain 1.1 us of
                            // the ~1.2 us budget). Same 1e-6 relative
                            // compare as the main path; switch toggles,
                            // tempco beyond the tolerance and hStep
                            // changes still refactor exactly as before.
                            if (stampChkMain == 1)
                            {
                                _clipLu.SetMatrixTrusted(a);
                                try
                                {
                                    long phFaC = phSample ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                                    FactorCalls++;
                                    _clipLu.Factor();
                                    if (phSample) _phFactorAcc += System.Diagnostics.Stopwatch.GetTimestamp() - phFaC;
                                }
                                catch (SingularMatrixException ex)
                                {
                                    Faulted = true;
                                    FailureDetail = ex.Message;
                                    break;
                                }
                                SaveClipMatrix(_clipLu, total);
                            }
                            else LastStepFactorSkips++;
                        }
                        else if (stampChkMain == 1)
                        {
                            lu.SetMatrixTrusted(a);
                            try
                            {
                                long phFaM = phSample ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                                FactorCalls++;
                                lu.Factor();
                                if (phSample) _phFactorAcc += System.Diagnostics.Stopwatch.GetTimestamp() - phFaM;
                            }
                            catch (SingularMatrixException ex)
                            {
                                // Topology the gmin cannot rescue (a genuinely
                                // unsolvable system): FAULT with the honest
                                // message instead of throwing into the UI thread.
                                Faulted = true;
                                FailureDetail = ex.Message;
                                break;
                            }
                            SaveFactoredMatrix(lu, total);
                        }
                        else LastStepFactorSkips++;
                            _matValid = true;
                            _matH = hStep;
                            _stampAge = 0;
                            _switchSig = SwitchStampSig();
                        }
                        SolveCount++;
                        DenseLu solver = hStep != h ? _clipLu : lu;
                        if (!solver.IsFactored || solver.Failure != SolveFailure.None)
                        {
                            Faulted = true;
                            FailureDetail = "the circuit matrix is singular at t = "
                                + TimeSeconds.ToString(CultureInfo.InvariantCulture)
                                + " s (row " + solver.SingularRow.ToString(CultureInfo.InvariantCulture)
                                + ") — check for a voltage loop with no resistance";
                            break;
                        }
                        long phSoM = phSample ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                        double[] solved = solver.Solve(b, x);
                        if (phSample) _phSolveAcc += System.Diagnostics.Stopwatch.GetTimestamp() - phSoM;
                        if (solved == null)
                        {
                            Faulted = true;
                            FailureDetail = "the solver returned no solution at t = "
                                + TimeSeconds.ToString(CultureInfo.InvariantCulture) + " s";
                            break;
                        }
                        bool badSolve = false;
                        for (int xi = 0; xi < total; xi++)
                            if (!double.IsFinite(solved[xi]))
                            {
                                badSolve = true;
                                _solveBadN++;
                                break;
                            }
                        if (badSolve)
                        {
                            // R82.11.2: the solve itself came back
                            // non-finite — do NOT let it flow into
                            // Volts()-dependent stamps (the march
                            // re-linearizes from x, so one poisoned
                            // solve used to poison every stamp after
                            // it AND the damped commit persisted it).
                            // Route into the ladder like a diverged
                            // march: restore + h/2 retries + hold.
                            _solveBadT = TimeSeconds;
                            _solveBadH = hStep;
                            break;
                        }
                        if (!ReferenceEquals(solved, x))
                            Array.Copy(solved, x, total);
                        // 2027-01-12: stash the MAIN-solve SW read
                        // (pre-march) for the capture-split witness.
                        for (int ri2 = 0; ri2 < _regs.Count; ri2++)
                        {
                            int rrow = RowOf(_regs[ri2].Out);
                            _regs[ri2].DiagMainVsw = rrow >= 0
                                && rrow < solved.Length
                                ? solved[rrow] : 0.0;
                        }
                        // 2027-01-14: same stash for the diode
                        // junction voltage (vd at the main solve).
                        for (int di3 = 0; di3 < _ds.Count; di3++)
                        {
                            int ra3 = RowOf(_ds[di3].A);
                            int rk3 = RowOf(_ds[di3].K);
                            double va3 = ra3 >= 0 && ra3 < solved.Length
                                ? solved[ra3] : 0.0;
                            double vk3 = rk3 >= 0 && rk3 < solved.Length
                                ? solved[rk3] : 0.0;
                            _ds[di3].LastMainVd = va3 - vk3;
                        }
                        // CC clamp: at most four re-solves (sources
                        // interact; in practice one pass settles it).
                        if (limitPass < 4 && ApplyCurrentLimits(x))
                        {
                            limitPass++;
                            _matValid = false;
                            continue;
                        }
                        solvedStep = true;
                    }
                    phB = phSample
                        ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                    if (Faulted) break;
                    if (_stampBadPass || _solveBadT >= 0.0)
                        MarchDelta = 1e7;   // R82.11.1/.2: a non-finite
                        // stamp or solve never reached the commit —
                        // route this substep into the retry ladder.
                    // Round-26: a transistor sub-step iterates its own
                    // linearization to convergence BEFORE DetectBurns can
                    // see the transient. The single-shot map first
                    // overshoots — an unphysical −37 V collector on a 5 V
                    // rail — which tripped the 0.25 W burn law on switch-
                    // on and froze the part at 0 V / 0 A (his round-26
                    // BJT failure). Same re-solve pattern as the CC
                    // clamp, gated on having transistors OR diodes: zero
                    // cost for plain R/C/L sheets. Round-16: the diode's
                    // single-shot exponential needs the same march — one
                    // linearization per sub-step walks ~nv at a time from
                    // the first-step open (10 V) down to the knee, so a
                    // short fixture would read mid-descent; inside the
                    // loop it lands in a couple of passes.
                    _marchConv = true;
                    // Round-67 fix: _ops join the gate — StampOpamp
                    // linearizes from the last solve (Volts), so
                    // single-shot it limit-cycles (OP-C read 22.0 V
                    // on a 12.5 V rail limit) instead of converging.
                    if (_qs.Count > 0 || _ds.Count > 0 || _ms.Count > 0
                        || _gs.Count > 0 || _ts.Count > 0 || _xs.Count > 0
                        || _ops.Count > 0 || SheetHasIsolatedRegMarch()
                        || _optos.Count > 0 || PositiveAdjustableRegMarch())   // round-82: reg/opto Norton
                        // stamps linearize from the last solve too —
                        // single-shot RG-O read 3.74 V where the march
                        // solves settle at 4.845.
                    {
                        bool limPending = false;   // R87: CC clamp tripped on the last march pass
                        for (int n = 0; n < 14; n++)
                        {
                            double delta = 0.0;
                            _mTopV1 = _mTopV2 = _mTopV3 = 0.0;
                            _limEngaged = false;
                            Array.Clear(a, 0, a.Length);
                            Array.Clear(b, 0, b.Length);
                            _lastX = x;   // StampBjt linearizes from the fresh solve
                            bool rgDbg = _rgTraceOn && _rgTraceN < 60 && TimeSeconds >= _rgT0;
                            if (rgDbg) RgSnapPre();
                            long phStX = phSample ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                            Stamp(a, b, hStep);
                            if (phSample) _phStampAcc += System.Diagnostics.Stopwatch.GetTimestamp() - phStX;
                            if (rgDbg)
                            {
                                RgSnapDiff(n, hStep);
                                RgDiffMatrix(a, b, total, n, hStep);
                                if (_rgRowEnv == "lk")
                                {
                                    for (int rk = 0; rk < total; rk++)
                                    {
                                        if (rk != 35 && rk != 36 && rk != 37 && rk != 38 && rk != 39 && rk != 40 && rk != 41 && rk != 47) continue;
                                        var sql = new System.Text.StringBuilder("LKR n=" + n + " r" + rk + " b=" + b[rk].ToString("G6", CultureInfo.InvariantCulture) + " x=" + x[rk].ToString("G7", CultureInfo.InvariantCulture));
                                        for (int cj = 0; cj < total; cj++)
                                        {
                                            if (a[rk, cj] == 0.0) continue;
                                            sql.Append(" c").Append(cj).Append('(').Append(RowName(cj)).Append(")=").Append(a[rk, cj].ToString("G4", CultureInfo.InvariantCulture));
                                        }
                                        Console.Error.WriteLine(sql.ToString());
                                    }
                                }
                                else if (!string.IsNullOrEmpty(_rgRowEnv))
                                {
                                    int rrq = int.Parse(_rgRowEnv, CultureInfo.InvariantCulture);
                                    // dump several rows in ONE run (same noise seed)
                                    if (rrq < 0)
                                    {
                                        for (int rk = 30; rk < total; rk++)
                                        {
                                            if (b[rk] == 0.0) { continue; }
                                            var sq2 = new System.Text.StringBuilder("ROWM " + rk + "(" + RowName(rk) + ") b=" + b[rk].ToString("G6", CultureInfo.InvariantCulture));
                                            for (int cj = 0; cj < total; cj++)
                                            {
                                                if (a[rk, cj] == 0.0) continue;
                                                sq2.Append(" c").Append(cj).Append('=').Append(a[rk, cj].ToString("G4", CultureInfo.InvariantCulture));
                                            }
                                            Console.Error.WriteLine(sq2.ToString());
                                        }
                                    }
                                    var sbq = new System.Text.StringBuilder("ROW " + rrq + " b=" + b[rrq].ToString("G6", CultureInfo.InvariantCulture));
                                    for (int cj = 0; cj < total; cj++)
                                    {
                                        if (a[rrq, cj] == 0.0) continue;
                                        sbq.Append(" c").Append(cj).Append('(').Append(RowName(cj)).Append(")=")
                                            .Append(a[rrq, cj].ToString("G4", CultureInfo.InvariantCulture));
                                    }
                                    Console.Error.WriteLine(sbq.ToString());
                                    for (int wi = 0; wi < _wires.Count; wi++)
                                        for (int si = 0; si < _wires[wi].Subs.Count; si++)
                                            if (RowOf(_wires[wi].Subs[si].A) == rrq || RowOf(_wires[wi].Subs[si].B) == rrq)
                                                Console.Error.WriteLine("  WIRE " + _wires[wi].WireId + "." + si + " A=" + RowOf(_wires[wi].Subs[si].A) + " B=" + RowOf(_wires[wi].Subs[si].B) + " L=" + _wires[wi].Subs[si].LengthMm + " Cw=" + _wires[wi].Subs[si].CwF + " Lw=" + _wires[wi].Subs[si].LwH + " Ip=" + _wires[wi].Subs[si].IPrev);
                                    for (int ri = 0; ri < _rs.Count; ri++)
                                        if (RowOf(_rs[ri].A) == rrq || RowOf(_rs[ri].B) == rrq)
                                            Console.Error.WriteLine("  RES " + ri + " A=" + RowOf(_rs[ri].A) + " B=" + RowOf(_rs[ri].B) + " Ohm=" + _rs[ri].Ohm + " CpF=" + _rs[ri].CpF + " LsH=" + _rs[ri].LsH + " N0=" + _rs[ri].NoiseS0 + " Ip=" + _rs[ri].IPrev);
                                    for (int ci = 0; ci < _cs.Count; ci++)
                                        if (RowOf(_cs[ci].A) == rrq || RowOf(_cs[ci].B) == rrq)
                                            Console.Error.WriteLine("  CAP " + ci + " A=" + RowOf(_cs[ci].A) + " B=" + RowOf(_cs[ci].B) + " F=" + _cs[ci].Farad + " Vp=" + _cs[ci].Vprev + " Ip=" + _cs[ci].Iprev);
                                    for (int oi = 0; oi < _optos.Count; oi++)
                                        Console.Error.WriteLine("  OPTO " + oi + " A=" + RowOf(_optos[oi].A) + " K=" + RowOf(_optos[oi].K) + " C=" + RowOf(_optos[oi].C) + " E=" + RowOf(_optos[oi].E));
                                    for (int ri = 0; ri < _regs.Count; ri++)
                                        Console.Error.WriteLine("  REG " + ri + " In=" + RowSafe(_regs[ri].In) + " Out=" + RowSafe(_regs[ri].Out) + " Adj=" + RowSafe(_regs[ri].Adj) + " Gnd=" + RowSafe(_regs[ri].Gnd) + " Cs=" + RowSafe(_regs[ri].Cs) + " Comp=" + RowSafe(_regs[ri].CompPin) + " G=" + _regs[ri].StampG.ToString("G4", CultureInfo.InvariantCulture) + " H=" + _regs[ri].StampHist.ToString("G4", CultureInfo.InvariantCulture));
                                }
                                if (_stampBadPass)
                                    Console.Error.WriteLine("RGD n=" + n + " BADPASS matBadN=" + _matBadN
                                        + " where=" + _matBadWhere + " row=" + _matBadRow
                                        + " val=" + _matBadVal.ToString("G4", CultureInfo.InvariantCulture)
                                        + " dev=" + _matBadFirstDev);
                            }
                            int stampChkMarch = FusedStampCheck(a, b,
                                total, _matPrev, x, "march", hStep);
                            if (stampChkMarch == 2)
                                break;   // R82.11.1: abandon this pass;
                                         // the commit gate routes below.
                            // Round-37: same reuse as the main pass — a
                            // converged linearization repeats its matrix.
                            if (stampChkMarch == 1)
                            {
                                lu.SetMatrixTrusted(a);
                                try
                                {
                                    long phFaX = phSample ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                                    FactorCalls++;
                                    lu.Factor();
                                    if (phSample) _phFactorAcc += System.Diagnostics.Stopwatch.GetTimestamp() - phFaX;
                                }
                                catch (SingularMatrixException)
                                {
                                    // R82.11.6: a singular FACTORIZATION
                                    // during a march pass is a divergence
                                    // symptom (RG-R: finite values to
                                    // 1e11, then pivot collapse killed
                                    // the whole run) — abandon the PASS
                                    // and let the ladder retry/hold;
                                    // the MAIN solve's singular still
                                    // faults the run honestly.
                                    _marchSingN++;
                                    MarchDelta = 1e7;
                                    break;
                                }
                                SaveFactoredMatrix(lu, total);
                            }
                            else LastStepFactorSkips++;
                            SolveCount++;
                            if (!lu.IsFactored || lu.Failure != SolveFailure.None)
                            {
                                // R82.11.6: march-pass containment (see
                                // the Factor catch above).
                                _marchSingN++;
                                MarchDelta = 1e7;
                                break;
                            }
                            long phSoX = phSample ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                            double[] again = lu.Solve(b, againBuf);
                            if (phSample) _phSolveAcc += System.Diagnostics.Stopwatch.GetTimestamp() - phSoX;
                            if (again == null)
                            {
                                // R82.11.6: march-pass containment.
                                _marchSingN++;
                                MarchDelta = 1e7;
                                break;
                            }
                            if (rgDbg && _rgKclOn
                                && _optos.Count > 0 && _regs.Count > 1)
                            {
                                ElOpto oo = _optos[0];
                                ElReg rrq2 = _regs[1];
                                double vA = Volts(oo.A), vK = Volts(oo.K);
                                double iLed = oo.StampGled * (vA - vK) - oo.StampHistLed;
                                double iTl = 1e-6 * (Volts(rrq2.In) - Volts(rrq2.Out));
                                double nA = 0.0;
                                int rA = RowOf(oo.A), rK = RowOf(oo.K);
                                for (int ci = 0; ci < _cs.Count; ci++) { }
                                Console.Error.WriteLine("KCL n=" + n + " vA=" + vA.ToString("G8", CultureInfo.InvariantCulture)
                                    + " vK=" + vK.ToString("G8", CultureInfo.InvariantCulture)
                                    + " gled=" + oo.StampGled.ToString("G8", CultureInfo.InvariantCulture)
                                    + " v0=" + (oo.StampHistLed / oo.StampGled).ToString("G8", CultureInfo.InvariantCulture)
                                    + " iLed=" + iLed.ToString("G6", CultureInfo.InvariantCulture)
                                    + " iTl=" + iTl.ToString("G6", CultureInfo.InvariantCulture)
                                    + " bA=" + b[rA].ToString("G6", CultureInfo.InvariantCulture)
                                    + " bK=" + b[rK].ToString("G6", CultureInfo.InvariantCulture)
                                    + " v35=" + Volts(rrq2.In).ToString("G9", CultureInfo.InvariantCulture)
                                    + " b35=" + b[RowOf(rrq2.In)].ToString("G6", CultureInfo.InvariantCulture)
                                    + " b38=" + b[RowOf(oo.A)].ToString("G6", CultureInfo.InvariantCulture)
                                    + " b39=" + b[RowOf(oo.K)].ToString("G6", CultureInfo.InvariantCulture)
                                    + " vdSt=" + oo.StampVd.ToString("G9", CultureInfo.InvariantCulture)
                                    + " dVd=" + (vA - vK).ToString("G9", CultureInfo.InvariantCulture)
                                    + " v37=" + Volts(rrq2.Out).ToString("G9", CultureInfo.InvariantCulture)
                                    + " b37=" + b[RowOf(rrq2.Out)].ToString("G6", CultureInfo.InvariantCulture)
                                    + " b47=" + b[RowOf(_vertices[_vertices.Count - 1].Net)].ToString("G6", CultureInfo.InvariantCulture));
                            }
                            if (rgDbg)
                            {
                                double resMax = 0.0; int resRow = -1;
                                for (int ri2 = 0; ri2 < total; ri2++)
                                {
                                    double acc = 0.0;
                                    for (int cj = 0; cj < total; cj++) acc += a[ri2, cj] * again[cj];
                                    double rr2 = Math.Abs(acc - b[ri2]);
                                    if (rr2 > resMax) { resMax = rr2; resRow = ri2; }
                                }
                                Console.Error.WriteLine("RGRES n=" + n + " max=" + resMax.ToString("G4", CultureInfo.InvariantCulture)
                                    + " row=" + resRow + "(" + RowName(resRow) + ") x=" + x[resRow].ToString("G6", CultureInfo.InvariantCulture)
                                    + " again=" + again[resRow].ToString("G6", CultureInfo.InvariantCulture)
                                    + " b=" + b[resRow].ToString("G4", CultureInfo.InvariantCulture)
                                    + " d=" + (again[resRow] - x[resRow]).ToString("G4", CultureInfo.InvariantCulture));
                                if (n >= 5)
                                {
                                    // stamp-level diff vs previous pass
                                    RgSnapDiff(n, hStep, true);
                                }
                            }
                            for (int k = 0; k < total; k++)
                            {
                                double d = Math.Abs(again[k] - x[k]);
                                if (d > delta) delta = d;
                                // R82.11.6 (owner D2): the pass's top-3
                                // delta rows — the cycling rows name the
                                // limit cycle's devices.
                                if (d > _mTopV1)
                                {
                                    _mTopV3 = _mTopV2; _mTopR3 = _mTopR2;
                                    _mTopV2 = _mTopV1; _mTopR2 = _mTopR1;
                                    _mTopV1 = d; _mTopR1 = k;
                                }
                                else if (d > _mTopV2)
                                {
                                    _mTopV3 = _mTopV2; _mTopR3 = _mTopR2;
                                    _mTopV2 = d; _mTopR2 = k;
                                }
                                else if (d > _mTopV3)
                                {
                                    _mTopV3 = d; _mTopR3 = k;
                                }
                            }
                            // R82.11.8: the top row's before/after on
                            // the FINAL pass — a period-2 flip reads
                            // directly (a -> b with |a-b| = the swing).
                            if (_mTopR1 >= 0 && _mTopR1 < total)
                            {
                                _mFlipA = x[_mTopR1];
                                _mFlipB = again[_mTopR1];
                            }
                            Array.Copy(again, x, total);
                            MarchIters = n + 1;
                            MarchDelta = delta;
                            // Round-65.1b: a pass that linearized at a
                            // limited voltage can return its input
                            // unchanged (delta=0) before the walk
                            // engages — never break on it.
                            // R82.11.9 (local): the march is a
                            // fixed-point iteration on lagged
                            // device histories (transformer/cap/
                            // controller), not a full Newton Jacobian.
                            // On the isolated loop its contraction is
                            // ~0.97/pass (RG-S: 5e-6 V on U2.k after
                            // 14 passes) — 1e-7 asked for ~130 passes
                            // and drove the retry ladder to 181k
                            // retries in 4 ms. 1e-5 V is 1e-6 relative
                            // on a 12 V rail, far below model error.
                            // R87: re-check the CC clamp on the march solution --
                            // a fresh trip forces another pass (the clamp row is
                            // stamped sticky), never a converged commit over-limit.
                            limPending = ApplyCurrentLimits(x);
                            // 2027-01-10: never break onto a diode
                            // stamp extrapolated amps past its
                            // linearization point (see
                            // DiodeConsistencyReset).
                            if (delta < 1e-5 && !_limEngaged
                                && !limPending
                                && DiodeConsistencyReset())
                                limPending = true;
                            if (delta < 1e-5 && !_limEngaged && !limPending) break;
                            if (_rgTraceOn
                                && _rgTraceN < 60 && TimeSeconds >= _rgT0)
                            {
                                _rgTraceN++;
                                Console.Error.WriteLine("TR t=" + TimeSeconds.ToString("G6", CultureInfo.InvariantCulture)
                                    + " hs=" + hStep.ToString("G3", CultureInfo.InvariantCulture)
                                    + " n=" + n + " d=" + delta.ToString("G3", CultureInfo.InvariantCulture)
                                    + " lim=" + (_limEngaged ? 1 : 0)
                                    + " top=r" + _mTopR1 + ":" + _mTopV1.ToString("G3", CultureInfo.InvariantCulture)
                                    + "(" + RowName(_mTopR1) + ") r" + _mTopR2 + ":" + _mTopV2.ToString("G3", CultureInfo.InvariantCulture)
                                    + "(" + RowName(_mTopR2) + ")"
                                    + " sec=" + RowVolt(_mTopR1).ToString("G6", CultureInfo.InvariantCulture)
                                    + " m1d=" + RowVolt(11).ToString("G6", CultureInfo.InvariantCulture)
                                    + " p1=" + RowVolt(17).ToString("G6", CultureInfo.InvariantCulture)
                                    + " d1a=" + RowVolt(21).ToString("G6", CultureInfo.InvariantCulture)
                                    + " r30=" + RowVolt(30).ToString("G6", CultureInfo.InvariantCulture)
                                    + " |d: ");
                                for (int di = 0; di < _ds.Count; di++)
                                {
                                    ElD dd0 = _ds[di];
                                    Console.Error.Write("d" + di + "[v=" + (Volts(dd0.A) - Volts(dd0.K)).ToString("G5", CultureInfo.InvariantCulture)
                                        + " vdL=" + dd0.VdLin.ToString("G5", CultureInfo.InvariantCulture)
                                        + " g=" + dd0.LastG.ToString("G4", CultureInfo.InvariantCulture)
                                        + " vp=" + dd0.Vprev.ToString("G5", CultureInfo.InvariantCulture)
                                        + "] ");
                                }
                                Console.Error.Write("|x: ");
                                for (int xi = 0; xi < _xfs.Count; xi++)
                                {
                                    ElXf xx = _xfs[xi];
                                    Console.Error.Write("x" + xi + "[imp=" + xx.Imp.ToString("G5", CultureInfo.InvariantCulture)
                                        + " i1=" + xx.I1Prev.ToString("G5", CultureInfo.InvariantCulture)
                                        + " i2=" + xx.I2Prev.ToString("G5", CultureInfo.InvariantCulture)
                                        + " vp1=" + xx.Vp1Prev.ToString("G5", CultureInfo.InvariantCulture)
                                        + " vp2=" + xx.Vp2Prev.ToString("G5", CultureInfo.InvariantCulture) + "] ");
                                }
                                Console.Error.Write("|c: ");
                                for (int ci = 0; ci < _cs.Count; ci++)
                                {
                                    ElC cc0 = _cs[ci];
                                    Console.Error.Write("c" + ci + "[v=" + (Volts(cc0.A) - Volts(cc0.B)).ToString("G5", CultureInfo.InvariantCulture)
                                        + " r" + RowOf(cc0.A) + "/" + RowOf(cc0.B)
                                        + " vp=" + cc0.Vprev.ToString("G5", CultureInfo.InvariantCulture) + "] ");
                                }
                                Console.Error.Write("|reg: ");
                                for (int ri = 0; ri < _regs.Count; ri++)
                                {
                                    ElReg rr0 = _regs[ri];
                                    Console.Error.Write("r" + ri + "[cls=" + (rr0.Comp != null ? rr0.Comp.RegTopologyClass : -1)
                                        + " in=" + Volts(rr0.In).ToString("G5", CultureInfo.InvariantCulture)
                                        + " out=" + Volts(rr0.Out).ToString("G5", CultureInfo.InvariantCulture)
                                        + " adj=" + Volts(rr0.Adj).ToString("G5", CultureInfo.InvariantCulture)
                                        + " g=" + rr0.StampG.ToString("G4", CultureInfo.InvariantCulture)
                                        + " hist=" + rr0.StampHist.ToString("G5", CultureInfo.InvariantCulture) + "] ");
                                }
                                Console.Error.Write("|st: ");
                                for (int di = 0; di < _ds.Count; di++)
                                {
                                    ElD dd1 = _ds[di];
                                    Console.Error.Write("d" + di + "[gs=" + dd1.GStamp.ToString("G5", CultureInfo.InvariantCulture)
                                        + " ieq=" + dd1.IeqStamp.ToString("G5", CultureInfo.InvariantCulture)
                                        + " gl=" + dd1.LastGleak.ToString("G5", CultureInfo.InvariantCulture)
                                        + " i=" + dd1.LastI.ToString("G5", CultureInfo.InvariantCulture) + "] ");
                                }
                                for (int oi = 0; oi < _optos.Count; oi++)
                                {
                                    ElOpto oo1 = _optos[oi];
                                    Console.Error.Write("o" + oi + "[gled=" + oo1.StampGled.ToString("G5", CultureInfo.InvariantCulture)
                                        + " hled=" + oo1.StampHistLed.ToString("G5", CultureInfo.InvariantCulture)
                                        + " go=" + oo1.StampGo.ToString("G5", CultureInfo.InvariantCulture)
                                        + " ho=" + oo1.StampHistO.ToString("G5", CultureInfo.InvariantCulture)
                                        + " vd=" + (Volts(oo1.A) - Volts(oo1.K)).ToString("G5", CultureInfo.InvariantCulture)
                                        + " vce=" + (Volts(oo1.C) - Volts(oo1.E)).ToString("G5", CultureInfo.InvariantCulture) + "] ");
                                }
                                for (int mi = 0; mi < _ms.Count; mi++)
                                {
                                    ElM mm1 = _ms[mi];
                                    Console.Error.Write("m" + mi + "[vds=" + (Volts(mm1.D) - Volts(mm1.S)).ToString("G5", CultureInfo.InvariantCulture)
                                        + " vgs=" + (Volts(mm1.G) - Volts(mm1.S)).ToString("G5", CultureInfo.InvariantCulture) + "] ");
                                }
                                for (int ri = 0; ri < _regs.Count; ri++)
                                {
                                    ElReg rr1 = _regs[ri];
                                    Console.Error.Write("r" + ri + "[gs=" + rr1.StampG.ToString("G5", CultureInfo.InvariantCulture)
                                        + " h=" + rr1.StampHist.ToString("G5", CultureInfo.InvariantCulture)
                                        + " gin=" + rr1.StampGin.ToString("G5", CultureInfo.InvariantCulture) + "] ");
                                }
                                Console.Error.Write("|n: ");
                                int[] probeRows = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46, 47, 48, 49, 50, 51, 52, 53, 54, 55 };
                                for (int pi = 0; pi < probeRows.Length; pi++)
                                {
                                    int pr = probeRows[pi];
                                    Console.Error.Write("r" + pr + "=" + RowVolt(pr).ToString("G5", CultureInfo.InvariantCulture)
                                        + "(" + RowName(pr) + ") ");
                                }
                                Console.Error.WriteLine();
                            }
                        }
                        // Round-54b: keep the old (hStep == h) gate here —
                        // the nonlinear march re-stamps `a` and factors
                        // `lu`, so a clip pass must not advertise itself
                        // as fast-path-valid for _clipLu.
                        _matValid = hStep == h;
                        _matH = hStep;
                        _stampAge = 0;
                        // Round-65.2: the convergence witness for the
                        // burn/thermal gates (the loop breaks exactly
                        // on this condition; a 14-pass exhaustion
                        // leaves delta or the limiter engaged set).
                        _marchConv = MarchDelta < 1e-5 && !_limEngaged && !limPending;
                        // R82.7.5: lifetime march witnesses — a substep that
                        // ends unconverged COMMITS its last iterate; the
                        // count says how often garbage enters the state.
                        if (!_marchConv)
                        {
                            _marchBadN++;
                            if (MarchDelta > _marchMaxD) _marchMaxD = MarchDelta;
                            if (_mTopR1 >= 0 && _mTopV1 > 1e-6
                                && _mTopDev.Length == 0)
                                _mTopDev = BadDeviceScan(_mTopR1, -1);
                            if (_rgFtraceOn && _rgFailN < 60)
                            {
                                _rgFailN++;
                                Console.Error.WriteLine("FAIL t=" + TimeSeconds.ToString("G7", CultureInfo.InvariantCulture)
                                    + " h=" + hStep.ToString("G3", CultureInfo.InvariantCulture)
                                    + " it=" + MarchIters + " d=" + MarchDelta.ToString("G4", CultureInfo.InvariantCulture)
                                    + " lim=" + (_limEngaged ? 1 : 0)
                                    + " top=r" + _mTopR1 + "(" + RowName(_mTopR1) + "):" + _mTopV1.ToString("G4", CultureInfo.InvariantCulture)
                                    + " v=" + RowVolt(_mTopR1).ToString("G5", CultureInfo.InvariantCulture)
                                    + " comp=" + RowVolt(11).ToString("G5", CultureInfo.InvariantCulture)
                                    + " gate=" + RowVolt(9).ToString("G5", CultureInfo.InvariantCulture)
                                    + " cs=" + RowVolt(10).ToString("G5", CultureInfo.InvariantCulture)
                                    + " out=" + RowVolt(25).ToString("G5", CultureInfo.InvariantCulture)
                                    + " lk=" + RowVolt(39).ToString("G5", CultureInfo.InvariantCulture)
                                    + " aled=" + RowVolt(38).ToString("G5", CultureInfo.InvariantCulture)
                                    + " ref=" + RowVolt(36).ToString("G5", CultureInfo.InvariantCulture)
                                    + " u2k=" + RowVolt(35).ToString("G5", CultureInfo.InvariantCulture)
                                    + " u2a=" + RowVolt(37).ToString("G5", CultureInfo.InvariantCulture)
                                    + " d=" + RowVolt(12).ToString("G5", CultureInfo.InvariantCulture)
                                    + " opto[gl=" + (_optos.Count > 0 ? _optos[0].StampGled.ToString("G4", CultureInfo.InvariantCulture) : "-")
                                    + " hl=" + (_optos.Count > 0 ? _optos[0].StampHistLed.ToString("G4", CultureInfo.InvariantCulture) : "-")
                                    + " go=" + (_optos.Count > 0 ? _optos[0].StampGo.ToString("G4", CultureInfo.InvariantCulture) : "-")
                                    + " ho=" + (_optos.Count > 0 ? _optos[0].StampHistO.ToString("G4", CultureInfo.InvariantCulture) : "-") + "]"
                                    + " u2[g=" + (_regs.Count > 1 ? _regs[1].StampG.ToString("G4", CultureInfo.InvariantCulture) : "-")
                                    + " h=" + (_regs.Count > 1 ? _regs[1].StampHist.ToString("G4", CultureInfo.InvariantCulture) : "-")
                                    + " vce=" + (_optos.Count > 0 ? (RowVolt(40) - RowVolt(41)).ToString("G5", CultureInfo.InvariantCulture) : "-") + "]");
                            }
                        }
                    }
                    phC = phSample
                        ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                    if (Faulted) break;
                    // Round-31: honest solve residual over the exact
                    // (a, b) the last lu.Solve faced. ~0 ⇒ the committed
                    // voltages ARE that solve's output; large ⇒ the x
                    // pipeline lost sync with the stamp.
                    // Round-36: computed on the FINAL sub-step only — the
                    // dump reads _lastResid after Step() returns, so the
                    // post-Step value is identical while ~15k sub-step
                    // n² passes/tick disappear (a 1 MS/s bench). _lastA/
                    // _lastB still refresh every sub-step (references).
                    _lastA = a;
                    _lastB = b;
                    // R82.7.5: lifetime solved-node range (cheap scan; a
                    // wild iterate leaves its fingerprint here even when
                    // the march "converged" onto a bogus fixed point).
                    for (int k = 0; k < total; k++)
                    {
                        if (x[k] < _minNodeV) _minNodeV = x[k];
                        if (x[k] > _maxNodeV) _maxNodeV = x[k];
                    }
                    // R82.8 (owner root B): a march that ENDS diverged
                    // used to commit its last iterate anyway — the RG
                    // sheets polluted xfmr flux and cap histories with
                    // +-600 V garbage on ~100% of substeps (mBadN
                    // 102440) and never built an output. Keep the prior
                    // state instead (time still advances); NOT gated on
                    // _marchConv — a limiter-engaged pass is the NORMAL
                    // constrained solution for diode sheets, and gating
                    // on it would freeze SW-A.
                    if (MarchDelta < 1e-5)
                    {
                        { int pbH = MarchIters; if (pbH < 0) pbH = 0; if (pbH > 15) pbH = 15; _passHist[pbH]++; }
                        CommitHistory(x, hStep);
                        AdvanceThermal(hStep);
                        AdvanceComponentThermals(hStep);
                        CommitOpamps(hStep);
                        CommitReg(hStep);
                        CommitOpto(hStep);
                        CommitRelay(hStep);
                        // R82.11 (owner bug 3): this piece is banked;
                        // the remaining span (if any) solves next as
                        // its own piece.
                        advTotal += hStep;
                        spanLeft -= hStep;
                        _retryN = 0;
                        walkSnap = WalkSnapshot();
                        if (spanLeft < h * 1e-4) committed = true;
                        else hStep = spanLeft;
                    }
                    else if (_retryN < 3)
                    {
                        // R82.8.1 (owner fix 3, ACTIVATED by the owner's own
                        // criterion: cSkip stayed at 4.7% (>1%) after fixes
                        // 1+2 — the edge damped commits destroy the
                        // volt-second accumulation and pin the primary at
                        // the spike level, so no energy ever transfers).
                        // Retry the SAME substep at half the step from the
                        // pre-substep state; time does NOT advance; the
                        // remaining span is covered by following substeps.
                        _retryN++;
                        _retryTotalN++;
                        Array.Copy(_stepPrev, x, total);
                        hStep *= 0.5;
                    }
                    else
                    {
                        // R82.8.1 (owner fix 4): the last-resort fallback —
                        // commit the DAMPED iterate (halfway toward the
                        // pre-substep state) instead of freezing the state
                        // while the clock marches on; CommitHistory's
                        // _lastX alias then makes every downstream read
                        // consistent. The h/2 retry ladder stays deferred:
                        // fixes 1-3 remove the cause for the known gates;
                        // if any sheet still shows cSkip growth, the
                        // retry ladder lands next.
                        for (int k = 0; k < total; k++)
                            _stepDamp[k] = 0.5 * (_stepPrev[k] + x[k]);
                        { int pbH = MarchIters; if (pbH < 0) pbH = 0; if (pbH > 15) pbH = 15; _passHist[pbH]++; }
                        CommitHistory(_stepDamp, hStep);
                        AdvanceThermal(hStep);
                        AdvanceComponentThermals(hStep);
                        CommitOpamps(hStep);
                        CommitReg(hStep);
                        CommitOpto(hStep);
                        CommitRelay(hStep);
                        // R82.11.8: the commit re-integrated the
                        // transformer history from the damped
                        // (diverged) iterate — put the flux back to
                        // the last GOOD committed point.
                        XfmrRestore(walkSnap);
                        Array.Copy(_stepDamp, x, total);
                        _commitSkipN++;
                        advTotal += hStep;
                        spanLeft -= hStep;
                        _retryN = 0;
                        walkSnap = WalkSnapshot();
                        if (spanLeft < h * 1e-4) committed = true;
                        else hStep = spanLeft;
                    }
                }
                _retryN = 0;
                if (!committed && !Faulted)
                {
                    // R82.11: the piece guard exhausted (12 attempts)
                    // — cover the remaining span honestly and move on.
                    _passHist[15]++;
                    CommitHistory(x, spanLeft);
                    XfmrRestore(walkSnap);   // R82.11.8: flux continuity
                    advTotal += spanLeft;
                    _commitSkipN++;
                    committed = true;
                }
                if (!committed)
                {
                    // Faulted mid-retry: stop this Step cleanly.
                    break;
                }
                hStep = advTotal;   // the tail's clock/burn accounting
                // R82.11.6 (owner D1): the commit-time divergence
                // witness — matBad/solBad stay 0 when the divergence is
                // FINITE (RG-R: nodes to 2.5e11), so scan the committed
                // state itself; the first hit names its device.
                {
                    int cbRow = -1;
                    double cbVal = 0.0;
                    bool cbBad = false;
                    for (int k = 0; k < total; k++)
                    {
                        double v = x[k];
                        if (!double.IsFinite(v) || Math.Abs(v) > 1e9)
                        {
                            cbBad = true;
                            if (Math.Abs(v) > Math.Abs(cbVal))
                            {
                                cbVal = v; cbRow = k;
                            }
                        }
                    }
                    if (cbBad)
                    {
                        _commitBadN++;
                        if (_matBadFirstT < 0.0)
                        {
                            _matBadFirstT = TimeSeconds;
                            _matBadFirstH = advTotal;
                            _matBadFirstRow = cbRow;
                            _matBadFirstVal = cbVal;
                            _matBadFirstDev = "commit "
                                + BadDeviceScan(cbRow, -1);
                        }
                    }
                }

                long phS = phSample
                    ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                // Round-44f: burn law time-batched — the EMA/hold
                // windows are milliseconds, so a 1 ms cadence (plus
                // a flush at every Step end, which keeps the
                // single-sub-step self-tests bit-identical) replaces
                // the per-sub-step full component scan.
                _burnPendingH += hStep;
                if (_burnPendingH >= 1e-3)
                {
                    DetectBurns(_burnPendingH);
                    _burnPendingH = 0.0;
                    if (_pendingBurned.Count > 0
                        || _pendingBroken.Count > 0)
                        _matValid = false;
                }
                long phB2 = phSample
                    ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                TimeSeconds += hStep;
                step++;
                LastStepDone = step > 2147483647L
                    ? 2147483647 : (int)step;
                Action<double, double, double, double> trace = ProbeTrace;
                PowerLabProbeSampler ps = ProbeSampler;
                double pv1 = 0.0, pv2 = 0.0, pv3 = 0.0;
                if (trace != null || ps != null)
                {
                    if (_chProbes[0] != null)
                        pv1 = Volts(_chProbes[0].A) - Volts(_chProbes[0].B);
                    if (_chProbes[1] != null)
                        pv2 = Volts(_chProbes[1].A) - Volts(_chProbes[1].B);
                    if (_chProbes[2] != null)
                        pv3 = Volts(_chProbes[2].A) - Volts(_chProbes[2].B);
                }
                if (trace != null)
                {
                    trace(TimeSeconds, pv1, pv2, pv3);
                }
                if (ps != null)
                {
                    // R82.14: the exact k/fs grid — interpolated
                    // between the two bracketing solved states, into
                    // the lock-free SPSC ring (never blocks).
                    ps.Push(TimeSeconds, pv1, pv2, pv3);
                }
                // Round-63: keep this span's samples for a possible
                // skip replay (phase-true copies) — capture is
                // engine-side and EITHER probe path arms it (R82.14).
                if ((trace != null || ps != null)
                    && _skipArmed && !_skipSpanInvalid)
                    SkipCaptureTrace(pv1, pv2, pv3);
                // Round-63: span bookkeeping at the same point
                // every sub-step -- powers accumulate, and each
                // whole-period boundary either snapshots (first),
                // verifies + jumps (second), or restarts (clip).
                if (_skipArmed)
                {
                    if (_skipSpanInvalid)
                    {
                        _skipSpanInvalid = false;
                        _skipHasSnap = false;
                        _skipSpanCount = 0;
                        SkipResetSpanAccum();
                    }
                    else
                    {
                        SkipAccumulatePowers();
                        _skipSpanCount++;
                        if (_skipSpanCount >= _skipL)
                            SkipBoundary(trace, tEndLoop, h);
                    }
                }
                long phD = phSample
                    ? System.Diagnostics.Stopwatch.GetTimestamp() : 0;
                if (phSample) _phN++;
                _phMainAcc += phB - phA;
                _phMarchAcc += phC - phB;
                _phStateAcc += phS - phC;
                _phBurnAcc += phB2 - phS;
                _phProbeAcc += phD - phB2;
            }
            // Round-49: the honest solve residual, once on the
            // FINAL committed solve (moved out of the loop so a
            // clipped last step or an fp-dust snap cannot skip it).
            if (!Faulted)
            {
                _lastResid = 0.0;
                _lastResidRow = -1;
                for (int r = 0; r < total; r++)
                {
                    double acc = 0.0;
                    for (int c = 0; c < total; c++)
                        acc += a[r, c] * x[c];
                    double err = Math.Abs(acc - b[r]);
                    if (err > _lastResid)
                    {
                        _lastResid = err;
                        _lastResidRow = r;
                    }
                }
            }
            // Runtime trace: resistor branch-law consistency at
            // the committed point (plain resistors only — series-L
            // companions legitimately depart from dv = i*R).
            LastResidR = 0.0;
            for (int ri3 = 0; ri3 < _rs.Count; ri3++)
            {
                ElR er3 = _rs[ri3];
                if (er3.LsH > 0.0 || er3.CpF > 0.0 || er3.RelayContact
                    || er3.Comp == null || er3.Comp.Burned)
                    continue;
                double dv3 = Volts(er3.A) - Volts(er3.B);
                double resid3 = Math.Abs(dv3
                    - er3.IPrev * ResEffectiveOhm(er3));
                if (resid3 > LastResidR) LastResidR = resid3;
            }
            if (_burnPendingH > 0.0)
            {
                // Flush so a short Step (the self-tests) still runs
                // its burn check exactly once with the full h.
                long phFa = System.Diagnostics.Stopwatch.GetTimestamp();
                DetectBurns(_burnPendingH);
                _burnPendingH = 0.0;
                if (_pendingBurned.Count > 0
                    || _pendingBroken.Count > 0)
                    _matValid = false;
                _phBurnAcc += System.Diagnostics.Stopwatch.GetTimestamp()
                    - phFa;
            }
            if (_wirePendingH > 0.0)
            {
                RunWireThermals();
                _wirePendingH = 0.0;
            }
            LastStepMs = diagWatch.Elapsed.TotalMilliseconds;
            LastStepMarchMs = Math.Max(0.0,
                LastStepMs - _replayMsAcc);
            // Runtime trace: publish + clear the pass histogram
            // (one small string per Step, never per sub-step).
            {
                var sbH = new System.Text.StringBuilder();
                for (int pbI = 0; pbI < _passHist.Length; pbI++)
                {
                    if (_passHist[pbI] <= 0) continue;
                    if (sbH.Length > 0) sbH.Append(',');
                    sbH.Append(pbI >= 15 ? "14+" : pbI.ToString(
                        System.Globalization.CultureInfo.InvariantCulture));
                    sbH.Append(':');
                    sbH.Append(_passHist[pbI].ToString(
                        System.Globalization.CultureInfo.InvariantCulture));
                }
                LastPassHist = sbH.ToString();
                Array.Clear(_passHist, 0, _passHist.Length);
            }
            {
                long phN = _phN > 0 ? _phN : 1;
                double phScale = 1e6
                    / (System.Diagnostics.Stopwatch.Frequency * (double)phN);
                PhMainUs = _phMainAcc * phScale;
                PhMarchUs = _phMarchAcc * phScale;
                PhStateUs = _phStateAcc * phScale;
                PhBurnUs = _phBurnAcc * phScale;
                PhProbeUs = _phProbeAcc * phScale;
                PhStampUs = _phStampAcc * phScale;
                PhFactorUs = _phFactorAcc * phScale;
                PhSolveUs = _phSolveAcc * phScale;
            }
            RecordSample();
        }

        /// <summary>Round-26: the resistance a passive sees in its
        /// OWN loop — voltage sources killed (shorted through their
        /// Rs), other caps/inductors/current sources left open, every
        /// resistor and probe lead kept. ChooseStep's τ bound needs
        /// this, not minR over all resistors: for an inductor a
        /// smaller resistance means a LARGER τ and a LOOSER bound, so
        /// a 10 Ω RL rise used to take one giant backward-Euler step
        /// (i = 0.50 instead of 0.632) and the saturation fixture
        /// read 0.85 A. Returns +∞ when the terminals have no
        /// resistive path (the caller falls back to minR).</summary>
        private double TheveninOhm(int va, int vb)
        {
            if (_rows <= 0) return double.PositiveInfinity;
            int ra = RowOf(va);
            int rb = RowOf(vb);
            if (ra < 0 && rb < 0) return 0.0;
            // R82.8.1 (owner fix 2): connectivity FIRST, then solve
            // the pair's OWN component. One floating _rs island
            // anywhere made the whole Gmin-less solve singular ->
            // +inf for EVERY pair -> the tau bound fell back to minR
            // and (with steps over the cap) the stretch branch refined
            // h BELOW the physics step (RG ~1.31M substeps at
            // 15.26 ns = the 2335 s section run; SW-C sat at 217.5 ns
            // — the owner's dump: 7.2191e-05 = 1/38k + 0.7pF/15.26ns).
            // A disconnected pair now honestly returns +inf; a
            // connected pair solves its component submatrix with Gmin
            // added just there (dangling stubs inside the component
            // stay regularized; the answer is dominated by real
            // resistors). Also fixes the pre-existing source stamp
            // that fed rs (OHMS) in as SIEMENS.
            int datumN = _rows;
            int[] uf = new int[_rows + 1];
            for (int i = 0; i <= _rows; i++) uf[i] = i;
            int ne = _rs.Count + _vs.Count;
            int[] ea = new int[ne];
            int[] eb = new int[ne];
            double[] eg = new double[ne];
            ne = 0;
            for (int i = 0; i < _rs.Count; i++)
            {
                double r = _rs[i].Ohm;
                int pa = RowOf(_rs[i].A);
                int pb = RowOf(_rs[i].B);
                if (pa < 0 && pb < 0) continue;  // fully floating stub
                ea[ne] = pa < 0 ? datumN : pa;
                eb[ne] = pb < 0 ? datumN : pb;
                eg[ne] = r > 0.0 ? 1.0 / r : 1e12;
                ne++;
            }
            for (int i = 0; i < _vs.Count; i++)
            {
                double rs = _vs[i].RsPos + _vs[i].RsNeg;
                int pa = RowOf(_vs[i].A);
                int pb = RowOf(_vs[i].B);
                if (pa < 0 && pb < 0) continue;
                ea[ne] = pa < 0 ? datumN : pa;
                eb[ne] = pb < 0 ? datumN : pb;
                eg[ne] = rs > 0.0 ? 1.0 / rs : 1e9;
                ne++;
            }
            for (int i = 0; i < ne; i++)
            {
                int xu = UfFind(uf, ea[i]);
                int yu = UfFind(uf, eb[i]);
                if (xu != yu) uf[xu] = yu;
            }
            int raN = ra < 0 ? datumN : ra;
            int rbN = rb < 0 ? datumN : rb;
            if (UfFind(uf, raN) != UfFind(uf, rbN))
                return double.PositiveInfinity;  // no resistive path
            int root = UfFind(uf, raN);
            int m = 0;
            int[] map = new int[_rows];
            for (int i = 0; i < _rows; i++)
            {
                map[i] = -1;
                if (UfFind(uf, i) == root) { map[i] = m; m++; }
            }
            var g = new double[m, m];
            for (int i = 0; i < ne; i++)
            {
                int pa = ea[i] < _rows ? map[ea[i]] : -1;
                int pb = eb[i] < _rows ? map[eb[i]] : -1;
                double gc2 = eg[i];
                if (pa >= 0) g[pa, pa] += gc2;
                if (pb >= 0) g[pb, pb] += gc2;
                if (pa >= 0 && pb >= 0)
                {
                    g[pa, pb] -= gc2;
                    g[pb, pa] -= gc2;
                }
            }
            for (int i = 0; i < m; i++) g[i, i] += GminSiemens;
            var inj = new double[m];
            if (ra >= 0) inj[map[ra]] += 1.0;
            if (rb >= 0) inj[map[rb]] -= 1.0;
            var lu = new DenseLu(m);
            lu.SetMatrix(g);
            try { FactorCalls++; lu.Factor(); }
            catch (SingularMatrixException) { return double.PositiveInfinity; }
            if (!lu.IsFactored || lu.Failure != SolveFailure.None)
                return double.PositiveInfinity;
            double[] sol = lu.Solve(inj);
            if (sol == null) return double.PositiveInfinity;
            double drop = (ra >= 0 ? sol[map[ra]] : 0.0)
                        - (rb >= 0 ? sol[map[rb]] : 0.0);
            return drop > 0.0 && !double.IsInfinity(drop)
                ? drop : double.PositiveInfinity;
        }

        /// <summary>R82.8.1: union-find find with path halving
        /// (the TheveninOhm connectivity pass).</summary>
        private static int UfFind(int[] uf, int i)
        {
            while (uf[i] != i)
            {
                uf[i] = uf[uf[i]];
                i = uf[i];
            }
            return i;
        }

        /// <summary>The sub-step ceiling: the caller's dt, the thermal
        /// cap, tau/20 of the fastest COMPONENT time constant, and
        /// 1/(200 f) of the fastest sine — whichever is smallest
        /// (round-34: the accuracy divisors, always — the phase is
        /// an intrinsic bench property, independent of any scope).</summary>
        /// <summary>Round-45: the highest live source frequency —
        /// the quality anchor never stretches h coarser than
        /// 1/(25·f) (25 points/period, envelope-rendered).</summary>
        private double MaxSourceHz()
        {
            double fMax = 0.0;
            for (int i = 0; i < _vs.Count; i++)
            {
                double f = LiveFreq(_vs[i]);
                if (f > fMax) fMax = f;
            }
            for (int i = 0; i < _is.Count; i++)
            {
                double f = LiveFreq(_is[i]);
                if (f > fMax) fMax = f;
            }
            // Round-NN: include active switching regulators so the
            // step-stretching quality laws (Round-60/53c/54d) respect
            // the PWM period. Without this, fMax = 0 for every DC-fed
            // regulator bench, h stretches to dt/cap (≫ the switching
            // period), and the voltage-mode PI loop collapses — the
            // owner-visible "regulator output unstable" fault.
            for (int i = 0; i < _regs.Count; i++)
            {
                var rc = _regs[i].Comp;
                if (rc == null || rc.Burned || rc.RegFswHz <= 0.0) continue;
                if (rc.RegTopologyClass != 2 && rc.RegTopologyClass != 3
                    && rc.RegTopologyClass != 10) continue;
                double fs = _regs[i].FreqScale;
                if (fs < 0.05) fs = 0.05;
                if (fs > 1.0) fs = 1.0;
                double f = rc.RegFswHz * fs;
                if (f > fMax) fMax = f;
            }
            return fMax;
        }

        private double ChooseStep(double dt)
        {
            double h = Math.Min(dt, MaxThermalStepSeconds);
            // Round-34: the ACCURACY bounds always — τ/20 and
            // 1/(200 f), whether or not any scope session exists.
            // The phase at fc must read the honest ~45° as an
            // INTRINSIC property of the bench (the owner verified
            // 45° and demanded no engine↔scope dependency): the
            // display grid is the resample's job, never the
            // solver's. (Round-33 gated these on ScopeGridHz —
            // phase changed with the session; that coupling is
            // gone with the field itself.)
            double tauDiv = 20.0;
            double fDiv = 200.0;
            double minR = double.MaxValue;
            for (int i = 0; i < _rs.Count; i++)
            {
                // Round-66.6: internal device resistances (diode
                // bulk Rs, switch contact, varistor body) are not
                // circuit resistors — letting one set the tau
                // fallback bound strangled the march (owner DIA:
                // LED bulk Rs ~2 ohm -> h~1e-7 -> thousands of
                // substeps per Step; the 25 s guard fired with
                // the cap only at 21 V).
                if (_rs[i].IsGroundTie) continue;
                SchematicComponent rcomp = _rs[i].Comp;
                if (rcomp != null && (rcomp.IsDiode
                    || rcomp.IsVaristor || rcomp.IsSwitch
                    || rcomp.IsBjt || rcomp.IsMosfet
                    || rcomp.IsIgbt || rcomp.IsTriac))
                    continue;
                if (_rs[i].Ohm > 0 && _rs[i].Ohm < minR)
                    minR = _rs[i].Ohm;
            }
            if (minR == double.MaxValue) minR = 1.0;
            for (int i = 0; i < _cs.Count; i++)
            {
                ElC c = _cs[i];
                if (c.Farad <= 0) continue;
                if (c.RthOhm <= 0.0)
                    c.RthOhm = TheveninOhm(c.A, c.B);
                double rC = c.RthOhm > 0.0 && !double.IsInfinity(c.RthOhm)
                    ? c.RthOhm : minR;
                double tau = rC * c.Farad;
                if (tau > 0 && tau / tauDiv < h) h = tau / tauDiv;
            }
            for (int i = 0; i < _ls.Count; i++)
            {
                if (_ls[i].Henry <= 0) continue;
                // Round-25/26: h ≤ τ/4 where τ = L / max(R_th, DCR)
                // — R_th is the winding's OWN loop resistance (round-
                // 26; minR went the wrong way for an inductor: the
                // smallest resistor anywhere is not the resistance in
                // this loop, and a smaller R means a larger τ and a
                // looser bound), and the DCR is always in the path.
                ElL l = _ls[i];
                if (l.RthOhm <= 0.0)
                    l.RthOhm = TheveninOhm(l.A, l.B);
                double rL = l.RthOhm > 0.0 && !double.IsInfinity(l.RthOhm)
                    ? l.RthOhm : minR;
                // Round-64: the tau bound sees the same hot,
                // turn-scaled DCR as the companion (identical
                // at IndRefH = 0 -- the pre-64 fixtures).
                double dcr = IndDcrHot(l);
                if (dcr > rL) rL = dcr;
                double tau = l.Henry / rL;
                if (tau > 0 && tau / tauDiv < h) h = tau / tauDiv;
            }
            for (int i = 0; i < _vs.Count; i++)
            {
                double f = LiveFreq(_vs[i]);
                if (f <= 0) continue;
                double hs = 1.0 / (fDiv * f);
                if (hs < h) h = hs;
            }
            for (int i = 0; i < _is.Count; i++)
            {
                double f = LiveFreq(_is[i]);
                if (f <= 0) continue;
                double hs = 1.0 / (fDiv * f);
                if (hs < h) h = hs;
            }
            // Round-72: a live switching regulator forces the
            // march to resolve its oscillator — 24 steps per
            // effective period (150 kHz -> 278 ns), the same
            // accuracy law the sources obey above. Folded-back
            // frequency (current limit) loosens it in step.
            for (int i = 0; i < _regs.Count; i++)
            {
                SchematicComponent rc = _regs[i].Comp;
                if (rc == null
                    || (rc.RegTopologyClass != 2
                        && rc.RegTopologyClass != 3
                        && rc.RegTopologyClass != 10)
                    || rc.Burned || rc.RegFswHz <= 0.0) continue;
                double fs = _regs[i].FreqScale;
                if (fs < 0.05) fs = 0.05;
                if (fs > 1.0) fs = 1.0;
                double hs = 1.0 / (24.0 * rc.RegFswHz * fs);
                if (hs < h) h = hs;
            }
            // Do not let a numerical floor erase the accuracy bound on
            // short, per-period reference runs.  Long live requests are
            // still bounded by the caller's substep cap and the Round-60
            // quality floor below.
            if (h < 1e-8) h = 1e-8;
            return h;
        }

        /// <summary>The frequency ChooseStep must honour for a
        /// waveform (round-15): the periodic kinds through their
        /// FreqHz (or the live variable override); POISSON resolves
        /// on max(rate, 1/width); SPIKES on max(rate, 1/decay);
        /// WHITE returns 0 — its one-pole scales itself to any
        /// step size (the filter math is exact at every h), so a
        /// 10 MHz corner must not force nano-step solves.</summary>
        private static double WaveLiveFreq(int wave, WaveGen g,
            double freqHz, SchematicComponent comp)
        {
            if (wave == 0) return 0.0;
            if (comp != null && comp.SourceVariable
                && comp.SourceVarFreqHz > 0.0)
                return comp.SourceVarFreqHz;
            switch (wave)
            {
                case 6:
                {
                    double w = g.WidthS > 0.0 ? 1.0 / g.WidthS : 0.0;
                    return Math.Max(freqHz, w);
                }
                case 7:
                    return 0.0;
                case 8:
                {
                    double d = g.SpikeDecayS > 0.0
                        ? 1.0 / g.SpikeDecayS : 0.0;
                    return Math.Max(g.SpikeRateHz, d);
                }
                default:
                    return freqHz;
            }
        }

        private static double LiveFreq(ElV v)
        {
            return WaveLiveFreq(v.Wave, v.G, v.FreqHz, v.Comp);
        }

        private static double LiveFreq(ElI s)
        {
            return WaveLiveFreq(s.Wave, s.G, s.FreqHz, s.Comp);
        }

        private static void ResetWaveGen(WaveGen g)
        {
            if (g == null) return;
            g.NoiseY = 0.0;
            g.NextSpikeT = -1.0;
            g.SpikeStartT = -1.0;
            g.SpikeAmp = 0.0;
        }

        /// <summary>Round-49 (P4): the earliest source/switch
        /// event strictly after t, capped at tMax. Read-only —
        /// peeking a Poisson schedule never advances it. Edges:
        /// square/burst pulse grids, burst envelope boundaries,
        /// poisson arrivals & pulse ends, spike arrivals, variable
        /// sweep steps, switch chatter flips. Continuous kinds
        /// (sine/triangle/saw/white) add nothing.</summary>
        private double NextBreakpoint(double t, double tMax)
        {
            double best = tMax;
            for (int i = 0; i < _vs.Count; i++)
            {
                ElV v = _vs[i];
                best = NextWaveBp(v.G, v.Wave, v.FreqHz, t, best);
                if (v.Comp != null)
                    best = NextSweepBp(v.Comp, t, best);
            }
            for (int i = 0; i < _is.Count; i++)
            {
                ElI s = _is[i];
                best = NextWaveBp(s.G, s.Wave, s.FreqHz, t, best);
                if (s.Comp != null)
                    best = NextSweepBp(s.Comp, t, best);
            }
            for (int i = 0; i < _switchComps.Count; i++)
            {
                SchematicComponent sc = _switchComps[i];
                if (sc.SwitchNextFlipS > t && sc.SwitchNextFlipS < best)
                    best = sc.SwitchNextFlipS;
                if (sc.SwitchBounceEndS > t && sc.SwitchBounceEndS < best)
                    best = sc.SwitchBounceEndS;
            }
            return best > tMax ? tMax : best;
        }

        private static double NextWaveBp(WaveGen g, int wave,
            double freq, double t, double best)
        {
            if (g == null || freq <= 0.0) return best;
            if (wave == 2 || wave == 5)
            {
                double duty = g.DutyPct * 0.01;
                if (duty < 0.0) duty = 0.0;
                if (duty > 1.0) duty = 1.0;
                double n = Math.Floor(t * freq);
                double c1 = (n + duty) / freq;
                double c2 = (n + 1.0) / freq;
                if (c1 <= t) c1 = (n + 1.0 + duty) / freq;
                if (c2 <= t) c2 = (n + 2.0) / freq;
                if (c1 > t && c1 < best) best = c1;
                if (c2 > t && c2 < best) best = c2;
                if (wave == 5)
                {
                    double per = 1.0 / freq;
                    double nn = g.BurstN > 0.0 ? g.BurstN : 4.0;
                    double gap = g.BurstGapS >= 0.0 ? g.BurstGapS : per;
                    double cycle = nn * per + gap;
                    if (cycle > 0.0)
                    {
                        double k = Math.Floor(t / cycle);
                        double cb = (k + 1.0) * cycle;
                        if (cb > t && cb < best) best = cb;
                        double be = k * cycle + nn * per;
                        if (be > t && be < best) best = be;
                    }
                }
                return best;
            }
            if (wave == 6 || wave == 8)
            {
                if (g.NextSpikeT > t && g.NextSpikeT < best)
                    best = g.NextSpikeT;
                if (g.SpikeStartT >= 0.0)
                {
                    double w = g.WidthS > 0.0 ? g.WidthS : 1e-4;
                    double end = g.SpikeStartT + w;
                    if (end > t && end < best) best = end;
                }
                return best;
            }
            return best;
        }

        private static double NextSweepBp(SchematicComponent c,
            double t, double best)
        {
            if (!c.SourceVariable || !c.SourceVarAuto) return best;
            double iv = c.SourceVarIntervalS;
            if (!(iv > 0.0)) return best;
            double cand = (Math.Floor(t / iv) + 1.0) * iv;
            if (cand > t && cand < best) best = cand;
            return best;
        }

        private void ClearLimitFlags()
        {
            // Round-59: clearing a live clamp restores the source's
            // REAL matrix row — invalidate right here (Round-46b's
            // fast-path hole) so every CC sheet can use the fast
            // path while stable instead of being excluded outright.
            bool cleared = false;
            for (int i = 0; i < _vs.Count; i++)
            {
                if (!_vs[i].LimitNow) continue;
                _vs[i].LimitNow = false;
                cleared = true;
            }
            if (cleared) _matValid = false;
        }

        /// <summary>Round-17 CC clamp: any limited voltage source
        /// whose branch current exceeds the setpoint is forced to
        /// i = ±limit on the next solve (row replacement in Stamp).
        /// Returns true when a re-solve is required.</summary>
        private bool ApplyCurrentLimits(double[] x)
        {
            bool changed = false;
            for (int i = 0; i < _vs.Count; i++)
            {
                ElV v = _vs[i];
                if (v.Comp == null || !v.Comp.SourceCurrentLimited
                    || !(v.Comp.SourceCurrentLimitA > 0.0))
                {
                    if (v.LimitNow)
                    {
                        v.LimitNow = false;
                        changed = true;
                    }
                    continue;
                }
                double lim = v.Comp.SourceCurrentLimitA;
                double cur = x[_rows + i];
                if (Math.Abs(cur) > lim * (1.0 + 1e-9))
                {
                    v.LimitNow = true;
                    v.LimitAmp = cur >= 0.0 ? lim : -lim;
                    changed = true;
                }
                // R87: STICKY within the sub-step -- the flag is NOT
                // cleared here any more. Clearing it after the main
                // solve let the march loop below re-stamp the raw
                // voltage law unchecked (owner: -23 A / -120 A on
                // 5 A-limited rails -- every marched sheet bypassed
                // the clamp). ClearLimitFlags resets per attempt.
            }
            return changed;
        }

        // ------------------------------------------------------ stamping

        // 2027-01-10: diode stamp-consistency guard (boost edge
        // artifact). The march can converge (delta < 1e-5) onto a
        // LAGGED Norton companion extrapolated far from its
        // linearization point -- at a switch edge the single-shot
        // solve lands on the previous sub-step's companion and
        // every later pass re-stamps from that same solution, so
        // delta vanishes while the committed branch current
        // violates the junction law by amps (measured on the
        // MT3608 bench: -21 A through the catch diode at forward
        // vd for the first on-substeps, clawing back the output
        // charge every cycle -- AM2 mean 0.22 A vs RMS 4.7 A).
        // Before accepting the break, compare each diode's
        // committed branch current against the junction law at
        // the solution vd (incl. its own cap companion term); on
        // a gross mismatch, reset the walk anchor VdLin to the
        // solution vd (one full Newton step) and march on.
        // Fires only on extrapolation-class errors; consistent
        // stamps (incl. reverse-recovery, where the stamp sits
        // at the solution vd) never trigger.
        private bool DiodeConsistencyReset()
        {
            _dgEvals++;
            bool dirty = false;
            for (int i = 0; i < _ds.Count; i++)
            {
                ElD d = _ds[i];
                if (d.Comp != null && d.Comp.Burned) continue;
                double vd = Volts(d.A) - Volts(d.K);
                double iBranch = d.GStamp * vd - d.IeqStamp;
                double nv = d.LastNv > 0.0 ? d.LastNv : 0.026;
                double isat = d.LastIsat > 0.0 ? d.LastIsat : 1e-12;
                double rdyn = d.Comp != null
                    && d.Comp.DiodeBreakdownR > 1e-6
                    ? d.Comp.DiodeBreakdownR : 5.0;
                double xcap = Math.Log(100.0 / isat);
                if (xcap > 90.0) xcap = 90.0;
                double vcap = xcap * nv;
                double gAtLin = d.LastRegion == 1
                    ? 1.0 / rdyn
                    : isat * Math.Exp(
                        Math.Min(d.VdLin, vcap) / nv) / nv
                        + d.LastGleak;
                double iLaw;
                if (d.LastBv > 0.0 && vd < -d.LastBv)
                {
                    iLaw = -isat + (vd + d.LastBv) / rdyn;
                }
                else
                {
                    double vv = vd > vcap ? vcap : vd;
                    iLaw = isat * (Math.Exp(vv / nv) - 1.0)
                        + d.LastGleak * vd;
                }
                // The stamp's own cap companion (depletion +
                // diffusion) at the solution vd -- recovery
                // currents legitimately carry it.
                iLaw += (d.GStamp - gAtLin) * (vd - d.Vprev);
                double mis = Math.Abs(iBranch - iLaw);
                double off = Math.Abs(vd - d.VdLin);
                if (mis > _dgMaxMis) _dgMaxMis = mis;
                if (off > _dgMaxOff) _dgMaxOff = off;
                if (mis > Math.Max(0.75, 0.35 * Math.Abs(iBranch))
                    && off > 0.05)
                {
                    d.VdLin = vd;
                    dirty = true;
                    _dgFires++;
                }
            }
            return dirty;
        }

        private void Stamp(double[,] a, double[] b, double h)
        {
            // Round-59: one shared 1/sqrt(h) for every resistor's
            // Johnson scale (see NoiseS0) — hoisted out of the
            // per-resistor noise block.
            double invSqrtH = h > 0.0 ? 1.0 / Math.Sqrt(h) : 0.0;
            _noiseState = _noiseSnap;   // round-65.3: one noise draw per sub-step, every stamp alike
            _rgStampNoise = _noiseState;
            // Copper: wire sub-edges at their current temperature.
            for (int w = 0; w < _wires.Count; w++)
            {
                WireEdge edge = _wires[w];
                if (EdgeBroken(edge)) continue;
                double temp = WireTemperatureC(edge);
                for (int s = 0; s < edge.Subs.Count; s++)
                {
                    WireSub sub = edge.Subs[s];
                    // Round-33: the copper law (ρ(T), humidity) is
                    // cached per sub-edge — it was re-evaluated for
                    // every sub-edge on every sub-step and that was
                    // the hot loop under the owner's FPS collapse.
                    // Recompute only when the temperature drifted
                    // more than 0.25 °C (≈0.1 % R).
                    bool fresh = temp == sub.RCachedTempC
                        || Math.Abs(temp - sub.RCachedTempC) <= 0.25;
                    if (!fresh)
                    {
                        sub.RCached = PowerLabWirePhysics.ResistanceOhm(
                            sub.LengthMm, edge.DiameterMils, temp,
                            AmbientHumidityPercent);
                        sub.RCachedTempC = temp;
                    }
                    double r = sub.RCached;
                    if (r <= 0) r = 1e-12;
                    // Round-29 (physics audit): the wire's OWN
                    // parasitics — the round-21 pending RLC cluster,
                    // closed here. A real conductor is an RLC line:
                    // ~1 nH/mm of loop inductance and ~0.1 pF/mm to
                    // its surroundings (PowerLabWirePhysics). Same
                    // backward-Euler companions as the resistor's
                    // series L / body C — at DC (h large) both
                    // collapse to the old pure-R stamp, so every
                    // steady-state meter bar is untouched by
                    // construction; at HF the wire stops being an
                    // ideal short, which is the point.
                    double lw = sub.LwH;
                    double lOverH = lw > 0.0 ? lw / h : 0.0;
                    double gW = 1.0 / (r + lOverH);
                    StampG(a, sub.A, sub.B, gW);
                    if (lOverH > 0.0)
                    {
                        double hist = gW * lOverH * sub.IPrev;
                        AddRhs(b, sub.A, -hist);
                        AddRhs(b, sub.B, hist);
                    }
                    double cw = sub.CwF;
                    if (cw > 0.0)
                    {
                        double gcW = cw / h;
                        StampG(a, sub.A, sub.B, gcW);
                        // Local RG-S fix: frozen pre-substep history
                        // (see PrevVolts) — a live Volts() read here
                        // turns the line capacitance into a lagged
                        // fixed-point mode that stalls the march.
                        double dPrevW = PrevVolts(sub.A) - PrevVolts(sub.B);
                        double injectW = gcW * dPrevW;
                        AddRhs(b, sub.A, injectW);
                        AddRhs(b, sub.B, -injectW);
                    }
                }
            }

            for (int i = 0; i < _rs.Count; i++)
            {
                // A burned resistor is a REAL open — the same live
                // authority wire Broken has (sheet state read every
                // stamp; the run keeps going).
                ElR rr = _rs[i];
                if (rr.Comp != null && rr.Comp.Burned) continue;
                // Round-30: the switch is a CONTACT, not a body.
                // Closed (or welded) stamps the contact resistance
                // with random chatter jitter; an open gap stamps
                // nothing — except the decaying arc residue of a
                // loaded break. Parasitics, TCR and Johnson noise
                // belong to film resistors, not to contacts.
                if (rr.Comp != null && rr.Comp.IsSwitch)
                {
                    // Which slot is this element? Multi-throw parts
                    // carry two contacts (0 = common–A, 1 = common–B);
                    // a welded throw is fused shut whatever the handle
                    // says, the other follows its own chatter state.
                    bool swClosed;
                    if (rr.Comp.SwitchPositions > 1)
                    {
                        swClosed = rr.SwitchSlot == 0
                            ? rr.Comp.SwitchClosed
                            : rr.Comp.SwitchClosedB;
                        if (rr.Comp.SwitchWelded
                            && rr.Comp.SwitchWeldedSlot == rr.SwitchSlot)
                            swClosed = true;
                    }
                    else
                    {
                        swClosed = rr.Comp.SwitchWelded
                            || rr.Comp.SwitchClosed;
                    }
                    if (swClosed)
                    {
                        double cr = rr.Comp.SwitchContactROhm;
                        if (cr <= 0.0) cr = 1e-3;
                        double cg = 1.0 / cr;
                        // Bounce: ±10 % gaussian conductance jitter
                        // per sub-step — the sparking property, live
                        // in the solve, clamped positive.
                        if (rr.Comp.SwitchBounceEndS >= 0.0)
                            cg *= 1.0 + 0.10 * NextGaussian();
                        if (cg < 1e-9) cg = 1e-9;
                        StampG(a, rr.A, rr.B, cg);
                    }
                    else if (rr.Comp.SwitchArcFactor > 1.0)
                    {
                        // The ionized gap of a loaded break still
                        // conducts while open — 20 Ω at factor 2.
                        StampG(a, rr.A, rr.B,
                            (rr.Comp.SwitchArcFactor - 1.0) * 0.05);
                    }
                    continue;
                }
                if (rr.RelayContact)
                {
                    // R83: the relay contact — closed stamps the
                    // contact resistance with the bounce-spark
                    // chatter (±10 % per sub-step, the switch's law);
                    // open stamps NOTHING (an honest air gap).
                    if (rr.RelayClosed)
                    {
                        double crR = rr.RelayRonOhm;
                        if (crR <= 0.0) crR = 1e-3;
                        double cgR = 1.0 / crR;
                        cgR *= 1.0 + 0.10 * NextGaussian();
                        if (cgR < 1e-9) cgR = 1e-9;
                        StampG(a, rr.A, rr.B, cgR);
                    }
                    continue;
                }
                // Run-14: a MOV is not ohmic — stamp the ZnO law as
                // a one-shot companion linearized at the last
                // operating point (the explicit style StampDiode
                // uses): i = g·v + ieq with ieq = i(v₀) − g·v₀.
                // The parallel junction C still stamps (the disc's
                // 300–430 pF); the lead-L companion and the Johnson
                // hiss are linear luxuries a clamping disc doesn't
                // need — documented in docs/power-lab-protection.md.
                if (rr.Comp != null && rr.Comp.IsVaristor)
                {
                    double vd0 = Volts(rr.A) - Volts(rr.B);
                    double iMov, gMov;
                    MovCurrentG(rr.Comp, vd0, out iMov, out gMov);
                    StampG(a, rr.A, rr.B, gMov);
                    double ieqMov = iMov - gMov * vd0;
                    AddRhs(b, rr.A, -ieqMov);
                    AddRhs(b, rr.B, ieqMov);
                    if (rr.CpF > 0.0)
                    {
                        double gc = rr.CpF / h;
                        StampG(a, rr.A, rr.B, gc);
                        // Local RG-S fix: frozen pre-substep history
                        // (see PrevVolts).
                        double dPrevC = PrevVolts(rr.A) - PrevVolts(rr.B);
                        double injectC = gc * dPrevC;
                        AddRhs(b, rr.A, injectC);
                        AddRhs(b, rr.B, -injectC);
                    }
                    continue;
                }
                // Round-52b: the plain-film row also injects the
                // Johnson-Nyquist noise into b and consumes the RNG
                // stream — skipping it made the fast path solve a
                // DIFFERENT system than the full path (the cap
                // current bench caught the divergence). The row runs
                // on every path; its StampG is gated internally.
                // Round-29: the film/wirewound TCR — the matrix sees
                // the HOT value, via the one helper the state commit
                // also uses (the duplicated-math law).
                double r = ResEffectiveOhm(rr);
                if (r <= 0) r = 1e-12;
                // Round-23 series L (leads + body): backward-Euler
                // companion  i = (v + (L/h)·i_prev) / (R + L/h).
                double lOverH = rr.LsH > 0.0 ? rr.LsH / h : 0.0;
                double g = 1.0 / (r + lOverH);
                StampG(a, rr.A, rr.B, g);
                if (lOverH > 0.0)
                {
                    double hist = g * lOverH * rr.IPrev;
                    AddRhs(b, rr.A, -hist);
                    AddRhs(b, rr.B, hist);
                }
                // Round-23 parallel body C — the same companion the
                // capacitor branch uses (g = C/h + history injection).
                if (rr.CpF > 0.0)
                {
                    double gc = rr.CpF / h;
                    StampG(a, rr.A, rr.B, gc);
                    // Local RG-S fix: the body-C companion is a
                    // backward-Euler history, so its charge reads the
                    // state at the PREVIOUS time point (see PrevVolts)
                    // — not the live iterate, which made it a lagged
                    // fixed-point term (0.973/pass on the 10 MΩ bleed)
                    // that stalled the march at delta≈4e-5.
                    double dPrev = PrevVolts(rr.A) - PrevVolts(rr.B);
                    double inject = gc * dPrev;
                    AddRhs(b, rr.A, inject);
                    AddRhs(b, rr.B, -inject);
                }
                // Round-23 Johnson–Nyquist noise (Norton, hot resistor
                // hisses louder): σ_i = sqrt(2 k T / (h R)) with the
                // body temperature — physically in, harmless at lab
                // time-steps (pA), visible at MHz sampling.
                if (h > 0.0 && rr.NoiseS0 > 0.0)
                {
                    double sigma = rr.NoiseS0 * invSqrtH;
                    double inoise = sigma * NextGaussian();
                    AddRhs(b, rr.A, -inoise);
                    AddRhs(b, rr.B, inoise);
                }
            }
            for (int i = 0; i < _qs.Count; i++)
                StampBjt(a, b, _qs[i], h);
            for (int i = 0; i < _ds.Count; i++)
                StampDiode(a, b, _ds[i], h);
            for (int i = 0; i < _ms.Count; i++)
                StampMosfet(a, b, _ms[i], h);
            for (int i = 0; i < _gs.Count; i++)
                StampIgbt(a, b, _gs[i], h);
            for (int i = 0; i < _ts.Count; i++)
                StampTriac(a, b, _ts[i], h);
            for (int i = 0; i < _xs.Count; i++)
                StampDiac(a, b, _xs[i], h);
            for (int i = 0; i < _lamps.Count; i++)
                StampLamp(a, b, _lamps[i], h);
            for (int i = 0; i < _ops.Count; i++)
                StampOpamp(a, b, _ops[i], h);
            for (int i = 0; i < _fuses.Count; i++)
                StampFuse(a, b, _fuses[i], h);
            for (int i = 0; i < _xfs.Count; i++)
                StampXfmr(a, b, _xfs[i], h);
            for (int i = 0; i < _regs.Count; i++)
                StampReg(a, b, _regs[i], h);
            for (int i = 0; i < _optos.Count; i++)
                StampOpto(a, b, _optos[i], h);
            for (int i = 0; i < _cs.Count; i++)
            {
                ElC c = _cs[i];
                if (c.Farad <= 0) continue;
                SchematicComponent cc = c.Comp;
                if (cc != null && cc.Burned)
                    continue;            // round-24: failed open
                if (cc != null && cc.FailedShort)
                {
                    // Round-24: a PUNCTURED dielectric is a short —
                    // a honest few ohms, never an open.
                    StampG(a, c.A, c.B, 2.0);
                    continue;
                }
                // Round-24: real series branch esr + L·di/dt + C·dv/dt
                // discretised backward-Euler; with ESR=ESL=0 this is
                // bit-for-bit the old ideal-cap companion.
                double esr = cc != null ? Math.Abs(cc.CapEsrOhm) : 0.0;
                double esl = cc != null ? Math.Max(0.0, cc.CapEslH) : 0.0;
                // Round-62: the one leakage law (preset ||
                // datasheet floor || reverse-polarity climb) --
                // see CapLeakConductance.
                double leak = cc != null
                    ? CapLeakConductance(cc, Volts(c.A) - Volts(c.B),
                        c.Farad) : 0.0;
                double capF = c.Farad;
                if (cc != null && cc.CapTempcoPpm != 0.0)
                {
                    capF *= 1.0 + cc.CapTempcoPpm
                        * (cc.ThermalTempC - 25.0) * 1e-6;
                    if (capF < 1e-18) capF = 1e-18;
                }
                double lh = esl > 0.0 ? esl / h : 0.0;
                // Round-59b: TRAPEZOIDAL only where it WINS — while
                // the march resolves the source band (h <= 1/(8·fMax),
                // omega·h <= pi/4). Below Nyquist both methods alias,
                // but trapezoidal's response NULLS the sampled output
                // (450 kHz shape bench at h = 1.2 us: TR p2p 0.25 V
                // vs BE 1.81 V) while BE's aliasing stays benign —
                // DC (fMax = 0) and resolved runs keep TR.
                bool useTr = h * _maxSrcHz <= 0.125;
                double g, inject;
                if (useTr)
                {
                    g = 1.0 / (esr + lh + h / (2.0 * capF));
                    inject = g * (c.Vprev
                        + (h / (2.0 * capF)) * c.Iprev - lh * c.Iprev);
                }
                else
                {
                    g = 1.0 / (esr + lh + h / capF);
                    inject = g * (c.Vprev - lh * c.Iprev);
                }
                StampG(a, c.A, c.B, g);
                AddRhs(b, c.A, inject);
                AddRhs(b, c.B, -inject);
                if (leak > 0.0) StampG(a, c.A, c.B, leak);
            }
            for (int i = 0; i < _ls.Count; i++)
            {
                ElL l = _ls[i];
                if (l.Henry <= 0) continue;
                if (l.Comp != null && l.Comp.Burned) continue; // open
                double g, k;
                LCompanion(l, h, out g, out k);
                StampG(a, l.A, l.B, g);
                // i = g (v_a - v_b) + k·Iprev : history leaves a.
                // Round-25: k/g carry DCR + soft saturation; with
                // DCR=0, Isat off they equal the old ideal pair.
                AddRhs(b, l.A, -k * l.Iprev);
                AddRhs(b, l.B, k * l.Iprev);
                // Round-28: winding self-capacitance — the parallel C
                // that gives a real coil its self-resonance (above SRF
                // it behaves like a capacitor). Same companion law as
                // the resistor's body C, history injected from the last
                // solve.
                // Round-61: live IndCpF (model Apply mid-run
                // reaches the solve like DCR/Isat already do);
                // the ElL snapshot is only the no-component path.
                double cpLive = l.Comp != null
                    ? Math.Max(0.0, l.Comp.IndCpF) : l.CpF;
                if (cpLive > 0.0)
                {
                    double gcL = cpLive / h;
                    StampG(a, l.A, l.B, gcL);
                    double dPrevL = Volts(l.A) - Volts(l.B);
                    double cinj = gcL * dPrevL;
                    AddRhs(b, l.A, cinj);
                    AddRhs(b, l.B, -cinj);
                }
                // Round-64: the winding's Johnson-Nyquist noise --
                // the DCR is a real resistor in series with the
                // coil, so it hisses with the same Norton law as
                // every ElR (sigma = sqrt(2kT/(h·DCRhot)), drawn
                // once per Stamp on EVERY path -- the Round-52b
                // stream law). DCR = 0 (ideal field edits) stays
                // silent, bit-identical to before.
                if (l.NoiseS0 > 0.0 && IndDcrHot(l) > 0.0)
                {
                    double inoiseL = l.NoiseS0 * invSqrtH
                        * NextGaussian();
                    AddRhs(b, l.A, -inoiseL);
                    AddRhs(b, l.B, inoiseL);
                }
            }
            for (int i = 0; i < _is.Count; i++)
            {
                ElI s = _is[i];
                // Time-varying amplitude: DC or SINE with tempco,
                // ripple and noise — the same real-source layer.
                double amp = SourceAmps(s, TimeSeconds + h, h,
                    true, true);
                AddRhs(b, s.A, -amp);
                AddRhs(b, s.B, amp);
                if (s.ShuntOhm > 0.0)
                    StampG(a, s.A, s.B, 1.0 / s.ShuntOhm);
                StampSourceShunt(a, b, h, s.A, s.B, s.LeakOhm, s.CapF);
            }
            for (int i = 0; i < _vs.Count; i++)
            {
                ElV v = _vs[i];
                int row = _rows + i;
                int ra = RowOf(v.A);
                int rb = RowOf(v.B);
                if (_stampMatrix && ra >= 0)
                { a[ra, row] += 1.0; a[row, ra] += 1.0; }
                if (_stampMatrix && rb >= 0)
                { a[rb, row] -= 1.0; a[row, rb] -= 1.0; }
                // Series output impedance on BOTH leads (round-14):
                // the branch law becomes vA - vB - i*(Rs+ + Rs-) = E,
                // so the terminal sags under load — real load
                // regulation, no extra nodes.
                double rs = v.RsPos + v.RsNeg;
                if (_stampMatrix && rs > 0.0) a[row, row] -= rs;
                // Backward Euler is implicit at the END of the step:
                // the source is evaluated at t + h, so the committed
                // sample lands exactly on TimeSeconds. The EMF carries
                // tempco, DC ripple and the per-step noise draw.
                b[row] = SourceEmf(v, TimeSeconds + h, h, true);
                StampSourceShunt(a, b, h, v.A, v.B, v.LeakOhm, v.CapF);
                // Round-17 CURRENT LIMIT: while clamped, the branch
                // row stops being a voltage law and becomes i = limit
                // — KCL keeps injecting that current, so the source
                // behaves like a bench supply in CC mode (the
                // voltage falls to whatever maintains the setpoint).
                if (v.LimitNow)
                {
                    if (_stampMatrix)
                    {
                        for (int k = 0; k < a.GetLength(1); k++)
                            a[row, k] = 0.0;
                        a[row, row] = 1.0;
                    }
                    b[row] = v.LimitAmp;
                }
            }

            // Gmin on every voltage row (never on branch rows): a
            // floating island still has a defined voltage.
            if (_stampMatrix)
                for (int r = 0; r < _rows; r++) a[r, r] += GminSiemens;
        }

        /// <summary>Soft-edge level for a duty-cycle waveform
        /// (round-15): 1 inside the high band, 0 outside, a
        /// smoothstep over the edge fraction e on BOTH edges —
        /// including the wrap at p = 0, which is why the
        /// inside-distance is taken on the circle. e = 0 is the
        /// ideal step. Ported verbatim from the Python pre-check.</summary>
        private static double DutyLevel(double p, double duty, double e)
        {
            p -= Math.Floor(p);
            if (duty <= 0.0) return 0.0;
            if (duty >= 1.0) return 1.0;
            // Round-49 (P4): an EXACT-edge sample (event-aware
            // steps land there) takes the PRE-edge side, with a
            // 1e-12 phase window for fp dust — non-boundary
            // samples are unchanged.
            if (e <= 1e-15)
            {
                if (p <= 1e-12) return 0.0;
                return p <= duty + 1e-12 ? 1.0 : 0.0;
            }
            if (e > 0.49) e = 0.49;
            double d;
            if (p <= duty) d = Math.Min(p, duty - p);
            else d = -Math.Min(p - duty, 1.0 - p);
            double x = d / e;
            if (x < -1.0) x = -1.0;
            else if (x > 1.0) x = 1.0;
            double s = 0.5 * (x + 1.0);
            return s * s * (3.0 - 2.0 * s);
        }

        /// <summary>The generator waveform at time t — the one
        /// evaluator every source kind shares (round-15). The
        /// kinds: 1 sine, 2 square (duty), 3 triangle, 4 sawtooth
        /// (slew flyback), 5 burst (n pulses + gap), 6 poisson
        /// pulse train, 7 band-limited white (one-pole, RMS-scaled
        /// so the stationary output equals amp at ANY step size),
        /// 8 poisson spikes (exponential tails, slewed onset).
        /// advance=false is the readback path: the filter keeps its
        /// memory and the spike schedule does not move, so a panel
        /// refresh never consumes randomness or fires events.</summary>
        private double EvalWaveform(WaveGen g, int wave,
            double offset, double amp, double freq,
            double riseS, double t, double h, bool advance)
        {
            switch (wave)
            {
                case 1:
                    return offset + amp
                        * Math.Sin(2.0 * Math.PI * freq * t);
                case 2:
                {
                    double e = freq > 0.0 ? riseS * freq : 0.0;
                    double L = DutyLevel(t * freq,
                        g.DutyPct * 0.01, e);
                    return offset + amp * (2.0 * L - 1.0);
                }
                case 3:
                {
                    double p = t * freq;
                    p -= Math.Floor(p);
                    return offset + amp * (p < 0.5
                        ? 4.0 * p - 1.0
                        : 3.0 - 4.0 * p);
                }
                case 4:
                {
                    double p = t * freq;
                    p -= Math.Floor(p);
                    double e = freq > 0.0 ? riseS * freq : 0.0;
                    if (e > 0.45) e = 0.45;
                    if (e <= 1e-15) e = 1e-15;
                    if (p < 1.0 - e)
                        return offset + amp
                            * (2.0 * p / (1.0 - e) - 1.0);
                    double q = (p - (1.0 - e)) / e;
                    return offset + amp * (1.0 - 2.0 * q);
                }
                case 5:
                {
                    // Burst: n pulses at freq, then gap seconds of
                    // baseline — a pure function of t (stateless).
                    double per = freq > 0.0 ? 1.0 / freq : 1.0;
                    double n = g.BurstN > 0.0 ? g.BurstN : 4.0;
                    double gap = g.BurstGapS >= 0.0
                        ? g.BurstGapS : per;
                    double cycle = n * per + gap;
                    if (cycle <= 0.0) return offset;
                    double tc = t % cycle;
                    if (tc < 0.0) tc += cycle;
                    // Round-49: exact-boundary samples take the OLD
                    // side (end-evaluated steps land on the edge).
                    if (tc <= per * 1e-9 && t > 0.0) return offset;
                    if (tc > n * per + per * 1e-9) return offset;
                    double e = freq > 0.0 ? riseS * freq : 0.0;
                    double L = DutyLevel(tc * freq,
                        g.DutyPct * 0.01, e);
                    return offset + amp * (2.0 * L - 1.0);
                }
                case 6:
                {
                    // Poisson pulse train: rectangular pulses of
                    // WidthS at random arrivals (exponential
                    // inter-arrival), slew edges from riseS.
                    if (advance && freq > 0.0)
                    {
                        if (g.NextSpikeT < 0.0)
                        {
                            g.NextSpikeT = t - Math.Log(
                                Math.Max(NextUniform(), 1e-12))
                                / freq;
                        }
                        while (t >= g.NextSpikeT)
                        {
                            g.SpikeStartT = g.NextSpikeT;
                            g.NextSpikeT += -Math.Log(
                                Math.Max(NextUniform(), 1e-12))
                                / freq;
                        }
                    }
                    double dt = t - g.SpikeStartT;
                    double w = g.WidthS > 0.0 ? g.WidthS : 1e-4;
                    if (dt < 0.0 || dt > w) return offset;
                    double tr = riseS > 0.0 ? riseS : 1e-15;
                    if (tr > 0.5 * w) tr = 0.5 * w;
                    double up = Math.Min(dt / tr, 1.0);
                    double dn = Math.Min((w - dt) / tr, 1.0);
                    up = up * up * (3.0 - 2.0 * up);
                    dn = dn * dn * (3.0 - 2.0 * dn);
                    return offset + amp * Math.Min(up, dn);
                }
                case 7:
                {
                    // Band-limited white: a one-pole filter fed by
                    // per-step Gaussian draws scaled so the
                    // STATIONARY output RMS equals amp at any step
                    // size (var(y) = var(x)·α/(2−α),
                    // α = 1 − e^(−2π·fc·h)).
                    if (advance && h > 0.0 && amp > 0.0)
                    {
                        double alpha = 1.0 - Math.Exp(
                            -2.0 * Math.PI * g.FcHz * h);
                        if (alpha < 1e-9) alpha = 1e-9;
                        if (alpha > 1.0) alpha = 1.0;
                        double sx = amp * Math.Sqrt(
                            (2.0 - alpha) / alpha);
                        g.NoiseY += alpha
                            * (sx * NextGaussian() - g.NoiseY);
                    }
                    return offset + g.NoiseY;
                }
                case 8:
                {
                    // Poisson spikes: exponential tails with a
                    // slewed onset; ONE event is tracked (a new
                    // arrival replaces the old — honest while
                    // rate × decay ≪ 1, documented in
                    // docs/power-lab-sources.md).
                    if (advance && g.SpikeRateHz > 0.0)
                    {
                        if (g.NextSpikeT < 0.0)
                        {
                            g.NextSpikeT = t - Math.Log(
                                Math.Max(NextUniform(), 1e-12))
                                / g.SpikeRateHz;
                        }
                        if (t >= g.NextSpikeT)
                        {
                            g.SpikeStartT = g.NextSpikeT;
                            g.SpikeAmp = amp * (0.7
                                + 0.6 * NextUniform());
                            g.NextSpikeT = t - Math.Log(
                                Math.Max(NextUniform(), 1e-12))
                                / g.SpikeRateHz;
                        }
                    }
                    double dt = t - g.SpikeStartT;
                    if (dt < 0.0) return offset;
                    double tau = g.SpikeDecayS > 0.0
                        ? g.SpikeDecayS : 1e-4;
                    double tr = riseS > 0.0 ? riseS : 1e-15;
                    if (tr > tau) tr = tau;
                    double rs = Math.Min(dt / tr, 1.0);
                    rs = rs * rs * (3.0 - 2.0 * rs);
                    return offset + g.SpikeAmp
                        * rs * Math.Exp(-dt / tau);
                }
                default:
                    return offset;
            }
        }

        /// <summary>The source EMF at time t: the shared waveform
        /// evaluator x temperature coefficient (20 °C reference),
        /// plus DC ripple, plus this step's noise draw — the
        /// real-source layer (round-14/15). h feeds the white
        /// filter's step-size-exact scaling; this call is the
        /// STAMP, so it always advances generator state.</summary>
        /// <summary>Round-50 (P3): the exact window mean of a
        /// deterministic waveform over [t0, t0+h] — closed-form
        /// integration instead of the single end-sample. The
        /// end-sample error is O(h*v') on the RHS; the mean is
        /// exact for sine/square/triangle/saw, so the locked
        /// high-h regime stops smearing smooth sources (no extra
        /// sub-steps, pure output honesty). Burst/poisson/white/
        /// spikes keep the end-sample — event-aware stepping
        /// already lands their boundaries.</summary>
        private static double SineMean(double freq, double t0,
            double t1)
        {
            double h = t1 - t0;
            if (h <= 0.0 || freq <= 0.0)
                return Math.Sin(2.0 * Math.PI * freq * t1);
            double w = 2.0 * Math.PI * freq;
            double ph = w * h;
            if (Math.Abs(ph) < 1e-6)
                return Math.Sin(w * (t0 + 0.5 * h));
            return (Math.Cos(w * t0) - Math.Cos(w * t1)) / ph;
        }

        private static double Frac1(double p)
        {
            p -= Math.Floor(p);
            return p;
        }

        private static double PhaseOverlap(double a0, double a1,
            double b0, double b1)
        {
            double lo = a0 > b0 ? a0 : b0;
            double hi = a1 < b1 ? a1 : b1;
            return hi > lo ? hi - lo : 0.0;
        }

        private static double HighPhaseSpan(double p0, double p1,
            double duty)
        {
            if (p1 <= p0) return 0.0;
            double k0 = Math.Floor(p0);
            double k1 = Math.Floor(p1);
            if (k0 == k1)
                return PhaseOverlap(p0, p1, k0, k0 + duty);
            double hi = PhaseOverlap(p0, k0 + 1.0, k0, k0 + duty);
            hi += PhaseOverlap(k1, p1, k1, k1 + duty);
            double full = k1 - k0 - 1.0;
            if (full > 0.0) hi += full * duty;
            return hi;
        }

        private static double TriF(double p)
        {
            if (p <= 0.5) return 2.0 * p * p - p;
            return -2.0 * p * p + 3.0 * p - 1.0;
        }

        private static double SawF(double p, double e)
        {
            double w = 1.0 - e;
            if (p <= w) return p * p / w - p;
            double u = (p - w) / e;
            return e * (u - u * u);
        }

        private double WaveMean(WaveGen g, int wave,
            double offset, double amp, double freq, double riseS,
            double t0, double h, bool advance)
        {
            double end = t0 + h;
            if (h <= 0.0 || freq <= 0.0 || amp == 0.0)
                return EvalWaveform(g, wave, offset, amp, freq,
                    riseS, end, h, advance);
            double p0 = t0 * freq;
            double p1 = end * freq;
            double nSpan = p1 - p0;
            if (!(nSpan > 0.0))
                return EvalWaveform(g, wave, offset, amp, freq,
                    riseS, end, h, advance);
            switch (wave)
            {
                case 1:
                    return offset + amp * SineMean(freq, t0, end);
                case 2:
                {
                    double duty = g.DutyPct * 0.01;
                    if (duty <= 0.0) return offset - amp;
                    if (duty >= 1.0) return offset + amp;
                    double hi = HighPhaseSpan(p0, p1, duty);
                    return offset + amp * (2.0 * hi / nSpan - 1.0);
                }
                case 3:
                    return offset + amp
                        * (TriF(Frac1(p1)) - TriF(Frac1(p0))) / nSpan;
                case 4:
                {
                    double e = riseS * freq;
                    if (e > 0.45) e = 0.45;
                    if (e <= 1e-15) e = 1e-15;
                    return offset + amp
                        * (SawF(Frac1(p1), e) - SawF(Frac1(p0), e))
                        / nSpan;
                }
                default:
                    return EvalWaveform(g, wave, offset, amp, freq,
                        riseS, end, h, advance);
            }
        }

        private double SourceEmf(ElV v, double t, double h,
            bool mean)
        {
            // Round-22: a Value typed while the sim RUNS must reach the
            // engine live (the old build-time parse froze it at Play —
            // raising 12 V to 1200 V never arrived, so the part could
            // never overheat). Re-parse on change only; the variable
            // branch below still overrides when variable mode is on.
            if (v.Comp != null && !v.Comp.SourceVariable
                && !string.Equals(v.LastValue, v.Comp.Value,
                    StringComparison.Ordinal))
            {
                ParseSourceValue(v.Comp.Value ?? "", v);
                v.LastValue = v.Comp.Value;
            }
            double dc = v.Dc;
            double offset = v.Offset;
            double amp = v.Amp;
            double freq = v.FreqHz;
            if (v.Comp != null && v.Comp.SourceVariable)
            {
                // Round-17 variable mode: the Properties slider (or
                // the automatic sweep) commands the source LIVE.
                double cmd = v.Comp.SourceVarAuto
                    ? SweepCommand(t, v.Comp.SourceVarMin,
                        v.Comp.SourceVarMax, v.Comp.SourceVarStep,
                        v.Comp.SourceVarIntervalS)
                    : v.Comp.SourceVarValue;
                if (v.Sine)
                {
                    amp = cmd;
                    if (v.Comp.SourceVarFreqHz > 0.0)
                        freq = v.Comp.SourceVarFreqHz;
                }
                else dc = cmd;
            }
            // Round-15: every non-DC kind flows through the shared
            // evaluator (the stamp always advances its state).
            double e;
            if (v.Sine)
            {
                e = mean && h > 0.0
                    ? WaveMean(v.G, v.Wave, offset, amp, freq,
                        v.RiseS, t - h, h, true)
                    : EvalWaveform(v.G, v.Wave, offset, amp, freq,
                        v.RiseS, t, h, true);
            }
            else e = dc;
            e *= ThermalFactor(v.TempcoPpm);
            if (!v.Sine && v.RippleVpp > 0.0 && v.RippleHz > 0.0)
            {
                double rf = v.RippleHz;
                e += mean && h > 0.0
                    ? 0.5 * v.RippleVpp * SineMean(rf, t - h, t)
                    : 0.5 * v.RippleVpp
                        * Math.Sin(2.0 * Math.PI * rf * t);
            }
            if (v.NoiseRms > 0.0) e += v.NoiseRms * NextGaussian();
            return e;
        }

        /// <summary>The current source's amplitude at time t — the
        /// same waveform x tempco x ripple x noise treatment.</summary>
        private double SourceAmps(ElI s, double t, double h,
            bool advance, bool mean)
        {
            // Round-22: live typed-Value edits, exactly like SourceEmf.
            if (s.Comp != null && !s.Comp.SourceVariable
                && !string.Equals(s.LastValue, s.Comp.Value,
                    StringComparison.Ordinal))
            {
                ParseSourceValue(s.Comp.Value ?? "", s);
                s.LastValue = s.Comp.Value;
            }
            double offset = s.Offset;
            double amp = s.Amp;
            double freq = s.FreqHz;
            if (s.Comp != null && s.Comp.SourceVariable)
            {
                double cmd = s.Comp.SourceVarAuto
                    ? SweepCommand(t, s.Comp.SourceVarMin,
                        s.Comp.SourceVarMax, s.Comp.SourceVarStep,
                        s.Comp.SourceVarIntervalS)
                    : s.Comp.SourceVarValue;
                if (s.Sine)
                {
                    amp = cmd;
                    if (s.Comp.SourceVarFreqHz > 0.0)
                        freq = s.Comp.SourceVarFreqHz;
                }
                else amp = cmd;
            }
            // Round-15: the shared evaluator; the stamp advances
            // state, the readback path (advance = false) does not.
            double value;
            if (s.Sine)
            {
                value = mean && h > 0.0
                    ? WaveMean(s.G, s.Wave, offset, amp, freq,
                        s.RiseS, t - h, h, advance)
                    : EvalWaveform(s.G, s.Wave, offset, amp, freq,
                        s.RiseS, t, h, advance);
            }
            else value = amp;
            value *= ThermalFactor(s.TempcoPpm);
            if (!s.Sine && s.RippleVpp > 0.0 && s.RippleHz > 0.0)
            {
                double rf = s.RippleHz;
                value += mean && h > 0.0
                    ? 0.5 * s.RippleVpp * SineMean(rf, t - h, t)
                    : 0.5 * s.RippleVpp
                        * Math.Sin(2.0 * Math.PI * rf * t);
            }
            if (s.NoiseRms > 0.0) value += s.NoiseRms * NextGaussian();
            // Round-17 current limit: the CC clamp bites on the TOTAL
            // instantaneous current (signal + ripple + noise).
            if (s.Comp != null && s.Comp.SourceCurrentLimited
                && s.Comp.SourceCurrentLimitA > 0.0)
            {
                double lim = s.Comp.SourceCurrentLimitA;
                if (value > lim) value = lim;
                else if (value < -lim) value = -lim;
            }
            return value;
        }

        /// <summary>The deterministic saw-tooth sweep (round-17):
        /// one STEP every interval, min to max, then wrap. The
        /// engine and the Properties slider share this so both show
        /// the SAME commanded value at the same instant.</summary>
        public static double SweepCommand(double t, double min,
            double max, double step, double intervalS)
        {
            if (!(intervalS > 0.0)) intervalS = 0.5;
            if (!(step > 0.0) || !(max > min)) return min;
            double stops = Math.Floor((max - min) / step) + 1.0;
            if (stops < 2.0) return max;
            double k = Math.Floor(t / intervalS) % stops;
            double v = min + k * step;
            if (v > max) v = max;
            return v;
        }

        /// <summary>Output temperature coefficient: ppm/°C about the
        /// 20 °C electronics reference.</summary>
        private double ThermalFactor(double tempcoPpm)
        {
            return 1.0 + tempcoPpm * 1e-6 * (AmbientTemperatureC - 20.0);
        }

        /// <summary>Round-61: ONE humidity law for every exposed
        /// insulation path (source terminals, capacitor terminal
        /// leakage): conductance ×(1 + (RH−50)/500) about the 50 %RH
        /// reference atmosphere — +10 % at saturation, −10 % dry.
        /// The same documented approximation the source shunt always
        /// carried; the capacitor's parallel leak now follows it too
        /// instead of ignoring the weather entirely.</summary>
        private double HumidityLeakFactor()
        {
            double f = 1.0
                + (AmbientHumidityPercent - 50.0) / 500.0;
            if (f < 0.5) f = 0.5;
            else if (f > 1.5) f = 1.5;
            return f;
        }

        /// <summary>Round-62: ONE capacitor-leakage law shared by
        /// the stamp, the thermal loop and the current readback
        /// (the one-math contract). Three physical layers:
        ///   1. the preset ohmic path (CapLeakOhm, humidity-scaled,
        ///      round-61) — only when the part carries one;
        ///   2. the datasheet leakage FLOOR for polarised families
        ///      (electrolytic / tantalum / polymer):
        ///      I_leak ≤ 0.01·C(µF)·V_rated (µA) is the universal
        ///      vendor spec form, i.e. G_spec = 1e-8·C(µF) siemens
        ///      — a 4700 µF can really leaks ~100× a 10 µF one,
        ///      which the bare preset ohm could never say. The
        ///      floor only ever RAISES the conductance (worst-case
        ///      part), never lowers the preset;
        ///   3. REVERSE bias on a polarised part: beyond ~1 V of
        ///      reverse the oxide stops blocking and leakage
        ///      climbs steeply (×~40 by full reverse rating) —
        ///      the reversed electrolytic the bench could not
        ///      tell from a correct one (round-61 audit finding
        ///      3, polarity half). vpol is pin1−pin2 voltage
        ///      (the "+" plate is pin 1 on cap-pol).</summary>
        private double CapLeakConductance(SchematicComponent cc,
            double vpol, double farad)
        {
            if (cc == null || cc.CapLeakOhm <= 0.0) return 0.0;
            double hum = HumidityLeakFactor();
            double g = hum / cc.CapLeakOhm;
            bool polar = cc.PartId == "cap-pol"
                || cc.CapType == "Electrolytic"
                || cc.CapType == "Tantalum"
                || cc.CapType == "Polymer";
            if (!polar) return g;
            if (farad > 0.0)
            {
                double gSpec = hum * 1e-8 * (farad * 1e6);
                if (gSpec > g) g = gSpec;
            }
            if (vpol < 0.0)
            {
                double ur = cc.RatedVoltageV > 0.0
                    ? cc.RatedVoltageV : 25.0;
                double excess = -vpol - 1.0;
                if (excess > 0.0)
                    g *= 1.0 + 40.0 * excess / ur;
            }
            return g;
        }

        /// <summary>Humidity-scaled insulation leakage plus the
        /// differential output capacitor, stamped across a source's
        /// two terminals (no new nodes).</summary>
        private void StampSourceShunt(double[,] a, double[] b, double h,
            int va, int vb, double leakOhm, double capF)
        {
            if (!double.IsFinite(h) || h <= 0.0) return;
            if (leakOhm > 0.0 && _stampMatrix)
            {
                StampG(a, va, vb, HumidityLeakFactor() / leakOhm);
            }
            if (capF > 0.0)
            {
                double g = capF / h;
                if (!double.IsFinite(g)) return;
                StampG(a, va, vb, g);
                // BE history belongs to the committed time point, not
                // to the live Newton iterate of this sub-step.
                double dPrev = PrevVolts(va) - PrevVolts(vb);
                AddRhs(b, va, g * dPrev);
                AddRhs(b, vb, -g * dPrev);
            }
        }

        // Deterministic per-run noise: xorshift32 + Box-Muller,
        // reseeded on Reset so every run (and every self-test) hears
        // the SAME noise — reproducible physics, not chaos.
        private uint _noiseState = NoiseSeed;
        private const uint NoiseSeed = 0x2545F491u;
        // Round-65.3: the noise snapshot frozen at every sub-step
        // head. Stamp() restores it on entry, so every stamp inside
        // one sub-step (main pass, CC retries, the whole nonlinear
        // march) draws IDENTICAL noise — the march solves one
        // deterministic system and its delta can reach zero. Per-
        // stamp redraws put a ~1e-4 V jitter floor on the march
        // delta (source EMF noise defaults to 0.1 mV RMS), so the
        // convergence witness never set and every conv-gated law
        // (transistor self-heating, power-trip burns) stayed dead.
        // The stream still advances once per sub-step: white
        // physics, deterministic iteration.
        private uint _noiseSnap = NoiseSeed;

        private double NextUniform()
        {
            uint x = _noiseState;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            _noiseState = x;
            return x / 4294967296.0;
        }

        private double NextGaussian()
        {
            double u1 = NextUniform();
            if (u1 < 1e-12) u1 = 1e-12;
            double u2 = NextUniform();
            _rgNoiseCnt++;
            return Math.Sqrt(-2.0 * Math.Log(u1))
                * Math.Cos(2.0 * Math.PI * u2);
        }

        /// <summary>Round-65: the BJT companion, per-part. The
        /// transport equations run in equivalent-NPN voltages
        /// (vbe' = s·(Vb−Ve), vbc' = s·(Vb−Vc), s = +1 NPN / −1 PNP)
        /// and the terminal currents fold back with the same s —
        /// for a PNP that mirror is exact (into C = −ic0', into
        /// E = +(ic0'+ib0')); the pre-65 code negated the junction
        /// voltages themselves, so a PNP read identically zero
        /// (transliteration-verified: VB=0, Ic=0). Per-part Is
        /// (the datasheet Vbe(on) fit) carries the round-62 Is(T)
        /// law; junction limiting is the diode's exponent cap
        /// ln(1e6/Is) so a Darlington's ~1.3 V Vbe is reachable;
        /// Early scales only the forward transfer (plus its
        /// dIc/dVce conductance); BVceo avalanches past the knee;
        /// Cje/Cjc join as backward-Euler companions. With the
        /// legacy fields (Is 1e-14, VA 0, BV 0) and s = +1 this is
        /// bit-for-bit the pre-65 stamp.</summary>
        /// <summary>Round-65.1: SPICE pn-junction limiting — the
        /// linearization voltage for a junction exponential. The
        /// exponent cap alone lets Newton two-cycle between the
        /// rails on a soft-driven base (240k: every march pass
        /// lands on the opposite overshoot); pnjlim walks the
        /// iterate down the exponential a few passes at a time
        /// and is the identity at convergence, so the converged
        /// point is untouched. vold is the junction's own last
        /// limited voltage (stored per device).</summary>
        private double PnjLimit(double vold, double vnew,
            double vt, double isat)
        {
            double vcrit = vt * Math.Log(vt / (1.41421356 * isat));
            if (vnew > vcrit && Math.Abs(vnew - vold) > 2.0 * vt)
            {
                // Round-65.1b: a limited stamp is never a
                // convergence witness (see _limEngaged).
                _limEngaged = true;
                if (vold > 0.0)
                {
                    double arg = 1.0 + (vnew - vold) / vt;
                    if (arg > 0.0) return vold + vt * Math.Log(arg);
                    // R82.11.8: arg <= 0 means vnew <= vold - vt — the
                    // old law JUMPED to vcrit here (0.206 V for the
                    // 1N5822), collapsing the stamp's conductance by
                    // ~4 decades in one pass (3900 S -> 0.68 S) — the
                    // flyback's secondary flip then oscillated forever
                    // (the exact 286.4 V drain cycle: Imp*g1(h/8) with
                    // the diode stamp flapping). Walk DOWN symmetrically
                    // instead: vold - vt*ln(1+(vold-vnew)/vt) — finite
                    // whenever arg <= 0, ~0.7 vt per pass.
                    double down = 1.0 + (vold - vnew) / vt;
                    return vold - vt * Math.Log(down);
                }
                // R82.11.4: vnew can sit in (vcrit, 0] when isat is
                // large (vcrit negative) — log(vnew/vt) then NaNs.
                // A non-positive vnew in the FORWARD-limit branch is
                // already below any forward ceiling: hand back the
                // identity instead of a NaN.
                if (vnew <= 0.0) return vnew;
                return vt * Math.Log(vnew / vt);
            }
            return vnew;
        }

        private void StampBjt(double[,] a, double[] b, ElQ q, double h)
        {
            if (q.Comp != null && q.Comp.Burned)
            {
                q.IcLast = 0.0;   // open circuit: honest zero
                return;
            }
            double tempC = q.Comp != null ? q.Comp.ThermalTempC
                : AmbientTemperatureC;
            if (double.IsNaN(tempC)) tempC = AmbientTemperatureC;
            double vt = 1.380649e-23 * (tempC + 273.15)
                / 1.602176634e-19;
            if (vt < 0.001) vt = 0.001;
            double s = q.Npn ? 1.0 : -1.0;
            double vbef = s * (Volts(q.B) - Volts(q.E));
            double vbcf = s * (Volts(q.B) - Volts(q.C));
            // Round-62: Is carries the diode's temperature law
            // (Eg 1.12 eV) on the per-part base — factor exactly 1
            // at 298.15 K.
            double is0 = q.Comp != null && q.Comp.BjtIsA > 0.0
                ? q.Comp.BjtIsA : 1e-14;
            double tkQ = tempC + 273.15;
            double isat = is0;
            if (tkQ > 1.0)
                isat *= Math.Pow(tkQ / 298.15, 3.0)
                    * Math.Exp(-1.12 / 8.617333262e-5
                        * (1.0 / tkQ - 1.0 / 298.15));
            // Exponent-cap limiting (the diode law): the cap
            // scales with Is, so every part's operating point —
            // 0.65 V small-signal to 1.3 V Darlington — sits
            // under its own ceiling and the sub-step walk lands.
            double xcap = Math.Log(1e6 / isat);
            if (xcap < 40.0) xcap = 40.0;
            else if (xcap > 90.0) xcap = 90.0;
            double vcap = xcap * vt;
            // Round-26: >= 1.0 (was > 1.0) — the hFE Properties
            // field is set to exactly 1 in the self-test ("hFE=1
            // cuts Ic"), and β = 1 is a legitimate device state.
            // Round-65.2: β carries its per-part temperature
            // coefficient (relative /°C, floored at 0.1).
            double bf = q.Comp != null && q.Comp.BetaHfe >= 1.0
                ? q.Comp.BetaHfe : 100.0;
            double btc = q.Comp != null ? q.Comp.BjtBetaTcPerC : 0.0;
            bf *= 1.0 + btc * (tempC - 25.0);
            if (bf < 0.1) bf = 0.1;
            double va = q.Comp != null ? q.Comp.BjtEarlyV : 0.0;
            double ikf = q.Comp != null
                ? Math.Max(0.0, q.Comp.BjtIkfA) : 0.0;
            double rbQ = q.Comp != null
                ? Math.Max(0.0, q.Comp.BjtRbOhm) : 0.0;
            double rcQ = q.Comp != null
                ? Math.Max(0.0, q.Comp.BjtRcOhm) : 0.0;
            double reQ = q.Comp != null
                ? Math.Max(0.0, q.Comp.BjtReOhm) : 0.0;
            double ic, ib, fp00, fp01, fp10, fp11, icf, icr, gmF, gmR, vceI;
            double j00, j01, j10, j11, vt1, vt2, vbex, vbcx;
            double r00 = rbQ + reQ, r01 = reQ, r10 = rbQ, r11 = -rcQ;
            if ((rbQ + rcQ + reQ) > 0.0)
            {
                // Round-65.2: series-resistance model — inner
                // Newton on the INTERNAL junction voltages with
                // the eval point pnjlim'd from the stored state
                // (the validated prototype semantics; the outer
                // march provides the real iteration, and at march
                // convergence state == eval == solution). The
                // terminal Jacobian is the exact transform
                // Jt = (I + Fp·R)^-1 · Fp.
                double vbeI = q.VbeLin, vbcI = q.VbcLin;
                vbex = vbcx = 0.0;
                ic = ib = 0.0; fp00 = fp01 = fp10 = fp11 = 0.0;
                icf = icr = gmF = gmR = vceI = 0.0;
                // R82.15: the final residuals survive the loop — they
                // are the consistency gate below (the transformed
                // stamp is only a witness when the inner system
                // actually converged to the terminal image).
                double gInner1 = 0.0, gInner2 = 0.0;
                // R82.17: budget 32 -> 8. The replay sweep
                // (scratch_repl/bjt_budget3.py) holds all four
                // fixtures at their exact analytic points for every
                // budget 4/6/8/32 — the descent lives in the
                // cross-call eval walk, not in the in-call iterations;
                // 8 keeps the wall-regime stamps from burning 32
                // iterations (the 1 MHz perf floor's tail).
                for (int inn = 0; inn < 8; inn++)
                {
                    vbex = PnjLimit(q.VbeLin, vbeI, vt, isat);
                    vbcx = PnjLimit(q.VbcLin, vbcI, vt, isat);
                    if (vbex > vcap) { vbex = vcap; _limEngaged = true; }
                    if (vbcx > vcap) { vbcx = vcap; _limEngaged = true; }
                    BjtPoint(vbex, vbcx, vt, isat, bf, va, ikf,
                        out ic, out ib, out fp00, out fp01, out fp10,
                        out fp11, out icf, out icr, out gmF, out gmR,
                        out vceI);
                    double g1 = vbeI + r00 * ib + r01 * ic - vbef;
                    double g2 = vbcI + r10 * ib + r11 * ic - vbcf;
                    gInner1 = g1; gInner2 = g2;
                    if (Math.Abs(g1) < 1e-11 && Math.Abs(g2) < 1e-11) break;
                    double m00 = 1.0 + r00 * fp00 + r01 * fp10;
                    double m01 = r00 * fp01 + r01 * fp11;
                    double m10 = r10 * fp00 + r11 * fp10;
                    double m11 = 1.0 + r10 * fp01 + r11 * fp11;
                    double det = m00 * m11 - m01 * m10;
                    if (Math.Abs(det) < 1e-300) break;
                    vbeI += (-g1 * m11 + g2 * m01) / det;
                    vbcI += (g1 * m10 - g2 * m00) / det;
                }
                // R82.15: consistency gate + monotone eval anchor.
                // The owner's graduation run caught the old law in
                // two failures at once: (a) the 4-iteration inner
                // budget cannot descend the exponential wall from a
                // vcap-poisoned stored state (a weakly-driven base —
                // the 536k Darlington, the 10k/10k divider), so the
                // stamp linearized around residuals of thousands of
                // volts and the march budget-exited on garbage (the
                // TIP120/BCB/BCC mega-volt nodes); (b) storing the
                // RAW Newton run re-anchored the eval walk on the
                // chattering run, so more budget alone made it WORSE
                // (replay: 32 iters diverged the stiff 2N3904). The
                // fix, replay-validated on all four fixtures to the
                // analytic points:
                //   1. budget 4 -> 32 (benign stamps break at 1-2 as
                //      before — zero cost for the green RG circuits);
                //   2. store the EVAL (the last linearization point),
                //      not the raw run — the eval walk becomes the
                //      monotone ln-step chain PnjLimit already
                //      guarantees (R82.11.8), instead of tracking
                //      the overshooting run;
                //   3. when the inner system did NOT converge
                //      (|g| >= 1e-6), fall back to the untransformed
                //      eval-point stamp (the round-65.1 form): its
                //      Norton attracts the node to the eval (bounded
                //      by vcap) instead of to eval + R·I (unbounded
                //      through the wall) — the walk passes stay sane
                //      while the eval descends;
                //   4. an inconsistent stamp is never a convergence
                //      witness: _limEngaged latches (the round-65.1b
                //      law, same channel the limiters use) so the
                //      march cannot break on a false fixed point.
                bool innerOk = Math.Abs(gInner1) < 1e-6
                    && Math.Abs(gInner2) < 1e-6;
                if (!innerOk) _limEngaged = true;
                q.VbeLin = vbex < vcap ? vbex : vcap;
                q.VbcLin = vbcx < vcap ? vbcx : vcap;
                double n00 = 1.0 + fp00 * r00 + fp01 * r10;
                double n01 = fp00 * r01 + fp01 * r11;
                double n10 = fp10 * r00 + fp11 * r10;
                double n11 = 1.0 + fp10 * r01 + fp11 * r11;
                double detJ = n00 * n11 - n01 * n10;
                if (Math.Abs(detJ) < 1e-300) detJ = 1e-300;
                j00 = (n11 * fp00 - n01 * fp10) / detJ;
                j01 = (n11 * fp01 - n01 * fp11) / detJ;
                j10 = (-n10 * fp00 + n00 * fp10) / detJ;
                j11 = (-n10 * fp01 + n00 * fp11) / detJ;
                vt1 = vbex + r00 * ib + r01 * ic;
                vt2 = vbcx + r10 * ib + r11 * ic;
                if (!innerOk)
                {
                    // R82.15: the untransformed eval-point stamp —
                    // the same junction linearization the no-series-R
                    // branch stamps; the march iterates the terminals
                    // through it while the eval walk descends.
                    j00 = fp00; j01 = fp01; j10 = fp10; j11 = fp11;
                    vt1 = vbex; vt2 = vbcx;
                }
            }
            else
            {
                // No series R (legacy generics): the round-65.1
                // path — pnjlim against the stored raw terminal
                // voltages (vcap-clamped store, round-65.2).
                vbex = PnjLimit(q.VbeLin, vbef, vt, isat);
                vbcx = PnjLimit(q.VbcLin, vbcf, vt, isat);
                if (vbex > vcap) { vbex = vcap; _limEngaged = true; }
                if (vbcx > vcap) { vbcx = vcap; _limEngaged = true; }
                q.VbeLin = vbef < vcap ? vbef : vcap;
                q.VbcLin = vbcf < vcap ? vbcf : vcap;
                BjtPoint(vbex, vbcx, vt, isat, bf, va, ikf,
                    out ic, out ib, out fp00, out fp01, out fp10,
                    out fp11, out icf, out icr, out gmF, out gmR,
                    out vceI);
                j00 = fp00; j01 = fp01; j10 = fp10; j11 = fp11;
                vt1 = vbex; vt2 = vbcx;
            }
            double nb0 = ib - (j00 * vt1 + j01 * vt2);
            double nc0 = ic - (j10 * vt1 + j11 * vt2);
            q.Nb0 = nb0; q.Nc0 = nc0;
            q.J00 = j00; q.J01 = j01; q.J10 = j10; q.J11 = j11;
            q.IcLast = s * ic;   // stamp-time; CommitHistory
                                 // refreshes at the committed point
            if (_stampMatrix)
            {
                // Round-65.1: ROWS, not vertices — RowOf(vertex)
                // is the matrix row; datum/unused carry −1 and
                // their KCL is dropped. (The prototype stamps
                // the identical J block in eq-NPN coords.)
                int rC = RowOf(q.C);
                int rB = RowOf(q.B);
                int rE = RowOf(q.E);
                if (rB >= 0)
                {
                    a[rB, rB] += j00 + j01;
                    if (rE >= 0) a[rB, rE] -= j00;
                    if (rC >= 0) a[rB, rC] -= j01;
                }
                if (rC >= 0)
                {
                    if (rB >= 0) a[rC, rB] += j10 + j11;
                    if (rE >= 0) a[rC, rE] -= j10;
                    a[rC, rC] -= j11;
                }
                if (rE >= 0)
                {
                    if (rB >= 0) a[rE, rB] -= (j00 + j01 + j10 + j11);
                    a[rE, rE] += (j00 + j10);
                    if (rC >= 0) a[rE, rC] += (j01 + j11);
                }
            }
            // BVceo avalanche (round-65): a smooth conductance
            // past the knee in equivalent-NPN vce'.
            double bv = q.Comp != null ? q.Comp.BjtVceoV : 0.0;
            if (bv > 0.0 && vceI > bv)
            {
                double t = (vceI - bv) / 4.0;
                double sm = t > 8.0 ? 1.0
                    : 1.0 / (1.0 + Math.Exp(-t));
                StampG(a, q.C, q.E, 0.1 * sm);
            }
            AddRhs(b, q.B, -s * nb0);
            AddRhs(b, q.C, -s * nc0);
            AddRhs(b, q.E, s * (nb0 + nc0));
            // Round-65.2 charges: depletion (nonlinear junction
            // law) + diffusion (τF·Icf, τR·Icr), stamped between
            // the TERMINALS. R82.18: the anchors are the committed
            // timepoint terminals (see the companion block below) —
            // the old ±2-clamped lifted-image expansion is gone with
            // its spurious (dq/dv)/h·(v_t − v_int) offset current.
            if (h > 0.0 && q.Comp != null)
            {
                // R82.18: ALL FOUR companions anchor at the COMMITTED
                // TIMEPOINT (VbeTp/VbcTp with the matching history) —
                // the exact SPICE backward-Euler capacitor: a conductance
                // C(v_eval)/h against a fixed source at the last
                // timepoint's voltage. The R82.17 intermediate (anchor =
                // the pass iterate) still crept: the anchor moved with
                // every march pass, the pass map converged to
                // anchor + residual instead of the honest substep
                // solution (the owner's second ElQ witness: vbeC frozen
                // at 0.687 with skipN=978/rTryN=8700 — most substeps
                // non-convergent, damped commits halving the climb), and
                // the turn-on ran ~50x slower than the honest charge-
                // control rise (~20 ns). With the fixed timepoint anchor
                // the pass map is a true device Newton against a fixed
                // capacitor: it converges in 1-3 passes to the honest
                // BE step, the ladder stops burning, and the fixture's
                // 1 us window is ~50x more than the honest turn-on needs.
                // The histories (QjeP/QjcP/QfP/QrP) are the SAME
                // functions of the committed terminals (CommitHistory),
                // so q0 == qprev exactly and hist = g*Vtimepoint — the
                // clean BE form, no fabricated offset currents.
                if (q.Comp.BjtCjeF > 0.0)
                {
                    double q0, c0;
                    JunctionCharge(vbef, q.Comp.BjtCjeF, false,
                        out q0, out c0);
                    StampChargeBE(a, b, q.B, q.E, s, q.VbeTp, q.QjeP,
                        c0, h, q.QjeP);
                }
                if (q.Comp.BjtCjcF > 0.0)
                {
                    double q0, c0;
                    JunctionCharge(vbcf, q.Comp.BjtCjcF, false,
                        out q0, out c0);
                    StampChargeBE(a, b, q.B, q.C, s, q.VbcTp, q.QjcP,
                        c0, h, q.QjcP);
                }
                if (q.Comp.BjtTauF > 0.0)
                    StampChargeBE(a, b, q.B, q.E, s, q.VbeTp, q.QfP,
                        q.Comp.BjtTauF * gmF, h, q.QfP);
                if (q.Comp.BjtTauR > 0.0)
                    StampChargeBE(a, b, q.B, q.C, s, q.VbcTp, q.QrP,
                        q.Comp.BjtTauR * gmR, h, q.QrP);
            }
        }

        /// <summary>Round-65: one backward-Euler capacitance
        /// companion between two nodes (the ElC law without ESR/
        /// ESL — junction and terminal caps are small and their
        /// history is the committed terminal voltage).</summary>
        private void StampCapBE(double[,] a, double[] b, int x, int y,
            double capF, double h, double vPrev)
        {
            if (capF <= 0.0 || h <= 0.0) return;
            double g = capF / h;
            StampG(a, x, y, g);
            double inject = g * vPrev;
            AddRhs(b, x, inject);
            AddRhs(b, y, -inject);
        }

        /// <summary>Round-65.2: the nonlinear junction-charge law
        /// (φ = 0.75, m = 0.5, fc = 0.95 — the SPICE depletion
        /// charge): Q(V) and its slope dQ/dV. Past fc·φ the
        /// charge continues quadratically (or linearly when
        /// satExtend — the MOSFET Cgd in saturation).</summary>
        private static void JunctionCharge(double v, double cj0,
            bool satExtend, out double q, out double c)
        {
            if (cj0 <= 0.0) { q = 0.0; c = 0.0; return; }
            const double phi = 0.75, m = 0.5, fc = 0.95;
            if (v < fc * phi)
            {
                double z = 1.0 - v / phi;
                if (z < 0.05) z = 0.05;
                c = cj0 * Math.Pow(z, -m);
                q = cj0 * phi / (1.0 - m) * (1.0 - Math.Pow(z, 1.0 - m));
                return;
            }
            double cfc = cj0 * Math.Pow(1.0 - fc, -m);
            double qfc = cj0 * phi / (1.0 - m)
                * (1.0 - Math.Pow(1.0 - fc, 1.0 - m));
            double dv = v - fc * phi;
            if (satExtend)
            {
                q = qfc + cfc * dv;
                c = cfc;
                return;
            }
            double slope = cj0 * m / phi * Math.Pow(1.0 - fc, -1.0 - m);
            q = qfc + cfc * dv + 0.5 * slope * dv * dv;
            c = cfc + slope * dv;
            if (c < 0.0) c = 0.0;
        }

        /// <summary>Round-65.2: one charge companion between two
        /// nodes — conductance dq/dv/h plus the backward-Euler
        /// history current. sg folds the eq-NPN sign (BJT);
        /// v0eq is the expansion voltage in the SAME (terminal)
        /// variable the conductance multiplies.</summary>
        private void StampChargeBE(double[,] a, double[] b, int x, int y,
            double sg, double v0eq, double q0, double dqdv, double h,
            double qprev)
        {
            if (h <= 0.0 || dqdv <= 0.0) return;
            double g = dqdv / h;
            StampG(a, x, y, g);
            double hist = sg * (g * v0eq - (q0 - qprev) / h);
            AddRhs(b, x, hist);
            AddRhs(b, y, -hist);
        }

        /// <summary>Round-65.2: the BJT transport point at the
        /// internal junction voltages (eq-NPN): Ebers–Moll with
        /// the Early factor on Icf, the Gummel–Poon high-injection
        /// φ on Ib, and the full 2×2 Jacobian Fp = ∂(Ib,Ic)/
        /// ∂(Vbe,Vbc). br = 1 (the round-65 law).</summary>
        private static void BjtPoint(double vbex, double vbcx, double vt,
            double isat, double bf, double va, double ikf,
            out double ic, out double ib, out double fp00, out double fp01,
            out double fp10, out double fp11, out double icf, out double icr,
            out double gmF, out double gmR, out double vce)
        {
            double ef = Math.Exp(vbex / vt);
            double er = Math.Exp(vbcx / vt);
            vce = vbex - vbcx;
            double efac = 1.0, gOA = 0.0;
            if (va > 0.0)
            {
                efac = 1.0 + vce / va;
                if (efac < 0.2) efac = 0.2;
                else if (efac > 5.0) efac = 5.0;
                gOA = isat * (ef - 1.0) / va;
                if (gOA < 0.0) gOA = 0.0;
                else if (gOA > 1.0) gOA = 1.0;
            }
            gmF = isat * ef * efac / vt;
            gmR = isat * er / vt;
            icf = isat * (ef - 1.0) * efac;
            icr = isat * (er - 1.0);
            ic = icf - 0.5 * isat * (er - 1.0);
            double phi = 1.0, dphi = 0.0;
            if (ikf > 0.0)
            {
                double picf = icf < 50.0 * ikf ? icf : 50.0 * ikf;
                phi = 1.0 + picf / ikf;
                if (phi < 0.05) phi = 0.05;
                dphi = icf < 50.0 * ikf ? gmF / ikf : 0.0;
            }
            ib = (isat / bf) * (ef - 1.0) * phi + isat * (er - 1.0);
            double gBE = (isat / bf)
                * ((ef / vt) * phi + (ef - 1.0) * dphi);
            fp00 = gBE;
            fp01 = isat * er / vt;
            fp10 = gmF + gOA;
            fp11 = -(0.5 * gmR + gOA);
        }

        private static double Softplus(double x)
        {
            if (x > 40.0) return x;
            if (x < -40.0) return Math.Exp(x);
            return Math.Log(1.0 + Math.Exp(x));
        }

        private static double Sigmoid(double x)
        {
            if (x > 40.0) return 1.0;
            if (x < -40.0) return 0.0;
            return 1.0 / (1.0 + Math.Exp(-x));
        }

        /// <summary>Round-65.2: the MOSFET channel law at internal
        /// voltages — level-1 with the softplus-smoothed overdrive
        /// (weak inversion becomes the additive windowed
        /// subthreshold term), the velocity-saturation effective
        /// overdrive a(vov), mobility degradation (1+θ·a), and the
        /// Vth/Kp temperature coefficients. Returns Id and the
        /// internal derivatives ∂Id/∂Vgs, ∂Id/∂Vds.</summary>
        private static void MosEval(SchematicComponent mc, double tempC,
            double vt, double vthBase, double vgsI, double vdsI,
            out double id, out double fg, out double fd)
        {
            double vth = vthBase
                + (mc != null ? mc.MosVthTcPerC : -0.002) * (tempC - 25.0);
            if (vth < 0.0) vth = 0.0;
            double kp0 = mc != null && mc.MosKp > 0.0 ? mc.MosKp : 3.50;
            double kp = kp0 * (1.0
                + (mc != null ? mc.MosKpTcPerC : -0.0045) * (tempC - 25.0));
            if (kp < 0.0) kp = 0.0;
            double lam = mc != null ? mc.MosLambda : 0.001;
            double theta = mc != null ? Math.Max(0.0, mc.MosTheta) : 0.0;
            double vc = mc != null ? Math.Max(0.0, mc.MosVcV) : 0.0;
            double vov = vgsI - vth;
            double vovE = vt * Softplus(vov / vt);
            double sfac = Sigmoid(vov / vt);
            double effA, ap;
            if (vc > 0.0)
            {
                double den = 1.0 + vovE / vc;
                effA = vovE / den;
                ap = 1.0 / (den * den);
            }
            else { effA = vovE; ap = 1.0; }
            double dth = 1.0 + theta * effA;
            if (dth < 0.05) dth = 0.05;
            double fVal, fA, fd0;
            if (vdsI < 0.0)
            {
                // Local RG-S fix: a turned-on MOSFET conducts in
                // REVERSE through the same channel — the level-1
                // triode law is symmetric about Vds = 0, and the
                // body diode is NOT the only reverse path while the
                // gate is driven. Zeroing the channel here (the
                // previous R82.11.9 guard) left only the body diode
                // on the RG-S turn-on edge: the drain undershoots to
                // -0.48 V, the channel vanishes, the body diode
                // pushes the drain back to +3.5 V and the march
                // limit-cycles (0.03 -> 4.0 -> -0.8 -> 1.6 V, every
                // turn-on substep exhausted + retried).
                // Keep the reverse triode law with the lambda factor
                // frozen at 1: the channel-length-modulation term
                // lam*baseI is NEGATIVE for baseI < 0 and was the
                // negative output conductance that ran Newton away to
                // -kV past ~-400 V. Past -effA the current saturates
                // at the value reached at -effA (never unbounded).
                if (vdsI > -effA)
                {
                    double baseI = effA * vdsI - 0.5 * vdsI * vdsI;
                    fVal = kp * baseI;
                    fA = kp * vdsI;
                    fd0 = kp * (effA - vdsI);
                }
                else
                {
                    fVal = -1.5 * kp * effA * effA;
                    fA = -3.0 * kp * effA;
                    fd0 = 0.0;
                }
            }
            else if (vdsI < effA)
            {
                double lf = 1.0 + lam * vdsI;
                if (lf < 0.05) lf = 0.05;
                double baseI = effA * vdsI - 0.5 * vdsI * vdsI;
                fVal = kp * baseI * lf;
                fA = kp * vdsI * lf;
                fd0 = kp * ((effA - vdsI) * lf + lam * baseI);
            }
            else
            {
                double lf = 1.0 + lam * vdsI;
                fVal = 0.5 * kp * effA * effA * lf;
                fA = kp * effA * lf;
                fd0 = 0.5 * kp * effA * effA * lam;
            }
            double idSq = fVal / dth;
            double fgI = sfac * ap * (fA * dth - theta * fVal)
                / (dth * dth);
            double fdI = fd0 / dth;
            // Additive windowed subthreshold: peaks at Vth, dies
            // 20·n·Vt either side, swings with sign(Vds).
            double subN = mc != null ? mc.MosSubN : 1.5;
            if (subN < 0.05) subN = 0.05;
            double nvt = subN * vt;
            double u = vov / nvt;
            double gu, dgu;
            if (u > 20.0) { double e = Math.Exp(-u); gu = e; dgu = -e; }
            else if (u < -20.0) { double e = Math.Exp(u); gu = e; dgu = e; }
            else
            {
                double eu = Math.Exp(u);
                double den2 = 1.0 + eu * eu;
                gu = eu / den2;
                dgu = gu * (1.0 - 2.0 * eu * eu / den2);
            }
            double av = Math.Abs(vdsI);
            double sgn = vdsI == 0.0 ? 0.0
                : (1.0 - Math.Exp(-av / vt)) * (vdsI > 0.0 ? 1.0 : -1.0);
            double is0 = kp * nvt * nvt;
            double idSub = is0 * gu * sgn;
            double dsubG = is0 * sgn * dgu / nvt;
            double dsubD = is0 * gu * Math.Exp(-av / vt) / vt;
            id = idSq + idSub;
            fg = fgI + dsubG;
            fd = fdI + dsubD;
        }

        /// <summary>Round-65.2: the gate-drain charge in the
        /// reversed variable w = VG−VD (NMOS: the Cgd junction
        /// forward is w; PMOS mirrors). Saturation extends
        /// linearly so the charge keeps growing with w.</summary>
        private static void MosQgdCharge(ElM m, double w, double cgd,
            out double q, out double cq)
        {
            double u2 = m.Nch ? w : -w;
            double qj, cj;
            JunctionCharge(u2, cgd, true, out qj, out cj);
            q = m.Nch ? qj : -qj;
            cq = cj;
        }

        /// <summary>Round-65.2: the channel trust-region limiter
        /// (the MOSFET analogue of PnjLimit): the eval voltage
        /// walks from the last LIMITED point toward the raw
        /// terminal voltage in ≤0.75 V tanh-smoothed steps.
        /// Identity at convergence; the stored point is the
        /// limited one (round-65.1b's march guard reads the
        /// engagement flag).</summary>
        /// <summary>Round-65.2/82.11.9 (local): the Vds trust-region
        /// walk (the SPICE DEVlimvds role). A turn-on edge re-linearizes
        /// the channel from the off/saturation point (Vds = bus) with the
        /// gate already high: the saturation gds is tiny, so a direct
        /// Newton step extrapolates the ~70 A sat current through the
        /// transformer's h/Lm conductance to kV of reverse Vds, and the
        /// march limit-cycles between +bus and -kV on every switch edge.
        /// Walking DOWN geometrically from the high-Vds region lets the
        /// evaluation point land in the triode knee (large gds) instead
        /// of skipping over it; identity at convergence.</summary>
        private double MosLimitVds(double vold, double vnew)
        {
            if (vold > 3.0 && vnew < vold - 0.75)
            {
                double walked = vold > 6.0 ? vold * 0.25 : vold - 1.0;
                if (vnew > walked) walked = vnew;
                if (walked < 0.25) walked = 0.25;
                _limEngaged = true;
                return walked;
            }
            if (vold <= 3.0 && vnew > 3.75)
            {
                double walked = vold > 0.75
                    ? vold * 4.0
                    : 3.0 + Math.Log(1.0 + vnew - 3.0);
                if (walked > vnew) walked = vnew;
                _limEngaged = true;
                return walked;
            }
            if (vold < -3.0 && vnew > vold + 0.75)
            {
                double walked = vold < -6.0 ? vold * 0.25 : vold + 1.0;
                if (vnew < walked) walked = vnew;
                if (walked > -0.25) walked = -0.25;
                _limEngaged = true;
                return walked;
            }
            if (vold >= -3.0 && vnew < -3.75)
            {
                double walked = vold < -0.75
                    ? vold * 4.0
                    : -3.0 - Math.Log(1.0 - vnew - 3.0);
                if (walked < vnew) walked = vnew;
                _limEngaged = true;
                return walked;
            }
            return vnew;
        }

        private double MosLimit(double vold, double vnew)
        {
            double d = vnew - vold;
            if (Math.Abs(d) <= 0.75) return vnew;
            // R82.8 (owner root B): scale the step to the march's
            // pass budget — the fixed 0.75 V walk needed 332 passes
            // to traverse the flyback's ~250 V Vds swing and the
            // 14-pass budget never got there (the evaluation point
            // lagged the terminals forever, _limEngaged latched,
            // march=14 d=251.9 on every substep). At least swing/14
            // per pass: 14 passes can now cross any swing.
            // R82.11 (owner bug 5): st = |d|/14 made the walk a
            // GEOMETRIC 13/14 decay (tanh(|d|/st) saturates at 14),
            // leaving (13/14)^14 = 35% of the swing after the 14-pass
            // budget — _limEngaged never cleared and every RG substep
            // exhausted the march. Converges INSIDE the budget.
            // R82.11.7 (owner fix A1): factor 1.7 -> 2.5 —
            // tanh(0.4)*2.5 = 0.954 of the remaining distance per
            // pass (4.6% left, 1e-7 in 11 passes; still inside 14).
            double st = 2.5 * Math.Abs(d);
            if (st < 0.75) st = 0.75;
            // R82.11.9 (local): the 95.4 % geometric walk had no
            // absolute step ceiling — on a switching edge a 1000 V
            // overshoot jumped straight past the diode's 40 V
            // breakdown knee and the MOSFET body diode (RG-S:
            // r11 150.9 -> -894.3 V in one pass, secondary diode
            // into 2 ohm breakdown, march exhausted on every
            // substep). Cap the per-pass step so the solver walks
            // through the clamp regions instead of over them.
            double step = st * Math.Tanh(Math.Abs(d) / st);
            if (step > 60.0) step = 60.0;
            _limEngaged = true;
            return vold + (d > 0.0 ? step : -step);
        }

        /// <summary>Round-65: the MOSFET companion — Shichman–
        /// Hodges level-1 (round-65.2: velocity saturation,
        /// mobility degradation, subthreshold, rd/rs, nonlinear
        /// junction charges) in equivalent-drain coordinates (td/ts:
        /// for a P-channel the eq-drain is the physical SOURCE, so
        /// vds' = Vtd−Vts and vgs' are both positive in normal
        /// operation and one stamp serves both polarities). Kp is
        /// fitted to the datasheet Rds(on); the body diode stamps
        /// on its PHYSICAL anode/cathode with the diode's exponent
        /// cap; BVdss avalanches in eq coords (the readback does
        /// not count the avalanche leg — abuse territory); Cgs/
        /// Cgd/Cbd join as backward-Euler companions.</summary>
        private void StampMosfet(double[,] a, double[] b, ElM m,
            double h)
        {
            if (m.Comp != null && m.Comp.Burned)
            {
                m.IdLast = 0.0;
                return;
            }
            SchematicComponent mc = m.Comp;
            double tempC = mc != null ? mc.ThermalTempC
                : AmbientTemperatureC;
            if (double.IsNaN(tempC)) tempC = AmbientTemperatureC;
            double vt = 1.380649e-23 * (tempC + 273.15)
                / 1.602176634e-19;
            if (vt < 0.001) vt = 0.001;
            int td = m.Nch ? m.D : m.S;
            int ts = m.Nch ? m.S : m.D;
            double vds = Volts(td) - Volts(ts);
            double vgs = m.Nch ? Volts(m.G) - Volts(ts)
                : Volts(td) - Volts(m.G);
            double vth = mc != null ? mc.MosVth : 3.5;
            double gamma = mc != null ? mc.MosGamma : 0.0;
            if (gamma > 0.0)
            {
                // Bulk effect: source-bulk reverse bias raises
                // |Vth| by gamma·(√(phi+Vbsr) − √phi).
                double phi = mc.MosPhi > 0.01 ? mc.MosPhi : 0.6;
                double vbsr = m.Nch ? Volts(m.S) - Volts(m.B)
                    : Volts(m.B) - Volts(m.S);
                double arg = phi + vbsr;
                if (arg < 0.001) arg = 0.001;
                vth += gamma * (Math.Sqrt(arg) - Math.Sqrt(phi));
                if (vth < 0.0) vth = 0.0;
            }
            // Round-65.2: trust-region limited eval voltages
            // (MosLimit), the level-1 law with velocity
            // saturation / mobility degradation / subthreshold
            // (MosEval), and the rd/rs series iteration. The
            // Norton pair expands at the LIMITED voltages;
            // identity at convergence.
            double vgsL = MosLimit(m.VgsLin, vgs);
            double vdsL = MosLimitVds(m.VdsLin, vds);
            m.VgsLin = vgsL;
            m.VdsLin = vdsL;
            double rdM = mc != null ? Math.Max(0.0, mc.MosRdOhm) : 0.0;
            double rsM = mc != null ? Math.Max(0.0, mc.MosRsOhm) : 0.0;
            bool seriesM = (rdM + rsM) > 0.0;
            double vgsI = vgsL, vdsI = vdsL;
            double idch = 0.0, fgM = 0.0, fdM = 0.0;
            int itersM = seriesM ? 3 : 1;
            for (int itM = 0; itM < itersM; itM++)
            {
                MosEval(mc, tempC, vt, vth, vgsI, vdsI,
                    out idch, out fgM, out fdM);
                if (seriesM)
                {
                    vgsI = vgsL - idch * rsM;
                    vdsI = vdsL - idch * (rsM + rdM);
                }
            }
            double denM = 1.0 + fgM * rsM + fdM * (rsM + rdM);
            double gm = fgM / denM;
            double gds = fdM / denM;
            double ieq = idch - gm * vgsL - gds * vdsL;
            // Round-65.1: keep the channel Norton pair for the
            // committed-point refresh (eq-drain coords).
            m.IdIeq = ieq;
            m.IdGm = gm;
            m.IdGds = gds;
            if (_stampMatrix)
            {
                // Round-65.1: ROWS, not vertices (see StampBjt) —
                // datum/unused rows dropped, StampG-style.
                int rTd = RowOf(td);
                int rTs = RowOf(ts);
                int rG = RowOf(m.G);
                if (m.Nch)
                {
                    if (rTd >= 0)
                    {
                        if (rG >= 0) a[rTd, rG] += gm;
                        if (rTs >= 0) a[rTd, rTs] -= gm;
                        a[rTd, rTd] += gds;
                        if (rTs >= 0) a[rTd, rTs] -= gds;
                    }
                    if (rTs >= 0)
                    {
                        if (rG >= 0) a[rTs, rG] -= gm;
                        a[rTs, rTs] += gm;
                        if (rTd >= 0) a[rTs, rTd] -= gds;
                        a[rTs, rTs] += gds;
                    }
                }
                else
                {
                    if (rTd >= 0)
                    {
                        a[rTd, rTd] += gm;
                        if (rG >= 0) a[rTd, rG] -= gm;
                        a[rTd, rTd] += gds;
                        if (rTs >= 0) a[rTd, rTs] -= gds;
                    }
                    if (rTs >= 0)
                    {
                        if (rTd >= 0) a[rTs, rTd] -= gm;
                        if (rG >= 0) a[rTs, rG] += gm;
                        if (rTd >= 0) a[rTs, rTd] -= gds;
                        a[rTs, rTs] += gds;
                    }
                }
            }
            AddRhs(b, td, -ieq);
            AddRhs(b, ts, ieq);
            double bvd = mc != null ? mc.MosBodyBv : 0.0;
            if (bvd > 0.0 && vds > bvd)
            {
                // Avalanche conductance kept disabled locally: on the
                // generic nmos (MosBodyBv 100 V, 0.25 W) in a 150 V
                // flyback the hard 0.05 S shunt burns the FET and
                // destabilizes Newton. Proper energy-limited avalanche
                // law is a separate task; see local report.
                // double t = (vds - bvd) / 5.0;
                // double sm = t > 8.0 ? 1.0
                //     : 1.0 / (1.0 + Math.Exp(-t));
                // StampG(a, td, ts, 0.05 * sm);
                // _limEngaged = true;
            }
            // Body diode on its physical junction.
            double isB = mc != null && mc.MosBodyIs > 0.0
                ? mc.MosBodyIs : 1e-12;
            int na = m.Nch ? m.B : m.D;
            int nk = m.Nch ? m.D : m.B;
            double vbd = Volts(na) - Volts(nk);
            // R82.11 (owner bug 5): the 100 A-class cap (the
            // StampDiode law) — the 40-exponent floor here stamped
            // gd ~9.1e7 S (MosBodyIs 1e-11) and wrecked the matrix.
            double xcap = Math.Log(100.0 / isB);
            if (xcap > 90.0) xcap = 90.0;
            // Round-65.1: the pnjlim walk (StampBjt's law) under
            // the exponent cap — vbd from a −2 V step otherwise
            // parks on the cap boundary with a ~1e6 A tangent
            // current and the committed point never lands.
            double vlim = PnjLimit(m.VbdLin, vbd, vt, isB);
            if (vlim > xcap * vt) { vlim = xcap * vt; _limEngaged = true; }
            // R82.8.1 (owner fix 1): store the STAMPED (walked and
            // cap-clamped) point, the BJT's VbeLin law — the raw
            // store built a period-2 Newton cycle (stamp at vcap ->
            // terminal 0.402 -> raw vold 1.114 -> negative log arg ->
            // vcrit 0.206 -> terminal 1.114 -> forever, d=0.678) and
            // every commit gate froze on it.
            m.VbdLin = vlim;
            double ed = Math.Exp(vlim / vt);
            double gd = isB * ed / vt;
            double idio = isB * (ed - 1.0);
            double ieqd = idio - gd * vlim;
            m.DiGd = gd;
            m.DiIeq = ieqd;
            StampG(a, na, nk, gd);
            AddRhs(b, na, -ieqd);
            AddRhs(b, nk, ieqd);
            // Physical drain current (into D): channel leg plus
            // the diode leg through the drain terminal.
            m.IdLast = (m.Nch ? idch : -idch)
                + (m.Nch ? -idio : idio);
            if (h > 0.0 && mc != null)
            {
                // Round-65.2: Cgs stays the linear companion on
                // the committed terminal history; Cgd (reversed
                // variable w = VG−VD) and Cbd are nonlinear
                // junction charges.
                StampCapBE(a, b, m.G, m.S, mc.MosCgsF, h, m.VgsPrev);
                if (mc.MosCgdF > 0.0)
                {
                    double w = Volts(m.G) - Volts(m.D);
                    double q0, cg;
                    MosQgdCharge(m, w, mc.MosCgdF, out q0, out cg);
                    StampChargeBE(a, b, m.G, m.D, 1.0, w, q0, cg, h, m.QgdP);
                }
                if (mc.MosCbdF > 0.0)
                {
                    double vbdq = Volts(na) - Volts(nk);
                    double q0, cq;
                    JunctionCharge(vbdq, mc.MosCbdF, false, out q0, out cq);
                    StampChargeBE(a, b, na, nk, 1.0, vbdq, q0, cq, h, m.QbdP);
                }
            }
        }

        /// <summary>Round-66: the IGBT channel law at internal
        /// voltages — the MOSFET level-1 core (softplus overdrive,
        /// velocity saturation, mobility degradation, windowed
        /// subthreshold) in eq-drain coordinates with the pn-drop
        /// already subtracted by the caller (vceI is VCE−Vp). Kp is
        /// fitted to the IRGB20B60PD1 VCE(on) typ point (15 V,
        /// 13 A → 2.05 V); Vth/Kp carry the mirror's temperature
        /// coefficients. Returns Ic and ∂Ic/∂Vge, ∂Ic/∂VCE′.</summary>
        private static void IgEval(SchematicComponent mc, double tempC,
            double vt, double vgeI, double vceI,
            out double id, out double fg, out double fd)
        {
            double vth = mc != null ? mc.IgVthV : 4.0;
            vth += (mc != null ? mc.IgVthTcPerC : -0.008)
                * (tempC - 25.0);
            if (vth < 0.0) vth = 0.0;
            double kp0 = mc != null && mc.IgKp > 0.0 ? mc.IgKp : 3.54;
            double kp = kp0 * (1.0
                + (mc != null ? mc.IgKpTcPerC : -0.0045)
                * (tempC - 25.0));
            if (kp < 0.0) kp = 0.0;
            double lam = mc != null ? mc.IgLambda : 0.003;
            double theta = mc != null ? Math.Max(0.0, mc.IgTheta) : 0.02;
            double vc = mc != null ? Math.Max(0.0, mc.IgVcV) : 6.0;
            double vov = vgeI - vth;
            double vovE = vt * Softplus(vov / vt);
            double sfac = Sigmoid(vov / vt);
            double effA, ap;
            if (vc > 0.0)
            {
                double den = 1.0 + vovE / vc;
                effA = vovE / den;
                ap = 1.0 / (den * den);
            }
            else { effA = vovE; ap = 1.0; }
            double dth = 1.0 + theta * effA;
            if (dth < 0.05) dth = 0.05;
            double fVal, fA, fd0;
            if (vceI < effA)
            {
                double lf = 1.0 + lam * vceI;
                if (lf < 0.05) lf = 0.05;
                double baseI = effA * vceI - 0.5 * vceI * vceI;
                fVal = kp * baseI * lf;
                fA = kp * vceI * lf;
                fd0 = kp * ((effA - vceI) * lf + lam * baseI);
            }
            else
            {
                double lf = 1.0 + lam * vceI;
                fVal = 0.5 * kp * effA * effA * lf;
                fA = kp * effA * lf;
                fd0 = 0.5 * kp * effA * effA * lam;
            }
            double idSq = fVal / dth;
            double fgI = sfac * ap * (fA * dth - theta * fVal)
                / (dth * dth);
            double fdI = fd0 / dth;
            double subN = mc != null ? mc.IgSubN : 1.5;
            if (subN < 0.05) subN = 0.05;
            double nvt = subN * vt;
            double u = vov / nvt;
            double gu, dgu;
            if (u > 20.0) { double e = Math.Exp(-u); gu = e; dgu = -e; }
            else if (u < -20.0) { double e = Math.Exp(u); gu = e; dgu = e; }
            else
            {
                double eu = Math.Exp(u);
                double den2 = 1.0 + eu * eu;
                gu = eu / den2;
                dgu = gu * (1.0 - 2.0 * eu * eu / den2);
            }
            double av = Math.Abs(vceI);
            double sgn = vceI == 0.0 ? 0.0
                : (1.0 - Math.Exp(-av / vt)) * (vceI > 0.0 ? 1.0 : -1.0);
            double is0 = kp * nvt * nvt;
            double idSub = is0 * gu * sgn;
            double dsubG = is0 * sgn * dgu / nvt;
            double dsubD = is0 * gu * Math.Exp(-av / vt) / vt;
            id = idSq + idSub;
            fg = fgI + dsubG;
            fd = fdI + dsubD;
        }

        /// <summary>Round-66: the IGBT companion — StampMosfet's
        /// row law in eq-drain coords (td = C physical) with the
        /// pn-drop offset current folded into the Norton constant:
        /// Ic = gm·VGE + gds·VCE + C0 with C0 = ieq − gds·Vp, so at
        /// convergence (limited voltages at the terminals) the
        /// companion reproduces the channel exactly. The co-pack
        /// freewheel diode (anode E, cathode C) stamps through its
        /// series Rs fold (ge = gd/(1+gd·Rs), the round-16 Norton
        /// consistency — gd and idd always derive from ONE clamped
        /// exponent); the BV knee avalanches like the MOSFET's.
        /// Caps: Cge linear, Cgc the Miller junction charge in
        /// VG−VC (satExtend), Cce linear.</summary>
        private void StampIgbt(double[,] a, double[] b, ElG g, double h)
        {
            SchematicComponent gc = g.Comp;
            if (gc != null && gc.Burned)
            {
                g.IcLast = 0.0;
                return;
            }
            double tempC = gc != null ? gc.ThermalTempC
                : AmbientTemperatureC;
            if (double.IsNaN(tempC)) tempC = AmbientTemperatureC;
            double vt = 1.380649e-23 * (tempC + 273.15)
                / 1.602176634e-19;
            if (vt < 0.001) vt = 0.001;
            int td = g.C;
            int ts = g.E;
            double vce = Volts(td) - Volts(ts);
            double vge = Volts(g.G) - Volts(ts);
            double vp = gc != null ? gc.IgVpV : 0.85;
            double vgsL = MosLimit(g.VgeLin, vge);
            double vdsL = MosLimit(g.VceLin, vce - vp);
            g.VgeLin = vgsL;
            g.VceLin = vdsL;
            double rdI = gc != null ? Math.Max(0.0, gc.IgRdOhm) : 0.004;
            double rsI = gc != null ? Math.Max(0.0, gc.IgRsOhm) : 0.004;
            bool seriesI = (rdI + rsI) > 0.0;
            double vgeI = vgsL, vceI = vdsL;
            double ich = 0.0, fgI = 0.0, fdI = 0.0;
            int itersI = seriesI ? 3 : 1;
            for (int itI = 0; itI < itersI; itI++)
            {
                IgEval(gc, tempC, vt, vgeI, vceI,
                    out ich, out fgI, out fdI);
                if (seriesI)
                {
                    vgeI = vgsL - ich * rsI;
                    vceI = vdsL - ich * (rsI + rdI);
                }
            }
            double denI = 1.0 + fgI * rsI + fdI * (rsI + rdI);
            double gm = fgI / denI;
            double gds = fdI / denI;
            double ieq = ich - gm * vgsL - gds * vdsL;
            g.IdIeq = ieq;
            g.IdGm = gm;
            g.IdGds = gds;
            if (_stampMatrix)
            {
                // NMOS rows (td = C physical; see StampMosfet).
                int rTd = RowOf(td);
                int rTs = RowOf(ts);
                int rG = RowOf(g.G);
                if (rTd >= 0)
                {
                    if (rG >= 0) a[rTd, rG] += gm;
                    if (rTs >= 0) a[rTd, rTs] -= gm;
                    a[rTd, rTd] += gds;
                    if (rTs >= 0) a[rTd, rTs] -= gds;
                }
                if (rTs >= 0)
                {
                    if (rG >= 0) a[rTs, rG] -= gm;
                    a[rTs, rTs] += gm;
                    if (rTd >= 0) a[rTs, rTd] -= gds;
                    a[rTs, rTs] += gds;
                }
            }
            double c0 = ieq - gds * vp;
            AddRhs(b, td, -c0);
            AddRhs(b, ts, c0);
            double bv = gc != null ? gc.IgBvV : 600.0;
            if (bv > 0.0 && vce > bv)
            {
                double t = (vce - bv) / 5.0;
                double sm = t > 8.0 ? 1.0
                    : 1.0 / (1.0 + Math.Exp(-t));
                StampG(a, td, ts, 0.05 * sm);
            }
            // Co-pack diode: anode E → cathode C, series-Rs fold.
            double isD = gc != null && gc.IgDiodeIs > 0.0
                ? gc.IgDiodeIs : 1e-11;
            int na = g.E, nk = g.C;
            double vd = Volts(na) - Volts(nk);
            // R82.11 (owner bug 5): the 100 A-class cap, same as the
            // MOSFET body diode above.
            double xcap = Math.Log(100.0 / isD);
            if (xcap > 90.0) xcap = 90.0;
            double vlim = PnjLimit(g.VdLin, vd, vt, isD);
            if (vlim > xcap * vt) { vlim = xcap * vt; _limEngaged = true; }
            g.VdLin = vlim;   // R82.8.1 (owner fix 1): the stamped point
            double ed = Math.Exp(vlim / vt);
            double gd0 = isD * ed / vt;
            double idd = isD * (ed - 1.0);
            double rsD = gc != null
                ? Math.Max(0.0, gc.IgDiodeRsOhm) : 0.06;
            double geD = gd0 / (1.0 + gd0 * rsD);
            double ieqD = (idd - gd0 * vlim) / (1.0 + gd0 * rsD);
            g.DiGd = geD;
            g.DiIeq = ieqD;
            StampG(a, na, nk, geD);
            AddRhs(b, na, -ieqD);
            AddRhs(b, nk, ieqD);
            // Terminal collector current at the stamp point
            // (CommitHistory refreshes it at the committed point).
            g.IcLast = ich - (geD * vd + ieqD);
            if (h > 0.0 && gc != null)
            {
                StampCapBE(a, b, g.G, g.E, gc.IgCgeF, h, g.VgePrev);
                if (gc.IgCgcF > 0.0)
                {
                    double w = Volts(g.G) - Volts(g.C);
                    double q0, cg;
                    JunctionCharge(w, gc.IgCgcF, true, out q0, out cg);
                    StampChargeBE(a, b, g.G, g.C, 1.0, w, q0, cg, h,
                        g.QgcP);
                }
                StampCapBE(a, b, g.C, g.E, gc.IgCceF, h, g.VcePrev);
            }
        }

        /// <summary>Round-66: the TRIAC gate branch loading —
        /// G→MT1 through Rg behind the fixed junction drop
        /// (±TriVg0V), with the soft (Rg + 1 kΩ) slope inside the
        /// dead-band (the mirror law). Returns the gate current
        /// (into G) and its conductance at the operating point.</summary>
        private static void TriacGate(SchematicComponent tc, double vg,
            out double ig, out double gg)
        {
            double vg0 = tc != null ? Math.Max(0.0, tc.TriVg0V) : 0.85;
            double rg = tc != null && tc.TriRgOhm > 0.0
                ? tc.TriRgOhm : 15.0;
            if (vg > vg0) { ig = (vg - vg0) / rg; gg = 1.0 / rg; }
            else if (vg < -vg0) { ig = (vg + vg0) / rg; gg = 1.0 / rg; }
            else { ig = vg / (rg + 1000.0); gg = 1.0 / (rg + 1000.0); }
        }

        /// <summary>Round-66: the four-quadrant thresholds —
        /// quadrant by (sign Vak, sign Ig): Q1 (−,+→ actually
        /// Vak+, Ig−), Q2 (Vak+, Ig+), Q3 (Vak−, Ig+), Q4 (Vak−,
        /// Ig−). IGT class by quadrant pair (mirror/datasheet),
        /// IL class split I/III vs II/IV.</summary>
        private static void TriacThresholds(SchematicComponent tc,
            double vak, double ig, out double igtq, out double ilq)
        {
            double igt = tc != null ? tc.TriIgtA : 0.025;
            double igt3 = tc != null ? tc.TriIgtQ3A : 0.035;
            double igt4 = tc != null ? tc.TriIgtQ4A : 0.050;
            double il13 = tc != null ? tc.TriIlA : 0.055;
            double il24 = tc != null ? tc.TriIlQ2A : 0.035;
            if (vak >= 0.0)
            {
                if (ig < 0.0) { igtq = igt; ilq = il13; }    // Q1
                else { igtq = igt; ilq = il24; }            // Q2
            }
            else
            {
                if (ig < 0.0) { igtq = igt4; ilq = il24; }  // Q4
                else { igtq = igt3; ilq = il13; }           // Q3
            }
        }

        /// <summary>Round-66: the TRIAC companion — off: leak
        /// conductance + the Cak BE companion. On: the Norton of
        /// Vak = Dir·(VT0 + rd·I) (g = 1/rd, ieq = −Dir·VT0·g so
        /// the branch current A→K is g·Vak + ieq). Firing is
        /// STICKY within the sub-step (a march pass that fired
        /// keeps the on-stamp; the commit follows the stamp
        /// decision and decides dropout at the NEXT stamp — the
        /// mirror discipline that keeps the latch from chattering
        /// on the linearization point). Firing paths: |Ig| over
        /// the quadrant IGT with |Vak| > 0.3 V, breakover
        /// |Vak| ≥ VBO, or the capacitive dV/dt retrigger.</summary>
        private void StampTriac(double[,] a, double[] b, ElT t, double h)
        {
            SchematicComponent tc = t.Comp;
            if (tc != null && tc.Burned)
            {
                t.ItLast = 0.0;
                t.StampOn = false;
                return;
            }
            double vak = Volts(t.A) - Volts(t.K);
            double vg = Volts(t.G) - Volts(t.K);
            double ig, gg;
            TriacGate(tc, vg, out ig, out gg);
            double ieqG = ig - gg * vg;
            StampG(a, t.G, t.K, gg);
            AddRhs(b, t.G, -ieqG);
            AddRhs(b, t.K, ieqG);
            double igtq, ilq;
            TriacThresholds(tc, vak, ig, out igtq, out ilq);
            double ih = tc != null ? tc.TriIhA : 0.030;
            bool on = t.On;
            if (on)
            {
                // Round-66.4: dropout watches the current ALONG
                // the latched direction — reverse current cannot
                // sustain the regenerative pair. (With the main
                // shorted to a 0 V source the on-branch V0 offset
                // alone pumps |I| > Ih through the load forever;
                // the old |It| test then never released the latch
                // — owner TRI main-off = 0.037 A, Dir=1, It<0.)
                double idirLast = (t.Dir < 0 ? -1.0 : 1.0) * t.ItLast;
                if (idirLast < ih) on = false;
                else if (!t.Latched && Math.Abs(t.ItLast) < ilq
                    && Math.Abs(ig) < igtq) on = false;
            }
            else
            {
                double vbo = tc != null ? tc.TriVboV : 700.0;
                double dvdt = tc != null ? tc.TriDvdtVps : 400e6;
                if (Math.Abs(vak) >= vbo) on = true;
                else if (Math.Abs(ig) >= igtq && Math.Abs(vak) > 0.3)
                    on = true;
                else if (h > 0.0
                    && Math.Abs(vak - t.VakPrev) / h >= dvdt
                    && Math.Abs(vak) > 5.0) on = true;
            }
            if (on) t.StickOn = true;
            else if (t.StickOn) on = true;
            t.StampOn = on;
            if (on)
            {
                int d;
                if (Math.Abs(vak) < 0.05 && t.ItLast != 0.0)
                    d = t.ItLast > 0.0 ? 1 : -1;
                else
                    d = vak >= 0.0 ? 1 : -1;
                t.Dir = d;
                double rd = tc != null && tc.TriRdOhm > 0.0
                    ? tc.TriRdOhm : 0.016;
                double gOn = 1.0 / rd;
                double ieqOn = -d
                    * (tc != null ? tc.TriVt0V : 0.90) * gOn;
                t.GStamp = gOn;
                t.IeqStamp = ieqOn;
                StampG(a, t.A, t.K, gOn);
                AddRhs(b, t.A, -ieqOn);
                AddRhs(b, t.K, ieqOn);
            }
            else
            {
                double gleak = tc != null ? tc.TriLeakS : 5e-9;
                t.GStamp = gleak;
                t.IeqStamp = 0.0;
                StampG(a, t.A, t.K, gleak);
            }
            if (tc != null && tc.TriCakF > 0.0 && h > 0.0)
                StampCapBE(a, b, t.A, t.K, tc.TriCakF, h, t.VakPrev);
        }

        /// <summary>Round-66: the DB3-class off-state leak —
        /// DiacLeakA at VBO (datasheet typ ≈ 3.2 µA at 32 V;
        /// IR max 10 µA).</summary>
        private static double DiacLeakConductance(SchematicComponent xc)
        {
            double leakA = xc != null ? xc.DiacLeakA : 3.2e-6;
            double vbo = xc != null && xc.DiacVboV > 0.0
                ? xc.DiacVboV : 32.0;
            double g = leakA / vbo;
            return g > 0.0 ? g : 1e-7;
        }

        /// <summary>Round-66: the DIAC companion — bidirectional
        /// breakover switch: off at the leak conductance until
        /// |V| ≥ VBO (sticky within the sub-step like the TRIAC),
        /// on at V = Dir·(Vo + R·I) until the committed current
        /// falls below IH. The 40 pF device capacitance joins as
        /// a BE companion — the discharge edge is the product.</summary>
        private void StampDiac(double[,] a, double[] b, ElX x, double h)
        {
            SchematicComponent xc = x.Comp;
            if (xc != null && xc.Burned)
            {
                x.ItLast = 0.0;
                x.StampOn = false;
                return;
            }
            double v = Volts(x.A) - Volts(x.K);
            double vbo = xc != null ? xc.DiacVboV : 32.0;
            double ih = xc != null ? xc.DiacIhA : 0.0004;
            bool on = x.On;
            if (on && Math.Abs(x.ItLast) < ih) on = false;
            if (!on && Math.Abs(v) >= vbo) on = true;
            if (on) x.StickOn = true;
            else if (x.StickOn) on = true;
            x.StampOn = on;
            if (on)
            {
                int d = v >= 0.0 ? 1 : -1;
                x.Dir = d;
                double rOn = xc != null && xc.DiacROhm > 0.0
                    ? xc.DiacROhm : 120.0;
                double gOn = 1.0 / rOn;
                double ieqOn = -d
                    * (xc != null ? xc.DiacVf0V : 25.5) * gOn;
                x.GStamp = gOn;
                x.IeqStamp = ieqOn;
                StampG(a, x.A, x.K, gOn);
                AddRhs(b, x.A, -ieqOn);
                AddRhs(b, x.K, ieqOn);
            }
            else
            {
                double gleak = DiacLeakConductance(xc);
                x.GStamp = gleak;
                x.IeqStamp = 0.0;
                StampG(a, x.A, x.K, gleak);
            }
            if (xc != null && xc.DiacCapF > 0.0 && h > 0.0)
                StampCapBE(a, b, x.A, x.K, xc.DiacCapF, h, x.VakPrev);
        }

        /// <summary>Round-66: the filament resistance R(T) —
        /// Rcold·(T/Tamb)^1.2 (cold surge ≈ 14× rated current),
        /// floored at Rcold; a burned filament is 1e12 Ω. The
        /// component's ThermalTempC holds the filament KELVIN
        /// temperature for a lamp (the generic °C body law never
        /// runs on it — AdvanceComponentThermals owns it).</summary>
        private static double LampResistance(SchematicComponent lc)
        {
            if (lc == null || lc.Burned) return 1e12;
            double tK = lc.ThermalTempC;
            if (tK < 150.0) tK = 298.15;   // uninitialised (°C)
            double rcold = lc.LampRcoldOhm > 0.0
                ? lc.LampRcoldOhm : 0.51;
            double r = rcold * Math.Pow(Math.Max(tK, 1.0) / 298.15, 1.2);
            if (r < rcold) r = rcold;
            return r;
        }

        /// <summary>Round-66: the lamp companion — a plain
        /// conductance 1/R(T) (linear within the sub-step; the
        /// filament temperature moves on its own τ law in the
        /// thermal advance). ItLast is refreshed at commit.</summary>
        /// <summary>Round-69: the fuse element's cold resistance —
        /// the part's own field when set, else the catalog law
        /// Rcold ≈ 0.09·In^-0.9 ohm across the glass range
        /// (F0.5A lands 0.168, T5A 0.0211 — the datasheet band).</summary>
        private static double FuseColdResistance(SchematicComponent c)
        {
            if (c != null && c.FuseRcoldOhm > 0.0) return c.FuseRcoldOhm;
            double inn = c != null && c.FuseInA > 0.0 ? c.FuseInA : 1.0;
            double r = 0.09 * Math.Pow(inn, -0.9);
            if (r < 0.001) r = 0.001;
            else if (r > 5.0) r = 5.0;
            return r;
        }

        /// <summary>Round-69: the element resistance at its body
        /// temperature — copper's +0.4 %/degC climb (a fuse near
        /// melt is measurably resistive before it opens), floored
        /// at 80% of cold so a cold soak never goes negative.</summary>
        private double FuseResistance(SchematicComponent c)  // instance: reads AmbientTemperatureC
        {
            double r0 = FuseColdResistance(c);
            double t = c != null ? c.ThermalTempC : AmbientTemperatureC;
            double r = r0 * (1.0 + 0.004 * (t - 25.0));
            double lo = r0 * 0.8;
            return r > lo ? r : lo;
        }

        /// <summary>Round-69: stamp the fuse element at R(T) —
        /// the lamp's shape exactly (a plain conductance the
        /// thermal advance owns the temperature of). A blown
        /// element stamps nothing (open forever).</summary>
        private void StampFuse(double[,] a, double[] b, ElFuse f, double h)
        {
            SchematicComponent c = f.Comp;
            if (c == null || c.Burned) { f.ItLast = 0.0; return; }
            double r = FuseResistance(c);
            StampG(a, f.A, f.B, 1.0 / r);
            f.ItLast = (Volts(f.A) - Volts(f.B)) / r;
        }

        /// <summary>Round-69: hot winding DCR — the copper
        /// +3900 ppm/degC law on the body temperature (the
        /// IndDcrHot precedent applied to both windings).</summary>
        private static double XfDcrHot(double r25, SchematicComponent c)
        {
            if (r25 <= 0.0) return 0.0;
            double t = c != null ? c.ThermalTempC : 25.0;
            double f = 1.0 + 0.00393 * (t - 25.0);
            if (f < 0.2) f = 0.2;
            return r25 * f;
        }

        /// <summary>Round-69: the lagged magnetizing saturation
        /// law — Lm/(1+(Im/Isat)^2) floored at 2% of Lm (the
        /// air-core residue past the knee). Lagged from the
        /// committed Imp like every other history in the engine;
        /// the python mirror held this law stable from T/240 down
        /// to T/12 sub-steps (docs/power-lab-r69.md).</summary>
        private static double XfLmEff(SchematicComponent c, double imp)
        {
            double lm = c != null && c.XfLmH > 0.0 ? c.XfLmH : 1e-3;
            double isat = c != null ? c.XfIsatA : 0.0;
            if (isat <= 0.0) return lm;
            double xx = Math.Abs(imp) / isat;
            if (xx > 50.0) xx = 50.0;
            double e = lm / (1.0 + xx * xx);
            double fl = lm * 0.02;
            return e > fl ? e : fl;
        }

        /// <summary>Round-69: the transformer/choke stamp — a
        /// coupled-inductor 2-port around the eliminated
        /// magnetizing node. With g1 = 1/(R1+Llk1/h) and
        /// k1 = 1−g1·R1 per winding (the LCompanion pair), the
        /// branch currents read i1 = g1(v1−Vm) + k1·i1p and
        /// i2 = g2(v2−n·Vm) + k2·i2p, and the magnetizing KCL
        /// i1 + n·i2 = Imp + (h/LmEff + 1/Rc)·Vm closes the port:
        /// eliminating Vm analytically (denominator
        /// D = 1+α(g1+n²g2), α = 1/(h/LmEff+1/Rc)) gives the
        /// cross-stamped 2-port below. The flux state Imp is
        /// committed in CommitXfmr — the core remembers every
        /// volt-second it has ever seen.</summary>
        private void StampXfmr(double[,] a, double[] b, ElXf x, double h)
        {
            SchematicComponent c = x.Comp;
            if (c == null || c.Burned)
            {
                x.I1Last = 0.0; x.I2Last = 0.0; x.VmLast = 0.0;
                return;
            }
            // R82.11.7 (owner fix A2, adapted to the REAL ElXf state —
            // Imp/I1Prev/I2Prev/Vp1Prev/Vp2Prev; VbdLin/JunctionCharge
            // are ElM fields): the transformer had no entry guard, and
            // the R82.11.6 commit witness put the first |v|>1e9
            // blowup ON the transformer's secondary terminal row.
            // Contain: stamp nothing (open windings), record, let the
            // ladder retry/hold the substep.
            {
                double va1 = Volts(x.A1) - Volts(x.B1);
                double va2 = Volts(x.A2) - Volts(x.B2);
                bool xfBad = !double.IsFinite(x.Imp)
                    || !double.IsFinite(x.I1Prev)
                    || !double.IsFinite(x.I2Prev)
                    || !double.IsFinite(x.Vp1Prev)
                    || !double.IsFinite(x.Vp2Prev)
                    || !double.IsFinite(va1) || !double.IsFinite(va2)
                    || !double.IsFinite(h);
                if (xfBad)
                {
                    _matBadN++;
                    _matBadWhere = "xfmr";
                    _matBadRow = RowSafe(x.A2);
                    _matBadCol = -1;
                    _matBadVal = va2;
                    _matBadH = h; _matBadT = TimeSeconds;
                    if (_matBadFirstT < 0.0)
                    {
                        _matBadFirstT = TimeSeconds;
                        _matBadFirstH = h;
                        _matBadFirstRow = RowSafe(x.A2);
                        _matBadFirstVal = va2;
                        _matBadFirstDev = "xfmr-stamp imp=" + x.Imp
                            + " i1=" + x.I1Prev + " i2=" + x.I2Prev
                            + " vp1=" + x.Vp1Prev + " vp2=" + x.Vp2Prev
                            + " va1=" + va1 + " va2=" + va2;
                    }
                    _stampBadPass = true;
                    x.I1Last = 0.0; x.I2Last = 0.0; x.VmLast = 0.0;
                    return;
                }
            }
            double n = c.XfRatioN > 0.0 ? c.XfRatioN : 1.0;
            double dcr1 = XfDcrHot(c.XfR1Ohm, c);
            double dcr2 = XfDcrHot(c.XfR2Ohm, c);
            double llk1 = Math.Max(0.0, c.XfLlk1H);
            double llk2 = llk1 * n * n;
            double den1 = dcr1 + llk1 / h;
            double den2 = dcr2 + llk2 / h;
            double g1 = den1 > 0.0 ? 1.0 / den1 : 1e9;
            double g2 = den2 > 0.0 ? 1.0 / den2 : 1e9;
            double k1 = 1.0 - g1 * dcr1;
            double k2 = 1.0 - g2 * dcr2;
            double lmEff = XfLmEff(c, x.Imp);
            double gRc = c.XfRcOhm > 0.0 && c.XfRcOhm < 1e11
                ? 1.0 / c.XfRcOhm : 0.0;
            double alpha = 1.0 / (h / lmEff + gRc);
            double D = 1.0 + alpha * (g1 + n * n * g2);
            double ag1 = alpha * g1 / D;
            double G11 = g1 * (1.0 - ag1);
            double G12 = -g1 * alpha * n * g2 / D;
            double G21 = -n * g2 * alpha * g1 / D;
            double G22 = g2 * (1.0 - alpha * n * n * g2 / D);
            double hist1 = k1 * x.I1Prev * (1.0 - ag1)
                - g1 * alpha * n * k2 * x.I2Prev / D
                + g1 * alpha * x.Imp / D;
            double hist2 = k2 * x.I2Prev * (1.0 - alpha * n * n * g2 / D)
                - n * g2 * alpha * k1 * x.I1Prev / D
                + n * g2 * alpha * x.Imp / D;
            StampG(a, x.A1, x.B1, G11);
            StampG(a, x.A2, x.B2, G22);
            if (_stampMatrix)
            {
                int rA1 = RowOf(x.A1), rB1 = RowOf(x.B1);
                int rA2 = RowOf(x.A2), rB2 = RowOf(x.B2);
                if (rA1 >= 0 && rA2 >= 0) a[rA1, rA2] += G12;
                if (rA1 >= 0 && rB2 >= 0) a[rA1, rB2] -= G12;
                if (rB1 >= 0 && rA2 >= 0) a[rB1, rA2] -= G12;
                if (rB1 >= 0 && rB2 >= 0) a[rB1, rB2] += G12;
                if (rA2 >= 0 && rA1 >= 0) a[rA2, rA1] += G21;
                if (rA2 >= 0 && rB1 >= 0) a[rA2, rB1] -= G21;
                if (rB2 >= 0 && rA1 >= 0) a[rB2, rA1] -= G21;
                if (rB2 >= 0 && rB1 >= 0) a[rB2, rB1] += G21;
            }
            AddRhs(b, x.A1, -hist1); AddRhs(b, x.B1, hist1);
            AddRhs(b, x.A2, -hist2); AddRhs(b, x.B2, hist2);
            // Winding self-capacitances (the ElL Cp companion,
            // history from the last solve): these set the SRF.
            double cp1 = Math.Max(0.0, c.XfCp1F);
            if (cp1 > 0.0)
            {
                double gc = cp1 / h;
                StampG(a, x.A1, x.B1, gc);
                double cinj = gc * x.Vp1Prev;
                AddRhs(b, x.A1, cinj);
                AddRhs(b, x.B1, -cinj);
            }
            double cp2 = Math.Max(0.0, c.XfCp2F);
            if (cp2 > 0.0)
            {
                double gc = cp2 / h;
                StampG(a, x.A2, x.B2, gc);
                double cinj = gc * x.Vp2Prev;
                AddRhs(b, x.A2, cinj);
                AddRhs(b, x.B2, -cinj);
            }
            // The primary DCR's Johnson-Nyquist hiss (the ElL
            // Norton law: sigma = sqrt(2kT/(h·Rhot))).
            if (dcr1 > 0.0)
            {
                double tk = Math.Max(200.0, c.ThermalTempC + 273.15);
                double s0 = Math.Sqrt(2.0 * 1.380649e-23 * tk / dcr1);
                double invSqrtH = h > 0.0 ? 1.0 / Math.Sqrt(h) : 0.0;
                double inj = s0 * invSqrtH * NextGaussian();
                AddRhs(b, x.A1, -inj);
                AddRhs(b, x.B1, inj);
            }
            // Stamp-time readbacks at the previous solution.
            double v1 = Volts(x.A1) - Volts(x.B1);
            double v2 = Volts(x.A2) - Volts(x.B2);
            double vm = alpha * (g1 * v1 + n * g2 * v2
                + k1 * x.I1Prev + n * k2 * x.I2Prev - x.Imp) / D;
            x.VmLast = vm;
            x.I1Last = g1 * (v1 - vm) + k1 * x.I1Prev;
            x.I2Last = g2 * (v2 - n * vm) + k2 * x.I2Prev;
        }

        private void StampLamp(double[,] a, double[] b, ElLamp l, double h)
        {
            double r = LampResistance(l.Comp);
            StampG(a, l.A, l.B, 1.0 / r);
            l.ItLast = (Volts(l.A) - Volts(l.B)) / r;
        }

        /// <summary>Round-67: the op-amp stamp — differential input
        /// resistance, bias currents into the inputs (returning via
        /// the v- pin), quiescent draw v+ to v-, and the output as a
        /// Thevenin source: the committed State clamped between the
        /// LIVE rails (minus the part's saturation drops) behind Ro.
        /// Starved rails (below OpMinSupplyV) collapse the drive to
        /// the negative rail — an unpowered op-amp has no gain path,
        /// exactly like the silicon.</summary>
        private void StampOpamp(double[,] a, double[] b, ElOp op, double h)
        {
            SchematicComponent c = op.Comp;
            if (c == null) return;
            double rin = c.OpRinOhm;
            if (rin > 0.0) StampG(a, op.Ip, op.In, 1.0 / rin);
            if (c.Burned) { op.ItLast = 0.0; op.Powered = false; return; }
            double vp = Volts(op.Vp), vn = Volts(op.Vn);
            double supply = vp - vn;
            bool powered = c.OpMinSupplyV > 0.0
                ? supply >= c.OpMinSupplyV : supply > 0.0;
            op.Powered = powered;
            double ro = c.OpRoOhm > 0.0 ? c.OpRoOhm : 1e9;
            double go = 1.0 / ro;
            if (!powered)
            {
                // Starved: the drive collapses to the negative rail
                // through Ro — no gain path around the supply pins.
                op.StampHist = vn;
                op.StampG = 0.0;
                // Round-67 fix: Ro lands on the OUT diagonal
                // directly — StampG(a, Out, Out, go) nets ZERO
                // (va==vb: +2go on the diagonal, -2go on the
                // same cell), so the output conductance never
                // reached the matrix (OP-D/E read go*hist/Rload
                // = 2.64/2.66 V against a 0.02 V rail; OP-C's
                // missing go*Vo term pinned the march witness
                // at delta=0 on the 22 V linear orbit).
                if (_stampMatrix)
                {
                    int rOutD = RowOf(op.Out);
                    if (rOutD >= 0) a[rOutD, rOutD] += go;
                }
                AddRhs(b, op.Out, go * vn);
                op.ItLast = (Volts(op.Out) - vn) * go;
                return;
            }
            double lo = vn + c.OpSatLoDropV;
            double hi = vp - c.OpSatHiDropV;
            if (hi < lo) { double mid = 0.5 * (hi + lo); hi = mid; lo = mid; }
            double aol = c.OpGainAol > 0.0 ? c.OpGainAol : 1e5;
            double wb = c.OpGbxHz > 0.0
                ? 2.0 * Math.PI * c.OpGbxHz / aol : 0.0;
            double wh = wb * h;
            double geff = wb > 0.0 ? aol * wh / (1.0 + wh) : aol;
            double hist = wb > 0.0 ? op.State / (1.0 + wh) : 0.0;
            // Round-67 fix: the internal drive saturates AT the
            // rails — an overshot State (hist > hi) made the secant
            // cut g negative (clamped to 0) and left Vo = hist
            // beyond the rail, so the march could sit on an
            // over-railed "linear" orbit (OP-C read 22.0 V). Clamp
            // hist first; the secant below then lands Vo on the rail.
            if (hist > hi) hist = hi;
            else if (hist < lo) hist = lo;
            // Common-mode window from the previous solution: outside
            // it the part phase-fails to the low rail (LM358 on a
            // below-ground input is the textbook case).
            double vcm = 0.5 * (Volts(op.Ip) + Volts(op.In));
            bool cmOk = vcm <= vp - c.OpCmHiDropV
                && vcm >= vn + c.OpCmLoDropV;
            double g = geff;
            if (!cmOk)
            {
                g = 0.0;
                hist = lo;
            }
            else
            {
                // Secant saturation limiting (the diode-liner
                // precedent): if the linear drive would rail, cut
                // the gain so this stamp's drive lands ON the rail
                // at the previous operating point. The matrix still
                // solves the feedback consistently — stable at any
                // sub-step size (python mirror, round-67).
                // Round-69: Vos shifts the null — the drive law
                // reads (diff - Vos), so a follower sits at
                // Vin - Vos exactly like the silicon.
                double diffPrev = Volts(op.Ip) - Volts(op.In) - c.OpVosV;
                double drive = hist + geff * diffPrev;
                if (drive > hi && diffPrev > 1e-12)
                    g = (hi - hist) / diffPrev;
                else if (drive < lo && diffPrev < -1e-12)
                    g = (lo - hist) / diffPrev;
                if (g < 0.0) g = 0.0;
            }
            // Round-69: open-collector outputs (LM339/LM393) —
            // when the drive wants HIGH the output transistor
            // is OFF: no Ro pull-up to the hi rail at all (a
            // 1 nS leak stands in for the off junction). The
            // external pull-up owns the high state; sunk low
            // states keep the full Ro to the lo rail.
            if (c.OpOpenCollector && hist > 0.5 * (hi + lo)) go = 1e-9;
            op.StampHist = hist;
            op.StampG = g;
            // Thevenin dependent source behind Ro:
            //   go*(Vo - hist - g*(Vip - Vin)) = 0  (KCL at OUT)
            // (Round-67 diag fix above — same direct diagonal;
            // matrix writes gated like every other stamp so the
            // fast path leaves the factored matrix untouched.)
            if (_stampMatrix)
            {
                int rOutD = RowOf(op.Out);
                if (rOutD >= 0) a[rOutD, rOutD] += go;
            }
            AddRhs(b, op.Out, go * hist);
            if (g > 0.0 && _stampMatrix)
            {
                int rOut = RowOf(op.Out);
                int rIp = RowOf(op.Ip);
                int rIn = RowOf(op.In);
                if (rOut >= 0 && rIp >= 0) a[rOut, rIp] -= go * g;
                if (rOut >= 0 && rIn >= 0) a[rOut, rIn] += go * g;
            }
            double ib = c.OpIbiasA;
            if (ib != 0.0)
            {
                AddRhs(b, op.Ip, -ib);
                AddRhs(b, op.In, -ib);
                AddRhs(b, op.Vn, 2.0 * ib);
            }
            double iq = c.OpIqA;
            if (iq != 0.0)
            {
                AddRhs(b, op.Vp, -iq);
                AddRhs(b, op.Vn, iq);
            }
            op.ItLast = (Volts(op.Out)
                - (hist + g * (Volts(op.Ip) - Volts(op.In)))) * go;
        }

        /// <summary>Round-67: commit the op-amp state from the
        /// SOLVED differential input (the stamp's hist + effective
        /// gain, secant-limited), slew-capped against the previous
        /// state and band-clamped around the rails. Abs-max supply
        /// burns the part. Runs on the committed solve like the
        /// lamp filament slice.</summary>
        private void CommitOpamps(double h)
        {
            for (int i = 0; i < _ops.Count; i++)
            {
                ElOp op = _ops[i];
                SchematicComponent c = op.Comp;
                if (c == null) continue;
                double vp = Volts(op.Vp), vn = Volts(op.Vn);
                double supply = vp - vn;
                bool powered = c.OpMinSupplyV > 0.0
                    ? supply >= c.OpMinSupplyV : supply > 0.0;
                if (!c.Burned && c.OpMaxSupplyV > 0.0
                    && (supply > c.OpMaxSupplyV
                        || supply < -c.OpMaxSupplyV))
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                    op.State = vn;
                    op.PLast = 0.0;
                    op.Powered = false;
                    continue;
                }
                if (c.Burned || !powered)
                {
                    op.State = vn;
                    op.PLast = 0.0;
                    op.Powered = false;
                    continue;
                }
                double diff = Volts(op.Ip) - Volts(op.In) - c.OpVosV;
                double ns = op.StampHist + op.StampG * diff;
                double sr = c.OpSlewVUs > 0.0 ? c.OpSlewVUs * 1e6 : 0.0;
                if (sr > 0.0)
                {
                    double mx = sr * h;
                    double d = ns - op.State;
                    if (d > mx) ns = op.State + mx;
                    else if (d < -mx) ns = op.State - mx;
                }
                double lo = vn + c.OpSatLoDropV;
                double hi = vp - c.OpSatHiDropV;
                // Round-67 fix: State IS the internal drive voltage —
                // it saturates at the rails, not a loose band beyond
                // them (the old +0.25*supply+1 band fed the hist
                // overshoot above and let OP-C orbit at 22 V).
                double bandLo = lo;
                double bandHi = hi;
                if (ns < bandLo) ns = bandLo;
                else if (ns > bandHi) ns = bandHi;
                op.State = ns;
                op.Powered = true;
                op.PLast = Math.Max(0.0, supply) * c.OpIqA
                    + Math.Abs(Volts(op.Out) * op.ItLast);
            }
        }

        /// <summary>Round-69: commit the transformer state from
        /// the SOLVED winding voltages — the same elimination as
        /// the stamp, then Imp += (h/LmEff)·Vm (the flux memory)
        /// and the leakage histories advance. Sustained volts
        /// past ~1.75× the primary rating puncture the
        /// insulation (winding opens) after a 10 ms hold — the
        /// diode-law semantics on the winding.</summary>
        private void CommitXfmr(double h)
        {
            for (int i = 0; i < _xfs.Count; i++)
            {
                ElXf x = _xfs[i];
                SchematicComponent c = x.Comp;
                if (c == null) continue;
                double v1 = Volts(x.A1) - Volts(x.B1);
                double v2 = Volts(x.A2) - Volts(x.B2);
                x.Vp1Prev = v1;
                x.Vp2Prev = v2;
                if (c.Burned)
                {
                    x.I1Prev = 0.0; x.I2Prev = 0.0;
                    x.I1Last = 0.0; x.I2Last = 0.0; x.VmLast = 0.0;
                    continue;
                }
                double n = c.XfRatioN > 0.0 ? c.XfRatioN : 1.0;
                double dcr1 = XfDcrHot(c.XfR1Ohm, c);
                double dcr2 = XfDcrHot(c.XfR2Ohm, c);
                double llk1 = Math.Max(0.0, c.XfLlk1H);
                double llk2 = llk1 * n * n;
                double den1 = dcr1 + llk1 / h;
                double den2 = dcr2 + llk2 / h;
                double g1 = den1 > 0.0 ? 1.0 / den1 : 1e9;
                double g2 = den2 > 0.0 ? 1.0 / den2 : 1e9;
                double k1 = 1.0 - g1 * dcr1;
                double k2 = 1.0 - g2 * dcr2;
                double lmEff = XfLmEff(c, x.Imp);
                double gRc = c.XfRcOhm > 0.0 && c.XfRcOhm < 1e11
                    ? 1.0 / c.XfRcOhm : 0.0;
                double alpha = 1.0 / (h / lmEff + gRc);
                double D = 1.0 + alpha * (g1 + n * n * g2);
                double vm = alpha * (g1 * v1 + n * g2 * v2
                    + k1 * x.I1Prev + n * k2 * x.I2Prev - x.Imp) / D;
                x.VmLast = vm;
                x.I1Last = g1 * (v1 - vm) + k1 * x.I1Prev;
                x.I2Last = g2 * (v2 - n * vm) + k2 * x.I2Prev;
                x.I1Prev = x.I1Last;
                x.I2Prev = x.I2Last;
                x.Imp += (h / lmEff) * vm;
                if (x.Imp > 1e7) x.Imp = 1e7;
                else if (x.Imp < -1e7) x.Imp = -1e7;
                if (c.XfVratedV > 0.0
                    && Math.Abs(v1) > 1.75 * c.XfVratedV)
                {
                    x.HoldS += h;
                    if (x.HoldS >= 0.010)
                    {
                        c.Burned = true;
                        _pendingBurned.Add(c.Id);
                        x.I1Prev = 0.0; x.I2Prev = 0.0;
                    }
                }
                else
                {
                    x.HoldS = 0.0;
                }
            }
        }

        /// <summary>Round-30f (run-3): the Shockley diode, stamped
        /// exactly like StampBjt — linearized from the previous
        /// solution with junction limiting, as a Norton equivalent.
        /// Forward: I = Is·(e^(Vd/nVt) − 1) with the exponent capped
        /// at 45 (finite exp, conditioned matrix; the cap scales
        /// with n·Vt so every family's op point — 0.3 V schottky to
        /// 2.1 V LED — is reachable by the sub-step walk). Reverse:
        /// leakage ≈ −Is; beyond the breakdown
        /// knee the piecewise clamp region (slope 1/Rdyn) is the
        /// zener/tvs IV — and the avalanche a standard part only
        /// reaches on its way to the burn detector. The depletion
        /// capacitance joins as a backward-Euler companion on the
        /// terminal-voltage history (Vprev, committed with the L's);
        /// the LED's emission reads the branch current live.</summary>
        private void StampDiode(double[,] a, double[] b, ElD d, double h)
        {
            SchematicComponent dc = d.Comp;
            if (dc != null && dc.Burned)
            {
                d.IfLast = 0.0;
                if (string.Equals(dc.DiodeKind, "led",
                        StringComparison.Ordinal))
                    dc.DiodeLight = 0.0;
                    dc.DiodeLightSmooth = 0.0;
                return;
            }
            double tempC = dc != null
                ? dc.ThermalTempC : AmbientTemperatureC;
            if (double.IsNaN(tempC)) tempC = AmbientTemperatureC;
            double vt = 1.380649e-23 * (tempC + 273.15)
                / 1.602176634e-19;
            if (vt < 0.001) vt = 0.001;
            double vd = Volts(d.A) - Volts(d.K);
            // R82.11.4: the R82.11.2 run named diode#0 as the first
            // non-finite writer, but the exact law replica (the whole
            // input grid incl. temp 1e6 C) is NaN-free for finite
            // inputs — so a poisoned INPUT reached the stamp. Contain
            // it here, record the full law state, stamp a bounded
            // off-state, and let the ladder retry the substep.
            if (!double.IsFinite(vd)
                || (dc != null && !double.IsFinite(dc.ThermalTempC))
                || !double.IsFinite(d.VdLin) || !double.IsFinite(h))
            {
                _matBadN++;
                _matBadWhere = "dentry";
                _matBadRow = RowSafe(d.A); _matBadCol = RowSafe(d.K);
                _matBadVal = vd;
                _matBadH = h; _matBadT = TimeSeconds;
                if (_matBadFirstT < 0.0)
                {
                    _matBadFirstT = TimeSeconds;
                    _matBadFirstH = h;
                    _matBadFirstRow = RowSafe(d.A);
                    _matBadFirstDev = "diode-entry vd=" + vd
                        + " vdl=" + d.VdLin + " vp=" + d.Vprev
                        + " gl=" + d.GLast + " lg=" + d.LastG
                        + " T=" + (dc != null ? dc.ThermalTempC : -1)
                        + " isat=" + (dc != null ? dc.DiodeIs : -1)
                        + " n=" + (dc != null ? dc.DiodeN : -1)
                        + " cj0=" + (dc != null ? dc.DiodeCj0F : -1)
                        + " vj=" + (dc != null ? dc.DiodeVjV : -1)
                        + " tau=" + (dc != null ? dc.DiodeTauRevS : -1);
                }
                _stampBadPass = true;
                double gOff = dc != null && dc.DiodeLeakA > 0.0
                    && dc.DiodeMaxReverseV > 1e-9
                    ? dc.DiodeLeakA / dc.DiodeMaxReverseV : 1e-9;
                if (gOff <= 0.0) gOff = 1e-9;
                StampG(a, d.A, d.K, gOff);
                d.GStamp = gOff;
                d.IeqStamp = 0.0;
                d.IfLast = 0.0;
                return;
            }
            double isat = dc != null && dc.DiodeIs > 0.0
                ? dc.DiodeIs : 1e-12;
            double tk = tempC + 273.15;
            if (dc != null && Math.Abs(tk - 298.15) > 0.5)
            {
                // Round-4 (quantitative): the saturation current's
                // own temperature law — Is(T) = Is25·(T/298.15)³·
                // exp[−Eg/k·(1/T − 1/298.15)]. The Vf temperature
                // coefficient then EMERGES from the junction law:
                // ≈ −2 mV/°C on silicon (and reverse leakage keeps
                // doubling every ~10 K), no fudge factor anywhere.
                double eg = dc.DiodeEgEv > 0.1 ? dc.DiodeEgEv : 1.12;
                isat = isat * Math.Pow(tk / 298.15, 3.0)
                    * Math.Exp(-eg / 8.617333262e-5
                        * (1.0 / tk - 1.0 / 298.15));
            }
            double n = dc != null && dc.DiodeN >= 0.5
                ? dc.DiodeN : 1.0;
            double nv = n * vt;
            double bv = dc != null && dc.DiodeBreakdownV > 0.0
                ? dc.DiodeBreakdownV : 0.0;
            if (bv > 0.0 && dc != null && dc.DiodeBvTempcoVC != 0.0)
            {
                // Round-4 (qualitative): the knee moves with heat —
                // a NEGATIVE coefficient is the zener signature,
                // positive the avalanche (TVS, HV classes).
                bv += dc.DiodeBvTempcoVC * (tempC - 25.0);
                if (bv < 0.0) bv = 0.0;
            }
            double rdyn = dc != null && dc.DiodeBreakdownR > 1e-6
                ? dc.DiodeBreakdownR : 5.0;
            double i, g, vlin;
            int region = 0;
            if (bv <= 0.0 || vd >= -bv)
            {
                // Normal region: exponential forward + reverse
                // leakage. Junction limiting caps the EXPONENT at
                // ln(1e6/Is) — the cap keeps the stamped current
                // ≤ ~1e6 A (any physical fault is far below) while
                // conditioning the matrix, and it SCALES with the
                // family: silicon walks ~nv per sub-step from its
                // ≈1.1 V ceiling, a blue LED's 3.1 V operating point
                // (Is ~2e-28) sits comfortably under its own ~4 V
                // ceiling. A fixed-voltage cap would strand any
                // device whose drop exceeds it.
                // R82.8 (owner root B): the cap is now the ~100 A
                // class (isat*e^ln(100/isat) = exactly 100 A) — the
                // old 1e6 A ceiling with its 40-exponent floor let
                // the march stamp 5.4e13 S. The junction walk below
                // keeps the approach smooth; devices whose legit
                // drop exceeds the new cap have none (schottky
                // 0.52 V < 0.605 V cap, 1n4148 0.7 V < 1.0 V).
                double xcap = Math.Log(100.0 / isat);
                if (xcap > 90.0) xcap = 90.0;
                double vcap = xcap * nv;
                // the BJT/IGBT junction walk (PnjLimit): identity at
                // convergence, a log walk per pass otherwise — a
                // reversed-then-forward flip no longer jumps the
                // exponent to its ceiling in one stamp.
                double vlim = PnjLimit(d.VdLin, vd, nv, isat);
                vlin = vlim > vcap ? vcap : vlim;
                // R82.8.1 (owner fix 1): store the stamped point
                // (walked AND capped) — the BJT's VbeLin law.
                d.VdLin = vlin;
                double e = Math.Exp(vlin / nv);
                i = isat * (e - 1.0);
                g = isat * e / nv;
            }
            else
            {
                // Breakdown: piecewise-linear clamp past the knee —
                // the zener/tvs IV (steep slope 1/Rdyn). Anchor the
                // Norton line at the operating point itself: the
                // region is linear, so it is exact.
                vlin = vd;
                i = -isat + (vd + bv) / rdyn;
                g = 1.0 / rdyn;
                region = 1;
            }
            // Round-6 (datasheet leakage): the generation component
            // IR at the rating — a smooth ohmic companion
            // G = IR/VRRM (continuous at 0 V, negligible forward:
            // G·Vf ≈ pA at nS slopes). Anchored BEFORE ieq, so the
            // Norton pair stays consistent; the readback adds
            // G·Vd.
            double gleak = 0.0;
            if (dc != null && dc.DiodeLeakA > 0.0
                && dc.DiodeMaxReverseV > 1e-9)
            {
                gleak = dc.DiodeLeakA / dc.DiodeMaxReverseV;
                // Round-61: the datasheet IR is a 25 °C number —
                // generation leakage follows n_i(T), i.e. HALF the
                // bandgap exponent of the diffusion Is law above
                // (the classic "doubles every ~10 K" of a real
                // junction). Factor is exactly 1 at 298.15 K, so
                // every 25 °C leakage bar is untouched.
                // Round-62: the 0.5 K deadband the Is(T) law
                // above already uses -- skipped Pow/Exp when the
                // factor is 1.00+-0.03 (a per-sub-step saving on
                // every diode stamp at room temperature).
                if (tk > 1.0 && Math.Abs(tk - 298.15) > 0.5)
                {
                    double egGen = dc.DiodeEgEv > 0.1
                        ? dc.DiodeEgEv : 1.12;
                    gleak *= Math.Pow(tk / 298.15, 1.5)
                        * Math.Exp(-0.5 * egGen / 8.617333262e-5
                            * (1.0 / tk - 1.0 / 298.15));
                }
            }
            // Round-62.2: in BREAKDOWN (region 1) the gleak
            // companion does NOT stamp -- the clamp line is the
            // datasheet fit (Vz at Izt already IS the total
            // current), and the sub-knee ohmic companion would
            // double-count there. Evidence (owner run): at
            // 85 C the Round-61 generation factor (x51) on
            // 1N4728's 100 uA / 1 V anchor put 5.1 mS across
            // the clamp and doubled its measured TC (-0.262 V
            // vs the datasheet -0.13 V / 60 K). Below the knee
            // the companion stands exactly as before.
            if (region != 1) g += gleak;
            // Round-31: the ohmic companion's OWN DC current joins
            // the device current BEFORE the Norton constant is
            // taken. With ieq = i - g·vlin and g already holding
            // gleak, the gleak·vd term cancelled itself out of both
            // the matrix RHS and the committed IfLast
            // (GStamp·vd - IeqStamp): reverse leakage read back as
            // -Is alone — 1N4007 leaked 10 nA instead of its
            // datasheet 0.5 µA, and every leak fixture measured
            // 2–4 orders low. i_total = i_j + gleak·vlin gives
            // ieq = i_j - g_j·vlin, so branch(vd) carries
            // i_j(vd) + gleak·vd — the physical total — while the
            // small-signal slope stays g.
            if (region != 1) i += gleak * vlin;
            double ieq = i - g * vlin;
            double gj = 0.0;
            double icHist = 0.0;
            double cj0 = dc != null ? dc.DiodeCj0F : 0.0;
            if (cj0 > 0.0 && h > 0.0)
            {
                // Depletion capacitance (reverse / low-forward):
                // Cj = Cj0 / (1 + |Vd|/Vj)^m, backward-Euler like ElC.
                double vmag = vd < 0.0 ? -vd : 0.0;
                double vj = dc != null && dc.DiodeVjV > 1e-6
                    ? dc.DiodeVjV : 0.75;
                double mexp = dc != null && dc.DiodeCjExp > 0.0
                    ? dc.DiodeCjExp : 0.33;
                double cj = cj0 / Math.Pow(1.0 + vmag / vj, mexp);
                gj = cj / h;
                icHist = gj * d.Vprev;
            }
            // Round-4: the diffusion (storage) capacitance of the
            // CONDUCTING junction — Cd = τrev·GLast, the previous
            // stamp's conductance. Using GLast (not g) is what makes
            // recovery work: the flip that collapses the instant g
            // still finds the stored charge, discharges it as the
            // brief reverse-recovery current, and the next stamp
            // re-arms from the new state. τ = 0 (schottky/LED — no
            // minority storage) is their qualitative signature.
            double cd = 0.0;
            if (dc != null && dc.DiodeTauRevS > 0.0 && h > 0.0
                && d.GLast > 0.0)
            {
                cd = dc.DiodeTauRevS * d.GLast;
                if (cd > 1e-4) cd = 1e-4;   // sanity clamp
                gj += cd / h;
                icHist += (cd / h) * d.Vprev;
            }
            d.LastVd = vd;
            d.LastIsat = isat;
            d.LastNv = nv;
            d.LastBv = bv;
            d.LastGleak = gleak;
            d.LastGj = gj;
            d.StampVprev = d.Vprev;
            d.LastI = i;
            d.LastG = g;
            d.LastRegion = region;
            d.StampAtSolve = SolveCount;
            // Round-31: GLast is NOT updated here — the diffusion
            // capacitance Cd = τ·GLast must survive the WHOLE flip
            // sub-step. Updating it per stamp let the march's second
            // reverse iteration erase the stored charge (Cd collapsed
            // to τ·gleak) before the step converged, so the trr
            // readback always saw the blocked state. CommitHistory
            // moves GLast to LastG once per sub-step instead.
            StampG(a, d.A, d.K, g + gj);
            // Norton constant + BE history inject the way ElC does
            // (+ into A, − into K): net A→K current =
            // (g+gj)·Vd − (−ieq + icHist) = i + gj·(Vd − Vprev).
            AddRhs(b, d.A, -ieq + icHist);
            AddRhs(b, d.K, ieq - icHist);
            d.IfLast = i + gj * (vd - d.Vprev);
            // Round-16: keep the Norton pair so CommitHistory can
            // re-evaluate IfLast at the COMMITTED voltages (see
            // ElD.GStamp) — the line above is only the pre-solve
            // estimate the LED emission uses. Round-31: i already
            // carries gleak·vlin, so the old explicit "+ gleak*vd"
            // would double-count the ohmic leak here.
            d.GStamp = g + gj;
            d.IeqStamp = -ieq + icHist;
            if (dc != null && string.Equals(dc.DiodeKind, "led",
                    StringComparison.Ordinal))
            {
                double ifRat = dc.DiodeMaxCurrentA > 0.0
                    ? dc.DiodeMaxCurrentA : 0.02;
                double light = d.IfLast > 0.0
                    ? d.IfLast / ifRat : 0.0;
                if (light > 1.0) light = 1.0;
                if (light < 0.0) light = 0.0;
                dc.DiodeLight = light;
            }
        }

        private void StampG(double[,] a, int va, int vb, double g)
        {
            if (!_stampMatrix) return;
            int ra = RowOf(va);
            int rb = RowOf(vb);
            if (ra >= 0) a[ra, ra] += g;
            if (rb >= 0) a[rb, rb] += g;
            if (ra >= 0 && rb >= 0)
            {
                a[ra, rb] -= g;
                a[rb, ra] -= g;
            }
        }

        private void AddRhs(double[] b, int vertex, double current)
        {
            // current = injected INTO the node. The datum's KCL is the
            // one we dropped, and unused vertices have no row — both
            // read as Row -1 and contribute nothing.
            int row = RowOf(vertex);
            if (row < 0) return;
            b[row] += current;
        }

        private int RowOf(int vertex)
        {
            return _vertices[vertex].Row;
        }

        /// <summary>Solved voltage at a vertex (datum reads 0).</summary>
        private double Volts(int vertex)
        {
            int row = RowOf(vertex);
            if (row < 0) return 0.0;
            return _lastX != null ? _lastX[row] : 0.0;
        }

        /// <summary>Local RG-S fix: the terminal voltage at the
        /// PREVIOUS time point — the committed state the current
        /// piece started from (_stepPrev, copied once per attempt).
        /// The body-capacitance companions (resistor CpF, wire Cw,
        /// MOV disc C) are backward-Euler histories: their injected
        /// charge must be frozen at that state, exactly like the
        /// capacitor's c.Vprev / the diode's d.Vprev. Reading
        /// Volts() there (the live iterate) made the companion a
        /// lagged fixed-point term with contraction
        /// 1/(1+h/(R·C)) — the 10 MΩ bleed (CpF 0.7 pF, τ 7 µs at
        /// h 195 ns) contracts 0.973/pass, so the 14-pass march
        /// ended at delta≈4e-5 on every RG-S substep (the RGMAT
        /// RHS stall on rows R5.1/R5.2 was exactly
        /// (CpF/h)·Δv) and the retry ladder ran 16k times/ms.</summary>
        private double PrevVolts(int vertex)
        {
            int row = RowOf(vertex);
            if (row < 0 || _stepPrev == null || row >= _stepPrev.Length)
                return 0.0;
            return _stepPrev[row];
        }

        /// <summary>Round-65.1b: set whenever a stamp linearized
        /// at a LIMITED voltage this pass (pnjlim or the exponent
        /// cap). The march must not read delta≈0 as convergence
        /// on such a pass — the stall: the solve returns the
        /// input unchanged while the limited walk has yet to
        /// engage (false convergence at Ic=0).</summary>
        private bool _limEngaged;
        // Round-65.2: did the last sub-step's nonlinear march
        // converge (delta < 1e-7 on an unlimited pass)? The
        // transistor burn/thermal laws judge only converged
        // operating points (the prototype gate); a march that
        // exhausted its passes carries transient stamps, not
        // physics.
        private bool _marchConv = true;

        private double[] _lastX;
        /// <summary>Round-31: max |a·x − b| of the last committed
        /// solve (and its row) — DumpCircuit prints it so a KCL
        /// paradox is either an unsolved system (residual large)
        /// or a dump that mis-reconstructs the stamp (residual ~0).</summary>
        private double _lastResid;
        private int _lastResidRow = -1;
        /// <summary>Round-31: the exact (a, b) of the last committed
        /// solve — DumpRow prints a matrix row verbatim from it, so
        /// a KCL paradox stops needing reconstruction.</summary>
        private double[,] _lastA;
        private double[] _lastB;
        // Round-36: the per-Step assembly/solve buffers (pooled where
        // Step creates them — grow-only, size-checked against total).
        private double[,] _stepA;
        private double[] _stepB;
        private double[] _stepX;
        private double[] _stepAgain;
        private DenseLu _stepLu;
        // Round-51 (P4.5): the transient LU for clipped (edge-
        // landing) sub-steps — keeps lu/_matPrev (the quality-h
        // factorization) intact so the return step reuses them
        // with a cheap compare instead of a second O(N^3) factor
        // per edge.
        private DenseLu _clipLu;
        private int _clipLuTotal = -1;
        // Round-54 (P6): flat copy of the matrix the CLIP LU last
        // factored — the clip path's "may I skip Factor?" compare.
        private double[] _clipPrev;
        // Round-37: flat copy of the matrix the solver last factored —
        // the per-sub-step "may I skip Factor?" compare (round-37's
        // real-time cut: the factorization is the dominant sub-step
        // cost and repeats every sub-step inside one Step).
        private double[] _matPrev;

        private bool MatrixMatchesFactored(double[,] a, int total)
        {
            return MatrixMatchesPrev(a, total, _matPrev);
        }

        // Round-54 (P6): the clip path's own compare — _clipPrev is
        // the matrix the CLIP LU last factored (lu/_matPrev keep the
        // quality-h one): same tolerance, same semantics, so an
        // edge-march pass reuses the clip factorization instead of
        // paying O(N^3) for an identical matrix.
        private bool MatrixMatchesClipFactored(double[,] a, int total)
        {
            return MatrixMatchesPrev(a, total, _clipPrev);
        }

        private bool MatrixMatchesPrev(double[,] a, int total,
            double[] prev)
        {
            if (prev == null || prev.Length != total * total)
                return false;
            // Round-38: compared with a 1e-9 relative tolerance, not
            // bit-equality — the default part tempcos (Cap 150 ppm,
            // Ind 3900 ppm, Source 50 ppm) scale every stamp by the
            // per-sub-step temperature, so bit-equality never held
            // and the round-37 reuse never fired. The tolerance
            // bounds the staleness of a reused factorization to 1e-9
            // relative (far below the solver's own gmin and any
            // measurement); cumulative thermal drift exceeds it and
            // forces a refactor on its own.
            // Round-44f: 1e-9 -> 1e-6. On a heating bench the
            // tempco drift per sub-step (150 ppm/K x dT) sat ABOVE
            // the old bound, so the compare failed EVERY sub-step
            // (his log: skip=0 while sub=11k — SetMatrix+Factor, the
            // O(N^3) tax, on every pass; ph main=7.8us). 1e-6
            // relative bounds reused-factorization staleness to
            // ~0.01 K of tempco or a 1e-6 matrix change — microvolts
            // on a 10 V node, far below gmin and any measurement —
            // while genuine changes (limits, switch edges, topology)
            // are orders of magnitude larger and still refactor.
            const double eps = 1e-6;
            for (int r = 0; r < total; r++)
            {
                int rb = r * total;
                for (int c = 0; c < total; c++)
                {
                    double cur = a[r, c];
                    double pv = prev[rb + c];
                    // 2027-01-21 (perf): bit-equal shortcut --
                    // the 0==0 majority of a sparse stamp and
                    // every unchanged entry have zero diff,
                    // always within tol, so skip the abs/tol
                    // math. NaN != NaN still falls through to
                    // the tolerance path exactly as before
                    // (and StampNonFinite has already rejected
                    // non-finite stamps before this compare).
                    if (cur == pv) continue;
                    double mag = Math.Abs(cur) > Math.Abs(pv)
                        ? Math.Abs(cur) : Math.Abs(pv);
                    double tol = mag * eps;
                    if (tol < 1e-15) tol = 1e-15;
                    if (Math.Abs(cur - pv) > tol) return false;
                }
            }
            return true;
        }

        // 2027-01-21 (perf): snapshot from the LU's pristine
        // original (bulk Array.Copy) instead of re-reading the
        // 2-D assembly -- SetMatrix already copied a into the
        // solver, so this pass is the only copy left per
        // refactor and it is flat.
        private void SaveFactoredMatrix(DenseLu solver, int total)
        {
            if (_matPrev == null || _matPrev.Length != total * total)
                _matPrev = new double[total * total];
            solver.CopyOriginalTo(_matPrev);
        }

        // Round-54 (P6): snapshot for the clip-path compare.
        private void SaveClipMatrix(DenseLu solver, int total)
        {
            if (_clipPrev == null || _clipPrev.Length != total * total)
                _clipPrev = new double[total * total];
            solver.CopyOriginalTo(_clipPrev);
        }


        private void CommitHistory(double[] x, double h)
        {
            _lastX = x;
            // Round-31: the diffusion capacitance's memory advances
            // ONCE per sub-step, after the march — GLast becomes the
            // final stamp's conductance only here (StampDiode no
            // longer touches it), so Cd = τ·GLast survives every
            // iteration of the flip step and the recovery current
            // is still flowing when the test reads it back.
            for (int i = 0; i < _ds.Count; i++)
                _ds[i].GLast = _ds[i].LastG;
            // Round-26: the CAP's history is deliberately NOT touched
            // here — AdvanceComponentThermals owns Vprev/Iprev (the BE
            // state update Vprev += i·h/C plus the branch current the
            // panel and the tests read). Committing the TERMINAL
            // voltage instead made the very next Advance compute
            // hist == vab, so the branch current was always ~0: the
            // ESR-inrush test read 0 A, and a live cap heated on
            // v²·leak only (his "thousandths of a degree").
            for (int i = 0; i < _ls.Count; i++)
            {
                ElL l = _ls[i];
                if (l.Henry <= 0) continue;
                if (l.Comp != null && l.Comp.Burned)
                {
                    l.Iprev = 0.0;      // round-25: failed open
                    continue;
                }
                double g, k;
                LCompanion(l, h, out g, out k);
                l.Iprev = g * (Volts(l.A) - Volts(l.B)) + k * l.Iprev;
            }
            CommitXfmr(h);
            // Round-30f (run-3): the diode's junction voltage history
            // for the depletion-cap companion — committed with the
            // L's (the terminal voltage at the end of the step).
            for (int i = 0; i < _ds.Count; i++)
            {
                ElD d = _ds[i];
                d.Vprev = Volts(d.A) - Volts(d.K);
                // Round-16: the honest branch current — the stamped
                // Norton pair evaluated at the COMMITTED voltages,
                // not the pre-solve exponent (ElD.GStamp). DetectBurns
                // and the pin-current readback both judge this value;
                // the linearization-point one reads ~1e6 A during the
                // first-step jump and burned every forward diode.
                d.IfLast = d.Comp != null && d.Comp.Burned
                    ? 0.0
                    : d.GStamp * d.Vprev - d.IeqStamp;
            }
            // Round-65: transistor junction histories for the
            // capacitance companions (committed terminal
            // voltages, physical sign).
            // Round-65.1: the committed-point collector/drain
            // currents (the round-16 diode law) — the stamped
            // Norton pair evaluated at the committed voltages.
            // DetectBurns, the pin readbacks and the thermal
            // self-heating all judge THIS value, never the
            // linearization-point current (which reads ~1e6 A
            // off the first-step jump and burned good parts —
            // owner's round-65 log: 2N3904 law dead at step 0).
            for (int i = 0; i < _qs.Count; i++)
            {
                ElQ q = _qs[i];
                if (q.Comp != null && q.Comp.Burned)
                {
                    q.IcLast = 0.0;
                    continue;
                }
                double sq = q.Npn ? 1.0 : -1.0;
                double vbeC = sq * (Volts(q.B) - Volts(q.E));
                double vbcC = sq * (Volts(q.B) - Volts(q.C));
                // R82.18: the timepoint anchors move with the commit.
                q.VbeTp = vbeC;
                q.VbcTp = vbcC;
                // Round-65.2: the full eq-NPN Norton pair at the
                // committed terminal voltages.
                double icE = q.Nc0 + q.J10 * vbeC + q.J11 * vbcC;
                double ibE = q.Nb0 + q.J00 * vbeC + q.J01 * vbcC;
                q.IcLast = sq * icE;
                // Round-65.2: charge histories at the committed
                // INTERNAL junction voltages (terminal minus the
                // series drops at the committed currents).
                SchematicComponent qc = q.Comp;
                if (qc == null) continue;
                double rbQ = Math.Max(0.0, qc.BjtRbOhm);
                double rcQ = Math.Max(0.0, qc.BjtRcOhm);
                double reQ = Math.Max(0.0, qc.BjtReOhm);
                double vbeI = vbeC - rbQ * ibE - reQ * (ibE + icE);
                double vbcI = vbcC - rbQ * ibE + rcQ * icE;
                // R82.17: the depletion histories are the SAME
                // function of the committed TERMINAL voltage the
                // stamp anchors at (the companion variable) — the
                // internal-voltage recompute here used to mirror the
                // frozen eval bit-for-bit (the weld's qprev == q0
                // signature in the ElQ witness).
                if (qc.BjtCjeF > 0.0)
                {
                    double qq, cq;
                    JunctionCharge(vbeC, qc.BjtCjeF, false, out qq, out cq);
                    q.QjeP = qq;
                }
                if (qc.BjtCjcF > 0.0)
                {
                    double qq, cq;
                    JunctionCharge(vbcC, qc.BjtCjcF, false, out qq, out cq);
                    q.QjcP = qq;
                }
                if (qc.BjtTauF > 0.0 || qc.BjtTauR > 0.0)
                {
                    double tempC = qc.ThermalTempC;
                    if (double.IsNaN(tempC)) tempC = AmbientTemperatureC;
                    double vt = 1.380649e-23 * (tempC + 273.15)
                        / 1.602176634e-19;
                    if (vt < 0.001) vt = 0.001;
                    double is0 = qc.BjtIsA > 0.0 ? qc.BjtIsA : 1e-14;
                    double tkQ = tempC + 273.15;
                    double isat = is0;
                    if (tkQ > 1.0)
                        isat *= Math.Pow(tkQ / 298.15, 3.0)
                            * Math.Exp(-1.12 / 8.617333262e-5
                                * (1.0 / tkQ - 1.0 / 298.15));
                    double xcap = Math.Log(1e6 / isat);
                    if (xcap < 40.0) xcap = 40.0;
                    else if (xcap > 90.0) xcap = 90.0;
                    double efv = Math.Min(vbeI, xcap * vt);
                    double erv = Math.Min(vbcI, xcap * vt);
                    double efac = 1.0;
                    if (qc.BjtEarlyV > 0.0)
                    {
                        efac = 1.0 + (vbeI - vbcI) / qc.BjtEarlyV;
                        if (efac < 0.2) efac = 0.2;
                        else if (efac > 5.0) efac = 5.0;
                    }
                    if (qc.BjtTauF > 0.0)
                        q.QfP = qc.BjtTauF * isat
                            * (Math.Exp(efv / vt) - 1.0) * efac;
                    if (qc.BjtTauR > 0.0)
                        q.QrP = qc.BjtTauR * isat
                            * (Math.Exp(erv / vt) - 1.0);
                }
            }
            for (int i = 0; i < _ms.Count; i++)
            {
                ElM m = _ms[i];
                m.VgsPrev = Volts(m.G) - Volts(m.S);
                if (m.Comp != null && m.Comp.Burned)
                {
                    m.IdLast = 0.0;
                }
                else
                {
                    int td = m.Nch ? m.D : m.S;
                    int ts = m.Nch ? m.S : m.D;
                    double vdsC = Volts(td) - Volts(ts);
                    double vgsC = m.Nch ? Volts(m.G) - Volts(ts)
                        : Volts(td) - Volts(m.G);
                    double idchLin = m.IdIeq + m.IdGm * vgsC
                        + m.IdGds * vdsC;
                    int na = m.Nch ? m.B : m.D;
                    int nk = m.Nch ? m.D : m.B;
                    double vbdC = Volts(na) - Volts(nk);
                    double idioLin = m.DiIeq + m.DiGd * vbdC;
                    m.IdLast = (m.Nch ? idchLin : -idchLin)
                        + (m.Nch ? -idioLin : idioLin);
                    // Round-65.2: nonlinear charge histories at
                    // the committed terminal voltages.
                    SchematicComponent mc = m.Comp;
                    if (mc != null)
                    {
                        if (mc.MosCgdF > 0.0)
                        {
                            double qq, cq;
                            MosQgdCharge(m, Volts(m.G) - Volts(m.D),
                                mc.MosCgdF, out qq, out cq);
                            m.QgdP = qq;
                        }
                        if (mc.MosCbdF > 0.0)
                        {
                            double qq, cq;
                            JunctionCharge(vbdC, mc.MosCbdF, false,
                                out qq, out cq);
                            m.QbdP = qq;
                        }
                    }
                }
            }
            // Round-66: the IGBT committed point — the channel
            // Norton pair at the committed voltages (with the
            // pn-drop offset folded back, the mirror commit law)
            // minus the co-pack diode's pair at the committed
            // E-C voltage; cap histories at the terminals.
            for (int i = 0; i < _gs.Count; i++)
            {
                ElG g = _gs[i];
                if (g.Comp != null && g.Comp.Burned)
                {
                    g.IcLast = 0.0;
                    continue;
                }
                SchematicComponent gc = g.Comp;
                double vp = gc != null ? gc.IgVpV : 0.85;
                double vgeC = Volts(g.G) - Volts(g.E);
                double vceC = Volts(g.C) - Volts(g.E);
                double ichLin = g.IdIeq + g.IdGm * vgeC
                    + g.IdGds * (vceC - vp);
                double vdC = Volts(g.E) - Volts(g.C);
                double idiLin = g.DiIeq + g.DiGd * vdC;
                g.IcLast = ichLin - idiLin;
                g.VgePrev = vgeC;
                g.VcePrev = vceC;
                if (gc != null && gc.IgCgcF > 0.0)
                {
                    double qq, cq;
                    JunctionCharge(Volts(g.G) - Volts(g.C),
                        gc.IgCgcF, true, out qq, out cq);
                    g.QgcP = qq;
                }
            }
            // Round-66: the TRIAC commit FOLLOWS the stamp
            // decision (the mirror discipline): a fired sub-step
            // latches on the committed current; dropout is
            // decided at the next stamp. The off-branch re-decides
            // the firing paths at the committed voltages so a
            // crossing the march landed on still fires.
            for (int i = 0; i < _ts.Count; i++)
            {
                ElT t = _ts[i];
                SchematicComponent tc = t.Comp;
                double vakC = Volts(t.A) - Volts(t.K);
                double vgC = Volts(t.G) - Volts(t.K);
                double igC, ggC;
                TriacGate(tc, vgC, out igC, out ggC);
                double gleak = tc != null ? tc.TriLeakS : 5e-9;
                double icC = t.StampOn
                    ? t.GStamp * vakC + t.IeqStamp
                    : gleak * vakC;
                double igtq, ilq;
                TriacThresholds(tc, vakC, igC, out igtq, out ilq);
                double ih = tc != null ? tc.TriIhA : 0.030;
                bool on;
                bool latched = false;
                if (t.StampOn)
                {
                    on = true;
                    latched = t.Latched || Math.Abs(icC) >= ilq;
                    double idirC = (t.Dir < 0 ? -1.0 : 1.0) * icC;
                    if (idirC < ih) latched = false;   // R66.4
                }
                else
                {
                    on = false;
                    double vbo = tc != null ? tc.TriVboV : 700.0;
                    double dvdt = tc != null ? tc.TriDvdtVps : 400e6;
                    bool trig = Math.Abs(vakC) >= vbo
                        || (Math.Abs(igC) >= igtq
                            && Math.Abs(vakC) > 0.3)
                        || (h > 0.0
                            && Math.Abs(vakC - t.VakPrev) / h >= dvdt
                            && Math.Abs(vakC) > 5.0);
                    if (trig)
                    {
                        on = true;
                        latched = Math.Abs(icC) >= ilq;
                    }
                }
                t.On = on;
                t.Latched = latched;
                t.StickOn = false;
                t.ItLast = (tc != null && tc.Burned) ? 0.0 : icC;
                t.VakPrev = vakC;
            }
            // Round-66: the DIAC commit — same discipline; the
            // on-decision follows the stamp, the off-branch
            // re-decides breakover at the committed voltage.
            for (int i = 0; i < _xs.Count; i++)
            {
                // (xd, not x: the solution vector parameter is x.)
                ElX xd = _xs[i];
                SchematicComponent xc = xd.Comp;
                double vC = Volts(xd.A) - Volts(xd.K);
                double gleak = DiacLeakConductance(xc);
                double icC = xd.StampOn
                    ? xd.GStamp * vC + xd.IeqStamp
                    : gleak * vC;
                double vbo = xc != null ? xc.DiacVboV : 32.0;
                xd.On = xd.StampOn || Math.Abs(vC) >= vbo;
                xd.StickOn = false;
                xd.ItLast = (xc != null && xc.Burned) ? 0.0 : icC;
                xd.VakPrev = vC;
            }
            // Round-66: the lamp's committed branch current
            // (the thermal advance integrates the filament from
            // the same committed voltage).
            for (int i = 0; i < _lamps.Count; i++)
            {
                ElLamp l = _lamps[i];
                double vC = Volts(l.A) - Volts(l.B);
                l.ItLast = (l.Comp != null && l.Comp.Burned)
                    ? 0.0 : vC / LampResistance(l.Comp);
            }
            // P0 instruments (2027-01-01): per-sub-step meter
            // accumulation at the COMMITTED point. The ammeter
            // divides by ResEffectiveOhm — the exact resistance
            // the stamp saw (TCR/thermal included) — never by a
            // re-parse of the component's Value text, so the
            // readback and the solved shunt cannot disagree by
            // construction (the x1000 "5 A reads 5 mA" class).
            // UpdateMeterReadings publishes the window mean/RMS;
            // this loop only banks ∫i·dt, ∫i²·dt over this
            // sub-step's h. Cost: one compare per resistor.
            if (h > 0.0)
            {
                for (int i = 0; i < _rs.Count; i++)
                {
                    ElR er = _rs[i];
                    SchematicComponent mc = er.Comp;
                    if (mc == null || mc.Burned
                        || mc.PartId != "ammeter") continue;
                    double rEff = ResEffectiveOhm(er);
                    if (!(rEff > 0.0)) continue;
                    double iAm = (Volts(er.A) - Volts(er.B)) / rEff;
                    if (double.IsNaN(iAm) || double.IsInfinity(iAm))
                        continue;
                    mc.MeterAccSum += iAm * h;
                    mc.MeterAccSq += iAm * iAm * h;
                    mc.MeterAccT += h;
                }
            }
        }

        // ------------------------------------------------------ thermal

        /// <summary>Round-58: the fingerprint of everything that
        /// puts a switch into the MATRIX (throw states, welds,
        /// R83.4: relay contact states ride the same signature —
        /// a flipped contact is a flipped matrix entry,
        /// contact R, arc residue, position count). A bounce window
        /// draws a fresh gaussian contact conductance every
        /// sub-step, so while any window is open this returns a NEW
        /// nonce on each call — the fast path stays shut for
        /// exactly the chatter, and one sub-step after it settles
        /// the reuse begins. Every other input changes at a Step
        /// boundary or an event, which the normal else path (full
        /// stamp + compare + refactor) already catches.</summary>
        private long SwitchStampSig()
        {
            if (!_sheetHasSwitch && _ts.Count == 0 && _xs.Count == 0
                && _rls.Count == 0)
                return 0;
            long sig = 1;
            for (int ci = 0; ci < _switchComps.Count; ci++)
            {
                SchematicComponent sc = _switchComps[ci];
                // Live chatter: the stamped conductance is a fresh
                // gaussian draw per sub-step — always-dirty.
                if (sc.SwitchBounceEndS >= 0.0)
                    return long.MinValue + ++_switchSigNonce;
                long v = (sc.SwitchClosed ? 1L : 0L)
                    | (sc.SwitchClosedB ? 2L : 0L)
                    | (sc.SwitchWelded ? 4L : 0L)
                    | ((long)sc.SwitchWeldedSlot << 4)
                    | ((long)sc.SwitchPositions << 8)
                    | ((long)sc.SwitchPosition << 12);
                // Odd multipliers with the top bit CLEAR: the
                // literals must stay long (a 0x9.../0xC... value
                // would type as ulong and CS0034 the multiply).
                v ^= System.BitConverter.DoubleToInt64Bits(
                         sc.SwitchContactROhm) * 0x1E3779B97F4A7C15L;
                v ^= System.BitConverter.DoubleToInt64Bits(
                         sc.SwitchArcFactor) * 0x42B2AE3D27D4EB4FL;
                sig = unchecked(sig * 31 + v);
            }
            // Round-66: a TRIAC/DIAC latch flip swaps ~1e9 S of
            // leak for tens of siemens of on-state — fingerprint
            // the stamp decision (and firing sign) so the fast
            // path never reuses the factored matrix across a
            // firing or a dropout.
            for (int i = 0; i < _ts.Count; i++)
            {
                long v = (_ts[i].StampOn ? 1L : 0L)
                    | ((long)(_ts[i].Dir + 1) << 2);
                sig = unchecked(sig * 31 + v);
            }
            for (int i = 0; i < _xs.Count; i++)
            {
                long v = (_xs[i].StampOn ? 1L : 0L)
                    | ((long)(_xs[i].Dir + 1) << 2);
                sig = unchecked(sig * 31 + v);
            }
            // R83.4: relay contacts write the matrix too (closed =
            // Ron conductance, open = nothing) and the armature
            // flips them mid-run. Without this fingerprint the
            // fast path factored the rest-state matrix (NO open)
            // once and reused it forever: the coil energised and
            // warmed the comp while the contact never conducted
            // (RG-U1). The bounce window draws chatter states per
            // sub-step — fresh nonce, the switch discipline.
            for (int i = 0; i < _rls.Count; i++)
            {
                ElRelay r = _rls[i];
                if (r.BounceT > 0.0)
                    return long.MinValue + ++_switchSigNonce;
                long v = (r.NoEl != null && r.NoEl.RelayClosed ? 1L : 0L)
                    | (r.NcEl != null && r.NcEl.RelayClosed ? 2L : 0L);
                if (r.NoEl != null)
                    v ^= System.BitConverter.DoubleToInt64Bits(
                             r.NoEl.RelayRonOhm) * 0x1E3779B97F4A7C15L;
                sig = unchecked(sig * 31 + v);
            }
            return sig;
        }

        /// <summary>The wire's temperature for R(T): ambient plus the
        /// stress scaled to the IPC rating's temperature rise (stress
        /// 1.0 = the documented 10 C rise anchor).</summary>
        // private: takes the private WireEdge (CS0051) — readouts go
        // through the wire-id overloads below.
        private double WireTemperatureC(WireEdge edge)
        {
            // Round-34: live sheet-wire ref, O(1) (was a FindWire
            // string scan per sub-step — see WireEdge.SheetWire).
            if (edge.SheetWire == null) return double.NaN;
            return AmbientTemperatureC + edge.SheetWire.ThermalStress
                * PowerLabWirePhysics.DefaultTemperatureRiseC;
        }

        /// <summary>Feed the solved currents into the SHEET's thermal
        /// authority (AdvanceWireThermals — one model, one state, the
        /// same one the WirePanel displays). The hottest sub-segment
        /// drives each wire: a wire fails where it is worst loaded.
        /// A melt opens the wire; the run KEEPS GOING.</summary>

        /// <summary>Stamp the selected positive linear-regulator
        /// target as an affine controlled branch, including the
        /// equal-and-opposite input-side KCL terms.</summary>
        private void StampAffineRegBranch(double[,] a, double[] b, ElReg r,
            double kIn, double kAdj, double kGnd, double kOut, double kConst)
        {
            r.StampAffine = true;
            r.StampInCoeff = kIn; r.StampAdjCoeff = kAdj;
            r.StampGndCoeff = kGnd; r.StampOutCoeff = kOut;
            r.StampConst = kConst;
            r.StampG = -kOut;
            r.StampHist = kConst + kIn * Volts(r.In)
                + kAdj * Volts(r.Adj) + kGnd * Volts(r.Gnd);
            if (!_stampMatrix) return;
            int inRow = RowOf(r.In), outRow = RowOf(r.Out);
            int adjRow = RowOf(r.Adj), gndRow = RowOf(r.Gnd);
            if (inRow >= 0 && outRow >= 0) a[outRow, inRow] -= kIn;
            if (adjRow >= 0 && outRow >= 0) a[outRow, adjRow] -= kAdj;
            if (gndRow >= 0 && outRow >= 0) a[outRow, gndRow] -= kGnd;
            if (outRow >= 0) a[outRow, outRow] -= kOut;
            AddRhs(b, r.Out, kConst);
            if (inRow >= 0) a[inRow, inRow] += kIn;
            if (adjRow >= 0 && inRow >= 0) a[inRow, adjRow] += kAdj;
            if (gndRow >= 0 && inRow >= 0) a[inRow, gndRow] += kGnd;
            if (inRow >= 0 && outRow >= 0) a[inRow, outRow] += kOut;
            AddRhs(b, r.In, -kConst);
        }

        // 2027-01-20 (engine audit, StampReg FIND(HOT)):
        // CapacitorCurrentOutOf ran a full copper BFS
        // (O(V*E), fresh bool[] + Queue per call) on EVERY
        // StampReg pass -- every march pass of every substep.
        // The reached set is topology-only (static after
        // Create; the walk never consulted wire-broken state),
        // so cache per-vertex capacitor coefficients once:
        // the sum then costs O(caps on the net) and still reads
        // live Iprev values. Version-stamped by vertex/cap
        // counts so any rebuild drops the cache.
        private sealed class CapNetCoeff
        {
            public int[] CapIdx;
            public double[] Sign;
        }
        private readonly Dictionary<int, CapNetCoeff> _capNetCache
            = new Dictionary<int, CapNetCoeff>();
        private int _capNetVertCount = -1;
        private int _capNetCapCount = -1;

        private CapNetCoeff BuildCapNetCoeff(int vertex)
        {
            bool[] reached = new bool[_vertices.Count];
            var pending = new Queue<int>();
            reached[vertex] = true;
            pending.Enqueue(vertex);
            while (pending.Count > 0)
            {
                int v = pending.Dequeue();
                for (int wi = 0; wi < _wires.Count; wi++)
                {
                    var subs = _wires[wi].Subs;
                    for (int si = 0; si < subs.Count; si++)
                    {
                        int a = subs[si].A, b = subs[si].B;
                        int next = a == v ? b : (b == v ? a : -1);
                        if (next < 0 || next >= reached.Length || reached[next])
                            continue;
                        reached[next] = true;
                        pending.Enqueue(next);
                    }
                }
            }
            var idx = new List<int>();
            var sgn = new List<double>();
            for (int i = 0; i < _cs.Count; i++)
            {
                ElC c = _cs[i];
                if (c.Farad <= 0.0) continue;
                double sg = 0.0;
                if (c.A >= 0 && c.A < reached.Length && reached[c.A]) sg += 1.0;
                if (c.B >= 0 && c.B < reached.Length && reached[c.B]) sg -= 1.0;
                if (sg != 0.0) { idx.Add(i); sgn.Add(sg); }
            }
            return new CapNetCoeff { CapIdx = idx.ToArray(), Sign = sgn.ToArray() };
        }

        private double CapacitorCurrentOutOf(int vertex)
        {
            if (vertex < 0 || vertex >= _vertices.Count) return 0.0;
            if (_capNetVertCount != _vertices.Count
                || _capNetCapCount != _cs.Count)
            {
                _capNetCache.Clear();
                _capNetVertCount = _vertices.Count;
                _capNetCapCount = _cs.Count;
            }
            CapNetCoeff coeff;
            if (!_capNetCache.TryGetValue(vertex, out coeff))
            {
                coeff = BuildCapNetCoeff(vertex);
                _capNetCache[vertex] = coeff;
            }
            double sum = 0.0;
            for (int i = 0; i < coeff.CapIdx.Length; i++)
                sum += coeff.Sign[i] * _cs[coeff.CapIdx[i]].Iprev;
            return sum;
        }

        /// <summary>Round-71: stamp one linear regulator using its
        /// datasheet target, dropout, current-limit and thermal gates.</summary>
        private void StampReg(double[,] a, double[] b, ElReg r, double h)
        {
            SchematicComponent c = r.Comp;
            if (c == null) return;
            r.StampAffine = false;
            double vin = Volts(r.In);
            double voutPrev = Volts(r.Out);
            double vadj = Volts(r.Adj);
            double gndV = Volts(r.Gnd);
            double vinG = vin - gndV;
            // Dead part: open pass, no draw (the fuse semantics).
            if (c.Burned) { r.StampG = 0.0; r.StampHist = 0.0; r.StampGin = 0.0; return; }
            // Round-72: the switching buck drives the SW pin with
            // a committed PWM switch state (StampSwReg) instead of
            // the linear Norton — the control state advances once
            // per sub-step in CommitSwReg.
            if (c.RegTopologyClass == 2)
            {
                StampSwReg(a, b, r, h);
                return;
            }
            // Round-74: boost (3), inverting pump (4), shunt
            // reference (7) and isolated DC-DC (8) stamp through
            // their own laws.
            if (c.RegTopologyClass == 3)
            {
                StampBoostReg(a, b, r, h);
                return;
            }
            if (c.RegTopologyClass == 4)
            {
                StampInvReg(a, b, r, h);
                return;
            }
            if (c.RegTopologyClass == 7)
            {
                StampShuntReg(a, b, r, h);
                return;
            }
            if (c.RegTopologyClass == 8)
            {
                StampIsoReg(a, b, r, h);
                return;
            }
            if (c.RegTopologyClass == 9)
            {
                StampFlyReg(a, b, r, h);
                return;
            }
            if (c.RegTopologyClass == 10)
            {
                StampCtrlReg(a, b, r, h);
                return;
            }
            // Round-74: negative linear parts (79xx/LM337) run
            // the identical law mirrored about the return node —
            // every magnitude below is positive, and the Norton
            // history is un-mirrored at the stamp (StampRegOff and
            // the commit mirror likewise).
            bool neg = c.RegNegative;
            if (neg)
            {
                vin = 2.0 * gndV - vin;
                voutPrev = 2.0 * gndV - voutPrev;
                vadj = 2.0 * gndV - vadj;
                vinG = vin - gndV;
            }
            if (vinG <= 0.0)
            {
                StampRegOff(a, b, r, c, vin, voutPrev, gndV);
                return;
            }
            // Absolute-maximum differential puncture: a sustained
            // over-voltage past the datasheet limit kills the
            // silicon (the commit owns the thermal trip; here the
            // pass simply stops conducting).
            double vd = vin - voutPrev;
            if (c.RegVdmaxV > 0.0 && vd > c.RegVdmaxV + 2.0)
            {
                r.StampG = 0.0; r.StampHist = 0.0; r.StampGin = 1e-6;
                StampG(a, r.In, r.Out, 1e-6);
                return;
            }
            if (c.RegVinAbsMaxV > 0.0 && vinG > c.RegVinAbsMaxV + 1.0)
            {
                r.StampG = 0.0; r.StampHist = 0.0; r.StampGin = 1e-6;
                StampG(a, r.In, r.Out, 1e-6);
                return;
            }
            // Round-73: an adjustable part whose ADJ pin is
            // wired nowhere (a real vertex with no row, not the
            // datum) floats — the error amp rails and the output
            // saturates toward the input (LM317 behaviour).
            bool adjFloat = c.RegTopologyClass == 1
                && r.Adj != 0 && RowOf(r.Adj) < 0;
            // ---- target rail ----------------------------------
            double vtarget;
            if (c.RegTopologyClass == 1
                || (c.RegTopologyClass == 2 && c.PartId == "lm2596-adj"))
            {
                // Floating reference: Vout = Vadj + VREF, and the
                // ADJ pin carries Iadj (the divider current).
                vtarget = vadj + c.RegVrefV;
            }
            else
            {
                vtarget = gndV + c.RegVoutV;
            }
            // ---- required output current (previous solve) -----
            // The load current is what the output node already
            // drew last solve; approximate it from the output
            // Norton itself: Iload ≈ max(0, (vtarget-voutPrev)/Rout
            // ...) is circular, so use the committed readback —
            // the state the circuit actually carried.
            double loadEstimate = r.IoutLast;
            if (!neg) loadEstimate -= CapacitorCurrentOutOf(r.Out);
            double iload = neg ? Math.Abs(r.IoutLast) : loadEstimate;
            if (iload < 0.0) iload = 0.0;
            // ---- current limit (flat or folded) --------------
            double ilim = c.RegIlimitA > 0.0 ? c.RegIlimitA : 1e9;
            double iscF = c.RegIscFloorA > 0.0 ? c.RegIscFloorA : ilim;
            if (c.RegFoldback && vd > 0.5)
            {
                // Constant-power crop toward the short-circuit
                // floor: Ilim(dVd) interpolates between the peak
                // limit and the floor over the differential.
                double t = (vd - 0.5) / 10.0;
                if (t > 1.0) t = 1.0;
                if (t < -1.0) t = -1.0;
                ilim = ilim + (iscF - ilim) * t;
                if (ilim < iscF) ilim = iscF;
            }
            // ---- dropout ceiling ------------------------------
            double vdrop = c.RegVdrop0V + iload * c.RegRseriesOhm;
            double vceil = vin - vdrop;
            // ---- thermal shutdown gate (latched in commit) ----
            double vrefRail = vtarget;
            // Round-73: rail tempco (78xx about -0.8 mV/degC)
            // shifts the target with the junction temperature.
            if (c.RegVoutTcV != 0.0 && c.RegTopologyClass == 0)
                vrefRail += c.RegVoutTcV * (c.ThermalTempC - 25.0);
            if (r.Tripped)
            {
                // Pass device OFF: only the Iq leakage path and
                // the reverse diode speak.
                StampRegOff(a, b, r, c, vin, voutPrev, gndV);
                return;
            }
            // Round-73: deep reverse (the output driven above the
            // input — reversed supply, backfeed) kills the loop; only
            // the pass body diode speaks, exactly as the shutdown
            // stamp drives it. Round-82: gate at the body diode's own
            // threshold (0.7 V) — once the diode companion clamps Out
            // at vin+vd the 2.0 gate re-opened the live branch, whose
            // vtgt crop is degenerate on a reversed rail, and the
            // march limit-cycled off<->live.
            if (voutPrev - vin > 0.7)
            {
                StampRegOff(a, b, r, c, vin, voutPrev, gndV);
                return;
            }
            // ---- minimum load: an unloaded LM317 floats UP ----
            if (iload < c.RegIminLoadA && c.RegTopologyClass == 1)
            {
                // The divider starved: the ADJ bias current has
                // nowhere to go but the load node, so the output
                // rises until the load (or the divider) takes it.
                // Modeled as a raised target: the excess bias
                // current flows into Rout.
                double excess = c.RegIminLoadA - iload;
                vrefRail = vtarget + excess * 250.0;
                if (vrefRail > vceil) vrefRail = vceil;
            }
            // Round-73: floating ADJ saturates the pass (see the
            // adjFloat declaration) — the rail becomes the
            // dropout ceiling itself.
            if (adjFloat) vrefRail = vceil;
            // ---- the Norton pair on OUT ------------------------
            // Regulation: Iout = (Vtarget(I) - Vout)/Rout through
            // the pass, capped by ilim; dropout: Vout tracks
            // Vin - Vdrop(I) with the series slope.
            double rout = Math.Max(c.RegRoutOhm, 1e-4);
            double vtgt = vrefRail;
            if (vtgt > vceil) vtgt = vceil;
            // Round-73: the ceiling must not drag the rail below
            // the return — an unpowered 78xx output sits at
            // ground through the load, never at -Vdrop held by
            // the stiff Norton.
            double vfloor = c.RegTopologyClass == 1 ? vadj - 0.7 : gndV;
            if (vtgt < vfloor) vtgt = vfloor;
            double gOut = 1.0 / rout;
            double iHist = gOut * vtgt;
            // Current limit cap: if the Norton would push more
            // than ilim into the previous output voltage, bend
            // the pair so that it passes through (voutPrev, ilim)
            // with the same slope.
            // Round-80: the cap must carry a NEAR-FLAT companion
            // (a real current ceiling is a source, not a conductance).
            // Anchoring it on the gOut = 1/Rout slope made the
            // Newton map contract like (1 + Rout/Rload)^-1 ~ 0.9996 at
            // the 7805's 9 mOhm — the output crawled millivolts per
            // sub-step and every linear fixture sat at ~60 mV
            // forever (RG-A owner-run 0.0595 V). A ~1 mS slope
            // lets Newton land on the fold manifold in one jump;
            // the branch re-decides on the next pass anyway.
            // R82.16: select current limit from the companion's own
            // demand at the current output voltage.  A load-scaled
            // prediction can choose the wrong branch while an output
            // capacitor is charging.
            double iDemand = (1.0 / rout) * (vtgt - voutPrev);
            bool affineCurrentLimited = false;
            if (iDemand > ilim && voutPrev <= vtgt)
            {
                affineCurrentLimited = true;
                gOut = Math.Min(gOut, 1e-3);
                iHist = ilim + gOut * voutPrev;
            }
            // Reverse diode: Vout above Vin (+0.7) conducts back
            // through the pass body diode (the datasheet's
            // reverse-protection note — parts survive it, some
            // demand the diode).
            double back = voutPrev - vin;
            if (back > 0.7)
            {
                double gr = 0.02 * Math.Exp((back - 0.7) * 4.0);
                if (gr > 5.0) gr = 5.0;
                // Fold into the Norton pair: extra conductance
                // toward vin.
                gOut += gr;
                // Round-82: the companion anchors at vin + 0.7 V
                // (the junction offset), not at vin — anchored
                // at vin the body diode read as a near short to
                // the rail and the reversed-rail fixture clamped
                // to Vin instead of Vin + Vdrop (RG-H2 -11.87).
                iHist += gr * (vin + 0.7);
            }
            // For positive linear parts, stamp the selected target as
            // an affine function of the CURRENT terminal voltages.  The
            // old Norton history used the previous ADJ voltage and could
            // oscillate around the dropout ceiling.
            bool useAffine = !neg && (c.RegTopologyClass == 0 || c.RegTopologyClass == 1);
            if (useAffine)
            {
                bool supplyClamped = false;
                for (int vi = 0; vi < _vs.Count; vi++)
                    if (_vs[vi].LimitNow) { supplyClamped = true; break; }
                bool useCeiling = vtgt == vceil && vrefRail >= vceil;
                bool useFloor = !useCeiling && vtgt == vfloor;
                // A current-limit, regulation, or floor companion can have
                // no input-voltage dependence.  With a clamped ideal source
                // that leaves its input island without a voltage law, so
                // use the physical dropout companion for that branch.
                if (supplyClamped && (affineCurrentLimited || !useCeiling))
                {
                    affineCurrentLimited = false;
                    gOut = 1.0 / rout;
                    useCeiling = true;
                    useFloor = false;
                }
                double kIn = 0.0, kAdj = 0.0, kGnd = 0.0, kOut = -gOut, kConst = 0.0;
                if (affineCurrentLimited)
                {
                    kConst = ilim + gOut * voutPrev;
                }
                else if (useCeiling)
                {
                    kIn = gOut;
                    kConst = -gOut * vdrop;
                }
                else if (useFloor)
                {
                    if (c.RegTopologyClass == 1)
                    {
                        kAdj = gOut;
                        kConst = -gOut * 0.7;
                    }
                    else kGnd = gOut;
                }
                else if (c.RegTopologyClass == 1)
                {
                    kAdj = gOut;
                    kConst = gOut * c.RegVrefV;
                    if (iload < c.RegIminLoadA)
                        kConst += gOut * (c.RegIminLoadA - iload) * 250.0;
                }
                else
                {
                    kGnd = gOut;
                    kConst = gOut * (c.RegVoutV + c.RegVoutTcV
                        * (c.ThermalTempC - 25.0));
                }
                StampAffineRegBranch(a, b, r, kIn, kAdj, kGnd, kOut, kConst);
            }
            else
            {
            // Round-74: un-mirror the history for negative parts
            // (the injection flips sign about the return).
            if (neg) iHist = 2.0 * gOut * gndV - iHist;
            r.StampG = gOut;
            r.StampHist = iHist;
            // Output side: current injected INTO out = g*Vout - ihist
            // leaves OUT toward the load... sign book: StampG adds
            // g to (out,out) and the rhs gets -ihist at out, i.e.
            // the branch current INTO the part's OUT pin is
            // g*(vout - vtgt). Stamp it as a conductance + source
            // toward the target rail.
            if (_stampMatrix)
            {
                int rOutD = RowOf(r.Out);
                if (rOutD >= 0) a[rOutD, rOutD] += gOut;
            }
            AddRhs(b, r.Out, iHist);
            }
            // Input side: the pass current IS the output
            // current (the Norton above already delivers it);
            // stamping a parallel IN->OUT conductance would
            // double-count it (a shorted part would read twice
            // its foldback floor). The input therefore draws
            // only Iq from the matrix; IinLast in the commit is
            // the honest readback (Iout + Iq + Iadj).
            r.StampGin = 0.0;
            // Iq: the ground-return draw from IN. On class 1 the
            // ADJ pin IS the reference node (round-80), so r.Gnd
            // is the ADJ vertex -- stamping the quiescent path
            // In->Gnd injected RegIqA into the ADJ divider node,
            // lifting vadj to 0.862*Vout + Iq*(R1||R2) and railing
            // the output onto the dropout ceiling (owner's RG-D
            // 13.057 V; RG-I mirrored). The real LM317/LM337 have
            // no ground pin -- their quiescent current joins the
            // OUT path -- so class 1 stamps In->Out; classes with
            // a true ground pin keep In->Gnd.
            if (c.RegIqA > 0.0)
            {
                double gq = c.RegIqA / Math.Max(Math.Abs(vinG), 0.5);
                if (c.RegTopologyClass == 1)
                    StampG(a, r.In, r.Out, gq);
                else if (r.Gnd != r.In)
                    StampG(a, r.In, r.Gnd, gq);
            }
            // ADJ bias: on adjustable parts Iadj flows OUT->ADJ;
            // on fixed parts the ADJ pin is the sense return and
            // carries ~Iq/… — modeled as a small draw to ground
            // through the pin when it is wired anywhere real.
            if (c.RegTopologyClass == 1 && c.RegIadjA > 0.0
                && r.Adj != r.Out)
            {
                double ga = c.RegIadjA / Math.Max(Math.Abs(voutPrev - vadj), 0.1);
                if (ga > 0.01) ga = 0.01;
                StampG(a, r.Adj, r.Out, ga);
            }
        }

        /// <summary>Round-72: the LM2596 switch saturation law
        /// off datasheet Fig 7-4 (VIN=12 V): Vsat = 0.65 V at 0 A
        /// rising ~0.14 ohm to the 1.16 V typ point at 3 A
        /// (RegVsatV). Split into the Norton offset + slope the
        /// stamp needs: Vsat(I) = v0 + I*rs.</summary>
        private static void SwVsatModel(SchematicComponent c,
            out double v0, out double rs)
        {
            double vs = c.RegVsatV > 0.0 ? c.RegVsatV : 1.16;
            if (c.RegTopologyClass == 3)
            {
                // Round-74: MOSFET boost switches drop I*RDS(on)
                // with no saturation offset to speak of —
                // RegVsatV is the drop at 3 A (MT3608 80 mOhm
                // RDS(on) -> 0.24 V; XL6009 ~0.15 ohm -> 0.45 V).
                v0 = 0.1 * vs;
                rs = 0.9 * vs / 3.0;
            }
            else
            {
                v0 = 0.56 * vs;
                rs = 0.44 * vs / 3.0;
            }
            if (rs < 1e-4) rs = 1e-4;
        }

        /// <summary>R82.1: which regulator sheets need the nonlinear
        /// march. Only the Norton stamps that reference an ISOLATED
        /// return — shunt (7), isolated (8), flyback (9) — actually
        /// settle off-target single-shot (RG-O read 3.74 V where the
        /// march solves land at 4.845). Class 0/1/2 sheets keep the
        /// single-shot cadence: their crop/live branch pair flip-flops
        /// under per-pass re-decision (RG-J marched at march=14,
        /// d=6.3, vout=10.9 V) and their single-shot map was already
        /// convergent — the march there is 14 wasted solves per
        /// sub-step on every linear fixture.</summary>
        private int NetOf(int v)
        {
            return (uint)v < (uint)_vertices.Count ? _vertices[v].Net : 0;
        }

        /// <summary>Find the inductor attached to a switching regulator's
        /// SW terminal.  A drawn copper wire is an RLC branch, not a
        /// vertex merge, so pin equality and label-net ids alone miss the
        /// normal buck layout.  Walk only the wire graph (never through
        /// another component) to find the coil on the SW-side net; the
        /// label-net test remains for probe-bus joins.</summary>
        private ElL FindSwitchInductor(ElReg r)
        {
            if (r == null || r.Out < 0 || r.Out >= _vertices.Count)
                return null;
            int netO = NetOf(r.Out);
            bool[] reached = new bool[_vertices.Count];
            var pending = new Queue<int>();
            reached[r.Out] = true;
            pending.Enqueue(r.Out);
            while (pending.Count > 0)
            {
                int v = pending.Dequeue();
                for (int w = 0; w < _wires.Count; w++)
                {
                    List<WireSub> subs = _wires[w].Subs;
                    for (int s = 0; s < subs.Count; s++)
                    {
                        int other = subs[s].A == v ? subs[s].B
                            : (subs[s].B == v ? subs[s].A : -1);
                        if (other < 0 || other >= reached.Length
                            || reached[other]) continue;
                        reached[other] = true;
                        pending.Enqueue(other);
                    }
                }
            }
            for (int i = 0; i < _ls.Count; i++)
            {
                ElL cand = _ls[i];
                if (cand.A == r.Out || cand.B == r.Out
                    || (netO != 0
                        && (NetOf(cand.A) == netO
                            || NetOf(cand.B) == netO))
                    || (cand.A >= 0 && cand.A < reached.Length
                        && reached[cand.A])
                    || (cand.B >= 0 && cand.B < reached.Length
                        && reached[cand.B]))
                    return cand;
            }
            return null;
        }

        /// <summary>R82.7.7: dump every member row of one net —
        /// "r{row}:[c{col}:{g:G5} ...]b={rhs:G4}" — stamps AND
        /// injections. Decides island-vs-wired from one readout.</summary>
        private void AppendNetRows(System.Text.StringBuilder sb, int net)
        {
            sb.Append('[');
            bool anyV = false;
            for (int v = 0; v < _vertices.Count; v++)
            {
                if (_vertices[v].Net != net) continue;
                int row = RowOf(v);
                sb.Append(anyV ? " " : "").Append('r').Append(row)
                    .Append(':');
                AppendMatrixRow(sb, _stepA, row);
                if (_stepB != null && row >= 0
                    && row < _stepB.Length)
                    sb.Append("b=").Append(_stepB[row].ToString(
                        "G4", CultureInfo.InvariantCulture));
                anyV = true;
            }
            sb.Append(']');
        }

        /// <summary>R82.7.6: append a matrix row's nonzeros as
        /// "c{col}:{g:G5}" pairs (|g| &gt; 1e-10) for the DeviceDebug
        /// FB-row witness. a may be null before the first stamp.</summary>
        private void AppendMatrixRow(System.Text.StringBuilder sb,
            double[,] a, int row)
        {
            sb.Append(" [");
            if (a != null && row >= 0 && row < a.GetLength(0))
            {
                bool any = false;
                for (int c = 0; c < a.GetLength(1); c++)
                {
                    double g = a[row, c];
                    if (Math.Abs(g) > 1e-10)
                    {
                        sb.Append(any ? " " : "").Append('c').Append(c)
                            .Append(':').Append(g.ToString("G5",
                                CultureInfo.InvariantCulture));
                        any = true;
                    }
                }
            }
            sb.Append(']');
        }

        private bool PositiveAdjustableRegMarch()
        {
            for (int i = 0; i < _regs.Count; i++)
            {
                SchematicComponent c = _regs[i].Comp;
                if (c != null && c.RegTopologyClass == 1 && !c.RegNegative) return true;
            }
            return false;
        }

        private bool SheetHasIsolatedRegMarch()
        {
            for (int i = 0; i < _regs.Count; i++)
            {
                SchematicComponent c = _regs[i].Comp;
                if (c != null && c.RegTopologyClass >= 7) return true;
            }
            return false;
        }

        /// <summary>Round-72: one switching-buck stamp. The
        /// committed switch state (CommitSwReg owns it) either
        /// ties SW to VIN−Vsat(I) through the slope resistance
        /// (a Norton offset branch IN->SW) or opens it, leaving
        /// the datasheet output leakage (50 uA max at VIN=40 V,
        /// ~1.25 uS) and the catch diode — wired by the user —
        /// to carry the inductor current. Quiescent supply draw
        /// stamps IN->GND; the FB bias (~10 nA) is a whisper the
        /// divider never notices.</summary>
        private void StampSwReg(double[,] a, double[] b, ElReg r, double h)
        {
            SchematicComponent c = r.Comp;
            if (c == null) return;
            double vin = Volts(r.In);
            double vsw = Volts(r.Out);
            double vgnd = Volts(r.Gnd);
            double vinG = vin - vgnd;
            // Sustained past the abs-max VIN the silicon punctures
            // (the commit owns the burn timer).
            if (c.RegVdmaxV > 0.0 && vinG > c.RegVdmaxV + 2.0)
            {
                r.StampG = 0.0; r.StampHist = 0.0; r.StampGin = 1.25e-6;
                StampG(a, r.In, r.Out, 1.25e-6);
                return;
            }
            // Round-73: ON/OFF pin above ~1.3 V shuts the
            // converter down (datasheet threshold typ 1.32 V);
            // the input then draws only standby (~80 uA, Fig 7-8).
            bool sdOff = r.OnOff >= 0 && RowOf(r.OnOff) >= 0
                && Volts(r.OnOff) > 1.3;
            double vSat0, rSlope;
            SwVsatModel(c, out vSat0, out rSlope);
            if (!r.SwOn || r.Tripped || sdOff || r.HiccupT > 0.0)
            {
                // Round-82: while a burst-capable part SLEEPS (the
                // burst latch off, duty forced 0) the LS FET must
                // diode-emulate — stamping the LS freewheel through
                // the sleep window actively sinks the output (MP1584
                // light-load read 0.65 V; the real part pulse-skips
                // with BOTH fets off). During active bursting the
                // off-window freewheel stays.
                // R82.3: the LS FET diode-emulates. The bidirectional
                // Norton sinks the output once the freewheel current
                // reverses (MP1584 light-load sagged to 0.65 V), while
                // fully removing it lets the floating SW node dive and
                // crash the rail through the inductor (vout sagged to
                // 2.77 V). The honest law: conduct ONLY while the
                // solved LS current flows INTO the SW node (freewheel
                // direction, tracked in r.LsI by the commit); at
                // iL = 0 the FET opens and the output holds — exactly
                // the silicon's diode emulation.
                r.LsStamped = false;
                r.HsStamped = false;
                // R82.6: the ZCD latch keys on the SW inductor's own
                // committed current (exact series current) when wired;
                // the LS branch current carries the IN-leakage shift
                // (LsI = iL - I_leak) and opened the latch ~26 uA
                // before the true zero — the positive residual dived
                // SW through the same leakage at -(iL/gLeak) = -9 V,
                // decaying over ~20 substeps (the -8.998 snapshot).
                if (r.SwL == null && !r.SwLChecked)
                {
                    r.SwLChecked = true;
                    // R82.7: recognize both label-net probe leads and
                    // ordinary drawn copper.  The latter are separate
                    // RLC vertices, so the old pin/NET-only test missed
                    // the standard buck coil and silently used the duty
                    // fallback for IoutLast.
                    r.SwL = FindSwitchInductor(r);
                }
                bool ilFree = r.SwL == null || r.SwLSign == 0
                    ? r.LsI > 0.0
                    : r.SwL.Iprev * r.SwLSign > 0.0;
                if (c.RegSync && !r.Tripped && !sdOff
                    && r.HiccupT <= 0.0 && ilFree)
                {
                    // Round-75: synchronous rectification — the
                    // low-side FET holds SW to the return through
                    // its drop in the off interval (a Norton
                    // SW->GND with the LS offset), so no catch
                    // diode is needed; one wired externally
                    // simply idles. LS conduction loss is not in
                    // the dissipation readback (second-order).
                    double vLs = c.RegVsatLsV > 0.0
                        ? c.RegVsatLsV : 0.18;
                    double rLs = 0.9 * vLs / 3.0;
                    if (rLs < 1e-4) rLs = 1e-4;
                    double v0Ls = 0.1 * vLs;
                    double gls = 1.0 / rLs;
                    r.StampG = gls;
                    r.StampHist = gls * v0Ls;
                    r.StampGin = 0.0;
                    r.LsStamped = true;
                    StampG(a, r.Out, r.Gnd, gls);
                    AddRhs(b, r.Out, gls * v0Ls);
                    _ = vgnd;
                }
                else
                {
                    r.StampG = 0.0; r.StampHist = 0.0;
                    r.StampGin = 1.25e-6;
                    StampG(a, r.In, r.Out, 1.25e-6);
                }
            }
            else
            {
                double g = 1.0 / rSlope;
                r.StampG = g;
                r.StampHist = g * (vin - vSat0);
                r.StampGin = g;
                // R82.4: arm the freewheel — the coming off-slot may
                // conduct the LS (diode emulation) from a positive
                // start, exactly like the silicon's ZCD circuit.
                // R82.5: the arm must SURVIVE this sub-step's commit —
                // wiping it here (the R82.4 bug) meant the LS never
                // gated in after a pulse, the freewheel dove the SW
                // node through the leakage, the next HS read a huge
                // isw and the fixture spiralled into repeated hiccups
                // (owner: vout 0.156 V, duty reseeded to 0.056).
                r.LsI = 1.0;
                r.LsStamped = false;
                r.HsStamped = true;
                StampG(a, r.In, r.Out, g);
                // The saturation offset belongs to the two-terminal
                // high-side branch: inject equal and opposite Norton
                // currents at IN and SW.  Omitting the IN term leaves
                // a phantom g*vSat0 current in every on-state buck.
                AddRhs(b, r.In, g * vSat0);
                AddRhs(b, r.Out, -g * vSat0);
            }
            double iq = (sdOff || r.HiccupT > 0.0) ? 80e-6
                : (r.Tripped ? c.RegIqA * 0.2 : c.RegIqA);
            if (!r.BurstOn && c.RegBurstDuty > 0.0) iq *= 0.3;
            if (iq > 0.0 && r.Gnd != r.In)
            {
                double gq = iq / Math.Max(Math.Abs(vinG), 0.5);
                StampG(a, r.In, r.Gnd, gq);
            }
            if (r.Adj != r.Gnd && r.Adj != r.Out)
                StampG(a, r.Adj, r.Gnd, 1e-8);
            _ = vsw; _ = h;
        }

        /// <summary>Round-72: commit the switching-buck state
        /// from the SOLVED voltages — switch current at the
        /// operating point, cycle-by-cycle peak limit with the
        /// datasheet's frequency-foldback second stage (sec 7.9
        /// note 3), the voltage-mode PI loop on the sensed FB
        /// (fixed versions through their internal divider:
        /// R1=2.5k, R2 per version — block diagram sec 8.2),
        /// oscillator phase advance, thermal latch, VIN abs-max
        /// burn, and the dissipation readback (conduction
        /// Vsat*Isw + operating quiescent, Fig 7-7).</summary>
        private void CommitSwReg(ElReg r, SchematicComponent c,
            double h, double vin, double vsw, double gndV)
        {
            double vinG = vin - gndV;
            double vfb = Volts(r.Adj);
            bool sdOff = r.OnOff >= 0 && RowOf(r.OnOff) >= 0
                && Volts(r.OnOff) > 1.3;
            // Round-74: adjustable switching parts (the rail is
            // set by an external divider sensed raw at FB) —
            // LM2596-ADJ, TPS5430, MP1584 share the adj semantics.
            bool adjSw = c.PartId == "lm2596-adj"
                || c.PartId == "tps5430" || c.PartId == "mp1584";
            double vSat0, rSlope;
            SwVsatModel(c, out vSat0, out rSlope);
            // ---- switch current at the solved point ----------
            double isw = 0.0;
            if (r.SwOn && !r.Tripped)
            {
                isw = ((vin - vSat0) - vsw) / rSlope;
                if (isw < 0.0) isw = 0.0;
            }
            r.IswLast = isw;
            if (isw > r.IswPeak) r.IswPeak = isw;
            // R82.5: the solved LS branch current (freewheel, INTO the
            // SW node) gates the next stamp's diode emulation. The arm
            // written by an HS stamp survives its own commit (only a
            // latched-open LS commit writes zero) — wiping it made the
            // LS never gate in after a pulse (R82.4 regression).
            r.LsI = r.LsStamped
                ? r.StampHist - r.StampG * vsw
                : (r.HsStamped ? 1.0 : 0.0);
            if (r.HsStamped && r.SwL != null && r.SwLSign == 0
                && r.SwL.Iprev != 0.0)
                r.SwLSign = r.SwL.Iprev > 0.0 ? 1 : -1;
            double fsw0 = c.RegFswHz > 0.0 ? c.RegFswHz : 150000.0;
            double fsEff = r.FreqScale;
            if (fsEff < 0.05) fsEff = 0.05;
            if (fsEff > 1.0) fsEff = 1.0;
            double alpha = h * fsw0 * fsEff * 0.25;
            if (alpha > 1.0) alpha = 1.0;
            if (alpha < 0.0) alpha = 0.0;
            r.IswAvg += (isw - r.IswAvg) * alpha;
            double iqOp = sdOff ? 80e-6
                : (r.Tripped ? c.RegIqA * 0.2
                    : (c.RegIqOpA > 0.0 ? c.RegIqOpA : 0.0175));
            r.IinLast = r.IswAvg + iqOp;
            // IswAvg is the average of the pulsed high-side switch
            // current, not the output/inductor current.  Prefer the
            // solved coil state; the duty conversion is only the
            // CCM fallback when no coil was attached to SW.
            if (r.SwL != null)
                r.IoutLast = r.SwL.Iprev;
            else if (r.Duty > 1e-6)
                r.IoutLast = r.IswAvg / r.Duty;
            else
                r.IoutLast = 0.0;
            r.IadjLast = 0.0;
            double pCond = (r.SwOn && !r.Tripped)
                ? isw * (vSat0 + isw * rSlope) : 0.0;
            // Round-76: the synchronous LS-FET's conduction
            // loss over the off fraction (inductor current
            // estimated from the switch-current EMA).
            double pLs = 0.0;
            if (c.RegSync && !r.Tripped && !sdOff && vinG > 0.5)
            {
                double vLs = c.RegVsatLsV > 0.0
                    ? c.RegVsatLsV : 0.18;
                double rLs = 0.9 * vLs / 3.0;
                if (rLs < 1e-4) rLs = 1e-4;
                double iLest = r.IswAvg / Math.Max(r.Duty, 0.05);
                double frac = 1.0 - r.Duty;
                if (frac < 0.0) frac = 0.0;
                pLs = frac * (0.1 * vLs * iLest + rLs * iLest * iLest);
            }
            r.PLast = pCond + pLs + Math.Max(vinG, 0.0) * iqOp;
            // ---- VIN abs-max puncture (burn) -------------------
            bool overVin = c.RegVdmaxV > 0.0 && vinG > c.RegVdmaxV;
            if (overVin)
            {
                r.State += h;
                if (r.State > 0.010)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                    r.State = 10.0;
                }
            }
            else if (r.State <= 10.0)
            {
                r.State = Math.Max(0.0, r.State - h * 0.5);
            }
            // ---- thermal shutdown latch (hysteresis) -----------
            double tj = c.ThermalTempC;
            if (!r.Tripped && tj >= c.RegTshutdownC)
                r.Tripped = true;
            else if (r.Tripped)
            {
                double tstart = c.RegTstartC > 0.0
                    ? c.RegTstartC : c.RegTshutdownC - 20.0;
                if (tj <= tstart) r.Tripped = false;
            }
            // ---- cycle-by-cycle peak limit + freq foldback -----
            double ilim = c.RegIlimitA > 0.0 ? c.RegIlimitA : 4.5;
            if (isw > ilim) { r.CycTrip = true; r.TripN++; r.TripH += h; }
            r.CycN++; r.CycH += h;
            // R82.3: the loop saturated AND the switch current-limited
            // — the part cannot reach its rail (SW-C's 1-ohm load
            // grazes ilim at duty = 1, IswPeak 4.48 vs 4.5, TripFrac
            // ~0.002, so the trip-fraction law read it as healthy).
            bool satOverload = r.Duty >= 0.98 && r.TripFrac > 0.001;
            if ((r.CycTrip && r.IswPeak > ilim) || satOverload)
            {
                // Round-82: the honest overload measure is HOW MUCH
                // OF THE CYCLE the regulator spends current-limited.
                // The old severity law never engaged on the current
                // side alone — the cycle-by-cycle trip clamps IswPeak
                // at ilim, so sevP ~= 1.0 forever, and sevV needs the
                // output already collapsed (SW-C held duty=1 at full
                // frequency and read 4.3 V on a 5 V part). The fold
                // target follows the trip fraction monotonically and
                // the scale servos toward it (2027-01-05, below);
                // a soft load never trips, never folds (SW-A/B/D
                // untouched — they never trip).
                double tFold = 1.0 - 1.2 * r.TripFrac;
                if (satOverload)
                {
                    // R82.3: fold to the floor like the hard-short
                    // case — the trip then caps the on-time and the
                    // effective duty falls with the period.
                    // 2027-01-04: only near regulation. A discharged
                    // output cap at startup saturates duty + trips
                    // every cycle exactly like a genuine overload,
                    // and folding there latches the bench at half
                    // voltage (MC34063 full-trace: duty=1, fscale
                    // pinned 0.07, Vout stuck at 38% of setpoint).
                    // Below half setpoint the generic TripFrac law
                    // still folds a true short (TripFrac -> 1).
                    // 2027-01-05 run2: the 50% LEVEL alone is not
                    // enough — a charging output cap crosses it
                    // legitimately (FSCALE_CROSS down at vfb=0.637,
                    // still rising, t=0.000672) and the level-only
                    // guard limit-cycled exactly on the threshold
                    // (vfb pinned 0.62-0.71, fscale bouncing
                    // 0.08-0.23, duty=1). The floor fold is for a
                    // SETTLED overload plateau: above half
                    // setpoint AND not rising (same-phase wrap
                    // trend, FbRising). A rising output is a
                    // startup in progress, never a plateau.
                    bool plateauOverload = !(c.RegVfbV > 0.0)
                        || (vfb >= 0.5 * c.RegVfbV && !r.FbRising);
                    if (plateauOverload)
                        tFold = 0.07;
                }
                if (tFold < 0.07) tFold = 0.07;
                // 2027-01-05: servo BOTH ways toward tFold (the
                // boost/ctrl siblings always did). The old
                // pull-down-only gate latched FreqScale at the
                // floor: a startup transient (early-cycle
                // TripFrac ~1) drags it to 0.07, then satOverload
                // holds the bench in this branch forever with
                // tFold=0.993 > FreqScale and nothing pulls it
                // back up (MC34063 retest: fscale pinned 0.07,
                // vfb 0.47, duty 1.00, whole run). SW-C unchanged:
                // there tFold=0.07 <= FreqScale always held.
                double pull = h * fsw0 * fsEff * 2.0;
                if (pull > 1.0) pull = 1.0;
                r.FreqScale += (tFold - r.FreqScale) * pull;
            }
            else
            {
                double rec = h * fsw0 * fsEff * 0.5;
                if (rec > 1.0) rec = 1.0;
                if (r.TripFrac > 0.1)
                {
                    // Round-82: still current-limited from the last
                    // cycle — honest recovery must not climb while
                    // the trip keeps firing; hold the fold.
                }
                else if (r.FreqScale < 1.0)
                    r.FreqScale += (1.0 - r.FreqScale) * rec;
                if (r.FreqScale > 1.0) r.FreqScale = 1.0;
            }
            // Runtime trace: FSCALE_CROSS on 0.5 crossings, so a
            // startup dive/recovery inside one UI tick stays
            // visible (tick aggregates hid the t<4.3ms dive).
            if (r.FreqScale >= 0.5 && !r.FsHiSide)
            {
                r.FsHiSide = true;
                Log.Info("FSCALE_CROSS t=" + TimeSeconds.ToString("0.######",
                    CultureInfo.InvariantCulture) + " dir=up fscale="
                    + r.FreqScale.ToString("0.000", CultureInfo.InvariantCulture)
                    + " vfb=" + vfb.ToString("0.000", CultureInfo.InvariantCulture)
                    + " trip=" + r.TripFrac.ToString("0.0000", CultureInfo.InvariantCulture)
                    + " duty=" + r.Duty.ToString("0.00", CultureInfo.InvariantCulture)
                    + " rising=" + (r.FbRising ? "1" : "0")
                    + " dvfb=" + r.FbTrend.ToString("G4", CultureInfo.InvariantCulture)
                    + " part=" + c.PartId);
            }
            else if (r.FreqScale < 0.5 && r.FsHiSide)
            {
                r.FsHiSide = false;
                Log.Info("FSCALE_CROSS t=" + TimeSeconds.ToString("0.######",
                    CultureInfo.InvariantCulture) + " dir=down fscale="
                    + r.FreqScale.ToString("0.000", CultureInfo.InvariantCulture)
                    + " vfb=" + vfb.ToString("0.000", CultureInfo.InvariantCulture)
                    + " trip=" + r.TripFrac.ToString("0.0000", CultureInfo.InvariantCulture)
                    + " duty=" + r.Duty.ToString("0.00", CultureInfo.InvariantCulture)
                    + " rising=" + (r.FbRising ? "1" : "0")
                    + " dvfb=" + r.FbTrend.ToString("G4", CultureInfo.InvariantCulture)
                    + " part=" + c.PartId);
            }
            // ---- voltage-mode PI (gain-scheduled by VIN) -------
            double vfbEff;
            if (adjSw) vfbEff = vfb;
            else vfbEff = c.RegVoutV > 0.0
                ? vfb * (c.RegVfbV / c.RegVoutV) : vfb;
            double uvloB = c.RegVuvloV > 0.0 ? c.RegVuvloV : 3.5;
            if (vinG >= uvloB) r.UvloOn = true;
            else if (vinG < uvloB - c.RegUvloHysV) r.UvloOn = false;
            bool faultNow = RegFaultCondition(r, c);
            // Round-78: hiccup restart — persistent foldback
            // pinned at the frequency floor arms the fault
            // timer; the off interval resets the soft-start so
            // the restart climbs the ramp again (TPS543x:
            // reference grounded, FET off, restart under
            // slow-start; hiccup time 16 ms typ).
            if (r.HiccupT > 0.0)
            {
                r.HiccupT -= h;
                if (r.HiccupT < 0.0) r.HiccupT = 0.0;
            }
            if (c.RegHiccupOffMs > 0.0 && faultNow
                && r.UvloOn && !r.Tripped)
            {
                r.FaultT += h;
                if (r.FaultT > 0.010 && r.HiccupT <= 0.0)
                {
                    r.HiccupT = c.RegHiccupOffMs * 1e-3;
                    r.FaultT = 0.0;
                    r.SoftT = 0.0;
                    r.SwInit = false;
                }
            }
            else
            {
                r.FaultT = Math.Max(0.0, r.FaultT - h * 0.5);
            }
            bool alive = r.UvloOn && !r.Tripped && !c.Burned
                && !sdOff && r.HiccupT <= 0.0;
            // Round-75: soft-start — the reference ramps over
            // RegSoftMs from power-up (TPS5430 slow-start 8 ms
            // typ); until it arrives the loop regulates to the
            // ramped fraction of the target, and the FF seed
            // below is scaled with it so the rail climbs the
            // ramp instead of overshooting it.
            double softF = 1.0;
            if (c.RegSoftMs > 0.0)
            {
                if (alive) r.SoftT += h;
                else r.SoftT = 0.0;
                softF = r.SoftT / (c.RegSoftMs * 1e-3);
                if (softF > 1.0) softF = 1.0;
                if (softF < 0.0) softF = 0.0;
            }
            double err = c.RegVfbV * softF - vfbEff;
            // R82.7.3/82.7.4: witnesses (after the err math, before use)
            if (vfbEff > r.FbHi)
            {
                r.FbHi = vfbEff;
                r.FbHiT = TimeSeconds;
            }
            if (vfbEff < r.FbLo)
            {
                r.FbLo = vfbEff;
                r.FbLoT = TimeSeconds;
                r.DutyLo = r.Duty;
                r.BurstLo = r.BurstOn ? 1 : 0;
            }
            if (r.SwL != null)
            {
                if (r.SwL.Iprev > r.IlMx) r.IlMx = r.SwL.Iprev;
                if (r.SwL.Iprev < r.IlMn) r.IlMn = r.SwL.Iprev;
            }
            if (vsw < r.OutMn) r.OutMn = vsw;
            if (vsw > r.OutMx) r.OutMx = vsw;
            bool wild = vfbEff < -0.05 || vfbEff > 0.85;
            if (wild)
            {
                r.WildN++;
                r.WildT = TimeSeconds;
                r.WildVfb = vfbEff;
                r.WildVsw = vsw;
                r.WildIl = r.SwL != null ? r.SwL.Iprev : double.NaN;
                r.WildGin = r.StampGin;
                r.WildDuty = r.Duty;
                r.WildLs = r.LsStamped ? 1 : 0;
                r.WildHs = r.HsStamped ? 1 : 0;
                r.WildMarch = MarchIters;
                r.WildDelta = MarchDelta;
                // R82.7.6: rail voltage + FB KCL residual (the SW-O
                // fixture's 3k/1k divider; the whisper is the reg's
                // 1e-8 ADJ bias). Decides "rail dove" vs "FB row broke".
                if (r.SwL != null)
                {
                    double vrail = Volts(r.SwL.B);
                    r.WildVout = vrail;
                    r.WildKcl = (vrail - vfb) / 3000.0
                        - vfb / 1000.0
                        - 1e-8 * (vfb - Volts(r.Gnd));
                }
            }
            r.ErrLast = err;
            if (!r.SwInit)
            {
                double ff;
                if (adjSw)
                    ff = 4.0 * Math.Max(vfb, 0.0) / Math.Max(vinG, 0.5);
                else
                    ff = c.RegVoutV / Math.Max(vinG, 0.5);
                ff *= softF;
                r.Integ = ff < 0.0 ? 0.0 : (ff > 0.95 ? 0.95 : ff);
                r.SwInit = true;
            }
            if (alive)
            {
                // Round-84: per-part PI-gain multiplier
                // (1.0 everywhere except the silicon that runs
                // this loop hard, e.g. the MP1584's 1.4 MHz).
                double kiM = c.RegKiMult > 0.0 ? c.RegKiMult : 1.0;
                double ki = 1600.0 * kiM / Math.Max(vinG, 2.0);
                r.Integ += ki * err * h;
                if (r.Integ < 0.0) r.Integ = 0.0;
                if (r.Integ > 1.05) r.Integ = 1.05;
                r.KiLast = ki;
            }
            double duty = r.Integ + 0.05 * err;
            if (duty < 0.0) duty = 0.0;
            if (duty > 1.0) duty = 1.0;
            // Round-78: burst / pulse-skip at light load
            // (MP1584 pulse-skip in silicon): below the burst
            // duty the loop bang-bangs across a ±1% band around
            // the reference instead of switching every cycle at
            // vanishing duty; restart reseeds the integrator
            // to the feedforward estimate.
            if (c.RegBurstDuty > 0.0 && alive)
            {
                bool lightLoad = r.IswAvg < c.RegBurstDuty * ilim;
                if (!lightLoad) r.BurstOn = true;
                else if (r.BurstOn && vfbEff >= c.RegVfbV * 1.002)
                    r.BurstOn = false;
                else if (!r.BurstOn && vfbEff <= c.RegVfbV * 0.99)
                {
                    r.BurstOn = true;
                    r.EdgesN++;
                    double ffB = adjSw
                        ? 4.0 * Math.Max(vfb, 0.0) / Math.Max(vinG, 0.5)
                        : c.RegVoutV / Math.Max(vinG, 0.5);
                    r.Integ = ffB < 0.0 ? 0.0
                        : (ffB > 0.95 ? 0.95 : ffB);
                    duty = r.Integ + 0.05 * err;
                    if (duty < 0.0) duty = 0.0;
                    if (duty > 1.0) duty = 1.0;
                }
                if (!r.BurstOn) duty = 0.0;
            }
            r.Duty = duty;
            // ---- oscillator advance (once per sub-step) --------
            double fEff = fsw0 * fsEff;
            r.Phase += h * fEff;
            if (r.Phase >= 1.0)
            {
                r.Phase -= Math.Floor(r.Phase);
                // Same-phase FB trend for the plateau test:
                // wrap samples land at (nearly) one oscillator
                // phase per cycle, so switching ripple on the
                // divider mostly cancels in the difference; the
                // EMA (tau ~4 cycles) swallows what remains so a
                // one-cycle flicker cannot engage the floor fold.
                r.FbTrend += 0.25 * ((vfb - r.FbPrevCyc) - r.FbTrend);
                r.FbPrevCyc = vfb;
                r.FbRising = c.RegVfbV > 0.0
                    && r.FbTrend > 0.001 * c.RegVfbV;
                r.TripFrac = r.CycH > 0.0
                    ? r.TripH / r.CycH : 0.0;
                r.TripN = 0; r.CycN = 0;
                r.TripH = 0.0; r.CycH = 0.0;
                r.CycTrip = false;
                r.IswPeak = 0.0;
            }
            // Runtime trace witnesses (foldback diagnosis).
            RegFreqScale = r.FreqScale;
            RegTripFrac = r.TripFrac;
            RegDuty = r.Duty;
            RegIswPeak = r.IswPeak;
            RegVfb = vfb;
            bool swNext = alive && !r.CycTrip && r.Phase < duty;
            if (swNext && !r.SwOn)
                r.BlankT = 300e-9;   // R82.10: cover the turn-on spike
            r.SwOn = swNext;
            _ = tj;
        }

        /// <summary>Round-74: one boost-switch stamp (class 3,
        /// MT3608/XL6009). The committed PWM state either ties
        /// the SW pin to the return through the MOSFET drop
        /// I*RDS(on) (a Norton branch SW->GND with the small
        /// offset) or opens it to the SW leakage; the
        /// user-wired inductor (VIN->SW) and catch diode
        /// (SW->OUT) carry the energy, exactly as the buck's
        /// external L and diode do. Quiescent draw stamps
        /// IN->GND; the FB bias is the buck's whisper.</summary>
        private void StampBoostReg(double[,] a, double[] b, ElReg r, double h)
        {
            SchematicComponent c = r.Comp;
            if (c == null) return;
            double vin = Volts(r.In);
            double vgnd = Volts(r.Gnd);
            double vinG = vin - vgnd;
            if (c.RegVdmaxV > 0.0 && vinG > c.RegVdmaxV + 2.0)
            {
                r.StampG = 0.0; r.StampHist = 0.0; r.StampGin = 1e-6;
                StampG(a, r.Out, r.Gnd, 1e-6);
                return;
            }
            double vSat0, rSlope;
            SwVsatModel(c, out vSat0, out rSlope);
            if (!r.SwOn || r.Tripped || r.HiccupT > 0.0)
            {
                r.StampG = 0.0; r.StampHist = 0.0; r.StampGin = 1e-6;
                StampG(a, r.Out, r.Gnd, 1e-6);
            }
            else
            {
                double g = 1.0 / rSlope;
                r.StampG = g;
                r.StampHist = g * vSat0;
                r.StampGin = g;
                StampG(a, r.Out, r.Gnd, g);
                AddRhs(b, r.Out, g * vSat0);
            }
            double iq = r.HiccupT > 0.0 ? 80e-6
                : (r.Tripped ? c.RegIqA * 0.2 : c.RegIqA);
            if (!r.BurstOn && c.RegBurstDuty > 0.0) iq *= 0.3;
            if (iq > 0.0 && r.Gnd != r.In)
            {
                double gq = iq / Math.Max(Math.Abs(vinG), 0.5);
                StampG(a, r.In, r.Gnd, gq);
            }
            if (r.Adj != r.Gnd && r.Adj != r.Out)
                StampG(a, r.Adj, r.Gnd, 1e-8);
            _ = h;
        }

        /// <summary>Round-74: commit the boost state from the
        /// SOLVED switch-node voltage — MOSFET peak current with
        /// the buck's cycle-by-cycle limit + frequency-foldback
        /// shape (severity from the FB collapse ratio, the only
        /// output sense a boost has), a voltage-mode PI on the
        /// raw FB (boost parts regulate through an external
        /// divider, so FB is always sensed unscaled), a modest
        /// seed the PI climbs from, and a 92% duty ceiling
        /// (MT3608 max duty typ). When VIN reaches the target
        /// the duty falls to zero and the input passes through
        /// L+diode — the honest boost law. The input-current
        /// readback is the switch-side estimate (inductor
        /// average from the duty EMA); in pass-through it
        /// under-reads, while the dissipation (switch
        /// conduction + quiescent) stays honest.</summary>
        private void CommitBoostReg(ElReg r, SchematicComponent c,
            double h, double vin, double vsw, double gndV)
        {
            double vinG = vin - gndV;
            double vfbRaw = Volts(r.Adj);
            // 2027-01-17: FB sense filtering for the boost PI.
            // The raw Adj pin carries per-substep switching-phase
            // ripple (divider body-C companions + output-cap
            // TR/ESL vertex swings: measured 0.49..0.70 V around
            // a 0.59 V mean on the MT3608 bench, 01-17 log) --
            // integrating that ripple rails the integrator at
            // 0.92 and trips the zero-above-ref cut on most
            // cycles, so duty chatters 0.92/0 and the rail parks
            // ~2% low. The silicon FB path is bandwidth-limited;
            // a tau of 12 switching periods tracks the loop
            // without hiding real output movement (startup,
            // line and load steps are >>10 us events). Foldback
            // severity, PI error, zero-above-ref and the burst
            // band all read the filtered sense below.
            if (r.VfbFilt == 0.0) r.VfbFilt = vfbRaw;
            {
                double fswFb = c.RegFswHz > 0.0
                    ? c.RegFswHz : 400000.0;
                double fsFb = r.FreqScale;
                if (fsFb < 0.05) fsFb = 0.05;
                if (fsFb > 1.0) fsFb = 1.0;
                double fbTau = 12.0 / (fswFb * fsFb);
                r.VfbFilt += (vfbRaw - r.VfbFilt)
                    * (h / (fbTau + h));
            }
            double vfb = r.VfbFilt;
            // 2027-01-06: BlankT decrement (mirror of
            // CommitCtrlReg) — without it the 200 ns blanking
            // never expires and the peak/trip gates below stay
            // shut forever (sweep2 retest: iswpk read 0.00 in
            // every tick, current limit fully disabled).
            if (r.BlankT > 0.0)
            {
                r.BlankT -= h;
                if (r.BlankT < 0.0) r.BlankT = 0.0;
            }
            double vSat0, rSlope;
            SwVsatModel(c, out vSat0, out rSlope);
            // 2027-01-08 (sweep3): the vsw/rSlope inversion read
            // a constant 5.48 A every cycle (vsw=0.42 V) while the
            // input ammeter averaged 0.73 A — the solved SW-node
            // voltage at post-blanking commits is not the switch
            // drop (diode-companion / march-pass artifact), so the
            // vsw-derived current false-tripped every cycle and
            // pinned the output at pass-through. The boost switch
            // current IS the coil current during on-time (series
            // Vin-L-SW path); read it from SwL when the coil is
            // wired (buck already trusts SwL.Iprev for IoutLast),
            // keep the vsw inversion only as the no-coil fallback.
            // The diag latch below keeps proving the artifact:
            // mxvsw vs il at the max-vsw commit of each cycle.
            if (r.SwL == null && !r.SwLChecked)
            {
                r.SwLChecked = true;
                r.SwL = FindSwitchInductor(r);
            }
            // 2027-01-09: falling-edge capture. The first
            // off-commit after on-time reads the turn-off solve:
            // its vsw decides whether the march committed a
            // both-off collision (vsw in the hundreds) or a clean
            // diode takeover (vsw ~= Vout + Vf), and its passes
            // count the PnjLimit walk.
            if (r.DiagPrevOn && !r.SwOn)
            {
                r.DiagFallVsw = vsw;
                r.DiagFallIl = r.SwL != null
                    ? r.SwL.Iprev : double.NaN;
                r.DiagFallMt = MarchIters;
                // 2027-01-12: diode state AT capture -- worst
                // |vd-VdLin| over _ds, its vd/VdLin/anode volts.
                // Volts() here reads _lastX (the committed break
                // iterate), so fvd=/fvdl= split "march committed
                // a lagged stamp" from "capture read a stale
                // iterate / a different net".
                r.DiagFallVd = 0.0;
                r.DiagFallVdl = 0.0;
                r.DiagFallVa = 0.0;
                r.DiagFallH = h;
                r.DiagFallOr = RowOf(r.Out);
                r.DiagFallKx = double.NaN;
                r.DiagFallCv = double.NaN;
                ElD capD = null;
                double capOff = -1.0;
                for (int di2 = 0; di2 < _ds.Count; di2++)
                {
                    ElD dd2 = _ds[di2];
                    double vd2 = Volts(dd2.A) - Volts(dd2.K);
                    double off2 = Math.Abs(vd2 - dd2.VdLin);
                    if (off2 > capOff)
                    {
                        capOff = off2;
                        capD = dd2;
                        r.DiagFallVd = vd2;
                        r.DiagFallVdl = dd2.VdLin;
                        r.DiagFallVa = Volts(dd2.A);
                    }
                }
                // 2027-01-14: capture-split v2 -- the capture
                // piece's h, the external-cathode volts behind
                // the bulk-Rs element, the committed branch
                // current + stamp conductance, the Vprev the
                // last stamp consumed, the main-solve vd, and
                // the output-cap history behind the cathode.
                if (capD != null)
                {
                    r.DiagFallAr = RowOf(capD.A);
                    r.DiagFallDi = capD.IfLast;
                    r.DiagFallGs = capD.GStamp;
                    r.DiagFallGj = capD.LastGj;
                    r.DiagFallSp = capD.StampVprev;
                    r.DiagFallMvd = capD.LastMainVd;
                    int vKx = -1;
                    for (int ri3 = 0; ri3 < _rs.Count; ri3++)
                    {
                        if (_rs[ri3].A == capD.K)
                        {
                            vKx = _rs[ri3].B;
                            r.DiagFallKx = Volts(vKx);
                            break;
                        }
                    }
                    if (vKx >= 0)
                    {
                        r.DiagFallKrow = RowOf(vKx);
                        for (int ci3 = 0; ci3 < _cs.Count; ci3++)
                        {
                            if (_cs[ci3].A == vKx || _cs[ci3].B == vKx)
                            {
                                r.DiagFallCv = _cs[ci3].Vprev;
                                break;
                            }
                        }
                    }
                }
                // 2027-01-15: v3 -- coil terminal diff, Adj
                // volts, output-cap terminal volts + history,
                // and the wire sub-edge state touching the SW
                // (orow) and anode (arow) vertices.
                r.DiagFallVl = r.SwL != null
                    ? Volts(r.SwL.A) - Volts(r.SwL.B) : 0.0;
                r.DiagFallAdj = Volts(r.Adj);
                r.DiagFallWIp = 0.0;
                r.DiagFallWIp2 = 0.0;
                r.DiagFallWl = 0.0;
                r.DiagFallWOth = -1;
                r.DiagFallWOth2 = -1;
                for (int wi3 = 0; wi3 < _wires.Count; wi3++)
                {
                    WireEdge we3 = _wires[wi3];
                    for (int si3 = 0; si3 < we3.Subs.Count; si3++)
                    {
                        WireSub sb3 = we3.Subs[si3];
                        int raW = RowOf(sb3.A);
                        int rbW = RowOf(sb3.B);
                        if (r.DiagFallWOth < 0
                            && (raW == r.DiagFallOr
                                || rbW == r.DiagFallOr))
                        {
                            r.DiagFallWIp = sb3.IPrev;
                            r.DiagFallWl = sb3.LwH;
                            r.DiagFallWOth = raW == r.DiagFallOr
                                ? rbW : raW;
                        }
                        if (r.DiagFallWOth2 < 0
                            && (raW == r.DiagFallAr
                                || rbW == r.DiagFallAr))
                        {
                            r.DiagFallWIp2 = sb3.IPrev;
                            r.DiagFallWOth2 = raW == r.DiagFallAr
                                ? rbW : raW;
                        }
                    }
                }
                r.DiagFallOut = 0.0;
                r.DiagFallCv2 = double.NaN;
                for (int ci4 = 0; ci4 < _cs.Count; ci4++)
                {
                    if (_cs[ci4].Farad > 4e-4)
                    {
                        r.DiagFallOut = Volts(_cs[ci4].A);
                        r.DiagFallCv2 = _cs[ci4].Vprev;
                        break;
                    }
                }
            }
            r.DiagPrevOn = r.SwOn;
            double isw = 0.0;
            if (r.SwOn && !r.Tripped)
            {
                if (r.SwL != null)
                {
                    isw = Math.Abs(r.SwL.Iprev);
                }
                else
                {
                    isw = (vsw - gndV - vSat0) / rSlope;
                    if (isw < 0.0) isw = 0.0;
                }
                if (vsw > r.DiagMxVsw)
                {
                    r.DiagMxVsw = vsw;
                    r.DiagMxIl = r.SwL != null
                        ? r.SwL.Iprev : double.NaN;
                    r.DiagMxMt = MarchIters;
                    r.DiagMxBlk = r.BlankT;
                    r.DiagMxPh = r.Phase;
                }
            }
            r.IswLast = isw;
            // 2027-01-06: leading-edge blanking (mirror of the
            // class-10 R82.10 fix): the first on-commit after a
            // rising edge reads a turn-on spike (the MT3608 sweep
            // measured iswpk=1.97 A at duty 0.09 — real current
            // cannot move that fast through 10 uH), which latched
            // CycTrip every cycle and crushed effective duty,
            // sticking the output at the pass-through level.
            if (isw > r.IswPeak && r.BlankT <= 0.0) r.IswPeak = isw;
            double fsw0 = c.RegFswHz > 0.0 ? c.RegFswHz : 400000.0;
            double fsEff = r.FreqScale;
            if (fsEff < 0.05) fsEff = 0.05;
            if (fsEff > 1.0) fsEff = 1.0;
            double alpha = h * fsw0 * fsEff * 0.25;
            if (alpha > 1.0) alpha = 1.0;
            if (alpha < 0.0) alpha = 0.0;
            r.IswAvg += (isw - r.IswAvg) * alpha;
            double iqOp = r.Tripped ? c.RegIqA * 0.2
                : (c.RegIqOpA > 0.0 ? c.RegIqOpA : c.RegIqA);
            double dPrev = r.Duty < 0.03 ? 0.03 : r.Duty;
            double iL = r.IswAvg / dPrev;
            r.IinLast = iL + iqOp;
            r.IoutLast = iL * (1.0 - dPrev);
            if (r.IoutLast < 0.0) r.IoutLast = 0.0;
            r.IadjLast = 0.0;
            double pCond = (r.SwOn && !r.Tripped)
                ? isw * (vSat0 + isw * rSlope) : 0.0;
            r.PLast = pCond + Math.Max(vinG, 0.0) * iqOp;
            bool overVin = c.RegVdmaxV > 0.0 && vinG > c.RegVdmaxV;
            if (overVin)
            {
                r.State += h;
                if (r.State > 0.010)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                    r.State = 10.0;
                }
            }
            else if (r.State <= 10.0)
            {
                r.State = Math.Max(0.0, r.State - h * 0.5);
            }
            double tj = c.ThermalTempC;
            if (!r.Tripped && tj >= c.RegTshutdownC)
                r.Tripped = true;
            else if (r.Tripped)
            {
                double tstart = c.RegTstartC > 0.0
                    ? c.RegTstartC : c.RegTshutdownC - 20.0;
                if (tj <= tstart) r.Tripped = false;
            }
            double ilim = c.RegIlimitA > 0.0 ? c.RegIlimitA : 4.0;
            if (isw > ilim && r.BlankT <= 0.0) r.CycTrip = true;
            // 2027-01-08: witness-only trip bookkeeping (buck
            // parity). Boost control never reads TripFrac (its
            // foldback rides the CycTrip sevV/sevP law above;
            // every TripFrac control read -- satOverload/tFold/
            // servo -- lives in CommitSwReg), but RUN_EVAL and
            // SIMTRACE trip= read a stale 0.0000 while the part
            // tripped every cycle.
            if (r.CycTrip) r.TripH += h;
            r.CycH += h;
            if (r.CycTrip && r.IswPeak > ilim)
            {
                // 2027-01-04 (repair-law audit of the buck foldback
                // latch): same startup trap as CommitCtrlReg's
                // R82.10 — at vfb~0 the bare 50 mV floor pinned sevV
                // at 12 (MT3608) / 25 (XL6009) and dragged the fold
                // target to the 0.07 floor on every trip while the
                // output cap charged. Floor tracks the reference
                // (0.2x caps sevV at 5, target >= 0.238); a REAL hard
                // short still folds deep through sevP = IswPeak/ilim.
                double sevV = c.RegVfbV
                    / Math.Max(vfb, Math.Max(0.05, 0.2 * c.RegVfbV));
                double sevP = r.IswPeak / ilim;
                double sev = sevV > sevP ? sevV : sevP;
                double target = 1.0 / (1.0 + 0.8 * (sev - 1.0));
                if (target < 0.07) target = 0.07;
                double pull = h * fsw0 * fsEff * 2.0;
                if (pull > 1.0) pull = 1.0;
                r.FreqScale += (target - r.FreqScale) * pull;
            }
            else
            {
                double rec = h * fsw0 * fsEff * 0.5;
                if (rec > 1.0) rec = 1.0;
                if (r.FreqScale < 1.0)
                    r.FreqScale += (1.0 - r.FreqScale) * rec;
                if (r.FreqScale > 1.0) r.FreqScale = 1.0;
            }
            double uvloB = c.RegVuvloV > 0.0 ? c.RegVuvloV : 2.0;
            if (vinG >= uvloB) r.UvloOn = true;
            else if (vinG < uvloB - c.RegUvloHysV) r.UvloOn = false;
            bool faultNow = RegFaultCondition(r, c);
            // Round-78: hiccup restart — persistent foldback
            // pinned at the frequency floor arms the fault
            // timer; the off interval resets the soft-start so
            // the restart climbs the ramp again (TPS543x:
            // reference grounded, FET off, restart under
            // slow-start; hiccup time 16 ms typ).
            if (r.HiccupT > 0.0)
            {
                r.HiccupT -= h;
                if (r.HiccupT < 0.0) r.HiccupT = 0.0;
            }
            if (c.RegHiccupOffMs > 0.0 && faultNow
                && r.UvloOn && !r.Tripped)
            {
                r.FaultT += h;
                if (r.FaultT > 0.010 && r.HiccupT <= 0.0)
                {
                    r.HiccupT = c.RegHiccupOffMs * 1e-3;
                    r.FaultT = 0.0;
                    r.SoftT = 0.0;
                    r.SwInit = false;
                }
            }
            else
            {
                r.FaultT = Math.Max(0.0, r.FaultT - h * 0.5);
            }
            bool alive = r.UvloOn && !r.Tripped && !c.Burned
                && r.HiccupT <= 0.0;
            // Round-75: soft-start ramp on the reference (the
            // MT3608's internal soft-start), integrator seed
            // scaled with it.
            double softF = 1.0;
            if (c.RegSoftMs > 0.0)
            {
                if (alive) r.SoftT += h;
                else r.SoftT = 0.0;
                softF = r.SoftT / (c.RegSoftMs * 1e-3);
                if (softF > 1.0) softF = 1.0;
                if (softF < 0.0) softF = 0.0;
            }
            double err = c.RegVfbV * softF - vfb;
            if (!r.SwInit)
            {
                r.Integ = 0.35 * softF;
                r.SwInit = true;
            }
            if (alive)
            {
                // Round-84: per-part PI-gain multiplier
                // (1.0 everywhere except the silicon that runs
                // this loop hard, e.g. the MT3608's 1.2 MHz).
                double kiM = c.RegKiMult > 0.0 ? c.RegKiMult : 1.0;
                double ki = 1600.0 * kiM / Math.Max(vinG, 2.0);
                r.Integ += ki * err * h;
                if (r.Integ < 0.0) r.Integ = 0.0;
                if (r.Integ > 0.92) r.Integ = 0.92;
            }
            double duty = r.Integ + 0.05 * err;
            if (duty < 0.0) duty = 0.0;
            if (duty > 0.92) duty = 0.92;
            // Round-84: no switching while the rail is at/above
            // the reference — the boost pass-through law. The
            // L+diode path feeds the output anyway; whenever
            // vfb dips under the reference the PI resumes and
            // the rail re-charges, settling just below the
            // target instead of overshooting past the band.
            bool zeroOff = c.RegZeroAboveRef && alive
                && vfb >= c.RegVfbV;
            if (zeroOff)
            {
                duty = 0.0;
            }
            else if (r.ZeroOff && alive && r.DutyAvg > 0.0)
            {
                // 2027-01-18: release-edge integrator tracking.
                // The relay above toggles the applied duty
                // between Integ and 0; the error averaged over
                // that limit cycle is ~0, so Integ is quasi-
                // neutrally stable at whatever the startup ramp
                // wound it to (0.85 on the MT3608 bench, 01-18
                // log: tick duties split 0.85/0.00 with a mean
                // of 0.589 -- the true operating duty) and the
                // mean duty self-adjusts via the burst fraction
                // instead: peaked coil current (3.6 A edge
                // captures), excess I^2 loss, AM1 reading high.
                // On release, reseed Integ to the tracked mean
                // APPLIED duty: that mean is the duty the load
                // actually requires, so the loop resumes in
                // continuous conduction at the right duty
                // rather than burst-chattering from a wound-up
                // integrator. Load/line steps simply re-integrate
                // (and re-track) from there.
                r.Integ = r.DutyAvg;
                if (r.Integ < 0.0) r.Integ = 0.0;
                if (r.Integ > 0.92) r.Integ = 0.92;
                duty = r.Integ + 0.05 * err;
                if (duty < 0.0) duty = 0.0;
                if (duty > 0.92) duty = 0.92;
            }
            r.ZeroOff = zeroOff;
            // Round-78: PFM burst at light load (MT3608 in
            // silicon): below the burst duty the loop
            // bang-bangs across a ±1% band around the 0.6 V
            // reference; restart reseeds to a working duty.
            if (c.RegBurstDuty > 0.0 && alive)
            {
                double iLr = r.IswAvg / Math.Max(r.Duty, 0.05);
                bool lightLoad = iLr * (1.0 - r.Duty)
                    < c.RegBurstDuty * ilim;
                if (!lightLoad) r.BurstOn = true;
                else if (r.BurstOn && vfb >= c.RegVfbV * 1.002)
                    r.BurstOn = false;
                else if (!r.BurstOn && vfb <= c.RegVfbV * 0.99)
                {
                    r.BurstOn = true;
                    r.Integ = 0.3;
                    duty = r.Integ + 0.05 * err;
                    if (duty < 0.0) duty = 0.0;
                    if (duty > 0.92) duty = 0.92;
                }
                if (!r.BurstOn) duty = 0.0;
            }
            // 2027-01-18: track the mean APPLIED duty (after
            // every forcing law above) over ~1200 switching
            // periods; the zero-above-ref release reseeds the
            // integrator from this (see above).
            {
                double fsAvg = fsEff;
                if (fsAvg < 0.05) fsAvg = 0.05;
                if (fsAvg > 1.0) fsAvg = 1.0;
                double avgTau = 1200.0 / (fsw0 * fsAvg);
                if (r.DutyAvg == 0.0) r.DutyAvg = duty;
                else r.DutyAvg += (duty - r.DutyAvg)
                    * (h / (avgTau + h));
            }
            r.Duty = duty;
            double fEff = fsw0 * fsEff;
            r.Phase += h * fEff;
            if (r.Phase >= 1.0)
            {
                r.Phase -= Math.Floor(r.Phase);
                r.CycTrip = false;
                r.IswPeak = 0.0;
                // 2027-01-08: latch the cycle diag for bdiag=.
                RegBoostDiag = "mxvsw="
                    + r.DiagMxVsw.ToString("F3",
                        CultureInfo.InvariantCulture)
                    + " il=" + (double.IsNaN(r.DiagMxIl) ? "nan"
                        : r.DiagMxIl.ToString("F2",
                            CultureInfo.InvariantCulture))
                    + " mt=" + r.DiagMxMt
                    + " blk=" + r.DiagMxBlk.ToString("E1",
                        CultureInfo.InvariantCulture)
                    + " ph=" + r.DiagMxPh.ToString("F2",
                        CultureInfo.InvariantCulture)
                    + " fvsw=" + r.DiagFallVsw.ToString("F3",
                        CultureInfo.InvariantCulture)
                    + " fil=" + (double.IsNaN(r.DiagFallIl) ? "nan"
                        : r.DiagFallIl.ToString("F2",
                            CultureInfo.InvariantCulture))
                    + " fmt=" + r.DiagFallMt
                    + " dg=" + _dgFires + "/" + _dgEvals
                    + " dgmis=" + _dgMaxMis.ToString("F2",
                        CultureInfo.InvariantCulture)
                    + " dgoff=" + _dgMaxOff.ToString("F2",
                        CultureInfo.InvariantCulture)
                    + " mb=" + _marchBadN
                    + " ms=" + _marchSingN
                    + " nd=" + _ds.Count
                    + " fvd=" + r.DiagFallVd.ToString("F2",
                        CultureInfo.InvariantCulture)
                    + " fvdl=" + r.DiagFallVdl.ToString("F3",
                        CultureInfo.InvariantCulture)
                    + " fva=" + r.DiagFallVa.ToString("F2",
                        CultureInfo.InvariantCulture)
                    + " fmv=" + r.DiagMainVsw.ToString("F2",
                        CultureInfo.InvariantCulture)
                    + " fmd=" + MarchDelta.ToString("G3",
                        CultureInfo.InvariantCulture)
                    + " fh=" + r.DiagFallH.ToString("E2",
                        CultureInfo.InvariantCulture)
                    + " fkx=" + (double.IsNaN(r.DiagFallKx) ? "nan"
                        : r.DiagFallKx.ToString("F2",
                        CultureInfo.InvariantCulture))
                    + " fdi=" + r.DiagFallDi.ToString("G4",
                        CultureInfo.InvariantCulture)
                    + " fgs=" + r.DiagFallGs.ToString("G4",
                        CultureInfo.InvariantCulture)
                    + " fgj=" + r.DiagFallGj.ToString("G4",
                        CultureInfo.InvariantCulture)
                    + " fsp=" + r.DiagFallSp.ToString("F2",
                        CultureInfo.InvariantCulture)
                    + " fmvd=" + r.DiagFallMvd.ToString("F2",
                        CultureInfo.InvariantCulture)
                    + " fcv=" + (double.IsNaN(r.DiagFallCv) ? "nan"
                        : r.DiagFallCv.ToString("F2",
                        CultureInfo.InvariantCulture))
                    + " orow=" + r.DiagFallOr
                    + " arow=" + r.DiagFallAr
                    + " fvl=" + r.DiagFallVl.ToString("F2",
                        CultureInfo.InvariantCulture)
                    + " fadj=" + r.DiagFallAdj.ToString("F3",
                        CultureInfo.InvariantCulture)
                    + " fout=" + r.DiagFallOut.ToString("F2",
                        CultureInfo.InvariantCulture)
                    + " fcv2=" + (double.IsNaN(r.DiagFallCv2) ? "nan"
                        : r.DiagFallCv2.ToString("F2",
                        CultureInfo.InvariantCulture))
                    + " fwp=" + r.DiagFallWIp.ToString("G4",
                        CultureInfo.InvariantCulture)
                    + " woth=" + r.DiagFallWOth
                    + " fwl=" + r.DiagFallWl.ToString("G3",
                        CultureInfo.InvariantCulture)
                    + " fwp2=" + r.DiagFallWIp2.ToString("G4",
                        CultureInfo.InvariantCulture)
                    + " woth2=" + r.DiagFallWOth2
                    + " krow=" + r.DiagFallKrow;
                r.DiagMxVsw = 0.0;
                r.DiagMxIl = double.NaN;
                r.DiagMxMt = 0;
                r.DiagMxBlk = 0.0;
                r.DiagMxPh = 0.0;
                r.DiagFallVsw = 0.0;
                r.DiagFallIl = double.NaN;
                r.DiagFallMt = 0;
                r.TripFrac = r.CycH > 0.0
                    ? r.TripH / r.CycH : 0.0;
                r.TripH = 0.0;
                r.CycH = 0.0;
            }
            // Runtime trace witnesses (foldback diagnosis) —
            // parity with CommitSwReg/CommitCtrlReg; the boost
            // path published none, so SIMTRACE fscale= read stale
            // on a boost-only bench. (2027-01-08: boost now
            // keeps TripH/CycH witness bookkeeping above, so
            // RegTripFrac publishes like the buck's.)
            RegFreqScale = r.FreqScale;
            RegDuty = r.Duty;
            RegIswPeak = r.IswPeak;
            RegVfb = vfb;
            bool swNextB = alive && !r.CycTrip && r.Phase < duty;
            if (swNextB && !r.SwOn)
                r.BlankT = 200e-9;   // cover the turn-on spike
            r.SwOn = swNextB;
        }

        /// <summary>Round-75: the isolated AC-DC flyback module
        /// stamp (class 9; pins L/N/OUT/OGND ride In/Gnd/Out/Adj).
        /// Below ~60 V instantaneous line the module has not
        /// started and only leakage speaks; above it the output
        /// Norton (soft-start ramped) holds the rail across the
        /// barrier and the input draws a constant-power
        /// conductance L->N from the previous commit's output
        /// estimate — an SMPS input draws roughly constant
        /// power over the line cycle (crest-factor shaping of
        /// the pulse current is not modeled). The output stamp
        /// rests during the zero crossings, where the user's
        /// output cap carries the rail, as in hardware.</summary>
        private void StampFlyReg(double[,] a, double[] b, ElReg r, double h)
        {
            SchematicComponent c = r.Comp;
            if (c == null) return;
            double vac = Volts(r.In) - Volts(r.Gnd);
            double vog = Volts(r.Adj);
            double voPrev = Volts(r.Out);
            double aVac = Math.Abs(vac);
            // Round-82.2: a line zero-crossing rests only the PRIMARY
            // draw — the output Norton keeps regulating through it. A
            // real flyback holds its rail across the crossing; the old
            // whole-part off gate collapsed RG-Q's uncapped output to
            // 0 V at every crossing and the 20x5 ms fixture samples
            // exactly on one (t = 100 ms = 5.0 line cycles exactly).
            // Only the thermal trip kills the secondary.
            if (r.Tripped)
            {
                r.StampG = 0.0; r.StampHist = 0.0; r.StampGin = 1e-6;
                StampG(a, r.In, r.Gnd, 1e-6);
                return;
            }
            double softF = 1.0;
            if (c.RegSoftMs > 0.0)
            {
                softF = r.SoftT / (c.RegSoftMs * 1e-3);
                if (softF > 1.0) softF = 1.0;
                if (softF < 0.0) softF = 0.0;
            }
            double g = 1.0 / Math.Max(c.RegRoutOhm, 1e-3);
            double vtgt = vog + c.RegVoutV * softF;
            double iHist = g * vtgt;
            double ilim = c.RegIlimitA > 0.0 ? c.RegIlimitA : 1.0;
            double injPrev = iHist - g * voPrev;
            if (injPrev > ilim) iHist = ilim + g * voPrev;
            r.StampG = g;
            r.StampHist = iHist;
            r.StampGin = 0.0;
            StampG(a, r.Out, r.Adj, g);
            AddRhs(b, r.Out, iHist - g * vog);
            AddRhs(b, r.Adj, -(iHist - g * vog));  // round-82: return-side
            // withdrawal (see StampIsoReg) — RG-Q's secondary needs the
            // Norton referenced to OGND through the regulated window.
            double pOut = c.RegVoutV * Math.Max(r.IoutLast, 0.0);
            double eta = 0.80;
            double pIn = pOut / eta + c.RegIqA * aVac;
            // Round-76: capacitor-input crest shaping — the
            // draw concentrates near the line peaks (tracked
            // peak, normalized so cycle-average power stands).
            double u = r.VacPeak > 1.0 ? aVac / r.VacPeak : 1.0;
            double shape = (0.35 + 1.3 * u * u * u * u) / 0.84;
            double gin = pIn * shape / Math.Max(vac * vac, 1.0);
            if (gin > 0.05) gin = 0.05;
            if (aVac < 60.0) gin = 1e-6;   // round-82.2: the draw rests
            r.StampGin = gin;
            StampG(a, r.In, r.Gnd, gin);
            _ = h;
        }

        /// <summary>Round-75: flyback readbacks — output
        /// current from the Norton, input current as the
        /// constant-power draw at the instantaneous line
        /// voltage, losses as the η gap, the soft-start timer
        /// advance once line peaks appear, the sustained
        /// over-voltage burn (|VAC| past abs-max, the 10 ms
        /// law) and the thermal latch.</summary>
        private void CommitFlyReg(ElReg r, SchematicComponent c,
            double h, double vin, double vout, double gndV)
        {
            double vac = vin - gndV;
            double aVac = Math.Abs(vac);
            // Round-76: line-peak tracker (instant attack,
            // ~2 s decay) feeding the crest shaping.
            if (aVac > r.VacPeak) r.VacPeak = aVac;
            else r.VacPeak -= (r.VacPeak - aVac)
                * Math.Min(1.0, h * 0.5);
            double iout = r.StampHist - r.StampG * vout;
            r.IoutLast = iout;
            double eta = 0.80;
            double pOut = c.RegVoutV * Math.Max(iout, 0.0);
            double pIn = pOut / eta + c.RegIqA * aVac;
            r.IinLast = aVac > 1.0 ? pIn / aVac : 0.0;
            r.IadjLast = 0.0;
            r.PLast = Math.Max(0.0, pIn - pOut);
            if (aVac > 60.0 && !r.Tripped && !c.Burned)
                r.SoftT += h;
            bool overVac = c.RegVdmaxV > 0.0 && aVac > c.RegVdmaxV;
            if (overVac)
            {
                r.State += h;
                if (r.State > 0.010)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                    r.State = 10.0;
                }
            }
            else if (r.State <= 10.0)
            {
                r.State = Math.Max(0.0, r.State - h * 0.5);
            }
            double tj = c.ThermalTempC;
            if (!r.Tripped && tj >= c.RegTshutdownC)
                r.Tripped = true;
            else if (r.Tripped)
            {
                double tstart = c.RegTstartC > 0.0
                    ? c.RegTstartC : c.RegTshutdownC - 20.0;
                if (tj <= tstart) r.Tripped = false;
            }
        }

        /// <summary>Round-76: the flyback controller stamp
        /// (class 10, UC3843-class). The GATE pin is DRIVEN: a
        /// stiff Norton to the return holding ~10.5 V in the on
        /// state and 0 V off (the user's MOSFET gate is the only
        /// load). Below the UVLO the gate stays pulled down and
        /// the part draws its ~0.5 mA startup current; running,
        /// RegIqA. The energy transfer itself lives in the
        /// user's transformer + MOSFET + diode wiring.</summary>
        private void StampCtrlReg(double[,] a, double[] b, ElReg r, double h)
        {
            SchematicComponent c = r.Comp;
            if (c == null) return;
            double vin = Volts(r.In);
            double vgnd = Volts(r.Gnd);
            double vinG = vin - vgnd;
            double uvloC = c.RegVuvloV > 0.0 ? c.RegVuvloV : 8.5;
            bool on = r.UvloOn && !r.Tripped && !c.Burned
                && r.HiccupT <= 0.0;
            double gdrv = 2.0;
            r.StampG = gdrv;
            r.StampGin = 0.0;
            StampG(a, r.Out, r.Gnd, gdrv);
            if (on && r.SwOn)
            {
                r.StampHist = gdrv * 10.5;
                AddRhs(b, r.Out, gdrv * 10.5);
            }
            else
            {
                r.StampHist = 0.0;
            }
            double iq = on ? c.RegIqA : 0.5e-3;
            if (r.Tripped) iq = c.RegIqA * 0.2;
            if (r.HiccupT > 0.0) iq = 80e-6;
            if (iq > 0.0 && r.Gnd != r.In)
            {
                double gq = iq / Math.Max(Math.Abs(vinG), 0.5);
                StampG(a, r.In, r.Gnd, gq);
            }
            if (r.Adj != r.Gnd && r.Adj != r.Out)
                StampG(a, r.Adj, r.Gnd, 1e-8);
            // R82.9: the silicon's COMP pin — the error-amp output
            // node the opto pulls DOWN on isolated boards. The part
            // holds it up with an internal ~10 kOhm pull toward a
            // soft-start-ramped rail, so duty ramps physically with
            // the soft-start and the TL431+opto loop closes AROUND
            // comp (FB stays the raw sense, grounded there).
            if (r.CompPin >= 0 && RowOf(r.CompPin) >= 0)
            {
                double softF = 1.0;
                if (c.RegSoftMs > 0.0)
                {
                    softF = r.SoftT / (c.RegSoftMs * 1e-3);
                    if (softF > 1.0) softF = 1.0;
                    if (softF < 0.0) softF = 0.0;
                }
                double vCompOO = on ? 4.5 * softF : 0.0;
                StampG(a, r.CompPin, r.Gnd, 1e-4);
                AddRhs(b, r.CompPin, 1e-4 * vCompOO);
            }
            _ = h;
        }

        /// <summary>Round-76: commit the flyback controller —
        /// voltage-mode PI on FB (2.5 V ref, duty clamped at
        /// 0.48 like the silicon's max-duty clamp) against the
        /// raw FB pin; the CS sense truncates the cycle when
        /// the peak threshold (RegIlimitA volts, 0.9 typ)
        /// crosses, with the buck's frequency-foldback shape
        /// behind it. Soft-start ramps the reference.</summary>
        private void CommitCtrlReg(ElReg r, SchematicComponent c,
            double h, double vin, double vgate, double gndV)
        {
            double vinG = vin - gndV;
            double vfb = Volts(r.Adj);
            double uvloC = c.RegVuvloV > 0.0 ? c.RegVuvloV : 8.5;
            // R82.9: COMP mode — the opto closes the loop around the
            // physical COMP node; the FB-based fault law is then
            // meaningless (FB rides grounded on isolated boards).
            bool compMode = r.CompPin >= 0 && RowOf(r.CompPin) >= 0;
            if (vinG >= uvloC) r.UvloOn = true;
            else if (vinG < uvloC - c.RegUvloHysV) r.UvloOn = false;
            bool faultNow = RegFaultCondition(r, c);
            // Round-78: hiccup restart — persistent foldback
            // pinned at the frequency floor arms the fault
            // timer; the off interval resets the soft-start so
            // the restart climbs the ramp again (TPS543x:
            // reference grounded, FET off, restart under
            // slow-start; hiccup time 16 ms typ).
            if (r.HiccupT > 0.0)
            {
                r.HiccupT -= h;
                if (r.HiccupT < 0.0) r.HiccupT = 0.0;
            }
            if (c.RegHiccupOffMs > 0.0 && faultNow
                && r.UvloOn && !r.Tripped)
            {
                r.FaultT += h;
                if (r.FaultT > 0.010 && r.HiccupT <= 0.0)
                {
                    r.HiccupT = c.RegHiccupOffMs * 1e-3;
                    r.FaultT = 0.0;
                    r.SoftT = 0.0;
                    r.SwInit = false;
                }
            }
            else
            {
                r.FaultT = Math.Max(0.0, r.FaultT - h * 0.5);
            }
            bool alive = r.UvloOn && !r.Tripped && !c.Burned
                && r.HiccupT <= 0.0;
            double softF = 1.0;
            if (c.RegSoftMs > 0.0)
            {
                if (alive) r.SoftT += h;
                else r.SoftT = 0.0;
                softF = r.SoftT / (c.RegSoftMs * 1e-3);
                if (softF > 1.0) softF = 1.0;
                if (softF < 0.0) softF = 0.0;
            }
            double duty;
            if (compMode)
            {
                // R82.9: duty follows the physical COMP node (the
                // silicon's PWM comparator: 0.8 V -> 0 %, ~4.2 V ->
                // the 48 % max-duty clamp); the TL431+opto loop
                // closes around comp, so the PI stays idle — the
                // loop gain lives in the opto/TL431 physics.
                double vcomp = Volts(r.CompPin) - gndV;
                duty = (vcomp - 0.8) / 3.4;
                if (duty < 0.0) duty = 0.0;
                if (duty > 0.48) duty = 0.48;
                r.Integ = duty;
            }
            else
            {
                double err = c.RegVfbV * softF - vfb;
                if (!r.SwInit)
                {
                    r.Integ = 0.2 * softF;
                    r.SwInit = true;
                }
                if (alive)
                {
                    double ki = 1600.0 / Math.Max(vinG, 10.0);
                    r.Integ += ki * err * h;
                    if (r.Integ < 0.0) r.Integ = 0.0;
                    if (r.Integ > 0.48) r.Integ = 0.48;
                }
                duty = r.Integ + 0.05 * err;
                if (duty < 0.0) duty = 0.0;
                if (duty > 0.48) duty = 0.48;
            }
            r.Duty = duty;
            if (r.BlankT > 0.0)
            {
                r.BlankT -= h;
                if (r.BlankT < 0.0) r.BlankT = 0.0;
            }
            double vcs = 0.0;
            if (r.Cs >= 0 && RowOf(r.Cs) >= 0)
                vcs = Volts(r.Cs) - gndV;
            double csLim = c.RegIlimitA > 0.0 ? c.RegIlimitA : 0.9;
            double csSense = c.RegCsSenseOhm;
            r.IswLast = csSense > 0.0 && !double.IsNaN(csSense)
                ? vcs / csSense : 0.0;
            // R82.10 (owner fix 1): leading-edge blanking — at turn-on
            // the xfmr leakage companion injects G11*VBUS in one
            // substep (owner: 6.8 A -> vcs 3.2 V at h=195 ns) and the
            // bare latch killed every cycle at substep 1 (effective
            // duty 1-3 substeps, Vout 0 forever). The real UC3843
            // blanks the CS leading edge; the peak limiter itself is
            // untouched after the blank.
            if (vcs > csLim && r.BlankT <= 0.0) r.CycTrip = true;
            double fsw0 = c.RegFswHz > 0.0 ? c.RegFswHz : 65000.0;
            double fsEff = r.FreqScale;
            if (fsEff < 0.05) fsEff = 0.05;
            if (fsEff > 1.0) fsEff = 1.0;
            if (r.CycTrip)
            {
                // R82.10 (owner fix 2): the sevV floor tracks the FB
                // reference (0.2x) instead of a bare 50 mV — at
                // startup vfb~0 pinned sevV at 50 and the fold stuck
                // on the 0.07 floor (4.55 kHz = 1.83 W = a 4.68 V
                // equilibrium right at the knee). With the floor at
                // half a volt sevV caps at 5 (16 kHz, ~6.5 W) and the
                // recovery spiral is certain; a REAL hard short still
                // folds deep through sevP = vcs/csLim.
                // Local RG-S fix: in COMP mode the FB pin is grounded
                // on isolated boards, so vfb~0 pins sevV at its 5x
                // ceiling on EVERY CS trip and the foldback collapses
                // FreqScale to 0.24 permanently (the loop then runs
                // 4.5 kHz, saturates the core and overshoots 25-33 V).
                // The opto/TL431 loop already owns the voltage error
                // there — judge severity by the CS overdrive alone.
                double sevV = compMode
                    ? 1.0
                    : c.RegVfbV / Math.Max(vfb, 0.2 * c.RegVfbV);
                double sevP = vcs / csLim;
                double sev = sevV > sevP ? sevV : sevP;
                double target = 1.0 / (1.0 + 0.8 * (sev - 1.0));
                if (target < 0.07) target = 0.07;
                double pull = h * fsw0 * fsEff * 2.0;
                if (pull > 1.0) pull = 1.0;
                r.FreqScale += (target - r.FreqScale) * pull;
            }
            else
            {
                double rec = h * fsw0 * fsEff * 0.5;
                if (rec > 1.0) rec = 1.0;
                if (r.FreqScale < 1.0)
                    r.FreqScale += (1.0 - r.FreqScale) * rec;
                if (r.FreqScale > 1.0) r.FreqScale = 1.0;
            }
            // The GATE Norton is the controller's output.  Read the
            // current delivered to the external MOSFET gate instead of
            // reporting a permanent zero, and close the power balance:
            // input power minus power delivered to that gate is the
            // controller's own dissipation (including gate-drive loss).
            double vgateG = vgate - gndV;
            double gateCurrent = r.StampHist - r.StampG * vgateG;
            double iq = alive ? c.RegIqA : 0.5e-3;
            r.IoutLast = gateCurrent;
            r.IinLast = iq + Math.Max(gateCurrent, 0.0);
            r.IadjLast = 0.0;
            double pIn = Math.Max(vinG, 0.0) * r.IinLast;
            double pGateOut = vgateG * gateCurrent;
            r.PLast = Math.Max(0.0, pIn - pGateOut);
            bool overVin = c.RegVdmaxV > 0.0 && vinG > c.RegVdmaxV;
            if (overVin)
            {
                r.State += h;
                if (r.State > 0.010)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                    r.State = 10.0;
                }
            }
            else if (r.State <= 10.0)
            {
                r.State = Math.Max(0.0, r.State - h * 0.5);
            }
            double tj = c.ThermalTempC;
            if (!r.Tripped && tj >= c.RegTshutdownC)
                r.Tripped = true;
            else if (r.Tripped)
            {
                double tstart = c.RegTstartC > 0.0
                    ? c.RegTstartC : c.RegTshutdownC - 20.0;
                if (tj <= tstart) r.Tripped = false;
            }
            double fEff = fsw0 * fsEff;
            r.Phase += h * fEff;
            if (r.Phase >= 1.0)
            {
                r.Phase -= Math.Floor(r.Phase);
                r.CycTrip = false;
            }
            // Runtime trace witnesses (foldback diagnosis).
            RegFreqScale = r.FreqScale;
            RegTripFrac = r.TripFrac;
            RegDuty = r.Duty;
            RegIswPeak = r.IswPeak;
            bool swNext = alive && !r.CycTrip && r.Phase < duty;
            if (swNext && !r.SwOn)
                r.BlankT = 300e-9;   // R82.11 (owner bug 2): the class-10
                                     // controller never re-armed the CS
                                     // blanking — the leakage spike
                                     // tripped every cycle at substep 1
                                     // (same law as CommitSwReg).
            r.SwOn = swNext;
            _ = vgate;
        }

        /// <summary>Round-77: the optocoupler stamp — LED
        /// input as an exponential diode companion (Is 1e-13,
        /// n=2, the PC817-class junction), output transistor
        /// as a controlled sink C->E with the saturation knee
        /// at 0.3 V: above the knee a soft current source
        /// (1e-4 S around the previous point), below it the
        /// ohmic line through (0.3 V, IcolDes). IcolDes =
        /// CTR * Iled(previous commit).</summary>
        private void StampOpto(double[,] a, double[] b, ElOpto r, double h)
        {
            SchematicComponent c = r.Comp;
            if (c == null) return;
            if (c.Burned)
            {
                r.StampGled = 0.0; r.StampHistLed = 0.0;
                r.StampGo = 0.0; r.StampHistO = 0.0;
                StampG(a, r.A, r.K, 1e-9);
                StampG(a, r.C, r.E, 1e-9);
                return;
            }
            double vd = Volts(r.A) - Volts(r.K);
            r.StampVd = vd;
            double nv = 2.0 * 0.02585;
            // The same conditioned companion the diode law uses
            // (StampDiode): exponent cap ln(1e6/Is) keeps the
            // clamp current and conductance in a conditioned class
            // instead of stranding the exponent at a fixed 2.5 V.
            double xcap = Math.Log(1e6 / 1e-13);   // ≈ 43.7
            double vcap = xcap * nv;               // ≈ 2.26 V
            if (vd > -6.0)
            {
                // The LED exponential needs the same pnjlim walk as
                // StampDiode: without it a single overshoot above the
                // knee stamps a multi-S / multi-A companion whose fixed
                // point is nv away from the old iterate; the march then
                // crawls down by exactly nv per pass (RG-S delta 0.05165
                // = 2*Vt on U3.k, 14 passes exhausted every substep).
                double vlim = PnjLimit(r.VdLin, vd, nv, 1e-13);
                double vlin = vlim > vcap ? vcap : vlim;
                r.VdLin = vlin;
                double e = Math.Exp(vlin / nv);
                double iled = 1e-13 * (e - 1.0);
                double gled = 1e-13 * e / nv + 1e-9;
                double v0eq = vlin - iled / gled;
                r.StampGled = gled;
                r.StampHistLed = gled * v0eq;
                StampG(a, r.A, r.K, gled);
                AddRhs(b, r.K, -gled * v0eq);
                AddRhs(b, r.A, gled * v0eq);  // round-82: A-side injection —
                // a one-sided Norton leaves the LED row reading gled*(vA-vK)=0
                // whenever the K side is anchored elsewhere, so the LED
                // never sees its own branch and the loop starves.
            }
            else
            {
                // Round-79 audit: the PC817's reverse abs-max is
                // 6 V (rev. of the LED). Past it the diode breaks
                // down — piecewise-linear clamp with the engine's
                // default 5 Ω dynamic, same law as StampDiode's bv
                // region. Sustained >50 mA still burns in the
                // commit (the 50 mA LED law applies either way).
                const double bv = 6.0, rdyn = 5.0;
                double iled = -1e-13 + (vd + bv) / rdyn;
                double gled = 1.0 / rdyn;
                r.StampGled = gled;
                r.StampHistLed = gled * (vd - iled / gled);
                StampG(a, r.A, r.K, gled);
                AddRhs(b, r.K, -gled * (vd - iled / gled));
                AddRhs(b, r.A, gled * (vd - iled / gled));  // round-82
            }
            double vcePrev = Volts(r.C) - Volts(r.E);
            double ctr = c.OptoCtr > 0.0 ? c.OptoCtr : 1.0;
            // R82.11.9 (local): the collector's CTR source used the
            // commit-time IledLast, a one-substep lag frozen across
            // all march passes. On the isolated loop that lag is a
            // ~0.93/pass contraction (RG-S: delta 2e-5 V on U2.k
            // after 14 passes -> every substep discarded, 181k
            // retries in 4 ms). Evaluate the LED branch at THIS
            // pass's linearization point so the opto coupling is
            // consistent inside Newton.
            double iledNow = r.StampGled * vd - r.StampHistLed;
            double icolDes = ctr * Math.Max(iledNow, 0.0);
            if (_rgNocolOn) icolDes = 0.0;  // EXPERIMENT (cached per Step, 2027-01-20)
            double gk, v0eqO;
            if (icolDes <= 1e-9)
            {
                gk = 1e-7; v0eqO = 0.0;
            }
            else if (vcePrev >= 0.3)
            {
                // Local RG-S fix: the active-region sink is the CTR
                // current source itself — a pure sink icolDes with
                // (near-)zero output slope, continuous with the
                // ohmic line at the 0.3 V knee (gk*0.3 = icolDes
                // below). The old anchor `v0eqO = vcePrev -
                // icolDes/gk` with gk = 1e-4 made the collector a
                // 1e-4 S virtual short to the PREVIOUS iterate: on
                // the COMP node (its only other conductance is the
                // controller's 1e-4 S soft-start pull-up) the march
                // contracted EXACTLY 1/2 per pass (0.5^14 = 6e-5 —
                // 12+ passes to reach 1e-5, so every substep
                // exhausted its budget while the opto was active),
                // and the 1e-4 S slope also loaded the pull-up by
                // half (COMP sat at ~0.6 V, duty 0, output
                // collapsed). A phototransistor's output impedance
                // is ≫ 100 kΩ: gk = 1e-9, the sink is the RHS.
                gk = 1e-9;
                v0eqO = -icolDes / gk;
            }
            else
            {
                gk = icolDes / 0.3;
                if (gk < 1e-6) gk = 1e-6;
                v0eqO = 0.0;
            }
            r.StampGo = gk;
            r.StampHistO = gk * v0eqO;
            StampG(a, r.C, r.E, gk);
            AddRhs(b, r.E, -gk * v0eqO);
            AddRhs(b, r.C, gk * v0eqO);   // round-82: C-side withdrawal —
            // the sink Norton must pull current OUT of the collector,
            // not inject it at the emitter only (RG-T held Vce = rail).
            _ = h;
        }

        /// <summary>Round-77: optocoupler readbacks — LED
        /// current from its companion, collector current from
        /// the sink Norton, and the LED abs-max burn (50 mA,
        /// sustained 10 ms, the usual law).</summary>
        /// <summary>R83: commit the relay family — the coil current
        /// from the committed solve drives the armature through the
        /// real hysteresis (ON at pull-in, stays ON while above
        /// drop-out — the hold memory), and each transition opens the
        /// contact-bounce window (the chatter alternates the contacts
        /// every 0.4 ms inside it, then they settle). The contact
        /// elements carry the state into the next stamp.</summary>
        private void CommitRelay(double h)
        {
            for (int i = 0; i < _rls.Count; i++)
            {
                ElRelay r = _rls[i];
                if (r.Comp == null) continue;
                if (r.Comp.Burned)
                {
                    // the burned coil is dead; the contacts relax
                    r.On = false;
                    r.BounceT = 0.0;
                    if (r.NoEl != null) r.NoEl.RelayClosed = false;
                    if (r.NcEl != null) r.NcEl.RelayClosed = true;
                    r.ICoilLast = 0.0;
                    continue;
                }
                double iCoil = 0.0;
                if (r.Rcoil != null && r.Rcoil.Ohm > 0.0)
                    iCoil = (Volts(r.Rcoil.A) - Volts(r.Rcoil.B))
                        / r.Rcoil.Ohm;
                r.ICoilLast = iCoil;
                double mag = Math.Abs(iCoil);
                double iPull = r.Comp.RelayPullInA > 0.0
                    ? r.Comp.RelayPullInA : 0.053;
                double iDrop = r.Comp.RelayDropOutA > 0.0
                    ? r.Comp.RelayDropOutA : 0.007;
                if (!(r.Comp.RelayDropOutA > 0.0)) iDrop = iPull * 0.13;
                bool wasOn = r.On;
                if (!r.On && mag >= iPull)
                {
                    r.On = true;
                    r.BounceT = r.Comp.RelayBounceS > 0.0
                        ? r.Comp.RelayBounceS : 0.005;
                }
                else if (r.On && mag <= iDrop)
                {
                    r.On = false;
                    r.BounceT = r.Comp.RelayBounceS > 0.0
                        ? r.Comp.RelayBounceS : 0.005;
                }
                // the bounce chatter: inside the window the contacts
                // alternate every 0.4 ms (real relay swing 1-10 ms);
                // after it they sit at the armature state.
                bool settled = r.On;
                if (r.BounceT > 0.0)
                {
                    r.BounceT -= h;
                    double window = r.Comp.RelayBounceS > 0.0
                        ? r.Comp.RelayBounceS : 0.005;
                    double elapsed = window - r.BounceT;
                    if (r.BounceT > 0.0
                        && ((long)(elapsed / 4e-4) & 1) == 1L)
                        settled = !r.On;
                }
                if (r.NoEl != null) r.NoEl.RelayClosed = settled;
                if (r.NcEl != null) r.NcEl.RelayClosed = !settled;
            }
        }

        private void CommitOpto(double h)
        {
            for (int i = 0; i < _optos.Count; i++)
            {
                ElOpto r = _optos[i];
                SchematicComponent c = r.Comp;
                if (c == null) continue;
                double vled = Volts(r.A) - Volts(r.K);
                double vce = Volts(r.C) - Volts(r.E);
                r.IledLast = r.StampGled * vled - r.StampHistLed;
                r.IcolLast = r.StampGo * vce - r.StampHistO;
                if (Math.Abs(r.IledLast) > 0.05 && !c.Burned)
                {
                    r.State += h;
                    if (r.State > 0.010)
                    {
                        c.Burned = true;
                        _pendingBurned.Add(c.Id);
                        r.State = 10.0;
                    }
                }
                else if (r.State <= 10.0)
                {
                    r.State = Math.Max(0.0, r.State - h * 0.5);
                }
            }
        }

        /// <summary>Round-71: the shutdown/dead stamp — the pass
        /// is open; only Iq leakage and the reverse diode
        /// remain so the board still loads the input honestly.</summary>
        private void StampRegOff(double[,] a, double[] b, ElReg r,
            SchematicComponent c, double vin, double voutPrev, double gndV)
        {
            r.StampAffine = false;
            r.StampG = 0.0; r.StampHist = 0.0; r.StampGin = 1e-6;
            StampG(a, r.In, r.Out, 1e-6);
            if (c.RegIqA > 0.0)
            {
                double vinG = vin - gndV;
                double gq = c.RegIqA * 0.1 / Math.Max(Math.Abs(vinG), 0.5);
                // Class 1: same law as the live path — no ground
                // pin, the quiescent path joins OUT (round-81).
                if (c.RegTopologyClass == 1)
                    StampG(a, r.In, r.Out, gq);
                else if (r.Gnd != r.In)
                    StampG(a, r.In, r.Gnd, gq);
            }
            double back = voutPrev - vin;
            if (back > 0.7)
            {
                // Round-82: the reverse rail is a real body diode, not
                // a soft Norton — the StampDiode exp companion
                // (DiodeIs=1e-12, N=1.0) anchors Out at vin+vd(Iload)
                // instead of slamming the node to vin (the 5 S Norton
                // overpowered a 24-ohm load and RG-H2 read -11.90 V).
                // Readbacks stay zero: the pass is off, the diode
                // current is not the regulator's.
                double xcapB = Math.Log(1e6 / 1e-12);
                if (xcapB < 40.0) xcapB = 40.0;
                if (xcapB > 90.0) xcapB = 90.0;
                double vlinB = back < xcapB * 0.02585
                    ? back : xcapB * 0.02585;
                double iOpB = 1e-12 * (Math.Exp(vlinB / 0.02585) - 1.0);
                double gB = iOpB / 0.02585 + 1e-9;
                double vdOpB = vlinB - iOpB / gB;
                StampG(a, r.In, r.Out, gB);
                AddRhs(b, r.Out, gB * vdOpB);
                AddRhs(b, r.In, -gB * vdOpB);
            }
        }

        /// <summary>Runtime trace witnesses for EVERY regulator
        /// class (2027-01-05 example-sweep expansion): classes
        /// 2/3/10 also publish fresh inside their commits; this
        /// dispatch-level publish (previous commit's values)
        /// covers linear/inverting/shunt/iso/flyback benches so
        /// SIMTRACE never reads stale witness fields there.</summary>
        private void PublishRegWitness(ElReg r)
        {
            RegFreqScale = r.FreqScale;
            RegTripFrac = r.TripFrac;
            RegDuty = r.Duty;
            RegIswPeak = r.IswPeak;
            RegVfb = Volts(r.Adj);
        }

        /// <summary>Round-71: commit the regulator state from
        /// the SOLVED voltages — terminal currents (the
        /// readbacks the thermal law and DeviceDebug judge),
        /// the headroom memory (Iadj/thermal companions join
        /// the thermal advance), the over-differential burn
        /// trip, and the thermal-shutdown latch transitions
        /// (trip at RegTshutdownC, release at RegTstartC — the
        /// hysteresis is the part's thermal memory).</summary>
        private void CommitReg(double h)
        {
            for (int i = 0; i < _regs.Count; i++)
            {
                ElReg r = _regs[i];
                SchematicComponent c = r.Comp;
                if (c == null) continue;
                double vin = Volts(r.In);
                double vout = Volts(r.Out);
                double gndV = Volts(r.Gnd);
                if (r.StampAffine)
                    r.StampHist = r.StampConst + r.StampInCoeff * vin
                        + r.StampAdjCoeff * Volts(r.Adj)
                        + r.StampGndCoeff * gndV;
                if (c.Burned || c.FailedShort)
                {
                    r.IinLast = 0.0; r.IoutLast = 0.0;
                    r.IadjLast = 0.0; r.PLast = 0.0;
                    r.SwOn = false; r.IswLast = 0.0; r.IswAvg = 0.0;
                    continue;
                }
                PublishRegWitness(r);
                // Round-72: switching parts commit through the
                // PWM control law, not the linear readbacks.
                if (c.RegTopologyClass == 2)
                {
                    CommitSwReg(r, c, h, vin, vout, gndV);
                    continue;
                }
                // Round-74: boost (3), inverting pump (4), shunt
                // reference (7) and isolated DC-DC (8) commit
                // through their own readback laws.
                if (c.RegTopologyClass == 3)
                {
                    CommitBoostReg(r, c, h, vin, vout, gndV);
                    continue;
                }
                if (c.RegTopologyClass == 4)
                {
                    CommitInvReg(r, c, h, vin, vout, gndV);
                    continue;
                }
                if (c.RegTopologyClass == 7)
                {
                    CommitShuntReg(r, c, h, vin, vout, gndV);
                    continue;
                }
                if (c.RegTopologyClass == 8)
                {
                    CommitIsoReg(r, c, h, vin, vout, gndV);
                    continue;
                }
                if (c.RegTopologyClass == 9)
                {
                    CommitFlyReg(r, c, h, vin, vout, gndV);
                    continue;
                }
                if (c.RegTopologyClass == 10)
                {
                    CommitCtrlReg(r, c, h, vin, vout, gndV);
                    continue;
                }
                // Round-74: negative linear readbacks mirror the
                // positive law (currents stored as positive
                // magnitudes, the stamp's iload convention).
                if (c.RegNegative)
                {
                    double ioutS = r.StampHist - r.StampG * vout;
                    double ioutM = -ioutS;
                    double iinM = ioutM + c.RegIqA;
                    if (c.RegTopologyClass == 1)
                        iinM += c.RegIadjA;
                    if (ioutM < 0.0) iinM = ioutM;
                    r.IoutLast = ioutM;
                    r.IinLast = iinM;
                    r.IadjLast = c.RegTopologyClass == 1 ? c.RegIadjA : 0.0;
                    double pPassN = Math.Max(0.0, vout - vin)
                        * Math.Max(0.0, ioutM);
                    double pQN = Math.Max(0.0, gndV - vin) * c.RegIqA;
                    r.PLast = pPassN + pQN;
                    double vdM = vout - vin;
                    bool overDN = c.RegVdmaxV > 0.0 && vdM > c.RegVdmaxV;
                    if (overDN)
                    {
                        r.State += h;
                        if (r.State > 0.010)
                        {
                            c.Burned = true;
                            _pendingBurned.Add(c.Id);
                            r.State = 10.0;
                        }
                    }
                    else if (r.State <= 10.0)
                    {
                        r.State = Math.Max(0.0, r.State - h * 0.5);
                    }
                    double tjN = c.ThermalTempC;
                    if (!r.Tripped && tjN >= c.RegTshutdownC)
                        r.Tripped = true;
                    else if (r.Tripped)
                    {
                        double tstartN = c.RegTstartC > 0.0
                            ? c.RegTstartC : c.RegTshutdownC - 20.0;
                        if (tjN <= tstartN) r.Tripped = false;
                    }
                    continue;
                }
                // Output current out of OUT: the Norton pair
                // says the part PUSHES g*(vtgt - vout); evaluate
                // from the committed stamp against the solved Vout.
                double iout = r.StampHist - r.StampG * vout;
                // The input pass current follows the output plus
                // the paths that return through the ground pin.
                double iin = iout + c.RegIqA;
                if (c.RegTopologyClass == 1)
                    iin += c.RegIadjA;
                if (iin < 0.0 && iout < 0.0) iin = iout;
                r.IoutLast = iout;
                r.IinLast = iin;
                r.IadjLast = c.RegTopologyClass == 1 ? c.RegIadjA : 0.0;
                // Pass dissipation: (Vin - Vout) * Iout when the
                // pass is forward; the ground-pin Iq burns
                // Vin * Iq.
                double pPass = Math.Max(0.0, vin - vout) * Math.Max(iout, 0.0);
                double pQ = Math.Max(0.0, vin - gndV) * c.RegIqA;
                r.PLast = pPass + pQ;
                // ---- over-differential puncture (burn) -------
                double vd = vin - vout;
                bool overD = c.RegVdmaxV > 0.0 && vd > c.RegVdmaxV;
                bool overVin = c.RegVinAbsMaxV > 0.0
                    && (vin - gndV) > c.RegVinAbsMaxV;
                if (overD || overVin)
                {
                    r.State += h;
                    if (r.State > 0.010)
                    {
                        c.Burned = true;
                        _pendingBurned.Add(c.Id);
                        r.State = 10.0;
                    }
                }
                else if (r.State <= 10.0)
                {
                    r.State = Math.Max(0.0, r.State - h * 0.5);
                }
                // ---- thermal shutdown latch -------------------
                double tj = c.ThermalTempC;
                if (!r.Tripped && tj >= c.RegTshutdownC)
                    r.Tripped = true;
                else if (r.Tripped)
                {
                    double tstart = c.RegTstartC > 0.0
                        ? c.RegTstartC : c.RegTshutdownC - 20.0;
                    if (tj <= tstart) r.Tripped = false;
                }
            }
        }

        /// <summary>Round-74: the ICL7660 inverting charge-pump
        /// stamp (class 4) — no PWM state: the pump is modeled
        /// at its datasheet average, an ideal −(VIN−GND) source
        /// behind the typ 55 ohm output resistance (switch and
        /// capacitor losses lumped), current-capped at the
        /// limit. Below ~1 V of supply the pump does not run.
        /// The ~5 kHz ripple is not modeled — the average is
        /// the honest readback.</summary>
        private void StampInvReg(double[,] a, double[] b, ElReg r, double h)
        {
            SchematicComponent c = r.Comp;
            if (c == null) return;
            double vin = Volts(r.In);
            double vgnd = Volts(r.Gnd);
            double voPrev = Volts(r.Out);
            double vinG = vin - vgnd;
            if (vinG < 1.0 || r.Tripped)
            {
                r.StampG = 0.0; r.StampHist = 0.0; r.StampGin = 1e-6;
                StampG(a, r.In, r.Gnd, 1e-6);
                return;
            }
            double g = 1.0 / Math.Max(c.RegRoutOhm, 0.1);
            double vtgt = vgnd - vinG;
            double iHist = g * vtgt;
            double ilim = c.RegIlimitA > 0.0 ? c.RegIlimitA : 0.15;
            double injPrev = iHist - g * voPrev;
            if (injPrev < -ilim) iHist = -ilim + g * voPrev;
            r.StampG = g;
            r.StampHist = iHist;
            r.StampGin = 0.0;
            StampG(a, r.Out, r.Gnd, g);
            AddRhs(b, r.Out, iHist - g * vgnd);
            if (c.RegIqA > 0.0 && r.Gnd != r.In)
            {
                double gq = c.RegIqA / Math.Max(Math.Abs(vinG), 0.5);
                StampG(a, r.In, r.Gnd, gq);
            }
            _ = h;
        }

        /// <summary>Round-74: inverting-pump readbacks — the
        /// sunk output current (stored positive), the input
        /// current by charge conservation (IIN ≈ |IOUT| + IQ),
        /// losses as the in−out power gap, and the 10 ms
        /// abs-max burn law (ICL7660 supply abs max 10.5 V).</summary>
        private void CommitInvReg(ElReg r, SchematicComponent c,
            double h, double vin, double vout, double gndV)
        {
            double vinG = vin - gndV;
            double iout = r.StampHist - r.StampG * vout;
            double ioutM = -iout;
            r.IoutLast = ioutM;
            r.IinLast = Math.Max(0.0, ioutM) + c.RegIqA;
            r.IadjLast = 0.0;
            double pIn = Math.Max(vinG, 0.0) * r.IinLast;
            double pOut = Math.Max(0.0, gndV - vout)
                * Math.Max(0.0, ioutM);
            r.PLast = Math.Max(0.0, pIn - pOut);
            bool overVin = c.RegVdmaxV > 0.0 && vinG > c.RegVdmaxV;
            if (overVin)
            {
                r.State += h;
                if (r.State > 0.010)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                    r.State = 10.0;
                }
            }
            else if (r.State <= 10.0)
            {
                r.State = Math.Max(0.0, r.State - h * 0.5);
            }
        }

        /// <summary>Round-74: the TL431 shunt-reference stamp
        /// (class 7; the K/REF/A pins ride the In/Adj/Out slots).
        /// The cathode sinks Ik held by the REF error from the
        /// previous solve — Ik = clamp(Iknee + Kp*(Vref−VREF))
        /// realized as a Norton branch K->A whose slope is the
        /// dynamic impedance (RegRoutOhm, ~0.25 ohm typ). Below
        /// ~2 V cathode-anode the device is starved and only
        /// leakage speaks; the reference pin draws its ~4 uA.</summary>
        private void StampShuntReg(double[,] a, double[] b, ElReg r, double h)
        {
            SchematicComponent c = r.Comp;
            if (c == null) return;
            double vkaPrev = Volts(r.In) - Volts(r.Out);
            double vrefPrev = Volts(r.Adj) - Volts(r.Out);
            double iMin = c.RegIminLoadA > 0.0 ? c.RegIminLoadA : 0.4e-3;
            double ikMax = c.RegIlimitA > 0.0 ? c.RegIlimitA : 0.10;
            const double gmRef = 0.5;   // A/V REF error transconductance
            const double vKnee0 = 1.5, vKnee1 = 2.5;
            // Local RG-S fix: the TL431 is a shunt sink whose REF
            // error sets the CURRENT it tries to sink, but a real
            // cathode cannot pull below its ~2 V minimum operating
            // voltage: it saturates there and sinks only what the
            // external circuit can deliver. Model the compliance as a
            // continuous knee S(Vka) (0 at 1.5 V, 1 at 2.5 V) and stamp
            // the Newton linearization of
            //   I_K = clamp(iMin + gm*(Vref-Vref0), 0, ikMax) * S(Vka)
            // as a REF-controlled VCCS K->A plus a cathode conductance
            // gka = dI/dVka. The old anchored 4 S Norton held K at the
            // previous iterate (fixed-point contraction 1-gLed/gK ≈
            // 0.99994/pass on RG-S); a bare VCCS with no compliance
            // drove K to -80 V whenever the LED+Rled branch could not
            // supply the demanded current and chattered on/off at 2 V
            // (step 1/2 blowup). With the smooth knee, K clamps near
            // 2 V during overdrive and releases continuously as the
            // divider falls back through Vref.
            double s0, ds;
            if (vkaPrev <= vKnee0) { s0 = 0.0; ds = 0.0; }
            else if (vkaPrev >= vKnee1) { s0 = 1.0; ds = 0.0; }
            else
            {
                s0 = (vkaPrev - vKnee0) / (vKnee1 - vKnee0);
                ds = 1.0 / (vKnee1 - vKnee0);
            }
            double iT, gmv;
            double iRaw = iMin + gmRef * (vrefPrev - c.RegVrefV);
            if (iRaw <= 0.0) { iT = 0.0; gmv = 0.0; }
            else if (iRaw >= ikMax) { iT = ikMax; gmv = 0.0; }
            else { iT = iRaw; gmv = gmRef * s0; }
            double gka = iT * ds;
            double i0 = iT * s0;
            double iConst = i0 - gmv * vrefPrev - gka * vkaPrev;
            r.StampG = gka;
            r.StampHist = iConst;
            r.StampGin = 0.0;
            StampG(a, r.In, r.Out, gka + 1e-9);
            if (_stampMatrix && gmv != 0.0)
            {
                int rK = RowOf(r.In);
                int rA = RowOf(r.Out);
                int rRef = RowOf(r.Adj);
                if (rK >= 0)
                {
                    if (rRef >= 0) a[rK, rRef] += gmv;
                    if (rA >= 0) a[rK, rA] -= gmv;
                }
                if (rA >= 0)
                {
                    if (rRef >= 0) a[rA, rRef] -= gmv;
                    a[rA, rA] += gmv;
                }
            }
            AddRhs(b, r.In, -iConst);
            AddRhs(b, r.Out, iConst);
            StampG(a, r.Adj, r.Out, 2e-6);
            _ = h;
        }

        /// <summary>Round-74: shunt readbacks — cathode current
        /// from the committed Norton at the solved Vk, the REF
        /// bias, dissipation Vk*Ik, and the abs-max burn (TL431
        /// cathode-anode 37 V, the same 10 ms law).</summary>
        private void CommitShuntReg(ElReg r, SchematicComponent c,
            double h, double vkAbs, double vaAbs, double gndV)
        {
            double vk = vkAbs - vaAbs;
            double vref = Volts(r.Adj) - vaAbs;
            double iMin = c.RegIminLoadA > 0.0 ? c.RegIminLoadA : 0.4e-3;
            double ikMax = c.RegIlimitA > 0.0 ? c.RegIlimitA : 0.10;
            double ikTarget = iMin + 0.5 * (vref - c.RegVrefV);
            if (ikTarget < 0.0) ikTarget = 0.0;
            else if (ikTarget > ikMax) ikTarget = ikMax;
            double comp = 0.0;
            if (vk > 1.5) comp = vk >= 2.5 ? 1.0 : (vk - 1.5);
            double ik = ikTarget * comp;
            r.IoutLast = ik;
            r.IinLast = ik;
            r.IadjLast = 4e-6;
            r.PLast = Math.Max(vk, 0.0) * ik;
            bool overVk = c.RegVdmaxV > 0.0 && vk > c.RegVdmaxV;
            if (overVk)
            {
                r.State += h;
                if (r.State > 0.010)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                    r.State = 10.0;
                }
            }
            else if (r.State <= 10.0)
            {
                r.State = Math.Max(0.0, r.State - h * 0.5);
            }
            _ = gndV;
        }

        /// <summary>Round-74: the isolated DC-DC stamp (class 8,
        /// B0505S; pins In/Gnd/Out/Adj ride in/gnd/out/ognd). The
        /// output Norton references the part's OWN output return
        /// (the Adj slot) — no galvanic stamp crosses the
        /// barrier; the input side draws only Iq from the matrix
        /// and the η-scaled pass current in the commit. Below
        /// the UVLO the output is off (the module sits at COM).</summary>
        private void StampIsoReg(double[,] a, double[] b, ElReg r, double h)
        {
            SchematicComponent c = r.Comp;
            if (c == null) return;
            double vin = Volts(r.In);
            double vgnd = Volts(r.Gnd);
            double vog = Volts(r.Adj);
            double voPrev = Volts(r.Out);
            double vinG = vin - vgnd;
            double uvloI = c.RegVuvloV > 0.0 ? c.RegVuvloV : 4.0;
            if (vinG < uvloI)
            {
                r.StampG = 0.0; r.StampHist = 0.0; r.StampGin = 1e-6;
                StampG(a, r.In, r.Gnd, 1e-6);
                return;
            }
            double g = 1.0 / Math.Max(c.RegRoutOhm, 1e-3);
            double vtgt = vog + c.RegVoutV;
            double iHist = g * vtgt;
            double ilim = c.RegIlimitA > 0.0 ? c.RegIlimitA : 0.25;
            double injPrev = iHist - g * voPrev;
            if (injPrev > ilim) iHist = ilim + g * voPrev;
            r.StampG = g;
            r.StampHist = iHist;
            r.StampGin = 0.0;
            StampG(a, r.Out, r.Adj, g);
            AddRhs(b, r.Out, iHist - g * vog);
            AddRhs(b, r.Adj, -(iHist - g * vog));  // round-82: return-side
            // withdrawal — the isolated output Norton references the
            // part's OWN output return; injecting at Out only ties the
            // secondary to the primary's datum (RG-O CM drift).
            if (c.RegIqA > 0.0 && r.Gnd != r.In)
            {
                double gq = c.RegIqA / Math.Max(Math.Abs(vinG), 0.5);
                StampG(a, r.In, r.Gnd, gq);
            }
            _ = h;
        }

        /// <summary>Round-74: isolated readbacks — output
        /// current from the Norton, input current through the
        /// η=0.8 conversion (B0505S typ) plus quiescent, losses
        /// as the in−out gap, and the sustained over-voltage
        /// burn (the 10 ms law).</summary>
        private void CommitIsoReg(ElReg r, SchematicComponent c,
            double h, double vin, double vout, double gndV)
        {
            double vinG = vin - gndV;
            double iout = r.StampHist - r.StampG * vout;
            r.IoutLast = iout;
            double eta = 0.80;
            double iin = c.RegIqA;
            if (vinG > 0.5)
                iin += Math.Max(iout, 0.0) * c.RegVoutV / (vinG * eta);
            r.IinLast = iin;
            r.IadjLast = 0.0;
            r.PLast = Math.Max(0.0,
                Math.Max(vinG, 0.0) * iin
                - c.RegVoutV * Math.Max(iout, 0.0));
            bool overVin = c.RegVdmaxV > 0.0 && vinG > c.RegVdmaxV;
            if (overVin)
            {
                r.State += h;
                if (r.State > 0.010)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                    r.State = 10.0;
                }
            }
            else if (r.State <= 10.0)
            {
                r.State = Math.Max(0.0, r.State - h * 0.5);
            }
        }

        /// <summary>Round-71: the junction thermal march for
        /// linear regulators — P = (Vin-Vout)*Iout + Vin*Iq into
        /// the package RθJA toward ambient at the part's tau;
        /// sustained past the shutdown trip the latch cycles
        /// (CommitReg owns the latch), and past the trip ceiling
        /// the junction burns open (default ceiling 175 °C:
        /// thermal shutdown protects to ~150, beyond is death).</summary>
        private void AdvanceRegThermals(double h)
        {
            if (_sheet == null || _regs.Count == 0) return;
            for (int i = 0; i < _regs.Count; i++)
            {
                ElReg r = _regs[i];
                SchematicComponent c = r.Comp;
                if (c == null || c.Burned) continue;
                double tauR = c.RegTauS > 0.0 ? c.RegTauS : 8.0;
                double stR = h / tauR;
                if (stR > 1.0) stR = 1.0;
                if (stR <= 0.0) continue;
                double rthR = c.RegRthJA > 0.0 ? c.RegRthJA : 50.0;
                double target = AmbientTemperatureC + r.PLast * rthR;
                double burnCeiling = c.RegMaxTempC > 0.0
                    ? c.RegMaxTempC : c.RegTshutdownC + 25.0;
                double capT = c.RegTshutdownC + 60.0;
                if (capT < burnCeiling) capT = burnCeiling;
                if (target > capT) target = capT;
                c.ThermalTempC += (target - c.ThermalTempC) * stR;
                if (c.ThermalTempC >= burnCeiling)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                }
            }
        }


        private void AdvanceThermal(double h)
        {
            if (_sheet == null) return;
            // Round-30: the switch contact state machine — the
            // DESIRED state is the user's (canvas press/release),
            // the CLOSED state is the engine's (it chatters), and
            // they meet when the bounce window settles. Every edge
            // also feeds the weld (over-rated break current) and
            // the arc (loaded / voltage-heavy break residue).
            for (int ci = 0; ci < _switchComps.Count; ci++)
            {
                SchematicComponent sc = _switchComps[ci];
                // The arc residue decays with τ = 50 ms whether or
                // not anything else happens this step.
                if (sc.SwitchArcFactor > 1.0)
                    sc.SwitchArcFactor = 1.0 + (sc.SwitchArcFactor - 1.0)
                        * Math.Exp(-h / 0.05);
                // Round-15 build fix: ONE bounce window per
                // component per step, declared before either path
                // uses it — the multi-throw transfer below ran
                // ahead of the old declaration (CS0841).
                double bounceWindow = sc.SwitchBounceMs > 0.0
                    ? sc.SwitchBounceMs * 1e-3 : 0.0;
                // Multi-throw path (round-30e): the HANDLE follows
                // the request; each throw's CONTACT chatters toward
                // its slot request with the same random window —
                // break-before-make emerges because the opening slot
                // flips open first and both settle independently.
                if (sc.SwitchPositions > 1)
                {
                    int npos = sc.SwitchPositions;
                    int want = sc.SwitchPositionDesired;
                    if (want < 0 || want >= npos)
                        want = sc.SwitchPositionDesired = 0;
                    // Slot requests: throw A = position 0, throw B =
                    // the LAST position (1 of 2 for SPDT, 2 of 3 for
                    // ON-OFF-ON); the middle of a 3-position is OFF.
                    bool slot0Want = want == 0;
                    bool slot1Want = npos == 2
                        ? want == 1 : want == npos - 1;
                    // A welded throw ignores its request (fused
                    // shut); the other throw still follows the
                    // handle — the classic welded contactor.
                    bool weld0 = sc.SwitchWelded
                        && sc.SwitchWeldedSlot == 0;
                    bool weld1 = sc.SwitchWelded
                        && sc.SwitchWeldedSlot == 1;
                    if (weld0) { slot0Want = true; sc.SwitchClosed = true; }
                    if (weld1) { slot1Want = true; sc.SwitchClosedB = true; }
                    if (sc.SwitchBounceEndS >= 0.0)
                    {
                        if (TimeSeconds >= sc.SwitchBounceEndS)
                        {
                            if (!weld0) sc.SwitchClosed = slot0Want;
                            if (!weld1) sc.SwitchClosedB = slot1Want;
                            sc.SwitchBounceEndS = -1.0;
                            sc.SwitchNextFlipS = -1.0;
                        }
                        else if (TimeSeconds >= sc.SwitchNextFlipS)
                        {
                            if (!weld0)
                                sc.SwitchClosed = !sc.SwitchClosed;
                            if (!weld1)
                                sc.SwitchClosedB = !sc.SwitchClosedB;
                            sc.SwitchChatterCount++;
                            double hopT = 0.05
                                + Math.Abs(NextGaussian()) * 0.10;
                            if (hopT > 0.50) hopT = 0.50;
                            double winT = sc.SwitchBounceMs > 0.0
                                ? sc.SwitchBounceMs * 1e-3 : 0.0;
                            sc.SwitchNextFlipS = TimeSeconds
                                + hopT * winT;
                        }
                        sc.SwitchPosition = want;
                        continue;
                    }
                    bool need0 = !weld0
                        && sc.SwitchClosed != slot0Want;
                    bool need1 = !weld1
                        && sc.SwitchClosedB != slot1Want;
                    sc.SwitchPosition = want;   // the handle moved
                    if (!need0 && !need1) continue;
                    // Each THROWING slot (closing → open) reads its
                    // own element for the break current: weld on the
                    // over-rated break, arc on the loaded one.
                    for (int slot = 0; slot < 2; slot++)
                    {
                        bool was = slot == 0
                            ? sc.SwitchClosed : sc.SwitchClosedB;
                        bool nowW = slot == 0 ? slot0Want : slot1Want;
                        bool weld = slot == 0 ? weld0 : weld1;
                        if (weld || !was || nowW) continue;
                        ElR contactEl = null;
                        for (int ri = 0; ri < _rs.Count; ri++)
                        {
                            if (_rs[ri].Comp == sc
                                && _rs[ri].SwitchSlot == slot)
                            {
                                contactEl = _rs[ri];
                                break;
                            }
                        }
                        if (contactEl == null) continue;
                        double cr2 = Math.Max(
                            sc.SwitchContactROhm, 1e-6);
                        double vBrk = Volts(contactEl.A)
                            - Volts(contactEl.B);
                        double iBrk = vBrk / cr2;
                        sc.SwitchInterruptedCurrent = Math.Abs(iBrk);
                        if (!sc.SwitchWelded
                            && Math.Abs(iBrk)
                                > sc.SwitchRatedCurrentA)
                        {
                            sc.SwitchWelded = true;
                            sc.SwitchWeldedSlot = slot;
                            if (slot == 0) sc.SwitchClosed = true;
                            else sc.SwitchClosedB = true;
                            weld0 = sc.SwitchWeldedSlot == 0;
                            weld1 = sc.SwitchWeldedSlot == 1;
                        }
                        else if (Math.Abs(iBrk)
                                > 0.10 * sc.SwitchRatedCurrentA
                            || Math.Abs(vBrk)
                                > sc.SwitchRatedVoltageV)
                        {
                            double stress2 = Math.Max(
                                Math.Abs(iBrk) / Math.Max(
                                    sc.SwitchRatedCurrentA, 1e-6),
                                Math.Abs(vBrk) / Math.Max(
                                    sc.SwitchRatedVoltageV, 1e-6));
                            sc.SwitchArcFactor = 1.0 + stress2;
                        }
                    }
                    // The transfer window (unless a weld ate it).
                    need0 = !weld0
                        && sc.SwitchClosed != slot0Want;
                    need1 = !weld1
                        && sc.SwitchClosedB != slot1Want;
                    if ((need0 || need1) && bounceWindow > 0.0)
                    {
                        sc.SwitchBounceEndS = TimeSeconds
                            + bounceWindow;
                        double hop0t = 0.05
                            + Math.Abs(NextGaussian()) * 0.10;
                        if (hop0t > 0.50) hop0t = 0.50;
                        sc.SwitchNextFlipS = TimeSeconds
                            + hop0t * bounceWindow;
                    }
                    else if (need0 || need1)
                    {
                        if (!weld0) sc.SwitchClosed = slot0Want;
                        if (!weld1) sc.SwitchClosedB = slot1Want;
                    }
                    continue;
                }
                if (sc.SwitchWelded)
                {
                    // Fused shut: no request opens it until Repair
                    // clears the flag — the welded-contactor failure.
                    sc.SwitchClosed = true;
                    sc.SwitchBounceEndS = -1.0;
                    sc.SwitchNextFlipS = -1.0;
                    continue;
                }
                if (sc.SwitchBounceEndS >= 0.0)
                {
                    if (TimeSeconds >= sc.SwitchBounceEndS)
                    {
                        // Window over: the contact settles on the
                        // request (a press released mid-bounce
                        // lands open again).
                        sc.SwitchClosed = sc.SwitchDesired;
                        sc.SwitchBounceEndS = -1.0;
                        sc.SwitchNextFlipS = -1.0;
                    }
                    else if (TimeSeconds >= sc.SwitchNextFlipS)
                    {
                        // A chatter flip — random direction, random
                        // spacing (5 %..50 % of the window per hop,
                        // gaussian-scaled): completely at random.
                        sc.SwitchClosed = !sc.SwitchClosed;
                        sc.SwitchChatterCount++;
                        double hop = 0.05
                            + Math.Abs(NextGaussian()) * 0.10;
                        if (hop > 0.50) hop = 0.50;
                        sc.SwitchNextFlipS = TimeSeconds
                            + hop * bounceWindow;
                    }
                    continue;
                }
                if (sc.SwitchClosed == sc.SwitchDesired) continue;
                // The edge: read the contact's own current and the
                // voltage across the gap from the last solve.
                ElR contact = null;
                for (int ri = 0; ri < _rs.Count; ri++)
                {
                    if (_rs[ri].Comp == sc) { contact = _rs[ri]; break; }
                }
                double iNow = 0.0, vNow = 0.0;
                if (contact != null)
                {
                    double cr = Math.Max(sc.SwitchContactROhm, 1e-6);
                    iNow = (Volts(contact.A) - Volts(contact.B)) / cr;
                    vNow = Volts(contact.A) - Volts(contact.B);
                }
                if (sc.SwitchClosed && !sc.SwitchDesired)
                {
                    // A BREAK: over-rated current welds the contacts
                    // shut (they fuse at the moment of separation).
                    sc.SwitchInterruptedCurrent = Math.Abs(iNow);
                    if (Math.Abs(iNow) > sc.SwitchRatedCurrentA)
                    {
                        sc.SwitchWelded = true;
                        sc.SwitchClosed = true;
                        continue;
                    }
                    // A loaded or voltage-heavy break leaves an
                    // arcing residue across the opening gap.
                    if (Math.Abs(iNow) > 0.10 * sc.SwitchRatedCurrentA
                        || Math.Abs(vNow) > sc.SwitchRatedVoltageV)
                    {
                        double stress = Math.Max(
                            Math.Abs(iNow)
                                / Math.Max(sc.SwitchRatedCurrentA, 1e-6),
                            Math.Abs(vNow)
                                / Math.Max(sc.SwitchRatedVoltageV, 1e-6));
                        sc.SwitchArcFactor = 1.0 + stress;
                    }
                }
                // The make/break itself, then the chatter window.
                sc.SwitchClosed = sc.SwitchDesired;
                if (bounceWindow > 0.0)
                {
                    sc.SwitchBounceEndS = TimeSeconds + bounceWindow;
                    double hop0 = 0.05
                        + Math.Abs(NextGaussian()) * 0.10;
                    if (hop0 > 0.50) hop0 = 0.50;
                    sc.SwitchNextFlipS = TimeSeconds
                        + hop0 * bounceWindow;
                }
            }
            // Round-47: the series-L IPrev refresh is BE STATE and
            // stays per sub-step — now reading the shared RCached
            // quantum (the same r the stamp uses; the old fresh
            // rho(T) here disagreed with the stamp's cache).
            // Everything thermal — fresh rho per sub-edge, the peak
            // dictionary (a per-sub-step closure: the gc0 storm in
            // his log), and the sheet's wire thermal ODE — runs on
            // the 1 ms batch with a Step-end flush (DetectBurns
            // law).
            for (int w = 0; w < _wires.Count; w++)
            {
                WireEdge edge = _wires[w];
                if (EdgeBroken(edge)) continue;
                for (int s = 0; s < edge.Subs.Count; s++)
                {
                    WireSub sub = edge.Subs[s];
                    double r = sub.RCached;
                    if (r <= 0) r = 1e-12;
                    double lwP = sub.LwH;
                    double lOverHp = lwP > 0.0 ? lwP / h : 0.0;
                    double vWire = Volts(sub.A) - Volts(sub.B);
                    // Evaluate the same BE companions as Stamp: the
                    // series branch carries its previous current, and
                    // the shunt C carries C/h*(v-v_previous).  Keep
                    // both the series state and the total terminal
                    // current for readback and thermal stress.
                    double iSeries = (vWire + lOverHp * sub.IPrev)
                        / (r + lOverHp);
                    double iCap = 0.0;
                    if (sub.CwF > 0.0 && h > 0.0)
                    {
                        double dPrevW = PrevVolts(sub.A) - PrevVolts(sub.B);
                        iCap = sub.CwF / h * (vWire - dPrevW);
                    }
                    sub.IPrev = iSeries;
                    sub.ITotalLast = iSeries + iCap;
                }
            }
            _wirePendingH += h;
            if (_wirePendingH >= 1e-3)
            {
                RunWireThermals();
                _wirePendingH = 0.0;
            }
        }

        /// <summary>Round-47: the wire thermal batch — fresh rho(T)
        /// per sub-edge (quantum-gated), the peak dictionary, and
        /// the sheet's thermal ODE + melt detection. Runs at most
        /// once per ms of sim time, flushed at every Step end.</summary>
        // Round-63: one wire's hottest sub-segment current at the
        // CURRENT solve -- factored out of RunWireThermals so the
        // cycle-skip span can harvest the same peaks (one law,
        // two readers; behaviour identical).
        private double WirePeakNow(WireEdge edge)
        {
            double peak = 0.0;
            for (int s = 0; s < edge.Subs.Count; s++)
            {
                WireSub sub = edge.Subs[s];
                // Use the committed RLC terminal current, not V/R:
                // at high frequency the series-L and shunt-C terms
                // are precisely what changes the conductor stress.
                if (Math.Abs(sub.ITotalLast) > peak)
                    peak = Math.Abs(sub.ITotalLast);
            }
            return peak;
        }

        private void RunWireThermals()
        {
            if (_sheet == null || _wires.Count == 0) return;
            _wirePeakScratch.Clear();
            for (int w = 0; w < _wires.Count; w++)
            {
                WireEdge edge = _wires[w];
                if (EdgeBroken(edge)) continue;
                _wirePeakScratch[edge.WireId] = WirePeakNow(edge);
            }
            if (_wireThermFn == null)
                _wireThermFn = delegate (SchematicWire sw)
                {
                    double c;
                    return _wirePeakScratch.TryGetValue(sw.Id, out c)
                        ? c : 0.0;
                };
            List<string> melted = _sheet.AdvanceWireThermals(
                _wirePendingH, AmbientTemperatureC,
                AmbientHumidityPercent, _wireThermFn, _sheetWires);
            for (int i = 0; i < melted.Count; i++)
                _pendingBroken.Add(melted[i]);
        }

        private bool EdgeBroken(WireEdge edge)
        {
            if (_sheet == null) return false;
            // Round-34: the live sheet-wire reference — O(1) per
            // sub-step (the per-sub-step FindWire(id) string scan
            // over the whole sheet was the sim's dominant cost:
            // ~0.13x real-time on the owner's bench). Same field,
            // same object, same semantics — a mid-run melt flips
            // SheetWire.Broken exactly as FindWire would see it.
            return edge.SheetWire == null || edge.SheetWire.Broken;
        }

        // ------------------------------------------------------ readouts

        /// <summary>Voltage at a vertex, addressed by pin name
        /// ("R1.2") or cell key ("x,y"). Missing = NaN.</summary>
        public double NodeVoltageV(string name)
        {
            if (string.IsNullOrEmpty(name)) return double.NaN;
            int vi;
            if (_vertexByPin.TryGetValue(name, out vi)) return Volts(vi);
            if (_vertexByKey.TryGetValue(name, out vi)) return Volts(vi);
            return double.NaN;
        }

        /// <summary>Current through the wire's first sub-segment (the
        /// end attached to the start endpoint); 0 for a broken wire.</summary>
        public double WireCurrentA(string wireId)
        {
            WireEdge edge = FindWire(wireId);
            if (edge == null || EdgeBroken(edge) || edge.Subs.Count == 0)
                return 0.0;
            WireSub sub = edge.Subs[0];
            // The committed value includes both the series-L history
            // and the shunt-C companion used by the actual stamp.
            return sub.ITotalLast;
        }

        /// <summary>Total series resistance of the wire at its current
        /// temperature and the document humidity.</summary>
        public double WireResistanceOhm(string wireId)
        {
            WireEdge edge = FindWire(wireId);
            if (edge == null) return double.NaN;
            double total = 0;
            double temp = WireTemperatureC(edge);
            for (int s = 0; s < edge.Subs.Count; s++)
            {
                total += PowerLabWirePhysics.ResistanceOhm(
                    edge.Subs[s].LengthMm, edge.DiameterMils, temp,
                    AmbientHumidityPercent);
            }
            return total;
        }

        public double WireStress(string wireId)
        {
            if (_sheet == null) return double.NaN;
            SchematicWire w = FindSheetWire(wireId);
            return w == null ? double.NaN : w.ThermalStress;
        }

        /// <summary>The wire's conductor temperature right now
        /// (round-17 live instrumentation).</summary>
        public double WireTemperatureC(string wireId)
        {
            if (_sheet == null) return double.NaN;
            SchematicWire w = FindSheetWire(wireId);
            if (w == null) return double.NaN;
            WireEdge edge = FindWire(wireId);
            if (edge == null) return double.NaN;
            return WireTemperatureC(edge);
        }

        /// <summary>Round-31: one component's full junction state —
        /// pin voltages, the parameters StampDiode actually used,
        /// every ElD's last stamp (with node ids AND their pin
        /// names, so an aliasing bug is visible), the committed
        /// Norton pair and the march outcome. The failing-fixture
        /// microscope: one string tells which layer lies.</summary>
        public string DiodeDebug(string componentId)
        {
            var sb = new System.Text.StringBuilder();
            if (_sheet == null) return "no sheet";
            SchematicComponent c = FindSheetComponent(componentId);
            if (c == null) return "no component " + componentId;
            double va, vb;
            sb.Append("pins=");
            if (TryComponentPins(componentId, out va, out vb))
            {
                sb.Append(va.ToString("G6", CultureInfo.InvariantCulture));
                sb.Append("/");
                sb.Append(vb.ToString("G6", CultureInfo.InvariantCulture));
            }
            else sb.Append("NaN");
            sb.Append(" burned=").Append(c.Burned);
            sb.Append(" kind=").Append(c.DiodeKind ?? "null");
            sb.Append(" Is=").Append(c.DiodeIs.ToString("G4", CultureInfo.InvariantCulture));
            sb.Append(" n=").Append(c.DiodeN.ToString("G5", CultureInfo.InvariantCulture));
            sb.Append(" Rs=").Append(c.DiodeRsOhm.ToString("G5", CultureInfo.InvariantCulture));
            sb.Append(" bv=").Append(c.DiodeBreakdownV.ToString("G6", CultureInfo.InvariantCulture));
            sb.Append(" leak=").Append(c.DiodeLeakA.ToString("G4", CultureInfo.InvariantCulture));
            sb.Append(" vrrm=").Append(c.DiodeMaxReverseV.ToString("G6", CultureInfo.InvariantCulture));
            sb.Append(" tau=").Append(c.DiodeTauRevS.ToString("G4", CultureInfo.InvariantCulture));
            sb.Append(" T=").Append(c.ThermalTempC.ToString("G5", CultureInfo.InvariantCulture));
            int n = 0;
            for (int i = 0; i < _ds.Count; i++)
            {
                ElD d = _ds[i];
                if (d.Comp != c) continue;
                n++;
                sb.Append(" |ElD").Append(n);
                sb.Append(" A=").Append(d.A).Append("( ")
                  .Append(_vertices[d.A].DisplayName ?? "?").Append(" )");
                sb.Append(" K=").Append(d.K).Append("( ")
                  .Append(_vertices[d.K].DisplayName ?? "?").Append(" )");
                sb.Append(" vd=").Append(d.LastVd.ToString("G6", CultureInfo.InvariantCulture));
                sb.Append(" reg=").Append(d.LastRegion);
                sb.Append(" isat=").Append(d.LastIsat.ToString("G4", CultureInfo.InvariantCulture));
                sb.Append(" nv=").Append(d.LastNv.ToString("G5", CultureInfo.InvariantCulture));
                sb.Append(" bv=").Append(d.LastBv.ToString("G6", CultureInfo.InvariantCulture));
                sb.Append(" gleak=").Append(d.LastGleak.ToString("G4", CultureInfo.InvariantCulture));
                sb.Append(" i=").Append(d.LastI.ToString("G6", CultureInfo.InvariantCulture));
                sb.Append(" g=").Append(d.LastG.ToString("G6", CultureInfo.InvariantCulture));
                sb.Append(" GLast=").Append(d.GLast.ToString("G6", CultureInfo.InvariantCulture));
                sb.Append(" GStamp=").Append(d.GStamp.ToString("G6", CultureInfo.InvariantCulture));
                sb.Append(" Ieq=").Append(d.IeqStamp.ToString("G6", CultureInfo.InvariantCulture));
                sb.Append(" IfLast=").Append(d.IfLast.ToString("G6", CultureInfo.InvariantCulture));
                sb.Append(" Vprev=").Append(d.Vprev.ToString("G6", CultureInfo.InvariantCulture));
            }
            if (n == 0) sb.Append(" |NO-ElD");
            sb.Append(" march=").Append(MarchIters)
              .Append(" d=").Append(MarchDelta.ToString("G4", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        /// <summary>Round-66.2: the new families' committed state —
        /// terminal voltages, the stamp decisions, the Norton pairs
        /// and the burn flag, mirroring DiodeDebug. One string tells
        /// whether the gate net floats, the latch never fired, or
        /// DetectBurns executed the part.</summary>
        /// <summary>Per-regulator stop-of-run verdict data for
        /// the example sweep (2027-01-05): one line per regulator
        /// with the raw regulation quantities. Interpretation
        /// (target bands) lives in the offline log analysis.</summary>
        public string[] RegulationVerdictLines()
        {
            var lines = new List<string>();
            for (int i = 0; i < _regs.Count; i++)
            {
                ElReg r = _regs[i];
                SchematicComponent c = r.Comp;
                if (c == null) continue;
                // 2027-01-18: the class-3 verdict reads the
                // filtered FB sense the loop actually regulates
                // on; the raw Adj pin at the stop instant is a
                // switching-phase trough (0.42 V measured on a
                // bench holding 0.599 V filtered, 01-18 log).
                lines.Add("part=" + c.PartId
                    + " cls=" + c.RegTopologyClass
                    + " vout=" + Volts(r.Out).ToString("G5",
                        CultureInfo.InvariantCulture)
                    + " vfb=" + (c.RegTopologyClass == 3
                        && r.VfbFilt != 0.0
                        ? r.VfbFilt : Volts(r.Adj)).ToString("G5",
                        CultureInfo.InvariantCulture)
                    + " regVfbV=" + c.RegVfbV.ToString("G4",
                        CultureInfo.InvariantCulture)
                    + " regVoutV=" + c.RegVoutV.ToString("G4",
                        CultureInfo.InvariantCulture)
                    + " fscale=" + r.FreqScale.ToString("0.000",
                        CultureInfo.InvariantCulture)
                    + " duty=" + r.Duty.ToString("0.000",
                        CultureInfo.InvariantCulture)
                    + " tripfrac=" + r.TripFrac.ToString("0.0000",
                        CultureInfo.InvariantCulture)
                    + " iswpk=" + r.IswPeak.ToString("0.00",
                        CultureInfo.InvariantCulture)
                    + " tripped=" + (r.Tripped ? 1 : 0)
                    + " burned=" + (c.Burned ? 1 : 0)
                    + (c.RegTopologyClass == 3
                        && !string.IsNullOrEmpty(RegBoostDiag)
                        ? " bdiag=" + RegBoostDiag : ""));
            }
            return lines.ToArray();
        }

        public string DeviceDebug(string componentId)
        {
            var sb = new System.Text.StringBuilder();
            if (_sheet == null) return "no sheet";
            SchematicComponent c = FindSheetComponent(componentId);
            if (c == null) return "no component " + componentId;
            sb.Append("burned=").Append(c.Burned);
            sb.Append(" T=").Append(c.ThermalTempC.ToString("G5",
                CultureInfo.InvariantCulture));
            sb.Append(" Prated=").Append(c.RatedPowerW.ToString("G5",
                CultureInfo.InvariantCulture));
            if (c.IsIgbt)
            {
                int n = 0;
                for (int i = 0; i < _gs.Count; i++)
                {
                    ElG g = _gs[i];
                    if (g.Comp != c) continue;
                    n++;
                    sb.Append(" |ElG C=").Append(g.C).Append("(")
                      .Append(_vertices[g.C].DisplayName ?? "?").Append(")")
                      .Append(" G=").Append(g.G).Append("(")
                      .Append(_vertices[g.G].DisplayName ?? "?").Append(")")
                      .Append(" E=").Append(g.E).Append("(")
                      .Append(_vertices[g.E].DisplayName ?? "?").Append(")");
                    sb.Append(" VC=").Append(Volts(g.C).ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" VG=").Append(Volts(g.G).ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" VE=").Append(Volts(g.E).ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" VgeLin=").Append(g.VgeLin.ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" VceLin=").Append(g.VceLin.ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" gm=").Append(g.IdGm.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" gds=").Append(g.IdGds.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" ieq=").Append(g.IdIeq.ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" Ic=").Append(g.IcLast.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" Vth=").Append(c.IgVthV.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" Kp=").Append(c.IgKp.ToString("G4", CultureInfo.InvariantCulture));
                }
                if (n == 0) sb.Append(" |NO-ElG");
            }
            if (c.IsOpamp)
            {
                int n = 0;
                for (int i = 0; i < _ops.Count; i++)
                {
                    ElOp op = _ops[i];
                    if (op.Comp != c) continue;
                    n++;
                    sb.Append(" |ElOp ip=").Append(Volts(op.Ip).ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" in=").Append(Volts(op.In).ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" out=").Append(Volts(op.Out).ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" vp=").Append(Volts(op.Vp).ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" vn=").Append(Volts(op.Vn).ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" state=").Append(op.State.ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" powered=").Append(op.Powered);
                    sb.Append(" g=").Append(op.StampG.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" hist=").Append(op.StampHist.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" aol=").Append(c.OpGainAol.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" gbw=").Append(c.OpGbxHz.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" sr=").Append(c.OpSlewVUs.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" h=").Append(LastStepH.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" sub=").Append(LastStepSubsteps);
                    sb.Append(" t=").Append(TimeSeconds.ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" It=").Append(op.ItLast.ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" P=").Append(op.PLast.ToString("G5", CultureInfo.InvariantCulture));
                }
                if (n == 0) sb.Append(" |NO-ElOp");
            }
            if (c.IsSwitch)
            {
                int n = 0;
                for (int i = 0; i < _rs.Count; i++)
                {
                    ElR er = _rs[i];
                    if (er.Comp != c) continue;
                    n++;
                    sb.Append(" |ElRsw slot=").Append(er.SwitchSlot);
                    sb.Append(" A=").Append(er.A).Append("(")
                      .Append(_vertices[er.A].DisplayName ?? "?").Append(")");
                    sb.Append(" B=").Append(er.B).Append("(")
                      .Append(_vertices[er.B].DisplayName ?? "?").Append(")");
                    sb.Append(" rowA=").Append(RowOf(er.A));
                    sb.Append(" rowB=").Append(RowOf(er.B));
                    sb.Append(" VA=").Append(Volts(er.A).ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" VB=").Append(Volts(er.B).ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" Ohm=").Append(er.Ohm.ToString("G4", CultureInfo.InvariantCulture));
                }
                if (n == 0) sb.Append(" |NO-ElRsw");
                sb.Append(" closed=").Append(c.SwitchClosed);
                sb.Append(" closedB=").Append(c.SwitchClosedB);
                sb.Append(" desired=").Append(c.SwitchDesired);
                sb.Append(" weld=").Append(c.SwitchWelded);
                sb.Append(" weldSlot=").Append(c.SwitchWeldedSlot);
                sb.Append(" pos=").Append(c.SwitchPosition);
                sb.Append(" posWant=").Append(c.SwitchPositionDesired);
                sb.Append(" bounceEnd=").Append(c.SwitchBounceEndS.ToString("G5", CultureInfo.InvariantCulture));
                sb.Append(" contactR=").Append(c.SwitchContactROhm.ToString("G4", CultureInfo.InvariantCulture));
                sb.Append(" arcF=").Append(c.SwitchArcFactor.ToString("G4", CultureInfo.InvariantCulture));
            }
            if (c.IsRelay)
            {
                // R83.4: the relay witnesses — armature state,
                // coil current against its thresholds, contact
                // states (the gates and the KREL bench read the
                // same truth the panel shows).
                for (int i = 0; i < _rls.Count; i++)
                {
                    ElRelay r = _rls[i];
                    if (r.Comp != c) continue;
                    sb.Append(" |relay on=").Append(r.On);
                    sb.Append(" icoil=").Append(r.ICoilLast
                        .ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" pull=").Append(c.RelayPullInA
                        .ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" drop=").Append(c.RelayDropOutA
                        .ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" no=")
                      .Append(r.NoEl != null && r.NoEl.RelayClosed);
                    sb.Append(" nc=")
                      .Append(r.NcEl != null && r.NcEl.RelayClosed);
                    sb.Append(" bounceT=").Append(r.BounceT
                        .ToString("G4", CultureInfo.InvariantCulture));
                    // R83.5: pin-node voltages — vc=12/vno=0 with
                    // no=True indicts the stamp/matrix; vc=0
                    // indicts the SW net; vno=12 with a dead load
                    // indicts the NO net or the load itself.
                    if (r.Lcoil != null)
                        sb.Append(" va1=").Append(Volts(r.Lcoil.A)
                            .ToString("G5", CultureInfo.InvariantCulture));
                    if (r.Rcoil != null)
                        sb.Append(" va2=").Append(Volts(r.Rcoil.B)
                            .ToString("G5", CultureInfo.InvariantCulture));
                    if (r.NoEl != null)
                    {
                        sb.Append(" vc=").Append(Volts(r.NoEl.A)
                            .ToString("G5", CultureInfo.InvariantCulture));
                        sb.Append(" vno=").Append(Volts(r.NoEl.B)
                            .ToString("G5", CultureInfo.InvariantCulture));
                        sb.Append(" ron=").Append(r.NoEl.RelayRonOhm
                            .ToString("G5", CultureInfo.InvariantCulture));
                    }
                    if (r.NcEl != null)
                        sb.Append(" vnc=").Append(Volts(r.NcEl.B)
                            .ToString("G5", CultureInfo.InvariantCulture));
                    // R83.6: label-bus membership of the contact
                    // pins (Net=0 = no bus — bus indices are large).
                    // cbusV ~12 with vc~0 indicts the lead element;
                    // cnet=0 indicts the label group join itself.
                    if (r.NoEl != null)
                    {
                        int cnet = _vertices[r.NoEl.A].Net;
                        sb.Append(" cnet=").Append(cnet);
                        if (cnet >= 0)
                            sb.Append(" cbusV=").Append(Volts(cnet)
                                .ToString("G5", CultureInfo.InvariantCulture));
                        int nnet = _vertices[r.NoEl.B].Net;
                        sb.Append(" nonet=").Append(nnet);
                        if (nnet >= 0)
                            sb.Append(" nobusV=").Append(Volts(nnet)
                                .ToString("G5", CultureInfo.InvariantCulture));
                    }
                }
            }
            // R82.16: the BJT witnesses — the storage-delay gate's
            // false equilibrium (Ic reads 37.55 mA where the honest
            // device law, the faithful replay with the FULL
            // commit/retry ladder AND the charge-readback commit all
            // give 48.445 mA) needs the engine's actual eval/readback
            // state: terminal voltages, the stored evals, the last
            // stamp's linearization, the eq-NPN Norton readback the
            // gate actually reads, the charge histories, and the
            // march/commit counters (damped commits + retries).
            if (c.IsBjt)
            {
                int n = 0;
                for (int i = 0; i < _qs.Count; i++)
                {
                    ElQ q = _qs[i];
                    if (q.Comp != c) continue;
                    n++;
                    double sq = q.Npn ? 1.0 : -1.0;
                    double vbeC = sq * (Volts(q.B) - Volts(q.E));
                    double vbcC = sq * (Volts(q.B) - Volts(q.C));
                    double icRb = q.Nc0 + q.J10 * vbeC + q.J11 * vbcC;
                    double ibRb = q.Nb0 + q.J00 * vbeC + q.J01 * vbcC;
                    sb.Append(" |ElQ B=").Append(Volts(q.B).ToString("G6", CultureInfo.InvariantCulture))
                      .Append(" C=").Append(Volts(q.C).ToString("G6", CultureInfo.InvariantCulture))
                      .Append(" E=").Append(Volts(q.E).ToString("G6", CultureInfo.InvariantCulture))
                      .Append(" vbeC=").Append(vbeC.ToString("G6", CultureInfo.InvariantCulture))
                      .Append(" vbcC=").Append(vbcC.ToString("G6", CultureInfo.InvariantCulture))
                      .Append(" evalVbe=").Append(q.VbeLin.ToString("G6", CultureInfo.InvariantCulture))
                      .Append(" evalVbc=").Append(q.VbcLin.ToString("G6", CultureInfo.InvariantCulture))
                      .Append(" Nb0=").Append(q.Nb0.ToString("G4", CultureInfo.InvariantCulture))
                      .Append(" Nc0=").Append(q.Nc0.ToString("G4", CultureInfo.InvariantCulture))
                      .Append(" J00=").Append(q.J00.ToString("G4", CultureInfo.InvariantCulture))
                      .Append(" J10=").Append(q.J10.ToString("G4", CultureInfo.InvariantCulture))
                      .Append(" icRb=").Append(icRb.ToString("G6", CultureInfo.InvariantCulture))
                      .Append(" ibRb=").Append(ibRb.ToString("G6", CultureInfo.InvariantCulture))
                      .Append(" IcLast=").Append(q.IcLast.ToString("G6", CultureInfo.InvariantCulture))
                      .Append(" QjeP=").Append(q.QjeP.ToString("G4", CultureInfo.InvariantCulture))
                      .Append(" QjcP=").Append(q.QjcP.ToString("G4", CultureInfo.InvariantCulture))
                      .Append(" QfP=").Append(q.QfP.ToString("G4", CultureInfo.InvariantCulture))
                      .Append(" QrP=").Append(q.QrP.ToString("G4", CultureInfo.InvariantCulture));
                }
                sb.Append(" marchN=").Append(MarchIters)
                  .Append(" marchD=").Append(MarchDelta.ToString("G3", CultureInfo.InvariantCulture))
                  .Append(" skipN=").Append(_commitSkipN)
                  .Append(" rTryN=").Append(_retryTotalN);
                if (n == 0) sb.Append(" |NO-ElQ");
            }
            if (c.IsTriac)
            {
                int n = 0;
                for (int i = 0; i < _ts.Count; i++)
                {
                    ElT t = _ts[i];
                    if (t.Comp != c) continue;
                    n++;
                    double vak = Volts(t.A) - Volts(t.K);
                    double vg = Volts(t.G) - Volts(t.K);
                    double igNow, ggNow;
                    TriacGate(c, vg, out igNow, out ggNow);
                    sb.Append(" |ElT A=").Append(t.A).Append("(")
                      .Append(_vertices[t.A].DisplayName ?? "?").Append(")")
                      .Append(" G=").Append(t.G).Append("(")
                      .Append(_vertices[t.G].DisplayName ?? "?").Append(")")
                      .Append(" K=").Append(t.K).Append("(")
                      .Append(_vertices[t.K].DisplayName ?? "?").Append(")");
                    sb.Append(" VA=").Append(Volts(t.A).ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" VG=").Append(Volts(t.G).ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" VK=").Append(Volts(t.K).ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" vak=").Append(vak.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" vg=").Append(vg.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" ig=").Append(igNow.ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" gg=").Append(ggNow.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" On=").Append(t.On)
                      .Append(" StampOn=").Append(t.StampOn)
                      .Append(" Latched=").Append(t.Latched)
                      .Append(" Dir=").Append(t.Dir);
                    sb.Append(" GStamp=").Append(t.GStamp.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" Ieq=").Append(t.IeqStamp.ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" It=").Append(t.ItLast.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" IGT=").Append(c.TriIgtA.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" Ih=").Append(c.TriIhA.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" leak=").Append(c.TriLeakS.ToString("G3", CultureInfo.InvariantCulture));
                }
                if (n == 0) sb.Append(" |NO-ElT");
            }
            if (c.IsDiac)
            {
                int n = 0;
                for (int i = 0; i < _xs.Count; i++)
                {
                    ElX x = _xs[i];
                    if (x.Comp != c) continue;
                    n++;
                    sb.Append(" |ElX V=").Append((Volts(x.A) - Volts(x.K)).ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" On=").Append(x.On)
                      .Append(" StampOn=").Append(x.StampOn)
                      .Append(" Dir=").Append(x.Dir);
                    sb.Append(" It=").Append(x.ItLast.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" VBO=").Append(c.DiacVboV.ToString("G4", CultureInfo.InvariantCulture));
                }
                if (n == 0) sb.Append(" |NO-ElX");
            }
            if (c.IsLamp)
            {
                int n = 0;
                for (int i = 0; i < _lamps.Count; i++)
                {
                    ElLamp l = _lamps[i];
                    if (l.Comp != c) continue;
                    n++;
                    sb.Append(" |ElLamp V=").Append((Volts(l.A) - Volts(l.B)).ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" R=").Append(LampResistance(c).ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" I=").Append(l.ItLast.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" TK=").Append(c.ThermalTempC.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" glow=").Append(c.DiodeLight.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" MeltS=").Append(l.MeltS.ToString("G4", CultureInfo.InvariantCulture));
                }
                if (n == 0) sb.Append(" |NO-ElLamp");
            }
            if (c.IsXfmr)
            {
                int n = 0;
                for (int i = 0; i < _xfs.Count; i++)
                {
                    ElXf x = _xfs[i];
                    if (x.Comp != c) continue;
                    n++;
                    double lmEff = XfLmEff(c, x.Imp);
                    double lm0 = c.XfLmH > 0.0 ? c.XfLmH : lmEff;
                    double satPct = lm0 > 0.0
                        ? 100.0 * (1.0 - lmEff / lm0) : 0.0;
                    sb.Append(" |ElXf n=").Append(c.XfRatioN.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" LmE=").Append(lmEff.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" Im=").Append(x.Imp.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" sat%=").Append(satPct.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" I1=").Append(x.I1Last.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" I2=").Append(x.I2Last.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" Vm=").Append(x.VmLast.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" T=").Append(c.ThermalTempC.ToString("G6", CultureInfo.InvariantCulture));
                }
                if (n == 0) sb.Append(" |NO-ElXf");
            }
            if (c.IsOpto)
            {
                int n = 0;
                for (int i = 0; i < _optos.Count; i++)
                {
                    ElOpto r = _optos[i];
                    if (r.Comp != c) continue;
                    n++;
                    sb.Append(" |ElOpto vled=").Append((Volts(r.A) - Volts(r.K)).ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" if=").Append(r.IledLast.ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" vce=").Append((Volts(r.C) - Volts(r.E)).ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" ic=").Append(r.IcolLast.ToString("G5", CultureInfo.InvariantCulture));
                }
                if (n == 0) sb.Append(" |NO-ElOpto");
            }
            if (c.IsReg)
            {
                int n = 0;
                for (int i = 0; i < _regs.Count; i++)
                {
                    ElReg r = _regs[i];
                    if (r.Comp != c) continue;
                    n++;
                    sb.Append(" |ElReg vin=").Append(Volts(r.In).ToString("G5", CultureInfo.InvariantCulture));
                    string vlab = c.RegTopologyClass == 7 ? " vk="
                        : c.RegTopologyClass == 10 ? " vgate="
                        : (c.RegTopologyClass == 2
                            || c.RegTopologyClass == 3) ? " vsw=" : " vout=";
                    double vdisp = c.RegTopologyClass == 7
                        ? Volts(r.In) - Volts(r.Out) : Volts(r.Out);
                    sb.Append(vlab).Append(vdisp.ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" iout=").Append(r.IoutLast.ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" iin=").Append(r.IinLast.ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" p=").Append(r.PLast.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" gin=").Append(r.StampGin.ToString("G3", CultureInfo.InvariantCulture));
                    if (c.RegTopologyClass == 2
                        || c.RegTopologyClass == 3
                        || c.RegTopologyClass == 10)
                    {
                        sb.Append(" duty=").Append(r.Duty.ToString("G4", CultureInfo.InvariantCulture));
                        sb.Append(" sw=").Append(r.SwOn ? 1 : 0);
                        sb.Append(" isw=").Append(r.IswLast.ToString("G4", CultureInfo.InvariantCulture));
                        sb.Append(" fscale=").Append(r.FreqScale.ToString("G3", CultureInfo.InvariantCulture));
                        // R82.6 probe: is the true-iL ZCD latch wired?
                        // swL=1 means the lazy lookup found the SW-net
                        // coil; swSign is the learned freewheel direction
                        // (0 = not learned yet -> the LsI fallback drives).
                        sb.Append(" swL=").Append(r.SwL != null ? 1 : 0);
                        sb.Append(" swSign=").Append(r.SwLSign);
                        sb.Append(" lsI=").Append(r.LsI.ToString("G3", CultureInfo.InvariantCulture));
                    }
                    sb.Append(" trip=").Append(r.Tripped);
                    sb.Append(" burst=").Append(r.BurstOn ? 1 : 0);
                    sb.Append(" hic=").Append(r.HiccupT.ToString("G3", CultureInfo.InvariantCulture));
                    sb.Append(" over=").Append(r.State.ToString("G3", CultureInfo.InvariantCulture));
                    // R82.7.2: the loop's belief + the engine clock.
                    // vfb/integ/soft discriminate every remaining stall
                    // hypothesis; tsec/fault expose a mid-run FAULT
                    // freeze (Step() no-ops after it — a frozen
                    // ramp-tracking state looks like a 42 ms soft-start).
                    sb.Append(" vfb=").Append(Volts(r.Adj).ToString("G5", CultureInfo.InvariantCulture));
                    sb.Append(" integ=").Append(r.Integ.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" soft=").Append(r.SoftT.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" tsec=").Append(TimeSeconds.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" fault=").Append(Faulted);
                    sb.Append(" fbHi=").Append(r.FbHi.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" fbLo=").Append(r.FbLo.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" errL=").Append(r.ErrLast.ToString("G3", CultureInfo.InvariantCulture));
                    sb.Append(" kiL=").Append(r.KiLast.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" vsms=").Append(c.RegSoftMs.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" vref=").Append(c.RegVfbV.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" fbHiT=").Append(r.FbHiT.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" fbLoT=").Append(r.FbLoT.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" dutyLo=").Append(r.DutyLo.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" burstLo=").Append(r.BurstLo);
                    sb.Append(" edges=").Append(r.EdgesN);
                    sb.Append(" ilMn=").Append(r.IlMn.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" ilMx=").Append(r.IlMx.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" outMn=").Append(r.OutMn.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" outMx=").Append(r.OutMx.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" wildN=").Append(r.WildN);
                    sb.Append(" wildT=").Append(r.WildT.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" wildVfb=").Append(r.WildVfb.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" wildVsw=").Append(r.WildVsw.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" wildIl=").Append(r.WildIl.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" wildGin=").Append(r.WildGin.ToString("G3", CultureInfo.InvariantCulture));
                    sb.Append(" wildDuty=").Append(r.WildDuty.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" wildLs=").Append(r.WildLs);
                    sb.Append(" wildHs=").Append(r.WildHs);
                    sb.Append(" wildMarch=").Append(r.WildMarch);
                    sb.Append(" wildDelta=").Append(r.WildDelta.ToString("G3", CultureInfo.InvariantCulture));
                    sb.Append(" mBadN=").Append(_marchBadN);
                    sb.Append(" mMaxD=").Append(_marchMaxD.ToString("G3", CultureInfo.InvariantCulture));
                    sb.Append(" cSkip=").Append(_commitSkipN);
                    sb.Append(" rTry=").Append(_retryTotalN);
                    // R82.11.1: the non-finite-stamp containment
                    // witnesses — where/row/col/value, the row's
                    // linearization point, the piece h and the row's
                    // stamp structure (up to 10 entries).
                    sb.Append(" matBad=").Append(_matBadN);
                    sb.Append(" solBad=").Append(_solveBadN);
                    if (_solveBadT >= 0.0)
                    {
                        sb.Append(" solBadT=").Append(_solveBadT.ToString(
                            "G4", CultureInfo.InvariantCulture));
                        sb.Append(" solBadH=").Append(_solveBadH.ToString(
                            "G3", CultureInfo.InvariantCulture));
                    }
                    if (_matBadFirstT >= 0.0)
                    {
                        sb.Append(" badFirstT=").Append(
                            _matBadFirstT.ToString("G4",
                                CultureInfo.InvariantCulture));
                        sb.Append(" badFirstH=").Append(
                            _matBadFirstH.ToString("G3",
                                CultureInfo.InvariantCulture));
                        sb.Append(" badFirstRow=").Append(_matBadFirstRow);
                        sb.Append(" badFirstName=")
                          .Append(RowName(_matBadFirstRow));
                        sb.Append(" badFirstDev=")
                          .Append(_matBadFirstDev);
                    }
                    sb.Append(" cmBad=").Append(_commitBadN);
                    sb.Append(" mSing=").Append(_marchSingN);
                    if (_mTopR1 >= 0 && _mTopV1 > 0.0)
                    {
                        // R82.11.7: rows carry their display names —
                        // the cycling nodes are readable directly.
                        sb.Append(" mTop=[r").Append(_mTopR1).Append('(')
                          .Append(RowName(_mTopR1)).Append("):")
                          .Append(_mTopV1.ToString("G3",
                              CultureInfo.InvariantCulture));
                        if (_mTopR2 >= 0 && _mTopV2 > 0.0)
                            sb.Append(" r").Append(_mTopR2).Append('(')
                              .Append(RowName(_mTopR2)).Append("):")
                              .Append(_mTopV2.ToString("G3",
                                  CultureInfo.InvariantCulture));
                        if (_mTopR3 >= 0 && _mTopV3 > 0.0)
                            sb.Append(" r").Append(_mTopR3).Append('(')
                              .Append(RowName(_mTopR3)).Append("):")
                              .Append(_mTopV3.ToString("G3",
                                  CultureInfo.InvariantCulture));
                        sb.Append(']');
                        if (_mTopDev.Length > 0)
                            sb.Append(" mTopDev=").Append(_mTopDev);
                        sb.Append(" mFlip=r").Append(_mTopR1).Append(':')
                          .Append(_mFlipA.ToString("G4",
                              CultureInfo.InvariantCulture))
                          .Append("->")
                          .Append(_mFlipB.ToString("G4",
                              CultureInfo.InvariantCulture));
                    }
                    if (_matBadRow >= 0)
                    {
                        sb.Append(" bad").Append(_matBadWhere)
                          .Append(" r").Append(_matBadRow)
                          .Append('c').Append(_matBadCol)
                          .Append('=').Append(_matBadVal.ToString(
                              "G4", CultureInfo.InvariantCulture));
                        sb.Append(" badX=").Append(_matBadX.ToString(
                            "G4", CultureInfo.InvariantCulture));
                        sb.Append(" badH=").Append(_matBadH.ToString(
                            "G3", CultureInfo.InvariantCulture));
                        sb.Append(" badT=").Append(_matBadT.ToString(
                            "G4", CultureInfo.InvariantCulture));
                        sb.Append(" badRow=[").Append(_matBadRowDump)
                          .Append(']');
                    }
                    sb.Append(" nodeMn=").Append(_minNodeV.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" nodeMx=").Append(_maxNodeV.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" wildVout=").Append(r.WildVout.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" wildKcl=").Append(r.WildKcl.ToString("G3", CultureInfo.InvariantCulture));
                    // R82.7.7: FULL net dumps (G5 + RHS). The R82.7.6
                    // readout proved a CONVERGED solve violates the
                    // divider's KCL at the FB node (+211 uA residual
                    // with the rail healthy at +0.43) — the fb net's
                    // dc path is broken somewhere. Every member row
                    // of the FB and OUT nets, stamps and injections.
                    if (NetOf(r.Adj) != 0)
                    {
                        sb.Append(" fbNet=");
                        AppendNetRows(sb, NetOf(r.Adj));
                    }
                    if (r.SwL != null && NetOf(r.SwL.B) != 0)
                    {
                        sb.Append(" outNet=");
                        AppendNetRows(sb, NetOf(r.SwL.B));
                    }
                    if (Faulted && !string.IsNullOrEmpty(FailureDetail))
                        sb.Append(" fltd=").Append(FailureDetail);
                }
                if (n == 0) sb.Append(" |NO-ElReg");
            }
            if (c.IsFuse)
            {
                int n = 0;
                for (int i = 0; i < _fuses.Count; i++)
                {
                    ElFuse f = _fuses[i];
                    if (f.Comp != c) continue;
                    n++;
                    double inn = c.FuseInA > 0.0 ? c.FuseInA : 1.0;
                    sb.Append(" |ElFuse I=").Append(f.ItLast.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(" xIn=").Append((Math.Abs(f.ItLast) / inn).ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" In=").Append(inn.ToString("G4", CultureInfo.InvariantCulture));
                    sb.Append(" T=").Append(c.ThermalTempC.ToString("G6", CultureInfo.InvariantCulture));
                    sb.Append(c.Burned ? " BLOWN" : " intact");
                }
                if (n == 0) sb.Append(" |NO-ElFuse");
            }
            sb.Append(" march=").Append(MarchIters)
              .Append(" d=").Append(MarchDelta.ToString("G4", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        /// <summary>Round-31: the matrix row of a named pin, verbatim
        /// — every nonzero a[r,c] with the committed x[c], plus b[r]
        /// and the row's own a·x−b. If a hand KCL disagrees with the
        /// solve, this shows which term the hand missed.</summary>
        public string DumpRow(string pinName)
        {
            int vi = -1;
            if (_vertexByPin != null)
                _vertexByPin.TryGetValue(pinName, out vi);
            if (vi < 0)
            {
                for (int v = 0; v < _vertices.Count; v++)
                {
                    if (_vertices[v].DisplayName == pinName)
                    {
                        vi = v;
                        break;
                    }
                }
            }
            if (vi < 0) return "row[" + pinName + "]=not-found";
            int r = RowOf(vi);
            if (r < 0) return "row[" + pinName + "]=datum";
            if (_lastA == null || _lastB == null
                || r >= _lastA.GetLength(0))
                return "row[" + pinName + "]=no-solve";
            var sb = new System.Text.StringBuilder();
            sb.Append("row[").Append(pinName).Append(" r")
              .Append(r).Append("]");
            double acc = 0.0;
            int cols = _lastA.GetLength(1);
            for (int c = 0; c < cols; c++)
            {
                double coef = _lastA[r, c];
                if (coef == 0.0) continue;
                double xv = (_lastX != null && c < _lastX.Length)
                    ? _lastX[c] : 0.0;
                sb.Append(" ").Append(c).Append(":")
                  .Append(coef.ToString("G4", CultureInfo.InvariantCulture))
                  .Append("*").Append(xv.ToString("G3", CultureInfo.InvariantCulture));
                acc += coef * xv;
            }
            double bR = r < _lastB.Length ? _lastB[r] : 0.0;
            sb.Append(" b=").Append(bR.ToString("G4", CultureInfo.InvariantCulture));
            sb.Append(" a.x-b=").Append((acc - bR).ToString(
                "G3", CultureInfo.InvariantCulture));
            return sb.ToString();
        }

        /// <summary>Round-31: the WHOLE deck in one string — every
        /// used vertex (id/name/row/voltage), every R (endpoints,
        /// value, owner, node-derived current), every junction
        /// (companion current at the COMMITTED voltages vs IfLast,
        /// plus the solve# it was stamped at) and every source.
        /// The KCL microscope: if an element's node-current and
        /// companion-current disagree, the stamp in the matrix is
        /// not the stamp being read.</summary>
        public string DumpCircuit()
        {
            var sb = new System.Text.StringBuilder();
            sb.Append("fault=").Append(Faulted)
              .Append(" solve#").Append(SolveCount);
            if (!string.IsNullOrEmpty(FailureDetail))
                sb.Append(" why='").Append(FailureDetail).Append("'");
            sb.Append(" march=").Append(MarchIters)
              .Append("d=").Append(MarchDelta.ToString("G4", CultureInfo.InvariantCulture));
            sb.Append(" resid=").Append(_lastResid.ToString(
                "G3", CultureInfo.InvariantCulture))
              .Append("@r").Append(_lastResidRow);
            sb.Append(" |W");
            bool anyWire = false;
            for (int w = 0; w < _wires.Count; w++)
            {
                WireEdge edge = _wires[w];
                for (int s = 0; s < edge.Subs.Count; s++)
                {
                    WireSub sub = edge.Subs[s];
                    double rw = PowerLabWirePhysics.ResistanceOhm(
                        sub.LengthMm, edge.DiameterMils,
                        WireTemperatureC(edge), AmbientHumidityPercent);
                    if (rw <= 0.0) rw = 1e-12;
                    anyWire = true;
                    sb.Append(" ").Append(sub.A).Append("-")
                      .Append(sub.B)
                      .Append(" W=").Append(rw.ToString(
                          "G4", CultureInfo.InvariantCulture))
                      .Append(" i=").Append(((Volts(sub.A) - Volts(sub.B))
                          / rw).ToString("G3", CultureInfo.InvariantCulture));
                }
            }
            if (!anyWire) sb.Append(" none");
            sb.Append(" |V");
            for (int v = 0; v < _vertices.Count; v++)
            {
                Vertex vt = _vertices[v];
                if (!vt.Used && vt.DisplayName == null) continue;
                sb.Append(" ").Append(v).Append(":")
                  .Append(vt.DisplayName ?? vt.Key)
                  .Append(" r").Append(vt.Row)
                  .Append("=").Append(Volts(v).ToString(
                      "G4", CultureInfo.InvariantCulture));
            }
            sb.Append(" |R");
            for (int i = 0; i < _rs.Count; i++)
            {
                ElR er = _rs[i];
                double r = er.Ohm > 0.0 ? er.Ohm : 1e-12;
                sb.Append(" ").Append(er.A).Append("-").Append(er.B)
                  .Append(" R=").Append(er.Ohm.ToString(
                      "G4", CultureInfo.InvariantCulture));
                if (er.Comp != null) sb.Append("@").Append(er.Comp.Id);
                if (er.Comp != null)
                    sb.Append(" Reff=").Append(ResEffectiveOhm(er).ToString(
                        "G4", CultureInfo.InvariantCulture));
                sb.Append(" i=").Append(((Volts(er.A) - Volts(er.B)) / r)
                    .ToString("G3", CultureInfo.InvariantCulture));
            }
            sb.Append(" |D");
            for (int i = 0; i < _ds.Count; i++)
            {
                ElD d = _ds[i];
                double vdC = Volts(d.A) - Volts(d.K);
                sb.Append(" ").Append(d.A).Append("-").Append(d.K);
                if (d.Comp != null) sb.Append("@").Append(d.Comp.Id);
                sb.Append(" vd=").Append(vdC.ToString(
                    "G4", CultureInfo.InvariantCulture));
                sb.Append(" iKit=").Append((d.GStamp * vdC - d.IeqStamp)
                    .ToString("G3", CultureInfo.InvariantCulture));
                sb.Append(" IfL=").Append(d.IfLast.ToString(
                    "G3", CultureInfo.InvariantCulture));
                sb.Append(" s@").Append(d.StampAtSolve);
            }
            sb.Append(" |SRC");
            for (int i = 0; i < _vs.Count; i++)
            {
                ElV ev = _vs[i];
                sb.Append(" ").Append(ev.A).Append("-").Append(ev.B)
                  .Append(" Rs=").Append((ev.RsPos + ev.RsNeg).ToString(
                      "G4", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        /// <summary>Round-17: voltage across a component's two pins
        /// (pin 1 − pin 2), NaN when the part has no two pins.</summary>
        public double ComponentVoltageV(string componentId)
        {
            if (_sheet != null)
            {
                SchematicComponent qc = FindSheetComponent(componentId);
                if (qc != null && qc.IsBjt)
                {
                    for (int i = 0; i < _qs.Count; i++)
                        if (_qs[i].Comp == qc)
                            return Volts(_qs[i].C) - Volts(_qs[i].E);
                    return double.NaN;
                }
                if (qc != null && qc.IsMosfet)
                {
                    // Round-65: the MOSFET reads Vds (signed,
                    // physical D−S — negative in P-channel use).
                    for (int i = 0; i < _ms.Count; i++)
                        if (_ms[i].Comp == qc)
                            return Volts(_ms[i].D) - Volts(_ms[i].S);
                    return double.NaN;
                }
                // Round-66: the new families read their own
                // terminal voltages before the generic pin path
                // (a TRIAC's pin-1-pin-2 would be MT2-G, not the
                // Vak the laws judge; a lamp's generic path would
                // divide by the Value text, not R(T)).
                if (qc != null && qc.IsIgbt)
                {
                    for (int i = 0; i < _gs.Count; i++)
                        if (_gs[i].Comp == qc)
                            return Volts(_gs[i].C) - Volts(_gs[i].E);
                    return double.NaN;
                }
                if (qc != null && qc.IsTriac)
                {
                    for (int i = 0; i < _ts.Count; i++)
                        if (_ts[i].Comp == qc)
                            return Volts(_ts[i].A) - Volts(_ts[i].K);
                    return double.NaN;
                }
                if (qc != null && qc.IsDiac)
                {
                    for (int i = 0; i < _xs.Count; i++)
                        if (_xs[i].Comp == qc)
                            return Volts(_xs[i].A) - Volts(_xs[i].K);
                    return double.NaN;
                }
                if (qc != null && qc.IsLamp)
                {
                    for (int i = 0; i < _lamps.Count; i++)
                        if (_lamps[i].Comp == qc)
                            return Volts(_lamps[i].A) - Volts(_lamps[i].B);
                    return double.NaN;
                }
                if (qc != null && qc.IsOpamp)
                {
                    // Round-67: the op-amp reads Vout measured from
                    // its negative rail — the swing the rails allow.
                    for (int i = 0; i < _ops.Count; i++)
                        if (_ops[i].Comp == qc)
                            return Volts(_ops[i].Out) - Volts(_ops[i].Vn);
                    return double.NaN;
                }
                if (qc != null && qc.IsOpto)
                {
                    // Round-77: the optocoupler reads Vce — the
                    // output transistor's collector-emitter drop.
                    for (int i = 0; i < _optos.Count; i++)
                        if (_optos[i].Comp == qc)
                            return Volts(_optos[i].C) - Volts(_optos[i].E);
                    return double.NaN;
                }
                if (qc != null && qc.IsPot3)
                {
                    // A three-terminal trimmer has no single two-pin
                    // branch: report the full track a-b, not just the
                    // generic pin-1/pin-2 (a-w) slice.
                    ElR potAw = null, potWb = null;
                    for (int i = 0; i < _rs.Count; i++)
                    {
                        ElR pr = _rs[i];
                        if (pr.Comp != qc) continue;
                        if (pr.PotSplit == 1) potAw = pr;
                        else if (pr.PotSplit == 2) potWb = pr;
                    }
                    if (potAw != null && potWb != null)
                        return Volts(potAw.A) - Volts(potWb.B);
                    return double.NaN;
                }
                if (qc != null && qc.IsReg)
                {
                    // Round-74: the regulator reads its regulated
                    // terminal pair — OUT−return (the rail itself
                    // for the linear and negative parts, the SW
                    // pin for the switching parts, OUT−COM for
                    // isolated), and K−A for the shunt reference.
                    for (int i = 0; i < _regs.Count; i++)
                    {
                        if (_regs[i].Comp != qc) continue;
                        ElReg rr = _regs[i];
                        if (qc.RegTopologyClass == 7)
                            return Volts(rr.In) - Volts(rr.Out);
                        if (qc.RegTopologyClass == 8
                            || qc.RegTopologyClass == 9)
                            return Volts(rr.Out) - Volts(rr.Adj);
                        return Volts(rr.Out) - Volts(rr.Gnd);
                    }
                    return double.NaN;
                }
                // Round-69: a transformer reads its primary winding
                // voltage (p1 − p2, the committed magnetizing volts).
                if (qc != null && qc.IsXfmr)
                {
                    for (int i = 0; i < _xfs.Count; i++)
                    {
                        if (_xfs[i].Comp != qc) continue;
                        ElXf xf = _xfs[i];
                        return Volts(xf.A1) - Volts(xf.B1);
                    }
                    return double.NaN;
                }
            }
            double va, vb;
            if (!TryComponentPins(componentId, out va, out vb))
                return double.NaN;
            return va - vb;
        }

        /// <summary>Round-23: model-driven parasitics, read back for
        /// the Properties panel and the self-test (the fields that
        /// make the CHOSEN package change the physics).</summary>
        public double ComponentSeriesHenry(string componentId)
        {
            if (_sheet == null) return double.NaN;
            SchematicComponent c = FindSheetComponent(componentId);
            if (c == null) return double.NaN;
            for (int i = 0; i < _rs.Count; i++)
                if (_rs[i].Comp == c) return _rs[i].LsH;
            return 0.0;
        }

        /// <summary>Parallel body capacitance (F) of a resistor, or
        /// the winding self-capacitance of an inductor (round-28).</summary>
        public double ComponentShuntFarad(string componentId)
        {
            if (_sheet == null) return double.NaN;
            SchematicComponent c = FindSheetComponent(componentId);
            if (c == null) return double.NaN;
            for (int i = 0; i < _rs.Count; i++)
                if (_rs[i].Comp == c) return _rs[i].CpF;
            for (int li = 0; li < _ls.Count; li++)
                if (_ls[li].Comp == c) return _ls[li].CpF;
            return 0.0;
        }

        /// <summary>"ch1".."ch3" → 0..2, anything else → -1.</summary>
        private static int ProbeChannelIndex(string partId)
        {
            if (string.IsNullOrEmpty(partId) || partId.Length != 3) return -1;
            if (partId[0] != 'c' || partId[1] != 'h') return -1;
            int idx = partId[2] - '1';
            return (idx >= 0 && idx <= 2) ? idx : -1;
        }

        /// <summary>The live probe reading: TIP minus CLIP, exactly
        /// what a differential probe across the part measures (never
        /// vs. the main ground clip). Reads back from the solved node
        /// potentials, zero when that channel has no probe.</summary>
        public double ProbeVoltage(int channel)
        {
            if (channel < 0 || channel > 2) return 0.0;
            ElR p = _chProbes[channel];
            if (p == null) return 0.0;
            return Volts(p.A) - Volts(p.B);
        }

        /// <summary>Round-17: current through a component — Ohm's law
        /// for resistors and the ammeter, the branch variable for a
        /// voltage source, the commanded amplitude for a current
        /// source, 0 for an ideal voltmeter, NaN when the part has
        /// no current law.</summary>
        public double ComponentCurrentA(string componentId)
        {
            if (_sheet != null)
            {
                SchematicComponent qc = FindSheetComponent(componentId);
                if (qc != null && qc.IsBjt)
                {
                    for (int i = 0; i < _qs.Count; i++)
                        if (_qs[i].Comp == qc) return _qs[i].IcLast;
                    return double.NaN;
                }
                if (qc != null && qc.IsMosfet)
                {
                    // Round-65: drain current, physical into D
                    // (negative for a conducting P-channel).
                    for (int i = 0; i < _ms.Count; i++)
                        if (_ms[i].Comp == qc) return _ms[i].IdLast;
                    return double.NaN;
                }
                // Round-66: committed terminal currents of the
                // new families (collector into C; main terminal
                // current signed into MT2; signed into A; the
                // filament current A->B).
                if (qc != null && qc.IsIgbt)
                {
                    for (int i = 0; i < _gs.Count; i++)
                        if (_gs[i].Comp == qc) return _gs[i].IcLast;
                    return double.NaN;
                }
                if (qc != null && qc.IsTriac)
                {
                    for (int i = 0; i < _ts.Count; i++)
                        if (_ts[i].Comp == qc) return _ts[i].ItLast;
                    return double.NaN;
                }
                if (qc != null && qc.IsDiac)
                {
                    for (int i = 0; i < _xs.Count; i++)
                        if (_xs[i].Comp == qc) return _xs[i].ItLast;
                    return double.NaN;
                }
                if (qc != null && qc.IsLamp)
                {
                    for (int i = 0; i < _lamps.Count; i++)
                        if (_lamps[i].Comp == qc) return _lamps[i].ItLast;
                    return double.NaN;
                }
                if (qc != null && qc.IsOpamp)
                {
                    // Round-67: output current out of OUT.
                    for (int i = 0; i < _ops.Count; i++)
                        if (_ops[i].Comp == qc) return _ops[i].ItLast;
                    return double.NaN;
                }
                // A fuse is a stateful branch, not a fixed Value resistor:
                // report its committed element current while heating/melted.
                if (qc != null && qc.IsFuse)
                {
                    for (int i = 0; i < _fuses.Count; i++)
                        if (_fuses[i].Comp == qc) return _fuses[i].ItLast;
                    return double.NaN;
                }
                // Optocoupler input terminals are the LED pair.  The
                // generic two-pin V/R fallback cannot evaluate the X
                // template, so use the committed LED branch current.
                if (qc != null && qc.IsOpto)
                {
                    for (int i = 0; i < _optos.Count; i++)
                        if (_optos[i].Comp == qc) return _optos[i].IledLast;
                    return double.NaN;
                }
                // Round-30e: a switch's COMMON lead carries whichever
                // throw conducts — an open gap reads 0 A whatever its
                // voltage (the generic pin path would divide the gap
                // voltage by the mΩ contact and invent kiloamps).
                if (qc != null && qc.IsSwitch)
                {
                    for (int i = 0; i < _rs.Count; i++)
                    {
                        ElR er = _rs[i];
                        if (er.Comp != qc) continue;
                        bool slotClosed;
                        if (qc.SwitchPositions > 1)
                        {
                            slotClosed = er.SwitchSlot == 0
                                ? qc.SwitchClosed : qc.SwitchClosedB;
                            if (qc.SwitchWelded
                                && qc.SwitchWeldedSlot == er.SwitchSlot)
                                slotClosed = true;
                        }
                        else
                        {
                            slotClosed = qc.SwitchWelded
                                || qc.SwitchClosed;
                        }
                        if (!slotClosed) continue;
                        double cr = Math.Max(
                            qc.SwitchContactROhm, 1e-6);
                        return (Volts(er.A) - Volts(er.B)) / cr;
                    }
                    return 0.0;
                }
                // Round-30f: a diode's pin-1 terminal current — the
                // junction's own stamped law (a bridge sums its four
                // at the + pin by KCL; positive = current ENTERING
                // pin1, the generic path's convention).
                if (qc != null && qc.IsDiode)
                {
                    double sum = 0.0;
                    for (int i = 0; i < _ds.Count; i++)
                    {
                        ElD dd = _ds[i];
                        if (dd.Comp != qc) continue;
                        if (dd.A == dd.Pin0) sum += dd.IfLast;
                        else if (dd.K == dd.Pin0) sum -= dd.IfLast;
                    }
                    return sum;
                }
                // Run-14: a MOV's terminal current is its own
                // stamped law — the generic V/R path would divide
                // by the nominal pre-clamp resistance and read
                // nanoamps while the disc clamps amps.
                if (qc != null && qc.IsVaristor)
                {
                    for (int i = 0; i < _rs.Count; i++)
                    {
                        ElR er2 = _rs[i];
                        if (er2.Comp != qc) continue;
                        double vdMov = Volts(er2.A) - Volts(er2.B);
                        double iMov, gMov;
                        MovCurrentG(qc, vdMov, out iMov, out gMov);
                        return iMov;
                    }
                    return double.NaN;
                }
                // A trimmer's input current enters at a and flows
                // through the ACTUAL a-w segment.  The wiper may feed
                // a load, so w-b need not carry the same current.
                if (qc != null && qc.IsPot3)
                {
                    for (int i = 0; i < _rs.Count; i++)
                    {
                        ElR pr = _rs[i];
                        if (pr.Comp != qc || pr.PotSplit != 1) continue;
                        double rp = ResEffectiveOhm(pr);
                        if (rp <= 0.0) return double.NaN;
                        return (Volts(pr.A) - Volts(pr.B)) / rp;
                    }
                    return double.NaN;
                }
                // Round-74: a regulator's own committed output current
                // (A, out of OUT — the pass element's branch current).
                if (qc != null && qc.IsReg)
                {
                    for (int i = 0; i < _regs.Count; i++)
                        if (_regs[i].Comp == qc) return _regs[i].IoutLast;
                    return double.NaN;
                }
                // Round-69: a transformer's committed primary current
                // (A, into p1 — the winding's own branch current).
                if (qc != null && qc.IsXfmr)
                {
                    for (int i = 0; i < _xfs.Count; i++)
                        if (_xfs[i].Comp == qc) return _xfs[i].I1Last;
                    return double.NaN;
                }
                // Round-70: an inductor's committed branch current
                // (A, A->B — the winding's own state variable).
                if (qc != null && qc.IsInductor)
                {
                    for (int i = 0; i < _ls.Count; i++)
                        if (_ls[i].Comp == qc) return _ls[i].Iprev;
                    return double.NaN;
                }
                // Round-75: a relay coil's committed branch current
                // (A, into the coil winding — same ElL state variable).
                if (qc != null && qc.IsRelay)
                {
                    for (int i = 0; i < _ls.Count; i++)
                        if (_ls[i].Comp == qc) return _ls[i].Iprev;
                    return double.NaN;
                }
                // Run-14: a thermistor reads its LIVE resistance —
                // the shared law at the body's temperature — not
                // the cold Value string.
                if (qc != null && qc.ResThermMode != 0)
                {
                    for (int i = 0; i < _rs.Count; i++)
                    {
                        ElR er2 = _rs[i];
                        if (er2.Comp != qc) continue;
                        double rT = ResEffectiveOhm(er2);
                        return (Volts(er2.A) - Volts(er2.B)) / rT;
                    }
                    return double.NaN;
                }
            }
            double va, vb;
            if (!TryComponentPins(componentId, out va, out vb))
                return double.NaN;
            if (_sheet == null) return double.NaN;
            SchematicComponent comp = FindSheetComponent(componentId);
            if (comp == null) return double.NaN;
            if (comp.PartId == "voltmeter") return 0.0;
            if (comp.PartId == "vsource")
            {
                for (int i = 0; i < _vs.Count; i++)
                {
                    if (_vs[i].Comp != comp) continue;
                    if (_lastX == null || _rows + i >= _lastX.Length)
                        return double.NaN;
                    return _lastX[_rows + i];
                }
                return double.NaN;
            }
            // Round-15: noise and pulse sources are voltage sources
            // underneath (SpiceTemplate V) — read their current from
            // the _vs list like vsource.
            if (comp.PartId == "noise" || comp.PartId == "pulse")
            {
                for (int i = 0; i < _vs.Count; i++)
                {
                    if (_vs[i].Comp != comp) continue;
                    if (_lastX == null || _rows + i >= _lastX.Length)
                        return double.NaN;
                    return _lastX[_rows + i];
                }
                return double.NaN;
            }
            if (comp.PartId == "isource")
            {
                for (int i = 0; i < _is.Count; i++)
                {
                    if (_is[i].Comp == comp)
                        // Readback: evaluate the live waveform
                        // WITHOUT advancing its state (round-15) —
                        // a panel refresh must not consume
                        // randomness or move a spike schedule.
                        return SourceAmps(_is[i], TimeSeconds,
                            0.0, false, false);
                }
                return double.NaN;
            }
            // Round-25: the winding's branch current (companion
            // history — DCR and saturation already in it).
            if (comp.PartId == "ind")
            {
                for (int i = 0; i < _ls.Count; i++)
                    if (_ls[i].Comp == comp) return _ls[i].Iprev;
                return double.NaN;
            }
            // Round-24/25: live capacitor branch current — the TOTAL
            // through the part: the last sub-step's series companion
            // current (ESR/ESL included) PLUS the parallel leakage
            // conductance (round-25: at DC steady the series term is
            // 0 while the leak carries the real current — reading the
            // history alone showed 0 µA on the live panel).
            // Round-40: the VARIABLE cap reports like the others
            // (its ElC companion carries the honest current; the
            // owner's «مقدارش هم باید روی صفحه» covers current and
            // power too).
            if (comp.PartId == "cap" || comp.PartId == "cap-pol"
                || comp.PartId == "cap-var")
            {
                for (int i = 0; i < _cs.Count; i++)
                {
                    if (_cs[i].Comp != comp) continue;
                    if (comp.Burned) return 0.0;   // failed open
                    if (comp.FailedShort)
                        return _cs[i].Iprev;       // short current
                    double vs = va - vb;
                    double leak = CapLeakConductance(comp, vs,
                        _cs[i].Farad);
                    return _cs[i].Iprev + vs * leak;
                }
                return double.NaN;
            }
            LibraryPart part = PowerLabLibrary.Find(comp.PartId);
            if (part == null || part.SpiceTemplate == null
                || part.SpiceTemplate.Length == 0
                || part.SpiceTemplate[0] != 'R')
                return double.NaN;
            // Round-39: a variable resistor's LIVE channel owns the
            // solve — divide by the SAME resistance the stamp used
            // (the Value text is only the placement seed; a
            // shortcut/slider moves the channel, not the text).
            if (comp.ResVariable)
            {
                for (int i = 0; i < _rs.Count; i++)
                {
                    ElR er = _rs[i];
                    if (er.Comp != comp) continue;
                    double rohm = ResEffectiveOhm(er);
                    if (rohm > 0.0) return (va - vb) / rohm;
                }
            }
            string value = comp.Value;
            if (string.IsNullOrWhiteSpace(value)) value = part.DefaultValue;
            double ohm = ParseSpiceValue(value);
            if (double.IsNaN(ohm) || ohm <= 0.0) return double.NaN;
            return (va - vb) / ohm;
        }

        /// <summary>Round-25: watts the part actually DISSIPATES.
        /// The live panel used |V·I| everywhere — for a capacitor
        /// that is volt-amperes (mostly reactive at 50 Hz), not heat,
        /// so a 10 µF cap showed watts it never burns. Capacitors
        /// report the solver's own heat budget (I²·ESR + V²/leak +
        /// tanδ·|V·I|); everything else keeps |V·I| (there it IS the
        /// dissipation).</summary>
        public double ComponentPowerW(string componentId)
        {
            if (_sheet == null) return double.NaN;
            SchematicComponent comp = FindSheetComponent(componentId);
            if (comp == null) return double.NaN;
            // Round-40: the VARIABLE cap reports like the others
            // (its ElC companion carries the honest current; the
            // owner's «مقدارش هم باید روی صفحه» covers current and
            // power too).
            if (comp.PartId == "cap" || comp.PartId == "cap-pol"
                || comp.PartId == "cap-var")
            {
                for (int i = 0; i < _cs.Count; i++)
                {
                    if (_cs[i].Comp != comp) continue;
                    if (comp.Burned) return 0.0;
                    if (_cs[i].Farad <= 0.0) return 0.0;
                    return _cs[i].PLast;
                }
                return double.NaN;
            }
            if (comp.IsDiode
                && string.Equals(comp.DiodeKind, "bridge",
                    StringComparison.Ordinal))
            {
                // A bridge is one package with four junctions.  Sum
                // every junction's own loss; P·N times the P-pin
                // current omits the N-side devices and bulk resistance.
                if (comp.Burned) return 0.0;
                double bridgePower = 0.0;
                bool found = false;
                for (int i = 0; i < _ds.Count; i++)
                {
                    if (_ds[i].Comp != comp) continue;
                    bridgePower += DiodeDissipatedW(_ds[i]);
                    found = true;
                }
                return found ? bridgePower : double.NaN;
            }
            if (comp.IsXfmr)
            {
                // Transformer input V·I includes magnetizing and
                // transferred power; the part's heat is only the
                // winding copper plus core loss used by the thermal
                // march.
                for (int i = 0; i < _xfs.Count; i++)
                {
                    ElXf xf = _xfs[i];
                    if (xf.Comp != comp) continue;
                    if (comp.Burned) return 0.0;
                    return xf.I1Last * xf.I1Last * XfDcrHot(comp.XfR1Ohm, comp)
                        + xf.I2Last * xf.I2Last * XfDcrHot(comp.XfR2Ohm, comp)
                        + (comp.XfRcOhm > 0.0 && comp.XfRcOhm < 1e11
                            ? xf.VmLast * xf.VmLast / comp.XfRcOhm : 0.0);
                }
                return double.NaN;
            }
            if (comp.IsPot3)
            {
                // With a loaded wiper the two track segments carry
                // different currents; sum their actual I²R losses
                // rather than multiplying the full-track voltage by
                // just the input current.
                double potPower = 0.0;
                bool found = false;
                for (int i = 0; i < _rs.Count; i++)
                {
                    ElR pr = _rs[i];
                    if (pr.Comp != comp || pr.PotSplit == 0) continue;
                    double rp = ResEffectiveOhm(pr);
                    if (rp <= 0.0) return double.NaN;
                    double dv = Volts(pr.A) - Volts(pr.B);
                    potPower += dv * dv / rp;
                    found = true;
                }
                return found ? potPower : double.NaN;
            }
            if (comp.IsInductor)
            {
                // Every inductor family burns copper only: i²·DCR(with tempco) —
                // the reactive V·I is stored, not dissipated.
                for (int i = 0; i < _ls.Count; i++)
                {
                    if (_ls[i].Comp != comp) continue;
                    if (comp.Burned) return 0.0;
                    // Round-64: same hot scaled DCR as the solve.
                    double dcr = IndDcrHot(_ls[i]);
                    return _ls[i].Iprev * _ls[i].Iprev * dcr;
                }
                return double.NaN;
            }
            if (comp.IsOpamp)
            {
                for (int i = 0; i < _ops.Count; i++)
                {
                    if (_ops[i].Comp != comp) continue;
                    if (comp.Burned) return 0.0;
                    return _ops[i].PLast;
                }
                return double.NaN;
            }
            // Round-25: NOT named 'i' — the two for-loops above
            // already declare 'i' and CS0136 forbids a method-level
            // 'i' in the same body (his Windows build caught it).
            double v = ComponentVoltageV(componentId);
            double amps = ComponentCurrentA(componentId);
            if (double.IsNaN(v) || double.IsNaN(amps))
                return double.NaN;
            return Math.Abs(v * amps);
        }

        /// <summary>Round-25: the inductor's EFFECTIVE inductance at
        /// the last sub-step — soft saturation collapses it toward
        /// air-core past Isat (the test and the panel read the real
        /// number, not the nameplate).</summary>
        public double ComponentInductanceH(string componentId)
        {
            if (_sheet == null) return double.NaN;
            SchematicComponent comp = FindSheetComponent(componentId);
            if (comp == null) return double.NaN;
            for (int i = 0; i < _ls.Count; i++)
            {
                if (_ls[i].Comp != comp) continue;
                double isat = comp.IndIsatA;
                // Round-64 fix (owner log): the readback must
                // scale Isat with the SAME turn law as the
                // companion -- it returned the raw shelf knee
                // (Leff/L = 0.80 where the solve sat at 0.50).
                double xsRb = IndScaleX(_ls[i]);
                if (xsRb != 1.0 && isat > 0.0) isat /= xsRb;
                if (isat <= 0.0) return _ls[i].Henry;
                double x = Math.Abs(_ls[i].Iprev) / isat;
                double leff = _ls[i].Henry / (1.0 + x * x);
                return leff < _ls[i].Henry * 1e-4
                    ? _ls[i].Henry * 1e-4 : leff;
            }
            return double.NaN;
        }

        private bool TryComponentPins(string componentId,
            out double va, out double vb)
        {
            va = double.NaN;
            vb = double.NaN;
            if (componentId == null || _sheet == null) return false;
            SchematicComponent comp = FindSheetComponent(componentId);
            if (comp == null) return false;
            LibraryPart part = PowerLabLibrary.Find(comp.PartId);
            if (part == null || part.Pins == null || part.Pins.Length < 2)
                return false;
            double ax, ay, bx, by;
            if (!comp.TryPinWorld(part, part.Pins[0].Id, out ax, out ay)
                || !comp.TryPinWorld(part, part.Pins[1].Id, out bx, out by))
                return false;
            va = NodeVoltageV(comp.Id + "." + part.Pins[0].Id);
            vb = NodeVoltageV(comp.Id + "." + part.Pins[1].Id);
            return !double.IsNaN(va) && !double.IsNaN(vb);
        }

        public WireThermalState WireState(string wireId)
        {
            if (_sheet == null) return WireThermalState.Ok;
            SchematicWire w = FindSheetWire(wireId);
            return w == null ? WireThermalState.Ok
                : PowerLabWirePhysics.StateFrom(w.ThermalStress);
        }

        /// <summary>Wires that melted since the last call (consumed
        /// once — the window applies the cut to the sheet).</summary>
        public List<string> TakeBrokenWires()
        {
            var broken = new List<string>();
            for (int i = 0; i < _pendingBroken.Count; i++)
                broken.Add(_pendingBroken[i]);
            _pendingBroken.Clear();
            return broken;
        }

        private readonly List<string> _pendingBurned =
            new List<string>();

        /// <summary>Resistor burn (round-19): P = dv^2/R against the
        /// part's rating scaled by its tolerance class — the
        /// worst-case weak part (1 - tol). Rating 0 = not chosen yet =
        /// never burns (the suite's nominal resistors stay ideal).
        /// State lands on the SHEET component; the stamp loop reads it
        /// live, exactly like wire Broken.</summary>
        /// <param name="h">Round-27: the sub-step just taken (s) —
        /// drives the resistor burn power's fuse-style smoothing.</param>
        private void DetectBurns(double h)
        {
            if (_sheet == null) return;
            // Round-30f (run-3): the diode's three death modes —
            // (1) reverse overvoltage on a NON-clamp family (the
            // zener/tvs live in breakdown by design and die of
            // HEAT instead), (2) the fuse-style power law on the
            // junction (instant at 1000×, sustained average with a
            // 10 ms hold — the R law's semantics on i·v), and
            // (3) a gross forward overcurrent (50× rating in one
            // instant = a shorted junction's catastrophe).
            for (int i = 0; i < _ds.Count; i++)
            {
                ElD dd = _ds[i];
                SchematicComponent dc = dd.Comp;
                if (dc == null || dc.Burned) continue;
                double vd = Volts(dd.A) - Volts(dd.K);
                string kind = dc.DiodeKind ?? "";
                bool clamp = kind == "zener" || kind == "tvs";
                // Round-82 fix: instant reverse-overvoltage check caused false burns
                // on switching spikes. Replace with sustained overvoltage EMA.
                if (!clamp && dc.DiodeMaxReverseV > 0.0)
                {
                    // EMA of reverse voltage magnitude with switching-aware tau
                    double revMag = vd < 0.0 ? -vd : 0.0;
                    double revTau = GetSwitchingAwareTau(h, dc.DiodeMaxReverseV > 0 ? 1e5 : 1e3);
                    double revAlpha = h > 0.0 && h < revTau ? h / revTau : 1.0;
                    dd.RevAvg = dd.RevAvg * (1.0 - revAlpha) + revMag * revAlpha;
                    // Burn only if sustained overvoltage exceeds rating for 10ms
                    if (dd.RevAvg > dc.DiodeMaxReverseV)
                    {
                        dd.RevHoldS += h;
                        if (dd.RevHoldS >= 0.010)
                        {
                            dc.Burned = true;
                            _pendingBurned.Add(dc.Id);
                            continue;
                        }
                    }
                    else
                    {
                        dd.RevHoldS = 0.0;
                    }
                }
                // Round-61: terminal dissipation = junction i·v
                // PLUS the bulk-Rs i²R the junction law leaves to
                // its series element (bridge Rs = 0 by convention).
                double pInst = Math.Abs(dd.IfLast * vd)
                    + dd.IfLast * dd.IfLast
                    * Math.Abs(dc.DiodeRsOhm);
                double limit = dc.DiodePowerW;
                if (limit > 0.0)
                {
                    // Round-82: switching-aware EMA tau for honest burn detection
                    double tau = GetSwitchingAwareTau(h, dc.DiodeMaxReverseV > 0 ? 1e5 : 1e3);
                    double alpha = h > 0.0 && h < tau ? h / tau : 1.0;
                    dd.AvgW += (pInst - dd.AvgW) * alpha;
                    if (dd.AvgW > limit)
                    {
                        dd.HoldS += h;
                        if (dd.HoldS >= 0.010)
                        {
                            dc.Burned = true;
                            _pendingBurned.Add(dc.Id);
                            continue;
                        }
                    }
                    else
                    {
                        dd.HoldS = 0.0;
                    }
                    // Round-82: 1000x instantaneous threshold was catching single-sub-step
                    // transients. Require sustained overpower (same 10ms hold as AvgW).
                    if (pInst > limit * 1000.0)
                    {
                        dd.InstHoldS += h;
                        if (dd.InstHoldS >= 0.010)
                        {
                            dc.Burned = true;
                            _pendingBurned.Add(dc.Id);
                            continue;
                        }
                    }
                    else
                    {
                        dd.InstHoldS = 0.0;
                    }
                }
                if (dc.DiodeMaxCurrentA > 0.0
                    && Math.Abs(dd.IfLast)
                        > dc.DiodeMaxCurrentA * 50.0)
                {
                    dc.Burned = true;
                    _pendingBurned.Add(dc.Id);
                }
            }
            // Round-24 capacitors: over the rated DC voltage (either
            // polarity — reverse counts) the dielectric PUNCTURES and
            // the part becomes a short; over its maximum body
            // temperature it fails OPEN. Both are repairable.
            for (int i = 0; i < _cs.Count; i++)
            {
                ElC c = _cs[i];
                SchematicComponent cc = c.Comp;
                if (cc == null || cc.Burned || cc.FailedShort
                    || c.Farad <= 0.0)
                    continue;
                double dv = Volts(c.A) - Volts(c.B);
                double rated = cc.RatedVoltageV;
                if (rated > 0.0 && Math.Abs(dv) > rated)
                {
                    cc.FailedShort = true;
                    _pendingBurned.Add(cc.Id);
                    continue;
                }
                if (cc.ThermalTempC > cc.CapMaxTempC)
                {
                    cc.Burned = true;
                    _pendingBurned.Add(cc.Id);
                }
            }
            for (int i = 0; i < _rs.Count; i++)
            {
                ElR r = _rs[i];
                SchematicComponent c = r.Comp;
                if (c == null || c.Burned || c.RatedPowerW <= 0.0)
                    continue;
                // Round-26: an ideal INSTRUMENT never burns — the
                // ammeter's 1 mΩ shunt is a meter, not a load (his
                // live run: ammeters burned at 10 A because the
                // default 0.25 W rating applied to the shunt).
                if (c.PartId == "ammeter" || c.PartId == "voltmeter"
                    || ProbeChannelIndex(c.PartId) >= 0)
                    continue;
                // Round-61: a diode's bulk-Rs element shares the
                // diode component — its heat/burn verdict belongs
                // to the diode law above (junction + Rs power
                // together), never to this resistor loop.
                if (c.IsDiode) continue;
                if (r.Ohm <= 0.0) continue;
                double dv = Volts(r.A) - Volts(r.B);
                // Round-27: fuse-style burn power. The raw crest is
                // instant power; a real body averages it over tens of
                // milliseconds, so an AC sine judged on its CREST
                // burned a 1/4 W part twice per cycle while the true
                // average was legal. The 20 ms average keeps DC
                // burns inside the self-test's Step(0.01)x2 and
                // Step(0.5) windows and makes AC honest: burn only
                // when the WAVEFORM's average exceeds the rating.
                double pInst;
                if (c.IsVaristor)
                {
                    // Run-14: the disc's real dissipation is V·i of
                    // the clamp curve, not V²/R of the nominal
                    // pre-clamp ohm — sustained overvoltage past the
                    // continuous rating cooks it (the EMA/hold law
                    // below decides, spikes pass, as ever).
                    double iMov, gMov;
                    MovCurrentG(c, dv, out iMov, out gMov);
                    pInst = Math.Abs(dv * iMov);
                }
                else
                {
                    // Round-61: the HOT resistance — the same
                    // ResEffectiveOhm the stamp and the thermal
                    // state use. A hot NTC (R collapsed) really
                    // dissipates dv²/R_hot; a PTC/TCR-positive film
                    // really dissipates less. Judging burns on the
                    // cold nameplate misjudged both ways.
                    pInst = dv * dv / ResEffectiveOhm(r);
                }
                // Round-28 spike/sustained law (the owner's brief):
                // every part has an INSTANTANEOUS catastrophic
                // threshold, but the RATING burns only on SUSTAINED
                // over-power — spikes, HF noise and one-sub-step
                // glitches must never cook a healthy part, while a
                // genuine continuous excess must.
                //
                // * alternating (voltage flipped sign recently): a
                //   20 ms average — a sine's crest is 2x its mean,
                //   so the average is what the body feels;
                // * steady DC: a 5 ms average — short enough that a
                //   marginal DC excess (the BJT burn fixtures) still
                //   burns inside its Step windows;
                // * HOLD: the average must stay over the rating for
                //   10 ms — one sub-step of glitch resets it to zero;
                // * 1000x rating in ONE instant = arcing-class
                //   catastrophe — burns immediately, no hold.
                double sign = dv > 0.0 ? 1.0 : (dv < 0.0 ? -1.0 : 0.0);
                if (sign != 0.0)
                {
                    if (r.LastDvSign != 0.0 && sign != r.LastDvSign)
                    {
                        r.LastFlipT = TimeSeconds;
                        r.Flipped = true;
                    }
                    r.LastDvSign = sign;
                }
                // Round-82: switching-aware alternating detection and tau
                double tau = GetSwitchingAwareTau(h, c.RatedPowerW > 1.0 ? 1e5 : 1e3);
                bool alternating = r.Flipped && TimeSeconds - r.LastFlipT < tau * 10.0;
                double blend = h / tau;
                if (blend > 1.0) blend = 1.0;
                if (blend < 0.0) blend = 0.0;
                r.AvgW += (pInst - r.AvgW) * blend;
                double tol = c.TolerancePercent;
                if (double.IsNaN(tol) || tol < 0.0) tol = 0.0;
                if (tol > 100.0) tol = 100.0;
                double limit = c.RatedPowerW * (1.0 - tol / 100.0);
                // Round-30: a switch's contact never burns as a
                // body — its failure law is the weld/arc state
                // machine above (the contact R is milliohms, so
                // the resistor law would be meaningless anyway).
                // Round-82: 1000x instantaneous threshold requires sustained overpower.
                bool instBurned = !c.IsSwitch && pInst > limit * 1000.0;
                bool burned = false;
                if (!c.IsSwitch && r.AvgW > limit)
                {
                    r.HoldS += h;
                    if (r.HoldS >= 0.010) burned = true;
                }
                else r.HoldS = 0.0;
                if (instBurned)
                {
                    r.InstHoldS += h;
                    if (r.InstHoldS >= 0.010) burned = true;
                }
                else r.InstHoldS = 0.0;
                if (burned)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                }
            }
            for (int i = 0; i < _qs.Count; i++)
            {
                // Round-23: the transistor burns on Vce·Ic over its
                // rating (same tolerance-derated threshold law).
                ElQ q = _qs[i];
                SchematicComponent c = q.Comp;
                if (c == null || c.Burned || c.RatedPowerW <= 0.0)
                    continue;
                double vce = Volts(q.C) - Volts(q.E);
                double p = Math.Abs(vce * q.IcLast);
                double tol = c.TolerancePercent;
                if (double.IsNaN(tol) || tol < 0.0) tol = 0.0;
                if (tol > 100.0) tol = 100.0;
                double limit = c.RatedPowerW * (1.0 - tol / 100.0);
                // Round-65.2: the junction-temperature trip reads
                // the body state; the power trip judges only a
                // converged operating point.
                if ((c.BjtTjMaxC > 0.0
                        && c.ThermalTempC > c.BjtTjMaxC)
                    || (_marchConv && p > limit))
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                }
            }
            for (int i = 0; i < _ms.Count; i++)
            {
                // Round-65: the MOSFET burns on |Vds·Id| over its
                // rating, same tolerance-derated law as Q and R.
                ElM m = _ms[i];
                SchematicComponent c = m.Comp;
                if (c == null || c.Burned || c.RatedPowerW <= 0.0)
                    continue;
                double vds = Volts(m.D) - Volts(m.S);
                double p = Math.Abs(vds * m.IdLast);
                double tol = c.TolerancePercent;
                if (double.IsNaN(tol) || tol < 0.0) tol = 0.0;
                if (tol > 100.0) tol = 100.0;
                double limit = c.RatedPowerW * (1.0 - tol / 100.0);
                // Round-65.2: junction-temperature trip (above),
                // power trip on converged points only.
                if ((c.MosTjMaxC > 0.0
                        && c.ThermalTempC > c.MosTjMaxC)
                    || (_marchConv && p > limit))
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                }
            }
            // Round-66: the IGBT burns on the MOSFET law —
            // |VCE*IC| over the derated rating on converged
            // points, plus the junction-temperature trip.
            for (int i = 0; i < _gs.Count; i++)
            {
                ElG g = _gs[i];
                SchematicComponent c = g.Comp;
                if (c == null || c.Burned || c.RatedPowerW <= 0.0)
                    continue;
                double vce = Volts(g.C) - Volts(g.E);
                double p = Math.Abs(vce * g.IcLast);
                double tol = c.TolerancePercent;
                if (double.IsNaN(tol) || tol < 0.0) tol = 0.0;
                if (tol > 100.0) tol = 100.0;
                double limit = c.RatedPowerW * (1.0 - tol / 100.0);
                if ((c.IgTjMaxC > 0.0
                        && c.ThermalTempC > c.IgTjMaxC)
                    || (_marchConv && p > limit))
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                }
            }
            // Round-66: the TRIAC — main-terminal power on
            // converged points + the Tj trip, and the gate
            // overdrive trip |Ig| > IGM (a shorted gate supply
            // cooks the gate junction in one sub-step).
            for (int i = 0; i < _ts.Count; i++)
            {
                ElT t = _ts[i];
                SchematicComponent c = t.Comp;
                if (c == null || c.Burned)
                    continue;
                double vak = Volts(t.A) - Volts(t.K);
                double vg = Volts(t.G) - Volts(t.K);
                double igNow, ggNow;
                TriacGate(c, vg, out igNow, out ggNow);
                double p = Math.Abs(vak * t.ItLast);
                double tol = c.TolerancePercent;
                if (double.IsNaN(tol) || tol < 0.0) tol = 0.0;
                if (tol > 100.0) tol = 100.0;
                double limit = c.RatedPowerW > 0.0
                    ? c.RatedPowerW * (1.0 - tol / 100.0) : 0.0;
                bool gateBurn = c.TriIgmA > 0.0
                    && Math.Abs(igNow) > c.TriIgmA;
                if (gateBurn
                    || (c.TriTjMaxC > 0.0
                        && c.ThermalTempC > c.TriTjMaxC)
                    || (_marchConv && limit > 0.0 && p > limit))
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                }
            }
            // Round-66: the DIAC — the diode's pulse law verbatim
            // (20 ms EMA + 10 ms hold on average power, instant
            // 1000x, gross 50x current): a discharge pulse reads
            // ~5 W instant against a ~6 mW average, so the
            // transistor instant law would false-burn every firing.
            for (int i = 0; i < _xs.Count; i++)
            {
                ElX x = _xs[i];
                SchematicComponent c = x.Comp;
                if (c == null || c.Burned)
                    continue;
                double v = Volts(x.A) - Volts(x.K);
                double pInst = Math.Abs(x.ItLast * v);
                double limit = c.DiacPowerW;
                if (limit > 0.0)
                {
                    double tau = 0.020;
                    double alpha = h > 0.0 && h < tau ? h / tau : 1.0;
                    x.AvgW += (pInst - x.AvgW) * alpha;
                    if (x.AvgW > limit)
                    {
                        x.HoldS += h;
                        if (x.HoldS >= 0.010)
                        {
                            c.Burned = true;
                            _pendingBurned.Add(c.Id);
                            continue;
                        }
                    }
                    else
                    {
                        x.HoldS = 0.0;
                    }
                    if (pInst > limit * 1000.0)
                    {
                        c.Burned = true;
                        _pendingBurned.Add(c.Id);
                        continue;
                    }
                }
                if (c.DiacMaxCurrentA > 0.0
                    && Math.Abs(x.ItLast) > c.DiacMaxCurrentA * 50.0)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                }
            }
            // Round-66: the lamp burns by MELT in the thermal
            // advance (sustained >= LampMeltK) — no power law here
            // (its rated dissipation IS its operating point).
            for (int i = 0; i < _ls.Count; i++)
            {
                // Round-25: the winding fails OPEN when its enamel
                // overheats — the heat comes from i²·DCR (with the
                // copper tempco) in AdvanceComponentThermals, so the
                // burn is earned by the run, not by a timer.
                ElL l = _ls[i];
                SchematicComponent lc = l.Comp;
                if (lc == null || lc.Burned) continue;
                if (lc.ThermalTempC > lc.IndMaxTempC)
                {
                    lc.Burned = true;
                    _pendingBurned.Add(lc.Id);
                }
            }
        }

        /// <summary>Parts that burned since the last call (consumed
        /// once — the window reports it; the sheet state is already
        /// authoritative for the solver).</summary>
        public List<string> TakeBurnedParts()
        {
            var burned = new List<string>();
            for (int i = 0; i < _pendingBurned.Count; i++)
                burned.Add(_pendingBurned[i]);
            _pendingBurned.Clear();
            return burned;
        }

        /// <summary>Round-21: the hottest LIVE wire edge in °C — the
        /// runtime temperature readout the owner wants in view.</summary>
        public double MaxWireTemperatureC
        {
            get
            {
                double max = AmbientTemperatureC;
                if (_sheet == null) return max;
                for (int i = 0; i < _wires.Count; i++)
                {
                    WireEdge edge = _wires[i];
                    if (EdgeBroken(edge)) continue;
                    double tc = WireTemperatureC(edge);
                    if (tc > max) max = tc;
                }
                return max;
            }
        }

        /// <summary>Round-61: one junction's dissipated watts —
        /// junction i·v plus the bulk-Rs i²R (the same total the
        /// DetectBurns diode law judges). vd is the JUNCTION
        /// voltage (A→bulk node) when Rs rides a series element.</summary>
        private double DiodeDissipatedW(ElD d)
        {
            if (d == null || d.Comp == null || d.Comp.Burned)
                return 0.0;
            double vd = Volts(d.A) - Volts(d.K);
            return Math.Abs(d.IfLast * vd)
                + d.IfLast * d.IfLast
                * Math.Abs(d.Comp.DiodeRsOhm);
        }

        /// <summary>Round-61: package thermal resistance inferred
        /// from the part's own power rating — the defaults derive
        /// PD = (Tj,max − 25 °C)/RθJA, so Rθ ≈ 125/PD, clamped to
        /// the discrete-package range (15 K/W power bodies …
        /// 300 K/W signal/LED). Rating 0 (unrated) keeps the
        /// generic 60 K/W body law.</summary>
        private static double DiodeThermalRTh(SchematicComponent c)
        {
            if (c == null || c.DiodePowerW <= 0.0) return 60.0;
            double r = 125.0 / c.DiodePowerW;
            if (r < 15.0) r = 15.0;
            else if (r > 300.0) r = 300.0;
            return r;
        }

        /// <summary>Round-21 component body heat with MEMORY: first-
        /// order rise toward ambient + P·Rth (60 °C/W small body,
        /// 8 s time constant), cooling back when idle. It survives
        /// Pause (same engine) and resets with a full Stop — exactly
        /// the owner's memory contract. A burned part carries no
        /// current, so it only cools.</summary>
        private void AdvanceComponentThermals(double h)
        {
            if (_sheet == null) return;
            const double rth = 60.0;
            const double tau = 8.0;
            double step = h / tau;
            if (step > 1.0) step = 1.0;
            if (step <= 0.0) return;
            // Round-24: the capacitor's own state (charge, ESR/ESL
            // current) and its thermal memory — leakage + ESR losses
            // heat the body toward ambient + P·Rth like everything
            // else; Pause keeps it, Stop resets it.
            for (int i = 0; i < _cs.Count; i++)
            {
                ElC c = _cs[i];
                if (c.Farad <= 0.0) continue;
                SchematicComponent cc = c.Comp;
                double vab = Volts(c.A) - Volts(c.B);
                if (cc != null && cc.Burned)
                {
                    c.Iprev = 0.0;
                    c.PLast = 0.0;
                    continue;            // round-24: failed open
                }
                if (cc != null && cc.FailedShort)
                {
                    c.Vprev = vab;
                    c.Iprev = vab * 2.0;
                    c.PLast = vab * vab * 2.0;
                    continue;
                }
                double esr = cc != null ? Math.Abs(cc.CapEsrOhm) : 0.0;
                double esl = cc != null ? Math.Max(0.0, cc.CapEslH) : 0.0;
                // Round-62: the one leakage law (preset ||
                // datasheet floor || reverse-polarity climb) --
                // see CapLeakConductance.
                double leak = cc != null
                    ? CapLeakConductance(cc, Volts(c.A) - Volts(c.B),
                        c.Farad) : 0.0;
                double capF = c.Farad;
                if (cc != null && cc.CapTempcoPpm != 0.0)
                {
                    capF *= 1.0 + cc.CapTempcoPpm
                        * (cc.ThermalTempC - 25.0) * 1e-6;
                    if (capF < 1e-18) capF = 1e-18;
                }
                double lh = esl > 0.0 ? esl / h : 0.0;
                // Round-59b: the SAME TR/BE switch as the stamp —
                // one law per sub-step, never mixed.
                bool useTr = h * _maxSrcHz <= 0.125;
                double g, hist;
                if (useTr)
                {
                    g = 1.0 / (esr + lh + h / (2.0 * capF));
                    hist = c.Vprev
                        + (h / (2.0 * capF)) * c.Iprev - lh * c.Iprev;
                }
                else
                {
                    g = 1.0 / (esr + lh + h / capF);
                    hist = c.Vprev - lh * c.Iprev;
                }
                double cur = g * (vab - hist);
                // Round-25: three honest heat sources — ohmic ESR,
                // DC leakage, and the dielectric's tanδ AC loss
                // (≈ tanδ·|v·i| for a sine; 0 when tanδ is unset).
                double tand = cc != null ? Math.Abs(cc.CapTanDelta) : 0.0;
                double p = cur * cur * esr + vab * vab * leak
                    + tand * Math.Abs(vab * cur);
                c.PLast = p;
                if (cc != null && !cc.Burned)
                {
                    double target = AmbientTemperatureC + p * rth;
                    cc.ThermalTempC += (target - cc.ThermalTempC) * step;
                }
                // Round-59b: history update under the same guard;
                // c.Iprev is still the OLD current here.
                if (useTr)
                    c.Vprev += (h / (2.0 * capF)) * (cur + c.Iprev);
                else
                    c.Vprev += cur * h / capF;
                c.Iprev = cur;
            }
            for (int i = 0; i < _rs.Count; i++)
            {
                ElR er = _rs[i];
                SchematicComponent c = er.Comp;
                if (c == null || er.Ohm <= 0.0) continue;
                // Round-61: a diode's bulk-Rs element shares the
                // diode component — the diode thermal loop below
                // owns that body temperature (junction + Rs heat
                // together). Heating here on dv²/Rs alone pinned
                // every conducting diode at ambient.
                if (c.IsDiode) continue;
                // Scope probes are measurement loads, not power parts;
                // never apply the generic resistor thermal/burn law to
                // a high-voltage probe's 1 Mohm tip element.
                if (ProbeChannelIndex(c.PartId) >= 0) continue;
                // Round-86: a relay CONTACT element never takes
                // body heat either -- it shares the relay comp
                // (and its ThermalTempC) with the coil element,
                // and its Ohm=0 sentinel is the only thing that
                // kept dv^2/R_eff (floored at 1e-12!) from cooking
                // the comp at first pull-in under load (owner's
                // KREL instant-burn report). The contact's failure
                // law is weld/arc-class, never body temperature.
                if (er.RelayContact) continue;
                // Round-33 (the owner's2300 °C open-switch runaway):
                // an OPEN switch contact carries no current — but
                // the old law heated it on dv²/R with the FULL
                // open-circuit voltage across the CLOSED contact
                // resistance (megawatts toward a2000 °C target).
                // Open = no I²R; it just cools toward ambient.
                if (c.IsSwitch)
                {
                    // Round-67 fix: a contact never takes body heat.
                    // Round-33 cooled the OPEN gap; the closed
                    // fall-through below read dv^2/R from the
                    // PREVIOUS solve — on the make sub-step that is
                    // the full open-gap voltage (10 V -> 100 kW into
                    // the 1 mOhm element), and the round-67 thermal
                    // trip turned it into a one-sub-step burn: the
                    // contact silenced itself in the stamp forever
                    // (owner gate: 12 switch checks). The contact's
                    // failure law is weld/arc, never body
                    // temperature — cool to ambient, closed or open.
                    er.IPrev = 0.0;
                    c.ThermalTempC += (AmbientTemperatureC
                        - c.ThermalTempC) * step;
                    continue;
                }
                double dv = Volts(er.A) - Volts(er.B);
                // Round-29: the HOT value, the same helper the stamp
                // uses — IPrev and the dissipation both follow the
                // body's temperature (P = V²/R falls as the film
                // heats; the companion history stays consistent with
                // the conductance the matrix actually saw).
                double rEff = ResEffectiveOhm(er);
                // Round-23: branch history for the series-L companion
                // (updated with the fresh solve every sub-step).
                double lh = er.LsH > 0.0 ? er.LsH / h : 0.0;
                double p;
                if (c.IsVaristor)
                {
                    // Run-14: the MOV carries the SAME nonlinear law
                    // the stamp used — branch current and heat are
                    // V·i of the ZnO curve, not V²/R of the nominal
                    // pre-clamp resistance (470 kΩ would report
                    // microwatts while the disc clamps amps).
                    double iMov, gMov;
                    MovCurrentG(c, dv, out iMov, out gMov);
                    er.IPrev = iMov;
                    p = c.Burned ? 0.0 : Math.Abs(dv * iMov);
                }
                else
                {
                    // Backward-Euler series companion: the stamp uses
                    // i = (v + (L/h)·Iprevious) / (R + L/h).  Updating
                    // Iprev with v/(R+L/h) dropped the history term and
                    // made a limited source and its series ammeter disagree
                    // (the solved loop carried 5 A while the meter read
                    // 5.625 A).  Keep the old current on the right-hand
                    // side, exactly as in Stamp's companion equation.
                    er.IPrev = (dv + lh * er.IPrev) / (rEff + lh);
                    p = c.Burned ? 0.0 : dv * dv / rEff;
                }
                // Round-67: rating-scaled body law (see ResRthCW).
                // Varistors keep the fixed disc law; meters never
                // thermally burn (round-26 instrument immunity).
                // Round-67 fix: the law constants are CACHED per
                // element (recomputed only when a rating input
                // moves) — this block runs every sub-step.
                double rthR = rth;
                double stepR = step;
                bool isMeter = false;
                if (!c.IsVaristor)
                {
                    if (!er.ThLawInit
                        || er.ThLawPr != c.RatedPowerW
                        || er.ThLawSetRth != c.ResRthCW
                        || er.ThLawSetTau != c.ResTauS)
                    {
                        er.ThLawInit = true;
                        er.ThLawPr = c.RatedPowerW;
                        er.ThLawSetRth = c.ResRthCW;
                        er.ThLawSetTau = c.ResTauS;
                        er.ThIsMeter = c.PartId == "ammeter"
                            || c.PartId == "voltmeter";
                        double prL = c.RatedPowerW;
                        double rthL = rth;
                        if (c.ResRthCW > 0.0) rthL = c.ResRthCW;
                        else if (prL > 0.0)
                        {
                            rthL = 130.0 / prL;
                            // Round-67 final: the clamp floor is a
                            // numeric guard only (0.1) — a 2.0 floor
                            // broke the 130 K-at-rating law above
                            // 65 W (the IGB example's 500 W load
                            // resistor thermally burned at its own
                            // datasheet point after ~2 min).
                            if (rthL < 0.1) rthL = 0.1;
                            if (rthL > 800.0) rthL = 800.0;
                        }
                        double tauL = c.ResTauS > 0.0 ? c.ResTauS
                            : (prL > 0.0
                                ? 8.0 * Math.Sqrt(prL / 0.25) : tau);
                        if (tauL < 2.0) tauL = 2.0;
                        if (tauL > 120.0) tauL = 120.0;
                        er.ThRth = rthL;
                        er.ThTau = tauL;
                    }
                    isMeter = er.ThIsMeter;
                    if (!isMeter)
                    {
                        rthR = er.ThRth;
                        stepR = h / er.ThTau;
                        if (stepR > 1.0) stepR = 1.0;
                        if (stepR < 0.0) stepR = 0.0;
                    }
                }
                double target = AmbientTemperatureC + p * rthR;
                c.ThermalTempC += (target - c.ThermalTempC) * stepR;
                if (!c.IsVaristor && !isMeter && !c.Burned)
                {
                    double tMax = c.ResMaxTempC > 0.0
                        ? c.ResMaxTempC : 350.0;
                    if (c.ThermalTempC > tMax)
                    {
                        c.Burned = true;
                        _pendingBurned.Add(c.Id);
                    }
                }
            }
            // Round-61: the diode's OWN body heat. StampDiode has
            // always READ ThermalTempC (Is(T), Vf tempco, knee
            // tempco, leakage law) but nothing ever wrote it — a
            // conducting diode stayed at ambient forever, so the
            // electrothermal loop never closed. Same first-order
            // τ = 8 s lump as every other body; Rθ comes from the
            // part's own rating (PD = (Tj,max−25)/RθJA is how the
            // defaults were derived — 125/PD clamped to the
            // discrete-package range), and a bridge aggregates its
            // four junctions into ONE package temperature (two legs
            // share the case, hence the /2 on Rθ).
            for (int i = 0; i < _ds.Count; i++)
            {
                ElD d = _ds[i];
                SchematicComponent c = d.Comp;
                if (c == null) continue;
                if (string.Equals(c.DiodeKind, "bridge",
                        StringComparison.Ordinal))
                {
                    bool seen = false;
                    for (int j = 0; j < i; j++)
                        if (_ds[j].Comp == c) { seen = true; break; }
                    if (seen) continue;
                    double pTot = 0.0;
                    for (int j = 0; j < _ds.Count; j++)
                        if (_ds[j].Comp == c)
                            pTot += DiodeDissipatedW(_ds[j]);
                    double targetB = AmbientTemperatureC
                        + pTot * DiodeThermalRTh(c) * 0.5;
                    c.ThermalTempC += (targetB - c.ThermalTempC)
                        * step;
                    continue;
                }
                double pD = c.Burned ? 0.0 : DiodeDissipatedW(d);
                double targetD = AmbientTemperatureC
                    + pD * DiodeThermalRTh(c);
                c.ThermalTempC += (targetD - c.ThermalTempC) * step;
            }
            for (int i = 0; i < _qs.Count; i++)
            {
                // Round-23: a transistor dissipates Vce·Ic — the same
                // Rth/τ body-heat law the resistors use.
                // Round-65.2: per-part junction Rth, and only a
                // converged march heats the part (a non-converged
                // stamp carries transient currents, not physics).
                ElQ q = _qs[i];
                SchematicComponent c = q.Comp;
                if (c == null) continue;
                double p = (c.Burned || !_marchConv) ? 0.0
                    : Math.Abs((Volts(q.C) - Volts(q.E)) * q.IcLast);
                double rthQ = c.BjtRthCW > 0.0 ? c.BjtRthCW : rth;
                double target = AmbientTemperatureC + p * rthQ;
                c.ThermalTempC += (target - c.ThermalTempC) * step;
            }
            for (int i = 0; i < _ms.Count; i++)
            {
                // Round-65.2: the MOSFET dissipates |Vds·Id| into
                // its own junction thermal law (per-part Rth),
                // the mirror of the BJT branch above.
                ElM m = _ms[i];
                SchematicComponent c = m.Comp;
                if (c == null) continue;
                double p = (c.Burned || !_marchConv) ? 0.0
                    : Math.Abs((Volts(m.D) - Volts(m.S)) * m.IdLast);
                double rthM = c.MosRthCW > 0.0 ? c.MosRthCW : rth;
                double target = AmbientTemperatureC + p * rthM;
                c.ThermalTempC += (target - c.ThermalTempC) * step;
            }
            // Round-66: the IGBT/TRIAC junction bodies — the
            // MOSFET law (per-part Rth, converged points only).
            for (int i = 0; i < _gs.Count; i++)
            {
                ElG g = _gs[i];
                SchematicComponent c = g.Comp;
                if (c == null) continue;
                double p = (c.Burned || !_marchConv) ? 0.0
                    : Math.Abs((Volts(g.C) - Volts(g.E)) * g.IcLast);
                double rthG = c.IgRthCW > 0.0 ? c.IgRthCW : rth;
                double target = AmbientTemperatureC + p * rthG;
                c.ThermalTempC += (target - c.ThermalTempC) * step;
            }
            for (int i = 0; i < _ts.Count; i++)
            {
                ElT t = _ts[i];
                SchematicComponent c = t.Comp;
                if (c == null) continue;
                double p = (c.Burned || !_marchConv) ? 0.0
                    : Math.Abs((Volts(t.A) - Volts(t.K)) * t.ItLast);
                double rthT = c.TriRthCW > 0.0 ? c.TriRthCW : rth;
                double target = AmbientTemperatureC + p * rthT;
                c.ThermalTempC += (target - c.ThermalTempC) * step;
            }
            // Round-66: the DIAC body — the diode's Rth law on
            // its committed pulse average (the pulses heat the
            // body negligibly, which is the truth of the part).
            for (int i = 0; i < _xs.Count; i++)
            {
                ElX x = _xs[i];
                SchematicComponent c = x.Comp;
                if (c == null) continue;
                double p = c.Burned ? 0.0
                    : Math.Abs((Volts(x.A) - Volts(x.K)) * x.ItLast);
                double rthX = c.DiacPowerW > 0.0
                    ? Math.Min(300.0,
                        Math.Max(15.0, 125.0 / c.DiacPowerW))
                    : 250.0;
                double target = AmbientTemperatureC + p * rthX;
                c.ThermalTempC += (target - c.ThermalTempC) * step;
            }
            // Round-66: the filament — the mirror thermal law
            // verbatim. Cth is sized so the loss curve
            // Pl = Pr*(T^4-Tamb^4)/(Trated^4-Tamb^4) passes through
            // the rated point with time constant TauS there;
            // the electrical input Pe = V^2/R(T) is re-evaluated
            // per internal slice (sub-step <= tau/50, capped) at
            // the COMMITTED terminal voltage. Glow =
            // (T^4-Tamb^4)/(Trated^4-Tamb^4); sustained at/above
            // MeltK for 30 ms the filament melts open (Burned)
            // and cools dark.
            for (int i = 0; i < _lamps.Count; i++)
            {
                ElLamp l = _lamps[i];
                SchematicComponent c = l.Comp;
                if (c == null) continue;
                double v = Volts(l.A) - Volts(l.B);
                double tauL = c.LampTauS > 0.0 ? c.LampTauS : 0.08;
                double tK = c.ThermalTempC;
                if (tK < 150.0) tK = 298.15;
                if (c.Burned)
                {
                    tK += (298.15 - tK) * Math.Min(1.0, h / tauL);
                    c.ThermalTempC = tK;
                    c.DiodeLight = 0.0;
                    continue;
                }
                double trat = c.LampTratedK > 0.0
                    ? c.LampTratedK : 2700.0;
                double prat = c.LampPratedW > 0.0
                    ? c.LampPratedW : 21.0;
                double tamb4 = Math.Pow(298.15, 4.0);
                double denom = Math.Pow(trat, 4.0) - tamb4;
                double cth = denom > 0.0
                    ? tauL * prat * 4.0 * Math.Pow(trat, 3.0) / denom
                    : 0.0;
                c.ThermalTempC = tK;
                if (cth > 0.0 && h > 0.0 && denom > 0.0)
                {
                    double sub = Math.Min(h, tauL / 50.0);
                    int nsub = sub > 0.0
                        ? (int)Math.Ceiling(h / sub) : 1;
                    if (nsub > 4000) nsub = 4000;
                    if (nsub < 1) nsub = 1;
                    double dts = h / nsub;
                    for (int ns = 0; ns < nsub; ns++)
                    {
                        double tNow = c.ThermalTempC;
                        double pe = v * v / LampResistance(c);
                        double pl = prat
                            * (Math.Pow(tNow, 4.0) - tamb4) / denom;
                        double tn = tNow + dts * (pe - pl) / cth;
                        if (tn < 200.0) tn = 200.0;
                        else if (tn > 6000.0) tn = 6000.0;
                        c.ThermalTempC = tn;
                    }
                    tK = c.ThermalTempC;
                }
                double glow = denom > 0.0
                    ? (Math.Pow(tK, 4.0) - tamb4) / denom : 0.0;
                c.DiodeLight = glow > 0.0 ? glow : 0.0;
                double meltK = c.LampMeltK > 0.0
                    ? c.LampMeltK : 3400.0;
                if (tK >= meltK)
                {
                    l.MeltS += h;
                    if (l.MeltS >= 0.03)
                    {
                        c.Burned = true;
                        c.DiodeLight = 0.0;
                        _pendingBurned.Add(c.Id);
                    }
                }
                else
                {
                    l.MeltS = 0.0;
                }
            }
            // Round-69: the fuse element — first-order element
            // temperature toward Tamb + dT_rated·(I/In)^2 at the
            // committed current, sub-stepped at tau/40 (the lamp
            // slice). The rated rise and the time constant are
            // the IEC 60127 bands: fast F (dT 150 K, tau0 0.9 s)
            // and slow T (dT 140 K, tau0 12 s), tau scaling as
            // In^0.35 with frame size — python-mirrored against
            // the standard's melting windows (docs/power-lab-r69.md).
            // At/above FuseMeltC the element melts OPEN (Burned).
            for (int i = 0; i < _fuses.Count; i++)
            {
                ElFuse f = _fuses[i];
                SchematicComponent c = f.Comp;
                if (c == null) continue;
                if (c.Burned)
                {
                    c.ThermalTempC += (AmbientTemperatureC
                        - c.ThermalTempC) * Math.Min(1.0, h / 2.0);
                    continue;
                }
                double inn = c.FuseInA > 0.0 ? c.FuseInA : 1.0;
                double dTr = c.FuseSlowBlow ? 140.0 : 150.0;
                double tauF = (c.FuseSlowBlow ? 12.0 : 0.9)
                    * Math.Pow(inn, 0.35);
                double ratio = Math.Abs(f.ItLast) / inn;
                double tss = AmbientTemperatureC + dTr * ratio * ratio;
                double sub = Math.Min(h, tauF / 40.0);
                int nsub = sub > 0.0 ? (int)Math.Ceiling(h / sub) : 1;
                if (nsub > 2000) nsub = 2000;
                if (nsub < 1) nsub = 1;
                double dts = h / nsub;
                for (int ns = 0; ns < nsub; ns++)
                {
                    double tn = c.ThermalTempC
                        + (tss - c.ThermalTempC) * (dts / tauF);
                    c.ThermalTempC = tn;
                }
                double meltC = c.FuseMeltC > 0.0 ? c.FuseMeltC : 300.0;
                if (c.ThermalTempC >= meltC)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                    f.ItLast = 0.0;
                }
            }
            // Round-69: transformer winding + core heating —
            // I1²R1hot + I2²R2hot + Vm²/Rc into the frame's
            // Rth at the 120 s body time constant (the inductor
            // law). At the insulation-class ceiling the winding
            // fails open; the target is capped just past the
            // ceiling so the readback stays sane.
            for (int i = 0; i < _xfs.Count; i++)
            {
                ElXf x = _xfs[i];
                SchematicComponent c = x.Comp;
                if (c == null || c.Burned) continue;
                double p = x.I1Last * x.I1Last * XfDcrHot(c.XfR1Ohm, c)
                    + x.I2Last * x.I2Last * XfDcrHot(c.XfR2Ohm, c)
                    + (c.XfRcOhm > 0.0 && c.XfRcOhm < 1e11
                        ? x.VmLast * x.VmLast / c.XfRcOhm : 0.0);
                double rthX = c.XfRthCW > 0.0 ? c.XfRthCW : 30.0;
                double ceil = c.XfMaxTempC > 0.0 ? c.XfMaxTempC : 200.0;
                double target = AmbientTemperatureC + p * rthX;
                double capT = ceil + 100.0;
                if (target > capT) target = capT;
                double stX = h / 120.0;
                if (stX > 1.0) stX = 1.0;
                if (stX <= 0.0) stX = 0.0;
                c.ThermalTempC += (target - c.ThermalTempC) * stX;
                if (c.XfMaxTempC > 0.0
                    && c.ThermalTempC >= c.XfMaxTempC)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                }
            }
                        AdvanceRegThermals(h);
for (int i = 0; i < _ls.Count; i++)
            {
                // Round-25: the winding heats on i²·DCR — copper's
                // +3900 ppm/°C makes DCR grow with heat (the real
                // positive feedback of a coil), same Rth/τ law.
                ElL l = _ls[i];
                SchematicComponent lc = l.Comp;
                if (lc == null || l.Henry <= 0.0 || lc.IsRelay) continue;
                // A relay's series coil R already owns its body heat;
                // heating the companion L as well would count the same
                // copper loss twice.  Other inductor families use the
                // hot-DCR law below.
                // Round-64: the one hot-DCR law (turn-scaled) --
                // the heat the matrix saw is the heat the body feels.
                double dcrT = IndDcrHot(l);
                double p = lc.Burned
                    ? 0.0 : l.Iprev * l.Iprev * dcrT;
                double target = AmbientTemperatureC + p * rth;
                lc.ThermalTempC += (target - lc.ThermalTempC) * step;
            }
        }

        private WireEdge FindWire(string wireId)
        {
            for (int i = 0; i < _wires.Count; i++)
                if (_wires[i].WireId == wireId) return _wires[i];
            return null;
        }

        // -------------------------------------------- cycle skip
        //
        // Round-63 (the owner's compensation brief): at 100 kHz+
        // the honest march (h = T/12.5 at best) runs the sim clock
        // at h/cost -- ~0.1x at 1 MHz -- and the x10/x100/x1000
        // speed buttons only grew the wall debt: same steps per
        // wall second, same h, so the SIM rate never moved. The
        // lawful way out for a PERIODIC bench is the one every
        // PSS/envelope solver takes: once the fast state repeats
        // at the same phase (periodicity VERIFIED over a marched
        // span, drift-budgeted), whole periods can be skipped --
        // the fast state is unchanged by construction, the slow
        // bodies (thermal tau 8 s, burn EMAs, wire stress) are
        // integrated analytically over the skipped span from the
        // span's own measured means/crests, and the probe trace
        // replays the verified span. "What happens in 10 minutes"
        // becomes a jump, not 60M sub-steps. Anything unverified
        // (envelope still moving, clips breaking the stride, a
        // burn/melt inside the span, switches, varistors, bursts,
        // sweeps, noise, multi-tone) simply never jumps -- the
        // legacy partial-advance law owns those benches exactly
        // as before.

        /// <summary>Round-63: decide whether THIS Step may skip
        /// whole source periods, and find the stride: L sub-steps
        /// spanning exactly m periods (m = 1..4) on the planned
        /// uniform grid h. Eligibility is deliberately narrow --
        /// every AC source a plain periodic kind (sine/square/
        /// triangle/sawtooth) at ONE common frequency (the live
        /// frequency, variables excluded), no switch (bounce is
        /// stochastic), no varistor (its burn mean needs the MOV
        /// law), no already-hot wire (melt timing belongs to the
        /// marched cadence).</summary>
        private void SkipArm(double dtReq, double hPlan, int stepsPlan,
            bool allow, bool countStickyMiss = true)
        {
            _skipArmed = false;
            LastStepCycleSkipArmed = false;
            LastSkipSpanSeconds = 0.0;
            _skipReplayLeft = 400000L;
            _skipHasSnap = false;
            _skipSpanCount = 0;
            _skipSpanInvalid = false;
            _skipSnapH = 0.0;
            // Round-63.3 sticky accounting: a Step that armed
            // but never jumped counts a miss (3 misses or a
            // frequency change drop the sticky mode). The
            // re-arm after a bootstrap snap in Step passes
            // countStickyMiss=false so one Step counts once.
            if (countStickyMiss)
            {
                if (_skipSticky)
                {
                    if (_skipJumpedLastStep) _skipMiss = 0;
                    else if (++_skipMiss >= 3)
                    {
                        _skipSticky = false;
                        _skipStickySpan = 0.0;
                        _skipStickyFreq = 0.0;
                        _skipMiss = 0;
                    }
                }
                _skipJumpedLastStep = false;
            }
            // Round-66: the cycle-skip snapshot predates the
            // latch/filament state — a skipped span cannot carry
            // a TRIAC latch, a DIAC discharge train, an IGBT
            // junction-charge history or a filament temperature,
            // so any new-family element denies the skip (reason 5,
            // the same class as a switch sheet).
            bool hasSwReg = false;
            bool hasPwmDisallow = false;
            for (int ri = 0; ri < _regs.Count; ri++)
            {
                SchematicComponent rcx = _regs[ri].Comp;
                if (rcx == null) continue;
                if (rcx.RegTopologyClass == 2
                    || rcx.RegTopologyClass == 3
                    || rcx.RegTopologyClass == 10)
                    hasSwReg = true;
                // Classes 4/7/9 stamp averaged laws whose internal
                // timers the boundary snapshot does not carry --
                // they keep the AC-source skip only, never the
                // PWM-grid skip below.
                else if (rcx.RegTopologyClass == 4
                    || rcx.RegTopologyClass == 7
                    || rcx.RegTopologyClass == 9)
                    hasPwmDisallow = true;
            }
            if (!allow || _sheet == null || _sheetHasSwitch
                || _gs.Count > 0 || _ts.Count > 0 || _xs.Count > 0
                || _lamps.Count > 0 || _rls.Count > 0)
            {
                LastSkipDenyReason = 5;
                return;
            }
            if (!(hPlan > 0.0) || stepsPlan < 1024)
            {
                LastSkipDenyReason = 6;
                return;
            }
            double f0 = 0.0;
            for (int i = 0; i < _vs.Count; i++)
            {
                ElV v = _vs[i];
                double f = LiveFreq(v);
                if (f <= 0.0) continue;
                if (v.Wave < 1 || v.Wave > 4
                    || (v.Comp != null && v.Comp.SourceVariable)
                    || v.NoiseRms > 1e-12 || v.RippleVpp > 0.0)
                {
                    LastSkipDenyReason = 5;
                    return;
                }
                if (f0 == 0.0) f0 = f;
                else if (Math.Abs(f - f0) > 1e-9 * f0)
                {
                    LastSkipDenyReason = 5;
                    return;
                }
            }
            for (int i = 0; i < _is.Count; i++)
            {
                ElI s = _is[i];
                double f = LiveFreq(s);
                if (f <= 0.0) continue;
                if (s.Wave < 1 || s.Wave > 4
                    || (s.Comp != null && s.Comp.SourceVariable)
                    || s.NoiseRms > 1e-12 || s.RippleVpp > 0.0)
                {
                    LastSkipDenyReason = 5;
                    return;
                }
                if (f0 == 0.0) f0 = f;
                else if (Math.Abs(f - f0) > 1e-9 * f0)
                {
                    LastSkipDenyReason = 5;
                    return;
                }
            }
            if (f0 <= 0.0)
            {
                // Round-86 (owner 2026-12-30): a DC-fed PWM bench
                // skips on the REGULATOR's oscillator instead of a
                // source period. Every switching example (LM2576 /
                // LM2596 / MC34063 / MT3608 / UC3843, 40 kHz --
                // 1.2 MHz) was denied reason 5 here and crawled at
                // ms-scale while the speed buttons only grew servo
                // debt -- the owner's "speed coefficient has no
                // effect". The span stays whole oscillator periods
                // (Phase-aligned by construction), and SkipDrift
                // now judges the reg control state, so a settling
                // loop is marched, never jumped.
                if (!hasSwReg || hasPwmDisallow)
                {
                    LastSkipDenyReason = 5;
                    return;
                }
                for (int i = 0; i < _vs.Count; i++)
                {
                    ElV v = _vs[i];
                    if (v.Wave != 0
                        || (v.Comp != null && v.Comp.SourceVariable)
                        || v.NoiseRms > 1e-12 || v.RippleVpp > 0.0)
                    {
                        LastSkipDenyReason = 5;
                        return;
                    }
                }
                for (int i = 0; i < _is.Count; i++)
                {
                    ElI s = _is[i];
                    if (s.Wave != 0
                        || (s.Comp != null && s.Comp.SourceVariable)
                        || s.NoiseRms > 1e-12 || s.RippleVpp > 0.0)
                    {
                        LastSkipDenyReason = 5;
                        return;
                    }
                }
                double fr = 0.0;
                for (int ri2 = 0; ri2 < _regs.Count; ri2++)
                {
                    ElReg rr = _regs[ri2];
                    SchematicComponent rc = rr.Comp;
                    if (rc == null || rc.Burned
                        || rc.RegFswHz <= 0.0) continue;
                    if (rc.RegTopologyClass != 2
                        && rc.RegTopologyClass != 3
                        && rc.RegTopologyClass != 10) continue;
                    if (rc.RegVdmaxV > 0.0
                        && Volts(rr.In) - Volts(rr.Gnd)
                            > rc.RegVdmaxV)
                    {
                        // Abs-max puncture pending: the march
                        // must judge the 10 ms hold itself.
                        LastSkipDenyReason = 5;
                        return;
                    }
                    double fs2 = rr.FreqScale;
                    if (fs2 < 0.05) fs2 = 0.05;
                    else if (fs2 > 1.0) fs2 = 1.0;
                    double f2 = rc.RegFswHz * fs2;
                    if (f2 <= 0.0) continue;
                    if (fr == 0.0) fr = f2;
                    else if (Math.Abs(f2 - fr) > 1e-9 * fr)
                    {
                        LastSkipDenyReason = 5;
                        return;
                    }
                }
                if (fr <= 0.0)
                {
                    LastSkipDenyReason = 5;
                    return;
                }
                f0 = fr;
            }
            else if (hasSwReg)
            {
                // AC source under a live PWM oscillator: the two
                // grids are incommensurate in general -- keep the
                // old denial (reason 5).
                LastSkipDenyReason = 5;
                return;
            }
            if (_skipSticky
                && Math.Abs(f0 - _skipStickyFreq)
                    > 1e-9 * _skipStickyFreq)
            {
                // The bench changed frequency -- the sticky
                // span belongs to the old grid.
                _skipSticky = false;
                _skipStickySpan = 0.0;
                _skipStickyFreq = 0.0;
                _skipMiss = 0;
            }
            for (int i = 0; i < _rs.Count; i++)
            {
                if (_rs[i].Comp != null && _rs[i].Comp.IsVaristor)
                {
                    LastSkipDenyReason = 5;
                    return;
                }
            }
            if (_sheetWires != null)
            {
                for (int i = 0; i < _sheetWires.Count; i++)
                {
                    if (_sheetWires[i] != null
                        && _sheetWires[i].ThermalStress
                            >= 0.5 * PowerLabWirePhysics.MeltStress)
                    {
                        LastSkipDenyReason = 5;
                        return;
                    }
                }
            }
            double period = 1.0 / f0;
            int strideL = 0, strideM = 0;
            for (int m = 1; m <= 4; m++)
            {
                long cand = (long)Math.Round(m * period / hPlan);
                if (cand < 4 || cand > 4096) continue;
                double err = Math.Abs(cand * hPlan - m * period);
                if (err <= 1e-9 * m * period)
                {
                    strideL = (int)cand; strideM = m; break;
                }
                // 2027-01-20 (audit R17 bootstrap): the refit
                // plan (h = dt/steps) lands within ~half a
                // sub-step of the period grid, never within
                // 1e-9 -- so without a sticky span the skip
                // could never arm on its first Step. Remember
                // the first within-3% snap candidate (same
                // band as the Round-63.3 sticky snap); Step
                // replans onto it and re-arms. Exact-grid hits
                // above keep priority.
                if (_skipSnapH == 0.0)
                {
                    double hSnap = m * period / cand;
                    if (hSnap > 0.0
                        && Math.Abs(hSnap - hPlan) <= hPlan * 0.03)
                        _skipSnapH = hSnap;
                }
            }
            if (strideL == 0)
            {
                LastSkipDenyReason = 1;
                return;
            }
            double span = strideM * period;
            if (!(dtReq > 4.0 * span))
            {
                LastSkipDenyReason = 6;
                return;
            }
            _skipT = period;
            _skipTspan = span;
            _skipL = strideL;
            _skipM = strideM;
            _skipArmed = true;
            LastStepCycleSkipArmed = true;
            LastSkipSpanSeconds = span;
            SkipEnsureBuffers();
        }

        private void SkipEnsureBuffers()
        {
            // 2027-01-21 (perf): reuse sized buffers across
            // arms (SkipZeroed keeps them zeroed exactly like
            // the fresh allocations did) instead of 17 arrays
            // of gen-0 churn per armed Step.
            int nc = _sheet != null ? _components.Count : 0;
            _skipSnapCapV = SkipZeroed(_skipSnapCapV, _cs.Count);
            _skipSnapCapI = SkipZeroed(_skipSnapCapI, _cs.Count);
            _skipSnapIndI = SkipZeroed(_skipSnapIndI, _ls.Count);
            _skipSnapResI = SkipZeroed(_skipSnapResI, _rs.Count);
            _skipSnapDioV = SkipZeroed(_skipSnapDioV, _ds.Count);
            _skipSnapTemp = SkipZeroed(_skipSnapTemp, nc);
            _skipSnapRegPhase = SkipZeroed(_skipSnapRegPhase, _regs.Count);
            _skipSnapRegInteg = SkipZeroed(_skipSnapRegInteg, _regs.Count);
            _skipSnapRegDuty = SkipZeroed(_skipSnapRegDuty, _regs.Count);
            _skipSnapRegFreq = SkipZeroed(_skipSnapRegFreq, _regs.Count);
            _skipSnapRegIAvg = SkipZeroed(_skipSnapRegIAvg, _regs.Count);
            _skipSnapRegSoft = SkipZeroed(_skipSnapRegSoft, _regs.Count);
            _skipSnapRegFlags = SkipZeroed(_skipSnapRegFlags, _regs.Count);
            _skipRegVacPeak = SkipZeroed(_skipRegVacPeak, _regs.Count);
            _skipRegFaultTime = SkipZeroed(_skipRegFaultTime, _regs.Count);
            _skipSnapXfImp = SkipZeroed(_skipSnapXfImp, _xfs.Count);
            _skipSnapXfI1 = SkipZeroed(_skipSnapXfI1, _xfs.Count);
            _skipSnapXfI2 = SkipZeroed(_skipSnapXfI2, _xfs.Count);
            _skipSnapXfV1 = SkipZeroed(_skipSnapXfV1, _xfs.Count);
            _skipSnapXfV2 = SkipZeroed(_skipSnapXfV2, _xfs.Count);
            SkipResetSpanAccum();
        }

        // Round-63b: buffers are REUSED across spans (cleared,
        // not reallocated) -- a denied-but-armed bench resets
        // every L sub-steps, and per-span allocation there was
        // pure gen0 churn on the live path.
        private void SkipResetSpanAccum()
        {
            _skipSumR = SkipZeroed(_skipSumR, _rs.Count);
            _skipPeakR = SkipZeroed(_skipPeakR, _rs.Count);
            _skipSumD = SkipZeroed(_skipSumD, _ds.Count);
            _skipPeakD = SkipZeroed(_skipPeakD, _ds.Count);
            _skipPeakIf = SkipZeroed(_skipPeakIf, _ds.Count);
            _skipSumQ = SkipZeroed(_skipSumQ, _qs.Count);
            _skipPeakQ = SkipZeroed(_skipPeakQ, _qs.Count);
            _skipRegVacPeak = SkipZeroed(_skipRegVacPeak, _regs.Count);
            _skipRegFaultTime = SkipZeroed(_skipRegFaultTime, _regs.Count);
            if (_wires.Count > 0)
            {
                if (_skipWirePeak == null)
                    _skipWirePeak = new System.Collections
                        .Generic.Dictionary<string, double>();
                else _skipWirePeak.Clear();
            }
            else _skipWirePeak = null;
            if (_skipTrT == null)
            {
                _skipTrT = new System.Collections.Generic
                    .List<double>();
                _skipTr1 = new System.Collections.Generic
                    .List<double>();
                _skipTr2 = new System.Collections.Generic
                    .List<double>();
                _skipTr3 = new System.Collections.Generic
                    .List<double>();
            }
            else
            {
                _skipTrT.Clear(); _skipTr1.Clear();
                _skipTr2.Clear(); _skipTr3.Clear();
            }
            _skipAccN = 0;
        }

        private static double[] SkipZeroed(double[] buf, int n)
        {
            if (buf == null || buf.Length != n)
                return new double[n];
            Array.Clear(buf, 0, buf.Length);
            return buf;
        }

        private void SkipSnapshot()
        {
            for (int i = 0; i < _cs.Count; i++)
            {
                _skipSnapCapV[i] = _cs[i].Vprev;
                _skipSnapCapI[i] = _cs[i].Iprev;
            }
            for (int i = 0; i < _ls.Count; i++)
                _skipSnapIndI[i] = _ls[i].Iprev;
            for (int i = 0; i < _rs.Count; i++)
                _skipSnapResI[i] = _rs[i].IPrev;
            for (int i = 0; i < _ds.Count; i++)
                _skipSnapDioV[i] = _ds[i].Vprev;
            if (_sheet != null)
            {
                int n = Math.Min(_components.Count,
                    _skipSnapTemp.Length);
                for (int i = 0; i < n; i++)
                {
                    SchematicComponent comp =
                        _components[i];
                    _skipSnapTemp[i] = comp != null
                        ? comp.ThermalTempC : 0.0;
                }
            }
            if (_skipSnapRegPhase != null)
            {
                int nr = Math.Min(_regs.Count,
                    _skipSnapRegPhase.Length);
                for (int i = 0; i < nr; i++)
                {
                    ElReg rr = _regs[i];
                    _skipSnapRegPhase[i] = rr.Phase;
                    _skipSnapRegInteg[i] = rr.Integ;
                    _skipSnapRegDuty[i] = rr.Duty;
                    _skipSnapRegFreq[i] = rr.FreqScale;
                    _skipSnapRegIAvg[i] = rr.IswAvg;
                    _skipSnapRegSoft[i] = rr.SoftT;
                    _skipSnapRegFlags[i] = RegFlags(rr);
                }
            }
            if (_skipSnapXfImp != null)
            {
                int nx = Math.Min(_xfs.Count,
                    _skipSnapXfImp.Length);
                for (int i = 0; i < nx; i++)
                {
                    ElXf xf = _xfs[i];
                    _skipSnapXfImp[i] = xf.Imp;
                    _skipSnapXfI1[i] = xf.I1Prev;
                    _skipSnapXfI2[i] = xf.I2Prev;
                    _skipSnapXfV1[i] = xf.Vp1Prev;
                    _skipSnapXfV2[i] = xf.Vp2Prev;
                }
            }
            _skipSnapBurnPend = _pendingBurned.Count
                + _pendingBroken.Count;
        }

        private static double RegFlags(ElReg r)
        {
            return (r.SwOn ? 1.0 : 0.0)
                + (r.Tripped ? 2.0 : 0.0)
                + (r.UvloOn ? 4.0 : 0.0)
                + (r.BurstOn ? 8.0 : 0.0);
        }

        /// <summary>The same persistent-foldback condition used by
        /// the regulator commits.  Cycle skip samples it at each
        /// marched substep instead of assuming a boundary fault lasted
        /// for the whole skipped span.</summary>
        private bool RegFaultCondition(ElReg r, SchematicComponent c)
        {
            if (r == null || c == null) return false;
            if (r.FreqScale <= 0.08) return true;
            double vfb = Volts(r.Adj);
            bool compMode = r.CompPin >= 0 && RowOf(r.CompPin) >= 0;
            if (c.RegTopologyClass == 10)
            {
                return !compMode && r.Duty >= 0.46
                    && vfb < 0.5 * c.RegVfbV;
            }
            bool adjSw = c.PartId == "lm2596-adj"
                || c.PartId == "tps5430" || c.PartId == "mp1584";
            double vfbEff = c.RegTopologyClass == 2 && !adjSw
                && c.RegVoutV > 0.0
                ? vfb * (c.RegVfbV / c.RegVoutV) : vfb;
            double dutyLimit = c.RegTopologyClass == 2 ? 0.98 : 0.90;
            return r.Duty >= dutyLimit
                && vfbEff < 0.5 * c.RegVfbV;
        }

        /// <summary>Round-63: worst fast-state drift between the
        /// snapshot boundary and now, relative to each quantity's
        /// own span scale (floored so a zero-crossing state
        /// cannot demand impossible exactness). 0 = perfectly
        /// periodic; the envelope of a settling bench reads its
        /// per-span fractional motion.</summary>
        private double SkipDrift()
        {
            double vScale = 1e-3, cScale = 1e-9;
            double lScale = 1e-9, rScale = 1e-9, dScale = 1e-3;
            for (int i = 0; i < _cs.Count; i++)
            {
                double a = Math.Abs(_skipSnapCapV[i]);
                double b = Math.Abs(_cs[i].Vprev);
                if (a > vScale) vScale = a;
                if (b > vScale) vScale = b;
                a = Math.Abs(_skipSnapCapI[i]);
                b = Math.Abs(_cs[i].Iprev);
                if (a > cScale) cScale = a;
                if (b > cScale) cScale = b;
            }
            for (int i = 0; i < _ls.Count; i++)
            {
                double a = Math.Abs(_skipSnapIndI[i]);
                double b = Math.Abs(_ls[i].Iprev);
                if (a > lScale) lScale = a;
                if (b > lScale) lScale = b;
            }
            for (int i = 0; i < _rs.Count; i++)
            {
                double a = Math.Abs(_skipSnapResI[i]);
                double b = Math.Abs(_rs[i].IPrev);
                if (a > rScale) rScale = a;
                if (b > rScale) rScale = b;
            }
            for (int i = 0; i < _ds.Count; i++)
            {
                double a = Math.Abs(_skipSnapDioV[i]);
                double b = Math.Abs(_ds[i].Vprev);
                if (a > dScale) dScale = a;
                if (b > dScale) dScale = b;
            }
            double xScale = 1e-9, xfVScale = 1e-3;
            if (_skipSnapXfImp != null)
            {
                int nx = Math.Min(_xfs.Count,
                    _skipSnapXfImp.Length);
                for (int i = 0; i < nx; i++)
                {
                    ElXf xf = _xfs[i];
                    double a = Math.Abs(xf.Imp);
                    if (a > xScale) xScale = a;
                    a = Math.Abs(xf.I1Prev);
                    if (a > xScale) xScale = a;
                    a = Math.Abs(xf.I2Prev);
                    if (a > xScale) xScale = a;
                    a = Math.Abs(_skipSnapXfImp[i]);
                    if (a > xScale) xScale = a;
                    a = Math.Abs(xf.Vp1Prev);
                    if (a > xfVScale) xfVScale = a;
                    a = Math.Abs(xf.Vp2Prev);
                    if (a > xfVScale) xfVScale = a;
                    a = Math.Abs(_skipSnapXfV1[i]);
                    if (a > xfVScale) xfVScale = a;
                    a = Math.Abs(_skipSnapXfV2[i]);
                    if (a > xfVScale) xfVScale = a;
                }
            }
            double drift = 0.0;
            for (int i = 0; i < _cs.Count; i++)
            {
                double d = Math.Abs(_cs[i].Vprev
                    - _skipSnapCapV[i]) / vScale;
                if (d > drift) drift = d;
                d = Math.Abs(_cs[i].Iprev
                    - _skipSnapCapI[i]) / cScale;
                if (d > drift) drift = d;
            }
            for (int i = 0; i < _ls.Count; i++)
            {
                double d = Math.Abs(_ls[i].Iprev
                    - _skipSnapIndI[i]) / lScale;
                if (d > drift) drift = d;
            }
            for (int i = 0; i < _rs.Count; i++)
            {
                double d = Math.Abs(_rs[i].IPrev
                    - _skipSnapResI[i]) / rScale;
                if (d > drift) drift = d;
            }
            for (int i = 0; i < _ds.Count; i++)
            {
                double d = Math.Abs(_ds[i].Vprev
                    - _skipSnapDioV[i]) / dScale;
                if (d > drift) drift = d;
            }
            // Round-87: transformer magnetizing state -- Imp is an
            // integrator (flux walk is invisible to every other
            // term); a jump that freezes a walking flux corrupts
            // the next marched span (FXB output died at pV).
            if (_skipSnapXfImp != null)
            {
                int nx = Math.Min(_xfs.Count,
                    _skipSnapXfImp.Length);
                for (int i = 0; i < nx; i++)
                {
                    ElXf xf = _xfs[i];
                    double d = Math.Abs(xf.Imp
                        - _skipSnapXfImp[i]) / xScale;
                    if (d > drift) drift = d;
                    d = Math.Abs(xf.I1Prev
                        - _skipSnapXfI1[i]) / xScale;
                    if (d > drift) drift = d;
                    d = Math.Abs(xf.I2Prev
                        - _skipSnapXfI2[i]) / xScale;
                    if (d > drift) drift = d;
                    d = Math.Abs(xf.Vp1Prev
                        - _skipSnapXfV1[i]) / xfVScale;
                    if (d > drift) drift = d;
                    d = Math.Abs(xf.Vp2Prev
                        - _skipSnapXfV2[i]) / xfVScale;
                    if (d > drift) drift = d;
                }
            }
            // Round-86: switching-reg control state -- a span is
            // jumpable only when the loop itself repeats: phase
            // aligned to <0.5% of a cycle, integrator / duty /
            // foldback settled, burst + trip latches unchanged.
            // A settling loop keeps marching (its drift spends
            // the 4e-3 jump budget in small honest chunks).
            if (_skipSnapRegPhase != null)
            {
                int nr = Math.Min(_regs.Count,
                    _skipSnapRegPhase.Length);
                for (int i = 0; i < nr; i++)
                {
                    ElReg rr = _regs[i];
                    double dp = Math.Abs(rr.Phase
                        - _skipSnapRegPhase[i]);
                    if (dp > 0.5) dp = 1.0 - dp;
                    double d = dp / 0.005;
                    if (d > drift) drift = d;
                    d = Math.Abs(rr.Integ
                        - _skipSnapRegInteg[i]) / 0.01;
                    if (d > drift) drift = d;
                    d = Math.Abs(rr.Duty
                        - _skipSnapRegDuty[i]) / 0.01;
                    if (d > drift) drift = d;
                    d = Math.Abs(rr.FreqScale
                        - _skipSnapRegFreq[i]) / 0.01;
                    if (d > drift) drift = d;
                    d = Math.Abs(rr.IswAvg
                        - _skipSnapRegIAvg[i]) / 0.02;
                    if (d > drift) drift = d;
                    if (_skipSnapRegFlags[i] != RegFlags(rr))
                        drift = 1.0;
                    SchematicComponent rc2 = rr.Comp;
                    if (rc2 != null && rc2.RegSoftMs > 0.0)
                    {
                        double rampEnd = rc2.RegSoftMs * 1e-3;
                        double nowS = Math.Min(rr.SoftT, rampEnd);
                        double wasS = Math.Min(
                            _skipSnapRegSoft[i], rampEnd);
                        d = Math.Abs(nowS - wasS) / 0.002;
                        if (d > drift) drift = d;
                    }
                }
            }
            return drift;
        }

        private void SkipCaptureTrace(double pv1, double pv2,
            double pv3)
        {
            if (_skipTrT == null)
            {
                _skipTrT = new System.Collections.Generic
                    .List<double>();
                _skipTr1 = new System.Collections.Generic
                    .List<double>();
                _skipTr2 = new System.Collections.Generic
                    .List<double>();
                _skipTr3 = new System.Collections.Generic
                    .List<double>();
            }
            _skipTrT.Add(TimeSeconds);
            _skipTr1.Add(pv1);
            _skipTr2.Add(pv2);
            _skipTr3.Add(pv3);
        }

        /// <summary>Round-63: one marched sub-step's contribution
        /// to the span's burn/thermal means and crests -- the
        /// SAME power expressions DetectBurns and
        /// AdvanceComponentThermals judge (hot R, junction + Rs,
        /// Vce*Ic), gathered only while a span is being verified.</summary>
        private void SkipAccumulatePowers()
        {
            _skipAccN++;
            for (int i = 0; i < _rs.Count; i++)
            {
                ElR er = _rs[i];
                SchematicComponent c = er.Comp;
                if (c == null || c.Burned || c.IsDiode
                    || c.IsSwitch || er.Ohm <= 0.0
                    || ProbeChannelIndex(c.PartId) >= 0) continue;
                double dv = Volts(er.A) - Volts(er.B);
                double rEff = ResEffectiveOhm(er);
                if (rEff <= 0.0) continue;
                double p = dv * dv / rEff;
                _skipSumR[i] += p;
                if (p > _skipPeakR[i]) _skipPeakR[i] = p;
            }
            for (int i = 0; i < _ds.Count; i++)
            {
                ElD d = _ds[i];
                if (d.Comp == null || d.Comp.Burned) continue;
                double p = DiodeDissipatedW(d);
                _skipSumD[i] += p;
                if (p > _skipPeakD[i]) _skipPeakD[i] = p;
                double ai = Math.Abs(d.IfLast);
                if (ai > _skipPeakIf[i]) _skipPeakIf[i] = ai;
            }
            for (int i = 0; i < _qs.Count; i++)
            {
                ElQ q = _qs[i];
                if (q.Comp == null || q.Comp.Burned) continue;
                double p = Math.Abs((Volts(q.C) - Volts(q.E))
                    * q.IcLast);
                _skipSumQ[i] += p;
                if (p > _skipPeakQ[i]) _skipPeakQ[i] = p;
            }
            // Slow controller timers need observations from the
            // verified span, not just its boundary snapshot.
            double sampleSeconds = _skipL > 0
                ? _skipTspan / _skipL : 0.0;
            for (int i = 0; i < _regs.Count; i++)
            {
                ElReg rr = _regs[i];
                SchematicComponent rc = rr.Comp;
                if (rc == null || rc.Burned) continue;
                double vac = Math.Abs(Volts(rr.In) - Volts(rr.Gnd));
                if (vac > _skipRegVacPeak[i]) _skipRegVacPeak[i] = vac;
                if (RegFaultCondition(rr, rc))
                    _skipRegFaultTime[i] += sampleSeconds;
            }
            if (_skipWirePeak != null)
            {
                for (int w = 0; w < _wires.Count; w++)
                {
                    WireEdge edge = _wires[w];
                    if (EdgeBroken(edge)) continue;
                    double pk = WirePeakNow(edge);
                    double old;
                    if (!_skipWirePeak.TryGetValue(
                            edge.WireId, out old) || pk > old)
                        _skipWirePeak[edge.WireId] = pk;
                }
            }
        }

        /// <summary>Round-63: a whole-period boundary. First one
        /// snapshots; the second VERIFIES (drift within the
        /// per-span tolerance, no burn/melt inside the span) and
        /// may jump -- bounded by the remaining time, by the
        /// drift budget (total drift over the jump stays under
        /// 4e-3 relative: a settling envelope is followed in
        /// budget-sized chunks, never teleported), and by an
        /// absolute span cap. Either way the boundary-state
        /// becomes the next span's reference.</summary>
        private void SkipBoundary(
            Action<double, double, double, double> trace,
            double tEndLoop, double hPlan)
        {
            _skipSpanCount = 0;
            if (!_skipHasSnap)
            {
                SkipSnapshot();
                _skipHasSnap = true;
                SkipResetSpanAccum();
                return;
            }
            double drift = SkipDrift();
            int pendNow = _pendingBurned.Count
                + _pendingBroken.Count;
            bool pendChanged = pendNow != _skipSnapBurnPend;
            double remaining = tEndLoop - TimeSeconds;
            long spansLeft = _skipTspan > 0.0
                ? (long)Math.Floor(remaining / _skipTspan) : 0L;
            // Round-63.3: sticky mode widens the per-span
            // drift tolerance x3 (the jump length stays
            // budget-bound below, so total frozen drift over
            // a jump cannot exceed the same 1e-2 (R87)).
            double driftTol = _skipSticky ? 3e-3 : 1e-3;
            if (drift > driftTol && LastSkipDenyReason == 0)
                LastSkipDenyReason = 2;
            if (pendChanged && LastSkipDenyReason == 0)
                LastSkipDenyReason = 4;
            if (drift <= driftTol && !pendChanged
                && spansLeft >= 1 && !Faulted)
            {
                long maxSpans = spansLeft;
                if (drift > 0.0)
                {
                    long byBudget =
                        (long)Math.Floor(1e-2 / drift);   // R87: 4e-3 -> 1e-2 (owner crawl: R257A jumped only ~4 spans/cycle)
                    if (byBudget < maxSpans) maxSpans = byBudget;
                }
                long absCap = 1000000000L / _skipM;
                if (maxSpans > absCap) maxSpans = absCap;
                if (maxSpans >= 1)
                    SkipJump(trace, maxSpans, hPlan);
            }
            SkipSnapshot();
            SkipResetSpanAccum();
        }

        /// <summary>Round-63: the jump itself. Fast states keep
        /// their boundary values (periodicity makes that exact);
        /// every slow law is integrated over the skipped span
        /// from the verified span's own measurements:
        ///  * body temperatures: the span's observed drift gives
        ///    (target - T) under the same tau-8 s lump the march
        ///    uses, advanced analytically (exponential);
        ///  * burn EMAs (R/D): saturated to the span mean with
        ///    the hold pre-armed by the skipped duration -- a
        ///    part over rating for those minutes burns, exactly
        ///    as the marched cadence would have judged it;
        ///    crests keep the 1000x catastrophe live;
        ///  * BJT: the instantaneous law -- over a span far
        ///    longer than the 1 ms burn cadence a crest over
        ///    the limit is a certain burn;
        ///  * wire stress: integrated once over the span at the
        ///    span's peak currents.
        /// The probe trace replays the verified span tail-first
        /// under a per-Step callback budget (Round-63.2).</summary>
        private void SkipJump(
            Action<double, double, double, double> trace,
            long jumpSpans, double hPlan)
        {
            _skipJumpedLastStep = true;
            if (!_skipSticky)
            {
                _skipSticky = true;
                _skipStickySpan = _skipTspan;
                _skipStickyFreq = _skipT > 0.0
                    ? 1.0 / _skipT : 0.0;
            }
            double delta = jumpSpans * _skipTspan;
            if (_sheet != null)
            {
                double tau = 8.0;
                double decay = Math.Exp(-delta / tau);
                int n = Math.Min(_components.Count,
                    _skipSnapTemp.Length);
                double spanDecay = _skipTspan > 0.0
                    ? Math.Exp(-_skipTspan / tau) : 1.0;
                double spanDenom = 1.0 - spanDecay;
                for (int ci = 0; ci < n; ci++)
                {
                    SchematicComponent comp =
                        _components[ci];
                    if (comp == null) continue;
                    double currentT = comp.ThermalTempC;
                    double snapT = _skipSnapTemp[ci];
                    // Invert the same first-order approach used by
                    // AdvanceComponentThermals over the verified span:
                    // T1 = target + (T0-target)*exp(-span/tau).
                    // Then advance that target over the whole jump,
                    // rather than applying an Euler headroom guess.
                    double target = currentT;
                    if (_skipTspan > 1e-9 && spanDenom > 1e-12)
                        target = (currentT - snapT * spanDecay)
                            / spanDenom;
                    else if (_skipTspan > 0.0)
                        target = currentT
                            + (currentT - snapT) * tau / _skipTspan;
                    if (double.IsNaN(target)
                        || double.IsInfinity(target)) target = currentT;
                    comp.ThermalTempC = target
                        + (currentT - target) * decay;
                }
            }
            int nAcc = _skipAccN > 0 ? _skipAccN : 1;
            for (int i = 0; i < _rs.Count; i++)
            {
                ElR er = _rs[i];
                SchematicComponent c = er.Comp;
                if (c == null || c.Burned
                    || c.RatedPowerW <= 0.0 || c.IsDiode
                    || c.IsSwitch || er.Ohm <= 0.0) continue;
                if (c.PartId == "ammeter"
                    || c.PartId == "voltmeter"
                    || ProbeChannelIndex(c.PartId) >= 0) continue;
                double tol = c.TolerancePercent;
                if (double.IsNaN(tol) || tol < 0.0) tol = 0.0;
                if (tol > 100.0) tol = 100.0;
                double limit = c.RatedPowerW
                    * (1.0 - tol / 100.0);
                double avg = _skipSumR[i] / nAcc;
                er.AvgW = avg;
                if (avg > limit)
                {
                    er.HoldS += delta;
                    if (er.HoldS > 1.0) er.HoldS = 1.0;
                }
                else
                {
                    // Recovery during a skipped span must cancel the
                    // old over-power hold, just like DetectBurns.
                    er.HoldS = 0.0;
                }
                if (_skipPeakR[i] > limit * 1000.0)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                }
            }
            for (int i = 0; i < _ds.Count; i++)
            {
                ElD d = _ds[i];
                SchematicComponent c = d.Comp;
                if (c == null || c.Burned) continue;
                d.AvgW = _skipSumD[i] / nAcc;
                double limit = c.DiodePowerW;
                if (limit > 0.0)
                {
                    if (d.AvgW > limit)
                    {
                        d.HoldS += delta;
                        if (d.HoldS > 1.0) d.HoldS = 1.0;
                    }
                    else
                    {
                        d.HoldS = 0.0;
                    }
                    if (_skipPeakD[i] > limit * 1000.0)
                    {
                        c.Burned = true;
                        _pendingBurned.Add(c.Id);
                        continue;
                    }
                }
                if (c.DiodeMaxCurrentA > 0.0
                    && _skipPeakIf[i]
                        > c.DiodeMaxCurrentA * 50.0)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                }
            }
            for (int i = 0; i < _qs.Count; i++)
            {
                ElQ q = _qs[i];
                SchematicComponent c = q.Comp;
                if (c == null || c.Burned
                    || c.RatedPowerW <= 0.0) continue;
                double tol = c.TolerancePercent;
                if (double.IsNaN(tol) || tol < 0.0) tol = 0.0;
                if (tol > 100.0) tol = 100.0;
                double limit = c.RatedPowerW
                    * (1.0 - tol / 100.0);
                if (delta >= 1e-3
                    && _skipPeakQ[i] > limit)
                {
                    c.Burned = true;
                    _pendingBurned.Add(c.Id);
                }
            }
            // Slow regulator timers are wall-clock laws, not periodic
            // state.  Use the fault time and line peak observed in the
            // verified span, then advance every timer over delta.
            for (int i = 0; i < _regs.Count; i++)
            {
                ElReg r = _regs[i];
                SchematicComponent c = r.Comp;
                if (c == null || c.Burned) continue;
                double hiccupBefore = r.HiccupT;
                if (r.HiccupT > 0.0)
                {
                    r.HiccupT -= delta;
                    if (r.HiccupT < 0.0) r.HiccupT = 0.0;
                }
                if (r.BlankT > 0.0)
                {
                    r.BlankT -= delta;
                    if (r.BlankT < 0.0) r.BlankT = 0.0;
                }
                double faultSpan = _skipRegFaultTime != null
                    && i < _skipRegFaultTime.Length
                    ? _skipRegFaultTime[i] : 0.0;
                double faultTime = Math.Min(delta,
                    Math.Max(0.0, faultSpan) * jumpSpans);
                double otherTime = delta - faultTime;
                bool triggered = false;
                if (c.RegHiccupOffMs > 0.0 && faultTime > 0.0
                    && r.UvloOn && !r.Tripped)
                {
                    r.FaultT += faultTime - 0.5 * otherTime;
                    if (r.FaultT < 0.0) r.FaultT = 0.0;
                    if (r.FaultT > 0.010 && r.HiccupT <= 0.0)
                    {
                        r.HiccupT = c.RegHiccupOffMs * 1e-3;
                        r.FaultT = 0.0;
                        r.SoftT = 0.0;
                        r.SwInit = false;
                        triggered = true;
                    }
                }
                else
                {
                    r.FaultT = Math.Max(0.0, r.FaultT - 0.5 * delta);
                }
                double vacNow = Math.Abs(Volts(r.In) - Volts(r.Gnd));
                double spanPeak = _skipRegVacPeak != null
                    && i < _skipRegVacPeak.Length
                    ? _skipRegVacPeak[i] : 0.0;
                if (spanPeak > 0.0)
                {
                    r.VacPeak = Math.Max(spanPeak, vacNow);
                }
                else
                {
                    double blend = Math.Min(1.0, delta * 0.5);
                    r.VacPeak += (vacNow - r.VacPeak) * blend;
                    if (r.VacPeak < vacNow) r.VacPeak = vacNow;
                }
                bool alive = r.UvloOn && !r.Tripped && !c.Burned
                    && r.HiccupT <= 0.0;
                if (c.RegSoftMs > 0.0)
                {
                    if (triggered || !alive) r.SoftT = 0.0;
                    else
                    {
                        double softTime = Math.Max(0.0,
                            delta - Math.Min(delta, hiccupBefore));
                        r.SoftT += softTime;
                    }
                }
            }
            // Fire the burn cadence promptly after the jump with
            // a SMALL h: the EMAs above already carry the span
            // means, so DetectBurns confirms (or burns on the
            // pre-armed holds) instead of seeing one huge h.
            _burnPendingH += delta < 1e-3 ? delta : 1e-3;
            if (_sheet != null && _wires.Count > 0
                && _skipWirePeak != null
                && _skipWirePeak.Count > 0)
            {
                System.Collections.Generic
                    .Dictionary<string, double> peaks =
                    _skipWirePeak;
                List<string> melted =
                    _sheet.AdvanceWireThermals(delta,
                        AmbientTemperatureC,
                        AmbientHumidityPercent,
                        delegate (SchematicWire sw)
                        {
                            double c0;
                            return peaks.TryGetValue(
                                sw.Id, out c0) ? c0 : 0.0;
                        }, _sheetWires);
                for (int i = 0; i < melted.Count; i++)
                    _pendingBroken.Add(melted[i]);
                if (melted.Count > 0) _matValid = false;
            }
            _matValid = false;
            TimeSeconds += delta;
            // P0 sampler honesty: the jumped interval contains NO
            // solved states, so the probe sampler must not
            // interpolate a chord across it on the next Push
            // (that fabricated ~150k samples per 150 ms jump).
            // Re-arm at the new clock: the stream carries a
            // counted gap (SIMTICK gaps=/gapSamples=) instead.
            PowerLabProbeSampler psSkip = ProbeSampler;
            if (psSkip != null)
            {
                double sv1 = 0.0, sv2 = 0.0, sv3 = 0.0;
                if (_chProbes[0] != null)
                    sv1 = Volts(_chProbes[0].A) - Volts(_chProbes[0].B);
                if (_chProbes[1] != null)
                    sv2 = Volts(_chProbes[1].A) - Volts(_chProbes[1].B);
                if (_chProbes[2] != null)
                    sv3 = Volts(_chProbes[2].A) - Volts(_chProbes[2].B);
                psSkip.ReArm(TimeSeconds, sv1, sv2, sv3);
            }
            // Runtime trace: every jump is an event line (t0,
            // delta, spans/periods skipped, plan h, sticky).
            Log.Info("SKIP_JUMP t=" + (TimeSeconds - delta).ToString(
                    "0.######",
                    System.Globalization.CultureInfo.InvariantCulture)
                + " deltaMs=" + (delta * 1000.0).ToString("F1",
                    System.Globalization.CultureInfo.InvariantCulture)
                + " spans=" + jumpSpans.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)
                + " periods=" + (jumpSpans * _skipM).ToString(
                    System.Globalization.CultureInfo.InvariantCulture)
                + " span_s=" + _skipTspan.ToString("E3",
                    System.Globalization.CultureInfo.InvariantCulture)
                + " hPlan=" + hPlan.ToString("E3",
                    System.Globalization.CultureInfo.InvariantCulture)
                + " sticky=" + (_skipSticky ? "1" : "0"));
            // The sub-step counter deliberately does NOT advance
            // by delta/hPlan: skipped periods were not marched,
            // and LastStepDone feeds the per-sub-step cost laws
            // (window EMA + engine costNow) -- counting them
            // would understate the true cost and blow the
            // ceilings up. Loop exit is governed by TimeSeconds
            // vs tEndLoop, which the jump honours exactly.
            LastStepSkippedPeriods += jumpSpans * _skipM;
            if (trace != null && _skipTrT != null
                && _skipTrT.Count > 0)
            {
                // Round-63.2: TAIL-aligned replay under a
                // per-Step callback budget. The old head-first
                // replay (100k cap per jump) left the rest of a
                // long jump uncovered, and the feed drew a flat
                // line across it (owner's 2026-12-8 log: data
                // "sitting on a fixed line"). The scope only
                // ever shows the newest ring window, so the
                // replay now covers the END of the jump --
                // contiguous with the marched samples that
                // follow -- and any middle gap is tiled by the
                // feed from the verified span pattern. The
                // budget is per-Step (not per-jump) so chunked
                // envelope jumps cannot multiply the cost.
                long perSpan = Math.Max(1L, _skipTrT.Count);
                long budgetSpans = _skipReplayLeft / perSpan;
                long replaySpans = jumpSpans < budgetSpans
                    ? jumpSpans : budgetSpans;
                if (replaySpans > 0)
                {
                    var replayWatch = System.Diagnostics
                        .Stopwatch.StartNew();
                    long firstK = jumpSpans - replaySpans + 1;
                    for (long kk = 0; kk < replaySpans; kk++)
                    {
                        double shift = (firstK + kk)
                            * _skipTspan;
                        for (int j = 0; j < _skipTrT.Count; j++)
                            trace(_skipTrT[j] + shift,
                                _skipTr1[j], _skipTr2[j],
                                _skipTr3[j]);
                    }
                    replayWatch.Stop();
                    _replayMsAcc += replayWatch
                        .Elapsed.TotalMilliseconds;
                    _skipReplayLeft -= replaySpans * perSpan;
                    if (_skipReplayLeft < 0)
                        _skipReplayLeft = 0;
                }
            }
        }

        // ------------------------------------------------------ samples

        private void RecordSample()
        {
            UpdateMeterReadings();
            var volts = new double[_vertices.Count];
            for (int v = 0; v < _vertices.Count; v++)
                volts[v] = Volts(v);
            var currents = new double[_wires.Count];
            var stress = new double[_wires.Count];
            for (int w = 0; w < _wires.Count; w++)
            {
                currents[w] = WireCurrentA(_wires[w].WireId);
                // Preserve NaN for a missing/invalid wire: recording
                // it as zero would falsely certify a healthy track.
                stress[w] = WireStress(_wires[w].WireId);
            }
            _sampleTime.Add(TimeSeconds);
            _sampleVolts.Add(volts);
            _sampleCurrents.Add(currents);
            _sampleStress.Add(stress);
            if (_sampleTime.Count > MaxSamples)
            {
                int drop = MaxSamples / 4;
                _sampleTime.RemoveRange(0, drop);
                _sampleVolts.RemoveRange(0, drop);
                _sampleCurrents.RemoveRange(0, drop);
                _sampleStress.RemoveRange(0, drop);
            }
        }

        /// <summary>Round-15 instruments: push the live reading onto
        /// each meter component — voltmeter = terminal potential,
        /// ammeter = current through its 1 mΩ shunt. Called from
        /// RecordSample, so every solve snapshot (and every Reset)
        /// refreshes the display the canvas and Properties read.</summary>
        private void UpdateMeterReadings()
        {
            if (_sheet == null) return;
            for (int c = 0; c < _components.Count; c++)
            {
                SchematicComponent comp = _components[c];
                if (comp.PartId != "voltmeter"
                    && comp.PartId != "ammeter") continue;
                double a = NodeVoltageV(comp.Id + ".1");
                double b = NodeVoltageV(comp.Id + ".2");
                if (double.IsNaN(a) || double.IsNaN(b))
                {
                    comp.MeterReading = double.NaN;
                    continue;
                }
                if (comp.PartId == "voltmeter")
                {
                    comp.MeterReading = a - b;
                    continue;
                }
                // P0 instruments: publish the per-sub-step
                // accumulator's window mean/RMS. The old law read
                // ONE instantaneous sample at the end of the Step
                // — on a pulsed buck input that sample sits at a
                // fixed PWM phase and reads mA while the DC mean
                // is amperes. The accumulator sees every sub-step,
                // so the phase cannot bias the number. The window
                // rolls over at 200 ms of SIMULATED time.
                if (comp.MeterAccT > 0.0)
                {
                    double mean = comp.MeterAccSum / comp.MeterAccT;
                    double sq = comp.MeterAccSq / comp.MeterAccT;
                    comp.MeterMean = mean;
                    comp.MeterRms = sq > 0.0 ? Math.Sqrt(sq) : 0.0;
                    comp.MeterReading = mean;
                    if (comp.MeterAccT >= 0.2)
                    {
                        // Runtime trace: one METER line per window
                        // rollover (5/s of simulated time per
                        // meter) — mean/RMS/min-window evidence
                        // lands in the user log, not only the UI.
                        Log.Info("METER id=" + comp.Id
                            + " kind=A t=" + TimeSeconds.ToString(
                                "0.######",
                                System.Globalization.CultureInfo.InvariantCulture)
                            + " windowMs=" + (comp.MeterAccT * 1000.0).ToString("F0",
                                System.Globalization.CultureInfo.InvariantCulture)
                            + " mean=" + mean.ToString("G6",
                                System.Globalization.CultureInfo.InvariantCulture)
                            + " rms=" + comp.MeterRms.ToString("G6",
                                System.Globalization.CultureInfo.InvariantCulture));
                        comp.MeterAccSum = 0.0;
                        comp.MeterAccSq = 0.0;
                        comp.MeterAccT = 0.0;
                    }
                    continue;
                }
                // No committed sub-step yet (e.g. right after
                // Reset): fall back to the instantaneous drop, but
                // divide by the STAMPED element's effective
                // resistance — the same helper Stamp uses — never
                // by a re-parse of the Value string alone. A
                // Value/shunt mismatch was the x1000 candidate in
                // secondary report M-01; one source of truth kills
                // the whole class.
                double ohm = 0.0;
                for (int i = 0; i < _rs.Count; i++)
                {
                    if (_rs[i].Comp == comp)
                    {
                        ohm = ResEffectiveOhm(_rs[i]);
                        break;
                    }
                }
                if (!(ohm > 0.0))
                {
                    string shunt = comp.Value;
                    if (string.IsNullOrWhiteSpace(shunt))
                        shunt = "0.001";
                    ohm = ParseSpiceValue(shunt);
                }
                if (double.IsNaN(ohm) || ohm <= 0.0) ohm = 0.001;
                comp.MeterReading = (a - b) / ohm;
                comp.MeterMean = comp.MeterReading;
                comp.MeterRms = Math.Abs(comp.MeterReading);
            }
        }
    }
}
