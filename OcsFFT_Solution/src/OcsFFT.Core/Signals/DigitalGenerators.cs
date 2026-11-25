// =====================================================================
// ENF OcsFFT — Core / Signals / DigitalGenerators.cs
// ---------------------------------------------------------------------------
// Digital-side sources for the 16 output lines (and digital channel
// testing): PwmGenerator produces a 0/1 train from frequency + duty;
// PatternGenerator plays back 16-bit bus states (bitmask words).
//
// House rules as everywhere in Signals/: deterministic, chunk-continuous,
// honest exhaustion (no padded or invented levels — everything is real).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// 0/1 pulse train from frequency + duty — the digital output building
    /// block ("صفر و یک با PWMها و فرکانس‌های مختلف"). Output samples are
    /// exactly 0.0 or 1.0; the level is a pure function of the absolute
    /// sample index, so chunking cannot glitch it.
    /// </summary>
    public sealed class PwmGenerator : ISampleSource
    {
        private readonly double _frequencyHz;
        private readonly double _duty;
        private long _position;

        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }

        public PwmGenerator(double sampleRateHz, double frequencyHz, double duty)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            NumericGuard.PositiveFinite(frequencyHz, "frequencyHz");   // GPT-F10: NaN slipped past BOTH clauses of the compound range check
            if (frequencyHz <= 0 || frequencyHz >= sampleRateHz / 2)
                throw new ArgumentOutOfRangeException("frequencyHz",
                    "PWM frequency must be > 0 and < SampleRate/2.");
            if (duty <= 0 || duty >= 1)
                throw new ArgumentOutOfRangeException("duty", "Duty must be in (0,1) exclusive.");

            SampleRateHz = sampleRateHz;
            _frequencyHz = frequencyHz;
            _duty = duty;
            Reset();
        }

        public void Reset()
        {
            _position = 0;
            SamplesEmitted = 0;
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            double[] chunk = new double[count];
            double cyclesPerSample = _frequencyHz / SampleRateHz;
            for (int i = 0; i < count; i++)
            {
                double frac = (_position + i) * cyclesPerSample;
                frac -= Math.Floor(frac);
                chunk[i] = frac < _duty ? 1.0 : 0.0;
            }
            _position += count;
            SamplesEmitted += count;
            return chunk;
        }

        /// <summary>The configured duty cycle (0..1).</summary>
        public double Duty
        {
            get { return _duty; }
        }

        /// <summary>The configured frequency in Hz.</summary>
        public double FrequencyHz
        {
            get { return _frequencyHz; }
        }
    }

    /// <summary>
    /// Playback of 16-bit bus states (one uint per sample step, bits = line
    /// levels). This is the pattern player for digital outputs and the
    /// replay source for captured digital buses. The table is defensively
    /// copied; when not looping and the table is exhausted, Generate returns
    /// SHORTER arrays (the real remainder) — never fabricated levels.
    ///
    /// Not an ISampleSource: digital bus samples are uint words, not double
    /// values. Keeping the type honest beats forcing one contract.
    /// </summary>
    public sealed class PatternGenerator
    {
        private readonly uint[] _pattern;
        private readonly bool _loop;
        private long _position;

        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }

        public PatternGenerator(uint[] pattern, double sampleRateHz, bool loop)
        {
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            if (pattern == null) throw new ArgumentNullException("pattern");
            if (pattern.Length == 0) throw new ArgumentException("Pattern must contain at least one bus state.");

            _pattern = (uint[])pattern.Clone();
            _loop = loop;
            SampleRateHz = sampleRateHz;
            Reset();
        }

        public void Reset()
        {
            _position = 0;
            SamplesEmitted = 0;
        }

        /// <summary>Number of states still available before wrap/exhaustion.</summary>
        public int RemainingInPass
        {
            get
            {
                long index = _position % _pattern.Length;
                return _pattern.Length - (int)index;
            }
        }

        /// <summary>
        /// Produce the next bus states. Looping always returns exactly
        /// <paramref name="count"/>; non-looping returns the true remainder.
        /// </summary>
        public uint[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");

            int available;
            if (_loop)
            {
                available = count;
            }
            else
            {
                long remaining = _pattern.Length - _position;
                available = (int)Math.Min(count, Math.Max(0, remaining));
            }

            uint[] chunk = new uint[available];
            for (int i = 0; i < available; i++)
            {
                long index = _position + i;
                if (_loop) index %= _pattern.Length;
                chunk[i] = _pattern[index];
            }
            _position += available;
            SamplesEmitted += available;
            return chunk;
        }
    }
}
