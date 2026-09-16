// =====================================================================
// ENF OcsFFT — Core / Signals / SignalGenerator.cs
// ---------------------------------------------------------------------------
// Deterministic synthetic signal sources. This is the first brick of the
// Signal Lab (Phase 3) and the data source for the Phase 2 charting smoke
// test and benchmark harness.
//
// Design rules (per the ENF brief):
//   * TEST-DATA-FIRST: no hardware protocol exists yet and none is designed
//     until the analysis stack is verified on synthetic + file data.
//   * NO FAKE DATA: a synthetic source is a *declared* source — its
//     parameters are known exactly, so any downstream measurement can be
//     verified analytically (e.g. a 1 V sine must measure 0.7071 V RMS).
//   * DETERMINISM: same seed + same parameters => bit-identical output,
//     on every machine and every run (System.Random with an explicit seed
//     is deterministic on .NET Framework). Reproducibility is a feature.
//   * CHUNK CONTINUITY: Generate() may be called any number of times with
//     any chunk size; the result is identical to one large call — phase and
//     RNG state advance seamlessly across chunk boundaries.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>A single spectral component of a synthetic signal.</summary>
    public sealed class Tone
    {
        /// <summary>Frequency in Hz. Must be &gt; 0 and &lt; SampleRate / 2.</summary>
        public double FrequencyHz;
        /// <summary>Peak amplitude in signal units.</summary>
        public double Amplitude;
        /// <summary>Starting phase in degrees.</summary>
        public double PhaseDeg;

        public Tone(double frequencyHz, double amplitude, double phaseDeg)
        {
            FrequencyHz = frequencyHz;
            Amplitude = amplitude;
            PhaseDeg = phaseDeg;
        }
    }

    /// <summary>
    /// Parameterized synthetic source: sum of tones + Gaussian noise + DC
    /// offset. Streaming-capable (chunk-continuous) and deterministic.
    /// </summary>
    public sealed class SignalGenerator
    {
        private readonly Tone[] _tones;
        private readonly double _noiseRms;
        private readonly double _dcOffset;
        private readonly int _seed;
        private Random _rng;
        private double _phasePosition;   // samples generated so far (drives tone phase)
        private bool _noisePending;      // Box-Muller carries one spare value
        private double _spareNoise;

        /// <summary>Sample rate in Hz. All frequencies are relative to it.</summary>
        public double SampleRateHz { get; private set; }

        /// <summary>Total samples emitted by this generator instance so far.</summary>
        public long SamplesEmitted { get; private set; }

        public SignalGenerator(double sampleRateHz, Tone[] tones, double noiseRms, double dcOffset, int seed)
        {
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (noiseRms < 0) throw new ArgumentOutOfRangeException("noiseRms");
            if (tones != null)
            {
                foreach (Tone t in tones)
                {
                    if (t == null) throw new ArgumentException("Tone list contains a null entry.");
                    if (t.FrequencyHz <= 0 || t.FrequencyHz >= sampleRateHz / 2)
                    {
                        throw new ArgumentOutOfRangeException(
                            "tones", "Tone frequency must be > 0 and < SampleRate/2 (Nyquist). Got " +
                            t.FrequencyHz.ToString("0.###") + " Hz at " + sampleRateHz.ToString("0.###") + " Hz.");
                    }
                }
            }

            SampleRateHz = sampleRateHz;
            _tones = tones == null ? new Tone[0] : (Tone[])tones.Clone();
            _noiseRms = noiseRms;
            _dcOffset = dcOffset;
            _seed = seed;
            Reset();
        }

        /// <summary>Restart from the initial state (identical output will follow).</summary>
        public void Reset()
        {
            _rng = new Random(_seed);
            _phasePosition = 0;
            _noisePending = false;
            _spareNoise = 0;
            SamplesEmitted = 0;
        }

        /// <summary>
        /// Generate the next <paramref name="count"/> samples. Continuous
        /// with all previously generated samples. Returns interleaved-free
        /// plain sample array.
        /// </summary>
        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            double[] chunk = new double[count];
            for (int i = 0; i < count; i++)
            {
                double t = _phasePosition / SampleRateHz;
                double v = _dcOffset;
                for (int k = 0; k < _tones.Length; k++)
                {
                    Tone tone = _tones[k];
                    v += tone.Amplitude * Math.Sin(2.0 * Math.PI * tone.FrequencyHz * t
                                                   + tone.PhaseDeg * Math.PI / 180.0);
                }
                if (_noiseRms > 0)
                {
                    v += NextGaussian() * _noiseRms;
                }
                _phasePosition += 1;
                chunk[i] = v;
            }
            SamplesEmitted += count;
            return chunk;
        }

        /// <summary>Convenience factory: a single pure tone.</summary>
        public static SignalGenerator Sine(double sampleRateHz, double frequencyHz, double amplitude,
                                           double dcOffset, int seed)
        {
            return new SignalGenerator(sampleRateHz, new[] { new Tone(frequencyHz, amplitude, 0) }, 0, dcOffset, seed);
        }

        /// <summary>Standard smoke-test source: 1 MHz sine + broadband noise.</summary>
        public static SignalGenerator DefaultSmoke(double sampleRateHz)
        {
            return new SignalGenerator(
                sampleRateHz,
                new[] { new Tone(1_000_000, 1.0, 0) },
                noiseRms: 0.02,
                dcOffset: 0,
                seed: 0x454E46); // "ENF"
        }

        // ------------------------------------------------------------------
        // Gaussian noise via Box-Muller (polar form, no Math.Log per pair when
        // pending). Deterministic because Random is seeded.
        // ------------------------------------------------------------------
        private double NextGaussian()
        {
            if (_noisePending)
            {
                _noisePending = false;
                return _spareNoise;
            }
            double u1, u2, s;
            do
            {
                u1 = 2.0 * _rng.NextDouble() - 1.0;
                u2 = 2.0 * _rng.NextDouble() - 1.0;
                s = u1 * u1 + u2 * u2;
            }
            while (s <= 0 || s >= 1);
            double factor = Math.Sqrt(-2.0 * Math.Log(s) / s);
            _spareNoise = u2 * factor;
            _noisePending = true;
            return u1 * factor;
        }
    }
}
