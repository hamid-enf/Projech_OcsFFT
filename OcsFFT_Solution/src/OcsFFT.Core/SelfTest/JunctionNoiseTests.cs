using System;
using System.Numerics;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class JunctionNoiseTests
    {
        private static ParameterSpec P(string name, string unit, double value)
        {
            return NonlinearStorageModelTests.P(name, unit, value);
        }
        private static void Near(double actual, double expected, double tolerance, string message)
        {
            SelfTestHost.Check(Math.Abs(actual - expected) <= tolerance * Math.Max(Math.Abs(expected), 1e-30), message);
        }
        private static JunctionNoiseReport Fixture(double poleA = 0, double poleB = 0, double emission = 1)
        {
            var n = new NetId("n");
            var g = new NetId("g");
            var d = new ComponentInstanceId("d");
            var graph = new CircuitGraph();
            graph.AddNet(n, false);
            graph.AddNet(g, true);
            var diode = new DiodeElement(d, n, g, new DiodeModel(P("Is", "A", 1e-6), P("n", "", emission), P("Rs", "ohm", 50), 300, 300));
            var resistor = new LabElement(new ComponentInstanceId("r"), ElementKind.Resistor, n, g, P("R", "ohm", 1000));
            var spec = new DiodeChargeSpecification(d, 1e-9, 1, 0, .5, 0, -.1, .6, 1e7, "synthetic analytic constant C");
            var request = new JunctionNoiseRequest(new ElectrothermalMapBand(100, 1e5, 9, 1e-12), 1e-6, 1e6,
                poleA, poleB, n, n, g, new[] { spec }, "synthetic low-frequency independent n1 carrier assumption");
            return JunctionNoiseSpectrum.Run(graph, new[] { resistor }, new ValueMap(), new[] { diode }, request, 26.85);
        }
        public static void Run()
        {
            var report = Fixture();
            SelfTestHost.Check(report.Sources.Count == 3, "junction noise: physical resistor plus internal shot/Rs only, no Johnson noise on diode tangent");
            double kt4 = 4 * DiodeModel.Boltzmann * 300;
            double gj = report.Biases[0].JunctionConductanceSiemens;
            foreach (var point in report.Points)
            {
                var yj = new Complex(gj, 2 * Math.PI * point.FrequencyHz * 1e-9);
                var impedance = 1 / (.001 + yj / (1 + 50 * yj));
                Near(point.Charged.A, kt4 * impedance.Real, 1e-8, "junction noise: equilibrium complete network matches 4kT Re(Z) at every frequency");
                Near(point.Charged.B, point.Charged.A, 1e-12, "junction noise: coincident channels equal auto spectra");
                Near(point.Charged.Cross.Real, point.Charged.A, 1e-12, "junction noise: coincident channels preserve shared-source correlation");
                Near(point.Charged.Difference, 0, 1e-12, "junction noise: identical receiver channels cancel exactly without subtracting auto PSDs");
                Near(point.Charged.Coherence.Value, 1, 1e-12, "junction noise: coincident-output coherence one");
            }
            double memorylessPsd = kt4 / (.001 + gj / (1 + 50 * gj));
            Near(report.Memoryless.A, memorylessPsd * (1e5 - 100), 1e-8, "junction noise: white memoryless finite-band variance analytic");
            var terminal = JunctionNoiseTerminalAudit.Sample(report);
            foreach (var row in terminal)
                SelfTestHost.Check(row.ExactZeroBias && row.EquilibriumRelativeDisagreement < 1e-8,
                    "junction noise: local shot plus Rs Norton sources obey 4kT Re(Y) with junction shielding",
                    "Vj=" + report.Biases[0].JunctionVolts.ToString("G17", System.Globalization.CultureInfo.InvariantCulture) +
                    "; exact_zero=" + row.ExactZeroBias + "; relative_disagreement=" +
                    (row.EquilibriumRelativeDisagreement?.ToString("G17", System.Globalization.CultureInfo.InvariantCulture) ?? "undefined outside exact equilibrium"));
            var bands = JunctionNoiseBands.Logarithmic(report, 7);
            double sum = 0;
            foreach (var row in bands)
                sum += row.Charged.A;
            Near(sum, report.Charged.A, 1e-10, "junction noise: interpolated subband variance closes to complete band");
            var quantiles = JunctionNoiseQuantiles.Sample(report, new[] { 0.0, .5, 1.0 });
            bool undefinedDifference = false;
            bool medianChecked = false;
            foreach (var row in quantiles)
            {
                if (row.Channel == "A-B" && !row.FrequencyHz.HasValue)
                    undefinedDifference = true;
                if (!row.ChargeEnabled && row.Channel == "A" && row.Fraction == .5)
                {
                    Near(row.FrequencyHz.Value, (100 + 1e5) / 2, 1e-10, "junction noise: constant PSD median variance frequency is arithmetic band midpoint");
                    medianChecked = true;
                }
            }
            SelfTestHost.Check(undefinedDifference && medianChecked, "junction noise: zero-variance quantiles undefined, finite channel median retained");
            var trace = JunctionNoiseTrace.Create(report, null, "all");
            Near(trace.Charged.A, report.Charged.A, 1e-12, "junction noise: source trace recomposes total variance");
            SelfTestHost.Check(JunctionNoiseAttribution.Owners(report).Count == 2 && JunctionNoiseAttribution.Kinds(report).Count == 3,
                "junction noise: owner/kind attribution keeps shot and internal Rs distinct");
            var filtered = Fixture(1000, 2000);
            foreach (var point in filtered.Points)
            {
                double expectedPhase = (-Math.Atan(point.FrequencyHz / 1000) + Math.Atan(point.FrequencyHz / 2000)) * 180 / Math.PI;
                Near(point.Charged.CrossPhaseDegrees.Value, expectedPhase, 1e-10, "junction noise: complex receiver phase survives cross transfer");
                SelfTestHost.Check(point.Charged.Difference > 0, "junction noise: unequal receivers prevent coincident-channel cancellation");
            }
            var roundtrip = JunctionNoiseText.Parse(JunctionNoiseText.Format(report.Request));
            SelfTestHost.Check(roundtrip.OutputA == report.Request.OutputA && roundtrip.WhiteNoiseCeilingHz == 1e6,
                "junction noise: explicit white assumption ceiling and outputs roundtrip");
            SelfTestHost.Check(report.ToCsv().Contains("max_original_MNA_relative_residual") && report.ToText().Contains("2q*(If+Ir)"),
                "junction noise: transfer residuals and bidirectional carrier assumption remain in exports");
            bool refused = false;
            try { Fixture(emission: 2); } catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "junction noise: n!=1 refuses even without transit charge");
            refused = false;
            try { JunctionNoiseTrace.Create(report, new[] { 0, 0 }, "duplicate"); } catch (ArgumentException) { refused = true; }
            SelfTestHost.Check(refused, "junction noise: duplicate sources cannot silently double count trace power");
            double saved = report.Points[0].Charged.CrossPhaseDegrees.Value;
            report.Points[0].Charged.CrossPhaseDegrees = saved + 10;
            refused = false;
            try { report.Validate(); } catch (InvalidOperationException) { refused = true; }
            SelfTestHost.Check(refused, "junction noise: retained cross phase tampering detected");
            report.Points[0].Charged.CrossPhaseDegrees = saved;
            var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            refused = false;
            try { report.Validate(cancellation.Token); } catch (OperationCanceledException) { refused = true; }
            SelfTestHost.Check(refused, "junction noise: cancelled report replay never publishes exports");
        }
    }
}
