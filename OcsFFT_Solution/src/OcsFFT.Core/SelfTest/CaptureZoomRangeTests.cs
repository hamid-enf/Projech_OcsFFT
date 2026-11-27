// CAP-D70..D71: numeric and retained-window geometry for file Zoom.
// Synthetic Core only; not WPF, a board, or proof of physical continuity.
using System;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.Core
{
    internal static class CaptureZoomRangeTests
    {
        private static bool Selects(int n, double fs, double t0, bool cursors, double a, double b,
            int expectedStart, int expectedLength)
        {
            int start, length; string refusal;
            return CaptureZoomRange.TrySelect(n, fs, t0, cursors, a, b, out start, out length, out refusal)
                && start == expectedStart && length == expectedLength && refusal == null;
        }
        private static bool Refuses(int n, double fs, double t0, bool cursors, double a, double b)
        {
            int start, length; string refusal;
            return !CaptureZoomRange.TrySelect(n, fs, t0, cursors, a, b, out start, out length, out refusal)
                && start == 0 && length == 0 && !string.IsNullOrEmpty(refusal);
        }

        public static void Run()
        {
            SelfTestHost.Check(Selects(2, 1, 0, false, 0, 0, 0, 2),
                "CAP-D70: a two-sample file window is selectable");
            SelfTestHost.Check(Selects(4, 10, 0, false, 0, 0, 0, 4),
                "CAP-D70: a short window selects its own samples, not an old ring");
            SelfTestHost.Check(Selects(32, 1, 0, false, 0, 0, 0, 32),
                "CAP-D70: exactly 32 samples fill the default range");
            SelfTestHost.Check(Selects(64, 1, 0, false, 0, 0, 16, 32),
                "CAP-D70: a 64-sample window selects the central 32");
            SelfTestHost.Check(Selects(65, 1, 0, false, 0, 0, 16, 32),
                "CAP-D70: an odd window has a deterministic left-centred range");
            SelfTestHost.Check(Selects(512, 1, 0, false, 0, 0, 224, 64),
                "CAP-D70: a larger default range is one eighth of the current view");
            SelfTestHost.Check(Selects(int.MaxValue, 1, 0, false, 0, 0, 939524096, 268435455),
                "CAP-D70: selection arithmetic stays in range at Int32.MaxValue");
            SelfTestHost.Check(Refuses(0, 1, 0, false, 0, 0) && Refuses(1, 1, 0, false, 0, 0)
                && Refuses(-1, 1, 0, false, 0, 0),
                "CAP-D70: empty and single-sample windows are refused with a reason");
            SelfTestHost.Check(Selects(64, 1, 0, false, double.NaN, double.PositiveInfinity, 16, 32),
                "CAP-D70: disabled cursors cannot poison the default selection");

            SelfTestHost.Check(Selects(128, 10, 0, true, 4, 5, 40, 11),
                "CAP-D71: cursor endpoints select inclusive file sample positions");
            SelfTestHost.Check(Selects(128, 10, 0, true, 5, 4, 40, 11),
                "CAP-D71: reversed cursors select the same slice");
            SelfTestHost.Check(Selects(20, 2, -3, true, -2.5, -0.5, 1, 5),
                "CAP-D71: trigger-aligned negative origin maps to its own local grid");
            SelfTestHost.Check(Selects(10, 2, 0, true, -5, 1, 0, 3),
                "CAP-D71: a cursor before the window is clipped to its first sample");
            SelfTestHost.Check(Selects(10, 2, 0, true, 4, 99, 8, 2),
                "CAP-D71: a cursor after the window is clipped to its last sample");
            SelfTestHost.Check(Selects(10, 2, 0, true, -99, 99, 0, 10),
                "CAP-D71: a span covering the window selects it without extrapolation");
            SelfTestHost.Check(Selects(10, 2, 0, true, 0.25, 0.75, 1, 2),
                "CAP-D71: half-sample ties round away from zero");
            SelfTestHost.Check(Refuses(10, 2, 0, true, -3, -1),
                "CAP-D71: cursors entirely before the window are refused");
            SelfTestHost.Check(Refuses(10, 2, 0, true, 5, 8),
                "CAP-D71: cursors entirely after the window are refused");
            SelfTestHost.Check(Refuses(10, 2, 0, true, 1, 1),
                "CAP-D71: coincident cursors do not retain a stale plot");
            SelfTestHost.Check(Refuses(10, 2, 0, true, 1, 1.01),
                "CAP-D71: two cursors rounding to one sample are refused");
            SelfTestHost.Check(Refuses(10, 2, 0, true, double.NaN, 1)
                && Refuses(10, 2, 0, true, 1, double.PositiveInfinity),
                "CAP-D71: non-finite cursor times are refused before conversion");
            SelfTestHost.Check(Refuses(10, 0, 0, false, 0, 0) && Refuses(10, -1, 0, false, 0, 0)
                && Refuses(10, double.NaN, 0, false, 0, 0) && Refuses(10, double.PositiveInfinity, 0, false, 0, 0),
                "CAP-D71: invalid and non-finite sample rates are refused");
            SelfTestHost.Check(Refuses(10, 1, double.NaN, false, 0, 0)
                && Refuses(10, 1, double.NegativeInfinity, false, 0, 0),
                "CAP-D71: non-finite file time origins are refused");
            SelfTestHost.Check(Refuses(10, double.Epsilon, 0, false, 0, 0),
                "CAP-D71: an overflowing last sample time is refused");
            SelfTestHost.Check(Refuses(2, double.MaxValue, 1, true, 1, 2),
                "CAP-D71: a time grid collapsed by floating-point precision is refused");
            SelfTestHost.Check(Refuses(2, double.MaxValue, 1, false, 0, 0),
                "CAP-D71: default Zoom also refuses a collapsed floating-point time grid");
            SelfTestHost.Check(Refuses(3, 1e-308, -1e308, true, 0, 1e308),
                "CAP-D71: overflowing cursor subtraction is refused before casting");
        }
    }
}
