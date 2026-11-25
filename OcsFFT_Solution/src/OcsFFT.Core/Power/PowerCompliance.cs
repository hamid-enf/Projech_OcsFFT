// =====================================================================
// ENF OcsFFT — Core / Power / PowerCompliance.cs
// ---------------------------------------------------------------------------
// R130 (E4.1, the Power pack): the compliance adapter — a PowerMetrics
// (R129) evaluated against the standard harmonic-current limit tables
// (HarmonicLimitTable, Fft). Composition, never a rewrite: the gate's
// own semantics (inclusive on-limit pass, NotMeasured for absent/NaN
// orders) are inherited untouched; this file only FEEDS it the measured
// per-order current (amps RMS) and adds the honest guards the power
// domain needs (a current with no measurable fundamental has no THD
// verdict — NotMeasured, never a silent pass).
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.Core.Power
{
    /// <summary>PowerMetrics vs the standard limit tables.</summary>
    public static class PowerCompliance
    {
        /// <summary>A fundamental-current floor for the THD verdict: an
        /// order-1 RMS below this fraction of Irms means "no measurable
        /// fundamental" (a DC or noise-only capture).</summary>
        public const double FundamentalFloorFraction = 1e-9;

        /// <summary>Evaluate the per-order harmonic CURRENT (amps RMS)
        /// against a limit table (e.g. IEC 61000-3-2 Class A/B).</summary>
        public static HarmonicGateResult EvaluateCurrent(PowerMetrics metrics,
            HarmonicLimitTable table)
        {
            if (metrics == null) throw new ArgumentNullException("metrics");
            var measured = new Dictionary<int, double>();
            foreach (PowerHarmonicRow row in metrics.Harmonics)
            {
                if (row.IsMeasured) measured[row.Order] = row.AmpsRms;
            }
            return HarmonicGate.Evaluate(table, measured);
        }

        /// <summary>The IEEE-519 style total gate on the current THD.
        /// NotMeasured when the current shows no measurable fundamental
        /// (THD of a DC / noise-only capture is undefined — honest, never
        /// a silent pass).</summary>
        public static LimitStatus EvaluateCurrentThd(PowerMetrics metrics,
            double limitPercent)
        {
            if (metrics == null) throw new ArgumentNullException("metrics");
            if (!HasFundamentalCurrent(metrics) || !HasMeasuredOvertones(metrics)) return LimitStatus.NotMeasured;
            return HarmonicGate.EvaluateThd(limitPercent, metrics.CurrentThdPercent);
        }

        // ------------------------------------------------------------------
        // R135: Classes C and D — the MEASUREMENT-RELATIVE limit tables.
        // Unlike A/B (fixed amperes), these limits are derived from the
        // measurement itself (percent of the fundamental current with the
        // circuit power factor lambda / milliamps per watt), so they are
        // built here, not in HarmonicLimitTable.
        // ------------------------------------------------------------------

        /// <summary>Class C (lighting equipment &gt; 25 W): limits as a
        /// percentage of the fundamental input current — H2 2 %, H3 30·λ %,
        /// H5 10 %, H7 7 %, H9 5 %, odd H11..H39 3 % (IEC 61000-3-2
        /// Table 2; verified against the Spitzenberger-Spies and
        /// allaboutcircuits tables).</summary>
        public static HarmonicGateResult EvaluateClassC(PowerMetrics metrics)
        {
            if (metrics == null) throw new ArgumentNullException("metrics");
            double i1 = metrics.Harmonics.Count > 0
                ? metrics.Harmonics[0].AmpsRms : 0.0;
            if (!HasFundamentalCurrent(metrics))
            {
                throw new ArgumentException("Class C limits are relative to the "
                    + "fundamental input current \u2014 this capture shows no "
                    + "measurable fundamental.");
            }
            double lambda = metrics.PowerFactor;
            var limits = new Dictionary<int, double>
            {
                { 2, 0.02 * i1 },
                { 3, 0.30 * lambda * i1 },
                { 5, 0.10 * i1 },
                { 7, 0.07 * i1 },
                { 9, 0.05 * i1 }
            };
            for (int h = 11; h <= 39; h += 2) limits[h] = 0.03 * i1;
            return EvaluateDerived(metrics, limits);
        }

        /// <summary>Class D (TV/PC/monitor-type input, 75 W &lt; P &lt;
        /// 600 W): limits = min(mA/W x P, absolute cap) per order —
        /// H3 3.4/2.30, H5 1.9/1.14, H7 1.0/0.77, H9 0.5/0.40,
        /// H11 0.35/0.33, odd H13..H39 3.85/n / 2.25/n (the 2005+A1+A2
        /// consolidated form per the Spitzenberger-Spies overview; some
        /// older guides print H11 cap 0.22 and a separate H13 row \u2014
        /// the chosen form is documented here). Inside 75..600 W the
        /// mA/W column always governs (the H3 crossover sits at 676 W).
        /// Outside the power range Class D does not apply \u2014 refused,
        /// use Class A.</summary>
        public static HarmonicGateResult EvaluateClassD(PowerMetrics metrics)
        {
            if (metrics == null) throw new ArgumentNullException("metrics");
            double p = metrics.ActiveW;
            if (p <= 75.0 || p > 600.0)
            {
                throw new ArgumentException("Class D applies to 75 W < P < 600 W "
                    + "\u2014 this measurement reads "
                    + p.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)
                    + " W. Use Class A.");
            }
            var limits = new Dictionary<int, double>
            {
                { 3, Math.Min(3.4e-3 * p, 2.30) },
                { 5, Math.Min(1.9e-3 * p, 1.14) },
                { 7, Math.Min(1.0e-3 * p, 0.77) },
                { 9, Math.Min(0.5e-3 * p, 0.40) },
                { 11, Math.Min(0.35e-3 * p, 0.33) }
            };
            for (int h = 13; h <= 39; h += 2)
            {
                limits[h] = Math.Min(3.85e-3 / h * p, 2.25 / h);
            }
            return EvaluateDerived(metrics, limits);
        }

        /// <summary>Evaluate measured per-order currents against derived
        /// limits (inclusive on-limit pass; orders the measurement range
        /// does not cover are NotMeasured \u2014 the gate's own semantics).</summary>
        private static HarmonicGateResult EvaluateDerived(PowerMetrics metrics,
            IDictionary<int, double> limits)
        {
            var measured = new Dictionary<int, double>();
            foreach (PowerHarmonicRow row in metrics.Harmonics)
            {
                if (row.IsMeasured) measured[row.Order] = row.AmpsRms;
            }
            var result = new HarmonicGateResult();
            var orders = new List<int>(limits.Keys);
            orders.Sort();
            foreach (int order in orders)
            {
                double value;
                if (!measured.TryGetValue(order, out value)
                    || double.IsNaN(value))
                {
                    result.Verdicts.Add(new HarmonicVerdict(order, limits[order],
                        double.NaN, LimitStatus.NotMeasured));
                    continue;
                }
                bool pass = value <= limits[order];   // inclusive
                result.Verdicts.Add(new HarmonicVerdict(order, limits[order],
                    value, pass ? LimitStatus.Pass : LimitStatus.Fail));
                if (!pass)
                {
                    result.FailingCount++;
                    if (!result.FirstFailingOrder.HasValue)
                    {
                        result.FirstFailingOrder = order;
                    }
                }
            }
            result.Passed = result.FailingCount == 0;
            return result;
        }

        /// <summary>Whether current THD/phase has a measurable order-1
        /// reference. This does not validate physical synchronization.</summary>
        public static bool HasFundamentalCurrent(PowerMetrics metrics)
        {
            if (metrics == null) throw new ArgumentNullException("metrics");
            return metrics.Harmonics.Count > 0 && metrics.Harmonics[0].IsMeasured
                && metrics.Irms > 0
                && metrics.Harmonics[0].AmpsRms
                    > FundamentalFloorFraction * metrics.Irms;
        }

        /// <summary>At least one higher harmonic has a usable FFT bin.
        /// This does not imply every order or the entire band was measured.</summary>
        public static bool HasMeasuredOvertones(PowerMetrics metrics)
        {
            if (metrics == null) throw new ArgumentNullException("metrics");
            foreach (PowerHarmonicRow row in metrics.Harmonics)
                if (row.Order >= 2 && row.IsMeasured) return true;
            return false;
        }

        /// <summary>Whether voltage THD has a measurable order-1 reference.</summary>
        public static bool HasFundamentalVoltage(PowerMetrics metrics)
        {
            if (metrics == null) throw new ArgumentNullException("metrics");
            return metrics.Harmonics.Count > 0 && metrics.Harmonics[0].IsMeasured
                && metrics.Vrms > 0
                && metrics.Harmonics[0].VoltsRms
                    > FundamentalFloorFraction * metrics.Vrms;
        }
    }
}
