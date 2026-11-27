// CAP-D78..D80: checksum-verified sparse file display, synthetic inputs.
// Not a WPF rendering test, a board test or a proof of acquisition continuity.
using System;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core
{
    internal static class CaptureSparseEnvelopeTests
    {
        private static void Save(string path, double[] values, CaptureGap[] gaps, long total, bool truncated = false)
        {
            CaptureFile.Save(path, new CaptureData { Samples = values, SampleRateHz = 10,
                SourceType = "synthetic/sparse", CreatedUtc = DateTime.UtcNow,
                Gaps = gaps, GapsTotalMissing = total, GapsTruncated = truncated });
        }

        private static double[] Read(string path, int buckets, out int stride, out long[] indices,
            out int hidden, out int edges)
        {
            CaptureFile.CaptureHeaderInfo actual;
            return CaptureFile.LoadGapAwareDecimatedChecked(path, buckets, CaptureFile.ReadHeader(path),
                CancellationToken.None, out stride, out indices, out actual, out hidden, out edges);
        }

        private static bool Same(double[] a, params double[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i] && !(double.IsNaN(a[i]) && double.IsNaN(b[i]))) return false;
            return true;
        }
        private static bool Same(long[] a, params long[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }
        private sealed class FragmentCancellationStream : Stream
        {
            private readonly Stream _inner;
            private readonly long _payloadOffset;
            private readonly CancellationTokenSource _source;
            private readonly Action _disposed;
            private bool _cancelled;
            internal FragmentCancellationStream(Stream inner, long payloadOffset, CancellationTokenSource source, Action disposed)
            { _inner = inner; _payloadOffset = payloadOffset; _source = source; _disposed = disposed; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                if (_cancelled) throw new InvalidOperationException("A cancelled reader made another I/O call.");
                bool payload = _inner.Position >= _payloadOffset;
                int read = _inner.Read(buffer, offset, payload ? Math.Min(count, 1024) : count);
                if (payload && read > 0) { _cancelled = true; _source.Cancel(); }
                return read;
            }
            public override bool CanRead { get { return _inner.CanRead; } }
            public override bool CanSeek { get { return _inner.CanSeek; } }
            public override bool CanWrite { get { return false; } }
            public override long Length { get { return _inner.Length; } }
            public override long Position { get { return _inner.Position; } set { _inner.Position = value; } }
            public override void Flush() { _inner.Flush(); }
            public override long Seek(long offset, SeekOrigin origin) { return _inner.Seek(offset, origin); }
            public override void SetLength(long value) { throw new NotSupportedException(); }
            public override void Write(byte[] buffer, int offset, int count) { throw new NotSupportedException(); }
            protected override void Dispose(bool disposing)
            {
                if (disposing) { _inner.Dispose(); _disposed(); }
                base.Dispose(disposing);
            }
        }

        private static bool NoBridge(double[] values, long[] indices, long seam)
        {
            bool have = false; long previous = 0;
            for (int i = 0; i < values.Length; i++)
            {
                if (double.IsNaN(values[i])) { have = false; continue; }
                if (double.IsInfinity(values[i])) return false;
                if (have && previous < seam && indices[i] >= seam) return false;
                previous = indices[i]; have = true;
            }
            return true;
        }

        public static void Run()
        {
            string dir = Path.Combine(Path.GetTempPath(), "enf-sparse-envelope-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "capture.enfcap");
            try
            {
                int stride, hidden, edges; long[] ix; double[] y;
                var source = new[] { 1.0, 2, 3, 4, 5, 6, 7, 8 };
                Save(path, source, new[] { new CaptureGap(4, 2) }, 2);
                y = Read(path, 4, out stride, out ix, out hidden, out edges);
                SelfTestHost.Check(stride == 2 && hidden == 0 && edges == 1
                    && Same(y, 2, 4, double.NaN, 6, 8) && Same(ix, 1, 3, 4, 5, 7),
                    "CAP-D78: an edge seam inserts a break before the actual post-seam representative");
                SelfTestHost.Check(NoBridge(y, ix, 4), "CAP-D78: no finite line spans the declared edge seam");
                Save(path, source, new[] { new CaptureGap(3, 1) }, 1);
                y = Read(path, 4, out stride, out ix, out hidden, out edges);
                SelfTestHost.Check(hidden == 1 && edges == 0 && Same(y, 2, double.NaN, 6, 8)
                    && Same(ix, 1, 2, 5, 7) && NoBridge(y, ix, 3),
                    "CAP-D78: an internal seam hides its mixed bucket instead of guessing an ordering");
                Save(path, source, new[] { new CaptureGap(4, 1), new CaptureGap(4, 2) }, 3);
                y = Read(path, 4, out stride, out ix, out hidden, out edges);
                SelfTestHost.Check(edges == 1 && hidden == 0 && y.Length == 5 && NoBridge(y, ix, 4),
                    "CAP-D78: duplicate declared indices form one edge break");
                Save(path, source, new[] { new CaptureGap(0, 1), new CaptureGap(8, 1) }, 2);
                y = Read(path, 4, out stride, out ix, out hidden, out edges);
                SelfTestHost.Check(hidden == 0 && edges == 0 && Same(y, 2, 4, 6, 8),
                    "CAP-D78: file-edge ledger entries do not invent an internal seam");
                Save(path, source, new[] { new CaptureGap(4, 1), new CaptureGap(5, 1) }, 2);
                y = Read(path, 4, out stride, out ix, out hidden, out edges);
                SelfTestHost.Check(hidden == 1 && edges == 0 && Same(y, 2, 4, double.NaN, 8)
                    && NoBridge(y, ix, 4) && NoBridge(y, ix, 5),
                    "CAP-D78: an internal seam suppresses a bucket even if it also begins at a seam");

                Save(path, new[] { 1.0, double.NaN, 3, 4, 5, 6, 7, 8 }, new CaptureGap[0], 0);
                y = Read(path, 4, out stride, out ix, out hidden, out edges);
                SelfTestHost.Check(hidden == 1 && Same(y, double.NaN, 4, 6, 8) && Same(ix, 0, 3, 5, 7),
                    "CAP-D79: an interior NaN cannot disappear behind a finite bucket maximum");
                Save(path, new[] { double.NaN, 1.0, double.PositiveInfinity, 4, 5, double.NegativeInfinity, 7, 8 },
                    new CaptureGap[0], 0);
                y = Read(path, 4, out stride, out ix, out hidden, out edges);
                SelfTestHost.Check(hidden == 3 && Same(y, double.NaN, double.NaN, double.NaN, 8),
                    "CAP-D79: NaN and both infinities hide a bucket irrespective of their position");
                Save(path, new[] { -5.0, 5, 1, 0, 3, -7, -8, 2 }, new CaptureGap[0], 0);
                y = Read(path, 4, out stride, out ix, out hidden, out edges);
                SelfTestHost.Check(hidden == 0 && Same(y, -5, 1, -7, -8) && Same(ix, 0, 2, 5, 6),
                    "CAP-D79: clean buckets keep the first largest absolute sample and its true index");
                var crossing = new double[9001]; crossing[8192] = double.NaN; crossing[8999] = -11;
                Save(path, crossing, new CaptureGap[0], 0);
                y = Read(path, 2, out stride, out ix, out hidden, out edges);
                SelfTestHost.Check(stride == 4501 && hidden == 1 && y.Length == 2 && double.IsNaN(y[1]),
                    "CAP-D79: a non-finite in a bucket crossing a 64 KiB read boundary is not lost");
                Save(path, source, new[] { new CaptureGap(4, 1) }, 1);
                y = Read(path, 8, out stride, out ix, out hidden, out edges);
                SelfTestHost.Check(stride == 1 && y.Length == 9 && double.IsNaN(y[4]) && y[5] == 5
                    && ix[4] == 4 && ix[5] == 4 && NoBridge(y, ix, 4),
                    "CAP-D79: a one-sample bucket preserves the first post-seam value after a same-index break");
                SelfTestHost.Check(y.Length <= 2 * CaptureTraceProjection.MaxBuckets,
                    "CAP-D79: the sparse result stays within the point ceiling");

                Save(path, new double[0], new CaptureGap[0], 0);
                y = Read(path, 1, out stride, out ix, out hidden, out edges);
                SelfTestHost.Check(stride == 1 && y.Length == 0 && ix.Length == 0 && hidden == 0 && edges == 0,
                    "CAP-D80: a verified empty payload produces an empty protected envelope");
                Save(path, source, new CaptureGap[0], 0, true);
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { Read(path, 4, out stride, out ix, out hidden, out edges); },
                    "CAP-D80: a truncated ledger is refused rather than presented as protected");
                Save(path, source, new CaptureGap[0], 0);
                var expected = CaptureFile.ReadHeader(path);
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { Read(path, 0, out stride, out ix, out hidden, out edges); },
                    "CAP-D80: a zero bucket budget is refused");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { Read(path, CaptureTraceProjection.MaxBuckets + 1, out stride, out ix, out hidden, out edges); },
                    "CAP-D80: a bucket budget beyond the hard bound is refused");
                using (var cts = new CancellationTokenSource())
                {
                    cts.Cancel();
                    SelfTestHost.CheckThrows<OperationCanceledException>(delegate {
                        CaptureFile.CaptureHeaderInfo actual;
                        CaptureFile.LoadGapAwareDecimatedChecked(path, 4, expected, cts.Token,
                            out stride, out ix, out actual, out hidden, out edges);
                    }, "CAP-D80: cancellation before the read cannot return a partial protected result");
                }
                Save(path, new double[18000], new CaptureGap[0], 0);
                var cancelHeader = CaptureFile.ReadHeader(path);
                bool disposed = false;
                using (var cts = new CancellationTokenSource())
                {
                    SelfTestHost.CheckThrows<OperationCanceledException>(delegate {
                        CaptureFile.CaptureHeaderInfo actual;
                        CaptureFile.LoadDecimatedSnapshot(delegate {
                            var reader = new FragmentCancellationStream(File.OpenRead(path), cancelHeader.PayloadOffset,
                                cts, delegate { disposed = true; });
                            SelfTestHost.Check(reader.CanRead && reader.CanSeek && !reader.CanWrite,
                                "CAP-D80: the cancellation fixture exposes only a readable, seekable stream");
                            return reader;
                        }, 2, cancelHeader, cts.Token, out stride, out ix, out actual, new CaptureFile.SparseProtection());
                    }, "CAP-D80: cancellation between fragmented payload reads refuses a partial projection");
                    SelfTestHost.Check(disposed, "CAP-D80: cancelling a protected read disposes its owned stream");
                }
                Save(path, source, new CaptureGap[0], 0);
                expected = CaptureFile.ReadHeader(path);
                using (var edit = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    edit.Position = expected.PayloadOffset; int old = edit.ReadByte();
                    edit.Position = expected.PayloadOffset; edit.WriteByte((byte)(old ^ 1));
                }
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { Read(path, 4, out stride, out ix, out hidden, out edges); },
                    "CAP-D80: a same-header payload edit still fails the actual payload checksum");
                Save(path, source, new CaptureGap[0], 0);
                var oldHeader = CaptureFile.ReadHeader(path);
                Save(path, new[] { 10.0, 20 }, new CaptureGap[0], 0);
                SelfTestHost.CheckThrows<InvalidDataException>(delegate {
                    CaptureFile.CaptureHeaderInfo actual;
                    CaptureFile.LoadGapAwareDecimatedChecked(path, 4, oldHeader, CancellationToken.None,
                        out stride, out ix, out actual, out hidden, out edges);
                }, "CAP-D80: an observable replacement header cannot publish under the previous owner");
                Save(path, source, new CaptureGap[0], 0);
                int oldStride; long[] oldIx; CaptureFile.CaptureHeaderInfo oldInfo;
                double[] oldY = CaptureFile.LoadDecimated(path, 4, out oldStride, out oldIx, out oldInfo);
                SelfTestHost.Check(oldStride == 2 && Same(oldY, 2, 4, 6, 8) && Same(oldIx, 1, 3, 5, 7),
                    "CAP-D80: the legacy envelope overload retains its original contract");
            }
            finally
            {
                try { Directory.Delete(dir, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
