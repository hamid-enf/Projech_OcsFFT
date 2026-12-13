using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class ScopeLiveDisplayTests
    {
        internal static void Run()
        {
            CoarseClockUsesAcceptedSamples();
            WarmupAndTriggerPoliciesStaySeparate();
            ReferenceInclusiveFitPreservesCapture();
            SamplingGuardsStillApply();
        }
        private static BenchOscilloscope Scope(ScopeTriggerMode mode=ScopeTriggerMode.Auto)
        {
            var scope=new BenchOscilloscope();
            scope.Configure(new ScopeAcquisitionSettings(.0005,.00001,1,0,ScopeTriggerSlope.Rising,mode,.2,false));
            scope.Channel(1).Attach(true,new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip));
            scope.Channel(1).Attach(false,new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip));
            return scope;
        }
        private static TransientResult Constant(double step,int count,double volts,double origin=0)
        {
            var run=new TransientResult { Ok=true,Time=new double[count],StepSeconds=step };
            var values=new double[count];
            for(int i=0;i<count;i++) { run.Time[i]=origin+i*step; values[i]=volts; }
            run.VoltageByComponent.Add(BenchScopeNetwork.ReadOwner(1),values);
            return run;
        }
        private static void CoarseClockUsesAcceptedSamples()
        {
            foreach(double step in new[]{.001,1.0})
            {
                var scope=Scope(); var run=Constant(step,13,5);
                var fixedWindow=BenchScopeAcquisition.FromTransient(scope,run,true);
                var live=BenchScopeAcquisition.FromTransient(scope,run,true,true);
                SelfTestHost.Check(live.Ok&&live.Status.Contains("LIVE window")&&live.Time.Length>=2,
                    "live scope: coarse clock obtains a labelled real-sample Auto window",live.Status);
                if(!live.Ok) continue;
                var trace=live.Traces[0];
                SelfTestHost.Check(Math.Abs(trace.Mean-5)<1e-12&&Math.Abs(trace.Rms-5)<1e-12&&trace.Maximum-trace.Minimum==0,
                    "live scope: 5 V DC retains 5 V mean/RMS and zero Vpp at millisecond and second steps");
                bool real=true;
                foreach(double relative in live.Time)
                {
                    double absolute=relative+live.TriggerAbsoluteSeconds.Value;
                    bool found=false;
                    foreach(double t in run.Time) if(Math.Abs(absolute-t)<1e-10) { found=true; break; }
                    real&=found;
                }
                SelfTestHost.Check(real&&run.Time.Length==13&&run.Voltage(BenchScopeNetwork.ReadOwner(1))[0]==5,
                    "live scope: adaptive viewport neither synthesizes time samples nor mutates solver values");
                if(step==1) SelfTestHost.Check(!fixedWindow.Ok,
                    "live scope: explicit fixed-timebase callers retain coarse-window refusal",fixedWindow.Status);
            }
        }
        private static void WarmupAndTriggerPoliciesStaySeparate()
        {
            var run=Constant(.00001,2,5,12); var scope=Scope();
            var live=BenchScopeAcquisition.FromTransient(scope,run,true,true);
            SelfTestHost.Check(live.Ok&&live.Time.Length==2&&!live.Triggered,
                "live scope: two accepted warmup samples can display untriggered Auto DC",live.Status);
            var fixedWindow=BenchScopeAcquisition.FromTransient(scope,run,true,false);
            SelfTestHost.Check(!fixedWindow.Ok&&fixedWindow.Status.Contains("SHORT"),
                "live scope: disabling follow window preserves full-record requirement",fixedWindow.Status);
            foreach(var mode in new[]{ScopeTriggerMode.Normal,ScopeTriggerMode.Single})
            {
                var waiting=BenchScopeAcquisition.FromTransient(Scope(mode),run,true,true);
                SelfTestHost.Check(!waiting.Ok&&waiting.Status.Contains("WAITING"),
                    "live scope: follow mode never invents a Normal/Single trigger",waiting.Status);
            }
            var shortRun=Constant(1,1,5);
            SelfTestHost.Check(!BenchScopeAcquisition.FromTransient(scope,shortRun,true,true).Ok,
                "live scope: a single sample is never drawn as an acquired waveform");
        }
        private static void ReferenceInclusiveFitPreservesCapture()
        {
            foreach(double voltage in new[]{5.0,-5.0,0.0})
            {
                var scope=Scope(); var frame=BenchScopeAcquisition.FromTransient(scope,Constant(1,3,voltage),true,true);
                scope.Accept(frame);
                if(!frame.Ok) { SelfTestHost.Check(false,"live scope: DC fit fixture must acquire",frame.Status); continue; }
                var before=scope.Channel(1).Settings; scope.FitCapturedVoltages(); var after=scope.Channel(1).Settings;
                double low=-4*after.VoltsPerDivision-after.PositionVolts,high=4*after.VoltsPerDivision-after.PositionVolts;
                SelfTestHost.Check(low<Math.Min(0,voltage)&&high>Math.Max(0,voltage),
                    "live scope: fit keeps electrical zero and positive/negative DC visibly inside graticule");
                SelfTestHost.Check(scope.LastFrame==frame&&frame.Traces[0].Mean==voltage&&after.InputResistanceOhms==before.InputResistanceOhms
                    &&after.InputCapacitanceFarads==before.InputCapacitanceFarads&&frame.Traces[0].Samples[0]==voltage,
                    "live scope: zero-inclusive display fit preserves physical loading and immutable captured volts");
            }
        }
        private static void SamplingGuardsStillApply()
        {
            var scope=Scope();
            scope.Channel(1).Configure(new ScopeChannelSettings(true,ScopeCoupling.DC,10,1,0,receiverBandwidthHz:100));
            var frame=BenchScopeAcquisition.FromTransient(scope,Constant(1,3,5),true,true);
            SelfTestHost.Check(!frame.Ok&&frame.Status.Contains("UNDERSAMPLED RECEIVER BANDWIDTH"),
                "live scope: coarse-window display cannot bypass receiver bandwidth sampling",frame.Status);
            scope.Channel(1).Configure(new ScopeChannelSettings(true,ScopeCoupling.DC,10,1,0,receiverNoiseRmsVolts:.01,noiseKnotRateHz:100));
            frame=BenchScopeAcquisition.FromTransient(scope,Constant(1,3,5),true,true);
            SelfTestHost.Check(!frame.Ok&&frame.Status.Contains("UNDERSAMPLED RECEIVER NOISE"),
                "live scope: coarse-window display cannot bypass receiver noise sampling",frame.Status);
        }
    }
}
