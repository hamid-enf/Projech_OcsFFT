// Generated test-only chart extraction; not WPF or SciChart.
using System;
using Enf.OcsFFT.Core.Power;

// The method bodies below are extracted from SimpleLineChart, while the
// series and mirror are fakes capturing the handoff. They are not SciChart.
internal static class ProfilerChartChecks
{
    private sealed class XyDataSeries<TX, TY> { }
    private sealed class FakeLine { public object DataSeries; }
    private sealed class Chart
    {
        private readonly FakeLine[] _lines = { new FakeLine() };
        public double[] X, Y, Mirror;
        public double MirrorOrigin, MirrorDx;
        public int RestoreCount, AppendCount, Updates;
        private void CheckLine(int line) { if (line != 0) throw new ArgumentOutOfRangeException("line"); }
        private void RestoreCaptureTraceMode(int line) { RestoreCount++; }
        private void AppendCapped(XyDataSeries<double, double> series, double[] xs, double[] ys, bool unsorted, string label)
        {
            if (unsorted || label != "static") throw new InvalidOperationException("unexpected chart handoff");
            AppendCount++; X = (double[])xs.Clone(); Y = (double[])ys.Clone();
        }
        private void MirrorStatic(int line, double[] ys, double origin, double dx)
        { Mirror = (double[])ys.Clone(); MirrorOrigin = origin; MirrorDx = dx; }
        private void UpdateNavRegion() { Updates++; }
public void SetLineData(int line, double[] samples, double sampleRateHz, double t0Seconds, int maxPoints)
        {
            CheckLine(line);
            if (samples == null) throw new ArgumentNullException("samples");
            // GPT-F10: NaN passed '<= 0' and +Inf passed everything — the LOCAL finite gate (the layering ask: no Core dependency for one condition)
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
            {
                throw new ArgumentOutOfRangeException("sampleRateHz");
            }

            RestoreCaptureTraceMode(line);
            int stride = Math.Max(1, (int)Math.Ceiling((double)samples.Length / Math.Max(1, maxPoints)));
            int drawn = (samples.Length + stride - 1) / stride;

            var series = new XyDataSeries<double, double>();
            double[] x;
            double[] y;
            if (stride == 1)
            {
                // Exact: every sample is a point.
                x = new double[drawn];
                y = new double[drawn];
                for (int i = 0; i < drawn; i++)
                {
                    x[i] = t0Seconds + i / sampleRateHz;
                    y[i] = samples[i];
                }
            }
            else
            {
                // R71: MIN/MAX ENVELOPE decimation. The old stride sampling
                // took ONE sample per bucket, so a narrow spike between
                // strides vanished (a single high spectrum bin, a glitch).
                // Two points per bucket (min, max at the bucket's x) can
                // never hide anything: any excursion becomes a vertical
                // line — the honest scope display. Cost: <= 2*maxPoints.
                x = new double[drawn * 2];
                y = new double[drawn * 2];
                for (int b = 0; b < drawn; b++)
                {
                    int start = b * stride;
                    int end = Math.Min(start + stride, samples.Length);
                    double lo = samples[start];
                    double hi = lo;
                    for (int i = start + 1; i < end; i++)
                    {
                        if (samples[i] < lo) lo = samples[i];
                        if (samples[i] > hi) hi = samples[i];
                    }
                    double bx = t0Seconds + start / sampleRateHz;
                    x[b * 2] = bx;
                    x[b * 2 + 1] = bx;
                    y[b * 2] = lo;
                    y[b * 2 + 1] = hi;
                }
            }
            AppendCapped(series, x, y, false, "static");   // GPT-F13: the boundary (the envelope re-fold keeps every extremum)
            _lines[line].DataSeries = series;
            // S10-02 (the V2 audit's static-mirror item): the stride>1
            // handoff above is a (min,max) PAIR per bucket — TWO grid
            // elements per stride — so the mirror's dx is HALF the bucket
            // width, not the bucket width. The full-width dx doubled the
            // static record's time axis (_gridTotal = 2*drawn at
            // stride/fs): JumpEnd landed at twice the true end, the nav
            // region and the overview envelope rode the doubled span (the
            // right half of the nav was empty). stride == 1 is the raw
            // array — dx = 1/fs, exact.
            MirrorStatic(line, y, t0Seconds,
                stride > 1 ? stride / (2.0 * sampleRateHz) : 1.0 / sampleRateHz);
            UpdateNavRegion();
        }
public void SetPreparedStaticData(int line, double[] values, int sourceCount,
            int stride, double sampleRateHz, double t0Seconds)
        {
            CheckLine(line);
            if (values == null) throw new ArgumentNullException("values");
            if (sourceCount < 1 || stride < 1 || stride > sourceCount)
                throw new ArgumentOutOfRangeException("sourceCount", "A positive source and valid stride are required.");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0.0)
                throw new ArgumentOutOfRangeException("sampleRateHz");
            if (double.IsNaN(t0Seconds) || double.IsInfinity(t0Seconds))
                throw new ArgumentOutOfRangeException("t0Seconds");
            long bucketCount = ((long)sourceCount + stride - 1) / stride;
            long expected = stride == 1 ? bucketCount : bucketCount * 2;
            // Keep validation, X construction and chart handoff bounded even
            // if a caller bypasses the profiler's own preparation limit.
            if (expected > 40000 || values.Length != expected)
                throw new ArgumentException("Prepared static values have an invalid shape or exceed the 40,000-point limit.", "values");
            double lastX = t0Seconds + ((bucketCount - 1) * stride) / sampleRateHz;
            if (double.IsNaN(lastX) || double.IsInfinity(lastX))
                throw new ArgumentException("The prepared static time axis is outside the supported range.", "sampleRateHz");
            for (int i = 0; i < values.Length; i++)
                if (double.IsNaN(values[i]) || double.IsInfinity(values[i]))
                    throw new ArgumentException("Prepared static values must be finite.", "values");

