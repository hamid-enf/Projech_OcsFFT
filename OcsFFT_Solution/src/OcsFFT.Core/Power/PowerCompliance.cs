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
                measured[row.Order] = row.AmpsRms;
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
            if (!HasFundamentalCurrent(metrics)) return LimitStatus.NotMeasured;
            return HarmonicGate.EvaluateThd(limitPercent, metrics.CurrentThdPercent);
        }

        private static bool HasFundamentalCurrent(PowerMetrics metrics)
        {
            return metrics.Harmonics.Count > 0
                && metrics.Irms > 0
                && metrics.Harmonics[0].AmpsRms
                    > FundamentalFloorFraction * metrics.Irms;
        }
    }
}
