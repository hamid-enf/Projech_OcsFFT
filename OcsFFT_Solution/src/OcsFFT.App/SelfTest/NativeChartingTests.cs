// =====================================================================
// ENF OcsFFT — App / SelfTest / NativeChartingTests.cs
// ---------------------------------------------------------------------------
// R595 (inventory C38): the FIRST automated battery for the in-house
// engine OcsFFT.Charting.Native — the engine that is scheduled to
// replace SciChart. Until this file existed it had ZERO coverage in a
// 6423-check suite, which is an indefensible place to start a migration
// from.
//
// WHY IT LIVES IN THE APP. Core (net472;net10.0) cannot reference
// Charting.Native (net472;net10.0-windows) — that ProjectReference is
// illegal and would break the EnableNet10 build. The App already
// references both, so the App composes, exactly as it already does for
// Licensing and Transport.
//
// R594 recorded C38 as "SelfTest needs a public registration hook".
// THAT WAS WRONG, and R595 refutes it: Core has had a public
// SelfTest.RegisterExternal(name, section, run) since R213 — lock
// guarded, idempotent by name, honouring the section filter, and used
// four times already by App.xaml.cs. Nothing was missing but a
// registrant. The refutation is recorded in the inventory.
//
// EVERY golden below was printed by tools/mirrors/mirror_r595_native_battery.py
// BEFORE this file existed, per the mirror-first law. The mirror caught
// a garbage clause in its own L8 before a line of C# was written.
//
// THE SHARED GENERATOR. The mirror and this battery run the same 64-bit
// LCG, so they walk byte-identical pseudo-random grids and this file can
// assert the mirror's exact TOTALS rather than the weaker "it agrees
// with itself". If you touch the LCG, touch both.
// =====================================================================

using System;
using Enf.OcsFFT.Charting.Native;
using CoreSelfTest = Enf.OcsFFT.Core.SelfTest;

namespace Enf.OcsFFT.App
{
    internal static class NativeChartingTests
    {
        /// <summary>The workbench section this battery registers under.</summary>
        public const string Section = "Platform & system";

        /// <summary>The name it registers under (idempotent by name).</summary>
        public const string CaseName = "Charting.Native engine (R595/C38)";

        // ----------------------------------------------------------------
        // The generator shared with the Python mirror. Any change here is
        // a change to every golden in this file.
        // ----------------------------------------------------------------
        private sealed class Lcg
        {
            private ulong _s;

            public Lcg(ulong seed) { _s = seed; }

            public ulong NextU64()
            {
                unchecked { _s = _s * 6364136223846793005UL + 1442695040888963407UL; }
                return _s;
            }

            public double NextDouble()
            {
                return (NextU64() >> 11) * (1.0 / 9007199254740992.0);
            }

            public int NextInt(int lo, int hi)      // [lo, hi)
            {
                return lo + (int)(NextDouble() * (hi - lo));
            }
        }

        public static void Run()
        {
            CoreSelfTest.Section("Charting.Native engine — projection spine (R595/C38)");

            Constants();
            ViewportValidity();
            ConstructorRefusals();
            ClosedFormGrid();
            BoundsAgainstBruteForce();
            EnvelopeEquivalence();
            BinLawThroughTheEnvelope();
            BuildRefusals();
            DecimationTie();
        }

        // ---- L1 -------------------------------------------------------
        private static void Constants()
        {
            CoreSelfTest.Check(NativeTrace.CoordinateLimit == 1000000000.0,
                "NativeTrace.CoordinateLimit is the lab limit 1e9");
            CoreSelfTest.Check(NativeTrace.MinimumSpan == 0.000000001,
                "NativeTrace.MinimumSpan is 1e-9");
            CoreSelfTest.Check(NativeUniformAnalog.MaxSamples == 262144,
                "the uniform record's ceiling is 262144 samples");
            CoreSelfTest.Check(NativeDenseAnalog.MaxSamples == 262144,
                "the dense record carries the SAME ceiling (the two must not drift apart)");
            CoreSelfTest.Check(NativeEnvelopeProjection.MaxBins == 2048,
                "the envelope's bin ceiling is 2048");
            CoreSelfTest.Check(NativeTrace.IsFinite(0.0)
                && NativeTrace.IsFinite(-1.5e8)
                && !NativeTrace.IsFinite(double.NaN)
                && !NativeTrace.IsFinite(double.PositiveInfinity)
                && !NativeTrace.IsFinite(double.NegativeInfinity),
                "IsFinite rejects NaN and both infinities, accepts ordinary values");
        }