            var x = new double[values.Length];
            if (stride == 1)
            {
                for (int i = 0; i < x.Length; i++) x[i] = t0Seconds + i / sampleRateHz;
            }
            else
            {
                for (int bucket = 0; bucket < bucketCount; bucket++)
                {
                    double bx = t0Seconds + ((long)bucket * stride) / sampleRateHz;
                    x[bucket * 2] = bx;
                    x[bucket * 2 + 1] = bx;
                }
            }
            RestoreCaptureTraceMode(line);
            var series = new XyDataSeries<double, double>();
            AppendCapped(series, x, values, false, "static");
            _lines[line].DataSeries = series;
            MirrorStatic(line, values, t0Seconds,
                stride > 1 ? stride / (2.0 * sampleRateHz) : 1.0 / sampleRateHz);
            UpdateNavRegion();
        }
    }
    private static int passed, failed;
    private static void Check(bool condition, string name)
    { if (condition) passed++; else { failed++; Console.WriteLine("  [FAIL] chart extraction: " + name); } }
    private static bool Same(double a, double b) { return BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b); }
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
                var old = new Chart(); var current = new Chart();
                old.SetLineData(0, input, fs, origin, budget);
                PowerProfileTrace trace = PowerProfileTraceBuilder.Prepare(input, budget);
                current.SetPreparedStaticData(0, trace.Values, trace.SourceCount, trace.Stride, fs, origin);
                bool same = Same(old.X, current.X) && Same(old.Y, current.Y) && Same(old.Mirror, current.Mirror)
                    && Same(old.MirrorOrigin, current.MirrorOrigin) && Same(old.MirrorDx, current.MirrorDx)
                    && old.AppendCount == current.AppendCount && old.RestoreCount == current.RestoreCount
                    && old.Updates == current.Updates && trace.Values.Length <= 2 * budget;
                comparisons += trace.Values.Length;
                if (!same && all) { all = false; firstMismatch = test; }
            }
            Check(all, "1,200 randomized projections match the old chart handoff and mirror (first mismatch " + firstMismatch + ")");
            Console.WriteLine("Chart parity: 1200 cases, " + comparisons + " values compared bit-for-bit.");
            {
                var input = new[] { 3.0, -0.0, 0.0, -9.0, 2.0, 42.0, 1.0 };
                PowerProfileTrace p = PowerProfileTraceBuilder.Prepare(input, 2);
                var c = new Chart(); c.SetPreparedStaticData(0, p.Values, p.SourceCount, p.Stride, 4, 0);
                Check(p.Stride == 4 && p.Values.Length == 4, "partial final bucket respects the budget and stride");
                Check(p.Values[0] == -9.0 && p.Values[1] == 3.0 && p.Values[2] == 1.0 && p.Values[3] == 42.0,
                    "each bucket retains its first minimum/maximum and the narrow spike");
                Check(Same(c.X, new[] { 0.0, 0.0, 1.0, 1.0 }), "both extrema retain the old bucket-start time");
                Check(Same(c.MirrorDx, 0.5), "navigation mirror uses half the bucket spacing");
            }
            {
                var input = new[] { -0.0, 0.0, 5.0 };
                var p = PowerProfileTraceBuilder.Prepare(input, 10);
                var c = new Chart(); c.SetPreparedStaticData(0, p.Values, p.SourceCount, p.Stride, 2, -1);
                Check(p.Stride == 1 && Same(p.Values, input), "short input stays exact, including negative zero");
                Check(Same(c.X, new[] { -1.0, -0.5, 0.0 }) && Same(c.MirrorDx, 0.5), "exact trace and mirror preserve origin/rate");
            }
            {
                var c = new Chart(); var valid = new[] { 1.0, 2.0 };
                c.SetPreparedStaticData(0, valid, 2, 1, 10, 0);
                int restores = c.RestoreCount, appends = c.AppendCount, updates = c.Updates;
                double[] x = c.X, y = c.Y, mirror = c.Mirror;
                Check(Throws(delegate { c.SetPreparedStaticData(0, null, 2, 1, 10, 0); }), "null values refused");
                Check(Throws(delegate { c.SetPreparedStaticData(0, valid, 2, 0, 10, 0); }), "zero stride refused");
                Check(Throws(delegate { c.SetPreparedStaticData(0, valid, 2, 3, 10, 0); }), "stride longer than source refused");
                Check(Throws(delegate { c.SetPreparedStaticData(0, valid, 3, 1, 10, 0); }), "wrong array shape refused");
                Check(Throws(delegate { c.SetPreparedStaticData(0, new double[40001], 40001, 1, 10, 0); }), "over-budget prepared array refused");
                Check(Throws(delegate { c.SetPreparedStaticData(0, new[] { 0.0, double.NaN }, 2, 1, 10, 0); }), "NaN refused");
                Check(Throws(delegate { c.SetPreparedStaticData(0, new[] { 0.0, double.PositiveInfinity }, 2, 1, 10, 0); }), "infinity refused");
                Check(Throws(delegate { c.SetPreparedStaticData(0, valid, 2, 1, 0, 0); }), "zero rate refused");
                Check(Throws(delegate { c.SetPreparedStaticData(0, valid, 2, 1, 10, double.NaN); }), "nonfinite origin refused");
                Check(Throws(delegate { c.SetPreparedStaticData(0, valid, 2, 1, double.Epsilon, 0); }), "unrepresentable last X refused");
                Check(c.RestoreCount == restores && c.AppendCount == appends && c.Updates == updates
                    && object.ReferenceEquals(c.X, x) && object.ReferenceEquals(c.Y, y) && object.ReferenceEquals(c.Mirror, mirror),
                    "invalid calls leave the prior fake chart and mirror untouched");
            }
        }
        catch (Exception ex) { failed++; Console.WriteLine("  [FAIL] chart extraction exception: " + ex); }
        failures = failed; return passed;
    }
}
