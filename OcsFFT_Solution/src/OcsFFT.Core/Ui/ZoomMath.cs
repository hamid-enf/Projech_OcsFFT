// =====================================================================
// ENF OcsFFT — Core / Ui / ZoomMath.cs
// ---------------------------------------------------------------------------
// Stage 7.0: the zoom-step math shared by every chart facade's zoom
// toolbar — zoom around the viewport centre, guarded against degenerate
// ranges and non-finite factors. Verified by mirror70 before the C#.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Ui
{
    /// <summary>Centre-preserving viewport zoom arithmetic.</summary>
    public static class ZoomMath
    {
        /// <summary>
        /// Zoom the range [min, max] by <paramref name="factor"/> around its
        /// centre (factor &lt; 1 zooms in). Degenerate/inverted ranges and
        /// non-finite or non-positive factors are honest no-ops.
        /// </summary>
        public static void ZoomRange(double min, double max, double factor,
            out double newMin, out double newMax)
        {
            if (min >= max || double.IsNaN(factor) || double.IsInfinity(factor) || factor <= 0)
            {
                newMin = min;
                newMax = max;
                return;
            }
            double center = (min + max) / 2.0;
            double span = (max - min) * factor;
            newMin = center - span / 2.0;
            newMax = center + span / 2.0;
        }
    }
}
