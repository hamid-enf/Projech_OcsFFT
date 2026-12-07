// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / I2cBytes.cs
// ---------------------------------------------------------------------------
// R177 (decoder wave 2): the SHARED I2C transaction engine — the UartBytes
// pattern applied to the two-wire bus. The I2cDecoder (stage 6.3) rendered
// its bytes straight into rows; SMBus (R177) needs the BYTES AND THE
// CONDITIONS with their sample spans to group transactions. One extraction
// core now serves every I2C-level protocol — the one-truth rule: the bytes
// an SMBus transaction is judged on are the SAME bytes the I2C view shows.
//
// The shared walk recognises START/RESTART = SDA falls while SCL is high;
// STOP = SDA rises while SCL is high; data bits are sampled in SCL high
// phases, MSB-first; the 9th clock of a byte is ACK (low = ACK).
// I2cDecoder formats its rows FROM these items, and SMBus groups the same
// items into transactions. Capture discontinuities reset the walk: no
// transition is inferred across a gap, and decoding resumes at a START
// observed entirely in the next continuous segment.
//
// Honesty rules:
//   * a partial byte (fewer than 9 clocks at the capture end or a gap) is
//     never invented — extraction simply stops contributing it;
//   * data-level problems are FLAGS on the items (Acked false = NACK);
//   * argument problems (null capture, lanes outside the capture) throw:
//     programmer error, checked by the callers before decoding.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>One extracted I2C event: a condition or a completed byte.</summary>
    public sealed class I2cItem
    {
        /// <summary>SDA fell while SCL was high (a transaction begins).</summary>
        public const int KindStart = 0;
        /// <summary>A START during a transaction (the address phase repeats).</summary>
        public const int KindRestart = 1;
        /// <summary>SDA rose while SCL was high (the transaction ends).</summary>
        public const int KindStop = 2;
        /// <summary>Eight data bits plus the ACK clock completed.</summary>
        public const int KindByte = 3;

        /// <summary>One of KindStart/KindRestart/KindStop/KindByte.</summary>
        public readonly int Kind;
        /// <summary>The byte value (KindByte only; MSB-first accumulation).</summary>
        public readonly int Value;
        /// <summary>True when this byte is the first after a START/RESTART
        /// (the 7-bit address + R/W).</summary>
        public readonly bool IsAddress;
        /// <summary>True when the 9th clock sampled low (ACK).</summary>
        public readonly bool Acked;
        /// <summary>KindByte: the sample of the first bit's rising edge.</summary>
        public readonly long StartSample;
        /// <summary>KindByte: the ACK rising-edge sample + 1 (the row end).</summary>
        public readonly double EndSample;
        /// <summary>Conditions: the sample where the condition happened.</summary>
        public readonly long ConditionSample;

        public I2cItem(int kind, int value, bool isAddress, bool acked,
            long startSample, double endSample, long conditionSample)
        {
            Kind = kind;
            Value = value;
            IsAddress = isAddress;
            Acked = acked;
            StartSample = startSample;
            EndSample = endSample;
            ConditionSample = conditionSample;
        }
    }

    /// <summary>The shared I2C extraction core (the I2cDecoder algorithm,
    /// item-based — the UartBytes pattern for the two-wire bus).</summary>
    public static class I2cBytes
    {
        /// <summary>Extract every condition and completed byte as items.
        /// Partial bytes are never invented; NACK is a flag, never a throw.</summary>
        public static List<I2cItem> Extract(LogicCapture capture, int scl, int sda)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (scl < 0 || scl >= capture.LaneCount)
            {
                throw new ArgumentOutOfRangeException("scl",
                    "SCL lane must be 0.." + (capture.LaneCount - 1) + ", got " + scl + ".");
            }
            if (sda < 0 || sda >= capture.LaneCount)
            {
                throw new ArgumentOutOfRangeException("sda",
                    "SDA lane must be 0.." + (capture.LaneCount - 1) + ", got " + sda + ".");
            }

            int n = capture.SampleCount;
            int[] seams = LogicFilter.BuildSeamIndexArray(n, capture.SegmentLength,
                capture.SegmentOffset, capture.SegmentStarts);
            int seamIndex = 0;
            int segmentStart = 0;
            int segmentEnd = seams.Length > 0 ? seams[0] : n;
            var items = new List<I2cItem>();
            bool inTransaction = false;
            bool isFirstByte = false;
            int bitCount = 0;
            int value = 0;
            int firstRise = 0;
            int lastHighLen = 0;      // R662: the last completed SCL high phase
            int highRun = capture.Level(scl, 0) == 1 ? 1 : 0;
            // Every SCL run is walked once. Condition detection only needs
            // a look-ahead when SDA actually changes while SCL stays high.
            int clockStopThrough = -1;
            bool clockStopsCached = false;

            int i = 1;
            while (i < n)
            {
                if (i >= segmentEnd)
                {
                    // A gap has no observed transition: discard a partial
                    // byte and wait for a new START within the next segment.
                    segmentStart = segmentEnd;
                    seamIndex++;
                    segmentEnd = seamIndex < seams.Length ? seams[seamIndex] : n;
                    inTransaction = false;
                    isFirstByte = false;
                    bitCount = 0;
                    value = 0;
                    lastHighLen = 0;   // R662: a new segment, a new clock
                    // F-23: treat the post-seam position like the capture
                    // start - seed highRun from the first sample of this
                    // segment (capture-start does the same at i == 1). A
                    // blanket 0 kills the compressed-START detection right
                    // after the seam: the SDA change lands on a high run the
                    // scanner never saw start, and lastHighLen == 0 fails the
                    // half-phase test, so the START is invisible forever.
                    highRun = capture.Level(scl, segmentStart) == 1 ? 1 : 0;
                    clockStopThrough = -1;
                    i = segmentStart + 1;
                    continue;
                }
                int sclNow = capture.Level(scl, i);
                int sclBefore = capture.Level(scl, i - 1);
                if (sclNow == 0 && sclBefore == 1)
                    lastHighLen = highRun; // R662: the clock's own scale
                highRun = sclNow == 1 ? (sclBefore == 1 ? highRun + 1 : 1) : 0;
                bool sclBothHigh = capture.Level(scl, i - 1) == 1
                    && capture.Level(scl, i) == 1;
                bool sdaFalls = capture.Level(sda, i - 1) == 1
                    && capture.Level(sda, i) == 0;
                bool sdaRises = capture.Level(sda, i - 1) == 0
                    && capture.Level(sda, i) == 1;
                bool sclRises = capture.Level(scl, i - 1) == 0
                    && capture.Level(scl, i) == 1;

                // R105 (S17b-04) gave this a race margin; R662 (B-3)
                // MEASURED it and found the margin only worked at the
                // 2..3 samples per SCL period the bench happened to try.
                //
                // THE OLD TEST was "SCL high across the change AND (two
                // samples of high before it OR two more high after it)".
                // The second half is satisfied by the ORDINARY high
                // phase of any clock sampled at 4 or more samples per
                // period — right after a rising edge, SCL still being
                // high two samples later is not a pause, it is just the
                // clock. So every data bit that settled one sample
                // after the rise was read as a START or a STOP. At 4..16
                // samples per SCL period with one sample of settling
                // lag, 59 of 60 random transactions produced NOT ONE
                // BYTE — the same destruction the board was blamed for.
                //
                // THE NEW TEST takes its scale from the clock itself,
                // which is the only thing on the bus that knows how long
                // a phase is: a real condition's SDA change sits a
                // HALF-PHASE into a held-high clock, a settling data bit
                // sits at the very start of one. So a condition must be
                // at least half the last completed high phase into the
                // current high run (never less than two samples), or the
                // clock must stop here outright — which is what a
                // minimal STOP whose high phase runs to the end of the
                // capture actually looks like.
                //
                // Both halves are CAUSAL, which is why the same law now
                // runs on the board (i2c_feed) instead of a lookahead
                // the streaming engine could never have.
                int margin = Math.Max(2, lastHighLen / 2);
                bool sclPaused = false;
                if (sclBothHigh && (sdaFalls || sdaRises))
                {
                    if (i > clockStopThrough)
                    {
                        int j = i;
                        while (j < segmentEnd && capture.Level(scl, j) == 1) j++;
                        clockStopThrough = j;
                        clockStopsCached = j == segmentEnd;
                    }
                    sclPaused = highRun - 1 >= margin || clockStopsCached;
                }
                if (sclPaused && sdaFalls)          // START / RESTART
                {
                    items.Add(new I2cItem(
                        inTransaction ? I2cItem.KindRestart : I2cItem.KindStart,
                        0, false, false, 0, 0, i));
                    inTransaction = true;
                    isFirstByte = true;
                    bitCount = 0;
                    value = 0;
                    i++;
                    continue;
                }
                if (sclPaused && sdaRises)          // STOP
                {
                    items.Add(new I2cItem(I2cItem.KindStop, 0, false, false, 0, 0, i));
                    inTransaction = false;
                    bitCount = 0;
                    value = 0;
                    i++;
                    continue;
                }
                if (inTransaction && sclRises)        // clock in a bit
                {
                    // THE BIT-SAMPLING LAW (R105 + R115 + R116, his two
                    // benches): the bit is the level of the phase's
                    // SETTLED (final) segment — the last constant SDA
                    // run before the clock falls (the level a receiver
                    // latches; the R105 edge race: a change settling
                    // one sample after the rise reads SETTLED, never
                    // the pre-settle level — R115's held-from-rise
                    // window read 0x0F as an '0x03 R' address). When
                    // the run ends at the CAPTURE END after a change
                    // (a master holding SCL high through the STOP into
                    // idle), the settled segment is the FIRST one —
                    // the post-STOP idle belongs to no bit (the R115
                    // false NACK: the R105 run-centre landed in the
                    // idle and the acknowledged byte read NACK). A
                    // constant phase reads its centre, exactly as
                    // R105 shaped it.
                    int highEnd = i;
                    while (highEnd + 1 < segmentEnd && capture.Level(scl, highEnd + 1) == 1)
                    {
                        highEnd++;
                    }
                    int segStart = i;
                    for (int j = i + 1; j <= highEnd; j++)
                    {
                        if (capture.Level(sda, j) != capture.Level(sda, j - 1))
                        {
                            segStart = j;
                        }
                    }
                    int sampleAt = (highEnd == segmentEnd - 1 && segStart > i)
                        ? i + (segStart - 1 - i) / 2
                        : segStart + (highEnd - segStart) / 2;
                    int bit = capture.Level(sda, sampleAt);
                    if (bitCount == 0) firstRise = i;
                    if (bitCount == 8)                // the 9th clock = ACK/NACK
                    {
                        items.Add(new I2cItem(I2cItem.KindByte, value, isFirstByte,
                            bit == 0, firstRise, i + 1, i));
                        isFirstByte = false;
                        bitCount = 0;
                        value = 0;
                    }
                    else
                    {
                        value = (value << 1) | bit;
                        bitCount++;
                    }
                }
                i++;
            }
            return items;
        }

        /// <summary>Attach exact I2C bit cells from the nine detected SCL
        /// rising edges per completed byte. No timing is inferred by dividing
        /// the byte's annotation span.</summary>
        public static void AddBitAnnotations(LogicCapture capture, int scl, int sda,
            IList<I2cItem> items, DecoderResult result)
        {
            if (capture == null || items == null || result == null) return;
            const int MaxBitAnnotations = 8192;
            double fs = capture.SampleRateHz;
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            if (seams.Length > 0)
            {
                result.Warnings.Add("I2C/SMBus capture has discontinuities: byte extraction resets "
                    + "at each gap and resumes at an observed START. Partial bytes or SMBus "
                    + "transactions may be omitted; missing samples cannot be verified.");
            }
            int omitted = 0;
            for (int b = 0; b < items.Count && result.BitAnnotations.Count < MaxBitAnnotations; b++)
            {
                I2cItem item = items[b];
                if (item.Kind != I2cItem.KindByte || item.StartSample < 0
                    || item.StartSample >= capture.SampleCount) continue;
                var risingEdges = new List<int>(9);
                int start = (int)item.StartSample;
                int segmentStart, segmentEnd;
                LogicFilter.SegmentBoundsAt(capture.SampleCount, start, seams,
                    out segmentStart, out segmentEnd);
                if (item.EndSample > segmentEnd) { omitted++; continue; }
                if (start > segmentStart && capture.Level(scl, start - 1) == 0
                    && capture.Level(scl, start) == 1) risingEdges.Add(start);
                for (int i = start + 1; i < segmentEnd && risingEdges.Count < 9; i++)
                {
                    if (capture.Level(scl, i - 1) == 0 && capture.Level(scl, i) == 1)
                        risingEdges.Add(i);
                }
                if (risingEdges.Count != 9) { omitted++; continue; }
                for (int bit = 0; bit < 8 && result.BitAnnotations.Count < MaxBitAnnotations; bit++)
                {
                    int value = (item.Value >> (7 - bit)) & 1;
                    result.BitAnnotations.Add(new DecoderAnnotation(
                        risingEdges[bit] / fs, risingEdges[bit + 1] / fs, sda,
                        "b" + (7 - bit) + "=" + value, 1));
                }
                int ackStart = risingEdges[8];
                int ackEnd = -1;
                for (int i = ackStart + 1; i < segmentEnd; i++)
                {
                    if (capture.Level(scl, i - 1) == 1 && capture.Level(scl, i) == 0)
                    {
                        ackEnd = i;
                        break;
                    }
                    // A bus condition while SCL is held high can end the
                    // transaction before the next clock. Do not stretch ACK
                    // to a later transaction's falling edge.
                    if (capture.Level(scl, i - 1) == 1 && capture.Level(scl, i) == 1
                        && capture.Level(sda, i - 1) != capture.Level(sda, i)) break;
                    if (capture.Level(scl, i - 1) == 0 && capture.Level(scl, i) == 1)
                        break;
                }
                if (ackEnd > ackStart && result.BitAnnotations.Count < MaxBitAnnotations)
                    result.BitAnnotations.Add(new DecoderAnnotation(ackStart / fs,
                        ackEnd / fs, sda, item.Acked ? "ACK=0" : "NACK=1", 1));
                else if (ackEnd < 0) omitted++;
            }
            if (omitted > 0)
            {
                result.Warnings.Add("I2C bit-cell guide(s) omitted because clock boundaries "
                    + "were not observed in one continuous segment; decoded rows are unaffected.");
            }
            if (result.BitAnnotations.Count >= MaxBitAnnotations)
                result.Warnings.Add("I2C bit-cell chart guides are capped at the first "
                    + MaxBitAnnotations + " per decoder result; later cells may be missing, even in Live. Decoded words are unaffected.");
        }
    }
}
