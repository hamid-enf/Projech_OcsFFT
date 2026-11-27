// =====================================================================
// TRIG-Z38..Z45: zone-qualified trigger and waveform rule edge cases.
// Synthetic sample arrays only; these checks do not establish hardware
// continuity, physical synchronization or WPF behavior.
// =====================================================================
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class ZoneTriggerSafetyTests
    {
        private static MaskSegment Zone(double start, double end, double low, double high)
        {
            return new MaskSegment { StartSeconds = start, EndSeconds = end,
                MinValue = low, MaxValue = high };
        }

        private static IList<MaskSegment> Zones(params MaskSegment[] zones) { return zones; }
        private static int Index(WaveformMatch match) { return match == null ? -1 : match.SampleIndex; }

        public static void Run()
        {
            SelfTestHost.Section("Zone trigger edge-case integrity (TRIG-Z38..Z45)");
            var edge = new WaveformRule { Kind = WaveformRuleKind.Edge, Level = 0, Rising = true };
            double[] samples = { -1, 1, 1, -1, 1 };
            double[] flat = { -1, -1, -1, -1 };
            const double fs = 10;
            var all = Zone(-1e308, 1e308, 0.5, 1.5);
            var before = Zone(-1e308, 0, 0.5, 1.5);
            var after = Zone(0, 1e308, 0.5, 1.5);
            var farLeft = Zone(-1e308, -1e307, 0.5, 1.5);
            var farRight = Zone(1e307, 1e308, 0.5, 1.5);
            var local = Zone(0, 0.1, 0.5, 1.5);

            SelfTestHost.Check(ZoneTrigger.Qualifies(samples, fs, Zones(all), ZoneCondition.MustEnter, 1, 0, 4),
                "TRIG-Z38: overflowing negative and positive offsets still cover the visible gate");
            SelfTestHost.Check(!ZoneTrigger.Qualifies(samples, fs, Zones(all), ZoneCondition.MustNotEnter, 1, 0, 4),
                "TRIG-Z38: a spanning zone cannot falsely certify MustNotEnter");
            SelfTestHost.Check(ZoneTrigger.Qualifies(samples, fs, Zones(before), ZoneCondition.MustEnter, 1, 0, 4),
                "TRIG-Z38: negative overflow clips to the gate start");
            SelfTestHost.Check(ZoneTrigger.Qualifies(samples, fs, Zones(after), ZoneCondition.MustEnter, 1, 0, 4),
                "TRIG-Z38: positive overflow clips to the gate end");
            SelfTestHost.Check(!ZoneTrigger.Qualifies(samples, fs, Zones(farLeft), ZoneCondition.MustEnter, 1, 0, 4)
                && ZoneTrigger.Qualifies(samples, fs, Zones(farLeft), ZoneCondition.MustNotEnter, 1, 0, 4)
                && !ZoneTrigger.Qualifies(samples, fs, Zones(farRight), ZoneCondition.MustEnter, 1, 0, 4)
                && ZoneTrigger.Qualifies(samples, fs, Zones(farRight), ZoneCondition.MustNotEnter, 1, 0, 4),
                "TRIG-Z38: zones entirely outside either side stay empty");

            SelfTestHost.Check(Index(ZoneTrigger.FindFirst(samples, fs, edge, Zones(all), ZoneCondition.MustEnter, 0, 4)) == 1,
                "TRIG-Z39: prefix search clips a spanning overflow to the visible gate");
            SelfTestHost.Check(ZoneTrigger.FindFirst(samples, fs, edge, Zones(all), ZoneCondition.MustNotEnter, 0, 4) == null,
                "TRIG-Z39: prefix search cannot falsely certify MustNotEnter on overflow");
            SelfTestHost.Check(Index(ZoneTrigger.FindFirst(samples, fs, edge, Zones(before), ZoneCondition.MustEnter, 0, 4)) == 1,
                "TRIG-Z39: prefix search clips negative overflow to the left");
            SelfTestHost.Check(Index(ZoneTrigger.FindFirst(samples, fs, edge, Zones(after), ZoneCondition.MustEnter, 0, 4)) == 1,
                "TRIG-Z39: prefix search clips positive overflow to the right");
            SelfTestHost.Check(Index(ZoneTrigger.FindFirst(samples, fs, edge, Zones(farLeft), ZoneCondition.MustNotEnter, 0, 4)) == 1
                && Index(ZoneTrigger.FindFirst(samples, fs, edge, Zones(farRight), ZoneCondition.MustNotEnter, 0, 4)) == 1,
                "TRIG-Z39: prefix search preserves empty zones beyond either gate edge");

            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(flat, fs, edge, Zones((MaskSegment)null), ZoneCondition.MustEnter, 0, 3); },
                "TRIG-Z40: a null zone is refused before a no-hit result");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(samples, fs, edge, Zones((MaskSegment)null), ZoneCondition.MustEnter, 0, 4); },
                "TRIG-Z40: a null zone with a candidate is an argument error, not a crash");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(flat, fs, edge, Zones(Zone(1, 0, 0, 1)), ZoneCondition.MustEnter, 0, 3); },
                "TRIG-Z40: reversed time bounds are refused without candidates");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(samples, fs, edge, Zones(Zone(0, 1, 2, 1)), ZoneCondition.MustEnter, 0, 4); },
                "TRIG-Z40: reversed amplitude bounds are refused with candidates");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(flat, fs, edge, Zones(Zone(double.NaN, 1, 0, 1)), ZoneCondition.MustEnter, 0, 3); },
                "TRIG-Z40: a non-finite zone time is refused without candidates");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(samples, fs, edge, Zones(Zone(0, 1, 0, double.PositiveInfinity)), ZoneCondition.MustEnter, 0, 4); },
                "TRIG-Z40: a non-finite zone level is refused with candidates");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(samples, fs, edge, Zones(local, Zone(0, 0, 0, 1)), ZoneCondition.MustEnter, 0, 4); },
                "TRIG-Z40: a later invalid zone cannot hide behind an earlier zone");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(null, fs, edge, Zones(local), ZoneCondition.MustEnter, 0, 0); },
                "TRIG-Z40: a null capture is refused before searching");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate
            { ZoneTrigger.FindFirst(flat, fs, edge, Zones(local), ZoneCondition.MustEnter, 1, 4); },
                "TRIG-Z40: an out-of-range gate is refused even without candidates");

            var badCondition = (ZoneCondition)77;
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate
            { ZoneTrigger.Qualifies(samples, fs, Zones(local), badCondition, 1, 0, 4); },
                "TRIG-Z41: a single-candidate zone rejects an unknown condition");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate
            { ZoneTrigger.FindFirst(samples, fs, edge, Zones(local), badCondition, 0, 4); },
                "TRIG-Z41: a zone search rejects an unknown condition with candidates");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate
            { ZoneTrigger.FindFirst(flat, fs, edge, Zones(local), badCondition, 0, 3); },
                "TRIG-Z41: an unknown condition is rejected even when no candidates exist");

            foreach (double bad in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
            {
                double[] one = { -1, bad, -1 };
                SelfTestHost.CheckThrows<ArgumentException>(delegate
                { ZoneTrigger.Qualifies(one, fs, Zones(local), ZoneCondition.MustNotEnter, 1, 0, 2); },
                    "TRIG-Z42: an observed non-finite sample cannot certify an untouched zone " + bad);
            }
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.Qualifies(new[] { -1.0, -1, double.NaN }, fs, Zones(local), ZoneCondition.MustNotEnter, 1, 0, 2); },
                "TRIG-Z42: an invalid sample on the inclusive zone endpoint is observed");
            SelfTestHost.Check(ZoneTrigger.Qualifies(new[] { double.NaN, -1.0, 1 }, fs, Zones(local),
                    ZoneCondition.MustEnter, 1, 0, 2),
                "TRIG-Z42: an unobserved non-finite value outside the requested zone is not scanned");
            SelfTestHost.Check(ZoneTrigger.Qualifies(new[] { -1.0, 1, double.NaN }, fs, Zones(local),
                    ZoneCondition.MustEnter, 1, 0, 2),
                "TRIG-Z42: an already-proved intersection does not claim to inspect the zone tail");

            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(new[] { -1.0, double.NaN, 1 }, fs, edge, Zones(local), ZoneCondition.MustEnter, 0, 2); },
                "TRIG-Z43: a non-finite gate cannot generate a crossing across the bad sample");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(new[] { double.NaN, double.NaN }, fs, edge, Zones(local), ZoneCondition.MustNotEnter, 0, 1); },
                "TRIG-Z43: a non-finite gate is refused even without a candidate");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(new[] { double.NaN, -1.0, -1 }, fs, edge, Zones(local), ZoneCondition.MustNotEnter, 0, 2); },
                "TRIG-Z43: the first gate sample is validated even without a candidate");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(new[] { -1.0, -1, double.NaN }, fs, edge, Zones(local), ZoneCondition.MustNotEnter, 0, 2); },
                "TRIG-Z43: the last gate sample is validated even without a candidate");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(new[] { -1.0, double.PositiveInfinity, 1 }, fs, edge, Zones(local), ZoneCondition.MustEnter, 0, 2); },
                "TRIG-Z43: positive infinity inside the gate is refused");
            SelfTestHost.CheckThrows<ArgumentException>(delegate
            { ZoneTrigger.FindFirst(new[] { -1.0, double.NegativeInfinity, 1 }, fs, edge, Zones(local), ZoneCondition.MustEnter, 0, 2); },
                "TRIG-Z43: negative infinity inside the gate is refused");
            SelfTestHost.Check(Index(ZoneTrigger.FindFirst(new[] { double.NaN, -1.0, 1, double.NaN }, fs,
                    edge, Zones(local), ZoneCondition.MustEnter, 1, 2)) == 2,
                "TRIG-Z43: non-finite samples outside the selected gate do not invalidate it");

            var unknown = new WaveformRule { Kind = (WaveformRuleKind)99 };
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate
            { WaveformRules.FindFirst(samples, fs, unknown, 0, 4); },
                "TRIG-Z44: an unknown rule family is refused by the array engine");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate
            { WaveformRules.FindAll(samples, fs, unknown, 0, 4); },
                "TRIG-Z44: an unknown rule family cannot silently produce zero marks");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate
            { ZoneTrigger.FindFirst(samples, fs, unknown, Zones(local), ZoneCondition.MustEnter, 0, 4); },
                "TRIG-Z44: a zone search also refuses an unknown rule family");
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate
            { new WaveformRuleStream(unknown, fs, 0); },
                "TRIG-Z44: the stream engine refuses an unknown rule family");
            var negativeKind = new WaveformRule { Kind = (WaveformRuleKind)(-1) };
            SelfTestHost.CheckThrows<ArgumentOutOfRangeException>(delegate
            { WaveformRules.FindFirst(samples, fs, negativeKind, 0, 4); },
                "TRIG-Z44: a negative unknown rule family is refused");
            SelfTestHost.Check(Index(WaveformRules.FindFirst(samples, fs, edge, 0, 4)) == 1,
                "TRIG-Z44: a known edge family retains its original result");

            double[] still = { -1, -1, -1, -1, -1 };
            var timeout = new WaveformRule { Kind = WaveformRuleKind.Timeout, Level = 0, MinSeconds = double.MaxValue };
            SelfTestHost.Check(WaveformRules.FindFirst(still, fs, timeout, 0, 4) == null,
                "TRIG-Z45: an overflowing timeout cannot invent an immediate array match");
            timeout.MinSeconds = double.PositiveInfinity;
            SelfTestHost.Check(WaveformRules.FindFirst(still, fs, timeout, 0, 4) == null,
                "TRIG-Z45: an infinite timeout stays unbounded on the array path");
            SelfTestHost.Check(ZoneTrigger.FindFirst(still, fs, timeout, Zones(local), ZoneCondition.MustNotEnter, 0, 4) == null,
                "TRIG-Z45: an unbounded timeout cannot fabricate a zone-qualified match");
            timeout.MinSeconds = 0.35;
            SelfTestHost.Check(Index(WaveformRules.FindFirst(still, fs, timeout, 0, 4)) == 4,
                "TRIG-Z45: a 3.5-sample minimum completes at the next sample");
            timeout.MinSeconds = 0.25;
            SelfTestHost.Check(Index(WaveformRules.FindFirst(still, fs, timeout, 0, 4)) == 3,
                "TRIG-Z45: a 2.5-sample minimum completes at the next sample");
            timeout.MinSeconds = 0.3;
            SelfTestHost.Check(Index(WaveformRules.FindFirst(still, fs, timeout, 0, 4)) == 3,
                "TRIG-Z45: an in-range timeout retains its inclusive completion point");
            var stream = new WaveformRuleStream(timeout, fs, 0);
            long hit = -1;
            for (int i = 0; i < still.Length; i++) { long one = stream.Feed(i, still[i]); if (one >= 0 && hit < 0) hit = one; }
            SelfTestHost.Check(hit == 3, "TRIG-Z45: array and stream paths agree for an ordinary timeout");
            timeout.MinSeconds = double.MaxValue;
            stream = new WaveformRuleStream(timeout, fs, 0);
            bool any = false;
            for (int i = 0; i < still.Length; i++) if (stream.Feed(i, still[i]) >= 0) any = true;
            SelfTestHost.Check(!any, "TRIG-Z45: the stream path does not fire an overflowed timeout");
        }
    }
}
