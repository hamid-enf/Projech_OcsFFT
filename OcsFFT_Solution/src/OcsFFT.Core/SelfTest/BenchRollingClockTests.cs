using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class BenchRollingClockTests
    {
        private static BreadboardContactLocation Hole(int strip,int position)
        { return new BreadboardContactLocation(new NetId("bb.tl."+strip.ToString("00",System.Globalization.CultureInfo.InvariantCulture)),position,BreadboardContactKind.TerminalStrip); }
        internal static void Run()
        {
            ClockPolicyDoesNotRetuneSource();
            RollDoesNotSeekEdges();
            TwoChannelBench();
        }
        private static SignalGenerator Generator()
        {
            var generator=new SignalGenerator(); generator.Channel(1).Configure(GeneratorSettings.Default.WithEnabled(true));
            generator.Channel(1).Attach(true,Hole(2,0)); generator.Channel(1).Attach(false,Hole(1,2));
            return generator;
        }
        private static void ClockPolicyDoesNotRetuneSource()
        {
            var generator=Generator(); var original=generator.Channel(1).Settings;
            double atTime=original.SourceVolts(.000137);
            var coarse=BenchClockSelection.Resolve(1,generator,null,null);
            var fine=BenchClockSelection.Resolve(1e-8,generator,null,null);
            SelfTestHost.Check(coarse.Refined&&coarse.InternalStepSeconds<=original.MaximumStepSeconds()&&!fine.Refined&&fine.InternalStepSeconds==1e-8,
                "bench clock: source guard automatically refines coarse user maximum, never coarsens fine requests");
            SelfTestHost.Check(generator.Channel(1).Settings==original&&original.SourceVolts(.000137)==atTime
                &&coarse.Description.Contains("GEN CH1")&&coarse.RequestedStepSeconds==1,
                "bench clock: selection reports its reason without altering generator waveform, phase or frequency");
            generator.Channel(1).Configure(original.WithEnabled(false));
            SelfTestHost.Check(BenchClockSelection.Resolve(1,generator,null,null).InternalStepSeconds==1,
                "bench clock: disabled source does not impose an artificial carrier sampling clock");
            generator.Channel(1).Configure(original); generator.Channel(1).Attach(false,null);
            SelfTestHost.Check(!BenchClockSelection.Resolve(1,generator,null,null).Refined,
                "bench clock: disconnected generator is excluded from timing constraints");
            var scope=new BenchOscilloscope(); scope.Channel(1).Attach(true,Hole(0,0));
            scope.Channel(1).Configure(new ScopeChannelSettings(true,ScopeCoupling.DC,10,1,0,receiverBandwidthHz:1000));
            var bandwidth=BenchClockSelection.Resolve(1,null,null,scope);
            SelfTestHost.Check(bandwidth.InternalStepSeconds==1.0/20000&&bandwidth.Constraints.Count==1,
                "bench clock: live receiver bandwidth participates in internal clock selection");
            bool rejected=false; try { BenchClockSelection.Resolve(double.NaN,null,null,null); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"bench clock: invalid requested timestep cannot be silently repaired");
        }
        private static void RollDoesNotSeekEdges()
        {
            var scope=new BenchOscilloscope();
            SelfTestHost.Check(scope.Settings.Mode==ScopeTriggerMode.Roll,"bench scope: a new instrument defaults to rolling acquisition");
            scope.Channel(1).Attach(true,Hole(0,0)); scope.Channel(1).Attach(false,Hole(1,0));
            var run=new TransientResult {Ok=true,StepSeconds=.001,Time=new double[31]}; var values=new double[31];
            for(int i=0;i<values.Length;i++) { run.Time[i]=10+i*.001; values[i]=Math.Sin(2*Math.PI*i/10); }
            run.VoltageByComponent.Add(BenchScopeNetwork.ReadOwner(1),values);
            var frame=BenchScopeAcquisition.FromTransient(scope,run);
            SelfTestHost.Check(frame.Ok&&!frame.Triggered&&frame.Status.Contains("ROLL")&&Math.Abs(frame.Time[frame.Time.Length-1])<1e-12,
                "bench scope: Roll anchors newest sample at zero despite many qualifying source edges",frame.Status);
            scope.Accept(frame);
            SelfTestHost.Check(!scope.Hold,"bench scope: Roll never latches Single hold on an edge");
            var project=new LabProject(); string json=project.ToJson(); var restored=LabProject.FromJson(json);
            SelfTestHost.Check(restored.Ok&&restored.Project.Scope.Settings.Mode==ScopeTriggerMode.Roll,
                "bench scope: rolling mode persists without renumbering Auto, Normal or Single",restored.Detail);
        }
        private static void TwoChannelBench()
        {
            var graph=new CircuitGraph(); var workspace=new BreadboardWorkspace(); var seats=new BreadboardSeatMap();
            var supply=new DcPowerSupply(); supply.Channel(1).Configure(new DcSupplySettings(DcSupplyRange.General30V,5,.1,.02,6,true,false,false));
            supply.Channel(1).Attach(true,Hole(0,0)); supply.Channel(1).Attach(false,Hole(1,0));
            var generator=Generator(); var scope=new BenchOscilloscope();
            scope.Channel(1).Attach(true,Hole(0,1)); scope.Channel(1).Attach(false,Hole(1,1));
            scope.Channel(2).Attach(true,Hole(2,1)); scope.Channel(2).Attach(false,Hole(1,3));
            BreadboardPhysicalNetworkReport networkReport;
            var elements=BreadboardPhysicalNetworkBuilder.Build(graph,seats,workspace,out networkReport,supply,generator,scope);
            string referenceDescription;
            var prepared=BenchReference.Prepare(graph,supply,generator,out referenceDescription);
            GeneratorNetwork.AddElements(prepared,elements,generator); BenchScopeNetwork.AddElements(prepared,elements,scope);
            var clock=BenchClockSelection.Resolve(1,generator,supply,scope);
            var plan=BenchTransientPlan.Create(prepared,elements,null,generator,supply,scope,clock.InternalStepSeconds,.002,4096);
            var session=plan.StartSession(true); session.Play(); session.Advance(400);
            var frame=BenchScopeAcquisition.FromTransient(scope,session.Snapshot(),true,true);
            SelfTestHost.Check(session.State==SimulationRunState.Running&&frame.Ok&&frame.Traces.Count==2&&!frame.Triggered,
                "bench mixed inputs: DC CH1 and sine CH2 run together in Roll after automatic one-second maximum-step refinement",frame.Status+" "+session.FailureDetail);
            if(!frame.Ok||frame.Traces.Count!=2) return;
            ScopeTrace dc=null,sine=null;
            foreach(var trace in frame.Traces) { if(trace.Channel==1) dc=trace; if(trace.Channel==2) sine=trace; }
            SelfTestHost.Check(dc!=null&&Math.Abs(dc.Mean-5)<.001&&Math.Abs(dc.Rms-5)<.001&&dc.Maximum-dc.Minimum<.001,
                "bench mixed inputs: DC channel retains 5 V mean/RMS while the generator runs");
            SelfTestHost.Check(sine!=null&&Math.Abs(sine.Maximum-sine.Minimum-2)<.02&&Math.Abs(sine.Mean)<.01&&Math.Abs(sine.Rms-1/Math.Sqrt(2))<.02,
                "bench mixed inputs: generator channel reports approximately 2 Vpp, zero mean and 0.707 V RMS");
            SelfTestHost.Check(graph.Ground==null&&scope.Settings.Mode==ScopeTriggerMode.Roll&&generator.Channel(1).Settings.FrequencyHz==1000,
                "bench mixed inputs: no saved graph ground mutation or source retuning occurs");
        }
    }
}
