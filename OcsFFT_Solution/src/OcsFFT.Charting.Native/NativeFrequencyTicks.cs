// Chart Lab frequency labels; coordinates remain Hz and are never resampled.
using System;
using System.Globalization;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>Engineering units for a visible frequency range. The chosen
    /// unit follows absolute frequency, not bandwidth, so a narrow zoom around
    /// a high carrier does not suddenly relabel MHz as Hz. If scaled text would
    /// lose precision, use the existing round-trip-safe ticks in Hz.</summary>
    public sealed class NativeFrequencyTicks
    {
        private readonly NativeAxisTicks _ticks;
        private readonly string[] _labels;
        private NativeFrequencyTicks(NativeAxisTicks ticks, string[] labels)
        { _ticks = ticks; _labels = labels; }
        public int Count { get { return _ticks.Count; } }
        public double FractionAt(int index) { return _ticks.FractionAt(index); }
        public string LabelAt(int index) { return _labels[index]; }

        public static NativeFrequencyTicks Create(double min, double max)
        {
            NativeAxisTicks ticks = NativeAxisTicks.Create(min, max);
            double magnitude = Math.Max(Math.Abs(min), Math.Abs(max));
            string unit; double scale;
            if (magnitude >= 1e9) { unit = "GHz"; scale = 1e9; }
            else if (magnitude >= 1e6) { unit = "MHz"; scale = 1e6; }
            else if (magnitude >= 1e3) { unit = "kHz"; scale = 1e3; }
            else { unit = "Hz"; scale = 1.0; }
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
                if (exact) return new NativeFrequencyTicks(ticks, labels);
            }
            var fallback = new string[ticks.Count];
            for (int i = 0; i < ticks.Count; i++) fallback[i] = ticks.LabelAt(i) + " Hz";
            return new NativeFrequencyTicks(ticks, fallback);
        }
    }
}
