using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class LabSignalGeneratorTests
    {
        private static GeneratorSettings S(GeneratorWaveform waveform=GeneratorWaveform.Sine,GeneratorMode mode=GeneratorMode.Continuous,
            double frequency=1000,double amplitude=2,double offset=0,double phase=0,GeneratorLoadDisplay load=GeneratorLoadDisplay.HighImpedance)
        { return new GeneratorSettings(waveform,mode,load,frequency,amplitude,offset,phase,50,1,50,2000,.01,100,.5,100,2,true,false,new[]{-1.0,1.0}); }
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"generator regression","analytic circuit",0)); }
        private static SignalGenerator Generator(GeneratorSettings settings)
        {
            var g=new SignalGenerator(); var c=g.Channel(1); c.Configure(settings);
            c.Attach(true,new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip));
            c.Attach(false,new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip));
            return g;
        }
        public static void Run()
        {
            var sine=S();
            SelfTestHost.Check(Math.Abs(sine.SourceVolts(.00025)-1)<1e-12&&Math.Abs(sine.SourceVolts(.00075)+1)<1e-12,
                "generator: sine Vpp is converted to peak correctly");
            var loaded=S(load:GeneratorLoadDisplay.Into50Ohm);
            SelfTestHost.Check(Math.Abs(loaded.SourceVolts(.00025)-2)<1e-12,
                "generator: 50 ohm display doubles open-circuit voltage, not source impedance");
            var pulse=S(GeneratorWaveform.Pulse);
            SelfTestHost.Check(Math.Abs(pulse.SourceVolts(0)+1)<1e-12&&Math.Abs(pulse.SourceVolts(.000005))<1e-12
                &&Math.Abs(pulse.SourceVolts(.0001)-1)<1e-12,"generator: pulse has finite configured rise and duty");
            var burst=S(mode:GeneratorMode.Burst);
            SelfTestHost.Check(Math.Abs(burst.SourceVolts(.00125)-1)<1e-12&&Math.Abs(burst.SourceVolts(.00225))<1e-12,
                "generator: counted burst terminates after exactly two carrier cycles");
            var sweep=new GeneratorSettings(GeneratorWaveform.Sine,GeneratorMode.LinearSweep,GeneratorLoadDisplay.HighImpedance,
                100,2,0,0,50,1,50,200,.01,100,.5,10,2,true,false,new[]{-1.0,1.0});
            SelfTestHost.Check(Math.Abs(sweep.SourceVolts(.005)+Math.Sqrt(.5))<1e-12,
                "generator: linear sweep integrates instantaneous frequency into continuous phase");
            var arbitrary=S(GeneratorWaveform.Arbitrary);
            var data=arbitrary.Arbitrary; data[0]=0;
            SelfTestHost.Check(arbitrary.SourceVolts(0)==-1&&Math.Abs(arbitrary.SourceVolts(.00025))<1e-12,
                "generator: arbitrary table interpolates periodically and cannot be externally mutated");
            bool rejected=false;
            try { S(GeneratorWaveform.Square,GeneratorMode.FM); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"generator: unsupported modulated carrier is refused rather than approximated silently");
            rejected=false; try { S(frequency:double.NaN); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"generator: nonfinite settings are refused");
            ResistiveLoadIsSolved(); FourSourcesAreSynchronous(); RcResponseIsIntegrated(); PhysicalContactsDriveTheLoad(); DiodeIsNotSilentlyOmitted(); PersistenceAndOccupancy();
        }
        private static void ResistiveLoadIsSolved()
        {
            var generator=Generator(S()); var graph=new CircuitGraph();
            var p=GeneratorNetwork.Terminal(1,true); var n=GeneratorNetwork.Terminal(1,false); graph.AddNet(p,false); graph.AddNet(n,true);
            var resistor=new ComponentInstanceId("load");
            var elements=new List<LabElement>{new LabElement(resistor,ElementKind.Resistor,p,n,P("R","ohm",50))};
            GeneratorNetwork.AddElements(graph,elements,generator);
            var run=GeneratorNetwork.Run(graph,elements,null,generator,new DcPowerSupply(),.001,.00001);
            SelfTestHost.Check(run.Ok&&Math.Abs(run.ValueAt(resistor,.00025)-.5)<1e-10,
                "generator: finite 50 ohm source drives a real matched load at half open-circuit voltage",run.FailureDetail);
            var coarse=GeneratorNetwork.Run(graph,elements,null,generator,null,.001,.0001);
            SelfTestHost.Check(!coarse.Ok&&coarse.FailureDetail.Contains("coarse"),"generator: undersampled runs are explicitly refused");
            var high=Generator(S(frequency:1000000)); elements.RemoveAt(elements.Count-1); GeneratorNetwork.AddElements(graph,elements,high);
            var rf=GeneratorNetwork.Run(graph,elements,null,high,null,1e-6,1e-8);
            SelfTestHost.Check(!rf.Ok&&rf.FailureDetail.Contains("RF"),"generator: mathematical RF preview is not misrepresented as a breadboard RF simulation");
        }
        private static void FourSourcesAreSynchronous()
        {
            var generator=new SignalGenerator(); var graph=new CircuitGraph(); var ground=new NetId("gnd"); graph.AddNet(ground,true);
            var elements=new List<LabElement>();
            for(int i=1;i<=4;i++)
            {
                var c=generator.Channel(i); var settings=S(phase:(i-1)*90);
                c.Configure(new GeneratorSettings(settings.Waveform,settings.Mode,settings.LoadDisplay,1000,2,0,(i-1)*90,
                    50,1,50,2000,.01,100,.5,100,2,true,true,settings.Arbitrary));
                c.Attach(true,new BreadboardContactLocation(new NetId("p"+i),0,BreadboardContactKind.TerminalStrip));
                c.Attach(false,new BreadboardContactLocation(new NetId("n"+i),0,BreadboardContactKind.TerminalStrip));
                var p=GeneratorNetwork.Terminal(i,true); var n=GeneratorNetwork.Terminal(i,false); graph.AddNet(p,false); graph.AddNet(n,false);
                elements.Add(new LabElement(new ComponentInstanceId("load"+i),ElementKind.Resistor,p,n,P("R","ohm",50)));
            }
            GeneratorNetwork.AddElements(graph,elements,generator);
            var run=GeneratorNetwork.Run(graph,elements,null,generator,null,.001,.00001); bool correct=run.Ok;
            for(int i=1;i<=4;i++) correct&=Math.Abs(run.ValueAt(new ComponentInstanceId("load"+i),.00025)-.5*Math.Sin(Math.PI/2+(i-1)*Math.PI/2))<1e-9;
            SelfTestHost.Check(correct,"generator: four phase-related channels drive one circuit at a shared physical time",run.FailureDetail);
        }
        private static void RcResponseIsIntegrated()
        {
            var generator=Generator(S(frequency:100)); var graph=new CircuitGraph(); var p=GeneratorNetwork.Terminal(1,true);
            var ground=GeneratorNetwork.Terminal(1,false); var mid=new NetId("mid"); graph.AddNet(p,false); graph.AddNet(ground,true); graph.AddNet(mid,false);
            var r=new ComponentInstanceId("r"); var c=new ComponentInstanceId("c");
            var elements=new List<LabElement>{new LabElement(r,ElementKind.Resistor,p,mid,P("R","ohm",1000)),
                new LabElement(c,ElementKind.Capacitor,mid,ground,P("C","F",1e-6))};
            GeneratorNetwork.AddElements(graph,elements,generator);
            var run=GeneratorNetwork.Run(graph,elements,null,generator,null,.02,2e-6);
            double t=.0125,w=2*Math.PI*100,tau=.00105,a=w*tau;
            double expected=(Math.Sin(w*t)-a*Math.Cos(w*t)+a*Math.Exp(-t/tau))/(1+a*a);
            SelfTestHost.Check(run.Ok&&Math.Abs(run.ValueAt(c,t)-expected)<.003,
                "generator: capacitor response follows the zero-state analytic sinusoidal RC solution, including source resistance",run.FailureDetail);
        }
        private static void PhysicalContactsDriveTheLoad()
        {
            var generator=Generator(S()); var graph=new CircuitGraph(); var r=new ComponentInstanceId("r1");
            graph.AddComponent(r,new ComponentDefinitionId("resistor.metal-film"),"R1");
            graph.SetPins(r,new[]{new PinDefinition("1",PinElectricalType.Passive,1),new PinDefinition("2",PinElectricalType.Passive,2)});
            var output=new NetId("out"); var ground=new NetId("gnd"); graph.AddNet(output,false); graph.AddNet(ground,true);
            graph.Connect(PinId.Of(r,"1"),output); graph.Connect(PinId.Of(r,"2"),ground);
            var boards=new BreadboardWorkspace(); var seats=new BreadboardSeatMap();
            seats.Seat(PinId.Of(r,"1"),new BreadboardContactLocation(new NetId("bb.tl.00"),1,BreadboardContactKind.TerminalStrip));
            seats.Seat(PinId.Of(r,"2"),new BreadboardContactLocation(new NetId("bb.tl.01"),1,BreadboardContactKind.TerminalStrip));
            var elements=new List<LabElement>{new LabElement(r,ElementKind.Resistor,output,ground,P("R","ohm",50))};
            BreadboardPhysicalNetworkReport report;
            elements.AddRange(BreadboardPhysicalNetworkBuilder.Build(graph,seats,boards,out report,null,generator));
            GeneratorNetwork.AddElements(graph,elements,generator);
            var run=GeneratorNetwork.Run(graph,elements,null,generator,null,.001,.00001);
            double expected=50/(50+50+2*.02+4*.05+2*.001);
            SelfTestHost.Check(run.Ok&&Math.Abs(run.ValueAt(r,.00025)-expected)<1e-8&&report.ContactElements==4,
                "generator: finite source, both test leads, four contacts and copper all affect the actual load waveform",run.FailureDetail);
        }
        private static void DiodeIsNotSilentlyOmitted()
        {
            var generator=Generator(S(amplitude:.2,offset:.15)); var graph=new CircuitGraph();
            var p=GeneratorNetwork.Terminal(1,true); var ground=GeneratorNetwork.Terminal(1,false); var mid=new NetId("junction");
            graph.AddNet(p,false); graph.AddNet(ground,true); graph.AddNet(mid,false);
            var model=new DiodeModel(P("Is","A",1e-12),P("n","",1),null,300);
            var diode=new ComponentInstanceId("d"); var diodes=new List<DiodeElement>{new DiodeElement(diode,mid,ground,model)};
            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("r"),ElementKind.Resistor,p,mid,P("R","ohm",1000))};
            GeneratorNetwork.AddElements(graph,elements,generator);
            var run=GeneratorNetwork.Run(graph,elements,diodes,generator,null,.001,.00001);
            double v=run.ValueAt(diode,.00025);
            double residual=(.25-v)/1050-1e-12*(Math.Exp(v/model.ThermalVoltage)-1);
            SelfTestHost.Check(run.Ok&&run.Voltage(diode).Length==run.Time.Length&&Math.Abs(residual)<1e-10,
                "generator: diode voltage is recorded and satisfies nonlinear KCL at the driven sample",run.FailureDetail);
        }
        private static void PersistenceAndOccupancy()
        {
            var generator=Generator(S(GeneratorWaveform.Triangle)); var project=new LabProject {Generator=generator};
            string json=project.ToJson(); var loaded=LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok&&loaded.Project.Generator.Channel(1).Settings.Waveform==GeneratorWaveform.Triangle
                &&loaded.Project.Generator.Channel(1).Positive.HasValue&&loaded.Project.ToJson()==json,
                "generator: settings and board-local endpoints survive a stable schema-10 round trip",loaded.Detail);
            var supply=new DcPowerSupply(); supply.Channel(2).Attach(true,generator.Channel(1).Positive); bool rejected=false;
            try { generator.ValidateLocations(project.Breadboards,project.BreadboardSeats,supply); } catch(InvalidOperationException) { rejected=true; }
            SelfTestHost.Check(rejected,"generator: supply and generator cannot share a physical hole");
            string old=json.Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 9");
            int start=old.IndexOf("  \"generator\":",StringComparison.Ordinal); int end=old.IndexOf("\n  \"values\":",start,StringComparison.Ordinal);
            SelfTestHost.Check(start>=0&&end>start,"generator: v9 migration fixture contains the real generator property");
            if(start>=0&&end>start) old=old.Remove(start,end-start);
            var migrated=LabProject.FromJson(old); bool disabled=migrated.Ok;
            if(migrated.Ok) foreach(var channel in migrated.Project.Generator.Channels) disabled&=!channel.Settings.Enabled&&!channel.Positive.HasValue&&!channel.Negative.HasValue;
            SelfTestHost.Check(disabled,"generator: older projects acquire four disabled, unplugged channels",migrated.Detail);
        }
    }
}
