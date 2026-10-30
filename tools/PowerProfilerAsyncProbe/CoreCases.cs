using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using Enf.OcsFFT.Core.Power;
using Instrumented = Enf.OcsFFT.Core.ProfilerInstrumented;

internal static class ProfilerAsyncCoreChecks
{
    private static int passed, failed;
    private static void Check(bool condition, string name)
    { if (condition) passed++; else { failed++; Console.WriteLine("  [FAIL] profiler Core: " + name); } }
    private static bool Canceled(Action action)
    { try { action(); return false; } catch (OperationCanceledException) { return true; } }
    private static bool Throws<T>(Action action) where T : Exception
    { try { action(); return false; } catch (T) { return true; } }
    private static bool Bits(double a, double b)
    { return BitConverter.DoubleToInt64Bits(a) == BitConverter.DoubleToInt64Bits(b); }
    private static bool Equivalent(PowerProfile a, PowerProfile b)
    {
        if (a.SampleCount != b.SampleCount || !Bits(a.SampleRateHz, b.SampleRateHz) || !Bits(a.DurationSeconds, b.DurationSeconds)
            || !Bits(a.MeanAmps, b.MeanAmps) || !Bits(a.TotalChargeCoulombs, b.TotalChargeCoulombs)
            || a.HasEnergy != b.HasEnergy || !Bits(a.EnergyJoules, b.EnergyJoules)
            || a.UnclassifiedCount != b.UnclassifiedCount || !Bits(a.UnclassifiedChargeCoulombs, b.UnclassifiedChargeCoulombs)
            || a.States.Count != b.States.Count || a.Segments.Count != b.Segments.Count) return false;
        for (int k = 0; k < a.States.Count; k++)
        {
            PowerStateStats x = a.States[k], y = b.States[k];
            if (x.State != y.State || x.SampleCount != y.SampleCount || x.SegmentCount != y.SegmentCount
                || !Bits(x.DurationSeconds, y.DurationSeconds) || !Bits(x.MeanAmps, y.MeanAmps)
                || !Bits(x.ChargeCoulombs, y.ChargeCoulombs)) return false;
        }
        for (int k = 0; k < a.Segments.Count; k++)
        {
            PowerSegment x = a.Segments[k], y = b.Segments[k];
            if (x.State != y.State || x.StartIndex != y.StartIndex || x.EndIndexInclusive != y.EndIndexInclusive
                || !Bits(x.DurationSeconds, y.DurationSeconds) || !Bits(x.MeanAmps, y.MeanAmps)
                || !Bits(x.ChargeCoulombs, y.ChargeCoulombs)) return false;
        }
        return true;
    }
    private sealed class CancelDuringBands : IList<PowerBand>
    {
        private readonly PowerBand[] bands;
        private readonly CancellationTokenSource source;
        private readonly int at;
        public CancelDuringBands(PowerBand[] bands, CancellationTokenSource source, int at)
        { this.bands = bands; this.source = source; this.at = at; }
        public IEnumerator<PowerBand> GetEnumerator()
        {
            for (int i = 0; i < bands.Length; i++)
            {
                if (i == at) source.Cancel();
                yield return bands[i];
            }
        }
        IEnumerator IEnumerable.GetEnumerator() { return GetEnumerator(); }
        public int Count { get { return bands.Length; } }
        public bool IsReadOnly { get { return true; } }
        public PowerBand this[int index] { get { return bands[index]; } set { throw new NotSupportedException(); } }
        public int IndexOf(PowerBand item) { return Array.IndexOf(bands, item); }
        public bool Contains(PowerBand item) { return IndexOf(item) >= 0; }
        public void CopyTo(PowerBand[] array, int index) { bands.CopyTo(array, index); }
        public void Add(PowerBand item) { throw new NotSupportedException(); }
        public void Clear() { throw new NotSupportedException(); }
        public void Insert(int index, PowerBand item) { throw new NotSupportedException(); }
        public bool Remove(PowerBand item) { throw new NotSupportedException(); }
        public void RemoveAt(int index) { throw new NotSupportedException(); }
    }
    private static Instrumented.PowerBand[] ManyInstrumentedBands(int n)
    {
        var bands = new Instrumented.PowerBand[n];
        for (int i = 0; i < n; i++) bands[i] = new Instrumented.PowerBand("b" + i, i * 2, i * 2 + 1);
        return bands;
    }
    private static void Checkpoint(string phase, int index)
    {
        var bands = new[] { new Instrumented.PowerBand("a", 0, 1), new Instrumented.PowerBand("b", 2, 3) };
        double[] values = new double[8193];
        for (int i = 0; i < values.Length; i++) values[i] = (i & 1) == 0 ? 0.5 : 2.5;
        if (phase == "bands" || phase == "sort" || phase == "overlap" || phase == "classify" || phase == "states")
        {
            // At least two checkpoints after the target for the band-scan
            // mutant: the post-sort check must not mask delayed cancellation.
            bands = ManyInstrumentedBands(phase == "bands" ? 2200 : 1100);
            values = phase == "states" ? new double[1100] : new[] { -1.0 };
            if (phase == "states") for (int i = 0; i < values.Length; i++) values[i] = i * 2.0 + 0.5;
        }
        using (var cts = new CancellationTokenSource())
        {
            bool reached = false, wentPast = false;
            Instrumented.ProfilerInstrumentation.Callback = delegate(string seen, int number)
            {
                if (reached) { wentPast = true; return; }
                if (seen == phase && number >= index) { reached = true; cts.Cancel(); }
            };
            bool canceled = false;
            try
            {
                if (phase.StartsWith("trace-", StringComparison.Ordinal))
                {
                    int budget = phase == "trace-envelope" ? 1 : 20000;
                    canceled = Canceled(delegate { Instrumented.PowerProfileTraceBuilder.Prepare(values, budget, cts.Token); });
                }
                else canceled = Canceled(delegate { Instrumented.PowerProfiler.Analyze(values, 1000, bands, 3.3, cts.Token); });
            }
            finally { Instrumented.ProfilerInstrumentation.Callback = null; }
            Check(reached && canceled && !wentPast, "instrumented cancellation at " + phase + " / " + index + " stops before the next checkpoint");
        }
    }
    public static int Run(out int failures)
    {
        passed = failed = 0;
        try
        {
            var bands = new[] { new PowerBand("sleep", 0, 0.01), new PowerBand("active", 0.02, 0.03) };
            using (var cts = new CancellationTokenSource())
            {
                cts.Cancel();
                Check(Canceled(delegate { PowerProfiler.Analyze(null, 0, null, 0, cts.Token); }), "pre-canceled real Core profile refuses before work");
                Check(Canceled(delegate { PowerProfileTraceBuilder.Prepare(null, 0, cts.Token); }), "pre-canceled real Core trace refuses before work");
            }
            var many = new PowerBand[1100];
            for (int i = 0; i < many.Length; i++) many[i] = new PowerBand("real" + i, i * 2, i * 2 + 1);
            using (var cts = new CancellationTokenSource())
            {
                var blocking = new CancelDuringBands(many, cts, 1024);
                Check(Canceled(delegate { PowerProfiler.Analyze(new[] { 0.5 }, 1, blocking, 0, cts.Token); }),
                    "real Core sees cancellation triggered by its band enumerator");
            }
            var rng = new Random(20261030); bool equivalent = true; int first = -1;
            for (int n = 0; n < 300; n++)
            {
                var samples = new double[1 + rng.Next(90)];
                for (int i = 0; i < samples.Length; i++) samples[i] = rng.Next(0, 5) * 0.01;
                double rate = n % 3 == 0 ? 3.0 : n % 3 == 1 ? 1000.0 : 44100.0;
                double voltage = n % 2 == 0 ? 0.0 : 3.3;
                PowerProfile oldApi = PowerProfiler.Analyze(samples, rate, bands, voltage);
                PowerProfile newApi = PowerProfiler.Analyze(samples, rate, bands, voltage, CancellationToken.None);
                if (!Equivalent(oldApi, newApi) && equivalent) { equivalent = false; first = n; }
            }
            Check(equivalent, "old/new Core overload bit-parity for 300 records (first mismatch " + first + ")");
            Check(Throws<ArgumentException>(delegate { PowerProfiler.Analyze(new[] { double.NaN }, 1, bands, 1, CancellationToken.None); }), "nonfinite input still refused");
            Check(Throws<ArgumentException>(delegate { PowerProfiler.Analyze(new[] { 0.01 }, 1,
                new[] { new PowerBand("a", 0, 1), new PowerBand("b", 1, 2) }, 1, CancellationToken.None); }), "touching inclusive bands still refused");
            Check(Throws<ArgumentException>(delegate { PowerProfileTraceBuilder.Prepare(new[] { 0.0, double.NaN }, 1); }), "trace refuses NaN");
            Check(Throws<ArgumentException>(delegate { PowerProfileTraceBuilder.Prepare(new[] { double.PositiveInfinity }, 1); }), "trace refuses infinity");
            Check(Throws<ArgumentOutOfRangeException>(delegate { PowerProfileTraceBuilder.Prepare(new[] { 1.0 }, 0); }), "trace refuses zero bucket budget");
            Check(Throws<ArgumentOutOfRangeException>(delegate { PowerProfileTraceBuilder.Prepare(new[] { 1.0 }, 20001); }), "trace refuses a budget above 20,000 buckets");
            Check(Throws<ArgumentException>(delegate { PowerProfileTraceBuilder.Prepare(new double[0], 1); }), "empty trace refused");
            var large = new double[123456]; large[23456] = 99; large[44444] = -77;
            PowerProfileTrace bounded = PowerProfileTraceBuilder.Prepare(large, 20000);
            Check(bounded.Values.Length <= 40000 && bounded.SourceCount == large.Length, "large prepared trace is bounded without changing source count");
            bool seenMax = false, seenMin = false;
            foreach (double value in bounded.Values) { if (value == 99) seenMax = true; if (value == -77) seenMin = true; }
            Check(seenMax && seenMin, "prepared envelope retains positive and negative spikes");
            Checkpoint("bands", 1024); Checkpoint("sort", 1100); Checkpoint("overlap", 1024);
            Checkpoint("finite", 4096); Checkpoint("samples", 4096); Checkpoint("classify", 1024);
            Checkpoint("segments", 1024); Checkpoint("states", 1024); Checkpoint("finish", 8193);
            Checkpoint("trace-copy", 4096); Checkpoint("trace-envelope", 4096); Checkpoint("trace-finish", 8193);
        }
        catch (Exception ex) { failed++; Console.WriteLine("  [FAIL] profiler Core exception: " + ex); }
        finally { Instrumented.ProfilerInstrumentation.Callback = null; }
        failures = failed; return passed;
    }
}
