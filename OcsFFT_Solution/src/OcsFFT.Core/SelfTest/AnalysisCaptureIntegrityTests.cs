// Conservative direct-file analysis preflight; fixtures live only in a
// private temporary directory. This tests Core, not the real WPF windows.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class AnalysisCaptureIntegrityTests
    {
        private static CaptureData V1()
        {
            var samples = new double[32];
            for (int i = 0; i < samples.Length; i++) samples[i] = i * 0.125;
            return new CaptureData { Samples = samples, SampleRateHz = 1000,
                SourceType = "synthetic/analysis-integrity", CreatedUtc = DateTime.UtcNow };
        }

        private static DigitalGroup Group(string name)
        {
            var words = new uint[32];
            for (int i = 0; i < words.Length; i++) words[i] = (uint)((i * 257) & 0xffff);
            return new DigitalGroup { Name = name, Words = words, LaneCount = 16, SampleRateHz = 1000 };
        }

        private static UnifiedCapture V2()
        {
            var capture = new UnifiedCapture { CreatedUtc = DateTime.UtcNow, SourceType = "synthetic/analysis-integrity" };
            capture.Analog.Add(new AnalogChannel { Name = "CH1", Samples = V1().Samples, SampleRateHz = 1000 });
            capture.Analog.Add(new AnalogChannel { Name = "CH2", Samples = V1().Samples, SampleRateHz = 2000, ProbeScale = 2 });
            capture.Digital.Add(Group("LA_A"));
            return capture;
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static void Accept(string path, string description)
        {
            string error = null;
            bool exact = false;
            byte[] before = File.ReadAllBytes(path);
            try
            {
                UnifiedCapture capture = CaptureFile.LoadUnified(path);
                DirectAnalysisIntegrity.RequireSupported(capture);
                exact = capture.Analog[0].Samples.Length == 32 && capture.Analog[0].Samples[13] == 13 * 0.125;
            }
            catch (Exception ex) { error = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(error == null && exact && Same(before, File.ReadAllBytes(path)),
                "CAP-A1: " + description, error ?? (exact ? "source bytes changed" : "samples differ"));
        }

        private static void Reject(string path, string expected, string description)
        {
            string error = null;
            byte[] before = File.ReadAllBytes(path);
            try { DirectAnalysisIntegrity.RequireSupported(CaptureFile.LoadUnified(path)); }
            catch (Exception ex) { error = ex.Message; }
            SelfTestHost.Check(error != null && error.IndexOf(expected, StringComparison.OrdinalIgnoreCase) >= 0
                && Same(before, File.ReadAllBytes(path)), "CAP-A1: " + description,
                error == null ? "accepted unexpectedly" : error);
        }

        private static void RejectModel(UnifiedCapture capture, string expected, string description)
        {
            string error = null;
            try { DirectAnalysisIntegrity.RequireSupported(capture); }
            catch (Exception ex) { error = ex.Message; }
            SelfTestHost.Check(error != null && error.IndexOf(expected, StringComparison.OrdinalIgnoreCase) >= 0,
                "CAP-A1: " + description, error ?? "accepted unexpectedly");
        }

        private static void MakeV3WithoutSegments(string v2path, string v3path)
        {
            byte[] source = File.ReadAllBytes(v2path);
            int offset = CaptureFile.Magic.Length + 4;
            int length = BitConverter.ToInt32(source, CaptureFile.Magic.Length);
            var header = (Dictionary<string, object>)Json.Read(Encoding.UTF8.GetString(source, offset, length));
            header["schema_version"] = CaptureFile.SegmentedUnifiedSchemaVersion;
            foreach (object item in (IList)header["digital"])
                ((Dictionary<string, object>)item)["segment_count"] = 0;
            byte[] json = new UTF8Encoding(false).GetBytes(Json.Write(header));
            using (var output = new FileStream(v3path, FileMode.CreateNew, FileAccess.Write))
            {
                byte[] magic = Encoding.ASCII.GetBytes(CaptureFile.Magic);
                byte[] size = BitConverter.GetBytes(json.Length);
                output.Write(magic, 0, magic.Length);
                output.Write(size, 0, size.Length);
                output.Write(json, 0, json.Length);
                output.Write(source, offset + length, source.Length - offset - length);
            }
        }

        public static void Run()
        {
            SelfTestHost.Section("CAP-A1 Direct analysis integrity");
            string dir = Path.Combine(Path.GetTempPath(), "enf-analysis-integrity-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(dir) || File.Exists(dir)) throw new IOException("Temporary fixture path already exists.");
            Directory.CreateDirectory(dir);
            try
            {
                string v1 = Path.Combine(dir, "clean-v1.enfcap"); CaptureFile.Save(v1, V1());
                Accept(v1, "clean v1 is readable without changing its bytes");
                CaptureData empty = V1();
                empty.SourceParams = new Dictionary<string, object> { { "gaps", new object[0] }, { "gaps_total_missing", 0 } };
                string emptyPath = Path.Combine(dir, "empty-v1.enfcap"); CaptureFile.Save(emptyPath, empty);
                Accept(emptyPath, "valid empty v1 gap ledger is not a reported loss");

                UnifiedCapture clean = V2(); clean.SourceParams["Gaps"] = "unrelated operator note";
                string v2 = Path.Combine(dir, "clean-v2.enfcap"); CaptureFile.SaveUnified(v2, clean);
                Accept(v2, "clean v2 preserves multi-channel data and unrelated metadata");
                string v3 = Path.Combine(dir, "empty-v3.enfcap"); MakeV3WithoutSegments(v2, v3);
                Accept(v3, "v3 with no boundaries is not rejected by version number");
                SelfTestHost.Check(DirectAnalysisIntegrity.UnverifiedLabel.IndexOf("unverified", StringComparison.OrdinalIgnoreCase) >= 0,
                    "CAP-A1: an accepted source is not labelled as proven lossless");

                foreach (int index in new[] { 0, 1, 13, 31, 32 })
                {
                    CaptureData gap = V1(); gap.Gaps = new[] { new CaptureGap(index, 5) }; gap.GapsTotalMissing = 5;
                    string path = Path.Combine(dir, "gap-" + index + ".enfcap"); CaptureFile.Save(path, gap);
                    Reject(path, "gap", "v1 reported gap at " + index + " is not flattened");
                }
                CaptureData repeated = V1(); repeated.Gaps = new[] { new CaptureGap(13, 2), new CaptureGap(13, 3) }; repeated.GapsTotalMissing = 5;
                string repeatedPath = Path.Combine(dir, "repeated.enfcap"); CaptureFile.Save(repeatedPath, repeated);
                Reject(repeatedPath, "gap", "duplicate gap entries remain reported loss");
                CaptureData truncated = V1(); truncated.GapsTruncated = true; truncated.GapsTotalMissing = 5;
                string truncatedPath = Path.Combine(dir, "truncated.enfcap"); CaptureFile.Save(truncatedPath, truncated);
                Reject(truncatedPath, "gap", "empty truncated ledger is not a clean source");
                CaptureData truncatedZero = V1(); truncatedZero.GapsTruncated = true; truncatedZero.GapsTotalMissing = 0;
                string zeroPath = Path.Combine(dir, "truncated-zero.enfcap"); CaptureFile.Save(zeroPath, truncatedZero);
                Reject(zeroPath, "gap", "a truncated ledger remains incomplete even when its reported total is zero");
                CaptureData partial = V1(); partial.Gaps = new[] { new CaptureGap(13, 2) }; partial.GapsTruncated = true; partial.GapsTotalMissing = 5;
                string partialPath = Path.Combine(dir, "partial.enfcap"); CaptureFile.Save(partialPath, partial);
                Reject(partialPath, "gap", "partial truncated ledger is not flattened");
                CaptureData interrupted = V1(); interrupted.Interrupted = true;
                string interruptedPath = Path.Combine(dir, "interrupted.enfcap"); CaptureFile.Save(interruptedPath, interrupted);
                Reject(interruptedPath, "interrupt", "v1 interruption is retained rather than hidden");
                string trailingPath = Path.Combine(dir, "trailing.enfcap"); CaptureFile.Save(trailingPath, V1());
                using (var stream = new FileStream(trailingPath, FileMode.Append, FileAccess.Write)) stream.WriteByte(0x55);
                Reject(trailingPath, "interrupt", "v1 trailing checkpoint bytes remain interrupted");
                CaptureData raw = V1(); raw.Provenance = AcquisitionProvenance.AssumedRaw(1000, 1000);
                string rawPath = Path.Combine(dir, "raw.enfcap"); CaptureFile.Save(rawPath, raw);
                Reject(rawPath, "provenance", "explicit raw provenance is not silently erased");
                CaptureData mean = V1(); mean.Provenance = new AcquisitionProvenance(1, 2000, 1000,
                    WireFamily.Average, 2, AcquireMode.Sample, 12, 1, 0);
                string meanPath = Path.Combine(dir, "mean.enfcap"); CaptureFile.Save(meanPath, mean);
                Reject(meanPath, "provenance", "non-raw provenance is not relabelled as an ordinary waveform");

                foreach (string key in new[] { "gaps", "gaps_total_missing", "gaps_truncated" })
                {
                    UnifiedCapture ambiguous = V2(); ambiguous.SourceParams[key] = key == "gaps" ? (object)new object[0] : (object)0;
                    string path = Path.Combine(dir, "unowned-" + key + ".enfcap"); CaptureFile.SaveUnified(path, ambiguous);
                    Reject(path, "unowned", "v2 exact " + key + " is not guessed onto an analog channel");
                }
                UnifiedCapture unownedV3 = V2(); unownedV3.SourceParams["gaps"] = new object[0];
                string u2 = Path.Combine(dir, "unowned-before-v3.enfcap"); CaptureFile.SaveUnified(u2, unownedV3);
                string u3 = Path.Combine(dir, "unowned-v3.enfcap"); MakeV3WithoutSegments(u2, u3);
                Reject(u3, "unowned", "v3 exact raw gap key remains unowned without segments");
                foreach (int index in new[] { 1, 13, 31 })
                {
                    UnifiedCapture segmented = V2(); segmented.Digital[0].SegmentStarts = new[] { index };
                    string path = Path.Combine(dir, "segment-" + index + ".enfcap"); CaptureFile.SaveUnified(path, segmented);
                    Reject(path, "segment", "v3 digital boundary at " + index + " blocks whole-file analysis");
                }
                UnifiedCapture second = V2(); DigitalGroup group = Group("LA_B"); group.SegmentStarts = new[] { 13 }; second.Digital.Add(group);
                string secondPath = Path.Combine(dir, "second-group.enfcap"); CaptureFile.SaveUnified(secondPath, second);
                Reject(secondPath, "segment", "a later digital group's boundary is not ignored");

                string corrupt = Path.Combine(dir, "corrupt.enfcap");
                byte[] bad = File.ReadAllBytes(v2); bad[bad.Length - 1] ^= 1; File.WriteAllBytes(corrupt, bad);
                Reject(corrupt, "checksum", "checksum failure precedes direct analysis preflight");
                UnifiedCapture digitalOnly = V2(); digitalOnly.Analog.Clear();
                RejectModel(digitalOnly, "analog", "a digital-only capture is not an analog source");
                CaptureData recovered = V1(); recovered.Recovered = true;
                RejectModel(UnifiedCapture.FromAnalog(recovered), "recovery", "in-memory recovered samples are not treated as checksum-verified");
                UnifiedCapture added = UnifiedCapture.FromAnalog(V1());
                added.SourceParams["gaps"] = new object[] { new object[] { 13, 5 } };
                added.SourceParams["gaps_total_missing"] = 5;
                RejectModel(added, "ledger changed", "a gap added after v1 wrapping is not ignored");
                CaptureData oldGap = V1(); oldGap.Gaps = new[] { new CaptureGap(13, 5) }; oldGap.GapsTotalMissing = 5;
                UnifiedCapture removed = UnifiedCapture.FromAnalog(oldGap); removed.SourceParams.Clear();
                RejectModel(removed, "ledger changed", "a gap removed after v1 wrapping is not forgotten");
                UnifiedCapture changedOwner = UnifiedCapture.FromAnalog(oldGap); changedOwner.Analog[0].Samples = new double[32];
                RejectModel(changedOwner, "changed", "a changed v1 sample owner cannot inherit the old ledger");
                UnifiedCapture malformed = UnifiedCapture.FromAnalog(V1()); malformed.SourceParams["gaps"] = "not a list";
                RejectModel(malformed, "invalid", "malformed raw v1 metadata fails closed");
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
