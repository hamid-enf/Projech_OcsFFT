// =====================================================================
// ENF OcsFFT — Core / SelfTest/AcAnalysisTests.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 6: the series RLC, and the three claims about it that are
// usually stated as one.
//
// The audit's acceptance is "the series RLC resonant peak matches Q by hand".
// That single sentence hides a trap, and the trap is not in the code — it is
// in the claim. Measured for R = 10 Ω, L = 1 mH, C = 1 µF:
//
//   Q = 3.162277660168
//   |V_C(f0)| = 3.162277660168        <- EXACTLY Q. This is the true claim.
//   peak of |V_C| = 3.202563          <- NOT Q, at f0·√(1−1/(2Q²)) = 4905.48 Hz
//   width of |V_R| = f0/Q = 1591.5494 <- the bandwidth belongs to V_R, not V_C
//   √(fl·fh) of |V_R| = f0            <- to 1e-12
//
// So a test asserting "the peak height is Q" would fail against a CORRECT
// implementation, by 1.27 %. And a test asserting the bandwidth of |V_C| is
// f0/Q would fail by a factor of 31. Both are asserted below in their correct
// form, together with the closed-form peak, so a reviewer can see which claim
// belongs to which quantity.
//
// Every number here was computed from the analytic expression
// H(jω) = (1/jωC) / (R + jωL + 1/jωC) before the assertion was written.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class AcAnalysisTests
    {
        // R = 10 Ω, L = 1 mH, C = 1 µF.
        private const double Resistor = 10.0;
        private const double Inductance = 1e-3;
        private const double Capacitance = 1e-6;

        public static void Run()
        {
            AcAssemblyOptimizationTests.Run();
            AcRepeatedRightHandSideTests.Run();
            SingleFrequencyUsesTheRequestedFrequency();
            TheResonantFrequencyAndQ();
            TheCapacitorVoltageAtResonanceEqualsQ();
            ThePeakIsNotAtF0AndIsNotQ();
            TheBandwidthBelongsToTheResistorVoltage();
            ThePhaseIsNinetyDegreesAtResonance();
            TheDcSweepOfADiodeIsNonlinearAndConverges();
            SingularAcReportsCircuitRows();
        }

        private static void SingleFrequencyUsesTheRequestedFrequency()
        {
            CircuitGraph graph;
            List<LabElement> elements;
            NetId vin, n1, n2, ground;
            BuildSeriesRlc(out graph, out elements, out vin, out n1, out n2, out ground);
            AssemblyFailure failure;
            string detail;
            AcPoint? resonance = AcAnalysis.AtFrequency(elements, graph, F0,
                n2, ground, out failure, out detail);
            SelfTestHost.Check(resonance.HasValue
                && Math.Abs(resonance.Value.Magnitude - Q) < 1e-9,
                "single AC: capacitor magnitude at resonance equals Q", detail);
            double omega = 2.0 * Math.PI * F0 * 2.0;
            double xc = 1.0 / (omega * Capacitance);
            double reactance = omega * Inductance - xc;
            double expected = xc / Math.Sqrt(Resistor * Resistor + reactance * reactance);
            AcPoint? off = AcAnalysis.AtFrequency(elements, graph, F0 * 2.0,
                n2, ground, out failure, out detail);
            SelfTestHost.Check(off.HasValue && Math.Abs(off.Value.Magnitude - expected) < 1e-9,
                "single AC: changed frequency matches independent series impedance", detail);
            foreach (double invalid in new[] { 0.0, -1.0, double.NaN, double.PositiveInfinity })
            {
                AcPoint? rejected = AcAnalysis.AtFrequency(elements, graph, invalid,
                    n2, ground, out failure, out detail);
                SelfTestHost.Check(!rejected.HasValue
                    && failure == AssemblyFailure.OutOfValidityRange
                    && !string.IsNullOrEmpty(detail),
                    "single AC: invalid frequency is rejected with an explicit validity status", detail);
            }
        }

        private static void SingularAcReportsCircuitRows()
        {
            var graph = new CircuitGraph();
            NetId ground = new NetId("gnd");
            NetId input = new NetId("vin");
            graph.AddNet(ground, true);
            graph.AddNet(input, false);
            var provenance = new Provenance(SourceKind.UserDefined, "singular AC fixture");
            var elements = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v1"), ElementKind.VoltageSource,
                    input, ground, null, ParameterSpec.Exact("V", "V", 1.0, provenance)),
                new LabElement(new ComponentInstanceId("v2"), ElementKind.VoltageSource,
                    input, ground, null, ParameterSpec.Exact("V", "V", 1.0, provenance))
            };

            AssemblyFailure failure;
            string detail;
            AcPoint? point = AcAnalysis.AtFrequency(elements, graph, 1000.0,
                input, ground, out failure, out detail);
            SelfTestHost.Check(!point.HasValue && failure == AssemblyFailure.FloatingTerminal,
                "ac: parallel ideal sources produce a singular system, not a measured point", detail);
            SelfTestHost.Check(detail.IndexOf("branch:v1", StringComparison.OrdinalIgnoreCase) >= 0
                || detail.IndexOf("branch:v2", StringComparison.OrdinalIgnoreCase) >= 0,
                "ac: singular complex factorisation identifies a circuit branch row", detail);
        }

        private static double F0 => 1.0 / (2.0 * Math.PI * Math.Sqrt(Inductance * Capacitance));
        private static double Q => Math.Sqrt(Inductance / Capacitance) / Resistor;

        /// <summary>
        /// f0 = 1/(2π√(LC)) = 5032.921210449 Hz and Q = √(L/C)/R = 3.16227766.
        /// These come from the component values, not from the sweep, so the
        /// sweep is being checked against something it did not compute.
        /// </summary>
        private static void TheResonantFrequencyAndQ()
        {
            SelfTestHost.Check(Math.Abs(F0 - 5032.921210449) < 1e-6,
                "ac: f0 = 1/(2pi*sqrt(LC)) = 5032.9212 Hz",
                "got " + F0.ToString("R", CultureInfo.InvariantCulture));
            SelfTestHost.Check(Math.Abs(Q - 3.162277660168) < 1e-11,
                "ac: Q = sqrt(L/C)/R = 3.16227766",
                "got " + Q.ToString("R", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// THE AUDIT'S ACCEPTANCE TEST, stated precisely: the voltage across the
        /// capacitor at the resonant frequency is Q times the drive.
        ///
        /// Measured through the complex MNA: 3.162277660168380 against
        /// Q = 3.162277660168380 — identical to the last digit, because the
        /// identity |1/(1 + j0 − j0)| = Q is exact at ω = ω0.
        /// </summary>
        private static void TheCapacitorVoltageAtResonanceEqualsQ()
        {
            CircuitGraph graph;
            List<LabElement> elements;
            NetId vin, n1, n2, gnd;
            BuildSeriesRlc(out graph, out elements, out vin, out n1, out n2, out gnd);

            AssemblyFailure failure; string detail;
            AcSystem sys = AcAnalysis.Assemble(elements, graph, F0, out failure, out detail);
            SelfTestHost.Check(sys != null, "ac: the RLC assembles at resonance", detail);
            if (sys == null) return;

            // THREE non-ground nodes: vin, n1, n2. The source holds vin to
            // 1 V by a branch equation, but vin is still an unknown that needs
            // a row -- that is what a voltage source's branch row does, it does
            // not remove the node.
            //
            // The assertion used to say 4 and call it "two non-ground nodes",
            // which would only be true if the source's positive terminal were
            // the circuit's only net besides ground. It was wrong about its own
            // fixture, and it read as authoritative because it stated a
            // reasoning chain rather than a number.
            SelfTestHost.CheckEqual(5, sys.Order,
                "ac: three non-ground nodes plus two branches make a 5x5 complex system");
            SelfTestHost.CheckEqual(3, sys.NodeRows,
                "ac: the number of node rows is the node count, not the order");

            var points = AcAnalysis.SweepVoltage(elements, graph, F0, F0 * 1.0000001, 2,
                                                 n2, gnd, out failure, out detail);
            SelfTestHost.Check(points != null, "ac: the sweep runs at resonance", detail);
            if (points == null) return;

            double mag = points[0].Magnitude;
            SelfTestHost.Check(Math.Abs(mag - Q) < 1e-9,
                "ac: |V_C| at f0 equals Q (the audit's acceptance test)",
                "|V_C| = " + mag.ToString("R", CultureInfo.InvariantCulture)
                + " vs Q = " + Q.ToString("R", CultureInfo.InvariantCulture));

            // And it is Q per volt of drive, which is what the number means.
            SelfTestHost.Check(Math.Abs(mag / 1.0 - Q) < 1e-9,
                "ac: and that equals Q volts per volt of source drive");
        }

        /// <summary>
        /// The peak is NOT at f0 and NOT Q. This case exists so that a future
        /// reader does not "fix" the peak assertion above by writing the wrong
        /// thing: the true peak is at f0·√(1 − 1/(2Q²)) and its height is
        /// Q/√(1 − 1/(4Q²)).
        ///
        /// Closed form: 4905.484799187 Hz and 3.202563076102.
        /// </summary>
        private static void ThePeakIsNotAtF0AndIsNotQ()
        {
            CircuitGraph graph;
            List<LabElement> elements;
            NetId vin, n1, n2, gnd;
            BuildSeriesRlc(out graph, out elements, out vin, out n1, out n2, out gnd);

            double fPeakClosed = F0 * Math.Sqrt(1.0 - 1.0 / (2.0 * Q * Q));
            double peakClosed = Q / Math.Sqrt(1.0 - 1.0 / (4.0 * Q * Q));

            AssemblyFailure failure; string detail;
            // A dense sweep around the peak, so the sampled maximum lands within
            // a fraction of a hertz of the true maximum.
            var sweep = AcAnalysis.SweepVoltage(elements, graph,
                F0 * 0.9, F0 * 1.1, 4001, n2, gnd, out failure, out detail);
            SelfTestHost.Check(sweep != null, "ac: the peak sweep runs", detail);
            if (sweep == null) return;

            AcPoint peak = AcAnalysis.Peak(sweep);
            SelfTestHost.Check(Math.Abs(peak.FrequencyHz - fPeakClosed) < 0.5,
                "ac: the true peak of |V_C| is at f0*sqrt(1-1/(2Q^2)) = 4905.48 Hz",
                "sampled peak at " + peak.FrequencyHz.ToString("F3", CultureInfo.InvariantCulture)
                + " Hz, closed form " + fPeakClosed.ToString("F3", CultureInfo.InvariantCulture));
            SelfTestHost.Check(Math.Abs(peak.Magnitude - peakClosed) < 1e-4,
                "ac: and its height is Q/sqrt(1-1/(4Q^2)) = 3.202563, not Q",
                "sampled " + peak.Magnitude.ToString("R", CultureInfo.InvariantCulture));

            // The distinction that matters: the peak is measurably ABOVE Q, so
            // the two assertions cannot both be right.
            SelfTestHost.Check(peak.Magnitude > Q + 0.03,
                "ac: the peak height exceeds Q, which is why 'peak = Q' would be wrong");
        }

        /// <summary>
        /// Bandwidth f0/Q belongs to |V_R| (equivalently |I|·R), and there
        /// fl·fh = f0² exactly.
        ///
        /// Measured: fl = 4299.669653, fh = 5891.219084, width = 1591.549431
        /// = f0/Q to 1e-15, and fl·fh = 25330295.910584 = f0² to 1e-9.
        /// </summary>
        private static void TheBandwidthBelongsToTheResistorVoltage()
        {
            CircuitGraph graph;
            List<LabElement> elements;
            NetId vin, n1, n2, gnd;
            BuildSeriesRlc(out graph, out elements, out vin, out n1, out n2, out gnd);

            AssemblyFailure failure; string detail;
            // |V_R| = |v(vin) − v(n1)|; sweeping across the band of interest.
            var sweep = AcAnalysis.SweepVoltage(elements, graph,
                F0 / 4.0, F0 * 4.0, 20001, vin, n1, out failure, out detail);
            SelfTestHost.Check(sweep != null, "ac: the bandwidth sweep runs", detail);
            if (sweep == null) return;

            AcPoint peak = AcAnalysis.Peak(sweep);
            SelfTestHost.Check(Math.Abs(peak.FrequencyHz - F0) / F0 < 1e-3,
                "ac: |V_R| peaks at f0",
                "peaked at " + peak.FrequencyHz.ToString("F4", CultureInfo.InvariantCulture));

            double fLow, fHigh, width;
            bool ok = AcAnalysis.HalfPowerWidth(sweep, out fLow, out fHigh, out width);
            SelfTestHost.Check(ok, "ac: the half-power points were found on both sides");
            if (!ok) return;

            double expectedWidth = F0 / Q;
            SelfTestHost.Check(Math.Abs(width - expectedWidth) / expectedWidth < 1e-3,
                "ac: the -3 dB width of |V_R| is f0/Q = 1591.55 Hz",
                "width " + width.ToString("F4", CultureInfo.InvariantCulture)
                + " vs " + expectedWidth.ToString("F4", CultureInfo.InvariantCulture));

            // fl·fh = f0² is the property that identifies a true resonant pair.
            SelfTestHost.Check(Math.Abs(fLow * fHigh - F0 * F0) / (F0 * F0) < 1e-6,
                "ac: the half-power frequencies multiply to f0 squared",
                "fl*fh " + (fLow * fHigh).ToString("R", CultureInfo.InvariantCulture)
                + " vs f0^2 " + (F0 * F0).ToString("R", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// At resonance the capacitor voltage lags the drive by exactly 90°.
        /// Phase is asserted because a magnitude-only test cannot see an
        /// inverted element: reverse the capacitor and |H| is unchanged.
        /// </summary>
        private static void ThePhaseIsNinetyDegreesAtResonance()
        {
            CircuitGraph graph;
            List<LabElement> elements;
            NetId vin, n1, n2, gnd;
            BuildSeriesRlc(out graph, out elements, out vin, out n1, out n2, out gnd);

            AssemblyFailure failure; string detail;
            var p = AcAnalysis.SweepVoltage(elements, graph, F0, F0 * 1.0000001, 2,
                                            n2, gnd, out failure, out detail);
            SelfTestHost.Check(p != null, "ac: the phase point runs", detail);
            if (p == null) return;

            SelfTestHost.Check(Math.Abs(p[0].PhaseDegrees + 90.0) < 1e-6,
                "ac: the capacitor voltage is -90 degrees at resonance",
                "phase " + p[0].PhaseDegrees.ToString("R", CultureInfo.InvariantCulture));

            // Far from resonance the same circuit is a different phase, so the
            // assertion above is not a constant.
            var low = AcAnalysis.SweepVoltage(elements, graph, F0 / 100.0, F0 / 100.0 * 1.01, 2,
                                              n2, gnd, out failure, out detail);
            SelfTestHost.Check(low != null && Math.Abs(low[0].PhaseDegrees) < 1.0,
                "ac: well below resonance the same node is in phase with the drive",
                low == null ? detail : "phase " + low[0].PhaseDegrees.ToString("F4", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// A DC sweep of the diode clipper, checked against bisection at every
        /// point. The nonlinearity is the point: v(1 V)/1 V = 0.6291 but
        /// v(5 V)/5 V = 0.1385, so a linear circuit could not produce these.
        ///
        /// Bisection values: 0 V → 0, 1 V → 0.629146854020,
        /// 2 V → 0.662312171274, 5 V → 0.692543627494.
        /// </summary>
        private static void TheDcSweepOfADiodeIsNonlinearAndConverges()
        {
            var graph = new CircuitGraph();
            var vin = new NetId("vin"); var node = new NetId("node"); var gnd = new NetId("gnd");
            graph.AddNet(gnd, true); graph.AddNet(vin, false); graph.AddNet(node, false);
            var prov = new Provenance(SourceKind.UserDefined, "self-test fixture");

            var elements = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v1"), ElementKind.VoltageSource,
                    vin, gnd, null, ParameterSpec.Exact("V", "V", 5.0, prov)),
                new LabElement(new ComponentInstanceId("r1"), ElementKind.Resistor,
                    vin, node, ParameterSpec.Exact("R", "ohm", 1e3, prov))
            };
            var diodes = new List<DiodeElement>
            {
                new DiodeElement(new ComponentInstanceId("d1"), node, gnd, MakeDiode())
            };

            List<DcPoint> sweep = DcAnalysis.SweepVoltageSource(
                graph, elements, diodes, new ComponentInstanceId("v1"),
                0.0, 5.0, 11, node);

            SelfTestHost.CheckEqual(11, sweep.Count,
                "ac: the DC sweep produced every requested point");
            for (int i = 0; i < sweep.Count; i++)
                SelfTestHost.Check(sweep[i].Converged,
                    "ac: the DC sweep converged at " + sweep[i].SourceValue.ToString("F2", CultureInfo.InvariantCulture) + " V");

            // The assertions below index 0, 2, 4 and 10. Without this guard a
            // sweep that stopped early is reported as an uncaught
            // IndexOutOfRangeException, which names the test rather than the
            // failure -- the sweep count above already said everything useful.
            if (sweep.Count < 11) return;

            // The measured bisection values at 0, 1, 2, 5 V map to indices
            // 0, 2, 4, 10 of an 11-point sweep from 0 to 5 V (0.5 V steps).
            SelfTestHost.Check(Math.Abs(sweep[0].MeasuredVolts - 0.0) < 1e-12,
                "ac: zero drive gives zero volts");
            SelfTestHost.Check(Math.Abs(sweep[2].MeasuredVolts - 0.629146854020) < 1e-8,
                "ac: at 1 V the diode clamps the node to 0.629147 V (bisection)",
                "got " + sweep[2].MeasuredVolts.ToString("R", CultureInfo.InvariantCulture));
            SelfTestHost.Check(Math.Abs(sweep[4].MeasuredVolts - 0.662312171274) < 1e-8,
                "ac: at 2 V the node is 0.662312 V (bisection)",
                "got " + sweep[4].MeasuredVolts.ToString("R", CultureInfo.InvariantCulture));
            SelfTestHost.Check(Math.Abs(sweep[10].MeasuredVolts - 0.692543627494) < 1e-8,
                "ac: at 5 V the node is 0.692544 V (bisection)",
                "got " + sweep[10].MeasuredVolts.ToString("R", CultureInfo.InvariantCulture));

            // Nonlinearity, stated as the thing a linear circuit cannot do.
            double ratioLow = sweep[2].MeasuredVolts / 1.0;
            double ratioHigh = sweep[10].MeasuredVolts / 5.0;
            SelfTestHost.Check(ratioHigh < ratioLow / 4.0,
                "ac: the circuit is visibly nonlinear across the sweep",
                "v/V at 1 V = " + ratioLow.ToString("F4", CultureInfo.InvariantCulture)
                + ", at 5 V = " + ratioHigh.ToString("F4", CultureInfo.InvariantCulture));
        }

        // =================================================================
        // Fixtures
        // =================================================================

        /// <summary>V1 → R → L → C → ground, measuring the capacitor voltage
        /// across n2 with the source at vin.</summary>
        private static void BuildSeriesRlc(out CircuitGraph graph, out List<LabElement> elements,
                                           out NetId vin, out NetId n1, out NetId n2, out NetId gnd)
        {
            graph = new CircuitGraph();
            vin = new NetId("vin"); n1 = new NetId("n1"); n2 = new NetId("n2"); gnd = new NetId("gnd");
            graph.AddNet(gnd, true); graph.AddNet(vin, false);
            graph.AddNet(n1, false); graph.AddNet(n2, false);

            var prov = new Provenance(SourceKind.UserDefined, "self-test fixture");
            elements = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v1"), ElementKind.VoltageSource,
                    vin, gnd, null, ParameterSpec.Exact("V", "V", 1.0, prov)),
                new LabElement(new ComponentInstanceId("r1"), ElementKind.Resistor,
                    vin, n1, ParameterSpec.Exact("R", "ohm", Resistor, prov)),
                new LabElement(new ComponentInstanceId("l1"), ElementKind.Inductor,
                    n1, n2, ParameterSpec.Exact("L", "H", Inductance, prov)),
                new LabElement(new ComponentInstanceId("c1"), ElementKind.Capacitor,
                    n2, gnd, ParameterSpec.Exact("C", "F", Capacitance, prov))
            };
        }

        private static DiodeModel MakeDiode()
        {
            var prov = new Provenance(SourceKind.UserDefined, "self-test fixture");
            return new DiodeModel(ParameterSpec.Exact("Is", "A", 1e-14, prov),
                                  ParameterSpec.Exact("n", "", 1.0, prov), null, 300.0);
        }
    }
}
