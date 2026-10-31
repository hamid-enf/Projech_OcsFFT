// Display bucket tests; no FFT or acquisition is executed here.
using System;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void SpectrumBarTests()
    {
        double[] x = { 0, 1, 2, 3, 4, 5, 6, 7, 8 };
        double[] y = { -90, -80, -40, -70, -60, -20, -50, -30, -10 };
        var trace = new NativeTrace(x, y, null, NativeTraceMode.Analog);
        var view = View(0, 8, -120, 0);
        var bars = NativeSpectrumBars.Build(trace, view, 4);
        Check(bars.Count == 4 && bars.At(0).Peak == -80 && bars.At(1).Peak == -40
            && bars.At(2).Peak == -20 && bars.At(3).Peak == -10, "bars select largest supplied bin and include the right endpoint");
        Check(Throws(delegate { NativeSpectrumBars.Build(trace, view, 0); })
            && Throws(delegate { NativeSpectrumBars.Build(trace, view, 49); })
            && Throws(delegate { NativeSpectrumBars.Build(trace, default(NativeViewport), 4); }), "bar view and bin cap validated");
        var empty = NativeSpectrumBars.Build(trace, View(20, 30, -120, 0), 4);
        Check(!empty.At(0).HasValue && !empty.At(3).Gap, "out-of-record buckets remain empty");
        var gaps = (double[])y.Clone(); gaps[4] = double.NaN;
        var missing = new NativeTrace(x, gaps, null, NativeTraceMode.Analog);
        var masked = NativeSpectrumBars.Build(missing, view, 8);
        Check(!masked.At(1).Gap && masked.At(2).Gap && masked.At(6).Gap && !masked.At(7).Gap
            && !masked.At(2).HasValue && !masked.At(5).HasValue && masked.At(0).HasValue && masked.At(7).HasValue,
            "gap intervals and neighbours are conservatively masked without inventing maxima");
        Check(missing.YAt(3) == -70 && double.IsNaN(missing.YAt(4)) && missing.YAt(5) == -20,
            "display masking never changes source data");
        var seams = new bool[x.Length]; seams[4] = true;
        var seam = NativeSpectrumBars.Build(new NativeTrace(x, y, seams, NativeTraceMode.Analog), view, 8);
        Check(seam.At(2).Gap && seam.At(5).Gap && !seam.At(2).HasValue, "explicit break masks interval even with finite endpoints");
        Check(Throws(delegate { NativeSpectrumBars.Build(new NativeTrace(x, new double[x.Length], null, NativeTraceMode.DigitalStep), view, 4); }),
            "digital steps cannot be presented as spectrum bars");

        // Brute-force independent bucket membership/max oracle with varied
        // gaps, seams, view offsets and bin counts. Conservative gap expansion
        // is independently checked by marking affected bucket indices.
        var rng = new Random(354); bool ok = true;
        for (int trial = 0; trial < 1400; trial++)
        {
            int n = rng.Next(4, 80), count = rng.Next(1, 49);
            var xx = new double[n]; var yy = new double[n]; var breaks = new bool[n];
            for (int i = 0; i < n; i++)
            {
                xx[i] = i; yy[i] = rng.Next(12) == 0 ? double.NaN : -100 * rng.NextDouble();
                breaks[i] = i > 0 && rng.Next(16) == 0;
            }
            double lo = -5 + rng.NextDouble() * n * .5, hi = lo + 1 + rng.NextDouble() * n;
            var v = View(lo, hi, -120, 0); var source = new NativeTrace(xx, yy, breaks, NativeTraceMode.Analog);
            var actual = NativeSpectrumBars.Build(source, v, count);
            for (int b = 0; b < count; b++)
            {
                bool mask = false, has = false; double maximum = double.NegativeInfinity;
                for (int i = 0; i < n; i++)
                {
                    int own = xx[i] == hi ? count - 1 : (int)Math.Floor((xx[i] - lo) / (hi - lo) * count);
                    if (xx[i] >= lo && xx[i] <= hi && own == b && NativeTrace.IsFinite(yy[i]))
                    { has = true; maximum = Math.Max(maximum, yy[i]); }
                    if (i == 0 || !(breaks[i] || !NativeTrace.IsFinite(yy[i - 1]) || !NativeTrace.IsFinite(yy[i]))) continue;
                    if (xx[i] < lo || xx[i - 1] > hi) continue;
                    int first = Math.Max(0, Math.Min(count - 1, (int)Math.Floor((Math.Max(xx[i - 1], lo) - lo) / (hi - lo) * count)) - 1);
                    int last = Math.Min(count - 1, Math.Min(count - 1, (int)Math.Floor((Math.Min(xx[i], hi) - lo) / (hi - lo) * count)) + 1);
                    if (first <= b && b <= last) mask = true;
                }
                NativeSpectrumBar got = actual.At(b);
                if (got.Gap != mask || got.HasValue != (has && !mask)
                    || (got.HasValue && got.Peak != maximum)) ok = false;
            }
        }
        Check(ok, "1400 randomized bucket summaries match brute-force max and gap oracle");
    }
}
