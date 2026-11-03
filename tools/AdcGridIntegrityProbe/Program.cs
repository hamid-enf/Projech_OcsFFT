// Real EnfDevice / parser; fake command and datagram board, no physical ADC.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;

internal static class Program
{
    private static int pass,fail;
    private static void Check(string name,bool ok)
    { Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+name); if(ok)pass++;else fail++; }
    private static object Fake()
    { return Activator.CreateInstance(typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard",true),true); }
    private static IEnfDatagramSource Source(object b)
    { return (IEnfDatagramSource)b.GetType().GetField("Source").GetValue(b); }
    private static void Send(object b, byte[] data)
    { b.GetType().GetMethod("PushData").Invoke(b,new object[]{data}); }
    private static AcquisitionRequest Request(int bits,int[] selected)
    {
        var r=new AcquisitionRequest{SampleRateHz=1000000,ResolutionBits=bits};
        foreach(int c in selected)r.Channels.Add(new ChannelRequest{ChannelId="CH"+(c+1)});
        return r;
    }
    private static byte[] Data(int fmt,int channel,int windows)
    {
        int per=fmt==EnfProtocol.FmtI8?1:(fmt==EnfProtocol.FmtMinmax32 || fmt==EnfProtocol.FmtSum32)?4:2;
        byte[] v=new byte[windows*per];
        for(int i=0;i<v.Length;i++)v[i]=(byte)(channel*32+i+1);
        return v;
    }
    private static byte[] Packet(int fmt,uint seq,int[] ids,int[] lengths)
    {
        var d=new List<byte>(EnfProtocol.StreamHeader(1,(ushort)((fmt<<1)|1),seq));
        ulong timestamp=1000UL+seq*2UL;
        for(int b=0;b<8;b++)d.Add((byte)(timestamp>>(8*b)));
        for(int k=0;k<ids.Length;k++)
        {
            byte[] p=Data(fmt,ids[k],lengths[k]);
            d.Add((byte)ids[k]);d.Add((byte)p.Length);d.Add((byte)(p.Length>>8));d.AddRange(p);
        }
        return d.ToArray();
    }
    private static int Format(byte mode,int bits)
    {
        if(mode==EnfProtocol.TmRaw) return bits==8?EnfProtocol.FmtI8:EnfProtocol.FmtI16;
        if(mode==EnfProtocol.TmMinmax)return EnfProtocol.FmtMinmax32;
        if(mode==EnfProtocol.TmAvg)return EnfProtocol.FmtAvg16;
        if(mode==EnfProtocol.TmRms)return EnfProtocol.FmtRms16;
        if(mode==EnfProtocol.TmSum)return EnfProtocol.FmtSum32;
        return EnfProtocol.FmtI16;
    }
    private static void Exercise(byte mode,int bits,int[] selected,string name)
    {
        object b=Fake();var frames=new List<DeviceFrame>();
        using(var d=new EnfDevice((ITransport)b,Source(b),new EnfDeviceOptions{CommandTimeoutMs=50}))
        {
            d.Open();d.Configure(Request(bits,selected),mode,(ushort)(mode==EnfProtocol.TmRaw?1:4));
            d.DataAvailable+=delegate(object _,DeviceDataEventArgs e){frames.Add(e.Frame);};d.Start();
            int fmt=Format(mode,bits), expected=mode==EnfProtocol.TmMinmax?4:2;
            int[] sizes=new int[selected.Length];for(int i=0;i<sizes.Length;i++)sizes[i]=2;
            Send(b,Packet(fmt,0,selected,sizes));
            bool shape=frames.Count==1 && frames[0].Channels.Count==selected.Length
                && frames[0].FirstSampleIndex==0 && !frames[0].SampleIndexEstimated
                && !d.WireAxisEstimated && d.SamplesEmitted==expected;
            for(int i=0;shape && i<selected.Length;i++)shape &= frames[0].Channels[i].Analog.Length==expected;
            Check(name+": equal legacy grid emits the complete multi-channel frame",shape);
            // A header-valid packet with a shorter second active channel used
            // to emit its prefix and silently discard the longer channel tail.
            sizes[1]=1;int malformed=d.MalformedDatagrams, before=frames.Count;
            Send(b,Packet(fmt,1,selected,sizes));
            bool rejected=frames.Count==before && d.SamplesEmitted==expected
                && d.MalformedDatagrams==malformed+1 && d.WireAxisEstimated;
            Check(name+": unequal active chunks reject whole and mark axis uncertain",rejected);
            sizes[1]=2;
            Send(b,Packet(fmt,1,selected,sizes)); // artificial exact retry, no claim that a board re-sends
            bool retry=frames.Count==before+1 && frames[frames.Count-1].FirstSampleIndex==expected
                && frames[frames.Count-1].SampleIndexEstimated && d.SamplesEmitted==2*expected && d.DseqGaps==0;
            Check(name+": corrected same-sequence frame commits without guessing certainty",retry);
            d.Stop();
        }
    }
    private static void SingleChannel()
    {
        object b=Fake();var frames=new List<DeviceFrame>();
        using(var d=new EnfDevice((ITransport)b,Source(b),new EnfDeviceOptions{CommandTimeoutMs=50}))
        {
            d.Open();d.Configure(Request(16,new[]{1}));
            d.DataAvailable+=delegate(object _,DeviceDataEventArgs e){frames.Add(e.Frame);};d.Start();
            Send(b,Packet(EnfProtocol.FmtI16,0,new[]{1},new[]{2}));
            Check("single selected CH2 remains compatible",frames.Count==1 && frames[0].Channels.Count==1 && frames[0].Channels[0].Analog.Length==2 && d.MalformedDatagrams==0);
            Send(b,Packet(EnfProtocol.FmtI16,1,new[]{1,1},new[]{1,1}));
            Check("single selected CH2 rejects duplicate chunks rather than joining them",frames.Count==1 && d.MalformedDatagrams==1 && d.WireAxisEstimated);
            d.Stop();
        }
    }
    private static void MalformedShapes()
    {
        string[] names={"missing", "duplicate", "empty"};
        int[][] ids={new[]{0},new[]{0,0,1},new[]{0,1}};
        int[][] sizes={new[]{2},new[]{2,2,2},new[]{0,0}};
        for(int q=0;q<names.Length;q++)
        {
            object b=Fake();var frames=new List<DeviceFrame>();
            using(var d=new EnfDevice((ITransport)b,Source(b),new EnfDeviceOptions{CommandTimeoutMs=50}))
            {
                d.Open();d.Configure(Request(16,new[]{0,1}));
                d.DataAvailable+=delegate(object _,DeviceDataEventArgs e){frames.Add(e.Frame);};d.Start();
                Send(b,Packet(EnfProtocol.FmtI16,0,ids[q],sizes[q]));
                Check("first "+names[q]+"-channel packet rejects atomically and marks unknown origin",
                    frames.Count==0 && d.SamplesEmitted==0 && d.MalformedDatagrams==1 && d.WireAxisEstimated);
                Send(b,Packet(EnfProtocol.FmtI16,1,new[]{0,1},new[]{2,2}));
                Check("following "+names[q]+" first-packet reject is not presented as verified index zero",
                    frames.Count==1 && frames[0].FirstSampleIndex==0 && frames[0].SampleIndexEstimated);
                d.Stop();
            }
        }
    }
    private static void UnselectedCompatibility()
    {
        object b=Fake();var frames=new List<DeviceFrame>();
        using(var d=new EnfDevice((ITransport)b,Source(b),new EnfDeviceOptions{CommandTimeoutMs=50}))
        {
            d.Open();d.Configure(Request(16,new[]{0,1}));
            d.DataAvailable+=delegate(object _,DeviceDataEventArgs e){frames.Add(e.Frame);};d.Start();
            Send(b,Packet(EnfProtocol.FmtI16,0,new[]{2,0,1},new[]{64,2,2}));
            Send(b,Packet(EnfProtocol.FmtI16,1,new[]{0,1},new[]{2,2}));
            Check("extra unselected first chunk is ignored without corrupting selected grid advance",
                frames.Count==2 && frames[0].Channels.Count==2 && frames[0].Channels[0].Analog.Length==2
                && frames[1].FirstSampleIndex==2 && !d.WireAxisEstimated && d.MalformedDatagrams==0);
            d.Stop();
        }
    }
    private static byte[] AppendOverflow(byte[] packet)
    {
        var bytes=new List<byte>(packet);
        bytes.Add(EnfProtocol.ChEvent);bytes.Add(1);bytes.Add(0);bytes.Add(EnfProtocol.EvOverflow);
        return bytes.ToArray();
    }
    private static void AtomicityAndEpoch()
    {
        object b=Fake();var frames=new List<DeviceFrame>();
        using(var d=new EnfDevice((ITransport)b,Source(b),new EnfDeviceOptions{CommandTimeoutMs=50}))
        {
            d.Open();d.Configure(Request(16,new[]{0,1}));
            d.DataAvailable+=delegate(object _,DeviceDataEventArgs e){frames.Add(e.Frame);};d.Start();
            Send(b,AppendOverflow(Packet(EnfProtocol.FmtI16,0,new[]{0,1},new[]{2,1})));
            Check("unequal packet commits neither prefix nor staged overflow event",frames.Count==0 && d.OverflowEvents==0 && d.MalformedDatagrams==1);
            Send(b,AppendOverflow(Packet(EnfProtocol.FmtI16,0,new[]{0,1},new[]{2,2})));
            Check("corrected same sequence commits both the complete grid and event",frames.Count==1 && d.OverflowEvents==1 && d.DseqGaps==0);
            d.Stop();d.Configure(Request(16,new[]{0,1}));d.Start();
            byte[] eventOnly=AppendOverflow(EnfProtocol.StreamHeader(1,0,0));
            Send(b,eventOnly);
            Check("new START clears uncertainty and allows an event without data",!d.WireAxisEstimated && d.OverflowEvents==1 && frames.Count==1);
            var onDatagram=typeof(EnfDevice).GetMethod("OnDatagram",BindingFlags.Instance|BindingFlags.NonPublic);
            bool invalidLengthSafe=true;
            try { onDatagram.Invoke(d,new object[]{new byte[2],12}); }
            catch(TargetInvocationException) { invalidLengthSafe=false; }
            Check("declared length larger than receive buffer is safely rejected",invalidLengthSafe && frames.Count==1);
            byte[] foreign=Packet(EnfProtocol.FmtI16,0,new[]{0},new[]{2});foreign[5]=2;
            Array.Resize(ref foreign,foreign.Length+1);foreign[foreign.Length-1]=0xfd;
            Send(b,foreign);
            Check("malformed other-SID packet cannot taint this session axis",!d.WireAxisEstimated);
            Send(b,Packet(EnfProtocol.FmtI16,1,new[]{0,1},new[]{2,2}));
            Check("new run's first valid grid is still verified",frames.Count==2 && !frames[1].SampleIndexEstimated && frames[1].FirstSampleIndex==0);
            d.Stop();
        }
    }
    private static void GenericCompatibility()
    {
        // A standalone parser has no START mask and keeps its historical
        // behavior; only the device-owned, armed session enforces the grid.
        var p=new EnfStreamParser();
        bool accepted=p.Feed(Packet(EnfProtocol.FmtI16,0,new[]{0},new[]{2}));
        Check("standalone parser with no session mask remains permissive",accepted && p.TotalSamples(1)==2);
        var method=typeof(EnfStreamParser).GetMethod("ConfigureLegacyGrid",BindingFlags.Instance|BindingFlags.NonPublic);
        bool cleared=method!=null;
        if(cleared)
        {
            var armed=new EnfStreamParser();method.Invoke(armed,new object[]{(byte)1,(byte)3});armed.Reset();
            cleared=armed.Feed(Packet(EnfProtocol.FmtI16,0,new[]{0},new[]{2}));
        }
        Check("parser reset removes legacy-session restrictions",cleared);
    }
    private static int RawValue(int bits,int channel,int n)
    { return bits==8 ? (n*7+channel*13)%256-128 : (n*71+channel*211)%65536-32768; }
    private static double ExpectedCode(int bits,byte mode,int channel,int outputIndex)
    {
        if(mode==EnfProtocol.TmRaw)
        {
            int value=RawValue(bits,channel,outputIndex);return bits==8?value*256.0:value;
        }
        int window=mode==EnfProtocol.TmMinmax ? outputIndex/2 : outputIndex;
        long sum=0,squares=0;int low=int.MaxValue,high=int.MinValue;
        for(int j=0;j<4;j++) {int v=RawValue(bits,channel,4*window+j);sum+=v;squares+=(long)v*v;if(v<low)low=v;if(v>high)high=v;}
        if(mode==EnfProtocol.TmMinmax)return (outputIndex&1)==0?low:high;
        if(mode==EnfProtocol.TmSkip)return RawValue(bits,channel,4*window);
        if(mode==EnfProtocol.TmAvg)return Math.Round(sum/4.0,MidpointRounding.AwayFromZero);
        if(mode==EnfProtocol.TmRms)return Math.Min(32767,Math.Round(Math.Sqrt(squares/4.0),MidpointRounding.AwayFromZero));
        return sum/4.0; // SUM retains fractional mean for the volts map
    }
    private static void FirmwareFixtures(string path)
    {
        int sessions=0;
        using(var reader=new BinaryReader(File.OpenRead(path)))
        {
            while(reader.BaseStream.Position<reader.BaseStream.Length)
            {
                int bits=reader.ReadByte();byte mode=reader.ReadByte();int mask=reader.ReadByte();
                int samples=(int)reader.ReadUInt32(), packetCount=(int)reader.ReadUInt32();
                var selected=new List<int>();for(int ch=0;ch<3;ch++)if((mask&(1<<ch))!=0)selected.Add(ch);
                object board=Fake();var frames=new List<DeviceFrame>();
                using(var d=new EnfDevice((ITransport)board,Source(board),new EnfDeviceOptions{CommandTimeoutMs=50}))
                {
                    d.Open();d.Configure(Request(bits,selected.ToArray()),mode,(ushort)(mode==EnfProtocol.TmRaw?1:4));
                    d.DataAvailable+=delegate(object _,DeviceDataEventArgs e){frames.Add(e.Frame);};d.Start();
                    for(int i=0;i<packetCount;i++) {int len=(int)reader.ReadUInt32();byte[] packet=reader.ReadBytes(len);if(packet.Length!=len)throw new EndOfStreamException();Send(board,packet);}
                    int expected=mode==EnfProtocol.TmRaw?samples:mode==EnfProtocol.TmMinmax?samples/2:samples/4;
                    int offset=0;bool ok=frames.Count>0 && d.MalformedDatagrams==0 && !d.WireAxisEstimated;
                    foreach(var frame in frames)
                    {
                        ok &= frame.FirstSampleIndex==offset && frame.Channels.Count==selected.Count && !frame.SampleIndexEstimated;
                        int count=frame.Channels[0].Analog.Length;
                        for(int c=0;c<selected.Count;c++)
                        {
                            ok &= frame.Channels[c].Analog.Length==count;
                            for(int i=0;ok && i<count;i++)
                            {
                                double code=ExpectedCode(bits,mode,selected[c],offset+i);
                                double volts=(code+32768.0)*3.3/65535.0;
                                ok &= Math.Abs(frame.Channels[c].Analog[i]-volts)<1e-11;
                            }
                        }
                        offset+=count;
                    }
                    ok &= offset==expected && d.SamplesEmitted==expected;
                    Check("portable C sender -> host legacy mode="+mode+" bits="+bits+" mask="+mask,ok);
                    d.Stop();
                }
                sessions++;
            }
        }
        Check("firmware fixture covers all 36 legacy session combinations",sessions==36);
    }
    public static int Main(string[] args)
    {
        byte[] modes={EnfProtocol.TmRaw,EnfProtocol.TmMinmax,EnfProtocol.TmAvg,EnfProtocol.TmSkip,EnfProtocol.TmRms,EnfProtocol.TmSum};
        string[] names={"RAW16","MINMAX","AVG","SKIP","RMS","SUM"};
        for(int i=0;i<modes.Length;i++)Exercise(modes[i],16,new[]{0,1},names[i]);
        Exercise(EnfProtocol.TmRaw,8,new[]{0,2},"RAW8 sparse CH1/CH3");
        Exercise(EnfProtocol.TmRaw,16,new[]{0,1,2},"RAW16 three-channel");
        SingleChannel();MalformedShapes();UnselectedCompatibility();AtomicityAndEpoch();GenericCompatibility();
        if(args.Length==1)FirmwareFixtures(args[0]);
        else if(args.Length!=0)throw new ArgumentException("expected zero or one firmware fixture");
        Console.WriteLine("ADC LEGACY GRID: "+pass+" passed / "+fail+" failed (portable C with mock engine/TX; fake host board; no hardware)");
        return fail==0?0:1;
    }
}
