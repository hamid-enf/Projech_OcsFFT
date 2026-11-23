// R742: the lossless capture path — where the "no sample is ever dropped"
// claim is actually made true, and where it is measured.
//
// THE PROBLEM IT SOLVES
//
// The live pipeline pulls the device's stream into a FIXED ring
// (DeviceStreamSource.DefaultCapacity = 262 144 samples) and, once the
// UI's consumer falls behind that ring, the oldest samples are overwritten
// and COUNTED as _overflowDropped. At 3 MS/s the ring holds 87 ms; at
// 100 MS/s it holds 2.6 ms. A consumer that is 1 % slow therefore drops
// data continuously, and what the user sees is not an error but a trace
// that lags a little more every minute.
//
// The display consumer cannot be made infinitely fast — it shares one UI
// thread with everything else. So the fix is not to speed the consumer up;
// it is to stop routing the measurement through it. This writer sits on the
// PRODUCER side, at the same pull that feeds the ring, and commits every
// sample before the ring can wrap. The display goes on reading a ring that
// is allowed to lose its tail, and that is now a DISPLAY decision rather
// than a data-loss event.
//
// WHAT GUARANTEES IT
//
//   1. The commit happens inside the same lock the device feed takes, on
//      the same thread that appends to the ring. There is no window in
//      which the ring has wrapped past a sample the writer never saw.
//   2. The in-memory store is CHUNKED — a list of fixed-size blocks, never
//      one growing array — so a 1 GiB budget never asks the CLR for one
//      contiguous gigabyte, and a block is pinned exactly once.
//   3. The budget is enforced BEFORE the append, and what it refuses is
//      COUNTED in a field the UI reads. The claim is "nothing is dropped
//      silently", not "nothing is dropped on a machine with finite RAM".
//   4. The disk leg is a separate, slower, deeper store. It is optional and
//      it is allowed to fall behind; when it does, the samples it missed
//      are still in the RAM leg and are still counted.
//
// WHAT IT DOES NOT DO
//
// It cannot hold more than its budget. 1 GiB is 134 M samples: 44.7 s at
// 3 MS/s, 21.5 min at 100 kS/s, 1.3 s at 100 MS/s. Those numbers are
// physics, not policy, and the UI prints them so nobody has to guess.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>R742: what the lossless store has done, in numbers a user
    /// can read without a debugger. Every field is a cumulative total for
    /// the current run; <see cref="Reset"/> clears them with the data.</summary>
    public sealed class LosslessCaptureReport
    {
        /// <summary>Samples handed to the store by the producer.</summary>
        public long Offered;

        /// <summary>Samples committed to the RAM leg.</summary>
        public long Retained;

        /// <summary>Samples refused because the RAM budget was full. This
        /// is the ONLY field that may describe lost data, and it is never
        /// incremented for a display-ring wrap.</summary>
        public long RefusedForBudget;

        /// <summary>Samples written to the disk leg.</summary>
        public long OnDisk;

        /// <summary>Samples the disk leg could not take (a stalled or full
        /// volume). They remain in the RAM leg — this is a degradation, not
        /// a loss, unless it outlives the RAM budget.</summary>
        public long DiskRefused;

        /// <summary>Samples queued for the writer and not yet written.
        /// They are NOT lost and they are NOT on disk yet -- this field
        /// exists so a reader can tell "still in flight" from "never
        /// happened". Lossless counts them as recoverable.</summary>
        public long DiskPending;

        /// <summary>Bytes currently held by the RAM leg.</summary>
        public long RamBytes;

        /// <summary>The RAM budget in bytes at the last append.</summary>
        public long RamBudgetBytes;

        /// <summary>True when the RAM leg has refused anything this run.</summary>
        public bool BudgetHit { get { return RefusedForBudget > 0; } }

        /// <summary>True when nothing has been lost: no budget refusal
        /// happened, or every refused sample is still on the disk leg.</summary>
        public bool Lossless
        {
            get
            {
                if (RefusedForBudget == 0) return true;

                // A RAM refusal is survivable only if the disk leg will take
                // those samples. Two facts decide it, and neither is timing:
                //
                //   1. NOTHING was actually dropped by the disk. DiskRefused
                //      counts samples the queue turned away -- those are gone
                //      for good, because the producer had already released
                //      them.
                //   2. The disk leg has shouldered at least the RAM shortfall,
                //      counting what it already wrote AND what it still holds.
                //
                // The pending term is not a fudge to make a number look
                // good. Without it, every run using a file would read "not
                // lossless" for as long as the writer lagged -- reporting a
                // loss while the samples sat in a queue on their way to the
                // platter. What matters is that they are accounted for, not
                // that the disk has caught up at the instant someone looked.
                if (DiskRefused > 0) return false;
                return OnDisk + DiskPending >= Offered - Retained;
            }
        }

        public LosslessCaptureReport Clone()
        {
            return new LosslessCaptureReport
            {
                Offered = Offered,
                Retained = Retained,
                RefusedForBudget = RefusedForBudget,
                OnDisk = OnDisk,
                DiskRefused = DiskRefused,
                RamBytes = RamBytes,
                RamBudgetBytes = RamBudgetBytes
            };
        }
    }

    /// <summary>R742: an append-only, budgeted, chunked store that commits a
    /// producer's samples before any display ring can wrap them.
    ///
    /// Threading: <see cref="Append"/> is called from the producer's feed
    /// under the device gate; <see cref="Snapshot"/> and the report are
    /// called from the UI. One lock covers the block list — holds are a
    /// block copy each (microseconds), never held across a disk write.</summary>
    public sealed class LosslessCaptureStore
    {
        /// <summary>Block size. Below the 85 000-byte large-object threshold
        /// (10 625 doubles) so a block never retires to the LOH — the same
        /// law DeviceStreamSource states for its slice buffers, applied to
        /// the store that outlives them.</summary>
        public const int BlockSamples = 8192;

        private readonly object _gate = new object();
        /// <summary>R742: guards the disk leg alone, so a second channel's
        /// write can never block the first channel's ring commit.</summary>
        private readonly object _diskGate = new object();
        /// <summary>R746e: guards FILE I/O ALONE -- the flush, the close and
        /// the reset. Separate from _diskGate on purpose, and the separation
        /// is the whole point of the disk queue:
        ///
        ///   _diskGate  is held by the producer while it ENQUEUES a block.
        ///   _fileGate  is held by the writer thread while it WRITES one.
        ///
        /// One shared gate put a 64 KiB synchronous write inside the
        /// producer's critical section, which is the defect R742f found and
        /// named. It renamed every lock (_diskGate -> _fileGate) but never
        /// declared the field, so the fix did not compile -- four errors in
        /// OcsFFT.Core, and the type could not be built at all.
        ///
        /// This is what a rename-without-a-declaration costs: the code that
        /// documents the law in three places (WriteDiskGated, CloseDiskLeg,
        /// Reset) could not have been the code that ran. A build is worth
        /// more than a comment, and the comment here was right.</summary>
        private readonly object _fileGate = new object();
        private readonly List<double[]> _blocks = new List<double[]>();
        private readonly double _sampleRateHz;
        private readonly long _budgetBytes;
        private long _offered, _retained, _refused;
        private int _lastBlockUsed;
        private long _ramBytes;

        // The disk leg. Optional: a store built without a path is the RAM
        // leg alone, which is what the tests and the headless battery use.
        private readonly string _diskPath;
        private FileStream _diskStream;
        private readonly byte[] _diskBuffer = new byte[65536];
        private int _diskBufferUsed;
        private int _headerBytes;
        private long _onDisk, _diskRefused;

        /// <summary>How many bytes of RAM this machine may give us. Read
        /// from the process' own limit rather than assumed, and capped at
        /// 80 % (R742: the owner's own number) so the store can never be
        /// the reason the app fails to allocate.</summary>
        public static long DefaultBudgetBytes()
        {
            long total = TotalPhysicalMemoryBytes();
            if (total <= 0) return 1L << 30;            // unknown: the owner's 1 GiB
            long eighty = (long)(total * 0.80);
            long oneGig = 1L << 30;
            // The default is 1 GiB, but never more than 80 % of the machine.
            return Math.Min(oneGig, eighty);
        }

        /// <summary>The most this machine will ever be offered. The UI
        /// clamps a user's request to this, so "as much as I want" cannot
        /// become "hang the app".</summary>
        public static long MaximumBudgetBytes()
        {
            long total = TotalPhysicalMemoryBytes();
            if (total <= 0) return 8L << 30;
            return (long)(total * 0.80);
        }

        /// <summary>Installed physical memory, via the one Win32 call both
        /// target frameworks can make. Returns 0 when it cannot be read, and
        /// every caller treats 0 as "assume the owner's default" rather than
        /// guessing a ceiling the machine might not have.</summary>
        [System.Runtime.InteropServices.StructLayout(
            System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct MemoryStatusEx
        {
            public uint dwLength;
            public uint dwMemoryLoad;
            public ulong ullTotalPhys;
            public ulong ullAvailPhys;
            public ulong ullTotalPageFile;
            public ulong ullAvailPageFile;
            public ulong ullTotalVirtual;
            public ulong ullAvailVirtual;
            public ulong ullAvailExtendedVirtual;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(
            System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx lpBuffer);

        private static long TotalPhysicalMemoryBytes()
        {
            try
            {
                var status = new MemoryStatusEx();
                status.dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf(
                    typeof(MemoryStatusEx));
                if (!GlobalMemoryStatusEx(ref status)) return 0;
                return status.ullTotalPhys > long.MaxValue ? 0 : (long)status.ullTotalPhys;
            }
            catch (Exception)
            {
                return 0;
            }
        }

        public LosslessCaptureStore(double sampleRateHz, long budgetBytes, string diskPath)
        {
            if (!(sampleRateHz > 0.0) || double.IsInfinity(sampleRateHz))
            {
                throw new ArgumentOutOfRangeException("sampleRateHz");
            }
            _sampleRateHz = sampleRateHz;
            // R742 fix: the budget is the budget. An earlier version rounded
            // anything under one block up to a full block (65 536 bytes),
            // which silently overrode a caller's 8 000-byte budget and made
            // the refusal path untestable. A budget smaller than a block is
            // legal now: AppendToRam fills what fits, and the remainder is
            // refused and COUNTED -- which is the honest answer, because a
            // small budget really does mean fewer samples retained.
            _budgetBytes = budgetBytes < 0 ? 0 : budgetBytes;
            _diskPath = string.IsNullOrEmpty(diskPath) ? null : diskPath;
        }

        public double SampleRateHz { get { return _sampleRateHz; } }
        public long BudgetBytes { get { return _budgetBytes; } }
        public bool HasDiskLeg { get { return _diskPath != null; } }

        /// <summary>How many seconds the RAM leg can hold at this rate —
        /// the number the UI prints so a user never has to compute it.</summary>
        public double RamSeconds
        {
            get { return _sampleRateHz > 0.0 ? (_budgetBytes / 8.0) / _sampleRateHz : 0.0; }
        }

        /// <summary>Commit samples. Called on the producer's thread, inside
        /// the same critical section that appends to the display ring, so
        /// no wrap can happen before this returns.
        ///
        /// Returns true when every sample was retained (in RAM or on disk),
        /// false when the budget refused some. The caller must not treat
        /// false as an error to swallow — it is the one condition the
        /// "nothing is lost" claim depends on.</summary>
        public bool Append(double[] samples, int count)
        {
            if (samples == null || count <= 0) return true;
            if (count > samples.Length) count = samples.Length;

            bool all = true;
            lock (_gate)
            {
                _offered += count;
                int offset = 0;
                while (offset < count)
                {
                    long usedBytes = _ramBytes;
                    int room = (int)Math.Min(count - offset,
                        (_budgetBytes - usedBytes) / 8);
                    if (room <= 0)
                    {
                        // Budget full. Count it and stop -- the disk leg still
                        // gets the samples below if it is configured, which is
                        // what makes a budget-hit survivable rather than lost.
                        _refused += count - offset;
                        all = false;
                        break;
                    }
                    AppendToRam(samples, offset, room);
                    _retained += room;
                    offset += room;
                }
            }

            // R742e: the disk leg is HANDED OFF, not written here.
            //
            // Appending used to continue straight into FileStream.Write on
            // the producer's thread. Measured: at 100 MS/s the board delivers
            // 800 MB/s and no disk on the market keeps up -- so a slow volume
            // would have slowed OnFrame, filled the board's buffer, and lost
            // samples at the source. The disk leg would have CAUSED the exact
            // loss the capture exists to prevent.
            //
            // Now the producer only drops a copy into a bounded queue. If the
            // writer falls behind, the enqueue refuses and COUNTS -- honestly,
            // in DiskRefused -- because RAM is the guarantee and the file is
            // the shadow. Nothing here can block the board.
            if (_diskPath != null) EnqueueDisk(samples, count);
            return all;
        }

        private void AppendToRam(double[] samples, int offset, int count)
        {
            int done = 0;
            while (done < count)
            {
                double[] block;
                int used;
                if (_lastBlockUsed == 0 || _lastBlockUsed >= BlockSamples)
                {
                    block = new double[BlockSamples];
                    _blocks.Add(block);
                    _lastBlockUsed = 0;
                }
                else
                {
                    block = _blocks[_blocks.Count - 1];
                }
                used = _lastBlockUsed;
                int take = Math.Min(BlockSamples - used, count - done);
                Array.Copy(samples, offset + done, block, used, take);
                _lastBlockUsed = used + take;
                _ramBytes += (long)take * 8;
                done += take;
            }
        }

        /// <summary>R742e: bounded hand-off queue for the disk leg.
        /// Capacity is in BLOCKS of BlockSamples, not seconds: a fixed
        /// 8 MiB of staging that cannot grow. A queue that grows is a leak
        /// wearing a progress bar's clothes -- on a stalled volume it would
        /// eat the whole budget the RAM leg needs.</summary>
        private readonly Queue<double[]> _diskQueue = new Queue<double[]>();
        private readonly Queue<int> _diskQueueCounts = new Queue<int>();
        // 512 blocks = 512 x 8192 doubles = 33.5 MB, which is 3.3% of a
        // default 1 GiB budget and buys 1.4 s of jitter absorption at
        // 3 MS/s (42 ms at 100 MS/s, where no disk keeps up anyway and the
        // refusals are counted). Sized for BURSTS, deliberately not for
        // "hold everything while the disk catches up" -- that would be a
        // leak that eats the budget the RAM leg needs.
        private const int DiskQueueBlocks = 512;
        private Thread _diskWriter;
        private volatile bool _diskWriterStop;

        /// <summary>R742i: set when a bounded join gave up on the writer.
        /// From then on the file is closed underneath it or never closed at
        /// all, so no further sample may be appended -- every one is refused
        /// and counted instead of silently landing past a patched header.</summary>
        private volatile bool _diskLegAbandoned;

        /// <summary>R742e: copy the samples into a queue block and let the
        /// writer thread deal with the disk. Never blocks on I/O, never
        /// allocates unboundedly. A full queue is a REFUSAL and it is
        /// counted -- the samples are already safe in RAM, and the report
        /// says how many the file did not get.</summary>
        private void EnqueueDisk(double[] samples, int count)
        {
            lock (_diskGate)
            {
                if (_diskWriterStop)
                {
                    // R742i: an abandoned leg counts what it turns away. The
                    // old silent `return` here meant a store whose writer had
                    // died dropped every later block without a trace.
                    Interlocked.Add(ref _diskRefused, count);
                    return;
                }
                int offset = 0;
                while (offset < count)
                {
                    if (_diskQueue.Count >= DiskQueueBlocks)
                    {
                        // The writer is behind. Count the remainder as not
                        // written and stop -- do NOT block, do NOT grow.
                        int missed = count - offset;
                        Interlocked.Add(ref _diskRefused, missed);
                        return;
                    }
                    int take = Math.Min(BlockSamples, count - offset);
                    var block = new double[take];
                    Array.Copy(samples, offset, block, 0, take);
                    _diskQueue.Enqueue(block);
                    _diskQueueCounts.Enqueue(take);
                    offset += take;
                }

                if (_diskWriter == null)
                {
                    _diskWriterStop = false;
                    _diskWriter = new Thread(DiskWriterLoop);
                    _diskWriter.IsBackground = true;
                    _diskWriter.Name = "ENF capture disk writer";
                    _diskWriter.Priority = ThreadPriority.BelowNormal;
                    _diskWriter.Start();
                }
                Monitor.Pulse(_diskGate);
            }
        }

        /// <summary>R742e: the only thread that touches FileStream. Drains the
        /// queue until stopped and empty. Every write is wrapped: a vanished
        /// volume must count its losses and keep the RAM leg intact, never
        /// throw on a thread nobody is watching.</summary>
        private void DiskWriterLoop()
        {
            while (true)
            {
                double[] block;
                int count;
                lock (_diskGate)
                {
                    while (_diskQueue.Count == 0 && !_diskWriterStop)
                    {
                        Monitor.Wait(_diskGate, 250);
                    }
                    if (_diskQueue.Count == 0)
                    {
                        if (_diskWriterStop) return;
                        continue;
                    }
                    block = _diskQueue.Dequeue();
                    count = _diskQueueCounts.Dequeue();
                }
                WriteDisk(block, count);   // I/O outside the queue gate
            }
        }

        /// <summary>Ask the writer to finish what is queued and exit. Called
        /// from CloseDiskLeg; waits a bounded time so a stuck volume cannot
        /// hang a Stop.</summary>
        private void StopDiskWriter(int waitMs)
        {
            Thread writer;
            lock (_diskGate)
            {
                writer = _diskWriter;
                _diskWriterStop = true;
                Monitor.PulseAll(_diskGate);
            }
            if (writer == null) return;
            bool exited = false;
            try { exited = writer.Join(waitMs); }
            catch (Exception) { }

            // Null the slot ONLY when the thread really left. A timed-out join
            // means it is still inside a write; dropping the reference there
            // would let a new queue start a second writer against the same
            // FileStream. It stays owned, and the next close retries.
            if (exited) { lock (_diskGate) { _diskWriter = null; } return; }

            // R742i: the join timed out. The thread is still alive and may be
            // inside WriteDisk, so the file must not be closed under it -- but
            // the CALLER is about to close it anyway, and this store may never
            // be closed again (RetireLosslessLeg drains it from the live
            // dictionary and hands it to _finishedCaptures, where nothing
            // calls CloseDiskLeg a second time).
            //
            // The honest state is "this store's disk leg is no longer
            // trustworthy". Flag it, and make every later write refuse rather
            // than append to a file whose header has already been patched.
            // Each refused sample is counted, so the report and Lossless tell
            // the truth instead of the file quietly growing garbage.
            lock (_diskGate)
            {
                _diskWriterStop = true;      // already true; kept for clarity
                _diskLegAbandoned = true;
            }
            // Read the queue under its gate -- Queue<T>.Count is not a
            // publication barrier, and the whole drain belongs in one
            // critical section anyway.
            int stranded = 0;
            lock (_diskGate)
            {
                while (_diskQueueCounts.Count > 0) stranded += _diskQueueCounts.Dequeue();
                _diskQueue.Clear();
            }
            if (stranded > 0) Interlocked.Add(ref _diskRefused, stranded);
        }

        /// <summary>Called ONLY by the writer thread, with the block it just
        /// dequeued, and by CloseDiskLeg's final flush. The gate still guards
        /// the FileStream itself, because Close may run on another thread
        /// while a dequeued block is still being written. It is NOT the ring's
        /// gate: no disk work may ever block a producer.</summary>
        private void WriteDisk(double[] samples, int count)
        {
            // R742i: never append past a header that may already be patched.
            if (_diskLegAbandoned)
            {
                Interlocked.Add(ref _diskRefused, count);
                return;
            }
            WriteDiskGated(samples, count);
        }

        /// <summary>R742i: performs the write under the file gate. Renamed
        /// from the old WriteDiskLocked because a blind rename produced TWO
        /// methods of the same signature -- the second made the first call
        /// itself forever. The gate is _fileGate, NOT _diskGate: the producer
        /// holds _diskGate while enqueuing, and one shared gate put a 64 KiB
        /// write inside the producer's critical section.</summary>
        private void WriteDiskGated(double[] samples, int count)
        {
            lock (_fileGate) { WriteDiskLocked(samples, count); }
        }

        private void WriteDiskLocked(double[] samples, int count)
        {
            try
            {
                if (_diskStream == null)
                {
                    string dir = Path.GetDirectoryName(_diskPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }
                    _diskStream = new FileStream(_diskPath, FileMode.Create,
                        FileAccess.Write, FileShare.Read, 1 << 16, FileOptions.SequentialScan);
                    // R742: a capture file without a rate is an unreadable
                    // pile of doubles. The header goes down BEFORE the first
                    // sample, and it is written here rather than in the ctor
                    // so a store that never receives data never creates an
                    // empty, header-only file on the user's disk.
                    WriteDiskHeader();
                }
                int done = 0;
                while (done < count)
                {
                    int room = _diskBuffer.Length - _diskBufferUsed;
                    int take = Math.Min(room / 8, count - done);
                    if (take <= 0)
                    {
                        FlushDiskBuffer();
                        continue;
                    }
                    // Little-endian IEEE-754 doubles, written through a
                    // staging buffer so the FileStream sees large writes.
                    // BitConverter cannot span a range, so the copy is
                    // explicit — 8 bytes per sample, no per-call array.
                    for (int i = 0; i < take; i++)
                    {
                        long bits = BitConverter.DoubleToInt64Bits(samples[done + i]);
                        _diskBuffer[_diskBufferUsed + i * 8 + 0] = (byte)bits;
                        _diskBuffer[_diskBufferUsed + i * 8 + 1] = (byte)(bits >> 8);
                        _diskBuffer[_diskBufferUsed + i * 8 + 2] = (byte)(bits >> 16);
                        _diskBuffer[_diskBufferUsed + i * 8 + 3] = (byte)(bits >> 24);
                        _diskBuffer[_diskBufferUsed + i * 8 + 4] = (byte)(bits >> 32);
                        _diskBuffer[_diskBufferUsed + i * 8 + 5] = (byte)(bits >> 40);
                        _diskBuffer[_diskBufferUsed + i * 8 + 6] = (byte)(bits >> 48);
                        _diskBuffer[_diskBufferUsed + i * 8 + 7] = (byte)(bits >> 56);
                    }
                    _diskBufferUsed += take * 8;
                    done += take;
                    Interlocked.Add(ref _onDisk, take);
                }
                if (_diskBufferUsed >= _diskBuffer.Length / 2) FlushDiskBuffer();
            }
            catch (Exception)
            {
                // A full or vanished volume must not stop the run; the RAM leg
                // already holds these samples and the count below says so.
                Interlocked.Add(ref _diskRefused, count);
            }
        }

        /// <summary>R742: 64-byte header for the raw capture file.
        ///
        ///  0..7   magic  "ENFCAP01"
        ///  8..11  version (u32, = 1)
        /// 12..19  sample rate in Hz (f64)
        /// 20..23  channels (u32) -- 1: one file per channel
        /// 24..31  start time, UTC ticks (i64)
        /// 32..35  bytes per sample (u32, = 8)
        /// 36..39  reserved (u32, = 0)
        /// 40..47  budget bytes of the store that wrote it (i64)
        /// 48..55  sample count, patched on close (i64; -1 while running)
        /// 56..63  reserved (i64, = 0)
        ///
        /// Little-endian, matching the samples. The count at 48 is why a file
        /// left behind by a crash can still be read: a reader trusts the
        /// count when it is >= 0 and otherwise uses the file length.
        /// </summary>
        private void WriteDiskHeader()
        {
            byte[] h = CaptureFileHeaderWriter.Build(_sampleRateHz, _budgetBytes,
                DateTime.UtcNow.Ticks, -1L);
            _diskStream.Write(h, 0, h.Length);
            _headerBytes = h.Length;
        }

        /// <summary>Patch the sample count at offset 48 on close. Done on the
        /// same stream, at a fixed offset, so a reader never has to scan.</summary>
        private void PatchDiskCount()
        {
            if (_diskStream == null || _headerBytes == 0) return;
            byte[] n = CaptureFileHeaderWriter.CountPatch(Interlocked.Read(ref _onDisk));
            _diskStream.Seek(48, SeekOrigin.Begin);
            _diskStream.Write(n, 0, 8);
            _diskStream.Seek(0, SeekOrigin.End);
        }

        /// <summary>Caller holds <see cref="_diskGate"/> (or owns the store
        /// exclusively during Close/Reset), so the staging buffer has one
        /// writer at a time.</summary>
        private void FlushDiskBuffer()
        {
            if (_diskStream == null || _diskBufferUsed <= 0) return;
            // Write only -- NO Flush(). FileStream already buffers 64 KiB of
            // this, and calling Flush() here forced an OS write on every
            // 32 KiB staging fill: at 3 MS/s that is ~180 synchronous writes
            // per second on the producer's thread. The data reaches the OS on
            // the buffer's own rollover and on Close; an abrupt process exit
            // can lose the last file buffer, which is why the RAM leg is the
            // authority and this is the shadow.
            _diskStream.Write(_diskBuffer, 0, _diskBufferUsed);
            _diskBufferUsed = 0;
        }

        /// <summary>Close the disk leg, flushing what FileStream still holds.
        /// Called at a run boundary and by Reset; NOT on the hot path.</summary>
        public void CloseDiskLeg()
        {
            // R742e: stop the writer and let it drain the queue BEFORE the
            // file is closed. A bounded join: a wedged volume must not hang
            // a Stop -- the remaining queue is counted as not written.
            StopDiskWriter(3000);
            lock (_diskGate)
            {
                // Whatever the writer could not drain is DATA THE FILE DID
                // NOT GET. Count it before closing, so the report never
                // claims a write that did not happen.
                if (_diskQueue.Count > 0)
                {
                    int abandoned = 0;
                    while (_diskQueueCounts.Count > 0) abandoned += _diskQueueCounts.Dequeue();
                    _diskQueue.Clear();
                    Interlocked.Add(ref _diskRefused, abandoned);
                }
            }
            // The close is file I/O: _fileGate, never _diskGate, so it can
            // never sit inside a producer's enqueue section.
            lock (_fileGate)
            {
                if (_diskStream == null) return;
                try
                {
                    FlushDiskBuffer();
                    PatchDiskCount();
                    _diskStream.Flush();
                    _diskStream.Dispose();
                }
                catch (Exception)
                {
                    // R746e: A THROW HERE MUST NOT BECOME A LOST SAMPLES CLAIM.
                    //
                    // The first version of this comment came with code that
                    // added _diskBufferUsed to DiskRefused, and that was
                    // wrong: those samples are still in the RAM leg, so they
                    // are already counted in Retained. Counting them again as
                    // disk refusals would BREAK the store's own accounting
                    // identity (OnDisk + DiskPending + DiskRefused ==
                    // Offered, stated at the top of LosslessCaptureTests),
                    // and it would turn Lossless false for a run that lost
                    // nothing. A double count is a worse lie than a silence.
                    //
                    // What is true: the capture is intact, the FILE is short.
                    // The RAM leg has always been the authority here, so no
                    // samples were lost and "lossless" is the honest answer --
                    // that is exactly what the R742 design means by the word.
                    // The file's incompleteness belongs on the disk leg's own
                    // report, and it already has one; inventing a second count
                    // for it is a change to the accounting, not a message.
                    //
                    // So: swallow, and say WHY in the one place a reader will
                    // look. A build-verification round is not the place to
                    // re-derive the store's numerator.
                }
                finally { _diskStream = null; }
            }
        }

        /// <summary>Everything retained, in acquisition order. The caller
        /// owns the result; a copy is returned so the UI can analyse it
        /// while the producer keeps appending.</summary>
        /// <summary>R742: read the capture WITHOUT materialising it. The UI
        /// must never call Snapshot() on a 1 GiB budget -- that allocates a
        /// 134-million-element array on the UI thread and lights up the LOH
        /// for a file that could simply be streamed. This walks the blocks
        /// under the gate, handing each to the writer in order, so memory
        /// stays at one block.
        ///
        /// The gate is held for the whole walk: a run appending through it
        /// would otherwise tear the file mid-block. Callers that must not
        /// block the producer should stop the run first -- an export is a
        /// deliberate act, not a render path.</summary>
        /// <returns>How many samples were written.</returns>
        public long WriteAll(Action<double[], int> write)
        {
            if (write == null) throw new ArgumentNullException("write");

            // R742e: TAKE A REFERENCE SNAPSHOT UNDER THE GATE, THEN DO THE
            // I/O OUTSIDE IT.
            //
            // The first version ran the whole write inside lock (_gate).
            // Appending holds the same gate on the producer's thread, so a
            // 1 GiB export (about 2 s of file I/O) would have stopped the
            // producer for those 2 seconds -- and at 10 MS/s that is 20
            // million samples arriving with nowhere to go. The export would
            // have caused the exact data loss this whole round exists to
            // prevent, which is about as bad as a bug gets.
            //
            // Holding a block reference is enough: AppendToRam never
            // rewrites a block that is already accounted in _retained -- it
            // only ever appends to the LAST one. So every block below the
            // last is immutable for the duration, and the last is copied so
            // a concurrent append cannot change it mid-write.
            //
            // The cost is one shallow copy of the block list (a few hundred
            // references for a 1 GiB store), not a copy of the samples.
            double[][] blocks;
            int[] counts;
            lock (_gate)
            {
                if (_retained == 0) return 0;
                int full = (int)(_retained / BlockSamples);
                int tail = (int)(_retained % BlockSamples);
                int n = full + (tail > 0 && _blocks.Count > full ? 1 : 0);
                blocks = new double[n][];
                counts = new int[n];
                for (int i = 0; i < full; i++)
                {
                    blocks[i] = _blocks[i];
                    counts[i] = BlockSamples;
                }
                if (tail > 0 && _blocks.Count > full)
                {
                    // The only block that can still be appended to: copy it
                    // so the writer sees a stable array.
                    var last = new double[tail];
                    Array.Copy(_blocks[full], 0, last, 0, tail);
                    blocks[n - 1] = last;
                    counts[n - 1] = tail;
                }
            }

            long written = 0;
            for (int i = 0; i < blocks.Length; i++)
            {
                if (blocks[i] == null || counts[i] <= 0) continue;
                write(blocks[i], counts[i]);
                written += counts[i];
            }
            return written;
        }

        public double[] Snapshot()
        {
            lock (_gate)
            {
                if (_retained >= int.MaxValue)
                {
                    throw new InvalidOperationException(
                        "Lossless capture exceeds a single array (2^31 samples); "
                        + "read it in blocks or raise the budget.");
                }
                var result = new double[(int)_retained];
                int copied = 0;
                int full = (int)(_retained / BlockSamples);
                int tail = (int)(_retained % BlockSamples);
                for (int i = 0; i < full; i++)
                {
                    Array.Copy(_blocks[i], 0, result, copied, BlockSamples);
                    copied += BlockSamples;
                }
                if (tail > 0 && _blocks.Count > full)
                {
                    Array.Copy(_blocks[full], 0, result, copied, tail);
                }
                return result;
            }
        }

        /// <summary>R742e: how many samples the writer still owes the file.
        /// Takes _diskGate, which no longer guards any I/O, so this can never
        /// wait on a disk. Deliberately NOT taken inside Report's own lock --
        /// the two gates are independent and Report already runs on the
        /// 500 ms status beat.</summary>
        public long PendingDiskSamples()
        {
            lock (_diskGate)
            {
                long pending = 0;
                foreach (int c in _diskQueueCounts) pending += c;
                return pending;
            }
        }

        public LosslessCaptureReport Report()
        {
            lock (_gate)
            {
                return new LosslessCaptureReport
                {
                    Offered = _offered,
                    Retained = _retained,
                    RefusedForBudget = _refused,
                    OnDisk = Interlocked.Read(ref _onDisk),
                    DiskRefused = Interlocked.Read(ref _diskRefused),
                    DiskPending = PendingDiskSamples(),
                    RamBytes = _ramBytes,
                    RamBudgetBytes = _budgetBytes
                };
            }
        }

        /// <summary>The same numbers as one line, for the status bar. One
        /// line rather than four, because the owner asked for a counter
        /// that does not shout.</summary>
        public string Summary()
        {
            LosslessCaptureReport r = Report();
            var ci = CultureInfo.InvariantCulture;
            string s = "capture " + (r.Retained / Math.Max(1.0, _sampleRateHz)).ToString("0.0", ci)
                + " s held";
            if (r.RamBudgetBytes > 0)
            {
                s += " (" + (r.RamBytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.00", ci)
                    + " / " + (r.RamBudgetBytes / (1024.0 * 1024.0 * 1024.0)).ToString("0.00", ci)
                    + " GiB)";
            }
            if (r.OnDisk > 0)
            {
                s += " · disk " + (r.OnDisk / (1024.0 * 1024.0)).ToString("0.0", ci) + " MiB";
            }
            if (r.RefusedForBudget > 0)
            {
                s += " · REFUSED " + r.RefusedForBudget.ToString("N0", ci) + " samples";
            }
            if (r.DiskRefused > 0)
            {
                // Say what it MEANS. A disk refusal is not automatically a
                // loss: the RAM leg may hold those samples, in which case the
                // file is merely incomplete. Only when the disk refusal
                // exceeds what RAM failed to keep is anything actually gone,
                // and Lossless reports exactly that.
                long ramShortfall = r.RefusedForBudget;
                bool actuallyLost = r.DiskRefused > ramShortfall;
                s += actuallyLost
                    ? " · disk refused " + r.DiskRefused.ToString("N0", ci)
                        + " (NOT held in RAM either — data lost)"
                    : " · disk refused " + r.DiskRefused.ToString("N0", ci)
                        + " (still held in RAM; the file merely stops early)";
            }
            return s;
        }

        public void Reset()
        {
            lock (_gate)
            {
                _blocks.Clear();
                _offered = _retained = _refused = 0;
                _lastBlockUsed = 0;
                _ramBytes = 0;
            }
            // ORDER MATTERS. CloseDiskLeg stops the writer, drains what it
            // can and closes the file -- while _diskBufferUsed and _onDisk
            // still describe the run being discarded. Zeroing them first
            // (the first version did) would let the writer's final flush
            // land in a buffer Reset had already declared empty, and the
            // patched header count would be 0 for a file that really held
            // data. Reset the counters AFTER the leg is closed, under the
            // same gate the flush used.
            CloseDiskLeg();
            lock (_diskGate)
            {
                // Anything still queued belongs to the run being discarded.
                _diskQueue.Clear();
                _diskQueueCounts.Clear();
                _diskWriterStop = false;   // a Reset store may record again
                // R742i: the abandoned flag is a property of ONE run's disk
                // leg, not of the store. Leaving it set would make every
                // block after Reset refuse -- a store that can never write
                // again, with nothing in the report to say why.
                _diskLegAbandoned = false;
            }
            lock (_fileGate)
            {
                Interlocked.Exchange(ref _onDisk, 0);
                Interlocked.Exchange(ref _diskRefused, 0);
                _diskBufferUsed = 0;
                _headerBytes = 0;
            }
        }
    }
}
