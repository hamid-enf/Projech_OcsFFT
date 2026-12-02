// Bounded, explicitly lossy Excel-friendly views of sealed native sessions.
// The .enflog (and the separately selectable full exports) remain bit-exact.
using System;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using System.Xml;

namespace Enf.OcsFFT.Core.Capture
{
    public static partial class ScopeSessionExport
    {
        private const int PreviewTargetBuckets = 60000;
        private const int PreviewMaxRows = 250000; // includes gap and scalar/metric records
        private static readonly string[] PreviewColumns = {
            "utc_iso", "channel", "kind", "name", "unit", "first_index", "offset",
            "rate_hz", "value", "missing", "bucket_samples", "selection", "nonfinite_count"
        };
        private sealed class PreviewPoint
        {
            public ScopeLogRecord Record;
            public int Offset, Represented, Nonfinite;
            public string Selection;
        }
        // A double needs eight bytes on disk. The conservative byte upper bound
        // avoids a third read just to count samples after Inspect has verified CRCs.
        private static int PreviewStride(long sourceBytes)
        {
            long upperBound = sourceBytes / 8;
            long stride = 1 + upperBound / PreviewTargetBuckets;
            return (int)Math.Min(ScopeSessionFormat.MaxValues, Math.Max(1, stride));
        }
        private sealed class PreviewBucket
        {
            public ScopeLogRecord Last;
            public PreviewPoint Min, Max, FirstNonfinite;
            public int Count, Nonfinite;
            public bool CanAppend(ScopeLogRecord r)
            {
                return Last != null && Last.Channel == r.Channel && Last.Kind == r.Kind
                    && Last.Name == r.Name && Last.Unit == r.Unit && Last.RateHz == r.RateHz
                    && Last.FirstIndex >= 0 && r.FirstIndex >= 0
                    && Last.FirstIndex <= long.MaxValue - Last.Values.Length
                    && r.FirstIndex == Last.FirstIndex + Last.Values.Length;
            }
        }
        private static void FlushBucket(PreviewBucket bucket, Action<PreviewPoint> publish)
        {
            if (bucket.Count == 0) return;
            PreviewPoint min = bucket.Min, max = bucket.Max;
            if (min == null)
            {
                // The first non-finite sample remains visible, with a count.
                min = bucket.FirstNonfinite;
                min.Selection = "nonfinite";
                min.Represented = bucket.Count; min.Nonfinite = bucket.Nonfinite;
                publish(min);
            }
            else if (ReferenceEquals(min, max))
            {
                min.Selection = bucket.Count == 1 ? "raw" : "minmax";
                min.Represented = bucket.Count; min.Nonfinite = bucket.Nonfinite;
                publish(min);
            }
            else
            {
                // True acquisition order, even when a maximum precedes a minimum.
                bool minFirst = min.Record.FirstIndex < max.Record.FirstIndex
                    || (min.Record.FirstIndex == max.Record.FirstIndex && min.Offset <= max.Offset);
                min.Selection = "min"; max.Selection = "max";
                min.Represented = max.Represented = bucket.Count;
                min.Nonfinite = max.Nonfinite = bucket.Nonfinite;
                publish(minFirst ? min : max); publish(minFirst ? max : min);
            }
            bucket.Count = bucket.Nonfinite = 0;
            bucket.Min = bucket.Max = bucket.FirstNonfinite = null;
        }
        private static long PreviewPoints(string source, int stride, CancellationToken cancellation,
            Action<PreviewPoint> emit)
        {
            long written = 0;
            Action<PreviewPoint> publish = point =>
            {
                if (++written > PreviewMaxRows)
                    throw new InvalidDataException("Excel-friendly view exceeds " + PreviewMaxRows.ToString(Inv)
                        + " rows (too many short frames or events). Keep the native .enflog or select full CSV/MAT.");
                emit(point);
            };
            // A waveform can cross many small native frames; preserve the extrema
            // of the whole stride rather than emit two rows PER frame. Keep the two
            // channels separate, and never merge across a gap/rate/mode discontinuity.
            var wave = new[] { new PreviewBucket(), new PreviewBucket() };
            foreach (var r in ScopeSessionFormat.Read(source))
            {
                cancellation.ThrowIfCancellationRequested();
                if (r.Kind == ScopeLogKind.Gap)
                {
                    FlushBucket(wave[r.Channel], publish);
                    wave[r.Channel].Last = null;
                    publish(new PreviewPoint { Record = r, Offset = -1, Selection = "gap" });
                    continue;
                }
                if (r.Kind == ScopeLogKind.Waveform && r.FirstIndex >= 0)
                {
                    var bucket = wave[r.Channel];
                    if (bucket.Count > 0 && !bucket.CanAppend(r)) FlushBucket(bucket, publish);
                    for (int i = 0; i < r.Values.Length; i++)
                    {
                        if ((i & 4095) == 0) cancellation.ThrowIfCancellationRequested();
                        double value = r.Values[i];
                        if (double.IsNaN(value) || double.IsInfinity(value))
                        {
                            bucket.Nonfinite++;
                            if (bucket.FirstNonfinite == null)
                                bucket.FirstNonfinite = new PreviewPoint { Record = r, Offset = i };
                        }
                        else
                        {
                            if (bucket.Min == null || value < bucket.Min.Record.Values[bucket.Min.Offset])
                                bucket.Min = new PreviewPoint { Record = r, Offset = i };
                            if (bucket.Max == null || value > bucket.Max.Record.Values[bucket.Max.Offset])
                                bucket.Max = new PreviewPoint { Record = r, Offset = i };
                            if (bucket.Count == 0) bucket.Max = bucket.Min; // single point
                        }
                        bucket.Count++;
                        if (bucket.Count == stride) FlushBucket(bucket, publish);
                    }
                    bucket.Last = r;
                    continue;
                }
                // An unindexed waveform has unknown continuity. It must
                // interrupt the pending indexed bucket, even if the next
                // indexed frame happens to resume at the old next index.
                // Preserve its native order and do not bridge across it.
                if (r.Kind == ScopeLogKind.Waveform)
                {
                    FlushBucket(wave[r.Channel], publish);
                    wave[r.Channel].Last = null;
                }
                // Unindexed waveforms and non-waveform records are kept
                // within their native frames; FFT bin offsets must not be
                // mixed across successive spectra.
                for (int start = 0; start < r.Values.Length; start += stride)
                {
                    cancellation.ThrowIfCancellationRequested();
                    int end = Math.Min(start + stride, r.Values.Length);
                    var bucket = new PreviewBucket { Last = r };
                    for (int i = start; i < end; i++)
                    {
                        double value = r.Values[i];
                        if (double.IsNaN(value) || double.IsInfinity(value))
                        {
                            bucket.Nonfinite++;
                            if (bucket.FirstNonfinite == null)
                                bucket.FirstNonfinite = new PreviewPoint { Record = r, Offset = i };
                        }
                        else
                        {
                            if (bucket.Min == null || value < r.Values[bucket.Min.Offset])
                                bucket.Min = new PreviewPoint { Record = r, Offset = i };
                            if (bucket.Max == null || value > r.Values[bucket.Max.Offset])
                                bucket.Max = new PreviewPoint { Record = r, Offset = i };
                            if (bucket.Count == 0) bucket.Max = bucket.Min;
                        }
                        bucket.Count++;
                    }
                    FlushBucket(bucket, publish);
                }
            }
            FlushBucket(wave[0], publish); FlushBucket(wave[1], publish);
            return written;
        }
        public static void CsvPreviewFile(string source, string destination, long sourceBytes,
            CancellationToken cancellation = default(CancellationToken), Action<long> progress = null)
        {
            if (File.Exists(destination)) throw new IOException("CSV output already exists: " + destination);
            string staged = destination + ".partial-" + Guid.NewGuid().ToString("N");
            int stride = PreviewStride(sourceBytes);
            try
            {
                long written = 0;
                using (var w = new StreamWriter(new FileStream(staged, FileMode.CreateNew,
                    FileAccess.Write, FileShare.None, 65536), new UTF8Encoding(true), 65536))
                {
                    w.WriteLine(string.Join(",", PreviewColumns));
                    ScopeLogRecord prior = null;
                    string before = null, after = null;
                    written = PreviewPoints(source, stride, cancellation, point =>
                    {
                        if (!ReferenceEquals(prior, point.Record))
                        {
                            prior = point.Record;
                            before = CsvPrefix(prior);
                            after = "," + Num(prior.RateHz) + ",";
                        }
                        Row(w, before, after, point.Record, point.Offset,
                            point.Offset < 0 ? double.NaN : point.Record.Values[point.Offset],
                            point.Represented, point.Selection, point.Nonfinite);
                        if ((++written & 16383) == 0 && progress != null) progress(written);
                    });
                }
                cancellation.ThrowIfCancellationRequested();
                File.Move(staged, destination);
                if (progress != null) progress(written);
            }
            finally { if (File.Exists(staged)) File.Delete(staged); }
        }
        private static void Row(TextWriter w, string before, string after, ScopeLogRecord r,
            int offset, double value, int represented, string selection, int nonfinite)
        {
            // Reuse the exact full CSV schema as the first 10 columns.
            w.Write(before);
            if (offset >= 0) w.Write(offset.ToString(Inv));
            w.Write(after);
            if (offset >= 0 && !double.IsNaN(value) && !double.IsInfinity(value)) w.Write(Num(value));
            else if (offset >= 0) w.Write(Csv(Num(value)));
            w.Write(','); if (r.Kind == ScopeLogKind.Gap) w.Write(r.Missing.ToString(Inv));
            w.Write(','); w.Write(represented.ToString(Inv));
            w.Write(','); w.Write(selection);
            w.Write(','); w.Write(nonfinite.ToString(Inv));
            w.WriteLine();
        }
        private static void ExcelPreviewRow(XmlWriter x, PreviewPoint point, int row)
        {
            var r = point.Record;
            int i = point.Offset;
            x.WriteStartElement("row", SheetNs); x.WriteAttributeString("r", row.ToString(Inv));
            TextCell(x, Date(r.UtcTicks), 1, row); TextCell(x, "CH" + (r.Channel + 1), 2, row);
            TextCell(x, r.Kind.ToString(), 3, row); TextCell(x, r.Name, 4, row); TextCell(x, r.Unit, 5, row);
            if (r.FirstIndex >= 0) NumberCell(x, r.FirstIndex.ToString(Inv), 6, row); else TextCell(x, "", 6, row);
            if (i >= 0) NumberCell(x, i.ToString(Inv), 7, row); else TextCell(x, "", 7, row);
            NumberCell(x, Num(r.RateHz), 8, row);
            if (i >= 0 && !double.IsNaN(r.Values[i]) && !double.IsInfinity(r.Values[i])) NumberCell(x, Num(r.Values[i]), 9, row);
            else TextCell(x, i >= 0 ? Num(r.Values[i]) : "", 9, row);
            if (r.Kind == ScopeLogKind.Gap) NumberCell(x, r.Missing.ToString(Inv), 10, row); else TextCell(x, "", 10, row);
            NumberCell(x, point.Represented.ToString(Inv), 11, row);
            TextCell(x, point.Selection, 12, row);
            NumberCell(x, point.Nonfinite.ToString(Inv), 13, row);
            x.WriteEndElement();
        }
        public static void ExcelPreviewFile(string source, string destination, long sourceBytes,
            CancellationToken cancellation = default(CancellationToken), Action<long, long> progress = null)
        {
            if (File.Exists(destination)) throw new IOException("Excel output already exists: " + destination);
            string staged = destination + ".partial-" + Guid.NewGuid().ToString("N");
            try
            {
                cancellation.ThrowIfCancellationRequested();
                long written;
                using (var zip = new ZipArchive(new FileStream(staged, FileMode.CreateNew,
                    FileAccess.ReadWrite, FileShare.None, 65536), ZipArchiveMode.Create))
                {
                    using (var sheet = Xml(zip, "xl/worksheets/sheet1.xml"))
                    {
                        sheet.WriteStartDocument(); sheet.WriteStartElement("worksheet", SheetNs);
                        sheet.WriteStartElement("sheetData", SheetNs);
                        sheet.WriteStartElement("row", SheetNs); sheet.WriteAttributeString("r", "1");
                        for (int c = 0; c < PreviewColumns.Length; c++) TextCell(sheet, PreviewColumns[c], c + 1, 1);
                        sheet.WriteEndElement();
                        long emitted = 0;
                        written = PreviewPoints(source, PreviewStride(sourceBytes), cancellation, point =>
                        {
                            ExcelPreviewRow(sheet, point, checked((int)++emitted + 1));
                            if ((emitted & 16383) == 0 && progress != null) progress(emitted, -1);
                        });
                        sheet.WriteEndElement(); sheet.WriteEndElement();
                    }
                    cancellation.ThrowIfCancellationRequested();
                    WriteXlsxParts(zip, 1);
                }
                cancellation.ThrowIfCancellationRequested();
                File.Move(staged, destination);
                if (progress != null) progress(written, written);
            }
            finally { if (File.Exists(staged)) File.Delete(staged); }
        }
    }
}
