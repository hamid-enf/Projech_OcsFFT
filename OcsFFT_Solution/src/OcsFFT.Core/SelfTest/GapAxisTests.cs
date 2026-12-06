// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / GapAxisTests.cs
// ---------------------------------------------------------------------------
// R647 FRONT C — B05: the LENGTH of a gap, the REAL axis that follows
// from it, and the OLD FILE that must not notice any of this.
//
// Writing a file is the only way to test an exporter honestly, so these
// cases write real files into a temporary directory and read the bytes
// back. Nothing here proves a physical capture: the words are
// synthetic and the gap lengths are the ones the test itself supplies.
// What it proves is that a measured length reaches the file, that an
// unmeasured one still says so, and that a record carrying neither
// produces the same bytes it produced before R647.
//
// Every number was computed first by tools/mirrors/mirror_r647_gap_axis.py.
// =====================================================================

using System;
using System.IO;
using System.Text;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class GapAxisTests
    {
        private const int Samples = 3000;
        private const double Fs = 1000000.0;      // 1 MS/s: one sample = one microsecond

        /// <summary>Three bursts of a thousand samples, toggling lane 0
        /// every hundred so the file has something to say — and one last
        /// edge on lane 1 at the final sample, because a VCD only stamps
        /// CHANGES and the end of the record has to be visible.</summary>
        private static LogicCapture ThreeBursts()
        {
            var words = new uint[Samples];
            for (int i = 0; i < Samples; i++) words[i] = ((i / 100) & 1) == 0 ? 0u : 1u;
            words[Samples - 1] |= 2u;
            var capture = new LogicCapture(words, Fs, 2);
            capture.SegmentStarts = new[] { 1000, 2000 };
            return capture;
        }

        private static byte[] WriteVcd(LogicCapture capture, string path)
        {
            VcdExport.Save(path, capture, null);
            return File.ReadAllBytes(path);
        }

        private static bool SameBytes(byte[] a, byte[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        /// <summary>The last timestamp a VCD body carries.</summary>
        private static long LastStamp(string text)
        {
            long last = -1;
            string[] lines = text.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length < 2 || line[0] != '#') continue;
                long value;
                if (long.TryParse(line.Substring(1), System.Globalization.NumberStyles.Integer,
                        System.Globalization.CultureInfo.InvariantCulture, out value))
                    last = value;
            }
            return last;
        }

        public static void Run()
        {
            SelfTestHost.Section("R647 gap length and the elapsed axis (B05)");

            // A decode-window slice is still part of the same acquisition.
            // The gaps before its first sample move into the elapsed origin;
            // the gaps inside it stay aligned with its local seam indices.
            var sliceWords = new uint[100];
            for (int i = 0; i < sliceWords.Length; i++) sliceWords[i] = (uint)i;
            var sourceWithGaps = new LogicCapture(sliceWords, Fs, 1)
            {
                SegmentStarts = new[] { 20, 60, 80 },
                SegmentGapSamples = new long[] { 1200, 777, 50 },
                StartSampleIndex = 4000,
                ElapsedStartSampleIndex = 10000
            };
            int[] sourceSeams = LogicFilter.BuildSeamIndexArray(
                sourceWithGaps.SampleCount, sourceWithGaps.SegmentLength,
                sourceWithGaps.SegmentOffset, sourceWithGaps.SegmentStarts);
            LogicCapture measuredSlice = LogicCaptureSlicer.Slice(sourceWithGaps,
                30, 90, sourceSeams, new uint[60]);
            SelfTestHost.Check(measuredSlice != null
                && measuredSlice.Words.Length == 60 && measuredSlice.Words[0] == 30
                && measuredSlice.Words[59] == 89
                && measuredSlice.SegmentLength == 0 && measuredSlice.SegmentOffset == 0
                && measuredSlice.SegmentStarts.Length == 2
                && measuredSlice.SegmentStarts[0] == 30 && measuredSlice.SegmentStarts[1] == 50
                && measuredSlice.SegmentGapSamples != null
                && measuredSlice.SegmentGapSamples.Length == 2
                && measuredSlice.SegmentGapSamples[0] == 777
                && measuredSlice.SegmentGapSamples[1] == 50
                && measuredSlice.StartSampleIndex == 4030
                && measuredSlice.ElapsedStartSampleIndex == 11230
                && measuredSlice.SampleIndexToTimeSeconds(5)
                    == sourceWithGaps.SampleIndexToTimeSeconds(35)
                && measuredSlice.SampleIndexToTimeSeconds(55)
                    == sourceWithGaps.SampleIndexToTimeSeconds(85),
                "R647 slice fixture: a measured gap before the window moves into its elapsed origin, while internal seams/gaps and both origins transfer; matching samples retain the same elapsed timestamps");

            var sourceWithUnknownPast = new LogicCapture(sliceWords, Fs, 1)
            {
                SegmentStarts = new[] { 20, 60 },
                SegmentGapSamples = new long[] { LogicGap.Unknown, 777 },
                StartSampleIndex = 4000
            };
            int[] unknownSourceSeams = LogicFilter.BuildSeamIndexArray(
                sourceWithUnknownPast.SampleCount, sourceWithUnknownPast.SegmentLength,
                sourceWithUnknownPast.SegmentOffset, sourceWithUnknownPast.SegmentStarts);
            LogicCapture retainedSlice = LogicCaptureSlicer.Slice(sourceWithUnknownPast,
                30, 70, unknownSourceSeams, new uint[40]);
            SelfTestHost.Check(retainedSlice != null
                && retainedSlice.SegmentStarts.Length == 1 && retainedSlice.SegmentStarts[0] == 30
                && retainedSlice.SegmentGapSamples != null
                && retainedSlice.SegmentGapSamples.Length == 1
                && retainedSlice.SegmentGapSamples[0] == 777
                && retainedSlice.ElapsedStartSampleIndex == LogicGap.Unknown
                && !LogicGap.AxisIsElapsed(retainedSlice.AxisStartSampleIndex,
                    retainedSlice.SegmentStarts, retainedSlice.SegmentGapSamples),
                "R647 slice fixture: an unknown gap before the window survives as an unknown elapsed origin instead of becoming a false exact timestamp");

            // =========================================================
            // 1. THE ARITHMETIC
            // =========================================================
            int[] seams = { 1000, 2000 };
            long[] known = { 1200, 777 };
            long[] partial = { 1200, LogicGap.Unknown };

            SelfTestHost.Check(LogicGap.ElapsedIndex(0, 2999, seams, known) == 2999 + 1977
                && LogicGap.ElapsedIndex(0, 999, seams, known) == 999
                && LogicGap.ElapsedIndex(0, 1000, seams, known) == 1000 + 1200,
                "R647/B05: the correction is a STEP at each measured hole — 1200 after the "
                + "first, 1977 after both — and no retained interval is re-timed");

            SelfTestHost.Check(!LogicGap.AxisIsElapsed(0, seams, partial)
                && LogicGap.AxisIndex(0, 2999, seams, partial) == 2999
                && LogicGap.AxisIsElapsed(0, seams, known),
                "R647/B05 (the honesty rule): one unmeasured hole sends the whole axis back "
                + "to retained time — half an elapsed axis is a lie with a timestamp on it");

            SelfTestHost.CheckThrows<NotSupportedException>(
                delegate { LogicGap.ElapsedIndex(long.MaxValue, 1, new int[0], new long[0]); },
                "T1: elapsed origin arithmetic refuses signed 64-bit overflow");

            SelfTestHost.Check(!LogicGap.Aligned(seams, new long[] { 1200 })
                && !LogicGap.Aligned(seams, new long[] { 1200, 777, 42 })
                && LogicGap.AxisIndex(0, 2999, seams, new long[] { 1200 }) == 2999,
                "R647/B05: a gap list that does not line up with the seams is refused "
                + "outright — a silent misalignment would re-time every sample after it");

            SelfTestHost.Check(LogicGap.TotalMissing(seams, known) == 1977
                && LogicGap.TotalMissing(seams, partial) == LogicGap.Unknown
                && LogicGap.MissingAt(seams, partial, 0) == 1200
                && LogicGap.MissingAt(seams, partial, 1) == LogicGap.Unknown,
                "R647/B05: a length that IS known is still reported when the axis cannot "
                + "use it — the reader deserves the number either way");

            // A retained ring index is not elapsed time once a measured
            // seam has slipped outside a tail or was evicted altogether.
            var leading = new LiveRecord(64, 16);
            leading.MarkNextAppendDiscontinuous(9);
            leading.Append(new uint[5], 5, true);
            SelfTestHost.Check(leading.ElapsedSliceStartSample(5) == 9,
                "T1: explicitly measured hole before the first word contributes to origin");
            leading.Reset();
            leading.MarkNextAppendDiscontinuous();
            leading.Append(new uint[5], 5, true);
            SelfTestHost.Check(leading.ElapsedSliceStartSample(5) == LogicGap.Unknown,
                "T1: explicitly unknown hole before the first word stays unknown");
            leading.Reset();
            leading.MarkNextAppendDiscontinuous(4);
            leading.MarkNextAppendDiscontinuous(5);
            leading.Append(new uint[5], 5, true);
            SelfTestHost.Check(leading.ElapsedSliceStartSample(5) == 9,
                "T1: two measured pre-first holes accumulate instead of replacing each other");
            leading.Reset();
            leading.MarkNextAppendDiscontinuous(4);
            leading.MarkNextAppendDiscontinuous();
            leading.Append(new uint[5], 5, true);
            SelfTestHost.Check(leading.ElapsedSliceStartSample(5) == LogicGap.Unknown,
                "T1: an unknown pre-first suffix poisons the earlier measured hole");
            var origin = new LiveRecord(64, 16);
            origin.Append(new uint[10], 10, false);
            origin.MarkNextAppendDiscontinuous(7);
            origin.Append(new uint[10], 10, true);
            SelfTestHost.Check(origin.SliceStartSample(5) == 15
                && origin.ElapsedSliceStartSample(5) == 22
                && origin.SegmentGapsFor(5).Length == 0,
                "T1: cropped tail includes the seven-sample gap before its first word");
            origin.Append(new uint[10], 10, false);
            SelfTestHost.Check(origin.ElapsedSliceStartSample(5) == 32,
                "T1: evicted measured seam still contributes to the elapsed origin");
            var unknownOrigin = new LiveRecord(64, 16);
            unknownOrigin.Append(new uint[10], 10, false);
            unknownOrigin.MarkNextAppendDiscontinuous();
            unknownOrigin.Append(new uint[10], 10, true);
            unknownOrigin.Append(new uint[10], 10, false); // evicts the unknown seam
            SelfTestHost.Check(unknownOrigin.ElapsedSliceStartSample(5) == LogicGap.Unknown
                && !LogicGap.AxisIsElapsed(LogicGap.Unknown, new int[0], new long[0])
                && !LogicGap.AxisIsElapsed(LogicGap.Unknown,
                    new[] { 1 }, new long[] { 2 }),
                "T1: unmeasured earlier hole cannot turn known by cropping its seam");

            // =========================================================
            // 2. THE FILES
            // =========================================================
            string dir = Path.Combine(Path.GetTempPath(), "enf-gap-axis-" + Guid.NewGuid().ToString("N"));
            if (Directory.Exists(dir) || File.Exists(dir)) throw new IOException("Test fixture directory already exists.");
            Directory.CreateDirectory(dir);
            try
            {
                LogicCapture plain = ThreeBursts();
                byte[] today = WriteVcd(plain, Path.Combine(dir, "today.vcd"));

                // ---- the old file: unknown lengths change nothing ----
                LogicCapture unknown = ThreeBursts();
                unknown.SegmentGapSamples = new long[] { LogicGap.Unknown, LogicGap.Unknown };
                byte[] unknownBytes = WriteVcd(unknown, Path.Combine(dir, "unknown.vcd"));

                LogicCapture misaligned = ThreeBursts();
                misaligned.SegmentGapSamples = new long[] { 1200 };     // one count, two seams
                byte[] misalignedBytes = WriteVcd(misaligned, Path.Combine(dir, "misaligned.vcd"));

                SelfTestHost.Check(SameBytes(today, unknownBytes) && SameBytes(today, misalignedBytes),
                    "R647/B05 (the old file): a record whose lengths are unknown — or whose "
                    + "gap list does not line up — exports BYTE-FOR-BYTE the file it "
                    + "exported before R647");

                string todayText = Encoding.UTF8.GetString(today);
                SelfTestHost.Check(todayText.Contains(
                        "missing duration unknown; X is a symbolic interval, not elapsed time")
                    && !todayText.Contains("missing_samples="),
                    "R647/B05 CONTROL: and it still says the one true thing it always said");

                // ---- the measured record: a real axis ----------------
                LogicCapture measured = ThreeBursts();
                measured.SegmentGapSamples = new long[] { 1200, 777 };
                string measuredPath = Path.Combine(dir, "measured.vcd");
                byte[] measuredBytes = WriteVcd(measured, measuredPath);
                string measuredText = Encoding.UTF8.GetString(measuredBytes);

                // 1 MS/s -> the exporter picks a 1 us tick, so a stamp IS
                // the acquisition sample index.
                // 1 MS/s with seams -> the exporter picks a 100 ns tick,
                // so a stamp is ten times the acquisition sample index.
                SelfTestHost.Check(LastStamp(measuredText) == 49760
                    && LastStamp(todayText) == 29990,
                    "R647/B05 (the real axis): the measured record ends at acquisition "
                    + "sample 4976 — 1977 samples later than the retained axis claims, "
                    + "because that is how many are missing");

                SelfTestHost.Check(measuredText.Contains("every missing duration is measured; X spans the real gap")
                    && measuredText.Contains("segment_start=1000 missing_samples=1200")
                    && measuredText.Contains("segment_start=2000 missing_samples=777")
                    && measuredText.Contains("total missing samples=1977"),
                    "R647/B05: and the file says which axis it is on, and publishes every "
                    + "length it was given");

                // the X placeholder now spans the real hole: 1200 missing
                // sample periods plus the one between the two retained
                // samples either side of it
                SelfTestHost.Check(measuredText.Contains("#9991\n") && measuredText.Contains("#22000\n")
                    && measuredText.Contains("#31991\n") && measuredText.Contains("#39770\n"),
                    "R647/B05: X opens one tick after the last retained sample and closes "
                    + "where the next one really is — 1201 and 778 sample periods wide, "
                    + "measured, not a symbol");

                // ---- partial knowledge keeps the old axis ------------
                LogicCapture half = ThreeBursts();
                half.SegmentGapSamples = new long[] { 1200, LogicGap.Unknown };
                string halfText = Encoding.UTF8.GetString(WriteVcd(half, Path.Combine(dir, "half.vcd")));
                SelfTestHost.Check(LastStamp(halfText) == 29990
                    && halfText.Contains("missing duration unknown")
                    && halfText.Contains("segment_start=1000 missing_samples=1200"),
                    "R647/B05: with one hole measured and one not, the axis stays retained "
                    + "and the known length is published as a fact instead of drawn as a time");

                // ---- a wrapped ring starts late ----------------------
                var wordsFlat = new uint[64];
                for (int i = 0; i < 64; i++) wordsFlat[i] = ((i / 8) & 1) == 0 ? 0u : 1u;
                wordsFlat[63] |= 2u;
                var wrapped = new LogicCapture(wordsFlat, Fs, 2);
                wrapped.StartSampleIndex = 48000;
                string wrappedText = Encoding.UTF8.GetString(
                    WriteVcd(wrapped, Path.Combine(dir, "wrapped.vcd")));
                SelfTestHost.Check(wrappedText.Contains("record_start_sample=48000")
                    && LastStamp(wrappedText) == 48063,
                    "R647/B05: a record frozen after the ring wrapped no longer claims to "
                    + "start at zero — the ring counted what it threw away, so the first "
                    + "retained sample sits at 48 ms");

                // ---- retained origin != elapsed origin ----------------
                var cropped = new LogicCapture(new uint[] { 0, 1, 0, 1, 0 }, Fs, 1)
                { StartSampleIndex = 15, ElapsedStartSampleIndex = 22 };
                string croppedVcd = Encoding.UTF8.GetString(WriteVcd(cropped,
                    Path.Combine(dir, "cropped-origin.vcd")));
                string croppedCsvPath = Path.Combine(dir, "cropped-origin.csv");
                LogicCsvExport.SaveSamples(croppedCsvPath, cropped, 1);
                SelfTestHost.Check(LastStamp(croppedVcd) == 26
                    && File.ReadAllText(croppedCsvPath).Contains("0,0.000022,")
                    && cropped.SampleIndexToTimeSeconds(0) == 22 / Fs,
                    "T1: CSV, VCD and capture agree on measured pre-tail elapsed origin");
                cropped.ElapsedStartSampleIndex = LogicGap.Unknown;
                string unknownVcd = Encoding.UTF8.GetString(WriteVcd(cropped,
                    Path.Combine(dir, "unknown-origin.vcd")));
                SelfTestHost.Check(LastStamp(unknownVcd) == 4
                    && cropped.SampleIndexToTimeSeconds(0) == 0,
                    "T1: unknown pre-tail duration forces retained axis even without visible seams");

                // ---- the CSV agrees with the VCD ---------------------
                string csvPath = Path.Combine(dir, "measured.csv");
                LogicCsvExport.SaveSamples(csvPath, measured, 1000, null);
                string csvText = File.ReadAllText(csvPath);
                SelfTestHost.Check(csvText.Contains("time_s is elapsed acquisition time")
                    && csvText.Contains("missing_samples=1200")
                    && csvText.Contains("2999,0.004976,"),
                    "R647/B05: the CSV time column rides the same axis — the last retained "
                    + "sample is at 4.976 ms in both files, because one rule decides it");

                string csvPlain = Path.Combine(dir, "today.csv");
                LogicCsvExport.SaveSamples(csvPlain, plain, 1000, null);
                string csvPlainText = File.ReadAllText(csvPlain);
                SelfTestHost.Check(csvPlainText.Contains("2999,0.002999,")
                    && csvPlainText.Contains("missing duration unknown")
                    && !csvPlainText.Contains("missing_samples="),
                    "R647/B05 CONTROL: and the unmeasured record keeps concatenated "
                    + "retained time, exactly as before");
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }

            // =========================================================
            // 3. THE SOURCE OF THE NUMBER
            // =========================================================
            var record = new LiveRecord(1 << 20);
            var block = new uint[500];
            for (int i = 0; i < block.Length; i++) block[i] = 1u;
            record.Append(block, block.Length, true);
            record.MarkNextAppendDiscontinuous(1200);
            record.Append(block, block.Length, true);
            record.MarkNextAppendDiscontinuous();          // this one nobody counted
            record.Append(block, block.Length, true);
            int[] starts;
            uint[] all = record.Snapshot(out starts);
            long[] gaps = record.SegmentGapsFor(all.Length);
            SelfTestHost.Check(starts.Length == 2 && gaps.Length == 2
                && gaps[0] == 1200 && gaps[1] == LogicGap.Unknown
                && record.SliceStartSample(all.Length) == 0,
                "R647/B05: LiveRecord can be TOLD a length at the only moment anyone knows "
                + "it, carries it in 64 bits beside the seam it belongs to, and still says "
                + "Unknown for the burst nobody counted");
        }
    }
}
