// ENF Chart Lab — validated range and shared X-axis navigation, independent of WPF.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    public struct NativeViewport
    {
        public double XMin { get; private set; }
        public double XMax { get; private set; }
        public double YMin { get; private set; }
        public double YMax { get; private set; }
        public double XSpan { get { return XMax - XMin; } }
        public double YSpan { get { return YMax - YMin; } }

        public bool IsValid
        {
            get
            {
                return NativeTrace.IsBounded(XMin) && NativeTrace.IsBounded(XMax)
                    && NativeTrace.IsBounded(YMin) && NativeTrace.IsBounded(YMax)
                    && XSpan >= NativeTrace.MinimumSpan && YSpan >= NativeTrace.MinimumSpan;
            }
        }

        public static bool TryCreate(double xMin, double xMax, double yMin, double yMax,
            out NativeViewport viewport)
        {
            viewport = new NativeViewport { XMin = xMin, XMax = xMax, YMin = yMin, YMax = yMax };
            if (viewport.IsValid) return true;
            viewport = default(NativeViewport);
            return false;
        }
    }

    public static class NativeNavigation
    {
        // X-only public API and two-axis gestures share the same bounded
        // fit-relative domain, minimum span and anchored zoom calculation.
        public static bool TryZoomX(NativeViewport view, double dataMin, double dataMax,
            double anchorFraction, double factor, out NativeViewport result)
        {
            result = view;
            double low, high, x0, x1;
            NativeViewport next;
            if (!view.IsValid || !NativeAxisMath.Bounds(dataMin, dataMax, out low, out high)
                || !NativeAxisMath.AxisZoom(view.XMin, view.XMax, dataMax - dataMin, low, high,
                    anchorFraction, factor, out x0, out x1)) return false;
            if (!NativeViewport.TryCreate(x0, x1, view.YMin, view.YMax, out next)) return false;
            result = next; return true;
        }

        public static bool TryPanX(NativeViewport view, double dataMin, double dataMax,
            double shift, out NativeViewport result)
        {
            result = view;
            double low, high, x0, x1;
            NativeViewport next;
            if (!view.IsValid || !NativeAxisMath.Bounds(dataMin, dataMax, out low, out high)
                || !NativeAxisMath.AxisPan(view.XMin, view.XMax, low, high, shift, out x0, out x1)) return false;
            if (!NativeViewport.TryCreate(x0, x1, view.YMin, view.YMax, out next)) return false;
            result = next; return true;
        }
    }
}
