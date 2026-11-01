// Actual Core spectrum analyzer on synthetic samples; not board data.
using System;
using Enf.OcsFFT.App.Views;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core.Fft;

internal static partial class Program
{
    private static void ComputedSpectrumTests()
    {
        double[] samples = ChartLabAnalysis.SpectrumFixture();
        SpectrumResult result = SpectrumAnalyzer.Analyze(samples, 48000, WindowKind.Rect, 1);
        NativeTrace trace = ChartLabAnalysis.SpectrumSnapshot(result);
        Check(samples.Length == 1024 && result.NonFiniteSamples == 0 && trace.Count == 513
            && trace.XAt(0) == 0 && trace.XAt(512) == 24000, "computed FFT uses product bins and fs/N through Nyquist");
        bool identical = true;
        for (int k = 0; k < trace.Count; k++)
            if (trace.XAt(k) != result.Frequencies[k] || trace.YAt(k) != result.Db[k]) identical = false;
        Check(identical, "all finite FFT frequencies and dB values copied without resampling");
        Check(Near(trace.XAt(32), 1500) && Math.Abs(trace.YAt(32) - 20 * Math.Log10(.7)) < 1e-9
            && Math.Abs(trace.YAt(123) - 20 * Math.Log10(.25)) < 1e-9,
            "two exact-bin synthetic tones have expected frequency and amplitude");
        double original = trace.YAt(32); result.Frequencies[32] = 1501; result.Db[32] = 0; samples[0] = 99;
        Check(trace.XAt(32) == 1500 && trace.YAt(32) == original, "FFT display snapshot owns its frequency and level arrays");
        Check(Throws(delegate { ChartLabAnalysis.SpectrumSnapshot(null); })
            && Throws(delegate { ChartLabAnalysis.SpectrumSnapshot(result); }), "null and inconsistent source frequencies refused");
        result = SpectrumAnalyzer.Analyze(ChartLabAnalysis.SpectrumFixture(), 48000, WindowKind.Hann, 1);
        NativeTrace hann = ChartLabAnalysis.SpectrumSnapshot(result);
        Check(Math.Abs(hann.YAt(32) - 20 * Math.Log10(.7)) < 1e-9 && hann.YAt(31) > -15
            && hann.YAt(32) > hann.YAt(31) + 5, "Hann option computes its own side bins and peak");
        Check(ChartLabAnalysis.CalculatedSpectrumFixture(WindowKind.Rect).YAt(31) < -100
            && ChartLabAnalysis.CalculatedSpectrumFixture(WindowKind.Hann).YAt(31) > -15,
            "Rect and Hann are distinct actual analysis options");
        NativeTrace hamming = ChartLabAnalysis.CalculatedSpectrumFixture(WindowKind.Hamming);
        NativeTrace blackman = ChartLabAnalysis.CalculatedSpectrumFixture(WindowKind.Blackman);
        NativeTrace flatTop = ChartLabAnalysis.CalculatedSpectrumFixture(WindowKind.FlatTop);
        Check(Math.Abs(hamming.YAt(32) - 20 * Math.Log10(.7)) < 1e-9
            && Math.Abs(blackman.YAt(32) - 20 * Math.Log10(.7)) < 1e-9
            && Math.Abs(flatTop.YAt(32) - 20 * Math.Log10(.7)) < 1e-9
            && Math.Abs(hamming.YAt(123) - 20 * Math.Log10(.25)) < 1e-9
            && Math.Abs(blackman.YAt(123) - 20 * Math.Log10(.25)) < 1e-9
            && Math.Abs(flatTop.YAt(123) - 20 * Math.Log10(.25)) < 1e-9
            && hamming.YAt(31) > -15 && blackman.YAt(30) > -30 && flatTop.YAt(28) > -50
            && hann.YAt(30) < -100, "three additional windows keep coherent peaks and distinct lobe shapes");
        Check(Throws(delegate { ChartLabAnalysis.CalculatedSpectrumFixture(WindowKind.Kaiser); }),
            "fixture refuses unsupported window instead of silently choosing one");
        samples = ChartLabAnalysis.SpectrumFixture(); samples[27] = double.NaN;
        result = SpectrumAnalyzer.Analyze(samples, 48000, WindowKind.Rect, 1);
        trace = ChartLabAnalysis.SpectrumSnapshot(result); bool allUnknown = result.NonFiniteSamples == 1;
        for (int k = 0; k < trace.Count; k++) allUnknown &= double.IsNaN(trace.YAt(k));
        Check(allUnknown, "one invalid input marks every FFT bin unknown instead of analyzer floor or zero");
        result = SpectrumAnalyzer.Analyze(ChartLabAnalysis.SpectrumFixture(), 48000, WindowKind.Rect, 1);
        result.Db[4] = double.PositiveInfinity; trace = ChartLabAnalysis.SpectrumSnapshot(result);
        Check(double.IsNaN(trace.YAt(4)) && !double.IsNaN(trace.YAt(5)), "nonfinite individual level remains unknown without poisoning other bins");
        result.NonFiniteSamples = -1;
        Check(Throws(delegate { ChartLabAnalysis.SpectrumSnapshot(result); }), "invalid input quality count is rejected");
        // Independent direct DFT oracle on the generated two-tone samples,
        // no FFT helper, for 65 bins and five explicit periodic window laws.
        samples = ChartLabAnalysis.SpectrumFixture(); bool direct = true, directComplex = true;
        foreach (WindowKind window in new[] { WindowKind.Rect, WindowKind.Hann, WindowKind.Hamming, WindowKind.Blackman, WindowKind.FlatTop })
        {
            trace = ChartLabAnalysis.CalculatedSpectrumFixture(window);
            var transform = SpectrumAnalyzer.Analyze(samples, 48000, window, 1);
            for (int k = 0; k < 65; k++)
            {
                double re = 0, im = 0, sumWindow = 0;
                for (int i = 0; i < samples.Length; i++)
                {
                    double phase = 2 * Math.PI * i / samples.Length;
                    double w = window == WindowKind.Rect ? 1.0 : window == WindowKind.Hann ? .5 - .5 * Math.Cos(phase)
                        : window == WindowKind.Hamming ? .54 - .46 * Math.Cos(phase)
                        : window == WindowKind.Blackman ? .42 - .5 * Math.Cos(phase) + .08 * Math.Cos(2 * phase)
                        : .21557895 - .41663158 * Math.Cos(phase) + .277263158 * Math.Cos(2 * phase)
                            - .083578947 * Math.Cos(3 * phase) + .006947368 * Math.Cos(4 * phase);
                    double angle = 2 * Math.PI * k * i / samples.Length;
                    re += samples[i] * w * Math.Cos(angle); im -= samples[i] * w * Math.Sin(angle); sumWindow += w;
                }
                if (Math.Abs(transform.Re[k] - re) > 1e-7 || Math.Abs(transform.Im[k] - im) > 1e-7) directComplex = false;
                double amplitude = Math.Sqrt(re * re + im * im) * (k == 0 ? 1 : 2) / sumWindow;
                double db = amplitude > 0 ? Math.Max(-240, 20 * Math.Log10(amplitude)) : -240;
                // Floating-point summation noise on near-zero bins is not a useful numerical oracle.
                if (db > -100 && Math.Abs(db - trace.YAt(k)) > 1e-8) direct = false;
            }
        }
        Check(direct, "independent direct DFT matches non-negligible bins for five periodic windows");
        Check(directComplex, "independent complex DFT also preserves periodic-window coefficient signs");
    }

