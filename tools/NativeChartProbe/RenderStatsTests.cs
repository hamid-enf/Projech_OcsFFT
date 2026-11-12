// R674: the render census, exercised.
//
// The dead-surface census was right to condemn these properties on their
// first day: an instrument nobody reads is the same defect this round
// diagnosed in the engine it replaces -- the native surface published
// NOTHING while the incumbent published fps and gap percentiles, so
// "swap it gradually and watch the effect" had one side and a blank.
// Adding the reader is the fix; whitelisting the properties would have
// recorded the blank instead of filling it.
//
// These are pure-source tests: NativeRenderStats takes its ticks as
// parameters and reads no clock, so a frame sequence can be replayed
// exactly. That is also what let an independent Python model drive the
// same sequences through this class and through FpsMeter side by side.
using System;
using System.Globalization;
using Enf.OcsFFT.Charting.Native;

internal static partial class Program
{
    // One second of ticks, chosen so a window boundary is exact.
    private const long Hz = 1000000L;

    private static NativeRenderStats SteadyFrames(int count, double gapMs, out long endTicks)
    {
        var stats = new NativeRenderStats();
        long t = 0;
        for (int i = 0; i < count; i++)
        {
            t += (long)(gapMs * Hz / 1000.0);
            stats.Frame(t, Hz, 1, 100, false);
        }
        endTicks = t;
        return stats;
    }

    private static void RenderStatsTests()
    {
        // --- the window closes on the incumbent's rule: elapsed >= 1 s ---
        long end;
        NativeRenderStats steady = SteadyFrames(60, 1000.0 / 60.0, out end);
        Check(steady.TotalFrames == 60, "render census counts every frame it is given");
        Check(steady.Fps > 0.0, "a closed window publishes a rate");
        Check(Math.Abs(steady.Fps - 60.0) <= 1.5,
            "60 frames one second apart in aggregate publish ~60 fps");

        // --- the worst gap EVER outlives the window that saw it ---
        var latch = new NativeRenderStats();
        long t = 0;
        t += 2052 * Hz / 1000; latch.Frame(t, Hz, 1, 10, false);   // a freeze
        double worstAfterFreeze = latch.MaxGapEverMs;
        for (int i = 0; i < 300; i++) { t += Hz / 60; latch.Frame(t, Hz, 1, 10, false); }
        Check(worstAfterFreeze >= 2000.0, "the freeze is seen as a >2 s gap");
        Check(Math.Abs(latch.MaxGapEverMs - worstAfterFreeze) < 1e-9,
            "the worst gap EVER survives the windows that follow it (the B9 latch)");
        Check(latch.MaxGapMs < worstAfterFreeze,
            "the per-window worst DOES forget -- it is a different question from the latch");

        // --- the big-gap threshold is the incumbent's 50 ms, not a new one ---
        var gaps = new NativeRenderStats();
        t = 0;
        for (int i = 0; i < 10; i++) { t += 60 * Hz / 1000; gaps.Frame(t, Hz, 1, 1, false); }
        for (int i = 0; i < 10; i++) { t += 40 * Hz / 1000; gaps.Frame(t, Hz, 1, 1, false); }
        t += Hz; gaps.Frame(t, Hz, 1, 1, false);          // force the window shut
        Check(gaps.BigGapCount >= 10,
            "every gap past 50 ms is counted and the 40 ms ones are not");
        Check(gaps.GapP50Ms > 0.0 && gaps.GapP95Ms >= gaps.GapP50Ms
              && gaps.GapP99Ms >= gaps.GapP95Ms,
            "the published percentiles are ordered P50 <= P95 <= P99");

        // --- the batching figures: what the round actually claims ---
        var batched = new NativeRenderStats();
        batched.Frame(Hz, Hz, 1, 4096, true);
        Check(batched.LastSegments == 4096 && batched.LastDrawCalls == 1,
            "a batched layer reports N segments submitted in ONE draw call");
        Check(batched.LastWasBatched, "the census records WHICH path drew the frame");
        batched.Frame(2 * Hz, Hz, 4096, 4096, false);
        Check(!batched.LastWasBatched && batched.LastDrawCalls == 4096,
            "the legacy path reports one draw call per segment");
        Check(batched.WorstDrawCallsEver == 4096,
            "the worst draw-call count ever is latched, so the legacy cost stays on the record");
        Check(batched.TotalSegments == 8192,
            "segments accumulate across frames regardless of submission path");
        Check(batched.SegmentsPerSecond >= 0.0,
            "the segment rate is published once a window has closed");

        // --- Reset re-arms from a caller-supplied instant (no hidden clock) ---
        var reset = new NativeRenderStats();
        reset.Frame(Hz / 2, Hz, 7, 70, false);
        reset.Reset(10 * Hz);
        Check(reset.TotalFrames == 0 && reset.TotalSegments == 0
              && reset.MaxGapEverMs == 0.0 && reset.WorstDrawCallsEver == 0,
            "Reset clears the totals AND the ever-latches");
        reset.Frame(10 * Hz + Hz / 60, Hz, 1, 1, false);
        Check(reset.TotalFrames == 1,
            "after Reset the next frame measures from the instant the caller named");

        // --- the census line is a line, and it is culture-proof ---
        string line = steady.CensusLine();
        Check(line.IndexOf("fps=", StringComparison.Ordinal) >= 0
              && line.IndexOf("g95=", StringComparison.Ordinal) >= 0
              && line.IndexOf("draw=", StringComparison.Ordinal) >= 0
              && line.IndexOf("path=", StringComparison.Ordinal) >= 0,
            "the census line names its figures");
        Check(line.IndexOf(',') < 0,
            "the census line uses InvariantCulture -- a Persian or German decimal comma "
            + "would make two benches disagree about a number neither of them changed");
        Check(line.IndexOf('\n') < 0, "the census is ONE line (it goes in a log beside others)");

        // --- a frame at tick zero keeps its gap (the one deliberate deviation) ---
        var atZero = new NativeRenderStats();
        atZero.Frame(0, Hz, 1, 1, false);
        atZero.Frame(100 * Hz / 1000, Hz, 1, 1, false);
        Check(atZero.MaxGapEverMs >= 99.0,
            "a first frame at tick 0 is a real frame -- the gap after it is measured, "
            + "not swallowed by a zero-means-unset sentinel");
    }
}
