// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / FileReplayIntegrityTests.cs
// Synthetic replay-boundary regression; no hardware or WPF is involved.
// =====================================================================
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class FileReplayIntegrityTests
    {
        private static readonly DateTime Created = new DateTime(2026, 10, 28, 0, 0, 0, DateTimeKind.Utc);
        private static readonly double[] Analog = { 0, 1, 2, 3, 4, 5, 6, 7 };
        private static readonly uint[] WordFixture = { 0, 1, 0x8000, 3, 4, 5, 6, 7 };

        private static CaptureData V1()
        {
            return new CaptureData { CreatedUtc = Created, SourceType = "replay-integrity-test",
                SampleRateHz = 1000, Samples = (double[])Analog.Clone() };
        }

        private static UnifiedCapture V2()
        {
            var capture = new UnifiedCapture { CreatedUtc = Created, SourceType = "replay-integrity-test" };
            capture.Analog.Add(new AnalogChannel { Name = "CH1", SampleRateHz = 1000,
                Samples = (double[])Analog.Clone() });
            capture.Digital.Add(Group("LA_A", null));
            return capture;
        }

        private static DigitalGroup Group(string name, int[] segments)
        {
            return new DigitalGroup { Name = name, SampleRateHz = 1000, LaneCount = 16,
                Words = (uint[])WordFixture.Clone(), SegmentStarts = segments };
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // An unsupported but otherwise valid file must be refused *before*
        // capabilities, frames or completion can imply a seamless replay.
        private static void Refuses(string path, string reason, string description)
        {
            byte[] original = File.ReadAllBytes(path);
            var backend = new FileBackend(path);
            int frames = 0, completions = 0, errors = 0;
            backend.DataAvailable += delegate { Interlocked.Increment(ref frames); };
            backend.Completed += delegate { Interlocked.Increment(ref completions); };
            backend.Error += delegate { Interlocked.Increment(ref errors); };
            string problem = null;
            // Rejection is a replay limitation, not corruption: the source
            // itself must remain independently readable by the capture API.
            try { CaptureFile.LoadUnified(path); }
            catch (Exception ex) { problem = "source capture itself was not readable: " + ex.Message; }
            try
            {
                backend.Open();
                problem = "Open returned instead of refusing";
            }
            catch (NotSupportedException ex)
            {
                if (ex.Message.IndexOf(reason, StringComparison.OrdinalIgnoreCase) < 0)
                    problem = "refusal did not name " + reason + ": " + ex.Message;
            }
            catch (Exception ex) { problem = "unexpected " + ex.GetType().Name + ": " + ex.Message; }
            bool untouched = SameBytes(original, File.ReadAllBytes(path));
            bool idle = backend.State == DeviceState.Disconnected && backend.Capabilities == null;
            bool silent = frames == 0 && completions == 0 && errors == 0;
            backend.Close();
            SelfTestHost.Check(problem == null && untouched && idle && silent,
                "CAP-R1: " + description, problem ?? ("unchanged=" + untouched + " disconnected=" + idle + " events=" + silent));
        }

        // Verify actual delivery of clean captures: payload, frame indices,
        // channel width, one completion and the analog tap's gap counter.
        private static string CleanReplayProblem(string path, string channel, bool analog)
        {
            byte[] original = File.ReadAllBytes(path);
            var backend = new FileBackend(path) { SamplesPerFrame = 3 };
            var done = new ManualResetEvent(false);
            var frames = new List<DeviceFrame>();
            int completions = 0, errors = 0;
            DeviceStreamSource tap = null;
            try
            {
                backend.Open();
                if (backend.State != DeviceState.Idle || backend.Capabilities == null) return "Open did not expose capabilities";
                if (analog) tap = new DeviceStreamSource(backend, channel, 1000, 64);
                backend.DataAvailable += delegate(object sender, DeviceDataEventArgs e) { lock (frames) frames.Add(e.Frame); };
                backend.Completed += delegate { Interlocked.Increment(ref completions); done.Set(); };
                backend.Error += delegate { Interlocked.Increment(ref errors); done.Set(); };
                backend.Configure(new AcquisitionRequest { SampleRateHz = 1000,
                    Channels = { new ChannelRequest { ChannelId = channel } } });
                backend.Start();
                if (!done.WaitOne(5000)) return "replay did not finish";
                backend.Stop();
                if (completions != 1 || errors != 0 || frames.Count != 3) return "unexpected completion/error/frame counts";
                int offset = 0;
                for (int i = 0; i < frames.Count; i++)
                {
                    DeviceFrame frame = frames[i];
                    int length = i < 2 ? 3 : 2;
                    if (frame.FirstSampleIndex != offset || frame.SampleRateHz != 1000
                        || frame.Channels.Count != 1 || frame.Channels[0].ChannelId != channel)
                        return "frame identity/rate/index differs";
                    DeviceChannelData item = frame.Channels[0];
                    if (analog)
                    {
                        if (item.Analog == null || item.Analog.Length != length) return "analog length differs";
                        for (int j = 0; j < length; j++) if (item.Analog[j] != Analog[offset + j]) return "analog data differs";
                    }
                    else
                    {
                        if (item.LaneCount != 16 || item.Digital == null || item.Digital.Length != length) return "digital width/length differs";
                        for (int j = 0; j < length; j++) if (item.Digital[j] != WordFixture[offset + j]) return "digital data differs";
                    }
                    offset += length;
                }
                if (tap != null)
                {
                    double[] read = tap.Generate(64);
                    if (read.Length != Analog.Length || tap.GapCount != 0 || tap.GapSamples != 0) return "clean analog tap differs";
                    for (int i = 0; i < read.Length; i++) if (read[i] != Analog[i]) return "analog tap samples differ";
                }
                return SameBytes(original, File.ReadAllBytes(path)) ? null : "source bytes changed";
            }
            catch (Exception ex) { return ex.GetType().Name + ": " + ex.Message; }
            finally
            {
                if (tap != null) tap.Dispose();
                backend.Close();
                done.Close();
            }
        }

        private static void Allows(string path, string channel, bool analog, string description)
        {
            string problem = CleanReplayProblem(path, channel, analog);
            SelfTestHost.Check(problem == null, "CAP-R1: " + description, problem);
        }

        // Build a legal v3 containing zero boundaries: version alone is not
        // proof of a seam. Only our new private fixture file is written.
        private static void MakeV3WithoutSegments(string v2path, string v3path)
        {
            byte[] source = File.ReadAllBytes(v2path);
            int headStart = CaptureFile.Magic.Length + 4;
            int headLength = BitConverter.ToInt32(source, CaptureFile.Magic.Length);
            var head = (Dictionary<string, object>)Json.Read(Encoding.UTF8.GetString(source, headStart, headLength));
            head["schema_version"] = CaptureFile.SegmentedUnifiedSchemaVersion;
            foreach (object entry in (IList)head["digital"])
                ((Dictionary<string, object>)entry)["segment_count"] = 0;
            byte[] encoded = new UTF8Encoding(false).GetBytes(Json.Write(head));
            using (var stream = new FileStream(v3path, FileMode.CreateNew, FileAccess.Write))
            {
                byte[] magic = Encoding.ASCII.GetBytes(CaptureFile.Magic);
                byte[] length = BitConverter.GetBytes(encoded.Length);
                stream.Write(magic, 0, magic.Length);
                stream.Write(length, 0, length.Length);
                stream.Write(encoded, 0, encoded.Length);
                stream.Write(source, headStart + headLength, source.Length - headStart - headLength);
            }
        }

        public static void Run()
        {
            SelfTestHost.Section("CAP-R1 File replay integrity");
            string root = Path.Combine(Path.GetTempPath(), "enf-replay-integrity-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(root) || File.Exists(root)) throw new IOException("Temporary fixture path already exists.");
            Directory.CreateDirectory(root);
            try
            {
                string cleanV1 = Path.Combine(root, "clean-v1.enfcap");
                CaptureFile.Save(cleanV1, V1());
                Allows(cleanV1, "CH1", true, "clean v1 still replays its exact samples");

                CaptureData emptyLedger = V1();
                emptyLedger.SourceParams = new Dictionary<string, object> { { "gaps", new object[0] }, { "gaps_total_missing", 0 } };
                string emptyV1 = Path.Combine(root, "empty-v1.enfcap");
                CaptureFile.Save(emptyV1, emptyLedger);
                Allows(emptyV1, "CH1", true, "valid empty v1 ledger does not block replay");

                foreach (int index in new[] { 0, 3, 8 })
                {
                    CaptureData gap = V1(); gap.Gaps = new[] { new CaptureGap(index, 5) }; gap.GapsTotalMissing = 5;
                    string path = Path.Combine(root, "gap-" + index + ".enfcap");
                    CaptureFile.Save(path, gap);
                    Refuses(path, "gap", "v1 reported gap at " + index + " is not silently sewn shut");
                }
                CaptureData duplicates = V1();
                duplicates.Gaps = new[] { new CaptureGap(3, 2), new CaptureGap(3, 3) }; duplicates.GapsTotalMissing = 5;
                string duplicatePath = Path.Combine(root, "duplicate-gaps.enfcap");
                CaptureFile.Save(duplicatePath, duplicates);
                Refuses(duplicatePath, "gap", "duplicate v1 seam entries are still known loss");

                CaptureData emptyTruncated = V1(); emptyTruncated.GapsTruncated = true; emptyTruncated.GapsTotalMissing = 5;
                string truncatedPath = Path.Combine(root, "truncated-empty.enfcap");
                CaptureFile.Save(truncatedPath, emptyTruncated);
                Refuses(truncatedPath, "gap", "an empty truncated ledger is not a clean recording");
                CaptureData partial = V1(); partial.Gaps = new[] { new CaptureGap(3, 2) };
                partial.GapsTruncated = true; partial.GapsTotalMissing = 7;
                string partialPath = Path.Combine(root, "truncated-partial.enfcap");
                CaptureFile.Save(partialPath, partial);
                Refuses(partialPath, "gap", "a partial truncated ledger is not replayed as continuous");

                CaptureData interrupted = V1(); interrupted.Interrupted = true;
                string interruptedPath = Path.Combine(root, "interrupted.enfcap");
                CaptureFile.Save(interruptedPath, interrupted);
                Refuses(interruptedPath, "interrupt", "v1 interruption is not discarded");
                string trailingPath = Path.Combine(root, "trailing.enfcap");
                CaptureFile.Save(trailingPath, V1());
                using (var stream = new FileStream(trailingPath, FileMode.Append, FileAccess.Write)) stream.WriteByte(0x55);
                Refuses(trailingPath, "interrupt", "v1 trailing checkpoint bytes do not lose interruption status");

                CaptureData raw = V1(); raw.Provenance = AcquisitionProvenance.AssumedRaw(1000, 1000);
                string rawPath = Path.Combine(root, "provenance-raw.enfcap"); CaptureFile.Save(rawPath, raw);
                Refuses(rawPath, "provenance", "even explicit RAW provenance is not silently erased");
                CaptureData mean = V1(); mean.Provenance = new AcquisitionProvenance(1, 2000, 1000,
                    WireFamily.Average, 2, AcquireMode.Sample, 12, 1, 0);
                string meanPath = Path.Combine(root, "provenance-mean.enfcap"); CaptureFile.Save(meanPath, mean);
                Refuses(meanPath, "provenance", "non-raw v1 samples are not relabelled as ordinary replay frames");

                string cleanV2 = Path.Combine(root, "clean-v2.enfcap");
                UnifiedCapture v2 = V2(); v2.SourceParams["Gaps"] = "operator note, not the reserved JSON key";
                CaptureFile.SaveUnified(cleanV2, v2);
                Allows(cleanV2, "CH1", true, "clean v2 analog plus unrelated metadata still replays");
                Allows(cleanV2, "LA_A", false, "clean v2 preserves the 16-lane digital words");
                string v3Empty = Path.Combine(root, "empty-v3.enfcap");
                MakeV3WithoutSegments(cleanV2, v3Empty);
                Allows(v3Empty, "LA_A", false, "v3 with zero boundaries is not rejected by schema number alone");

                foreach (string key in new[] { "gaps", "gaps_total_missing", "gaps_truncated" })
                {
                    UnifiedCapture ambiguous = V2();
                    ambiguous.SourceParams[key] = key == "gaps" ? (object)new object[0] : (object)0;
                    string path = Path.Combine(root, "unowned-" + key + ".enfcap");
                    CaptureFile.SaveUnified(path, ambiguous);
                    Refuses(path, "unowned", "v2 raw " + key + " is not guessed onto a channel");
                }
                UnifiedCapture rawV2 = V2(); rawV2.SourceParams["gaps"] = new object[0];
                string rawV2Path = Path.Combine(root, "raw-v2-for-v3.enfcap");
                string rawV3Path = Path.Combine(root, "raw-v3.enfcap");
                CaptureFile.SaveUnified(rawV2Path, rawV2);
                MakeV3WithoutSegments(rawV2Path, rawV3Path);
                Refuses(rawV3Path, "unowned", "v3 raw gap keys remain unowned even with zero segments");
                UnifiedCapture digitalOnly = V2(); digitalOnly.Analog.Clear();
                digitalOnly.SourceParams["gaps_total_missing"] = 0;
                string digitalOnlyPath = Path.Combine(root, "digital-unowned.enfcap");
                CaptureFile.SaveUnified(digitalOnlyPath, digitalOnly);
                Refuses(digitalOnlyPath, "unowned", "unowned raw gap keys are not ignored in a digital-only file");

                foreach (int index in new[] { 1, 3, 7 })
                {
                    UnifiedCapture segmented = V2(); segmented.Digital[0].SegmentStarts = new[] { index };
                    string path = Path.Combine(root, "segment-" + index + ".enfcap");
                    CaptureFile.SaveUnified(path, segmented);
                    Refuses(path, "segment", "v3 digital seam at " + index + " is not silently sewn shut");
                }
                UnifiedCapture mixed = V2(); mixed.Digital.Add(Group("LA_B", new[] { 3 }));
                string mixedPath = Path.Combine(root, "second-group-gap.enfcap");
                CaptureFile.SaveUnified(mixedPath, mixed);
                Refuses(mixedPath, "segment", "a seam in any digital group blocks the whole ambiguous replay");

                string corrupt = Path.Combine(root, "corrupt.enfcap");
                byte[] bad = File.ReadAllBytes(cleanV2); bad[bad.Length - 1] ^= 1;
                File.WriteAllBytes(corrupt, bad);
                bool refusedCorrupt = SelfTestHost.Throws<InvalidDataException>(delegate { new FileBackend(corrupt).Open(); });
                SelfTestHost.Check(refusedCorrupt, "CAP-R1: damaged payload still fails the checksum before replay preflight");
            }
            finally
            {
                try { Directory.Delete(root, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }
    }
}
