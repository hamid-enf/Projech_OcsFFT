using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class BenchPlaybackClockTests
    {
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"playback separation regression")); }
        internal static void Run()
        {
            var seconds=new BenchPlaybackClock(1,1); var microseconds=new BenchPlaybackClock(1e-6,2);
            SelfTestHost.Check(seconds.PhysicalSecondsPerWallSecond==1&&microseconds.PhysicalSecondsPerWallSecond==2,
                "playback: time display units do not multiply physical playback speed or retune the source");
            foreach(double bad in new[]{0.0,-1,double.NaN,double.PositiveInfinity})
            {
                bool refused=false; try { new BenchPlaybackClock(bad,1); } catch(ArgumentException) { refused=true; }
                SelfTestHost.Check(refused,"playback: invalid presentation interval is refused");
            }
            LiveEditKeepsAcceptedHistory();
        }
        private static void LiveEditKeepsAcceptedHistory()
        {
            var generator=new SignalGenerator(); var channel=generator.Channel(1);
            channel.Configure(GeneratorSettings.Default.WithEnabled(true));
            channel.Attach(true,new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip));
            channel.Attach(false,new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip));
            var p=GeneratorNetwork.Terminal(1,true); var n=GeneratorNetwork.Terminal(1,false);
            var graph=new CircuitGraph(); graph.AddNet(p,false); graph.AddNet(n,true);
            var capacitor=new ComponentInstanceId("live.cap");
            var elements=new List<LabElement> {
                new LabElement(new ComponentInstanceId("live.load"),ElementKind.Resistor,p,n,P("R","ohm",1000)),
                new LabElement(capacitor,ElementKind.Capacitor,p,n,P("C","F",1e-6))};
            GeneratorNetwork.AddElements(graph,elements,generator);
            var plan=BenchTransientPlan.Create(graph,elements,null,generator,null,null,1e-7,.001,1000);
            var session=plan.StartSession(true); session.Play(); session.Advance(10);
            double before=session.Time,energy=session.EnergyStored; long ticks=session.AcceptedSteps;
            var edit=generator.Clone();
            var a=edit.Channel(1).Settings;
            edit.Channel(1).Configure(new GeneratorSettings(GeneratorWaveform.Square,GeneratorMode.Continuous,
                a.LoadDisplay,a.FrequencyHz,a.AmplitudeVpp,a.OffsetVolts,a.PhaseDegrees,50,1,
                a.OutputResistance,a.SweepEndHz,a.SweepSeconds,a.ModulationHz,a.ModulationDepth,a.DeviationHz,a.BurstCycles,
                a.Enabled,a.BondNegative,a.Arbitrary,a.OutputCapacitanceFarads,a.NoiseRmsVolts,a.NoiseKnotRateHz,a.NoiseSeed));
            session.QueueGeneratorEdit(edit);
            session.Advance(1,new CancellationToken(true));
            SelfTestHost.Check(session.Time==before&&session.EnergyStored==energy&&session.AcceptedSteps==ticks,
                "live source edit: cancellation preserves accepted time, energy and pending command");
            session.Advance(1);
            SelfTestHost.Check(session.State==SimulationRunState.Running&&session.Time>before&&session.AcceptedSteps==ticks+1
                &&session.Snapshot().SourceTimeline!=null&&session.BufferedSamples==12
                &&session.GeneratorSnapshot().Channel(1).Settings.Waveform==GeneratorWaveform.Square,
                "live source edit: accepted update continues the trajectory rather than DC-restarting",session.FailureDetail);
            var off=edit.Clone(); off.Channel(1).Configure(off.Channel(1).Settings.WithEnabled(false));
            bool refused=false; try { session.QueueGeneratorEdit(off); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused&&session.State==SimulationRunState.Running,
                "live source edit: topology-changing enable edit is refused without stopping a healthy run");
            double retained=session.Time;
            BenchWorkerSlice.AdvanceUntil(session,retained,.01,CancellationToken.None);
            SelfTestHost.Check(session.Time==retained,"worker clock: rendering a current target cannot invent an integration step");
            BenchWorkerSlice.AdvanceUntil(session,retained+3*session.StepSeconds,.1,CancellationToken.None);
            SelfTestHost.Check(session.Time<=retained+3*session.StepSeconds+session.StepSeconds*1e-8&&session.Time>retained,
                "worker clock: bounded worker advances accepted physical steps without overshooting presentation target");
        }
    }
}
