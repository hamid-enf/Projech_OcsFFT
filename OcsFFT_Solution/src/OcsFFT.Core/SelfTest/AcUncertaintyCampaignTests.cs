using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class AcUncertaintyCampaignTests
    {
        private static ParameterSpec P(string n,string u,double x)=>NonlinearStorageModelTests.P(n,u,x);
        private static ParameterSpec Interval(string n,string u,double min,double typ,double max)
        { return new ParameterSpec(n,u,min,typ,max,new Provenance(SourceKind.UserDefined,"Uncertainty fixture interval; no manufacturer distribution implied")); }
        private static AcUncertaintyCatalog Divider(out CircuitGraph graph,out List<LabElement> elements,out ValueMap values)
        {
            graph=new CircuitGraph(); var a=new NetId("in"); var b=new NetId("out"); var g=new NetId("g"); graph.AddNet(a,false); graph.AddNet(b,false); graph.AddNet(g,true);
            var first=new ComponentInstanceId("r1"); var second=new ComponentInstanceId("r2"); var p=Interval("R","ohm",900,1000,1100);
            elements=new List<LabElement>{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,a,g,null,P("V","V",5)),
                new LabElement(first,ElementKind.Resistor,a,b,p),new LabElement(second,ElementKind.Resistor,b,g,p)};
            values=new ValueMap(); values.Set(first,new PartValue(p)); values.Set(second,new PartValue(p));
            return new AcUncertaintyCatalog(elements,values,null);
        }
        public static void Run()
        { AnalyticCornersAndCorrelation(); ReproducibleUniform(); CoefficientAndDiodeInstantiation(); FailedSamplesAndCancellation(); }
        private static void AnalyticCornersAndCorrelation()
        {
            CircuitGraph graph; List<LabElement> elements; ValueMap values; var catalog=Divider(out graph,out elements,out values);
            var design=new AcUncertaintyDesign(catalog,AcUncertaintySampling.JointEndpoints,2,42);
            var report=AcUncertaintyCampaign.Run(graph,catalog,design,1000,25,new NetId("out"),new NetId("g"));
            SelfTestHost.Check(report.Runs.Count==4&&report.Statistics.Refused==0&&Math.Abs(report.Statistics.MinimumMagnitude.Value-.45)<1e-12
                &&Math.Abs(report.Statistics.MaximumMagnitude.Value-.55)<1e-12&&Math.Abs(report.Baseline.Real-.5)<1e-12,
                "joint uncertainty: independent resistor endpoint combinations reproduce the analytic divider, not ValueMap-only phantom variation");
            var groups=new Dictionary<string,string>(); foreach(var p in catalog.Parameters) groups.Add(p.Key,"same lot quantile");
            var correlated=new AcUncertaintyDesign(catalog,AcUncertaintySampling.JointEndpoints,2,42,groups);
            var linked=AcUncertaintyCampaign.Run(graph,catalog,correlated,1000,25,new NetId("out"),new NetId("g"));
            bool half=linked.Runs.Count==2; foreach(var row in linked.Runs) half&=row.Response.HasValue&&Math.Abs(row.Response.Value.Real-.5)<1e-12;
            SelfTestHost.Check(half&&correlated.GroupCount==1,"joint uncertainty: explicit shared normalized quantiles preserve matched resistor ratio; not an invented arbitrary covariance matrix");
            PartValue original; values.TryGet(new ComponentInstanceId("r1"),out original);
            SelfTestHost.Check(original.Primary.Min==900&&original.Primary.Typ==1000&&elements[1].Primary.Typ==1000,"joint uncertainty: corner campaign never rewrites original ranges or source document");
        }
        private static void ReproducibleUniform()
        {
            CircuitGraph graph; List<LabElement> elements; ValueMap values; var catalog=Divider(out graph,out elements,out values);
            var first=new AcUncertaintyDesign(catalog,AcUncertaintySampling.UniformDeclaredIntervals,32,0).Generate();
            var second=new AcUncertaintyDesign(catalog,AcUncertaintySampling.UniformDeclaredIntervals,32,0).Generate();
            var different=new AcUncertaintyDesign(catalog,AcUncertaintySampling.UniformDeclaredIntervals,32,1).Generate();
            bool same=true,changed=false,inside=true;
            for(int i=0;i<first.Count;i++) foreach(var p in catalog.Parameters)
            { same&=first[i][p.Key]==second[i][p.Key]; changed|=first[i][p.Key]!=different[i][p.Key]; inside&=first[i][p.Key]>=900&&first[i][p.Key]<=1100; }
            SelfTestHost.Check(same&&changed&&inside,"joint uncertainty: platform-independent seeded sequence includes seed zero and remains within explicit declared intervals");
            elements.Reverse(); var reversed=new AcUncertaintyCatalog(elements,values,null);
            var reordered=new AcUncertaintyDesign(reversed,AcUncertaintySampling.UniformDeclaredIntervals,32,0).Generate();
            same=true; for(int i=0;i<first.Count;i++) foreach(var p in catalog.Parameters) same&=first[i][p.Key]==reordered[i][p.Key];
            SelfTestHost.Check(same,"joint uncertainty: stable parameter/group keys prevent input iteration order from changing sampled assignments");
        }
        private static void CoefficientAndDiodeInstantiation()
        {
            var graph=new CircuitGraph(); var input=new NetId("in"); var output=new NetId("out"); var g=new NetId("g"); graph.AddNet(input,false); graph.AddNet(output,false); graph.AddNet(g,true);
            var c=new ComponentInstanceId("c"); var d=new ComponentInstanceId("d"); var cp=P("C","F",1e-6);
            var coefficients=new Dictionary<string,ParameterSpec>(); foreach(var key in PassiveModel.Keys)
            { string unit=key=="tcr"?"1/K":key.EndsWith("R",StringComparison.Ordinal)?"ohm":key.EndsWith("L",StringComparison.Ordinal)?"H":"F"; coefficients.Add(key,P(key,unit,0)); }
            coefficients["seriesR"]=Interval("ESR","ohm",1,2,3);
            var law=new NonlinearStorageModel(ElementKind.Capacitor,Interval("knee","V",.5,1,1.5),P("floor","1",.2),P("max","V",10));
            var model=new PassiveModel(ElementKind.Capacitor,"Uncertainty nonlinear fixture",false,coefficients,null,null,law);
            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,input,g,null,P("V","V",.6)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,input,output,P("R","ohm",1000)),new LabElement(c,ElementKind.Capacitor,output,g,cp)};
            var values=new ValueMap(); values.Set(c,new PartValue(cp,null,null,model));
            var dm=new DiodeModel(Interval("Is","A",.5e-12,1e-12,2e-12),P("n","",1),P("Rs","ohm",10),300);
            values.Set(d,new PartValue(dm.SaturationCurrent,dm.Emission,dm.SeriesResistance));
            var diodes=new[]{new DiodeElement(d,output,g,dm)};
            var catalog=new AcUncertaintyCatalog(elements,values,diodes); var assignments=new Dictionary<string,double>();
            foreach(var p in catalog.Parameters) assignments.Add(p.Key,p.Specification.Max);
            var variant=catalog.Instantiate(assignments); PartValue sampled; variant.Values.TryGet(c,out sampled);
            SelfTestHost.Check(catalog.Parameters.Count==3&&sampled.Passive["seriesR"].Typ==3&&sampled.Passive.NonlinearStorage.Knee.Typ==1.5
                &&variant.Diodes[0].Model.SaturationCurrent.Typ==2e-12&&model["seriesR"].Typ==2,
                "joint uncertainty: attributed ESR/material knee and diode Is are instantiated together, preserving original models and validity ceilings");
            var report=AcUncertaintyCampaign.Run(graph,catalog,new AcUncertaintyDesign(catalog,AcUncertaintySampling.JointEndpoints,2,42),1000,25,output,g);
            bool varied=false; double previous=report.Runs[0].Response.Value.Magnitude;
            foreach(var row in report.Runs) if(row.Response.HasValue) varied|=Math.Abs(row.Response.Value.Magnitude-previous)>1e-7;
            SelfTestHost.Check(report.Runs.Count==8&&report.Statistics.Refused==0&&varied,"joint uncertainty: every coefficient/diode/material sample recompiles and solves an actually different biased AC circuit");
            var held=new AcUncertaintyCatalog(elements,values,diodes,false);
            SelfTestHost.Check(held.Parameters.Count==0,"joint uncertainty: coefficient opt-out freezes material/diode intervals rather than secretly activating them");
        }
        private static void FailedSamplesAndCancellation()
        {
            var graph=new CircuitGraph(); var n=new NetId("n"); var g=new NetId("g"); graph.AddNet(n,false); graph.AddNet(g,true);
            var resistor=new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,n,g,P("R","ohm",1000));
            var source=new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,n,g,null,Interval("V","V",-1,.2,.3));
            var window=new JunctionExtension(P("BV","V",0),P("IBV","A",0),P("VbrSlope","V",0),P("BVtemp","V/K",0),
                P("Iphoto","A",0),P("Vmin","V",-.1),P("Vmax","V",1),
                "Explicit joint uncertainty diode voltage-validity fixture");
            var diode=new DiodeElement(new ComponentInstanceId("d"),n,g,
                new DiodeModel(P("Is","A",1e-12),P("n","",1),null,300,extension:window));
            var catalog=new AcUncertaintyCatalog(new[]{resistor,source},new ValueMap(),new[]{diode});
            var design=new AcUncertaintyDesign(catalog,AcUncertaintySampling.JointEndpoints,2,2);
            var report=AcUncertaintyCampaign.Run(graph,catalog,design,1000,25,n,g);
            SelfTestHost.Check(report.Statistics.Refused==1&&report.Statistics.Successful==1&&report.Runs.Count==2&&report.Runs[0].Failure!=null,
                "joint uncertainty: invalid reverse-bias endpoint is retained as refused, never resampled or silently counted as zero output");
            string csv; var culture=CultureInfo.CurrentCulture;
            try { CultureInfo.CurrentCulture=new CultureInfo("sv-SE"); csv=report.ToCsv(); }
            finally { CultureInfo.CurrentCulture=culture; }
            SelfTestHost.Check(csv.Contains("refused")&&csv.Contains("real_V,imaginary_V")&&csv.Contains("source")&&report.ToText().Contains("conditional on successful samples"),
                "joint uncertainty export: response status, full sampled assignments, seed and conditional-statistics warning survive culture-invariant export");
            var cancel=new CancellationTokenSource(); cancel.Cancel(); bool refused=false;
            try { AcUncertaintyCampaign.Run(graph,catalog,design,1000,25,n,g,cancellation:cancel.Token); } catch(OperationCanceledException) { refused=true; } cancel.Dispose();
            SelfTestHost.Check(refused,"joint uncertainty: cancelled campaign returns no partial successful report");
            refused=false; try { new AcUncertaintyDesign(catalog,AcUncertaintySampling.UniformDeclaredIntervals,1,0); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"joint uncertainty: invalid sample count is refused before simulation");
        }
    }
}
