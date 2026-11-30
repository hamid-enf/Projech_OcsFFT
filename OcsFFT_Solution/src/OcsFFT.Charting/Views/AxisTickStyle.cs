// =====================================================================
// ENF OcsFFT — Charting / Views / AxisTickStyle.cs
// ---------------------------------------------------------------------
// Shared tick-formatting style enum consumed by native chart controls.
// =====================================================================

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>How an axis renders its tick numbers.</summary>
    public enum AxisTickStyle
    {
        /// <summary>The trimmed value, no prefix (dB, degrees, samples, unitless).</summary>
        Plain = 0,
        /// <summary>SI decade scaling with the prefix attached ("1 k", "100 µ").</summary>
        Si = 1,
        /// <summary>The data is log10(x): the tick shows 10^value in SI ("100", "1 k").</summary>
        LogDecade = 2,
        /// <summary>Time in seconds scaled dynamically from the visible span (s/ms/µs/ns).</summary>
        Time = 3
    }
}
