// CAP-M1: file -> MSO preflight and conversion. Fixtures are synthetic and
// live only in a private temporary directory; this does not exercise WPF.
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class MsoFileIntegrityTests
    {
        private static CaptureData AnalogV1()
        {
            var samples = new double[32];
            for (int i = 0; i < samples.Length; i++) samples[i] = i * 0.125;
            return new CaptureData { Samples = samples, SampleRateHz = 1000,
                SourceType = "synthetic/mso-integrity", CreatedUtc = DateTime.UtcNow };
        }

        private static DigitalGroup Digital(string name)
        {
            var words = new uint[32];
            for (int i = 0; i < words.Length; i++) words[i] = (uint)((i * 257) & 0xffff);
            words[23] = 0x8001u;
            return new DigitalGroup { Name = name, Words = words, LaneCount = 16, SampleRateHz = 2000 };
        }

        private static UnifiedCapture Mixed()
        {
            var capture = new UnifiedCapture { CreatedUtc = DateTime.UtcNow, SourceType = "synthetic/mso-integrity" };
            capture.Analog.Add(new AnalogChannel { Name = "CH1", Samples = AnalogV1().Samples, SampleRateHz = 1000 });
            capture.Analog.Add(new AnalogChannel { Name = "CH2", Samples = AnalogV1().Samples, SampleRateHz = 1000, ProbeScale = 2 });
            capture.Digital.Add(Digital("LA_A"));
            return capture;
        }

        private static bool Same(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private static void Allows(string path, int maxSamples, Func<MixedCapture, string, bool> check, string description)
        {
            byte[] before = File.ReadAllBytes(path);
            string problem = null;
            bool correct = false;
            try
            {
                string note;
                MixedCapture result = MixedCapture.FromUnified(CaptureFile.LoadUnified(path), maxSamples, out note);
                correct = check(result, note) && note.IndexOf("unverified", StringComparison.OrdinalIgnoreCase) >= 0;
            }
            catch (Exception ex) { problem = ex.GetType().Name + ": " + ex.Message; }
            SelfTestHost.Check(problem == null && correct && Same(before, File.ReadAllBytes(path)),
                "CAP-M1: " + description,
                problem ?? (correct ? "source bytes changed" : "view or unverified label differs"));
        }

        private static void Refuses(string path, string expected, string description)
        {
            byte[] before = File.ReadAllBytes(path);
            string error = null;
            try { string note; MixedCapture.FromUnified(CaptureFile.LoadUnified(path), 16, out note); }
            catch (Exception ex) { error = ex.Message; }
            SelfTestHost.Check(error != null && error.IndexOf(expected, StringComparison.OrdinalIgnoreCase) >= 0
                && Same(before, File.ReadAllBytes(path)), "CAP-M1: " + description,
                error ?? "accepted unexpectedly");
        }

        private static void RefusesModel(UnifiedCapture capture, string expected, string description)
        {
            string error = null;
            try { string note; MixedCapture.FromUnified(capture, 16, out note); }
            catch (Exception ex) { error = ex.Message; }
            SelfTestHost.Check(error != null && error.IndexOf(expected, StringComparison.OrdinalIgnoreCase) >= 0,
                "CAP-M1: " + description, error ?? "accepted unexpectedly");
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
            SelfTestHost.Section("CAP-M1 MSO file integrity");
            string dir = Path.Combine(Path.GetTempPath(), "enf-mso-integrity-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(dir) || File.Exists(dir)) throw new IOException("Temporary fixture path already exists.");
            Directory.CreateDirectory(dir);
            try
            {
                string v1 = Path.Combine(dir, "clean-v1.enfcap"); CaptureFile.Save(v1, AnalogV1());
                Allows(v1, 16, delegate(MixedCapture m, string n) {
                    return m.SampleCount == 16 && m.SampleRateHz == 1000 && m.Analog[0][0] == 2.0
                        && m.Analog[0][15] == 31 * 0.125 && n.IndexOf("comparator", StringComparison.OrdinalIgnoreCase) >= 0;
                }, "v1 analog-only remains usable with an explicitly derived comparator");
                CaptureData empty = AnalogV1();
                empty.SourceParams = new Dictionary<string, object> { { "gaps", new object[0] }, { "gaps_total_missing", 0 } };
                string emptyV1 = Path.Combine(dir, "empty-v1.enfcap"); CaptureFile.Save(emptyV1, empty);
                Allows(emptyV1, 16, delegate(MixedCapture m, string n) { return m.SampleCount == 16; },
                    "a valid empty v1 ledger is not treated as reported loss");

                UnifiedCapture mixed = Mixed(); mixed.SourceParams["Gaps"] = "unrelated operator note";
                string v2 = Path.Combine(dir, "clean-v2.enfcap"); CaptureFile.SaveUnified(v2, mixed);
                Allows(v2, 64, delegate(MixedCapture m, string n) {
                    return m.SampleCount == 32 && m.SampleRateHz == 2000 && m.AnalogChannelCount == 2
                        && Math.Abs(m.Analog[0][3] - 0.1875) < 1e-12 && Math.Abs(m.Analog[1][3] - 0.375) < 1e-12
                        && m.Words[23] == 0x8001u && m.Level(15, 23) == 1
                        && n.IndexOf("assum", StringComparison.OrdinalIgnoreCase) >= 0;
                }, "equal-rate analog channels and a faster digital group keep their expected resampling");
                string v3 = Path.Combine(dir, "empty-v3.enfcap"); MakeV3WithoutSegments(v2, v3);
                Allows(v3, 64, delegate(MixedCapture m, string n) { return m.SampleCount == 32 && m.Level(15, 23) == 1; },
                    "v3 with zero boundaries remains readable");
                UnifiedCapture onlyDigital = Mixed(); onlyDigital.Analog.Clear();
                string digital = Path.Combine(dir, "digital-only.enfcap"); CaptureFile.SaveUnified(digital, onlyDigital);
                Allows(digital, 16, delegate(MixedCapture m, string n) {
                    return m.SampleCount == 16 && m.SampleRateHz == 2000 && m.LaneCount == 16
                        && m.Words[7] == 0x8001u && m.Level(15, 7) == 1 && m.Analog[0][7] == 3.3
                        && n.IndexOf("monitor", StringComparison.OrdinalIgnoreCase) >= 0;
                }, "digital-only 16-lane files keep D15 and the monitor is identified as derived");
                UnifiedCapture groups = Mixed(); groups.Digital.Add(Digital("LA_B"));
                string multigroup = Path.Combine(dir, "multigroup-clean.enfcap"); CaptureFile.SaveUnified(multigroup, groups);
                Allows(multigroup, 64, delegate(MixedCapture m, string n) { return m.SampleCount == 32 && m.Level(15, 23) == 1; },
                    "an unsegmented later group does not prevent the existing first-group view");

                UnifiedCapture derived = Mixed(); derived.SourceType = "mso/aligned-view";
                string derivedPath = Path.Combine(dir, "derived-source.enfcap"); CaptureFile.SaveUnified(derivedPath, derived);
                Allows(derivedPath, 64, delegate(MixedCapture m, string n) {
                    return m.SampleCount == 32 && n.IndexOf("may be synthetic", StringComparison.OrdinalIgnoreCase) >= 0;
                }, "a reopened derived view warns that monitor or comparator traces may be synthetic");

                bool existingRefused = false;
                byte[] v2Before = File.ReadAllBytes(v2);
                try { CaptureFile.SaveUnifiedNew(v2, Mixed()); }
                catch (IOException) { existingRefused = true; }
                SelfTestHost.Check(existingRefused && Same(v2Before, File.ReadAllBytes(v2)),
                    "CAP-M1: exclusive export refuses and preserves an existing file");
                string fresh = Path.Combine(dir, "fresh-export.enfcap");
                byte[] sentinel = new byte[] { 4, 3, 2, 1 };
                File.WriteAllBytes(fresh + ".tmp", sentinel);
                CaptureFile.SaveUnifiedNew(fresh, Mixed());
                UnifiedCapture freshRead = CaptureFile.LoadUnified(fresh);
                SelfTestHost.Check(freshRead.Digital.Count == 1 && freshRead.Digital[0].LaneCount == 16
                    && freshRead.Digital[0].Words[23] == 0x8001u,
                    "CAP-M1: exclusive export is checksum-readable and preserves D15");
                SelfTestHost.Check(Same(sentinel, File.ReadAllBytes(fresh + ".tmp")),
                    "CAP-M1: exclusive export never touches a pre-existing .tmp sentinel");
                string collision = Path.Combine(dir, "source-temp-collision.enfcap");
                File.Copy(v1, collision + ".tmp");
                byte[] collisionBefore = File.ReadAllBytes(collision + ".tmp");
                CaptureFile.SaveUnifiedNew(collision, Mixed());
                SelfTestHost.Check(Same(collisionBefore, File.ReadAllBytes(collision + ".tmp"))
                    && CaptureFile.LoadUnified(collision).Digital.Count == 1,
                    "CAP-M1: a source whose name is destination plus .tmp remains untouched");
                UnifiedCapture invalidSave = Mixed(); invalidSave.Analog[0].SampleRateHz = double.NaN;
                string invalidPath = Path.Combine(dir, "invalid-export.enfcap");
                bool invalidRefused = false;
                try { CaptureFile.SaveUnifiedNew(invalidPath, invalidSave); }
                catch (Exception ex) { invalidRefused = ex.Message.IndexOf("invalid", StringComparison.OrdinalIgnoreCase) >= 0; }
                SelfTestHost.Check(invalidRefused && !File.Exists(invalidPath),
                    "CAP-M1: invalid export is refused before creating its destination");

                foreach (int index in new[] { 0, 1, 13, 31, 32 })
                {
                    CaptureData gap = AnalogV1(); gap.Gaps = new[] { new CaptureGap(index, 5) }; gap.GapsTotalMissing = 5;
                    string path = Path.Combine(dir, "gap-" + index + ".enfcap"); CaptureFile.Save(path, gap);
                    Refuses(path, "gap", "v1 reported gap at " + index + " is not flattened, even outside the crop");
                }
                CaptureData repeated = AnalogV1(); repeated.Gaps = new[] { new CaptureGap(13, 2), new CaptureGap(13, 3) }; repeated.GapsTotalMissing = 5;
                string repeatedPath = Path.Combine(dir, "repeated.enfcap"); CaptureFile.Save(repeatedPath, repeated);
                Refuses(repeatedPath, "gap", "duplicate gap entries are still reported loss");
                CaptureData truncated = AnalogV1(); truncated.GapsTruncated = true; truncated.GapsTotalMissing = 5;
                string truncatedPath = Path.Combine(dir, "truncated.enfcap"); CaptureFile.Save(truncatedPath, truncated);
                Refuses(truncatedPath, "gap", "an empty truncated ledger is not clean");
                CaptureData truncatedZero = AnalogV1(); truncatedZero.GapsTruncated = true; truncatedZero.GapsTotalMissing = 0;
                string zeroPath = Path.Combine(dir, "truncated-zero.enfcap"); CaptureFile.Save(zeroPath, truncatedZero);
                Refuses(zeroPath, "gap", "zero-total truncation is still incomplete");
                CaptureData interrupted = AnalogV1(); interrupted.Interrupted = true;
                string interruptedPath = Path.Combine(dir, "interrupted.enfcap"); CaptureFile.Save(interruptedPath, interrupted);
                Refuses(interruptedPath, "interrupt", "v1 interruption is not hidden");
                string trailing = Path.Combine(dir, "trailing.enfcap"); CaptureFile.Save(trailing, AnalogV1());
                using (var stream = new FileStream(trailing, FileMode.Append, FileAccess.Write)) stream.WriteByte(0x55);
                Refuses(trailing, "interrupt", "trailing checkpoint bytes retain their interruption status");
                CaptureData raw = AnalogV1(); raw.Provenance = AcquisitionProvenance.AssumedRaw(1000, 1000);
                string rawPath = Path.Combine(dir, "raw.enfcap"); CaptureFile.Save(rawPath, raw);
                Refuses(rawPath, "provenance", "explicit raw provenance is not silently erased");
                CaptureData mean = AnalogV1(); mean.Provenance = new AcquisitionProvenance(1, 2000, 1000,
                    WireFamily.Average, 2, AcquireMode.Sample, 12, 1, 0);
                string meanPath = Path.Combine(dir, "mean.enfcap"); CaptureFile.Save(meanPath, mean);
                Refuses(meanPath, "provenance", "averaged provenance is not relabelled as ordinary raw samples");

                foreach (string key in new[] { "gaps", "gaps_total_missing", "gaps_truncated" })
                {
                    UnifiedCapture ambiguous = Mixed(); ambiguous.SourceParams[key] = key == "gaps" ? (object)new object[0] : (object)0;
                    string path = Path.Combine(dir, "unowned-" + key + ".enfcap"); CaptureFile.SaveUnified(path, ambiguous);
                    Refuses(path, "unowned", "the v2 exact " + key + " key is not guessed onto a channel");
                }
                UnifiedCapture unowned = Mixed(); unowned.Analog.Clear(); unowned.SourceParams["gaps"] = new object[0];
                string unownedPath = Path.Combine(dir, "digital-unowned.enfcap"); CaptureFile.SaveUnified(unownedPath, unowned);
                Refuses(unownedPath, "unowned", "digital-only unowned gap metadata is not silently dropped");
                string unownedV3 = Path.Combine(dir, "unowned-v3.enfcap"); MakeV3WithoutSegments(unownedPath, unownedV3);
                Refuses(unownedV3, "unowned", "v3 unowned metadata is not assigned to an arbitrary stream");

                foreach (int index in new[] { 1, 13, 31 })
                {
                    UnifiedCapture segmented = Mixed(); segmented.Digital[0].SegmentStarts = new[] { index };
                    string path = Path.Combine(dir, "segment-" + index + ".enfcap"); CaptureFile.SaveUnified(path, segmented);
                    Refuses(path, "segment", "digital seam at " + index + " blocks the whole file before resampling");
                }
                UnifiedCapture second = Mixed(); DigitalGroup later = Digital("LA_B"); later.SegmentStarts = new[] { 13 }; second.Digital.Add(later);
                string secondPath = Path.Combine(dir, "later-segment.enfcap"); CaptureFile.SaveUnified(secondPath, second);
                Refuses(secondPath, "segment", "a seam in a later digital group is not discarded");
                UnifiedCapture digitalSeam = Mixed(); digitalSeam.Analog.Clear(); digitalSeam.Digital[0].SegmentStarts = new[] { 13 };
                string digitalSeamPath = Path.Combine(dir, "digital-segment.enfcap"); CaptureFile.SaveUnified(digitalSeamPath, digitalSeam);
                Refuses(digitalSeamPath, "segment", "digital-only segments are not shown as continuous");

                UnifiedCapture different = Mixed(); different.Analog[1].SampleRateHz = 2000;
                string differentPath = Path.Combine(dir, "analog-rates.enfcap"); CaptureFile.SaveUnified(differentPath, different);
                Refuses(differentPath, "analog", "different analog rates cannot silently share CH1's timebase");
                UnifiedCapture near = Mixed(); near.Analog[1].SampleRateHz = 1000.000000001;
                string nearPath = Path.Combine(dir, "near-rates.enfcap"); CaptureFile.SaveUnified(nearPath, near);
                Refuses(nearPath, "analog", "even a small differing recorded analog rate is not guessed equal");
                UnifiedCapture fourth = Mixed();
                fourth.Analog.Add(new AnalogChannel { Name = "CH3", Samples = AnalogV1().Samples, SampleRateHz = 1000 });
                fourth.Analog.Add(new AnalogChannel { Name = "CH4", Samples = AnalogV1().Samples, SampleRateHz = 500 });
                string fourthPath = Path.Combine(dir, "fourth-rate.enfcap"); CaptureFile.SaveUnified(fourthPath, fourth);
                Refuses(fourthPath, "analog", "the fourth displayed analog channel is checked too");
                UnifiedCapture wide = Mixed(); wide.Digital[0].LaneCount = 32;
                string widePath = Path.Combine(dir, "wide-digital.enfcap"); CaptureFile.SaveUnified(widePath, wide);
                Refuses(widePath, "lane", "a wider-than-16 first group is not silently narrowed");

                byte[] bad = File.ReadAllBytes(v2); bad[bad.Length - 1] ^= 1;
                string corrupt = Path.Combine(dir, "corrupt.enfcap"); File.WriteAllBytes(corrupt, bad);
                Refuses(corrupt, "checksum", "a damaged payload fails before conversion");
                RefusesModel(new UnifiedCapture(), "sample", "a capture without streams is refused");
                RefusesModel(null, "null", "a null capture is refused");
                UnifiedCapture invalid = Mixed(); invalid.Digital[0].SampleRateHz = double.NaN;
                RefusesModel(invalid, "rate", "invalid digital rate is not silently discarded");
                CaptureData recovered = AnalogV1(); recovered.Recovered = true;
                RefusesModel(UnifiedCapture.FromAnalog(recovered), "recovery", "recovered in-memory samples are not treated as verified");
                UnifiedCapture added = UnifiedCapture.FromAnalog(AnalogV1());
                added.SourceParams["gaps"] = new object[] { new object[] { 13, 5 } }; added.SourceParams["gaps_total_missing"] = 5;
                RefusesModel(added, "ledger changed", "a gap added after wrapping is not ignored");
                CaptureData oldGap = AnalogV1(); oldGap.Gaps = new[] { new CaptureGap(13, 5) }; oldGap.GapsTotalMissing = 5;
                UnifiedCapture removed = UnifiedCapture.FromAnalog(oldGap); removed.SourceParams.Clear();
                RefusesModel(removed, "ledger changed", "a gap removed after wrapping is not forgotten");
                UnifiedCapture owner = UnifiedCapture.FromAnalog(oldGap); owner.Analog[0].Samples = new double[32];
                RefusesModel(owner, "changed", "a replaced v1 sample owner cannot inherit its old ledger");
                UnifiedCapture malformed = UnifiedCapture.FromAnalog(AnalogV1()); malformed.SourceParams["gaps"] = "not a list";
                RefusesModel(malformed, "invalid", "malformed raw v1 metadata fails closed");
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
