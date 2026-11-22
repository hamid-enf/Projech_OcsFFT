using System;
using Enf.OcsFFT.Core.Signals;
class FakeSource : ISampleSource
{
    public double SampleRateHz {get;set;} public long SamplesEmitted {get{return 0;}}
    public double[] Generate(int n){return new double[n];} public void Reset(){}
}
class Program
{
    static int fail;
    static void Check(bool ok,string name){Console.WriteLine((ok?"PASS ":"FAIL ")+name);if(!ok)fail++;}
    static double Rms(double[] x,int from){double ss=0;for(int i=from;i<x.Length;i++)ss+=x[i]*x[i];return Math.Sqrt(ss/(x.Length-from));}
    static void Main()
    {
        const int factor=4; const double rawRate=3700, outRate=rawRate/factor;
        double[] raw=new double[37000]; for(int i=0;i<raw.Length;i++)raw[i]=Math.Sin(2*Math.PI*10*i/rawRate);
        var data=new TriggeredCaptureResult {Windows=new[]{raw}};
        data=TriggeredDecimation.DecimateResult(data,factor);
        var reference=(double[])data.Windows[0].Clone();
        var ch=new ScopeChannel();ch.Configure(1,ChannelCoupling.AC,false,false);
        var h=new FrontEndHarness(ch,new FakeSource{SampleRateHz=rawRate});
        ChannelFrontEndState[] observed=h.Process(data,factor);
        var expectedChannel=new ScopeChannel();expectedChannel.Configure(1,ChannelCoupling.AC,false,false);expectedChannel.SetSampleRate(outRate);
        expectedChannel.Prime(FrontEndHarness.Baseline(reference)); expectedChannel.Process(reference);
        double actual=Rms(data.Windows[0],reference.Length/2), expected=Rms(reference,reference.Length/2);
        Console.WriteLine("10 Hz / 925 S/s: observed RMS={0:R}, correct RMS={1:R}; reported processing rate={2:R}",actual,expected,observed[0].ProcessingSampleRateHz);
#if BASELINE
        Check(observed[0].ProcessingSampleRateHz==rawRate && Math.Abs(actual-expected)>0.1,
            "baseline filters decimated triggered values using the un-decimated clock");
#else
        Check(observed[0].ProcessingSampleRateHz==outRate && Math.Abs(actual-expected)<1e-12,
            "normal triggered frontend uses the decimated signal clock and labels it correctly");
        var direct=new TriggeredCaptureResult {Windows=new[]{new double[]{0,1,0,1}}};
        observed=h.Process(direct,1);
        Check(observed[0].ProcessingSampleRateHz==rawRate,"factor 1 leaves normal/segmented raw rate unchanged");
        var dc=new ScopeChannel();dc.Configure(1,ChannelCoupling.DC,false,false);
        var dch=new FrontEndHarness(dc,new FakeSource{SampleRateHz=rawRate});
        var unchanged=new TriggeredCaptureResult {Windows=new[]{new double[]{2,3,4}}};
        dch.Process(unchanged,factor);
        Check(unchanged.Windows[0][0]==2 && unchanged.Windows[0][1]==3 && unchanged.Windows[0][2]==4,
            "rate fix does not change DC passthrough values");
#endif
        Environment.ExitCode=fail==0?0:1;
    }
}
