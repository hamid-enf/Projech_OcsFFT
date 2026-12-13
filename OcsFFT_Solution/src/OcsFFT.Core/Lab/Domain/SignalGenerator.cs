using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum GeneratorWaveform { Sine, Square, Triangle, Ramp, Pulse, DC, Arbitrary }
    public enum GeneratorMode { Continuous, Burst, LinearSweep, LogSweep, AM, FM }
    public enum GeneratorLoadDisplay { HighImpedance, Into50Ohm }

    /// <summary>Mathematical waveform plus explicit lumped output and seeded
    /// noise settings, not a vendor bandwidth or RF fidelity claim. Amplitudes
    /// are Vpp; noise RMS is separately specified at open-circuit source.</summary>
    public sealed class GeneratorSettings
    {
        public GeneratorWaveform Waveform { get; }
        public GeneratorMode Mode { get; }
        public GeneratorLoadDisplay LoadDisplay { get; }
        public double FrequencyHz { get; }
        public double AmplitudeVpp { get; }
        public double OffsetVolts { get; }
        public double PhaseDegrees { get; }
        public double DutyPercent { get; }
        public double EdgePercent { get; }
        public double OutputResistance { get; }
        public double OutputCapacitanceFarads { get; }
        public double NoiseRmsVolts { get; }
        public double NoiseKnotRateHz { get; }
        public uint NoiseSeed { get; }
        public double SweepEndHz { get; }
        public double SweepSeconds { get; }
        public double ModulationHz { get; }
        public double ModulationDepth { get; }
        public double DeviationHz { get; }
        public int BurstCycles { get; }
        public bool Enabled { get; }
        public bool BondNegative { get; }
        private readonly double[] _arbitrary;
        public double[] Arbitrary { get { return (double[])_arbitrary.Clone(); } }
        [JsonIgnore] public double MaximumFrequencyHz { get { return Mode==GeneratorMode.AM ? FrequencyHz+ModulationHz : Mode==GeneratorMode.FM ? FrequencyHz+DeviationHz+ModulationHz
            : Mode==GeneratorMode.LinearSweep||Mode==GeneratorMode.LogSweep ? Math.Max(FrequencyHz,SweepEndHz) : FrequencyHz; } }
        [JsonIgnore] public double MinimumFrequencyHz { get { return Mode==GeneratorMode.LinearSweep||Mode==GeneratorMode.LogSweep
            ? Math.Min(FrequencyHz,SweepEndHz) : Mode==GeneratorMode.FM ? FrequencyHz-DeviationHz : FrequencyHz; } }
        [JsonConstructor]
        public GeneratorSettings(GeneratorWaveform waveform,GeneratorMode mode,GeneratorLoadDisplay loadDisplay,
            double frequencyHz,double amplitudeVpp,double offsetVolts,double phaseDegrees,double dutyPercent,
            double edgePercent,double outputResistance,double sweepEndHz,double sweepSeconds,double modulationHz,
            double modulationDepth,double deviationHz,int burstCycles,bool enabled,bool bondNegative,double[] arbitrary,double outputCapacitanceFarads=0,double noiseRmsVolts=0,double noiseKnotRateHz=10000,uint noiseSeed=1)
        {
            if(!Enum.IsDefined(typeof(GeneratorWaveform),waveform)||!Enum.IsDefined(typeof(GeneratorMode),mode)
                ||!Enum.IsDefined(typeof(GeneratorLoadDisplay),loadDisplay)) throw new ArgumentException("Unknown generator waveform, mode or amplitude convention.");
            foreach(double v in new[]{frequencyHz,amplitudeVpp,offsetVolts,phaseDegrees,dutyPercent,edgePercent,
                outputResistance,sweepEndHz,sweepSeconds,modulationHz,modulationDepth,deviationHz})
                if(double.IsNaN(v)||double.IsInfinity(v)) throw new ArgumentException("Generator settings must be finite.");
            if(frequencyHz<0.001||frequencyHz>1e9||sweepEndHz<.001||sweepEndHz>1e9)
                throw new ArgumentException("Ideal source frequency range is 1 mHz..1 GHz; circuit validity is checked separately.");
            if(amplitudeVpp<0||amplitudeVpp>20||Math.Abs(offsetVolts)+amplitudeVpp/2*(mode==GeneratorMode.AM?1+modulationDepth:1)
                >(loadDisplay==GeneratorLoadDisplay.Into50Ohm?5:10))
                throw new ArgumentException("Peak open-circuit source voltage must remain within ±10 V, including modulation and load-display scaling.");
            if(dutyPercent<1||dutyPercent>99||edgePercent<.1||edgePercent>Math.Min(dutyPercent,100-dutyPercent)/2)
                throw new ArgumentException("Duty must be 1..99%; edge must be 0.1%..half the shorter duty interval.");
            if(loadDisplay==GeneratorLoadDisplay.Into50Ohm&&Math.Abs(outputResistance-50)>1e-10)
                throw new ArgumentException("Into-50-ohm display requires a 50 ohm source resistance; otherwise choose High-Z.");
            if(outputResistance<1||outputResistance>1000||sweepSeconds<1e-9||sweepSeconds>1e6||modulationHz<.001||modulationHz>1e6
                ||modulationDepth<0||modulationDepth>1||deviationHz<0||burstCycles<1||burstCycles>1000000)
                throw new ArgumentException("Invalid impedance, sweep time, modulation or burst count.");
            if(mode==GeneratorMode.FM&&(deviationHz>=frequencyHz||frequencyHz+deviationHz+modulationHz>1e9))
                throw new ArgumentException("FM deviation must be below carrier frequency and keep the source at or below 1 GHz including the modulation frequency.");
            if(mode==GeneratorMode.AM&&frequencyHz+modulationHz>1e9)
                throw new ArgumentException("AM upper sideband exceeds the 1 GHz source contract.");
            if((mode==GeneratorMode.AM||mode==GeneratorMode.FM)&&waveform!=GeneratorWaveform.Sine)
                throw new ArgumentException("AM/FM currently support a sine carrier only.");
            if(waveform==GeneratorWaveform.DC&&mode!=GeneratorMode.Continuous)
                throw new ArgumentException("DC supports continuous mode only.");
            if(arbitrary==null||arbitrary.Length<2||arbitrary.Length>4096) throw new ArgumentException("Arbitrary table needs 2..4096 normalized samples.");
            foreach(double v in arbitrary) if(double.IsNaN(v)||double.IsInfinity(v)||v < -1||v>1)
                throw new ArgumentException("Arbitrary samples must be finite and normalized to −1..+1.");
            if(!double.IsFinite(outputCapacitanceFarads)||outputCapacitanceFarads<0||outputCapacitanceFarads>1e-3
                ||!double.IsFinite(noiseRmsVolts)||noiseRmsVolts<0||noiseRmsVolts>.1||!double.IsFinite(noiseKnotRateHz)||noiseKnotRateHz<.001||noiseKnotRateHz>1e6)
                throw new ArgumentException("Generator output C must be 0..1 mF, noise 0..0.1 Vrms, knot rate 1 mHz..1 MHz.");
            double headroom=(loadDisplay==GeneratorLoadDisplay.Into50Ohm?2:1)*(Math.Abs(offsetVolts)+amplitudeVpp*.5*(mode==GeneratorMode.AM?1+modulationDepth:1));
            if(headroom+noiseRmsVolts*3/Math.Sqrt(2)>10+1e-12) throw new ArgumentException("Signal plus bounded noise exceeds the ±10 V source range; reduce amplitude/offset/noise.");
            OutputCapacitanceFarads=outputCapacitanceFarads; NoiseRmsVolts=noiseRmsVolts; NoiseKnotRateHz=noiseKnotRateHz; NoiseSeed=noiseSeed;
            Waveform=waveform; Mode=mode; LoadDisplay=loadDisplay; FrequencyHz=frequencyHz; AmplitudeVpp=amplitudeVpp;
            OffsetVolts=offsetVolts; PhaseDegrees=phaseDegrees%360; DutyPercent=dutyPercent; EdgePercent=edgePercent;
            OutputResistance=outputResistance; SweepEndHz=sweepEndHz; SweepSeconds=sweepSeconds; ModulationHz=modulationHz;
            ModulationDepth=modulationDepth; DeviationHz=deviationHz; BurstCycles=burstCycles; Enabled=enabled; BondNegative=bondNegative;
            _arbitrary=(double[])arbitrary.Clone();
        }
        public static GeneratorSettings Default { get { return new GeneratorSettings(GeneratorWaveform.Sine,GeneratorMode.Continuous,
            GeneratorLoadDisplay.HighImpedance,1000,2,0,0,50,1,50,10000,.01,100,.5,100,5,false,false,new[]{-1.0,1.0}); } }
        public GeneratorSettings WithEnabled(bool enabled)
        { return new GeneratorSettings(Waveform,Mode,LoadDisplay,FrequencyHz,AmplitudeVpp,OffsetVolts,PhaseDegrees,DutyPercent,
            EdgePercent,OutputResistance,SweepEndHz,SweepSeconds,ModulationHz,ModulationDepth,DeviationHz,BurstCycles,enabled,BondNegative,_arbitrary,OutputCapacitanceFarads,NoiseRmsVolts,NoiseKnotRateHz,NoiseSeed); }
        private double Cycles(double t)
        {
            if(Mode==GeneratorMode.LinearSweep||Mode==GeneratorMode.LogSweep)
            {
                // A one-shot sweep holds the final frequency after its duration.
                double u=Math.Min(t,SweepSeconds), cycles;
                if(Mode==GeneratorMode.LinearSweep) cycles=FrequencyHz*u+(SweepEndHz-FrequencyHz)*u*u/(2*SweepSeconds);
                else cycles=GeneratorPhaseMath.IntegratedLogSweepCycles(FrequencyHz,SweepEndHz,u,SweepSeconds);
                return cycles+Math.Max(0,t-SweepSeconds)*SweepEndHz;
            }
            if(Mode==GeneratorMode.FM) return GeneratorPhaseMath.FmIntegratedCycles(FrequencyHz,DeviationHz,ModulationHz,t);
            return FrequencyHz*t;
        }
        public double SourceVolts(double timeSeconds)
        {
            return IdealSourceVolts(timeSeconds)+SimulationNoise.Volts(timeSeconds,NoiseRmsVolts,NoiseKnotRateHz,NoiseSeed);
        }
        /// <summary>Exact mathematical left side of the finite burst boundary.
        /// This is not an epsilon-time sample and never advances source state.</summary>
        internal double SourceVoltsAtBurstEndLeft()
        {
            if(Mode!=GeneratorMode.Burst) throw new InvalidOperationException("Only a finite burst has this left-side endpoint convention.");
            double age=BurstCycles/FrequencyHz;
            return IdealSourceVolts(age,true)+SimulationNoise.Volts(age,NoiseRmsVolts,NoiseKnotRateHz,NoiseSeed);
        }
        private double IdealSourceVolts(double timeSeconds,bool burstEndLeft=false)
        {
            if(double.IsNaN(timeSeconds)||double.IsInfinity(timeSeconds)||timeSeconds<0) throw new ArgumentOutOfRangeException(nameof(timeSeconds));
            double scale=LoadDisplay==GeneratorLoadDisplay.Into50Ohm?2:1;
            if(Waveform==GeneratorWaveform.DC) return scale*OffsetVolts;
            if(Mode==GeneratorMode.Burst&&!burstEndLeft&&timeSeconds>=BurstCycles/FrequencyHz) return scale*OffsetVolts;
            double cycles=(burstEndLeft?BurstCycles:Cycles(timeSeconds))+PhaseDegrees/360;
            double p=GeneratorPhaseMath.ReducedCycles(cycles,"carrier/sweep/FM integrated"), wave;
            switch(Waveform)
            {
                case GeneratorWaveform.Sine: wave=Math.Sin(2*Math.PI*p); break;
                case GeneratorWaveform.Triangle: wave=1-4*Math.Abs(p-.5); break;
                case GeneratorWaveform.Ramp:
                    // At a coincident periodic wrap the mathematical left
                    // limit is +1, not the ordinary right-continuous -1.
                    wave=burstEndLeft&&p==0?1:2*p-1;
                    break;
                case GeneratorWaveform.Square:
                case GeneratorWaveform.Pulse:
                    double duty=DutyPercent/100, edge=EdgePercent/100;
                    wave=p<edge?-1+2*p/edge:p<duty?1:p<duty+edge?1-2*(p-duty)/edge:-1; break;
                case GeneratorWaveform.Arbitrary:
                    double position=p*_arbitrary.Length; int i=(int)position; double f=position-i;
                    wave=_arbitrary[i%_arbitrary.Length]*(1-f)+_arbitrary[(i+1)%_arbitrary.Length]*f; break;
                default: wave=0; break;
            }
            double envelope=Mode==GeneratorMode.AM&&ModulationDepth>0
                ?1+ModulationDepth*GeneratorPhaseMath.Sine(GeneratorPhaseMath.ModulationCycles(ModulationHz,timeSeconds,"AM modulation")):1;
            return scale*(OffsetVolts+AmplitudeVpp*.5*envelope*wave);
        }
        /// <summary>Sampling guard, not an error estimate. Edges and the carrier
        /// need multiple steps; adaptive RF/transmission-line fidelity is absent.</summary>
        public double MaximumStepSeconds()
        {
            double f=Math.Max(MaximumFrequencyHz,(Mode==GeneratorMode.AM||Mode==GeneratorMode.FM)?ModulationHz:0);
            double h=1/(100*f);
            if(Waveform==GeneratorWaveform.Square||Waveform==GeneratorWaveform.Pulse) h=Math.Min(h,EdgePercent/100/f/8);
            if(Waveform==GeneratorWaveform.Arbitrary) h=Math.Min(h,1/(f*_arbitrary.Length*8));
            if(NoiseRmsVolts>0) h=Math.Min(h,1/(20*NoiseKnotRateHz));
            return h;
        }
    }
    public sealed class GeneratorChannel
    {
        public int Number { get; }
        public GeneratorSettings Settings { get; private set; }=GeneratorSettings.Default;
        public BreadboardContactLocation? Positive { get; private set; }
        public BreadboardContactLocation? Negative { get; private set; }
        public bool Connected { get { return Positive.HasValue&&Negative.HasValue; } }
        public GeneratorChannel(int number) { if(number<1||number>4) throw new ArgumentOutOfRangeException(nameof(number)); Number=number; }
        public void Configure(GeneratorSettings settings) { Settings=settings??throw new ArgumentNullException(nameof(settings)); }
        public void Attach(bool positive,BreadboardContactLocation? hole) { if(positive) Positive=hole; else Negative=hole; }
        public GeneratorChannel Clone() { var c=new GeneratorChannel(Number); c.Configure(Settings); c.Attach(true,Positive); c.Attach(false,Negative); return c; }
    }
    public sealed class SignalGenerator
    {
        private readonly GeneratorChannel[] _channels={new GeneratorChannel(1),new GeneratorChannel(2),new GeneratorChannel(3),new GeneratorChannel(4)};
        public IReadOnlyList<GeneratorChannel> Channels { get { return Array.AsReadOnly(_channels); } }
        public GeneratorChannel Channel(int number) { if(number<1||number>4) throw new ArgumentOutOfRangeException(nameof(number)); return _channels[number-1]; }
        public bool HasTips { get { foreach(var c in _channels) if(c.Positive.HasValue||c.Negative.HasValue) return true; return false; } }
        public bool IsOccupied(BreadboardContactLocation hole,int exceptChannel=0,bool exceptPositive=false)
        {
            foreach(var c in _channels)
            {
                if(c.Positive.HasValue&&c.Positive.Value.Equals(hole)&&!(c.Number==exceptChannel&&exceptPositive)) return true;
                if(c.Negative.HasValue&&c.Negative.Value.Equals(hole)&&!(c.Number==exceptChannel&&!exceptPositive)) return true;
            }
            return false;
        }
        public void ValidateLocations(BreadboardWorkspace boards,BreadboardSeatMap seats,DcPowerSupply supply)
        {
            var used=new HashSet<BreadboardContactLocation>();
            foreach(var c in _channels) foreach(var tip in new[]{c.Positive,c.Negative})
            {
                if(!tip.HasValue) continue; BreadboardInstance board; double x,y;
                if(!boards.TryGet(tip.Value.BoardId,out board)||!board.Definition.TryGetHolePosition(tip.Value,out x,out y)
                    ||!used.Add(tip.Value)||seats.IsOccupied(tip.Value)||boards.IsJumperHoleOccupied(tip.Value)
                    ||(supply!=null&&supply.IsOccupied(tip.Value))) throw new InvalidOperationException("Invalid or occupied generator tip: "+tip.Value);
            }
        }
        public SignalGenerator Clone() { var g=new SignalGenerator(); for(int i=0;i<4;i++) g._channels[i]=_channels[i].Clone(); return g; }
    }
}
