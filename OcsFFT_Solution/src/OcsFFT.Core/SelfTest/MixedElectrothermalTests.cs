using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class MixedElectrothermalTests
    {
        private static ParameterSpec P(string name, string unit, double value)
        {
            return NonlinearStorageModelTests.P(name, unit, value);
        }
        private static PassiveModel ResistorModel(double tcr)
        {
            var coefficients = new Dictionary<string, ParameterSpec>();
            foreach (string key in PassiveModel.Keys)
            {
                string unit = key == "tcr" ? "1/K" : key.EndsWith("R", StringComparison.Ordinal) ? "ohm" :
                    key.EndsWith("L", StringComparison.Ordinal) ? "H" : "F";
                coefficients.Add(key, P(key, unit, key == "tcr" ? tcr : 0));
            }
            var thermal = new ResistorThermalModel(P("theta", "K/W", 100000), P("capacity", "J/K", .01), P("limit", "degC", 125));
            return new PassiveModel(ElementKind.Resistor, "explicit test equivalent", false, coefficients, thermal);
        }
        public static void Run()
        {
            var graph = new CircuitGraph();
            var input = new NetId("in");
            var node = new NetId("n");
            var ground = new NetId("g");
            graph.AddNet(input, false);
            graph.AddNet(node, false);
            graph.AddNet(ground, true);
            var source = new LabElement(new ComponentInstanceId("v"), ElementKind.VoltageSource, input, ground, null, P("V", "V", .1));
            var resistor = new LabElement(new ComponentInstanceId("r"), ElementKind.Resistor, input, node, P("R", "ohm", 1000));
            var elements = new[] { source, resistor };
            var values = new ValueMap();
            var model = ResistorModel(.01);
            values.Set(resistor.Owner, new PartValue(resistor.Primary, null, null, model));
            var diode = new DiodeElement(new ComponentInstanceId("d"), node, ground,
                new DiodeModel(P("Is", "A", 1e-6), P("n", "", 1), null, 310, 298.15));
            var spec = new DiodeThermalSpecification(diode.Owner, 10000, 290, 350, "explicit test assumption");
            var settings = new DiodeThermalSettings(32, .5, 5, 1e-7);
            var report = MixedElectrothermalDc.Solve(graph, elements, values, new[] { diode }, new[] { spec }, 25, settings);
            MixedEquilibriumIndexOptimizationTests.Compare(report,
                LegacyMixedElectrothermalDc.Solve(graph,elements,values,new[]{diode},new[]{spec},25,settings));
            var r = report.FinalRows[0];
            var d = report.FinalRows[1];
            SelfTestHost.Check(report.EquilibriumResidualMet && report.Nodes.Count == 2 && r.Kind == "resistor" && d.Kind == "diode" &&
                r.SolvedKelvin > 298.15 && d.SolvedKelvin > 298.15 && report.MaximumResidualKelvin <= settings.ResidualToleranceKelvin,
                "mixed thermal: resistor and diode actual thermal residuals meet together at a common electrical solve");
            double expectedR = 1000 * (1 + .01 * (r.SolvedKelvin - 298.15));
            SelfTestHost.Check(Math.Abs(r.ResistanceOhms.Value - expectedR) < 1e-9 && r.ResistanceOhms.Value > 1000 && !d.ResistanceOhms.HasValue,
                "mixed thermal: noncumulative resistor TCR update uses original nominal and actual temperature");
            SelfTestHost.Check(Math.Abs(r.Current - d.Current) < 1e-10 && Math.Abs(r.Voltage + d.Voltage - .1) < 1e-10 &&
                Math.Abs(.1 * r.Current - r.PowerWatts - d.PowerWatts) < 1e-11,
                "mixed thermal: shared bias obeys KCL/KVL and series power identity, not independent component guesses");
            SelfTestHost.Check(Math.Abs(r.TargetKelvin - (298.15 + 100000 * r.PowerWatts)) < 1e-10 &&
                Math.Abs(d.TargetKelvin - (298.15 + 10000 * d.PowerWatts)) < 1e-10,
                "mixed thermal: each node uses its own theta and actual solved dissipation");
            var summaries = report.SummarizeIterations();
            var heat = report.FinalHeatBalances();
            SelfTestHost.Check(summaries.Count == report.ElectricalSolves && summaries[summaries.Count - 1].NodeCount == 2 &&
                Math.Abs(summaries[summaries.Count - 1].TotalWatts - (r.PowerWatts + d.PowerWatts)) < 1e-14 && heat.Count == 2,
                "mixed thermal: complete common iteration summaries and final ambient heat balance ledger");
            var isothermalD = MixedElectrothermalDc.Solve(graph, elements, values, new[] { diode },
                new[] { new DiodeThermalSpecification(diode.Owner, 0, 290, 350, "fixed diode temperature") }, 25, settings);
            SelfTestHost.Check(isothermalD.FinalHeatBalances()[1].IdealIsothermalSink && isothermalD.FinalRows[1].SolvedKelvin == 298.15,
                "mixed thermal: zero diode theta is a fixed-temperature heat sink, not division by zero");
            var unresolved = MixedElectrothermalDc.Solve(graph, elements, values, new[] { diode }, new[] { spec }, 25,
                new DiodeThermalSettings(2, 1e-8, 5, 1e-12));
            SelfTestHost.Check(!unresolved.EquilibriumResidualMet && unresolved.ToText().Contains("NOT ACCEPTED AS MIXED EQUILIBRIUM"),
                "mixed thermal: tiny numerical updates and iteration limit cannot masquerade as all-node residual acceptance");
            bool refused = false;
            try { MixedElectrothermalDc.Solve(graph, elements, new ValueMap(), new[] { diode }, new[] { spec }, 25, settings); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "mixed thermal: missing configured resistor thermal binding refuses instead of silently solving diode-only mode");
            refused = false;
            try { MixedElectrothermalDc.Solve(graph, elements, values, new[] { diode }, new[] { spec }, 25, settings, new CancellationToken(true)); }
            catch (OperationCanceledException) { refused = true; }
            SelfTestHost.Check(refused, "mixed thermal: cancellation prevents partial publication");
            SelfTestHost.Check(graph.Nets.Count == 3 && diode.Model.TemperatureKelvin == 310 && resistor.Primary.Typ == 1000 &&
                report.ToCsv().Contains("heat_to_ambient_W"),
                "mixed thermal: original topology/models immutable and derived heat accounting survives CSV");
        }
    }
}