    // Independent positive-term Bessel power series, not WindowFunctions.BesselI0.
    private static double ReferenceI0(double x)
    {
        double sum = 1, term = 1, q = x * x * .25;
        for (int k = 1; k <= 100; k++)
        {
            term *= q / (k * k); sum += term;
            if (term < sum * 1e-16) break;
        }
        return sum;
    }

    private static void KaiserSpectrumTests()
    {
        NativeTrace rect = ChartLabAnalysis.CalculatedSpectrumFixture(WindowKind.Rect);
        NativeTrace beta0 = ChartLabAnalysis.CalculatedKaiserSpectrumFixture(0.0);
        bool same = beta0.Count == 513;
        for (int k = 0; k < beta0.Count; k++) same &= beta0.XAt(k) == rect.XAt(k) && beta0.YAt(k) == rect.YAt(k);
        Check(same, "Kaiser beta zero is exactly the rectangular synthetic FFT, including all bins");
        var beta86 = ChartLabAnalysis.CalculatedKaiserSpectrumFixture(8.6);
        var beta14 = ChartLabAnalysis.CalculatedKaiserSpectrumFixture(14);
        var beta30 = ChartLabAnalysis.CalculatedKaiserSpectrumFixture(30);
        Check(beta86.Count == 513 && beta14.Count == 513 && beta30.Count == 513
            && beta86.XAt(512) == 24000 && beta14.XAt(512) == 24000
            && Math.Abs(beta86.YAt(31) - beta14.YAt(31)) > .1 && Math.Abs(beta14.YAt(30) - beta0.YAt(30)) > 1,
            "valid beta values produce distinct computed Kaiser lobes and retain physical frequency bins");
        Check(Throws(delegate { ChartLabAnalysis.CalculatedKaiserSpectrumFixture(double.NaN); })
            && Throws(delegate { ChartLabAnalysis.CalculatedKaiserSpectrumFixture(double.PositiveInfinity); })
            && Throws(delegate { ChartLabAnalysis.CalculatedKaiserSpectrumFixture(double.NegativeInfinity); })
            && Throws(delegate { ChartLabAnalysis.CalculatedKaiserSpectrumFixture(-.00001); })
            && Throws(delegate { ChartLabAnalysis.CalculatedKaiserSpectrumFixture(30.00001); }),
            "invalid or out-of-range Kaiser beta is refused instead of silently clamped");
        double[] samples = ChartLabAnalysis.SpectrumFixture(); bool exactCopies = true, complex = true, dbValid = true;
        double maxComplexError = 0, maxDbError = 0; int compared = 0;
        foreach (double beta in new[] { 0.0, 8.6, 14.0 })
        {
            var options = new WindowParams { KaiserBeta = beta };
            var result = SpectrumAnalyzer.Analyze(samples, 48000, WindowKind.Kaiser, 1,
                options, InterpolationMethod.None, true, false, false);
            NativeTrace snapshot = ChartLabAnalysis.CalculatedKaiserSpectrumFixture(beta);
            for (int k = 0; k < snapshot.Count; k++)
                exactCopies &= snapshot.XAt(k) == result.Frequencies[k] && snapshot.YAt(k) == result.Db[k];
            int n = samples.Length; var weights = new double[n]; double sumW = 0, denom = ReferenceI0(beta);
            for (int i = 0; i < n; i++)
            {
                double r = 2.0 * i / (n - 1.0) - 1.0;
                weights[i] = ReferenceI0(beta * Math.Sqrt(Math.Max(0.0, 1.0 - r * r))) / denom;
                sumW += weights[i];
            }
            for (int k = 0; k <= 124; k++)
            {
                double re = 0, im = 0;
                for (int i = 0; i < n; i++)
                {
                    double phase = 2 * Math.PI * k * i / n;
                    re += samples[i] * weights[i] * Math.Cos(phase);
                    im -= samples[i] * weights[i] * Math.Sin(phase);
                }
                double error = Math.Max(Math.Abs(result.Re[k] - re), Math.Abs(result.Im[k] - im));
                maxComplexError = Math.Max(maxComplexError, error);
                if (error > .0001) complex = false;
                double amplitude = Math.Sqrt(re * re + im * im) * (k == 0 ? 1 : 2) / sumW;
                double db = amplitude > 0 ? Math.Max(-240, 20 * Math.Log10(amplitude)) : -240;
                if (db > -70)
                {
                    double difference = Math.Abs(snapshot.YAt(k) - db); compared++;
                    maxDbError = Math.Max(maxDbError, difference);
                    if (difference > .002) dbValid = false;
                }
            }
        }
        Console.WriteLine("Kaiser series/DFT oracle: " + compared + " bins above -70 dB; max |Re/Im error| "
            + maxComplexError.ToString("G6", System.Globalization.CultureInfo.InvariantCulture)
            + "; max |dB error| " + maxDbError.ToString("G6", System.Globalization.CultureInfo.InvariantCulture));
        Check(exactCopies, "Kaiser adapter copies every supplied product analyzer bin without resampling");
        Check(complex, "independent I0-series direct complex DFT matches Kaiser product transform within 1e-4");
        Check(dbValid && compared > 0, "independent Kaiser DFT agrees within 0.002 dB on bins above -70 dB");
    }
}
