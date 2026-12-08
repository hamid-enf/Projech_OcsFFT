using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>
    /// Per-channel raw endpoint-code survey over a captured retained window.
    /// Splits the combined rail-hit counter into its LOW and HIGH sides and
    /// records the longest consecutive run of same-rail codes. This exists
    /// because the pyramid's merged aggregate only keeps the SUM of
    /// low+high rail hits (and no run length), which is exactly the
    /// information a clipped UNIPOLAR channel needs to be told apart from a
    /// clean one: 0 V to 3.3 V single-ended, the negative half of a
    /// unipolar waveform pinned at code 0 sits on the LOW rail and the
    /// positive rail stays clean.
    ///
    /// Diagnostic only. A rail occupancy of any size is NOT evidence of
    /// analog clipping and is NOT a claim about the analog front-end, probe,
    /// source or coupling. NaN positions (retained gaps, or a page tag that
    /// raced an eviction at drain time) are excluded from every count and
    /// BREAK a rail run on purpose: two rail samples separated by a gap are
    /// not "consecutive rail samples".
    /// </summary>
    public sealed class PlanarRailSurveyResult
    {
        /// <summary>True when the rail bounds and format were known and the
        /// window could be walked. False leaves every count at 0 — the
        /// report prints "unavailable" rather than a zero.</summary>
        public bool Available;
        /// <summary>Samples walked (published window length, before gap exclusion).</summary>
        public long SamplesWalked;
        /// <summary>Finite (non-NaN) samples after gap exclusion.</summary>
        public long ValidSamples;
        /// <summary>Positions read as NaN: retained gaps or a
        /// publish/eviction race during the survey. Excluded everywhere.</summary>
        public long SkippedSamples;
        public long LowRailCodes;
        public long HighRailCodes;
        /// <summary>Longest run of consecutive same-rail codes.
        /// Gap samples do NOT extend a run.</summary>
        public long MaxConsecutiveLowRail;
        public long MaxConsecutiveHighRail;

        public double LowRailFraction { get { return ValidSamples > 0 ? LowRailCodes / (double)ValidSamples : double.NaN; } }
        public double HighRailFraction { get { return ValidSamples > 0 ? HighRailCodes / (double)ValidSamples : double.NaN; } }
        public long LongestSustainedRail { get { return Math.Max(MaxConsecutiveLowRail, MaxConsecutiveHighRail); } }
    }

    public static class PlanarRailSurvey
    {
        /// <summary>Bounded copy size per store read. 64 Ki samples keep the
        /// writer blocked for microseconds, well inside the drain-time
        /// budget (this is called once per run end, never on a tick).</summary>
        internal const int SurveyChunk = 65536;

        /// <summary>Walk [firstValidG, publishedG) of the captured boundary
        /// and count rail occupancy per side. The boundary passed by the
        /// caller defines the window; the walk itself does not pin pages
        /// (NaN-marked samples are skipped and reported), which is the
        /// honest contract of a drain-time diagnostic.</summary>
        public static PlanarRailSurveyResult Survey(PlanarAcquisitionStore store,
            PlanarStoreSnapshot boundary, int channel)
        {
            var result = new PlanarRailSurveyResult();
            if (store == null) return result;
            // PlanarStoreSnapshot is a struct — there is no null check.
            // default(PlanarStoreSnapshot) has FirstValidG == PublishedG == 0,
            // which the published>first guard below rejects.
            if (!store.HasCodeRails) return result;
            if (channel < 0 || channel >= store.ChannelCount) return result;
            long first = boundary.FirstValidG;
            long published = boundary.PublishedG;
            if (!(published > first)) return result;

            int bits = store.Format == SampleCodeFormat.Int8 ? 8 : 16;
            ChannelLinearMap identity = ChannelLinearMap.Identity(bits);
            double low = store.CodeRailLow;
            double high = store.CodeRailHigh;
            double[] buffer = new double[SurveyChunk];

            long lowRun = 0, highRun = 0;
            long lowMax = 0, highMax = 0;
            long g = first;
            result.Available = true;
            while (g < published)
            {
                int take = (int)Math.Min((long)SurveyChunk, published - g);
                // CopyCalibratedWindow has no error return beyond the number
                // of non-NaN positions it wrote; an all-gap chunk simply
                // yields 0 and NaN right across dst, which the inner loop
                // counts as skipped and uses to break rail runs. Do NOT
                // treat 0 as a copy failure here: gaps are data we must
                // report, not an error to abort on.
                store.CopyCalibratedWindow(channel, g, take, identity, buffer, 0);
                for (int i = 0; i < take; i++)
                {
                    result.SamplesWalked++;
                    double v = buffer[i];
                    if (double.IsNaN(v) || double.IsInfinity(v))
                    {
                        result.SkippedSamples++;
                        lowRun = 0; highRun = 0;
                        continue;
                    }
                    result.ValidSamples++;
                    if (v == low)
                    {
                        result.LowRailCodes++;
                        lowRun++; highRun = 0;
                        if (lowRun > lowMax) lowMax = lowRun;
                    }
                    else if (v == high)
                    {
                        result.HighRailCodes++;
                        highRun++; lowRun = 0;
                        if (highRun > highMax) highMax = highRun;
                    }
                    else
                    {
                        lowRun = 0; highRun = 0;
                    }
                }
                g += take;
            }
            result.MaxConsecutiveLowRail = lowMax;
            result.MaxConsecutiveHighRail = highMax;
            return result;
        }

        /// <summary>Format the survey into the FastMetrics drain-report
        /// line. The verdict words are deliberately limited to what the
        /// counts prove: rail occupancy facts. "SAR" marks a sustained
        /// same-rail run of at least <paramref name="sustainedRunThreshold"/>
        /// samples — a fact worth drawing attention to, never a verdict.</summary>
        public static string FormatSurvey(PlanarRailSurveyResult survey, long sustainedRunThreshold)
        {
            if (survey == null || !survey.Available)
                return " railLo=unknown railHi=unknown railRunMax=unknown";
            if (survey.ValidSamples == 0)
                return " railLo=none railHi=none railRunMax=0 railNote=no-valid-samples-in-window";
            string Format(long n, double fraction)
            {
                return n.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " (" + (fraction * 100.0).ToString("0.###", CultureInfo.InvariantCulture) + "%)";
            }
            string text = " railLo=" + Format(survey.LowRailCodes, survey.LowRailFraction)
                + " railHi=" + Format(survey.HighRailCodes, survey.HighRailFraction)
                + " railRunMax=" + survey.LongestSustainedRail.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (survey.LongestSustainedRail >= sustainedRunThreshold)
                text += " SAR=YES";
            return text;
        }
    }
}
