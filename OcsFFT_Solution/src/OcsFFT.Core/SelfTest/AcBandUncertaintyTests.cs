using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class AcBandUncertaintyTests
    {
        private static ParameterSpec P(string n,string u,double x)=>NonlinearStorageModelTests.P(n,u,x);
        private static ParameterSpec I(string n,string u,double min,double typ,double max)
        { return new ParameterSpec(n,u,min,typ,max,new Provenance(SourceKind.UserDefined,"Analytic band uncertainty fixture; not manufacturer statistics")); }
        public static void Run()
        {
            MaskGridAndBounds(); InclusiveMaskAndStorageBudget(); AnalyticRcCurves(); ResonanceMovement(); RefusedVariantsAndCancellation();
        }
        private static void MaskGridAndBounds()
        {
            var mask=new AcBandMask("Piecewise limits",new[]{new AcBandLimit(100,0,1),new AcBandLimit(300,.2,2),new AcBandLimit(1000,0,1)});
            var midpoint=mask.At(200); var grid=AcBandMask.Grid(100,1000,3,mask);
            bool knot=false; foreach(var f in grid) knot|=f==300;
            SelfTestHost.Check(Math.Abs(midpoint.MinimumVolts-.1)<1e-12&&Math.Abs(midpoint.MaximumVolts-1.5)<1e-12&&knot&&grid.Count==4,
                "band mask: limits interpolate in linear Hz/volts and non-grid knots are inserted rather than ignored");
            bool refused=false; try { mask.At(99); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"band mask: no frequency extrapolation outside declared coverage");
            refused=false; try { new AcBandMask("bad",new[]{new AcBandLimit(300,0,1),new AcBandLimit(100,0,1)}); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"band mask: unordered knots refused, not silently reinterpreted");
            refused=false; try { AcBandMask.Grid(100,1000,514); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"band uncertainty: grid size bound enforced before solving");
        }
        private static void InclusiveMaskAndStorageBudget()
        {
            var graph=new CircuitGraph(); var n=new NetId("n"); var g=new NetId("g"); graph.AddNet(n,false); graph.AddNet(g,true);
            var elements=new[]{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,n,g,null,P("V","V",1)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,n,g,P("R","ohm",1000))};
            var catalog=new AcUncertaintyCatalog(elements,new ValueMap(),null);
            var mask=new AcBandMask("Exact boundary",new[]{new AcBandLimit(100,1,1),new AcBandLimit(1000,1,1)});
            var report=AcBandUncertainty.Run(graph,catalog,new AcUncertaintyDesign(catalog,AcUncertaintySampling.UniformDeclaredIntervals,2,0),100,1000,3,25,n,g,mask);
            SelfTestHost.Check(report.Runs.Count==1&&report.Runs[0].Complete&&report.Runs[0].ViolatingPoints==0&&report.Runs[0].MinimumMaskMarginVolts==0,
                "band mask: inclusive exact limits accept boundary samples; absent supported intervals yield one typical curve, not invented variation");
            elements[0]=new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,n,g,null,I("V","V",.9,1,1.1));
            catalog=new AcUncertaintyCatalog(elements,new ValueMap(),null);
            bool budget=false;
            try { AcBandUncertainty.Run(graph,catalog,new AcUncertaintyDesign(catalog,AcUncertaintySampling.UniformDeclaredIntervals,256,0),100,1000,513,25,n,g); }
            catch(ArgumentException) { budget=true; }
            SelfTestHost.Check(budget,"band uncertainty: full sample/frequency storage budget rejects excessive campaigns before allocating all responses");
        }
        private static void AnalyticRcCurves()
        {
            var graph=new CircuitGraph(); var n=new NetId("in"); var o=new NetId("out"); var g=new NetId("g");
            graph.AddNet(n,false); graph.AddNet(o,false); graph.AddNet(g,true);
            var v=new ComponentInstanceId("v");
            var elements=new[]{new LabElement(v,ElementKind.VoltageSource,n,g,null,P("V","V",0)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,n,o,P("R","ohm",1000)),
                new LabElement(new ComponentInstanceId("c"),ElementKind.Capacitor,o,g,I("C","F",.5e-6,1e-6,2e-6))};
            var catalog=new AcUncertaintyCatalog(elements,new ValueMap(),null);
            var design=new AcUncertaintyDesign(catalog,AcUncertaintySampling.JointEndpoints,2,9);
            var mask=new AcBandMask("Output volts",new[]{new AcBandLimit(10,0,1),new AcBandLimit(10000,0,1)});
            var drive=new Dictionary<ComponentInstanceId,AcExcitation>{{v,new AcExcitation(2,0)}};
            var report=AcBandUncertainty.Run(graph,catalog,design,10,10000,9,25,o,g,mask,drive);
            bool analytic=report.Runs.Count==2&&report.Frequencies.Count==9;
            foreach(var run in report.Runs)
            {
                double capacitance=run.Assignments[catalog.Parameters[0].Key];
                analytic&=run.Complete&&run.ViolatingPoints>0&&run.MaskStatus=="observed violation";
                foreach(var cell in run.Cells)
                {
                    double a=2*Math.PI*cell.FrequencyHz*1000*capacitance;
                    analytic&=cell.Response.HasValue&&Math.Abs(cell.Response.Value.Real-2/(1+a*a))<1e-10
                        &&Math.Abs(cell.Response.Value.Imaginary+2*a/(1+a*a))<1e-10;
                }
            }
            foreach(var envelope in report.Envelopes)
                analytic&=envelope.Statistics.Successful==2&&envelope.Statistics.Refused==0&&envelope.MinimumSample==2&&envelope.MaximumSample==1;
            SelfTestHost.Check(analytic,"band uncertainty: one capacitance assignment is held across each entire analytic complex RC curve; explicit 2 V excitation and actual extremal sample IDs retained");
            string csv; var culture=CultureInfo.CurrentCulture;
            try { CultureInfo.CurrentCulture=new CultureInfo("sv-SE"); csv=report.ToCsv(); }
            finally { CultureInfo.CurrentCulture=culture; }
            SelfTestHost.Check(csv.Contains("signed_mask_margin_V")&&csv.Contains("baseline")&&csv.Contains("sample,frequency_Hz")
                &&report.ToText().Contains("NOT a realizable curve"),"band export: exact responses, assignments, baseline exclusion and nonsimultaneous envelope interpretation preserved");
        }
        private static void ResonanceMovement()
        {
            var graph=new CircuitGraph(); var n=new NetId("in"); var m=new NetId("mid"); var o=new NetId("out"); var g=new NetId("g");
            graph.AddNet(n,false); graph.AddNet(m,false); graph.AddNet(o,false); graph.AddNet(g,true);
            var elements=new[]{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,n,g,null,P("V","V",1)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,n,m,P("R","ohm",10)),
                new LabElement(new ComponentInstanceId("l"),ElementKind.Inductor,m,o,I("L","H",.008,.01,.012)),
                new LabElement(new ComponentInstanceId("c"),ElementKind.Capacitor,o,g,P("C","F",1e-6))};
            var catalog=new AcUncertaintyCatalog(elements,new ValueMap(),null);
            double low=1/(2*Math.PI*Math.Sqrt(.012e-6)),high=1/(2*Math.PI*Math.Sqrt(.008e-6));
            var mask=new AcBandMask("Resonance grid witnesses",new[]{new AcBandLimit(1000,0,100),new AcBandLimit(low,0,100),new AcBandLimit(high,0,100),new AcBandLimit(2200,0,100)});
            var report=AcBandUncertainty.Run(graph,catalog,new AcUncertaintyDesign(catalog,AcUncertaintySampling.JointEndpoints,2,0),1000,2200,5,25,o,g,mask);
            SelfTestHost.Check(report.Runs[0].ObservedPeak.HasValue&&report.Runs[1].ObservedPeak.HasValue
                &&report.Runs[0].ObservedPeak.Value.FrequencyHz>report.Runs[1].ObservedPeak.Value.FrequencyHz,
                "band uncertainty: different inductance corners move the sampled RLC resonance; a single fixed-frequency statistic cannot represent this");
        }
        private static void RefusedVariantsAndCancellation()
        {
            var graph=new CircuitGraph(); var n=new NetId("n"); var g=new NetId("g"); graph.AddNet(n,false); graph.AddNet(g,true);
            var elements=new[]{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,n,g,null,I("V","V",-1,.2,.3)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,n,g,P("R","ohm",1000))};
            var window=new JunctionExtension(P("BV","V",0),P("IBV","A",0),P("VbrSlope","V",0),P("BVtemp","V/K",0),
                P("Iphoto","A",0),P("Vmin","V",-.1),P("Vmax","V",1),
                "Explicit band uncertainty diode voltage-validity fixture");
            var diode=new DiodeElement(new ComponentInstanceId("d"),n,g,
                new DiodeModel(P("Is","A",1e-12),P("n","",1),null,300,extension:window));
            var catalog=new AcUncertaintyCatalog(elements,new ValueMap(),new[]{diode});
            var design=new AcUncertaintyDesign(catalog,AcUncertaintySampling.JointEndpoints,2,0);
            var mask=new AcBandMask("Limit",new[]{new AcBandLimit(100,0,2),new AcBandLimit(1000,0,2)});
            var report=AcBandUncertainty.Run(graph,catalog,design,100,1000,3,25,n,g,mask);
            bool refused=report.Runs[0].RefusedPoints==3&&report.Runs[0].MaskStatus.StartsWith("indeterminate")&&!report.Runs[0].ObservedPeak.HasValue;
            foreach(var envelope in report.Envelopes) refused&=envelope.Statistics.Successful==1&&envelope.Statistics.Refused==1;
            SelfTestHost.Check(refused&&report.Runs[0].Assignments.Count==1,"band uncertainty: failed sample bias is retained at every requested frequency, never replaced, resampled, zero-filled or passed by the mask");
            var cancel=new CancellationTokenSource(); cancel.Cancel(); bool cancelled=false;
            try { AcBandUncertainty.Run(graph,catalog,design,100,1000,3,25,n,g,cancellation:cancel.Token); } catch(OperationCanceledException) { cancelled=true; } cancel.Dispose();
            SelfTestHost.Check(cancelled,"band uncertainty: pre-cancelled campaign returns no partial report");
            bool mismatch=false;
            var other=new AcUncertaintyCatalog(elements,new ValueMap(),new[]{diode});
            try { AcBandUncertainty.Run(graph,other,design,100,1000,3,25,n,g); } catch(ArgumentException) { mismatch=true; }
            SelfTestHost.Check(mismatch,"band uncertainty: sampling design from another catalog refused before analysis");
            elements[1].Primary.ValidWithinFrequency(100,500);
            bool baseline=false;
            try { AcBandUncertainty.Run(graph,catalog,design,100,1000,3,25,n,g); } catch(ArgumentException) { baseline=true; }
            SelfTestHost.Check(baseline,"band uncertainty: typical out-of-band model validity refuses the campaign rather than publishing a partial baseline");
        }
    }
}
