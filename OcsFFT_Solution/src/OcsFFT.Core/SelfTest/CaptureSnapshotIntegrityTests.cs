// =====================================================================
// CAP-D46..D53: same-handle lazy reads, observable owner changes and
// cooperative cancellation. Synthetic streams/files, not WPF or hardware.
// =====================================================================
using System;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core
{
    internal static class CaptureSnapshotIntegrityTests
    {
        private sealed class TrackedStream : MemoryStream
        {
            private readonly Action _onDispose;
            private readonly CancellationTokenSource _cancel;
            private readonly long _cancelAt;
            private readonly int _fragment;
            public int PayloadReads;
            public TrackedStream(byte[] bytes, Action onDispose, CancellationTokenSource cancel = null,
                long cancelAt = long.MaxValue, int fragment = int.MaxValue) : base(bytes, false)
            { _onDispose = onDispose; _cancel = cancel; _cancelAt = cancelAt; _fragment = fragment; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                bool inPayload = Position >= _cancelAt;
                int n = base.Read(buffer, offset, inPayload ? Math.Min(count, _fragment) : count);
                if (inPayload && n > 0)
                {
                    PayloadReads++;
                    if (_cancel != null) _cancel.Cancel();
                }
                return n;
            }
            protected override void Dispose(bool disposing)
            { if (disposing && _onDispose != null) _onDispose(); base.Dispose(disposing); }
        }

        private sealed class SwitchingSource
        {
            private readonly byte[] _first, _second;
            public int Opens, Disposals;
            public SwitchingSource(byte[] first, byte[] second) { _first = first; _second = second; }
            public Stream Open()
            {
                Opens++;
                return new TrackedStream(Opens == 1 ? _first : _second, delegate { Disposals++; });
            }
        }

        private static void Save(string path, double rate, double[] data)
        {
            CaptureFile.Save(path, new CaptureData { Samples = data, SampleRateHz = rate,
                SourceType = "synthetic/snapshot", CreatedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc) });
        }

        public static void Run()
        {
            string dir = Path.Combine(Path.GetTempPath(), "enf-cap-snapshot-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string a = Path.Combine(dir, "a.enfcap"), b = Path.Combine(dir, "b.enfcap");
                Save(a, 10, new[] { 1.0, -2, 3, -4 });
                Save(b, 20, new[] { 9.0, 8, 7, 6 });
                byte[] first = File.ReadAllBytes(a), second = File.ReadAllBytes(b);
                var expected = CaptureFile.ReadHeader(a);
                var source = new SwitchingSource(first, second);
                double[] view = CaptureFile.LoadRangeSnapshot(source.Open, 1, 99, null);
                SelfTestHost.Check(source.Opens == 1 && source.Disposals == 1 && view.Length == 3
                    && view[0] == -2 && view[2] == -4,
                    "CAP-D46: range parses and reads one source, clamps the tail and disposes it");
                source = new SwitchingSource(first, second);
                view = CaptureFile.LoadRangeSnapshot(source.Open, 4, 9, null);
                SelfTestHost.Check(source.Opens == 1 && source.Disposals == 1 && view.Length == 0,
                    "CAP-D46: an empty tail still validates and closes the one opened source");
                source = new SwitchingSource(first, second);
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { CaptureFile.LoadRangeSnapshot(source.Open, -1, 1, null); },
                    "CAP-D46: a negative start is refused before opening");
                SelfTestHost.Check(source.Opens == 0, "CAP-D46: invalid range arguments did not invoke the opener");

                source = new SwitchingSource(first, second);
                int stride;
                view = CaptureFile.LoadDecimatedStridedSnapshot(source.Open, 2, null, out stride);
                SelfTestHost.Check(source.Opens == 1 && source.Disposals == 1 && stride == 2 && view.Length == 2
                    && view[0] == 1 && view[1] == 3,
                    "CAP-D47: sparse preview header and selected samples use one opened source");
                source = new SwitchingSource(first, second);
                view = CaptureFile.LoadDecimatedStridedSnapshot(source.Open, 20, null, out stride);
                SelfTestHost.Check(source.Opens == 1 && source.Disposals == 1 && stride == 1 && view.Length == 4
                    && view[0] == 1 && view[3] == -4,
                    "CAP-D47: stride-one preview does not reopen through the range helper");
                string empty = Path.Combine(dir, "empty.enfcap");
                Save(empty, 10, new double[0]);
                source = new SwitchingSource(File.ReadAllBytes(empty), second);
                view = CaptureFile.LoadDecimatedStridedSnapshot(source.Open, 1, null, out stride);
                SelfTestHost.Check(source.Opens == 1 && source.Disposals == 1 && stride == 1 && view.Length == 0,
                    "CAP-D47: empty preview validates and closes its source");

                source = new SwitchingSource(first, second);
                long[] indices; CaptureFile.CaptureHeaderInfo actual;
                view = CaptureFile.LoadDecimatedSnapshot(source.Open, 2, null, CancellationToken.None,
                    out stride, out indices, out actual);
                SelfTestHost.Check(source.Opens == 1 && source.Disposals == 1 && actual.SampleRateHz == 10
                    && stride == 2 && view.Length == 2 && view[0] == -2 && view[1] == -4
                    && indices[0] == 1 && indices[1] == 3,
                    "CAP-D48: verified envelope, true indices and returned header share one source");
                byte[] damaged = (byte[])first.Clone(); damaged[damaged.Length - 1] ^= 1;
                source = new SwitchingSource(damaged, second);
                SelfTestHost.CheckThrows<InvalidDataException>(delegate
                {
                    CaptureFile.LoadDecimatedSnapshot(source.Open, 2, null, CancellationToken.None,
                        out stride, out indices, out actual);
                }, "CAP-D48: a damaged payload remains rejected by the same-stream checksum");
                SelfTestHost.Check(source.Opens == 1 && source.Disposals == 1,
                    "CAP-D48: a checksum failure closes its one stream");
                source = new SwitchingSource(File.ReadAllBytes(empty), second);
                view = CaptureFile.LoadDecimatedSnapshot(source.Open, 1, null, CancellationToken.None,
                    out stride, out indices, out actual);
                SelfTestHost.Check(source.Opens == 1 && source.Disposals == 1 && stride == 1
                    && indices.Length == 0 && view.Length == 0 && actual.SampleCount == 0,
                    "CAP-D48: verified empty envelope still returns metadata and closes its stream");

                using (var cancelled = new CancellationTokenSource())
                {
                    cancelled.Cancel(); source = new SwitchingSource(first, second);
                    SelfTestHost.CheckThrows<OperationCanceledException>(delegate
                    {
                        CaptureFile.LoadDecimatedSnapshot(source.Open, 2, null, cancelled.Token,
                            out stride, out indices, out actual);
                    }, "CAP-D49: pre-cancelled envelope refuses to start");
                    SelfTestHost.Check(source.Opens == 0, "CAP-D49: a pre-cancelled envelope never opens the source");
                }
                string large = Path.Combine(dir, "many.enfcap");
                var many = new double[10000]; for (int i = 0; i < many.Length; i++) many[i] = i;
                Save(large, 10, many);
                byte[] manyBytes = File.ReadAllBytes(large);
                long payloadOffset = CaptureFile.ReadHeader(large).PayloadOffset;
                using (var cancel = new CancellationTokenSource())
                {
                    int disposed = 0;
                    var fragment = new TrackedStream(manyBytes, delegate { disposed++; }, cancel, payloadOffset, 7);
                    SelfTestHost.CheckThrows<OperationCanceledException>(delegate
                    {
                        CaptureFile.LoadDecimatedSnapshot(delegate { return fragment; }, 2, null, cancel.Token,
                            out stride, out indices, out actual);
                    }, "CAP-D49: cancellation interrupts a fragmented payload read before completion");
                    SelfTestHost.Check(fragment.PayloadReads == 1 && disposed == 1,
                        "CAP-D49: cancelled read closes the source without another payload read");
                }

                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.LoadRangeChecked(b, 0, 2, expected); },
                    "CAP-D50: checked range refuses an observably different header");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.LoadDecimatedStridedChecked(b, 2, expected, out stride); },
                    "CAP-D50: checked preview refuses an observably different header");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate
                {
                    CaptureFile.LoadDecimatedChecked(b, 2, expected, CancellationToken.None, out stride, out indices, out actual);
                }, "CAP-D50: checked envelope refuses a changed header before its payload walk");
                SelfTestHost.CheckThrows<ArgumentNullException>(delegate { CaptureFile.LoadRangeChecked(a, 0, 2, null); },
                    "CAP-D50: checked calls cannot silently omit their expected header");
                File.WriteAllBytes(b, first);
                view = CaptureFile.LoadRangeChecked(b, 0, 2, expected);
                SelfTestHost.Check(view.Length == 2 && view[0] == 1,
                    "CAP-D50: an identical header and length permit an unchanged copied file");
                using (var tail = new FileStream(b, FileMode.Append, FileAccess.Write)) tail.WriteByte(42);
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.LoadRangeChecked(b, 0, 2, expected); },
                    "CAP-D50: a changed file length also invalidates the earlier observation");
                File.WriteAllBytes(b, first);
                using (var edit = new FileStream(b, FileMode.Open, FileAccess.Write))
                { edit.Position = expected.PayloadOffset; edit.WriteByte(1); }
                view = CaptureFile.LoadRangeChecked(b, 0, 1, expected);
                SelfTestHost.Check(view.Length == 1 && view[0] != 1,
                    "CAP-D50: an unverified same-header payload edit is explicitly NOT detected");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate
                {
                    CaptureFile.LoadDecimatedChecked(b, 2, expected, CancellationToken.None, out stride, out indices, out actual);
                }, "CAP-D50: the verified envelope still catches this particular payload edit");

                // Replacing a previously valid header with malformed JSON is
                // observable invalid capture data on every supported runtime.
                File.WriteAllBytes(b, first);
                using (var malformed = new FileStream(b, FileMode.Open, FileAccess.Write))
                { malformed.Position = CaptureFile.Magic.Length + 4; malformed.WriteByte((byte)'!'); }
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.LoadRangeChecked(b, 0, 1, expected); },
                    "CAP-D50: malformed replacement JSON is reported as invalid capture data in a checked read");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.Load(b); },
                    "CAP-D50: malformed JSON is reported as invalid capture data in a full read");

                source = new SwitchingSource(first, second);
                var reader = CaptureFile.OpenRangeReaderSnapshot(source.Open, expected);
                double[] one = reader.ReadRange(0, 2), two = reader.ReadRange(2, 2);
                SelfTestHost.Check(source.Opens == 1 && source.Disposals == 0 && one[0] == 1 && two[1] == -4,
                    "CAP-D53: multiple scan chunks share the same open and original header");
                reader.Dispose(); reader.Dispose();
                SelfTestHost.Check(source.Disposals == 1, "CAP-D53: the range reader closes its source exactly once");
                SelfTestHost.CheckThrows<ObjectDisposedException>(delegate { reader.ReadRange(0, 1); },
                    "CAP-D53: a disposed range reader refuses further reads");
                // A real file replacement while a reader is open: the old
                // handle stays on the old file, a newly opened checked view
                // refuses the changed header. FileShare.Delete permits the
                // replacement where the filesystem supports File.Replace.
                string replacePath = Path.Combine(dir, "replace-while-reading.enfcap");
                Save(replacePath, 10, new[] { 1.0, -2, 3, -4 });
                var replaceHeader = CaptureFile.ReadHeader(replacePath);
                using (var held = CaptureFile.OpenRangeReader(replacePath, replaceHeader))
                {
                    double[] oldChunk = held.ReadRange(0, 2);
                    Save(replacePath, 20, new[] { 9.0, 8, 7, 6 });
                    double[] laterChunk = held.ReadRange(2, 2);
                    SelfTestHost.Check(oldChunk[0] == 1 && laterChunk[1] == -4,
                        "CAP-D53: an open reader stays on the old file across atomic path replacement");
                    SelfTestHost.CheckThrows<InvalidDataException>(delegate
                    { CaptureFile.LoadRangeChecked(replacePath, 0, 2, replaceHeader); },
                        "CAP-D53: a new checked open refuses the replacement's changed header");
                }
                var newHeader = CaptureFile.ReadHeader(replacePath);
                view = CaptureFile.LoadRangeChecked(replacePath, 0, 2, newHeader);
                SelfTestHost.Check(newHeader.SampleRateHz == 20 && view[0] == 9,
                    "CAP-D53: reopening explicitly observes the replacement as a new owner");

                source = new SwitchingSource(second, first);
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.OpenRangeReaderSnapshot(source.Open, expected); },
                    "CAP-D53: a scan reader refuses a changed header at open");
                SelfTestHost.Check(source.Opens == 1 && source.Disposals == 1,
                    "CAP-D53: a refused scan reader closes its source");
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
