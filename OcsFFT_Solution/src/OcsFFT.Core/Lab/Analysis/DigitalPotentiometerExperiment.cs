using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public static class DigitalPotentiometerProtocol
    {
        public static IReadOnlyList<DigitalPotentiometerReceipt> Command(DigitalPotentiometerIc target,byte command,byte data,double halfPeriod)
        {
            if(target?.Pins==null||!target.Powered||!target.Pins.ChipSelectHigh||target.Pins.ClockHigh||!double.IsFinite(halfPeriod)||halfPeriod<target.Specification.MinimumClockHalfPeriodSeconds||halfPeriod>1)
                throw new ArgumentException("Powered idle digital-pot IC and supported explicit clock period required.");
            var working=target.Clone();
            var events=Build(working,command,data,halfPeriod);
            foreach(var pins in events) working.Apply(pins);
            var receipts=new List<DigitalPotentiometerReceipt>();
            foreach(var pins in events) receipts.Add(target.Apply(pins));
            return receipts.AsReadOnly();
        }
        private static List<DigitalPotentiometerPins> Build(DigitalPotentiometerIc ic,byte command,byte data,double halfPeriod)
        {
            var events=new List<DigitalPotentiometerPins>();
            double t=ic.Pins.Seconds,dd=ic.Pins.Vdd,ss=ic.Pins.Vss;
            int frame=(command<<8)|data;
            bool bit=false;
            events.Add(new DigitalPotentiometerPins(t+=halfPeriod,dd,ss,false,false,false));
            for(int index=15;index>=0;index--)
            {
                bit=((frame>>index)&1)!=0;
                events.Add(new DigitalPotentiometerPins(t+=halfPeriod,dd,ss,false,false,bit));
                events.Add(new DigitalPotentiometerPins(t+=halfPeriod,dd,ss,false,true,bit));
                events.Add(new DigitalPotentiometerPins(t+=halfPeriod,dd,ss,false,false,bit));
            }
            events.Add(new DigitalPotentiometerPins(t+=halfPeriod,dd,ss,true,false,bit));
            return events;
        }
    }
    public sealed class DigitalPotentiometerLoadedPoint
    {
        public int Code { get; }
        public bool Shutdown { get; }
        public double AVolts { get; }
        public double WVolts { get; }
        public double LoadAmps { get; }
        public double SourceAmps { get; }
        public double SourceDeliveredWatts { get; }
        public double SourceResistorWatts { get; }
        public double LoadWatts { get; }
        public double PowerResidualWatts { get; }
        public DigitalPotentiometerAnalogPoint Ic { get; }
        public DigitalPotentiometerLoadedPoint(DigitalPotentiometerIc ic,double sourceVolts,double sourceOhms,double loadOhms)
        {
            if(ic?.Pins==null||!ic.Powered||!double.IsFinite(sourceVolts)||sourceVolts<ic.Pins.Vss||sourceVolts>ic.Pins.Vdd
                ||!double.IsFinite(sourceOhms)||sourceOhms<.0001||sourceOhms>1e9||!double.IsFinite(loadOhms)||loadOhms<.001||loadOhms>1e12)
                throw new ArgumentException("Powered IC and an explicit rail-safe resistor-loaded source fixture required.");
            var s=ic.Specification;
            double f=(double)ic.Code/(s.Codes-1),upper=s.EndOhms+s.TrackOhms*(1-f)+sourceOhms,lower=s.EndOhms+s.TrackOhms*f;
            double contact=ic.Shutdown?s.OffOhms:s.WiperOhms;
            double thevenin=contact+1/(1/upper+1/lower);
            double source=sourceVolts-ic.Pins.Vss;
            double w=source*lower/(upper+lower)*loadOhms/(thevenin+loadOhms);
            double tap=w+w/loadOhms*contact;
            SourceAmps=(source-tap)/upper;
            AVolts=sourceVolts-SourceAmps*sourceOhms;
            WVolts=ic.Pins.Vss+w;
            LoadAmps=w/loadOhms;
            Ic=ic.Inspect(AVolts,WVolts,ic.Pins.Vss);
            SourceResistorWatts=SourceAmps*SourceAmps*sourceOhms;
            LoadWatts=w*LoadAmps;
            SourceDeliveredWatts=source*SourceAmps+(ic.Pins.Vdd-ic.Pins.Vss)*Ic.VddAmps;
            PowerResidualWatts=SourceDeliveredWatts-SourceResistorWatts-LoadWatts-Ic.TotalWatts;
            if(Math.Abs(PowerResidualWatts)>1e-12+1e-8*Math.Abs(SourceDeliveredWatts)) throw new InvalidOperationException("Digital-pot fixture analog and supply power balance failed.");
            Code=ic.Code;
            Shutdown=ic.Shutdown;
        }
        public string Describe()
        {
            return "Actual IC code "+Code+"; shutdown "+Shutdown+"; A="+N(AVolts)+" V; loaded W="+N(WVolts)+" V; load="+N(LoadAmps)+
                " A; analog source="+N(SourceAmps)+" A; VDD quiescent="+N(Ic.VddAmps)+" A. Track/contact/supply power "+N(Ic.TrackWatts)+" / "+N(Ic.ContactWatts)+
                " / "+N(Ic.SupplyWatts)+" W; full fixture power residual="+N(PowerResidualWatts)+" W. Within declared analog current/track power boundaries="+Ic.WithinDeclaredBoundaries+
                ". Digital logic switching energy and charge injection are Unknown and omitted, not counted as zero verified losses.";
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
    public sealed class DigitalPotentiometerCodeSweep
    {
        public IReadOnlyList<DigitalPotentiometerLoadedPoint> Points { get; }
        public IReadOnlyList<DigitalPotentiometerReceipt> Receipts { get; }
        public DigitalPotentiometerIc FinalState { get; }
        public DigitalPotentiometerCodeSweep(DigitalPotentiometerSpecification specification,double supply,double sourceVolts,double sourceOhms,double loadOhms,double halfPeriod,CancellationToken cancellation=default(CancellationToken))
        {
            var ic=new DigitalPotentiometerIc(specification);
            var receipts=new List<DigitalPotentiometerReceipt> {ic.Apply(new DigitalPotentiometerPins(0,supply,0,true,false,false))};
            var points=new List<DigitalPotentiometerLoadedPoint>();
            for(int code=0;code<specification.Codes;code++)
            {
                cancellation.ThrowIfCancellationRequested();
                receipts.AddRange(DigitalPotentiometerProtocol.Command(ic,0x11,(byte)code,halfPeriod));
                points.Add(new DigitalPotentiometerLoadedPoint(ic,sourceVolts,sourceOhms,loadOhms));
            }
            Points=points.AsReadOnly();
            Receipts=receipts.AsReadOnly();
            FinalState=ic.Clone();
        }
        public string Csv()
        {
            var text=new StringBuilder("# Actual complete toy-SPI transactions followed by independent resistive DC equilibria; timestamps are logic edge times, not analog settling times.\ncode,A_V,W_V,load_A,source_A,VDD_A,track_W,contact_W,supply_W,power_residual_W,within_declared_boundaries\n");
            foreach(var p in Points)
                text.Append(p.Code).Append(',').Append(string.Join(",",new[] {p.AVolts,p.WVolts,p.LoadAmps,p.SourceAmps,p.Ic.VddAmps,p.Ic.TrackWatts,p.Ic.ContactWatts,p.Ic.SupplyWatts,p.PowerResidualWatts}.Select(N)))
                    .Append(',').Append(p.Ic.WithinDeclaredBoundaries?"true":"false").AppendLine();
            return text.ToString();
        }
        public string ProtocolCsv()
        {
            var text=new StringBuilder("time_s,VDD_V,VSS_V,CS_high,SCLK_high,SDI_high,frame_word_decimal,powered,shutdown,code,captured_bits,committed,event\n");
            foreach(var r in Receipts)
                text.Append(N(r.Seconds)).Append(',').Append(N(r.Vdd)).Append(',').Append(N(r.Vss)).Append(',').Append(r.ChipSelectHigh?"true":"false").Append(',')
                    .Append(r.ClockHigh?"true":"false").Append(',').Append(r.DataHigh?"true":"false").Append(',').Append(r.FrameWord).Append(',').Append(r.Powered?"true":"false").Append(',').Append(r.Shutdown?"true":"false").Append(',')
                    .Append(r.Code).Append(',').Append(r.CapturedBits).Append(',').Append(r.CommandCommitted?"true":"false").Append(',').Append(r.Event).AppendLine();
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
