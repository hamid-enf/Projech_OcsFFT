// =====================================================================
// ENF OcsFFT — Core / RxAggregator.cs
// ---------------------------------------------------------------------------
// Thread-safe RX accumulator sitting between the reader thread and the GUI.
//
// Design rationale (identical to the Python original):
// Emitting a UI event per read() looks tidy but collapses at high baud
// rates: the event queue fills faster than the GUI can drain it, latency
// grows without bound and the application eventually dies. Instead the
// reader thread appends into a plain byte[] under a lock and the GUI
// *pulls* everything accumulated once per frame. Producer and consumer
// are fully decoupled, so the queue can never grow beyond one frame's
// worth of data.
//
// A hard ceiling protects against the pathological case where the GUI is
// blocked (a modal dialog is open) while data keeps arriving: the OLDEST
// bytes are discarded and counted, so the user can be told data was lost
// instead of the process being OOM-killed.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core
{
    /// <summary>One frame's worth of received data.</summary>
    public sealed class RxBatch
    {
        public byte[] Data;
        /// <summary>Bytes discarded by the overflow guard since the previous batch.</summary>
        public long Dropped;

        public bool IsEmpty
        {
            get { return (Data == null || Data.Length == 0) && Dropped == 0; }
        }
    }

    /// <summary>Accumulates bytes from the reader thread for batched GUI consumption.</summary>
    public sealed class RxAggregator
    {
        public const int DefaultCeilingBytes = 16 * 1024 * 1024;

        /// <summary>
        /// Floor for CeilingBytes: a ceiling below one frame's worth of a
        /// high-baud stream would thrash (drops on nearly every push), so
        /// smaller requested ceilings are clamped UP to this value.
        /// </summary>
        public const int MinimumCeilingBytes = 64 * 1024;

        private readonly object _lock = new object();
        private byte[] _buffer = new byte[MinimumCeilingBytes];
        private int _length;
        private int _ceiling;
        private long _droppedSinceDrain;
        private long _totalReceived;
        private long _totalDropped;

        public RxAggregator(int ceilingBytes = DefaultCeilingBytes)
        {
            _ceiling = Math.Max(MinimumCeilingBytes, ceilingBytes);
        }

        public int CeilingBytes
        {
            get { lock (_lock) { return _ceiling; } }
        }

        public void SetCeiling(int ceilingBytes)
        {
            lock (_lock)
            {
                _ceiling = Math.Max(MinimumCeilingBytes, ceilingBytes);
            }
        }

        public long TotalReceived
        {
            get { lock (_lock) { return _totalReceived; } }
        }

        public long TotalDropped
        {
            get { lock (_lock) { return _totalDropped; } }
        }

        public int Pending
        {
            get { lock (_lock) { return _length; } }
        }

        /// <summary>Called from the reader thread for every successful read.</summary>
        public void Push(byte[] data, int count)
        {
            if (data == null || count <= 0) return;
            lock (_lock)
            {
                EnsureCapacity(_length + count);
                Buffer.BlockCopy(data, 0, _buffer, _length, count);
                _length += count;
                _totalReceived += count;

                int overflow = _length - _ceiling;
                if (overflow > 0)
                {
                    // Drop the OLDEST bytes: the newest data stays visible.
                    Buffer.BlockCopy(_buffer, overflow, _buffer, 0, _length - overflow);
                    _length -= overflow;
                    _droppedSinceDrain += overflow;
                    _totalDropped += overflow;
                }
            }
        }

        /// <summary>
        /// Called from the GUI thread once per frame. <paramref name="maxBytes"/>
        /// caps the batch so a single frame cannot spend unbounded time
        /// rendering; the remainder stays queued for the next frame.
        /// </summary>
        public RxBatch Drain(int maxBytes)
        {
            lock (_lock)
            {
                int take = _length;
                if (maxBytes > 0 && maxBytes < take) take = maxBytes;

                var batch = new RxBatch { Data = new byte[take], Dropped = _droppedSinceDrain };
                if (take > 0)
                {
                    Buffer.BlockCopy(_buffer, 0, batch.Data, 0, take);
                    Buffer.BlockCopy(_buffer, take, _buffer, 0, _length - take);
                    _length -= take;
                }
                _droppedSinceDrain = 0;
                return batch;
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                _length = 0;
                _droppedSinceDrain = 0;
            }
        }

        public void ResetCounters()
        {
            lock (_lock)
            {
                _totalReceived = 0;
                _totalDropped = 0;
            }
        }

        private void EnsureCapacity(int needed)
        {
            if (needed <= _buffer.Length) return;
            int next = _buffer.Length * 2;
            while (next < needed) next *= 2;
            // Cap the buffer at the ceiling plus one read chunk of headroom —
            // a runaway producer must not drag memory along with it, and the
            // overflow guard already drops everything beyond the ceiling.
            int capped = Math.Min(next, _ceiling + 65536);
            if (capped < needed) capped = needed;
            var grown = new byte[capped];
            Buffer.BlockCopy(_buffer, 0, grown, 0, _length);
            _buffer = grown;
        }
    }
}
