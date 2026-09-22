// =====================================================================
// ENF OcsFFT — Core / Signals / ModulatedSignal.cs
// ---------------------------------------------------------------------------
// The modulation family: AM / FM (unchanged since their round) and the
// R157 additions PM / FSK / BPSK / ASK — a sine carrier keyed, shifted or
// bent by ANY ISampleSource modulator (tone, sweep, arbitrary table,
// another modulated signal, ...). The competitor siggens offer modulation
// by a FIXED SHAPE LIST; ours modulate by arbitrary sub-recipes — the
// roadmap's creative angle for G1.
//
// Phase is carried across Generate calls (chunk-continuous). The carrier
// phase wraps to keep double precision stable on long streams.
//
// Definitions (documented, not invented):
//   AM:  out(t) = A · (1 + depth · m(t)) · sin(2π f t)
//        depth 0 = pure carrier; depth 1 with a ±1 modulator sweeps the
//        envelope between 0 and 2A. Negative factors invert the carrier.
//   FM:  out(t) = A · sin(φ(t)),  φ'(t) = 2π (f + deviation · m(t))
//        deviation in Hz per modulator unit; deviation 0 = pure carrier.
//   PM:  out(t) = A · sin(2π f t + radians(devDeg) · m(t))
//        phase deviation in DEGREES (the instrument convention);
//        deviation 0 = pure carrier. With a constant +1 modulator and
//        90° the output is exactly the cosine of the carrier.
//   FSK: m(t) ≥ 0 → mark frequency, m(t) < 0 → space. The phase
//        integrates the SELECTED frequency (CPFSK — phase-continuous
//        frequency shift keying, the quality implementation: the phase
//        integral never jumps at the shift).
//   BPSK: out(t) = A · sin(2π f t + (m(t) ≥ 0 ? 0 : π)) — the binary
//        phase shift keying π flip on the modulator's sign.
//   ASK: m(t) ≥ 0 → amplitude A, m(t) < 0 → A · (1 − depth).
//        depth 1 = OOK (on-off keying, the textbook 100% ASK);
//        depth 0 = the un-keyed carrier.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    public enum ModulationMode
    {
        Amplitude,
        Frequency,
        Phase,
        Fsk,
        Bpsk,
        Ask
    }

    public sealed class ModulatedSignal : ISampleSource
    {
        private readonly double _carrierHz;
        private readonly double _amplitude;
        private readonly ISampleSource _modulator;
        private readonly double _depthOrDeviation;
        private readonly double _markHz;           // FSK only
        private readonly ModulationMode _mode;
        private double _phase;

        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }

        private ModulatedSignal(double sampleRateHz, double carrierHz, double amplitude,
                                ISampleSource modulator, double depthOrDeviation,
                                ModulationMode mode, double markHz)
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
            _markHz = markHz;
            if (mode == ModulationMode.Fsk && (markHz <= 0 || markHz >= sampleRateHz / 2))
            {
                throw new ArgumentOutOfRangeException("markHz",
                    "FSK mark must be > 0 and < SampleRate/2.");
            }
            if (mode == ModulationMode.Ask && (depthOrDeviation < 0 || depthOrDeviation > 1))
            {
                throw new ArgumentOutOfRangeException("depthOrDeviation",
                    "ASK depth must be between 0 and 1.");
            }
            Reset();
        }

        /// <summary>Amplitude modulation. depth 0..1 typical (0 = pure carrier).</summary>
        public static ModulatedSignal Am(double sampleRateHz, double carrierHz, double amplitude,
                                         ISampleSource modulator, double depth)
        {
            return new ModulatedSignal(sampleRateHz, carrierHz, amplitude, modulator, depth, ModulationMode.Amplitude, 0);
        }

        /// <summary>Frequency modulation. deviation in Hz per modulator unit (0 = pure carrier).</summary>
        public static ModulatedSignal Fm(double sampleRateHz, double carrierHz, double amplitude,
                                         ISampleSource modulator, double deviationHz)
        {
            return new ModulatedSignal(sampleRateHz, carrierHz, amplitude, modulator, deviationHz, ModulationMode.Frequency, 0);
        }

        /// <summary>Phase modulation. deviationDeg in degrees per modulator unit
        /// (the instrument convention; 0 = pure carrier).</summary>
        public static ModulatedSignal Pm(double sampleRateHz, double carrierHz, double amplitude,
                                         ISampleSource modulator, double deviationDeg)
        {
            return new ModulatedSignal(sampleRateHz, carrierHz, amplitude, modulator, deviationDeg, ModulationMode.Phase, 0);
        }

        /// <summary>Continuous-phase 2-FSK: m ≥ 0 selects the mark frequency,
        /// m &lt; 0 the space (carrier) frequency. The phase never jumps.</summary>
        public static ModulatedSignal Fsk(double sampleRateHz, double spaceHz, double markHz,
                                          double amplitude, ISampleSource modulator)
        {
            return new ModulatedSignal(sampleRateHz, spaceHz, amplitude, modulator, 0, ModulationMode.Fsk, markHz);
        }

        /// <summary>Binary phase shift keying: the modulator's sign flips the
        /// carrier phase by π (m ≥ 0 → 0, m &lt; 0 → π).</summary>
        public static ModulatedSignal Bpsk(double sampleRateHz, double carrierHz, double amplitude,
                                           ISampleSource modulator)
        {
            return new ModulatedSignal(sampleRateHz, carrierHz, amplitude, modulator, 0, ModulationMode.Bpsk, 0);
        }

        /// <summary>Amplitude shift keying: m ≥ 0 → full carrier, m &lt; 0 →
        /// (1 − depth) of it. depth 1 = OOK (on-off keying).</summary>
        public static ModulatedSignal Ask(double sampleRateHz, double carrierHz, double amplitude,
                                          ISampleSource modulator, double depth)
        {
            return new ModulatedSignal(sampleRateHz, carrierHz, amplitude, modulator, depth, ModulationMode.Ask, 0);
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
                else if (_mode == ModulationMode.Fsk)
                {
                    double selected = m[i] >= 0 ? _markHz : _carrierHz;
                    _phase += twoPi * selected / SampleRateHz;
                }
                else
                {
                    _phase += twoPi * _carrierHz / SampleRateHz;
                }
                if (_phase >= twoPi) _phase -= twoPi * Math.Floor(_phase / twoPi);
                if (_phase < 0) _phase += twoPi;

                double value;
                if (_mode == ModulationMode.Amplitude)
                {
                    value = _amplitude * (1.0 + _depthOrDeviation * m[i]) * Math.Sin(_phase);
                }
                else if (_mode == ModulationMode.Phase)
                {
                    value = _amplitude * Math.Sin(_phase + _depthOrDeviation * Math.PI / 180.0 * m[i]);
                }
                else if (_mode == ModulationMode.Bpsk)
                {
                    value = _amplitude * Math.Sin(_phase + (m[i] >= 0 ? 0.0 : Math.PI));
                }
                else if (_mode == ModulationMode.Ask)
                {
                    double level = m[i] >= 0 ? 1.0 : 1.0 - _depthOrDeviation;
                    value = _amplitude * level * Math.Sin(_phase);
                }
                else
                {
                    // Frequency and Fsk: the phase already carries the story.
                    value = _amplitude * Math.Sin(_phase);
                }
                chunk[i] = value;
            }
            SamplesEmitted += m.Length;
            return chunk;
        }
    }
}
