// ENF Chart Lab — pure, clipped display geometry. No SciChart or WPF types.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>One segment in normalized chart coordinates, Y increasing up.</summary>
    public struct NativeSegment
    {
        public double X0 { get; internal set; }
        public double Y0 { get; internal set; }
        public double X1 { get; internal set; }
        public double Y1 { get; internal set; }
    }

    public static class NativeProjection
    {
        /// <summary>Clip actual adjacent samples to the viewport. Never draw
        /// across an explicit break or a non-finite value. Digital changes are
        /// horizontal until the timestamp of the next sample, then vertical.</summary>
        public static List<NativeSegment> Build(NativeTrace trace, NativeViewport view)
        {
            if (trace == null) throw new ArgumentNullException("trace");
            if (!view.IsValid) throw new ArgumentException("Invalid chart viewport.", "view");
            var result = new List<NativeSegment>();
            for (int i = 1; i < trace.Count; i++)
            {
                double y0 = trace.YAt(i - 1), y1 = trace.YAt(i);
                if (trace.BreakBefore(i) || !NativeTrace.IsFinite(y0) || !NativeTrace.IsFinite(y1))
                    continue;
                double x0 = (trace.XAt(i - 1) - view.XMin) / view.XSpan;
                double x1 = (trace.XAt(i) - view.XMin) / view.XSpan;
                double a = (y0 - view.YMin) / view.YSpan;
                double b = (y1 - view.YMin) / view.YSpan;
                if (trace.Mode == NativeTraceMode.DigitalStep)
                {
                    AddClipped(result, x0, a, x1, a);
                    if (a != b) AddClipped(result, x1, a, x1, b);
                }
                else AddClipped(result, x0, a, x1, b);
            }
            return result;
        }

        internal static void AddClipped(List<NativeSegment> result, double x0, double y0, double x1, double y1)
        {
            // Wholly outside the same side cannot affect the viewport.
            if ((x0 < 0.0 && x1 < 0.0) || (x0 > 1.0 && x1 > 1.0)
                || (y0 < 0.0 && y1 < 0.0) || (y0 > 1.0 && y1 > 1.0)) return;
            // Subtracting huge normalized values at an extreme zoom can lose
            // the entire viewport to floating-point cancellation. Refuse such
            // crossings instead of drawing a false, collapsed trace.
            const double maxNormalized = 1048576.0;
            if (Math.Abs(x0) > maxNormalized || Math.Abs(x1) > maxNormalized
                || Math.Abs(y0) > maxNormalized || Math.Abs(y1) > maxNormalized)
                throw new ArgumentException("Trace/viewport exceeds the experimental projection precision limit.");
            double dx = x1 - x0, dy = y1 - y0;
            double low = 0.0, high = 1.0;
            if (!Clip(-dx, x0, ref low, ref high) || !Clip(dx, 1.0 - x0, ref low, ref high)
                || !Clip(-dy, y0, ref low, ref high) || !Clip(dy, 1.0 - y0, ref low, ref high)) return;
            // Round-off at a viewport edge can be a few ulps outside [0,1].
            result.Add(new NativeSegment { X0 = Unit(x0 + low * dx), Y0 = Unit(y0 + low * dy),
                X1 = Unit(x0 + high * dx), Y1 = Unit(y0 + high * dy) });
        }

        private static bool Clip(double p, double q, ref double low, ref double high)
        {
            if (p == 0.0) return q >= 0.0;
            double r = q / p;
            if (p < 0.0) { if (r > high) return false; if (r > low) low = r; }
            else { if (r < low) return false; if (r < high) high = r; }
            return true;
        }

        private static double Unit(double value) { return Math.Max(0.0, Math.Min(1.0, value)); }
    }
}
