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
// The algorithm is the shipped I2cDecoder.Decode walk verbatim (its
// mirror63-verified semantics, unchanged): START/RESTART = SDA falls while
// SCL is high; STOP = SDA rises while SCL is high; data bits sampled at
// SCL rising edges, MSB-first; the 9th clock of a byte is ACK (low = ACK).
// I2cDecoder now formats its rows FROM these items — the existing I2C
// self-tests are the byte-identical regression net.
//
// Honesty rules (unchanged):
//   * a partial byte (fewer than 9 clocks at the capture end) is never
//     invented — extraction simply stops contributing it;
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
            var items = new List<I2cItem>();
            bool inTransaction = false;
            bool isFirstByte = false;
            int bitCount = 0;
            int value = 0;
            int firstRise = 0;

            int i = 1;
            while (i < n)
            {
                bool sclBothHigh = capture.Level(scl, i - 1) == 1
                    && capture.Level(scl, i) == 1;
                bool sdaFalls = capture.Level(sda, i - 1) == 1
                    && capture.Level(sda, i) == 0;
                bool sdaRises = capture.Level(sda, i - 1) == 0
                    && capture.Level(sda, i) == 1;
                bool sclRises = capture.Level(scl, i - 1) == 0
                    && capture.Level(scl, i) == 1;

                // R105 (S17b-04, his V2 audit): THE RACE MARGIN — a
                // condition fires only when the clock is PAUSED somewhere
                // around the change: SCL high across the transition sample
                // AND (two samples before OR two samples after). A data
                // change that settles a sample after the SCL rise (the
                // race, < 4 samples per SCL period) sits inside a high
                // phase that ENDS within two samples — a paused clock does
                // not; a real minimal STOP (1 sample per level: the ACK's
                // single high sample plus the stop region) carries its
                // pause AFTER the change. The old shape fired a fake
                // condition on the settling transition and KILLED the
                // whole transaction.
                bool sclPaused = sclBothHigh
                    && ((i >= 2 && capture.Level(scl, i - 2) == 1)
                        || (i + 2 < n && capture.Level(scl, i + 1) == 1
                            && capture.Level(scl, i + 2) == 1));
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
                    while (highEnd + 1 < n && capture.Level(scl, highEnd + 1) == 1)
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
                    int sampleAt = (highEnd == n - 1 && segStart > i)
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
            for (int b = 0; b < items.Count && result.BitAnnotations.Count < MaxBitAnnotations; b++)
            {
                I2cItem item = items[b];
                if (item.Kind != I2cItem.KindByte || item.StartSample < 0
                    || item.StartSample >= capture.SampleCount) continue;
                var risingEdges = new List<int>(9);
                int start = (int)item.StartSample;
                if (start > 0 && capture.Level(scl, start - 1) == 0
                    && capture.Level(scl, start) == 1) risingEdges.Add(start);
                for (int i = start + 1; i < capture.SampleCount && risingEdges.Count < 9; i++)
                {
                    if (capture.Level(scl, i - 1) == 0 && capture.Level(scl, i) == 1)
                        risingEdges.Add(i);
                }
                if (risingEdges.Count != 9) continue;
                for (int bit = 0; bit < 8; bit++)
                {
                    int value = (item.Value >> (7 - bit)) & 1;
                    result.BitAnnotations.Add(new DecoderAnnotation(
                        risingEdges[bit] / fs, risingEdges[bit + 1] / fs, sda,
                        "b" + (7 - bit) + "=" + value, 1));
                }
                int ackStart = risingEdges[8];
                int ackEnd = Math.Min(capture.SampleCount, (int)Math.Ceiling(item.EndSample));
                for (int i = ackStart + 1; i < capture.SampleCount; i++)
                {
                    if (capture.Level(scl, i - 1) == 1 && capture.Level(scl, i) == 0)
                    {
                        ackEnd = i;
                        break;
                    }
                    if (capture.Level(scl, i - 1) == 0 && capture.Level(scl, i) == 1)
                        break;
                }
                if (ackEnd > ackStart && result.BitAnnotations.Count < MaxBitAnnotations)
                    result.BitAnnotations.Add(new DecoderAnnotation(ackStart / fs,
                        ackEnd / fs, sda, item.Acked ? "ACK=0" : "NACK=1", 1));
            }
            if (result.BitAnnotations.Count >= MaxBitAnnotations)
                result.Warnings.Add("I2C bit-cell chart guides are capped at "
                    + MaxBitAnnotations + " per decoder result for responsiveness; decoded words are unaffected.");
        }
    }
}
