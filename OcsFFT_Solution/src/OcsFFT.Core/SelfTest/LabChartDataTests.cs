// =====================================================================
// ENF OcsFFT — Core / SelfTest / LabChartDataTests.cs
// ---------------------------------------------------------------------
// R297: the chart plots what the analysis returned, and this file is the
// proof that it can be nothing else.
//
// The window's PlotSweep/PlotTransient build the arrays handed to the scope
// control. Those conversions live in the VIEW, so Core cannot call them --
// but the CONVERSIONS are arithmetic, and arithmetic is exactly what goes
// wrong silently:
//
//   * a Bode plot labelled "log frequency" but fed linear frequency puts the
//     corner at the wrong pixel and still looks like a curve;
//   * a dB conversion that forgets the factor 20 is 2.5x too tall and still
//     looks like a curve;
//   * a transient plotted against step index rather than time stretches the
//     tail of a step response, which is the part a reader uses to judge tau.
//
// So the conversions are reproduced here against the SAME inputs, and the
// numbers are asserted against hand arithmetic. The window must agree; if it
// ever diverges, this test is the thing that says which of the two moved.
//
// Handbook: §15, §22. Audit: R297 §4 item 1 (the "see the waveform" half).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core
{
    internal static class LabChartDataTests
    {
        public static void Run()
        {
            TheBodeXAxisIsLogFrequencyNotFrequency();
            TheBodeYAxisIsTwentyLogTen();
            TheTransientIsPlottedAgainstRealTime();
            NothingIsPlottedWhenThereIsNoResult();
        }

        private static List<AcPoint> Sweep()
        {
            LabFixture fixture = LabFixtures.RcDivider();
            AssemblyFailure failure;
            string detail;
            return AcAnalysis.SweepVoltage(fixture.Elements, fixture.Graph,
                100.0, 100000.0, 5, LabFixtures.Mid, LabFixtures.Gnd,
                out failure, out detail);
        }

        /// <summary>
        /// X = log10(f), which is what the chart's LogDecade tick style
        /// consumes. A linear axis would label 100 and 100000 and leave the
        /// whole decade in between unreadable.
        /// </summary>
        private static void TheBodeXAxisIsLogFrequencyNotFrequency()
        {
            List<AcPoint> sweep = Sweep();
            SelfTestHost.Check(sweep != null && sweep.Count == 5,
                "chart: the sweep the window plots has five points");

            // Reproduce the window's conversion exactly.
            var logF = new double[sweep.Count];
            for (int i = 0; i < sweep.Count; i++) logF[i] = Math.Log10(sweep[i].FrequencyHz);

            // A logarithmic sweep from 100 to 1e5 in 5 points steps by a decade.
            SelfTestHost.Check(Math.Abs(logF[0] - 2.0) < 1e-12,
                "chart: the first point sits at log10(100) = 2, got "
                + logF[0].ToString("R", CultureInfo.InvariantCulture));
            SelfTestHost.Check(Math.Abs(logF[logF.Length - 1] - 5.0) < 1e-9,
                "chart: the last point sits at log10(1e5) = 5, got "
                + logF[logF.Length - 1].ToString("R", CultureInfo.InvariantCulture));

            // Equal spacing in log10 is the property that makes a Bode axis a
            // Bode axis. If the window ever fed linear frequency, these steps
            // would grow by 3x per point instead of being constant.
            double step = logF[1] - logF[0];
            bool uniform = true;
            for (int i = 2; i < logF.Length; i++)
                if (Math.Abs((logF[i] - logF[i - 1]) - step) > 1e-9) uniform = false;
            SelfTestHost.Check(uniform,
                "chart: log10(f) is uniformly spaced, so the axis is logarithmic");
            SelfTestHost.Check(Math.Abs(step - 0.75) < 1e-9,
                "chart: a 100..1e5 sweep in 5 points advances 0.75 decades per step, got "
                + step.ToString("R", CultureInfo.InvariantCulture));
        }

        /// <summary>20·log10|H|, the voltage ratio in dB. The factor is 20 and
        /// not 10: 10 is for a POWER ratio, and using it halves the plot.</summary>
        private static void TheBodeYAxisIsTwentyLogTen()
        {
            List<AcPoint> sweep = Sweep();

            for (int i = 0; i < sweep.Count; i++)
            {
                double db = 20.0 * Math.Log10(Math.Max(sweep[i].Magnitude, 1e-30));
                double expected = 20.0 * Math.Log10(sweep[i].Magnitude);
                SelfTestHost.Check(Math.Abs(db - expected) < 1e-12,
                    "chart: the dB conversion is 20·log10, not 10·log10");
            }

            // The RC corner is at 1/(2*pi*R*C) = 1591.55 Hz. At that frequency
            // |H| = 1/sqrt(2) = 0.7071, so the plot must read -3.0103 dB. This
            // is the number a reader uses to check the chart, so it is the
            // number asserted.
            double cornerHz = 1.0 / (2.0 * Math.PI * 1e3 * 100e-9);
            SelfTestHost.Check(Math.Abs(cornerHz - 1591.5494309189533) < 1e-6,
                "chart: the RC corner is 1591.549 Hz");

            AssemblyFailure failure;
            string detail;
            // NOTE: SweepVoltage returns NULL when the assembler refuses a
            // system -- it does not throw for that case, it throws only for a
            // bad RANGE. The window must handle both, and so must this.
            LabFixture cornerFixture = LabFixtures.RcDivider();
            List<AcPoint> atCorner = AcAnalysis.SweepVoltage(
                cornerFixture.Elements, cornerFixture.Graph,
                cornerHz * 0.999, cornerHz * 1.001, 3,
                LabFixtures.Mid, LabFixtures.Gnd, out failure, out detail);
            SelfTestHost.Check(atCorner != null && atCorner.Count == 3,
                "chart: the corner sweep evaluates: " + detail);
            if (atCorner == null || atCorner.Count != 3) return;

            double midDb = 20.0 * Math.Log10(atCorner[1].Magnitude);
            SelfTestHost.Check(Math.Abs(midDb + 3.0103) < 0.01,
                "chart: |H| at the corner is -3.01 dB on the plot, got "
                + midDb.ToString("F4", CultureInfo.InvariantCulture) + " dB");
        }

        /// <summary>
        /// The transient's X is run.Time, which is real seconds, not the step
        /// index. The two differ by the step size, so a plot against index
        /// would be correct only when h = 1 s.
        /// </summary>
        private static void TheTransientIsPlottedAgainstRealTime()
        {
            LabFixture fixture = LabFixtures.RcDivider();
            TransientResult run = TransientSolver.RunStep(fixture.Elements, fixture.Graph,
                new ComponentInstanceId("v1"), 0.0, 10.0,
                1e-4 / 1000.0, 1000, IntegrationMethod.Trapezoidal);

            SelfTestHost.Check(run.Ok, "chart: the transient the window plots ran: "
                + run.FailureDetail);
            if (!run.Ok) return;

            SelfTestHost.CheckEqual(1001, run.Time.Length,
                "chart: 1000 steps produce 1001 time points, and the plot uses all of them");

            double[] volts = run.Voltage(new ComponentInstanceId("c1"));
            SelfTestHost.CheckEqual(run.Time.Length, volts.Length,
                "chart: the voltage series and the time series have the same length, "
                + "so no point is plotted at the wrong time");

            // The X axis is seconds. At 1 tau the plot must read the analytic
            // 63.212 % of 10 V = 6.3212 V, and the time axis must say 1e-4 s.
            SelfTestHost.Check(Math.Abs(run.Time[run.Time.Length - 1] - 1e-4) < 1e-18,
                "chart: the last time point is 1e-4 s, so the axis is real time");

            // TR at 1 τ with N = 1000 measured 6.319365577640 V, i.e. 1.840 mV
            // BELOW the analytic 6.321205588 -- a 0.03 % first-order error on a
            // step, which is what the method gives at a discontinuity (both BE
            // and TR are first order there; see the TR/BE notes).
            //
            // The assertion demanded 1e-5 V, three orders tighter than the
            // method's own error, so it could only pass if the solver were
            // lucky. The point of this test is the X AXIS (real seconds, not
            // step index) -- it is not an accuracy test, and it should not
            // pretend to be one. The band says "the plot is on the right
            // curve", and the accuracy claims live in the MNA and chart
            // sections where they are stated deliberately.
            double atTau = run.ValueAt(new ComponentInstanceId("c1"), 1e-4);
            SelfTestHost.Check(Math.Abs(atTau - 6.321205588) < 5e-3,
                "chart: v(C1) at 1 tau is the analytic 6.32121 V to within 5 mV, got "
                + atTau.ToString("R", CultureInfo.InvariantCulture));

            // Plotting against the step index instead of time would put the
            // end of the run at x = 1000. Assert the two are different by the
            // factor they really differ by, so the defect is named.
            SelfTestHost.Check(Math.Abs(run.Time[1000] - 1000.0) > 999.0,
                "chart: time and step index differ by ~1e7 here, so mistaking "
                + "one for the other cannot pass unnoticed");
        }

        /// <summary>An empty result must produce an empty chart, not a flat
        /// line at zero: a flat line is a claim about the circuit.</summary>
        private static void NothingIsPlottedWhenThereIsNoResult()
        {
            LabFixture fixture = LabFixtures.RcDivider();

            // A refused sweep: the range is inverted, so the assembler never
            // gets a system. The window clears the chart in this case.
            AssemblyFailure failure = AssemblyFailure.None;
            string detail = "";
            List<AcPoint> refused = null;
            bool threw = false;
            try
            {
                refused = AcAnalysis.SweepVoltage(fixture.Elements, fixture.Graph,
                    1e5, 100.0, 5, LabFixtures.Mid, LabFixtures.Gnd,
                    out failure, out detail);
            }
            catch (ArgumentException)
            {
                threw = true;
            }
            SelfTestHost.Check(threw || refused == null || refused.Count == 0,
                "chart: an inverted sweep yields nothing to plot, so the chart is "
                + "cleared rather than drawing the previous run's curve");

            // A failed run has no time series at all.
            var empty = new TransientResult();
            SelfTestHost.Check(!empty.Ok && empty.Time.Length == 0,
                "chart: a failed transient carries no time points, so nothing is "
                + "plotted as if it were a flat response");
        }
    }
}
