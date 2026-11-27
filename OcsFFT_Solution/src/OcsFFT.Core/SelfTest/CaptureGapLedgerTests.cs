// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / CaptureGapLedgerTests.cs
// =====================================================================
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core
{
    internal static class CaptureGapLedgerTests
    {
        private static CaptureData EmptyCapture()
        {
            return new CaptureData
            {
                SampleRateHz = 1000, Samples = new double[8],
                CreatedUtc = new DateTime(2026, 10, 28, 0, 0, 0, DateTimeKind.Utc),
                SourceType = "gap-self-test"
            };
        }

        // Modify only the header of a valid file. The payload and its hash
        // stay intact: a checksum pass must not hide malformed gap metadata.
        private static void WriteRawSourceParams(string path, object sourceParams)
        {
            WriteRawHeaderField(path, "source_params", sourceParams);
        }

        private static void WriteRawHeaderField(string path, string key, object value)
        {
            CaptureFile.Save(path, EmptyCapture());
            ReplaceHeaderField(path, key, value);
        }

        private static void ReplaceHeaderField(string path, string key, object value, string rawLiteral = null)
        {
            byte[] before = File.ReadAllBytes(path);
            int offset = CaptureFile.Magic.Length + 4;
            int length = BitConverter.ToInt32(before, CaptureFile.Magic.Length);
            var header = (Dictionary<string, object>)Json.Read(Encoding.UTF8.GetString(before, offset, length));
            const string marker = "__gap_test_raw_json_marker__";
            header[key] = rawLiteral == null ? value : (object)marker;
            string text = Json.Write(header);
            if (rawLiteral != null) text = text.Replace("\"" + marker + "\"", rawLiteral);
            byte[] json = new UTF8Encoding(false).GetBytes(text);
            using (var output = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                byte[] magic = Encoding.ASCII.GetBytes(CaptureFile.Magic);
                output.Write(magic, 0, magic.Length);
                byte[] size = BitConverter.GetBytes(json.Length);
                output.Write(size, 0, size.Length);
                output.Write(json, 0, json.Length);
                output.Write(before, offset + length, before.Length - offset - length);
            }
        }

        private static Dictionary<string, object> Fields(params object[] alternating)
        {
            var fields = new Dictionary<string, object>();
            for (int i = 0; i < alternating.Length; i += 2)
                fields[(string)alternating[i]] = alternating[i + 1];
            return fields;
        }

        private static object[] Entries(params object[] entries) { return entries; }
        private static object[] Pair(object index, object missing) { return new object[] { index, missing }; }

        private static bool HasBoundaries(CaptureData capture, params int[] expected)
        {
            try
            {
                int[] actual = WelchPsd.CheckedCaptureBoundaries(capture);
                if (actual.Length != expected.Length) return false;
                for (int i = 0; i < expected.Length; i++)
                    if (actual[i] != expected[i]) return false;
                return true;
            }
            catch (ArgumentException) { return false; }
        }

        private static void Reject(string path, string label, object sourceParams)
        {
            WriteRawSourceParams(path, sourceParams);
            bool load = SelfTestHost.Throws<InvalidDataException>(delegate { CaptureFile.Load(path); });
            bool header = SelfTestHost.Throws<InvalidDataException>(delegate { CaptureFile.ReadHeader(path); });
            bool unified = SelfTestHost.Throws<InvalidDataException>(delegate { CaptureFile.LoadUnified(path); });
            SelfTestHost.Check(load && header && unified, "Capture gap: " + label + " refused by all v1 entry points",
                "Load=" + load + " Header=" + header + " Unified=" + unified);
        }

        private static void RejectRawLiteral(string path, string label, string sourceJson)
        {
            CaptureFile.Save(path, EmptyCapture());
            ReplaceHeaderField(path, "source_params", null, sourceJson);
            bool load = SelfTestHost.Throws<InvalidDataException>(delegate { CaptureFile.Load(path); });
            bool header = SelfTestHost.Throws<InvalidDataException>(delegate { CaptureFile.ReadHeader(path); });
            bool unified = SelfTestHost.Throws<InvalidDataException>(delegate { CaptureFile.LoadUnified(path); });
            SelfTestHost.Check(load && header && unified, "Capture gap: " + label + " refused by all v1 entry points",
                "Load=" + load + " Header=" + header + " Unified=" + unified);
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        public static void Run()
        {
            SelfTestHost.Section("Analog capture gap metadata");
            string dir = Path.Combine(Path.GetTempPath(), "enf-gap-ledger-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(dir) || File.Exists(dir)) throw new IOException("Test fixture directory already exists.");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "capture.enfcap");
            try
            {
                WriteRawSourceParams(path, null);
                CaptureData legacy = CaptureFile.Load(path);
                CaptureFile.CaptureHeaderInfo legacyHeader = CaptureFile.ReadHeader(path);
                SelfTestHost.Check(legacy.Gaps.Length == 0 && legacy.GapsTotalMissing == 0 && !legacy.GapsTruncated
                    && legacyHeader.Gaps.Length == 0 && !legacyHeader.GapsTruncated,
                    "Capture gap: missing legacy source parameters remain readable, not proof of continuity");

                WriteRawSourceParams(path, Fields("gaps", null, "gaps_total_missing", 0, "gaps_truncated", false));
                CaptureData empty = CaptureFile.Load(path);
                SelfTestHost.Check(empty.Gaps.Length == 0 && empty.GapsTotalMissing == 0 && !empty.GapsTruncated,
                    "Capture gap: legacy null list with explicit zero and false remains readable");

                WriteRawHeaderField(path, "interrupted", true);
                SelfTestHost.Check(CaptureFile.Load(path).Interrupted && CaptureFile.ReadHeader(path).Interrupted,
                    "Capture header: a JSON boolean interrupted flag is retained by both readers");
                WriteRawHeaderField(path, "interrupted", "maybe");
                SelfTestHost.Check(SelfTestHost.Throws<InvalidDataException>(delegate { CaptureFile.Load(path); })
                    && SelfTestHost.Throws<InvalidDataException>(delegate { CaptureFile.ReadHeader(path); }),
                    "Capture header: an ambiguous interrupted flag is not silently cleared");
                CaptureFile.Save(path, EmptyCapture());
                ReplaceHeaderField(path, "interrupted", null, "0.0");
                SelfTestHost.Check(SelfTestHost.Throws<InvalidDataException>(delegate { CaptureFile.Load(path); })
                    && SelfTestHost.Throws<InvalidDataException>(delegate { CaptureFile.ReadHeader(path); }),
                    "Capture header: a floating interrupted flag is not rounded to false");

                object[] valid = Entries(Pair(0, 1), Pair(2, 3), Pair(2, 1), Pair(8, 2));
                WriteRawSourceParams(path, Fields("gaps", valid, "gaps_total_missing", 7L));
                CaptureData full = CaptureFile.Load(path);
                CaptureFile.CaptureHeaderInfo fullHeader = CaptureFile.ReadHeader(path);
                int[] boundaries = WelchPsd.CheckedCaptureBoundaries(full);
                SelfTestHost.Check(full.Gaps.Length == 4 && full.GapsTotalMissing == 7 && !full.GapsTruncated
                    && full.Gaps[0].Index == 0 && full.Gaps[1].Index == 2 && full.Gaps[2].Index == 2
                    && full.Gaps[3].Index == 8 && fullHeader.GapsTotalMissing == 7
                    && boundaries.Length == 1 && boundaries[0] == 2,
                    "Capture gap: edge and duplicate entries survive both readers; Welch splits only at the interior seam");

                WriteRawSourceParams(path, Fields("gaps", valid, "gaps_total_missing", 7L, "gaps_truncated", true));
                CaptureData flag = CaptureFile.Load(path);
                CaptureFile.CaptureHeaderInfo flagHeader = CaptureFile.ReadHeader(path);
                SelfTestHost.Check(flag.GapsTruncated && flagHeader.GapsTruncated
                    && SelfTestHost.Throws<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(flag); }),
                    "Capture gap: a JSON boolean true remains truncated even when the kept sum equals the total");

                WriteRawSourceParams(path, Fields("gaps", new object[0], "gaps_total_missing", 5L, "gaps_truncated", "true"));
                bool emptyTruncated = false;
                try
                {
                    CaptureData partial = CaptureFile.Load(path);
                    emptyTruncated = partial.Gaps.Length == 0 && partial.GapsTotalMissing == 5 && partial.GapsTruncated
                        && SelfTestHost.Throws<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(partial); });
                }
                catch (Exception) { }
                SelfTestHost.Check(emptyTruncated, "Capture gap: an explicitly empty truncated list preserves the unknown loss, not a seam");

                Reject(path, "positive total without a list", Fields("gaps_total_missing", 5L));
                Reject(path, "positive total with a null list", Fields("gaps", null, "gaps_total_missing", 5L));
                Reject(path, "truncated flag without a list", Fields("gaps_truncated", true));
                Reject(path, "null truncated flag", Fields("gaps_truncated", null));
                Reject(path, "ambiguous truncated flag", Fields("gaps", new object[0], "gaps_truncated", "maybe"));
                Reject(path, "non-object source parameters", new object[] { 1, 2 });
                Reject(path, "non-list ledger", Fields("gaps", new Dictionary<string, object>()));
                Reject(path, "fractional index", Fields("gaps", Entries((object)Pair(1.5, 1)), "gaps_total_missing", 1L));
                RejectRawLiteral(path, "floating 1.0 index", "{\"gaps\":[[1.0,1]],\"gaps_total_missing\":1}");
                RejectRawLiteral(path, "fraction rounded to integer", "{\"gaps\":[[1.0000000000000001,1]],\"gaps_total_missing\":1}");
                RejectRawLiteral(path, "floating total", "{\"gaps\":[[1,1]],\"gaps_total_missing\":1.0}");
                RejectRawLiteral(path, "floating false flag", "{\"gaps\":[],\"gaps_truncated\":0.0}");
                Reject(path, "fractional missing count", Fields("gaps", Entries((object)Pair(1, 1.5)), "gaps_total_missing", 1L));
                Reject(path, "zero missing count", Fields("gaps", Entries((object)Pair(1, 0)), "gaps_total_missing", 0L));
                Reject(path, "outside sample span", Fields("gaps", Entries((object)Pair(9, 1)), "gaps_total_missing", 1L));
                Reject(path, "descending indices", Fields("gaps", Entries(Pair(3, 1), Pair(2, 1)), "gaps_total_missing", 2L));
                Reject(path, "missing total for a nonempty ledger", Fields("gaps", Entries((object)Pair(1, 1))));
                Reject(path, "boolean total", Fields("gaps", new object[0], "gaps_total_missing", false));
                Reject(path, "fractional total", Fields("gaps", Entries((object)Pair(1, 1)), "gaps_total_missing", 1.5));
                Reject(path, "unparseable total", Fields("gaps", new object[0], "gaps_total_missing", "bad"));
                Reject(path, "truncated total below kept sum", Fields("gaps", Entries((object)Pair(1, 2)), "gaps_total_missing", 1, "gaps_truncated", "true"));
                Reject(path, "overflowing kept sum", Fields("gaps", Entries(Pair(1, long.MaxValue), Pair(1, long.MaxValue), Pair(2, 2)), "gaps_total_missing", 0L));

                CaptureData typed = EmptyCapture();
                typed.SourceParams = Fields("operator_note", "kept");
                typed.Gaps = new[] { new CaptureGap(2, 3), new CaptureGap(8, 1) };
                typed.GapsTotalMissing = 4;
                CaptureFile.Save(path, typed);
                CaptureData roundTrip = CaptureFile.Load(path);
                SelfTestHost.Check(roundTrip.Gaps.Length == 2 && roundTrip.GapsTotalMissing == 4
                    && roundTrip.Gaps[0].Index == 2 && roundTrip.Gaps[0].Missing == 3
                    && roundTrip.Gaps[1].Index == 8 && roundTrip.SourceParams.ContainsKey("operator_note")
                    && !typed.SourceParams.ContainsKey("gaps"),
                    "Capture gap: typed-only ledger round-trips without mutating caller source parameters");
                CaptureFile.Save(path, roundTrip);
                CaptureData secondRoundTrip = CaptureFile.Load(path);
                SelfTestHost.Check(secondRoundTrip.Gaps.Length == 2 && secondRoundTrip.Gaps[0].Index == 2
                    && secondRoundTrip.GapsTotalMissing == 4,
                    "Capture gap: a loaded matching raw and typed ledger can be saved again");
                ReplaceHeaderField(path, "source_params", new Dictionary<string, object>());
                CaptureData removedHeader = CaptureFile.Load(path);
                SelfTestHost.Check(removedHeader.Gaps.Length == 0 && removedHeader.GapsTotalMissing == 0,
                    "Capture limitation: removing a whole header ledger is undetectable by the payload-only checksum");
                CaptureData typedTruncated = EmptyCapture();
                typedTruncated.GapsTotalMissing = 5;
                typedTruncated.GapsTruncated = true;
                CaptureFile.Save(path, typedTruncated);
                CaptureData savedTruncated = CaptureFile.Load(path);
                SelfTestHost.Check(savedTruncated.Gaps.Length == 0 && savedTruncated.GapsTruncated
                    && savedTruncated.GapsTotalMissing == 5,
                    "Capture gap: a typed empty truncated ledger is saved without inventing a seam");
                CaptureData oddComparer = EmptyCapture();
                oddComparer.Gaps = new[] { new CaptureGap(2, 3) };
                oddComparer.GapsTotalMissing = 3;
                oddComparer.SourceParams = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase)
                {
                    { "GAPS", Entries((object)Pair(2, 3)) }, { "GAPS_TOTAL_MISSING", 3L }
                };
                CaptureFile.Save(path, oddComparer);
                CaptureData oddReloaded = CaptureFile.Load(path);
                SelfTestHost.Check(oddReloaded.Gaps.Length == 1 && oddReloaded.Gaps[0].Index == 2
                    && oddReloaded.GapsTotalMissing == 3 && oddComparer.SourceParams.Count == 2,
                    "Capture gap: case-insensitive input dictionaries cannot hide typed seams in case-sensitive JSON");
                CaptureData rawOdd = EmptyCapture();
                rawOdd.SourceParams = oddComparer.SourceParams;
                CaptureFile.Save(path, rawOdd);
                CaptureData rawOddReloaded = CaptureFile.Load(path);
                SelfTestHost.Check(rawOddReloaded.Gaps.Length == 1 && rawOddReloaded.Gaps[0].Index == 2
                    && rawOddReloaded.GapsTotalMissing == 3 && rawOdd.SourceParams.Count == 2,
                    "Capture gap: case-insensitive raw-only ledger is written under canonical JSON keys");
                CaptureData oddConflict = EmptyCapture();
                oddConflict.SourceParams = oddComparer.SourceParams;
                oddConflict.Gaps = new[] { new CaptureGap(3, 3) };
                oddConflict.GapsTotalMissing = 3;
                SelfTestHost.Check(SelfTestHost.Throws<ArgumentException>(delegate { CaptureFile.Save(path, oddConflict); }),
                    "Capture gap: a case-insensitive raw-vs-typed mismatch is refused");

                CaptureFile.Save(path, EmptyCapture());
                byte[] beforeConflict = File.ReadAllBytes(path);
                CaptureData conflict = EmptyCapture();
                conflict.Gaps = new[] { new CaptureGap(3, 3) };
                conflict.GapsTotalMissing = 3;
                conflict.SourceParams = Fields("gaps", Entries((object)Pair(2, 3)), "gaps_total_missing", 3L);
                bool conflictRejected = SelfTestHost.Throws<ArgumentException>(delegate { CaptureFile.Save(path, conflict); });
                SelfTestHost.Check(conflictRejected && SameBytes(beforeConflict, File.ReadAllBytes(path)) && !File.Exists(path + ".tmp"),
                    "Capture gap: mismatched typed and raw ledgers refuse before touching the destination");

                CaptureData invalidRaw = EmptyCapture();
                invalidRaw.SourceParams = Fields("gaps_total_missing", 7L);
                bool invalidRejected = SelfTestHost.Throws<InvalidDataException>(delegate { CaptureFile.Save(path, invalidRaw); });
                SelfTestHost.Check(invalidRejected && SameBytes(beforeConflict, File.ReadAllBytes(path)) && !File.Exists(path + ".tmp"),
                    "Capture gap: malformed raw save metadata refuses before touching the destination");

                CaptureData huge = EmptyCapture();
                huge.Gaps = new CaptureGap[55000];
                for (int i = 0; i < huge.Gaps.Length; i++) huge.Gaps[i] = new CaptureGap(2, 1);
                huge.GapsTotalMissing = huge.Gaps.Length;
                bool hugeRejected = SelfTestHost.Throws<ArgumentException>(delegate { CaptureFile.Save(path, huge); });
                SelfTestHost.Check(hugeRejected && SameBytes(beforeConflict, File.ReadAllBytes(path)) && !File.Exists(path + ".tmp"),
                    "Capture save: a header beyond the one-MiB read limit refuses before touching the destination");
                CaptureData edgeHeader = EmptyCapture();
                edgeHeader.SourceParams = Fields("padding", "");
                edgeHeader.Gaps = new[] { new CaptureGap(2, 3) };
                edgeHeader.GapsTotalMissing = 3;
                CaptureFile.Save(path, edgeHeader);
                int emptyLength = BitConverter.ToInt32(File.ReadAllBytes(path), CaptureFile.Magic.Length);
                edgeHeader.SourceParams["padding"] = new string('x', 1024 * 1024 - emptyLength);
                CaptureFile.Save(path, edgeHeader);
                bool edgeHeaderWorks = false;
                try
                {
                    byte[] bytes = File.ReadAllBytes(path);
                    CaptureData edgeLoad = CaptureFile.Load(path);
                    CaptureFile.CaptureHeaderInfo edgeInfo = CaptureFile.ReadHeader(path);
                    edgeHeaderWorks = BitConverter.ToInt32(bytes, CaptureFile.Magic.Length) == 1024 * 1024
                        && edgeLoad.Gaps.Length == 1 && edgeInfo.Gaps.Length == 1
                        && edgeInfo.Gaps[0].Index == 2 && edgeInfo.GapsTotalMissing == 3;
                }
                catch (Exception) { }
                SelfTestHost.Check(edgeHeaderWorks,
                    "Capture header: a valid exactly one-MiB header is parsed correctly by Load and ReadHeader");

                CaptureData interrupted = EmptyCapture();
                interrupted.Interrupted = true;
                CaptureFile.Save(path, interrupted);
                SelfTestHost.Check(CaptureFile.Load(path).Interrupted && CaptureFile.ReadHeader(path).Interrupted,
                    "Capture save: the interrupted prefix flag survives a v1 round-trip");
                byte[] beforeRecovered = File.ReadAllBytes(path);
                CaptureData recovered = EmptyCapture();
                recovered.Recovered = true;
                bool recoveredRejected = SelfTestHost.Throws<InvalidOperationException>(delegate { CaptureFile.Save(path, recovered); });
                SelfTestHost.Check(recoveredRejected && SameBytes(beforeRecovered, File.ReadAllBytes(path)) && !File.Exists(path + ".tmp"),
                    "Capture save: unverified recovered data cannot be silently rehashed as a clean original");

                // A v1-to-unified-to-v1 bridge must not launder either an
                // unverified placeholder or an interrupted prefix. The
                // multi-channel schema cannot persist these v1-only facts.
                CaptureData flagged = EmptyCapture();
                flagged.Interrupted = true;
                flagged.Recovered = true;
                flagged.Provenance = Enf.OcsFFT.Core.Signals.AcquisitionProvenance.Default;
                UnifiedCapture flaggedWrapper = UnifiedCapture.FromAnalog(flagged);
                CaptureData flaggedBack = flaggedWrapper.ToAnalog();
                bool backRejected = SelfTestHost.Throws<InvalidOperationException>(delegate { CaptureFile.Save(path, flaggedBack); });
                SelfTestHost.Check(flaggedWrapper.HasV1AnalogOrigin && flaggedWrapper.V1Interrupted && flaggedWrapper.V1Recovered
                    && object.ReferenceEquals(flaggedWrapper.V1Provenance, flagged.Provenance)
                    && flaggedBack.Interrupted && flaggedBack.Recovered
                    && object.ReferenceEquals(flaggedBack.Provenance, flagged.Provenance) && backRejected,
                    "Capture bridge: interrupted/recovered/provenance survive the original single-channel round-trip");
                string unifiedDestination = Path.Combine(dir, "bridge-existing.enfcap");
                byte[] sentinel = new byte[] { 1, 2, 3 };
                File.WriteAllBytes(unifiedDestination, sentinel);
                bool unifiedRejected = SelfTestHost.Throws<ValidationError>(delegate { CaptureFile.SaveUnified(unifiedDestination, flaggedWrapper); });
                SelfTestHost.Check(unifiedRejected && SameBytes(sentinel, File.ReadAllBytes(unifiedDestination))
                    && !File.Exists(unifiedDestination + ".tmp"),
                    "Capture bridge: v2/v3 save refuses unrepresentable v1 state before touching destination");
                flaggedWrapper.Analog[0].Samples = new double[8];
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { flaggedWrapper.ToAnalog(); }),
                    "Capture bridge: changed sample identity cannot inherit another record's v1 integrity state");

                CaptureData interruptedOnly = EmptyCapture();
                interruptedOnly.Interrupted = true;
                CaptureData interruptedBack = UnifiedCapture.FromAnalog(interruptedOnly).ToAnalog();
                string interruptedPath = Path.Combine(dir, "bridge-interrupted.enfcap");
                CaptureFile.Save(interruptedPath, interruptedBack);
                SelfTestHost.Check(interruptedBack.Interrupted && CaptureFile.Load(interruptedPath).Interrupted,
                    "Capture bridge: an interrupted verified prefix remains interrupted after v1 save");
                UnifiedCapture interruptedFromDisk = CaptureFile.LoadUnified(interruptedPath);
                SelfTestHost.Check(interruptedFromDisk.HasV1AnalogOrigin && interruptedFromDisk.V1Interrupted
                    && interruptedFromDisk.ToAnalog().Interrupted
                    && SelfTestHost.Throws<ValidationError>(delegate { CaptureFile.SaveUnified(unifiedDestination, interruptedFromDisk); }),
                    "Capture bridge: LoadUnified exposes interruption and refuses to discard it in v2/v3");
                interruptedFromDisk.Analog.Add(new AnalogChannel { Name = "CH2", Samples = new double[8], SampleRateHz = 1000 });
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { interruptedFromDisk.ToAnalog(); }),
                    "Capture bridge: multi-channel projection cannot guess the v1 integrity owner");

                CaptureData reportedLoss = EmptyCapture();
                reportedLoss.Gaps = new[] { new CaptureGap(2, 3) };
                reportedLoss.GapsTotalMissing = 3;
                UnifiedCapture lossWrapper = UnifiedCapture.FromAnalog(reportedLoss);
                bool gapSaveRejected = SelfTestHost.Throws<ValidationError>(delegate { CaptureFile.SaveUnified(unifiedDestination, lossWrapper); });
                SelfTestHost.Check(lossWrapper.V1HasReportedLoss && gapSaveRejected && SameBytes(sentinel, File.ReadAllBytes(unifiedDestination)),
                    "Capture bridge: v1 gap ownership cannot be silently serialized as ambiguous v2/v3 metadata");
                lossWrapper.Analog.Add(new AnalogChannel { Name = "CH2", Samples = new double[8], SampleRateHz = 1000 });
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { lossWrapper.ToAnalog(); }),
                    "Capture bridge: multi-channel projection cannot guess a reported v1 gap owner");

                CaptureData rawOnlyLoss = EmptyCapture();
                rawOnlyLoss.SourceParams = Fields("gaps", Entries((object)Pair(2, 3)), "gaps_total_missing", 3L);
                UnifiedCapture rawOnlyWrapper = UnifiedCapture.FromAnalog(rawOnlyLoss);
                SelfTestHost.Check(rawOnlyWrapper.V1HasReportedLoss
                    && SelfTestHost.Throws<ValidationError>(delegate { CaptureFile.SaveUnified(unifiedDestination, rawOnlyWrapper); }),
                    "Capture bridge: raw-only v1 gap metadata is also protected from ambiguous v2/v3 save");
                CaptureData emptyTruncatedLoss = EmptyCapture();
                emptyTruncatedLoss.GapsTotalMissing = 5;
                emptyTruncatedLoss.GapsTruncated = true;
                UnifiedCapture emptyTruncatedWrapper = UnifiedCapture.FromAnalog(emptyTruncatedLoss);
                SelfTestHost.Check(emptyTruncatedWrapper.V1HasReportedLoss
                    && SelfTestHost.Throws<ValidationError>(delegate { CaptureFile.SaveUnified(unifiedDestination, emptyTruncatedWrapper); }),
                    "Capture bridge: empty truncated v1 ledger cannot disappear into a v2/v3 save");
                UnifiedCapture cleanWrapper = UnifiedCapture.FromAnalog(EmptyCapture());
                cleanWrapper.SourceParams["gaps"] = Entries();
                cleanWrapper.SourceParams["gaps_total_missing"] = 0L;
                string cleanUnifiedPath = Path.Combine(dir, "bridge-clean-v2.enfcap");
                CaptureFile.SaveUnified(cleanUnifiedPath, cleanWrapper);
                SelfTestHost.Check(!cleanWrapper.V1HasReportedLoss && CaptureFile.LoadUnified(cleanUnifiedPath).Analog.Count == 1,
                    "Capture bridge: ordinary v1 wrapper without declared integrity state still saves as v2");

                UnifiedCapture laterLoss = UnifiedCapture.FromAnalog(EmptyCapture());
                laterLoss.SourceParams["gaps"] = Entries((object)Pair(2, 3));
                laterLoss.SourceParams["gaps_total_missing"] = 3L;
                bool laterLossSaveRejected = SelfTestHost.Throws<ValidationError>(delegate { CaptureFile.SaveUnified(unifiedDestination, laterLoss); });
                laterLoss.Analog.Add(new AnalogChannel { Name = "CH2", Samples = new double[8], SampleRateHz = 1000 });
                SelfTestHost.Check(laterLossSaveRejected && SameBytes(sentinel, File.ReadAllBytes(unifiedDestination))
                    && !File.Exists(unifiedDestination + ".tmp")
                    && SelfTestHost.Throws<ValidationError>(delegate { laterLoss.ToAnalog(); }),
                    "Capture bridge: newly declared raw v1 loss cannot bypass the ownership guard");
                UnifiedCapture laterMalformed = UnifiedCapture.FromAnalog(EmptyCapture());
                laterMalformed.SourceParams["gaps_total_missing"] = 5L;
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { CaptureFile.SaveUnified(unifiedDestination, laterMalformed); })
                    && SameBytes(sentinel, File.ReadAllBytes(unifiedDestination)) && !File.Exists(unifiedDestination + ".tmp"),
                    "Capture bridge: newly malformed raw v1 loss is refused before v2/v3 save");

                CaptureData provenanceOnly = EmptyCapture();
                provenanceOnly.Provenance = Enf.OcsFFT.Core.Signals.AcquisitionProvenance.Default;
                UnifiedCapture provenanceWrapper = UnifiedCapture.FromAnalog(provenanceOnly);
                SelfTestHost.Check(object.ReferenceEquals(provenanceWrapper.ToAnalog().Provenance, provenanceOnly.Provenance)
                    && SelfTestHost.Throws<ValidationError>(delegate { CaptureFile.SaveUnified(unifiedDestination, provenanceWrapper); }),
                    "Capture bridge: v1 acquisition provenance is not silently erased by unified serialization");

                // A v1 wrapper owns exactly one original analog grid. Its
                // known ledger must survive a round-trip, not become a clean
                // signal or be guessed onto a changed/multi-domain capture.
                object[] bridgeGaps = Entries(Pair(0, 1), Pair(2, 3), Pair(2, 1), Pair(8, 2));
                WriteRawSourceParams(path, Fields("gaps", bridgeGaps, "gaps_total_missing", 7L));
                CaptureData bridged = CaptureFile.LoadUnified(path).ToAnalog();
                SelfTestHost.Check(bridged.SourceParams.ContainsKey("gaps") && bridged.Gaps.Length == 4
                    && bridged.GapsTotalMissing == 7 && !bridged.GapsTruncated
                    && bridged.Gaps[0].Index == 0 && bridged.Gaps[1].Index == 2
                    && bridged.Gaps[1].Missing == 3 && bridged.Gaps[2].Index == 2
                    && bridged.Gaps[3].Index == 8 && HasBoundaries(bridged, 2),
                    "Capture bridge: v1 typed gaps preserve edge and duplicate entries; Welch splits the interior seam");
                CaptureFile.Save(path, bridged);
                CaptureData bridgeResaved = CaptureFile.Load(path);
                SelfTestHost.Check(bridgeResaved.Gaps.Length == 4 && bridgeResaved.GapsTotalMissing == 7
                    && bridgeResaved.Gaps[2].Index == 2 && bridgeResaved.Gaps[3].Index == 8,
                    "Capture bridge: v1 file round-trip retains every declared gap");

                CaptureData typedBridge = UnifiedCapture.FromAnalog(typed).ToAnalog();
                SelfTestHost.Check(typedBridge.SourceParams.ContainsKey("gaps") && typedBridge.Gaps.Length == 2
                    && typedBridge.GapsTotalMissing == 4 && !typedBridge.GapsTruncated
                    && typedBridge.Gaps[0].Index == 2 && typedBridge.Gaps[1].Index == 8
                    && HasBoundaries(typedBridge, 2) && !typed.SourceParams.ContainsKey("gaps"),
                    "Capture bridge: typed-only v1 gaps hydrate without mutating their original source dictionary");

                CaptureData emptyTruncatedBack = emptyTruncatedWrapper.ToAnalog();
                SelfTestHost.Check(emptyTruncatedBack.Gaps.Length == 0 && emptyTruncatedBack.GapsTotalMissing == 5
                    && emptyTruncatedBack.GapsTruncated
                    && SelfTestHost.Throws<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(emptyTruncatedBack); }),
                    "Capture bridge: empty truncated ledger retains unknown loss and remains barred from Welch");
                CaptureData partialLoss = EmptyCapture();
                partialLoss.Gaps = new[] { new CaptureGap(2, 3) };
                partialLoss.GapsTotalMissing = 9;
                partialLoss.GapsTruncated = true;
                CaptureData partialBack = UnifiedCapture.FromAnalog(partialLoss).ToAnalog();
                SelfTestHost.Check(partialBack.Gaps.Length == 1 && partialBack.Gaps[0].Index == 2
                    && partialBack.GapsTotalMissing == 9 && partialBack.GapsTruncated
                    && SelfTestHost.Throws<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(partialBack); }),
                    "Capture bridge: retained entries and a truncated total survive without claiming complete continuity");

                UnifiedCapture removedLoss = UnifiedCapture.FromAnalog(reportedLoss);
                removedLoss.SourceParams.Remove("gaps");
                removedLoss.SourceParams.Remove("gaps_total_missing");
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { removedLoss.ToAnalog(); })
                    && SelfTestHost.Throws<ValidationError>(delegate { CaptureFile.SaveUnified(unifiedDestination, removedLoss); })
                    && SameBytes(sentinel, File.ReadAllBytes(unifiedDestination)),
                    "Capture bridge: removing original loss cannot create a clean projection or unified file");
                UnifiedCapture removedDictionary = UnifiedCapture.FromAnalog(reportedLoss);
                removedDictionary.SourceParams = null;
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { removedDictionary.ToAnalog(); }),
                    "Capture bridge: replacing source metadata cannot erase the original reported loss");
                UnifiedCapture changedIndex = UnifiedCapture.FromAnalog(reportedLoss);
                changedIndex.SourceParams["gaps"] = Entries((object)Pair(3, 3));
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { changedIndex.ToAnalog(); }),
                    "Capture bridge: moving a seam with the same total is not a valid round-trip");
                UnifiedCapture changedTotal = UnifiedCapture.FromAnalog(reportedLoss);
                changedTotal.SourceParams["gaps"] = Entries((object)Pair(2, 4));
                changedTotal.SourceParams["gaps_total_missing"] = 4L;
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { changedTotal.ToAnalog(); }),
                    "Capture bridge: replacing a valid missing count cannot rewrite the original ledger");
                UnifiedCapture redistributed = UnifiedCapture.FromAnalog(typed);
                redistributed.SourceParams["gaps"] = Entries(Pair(2, 2), Pair(8, 2));
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { redistributed.ToAnalog(); }),
                    "Capture bridge: redistributing missing counts with identical indices and total is refused");
                UnifiedCapture changedTruncatedTotal = UnifiedCapture.FromAnalog(partialLoss);
                changedTruncatedTotal.SourceParams["gaps_total_missing"] = 10L;
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { changedTruncatedTotal.ToAnalog(); }),
                    "Capture bridge: a changed truncated total is refused even when kept entries match");
                UnifiedCapture removedTruncatedEntry = UnifiedCapture.FromAnalog(partialLoss);
                removedTruncatedEntry.SourceParams["gaps"] = Entries();
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { removedTruncatedEntry.ToAnalog(); }),
                    "Capture bridge: removing a retained entry from a truncated ledger is refused");
                UnifiedCapture changedTruncation = UnifiedCapture.FromAnalog(reportedLoss);
                changedTruncation.SourceParams["gaps_truncated"] = true;
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { changedTruncation.ToAnalog(); }),
                    "Capture bridge: a changed truncation flag is not the original ledger");
                UnifiedCapture malformedAfterWrap = UnifiedCapture.FromAnalog(reportedLoss);
                malformedAfterWrap.SourceParams["gaps_total_missing"] = 99L;
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { malformedAfterWrap.ToAnalog(); }),
                    "Capture bridge: malformed raw loss is refused before projection");
                UnifiedCapture addedAfterWrap = UnifiedCapture.FromAnalog(EmptyCapture());
                addedAfterWrap.SourceParams["gaps"] = Entries((object)Pair(2, 3));
                addedAfterWrap.SourceParams["gaps_total_missing"] = 3L;
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { addedAfterWrap.ToAnalog(); }),
                    "Capture bridge: a new raw loss is not silently attributed to an older wrapper snapshot");
                UnifiedCapture equivalentMetadata = UnifiedCapture.FromAnalog(reportedLoss);
                equivalentMetadata.SourceParams = Fields("gaps", Entries((object)Pair(2L, 3L)),
                    "gaps_total_missing", "3", "gaps_truncated", "false", "operator_note", "revised");
                CaptureData equivalentBack = equivalentMetadata.ToAnalog();
                SelfTestHost.Check(equivalentBack.Gaps.Length == 1 && equivalentBack.Gaps[0].Index == 2
                    && equivalentBack.GapsTotalMissing == 3 && HasBoundaries(equivalentBack, 2)
                    && (string)equivalentBack.SourceParams["operator_note"] == "revised",
                    "Capture bridge: semantically identical gap metadata permits unrelated metadata changes");

                CaptureData origTyped = EmptyCapture();
                origTyped.Gaps = new[] { new CaptureGap(2, 3) };
                origTyped.GapsTotalMissing = 3;
                UnifiedCapture isolated = UnifiedCapture.FromAnalog(origTyped);
                origTyped.Gaps[0] = new CaptureGap(6, 3);
                CaptureData firstProjection = isolated.ToAnalog();
                if (firstProjection.Gaps.Length != 0) firstProjection.Gaps[0] = new CaptureGap(5, 3);
                CaptureData secondProjection = isolated.ToAnalog();
                SelfTestHost.Check(secondProjection.Gaps.Length == 1 && secondProjection.Gaps[0].Index == 2
                    && HasBoundaries(secondProjection, 2)
                    && SelfTestHost.Throws<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(firstProjection); }),
                    "Capture bridge: original and returned typed arrays cannot mutate the saved ledger snapshot");
                UnifiedCapture sharedRaw = UnifiedCapture.FromAnalog(rawOnlyLoss);
                object[] nestedEntries = (object[])rawOnlyLoss.SourceParams["gaps"];
                ((object[])nestedEntries[0])[0] = 3;
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { sharedRaw.ToAnalog(); }),
                    "Capture bridge: an in-place nested raw-list mutation is detected");

                UnifiedCapture projectionSource = UnifiedCapture.FromAnalog(reportedLoss);
                CaptureData alreadyProjected = projectionSource.ToAnalog();
                alreadyProjected.SourceParams.Clear();
                SelfTestHost.Check(HasBoundaries(alreadyProjected, 2)
                    && SelfTestHost.Throws<ValidationError>(delegate { projectionSource.ToAnalog(); }),
                    "Capture bridge: clearing shared raw metadata cannot erase an already projected typed seam");
                CaptureData noGrid = EmptyCapture();
                noGrid.Samples = null;
                noGrid.SourceParams = Fields("gaps", Entries((object)Pair(2, 3)), "gaps_total_missing", 3L);
                UnifiedCapture noGridWrapper = UnifiedCapture.FromAnalog(noGrid);
                SelfTestHost.Check(SelfTestHost.Throws<ValidationError>(delegate { noGridWrapper.ToAnalog(); }),
                    "Capture bridge: a declared ledger without its sample grid cannot be projected");

                var v2Unowned = new UnifiedCapture();
                v2Unowned.SourceParams = Fields("gaps", Entries((object)Pair(2, 3)), "gaps_total_missing", 3L);
                v2Unowned.Analog.Add(new AnalogChannel { Name = "CH1", Samples = new double[8], SampleRateHz = 1000 });
                CaptureData unownedBack = v2Unowned.ToAnalog();
                SelfTestHost.Check(unownedBack.Gaps.Length == 0 && !v2Unowned.HasV1AnalogOrigin
                    && SelfTestHost.Throws<ArgumentException>(delegate { WelchPsd.CheckedCaptureBoundaries(unownedBack); }),
                    "Capture bridge: v2 raw gap metadata is not guessed onto its first analog channel");

                string checkpointPath = Path.Combine(dir, "checkpoint.enfcap");
                var recorder = new DeepRecorder(checkpointPath, 1000, "gap-self-test");
                recorder.Append(new double[] { 1, 2 });
                for (int i = 0; i < DeepRecorder.MaxGapEntries + 4; i++) recorder.NoteGap(1);
                recorder.FlushCheckpoint();
                CaptureData checkpoint = CaptureFile.Load(checkpointPath);
                recorder.Close();
                CaptureData closed = CaptureFile.Load(checkpointPath);
                SelfTestHost.Check(checkpoint.Interrupted && checkpoint.GapsTruncated && checkpoint.Gaps.Length == 256
                    && checkpoint.GapsTotalMissing == 260 && !closed.Interrupted && closed.GapsTruncated
                    && closed.GapsTotalMissing == 260,
                    "DeepRecorder: capped checkpoint and close preserve the exact reported total and truncation flag");

                string overflowPath = Path.Combine(dir, "overflow.enfcap");
                var overflow = new DeepRecorder(overflowPath, 1000, "gap-self-test");
                overflow.Append(new double[] { 1 });
                overflow.NoteGap(long.MaxValue - 1);
                bool overflowRejected = SelfTestHost.Throws<InvalidOperationException>(delegate { overflow.NoteGap(2); });
                bool appendRejected = SelfTestHost.Throws<InvalidOperationException>(delegate { overflow.Append(new double[] { 2 }); });
                overflow.Close();
                bool retainedPrefix = false;
                try
                {
                    CaptureData safe = CaptureFile.Load(overflowPath);
                    retainedPrefix = safe.Interrupted && safe.Samples.Length == 1 && safe.Gaps.Length == 1
                        && safe.GapsTotalMissing == long.MaxValue - 1;
                }
                catch (Exception) { }
                SelfTestHost.Check(overflowRejected && appendRejected && retainedPrefix,
                    "DeepRecorder: a missing-count overflow stops further append and finalizes only an interrupted prefix");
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
