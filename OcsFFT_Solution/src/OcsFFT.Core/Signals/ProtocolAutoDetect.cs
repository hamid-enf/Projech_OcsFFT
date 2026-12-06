// =====================================================================
// ENF OcsFFT — Core / Signals / ProtocolAutoDetect.cs
// ---------------------------------------------------------------------------
// R117 (Epoch 2.5, the A6 delta): smart recognition — look at a raw
// logic capture and GUESS what is on it, with per-guess confidence and
// a suggested decoder configuration. The user's answer to "which lane
// is what and what baud is this?" before any manual setup.
//
// Detection order matters and is part of the contract:
//   1. PWM   — one lane, periodic rising-to-rising periods (stable
//              within 8%), duty stable and inside (0.02, 0.98). A 50%
//              duty square wave reports here (clock-like) — documented,
//              not hidden. PWM claims its lane;
//   2. I2C   — a lane PAIR: SCL edge-dense and idling high, SDA edges
//              overwhelmingly on the LOW clock (data), with RARE
//              high-clock edges as start/stop framing (>= 1 each, and
//              framing <= 20% of SDA edges — the discriminator that
//              keeps unrelated synchronous lanes out);
//   3. SPI   — a clock lane (dense, near-uniform in-burst intervals)
//              plus a CS lane (low through bursts, high in the idle
//              gaps). Claims clock + CS + the data lanes that toggle on
//              clock edges. The CPOL/CPHA mode is NOT guessed in v1;
//   4. UART  — one lane, >= 4 edges, every edge-to-edge interval an
//              integer multiple of the SHORTEST interval (tolerance
//              25%). Lanes already claimed by PWM or SPI are SKIPPED —
//              a synchronous data lane is all-integer-multiples by
//              construction and would otherwise masquerade as UART.
//              Baud = fs / shortest interval, plus the nearest
//              standard baud within 3%.
//
// Every score is deterministic; nothing below the evidence gates is
// reported — an unrecognised capture returns an EMPTY list (never a
// fabricated guess).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>One ranked guess about a capture.</summary>
    public sealed class ProtocolGuess
    {
        /// <summary>"UART", "PWM", "I2C" or "SPI".</summary>
        public string Protocol;
        /// <summary>0..1 — the detector's evidence score.</summary>
        public double Confidence;
        /// <summary>One human line (invariant formatting).</summary>
        public string Summary = "";
        /// <summary>Suggested configuration keys (lane, baud, duty, ...).</summary>
        public Dictionary<string, object> Suggested = new Dictionary<string, object>();
    }

    public static class ProtocolAutoDetect
    {
        private static readonly long[] StandardBauds =
        {
            9600, 14400, 19200, 28800, 38400, 57600, 76800, 100000, 115200,
            230400, 250000, 460800, 500000, 921600, 1000000, 2000000
        };

        public static List<ProtocolGuess> Detect(LogicCapture capture)
        {
            return Detect(capture, null);
        }

        /// <summary>Detect only enabled lanes without changing the capture's
        /// words. A null mask enables all lanes; a short mask fails closed.</summary>
        public static List<ProtocolGuess> Detect(LogicCapture capture, bool[] laneMask)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            var guesses = new List<ProtocolGuess>();

            int lanes = capture.LaneCount;
            var edges = new EdgeList[lanes];
            var claimed = new bool[lanes];
            for (int lane = 0; lane < lanes; lane++)
            {
                bool enabled = laneMask == null || (lane < laneMask.Length && laneMask[lane]);
                if (!enabled)
                {
                    edges[lane] = new EdgeList(new long[0], new bool[0]);
                    claimed[lane] = true;
                    continue;
                }
                edges[lane] = LogicAnalyzer.Edges(capture, lane);
                ProtocolGuess pwm = ScorePwm(capture, lane, edges[lane]);
                if (pwm != null)
                {
                    guesses.Add(pwm);
                    claimed[lane] = true;
                }
            }

            for (int scl = 0; scl < lanes; scl++)
            {
                for (int sda = 0; sda < lanes; sda++)
                {
                    if (scl == sda) continue;
                    ProtocolGuess i2c = ScoreI2c(capture, scl, sda, edges[scl], edges[sda]);
                    if (i2c != null)
                    {
                        guesses.Add(i2c);
                        claimed[scl] = claimed[sda] = true;
                    }
                }
            }

            for (int clk = 0; clk < lanes; clk++)
            {
                ProtocolGuess spi = ScoreSpi(capture, clk, edges, lanes);
                if (spi == null) continue;
                guesses.Add(spi);
                claimed[clk] = true;   // the clock lane
                claimed[(int)spi.Suggested["cs-lane"]] = true;
                object data;
                if (spi.Suggested.TryGetValue("data-lanes", out data))
                {
                    foreach (int lane in (List<int>)data) claimed[lane] = true;
                }
            }

            for (int lane = 0; lane < lanes; lane++)
            {
                if (claimed[lane]) continue;
                ProtocolGuess uart = ScoreUart(capture, lane, edges[lane]);
                if (uart != null) guesses.Add(uart);
            }

            guesses.Sort(delegate(ProtocolGuess a, ProtocolGuess b)
            {
                int byConfidence = b.Confidence.CompareTo(a.Confidence);
                if (byConfidence != 0) return byConfidence;
                int byName = string.CompareOrdinal(a.Protocol, b.Protocol);
                if (byName != 0) return byName;
                return string.CompareOrdinal(a.Summary, b.Summary);
            });
            return guesses;
        }

        /// <summary>Convert the measured UART baud suggestion to the positive
        /// whole-number rate accepted by UartDecoder. ScoreUart stores its
        /// estimate as a double; callers must not assume it is already a long.</summary>
        public static bool TryGetSuggestedBaud(ProtocolGuess guess, out long baud)
        {
            baud = 0L;
            if (guess == null || guess.Protocol != "UART" || guess.Suggested == null)
                return false;
            object value;
            if (!guess.Suggested.TryGetValue("baud", out value) || value == null)
                return false;

            double candidate;
            if (value is double) candidate = (double)value;
            else if (value is float) candidate = (float)value;
            else if (value is long) candidate = (long)value;
            else if (value is int) candidate = (int)value;
            else return false;

            if (double.IsNaN(candidate) || double.IsInfinity(candidate)
                || candidate <= 0.0 || candidate >= (double)long.MaxValue)
                return false;
            double rounded = Math.Round(candidate, MidpointRounding.AwayFromZero);
            if (rounded < 1.0 || rounded >= (double)long.MaxValue) return false;
            baud = (long)rounded;
            return true;
        }

        // ------------------------------------------------------------------
        // PWM: periodic rising-to-rising periods, stable duty.
        // ------------------------------------------------------------------
        private static ProtocolGuess ScorePwm(LogicCapture capture, int lane, EdgeList edges)
        {
            var rising = new List<long>();
            for (int i = 0; i < edges.Count; i++)
            {
                if (edges.Rising[i]) rising.Add(edges.Indices[i]);
            }
            if (rising.Count < 4) return null;   // need >= 3 periods

            var periods = new long[rising.Count - 1];
            for (int i = 0; i < periods.Length; i++) periods[i] = rising[i + 1] - rising[i];
            double meanPeriod = Mean(periods);
            if (meanPeriod <= 0) return null;
            foreach (long period in periods)
            {
                if (Math.Abs(period - meanPeriod) > 0.08 * meanPeriod) return null;
            }

            // Duty per period: high samples between this rising and the next.
            double dutySum = 0;
            int dutyCount = 0;
            int edgeIndex = 0;
            for (int i = 0; i + 1 < rising.Count; i++)
            {
                while (edgeIndex < edges.Count
                    && (edges.Rising[edgeIndex] || edges.Indices[edgeIndex] <= rising[i]))
                {
                    edgeIndex++;
                }
                long nextRising = rising[i + 1];
                long nextFalling = edgeIndex < edges.Count && edges.Indices[edgeIndex] < nextRising
                    ? edges.Indices[edgeIndex]
                    : nextRising;   // high through the period
                dutySum += (double)(nextFalling - rising[i]) / (nextRising - rising[i]);
                dutyCount++;
            }
            double duty = dutySum / Math.Max(1, dutyCount);
            if (duty <= 0.02 || duty >= 0.98) return null;

            double frequency = capture.SampleRateHz / meanPeriod;
            return new ProtocolGuess
            {
                Protocol = "PWM",
                Confidence = 0.9,
                Summary = "PWM on D" + lane.ToString(CultureInfo.InvariantCulture) + ": "
                    + frequency.ToString("0.##", CultureInfo.InvariantCulture) + " Hz, duty "
                    + duty.ToString("0.##", CultureInfo.InvariantCulture)
                    + (Math.Abs(duty - 0.5) <= 0.01 ? " (50% — clock-like)" : ""),
                Suggested =
                {
                    { "lane", lane },
                    { "frequency-hz", frequency },
                    { "duty", duty }
                }
            };
        }

        // ------------------------------------------------------------------
        // I2C: SDA moves on the low clock; rare high-clock edges frame.
        // ------------------------------------------------------------------
        private static ProtocolGuess ScoreI2c(LogicCapture capture, int scl, int sda,
            EdgeList sclEdges, EdgeList sdaEdges)
        {
            if (sclEdges.Count < 9 || sdaEdges.Count < 2) return null;

            LaneStats sclStats = LogicAnalyzer.Statistics(capture, scl);
            if (sclStats.HighFraction < 0.4) return null;   // the I2C clock idles high
            if (sdaEdges.Count > sclEdges.Count + 2) return null;   // data cannot out-toggle the clock

            int dataOnLow = 0, startLike = 0, stopLike = 0;
            for (int i = 0; i < sdaEdges.Count; i++)
            {
                long index = sdaEdges.Indices[i];
                bool sclHigh = capture.Level(scl, (int)index) != 0;
                if (!sclHigh) dataOnLow++;
                else if (!sdaEdges.Rising[i]) startLike++;
                else stopLike++;
            }
            int total = sdaEdges.Count;
            double dataFraction = (double)dataOnLow / total;
            double framingFraction = (double)(startLike + stopLike) / total;
            if (dataFraction < 0.75) return null;   // data changes belong on the low clock
            if (startLike < 1 || stopLike < 1) return null;
            if (framingFraction > 0.2) return null;   // framing is rare, not the norm

            double confidence = Math.Min(1.0, dataFraction + 0.15);
            return new ProtocolGuess
            {
                Protocol = "I2C",
                Confidence = confidence,
                Summary = "I2C guess: SCL=D" + scl.ToString(CultureInfo.InvariantCulture)
                    + ", SDA=D" + sda.ToString(CultureInfo.InvariantCulture) + " ("
                    + startLike + " start-like, " + stopLike + " stop-like edges, "
                    + dataOnLow + "/" + total + " SDA edges on the low clock)",
                Suggested =
                {
                    { "scl-lane", scl },
                    { "sda-lane", sda }
                }
            };
        }

        // ------------------------------------------------------------------
        // SPI: a uniform-burst clock plus a CS that frames the bursts.
        // ------------------------------------------------------------------
        private static ProtocolGuess ScoreSpi(LogicCapture capture, int clk, EdgeList[] edges, int lanes)
        {
            EdgeList clock = edges[clk];
            if (clock.Count < 8) return null;

            // In-burst intervals: the small ones; their median is the bit rate.
            var intervals = new List<long>();
            for (int i = 1; i < clock.Count; i++)
            {
                intervals.Add(clock.Indices[i] - clock.Indices[i - 1]);
            }
            long median = Median(intervals);
            if (median < 1) return null;
            long burstGap = 4 * median;

            var inBurst = new List<long>();
            foreach (long interval in intervals)
            {
                if (interval >= 1 && interval <= burstGap) inBurst.Add(interval);
            }
            if (inBurst.Count < 8) return null;
            long bitMedian = Median(inBurst);
            int uniform = 0;
            foreach (long interval in inBurst)
            {
                if (Math.Abs(interval - bitMedian) <= 0.15 * bitMedian) uniform++;
            }
            if ((double)uniform / inBurst.Count < 0.9) return null;

            // Burst windows on the clock lane.
            var burstStarts = new List<long>();
            var burstEnds = new List<long>();
            long runStart = clock.Indices[0];
            for (int i = 1; i < clock.Count; i++)
            {
                if (clock.Indices[i] - clock.Indices[i - 1] > burstGap)
                {
                    burstStarts.Add(runStart);
                    burstEnds.Add(clock.Indices[i - 1]);
                    runStart = clock.Indices[i];
                }
            }
            burstStarts.Add(runStart);
            burstEnds.Add(clock.Indices[clock.Count - 1]);
            int burstCount = burstStarts.Count;

            // CS candidate: low through bursts, high through idle gaps.
            int bestCs = -1;
            double bestCsScore = 0;
            for (int candidate = 0; candidate < lanes; candidate++)
            {
                if (candidate == clk) continue;
                EdgeList candidateEdges = edges[candidate];
                if (candidateEdges.Count == 0) continue;
                int checks = 0, passed = 0;
                for (int b = 0; b < burstCount; b++)
                {
                    if (capture.Level(candidate, (int)burstStarts[b]) == 0
                        && capture.Level(candidate, (int)burstEnds[b]) == 0)
                    {
                        passed++;
                    }
                    checks++;
                    if (b + 1 < burstCount)
                    {
                        long mid = (burstEnds[b] + burstStarts[b + 1]) / 2;
                        if (capture.Level(candidate, (int)mid) != 0) passed++;
                        checks++;
                    }
                }
                if (checks == 0) continue;
                double score = (double)passed / checks;
                if (score > bestCsScore)
                {
                    bestCsScore = score;
                    bestCs = candidate;
                }
            }
            if (bestCs < 0 || bestCsScore < 0.9) return null;
            // A real CS is STABLE inside its burst: no edges strictly
            // between the burst's first and last clock edge. (This is what
            // keeps a busy I2C SDA — which toggles through the whole
            // transfer — from masquerading as a single-burst chip select.)
            for (int b = 0; b < burstCount; b++)
            {
                for (int e = 0; e < edges[bestCs].Count; e++)
                {
                    long index = edges[bestCs].Indices[e];
                    if (index > burstStarts[b] && index < burstEnds[b]) return null;
                }
            }

            // Data lanes: every edge sits on (±1 sample of) a clock edge.
            var dataLanes = new List<int>();
            for (int candidate = 0; candidate < lanes; candidate++)
            {
                if (candidate == clk || candidate == bestCs) continue;
                EdgeList candidateEdges = edges[candidate];
                if (candidateEdges.Count == 0) continue;
                int onClock = 0;
                foreach (long index in candidateEdges.Indices)
                {
                    if (NearAnyEdge(clock.Indices, index, 1)) onClock++;
                }
                if ((double)onClock / candidateEdges.Count >= 0.9) dataLanes.Add(candidate);
            }

            double confidence = 0.75;
            if (dataLanes.Count > 0) confidence += 0.15;
            if (burstCount >= 2) confidence += 0.1;

            var suggested = new Dictionary<string, object>
            {
                { "clk-lane", clk },
                { "cs-lane", bestCs }
            };
            if (dataLanes.Count > 0) suggested["data-lanes"] = dataLanes;

            return new ProtocolGuess
            {
                Protocol = "SPI",
                Confidence = confidence,
                Summary = "SPI guess: CLK=D" + clk.ToString(CultureInfo.InvariantCulture)
                    + ", CS=D" + bestCs.ToString(CultureInfo.InvariantCulture)
                    + (dataLanes.Count > 0
                        ? ", data on D" + Join(dataLanes)
                        : "")
                    + " (" + burstCount + " burst(s), mode not guessed in v1)",
                Suggested = suggested
            };
        }

        // ------------------------------------------------------------------
        // UART: every interval an integer multiple of the shortest one.
        // ------------------------------------------------------------------
        private static ProtocolGuess ScoreUart(LogicCapture capture, int lane, EdgeList edges)
        {
            if (edges.Count < 4) return null;
            long shortest = long.MaxValue;
            for (int i = 1; i < edges.Count; i++)
            {
                long interval = edges.Indices[i] - edges.Indices[i - 1];
                if (interval < shortest) shortest = interval;
            }
            if (shortest < 2) return null;   // the decoder needs >= 2 samples per bit

            int intervals = edges.Count - 1;
            int coherent = 0;
            for (int i = 1; i < edges.Count; i++)
            {
                long interval = edges.Indices[i] - edges.Indices[i - 1];
                long multiples = (long)Math.Round((double)interval / shortest);
                if (multiples < 1) multiples = 1;
                if (Math.Abs(interval - multiples * shortest) <= 0.25 * shortest) coherent++;
            }
            double ratio = (double)coherent / intervals;
            if (ratio < 0.9) return null;

            double baud = capture.SampleRateHz / shortest;
            long? standard = NearestStandardBaud(baud);
            return new ProtocolGuess
            {
                Protocol = "UART",
                Confidence = ratio,
                Summary = "UART on D" + lane.ToString(CultureInfo.InvariantCulture) + ": ~"
                    + baud.ToString("0.##", CultureInfo.InvariantCulture) + " baud"
                    + (standard.HasValue
                        ? " (nearest standard "
                          + standard.Value.ToString(CultureInfo.InvariantCulture) + ")"
                        : "")
                    + ", " + coherent + "/" + intervals + " intervals coherent",
                Suggested =
                {
                    { "lane", lane },
                    { "baud", baud },
                    { "standard-baud", (object)standard ?? (object)"" }
                }
            };
        }

        // ------------------------------------------------------------------
        // helpers
        // ------------------------------------------------------------------
        private static double Mean(long[] values)
        {
            double sum = 0;
            foreach (long value in values) sum += value;
            return sum / values.Length;
        }

        private static long Median(List<long> values)
        {
            var sorted = new List<long>(values);
            sorted.Sort();
            return sorted[sorted.Count / 2];
        }

        private static long? NearestStandardBaud(double baud)
        {
            long? best = null;
            double bestDistance = double.MaxValue;
            foreach (long standard in StandardBauds)
            {
                double distance = Math.Abs(standard - baud) / baud;
                if (distance < bestDistance)
                {
                    bestDistance = distance;
                    best = standard;
                }
            }
            return bestDistance <= 0.03 ? best : null;
        }

        private static bool NearAnyEdge(long[] indices, long sample, long tolerance)
        {
            int low = 0, high = indices.Length - 1;
            while (low <= high)
            {
                int mid = (low + high) / 2;
                if (indices[mid] < sample - tolerance) low = mid + 1;
                else if (indices[mid] > sample + tolerance) high = mid - 1;
                else return true;
            }
            return false;
        }

        private static string Join(List<int> values)
        {
            var text = new List<string>();
            foreach (int value in values)
            {
                text.Add(value.ToString(CultureInfo.InvariantCulture));
            }
            return string.Join("/", text.ToArray());
        }
    }
}
