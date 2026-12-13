using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ThermalConductionTests
    {
        private static ParameterSpec P(string name, string unit, double value)
        {
            return NonlinearStorageModelTests.P(name, unit, value);
        }
        public static void Run()
        {
            var r = new ComponentInstanceId("r");
            var d = new ComponentInstanceId("d");
            var nodes = new[] { new MixedThermalNode { Component = r }, new MixedThermalNode { Component = d } };
            var link = new ThermalConductanceLink(r, d, 2, "analytic link fixture");
            var network = new ThermalConductanceNetwork(nodes, new[] { link });
            var sample = network.AtTemperatures(new[] { 310.0, 300.0 }, 0);
            SelfTestHost.Check(sample.NetOutwardWatts[0] == 20 && sample.NetOutwardWatts[1] == -20 && sample.InternalExchangeClosureWatts == 0,
                "thermal conduction: paired directed heat has exact opposite node signs and no internal power generation");
            var matrix = network.ConductanceLaplacian();
            SelfTestHost.Check(matrix[0, 0] == 2 && matrix[1, 1] == 2 && matrix[0, 1] == -2 && matrix[1, 0] == -2,
                "thermal conduction: symmetric zero-row-sum Laplacian reproduces Qout=L*T");
            var reverse = network.AtTemperatures(new[] { 300.0, 310.0 }, 0);
            SelfTestHost.Check(reverse.Flows[0].FromToWatts == -20 && network.ConnectedGroups(nodes).Count == 1,
                "thermal conduction: reverse temperature gradient reverses signed heat, not link membership");
            var parsed = ThermalLinkText.Parse("# explicit request\nr|d|0.001|test assumption\n");
            SelfTestHost.Check(ThermalLinkText.Parse(ThermalLinkText.Format(parsed))[0].WattsPerKelvin == .001,
                "thermal conduction: invariant request text roundtrip preserves conductance and attribution");
            bool refused = false;
            try { ThermalLinkText.Parse("r|d|1|first\nd|r|2|duplicate"); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "thermal conduction: reversed duplicate owner pair cannot double-count heat path");
            var graph = new CircuitGraph();
            var n = new NetId("n");
            var g = new NetId("g");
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
            var model = new PassiveModel(ElementKind.Resistor, "test thermal resistor", false, coefficients, thermal);
            var values = new ValueMap();
            values.Set(r, new PartValue(resistor.Primary, null, null, model));
            var diode = new DiodeElement(d, n, g, new DiodeModel(P("Is", "A", 1e-6), P("n", "", 1), null, 298.15, 298.15));
            var spec = new DiodeThermalSpecification(d, 0, 290, 350, "ideal isothermal sink fixture");
            var report = MixedElectrothermalDc.Solve(graph, new[] { source, resistor }, values, new[] { diode }, new[] { spec }, 25,
                new DiodeThermalSettings(64, .5, 5, 1e-9), thermalLinks: parsed);
            double expectedRise = 100 * (.05 * .05 / 100) / (1 + 100 * .001);
            SelfTestHost.Check(report.EquilibriumResidualMet && Math.Abs(report.FinalRows[0].SolvedKelvin - (298.15 + expectedRise)) < 1e-8 &&
                report.FinalRows[1].SolvedKelvin == 298.15,
                "thermal conduction: analytic constant-power resistor rise reduced by explicit link into zero-theta diode sink");
            MixedEquilibriumIndexOptimizationTests.Compare(report,
                LegacyMixedElectrothermalDc.Solve(graph,new[]{source,resistor},values,new[]{diode},new[]{spec},25,
                    new DiodeThermalSettings(64,.5,5,1e-9),thermalLinks:parsed));
            ConductionAuditOptimizationTests.Compare(report);
            var audit = report.AuditConduction();
            SelfTestHost.Check(report.LinkHistory.Count == report.ElectricalSolves && audit[audit.Count - 1].EntropyProductionWattsPerKelvin > 0 &&
                Math.Abs(audit[audit.Count - 1].NetInternalExchangeWatts) < 1e-15 &&
                report.FinalHeatBalances()[1].HeatToAmbientWatts > report.FinalRows[1].PowerWatts,
                "thermal conduction: isothermal sink removes received heat as well as its own power, with nonnegative link entropy");
            SelfTestHost.Check(report.ToCsv().Contains("conduction_L_W_per_K") && report.ToText().Contains("explicit user assumptions"),
                "thermal conduction: full flow/Laplacian audit and no inferred calibration exported");
        }
    }
}
