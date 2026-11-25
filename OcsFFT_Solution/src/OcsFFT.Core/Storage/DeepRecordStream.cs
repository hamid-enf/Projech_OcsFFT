// =====================================================================
// ENF OcsFFT — Core / Storage / DeepRecordStream.cs
// ---------------------------------------------------------------------
// THE DISK LAYER (Round 3 of the shared-axis rewrite).
//
// NAME. This is DeepRecordStream, NOT DeepRecorder, because
// Enf.OcsFFT.Core.Capture ALREADY has a DeepRecorder (one file, whole-
// waveform capture with a checksum and a gap ledger). SelfTestCases.cs
// imports BOTH Core.Capture and Core.Storage, so a second DeepRecorder
// would have made every mention ambiguous (CS0104) across thousands of
// existing lines. Two classes with one name in two neighbour namespaces
// is the same defect as two clocks with one "current": the reader cannot
// tell which one a line means. The existing class is untouched; this one
// is named for what it actually is -- a continuous multi-channel stream.
//
// Round 2 bounded the live view in time. That bound is correct for a
// LIVE VIEW and fatal for a RECORD: a staged sample evicted while nobody
// is writing it is gone. This file is the destination that makes the
// live bound safe — the user's own words: «محدودیت حافظه رو میتونیم دور
// بزنیم روی دیسک».
//
// WHAT THE RESEARCH DECIDED
//
//   * Binary, never CSV. Keysight's own manual and the field consensus:
//     "CSV is always a bad format for numerical data ... use the BINARY
//     format." CSV costs 10-20x the bytes and cannot be streamed.
//   * A SEPARATE WRITER THREAD draining a bounded queue — the PicoSDK
//     pattern that sustains multi-hour capture at 1 MS/s on NVMe. The
//     acquisition path must never wait on a disk.
//   * "no limit on total duration of capture" — the record is limited by
//     the PC's disk, not by the on-board buffer that bounded Round 2.
//
// WHAT THIS FILE ADDS THAT THE REFERENCES DO NOT
//
// Every reference above records ONE stream. This application records
// several channels of ONE acquisition, and Round 1 established that
// those channels share ONE sample index. So the record is keyed to that
// SAME index and a hole is recorded as a HOLE (an index discontinuity),
// never sewn. Round 1 removed the per-channel X from memory; this keeps
// it off the disk too — a disk layer with its own per-channel clock
// would have reintroduced the exact defect one layer lower.
//
// THE FORMAT (v1). A 4 KiB text header (one page, so the first sample
// starts on a page boundary), then per-channel chunks appended as they
// arrive:
//
//     header (4096 B)
//     [chunk]  ch:u16  reserved:u16  count:u32  wireStart:i64  payload:count x f64
//     ...
//     tail: "ENFDEEP1.end" + samples/dropped/holes/faults + one line per hole
//
// A chunk carries the SHARED device index of its first sample, so a
// reader can place every channel on the one timeline without any
// per-channel X stored in the file. Binary, little-endian, no CSV.
//
// THREADING
//
//   Append()   — any thread; copies into a bounded queue, returns at once,
//                NEVER blocks on I/O. Queue-full samples are dropped and
//                COUNTED (Round 2's policy, one layer down).
//   writer     — one background thread, the only owner of the FileStream.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Enf.OcsFFT.Core.Storage
{
    /// <summary>
    /// A binary record of one acquisition's channels, keyed to the SHARED
    /// device sample index. Written by its own thread so acquisition never
    /// waits on a disk.
    /// </summary>
    public sealed class DeepRecordStream : IDisposable
    {
        public const string Magic = "ENFDEEP1";

        /// <summary>Bytes per recorded sample (little-endian float64: the
        /// ADC's own resolution, no quantisation decision at record time).</summary>
        public const int BytesPerSample = 8;

        /// <summary>Fixed header size — one page, so the first sample begins
        /// on a page boundary and any reader can seek straight to it.</summary>
        public const int HeaderBytes = 4096;

        /// <summary>Per-chunk frame: 2 + 2 + 4 + 8 = 16 bytes.</summary>
        public const int ChunkHeaderBytes = 16;

        /// <summary>Queue depth in SAMPLES across all channels. 8 MS is
        /// ~0.86 s at 2.994 MS/s on two channels — long enough to ride out
        /// an SSD hiccup, short enough that a stopped disk cannot eat RAM.</summary>
        public const int DefaultQueueSamples = 8 * 1024 * 1024;
        // Every run records at ADC rate. Keep a volume reserve for Windows
        // and the closing ledger so recording cannot fill the last free bytes.
        private const long DiskFreeReserveBytes = 512L * 1024L * 1024L;
        private const long ClosingLedgerReserveBytes = 64L * 1024L * 1024L;

        /// <summary>One queued chunk. A STRUCT, not a smuggled double[]: the
        /// wire index is a long and a float64 container cannot hold every one.</summary>
        private struct Chunk
        {
            public int Channel;
            public long WireStart;
            public double[] Payload;
            public int Count;
        }

        private readonly object _gate = new object();
        private readonly Queue<Chunk> _queue = new Queue<Chunk>();
        private readonly Dictionary<int, Stack<double[]>> _freePayloads =
            new Dictionary<int, Stack<double[]>>();
        private long _freePayloadSamples;
        private const int MaxFreePayloadSamples = 1 << 20; // 8 MiB at float64
        private byte[] _writeBuffer = new byte[1 << 16];
        private readonly int _queueCapSamples;
        private readonly long _maxFileBytes;
        private long _acceptedFileBytes;
        private bool _spaceLimitReached;
        private string _writeError;

        private readonly string _path;
        private readonly int _channels;
        private readonly double _sampleRateHz;
        private FileStream _stream;
        private readonly Thread _thread;
        private volatile bool _stop;
        private bool _closed;
        private bool _faulted;
        private long _lastFlushMs;

        private long _queuedSamples;
        private long _writtenSamples;
        private long _droppedSamples;
        private long _writeFaults;
        private long _holes;

        private readonly long[] _expectedIndex;     // per channel: next device index expected
        private readonly long[] _writtenByChannel;  // per channel: samples ACTUALLY on disk
        // Per-channel queued-but-not-yet-written samples, so the hole ledger
        // states the ordinal in the FILE, not in the queue. Without this the
        // ledger would describe a record that includes chunks never written.
        private readonly long[] _pendingFor;
        private readonly List<long[]> _holeLedger = new List<long[]>();   // {ch, wireStart, ordinal}

        public DeepRecordStream(string path, int channels, double sampleRateHz, int queueSamples)
        {
            if (string.IsNullOrEmpty(path)) throw new ArgumentNullException("path");
            if (channels < 1) throw new ArgumentOutOfRangeException("channels");
            if (!(sampleRateHz > 0) || double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz))
                throw new ArgumentOutOfRangeException("sampleRateHz");
            _path = path;
            _channels = channels;
            _sampleRateHz = sampleRateHz;
            _queueCapSamples = queueSamples > 0 ? queueSamples : DefaultQueueSamples;

            long availableBytes;
            try
            {
                string root = System.IO.Path.GetPathRoot(System.IO.Path.GetFullPath(path));
                if (string.IsNullOrEmpty(root))
                    throw new IOException("The recording path has no volume root.");
                availableBytes = new DriveInfo(root).AvailableFreeSpace;
            }
            catch (Exception ex)
            {
                throw new IOException("Deep record refused: available disk space could not be measured.", ex);
            }
            long fileBudget = availableBytes - DiskFreeReserveBytes - ClosingLedgerReserveBytes;
            if (fileBudget <= HeaderBytes + ChunkHeaderBytes)
            {
                throw new IOException("Deep record refused: at least "
                    + ((DiskFreeReserveBytes + ClosingLedgerReserveBytes) / (1024L * 1024L)).ToString(CultureInfo.InvariantCulture)
                    + " MiB must remain free on the recording volume.");
            }
            _maxFileBytes = fileBudget;

            _expectedIndex = new long[channels];
            _writtenByChannel = new long[channels];
            _pendingFor = new long[channels];
            for (int c = 0; c < channels; c++) _expectedIndex[c] = long.MinValue;

            _stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.Read,
                1 << 16, FileOptions.SequentialScan);
            WriteHeader();
            _acceptedFileBytes = HeaderBytes;
            _thread = new Thread(WriterLoop);
            _thread.IsBackground = true;
            _thread.Name = "OcsFFT.DeepRecordStream";
            _thread.Start();
        }

        // ------------------------------------------------------------------
        // Public state — everything a UI must be able to state honestly.
        // ------------------------------------------------------------------

        public string Path { get { return _path; } }
        public int Channels { get { return _channels; } }
        public long WrittenSamples { get { lock (_gate) { return _writtenSamples; } } }
        public long DroppedSamples { get { lock (_gate) { return _droppedSamples; } } }
        public long WriteFaults { get { lock (_gate) { return _writeFaults; } } }
        public long Holes { get { lock (_gate) { return _holes; } } }
        public long MaxFileBytes { get { return _maxFileBytes; } }
        public bool SpaceLimitReached { get { lock (_gate) { return _spaceLimitReached; } } }
        public string WriteError { get { lock (_gate) { return _writeError; } } }
        public bool IsRecording { get { lock (_gate) { return !_closed && !_faulted && !_spaceLimitReached; } } }

        /// <summary>Aggregate channel-seconds stored on disk. For a two-channel
        /// run this is twice the wall-clock duration by design.</summary>
        public double RecordedSeconds { get { return WrittenSamples / _sampleRateHz; } }

        /// <summary>Wall-clock duration represented by the sum of all channels.</summary>
        public double WallDurationSeconds
        {
            get { return WrittenSamples / (_sampleRateHz * _channels); }
        }

        /// <summary>Bytes per second this layer must sustain. The number an
        /// SSD spec sheet talks about.</summary>
        public static double BytesPerSecond(double rateHz, int channels)
        {
            return rateHz * channels * BytesPerSample;
        }

        /// <summary>Bytes on disk for a duration. The whole point of this
        /// layer: 10 MS/s x 2 ch x 8 B = 160 MB/s = 576 GB/h — large, but
        /// BOUNDED and knowable BEFORE the run, unlike RAM growth, which is
        /// bounded only by when the process dies.</summary>
        public static double BytesFor(double seconds, double rateHz, int channels)
        {
            return seconds * rateHz * channels * BytesPerSample;
        }

        // ------------------------------------------------------------------
        // Append
        // ------------------------------------------------------------------

        /// <summary>
        /// Record one channel's chunk, tagged with the SHARED device index of
        /// its first sample. Returns false when the chunk was dropped because
        /// the write queue is full (already counted).
        ///
        /// The shared index is what makes the record trustworthy: a chunk that
        /// does not continue where the last one ended opens a HOLE in the
        /// ledger instead of being sewn onto the previous tail — the R282ac
        /// lesson moved to disk (counting samples hid a wire gap and the trace
        /// showed a phase jump where the wire had honestly lost data).
        /// </summary>
        public bool Append(int channel, long wireStartIndex, double[] samples, int count)
        {
            if (samples == null || count <= 0) return true;
            if (count > samples.Length) count = samples.Length;
            if (channel < 0 || channel >= _channels) throw new ArgumentOutOfRangeException("channel");

            long frameBytes = ChunkHeaderBytes + (long)count * BytesPerSample;
            lock (_gate)
            {
                // Check BEFORE allocating the copy. Once the disk writer has
                // faulted or the safety budget is reached, the acquisition
                // path only counts the refused chunk; it does not keep
                // allocating arrays or feeding a dead writer.
                if (_closed || _faulted || _spaceLimitReached)
                {
                    _droppedSamples += count;
                    return false;
                }
                if (_queuedSamples + count > _queueCapSamples)
                {
                    _droppedSamples += count;
                    return false;
                }
                if (_acceptedFileBytes > _maxFileBytes - frameBytes)
                {
                    _spaceLimitReached = true;
                    _droppedSamples += count;
                    return false;
                }
            }

            double[] copy;
            lock (_gate) { copy = RentPayloadLocked(count); }
            if (copy == null) copy = new double[count];
            try
            {
                Array.Copy(samples, 0, copy, 0, count);
            }
            catch
            {
                lock (_gate) { ReturnPayloadLocked(copy); }
                throw;
            }

            lock (_gate)
            {
                // A second check closes the race with another channel filling
                // the queue or reaching the disk budget while this copy was
                // being made. A refused copy returns to the bounded pool.
                if (_closed || _faulted || _spaceLimitReached)
                {
                    _droppedSamples += count;
                    ReturnPayloadLocked(copy);
                    return false;
                }
                if (_queuedSamples + count > _queueCapSamples)
                {
                    _droppedSamples += count;
                    ReturnPayloadLocked(copy);
                    return false;
                }
                if (_acceptedFileBytes > _maxFileBytes - frameBytes)
                {
                    _spaceLimitReached = true;
                    _droppedSamples += count;
                    ReturnPayloadLocked(copy);
                    return false;
                }

                long expected = _expectedIndex[channel];
                if (expected != long.MinValue && wireStartIndex != expected)
                {
                    _holes++;
                    if (_holeLedger.Count < 1 << 20)
                    {
                        _holeLedger.Add(new long[]
                        {
                            channel, wireStartIndex, _writtenByChannel[channel] + _pendingFor[channel]
                        });
                    }
                }
                _expectedIndex[channel] = wireStartIndex + count;
                _queue.Enqueue(new Chunk { Channel = channel, WireStart = wireStartIndex, Payload = copy, Count = count });
                _queuedSamples += count;
                _pendingFor[channel] += count;
                _acceptedFileBytes += frameBytes;
                Monitor.Pulse(_gate);
                return true;
            }
        }

        // ------------------------------------------------------------------
        // The writer thread — the only owner of the FileStream.
        // ------------------------------------------------------------------

        private void WriterLoop()
        {
            while (true)
            {
                Chunk chunk = default(Chunk);
                bool has = false;
                lock (_gate)
                {
                    while (_queue.Count == 0 && !_stop) Monitor.Wait(_gate, 250);
                    if (_queue.Count > 0)
                    {
                        chunk = _queue.Dequeue();
                        _queuedSamples -= chunk.Count;
                        _pendingFor[chunk.Channel] -= chunk.Count;
                        has = true;
                    }
                    else if (_stop) break;
                }
                if (!has) continue;
                try
                {
                    // ONE write call for the whole chunk. A per-sample
                    // BinaryWriter.Write(double) is a virtual call through a
                    // wrapper — at 10 MS/s x 2 ch that is 20M of them per
                    // second, which is the difference between recording and
                    // not. The chunk is converted once and written once.
                    WriteChunk(chunk);
                    lock (_gate)
                    {
                        _writtenSamples += chunk.Count;
                        _writtenByChannel[chunk.Channel] += chunk.Count;
                        ReturnPayloadLocked(chunk.Payload);
                    }
                }
                catch (Exception ex)
                {
                    lock (_gate)
                    {
                        MarkWriteFaultLocked(ex);
                        // One failed write is terminal. Do not retry every
                        // queued chunk against a full volume: count the
                        // in-flight and queued samples, release their arrays,
                        // and let scope acquisition continue without a storm
                        // of repeated IOExceptions.
                        _droppedSamples += chunk.Count;
                        ReturnPayloadLocked(chunk.Payload);
                        while (_queue.Count > 0)
                        {
                            Chunk pending = _queue.Dequeue();
                            _queuedSamples -= pending.Count;
                            _pendingFor[pending.Channel] -= pending.Count;
                            _droppedSamples += pending.Count;
                            ReturnPayloadLocked(pending.Payload);
                        }
                        _stop = true;
                        Monitor.PulseAll(_gate);
                    }
                    break;
                }
            }
        }

        // Caller holds _gate. The first failure is retained; repeated
        // close/dispose failures must not overwrite the original cause.
        private void MarkWriteFaultLocked(Exception ex)
        {
            if (!_faulted)
            {
                _writeFaults++;
                _writeError = ex.GetType().Name + ": " + ex.Message;
            }
            _faulted = true;
        }

        private void WriteChunk(Chunk chunk)
        {
            int frame = ChunkHeaderBytes + chunk.Count * BytesPerSample;
            // One writer owns this scratch buffer. FileStream.Write is
            // synchronous, so these bytes are no longer borrowed on return.
            if (frame > _writeBuffer.Length) Array.Resize(ref _writeBuffer, frame);
            byte[] buf = _writeBuffer;
            buf[0] = (byte)(chunk.Channel & 0xFF);
            buf[1] = (byte)((chunk.Channel >> 8) & 0xFF);
            buf[2] = 0; buf[3] = 0;   // reserved
            buf[4] = (byte)(chunk.Count & 0xFF);
            buf[5] = (byte)((chunk.Count >> 8) & 0xFF);
            buf[6] = (byte)((chunk.Count >> 16) & 0xFF);
            buf[7] = (byte)((chunk.Count >> 24) & 0xFF);
            for (int b = 0; b < 8; b++) buf[8 + b] = (byte)((chunk.WireStart >> (8 * b)) & 0xFF);
            // ONE memcpy for the payload (BlockCopy is a runtime memcpy; the
            // hand-rolled 8-byte store loop it replaces cost 8 stores per
            // sample = 160M stores/s at 10 MS/s on two channels). This copies
            // the little-endian in-memory layout directly. The reusable
            // writer buffer avoids a byte[] allocation for every chunk.
            Buffer.BlockCopy(chunk.Payload, 0, buf, ChunkHeaderBytes, chunk.Count * BytesPerSample);
            _stream.Write(buf, 0, frame);

            // FLUSH ON A TIME BUDGET, not per chunk. At 4096 samples per chunk
            // a per-chunk flush is ~2440 syscalls/s at 10 MS/s. 250 ms is the
            // window a crash can cost, it bounds the data at risk to 40 MB at
            // 10 MS/s on two channels, and it cuts the syscall rate by ~600x.
            long now = Environment.TickCount;
            if (now - _lastFlushMs >= 250 || now < _lastFlushMs)
            {
                _stream.Flush();
                _lastFlushMs = now;
            }
        }

        // Caller owns _gate. Buffers are keyed by exact chunk length so
        // Append never borrows storage that the writer still owns. Retention
        // is independently bounded from the queued sample budget.
        private double[] RentPayloadLocked(int count)
        {
            Stack<double[]> buffers;
            if (_freePayloads.TryGetValue(count, out buffers) && buffers.Count > 0)
            {
                _freePayloadSamples -= count;
                return buffers.Pop();
            }
            return null; // the caller allocates outside the queue lock
        }

        // Caller owns _gate. The writer returns payload only after the file
        // write has completed; excess or unusually-sized arrays are left for GC.
        // Pooling is opportunistic: an OOM while extending this cache must not
        // turn an otherwise successful disk write into a recording fault.
        private void ReturnPayloadLocked(double[] payload)
        {
            if (payload == null || payload.Length == 0) return;
            int poolLimit = Math.Min(_queueCapSamples, MaxFreePayloadSamples);
            if (payload.Length > poolLimit - _freePayloadSamples) return;
            try
            {
                Stack<double[]> buffers;
                if (!_freePayloads.TryGetValue(payload.Length, out buffers))
                {
                    buffers = new Stack<double[]>();
                    _freePayloads.Add(payload.Length, buffers);
                }
                buffers.Push(payload);
                _freePayloadSamples += payload.Length;
            }
            catch (OutOfMemoryException)
            {
                // This cache only saves future allocations; dropping this
                // reference is preferable to faulting the recording writer.
            }
        }

        private void ClearPayloadPoolLocked()
        {
            _freePayloads.Clear();
            _freePayloadSamples = 0;
        }

        // ------------------------------------------------------------------
        // Header / close
        // ------------------------------------------------------------------

        private void WriteHeader()
        {
            StringBuilder sb = new StringBuilder();
            sb.Append(Magic).Append('\n');
            sb.Append("channels ").Append(_channels.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("rate ").Append(_sampleRateHz.ToString("R", CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("bps ").Append(BytesPerSample.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("frame ").Append(ChunkHeaderBytes.ToString(CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("layout chunked; each chunk carries ch:u16 res:u16 count:u32 wireStart:i64 then count x f64(LE); wireStart is the SHARED device sample index\n");
            byte[] bytes = Encoding.ASCII.GetBytes(sb.ToString());
            if (bytes.Length > HeaderBytes) throw new InvalidOperationException("header overflow");
            _stream.Write(bytes, 0, bytes.Length);
            byte[] pad = new byte[HeaderBytes - bytes.Length];
            for (int i = 0; i < pad.Length; i++) pad[i] = (byte)' ';
            _stream.Write(pad, 0, pad.Length);
            _stream.Flush();
        }

        /// <summary>
        /// Drain, write the closing ledger and release the file. Safe to call
        /// twice. Returns false when a write fault left the record incomplete —
        /// the caller must surface that rather than present a short file as a
        /// complete one.
        /// </summary>
        public bool Close()
        {
            Thread t;
            lock (_gate)
            {
                if (_closed) return !_faulted && _writeFaults == 0;
                _closed = true;
                _stop = true;
                Monitor.PulseAll(_gate);
                t = _thread;
            }
            if (t != null && t != Thread.CurrentThread) t.Join();

            try
            {
                bool canWriteEnd;
                lock (_gate) { canWriteEnd = !_faulted; }
                if (canWriteEnd)
                {
                    StringBuilder sb = new StringBuilder();
                    sb.Append(Magic).Append(".end\n");
                    sb.Append("samples ").Append(_writtenSamples.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    sb.Append("dropped ").Append(_droppedSamples.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    sb.Append("holes ").Append(_holes.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    sb.Append("faults ").Append(_writeFaults.ToString(CultureInfo.InvariantCulture)).Append('\n');
                    foreach (long[] h in _holeLedger)
                    {
                        sb.Append("hole ").Append(h[0].ToString(CultureInfo.InvariantCulture))
                          .Append(' ').Append(h[1].ToString(CultureInfo.InvariantCulture))
                          .Append(' ').Append(h[2].ToString(CultureInfo.InvariantCulture)).Append('\n');
                    }
                    byte[] tail = Encoding.ASCII.GetBytes(sb.ToString());
                    _stream.Write(tail, 0, tail.Length);
                    _stream.Flush();
                }
            }
            catch (Exception ex)
            {
                lock (_gate) { MarkWriteFaultLocked(ex); }
            }
            finally
            {
                try { if (_stream != null) _stream.Dispose(); }
                catch (Exception ex) { lock (_gate) { MarkWriteFaultLocked(ex); } }
                _stream = null;
                lock (_gate) { ClearPayloadPoolLocked(); }
            }
            return !_faulted && _writeFaults == 0;
        }

        public void Dispose()
        {
            Close();
        }
    }
}
