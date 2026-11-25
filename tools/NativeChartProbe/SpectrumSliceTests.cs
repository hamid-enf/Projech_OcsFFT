// Native FFT viewport copy tests: synthetic arrays, no WPF or capture claim.
using System;
using Enf.OcsFFT.Charting.Native;
internal static partial class Program
{
    private static bool RejectSpectrum(double[] x, double[] y, double min, double max)
    {
        try { NativeSpectrumSlice.FromVisible(x, y, min, max); return false; }
        catch (ArgumentException) { return true; }
    }
    private static void SpectrumSliceTests()
    {
        const int total = 20000; var x = new double[total]; var y = new double[total];
        for (int i = 0; i < total; i++) { x[i] = i * 48000.0 / 262144.0; y[i] = -100 + i * .001; }
        var snap = NativeSpectrumSlice.FromVisible(x, y, x[2001], x[2010]);
        bool exact = snap.FirstBin == 2001 && snap.Count == 10 && snap.TotalBins == total;
        for (int i = 0; i < snap.Count; i++) exact &= snap.Trace.XAt(i) == x[i + 2001] && snap.Trace.YAt(i) == y[i + 2001];
        Check(exact, "FFT slice uses inclusive actual bin frequencies and copies every selected value");
        double original = snap.Trace.YAt(0); x[2001] = -1; y[2001] = 42;
        Check(snap.Trace.YAt(0) == original && snap.Trace.XAt(0) > 0, "FFT snapshot cannot alias later source mutation");
        x[2001] = 2001 * 48000.0 / 262144.0; y[2001] = original;
        y[2005] = double.NaN; y[2006] = double.NegativeInfinity;
        var gaps = NativeSpectrumSlice.FromVisible(x, y, x[2000], x[2009]);
        Check(double.IsNaN(gaps.Trace.YAt(5)) && double.IsNegativeInfinity(gaps.Trace.YAt(6))
            && gaps.Response.UnknownCount == 1 && gaps.Response.NegativeInfinityCount == 1,
            "FFT nonfinite source bins remain nonfinite gaps without a replacement floor");
        var empty = new[] { double.NaN, double.PositiveInfinity };
        var allUnknown = NativeSpectrumSlice.FromVisible(new[] { 1.0, 2.0 }, empty, 1, 2);
        double min, max; Check(!allUnknown.Response.TryGetPaddedFiniteDbRange(out min, out max)
            && double.IsNaN(min) && double.IsNaN(max), "all-unknown bins never invent a finite source range");
        Check(RejectSpectrum(x, y, x[0], x[8192]) && !RejectSpectrum(x, y, x[0], x[8191]),
            "8193 visible bins refuse; 8192 remain exact without cropping");
        Check(RejectSpectrum(x, y, x[1], x[1] + (x[2] - x[1]) * .1)
            && RejectSpectrum(x, y, double.NaN, 1) && RejectSpectrum(x, y, 3, 2)
            && RejectSpectrum(new[] { 1.0, 2.0 }, new[] { 1.0 }, 1, 2),
            "zero/one bin, invalid range and mismatched arrays refuse explicitly");
        var random = new Random(435); bool all = true;
        for (int trial = 0; trial < 500; trial++)
        {
            int begin = random.Next(total - 500), count = random.Next(2, 500);
            double a = x[begin] + (x[begin + 1] - x[begin]) * .37;
            double b = x[begin + count] - (x[begin + count] - x[begin + count - 1]) * .17;
            int first = -1, last = -1;
            for (int i = 0; i < total; i++) if (x[i] >= a && x[i] <= b) { if (first < 0) first = i; last = i; }
            var got = NativeSpectrumSlice.FromVisible(x, y, a, b);
            all &= got.FirstBin == first && got.Count == last - first + 1;
            for (int i = 0; i < got.Count; i++)
                all &= got.Trace.XAt(i) == x[first + i] && (double.IsNaN(y[first + i]) ? double.IsNaN(got.Trace.YAt(i)) : got.Trace.YAt(i) == y[first + i]);
        }
        Check(all, "500 independently scanned FFT intervals preserve exact indices and bin values");
    }
}
