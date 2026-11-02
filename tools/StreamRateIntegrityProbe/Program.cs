using System;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Devices;

// Synchronous synthetic event fixtures; no transport, board timing, or WPF.
internal sealed class FakeDevice : IAcquisitionDevice
{
    public DeviceCapabilities Capabilities { get { return null; } }
    public DeviceState State { get { return DeviceState.Streaming; } }
    public void Open() { } public void Close() { } public void Configure(AcquisitionRequest request) { }
    public void Start() { } public void Stop() { } public void Dispose() { } public void ApplyCalibration(CalTable table) { }
    public event EventHandler<DeviceDataEventArgs> DataAvailable;
    public event EventHandler<DeviceErrorEventArgs> Error { add { } remove { } }
    public event EventHandler Completed { add { } remove { } }
    public void Push(long first,double fs,params double[] values)
    {
        var frame=new DeviceFrame { FirstSampleIndex=first, SampleRateHz=fs };
        frame.Channels.Add(new DeviceChannelData { ChannelId="CH1", Analog=values });
        if (DataAvailable!=null) DataAvailable(this,new DeviceDataEventArgs(frame));
    }
}
internal static class Program
{
    private static int pass,fail;
    private static void Check(bool ok,string name,string detail="")
    { Console.WriteLine("[{0}] {1} {2}",ok?"PASS":"FAIL",name,detail); if(ok)pass++;else fail++; }
    private static long Count(object obj,string name)
    {
        var property=obj.GetType().GetProperty(name);
        return property==null ? -1 : Convert.ToInt64(property.GetValue(obj,null));
    }
    public static int Main()
    {
        try
        {
            var dev=new FakeDevice(); var tap=new DeviceStreamSource(dev,"CH1",1000,32);
            var stage=new PumpedSampleSource(tap,32);
            Check(tap.SampleRateHz==1000,"hint remains available before the first frame");
            dev.Push(0,48000,1,2);
            Check(tap.SampleRateHz==48000 && tap.BufferedCount==2,"first valid frame supplies metadata and real samples");
            dev.Push(0,96000,99,99);
            Check(tap.SampleRateHz==48000 && tap.DuplicatesSkipped==1 && tap.BufferedCount==2,
                "discarded duplicate cannot alter accepted-frame rate", "fs="+tap.SampleRateHz);
            dev.Push(2,double.PositiveInfinity,3);
            Check(tap.SampleRateHz==48000 && tap.BufferedCount==3,
                "non-finite metadata cannot replace the last valid rate or discard data", "fs="+tap.SampleRateHz);
            Check(Count(tap,"InvalidRateMetadataFrames")==1 && Count(stage,"InvalidRateMetadataFrames")==1,
                "invalid accepted rate is counted through tap and pump");
            dev.Push(3,48000,4);
            Check(Count(tap,"ObservedRateChanges")==0, "stable repeated rate does not create a transition");
            dev.Push(4,24000,5);
            Check(tap.SampleRateHz==24000 && Count(tap,"ObservedRateChanges")==1
                && Count(stage,"ObservedRateChanges")==1, "accepted rate transition is exposed as an uncertainty");
            var values=tap.Generate(8);
            Check(values.Length==5 && values[0]==1 && values[1]==2 && values[2]==3 && values[3]==4 && values[4]==5,
                "rate diagnostics never fabricate or omit accepted samples");
            tap.Reset();
            Check(Count(tap,"InvalidRateMetadataFrames")==1 && Count(tap,"ObservedRateChanges")==1,
                "reset keeps run-cumulative metadata diagnostics");
            dev.Push(0,12000,6);
            Check(tap.SampleRateHz==12000 && Count(tap,"ObservedRateChanges")==1,
                "new post-reset epoch arms its first rate without a fictitious transition");
            dev.Push(1,double.NaN,7); dev.Push(2,0,8); dev.Push(3,-1,9);
            Check(tap.SampleRateHz==12000 && Count(tap,"InvalidRateMetadataFrames")==4 && tap.BufferedCount==4,
                "NaN, zero and negative rate metadata stay visible while samples remain buffered");
            dev.Push(0,double.NaN,99);
            Check(Count(tap,"InvalidRateMetadataFrames")==4 && tap.DuplicatesSkipped==2 && tap.SampleRateHz==12000,
                "a discarded malformed duplicate does not count as an accepted timing anomaly");
            tap.Dispose();stage.Dispose();
        }
        catch(Exception e) { fail++;Console.WriteLine("[ERROR] "+e); }
        Console.WriteLine("STREAM RATE: {0} passed / {1} failed; synthetic events, no physical timing",pass,fail);
        return fail==0?0:1;
    }
}
