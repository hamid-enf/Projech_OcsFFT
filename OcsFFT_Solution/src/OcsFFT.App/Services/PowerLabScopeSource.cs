// =====================================================================
// ENF OcsFFT — App / Services / PowerLabScopeSource.cs
// ---------------------------------------------------------------------------
// Round-28 (the owner's probe brief): the Power Lab's CH1..CH3 probes
// resample their sub-step trace to a uniform 20 kHz grid and feed it
// here — the chart-facing twin of the ScopeTapHub feed (the hub feeds
// the spectrum/analyzer sections; this ring feeds the scope WINDOW's
// _sources[], which the AUTO sweep pulls when no hardware source owns
// the channel). One ring per scope channel, newest last, bounded, no
// allocation on the hot path — the ScopeTapHub ring's shape, sized for
// a bench trace instead of a 2^18 FFT block.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Services
{
    /// <summary>Live Power Lab probe streams as scope ISampleSources.</summary>
    public static class PowerLabScopeSource
    {
        /// <summary>Trace grid rate — the same 20 kHz the hub run
        /// declares, so chart timebase and analyzer math agree.</summary>
        public const double RateHz = 20000.0;

        private const int Capacity = 1 << 16;   // 3.2 s per channel
        private static readonly Ring[] Channels = new Ring[3];

        // The Power Lab window sets this while its simulation feeds
        // (Play..Stop — Pause keeps it true: the bench is attached,
        // just not advancing). The scope's Run latches onto the ring
        // while it is set; when it clears, scope Run goes back to the
        // standard board path.
        private static volatile bool _simRunning;

        /// <summary>True while the Power Lab simulation owns a feed.</summary>
        public static bool IsLive()
        {
            return _simRunning;
        }

        /// <summary>Play/Stop hook from the Power Lab window.</summary>
        public static void SetSimRunning(bool running)
        {
            _simRunning = running;
        }

        private sealed class Ring : ISampleSource
        {
            private readonly object _gate = new object();
            private readonly double[] _buf = new double[Capacity];
            private int _read;
            private int _write;
            private int _count;
            private long _emitted;

            public double SampleRateHz { get { return RateHz; } }
            public long SamplesEmitted
            {
                get { lock (_gate) { return _emitted; } }
            }

            public void Write(double[] chunk)
            {
                if (chunk == null || chunk.Length == 0) return;
                lock (_gate)
                {
                    for (int i = 0; i < chunk.Length; i++)
                    {
                        _buf[_write] = chunk[i];
                        _write = (_write + 1) % Capacity;
                        if (_count < Capacity) _count++;
                        else _read = (_read + 1) % Capacity;  // drop oldest
                    }
                }
            }

            public double[] Generate(int count)
            {
                if (count <= 0) return new double[0];
                lock (_gate)
                {
                    int n = count < _count ? count : _count;
                    if (n <= 0) return new double[0];
                    var outv = new double[n];
                    for (int i = 0; i < n; i++)
                    {
                        outv[i] = _buf[_read];
                        _read = (_read + 1) % Capacity;
                    }
                    _count -= n;
                    _emitted += n;
                    return outv;
                }
            }

            public void Reset()
            {
                lock (_gate) { _read = 0; _write = 0; _count = 0; }
            }
        }

        /// <summary>The chart-facing source for scope channel 0..2
        /// (created on first attach); null for other channels.</summary>
        public static ISampleSource TryGet(int channel)
        {
            if (channel < 0 || channel > 2) return null;
            Ring ring = Channels[channel];
            if (ring == null)
            {
                lock (Channels)
                {
                    ring = Channels[channel];
                    if (ring == null)
                    {
                        ring = new Ring();
                        Channels[channel] = ring;
                    }
                }
            }
            return ring;
        }

        /// <summary>The Power Lab window appends one uniform-grid chunk.</summary>
        public static void Write(int channel, double[] chunk)
        {
            if (channel < 0 || channel > 2) return;
            TryGet(channel);
            Channels[channel].Write(chunk);
        }
    }
}
