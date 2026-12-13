using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class BenchScopeInstrumentTests
    {
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"bench scope regression","analytic fixture",0)); }
        private static BreadboardContactLocation H(int strip,int position=0)
        { return new BreadboardContactLocation(new NetId("bb.tl."+strip.ToString("00",System.Globalization.CultureInfo.InvariantCulture)),position,BreadboardContactKind.TerminalStrip); }
        private static ScopeAcquisitionSettings Settings(ScopeTriggerMode mode=ScopeTriggerMode.Auto,double level=0,bool bond=false,ScopeTriggerSlope slope=ScopeTriggerSlope.Rising)
        { return new ScopeAcquisitionSettings(.0005,.00001,1,level,slope,mode,.2,bond); }
        public static void Run()
        {
            BenchReferenceTests.Run();
            BenchRollingClockTests.Run();
            ScopeLiveDisplayTests.Run();
            ScopeSampleKernelTests.Run();
            StaleFrontEndIndexRefuses();
            LoadingAndCouplingAreElectrical(); CommonReturnsReallyJoinNodes(); TriggerAndStatistics(); PhysicalNetworkIncludesEveryInterface(); PersistenceAndMigration();
            bool refused=false;
            try { new ScopeChannelSettings(true,ScopeCoupling.DC,2,1,0); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"bench scope: unsupported probe factor is explicitly refused");
            refused=false; try { new ScopeAcquisitionSettings(.001,double.NaN,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Auto,.2,false); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"bench scope: nonfinite acquisition settings are refused");
        }
        private static BenchOscilloscope DirectScope(ScopeCoupling coupling,int factor,bool visible=true)
        {
            var scope=new BenchOscilloscope(); scope.Configure(Settings(bond:true));
            scope.Channel(1).Configure(new ScopeChannelSettings(visible,coupling,factor,1,0)); scope.Channel(1).Attach(true,H(0)); return scope;
        }
        private static OperatingPointResult DirectLoad(BenchOscilloscope scope,out CircuitGraph graph,out List<LabElement> elements)
        {
            graph=new CircuitGraph(); var input=BenchScopeNetwork.Terminal(1,true); var vin=new NetId("vin");
            graph.AddNet(BenchScopeNetwork.Common,true); graph.AddNet(vin,false); graph.AddNet(input,false);
            if(scope.Channel(1).Settings.Coupling==ScopeCoupling.AC) graph.AddNet(BenchScopeNetwork.Input(scope.Channel(1)),false);
            elements=new List<LabElement>{new LabElement(new ComponentInstanceId("source"),ElementKind.VoltageSource,vin,BenchScopeNetwork.Common,null,P("V","V",10)),
                new LabElement(new ComponentInstanceId("sourceR"),ElementKind.Resistor,vin,input,P("R","ohm",1e6))};
            BenchScopeNetwork.AddElements(graph,elements,scope); return DcAnalysis.OperatingPoint(graph,elements,null);
        }
        private static void LoadingAndCouplingAreElectrical()
        {
            CircuitGraph graph; List<LabElement> elements;
            var scope=DirectScope(ScopeCoupling.DC,1); var op=DirectLoad(scope,out graph,out elements);
            SelfTestHost.Check(op.Ok&&Math.Abs(op.VoltsAt(BenchScopeNetwork.Terminal(1,true))-5)<1e-8,
                "bench scope: x1 input really loads a 1 Mohm source to 5 V",op.FailureDetail);
            scope=DirectScope(ScopeCoupling.DC,10,false); op=DirectLoad(scope,out graph,out elements);
            SelfTestHost.Check(op.Ok&&Math.Abs(op.VoltsAt(BenchScopeNetwork.Terminal(1,true))-100.0/11)<1e-8,
                "bench scope: hiding a x10 trace does not remove its 10 Mohm loading",op.FailureDetail);
            scope=DirectScope(ScopeCoupling.AC,10); op=DirectLoad(scope,out graph,out elements);
            SelfTestHost.Check(op.Ok&&Math.Abs(op.VoltsAt(BenchScopeNetwork.Input(scope.Channel(1))))<1e-9
                &&Math.Abs(op.VoltsAt(BenchScopeNetwork.Terminal(1,true))-10)<1e-9,
                "bench scope: AC coupling is a real series capacitor, open at DC rather than display mean subtraction",op.FailureDetail);
            bool refused=false;
            foreach(var element in elements) if(element.Kind==ElementKind.Capacitor)
                try { element.CheckRange(100001); } catch(InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,"bench scope: scope front-end parameters refuse out-of-band AC use instead of implying RF validity");
            scope=DirectScope(ScopeCoupling.GND,10); op=DirectLoad(scope,out graph,out elements);
            SelfTestHost.Check(op.Ok&&Math.Abs(op.VoltsAt(BenchScopeNetwork.Terminal(1,true))-10)<1e-9,
                "bench scope: GND coupling disconnects tip from vertical input without shorting the circuit tip",op.FailureDetail);
            var frame=BenchScopeAcquisition.Run(graph,elements,null,scope,new SignalGenerator(),new DcPowerSupply());
            SelfTestHost.Check(frame.Ok&&frame.IsStatic&&frame.Traces[0].Maximum==0&&frame.Status.Contains("DC SNAPSHOT"),
                "bench scope: static GND display is a labelled zero DC snapshot, not invented waveform");
            scope.Configure(Settings(mode:ScopeTriggerMode.Normal,bond:true));
            frame=BenchScopeAcquisition.Run(graph,elements,null,scope,new SignalGenerator(),new DcPowerSupply());
            SelfTestHost.Check(!frame.Ok&&frame.Status.Contains("WAITING"),"bench scope: a DC snapshot cannot manufacture an edge in Normal mode");
        }
        private static void StaleFrontEndIndexRefuses()
        {
            foreach(var coupling in new[]{ScopeCoupling.DC,ScopeCoupling.AC,ScopeCoupling.GND})
            {
                var scope=DirectScope(coupling,10);
                CircuitGraph graph; List<LabElement> elements;
                DirectLoad(scope,out graph,out elements);
                int position=elements.FindIndex(e=>e.Owner==BenchScopeNetwork.ReadOwner(1));
                var original=elements[position];
                foreach(bool wrongKind in new[]{false,true})
                {
                    elements[position]=new LabElement(original.Owner,wrongKind?ElementKind.Capacitor:ElementKind.Resistor,
                        original.NetA,wrongKind?original.NetB:new NetId("wrong.return"),P(wrongKind?"C":"R",wrongKind?"F":"ohm",1));
                    var frame=BenchScopeAcquisition.Run(graph,elements,null,scope,null,null);
                    SelfTestHost.Check(!frame.Ok&&frame.Status.StartsWith("STALE NETWORK:"),
                        "scope indexed front end: correct owner with wrong kind or terminal cannot pass compile guard");
                }
            }
        }
        private static void CommonReturnsReallyJoinNodes()
        {
            var scope=new BenchOscilloscope(); scope.Channel(1).Attach(false,H(0)); scope.Channel(2).Attach(false,H(1));
            var graph=new CircuitGraph(); var a=BenchScopeNetwork.Terminal(1,false); var b=BenchScopeNetwork.Terminal(2,false);
            graph.AddNet(a,false); graph.AddNet(b,true); graph.AddNet(BenchScopeNetwork.Common,false);
            var elements=new List<LabElement>{new LabElement(new ComponentInstanceId("v"),ElementKind.VoltageSource,a,b,null,P("V","V",10),P("R","ohm",1000))};
            BenchScopeNetwork.AddElements(graph,elements,scope); var op=DcAnalysis.OperatingPoint(graph,elements,null);
            double expected=10*.002/(1000+.002);
            SelfTestHost.Check(op.Ok&&Math.Abs(op.VoltsAt(a)-expected)<1e-9,
                "bench scope: ground clips actually join through the shared return network and can short a source",op.FailureDetail);
            var boards=new BreadboardWorkspace();
            SelfTestHost.Check(scope.WouldJoinReturns(H(2),2,boards)&&!scope.WouldJoinReturns(H(0,1),2,boards),
                "bench scope: return warning distinguishes another copper section from the existing section");
        }
        private static TransientResult SyntheticRecord(BenchOscilloscope scope)
        {
            var run=new TransientResult {Ok=true,Time=new double[2001],StepSeconds=.00001};
            for(int i=0;i<run.Time.Length;i++) run.Time[i]=i*.00001;
            for(int channel=1;channel<=4;channel++)
            {
                scope.Channel(channel).Attach(true,H(channel-1));
                var values=new double[run.Time.Length];
                for(int i=0;i<values.Length;i++) values[i]=Math.Sin(2*Math.PI*1000*run.Time[i])+(channel-1)*.1;
                run.VoltageByComponent.Add(BenchScopeNetwork.ReadOwner(channel),values);
            }
            scope.Channel(1).Attach(false,H(4)); return run;
        }
        private static void TriggerAndStatistics()
        {
            var scope=new BenchOscilloscope(); scope.Configure(Settings(ScopeTriggerMode.Single)); var run=SyntheticRecord(scope);
            var frame=BenchScopeAcquisition.FromTransient(scope,run); scope.Accept(frame);
            SelfTestHost.Check(frame.Ok&&frame.Triggered&&frame.Traces.Count==4&&scope.Hold,
                "bench scope: one qualifying edge creates a held four-channel Single frame",frame.Status);
            if(frame.Ok)
            {
                var trace=frame.Traces[0];
                SelfTestHost.Check(Math.Abs(trace.Maximum-trace.Minimum-2)<.003&&Math.Abs(trace.Rms-1/Math.Sqrt(2))<.003
                    &&Math.Abs(trace.FrequencyHz-1000)<.5,"bench scope: windowed Vpp/RMS/frequency are calculated from actual samples");
                var time=frame.Time; double original=time[0]; time[0]=123;
                var values=trace.Samples; double originalValue=values[0]; values[0]=123;
                SelfTestHost.Check(frame.Time[0]==original&&trace.Samples[0]==originalValue,"bench scope: held frames expose defensive sample/time copies");
                scope.FitCapturedVoltages();
                SelfTestHost.Check(scope.LastFrame==frame&&scope.Channel(1).Settings.VoltsPerDivision<1,
                    "bench scope: fit captured voltages changes display scale, not the captured circuit data");
            }
            else SelfTestHost.Check(false,"bench scope: statistics/immutability fixture must contain a valid frame",frame.Status);
            scope.Channel(2).Attach(true,H(8));
            SelfTestHost.Check(scope.LastFrame==null&&!scope.Hold,"bench scope: Core invalidates held captures when a physical endpoint changes");
            scope.Configure(Settings(ScopeTriggerMode.Normal,100)); frame=BenchScopeAcquisition.FromTransient(scope,run);
            SelfTestHost.Check(!frame.Ok&&frame.Status.Contains("WAITING"),"bench scope: missing Normal trigger yields no fabricated trace");
            scope.Configure(Settings(ScopeTriggerMode.Auto,100)); frame=BenchScopeAcquisition.FromTransient(scope,run);
            SelfTestHost.Check(frame.Ok&&!frame.Triggered,"bench scope: Auto can show a complete untriggered frame and labels it honestly");
            scope.Configure(Settings(ScopeTriggerMode.Normal,0,slope:ScopeTriggerSlope.Falling)); frame=BenchScopeAcquisition.FromTransient(scope,run);
            SelfTestHost.Check(frame.Ok&&frame.Triggered,"bench scope: falling-edge trigger is functional",frame.Status);
            run.Time[1]=double.NaN; frame=BenchScopeAcquisition.FromTransient(scope,run);
            SelfTestHost.Check(!frame.Ok&&frame.Status.Contains("INVALID"),"bench scope: nonfinite time is rejected explicitly");
            var noReturn=new BenchOscilloscope(); noReturn.Channel(1).Attach(true,H(0));
            frame=BenchScopeAcquisition.FromTransient(noReturn,new TransientResult {Ok=true});
            SelfTestHost.Check(!frame.Ok&&frame.Status.Contains("NO RETURN"),"bench scope: no implicit ground is invented for a floating probe");
        }
        private static void PhysicalNetworkIncludesEveryInterface()
        {
            var graph=new CircuitGraph(); graph.AddNet(new NetId("gnd"),true);
            var generator=new SignalGenerator(); var c=generator.Channel(1); var d=GeneratorSettings.Default;
            c.Configure(new GeneratorSettings(GeneratorWaveform.DC,GeneratorMode.Continuous,d.LoadDisplay,1000,0,5,0,50,1,50,10000,.01,100,.5,100,2,true,false,d.Arbitrary));
            c.Attach(true,H(0)); c.Attach(false,H(1));
            var scope=new BenchOscilloscope(); scope.Configure(Settings(bond:true));
            scope.Channel(1).Configure(new ScopeChannelSettings(true,ScopeCoupling.DC,1,1,0)); scope.Channel(1).Attach(true,H(0,1)); scope.Channel(1).Attach(false,H(1,1));
            var boards=new BreadboardWorkspace(); var seats=new BreadboardSeatMap(); BreadboardPhysicalNetworkReport report;
            var elements=BreadboardPhysicalNetworkBuilder.Build(graph,seats,boards,out report,null,generator,scope);
            GeneratorNetwork.AddElements(graph,elements,generator); BenchScopeNetwork.AddElements(graph,elements,scope);
            var op=DcAnalysis.OperatingPoint(graph,elements,null); double voltage=op.VoltsAt(BenchScopeNetwork.Terminal(1,true))-op.VoltsAt(BenchScopeNetwork.Common);
            double expected=5*1e6/(1e6+50+4*.02+4*.05+2*.001+.001);
            SelfTestHost.Check(op.Ok&&Math.Abs(voltage-expected)<1e-7&&report.ContactElements==4,
                "bench scope: real generator/scope cables, contacts, copper and common return affect measured voltage",op.FailureDetail);
            bool refused=false; generator.Channel(2).Attach(true,scope.Channel(1).Tip);
            try { scope.ValidateLocations(boards,seats,null,generator); } catch(InvalidOperationException) { refused=true; }
            SelfTestHost.Check(refused,"bench scope: scope/generator tips cannot occupy the same physical hole");
        }
        private static void PersistenceAndMigration()
        {
            var scope=new BenchOscilloscope(); scope.Configure(Settings(ScopeTriggerMode.Single,.25));
            scope.Channel(3).Configure(new ScopeChannelSettings(false,ScopeCoupling.AC,1,.2,-.5)); scope.Channel(3).Attach(true,H(0)); scope.Channel(3).Attach(false,H(1));
            scope.Accept(new ScopeFrame("ephemeral capture must not persist")); scope.SetHold(true);
            var project=new LabProject {Scope=scope}; string json=project.ToJson(); var loaded=LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok&&loaded.Project.Scope.Channel(3).Settings.Coupling==ScopeCoupling.AC
                &&loaded.Project.Scope.Channel(3).Tip.HasValue&&loaded.Project.Scope.LastFrame==null&&!loaded.Project.Scope.Hold
                &&loaded.Project.ToJson()==json,"bench scope: schema11 persists settings/contacts but not stale capture/hold",loaded.Detail);
            string old=json.Replace("\"schemaVersion\": "+LabProject.CurrentSchemaVersion,"\"schemaVersion\": 10");
            int start=old.IndexOf("  \"scope\":",StringComparison.Ordinal),end=old.IndexOf("\n  \"values\":",start,StringComparison.Ordinal);
            SelfTestHost.Check(start>=0&&end>start,"bench scope: migration fixture contains an actual scope property");
            if(start>=0&&end>start) old=old.Remove(start,end-start);
            var migrated=LabProject.FromJson(old);
            SelfTestHost.Check(migrated.Ok&&!migrated.Project.Scope.HasTips&&migrated.Project.Scope.LastFrame==null,
                "bench scope: schema10 acquires an unplugged scope without invented measurements",migrated.Detail);
        }
    }
}
