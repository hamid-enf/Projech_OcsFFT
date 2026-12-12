using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ThermalSurfaceTests
    {
        private static ParameterSpec P(string name, string unit, double value)
        {
            return NonlinearStorageModelTests.P(name, unit, value);
        }
        public static void Run()
        {
            var r = new ComponentInstanceId("r");
            var d = new ComponentInstanceId("d");
            var radiation = new ThermalSurfaceBoundary(r, .001, .8, 0, "analytic gray-surface fixture");
            var sample = radiation.AtTemperature(400, 300);
            double expected = .8 * .001 * ThermalSurfaceBoundary.StefanBoltzmannWattsPerSquareMetreKelvin4 * (Math.Pow(400, 4) - Math.Pow(300, 4));
            SelfTestHost.Check(Math.Abs(sample.RadiationWatts / expected - 1) < 1e-14 && sample.ConvectionWatts == 0 && sample.EntropyProductionWattsPerKelvin > 0,
                "thermal surface: Stefan-Boltzmann gray enclosure and passive entropy sign");
            var cold = radiation.AtTemperature(290, 300);
            var equal = radiation.AtTemperature(300, 300);
            SelfTestHost.Check(cold.OutwardWatts < 0 && cold.EntropyProductionWattsPerKelvin > 0 && equal.OutwardWatts == 0,
                "thermal surface: colder body receives heat, equal temperatures exchange zero net heat");
            var near = radiation.AtTemperature(300 + 1e-10, 300);
            SelfTestHost.Check(near.OutwardWatts > 0 && Math.Abs(near.OutwardWatts / (equal.DerivativeWattsPerKelvin * (near.Kelvin - 300)) - 1) < 1e-10,
                "thermal surface: factored fourth-power difference retains tiny near-ambient flux and analytic derivative");
            var surfaces = ThermalSurfaceText.Parse("r|0.001|0|10|explicit constant-h test");
            SelfTestHost.Check(ThermalSurfaceText.Parse(ThermalSurfaceText.Format(surfaces))[0].ConvectionWattsPerSquareMetreKelvin == 10,
                "thermal surface: invariant explicit-area/emissivity/h/basis request roundtrip");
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
            var model = new PassiveModel(ElementKind.Resistor, "surface fixture", false, coefficients,
                new ResistorThermalModel(P("theta", "K/W", 100), P("capacity", "J/K", .01), P("max", "degC", 125)));
            var values = new ValueMap();
            values.Set(r, new PartValue(resistor.Primary, null, null, model));
            var diode = new DiodeElement(d, n, g, new DiodeModel(P("Is", "A", 1e-6), P("n", "", 1), null, 298.15, 298.15));
            var specs = new[] { new DiodeThermalSpecification(d, 0, 290, 350, "isothermal fixture") };
            var capacities = new[] { new DiodeThermalCapacity(d, .01, "explicit heat capacity") };
            var settings = new DiodeThermalSettings(32, .5, 5, 1e-9);
            var elements = new[] { source, resistor };
            var links = new ThermalConductanceLink[0];
            var equilibrium = MixedElectrothermalDc.Solve(graph, elements, values, new[] { diode }, specs, 25, settings,
                surfaceBoundaries: surfaces);
            double expectedRise = (.05 * .05 / 100) / (.01 + .001 * 10);
            SelfTestHost.Check(equilibrium.EquilibriumResidualMet && Math.Abs(equilibrium.FinalRows[0].SolvedKelvin - 298.15 - expectedRise) < 1e-8 &&
                equilibrium.AuditSurfaces()[0].FinalConvectionWatts > 0,
                "thermal surface: explicit convection adds a parallel heat path and reduces analytic constant-power temperature rise");
            var localDynamics = MixedThermalLinearization.Run(graph, elements, values, new[] { diode }, specs, capacities, 25, settings, links,
                surfaceBoundaries: surfaces);
            SelfTestHost.Check(Math.Abs(localDynamics.DynamicMatrixPerSecond[0, 0] + 2) < 1e-8,
                "thermal surface: analytic surface dQ/dT enters local dynamic cooling diagonal");
            var pulse = ThermalPulseEvolution.Run(graph, elements, values, new[] { diode }, specs, capacities, links, 25, settings,
                new ThermalEvolutionSettings(.2, .05, 1e-6, 1024), new ThermalPowerPulse(r, .001, 0, .1, "explicit heat stimulus"), surfaceBoundaries: surfaces);
            var audit = pulse.AuditTrajectorySurfaces();
            SelfTestHost.Check(audit.ConvectionJoules > 0 && audit.RadiationJoules == 0 && audit.AmbientPartitionClosureJoules < 1e-12 &&
                pulse.ToCsv().Contains("radiative_J,convective_J"),
                "thermal surface: actual trajectory surface flux and integrated ambient mechanism partition retained");
            bool refused = false;
            try { new ThermalSurfaceBoundary(r, .001, 0, 0, "inert request"); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "thermal surface: both mechanisms zero cannot become a decorative physical setting");
            refused = false;
            try { ThermalSurfaceText.Parse("r|1|0.8|10|first\nr|2|0.5|4|duplicate"); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "thermal surface: duplicate owner boundary rejected rather than double-counted");
            SelfTestHost.Check(equilibrium.ToText().Contains("double-counts heat loss") && graph.Nets.Count == 2 && resistor.Primary.Typ == 100,
                "thermal surface: explicit effective-theta double-count warning and original model immutability");
        }
    }
}
