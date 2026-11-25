// Frequency display is a label/projection test, not a signal-analysis oracle.
using System;
using System.Globalization;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    private static void FrequencyTests()
    {
        var hz = NativeFrequencyTicks.Create(0, 800);
        var khz = NativeFrequencyTicks.Create(0, 24000);
        var mhz = NativeFrequencyTicks.Create(9999990, 10000010);
        var ghz = NativeFrequencyTicks.Create(999999999, 1000000000);
        Check(hz.LabelAt(0) == "0 Hz" && hz.LabelAt(hz.Count - 1) == "800 Hz", "frequency labels in Hz");
        Check(khz.LabelAt(0) == "0 kHz" && khz.LabelAt(khz.Count - 1) == "24 kHz", "frequency labels in kHz");
        Check(mhz.LabelAt(0).EndsWith(" MHz") && mhz.LabelAt(mhz.Count - 1).EndsWith(" MHz"),
            "narrow high-frequency view retains carrier unit");
        Check(ghz.LabelAt(0).EndsWith(" GHz") || ghz.LabelAt(0).EndsWith(" Hz"),
            "large-offset frequency uses GHz or safe Hz fallback");
        Check(khz.Count == 5 && Near(khz.FractionAt(0), 0) && Near(khz.FractionAt(4), 1),
            "frequency ticks keep data coordinates and endpoints");
        Check(Throws(delegate { NativeFrequencyTicks.Create(double.NaN, 1); }), "invalid frequency range refused");
        var sample = ChartLabSamples.SpectrumDemo();
        Check(sample.Count == 241 && sample.XAt(0) == 0 && sample.XAt(240) == 24000
            && sample.YAt(12) > sample.YAt(0) + 60 && sample.YAt(48) > sample.YAt(0) + 40,
            "synthetic fixture contains explicitly placed test peaks");

        CultureInfo original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("fr-FR");
            var culture = NativeFrequencyTicks.Create(1100, 2100);
            Check(culture.LabelAt(0).Contains("1.1 kHz") && !culture.LabelAt(0).Contains(","),
                "frequency labels are culture invariant");
        }
        finally { CultureInfo.CurrentCulture = original; }

        // Independent numerical check of every displayed label. Includes narrow
        // views with high offsets, where scaled labels can lose precision.
        var random = new Random(7352); int examined = 0; bool correct = true;
        for (int trial = 0; trial < 2000; trial++)
        {
            double start = random.NextDouble() * 8e8;
            double span = Math.Pow(10, random.NextDouble() * 10 - 4);
            double end = start + span;
            if (end > NativeTrace.CoordinateLimit || end - start < NativeTrace.MinimumSpan) continue;
            NativeAxisTicks underlying = NativeAxisTicks.Create(start, end);
            NativeFrequencyTicks labels = NativeFrequencyTicks.Create(start, end);
            double minStep = end - start;
            for (int i = 1; i < underlying.Count; i++)
                minStep = Math.Min(minStep, underlying.ValueAt(i) - underlying.ValueAt(i - 1));
            double previous = double.NegativeInfinity;
            for (int i = 0; i < labels.Count; i++)
            {
                string label = labels.LabelAt(i);
                int space = label.LastIndexOf(' ');
                if (space < 0) { correct = false; break; }
                string unit = label.Substring(space + 1);
                double scale = unit == "GHz" ? 1e9 : unit == "MHz" ? 1e6 : unit == "kHz" ? 1e3 : unit == "Hz" ? 1.0 : 0.0;
                double parsed;
                if (scale == 0 || !double.TryParse(label.Substring(0, space), NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                    || parsed <= previous || Math.Abs(parsed * scale - underlying.ValueAt(i)) > minStep * 0.0100001
                    || Math.Abs(labels.FractionAt(i) - underlying.FractionAt(i)) > 1e-12)
                { correct = false; break; }
                previous = parsed;
            }
            examined++;
        }
        Check(correct && examined == 2000, "2000 frequency label ranges retain order, coordinates and 1% step accuracy");
    }
    private static void SpectrumBinInspectionTests()
    {
        int index;
        var demo = ChartLabSamples.SpectrumDemo();
        Check(NativeSpectrumInspector.TryMaxKnown(demo, 0, 24000, out index) && index == 12 && demo.XAt(index) == 1200,
            "maximum-known selector returns an original synthetic spectrum bin");
        var sparse = new NativeTrace(new[] { 0.0, 1.0, 2.0, 3.0, 4.0 },
            new[] { -6.0, double.NaN, -2.0, -2.0, double.PositiveInfinity }, new[] { false, false, true, false, false }, NativeTraceMode.Analog);
        Check(NativeSpectrumInspector.TryMaxKnown(sparse, 0, 4, out index) && index == 2
            && NativeSpectrumInspector.TryMaxKnown(sparse, 2.5, 4, out index) && index == 3,
            "spectrum maximum ignores unknown bins, keeps explicit seam bins and resolves ties to the earlier bin");
        Check(!NativeSpectrumInspector.TryMaxKnown(sparse, 3.1, 4.1, out index) && index == -1
            && !NativeSpectrumInspector.TryMaxKnown(null, 0, 1, out index)
            && !NativeSpectrumInspector.TryMaxKnown(sparse, double.NaN, 4, out index)
            && !NativeSpectrumInspector.TryMaxKnown(sparse, 1, 1, out index),
            "all unknown and invalid X ranges refuse a selected maximum");
        var input = ChartLabAnalysis.CalculatedSpectrumFixture(Enf.OcsFFT.Core.Fft.WindowKind.Hann);
        Check(NativeSpectrumInspector.TryMaxKnown(input, 0, 24000, out index) && index == 32 && input.XAt(index) == 1500,
            "calculated synthetic Hann fixture selects its actual 1500 Hz bin");
        bool oracle = true; var rng = new Random(398);
        for (int trial = 0; trial < 1500; trial++)
        {
            int n = rng.Next(2, 200); var x = new double[n]; var y = new double[n]; var breaks = new bool[n];
            for (int i = 0; i < n; i++) { x[i] = i * .5; y[i] = rng.Next(5) == 0 ? double.NaN : rng.Next(-12, 4); breaks[i] = rng.Next(9) == 0; }
            var source = new NativeTrace(x, y, breaks, NativeTraceMode.Analog);
            double left = rng.Next(-2, n) * .5, right = left + rng.Next(1, n) * .5;
            int expected = -1; double max = double.NegativeInfinity;
            for (int i = 0; i < n; i++) if (x[i] >= left && x[i] <= right && !double.IsNaN(y[i]) && (expected < 0 || y[i] > max))
                { expected = i; max = y[i]; }
            bool found = NativeSpectrumInspector.TryMaxKnown(source, left, right, out index);
            oracle &= found == (expected >= 0) && index == expected;
        }
        Check(oracle, "1500 independent random frequency ranges select only original finite bin maxima");
    }
    private static void SpectrumBinCenterTests()
    {
        var trace = new NativeTrace(new[] { 0.0, 1.0, 3.0, 8.0 },
            new[] { -1.0, double.NaN, -20.0, 5.0 }, null, NativeTraceMode.Analog);
        NativeViewport start = View(0, 2, -30, 0), next;
        Check(NativeSpectrumInspector.TryCenterBin(trace, 2, start, out next) && next.XMin == 2 && next.XMax == 4
            && next.YMin == start.YMin && next.YMax == start.YMax,
            "spectrum bin center uses the supplied frequency and retains X scale and Y");
        Check(NativeSpectrumInspector.TryCenterBin(trace, 1, start, out next) && next.XMin == 0 && next.XMax == 2
            && double.IsNaN(trace.YAt(1)), "centering an unknown original bin leaves its value unknown");
        Check(!NativeSpectrumInspector.TryCenterBin(null, 0, start, out next) && (start.XMin == next.XMin && start.XMax == next.XMax && start.YMin == next.YMin && start.YMax == next.YMax)
            && !NativeSpectrumInspector.TryCenterBin(trace, -1, start, out next) && (start.XMin == next.XMin && start.XMax == next.XMax && start.YMin == next.YMin && start.YMax == next.YMax)
            && !NativeSpectrumInspector.TryCenterBin(trace, 4, start, out next) && (start.XMin == next.XMin && start.XMax == next.XMax && start.YMin == next.YMin && start.YMax == next.YMax)
            && !NativeSpectrumInspector.TryCenterBin(trace, 0, default(NativeViewport), out next),
            "invalid spectrum bin centering requests are refused without replacing the previous view");
        NativeViewport bounded = View(-16, 24, -30, 0);
        Check(NativeSpectrumInspector.TryCenterBin(trace, 0, bounded, out next)
            && next.XMin == -16 && next.XMax == 24 && next.XMin + next.XSpan * .5 != trace.XAt(0)
            && next.YMin == bounded.YMin && next.YMax == bounded.YMax,
            "navigation bounds may prevent exact bin centering without changing Y or fabricating data");
        var rng = new Random(1404); bool correct = true;
        for (int trial = 0; trial < 1500; trial++)
        {
            double span = .2 + rng.NextDouble() * 3, left = rng.NextDouble() * (8 - span);
            NativeViewport current = View(left, left + span, -20, 2); int index = rng.Next(trace.Count);
            bool ok = NativeSpectrumInspector.TryCenterBin(trace, index, current, out next);
            double expectedMin = trace.XAt(index) - span * .5;
            correct &= ok && Near(next.XMin, expectedMin) && Near(next.XSpan, span)
                && next.YMin == current.YMin && next.YMax == current.YMax
                && next.XMin <= trace.XAt(index) && next.XMax >= trace.XAt(index);
        }
        Check(correct, "1500 original irregular-bin recenterings match an independent X-only oracle");
    }

}
