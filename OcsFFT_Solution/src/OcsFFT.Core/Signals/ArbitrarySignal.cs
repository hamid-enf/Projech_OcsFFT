// =====================================================================
// ENF OcsFFT — Core / Signals / ArbitrarySignal.cs
// ---------------------------------------------------------------------------
// Table-playback source: the heart of arbitrary waveforms AND file replay
// (a loaded capture is just a table). The table is defensively copied so
// no external mutation can corrupt a running source — data-integrity rule.
//
// NO FAKE DATA: when the table is exhausted and looping is off, Generate
// returns SHORTER arrays (the real remainder, possibly empty). It never
// pads or invents samples.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class ArbitrarySignal : ISampleSource
    {
        private readonly double[] _table;
        private readonly bool _loop;
        private long _position; // absolute read position (can exceed table when looping)

        public double SampleRateHz { get; private set; }
        public long SamplesEmitted { get; private set; }

        public ArbitrarySignal(double[] table, double sampleRateHz, bool loop)
        {
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (table == null) throw new ArgumentNullException("table");
            if (table.Length == 0) throw new ArgumentException("Arbitrary table must contain at least one sample.");

            _table = (double[])table.Clone();
            _loop = loop;
            SampleRateHz = sampleRateHz;
            Reset();
        }

        public void Reset()
        {
            _position = 0;
            SamplesEmitted = 0;
        }

        /// <summary>Samples remaining before the next wrap/exhaustion point.</summary>
        public int RemainingInPass
        {
            get
            {
                long index = _position % _table.Length;
                return _table.Length - (int)index;
            }
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");

            int available;
            if (_loop)
            {
                available = count;
            }
            else
            {
                long remaining = _table.Length - _position;
                available = (int)Math.Min(count, Math.Max(0, remaining));
            }

            double[] chunk = new double[available];
            for (int i = 0; i < available; i++)
            {
                long index = _position + i;
                if (_loop) index %= _table.Length;
                chunk[i] = _table[index];
            }
            _position += available;
            SamplesEmitted += available;
            return chunk;
        }
    }
}
