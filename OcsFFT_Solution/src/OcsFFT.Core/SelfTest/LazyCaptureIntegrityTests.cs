// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / LazyCaptureIntegrityTests.cs
// Synthetic deep-file reader tests; no WPF, device or measurement claims.
// =====================================================================
using System;
using System.IO;
using System.Text;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class LazyCaptureIntegrityTests
    {
        private sealed class FragmentedStream : MemoryStream
        {
            private readonly int _maxRead;
            public FragmentedStream(byte[] bytes, int maxRead) : base(bytes) { _maxRead = maxRead; }
            public override int Read(byte[] buffer, int offset, int count)
            {
                return base.Read(buffer, offset, Math.Min(count, _maxRead));
            }
        }

        private static byte[] Bytes(params double[] values)
        {
            var bytes = new byte[values.Length * 8];
            for (int i = 0; i < values.Length; i++)
            {
                byte[] one = BitConverter.GetBytes(values[i]);
                if (!BitConverter.IsLittleEndian) Array.Reverse(one);
                Buffer.BlockCopy(one, 0, bytes, i * 8, 8);
            }
            return bytes;
        }

        // Rewrite only the ASCII header contents, preserving the binary
        // magic/length and payload. These mutations are test-only fixtures.
        private static void ChangeHeader(string path, string before, string after)
        {
            byte[] file = File.ReadAllBytes(path);
            int offset = CaptureFile.Magic.Length + 4;
            int length = BitConverter.ToInt32(file, CaptureFile.Magic.Length);
            string header = Encoding.UTF8.GetString(file, offset, length);
            if (before.Length != after.Length || !header.Contains(before))
                throw new InvalidOperationException("The checksum fixture cannot be mutated as intended.");
            byte[] changed = Encoding.UTF8.GetBytes(header.Replace(before, after));
            if (changed.Length != length) throw new InvalidOperationException("Header length changed.");
            Buffer.BlockCopy(changed, 0, file, offset, length);
            File.WriteAllBytes(path, file);
        }

        private static void MappingChecks()
        {
            var capture = new CaptureData { Samples = new double[12], Gaps = new[] {
                new CaptureGap(0, 1), new CaptureGap(2, 2), new CaptureGap(2, 3),
                new CaptureGap(5, 4), new CaptureGap(10, 5), new CaptureGap(12, 6) }, GapsTotalMissing = 21 };
            int[] full = CaptureGapBoundaries.ForWindow(capture, 12, 0, 12);
            SelfTestHost.Check(full.Length == 3 && full[0] == 2 && full[1] == 5 && full[2] == 10,
                "CAP-D26: duplicate gaps coalesce and capture-edge gaps are excluded");
            int[] window = CaptureGapBoundaries.ForWindow(capture, 12, 2, 8);
            SelfTestHost.Check(window.Length == 1 && window[0] == 3,
                "CAP-D26: only seams strictly inside a window are mapped to relative indices");
            SelfTestHost.Check(CaptureGapBoundaries.ForWindow(capture, 12, 12, 0).Length == 0,
                "CAP-D26: an empty window has no interior seams");
            var legacy = new CaptureData { Samples = new double[4], Gaps = null };
            SelfTestHost.Check(CaptureGapBoundaries.ForWindow(legacy, 4, 0, 4).Length == 0,
                "CAP-D26: a legacy empty ledger maps to no declared seams, not proof of continuity");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { CaptureGapBoundaries.ForWindow(capture, 12, -1, 1); },
                "CAP-D26: negative window start is refused");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { CaptureGapBoundaries.ForWindow(capture, 12, 11, 2); },
                "CAP-D26: a window past the retained sample count is refused");
            var mismatched = new CaptureData { Samples = new double[12], Gaps = new CaptureGap[0] };
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureGapBoundaries.ForWindow(mismatched, 11, 0, 1); },
                "CAP-D26: the loaded array length must match the declared count even without gaps");
            capture.GapsTruncated = true;
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureGapBoundaries.ForWindow(capture, 12, 0, 2); },
                "CAP-D26: truncated ledgers are refused even for a window before the retained marks");
            capture.GapsTruncated = false; capture.Recovered = true;
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureGapBoundaries.ForWindow(capture, 12, 0, 12); },
                "CAP-D26: recovered, checksum-unverified samples are refused");
            capture.Recovered = false; capture.GapsTotalMissing = 20;
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureGapBoundaries.ForWindow(capture, 12, 0, 12); },
                "CAP-D26: gap totals must match the complete ledger");
            capture.Gaps = new[] { new CaptureGap(4, 1), new CaptureGap(3, 1) }; capture.GapsTotalMissing = 2;
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureGapBoundaries.ForWindow(capture, 12, 0, 12); },
                "CAP-D26: out-of-order gaps are refused");
            capture.Gaps = new[] { new CaptureGap(4, 0) }; capture.GapsTotalMissing = 0;
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureGapBoundaries.ForWindow(capture, 12, 0, 12); },
                "CAP-D26: a nonpositive missing count is refused");
            capture.Gaps = new[] { new CaptureGap(13, 1) }; capture.GapsTotalMissing = 1;
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureGapBoundaries.ForWindow(capture, 12, 0, 12); },
                "CAP-D26: a seam outside the retained sample span is refused");
            capture.Gaps = new[] { new CaptureGap(1, long.MaxValue), new CaptureGap(2, 1) }; capture.GapsTotalMissing = long.MaxValue;
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureGapBoundaries.ForWindow(capture, 12, 0, 12); },
                "CAP-D26: the ledger sum cannot overflow");
            capture.Gaps = new CaptureGap[] { null }; capture.GapsTotalMissing = 0;
            SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureGapBoundaries.ForWindow(capture, 12, 0, 12); },
                "CAP-D26: a null gap entry is refused");
            double[] samples = { -1, 1, 1, -1, -1, 1, 1, -1, -1, 1, 1, -1 };
            capture.Samples = samples; capture.Gaps = new[] { new CaptureGap(5, 3) }; capture.GapsTotalMissing = 3;
            var result = DeepMeasure.Analyze(samples, 10, CaptureGapBoundaries.ForWindow(capture, 12, 0, 12));
            SelfTestHost.Check(result.SeamCount == 1 && result.CycleCount == 1,
                "CAP-D26: DeepMeasure does not create the cycle crossing the declared seam");
        }

        public static void Run()
        {
            MappingChecks();
            byte[] bytes = Bytes(11, -22, 0.125);
            using (var fragmented = new FragmentedStream(bytes, 3))
            {
                double[] exact = CaptureFile.ReadRangeSamples(fragmented, 3);
                SelfTestHost.Check(exact.Length == 3 && exact[0] == 11 && exact[1] == -22 && exact[2] == 0.125,
                    "CAP-D21: a complete range survives fragmented reads");
            }
            using (var torn = new FragmentedStream(bytes, 3))
            {
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.ReadRangeSamples(torn, 4); },
                    "CAP-D21: a stream ending inside the requested range is refused, not zero-filled");
            }
            using (var partialDouble = new MemoryStream(new byte[15]))
            {
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.ReadRangeSamples(partialDouble, 2); },
                    "CAP-D21: a partial double is refused");
            }
            using (var empty = new MemoryStream())
            {
                SelfTestHost.Check(CaptureFile.ReadRangeSamples(empty, 0).Length == 0,
                    "CAP-D21: an empty requested range remains empty");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { CaptureFile.ReadRangeSamples(empty, -1); },
                    "CAP-D21: a negative range count is refused");
            }

            string dir = Path.Combine(Path.GetTempPath(), "enf-cap-d21-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "range.enfcap");
                CaptureFile.Save(path, new CaptureData { Samples = new[] { 11.0, -22.0, 0.125 },
                    SampleRateHz = 10, SourceType = "synthetic", CreatedUtc = DateTime.UtcNow });
                double[] range = CaptureFile.LoadRange(path, 1, 99);
                SelfTestHost.Check(range.Length == 2 && range[0] == -22 && range[1] == 0.125,
                    "CAP-D21: an on-disk range clamps to the declared tail");
                int stride;
                double[] preview = CaptureFile.LoadDecimatedStrided(path, 10, out stride);
                SelfTestHost.Check(stride == 1 && preview.Length == 3 && preview[1] == -22,
                    "CAP-D21: the stride-one preview uses the exact range path");

                // v1 files may lack the later gap ledger, but not their hash.
                // Rename each key (equal length, payload untouched) to test
                // that missing checksum metadata is never called verified.
                ChangeHeader(path, "checksum_fn", "checksum_xx");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.Load(path); },
                    "CAP-D22: Load refuses a nonempty file without a checksum function");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate
                {
                    int s; long[] ix; CaptureFile.LoadDecimated(path, 2, out s, out ix);
                }, "CAP-D22: the envelope refuses a missing checksum function");
                CaptureFile.Save(path, new CaptureData { Samples = new[] { 11.0, -22.0, 0.125 },
                    SampleRateHz = 10, SourceType = "synthetic", CreatedUtc = DateTime.UtcNow });
                ChangeHeader(path, "payload_checksum", "payload_checksuX");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.Load(path); },
                    "CAP-D22: Load refuses a nonempty file without a payload checksum");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate
                {
                    int s; long[] ix; CaptureFile.LoadDecimated(path, 2, out s, out ix);
                }, "CAP-D22: the envelope refuses a missing payload checksum");
                CaptureFile.Save(path, new CaptureData { Samples = new[] { 11.0, -22.0, 0.125 },
                    SampleRateHz = 10, SourceType = "synthetic", CreatedUtc = DateTime.UtcNow });
                var info = CaptureFile.ReadHeader(path);
                using (var writer = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.ReadWrite))
                    writer.SetLength(info.PayloadOffset + 16);
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.LoadRange(path, 0, 3); },
                    "CAP-D21: an already truncated capture is refused at header validation");

                string emptyPath = Path.Combine(dir, "empty.enfcap");
                var emptyCapture = new CaptureData { Samples = new double[0], SampleRateHz = 10,
                    SourceType = "synthetic", CreatedUtc = DateTime.UtcNow };
                CaptureFile.Save(emptyPath, emptyCapture);
                long[] indices;
                double[] noSamples = CaptureFile.LoadDecimated(emptyPath, 3, out stride, out indices);
                SelfTestHost.Check(noSamples.Length == 0 && indices.Length == 0 && stride == 1,
                    "CAP-D22: a correctly hashed empty payload produces an empty envelope");
                ChangeHeader(emptyPath, CaptureFile.EmptyPayloadChecksumHex,
                    CaptureFile.EmptyPayloadChecksumHex.ToLowerInvariant());
                noSamples = CaptureFile.LoadDecimated(emptyPath, 3, out stride, out indices);
                SelfTestHost.Check(noSamples.Length == 0 && CaptureFile.Load(emptyPath).Samples.Length == 0,
                    "CAP-D22: lowercase checksum is accepted consistently with Load");
                ChangeHeader(emptyPath, CaptureFile.EmptyPayloadChecksumHex.ToLowerInvariant(), "0000000000000000");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.Load(emptyPath); },
                    "CAP-D22: Load rejects an empty payload with a wrong checksum");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate
                {
                    int s; long[] ix; CaptureFile.LoadDecimated(emptyPath, 3, out s, out ix);
                }, "CAP-D22: the empty envelope rejects the same wrong checksum");
                CaptureFile.Save(emptyPath, emptyCapture);
                ChangeHeader(emptyPath, "fnv1a64", "badxxxx");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.Load(emptyPath); },
                    "CAP-D22: Load rejects an unknown checksum function");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate
                {
                    int s; long[] ix; CaptureFile.LoadDecimated(emptyPath, 3, out s, out ix);
                }, "CAP-D22: the empty envelope rejects the same unknown checksum function");
                CaptureFile.Save(emptyPath, emptyCapture);
                using (var append = new FileStream(emptyPath, FileMode.Append, FileAccess.Write))
                    append.WriteByte(0x5a);
                noSamples = CaptureFile.LoadDecimated(emptyPath, 3, out stride, out indices);
                SelfTestHost.Check(noSamples.Length == 0 && CaptureFile.ReadHeader(emptyPath).Interrupted,
                    "CAP-D22: an interrupted tail is not treated as declared payload");
            }
            finally { Directory.Delete(dir, true); }
        }
    }
}
