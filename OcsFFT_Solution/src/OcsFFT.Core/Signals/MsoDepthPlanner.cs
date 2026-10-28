using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// Numeric planning for the MSO depth controls and relative Scope Tap
    /// request. This does not establish common acquisition time, continuity,
    /// generation identity or the provenance of either sample rate.
    /// </summary>
    public static class MsoDepthPlanner
    {
        public const int MinSamples = 16;
        public const int MaxSamples = 4000000;
        public const int Samples = 0;
        public const int Seconds = 1;
        public const int Milliseconds = 2;

        public static bool IsPositiveFinite(double value)
        {
            return value > 0.0 && value <= double.MaxValue;
        }

        /// <summary>
        /// Parse the same depth for preview and capture. Sample-count input
        /// outside the allowed range is refused; duration input is rounded
        /// away from zero and clamped to the existing range. Failure returns
        /// zero and a reason rather than an exception or a plausible default.
        /// </summary>
        public static bool TryParse(string text, int mode, double sampleRateHz,
            out int depth, out string reason)
        {
            depth = 0;
            reason = null;
            if (mode < Samples || mode > Milliseconds)
            {
                reason = "Select a valid MSO depth unit.";
                return false;
            }
            double value;
            if (!double.TryParse((text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value) || !IsPositiveFinite(value))
            {
                reason = mode == Samples
                    ? "Samples must be a finite number between 16 and 4,000,000."
                    : "Capture duration must be positive and finite (s or ms).";
                return false;
            }
            if (!IsPositiveFinite(sampleRateHz))
            {
                reason = "MSO sample rate must be positive and finite.";
                return false;
            }

            int planned;
            if (mode == Samples)
            {
                if (value < MinSamples || value > MaxSamples)
                {
                    reason = "Samples must be between 16 and 4,000,000.";
                    return false;
                }
                // Preserve the existing sample-entry rounding policy.
                planned = (int)Math.Round(value);
            }
            else
            {
                double seconds = mode == Seconds ? value : value * 1e-3;
                if (!IsPositiveFinite(seconds))
                {
                    reason = "Capture duration cannot be represented in seconds.";
                    return false;
                }
                planned = MixedCorrelationMath.SamplesForDuration(seconds, sampleRateHz,
                    MinSamples, MaxSamples);
            }

            if (!IsPositiveFinite((double)planned / sampleRateHz))
            {
                reason = "MSO time span cannot be represented at this sample rate.";
                return false;
            }
            depth = planned;
            return true;
        }

        /// <summary>
        /// Format the already planned count for a different unit without
        /// rounding a nonzero duration to text zero. Failure leaves text null.
        /// </summary>
        public static bool TryFormat(int depth, int mode, double sampleRateHz,
            out string text, out string reason)
        {
            text = null;
            reason = null;
            if (depth < MinSamples || depth > MaxSamples || mode < Samples || mode > Milliseconds)
            {
                reason = "Select a valid MSO depth and unit.";
                return false;
            }
            if (!IsPositiveFinite(sampleRateHz))
            {
                reason = "MSO sample rate must be positive and finite.";
                return false;
            }
            double seconds = (double)depth / sampleRateHz;
            if (!IsPositiveFinite(seconds))
            {
                reason = "MSO time span cannot be represented at this sample rate.";
                return false;
            }
            if (mode == Samples)
            {
                text = depth.ToString(CultureInfo.InvariantCulture);
                return true;
            }
            double value = mode == Seconds ? seconds : ((double)depth * 1000.0) / sampleRateHz;
            if (!IsPositiveFinite(value))
            {
                reason = "MSO time span cannot be represented in the selected unit.";
                return false;
            }
            text = value.ToString("G17", CultureInfo.InvariantCulture);
            return true;
        }

        /// <summary>
        /// Relative analog request covering a digital count, capped at the
        /// MSO maximum. Rates are interpreted as their exact binary-double
        /// values; ceiling and cap precede conversion to int. The capped flag
        /// says that the exact request exceeded the maximum, not that data
        /// was actually available or physically synchronized.
        /// </summary>
        public static bool TryPlanTapSamples(int digitalDepth, double digitalRateHz, double analogRateHz,
            out int samples, out bool capped, out string reason)
        {
            samples = 0;
            capped = false;
            reason = null;
            if (digitalDepth < MinSamples || digitalDepth > MaxSamples)
            {
                reason = "MSO digital depth is outside the supported range.";
                return false;
            }
            if (!IsPositiveFinite(digitalRateHz) || !IsPositiveFinite(analogRateHz))
            {
                reason = "MSO and Scope Tap sample rates must be positive and finite.";
                return false;
            }

            int projected;
            if (analogRateHz <= digitalRateHz)
            {
                var grid = new SampleGridRatio(analogRateHz, digitalRateHz, MaxSamples);
                projected = grid.CoveringSourceSamples(digitalDepth, MaxSamples, out capped);
            }
            else
            {
                var grid = new SampleGridRatio(digitalRateHz, analogRateHz, MaxSamples);
                projected = grid.CoveringGridTicks(digitalDepth, MaxSamples, out capped);
            }
            samples = Math.Max(MinSamples, projected);
            return true;
        }

        /// <summary>
        /// Plan from the actual returned single-shot word count and the
        /// currently reported rates. A partial return can contain fewer than
        /// the UI's 16-word minimum, or an unexpectedly large count. The
        /// relative request is rounded up and capped without inventing data;
        /// at least 16 samples are requested for the existing view contract.
        /// No common clock, continuity, source generation or physical rate
        /// accuracy is implied by this calculation.
        /// </summary>
        public static bool TryPlanReturnedTapSamples(int returnedWords, double digitalRateHz, double analogRateHz,
            out int samples, out bool capped, out string reason)
        {
            samples = 0;
            capped = false;
            reason = null;
            if (returnedWords < 1)
            {
                reason = "The board returned no digital words for Scope Tap planning.";
                return false;
            }
            if (!IsPositiveFinite(digitalRateHz) || !IsPositiveFinite(analogRateHz))
            {
                reason = "MSO and Scope Tap sample rates must be positive and finite.";
                return false;
            }

            int projected;
            if (analogRateHz <= digitalRateHz)
            {
                var grid = new SampleGridRatio(analogRateHz, digitalRateHz, MaxSamples);
                projected = grid.CoveringSourceSamples(returnedWords, MaxSamples, out capped);
            }
            else
            {
                var grid = new SampleGridRatio(digitalRateHz, analogRateHz, MaxSamples);
                projected = grid.CoveringGridTicks(returnedWords, MaxSamples, out capped);
            }
            samples = Math.Max(MinSamples, projected);
            return true;
        }
    }
}
