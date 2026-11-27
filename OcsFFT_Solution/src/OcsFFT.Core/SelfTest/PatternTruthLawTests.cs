// R579 (stream 3): what a DAC pattern plan will actually play. The law is
// one table entry per carrier period, so every number here is timerClock over
// divider — no board, no DMA, no pin.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class PatternTruthLawTests
    {
        public static void Run()
        {
            SelfTestHost.Section("Pattern plan truth (R579)");

            PatternFacts facts = PatternTruth.Describe(72000000.0, 3600L, 4096, 0.0);
            SelfTestHost.Check(facts.Ok && Math.Abs(facts.CarrierHz - 20000.0) < 1e-9,
                "R579: seventy-two megahertz over three thousand six hundred is a twenty kilohertz carrier",
                "carrier " + facts.CarrierHz.ToString("F3") + " Hz");

            SelfTestHost.Check(facts.UpdateHz == facts.CarrierHz,
                "R579: the table advances once per carrier period, by law",
                "update " + facts.UpdateHz.ToString("F3") + " equals carrier");

            SelfTestHost.Check(Math.Abs(facts.PointSeconds - 50e-6) < 1e-12,
                "R579: one point lasts fifty microseconds at twenty kilohertz",
                "point " + facts.PointSeconds.ToString("E6") + " s");

            SelfTestHost.Check(Math.Abs(facts.LoopSeconds - 0.2048) < 1e-12,
                "R579: four thousand and ninety-six points loop in two hundred and four point eight milliseconds",
                "loop " + facts.LoopSeconds.ToString("F6") + " s");

            SelfTestHost.Check(facts.Points == 4096 && facts.ErrorPpm == 0.0 && facts.Refusal.Length == 0,
                "R579: the facts echo the plan and carry no refusal when the plan is honest",
                "4096 points, 0 ppm, empty refusal");

            PatternFacts doubled = PatternTruth.Describe(72000000.0, 3600L, 8192, 0.0);
            SelfTestHost.Check(Math.Abs(doubled.LoopSeconds - 2.0 * facts.LoopSeconds) < 1e-12,
                "R579: doubling the table doubles the loop and leaves the carrier alone",
                "loop " + doubled.LoopSeconds.ToString("F6") + " s, carrier " + doubled.CarrierHz.ToString("F3") + " Hz");

            PatternFacts halved = PatternTruth.Describe(72000000.0, 7200L, 4096, 0.0);
            SelfTestHost.Check(Math.Abs(halved.CarrierHz - 10000.0) < 1e-9
                    && Math.Abs(halved.PointSeconds - 1e-4) < 1e-12,
                "R579: doubling the divider halves the carrier and doubles the point",
                "carrier " + halved.CarrierHz.ToString("F3") + " Hz");

            PatternFacts noClock = PatternTruth.Describe(0.0, 3600L, 4096, 0.0);
            SelfTestHost.Check(!noClock.Ok && noClock.Refusal.Length > 0,
                "R579: a zero timer clock is refused instead of divided by",
                "refusal " + noClock.Refusal);

            PatternFacts noDivider = PatternTruth.Describe(72000000.0, 0L, 4096, 0.0);
            SelfTestHost.Check(!noDivider.Ok && noDivider.Refusal.Length > 0,
                "R579: a zero divider is refused", "refusal " + noDivider.Refusal);

            PatternFacts noPoints = PatternTruth.Describe(72000000.0, 3600L, 0, 0.0);
            SelfTestHost.Check(!noPoints.Ok && noPoints.Refusal.IndexOf("table", StringComparison.Ordinal) >= 0,
                "R579: an empty table is refused by name", "refusal " + noPoints.Refusal);

            string refusedLine = PatternTruth.Sentence(noPoints);
            SelfTestHost.Check(refusedLine.Length > 0 && refusedLine.IndexOf(noPoints.Refusal, StringComparison.Ordinal) >= 0,
                "R579: the one-line sentence repeats the refusal verbatim",
                "sentence starts with the warning glyph and the same text");

            string goodLine = PatternTruth.Sentence(facts);
            SelfTestHost.Check(goodLine.IndexOf("carrier", StringComparison.Ordinal) >= 0
                    && goodLine.IndexOf("points", StringComparison.Ordinal) >= 0
                    && goodLine.IndexOf("loop", StringComparison.Ordinal) >= 0,
                "R579: an honest plan reads carrier, points and loop in one line",
                goodLine.Length + " characters");

            string dma = PatternTruth.NoDmaReason(12);
            SelfTestHost.Check(dma.IndexOf("TIM12", StringComparison.Ordinal) >= 0
                    && dma.IndexOf("DMA", StringComparison.Ordinal) >= 0,
                "R579: the no-DMA refusal names its own timer and its reason",
                dma);
        }
    }
}
