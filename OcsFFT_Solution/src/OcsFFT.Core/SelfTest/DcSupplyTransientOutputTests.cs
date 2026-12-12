using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class DcSupplyTransientOutputTests
    {
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"PSU reservoir/active-set analytic regression")); }
        private static DcPowerSupply Supply(double cap=0,double noise=0,bool ocp=false)
        {
            var supply=new DcPowerSupply(); var c=supply.Channel(1);
            c.Configure(new DcSupplySettings(DcSupplyRange.General30V,5,.1,.02,6,true,ocp,false,cap,noise,1000,71));
            c.Attach(true,new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip));
            c.Attach(false,new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip));
            return supply;
        }
        public static void Run()
        {
            ChargedOutputSurvivesTrip(); NoiseEntersActualRegulation(); FrontPanelOffRetainsCharge();
            var original=Supply(.001,.001); var off=original.Channel(1).Settings.WithEnabled(false);
            SelfTestHost.Check(!off.Enabled&&off.OutputCapacitanceFarads==.001&&off.NoiseRmsVolts==.001&&off.NoiseSeed==71,
                "PSU: OFF preserves reservoir and noise configuration rather than silently resetting them");
            var project=new LabProject(); project.DcSupply.Channel(2).Configure(off);
            string json=project.ToJson(); var loaded=LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok&&loaded.Project.DcSupply.Channel(2).Settings.OutputCapacitanceFarads==.001
                &&loaded.Project.DcSupply.Channel(2).Settings.NoiseSeed==71&&loaded.Project.ToJson()==json,
                "PSU: output energy/noise settings survive stable project round-trip",loaded.Detail);
            bool rejected=false;
            try { new DcSupplySettings(DcSupplyRange.General30V,0,.1,.02,6,true,false,false,0,.001); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"PSU: noisy setpoint cannot cross below the single-quadrant source range silently");
        }
        private static void ChargedOutputSurvivesTrip()
        {
            var supply=Supply(cap:.001,ocp:true); var graph=new CircuitGraph();
            var plus=DcSupplyNetwork.Terminal(1,true); var ground=DcSupplyNetwork.Terminal(1,false); var loadReturn=new NetId("load-return");
            graph.AddNet(plus,false); graph.AddNet(ground,true); graph.AddNet(loadReturn,false);
            var step=new ComponentInstanceId("load-step"); var load=new ComponentInstanceId("load");
            var elements=new List<LabElement>
            {
                new LabElement(step,ElementKind.VoltageSource,loadReturn,ground,null,P("V","V",5)),
                new LabElement(load,ElementKind.Resistor,plus,loadReturn,P("R","ohm",10))
            };
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>>{{step,t=>t==0?5:0}};
            var session=new TransientSession(elements,graph,drives,.001,.003,supply:supply);
            SelfTestHost.Check(session.State==SimulationRunState.Ready&&Math.Abs(session.EnergyStored-.0125)<1e-10,
                "PSU: DC initialization genuinely charges the output capacitor and records its energy",session.FailureDetail);
            session.Play(); session.Advance(1); var measured=session.SupplySnapshot();
            double expected=5/1.1;
            SelfTestHost.Check(measured.Channel(1).Trip==DcSupplyTrip.OverCurrent&&measured.Channel(1).Mode==DcSupplyMode.Tripped
                &&Math.Abs(measured.Channel(1).MeasuredVoltage-expected)<1e-8,
                "PSU: OCP disconnects regulator but reservoir discharges through the real load, not instantly to zero",session.FailureDetail);
            session.Pause(); double energy=session.EnergyStored; session.Advance(1);
            SelfTestHost.Check(session.EnergyStored==energy,"PSU: paused reservoir loses no energy to wall time");
            session.Play(); session.Advance(2); measured=session.SupplySnapshot();
            SelfTestHost.Check(session.State==SimulationRunState.Completed&&Math.Abs(measured.Channel(1).MeasuredVoltage-5/Math.Pow(1.1,3))<1e-8,
                "PSU: tripped output retains capacitor companion history across pause/resume and subsequent steps",session.FailureDetail);
            SelfTestHost.Check(session.EnergyStored>0&&session.EnergyStored<session.InitialEnergyStored,
                "PSU: post-trip reservoir energy is retained and dissipated, not erased by protection");
        }
        private static void FrontPanelOffRetainsCharge()
        {
            var supply=Supply(cap:.001); var graph=new CircuitGraph();
            var plus=DcSupplyNetwork.Terminal(1,true); var ground=DcSupplyNetwork.Terminal(1,false);
            graph.AddNet(plus,false); graph.AddNet(ground,true);
            var elements=new[]{new LabElement(new ComponentInstanceId("load"),ElementKind.Resistor,plus,ground,P("R","ohm",100))};
            var session=new TransientSession(elements,graph,null,.001,.01,supply:supply);
            double initial=session.SupplySnapshot().Channel(1).MeasuredVoltage;
            session.Play(); session.Pause(); session.QueueAllSupplyOutputsOff();
            SelfTestHost.Check(session.Time==0&&session.EnergyStored>0,"PSU: queued OFF while paused cannot secretly advance or erase reservoir state");
            session.Play(); session.Advance(1); var readback=session.SupplySnapshot().Channel(1);
            SelfTestHost.Check(session.AcceptedSteps==1&&readback.Mode==DcSupplyMode.Off&&!readback.Settings.Enabled
                &&Math.Abs(readback.MeasuredVoltage-initial/1.01)<1e-8&&session.EnergyStored>0,
                "PSU: front-panel ALL OFF is applied at an accepted step with real reservoir discharge",session.FailureDetail);
        }
        private static void NoiseEntersActualRegulation()
        {
            foreach(double resistance in new[]{100.0,10.0})
            {
                var supply=Supply(noise:.001); var graph=new CircuitGraph();
                var plus=DcSupplyNetwork.Terminal(1,true); var ground=DcSupplyNetwork.Terminal(1,false);
                graph.AddNet(plus,false); graph.AddNet(ground,true);
                var elements=new[]{new LabElement(new ComponentInstanceId("load"),ElementKind.Resistor,plus,ground,P("R","ohm",resistance))};
                var session=new TransientSession(elements,graph,null,1e-5,.001,supply:supply); session.Play(); session.Advance(100);
                var measured=session.SupplySnapshot().Channel(1);
                double expected=resistance==100?supply.Channel(1).Settings.SetpointAt(session.Time)*100/100.02:1;
                SelfTestHost.Check(session.Snapshot().Ok&&Math.Abs(measured.MeasuredVoltage-expected)<1e-8
                    &&measured.Mode==(resistance==100?DcSupplyMode.CV:DcSupplyMode.CC),
                    "PSU: time-indexed setpoint noise is resolved inside "+(resistance==100?"CV":"CC")+" complementarity, not appended after solving",session.FailureDetail);
                bool rejected=false;
                try { new TransientSession(elements,graph,null,.001,.01,supply:supply); } catch(ArgumentException) { rejected=true; }
                SelfTestHost.Check(rejected,"PSU: undersampled regulator noise is refused before a trajectory starts");
            }
        }
    }
}
