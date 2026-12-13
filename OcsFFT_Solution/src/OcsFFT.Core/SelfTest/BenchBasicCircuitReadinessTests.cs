using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class BenchBasicCircuitReadinessTests
    {
        private static ParameterSpec P(string n,string u,double v)
        { return ParameterSpec.Exact(n,u,v,new Provenance(SourceKind.UserDefined,"basic circuit analytic acceptance fixture; not component calibration")); }
        private static readonly NetId G=new NetId("basic.g");
        private static readonly NetId A=new NetId("basic.a");
        private static readonly NetId B=new NetId("basic.b");
        private static readonly NetId C=new NetId("basic.c");
        private static readonly ComponentInstanceId V=new ComponentInstanceId("basic.source");
        private static readonly ComponentInstanceId R=new ComponentInstanceId("basic.resistor");
        private static readonly ComponentInstanceId L=new ComponentInstanceId("basic.inductor");
        private static readonly ComponentInstanceId Cap=new ComponentInstanceId("basic.capacitor");
        private static CircuitGraph Graph()
        { var graph=new CircuitGraph(); graph.AddNet(G,true); graph.AddNet(A,false); graph.AddNet(B,false); graph.AddNet(C,false); return graph; }
        private static LabElement Source(double volts)
        { return new LabElement(V,ElementKind.VoltageSource,A,G,null,P("V","V",volts)); }
        private static void Finish(TransientSession session)
        { session.Play(); for(int batch=0;batch<1000&&session.State==SimulationRunState.Running;batch++) session.Advance(64); }
        internal static void Run()
        { RcAndPause(); Rl(); Rlc(); DiodeRectifier(); PsuStartup(); InitialConstraintForest(); HiddenScopeAcquisition(); }
        private static void RcAndPause()
        {
            var elements=new List<LabElement> {Source(1),new LabElement(R,ElementKind.Resistor,A,B,P("R","ohm",1000)),new LabElement(Cap,ElementKind.Capacitor,B,G,P("C","F",1e-6))};
            var session=new TransientSession(elements,Graph(),null,1e-5,.003,capacity:1000,initialState:TransientInitialState.UnenergizedStorage);
            SelfTestHost.Check(session.State==SimulationRunState.Ready&&session.Snapshot().ValueAt(Cap,0)==0&&session.EnergyStored==0,
                "basic RC: explicit unenergized start does not precharge the capacitor at the DC operating point",session.FailureDetail);
            session.Play(); session.Advance(37); session.Pause(); double time=session.Time,energy=session.EnergyStored;
            session.Advance(3);
            SelfTestHost.Check(session.Time==time&&session.EnergyStored==energy,"basic RC: Pause does not discharge or restart storage");
            Finish(session); var run=session.Snapshot();
            SelfTestHost.Check(run.Ok&&session.State==SimulationRunState.Completed&&Math.Abs(run.ValueAt(Cap,.003)-(1-Math.Exp(-3)))<.003,
                "basic RC: constant input step charges toward the analytic exponential after resume",run.FailureDetail);
        }
        private static void Rl()
        {
            var elements=new List<LabElement> {Source(1),new LabElement(R,ElementKind.Resistor,A,B,P("R","ohm",100)),new LabElement(L,ElementKind.Inductor,B,G,P("L","H",.01))};
            var session=new TransientSession(elements,Graph(),null,1e-6,.0003,capacity:1000,initialState:TransientInitialState.UnenergizedStorage);
            bool zero=false; foreach(var state in session.Snapshot().BranchStates) if(state.Owner==L) zero=state.CurrentAtoBAmps==0&&state.StoredEnergyJoules==0;
            Finish(session); double current=double.NaN;
            foreach(var state in session.Snapshot().BranchStates) if(state.Owner==L) current=state.CurrentAtoBAmps;
            SelfTestHost.Check(zero&&session.State==SimulationRunState.Completed&&Math.Abs(current-.01*(1-Math.Exp(-3)))<3e-5,
                "basic RL: zero initial current ramps to the analytic DC limit without losing magnetic history",session.FailureDetail);
        }
        private static void Rlc()
        {
            var elements=new List<LabElement> {Source(1),new LabElement(R,ElementKind.Resistor,A,B,P("R","ohm",10)),
                new LabElement(L,ElementKind.Inductor,B,C,P("L","H",.001)),new LabElement(Cap,ElementKind.Capacitor,C,G,P("C","F",1e-6))};
            var session=new TransientSession(elements,Graph(),null,1e-7,.0003,capacity:4000,initialState:TransientInitialState.UnenergizedStorage);
            Finish(session); var run=session.Snapshot(); double alpha=5000,omega=Math.Sqrt(1e9-alpha*alpha),largest=0,peak=0;
            var values=run.Voltage(Cap);
            for(int i=0;i<run.Time.Length;i++)
            {
                double t=run.Time[i]; double expected=1-Math.Exp(-alpha*t)*(Math.Cos(omega*t)+alpha/omega*Math.Sin(omega*t));
                largest=Math.Max(largest,Math.Abs(values[i]-expected)); peak=Math.Max(peak,values[i]);
            }
            SelfTestHost.Check(run.Ok&&session.State==SimulationRunState.Completed&&largest<.015&&peak>1.3,
                "basic RLC: underdamped overshoot and decay follow the analytic storage trajectory",run.FailureDetail);
        }
        private static void DiodeRectifier()
        {
            var diode=PartLibrary.Find(new ComponentDefinitionId("diode.switching.generic")).NewValue();
            var model=new DiodeModel(diode.Primary,diode.Source,diode.SeriesResistance,298.15);
            var elements=new List<LabElement> {Source(0),new LabElement(R,ElementKind.Resistor,B,G,P("R","ohm",1000)),new LabElement(Cap,ElementKind.Capacitor,B,G,P("C","F",1e-7))};
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>> {{V,t=>2*Math.Sin(2*Math.PI*1000*t)}};
            var junction=new DiodeElement(new ComponentInstanceId("basic.diode"),A,B,model);
            var session=new TransientSession(elements,Graph(),drives,1e-6,.002,diodes:new[]{junction},capacity:3000,initialState:TransientInitialState.UnenergizedStorage);
            Finish(session); var run=session.Snapshot(); double peak=0,minimum=0;
            foreach(double voltage in run.Voltage(Cap)) { peak=Math.Max(peak,voltage); minimum=Math.Min(minimum,voltage); }
            SelfTestHost.Check(run.Ok&&session.State==SimulationRunState.Completed&&peak>.7&&peak<2.01&&minimum>-.05,
                "basic diode RC: nonlinear half-wave rectification charges storage and blocks negative input, not a phasor shortcut",run.FailureDetail);
        }
        private static BreadboardContactLocation Hole(int strip)
        { return new BreadboardContactLocation(new NetId("bb.tl."+strip.ToString("00")),0,BreadboardContactKind.TerminalStrip); }
        private static void PsuStartup()
        {
            var supply=new DcPowerSupply(); var channel=supply.Channel(1);
            channel.Configure(new DcSupplySettings(DcSupplyRange.General30V,5,1,.02,6,true,false,false)); channel.Attach(true,Hole(0)); channel.Attach(false,Hole(1));
            var graph=Graph(); var p=DcSupplyNetwork.Terminal(1,true); var n=DcSupplyNetwork.Terminal(1,false); graph.AddNet(p,false); graph.AddNet(n,false);
            var elements=new List<LabElement> {new LabElement(new ComponentInstanceId("basic.return"),ElementKind.Resistor,n,G,P("R","ohm",.001)),
                new LabElement(R,ElementKind.Resistor,p,B,P("R","ohm",1000)),new LabElement(Cap,ElementKind.Capacitor,B,G,P("C","F",1e-6))};
            var plan=BenchTransientPlan.CreateLive(graph,elements,null,null,supply,null,5e-5,.005,4000,initialState:TransientInitialState.UnenergizedStorage);
            var session=plan.StartSession(); Finish(session); var run=session.Snapshot();
            SelfTestHost.Check(run.Ok&&session.UsesErrorControl&&session.State==SimulationRunState.Completed
                &&Math.Abs(run.ValueAt(Cap,.005)-5*(1-Math.Exp(-.005/.001000021)))<.03&&!channel.HasReadback,
                "basic PSU RC: isolated trial supplies preserve document state while accepted charge follows the coupled source",run.FailureDetail);
        }
        private static void InitialConstraintForest()
        {
            var elements=new List<LabElement> {Source(1),new LabElement(R,ElementKind.Resistor,A,B,P("R","ohm",1000)),
                new LabElement(Cap,ElementKind.Capacitor,B,G,P("C","F",1e-6)),new LabElement(new ComponentInstanceId("basic.probeC"),ElementKind.Capacitor,B,G,P("Cprobe","F",1e-10))};
            var session=new TransientSession(elements,Graph(),null,1e-6,.001,initialState:TransientInitialState.UnenergizedStorage);
            bool disclosed=false; foreach(var state in session.Snapshot().BranchStates) if(state.Owner==Cap) disclosed=!state.IsCurrentDetermined;
            SelfTestHost.Check(session.State==SimulationRunState.Ready&&session.EnergyStored==0&&disclosed,
                "initial constraints: parallel DUT/probe capacitors do not create redundant voltage sources or fabricated initial derivatives",session.FailureDetail);
        }
        private static void HiddenScopeAcquisition()
        {
            var scope=new BenchOscilloscope(); var channel=scope.Channel(1); channel.Attach(true,Hole(0)); channel.Attach(false,Hole(1));
            channel.Configure(new ScopeChannelSettings(false,ScopeCoupling.DC,1,1,0));
            var graph=new CircuitGraph(); graph.AddNet(BenchScopeNetwork.Common,true); graph.AddNet(BenchScopeNetwork.Terminal(1,true),false); graph.AddNet(BenchScopeNetwork.Terminal(1,false),false);
            var elements=new List<LabElement> {new LabElement(V,ElementKind.VoltageSource,BenchScopeNetwork.Terminal(1,true),BenchScopeNetwork.Common,null,P("V","V",1),P("Rs","ohm",50))};
            BenchScopeNetwork.AddElements(graph,elements,scope);
            var plan=BenchTransientPlan.CreateLive(graph,elements,null,null,null,scope,1e-10,1e-8,1000,initialState:TransientInitialState.UnenergizedStorage);
            var session=plan.StartSession(); Finish(session); var run=session.Snapshot();
            channel.Configure(new ScopeChannelSettings(true,ScopeCoupling.DC,1,1,0));
            var frame=BenchScopeAcquisition.FromTransient(scope,run,true,true);
            SelfTestHost.Check(run.Ok&&run.ReceiverVoltageByChannel.ContainsKey(1)&&frame.Ok&&frame.Traces.Count==1,
                "scope presentation: hidden attached input keeps receiver history and can be revealed without restarting RC state",frame.Status);
        }
    }
}
