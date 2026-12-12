using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class DiodeChargeAcTests
    {
        private static ParameterSpec P(string name, string unit, double value)
        {
            return NonlinearStorageModelTests.P(name, unit, value);
        }
        private static DiodeChargeSpecification Spec(double c = 1e-9, double tt = 0, double m = .5)
        {
            return new DiodeChargeSpecification(new ComponentInstanceId("d"), c, 1, m, .5, tt, -.1, .6, 1e8, "analytic synthetic fixture, not manufacturer calibrated");
        }
        private static void Near(double actual, double expected, string message)
        {
            SelfTestHost.Check(Math.Abs(actual - expected) <= 1e-8 * Math.Max(Math.Abs(expected), 1e-30), message);
        }
        public static void Run()
        {
            var spec = Spec();
            var zero = spec.AtJunction(0, 1e-6, .025);
            Near(zero.TotalCoulombs, 0, "charge: Q(0) reference is zero");
            Near(zero.TotalFarads, 1e-9, "charge: zero-bias depletion Cj0");
            var below = spec.AtJunction(.25, 1e-6, .025);
            Near(below.DepletionFarads, 1e-9 / Math.Sqrt(.75), "charge: analytic depletion power law");
            Near(below.DepletionCoulombs, 2e-9 * (1 - Math.Sqrt(.75)), "charge: integrated depletion law");
            var above = spec.AtJunction(.6, 1e-6, .025);
            double joinC = 1e-9 / Math.Sqrt(.5);
            Near(above.DepletionFarads, joinC * 1.1, "charge: forward continuation matches linear C");
            Near(above.DepletionCoulombs, 2e-9 * (1 - Math.Sqrt(.5)) + joinC * .1 + .5 * joinC * .01,
                "charge: forward continuation integrates linear C to quadratic Q");
            var transit = Spec(0, 2e-8).AtJunction(0, 1e-6, .025);
            Near(transit.DiffusionFarads, 2e-8 * 1e-6 / .025, "charge: explicit TT diffusion derivative");
            Near(transit.DiffusionCoulombs, 0, "charge: diffusion Q at zero");
            var audit = DiodeChargeAudit.Run(spec, .5, 1e-6, .025, 1e-6);
            SelfTestHost.Check(audit.AgreementMet, "charge: h/h2 audit across FC join");
            audit = DiodeChargeAudit.Run(spec, -.1, 1e-6, .025, 1e-6);
            SelfTestHost.Check(audit.AgreementMet && audit.Scheme.StartsWith("forward"), "charge: endpoint one-sided audit");
            var characteristic = DiodeChargeCharacteristic.Sample(spec, 1e-6, .025, -.1, .6, 31, 1e-6);
            SelfTestHost.Check(characteristic.AllDerivativeAuditsMet && characteristic.ToCsv().Contains("Qtotal_C"), "charge: constitutive curve replay/export");
            var n = new NetId("n");
            var g = new NetId("g");
            var source = new ComponentInstanceId("drive");
            var graph = new CircuitGraph();
            graph.AddNet(n, false);
            graph.AddNet(g, true);
            var diode = new DiodeElement(spec.Owner, n, g, new DiodeModel(P("Is", "A", 1e-6), P("n", "", 1), P("Rs", "ohm", 50), 300, 300));
            var primitive = new LabElement(source, ElementKind.VoltageSource, n, g, null, P("Vdc", "V", 0));
            var request = new DiodeChargeAcRequest(source, new AcExcitation(1e-3, 0), new ElectrothermalMapBand(100, 1e5, 5, 1e-12),
                1e-6, .01, new[] { spec }, "analytic ideal voltage drive");
            var parsed = DiodeChargeAcText.Parse(DiodeChargeAcText.Format(request));
            SelfTestHost.Check(parsed.Specifications.Count == 1 && parsed.DrivenSource == source, "charge: request roundtrip retains explicit model and source");
            var report = DiodeChargeAc.Run(graph, new[] { primitive }, new ValueMap(), new[] { diode }, request, 25, n, g);
            var biased = BiasedAcCircuit.Create(graph, new[] { primitive }, new[] { diode }, requireOperatingPoint: true);
            var expansion = new DiodeChargeNetwork(graph, biased, new[] { diode }, request.Specifications, report.Biases);
            foreach (var element in expansion.Elements)
                if (element.Owner != source)
                    SelfTestHost.Check(element.Primary.FrequencyValidity.Min > 0 && element.Primary.FrequencyValidity.Max == spec.MaximumFrequencyHz,
                        "charge: derived primitive has strictly positive frequency lower bound and explicit charge ceiling");
            foreach (var point in report.Points)
            {
                Near(point.ChargeEnabledOutput.Real, .001, "charge: ideal voltage drive output remains prescribed");
                var row = point.Diodes[0];
                double omega = 2 * Math.PI * point.FrequencyHz;
                var gj = report.Biases[0].JunctionConductanceSiemens;
                var yj = new System.Numerics.Complex(gj, omega * 1e-9);
                var expected = yj / (1 + 50 * yj);
                Near(row.TerminalCurrentPeak.Real, expected.Real * .001, "charge: exact Rs shielded current real");
                Near(row.TerminalCurrentPeak.Imaginary, expected.Imaginary * .001, "charge: exact Rs shielded current imaginary");
                SelfTestHost.Check(row.CapacitiveReactiveVars < 0 && row.RelativePowerClosure < 1e-8, "charge: capacitive var sign and complex-power closure");
                var sensitivity = DiodeChargeLocalSensitivity.At(report.Biases[0], spec, point.FrequencyHz);
                sensitivity.CheckDifferentialIdentity(report.Biases[0], 1e-4);
            }
            SelfTestHost.Check(report.ToText().Contains("internal Rs") && report.ToCsv().Contains("within_conduction_window"), "charge: limitations and separate validity flags survive exports");
            SelfTestHost.Check(DiodeChargeDiagnostics.Bands(report, 2).Count == 2, "charge: disjoint sampled group coverage");
            double saved = report.Points[0].PrincipalPhaseChangeDegrees.Value;
            report.Points[0].PrincipalPhaseChangeDegrees = saved + 1;
            bool refused = false;
            try { report.Validate(); } catch (InvalidOperationException) { refused = true; }
            SelfTestHost.Check(refused, "charge: retained phase tampering refuses");
            report.Points[0].PrincipalPhaseChangeDegrees = saved;
            bool boundsRefused = false;
            try { spec.AtJunction(.61, 1e-6, .025); } catch (ArgumentException) { boundsRefused = true; }
            SelfTestHost.Check(boundsRefused, "charge: explicit voltage bounds never silently clipped");
        }
    }
}
