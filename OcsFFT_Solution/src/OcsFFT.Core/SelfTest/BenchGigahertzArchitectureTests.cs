using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class BenchGigahertzArchitectureTests
    {
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"ideal-network architecture regression")); }
        private static GeneratorSettings Settings(double frequency)
        { return new GeneratorSettings(GeneratorWaveform.Sine,GeneratorMode.Continuous,GeneratorLoadDisplay.HighImpedance,
            frequency,2,0,0,50,1,50,frequency,.01,100,.5,100,2,true,false,new[]{-1.0,1.0}); }
        internal static void Run()
        {
            FrequencyBoundary(); IdealMatchedLoad(); NumericalScopeTimebase(); AdaptiveRc(); PeakEnvelope();
        }
        private static void FrequencyBoundary()
        {
            foreach(double frequency in new[]{1e6,1e7,1e8,1e9})
            {
                var settings=Settings(frequency);
                BenchFrequencyPolicy.Validate(settings,BenchModelFidelity.IdealLumpedNetwork);
                bool refused=false;
                try { BenchFrequencyPolicy.Validate(settings,BenchModelFidelity.ConservativeBreadboard); } catch(ArgumentException) { refused=true; }
                SelfTestHost.Check(refused&&Math.Abs(settings.SourceVolts(.25/frequency)-1)<1e-12
                    &&settings.MaximumStepSeconds()<=1/(100*frequency),
                    "GHz contract: ideal source amplitude and physical phase independent of carrier; conservative RF guard retained");
            }
            bool above=false; try { Settings(1e9+1); } catch(ArgumentException) { above=true; }
            SelfTestHost.Check(above,"GHz contract: source above 1 GHz is rejected, not clamped");
            bool precision=false; try { Settings(1e9).SourceVolts(1e7); } catch(ArgumentOutOfRangeException) { precision=true; }
            SelfTestHost.Check(precision,"GHz contract: exhausted long-time phase precision is refused, never drawn as accurate RF");
        }
        private static void IdealMatchedLoad()
        {
            var generator=new SignalGenerator(); generator.Channel(1).Configure(Settings(1e9));
            generator.Channel(1).Attach(true,new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip));
            generator.Channel(1).Attach(false,new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip));
            var p=GeneratorNetwork.Terminal(1,true); var n=GeneratorNetwork.Terminal(1,false);
            var graph=new CircuitGraph(); graph.AddNet(p,false); graph.AddNet(n,true);
            var load=new ComponentInstanceId("ghz.ideal.load");
            var elements=new List<LabElement> {new LabElement(load,ElementKind.Resistor,p,n,P("R","ohm",50))};
            GeneratorNetwork.AddElements(graph,elements,generator);
            var plan=BenchTransientPlan.Create(graph,elements,null,generator,null,null,1e-11,1e-9,1000,fidelity:BenchModelFidelity.IdealLumpedNetwork);
            DcPowerSupply unused; var run=plan.Run(out unused);
            SelfTestHost.Check(run.Ok&&Math.Abs(run.ValueAt(load,2.5e-10)-.5)<1e-8,
                "GHz contract: explicitly ideal matched load solves one GHz period without pretending to model RF interconnect",run.FailureDetail);
        }
        private static void NumericalScopeTimebase()
        {
            var scope=new BenchOscilloscope();
            scope.Channel(1).Attach(true,new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip));
            scope.Channel(1).Attach(false,new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip));
            scope.Configure(new ScopeAcquisitionSettings(1e-9,1e-11,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Roll,.2,false));
            // Analytic raw receiver fixture only. It does not stamp a GHz probe
            // or widen any declared front-end/model frequency validity.
            var settings=scope.Channel(1).Settings;
            var time=new double[1001]; var values=new double[1001];
            for(int i=0;i<time.Length;i++) { time[i]=i*1e-11; values[i]=Math.Sin(2*Math.PI*1e9*time[i]); }
            var run=new TransientResult {Ok=true,Time=time,StepSeconds=1e-11,MaximumStepSeconds=1e-11,
                Fidelity=BenchModelFidelity.IdealLumpedNetwork};
            run.ReceiverSettingsByChannel.Add(1,settings);
            run.ReceiverVoltageByChannel.Add(1,values);
            var frame=BenchScopeAcquisition.FromTransient(scope,run,latest:true);
            SelfTestHost.Check(frame.Ok&&!frame.IsHistorySummary&&frame.TimeSpan.Length>=1000
                &&frame.Acquisition.SecondsPerDivision==1e-9&&frame.Fidelity==BenchModelFidelity.IdealLumpedNetwork,
                "scope numerical timebase: nanosecond raw geometry is not blocked by the old 100 ns/div UI floor; no GHz probe calibration implied",frame.Status);
            bool rejected=false;
            try { new ScopeAcquisitionSettings(1e-12,2e-13,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Roll,.2,false); }
            catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,
                "scope numerical timebase: smaller display units do not relax the ten-samples-per-division guard");
        }

        private static void AdaptiveRc()
        {
            var graph=new CircuitGraph(); var g=new NetId("adaptive.g"); var p=new NetId("adaptive.p"); var n=new NetId("adaptive.n");
            graph.AddNet(g,true); graph.AddNet(p,false); graph.AddNet(n,false);
            var source=new ComponentInstanceId("adaptive.v"); var cap=new ComponentInstanceId("adaptive.c");
            var elements=new List<LabElement> {
                new LabElement(source,ElementKind.VoltageSource,p,g,null,P("V","V",0)),
                new LabElement(new ComponentInstanceId("adaptive.r"),ElementKind.Resistor,p,n,P("R","ohm",1000)),
                new LabElement(cap,ElementKind.Capacitor,n,g,P("C","F",1e-6))};
            var drives=new Dictionary<ComponentInstanceId,Func<double,double>> {{source,t=>t<=0?0:1}};
            var plan=BenchTransientPlan.CreateLive(graph,elements,null,null,null,null,.0005,.003,20001,additionalDrives:drives);
            var session=plan.StartSession(true); session.Play(); session.Advance(1);
            SelfTestHost.Check(session.UsesErrorControl&&session.RejectedSteps>0&&session.AcceptedSteps==1&&session.Time>0&&session.Time<.0005,
                "adaptive RC: coarse full trial rejected without publishing time/history, first accepted step is refined",session.FailureDetail);
            for(int batch=0;batch<1000&&session.Time<.001&&session.State==SimulationRunState.Running;batch++) session.Advance(16);
            var result=session.Snapshot(); double expected=1-Math.Exp(-session.Time/.001);
            SelfTestHost.Check(result.Ok&&session.Time>=.001&&Math.Abs(result.ValueAt(cap,session.Time)-expected)<.015,
                "adaptive RC: variable accepted grid follows physical exponential; no DC restart after a rejection",result.FailureDetail);
            SelfTestHost.Check(session.LastErrorRatio<=1&&session.StepSeconds<=.0005,
                "adaptive RC: accepted error estimate and next step respect tolerance and engine ceiling");
        }
        private static void PeakEnvelope()
        {
            var time=new double[10001]; var voltage=new double[10001];
            for(int i=0;i<time.Length;i++) { time[i]=i*1e-11; voltage[i]=Math.Sin(i*.83); }
            voltage[311]=99; voltage[7891]=-88;
            double[] x,y; bool reduced=ScopeDisplayEnvelope.Reduce(time,voltage,130,out x,out y);
            bool peak=false,trough=false,original=true;
            for(int i=0;i<x.Length;i++)
            {
                int source=Array.BinarySearch(time,x[i]); original&=source>=0&&voltage[source]==y[i]&&(i==0||x[i]>x[i-1]);
                peak|=y[i]==99; trough|=y[i]==-88;
            }
            SelfTestHost.Check(reduced&&x.Length<=130&&peak&&trough&&original&&x[0]==time[0]&&x[x.Length-1]==time[time.Length-1],
                "scope envelope: bounded chronological original samples preserve spikes; never uniform-skip aliases");
            y[0]=1234;
            SelfTestHost.Check(voltage[0]!=1234,"scope envelope: display arrays cannot mutate acquired receiver data");
        }
    }
}
