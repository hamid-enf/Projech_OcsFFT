using System;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    // Authored for owner's combined execution; not run by the agent.
    internal static class BenchObservationTests
    {
        private static readonly ComponentInstanceId R=new ComponentInstanceId("r");
        private static readonly NetId A=new NetId("a"),B=new NetId("b");
        private static BenchElectricalVisualFrame Frame(double time,double volts,double amps,bool determined=true,bool ok=true)
        {
            var graph=new CircuitGraph();
            graph.AddNet(A,false);
            graph.AddNet(B,true);
            graph.AddComponent(R,new ComponentDefinitionId("resistor.metal-film"),"R");
            graph.SetPins(R,new[] {new PinDefinition("1",PinElectricalType.Passive,1),new PinDefinition("2",PinElectricalType.Passive,2)});
            graph.Connect(PinId.Of(R,"1"),A);
            graph.Connect(PinId.Of(R,"2"),B);
            var states=new[] {new TransientBranchState(R,A,B,time,volts,amps,0,false,currentDetermined:determined,kind:ElementKind.Resistor)};
            var run=new TransientResult {Ok=ok,Time=new[] {time},BranchStates=states,InstantaneousBalance=new TransientInstantaneousBalance(states)};
            return BenchElectricalVisualFrame.Create(run,graph,new BreadboardWorkspace(),new ValueMap(),null,null,null,null,1,5,.02);
        }
        private static void Add(BenchElectricalVisualHistory history,double time,double volts=1,double amps=.001,bool determined=true,bool ok=true)
        {
            string refusal;
            SelfTestHost.Check(history.Observe(Frame(time,volts,amps,determined,ok),out refusal),"observation fixture retains original endpoint: "+refusal);
        }
        private static BenchElectricalTargetHistory Target(BenchElectricalVisualHistory history)
        {
            return history.Target(BenchVisualTargetKind.Component,"r");
        }
        private static BenchObservationRule Rule(BenchElectricalTargetHistory history,BenchObservedQuantity quantity=BenchObservedQuantity.Voltage,
            double lower=0,double upper=2,double start=0,double end=1,double gap=1,string orientation=null)
        {
            return new BenchObservationRule("Synthetic observed limits","Synthetic fixture only, no hardware/manufacturer claim",history.Kind,history.Id,
                orientation??history.Samples[0].Item.Orientation,quantity,start,end,lower,upper,2,gap);
        }
        public static void Run()
        {
            var history=new BenchElectricalVisualHistory();
            Add(history,0,0);
            Add(history,1,2);
            var target=Target(history);
            var rule=Rule(target);
            var result=new BenchObservationEvaluation(rule,target,"fixture-trajectory");
            SelfTestHost.Check(result.Outcome==BenchObservationOutcome.RetainedPointsWithinLimits&&result.WithinPoints==2,"inclusive limits compare signed original endpoints, without continuous-signal pass");
            SelfTestHost.Check(result.MinimumPoint.Publication==1&&result.MaximumPoint.Publication==2,"retained extrema preserve explicit original publication identities");
            var roundtrip=BenchObservationRule.Parse(rule.Json);
            SelfTestHost.Check(roundtrip.Sha256==rule.Sha256&&roundtrip.Orientation==rule.Orientation,"strict normalized observation rule roundtrip retains sign orientation and digest");
            var violation=new BenchObservationEvaluation(Rule(target,upper:1),target,"fixture-trajectory");
            SelfTestHost.Check(violation.Outcome==BenchObservationOutcome.ObservedViolation&&violation.FirstViolation.Publication==2,"original out-of-limit endpoint is identified without interpolated crossing time");
            var noEndpoint=new BenchObservationEvaluation(Rule(target,start:.1),target,"fixture-trajectory");
            SelfTestHost.Check(noEndpoint.Outcome==BenchObservationOutcome.Inconclusive&&!noEndpoint.StartObservedExactly,"nearest retained point cannot synthesize the requested start");
            var gap=new BenchObservationEvaluation(Rule(target,gap:.5),target,"fixture-trajectory");
            SelfTestHost.Check(gap.Outcome==BenchObservationOutcome.Inconclusive&&gap.ExcessivePublicationGaps==1,"explicit publication separation policy detects sparse original evidence");
            var orientation=new BenchObservationEvaluation(Rule(target,orientation:"not the original orientation"),target,"fixture-trajectory");
            SelfTestHost.Check(orientation.OrientationMismatches==2&&orientation.KnownPoints==0&&orientation.Outcome==BenchObservationOutcome.Inconclusive,"changed orientation is not automatically sign-flipped or compared");
            var absent=history.Target(BenchVisualTargetKind.Component,"absent");
            var absentRule=new BenchObservationRule("Missing","Synthetic",absent.Kind,absent.Id,"A to B",BenchObservedQuantity.Voltage,0,1,0,2,2,1);
            SelfTestHost.Check(new BenchObservationEvaluation(absentRule,absent,"fixture").AbsentPoints==2,"absent target stays absent rather than becoming zero volts");
            UnknownAndFault();
            GapsAndEviction();
            Export(result);
            Refusals(rule);
            StaticPoints();
        }
        private static void UnknownAndFault()
        {
            var history=new BenchElectricalVisualHistory();
            Add(history,0,amps:0,determined:false);
            Add(history,1,amps:0,ok:false);
            var target=Target(history);
            var result=new BenchObservationEvaluation(Rule(target,BenchObservedQuantity.Current,0,0),target,"fixture");
            SelfTestHost.Check(result.UnknownPoints==1&&result.WithinPoints==1&&result.FaultMarkedPoints==1,"unknown current differs from exact zero and fault marker remains explicit");
            SelfTestHost.Check(result.Outcome==BenchObservationOutcome.Inconclusive,"known zero at a fault endpoint cannot establish a successful observation check");
        }
        private static void GapsAndEviction()
        {
            var history=new BenchElectricalVisualHistory();
            Add(history,0);
            history.Interrupt("graphics OFF");
            Add(history,1);
            var target=Target(history);
            var result=new BenchObservationEvaluation(Rule(target),target,"fixture");
            SelfTestHost.Check(result.DisplaySegmentChanges==1&&result.Outcome==BenchObservationOutcome.Inconclusive,"OFF gap is not interpolated into continuous observed coverage");
            history.Interrupt("pending next publication");
            result=new BenchObservationEvaluation(Rule(Target(history)),Target(history),"fixture");
            SelfTestHost.Check(result.History.AwaitingPublication&&result.Outcome==BenchObservationOutcome.Inconclusive,"pending interruption is retained by pinned evaluation");
            var bounded=new BenchElectricalVisualHistory();
            for(int i=0;i<=BenchElectricalVisualHistory.Capacity;i++) Add(bounded,i);
            var retained=Target(bounded);
            var boundedRule=Rule(retained,start:1,end:BenchElectricalVisualHistory.Capacity);
            var eviction=new BenchObservationEvaluation(boundedRule,retained,"fixture");
            SelfTestHost.Check(eviction.History.EvictedPublications==1&&eviction.Outcome==BenchObservationOutcome.Inconclusive,"evicted full-run evidence cannot silently become complete observation coverage");
        }
        private static void Export(BenchObservationEvaluation result)
        {
            var files=result.Export();
            SelfTestHost.Check(files.ContainsKey("pinned-history/selected-publications.json")&&files.ContainsKey("observation-rule.json"),"observation exchange retains explicit limits and original pinned evidence");
            SelfTestHost.Check(files["observation-result.json"].Contains("\"continuousSignalPass\": false"),"export cannot upgrade retained points to continuous pass");
            var svg=XDocument.Parse(files["observation-points.svg"]);
            XNamespace ns="http://www.w3.org/2000/svg";
            int circles=0;
            foreach(var circle in svg.Descendants(ns+"circle")) circles++;
            SelfTestHost.Check(circles==2,"observation plot contains only two original comparable dots");
            var plot=new BenchObservationPlot(result);
            SelfTestHost.Check(plot.Points[0].XFraction==0&&plot.Points[1].XFraction==1,"original accepted endpoints map exactly to requested interval endpoints");
            SelfTestHost.Check(files["text-entry-digests.txt"].Contains("observation-result.json"),"evidence exchange pins UTF-8 text entry digests");
        }
        private static void StaticPoints()
        {
            var items=new System.Collections.Generic.List<BenchElectricalVisualItem>
            {
                new BenchElectricalVisualItem("r",BenchVisualTargetKind.Component,"fixture A to B",5,.005,5,.02,"Synthetic original static fixture"),
                new BenchElectricalVisualItem("unknown",BenchVisualTargetKind.Component,"fixture A to B",0,null,5,.02,"Undetermined current fixture")
            };
            var frame=BenchElectricalVisualFrame.StaticOperatingPoint(items,1,1,5,.02);
            var selected=BenchElectricalVisualSelection.Find(frame,BenchVisualTargetKind.Component,"r");
            var within=new BenchStaticObservation(selected,BenchObservedQuantity.Voltage,"Synthetic DC","Fixture limits only","fixture A to B",5,5);
            SelfTestHost.Check(within.Outcome==BenchStaticObservationOutcome.StaticPointWithinLimits&&within.LowerMargin==0&&within.UpperMargin==0,"static DC exact signed value satisfies inclusive equal limits without a timestamp");
            var violation=new BenchStaticObservation(selected,BenchObservedQuantity.Current,"Synthetic DC","Fixture limits only","fixture A to B",-.01,0);
            SelfTestHost.Check(violation.Outcome==BenchStaticObservationOutcome.ObservedViolation&&violation.State==BenchObservationPointState.AboveLimit,"static positive current is not compared by guessed polarity or absolute-value conversion");
            var reversed=new BenchStaticObservation(selected,BenchObservedQuantity.Current,"Synthetic DC","Fixture limits only","fixture B to A",-.01,0);
            SelfTestHost.Check(reversed.Outcome==BenchStaticObservationOutcome.Inconclusive&&!reversed.LowerMargin.HasValue,"static orientation mismatch withholds comparison margins");
            var unknown=BenchElectricalVisualSelection.Find(frame,BenchVisualTargetKind.Component,"unknown");
            var unknownCheck=new BenchStaticObservation(unknown,BenchObservedQuantity.Current,"Synthetic DC","Fixture limits only","fixture A to B",0,0);
            SelfTestHost.Check(unknownCheck.Outcome==BenchStaticObservationOutcome.Inconclusive&&!unknownCheck.Value.HasValue,"unknown static current is not a passing zero");
            var json=JsonNode.Parse(within.Json());
            SelfTestHost.Check(json["acceptedPhysicalSeconds"]==null&&json["symbolicPhase"]==null,"static check JSON has no fabricated timestamp or phase");
            SelfTestHost.Check(within.Export().ContainsKey("pinned-static-frame/electrical-graphics.json"),"static check export retains its original entire presentation frame as context");
            bool refused=false;
            try
            {
                var transient=BenchElectricalVisualSelection.Find(Frame(1,5,.005),BenchVisualTargetKind.Component,"r");
                new BenchStaticObservation(transient,BenchObservedQuantity.Voltage,"Bad mode","Fixture only",transient.Item.Orientation,0,10);
            }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"transient endpoint cannot be relabeled as a static DC observation");
        }

        private static void Refusals(BenchObservationRule rule)
        {
            var json=JsonNode.Parse(rule.Json);
            json["unit"]="mV";
            Reject(json,"unit aliases do not cause automatic SI conversion");
            json=JsonNode.Parse(rule.Json);
            json["maximumPublicationGapSeconds"]=0;
            Reject(json,"nonpositive publication separation policy refuses");
            json=JsonNode.Parse(rule.Json);
            json["minimumKnownSamples"]=1;
            Reject(json,"single endpoint cannot supply interval coverage");
            json=JsonNode.Parse(rule.Json);
            json["lowerLimit"]=3;
            Reject(json,"inverted signed limit interval refuses");
            json=JsonNode.Parse(rule.Json);
            json["extra"]=true;
            Reject(json,"unknown rule fields refuse rather than silently change policy");
        }
        private static void Reject(JsonNode node,string reason)
        {
            bool refused=false;
            try { BenchObservationRule.Parse(node.ToJsonString()); }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,reason);
        }
    }
}
