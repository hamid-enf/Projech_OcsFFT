using System;
using System.Threading;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Acquisition
{
    /// <summary>Retained raw-code diagnostic; never treats the pyramid's
    /// aligned bucket flags as a substitute for the store's GapLedger.</summary>
    public static class PlanarRawMetricsDiagnostic
    {
        /// <summary>A sustained same-rail run at least this long is worth a
        /// SAR marker in the drain report. Not a clipping verdict.</summary>
        private const long SustainedRailRunThreshold = 64;

        // Last drain-time longest sustained rail run per channel, stashed
        // whenever the diagnostic formats (STOP / manual dump). -1 until the
        // first drain. Consumers that want the live rail run read this and
        // label it as drain-time (live per-sample runs are not in the
        // FastMetrics snapshot; they are walked at drain only).
        private static readonly long[] _lastLongestSustainedRail = new long[64];
        private static readonly long[] _lastSurveyTickMs = new long[64];

        /// <summary>Per-channel longest sustained rail run from the last
        /// drain-time rail survey, or -1/"never" when not yet captured.</summary>
        public static bool TryGetLastLongestSustainedRail(int channel, out long run, out long tickMs)
        {
            if (channel < 0 || channel >= _lastLongestSustainedRail.Length)
            {
                run = -1L;
                tickMs = -1L;
                return false;
            }
            run = Volatile.Read(ref _lastLongestSustainedRail[channel]);
            tickMs = Volatile.Read(ref _lastSurveyTickMs[channel]);
            return tickMs >= 0L;
        }

        private static void StashLastLongestSustainedRail(int channel, long run)
        {
            if (channel < 0 || channel >= _lastLongestSustainedRail.Length) return;
            Volatile.Write(ref _lastLongestSustainedRail[channel], run);
            Volatile.Write(ref _lastSurveyTickMs[channel], Environment.TickCount64);
        }

        public static string Format(PlanarAcquisitionStore store)
        {
            if (store == null) return "FastMetrics: store is null.";
            var boundary = store.CaptureSnapshot();
            long first = boundary.FirstValidG, end = boundary.PublishedG;
            var text = new StringBuilder("FastMetrics (pyramid, retained raw codes): ");
            int rawBits = store.Format == SampleCodeFormat.Int8 ? 8 : 16;
            var rawMap = ChannelLinearMap.Identity(rawBits);
            for (int ch = 0; ch < store.ChannelCount; ch++)
            {
                text.Append("CH").Append((ch + 1).ToString(CultureInfo.InvariantCulture));
                PlanarRailSurveyResult rail = PlanarRailSurvey.Survey(store, boundary, ch);
                if (rail != null && rail.Available)
                    StashLastLongestSustainedRail(ch, rail.LongestSustainedRail);
                string railText = PlanarRailSurvey.FormatSurvey(rail, SustainedRailRunThreshold);
                PlanarMeasurementSnapshot m;
                if (end <= first || !PlanarWindowMeasurements.TryMeasureWindow(
                    store, boundary, ch, first, end - 1, rawMap, false, out m))
                {
                    text.Append(" unavailable(snapshot) gap=unknown").Append(railText).Append("; ");
                    continue;
                }
                if (m.HasDiscontinuity)
                {
                    text.Append(" unavailable(discontinuous) n=")
                        .Append(m.ValidSamples.ToString(CultureInfo.InvariantCulture))
                        .Append(" gap=yes").Append(railText).Append("; ");
                    continue;
                }
                if (!m.HasData)
                {
                    text.Append(" unavailable(no-data) gap=unknown").Append(railText).Append("; ");
                    continue;
                }
                text.Append(" n=").Append(m.ValidSamples.ToString(CultureInfo.InvariantCulture))
                    .Append(" min=").Append(m.Min.ToString("R", CultureInfo.InvariantCulture))
                    .Append(" max=").Append(m.Max.ToString("R", CultureInfo.InvariantCulture))
                    .Append(" vpp=").Append(m.Vpp.ToString("R", CultureInfo.InvariantCulture))
                    .Append(" mean=").Append(m.Mean.ToString("R", CultureInfo.InvariantCulture))
                    .Append(" rms=").Append(m.Rms.ToString("R", CultureInfo.InvariantCulture));
                if (m.RailCodeStatsAvailable)
                    text.Append(" railHits=").Append(m.RailCodeHitCount.ToString(CultureInfo.InvariantCulture))
                        .Append("/").Append(m.RailCodeValidSamples.ToString(CultureInfo.InvariantCulture))
                        .Append(" (").Append((m.RailCodeHitFraction * 100.0).ToString("0.###", CultureInfo.InvariantCulture)).Append("%)")
                        .Append(" railLo=").Append(m.RailCodeLowHitCount.ToString(CultureInfo.InvariantCulture))
                        .Append(" (").Append((m.RailCodeLowHitFraction * 100.0).ToString("0.###", CultureInfo.InvariantCulture)).Append("%)")
                        .Append(" railHi=").Append(m.RailCodeHighHitCount.ToString(CultureInfo.InvariantCulture))
                        .Append(" (").Append((m.RailCodeHighHitFraction * 100.0).ToString("0.###", CultureInfo.InvariantCulture)).Append("%)");
                if (m.FrequencyHz > 0.0)
                    text.Append(" freq=").Append(m.FrequencyHz.ToString("0.###", CultureInfo.InvariantCulture)).Append("Hz");
                if (m.DutyCyclePercent > 0.0)
                    text.Append(" duty=").Append(m.DutyCyclePercent.ToString("0.###", CultureInfo.InvariantCulture)).Append('%');
                text.Append(" gap=no").Append(railText).Append("; ");
            }
            text.Append("rate=").Append(boundary.SampleRateHz.ToString("0.#", CultureInfo.InvariantCulture))
                .Append("Hz estimated=").Append(store.SampleIndexEstimated ? "yes" : "no");
            return text.ToString();
        }
    }
}
