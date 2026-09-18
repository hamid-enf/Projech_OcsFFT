// =====================================================================
// ENF OcsFFT — Core / Signals / DigitalBusGenerator.cs
// ---------------------------------------------------------------------------
// Synthetic 16-line digital bus source for the digital scope (D0..D15) —
// the test-data-first stand-in until the hardware protocol exists
// (Phase 7, designed last). Four declared patterns:
//
//   * PerLinePwm — every line has its own PWM frequency + duty; disabled
//     lines stay at constant 0. The level of line k is a pure function of
//     the absolute sample index (bit-identical to PwmGenerator per line —
//     verified by self-test).
//   * Counter    — 16-bit binary counter (bus value 0..65535).
//   * WalkingOne — exactly one line high, rotating D0 -> D9.
//   * Random     — deterministic LCG bus values, seeded ("ENF").
//
// House rules: deterministic, chunk-continuous, honest (no fabricated
// levels; the random stream is seeded and reproducible). Line config is
// editable between runs; live edits while streaming apply from the next
// Generate call (documented behaviour, not a glitch).
// =====================================================================

using System;
using Enf.OcsFFT.Core.Channels;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Available synthetic bus patterns.</summary>
    public enum DigitalBusPattern
    {
        /// <summary>Per-line PWM (own frequency + duty per line).</summary>
        PerLinePwm,

        /// <summary>16-bit binary counter.</summary>
        Counter,

        /// <summary>Single rotating high line (D0 -> D15).</summary>
        WalkingOne,

        /// <summary>Seeded deterministic pseudo-random bus values.</summary>
        Random
    }

    public sealed class DigitalBusGenerator
    {
        private const uint RandomSeed = 0x454E46; // "ENF"
        private const uint LcgMultiplier = 1664525u;
        private const uint LcgIncrement = 1013904223u;

        private readonly double[] _frequencyHz = new double[ChannelCatalog.DigitalInputCount];
        private readonly double[] _duty = new double[ChannelCatalog.DigitalInputCount];
        private readonly bool[] _lineEnabled = new bool[ChannelCatalog.DigitalInputCount];
        // Cycles per sample per line = frequency / sampleRate. Precomputed
        // once per SetLine so per-sample math is bit-identical to
        // PwmGenerator (same operations in the same order).
        private readonly double[] _cyclesPerSample = new double[ChannelCatalog.DigitalInputCount];

        private long _position;
        private uint _randomState = RandomSeed;

        /// <summary>Pattern currently generated.</summary>
        public DigitalBusPattern Pattern { get; set; }

        /// <summary>Sample rate in Hz.</summary>
        public double SampleRateHz { get; private set; }

        /// <summary>Total bus words emitted so far.</summary>
        public long SamplesEmitted { get; private set; }

        public DigitalBusGenerator(double sampleRateHz, DigitalBusPattern pattern)
        {
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            SampleRateHz = sampleRateHz;
            Pattern = pattern;
            for (int line = 0; line < _frequencyHz.Length; line++)
            {
                _frequencyHz[line] = 1000;
                _duty[line] = 0.5;
                _lineEnabled[line] = true;
                _cyclesPerSample[line] = _frequencyHz[line] / SampleRateHz;
            }
        }

        /// <summary>
        /// Configure one line. Enabled lines validate exactly like
        /// PwmGenerator (frequency in (0, SampleRate/2), duty in (0,1)).
        /// Disabled lines output constant 0.
        /// </summary>
        public void SetLine(int line, bool enabled, double frequencyHz, double duty)
        {
            if (!ChannelCatalog.IsValidDigitalInput(line))
            {
                throw new ArgumentOutOfRangeException("line",
                    "Digital input index must be 0.." + (ChannelCatalog.DigitalInputCount - 1) + ".");
            }
            if (enabled)
            {
                if (frequencyHz <= 0 || frequencyHz >= SampleRateHz / 2)
                {
                    throw new ArgumentOutOfRangeException("frequencyHz",
                        "Line frequency must be > 0 and < SampleRate/2.");
                }
                if (duty <= 0 || duty >= 1)
                {
                    throw new ArgumentOutOfRangeException("duty", "Duty must be in (0,1) exclusive.");
                }
            }

            _lineEnabled[line] = enabled;
            _frequencyHz[line] = frequencyHz;
            _duty[line] = duty;
            _cyclesPerSample[line] = frequencyHz / SampleRateHz;
        }

        public bool IsLineEnabled(int line)
        {
            if (!ChannelCatalog.IsValidDigitalInput(line)) throw new ArgumentOutOfRangeException("line");
            return _lineEnabled[line];
        }

        public double LineFrequencyHz(int line)
        {
            if (!ChannelCatalog.IsValidDigitalInput(line)) throw new ArgumentOutOfRangeException("line");
            return _frequencyHz[line];
        }

        public double LineDuty(int line)
        {
            if (!ChannelCatalog.IsValidDigitalInput(line)) throw new ArgumentOutOfRangeException("line");
            return _duty[line];
        }

        /// <summary>Return to the initial state (pattern phase and random seed).</summary>
        public void Reset()
        {
            _position = 0;
            SamplesEmitted = 0;
            _randomState = RandomSeed;
        }

        /// <summary>Produce the next bus words (one uint per sample step, bits = line levels).</summary>
        public uint[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            uint[] chunk = new uint[count];

            switch (Pattern)
            {
                case DigitalBusPattern.Counter:
                    for (int i = 0; i < count; i++)
                    {
                        chunk[i] = (uint)((_position + i) & ChannelCatalog.DigitalInputMask);
                    }
                    break;

                case DigitalBusPattern.WalkingOne:
                    for (int i = 0; i < count; i++)
                    {
                        chunk[i] = 1u << (int)((_position + i) % ChannelCatalog.DigitalInputCount);
                    }
                    break;

                case DigitalBusPattern.Random:
                    for (int i = 0; i < count; i++)
                    {
                        _randomState = _randomState * LcgMultiplier + LcgIncrement;
                        chunk[i] = (_randomState >> 16) & ChannelCatalog.DigitalInputMask;
                    }
                    break;

                default:
                    for (int i = 0; i < count; i++)
                    {
                        long index = _position + i;
                        uint word = 0;
                        for (int line = 0; line < ChannelCatalog.DigitalInputCount; line++)
                        {
                            if (!_lineEnabled[line]) continue;
                            double frac = index * _cyclesPerSample[line];
                            frac -= Math.Floor(frac);
                            if (frac < _duty[line])
                            {
                                word |= 1u << line;
                            }
                        }
                        chunk[i] = word;
                    }
                    break;
            }

            _position += count;
            SamplesEmitted += count;
            return chunk;
        }
    }
}
