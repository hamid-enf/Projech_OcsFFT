// Actual transport, synthetic control plane. No board, real network or WPF.
using System;
using System.Reflection;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;
internal static class StopAcknowledgementProbe
{
    static int pass,fail;
    static void Check(string name,bool ok){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name);if(ok)pass++;else fail++;}
    static AcquisitionRequest Request(){var r=new AcquisitionRequest{SampleRateHz=100000,ResolutionBits=10};r.Channels.Add(new ChannelRequest{ChannelId="CH1"});return r;}
    static bool Refused(byte status,bool faulted)
    {
        var board=new HandshakeBoard();
        using(var dev=new EnfDevice(board,board,new EnfDeviceOptions{CommandTimeoutMs=20,StopRetries=1}))
        {
            dev.Open();dev.Configure(Request());dev.Start();
            if(faulted) typeof(EnfDevice).GetMethod("FireError",BindingFlags.NonPublic|BindingFlags.Instance).Invoke(dev,new object[]{"injected",null});
            dev.LastFinals=new EnfSessionFinals{Valid=true,Produced=17,Sent=17};board.StopStatus=status;
            bool refused=false;string message="";try{dev.Stop();}catch(InvalidOperationException ex){refused=true;message=ex.Message;}
            bool ok=refused && message.Contains("STOP refused") && message.Contains("0x"+status.ToString("X2"))
                && !dev.LastFinals.Valid && dev.State==(faulted?DeviceState.Faulted:DeviceState.Idle);
            board.StopStatus=EnfProtocol.StOk;return ok;
        }
    }
    static bool Success(bool empty)
    {
        var board=new HandshakeBoard();using(var dev=new EnfDevice(board,board,new EnfDeviceOptions{CommandTimeoutMs=20,StopRetries=1}))
        {
            dev.Open();dev.Configure(Request());dev.Start();board.EmptyStopAck=empty;
            try{dev.Stop();}catch(Exception){return false;}
            return dev.State==DeviceState.Idle && (empty ? !dev.LastFinals.Valid
                : dev.LastFinals.Valid && dev.LastFinals.Produced==440000u
                    && dev.LastFinals.Sent==439000u && dev.LastFinals.Dropped==1000u);
        }
    }
    static bool Timeout()
    {
        var board=new HandshakeBoard();using(var dev=new EnfDevice(board,board,new EnfDeviceOptions{CommandTimeoutMs=20,StopRetries=1}))
        {
            dev.Open();dev.Configure(Request());dev.Start();board.SuppressStopReply=true;
            dev.LastFinals=new EnfSessionFinals{Valid=true,Produced=55};bool timed=false;
            try{dev.Stop();}catch(TimeoutException){timed=true;}
            board.SuppressStopReply=false;return timed && !dev.LastFinals.Valid && dev.State==DeviceState.Idle;
        }
    }
    static int Main()
    {
        foreach(byte status in new[]{EnfProtocol.StBadCmd,EnfProtocol.StBadLen,EnfProtocol.StParam,
            EnfProtocol.StOrder,EnfProtocol.StBusy,EnfProtocol.StOverrun,EnfProtocol.StUnsupported})
            Check("non-OK STOP 0x"+status.ToString("X2")+" is not success",Refused(status,false));
        Check("faulted session also reports rejected STOP",Refused(EnfProtocol.StBusy,true));
        Check("OK STOP publishes valid finals",Success(false));
        Check("legacy OK without counters stops host but finals unknown",Success(true));
        Check("timeout invalidates stale finals and reports failure",Timeout());
        Console.WriteLine("STOP ACKNOWLEDGEMENT: "+pass+" passed / "+fail+" failed (synthetic transport; no physical STOP proof)");return fail==0?0:1;
    }
}
