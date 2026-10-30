// ENF Chart Lab — validated range and X-only navigation, independent of WPF.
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
        // These methods refuse invalid ranges instead of silently inventing a
        // view. Zoom is anchored under the pointer and clamped to the record.
        public static bool TryZoomX(NativeViewport view, double dataMin, double dataMax,
            double anchorFraction, double factor, out NativeViewport result)
        {
            result = view;
            if (!ValidDomain(view, dataMin, dataMax) || !NativeTrace.IsFinite(anchorFraction)
                || anchorFraction < 0.0 || anchorFraction > 1.0
                || !NativeTrace.IsFinite(factor) || factor <= 0.0) return false;
            double dataSpan = dataMax - dataMin;
            double minSpan = Math.Max(NativeTrace.MinimumSpan, dataSpan / 10000.0);
            double wanted = view.XSpan * factor;
            if (!NativeTrace.IsFinite(wanted)) wanted = dataSpan;
            double span = Math.Max(minSpan, Math.Min(dataSpan, wanted));
            double anchor = view.XMin + anchorFraction * view.XSpan;
            double min = anchor - anchorFraction * span;
            min = Math.Max(dataMin, Math.Min(dataMax - span, min));
            double max = Math.Min(dataMax, min + span);
            return NativeViewport.TryCreate(min, max, view.YMin, view.YMax, out result);
        }

        public static bool TryPanX(NativeViewport view, double dataMin, double dataMax,
            double shift, out NativeViewport result)
        {
            result = view;
            if (!ValidDomain(view, dataMin, dataMax) || !NativeTrace.IsFinite(shift)) return false;
            double min = Math.Max(dataMin, Math.Min(dataMax - view.XSpan, view.XMin + shift));
            double max = Math.Min(dataMax, min + view.XSpan);
            return NativeViewport.TryCreate(min, max, view.YMin, view.YMax, out result);
        }

        private static bool ValidDomain(NativeViewport view, double dataMin, double dataMax)
        {
            return view.IsValid && NativeTrace.IsBounded(dataMin) && NativeTrace.IsBounded(dataMax)
                && dataMax - dataMin >= NativeTrace.MinimumSpan
                && view.XMin >= dataMin && view.XMax <= dataMax;
        }
    }
}
