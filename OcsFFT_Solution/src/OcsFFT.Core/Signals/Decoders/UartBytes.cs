// =====================================================================
// ENF OcsFFT - Core / Signals / Decoders / UartBytes.cs
// ---------------------------------------------------------------------------
// R155 (Epoch 4.7): the SHARED UART byte engine. The UartDecoder (6.2)
// rendered its bytes straight into rows; Modbus RTU/ASCII (R155) need the
// BYTES with their sample spans to frame them. One extraction core now
// serves every serial-framed protocol - the one-truth rule: the bytes a
// protocol decoder frames are the SAME bytes the UART view shows.
//
// The shared walk scans for a 1->0 start candidate, samples near bit
// centres with optional parity and 1..2 stop bits, and resumes after the
// frame or framing error. It never samples or infers an edge across a
// capture discontinuity. After a gap, the general UART path requires an
// observed frame-time of idle-high before trying another start. A protocol
// with its own observed break can supply a stronger independent anchor.
//
// Honesty rules:
//   * a frame whose required bit centres run off a continuous segment is
//     NOT invented - extraction continues in the next segment;
//   * data-level problems are FLAGS on the items (StopHigh false = the
//     stop bit was low; ParityBit != WantParity = a parity mismatch) -
//     never thrown, never silently dropped;
//   * argument problems (bad baud/data/stop/parity) throw ArgumentException:
//     programmer error, checked by the callers before decoding.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>One extracted UART byte with its span and verdicts.</summary>
    public sealed class UartByte
    {
        /// <summary>The byte value (LSB-first sampled).</summary>
        public readonly int Value;
        /// <summary>The start-bit sample index.</summary>
        public readonly long StartSample;
        /// <summary>The frame end in samples (start + frame bits x spb, capped to the capture).</summary>
        public readonly double EndSample;
        /// <summary>True when every stop-bit centre sampled high.</summary>
        public readonly bool StopHigh;
        /// <summary>F-22: true only when EVERY stop-bit centre sampled low.
        /// BREAK is "all data low, parity low (when present), every stop low";
        /// a stop1=1/stop2=0 pattern is a framing error, never a BREAK.</summary>
        public readonly bool AllStopsLow;
        /// <summary>The sampled parity bit (-1 when no parity was configured).</summary>
        public readonly int ParityBit;
        /// <summary>The parity bit the config wants (-1 when none).</summary>
        public readonly int WantParity;

        public UartByte(int value, long startSample, double endSample,
            bool stopHigh, int parityBit, int wantParity, bool allStopsLow = false)
        {
            Value = value;
            StartSample = startSample;
            EndSample = endSample;
            StopHigh = stopHigh;
            AllStopsLow = allStopsLow;
            ParityBit = parityBit;
            WantParity = wantParity;
        }
    }

    /// <summary>R713 (v2 audit B/M-2): the frames this extraction REFUSED
    /// because their sampling points fall past the end of the segment they
    /// started in.
    ///
    /// <para>The refusal itself is right and must stay: a stop centre on the
    /// far side of a gap is not an observation, and sampling it would invent
    /// a byte out of a discontinuity. What was wrong is that it happened in
    /// silence -- no counter, no warning, and the R603 guard notice cannot
    /// see it either, because that notice is fed only by owned, COMPLETED
    /// rows. A frame that produced no row is invisible to every channel the
    /// window has. Meanwhile the sibling decode window, whose slice extends
    /// past this boundary, can re-frame the same tail into a byte that IS
    /// owned and displayed -- so the same capture shows a different byte
    /// count depending on where it was cut.</para></summary>
    public sealed class UartFrameDrops
    {
        /// <summary>Frames that started inside a segment and needed a sample
        /// past its end. Each is one byte the reader will never see here.</summary>
        public long Count { get; private set; }
        /// <summary>The start-bit sample of the first refused frame, or -1.</summary>
        public long FirstStartSample { get; private set; }
        /// <summary>The start-bit sample of the last refused frame, or -1.</summary>
        public long LastStartSample { get; private set; }

        public UartFrameDrops()
        {
            FirstStartSample = -1;
            LastStartSample = -1;
        }

        /// <summary>Record one refusal, anchored at the frame's start bit --
        /// the same sample the row merge would have used to decide which
        /// window owns the byte this frame would have become.</summary>
        public void Note(long startSample)
        {
            Count++;
            if (FirstStartSample < 0) FirstStartSample = startSample;
            LastStartSample = startSample;
        }

        /// <summary>True when at least one frame was refused.</summary>
        public bool Any { get { return Count > 0; } }
    }

    /// <summary>The shared UART extraction core (the UartDecoder algorithm,
    /// item-based).</summary>
    public static class UartBytes
    {
        /// <summary>R105 (S17b-04, his V2 audit): a THREE-SAMPLE majority
        /// around a bit's centre — a single centre sample reads a glitch
        /// AT the centre as data. The centre wins a tie (it is the bit's
        /// canonical position); a voter outside the continuous segment is
        /// skipped. At d = 0 (spb &lt; 4) this is exactly the old
        /// single-sample read.</summary>
        private static int SampleBit(LogicCapture capture, int lane, long centre, int d,
            int segmentStart, int segmentEnd)
        {
            if (d <= 0)
            {
                return capture.Level(lane, (int)centre);
            }
            int ones = 0;
            int votes = 0;
            if (centre - d >= segmentStart)
            {
                votes++;
                if (capture.Level(lane, (int)(centre - d)) == 1) ones++;
            }
            votes++;
            if (capture.Level(lane, (int)centre) == 1) ones++;
            if (centre + d < segmentEnd)
            {
                votes++;
                if (capture.Level(lane, (int)(centre + d)) == 1) ones++;
            }
            if (ones * 2 > votes) return 1;
            if (ones * 2 < votes) return 0;
            return capture.Level(lane, (int)centre);   // the tie breaks to the centre
        }

        /// <summary>Extract every UART frame on one lane as byte items.
        /// Data-level problems are flags on the items; frames whose required
        /// samples fall outside one continuous segment are not invented.</summary>
        public static List<UartByte> Extract(LogicCapture capture, int lane,
            long baud, int dataBits, int stopBits, string parity)
        {
            UartFrameDrops ignored;
            return ExtractCore(capture, lane, baud, dataBits, stopBits, parity, true,
                null, out ignored);
        }

        /// <summary>R713 (v2 audit B/M-2): the same extraction, and the count
        /// of frames it had to refuse at a segment end. <paramref name="owner"/>
        /// may be null; when it is a decode result, only refusals the calling
        /// window OWNS are counted, so the guard overlap is not counted
        /// twice.</summary>
        public static List<UartByte> Extract(LogicCapture capture, int lane,
            long baud, int dataBits, int stopBits, string parity,
            DecoderResult owner, out UartFrameDrops drops)
        {
            return ExtractCore(capture, lane, baud, dataBits, stopBits, parity, true,
                owner, out drops);
        }

        // Only a caller that independently requires an observed break in the
        // same segment may use this path. LIN bounds every framed byte to
        // such a break; arbitrary candidates outside those frames are ignored.
        internal static List<UartByte> ExtractForBreakDelimitedProtocol(LogicCapture capture,
            int lane, long baud, int dataBits, int stopBits, string parity)
        {
            UartFrameDrops ignored;
            return ExtractCore(capture, lane, baud, dataBits, stopBits, parity, false,
                null, out ignored);
        }

        /// <summary>R713: the break-delimited door, with the refusal count.</summary>
        internal static List<UartByte> ExtractForBreakDelimitedProtocol(LogicCapture capture,
            int lane, long baud, int dataBits, int stopBits, string parity,
            DecoderResult owner, out UartFrameDrops drops)
        {
            return ExtractCore(capture, lane, baud, dataBits, stopBits, parity, false,
                owner, out drops);
        }

        private static List<UartByte> ExtractCore(LogicCapture capture, int lane,
            long baud, int dataBits, int stopBits, string parity, bool requireIdleAfterGap,
            DecoderResult owner, out UartFrameDrops drops)
        {
            drops = new UartFrameDrops();
            if (capture == null) throw new ArgumentNullException("capture");
            if (lane < 0 || lane >= capture.LaneCount)
            {
                throw new ArgumentOutOfRangeException("lane",
                    "Lane must be 0.." + (capture.LaneCount - 1) + ", got " + lane + ".");
            }
            if (baud <= 0)
            {
                throw new ArgumentException("Baud must be a positive whole number.");
            }
            if (dataBits < 5 || dataBits > 8)
            {
                throw new ArgumentException("Data bits must be 5..8.");
            }
            if (stopBits < 1 || stopBits > 2)
            {
                throw new ArgumentException("Stop bits must be 1..2.");
            }
            if (parity != "none" && parity != "even" && parity != "odd")
            {
                throw new ArgumentException("Parity must be none/even/odd.");
            }

            double spb = capture.SampleRateHz / baud;
            if (spb < 2.0)
            {
                throw new ArgumentException("Baud " + baud
                    + " needs at least 2 samples per bit at the capture rate (got "
                    + spb.ToString("F2", System.Globalization.CultureInfo.InvariantCulture) + ").");
            }
            // R105 (S17b-04, his V2 audit): the vote margin — floor(spb/4)
            // samples either side of each bit centre; 0 below 4 samples per
            // bit (no room to vote — the old single-sample shape stands).
            int voteD = (int)Math.Floor(spb / 4.0);

            int n = capture.SampleCount;
            int[] seams = LogicFilter.BuildSeamIndexArray(n, capture.SegmentLength,
                capture.SegmentOffset, capture.SegmentStarts);
            int seamIndex = 0;
            int segmentStart = 0;
            int segmentEnd = seams.Length > 0 ? seams[0] : n;
            bool hasParity = parity != "none";
            double frameSamples = (1 + dataBits + (hasParity ? 1 : 0) + stopBits) * spb;
            long idleSamples = frameSamples >= n ? (long)n + 1 : (long)Math.Ceiling(frameSamples);
            bool waitingForIdle = false;
            var items = new List<UartByte>();

            int s = 1;
            // R698 (LA storage audit M6). Consecutive idle-high samples ending
            // at s-1, carried by this forward walk so the idle precondition
            // is not re-verified from scratch at every start candidate.
            //
            // ON THE SIZE OF THIS. The audit rates M6 super-linear --
            // O(candidates x idleSamples), "~3e8 bounds-checked method calls
            // -- minutes, per window, per pass". That is not reachable, and
            // the reason is in the audit's own sentence: ObservedIdleBefore
            // "exits on the first non-idle sample". One candidate therefore
            // costs min(idleSamples, the high run immediately before it), and
            // those high runs are DISJOINT, so they sum to at most n. The old
            // scan was already O(n). The stated reproduction does not fit
            // either: 1 000 candidates each preceded by 333 334 idle samples
            // needs 333 334 000 samples, 318x the 1 Mi window named.
            //
            // Measured in C at -O2, best of three, Level() reads counted:
            //   n=1 048 576 idle=333 334   2.34 M -> 2.10 M reads, 1.25 -> 0.97 ms
            //   n=2 000 000 idle=333 334   5.11 M -> 4.00 M reads, 2.43 -> 1.86 ms
            //   n=5 000 000 idle=1 042    13.71 M -> 9.95 M reads, 16.6 -> 12.2 ms
            // So this is a 1.3-1.4x constant factor, not a complexity class.
            // It is worth making only because it is also strictly cheaper:
            // the walk does the same scan when it must and skips it when the
            // running count already knows the answer.
            //
            // -1 means UNKNOWN, and that distinction is the correctness
            // argument. The audit's suggested patch (S11.8) increments a
            // counter at the top of the loop, which is sound only if the walk
            // advances one sample at a time. It does not: there are SIX jump
            // sites -- the seam, four incomplete-frame exits to segmentEnd,
            // and `resume` after a decoded frame -- and the samples a jump
            // skips are never examined. A counter carried across a jump
            // claims idle that was never observed, and because waitingForIdle
            // stays true when a frame decodes with a BAD stop bit, the stale
            // value is then used to admit a start the idle law forbids.
            //
            // The recompute calls ObservedIdleBefore rather than counting
            // backwards, on purpose: that predicate scans FORWARD from
            // start-idleSamples and exits at the first non-idle sample, so a
            // candidate preceded by a short idle run costs one read where a
            // backward count would cost the whole run. Seeding idleRun with a
            // saturated value afterwards is sound because the seed never
            // survives -- a refused candidate does s++ onto the sample that
            // is low by definition, resetting the count to 0 next iteration,
            // and an accepted one jumps and invalidates.
            long idleRun = -1;
            while (s < n)
            {
                if (s >= segmentEnd)
                {
                    segmentStart = segmentEnd;
                    seamIndex++;
                    segmentEnd = seamIndex < seams.Length ? seams[seamIndex] : n;
                    waitingForIdle = requireIdleAfterGap;
                    // The samples on opposite sides of the gap are not an
                    // observed edge; scan from within the new segment.
                    s = segmentStart + 1;
                    idleRun = -1;
                    continue;
                }
                bool prevIdle = capture.Level(lane, s - 1) == 1;
                if (idleRun >= 0) idleRun = prevIdle ? idleRun + 1 : 0;
                // A start candidate is a 1 -> 0 transition (idle-high line).
                if (!prevIdle || capture.Level(lane, s) != 0)
                {
                    s++;
                    continue;
                }
                int start = s;
                if (waitingForIdle)
                {
                    bool idleOk;
                    if (idleRun >= 0)
                    {
                        idleOk = idleRun >= idleSamples;
                    }
                    else
                    {
                        idleOk = ObservedIdleBefore(capture, lane, start,
                                                    segmentStart, idleSamples);
                        idleRun = idleOk ? idleSamples : 0;
                    }
                    if (!idleOk)
                    {
                        s++;
                        continue;
                    }
                }

                // Centre of the start bit; if it is high this was a glitch.
                long centre = (long)Math.Floor(start + 0.5 * spb + 0.5);
                // R713 (B/M-2): the start bit's own centre is past the end of
                // this segment. The frame is refused -- rightly -- and now it
                // is also COUNTED, anchored at its start bit.
                if (centre >= segmentEnd)
                {
                    if (owner == null || owner.CountsSample(start)) drops.Note(start);
                    s = segmentEnd; idleRun = -1; continue;
                }
                if (SampleBit(capture, lane, centre, voteD, segmentStart, segmentEnd) != 0)
                {
                    s++;
                    continue;
                }

                int value = 0;
                bool incomplete = false;
                for (int k = 0; k < dataBits; k++)
                {
                    long idx = (long)Math.Floor(start + (1.5 + k) * spb + 0.5);
                    if (idx >= segmentEnd) { incomplete = true; break; }
                    if (SampleBit(capture, lane, idx, voteD, segmentStart, segmentEnd) == 1) value |= 1 << k;
                }
                if (incomplete)
                {
                    // R713 (B/M-2): a DATA bit would have to be sampled past
                    // the segment end. This is the report's :271.
                    if (owner == null || owner.CountsSample(start)) drops.Note(start);
                    s = segmentEnd; idleRun = -1; continue;
                }

                int parityBit = -1;
                if (hasParity)
                {
                    long pidx = (long)Math.Floor(start + (1.5 + dataBits) * spb + 0.5);
                    if (pidx >= segmentEnd)
                    {
                        // R713 (B/M-2): the PARITY bit falls past the end.
                        if (owner == null || owner.CountsSample(start)) drops.Note(start);
                        s = segmentEnd; idleRun = -1; continue;
                    }
                    parityBit = SampleBit(capture, lane, pidx, voteD, segmentStart, segmentEnd);
                }

                double baseOffset = 1.5 + dataBits + (hasParity ? 1 : 0);
                bool stopHigh = true;
                bool allStopsLow = true;
                bool stopComplete = true;
                for (int j = 0; j < stopBits; j++)
                {
                    long sidx = (long)Math.Floor(start + (baseOffset + j) * spb + 0.5);
                    if (sidx >= segmentEnd) { stopComplete = false; break; }
                    int sbit = SampleBit(capture, lane, sidx, voteD, segmentStart, segmentEnd);
                    if (sbit != 1) stopHigh = false;
                    if (sbit == 1) allStopsLow = false;
                }
                if (!stopComplete)
                {
                    // R713 (B/M-2): the STOP centre falls past the end. This
                    // is the report's :290 -- the one whose tail a sibling
                    // window can re-frame into a phantom byte.
                    if (owner == null || owner.CountsSample(start)) drops.Note(start);
                    s = segmentEnd; idleRun = -1; continue;
                }

                double frameEnd = start
                    + (1 + dataBits + (hasParity ? 1 : 0) + stopBits) * spb;
                // R89 accepts the observed stop centre even when the
                // nominal end extends beyond the record. The same clipping
                // applies at a gap; the span cannot cross a discontinuity.
                if (frameEnd > segmentEnd) frameEnd = segmentEnd;

                int want = -1;
                if (hasParity)
                {
                    int ones = 0;
                    for (int k = 0; k < dataBits; k++)
                    {
                        if ((value & (1 << k)) != 0) ones++;
                    }
                    want = parity == "even" ? ones % 2 : 1 - ones % 2;
                }
                items.Add(new UartByte(value, start, frameEnd, stopHigh,
                    parityBit, want, allStopsLow));
                if (stopHigh) waitingForIdle = false;

                long resume;
                if (stopHigh)
                {
                    // F-05: search from the observed last stop centre + 1,
                    // and NEVER later than that. The old code jumped a full
                    // sample PAST Ceil(...) which, at fractional cells like
                    // spb ~= 2.2, skipped the first sample of a back-to-back
                    // start bit; the 1 -> 0 transition was never seen and
                    // every following frame decoded misaligned (the tail
                    // byte surfacing as a confident phantom). A start can
                    // legitimately land on any sample after the stop
                    // centre, so nothing may be skipped.
                    long stopCenterLast = (long)Math.Floor(start +
                        (baseOffset + stopBits - 1) * spb + 0.5);
                    resume = stopCenterLast + 1;
                }
                else
                {
                    resume = (long)Math.Floor(
                        start + (1 + dataBits + (hasParity ? 1 : 0)) * spb) + 1;
                }
                if (resume > segmentEnd) resume = segmentEnd;
                s = (int)resume;
                idleRun = -1;
            }
            return items;
        }

        /// <summary>A full frame time of observed idle-high immediately
        /// before a start candidate.
        ///
        /// <para>R698 (LA storage audit M6) left this exactly as it was and
        /// changed only how OFTEN it runs. It is the cheaper direction to
        /// scan -- forward from start-required, exiting at the first non-idle
        /// sample, so a candidate preceded by a short idle run costs one
        /// read. The walk now carries a running count and calls this only
        /// when a jump has made that count unknown.</para>
        /// </summary>
        private static bool ObservedIdleBefore(LogicCapture capture, int lane,
            int start, int segmentStart, long requiredSamples)
        {
            if ((long)start - segmentStart < requiredSamples) return false;
            int first = (int)(start - requiredSamples);
            for (int sample = first; sample < start; sample++)
            {
                if (capture.Level(lane, sample) != 1) return false;
            }
            return true;
        }

        /// <summary>Warn once per result when a UART-based protocol has
        /// missing samples. A later falling edge cannot by itself prove that
        /// the preceding line state was a real idle/stop bit.</summary>
        /// <summary>R713 (v2 audit B/M-2): say what was refused.
        ///
        /// <para>A COUNTED warning, because the quantity adds across merged
        /// decode windows -- and because each refusal is anchored at its
        /// start bit, the window that would have owned the byte is the only
        /// one that counts it.</para></summary>
        internal static void AddFrameDropWarning(DecoderResult result, int lane,
            UartFrameDrops drops)
        {
            if (result == null || drops == null || !drops.Any) return;
            result.AddCountedWarning(
                new string[]
                {
                    "UART D" + lane.ToString(CultureInfo.InvariantCulture) + ": ",
                    " frame(s) began inside the capture but needed a sample PAST the end "
                        + "of their segment (the record's end, or a gap), so they are not "
                        + "decoded and produce no row. Sampling across that boundary would "
                        + "invent a byte, so the refusal stands -- but the bytes are missing "
                        + "from this listing, and a decode window cut elsewhere can re-frame "
                        + "the same tail into a byte that IS shown. "
                        + "Widen the capture past the last frame, or compare the two windows "
                        + "before trusting a byte at a boundary."
                },
                new long[] { drops.Count });
        }

        internal static void AddDiscontinuityWarning(LogicCapture capture, DecoderResult result)
        {
            if (capture == null || result == null) return;
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            if (seams.Length == 0 || result.Warnings.Exists(delegate(string warning)
                { return warning.StartsWith("UART-based capture has discontinuities:", StringComparison.Ordinal); })) return;
            result.Warnings.Add("UART-based capture has discontinuities: sampling does not cross gaps. "
                + "After a gap UART/Modbus waits for a full frame time of observed idle-high; LIN uses "
                + "its observed BREAK. Partial frames or continuous traffic may be omitted; missing samples remain unknown.");
        }

        /// <summary>R646/B-7: say where an asynchronous bit boundary came
        /// from. A clocked protocol's guides are bounded by observed opposite
        /// clock edges (ObservedClockBitGuide) and are measurements. UART has
        /// no clock on the wire: its cells are laid out from the CONFIGURED
        /// baud starting at the observed falling start edge. That is a guide,
        /// not an observation, and the difference is the whole of B-7 -- but
        /// it is still not a span division: no cell is produced by cutting a
        /// word's duration into equal pieces.</summary>
        internal static void DeclareInferredBitCells(DecoderResult result)
        {
            if (result == null) return;
            if (result.Warnings.Exists(delegate(string warning)
                { return warning.StartsWith("Bit cell boundaries here are", StringComparison.Ordinal); })) return;
            result.Warnings.Add("Bit cell boundaries here are DERIVED from the configured baud "
                + "and the observed start edge, not measured from a clock line: they are guides. "
                + "No cell is produced by dividing a word's span.");
        }

        /// <summary>Add asynchronous UART start/data/parity/stop cells to
        /// the visualization stream. This is shared by UART, Modbus and LIN so
        /// their chart badges use the same byte extraction and bit timing.</summary>
        public static void AddBitAnnotations(LogicCapture capture, int lane, long baud,
            int dataBits, int stopBits, string parity, IList<UartByte> items,
            DecoderResult result)
        {
            if (capture == null || result == null || items == null || baud <= 0) return;
            AddBitAnnotationsAtSamplesPerBit(capture, lane, capture.SampleRateHz / baud,
                dataBits, stopBits, parity, items, result);
        }

        // LIN can measure a fractional cell width from its SYNC field. Do
        // not round that measurement to an integer baud for guide geometry.
        public static void AddBitAnnotationsAtSamplesPerBit(LogicCapture capture, int lane,
            double samplesPerBit, int dataBits, int stopBits, string parity,
            IList<UartByte> items, DecoderResult result)
        {
            if (capture == null || result == null || items == null || items.Count == 0 || !(samplesPerBit > 0)
                || double.IsNaN(samplesPerBit) || double.IsInfinity(samplesPerBit)) return;
            AddDiscontinuityWarning(capture, result);
            DeclareInferredBitCells(result);
            const int MaxBitAnnotations = 8192;
            double fs = capture.SampleRateHz;
            int voteD = (int)Math.Floor(samplesPerBit / 4.0);
            bool hasParity = parity != "none";
            int[] seams = LogicFilter.BuildSeamIndexArray(capture.SampleCount,
                capture.SegmentLength, capture.SegmentOffset, capture.SegmentStarts);
            for (int i = 0; i < items.Count && result.BitAnnotations.Count < MaxBitAnnotations; i++)
            {
                UartByte item = items[i];
                if (item.StartSample < 0 || item.StartSample >= capture.SampleCount) continue;
                int segmentStart, segmentEnd;
                LogicFilter.SegmentBoundsAt(capture.SampleCount, (int)item.StartSample, seams,
                    out segmentStart, out segmentEnd);
                double frameEnd = Math.Min(item.EndSample, segmentEnd);
                double start = item.StartSample;
                AddBitAnnotation(result, lane, start, start + samplesPerBit, "S=0", fs, frameEnd);
                for (int bit = 0; bit < dataBits; bit++)
                {
                    int value = (item.Value >> bit) & 1;
                    double cellStart = start + (1 + bit) * samplesPerBit;
                    AddBitAnnotation(result, lane, cellStart, cellStart + samplesPerBit,
                        "b" + bit.ToString(CultureInfo.InvariantCulture) + "="
                            + value.ToString(CultureInfo.InvariantCulture), fs, frameEnd);
                }
                double nextCell = start + (1 + dataBits) * samplesPerBit;
                if (hasParity)
                {
                    AddBitAnnotation(result, lane, nextCell, nextCell + samplesPerBit,
                        "P=" + item.ParityBit.ToString(CultureInfo.InvariantCulture), fs, frameEnd);
                    nextCell += samplesPerBit;
                }
                for (int stop = 0; stop < stopBits; stop++)
                {
                    double cellStart = nextCell + stop * samplesPerBit;
                    // Use exactly the extraction centre and vote for each stop
                    // bit; a single centre glitch must not contradict the row.
                    double stopOffset = 1.5 + dataBits + (hasParity ? 1 : 0) + stop;
                    long center = (long)Math.Floor(start + stopOffset * samplesPerBit + 0.5);
                    int stopValue = center >= segmentStart && center < segmentEnd
                        ? SampleBit(capture, lane, center, voteD, segmentStart, segmentEnd)
                        : (item.StopHigh ? 1 : 0);
                    AddBitAnnotation(result, lane, cellStart, cellStart + samplesPerBit,
                        "STOP" + (stop + 1).ToString(CultureInfo.InvariantCulture) + "="
                            + stopValue.ToString(CultureInfo.InvariantCulture), fs, frameEnd);
                }
            }
            if (result.BitAnnotations.Count >= MaxBitAnnotations
                && !result.Warnings.Exists(delegate(string warning)
                { return warning.IndexOf("UART bit-cell chart guides are capped", StringComparison.Ordinal) >= 0; }))
            {
                result.Warnings.Add("UART bit-cell chart guides are capped near the first "
                    + MaxBitAnnotations.ToString(CultureInfo.InvariantCulture)
                    + " per decoder result; later cells may be missing, even in Live. Decoded words are unaffected.");
            }
        }

        private static void AddBitAnnotation(DecoderResult result, int lane,
            double startSample, double endSample, string label, double fs, double frameEnd)
        {
            double clippedEnd = Math.Min(endSample, frameEnd);
            if (startSample < 0 || clippedEnd <= startSample) return;
            result.BitAnnotations.Add(new DecoderAnnotation(startSample / fs,
                clippedEnd / fs, lane, label, 1));
        }
    }
}
