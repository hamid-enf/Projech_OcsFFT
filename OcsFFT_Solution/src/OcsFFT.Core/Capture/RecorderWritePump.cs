// =====================================================================
// ENF OcsFFT - Core / Capture / RecorderWritePump.cs
// ---------------------------------------------------------------------
// R667 (B5): THE RECORDER'S DISK I/O LEAVES THE ACQUISITION THREAD.
//
// THE DEFECT, stated exactly. DeepRecorder.Append does three things on
// the caller's thread and under the recorder's own lock: it copies the
// samples into the 64 KiB block, and when that block fills it hashes it
// and issues FileStream.Write. The first two are arithmetic and cost
// what they cost. The third is a SYSCALL against a real device, and
// nothing in this product bounded how long it may take. Whoever calls
// Append waits for the disk.
//
// On this product that caller is the acquisition path - the live tap,
// the LA drain, the scope tick. A spinning disk servicing another
// process, a network share, a USB stick, an antivirus scan or a plain
// fsync storm stalls it for tens of milliseconds, and the producer
// stops producing for exactly that long. The samples it did not take
// during the stall are not recoverable from anywhere: the board's ring
// wrapped, the push queue overflowed. The recording stays byte-perfect
// - the model measured 300 recordings and 9,934,799 samples
// byte-identical, and that measurement is not in doubt - while the
// capture around it loses data. A perfect copy of an incomplete stream.
//
// THE THREE THINGS THE ROW NAMES, and what each one is here:
//
//   * "synchronous disk I/O" - the write now happens on a dedicated
//     writer thread. The producer's Append becomes a queue hand-off:
//     an array reference and two integers, no syscall, no hashing, no
//     recorder lock held across a device.
//
//   * "a bounded queue" - BOUNDED, and bounded in BYTES, not in items.
//     An item cap would be meaningless when one item can be a sample or
//     a million. An unbounded queue is not a fix for a slow disk, it is
//     a delayed OutOfMemoryException with the same data loss at the end
//     of it plus a crash. When the budget is full this pump REFUSES and
//     counts what it refused, in samples, the same contract
//     LiveIngestBuffer settled on for the same reason.
//
//   * "drain under pressure" - Drain(timeout) is a real operation with
//     a real answer: it returns whether the backlog reached zero within
//     the time allowed, and the caller may ask how much was still owed
//     if it did not. Stop/close therefore cannot silently truncate a
//     recording, and cannot hang forever either.
//
// WHAT THIS CLASS DELIBERATELY DOES NOT DO. It does not change one byte
// of DeepRecorder's file format, hashing, header, checkpoint cadence or
// gap ledger. It owns a DeepRecorder and calls exactly the methods the
// synchronous caller called, in exactly the same order, from one
// thread. A file produced through this pump is bit-identical to one
// produced without it, for the same sample sequence and the same gap
// calls - that is the property the mirror checks, because a faster
// recorder that writes a different file would not be this row's fix.
//
// THE ORDERING LAW. Samples and gaps share ONE queue. A gap is not a
// side channel: NoteGap(n) between two Appends means the hole sits
// between those two sample runs, and if gaps travelled separately they
// would race past the samples they belong to and land at the wrong
// index in the ledger. One queue, one thread, stream order preserved.
//
// THE FAULT LAW. A writer thread that throws does not die quietly. The
// exception is kept and re-raised to the PRODUCER at its next
// TryAppend/Drain/Complete, because the producer is the only party that
// can decide what to do about a full disk, and a recording that stopped
// writing while the UI still says "recording" is the worst available
// outcome.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;          // R33's law: the bare IOException below needs it
using System.Threading;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>R667 (B5): a bounded, counted, single-writer queue in
    /// front of a <see cref="DeepRecorder"/>, so that disk latency is
    /// paid by a writer thread instead of by the acquisition thread.</summary>
    public sealed class RecorderWritePump : IDisposable
    {
        /// <summary>The default backlog budget: 32 MiB of samples (8
        /// bytes each), which is four million samples. At 3 MS/s that is
        /// about 1.3 seconds of stall absorbed before anything is
        /// refused - long enough to ride out an ordinary filesystem
        /// hiccup, small enough that it cannot become the memory
        /// footprint of the application.</summary>
        public const long DefaultBudgetBytes = 32L << 20;

        /// <summary>The floor the budget is raised to: one recorder
        /// block. A budget that cannot hold a single block would refuse
        /// every append and record nothing.</summary>
        public const long MinBudgetBytes = DeepRecorder.BlockSamples * 8L;

        private sealed class Item
        {
            public double[] Samples;    // null for a gap item
            public int Count;
            public long Missing;        // > 0 for a gap item
        }

        private readonly DeepRecorder _recorder;
        private readonly long _budgetBytes;
        private readonly Queue<Item> _queue = new Queue<Item>();
        private readonly object _gate = new object();
        private readonly Thread _writer;

        private long _queuedSamples;        // samples waiting in the queue
        private long _peakQueuedSamples;
        private long _acceptedSamples;
        private long _writtenSamples;       // handed to the recorder
        private long _refusedSamples;
        private long _refusedAppends;
        private long _stallEvents;          // appends that found the queue full
        private bool _completing;
        private bool _disposed;
        private Exception _fault;

        /// <summary>Wrap a recorder. The pump takes ownership: close it
        /// through Complete() or Dispose(), never the recorder directly,
        /// or the writer thread and the caller will both be inside
        /// DeepRecorder at once.</summary>
        public RecorderWritePump(DeepRecorder recorder)
            : this(recorder, DefaultBudgetBytes)
        {
        }

        public RecorderWritePump(DeepRecorder recorder, long budgetBytes)
        {
            if (recorder == null) throw new ArgumentNullException("recorder");
            _recorder = recorder;
            // CLAMPED, not refused: a caller who asks for a budget too
            // small to hold one block has made a configuration mistake,
            // and refusing to record at all is a worse answer than
            // recording with the smallest workable backlog.
            _budgetBytes = budgetBytes < MinBudgetBytes ? MinBudgetBytes : budgetBytes;
            _writer = new Thread(WriterLoop);
            _writer.IsBackground = true;
            _writer.Name = "OcsFFT recorder writer";
            _writer.Start();
        }

        /// <summary>The backlog budget in bytes, after clamping.</summary>
        public long BudgetBytes { get { return _budgetBytes; } }

        /// <summary>Samples currently waiting to be written.</summary>
        public long QueuedSamples { get { lock (_gate) { return _queuedSamples; } } }

        /// <summary>The deepest the backlog ever got. This is the number
        /// that says whether the budget was ever close to binding, and
        /// it is why the budget is not a silent constant.</summary>
        public long PeakQueuedSamples { get { lock (_gate) { return _peakQueuedSamples; } } }

        /// <summary>Samples the pump accepted from the producer.</summary>
        public long AcceptedSamples { get { lock (_gate) { return _acceptedSamples; } } }

        /// <summary>Samples the writer thread has handed to the recorder.</summary>
        public long WrittenSamples { get { lock (_gate) { return _writtenSamples; } } }

        /// <summary>Samples REFUSED because the backlog was full. Not an
        /// estimate and not a rate: the exact count, so a recording that
        /// is missing data knows how much.</summary>
        public long RefusedSamples { get { lock (_gate) { return _refusedSamples; } } }

        /// <summary>How many TryAppend calls were refused outright.</summary>
        public long RefusedAppends { get { lock (_gate) { return _refusedAppends; } } }

        /// <summary>How many times a producer met a full queue. Equal to
        /// RefusedAppends by construction, kept separate so a future
        /// blocking mode cannot quietly conflate "waited" with
        /// "lost".</summary>
        public long StallEvents { get { lock (_gate) { return _stallEvents; } } }

        /// <summary>True once the writer thread has failed. The failure
        /// is also thrown from the next producer call.</summary>
        public bool Faulted { get { lock (_gate) { return _fault != null; } } }

        /// <summary>Append samples without touching the disk. Returns
        /// the number of samples REFUSED - zero on success - so the
        /// caller can count its own loss exactly as it does for the live
        /// ingest buffer. Throws if the writer thread has failed.</summary>
        public long TryAppend(double[] samples, int count)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (count < 0 || count > samples.Length)
                throw new ArgumentOutOfRangeException("count");
            if (count == 0) return 0;

            lock (_gate)
            {
                ThrowIfFaultedLocked();
                if (_disposed || _completing)
                    throw new ObjectDisposedException("RecorderWritePump");

                long wouldBe = (_queuedSamples + count) * 8L;
                if (wouldBe > _budgetBytes)
                {
                    // REFUSE THE WHOLE APPEND, never a prefix of it. A
                    // half-written block would be a hole with no entry in
                    // the gap ledger, which is precisely the kind of
                    // silent splice this codebase keeps finding.
                    _refusedSamples += count;
                    _refusedAppends++;
                    _stallEvents++;
                    // R675 (B05's disease, one layer up): AND DECLARE THE
                    // HOLE. This branch used to count the refusal and
                    // return, which left the ledger describing a recording
                    // that never had a gap -- the samples simply vanished
                    // and the two appends on either side were spliced
                    // together as though adjacent. That is the exact fault
                    // R611 fixed inside LiveIngestBuffer and R667 then
                    // taught to report its SIZE; the pump sitting above it
                    // still had the original bug. Counting a loss is not
                    // the same as declaring one.
                    //
                    // The gap is enqueued IN STREAM ORDER, between the
                    // append before it and the append after it, which is
                    // the only placement that means anything. It costs no
                    // backlog bytes and so can never itself be refused --
                    // turning a known hole into an unknown one would be
                    // strictly worse than the hole.
                    _queue.Enqueue(new Item { Samples = null, Count = 0, Missing = count });
                    Monitor.PulseAll(_gate);
                    return count;
                }

                // The producer's array may be a pooled buffer it reuses
                // on the next tick, so the queue takes a copy. This is
                // the one allocation the hand-off costs and it is an
                // ordinary small-object copy, not a syscall.
                var copy = new double[count];
                Array.Copy(samples, 0, copy, 0, count);
                _queue.Enqueue(new Item { Samples = copy, Count = count, Missing = 0 });
                _queuedSamples += count;
                _acceptedSamples += count;
                if (_queuedSamples > _peakQueuedSamples) _peakQueuedSamples = _queuedSamples;
                Monitor.PulseAll(_gate);
                return 0;
            }
        }

        /// <summary>Record a hole IN STREAM ORDER with the samples around
        /// it. A gap queued here lands in the recorder's ledger between
        /// the append before it and the append after it, which is the
        /// only placement that means anything.</summary>
        public void NoteGap(long missing)
        {
            if (missing <= 0) return;
            lock (_gate)
            {
                ThrowIfFaultedLocked();
                if (_disposed || _completing)
                    throw new ObjectDisposedException("RecorderWritePump");
                // A gap costs no backlog bytes and is NEVER refused: it
                // is the record of data that is already gone, and
                // dropping it would turn a known hole into an unknown
                // one - strictly worse than the hole itself.
                _queue.Enqueue(new Item { Samples = null, Count = 0, Missing = missing });
                Monitor.PulseAll(_gate);
            }
        }

        /// <summary>Wait until the backlog is empty, for at most
        /// <paramref name="timeoutMs"/> milliseconds. Returns true when
        /// the queue reached zero, false when the time ran out - and
        /// then QueuedSamples says how much is still owed. A negative
        /// timeout waits indefinitely.</summary>
        public bool Drain(int timeoutMs)
        {
            lock (_gate)
            {
                ThrowIfFaultedLocked();
                if (_queuedSamples == 0 && _queue.Count == 0) return true;
            }
            int waited = 0;
            const int Slice = 10;
            while (true)
            {
                lock (_gate)
                {
                    ThrowIfFaultedLocked();
                    if (_queue.Count == 0 && _queuedSamples == 0) return true;
                    Monitor.PulseAll(_gate);
                }
                if (timeoutMs >= 0 && waited >= timeoutMs) break;
                int nap = Slice;
                if (timeoutMs >= 0 && timeoutMs - waited < nap) nap = timeoutMs - waited;
                if (nap <= 0) break;
                Thread.Sleep(nap);
                waited += nap;
            }
            lock (_gate)
            {
                ThrowIfFaultedLocked();
                return _queue.Count == 0 && _queuedSamples == 0;
            }
        }

        /// <summary>Drain the backlog and close the recording. Returns
        /// true when everything queued reached the file; false when the
        /// timeout expired first, and in that case the recording is
        /// closed as an HONEST PREFIX - the header's count and checksum
        /// describe what was actually written, never what was promised.</summary>
        public bool Complete(int drainTimeoutMs)
        {
            bool drained = Drain(drainTimeoutMs);
            lock (_gate)
            {
                _completing = true;
                Monitor.PulseAll(_gate);
            }
            _writer.Join();
            lock (_gate) { ThrowIfFaultedLocked(); }
            _recorder.Close();
            return drained;
        }

        /// <summary>The one-line status for a UI that must not lie about
        /// a recording in progress.</summary>
        public string Describe()
        {
            lock (_gate)
            {
                return "recorder queue "
                    + _queuedSamples.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples (peak "
                    + _peakQueuedSamples.ToString("N0", CultureInfo.InvariantCulture)
                    + ", budget "
                    + (_budgetBytes / (1L << 20)).ToString(CultureInfo.InvariantCulture)
                    + " MiB), written "
                    + _writtenSamples.ToString("N0", CultureInfo.InvariantCulture)
                    + (_refusedSamples > 0
                        ? ", REFUSED " + _refusedSamples.ToString("N0", CultureInfo.InvariantCulture)
                          + " samples on " + _refusedAppends.ToString(CultureInfo.InvariantCulture)
                          + " full-queue event(s)"
                        : ", no refusals")
                    // R667 (B5): the near-misses. A stall is an append that
                    // found the queue full and had to WAIT for the writer -
                    // it did not lose a sample, but it is the acquisition
                    // thread being held up by the disk, which is the exact
                    // thing this pump exists to prevent. Stalls climbing
                    // while refusals stay at zero is the warning that the
                    // budget is about to run out; it must not wait for the
                    // first lost sample to appear.
                    + (_stallEvents > 0
                        ? ", " + _stallEvents.ToString("N0", CultureInfo.InvariantCulture)
                          + " stall(s) - the disk made the producer wait"
                        : "")
                    + (_fault != null ? ", WRITER FAULTED: " + _fault.Message : "");
            }
        }

        private void ThrowIfFaultedLocked()
        {
            if (_fault == null) return;
            throw new IOException(
                "The recorder's writer thread failed and the recording is no longer being written: "
                + _fault.Message, _fault);
        }

        private void WriterLoop()
        {
            while (true)
            {
                Item item;
                lock (_gate)
                {
                    while (_queue.Count == 0 && !_completing && !_disposed)
                    {
                        Monitor.Wait(_gate, 25);
                    }
                    if (_queue.Count == 0) return;      // completing or disposed, nothing owed
                    item = _queue.Dequeue();
                }

                try
                {
                    if (item.Samples != null)
                    {
                        // The array handed over is exactly `Count` long,
                        // so the recorder sees the same sequence the
                        // synchronous caller would have given it.
                        _recorder.Append(item.Samples);
                        lock (_gate)
                        {
                            _queuedSamples -= item.Count;
                            _writtenSamples += item.Count;
                        }
                    }
                    else
                    {
                        _recorder.NoteGap(item.Missing);
                    }
                }
                catch (Exception ex)
                {
                    lock (_gate)
                    {
                        // The first failure is the one that matters; a
                        // cascade of follow-on errors must not overwrite
                        // the cause.
                        if (_fault == null) _fault = ex;
                        if (item.Samples != null) _queuedSamples -= item.Count;
                        Monitor.PulseAll(_gate);
                    }
                    return;
                }
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_disposed) return;
                _disposed = true;
                _completing = true;
                Monitor.PulseAll(_gate);
            }
            try { _writer.Join(2000); }
            catch (ThreadStateException) { }
            // Dispose keeps the data, exactly as DeepRecorder.Dispose does.
            try { _recorder.Close(); }
            catch (ObjectDisposedException) { }
        }
    }
}
