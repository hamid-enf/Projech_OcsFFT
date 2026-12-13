using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Autonomous source law in SI physical seconds. Evaluation is
    /// random-access and independent of integration count, UI ticks, scope
    /// windows, wall-clock pacing and evaluation order. All channels have an
    /// explicit common epoch, not an implicitly advanced UI oscillator.</summary>
    public sealed class GeneratorTimeline
    {
        private readonly Dictionary<int,GeneratorSettings> _channels=new Dictionary<int,GeneratorSettings>();
        public double EpochSeconds { get; }
        public IReadOnlyDictionary<int,GeneratorSettings> Channels { get; }
        public GeneratorTimeline(SignalGenerator generator,double epochSeconds=0)
        {
            if(generator==null) throw new ArgumentNullException(nameof(generator));
            if(!double.IsFinite(epochSeconds)||epochSeconds<0) throw new ArgumentException("Source epoch must be finite, nonnegative physical seconds.");
            EpochSeconds=epochSeconds;
            foreach(var channel in generator.Channels) if(channel.Connected&&channel.Settings.Enabled)
                _channels.Add(channel.Number,channel.Settings);
            Channels=new ReadOnlyDictionary<int,GeneratorSettings>(_channels);
        }
        public double SourceSeconds(double physicalSeconds)
        {
            if(!double.IsFinite(physicalSeconds)||physicalSeconds<EpochSeconds)
                throw new ArgumentException("Source evaluation precedes its epoch or uses nonfinite physical time.");
            return physicalSeconds-EpochSeconds;
        }
        public double OpenCircuitVolts(int channel,double physicalSeconds)
        {
            GeneratorSettings settings;
            if(!_channels.TryGetValue(channel,out settings)) throw new ArgumentException("No enabled, connected source channel in this timeline: "+channel);
            // SourceVolts analytically integrates sweep/FM phase and evaluates
            // seeded noise at physical time. There is no dt or drawing state.
            return settings.SourceVolts(SourceSeconds(physicalSeconds));
        }
        public Func<double,double> Drive(int channel)
        {
            if(!_channels.ContainsKey(channel)) throw new ArgumentException("Unknown source timeline channel: "+channel);
            return physicalSeconds=>OpenCircuitVolts(channel,physicalSeconds);
        }
    }
}
