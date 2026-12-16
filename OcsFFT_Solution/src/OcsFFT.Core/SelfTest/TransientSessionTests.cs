using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class TransientSessionTests
    {
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"resumable trajectory regression","analytic RC/RL network",0)); }
        private static readonly ComponentInstanceId V=new ComponentInstanceId("v");
        private static readonly ComponentInstanceId Storage=new ComponentInstanceId("storage");
        private static TransientSession Create(bool inductive=false,int capacity=512,bool badDrive=false)
        {
            var graph=new CircuitGraph(); var ground=new NetId("gnd"); var input=new NetId("in"); var output=new NetId("out");
            graph.AddNet(ground,true); graph.AddNet(input,false); graph.AddNet(output,false);
            var elements=new List<LabElement>
            {
                new LabElement(V,ElementKind.VoltageSource,input,ground,null,P("V","V",0)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,input,output,P("R","ohm",1000)),
                new LabElement(Storage,inductive?ElementKind.Inductor:ElementKind.Capacitor,output,ground,
                    P(inductive?"L":"C",inductive?"H":"F",inductive?1:1e-6))
            };
            Func<double,double> drive=t=>badDrive&&t>=.00005?double.NaN:t==0?0:1;
            return new TransientSession(elements,graph,new Dictionary<ComponentInstanceId,Func<double,double>>{{V,drive}},.00001,.002,
                IntegrationMethod.BackwardEuler,null,capacity);
        }
        private static void OrdinaryDiodeWorkClosesLegacyEnergyDissipation()
        {
            var graph = new CircuitGraph();
            var ground = new NetId("energy.gnd");
            var input = new NetId("energy.in");
            var output = new NetId("energy.out");
            graph.AddNet(ground, true);
            graph.AddNet(input, false);
            graph.AddNet(output, false);
            var elements = new List<LabElement>
            {
                new LabElement(new ComponentInstanceId("energy.v"), ElementKind.VoltageSource,
                    input, ground, null, P("V", "V", 0.0)),
                new LabElement(new ComponentInstanceId("energy.r"), ElementKind.Resistor,
                    input, output, P("R", "ohm", 1000.0))
            };
            var diodeModel = new DiodeModel(P("Is", "A", 1e-14), P("n", "", 1.0), null, 300.0);
            var diodes = new List<DiodeElement>
            {
                new DiodeElement(new ComponentInstanceId("energy.d"), output, ground, diodeModel)
            };
            var session = new TransientSession(elements, graph,
                new Dictionary<ComponentInstanceId, Func<double, double>>
                {
                    { new ComponentInstanceId("energy.v"), t => t == 0.0 ? 0.0 : 1.0 }
                },
                1e-6, 1e-5, IntegrationMethod.Trapezoidal, diodes, 16);

            session.Play();
            session.Advance(1);
            TransientResult result = session.Snapshot();
            double diodeWork = result.WorkLedger?.KnownDiodeAbsorbedWorkJoules ?? double.NaN;
            SelfTestHost.Check(result.Ok && diodeWork > 0.0
                && result.EnergyDissipated > diodeWork
                && Math.Abs(result.EnergyDissipated
                    - ((result.WorkLedger?.KnownResistorAbsorbedWorkJoules ?? 0.0) + diodeWork)) < 1e-15,
                "runtime energy: legacy dissipation includes ordinary diode terminal work consistently with the accepted work ledger",
                result.FailureDetail + "; dissipated=" + result.EnergyDissipated.ToString("R", CultureInfo.InvariantCulture)
                + "; diodeWork=" + diodeWork.ToString("R", CultureInfo.InvariantCulture));
        }

        private static void SupplySharesTrajectory()
        {
            var graph=new CircuitGraph(); var supply=new DcPowerSupply(); var channel=supply.Channel(1);
            channel.Configure(new DcSupplySettings(DcSupplyRange.General30V,5,.1,.02,6,true,false,false));
            channel.Attach(true,new BreadboardContactLocation(new NetId("plus"),0,BreadboardContactKind.TerminalStrip));
            channel.Attach(false,new BreadboardContactLocation(new NetId("minus"),0,BreadboardContactKind.TerminalStrip));
            var plus=DcSupplyNetwork.Terminal(1,true); var ground=DcSupplyNetwork.Terminal(1,false);
            var outNet=new NetId("out"); graph.AddNet(plus,false); graph.AddNet(ground,true); graph.AddNet(outNet,false);
            var elements=new List<LabElement>
            {
                new LabElement(V,ElementKind.VoltageSource,outNet,ground,null,P("V","V",0)),
                new LabElement(new ComponentInstanceId("load"),ElementKind.Resistor,plus,outNet,P("R","ohm",100))
            };
            var session=new TransientSession(elements,graph,new Dictionary<ComponentInstanceId,Func<double,double>>{{V,t=>t==0?0:2}},
                .00001,.0001,IntegrationMethod.BackwardEuler,null,32,supply);
            var legacy=new LegacyTransientSession(elements,graph,new Dictionary<ComponentInstanceId,Func<double,double>>{{V,t=>t==0?0:2}},
                .00001,.0001,IntegrationMethod.BackwardEuler,null,32,supply);
            legacy.Play(); legacy.Advance(10);
            session.Play(); session.Advance(10); var measured=session.SupplySnapshot();
            TransientIndexOptimizationTests.Compare(session.Snapshot(),legacy.Snapshot());
            double expected=2+3*100/100.02;
            SelfTestHost.Check(session.State==SimulationRunState.Completed&&measured.Channel(1).HasReadback
                &&measured.Channel(1).Mode==DcSupplyMode.CV&&Math.Abs(measured.Channel(1).MeasuredVoltage-expected)<1e-8,
                "runtime: supply active set and independent drive solve on the same accepted timestep",session.FailureDetail);
            SelfTestHost.Check(!supply.Channel(1).HasReadback,"runtime: worker-owned supply does not mutate UI configuration");
            measured.Channel(1).Configure(new DcSupplySettings(DcSupplyRange.General30V,1,.1,.02,6,true,false,false));
            SelfTestHost.Check(session.SupplySnapshot().Channel(1).Settings.Voltage==5,
                "runtime: supply snapshots are isolated from session state");
        }
        public static void Run()
        {
            TransientIndexOptimizationTests.Run();
            SupplySharesTrajectory();
            OrdinaryDiodeWorkClosesLegacyEnergyDissipation();
            var continuous=Create(); var resumed=Create();
            SelfTestHost.Check(continuous.State==SimulationRunState.Ready&&continuous.Time==0&&continuous.BufferedSamples==1,
                "runtime: initialization solves equilibrium without advancing the clock");
            SelfTestHost.Check(continuous.Advance(5)==0&&continuous.Time==0,"runtime: Ready state never advances implicitly");
            continuous.Play(); continuous.Advance(200);
            resumed.Play(); resumed.Advance(37); double before=resumed.Time;
            resumed.Pause(); int samples=resumed.BufferedSamples;
            SelfTestHost.Check(resumed.Advance(100)==0&&resumed.Time==before&&resumed.BufferedSamples==samples,
                "runtime: pause freezes simulation time and C/L history, not just the label");
            resumed.Play(); resumed.Advance(163);
            var a=continuous.Snapshot(); var b=resumed.Snapshot(); bool identical=a.Ok&&b.Ok&&a.Time.Length==b.Time.Length;
            double[] av=a.Voltage(Storage),bv=b.Voltage(Storage);
            for(int i=0;i<Math.Min(av.Length,bv.Length);i++) identical&=av[i]==bv[i];
            SelfTestHost.Check(identical&&continuous.Time==resumed.Time&&continuous.AcceptedSteps==200,
                "runtime: chunking and pause/resume preserve the identical RC trajectory");
            SelfTestHost.Check(Math.Abs(a.ValueAt(Storage,.001)-(1-Math.Exp(-1)))<.003,
                "runtime: resumed capacitor is an integrated RC, not a fresh DC solve each tick");
            SelfTestHost.Check(continuous.State==SimulationRunState.Completed&&continuous.Advance(1)==0,
                "runtime: bounded duration reaches Completed and refuses further steps");
            av[0]=999;
            SelfTestHost.Check(continuous.Snapshot().Voltage(Storage)[0]!=999,"runtime: snapshots cannot mutate solver histories");
            var rolling=Create(capacity:8); rolling.Play(); rolling.Advance(40); var history=rolling.Snapshot();
            SelfTestHost.Check(rolling.BufferedSamples==8&&history.Time.Length==8&&history.Voltage(Storage).Length==8&&history.Time[0]>0,
                "runtime: rolling acquisition is bounded independently of elapsed simulation time");
            var cancelled=Create(); cancelled.Play(); using(var cancellation=new CancellationTokenSource())
            {
                cancellation.Cancel();
                SelfTestHost.Check(cancelled.Advance(8,cancellation.Token)==0&&cancelled.Time==0,
                    "runtime: cancelled work cannot commit a clock-only advance");
            }
            cancelled.Stop(); cancelled.Play();
            SelfTestHost.Check(cancelled.State==SimulationRunState.Stopped&&cancelled.Advance(2)==0,
                "runtime: Stop is terminal; restart requires a new explicit initial state");
            var bad=Create(badDrive:true); bad.Play(); bad.Advance(20);
            SelfTestHost.Check(bad.State==SimulationRunState.Faulted&&bad.AcceptedSteps==4&&bad.Time==4*.00001&&!bad.Snapshot().Ok,
                "runtime: invalid source sample faults at the last accepted state");
            var rl=Create(inductive:true); rl.Play(); rl.Advance(200);
            double expected=.5*Math.Pow((1-Math.Pow(1.01,-200))/1000,2);
            SelfTestHost.Check(Math.Abs(rl.EnergyStored-expected)<1e-15,
                "runtime: inductor history is persistent and its magnetic stored energy is included");
            bool rejected=false; try { continuous.Advance(1025); } catch(ArgumentOutOfRangeException) { rejected=true; }
            SelfTestHost.Check(rejected,"runtime: per-dispatch work has an explicit bounded budget");
        }
    }
}
