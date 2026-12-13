using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ThermalPulseEvolutionTests
    {
        private static ParameterSpec P(string name, string unit, double value)
        {
            return NonlinearStorageModelTests.P(name, unit, value);
        }
        public static void Run()
        {
            var graph = new CircuitGraph();
            var n = new NetId("n");
            var g = new NetId("g");
            var r = new ComponentInstanceId("r");
            var d = new ComponentInstanceId("d");
            graph.AddNet(n, false);
            graph.AddNet(g, true);
            var source = new LabElement(new ComponentInstanceId("v"), ElementKind.VoltageSource, n, g, null, P("V", "V", .05));
            var resistor = new LabElement(r, ElementKind.Resistor, n, g, P("R", "ohm", 100));
            var coefficients = new Dictionary<string, ParameterSpec>();
            foreach (string key in PassiveModel.Keys)
            {
                string unit = key == "tcr" ? "1/K" : key.EndsWith("R", StringComparison.Ordinal) ? "ohm" : key.EndsWith("L", StringComparison.Ordinal) ? "H" : "F";
                coefficients.Add(key, P(key, unit, 0));
            }
            var thermal = new ResistorThermalModel(P("theta", "K/W", 100), P("capacity", "J/K", .01), P("max", "degC", 125));
            var model = new PassiveModel(ElementKind.Resistor, "pulse analytic fixture", false, coefficients, thermal);
            var values = new ValueMap();
            values.Set(r, new PartValue(resistor.Primary, null, null, model));
            var diode = new DiodeElement(d, n, g, new DiodeModel(P("Is", "A", 1e-6), P("n", "", 1), null, 298.15, 298.15));
            var specs = new[] { new DiodeThermalSpecification(d, 0, 290, 350, "ideal isothermal sink fixture") };
            var capacities = new[] { new DiodeThermalCapacity(d, .01, "explicit test capacity") };
            var settings = new DiodeThermalSettings(32, .5, 5, 1e-9);
            var evolution = new ThermalEvolutionSettings(1, .1, 1e-6, 1024);
            var pulse = new ThermalPowerPulse(r, .001, 0, .5, "explicit external heat fixture");
            var report = ThermalPulseEvolution.Run(graph, new[] { source, resistor }, values, new[] { diode }, specs, capacities,
                new ThermalConductanceLink[0], 25, settings, evolution, pulse);
            var reference = ThermalEvolutionOptimizationTests.LegacyRun(graph, new[] { source, resistor }, values,
                new[] { diode }, specs, capacities, new ThermalConductanceLink[0], 25, settings, evolution, pulse);
            ThermalEvolutionOptimizationTests.Compare(report, reference);
            var irregularEvolution = new ThermalEvolutionSettings(1, .16, 1e-6, 1024);
            var irregularPulse = new ThermalPowerPulse(r, .001, .23, .67, "Non-grid pulse boundaries scratch regression");
            var irregular = ThermalPulseEvolution.Run(graph, new[] { source, resistor }, values, new[] { diode },
                specs, capacities, new ThermalConductanceLink[0], 25, settings, irregularEvolution, irregularPulse);
            var irregularReference = ThermalEvolutionOptimizationTests.LegacyRun(graph, new[] { source, resistor }, values,
                new[] { diode }, specs, capacities, new ThermalConductanceLink[0], 25, settings, irregularEvolution, irregularPulse);
            ThermalEvolutionOptimizationTests.Compare(irregular, irregularReference);
            var temperatures = new double[report.InitialEquilibrium.Nodes.Count];
            for (int i = 0; i < temperatures.Length; i++) temperatures[i] = report.InitialEquilibrium.FinalRows[i].SolvedKelvin;
            ThermalElectricalPlanTests.Compare(PassiveNetwork.Compile(graph, new[] { source, resistor }, values, 25),
                new[] { diode }, report.InitialEquilibrium.Nodes, temperatures);
            double expected = report.InitialEquilibrium.FinalRows[0].SolvedKelvin;
            double previous = 0;
            foreach (var step in report.Steps)
            {
                double applied = previous < .5 ? .001 : 0;
                double target = 298.15 + 100 * (.05 * .05 / 100 + applied);
                expected = (expected + step.StepSeconds * target) / (1 + step.StepSeconds);
                previous = step.TimeSeconds;
            }
            var final = report.Rows[report.Rows.Count - 2];
            SelfTestHost.Check(Math.Abs(final.Kelvin - expected) < 1e-7 && final.TimeSeconds == 1 && report.Steps.Count >= 10,
                "thermal pulse: actual trajectory matches analytic backward-Euler RC recurrence, not falsely exact exponential");
            var audit = report.AuditEnergyLedger();
            SelfTestHost.Check(Math.Abs(audit.IntegratedExternalJoules - .0005) < 1e-14 &&
                Math.Abs(audit.FinalGlobalResidualJoules - audit.SummedNodeResidualJoules) < 1e-12,
                "thermal pulse: exact rectangular pulse energy and accepted-node/global residual closure");
            bool boundary = false;
            foreach (var step in report.Steps)
                boundary |= step.TimeSeconds == .5;
            SelfTestHost.Check(boundary && report.Rows[report.Rows.Count - 1].Kelvin == 298.15,
                "thermal pulse: exact pulse edge alignment and unchanged ideal fixed sink");
            bool refused = false;
            try { ThermalPulseEvolution.Run(graph, new[] { source, resistor }, values, new[] { diode }, specs, capacities,
                new ThermalConductanceLink[0], 25, settings, new ThermalEvolutionSettings(1, .1, 1e-6, 2), pulse); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "thermal pulse: exhausted DC budget returns no partial thermal trajectory");
            refused = false;
            try { ThermalPulseEvolution.Run(graph, new[] { source, resistor }, values, new[] { diode }, specs, capacities,
                new ThermalConductanceLink[0], 25, settings, evolution, pulse, new CancellationToken(true)); }
            catch (OperationCanceledException) { refused = true; }
            SelfTestHost.Check(refused, "thermal pulse: cancellation before accepted state publication");
            SelfTestHost.Check(report.ToCsv().Contains("analytic_pulse_J") && report.ToText().Contains("NOT the full coupled") &&
                graph.Nets.Count == 2 && resistor.Primary.Typ == 100,
                "thermal pulse: full energy ledger, explicit quasi-static limit and original model immutability");
        }
    }
}
