// CAP-D54..D56: cancellable, bounded reference reads and observed ownership.
// Synthetic streams/files only; not Windows/WPF or an immutable snapshot.
using System;
using System.IO;
using System.Threading;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core
{
    internal static class ReferenceLifecycleIntegrityTests
    {
        private sealed class TrackedStream : MemoryStream
        {
            private readonly Action _dispose;
            private readonly CancellationTokenSource _cancel;
            private readonly long _payloadOffset;
            private readonly int _fragment;
            public int TrackedReads;
            public TrackedStream(byte[] bytes, Action dispose, long payloadOffset,
                CancellationTokenSource cancel = null, int fragment = int.MaxValue) : base(bytes, false)
            { _dispose = dispose; _payloadOffset = payloadOffset; _cancel = cancel; _fragment = fragment; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                bool payload = Position >= _payloadOffset;
                int read = base.Read(buffer, offset, payload ? Math.Min(count, _fragment) : count);
                if (payload && read > 0)
                {
                    TrackedReads++;
                    if (_cancel != null) _cancel.Cancel();
                }
                return read;
            }
            protected override void Dispose(bool disposing)
            { if (disposing && _dispose != null) _dispose(); base.Dispose(disposing); }
        }

        private static void Save(string path, double rate, double[] samples)
        {
            CaptureFile.Save(path, new CaptureData { Samples = samples, SampleRateHz = rate,
                SourceType = "reference/lifecycle-test", CreatedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
                Gaps = new[] { new CaptureGap(2, 3) }, GapsTotalMissing = 3 });
        }

        public static void Run()
        {
            string dir = Path.Combine(Path.GetTempPath(), "enf-ref-life-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string a = Path.Combine(dir, "a.enfcap"), b = Path.Combine(dir, "b.enfcap");
                double[] samples = new double[5000];
                for (int i = 0; i < samples.Length; i++) samples[i] = i - 2500;
                Save(a, 10, samples); Save(b, 20, samples);
                byte[] bytes = File.ReadAllBytes(a), other = File.ReadAllBytes(b);
                CaptureFile.CaptureHeaderInfo header = CaptureFile.ReadHeader(a);
                int opens = 0, disposals = 0;
                using (var precancel = new CancellationTokenSource())
                {
                    precancel.Cancel();
                    SelfTestHost.CheckThrows<OperationCanceledException>(delegate
                    {
                        CaptureFile.LoadBoundedSnapshot(delegate { opens++; return new MemoryStream(bytes, false); },
                            samples.Length, header, precancel.Token);
                    }, "CAP-D54: pre-cancelled bounded reference refuses to start");
                    SelfTestHost.Check(opens == 0, "CAP-D54: pre-cancellation happens before opening a source");
                    SelfTestHost.CheckThrows<OperationCanceledException>(delegate
                    { CaptureFile.LoadBounded(Path.Combine(dir, "absent.enfcap"), samples.Length, precancel.Token); },
                        "CAP-D54: the public bounded overload also checks cancellation before opening");
                }
                using (var cancelHeader = new CancellationTokenSource())
                {
                    disposals = 0;
                    var fragment = new TrackedStream(bytes, delegate { disposals++; }, 0, cancelHeader, 3);
                    SelfTestHost.CheckThrows<OperationCanceledException>(delegate
                    { CaptureFile.LoadBoundedSnapshot(delegate { return fragment; }, samples.Length, header, cancelHeader.Token); },
                        "CAP-D54: cancellation interrupts a fragmented header read");
                    SelfTestHost.Check(fragment.TrackedReads == 1 && disposals == 1,
                        "CAP-D54: the cancelled header stops before the next fragment and closes its source");
                }
                using (var cancel = new CancellationTokenSource())
                {
                    disposals = 0;
                    var fragment = new TrackedStream(bytes, delegate { disposals++; }, header.PayloadOffset, cancel, 7);
                    SelfTestHost.CheckThrows<OperationCanceledException>(delegate
                    { CaptureFile.LoadBoundedSnapshot(delegate { return fragment; }, samples.Length, header, cancel.Token); },
                        "CAP-D54: cancellation interrupts a fragmented full-rate payload read");
                    SelfTestHost.Check(fragment.TrackedReads == 1 && disposals == 1,
                        "CAP-D54: cancelled full-rate reads stop before another fragment and dispose their source");
                }
                using (var cancelLast = new CancellationTokenSource())
                {
                    disposals = 0;
                    var finalRead = new TrackedStream(bytes, delegate { disposals++; }, header.PayloadOffset, cancelLast);
                    SelfTestHost.CheckThrows<OperationCanceledException>(delegate
                    { CaptureFile.LoadBoundedSnapshot(delegate { return finalRead; }, samples.Length, header, cancelLast.Token); },
                        "CAP-D54: cancellation after the final payload fragment prevents publication");
                    SelfTestHost.Check(finalRead.TrackedReads == 1 && disposals == 1,
                        "CAP-D54: a final-fragment cancellation closes its source");
                }

                opens = disposals = 0;
                Func<Stream> switching = delegate
                {
                    opens++;
                    return new TrackedStream(opens == 1 ? bytes : other, delegate { disposals++; }, header.PayloadOffset);
                };
                CaptureData loaded = CaptureFile.LoadBoundedSnapshot(switching, samples.Length, header, CancellationToken.None);
                SelfTestHost.Check(opens == 1 && disposals == 1 && loaded.SampleRateHz == 10
                    && loaded.Samples.Length == samples.Length && loaded.Samples[42] == samples[42]
                    && loaded.Gaps.Length == 1 && loaded.Gaps[0].Index == 2,
                    "CAP-D55: bounded reference metadata and payload use one observed source and close it");
                opens = disposals = 0;
                SelfTestHost.CheckThrows<InvalidDataException>(delegate
                {
                    CaptureFile.LoadBoundedSnapshot(delegate { opens++; return new TrackedStream(other,
                        delegate { disposals++; }, header.PayloadOffset); }, samples.Length, header, CancellationToken.None);
                }, "CAP-D55: a different observed header is refused before publishing the reference");
                SelfTestHost.Check(opens == 1 && disposals == 1,
                    "CAP-D55: a refused header closes its one source");
                byte[] appended = new byte[bytes.Length + 1]; Array.Copy(bytes, appended, bytes.Length);
                SelfTestHost.CheckThrows<InvalidDataException>(delegate
                { CaptureFile.LoadBoundedSnapshot(delegate { return new MemoryStream(appended, false); },
                    samples.Length, header, CancellationToken.None); },
                    "CAP-D55: a same-header length change is also refused");
                SelfTestHost.CheckThrows<ArgumentNullException>(delegate
                { CaptureFile.LoadBoundedChecked(a, samples.Length, null, CancellationToken.None); },
                    "CAP-D55: checked bounded loads require an observed header");
                loaded = CaptureFile.LoadBoundedChecked(a, samples.Length, header, CancellationToken.None);
                SelfTestHost.Check(loaded.Samples[0] == -2500 && loaded.Samples[4999] == 2499 && loaded.SampleRateHz == 10,
                    "CAP-D55: a matching checked file preserves its samples and rate");

                disposals = 0;
                var bounded = new TrackedStream(bytes, delegate { disposals++; }, header.PayloadOffset);
                SelfTestHost.CheckThrows<InvalidDataException>(delegate
                { CaptureFile.LoadBoundedSnapshot(delegate { return bounded; }, samples.Length - 1, header, CancellationToken.None); },
                    "CAP-D56: an over-limit full reference is refused");
                SelfTestHost.Check(bounded.TrackedReads == 0 && disposals == 1,
                    "CAP-D56: the over-limit read does not touch payload bytes and closes its source");
                byte[] damaged = (byte[])bytes.Clone(); damaged[damaged.Length - 1] ^= 1;
                SelfTestHost.CheckThrows<InvalidDataException>(delegate
                { CaptureFile.LoadBoundedSnapshot(delegate { return new MemoryStream(damaged, false); },
                    samples.Length, header, CancellationToken.None); },
                    "CAP-D56: a same-header payload edit is rejected by the full-read checksum");
                loaded = CaptureFile.LoadBounded(a, samples.Length);
                CaptureData cancelable = CaptureFile.LoadBounded(a, samples.Length, CancellationToken.None);
                SelfTestHost.Check(loaded.Samples.Length == cancelable.Samples.Length && loaded.Samples[123] == cancelable.Samples[123]
                    && loaded.SampleRateHz == cancelable.SampleRateHz && loaded.GapsTotalMissing == cancelable.GapsTotalMissing,
                    "CAP-D56: the existing bounded overload retains verified behavior");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate
                { CaptureFile.LoadBounded(a, -1, CancellationToken.None); },
                    "CAP-D56: a negative limit is still rejected by the new overload");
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