        // ---- L2 -------------------------------------------------------
        private static void ViewportValidity()
        {
            CoreSelfTest.Check(Valid(0.0, 1.0, -1.0, 1.0),
                "an ordinary viewport is valid");
            CoreSelfTest.Check(!Valid(0.0, 0.0, -1.0, 1.0),
                "a zero X span is refused");
            CoreSelfTest.Check(!Valid(0.0, 1e-10, -1.0, 1.0),
                "an X span under MinimumSpan is refused");
            CoreSelfTest.Check(Valid(0.0, 1e-9, -1.0, 1.0),
                "an X span of exactly MinimumSpan is accepted (the boundary is inclusive)");
            CoreSelfTest.Check(!Valid(0.0, 1.0, 0.0, 0.0),
                "a zero Y span is refused");
            CoreSelfTest.Check(!Valid(double.NaN, 1.0, -1.0, 1.0)
                && !Valid(0.0, double.PositiveInfinity, -1.0, 1.0),
                "NaN and infinite corners are refused");
            CoreSelfTest.Check(!Valid(-2e9, 1.0, -1.0, 1.0),
                "a corner beyond the lab limit is refused");
            CoreSelfTest.Check(!Valid(1.0, 0.0, -1.0, 1.0),
                "an inverted viewport is refused");
        }

        private static bool Valid(double xMin, double xMax, double yMin, double yMax)
        {
            NativeViewport v;
            return NativeViewport.TryCreate(xMin, xMax, yMin, yMax, out v);
        }

