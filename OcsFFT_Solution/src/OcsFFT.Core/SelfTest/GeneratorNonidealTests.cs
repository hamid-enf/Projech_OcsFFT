using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class GeneratorNonidealTests
    {
        private static GeneratorSettings Settings(double capacitance=0,double rms=0,uint seed=17)
        { return new GeneratorSettings(GeneratorWaveform.DC,GeneratorMode.Continuous,GeneratorLoadDisplay.HighImpedance,
            1000,0,0,0,50,1,50,10000,.01,100,.5,100,5,true,false,new[]{-1.0,1.0},capacitance,rms,1000,seed); }
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"generator output equivalent regression")); }
        public static void Run()
        {
            double value=SimulationNoise.Volts(.12345,.001,1000,17);
            SimulationNoise.Volts(200,.001,1000,18);
            SelfTestHost.Check(value==SimulationNoise.Volts(.12345,.001,1000,17)&&value!=SimulationNoise.Volts(.12345,.001,1000,18),
                "equipment noise: same physical time/seed is reproducible independent of call order; distinct seed changes output");
            SelfTestHost.Check(SimulationNoise.Volts(10,0,1000,17)==0,"equipment noise: zero RMS is exactly disabled");
            double square=0,mean=0; const int count=100000;
            for(int i=0;i<count;i++) { double x=SimulationNoise.Volts((i+.371)/10000,1,1000,17); square+=x*x; mean+=x; }
            SelfTestHost.Check(Math.Abs(Math.Sqrt(square/count)-1)<.04&&Math.Abs(mean/count)<.04,
                "equipment noise: deterministic long record has declared continuous-interpolation RMS and near-zero mean");
            var settings=Settings(1e-6,.001); var disabled=settings.WithEnabled(false);
            SelfTestHost.Check(disabled.OutputCapacitanceFarads==1e-6&&disabled.NoiseRmsVolts==.001&&disabled.NoiseSeed==17,
                "generator: disabling output preserves parasitic and noise configuration");
            SelfTestHost.Check(settings.MaximumStepSeconds()<=1/(20*settings.NoiseKnotRateHz),
                "generator: noise knot rate participates in actual source sampling guard");
            var graph=new CircuitGraph(); var plus=GeneratorNetwork.Terminal(1,true); var ground=GeneratorNetwork.Terminal(1,false);
            graph.AddNet(plus,false); graph.AddNet(ground,true);
            var generator=new SignalGenerator(); var channel=generator.Channel(1); channel.Configure(Settings(1e-6));
            channel.Attach(true,new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip));
            channel.Attach(false,new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip));
            var load=new ComponentInstanceId("load"); var elements=new List<LabElement> {new LabElement(load,ElementKind.Resistor,plus,ground,P("R","ohm",50))};
            GeneratorNetwork.AddElements(graph,elements,generator);
            var drive=new Dictionary<ComponentInstanceId,Func<double,double>>{{GeneratorNetwork.SourceOwner(1),t=>t==0?0:1}};
            var session=new TransientSession(elements,graph,drive,2.5e-7,25e-6); session.Play(); session.Advance(100);
            var run=session.Snapshot(); double[] output=run.Voltage(load);
            SelfTestHost.Check(run.Ok&&output.Length>0&&Math.Abs(output[output.Length-1]-.5*(1-Math.Pow(1.01,-100)))<1e-9,
                "generator: Rout parallel load and terminal Cout give the correct integrated 25 us RC response",run.FailureDetail);
            channel.Configure(Settings(1e-6).WithEnabled(false)); var offElements=new List<LabElement>();
            GeneratorNetwork.AddElements(graph,offElements,generator); bool offCap=false,offSource=false;
            foreach(var e in offElements) { offCap|=e.Kind==ElementKind.Capacitor&&e.Primary.Typ==1e-6; offSource|=e.Kind==ElementKind.VoltageSource; }
            SelfTestHost.Check(offCap&&!offSource,"generator: output capacitance remains connected with output OFF, without a hidden active source");
            channel.Configure(Settings(rms:.001)); elements=new List<LabElement> {new LabElement(load,ElementKind.Resistor,plus,ground,P("R","ohm",50))};
            GeneratorNetwork.AddElements(graph,elements,generator);
            var noisy=GeneratorNetwork.Run(graph,elements,null,generator,null,.001,1e-5);
            bool attenuated=noisy.Ok;
            double[] trace=noisy.Voltage(load);
            for(int i=0;i<trace.Length;i++) attenuated&=Math.Abs(trace[i]-.5*channel.Settings.SourceVolts(noisy.Time[i]))<1e-12;
            SelfTestHost.Check(attenuated&&trace.Length>1,"generator: noise passes through the solved output impedance and load, not a post-plot overlay",noisy.FailureDetail);
            var project=new LabProject(); project.Generator.Channel(2).Configure(settings);
            string json=project.ToJson(); var restored=LabProject.FromJson(json);
            SelfTestHost.Check(restored.Ok&&restored.Project.Generator.Channel(2).Settings.OutputCapacitanceFarads==1e-6
                &&restored.Project.Generator.Channel(2).Settings.NoiseRmsVolts==.001&&restored.Project.ToJson()==json,
                "generator: output parasitics and seeded noise settings round-trip",restored.Detail);
            bool rejected=false; try { Settings(capacitance:-1); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"generator: negative output capacitance is refused");
        }
    }
}
