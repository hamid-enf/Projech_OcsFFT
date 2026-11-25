// Actual parser/device with FakeEnfBoard. Synthetic protocol traffic only.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Transport;
internal static class Program
{
 static int pass,fail;
 static void Check(string n,bool ok){Console.WriteLine("["+(ok?"PASS":"FAIL")+"] "+n);if(ok)pass++;else fail++;}
 static object Board(){return Activator.CreateInstance(typeof(EnfDevice).Assembly.GetType("Enf.OcsFFT.Transport.FakeEnfBoard",true),true);}
 static IEnfDatagramSource Source(object b){return (IEnfDatagramSource)b.GetType().GetField("Source").GetValue(b);}
 static void Send(object b,byte[] d){b.GetType().GetMethod("PushData").Invoke(b,new object[]{d});}
 static AcquisitionRequest Request(int bits){var r=new AcquisitionRequest{SampleRateHz=1000000,ResolutionBits=bits};r.Channels.Add(new ChannelRequest{ChannelId="CH1"});r.Channels.Add(new ChannelRequest{ChannelId="CH2"});return r;}
 static int Per(int fmt){return fmt==EnfProtocol.FmtI8?1:(fmt==EnfProtocol.FmtMinmax32||fmt==EnfProtocol.FmtSum32)?4:2;}
 static byte[] Packet(int fmt,uint seq,bool ev=false)
 {
  var x=new List<byte>(EnfProtocol.StreamHeader(1,(ushort)((fmt<<1)|1),seq));ulong ts=1000+seq*8;for(int j=0;j<8;j++)x.Add((byte)(ts>>(8*j)));
  for(int ch=0;ch<2;ch++){int len=2*Per(fmt);x.Add((byte)ch);x.Add((byte)len);x.Add(0);for(int i=0;i<len;i++)x.Add((byte)(1+ch*8+i));}
  if(ev){x.Add(EnfProtocol.ChEvent);x.Add(1);x.Add(0);x.Add(EnfProtocol.EvOverflow);}return x.ToArray();
 }
 static int Expected(byte mode)
 {switch(mode){case EnfProtocol.TmRaw:return EnfProtocol.FmtI16;case EnfProtocol.TmSkip:return EnfProtocol.FmtI16;case EnfProtocol.TmMinmax:return EnfProtocol.FmtMinmax32;case EnfProtocol.TmAvg:return EnfProtocol.FmtAvg16;case EnfProtocol.TmRms:return EnfProtocol.FmtRms16;case EnfProtocol.TmSum:return EnfProtocol.FmtSum32;default:throw new Exception();}}
 static void Matrix()
 {
  byte[] modes={EnfProtocol.TmRaw,EnfProtocol.TmMinmax,EnfProtocol.TmAvg,EnfProtocol.TmSkip,EnfProtocol.TmRms,EnfProtocol.TmSum};
  int[] formats={EnfProtocol.FmtI16,EnfProtocol.FmtI8,EnfProtocol.FmtMinmax32,EnfProtocol.FmtAvg16,EnfProtocol.FmtRms16,EnfProtocol.FmtSum32};
  foreach(byte mode in modes)foreach(int fmt in formats)
  {
   bool valid=fmt==Expected(mode)||(mode==EnfProtocol.TmRaw&&fmt==EnfProtocol.FmtI8);if(valid)continue;
   object board=Board();var frames=new List<DeviceFrame>();
   using(var d=new EnfDevice((ITransport)board,Source(board),new EnfDeviceOptions{CommandTimeoutMs=50}))
   {
    d.Open();d.Configure(Request(16),mode,(ushort)(mode==EnfProtocol.TmRaw?1:4));d.DataAvailable+=delegate(object _,DeviceDataEventArgs e){frames.Add(e.Frame);};d.Start();
    Send(board,Packet(fmt,0,true));
    string label="mode="+mode+" unexpected-format="+fmt;
    Check(label+" rejects entire packet, event and false axis",frames.Count==0&&d.SamplesEmitted==0&&d.MalformedDatagrams==1&&d.OverflowEvents==0&&d.WireAxisEstimated);
    Send(board,Packet(Expected(mode),0,true));
    Check(label+" allows valid same-sequence recovery without false certainty",frames.Count==1&&d.MalformedDatagrams==1&&d.OverflowEvents==1&&d.DseqGaps==0&&frames[0].SampleIndexEstimated);
    d.Stop();
   }
  }
 }
 static void RawChanges(int bits)
 {
  object board=Board();var frames=new List<DeviceFrame>();
  using(var d=new EnfDevice((ITransport)board,Source(board),new EnfDeviceOptions{CommandTimeoutMs=50}))
  {
   d.Open();d.Configure(Request(bits));d.DataAvailable+=delegate(object _,DeviceDataEventArgs e){frames.Add(e.Frame);};d.Start();
   Send(board,Packet(EnfProtocol.FmtI8,0));Send(board,Packet(EnfProtocol.FmtI16,1));
   Check("RAW "+bits+" keeps historical I8->I16 format switching",frames.Count==2&&frames[0].Channels[0].Analog.Length==2&&frames[1].Channels[0].Analog.Length==2&&d.MalformedDatagrams==0);
   d.Stop();
  }
 }
 static void EventsAndOtherSession()
 {
  object board=Board();var frames=new List<DeviceFrame>();
  using(var d=new EnfDevice((ITransport)board,Source(board),new EnfDeviceOptions{CommandTimeoutMs=50}))
  {
   d.Open();d.Configure(Request(16),EnfProtocol.TmAvg,4);d.DataAvailable+=delegate(object _,DeviceDataEventArgs e){frames.Add(e.Frame);};d.Start();
   var ev=new List<byte>(EnfProtocol.StreamHeader(1,(ushort)(EnfProtocol.FmtSum32<<1),0));ev.Add(EnfProtocol.ChEvent);ev.Add(1);ev.Add(0);ev.Add(EnfProtocol.EvOverflow);Send(board,ev.ToArray());
   Check("event-only packet may carry an unrelated header format",frames.Count==0&&d.MalformedDatagrams==0&&d.OverflowEvents==1&&!d.WireAxisEstimated);
   byte[] foreign=Packet(EnfProtocol.FmtI16,0);foreign[5]=2;Send(board,foreign);
   Check("unrelated SID does not poison active session",d.MalformedDatagrams==0&&!d.WireAxisEstimated);
   Send(board,Packet(EnfProtocol.FmtAvg16,1));
   Check("valid session format after events is accepted",frames.Count==1&&frames[0].FirstSampleIndex==0&&d.MalformedDatagrams==0);
   d.Stop();
  }
  var parser=new EnfStreamParser();
  Check("standalone parser retains unconstrained legacy behavior",parser.Feed(Packet(EnfProtocol.FmtSum32,0))&&parser.MalformedDatagrams==0);
 }
 static void Reconfigure()
 {
  object board=Board();var frames=new List<DeviceFrame>();
  using(var d=new EnfDevice((ITransport)board,Source(board),new EnfDeviceOptions{CommandTimeoutMs=50}))
  {
   d.Open();d.Configure(Request(16),EnfProtocol.TmAvg,4);d.DataAvailable+=delegate(object _,DeviceDataEventArgs e){frames.Add(e.Frame);};d.Start();
   Send(board,Packet(EnfProtocol.FmtI16,0));d.Stop();
   d.Configure(Request(16),EnfProtocol.TmSum,4);d.Start();Send(board,Packet(EnfProtocol.FmtSum32,0));
   Check("new START replaces mode and clears old axis uncertainty",frames.Count==1&&!frames[0].SampleIndexEstimated&&!d.WireAxisEstimated&&d.MalformedDatagrams==0);
   d.Stop();d.Configure(Request(8));d.Start();Send(board,Packet(EnfProtocol.FmtI8,0));
   Check("later RAW START is not stuck in prior SUM mode",frames.Count==2&&d.MalformedDatagrams==0&&!d.WireAxisEstimated);d.Stop();
  }
 }
 public static int Main(){Matrix();RawChanges(8);RawChanges(16);EventsAndOtherSession();Reconfigure();Console.WriteLine("ADC SESSION FORMAT: "+pass+" passed / "+fail+" failed (fake board, no hardware)");return fail==0?0:1;}
}
