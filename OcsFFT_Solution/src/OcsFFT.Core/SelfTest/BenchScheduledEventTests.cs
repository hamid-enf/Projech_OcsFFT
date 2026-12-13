using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class BenchScheduledEventTests
    {
        private static ParameterSpec P(string n,string u,double value)
        { return ParameterSpec.Exact(n,u,value,new Provenance(SourceKind.UserDefined,"scheduled event regression")); }
        private static readonly NetId Ground=new NetId("events.g");
        private static readonly NetId Positive=new NetId("events.p");
        private static readonly NetId Storage=new NetId("events.c");
        private static readonly ComponentInstanceId Source=new ComponentInstanceId("events.source");
        private static readonly ComponentInstanceId Capacitor=new ComponentInstanceId("events.cap");
        private static readonly ComponentInstanceId Resistance=new ComponentInstanceId("events.resistor");
        private static LabElement Voltage(double value)
        { return new LabElement(Source,ElementKind.VoltageSource,Positive,Ground,null,P("V","V",value)); }
        private static TransientSession Session(bool adaptive=false)
        {
            var graph=new CircuitGraph(); graph.AddNet(Ground,true); graph.AddNet(Positive,false); graph.AddNet(Storage,false);
            var elements=new List<LabElement> {Voltage(0),
                new LabElement(Resistance,ElementKind.Resistor,Positive,Storage,P("R","ohm",1000)),
                new LabElement(Capacitor,ElementKind.Capacitor,Storage,Ground,P("C","F",1e-6))};
            return new TransientSession(elements,graph,null,1e-5,.002,capacity:1000,adaptive:adaptive);
        }
        internal static void Run()
        {
            ExactBoundaryAndMemory(); RejectionAndOwnership(); SnapshotParameters(); NonlinearAcceptedState();
        }
        private static void ExactBoundaryAndMemory()
        {
            var session=Session(); double boundary=.001003;
            session.ScheduleChange(new TransientScheduledChange("turn-on",0,Voltage(1)));
            session.ScheduleChange(new TransientScheduledChange("turn-off",boundary,Voltage(0)));
            session.Play(); session.Advance(500);
            var run=session.Snapshot(); bool matched=run.Ok,foundBoundary=false; double expected=0;
            var values=run.Voltage(Capacitor);
            for(int i=1;i<run.Time.Length;i++)
            {
                double h=run.Time[i]-run.Time[i-1];
                double source=run.Time[i-1]<boundary?1:0;
                expected=(expected+h/.001*source)/(1+h/.001);
                matched&=Math.Abs(values[i]-expected)<1e-9;
                foundBoundary|=run.Time[i]==boundary;
            }
            SelfTestHost.Check(matched&&foundBoundary&&session.State==SimulationRunState.Completed,
                "scheduled RC: non-grid boundary is visited exactly and every accepted interval retains BE capacitor history",run.FailureDetail);
            SelfTestHost.Check(run.ScheduledEventReceipts.Length==2&&run.PendingScheduledChanges==0
                &&run.ScheduledEventReceipts[1].BoundarySeconds==boundary
                &&run.ScheduledEventReceipts[1].FirstAcceptedSampleSeconds>boundary,
                "scheduled RC: receipts distinguish left-sided event boundary from first accepted right-law sample");
            int at=Array.IndexOf(run.Time,boundary);
            SelfTestHost.Check(at>0&&values[at]>.5&&values[values.Length-1]>0&&values[values.Length-1]<values[at],
                "scheduled RC: source OFF discharges real stored charge; it never resets capacitor voltage to zero");
            bool capacitorState=false,resistorState=false; double totalEnergy=0;
            var kcl=new Dictionary<NetId,double>();
            foreach(var branch in run.BranchStates)
            {
                totalEnergy+=branch.StoredEnergyJoules;
                double a,b; kcl.TryGetValue(branch.TerminalA,out a); kcl.TryGetValue(branch.TerminalB,out b);
                kcl[branch.TerminalA]=a+branch.CurrentAtoBAmps; kcl[branch.TerminalB]=b-branch.CurrentAtoBAmps;
                if(branch.Owner==Capacitor) capacitorState=branch.IsStorage&&branch.CurrentAtoBAmps<0&&branch.AbsorbedPowerWatts<0&&branch.StoredEnergyJoules>0&&branch.PhysicalSeconds==session.Time;
                if(branch.Owner==Resistance) resistorState=branch.AbsorbedPowerWatts>0;
            }
            bool balanced=true; foreach(double residual in kcl.Values) balanced&=Math.Abs(residual)<1e-10;
            SelfTestHost.Check(capacitorState&&resistorState&&balanced&&Math.Abs(totalEnergy-run.EnergyStored)<1e-14,
                "accepted animation state: capacitor releases energy, resistor absorbs it and signed branch currents satisfy KCL");
            var cancelled=Session(); cancelled.ScheduleChange(new TransientScheduledChange("pending",0,Voltage(1)));
            cancelled.Play(); cancelled.Advance(1,new CancellationToken(true));
            SelfTestHost.Check(cancelled.Time==0&&cancelled.PendingScheduledChanges==1&&cancelled.Snapshot().ScheduledEventReceipts.Length==0,
                "scheduled RC: cancellation cannot acknowledge an unapplied source law");
        }
        private static void RejectionAndOwnership()
        {
            var session=Session(); var first=new TransientScheduledChange("duplicate",.0001,Voltage(1)); session.ScheduleChange(first);
            bool duplicate=false; try { session.ScheduleChange(first); } catch(ArgumentException) { duplicate=true; }
            bool storage=false;
            try { new TransientScheduledChange("bad-storage",.0002,new LabElement(Capacitor,ElementKind.Capacitor,Storage,Ground,P("C","F",2e-6))); }
            catch(ArgumentException) { storage=true; }
            session.Play(); bool running=false;
            try { session.ScheduleChange(new TransientScheduledChange("racy",.0003,Voltage(0))); } catch(InvalidOperationException) { running=true; }
            SelfTestHost.Check(duplicate&&storage&&running&&session.PendingScheduledChanges==1,
                "scheduled events: duplicate IDs, storage replacement and concurrent scheduling are explicitly refused");
            session.Pause();
            var changed=new LabElement(Resistance,ElementKind.Resistor,Positive,Storage,P("Ron","ohm",10));
            session.ScheduleChange(new TransientScheduledChange("finite-switch",.0002,changed,"explicit finite on resistance"));
            SelfTestHost.Check(session.PendingScheduledChanges==2,"scheduled switch: finite resistor law accepted on exclusively paused session");
            bool zero=false;
            try { new TransientScheduledChange("zero-switch",.0004,new LabElement(Resistance,ElementKind.Resistor,Positive,Storage,P("R","ohm",0))); }
            catch(ArgumentException) { zero=true; }
            SelfTestHost.Check(zero,"scheduled switch: zero/infinite topology substitutions are not hidden finite switch models");
        }
        private static void NonlinearAcceptedState()
        {
            var graph=new CircuitGraph(); graph.AddNet(Ground,true); graph.AddNet(Positive,false); graph.AddNet(Storage,false);
            var nominal=P("C","F",1e-6); var law=NonlinearStorageModelTests.Law(ElementKind.Capacitor);
            var elements=new List<LabElement> {Voltage(0),new LabElement(Resistance,ElementKind.Resistor,Positive,Storage,P("R","ohm",1000)),
                new LabElement(Capacitor,ElementKind.Capacitor,Storage,Ground,nominal)};
            var binding=new NonlinearStorageBinding(Capacitor,Capacitor,nominal,law);
            var session=new TransientSession(elements,graph,null,1e-4,.001,capacity:1000,storage:new[]{binding},adaptive:true);
            session.ScheduleChange(new TransientScheduledChange("nonlinear-on",0,Voltage(1))); session.Play(); session.Advance(1);
            var run=session.Snapshot(); bool conserved=false;
            foreach(var branch in run.BranchStates) if(branch.Owner==Capacitor)
            {
                double chargeCurrent=(law.Storage(nominal.Typ,branch.VoltageAminusB)-law.Storage(nominal.Typ,0))/session.Time;
                conserved=Math.Abs(branch.CurrentAtoBAmps-chargeCurrent)<1e-10
                    &&Math.Abs(branch.StoredEnergyJoules-law.Energy(nominal.Typ,branch.VoltageAminusB))<1e-16;
            }
            SelfTestHost.Check(run.Ok&&session.UsesErrorControl&&session.AcceptedSteps==1&&conserved,
                "adaptive nonlinear event: accepted current is integrated charge change, not differential C times a reset state",run.FailureDetail);
        }
        private static void SnapshotParameters()
        {
            var parameter=P("V","V",1); var replacement=new LabElement(Source,ElementKind.VoltageSource,Positive,Ground,null,parameter);
            var change=new TransientScheduledChange("snapshot",0,replacement);
            parameter.ValidWithin(2,3);
            var session=Session(); session.ScheduleChange(change); session.Play(); session.Advance(1);
            SelfTestHost.Check(session.State==SimulationRunState.Running&&session.Snapshot().ScheduledEventReceipts.Length==1,
                "scheduled events: later caller parameter metadata mutation cannot change captured law",session.FailureDetail);
            var adaptive=Session(true);
            adaptive.ScheduleChange(new TransientScheduledChange("adaptive-on",0,Voltage(1)));
            adaptive.Play(); adaptive.Advance(1);
            SelfTestHost.Check(adaptive.AcceptedSteps==1&&adaptive.RejectedSteps>0&&adaptive.PendingScheduledChanges==0
                &&adaptive.Snapshot().ScheduledEventReceipts.Length==1,
                "scheduled events: rejected adaptive trials do not consume the command or duplicate its acknowledgement",adaptive.FailureDetail);
        }
    }
}
