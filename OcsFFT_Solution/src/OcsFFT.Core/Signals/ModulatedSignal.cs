// =====================================================================
// ENF OcsFFT — Core / Signals / ModulatedSignal.cs
// ---------------------------------------------------------------------------
// The modulation family: AM / FM and the R157 additions PM / FSK / BPSK /
// ASK — a sine carrier keyed, shifted or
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
        private double _phase, _previousPhaseOffset;
        private bool _hasPhaseOffset, _faulted;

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
            // A child may already have advanced before failing. Keep this
            // parent faulted unless its shared child actually resets too.
            _faulted = true;
            _modulator.Reset();
            _phase = _previousPhaseOffset = 0;
            _hasPhaseOffset = false;
            SamplesEmitted = 0;
            _faulted = false;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static int Bucket(double sample, int count)
        {
            // Clamp before arithmetic/conversion: even a finite input can be
            // far outside Int32 and a cast could wrap to the wrong endpoint.
            if (sample <= -1.0) return 0;
            if (sample >= 1.0) return count - 1;
            int bucket = (int)Math.Floor((sample + 1.0) * 0.5 * count);
            return bucket < 0 ? 0 : bucket >= count ? count - 1 : bucket;
        }

        private static double Advance(double frequency, double rate, double twoPi)
        {
            // Preserve the existing arithmetic for normal rates; avoid an
            // intermediate overflow for huge but finite in-band frequencies.
            double step = twoPi * frequency / rate;
            return double.IsInfinity(step) ? (frequency / rate) * twoPi : step;
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            if (_faulted) throw new InvalidOperationException("Modulation source is faulted; reset its child and parent before reuse.");
            try
            {
                double[] m = _modulator.Generate(count);
                if (m == null || m.Length > count)
                    throw new InvalidOperationException("Modulator returned null or more samples than requested.");
                if (SamplesEmitted > long.MaxValue - m.Length)
                    throw new InvalidOperationException("Modulation sample count cannot be represented.");
                // A short child chunk is legitimate. Compute into local state:
                // an invalid later sample returns no partial output. The child
                // may already have advanced, so an exception latches a fault.
                double[] chunk = new double[m.Length];
                double twoPi = 2.0 * Math.PI;
                double phase = _phase, previousOffset = _previousPhaseOffset;
                bool hasOffset = _hasPhaseOffset;
                for (int i = 0; i < m.Length; i++)
                {
                    double sample = m[i];
                    if (!IsFinite(sample))
                        throw new InvalidOperationException("Modulator sample " + i + " is not finite.");
                    double frequency = _carrierHz;
                    if (_mode == ModulationMode.Frequency)
                    {
                        frequency = _carrierHz + _depthOrDeviation * sample;
                        if (!IsFinite(frequency) || Math.Abs(frequency) >= SampleRateHz / 2.0)
                            throw new InvalidOperationException("FM instantaneous frequency is not finite or reaches Nyquist.");
                    }
                    else if (_mode == ModulationMode.Fsk)
                        frequency = sample >= 0 ? _markHz : _carrierHz;
                    else if (_mode == ModulationMode.MultiFsk)
                        frequency = _fskTones[Bucket(sample, _fskTones.Length)];

                    phase += Advance(frequency, SampleRateHz, twoPi);
                    if (phase >= twoPi || phase < 0.0) phase -= twoPi * Math.Floor(phase / twoPi);

                    double value;
                    if (_mode == ModulationMode.Amplitude)
                        value = _amplitude == 0.0 ? 0.0 : _amplitude * (1.0 + _depthOrDeviation * sample) * Math.Sin(phase);
                    else if (_mode == ModulationMode.Phase)
                    {
                        // Scaling by pi/180 first avoids an avoidable overflow
                        // for a large finite deviation with a small sample.
                        double offset = (_depthOrDeviation * (Math.PI / 180.0)) * sample;
                        if (!IsFinite(offset)) throw new InvalidOperationException("PM phase offset is not finite.");
                        if (hasOffset)
                        {
                            // Only adjacent observed output samples define a
                            // discrete phase step. No prior sample is invented.
                            double cycles = _carrierHz / SampleRateHz + (offset - previousOffset) / twoPi;
                            if (!IsFinite(cycles) || Math.Abs(cycles) >= 0.5)
                                throw new InvalidOperationException("PM instantaneous phase step is not finite or reaches Nyquist.");
                        }
                        previousOffset = offset; hasOffset = true;
                        value = _amplitude * Math.Sin(phase + offset);
                    }
                    else if (_mode == ModulationMode.Bpsk)
                        value = _amplitude * Math.Sin(phase + (sample >= 0 ? 0.0 : Math.PI));
                    else if (_mode == ModulationMode.Ask)
                        value = _amplitude * (sample >= 0 ? 1.0 : 1.0 - _depthOrDeviation) * Math.Sin(phase);
                    else if (_mode == ModulationMode.DsbSc)
                        value = _amplitude * sample * Math.Sin(phase);
                    else if (_mode == ModulationMode.Qpsk)
                        value = _amplitude * Math.Sin(phase + Math.PI / 4.0 + Bucket(sample, 4) * Math.PI / 2.0);
                    else
                        value = _amplitude * Math.Sin(phase);
                    if (!IsFinite(value))
                        throw new InvalidOperationException("Modulation output " + i + " is not finite.");
                    chunk[i] = value;
                }
                _phase = phase; _previousPhaseOffset = previousOffset; _hasPhaseOffset = hasOffset;
                SamplesEmitted += m.Length;
                return chunk;
            }
            catch
            {
                _faulted = true;
                throw;
            }
        }

    }
}
