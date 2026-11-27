// R582: three untouched families in one round — DeepMeasure, the mask library
// and the logic block's run-length compaction. Numbers derived from the
// contract, never from the implementation.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class DeepMaskBlockTests
    {
        private const double Fs = 10000.0;

        private static double[] Sine(int n, double hz, double amp, double offset)
        {
            double[] t = new double[n];
            for (int i = 0; i < n; i++) t[i] = offset + amp * Math.Sin(2.0 * Math.PI * hz * i / Fs);
            return t;
        }

        public static void Run()
        {
            SelfTestHost.Section("Deep measurement of a whole block (R582)");

            DeepMeasureResult r = DeepMeasure.Analyze(Sine(10000, 1000.0, 1.0, 0.0), Fs);
            SelfTestHost.Check(r.ValidSamples == 10000 && r.NonFiniteSamples == 0,
                "R582: ten thousand finite samples are all counted as valid",
                "valid " + r.ValidSamples + ", non-finite " + r.NonFiniteSamples);

            SelfTestHost.Check(Math.Abs(r.Vmax - 0.9510565162951535) < 1e-9
                    && Math.Abs(r.Vmin + 0.9510565162951535) < 1e-9,
                "R582: the extrema are the sampled ones, the tenth-sample grid",
                "max " + r.Vmax.ToString("F6") + " min " + r.Vmin.ToString("F6"));

            SelfTestHost.Check(Math.Abs(r.Vpp - 1.9021130325903071) < 1e-9,
                "R582: the peak to peak follows from those extrema", "Vpp " + r.Vpp.ToString("F6"));

            SelfTestHost.Check(Math.Abs(r.Mean) < 1e-9,
                "R582: ten whole cycles average to zero", "mean " + r.Mean.ToString("E3"));

            SelfTestHost.Check(Math.Abs(r.Rms - 0.7071067811865476) < 1e-3,
                "R582: the RMS of a unit sine is one over root two", "rms " + r.Rms.ToString("F6"));

            SelfTestHost.Check(Math.Abs(r.CycleCount - 999) <= 1,
                "R582: the analyzer finds the ten-sample period, so the record holds nine hundred and ninety-nine complete cycles",
                "cycles " + r.CycleCount + " (10000 samples over a 10-sample period, less the unfinished tail)");

            SelfTestHost.Check(r.SeamCount == 0,
                "R582: a seam-free block reports no refused seam", "SeamCount 0");

            SelfTestHost.Check(r.Cycles != null && r.Cycles.Count == r.CycleCount,
                "R582: the per-cycle list matches the cycle count",
                "list " + (r.Cycles == null ? -1 : r.Cycles.Count) + " of " + r.CycleCount);

            double[] lifted = Sine(10000, 1000.0, 1.0, 0.25);
            DeepMeasureResult shifted = DeepMeasure.Analyze(lifted, Fs);
            SelfTestHost.Check(Math.Abs(shifted.Mean - 0.25) < 1e-9,
                "R582: a lifted wave reports the lift as its mean",
                "mean " + shifted.Mean.ToString("F6"));

            DeepMeasureResult longer = DeepMeasure.Analyze(Sine(20000, 1000.0, 1.0, 0.0), Fs);
            SelfTestHost.Check(longer.CycleCount - r.CycleCount == 1000,
                "R582: doubling the block adds exactly one thousand cycles at ten samples per hertz",
                "cycles " + r.CycleCount + " then " + longer.CycleCount);

            double[] broken = Sine(1000, 1000.0, 1.0, 0.0);
            broken[500] = double.NaN;
            DeepMeasureResult withNan = DeepMeasure.Analyze(broken, Fs);
            SelfTestHost.Check(withNan.NonFiniteSamples == 1 && withNan.ValidSamples == 999,
                "R582: one NaN is counted, not hidden, and the rest stays valid",
                "non-finite " + withNan.NonFiniteSamples + ", valid " + withNan.ValidSamples);

            SelfTestHost.Section("Mask library segments (R582)");

            List<MaskSegment> sineMask = MaskLibrary.SineMask(Fs, 1000.0, 2, 1.0, 0.0, 0.1, 16);
            SelfTestHost.Check(sineMask != null && sineMask.Count > 0,
                "R582: a sine mask comes back with segments", "segments " + (sineMask == null ? -1 : sineMask.Count));

            bool refusedRate = false;
            try { MaskLibrary.SineMask(0.0, 1000.0, 2, 1.0, 0.0, 0.1, 16); }
            catch (ArgumentException) { refusedRate = true; }
            SelfTestHost.Check(refusedRate,
                "R582: a zero sample rate is refused by the mask builder", "0 Hz -> ArgumentException");

            bool refusedSegments = false;
            try { MaskLibrary.SineMask(Fs, 1000.0, 2, 1.0, 0.0, 0.1, 0); }
            catch (ArgumentException) { refusedSegments = true; }
            SelfTestHost.Check(refusedSegments,
                "R582: a zero segment count is refused", "segmentsPerPeriod 0 -> ArgumentException");

            SelfTestHost.Section("Logic block compaction (R582)");

            List<KeyValuePair<ushort, ushort>> none = LogicBlock.Compact(null);
            SelfTestHost.Check(none != null && none.Count == 0,
                "R582: a missing word array compacts to nothing", "null -> empty");

            List<KeyValuePair<ushort, ushort>> empty = LogicBlock.Compact(new ushort[0]);
            SelfTestHost.Check(empty != null && empty.Count == 0,
                "R582: an empty array compacts to nothing", "0 words -> empty");

            ushort[] flat = new ushort[100];
            for (int i = 0; i < flat.Length; i++) flat[i] = 0x0005;
            List<KeyValuePair<ushort, ushort>> flatPairs = LogicBlock.Compact(flat);
            SelfTestHost.Check(flatPairs.Count == 1,
                "R582: a hundred identical words are one run", "runs " + flatPairs.Count);

            ushort[] alternating = new ushort[100];
            for (int i = 0; i < alternating.Length; i++) alternating[i] = (ushort)(i % 2 == 0 ? 0x0001 : 0x0002);
            List<KeyValuePair<ushort, ushort>> manyPairs = LogicBlock.Compact(alternating);
            SelfTestHost.Check(manyPairs.Count == 100,
                "R582: a word that changes every sample is a hundred runs", "runs " + manyPairs.Count);

            ushort[] blocky = new ushort[90];
            for (int i = 0; i < 30; i++) blocky[i] = 0x0001;
            for (int i = 30; i < 60; i++) blocky[i] = 0x0002;
            for (int i = 60; i < 90; i++) blocky[i] = 0x0004;
            SelfTestHost.Check(LogicBlock.Compact(blocky).Count == 3,
                "R582: three steady thirds are three runs", "runs 3");
        }
    }
}
