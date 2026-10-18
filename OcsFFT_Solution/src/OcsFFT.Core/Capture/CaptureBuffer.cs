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
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");

            _ring = new double[capacitySamples];
            _policy = policy;
            SampleRateHz = sampleRateHz;
            SourceDescription = sourceDescription ?? "";
            SourceParams = sourceParams ?? new Dictionary<string, object>();
        }

        /// <summary>Append samples (thread-safe). Losses are counted, not
        /// hidden. R97 (S17a4-07, his catch): the old single-sample loop
        /// under the lock burned one modulo per sample — a 50M-sample
        /// Snapshot held the lock for 0.2-0.4 s and shut Append out.
        /// THE LAW: two Array.Copy segments per phase — the SEMANTICS
        /// are bit-identical (samples, counters, head, both policies,
        /// chunks longer than the ring included: the tail's head
        /// overwrote itself, so the last capacity samples land at the
        /// TRUE start slot (head + rest − n) and the head advances by
        /// the FULL rest), only the constant changes.</summary>
        public void Append(double[] samples)
        {
            if (samples == null || samples.Length == 0) return;
            lock (_sync)
            {
                if (_policy == CaptureOverflowPolicy.StopWhenFull && _count == _ring.Length)
                {
                    _dropped += samples.Length;
                    _appended += samples.Length;
                    return;
                }

                int take = Math.Min(samples.Length, _ring.Length - _count);
                if (take > 0)
                {
                    CopyIn(samples, 0, take);
                }
                int rest = samples.Length - take;
                if (rest > 0)
                {
                    if (_policy == CaptureOverflowPolicy.DropOldest)
                    {
                        CopyOverwriteOldest(samples, take, rest);
                    }
                    else // StopWhenFull, became full mid-chunk
                    {
                        _dropped += rest;
                    }
                }
                _appended += samples.Length;
            }
        }

        /// <summary>R97: the filling phase — a two-segment copy into the
        /// free slots (exactly the old sequential writes).</summary>
        private void CopyIn(double[] samples, int offset, int count)
        {
            int first = Math.Min(count, _ring.Length - _head);
            Array.Copy(samples, offset, _ring, _head, first);
            if (count > first)
            {
                Array.Copy(samples, offset + first, _ring, 0, count - first);
            }
            _head = (_head + count) % _ring.Length;
            _count += count;
        }

        /// <summary>R97: the DropOldest overflow — every sample of the
        /// tail drops one (counted); a tail longer than the whole ring
        /// keeps only its NEWEST capacity samples (the skipped head of
        /// the tail overwrote itself in the old loop — dropped, never
        /// copied), the survivors land at the TRUE start slot
        /// (head + rest − n) and the head advances by the FULL rest, so
        /// the internal state stays bit-identical to the single-sample
        /// loop's.</summary>
        private void CopyOverwriteOldest(double[] samples, int offset, int rest)
        {
            _dropped += rest;
            int n = Math.Min(rest, _ring.Length);
            _head = (int)((_head + (long)rest - n) % _ring.Length);
            int src = offset + rest - n;
            int first = Math.Min(n, _ring.Length - _head);
            Array.Copy(samples, src, _ring, _head, first);
            if (n > first)
            {
                Array.Copy(samples, src + first, _ring, 0, n - first);
            }
            _head = (_head + n) % _ring.Length;
        }

        /// <summary>Consistent copy of the retained samples
        /// (thread-safe). R97 (S17a4-07): the read is TWO Array.Copy
        /// segments from the head (chronological, never rotated) — the
        /// same samples as the old per-sample loop, without holding the
        /// lock a modulo per sample.</summary>
        public CaptureSnapshot Snapshot()
        {
            lock (_sync)
            {
                double[] result = new double[_count];
                int start = _count < _ring.Length ? 0 : _head; // filling phase starts at 0
                int first = Math.Min(_count, _ring.Length - start);
                Array.Copy(_ring, start, result, 0, first);
                if (_count > first)
                {
                    Array.Copy(_ring, 0, result, first, _count - first);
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
