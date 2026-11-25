// Synthetic response contracts and independent FIR oracle; no device data.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Signals;

internal static partial class Program
{
    private static void FilterResponseTests()
    {
        var hz = new[] { 0.0, 1.0, 2.0, 3.0, 4.0 };
        var db = new[] { double.NegativeInfinity, double.NaN, 2.0, double.PositiveInfinity, -3.0 };
        var response = new NativeFilterResponse(hz, db);
        Check(response.Count == 5 && response.NegativeInfinityCount == 1 && response.PositiveInfinityCount == 1
            && response.UnknownCount == 1 && response.KindAt(0) == NativeResponseValueKind.NegativeInfinity
            && response.KindAt(1) == NativeResponseValueKind.Unknown && response.KindAt(2) == NativeResponseValueKind.Finite
            && response.KindAt(3) == NativeResponseValueKind.PositiveInfinity,
            "filter response distinguishes both infinity signs, finite and NaN without guessing");
        hz[0] = 99; db[0] = 0; db[1] = 0;
        Check(response.Trace.XAt(0) == 0 && double.IsNegativeInfinity(response.Trace.YAt(0))
            && double.IsNaN(response.Trace.YAt(1)), "filter response owns raw Hz and dB copies");
        Check(NativeProjection.Build(response.Trace, View(0, 4, -10, 10)).Count == 0,
            "infinite and unknown response values break lines without bridging or finite floors");
        Check(Throws(delegate { new NativeFilterResponse(new[] { -1.0, 1.0 }, new[] { 0.0, 1.0 }); })
            && Throws(delegate { new NativeFilterResponse(new[] { 0.0, 0.0 }, new[] { 0.0, 1.0 }); })
            && Throws(delegate { new NativeFilterResponse(new[] { 0.0, 1.0 }, new[] { 1.0e10, 1.0 }); })
            && Throws(delegate { new NativeFilterResponse(null, db); }),
            "response rejects negative, unsorted, unsafe and missing inputs");
        double low, high;
        Check(response.FiniteCount == 2 && response.TryGetPaddedFiniteDbRange(out low, out high)
            && low == -4 && high == 3, "auto response range uses finite extrema and a one dB margin only");
        var noFinite = new NativeFilterResponse(new[] { 0.0, 1.0, 2.0 },
            new[] { double.NaN, double.NegativeInfinity, double.PositiveInfinity });
        Check(noFinite.FiniteCount == 0 && !noFinite.TryGetPaddedFiniteDbRange(out low, out high)
            && double.IsNaN(low) && double.IsNaN(high), "all-special response cannot invent finite extrema");
        var constant = new NativeFilterResponse(new[] { 0.0, 1.0 }, new[] { 12.0, 12.0 });
        Check(constant.TryGetPaddedFiniteDbRange(out low, out high) && low == 11 && high == 13,
            "flat response gains a finite one dB margin on both sides");
        var extreme = new NativeFilterResponse(new[] { 0.0, 1.0 },
            new[] { -NativeTrace.CoordinateLimit, NativeTrace.CoordinateLimit });
        Check(extreme.TryGetPaddedFiniteDbRange(out low, out high) && low == -NativeTrace.CoordinateLimit
            && high == NativeTrace.CoordinateLimit && NativeViewport.TryCreate(0, 1, low, high, out _),
            "range padding is bounded even at the extreme valid input coordinates");
        var random = new Random(412); bool ranges = true;
        for (int trial = 0; trial < 5000; trial++)
        {
            double a = (random.NextDouble() - .5) * 1.9e9, b = (random.NextDouble() - .5) * 1.9e9;
            var sample = new NativeFilterResponse(new[] { 0.0, 1.0, 2.0, 3.0 },
                new[] { a, double.NaN, b, double.NegativeInfinity });
            double expectedMargin = Math.Max(1.0, Math.Abs(a - b) * .05);
            ranges &= sample.TryGetPaddedFiniteDbRange(out low, out high)
                && low == Math.Max(-NativeTrace.CoordinateLimit, Math.Min(a, b) - expectedMargin)
                && high == Math.Min(NativeTrace.CoordinateLimit, Math.Max(a, b) + expectedMargin)
                && low <= Math.Min(a, b) && high >= Math.Max(a, b);
        }
        Check(ranges, "5000 auto ranges match an independent finite-extrema and bounded-margin oracle");
        int index;
        Check(response.TryNearestSample(0, out index) && index == 0
            && response.TryNearestSample(4, out index) && index == 4
            && response.TryNearestSample(2, out index) && index == 2,
            "response lookup returns original exact endpoints and frequencies");
        Check(response.TryNearestSample(1.5, out index) && index == 1 && response.KindAt(index) == NativeResponseValueKind.Unknown
            && response.TryNearestSample(3.5, out index) && index == 3 && response.KindAt(index) == NativeResponseValueKind.PositiveInfinity
            && response.TryNearestSample(.1, out index) && index == 0 && response.KindAt(index) == NativeResponseValueKind.NegativeInfinity,
            "response lookup chooses lower index on ties without skipping unknown or signed infinity");
        Check(!response.TryNearestSample(-.01, out index) && index == -1
            && !response.TryNearestSample(4.01, out index) && index == -1
            && !response.TryNearestSample(double.NaN, out index) && index == -1
            && !response.TryNearestSample(double.PositiveInfinity, out index) && index == -1,
            "response lookup refuses outside-domain and nonfinite queries instead of clamping");
        var x = new double[257]; var y = new double[257]; var lookupRng = new Random(419);
        x[0] = 0; for (int i = 1; i < x.Length; i++) x[i] = x[i-1] + .01 + lookupRng.NextDouble() * 17;
        for (int i = 0; i < y.Length; i++) y[i] = i % 3 == 0 ? double.NaN : (i % 3 == 1 ? double.NegativeInfinity : i);
        var nonuniform = new NativeFilterResponse(x, y); bool lookups = true;
        for (int trial = 0; trial < 10000; trial++)
        {
            double query = lookupRng.NextDouble() * x[x.Length-1]; int expected = 0;
            for (int i = 1; i < x.Length; i++)
                if (Math.Abs(x[i] - query) < Math.Abs(x[expected] - query)) expected = i;
            lookups &= nonuniform.TryNearestSample(query, out index) && index == expected
                && nonuniform.KindAt(index) == (expected % 3 == 0 ? NativeResponseValueKind.Unknown
                    : (expected % 3 == 1 ? NativeResponseValueKind.NegativeInfinity : NativeResponseValueKind.Finite));
        }
        Check(lookups, "10000 nonuniform response queries match a linear-scan oracle including unknown samples");
        var fixture = ChartLabAnalysis.FilterResponseFixture();
        bool identical = fixture.Count == 257 && fixture.Trace.XAt(0) == 0 && fixture.Trace.XAt(256) == 24000
            && double.IsNegativeInfinity(fixture.Trace.YAt(0)) && fixture.NegativeInfinityCount == 1
            && fixture.UnknownCount == 0 && fixture.PositiveInfinityCount == 0;
        bool analytic = true;
        for (int i = 1; i < fixture.Count; i++)
        {
            double f = 24000.0 * i / 256.0;
            identical &= fixture.Trace.XAt(i) == f
                && fixture.Trace.YAt(i) == FirDesign.MagnitudeDb(new[] { 1.0, -1.0 }, 48000, f);
            double independent = 20 * Math.Log10(2 * Math.Sin(Math.PI * f / 48000));
            analytic &= Math.Abs(fixture.Trace.YAt(i) - independent) < 1e-10;
        }
        Check(identical, "257-point synthetic FIR response retains each Core evaluator output and DC infinity");
        Check(analytic, "all 256 finite response points match independent two-tap analytic magnitude");
    }
}
