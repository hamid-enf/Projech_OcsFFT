// =====================================================================
// ENF OcsFFT — Core / SelfTest / RfVnaDesignCompareTests.cs
// ---------------------------------------------------------------------
// Design versus measurement. The value of this is not the subtraction;
// it is the refusal to compare things that are not comparable, and the
// ability to say WHERE a design stops meeting its spec instead of only
// how far off one point is.
//
// Two failures during development, both kept as tests:
//   * the model's FIRST frequency was rejected as "could not
//     interpolate" because an exact hit on a model point was treated as
//     needing two neighbours — a band edge silently discarded;
//   * my own expectation for a worst-in-band value was wrong, because a
//     band ends where the metric CROSSES the limit, not where the
//     worst value happens to be.
// =====================================================================
using System;
using System.Numerics;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfVnaDesignCompareTests
    {
        private static SParameterSet Make(double[] freq,
            Func<double, int, Complex> s11, Func<double, int, Complex> s21)
        {
            var set = new SParameterSet
            {
                Ports = 2, RefZ = new[] { 50.0 }, FreqHz = freq,
                S = new Complex[freq.Length, 2, 2]
            };
            for (int i = 0; i < freq.Length; i++)
            {
                set.S[i, 0, 0] = s11(freq[i], i);
                set.S[i, 1, 0] = s21(freq[i], i);
                set.S[i, 0, 1] = s21(freq[i], i);
                set.S[i, 1, 1] = s11(freq[i], i);
            }
            return set;
        }

        public static void Run()
        {
            SelfTestHost.Section("RF VNA design vs measurement: comparison and compliance bands");

            // The board is 1 dB better in S21 and 3 dB worse in S11 than the model.
            double[] modelF = { 1.0e9, 1.05e9, 1.1e9, 1.15e9, 1.2e9 };
            double[] measF = { 1.0e9, 1.1e9, 1.2e9 };
            SParameterSet model = Make(modelF,
                (f, i) => Complex.FromPolarCoordinates(0.1, -0.2 * i),
                (f, i) => Complex.FromPolarCoordinates(0.5, 0.1 * i));
            SParameterSet meas = Make(measF,
                (f, i) => Complex.FromPolarCoordinates(0.1412538, -0.2 * 2 * i),
                (f, i) => Complex.FromPolarCoordinates(0.445448, 0.1 * 2 * i));

            VnaComparisonReport rep = RfVnaDesignComparison.Compare(meas, model, 1e8);
            SelfTestHost.Check(rep.Comparable, "RF-D1: coarse measurement against a fine model compares",
                rep.RefusalReason);

            // The band EDGE case that was a real bug: 1.0 GHz sits exactly on the
            // model's first point and used to be discarded.
            SelfTestHost.Check(rep.OverlappingPoints == 3,
                "RF-D1: a measured point sitting exactly on the model's first frequency is compared",
                rep.OverlappingPoints + " compared, " + rep.ModelCouldNotInterpolate + " skipped");

            SelfTestHost.Check(Math.Abs(rep.MeanS11DbDelta - 3.0) < 0.02,
                "RF-D1: the +3 dB S11 difference is found", rep.MeanS11DbDelta.ToString("F3"));
            SelfTestHost.Check(Math.Abs(rep.MeanS21DbDelta + 1.0) < 0.02,
                "RF-D1: the -1 dB S21 difference is found", rep.MeanS21DbDelta.ToString("F3"));

            SelfTestHost.Check(rep.SamplingNote.IndexOf("MODEL was interpolated", StringComparison.Ordinal) >= 0
                && rep.SamplingNote.IndexOf("never interpolated", StringComparison.Ordinal) >= 0,
                "RF-D1: the report states which side was interpolated and which was not");

            // Disjoint bands: refuse, and count every point that fell outside.
            SParameterSet far = Make(new[] { 3e9, 3.1e9, 3.2e9 }, (f, i) => Complex.Zero, (f, i) => Complex.Zero);
            VnaComparisonReport r2 = RfVnaDesignComparison.Compare(far, model, 1e8);
            SelfTestHost.Check(!r2.Comparable
                && r2.RefusalReason.IndexOf("do not overlap", StringComparison.Ordinal) >= 0,
                "RF-D2: two bands that do not overlap are refused, not compared as zeros",
                r2.RefusalReason.Length > 50 ? r2.RefusalReason.Substring(0, 50) : r2.RefusalReason);
            SelfTestHost.Check(r2.MeasuredOutsideModel == 3,
                "RF-D2: every out-of-model point is counted", r2.MeasuredOutsideModel.ToString());

            // A hole in the model must not be bridged.
            SParameterSet holed = Make(new[] { 1.0e9, 1.1e9, 2.0e9, 2.1e9 },
                (f, i) => Complex.FromPolarCoordinates(0.1, 0),
                (f, i) => Complex.FromPolarCoordinates(0.5, 0));
            SParameterSet mid = Make(new[] { 1.5e9 }, (f, i) => Complex.One, (f, i) => Complex.One);
            VnaComparisonReport r3 = RfVnaDesignComparison.Compare(mid, holed, 2e8);
            SelfTestHost.Check(r3.OverlappingPoints == 0 && r3.ModelCouldNotInterpolate == 1,
                "RF-D2: a 900 MHz hole in the model is not interpolated across",
                r3.ModelCouldNotInterpolate + " skipped");

            // Port-count mismatch must be refused: S11 of a 1-port is not S11 of a 2-port.
            SParameterSet onePort = Make(new[] { 1e9, 1.1e9 }, (f, i) => Complex.One, (f, i) => Complex.Zero);
            onePort.Ports = 1;
            VnaComparisonReport r4 = RfVnaDesignComparison.Compare(onePort, model, 1e8);
            SelfTestHost.Check(!r4.Comparable
                && r4.RefusalReason.IndexOf("pair S-parameters", StringComparison.Ordinal) >= 0,
                "RF-D3: a 1-port set is not compared against a 2-port model",
                r4.RefusalReason.Length > 45 ? r4.RefusalReason.Substring(0, 45) : r4.RefusalReason);

            // Compliance bands: where does the design meet its spec?
            double[] bandF = { 1.0e9, 1.1e9, 1.2e9, 1.3e9, 1.4e9 };
            double[] s11db = { -15, -12, -5, -8, -14 };
            SParameterSet comp = Make(bandF,
                (f, i) => Complex.FromPolarCoordinates(Math.Pow(10, s11db[i] / 20.0), 0),
                (f, i) => Complex.FromPolarCoordinates(0.9, 0));
            System.Collections.Generic.List<VnaComplianceBand> bands =
                RfVnaDesignComparison.Compliance(comp, VnaComparisonMetric.S11Db, -10.0, "board");
            SelfTestHost.Check(bands.Count >= 3,
                "RF-D4: compliance splits the sweep into pass and fail bands", bands.Count + " bands");

            VnaComplianceBand failing = null;
            for (int i = 0; i < bands.Count; i++)
                if (!bands[i].Passes && bands[i].StartHz == 1.2e9) failing = bands[i];
            SelfTestHost.Check(failing != null,
                "RF-D4: a failing band starts exactly where S11 crosses -10 dB");
            // The band runs 1.2 -> 1.3 GHz, so its worst value is -8 dB, not -5.
            // My first expectation said -5 and was wrong: a band ends where the
            // metric crosses, not where the worst point happens to be.
            SelfTestHost.Check(failing != null && Math.Abs(failing.WorstValue - (-8.0)) < 0.01,
                "RF-D4: the failing band reports the worst value INSIDE it (-8, not the -5 before the band)",
                failing == null ? "no band" : failing.WorstValue.ToString("F2"));
        }
    }
}
