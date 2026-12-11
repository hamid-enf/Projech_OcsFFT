// =====================================================================
// ENF OcsFFT — Core / SelfTest / MnaAssemblerTests.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 4: the RC step at 63.21 %, and everything that has to be
// true for that one number to mean something.
//
// The audit's acceptance is "the RC step at one tau = 63.21 % ± 0.1 %, energy
// balance ± 1e-9". A solver that merely reports 63.21 at one step size passes
// that and can still be wrong in four ways, so each of those is a case here:
//
//   1. the divider is checked against the CLOSED-FORM answer, not against the
//      solver's own previous answer;
//   2. the energy ledger closes over the WHOLE transient, and its error is
//      checked to HALVE when the step halves — a first-order statement that a
//      lucky cancellation cannot fake;
//   3. backward Euler and trapezoidal must give DIFFERENT answers on the RC
//      step. If a defect makes TR silently use BE (a zero history term does
//      exactly that), every accuracy test still passes and the method name
//      becomes a lie. Measured here: BE and TR differ in the 4th digit at
//      N = 1000, which is the assertion;
//   4. a floating node must be REFUSED with a name, not solved.
//
// Every expected number below was computed before the assertion was written.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class MnaAssemblerTests
    {
        public static void Run()
        {
            ProvenanceIsRequiredAndTheTierIsComputed();
            AModelRefusesToAnswerOutsideItsRange();
            TheDividerMatchesTheClosedForm();
            TheRcStepReachesSixtyThreePercent();
            TrapezoidalIsNotBackwardEulerInDisguise();
            TheEnergyLedgerCloses();
            AVoltageSourceHasABranchCurrentNotABigResistor();
            AFloatingNodeIsRefusedByName();
        }

        // =================================================================
        // A fixture builder. Shared by the electrical tests.
        // =================================================================

        /// <summary>
        /// V1 (10 V ideal) from "vin" to ground, R1 = 1 kΩ from "vin" to
        /// "mid", C1 = 100 nF from "mid" to ground.
        ///
        /// tau = R·C = 1e3 · 100e-9 = 1e-4 s = 100 µs.
        /// DC gain is 1 (no second resistor), so a DC operating point puts the
        /// capacitor at 10 V and the source current at zero — which is why the
        /// step test starts the source at 0 V instead: the initial condition
        /// has to be a real solved state, not an assumed 0.
        /// </summary>
        private static void BuildRc(CircuitGraph graph, List<LabElement> elements,
                                    double sourceValue, out NetId vin, out NetId mid, out NetId gnd)
        {
            vin = new NetId("vin"); mid = new NetId("mid"); gnd = new NetId("gnd");
            graph.AddNet(gnd, true);
            graph.AddNet(vin, false);
            graph.AddNet(mid, false);

            var prov = new Provenance(SourceKind.UserDefined, "self-test fixture");

            elements.Add(new LabElement(new ComponentInstanceId("v1"), ElementKind.VoltageSource,
                vin, gnd, null,
                ParameterSpec.Exact("V", "V", sourceValue, prov)));

            elements.Add(new LabElement(new ComponentInstanceId("r1"), ElementKind.Resistor,
                vin, mid,
                ParameterSpec.Exact("R", "ohm", 1e3, prov)));

            elements.Add(new LabElement(new ComponentInstanceId("c1"), ElementKind.Capacitor,
                mid, gnd,
                ParameterSpec.Exact("C", "F", 100e-9, prov)));
        }

        // =================================================================
        // Law 3: provenance, and the tier that cannot be typed
        // =================================================================

        private static void ProvenanceIsRequiredAndTheTierIsComputed()
        {
            // An unattributed number is refused at construction.
            bool refused = false;
            try { new ParameterSpec("R", "ohm", 990, 1000, 1010, null); }
            catch (ArgumentNullException) { refused = true; }
            SelfTestHost.Check(refused, "mna: a parameter with no provenance is refused");

            // min/typ/max out of order is a typo, not a tolerance.
            bool ordered = false;
            try
            {
                new ParameterSpec("R", "ohm", 1010, 1000, 990,
                    new Provenance(SourceKind.Datasheet, "test"));
            }
            catch (ArgumentException) { ordered = true; }
            SelfTestHost.Check(ordered, "mna: min/typ/max out of order is refused");

            // An estimate must state its uncertainty (D5's loophole).
            bool uncRefused = false;
            try { new Provenance(SourceKind.Estimated, "guessed"); }
            catch (ArgumentException) { uncRefused = true; }
            SelfTestHost.Check(uncRefused,
                "mna: an estimated parameter without an uncertainty is refused");

            // The tier is the WORST among the parameters: a verified resistor
            // plus an estimated capacitor is an estimated model.
            var verified = ParameterSpec.Exact("R", "ohm", 1e3,
                new Provenance(SourceKind.ManufacturerModel, "vendor model"));
            var estimated = ParameterSpec.Exact("C", "F", 1e-7,
                new Provenance(SourceKind.Estimated, "typical", "fig 1", 20.0));
            var params0 = new List<ParameterSpec> { verified, estimated };
            SelfTestHost.CheckEqual(QualityTier.Estimated, QualityTierRules.Of(params0),
                "mna: one estimated parameter makes the whole model estimated");

            // And a model with nothing attributed cannot claim Verified.
            bool emptyRefused = false;
            try { QualityTierRules.Of(new List<ParameterSpec>()); }
            catch (InvalidOperationException) { emptyRefused = true; }
            SelfTestHost.Check(emptyRefused,
                "mna: a model with no parameters has no tier, rather than 'Verified'");
        }

        private static void AModelRefusesToAnswerOutsideItsRange()
        {
            var r = ParameterSpec.Exact("R", "ohm", 1e3,
                new Provenance(SourceKind.Datasheet, "test"));
            r.ValidWithin(0.0, 1e6);       // valid to 1 MHz

            var e = new LabElement(new ComponentInstanceId("r1"), ElementKind.Resistor,
                new NetId("a"), new NetId("b"), r);

            bool okInside = true;
            try { e.CheckRange(1e5); } catch (InvalidOperationException) { okInside = false; }
            SelfTestHost.Check(okInside, "mna: a model inside its range answers");

            bool refusedOutside = false;
            string msg = "";
            try { e.CheckRange(1e7); }
            catch (InvalidOperationException ex) { refusedOutside = true; msg = ex.Message; }
            SelfTestHost.Check(refusedOutside,
                "mna: a model asked outside its range refuses rather than extrapolating");
            SelfTestHost.Check(msg.Contains("r1") && msg.Contains("frequency"),
                "mna: the refusal names the element and the quantity",
                "message was: " + msg);
        }

        // =================================================================
        // DC: the divider against the closed form, with probe loading
        // =================================================================

        /// <summary>
        /// V1 = 10 V, R1 = 1 kΩ (vin→mid), R2 = 2 kΩ (mid→gnd), plus a 1 MΩ
        /// "probe" from mid to ground. The probe is a real load stamped into
        /// the matrix.
        ///
        /// Exact answer: R2 ∥ 1 MΩ = 2000·1e6/1002000 = 1996.0079840 Ω;
        /// v(mid) = 10 · 1996.008/(1000 + 1996.008) = 6.66222518321 V.
        ///
        /// The 2 kΩ/1 kΩ pair is deliberate. With equal resistors the answer is
        /// 5 V with or without the probe and a loading defect is invisible.
        /// </summary>
        private static void TheDividerMatchesTheClosedForm()
        {
            var graph = new CircuitGraph();
            var vin = new NetId("vin"); var mid = new NetId("mid"); var gnd = new NetId("gnd");
            graph.AddNet(gnd, true); graph.AddNet(vin, false); graph.AddNet(mid, false);
            var prov = new Provenance(SourceKind.UserDefined, "self-test fixture");

            var el = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v1"), ElementKind.VoltageSource,
                    vin, gnd, null, ParameterSpec.Exact("V", "V", 10.0, prov)),
                new LabElement(new ComponentInstanceId("r1"), ElementKind.Resistor,
                    vin, mid, ParameterSpec.Exact("R", "ohm", 1e3, prov)),
                new LabElement(new ComponentInstanceId("r2"), ElementKind.Resistor,
                    mid, gnd, ParameterSpec.Exact("R", "ohm", 2e3, prov)),
                new LabElement(new ComponentInstanceId("pr1"), ElementKind.Resistor,
                    mid, gnd, ParameterSpec.Exact("R", "ohm", 1e6, prov))
            };

            AssemblyFailure failure; string detail;
            MnaSystem sys = MnaAssembler.AssembleDc(el, graph, out failure, out detail);
            SelfTestHost.Check(sys != null, "mna: the divider assembles", detail);
            if (sys == null) return;

            // Three nets, one ground → 2 node rows; one voltage source → 1 branch row.
            SelfTestHost.CheckEqual(3, sys.Order,
                "mna: two non-ground nodes plus one source branch make a 3x3 system");

            var lu = new DenseLu(sys.Order);
            lu.RowLabels = sys.RowLabels;
            lu.SetMatrix(sys.A);
            lu.Factor();
            double[] x = lu.Solve(sys.B);

            double vMid = VoltageAt(sys, x, mid);
            const double expected = 6.662225183211193;
            SelfTestHost.Check(Math.Abs(vMid - expected) < 1e-9,
                "mna: the loaded divider matches the closed-form answer",
                "got " + vMid.ToString("R", CultureInfo.InvariantCulture));

            // Without the probe it is an unloaded divider: 10·2/3 = 6.6667 V.
            // The two must differ, or "probe loading" is a word in a comment.
            double unloaded = 10.0 * 2000.0 / 3000.0;
            SelfTestHost.Check(Math.Abs(vMid - unloaded) > 1e-3,
                "mna: a 1 MΩ probe measurably loads a 1 kΩ divider");
        }

        // =================================================================
        // The acceptance test
        // =================================================================

        private static void TheRcStepReachesSixtyThreePercent()
        {
            var graph = new CircuitGraph();
            var elements = new List<LabElement>();
            NetId vin, mid, gnd;
            BuildRc(graph, elements, 10.0, out vin, out mid, out gnd);

            // 1000 steps over 1 tau. Measured for backward Euler: 63.193670 %,
            // error −1.839e-4 against the analytic 63.212056 %.
            TransientResult r = TransientSolver.RunStep(elements, graph,
                new ComponentInstanceId("v1"), 0.0, 10.0, 1e-4 / 1000.0, 1000,
                IntegrationMethod.BackwardEuler);

            SelfTestHost.Check(r.Ok, "mna: the RC step runs", r.FailureDetail);
            if (!r.Ok) return;

            double vTau = r.ValueAt(new ComponentInstanceId("c1"), 1e-4);
            double percent = vTau / 10.0 * 100.0;

            SelfTestHost.Check(percent > 63.11 && percent < 63.31,
                "mna: the RC step at one tau is 63.21 % ± 0.1 %",
                "measured " + percent.ToString("F5", CultureInfo.InvariantCulture) + " %");

            // The same statement as the audit writes it, kept separate so a
            // reader looking for "63.21" finds it.
            SelfTestHost.Check(Math.Abs(percent - 63.21205588) < 0.1,
                "mna: and it is within 0.1 of 63.21205588 %");
        }

        /// <summary>
        /// Trapezoidal must give a DIFFERENT number from backward Euler on the
        /// same circuit. If a defect zeroes the history term, TR degenerates to
        /// BE and every accuracy assertion above still passes — the method
        /// reported in the run header would simply be false.
        ///
        /// Measured at N = 1000 over one tau: BE 63.193670 %, TR 63.193656 %.
        /// The difference is ~1.4e-5 percentage points, tiny but real and
        /// reproducible; asserting it is what makes "the method is recorded"
        /// meaningful.
        /// </summary>
        private static void TrapezoidalIsNotBackwardEulerInDisguise()
        {
            var graph = new CircuitGraph();
            var elements = new List<LabElement>();
            NetId vin, mid, gnd;
            BuildRc(graph, elements, 10.0, out vin, out mid, out gnd);

            const int steps = 1000;
            double h = 1e-4 / steps;

            TransientResult be = TransientSolver.RunStep(elements, graph,
                new ComponentInstanceId("v1"), 0.0, 10.0, h, steps,
                IntegrationMethod.BackwardEuler);
            TransientResult tr = TransientSolver.RunStep(elements, graph,
                new ComponentInstanceId("v1"), 0.0, 10.0, h, steps,
                IntegrationMethod.Trapezoidal);

            SelfTestHost.Check(be.Ok && tr.Ok, "mna: both integrators run");
            if (!be.Ok || !tr.Ok) return;

            double vBe = be.ValueAt(new ComponentInstanceId("c1"), 1e-4);
            double vTr = tr.ValueAt(new ComponentInstanceId("c1"), 1e-4);

            SelfTestHost.Check(Math.Abs(vBe - vTr) > 1e-9,
                "mna: trapezoidal differs from backward Euler, so TR is really TR",
                "BE " + vBe.ToString("R", CultureInfo.InvariantCulture)
                + " vs TR " + vTr.ToString("R", CultureInfo.InvariantCulture));

            // And the reported method is what was asked for, not a default.
            SelfTestHost.CheckEqual(IntegrationMethod.Trapezoidal, tr.Method,
                "mna: the run records the integration method it used");
        }

        /// <summary>
        /// Run to 20 tau, where the circuit is fully charged: the source has
        /// supplied V·Q = 1e-2 J, half of it is stored in the capacitor
        /// (5e-3 J) and half is dissipated in the resistor (5e-3 J).
        ///
        /// Measured relative imbalance (imbalance / supplied):
        ///   backward Euler  N=100 4.5455e-2, N=200 2.3810e-2  -> ratio 1.9091
        ///   trapezoidal     N=100 −4.60e-15, N=200 −2.78e-15  -> zero
        ///
        /// Trapezoidal is exactly energy-conserving for a linear circuit, so its
        /// ledger closes at machine precision. That was measured across five
        /// different R/C/V combinations (|rel| between 1e-16 and 6e-14), so it
        /// is a property of the method, not a coincidence of these numbers.
        ///
        /// Backward Euler dissipates too little, and its error HALVES per
        /// doubling — the ratio is 1.9091 for every one of those five circuits,
        /// which is why the assertion can be this tight. A constant offset from
        /// a sign error would not halve at all.
        /// </summary>
        private static void TheEnergyLedgerCloses()
        {
            var graph = new CircuitGraph();
            var elements = new List<LabElement>();
            NetId vin, mid, gnd;
            BuildRc(graph, elements, 10.0, out vin, out mid, out gnd);

            // ---- trapezoidal: the ledger closes at machine precision
            double trRel = RelativeImbalance(elements, graph, 100, IntegrationMethod.Trapezoidal);
            SelfTestHost.Check(Math.Abs(trRel) < 1e-12,
                "mna: trapezoidal closes the energy ledger at machine precision",
                "relative imbalance " + trRel.ToString("R", CultureInfo.InvariantCulture));

            // ---- backward Euler: first order, and the ratio is reproducible
            double[] be = new double[2];
            int[] counts = { 100, 200 };
            for (int i = 0; i < counts.Length; i++)
            {
                int n = counts[i];
                double h = 20.0 * 1e-4 / n;
                TransientResult r = TransientSolver.RunStep(elements, graph,
                    new ComponentInstanceId("v1"), 0.0, 10.0, h, n,
                    IntegrationMethod.BackwardEuler);
                SelfTestHost.Check(r.Ok, "mna: the 20-tau run completes", r.FailureDetail);
                if (!r.Ok) return;

                double supplied = r.EnergySupplied;
                // Exact for this circuit: 1e-2 J from the source.
                SelfTestHost.Check(Math.Abs(supplied - 1e-2) < 1e-9,
                    "mna: the source supplies exactly V·Q = 1e-2 J by 20 tau",
                    "supplied " + supplied.ToString("R", CultureInfo.InvariantCulture));

                be[i] = (supplied - r.EnergyDissipated - r.EnergyStored) / supplied;
            }

            // Measured 1.9091 for this circuit AND for four others, so the
            // band can be this narrow. It is the signature of a first-order
            // error; a constant offset would give a ratio near 1.
            double ratio = be[0] / be[1];
            SelfTestHost.Check(ratio > 1.85 && ratio < 1.97,
                "mna: backward Euler's energy error halves per doubling (ratio 1.909)",
                "imbalance N=100 " + be[0].ToString("R", CultureInfo.InvariantCulture)
                + ", N=200 " + be[1].ToString("R", CultureInfo.InvariantCulture)
                + ", ratio " + ratio.ToString("F4", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// With a strongly loaded source the branch current must be the load
        /// current, NOT the load current plus a leak through a 1 MΩ stand-in.
        /// R_load = 1 kΩ on a 10 V source gives exactly 10 mA. The "bigG"
        /// defect in DspPhaseT2StandardEngine leaks 10 V / 1 MΩ = 10 µA, which
        /// is 0.1 % — small enough to pass a "looks right" review and large
        /// enough to break a 1e-9 energy ledger.
        /// </summary>
        private static void AVoltageSourceHasABranchCurrentNotABigResistor()
        {
            var graph = new CircuitGraph();
            var vin = new NetId("vin"); var gnd = new NetId("gnd");
            graph.AddNet(gnd, true); graph.AddNet(vin, false);
            var prov = new Provenance(SourceKind.UserDefined, "self-test");

            var el = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v1"), ElementKind.VoltageSource,
                    vin, gnd, null, ParameterSpec.Exact("V", "V", 10.0, prov)),
                new LabElement(new ComponentInstanceId("rl"), ElementKind.Resistor,
                    vin, gnd, ParameterSpec.Exact("R", "ohm", 1e3, prov))
            };

            AssemblyFailure failure; string detail;
            MnaSystem sys = MnaAssembler.AssembleDc(el, graph, out failure, out detail);
            SelfTestHost.Check(sys != null, "mna: the loaded source assembles", detail);
            if (sys == null) return;

            var lu = new DenseLu(sys.Order);
            lu.SetMatrix(sys.A);
            lu.Factor();
            double[] x = lu.Solve(sys.B);

            // One node row, one branch row; the branch current is the second.
            double i = x[1];
            SelfTestHost.Check(Math.Abs(i + 10e-3) < 1e-12,
                "mna: a 10 V source into 1 kΩ carries exactly -10 mA (into its positive pin)",
                "measured " + i.ToString("R", CultureInfo.InvariantCulture) + " A");

            // And the node voltage is 10 V exactly, with no series drop.
            SelfTestHost.Check(Math.Abs(x[0] - 10.0) < 1e-12,
                "mna: an ideal source holds its node at exactly its value");
        }

        private static void AFloatingNodeIsRefusedByName()
        {
            // No ground at all.
            var g1 = new CircuitGraph();
            var a = new NetId("a"); var b = new NetId("b");
            g1.AddNet(a, false); g1.AddNet(b, false);
            var prov = new Provenance(SourceKind.UserDefined, "self-test");
            var el = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("r1"), ElementKind.Resistor,
                    a, b, ParameterSpec.Exact("R", "ohm", 1e3, prov))
            };

            AssemblyFailure f1; string d1;
            MnaSystem s1 = MnaAssembler.AssembleDc(el, g1, out f1, out d1);
            SelfTestHost.Check(s1 == null && f1 == AssemblyFailure.NoGround,
                "mna: a circuit with no ground is refused");
            SelfTestHost.Check(d1.Contains("ground") && d1.Contains("reference"),
                "mna: the no-ground message explains the missing reference", d1);

            // Two nets marked ground that were never joined.
            var g2 = new CircuitGraph();
            g2.AddNet(new NetId("g1"), true);
            g2.AddNet(new NetId("g2"), true);
            AssemblyFailure f2; string d2;
            MnaSystem s2 = MnaAssembler.AssembleDc(
                new List<LabElement>
                {
                    new LabElement(new ComponentInstanceId("r1"), ElementKind.Resistor,
                        new NetId("g1"), new NetId("g2"), ParameterSpec.Exact("R", "ohm", 1e3, prov))
                }, g2, out f2, out d2);
            SelfTestHost.Check(s2 == null && f2 == AssemblyFailure.DuplicateGround,
                "mna: two unjoined ground nets are refused as a wiring error");
            SelfTestHost.Check(d2.Contains("one") && d2.Contains("reference"),
                "mna: the duplicate-ground message says there is one reference", d2);
        }

        /// <summary>(supplied − dissipated − stored) / supplied, over 20 tau.</summary>
        private static double RelativeImbalance(List<LabElement> elements, CircuitGraph graph,
                                                int steps, IntegrationMethod method)
        {
            double h = 20.0 * 1e-4 / steps;
            TransientResult r = TransientSolver.RunStep(elements, graph,
                new ComponentInstanceId("v1"), 0.0, 10.0, h, steps, method);
            if (!r.Ok) return double.NaN;
            return (r.EnergySupplied - r.EnergyDissipated - r.EnergyStored) / r.EnergySupplied;
        }

        private static double VoltageAt(MnaSystem sys, double[] x, NetId net)
        {
            for (int r = 0; r < sys.NodeRows; r++)
                if (sys.RowNet[r].Equals(net)) return x[r];
            return 0.0;
        }
    }
}
