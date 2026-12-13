using System;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class DiodeThermalEquilibriumTests
    {
        private static ParameterSpec P(string name, string unit, double value)
        {
            return NonlinearStorageModelTests.P(name, unit, value);
        }
        public static void Run()
        {
            var graph = new CircuitGraph();
            var node = new NetId("n");
            var ground = new NetId("g");
            graph.AddNet(node, false);
            graph.AddNet(ground, true);
            var voltage = new LabElement(new ComponentInstanceId("v"), ElementKind.VoltageSource, node, ground, null, P("DC", "V", .1));
            var diode = new DiodeElement(new ComponentInstanceId("d"), node, ground,
                new DiodeModel(P("Is", "A", 1e-6), P("n", "", 1), null, 310, 298.15));
            var spec = new DiodeThermalSpecification(diode.Owner, 1000, 290, 350, "explicit analytic test assumption");
            var settings = new DiodeThermalSettings(32, .5, 5, 1e-7);
            var report = DiodeThermalEquilibrium.Solve(graph, new[] { voltage }, new ValueMap(), new[] { diode },
                new[] { spec }, 25, settings);
            var reference = LegacyDiodeThermalEquilibrium.Solve(graph,new[]{voltage},new ValueMap(),new[]{diode},new[]{spec},25,settings);
            SelfTestHost.Check(report.ToCsv()==reference.ToCsv()&&report.ToText()==reference.ToText()&&report.History.Count==reference.History.Count,
                "diode thermal scratch: original complete report/iteration history retained");
            var row = report.FinalRows[0];
            SelfTestHost.Check(report.EquilibriumResidualMet && row.SolvedKelvin > 298.15 &&
                Math.Abs(row.TargetKelvin - row.SolvedKelvin) <= settings.ResidualToleranceKelvin &&
                Math.Abs(row.TargetKelvin - (298.15 + 1000 * row.TerminalVoltage * row.TerminalCurrent)) < 1e-12,
                "diode thermal: actual unrelaxed temperature balance met at electrically solved iterate");
            SelfTestHost.Check(Math.Abs(row.TerminalVoltage - .1) < 1e-10 && report.ElectricalSolves > 1 && diode.Model.TemperatureKelvin == 310,
                "diode thermal: common fixed-voltage bias re-solved, original configured diode temperature untouched");
            var evaluated = new DiodeModel(diode.Model.SaturationCurrent, diode.Model.Emission, null, row.SolvedKelvin, 298.15);
            double g;
            SelfTestHost.Check(Math.Abs(evaluated.Current(row.TerminalVoltage, out g) - row.TerminalCurrent) < 1e-12 &&
                Math.Abs(g - row.TerminalConductance) < 1e-10,
                "diode thermal: final current/conductance belong to solved temperature, not next unsolved target");
            var zero = DiodeThermalEquilibrium.Solve(graph, new[] { voltage }, new ValueMap(), new[] { diode },
                new[] { new DiodeThermalSpecification(diode.Owner, 0, 290, 350, "isothermal fixture") }, 25, settings);
            SelfTestHost.Check(zero.EquilibriumResidualMet && zero.ElectricalSolves == 1 && zero.FinalRows[0].SolvedKelvin == 298.15,
                "diode thermal: zero theta is genuinely isothermal, no invented self-heating");
            var unresolved = DiodeThermalEquilibrium.Solve(graph, new[] { voltage }, new ValueMap(), new[] { diode },
                new[] { spec }, 25, new DiodeThermalSettings(2, 1e-8, 5, 1e-12));
            SelfTestHost.Check(!unresolved.EquilibriumResidualMet && unresolved.ElectricalSolves == 2 &&
                unresolved.ToText().Contains("NOT ACCEPTED AS EQUILIBRIUM"),
                "diode thermal: tiny relaxed update cannot masquerade as equilibrium and iteration exhaustion is explicit");
            var diagnostic = report.SummarizeIterationPath()[0];
            SelfTestHost.Check(diagnostic.Observations == report.ElectricalSolves && diagnostic.CurrentChangeAmperes > 0 &&
                diagnostic.MaximumObservedKelvin >= row.SolvedKelvin && report.ToCsv().Contains("explicit_thermal_basis"),
                "diode thermal: complete iteration provenance and ambient-to-final current change retained");
            bool refused = false;
            try { DiodeThermalEquilibrium.Solve(graph, new[] { voltage }, new ValueMap(), new[] { diode },
                new[] { new DiodeThermalSpecification(diode.Owner, 1e9, 290, 298.150001, "narrow test limit") }, 25, settings); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "diode thermal: temperature validity limit cannot be bypassed by iteration");
            refused = false;
            try { DiodeThermalEquilibrium.Solve(graph, new[] { voltage }, new ValueMap(), new[] { diode },
                new[] { spec }, 25, settings, new CancellationToken(true)); }
            catch (OperationCanceledException) { refused = true; }
            SelfTestHost.Check(refused, "diode thermal: cancellation prevents publication");
            refused = false;
            try { new DiodeThermalSpecification(diode.Owner, 1000, 290, 350, " "); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "diode thermal: no silent generic thermal coefficient without explicit basis");
        }
    }
}
