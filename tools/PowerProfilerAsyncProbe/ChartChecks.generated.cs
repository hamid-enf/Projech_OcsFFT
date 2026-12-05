// Generated test-only NativeFftChart extraction; not WPF.
using System;
using Enf.OcsFFT.Core.Power;

// These setter bodies are extracted from NativeFftChart. WPF/native rendering
// helpers are no-op fakes; this checks prepared projection and validation.
internal static class ProfilerChartChecks
{
    private enum LineKind { None = 0, Uniform = 1, Parametric = 2 }
    private const int LineCount = 9;

    private sealed class LineState
    {
        public LineKind Kind;
        public double[] UniformY;
        public double X0, Dx;
        public double[] ParamX, ParamY;
    }

    private sealed class Chart
    {
        private readonly LineState[] _lines = new LineState[LineCount];
        private readonly double[][] _preparedXScratch = new double[LineCount][];
        private bool _autoX, _autoY, _autoStickyZoom, _userZoomed;
        private bool _overviewVisible, _overviewDirty;

        public Chart()
        {
            for (int i = 0; i < _lines.Length; i++) _lines[i] = new LineState();
        }

        private void ComputeUniformBounds(LineState line) { }
        private void ComputeParametricBounds(LineState line) { }
        private void FitDataBounds(bool fitX, bool fitY) { }
        private void InvalidatePlot() { }
        private void InvalidatePlot(bool liveDataUpdate) { }
        private void ClearLine(int line) { _lines[line] = new LineState(); }

public void SetLineData(int line, double[] samples, double sampleRateHz, double x0, int maxPoints)
        {
            if (line < 0 || line >= LineCount) return;
            if (samples == null) throw new ArgumentNullException("samples");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (double.IsNaN(x0) || double.IsInfinity(x0)) x0 = 0.0;

            var ls = _lines[line];
            ls.Kind = LineKind.Uniform;
            ls.UniformY = samples;
            ls.X0 = x0;
            ls.Dx = 1.0 / sampleRateHz;
            ls.ParamX = null;
            ls.ParamY = null;
            ComputeUniformBounds(ls);

            if ((_autoX || _autoY) && !(_autoStickyZoom && _userZoomed))
            {
                FitDataBounds(_autoX, _autoY);
            }
            InvalidatePlot(true);
            if (_overviewVisible) _overviewDirty = true;
        }
public void SetParametricData(int line, double[] xs, double[] ys)
        {
            if (line < 0 || line >= LineCount) return;
            if (xs == null || ys == null)
            {
                ClearLine(line);
                return;
            }
            var ls = _lines[line];
            ls.Kind = LineKind.Parametric;
            ls.ParamX = xs;
            ls.ParamY = ys;
            ls.UniformY = null;
            ComputeParametricBounds(ls);

            if ((_autoX || _autoY) && !(_autoStickyZoom && _userZoomed))
            {
                FitDataBounds(_autoX, _autoY);
            }
            InvalidatePlot(true);
            if (_overviewVisible) _overviewDirty = true;
        }
public void SetPreparedStaticData(int line, double[] values, int sourceCount,
            int stride, double sampleRateHz, double t0Seconds)
        {
            if (line < 0 || line >= LineCount) return;
            if (values == null) throw new ArgumentNullException("values");
            if (sourceCount < 1 || stride < 1 || stride > sourceCount)
                throw new ArgumentOutOfRangeException("sourceCount", "A positive source and valid stride are required.");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (double.IsNaN(t0Seconds) || double.IsInfinity(t0Seconds))
                throw new ArgumentOutOfRangeException("t0Seconds");
            long bucketCount = ((long)sourceCount + stride - 1) / stride;
            long expected = stride == 1 ? bucketCount : bucketCount * 2;
            if (expected > 40000 || values.Length != expected)
                throw new ArgumentException("Prepared static values have an invalid shape or exceed the 40,000-point limit.", "values");
            double lastX = t0Seconds + ((bucketCount - 1) * stride) / sampleRateHz;
            if (double.IsNaN(lastX) || double.IsInfinity(lastX))
                throw new ArgumentException("The prepared static time axis is outside the supported range.", "sampleRateHz");
            for (int i = 0; i < values.Length; i++)
                if (double.IsNaN(values[i]) || double.IsInfinity(values[i]))
                    throw new ArgumentException("Prepared static values must be finite.", "values");

            if (stride == 1)
            {
                SetLineData(line, values, sampleRateHz, t0Seconds, values.Length);
                return;
            }
            double[] x = _preparedXScratch[line];
            if (x == null || x.Length != values.Length)
            {
                x = new double[values.Length];
                _preparedXScratch[line] = x;
            }
            for (int bucket = 0; bucket < bucketCount; bucket++)
            {
                double bx = t0Seconds + ((long)bucket * stride) / sampleRateHz;
                x[bucket * 2] = bx;
                x[bucket * 2 + 1] = bx;
            }
            SetParametricData(line, x, values);
        }

