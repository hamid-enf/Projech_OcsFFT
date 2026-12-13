using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class TransientScheduleAuthoringTests
    {
        private static readonly NetId G=new NetId("author.g");
        private static readonly NetId A=new NetId("author.a");
        private static readonly NetId B=new NetId("author.b");
        private static readonly ComponentInstanceId V=new ComponentInstanceId("author.source");
        private static readonly ComponentInstanceId R=new ComponentInstanceId("author.resistor");
        private static readonly ComponentInstanceId C=new ComponentInstanceId("author.capacitor");
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"finite event authoring fixture")); }

        private static TransientSession Session(bool driven=false)
        {
            var graph=new CircuitGraph(); graph.AddNet(G,true); graph.AddNet(A,false); graph.AddNet(B,false);
            var elements=new List<LabElement>
            {
                new LabElement(V,ElementKind.VoltageSource,A,G,null,P("V","V",0)),
                new LabElement(R,ElementKind.Resistor,A,B,P("R","ohm",1000)),
                new LabElement(C,ElementKind.Capacitor,B,G,P("C","F",1e-6))
            };
            var drives=driven?new Dictionary<ComponentInstanceId,Func<double,double>> {{V,t=>Math.Sin(1000*t)}}:null;
            return new TransientSession(elements,graph,drives,1e-5,.01,capacity:2000,
                initialState:TransientInitialState.UnenergizedStorage);
        }

        private static TransientScheduleTarget Target(TransientSession session,ComponentInstanceId owner)
        {
            foreach(var target in session.ScheduleTargetsSnapshot()) if(target.Owner==owner) return target;
            throw new InvalidOperationException("Missing fixture target.");
        }

        private static bool Refuses(Action action)
        {
            try { action(); return false; }
            catch(ArgumentException) { return true; }
        }

        internal static void Run()
        {
            AtomicBatchRefusal();
            AtomicCancellation();
            PulseAndRampAuthoring();
            StrictDocumentRoundTrip();
            TopologyWitness();
            DynamicBaselineProtection();
            AcceptedLawReceipts();
            ScopeEventPositioning();
        }

        private static void AtomicBatchRefusal()
        {
            var session=Session(); var target=Target(session,V);
            bool duplicate=Refuses(()=>session.ScheduleChanges(new[]{target.CreateChange("batch.same",.001,1),target.CreateChange("batch.same",.002,0)}));
            bool conflict=Refuses(()=>session.ScheduleChanges(new[]{target.CreateChange("batch.a",.001,1),target.CreateChange("batch.b",.001,0)}));
            bool late=Refuses(()=>session.ScheduleChanges(new[]{target.CreateChange("batch.ok",.001,1),target.CreateChange("batch.late",.01,0)}));
            SelfTestHost.Check(duplicate&&conflict&&late&&session.PendingScheduledChanges==0&&session.ReservedScheduledChangeIds==0,
                "schedule authoring: invalid batch never reserves a partial plan or poisons its event IDs");
            session.ScheduleChanges(new[]{target.CreateChange("batch.ok",.001,1),target.CreateChange("batch.off",.002,0)});
            SelfTestHost.Check(session.PendingScheduledChanges==2&&session.Time==0&&session.EnergyStored==0,
                "schedule authoring: one validated batch queues two laws without advancing storage or physical time");
        }

        private static void AtomicCancellation()
        {
            var session=Session(); var target=Target(session,V);
            session.ScheduleChanges(new[]{target.CreateChange("cancel.a",.001,1),target.CreateChange("cancel.b",.002,0)});
            bool missing=Refuses(()=>session.CancelScheduledChanges(new[]{"cancel.a","missing"}));
            SelfTestHost.Check(missing&&session.PendingScheduledChanges==2,
                "schedule authoring: stale cancellation IDs do not remove only the valid subset");
            int removed=session.CancelScheduledChanges(new[]{"cancel.a"});
            bool reused=Refuses(()=>session.ScheduleChange(target.CreateChange("cancel.a",.003,2)));
            SelfTestHost.Check(removed==1&&session.PendingScheduledChanges==1&&session.ReservedScheduledChangeIds==2&&reused,
                "schedule authoring: cancellation does not replay accepted laws or allow ambiguous ID reuse");
        }

        private static void PulseAndRampAuthoring()
        {
            var session=Session(); var source=Target(session,V);
            var pulses=TransientSchedulePattern.Pulses(source,"pulse",.001,1,.0002,.001,3);
            SelfTestHost.Check(pulses.Count==6&&pulses[0].TimeSeconds==.001
                &&TransientScheduleEntry.FromChange(pulses[1]).Value==0,
                "schedule pattern: finite pulse train explicitly restores the captured baseline after each active interval");
            session.ScheduleChanges(pulses);
            session.Play(); while(session.State==SimulationRunState.Running) session.Advance(512);
            SelfTestHost.Check(session.State==SimulationRunState.Completed&&session.Snapshot().ScheduledEventReceipts.Length==6,
                "schedule pattern: pulse train runs through the shared physical solver rather than a display-only waveform",session.FailureDetail);
            var rampSession=Session(); var resistor=Target(rampSession,R);
            var ramp=TransientSchedulePattern.Ramp(resistor,"ramp",.001,.003,2000,4);
            SelfTestHost.Check(ramp.Count==4&&ramp[0].TimeSeconds>.001&&ramp[3].TimeSeconds==.003
                &&TransientScheduleEntry.FromChange(ramp[3]).Value==2000,
                "schedule pattern: finite staircase ends at the authored boundary and scalar law");
            SelfTestHost.Check(Refuses(()=>TransientSchedulePattern.Pulses(resistor,"bad",0,1,1,1,1))
                &&Refuses(()=>TransientSchedulePattern.Pulses(resistor,"zero",0,0,.1,1,1)),
                "schedule pattern: no overlapping pulse or hidden ideal zero-ohm switch is authored");
        }

        private static void StrictDocumentRoundTrip()
        {
            var session=Session(); var target=Target(session,V);
            var original=TransientScheduleDocument.FromChanges(new[]{target.CreateChange("json.a",.001,1,"source step"),target.CreateChange("json.b",.002,0)});
            string json=original.ToJson();
            var parsed=TransientScheduleDocument.Parse(json);
            var bound=parsed.Bind(session.ScheduleTargetsSnapshot());
            session.ScheduleChanges(bound);
            SelfTestHost.Check(parsed.Entries.Count==2&&parsed.ToJson()==json&&session.PendingScheduledChanges==2,
                "schedule document: deterministic invariant JSON round trip binds an entire pending plan without a netlist");
            SelfTestHost.Check(Refuses(()=>TransientScheduleDocument.Parse(json.Replace("\"version\": 1","\"version\": 2")))
                &&Refuses(()=>TransientScheduleDocument.Parse(json.Replace("\"version\": 1","\"version\": 1, \"version\": 1")))
                &&Refuses(()=>TransientScheduleDocument.Parse(json.Replace("\"value\": 1","\"value\": 1e999"))),
                "schedule document: unknown version, duplicate properties and nonfinite numeric values are refused");
        }

        private static void TopologyWitness()
        {
            var session=Session(); var target=Target(session,V);
            var reversed=new TransientScheduleEntry("witness",.001,V,ElementKind.VoltageSource,G,A,1,null);
            var impedance=new TransientScheduleEntry("impedance",.001,V,ElementKind.VoltageSource,A,G,1,50);
            SelfTestHost.Check(Refuses(()=>reversed.Bind(target))&&Refuses(()=>impedance.Bind(target))&&session.PendingScheduledChanges==0,
                "schedule document: reused owner names cannot hide terminal reversal or an impedance change");
        }

        private static void DynamicBaselineProtection()
        {
            var session=Session(true); var target=Target(session,V);
            SelfTestHost.Check(!target.CanSchedule&&Refuses(()=>target.CreateChange("drive",.001,1)),
                "schedule editor: a scalar snapshot cannot pretend to restore a time-dependent source delegate");
        }

        private static void AcceptedLawReceipts()
        {
            var session=Session(); var target=Target(session,V);
            session.ScheduleChange(target.CreateChange("accepted",.001,1,"=literal authored description"));
            session.Play(); while(session.State==SimulationRunState.Running) session.Advance(512);
            var run=session.Snapshot(); var receipts=run.ScheduledEventReceipts;
            SelfTestHost.Check(receipts.Length==1&&receipts[0].AppliedLaw.Value==1&&receipts[0].AppliedLaw.TerminalA==A
                &&receipts[0].FirstAcceptedSampleSeconds>receipts[0].BoundarySeconds,
                "schedule receipts: applied scalar and ordered terminals accompany separate boundary/new-law sample timestamps");
            string csv=TransientScheduleReport.AppliedCsv(receipts);
            SelfTestHost.Check(csv.Contains("'=literal authored description")&&csv.Contains("first_accepted_new_law_absolute_s"),
                "schedule receipts: CSV uses literal authored text and explicit physical timestamp columns");
        }

        private static void ScopeEventPositioning()
        {
            var session=Session(); var target=Target(session,V);
            session.ScheduleChange(target.CreateChange("position",.001,1));
            session.Play(); while(session.State==SimulationRunState.Running) session.Advance(512);
            var receipt=session.Snapshot().ScheduledEventReceipts[0];
            var time=new[]{-.001,0.0,.001};
            var frame=new ScopeFrame("event view",time,new[]{new ScopeTrace(1,time,new[]{0.0,0.0,1.0})},
                triggerAbsoluteSeconds:.001,scheduledEvents:new[]{receipt});
            var view=new ScopeCapturedEventTimeline(frame);
            var selected=view.RequireRawStepReference("position");
            SelfTestHost.Check(selected.BoundaryRelativeSeconds==0&&selected.CanReferenceRawStep
                &&selected.BoundaryCoverage==ScopeEventCoverage.WithinRetainedRecord,
                "scope event reference: absolute law boundary maps to a retained raw trigger-relative timestamp");
            var shifted=new ScopeFrame("shifted live anchor",time,new[]{new ScopeTrace(1,time,new[]{0.0,.5,1.0})},
                triggerAbsoluteSeconds:.0015,scheduledEvents:new[]{receipt});
            var moved=new ScopeCapturedEventTimeline(shifted).RequireRawStepReference("position");
            SelfTestHost.Check(Math.Abs(moved.BoundaryRelativeSeconds.Value+.0005)<1e-15,
                "scope event reference: the same absolute event receives a new relative coordinate when a live anchor moves");
            var later=new ScopeFrame("later view",time,new[]{new ScopeTrace(1,time,new[]{1.0,1.0,1.0})},
                triggerAbsoluteSeconds:.005,scheduledEvents:new[]{receipt});
            SelfTestHost.Check(Refuses(()=>new ScopeCapturedEventTimeline(later).RequireRawStepReference("position")),
                "scope event reference: a stale selector cannot extrapolate an event outside the current raw record");
        }
    }
}
