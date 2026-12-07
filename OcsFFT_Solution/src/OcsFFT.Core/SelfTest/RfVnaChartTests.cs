// =====================================================================
// ENF OcsFFT — Core / SelfTest / RfVnaChartTests.cs
// ---------------------------------------------------------------------
// The chart policy: how the Smith chart is scaled, what the loss axis
// does with a magnitude above one, and — the one that matters most —
// that a calibrated curve never draws a point at a frequency the
// calibration has no terms for, and never labels an uncertified trace
// the same as a certified one.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Numerics;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfVnaChartTests
    {
        public static void Run()
        {
            SelfTestHost.Section("RF VNA charts: Smith scaling, loss axis, calibrated-series honesty");

            // ---- Smith scaling: an antenna at |Gamma| = 0.98 must be inside
            // the drawing, and the unit circle must still be on it.
            var antenna = new List<RfTrace>
            {
                new RfTrace
                {
                    Kind = RfTraceKind.CalReflection, Label = "S11 calibrated (certified)",
                    Values = new[] { new Complex(0.98, 0.0), new Complex(0.30, 0.44) }
                }
            };
            double need = RfChartGeometry.NeededMagnitude(antenna);
            SelfTestHost.Check(Math.Abs(need - 0.98) < 1e-12, "RF-C1: the scale is set by the largest |Gamma| present", need.ToString("F4"));

            SmithMap map = SmithMap.Fit(420.0, 220.0, need);
            SelfTestHost.Check(map.Fits(new Complex(0.98, 0.0)) && map.Fits(new Complex(-0.97, 0.0)),
                "RF-C1: a load at |Gamma| = 0.98 is drawn inside the chart, not clipped to look matched");
            SelfTestHost.Check(map.Fits(Complex.Zero) && map.Fits(new Complex(0, 1.02)),
                "RF-C1: the |Gamma| = 1 circle still fits after scaling out");
            // A point beyond the data must NOT silently sit inside.
            SelfTestHost.Check(!map.Fits(new Complex(0.0, 3.0)),
                "RF-C1: a point outside the fitted range is reported as outside, not drawn as if inside");

            // Centres and projection: Gamma = 0 lands mid-canvas.
            SmithPoint centre = map.Project(Complex.Zero);
            SelfTestHost.Check(Math.Abs(centre.X - 210.0) < 1e-9 && Math.Abs(centre.Y - 110.0) < 1e-9,
                "RF-C1: Gamma = 0 projects to the centre of the drawing");
            // +real goes right, +imag goes UP (screen y decreases).
            SmithPoint right = map.Project(new Complex(0.5, 0));
            SmithPoint up = map.Project(new Complex(0, 0.5));
            SelfTestHost.Check(right.X > centre.X && Math.Abs(right.Y - centre.Y) < 1e-9
                && up.Y < centre.Y && Math.Abs(up.X - centre.X) < 1e-9,
                "RF-C1: +real is right and +imag is up (a flipped chart is a wrong chart)");

            // Degenerate input must not produce a divide-by-zero scale.
            SmithMap empty = SmithMap.Fit(0.0, 0.0, double.NaN);
            SelfTestHost.Check(empty.Scale > 0 && !double.IsNaN(empty.Scale) && !double.IsInfinity(empty.Scale),
                "RF-C1: an empty or NaN dataset still yields a finite scale", empty.Scale.ToString("F3"));

            // ---- loss axis
            SelfTestHost.Check(Math.Abs(RfChartGeometry.LossDb(new Complex(0.1, 0)) - 20.0) < 1e-12,
                "RF-C2: |S11| = 0.1 is 20 dB of return loss");
            SelfTestHost.Check(Math.Abs(RfChartGeometry.LossDb(new Complex(0.5, 0)) - 6.0206) < 1e-3,
                "RF-C2: |S21| = 0.5 is 6.02 dB of insertion loss");
            double activeDb = RfChartGeometry.LossDb(new Complex(2.0, 0));
            SelfTestHost.Check(activeDb < 0 && Math.Abs(activeDb + 6.0206) < 1e-3,
                "RF-C2: a gain above unity draws as NEGATIVE loss (a real result), not clamped to 0",
                activeDb.ToString("F3"));

            // ---- calibrated series: no interpolation across a gap
            var pts = new[]
            {
                new VnaMeasuredPoint { FreqHz = 1000, Value = new Complex(0.3, 0.1) },
                new VnaMeasuredPoint { FreqHz = 2000, Value = new Complex(0.4, 0.1) },
                new VnaMeasuredPoint { FreqHz = 3000, Value = new Complex(0.5, 0.1) }
            };
            // A calibration solved at 1000 and 3000 only — 2000 has no terms.
            var cal = new RfVnaCalibrationSession();
            AddSolvedPoint(cal, 1000.0);
            AddSolvedPoint(cal, 3000.0);
            int gaps;
            List<RfTrace> traces = RfChartGeometry.BuildReflectionTraces(pts, cal, true, true, out gaps);
            RfTrace calTrace = traces.Find(t => t.Kind == RfTraceKind.CalReflection);
            RfTrace rawTrace = traces.Find(t => t.Kind == RfTraceKind.RawReflection);
            SelfTestHost.Check(rawTrace != null && rawTrace.Values.Length == 3,
                "RF-C2: the raw series keeps all three measured points");
            SelfTestHost.Check(calTrace != null && calTrace.Values.Length == 2 && gaps == 1,
                "RF-C2: the calibrated series drops the frequency with no terms instead of interpolating",
                calTrace == null ? "no cal trace" : calTrace.Values.Length + " pts, " + gaps + " gaps");

            // ---- certification wording
            SelfTestHost.Check(calTrace != null && calTrace.Label.IndexOf("no check", StringComparison.Ordinal) >= 0,
                "RF-C3: a calibration solved without a check standard is labelled uncertified", calTrace.Label);
            SelfTestHost.Check(calTrace != null
                && RfChartGeometry.ShortLabel(calTrace).IndexOf("uncertified", StringComparison.Ordinal) >= 0,
                "RF-C3: the legend says 'uncertified' in words, not only in colour",
                calTrace == null ? "" : RfChartGeometry.ShortLabel(calTrace));

            // A check standard that missed must flip the label to FAILED.
            var cal2 = new RfVnaCalibrationSession();
            AddSolvedPoint(cal2, 1000.0, -900.0);   // grossly wrong check -> unacceptable
            List<RfTrace> t2 = RfChartGeometry.BuildReflectionTraces(
                new[] { new VnaMeasuredPoint { FreqHz = 1000, Value = new Complex(0.3, 0) } }, cal2, false, true, out gaps);
            RfTrace c2 = t2.Find(t => t.Kind == RfTraceKind.CalReflection);
            SelfTestHost.Check(c2 != null && c2.Label.IndexOf("FAILED", StringComparison.Ordinal) >= 0,
                "RF-C3: a failed check standard is labelled FAILED, not merely 'calibrated'", c2 == null ? "none" : c2.Label);

            // ---- transmission labels
            var txPoints = new[] { new VnaMeasuredPoint { FreqHz = 1000, Value = new Complex(0.5, 0) } };
            var txCal = new RfVnaTransmissionCalibration();
            AddThru(txCal, 1000.0);
            List<RfTrace> tx = RfChartGeometry.BuildTransmissionTraces(txPoints, txCal, true, true, out gaps);
            RfTrace tc = tx.Find(t => t.Kind == RfTraceKind.CalTransmission);
            SelfTestHost.Check(tc != null && tc.Label.IndexOf("NOT certified", StringComparison.Ordinal) >= 0,
                "RF-C3: an S21 correction with no pad check is labelled NOT certified", tc == null ? "none" : tc.Label);

            // A check standard that MISSES must flip the transmission label to
            // PAD CHECK FAILED — the CheckCount alone says a pad exists, not
            // that the correction predicts it (the RF-03 mislabel).
            var txFailed = new RfVnaTransmissionCalibration();
            txFailed.AddIsolation(1000.0, new Complex(1e-5, 0));
            txFailed.AddThru(1000.0, new Complex(0.9, 0), Complex.One);
            txFailed.AddCheck(1000.0,
                Complex.FromPolarCoordinates(0.3162, 0.0),
                Complex.FromPolarCoordinates(0.4, 0.0));
            txFailed.Solve();
            List<RfTrace> txf = RfChartGeometry.BuildTransmissionTraces(txPoints, txFailed, true, true, out gaps);
            RfTrace tcf = txf.Find(t => t.Kind == RfTraceKind.CalTransmission);
            SelfTestHost.Check(tcf != null && tcf.Label.IndexOf("FAILED", StringComparison.Ordinal) >= 0,
                "RF-C3: an S21 correction whose pad check fails is labelled FAILED, never 'pad-checked'", tcf == null ? "none" : tcf.Label);

            // ---- a cancelled point is never drawn
            var withAbsent = new[]
            {
                new VnaMeasuredPoint { FreqHz = 1000, Value = new Complex(0.3, 0) },
                new VnaMeasuredPoint { FreqHz = 2000, Value = Complex.Zero, Absent = true, AbsentReason = "no fit" }
            };
            List<RfTrace> t3 = RfChartGeometry.BuildReflectionTraces(withAbsent, null, true, false, out gaps);
            SelfTestHost.Check(t3.Count == 1 && t3[0].Values.Length == 1,
                "RF-C3: an absent (refused) point is not drawn as if it were a measurement");
        }

        private static void AddSolvedPoint(RfVnaCalibrationSession cal, double f)
        {
            AddSolvedPoint(cal, f, double.NaN);
        }

        /// <summary>Solve one OSL point; an optional check residual decides certification.</summary>
        private static void AddSolvedPoint(RfVnaCalibrationSession cal, double f, double checkMiss)
        {
            var b = new VnaOnePortErrorTerms
            {
                Directivity = new Complex(0.02, 0.0),
                SourceMatch = new Complex(0.05, 0.0),
                Tracking = new Complex(0.95, 0.0)
            };
            Complex gO = Complex.One, gS = new Complex(-1, 0), gL = Complex.Zero;
            cal.AddStandard(VnaCalStandard.Open, f, gO, VnaErrorModel.ForwardOnePort(b, gO), true);
            cal.AddStandard(VnaCalStandard.Short, f, gS, VnaErrorModel.ForwardOnePort(b, gS), true);
            cal.AddStandard(VnaCalStandard.Load, f, gL, VnaErrorModel.ForwardOnePort(b, gL), true);
            if (!double.IsNaN(checkMiss))
            {
                // A check standard that is off by checkMiss in the raw domain.
                Complex gC = new Complex(0.3333, 0.0);
                Complex meas = VnaErrorModel.ForwardOnePort(b, gC);
                meas = meas + checkMiss * (1.0 - meas * 0.05);
                cal.AddCheckStandard(f, gC, meas);
            }
            cal.Solve();
        }

        private static void AddThru(RfVnaTransmissionCalibration cal, double f)
        {
            cal.AddIsolation(f, new Complex(1e-5, 0));
            cal.AddThru(f, new Complex(0.9, 0), Complex.One);
            cal.Solve();
        }
    }
}
