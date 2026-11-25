// ENF Chart Lab — span-based time tick units. Coordinates remain seconds.
using System;
using System.Globalization;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>Time labels use one SI unit for the visible span, like the
    /// production time axis (s, ms, µs, ns). The underlying ticks remain in
    /// seconds. If scaling would lose a distinct or accurate value, retain
    /// the existing round-trip-safe seconds labels instead.</summary>
    public sealed class NativeTimeTicks
    {
        private readonly NativeAxisTicks _ticks;
        private readonly string[] _labels;
        private NativeTimeTicks(NativeAxisTicks ticks, string unit, double scale, string[] labels)
        { _ticks = ticks; Unit = unit; ScaleSeconds = scale; _labels = labels; }
        public int Count { get { return _ticks.Count; } }
        public string Unit { get; private set; }
        public double ScaleSeconds { get; private set; }
        public double ValueAt(int i) { return _ticks.ValueAt(i); }
        public double FractionAt(int i) { return _ticks.FractionAt(i); }
        public string LabelAt(int i) { return _labels[i]; }

        public static NativeTimeTicks Create(double min, double max)
        {
            NativeAxisTicks ticks = NativeAxisTicks.Create(min, max);
            double span = max - min;
            string unit; double scale;
            if (span >= 1.0) { unit = "s"; scale = 1.0; }
            else if (span >= 1e-3) { unit = "ms"; scale = 1e-3; }
            else if (span >= 1e-6) { unit = "µs"; scale = 1e-6; }
            else { unit = "ns"; scale = 1e-9; }
            double step = double.PositiveInfinity;
            for (int i = 1; i < ticks.Count; i++) step = Math.Min(step, ticks.ValueAt(i) - ticks.ValueAt(i - 1));
            for (int digits = 0; digits <= 15; digits++)
            {
                string pattern = digits == 0 ? "0" : "0." + new string('#', digits);
                var labels = new string[ticks.Count];
                double previous = double.NegativeInfinity;
                bool exact = true;
                for (int i = 0; i < ticks.Count; i++)
                {
                    double value = ticks.ValueAt(i);
                    double scaled = value / scale;
                    string number = scaled == 0.0 ? "0" : scaled.ToString(pattern, CultureInfo.InvariantCulture);
                    if (number == "-0") number = "0";
                    double parsed;
                    if (!double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                        || parsed <= previous || Math.Abs(parsed * scale - value) > step * 0.01)
                    { exact = false; break; }
                    previous = parsed;
                    labels[i] = number + " " + unit;
                }
                if (exact) return new NativeTimeTicks(ticks, unit, scale, labels);
            }
            // Extreme offsets can lose precision under scaling; the original
            // ticks already enforce distinct, accurate seconds labels.
            var seconds = new string[ticks.Count];
            for (int i = 0; i < ticks.Count; i++) seconds[i] = ticks.LabelAt(i) + " s";
            return new NativeTimeTicks(ticks, "s", 1.0, seconds);
        }
    }
}
