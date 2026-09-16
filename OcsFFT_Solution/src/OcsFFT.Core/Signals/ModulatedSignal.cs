// =====================================================================
// ENF OcsFFT — Core / Signals / ModulatedSignal.cs
// ---------------------------------------------------------------------------
// AM / FM modulation of a sine carrier by any ISampleSource modulator
// (tone, sweep, arbitrary table, ...). Classic stimulus signals for the
// Signal Lab: sweep the carrier, amplitude-modulate with a slow sine, etc.
//
// Phase is carried across Generate calls (chunk-continuous). The carrier
// phase wraps to keep double precision stable on long streams.
//
// Definitions (documented, not invented):
//   AM: out(t) = A · (1 + depth · m(t)) · sin(2π f t)
//       depth 0 = pure carrier; depth 1 with a ±1 modulator sweeps the
//       envelope between 0 and 2A. Negative factors invert the carrier
//       (real AM behaviour, shown as-is).
//   FM: out(t) = A · sin(φ(t)),  φ'(t) = 2π (f + deviation · m(t))
//       deviation in Hz per modulator unit; deviation 0 = pure carrier.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    public enum ModulationMode
    {
        Amplitude,
        Frequency
    }

    public sealed class ModulatedSignal : ISampleSource
    {
        private readonly double _carrierHz;
        private readonly double _amplitude;
        private readonly ISampleSource _modulator;
        private readonly double _depthOrDeviation;
        private readonly ModulationMode _mode;
        private double _phase;

        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }

        private ModulatedSignal(double sampleRateHz, double carrierHz, double amplitude,
                                ISampleSource modulator, double depthOrDeviation, ModulationMode mode)
        {
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (carrierHz <= 0 || carrierHz >= sampleRateHz / 2)
                throw new ArgumentOutOfRangeException("carrierHz", "Carrier must be > 0 and < SampleRate/2.");
            if (modulator == null) throw new ArgumentNullException("modulator");
            if (modulator.SampleRateHz != sampleRateHz)
                throw new ArgumentException("Modulator sample rate must match the carrier sample rate.");

            SampleRateHz = sampleRateHz;
            _carrierHz = carrierHz;
            _amplitude = amplitude;
            _modulator = modulator;
            _depthOrDeviation = depthOrDeviation;
            _mode = mode;
            Reset();
        }

        /// <summary>Amplitude modulation. depth 0..1 typical (0 = pure carrier).</summary>
        public static ModulatedSignal Am(double sampleRateHz, double carrierHz, double amplitude,
                                         ISampleSource modulator, double depth)
        {
            return new ModulatedSignal(sampleRateHz, carrierHz, amplitude, modulator, depth, ModulationMode.Amplitude);
        }

        /// <summary>Frequency modulation. deviation in Hz per modulator unit (0 = pure carrier).</summary>
        public static ModulatedSignal Fm(double sampleRateHz, double carrierHz, double amplitude,
                                         ISampleSource modulator, double deviationHz)
        {
            return new ModulatedSignal(sampleRateHz, carrierHz, amplitude, modulator, deviationHz, ModulationMode.Frequency);
        }

        public void Reset()
        {
            _phase = 0;
            SamplesEmitted = 0;
            _modulator.Reset();
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");

            double[] m = _modulator.Generate(count);
            // The modulator may legitimately return fewer samples than asked
            // (e.g. a non-looping arbitrary table). We modulate only what it
            // produced — never fabricate carrier samples for missing data.
            double[] chunk = new double[m.Length];
            double twoPi = 2.0 * Math.PI;
            for (int i = 0; i < m.Length; i++)
            {
                if (_mode == ModulationMode.Frequency)
                {
                    _phase += twoPi * (_carrierHz + _depthOrDeviation * m[i]) / SampleRateHz;
                }
                else
                {
                    _phase += twoPi * _carrierHz / SampleRateHz;
                }
                if (_phase >= twoPi) _phase -= twoPi * Math.Floor(_phase / twoPi);
                if (_phase < 0) _phase += twoPi;

                double envelope = _mode == ModulationMode.Amplitude
                    ? 1.0 + _depthOrDeviation * m[i]
                    : 1.0;
                chunk[i] = _amplitude * envelope * Math.Sin(_phase);
            }
            SamplesEmitted += m.Length;
            return chunk;
        }
    }
}
