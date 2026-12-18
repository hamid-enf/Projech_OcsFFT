// =====================================================================
// ENF OcsFFT — Core / SelfTest/ProbeAndAdapterTests.cs
// ---------------------------------------------------------------------
// R297 Phase 1 steps 7 and 8: probe loading (audit D4) and the adapter that
// feeds the EXISTING scope (§16.2/§16.4 — no second scope is built here).
//
// The probe numbers are the reason this test uses a 4.7 MΩ divider rather than
// a 1 kΩ one. Measured, 10 V source, measured node at half:
//
//   1 kΩ  / 1 kΩ      ideal 5.000000000  real 4.999750012  error −0.0050 %
//   100 kΩ/100 kΩ     ideal 5.000000000  real 4.975124378  error −0.4975 %
//   1 MΩ  / 1 MΩ      ideal 5.000000000  real 4.761904762  error −4.7619 %
//   4.7 MΩ/4.7 MΩ     ideal 5.000000000  real 4.048582996  error −19.0283 %
//
// A test on the 1 kΩ divider measures a 0.005 % effect and would pass on an
// implementation with the probe's load entirely missing. The 4.7 MΩ divider
// measures a 19 % effect, where "the load is stamped" is a real assertion.
//
// Same divider with 15 pF added, |v| relative to the unloaded 0.5:
//   1 kHz → 21.55 %, 10 kHz → 80.80 %, 100 kHz → 99.75 %
// because at 100 kHz 15 pF is 106 kΩ and the 10 MΩ has become irrelevant.
//
// Handbook: §16.3, §16.2, §16.4, §20.4.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class ProbeAndAdapterTests
    {
        public static void Run()
        {
            TheProbeHasATenMegohmFifteenPicofaradIdentity();
            ProbeLoadingIsInvisibleOnALowImpedanceNode();
            ProbeLoadingIsLargeOnAHighImpedanceNode();
            TheThreeLoadingModesDifferInTheRightWay();
            TheExcludedModeReportsWithoutStamping();
            ASimulatedTraceIsTaggedAndAppendedToTheScopeBuffer();
            TheAdapterRefusesToStretchTheTimeAxis();
        }

        // =================================================================
        // The probe's own identity
        // =================================================================

        private static ProbeModel MakeProbe(ProbeLoadingMode mode = ProbeLoadingMode.Realistic)
        {
            var prov = new Provenance(SourceKind.Datasheet, "10x passive probe",
                                      "typ. 10 MOhm // 15 pF", null, "rev A");
            var p = new ProbeModel(new ComponentInstanceId("pr1"), new NetId("mid"),
                ParameterSpec.Exact("Rin", "ohm", 10e6, prov),
                ParameterSpec.Exact("Cin", "F", 15e-12, prov), mode);
            return p;
        }

        private static void TheProbeHasATenMegohmFifteenPicofaradIdentity()
        {
            ProbeModel p = MakeProbe();
            SelfTestHost.Check(Math.Abs(p.ImpedanceMagnitude(0.0) - 10e6) < 1e-3,
                "probe: at DC the tip looks like 10 MOhm",
                "got " + p.ImpedanceMagnitude(0.0).ToString("R", CultureInfo.InvariantCulture));

            // 15 pF at 100 kHz is 1/(2pi*1e5*15e-12) = 106103.3 ohm, and the
            // parallel combination with 10 MOhm is essentially that.
            double at100k = p.ImpedanceMagnitude(100e3);
            double eX = 1.0 / (2.0 * Math.PI * 100e3 * 15e-12);
            double expect = 1.0 / Math.Sqrt(1.0 / (10e6 * 10e6) + 1.0 / (eX * eX));
            SelfTestHost.Check(Math.Abs(at100k - expect) < 1e-6,
                "probe: at 100 kHz 15 pF dominates the 10 MOhm",
                "got " + at100k.ToString("R", CultureInfo.InvariantCulture));

            // A module that invented its own probe would not need provenance;
            // this one refuses to exist without a positive input resistance.
            bool refused = false;
            try
            {
                new ProbeModel(new ComponentInstanceId("x"), new NetId("n"),
                    ParameterSpec.Exact("Rin", "ohm", 0.0,
                        new Provenance(SourceKind.UserDefined, "test")), null);
            }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "probe: a zero input resistance is refused");
        }

        // =================================================================
        // Loading, measured through the solver
        // =================================================================

        /// <summary>
        /// The honest half of the story: on a 1 kΩ node the probe changes the
        /// answer by 0.005 %, which is below the tolerance most people would
        /// look at. This case exists so the NEXT case cannot be dismissed as
        /// "the probe always matters".
        /// </summary>
        private static void ProbeLoadingIsInvisibleOnALowImpedanceNode()
        {
            double ideal, real;
            RunDivider(1e3, 1e3, out ideal, out real);
            double err = (real - ideal) / ideal;
            SelfTestHost.Check(Math.Abs(err) < 1e-4,
                "probe: on a 1 kOhm divider the load is below 0.01 % — invisible",
                "error " + (err * 100.0).ToString("F6", CultureInfo.InvariantCulture) + " %");
        }

        /// <summary>
        /// The case that makes the previous one honest. Measured −19.0283 %.
        /// </summary>
        private static void ProbeLoadingIsLargeOnAHighImpedanceNode()
        {
            double ideal, real;
            RunDivider(4.7e6, 4.7e6, out ideal, out real);
            double err = (real - ideal) / ideal;

            SelfTestHost.Check(Math.Abs(ideal - 5.0) < 1e-9,
                "probe: the unloaded 4.7 MOhm/4.7 MOhm divider is exactly half",
                "got " + ideal.ToString("R", CultureInfo.InvariantCulture));
            SelfTestHost.Check(Math.Abs(real - 4.048582995951417) < 1e-9,
                "probe: the loaded divider reads 4.048582996 V",
                "got " + real.ToString("R", CultureInfo.InvariantCulture));
            SelfTestHost.Check(Math.Abs(err + 0.19028340) < 1e-6,
                "probe: that is a -19.028 % error, not a rounding detail",
                "error " + (err * 100.0).ToString("F6", CultureInfo.InvariantCulture) + " %");
        }

        /// <summary>
        /// Ideal and Excluded must produce the SAME stamped answer (neither
        /// stamps the load) while their REPORTS differ. If Excluded stamped the
        /// load it would be Realistic under another name; if Ideal reported a
        /// load it would be lying about what it did.
        /// </summary>
        private static void TheThreeLoadingModesDifferInTheRightWay()
        {
            double idealV, realV, excludedV;
            RunDividerMode(ProbeLoadingMode.Ideal, out idealV);
            RunDividerMode(ProbeLoadingMode.Realistic, out realV);
            RunDividerMode(ProbeLoadingMode.RealisticButExcluded, out excludedV);

            // Excluded and Ideal reach the same MATRIX, through two different
            // routes: Ideal has no elements to add, Excluded has them and the
            // caller leaves them out. That distinction is the mode.
            SelfTestHost.Check(Math.Abs(idealV - excludedV) < 1e-12,
                "probe: ideal and excluded produce the same stamped answer",
                "ideal " + idealV.ToString("R", CultureInfo.InvariantCulture)
                + " vs excluded " + excludedV.ToString("R", CultureInfo.InvariantCulture));
            SelfTestHost.Check(Math.Abs(realV - idealV) > 0.9,
                "probe: realistic differs from ideal by nearly a volt here");

            // And the report always states the mode it applied.
            ProbeReport rep = ProbeAnalysis.Measure(MakeProbe(), 0.0, idealV, realV);
            SelfTestHost.Check(rep.Summary.Contains("realistic"),
                "probe: the report names the loading mode", rep.Summary);
            SelfTestHost.CheckEqual(ProbeLoadingMode.Realistic, rep.ModeApplied,
                "probe: the report's mode is the one that was applied");
        }

        /// <summary>
        /// Excluded mode: the load is COMPUTED (the report shows the 19 % it
        /// would cause) but NOT stamped. That is the whole point of the mode —
        /// the user learns the cost without the cost landing in a run they
        /// already trust.
        /// </summary>
        private static void TheExcludedModeReportsWithoutStamping()
        {
            ProbeModel excluded = MakeProbe(ProbeLoadingMode.RealisticButExcluded);
            List<LabElement> load = excluded.LoadElements(new NetId("gnd"));
            // The elements EXIST (so the load can be computed) ...
            SelfTestHost.CheckEqual(2, load.Count,
                "probe: an excluded load still builds its R and C elements");
            // ... and Ideal builds none.
            List<LabElement> none = MakeProbe(ProbeLoadingMode.Ideal).LoadElements(new NetId("gnd"));
            SelfTestHost.CheckEqual(0, none.Count,
                "probe: an ideal probe builds no load elements at all");

            // The report on an excluded run still shows the measured change,
            // because the caller passes the two runs it computed.
            ProbeReport rep = ProbeAnalysis.Measure(excluded, 0.0, 5.0, 4.048582995951417);
            SelfTestHost.Check(rep.Summary.Contains("NOT stamped"),
                "probe: the excluded report says the load was not stamped", rep.Summary);
            SelfTestHost.Check(Math.Abs(rep.ErrorFraction + 0.1902834) < 1e-6,
                "probe: and it still reports the 19 % the load would have caused");
        }

        // =================================================================
        // Step 8: the adapter feeds the EXISTING scope
        // =================================================================

        private static void ASimulatedTraceIsTaggedAndAppendedToTheScopeBuffer()
        {
            TransientResult run = RunRcStep();
            SelfTestHost.Check(run.Ok, "adapter: the transient ran", run.FailureDetail);
            if (!run.Ok) return;

            // The solver's step is 1e-4/1000 = 1e-7 s. Asking for 20 MHz is
            // TWO samples per step, so half the points are interpolated and the
            // trace must say so.
            const double rate = 2e7;
            SimulatedTrace trace = MeasurementAdapter.ToTrace(run,
                new ComponentInstanceId("c1"), rate, "V(mid) simulated");
            SelfTestHost.Check(trace.Samples.Length > 50,
                "adapter: the trace has samples", "count " + trace.Samples.Length);
            SelfTestHost.Check(trace.Oversampled,
                "adapter: a rate finer than the solver's step is flagged as oversampled",
                "rate*step = " + (rate * run.StepSeconds).ToString("R", CultureInfo.InvariantCulture));

            // And a rate COARSER than the step must NOT be flagged, or the flag
            // is a constant and means nothing.
            SimulatedTrace coarse = MeasurementAdapter.ToTrace(run,
                new ComponentInstanceId("c1"), 2e5, "coarse");
            SelfTestHost.Check(!coarse.Oversampled,
                "adapter: a rate coarser than the step is not flagged");

            // The value at the end must match the transient's own answer, so
            // the resample is not free to drift.
            double last = trace.Samples[trace.Samples.Length - 1];
            double atEnd = run.ValueAt(new ComponentInstanceId("c1"),
                                       run.Time[run.Time.Length - 1]);
            SelfTestHost.Check(Math.Abs(last - atEnd) < 1e-6,
                "adapter: the resampled end value matches the transient",
                "trace " + last.ToString("R", CultureInfo.InvariantCulture)
                + " vs run " + atEnd.ToString("R", CultureInfo.InvariantCulture));

            // Append into the REAL capture buffer type the scope reads.
            var buffer = new CaptureBuffer(16384, CaptureOverflowPolicy.DropOldest,
                                           rate, "Circuit Lab 3D", null);
            MeasurementAdapter.AppendTo(buffer, trace, run, new NetId("mid"),
                                        ProbeLoadingMode.Realistic);

            SelfTestHost.Check(buffer.SourceParams.ContainsKey(SimulatedTraceKeys.Origin),
                "adapter: the buffer records that the trace is simulated");
            SelfTestHost.CheckEqual("simulated",
                (string)buffer.SourceParams[SimulatedTraceKeys.Origin],
                "adapter: and the origin is the string 'simulated'");
            SelfTestHost.CheckEqual("Trapezoidal",
                (string)buffer.SourceParams[SimulatedTraceKeys.Integration],
                "adapter: the integration method travels with the trace");
            SelfTestHost.CheckEqual("Realistic",
                (string)buffer.SourceParams[SimulatedTraceKeys.ProbeMode],
                "adapter: the probe loading mode travels with the trace");

            CaptureSnapshot snap = buffer.Snapshot();
            SelfTestHost.Check(snap.Samples.Length > 0,
                "adapter: the samples actually reached the buffer", "n=" + snap.Samples.Length);
            SelfTestHost.CheckEqual(0L, (long)snap.DroppedCount,
                "adapter: nothing was dropped on the way in");
        }

        /// <summary>
        /// A trace prepared at one rate must not be appended to a buffer at
        /// another: the buffer's rate IS the time axis, so accepting the
        /// mismatch would stretch the waveform silently.
        /// </summary>
        private static void TheAdapterRefusesToStretchTheTimeAxis()
        {
            TransientResult run = RunRcStep();
            if (!run.Ok) return;

            SimulatedTrace trace = MeasurementAdapter.ToTrace(run,
                new ComponentInstanceId("c1"), 2e5, "trace");
            var buffer = new CaptureBuffer(1024, CaptureOverflowPolicy.DropOldest,
                                           1e5, "Circuit Lab 3D", null);

            bool refused = false;
            string msg = "";
            try
            {
                MeasurementAdapter.AppendTo(buffer, trace, run, new NetId("mid"),
                                            ProbeLoadingMode.Realistic);
            }
            catch (InvalidOperationException ex) { refused = true; msg = ex.Message; }
            SelfTestHost.Check(refused,
                "adapter: a sample-rate mismatch is refused, not silently rescaled");
            SelfTestHost.Check(msg.Contains("time axis"),
                "adapter: the refusal explains that it would change the time axis", msg);

            // And a failed run cannot become a trace at all.
            var failed = new TransientResult { Ok = false, FailureDetail = "singular" };
            bool failedRefused = false;
            try { MeasurementAdapter.ToTrace(failed, new ComponentInstanceId("c1"), 1e5, "x"); }
            catch (InvalidOperationException) { failedRefused = true; }
            SelfTestHost.Check(failedRefused,
                "adapter: a failed run cannot be presented as a trace");
        }

        // =================================================================
        // Fixtures
        // =================================================================

        /// <summary>10 V source → Rtop → mid → Rbot → ground, measured at mid.</summary>
        private static void RunDivider(double rTop, double rBot, out double idealV, out double realV)
        {
            CircuitGraph graph;
            List<LabElement> elements;
            BuildDividerCore(rTop, rBot, out graph, out elements);

            idealV = SolveMid(graph, elements);
            List<LabElement> withProbe = new List<LabElement>(elements);
            withProbe.AddRange(MakeProbe().LoadElements(new NetId("gnd")));
            realV = SolveMid(graph, withProbe);
        }

        /// <summary>
        /// Solve the divider the way the WINDOW does: ask the probe for its
        /// load, then decide whether that load goes into the matrix.
        ///
        /// The rule belongs here and not in LoadElements, which is why this
        /// helper exists: a test that appends the load unconditionally is
        /// testing a caller that does not exist, and would pass for a mode
        /// that is supposed to exclude it.
        /// </summary>
        private static void RunDividerMode(ProbeLoadingMode mode, out double v)
        {
            CircuitGraph graph;
            List<LabElement> elements;
            BuildDividerCore(4.7e6, 4.7e6, out graph, out elements);
            List<LabElement> all = new List<LabElement>(elements);

            // the caller's rule, the same one CircuitLabWindow.ElementsWithProbe
            // applies: only Realistic puts the load into the matrix.
            if (mode == ProbeLoadingMode.Realistic)
                all.AddRange(MakeProbe(mode).LoadElements(new NetId("gnd")));

            v = SolveMid(graph, all);
        }

        private static void BuildDividerCore(double rTop, double rBot,
                                             out CircuitGraph graph, out List<LabElement> elements)
        {
            graph = new CircuitGraph();
            var vin = new NetId("vin"); var mid = new NetId("mid"); var gnd = new NetId("gnd");
            graph.AddNet(gnd, true); graph.AddNet(vin, false); graph.AddNet(mid, false);
            var prov = new Provenance(SourceKind.UserDefined, "self-test fixture");
            elements = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v1"), ElementKind.VoltageSource,
                    vin, gnd, null, ParameterSpec.Exact("V", "V", 10.0, prov)),
                new LabElement(new ComponentInstanceId("rt"), ElementKind.Resistor,
                    vin, mid, ParameterSpec.Exact("R", "ohm", rTop, prov)),
                new LabElement(new ComponentInstanceId("rb"), ElementKind.Resistor,
                    mid, gnd, ParameterSpec.Exact("R", "ohm", rBot, prov))
            };
        }

        private static double SolveMid(CircuitGraph graph, List<LabElement> elements)
        {
            AssemblyFailure failure; string detail;
            MnaSystem sys = MnaAssembler.AssembleDc(elements, graph, out failure, out detail);
            if (sys == null) throw new InvalidOperationException("fixture failed: " + detail);
            var lu = new DenseLu(sys.Order);
            lu.SetMatrix(sys.A);
            lu.Factor();
            double[] x = lu.Solve(sys.B);
            for (int r = 0; r < sys.NodeRows; r++)
                if (sys.RowNet[r].Equals(new NetId("mid"))) return x[r];
            throw new InvalidOperationException("no mid row");
        }

        /// <summary>The RC fixture, 1000 steps over one tau, trapezoidal.</summary>
        private static TransientResult RunRcStep()
        {
            var graph = new CircuitGraph();
            var vin = new NetId("vin"); var mid = new NetId("mid"); var gnd = new NetId("gnd");
            graph.AddNet(gnd, true); graph.AddNet(vin, false); graph.AddNet(mid, false);
            var prov = new Provenance(SourceKind.UserDefined, "self-test fixture");
            var elements = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v1"), ElementKind.VoltageSource,
                    vin, gnd, null, ParameterSpec.Exact("V", "V", 10.0, prov)),
                new LabElement(new ComponentInstanceId("r1"), ElementKind.Resistor,
                    vin, mid, ParameterSpec.Exact("R", "ohm", 1e3, prov)),
                new LabElement(new ComponentInstanceId("c1"), ElementKind.Capacitor,
                    mid, gnd, ParameterSpec.Exact("C", "F", 100e-9, prov))
            };
            return TransientSolver.RunStep(elements, graph, new ComponentInstanceId("v1"),
                0.0, 10.0, 1e-4 / 1000.0, 1000, IntegrationMethod.Trapezoidal);
        }
    }
}
