using System;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;
internal sealed class FakeDevice : IAcquisitionDevice
{
    public DeviceCapabilities Capabilities { get { return null; } }
    public DeviceState State { get { return DeviceState.Streaming; } }
    public void Open() {} public void Close() {} public void Configure(AcquisitionRequest r) {} public void Start() {} public void Stop() {} public void Dispose() {}
    public event EventHandler<DeviceDataEventArgs> DataAvailable;
    public event EventHandler<DeviceErrorEventArgs> Error { add {} remove {} }
    public event EventHandler Completed { add {} remove {} }
    public void Push(long index,params double[] values)
    {
        var f=new DeviceFrame { FirstSampleIndex=index, SampleRateHz=1000 };
        f.Channels.Add(new DeviceChannelData {ChannelId="CH1",Analog=values});
        if(DataAvailable!=null)DataAvailable(this,new DeviceDataEventArgs(f));
    }
}
internal sealed class SyntheticSource : ISampleSource
{
    public double SampleRateHz {get{return 1000;}} public long SamplesEmitted {get;private set;}
    public double[] Generate(int n) {var x=new double[n]; for(int i=0;i<n;i++)x[i]=SamplesEmitted++; return x;}
    public void Reset(){SamplesEmitted=0;}
}
internal static class Program
{
    static int failures;
    static void Check(bool ok,string name){Console.WriteLine((ok?"PASS ":"FAIL ")+name); if(!ok)failures++;}
    public static void Main()
    {
        var dev=new FakeDevice(); using(var tap=new DeviceStreamSource(dev,"CH1",1000,32))
        {
            dev.Push(0,0,1,0); dev.Push(5,1,0,1);
            double[] first=AutoHarness.Read(tap,20);
#if BASELINE
            Check(first.Length==6 && first[2]==0 && first[3]==1,
                "baseline AUTO at factor 1 joins samples with wire indices 2 and 5 in one window");
#else
            Check(first.Length==3 && first[0]==0 && first[2]==0,
                "factor-1 AUTO window ends at a wire gap");
            double[] second=AutoHarness.Read(tap,20);
            Check(second.Length==3 && second[0]==1 && second[2]==1,
                "the post-gap segment remains available for the next AUTO window");
#endif
        }
        var dev2=new FakeDevice(); using(var tap=new DeviceStreamSource(dev2,"CH1",1000,32))
        using(var stage=new PumpedSampleSource(tap,32))
        {
            dev2.Push(0,0,1,0); stage.PumpOnce(); dev2.Push(5,1,0,1); stage.PumpOnce();
            double[] first=AutoHarness.Read(stage,20);
#if BASELINE
            Check(first.Length==6,"baseline staged source also sews the known gap");
#else
            Check(first.Length==3 && AutoHarness.Read(stage,20).Length==3,
                "staged source also keeps the two wire segments separate");
#endif
        }
        var cleanDev=new FakeDevice(); using(var cleanTap=new DeviceStreamSource(cleanDev,"CH1",1000,32))
        {
            cleanDev.Push(0,1,2,3); cleanDev.Push(3,4,5);
            double[] contiguous=AutoHarness.Read(cleanTap,20);
            Check(contiguous.Length==5 && contiguous[0]==1 && contiguous[4]==5,
                "contiguous device frames remain in one AUTO window");
            Check(AutoHarness.Read(cleanTap,20).Length==0,"empty live input remains empty without fabricating samples");
        }
        var synthetic=new SyntheticSource(); var generated=AutoHarness.Read(synthetic,6);
        Check(generated.Length==6 && generated[0]==0 && generated[5]==5 && synthetic.SamplesEmitted==6,
            "unindexed synthetic sources keep their Generate contract");
        Environment.ExitCode=failures==0?0:1;
    }
}
