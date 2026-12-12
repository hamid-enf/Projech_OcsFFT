using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class NonlinearStorageBenchTests
    {
        public static void Run()
        {
            ActiveSetTrialsDoNotEnforceAcceptedBounds(); DiodeAndChargeAreSolvedTogether(); CommonModeInductorBias(); LongBatchAcquisition();
        }
        private static void ActiveSetTrialsDoNotEnforceAcceptedBounds()
        {
            var supply=new DcPowerSupply(); var channel=supply.Channel(1);
            channel.Configure(new DcSupplySettings(DcSupplyRange.General30V,5,.01,.02,6,true,false,false));
            channel.Attach(true,new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip));
            channel.Attach(false,new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip));
            var graph=new CircuitGraph(); var p=DcSupplyNetwork.Terminal(1,true); var n=DcSupplyNetwork.Terminal(1,false); graph.AddNet(p,false); graph.AddNet(n,true);
            var cap=new ComponentInstanceId("C"); var primary=NonlinearStorageModelTests.P("C","F",1e-6);
            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("load"),ElementKind.Resistor,p,n,NonlinearStorageModelTests.P("R","ohm",10)),new LabElement(cap,ElementKind.Capacitor,p,n,primary)};
            var values=new ValueMap(); values.Set(cap,new PartValue(primary,null,null,NonlinearStorageModelTests.Model(ElementKind.Capacitor,
                NonlinearStorageModelTests.Law(ElementKind.Capacitor,.1,.2,.2))));
            var network=PassiveNetwork.Compile(graph,elements,values,25);
            var plan=BenchTransientPlan.Create(network.Graph,network.Elements,null,null,supply,null,1e-5,.0001,storage:network.StorageBindings);
            var session=plan.StartSession();
            SelfTestHost.Check(session.State==SimulationRunState.Ready&&session.SupplySnapshot().Channel(1).Mode==DcSupplyMode.CC
                &&Math.Abs(session.Snapshot().NonlinearStorageByComponent[cap].State-.1)<1e-9,
                "nonlinear bench: rejected CV trial may exceed material bound without aborting the physically accepted in-range CC state",session.FailureDetail);
            session.Play(); session.Advance(10);
            SelfTestHost.Check(session.Snapshot().Ok&&Math.Abs(session.Snapshot().NonlinearStorageByComponent[cap].State-.1)<1e-8,
                "nonlinear bench: every PSU active-set/protection re-solve retains the same accepted charge history",session.FailureDetail);
        }
        private static void DiodeAndChargeAreSolvedTogether()
        {
            var graph=new CircuitGraph(); var input=new NetId("in"); var node=new NetId("junction"); var ground=new NetId("gnd");
            graph.AddNet(input,false); graph.AddNet(node,false); graph.AddNet(ground,true);
            var law=NonlinearStorageModelTests.Law(ElementKind.Capacitor,.1,.4,1); var c=new ComponentInstanceId("c"); var source=new ComponentInstanceId("v");
            var primary=NonlinearStorageModelTests.P("C","F",1e-6);
            var diodeModel=new DiodeModel(NonlinearStorageModelTests.P("Is","A",1e-12),NonlinearStorageModelTests.P("n","",1),null,300);
            var diodes=new[]{new DiodeElement(new ComponentInstanceId("d"),node,ground,diodeModel)};
            var elements=new List<LabElement>{new LabElement(source,ElementKind.VoltageSource,input,ground,null,NonlinearStorageModelTests.P("V","V",0)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,input,node,NonlinearStorageModelTests.P("R","ohm",1000)),new LabElement(c,ElementKind.Capacitor,node,ground,primary)};
            var values=new ValueMap(); values.Set(c,new PartValue(primary,null,null,NonlinearStorageModelTests.Model(ElementKind.Capacitor,law)));
            var network=PassiveNetwork.Compile(graph,elements,values,25); const double h=1e-4;
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>>{{source,t=>t==0?0:.25}};
            var session=new TransientSession(network.Elements,network.Graph,drives,h,.001,diodes:diodes,storage:network.StorageBindings);
            session.Play(); session.Advance(1); var run=session.Snapshot();
            double v=run.ValueAt(c,h),chargeCurrent=law.Storage(1e-6,v)/h,diodeCurrent=1e-12*(Math.Exp(v/diodeModel.ThermalVoltage)-1);
            SelfTestHost.Check(run.Ok&&Math.Abs((.25-v)/1000-chargeCurrent-diodeCurrent)<2e-9,
                "nonlinear bench: diode Newton and conserved dielectric charge satisfy the same accepted KCL, neither model is omitted",run.FailureDetail);
        }
        private static void CommonModeInductorBias()
        {
            var graph=new CircuitGraph(); var top=new NetId("top"); var bottom=new NetId("bottom"); var ground=new NetId("gnd");
            graph.AddNet(top,false); graph.AddNet(bottom,false); graph.AddNet(ground,true);
            var owner=new ComponentInstanceId("L"); var p=NonlinearStorageModelTests.P("L","H",.001);
            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("bias"),ElementKind.VoltageSource,bottom,ground,null,NonlinearStorageModelTests.P("V","V",1000)),
                new LabElement(new ComponentInstanceId("current"),ElementKind.CurrentSource,bottom,top,null,NonlinearStorageModelTests.P("I","A",.1)),new LabElement(owner,ElementKind.Inductor,top,bottom,p)};
            var binding=new NonlinearStorageBinding(owner,owner,p,NonlinearStorageModelTests.Law(ElementKind.Inductor,.05,.2,.5));
            var op=NonlinearStorageSolver.OperatingPoint(graph,elements,null,null,new[]{binding});
            SelfTestHost.Check(op.Ok&&Math.Abs(NonlinearStorageSolver.State(op.System,op.X,elements[2])-.1)<1e-12,
                "nonlinear magnetic bias: explicit DC branch recovers winding current at high common mode without subtractive finite-short cancellation",op.FailureDetail);
        }
        private static void LongBatchAcquisition()
        {
            var graph=new CircuitGraph(); var node=new NetId("node"); var ground=new NetId("gnd"); graph.AddNet(node,false); graph.AddNet(ground,true);
            var load=new ComponentInstanceId("load"); var elements=new[]{new LabElement(new ComponentInstanceId("source"),ElementKind.VoltageSource,node,ground,null,NonlinearStorageModelTests.P("V","V",1)),
                new LabElement(load,ElementKind.Resistor,node,ground,NonlinearStorageModelTests.P("R","ohm",1000))};
            const double h=1.0/1048576; double duration=4096*h;
            var plan=BenchTransientPlan.Create(graph,elements,null,null,null,null,h,duration,5000);
            DcPowerSupply final; var run=plan.Run(out final);
            SelfTestHost.Check(run.Ok&&run.Time.Length==4097&&run.Time[4096]==duration&&run.Voltage(load)[4096]==1,
                "shared batch: records longer than 1024 steps are advanced in bounded chunks, not rejected by the per-call session budget",run.FailureDetail);
        }
    }
}
