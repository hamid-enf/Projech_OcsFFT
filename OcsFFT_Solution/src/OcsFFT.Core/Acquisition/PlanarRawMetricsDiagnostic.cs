using System;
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
                        .Append(m.RailHitLow ? " railLo" : "")
                        .Append(m.RailHitHigh ? " railHi" : "");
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
