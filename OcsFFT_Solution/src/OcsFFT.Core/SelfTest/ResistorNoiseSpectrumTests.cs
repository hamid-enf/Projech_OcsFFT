using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class ResistorNoiseSpectrumTests
    {
        private const double K=1.380649e-23;
        private static ParameterSpec P(string name,string unit,double value)=>NonlinearStorageModelTests.P(name,unit,value);
        private static ResistorNoisePlan Simple(bool capacitor,out NetId node,out NetId ground)
        {
            var graph=new CircuitGraph(); node=new NetId("n"); ground=new NetId("g"); graph.AddNet(node,false); graph.AddNet(ground,true);
            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,node,ground,P("R","ohm",1000))};
            if(capacitor) elements.Add(new LabElement(new ComponentInstanceId("c"),ElementKind.Capacitor,node,ground,P("C","F",1e-6)));
            return ResistorNoisePlan.Create(graph,elements,new ValueMap(),26.85);
        }
        public static void Run()
        { WhiteBandAndReceiver(); RcFiniteBandAndRefinement(); SharedBiasAndAuditAgreement(); RefusalsAndCsv(); }
        private static void WhiteBandAndReceiver()
        {
            NetId n,g; var plan=Simple(false,out n,out g); const double lo=10,hi=10000,fc=1000;
            var white=plan.Integrate(lo,hi,129,n,g); double expected=4*K*300*1000*(hi-lo);
            SelfTestHost.Check(Math.Abs(white.OutputVariance/expected-1)<1e-12&&white.Points.Count==129
                &&white.Points[0].FrequencyHz==lo&&white.Points[128].FrequencyHz==hi,
                "noise spectrum: white resistor band variance is exactly PSD * linear-frequency bandwidth, with exact endpoints");
            var pole=plan.Integrate(lo,hi,1025,n,g,fc);
            double weighted=4*K*300*1000*fc*(Math.Atan(hi/fc)-Math.Atan(lo/fc));
            SelfTestHost.Check(Math.Abs(pole.OutputVariance/weighted-1)<1e-4&&pole.OutputVariance<white.OutputVariance,
                "noise spectrum: ideal receiver pole weights POWER by 1/[1+(f/fc)^2], matching the analytic finite-band integral");
            bool monotone=true; double previous=0; foreach(var p in pole.Points) { monotone&=p.CumulativeVariance>=previous; previous=p.CumulativeVariance; }
            SelfTestHost.Check(monotone&&Math.Abs(previous-pole.OutputVariance)<1e-30&&pole.Points[0].CumulativeVariance==0,
                "noise spectrum: cumulative output variance is monotone, starts at zero requested-band area and matches final total");
            SelfTestHost.Check(pole.Contributions.Count==1&&Math.Abs(pole.Contributions[0].OutputVariance/pole.OutputVariance-1)<1e-12,
                "noise spectrum: physical primitive integral sums to circuit variance, not RMS amplitude");
        }
        private static void RcFiniteBandAndRefinement()
        {
            NetId n,g; var plan=Simple(true,out n,out g); const double lo=.01,hi=1e6,r=1000,c=1e-6;
            double expected=4*K*300*r/(2*Math.PI*r*c)*(Math.Atan(hi*2*Math.PI*r*c)-Math.Atan(lo*2*Math.PI*r*c));
            var coarse=plan.Integrate(lo,hi,257,n,g); var fine=plan.Integrate(lo,hi,1025,n,g);
            SelfTestHost.Check(Math.Abs(fine.OutputVariance/expected-1)<1e-4&&Math.Abs(fine.OutputVariance-K*300/c)/(K*300/c)<.001,
                "noise spectrum: finite-band RC integral matches arctangent solution and approaches kT/C without inventing DC/infinite tails");
            SelfTestHost.Check(fine.QuadratureDifference<coarse.QuadratureDifference&&Math.Abs(fine.OutputVariance-expected)<Math.Abs(coarse.OutputVariance-expected),
                "noise spectrum: nested coarse/fine diagnostic decreases on refined smooth RC spectrum; it is not an asserted rigorous error bound");
            var point=plan.AtFrequency(1000,n,g); double u=2*Math.PI*1000*r*c;
            SelfTestHost.Check(point.Count==1&&Math.Abs(point[0].OutputPowerDensity/(4*K*300*r/(1+u*u))-1)<1e-12,
                "noise spectrum: reusable plan retains original single-frequency analytic PSD");
        }
        private static void SharedBiasAndAuditAgreement()
        {
            var graph=new CircuitGraph(); var input=new NetId("in"); var node=new NetId("out"); var ground=new NetId("g");
            graph.AddNet(input,false); graph.AddNet(node,false); graph.AddNet(ground,true);
            var source=new ComponentInstanceId("v"); var cap=new ComponentInstanceId("c"); var cp=P("C","F",1e-6);
            var elements=new List<LabElement>{new LabElement(source,ElementKind.VoltageSource,input,ground,null,P("V","V",.7),P("Rs","ohm",50)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,input,node,P("R","ohm",1000)),new LabElement(cap,ElementKind.Capacitor,node,ground,cp)};
            var values=new ValueMap(); values.Set(cap,new PartValue(cp,null,null,NonlinearStorageModelTests.Model(ElementKind.Capacitor,NonlinearStorageModelTests.Law(ElementKind.Capacitor))));
            var diode=new DiodeElement(new ComponentInstanceId("d"),node,ground,new DiodeModel(P("Is","A",1e-12),P("n","",1),P("Rs","ohm",10),300));
            var diodes=new[]{diode}; var plan=ResistorNoisePlan.Create(graph,elements,values,26.85,diodes);
            var rows=plan.AtFrequency(1000,node,ground); double psd=0; foreach(var row in rows) psd+=row.OutputPowerDensity;
            var audit=CircuitAcAudit.Analyze(graph,elements,values,1000,26.85,node,ground,diodes,new Dictionary<ComponentInstanceId,AcExcitation>{{source,new AcExcitation(.01,.02)}});
            SelfTestHost.Check(rows.Count==2&&audit.NoiseFailure==null&&Math.Abs(psd/(audit.OutputNoiseVoltsPerRootHz*audit.OutputNoiseVoltsPerRootHz)-1)<1e-12,
                "noise spectrum/audit: share one physical resistor-noise implementation; source Rs included, diode derivative resistor never mistaken for an independent Johnson resistor",audit.NoiseFailure);
            var band=plan.Integrate(100,10000,33,node,ground);
            double sum=0; foreach(var row in band.Contributions) sum+=row.OutputVariance;
            SelfTestHost.Check(Math.Abs(sum/band.OutputVariance-1)<1e-12&&elements[0].Source.Typ==.7&&values.Count==1,
                "noise spectrum: common diode/material bias stays fixed across noise test drives; summed independent variances and original document are preserved");
        }
        private static void RefusalsAndCsv()
        {
            NetId n,g; var plan=Simple(false,out n,out g); bool refused=false;
            try { plan.Integrate(1,10,4,n,g); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"noise spectrum: even sample count refused instead of claiming a nested coarse-grid diagnostic");
            refused=false; try { plan.Integrate(1,double.PositiveInfinity,3,n,g); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"noise spectrum: infinite stop requires an explicit model/tail, never silently integrated");
            refused=false; try { plan.Integrate(1,10,3,n,g,-1); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"noise spectrum: negative receiver bandwidth refused");
            var token=new CancellationTokenSource(); token.Cancel(); refused=false;
            try { plan.Integrate(1,10,3,n,g,cancellation:token.Token); } catch(OperationCanceledException) { refused=true; }
            token.Dispose(); SelfTestHost.Check(refused,"noise spectrum: cancelled integration publishes no partial successful spectrum");
            var spectrum=plan.Integrate(1,10,3,n,g); var culture=CultureInfo.CurrentCulture;
            string csv;
            try { CultureInfo.CurrentCulture=new CultureInfo("sv-SE"); csv=spectrum.ToCsv(); }
            finally { CultureInfo.CurrentCulture=culture; }
            SelfTestHost.Check(csv.Contains("frequency_Hz,output_PSD_V2_per_Hz")&&csv.Contains("NOT total physical noise")&&csv.Contains("band_rms_V=")&&csv.Contains("\"r\",\"4kT/R Norton\""),
                "noise spectrum export: invariant CSV contains spectrum, explicit units, integrated primitive contributions and physical/model limitations");
            var graph=new CircuitGraph(); var node=new NetId("n"); var ground=new NetId("g"); graph.AddNet(node,false); graph.AddNet(ground,true);
            var p=P("R","ohm",1000); p.ValidWithinFrequency(1,100);
            var limited=ResistorNoisePlan.Create(graph,new[]{new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,node,ground,p)},new ValueMap(),25);
            refused=false; try { limited.Integrate(1,101,3,node,ground); } catch(InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,"noise spectrum: crossing a physical resistor validity band refuses the whole spectrum, not a truncated successful tail");
        }
    }
}
