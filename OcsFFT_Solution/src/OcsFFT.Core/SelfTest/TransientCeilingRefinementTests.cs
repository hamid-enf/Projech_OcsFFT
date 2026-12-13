using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class TransientCeilingRefinementTests
    {
        private static readonly NetId G=new NetId("ceiling.g");
        private static readonly NetId A=new NetId("ceiling.a");
        private static readonly NetId B=new NetId("ceiling.b");
        private static readonly ComponentInstanceId C=new ComponentInstanceId("ceiling.cap");
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"integration ceiling state-preservation fixture")); }

        private static TransientSession Session(bool adaptive)
        {
            var graph=new CircuitGraph();
            graph.AddNet(G,true); graph.AddNet(A,false); graph.AddNet(B,false);
            var elements=new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("ceiling.source"),ElementKind.VoltageSource,A,G,null,P("V","V",1)),
                new LabElement(new ComponentInstanceId("ceiling.resistor"),ElementKind.Resistor,A,B,P("R","ohm",1000)),
                new LabElement(C,ElementKind.Capacitor,B,G,P("C","F",1e-6))
            };
            return new TransientSession(elements,graph,null,1e-5,.01,capacity:1000,adaptive:adaptive,
                initialState:TransientInitialState.UnenergizedStorage);
        }

        private static void ScheduledBoundaryPacing()
        {
            var session=Session(false);
            session.ScheduleChange(new TransientScheduledChange("ceiling.event",2.5e-6,
                new LabElement(new ComponentInstanceId("ceiling.resistor"),ElementKind.Resistor,A,B,P("R","ohm",2000))));
            SelfTestHost.Check(session.NextAttemptTimeSeconds==2.5e-6,
                "transient pacing: next physical boundary includes scheduled law time before the nominal step");
            session.Play();
            BenchWorkerSlice.AdvanceUntil(session,3e-6,.1,System.Threading.CancellationToken.None);
            SelfTestHost.Check(session.Time==2.5e-6&&session.AcceptedSteps==1,
                "transient pacing: a due event boundary is solved without waiting for the later nominal timestep");
        }

        private static void TargetDoesNotClipPhysics()
        {
            var session=Session(false); session.Play();
            int early=session.Advance(1,acceptedTimeLimit:5e-6);
            int due=session.Advance(1,acceptedTimeLimit:1e-5);
            SelfTestHost.Check(early==0&&due==1&&session.Time==1e-5&&session.Snapshot().Time.Length==2,
                "transient pacing: a wall-time target bounds work but does not create a shortened electrical step or fake sample");
        }

        internal static void Run()
        {
            foreach(bool adaptive in new[]{false,true})
            {
                var session=Session(adaptive);
                session.Play(); session.Advance(10); session.Pause();
                double time=session.Time;
                double energy=session.EnergyStored;
                long steps=session.AcceptedSteps;
                var before=session.Snapshot();
                double maximum=session.MaximumStepSeconds;
                bool changed=session.RefineMaximumStep(maximum/4);
                var paused=session.Snapshot();
                SelfTestHost.Check(changed&&session.Time==time&&session.EnergyStored==energy&&session.AcceptedSteps==steps
                    &&paused.Time.Length==before.Time.Length&&paused.ValueAt(C,time)==before.ValueAt(C,time)
                    &&session.MaximumStepSeconds==maximum/4,
                    "transient ceiling: paused refinement preserves time, energy, accepted samples and capacitor state");
                SelfTestHost.Check(!session.RefineMaximumStep(maximum*2)&&session.MaximumStepSeconds==maximum/4,
                    "transient ceiling: a larger request cannot silently loosen existing source/receiver constraints");
                session.Play(); session.Advance(20); session.Pause();
                var after=session.Snapshot();
                bool bounded=true;
                for(int i=1;i<after.Time.Length;i++) if(after.Time[i-1]>=time)
                    bounded&=after.Time[i]-after.Time[i-1]<=maximum/4*(1+1e-9);
                SelfTestHost.Check(bounded&&session.Time>time&&session.EnergyStored>energy,
                    "transient ceiling: fixed/adaptive continuation cannot regrow above the refined maximum or restart charging");
            }
            ScheduledBoundaryPacing();
            TargetDoesNotClipPhysics();
            var running=Session(false); running.Play();
            bool refused=false;
            try { running.RefineMaximumStep(1e-6); } catch(InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,"transient ceiling: mutation requires exclusive ready/paused ownership");
            running.Pause(); double retained=running.MaximumStepSeconds;
            refused=false;
            try { running.RefineMaximumStep(double.NaN); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused&&running.MaximumStepSeconds==retained,
                "transient ceiling: invalid requests do not mutate the accepted integration policy");
        }
    }
}
