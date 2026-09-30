// =====================================================================
// ENF OcsFFT — Core / Devices / DeviceStreamSource.cs
// ---------------------------------------------------------------------------
// R115 (Epoch 2, App adoption): the bridge that lets a workbench instrument
// live on the official device border. A running IAcquisitionDevice PUSHES
// frames (worker thread); the instruments PULL (ISampleSource.Generate on
// the UI tick) — this class is the honest meeting point, the same LIVE-
// STREAM contract as SerialTapSource:
//
//   * Generate returns WHAT HAS ARRIVED, up to count — possibly fewer,
//     possibly none; the next tick continues. No sample is fabricated,
//     none is duplicated;
//   * a bounded ring smooths push bursts; if the consumer cannot keep up
//     the OLDEST samples are dropped and COUNTED (OverflowDroppedSamples)
//     — never silently;
//   * first-index discontinuities in the incoming frames are counted as
//     gaps (GapCount / GapSamples) with the same semantics as the wire:
//     a gap is detected only when a LATER frame carries a higher index
//     (a tail loss stays invisible until the 2.6 end marker exists);
//   * a frame starting BELOW the expected index is overlapping data —
//     skipped whole and counted (DuplicatesSkipped), never re-fed;
//   * thread-safe: pushes and pulls may race freely.
//
// This is a LIVE source, not a deterministic one: chunk sizes vary with
// arrival (the ISampleSource contract allows this "where the source allows
// it" — deterministic replay is FileBackend's job, feeding this same class).
// =====================================================================

