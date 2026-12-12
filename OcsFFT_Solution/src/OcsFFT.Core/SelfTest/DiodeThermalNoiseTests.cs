using System;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class DiodeThermalNoiseTests
    {
        private static ParameterSpec P(string name, string unit, double value)
        {
            return NonlinearStorageModelTests.P(name, unit, value);
        }
        public static void Run()
        {
            var graph = new CircuitGraph();
            var drive = new NetId("drive");
            var node = new NetId("n");
            var ground = new NetId("g");
            graph.AddNet(drive, false);
            graph.AddNet(node, false);
            graph.AddNet(ground, true);
            var voltage = new LabElement(new ComponentInstanceId("v"), ElementKind.VoltageSource, drive, ground, null, P("DC", "V", .1));
            var resistor = new LabElement(new ComponentInstanceId("r"), ElementKind.Resistor, drive, node, P("R", "ohm", 1000));
            var diode = new DiodeElement(new ComponentInstanceId("d"), node, ground,
                new DiodeModel(P("Is", "A", 1e-6), P("n", "", 1), null, 310, 298.15));
            var elements = new[] { voltage, resistor };
            var settings = new DiodeThermalSettings(32, .5, 5, 1e-7);
            var isothermal = DiodeThermalNoiseComparison.Run(graph, elements, new ValueMap(), new[] { diode },
                new[] { new DiodeThermalSpecification(diode.Owner, 0, 290, 350, "isothermal analytic limit") },
                settings, 25, 100, 1000, 5, 2, node, ground);
            SelfTestHost.Check(isothermal.VarianceChange == 0 && isothermal.RmsChangeVolts == 0 &&
                isothermal.HeatedToAmbientVarianceRatio == 1 && isothermal.Thermal.ElectricalSolves == 1,
                "thermal noise: zero theta gives identical spectra at ambient, not original configured 310 K");
            var heated = DiodeThermalNoiseComparison.Run(graph, elements, new ValueMap(), new[] { diode },
                new[] { new DiodeThermalSpecification(diode.Owner, 10000, 290, 350, "explicit test thermal resistance") },
                settings, 25, 100, 1000, 5, 2, node, ground);
            SelfTestHost.Check(heated.Thermal.EquilibriumResidualMet && heated.HeatedSpectrum.Diodes[0].JunctionKelvin > 298.15 &&
                heated.HeatedSpectrum.Diodes[0].JunctionKelvin == heated.Thermal.FinalRows[0].SolvedKelvin,
                "thermal noise: only accepted actual solved diode temperature enters frozen noise handoff");
            double sum = 0;
            foreach (var source in heated.Sources)
                sum += source.VarianceChange;
            double scale = heated.AmbientSpectrum.Variance + heated.HeatedSpectrum.Variance;
            SelfTestHost.Check(Math.Abs(sum - heated.VarianceChange) / scale < 1e-10 &&
                heated.SourceChangeClosureResidual / scale < 1e-10 && heated.FrequencyChangeClosureResidual / scale < 1e-10,
                "thermal noise: signed source and signed spectrum changes both close to compared variance change");
            SelfTestHost.Check(heated.Sources.Count == 3 && heated.Frequencies.Count == 5 &&
                heated.AmbientBands.Bands.Count == 2 && heated.HeatedBands.Bands.Count == 2,
                "thermal noise: physical resistor, junction shot and internal-Rs mechanism identities retained across both band audits");
            bool refused = false;
            try { DiodeThermalNoiseComparison.Run(graph, elements, new ValueMap(), new[] { diode },
                new[] { new DiodeThermalSpecification(diode.Owner, 10000, 290, 350, "nonaccepted iteration fixture") },
                new DiodeThermalSettings(2, 1e-8, 5, 1e-12), 25, 100, 1000, 5, 2, node, ground); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "thermal noise: nonaccepted equilibrium cannot publish heated comparison");
            refused = false;
            try { DiodeThermalNoiseComparison.Run(graph, elements, new ValueMap(), new[] { diode },
                new[] { new DiodeThermalSpecification(diode.Owner, 0, 290, 350, "cancellation") },
                settings, 25, 100, 1000, 5, 2, node, ground, 0, new CancellationToken(true)); }
            catch (OperationCanceledException) { refused = true; }
            SelfTestHost.Check(refused, "thermal noise: cancellation prevents publication");
            SelfTestHost.Check(heated.ToCsv().Contains("AMBIENT ISOTHERMAL FULL SPECTRUM") &&
                heated.ToCsv().Contains("ACCEPTED HEATED FULL SPECTRUM") && heated.ToText().Contains("NOT electrothermal fluctuation noise"),
                "thermal noise: both full spectra and explicit physical scope survive export");
            SelfTestHost.Check(diode.Model.TemperatureKelvin == 310 && graph.Nets.Count == 3,
                "thermal noise: no original diode temperature or graph mutation");
        }
    }
}