        public bool IsUniform(double[] expectedValues, double origin, double sampleRateHz)
        {
            LineState line = _lines[0];
            return line.Kind == LineKind.Uniform
                && object.ReferenceEquals(line.UniformY, expectedValues)
                && line.ParamX == null && line.ParamY == null
                && Same(line.X0, origin) && Same(line.Dx, 1.0 / sampleRateHz);
        }

        public bool IsParametric(double[] expectedX, double[] expectedY)
        {
            LineState line = _lines[0];
            return line.Kind == LineKind.Parametric
                && line.UniformY == null
                && object.ReferenceEquals(line.ParamX, expectedX)
                && object.ReferenceEquals(line.ParamY, expectedY);
        }

        public bool MatchesProjection(double[] samples, PowerProfileTrace trace,
            int maxBuckets, double sampleRateHz, double origin)
        {
            if (samples == null || trace == null || samples.Length < 1 || maxBuckets < 1) return false;
            int stride = (int)(((long)samples.Length + maxBuckets - 1) / maxBuckets);
            int buckets = (int)(((long)samples.Length + stride - 1) / stride);
            int expectedLength = stride == 1 ? buckets : buckets * 2;
            if (trace.SourceCount != samples.Length || trace.Stride != stride
                || trace.Values.Length != expectedLength || trace.Values.Length > 2 * maxBuckets)
                return false;

            if (stride == 1)
            {
                for (int i = 0; i < samples.Length; i++)
                {
                    if (!Same(trace.Values[i], samples[i])) return false;
                }
                return IsUniform(trace.Values, origin, sampleRateHz);
            }

            var expectedX = new double[expectedLength];
            for (int bucket = 0; bucket < buckets; bucket++)
            {
                int start = bucket * stride;
                int end = (int)Math.Min((long)start + stride, samples.Length);
                double lo = samples[start], hi = lo;
                for (int i = start; i < end; i++)
                {
                    double value = samples[i];
                    if (double.IsNaN(value) || double.IsInfinity(value)) return false;
                    if (value < lo) lo = value;
                    if (value > hi) hi = value;
                }
                if (!Same(trace.Values[bucket * 2], lo)
                    || !Same(trace.Values[bucket * 2 + 1], hi)) return false;
                double bucketX = origin + ((long)bucket * stride) / sampleRateHz;
                expectedX[bucket * 2] = bucketX;
                expectedX[bucket * 2 + 1] = bucketX;
            }
            return IsParametric(expectedX, trace.Values);
        }
    }

