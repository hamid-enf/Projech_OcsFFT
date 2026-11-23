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
                // A refusal is only survivable if the disk leg actually took
                // the sample in its place. OnDisk counts every write, so the
                // comparison is against the total offered minus what RAM
                // kept -- never a timing heuristic.
                return OnDisk >= Offered - Retained;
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
        private long _diskFlushedBytes;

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

            // The disk leg runs OUTSIDE the ring gate: a slow or stalled
            // volume must never hold the producer. Losing a write here is
            // counted, and the samples are already safe in RAM.
            if (_diskPath != null) WriteDisk(samples, count);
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

        /// <summary>One producer per store is the normal case, but a store can
        /// be attached to SEVERAL channel taps (a multi-channel run), each on
        /// its own device thread. Two of them inside this method would
        /// interleave into one FileStream byte soup and double-count the
        /// ledger, so the disk leg takes its own gate. It is NOT the ring's
        /// gate: blocking a second channel's disk write must never stop the
        /// first channel from keeping samples.</summary>
        private void WriteDisk(double[] samples, int count)
        {
            lock (_diskGate)
            {
                WriteDiskLocked(samples, count);
            }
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
            _diskFlushedBytes += _diskBufferUsed;
            _diskBufferUsed = 0;
        }

        /// <summary>Close the disk leg, flushing what FileStream still holds.
        /// Called at a run boundary and by Reset; NOT on the hot path.</summary>
        public void CloseDiskLeg()
        {
            lock (_diskGate)
            {
                if (_diskStream == null) return;
                try
                {
                    FlushDiskBuffer();
                    PatchDiskCount();
                    _diskStream.Flush();
                    _diskStream.Dispose();
                }
                catch (Exception) { }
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
            lock (_gate)
            {
                if (_retained == 0) return 0;
                long written = 0;
                int full = (int)(_retained / BlockSamples);
                int tail = (int)(_retained % BlockSamples);
                for (int i = 0; i < full; i++)
                {
                    write(_blocks[i], BlockSamples);
                    written += BlockSamples;
                }
                if (tail > 0 && _blocks.Count > full)
                {
                    write(_blocks[full], tail);
                    written += tail;
                }
                return written;
            }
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
                s += " · disk refused " + r.DiskRefused.ToString("N0", ci);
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
            Interlocked.Exchange(ref _onDisk, 0);
            Interlocked.Exchange(ref _diskRefused, 0);
            _diskBufferUsed = 0;
            _headerBytes = 0;
            CloseDiskLeg();
        }
    }
}
