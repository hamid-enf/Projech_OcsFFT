// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / LoopGridTests.cs
// ---------------------------------------------------------------------------
// R647 FRONT B — the three Signal-Lab rows that all turn on the same
// question: WHERE EXACTLY DOES A BOUNDARY FALL?
//
//   SL-09  a repeated interval may not inherit its own rounding error.
//   SL-17  the period of a long table, measured instead of aliased.
//   SL-04  what the seam costs, in the spectrum.
//
// Every number here was computed first, from first principles, by
// tools/mirrors/mirror_r647_loop_grid.py. If this file and that file
// ever disagree, BOTH are suspect until the disagreement is explained.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class LoopGridTests
    {
        /// <summary>A flat source — a burst of DC against a zero idle makes
        /// every burst boundary readable in the output itself.</summary>
        private sealed class FlatSource : ISampleSource
        {
            private readonly double _level;
            public FlatSource(double rateHz, double level) { SampleRateHz = rateHz; _level = level; }
            public double SampleRateHz { get; private set; }
            public long SamplesEmitted { get; private set; }
            public double[] Generate(int count)
            {
                var block = new double[count];
                for (int i = 0; i < count; i++) block[i] = _level;
                SamplesEmitted += count;
                return block;
            }
            public void Reset() { SamplesEmitted = 0; }
        }

        internal static void Run()
        {
            SelfTestHost.Section("R647 loop grid, period estimate and seam spur (SL-09, SL-17, SL-04)");

            // =========================================================
            // SL-09 — the grid
            // =========================================================
            const double exact = 1000.75;        // 1.00075 ms at 1 MS/s
            const int reps = 1000;
            double ideal = exact * reps;
            long truncated = SampleGrid.TruncatedBoundary(reps, exact);
            long rounded = (long)Math.Floor(exact + 0.5) * reps;
            long gridded = SampleGrid.Boundary(reps, exact);

            SelfTestHost.Check(truncated == 1000000 && ideal == 1000750.0
                && truncated - ideal == -750.0,
                "R647/SL-09 drift: one truncated count, repeated a thousand times, "
                + "ends 750 samples (0.75 ms at 1 MS/s) early");
            SelfTestHost.Check(rounded == 1001000 && rounded - ideal == +250.0,
                "R647/SL-09 drift: ROUNDING is not the fix - the same accumulation "
                + "with the other sign (+250 samples)");
            SelfTestHost.Check(gridded == 1000750,
                "R647/SL-09 grid: the thousandth boundary lands exactly where it should");

            double worstDrift = 0.0;
            bool onlyTwoLengths = true;
            for (long k = 0; k <= 100000; k++)
            {
                double drift = Math.Abs(SampleGrid.Drift(k, exact));
                if (drift > worstDrift) worstDrift = drift;
                if (k < 100000)
                {
                    long len = SampleGrid.Interval(k, exact);
                    if (len != 1000 && len != 1001) onlyTwoLengths = false;
                }
            }
            SelfTestHost.Check(worstDrift <= 0.5,
                "R647/SL-09 grid: the accumulated error stays under half a sample "
                + "for a hundred thousand repetitions");
            SelfTestHost.Check(onlyTwoLengths,
                "R647/SL-09 grid: no sample is invented - every interval is 1000 or 1001");

            bool wholeIsIdentical = SampleGrid.IsExactlyWhole(1000.0);
            for (long k = 0; k <= 10000 && wholeIsIdentical; k++)
            {
                if (SampleGrid.Boundary(k, 1000.0) != SampleGrid.TruncatedBoundary(k, 1000.0))
                    wholeIsIdentical = false;
                if (k < 10000 && SampleGrid.Interval(k, 1000.0) != 1000)
                    wholeIsIdentical = false;
            }
            SelfTestHost.Check(wholeIsIdentical,
                "R647/SL-09 CONTROL: an exact integer duration is bit-identical to the "
                + "old truncation - the grid is invisible unless it is needed");

            // the engine: a 50-burst train whose period is 1000.75 samples
            var drifted = SequenceSource.Burst(new FlatSource(1000000.0, 1.0),
                500, 1000, 50, 0.0, 500.0, exact);
            double[] out1 = drifted.Generate(51000);
            var legacy = SequenceSource.Burst(new FlatSource(1000000.0, 1.0),
                500, 1000, 50, 0.0);
            double[] out0 = legacy.Generate(51000);
            // burst 0 starts at sample 0, which is not a transition: the
            // first edge the scan sees is burst 1.
            int edgesGrid = 1, edgesOld = 1;
            long lastGridEdge = -1, lastOldEdge = -1;
            double worstGridEdge = 0.0, worstOldEdge = 0.0;
            for (int i = 1; i < out1.Length; i++)
            {
                if (out1[i] > 0.5 && out1[i - 1] <= 0.5)
                {
                    double want = edgesGrid * exact;
                    worstGridEdge = Math.Max(worstGridEdge, Math.Abs(i - want));
                    lastGridEdge = i; edgesGrid++;
                }
                if (out0[i] > 0.5 && out0[i - 1] <= 0.5)
                {
                    double want = edgesOld * exact;
                    worstOldEdge = Math.Max(worstOldEdge, Math.Abs(i - want));
                    lastOldEdge = i; edgesOld++;
                }
            }
            // edge 0 is at sample 0 and is not a transition, so both counts
            // are one short of the burst count.
            SelfTestHost.Check(edgesGrid == 50 && edgesOld == 50,
                "R647/SL-09 engine: both layouts still play exactly fifty bursts");
            SelfTestHost.Check(worstGridEdge <= 0.5 && lastGridEdge == 49037,
                "R647/SL-09 engine: on the grid every burst starts within ONE sample "
                + "of k x 1000.75 (the 50th at 49037)");
            SelfTestHost.Check(worstOldEdge > 36.0 && lastOldEdge == 49000,
                "R647/SL-09 engine: the truncated layout is already 37 samples adrift "
                + "after fifty bursts, and it never recovers");

            var same0 = SequenceSource.Burst(new FlatSource(1000000.0, 1.0), 500, 1000, 20, 0.0);
            var same1 = SequenceSource.Burst(new FlatSource(1000000.0, 1.0), 500, 1000, 20, 0.0, 500.0, 1000.0);
            double[] a0 = same0.Generate(20000), a1 = same1.Generate(20000);
            bool identical = a0.Length == a1.Length;
            for (int i = 0; i < a0.Length && identical; i++) if (a0[i] != a1[i]) identical = false;
            SelfTestHost.Check(identical,
                "R647/SL-09 CONTROL: a whole-sample burst period generates the identical "
                + "stream with and without the grid");

            // =========================================================
            // SL-17 — the period estimator
            // =========================================================
            var lawFrac = new double[1024];
            for (int i = 0; i < 1024; i++) lawFrac[i] = Math.Sin(2.0 * Math.PI * 1000 * i / 48000);
            var sine60 = new double[1000];
            for (int i = 0; i < 1000; i++) sine60[i] = Math.Sin(2.0 * Math.PI * 60 * i / 48000);
            double strength;
            double pFrac = LoopSeam.EstimatePeriod(lawFrac, out strength);
            SelfTestHost.Check(Math.Abs(pFrac - 48.0126) < 1e-3,
                "R647/SL-17 CONTROL: the 21.333-cycle table the battery already pins "
                + "measures exactly what it always did (48.0126)");
            SelfTestHost.Check(LoopSeam.EstimatePeriod(sine60, out strength) == 0.0 && strength == 0.0,
                "R647/SL-17 CONTROL: 1.25 cycles is still an honest refusal");

            // the alias: a 0.1249 fs tone folds through a stride decimation
            var aliased = new double[65536];
            for (int i = 0; i < 65536; i++)
                aliased[i] = Math.Sin(2.0 * Math.PI * i / 1000.0)
                           + 1.4 * Math.Sin(2.0 * Math.PI * 0.1249 * i + 0.4);
            double pAlias = LoopSeam.EstimatePeriod(aliased, out strength);
            SelfTestHost.Check(Math.Abs(pAlias - 1000.0) < 1.0 && strength > 0.75,
                "R647/SL-17 alias: the group is averaged, so a 0.1249 fs tone no longer "
                + "turns a 1000-sample period into 10001");

            // the shoulder: eight cycles that used to be refused
            var shoulder = new double[8192];
            for (int i = 0; i < 8192; i++)
                shoulder[i] = Math.Sin(2.0 * Math.PI * i / 1000.0)
                            + 0.3 * Math.Sin(6.0 * Math.PI * i / 1000.0 + 0.7);
            double pShoulder = LoopSeam.EstimatePeriod(shoulder, out strength);
            SelfTestHost.Check(Math.Abs(pShoulder - 1000.0) / 1000.0 < 2e-3 && strength > 0.75,
                "R647/SL-17 shoulder: eight cycles of a 1000-sample period are measured, "
                + "not refused as unmeasurable");

            // the octave: a decimated search can only see a multiple
            var octave = new double[131072];
            for (int i = 0; i < 131072; i++)
                octave[i] = Math.Sin(2.0 * Math.PI * i / 17.0)
                          + 0.3 * Math.Sin(6.0 * Math.PI * i / 17.0 + 0.7);
            double pOctave = LoopSeam.EstimatePeriod(octave, out strength);
            SelfTestHost.Check(Math.Abs(pOctave - 17.0) < 0.01,
                "R647/SL-17 octave: the winner is confirmed at FULL rate, so a 17-sample "
                + "period is 17 and not 272");

            // the published criterion, checked at two sweep points
            var sweepA = new double[32768];
            for (int i = 0; i < 32768; i++)
                sweepA[i] = Math.Sin(2.0 * Math.PI * i / 37.5)
                          + 0.3 * Math.Sin(6.0 * Math.PI * i / 37.5 + 0.7);
            double pA = LoopSeam.EstimatePeriod(sweepA, out strength);
            var sweepB = new double[65536];
            for (int i = 0; i < 65536; i++)
                sweepB[i] = Math.Sin(2.0 * Math.PI * i / 2500.5)
                          + 0.3 * Math.Sin(6.0 * Math.PI * i / 2500.5 + 0.7);
            double pB = LoopSeam.EstimatePeriod(sweepB, out strength);
            SelfTestHost.Check(LoopSeam.PeriodErrorCriterion == 3e-3
                && Math.Abs(pA - 37.5) / 37.5 < LoopSeam.PeriodErrorCriterion
                && Math.Abs(pB - 2500.5) / 2500.5 < LoopSeam.PeriodErrorCriterion,
                "R647/SL-17 criterion: the published end-to-end bound (3e-3) holds at "
                + "both ends of the sweep - 37.5 and 2500.5 samples");

            // =========================================================
            // SL-04 — what the seam costs
            // =========================================================
            var lawExact = new double[1008];
            for (int i = 0; i < 1008; i++) lawExact[i] = Math.Sin(2.0 * Math.PI * 1000 * i / 48000);
            LoopSeam.SeamSpurReport clean = LoopSeam.MeasureSeamSpur(lawExact, 48000.0);
            SelfTestHost.Check(clean != null && clean.PeakBin == 21
                && Math.Abs(clean.PeakFrequencyHz - 1000.0) < 1e-9
                && clean.WorstSpurDbc < -250.0
                && clean.Sentence.Contains("single line"),
                "R647/SL-04 spur: 21 whole cycles in 1008 samples is ONE line at exactly "
                + "1000.000 Hz - looping it costs nothing");

            LoopSeam.SeamSpurReport dirty = LoopSeam.MeasureSeamSpur(lawFrac, 48000.0);
            SelfTestHost.Check(dirty != null && dirty.PeakBin == 21
                && Math.Abs(dirty.PeakFrequencyHz - 984.375) < 1e-9
                && dirty.WorstSpurDbc > -15.0 && dirty.WorstSpurDbc < -13.0,
                "R647/SL-04 spur: the 21.333-cycle table does not play the 1000 Hz that "
                + "was asked for - it plays 984.375 with a forest 14 dB down");

            double bestDbc;
            int bestWindow = LoopSeam.BestCrossfadeWindow(lawFrac, out bestDbc);
            SelfTestHost.Check(bestWindow == 384 && bestDbc < -20.0 && bestDbc > -21.0
                && bestDbc - dirty.WorstSpurDbc > -10.0,
                "R647/SL-04 crossfade: the best window in the whole ladder (384 of 1024 "
                + "samples) buys 6 dB - the crossfade repairs the picture, not the spectrum");

            SelfTestHost.Check(dirty.Sentence.Contains("only a whole-cycle length removes it"),
                "R647/SL-04: and the product says so, in the panel, in words");

            var tooLong = new double[9000];
            for (int i = 0; i < 9000; i++) tooLong[i] = Math.Sin(2.0 * Math.PI * i / 123.0);
            SelfTestHost.Check(LoopSeam.MeasureSeamSpur(tooLong, 48000.0) == null,
                "R647/SL-04 CONTROL: a length that is neither a power of two nor small "
                + "enough to transform directly is refused, never guessed");
        }
    }
}
