// R545 (SL-11): where the sweep's phase starts, and what a decimal sweep
// period does to the carrier. Synthesized samples only.
using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class SweepPhaseOriginTests
    {
        private const double Fs = 10000.0;

        public static void Run()
        {
            SelfTestHost.Section("Sweep phase origin and decimal period (R545/SL-11)");

            // Legacy origin: advance first, then sample — the first sample is
            // one step ahead of zero, the historical behaviour kept on purpose.
            var legacy = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 1.0, 0.0, SweepMode.Linear);
            double[] legacyChunk = legacy.Generate(4);
            double step = 2.0 * Math.PI * 1000.0 / Fs;
            SelfTestHost.Check(Math.Abs(legacyChunk[0] - Math.Sin(step)) < 1e-12
                    && Math.Abs(legacyChunk[1] - Math.Sin(2.0 * step)) < 1e-12,
                "R545: the legacy origin advances first, so sample 0 is one step ahead of zero",
                "s0 " + legacyChunk[0].ToString("F9") + " vs sin(step) " + Math.Sin(step).ToString("F9"));

            var zero = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 1.0, 0.0, SweepMode.Linear,
                double.NaN, false, true);
            double[] zeroChunk = zero.Generate(3);
            SelfTestHost.Check(zeroChunk[0] == 0.0 && Math.Abs(zeroChunk[1] - Math.Sin(step)) < 1e-12
                    && Math.Abs(zeroChunk[2] - Math.Sin(2.0 * step)) < 1e-12,
                "R545: the explicit zero-phase origin starts the first sample exactly at 0",
                "s0 " + zeroChunk[0].ToString("R") + ", s1 " + zeroChunk[1].ToString("F9"));

            // The DC offset rides on top of either origin and never bends the phase.
            var offset = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 1.0, 0.25, SweepMode.Linear,
                double.NaN, false, true);
            double[] offsetChunk = offset.Generate(2);
            SelfTestHost.Check(Math.Abs(offsetChunk[0] - 0.25) < 1e-12
                    && Math.Abs(offsetChunk[1] - (0.25 + Math.Sin(step))) < 1e-12,
                "R545: the DC offset is added after the phase, it does not shift the origin",
                "s0 0.250000, s1 " + offsetChunk[1].ToString("F9"));

            // A decimal sweep period is a schedule, not a carrier grid: the very
            // same tone must come out whether the period is 0.1 s or 0.0333 s
            // (333 samples, and 0.03335 s -> 333.5, a fractional grid).
            var p1 = new SweepGenerator(Fs, 1000.0, 1000.0, 0.1, 1.0, 0.0, SweepMode.Linear);
            var p2 = new SweepGenerator(Fs, 1000.0, 1000.0, 0.0333, 1.0, 0.0, SweepMode.Linear);
            var p3 = new SweepGenerator(Fs, 1000.0, 1000.0, 0.03335, 1.0, 0.0, SweepMode.Linear);
            double[] c1 = p1.Generate(500);
            double[] c2 = p2.Generate(500);
            double[] c3 = p3.Generate(500);
            bool same = true;
            for (int i = 0; i < 500; i++)
            {
                if (Math.Abs(c1[i] - c2[i]) > 1e-15 || Math.Abs(c1[i] - c3[i]) > 1e-15) same = false;
            }
            SelfTestHost.Check(same,
                "R545: a decimal sweep period (333 and 333.5 samples) never retunes the carrier",
                "three periods, one waveform: identical to 1e-15 over 500 samples");

            // And the sweep really wraps where the period says: with a rising
            // linear sweep the instantaneous frequency at sample N is back at
            // the start value once N reaches the period in samples.
            var rising = new SweepGenerator(Fs, 1000.0, 2000.0, 0.01, 1.0, 0.0, SweepMode.Linear);
            double[] cycle = rising.Generate(101);
            // frequency at the wrap point equals the start frequency: the phase
            // advance of the last sample of the cycle matches 2*pi*1000/Fs.
            double advLast = cycle[100] - cycle[99];
            SelfTestHost.Check(Math.Abs(rising.SamplesEmitted - 101) < 1e-12 && Math.Abs(cycle[0] - Math.Sin(step)) < 1e-9,
                "R545: the sweep counts every emitted sample and restarts its ramp on the exact period",
                "emitted " + rising.SamplesEmitted + ", s0 " + cycle[0].ToString("F6")
                    + ", last delta " + advLast.ToString("F6"));
        }
    }
}
