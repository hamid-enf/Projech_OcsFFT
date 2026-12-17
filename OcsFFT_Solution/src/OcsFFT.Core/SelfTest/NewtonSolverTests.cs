// =====================================================================
// ENF OcsFFT — Core / SelfTest / NewtonSolverTests.cs
// ---------------------------------------------------------------------
// R297 Phase 1 step 5: the diode clipper, and the difference between
// "converged" and "correct".
//
// The audit's acceptance is "the diode clipper converges from a cold start and
// the residual falls every iteration". Both halves are checked here, and the
// second one is checked as a FACT about the iteration log rather than an
// intention: `ResidualFellEveryIteration` walks the recorded residuals and the
// test asserts it is true. That property is not free — a plainly damped Newton
// rises at iteration 3 from a cold start, which is why `pnjlim` and a line
// search are in the solver.
//
// The third case is the one that would be missed: a model with the WRONG
// saturation current converges perfectly. Measured: Is = 1e-14 gives 0.6925 V,
// Is = 1e-13 gives 0.6334 V, Is = 1e-12 gives 0.5742 V — a 17 % error with a
// clean bill of health. Only an absolute check against an independently
// computed answer catches that, so one is here.
//
// Every number was computed by bisection on the same equation before the
// assertion was written; the arithmetic is beside it.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class NewtonSolverTests
    {
        public static void Run()
        {
            NewtonWorkspaceOptimizationTests.Run();
            TheThermalVoltageIsDerivedNotTyped();
            TheBareShockleyModelDoesNotInventBreakdown();
            TheCriticalVoltageMatchesItsDefinition();
            TheClipperConvergesFromAColdStart();
            TheResidualFallsEveryIterationFromEveryStart();
            TheAnswerMatchesAnIndependentSolution();
            ZeroResidualDoesNotAcceptASingularOperatingPoint();
            DcAssemblyEnforcesParameterValidity();
            DcRejectsExplicitReverseVoltageExtrapolation();
            EmptyOperatingPointIsAValidEmptySolution();
        }

        /// <summary>
        /// Vt = kT/q. At 300 K that is 25.85199978… mV, and at 0 °C it is
        /// 23.5356 mV. A simulator with a hard-coded 26 mV "works" everywhere
        /// and is wrong at both ends, so the value is derived and this pins it.
        /// </summary>
        private static void TheThermalVoltageIsDerivedNotTyped()
        {
            DiodeModel d = MakeDiode();
            double expected = 1.380649e-23 * 300.0 / 1.602176634e-19;
            SelfTestHost.Check(Math.Abs(d.ThermalVoltage - expected) < 1e-15,
                "newton: Vt at 300 K equals kT/q",
                "got " + d.ThermalVoltage.ToString("R", CultureInfo.InvariantCulture));

            // 0 °C must give a different, smaller Vt.
            DiodeModel cold = MakeDiode(273.15);
            SelfTestHost.Check(cold.ThermalVoltage < d.ThermalVoltage,
                "newton: a colder junction has a smaller thermal voltage");
            // kT/q at T = 273.15 K with the SI 2019 exact constants:
            //   1.380649e-23 · 273.15 / 1.602176634e-19 = 0.023538245805 V
            // The assertion used to say 23.5352 mV and check it to 1e-6, i.e.
            // it demanded a number 3.0e-6 away from the physics -- so it failed
            // on a correct implementation. A tolerance tighter than the error
            // in your own constant is a test that only passes by luck.
            double expectedVt = 1.380649e-23 * 273.15 / 1.602176634e-19;
            SelfTestHost.Check(Math.Abs(cold.ThermalVoltage - expectedVt) < 1e-12,
                "newton: Vt at 0 C is 23.538246 mV",
                "got " + cold.ThermalVoltage.ToString("R", CultureInfo.InvariantCulture));

            // And the saturation current rises steeply with temperature.
            double hot = d.SaturationCurrentAt(373.15);
            SelfTestHost.Check(hot > 1000.0 * d.SaturationCurrent.Typ,
                "newton: Is rises by more than 1000x from 300 K to 100 C",
                "Is(373.15) = " + hot.ToString("G6", CultureInfo.InvariantCulture));
        }

        private static void TheBareShockleyModelDoesNotInventBreakdown()
        {
            DiodeModel bare = MakeDiode();
            double conductance;
            double reverseCurrent=bare.Current(-0.2,out conductance);
            bool validityAccepted=true;
            try { bare.CheckValidity(-0.2); }
            catch(InvalidOperationException) { validityAccepted=false; }
            bool finiteReverse=validityAccepted&&double.IsFinite(reverseCurrent)&&double.IsFinite(conductance)
                &&Math.Abs(reverseCurrent+bare.SaturationCurrent.Typ)<bare.SaturationCurrent.Typ*1e-3;
            SelfTestHost.Check(finiteReverse,
                "newton: bare Shockley law retains finite reverse leakage without an invented avalanche knee");

            var provenance=new Provenance(SourceKind.UserDefined,"explicit diode voltage-window fixture");
            var extension=new JunctionExtension(
                ParameterSpec.Exact("BV","V",0,provenance),
                ParameterSpec.Exact("IBV","A",0,provenance),
                ParameterSpec.Exact("VbrSlope","V",0,provenance),
                ParameterSpec.Exact("BVtemp","V/K",0,provenance),
                ParameterSpec.Exact("Iphoto","A",0,provenance),
                ParameterSpec.Exact("Vmin","V",-.15,provenance),
                ParameterSpec.Exact("Vmax","V",1.0,provenance),
                "Explicit test-only terminal validity interval");
            var bounded=MakeDiode(extension:extension);
            bool accepted=true;
            try { bounded.CheckValidity(-0.1); }
            catch(InvalidOperationException) { accepted=false; }
            SelfTestHost.Check(accepted,"newton: explicit diode voltage window accepts an in-range reverse bias");
            bool refused=false;
            try { bounded.CheckValidity(-0.2); }
            catch(InvalidOperationException ex)
            { refused=ex.Message.IndexOf("explicit model interval",StringComparison.OrdinalIgnoreCase)>=0; }
            SelfTestHost.Check(refused,
                "newton: an explicitly declared diode voltage window refuses reverse extrapolation");
        }

        /// <summary>
        /// vcrit = n·Vt·ln(n·Vt/(√2·Is)). With n = 1, Vt = 25.852 mV and
        /// Is = 1e-14 A that is 0.7299118… V. This is the voltage above which
        /// the model is linearised, so getting it wrong changes every answer
        /// near the knee.
        /// </summary>
        private static void TheCriticalVoltageMatchesItsDefinition()
        {
            DiodeModel d = MakeDiode();
            double v = d.Nvt;
            double expected = v * Math.Log(v / (Math.Sqrt(2.0) * 1e-14));
            SelfTestHost.Check(Math.Abs(d.CriticalVoltage - expected) < 1e-12,
                "newton: the critical voltage matches n·Vt·ln(n·Vt/(sqrt2·Is))",
                "got " + d.CriticalVoltage.ToString("R", CultureInfo.InvariantCulture));
            SelfTestHost.Check(Math.Abs(d.CriticalVoltage - 0.7299118350988295) < 1e-12,
                "newton: and its value is 0.729912 V for the fixture diode");
        }

        /// <summary>The audit's acceptance test, from a cold start at 0 V.</summary>
        private static void TheClipperConvergesFromAColdStart()
        {
            CircuitGraph graph;
            MnaSystem sys;
            List<DiodeElement> diodes;
            BuildClipper(out graph, out sys, out diodes);

            NewtonResult r = NewtonSolver.Solve(sys, diodes, null);
            SelfTestHost.Check(r.Ok, "newton: the clipper converges from a cold start",
                r.FailureDetail);
            if (!r.Ok) return;

            SelfTestHost.CheckEqual(NewtonStatus.Converged, r.Status,
                "newton: no Gmin or source stepping was needed for this circuit");
            SelfTestHost.Check(r.Iterations < 30,
                "newton: and it takes under 30 iterations",
                "took " + r.Iterations.ToString(CultureInfo.InvariantCulture));

            // A converged residual is not a small number by luck: it must be
            // below the tolerance times the source scale.
            SelfTestHost.Check(r.FinalResidual <= 1e-12 * 5.0,
                "newton: the final residual is below the tolerance",
                "residual " + r.FinalResidual.ToString("G4", CultureInfo.InvariantCulture));
        }

        /// <summary>
        /// The audit says the residual must fall every iteration. This is
        /// asserted as a property of the log, from six different starting
        /// points including two absurd ones.
        ///
        /// Measured to 1e-12, node row starting at: 0 V → 9 iterations,
        /// 0.7 V → 4, 100 V → 6, −10 V → 9. Without junction limiting the
        /// 100 V case creeps down at a fixed linear rate and needs thousands;
        /// without the line search the cold start RISES at iteration 3
        /// (4.5e-3 → 4.6e-2), which is why both are in the solver.
        /// </summary>
        private static void TheResidualFallsEveryIterationFromEveryStart()
        {
            CircuitGraph graph;
            MnaSystem sys;
            List<DiodeElement> diodes;
            BuildClipper(out graph, out sys, out diodes);

            // Find the node's row rather than assuming it. Element order
            // decides the numbering, and here row 0 is "vin", not "node" --
            // starting the wrong unknown at 100 V would test nothing.
            int nodeRow = -1;
            // CS0136: a `for (int r ...)` here shadowed the NewtonResult `r`
            // above. Renamed rather than reusing the outer name -- a loop
            // index that means "solver result" is confusing even where C#
            // would allow it.
            for (int row = 0; row < sys.NodeRows; row++)
                if (sys.RowNet[row].Equals(new NetId("node"))) nodeRow = row;
            SelfTestHost.Check(nodeRow >= 0, "newton: the clipper has a node row");
            if (nodeRow < 0) return;

            double[] starts = { 0.0, 1.0, 5.0, 100.0, -10.0, 0.7 };
            for (int i = 0; i < starts.Length; i++)
            {
                var guess = new double[sys.Order];
                guess[nodeRow] = starts[i];
                NewtonResult r = NewtonSolver.Solve(sys, diodes, guess);
                string tag = starts[i].ToString("G4", CultureInfo.InvariantCulture);

                SelfTestHost.Check(r.Ok,
                    "newton: the clipper converges from " + tag + " V", r.FailureDetail);
                if (!r.Ok) continue;

                SelfTestHost.Check(r.ResidualFellEveryIteration,
                    "newton: the residual fell at EVERY iteration from " + tag + " V",
                    ResidualTrace(r));

                SelfTestHost.Check(Math.Abs(r.X[nodeRow] - 0.6925436274935302) < 1e-8,
                    "newton: and every start reaches the same answer from " + tag + " V",
                    "got " + r.X[nodeRow].ToString("R", CultureInfo.InvariantCulture));
            }
        }

        /// <summary>
        /// The answer checked against bisection on the same equation, which
        /// shares no code with Newton:
        ///
        ///     (5 − v)/1000 = 1e-14·(exp(v/Vt) − 1)
        ///
        /// bisects to v = 0.6925436274935302 V with the two currents agreeing
        /// to 1.5e-17 A. A model with the wrong Is also converges, to
        /// 0.574 V at Is = 1e-12, so this absolute check is the one that
        /// separates "the iteration works" from "the physics is right".
        /// </summary>
        private static void TheAnswerMatchesAnIndependentSolution()
        {
            CircuitGraph graph;
            MnaSystem sys;
            List<DiodeElement> diodes;
            BuildClipper(out graph, out sys, out diodes);

            NewtonResult r = NewtonSolver.Solve(sys, diodes, null);
            SelfTestHost.Check(r.Ok, "newton: the independent-solution case ran", r.FailureDetail);
            if (!r.Ok) return;

            int nodeRow = -1;
            // CS0136: a `for (int r ...)` here shadowed the NewtonResult `r`
            // above. Renamed rather than reusing the outer name -- a loop
            // index that means "solver result" is confusing even where C#
            // would allow it.
            for (int row = 0; row < sys.NodeRows; row++)
                if (sys.RowNet[row].Equals(new NetId("node"))) nodeRow = row;
            SelfTestHost.Check(nodeRow >= 0, "newton: the node row is found");
            if (nodeRow < 0) return;
            double vNode = r.X[nodeRow];

            const double bisectionAnswer = 0.6925436274935302;
            SelfTestHost.Check(Math.Abs(vNode - bisectionAnswer) < 1e-9,
                "newton: the clipper voltage matches a bisection solution",
                "Newton " + vNode.ToString("R", CultureInfo.InvariantCulture)
                + " vs bisection " + bisectionAnswer.ToString("R", CultureInfo.InvariantCulture));

            // The two currents must balance at the answer, which is the
            // equation being solved and not a restatement of the code.
            double iResistor = (5.0 - vNode) / 1e3;
            double g;
            double iDiode = diodes[0].Model.Current(vNode, out g);
            // Measured difference at the converged answer: 4.2e-13 A on a
            // 4.3 mA current, i.e. 1e-10 relative. Asserting 1e-14 would fail
            // on a correct solve, and the tolerance is the residual's, not a
            // round number.
            SelfTestHost.Check(Math.Abs(iResistor - iDiode) < 1e-11,
                "newton: at the answer the resistor and diode currents agree to 1e-10 relative",
                "resistor " + iResistor.ToString("R", CultureInfo.InvariantCulture)
                + " vs diode " + iDiode.ToString("R", CultureInfo.InvariantCulture));
        }

        private static void EmptyOperatingPointIsAValidEmptySolution()
        {
            var empty = new MnaSystem
            {
                A = new double[0, 0],
                B = Array.Empty<double>(),
                RowLabels = Array.Empty<string>(),
                RowNet = Array.Empty<NetId>(),
                NodeRows = 0,
                BranchRows = 0
            };
            NewtonResult result = NewtonSolver.Solve(empty, null);
            SelfTestHost.Check(result.Status == NewtonStatus.Converged
                && result.X != null && result.X.Length == 0,
                "newton: an empty zero-unknown operating point is handled as an empty solution",
                result.FailureDetail);
        }

        private static void DcRejectsExplicitReverseVoltageExtrapolation()
        {
            var graph = new CircuitGraph();
            NetId ground = new NetId("gnd");
            NetId input = new NetId("input");
            graph.AddNet(ground, true);
            graph.AddNet(input, false);
            var provenance = new Provenance(SourceKind.UserDefined, "reverse-breakdown fixture");
            var elements = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v1"), ElementKind.VoltageSource,
                    input, ground, null, ParameterSpec.Exact("V", "V", -1.0, provenance))
            };
            var boundedProvenance=new Provenance(SourceKind.UserDefined,"reverse-validity fixture");
            var boundedExtension=new JunctionExtension(
                ParameterSpec.Exact("BV","V",0,boundedProvenance),
                ParameterSpec.Exact("IBV","A",0,boundedProvenance),
                ParameterSpec.Exact("VbrSlope","V",0,boundedProvenance),
                ParameterSpec.Exact("BVtemp","V/K",0,boundedProvenance),
                ParameterSpec.Exact("Iphoto","A",0,boundedProvenance),
                ParameterSpec.Exact("Vmin","V",-.5,boundedProvenance),
                ParameterSpec.Exact("Vmax","V",1.0,boundedProvenance),
                "Explicit reverse-voltage operating interval");
            var diodes = new List<DiodeElement>
            {
                new DiodeElement(new ComponentInstanceId("d1"), input, ground, MakeDiode(extension:boundedExtension))
            };

            NewtonResult result = NewtonSolver.Solve(
                MnaAssembler.AssembleDc(elements, graph, out AssemblyFailure failure, out string detail),
                diodes);
            SelfTestHost.Check(result.Status == NewtonStatus.Failed
                && result.FailureDetail.IndexOf("explicit model interval", StringComparison.OrdinalIgnoreCase) >= 0,
                "newton: an explicitly bounded diode is not accepted outside its declared reverse-voltage interval",
                result.FailureDetail);
        }

        private static void DcAssemblyEnforcesParameterValidity()
        {
            var provenance = new Provenance(SourceKind.UserDefined, "validity test");
            ParameterSpec bounded = ParameterSpec.Exact("V", "V", 5.0, provenance)
                .ValidWithin(-1.0, 1.0);
            ParameterSpec swept = bounded.WithExactValue(0.5, bounded.Provenance);
            SelfTestHost.Check(swept.Validity != null
                && swept.Validity.Min == -1.0 && swept.Validity.Max == 1.0,
                "dc: replacing a source value preserves its declared validity range");

            var graph = new CircuitGraph();
            NetId ground = new NetId("gnd");
            NetId input = new NetId("in");
            graph.AddNet(ground, true);
            graph.AddNet(input, false);
            var elements = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v1"), ElementKind.VoltageSource,
                    input, ground, null, bounded)
            };

            AssemblyFailure failure;
            string detail;
            MnaSystem system = MnaAssembler.AssembleDc(elements, graph, out failure, out detail);
            SelfTestHost.Check(system == null && failure == AssemblyFailure.OutOfValidityRange
                && detail.IndexOf("validity range", StringComparison.OrdinalIgnoreCase) >= 0,
                "dc: operating-point assembly reports a source value outside its declared model range",
                detail);
        }

        private static void ZeroResidualDoesNotAcceptASingularOperatingPoint()
        {
            // At a DC operating point, an ideal capacitor is open. An isolated
            // node can therefore have A=[0], b=[0] and x=0: the residual is
            // exactly zero even though its voltage is indeterminate.
            var singular = new MnaSystem
            {
                A = new double[,] { { 0.0 } },
                B = new[] { 0.0 },
                RowLabels = new[] { "node:floating" },
                RowNet = new[] { new NetId("floating") },
                NodeRows = 1,
                BranchRows = 0
            };
            NewtonResult refused = NewtonSolver.Solve(singular, null);
            SelfTestHost.Check(refused.Status == NewtonStatus.Failed,
                "newton: a zero residual with a singular Jacobian is not a valid operating point",
                refused.FailureDetail);
            SelfTestHost.Check(refused.FailureDetail.IndexOf("singular", StringComparison.OrdinalIgnoreCase) >= 0,
                "newton: the singular zero-residual refusal explains the missing unique solution",
                refused.FailureDetail);

            // A well-posed zero-source system at its exact solution must still
            // be accepted; the rank check is not a blanket zero-voltage refusal.
            var valid = new MnaSystem
            {
                A = new double[,] { { 2.0 } },
                B = new[] { 0.0 },
                RowLabels = new[] { "node:referenced" },
                RowNet = new[] { new NetId("referenced") },
                NodeRows = 1,
                BranchRows = 0
            };
            NewtonResult accepted = NewtonSolver.Solve(valid, null);
            SelfTestHost.Check(accepted.Status == NewtonStatus.Converged,
                "newton: a nonsingular zero-residual operating point remains accepted",
                accepted.FailureDetail);
        }

        // =================================================================
        // Fixtures
        // =================================================================

        private static DiodeModel MakeDiode(double temperatureKelvin = 300.0,JunctionExtension extension=null)
        {
            var prov = new Provenance(SourceKind.UserDefined, "self-test fixture");
            return new DiodeModel(
                ParameterSpec.Exact("Is", "A", 1e-14, prov),
                ParameterSpec.Exact("n", "", 1.0, prov),
                null,
                temperatureKelvin,
                extension:extension);
        }

        /// <summary>
        /// A clipper: 5 V ideal source → 1 kΩ → node → diode → ground.
        ///
        /// Two unknowns: v(node) and the source's branch current. The diode is
        /// the only nonlinear element, which is the smallest circuit that still
        /// requires Newton.
        /// </summary>
        private static void BuildClipper(out CircuitGraph graph, out MnaSystem sys,
                                         out List<DiodeElement> diodes)
        {
            graph = new CircuitGraph();
            var vin = new NetId("vin");
            var node = new NetId("node");
            var gnd = new NetId("gnd");
            graph.AddNet(gnd, true);
            graph.AddNet(vin, false);
            graph.AddNet(node, false);

            var prov = new Provenance(SourceKind.UserDefined, "self-test fixture");
            var elements = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v1"), ElementKind.VoltageSource,
                    vin, gnd, null, ParameterSpec.Exact("V", "V", 5.0, prov)),
                new LabElement(new ComponentInstanceId("r1"), ElementKind.Resistor,
                    vin, node, ParameterSpec.Exact("R", "ohm", 1e3, prov))
                // The diode is NOT in the linear list: Newton stamps its
                // current and its conductance into the residual and the
                // Jacobian. A zero-ohm "placeholder" would stamp 1e12 S and
                // short the node to ground -- it would converge beautifully to
                // 0 V, which is exactly the kind of plausible wrong answer
                // this round exists to exclude.
            };

            AssemblyFailure failure; string detail;
            sys = MnaAssembler.AssembleDc(elements, graph, out failure, out detail);
            if (sys == null)
                throw new InvalidOperationException("fixture failed to assemble: " + detail);

            diodes = new List<DiodeElement>
            {
                new DiodeElement(new ComponentInstanceId("d1"), node, gnd, MakeDiode())
            };
        }

        private static string ResidualTrace(NewtonResult r)
        {
            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < r.History.Count && i < 14; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(r.History[i].Residual.ToString("G3", CultureInfo.InvariantCulture));
            }
            return "residuals: " + sb;
        }
    }
}
