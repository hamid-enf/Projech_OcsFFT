using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum ScopeCoupling { DC, AC, GND }
    public enum ScopeInputTopology { SharedCommon, IsolatedPairs }
    public enum ScopeTriggerMode { Auto, Normal, Single, Roll }
    public enum ScopeTriggerSlope { Rising, Falling }
    public sealed class ScopeChannelSettings
    {
        public bool Enabled { get; }
        public ScopeCoupling Coupling { get; }
        public int ProbeFactor { get; }
        public double VoltsPerDivision { get; }
        public double PositionVolts { get; }
        public double InputResistanceOhms { get; }
        public double InputCapacitanceFarads { get; }
        public double ReceiverNoiseRmsVolts { get; }
        public double NoiseKnotRateHz { get; }
        public uint NoiseSeed { get; }
        public double ReceiverBandwidthHz { get; }
        public int AdcBits { get; }
        public double AdcFullScaleVolts { get; }
        [JsonConstructor]
        public ScopeChannelSettings(bool enabled,ScopeCoupling coupling,int probeFactor,double voltsPerDivision,double positionVolts,double inputResistanceOhms=0,double inputCapacitanceFarads=-1,
            double receiverNoiseRmsVolts=0,double noiseKnotRateHz=10000,uint noiseSeed=1,int adcBits=0,double adcFullScaleVolts=10,double receiverBandwidthHz=0)
        {
            if(!Enum.IsDefined(typeof(ScopeCoupling),coupling)||(probeFactor!=1&&probeFactor!=10)
                ||double.IsNaN(voltsPerDivision)||double.IsInfinity(voltsPerDivision)||voltsPerDivision<.001||voltsPerDivision>100
                ||double.IsNaN(positionVolts)||double.IsInfinity(positionVolts)||Math.Abs(positionVolts)>1000)
                throw new ArgumentException("Scope: choose ×1/×10, a valid coupling, 1 mV..100 V/div and a finite position within ±1000 V.");
            if(inputResistanceOhms==0) inputResistanceOhms=probeFactor==10?10e6:1e6;
            if(inputCapacitanceFarads==-1) inputCapacitanceFarads=probeFactor==10?15e-12:100e-12;
            if(!double.IsFinite(inputResistanceOhms)||inputResistanceOhms<1||inputResistanceOhms>1e12
                ||!double.IsFinite(inputCapacitanceFarads)||inputCapacitanceFarads<0||inputCapacitanceFarads>1e-3
                ||!double.IsFinite(receiverNoiseRmsVolts)||receiverNoiseRmsVolts<0||receiverNoiseRmsVolts>1
                ||!double.IsFinite(noiseKnotRateHz)||noiseKnotRateHz<.001||noiseKnotRateHz>100000
                ||(adcBits!=0&&(adcBits<2||adcBits>24))||!double.IsFinite(adcFullScaleVolts)||adcFullScaleVolts<=0||adcFullScaleVolts>1000)
                throw new ArgumentException("Scope input R/C, receiver noise or ADC settings are outside supported finite ranges.");
            if(!double.IsFinite(receiverBandwidthHz)||receiverBandwidthHz<0||receiverBandwidthHz>1e8)
                throw new ArgumentException("Receiver bandwidth must be 0 (disabled) or a finite positive value <= 100 MHz.");
            ReceiverBandwidthHz=receiverBandwidthHz;
            InputResistanceOhms=inputResistanceOhms; InputCapacitanceFarads=inputCapacitanceFarads;
            ReceiverNoiseRmsVolts=receiverNoiseRmsVolts; NoiseKnotRateHz=noiseKnotRateHz; NoiseSeed=noiseSeed; AdcBits=adcBits; AdcFullScaleVolts=adcFullScaleVolts;
            Enabled=enabled; Coupling=coupling; ProbeFactor=probeFactor; VoltsPerDivision=voltsPerDivision; PositionVolts=positionVolts;
        }
        public ScopeChannelSettings WithDisplay(double voltsPerDivision,double positionVolts)
        { return new ScopeChannelSettings(Enabled,Coupling,ProbeFactor,voltsPerDivision,positionVolts,InputResistanceOhms,InputCapacitanceFarads,
            ReceiverNoiseRmsVolts,NoiseKnotRateHz,NoiseSeed,AdcBits,AdcFullScaleVolts,ReceiverBandwidthHz); }
        /// <summary>Front-panel vertical gain: the ADC input-referred rails
        /// follow the scale at ±4 divisions (eight divisions total), the way
        /// a hardware scope's input range tracks its V/div setting, so the
        /// quantization a trace receives is decided by the same knob that
        /// frames it. Position remains a display offset and never moves the
        /// rails. With the ADC disabled the rails field is inert.</summary>
        public ScopeChannelSettings WithVerticalScale(double voltsPerDivision,double positionVolts)
        { return new ScopeChannelSettings(Enabled,Coupling,ProbeFactor,voltsPerDivision,positionVolts,InputResistanceOhms,InputCapacitanceFarads,
            ReceiverNoiseRmsVolts,NoiseKnotRateHz,NoiseSeed,AdcBits,4*voltsPerDivision,ReceiverBandwidthHz); }
        /// <summary>Input-referred receiver noise followed by fixed ADC rails
        /// and round-to-nearest codes. This memoryless conversion follows the
        /// record-level bandwidth filter in ScopeReceiver.Process; calling it
        /// alone does not apply bandwidth. No circuit back-injection is implied.</summary>
        public double AcquireVolts(double inputVolts,double absoluteSeconds)
        {
            if(!double.IsFinite(inputVolts)) throw new ArgumentException("Nonfinite receiver input.");
            double value=inputVolts+SimulationNoise.Volts(absoluteSeconds,ReceiverNoiseRmsVolts,NoiseKnotRateHz,NoiseSeed);
            if(AdcBits==0) return value;
            double span=2*AdcFullScaleVolts,codes=(1<<AdcBits)-1;
            value=Math.Clamp(value,-AdcFullScaleVolts,AdcFullScaleVolts);
            return Math.Round((value+AdcFullScaleVolts)/span*codes,MidpointRounding.AwayFromZero)/codes*span-AdcFullScaleVolts;
        }
    }
    public sealed class ScopeAcquisitionSettings
    {
        /// <summary>Bound on one acquisition record: the 10-division window
        /// sampled at SampleRateHz may not exceed this many points.</summary>
        public const int MaximumRecordPoints=1000000;
        public double SecondsPerDivision { get; }
        public double StepSeconds { get; }
        public int TriggerChannel { get; }
        public double TriggerLevelVolts { get; }
        public ScopeTriggerSlope Slope { get; }
        public ScopeTriggerMode Mode { get; }
        public double PretriggerFraction { get; }
        public bool BondCommonToGround { get; }
        /// <summary>The scope's own acquisition grid in Hz — an instrument
        /// control independent of the solver step (a standard sample-rate
        /// axis). 0 = legacy solver-stream capture (raw accepted samples,
        /// no resampling); documents saved before this control read back 0.</summary>
        public double SampleRateHz { get; }
        [JsonConstructor]
        public ScopeAcquisitionSettings(double secondsPerDivision,double stepSeconds,int triggerChannel,double triggerLevelVolts,
            ScopeTriggerSlope slope,ScopeTriggerMode mode,double pretriggerFraction,bool bondCommonToGround,double sampleRateHz=0)
        {
            foreach(double v in new[]{secondsPerDivision,stepSeconds,triggerLevelVolts,pretriggerFraction})
                if(double.IsNaN(v)||double.IsInfinity(v)) throw new ArgumentException("Scope settings must be finite.");
            if(secondsPerDivision<1e-12||secondsPerDivision>1||stepSeconds<=0||stepSeconds>secondsPerDivision/10
                ||triggerChannel<1||triggerChannel>4||Math.Abs(triggerLevelVolts)>1000||pretriggerFraction<0||pretriggerFraction>.9
                ||!Enum.IsDefined(typeof(ScopeTriggerSlope),slope)||!Enum.IsDefined(typeof(ScopeTriggerMode),mode))
                throw new ArgumentException("Scope: numerical timebase 1 ps..1 s/div (not a bandwidth specification); at least 10 samples/div; trigger CH1–4, level ±1000 V and pretrigger 0..90%.");
            if(sampleRateHz!=0&&(double.IsNaN(sampleRateHz)||double.IsInfinity(sampleRateHz)||sampleRateHz<1||sampleRateHz>1e9))
                throw new ArgumentException("Scope: sample rate must be 0 (solver stream) or a finite 1..1,000,000,000 Hz acquisition grid.");
            if(sampleRateHz>0&&10*secondsPerDivision*sampleRateHz>MaximumRecordPoints)
                throw new ArgumentException("Scope: time/div × sample rate exceeds the "+MaximumRecordPoints
                    +"-point acquisition record; reduce time/div or the sample rate.");
            SecondsPerDivision=secondsPerDivision; StepSeconds=stepSeconds; TriggerChannel=triggerChannel; TriggerLevelVolts=triggerLevelVolts;
            Slope=slope; Mode=mode; PretriggerFraction=pretriggerFraction; BondCommonToGround=bondCommonToGround; SampleRateHz=sampleRateHz;
        }
        /// <summary>Copy with a new acquisition grid (the horizontal control
        /// never touches the solver step or the trigger).</summary>
        public ScopeAcquisitionSettings WithSampleRate(double sampleRateHz)
        { return new ScopeAcquisitionSettings(SecondsPerDivision,StepSeconds,TriggerChannel,TriggerLevelVolts,Slope,Mode,PretriggerFraction,BondCommonToGround,sampleRateHz); }
    }
    public sealed class ScopeProbeChannel
    {
        private Action _invalidate;
        internal void SetInvalidation(Action invalidate) { _invalidate=invalidate; }
        public int Number { get; }
        public ScopeChannelSettings Settings { get; private set; }=new ScopeChannelSettings(true,ScopeCoupling.DC,10,1,0);
        public BreadboardContactLocation? Tip { get; private set; }
        public BreadboardContactLocation? Ground { get; private set; }
        public ScopeProbeChannel(int number) { if(number<1||number>4) throw new ArgumentOutOfRangeException(nameof(number)); Number=number; }
        public void Configure(ScopeChannelSettings settings)
        {
            if(settings==null) throw new ArgumentNullException(nameof(settings));
            bool changed=settings.Enabled!=Settings.Enabled||settings.Coupling!=Settings.Coupling||settings.ProbeFactor!=Settings.ProbeFactor
                ||settings.InputResistanceOhms!=Settings.InputResistanceOhms||settings.InputCapacitanceFarads!=Settings.InputCapacitanceFarads
                ||settings.ReceiverNoiseRmsVolts!=Settings.ReceiverNoiseRmsVolts||settings.NoiseKnotRateHz!=Settings.NoiseKnotRateHz
                ||settings.ReceiverBandwidthHz!=Settings.ReceiverBandwidthHz||settings.NoiseSeed!=Settings.NoiseSeed||settings.AdcBits!=Settings.AdcBits;
            // The ADC rails follow the vertical gain (WithVerticalScale), so a
            // rails change is a DISPLAY-group change: it must not invalidate a
            // captured frame. Staleness is handled where it is observed — the
            // next publication re-derives receiver samples through
            // ScopeReceiver.SameFrontEnd, which still compares the rails.
            Settings=settings; if(changed) _invalidate?.Invoke();
        }
        public void Attach(bool tip,BreadboardContactLocation? hole)
        {
            bool changed=tip?!Nullable.Equals(Tip,hole):!Nullable.Equals(Ground,hole);
            if(tip) Tip=hole; else Ground=hole; if(changed) _invalidate?.Invoke();
        }
        public ScopeProbeChannel Clone() { var c=new ScopeProbeChannel(Number); c.Configure(Settings); c.Attach(true,Tip); c.Attach(false,Ground); return c; }
    }
    /// <summary>Shared BNC returns, NOT four differential/isolation amplifiers.
    /// No earth bond is inferred; a user can explicitly bond common to reference.</summary>
    public sealed class BenchOscilloscope
    {
        private readonly ScopeProbeChannel[] _channels={new ScopeProbeChannel(1),new ScopeProbeChannel(2),new ScopeProbeChannel(3),new ScopeProbeChannel(4)};
        public BenchOscilloscope() { foreach(var c in _channels) c.SetInvalidation(Invalidate); }
        public IReadOnlyList<ScopeProbeChannel> Channels { get { return Array.AsReadOnly(_channels); } }
        public ScopeInputTopology InputTopology { get; private set; }
        public void ConfigureInputTopology(ScopeInputTopology topology)
        {
            if(!Enum.IsDefined(typeof(ScopeInputTopology),topology)) throw new ArgumentException("Unknown scope input hardware topology.");
            if(topology==ScopeInputTopology.IsolatedPairs&&Settings.BondCommonToGround) throw new ArgumentException("Isolated input pairs cannot use the shared-common reference bond.");
            if(InputTopology!=topology) { InputTopology=topology; Invalidate(); }
        }
        public bool HasRequiredReturns
        {
            get
            {
                if(InputTopology==ScopeInputTopology.SharedCommon) return HasReturn;
                foreach(var channel in _channels) if(channel.Settings.Enabled&&channel.Tip.HasValue&&!channel.Ground.HasValue) return false;
                return HasReturn;
            }
        }
        public ScopeAcquisitionSettings Settings { get; private set; }=new ScopeAcquisitionSettings(.0005,.00001,1,0,ScopeTriggerSlope.Rising,ScopeTriggerMode.Roll,.2,false);
        public Enf.OcsFFT.Core.Lab.Solver.ScopeFrame LastFrame { get; private set; }
        public bool HasTips { get { foreach(var c in _channels) if(c.Tip.HasValue||c.Ground.HasValue) return true; return false; } }
        public bool HasReturn { get { if(Settings.BondCommonToGround) return true; foreach(var c in _channels) if(c.Ground.HasValue) return true; return false; } }
        public ScopeProbeChannel Channel(int number) { if(number<1||number>4) throw new ArgumentOutOfRangeException(nameof(number)); return _channels[number-1]; }
        public void Configure(ScopeAcquisitionSettings settings)
        {
            if(settings==null) throw new ArgumentNullException(nameof(settings));
            if(InputTopology==ScopeInputTopology.IsolatedPairs&&settings.BondCommonToGround) throw new ArgumentException("Isolated inputs have no shared-common bond; use an explicit wire if bonding is intended.");
            Settings=settings; Invalidate();
        }
        public bool Hold { get; private set; }
        public void SetHold(bool hold) { Hold=hold; }
        public void Accept(Enf.OcsFFT.Core.Lab.Solver.ScopeFrame frame) { LastFrame=frame??throw new ArgumentNullException(nameof(frame)); if(!frame.Ok) Hold=false; else if(Settings.Mode==ScopeTriggerMode.Single) Hold=true; }
        public void Invalidate() { LastFrame=null; Hold=false; }
        public bool IsOccupied(BreadboardContactLocation hole,int exceptChannel=0,bool exceptTip=false)
        {
            foreach(var c in _channels)
            {
                if(c.Tip.HasValue&&c.Tip.Value.Equals(hole)&&!(c.Number==exceptChannel&&exceptTip)) return true;
                if(c.Ground.HasValue&&c.Ground.Value.Equals(hole)&&!(c.Number==exceptChannel&&!exceptTip)) return true;
            }
            return false;
        }
        public void ValidateLocations(BreadboardWorkspace boards,BreadboardSeatMap seats,DcPowerSupply supply,SignalGenerator generator)
        {
            var used=new HashSet<BreadboardContactLocation>();
            foreach(var c in _channels) foreach(var tip in new[]{c.Tip,c.Ground})
            {
                if(!tip.HasValue) continue; BreadboardInstance board; double x,y;
                if(!boards.TryGet(tip.Value.BoardId,out board)||!board.Definition.TryGetHolePosition(tip.Value,out x,out y)
                    ||!used.Add(tip.Value)||seats.IsOccupied(tip.Value)||boards.IsJumperHoleOccupied(tip.Value)
                    ||(supply!=null&&supply.IsOccupied(tip.Value))||(generator!=null&&generator.IsOccupied(tip.Value)))
                    throw new InvalidOperationException("Invalid or occupied scope contact: "+tip.Value);
            }
        }
        public bool WouldJoinReturns(BreadboardContactLocation hole,int ignoredChannel,BreadboardWorkspace boards)
        {
            if(InputTopology==ScopeInputTopology.IsolatedPairs) return false;
            if(Settings.BondCommonToGround) return true;
            foreach(var c in _channels) if(c.Number!=ignoredChannel&&c.Ground.HasValue)
            {
                var other=c.Ground.Value; BreadboardInstance board;
                if(other.BoardId!=hole.BoardId||!boards.TryGet(hole.BoardId,out board)
                    ||board.ElectricalProfile.EffectiveStripId(other)!=board.ElectricalProfile.EffectiveStripId(hole)) return true;
            }
            return false;
        }
        public void FitCapturedVoltages()
        {
            if(LastFrame==null||!LastFrame.Ok) throw new InvalidOperationException("Acquire a valid frame before fitting voltages.");
            var proposed=new Dictionary<int,ScopeChannelSettings>();
            foreach(var trace in LastFrame.Traces)
            {
                if(!Channel(trace.Channel).Settings.Enabled) continue;
                var s=Channel(trace.Channel).Settings;
                // Include electrical zero: a DC supply must not be zoomed into
                // a flat line at the centre with its reference far off screen.
                var fit=ScopeVoltageDisplayRange.Fit(trace.Minimum,trace.Maximum);
                proposed.Add(trace.Channel,fit.Apply(s));
            }
            if(LastFrame.HistoryWindow!=null) foreach(var entry in LastFrame.HistoryWindow.Statistics)
            {
                if(!Channel(entry.Key).Settings.Enabled) continue;
                var settings=Channel(entry.Key).Settings;
                var fit=ScopeVoltageDisplayRange.Fit(entry.Value.MinimumVolts,entry.Value.MaximumVolts);
                proposed.Add(entry.Key,fit.Apply(settings));
            }
            foreach(var entry in proposed) Channel(entry.Key).Configure(entry.Value);
        }
        public BenchOscilloscope Clone()
        { var s=new BenchOscilloscope(); s.Configure(Settings); s.ConfigureInputTopology(InputTopology); for(int i=0;i<4;i++) { s._channels[i]=_channels[i].Clone(); s._channels[i].SetInvalidation(s.Invalidate); } return s; }
    }
}
