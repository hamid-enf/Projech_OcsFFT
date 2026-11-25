// =====================================================================
// ENF OcsFFT — Core / Signals / DeepMeasure.cs
// ---------------------------------------------------------------------------
// Stage 4.6: per-cycle statistics over a whole block (PicoScore DeepMeasure
// pattern). One pass finds the cycle structure; every cycle reports its own
// frequency/period/duty/Vpp/mean/RMS plus rise and fall times.
//
// Semantics (documented + mirror-verified, see DeepMeasureTests):
//   * Mid level = (Vmin + Vmax)/2 over the ANALYZED block; crossings use
//     the EdgeTrigger rule (the level sample belongs to the HIGH side:
//     rising at i when s[i-1] < mid <= s[i], falling when s[i-1] >= mid >
//     s[i]). A sample exactly AT mid is high — so a symmetric triangle
//     measures duty 0.51, an honest half-sample asymmetry.
//   * Cycles = COMPLETE periods: consecutive rising crossings r_k..r_{k+1}
//     (the last rising crossing has no next one and forms no cycle).
//   * Duty: R149 (his duty-precision order — «دقت محاسبات دیوتی
//     سایکل در حد 3 رقم اعشار باشه»): the numerator refines BOTH
//     edges to their MID-level crossings by linear interpolation
//     (scanning back from each Schmitt stamp to its mid straddle;
//     a born-high epoch anchor sits at stamp - 0.5), over the same
//     integer period (r_{k+1} - r_k). The old law was the bare
//     integer ratio (f - r)/count — 2 % steps at 50 samples/period
//     and a persistent phase-lock bias no averaging could wash
//     out. The cycle bounds, period and frequency keep their
//     integer stamps (every existing golden rides them); on the
//     hard-step fixtures the refinements cancel exactly, so the
//     pinned 0.5/0.3 duties are bit-identical. Mirror:
//     tools/mirrors/mirror_r149_duty_precision.py.
//   * Rise/fall time = 10%..90% of the GLOBAL block amplitude, with linear
//     interpolation between the bracketing samples (the CursorMath rule).
//     The 10%/90% searches are BOUNDED: rise scans [previous falling, r]
//     back and [r, this falling] forward; fall mirrors. A cycle that never
//     reaches the global 10%/90% (e.g. a small cycle in a large-Vpp block)
//     reports NULL — honest, never a borrowed crossing from far away.
//   * Per-cycle Vmin/Vmax/Vpp/Mean/RMS are over [r_k, r_{k+1}).
//   * R65 (S7-04 — the seam's children): the optional epochBreaks name
//     the indices where a SEAM sits before the sample (a wire hole, a
//     grid rebase — the pair (i-1, i) is not time-adjacent). Each epoch
//     arms exactly like a block start (a born-high epoch marks its own
//     rising anchor, so the epoch's first cycle is measured, never
//     lost); a CYCLE never spans a break (the seam's stub period is
//     fabricated — consumed, never measured); the rise/fall searches
//     never borrow a level sample from the far side of one. A seam-free
//     block (null/empty breaks) is BIT-IDENTICAL to the two-argument
//     law — the goldens ride it.
// =====================================================================

