using System;
using System.Globalization;
using System.IO;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// Build a numerically safe derived Live MSO view from the caller's
    /// stable Scope Tap snapshot and/or digital words. This does not verify
    /// run generation, continuity, sample provenance or synchronization.
    /// Input samples and words are read, not modified. The guard does not
    /// clone them for validation; alignment creates its own output arrays.
    /// </summary>
    public static class MsoLiveAlignmentGuard
    {
        /// <summary>
        /// Check all selected analog input samples before any display crop,
        /// align using the existing relative-grid policy, and check the
        /// resulting samples before returning a candidate. A rejected input
        /// leaves both candidate and note null. The aligned magnitude bound
        /// is the same conservative RMS bound used for MSO file views.
        /// </summary>
        public static bool TryAlign(double[][] analogChannels, double analogSampleRateHz,
            uint[] digitalWords, double digitalSampleRateHz, int laneCount, int maxSamples,
            out MixedCapture candidate, out string note, out string reason)
        {
            candidate = null;
            note = null;
            reason = null;

            double[][] selected = null;
            if (analogChannels != null && analogChannels.Length > 0)
            {
                string shapeReason;
                bool hasAnalog = MsoTapSnapshotGuard.TrySelect(analogChannels, out selected, out shapeReason);
                if (!hasAnalog && shapeReason != null)
                {
                    reason = shapeReason;
                    return false;
                }
            }

            if (selected != null)
            {
                for (int c = 0; c < selected.Length; c++)
                {
                    for (int i = 0; i < selected[c].Length; i++)
                    {
                        double value = selected[c][i];
                        // Ordered comparisons reject both infinities and NaN.
                        if (!IsFinite(value))
                        {
                            reason = "Scope Tap CH" + (c + 1).ToString(CultureInfo.InvariantCulture)
                                + " sample " + i.ToString(CultureInfo.InvariantCulture) + " is non-finite.";
                            return false;
                        }
                    }
                }
            }

            MixedCapture aligned;
            string alignedNote;
            try
            {
                aligned = MixedCapture.AlignStreams(selected, analogSampleRateHz, digitalWords,
                    digitalSampleRateHz, laneCount, maxSamples, out alignedNote);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException
                || ex is InvalidDataException || ex is OverflowException)
            {
                reason = "MSO alignment refused: " + ex.Message;
                return false;
            }

            if (!TryValidateAligned(aligned, out reason)) return false;
            candidate = aligned;
            note = alignedNote;
            return true;
        }

        public static bool TryAlignReusing(double[][] analogChannels, double analogSampleRateHz,
            uint[] digitalWords, double digitalSampleRateHz, int laneCount, int maxSamples,
            MixedCapture.MixedCaptureBuffers reusable,
            out MixedCapture candidate, out string note, out string reason)
        {
            if (reusable == null)
                return TryAlign(analogChannels, analogSampleRateHz, digitalWords,
                    digitalSampleRateHz, laneCount, maxSamples,
                    out candidate, out note, out reason);
            candidate = null;
            note = null;
            reason = null;

            double[][] selected = null;
            if (analogChannels != null && analogChannels.Length > 0)
            {
                string shapeReason;
                bool hasAnalog = MsoTapSnapshotGuard.TrySelect(analogChannels, out selected, out shapeReason);
                if (!hasAnalog && shapeReason != null)
                {
                    reason = shapeReason;
                    return false;
                }
            }

            if (selected != null)
            {
                for (int c = 0; c < selected.Length; c++)
                {
                    for (int i = 0; i < selected[c].Length; i++)
                    {
                        double value = selected[c][i];
                        if (!IsFinite(value))
                        {
                            reason = "Scope Tap CH" + (c + 1).ToString(CultureInfo.InvariantCulture)
                                + " sample " + i.ToString(CultureInfo.InvariantCulture) + " is non-finite.";
                            return false;
                        }
                    }
                }
            }

            MixedCapture aligned;
            string alignedNote;
            try
            {
                aligned = MixedCapture.AlignStreamsReusing(selected, analogSampleRateHz, digitalWords,
                    digitalSampleRateHz, laneCount, maxSamples, reusable, out alignedNote);
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException
                || ex is InvalidDataException || ex is OverflowException)
            {
                reason = "MSO alignment refused: " + ex.Message;
                return false;
            }

            if (!TryValidateAligned(aligned, out reason)) return false;
            candidate = aligned;
            note = alignedNote;
            return true;
        }

        // Internal seam lets the self-test inject a corrupt aligned result;
        // ordinary finite inputs do not necessarily exercise this safeguard.
        internal static bool TryValidateAligned(MixedCapture aligned, out string reason)
        {
            reason = null;
            if (aligned == null)
            {
                reason = "MSO alignment did not produce a view.";
                return false;
            }
            double safeMagnitude = 0.5 * Math.Sqrt(double.MaxValue / aligned.SampleCount);
            for (int c = 0; c < aligned.AnalogChannelCount; c++)
            {
                for (int i = 0; i < aligned.Analog[c].Length; i++)
                {
                    double value = aligned.Analog[c][i];
                    // The range test also fails for NaN and infinities. Only
                    // distinguish the reason on the exceptional path.
                    if (!(value <= safeMagnitude && value >= -safeMagnitude))
                    {
                        if (!IsFinite(value))
                            reason = "MSO alignment produced a non-finite sample on CH"
                                + (c + 1).ToString(CultureInfo.InvariantCulture) + ".";
                        else
                            reason = "MSO CH" + (c + 1).ToString(CultureInfo.InvariantCulture)
                                + " analog magnitude is outside the safe RMS range.";
                        return false;
                    }
                }
            }

            return true;
        }

        private static bool IsFinite(double value)
        {
            return value <= double.MaxValue && value >= -double.MaxValue;
        }
    }
}
