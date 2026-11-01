// Large original-bin pages; deterministic synthetic analyzer inputs only.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Fft;

internal static partial class Program
{
    private static SpectrumResult PageTestResult(int size)
    {
        var hz = new double[size / 2 + 1]; var db = new double[hz.Length];
        double binWidth = 48000.0 / size;
        for (int k = 0; k < hz.Length; k++) { hz[k] = k * binWidth; db[k] = -0.001 * k; }
        db[17] = double.NaN;
        return new SpectrumResult { Length = size, SampleRateHz = 48000, BinWidthHz = binWidth,
            Frequencies = hz, Db = db, NonFiniteSamples = 0 };
    }

    private static void PagedSpectrumTests()
    {
        foreach (int size in new[] { 4096, 16384, 65536, 262144 })
        {
            SpectrumResult result = PageTestResult(size);
            var pages = new LabSpectrumPages(result); int expected = 0; bool exact = true, safe = true;
            for (int page = 0; page < pages.PageCount; page++)
            {
                NativeTrace trace = pages.Page(page);
                safe &= pages.StartOf(page) == expected && trace.Count == pages.CountOf(page)
                    && trace.Count >= 2 && trace.Count <= NativeTrace.MaxSamples;
                for (int i = 0; i < trace.Count; i++, expected++)
                    exact &= trace.XAt(i) == result.Frequencies[expected]
                        && (double.IsNaN(result.Db[expected]) ? double.IsNaN(trace.YAt(i)) : trace.YAt(i) == result.Db[expected]);
            }
            Check(exact && safe && expected == size / 2 + 1
                && pages.OriginalFrequencyAt(expected - 1) == 24000,
                size + " FFT pages cover every original bin once, including Nyquist, without overlap or resampling");
            result.Frequencies[0] = 99; result.Db[18] = 5;
            Check(pages.OriginalFrequencyAt(0) == 0 && pages.OriginalDbAt(18) != 5,
                size + " FFT pages own copies independent of later analyzer-array changes");
        }
        var source = PageTestResult(16384); var snapshot = new LabSpectrumPages(source);
        Check(snapshot.PageCount == 2 && snapshot.CountOf(0) == 4097 && snapshot.CountOf(1) == 4096
            && snapshot.StartOf(1) == 4097, "8193 original bins split into balanced pages, no one-point page");
        source.NonFiniteSamples = 1; snapshot = new LabSpectrumPages(source);
        bool unknown = true;
        for (int page = 0; page < snapshot.PageCount; page++)
        {
            NativeTrace t = snapshot.Page(page);
            for (int i = 0; i < t.Count; i++) unknown &= double.IsNaN(t.YAt(i));
        }
        Check(unknown && snapshot.NonFiniteInputSamples == 1 && snapshot.OriginalDbAt(18) == source.Db[18],
            "poisoned analyzer input masks all display bins while retaining raw output separately");
        source = PageTestResult(16384); source.Db[20] = double.PositiveInfinity; snapshot = new LabSpectrumPages(source);
        Check(double.IsPositiveInfinity(snapshot.OriginalDbAt(20)) && double.IsNaN(snapshot.Page(0).YAt(20)),
            "nonfinite analyzer bin is unknown in the spectrum view but raw value remains intact");
        Check(Throws(delegate { snapshot.Page(-1); }) && Throws(delegate { snapshot.Page(snapshot.PageCount); })
            && Throws(delegate { ChartLabAnalysis.PagedSpectrumFixture(8192); }), "invalid page and non-product block size are refused");
        source = PageTestResult(16384); source.Frequencies[55] += 1;
        Check(Throws(delegate { new LabSpectrumPages(source); }), "inconsistent bin metadata is rejected rather than relabeled");
        foreach (int size in new[] { 4096, 16384, 65536, 262144 })
        {
            var fixture = ChartLabAnalysis.PagedSpectrumFixture(size);
            int high = size / 4 + 11;
            Check(fixture.BlockSize == size && fixture.BinCount == size / 2 + 1
                && Math.Abs(fixture.OriginalDbAt(37) - 20 * Math.Log10(.7)) < 1e-8
                && Math.Abs(fixture.OriginalDbAt(high) - 20 * Math.Log10(.25)) < 1e-8,
                size + " synthetic product FFT retains two independently expected exact-bin amplitudes");
        }
    }
}