        // ---- L3 -------------------------------------------------------
        private static void ConstructorRefusals()
        {
            double[] good = new double[] { 0.0, 1.0, 2.0, 3.0 };

            CoreSelfTest.CheckThrows<ArgumentNullException>(
                delegate { new NativeUniformAnalog(0.0, 1.0, null, null); },
                "a null Y array is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, 1.0, new double[] { 1.0 }, null); },
                "a single sample is not a record");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, 0.0, good, null); },
                "Dx = 0 is refused — a grid that does not advance is not a grid");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, -1.0, good, null); },
                "a negative Dx is refused (X must stay strictly increasing)");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, double.NaN, good, null); },
                "a NaN Dx is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(double.PositiveInfinity, 1.0, good, null); },
                "an infinite X0 is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, 1.0, good, new bool[] { false, true }); },
                "a break array of the wrong length is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, 1.0, new double[] { 0.0, 2e9, 1.0, 1.0 }, null); },
                "a finite Y beyond the lab limit is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(0.0, 1e-12, good, null); },
                "a total X span under MinimumSpan is refused");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { new NativeUniformAnalog(9e8, 1e8, good, null); },
                "a grid whose LAST X leaves the lab limit is refused");

            NativeUniformAnalog nan = new NativeUniformAnalog(
                0.0, 0.5, new double[] { 0.0, double.NaN, 2.0, 3.0 }, null);
            CoreSelfTest.Check(nan.Count == 4,
                "a NaN Y is carried, not refused — absence of signal is data");
        }

        // ---- L4 -------------------------------------------------------
        private static void ClosedFormGrid()
        {
            double dx = 1.0 / 925.0;
            double[] y = new double[4096];
            for (int i = 0; i < y.Length; i++) y[i] = i * 0.25;
            NativeUniformAnalog rec = new NativeUniformAnalog(0.125, dx, y, null);

            bool exact = true;
            for (int i = 0; i < rec.Count; i++)
            {
                if (rec.XAt(i) != 0.125 + i * dx) { exact = false; break; }
            }
            CoreSelfTest.Check(exact,
                "XAt(i) is the closed form X0 + i*Dx for every index, with no accumulation");

            // The closed form is not a convenience. A running sum drifts,
            // and over a full-depth record the drift is real.
            int steps = NativeUniformAnalog.MaxSamples - 1;
            double running = 0.0;
            for (int i = 0; i < steps; i++) running += dx;
            double closed = steps * dx;
            double drift = Math.Abs(running - closed);
            CoreSelfTest.Check(drift > 0.0 && drift < NativeTrace.MinimumSpan,
                "a running sum DRIFTS from the closed form over a full-depth record "
                + "(mirror: 3.95e-10 s at 262143 steps of 1/925 s)",
                drift.ToString("R"));
        }

        // ---- L5 -------------------------------------------------------
        private static void BoundsAgainstBruteForce()
        {
            Lcg rng = new Lcg(0x5952474E41544956UL);
            int mismatch = 0, probes = 0;
            long lowerTotal = 0, upperTotal = 0;

            for (int s = 0; s < 120; s++)
            {
                int count = rng.NextInt(2, 40);
                double x0 = (rng.NextDouble() - 0.5) * 20.0;
                double step = 0.001 + rng.NextDouble() * 2.0;
                double[] y = new double[count];
                for (int i = 0; i < count; i++) y[i] = rng.NextDouble();
                NativeUniformAnalog rec = new NativeUniformAnalog(x0, step, y, null);

                for (int p = 0; p < 20; p++)
                {
                    int mode = rng.NextInt(0, 3);
                    double x;
                    if (mode == 0) x = rec.XAt(rng.NextInt(0, count));
                    else if (mode == 1) x = x0 + rng.NextDouble() * step * count;
                    else x = x0 + (rng.NextDouble() * 4.0 - 2.0) * step * count;

                    int lo = NativeUniformProjection.LowerBound(rec, x);
                    int up = NativeUniformProjection.UpperBound(rec, x);
                    if (lo != BruteLower(rec, x) || up != BruteUpper(rec, x)) mismatch++;
                    lowerTotal += lo;
                    upperTotal += up;
                    probes++;
                }
            }

            CoreSelfTest.Check(mismatch == 0,
                "the closed-form bounds equal a brute-force scan on every probe "
                + "(samples, interior points and far-outside points)",
                "mismatches: " + mismatch);
            CoreSelfTest.Check(probes == 2400 && lowerTotal == 23135L && upperTotal == 23907L,
                "the bound totals match the Python mirror exactly "
                + "(2400 probes, lower 23135, upper 23907)",
                probes + "/" + lowerTotal + "/" + upperTotal);
        }

        private static int BruteLower(NativeUniformAnalog rec, double x)
        {
            for (int i = 0; i < rec.Count; i++) if (rec.XAt(i) >= x) return i;
            return rec.Count;
        }

        private static int BruteUpper(NativeUniformAnalog rec, double x)
        {
            for (int i = 0; i < rec.Count; i++) if (rec.XAt(i) > x) return i;
            return rec.Count;
        }

        // ---- L6 -------------------------------------------------------
        private static void EnvelopeEquivalence()
        {
            Lcg rng = new Lcg(0x454E56454C4F5045UL);
            int diffs = 0, scenarios = 0;
            long visible = 0, ranges = 0, gaps = 0, masked = 0;

            for (int s = 0; s < 40; s++)
            {
                int count = rng.NextInt(8, 60);
                double x0 = (rng.NextDouble() - 0.5) * 4.0;
                double step = 0.01 + rng.NextDouble() * 0.5;

                double[] y = new double[count];
                bool[] brk = new bool[count];
                for (int i = 0; i < count; i++)
                {
                    double r = rng.NextDouble();
                    if (r < 0.08) y[i] = double.NaN;
                    else if (r < 0.12) y[i] = double.PositiveInfinity;
                    else y[i] = (rng.NextDouble() - 0.5) * 10.0;
                    brk[i] = rng.NextDouble() < 0.07;
                }

                double[] xs = new double[count];
                for (int i = 0; i < count; i++) xs[i] = x0 + i * step;

                double loV = x0 + (rng.NextDouble() - 0.2) * step * count;
                double hiV = loV + (0.1 + rng.NextDouble()) * step * count;
                NativeViewport view;
                if (!NativeViewport.TryCreate(loV, hiV, -10.0, 10.0, out view)) continue;
                int binCount = rng.NextInt(1, 65);

                NativeEnvelope uniform = NativeUniformProjection.Build(
                    new NativeUniformAnalog(x0, step, y, brk), view, binCount);
                NativeEnvelope dense = NativeEnvelopeProjection.Build(
                    new NativeDenseAnalog(xs, y, brk), view, binCount);

                scenarios++;
                if (!SameEnvelope(uniform, dense)) diffs++;
                visible += uniform.VisibleSampleCount;
                ranges += uniform.RangeCount;
                gaps += uniform.GapCount;
                masked += uniform.MaskedFiniteSamples;
            }

            CoreSelfTest.Check(diffs == 0 && scenarios == 40,
                "THE BINDING RULE: the uniform record draws the SAME envelope as the "
                + "dense record, bin for bin — not a different picture, only a cheaper one",
                "scenarios " + scenarios + ", differences " + diffs);
            CoreSelfTest.Check(visible == 523L && ranges == 258L && gaps == 281L && masked == 167L,
                "the envelope totals match the Python mirror exactly "
                + "(visible 523, ranges 258, gaps 281, masked 167)",
                visible + "/" + ranges + "/" + gaps + "/" + masked);
        }

        private static bool SameEnvelope(NativeEnvelope a, NativeEnvelope b)
        {
            if (a.BinCount != b.BinCount) return false;
            if (a.VisibleSampleCount != b.VisibleSampleCount) return false;
            if (a.RangeCount != b.RangeCount) return false;
            if (a.GapCount != b.GapCount) return false;
            if (a.MaskedFiniteSamples != b.MaskedFiniteSamples) return false;
            for (int i = 0; i < a.BinCount; i++)
            {
                NativeEnvelopeBin x = a.BinAt(i);
                NativeEnvelopeBin y = b.BinAt(i);
                if (x.IsGap != y.IsGap) return false;
                if (x.HasRange != y.HasRange) return false;
                if (x.FiniteSampleCount != y.FiniteSampleCount) return false;
                if (!x.Min.Equals(y.Min)) return false;
                if (!x.Max.Equals(y.Max)) return false;
            }
            return true;
        }

        // ---- L7 -------------------------------------------------------
        // BinOf is private, so the bin law is pinned THROUGH the envelope —
        // which is the honest test anyway: the law only matters through
        // what it draws.
        private static void BinLawThroughTheEnvelope()
        {
            double[] y = new double[9];
            for (int i = 0; i < 9; i++) y[i] = i;
            NativeUniformAnalog rec = new NativeUniformAnalog(0.0, 1.25, y, null);
            NativeViewport view;
            NativeViewport.TryCreate(0.0, 10.0, -1.0, 100.0, out view);
            NativeEnvelope env = NativeUniformProjection.Build(rec, view, 8);

            bool shape = env.BinCount == 8 && env.VisibleSampleCount == 9
                && env.RangeCount == 8 && env.GapCount == 0;
            for (int i = 0; i < 7; i++)
            {
                if (env.BinAt(i).FiniteSampleCount != 1) shape = false;
            }
            NativeEnvelopeBin last = env.BinAt(7);
            CoreSelfTest.Check(shape
                && last.FiniteSampleCount == 2
                && last.Min == 7.0 && last.Max == 8.0,
                "the right edge CLAMPS into the last bin: nine samples over eight bins "
                + "leave counts 1,1,1,1,1,1,1,2 and the last bin spans 7..8",
                last.FiniteSampleCount + " / " + last.Min + ".." + last.Max);
        }

        // ---- L9 -------------------------------------------------------
        private static void BuildRefusals()
        {
            double[] y = new double[] { 0.0, 1.0, 2.0, 3.0 };
            NativeUniformAnalog rec = new NativeUniformAnalog(0.0, 1.0, y, null);
            NativeViewport view;
            NativeViewport.TryCreate(0.0, 3.0, -1.0, 1.0, out view);

            CoreSelfTest.CheckThrows<ArgumentNullException>(
                delegate { NativeUniformProjection.Build(null, view, 4); },
                "Build refuses a null record");
            CoreSelfTest.CheckThrows<ArgumentException>(
                delegate { NativeUniformProjection.Build(rec, default(NativeViewport), 4); },
                "Build refuses an invalid viewport");
            CoreSelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { NativeUniformProjection.Build(rec, view, 0); },
                "Build refuses a bin count below 1");
            CoreSelfTest.CheckThrows<ArgumentOutOfRangeException>(
                delegate { NativeUniformProjection.Build(rec, view, NativeEnvelopeProjection.MaxBins + 1); },
                "Build refuses a bin count above MaxBins");
            CoreSelfTest.Check(
                NativeUniformProjection.Build(rec, view, 1).VisibleSampleCount == 4
                && NativeUniformProjection.Build(
                    rec, view, NativeEnvelopeProjection.MaxBins).VisibleSampleCount == 4,
                "both bin-count extremes are accepted and see the whole record");
        }

        // ---- L8 -------------------------------------------------------
        private static void DecimationTie()
        {
            const double board = 3700.0;

            // R591/R593: the low-rate dial decimates the 3700 Hz board grid,
            // and the decimated sample sits at the GROUP CENTRE. X0 carries
            // that offset structurally, so no caller has to remember it.
            double x0AtOneKilo = ((4 - 1) / 2.0) / board;
            CoreSelfTest.Check(Math.Abs(x0AtOneKilo - 0.0004054054054054054) < 1e-18,
                "X0 at the 1 kS/s dial IS the group-centre offset 0.405405 ms (D = 4)");
            CoreSelfTest.Check(((1 - 1) / 2.0) / board == 0.0,
                "at D = 1 the offset is EXACTLY zero — no decimation, no shift");
            CoreSelfTest.Check((4 / board) == (1.0 / 925.0)
                && (37 / board) == (1.0 / 100.0)
                && (74 / board) == (1.0 / 50.0),
                "Dx computed as D/3700 is BIT-EQUAL to 1/effectiveRate for every dial — "
                + "the two ways a caller might derive the period cannot disagree");

            NativeUniformAnalog rec = new NativeUniformAnalog(
                x0AtOneKilo, 4 / board, new double[] { 0.0, 1.0, 2.0, 3.0 }, null);
            CoreSelfTest.Check(rec.XAt(0) == x0AtOneKilo
                && rec.XAt(3) == x0AtOneKilo + 3 * (4 / board),
                "a decimated record's grid starts at the group centre and advances by D/3700");
        }
    }
}
