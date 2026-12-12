using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class MixedThermalLinearizationTests
    {
        private static ParameterSpec P(string name, string unit, double value)
        {
            return NonlinearStorageModelTests.P(name, unit, value);
        }
        private static PassiveModel Model(double capacity)
        {
            var coefficients = new Dictionary<string, ParameterSpec>();
            foreach (string key in PassiveModel.Keys)
            {
                string unit = key == "tcr" ? "1/K" : key.EndsWith("R", StringComparison.Ordinal) ? "ohm" : key.EndsWith("L", StringComparison.Ordinal) ? "H" : "F";
                coefficients.Add(key, P(key, unit, 0));
            }
            return new PassiveModel(ElementKind.Resistor, "constant-power analytic fixture", false, coefficients,
                new ResistorThermalModel(P("theta", "K/W", 100), P("capacity", "J/K", capacity), P("max", "degC", 125)));
        }
        public static void Run()
        {
            var graph = new CircuitGraph();
            var node = new NetId("n");
            var ground = new NetId("g");
            graph.AddNet(node, false);
            graph.AddNet(ground, true);
            var r = new ComponentInstanceId("r");
            var d = new ComponentInstanceId("d");
            var resistor = new LabElement(r, ElementKind.Resistor, node, ground, P("R", "ohm", 100));
            var voltage = new LabElement(new ComponentInstanceId("v"), ElementKind.VoltageSource, node, ground, null, P("V", "V", .05));
            var diode = new DiodeElement(d, node, ground, new DiodeModel(P("Is", "A", 1e-6), P("n", "", 1), null, 298.15, 298.15));
            var elements = new[] { resistor, voltage };
            var values = new ValueMap();
            values.Set(r, new PartValue(resistor.Primary, null, null, Model(.01)));
            var spec = new[] { new DiodeThermalSpecification(d, 0, 290, 350, "ideal fixed-temperature sink") };
            var capacities = DiodeThermalCapacityText.Parse("d|0.01|explicit test heat capacity");
            var links = new[] { new ThermalConductanceLink(r, d, .001, "analytic thermal coupling") };
            var settings = new DiodeThermalSettings(64, .5, 5, 1e-9);
            var report = MixedThermalLinearization.Run(graph, elements, values, new[] { diode }, spec, capacities, 25, settings, links);
            SelfTestHost.Check(report.States.Count == 1 && report.FixedTemperatureOwners.Count == 1 && report.Trials.Count == 5,
                "local thermal dynamics: fixed zero-theta sink removed, one baseline and central h/h2 perturbations actually solved");
            SelfTestHost.Check(report.DerivativeAgreementMet && Math.Abs(report.PowerJacobianWattsPerKelvin[0, 0]) < 1e-10 &&
                Math.Abs(report.DynamicMatrixPerSecond[0, 0] + 1.1) < 1e-8 && report.Classification.Contains("Sufficient local decay"),
                "local thermal dynamics: constant power analytic -(1/theta+G)/C and sufficient negative disc condition");
            SelfTestHost.Check(report.StaticSusceptibility.KelvinPerWatt != null &&
                Math.Abs(report.StaticSusceptibility.KelvinPerWatt[0, 0] - 1 / .011) < 1e-7,
                "local thermal dynamics: analytic incremental heat susceptibility includes conduction into fixed sink");
            values.Set(r, new PartValue(resistor.Primary, null, null, Model(.02)));
            var doubled = MixedThermalLinearization.Run(graph, elements, values, new[] { diode }, spec, capacities, 25, settings, links);
            SelfTestHost.Check(Math.Abs(doubled.DynamicMatrixPerSecond[0, 0] + .55) < 1e-8 &&
                Math.Abs(doubled.StaticSusceptibility.KelvinPerWatt[0, 0] - report.StaticSusceptibility.KelvinPerWatt[0, 0]) < 1e-8,
                "local thermal dynamics: doubled C halves decay rate but cannot change static thermal susceptibility");
            SelfTestHost.Check(DiodeThermalCapacityText.Parse(DiodeThermalCapacityText.Format(capacities))[0].JoulesPerKelvin == .01 &&
                report.ToCsv().Contains("incremental_K_per_W") && report.ToText().Contains("NOT instability"),
                "local thermal dynamics: explicit capacity roundtrip and qualified matrix/susceptibility export");
            bool refused = false;
            try { MixedThermalLinearization.Run(graph, elements, values, new[] { diode }, spec,
                new[] { new DiodeThermalCapacity(new ComponentInstanceId("other"), .01, "unmatched") }, 25, settings, links); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "local thermal dynamics: unmatched capacity cannot be silently attached to a diode");
            refused = false;
            try { DiodeThermalCapacityText.Parse("d|0|invalid zero capacity"); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "local thermal dynamics: zero heat capacity refuses instead of infinite dynamic matrix");
            SelfTestHost.Check(graph.Nets.Count == 2 && diode.Model.TemperatureKelvin == 298.15 && resistor.Primary.Typ == 100,
                "local thermal dynamics: perturbation solves do not commit original circuit state");
        }
    }
}