using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Statistics of one complete cycle.</summary>
    public sealed class DeepCycle
    {
        /// <summary>Index of the cycle's rising mid-crossing.</summary>
        public int StartIndex;

        /// <summary>(r_{k+1} - r_k) / fs.</summary>
        public double PeriodSeconds;

        /// <summary>fs / (r_{k+1} - r_k).</summary>
        public double FrequencyHz;

        /// <summary>High-time fraction; null when no falling crossing exists inside the cycle.</summary>
        public double? Duty;

        /// <summary>Period from two observed linearly interpolated mid-level
        /// crossings; null when either edge is unobserved or unsafe to refine.
        /// PeriodSeconds above retains the historical integer-stamp contract.</summary>
        public double? RefinedPeriodSeconds;

        /// <summary>Frequency corresponding to RefinedPeriodSeconds, or null.</summary>
        public double? RefinedFrequencyHz;

        /// <summary>High-time fraction between observed interpolated mid-level
        /// crossings; null when the rising/falling edges are not all observed.
        /// This is an estimate, not evidence of a physical transition.</summary>
        public double? RefinedDuty;

        /// <summary>10%..90% rise time; null when the global 10%/90% was not reached (bounded search).</summary>
        public double? RiseSeconds;

        /// <summary>90%..10% fall time; null likewise.</summary>
        public double? FallSeconds;

        /// <summary>Minimum over the cycle window.</summary>
        public double Vmin;

        /// <summary>Maximum over the cycle window.</summary>
        public double Vmax;

        /// <summary>Vmax - Vmin over the cycle window.</summary>
        public double Vpp;

        /// <summary>Mean over the cycle window.</summary>
        public double Mean;

        /// <summary>RMS over the cycle window.</summary>
        public double Rms;
    }

    /// <summary>DeepMeasure result: global block stats + the per-cycle list.</summary>
    public sealed class DeepMeasureResult
    {
        /// <summary>Number of COMPLETE cycles found.</summary>
        public int CycleCount;
        /// <summary>Number of finite samples in the analyzed block.</summary>
        public int ValidSamples;
        /// <summary>Non-finite samples in the block. When nonzero, global
        /// moments cover finite samples only and no cycles are inferred.</summary>
        public int NonFiniteSamples;

        /// <summary>Global minimum over the analyzed block.</summary>
        public double Vmin;

        /// <summary>Global maximum over the analyzed block.</summary>
        public double Vmax;

        /// <summary>Global Vpp.</summary>
        public double Vpp;

        /// <summary>Global mean.</summary>
        public double Mean;

        /// <summary>Global RMS.</summary>
        public double Rms;

        /// <summary>R65 (S7-04): the seams the analysis REFUSED to cross —
        /// the caller's ledger, validated and named (0 for a seam-free
        /// block; the summary line carries it so a seamed answer never
        /// masquerades as a contiguous one).</summary>
        public int SeamCount;

        /// <summary>Per-cycle statistics (in time order).</summary>
        public List<DeepCycle> Cycles;
    }

    /// <summary>
    /// Per-cycle statistics over a whole block (DeepMeasure pattern).
    /// Pure function: no state, no callbacks.
    /// </summary>
    public static class DeepMeasure
    {
        /// <summary>Analyze a block of samples (volts) captured at
        /// sampleRateHz — the seam-free law (bit-identical to every
        /// golden; delegates with no breaks).</summary>
        public static DeepMeasureResult Analyze(double[] samples, double sampleRateHz)
        {
            return Analyze(samples, sampleRateHz, null);
        }

        // Preserve the existing finite-sample arithmetic. A non-finite item
        // represents missing/invalid data, not a time-adjacent crossing. Keep
        // finite-only moments labeled partial, and withhold all cycles rather
        // than sewing the two sides together. The caller's seam ledger is
        // validated separately before this function runs.
        private static bool SummarizeFiniteBlock(double[] samples, DeepMeasureResult result,
                                                 out double vmin, out double vmax)
        {
            vmin = double.PositiveInfinity;
            vmax = double.NegativeInfinity;
            double sum = 0, sumSquares = 0;
            int valid = 0;
            for (int i = 0; i < samples.Length; i++)
            {
                double v = samples[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < vmin) vmin = v;
                if (v > vmax) vmax = v;
                sum += v;
                sumSquares += v * v;
                valid++;
            }
            result.ValidSamples = valid;
            result.NonFiniteSamples = samples.Length - valid;
            if (valid == 0)
            {
                vmin = vmax = double.NaN;
                result.Vmin = result.Vmax = result.Vpp = result.Mean = result.Rms = double.NaN;
                return false;
            }
            result.Vmin = vmin;
            result.Vmax = vmax;
            result.Vpp = vmax - vmin;
            result.Mean = sum / valid;
            result.Rms = Math.Sqrt(sumSquares / valid);
            return result.NonFiniteSamples == 0;
        }

        /// <summary>R179: Per-cycle DeepMeasure analysis driven by explicit user
        /// ThresholdSet (Low / Mid / High, relative % or absolute V). When thresholds
        /// is null, delegates to the canonical 10%/50%/90% law.</summary>
        public static DeepMeasureResult AnalyzeWithThresholds(
            double[] samples, double sampleRateHz, ThresholdSet thresholds)
        {
            if (thresholds == null) return Analyze(samples, sampleRateHz, null);
            if (samples == null) throw new ArgumentNullException("samples");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");

            var result = new DeepMeasureResult { Cycles = new List<DeepCycle>() };
            int n = samples.Length;
            if (n == 0) return result;

            double vmin, vmax;
            if (!SummarizeFiniteBlock(samples, result, out vmin, out vmax)) return result;

            double lowLevel, mid, highLevel;
            thresholds.Levels(vmin, vmax, out lowLevel, out mid, out highLevel);
            if (!(highLevel > mid && mid > lowLevel)) return result;

            double spanHalf = Math.Min(mid - lowLevel, highLevel - mid);
            double band = Math.Min(0.05 * result.Vpp, 0.25 * spanHalf);
            if (band < 0.0) band = 0.0;

            var rising = new List<int>();
            var falling = new List<int>();
            bool upArmed, downArmed = false;
            if (samples[0] >= mid + band)
            {
                rising.Add(0);
                upArmed = false;
            }
            else
            {
                upArmed = true;
            }
            for (int i = 1; i < n; i++)
            {
                double s = samples[i];
                if (!upArmed)
                {
                    if (s < mid) upArmed = true;
                }
                else if (s >= mid + band)
                {
                    rising.Add(i);
                    upArmed = false;
                }
                if (!downArmed)
                {
                    if (s > mid) downArmed = true;
                }
                else if (s <= mid - band)
                {
                    falling.Add(i);
                    downArmed = false;
                }
            }
            if (rising.Count < 2) return result;

            int fallCursor = 0;
            int prevFalling = 0;
            for (int k = 0; k + 1 < rising.Count; k++)
            {
                int r = rising[k];
                int rnext = rising[k + 1];
                while (fallCursor < falling.Count && falling[fallCursor] <= r)
                {
                    prevFalling = falling[fallCursor];
                    fallCursor++;
                }
                int f = fallCursor < falling.Count && falling[fallCursor] < rnext
                    ? falling[fallCursor] : -1;

                double cmin = samples[r], cmax = samples[r];
                double csum = 0, csumSquares = 0;
                for (int i = r; i < rnext; i++)
                {
                    double v = samples[i];
                    if (v < cmin) cmin = v;
                    if (v > cmax) cmax = v;
                    csum += v;
                    csumSquares += v * v;
                }
                int count = rnext - r;
                var cycle = new DeepCycle
                {
                    StartIndex = r,
                    PeriodSeconds = count / sampleRateHz,
                    FrequencyHz = sampleRateHz / count,
                    Duty = f >= 0 ? DutyRefined(samples, r, f, mid, prevFalling, count, r == 0) : (double?)null,
                    Vmin = cmin,
                    Vmax = cmax,
                    Vpp = cmax - cmin,
                    Mean = csum / count,
                    Rms = Math.Sqrt(csumSquares / count)
                };

                int iLow = -1;
                for (int i = r; i >= prevFalling; i--)
                {
                    if (samples[i] <= lowLevel) { iLow = i; break; }
                }
                int forwardBound = f >= 0 ? f : rnext;
                int iHigh = -1;
                for (int i = r; i <= forwardBound && i < n; i++)
                {
                    if (samples[i] >= highLevel) { iHigh = i; break; }
                }
                if (iLow >= 0 && iHigh >= 0 && iLow + 1 <= rnext && iHigh > 0)
                {
                    double denomL = samples[iLow + 1] - samples[iLow];
                    double denomH = samples[iHigh] - samples[iHigh - 1];
                    double tLow = Math.Abs(denomL) > 1e-18 ? iLow + (lowLevel - samples[iLow]) / denomL : iLow;
                    double tHigh = Math.Abs(denomH) > 1e-18 ? (iHigh - 1) + (highLevel - samples[iHigh - 1]) / denomH : iHigh;
                    if (tHigh > tLow) cycle.RiseSeconds = (tHigh - tLow) / sampleRateHz;
                }

                if (f >= 0)
                {
                    int iHighF = -1;
                    for (int i = f; i >= r; i--)
                    {
                        if (samples[i] >= highLevel) { iHighF = i; break; }
                    }
                    int iLowF = -1;
                    for (int i = f; i <= rnext && i < n; i++)
                    {
                        if (samples[i] <= lowLevel) { iLowF = i; break; }
                    }
                    if (iHighF >= 0 && iLowF >= 0 && iHighF + 1 < n && iLowF > 0)
                    {
                        double denomHF = samples[iHighF + 1] - samples[iHighF];
                        double denomLF = samples[iLowF] - samples[iLowF - 1];
                        double tHighF = Math.Abs(denomHF) > 1e-18 ? iHighF + (highLevel - samples[iHighF]) / denomHF : iHighF;
                        double tLowF = Math.Abs(denomLF) > 1e-18 ? (iLowF - 1) + (lowLevel - samples[iLowF - 1]) / denomLF : iLowF;
                        if (tLowF > tHighF) cycle.FallSeconds = (tLowF - tHighF) / sampleRateHz;
                    }
                }
                AttachRefinedMidpoints(cycle, samples, r, f, rnext, mid,
                    sampleRateHz, Math.Max(prevFalling, 0));
                result.Cycles.Add(cycle);
            }
            result.CycleCount = result.Cycles.Count;
            return result;
        }

        /// <summary>R65 (S7-04): analyze with the SEAM LEDGER —
        /// epochBreaks names the indices where a new epoch begins (a
        /// wire hole or a grid rebase sits before that sample; the pair
        /// (i-1, i) is not time-adjacent). THE LAW: a crossing is never
        /// minted across a break (each epoch arms like a block start —
        /// a born-high epoch marks its own rising anchor), a CYCLE
        /// never spans one (the seam's stub period is fabricated —
        /// consumed, never measured), and the rise/fall searches never
        /// borrow a level sample from the far side of one. A seam-free
        /// block (null/empty breaks) is BIT-IDENTICAL to the
        /// two-argument law.</summary>
        public static DeepMeasureResult Analyze(double[] samples, double sampleRateHz, int[] epochBreaks)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");

            var result = new DeepMeasureResult { Cycles = new List<DeepCycle>() };
            int n = samples.Length;
            // R65: the breaks are the caller's ledger — validate BEFORE
            // touching the block. A break outside (0, n), unsorted or
            // duplicated is a bug in the LEDGER, never a measurement.
            if (epochBreaks != null && epochBreaks.Length > 0)
            {
                if (n == 0)
                {
                    throw new ArgumentException(
                        "Epoch breaks need a non-empty block.");
                }
                for (int bi = 0; bi < epochBreaks.Length; bi++)
                {
                    if (epochBreaks[bi] <= 0 || epochBreaks[bi] >= n
                        || (bi > 0 && epochBreaks[bi] <= epochBreaks[bi - 1]))
                    {
                        throw new ArgumentException(
                            "The epoch breaks must be strictly increasing and sit inside the block (0 < break < sample count).");
                    }
                }
            }
            result.SeamCount = epochBreaks == null ? 0 : epochBreaks.Length;
            if (n == 0) return result;

            // ---- global stats + mid/10%/90% levels --------------------------
            double vmin, vmax;
            if (!SummarizeFiniteBlock(samples, result, out vmin, out vmax)) return result;

            double mid = (vmin + vmax) / 2.0;
            double low10 = vmin + 0.1 * result.Vpp;
            double high90 = vmin + 0.9 * result.Vpp;

            // ---- mid-level crossings — S11-02 (the V2 audit's hysteresis
            // item): the LIVE engine's own law (R282x), arm at mid, stamp
            // at mid +/- 5% of Vpp. The raw midpoint rule fired on every
            // noise wiggle at the mid — a slow noisy signal minted dozens
            // of crossings per true edge and the cycle table read the
            // NOISE period. (The cycle bounds stay INTEGER sample indices
            // — the per-cycle slicing needs them; the live readout carries
            // the sub-sample stamps.) -------------------------------
            double band05 = 0.05 * result.Vpp;
            var rising = new List<int>();
            var falling = new List<int>();
            // R58 (the console-debt round): the loop used to start at i = 1
            // with a COLD arm — a block whose ONLY low sample before the
            // first rise is sample 0 (the 1-low-then-high square) lost its
            // first cycle (9 read as 8 on his bench). The live engine's
            // R282z law: ARMED AT REST, and a born-high block marks sample
            // 0 as its rising anchor.
            bool upArmed, downArmed = false;
            if (samples[0] >= mid + band05)
            {
                rising.Add(0);   // the born-high marker
                upArmed = false;
            }
            else
            {
                upArmed = true;  // armed at rest
            }
            int brkR65 = 0;   // R65: the monotone cursor over the (sorted) breaks
            for (int i = 1; i < n; i++)
            {
                // R65 (S7-04): a seam sits before this sample — the pair
                // (i-1, i) is NOT time-adjacent, so no crossing is minted
                // across it. The epoch arms exactly like a block start:
                // born-high marks its own rising anchor (the epoch's first
                // cycle is measurable, never lost), the rest arm at rest.
                if (epochBreaks != null && brkR65 < epochBreaks.Length && epochBreaks[brkR65] == i)
                {
                    brkR65++;
                    if (samples[i] >= mid + band05)
                    {
                        rising.Add(i);   // the epoch's own born-high marker
                        upArmed = false;
                    }
                    else
                    {
                        upArmed = true;  // armed at rest
                    }
                    downArmed = false;
                    continue;
                }
                double s = samples[i];
                if (!upArmed)
                {
                    if (s < mid) upArmed = true;
                }
                else if (s >= mid + band05)
                {
                    rising.Add(i);
                    upArmed = false;
                }
                if (!downArmed)
                {
                    if (s > mid) downArmed = true;
                }
                else if (s <= mid - band05)
                {
                    falling.Add(i);
                    downArmed = false;
                }
            }
            result.CycleCount = Math.Max(0, rising.Count - 1);
            if (rising.Count < 2) return result;

            // R282i (his CH2 hang — «روی چنل دو زمانی که میزنمش برنامه وای
            // میسته … هر بار بیشتر وای میسته»): the crossing searches used
            // to rescan the falling list FROM INDEX ZERO for EVERY cycle —
            // O(cycles x crossings). CH1's low frequency (dozens of cycles)
            // hid it; CH2's higher frequency turned it quadratic (his own
            // words: it scales with the frequency), and each press analyzed
            // a fuller rolling buffer — the progressive freeze, the crash.
            // The lists are sorted by construction; ONE monotone cursor
            // walks them in a single pass. The whole analysis is O(n + C).
            int fallCursor = 0;
            int prevFalling = 0;
            int brkCursorR65 = 0;   // R65: the cycle loop's own monotone cursor over the breaks
            for (int k = 0; k + 1 < rising.Count; k++)
            {
                int r = rising[k];
                int rnext = rising[k + 1];

                // R65 (S7-04): a cycle may not span a seam — r and rnext
                // must live in the SAME epoch. A break at rnext is the
                // epoch's first sample: the "period" up to it is fabricated
                // (the next true crossing sits somewhere past the seam).
                while (epochBreaks != null && brkCursorR65 < epochBreaks.Length
                       && epochBreaks[brkCursorR65] <= r)
                {
                    brkCursorR65++;
                }
                if (epochBreaks != null && brkCursorR65 < epochBreaks.Length
                    && epochBreaks[brkCursorR65] <= rnext)
                {
                    continue;   // the seam's stub — consumed, never measured
                }
                int epochStartR65 = brkCursorR65 > 0 ? epochBreaks[brkCursorR65 - 1] : 0;

                // advance the cursor past every falling <= r (equality is
                // impossible: an index is a rising OR a falling crossing,
                // never both) — prevFalling = the last falling before r.
                while (fallCursor < falling.Count && falling[fallCursor] <= r)
                {
                    prevFalling = falling[fallCursor];
                    fallCursor++;
                }
                // First falling crossing inside the cycle (guaranteed to exist
                // for a complete period, but kept honest: null duty if absent).
                int f = fallCursor < falling.Count && falling[fallCursor] < rnext
                    ? falling[fallCursor] : -1;

                // Per-cycle stats over [r, rnext).
                double cmin = samples[r], cmax = samples[r];
                double csum = 0, csumSquares = 0;
                for (int i = r; i < rnext; i++)
                {
                    double v = samples[i];
                    if (v < cmin) cmin = v;
                    if (v > cmax) cmax = v;
                    csum += v;
                    csumSquares += v * v;
                }
                int count = rnext - r;

                var cycle = new DeepCycle
                {
                    StartIndex = r,
                    PeriodSeconds = count / sampleRateHz,
                    FrequencyHz = sampleRateHz / count,
                    // R149: duty from the MID-refined edges (see the
                    // header). The stamps (period/frequency/slicing)
                    // keep the integer law; only the numerator is
                    // fractional. A born-high epoch anchor (r is the
                    // epoch's first sample) refines to stamp - 0.5 —
                    // the edge-share convention the mirror proved
                    // keeps every pinned fixture exact.
                    Duty = f >= 0 ? DutyRefined(samples, r, f, mid,
                        Math.Max(epochStartR65 - 1, prevFalling), count,
                        r == epochStartR65)
                        : (double?)null,
                    Vmin = cmin,
                    Vmax = cmax,
                    Vpp = cmax - cmin,
                    Mean = csum / count,
                    Rms = Math.Sqrt(csumSquares / count)
                };

                // ---- rise time: last <= low10 in [prevFalling, r], first
                //      >= high90 in [r, f] (or [r, rnext) when no falling) —
                //      linear interpolation on both brackets. (prevFalling
                //      rides the R282i cursor above — no per-cycle rescan.)
                //      R65 (S7-04): the backward search never crosses the
                //      epoch's own start — a level sample on the far side
                //      of a seam belongs to another epoch's waveform (the
                //      old law interpolated between two samples the gap
                //      tore apart and fabricated a rise time).
                int iLow = -1;
                for (int i = r; i >= Math.Max(prevFalling, epochStartR65); i--)
                {
                    if (samples[i] <= low10) { iLow = i; break; }
                }
                int forwardBound = f >= 0 ? f : rnext;
                int iHigh = -1;
                for (int i = r; i <= forwardBound && i < n; i++)
                {
                    if (samples[i] >= high90) { iHigh = i; break; }
                }
                if (iLow >= 0 && iHigh >= 0 && iLow + 1 <= rnext && iHigh > 0)
                {
                    double tLow = iLow + (low10 - samples[iLow]) / (samples[iLow + 1] - samples[iLow]);
                    double tHigh = (iHigh - 1)
                        + (high90 - samples[iHigh - 1]) / (samples[iHigh] - samples[iHigh - 1]);
                    if (tHigh > tLow) cycle.RiseSeconds = (tHigh - tLow) / sampleRateHz;
                }

                // ---- fall time: last >= high90 in [r, f], first <= low10 in
                //      [f, rnext] — mirrored interpolation.
                if (f >= 0)
                {
                    int iHighF = -1;
                    for (int i = f; i >= r; i--)
                    {
                        if (samples[i] >= high90) { iHighF = i; break; }
                    }
                    int iLowF = -1;
                    for (int i = f; i <= rnext && i < n; i++)
                    {
                        if (samples[i] <= low10) { iLowF = i; break; }
                    }
                    if (iHighF >= 0 && iLowF >= 0 && iHighF + 1 < n && iLowF > 0)
                    {
                        double tHighF = iHighF
                            + (high90 - samples[iHighF]) / (samples[iHighF + 1] - samples[iHighF]);
                        double tLowF = (iLowF - 1)
                            + (low10 - samples[iLowF - 1]) / (samples[iLowF] - samples[iLowF - 1]);
                        if (tLowF > tHighF) cycle.FallSeconds = (tLowF - tHighF) / sampleRateHz;
                    }
                }

                AttachRefinedMidpoints(cycle, samples, r, f, rnext, mid,
                    sampleRateHz, Math.Max(prevFalling, epochStartR65));
                result.Cycles.Add(cycle);
            }

            // R75 (his bench — the console debt, round two): the count
            // must name the MEASURED cycles. It was set from
            // rising.Count - 1 BEFORE the loop and never corrected —
            // every seam stub the R65 law consumed left the counter one
            // ahead of its own list (the sewn square read CycleCount 3
            // over a 2-cycle list; his bench card died at "cycles 4 -> 4",
            // the [4,8) stub invisible to the count). Seam-free blocks
            // are bit-identical: no stub is ever consumed there, the
            // list IS the whole rising.Count - 1.
            result.CycleCount = result.Cycles.Count;
            return result;
        }

        // ------------------------------------------------------------------
        // R149: the mid-refinement of a Schmitt stamp. The stamp sits at
        // the first sample past mid +/- 5% Vpp (the arming law); the
        // scope's duty is defined at the MID crossing, which may lie a
        // few samples earlier on a slow edge. Scan back to the mid
        // straddle and interpolate linearly. No straddle inside the
        // bound (a born-high anchor, a seam) -> stamp - 0.5.
        // ------------------------------------------------------------------
        private static double RefineRiseAtMid(double[] x, int stamp, double mid, int limit)
        {
            if (stamp <= 0 || stamp <= limit) return stamp - 0.5;
            int j = stamp - 1;
            while (j > limit && j >= 0 && x[j] >= mid) j--;
            if (j < 0 || x[j] >= mid) return stamp - 0.5;
            return j + (mid - x[j]) / (x[j + 1] - x[j]);
        }

        private static double RefineFallAtMid(double[] x, int stamp, double mid, int limit)
        {
            int j = stamp - 1;
            while (j > limit && j >= 0 && x[j] < mid) j--;
            if (j < 0 || x[j] < mid) return stamp - 0.5;
            return j + (x[j] - mid) / (x[j] - x[j + 1]);
        }

        // R150 (his bench's CH2 card caught the flat guess): the
        // born-high anchor's fractional rise. The pulse started BEFORE
        // the block, so the rise was never observed — guessing
        // stamp - 0.5 flat is exact for a boundary-aligned square, but
        // a sine born just after its crossing read 0.477 for a true
        // 0.500. When the first step is still RISING (x[r+1] > x[r] >
        // mid), the edge is extrapolated back linearly and clamped to
        // one sample; otherwise (flat/falling — the crossing is
        // unknowable) the stamp - 0.5 edge-share stands. Mirror-proven
        // never-worse than the flat guess; the anchor cycle still
        // measures the OBSERVED segment, honestly.
        private static double AnchorFrac(double[] x, int r, double mid)
        {
            if (r + 1 < x.Length)
            {
                double slope = x[r + 1] - x[r];
                if (slope > 0.0 && x[r] > mid)
                {
                    double frac = r - (x[r] - mid) / slope;
                    if (frac < r - 1.0) frac = r - 1.0;
                    if (frac > r) frac = r;
                    return frac;
                }
            }
            return r - 0.5;
        }

        // The historical cycle fields deliberately remain integer-stamp based.
        // Refine only a genuine bracketing sample pair in the SAME epoch: a
        // born-high block/seam anchor is not an observed crossing. Searches
        // stay within adjacent cycles, so their combined work remains O(n+C).
        private static void AttachRefinedMidpoints(DeepCycle cycle, double[] samples,
            int r, int f, int rnext, double mid, double sampleRateHz, int lowerRiseBound)
        {
            double start, end;
            if (!TryMidpoint(samples, r, lowerRiseBound, mid, true, out start)
                || !TryMidpoint(samples, rnext, r, mid, true, out end)) return;
            double periodSamples = end - start;
            if (!(periodSamples > 0.0) || double.IsInfinity(periodSamples)) return;
            double seconds = periodSamples / sampleRateHz;
            double frequency = sampleRateHz / periodSamples;
            if (!(seconds > 0.0) || double.IsInfinity(seconds)
                || !(frequency > 0.0) || double.IsInfinity(frequency)) return;
            cycle.RefinedPeriodSeconds = seconds;
            cycle.RefinedFrequencyHz = frequency;
            double falling;
            if (f < 0 || !TryMidpoint(samples, f, r, mid, false, out falling)) return;
            double duty = (falling - start) / periodSamples;
            if (duty >= 0.0 && duty <= 1.0) cycle.RefinedDuty = duty;
        }

        private static bool TryMidpoint(double[] samples, int stamp, int lowerBound,
            double mid, bool rising, out double crossing)
        {
            crossing = 0.0;
            if (stamp <= lowerBound) return false;
            int left = stamp - 1;
            if (rising)
                while (left >= lowerBound && samples[left] >= mid) left--;
            else
                while (left >= lowerBound && samples[left] <= mid) left--;
            if (left < lowerBound) return false;
            double a = samples[left], b = samples[left + 1];
            if (rising ? !(a < mid && b >= mid) : !(a > mid && b <= mid)) return false;
            double denominator = b - a;
            // Overflow, NaN and rounded/degenerate denominators are NOT a
            // crossing at an endpoint; decline the refinement instead.
            if (denominator == 0.0 || double.IsInfinity(denominator) || double.IsNaN(denominator)) return false;
            double fraction = (mid - a) / denominator;
            if (!(fraction >= 0.0 && fraction <= 1.0)) return false;
            crossing = left + fraction;
            return true;
        }

        private static double DutyRefined(double[] x, int r, int f, double mid,
            int riseLimit, int count, bool epochAnchor)
        {
            double riseFrac = epochAnchor ? AnchorFrac(x, r, mid)
                : RefineRiseAtMid(x, r, mid, riseLimit);
            double fallFrac = RefineFallAtMid(x, f, mid, r);
            double duty = (fallFrac - riseFrac) / count;
            if (duty < 0.0) duty = 0.0;
            if (duty > 1.0) duty = 1.0;
            return duty;
        }

    }
}
