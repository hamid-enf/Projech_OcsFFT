using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class AcExcitationTests
    {
        private static ParameterSpec P(string name,string unit,double value)=>NonlinearStorageModelTests.P(name,unit,value);
        public static void Run()
        { IndependentSourcesAndPhase(); CurrentDriveOrientation(); SourceResistanceAndLegacy(); AcCoupledLinearCircuitNeedsNoInventedBias(); SweepAndInvalidInputs(); }
        private static void IndependentSourcesAndPhase()
        {
            var graph=new CircuitGraph(); var a=new NetId("a"); var b=new NetId("b"); var g=new NetId("g");
            graph.AddNet(a,false); graph.AddNet(b,false); graph.AddNet(g,true);
            var va=new ComponentInstanceId("va"); var vb=new ComponentInstanceId("vb");
            var elements=new List<LabElement>{new LabElement(va,ElementKind.VoltageSource,a,g,null,P("V","V",100)),
                new LabElement(vb,ElementKind.VoltageSource,b,g,null,P("V","V",-50))};
            var drives=new Dictionary<ComponentInstanceId,AcExcitation>{{va,AcExcitation.Polar(2,90)},{vb,new AcExcitation(1,-1)}};
            AssemblyFailure failure; string detail;
            var result=AcAnalysis.AtFrequency(elements,graph,100,a,b,out failure,out detail,drives);
            SelfTestHost.Check(result.HasValue&&Math.Abs(result.Value.Real+1)<1e-12&&Math.Abs(result.Value.Imaginary-3)<1e-12,
                "AC excitation: independent complex sources superpose with phase and orientation, DC values never become AC amplitudes",detail);
            drives.Remove(vb); result=AcAnalysis.AtFrequency(elements,graph,100,a,b,out failure,out detail,drives);
            SelfTestHost.Check(result.HasValue&&Math.Abs(result.Value.Real)<1e-12&&Math.Abs(result.Value.Imaginary-2)<1e-12,
                "AC excitation: unlisted voltage sources are AC shorts, not accidentally 1 V drives",detail);
            drives.Clear(); result=AcAnalysis.AtFrequency(elements,graph,100,a,b,out failure,out detail,drives);
            SelfTestHost.Check(result.HasValue&&result.Value.Magnitude==0,"AC excitation: explicit empty map means zero drive, unlike null legacy defaults",detail);
        }
        private static void CurrentDriveOrientation()
        {
            var graph=new CircuitGraph(); var n=new NetId("n"); var g=new NetId("g"); graph.AddNet(n,false); graph.AddNet(g,true);
            var id=new ComponentInstanceId("i"); var elements=new List<LabElement>{new LabElement(id,ElementKind.CurrentSource,n,g,null,P("I","A",.9)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,n,g,P("R","ohm",1000))};
            var drives=new Dictionary<ComponentInstanceId,AcExcitation>{{id,new AcExcitation(.001,.002)}};
            AssemblyFailure failure; string detail;
            var point=AcAnalysis.AtFrequency(elements,graph,100,n,g,out failure,out detail,drives);
            SelfTestHost.Check(point.HasValue&&Math.Abs(point.Value.Real+1)<1e-12&&Math.Abs(point.Value.Imaginary+2)<1e-12,
                "AC excitation: positive current A-to-B sinks from A, including quadrature current, with no implicit amplitude normalization",detail);
            drives.Clear(); point=AcAnalysis.AtFrequency(elements,graph,100,n,g,out failure,out detail,drives);
            SelfTestHost.Check(point.HasValue&&point.Value.Magnitude==0,"AC excitation: unlisted current source is an AC open",detail);
            bool refused=false; try { AcAnalysis.AtFrequency(elements,graph,100,n,g,out failure,out detail); } catch(InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,"AC excitation: null legacy mode still refuses unspecified current-source drives rather than guessing");
        }
        private static void SourceResistanceAndLegacy()
        {
            var graph=new CircuitGraph(); var n=new NetId("n"); var g=new NetId("g"); graph.AddNet(n,false); graph.AddNet(g,true);
            var id=new ComponentInstanceId("v"); var elements=new List<LabElement>{new LabElement(id,ElementKind.VoltageSource,n,g,null,P("V","V",10),P("Rs","ohm",50)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,n,g,P("R","ohm",50))};
            AssemblyFailure failure; string detail;
            var point=AcAnalysis.AtFrequency(elements,graph,100,n,g,out failure,out detail);
            SelfTestHost.Check(point.HasValue&&Math.Abs(point.Value.Real-.5)<1e-12,
                "AC source impedance: legacy unit voltage retains its actual configured series resistance, not an ideal terminal clamp",detail);
            var drives=new Dictionary<ComponentInstanceId,AcExcitation>{{id,new AcExcitation(0,-.1)}};
            point=AcAnalysis.AtFrequency(elements,graph,100,n,g,out failure,out detail,drives);
            SelfTestHost.Check(point.HasValue&&Math.Abs(point.Value.Imaginary+.05)<1e-12&&Math.Abs(point.Value.Real)<1e-12,
                "AC source impedance: explicit amplitude and series source drop share the same branch equation",detail);
        }
        private static void AcCoupledLinearCircuitNeedsNoInventedBias()
        {
            var graph=new CircuitGraph(); var input=new NetId("in"); var output=new NetId("out"); var g=new NetId("g");
            graph.AddNet(input,false); graph.AddNet(output,false); graph.AddNet(g,true);
            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,input,g,null,P("V","V",0)),
                new LabElement(new ComponentInstanceId("c1"),ElementKind.Capacitor,input,output,P("C","F",1e-6)),
                new LabElement(new ComponentInstanceId("c2"),ElementKind.Capacitor,output,g,P("C","F",1e-6))};
            var circuit=BiasedAcCircuit.Create(graph,elements);
            AssemblyFailure failure; string detail;
            var point=AcAnalysis.AtFrequency(new List<LabElement>(circuit.Elements),graph,1000,output,g,out failure,out detail);
            SelfTestHost.Check(point.HasValue&&Math.Abs(point.Value.Real-.5)<1e-12&&Math.Abs(point.Value.Imaginary)<1e-12,
                "AC linear compatibility: capacitive divider with indeterminate DC output still has a valid AC result; no unnecessary bias solve or artificial DC bleed",detail);
        }
        private static void SweepAndInvalidInputs()
        {
            var graph=new CircuitGraph(); var n=new NetId("n"); var g=new NetId("g"); graph.AddNet(n,false); graph.AddNet(g,true);
            var id=new ComponentInstanceId("v"); var elements=new List<LabElement>{new LabElement(id,ElementKind.VoltageSource,n,g,null,P("V","V",5))};
            var drives=new Dictionary<ComponentInstanceId,AcExcitation>{{id,AcExcitation.Polar(.003,-20)}};
            AssemblyFailure failure; string detail;
            var points=AcAnalysis.SweepVoltage(elements,graph,1,10000,11,n,g,out failure,out detail,drives);
            bool same=points!=null&&points.Count==11&&points[0].FrequencyHz==1&&points[10].FrequencyHz==10000;
            if(same) foreach(var p in points)
            { var single=AcAnalysis.AtFrequency(elements,graph,p.FrequencyHz,n,g,out failure,out detail,drives); same&=single.HasValue&&Math.Abs(single.Value.Real-p.Real)<1e-15&&Math.Abs(single.Value.Imaginary-p.Imaginary)<1e-15; }
            SelfTestHost.Check(same,"AC excitation: single/sweep complex results agree, exact endpoints retained",detail);
            bool refused=false; try { AcExcitation.Polar(-1,0); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"AC excitation: negative polar magnitude refused");
            refused=false; try { AcExcitation.Polar(1,double.NaN); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"AC excitation: nonfinite phase refused");
            drives.Add(new ComponentInstanceId("missing"),new AcExcitation(1,0));
            refused=false; try { AcAnalysis.AtFrequency(elements,graph,10,n,g,out failure,out detail,drives); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"AC excitation: typo in source ID is an error, never an undriven zero response");
            refused=false; try { AcAnalysis.SweepVoltage(elements,graph,1,double.PositiveInfinity,11,n,g,out failure,out detail); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"AC excitation: nonfinite sweep interval refused before any solve");
            graph.AddNet(new NetId("unconnected"),false);
            refused=false; try { AcAnalysis.AtFrequency(elements,graph,10,new NetId("unconnected"),g,out failure,out detail); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"AC excitation: a declared but unstamped measured net is not silently reported as ground");
        }
    }
}
