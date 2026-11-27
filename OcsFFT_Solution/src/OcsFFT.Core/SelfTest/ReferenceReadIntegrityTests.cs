// =====================================================================
// CAP-D37: bounded reference reads and envelope metadata ownership.
// Synthetic files only; these checks do not authenticate a mutable header.
// =====================================================================
using System;
using System.IO;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core
{
    internal static class ReferenceReadIntegrityTests
    {
        public static void Run()
        {
            string dir = Path.Combine(Path.GetTempPath(), "enf-ref-read-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                string path = Path.Combine(dir, "reference.enfcap");
                var input = new CaptureData
                {
                    Samples = new[] { -1.0, 3, -5, 2 }, SampleRateHz = 20,
                    SourceType = "synthetic", CreatedUtc = DateTime.UtcNow,
                    Gaps = new[] { new CaptureGap(2, 3) }, GapsTotalMissing = 3
                };
                CaptureFile.Save(path, input);
                CaptureData bounded = CaptureFile.LoadBounded(path, 4);
                SelfTestHost.Check(bounded.Samples.Length == 4 && bounded.Samples[2] == -5
                    && bounded.SampleRateHz == 20 && bounded.Gaps.Length == 1 && bounded.Gaps[0].Index == 2,
                    "CAP-D37: a reference at its exact sample bound retains its own data, rate and ledger");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { CaptureFile.LoadBounded(path, -1); },
                    "CAP-D37: a negative sample limit is rejected");
                SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate { CaptureFile.LoadBounded(path, CaptureFile.MaxSamples + 1); },
                    "CAP-D37: a sample limit above the format ceiling is rejected");

                int stride; long[] indices; CaptureFile.CaptureHeaderInfo header;
                double[] envelope = CaptureFile.LoadDecimated(path, 2, out stride, out indices, out header);
                SelfTestHost.Check(stride == 2 && envelope.Length == 2 && envelope[0] == 3 && envelope[1] == -5
                    && indices[0] == 1 && indices[1] == 2 && header.SampleRateHz == 20
                    && header.SampleCount == 4 && header.Gaps.Length == 1 && header.Gaps[0].Index == 2,
                    "CAP-D37: the envelope call returns its parsed header with values and source indices");
                int oldStride; long[] oldIndices;
                double[] oldEnvelope = CaptureFile.LoadDecimated(path, 2, out oldStride, out oldIndices);
                SelfTestHost.Check(oldStride == stride && oldEnvelope.Length == envelope.Length
                    && oldEnvelope[0] == envelope[0] && oldEnvelope[1] == envelope[1]
                    && oldIndices[0] == indices[0] && oldIndices[1] == indices[1],
                    "CAP-D37: the existing envelope overload preserves its result");

                string emptyPath = Path.Combine(dir, "empty.enfcap");
                CaptureFile.Save(emptyPath, new CaptureData { Samples = new double[0], SampleRateHz = 25,
                    SourceType = "synthetic", CreatedUtc = DateTime.UtcNow });
                SelfTestHost.Check(CaptureFile.LoadBounded(emptyPath, 0).Samples.Length == 0,
                    "CAP-D37: a zero limit permits a verified empty payload");
                envelope = CaptureFile.LoadDecimated(emptyPath, 2, out stride, out indices, out header);
                SelfTestHost.Check(envelope.Length == 0 && indices.Length == 0 && stride == 1
                    && header.SampleCount == 0 && header.SampleRateHz == 25,
                    "CAP-D37: a verified empty envelope still returns its own metadata");

                var raw = CaptureFile.ReadHeader(path);
                using (var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite))
                {
                    stream.Position = raw.PayloadOffset;
                    int first = stream.ReadByte();
                    stream.Position = raw.PayloadOffset;
                    stream.WriteByte((byte)(first ^ 1));
                }
                string refusal = null;
                try { CaptureFile.LoadBounded(path, 3); }
                catch (InvalidDataException ex) { refusal = ex.Message; }
                SelfTestHost.Check(refusal != null && refusal.Contains("sample limit"),
                    "CAP-D37: an over-limit file is refused before allocating or hashing its corrupted payload");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate { CaptureFile.LoadBounded(path, 4); },
                    "CAP-D37: an in-limit bounded load still verifies the payload checksum");
                SelfTestHost.CheckThrows<InvalidDataException>(delegate
                {
                    int s; long[] ix; CaptureFile.CaptureHeaderInfo h;
                    CaptureFile.LoadDecimated(path, 2, out s, out ix, out h);
                }, "CAP-D37: an envelope with returned metadata still verifies the payload checksum");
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
