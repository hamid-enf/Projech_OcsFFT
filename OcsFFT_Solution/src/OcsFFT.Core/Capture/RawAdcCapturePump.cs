// Dedicated disk handoff for exact ADC-code blocks. The Scope's opt-in RAW
// archive owns it across its STOP/EOS wait; Complete only seals the received
// file prefix. The physical acquisition tail remains unproven by this seal.
using System;
using System.Collections.Generic;
using System.Threading;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>Single-writer bounded FIFO for RawAdcJournal. A full queue
    /// REFUSES a whole frame and makes Complete return false; it never drops
    /// previously accepted data or silently calls Seal after a refusal.
    /// This cannot guarantee lossless acquisition by itself: the UDP receive
    /// kernel and device need independent accounting and (when necessary)
    /// flow control/retransmission.</summary>
    public sealed class RawAdcCapturePump : IDisposable
    {
        private sealed class Item
        {
            public long FirstIndex;
            public bool Estimated;
            public short[] Codes;
        }

        public const long DefaultBudgetBytes = 64L * 1024 * 1024;
        private readonly object _gate = new object();
        private readonly Queue<Item> _queue = new Queue<Item>();
        private readonly Action<long, bool, short[], int, int> _append;
        private readonly Action _seal;
        private readonly Action _dispose;
        private readonly Thread _writer;
        private readonly long _budgetBytes;
        private bool _closing;
        private bool _sealed;
        private long _queuedSamples; // includes the in-flight disk write
        private long _peakQueuedSamples;
        private long _acceptedSamples;
        private long _writtenSamples;
        private long _refusedSamples;
        private Exception _fault;

        public RawAdcCapturePump(RawAdcJournal journal, long budgetBytes = DefaultBudgetBytes)
            : this(RequireJournal(journal).Append, journal.Seal, journal.Dispose, budgetBytes)
        {
        }

        private static RawAdcJournal RequireJournal(RawAdcJournal journal)
        {
            if (journal == null) throw new ArgumentNullException("journal");
            return journal;
        }

        // Inject an inert writer in Core tests to force pressure and I/O
        // faults deterministically; production always passes RawAdcJournal.
        internal RawAdcCapturePump(Action<long, bool, short[], int, int> append,
            Action seal, Action dispose, long budgetBytes)
        {
            if (append == null || seal == null || dispose == null)
                throw new ArgumentNullException("append", "Capture writer actions are required.");
            if (budgetBytes < sizeof(short)) throw new ArgumentOutOfRangeException("budgetBytes");
            _append = append;
            _seal = seal;
            _dispose = dispose;
            _budgetBytes = budgetBytes;
            _writer = new Thread(WriteLoop) { IsBackground = true, Name = "ENF raw ADC archive" };
            _writer.Start();
        }

        public long BudgetBytes { get { return _budgetBytes; } }
        public long AcceptedSamples { get { lock (_gate) return _acceptedSamples; } }
        public long WrittenSamples { get { lock (_gate) return _writtenSamples; } }
        public long RefusedSamples { get { lock (_gate) return _refusedSamples; } }
        public long QueuedSamples { get { lock (_gate) return _queuedSamples; } }
        public long PeakQueuedSamples { get { lock (_gate) return _peakQueuedSamples; } }
        public Exception Fault { get { lock (_gate) return _fault; } }
        public bool Sealed { get { lock (_gate) return _sealed; } }

        /// <summary>Copy the caller's whole frame into the bounded FIFO; no
        /// filesystem call, min/max or volts conversion on the producer.
        /// false means this RUN IS INCOMPLETE: caller must report it and
        /// request controlled acquisition stop, never silently continue.
        /// Only call with RAW frames, one channel, in wire-index order.</summary>
        public bool TryEnqueue(long firstIndex, bool estimated, short[] codes, int offset, int count)
        {
            if (codes == null) throw new ArgumentNullException("codes");
            if (offset < 0 || count <= 0 || offset > codes.Length || count > codes.Length - offset)
                throw new ArgumentOutOfRangeException("count");
            if (firstIndex < 0 || firstIndex > long.MaxValue - count)
                throw new ArgumentOutOfRangeException("firstIndex");
            lock (_gate)
            {
                // The budget counts shorts held in RAM even for I8. Include
                // the block currently inside FileStream.Write; returning
                // queue credit BEFORE disk completion hides a stalled disk.
                if (_closing)
                    throw new InvalidOperationException("Producer offered ADC codes after capture completion began.");
                if (_fault != null || _queuedSamples > _budgetBytes / 2 - count)
                {
                    _refusedSamples = SaturatingAdd(_refusedSamples, count);
                    return false;
                }
                if (_acceptedSamples > long.MaxValue - count)
                {
                    _refusedSamples = SaturatingAdd(_refusedSamples, count);
                    return false;
                }
                try
                {
                    var copy = new short[count];
                    Array.Copy(codes, offset, copy, 0, count);
                    _queue.Enqueue(new Item { FirstIndex = firstIndex, Estimated = estimated, Codes = copy });
                }
                catch (Exception ex)
                {
                    _fault = ex;
                    _refusedSamples = SaturatingAdd(_refusedSamples, count);
                    return false;
                }
                _queuedSamples += count;
                _acceptedSamples += count;
                if (_queuedSamples > _peakQueuedSamples) _peakQueuedSamples = _queuedSamples;
                Monitor.PulseAll(_gate);
                return true;
            }
        }

        private static long SaturatingAdd(long a, int b)
        {
            return a > long.MaxValue - b ? long.MaxValue : a + b;
        }

        private void WriteLoop()
        {
            try
            {
                while (true)
                {
                    Item item;
                    lock (_gate)
                    {
                        while (_queue.Count == 0 && !_closing) Monitor.Wait(_gate);
                        if (_queue.Count == 0) break;
                        item = _queue.Dequeue();
                    }
                    _append(item.FirstIndex, item.Estimated, item.Codes, 0, item.Codes.Length);
                    lock (_gate)
                    {
                        _writtenSamples += item.Codes.Length;
                        _queuedSamples -= item.Codes.Length;
                    }
                }
                // A seal attests only to this writer's prefix; the owner
                // must still verify the board, wire and physical STOP tail.
                lock (_gate)
                {
                    if (_refusedSamples != 0) return;
                }
                _seal();
                lock (_gate) _sealed = true;
            }
            catch (Exception ex)
            {
                lock (_gate) _fault = ex;
            }
            finally
            {
                try { _dispose(); }
                catch (Exception ex) { lock (_gate) { if (_fault == null) _fault = ex; } }
            }
        }

        /// <summary>The caller MUST first stop accepting frames at a
        /// verified board/session boundary, then call Complete off the UI
        /// thread. A timed-out worker retains its ownership and file: do
        /// not start a new run on the same path or dispose its journal.
        /// A returned true means the pump wrote all frames it was offered,
        /// NOT that the ENF device emitted every ADC conversion.</summary>
        public bool Complete(int timeoutMs)
        {
            if (timeoutMs < Timeout.Infinite) throw new ArgumentOutOfRangeException("timeoutMs");
            lock (_gate)
            {
                _closing = true;
                Monitor.PulseAll(_gate);
            }
            if (Thread.CurrentThread == _writer)
                throw new InvalidOperationException("Capture writer cannot join itself.");
            if (!_writer.Join(timeoutMs)) return false;
            lock (_gate)
                return _fault == null && _refusedSamples == 0 && _sealed
                    && _queuedSamples == 0 && _acceptedSamples == _writtenSamples;
        }

        public void Dispose()
        {
            // Never call on the UI thread: this waits for disk completion.
            // Dispose does not turn an incomplete run into a successful one.
            Complete(Timeout.Infinite);
        }
    }
}
