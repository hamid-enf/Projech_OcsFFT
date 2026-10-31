// ENF Chart Lab — readable, culture-invariant numeric ticks for finite views.
using System;
using System.Globalization;

namespace Enf.OcsFFT.Charting.Native
{
    public sealed class NativeAxisTicks
    {
        private readonly double[] _values;
        private readonly string[] _labels;
        private readonly int _digits;
        private readonly double _span;
        private NativeAxisTicks(double[] values, string[] labels, int digits, double span)
        { _values = values; _labels = labels; _digits = digits; _span = span; }
        public int Count { get { return _values.Length; } }
        public double ValueAt(int i) { return _values[i]; }
        public string LabelAt(int i) { return _labels[i]; }
        // At a large offset, representable ticks can be unevenly spaced by
        // an ULP. Place each label at its actual data coordinate, not its
        // nominal subdivision index.
        public double FractionAt(int i) { return (_values[i] - _values[0]) / _span; }

        /// <summary>Use as many as five representably distinct ticks. Choose
        /// enough decimals to distinguish them and keep rounding below 1% of
        /// a tick step; fall back to round-trip notation when needed.</summary>
        public static NativeAxisTicks Create(double min, double max)
        {
            if (!NativeTrace.IsBounded(min) || !NativeTrace.IsBounded(max) || max - min < NativeTrace.MinimumSpan)
                throw new ArgumentException("Axis range must be finite, bounded and nonempty.");
            double span = max - min;
            int[] subdivisions = { 4, 2, 1 };
            foreach (int divisions in subdivisions)
            {
                var values = new double[divisions + 1];
                bool distinct = true;
                for (int i = 0; i <= divisions; i++)
                {
                    values[i] = i == divisions ? max : min + span * (i / (double)divisions);
                    if (i > 0 && values[i] <= values[i - 1]) distinct = false;
                }
                if (!distinct) continue;
                double minStep = span;
                for (int i = 1; i < values.Length; i++) minStep = Math.Min(minStep, values[i] - values[i - 1]);
                for (int digits = 0; digits <= 15; digits++)
                {
                    var labels = new string[values.Length];
                    bool accurate = true;
                    double previous = double.NegativeInfinity;
                    for (int i = 0; i < values.Length; i++)
                    {
                        labels[i] = Fixed(values[i], digits);
                        double parsed;
                        if (!double.TryParse(labels[i], NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                            || parsed <= previous || Math.Abs(parsed - values[i]) > minStep * 0.01)
                        { accurate = false; break; }
                        previous = parsed;
                    }
                    if (accurate) return new NativeAxisTicks(values, labels, digits, span);
                }
                var roundTrip = new string[values.Length];
                for (int i = 0; i < values.Length; i++) roundTrip[i] = RoundTrip(values[i]);
                return new NativeAxisTicks(values, roundTrip, -1, span);
            }
            throw new ArgumentException("Axis has no distinct endpoints.");
        }

        /// <summary>A viewport position, not a sampled value or measurement.</summary>
        public string FormatPosition(double value)
        {
            if (!NativeTrace.IsFinite(value)) return "—";
            if (_digits < 0) return RoundTrip(value);
            string text = Fixed(value, Math.Min(15, _digits + 2));
            double parsed;
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed)
                && Math.Abs(parsed - value) <= _span / 10000.0 ? text : RoundTrip(value);
        }

        private static string Fixed(double value, int digits)
        {
            if (value == 0.0) return "0";
            string format = digits == 0 ? "0" : "0." + new string('#', digits);
            return value.ToString(format, CultureInfo.InvariantCulture);
        }
        private static string RoundTrip(double value)
        { return value == 0.0 ? "0" : value.ToString("G17", CultureInfo.InvariantCulture); }
    }
}
