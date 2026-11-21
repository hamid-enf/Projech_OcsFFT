// Streaming, multi-channel scope session. ENFLOG1: little-endian, append-only.
// No Ethernet payloads and no display decimation. All values are IEEE-754 binary64.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace Enf.OcsFFT.Core.Capture
{
    public enum ScopeLogKind : byte { Waveform = 1, ScopeInput = 2, Measurement = 3, FftDb = 4, Gap = 5 }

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

    public static class ScopeSessionFormat
    {
        public const int MaxValues = 65536;
        private static readonly byte[] Magic = Encoding.ASCII.GetBytes("ENFLOG1\n");
        // Frame: length (int32, excluding length), kind(byte), channel(byte), UTC ticks(int64),
        // index(int64), rate(float64), missing(int64), unit/name (byte length + UTF8),
        // value count(int32), count binary64 values. An unfinished tail is rejected.
        public static void WriteHeader(BinaryWriter w) { w.Write(Magic); }
        public static void Write(BinaryWriter w, ScopeLogRecord r)
        {
            if (r == null || r.Channel < 0 || r.Channel > 1 || !Enum.IsDefined(typeof(ScopeLogKind), r.Kind)
                || r.Values == null || r.Values.Length > MaxValues || r.Missing < 0)
                throw new ArgumentException("Invalid scope log record");
            byte[] unit = Encoding.UTF8.GetBytes(r.Unit ?? "");
            byte[] name = Encoding.UTF8.GetBytes(r.Name ?? "");
            if (unit.Length > 255 || name.Length > 255) throw new ArgumentException("Scope log label exceeds 255 UTF-8 bytes");
            int len = checked(1 + 1 + 8 + 8 + 8 + 8 + 1 + unit.Length + 1 + name.Length + 4 + r.Values.Length * 8);
            w.Write(len);
            w.Write((byte)r.Kind); w.Write((byte)r.Channel); w.Write(r.UtcTicks);
            w.Write(r.FirstIndex); w.Write(r.RateHz); w.Write(r.Missing);
            w.Write((byte)unit.Length); w.Write(unit); w.Write((byte)name.Length); w.Write(name);
            w.Write(r.Values.Length);
            foreach (double v in r.Values) w.Write(v);
        }
        public static IEnumerable<ScopeLogRecord> Read(string path)
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan))
            using (var r = new BinaryReader(f, Encoding.UTF8))
            {
                byte[] magic = r.ReadBytes(Magic.Length);
                if (magic.Length != Magic.Length || !Equal(magic, Magic)) throw new InvalidDataException("Not an ENFLOG1 session");
                while (f.Position < f.Length)
                {
                    if (f.Length - f.Position < 4) throw new InvalidDataException("Truncated session frame length");
                    int len = r.ReadInt32();
                    if (len < 40 || len > 40 + 510 + MaxValues * 8 || len > f.Length - f.Position)
                        throw new InvalidDataException("Truncated or invalid session frame");
                    long end = f.Position + len;
                    var record = new ScopeLogRecord();
                    record.Kind = (ScopeLogKind)r.ReadByte(); record.Channel = r.ReadByte();
                    record.UtcTicks = r.ReadInt64(); record.FirstIndex = r.ReadInt64();
                    record.RateHz = r.ReadDouble(); record.Missing = r.ReadInt64();
                    record.Unit = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
                    record.Name = Encoding.UTF8.GetString(r.ReadBytes(r.ReadByte()));
                    int n = r.ReadInt32();
                    if (n < 0 || n > MaxValues || end - f.Position != (long)n * 8
                        || record.Channel > 1 || !Enum.IsDefined(typeof(ScopeLogKind), record.Kind))
                        throw new InvalidDataException("Invalid session record payload");
                    record.Values = new double[n];
                    for (int i = 0; i < n; ++i) record.Values[i] = r.ReadDouble();
                    yield return record;
                }
            }
        }
        private static bool Equal(byte[] a, byte[] b)
        {
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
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
        private readonly long[,] _pending = new long[2, 6];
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
        public ScopeSessionWriter(string path, long queueBudgetBytes = 64L * 1024 * 1024)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("Choose a session path");
            if (queueBudgetBytes < ScopeSessionFormat.MaxValues * 8 + 2400)
                throw new ArgumentException("Queue budget must fit one maximum block plus its gap ledger");
            _path = path; _budget = queueBudgetBytes;
            // Open synchronously: an invalid path or locked file must fail before Start claims success.
            using (var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
            using (var w = new BinaryWriter(f, Encoding.UTF8)) ScopeSessionFormat.WriteHeader(w);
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
                _pendingAcquisitionGaps[ch] += missing;
                if (_queuedBytes + 1200 <= _budget)
                    FlushAcquisitionGap(ch, utcTicks, index, rate, unit);
            }
        }
        public bool TryAdd(ScopeLogKind kind, int ch, double[] source, long index, double rate,
            string unit, string name, long utcTicks)
        {
            if (ch < 0 || ch > 1 || kind < ScopeLogKind.Waveform || kind > ScopeLogKind.FftDb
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
                    _pending[ch, (int)kind] += source.Length;
                    Interlocked.Add(ref _refused, source.Length);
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
                Name = "acquisition_gap", Missing = _pendingAcquisitionGaps[ch], Values = new double[0] });
            _pendingAcquisitionGaps[ch] = 0;
            _queuedBytes += 600;
            Monitor.Pulse(_gate);
        }
        private void AddPending(int ch, ScopeLogKind kind, long ticks, long index, double rate, string unit)
        {
            _queue.Enqueue(new ScopeLogRecord { Kind = ScopeLogKind.Gap, Channel = ch,
                UtcTicks = ticks, FirstIndex = index, RateHz = rate, Unit = unit,
                Name = "writer_backpressure_" + kind, Missing = _pending[ch, (int)kind], Values = new double[0] });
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
                            Interlocked.Add(ref _written, item.Values.Length);
                        }
                        if (System.Diagnostics.Stopwatch.GetTimestamp() - flushedAt
                            >= System.Diagnostics.Stopwatch.Frequency)
                        {
                            w.Flush(); f.Flush(true); // periodic durability, outside the producer lock
                            flushedAt = System.Diagnostics.Stopwatch.GetTimestamp();
                        }
                    }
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
                        for (int kind = 1; kind <= 4; ++kind)
                            if (_pending[ch, kind] > 0)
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
