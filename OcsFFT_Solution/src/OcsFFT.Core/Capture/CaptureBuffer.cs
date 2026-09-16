// =====================================================================
// ENF OcsFFT — Core / Capture / CaptureBuffer.cs
// ---------------------------------------------------------------------------
// Thread-safe bounded sample store for recordings. The console tier uses
// the same philosophy as RxAggregator/TerminalBuffer: the capture is the
// source of truth, display is decoupled, and any loss is COUNTED and
// reported — never silent (no-fake-data rule).
//
// Overflow policies:
//   DropOldest   — ring buffer: the newest samples win (live scope view).
//   StopWhenFull — capture keeps the FIRST samples and reports IsFull
//                  (explicit "record N seconds" captures).
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Capture
{
    public enum CaptureOverflowPolicy
    {
        DropOldest,
        StopWhenFull
    }

    /// <summary>Immutable view of a capture at one instant.</summary>
    public sealed class CaptureSnapshot
    {
        /// <summary>Samples in chronological order (length may be < capacity).</summary>
        public double[] Samples;
        /// <summary>Total samples ever appended.</summary>
        public long TotalAppended;
        /// <summary>Samples lost to the overflow policy (reported, never hidden).</summary>
        public long DroppedCount;
        /// <summary>True when StopWhenFull reached capacity.</summary>
        public bool IsFull;
    }

    public sealed class CaptureBuffer
    {
        private readonly object _sync = new object();
        private readonly double[] _ring;
        private readonly CaptureOverflowPolicy _policy;
        private long _appended;
        private long _dropped;
        private int _count;        // valid samples in the ring (<= capacity)
        private int _head;         // next write slot

        /// <summary>Sample rate the source produced (Hz) — recorded, not assumed.</summary>
        public double SampleRateHz { get; private set; }

        /// <summary>Human-readable description of the source parameters.</summary>
        public string SourceDescription { get; private set; }

        /// <summary>Free-form source parameters kept with the capture (never invented).</summary>
        public Dictionary<string, object> SourceParams { get; private set; }

        public int Capacity { get { return _ring.Length; } }

        public CaptureBuffer(int capacitySamples,
                             CaptureOverflowPolicy policy,
                             double sampleRateHz,
                             string sourceDescription,
                             Dictionary<string, object> sourceParams)
        {
            if (capacitySamples <= 0) throw new ArgumentOutOfRangeException("capacitySamples");
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");

            _ring = new double[capacitySamples];
            _policy = policy;
            SampleRateHz = sampleRateHz;
            SourceDescription = sourceDescription ?? "";
            SourceParams = sourceParams ?? new Dictionary<string, object>();
        }

        /// <summary>Append samples (thread-safe). Losses are counted, not hidden.</summary>
        public void Append(double[] samples)
        {
            if (samples == null || samples.Length == 0) return;
            lock (_sync)
            {
                if (_policy == CaptureOverflowPolicy.StopWhenFull && _count == _ring.Length)
                {
                    _dropped += samples.Length;
                    return;
                }

                for (int i = 0; i < samples.Length; i++)
                {
                    if (_count < _ring.Length)
                    {
                        // Filling phase: plain sequential write.
                        _ring[_head] = samples[i];
                        _head = (_head + 1) % _ring.Length;
                        _count++;
                    }
                    else if (_policy == CaptureOverflowPolicy.DropOldest)
                    {
                        // Full ring: overwrite the oldest sample.
                        _ring[_head] = samples[i];
                        _head = (_head + 1) % _ring.Length;
                        _dropped++;
                    }
                    else // StopWhenFull, just became full mid-chunk
                    {
                        _dropped += samples.Length - i;
                        break;
                    }
                }
                _appended += samples.Length;
            }
        }

        /// <summary>Consistent copy of the retained samples (thread-safe).</summary>
        public CaptureSnapshot Snapshot()
        {
            lock (_sync)
            {
                double[] result = new double[_count];
                int start = _count < _ring.Length ? 0 : _head; // filling phase starts at 0
                for (int i = 0; i < _count; i++)
                {
                    result[i] = _ring[(start + i) % _ring.Length];
                }
                return new CaptureSnapshot
                {
                    Samples = result,
                    TotalAppended = _appended,
                    DroppedCount = _dropped,
                    IsFull = _policy == CaptureOverflowPolicy.StopWhenFull && _count == _ring.Length
                };
            }
        }
    }
}
