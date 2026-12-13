using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ElectrothermalMapTests
    {
        private static ParameterSpec P(string name, string unit, double value)
        {
            return ParameterSpec.Exact(name, unit, value, new Provenance(SourceKind.UserDefined, "Analytic operating-map fixture"));
        }
        private static ElectrothermalMapRequest Request(IEnumerable<ElectrothermalMapLimit> limits = null, double floor = 1e-15)
        {
            return new ElectrothermalMapRequest(new ComponentInstanceId("v"),
                new ElectrothermalMapAxis(new[] { 20.0, 30.0 }, "degC", "Explicit ambient samples"),
                new ElectrothermalMapAxis(new[] { .05, .1 }, "V", "Explicit independent DC samples"),
                new ElectrothermalMapBand(10, 1000, 3, floor), new AcExcitation(.002, 0), "Small peak AC voltage", limits);
        }
        private static void Refuses(Action action, string label)
        {
            bool refused = false;
            try { action(); }
            catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "operating map: " + label);
        }
        public static void Run()
        {
            MapExtremaOptimizationTests.Run();
            var graph = new CircuitGraph();
            var input = new NetId("in");
            var output = new NetId("out");
            var ground = new NetId("g");
            graph.AddNet(input, false);
            graph.AddNet(output, false);
            graph.AddNet(ground, true);
            var r = new ComponentInstanceId("r");
            var d = new ComponentInstanceId("d");
            var v = new ComponentInstanceId("v");
            var primary = P("R", "ohm", 1000);
            var elements = new List<LabElement>
            {
                new LabElement(v, ElementKind.VoltageSource, input, ground, null, P("V", "V", .075)),
                new LabElement(r, ElementKind.Resistor, input, output, primary),
                new LabElement(new ComponentInstanceId("load"), ElementKind.Resistor, output, ground, P("R", "ohm", 1000)),
                new LabElement(new ComponentInstanceId("c"), ElementKind.Capacitor, output, ground, P("C", "F", 1e-6))
            };
            var coefficients = new Dictionary<string, ParameterSpec>();
            foreach (string key in PassiveModel.Keys)
            {
                string unit = key == "tcr" ? "1/K" : key.EndsWith("R", StringComparison.Ordinal) ? "ohm" :
                    key.EndsWith("L", StringComparison.Ordinal) ? "H" : "F";
                coefficients.Add(key, P(key, unit, key == "tcr" ? .01 : 0));
            }
            var model = new PassiveModel(ElementKind.Resistor, "analytic positive TCR", false, coefficients,
                new ResistorThermalModel(P("theta", "K/W", 10000), P("Cth", "J/K", 1), P("max", "degC", 125)));
            var values = new ValueMap();
            values.Set(r, new PartValue(primary, null, null, model));
            // Deliberately stale nominal source entry: analysis override must update
            // both primitive and value snapshot while retaining this original entry.
            values.Set(v, new PartValue(null, elements[0].Source));
            var diode = new DiodeElement(d, input, ground, new DiodeModel(P("Is", "A", 1e-6), P("n", "", 1), null, 300, 300));
            var specs = new[] { new DiodeThermalSpecification(d, 100, 290, 350, "Explicit diode thermal fixture") };
            var snapshot = ElectrothermalMapSnapshot.Create(graph, elements, values, new[] { diode }, specs, null, null);
            SelfTestHost.Check(snapshot.Diodes.Count == 1 && snapshot.Specifications.Count == 1 &&
                snapshot.Specifications[0].Component == d && !ReferenceEquals(snapshot.Diodes[0], diode) &&
                !ReferenceEquals(snapshot.Diodes[0].Model, diode.Model),
                "indexed operating-map snapshot: exact diode specification coverage and independent temperature model retained");
            Refuses(() => ElectrothermalMapSnapshot.Create(graph, elements, values, new[] { diode },
                new[] { specs[0], specs[0] }, null, null), "indexed snapshot duplicate thermal specification refused");
            Refuses(() => ElectrothermalMapSnapshot.Create(graph, elements, values, new[] { diode },
                new[] { new DiodeThermalSpecification(r, 100, 290, 350, "Absent diode fixture") }, null, null),
                "indexed snapshot resistor identity cannot stand in for absent diode specification");
            Refuses(() => ElectrothermalMapSnapshot.Create(graph, elements, values, new[] { diode },
                new DiodeThermalSpecification[0], null, null), "indexed snapshot missing diode specification refused");
            var settings = new DiodeThermalSettings(64, 1, 5, 1e-10);
            var limit = new ElectrothermalMapLimit("temperature", ElectrothermalMapMetric.TemperatureKelvin, r, null, 300, "Test threshold, not manufacturer rating");
            var request = Request(new[] { limit });
            var report = ElectrothermalMap.Run(graph, elements, values, new[] { diode }, specs, settings, request, output, ground);
            SelfTestHost.Check(report.Scenarios.Count == 4 && report.AcSolves == 24 && report.Scenarios[0].BiasValue == .05 &&
                report.Scenarios[1].AmbientCelsius == 20 && report.Scenarios[2].BiasValue == .05,
                "operating map: exact independent ambient-major Cartesian order and paired AC count");
            bool analytic = true;
            bool tangent = true;
            foreach (var scenario in report.Scenarios)
            {
                var thermal = scenario.Thermal[0];
                double hotR = thermal.ResistanceOhms.Value;
                double coldR = 1000 * (1 + .01 * (scenario.AmbientCelsius - 25));
                double current = scenario.BiasValue / (1000 + hotR);
                double power = current * current * hotR;
                analytic &= Math.Abs(thermal.PowerWatts - power) < 1e-15 && Math.Abs(thermal.RiseKelvin - 10000 * power) < 2e-10;
                analytic &= Math.Abs(thermal.AmbientResistanceOhms.Value - coldR) < 1e-10;
                foreach (var response in scenario.Responses)
                {
                    double a = 1 + hotR / 1000;
                    double b = 2 * Math.PI * response.FrequencyHz * hotR * 1e-6;
                    double real = .002 * a / (a * a + b * b);
                    double imaginary = -.002 * b / (a * a + b * b);
                    analytic &= Math.Abs(response.HeatedReal - real) < 1e-13 && Math.Abs(response.HeatedImaginary - imaginary) < 1e-13;
                }
                tangent &= scenario.Thermal[1].ConductanceSiemens.Value > scenario.Thermal[1].AmbientConductanceSiemens.Value;
                tangent &= scenario.MaximumBiasReproductionError <= 1e-8;
            }
            SelfTestHost.Check(analytic, "operating map: hot resistor/DC heat and complex RC transfer agree with independent analytic tangent network");
            SelfTestHost.Check(tangent, "operating map: fresh heated diode tangent and common DC reproduce accepted mixed powers");
            bool crossing = false;
            foreach (var edge in report.Edges)
                if (edge.Axis == "ambient_degC")
                    crossing |= edge.SignTransition && edge.LinearCrossingEstimate > 20 && edge.LinearCrossingEstimate < 30;
            SelfTestHost.Check(report.PassedScenarioCount == 2 && report.FailedScenarioCount == 2 && crossing,
                "operating map: sampled threshold margins, adjacency and qualified linear crossing estimate");
            var clone = ElectrothermalMapText.Parse(ElectrothermalMapText.Format(request));
            SelfTestHost.Check(clone.ScenarioCount == 4 && clone.Drive.Real == .002 && clone.Limits[0].Maximum == 300 &&
                report.ToCsv().Contains("principal_phase_change_deg") && report.ToText().Contains("NOT include electrothermal modulation"),
                "operating map: strict request roundtrip and explicit frozen-temperature/phase qualifications");
            PartValue unchanged;
            values.TryGet(v, out unchanged);
            SelfTestHost.Check(elements[0].Source.Typ == .075 && unchanged.Source.Typ == .075 && graph.NetCount == 3 &&
                diode.Model.TemperatureKelvin == 300,
                "operating map: source primitive/value, diode temperature and original graph remain unchanged");
            var undefinedLimit = new ElectrothermalMapLimit("relative", ElectrothermalMapMetric.RelativeComplexChangePercent,
                default(ComponentInstanceId), null, 10, "Deliberately above-signal reference floor");
            var undefined = ElectrothermalMap.Run(graph, elements, values, new[] { diode }, specs, settings,
                Request(new[] { undefinedLimit }, 1), output, ground);
            SelfTestHost.Check(undefined.UndefinedScenarioCount == 4 && !undefined.Scenarios[0].SampledLimitsMet &&
                !undefined.Scenarios[0].Responses[0].PhaseChangeDegrees.HasValue,
                "operating map: below-floor relative limits remain undefined, never silently pass");
            bool cancelled = false;
            try
            {
                ElectrothermalMap.Run(graph, elements, values, new[] { diode }, specs, settings, request, output, ground,
                    cancellation: new CancellationToken(true));
            }
            catch (OperationCanceledException) { cancelled = true; }
            SelfTestHost.Check(cancelled, "operating map: cancellation before any solve/publication");
            Refuses(() => new ElectrothermalMapAxis(new[] { 25.0, 25.0 }, "degC", "duplicate"), "duplicate axis coordinates refused");
            Refuses(() => new ElectrothermalMapBand(10, 1000, 1, 0), "one-point band cannot silently discard stop endpoint");
            Refuses(() => new ElectrothermalMapRequest(v, request.Ambient, request.Bias, request.Band,
                new AcExcitation(0, 0), "zero"), "zero AC drive cannot masquerade as a transfer map");
            Refuses(() => ElectrothermalMapText.Parse(ElectrothermalMapText.Format(request) + "source|v\n"), "duplicate request field refused");
            Refuses(() => ElectrothermalMapText.Parse(ElectrothermalMapText.Format(request).Replace("|TemperatureKelvin|", "|0|")),
                "numeric enum metric refused rather than accepted as opaque limit");
            Refuses(() => ElectrothermalMap.Run(graph, elements, values, new[] { diode }, specs, settings,
                new ElectrothermalMapRequest(v, request.Ambient, new ElectrothermalMapAxis(new[] { .05 }, "A", "wrong source unit"),
                    request.Band, request.Drive, request.DriveBasis), output, ground), "voltage/current source unit mismatch refused before thermal iteration");
            double retained = report.Scenarios[0].Responses[0].HeatedMagnitude;
            report.Scenarios[0].Responses[0].HeatedMagnitude = 42;
            bool tamper = false;
            try { report.Validate(); }
            catch (InvalidOperationException) { tamper = true; }
            report.Scenarios[0].Responses[0].HeatedMagnitude = retained;
            SelfTestHost.Check(tamper, "operating map: public retained DTO corruption is detected before export");
            report.Validate();
        }
    }
}
