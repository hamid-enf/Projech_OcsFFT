// =====================================================================
// ENF OcsFFT - Core / Signals / Decoders / UartBytes.cs
// ---------------------------------------------------------------------------
// R155 (Epoch 4.7): the SHARED UART byte engine. The UartDecoder (6.2)
// rendered its bytes straight into rows; Modbus RTU/ASCII (R155) need the
// BYTES with their sample spans to frame them. One extraction core now
// serves every serial-framed protocol - the one-truth rule: the bytes a
// protocol decoder frames are the SAME bytes the UART view shows.
//
// The algorithm is the shipped UartDecoder.DecodeLane verbatim (its
// mirror62-verified semantics, unchanged): start-candidate scan (a 1->0
// transition on the idle-high line), CENTRE-OF-BIT sampling, an optional
// parity bit, 1..2 stop bits, and the exact resume positions (after a
// clean frame: the frame end; after a framing error: one sample past the
// last data/parity bit). UartDecoder now formats its rows FROM these
// items - the existing UART tests are the byte-identical regression net.
//
// Honesty rules (unchanged):
//   * a frame whose bits run off the capture end is NOT invented -
//     extraction stops at the last complete frame;
//   * data-level problems are FLAGS on the items (StopHigh false = the
//     stop bit was low; ParityBit != WantParity = a parity mismatch) -
//     never thrown, never silently dropped;
//   * argument problems (bad baud/data/stop/parity) throw ArgumentException:
//     programmer error, checked by the callers before decoding.
// =====================================================================

using System;
using System.Collections.Generic;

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
        /// <summary>The sampled parity bit (-1 when no parity was configured).</summary>
        public readonly int ParityBit;
        /// <summary>The parity bit the config wants (-1 when none).</summary>
        public readonly int WantParity;

        public UartByte(int value, long startSample, double endSample,
            bool stopHigh, int parityBit, int wantParity)
        {
            Value = value;
            StartSample = startSample;
            EndSample = endSample;
            StopHigh = stopHigh;
            ParityBit = parityBit;
            WantParity = wantParity;
        }
    }

    /// <summary>The shared UART extraction core (the UartDecoder algorithm,
    /// item-based).</summary>
    public static class UartBytes
    {
        /// <summary>R105 (S17b-04, his V2 audit): a THREE-SAMPLE majority
        /// around a bit's centre — a single centre sample reads a glitch
        /// AT the centre as data. The centre wins a tie (it is the bit's
        /// canonical position); a voter outside the capture is skipped.
        /// At d = 0 (spb &lt; 4) this is exactly the old single-sample
        /// read.</summary>
        private static int SampleBit(LogicCapture capture, int lane, long centre, int d)
        {
            if (d <= 0)
            {
                return capture.Level(lane, (int)centre);
            }
            int ones = 0;
            int votes = 0;
            if (centre - d >= 0)
            {
                votes++;
                if (capture.Level(lane, (int)(centre - d)) == 1) ones++;
            }
            votes++;
            if (capture.Level(lane, (int)centre) == 1) ones++;
            if (centre + d < capture.SampleCount)
            {
                votes++;
                if (capture.Level(lane, (int)(centre + d)) == 1) ones++;
            }
            if (ones * 2 > votes) return 1;
            if (ones * 2 < votes) return 0;
            return capture.Level(lane, (int)centre);   // the tie breaks to the centre
        }

        /// <summary>Extract every UART frame on one lane as byte items.
        /// Data-level problems are flags on the items; incomplete frames
        /// (running off the capture end) are not invented.</summary>
        public static List<UartByte> Extract(LogicCapture capture, int lane,
            long baud, int dataBits, int stopBits, string parity)
        {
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
            bool hasParity = parity != "none";
            var items = new List<UartByte>();

            int s = 1;
            while (s < n)
            {
                // A start candidate is a 1 -> 0 transition (idle-high line).
                if (capture.Level(lane, s - 1) != 1 || capture.Level(lane, s) != 0)
                {
                    s++;
                    continue;
                }
                int start = s;

                // Centre of the start bit; if it is high this was a glitch.
                long centre = (long)Math.Floor(start + 0.5 * spb + 0.5);
                if (centre >= n) break;
                if (capture.Level(lane, (int)centre) != 0)
                {
                    s++;
                    continue;
                }

                int value = 0;
                bool incomplete = false;
                for (int k = 0; k < dataBits; k++)
                {
                    long idx = (long)Math.Floor(start + (1.5 + k) * spb + 0.5);
                    if (idx >= n) { incomplete = true; break; }
                    if (SampleBit(capture, lane, idx, voteD) == 1) value |= 1 << k;
                }
                if (incomplete) break;   // frame runs off the capture end

                int parityBit = -1;
                if (hasParity)
                {
                    long pidx = (long)Math.Floor(start + (1.5 + dataBits) * spb + 0.5);
                    if (pidx >= n) break;
                    parityBit = SampleBit(capture, lane, pidx, voteD);
                }

                double baseOffset = 1.5 + dataBits + (hasParity ? 1 : 0);
                bool stopHigh = true;
                bool stopComplete = true;
                for (int j = 0; j < stopBits; j++)
                {
                    long sidx = (long)Math.Floor(start + (baseOffset + j) * spb + 0.5);
                    if (sidx >= n) { stopComplete = false; break; }
                    if (SampleBit(capture, lane, sidx, voteD) != 1) stopHigh = false;
                }
                if (!stopComplete) break;

                double frameEnd = start
                    + (1 + dataBits + (hasParity ? 1 : 0) + stopBits) * spb;
                // R89: the guards verify bit CENTRES inside the capture, so a
                // fully verified frame can still nominally end half a bit
                // beyond the final sample - the declared span stays inside.
                if (frameEnd > n) frameEnd = n;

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
                    parityBit, want));

                long resume;
                if (stopHigh)
                {
                    resume = (long)Math.Floor(frameEnd);
                }
                else
                {
                    resume = (long)Math.Floor(
                        start + (1 + dataBits + (hasParity ? 1 : 0)) * spb) + 1;
                }
                if (resume > n) resume = n;
                s = (int)resume;
            }
            return items;
        }
    }
}
