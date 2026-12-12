using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public enum DcSupplyRange { Logic6V, General30V, High60V }
    public enum DcSupplyMode { Disconnected, Off, CV, CC, ReverseBlocked, Tripped }
    public enum DcSupplyTrip { None, OverVoltage, OverCurrent }

    public sealed class DcSupplySettings
    {
        public DcSupplyRange Range { get; }
        public double Voltage { get; }
        public double CurrentLimit { get; }
        public double OutputResistance { get; }
        public double OutputCapacitanceFarads { get; }
        public double NoiseRmsVolts { get; }
        public double NoiseKnotRateHz { get; }
        public uint NoiseSeed { get; }
        public double OverVoltage { get; }
        public bool Enabled { get; }
        public bool TripOnOverCurrent { get; }
        public bool BondNegativeToGround { get; }
        public double MaxVoltage { get { return Range==DcSupplyRange.Logic6V ? 6 : Range==DcSupplyRange.General30V ? 30 : 60; } }
        public double MaxCurrent { get { return Range==DcSupplyRange.High60V ? 1.5 : 3; } }
        public DcSupplySettings(DcSupplyRange range,double voltage,double currentLimit,
            double outputResistance,double overVoltage,bool enabled,bool tripOnOverCurrent,bool bondNegative,double outputCapacitanceFarads=0,double noiseRmsVolts=0,double noiseKnotRateHz=10000,uint noiseSeed=1)
        {
            if (!Enum.IsDefined(typeof(DcSupplyRange),range)) throw new ArgumentOutOfRangeException(nameof(range));
            Range=range;
            Finite(voltage); Finite(currentLimit); Finite(outputResistance); Finite(overVoltage);
            if (voltage<0 || voltage>MaxVoltage || currentLimit<=0 || currentLimit>MaxCurrent)
                throw new ArgumentException("Voltage/current exceeds the selected channel range.");
            if (outputResistance<0.001 || outputResistance>10)
                throw new ArgumentException("Output resistance must be 0.001..10 ohm.");
            if (overVoltage<=0 || overVoltage>MaxVoltage*1.1)
                throw new ArgumentException("OVP must be positive and at most 110% of the selected range.");
            Finite(outputCapacitanceFarads); Finite(noiseRmsVolts); Finite(noiseKnotRateHz);
            if(outputCapacitanceFarads<0||outputCapacitanceFarads>1||noiseRmsVolts<0||noiseRmsVolts>.1||noiseKnotRateHz<.001||noiseKnotRateHz>100000)
                throw new ArgumentException("Supply Cout must be 0..1 F, noise 0..0.1 Vrms, noise knot rate 1 mHz..100 kHz.");
            double noisePeak=noiseRmsVolts*3/Math.Sqrt(2);
            if(voltage-noisePeak<0||voltage+noisePeak>MaxVoltage)
                throw new ArgumentException("Supply setpoint plus bounded noise must stay within the single-quadrant voltage range.");
            OutputCapacitanceFarads=outputCapacitanceFarads; NoiseRmsVolts=noiseRmsVolts; NoiseKnotRateHz=noiseKnotRateHz; NoiseSeed=noiseSeed;
            Voltage=voltage; CurrentLimit=currentLimit; OutputResistance=outputResistance;
            OverVoltage=overVoltage; Enabled=enabled; TripOnOverCurrent=tripOnOverCurrent;
            BondNegativeToGround=bondNegative;
        }
        public double SetpointAt(double seconds)
        { return Voltage+SimulationNoise.Volts(seconds,NoiseRmsVolts,NoiseKnotRateHz,NoiseSeed); }
        public DcSupplySettings WithEnabled(bool enabled)
        { return new DcSupplySettings(Range,Voltage,CurrentLimit,OutputResistance,OverVoltage,enabled,TripOnOverCurrent,BondNegativeToGround,
            OutputCapacitanceFarads,NoiseRmsVolts,NoiseKnotRateHz,NoiseSeed); }
        private static void Finite(double x)
        { if(double.IsNaN(x)||double.IsInfinity(x)) throw new ArgumentException("Supply settings must be finite."); }
    }

    public sealed class DcSupplyChannel
    {
        public int Number { get; }
        public DcSupplySettings Settings { get; private set; }
        public BreadboardContactLocation? Positive { get; private set; }
        public BreadboardContactLocation? Negative { get; private set; }
        public DcSupplyTrip Trip { get; internal set; }
        public DcSupplyMode Mode { get; internal set; }
        public double MeasuredVoltage { get; internal set; }
        public double MeasuredCurrent { get; internal set; }
        public bool HasReadback { get; internal set; }
        public bool Connected { get { return Positive.HasValue&&Negative.HasValue; } }
        public DcSupplyChannel(int number)
        {
            if(number<1||number>4) throw new ArgumentOutOfRangeException(nameof(number));
            Number=number;
            Settings=new DcSupplySettings(DcSupplyRange.General30V,5,0.1,0.02,6,false,false,false);
        }
        public void Configure(DcSupplySettings settings)
        { Settings=settings??throw new ArgumentNullException(nameof(settings)); InvalidateReadback(); }
        public void Attach(bool positive,BreadboardContactLocation? location)
        { if(positive) Positive=location; else Negative=location; InvalidateReadback(); }
        public void ResetProtection() { Trip=DcSupplyTrip.None; InvalidateReadback(); }
        public void InvalidateReadback() { HasReadback=false; Mode=Connected ? DcSupplyMode.Off : DcSupplyMode.Disconnected; }
        public DcSupplyChannel Clone()
        {
            var copy=new DcSupplyChannel(Number); copy.Configure(Settings);
            copy.Attach(true,Positive); copy.Attach(false,Negative); copy.Trip=Trip;
            return copy;
        }
    }

    /// <summary>Four floating, independently regulated single-quadrant outputs.
    /// No negative terminal is earth/common unless the user explicitly bonds it.</summary>
    public sealed class DcPowerSupply
    {
        private readonly DcSupplyChannel[] _channels={new DcSupplyChannel(1),new DcSupplyChannel(2),
            new DcSupplyChannel(3),new DcSupplyChannel(4)};
        public IReadOnlyList<DcSupplyChannel> Channels { get { return Array.AsReadOnly(_channels); } }
        public DcSupplyChannel Channel(int number)
        { if(number<1||number>4) throw new ArgumentOutOfRangeException(nameof(number)); return _channels[number-1]; }
        public bool IsOccupied(BreadboardContactLocation hole,int exceptChannel=0,bool exceptPositive=false)
        {
            foreach(DcSupplyChannel channel in _channels)
            {
                if(channel.Positive.HasValue && channel.Positive.Value.Equals(hole)
                    && !(channel.Number==exceptChannel&&exceptPositive)) return true;
                if(channel.Negative.HasValue && channel.Negative.Value.Equals(hole)
                    && !(channel.Number==exceptChannel&&!exceptPositive)) return true;
            }
            return false;
        }
        public void ValidateLocations(BreadboardWorkspace boards,BreadboardSeatMap seats)
        {
            var occupied=new HashSet<BreadboardContactLocation>();
            foreach(var c in _channels)
                foreach(var tip in new[]{c.Positive,c.Negative})
                {
                    if(!tip.HasValue) continue;
                    BreadboardInstance board; double x,y;
                    if(!boards.TryGet(tip.Value.BoardId,out board)
                        ||!board.Definition.TryGetHolePosition(tip.Value,out x,out y)
                        ||!occupied.Add(tip.Value)||seats.IsOccupied(tip.Value)
                        ||boards.IsJumperHoleOccupied(tip.Value))
                        throw new InvalidOperationException("Supply tip refers to an invalid or occupied hole: "+tip.Value);
                }
        }
        public void InvalidateReadbacks() { foreach(var channel in _channels) channel.InvalidateReadback(); }
        public DcPowerSupply Clone()
        {
            var copy=new DcPowerSupply();
            for(int i=0;i<4;i++) copy._channels[i]=_channels[i].Clone();
            return copy;
        }
    }
}
