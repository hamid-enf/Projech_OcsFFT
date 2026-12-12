using System;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class RebiasedTerminationTests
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
            var resistor = new LabElement(new ComponentInstanceId("r"), ElementKind.Resistor, node, ground, P("R", "ohm", 1000));
            var elements = new[] { resistor };
            var input = new AcPort("input", node, ground, 50);
            var output = new AcPort("output", node, ground, 75);
            var source = new TwoPortTermination(1000);
            var load = new TwoPortTermination(1000);
            var report = RebiasedTermination.Run(graph, elements, new ValueMap(), null, input, output, source, load, .1, 100, 1000, 3, 25);
            SelfTestHost.Check(Math.Abs(report.InputDcVolts - .1 / 3) < 1e-10 &&
                Math.Abs(report.InputDcAmperes - (.1 - .1 / 3) / 1000) < 1e-12 &&
                Math.Abs(report.LoadDcAmperes - .1 / 3000) < 1e-12,
                "terminated rebias: actual loaded resistive DC divider and both branch current readbacks");
            SelfTestHost.Check(report.Refused == 0 && Math.Abs(report.Points[0].LoadVoltage.Real - 1.0 / 3) < 1e-10 &&
                Math.Abs(report.Points[0].TransducerGain - 4.0 / 9) < 1e-10 && report.Points[0].RelativePowerClosure < 1e-10,
                "terminated rebias: stamped AC divider and RMS transducer power agree with analytic solution");
            SelfTestHost.Check(graph.Nets.Count == 2 && elements.Length == 1 && elements[0] == resistor,
                "terminated rebias: added analysis topology never mutates original graph or primitive collection");
            var diode = new DiodeElement(new ComponentInstanceId("d"), node, ground,
                new DiodeModel(P("Is", "A", 1e-6), P("n", "", 1), null, 298.15, 298.15));
            var nonlinear = RebiasedTermination.Run(graph, elements, new ValueMap(), new[] { diode }, input, output,
                source, load, .1, 100, 1000, 3, 25);
            SelfTestHost.Check(nonlinear.Diodes.Count == 1 && nonlinear.Diodes[0].Voltage > 0 &&
                nonlinear.InputDcVolts < report.InputDcVolts && nonlinear.Points[0].LoadVoltage.Real < report.Points[0].LoadVoltage.Real,
                "terminated rebias: added DC source changes diode bias and AC tangent instead of reusing unloaded derivative");
            double conductance = nonlinear.Diodes[0].Conductance;
            double expected = .001 / (.003 + conductance);
            SelfTestHost.Check(Math.Abs(nonlinear.Points[0].LoadVoltage.Real - expected) < 1e-9,
                "terminated rebias: solved diode tangent enters the same terminated AC topology");
            var coupled = RebiasedTermination.Run(graph, elements, new ValueMap(), null, input, output,
                new TwoPortTermination(1000, 0, 1e-6), load, .1, 100, 1000, 3, 25);
            SelfTestHost.Check(Math.Abs(coupled.InputDcVolts) < 1e-10 && Math.Abs(coupled.InputDcAmperes) < 1e-10 &&
                coupled.Points[0].LoadVoltage.Magnitude > 0 && coupled.Points[0].LoadVoltage.Magnitude < 1.0 / 3,
                "terminated rebias: actual series capacitor blocks DC but couples frequency-dependent AC");
            var held = new LabElement(new ComponentInstanceId("held"), ElementKind.VoltageSource, node, ground,
                null, P("existing DC", "V", .02));
            var retained = RebiasedTermination.Run(graph, new[] { resistor, held }, new ValueMap(), null,
                input, output, source, load, .1, 100, 1000, 3, 25);
            SelfTestHost.Check(Math.Abs(retained.InputDcVolts - .02) < 1e-10 && retained.Points[0].LoadVoltage.Magnitude < 1e-10,
                "terminated rebias: original voltage source DC retained while its independent AC phasor is explicitly zero");
            var linear = BiasedAcCircuit.Create(graph, elements);
            var forced = BiasedAcCircuit.Create(graph, elements, null, null, true);
            SelfTestHost.Check(linear.OperatingPoint == null && forced.OperatingPoint != null && forced.OperatingPoint.Ok,
                "terminated rebias: mandatory-bias option does not impose DC solve on existing ordinary linear AC workflow");
            bool refused = false;
            try { RebiasedTermination.Run(graph, elements, new ValueMap(), null, input, output, source, load, .1,
                100, 1000, 3, 25, new CancellationToken(true)); }
            catch (OperationCanceledException) { refused = true; }
            SelfTestHost.Check(refused, "terminated rebias: cancellation before topology/bias publishes nothing");
            SelfTestHost.Check(report.ToCsv().Contains("input_DC_A") && report.ToText().Contains("ALL original independent AC drives are suppressed"),
                "terminated rebias: reproducible DC readbacks and explicit AC source policy in qualified export");
        }
    }
}
