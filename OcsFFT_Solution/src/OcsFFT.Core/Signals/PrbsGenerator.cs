// =====================================================================
// Enf.OcsFFT — Core / Signals / PrbsGenerator.cs
// ---------------------------------------------------------------------------
// R163 (Epoch 4.7, gap G7): PRBS — the pseudo-random binary sequence,
// PN orders over the STANDARD BERT tap table (PN3..PN25 and PN28..PN32;
// 26/27 are not in the standard table and are refused honestly — the
// scan anchor is the span "PN3–PN32").
//
// The engine is a GALOIS LFSR over the standard maximal masks
// (pinned bit-for-bit by mirror_r163.py, written BEFORE this file —
// the mirror's own first draft used the Fibonacci-parity update and
// PN3 collapsed to a 3-state cycle; the Galois form visits all
// 2^n − 1 states):
//     lsb = state & 1; state >>= 1; if (lsb) state ^= mask;
// Seed: all-ones by default (the all-zero state is absorbing — seed 0
// is refused). Output: 0.0/1.0 per bit, each bit held
// floor(samplesPerBit) samples (the PwmGenerator convention).
// The creative angle: the competitors' PRBS is a closed pattern mode;
// ours is an ISampleSource — filter it (FilteredSource, same round),
// burst it (R159), sequence it.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>A PRBS bit stream from a maximal Galois LFSR.</summary>
    public sealed class PrbsGenerator : ISampleSource
    {
        /// <summary>The standard maximal Galois masks, stage s -> bit s−1.
        /// Orders 26/27 are not in the standard BERT table (null).</summary>
        private static readonly uint[] Taps = new uint[33]
        {
            0, 0,                                    // unused 0, 1, 2
            0, 0x6, 0xC, 0x14, 0x30, 0x60, 0xB8,     // 3..8
            0x110, 0x240, 0x500, 0x829, 0x100D,      // 9..13
            0x2015, 0x6000, 0xB400, 0x12000,         // 14..17
            0x20400, 0x40031, 0x80004, 0x140000,     // 18..21
            0x300000, 0x404000, 0xE10000, 0x1080000, // 22..25
            0, 0,                                    // 26, 27: not standard
            0x9000000, 0x14000000, 0x20800003,       // 28..30
            0x48000000, 0x80200003                   // 31, 32
        };

        private readonly double _samplesPerBit;
        private readonly uint _seed;
        private readonly uint _mask;
        private uint _state;
        private long _bitsConsumed;

        /// <summary>The PN order (3..25 or 28..32).</summary>
        public int Order { get; private set; }

        /// <summary>The bit rate in Hz ((0, fs/2)).</summary>
        public double BitRateHz { get; private set; }

        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }

        public PrbsGenerator(double sampleRateHz, double bitRateHz, int order)
            : this(sampleRateHz, bitRateHz, order, (uint)((1L << order) - 1))
        {
        }

        public PrbsGenerator(double sampleRateHz, double bitRateHz, int order, uint seed)
        {
            if (sampleRateHz <= 0)
                throw new ArgumentOutOfRangeException("sampleRateHz", "The sample rate must be positive.");
            if (bitRateHz <= 0 || bitRateHz >= sampleRateHz / 2)
                throw new ArgumentOutOfRangeException("bitRateHz",
                    "The bit rate must be > 0 and < SampleRate/2.");
            if (order < 3 || order > 32 || Taps[order] == 0)
                throw new ArgumentOutOfRangeException("order",
                    "The PN order must be 3..25 or 28..32 (the standard BERT table; 26/27 are not in it).");
            if (seed == 0)
                throw new ArgumentOutOfRangeException("seed",
                    "The all-zero seed is absorbing - any nonzero seed works.");
            if (order < 32 && (seed >> order) != 0)
                throw new ArgumentOutOfRangeException("seed",
                    "The seed must fit the PN order (" + order + " bits).");

            SampleRateHz = sampleRateHz;
            BitRateHz = bitRateHz;
            Order = order;
            _samplesPerBit = sampleRateHz / bitRateHz;
            _mask = Taps[order];
            _seed = seed;
            _state = seed;
            _bitsConsumed = 0;
            SamplesEmitted = 0;
        }

        /// <summary>The bit at `index` from the ORIGINAL seed (walks the
        /// recurrence; used by tests on fresh generators).</summary>
        public bool BitAt(long index)
        {
            if (index < 0) throw new ArgumentOutOfRangeException("index");
            uint state = _seed;
            for (long i = 0; i < index; i++)
            {
                uint lsb = state & 1;
                state >>= 1;
                if (lsb != 0) state ^= _mask;
            }
            return (state & 1) == 1;
        }

        public void Reset()
        {
            _state = _seed;
            _bitsConsumed = 0;
            SamplesEmitted = 0;
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            var chunk = new double[count];
            for (int i = 0; i < count; i++)
            {
                long bitIndex = (long)Math.Floor((SamplesEmitted + i) / _samplesPerBit);
                while (_bitsConsumed < bitIndex)
                {
                    uint lsb = _state & 1;
                    _state >>= 1;
                    if (lsb != 0) _state ^= _mask;
                    _bitsConsumed++;
                }
                chunk[i] = _state & 1;
            }
            SamplesEmitted += count;
            return chunk;
        }
    }
}
