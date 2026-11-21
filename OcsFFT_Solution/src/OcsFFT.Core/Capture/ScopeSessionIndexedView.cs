using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>An immutable, bounded-memory index of the exact acquired waveform records.
    /// Each epoch has one channel, unit, rate, mode and contiguous known sample grid.
    /// A gap, unknown index, or rate/mode/quantity change starts a NEW epoch.</summary>
    public sealed class ScopeSessionEpoch
    {
        internal readonly List<ScopeSessionFramePointer> Frames = new List<ScopeSessionFramePointer>();
        public int Channel { get; internal set; }
        public double RateHz { get; internal set; }
        public string Unit { get; internal set; }
        public string Mode { get; internal set; }
        public long FirstGridIndex { get; internal set; }
        public long UtcTicks { get; internal set; }
        public long SampleCount { get; internal set; }
        public double DurationSeconds { get { return SampleCount / RateHz; } }
    }
    internal sealed class ScopeSessionFramePointer
    {
        public long FileOffset;
        public long LocalStart;
        public long FirstIndex;
        public int Length;
        public double Minimum;
        public double Maximum;
        public int MinAt;
        public int MaxAt;
        public readonly List<ScopeSessionFramePointer> Tiles = new List<ScopeSessionFramePointer>();
    }
    public sealed class ScopeSessionWindow
    {
        public double[] Seconds;
        public double[] Values;
        public bool IsEnvelope;
        public long SourceSamples;
    }

    public sealed class ScopeSessionIndexedView
    {
        public const int MaxRawWindow = 131072;
        public const int MaxEditorTransfer = 8192;
        private readonly string _path;
        private readonly List<ScopeSessionEpoch> _epochs = new List<ScopeSessionEpoch>();
        public IList<ScopeSessionEpoch> Epochs { get { return _epochs.AsReadOnly(); } }
        public ScopeSessionInspection Inspection { get; private set; }
        private ScopeSessionIndexedView(string path) { _path = path; }

        /// <summary>After complete-file inspection, sequentially index CRC-checked frames
        /// and 1024-value extrema tiles; index memory is O(samples/1024), not O(samples).
        /// No waveform-size array or chart data is constructed on open. Call on a worker.</summary>
        public static ScopeSessionIndexedView Open(string path, CancellationToken cancel = default(CancellationToken))
        {
            var view = new ScopeSessionIndexedView(Path.GetFullPath(path));
            view.Inspection = ScopeSessionFormat.Inspect(view._path);
            if (view.Inspection.Legacy)
                throw new InvalidDataException("ENFLOG1 has no checksums; indexed exact cut/play requires a verified ENFLOG2 source");
            if (!view.Inspection.Complete)
                throw new InvalidDataException("Interrupted/corrupt session: " + view.Inspection.Warning
                    + ". Recover the verified prefix first.");
            var active = new ScopeSessionEpoch[2];
            using (var f = new FileStream(view._path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536))
            using (var reader = new BinaryReader(f, Encoding.UTF8))
            {
                f.Position = 8;
                foreach (ScopeLogRecord record in ScopeSessionFormat.Read(view._path))
                {
                    cancel.ThrowIfCancellationRequested();
                    long frameStart = f.Position;
                    int size = reader.ReadInt32();
                    if (size < 40 || size > ScopeSessionFormat.MaxValues * 8 + 554
                        || size > f.Length - f.Position) throw new InvalidDataException("Session index length mismatch");
                    f.Position += size;
                    if (record.Kind == ScopeLogKind.Gap)
                    {
                        if (record.Name == "acquisition_gap" || record.Name == "acquisition_gap_at_least"
                            || record.Name == "writer_backpressure_Waveform"
                            || record.Name == "writer_backpressure_Waveform_at_least")
                            active[record.Channel] = null;
                        continue;
                    }
                    if (record.Kind != ScopeLogKind.Waveform || record.Values.Length == 0) continue;
                    if (record.RateHz <= 0 || double.IsNaN(record.RateHz) || double.IsInfinity(record.RateHz))
                        throw new InvalidDataException("Waveform frame has no valid time base");
                    int ch = record.Channel;
                    ScopeSessionEpoch epoch = active[ch];
                    bool sequential = epoch != null && epoch.FirstGridIndex >= 0 && record.FirstIndex >= 0
                        && epoch.FirstGridIndex <= long.MaxValue - epoch.SampleCount
                        && record.FirstIndex == epoch.FirstGridIndex + epoch.SampleCount;
                    if (!sequential || epoch.RateHz != record.RateHz || epoch.Unit != record.Unit
                        || epoch.Mode != record.Name)
                    {
                        epoch = new ScopeSessionEpoch { Channel = ch, RateHz = record.RateHz,
                            Unit = record.Unit, Mode = record.Name, FirstGridIndex = record.FirstIndex,
                            UtcTicks = record.UtcTicks };
                        view._epochs.Add(epoch); active[ch] = epoch;
                    }
                    var pointer = new ScopeSessionFramePointer { FileOffset = frameStart,
                        LocalStart = epoch.SampleCount, FirstIndex = record.FirstIndex, Length = record.Values.Length,
                        Minimum = double.PositiveInfinity, Maximum = double.NegativeInfinity };
                    // Index 1024-value tiles, not just whole 65536-value frames:
                    // a medium zoom has enough detail without rescanning the file.
                    for (int baseIndex = 0; baseIndex < record.Values.Length; baseIndex += 1024)
                    {
                        var tile = new ScopeSessionFramePointer { LocalStart = epoch.SampleCount + baseIndex,
                            Length = Math.Min(1024, record.Values.Length - baseIndex),
                            Minimum = double.PositiveInfinity, Maximum = double.NegativeInfinity };
                        for (int i = baseIndex; i < baseIndex + tile.Length; i++)
                        {
                            double v = record.Values[i];
                            if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                            if (v < tile.Minimum) { tile.Minimum = v; tile.MinAt = i - baseIndex; }
                            if (v > tile.Maximum) { tile.Maximum = v; tile.MaxAt = i - baseIndex; }
                        }
                        pointer.Tiles.Add(tile);
                    }
                    epoch.Frames.Add(pointer);
                    epoch.SampleCount = checked(epoch.SampleCount + record.Values.Length);
                }
            }
            return view;
        }
        private void Validate(ScopeSessionEpoch epoch, long start, long count)
        {
            if (epoch == null || !_epochs.Contains(epoch)) throw new ArgumentException("Choose an epoch from this session");
            if (start < 0 || count <= 0 || start >= epoch.SampleCount || count > epoch.SampleCount - start)
                throw new ArgumentOutOfRangeException("count", "Select a nonempty range within one continuous epoch");
        }
        private ScopeLogRecord ReadFrame(BinaryReader reader, ScopeSessionEpoch epoch, ScopeSessionFramePointer frame)
        {
            ScopeLogRecord r = ScopeSessionFormat.ReadAt(reader, frame.FileOffset);
            if (r.Kind != ScopeLogKind.Waveform || r.Channel != epoch.Channel
                || r.RateHz != epoch.RateHz || r.Unit != epoch.Unit || r.Name != epoch.Mode
                || r.FirstIndex != frame.FirstIndex || r.Values.Length != frame.Length)
                throw new InvalidDataException("Session frame changed after indexing");
            return r;
        }
        private static int FirstFrame(ScopeSessionEpoch epoch, long start)
        {
            int lo = 0, hi = epoch.Frames.Count;
            while (lo < hi)
            {
                int mid = lo + (hi - lo) / 2;
                var p = epoch.Frames[mid];
                if (p.LocalStart + p.Length <= start) lo = mid + 1; else hi = mid;
            }
            return lo;
        }
        public double[] ReadRange(ScopeSessionEpoch epoch, long start, int count)
        {
            Validate(epoch, start, count);
            if (count > MaxRawWindow) throw new ArgumentOutOfRangeException("count", "Use bounded windows or StreamRange for larger selections");
            var values = new double[count];
            int copied = 0;
            int lo = FirstFrame(epoch, start);
            using (var f = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536))
            using (var reader = new BinaryReader(f, Encoding.UTF8))
                for (int i = lo; i < epoch.Frames.Count && copied < count; i++)
                {
                    var pointer = epoch.Frames[i];
                    long from = Math.Max(start, pointer.LocalStart);
                    long to = Math.Min(start + count, pointer.LocalStart + pointer.Length);
                    if (to <= from) break;
                    var r = ReadFrame(reader, epoch, pointer);
                    int size = (int)(to - from);
                    Array.Copy(r.Values, (int)(from - pointer.LocalStart), values, copied, size);
                    copied += size;
                }
            if (copied != count) throw new InvalidDataException("Indexed range missing verified samples");
            return values;
        }
        /// <summary>Bounded display projection. Wide views use actual frame extrema;
        /// no synthetic samples are ever returned as original waveform data.</summary>
        public ScopeSessionWindow View(ScopeSessionEpoch epoch, long start, long count, int maxPoints = 8192)
        {
            Validate(epoch, start, count);
            if (maxPoints < 4 || maxPoints > 16384) throw new ArgumentOutOfRangeException("maxPoints");
            var xs = new List<double>(); var ys = new List<double>();
            if (count <= Math.Min(MaxRawWindow, maxPoints))
            {
                double[] exact = ReadRange(epoch, start, (int)count);
                for (int i = 0; i < exact.Length; i++)
                { xs.Add((start + i) / epoch.RateHz); ys.Add(exact[i]); }
                return new ScopeSessionWindow { Seconds = xs.ToArray(), Values = ys.ToArray(), SourceSamples = count };
            }
            long end = start + count;
            if (count <= MaxRawWindow)
            {
                // Read at most 131k real values once, then group them in memory.
                double[] exact = ReadRange(epoch, start, (int)count);
                int stride = (int)Math.Max(1, (count + maxPoints / 2 - 1) / (maxPoints / 2));
                for (int a = 0; a < exact.Length; a += stride)
                {
                    double min = double.PositiveInfinity, max = double.NegativeInfinity;
                    long minAt = start + a, maxAt = minAt;
                    for (int i = a; i < Math.Min(exact.Length, a + stride); i++)
                    {
                        double v = exact[i];
                        if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                        if (v < min) { min = v; minAt = start + i; }
                        if (v > max) { max = v; maxAt = start + i; }
                    }
                    AddExtrema(xs, ys, epoch.RateHz, min, max, minAt, maxAt);
                }
            }
            else
            {
                // One pass over only the overlapping frame pointers. Huge
                // windows never reread billions of samples on each pan/zoom;
                // only two clipped edge frames need a disk read. The envelope
                // is drawn from actual recorded extrema, not interpolated data.
                var visible = new List<ScopeSessionFramePointer>();
                int firstFrame = FirstFrame(epoch, start);
                for (int i = firstFrame; i < epoch.Frames.Count; i++)
                {
                    var frame = epoch.Frames[i];
                    if (frame.LocalStart >= end) break;
                    foreach (var tile in frame.Tiles)
                        if (tile.LocalStart < end && tile.LocalStart + tile.Length > start)
                        {
                            visible.Add(tile);
                        }
                }
                int tilesPerBin = Math.Max(1, (visible.Count + maxPoints / 2 - 1) / (maxPoints / 2));
                using (var file = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536))
                using (var reader = new BinaryReader(file, Encoding.UTF8))
                {
                    for (int i = 0; i < visible.Count; i += tilesPerBin)
                    {
                        double min = double.PositiveInfinity, max = double.NegativeInfinity;
                        // A bin with only NaN/Infinity still occupies its own
                        // recorded time. Reusing the viewport's first sample
                        // for every empty bin folds a long invalid interval
                        // into one x position and misorders later evidence.
                        long minAt = Math.Max(start, visible[i].LocalStart), maxAt = minAt;
                        for (int j = i; j < Math.Min(visible.Count, i + tilesPerBin); j++)
                        {
                            var tile = visible[j];
                            double low = tile.Minimum, high = tile.Maximum;
                            long lowAt = tile.LocalStart + tile.MinAt, highAt = tile.LocalStart + tile.MaxAt;
                            if (tile.LocalStart < start || tile.LocalStart + tile.Length > end)
                            {
                                var owner = epoch.Frames[FirstFrame(epoch, tile.LocalStart)];
                                var record = ReadFrame(reader, epoch, owner);
                                low = double.PositiveInfinity; high = double.NegativeInfinity;
                                int first = (int)(Math.Max(start, tile.LocalStart) - owner.LocalStart);
                                int last = (int)(Math.Min(end, tile.LocalStart + tile.Length) - owner.LocalStart);
                                for (int k = first; k < last; k++)
                                {
                                    double v = record.Values[k];
                                    if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                                    if (v < low) { low = v; lowAt = owner.LocalStart + k; }
                                    if (v > high) { high = v; highAt = owner.LocalStart + k; }
                                }
                            }
                            if (low < min) { min = low; minAt = lowAt; }
                            if (high > max) { max = high; maxAt = highAt; }
                        }
                        AddExtrema(xs, ys, epoch.RateHz, min, max, minAt, maxAt);
                    }
                }
            }
            return new ScopeSessionWindow { Seconds = xs.ToArray(), Values = ys.ToArray(),
                SourceSamples = count, IsEnvelope = true };
        }
        private static void AddExtrema(List<double> xs, List<double> ys, double rate,
            double min, double max, long minAt, long maxAt)
        {
            if (min == double.PositiveInfinity)
            { xs.Add(minAt / rate); ys.Add(double.NaN); return; }
            if (minAt <= maxAt)
            { xs.Add(minAt / rate); ys.Add(min); xs.Add(maxAt / rate); ys.Add(max); }
            else
            { xs.Add(maxAt / rate); ys.Add(max); xs.Add(minAt / rate); ys.Add(min); }
        }
        /// <summary>Save an exact selection into a new ENFLOG2 session in bounded blocks.
        /// Original UTC/index/rate/unit are preserved; unrelated streams are not invented.</summary>
        public void SaveRange(ScopeSessionEpoch epoch, long start, long count, string destination,
            CancellationToken cancellation = default(CancellationToken))
        {
            Validate(epoch, start, count);
            if (File.Exists(destination)) throw new IOException("Destination already exists");
            string staged = destination + ".partial-" + Guid.NewGuid().ToString("N");
            try
            {
                using (var input = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536))
                using (var reader = new BinaryReader(input, Encoding.UTF8))
                using (var output = new FileStream(staged, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536))
                using (var writer = new BinaryWriter(output, Encoding.UTF8, true))
                {
                    ScopeSessionFormat.WriteHeader(writer);
                    long copied = 0;
                    for (int i = FirstFrame(epoch, start); i < epoch.Frames.Count; i++)
                    {
                        var pointer = epoch.Frames[i];
                        if (pointer.LocalStart >= start + count) break;
                        long from = Math.Max(start, pointer.LocalStart);
                        long to = Math.Min(start + count, pointer.LocalStart + pointer.Length);
                        if (to <= from) continue;
                        cancellation.ThrowIfCancellationRequested();
                        ScopeLogRecord r = ReadFrame(reader, epoch, pointer);
                        int skip = (int)(from - pointer.LocalStart), length = (int)(to - from);
                        var values = new double[length];
                        Array.Copy(r.Values, skip, values, 0, length);
                        ScopeSessionFormat.Write(writer, new ScopeLogRecord
                        {
                            Kind = ScopeLogKind.Waveform, Channel = epoch.Channel, UtcTicks = r.UtcTicks,
                            FirstIndex = r.FirstIndex < 0 ? -1 : checked(r.FirstIndex + skip),
                            RateHz = r.RateHz, Unit = r.Unit, Name = r.Name, Values = values
                        });
                        copied += length;
                    }
                    if (copied != count) throw new InvalidDataException("Selection did not contain all samples");
                    ScopeSessionFormat.WriteEnd(writer, Inspection.Recovered);
                    writer.Flush(); output.Flush(true);
                }
                cancellation.ThrowIfCancellationRequested();
                if (!ScopeSessionFormat.Inspect(staged).Complete) throw new InvalidDataException("Selection did not seal");
                File.Move(staged, destination);
            }
            finally { if (File.Exists(staged)) File.Delete(staged); }
        }
        public ISampleSource PlayRange(ScopeSessionEpoch epoch, long start, long count)
        { Validate(epoch, start, count); return new ScopeSessionRangeSource(this, epoch, start, count); }
        private sealed class ScopeSessionRangeSource : ISampleSource, IDisposable
        {
            private readonly ScopeSessionIndexedView _view;
            private readonly ScopeSessionEpoch _epoch;
            private readonly long _start, _count;
            private FileStream _file;
            private BinaryReader _reader;
            private ScopeLogRecord _cached;
            private int _frameIndex = -1;
            private bool _disposed;
            public double SampleRateHz { get { return _epoch.RateHz; } }
            public long SamplesEmitted { get; private set; }
            public ScopeSessionRangeSource(ScopeSessionIndexedView view, ScopeSessionEpoch epoch, long start, long count)
            { _view = view; _epoch = epoch; _start = start; _count = count; }
            public double[] Generate(int requested)
            {
                if (_disposed) throw new ObjectDisposedException("ScopeSessionRangeSource");
                if (requested < 0) throw new ArgumentOutOfRangeException("requested");
                int n = (int)Math.Min(Math.Min(requested, MaxRawWindow), _count - SamplesEmitted);
                var result = new double[n];
                int copied = 0;
                while (copied < n)
                {
                    long pos = _start + SamplesEmitted + copied;
                    int index = FirstFrame(_epoch, pos);
                    if (index >= _epoch.Frames.Count) throw new InvalidDataException("Indexed play range missing frame");
                    if (_file == null)
                    {
                        _file = new FileStream(_view._path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 65536);
                        _reader = new BinaryReader(_file, Encoding.UTF8);
                    }
                    if (index != _frameIndex)
                    { _cached = _view.ReadFrame(_reader, _epoch, _epoch.Frames[index]); _frameIndex = index; }
                    var pointer = _epoch.Frames[index];
                    int offset = (int)(pos - pointer.LocalStart);
                    int take = Math.Min(n - copied, pointer.Length - offset);
                    Array.Copy(_cached.Values, offset, result, copied, take);
                    copied += take;
                }
                SamplesEmitted += n;
                return result;
            }
            public void Reset() { if (_disposed) throw new ObjectDisposedException("ScopeSessionRangeSource");
                SamplesEmitted = 0; _cached = null; _frameIndex = -1; }
            public void Dispose() { _disposed = true; if (_reader != null) _reader.Dispose(); _reader = null; _file = null; }
        }
    }
}
