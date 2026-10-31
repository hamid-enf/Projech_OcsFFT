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
}
