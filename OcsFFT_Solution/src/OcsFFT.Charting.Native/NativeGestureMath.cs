// ENF Chart Lab — bounded two-axis gestures and digital lane-window math.
// View coordinates only: no data, acquisition or measurement is modified.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    // One axis primitive is shared by the public X-only navigation API and
    // two-axis gestures, so the product and its probes exercise the same law.
    internal static class NativeAxisMath
    {
        // Allow browsing into blank space while keeping a finite, local lab
        // domain. Fit is the original data viewport, not a measured extent.
        internal static bool Bounds(double fitMin, double fitMax, out double min, out double max)
        {
            min = double.NaN; max = double.NaN;
            if (!NativeTrace.IsBounded(fitMin) || !NativeTrace.IsBounded(fitMax)
                || fitMax - fitMin < NativeTrace.MinimumSpan) return false;
            double span = fitMax - fitMin;
            min = Math.Max(-NativeTrace.CoordinateLimit, fitMin - 2.0 * span);
            max = Math.Min(NativeTrace.CoordinateLimit, fitMax + 2.0 * span);
            return NativeTrace.IsBounded(min) && NativeTrace.IsBounded(max) && max - min >= NativeTrace.MinimumSpan;
        }

        internal static bool AxisPan(double a, double b, double low, double high, double shift,
            out double na, out double nb)
        {
            na = a; nb = b;
            if (!NativeTrace.IsFinite(shift) || a < low || b > high || b <= a) return false;
            if (shift == 0.0) return true;
            double span = b - a;
            na = Math.Max(low, Math.Min(high - span, a + shift));
            nb = Math.Min(high, na + span);
            return NativeTrace.IsBounded(na) && NativeTrace.IsBounded(nb) && nb - na >= NativeTrace.MinimumSpan;
        }

        internal static bool AxisZoom(double a, double b, double fitSpan, double low, double high,
            double anchorFraction, double factor, out double na, out double nb)
        {
            na = a; nb = b;
            if (!NativeTrace.IsFinite(anchorFraction) || anchorFraction < 0.0 || anchorFraction > 1.0
                || !NativeTrace.IsFinite(factor) || factor <= 0.0 || a < low || b > high || b <= a) return false;
            if (factor == 1.0) return true;
            double originalSpan = b - a;
            double minSpan = Math.Max(NativeTrace.MinimumSpan, fitSpan / 10000.0);
            double span = originalSpan * factor;
            if (!NativeTrace.IsFinite(span)) span = high - low;
            span = Math.Max(minSpan, Math.Min(high - low, span));
            double anchor = a + anchorFraction * originalSpan;
            na = Math.Max(low, Math.Min(high - span, anchor - anchorFraction * span));
            nb = Math.Min(high, na + span);
            return NativeTrace.IsBounded(na) && NativeTrace.IsBounded(nb) && nb - na >= NativeTrace.MinimumSpan;
        }

    }

    /// <summary>Arithmetic for cursor positions only; this does not infer
    /// a waveform period or report a measured signal frequency.</summary>
    public static class NativeCursorMath
    {
        public static bool TryReciprocalTime(double a, double b, out double reciprocal)
        {
            reciprocal = double.NaN;
            if (!NativeTrace.IsFinite(a) || !NativeTrace.IsFinite(b)) return false;
            double delta = Math.Abs(b - a);
            if (!NativeTrace.IsFinite(delta) || delta <= 0.0) return false;
            double value = 1.0 / delta;
            if (!NativeTrace.IsFinite(value) || value <= 0.0) return false;
            reciprocal = value; return true;
        }
    }

    public static class NativeGestureMath
    {
        public static bool TryPan(NativeViewport start, NativeViewport fit, double shiftX, double shiftY,
            out NativeViewport result)
        {
            result = start;
            if (!start.IsValid || !fit.IsValid) return false;
            double ylo, yhi, y0, y1;
            NativeViewport horizontal, next;
            if (!NativeNavigation.TryPanX(start, fit.XMin, fit.XMax, shiftX, out horizontal)
                || !NativeAxisMath.Bounds(fit.YMin, fit.YMax, out ylo, out yhi)
                || !NativeAxisMath.AxisPan(start.YMin, start.YMax, ylo, yhi, shiftY, out y0, out y1)
                || !NativeViewport.TryCreate(horizontal.XMin, horizontal.XMax, y0, y1, out next)) return false;
            result = next; return true;
        }

        public static bool TryZoom(NativeViewport start, NativeViewport fit, double anchorX, double anchorY,
            double factorX, double factorY, out NativeViewport result)
        {
            result = start;
            if (!start.IsValid || !fit.IsValid) return false;
            double ylo, yhi, y0, y1;
            NativeViewport horizontal, next;
            if (!NativeNavigation.TryZoomX(start, fit.XMin, fit.XMax, anchorX, factorX, out horizontal)
                || !NativeAxisMath.Bounds(fit.YMin, fit.YMax, out ylo, out yhi)
                || !NativeAxisMath.AxisZoom(start.YMin, start.YMax, fit.YSpan, ylo, yhi, anchorY, factorY, out y0, out y1)
                || !NativeViewport.TryCreate(horizontal.XMin, horizontal.XMax, y0, y1, out next)) return false;
            result = next; return true;
        }
    }

    /// <summary>Digital rows are addressed top-to-bottom; a window is separate
    /// from each lane's 0/1 voltage range and never changes the trace values.</summary>
    public struct NativeLaneWindow
    {
        public double Start { get; private set; }
        public double Span { get; private set; }
        public static NativeLaneWindow Full(int rows)
        {
            if (rows < 1 || rows > 16) throw new ArgumentOutOfRangeException("rows");
            return new NativeLaneWindow { Start = 0.0, Span = rows };
        }
        public static bool TryCreate(double start, double span, int rows, out NativeLaneWindow result)
        {
            result = default(NativeLaneWindow);
            if (rows < 1 || rows > 16 || !NativeTrace.IsFinite(start) || !NativeTrace.IsFinite(span)
                || span < 1.0 || span > rows || start < 0.0 || start > rows - span) return false;
            result = new NativeLaneWindow { Start = start, Span = span }; return true;
        }
        public bool TryPan(int rows, double shift, out NativeLaneWindow result)
        {
            result = this;
            NativeLaneWindow valid;
            if (!TryCreate(Start, Span, rows, out valid) || !NativeTrace.IsFinite(shift)) return false;
            double start = Math.Max(0.0, Math.Min(rows - Span, Start + shift));
            NativeLaneWindow next;
            if (!TryCreate(start, Span, rows, out next)) return false;
            result = next; return true;
        }
        public bool TryZoom(int rows, double anchorFraction, double factor, out NativeLaneWindow result)
        {
            result = this;
            NativeLaneWindow valid;
            if (!TryCreate(Start, Span, rows, out valid) || !NativeTrace.IsFinite(anchorFraction)
                || anchorFraction < 0.0 || anchorFraction > 1.0 || !NativeTrace.IsFinite(factor) || factor <= 0.0) return false;
            if (factor == 1.0) return true;
            double span = Math.Max(1.0, Math.Min(rows, Span * factor));
            double anchor = Start + anchorFraction * Span;
            double start = Math.Max(0.0, Math.Min(rows - span, anchor - anchorFraction * span));
            NativeLaneWindow next;
            if (!TryCreate(start, span, rows, out next)) return false;
            result = next; return true;
        }
    }
}
