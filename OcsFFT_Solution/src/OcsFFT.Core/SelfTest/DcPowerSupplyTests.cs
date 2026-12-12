using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class DcPowerSupplyTests
    {
        private static ParameterSpec P(string name,double value)
        { return ParameterSpec.Exact(name,"ohm",value,new Provenance(SourceKind.UserDefined,"supply regression","analytic circuit",0)); }
        private static DcPowerSupply Supply(double voltage,double limit,bool ocp=false,double ovp=6)
        {
            var s=new DcPowerSupply(); var c=s.Channel(1);
            c.Configure(new DcSupplySettings(DcSupplyRange.General30V,voltage,limit,.02,ovp,true,ocp,false));
            c.Attach(true,new BreadboardContactLocation(new NetId("bb.row.1.left"),0,BreadboardContactKind.TerminalStrip));
            c.Attach(false,new BreadboardContactLocation(new NetId("bb.row.2.left"),0,BreadboardContactKind.TerminalStrip));
            return s;
        }
        private static OperatingPointResult Load(DcPowerSupply supply,double resistance)
        {
            var g=new CircuitGraph(); var p=DcSupplyNetwork.Terminal(1,true); var n=DcSupplyNetwork.Terminal(1,false);
            g.AddNet(p,false); g.AddNet(n,true);
            var elements=new List<LabElement> {new LabElement(new ComponentInstanceId("load"),ElementKind.Resistor,p,n,P("R",resistance))};
            return DcSupplyNetwork.Solve(g,elements,new List<DiodeElement>(),supply);
        }
        public static void Run()
        {
            var s=Supply(5,.1); var op=Load(s,100); var c=s.Channel(1);
            SelfTestHost.Check(op.Ok&&c.HasReadback&&c.Mode==DcSupplyMode.CV,
                "supply: 100 ohm load chooses a converged CV active set",op.FailureDetail);
            SelfTestHost.Check(Math.Abs(c.MeasuredVoltage-5*100/100.02)<1e-7,
                "supply: CV voltage includes the configured output resistance");
            s=Supply(5,.1); op=Load(s,10); c=s.Channel(1);
            SelfTestHost.Check(op.Ok&&c.Mode==DcSupplyMode.CC&&Math.Abs(c.MeasuredVoltage-1)<1e-7&&Math.Abs(c.MeasuredCurrent-.1)<1e-8,
                "supply: current limit reduces a 10 ohm load to 1 V / 100 mA",op.FailureDetail);
            s=Supply(5,.1); op=Load(s,0); c=s.Channel(1);
            SelfTestHost.Check(op.Ok&&c.Mode==DcSupplyMode.CC&&Math.Abs(c.MeasuredVoltage)<1e-8,
                "supply: short circuit is current limited, not post-solve clipped",op.FailureDetail);
            s=Supply(5,.1,true); op=Load(s,10); c=s.Channel(1);
            SelfTestHost.Check(op.Ok&&c.Trip==DcSupplyTrip.OverCurrent&&c.Mode==DcSupplyMode.Tripped&&Math.Abs(c.MeasuredVoltage)<1e-8,
                "supply: OCP latches and the post-trip circuit is solved again",op.FailureDetail);
            op=Load(s,1000);
            SelfTestHost.Check(op.Ok&&c.Trip==DcSupplyTrip.OverCurrent&&Math.Abs(c.MeasuredCurrent)<1e-9,
                "supply: changing the load cannot clear a protection latch");
            c.ResetProtection(); op=Load(s,1000);
            SelfTestHost.Check(op.Ok&&c.Mode==DcSupplyMode.CV,"supply: explicit protection reset restores an unloaded output");
            s=Supply(5,.1,false,4); op=Load(s,100); c=s.Channel(1);
            SelfTestHost.Check(op.Ok&&c.Trip==DcSupplyTrip.OverVoltage&&Math.Abs(c.MeasuredVoltage)<1e-9,
                "supply: setpoint above OVP trips rather than silently overriding protection");
            bool rejected=false;
            try { new DcSupplySettings(DcSupplyRange.Logic6V,7,.1,.02,6,true,false,false); }
            catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"supply: invalid range settings are refused atomically");
            rejected=false;
            try { new DcSupplySettings(DcSupplyRange.General30V,double.NaN,.1,.02,6,true,false,false); }
            catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"supply: nonfinite settings are refused");
            var project=new LabProject(); project.DcSupply.Channel(3).Configure(new DcSupplySettings(DcSupplyRange.High60V,48,.5,.03,50,true,true,false));
            string json=project.ToJson(); var loaded=LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok&&loaded.Project.DcSupply.Channel(3).Settings.Voltage==48
                &&loaded.Project.DcSupply.Channel(3).Settings.Enabled&&loaded.Project.ToJson()==json,
                "supply: all four independent channel settings survive a stable schema-9 round trip",loaded.Detail);
            var clone=project.DcSupply.Clone(); clone.Channel(3).ResetProtection(); clone.Channel(3).Attach(true,null);
            SelfTestHost.Check(!ReferenceEquals(clone.Channel(3),project.DcSupply.Channel(3)),"supply: snapshots do not share mutable channel state");
            FourIndependentOutputs(); ReverseCurrentIsBlocked(); PhysicalContactsDriveTheLoad();
        }
        private static void PhysicalContactsDriveTheLoad()
        {
            var graph=new CircuitGraph(); var r=new ComponentInstanceId("r1");
            graph.AddComponent(r,new ComponentDefinitionId("resistor.metal-film"),"R1");
            graph.SetPins(r,new[]{new PinDefinition("1",PinElectricalType.Passive,1),new PinDefinition("2",PinElectricalType.Passive,2)});
            var output=new NetId("out"); var ground=new NetId("gnd"); graph.AddNet(output,false); graph.AddNet(ground,true);
            graph.Connect(PinId.Of(r,"1"),output); graph.Connect(PinId.Of(r,"2"),ground);
            var workspace=new BreadboardWorkspace(); var seats=new BreadboardSeatMap(); var supply=new DcPowerSupply();
            var plus=new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip);
            var minus=new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip);
            var c=supply.Channel(1); c.Configure(new DcSupplySettings(DcSupplyRange.General30V,5,.1,.02,6,true,false,false));
            c.Attach(true,plus); c.Attach(false,minus);
            seats.Seat(PinId.Of(r,"1"),new BreadboardContactLocation(plus.StripId,1,plus.Kind));
            seats.Seat(PinId.Of(r,"2"),new BreadboardContactLocation(minus.StripId,1,minus.Kind));
            var elements=new List<LabElement>{new LabElement(r,ElementKind.Resistor,output,ground,P("R",1000))};
            BreadboardPhysicalNetworkReport report;
            elements.AddRange(BreadboardPhysicalNetworkBuilder.Build(graph,seats,workspace,out report,supply));
            var op=DcSupplyNetwork.Solve(graph,elements,null,supply);
            double expected=5*1000/(1000+.02+2*.02+4*.05+2*.001);
            SelfTestHost.Check(op.Ok&&Math.Abs(op.VoltsAt(output)-expected)<1e-7&&report.ContactElements==4,
                "supply: real hole contacts, both leads and copper affect the load voltage",op.FailureDetail);
            var project=new LabProject {DcSupply=supply.Clone()};
            string json=project.ToJson(); var loaded=LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok&&loaded.Project.DcSupply.Channel(1).Positive.HasValue&&loaded.Project.DcSupply.Channel(1).Positive.Value.Equals(plus),
                "supply: physical tip endpoints persist with the project",loaded.Detail);
            bool rejected=false;
            try { supply.Channel(2).Attach(true,plus); supply.ValidateLocations(workspace,seats); }
            catch(InvalidOperationException) { rejected=true; }
            SelfTestHost.Check(rejected,"supply: two instrument tips cannot occupy one physical hole");
            var malformed=LabProject.FromJson(json.Replace("\"number\":1,",""));
            SelfTestHost.Check(!malformed.Ok&&malformed.Outcome==ProjectLoadOutcome.InvalidContent,
                "supply: missing required channel identity is a reported load error, not an uncaught exception");
        }
        private static void FourIndependentOutputs()
        {
            var supply=new DcPowerSupply(); var graph=new CircuitGraph(); var ground=new NetId("ground"); graph.AddNet(ground,true);
            var elements=new List<LabElement>();
            for(int i=1;i<=4;i++)
            {
                var c=supply.Channel(i); c.Configure(new DcSupplySettings(DcSupplyRange.General30V,i*2,.1,.02,12,true,false,true));
                c.Attach(true,new BreadboardContactLocation(new NetId("tip.p"+i),0,BreadboardContactKind.TerminalStrip));
                c.Attach(false,new BreadboardContactLocation(new NetId("tip.n"+i),0,BreadboardContactKind.TerminalStrip));
                var p=DcSupplyNetwork.Terminal(i,true); var n=DcSupplyNetwork.Terminal(i,false);
                graph.AddNet(p,false); graph.AddNet(n,false);
                elements.Add(new LabElement(new ComponentInstanceId("load"+i),ElementKind.Resistor,p,n,P("R",i%2==0?10:1000)));
            }
            var result=DcSupplyNetwork.Solve(graph,elements,new List<DiodeElement>(),supply);
            bool correct=result.Ok;
            foreach(var c in supply.Channels) correct&=c.HasReadback&&c.Mode==(c.Number%2==0?DcSupplyMode.CC:DcSupplyMode.CV);
            SelfTestHost.Check(correct,"supply: four independently loaded outputs select mixed CV/CC states",result.FailureDetail);
        }
        private static void ReverseCurrentIsBlocked()
        {
            var supply=Supply(5,.1); var graph=new CircuitGraph(); var p=DcSupplyNetwork.Terminal(1,true); var n=DcSupplyNetwork.Terminal(1,false);
            graph.AddNet(p,false); graph.AddNet(n,true);
            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("external"),ElementKind.VoltageSource,p,n,null,
                ParameterSpec.Exact("V","V",5.5,new Provenance(SourceKind.UserDefined,"test","external drive",0)))};
            var op=DcSupplyNetwork.Solve(graph,elements,new List<DiodeElement>(),supply);
            SelfTestHost.Check(op.Ok&&supply.Channel(1).Mode==DcSupplyMode.ReverseBlocked&&Math.Abs(supply.Channel(1).MeasuredCurrent)<1e-9,
                "supply: external voltage above setpoint blocks reverse current instead of pretending to sink",op.FailureDetail);
        }
    }
}
