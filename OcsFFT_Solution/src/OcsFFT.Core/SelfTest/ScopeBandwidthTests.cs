using System;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class ScopeBandwidthTests
    {
        private static ScopeChannelSettings Settings(double bandwidth,int bits=0)
        { return new ScopeChannelSettings(true,ScopeCoupling.DC,10,1,0,10e6,15e-12,0,10000,1,bits,1,bandwidth); }
        public static void Run()
        {
            const double fc=1000,dt=1e-6;
            var settings=Settings(fc); var time=new double[20001]; var ramp=new double[time.Length];
            for(int i=0;i<time.Length;i++) { time[i]=i*dt; ramp[i]=time[i]; }
            var filtered=ScopeReceiver.Process(settings,time,ramp);
            double tau=1/(2*Math.PI*fc),last=time[time.Length-1];
            SelfTestHost.Check(Math.Abs(filtered[filtered.Length-1]-(last-tau*(1-Math.Exp(-last/tau))))<1e-12,
                "bandwidth: exact linear-ramp response of unity-gain one-pole receiver");
            var sinus=new double[time.Length]; for(int i=0;i<sinus.Length;i++) sinus[i]=Math.Sin(2*Math.PI*fc*time[i]);
            filtered=ScopeReceiver.Process(settings,time,sinus);
            double sin=0,cos=0; int count=10000;
            for(int i=10000;i<20000;i++) { sin+=filtered[i]*Math.Sin(2*Math.PI*fc*time[i]); cos+=filtered[i]*Math.Cos(2*Math.PI*fc*time[i]); }
            sin*=2.0/count; cos*=2.0/count;
            SelfTestHost.Check(Math.Abs(sin-.5)<1e-5&&Math.Abs(cos+.5)<1e-5,
                "bandwidth: cutoff has -3 dB amplitude and -45 degree phase after pre-roll");
            var bypass=ScopeReceiver.Process(Settings(0),time,sinus);
            SelfTestHost.Check(bypass[125]==sinus[125]&&sinus[250]==1,"bandwidth: disabled receiver bypasses unchanged solver input");
            var adc=ScopeReceiver.Process(Settings(fc,4),new[]{0.0,dt},new[]{2.0,2.0});
            SelfTestHost.Check(adc[0]==1&&adc[1]==1,"bandwidth: ADC clips after equilibrium-initialized filter");
            var dc=ScopeReceiver.Process(settings,new[]{0.0,dt,3*dt},new[]{.25,.25,.25});
            SelfTestHost.Check(dc[0]==.25&&dc[2]==.25,"bandwidth: DC equilibrium and irregular accepted timesteps preserve unity gain");
            bool refused=false; try { ScopeReceiver.Process(settings,new[]{0.0,.001},new[]{0.0,1.0}); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"bandwidth: undersampled receiver refuses a misleading filtered record");
            refused=false; try { Settings(double.NaN); } catch(ArgumentException) { refused=true; }
            SelfTestHost.Check(refused,"bandwidth: nonfinite cutoff rejected");
            var scope=new BenchOscilloscope(); scope.Channel(1).Configure(settings);
            scope.Channel(1).Attach(true,new BreadboardContactLocation(new NetId("bb.tl.00"),0,BreadboardContactKind.TerminalStrip));
            scope.Channel(1).Attach(false,new BreadboardContactLocation(new NetId("bb.tl.01"),0,BreadboardContactKind.TerminalStrip));
            scope.Configure(new ScopeAcquisitionSettings(.0001,dt,1,.9,ScopeTriggerSlope.Rising,ScopeTriggerMode.Normal,.2,false));
            var run=new TransientResult {Ok=true,Time=time,StepSeconds=dt};
            run.VoltageByComponent.Add(BenchScopeNetwork.ReadOwner(1),sinus);
            var frame=BenchScopeAcquisition.FromTransient(scope,run);
            SelfTestHost.Check(!frame.Ok&&frame.Status.Contains("WAITING"),"bandwidth: trigger uses attenuated receiver signal, not raw unit-amplitude sine",frame.Status);
            scope.Configure(new ScopeAcquisitionSettings(.0001,dt,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Auto,.2,false));
            frame=BenchScopeAcquisition.FromTransient(scope,run,latest:true);
            SelfTestHost.Check(frame.Ok&&frame.Traces[0].Maximum<.71&&frame.Status.Contains("one-pole BW"),
                "bandwidth: latest frame and statistics share filtered signal and label",frame.Status);
            var project=new LabProject(); project.Scope.Channel(2).Configure(settings.WithDisplay(.5,-1));
            string json=project.ToJson(); var restored=LabProject.FromJson(json);
            SelfTestHost.Check(restored.Ok&&restored.Project.Scope.Channel(2).Settings.ReceiverBandwidthHz==fc&&restored.Project.ToJson()==json,
                "bandwidth: autoscale and project persistence retain cutoff",restored.Detail);
            // Exercise old scope channel payloads directly; omitted optional constructor argument is zero.
            var old=System.Text.Json.JsonSerializer.Deserialize<ScopeChannelSettings>("{\"Enabled\":true,\"Coupling\":0,\"ProbeFactor\":10,\"VoltsPerDivision\":1,\"PositionVolts\":0}");
            SelfTestHost.Check(old.ReceiverBandwidthHz==0,"bandwidth: legacy payload defaults to disabled receiver filter");
        }
    }
}
