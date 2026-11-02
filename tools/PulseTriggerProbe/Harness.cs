// Real Scope pulse factory extracted by runner + product Core trigger engines.
// UI is not WPF; no acquisition hardware is used.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;
internal static class ScopePulseHarness
{
    // INSERT_METHOD
    public static WaveformRule Rule(TriggerEdge edge, PulseCondition condition, double min, double max)
    { return PulseWidthRule(0.0, edge, condition, min, max); }
}
internal static class Program
{
    private static int passed, failed;
    private static void Check(string name, bool ok, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if (ok) passed++; else failed++; }
    private static bool Expected(PulseCondition c, int width)
    {
        switch (c)
        {
            case PulseCondition.LessThan: return width < 3;
            case PulseCondition.GreaterThan: return width > 3;
            case PulseCondition.InRange: return width >= 3 && width <= 4;
            default: return width < 3 || width > 4;
        }
    }
    public static int Main()
    {
        foreach (TriggerEdge edge in new[] { TriggerEdge.Rising, TriggerEdge.Falling, TriggerEdge.Both })
        foreach (bool positive in new[] { false, true })
        foreach (PulseCondition condition in new[] { PulseCondition.LessThan, PulseCondition.GreaterThan, PulseCondition.InRange, PulseCondition.OutOfRange })
        {
            bool ok = true; string detail = "";
            foreach (int width in new[] { 2, 3, 4, 5 })
            {
                var wave = new double[30]; for (int i = 0; i < wave.Length; i++) wave[i] = positive ? -1 : 1;
                for (int i = 10; i < 10 + width; i++) wave[i] = positive ? 1 : -1;
                var rule = ScopePulseHarness.Rule(edge, condition, .003, .004);
                bool hit = Expected(condition, width) && (edge == TriggerEdge.Both
                    || (edge == TriggerEdge.Falling && positive) || (edge == TriggerEdge.Rising && !positive));
                var hits = WaveformRules.FindAll(wave, 1000, rule, 0, wave.Length - 1);
                var stream = new WaveformRuleStream(rule, 1000, 0); var fired = new List<long>();
                for (int i = 0; i < wave.Length; i++) { long j = stream.Feed(i, wave[i]); if (j >= 0) fired.Add(j); }
                bool match = hit ? hits.Count == 1 && hits[0].SampleIndex == 10 && fired.Count == 1 && fired[0] == 10 + width
                    : hits.Count == 0 && fired.Count == 0;
                if (!match) detail += " width=" + width + " search=" + hits.Count + " stream=" + fired.Count;
                ok &= match;
            }
            Check(edge + " / " + (positive ? "positive" : "negative") + " / " + condition, ok, detail);
        }
        var cut = new double[12]; for (int i = 0; i < cut.Length; i++) cut[i] = i < 10 ? -1 : 1;
        var incomplete = new WaveformRuleStream(ScopePulseHarness.Rule(TriggerEdge.Both, PulseCondition.LessThan, .005, .010), 1000, 0);
        bool noHit = true; for (int i = 0; i < cut.Length; i++) noHit &= incomplete.Feed(i, cut[i]) < 0;
        Check("a cut pulse has no fabricated closing trigger", noHit);
        var channel = new ScopeChannel(); channel.Configure(10, ChannelCoupling.DC, false, false, 2, 3);
        double raw = 0.2; double displayed = channel.Process(new[] { raw })[0];
        Check("DC, non-inverted front-end level maps back to raw", Math.Abs(channel.RawFromVolts(displayed) - raw) < 1e-12);
        channel.Configure(10, ChannelCoupling.DC, false, true, 2, 3);
        displayed = channel.Process(new[] { raw })[0];
        Check("OPEN diagnostic: current inverted front-end inverse differs from raw", Math.Abs(channel.RawFromVolts(displayed) - raw) > 1e-6,
            "display=" + displayed + " inverse=" + channel.RawFromVolts(displayed) + "; not a pass for inverted triggering");
        Console.WriteLine("PULSE TRIGGER: " + passed + " passed / " + failed + " failed assertions; invert limitation remains open; synthetic only");
        return failed == 0 ? 0 : 1;
    }
}
