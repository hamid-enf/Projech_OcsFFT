using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class AcSensitivityTests
    {
        private static ParameterSpec P(string n,string u,double x)=>NonlinearStorageModelTests.P(n,u,x);
        private static ParameterSpec I(string n,double min,double typ,double max)
        {
            return new ParameterSpec(n,"ohm",min,typ,max,new Provenance(SourceKind.UserDefined,"Analytic sensitivity fixture; not calibration"));
        }
        public static void Run()
        {
            DividerSlopes(); ComplexRcSlope(); BoundaryAndCancellation(); RefusalAccounting(); RankTiesAndNonmonotonicity();
        }
        private static AcUncertaintyCatalog Divider(out CircuitGraph graph,bool boundary=false)
        {
            var input=new NetId("in"); var output=new NetId("out"); var ground=new NetId("g");
            graph=new CircuitGraph(); graph.AddNet(input,false); graph.AddNet(output,false); graph.AddNet(ground,true);
            var elements=new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,input,ground,null,P("V","V",1)),
                new LabElement(new ComponentInstanceId("r1"),ElementKind.Resistor,input,output,I("R",boundary?1000:900,1000,1100)),
                new LabElement(new ComponentInstanceId("r2"),ElementKind.Resistor,output,ground,I("R",boundary?1000:900,1000,1100))
            };
            return new AcUncertaintyCatalog(elements,new ValueMap(),null);
        }
        private static void DividerSlopes()
        {
            CircuitGraph graph; var catalog=Divider(out graph);
            var result=AcLocalSensitivity.Run(graph,catalog,1000,25,new NetId("out"),new NetId("g"));
            bool analytic=result.Rows.Count==2&&result.SolveAttempts==9;
            foreach(var row in result.Rows)
            {
                double sign=row.Parameter.Owner.Value=="r1"?-1:1;
                analytic&=row.MagnitudeSlope.HasValue&&Math.Abs(row.MagnitudeSlope.Value-sign*.00025)<1e-9;
                analytic&=Math.Abs(row.IntervalScaledMagnitudeSlope.Value-sign*.05)<1e-6;
                analytic&=Math.Abs(row.RelativeMagnitudeElasticity.Value-sign*.5)<1e-5;
                analytic&=Math.Abs(row.ImaginarySlope.Value)<1e-12&&row.StepDisagreement.Value<1e-4;
                analytic&=row.NormalizedCurvature.HasValue&&row.Stencil=="centered secant";
            }
            SelfTestHost.Check(analytic,"local AC sensitivity: fine/coarse actual divider solves reproduce signed analytic derivatives, interval scores and elasticities");
            string csv=AcSensitivityReport.ToCsv(result);
            string text=AcSensitivityReport.ToText(result);
            SelfTestHost.Check(csv.Contains("fine_lower")&&csv.Contains("coarse_upper")&&csv.Contains("excitation=")&&text.Contains("NOT a full-interval output change"),
                "local sensitivity report preserves all exact attempted values, drive convention and non-global interpretation");
        }
        private static void ComplexRcSlope()
        {
            var graph=new CircuitGraph(); var n=new NetId("in"); var o=new NetId("out"); var g=new NetId("g");
            graph.AddNet(n,false); graph.AddNet(o,false); graph.AddNet(g,true);
            var c=new ParameterSpec("C","F",.9e-6,1e-6,1.1e-6,new Provenance(SourceKind.UserDefined,"Analytic RC complex slope"));
            var v=new ComponentInstanceId("v");
            var elements=new[]{new LabElement(v,ElementKind.VoltageSource,n,g,null,P("V","V",0)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,n,o,P("R","ohm",1000)),
                new LabElement(new ComponentInstanceId("c"),ElementKind.Capacitor,o,g,c)};
            var catalog=new AcUncertaintyCatalog(elements,new ValueMap(),null);
            var drive=new Dictionary<ComponentInstanceId,AcExcitation>{{v,new AcExcitation(2,0)}};
            var report=AcLocalSensitivity.Run(graph,catalog,100,25,o,g,excitation:drive);
            double k=2*Math.PI*100*1000,a=k*1e-6,den=1+a*a;
            double real=-4*a*k/(den*den),imag=2*k*(a*a-1)/(den*den),magnitude=-2*a*k/Math.Pow(den,1.5);
            var row=report.Rows[0];
            SelfTestHost.Check(Math.Abs(row.RealSlope.Value/real-1)<1e-5&&Math.Abs(row.ImaginarySlope.Value/imag-1)<1e-5
                &&Math.Abs(row.MagnitudeSlope.Value/magnitude-1)<1e-5&&report.ExcitationDescription.Contains("Explicit independent"),
                "local sensitivity: complex RC and magnitude derivatives follow analytic 2 V peak transfer, not wrapped phase differences or a silently unitized source");
        }
        private static void BoundaryAndCancellation()
        {
            CircuitGraph graph; var catalog=Divider(out graph,true);
            var result=AcLocalSensitivity.Run(graph,catalog,1000,25,new NetId("out"),new NetId("g"));
            bool valid=result.SolveAttempts==5;
            foreach(var row in result.Rows)
                valid&=row.Stencil.StartsWith("forward")&&!row.NormalizedCurvature.HasValue&&row.Lower.ParameterValue==1000&&row.MagnitudeSlope.HasValue;
            SelfTestHost.Check(valid,"local sensitivity: lower-bound typical uses explicit one-sided secant and cached baseline, not out-of-range perturbation");
            bool refused=false; var cancel=new CancellationTokenSource(); cancel.Cancel();
            try { AcLocalSensitivity.Run(graph,catalog,1000,25,new NetId("out"),new NetId("g"),cancellation:cancel.Token); }
            catch(OperationCanceledException) { refused=true; } cancel.Dispose();
            SelfTestHost.Check(refused,"local sensitivity: cancelled worker publishes no partial result");
            refused=false;
            try { AcLocalSensitivity.Run(graph,catalog,1000,25,new NetId("out"),new NetId("g"),0); }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"local sensitivity: zero step refused before solving");
        }
        private static void RefusalAccounting()
        {
            var n=new NetId("n"); var g=new NetId("g"); var graph=new CircuitGraph(); graph.AddNet(n,false); graph.AddNet(g,true);
            var source=new ParameterSpec("V","V",-2,.2,.3,new Provenance(SourceKind.UserDefined,"Bias validity sensitivity fixture"));
            var elements=new[]{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,n,g,null,source),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,n,g,P("R","ohm",1000))};
            var window=new JunctionExtension(P("BV","V",0),P("IBV","A",0),P("VbrSlope","V",0),P("BVtemp","V/K",0),
                P("Iphoto","A",0),P("Vmin","V",-.1),P("Vmax","V",1),
                "Explicit local sensitivity diode voltage-validity fixture");
            var diodes=new[]{new DiodeElement(new ComponentInstanceId("d"),n,g,
                new DiodeModel(P("Is","A",1e-12),P("n","",1),null,300,extension:window))};
            var catalog=new AcUncertaintyCatalog(elements,new ValueMap(),diodes);
            var report=AcLocalSensitivity.Run(graph,catalog,1000,25,n,g,.25);
            var row=report.Rows[0];
            SelfTestHost.Check(row.Lower.Failure!=null&&!row.Lower.Response.HasValue&&!row.StepDisagreement.HasValue&&row.Qualification.Contains("refused"),
                "local sensitivity: unsupported diode reverse bias remains a recorded failed coarse point; no fabricated convergence comparison");
        }
        private static AcUncertaintyReport RankFixture(double[] x,double[] y,bool failLast=false)
        {
            CircuitGraph graph; var catalog=Divider(out graph);
            var groups=new Dictionary<string,string>(); foreach(var parameter in catalog.Parameters) groups.Add(parameter.Key,"linked");
            var design=new AcUncertaintyDesign(catalog,AcUncertaintySampling.UniformDeclaredIntervals,x.Length,0,groups);
            var rows=new List<AcUncertaintyRun>();
            for(int i=0;i<x.Length;i++)
            {
                var assignments=new Dictionary<string,double>(); foreach(var parameter in catalog.Parameters) assignments.Add(parameter.Key,x[i]);
                rows.Add(new AcUncertaintyRun
                {
                    Index=i+1,Assignments=assignments,
                    Response=failLast&&i==x.Length-1?(AcPoint?)null:new AcPoint {FrequencyHz=1000,Real=y[i],Imaginary=0},
                    Failure=failLast&&i==x.Length-1?"synthetic refusal diagnostic fixture":null
                });
            }
            return new AcUncertaintyReport {Parameters=catalog.Parameters,Design=design,Runs=rows.AsReadOnly()};
        }
        private static void RankTiesAndNonmonotonicity()
        {
            var fixture=RankFixture(new double[]{900,900,1000,1000,1100},new double[]{4,4,3,3,2});
            var ranks=AcUncertaintyRanks.Analyze(fixture);
            bool valid=ranks.Associations.Count==2;
            foreach(var row in ranks.Associations)
                valid&=Math.Abs(row.MagnitudeSpearman.Value+1)<1e-12&&!row.ImaginarySpearman.HasValue&&!row.FailureSpearman.HasValue&&row.Qualification.Contains("cannot be separated");
            SelfTestHost.Check(valid&&ranks.MagnitudeInterquartileRange.HasValue,"rank diagnostics: average ties preserve exact reversed order; constant imaginary/failure vectors remain undefined; linked inputs are qualified");
            fixture=RankFixture(new double[]{900,950,1000,1050,1100},new double[]{4,1,0,1,4});
            ranks=AcUncertaintyRanks.Analyze(fixture);
            SelfTestHost.Check(Math.Abs(ranks.Associations[0].MagnitudeSpearman.Value)<1e-12&&ranks.DistinctMagnitudes==3,
                "rank diagnostics: symmetric nonlinear dependence can have zero Spearman; not evidence of no physical influence");
            fixture=RankFixture(new double[]{900,950,1000,1050,1100},new double[]{1,2,3,4,5},true);
            ranks=AcUncertaintyRanks.Analyze(fixture);
            SelfTestHost.Check(ranks.Refused==1&&ranks.Associations[0].Used==4&&ranks.Associations[0].FailureSpearman>0&&ranks.Associations[0].Qualification.Contains("conditional"),
                "rank diagnostics: output correlations use successes, refusal correlations use all draws, and selection bias remains explicit");
            SelfTestHost.Check(AcSensitivityReport.RankCsv(ranks).Contains("rho_refusal")&&AcSensitivityReport.RankText(fixture,ranks).Contains("do not partition joint variance"),
                "rank exports never relabel marginal association as a percentage variance contribution");
        }
    }
}
