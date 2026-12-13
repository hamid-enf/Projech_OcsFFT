using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class BenchTransientPlanTests
    {
        private static ParameterSpec P(string n,string u,double v) { return ParameterSpec.Exact(n,u,v,new Provenance(SourceKind.UserDefined,"mixed bench analytic regression")); }
        private static BreadboardContactLocation Hole(int n) { return new BreadboardContactLocation(new NetId("bb.tl."+n.ToString("00")),0,BreadboardContactKind.TerminalStrip); }
        private static SignalGenerator Generator(bool dc=false,double cap=0)
        {
            var generator=new SignalGenerator(); generator.Channel(1).Configure(new GeneratorSettings(dc?GeneratorWaveform.DC:GeneratorWaveform.Sine,
                GeneratorMode.Continuous,GeneratorLoadDisplay.HighImpedance,1000,2,dc?1:0,0,50,1,50,2000,.01,100,.5,100,2,true,false,new[]{-1.0,1.0},cap));
            generator.Channel(1).Attach(true,Hole(0)); generator.Channel(1).Attach(false,Hole(1)); return generator;
        }
        public static void Run()
        {
            MixedSourcesAndPause(); LiveGeneratorOff(); ScopeLaunchGuards(); BenchReferenceDomainTests.Run(); BenchPlaybackClockTests.Run(); BenchGigahertzArchitectureTests.Run(); BenchScheduledEventTests.Run(); BenchPartBalanceTests.Run(); BenchBasicCircuitReadinessTests.Run(); BenchScopeHistoryTests.Run(); ScopeRawSignalAnalysisTests.Run(); ScopeTriggerPrecisionTests.Run(); TransientCeilingRefinementTests.Run(); TransientScheduleAuthoringTests.Run(); TransientInstantaneousBalanceTests.Run(); ScopeHistoryBandTests.Run(); TransientStepWorkTests.Run(); GeneratorModulationPhaseTests.Run(); GeneratorFiniteBoundaryTests.Run(); ScopeExponentialFitTests.Run();
        }
        private static void MixedSourcesAndPause()
        {
            var generator=Generator(); var supply=new DcPowerSupply(); var c=supply.Channel(1);
            c.Configure(new DcSupplySettings(DcSupplyRange.General30V,5,1,.02,6,true,false,false)); c.Attach(true,Hole(2)); c.Attach(false,Hole(3));
            var graph=new CircuitGraph(); var ground=DcSupplyNetwork.Terminal(1,false); var p=DcSupplyNetwork.Terminal(1,true);
            var gp=GeneratorNetwork.Terminal(1,true); var gn=GeneratorNetwork.Terminal(1,false);
            graph.AddNet(ground,true); graph.AddNet(p,false); graph.AddNet(gp,false); graph.AddNet(gn,false);
            var load=new ComponentInstanceId("genload");
            var elements=new List<LabElement> {
                new LabElement(new ComponentInstanceId("return"),ElementKind.Resistor,gn,ground,P("R","ohm",.001)),
                new LabElement(new ComponentInstanceId("psuload"),ElementKind.Resistor,p,ground,P("R","ohm",100)),
                new LabElement(load,ElementKind.Resistor,gp,ground,P("R","ohm",50)),
                new LabElement(new ComponentInstanceId("cross"),ElementKind.Resistor,p,gp,P("R","ohm",1000))};
            GeneratorNetwork.AddElements(graph,elements,generator);
            var plan=BenchTransientPlan.Create(graph,elements,null,generator,supply,null,1e-5,.001,20001);
            DcPowerSupply final; var run=plan.Run(out final);
            double a=1/.02+1.0/100+1.0/1000,b= -1.0/1000,d=1/50.001+1.0/50+1.0/1000;
            double rhsP=5/.02,rhsG=1/50.001;
            double expected=(a*rhsG-b*rhsP)/(a*d-b*b);
            SelfTestHost.Check(run.Ok&&Math.Abs(run.ValueAt(load,.00025)-expected)<1e-9&&final.Channel(1).Mode==DcSupplyMode.CV,
                "mixed bench: generator and PSU solve the same coupled resistor network on one clock",run.FailureDetail);
            SelfTestHost.Check(!supply.Channel(1).HasReadback,"mixed bench: batch plan does not mutate document PSU readbacks");
            var session=plan.StartSession(); session.Play(); session.Advance(37); session.Pause(); double stopped=session.Time; session.Advance(10);
            SelfTestHost.Check(session.Time==stopped,"mixed bench: pause freezes both sources' physical clock");
            session.Play(); session.Advance(63); var resumed=session.Snapshot();
            var x=run.Voltage(load); var y=resumed.Voltage(load); bool same=x.Length==y.Length;
            for(int i=0;same&&i<x.Length;i++) same=x[i]==y[i];
            SelfTestHost.Check(same&&session.State==SimulationRunState.Completed,"mixed bench: bounded acquisition and paced/pause-resume trajectories use identical accepted steps");
            var wrapper=GeneratorNetwork.Run(graph,elements,null,generator,supply,.001,1e-5);
            SelfTestHost.Check(wrapper.Ok&&Math.Abs(wrapper.ValueAt(load,.00025)-expected)<1e-9,
                "mixed bench: legacy generator acquisition no longer rejects attached PSU tips",wrapper.FailureDetail);
        }
        private static void LiveGeneratorOff()
        {
            var generator=Generator(dc:true,cap:1e-6); var graph=new CircuitGraph();
            var p=GeneratorNetwork.Terminal(1,true); var n=GeneratorNetwork.Terminal(1,false); graph.AddNet(p,false); graph.AddNet(n,true);
            var load=new ComponentInstanceId("load"); var elements=new List<LabElement>{new LabElement(load,ElementKind.Resistor,p,n,P("R","ohm",1000))};
            GeneratorNetwork.AddElements(graph,elements,generator);
            var plan=BenchTransientPlan.Create(graph,elements,null,generator,null,null,1e-5,.001);
            var session=plan.StartSession(); double initial=session.Snapshot().ValueAt(load,0),energy=session.EnergyStored;
            session.Play(); session.Pause(); session.QueueAllGeneratorOutputsOff();
            SelfTestHost.Check(session.Time==0&&session.EnergyStored==energy&&session.GeneratorSnapshot().Channel(1).Settings.Enabled,
                "generator live OFF: paused command waits without destroying charge or accepted settings");
            var cancelled=new CancellationToken(true); session.Play(); session.Advance(1,cancelled);
            SelfTestHost.Check(session.AcceptedSteps==0&&session.GeneratorSnapshot().Channel(1).Settings.Enabled,
                "generator live OFF: cancelled work does not commit queued command");
            session.Advance(1); double expected=initial/(1+1e-5*(1.0/1000+1.0/1e6)/1e-6);
            SelfTestHost.Check(!session.GeneratorSnapshot().Channel(1).Settings.Enabled&&Math.Abs(session.Snapshot().ValueAt(load,session.Time)-expected)<1e-9&&session.EnergyStored>0,
                "generator live OFF: source becomes OFF leakage while genuine output capacitor history discharges through load",session.FailureDetail);
            SelfTestHost.Check(generator.Channel(1).Settings.Enabled,"generator live OFF: source document snapshot is not mutated by solver");
        }
        private static void ScopeLaunchGuards()
        {
            var graph=new CircuitGraph(); var g=new NetId("gnd"); graph.AddNet(g,true);
            var scope=new BenchOscilloscope(); scope.Channel(1).Attach(true,Hole(0));
            scope.Channel(1).Configure(new ScopeChannelSettings(true,ScopeCoupling.DC,10,1,0,receiverBandwidthHz:10000));
            bool refused=false;
            try { BenchTransientPlan.Create(graph,new List<LabElement>(),null,null,null,scope,1e-4,.01); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"shared launch: bandwidth sampling refusal happens before initializing a trajectory");
            scope.Channel(1).Configure(new ScopeChannelSettings(true,ScopeCoupling.DC,10,1,0));
            refused=false; try { BenchTransientPlan.Create(graph,new List<LabElement>(),null,null,null,scope,1e-6,.01,100); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"shared launch: scope frame must fit actual validated history budget");
        }
    }
}
