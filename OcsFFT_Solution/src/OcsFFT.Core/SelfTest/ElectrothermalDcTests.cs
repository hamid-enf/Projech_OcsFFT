using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ElectrothermalDcTests
    {
        private static ParameterSpec P(string n,string u,double v)=>NonlinearStorageModelTests.P(n,u,v);
        private static PassiveModel Model(double alpha,double theta=100,double maximum=200)
        {
            var coeff=new Dictionary<string,ParameterSpec>(); foreach(var key in PassiveModel.Keys)
            { string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F"; coeff.Add(key,P(key,unit,key=="tcr"?alpha:0)); }
            var thermal=new ResistorThermalModel(P("Rtheta","K/W",theta),P("Ctheta","J/K",.01),P("Tmax","degC",maximum));
            return new PassiveModel(ElementKind.Resistor,"Explicit test thermal resistor",false,coeff,thermal);
        }
        private static PassiveNetwork Network(bool current,double drive,double alpha,out CircuitGraph graph,out List<LabElement> elements,out ValueMap values,double maximum=200)
        {
            graph=new CircuitGraph(); var n=new NetId("n"); var g=new NetId("g"); graph.AddNet(n,false); graph.AddNet(g,true);
            var r=new ComponentInstanceId("r"); var p=P("R","ohm",1000);
            elements=new List<LabElement>{new LabElement(r,ElementKind.Resistor,n,g,p),
                new LabElement(new ComponentInstanceId("source"),current?ElementKind.CurrentSource:ElementKind.VoltageSource,current?g:n,current?n:g,null,P(current?"I":"V",current?"A":"V",drive))};
            values=new ValueMap(); values.Set(r,new PartValue(p,null,null,Model(alpha,maximum:maximum)));
            return PassiveNetwork.Compile(graph,elements,values,25);
        }
        public static void Run()
        { AnalyticVoltageAndCurrent(); HeatedNoise(); MultipleMasses(); RefusalsAndColdCompatibility(); }
        private static void AnalyticVoltageAndCurrent()
        {
            foreach(bool current in new[]{false,true})
            {
                CircuitGraph graph; List<LabElement> elements; ValueMap values;
                var network=Network(current,current?.01:10,.004,out graph,out elements,out values);
                var result=ElectrothermalDcAnalysis.Solve(network);
                double rise=current?10/(1-.004*10):20/(1+Math.Sqrt(1+4*.004*10));
                var read=result.Resistors[0];
                SelfTestHost.Check(Math.Abs(read.Celsius-25-rise)<1e-5&&Math.Abs(read.ResistanceOhms-1000*(1+.004*rise))<1e-4
                    &&Math.Abs(read.Celsius-25-100*read.PowerWatts)<1e-6&&result.Stability.Contains("passed"),
                    "electrothermal DC: "+(current?"current":"voltage")+" driven TCR equilibrium matches independent closed form, not ambient-power substitution");
                PartValue original; values.TryGet(new ComponentInstanceId("r"),out original);
                SelfTestHost.Check(elements[0].Primary.Typ==1000&&original.Primary.Typ==1000&&network.Elements[0].Primary.Typ==1000,
                    "electrothermal DC: solving hot operating point does not rewrite original nominal model or compiled cold network");
            }
        }
        private static void HeatedNoise()
        {
            CircuitGraph graph; List<LabElement> elements; ValueMap values;
            Network(true,.01,.004,out graph,out elements,out values);
            var warm=ResistorNoisePlan.Create(graph,elements,values,25,equilibrate:true);
            var cold=ResistorNoisePlan.Create(graph,elements,values,25);
            var n=new NetId("n"); var g=new NetId("g"); var rows=warm.AtFrequency(1000,n,g);
            var read=warm.ThermalEquilibrium.Resistors[0]; double expected=4*1.380649e-23*(read.Celsius+273.15)*read.ResistanceOhms;
            SelfTestHost.Check(rows.Count==1&&Math.Abs(rows[0].OutputPowerDensity/expected-1)<1e-11&&cold.ThermalEquilibrium==null,
                "heated Johnson noise: both R(T) transfer and each bound resistor's absolute equilibrium temperature replace cold-ambient values, opt-in only");
            var band=warm.Integrate(10,1000,33,n,g);
            SelfTestHost.Check(ReferenceEquals(band.ThermalEquilibrium,warm.ThermalEquilibrium)&&band.ToCsv().Contains("resistor_thermal_equilibrium="),
                "heated Johnson noise: spectrum/export retain equilibrium readbacks and stability qualification, not an anonymous changed noise number");
        }
        private static void MultipleMasses()
        {
            var graph=new CircuitGraph(); var top=new NetId("top"); var mid=new NetId("mid"); var g=new NetId("g"); graph.AddNet(top,false); graph.AddNet(mid,false); graph.AddNet(g,true);
            var p=P("R","ohm",1000); var r1=new ComponentInstanceId("r1"); var r2=new ComponentInstanceId("r2");
            var elements=new[]{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,top,g,null,P("V","V",20)),
                new LabElement(r1,ElementKind.Resistor,top,mid,p),new LabElement(r2,ElementKind.Resistor,mid,g,p)};
            var values=new ValueMap(); values.Set(r1,new PartValue(p,null,null,Model(.004))); values.Set(r2,new PartValue(p,null,null,Model(.004)));
            var result=ElectrothermalDcAnalysis.Solve(PassiveNetwork.Compile(graph,elements,values,25));
            double rise=20/(1+Math.Sqrt(1+.16)); bool ok=result.Resistors.Count==2;
            foreach(var t in result.Resistors) ok&=Math.Abs(t.Celsius-25-rise)<1e-5;
            SelfTestHost.Check(ok,"electrothermal DC: two coupled series resistors solve the same current at both hot temperatures, rather than independent cold powers");
        }
        private static void RefusalsAndColdCompatibility()
        {
            CircuitGraph graph; List<LabElement> elements; ValueMap values;
            var network=Network(true,.1,.004,out graph,out elements,out values); bool refused=false;
            try { ElectrothermalDcAnalysis.Solve(network); } catch(InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,"electrothermal DC: positive-TCR current-driven runaway does not publish an ambient/subambient or ceiling-clipped equilibrium");
            network=Network(false,100,0,out graph,out elements,out values,maximum:30); refused=false;
            try { ElectrothermalDcAnalysis.Solve(network); } catch(InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,"electrothermal DC: equilibrium beyond declared ceiling is refused, not interpreted as simulated damage");
            var cancel=new CancellationTokenSource(); cancel.Cancel(); refused=false;
            try { ElectrothermalDcAnalysis.Solve(network,cancellation:cancel.Token); } catch(OperationCanceledException) { refused=true; } cancel.Dispose();
            SelfTestHost.Check(refused,"electrothermal DC: cancelled work returns no partially committed equilibrium");
            var p=P("R","ohm",1000); var simple=new[]{new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,new NetId("n"),new NetId("g"),p)};
            var noThermal=ElectrothermalDcAnalysis.Solve(PassiveNetwork.Compile(graph,simple,new ValueMap(),25));
            SelfTestHost.Check(noThermal.Resistors.Count==0&&noThermal.Elements[0].Primary.Typ==1000,
                "electrothermal DC: unconfigured thermal models gain no invented mounting coefficients or heating behaviour");
        }
    }
}
