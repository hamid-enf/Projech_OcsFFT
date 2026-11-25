using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

// Synthetic Core waveform tests. Neither ADC hardware nor WPF is exercised.
internal static class Program
{
    private static int passed, failed;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) passed++; else failed++; }
    private static WaveformRule Rule(WaveformPolarity polarity, bool selected)
    {
        var rule = new WaveformRule { Kind = WaveformRuleKind.Glitch, Level = 0.0,
            Polarity = polarity, MaxSeconds = .003 };
        // Allows this same fixture to show the pre-fix failure, without
        // pretending the old Core had the new backwards-compatibility flag.
        var flag = typeof(WaveformRule).GetField("GlitchPolarityEnabled");
        if (flag != null) flag.SetValue(rule, selected);
        return rule;
    }
    private static List<long> Stream(double[] input, WaveformRule rule)
    {
        var trigger = new WaveformRuleStream(rule, 1000, 0); var hits = new List<long>();
        for (int i=0; i<input.Length; i++) { long hit = trigger.Feed(i, input[i]); if (hit >= 0) hits.Add(hit); }
        return hits;
    }
    private static bool IsOne(List<WaveformMatch> list, int index)
    { return list.Count == 1 && list[0].SampleIndex == index; }
    public static int Main()
    {
        double[] positive = new double[40], negative = new double[40];
        for (int i=0; i<40; i++) { positive[i] = -1; negative[i] = 1; }
        for (int i=10; i<13; i++) { positive[i] = 1; negative[i] = -1; }
        foreach (WaveformPolarity polarity in new[]{ WaveformPolarity.Positive, WaveformPolarity.Negative, WaveformPolarity.Either })
        foreach (bool isPositive in new[]{true, false})
        {
            var wave = isPositive ? positive : negative; var rule = Rule(polarity, true);
            bool expected = polarity == WaveformPolarity.Either || (polarity == WaveformPolarity.Positive) == isPositive;
            var search = WaveformRules.FindAll(wave, 1000, rule, 0, wave.Length - 1); var stream = Stream(wave, rule);
            bool ok = expected ? IsOne(search, 10) && stream.Count == 1 && stream[0] == 13 : search.Count == 0 && stream.Count == 0;
            Check(polarity + " selection on " + (isPositive ? "positive" : "negative") + " pulse", ok,
                "search=" + search.Count + " stream=" + stream.Count + " (search start; stream close)");
        }
        var legacy = Rule(WaveformPolarity.Positive, false);
        Check("legacy rules keep either-polarity glitch semantics", IsOne(WaveformRules.FindAll(positive,1000,legacy,0,39),10)
            && IsOne(WaveformRules.FindAll(negative,1000,legacy,0,39),10) && Stream(negative,legacy).Count == 1);
        var tooWide = Rule(WaveformPolarity.Either, true); tooWide.MaxSeconds = .002;
        Check("a pulse above the maximum width is not a glitch", WaveformRules.FindAll(positive,1000,tooWide,0,39).Count == 0
            && Stream(positive,tooWide).Count == 0);
        var cut = new double[12]; for (int i=0;i<cut.Length;i++) cut[i] = i < 10 ? -1 : 1;
        Check("a pulse cut by capture end is not judged", WaveformRules.FindAll(cut,1000,Rule(WaveformPolarity.Positive,true),0,11).Count == 0
            && Stream(cut,Rule(WaveformPolarity.Positive,true)).Count == 0);
        Console.WriteLine("GLITCH POLARITY: " + passed + " passed / " + failed + " failed (synthetic Core only)");
        return failed == 0 ? 0 : 1;
    }
}
