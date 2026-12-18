using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class ScopeReceiverTests
    {
        private static ScopeChannelSettings Settings(bool visible=true,double noise=0,int bits=0)
        { return new ScopeChannelSettings(visible,ScopeCoupling.DC,1,1,0,1000,1e-6,noise,100,19,bits,1); }
        private static BreadboardContactLocation Hole(int n)
        { return new BreadboardContactLocation(new NetId("bb.tl."+n.ToString("00")),0,BreadboardContactKind.TerminalStrip); }
        private static ParameterSpec P(string name,string unit,double value)
        { return ParameterSpec.Exact(name,unit,value,new Provenance(SourceKind.UserDefined,"scope front-end/ADC analytic regression")); }
        public static void Run()
        {
            var legacy=new ScopeChannelSettings(true,ScopeCoupling.DC,10,1,0);
            SelfTestHost.Check(legacy.InputResistanceOhms==10e6&&legacy.InputCapacitanceFarads==15e-12&&legacy.AdcBits==0&&legacy.ReceiverNoiseRmsVolts==0,
                "receiver: old channel constructor preserves generic x10 load and ideal receiver");
            var adc=Settings(bits:4);
            SelfTestHost.Check(adc.AcquireVolts(100,0)==1&&adc.AcquireVolts(-100,0)==-1,
                "receiver: finite ADC rails clip input-referred voltage, independent of V/div");
            double quantized=adc.AcquireVolts(.123,.001),code=(quantized+1)/2*15;
            SelfTestHost.Check(Math.Abs(code-Math.Round(code))<1e-12,"receiver: captured values lie on declared ADC code lattice");
            var noisy=Settings(noise:.01,bits:8); double sample=noisy.AcquireVolts(.123,.001);
            SelfTestHost.Check(sample==noisy.AcquireVolts(.123,.001),"receiver: noise/ADC conversion depends on physical time, not draw count");
            var display=noisy.WithDisplay(.1,-2);
            SelfTestHost.Check(display.AcquireVolts(.123,.001)==sample&&display.InputCapacitanceFarads==1e-6&&display.NoiseSeed==19,
                "receiver: autoscale preserves real loading, noise and ADC transfer");
            var gain=noisy.WithVerticalScale(.1,-2);
            SelfTestHost.Check(gain.AdcFullScaleVolts==.4&&gain.VoltsPerDivision==.1&&gain.PositionVolts==-2
                &&Math.Abs(gain.AcquireVolts(100,0)-.4)<1e-12&&Math.Abs(gain.AcquireVolts(-100,0)+.4)<1e-12
                &&gain.InputCapacitanceFarads==1e-6&&gain.NoiseSeed==19,
                "receiver: vertical gain sets the ADC rails at ±4 divisions without touching loading, noise or seed");
            SelfTestHost.Check(display.AdcFullScaleVolts==noisy.AdcFullScaleVolts,
                "receiver: display-only edits keep the declared rails");
            InputLoadingIsSolvedEvenWhenHidden(); TriggerUsesReceiverSamples();
            var project=new LabProject(); project.Scope.Channel(3).Configure(noisy);
            string json=project.ToJson(); var loaded=LabProject.FromJson(json);
            SelfTestHost.Check(loaded.Ok&&loaded.Project.Scope.Channel(3).Settings.AdcBits==8&&loaded.Project.Scope.Channel(3).Settings.InputResistanceOhms==1000
                &&loaded.Project.Scope.Channel(3).Settings.ReceiverNoiseRmsVolts==.01&&loaded.Project.ToJson()==json,
                "receiver: physical input and receiver settings round-trip without calibration claims",loaded.Detail);
            bool rejected=false; try { new ScopeChannelSettings(true,ScopeCoupling.DC,1,1,0,1000,-2); } catch(ArgumentException) { rejected=true; }
            SelfTestHost.Check(rejected,"receiver: negative input capacitance is refused (only the legacy -1 sentinel selects defaults)");
        }
        private static void InputLoadingIsSolvedEvenWhenHidden()
        {
            var scope=new BenchOscilloscope(); var channel=scope.Channel(1); channel.Configure(Settings(visible:false));
            channel.Attach(true,Hole(0)); channel.Attach(false,Hole(1));
            var graph=new CircuitGraph(); var tip=BenchScopeNetwork.Terminal(1,true); var common=BenchScopeNetwork.Common;
            graph.AddNet(common,true); graph.AddNet(tip,false); graph.AddNet(BenchScopeNetwork.Terminal(1,false),false);
            var source=new ComponentInstanceId("v");
            var elements=new List<LabElement> {new LabElement(source,ElementKind.VoltageSource,tip,common,null,P("V","V",1),P("Rout","ohm",1000))};
            BenchScopeNetwork.AddElements(graph,elements,scope);
            var op=DcAnalysis.OperatingPoint(graph,elements,null);
            SelfTestHost.Check(op.Ok&&Math.Abs(op.VoltsAt(tip)-.5)<1e-10,"receiver: hidden trace still draws actual configured input current",op.FailureDetail);
            var drive=new Dictionary<ComponentInstanceId,Func<double,double>>{{source,t=>t==0?0:1}};
            var session=new TransientSession(elements,graph,drive,5e-6,.0005); session.Play(); session.Advance(100);
            var run=session.Snapshot(); var trace=run.Voltage(BenchScopeNetwork.ReadOwner(1));
            SelfTestHost.Check(run.Ok&&trace.Length>0&&Math.Abs(trace[trace.Length-1]-.5*(1-Math.Pow(1.01,-100)))<1e-9,
                "receiver: configured input capacitance changes real circuit settling, not a chart-only filter",run.FailureDetail);
        }
        private static void TriggerUsesReceiverSamples()
        {
            var scope=new BenchOscilloscope(); scope.Channel(1).Configure(Settings(bits:4));
            scope.Channel(1).Attach(true,Hole(0)); scope.Channel(1).Attach(false,Hole(1));
            scope.Configure(new ScopeAcquisitionSettings(.0001,.00001,1,1.1,ScopeTriggerSlope.Rising,ScopeTriggerMode.Normal,.2,false));
            var run=new TransientResult {Ok=true,Time=new double[1001],StepSeconds=.00001}; var raw=new double[1001];
            for(int i=0;i<raw.Length;i++) { run.Time[i]=i*.00001; raw[i]=2*Math.Sin(2*Math.PI*1000*run.Time[i]); }
            run.VoltageByComponent.Add(BenchScopeNetwork.ReadOwner(1),raw);
            var frame=BenchScopeAcquisition.FromTransient(scope,run);
            SelfTestHost.Check(!frame.Triggered&&!frame.Ok&&frame.Status.Contains("WAITING"),
                "receiver: trigger sees clipped ADC samples, not raw over-range circuit waveform",frame.Status);
            scope.Configure(new ScopeAcquisitionSettings(.0001,.00001,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Auto,.2,false));
            frame=BenchScopeAcquisition.FromTransient(scope,run);
            SelfTestHost.Check(frame.Ok&&frame.Traces[0].Maximum<=1&&frame.Traces[0].Minimum>=-1,
                "receiver: plotted trace and measurements share the same clipped/quantized samples",frame.Status);
            SelfTestHost.Check(raw[25]==2,"receiver: conversion leaves solver waveform arrays unchanged");
        }
    }
}
