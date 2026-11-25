using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// Bounded relative-grid limit for one returned LA shot with a Scope Tap.
    /// This uses the rates supplied by the capture path; it does not establish
    /// physical synchronization, source continuity or rate provenance.
    /// </summary>
    public static class MsoOutputSpanPlanner
    {
        /// <summary>
        /// Project the returned digital word count onto the faster output grid.
        /// Exact binary-double rates and the same conservative floor-of-span
        /// policy as AlignStreams are used. Samples can be below the UI depth
        /// minimum when the board returned fewer words. Capped means the
        /// projected digital span contains at least one complete grid tick
        /// beyond 4,000,000; it does not claim that both sources supplied it.
        /// No sample buffers are allocated here, and source availability is unknown.
        /// </summary>
        public static bool TryPlanSingleShot(int digitalWords, double digitalRateHz, double analogRateHz,
            out int samples, out bool capped, out string reason)
        {
            samples = 0;
            capped = false;
            reason = null;
            if (digitalWords < 1)
            {
                reason = "MSO single-shot word count must be positive.";
                return false;
            }
            if (!MsoDepthPlanner.IsPositiveFinite(digitalRateHz)
                || !MsoDepthPlanner.IsPositiveFinite(analogRateHz))
            {
                reason = "MSO and Scope Tap sample rates must be positive and finite.";
                return false;
            }

            int limit = MsoDepthPlanner.MaxSamples;
            if (analogRateHz <= digitalRateHz)
            {
                capped = digitalWords > limit;
                samples = Math.Min(digitalWords, limit);
            }
            else
            {
                // Probe one tick beyond the allocation cap to distinguish a
                // projected whole tick above the cap from a fractional remainder.
                var grid = new SampleGridRatio(digitalRateHz, analogRateHz, limit + 1);
                int available = grid.AvailableTicks(digitalWords, limit + 1);
                capped = available > limit;
                samples = Math.Min(available, limit);
            }
            return true;
        }
    }
}
