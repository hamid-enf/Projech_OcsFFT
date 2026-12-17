using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class BiasedAcDiodeTests
    {
        private static ParameterSpec P(string name,string unit,double value)=>NonlinearStorageModelTests.P(name,unit,value);
        internal static double Root(double supply,double resistance,DiodeModel model)
        {
            double lo=Math.Min(0,supply)-1,hi=Math.Max(0,supply)+1;
            for(int i=0;i<160;i++) { double v=(lo+hi)/2,g; double f=(supply-v)/resistance-model.Current(v,out g); if(f>0) lo=v; else hi=v; }
            return (lo+hi)/2;
        }
        public static void Run()
        {
            foreach(double series in new[]{0.0,20.0}) foreach(double dc in new[]{-.05,.4,.8}) CompareIndependentDerivative(dc,series);
            MaterialAndDiodeShareBias(); FrequencyBandAndOwnerGuards();
        }
        private static void CompareIndependentDerivative(double dc,double series)
        {
            var graph=new CircuitGraph(); var input=new NetId("in"); var node=new NetId("out"); var ground=new NetId("g");
            graph.AddNet(input,false); graph.AddNet(node,false); graph.AddNet(ground,true);
            var source=new ComponentInstanceId("v"); var owner=new ComponentInstanceId("d");
            var model=new DiodeModel(P("Is","A",1e-12),P("n","",1),P("Rs","ohm",series),300);
            var elements=new List<LabElement>{new LabElement(source,ElementKind.VoltageSource,input,ground,null,P("V","V",dc)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,input,node,P("R","ohm",1000))};
            var diodes=new[]{new DiodeElement(owner,node,ground,model)};
            var circuit=BiasedAcCircuit.Create(graph,elements,diodes);
            AssemblyFailure failure; string detail;
            var point=AcAnalysis.AtFrequency(new List<LabElement>(circuit.Elements),graph,100,node,ground,out failure,out detail);
            const double delta=1e-5;
            double derivative=(Root(dc+delta,1000,model)-Root(dc-delta,1000,model))/(2*delta);
            var b=circuit.Diodes[0];
            SelfTestHost.Check(point.HasValue&&Math.Abs(point.Value.Real-derivative)<2e-7&&Math.Abs(point.Value.Imaginary)<1e-12
                &&Math.Abs(b.Voltage-Root(dc,1000,model))<1e-7,
                "diode AC: terminal tangent agrees with independent bisection DC derivative (bias "+dc+", Rs "+series+")",detail);
            SelfTestHost.Check(Math.Abs((dc-b.Voltage)/1000-b.Current)<2e-9&&b.Conductance>=0,
                "diode AC: readback is common solved DC bias, not the phasor or an affine DC current injected into AC");
        }
        private static void MaterialAndDiodeShareBias()
        {
            var graph=new CircuitGraph(); var input=new NetId("in"); var node=new NetId("out"); var ground=new NetId("g");
            graph.AddNet(input,false); graph.AddNet(node,false); graph.AddNet(ground,true);
            var source=new ComponentInstanceId("v"); var capacitor=new ComponentInstanceId("c");
            var primary=P("C","F",1e-6); primary.Validity=new ValidityRange("nominal capacitance","F",.9e-6,1.1e-6); var law=NonlinearStorageModelTests.Law(ElementKind.Capacitor);
            var model=new DiodeModel(P("Is","A",1e-12),P("n","",1),P("Rs","ohm",10),300);
            var elements=new List<LabElement>{new LabElement(source,ElementKind.VoltageSource,input,ground,null,P("V","V",.7)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,input,node,P("R","ohm",1000)),new LabElement(capacitor,ElementKind.Capacitor,node,ground,primary)};
            var storage=new[]{new NonlinearStorageBinding(capacitor,capacitor,primary,law)};
            var circuit=BiasedAcCircuit.Create(graph,elements,new[]{new DiodeElement(new ComponentInstanceId("d"),node,ground,model)},storage);
            var drive=new Dictionary<ComponentInstanceId,AcExcitation>{{source,AcExcitation.Polar(.002,35)}};
            AssemblyFailure failure; string detail; const double f=1000;
            var point=AcAnalysis.AtFrequency(new List<LabElement>(circuit.Elements),graph,f,node,ground,out failure,out detail,drive);
            double bias=Root(.7,1000,model),g; model.Current(bias,out g);
            double a=1+1000*g,b=2*Math.PI*f*1000*law.Differential(1e-6,bias),den=a*a+b*b;
            var phasor=drive[source]; double re=(phasor.Real*a+phasor.Imaginary*b)/den,im=(phasor.Imaginary*a-phasor.Real*b)/den;
            SelfTestHost.Check(point.HasValue&&Math.Abs(point.Value.Real-re)<1e-9&&Math.Abs(point.Value.Imaginary-im)<1e-9,
                "biased AC: complex RC+diode response uses Cdiff and terminal gd from the SAME DC solution with independent phase/amplitude",detail);
            SelfTestHost.Check(elements.Count==3&&elements[2].Primary.Typ==1e-6&&elements[0].Source.Typ==.7,
                "biased AC: creating tangent circuit never rewrites original components or DC sources");
        }
        private static void FrequencyBandAndOwnerGuards()
        {
            var graph=new CircuitGraph(); var n=new NetId("n"); var g=new NetId("g"); graph.AddNet(n,false); graph.AddNet(g,true);
            var p=P("Is","A",1e-12); p.ValidWithinFrequency(1,100);
            var d=new DiodeElement(new ComponentInstanceId("d"),n,g,new DiodeModel(p,P("n","",1),null,300));
            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,n,g,null,P("V","V",.2))};
            var circuit=BiasedAcCircuit.Create(graph,elements,new[]{d}); bool refused=false;
            try { AssemblyFailure f; string detail; AcAnalysis.AtFrequency(new List<LabElement>(circuit.Elements),graph,101,n,g,out f,out detail); }
            catch(InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,"diode AC: coefficient frequency validity survives terminal-tangent conversion");
            refused=false; try { BiasedAcCircuit.Create(graph,elements,new[]{d,d}); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"diode AC: duplicate ownership is refused, never summed as two physical diodes");
            refused=false; try { BiasedAcCircuit.Create(graph,elements,new[]{new DiodeElement(d.Owner,new NetId("absent"),g,d.Model)}); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"diode AC: absent terminal cannot silently alias ground during bias readback");
            elements[0]=new LabElement(elements[0].Owner,ElementKind.VoltageSource,n,g,null,P("V","V",-1));
            var provenance=new Provenance(SourceKind.UserDefined,"explicit AC diode voltage-window fixture");
            var boundedExtension=new JunctionExtension(
                P("BV","V",0),P("IBV","A",0),P("VbrSlope","V",0),P("BVtemp","V/K",0),P("Iphoto","A",0),
                ParameterSpec.Exact("Vmin","V",-.5,provenance),
                ParameterSpec.Exact("Vmax","V",1.0,provenance),
                "Explicit AC reverse-voltage operating interval");
            var bounded=new DiodeElement(d.Owner,n,g,new DiodeModel(
                P("Is","A",1e-12),P("n","",1),null,300,extension:boundedExtension));
            refused=false; try { BiasedAcCircuit.Create(graph,elements,new[]{bounded}); } catch(InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,"diode AC: an explicitly out-of-validity reverse bias is refused, never promoted into an unsupported tangent");
        }
    }
}
