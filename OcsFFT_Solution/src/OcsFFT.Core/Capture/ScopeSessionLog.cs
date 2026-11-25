// Streaming, multi-channel scope session. ENFLOG2: checksummed, append-only.
// No Ethernet payloads and no display decimation. All values are IEEE-754 binary64.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace Enf.OcsFFT.Core.Capture
{
    public enum ScopeLogKind : byte { Waveform = 1, ScopeInput = 2, Measurement = 3, FftDb = 4, Gap = 5, End = 6, FftMetric = 7 }

    public sealed class ScopeLogRecord
    {
        public ScopeLogKind Kind;
        public int Channel; // 0 or 1
        public long UtcTicks;
        public long FirstIndex; // acquired grid index; -1 when source cannot provide one
        public double RateHz;
        public string Unit;
        public string Name;
        public double[] Values;
        public long Missing; // only for Gap records
    }

    public sealed class ScopeSessionInspection
    {
        public long TotalBytes;
        public long ValidBytes;
        public long Records;
        public bool Complete;
        public bool Recovered;
        public bool Legacy;
        public string Warning;
    }

    /// <summary>ENFLOG2 appends a CRC32 to each length-delimited frame and a completion
    /// marker on clean Stop. A torn/corrupt frame never enters a verified prefix.
    /// ENFLOG1 remains readable, but lacks a checksum/completion guarantee.</summary>
    public static class ScopeSessionFormat
    {
        public const int MaxValues = 65536;
        private static readonly byte[] Magic1 = Encoding.ASCII.GetBytes("ENFLOG1\n");
        private static readonly byte[] Magic2 = Encoding.ASCII.GetBytes("ENFLOG2\n");
        private const int MinBody = 40;
        private const int MaxBody = MinBody + 510 + MaxValues * 8;
        private static readonly uint[] CrcTable = BuildCrcTable();
        private static uint[] BuildCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < 256; i++)
            {
                uint c = i;
                for (int k = 0; k < 8; k++) c = (c & 1) == 0 ? c >> 1 : (c >> 1) ^ 0xEDB88320u;
                table[i] = c;
            }
            return table;
        }
        private static uint Update(uint crc, byte[] bytes, int offset, int count)
        {
            for (int i = offset; i < offset + count; i++) crc = CrcTable[(crc ^ bytes[i]) & 255] ^ (crc >> 8);
            return crc;
        }
        private sealed class CrcWriteStream : Stream
        {
            private readonly Stream _target;
            private uint _crc = 0xFFFFFFFFu;
            public CrcWriteStream(Stream target) { _target = target; }
            public uint Checksum { get { return ~_crc; } }
            public override void Write(byte[] buffer, int offset, int count)
            { _crc = Update(_crc, buffer, offset, count); _target.Write(buffer, offset, count); }
            public override void WriteByte(byte value)
            { _crc = CrcTable[(_crc ^ value) & 255] ^ (_crc >> 8); _target.WriteByte(value); }
            public override void Flush() { } // the owning FileStream handles periodic fsync
            public override bool CanRead { get { return false; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return true; } }
            public override long Length { get { throw new NotSupportedException(); } }
            public override long Position { get { throw new NotSupportedException(); } set { throw new NotSupportedException(); } }
            public override int Read(byte[] b, int o, int c) { throw new NotSupportedException(); }
            public override long Seek(long o, SeekOrigin origin) { throw new NotSupportedException(); }
            public override void SetLength(long n) { throw new NotSupportedException(); }
        }
        public static void WriteHeader(BinaryWriter w) { w.Write(Magic2); }
        // Frame: int32 body+CRC length, then kind(byte), channel(byte), UTC ticks(int64),
        // index(int64), rate(float64), missing(int64), unit/name (byte length+UTF8),
        // count(int32), binary64 values, CRC32 (little-endian, over body only).
        public static void Write(BinaryWriter w, ScopeLogRecord record)
        {
            if (record == null || record.Channel < 0 || record.Channel > 1
                || !Enum.IsDefined(typeof(ScopeLogKind), record.Kind) || record.Values == null
                || record.Values.Length > MaxValues || record.Missing < 0)
                throw new ArgumentException("Invalid scope log record");
            byte[] unit = Encoding.UTF8.GetBytes(record.Unit ?? "");
            byte[] name = Encoding.UTF8.GetBytes(record.Name ?? "");
            if (unit.Length > 255 || name.Length > 255) throw new ArgumentException("Scope log label exceeds 255 UTF-8 bytes");
            int body = checked(MinBody + unit.Length + name.Length + record.Values.Length * 8);
            w.Write(body + 4);
            var crcStream = new CrcWriteStream(w.BaseStream);
            using (var frame = new BinaryWriter(crcStream, Encoding.UTF8, true))
            {
                frame.Write((byte)record.Kind); frame.Write((byte)record.Channel);
                frame.Write(record.UtcTicks); frame.Write(record.FirstIndex);
                frame.Write(record.RateHz); frame.Write(record.Missing);
                frame.Write((byte)unit.Length); frame.Write(unit);
                frame.Write((byte)name.Length); frame.Write(name);
                frame.Write(record.Values.Length);
                foreach (double value in record.Values) frame.Write(value);
            }
            w.Write(crcStream.Checksum);
        }
        internal static void WriteEnd(BinaryWriter w, bool recovered)
        {
            Write(w, new ScopeLogRecord { Kind = ScopeLogKind.End, Channel = 0, UtcTicks = DateTime.UtcNow.Ticks,
                FirstIndex = -1, RateHz = 0, Unit = "", Name = recovered ? "recovered_prefix_unknown_tail" : "complete",
                Values = new double[0] });
        }
        private static bool ReadHeader(BinaryReader reader)
        {
            byte[] bytes = reader.ReadBytes(8);
            if (bytes.Length != 8) throw new InvalidDataException("Incomplete session header");
            if (Equal(bytes, Magic2)) return true;
            if (Equal(bytes, Magic1)) return false;
            throw new InvalidDataException("Not an ENFLOG session");
        }
        private static ScopeLogRecord ReadOne(BinaryReader reader, bool v2)
        {
            var stream = reader.BaseStream;
            if (stream.Length - stream.Position < 4) throw new InvalidDataException("Incomplete frame length");
            int size = reader.ReadInt32();
            int body = size - (v2 ? 4 : 0);
            if (body < MinBody || body > MaxBody || size > stream.Length - stream.Position)
                throw new InvalidDataException("Incomplete or oversized session frame");
            byte[] bytes = reader.ReadBytes(size);
            if (bytes.Length != size) throw new InvalidDataException("Incomplete session frame");
            if (v2)
            {
                uint expected = BitConverter.ToUInt32(bytes, body);
                if ((~Update(0xFFFFFFFFu, bytes, 0, body)) != expected)
                    throw new InvalidDataException("Session frame checksum mismatch");
            }
            using (var mem = new MemoryStream(bytes, 0, body, false))
            using (var r = new BinaryReader(mem, Encoding.UTF8))
            {
                var record = new ScopeLogRecord();
                record.Kind = (ScopeLogKind)r.ReadByte(); record.Channel = r.ReadByte();
                record.UtcTicks = r.ReadInt64(); record.FirstIndex = r.ReadInt64();
                record.RateHz = r.ReadDouble(); record.Missing = r.ReadInt64();
                int unitSize = r.ReadByte();
                if (unitSize > body - mem.Position) throw new InvalidDataException("Invalid unit length");
                record.Unit = Encoding.UTF8.GetString(r.ReadBytes(unitSize));
                int nameSize = r.ReadByte();
                if (nameSize > body - mem.Position) throw new InvalidDataException("Invalid name length");
                record.Name = Encoding.UTF8.GetString(r.ReadBytes(nameSize));
                int count = r.ReadInt32();
                if (count < 0 || count > MaxValues || body - mem.Position != (long)count * 8
                    || record.Missing < 0 || record.Channel > 1
                    || !Enum.IsDefined(typeof(ScopeLogKind), record.Kind)
                    || (!v2 && (record.Kind == ScopeLogKind.End || record.Kind == ScopeLogKind.FftMetric))
                    || (record.Kind == ScopeLogKind.End && (count != 0 || record.Missing != 0
                        || (record.Name != "complete" && record.Name != "recovered_prefix_unknown_tail"))))
                    throw new InvalidDataException("Invalid session record payload");
                record.Values = new double[count];
                for (int i = 0; i < count; ++i) record.Values[i] = r.ReadDouble();
                return record;
            }
        }
        internal static ScopeLogRecord ReadAt(BinaryReader reader, long frameOffset)
        {
            if (reader == null || frameOffset < 8) throw new ArgumentOutOfRangeException("frameOffset");
            reader.BaseStream.Position = 0;
            bool v2 = ReadHeader(reader);
            reader.BaseStream.Position = frameOffset;
            return ReadOne(reader, v2); // recheck CRC on every random-access read
        }
        private static bool Equal(byte[] a, byte[] b)
        { for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true; }

        // Readers must share WRITE as well as READ: the active recorder holds a
        // write handle (sharing reads), and Windows checks both handles' share masks.
        // CRC/End validation still refuses unsealed or torn logs for conversion.
        public static ScopeSessionInspection Inspect(string path)
        {
            var result = new ScopeSessionInspection();
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536, FileOptions.SequentialScan))
            using (var r = new BinaryReader(f, Encoding.UTF8))
            {
                result.TotalBytes = f.Length;
                bool v2 = ReadHeader(r);
                result.Legacy = !v2;
                result.ValidBytes = f.Position;
                long endStart = -1;
                while (f.Position < f.Length)
                {
                    if (result.Complete)
                    {
                        result.Complete = false;
                        result.Recovered = false;
                        result.ValidBytes = endStart;
                        result.Warning = "Bytes follow the completion marker";
                        break;
                    }
                    try
                    {
                        long frameStart = f.Position;
                        ScopeLogRecord record = ReadOne(r, v2);
                        result.ValidBytes = f.Position;
                        if (record.Kind == ScopeLogKind.End)
                        { endStart = frameStart; result.Complete = true;
                            result.Recovered = record.Name == "recovered_prefix_unknown_tail"; }
                        else result.Records++;
                    }
                    catch (InvalidDataException e) { result.Warning = e.Message; break; }
                    catch (EndOfStreamException) { result.Warning = "Incomplete session frame"; break; }
                }
                if (!v2 && result.Warning == null)
                { result.Complete = true; result.Warning = "Legacy ENFLOG1: no frame checksums or completion marker"; }
                else if (v2 && result.Warning == null && !result.Complete)
                    result.Warning = "No completion marker (interrupted run; later values unknown)";
                if (result.Recovered)
                    result.Warning = "Recovered verified prefix; unknown tail omitted";
            }
            return result;
        }
        public static IEnumerable<ScopeLogRecord> Read(string path) { return ReadFrames(path, false); }
        public static IEnumerable<ScopeLogRecord> ReadRecoverable(string path) { return ReadFrames(path, true); }
        private static IEnumerable<ScopeLogRecord> ReadFrames(string path, bool recover)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536, FileOptions.SequentialScan))
            using (var r = new BinaryReader(f, Encoding.UTF8))
            {
                bool v2 = ReadHeader(r), ended = false;
                while (f.Position < f.Length)
                {
                    ScopeLogRecord record;
                    try { record = ReadOne(r, v2); }
                    catch (InvalidDataException) { if (recover) yield break; throw; }
                    catch (EndOfStreamException) { if (recover) yield break; throw new InvalidDataException("Incomplete frame"); }
                    if (ended) { if (recover) yield break; throw new InvalidDataException("Bytes follow completion marker"); }
                    if (record.Kind == ScopeLogKind.End) { ended = true; continue; }
                    yield return record;
                }
                if (v2 && !ended && !recover) throw new InvalidDataException("No completion marker; use verified-prefix recovery");
            }
        }
        /// <summary>Never modify the source. Copy only checksum-validated complete frames to a NEW
        /// file, seal with a distinct recovery marker. An unknown crash tail is never invented.</summary>
        public static ScopeSessionInspection Recover(string source, string destination)
        {
            ScopeSessionInspection inspection = Inspect(source);
            // Rewrapping unchecksummed ENFLOG1 frames as ENFLOG2 would launder
            // structurally plausible corruption into an apparently verified prefix.
            if (inspection.Legacy) throw new InvalidDataException("ENFLOG1 has no frame checksums; verified recovery is unavailable");
            if (inspection.Complete) throw new InvalidOperationException("Source is already complete");
            if (inspection.Records == 0) throw new InvalidDataException("No verified data frames to recover");
            if (string.Equals(Path.GetFullPath(source), Path.GetFullPath(destination), StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Recovery must not overwrite the original session");
            if (File.Exists(destination)) throw new IOException("Recovery destination already exists");
            string temporary = destination + ".partial-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536))
                using (var writer = new BinaryWriter(output, Encoding.UTF8, true))
                {
                    using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536))
                    {
                        long remaining = inspection.ValidBytes;
                        var buffer = new byte[65536];
                        while (remaining > 0)
                        {
                            int n = input.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                            if (n <= 0) throw new EndOfStreamException("Source changed during recovery");
                            output.Write(buffer, 0, n); remaining -= n;
                        }
                    }
                    WriteEnd(writer, true); writer.Flush(); output.Flush(true);
                }
                ScopeSessionInspection verified = Inspect(temporary);
                if (!verified.Complete || !verified.Recovered || verified.Records != inspection.Records)
                    throw new InvalidDataException("Source changed or recovered copy failed verification");
                File.Move(temporary, destination); // same directory/volume: publish only verified output
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }
            return inspection;
        }
    }

    /// <summary>One writer thread; bounded copy queue. When full, a refusal is recorded as a
    /// gap before the next accepted block (or at finish). No disk IO on the producer path.
    /// The caller must supply stable, monotonic acquired-grid indices where available.</summary>
    public sealed class ScopeSessionWriter : IDisposable
    {
        private readonly object _gate = new object();
        private readonly Queue<ScopeLogRecord> _queue = new Queue<ScopeLogRecord>();
        private readonly Thread _thread;
        private readonly string _path;
        private readonly long _budget;
        private long _queuedBytes;
        private readonly long[,] _pending = new long[2, 8];
        private readonly long[] _pendingAcquisitionGaps = new long[2];
        private bool _closing;
        private Exception _error;
        private long _written;
        private long _refused;
        public string Path { get { return _path; } }
        public long WrittenValues { get { return Interlocked.Read(ref _written); } }
        public long RefusedValues { get { return Interlocked.Read(ref _refused); } }
        public long QueuedBytes { get { lock (_gate) return _queuedBytes; } }
        public string Error { get { lock (_gate) return _error == null ? null : _error.Message; } }
        // long.MaxValue is an at-least count: never let a pressure or gap
        // ledger wrap negative and silently erase a real discontinuity.
        internal static long SaturatingCount(long current, long incoming)
        {
            if (current < 0 || incoming < 0) throw new ArgumentOutOfRangeException("incoming");
            return incoming > long.MaxValue - current ? long.MaxValue : current + incoming;
        }
        public ScopeSessionWriter(string path, long queueBudgetBytes = 64L * 1024 * 1024)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Choose a session path");
            if (queueBudgetBytes < ScopeSessionFormat.MaxValues * 8 + 2400)
                throw new ArgumentException("Queue budget must fit one maximum block plus its gap ledger");
            _path = path; _budget = queueBudgetBytes;
            // Open synchronously: an invalid path or locked file must fail before Start claims success.
            using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var w = new BinaryWriter(f, Encoding.UTF8, true))
            {
                ScopeSessionFormat.WriteHeader(w);
                w.Flush(); f.Flush(true); // persist magic before claiming the recording is armed
            }
            _thread = new Thread(WriteLoop) { IsBackground = true, Name = "Scope session writer" };
            _thread.Start();
        }
        public void NoteGap(int ch, long missing, long index, double rate, string unit, long utcTicks)
        {
            if (ch < 0 || ch > 1 || missing <= 0) return;
            lock (_gate)
            {
                if (_closing || _error != null) return;
                // Disk pressure must not make the gap ledger itself unbounded.
                _pendingAcquisitionGaps[ch] = SaturatingCount(_pendingAcquisitionGaps[ch], missing);
                if (_queuedBytes + 1200 <= _budget)
                    FlushAcquisitionGap(ch, utcTicks, index, rate, unit);
            }
        }
        public bool TryAdd(ScopeLogKind kind, int ch, double[] source, long index, double rate,
            string unit, string name, long utcTicks)
        {
            if (ch < 0 || ch > 1 || (kind != ScopeLogKind.Waveform && kind != ScopeLogKind.ScopeInput
                && kind != ScopeLogKind.Measurement && kind != ScopeLogKind.FftDb
                && kind != ScopeLogKind.FftMetric)
                || source == null || source.Length > ScopeSessionFormat.MaxValues)
                throw new ArgumentException("Invalid channel or block (split at 65536 values)");
            if (source.Length == 0) return true;
            lock (_gate)
            {
                if (_closing || _error != null) return false;
                long size = 600L + source.Length * 8L;
                long ledgerBytes = (_pendingAcquisitionGaps[ch] > 0 ? 600 : 0)
                    + (_pending[ch, (int)kind] > 0 ? 600 : 0);
                if (_queuedBytes + size + ledgerBytes > _budget)
                {
                    _pending[ch, (int)kind] = SaturatingCount(_pending[ch, (int)kind], source.Length);
                    Interlocked.Exchange(ref _refused, SaturatingCount(_refused, source.Length));
                    return false;
                }
                if (_pendingAcquisitionGaps[ch] > 0)
                    FlushAcquisitionGap(ch, utcTicks, index, rate, unit);
                if (_pending[ch, (int)kind] > 0) AddPending(ch, kind, utcTicks, index, rate, unit);
                var copy = new double[source.Length];
                Array.Copy(source, copy, source.Length);
                _queue.Enqueue(new ScopeLogRecord { Kind = kind, Channel = ch, UtcTicks = utcTicks,
                    FirstIndex = index, RateHz = rate, Unit = unit, Name = name, Values = copy });
                _queuedBytes += size;
                Monitor.Pulse(_gate);
                return true;
            }
        }
        private void FlushAcquisitionGap(int ch, long ticks, long index, double rate, string unit)
        {
            _queue.Enqueue(new ScopeLogRecord { Kind = ScopeLogKind.Gap, Channel = ch,
                UtcTicks = ticks, FirstIndex = index, RateHz = rate, Unit = unit,
                Name = _pendingAcquisitionGaps[ch] == long.MaxValue
                    ? "acquisition_gap_at_least" : "acquisition_gap",
                Missing = _pendingAcquisitionGaps[ch], Values = new double[0] });
            _pendingAcquisitionGaps[ch] = 0;
            _queuedBytes += 600;
            Monitor.Pulse(_gate);
        }
        private void AddPending(int ch, ScopeLogKind kind, long ticks, long index, double rate, string unit)
        {
            _queue.Enqueue(new ScopeLogRecord { Kind = ScopeLogKind.Gap, Channel = ch,
                UtcTicks = ticks, FirstIndex = index, RateHz = rate, Unit = unit,
                Name = "writer_backpressure_" + kind
                    + (_pending[ch, (int)kind] == long.MaxValue ? "_at_least" : ""),
                Missing = _pending[ch, (int)kind], Values = new double[0] });
            _queuedBytes += 600;
            _pending[ch, (int)kind] = 0;
        }
        private void WriteLoop()
        {
            try
            {
                using (var f = new FileStream(_path, FileMode.Append, FileAccess.Write, FileShare.Read, 65536, FileOptions.SequentialScan))
                using (var w = new BinaryWriter(f, Encoding.UTF8))
                {
                    long flushedAt = System.Diagnostics.Stopwatch.GetTimestamp();
                    while (true)
                    {
                        ScopeLogRecord item = null;
                        lock (_gate)
                        {
                            if (_queue.Count == 0 && !_closing) Monitor.Wait(_gate, 1000);
                            if (_queue.Count == 0 && _closing) break;
                            if (_queue.Count > 0)
                            {
                                item = _queue.Dequeue();
                                _queuedBytes -= 600L + item.Values.Length * 8L;
                            }
                        }
                        if (item != null)
                        {
                            ScopeSessionFormat.Write(w, item);
                            Interlocked.Exchange(ref _written, SaturatingCount(_written, item.Values.Length));
                        }
                        if (System.Diagnostics.Stopwatch.GetTimestamp() - flushedAt
                            >= System.Diagnostics.Stopwatch.Frequency)
                        {
                            w.Flush(); f.Flush(true); // periodic durability, outside the producer lock
                            flushedAt = System.Diagnostics.Stopwatch.GetTimestamp();
                        }
                    }
                    ScopeSessionFormat.WriteEnd(w, false);
                    w.Flush(); f.Flush(true);
                }
            }
            catch (Exception e) { lock (_gate) { _error = e; _queue.Clear(); _queuedBytes = 0; } }
        }
        public void Complete()
        {
            lock (_gate)
            {
                if (!_closing)
                {
                    for (int ch = 0; ch < 2; ++ch)
                    {
                        if (_pendingAcquisitionGaps[ch] > 0)
                            FlushAcquisitionGap(ch, DateTime.UtcNow.Ticks, -1, 0, "");
                        for (int kind = 1; kind <= 7; ++kind)
                            if (kind != (int)ScopeLogKind.Gap && kind != (int)ScopeLogKind.End
                                && _pending[ch, kind] > 0)
                                AddPending(ch, (ScopeLogKind)kind, DateTime.UtcNow.Ticks, -1, 0, "");
                    }
                    _closing = true;
                    Monitor.PulseAll(_gate);
                }
            }
            _thread.Join(); // Call on background thread in the UI; never block render for disk.
            if (Error != null) throw new IOException("Session writer failed: " + Error);
        }
        public void Dispose() { Complete(); }
    }
}
