// =====================================================================
// ENF OcsFFT — Core / SelfTest / RfVnaSweepAxisTests.cs
// ---------------------------------------------------------------------
// Round B. Every claim RfVnaSweepAxis makes, checked against the number
// it claims, so the axis cannot quietly become a different axis.
// =====================================================================
using System;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class RfVnaSweepAxisTests
    {
        private static void C(bool ok, string name, string detail = "")
        {
            SelfTestHost.Check(ok, name, detail);
        }

        public static void Run()
        {
            SelfTestHost.Section("VNA sweep axis: linear, logarithmic, segmented");

            // ---- endpoints are EXACT, not accumulated ------------------------
            {
                bool exact = true;
                string worst = "";
                int[] counts = { 2, 3, 7, 101, 1001 };
                for (int c = 0; c < counts.Length; c++)
                {
                    VnaSweepAxis lin = RfVnaSweepAxis.Build(10e6, 6e9, counts[c]);
                    if (lin.FrequenciesHz[0] != 10e6 || lin.FrequenciesHz[lin.Count - 1] != 6e9)
                    {
                        exact = false;
                        worst = "linear n=" + counts[c];
                    }
                    VnaSweepAxis log = RfVnaSweepAxis.Build(10e6, 6e9, counts[c], VnaSweepSpacing.Logarithmic);
                    if (log.FrequenciesHz[0] != 10e6 || log.FrequenciesHz[log.Count - 1] != 6e9)
                    {
                        exact = false;
                        worst = "log n=" + counts[c];
                    }
                }
                C(exact,
                    "axis: first point IS the start and last point IS the stop, for both spacings",
                    worst);
            }

            // ---- the reason a log sweep exists, as a number ------------------
            {
                VnaSweepAxis lin = RfVnaSweepAxis.Build(10e6, 6e9, 1001);
                VnaSweepAxis log = RfVnaSweepAxis.Build(10e6, 6e9, 1001, VnaSweepSpacing.Logarithmic);
                int linBelow = CountBelow(lin.FrequenciesHz, 100e6);
                int logBelow = CountBelow(log.FrequenciesHz, 100e6);
                C(linBelow < 25 && logBelow > 300,
                    "axis: a linear 10 MHz-6 GHz sweep puts 16 points below 100 MHz where log puts ~360",
                    "linear " + linBelow + ", log " + logBelow);
                // And the log axis really is geometric: adjacent ratios equal.
                bool geometric = true;
                double r0 = log.FrequenciesHz[1] / log.FrequenciesHz[0];
                for (int i = 2; i < log.Count; i++)
                {
                    double r = log.FrequenciesHz[i] / log.FrequenciesHz[i - 1];
                    if (Math.Abs(r / r0 - 1.0) > 1e-9) { geometric = false; break; }
                }
                C(geometric, "axis: log spacing is geometric -- every adjacent ratio is the same");
            }

            // ---- electrical-delay spacing ------------------------------------
            {
                // A "phase sweep" is equal Hz (the phase is equal BECAUSE f is),
                // which is why the enum has the case: the readout can then say
                // what is actually uniform instead of implying something else.
                VnaSweepAxis d = RfVnaSweepAxis.Build(1e9, 2e9, 11,
                    VnaSweepSpacing.ElectricalDelay, 1e-9);
                bool equalStep = true;
                double s0 = d.FrequenciesHz[1] - d.FrequenciesHz[0];
                for (int i = 2; i < d.Count; i++)
                    if (Math.Abs((d.FrequenciesHz[i] - d.FrequenciesHz[i - 1]) - s0) > 1e-3)
                    { equalStep = false; break; }
                C(equalStep, "axis: electrical-delay spacing is uniform in frequency (equal phase in f)");
                // A phase sweep without a delay is refused, not silently linear.
                try
                {
                    RfVnaSweepAxis.Build(new[]
                    {
                        new VnaSweepSegment { StartHz = 1e9, StopHz = 2e9, Points = 11,
                            Spacing = VnaSweepSpacing.ElectricalDelay, DelaySeconds = 0.0 }
                    });
                    C(false, "axis: a delay sweep with no delay is refused");
                }
                catch (ArgumentException ex)
                {
                    C(ex.Message.IndexOf("delay", StringComparison.OrdinalIgnoreCase) >= 0,
                        "axis: a delay sweep with no delay is refused, and says why", ex.Message);
                }
            }

            // ---- segmented: the dense band survives the union ----------------
            {
                VnaSweepAxis axis = RfVnaSweepAxis.Build(new[]
                {
                    new VnaSweepSegment { StartHz = 1.0e9, StopHz = 1.1e9, Points = 101, Name = "band" },
                    new VnaSweepSegment { StartHz = 10e6, StopHz = 6e9, Points = 201,
                        Spacing = VnaSweepSpacing.Logarithmic, Name = "wide" }
                });
                bool ascending = true;
                for (int i = 1; i < axis.Count; i++)
                    if (axis.FrequenciesHz[i] <= axis.FrequenciesHz[i - 1]) { ascending = false; break; }
                C(ascending, "axis: a segmented plan is sorted and strictly ascending");
                int inBand = 0;
                for (int i = 0; i < axis.Count; i++)
                    if (axis.FrequenciesHz[i] >= 1.0e9 && axis.FrequenciesHz[i] <= 1.1e9) inBand++;
                C(inBand > 90,
                    "axis: the 101-point dense band is not thinned by the 201-point wide span",
                    inBand + " points inside 1.0-1.1 GHz");
            }

            // ---- a gap is reported, and named --------------------------------
            {
                VnaSweepAxis axis = RfVnaSweepAxis.Build(new[]
                {
                    new VnaSweepSegment { StartHz = 10e6, StopHz = 100e6, Points = 11 },
                    new VnaSweepSegment { StartHz = 1e9, StopHz = 2e9, Points = 11 }
                });
                C(axis.Gaps.Count == 1,
                    "axis: a sweep that jumps from 100 MHz to 1 GHz reports exactly one gap",
                    axis.Gaps.Count + " gap(s)");
                C(axis.Summary.IndexOf("GAP", StringComparison.Ordinal) >= 0,
                    "axis: and the summary says a trace across it is interpolated", axis.Summary);
            }

            // ---- an overlap is measured twice, and says so -------------------
            {
                VnaSweepAxis axis = RfVnaSweepAxis.Build(new[]
                {
                    new VnaSweepSegment { StartHz = 10e6, StopHz = 1e9, Points = 101 },
                    new VnaSweepSegment { StartHz = 1e9, StopHz = 2e9, Points = 101 }
                });
                C(axis.Count == 201,
                    "axis: two spans that meet at 1 GHz give 201 points, not 202",
                    axis.Count + " points");
                C(axis.DuplicatesRemoved == 1,
                    "axis: the shared seam frequency is counted, not hidden",
                    axis.DuplicatesRemoved + " duplicate(s)");
                bool seamMarked = false;
                for (int i = 0; i < axis.Details.Count; i++)
                    if (axis.Details[i].AtSeam) { seamMarked = true; break; }
                C(seamMarked, "axis: the seam point carries the flag that it was measured twice");
            }

            // ---- refusals: a plan that cannot be built does not become a trace
            {
                C(Throws(delegate { RfVnaSweepAxis.Build(1e9, 1e9, 0); }),
                    "axis: zero points is refused");
                C(Throws(delegate { RfVnaSweepAxis.Build(2e9, 1e9, 11); }),
                    "axis: a descending span is refused as a typo, not reversed silently");
                C(Throws(delegate
                {
                    RfVnaSweepAxis.Build(new[]
                    {
                        new VnaSweepSegment { StartHz = 1e9, StopHz = 2e9, Points = 1 }
                    });
                }), "axis: a span with one point is refused");
                C(Throws(delegate { RfVnaSweepAxis.Build(0.0, 1e9, 11, VnaSweepSpacing.Logarithmic); }),
                    "axis: a logarithmic span starting at 0 Hz is refused");
                C(Throws(delegate { RfVnaSweepAxis.Build(new VnaSweepSegment[0]); }),
                    "axis: an empty segment list is refused");
                C(Throws(delegate { RfVnaSweepAxis.Build(-1e9, 1e9, 11); }),
                    "axis: a negative frequency is refused");
            }
        }

        private static int CountBelow(double[] f, double limit)
        {
            int n = 0;
            for (int i = 0; i < f.Length; i++) if (f[i] < limit) n++;
            return n;
        }

        private static bool Throws(Action a)
        {
            try { a(); return false; }
            catch (ArgumentException) { return true; }
        }
    }
}
