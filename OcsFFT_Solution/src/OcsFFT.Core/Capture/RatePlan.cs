// =====================================================================
// ENF OcsFFT — Core / Capture / RatePlan.cs
// ---------------------------------------------------------------------------
// R654 (F3 + F4): the two halves of "the sample rate is a decision, not
// a number typed into a box".
//
// F4 — THE RATE EPOCH. The capture side already carried a finite rate
// per frame and a change counter; what it never carried was an IDENTITY
// for the rate in force. Without one, every consumer that holds samples
// across a rate change has to guess, and all of them guess the same
// wrong way: seconds = samples / currentRate. That is only true when the
// rate never moved. A record that was taken at 48 kS/s for one second
// and 480 kS/s for the next is 2 s long; divide by either rate and the
// answer is wrong by a factor of ten, silently, on every cursor,
// measurement and export that reads it.
//
//     RateEpochLog log = new RateEpochLog(48000, 0);
//     log.Advance(480000, 48000);        // the boundary IS a sample index
//     log.SpansBoundary(40000, 60000);   // true -> do not measure across it
//     log.SecondsBetween(0, 96000);      // 1.1 s, integrated per epoch
//
// Re-applying the SAME rate does not advance the epoch: a false boundary
// is as damaging as a missing one, because the honest reaction to a
// boundary is to refuse to measure across it.
//
// F3 — THE RATE CHOICE. Picking a rate by hand is picking an
// oversampling factor by hand, and the two ways to get it wrong are not
// symmetric: too low aliases (the display lies and nothing says so), too
// high just costs link budget and record depth. So the chooser targets
// 20 points per period, refuses to pretend below 10, and NAMES the case
// where the board's ceiling cannot reach the signal instead of returning
// a number that looks like a decision.
//
// The dither guard is the part that makes it usable live: a measured
// reference frequency wanders, and a chooser without memory would walk
// the rate up and down the ladder forever, restarting the stream each
// time (F4's own epoch law makes each of those restarts a visible
// boundary). A rate that is already good enough is kept.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>One rate regime: the rate, the epoch that names it, and
    /// the absolute sample index where it took effect.</summary>
    public struct RateMark
    {
        public long Epoch;
        public double RateHz;
        public long FirstSample;
    }

    /// <summary>The rate's identity across a session. Append-only: epochs
    /// are handed out in order and never reused, so a consumer can cache
    /// "I last saw epoch 7" and detect a change without comparing
    /// floating-point rates.</summary>
    public sealed class RateEpochLog
    {
        private readonly List<RateMark> _marks = new List<RateMark>();
        private long _next;

        public RateEpochLog(double rateHz, long firstSample)
        {
            if (double.IsNaN(rateHz) || double.IsInfinity(rateHz) || rateHz <= 0)
            {
                throw new ArgumentException("The sample rate must be positive and finite.");
            }
            RateMark m = new RateMark();
            m.Epoch = _next++;
            m.RateHz = rateHz;
            m.FirstSample = firstSample;
            _marks.Add(m);
        }

        /// <summary>The epoch in force for the newest samples.</summary>
        public long Epoch { get { return _marks[_marks.Count - 1].Epoch; } }

        /// <summary>The rate in force for the newest samples.</summary>
        public double RateHz { get { return _marks[_marks.Count - 1].RateHz; } }

        /// <summary>The starting sample index of the epoch currently in force.</summary>
        public long LastFirstSample { get { return _marks[_marks.Count - 1].FirstSample; } }

        /// <summary>How many regimes this session has seen.</summary>
        public int MarkCount { get { return _marks.Count; } }

        /// <summary>Record a rate change taking effect at
        /// <paramref name="firstSample"/>. Returns the epoch now in force.
        /// Re-applying the rate already in force is a no-op and does NOT
        /// mint a boundary.</summary>
        public long Advance(double rateHz, long firstSample)
        {
            if (double.IsNaN(rateHz) || double.IsInfinity(rateHz) || rateHz <= 0)
            {
                throw new ArgumentException("The sample rate must be positive and finite.");
            }
            RateMark last = _marks[_marks.Count - 1];
            if (rateHz == last.RateHz) return last.Epoch;
            if (firstSample < last.FirstSample)
            {
                throw new ArgumentException("A rate change cannot take effect before the epoch in force.");
            }
            RateMark m = new RateMark();
            m.Epoch = _next++;
            m.RateHz = rateHz;
            m.FirstSample = firstSample;
            _marks.Add(m);
            return m.Epoch;
        }

        /// <summary>The rate that produced a given absolute sample.</summary>
        public double RateAt(long sample)
        {
            for (int i = _marks.Count - 1; i >= 0; i--)
            {
                if (sample >= _marks[i].FirstSample) return _marks[i].RateHz;
            }
            return _marks[0].RateHz;
        }

        /// <summary>The epoch that produced a given absolute sample.</summary>
        public long EpochAt(long sample)
        {
            for (int i = _marks.Count - 1; i >= 0; i--)
            {
                if (sample >= _marks[i].FirstSample) return _marks[i].Epoch;
            }
            return _marks[0].Epoch;
        }

        /// <summary>True when [first, last] is not all one rate. A window
        /// that spans a boundary has no single time base: the honest
        /// answers are to split it or to refuse, never to average.</summary>
        public bool SpansBoundary(long first, long last)
        {
            if (last < first) return false;
            return EpochAt(first) != EpochAt(last);
        }

        /// <summary>The first sample of the newer regime inside
        /// [first, last], or -1 when the span is one regime. This is the
        /// seam a renderer should draw and a measurement should stop
        /// at.</summary>
        public long BoundaryBetween(long first, long last)
        {
            if (last < first) return -1;
            for (int i = 0; i < _marks.Count; i++)
            {
                long at = _marks[i].FirstSample;
                if (i == 0) continue;
                if (at > first && at <= last) return at;
            }
            return -1;
        }

        /// <summary>Elapsed seconds from sample <paramref name="a"/> to
        /// sample <paramref name="b"/>, integrated regime by regime. This
        /// is the whole point of the epoch: samples / rate is only true
        /// inside one regime.</summary>
        public double SecondsBetween(long a, long b)
        {
            if (b < a) { long t = a; a = b; b = t; }
            double total = 0;
            long cursor = a;
            while (cursor < b)
            {
                double rate = RateAt(cursor);
                long nextBoundary = b;
                for (int i = 0; i < _marks.Count; i++)
                {
                    long at = _marks[i].FirstSample;
                    if (at > cursor && at < nextBoundary) nextBoundary = at;
                }
                total += (nextBoundary - cursor) / rate;
                cursor = nextBoundary;
            }
            return total;
        }
    }

    /// <summary>What a rate choice would be, and what it costs.</summary>
    public sealed class RateChoice
    {
        /// <summary>The chosen rate (a ladder member).</summary>
        public double RateHz;

        /// <summary>Index into the ladder handed in (-1 = no usable
        /// ladder).</summary>
        public int LadderIndex = -1;

        /// <summary>What the choice buys: samples per period of the
        /// reference frequency.</summary>
        public double PointsPerPeriod = double.NaN;

        /// <summary>The board/link ceiling, not the signal, decided
        /// this.</summary>
        public bool CeilingLimited;

        /// <summary>The choice cannot resolve the reference frequency's
        /// SHAPE (below the ten-point floor) though it still samples
        /// above Nyquist.</summary>
        public bool ShapeStarved;

        /// <summary>At or below Nyquist: the displayed frequency will be
        /// an alias and nothing downstream can detect it.</summary>
        public bool AliasCertain;

        /// <summary>The rate already in force was kept (the dither
        /// guard) — no epoch, no restart, no seam.</summary>
        public bool Unchanged;

        public string Reason = "";
    }

    /// <summary>The rate chooser: a reference frequency and a ceiling in,
    /// a ladder member out, with the cost named.</summary>
    public static class RatePlan
    {
        /// <summary>Points per period a choice aims for. Twenty resolves
        /// an edge and a shape; it is the bench habit, not a theorem.</summary>
        public const double TargetPointsPerPeriod = 20.0;

        /// <summary>Below ten points per period the trace is a polygon
        /// with the right frequency — honest about period, dishonest
        /// about shape. The chooser says so rather than hiding it.</summary>
        public const double MinPointsPerPeriod = 10.0;

        /// <summary>P3-02 (2026-11-27, 3ch): LinkBudgetPerChannel = LinkBudgetBps / bytesPerSample / nch.
        /// The caller (OscilloscopeWindow) computes ceilingHz = min(SiliconCeiling(3M/6M), LinkBudgetPerChannel) so 3ch at 3M correctly refuses at 6.2 MB/s measured though <10M theory.
        /// </summary>
        /// <summary>How far above the target a rate may already be and
        /// still be kept rather than re-chosen. One ladder step of slack
        /// is what stops a wandering measurement from walking the rate.</summary>
        public const double KeepFactor = 4.0;

        public static RateChoice Suggest(double referenceHz, double[] ladder,
            double ceilingHz, double currentRateHz)
        {
            RateChoice c = new RateChoice();
            if (ladder == null || ladder.Length == 0)
            {
                c.Reason = "Rate: no ladder to choose from.";
                return c;
            }
            if (double.IsNaN(referenceHz) || double.IsInfinity(referenceHz) || referenceHz <= 0)
            {
                c.Reason = "Rate: no reference frequency — the rate is left where you put it.";
                c.RateHz = currentRateHz;
                c.Unchanged = true;
                c.LadderIndex = IndexOf(ladder, currentRateHz);
                return c;
            }

            double want = TargetPointsPerPeriod * referenceHz;
            bool haveCeiling = !double.IsNaN(ceilingHz) && !double.IsInfinity(ceilingHz) && ceilingHz > 0;

            // The smallest ladder member that reaches the target and stays
            // under the ceiling. Smallest, not largest: a rate above the
            // need buys nothing and spends link budget and record depth.
            int pick = -1;
            for (int k = 0; k < ladder.Length; k++)
            {
                double r = ladder[k];
                if (double.IsNaN(r) || double.IsInfinity(r) || r <= 0) continue;
                if (haveCeiling && r > ceilingHz) continue;
                if (r >= want) { pick = k; break; }
            }
            if (pick < 0)
            {
                // Nothing reaches the target under the ceiling: take the
                // fastest rate allowed and name the limit.
                for (int k = ladder.Length - 1; k >= 0; k--)
                {
                    double r = ladder[k];
                    if (double.IsNaN(r) || double.IsInfinity(r) || r <= 0) continue;
                    if (haveCeiling && r > ceilingHz) continue;
                    pick = k;
                    break;
                }
                c.CeilingLimited = true;
            }
            if (pick < 0)
            {
                c.Reason = "Rate: every ladder step is above the link ceiling of "
                    + ceilingHz.ToString("0.###",
                        System.Globalization.CultureInfo.InvariantCulture) + " S/s.";
                return c;
            }

            c.LadderIndex = pick;
            c.RateHz = ladder[pick];
            c.PointsPerPeriod = c.RateHz / referenceHz;
            c.ShapeStarved = c.PointsPerPeriod < MinPointsPerPeriod;
            c.AliasCertain = c.PointsPerPeriod <= 2.0;

            // The dither guard: a rate already in force that reaches the
            // target and is not wastefully far above it is KEPT, because
            // changing it costs a stream restart and an epoch boundary.
            if (!double.IsNaN(currentRateHz) && !double.IsInfinity(currentRateHz)
                && currentRateHz > 0)
            {
                double currentPoints = currentRateHz / referenceHz;
                bool goodEnough = currentPoints >= TargetPointsPerPeriod
                    && currentPoints <= TargetPointsPerPeriod * KeepFactor;
                bool allowed = !haveCeiling || currentRateHz <= ceilingHz;
                if (goodEnough && allowed)
                {
                    c.Unchanged = true;
                    c.RateHz = currentRateHz;
                    c.LadderIndex = IndexOf(ladder, currentRateHz);
                    c.PointsPerPeriod = currentPoints;
                    c.ShapeStarved = false;
                    c.AliasCertain = false;
                    c.CeilingLimited = false;
                    c.Reason = "Rate kept at "
                        + Fmt(currentRateHz) + "S/s — already "
                        + currentPoints.ToString("0.#",
                            System.Globalization.CultureInfo.InvariantCulture)
                        + " points per period at " + Fmt(referenceHz)
                        + "Hz; changing it would restart the stream for nothing.";
                    return c;
                }
            }

            c.Reason = Describe(c, referenceHz, ceilingHz, haveCeiling);
            return c;
        }

        private static string Describe(RateChoice c, double referenceHz,
            double ceilingHz, bool haveCeiling)
        {
            string head = "Rate " + Fmt(c.RateHz) + "S/s for "
                + Fmt(referenceHz) + "Hz — "
                + c.PointsPerPeriod.ToString("0.#",
                    System.Globalization.CultureInfo.InvariantCulture)
                + " points per period";
            if (c.AliasCertain)
            {
                return head + ". AT OR BELOW NYQUIST: what you see will be an alias"
                    + (haveCeiling ? " and the link ceiling of " + Fmt(ceilingHz)
                        + "S/s cannot go higher." : ".");
            }
            if (c.ShapeStarved)
            {
                return head + ". The period is honest, the SHAPE is not"
                    + (c.CeilingLimited ? " — the link ceiling of " + Fmt(ceilingHz)
                        + "S/s is the limit." : ".");
            }
            return head + ".";
        }

        private static int IndexOf(double[] ladder, double rate)
        {
            for (int k = 0; k < ladder.Length; k++)
            {
                if (ladder[k] == rate) return k;
            }
            return -1;
        }

        private static string Fmt(double v)
        {
            if (double.IsNaN(v) || double.IsInfinity(v)) return "—";
            double a = Math.Abs(v);
            if (a >= 1e6) return (v / 1e6).ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture) + " M";
            if (a >= 1e3) return (v / 1e3).ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture) + " k";
            return v.ToString("0.###",
                System.Globalization.CultureInfo.InvariantCulture) + " ";
        }
    }
}
