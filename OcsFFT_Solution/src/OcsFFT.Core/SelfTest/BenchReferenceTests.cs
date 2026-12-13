using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class BenchReferenceTests
    {
        private static BreadboardContactLocation Hole(int strip,int position)
        { return new BreadboardContactLocation(new NetId("bb.tl."+strip.ToString("00",System.Globalization.CultureInfo.InvariantCulture)),position,BreadboardContactKind.TerminalStrip); }
        internal static void Run()
        {
            string emptyDescription;
            var empty=BenchReference.Prepare(new CircuitGraph(),new DcPowerSupply(),new SignalGenerator(),out emptyDescription);
            SelfTestHost.Check(empty.Ground==null&&empty.NetCount==0,"bench datum: disconnected instruments do not invent a ground net");
            var graph=new CircuitGraph(); var workspace=new BreadboardWorkspace(); var seats=new BreadboardSeatMap();
            var supply=new DcPowerSupply(); var channel=supply.Channel(1);
            channel.Configure(new DcSupplySettings(DcSupplyRange.General30V,5,.1,.02,6,true,false,false));
            channel.Attach(true,Hole(0,0)); channel.Attach(false,Hole(1,0));
            var scope=new BenchOscilloscope(); scope.Channel(1).Attach(true,Hole(0,1)); scope.Channel(1).Attach(false,Hole(1,1));
            BreadboardPhysicalNetworkReport report;
            var elements=BreadboardPhysicalNetworkBuilder.Build(graph,seats,workspace,out report,supply,null,scope);
            string description;
            var prepared=BenchReference.Prepare(graph,supply,null,out description);
            BenchScopeNetwork.AddElements(prepared,elements,scope);
            var op=NonlinearStorageSolver.OperatingPoint(prepared,elements,null,supply,null);
            double voltage=op.Ok?op.VoltsAt(BenchScopeNetwork.Input(scope.Channel(1)))-op.VoltsAt(BenchScopeNetwork.Common):double.NaN;
            SelfTestHost.Check(op.Ok&&Math.Abs(voltage-5)<.001&&graph.Ground==null&&prepared.Ground.Id==DcSupplyNetwork.Terminal(1,false),
                "bench datum: no-parts PSU/scope physical contacts solve about 5 V without changing user ground or adding a bond",op.FailureDetail);
            var frame=BenchScopeAcquisition.Run(prepared,elements,null,scope,null,supply);
            SelfTestHost.Check(frame.Ok&&frame.IsStatic&&Math.Abs(frame.Traces[0].Mean-5)<.001,
                "bench datum: connected scope displays real DC snapshot without an external ground component",frame.Status);
            var plan=BenchTransientPlan.Create(graph,elements,null,null,supply,null,1e-5,.0001,1024);
            var session=plan.StartSession(); session.Play(); session.Advance(10);
            SelfTestHost.Check(session.State==SimulationRunState.Completed&&session.Snapshot().Ok&&graph.Ground==null,
                "bench datum: shared Play selects return on its private graph",session.FailureDetail);
            var continuous=plan.StartSession(true); continuous.Play(); continuous.Advance(24);
            SelfTestHost.Check(continuous.IsContinuous&&continuous.State==SimulationRunState.Running&&continuous.Time>continuous.EndSeconds,
                "bench Play: continuous session advances physics beyond finite record duration",continuous.FailureDetail);
            continuous.Pause(); double paused=continuous.Time; continuous.Advance(4);
            SelfTestHost.Check(continuous.Time==paused,"bench Play: paused continuous session does not advance");
            continuous.Play(); continuous.Advance(2); continuous.Stop(); double stopped=continuous.Time; continuous.Advance(4);
            SelfTestHost.Check(stopped>paused&&continuous.Time==stopped&&continuous.State==SimulationRunState.Stopped,
                "bench Play: continuous session resumes and explicitly stops without completing at record duration");
            var secondsPlan=BenchTransientPlan.Create(graph,elements,null,null,supply,null,1,.0001,1024);
            var secondsSession=secondsPlan.StartSession(true); secondsSession.Play(); secondsSession.Advance(2);
            SelfTestHost.Check(secondsSession.State==SimulationRunState.Running&&secondsSession.Time==2&&secondsSession.AcceptedSteps==2,
                "bench Play: one-second continuous physics steps are independent of shorter record duration",secondsSession.FailureDetail);
            var secondsFrame=BenchScopeAcquisition.FromTransient(scope,secondsSession.Snapshot(),true,true);
            SelfTestHost.Check(secondsFrame.Ok&&Math.Abs(secondsFrame.Traces[0].Mean-5)<.001,
                "bench Play: actual one-second PSU trajectory reaches the live scope as 5 V DC",secondsFrame.Status);
            // A second, disconnected circuit output must not be silently tied to
            // the first. Selecting a datum changes flags only, never net count.
            var n2=DcSupplyNetwork.Terminal(2,false); graph.AddNet(n2,false);
            supply.Channel(2).Attach(true,Hole(2,0)); supply.Channel(2).Attach(false,Hole(3,0));
            prepared=BenchReference.Prepare(graph,supply,null,out description);
            SelfTestHost.Check(prepared.Nets.Count==graph.Nets.Count&&!prepared.Net(n2).IsGround&&graph.Ground==null,
                "bench datum: extra floating outputs are not merged, grounded or shunted");
            var explicitNet=new NetId("explicit.ground"); graph.AddNet(explicitNet,true);
            prepared=BenchReference.Prepare(graph,supply,null,out description);
            SelfTestHost.Check(prepared.Ground.Id==explicitNet,"bench datum: explicit circuit reference always wins");
            var generator=new SignalGenerator(); generator.Channel(1).Attach(true,Hole(4,0)); generator.Channel(1).Attach(false,Hole(5,0));
            var generatorGraph=new CircuitGraph(); generatorGraph.AddNet(GeneratorNetwork.Terminal(1,false),false);
            prepared=BenchReference.Prepare(generatorGraph,null,generator,out description);
            SelfTestHost.Check(prepared.Ground.Id==GeneratorNetwork.Terminal(1,false)&&generatorGraph.Ground==null,
                "bench datum: generator-only return can define private zero volts");
        }
    }
}
