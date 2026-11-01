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