    private static int passed, failed;
    private static void Check(bool condition, string name)
    { if (condition) passed++; else { failed++; Console.WriteLine("  [FAIL] chart extraction: " + name); } }
    private static bool Same(double a, double b)
    { return BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b); }
    private static bool Same(double[] a, double[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (!Same(a[i], b[i])) return false;
        return true;
    }
    private static bool Throws(Action action)
    {
        try { action(); return false; }
        catch (ArgumentException) { return true; }
    }

    public static int Run(out int failures)
    {
        passed = failed = 0;
        try
        {
            var random = new Random(20261030);
            bool all = true; int firstMismatch = -1; int comparisons = 0;
            for (int test = 0; test < 1200; test++)
            {
                int count = 1 + random.Next(1000), budget = 1 + random.Next(1000);
                var input = new double[count];
                for (int i = 0; i < input.Length; i++)
                    input[i] = (i % 17 == 0) ? -0.0 : (random.Next(-1000, 1001) / 13.0);
                if (input.Length > 5) input[input.Length / 2] = test % 2 == 0 ? 1e6 : -1e6;
                double fs = test % 4 == 0 ? 0.125 : test % 4 == 1 ? 7.0 : test % 4 == 2 ? 65536.0 : 2.3e9;
                double origin = test % 3 == 0 ? -2.75 : test % 3 == 1 ? 0.0 : 112.0;
                PowerProfileTrace trace = PowerProfileTraceBuilder.Prepare(input, budget);
                var chart = new Chart();
                chart.SetPreparedStaticData(0, trace.Values, trace.SourceCount, trace.Stride, fs, origin);
                bool same = chart.MatchesProjection(input, trace, budget, fs, origin);
                comparisons += trace.Values.Length;
                if (!same && all) { all = false; firstMismatch = test; }
            }
            Check(all, "1,200 NativeFftChart projections match prepared values and time coordinates (first mismatch " + firstMismatch + ")");
            Console.WriteLine("Native chart projection: 1200 cases, " + comparisons + " prepared values compared bit-for-bit.");
            {
                var input = new[] { 3.0, -0.0, 0.0, -9.0, 2.0, 42.0, 1.0 };
                PowerProfileTrace trace = PowerProfileTraceBuilder.Prepare(input, 2);
                var chart = new Chart();
                chart.SetPreparedStaticData(0, trace.Values, trace.SourceCount, trace.Stride, 4, 0);
                Check(trace.Stride == 4 && trace.Values.Length == 4, "partial final bucket respects the budget and stride");
                Check(trace.Values[0] == -9.0 && trace.Values[1] == 3.0 && trace.Values[2] == 1.0 && trace.Values[3] == 42.0,
                    "each bucket retains its extrema and the narrow spike");
                Check(chart.MatchesProjection(input, trace, 2, 4, 0)
                    && chart.IsParametric(new[] { 0.0, 0.0, 1.0, 1.0 }, trace.Values),
                    "both extrema are projected at their bucket-start time");
            }
            {
                var input = new[] { -0.0, 0.0, 5.0 };
                PowerProfileTrace trace = PowerProfileTraceBuilder.Prepare(input, 10);
                var chart = new Chart();
                chart.SetPreparedStaticData(0, trace.Values, trace.SourceCount, trace.Stride, 2, -1);
                Check(trace.Stride == 1 && Same(trace.Values, input), "short input stays exact, including negative zero");
                Check(chart.MatchesProjection(input, trace, 10, 2, -1)
                    && chart.IsUniform(trace.Values, -1, 2), "uniform trace preserves values, origin and sample rate");
            }
            {
                var chart = new Chart(); var valid = new[] { 1.0, 2.0 };
                chart.SetPreparedStaticData(0, valid, 2, 1, 10, 0);
                Check(chart.IsUniform(valid, 0, 10), "valid uniform baseline accepted");
                Check(Throws(delegate { chart.SetPreparedStaticData(0, null, 2, 1, 10, 0); }), "null values refused");
                Check(Throws(delegate { chart.SetPreparedStaticData(0, valid, 2, 0, 10, 0); }), "zero stride refused");
                Check(Throws(delegate { chart.SetPreparedStaticData(0, valid, 2, 3, 10, 0); }), "stride longer than source refused");
                Check(Throws(delegate { chart.SetPreparedStaticData(0, valid, 3, 1, 10, 0); }), "wrong array shape refused");
                Check(Throws(delegate { chart.SetPreparedStaticData(0, new double[40001], 40001, 1, 10, 0); }), "over-budget prepared array refused");
                Check(Throws(delegate { chart.SetPreparedStaticData(0, new[] { 0.0, double.NaN }, 2, 1, 10, 0); }), "NaN refused");
                Check(Throws(delegate { chart.SetPreparedStaticData(0, new[] { 0.0, double.PositiveInfinity }, 2, 1, 10, 0); }), "infinity refused");
                Check(Throws(delegate { chart.SetPreparedStaticData(0, valid, 2, 1, 0, 0); }), "zero rate refused");
                Check(Throws(delegate { chart.SetPreparedStaticData(0, valid, 2, 1, 10, double.NaN); }), "nonfinite origin refused");
                Check(Throws(delegate { chart.SetPreparedStaticData(0, valid, 2, 1, double.Epsilon, 0); }), "unrepresentable last X refused");
                chart.SetPreparedStaticData(-1, valid, 2, 1, 10, 0);
                chart.SetPreparedStaticData(LineCount, valid, 2, 1, 10, 0);
                Check(chart.IsUniform(valid, 0, 10), "invalid calls and line indices leave the prior chart state untouched");
            }
        }
        catch (Exception ex) { failed++; Console.WriteLine("  [FAIL] chart extraction exception: " + ex); }
        failures = failed; return passed;
    }
}
