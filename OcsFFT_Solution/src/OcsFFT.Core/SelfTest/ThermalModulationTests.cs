using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ThermalModulationTests
    {
        private static ParameterSpec P(string name, string unit, double value)
        {
            return ParameterSpec.Exact(name, unit, value, new Provenance(SourceKind.UserDefined, "Analytic harmonic thermal fixture"));
        }
        private static PassiveModel Model(double tcr)
        {
            var coefficients = new Dictionary<string, ParameterSpec>();
            foreach (string key in PassiveModel.Keys)
            {
                string unit = key == "tcr" ? "1/K" : key.EndsWith("R", StringComparison.Ordinal) ? "ohm" : key.EndsWith("L", StringComparison.Ordinal) ? "H" : "F";
                coefficients.Add(key, P(key, unit, key == "tcr" ? tcr : 0));
            }
            return new PassiveModel(ElementKind.Resistor, "analytic thermal pole", false, coefficients,
                new ResistorThermalModel(P("theta", "K/W", 100), P("Cth", "J/K", .01), P("max", "degC", 125)));
        }
        private static void PreparedBalanceParity(ThermalModulationReport report)
        {
            var plan = new ThermalModulationBalance.Plan(report.Linearization, report.Request);
            var drive = (Complex[])plan.Drive.Clone();
            bool same = true;
            // Reverse order and repeat: no frequency-dependent state may leak
            // into the reusable equilibrium-only plan or retained points.
            for (int repeat = 0; repeat < 2; repeat++)
                for (int f = report.Points.Count - 1; f >= 0; f--)
                {
                    var expected = report.Points[f];
                    var actual = ThermalModulationBalance.Point(plan, report.Derivatives,
                        report.StiffnessWattsPerKelvin, expected.FrequencyHz, default(CancellationToken));
                    var fresh = ThermalModulationBalance.Point(report.Linearization, report.Derivatives, report.Request,
                        report.StiffnessWattsPerKelvin, expected.FrequencyHz, default(CancellationToken));
                    same &= actual.OutputVoltagePeak == expected.OutputVoltagePeak && actual.OutputVoltagePeak == fresh.OutputVoltagePeak &&
                        actual.MaximumRelativeHeatBalanceResidual == expected.MaximumRelativeHeatBalanceResidual &&
                        actual.MaximumRelativeLinearResidual == expected.MaximumRelativeLinearResidual &&
                        actual.ExcursionChecksMet == expected.ExcursionChecksMet;
                    for (int row = 0; row < drive.Length; row++)
                    {
                        same &= plan.Drive[row] == drive[row] &&
                            actual.StateTemperaturePeakKelvin[row] == expected.StateTemperaturePeakKelvin[row];
                        for (int col = 0; col < drive.Length; col++)
                            same &= actual.ImpedanceKelvinPerWatt[row, col] == expected.ImpedanceKelvinPerWatt[row, col] &&
                                actual.ImpedanceKelvinPerWatt[row, col] == fresh.ImpedanceKelvinPerWatt[row, col];
                    }
                    for (int row = 0; row < actual.Nodes.Count; row++)
                    {
                        var a = actual.Nodes[row]; var b = expected.Nodes[row];
                        same &= a.Owner == b.Owner && a.FixedTemperature == b.FixedTemperature &&
                            a.TemperaturePeakKelvin == b.TemperaturePeakKelvin && a.ExternalHeatPeakWatts == b.ExternalHeatPeakWatts &&
                            a.ElectricalPowerPeakWatts == b.ElectricalPowerPeakWatts && a.StoredHeatRatePeakWatts == b.StoredHeatRatePeakWatts &&
                            a.AmbientHeatPeakWatts == b.AmbientHeatPeakWatts && a.SurfaceHeatPeakWatts == b.SurfaceHeatPeakWatts &&
                            a.ConductedOutPeakWatts == b.ConductedOutPeakWatts && a.IsothermalSinkHeatPeakWatts == b.IsothermalSinkHeatPeakWatts &&
                            a.BalanceResidualPeakWatts == b.BalanceResidualPeakWatts && a.TerminalVoltagePeak == b.TerminalVoltagePeak &&
                            a.TerminalCurrentPeak == b.TerminalCurrentPeak && a.PredictedMinimumKelvin == b.PredictedMinimumKelvin &&
                            a.PredictedMaximumKelvin == b.PredictedMaximumKelvin;
                    }
                }
            SelfTestHost.Check(same,
                "prepared harmonic balance: repeated/reversed frequencies retain exact per-node heat ledger, impedances and original drive vector");
        }
        private static void Refuses(Action action, string label)
        {
            bool refused = false;
            try { action(); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "thermal modulation: " + label);
        }
        public static void Run()
        {
            var graph = new CircuitGraph();
            var n = new NetId("n");
            var g = new NetId("g");
            graph.AddNet(n, false);
            graph.AddNet(g, true);
            var r = new ComponentInstanceId("r");
            var d = new ComponentInstanceId("d");
            var resistor = new LabElement(r, ElementKind.Resistor, n, g, P("R", "ohm", 100));
            var source = new LabElement(new ComponentInstanceId("v"), ElementKind.VoltageSource, n, g, null, P("V", "V", .05));
            var elements = new List<LabElement> { resistor, source };
            var values = new ValueMap();
            values.Set(r, new PartValue(resistor.Primary, null, null, Model(0)));
            var diode = new DiodeElement(d, n, g, new DiodeModel(P("Is", "A", 1e-6), P("n", "", 1), null, 298.15, 298.15));
            var specs = new[] { new DiodeThermalSpecification(d, 0, 290, 350, "Ideal fixed-temperature heat sink") };
            var capacities = new[] { new DiodeThermalCapacity(d, .02, "Explicit capacity declaration, fixed sink not dynamic") };
            var links = new[] { new ThermalConductanceLink(r, d, .001, "Known contact conductance") };
            var surfaces = new[] { new ThermalSurfaceBoundary(r, .001, 0, 10, "Known added convection, independent theta path") };
            var numerical = new DiodeThermalSettings(64, .5, 5, 1e-10);
            var drive = new ThermalHarmonicDrive(r, 1e-6, 0, "=explicit incremental heat test");
            var request = new ThermalModulationRequest(.01, 100, 5, .01, 1e-12, new[] { drive }, "Quasi-static analytic pole");
            var report = ThermalModulation.Run(graph, elements, values, new[] { diode }, specs, capacities, 25, numerical,
                request, n, g, links, surfaces);
            bool analytic = true;
            foreach (var point in report.Points)
            {
                var expected = Complex.One / new Complex(.021, 2 * Math.PI * point.FrequencyHz * .01);
                analytic &= (point.ImpedanceKelvinPerWatt[0, 0] - expected).Magnitude < expected.Magnitude * 1e-8;
                analytic &= (point.StateTemperaturePeakKelvin[0] - 1e-6 * expected).Magnitude < 1e-12;
                analytic &= point.OutputVoltagePeak.Magnitude < 1e-12;
                analytic &= point.Nodes[1].FixedTemperature && point.Nodes[1].TemperaturePeakKelvin == Complex.Zero;
                analytic &= (point.Nodes[1].IsothermalSinkHeatPeakWatts - .001 * point.StateTemperaturePeakKelvin[0]).Magnitude < 1e-12;
            }
            SelfTestHost.Check(analytic && report.AllExcursionChecksMet && report.SufficientComputedDecayMet,
                "thermal modulation: analytic 1/(1/theta+G+hA+jwC), fixed-sink heat and constant-voltage readback");
            PreparedBalanceParity(report);
            var ports = report.HeatPorts();
            SelfTestHost.Check(ports.ThermalPorts[0].PrincipalPhaseDegrees < 0 && ports.ThermalPorts[1].SecantDelaySeconds > 0 &&
                ports.MaximumSuperpositionRelativeResidual < 1e-8 && report.FrequencyConditions()[0].ComputedConditionInfinity >= .999999,
                "thermal modulation: e+jwt phase lag, sampled delay, superposition and computed condition diagnostics");
            var phases = report.PhaseReadbacks(0, 4);
            double observedIncrement = phases[0].TemperatureIncrementKelvin;
            SelfTestHost.Check(Math.Abs(observedIncrement - report.Points[0].StateTemperaturePeakKelvin[0].Real) < 1e-12 &&
                phases.Count == 8 && phases[0].PredictedElectricalDissipationNonnegative,
                "thermal modulation: actual phasor phase projection and complete per-node heat reconstruction");
            var staticRequest = new ThermalModulationRequest(0, 0, 1, .01, 1e-12, new[] { drive }, "Static normalized susceptibility");
            var staticReport = ThermalModulation.Run(graph, elements, values, new[] { diode }, specs, capacities, 25, numerical,
                staticRequest, n, g, links, surfaces);
            SelfTestHost.Check(Math.Abs(staticReport.Points[0].ImpedanceKelvinPerWatt[0, 0].Real - 1 / .021) < 1e-8 &&
                staticReport.FrequencyConditions()[0].RelativeDistanceFromStaticInverse < 1e-8,
                "thermal modulation: zero-Hz complex solve agrees with independently computed static stiffness inverse");
            Refuses(() => staticReport.PhaseReadbacks(0), "zero-Hz susceptibility cannot be presented as a periodic transient");
            var parsed = ThermalModulationText.Parse(ThermalModulationText.Format(request));
            SelfTestHost.Check(parsed.RequireComputedDecay && parsed.Drives[0].PeakWatts == drive.PeakWatts &&
                report.ToCsv().Contains("'=explicit") && report.ToText().Contains("not ordinary electrical AC"),
                "thermal modulation: strict request roundtrip, spreadsheet safety and quasi-static scope labels");
            var excessive = new ThermalModulationRequest(.01, .01, 1, 1e-9, 0, new[] { drive }, "Intentionally too small peak budget");
            var flagged = ThermalModulation.Run(graph, elements, values, new[] { diode }, specs, capacities, 25, numerical,
                excessive, n, g, links, surfaces);
            SelfTestHost.Check(!flagged.AllExcursionChecksMet && !flagged.Points[0].Nodes[0].WithinRequestedPeakBudget,
                "thermal modulation: budget violation remains explicit rather than clipping a response into apparent validity");
            ObservableVoltageDerivative();
            TwoStateMatrix();
            Refuses(() => new ThermalModulationRequest(0, 1, 3, .01, 0, new[] { drive }, "invalid logarithmic sweep"), "zero-start log sweep refused");
            Refuses(() => new ThermalModulationRequest(1, 1, 1, .01, 0, new[] { drive, drive }, "duplicate"), "duplicate heat owner refused");
            Refuses(() => ThermalModulationText.Parse(ThermalModulationText.Format(request) + "decay|formal\n"), "duplicate decay policy refused");
            var sinkDrive = new ThermalModulationRequest(1, 1, 1, .01, 0,
                new[] { new ThermalHarmonicDrive(d, 1e-6, 0, "fixed sink") }, "Invalid dynamic drive");
            Refuses(() => ThermalModulation.Run(graph, elements, values, new[] { diode }, specs, capacities, 25, numerical,
                sinkDrive, n, g, links, surfaces), "driving fixed sink rejected before equilibrium solves");
            bool cancelled = false;
            try { ThermalModulation.Run(graph, elements, values, new[] { diode }, specs, capacities, 25, numerical, request, n, g,
                links, surfaces, cancellation: new CancellationToken(true)); }
            catch (OperationCanceledException) { cancelled = true; }
            SelfTestHost.Check(cancelled, "thermal modulation: cancelled schedule publishes no partial harmonic report");
            SelfTestHost.Check(graph.NetCount == 2 && resistor.Primary.Typ == 100 && source.Source.Typ == .05 && diode.Model.TemperatureKelvin == 298.15,
                "thermal modulation: derivative/harmonic analysis leaves original graph, values and diode temperature untouched");
            Complex original = report.Points[0].OutputVoltagePeak;
            report.Points[0].OutputVoltagePeak = Complex.One;
            bool tamper = false;
            try { report.Validate(); }
            catch (InvalidOperationException) { tamper = true; }
            report.Points[0].OutputVoltagePeak = original;
            SelfTestHost.Check(tamper, "thermal modulation: changed retained output rejected before export");
        }
        private static void TwoStateMatrix()
        {
            var states = new[]
            {
                new ThermalDynamicState { CapacityJoulesPerKelvin = 1 },
                new ThermalDynamicState { CapacityJoulesPerKelvin = 2 }
            };
            var k = new double[,] { { 2, -1 }, { -1, 3 } };
            const double f = .1;
            var system = new ThermalComplexSystem(k, states, f);
            var inverse = system.Inverse(CancellationToken.None);
            var repeated = system.Inverse(CancellationToken.None);
            bool unchanged = true;
            for (int row = 0; row < 2; row++)
                for (int col = 0; col < 2; col++)
                    unchanged &= inverse[row, col] == repeated[row, col];
            SelfTestHost.Check(unchanged, "thermal optimization: reused inverse drive buffer resets every previous unit-heat column");
            var a = new Complex(2, 2 * Math.PI * f);
            var b = new Complex(3, 4 * Math.PI * f);
            var determinant = a * b - 1;
            SelfTestHost.Check((inverse[0, 0] - b / determinant).Magnitude < 1e-12 &&
                (inverse[1, 1] - a / determinant).Magnitude < 1e-12 && (inverse[0, 1] - 1 / determinant).Magnitude < 1e-12 &&
                (inverse[0, 1] - inverse[1, 0]).Magnitude < 1e-12, "thermal modulation: independent complex two-state inverse and reciprocal passive thermal link");
        }
        private static void ObservableVoltageDerivative()
        {
            var graph = new CircuitGraph();
            var input = new NetId("in");
            var output = new NetId("out");
            var ground = new NetId("g");
            graph.AddNet(input, false);
            graph.AddNet(output, false);
            graph.AddNet(ground, true);
            var r = new ComponentInstanceId("r");
            var d = new ComponentInstanceId("d");
            var primary = P("R", "ohm", 100);
            var elements = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v"), ElementKind.VoltageSource, input, ground, null, P("V", "V", .05)),
                new LabElement(r, ElementKind.Resistor, input, output, primary),
                new LabElement(new ComponentInstanceId("load"), ElementKind.Resistor, output, ground, P("R", "ohm", 100))
            };
            var values = new ValueMap();
            values.Set(r, new PartValue(primary, null, null, Model(.01)));
            var diode = new DiodeElement(d, input, ground, new DiodeModel(P("Is", "A", 1e-6), P("n", "", 1), null, 298.15, 298.15));
            var request = new ThermalModulationRequest(.1, 1, 3, .01, 0,
                new[] { new ThermalHarmonicDrive(r, 1e-7, 1e-7, "Small complex heat phasor") }, "Quasi-static loaded divider");
            var report = ThermalModulation.Run(graph, elements, values, new[] { diode },
                new[] { new DiodeThermalSpecification(d, 0, 290, 350, "Fixed diode") },
                new[] { new DiodeThermalCapacity(d, .02, "Declared diode C") }, 25, new DiodeThermalSettings(64, 1, 5, 1e-10), request, output, ground,
                derivativeStepKelvin: 1e-4);
            // Self heating is only about 0.000625 K above the ambient lower
            // bound. The default 0.001 K step selects a forward stencil;
            // its O(h) error is not the infinitesimal analytic derivative.
            // Use a smaller, interior central stencil for this analytic check.
            SelfTestHost.Check(report.Linearization.States[0].DifferenceScheme.StartsWith("central", StringComparison.Ordinal),
                "thermal modulation: analytic divider fixture uses an interior central temperature stencil");
            double resistance = report.Linearization.Equilibrium.FinalRows[0].ResistanceOhms.Value;
            double expected = -.05 * 100 / Math.Pow(resistance + 100, 2);
            bool matched = Math.Abs(report.Derivatives.OutputVoltagePerKelvin[0] - expected) < 1e-10;
            foreach (var point in report.Points)
                matched &= (point.OutputVoltagePeak - expected * point.StateTemperaturePeakKelvin[0]).Magnitude < 1e-12;
            SelfTestHost.Check(matched, "thermal modulation: analytic loaded-divider dVdc/dT and complex thermal-to-voltage projection",
                "scheme=" + report.Linearization.States[0].DifferenceScheme + "; step_K=" +
                report.Linearization.States[0].PerturbationKelvin.ToString("G17", System.Globalization.CultureInfo.InvariantCulture) +
                "; measured_V_per_K=" + report.Derivatives.OutputVoltagePerKelvin[0].ToString("G17", System.Globalization.CultureInfo.InvariantCulture) +
                "; expected_V_per_K=" + expected.ToString("G17", System.Globalization.CultureInfo.InvariantCulture));
        }
    }
}
