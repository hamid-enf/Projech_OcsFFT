using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class AcTwoPortTests
    {
        private static ParameterSpec P(double r)=>NonlinearStorageModelTests.P("R","ohm",r);
        private static List<LabElement> Network(out CircuitGraph graph)
        {
            var a=new NetId("a"); var b=new NetId("b"); var g=new NetId("g");
            graph=new CircuitGraph(); graph.AddNet(a,false); graph.AddNet(b,false); graph.AddNet(g,true);
            return new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("ra"),ElementKind.Resistor,a,g,P(100)),
                new LabElement(new ComponentInstanceId("rb"),ElementKind.Resistor,b,g,P(100)),
                new LabElement(new ComponentInstanceId("bridge"),ElementKind.Resistor,a,b,P(100))
            };
        }
        private static AcPort Port(string name,double reference=50)=>new AcPort(name,new NetId(name),new NetId("g"),reference);
        public static void Run()
        {
            AnalyticBridge(); UnequalReferencesAndSuppression(); SingularInverseAndBounds();
        }
        private static void AnalyticBridge()
        {
            CircuitGraph graph; var elements=Network(out graph);
            var report=AcTwoPort.Run(graph,elements,new ValueMap(),null,1000,25,Port("a"),Port("b"));
            SelfTestHost.Check(Math.Abs(report.Z11.Real-200.0/3)<1e-9&&Math.Abs(report.Z12.Real-100.0/3)<1e-9
                &&Math.Abs(report.Z21.Real-100.0/3)<1e-9&&Math.Abs(report.Z22.Real-200.0/3)<1e-9,
                "two-port: actual normalized injection experiments reproduce inverse nodal admittance of resistor bridge, with correct column orientation");
            SelfTestHost.Check(Math.Abs(report.Y11.Value.Real-.02)<1e-12&&Math.Abs(report.Y12.Value.Real+.01)<1e-12
                &&Math.Abs(report.S11.Value.Real-1.0/15)<1e-12&&Math.Abs(report.S21.Value.Real-4.0/15)<1e-12,
                "two-port: analytic bridge Y and matched-reference S agree; S21 is not open-circuit voltage gain");
            SelfTestHost.Check(Math.Abs(report.MinimumHermitianEigenvalueOhms-100.0/3)<1e-9&&report.RelativeReciprocityMismatch<1e-12
                &&Math.Abs(report.Port1ImpedanceWithPort2ReferenceLoad.Value.Real-(200.0/3-(100.0/3)*(100.0/3)/(200.0/3+50)))<1e-9,
                "two-port: single-frequency Hermitian and reciprocity diagnostics, plus reference-terminated input impedance, follow same Z matrix");
            SelfTestHost.Check(report.ToCsv().Contains("current_normalization_peak_A")&&report.ToText().Contains("not a calibrated RF fixture",StringComparison.OrdinalIgnoreCase),
                "two-port export retains normalized experiments and physical limitations");
        }
        private static void UnequalReferencesAndSuppression()
        {
            CircuitGraph graph; var elements=Network(out graph);
            elements.Add(new LabElement(new ComponentInstanceId("biascurrent"),ElementKind.CurrentSource,new NetId("a"),new NetId("g"),null,
                NonlinearStorageModelTests.P("I","A",.01)));
            var report=AcTwoPort.Run(graph,elements,new ValueMap(),null,1000,25,Port("a",25),Port("b",100));
            SelfTestHost.Check(Math.Abs(report.Z11.Real-200.0/3)<1e-9&&Math.Abs((report.S12.Value-report.S21.Value).Magnitude)<1e-12,
                "two-port: nonzero configured DC source is suppressed for AC tests; real unequal reference resistances retain power-normalized reciprocity");
            foreach(var experiment in report.Experiments)
                SelfTestHost.Check(experiment.MaximumRelativeResidual<1e-10,"two-port: each actual test-current solve has a small normalized assembled residual");
        }
        private static void SingularInverseAndBounds()
        {
            CircuitGraph graph; var elements=Network(out graph);
            var same=new AcPort("same",new NetId("a"),new NetId("g"),50);
            bool refused=false; try { AcTwoPort.Run(graph,elements,new ValueMap(),null,1000,25,Port("a"),same); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"two-port: duplicate physical port refused instead of pretending independent measurements");
            refused=false; try { new AcPort("bad",new NetId("a"),new NetId("g"),0); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"two-port: nonpositive reference resistance refused");
            var cancel=new CancellationTokenSource(); cancel.Cancel(); refused=false;
            try { AcTwoPort.Run(graph,elements,new ValueMap(),null,1000,25,Port("a"),Port("b"),cancel.Token); } catch(OperationCanceledException) { refused=true; } cancel.Dispose();
            SelfTestHost.Check(refused,"two-port: pre-cancelled experiment set returns no partial matrix");
        }
    }
}
