using System;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;
namespace Enf.OcsFFT.Core
{
    internal static class NonlinearStorageTransientTests
    {
        public static void Run()
        {
            foreach(var kind in new[]{ElementKind.Capacitor,ElementKind.Inductor})
            { ImplicitResponse(kind,1); ImplicitResponse(kind,-1); }
            LinearLimitMatchesLegacy(); AtomicRefusal(); BiasedInductorStartsWithCurrent();
        }
        private static PassiveNetwork Network(ElementKind kind,NonlinearStorageModel law,out ComponentInstanceId source,out ComponentInstanceId device,double dcSource=0)
        {
            bool cap=kind==ElementKind.Capacitor;
            var graph=new CircuitGraph(); var input=new NetId("in"); var output=new NetId("out"); var ground=new NetId("gnd");
            graph.AddNet(input,false); graph.AddNet(output,false); graph.AddNet(ground,true);
            source=new ComponentInstanceId("source"); device=new ComponentInstanceId("device");
            var primary=NonlinearStorageModelTests.P("X",cap?"F":"H",cap?1e-6:.001);
            var elements=new List<LabElement> {
                new LabElement(source,ElementKind.VoltageSource,input,ground,null,NonlinearStorageModelTests.P("V","V",dcSource)),
                new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,input,output,NonlinearStorageModelTests.P("R","ohm",cap?1000:10)),
                new LabElement(device,kind,output,ground,primary)};
            var values=new ValueMap(); values.Set(device,new PartValue(primary,null,null,NonlinearStorageModelTests.Model(kind,law)));
            return PassiveNetwork.Compile(graph,elements,values,25);
        }
        private static double Bisect(Func<double,double> residual,double upper)
        {
            double a=0,b=upper;
            for(int i=0;i<100;i++) { double m=(a+b)*.5; if(residual(m)>0) b=m; else a=m; }
            return (a+b)*.5;
        }
        private static void ImplicitResponse(ElementKind kind,int polarity)
        {
            bool cap=kind==ElementKind.Capacitor;
            var law=NonlinearStorageModelTests.Law(kind,cap?1:.05,.2,cap?10:.5);
            ComponentInstanceId source,device; var network=Network(kind,law,out source,out device);
            double h=cap?1e-4:1e-5,amplitude=cap?5:1,nominal=cap?1e-6:.001,resistance=cap?1000:10;
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>>{{source,t=>t==0?0:polarity*amplitude}};
            var session=new TransientSession(network.Elements,network.Graph,drives,h,20*h,storage:network.StorageBindings);
            session.Play(); double expected=0;
            for(int tick=0;tick<20;tick++)
            {
                double old=expected;
                expected=Bisect(x=>law.Storage(nominal,x)-law.Storage(nominal,old)-h*(amplitude-resistance*(cap?0:x)-(cap?x:0))/(cap?resistance:1),cap?amplitude:amplitude/resistance);
                session.Advance(1);
            }
            var run=session.Snapshot(); NonlinearStorageReadback readback=null;
            bool has=run.NonlinearStorageByComponent.TryGetValue(device,out readback);
            SelfTestHost.Check(run.Ok&&has&&Math.Abs(readback.State-polarity*expected)<(cap?1e-6:1e-8),
                "nonlinear "+kind+": signed large-signal trajectory matches independently bisected implicit charge/flux equations",run.FailureDetail);
            SelfTestHost.Check(has&&Math.Abs(run.EnergyStored-law.Energy(nominal,readback.State))<1e-12,
                "nonlinear "+kind+": energy ledger uses integrated field energy, not half differential X times state squared");
            var paused=new TransientSession(network.Elements,network.Graph,drives,h,20*h,storage:network.StorageBindings);
            paused.Play(); paused.Advance(7); paused.Pause(); double time=paused.Time,energy=paused.EnergyStored;
            paused.Advance(1); paused.Play(); paused.Advance(13); var resumed=paused.Snapshot();
            SelfTestHost.Check(time==7*h&&energy>0&&Math.Abs(resumed.EnergyStored-run.EnergyStored)<1e-18,
                "nonlinear "+kind+": pause/resume keeps accepted storage history and exact shared-clock phase");
        }
        private static void LinearLimitMatchesLegacy()
        {
            foreach(var kind in new[]{ElementKind.Capacitor,ElementKind.Inductor})
            {
                ComponentInstanceId source,device;
                var network=Network(kind,NonlinearStorageModelTests.Law(kind,floor:1),out source,out device);
                var drives=new Dictionary<ComponentInstanceId,Func<double,double>>{{source,t=>t==0?0:1}};
                var linear=new TransientSession(network.Elements,network.Graph,drives,1e-5,.0005);
                var curved=new TransientSession(network.Elements,network.Graph,drives,1e-5,.0005,storage:network.StorageBindings);
                linear.Play(); curved.Play(); linear.Advance(50); curved.Advance(50);
                var a=linear.Snapshot(); var b=curved.Snapshot(); var av=a.Voltage(device); var bv=b.Voltage(device);
                bool same=a.Ok&&b.Ok&&av.Length==bv.Length;
                for(int i=0;same&&i<av.Length;i++) same&=Math.Abs(av[i]-bv[i])<1e-9;
                SelfTestHost.Check(same&&Math.Abs(a.EnergyStored-b.EnergyStored)<1e-12,
                    "nonlinear "+kind+": residual fraction one recovers the legacy linear backward-Euler trajectory and stored energy");
            }
        }
        private static void AtomicRefusal()
        {
            var law=NonlinearStorageModelTests.Law(ElementKind.Capacitor,.5,.2,1);
            ComponentInstanceId source,device; var network=Network(ElementKind.Capacitor,law,out source,out device);
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>>{{source,t=>t==0?0:20}};
            var session=new TransientSession(network.Elements,network.Graph,drives,.01,.02,storage:network.StorageBindings);
            session.Play(); session.Advance(1); var run=session.Snapshot();
            SelfTestHost.Check(session.State==SimulationRunState.Faulted&&session.Time==0&&session.AcceptedSteps==0&&session.BufferedSamples==1&&session.EnergyStored==0
                &&run.NonlinearStorageByComponent[device].State==0,
                "nonlinear storage: range failure commits no charge/current/energy/time or partial record",session.FailureDetail);
            bool refused=false;
            try { new TransientSession(network.Elements,network.Graph,drives,.01,.02,IntegrationMethod.Trapezoidal,storage:network.StorageBindings); }
            catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"nonlinear storage: unsupported trapezoidal companion is explicitly refused");
            var cancelled=new TransientSession(network.Elements,network.Graph,drives,.01,.02,storage:network.StorageBindings);
            cancelled.Play(); cancelled.Advance(1,new CancellationToken(true));
            SelfTestHost.Check(cancelled.Time==0&&cancelled.State==SimulationRunState.Running,"nonlinear storage: cancellation is not a convergence fault or fake clock advance");
            var biased=Network(ElementKind.Capacitor,law,out source,out device,dcSource:2);
            var invalid=new TransientSession(biased.Elements,biased.Graph,null,.01,.02,storage:biased.StorageBindings);
            SelfTestHost.Check(invalid.State==SimulationRunState.Faulted&&invalid.BufferedSamples==0&&invalid.Snapshot().NonlinearStorageByComponent.Count==0,
                "nonlinear storage: out-of-range DC initialization cannot publish an accepted material state",invalid.FailureDetail);
        }
        private static void BiasedInductorStartsWithCurrent()
        {
            var law=NonlinearStorageModelTests.Law(ElementKind.Inductor,.05,.2,.5);
            ComponentInstanceId source,device; var network=Network(ElementKind.Inductor,law,out source,out device,dcSource:1);
            var session=new TransientSession(network.Elements,network.Graph,null,1e-5,.001,storage:network.StorageBindings);
            var initial=session.Snapshot();
            SelfTestHost.Check(initial.Ok&&Math.Abs(initial.NonlinearStorageByComponent[device].State-.1)<1e-10&&initial.InitialEnergyStored>0,
                "nonlinear L: actual DC winding current initializes flux and energy instead of an invented zero current",initial.FailureDetail);
            session.Play(); session.Advance(10);
            SelfTestHost.Check(Math.Abs(session.Snapshot().NonlinearStorageByComponent[device].State-.1)<1e-9,
                "nonlinear L: constant DC bias has no fictitious start-up current ramp");
        }
    }
}
