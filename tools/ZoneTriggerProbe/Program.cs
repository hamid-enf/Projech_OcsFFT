using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals;

// Runs the actual Oscilloscope Core section, not WPF or a device.
internal static class Program
{
    private static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] == "--oracle-stdin") return OracleInput();
            if (args.Length == 1 && args[0] == "--bench") return Benchmark();
            if (args.Length != 0) throw new ArgumentException("Usage: ZoneTriggerProbe [--oracle-stdin|--bench]");
            int pins = 0;
            var failures = new HashSet<string>(StringComparer.Ordinal);
            int[] groupCounts = new int[8];
            int[] groupFailures = new int[8];
            int[] required = { 5, 5, 9, 3, 6, 7, 6, 8 };
            SelfTestResult result = SelfTest.RunAll(delegate(string line)
            {
                for (int group = 0; group < groupCounts.Length; group++)
                {
                    string label = "  [PASS] TRIG-Z" + (38 + group).ToString(CultureInfo.InvariantCulture) + ":";
                    if (line.StartsWith(label, StringComparison.Ordinal)) { groupCounts[group]++; pins++; break; }
                }
                if (line.StartsWith("  [FAIL]", StringComparison.Ordinal) && failures.Add(line))
                {
                    for (int group = 0; group < groupFailures.Length; group++)
                    {
                        string label = "  [FAIL] TRIG-Z" + (38 + group).ToString(CultureInfo.InvariantCulture) + ":";
                        if (line.StartsWith(label, StringComparison.Ordinal)) { groupFailures[group]++; break; }
                    }
                    Console.WriteLine(line);
                }
            }, "Oscilloscope");
            bool allGroups = true;
            for (int group = 0; group < groupCounts.Length; group++)
            {
                bool passed = groupCounts[group] >= required[group] && groupFailures[group] == 0;
                if (!passed) allGroups = false;
                Console.WriteLine("TRIG-Z{0}: {1}/{2} {3}", 38 + group, groupCounts[group], required[group],
                    passed ? "PASS" : "FAIL");
            }
            if (result.Failed != 0 || pins < 49 || !allGroups)
            {
                Console.WriteLine("TRIG-Z38..Z45 FAIL: {0} focused checks passed; "
                    + "Oscilloscope section {1} passed, {2} failed. Group counts: {3}.",
                    pins, result.Passed, result.Failed, string.Join(",", groupCounts));
                return 1;
            }
            Console.WriteLine("TRIG-Z38..Z45 PASS: {0} focused checks; "
                + "Oscilloscope section {1} passed, {2} failed; {3} other cases skipped.",
                pins, result.Passed, result.Failed, result.SkippedCases);
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("TRIG-Z38..Z45 ERROR: " + ex);
            return 1;
        }
    }

    // Line adapter for the independent Python membership oracle. It calls
    // both actual Core APIs; it contains no reference implementation.
    private static int OracleInput()
    {
        var rule = new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0, Rising = true };
        string line;
        while ((line = Console.ReadLine()) != null)
        {
            string[] fields = line.Split('|');
            if (fields.Length != 7) throw new ArgumentException("bad oracle row");
            double fs = Number(fields[0]);
            int i0 = int.Parse(fields[1], CultureInfo.InvariantCulture);
            int i1 = int.Parse(fields[2], CultureInfo.InvariantCulture);
            int candidate = int.Parse(fields[3], CultureInfo.InvariantCulture);
            if (fields[4] != "E" && fields[4] != "N") throw new ArgumentException("bad oracle condition");
            ZoneCondition condition = fields[4] == "E" ? ZoneCondition.MustEnter : ZoneCondition.MustNotEnter;
            string[] rawSamples = fields[5].Split(',');
            var samples = new double[rawSamples.Length];
            for (int i = 0; i < samples.Length; i++) samples[i] = Number(rawSamples[i]);
            var zones = new List<MaskSegment>();
            foreach (string rawZone in fields[6].Split(';'))
            {
                string[] bounds = rawZone.Split(',');
                if (bounds.Length != 4) throw new ArgumentException("bad oracle zone");
                zones.Add(new MaskSegment { StartSeconds = Number(bounds[0]), EndSeconds = Number(bounds[1]),
                    MinValue = Number(bounds[2]), MaxValue = Number(bounds[3]) });
            }
            bool direct = ZoneTrigger.Qualifies(samples, fs, zones, condition, candidate, i0, i1);
            WaveformMatch indexed = ZoneTrigger.FindFirst(samples, fs, rule, zones, condition, i0, i1);
            Console.WriteLine((direct ? "1" : "0") + "|"
                + (indexed == null ? "-1" : indexed.SampleIndex.ToString(CultureInfo.InvariantCulture)));
        }
        return 0;
    }

    private static double Number(string text)
    {
        return double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);
    }

    // Optional Core-only cost observation, not a WPF/MSO/board benchmark.
    // No timing threshold: machine, runtime, JIT and load are uncontrolled.
    private static int Benchmark()
    {
        const int n = 1000000, calls = 50000;
        double[] samples = new double[n];
        for (int k = 0; k < n; k++) samples[k] = 1;
        var local = new List<MaskSegment> { new MaskSegment
            { StartSeconds = 0, EndSeconds = 0.0000005, MinValue = 0.5, MaxValue = 1.5 } };
        int confirmed = 0;
        var watch = Stopwatch.StartNew();
        for (int k = 0; k < calls; k++)
            if (ZoneTrigger.Qualifies(samples, 1000000, local, ZoneCondition.MustEnter, k, 0, n - 1)) confirmed++;
        watch.Stop();
        if (confirmed != calls) throw new InvalidOperationException("direct benchmark verdict is incorrect");
        Console.WriteLine("ZONE_BENCH direct calls={0}, gate={1}, observed-window=1, elapsed_ms={2:F2}",
            calls, n, watch.Elapsed.TotalMilliseconds);
        for (int k = 0; k < n; k++) samples[k] = (k & 1) == 0 ? -1 : 1;
        var rule = new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0, Rising = true };
        var zones = new List<MaskSegment> { new MaskSegment
            { StartSeconds = 0, EndSeconds = 0.5, MinValue = 2, MaxValue = 3 } };
        for (int repeat = 0; repeat < 3; repeat++)
        {
            watch.Restart();
            WaveformMatch found = ZoneTrigger.FindFirst(samples, 1000000, rule, zones,
                ZoneCondition.MustEnter, 0, n - 1);
            watch.Stop();
            if (found != null) throw new InvalidOperationException("prefix benchmark verdict is incorrect");
            Console.WriteLine("ZONE_BENCH prefix samples={0}, rising-candidates={1}, "
                + "longest-window=500001, run={2}, elapsed_ms={3:F2}",
                n, n / 2, repeat + 1, watch.Elapsed.TotalMilliseconds);
        }
        return 0;
    }
}
