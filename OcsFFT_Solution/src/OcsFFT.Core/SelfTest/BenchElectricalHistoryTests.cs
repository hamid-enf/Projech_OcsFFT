using System;
using System.Collections.Generic;
using System.Text.Json;
using System.Xml.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    // Authored for the owner's combined run; not executed by the agent.
    internal static class BenchElectricalHistoryTests
    {
        private static readonly ComponentInstanceId R=new ComponentInstanceId("r");
        private static readonly NetId A=new NetId("a"),B=new NetId("b");
        private static BenchElectricalVisualFrame Frame(double time,double volts=1,double amps=.001,bool determined=true,double period=1,bool present=true)
        {
            var graph=new CircuitGraph();
            graph.AddNet(A,false);
            graph.AddNet(B,true);
            if(present)
            {
                graph.AddComponent(R,new ComponentDefinitionId("resistor.metal-film"),"R");
                graph.SetPins(R,new[]{new PinDefinition("1",PinElectricalType.Passive,1),new PinDefinition("2",PinElectricalType.Passive,2)});
                graph.Connect(PinId.Of(R,"1"),A);
                graph.Connect(PinId.Of(R,"2"),B);
            }
            var states=new[]{new TransientBranchState(R,A,B,time,volts,amps,0,false,currentDetermined:determined,kind:ElementKind.Resistor)};
            var run=new TransientResult {Ok=true,Time=new[]{time},BranchStates=states,InstantaneousBalance=new TransientInstantaneousBalance(states)};
            return BenchElectricalVisualFrame.Create(run,graph,new BreadboardWorkspace(),new ValueMap(),null,null,null,null,period,5,.02);
        }
        private static void Observe(BenchElectricalVisualHistory history,BenchElectricalVisualFrame frame)
        {
            string refusal;
            SelfTestHost.Check(history.Observe(frame,out refusal),"history accepts original fixture publication: "+refusal);
        }
        private static BenchElectricalTargetHistory Target(BenchElectricalVisualHistory history)
        {
            return history.Target(BenchVisualTargetKind.Component,"r");
        }
        public static void Run()
        {
            RemapsAndGaps();
            Cadence();
            BoundsAndMissing();
            DotPlotAndExport();
            OriginalCursors();
            ObservedExtrema();
        }
        private static void RemapsAndGaps()
        {
            var history=new BenchElectricalVisualHistory();
            Observe(history,Frame(0));
            Observe(history,Frame(0,period:2));
            SelfTestHost.Check(history.Records.Count==1&&history.ReplacedRemaps==1&&history.DistinctPublications==1,"same endpoint remap replaces history tail, not physical sample count");
            history.Interrupt("global OFF");
            Observe(history,Frame(0,period:2));
            SelfTestHost.Check(history.AwaitingPublication,"equal-time OFF/ON remap does not erase pending display gap");
            Observe(history,Frame(.25,period:2));
            SelfTestHost.Check(history.Records[0].Segment!=history.Records[1].Segment&&!history.AwaitingPublication,"strictly later resumed publication starts a separate segment");
            string refusal;
            SelfTestHost.Check(!history.Observe(Frame(.25,volts:2,period:2),out refusal),"same-time changed values are refused");
            SelfTestHost.Check(history.Records.Count==2&&history.AwaitingPublication,"refused trial adds no numeric row and marks interruption");
            SelfTestHost.Check(!history.Observe(Frame(.125),out refusal),"backward presentation history time is refused");
            var dc=BenchElectricalVisualFrame.StaticOperatingPoint(new List<BenchElectricalVisualItem>(),0,0,5,.02);
            SelfTestHost.Check(!history.Observe(dc,out refusal),"DC cannot acquire a fabricated history timestamp");
        }
        private static void Cadence()
        {
            var smooth=new BenchElectricalVisualHistory();
            Observe(smooth,Frame(0));
            Observe(smooth,Frame(.0625));
            var cadence=new BenchElectricalMotionCadence(Target(smooth));
            SelfTestHost.Check(cadence.Intervals[1].Relation==BenchElectricalMotionRelation.ResolvedSymbolicDisplacement,"small symbolic marker displacement resolves only display motion");
            var alias=new BenchElectricalVisualHistory();
            Observe(alias,Frame(0));
            Observe(alias,Frame(.25));
            cadence=new BenchElectricalMotionCadence(Target(alias));
            SelfTestHost.Check(cadence.AmbiguousIntervals==1&&cadence.Intervals[1].ApparentSignedPathFraction<0,"identical marker symmetry can create apparent reverse travel with positive current");
            var stationary=new BenchElectricalVisualHistory();
            Observe(stationary,Frame(0));
            Observe(stationary,Frame(1));
            SelfTestHost.Check(new BenchElectricalMotionCadence(Target(stationary)).StationaryMarkerSets==1,"same phase at distinct accepted times does not prove pause");
            Observe(stationary,Frame(1.125,amps:-.001));
            SelfTestHost.Check(new BenchElectricalMotionCadence(Target(stationary)).DirectionChanges==1,"endpoint direction change is separate from apparent travel");
            Observe(stationary,Frame(1.25,amps:-.001,period:2));
            var pairs=new BenchElectricalMotionCadence(Target(stationary)).Intervals;
            SelfTestHost.Check(pairs[pairs.Count-1].Relation==BenchElectricalMotionRelation.MappingChanged,"timebase remap is not an electrical direction or propagation event");
        }
        private static void BoundsAndMissing()
        {
            var history=new BenchElectricalVisualHistory();
            for(int i=0;i<BenchElectricalVisualHistory.Capacity+5;i++) Observe(history,Frame(i/16.0));
            SelfTestHost.Check(history.Records.Count==BenchElectricalVisualHistory.Capacity&&history.DroppedRecords==5,"publication history is bounded with explicit evictions");
            SelfTestHost.Check(history.Records[0].Sequence==6,"evicted records are not renumbered into fake initial samples");
            var gaps=new BenchElectricalVisualHistory();
            Observe(gaps,Frame(0,present:false));
            Observe(gaps,Frame(.1,determined:false));
            Observe(gaps,Frame(.2,amps:0));
            var target=Target(gaps);
            SelfTestHost.Check(target.MissingTargets==1&&target.UnknownCurrents==1&&target.Samples[2].Item.CurrentAmps==0,"absent, undetermined and zero samples remain distinct");
            var range=new BenchElectricalObservedRange(target,false);
            SelfTestHost.Check(range.KnownValues==1&&range.UnknownValues==1&&range.AbsentTargets==1&&range.ZeroValues==1,"range counts exclude absent/unknown instead of zero-filling");
        }
        private static void DotPlotAndExport()
        {
            var history=new BenchElectricalVisualHistory();
            Observe(history,Frame(2,volts:0,amps:0));
            var one=new BenchElectricalHistoryPlot(Target(history));
            SelfTestHost.Check(one.Dots[0].XFraction==.5&&one.VoltageAxisLabel.Contains("exactly zero"),"single zero-only dot is centered without invented time span or voltage range");
            Observe(history,Frame(3,volts:-2,amps:.004));
            Observe(history,Frame(6,volts:4,amps:-.002));
            var plot=new BenchElectricalHistoryPlot(Target(history));
            SelfTestHost.Check(plot.Dots[1].XFraction==.25,"dot chart uses physical timestamp spacing, not ordinal row positions");
            SelfTestHost.Check(plot.Dots[1].VoltageSignedFraction==-.5&&plot.Dots[2].CurrentSignedFraction==-.5,"V and I use independent signed linear scales");
            var svg=XDocument.Parse(plot.Svg());
            XNamespace ns="http://www.w3.org/2000/svg";
            SelfTestHost.Check(svg.Root.Name==ns+"svg"&&svg.Root.Element(ns+"rect")!=null,"SVG child geometry stays in SVG namespace");
            var files=BenchElectricalHistoryExport.Create(Target(history));
            using(var json=JsonDocument.Parse(files["selected-publications.json"]))
                SelfTestHost.Check(!json.RootElement.GetProperty("interpolation").GetBoolean()&&!json.RootElement.GetProperty("rawWaveform").GetBoolean(),"history export does not claim interpolation or raw waveform");
            SelfTestHost.Check(files["selected-publications.txt"].Contains("accepted t=2"),"numeric inspection retains original accepted timestamps");
        }
        private static void OriginalCursors()
        {
            var history=new BenchElectricalVisualHistory();
            Observe(history,Frame(1,volts:2,amps:.001));
            Observe(history,Frame(3,volts:6,amps:.003));
            var pair=new BenchElectricalPublicationCursor(Target(history),1,2);
            SelfTestHost.Check(pair.DeltaSeconds==2&&pair.DeltaVoltageVolts==4&&pair.VoltageEndpointSecantVoltsPerSecond==2,"cursor secant uses only two explicit original endpoints");
            var backwards=new BenchElectricalPublicationCursor(Target(history),2,1);
            SelfTestHost.Check(!backwards.DeltaSeconds.HasValue&&!backwards.VoltageEndpointSecantVoltsPerSecond.HasValue,"reversed cursors have no positive physical secant interval");
            history.Interrupt("OFF");
            Observe(history,Frame(4,volts:8));
            var gap=new BenchElectricalPublicationCursor(Target(history),2,3);
            SelfTestHost.Check(gap.DeltaSeconds==1&&!gap.SameSegment&&!gap.DeltaVoltageVolts.HasValue,"cursor time delta across gap does not imply a signed physical evolution");
            bool refused=false;
            try { new BenchElectricalPublicationCursor(Target(history),0,3); }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"cursor cannot name fabricated or evicted publication");
        }
        private static void ObservedExtrema()
        {
            var history=new BenchElectricalVisualHistory();
            Observe(history,Frame(0,volts:-2));
            Observe(history,Frame(1,volts:5));
            Observe(history,Frame(2,volts:5));
            var range=new BenchElectricalObservedRange(Target(history),true);
            SelfTestHost.Check(range.Minimum==-2&&range.Maximum==5&&range.ObservedSpan==7,"observed extrema are signed retained values only");
            SelfTestHost.Check(range.MaximumSample.Publication==2,"tied extremum selects earliest original publication");
            history.Interrupt("graphics OFF");
            Observe(history,Frame(3,volts:4));
            SelfTestHost.Check(new BenchElectricalObservedRange(Target(history),true).CrossesDisplaySegments,"observed range retains display-gap qualification");
        }
    }
}