using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Devices
{
    /// <summary>R251c note: the interface list is LAW — the first R251c
    /// build carried GenerateInto but NOT the IBufferedSampleSource
    /// declaration, the scope's `as` cast returned null and the ENTIRE
    /// zero-alloc slice path never engaged (the board ran the old code;
    /// ENF's battery caught it with 'DeviceStreamSource IS the buffered
    /// source' FAILING). The static check pins this line now.</summary>
    public sealed class DeviceStreamSource : ISampleSource, IBufferedSampleSource, IDisposable
    {
        /// <summary>Default ring capacity: 256k samples per channel.</summary>
        public const int DefaultCapacity = 1 << 18;

        private readonly IAcquisitionDevice _device;
        private readonly string _channelId;
        private readonly double[] _ring;
        private readonly object _gate = new object();

        private long _appended;      // samples written into the ring (monotonic)
        private long _drained;       // samples removed (Generate + overflow drops)
        private long _emitted;       // samples handed out by Generate
        private long _framesReceived;
        private long _nextIndex;     // expected next FirstSampleIndex
        private bool _sawIndex;
        private int _gapCount;
        private long _gapSamples;
        private long _overflowDropped;
        private long _duplicatesSkipped;
        private double _sampleRateHz;
        private bool _disposed;

        /// <summary>Bridge one channel of a running device. The sample-rate
        /// hint is what Generate consumers see until real frames arrive.</summary>
        public DeviceStreamSource(IAcquisitionDevice device, string channelId,
            double sampleRateHz, int capacity)
        {
            if (device == null) throw new ArgumentNullException("device");
            if (string.IsNullOrEmpty(channelId))
            {
                throw new ArgumentException("Channel id is required.", "channelId");
            }
            if (!(sampleRateHz > 0))
            {
                throw new ArgumentOutOfRangeException("sampleRateHz", "Sample-rate hint must be > 0.");
            }
            if (capacity < 1)
            {
                throw new ArgumentOutOfRangeException("capacity", "Capacity must be >= 1.");
            }
            _device = device;
            _channelId = channelId;
            _ring = new double[capacity];
            _sampleRateHz = sampleRateHz;
            _device.DataAvailable += OnFrame;
        }

        public double SampleRateHz
        {
            get { lock (_gate) { return _sampleRateHz; } }
        }

        public long SamplesEmitted
        {
            get { lock (_gate) { return _emitted; } }
        }

        /// <summary>Samples arrived but not yet consumed.</summary>
        public int BufferedCount
        {
            get { lock (_gate) { return (int)(_appended - _drained); } }
        }

        public long FramesReceived
        {
            get { lock (_gate) { return _framesReceived; } }
        }

        /// <summary>Mid-stream discontinuities detected (see the class header
        /// for the exact semantics — tail losses are not detectable).</summary>
        public int GapCount
        {
            get { lock (_gate) { return _gapCount; } }
        }

        public long GapSamples
        {
            get { lock (_gate) { return _gapSamples; } }
        }

        /// <summary>Samples dropped because the consumer could not keep up
        /// (the ring overflowed; the OLDEST went first, counted — never silent).</summary>
        public long OverflowDroppedSamples
        {
            get { lock (_gate) { return _overflowDropped; } }
        }

        /// <summary>Frames skipped whole because they started below the
        /// expected index (overlapping/replayed data — never re-fed).</summary>
        public long DuplicatesSkipped
        {
            get { lock (_gate) { return _duplicatesSkipped; } }
        }

        private void OnFrame(object sender, DeviceDataEventArgs e)
        {
            if (e == null || e.Frame == null) return;
            DeviceFrame frame = e.Frame;
            DeviceChannelData data = null;
            if (frame.Channels != null)
            {
                for (int i = 0; i < frame.Channels.Count; i++)
                {
                    DeviceChannelData candidate = frame.Channels[i];
                    if (candidate != null && candidate.ChannelId == _channelId)
                    {
                        data = candidate;
                        break;
                    }
                }
            }
            if (data == null || data.Analog == null || data.Analog.Length == 0) return;

            int total = data.Analog.Length;
            lock (_gate)
            {
                if (_disposed) return;
                _framesReceived++;
                if (frame.SampleRateHz > 0) _sampleRateHz = frame.SampleRateHz;

                long first = frame.FirstSampleIndex;
                if (_sawIndex)
                {
                    if (first > _nextIndex)
                    {
                        _gapCount++;
                        _gapSamples += first - _nextIndex;
                    }
                    else if (first < _nextIndex)
                    {
                        // Overlapping data (partial overlaps too, in v1):
                        // skipped whole, counted, never re-fed.
                        _duplicatesSkipped++;
                        return;
                    }
                }

                int capacity = _ring.Length;
                int n = total;
                int start = 0;
                if (n > capacity)
                {
                    // Absurd frame larger than the whole ring: keep its tail.
                    start = n - capacity;
                    _overflowDropped += start;
                    n = capacity;
                }
                long buffered = _appended - _drained;
                if (buffered + n > capacity)
                {
                    long drop = buffered + n - capacity;
                    _drained += drop;
                    _overflowDropped += drop;
                }
                for (int i = 0; i < n; i++)
                {
                    _ring[(int)(_appended++ % capacity)] = data.Analog[start + i];
                }
                _nextIndex = first + total;
                _sawIndex = true;
            }
        }

        public double[] Generate(int count)
        {
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            lock (_gate)
            {
                long buffered = _appended - _drained;
                int n = (int)Math.Min((long)count, buffered);
                if (n <= 0) return new double[0];
                double[] result = new double[n];
                int capacity = _ring.Length;
                for (int i = 0; i < n; i++)
                {
                    result[i] = _ring[(int)(_drained++ % capacity)];
                }
                _emitted += n;
                return result;
            }
        }

        /// <summary>R251c (the zero-alloc drain law): drain up to maxCount
        /// samples into the CALLER'S buffer — the live tick's fixed-slice
        /// path. Same lock, same ring, same accounting as Generate; zero
        /// allocation on both sides.</summary>
        public int GenerateInto(double[] buffer, int maxCount)
        {
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (maxCount < 0) throw new ArgumentOutOfRangeException("maxCount");
            if (maxCount > buffer.Length)
            {
                throw new ArgumentException(
                    "maxCount exceeds the buffer length.", "maxCount");
            }
            lock (_gate)
            {
                long buffered = _appended - _drained;
                int n = (int)Math.Min((long)maxCount, buffered);
                if (n <= 0) return 0;
                int capacity = _ring.Length;
                for (int i = 0; i < n; i++)
                {
                    buffer[i] = _ring[(int)(_drained++ % capacity)];
                }
                _emitted += n;
                return n;
            }
        }

        /// <summary>Documented stream semantics: discards whatever arrived
        /// but was not yet consumed, and zeroes the emission counter. The
        /// run-cumulative honesty counters (gaps / overflows / duplicates)
        /// are KEPT — a reset must never launder losses. The device itself
        /// is untouched.</summary>
        public void Reset()
        {
            lock (_gate)
            {
                _drained = _appended;
                _emitted = 0;
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
            }
            _device.DataAvailable -= OnFrame;
        }
    }
}
