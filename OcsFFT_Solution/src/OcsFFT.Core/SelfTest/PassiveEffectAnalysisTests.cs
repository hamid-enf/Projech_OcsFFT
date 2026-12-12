using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class PassiveEffectAnalysisTests
    {
        private static ParameterSpec P(string name,string unit,double v) { return ParameterSpec.Exact(name,unit,v,new Provenance(SourceKind.UserDefined,"AC ablation analytic fixture")); }
        private static PassiveModel Model(bool absorption=false)
        {
            var coefficients=new Dictionary<string,ParameterSpec>();
            foreach(string key in PassiveModel.Keys)
            {
                string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F";
                coefficients.Add(key,P(key,unit,key=="parallelR"?1000:absorption&&key=="absorptionR"?1e6:absorption&&key=="absorptionC"?1e-8:0));
            }
            return new PassiveModel(ElementKind.Capacitor,"test",false,coefficients);
        }
        public static void Run()
        {
            var graph=new CircuitGraph(); var input=new NetId("in"); var output=new NetId("out"); var ground=new NetId("gnd");
            graph.AddNet(input,false); graph.AddNet(output,false); graph.AddNet(ground,true);
            var cap=new ComponentInstanceId("c"); var source=new ComponentInstanceId("v"); var primary=P("C","F",1e-6);
            var elements=new List<LabElement> {
                new LabElement(source,ElementKind.VoltageSource,input,ground,null,P("V","V",1)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,input,output,P("R","ohm",1000)),
                new LabElement(cap,ElementKind.Capacitor,output,ground,primary)};
            var model=Model(); var values=new ValueMap(); values.Set(cap,new PartValue(primary,null,null,model));
            const double frequency=100;
            var report=PassiveEffectAnalysis.Analyze(graph,elements,values,cap,frequency,25,output,ground);
            double a=2*Math.PI*frequency*.001,expectedBaseline=1/Math.Sqrt(4+a*a),expectedWithout=1/Math.Sqrt(1+a*a);
            bool found=false;
            foreach(var effect in report.Effects) if(effect.Effect=="parallelR")
            {
                found=effect.Failure==null&&Math.Abs(effect.WithoutEffect.Value.Magnitude-expectedWithout)<1e-10
                    &&Math.Abs(effect.RelativeComplexChangePercent-100/Math.Sqrt(1+a*a))<1e-9;
            }
            SelfTestHost.Check(found&&Math.Abs(report.Baseline.Magnitude-expectedBaseline)<1e-10&&report.Effects.Count==2,
                "AC ablation: leakage removal is a genuinely re-solved complex RC counterfactual, not coefficient magnitude ranking");
            PartValue unchanged; values.TryGet(cap,out unchanged);
            SelfTestHost.Check(ReferenceEquals(model,unchanged.Passive)&&unchanged.Passive["parallelR"].Typ==1000&&graph.NetCount==3&&elements.Count==3,
                "AC ablation: report never changes document coefficients, primitives or authoritative graph");
            values.Set(cap,new PartValue(primary,null,null,Model(absorption:true)));
            report=PassiveEffectAnalysis.Analyze(graph,elements,values,cap,frequency,25,output,ground);
            bool removedPair=false; foreach(var effect in report.Effects) if(effect.Effect=="absorption") removedPair=effect.Failure==null;
            SelfTestHost.Check(removedPair,"AC ablation: dielectric absorption R/C are removed atomically without an invalid half-branch");
            elements[0]=new LabElement(source,ElementKind.VoltageSource,input,ground,null,P("V","V",0));
            // A zero DC source is not a zero AC drive: null excitation maps use
            // the legacy unit voltage-source phasor. Explicit empty map means off.
            report=PassiveEffectAnalysis.Analyze(graph,elements,values,cap,frequency,25,output,ground,
                excitations:new Dictionary<ComponentInstanceId,AcExcitation>());
            bool undefined=report.Baseline.Magnitude==0; foreach(var effect in report.Effects) undefined&=double.IsNaN(effect.RelativeComplexChangePercent)&&double.IsNaN(effect.PhaseChangeDegrees);
            SelfTestHost.Check(undefined,"AC ablation: zero baseline cannot produce a fake relative accuracy or phase");
        }
    }
}
