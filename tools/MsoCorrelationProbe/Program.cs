// Synthetic data through actual MixedCapture/MixedCorrelationMath product DLL.
// It does not validate physical time alignment or real signal measurements.
using System;
using Enf.OcsFFT.Core.Signals;

internal static class MsoCorrelationProbe
{
    private static int passed, failed;
    private static void Check(string text, bool ok)
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + text); if (ok) passed++; else failed++; }
    private static bool Near(double a, double b) { return Math.Abs(a - b) < 1e-12; }
    private static MixedCapture Capture(double[] analog, uint[] words, int lanes)
    { return new MixedCapture(new[] { analog }, words, 4, lanes); }
    public static int Main()
    {
        double[] a = { -1, -1, 1, 1, -1, -1, 1, 1 };
        uint[] words = { 0, 0, 1, 1, 0, 0, 1, 1 };
        var cap = Capture(a, words, 1); var clean = MixedCorrelationMath.Analyze(cap, 0, 0, true);
        Check("clean single-clock Vpp/RMS and digital duty/frequency remain unchanged", Near(clean.AnalogVpp, 2)
            && Near(clean.AnalogVrms, 1) && Near(clean.AnalogFreqHz, 1) && Near(clean.DigitalDutyPercent, 50)
            && Near(clean.DigitalFreqHz, 1) && clean.DigitalEdgeCount == 3);
        Check("clean correlation pairs previous analog rise and digital strobe", clean.MatchedDelayCount == 2
            && Near(clean.MeanDelaySec, .125) && Near(clean.MinDelaySec, .125) && Near(clean.MaxDelaySec, .125)
            && Near(clean.MeanAnalogAtEdgeV, 1));
        uint[] hidden = { 0, 0, 128, 128, 0, 0, 128, 128 };
        var narrow = MixedCorrelationMath.Analyze(Capture(a, hidden, 1), 0, 7, true);
        Check("a lane outside the capture extent is unavailable, not a hidden bit measurement",
            double.IsNaN(narrow.DigitalDutyPercent) && double.IsNaN(narrow.DigitalFreqHz)
            && narrow.DigitalEdgeCount == 0 && narrow.MatchedDelayCount == 0 && double.IsNaN(narrow.MeanAnalogAtEdgeV));
        var wide = MixedCorrelationMath.Analyze(Capture(a, hidden, 16), 0, 7, true);
        Check("the same lane remains supported on an actual 16-lane capture", Near(wide.DigitalDutyPercent, 50)
            && wide.DigitalEdgeCount == 3 && wide.MatchedDelayCount == 2);
        var absent = MixedCorrelationMath.Analyze(cap, 8, 0, true);
        Check("an absent analog channel returns unknown rather than zero Vpp/RMS",
            double.IsNaN(absent.AnalogVpp) && double.IsNaN(absent.AnalogVrms) && double.IsNaN(absent.AnalogMidV)
            && double.IsNaN(absent.MeanAnalogAtEdgeV) && Near(absent.DigitalDutyPercent, 50));
        foreach (double invalid in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity, 1e200 })
        {
            var values = (double[])a.Clone(); values[3] = invalid;
            var r = MixedCorrelationMath.Analyze(Capture(values, words, 1), 0, 0, true);
            Check("unsafe analog " + invalid + " invalidates analog/cross-domain results but preserves digital",
                double.IsNaN(r.AnalogVpp) && double.IsNaN(r.AnalogVrms) && double.IsNaN(r.AnalogMidV)
                && double.IsNaN(r.AnalogFreqHz) && double.IsNaN(r.MeanAnalogAtEdgeV)
                && double.IsNaN(r.MeanDelaySec) && r.MatchedDelayCount == 0
                && Near(r.DigitalDutyPercent, 50) && r.DigitalEdgeCount == 3);
        }
        double bound = 0.5 * Math.Sqrt(double.MaxValue / a.Length);
        var atBound = new double[a.Length];
        for (int i = 0; i < atBound.Length; i++) atBound[i] = (i % 2 == 0 ? -bound : bound);
        var boundary = MixedCorrelationMath.Analyze(Capture(atBound, words, 1), 0, 0, true);
        Check("safe RMS magnitude boundary remains finite", !double.IsNaN(boundary.AnalogVrms)
            && !double.IsInfinity(boundary.AnalogVrms) && !double.IsInfinity(boundary.AnalogVpp));
        atBound[0] = bound * 1.01;
        var outside = MixedCorrelationMath.Analyze(Capture(atBound, words, 1), 0, 0, true);
        Check("value above RMS bound is unknown rather than overflow", double.IsNaN(outside.AnalogVrms)
            && double.IsNaN(outside.AnalogVpp) && Near(outside.DigitalDutyPercent, 50));
        var ui = new CorrelationUiBlock { _capture = cap, _captureSegmentLen = 4 };
        string burst = ui.Render();
        Check("actual correlation UI block refuses unknown multi-burst time and seam", burst.Contains("unavailable")
            && burst.Contains("multi-burst") && !burst.Contains("Vpp"));
        ui._captureSegmentLen = 0; string normal = ui.Render();
        Check("actual correlation UI block retains single-capture statistics", normal.Contains("2 Vpp")
            && normal.Contains("50.0% duty") && normal.Contains("n=2"));
        double[] broken = (double[])a.Clone(); broken[3] = double.NaN;
        ui._capture = Capture(broken, words, 1); string invalidText = ui.Render();
        Check("actual correlation UI block marks invalid analog as n/a without hiding digital", invalidText.Contains("n/a (non-finite or excessive analog samples)")
            && invalidText.Contains("50.0% duty") && !invalidText.Contains("n=2"));
        ui._capture = null; Check("actual correlation UI block guides an empty capture", ui.Render().Contains("Capture or open"));
        Console.WriteLine("MSO CORRELATION PROBE: " + passed + " passed / " + failed + " failed");
        return failed == 0 ? 0 : 1;
    }
}
