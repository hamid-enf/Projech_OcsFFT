// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / CanWireDecoder.cs
// ---------------------------------------------------------------------------
// R156 (E4.7): CAN FROM LANES — the CAN pack's missing bridge. The pack
// already had the symbolic side (CanDatabase DBC parse → CanDecoder
// physical values → CanEventBridge events, all keyed on CLEAN frames);
// this file is the WIRE: a raw lane capture → frames, so the chain
// lane → frames → (DBC) → events is complete.
//
// The engine (all decisions standards-pinned, mirror-first —
// mirror_r156.py computed every golden BEFORE this file):
//   * RUNS → BITS: in valid CAN every edge is a bit boundary (NRZ +
//     stuffing guarantees an edge at least every 6 bits — the spec's
//     own reason for stuffing), so each maximal run is QUANTIZED to
//     max(1, round(length / spb)) bits. No phantom sample-point option —
//     the engine is honest about what it does.
//   * DESTUFFER (Bosch CAN 2.0): from the SOF through the CRC sequence,
//     after 5 identical KEPT bits the next raw bit is a stuff bit — it
//     must be the complement, else a stuff error row carrying the raw
//     bit index counted from the SOF (= 0).
//   * FIELDS: SOF(0) | id11 | RTR/SRR | IDE | [id18 RTR r1] r0 | DLC4 |
//     data | CRC15 | then FIXED FORM (never stuffed): CRC delimiter(1) |
//     ACK slot | ACK delimiter(1) | EOF(7×1). Remote frames carry NO
//     data field even with DLC 8 — the requested length is shown, the
//     wire has no payload.
//   * CRC-15/CAN: poly 0x4599, init 0, MSB-first, no reflection, no
//     xorout — pinned by the RevEng catalogue check value
//     "123456789" → 0x059E. Shipped as the public CanWire.Crc15 so the
//     demo builder and the symbolic side share ONE truth.
//   * HONESTY: stuff/CRC/form/DLC errors and incompletes are error rows
//     with the numbers (want/got, bit index, field name); the payload
//     is shown in the row; after a failed frame the parser resyncs at
//     the next run of ≥ 7 recessive bits (an EOF-shaped gap); an idle
//     capture is 0 rows, no error. Every error row carries Kind "error"
//     (the R155b contract).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>The CAN wire vocabulary: the CRC-15.</summary>
    public static class CanWire
    {
        /// <summary>CRC-15/CAN (poly 0x4599, init 0, MSB-first, no
        /// reflection, no xorout) over the given bit values. The RevEng
        /// catalogue anchor: "123456789" → 0x059E.</summary>
        public static int Crc15(IList<int> bits)
        {
            if (bits == null) throw new ArgumentNullException("bits");
            int crc = 0;
            for (int i = 0; i < bits.Count; i++)
            {
                int msb = (crc >> 14) & 1;
                crc = (crc << 1) & 0x7FFF;
                if ((msb ^ bits[i]) != 0)
                {
                    crc ^= 0x4599;
                }
            }
            return crc;
        }
    }

    /// <summary>CAN over a raw digital lane: runs quantized to bits,
    /// destuffing, arbitration/control/data/CRC parse, fixed-form
    /// checks, honest verdicts.</summary>
    public sealed class CanWireDecoder : IDecoder
    {
        /// <summary>Pin role of the CAN line (required; dominant =
        /// low).</summary>
        public const string RxPin = "rx";
        /// <summary>Option: the bit rate (default "125000"; the run
        /// quantization scales with it).</summary>
        public const string BitrateOption = "bitrate";

        public string Name { get { return "CAN"; } }
        public string Description
        {
            get { return "CAN 2.0 from a raw lane: bit-run quantization, destuffing, arbitration/control/data parse, CRC-15 (poly 0x4599), ACK/EOF verdicts."; }
        }
        public DecoderPin[] Pins
        {
            get { return new[] { new DecoderPin(RxPin, true) }; }
        }

        private sealed class CanBit
        {
            public readonly int Level;
            public readonly long StartSample;
            public readonly long EndSample;
            public readonly bool SeamAfter;

            public CanBit(int level, long startSample, long endSample, bool seamAfter = false)
            {
                Level = level;
                StartSample = startSample;
                EndSample = endSample;
                SeamAfter = seamAfter;
            }
        }

        private sealed class IncompleteException : Exception
        {
            public readonly string Field;
            public IncompleteException(string field) { Field = field; }
        }

        private sealed class StuffException : Exception
        {
            public readonly int RawIndex;
            public StuffException(int rawIndex) { RawIndex = rawIndex; }
        }

        /// <summary>One frame's verdict (the parse result — no out
        /// params, one outcome object).</summary>
        private sealed class ParseOutcome
        {
            public string Kind;
            public string Text;
            public double StartSeconds;
            public double EndSeconds;
            /// <summary>-1 on success (use NextIndex); else the bit
            /// index where parsing stopped (the resync anchor).</summary>
            public int ErrorPosition = -1;
            public int NextIndex;
        }

        /// <summary>Pulls destuffed bits from the stuffed region (SOF
        /// through the CRC sequence), then raw bits from the fixed-form
        /// tail.</summary>
        private sealed class Destuffer
        {
            private readonly List<CanBit> _bits;
            private readonly long _frameStart;
            public int Index;
            public int Run;
            public int Last = -1;
            public bool Stuffing = true;
            public readonly List<int> Kept = new List<int>();

            public Destuffer(List<CanBit> bits, int pos, long frameStart)
            {
                _bits = bits;
                Index = pos;
                _frameStart = frameStart;
            }

            private void CheckNext(string field)
            {
                if (Index >= _bits.Count) throw new IncompleteException(field);
                if (Index > _frameStart && _bits[Index - 1].SeamAfter)
                    throw new IncompleteException("capture gap");
            }

            public int[] Take(int count, string field)
            {
                var output = new int[count];
                for (int n = 0; n < count; n++)
                {
                    if (Stuffing && Run == 5)
                    {
                        CheckNext(field);
                        int stuffBit = _bits[Index].Level;
                        if (stuffBit == Last)
                        {
                            throw new StuffException((int)(Index - _frameStart));
                        }
                        Index++;
                        // R76 (S17b-01, his V2 audit): the stuff bit is a
                        // WIRE bit — it joins the run. The old law set
                        // Run = 0 and left Last at the five-run's level:
                        // when the data continued at the stuff bit's level
                        // (a clean five-run met by >= 4 opposite bits) the
                        // counter sat one behind the wire and the next
                        // five-run's stuff check ate a DATA bit — every
                        // field past the point shifted one bit.
                        Last = stuffBit;
                        Run = 1;
                    }
                    CheckNext(field);
                    int level = _bits[Index].Level;
                    output[n] = level;
                    Kept.Add(level);
                    if (level == Last)
                    {
                        Run++;
                    }
                    else
                    {
                        Run = 1;
                        Last = level;
                    }
                    Index++;
                }
                return output;
            }

            public int[] TakeRaw(int count, string field)
            {
                var output = new int[count];
                for (int n = 0; n < count; n++)
                {
                    CheckNext(field);
                    output[n] = _bits[Index].Level;
                    Index++;
                }
                return output;
            }

            public void StopStuffing()
            {
                // Dynamic stuffing includes the very last CRC sequence bit.
                // If it completes a five-run, the complementary wire bit
                // precedes the (unstuffed) CRC delimiter.
                if (Stuffing && Run == 5)
                {
                    CheckNext("CRC stuff");
                    if (_bits[Index].Level == Last) throw new StuffException((int)(Index - _frameStart));
                    Index++;
                }
                Stuffing = false;
            }
        }

        public DecoderResult Decode(LogicCapture capture, DecoderConfig config)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var result = new DecoderResult();
            if (config == null) config = new DecoderConfig();

            int? rx = config.LaneOf(RxPin);
            if (rx == null)
            {
                result.Error = "CAN needs the '" + RxPin + "' pin mapped to a lane.";
                return result;
            }
            if (rx.Value < 0 || rx.Value >= capture.LaneCount)
            {
                result.Error = RxPin + " lane " + rx.Value + " is outside this capture's 0.."
                    + (capture.LaneCount - 1) + " lanes.";
                return result;
            }
            string bitrateText = config.Option(BitrateOption, "125000").Trim();
            long bitrate;
            if (!long.TryParse(bitrateText, NumberStyles.Integer, CultureInfo.InvariantCulture, out bitrate)
                || bitrate <= 0)
            {
                result.Error = "CAN option '" + BitrateOption + "' must be a positive whole number, got '"
                    + bitrateText + "'.";
                return result;
            }
            double samplesPerBit = capture.SampleRateHz / bitrate;
            if (samplesPerBit < 2.0)
            {
                result.Error = "CAN bitrate " + bitrate
                    + " needs at least 2 samples per bit at the capture rate (got "
                    + samplesPerBit.ToString("F2", CultureInfo.InvariantCulture) + ").";
                return result;
            }

            double fs = capture.SampleRateHz;
            List<CanBit> bits = BuildBits(capture, rx.Value, samplesPerBit);
            int i = 0;
            while (i < bits.Count)
            {
                if (bits[i].Level == 1)
                {
                    i++;
                    continue;
                }
                ParseOutcome outcome = ParseFrame(bits, i, fs);
                result.Rows.Add(new DecoderRow(outcome.StartSeconds, outcome.EndSeconds,
                    outcome.Kind, outcome.Text)
                    { Diagnostic = outcome.Text.StartsWith("CAN frame incomplete", StringComparison.Ordinal)
                        ? DecoderRowDiagnostic.Incomplete : DecoderRowDiagnostic.Unspecified });
                result.Annotations.Add(new DecoderAnnotation(outcome.StartSeconds,
                    outcome.EndSeconds, rx.Value,
                    outcome.Kind == "error" ? "ERR" : "CAN"));
                i = outcome.ErrorPosition >= 0 ? Resync(bits, outcome.ErrorPosition)
                    : outcome.NextIndex;
            }
            result.AssignUnknownRowLanes(config.LaneOf(RxPin));
            return result;
        }

        /// <summary>Runs → bits: a run of length L is max(1, round(L /
        /// spb)) bits, subdivided evenly for the per-bit spans.</summary>
        private static List<CanBit> BuildBits(LogicCapture capture, int lane, double samplesPerBit)
        {
            var bits = new List<CanBit>();
            uint[] words = capture.Words;
            uint mask = 1u << lane;
            int n = words.Length;
            // R651 (A-PC-09): THE WORST OF THE FOUR, because this builder
            // does not merely time a run - it DIVIDES it by the bit period
            // and emits a bit per quotient. The missing samples are not in
            // the array, so the error is not padding: the tail of one
            // segment and the head of the next are FUSED into a single run
            // and then re-tiled as if they had been one continuous level.
            // The bit count is round((a+b)/spb) instead of round(a/spb) +
            // round(b/spb), and every bit the tiling places after the seam
            // is stamped at a time that assumes continuity across a gap of
            // unknown length. Capping the run at the seam stops it.
            int[] seams = SeamRuns.SeamsOf(capture);
            int segEnd = SeamRuns.SegmentEndAfter(seams, -1, n);
            int i = 0;
            while (i < n)
            {
                if (i >= segEnd) segEnd = SeamRuns.SegmentEndAfter(seams, i, n);
                int level = (words[i] & mask) != 0u ? 1 : 0;
                int j = i;
                while (j < segEnd && (((words[j] & mask) != 0u) ? 1 : 0) == level) j++;
                long length = j - i;
                long estimated = Math.Max(1L, (long)Math.Round(length / samplesPerBit));
                int k = (int)Math.Min(level == 1 ? 16L : 32L, estimated);
                for (long b = 0; b < k; b++)
                {
                    // Preserve the leading EOF/IFS bit times exactly;
                    // aggregate only the far idle tail, never stretch the
                    // first seven EOF cells to cover an entire idle run.
                    long start = estimated > k && b > 0
                        ? i + (long)Math.Round(b * samplesPerBit)
                        : i + (b * length) / k;
                    long end = estimated > k && b < k - 1
                        ? i + (long)Math.Round((b + 1) * samplesPerBit)
                        : i + ((b + 1) * length) / k;
                    bits.Add(new CanBit(level, start, end,
                        b == k - 1 && SeamRuns.EndsAtSeam(seams, j, n)));
                }
                i = j;
            }
            return bits;
        }

        /// <summary>After a failed frame: the next run of ≥ 7 recessive
        /// bits (an EOF-shaped gap), else the end.</summary>
        private static int Resync(List<CanBit> bits, int pos)
        {
            int i = pos;
            int n = bits.Count;
            while (i < n)
            {
                if (bits[i].Level == 1)
                {
                    int j = i;
                    while (j < n && bits[j].Level == 1) j++;
                    if (j - i >= 7) return i;
                    i = j;
                }
                else
                {
                    i++;
                }
            }
            return n;
        }

        private static ParseOutcome ParseFrame(List<CanBit> bits, int start, double fs)
        {
            var destuffer = new Destuffer(bits, start, start);
            double sofSample = bits[start].StartSample;
            try
            {
                destuffer.Take(1, "arbitration");            // the SOF (dominant by construction)
                int frameId = TakeInt(destuffer, 11, "arbitration");
                int rtrBit = destuffer.Take(1, "arbitration")[0];
                int ideBit = destuffer.Take(1, "arbitration")[0];
                bool isExt = ideBit == 1;
                if (isExt)
                {
                    int ext = TakeInt(destuffer, 18, "arbitration");
                    frameId = (frameId << 18) | ext;
                    rtrBit = destuffer.Take(1, "arbitration")[0];
                    destuffer.Take(1, "control");            // r1
                }
                destuffer.Take(1, "control");                // r0
                int dlc = TakeInt(destuffer, 4, "control");
                if (dlc > 8)
                {
                    return Error("CAN DLC " + dlc + " is not valid in classic CAN",
                        bits, start, destuffer, sofSample, fs);
                }
                var dataBytes = new List<int>();
                if (rtrBit == 0)
                {
                    for (int b = 0; b < dlc; b++)
                    {
                        dataBytes.Add(TakeInt(destuffer, 8, "data"));
                    }
                }
                int wantCrc = CanWire.Crc15(destuffer.Kept);  // SOF..data, destuffed
                int receivedCrc = TakeInt(destuffer, 15, "CRC");
                destuffer.StopStuffing();
                if (destuffer.TakeRaw(1, "CRC delimiter")[0] != 1)
                {
                    return Error("CAN form error - the CRC delimiter must be recessive",
                        bits, start, destuffer, sofSample, fs);
                }
                int ackSlot = destuffer.TakeRaw(1, "ACK")[0];
                if (destuffer.TakeRaw(1, "ACK")[0] != 1)
                {
                    return Error("CAN form error - the ACK delimiter must be recessive",
                        bits, start, destuffer, sofSample, fs);
                }
                int[] eof = destuffer.TakeRaw(7, "EOF");
                for (int b = 0; b < eof.Length; b++)
                {
                    if (eof[b] != 1)
                    {
                        return Error("CAN form error - the EOF must be recessive",
                            bits, start, destuffer, sofSample, fs);
                    }
                }
                string idText = isExt
                    ? "0x" + frameId.ToString("X8", CultureInfo.InvariantCulture) + " ext"
                    : "0x" + frameId.ToString("X3", CultureInfo.InvariantCulture) + " std";
                string head;
                if (rtrBit != 0)
                {
                    head = "CAN " + idText + " remote \u00b7 DLC " + dlc + " \u00b7 ";
                }
                else if (dlc == 0)
                {
                    head = "CAN " + idText + " \u00b7 0 data bytes \u00b7 ";
                }
                else
                {
                    var payload = new StringBuilder();
                    for (int b = 0; b < dataBytes.Count; b++)
                    {
                        if (b > 0) payload.Append(' ');
                        payload.Append(dataBytes[b].ToString("X2", CultureInfo.InvariantCulture));
                    }
                    head = "CAN " + idText + " \u00b7 " + dlc + " data bytes ("
                        + payload.ToString() + ") \u00b7 ";
                }
                if (wantCrc != receivedCrc)
                {
                    return Error(head + "CRC error (want 0x"
                        + wantCrc.ToString("X4", CultureInfo.InvariantCulture) + ", got 0x"
                        + receivedCrc.ToString("X4", CultureInfo.InvariantCulture) + ")",
                        bits, start, destuffer, sofSample, fs);
                }
                if (ackSlot != 0)
                {
                    // F-06: the frame was consumed end-to-end (SOF..EOF all
                    // read, CRC verified). Resync() from here would land on
                    // the FIRST >=7-recessive run beyond this point - the
                    // EOF of the NEXT frame - swallowing that frame whole.
                    // Resume right after EOF, exactly as the ACKed path does.
                    var noAck = new ParseOutcome();
                    noAck.Kind = "error";
                    noAck.Text = head + "CRC OK \u00b7 NO ACK";
                    noAck.ErrorPosition = -1;
                    noAck.NextIndex = destuffer.Index;
                    FillSpan(noAck, bits, start, destuffer, sofSample, fs);
                    return noAck;
                }
                var ok = new ParseOutcome();
                ok.Kind = "can";
                ok.Text = head + "CRC OK \u00b7 ACK";
                ok.ErrorPosition = -1;
                ok.NextIndex = destuffer.Index;
                FillSpan(ok, bits, start, destuffer, sofSample, fs);
                return ok;
            }
            catch (IncompleteException exc)
            {
                return Error("CAN frame incomplete - the capture ends in the "
                    + exc.Field + " field", bits, start, destuffer, sofSample, fs);
            }
            catch (StuffException exc)
            {
                return Error("CAN stuff error - the stuff bit at raw bit " + exc.RawIndex
                    + " is not the complement of the 5 before it",
                    bits, start, destuffer, sofSample, fs);
            }
        }

        private static int TakeInt(Destuffer destuffer, int count, string field)
        {
            int[] bits = destuffer.Take(count, field);
            int value = 0;
            for (int i = 0; i < bits.Length; i++)
            {
                value = (value << 1) | bits[i];
            }
            return value;
        }

        private static ParseOutcome Error(string message, List<CanBit> bits, int start,
            Destuffer destuffer, double sofSample, double fs)
        {
            var outcome = new ParseOutcome();
            outcome.Kind = "error";
            outcome.Text = message;
            outcome.ErrorPosition = destuffer.Index;
            outcome.NextIndex = destuffer.Index;
            FillSpan(outcome, bits, start, destuffer, sofSample, fs);
            return outcome;
        }

        private static void FillSpan(ParseOutcome outcome, List<CanBit> bits, int start,
            Destuffer destuffer, double sofSample, double fs)
        {
            int endIndex = destuffer.Index - 1;
            long endSample = endIndex >= start ? bits[endIndex].EndSample : bits[start].EndSample;
            outcome.StartSeconds = sofSample / fs;
            outcome.EndSeconds = endSample / fs;
        }
    }
}
