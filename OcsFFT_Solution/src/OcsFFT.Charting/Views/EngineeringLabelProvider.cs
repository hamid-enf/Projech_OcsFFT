// =====================================================================
// ENF OcsFFT — Charting / Views / EngineeringLabelProvider.cs
// ---------------------------------------------------------------------
// R198 (the chart epoch, wave 1): THE SI-PREFIXED AXIS LABELS — the
// Charting half of Core/Units/EngineeringFormat (the mirror-pinned
// arithmetic). Every analysis window's axes render through this
// provider: "1 k", "100 µ", "24 M" ticks under a titled axis
// ("Frequency (Hz)") — never again a unitless axis or a near-zero
// value printed as a bare "0".
//
// AxisTickStyle:
//   * Plain    — dB, degrees, samples: the trimmed value, no prefix;
//   * Si       — the decade-scaled number + prefix (Hz, V, s, Ω);
//   * LogDecade — the axis DATA is log10(x) (the FRA/Bode and the
//     impedance sweeps): the tick raises 10^value FIRST, then formats
//     in SI — the axis reads "100", "1 k", "10 k" while the plot
//     geometry stays log-linear. No LogarithmicNumericAxis needed,
//     no data change, one honest relabel.
//
// Derives from NumericLabelProvider (the concrete default) so the
// whole default surface stays intact — only the two Format methods
// are overridden. Verified v8 API: NumericLabelProvider.FormatLabel(
// IComparable) / FormatCursorLabel(IComparable), AxisCore.LabelProvider.
// =====================================================================

using System;
using System.Globalization;
using Enf.OcsFFT.Core.Units;
using SciChart.Charting.Visuals.Axes.LabelProviders;

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>How an axis renders its tick numbers.</summary>
    public enum AxisTickStyle
    {
        /// <summary>The trimmed value, no prefix (dB, degrees,
        /// samples, unitless).</summary>
        Plain = 0,
        /// <summary>SI decade scaling with the prefix attached
        /// ("1 k", "100 µ") — the axis title carries the unit.</summary>
        Si = 1,
        /// <summary>The data is log10(x): the tick shows 10^value in
        /// SI ("100", "1 k") — the log-frequency axes.</summary>
        LogDecade = 2
    }

    /// <summary>The engineering-unit label provider: SI-prefixed
    /// ticks for every analysis axis, riding Core's mirror-pinned
    /// EngineeringFormat.</summary>
    public sealed class EngineeringLabelProvider : NumericLabelProvider
    {
        private readonly AxisTickStyle _style;

        /// <summary>Build the provider for one axis's tick style.</summary>
        public EngineeringLabelProvider(AxisTickStyle style)
        {
            _style = style;
        }

        public override string FormatLabel(IComparable dataValue)
        {
            return FormatTick(dataValue);
        }

        public override string FormatCursorLabel(IComparable dataValue)
        {
            return FormatTick(dataValue);
        }

        private string FormatTick(IComparable dataValue)
        {
            double v = Convert.ToDouble(dataValue,
                CultureInfo.InvariantCulture);
            if (_style == AxisTickStyle.LogDecade)
            {
                v = Math.Pow(10.0, v);
            }
            return EngineeringFormat.Tick(v, _style == AxisTickStyle.Si);
        }
    }
}
