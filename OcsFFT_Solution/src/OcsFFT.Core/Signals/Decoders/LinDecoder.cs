// =====================================================================
// ENF OcsFFT - Core / Signals / Decoders / LinDecoder.cs
// ---------------------------------------------------------------------------
// R155c (Epoch 4.7): the LIN decoder - the wave-1 remainder. LIN frames
// over the SHARED UART byte engine, plus the one thing a byte engine
// cannot see: the BREAK, a TIMING fact (a low run >= 11 bit times - the
// LIN 2.2A spec's slave detection threshold; the master sends >= 13).
//
// Frame model (spec 2.2A):
//   BREAK (>= 11 Tbit dominant) | SYNC 0x55 | PID (6-bit id + P0/P1) |
//   DATA 0..8 bytes | CHECKSUM
//   * PID parity: P0 = ID0^ID1^ID2^ID4 (bit 6), P1 = ~(ID1^ID3^ID4^ID5)
//     (bit 7). The standard table anchors: id 0/1/2 -> 0x80/0xC1/0x42.
//   * CHECKSUM = the inverted 8-bit sum WITH THE CARRY ADDED BACK
//     (end-around carry - a naive mod-256 sum is NOT the spec):
//     classic (LIN 1.x) covers the data only; enhanced (LIN 2.x) folds
//     in the PID. Pinned: {FF FF 00x6} classic -> 0x00 (mod-256 says
//     0x01).
//
// Honesty rules:
//   * frames start at a BREAK - bytes without one belong to no frame
//     (zero rows, the honest empty);
//   * the response length is NOT on the wire (the master's schedule
//     knows it) - the 'length' option carries it, and EXTRA trailing
//     bytes are reported as an error row pointing at the option, never
//     silently dropped;
//   * incomplete frames, a wrong sync byte, PID parity errors and
//     checksum mismatches are error rows with the numbers - and every
//     error row carries Kind "error" (the R155b contract).
//
// All row texts/kinds/spans are the Python mirror's output
// (mirror_r155c.py, computed BEFORE this file).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>The LIN checksums + the protected-ID vocabulary.</summary>
    public static class Lin
    {
        /// <summary>6-bit id + P0 (bit 6) + P1 (bit 7).</summary>
        public static int ProtectedId(int frameId)
        {
            int id = frameId & 0x3F;
            int p0 = (id ^ (id >> 1) ^ (id >> 2) ^ (id >> 4)) & 1;
            int p1 = (~((id >> 1) ^ (id >> 3) ^ (id >> 4) ^ (id >> 5))) & 1;
            return id | (p0 << 6) | (p1 << 7);
        }

        /// <summary>The inverted 8-bit sum with end-around carry.
        /// Enhanced covers PID + data; classic covers the data only.</summary>
        public static int Checksum(bool enhanced, int pid, IList<int> data)
        {
            int sum = enhanced ? pid : 0;
            for (int i = 0; i < data.Count; i++)
            {
                sum += data[i] & 0xFF;
                while (sum > 0xFF)
                {
                    sum = (sum & 0xFF) + (sum >> 8);
                }
            }
            return 0xFF - sum;
        }
    }

    /// <summary> LIN: break-framed responses over the shared UART byte
    /// engine, PID parity + classic/enhanced checksum verified.</summary>
    public sealed class LinDecoder : IDecoder
    {
        /// <summary>Pin role of the LIN line (required).</summary>
        public const string RxPin = "rx";
        /// <summary>Option: baud rate. R656: the default is now "auto",
        /// because the LIN header carries the rate and always did — the
        /// 0x55 sync field exists for no other reason. A number still
        /// works and is still honoured as a fallback when the field
        /// cannot be read, and when the two disagree the row says so.</summary>
        public const string BaudOption = "baud";

        /// <summary>R656: what "baud" means when nobody typed anything.</summary>
        public const string BaudAuto = "auto";

        /// <summary>The rate used when the sync field cannot be measured
        /// and the operator gave no number either. It is a last resort,
        /// and whenever it is used the row SAYS it was used.</summary>
        public const long BaudFallback = 9600L;
        /// <summary>Option: expected data bytes 0..8 (default "2"). LIN does
        /// not encode the length on the wire - the master's schedule knows
        /// it; extra trailing bytes are reported, never dropped.</summary>
        public const string LengthOption = "length";
        /// <summary>Option: checksum classic/enhanced (default "classic").</summary>
        public const string ChecksumOption = "checksum";

        public string Name { get { return "LIN"; } }
        public string Description
        {
            get { return "LIN frames: break (>= 11 bit times) + sync 0x55 + protected id + data + classic/enhanced checksum, over the shared UART byte engine."; }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(RxPin, true) }; }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();
            // R713 (v2 audit B/M-1): count only what this window owns.
            result.RestrictCountsTo(config.CountedOwnedStart, config.CountedOwnedEnd);

            int? rx = config.LaneOf(RxPin);
            if (rx == null)
            {
                result.Error = "LIN needs the '" + RxPin + "' pin mapped to a lane.";
                return result;
            }
            if (rx.Value < 0 || rx.Value >= capture.LaneCount)
            {
                result.Error = RxPin + " lane " + rx.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }

            string baudText = config.Option(BaudOption, BaudAuto).Trim();
            bool baudAuto = baudText.Length == 0
                || string.Equals(baudText, BaudAuto, StringComparison.OrdinalIgnoreCase);
            long baud = BaudFallback;
            if (!baudAuto
                && (!long.TryParse(baudText, NumberStyles.Integer, CultureInfo.InvariantCulture, out baud)
                    || baud <= 0))
            {
                result.Error = "LIN option '" + BaudOption
                    + "' must be a positive whole number or '" + BaudAuto + "', got '"
                    + baudText + "'.";
                return result;
            }
            string lengthText = config.Option(LengthOption, "2").Trim();
            // R87 (S17b4-02, his V2 report: «UI برای LIN گزینهٔ length و
            // checksum ندارد»): AUTO — the length the frame itself
            // carries (his own law: auto = frameBytes.Count - 3, the
            // whole window is the frame). The per-frame clamp below owns
            // the value; the stored number stays the inert fallback.
            bool lengthAuto = lengthText.ToLowerInvariant() == "auto";
            // R98b (the compile shadow): the initializer IS the AUTO
            // fallback — the old bare declaration left `length` unassigned
            // on the AUTO path (the out-assign rides a SHORT-CIRCUITED
            // condition the definite-assignment analysis cannot merge;
            // CS0165). Under AUTO the per-frame law below overrides it
            // anyway; under a number TryParse overwrites it.
            int length = 2;
            if (!lengthAuto
                && (!int.TryParse(lengthText, NumberStyles.Integer, CultureInfo.InvariantCulture, out length)
                    || length < 0 || length > 8))
            {
                result.Error = "LIN option '" + LengthOption + "' must be 0..8 or auto, got '"
                    + lengthText + "'.";
                return result;
            }
            string checksumMode = config.Option(ChecksumOption, "classic").Trim();
            if (checksumMode != "classic" && checksumMode != "enhanced")
            {
                result.Error = "LIN option '" + ChecksumOption + "' must be classic/enhanced, got '"
                    + checksumMode + "'.";
                return result;
            }
            double fs = capture.SampleRateHz;
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);

            // ---- R656 (B26): the header carries the rate -----------------
            // The old order was baud -> break gate -> bytes -> check the
            // sync byte, which made the operator's guess decide whether the
            // protocol's own clock could be seen at all. The order is now
            // the one the protocol describes: find the dominant runs, read
            // the rate off the sync field that follows one, and only then
            // decide which of those runs were really breaks.
            // R677: ONLY A RUN THAT COULD BE A BREAK MAY BE MEASURED FROM.
            //
            // This used to hand every dominant run to the sync measurement,
            // which is how a corrupt sync byte produced total silence. With
            // sync 0x54 the real break IS rejected -- correctly, its five
            // falls are 60% off even spacing -- and the loop then walked on
            // into the DATA BYTES and accepted a reading taken at sample
            // 440, four bytes into the payload: 12.5 samples per bit where
            // the wire carried 10. FindBreaks is handed that rate, raises
            // its 11-bit-time threshold to 136.8 samples, and no longer
            // recognises the 130-sample break it had just measured from.
            // Zero breaks, zero rows, no error -- the decoder talked itself
            // out of a frame that was plainly there.
            //
            // THE DECODER MUST NOT USE A RATE MEASURED OFF THE PAYLOAD TO
            // DECIDE WHAT COUNTS AS A BREAK. A sync field follows a break
            // and nothing else, so only a run long enough to BE a break is
            // a legal place to measure from, and "long enough" has to be
            // judged at the rate we already have -- the configured one, or
            // the default under auto.
            //
            // The floor is 10 bit times, not 11. A break is at least 11 and
            // the longest dominant run the payload can produce is 9 (a
            // start bit followed by eight zero bits; the stop bit is
            // recessive), so 10 separates them with the widest margin
            // available and tolerates a configured rate up to ~10% off.
            double assumedSamplesPerBit = fs / baud;
            // R656: a mis-typed rate (operator says 9600, bus runs at
            // 19200) must not silence the whole decode. The candidate scan
            // therefore floors at the FASTEST standard rate, exactly as the
            // baud-auto scan does: a real break at any standard rate is a
            // dominant run longer than 10 bit times at 20000 baud. Wrong
            // candidates are validated and rejected by the sync-field
            // measurement itself, so this can only surface MORE work, never
            // a wrong rate.
            List<long> dominant = FindDominantRuns(capture, rx.Value, seams,
                10.0 * (baudAuto ? fs / 20000.0
                    : Math.Min(assumedSamplesPerBit, fs / 20000.0)));
            LinSyncBaud.Measurement measured = null;
            string baudNote = string.Empty;
            foreach (long runEnd in dominant)
            {
                int segStart, segEnd;
                // F-03: a run can END exactly at the capture end (or past it).
                // SegmentBoundsAt throws ArgumentOutOfRangeException there,
                // which took down the whole decode instead of skipping one
                // mis-anchored measurement. A run that ends at EOF cannot
                // carry a measurable sync field, so it is dropped.
                if (runEnd <= 0 || runEnd >= capture.SampleCount) break;
                LogicFilter.SegmentBoundsAt(capture.SampleCount, (int)runEnd, seams,
                    out segStart, out segEnd);
                // F-18: a run that STRADDLES the segment boundary carries
                // edges from two disjoint capture windows; measuring the sync
                // field across them mixes two buses. The measurement is only
                // meaningful inside one segment.
                if (runEnd >= segEnd) continue;
                LinSyncBaud.Measurement m = LinSyncBaud.Measure(capture, rx.Value,
                    runEnd, segEnd);
                if (!m.Ok) continue;
                // R677: A MEASUREMENT THAT CANNOT BE DECODED IS NOT A
                // MEASUREMENT, IT IS A MISREAD.
                //
                // "The wire wins" is the right policy for a sync field that
                // says something usable. It is the wrong policy when the
                // field says something physically undecodable at this
                // capture rate: the decoder would adopt the misread, fail
                // its own two-samples-per-bit gate, and return an Error --
                // having thrown away a configured rate that WOULD have
                // worked. On noise that is a guaranteed false failure, and
                // on a real bus with a glitched break it is worse, because
                // the operator typed a correct rate and got nothing back.
                //
                // Sub-two-samples-per-bit is not a borderline reading. It
                // is below the Nyquist floor for the bit cell, so no sync
                // field at a real LIN rate can produce it at a capture rate
                // able to hold that rate. Rejecting the measurement and
                // keeping the configured rate loses nothing real.
                if (m.SamplesPerBit < 2.0)
                {
                    // R713 (v2 audit B/M-1): the misread is anchored at the
                    // break run that produced it. Two windows sharing the
                    // guard both measure this sync field; one owns it.
                    if (!result.CountsSample(runEnd)) continue;
                    // R677: the NUMBER stays out of the text on purpose.
                    // Under R603 window merging every window renders its
                    // own figure and nothing folds them, so a counted
                    // warning would read "1.94 samples per bit" beside
                    // "1.91 samples per bit" for one capture and invite
                    // the reader to believe the bus changed. What matters
                    // here is the FACT -- a sync measurement below the
                    // bit-cell floor was refused -- and that fact is the
                    // same in every window. AddCountedWarning folds the
                    // OCCURRENCES, which is the quantity that survives a
                    // merge.
                    result.AddCountedWarning("LIN: ", 1,
                        " sync measurement(s) read below two samples per bit at this "
                        + "capture rate -- under the floor needed to resolve a bit "
                        + "cell, so they are treated as misreads rather than "
                        + "adopted. The configured rate is used instead.");
                    continue;
                }
                measured = m; break;
            }

            double samplesPerBit;
            if (measured != null)
            {
                samplesPerBit = measured.SamplesPerBit;
                if (baudAuto)
                {
                    baud = (long)Math.Round(measured.BaudHz);
                    baudNote = " · " + baud.ToString(CultureInfo.InvariantCulture)
                        + " baud measured from the sync field"
                        + (measured.Snapped
                            ? " (" + measured.RawBaudHz.ToString("0.#", CultureInfo.InvariantCulture)
                              + " off the edges, ±"
                              + (measured.Uncertainty * 100.0).ToString("0.##", CultureInfo.InvariantCulture)
                              + "%, the only standard rate in range)"
                            : "");
                }
                else
                {
                    // The operator typed a number AND the wire answered.
                    // The wire wins, and the disagreement is reported rather
                    // than resolved in silence.
                    string clash = LinSyncBaud.CompareSentence(measured.BaudHz, baud);
                    if (clash.Length > 0)
                    {
                        result.Warnings.Add("LIN" + clash + ".");
                        baudNote = clash;
                        baud = (long)Math.Round(measured.BaudHz);
                    }
                }
            }
            else
            {
                // No readable sync field. Say which rate is being used and
                // WHY, instead of producing nothing or blaming the bus.
                samplesPerBit = fs / baud;
                baudNote = baudAuto
                    ? " · no readable sync field, so "
                      + baud.ToString(CultureInfo.InvariantCulture)
                      + " baud is assumed, not measured"
                    : " · no readable sync field, so the configured "
                      + baud.ToString(CultureInfo.InvariantCulture)
                      + " baud is assumed, not measured";
                result.Warnings.Add("LIN: the sync field could not be measured"
                    + (dominant.Count == 0
                        ? " (no dominant run long enough to be a break was found)"
                        : "") + "; the rate below is assumed.");
            }

            if (samplesPerBit < 2.0)
            {
                result.Error = "LIN baud " + baud
                    + " needs at least 2 samples per bit at the capture rate (got "
                    + samplesPerBit.ToString("F2", CultureInfo.InvariantCulture) + ").";
                return result;
            }

            if (baudNote.Length > 0) result.Warnings.Add("LIN rate: " + baudNote.Trim());
            List<long> breaks = FindBreaks(capture, rx.Value, samplesPerBit, seams);
            // A LIN BREAK supplies its own resynchronization anchor; the
            // frame loop below accepts only bytes after that observed break
            // and before the next break or seam in the same segment.
            // R713 (v2 audit B/M-2): LIN's byte supply has the same silent
            // refusal at a segment end, and a dropped frame here can cost a
            // whole message its checksum.
            UartFrameDrops drops;
            List<UartByte> items = UartBytes.ExtractForBreakDelimitedProtocol(
                capture, rx.Value, (long)Math.Round(fs / samplesPerBit), 8, 1, "none",
                result, out drops);
            UartBytes.AddFrameDropWarning(result, rx.Value, drops);
            UartBytes.AddDiscontinuityWarning(capture, result);
            bool enhanced = checksumMode == "enhanced";

            int byteCursor = 0; // byte supply is chronological; never rescan old frames
            for (int b = 0; b < breaks.Count; b++)
            {
                int segmentStart, segmentEnd;
                if (breaks[b] < 0 || breaks[b] >= capture.SampleCount) break;
                LogicFilter.SegmentBoundsAt(capture.SampleCount, (int)breaks[b], seams,
                    out segmentStart, out segmentEnd);
                long nextBreak = b + 1 < breaks.Count ? breaks[b + 1] : long.MaxValue;
                long bound = Math.Min(nextBreak, segmentEnd);
                bool interrupted = segmentEnd < capture.SampleCount && nextBreak >= segmentEnd;
                var frameBytes = new List<UartByte>();
                int badStopCount = 0;
                while (byteCursor < items.Count && items[byteCursor].StartSample <= breaks[b])
                    byteCursor++;
                while (byteCursor < items.Count && items[byteCursor].StartSample < bound)
                {
                    UartByte item = items[byteCursor++];
                    if (item.StopHigh) frameBytes.Add(item);
                    else if (result.CountsSample(item.StartSample)) badStopCount++;
                }
                if (badStopCount > 0)
                    result.AddCountedWarning("LIN: ", badStopCount,
                        " byte(s) with low stop bits excluded; frame length/checksum may be incomplete.");
                if (lengthAuto && interrupted)
                {
                    // AUTO derives length from the entire break-to-break
                    // window. A seam is not an observed end of that window.
                    double start = breaks[b] / fs;
                    double end = frameBytes.Count > 0
                        ? frameBytes[frameBytes.Count - 1].EndSample / fs : start;
                    result.Rows.Add(new DecoderRow(start, end, "error",
                        "LIN frame may be incomplete at capture discontinuity (auto length)"));
                    result.Annotations.Add(new DecoderAnnotation(start, end, rx.Value, "ERR"));
                    continue;
                }
                // R87 (S17b4-02): the per-frame length — under AUTO the
                // frame itself says how long it is (his law: the whole
                // window), clamped to 0..8: a window past 8 takes 8 and
                // the honest extra-bytes error follows; under 3 bytes the
                // incomplete error stands.
                int frameLength = length;
                if (lengthAuto)
                {
                    frameLength = frameBytes.Count - 3;
                    if (frameLength > 8) frameLength = 8;
                    if (frameLength < 0) frameLength = 0;
                }
                int need = 3 + frameLength;
                double startSeconds = breaks[b] / fs;
                if (frameBytes.Count < need)
                {
                    double endShort = frameBytes.Count > 0
                        ? frameBytes[frameBytes.Count - 1].EndSample / fs : startSeconds;
                    result.Rows.Add(new DecoderRow(startSeconds, endShort, "error",
                        "LIN frame incomplete (" + frameBytes.Count + " of " + need
                        + " bytes after the break)"));
                    result.Annotations.Add(new DecoderAnnotation(startSeconds, endShort,
                        rx.Value, "ERR"));
                    continue;
                }
                int used = need;
                UartBytes.AddBitAnnotationsAtSamplesPerBit(capture, rx.Value,
                    samplesPerBit, 8, 1, "none", frameBytes.GetRange(0, used), result);
                int extra = frameBytes.Count - need;
                int sync = frameBytes[0].Value;
                int pid = frameBytes[1].Value;
                var data = new List<int>(frameLength);
                for (int k = 0; k < frameLength; k++) data.Add(frameBytes[2 + k].Value);
                int checksum = frameBytes[2 + frameLength].Value;
                double endSeconds = frameBytes[used - 1].EndSample / fs;
                if (sync != 0x55)
                {
                    result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "error",
                        "LIN sync byte is 0x" + sync.ToString("X2", CultureInfo.InvariantCulture)
                        + " (expected 0x55)"));
                    result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds,
                        rx.Value, "ERR"));
                    continue;
                }
                int wantPid = Lin.ProtectedId(pid & 0x3F);
                if (pid != wantPid)
                {
                    result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "error",
                        "LIN PID parity error (received 0x"
                        + pid.ToString("X2", CultureInfo.InvariantCulture) + ", want 0x"
                        + wantPid.ToString("X2", CultureInfo.InvariantCulture) + ")"));
                    result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds,
                        rx.Value, "ERR"));
                    continue;
                }
                int frameId = pid & 0x3F;
                // LIN diagnostics (0x3C/0x3D) always use classic checksum
                // even when the network's ordinary frames use enhanced.
                bool frameEnhanced = enhanced && frameId != 0x3C && frameId != 0x3D;
                string frameChecksumMode = frameEnhanced ? "enhanced" : "classic";
                int wantChecksum = Lin.Checksum(frameEnhanced, pid, data);
                string head = "LIN id 0x" + frameId.ToString("X2", CultureInfo.InvariantCulture)
                    + " \u00b7 PID 0x" + pid.ToString("X2", CultureInfo.InvariantCulture)
                    + " \u00b7 " + frameLength + " data bytes ["
                    + string.Join(" ", data.ConvertAll(v => v.ToString("X2", CultureInfo.InvariantCulture)).ToArray())
                    + "] \u00b7 ";
                if (wantChecksum == checksum)
                {
                    result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "lin",
                        head + frameChecksumMode + " checksum OK"));
                    result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds,
                        rx.Value, "PID 0x" + pid.ToString("X2", CultureInfo.InvariantCulture)));
                }
                else
                {
                    result.Rows.Add(new DecoderRow(startSeconds, endSeconds, "error",
                        head + frameChecksumMode + " checksum error (want 0x"
                        + wantChecksum.ToString("X2", CultureInfo.InvariantCulture)
                        + ", got 0x" + checksum.ToString("X2", CultureInfo.InvariantCulture) + ")"));
                    result.Annotations.Add(new DecoderAnnotation(startSeconds, endSeconds,
                        rx.Value, "ERR"));
                }
                if (extra > 0)
                {
                    double extraEnd = frameBytes[frameBytes.Count - 1].EndSample / fs;
                    result.Rows.Add(new DecoderRow(endSeconds, extraEnd, "error",
                        "LIN frame: " + extra + " extra byte(s) beyond the expected length"
                        + " - check the 'length' option"));
                    result.Annotations.Add(new DecoderAnnotation(endSeconds, extraEnd,
                        rx.Value, "ERR"));
                }
            }
            // F-18: rows restored to the rx lane, like every sibling decoder.
            result.AssignUnknownRowLanes(config.LaneOf(RxPin));
            return result;
        }

        /// <summary>R656 — every dominant run in the capture, longest
        /// first, with NO reference to a bit rate.
        ///
        /// <para>This is the scan that has to happen before a rate is
        /// known, because the rate is measured from the field that follows
        /// one of these runs. It returns the sample AFTER each run (where
        /// the delimiter and then the sync field begin), longest run first
        /// so the most break-like candidate is tried first.</para>
        ///
        /// <para>Deliberately not filtered by length: a filter needs a bit
        /// time, and not having one is the whole reason this exists. The
        /// length test happens in FindBreaks, once the wire has supplied
        /// the number to test against.</para></summary>
        /// <summary>R677: the dominant runs that could be a BREAK, longest
        /// first. <paramref name="minRunSamples"/> is the floor; pass 0 for
        /// every run.
        ///
        /// <para>The floor exists because a LIN sync field follows a BREAK
        /// and nothing else. Without it the rate can be measured off a run
        /// in the middle of the payload -- see the caller.</para></summary>
        private static List<long> FindDominantRuns(LogicCapture capture, int lane,
            int[] seams, double minRunSamples)
        {
            var runs = new List<KeyValuePair<long, long>>();   // length, end
            uint[] words = capture.Words;
            uint mask = 1u << lane;
            int n = words.Length;
            int seamIndex = 0;
            int segmentEnd = seams.Length > 0 ? seams[0] : n;
            int i = 1;
            while (i < n)
            {
                if (i >= segmentEnd)
                {
                    int segmentStart = segmentEnd;
                    seamIndex++;
                    segmentEnd = seamIndex < seams.Length ? seams[seamIndex] : n;
                    i = segmentStart + 1;
                    continue;
                }
                if (((words[i - 1] & mask) != 0u) && ((words[i] & mask) == 0u))
                {
                    int j = i;
                    while (j < segmentEnd && (words[j] & mask) == 0u) j++;
                    if (j - i >= minRunSamples)
                        runs.Add(new KeyValuePair<long, long>(j - i, j));
                    i = j;
                }
                else
                {
                    i++;
                }
            }
            runs.Sort(delegate(KeyValuePair<long, long> a, KeyValuePair<long, long> b)
            {
                return b.Key.CompareTo(a.Key);
            });
            var ends = new List<long>(runs.Count);
            foreach (KeyValuePair<long, long> r in runs) ends.Add(r.Value);
            return ends;
        }

        /// <summary>The break scan: an observed falling edge followed by
        /// at least 11 bit times low within one continuous segment.
        ///
        /// <para>R656: unchanged in law, but the bit time it is given is
        /// now MEASURED from the sync field rather than typed by the
        /// operator. The gate itself was never wrong; the number fed to it
        /// was, and a break gate scaled by a wrong rate is why a 19200 bus
        /// read at 9600 produced absolute silence.</para></summary>
        private static List<long> FindBreaks(LogicCapture capture, int lane,
            double samplesPerBit, int[] seams)
        {
            var breaks = new List<long>();
            uint[] words = capture.Words;
            uint mask = 1u << lane;
            int n = words.Length;
            double threshold = 11.0 * samplesPerBit;
            int seamIndex = 0;
            int segmentEnd = seams.Length > 0 ? seams[0] : n;
            int i = 1;
            while (i < n)
            {
                if (i >= segmentEnd)
                {
                    int segmentStart = segmentEnd;
                    seamIndex++;
                    segmentEnd = seamIndex < seams.Length ? seams[seamIndex] : n;
                    i = segmentStart + 1;
                    continue;
                }
                if (((words[i - 1] & mask) != 0u) && ((words[i] & mask) == 0u))
                {
                    int j = i;
                    while (j < segmentEnd && (words[j] & mask) == 0u) j++;
                    if (j - i >= threshold) breaks.Add(i);
                    i = j;
                }
                else
                {
                    i++;
                }
            }
            return breaks;
        }
    }
}
