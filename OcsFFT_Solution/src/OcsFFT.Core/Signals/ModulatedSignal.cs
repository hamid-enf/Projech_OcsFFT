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
        Ask,
        /// <summary>R222 (SL-7): double-sideband suppressed carrier — the
        /// modulator MULTIPLIES the carrier (no carrier term survives).</summary>
        DsbSc,
        /// <summary>R222 (SL-7): N-frequency FSK — the modulator level picks
        /// one of N tones (3FSK/4FSK…), continuous phase.</summary>
        MultiFsk,
        /// <summary>R222 (SL-7): QPSK — the modulator level picks one of 4
        /// quadrants (45°/135°/225°/315°).</summary>
        Qpsk
    }

    public sealed class ModulatedSignal : ISampleSource
    {
        private readonly double _carrierHz;
        private readonly double _amplitude;
        private readonly ISampleSource _modulator;
        private readonly double _depthOrDeviation;
        private readonly double _markHz;           // FSK only
        private readonly double[] _fskTones;       // R222: MultiFsk only (N tones)
        private readonly ModulationMode _mode;
        private double _phase;

        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }

        private ModulatedSignal(double sampleRateHz, double carrierHz, double amplitude,
                                ISampleSource modulator, double depthOrDeviation,
                                ModulationMode mode, double markHz)
            : this(sampleRateHz, carrierHz, amplitude, modulator, depthOrDeviation,
                   mode, markHz, null)
        {
        }

        private ModulatedSignal(double sampleRateHz, double carrierHz, double amplitude,
                                ISampleSource modulator, double depthOrDeviation,
                                ModulationMode mode, double markHz, double[] fskTones)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            NumericGuard.PositiveFinite(carrierHz, "carrierHz");   // GPT-F10: NaN slipped past BOTH clauses of the compound range check
            if (double.IsNaN(amplitude) || double.IsInfinity(amplitude))
                throw new ArgumentOutOfRangeException("amplitude", "Carrier amplitude must be finite.");
            if (double.IsNaN(depthOrDeviation) || double.IsInfinity(depthOrDeviation))
                throw new ArgumentOutOfRangeException("depthOrDeviation", "Modulation control must be finite.");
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
            _fskTones = fskTones == null ? null : (double[])fskTones.Clone();
            if (mode == ModulationMode.MultiFsk)
            {
                if (_fskTones == null || _fskTones.Length < 2)
                {
                    throw new ArgumentOutOfRangeException("fskTones",
                        "Multi-FSK needs at least 2 tones (use FSK for 2).");
                }
                for (int i = 0; i < _fskTones.Length; i++)
                {
                    if (double.IsNaN(_fskTones[i]) || double.IsInfinity(_fskTones[i])
                        || _fskTones[i] <= 0 || _fskTones[i] >= sampleRateHz / 2)
                    {
                        throw new ArgumentOutOfRangeException("fskTones",
                            "Multi-FSK tone " + i + " must be > 0 and < SampleRate/2.");
                    }
                }
            }
            if (mode == ModulationMode.Fsk && (double.IsNaN(markHz) || double.IsInfinity(markHz)
                || markHz <= 0 || markHz >= sampleRateHz / 2))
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

        /// <summary>R222 (SL-7, the Siglent canon): double-sideband suppressed
        /// carrier — out = A·m(t)·sin(ωt). The modulator must be bipolar (a
        /// tone, not a square); the carrier term is fully suppressed.</summary>
        public static ModulatedSignal DsbSc(double sampleRateHz, double carrierHz, double amplitude,
                                            ISampleSource modulator)
        {
            return new ModulatedSignal(sampleRateHz, carrierHz, amplitude, modulator, 0, ModulationMode.DsbSc, 0);
        }

        /// <summary>R222 (SL-7): N-frequency FSK (3FSK/4FSK…). The modulator
        /// level m∈[−1,1] is quantized into N buckets; bucket k carries
        /// tones[k]. The phase never jumps.</summary>
        public static ModulatedSignal MultiFsk(double sampleRateHz, double[] tonesHz,
                                               double amplitude, ISampleSource modulator)
        {
            if (tonesHz == null) throw new ArgumentNullException("tonesHz");
            // Capture before accessing the first tone: an empty table is a
            // named argument error, and later caller edits cannot select a
            // carrier different from the owned tone table.
            double[] tones = (double[])tonesHz.Clone();
            if (tones.Length < 2)
                throw new ArgumentOutOfRangeException("tonesHz", "Multi-FSK needs at least 2 tones.");
            return new ModulatedSignal(sampleRateHz, tones[0], amplitude, modulator, 0,
                                       ModulationMode.MultiFsk, tones[0], tones);
        }

        /// <summary>R222 (SL-7): QPSK — the modulator level m∈[−1,1] picks one
        /// of 4 quadrants (45°+k·90°); the carrier phase never jumps.</summary>
        public static ModulatedSignal Qpsk(double sampleRateHz, double carrierHz, double amplitude,
                                           ISampleSource modulator)
        {
            return new ModulatedSignal(sampleRateHz, carrierHz, amplitude, modulator, 0, ModulationMode.Qpsk, 0);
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
                else if (_mode == ModulationMode.MultiFsk)
                {
                    // R222: quantize the modulator level into N buckets
                    double u = (m[i] + 1.0) * 0.5 * _fskTones.Length;
                    int bucket = (int)Math.Floor(u);
                    if (bucket < 0) bucket = 0;
                    if (bucket >= _fskTones.Length) bucket = _fskTones.Length - 1;
                    _phase += twoPi * _fskTones[bucket] / SampleRateHz;
                }
                else
                {
                    _phase += twoPi * _carrierHz / SampleRateHz;
                }
                if (_phase >= twoPi || _phase < 0.0) _phase -= twoPi * Math.Floor(_phase / twoPi);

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
                else if (_mode == ModulationMode.DsbSc)
                {
                    // R222: the modulator MULTIPLIES — no carrier survives
                    value = _amplitude * m[i] * Math.Sin(_phase);
                }
                else if (_mode == ModulationMode.Qpsk)
                {
                    // R222: 4 quadrants, 45° + k·90°
                    double u = (m[i] + 1.0) * 0.5 * 4.0;
                    int quad = (int)Math.Floor(u);
                    if (quad < 0) quad = 0;
                    if (quad > 3) quad = 3;
                    value = _amplitude * Math.Sin(_phase + Math.PI / 4.0 + quad * Math.PI / 2.0);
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
