using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class BiasedAcEffectTests
    {
        private static ParameterSpec P(string name,string unit,double value)=>NonlinearStorageModelTests.P(name,unit,value);
        public static void Run()
        {
            var graph=new CircuitGraph(); var input=new NetId("in"); var node=new NetId("out"); var ground=new NetId("g");
            graph.AddNet(input,false); graph.AddNet(node,false); graph.AddNet(ground,true);
            var source=new ComponentInstanceId("v"); var capacitor=new ComponentInstanceId("c"); var primary=P("C","F",1e-6);
            var law=NonlinearStorageModelTests.Law(ElementKind.Capacitor);
            var coefficients=new Dictionary<string,ParameterSpec>();
            foreach(var key in PassiveModel.Keys) coefficients.Add(key,P(key,key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F",0));
            coefficients["parallelR"]=P("parallelR","ohm",1000);
            var passive=new PassiveModel(ElementKind.Capacitor,"Explicit educational fixture",false,coefficients,null,null,law);
            var values=new ValueMap(); values.Set(capacitor,new PartValue(primary,null,null,passive));
            var elements=new List<LabElement>{new LabElement(source,ElementKind.VoltageSource,input,ground,null,P("V","V",.7)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,input,node,P("R","ohm",1000)),new LabElement(capacitor,ElementKind.Capacitor,node,ground,primary)};
            var model=new DiodeModel(P("Is","A",1e-12),P("n","",1),null,300);
            var diodes=new[]{new DiodeElement(new ComponentInstanceId("d"),node,ground,model)};
            var drives=new Dictionary<ComponentInstanceId,AcExcitation>{{source,new AcExcitation(.001,0)}};
            const double frequency=1000;
            var report=PassiveEffectAnalysis.Analyze(graph,elements,values,capacitor,frequency,25,node,ground,diodes,drives);
            PassiveEffectResult leakage=null; foreach(var row in report.Effects) if(row.Effect=="parallelR") leakage=row;
            double bias=BiasedAcDiodeTests.Root(.7,1000,model),gd; model.Current(bias,out gd);
            double a=1+1000*gd,b=2*Math.PI*frequency*1000*law.Differential(1e-6,bias),den=a*a+b*b;
            SelfTestHost.Check(leakage!=null&&leakage.WithoutEffect.HasValue&&leakage.Failure==null
                &&Math.Abs(leakage.WithoutEffect.Value.Real-.001*a/den)<1e-9&&Math.Abs(leakage.WithoutEffect.Value.Imaginary+.001*b/den)<1e-9,
                "biased effect: removing capacitor leakage independently re-solves diode bias before both gd and Cdiff, not stale baseline tangents");
            var noDrive=new Dictionary<ComponentInstanceId,AcExcitation>();
            var zero=PassiveEffectAnalysis.Analyze(graph,elements,values,capacitor,frequency,25,node,ground,diodes,noDrive);
            bool undefined=zero.Baseline.Magnitude==0; foreach(var row in zero.Effects) undefined&=double.IsNaN(row.RelativeComplexChangePercent);
            SelfTestHost.Check(undefined,"biased effect: zero explicit AC excitation preserves DC bias but relative effect near zero remains undefined");
            PartValue original; values.TryGet(capacitor,out original);
            SelfTestHost.Check(ReferenceEquals(original.Passive,passive)&&original.Passive["parallelR"].Typ==1000&&elements[0].Source.Typ==.7,
                "biased effect: counterfactual bias/AC solves do not mutate selected model, source bias or original document");
        }
    }
}
