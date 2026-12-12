using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class MixedNoiseMapTests
    {
        private static ParameterSpec P(string name, string unit, double value)
        {
            return ParameterSpec.Exact(name, unit, value, new Provenance(SourceKind.UserDefined, "Analytic mixed thermal noise fixture"));
        }
        private static void Refuses(Action run, string label)
        {
            bool refused = false;
            try { run(); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "mixed noise map: " + label);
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
            var source = new ComponentInstanceId("i");
            var resistance = P("R", "ohm", 1000);
            var coefficients = new Dictionary<string, ParameterSpec>();
            foreach (string key in PassiveModel.Keys)
            {
                string unit = key == "tcr" ? "1/K" : key.EndsWith("R", StringComparison.Ordinal) ? "ohm" : key.EndsWith("L", StringComparison.Ordinal) ? "H" : "F";
                coefficients.Add(key, P(key, unit, 0));
            }
            var thermal = new ResistorThermalModel(P("theta", "K/W", 10000), P("capacity", "J/K", 1), P("max", "degC", 125));
            var model = new PassiveModel(ElementKind.Resistor, "analytic resistor", false, coefficients, thermal);
            var values = new ValueMap();
            values.Set(r, new PartValue(resistance, null, null, model));
            var elements = new List<LabElement>
            {
                new LabElement(r, ElementKind.Resistor, n, g, resistance),
                new LabElement(source, ElementKind.CurrentSource, g, n, null, P("I", "A", 0))
            };
            var diode = new DiodeElement(d, n, g, new DiodeModel(P("Is", "A", 1e-6), P("n", "", 1), null, 300, 300));
            var specs = new[] { new DiodeThermalSpecification(d, 1000, 290, 350, "Explicit zero-bias diode heat path") };
            var iteration = new DiodeThermalSettings(64, 1, 5, 1e-10);
            var request = new ElectrothermalMapRequest(source, new ElectrothermalMapAxis(new[] { 26.85 }, "degC", "300 K equilibrium"),
                new ElectrothermalMapAxis(new[] { 0.0 }, "A", "Zero DC carrier balance"), new ElectrothermalMapBand(10, 30, 3, 1e-15),
                new AcExcitation(1e-6, 0), "Independent small peak sinusoid");
            var settings = new MixedNoiseMapSettings(0, 2, new[] { new MixedNoiseMapLimit("=bound", 15, 25, 1, "Analytic permissive bound") });
            var report = MixedNoiseMap.Run(graph, elements, values, new[] { diode }, specs, iteration, request, settings, n, g);
            var result = report.Scenarios[0];
            double kelvin = report.OperatingMap.Scenarios[0].Equilibrium.Nodes[0].AmbientKelvin;
            double conductance = 1.0 / 1000 + diode.Model.SaturationCurrentAt(kelvin) / (DiodeModel.Boltzmann * kelvin / DiodeModel.ElementaryCharge);
            double expectedDensity = 4 * DiodeModel.Boltzmann * kelvin / conductance;
            SelfTestHost.Check(Math.Abs(result.Heated.Variance / (20 * expectedDensity) - 1) < 1e-8 && result.Emitters.Count == 3,
                "mixed noise map: equilibrium resistor plus bidirectional diode shot noise gives 4kT/G across parallel conductance, no tangent Johnson double count");
            bool shot = false;
            bool zeroRs = false;
            foreach (var emitter in result.Emitters)
            {
                if (emitter.Mechanism.StartsWith("n=1", StringComparison.Ordinal))
                    shot = emitter.AmbientInputDensity > 0 && Math.Abs(emitter.AmbientInputDensity / (4 * DiodeModel.ElementaryCharge * diode.Model.SaturationCurrentAt(kelvin)) - 1) < 1e-10;
                if (emitter.Mechanism.StartsWith("diode internal", StringComparison.Ordinal))
                    zeroRs = emitter.HeatedInputDensity == 0;
            }
            SelfTestHost.Check(shot && zeroRs && result.VarianceChange == 0 && result.SourceLawAllocation == 0 && result.TransferAllocation == 0,
                "mixed noise map: zero net diode current retains both carrier directions; zero Rs remains zero and unheated factorial spectra agree");
            SelfTestHost.Check(Math.Abs(result.Limits[0].HeatedRmsVolts / Math.Sqrt(10 * expectedDensity) - 1) < 1e-8 && result.SampledLimitsMet,
                "mixed noise map: off-grid sub-band integrates linear PSD, RMS not sum of source amplitudes");
            var readback = report.Readbacks(0);
            double expectedSignalRms = 1e-6 / conductance / Math.Sqrt(2);
            SelfTestHost.Check(Math.Abs(readback.Signals[0].HeatedSignalRmsVolts / expectedSignalRms - 1) < 1e-8 &&
                Math.Abs(readback.Signals[0].HeatedSignalToNoisePowerRatio.Value * result.Heated.Variance / (expectedSignalRms * expectedSignalRms) - 1) < 1e-8,
                "mixed noise map: independent peak sine to RMS conversion and finite-band noise power ratio");
            double groupSum = 0;
            foreach (var group in readback.Partitions)
                groupSum += group.HeatedVariance;
            SelfTestHost.Check(Math.Abs(groupSum / result.Heated.Variance - 1) < 1e-10 && report.AuditGrid(0).Intervals.Count == 1 &&
                report.Neighbors().Count == 0 && report.ToCsv().Contains("'=bound"),
                "mixed noise map: mechanism partitions, sampled grid diagnostics, singleton adjacency and safe CSV labels");
            var parsed = MixedNoiseMapText.Parse(MixedNoiseMapText.Format(settings));
            SelfTestHost.Check(parsed.Limits[0].Name == "=bound" && parsed.AuditBands == 2 && parsed.ReceiverPoleHz == 0,
                "mixed noise map: explicit receiver/settings request roundtrip");
            var hotRequest = new ElectrothermalMapRequest(source, request.Ambient,
                new ElectrothermalMapAxis(new[] { 1e-4, 2e-4 }, "A", "Heating experiment"), request.Band, request.Drive, request.DriveBasis);
            var heated = MixedNoiseMap.Run(graph, elements, values, new[] { diode }, specs, iteration, hotRequest, settings, n, g);
            bool heatedOwner = false;
            foreach (var emitter in heated.Scenarios[1].Emitters)
                if (emitter.Primitive.Value == "$passive.r.main")
                    heatedOwner = emitter.HeatedKelvin > emitter.AmbientKelvin &&
                        Math.Abs(emitter.HeatedInputDensity / emitter.AmbientInputDensity - emitter.HeatedKelvin / emitter.AmbientKelvin) < 1e-10;
            SelfTestHost.Check(heatedOwner && heated.Neighbors().Count == 1 && heated.Scenarios[1].AllocationClosureResidual < heated.Scenarios[1].Heated.Variance * 1e-8,
                "mixed noise map: actual heated resistor owns its Johnson temperature; source/transfer allocations close through bias adjacency");
            var weighted = MixedNoiseMap.Run(graph, elements, values, new[] { diode }, specs, iteration, request,
                new MixedNoiseMapSettings(10, 2), n, g);
            SelfTestHost.Check(weighted.Scenarios[0].Heated.Variance < result.Heated.Variance &&
                weighted.Readbacks(0).Signals[0].HeatedSignalRmsVolts < readback.Signals[0].HeatedSignalRmsVolts,
                "mixed noise map: same explicit first-order receiver attenuates signal and all noise mechanisms");
            bool cancelled = false;
            try { MixedNoiseMap.Run(graph, elements, values, new[] { diode }, specs, iteration, request, settings, n, g, cancellation: new CancellationToken(true)); }
            catch (OperationCanceledException) { cancelled = true; }
            SelfTestHost.Check(cancelled, "mixed noise map: cancellation before whole map publication");
            Refuses(() => MixedNoiseMapText.Parse("bands|4"), "missing receiver never silently defaults");
            Refuses(() => MixedNoiseMapText.Parse("receiver|0\nreceiver|1\nbands|2"), "duplicate receiver refused");
            Refuses(() => new MixedNoiseMapSettings(0, 2, new[] { settings.Limits[0], settings.Limits[0] }), "duplicate limit names refused");
            Refuses(() => MixedNoiseMap.Run(graph, elements, values, new[] { diode }, specs, iteration, request,
                new MixedNoiseMapSettings(0, 2, new[] { new MixedNoiseMapLimit("outside", 1, 40, 1, "outside grid") }), n, g),
                "out-of-band limit refuses before thermal solves");
            var nonideal = new DiodeElement(d, n, g, new DiodeModel(P("Is", "A", 1e-6), P("n", "", 2), null, 300));
            Refuses(() => MixedNoiseMap.Run(graph, elements, values, new[] { nonideal }, specs, iteration, request, settings, n, g),
                "recombination n != 1 refused, not assigned an invented diffusion Fano factor");
            PartValue original;
            values.TryGet(r, out original);
            SelfTestHost.Check(elements[1].Source.Typ == 0 && graph.NetCount == 2 && diode.Model.TemperatureKelvin == 300 && ReferenceEquals(original.Passive, model),
                "mixed noise map: analysis snapshots never mutate original DC source, graph, temperature or material model");
            double old = result.Frequencies[0].SourceLawAllocation;
            result.Frequencies[0].SourceLawAllocation = 1;
            bool tamper = false;
            try { report.Validate(); }
            catch (InvalidOperationException) { tamper = true; }
            result.Frequencies[0].SourceLawAllocation = old;
            SelfTestHost.Check(tamper, "mixed noise map: retained comparison corruption detected before export");
            report.Validate();
        }
    }
}
