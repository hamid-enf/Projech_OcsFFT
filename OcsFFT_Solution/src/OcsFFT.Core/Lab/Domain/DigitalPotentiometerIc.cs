using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class DigitalPotentiometerSpecification
    {
        public string Id { get; }
        public int Codes { get; }
        public int PowerOnCode { get; }
        public double TrackOhms { get; }
        public double WiperOhms { get; }
        public double EndOhms { get; }
        public double OffOhms { get; }
        public double MinimumSupplyVolts { get; }
        public double MaximumSupplyVolts { get; }
        public double QuiescentAmps { get; }
        public double MaximumAnalogAmps { get; }
        public double MaximumTrackWatts { get; }
        public double MinimumClockHalfPeriodSeconds { get; }
        public double DataSetupSeconds { get; }
        public Provenance Provenance { get; }
        public DigitalPotentiometerSpecification(string id,int codes,int powerOnCode,double trackOhms,double wiperOhms,double endOhms,double offOhms,
            double minimumSupply,double maximumSupply,double quiescentAmps,double maximumAnalogAmps,double maximumTrackWatts,double clockHalfPeriod,double setup,Provenance provenance)
        {
            if(string.IsNullOrWhiteSpace(id)||id.Length>100||codes!=16&&codes!=32&&codes!=64&&codes!=128&&codes!=256||powerOnCode<0||powerOnCode>=codes
                ||string.IsNullOrWhiteSpace(provenance?.Reference)) throw new ArgumentException("Explicit attributed digital-pot IC specification required.");
            Bound(trackOhms,10,1e7);
            Bound(wiperOhms,.001,1e6);
            Bound(endOhms,.0001,1e5);
            Bound(offOhms,1e8,1e14);
            Bound(minimumSupply,1,10);
            Bound(maximumSupply,minimumSupply,15);
            Bound(quiescentAmps,0,.1);
            Bound(maximumAnalogAmps,1e-9,1);
            Bound(maximumTrackWatts,1e-6,10);
            Bound(clockHalfPeriod,1e-9,1);
            Bound(setup,1e-10,clockHalfPeriod);
            Id=id;
            Codes=codes;
            PowerOnCode=powerOnCode;
            TrackOhms=trackOhms;
            WiperOhms=wiperOhms;
            EndOhms=endOhms;
            OffOhms=offOhms;
            MinimumSupplyVolts=minimumSupply;
            MaximumSupplyVolts=maximumSupply;
            QuiescentAmps=quiescentAmps;
            MaximumAnalogAmps=maximumAnalogAmps;
            MaximumTrackWatts=maximumTrackWatts;
            MinimumClockHalfPeriodSeconds=clockHalfPeriod;
            DataSetupSeconds=setup;
            Provenance=provenance;
        }
        private static void Bound(double value,double minimum,double maximum)
        {
            if(!double.IsFinite(value)||value<minimum||value>maximum) throw new ArgumentException("Finite bounded digital-pot specification coefficient required.");
        }
        public static DigitalPotentiometerSpecification Educational()
        {
            return new DigitalPotentiometerSpecification("digital-pot.spi.educational",256,128,10000,75,1,1e10,2.7,5.5,5e-6,.005,.05,1e-6,1e-7,
                new Provenance(SourceKind.UserDefined,"Educational volatile digital-pot IC with explicitly defined toy SPI protocol; not compatible with any claimed manufacturer command set"));
        }
    }
    public sealed class DigitalPotentiometerPins
    {
        public double Seconds { get; }
        public double Vdd { get; }
        public double Vss { get; }
        public bool ChipSelectHigh { get; }
        public bool ClockHigh { get; }
        public bool DataHigh { get; }
        public DigitalPotentiometerPins(double seconds,double vdd,double vss,bool chipSelectHigh,bool clockHigh,bool dataHigh)
        {
            if(!double.IsFinite(seconds)||seconds<0||!double.IsFinite(vdd)||!double.IsFinite(vss)||Math.Abs(vdd)>100||Math.Abs(vss)>100)
                throw new ArgumentException("Finite bounded digital-pot supply and monotonic pin event required.");
            Seconds=seconds;
            Vdd=vdd;
            Vss=vss;
            ChipSelectHigh=chipSelectHigh;
            ClockHigh=clockHigh;
            DataHigh=dataHigh;
        }
    }
    public sealed class DigitalPotentiometerReceipt
    {
        public double Seconds { get; internal set; }
        public double Vdd { get; internal set; }
        public double Vss { get; internal set; }
        public bool ChipSelectHigh { get; internal set; }
        public bool ClockHigh { get; internal set; }
        public bool DataHigh { get; internal set; }
        public int FrameWord { get; internal set; }
        public int Code { get; internal set; }
        public bool Powered { get; internal set; }
        public bool Shutdown { get; internal set; }
        public int CapturedBits { get; internal set; }
        public bool CommandCommitted { get; internal set; }
        public string Event { get; internal set; }
    }
    public sealed class DigitalPotentiometerIc
    {
        public DigitalPotentiometerSpecification Specification { get; }
        public int Code { get; private set; }
        public bool Powered { get; private set; }
        public bool Shutdown { get; private set; }
        public int CapturedBits { get; private set; }
        public DigitalPotentiometerPins Pins { get; private set; }
        public int CommittedCommands { get; private set; }
        private int _shift;
        private double _lastClockChange=double.NegativeInfinity;
        private double _lastDataChange=double.NegativeInfinity;
        private double _selectStart=double.NegativeInfinity;
        public DigitalPotentiometerIc(DigitalPotentiometerSpecification specification)
        {
            Specification=specification??throw new ArgumentNullException(nameof(specification));
            Code=specification.PowerOnCode;
        }
        public DigitalPotentiometerReceipt Apply(DigitalPotentiometerPins next)
        {
            if(next==null||Pins!=null&&next.Seconds<=Pins.Seconds) throw new ArgumentException("Digital-pot event timestamps must strictly increase; no hidden simultaneous edge ordering.");
            double supply=next.Vdd-next.Vss;
            if(supply<0||supply>Specification.MaximumSupplyVolts) throw new ArgumentException("Supply reversal/overvoltage is outside this non-destructive IC model.");
            bool powered=supply>=Specification.MinimumSupplyVolts;
            if(supply>0&&!powered) throw new ArgumentException("Brownout region is Unknown; choose exact zero supply or an explicitly valid powered supply.");
            bool reset=powered&&!Powered;
            bool changedClock=Pins!=null&&Pins.ClockHigh!=next.ClockHigh;
            bool changedData=Pins!=null&&Pins.DataHigh!=next.DataHigh;
            bool selectFell=Pins!=null&&Pins.ChipSelectHigh&&!next.ChipSelectHigh;
            bool selectRose=Pins!=null&&!Pins.ChipSelectHigh&&next.ChipSelectHigh;
            if(reset&&(!next.ChipSelectHigh||next.ClockHigh)) throw new ArgumentException("Power-on requires deselected CS-high / clock-low idle pins.");
            int code=Code,bits=CapturedBits,shift=_shift,committedWord=0;
            bool shutdown=Shutdown,committed=false;
            string description="Idle pin event";
            if(!powered)
            {
                code=Specification.PowerOnCode;
                bits=0;
                shift=0;
                shutdown=false;
                description="Power off: volatile state lost; analog switches represented by explicit finite off resistances";
            }
            else if(reset)
            {
                code=Specification.PowerOnCode;
                bits=0;
                shift=0;
                shutdown=false;
                description="Power-on reset committed at valid idle pins";
            }
            else
            {
                if(selectFell)
                {
                    if(next.ClockHigh) throw new ArgumentException("CS may assert only with clock low.");
                    bits=0;
                    shift=0;
                    description="Frame selected";
                }
                if(changedClock&&!next.ChipSelectHigh)
                {
                    if(next.Seconds-_lastClockChange<Specification.MinimumClockHalfPeriodSeconds) throw new ArgumentException("Clock half-period violates explicit IC timing support.");
                    if(next.ClockHigh)
                    {
                        double dataAge=changedData?0:next.Seconds-_lastDataChange;
                        double selectAge=selectFell?0:next.Seconds-_selectStart;
                        if(dataAge<Specification.DataSetupSeconds||selectAge<Specification.DataSetupSeconds) throw new ArgumentException("Data or CS setup time before rising SCLK is too short.");
                        if(bits>=16) throw new ArgumentException("Frame exceeds sixteen bits; no silent truncation.");
                        shift=(shift<<1)|(next.DataHigh?1:0);
                        bits++;
                        description="Rising clock captured bit "+bits;
                    }
                }
                if(selectRose)
                {
                    if(next.ClockHigh||changedClock) throw new ArgumentException("CS release requires a prior distinct low-clock event.");
                    if(bits!=16) throw new ArgumentException("Incomplete SPI frame refused atomically; no wiper update.");
                    int command=(shift>>8)&255,data=shift&255;
                    if(command==0x11)
                    {
                        if(data>=Specification.Codes) throw new ArgumentException("Wiper code outside this IC ladder inventory.");
                        code=data;
                        description="Volatile wiper register write committed";
                    }
                    else if(command==0x20&&data==0)
                    {
                        shutdown=true;
                        description="Shutdown committed: end-to-end track remains, W contact opens";
                    }
                    else if(command==0x21&&data==0)
                    {
                        shutdown=false;
                        description="Wake committed using retained volatile wiper code";
                    }
                    else throw new ArgumentException("Unknown educational SPI command/data; no manufacturer compatibility implied.");
                    committedWord=shift;
                    committed=true;
                    bits=0;
                    shift=0;
                }
            }
            if(changedClock) _lastClockChange=next.Seconds;
            if(changedData) _lastDataChange=next.Seconds;
            if(selectFell) _selectStart=next.Seconds;
            if(reset)
            {
                _lastClockChange=next.Seconds;
                _lastDataChange=next.Seconds;
                _selectStart=double.NegativeInfinity;
            }
            Code=code;
            Powered=powered;
            Shutdown=shutdown;
            CapturedBits=bits;
            _shift=shift;
            Pins=next;
            if(committed) CommittedCommands++;
            return new DigitalPotentiometerReceipt {Seconds=next.Seconds,Vdd=next.Vdd,Vss=next.Vss,ChipSelectHigh=next.ChipSelectHigh,ClockHigh=next.ClockHigh,DataHigh=next.DataHigh,FrameWord=committed?committedWord:shift,Code=Code,Powered=Powered,Shutdown=Shutdown,CapturedBits=bits,CommandCommitted=committed,Event=description};
        }
        public DigitalPotentiometerAnalogPoint Inspect(double aVolts,double wVolts,double bVolts)
        {
            if(Pins==null) throw new ArgumentException("Apply explicit supply/logic pins before evaluating IC analog terminals.");
            return new DigitalPotentiometerAnalogPoint(this,aVolts,wVolts,bVolts);
        }
        public DigitalPotentiometerIc Clone()
        {
            return new DigitalPotentiometerIc(Specification) {
                Code=Code,Powered=Powered,Shutdown=Shutdown,CapturedBits=CapturedBits,Pins=Pins,CommittedCommands=CommittedCommands,
                _shift=_shift,_lastClockChange=_lastClockChange,_lastDataChange=_lastDataChange,_selectStart=_selectStart
            };
        }
    }
    public sealed class DigitalPotentiometerAnalogPoint
    {
        public double TapVolts { get; }
        public double AAmps { get; }
        public double WAmps { get; }
        public double BAmps { get; }
        public double VddAmps { get; }
        public double VssAmps => -VddAmps;
        public double TrackWatts { get; }
        public double ContactWatts { get; }
        public double SupplyWatts { get; }
        public double TotalWatts => TrackWatts+ContactWatts+SupplyWatts;
        public double TerminalPowerWatts { get; }
        public bool WithinDeclaredBoundaries { get; }
        public DigitalPotentiometerAnalogPoint(DigitalPotentiometerIc ic,double aVolts,double wVolts,double bVolts)
        {
            if(ic?.Pins==null) throw new ArgumentException("Explicit IC state and power pins required.");
            var s=ic.Specification;
            foreach(double volts in new[] {aVolts,wVolts,bVolts})
                if(!double.IsFinite(volts)||volts<ic.Pins.Vss||volts>ic.Pins.Vdd)
                    throw new ArgumentException("Analog terminal exceeds actual supply rails; no missing ESD/clamp/overvoltage behavior is invented.");
            double f=(double)ic.Code/(s.Codes-1);
            double upper=ic.Powered?s.EndOhms+s.TrackOhms*(1-f):s.OffOhms;
            double lower=ic.Powered?s.EndOhms+s.TrackOhms*f:s.OffOhms;
            double contact=ic.Powered&&!ic.Shutdown?s.WiperOhms:s.OffOhms;
            TapVolts=(aVolts/upper+bVolts/lower+wVolts/contact)/(1/upper+1/lower+1/contact);
            AAmps=(aVolts-TapVolts)/upper;
            BAmps=(bVolts-TapVolts)/lower;
            WAmps=(wVolts-TapVolts)/contact;
            VddAmps=ic.Powered?s.QuiescentAmps:0;
            TrackWatts=AAmps*AAmps*upper+BAmps*BAmps*lower;
            ContactWatts=WAmps*WAmps*contact;
            SupplyWatts=(ic.Pins.Vdd-ic.Pins.Vss)*VddAmps;
            TerminalPowerWatts=aVolts*AAmps+wVolts*WAmps+bVolts*BAmps+SupplyWatts;
            WithinDeclaredBoundaries=Math.Max(Math.Abs(AAmps),Math.Max(Math.Abs(WAmps),Math.Abs(BAmps)))<=s.MaximumAnalogAmps&&TrackWatts<=s.MaximumTrackWatts;
            if(!double.IsFinite(TotalWatts)||Math.Abs(TerminalPowerWatts-TotalWatts)>1e-12+1e-8*TotalWatts) throw new InvalidOperationException("IC analog plus supply terminal-power identity failed.");
        }
    }
}
