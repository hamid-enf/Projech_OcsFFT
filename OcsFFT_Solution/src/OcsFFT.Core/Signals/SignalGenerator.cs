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
    /// <summary>
    /// Contract for every sample producer in the workbench (synthetic
    /// sources, file replay, later hardware streams). Implementations must
    /// be deterministic where the source allows it and chunk-continuous:
    /// generating in any chunk sizes must equal one large generation.
    /// </summary>
    public interface ISampleSource
    {
        /// <summary>Sample rate in Hz.</summary>
        double SampleRateHz { get; }

        /// <summary>Total samples emitted so far.</summary>
        long SamplesEmitted { get; }

        /// <summary>Produce the next <paramref name="count"/> samples.</summary>
        double[] Generate(int count);

        /// <summary>Return to the initial state.</summary>
        void Reset();
    }

    /// <summary>Optional wire-indexed sample source for physical scope
    /// pairing. Unlike SamplesEmitted (a consumer count), these coordinates
    /// come from the acquisition device. Each read returns ONE contiguous
    /// segment and its first device sample index; it must never sew across
    /// a missing frame, staging overflow or reset. Zero read means no
    /// segment yet. The acquisition path refuses to claim a paired capture
    /// when any source cannot certify this grid.</summary>
    public interface IWireIndexedSampleSource : ISampleSource
    {
        /// <summary>Reference identity of the clock/epoch owner (the same
        /// acquisition device instance for all paired channels). Equal
        /// integer coordinates from two independent devices are not sync.</summary>
        object WireClockIdentity { get; }
        /// <summary>Reset/rewind generation of that device tap. Channels
        /// from different epochs cannot share an absolute sample origin.</summary>
        long WireEpoch { get; }
        long NextWireIndex { get; }
        bool WireIndexVerified { get; }
        double[] GenerateWireSegment(int count, out long wireStartIndex);
    }

    /// <summary>
    /// R20 (the V2 audit's S5-01 — the live-source law): a source whose
    /// stream is STILL ARRIVING. For such a source a dry Generate means
    /// "the wire has not caught up yet" — NEVER "the stream is finished".
    /// The triggered capture family asks this interface before declaring
    /// exhaustion: a live source gets a bounded wait and a re-pull (a
    /// bench scope WAITS for its post-trigger samples), while every
    /// deterministic source (file replay, the simulator, the generators)
    /// keeps the honest short-post/exhausted law untouched — they do not
    /// implement this interface and dry still means done.
    /// </summary>
    public interface ILiveSampleSource
    {
        /// <summary>Block up to <paramref name="timeoutMs"/> until new
        /// samples may have arrived. Returns true when data may now be
        /// available (a re-Generate is worthwhile), false on timeout (the
        /// caller re-checks its cancel and waits again). Callers slice
        /// their waits (TriggeredAcquisition.LiveWaitSliceMs) so a stop
        /// stays prompt — a wait is never a sleep-forever.</summary>
        bool WaitForData(int timeoutMs);
    }

    /// <summary>
    /// R251c (the zero-alloc drain law): a live source whose pull can land
    /// in a CALLER-OWNED buffer. The scope's live tick drains in FIXED-SIZE
    /// slices through one reused buffer per channel — the alternative (a
    /// fresh array per pull) put every 19 800-sample pull on the Large
    /// Object Heap (158 KB > the 85 KB threshold), ~90 LOH allocations per
    /// second at three channels, and the LOH is only reclaimed by Gen2
    /// collections: periodic 20-100 ms GC freezes, the render FPS
    /// see-sawing (the R251 board round). Implementations drain the SAME
    /// logical stream Generate serves — chunk-continuous, in order,
    /// nothing invented.
    /// </summary>
    public interface IBufferedSampleSource
    {
        /// <summary>Drain up to maxCount samples into buffer[0..return).
        /// buffer may be LONGER than maxCount (it is the caller's reused
        /// slice). Returns the number drained (0 when nothing new arrived)
        /// — a return BELOW maxCount means "the stream is momentarily
        /// drained", exactly like a short Generate.</summary>
        int GenerateInto(double[] buffer, int maxCount);

        /// <summary>Samples arrived but not yet consumed. The slice gate:
        /// the tick pulls only CERTAIN full slices (BufferedCount &gt;=
        /// slice) so a sub-slice tail waits in the buffer for the next
        /// tick, untouched — the first draft's probe drained the tail and
        /// the short-return break DROPPED it (a silent data gap; the
        /// board battery caught it). CS1061 note: this MUST live on the
        /// interface, not just the class — the scope holds the source as
        /// the interface and the gate compiles against the interface.</summary>
        int BufferedCount { get; }
    }

    /// <summary>Point-sampled waveform shapes. Square, triangle and saw
    /// are not band-limited; harmonics can alias. A zero-phase tone triangle
    /// starts at -1 and rises. An asymmetric square duty has nonzero DC;
    /// this source does not automatically compensate that component.</summary>
    public enum WaveShape
    {
        Sine,
        Square,
        Triangle,
        Sawtooth
    }

    /// <summary>A single component of a synthetic signal.</summary>
    public sealed class Tone
    {
        /// <summary>Frequency in Hz. Must be &gt; 0 and &lt; SampleRate / 2.</summary>
        public double FrequencyHz;
        /// <summary>Peak amplitude in signal units.</summary>
        public double Amplitude;
        /// <summary>Starting phase in degrees.</summary>
        public double PhaseDeg;
        /// <summary>Waveform shape (default sine).</summary>
        public WaveShape Shape;
        /// <summary>Square-wave duty cycle, 0..1 (other shapes ignore it).</summary>
        public double Duty;

        public Tone(double frequencyHz, double amplitude, double phaseDeg)
            : this(frequencyHz, amplitude, phaseDeg, WaveShape.Sine, 0.5)
        {
        }

        public Tone(double frequencyHz, double amplitude, double phaseDeg, WaveShape shape, double duty)
        {
            FrequencyHz = frequencyHz;
            Amplitude = amplitude;
            PhaseDeg = phaseDeg;
            Shape = shape;
            Duty = duty;
        }
    }

    /// <summary>
    /// Parameterized synthetic source: sum of tones + Gaussian noise + DC
    /// offset. Streaming-capable (chunk-continuous) and deterministic.
    /// </summary>
    public sealed class SignalGenerator : ISampleSource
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

        /// <summary>R222 (SL-13): the LIVE tone table — a direct handle on
        /// the engine's tones. Mutating FrequencyHz/Amplitude/PhaseDeg
        /// between ticks changes the NEXT samples (the lab's live knobs).
        /// The play timer and the knobs both run on the UI thread, so the
        /// mutation is single-threaded by construction — no locks needed.</summary>
        public Tone[] LiveTones
        {
            get { return _tones; }
        }

        /// <summary>Total samples emitted by this generator instance so far.</summary>
        public long SamplesEmitted { get; private set; }

        public SignalGenerator(double sampleRateHz, Tone[] tones, double noiseRms, double dcOffset, int seed)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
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
                    double phase = 2.0 * Math.PI * tone.FrequencyHz * t
                                   + tone.PhaseDeg * Math.PI / 180.0;
                    v += tone.Amplitude * Evaluate(tone, phase);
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
        /// <summary>
        /// Evaluate one tone sample from its phase. Phase-continuous for
        /// every shape, so chunked generation stays identical to one-shot.
        /// </summary>
        private static double Evaluate(Tone tone, double phase)
        {
            switch (tone.Shape)
            {
                case WaveShape.Square:
                    {
                        double frac = FractionOfCycle(phase);
                        double duty = tone.Duty <= 0 || tone.Duty >= 1 ? 0.5 : tone.Duty;
                        return frac < duty ? 1.0 : -1.0;
                    }
                case WaveShape.Triangle:
                    {
                        double frac = FractionOfCycle(phase);
                        return frac < 0.5 ? frac * 4.0 - 1.0 : 3.0 - frac * 4.0;
                    }
                case WaveShape.Sawtooth:
                    {
                        double frac = FractionOfCycle(phase);
                        return frac * 2.0 - 1.0;
                    }
                default:
                    return Math.Sin(phase);
            }
        }

        /// <summary>Phase expressed as a fraction of one cycle, in [0,1).</summary>
        private static double FractionOfCycle(double phase)
        {
            double frac = phase / (2.0 * Math.PI);
            frac -= Math.Floor(frac);
            if (frac < 0) frac += 1.0;
            if (frac >= 1.0) frac -= 1.0;
            return frac;
        }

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
