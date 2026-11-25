using System;
using System.Globalization;
using Enf.OcsFFT.Core.Signals;
internal static class MeasurementEnobProbe
{
    private static int pass, fail;
    private static void Check(bool ok, string name, string detail = "")
    { Console.WriteLine("[" + (ok ? "PASS" : "FAIL") + "] " + name + " " + detail); if(ok) pass++; else fail++; }
    public static int Main()
    {
        const int n = 4096; const double fs = 4096;
        var data = new double[n];
        // Exactly coherent, orthogonal tone + second harmonic: 0.1/0.001 = 40 dB.
        for (int i=0; i<n; i++) data[i] = 0.1*Math.Sin(2*Math.PI*256*i/fs) + 0.001*Math.Sin(2*Math.PI*512*i/fs);
        var spectral = IeeePulseMetrics.AnalyzeSpectralQuality(data, fs);
        var fitted = IeeePulseMetrics.AnalyzeSineFit(data, fs, 0, n-1, 256);
        double expected = (40 - 10*Math.Log10(1.5))/(20*Math.Log10(2.0));
        Check(spectral.IsValid && Math.Abs(spectral.SinadDb - 40)<.15 && Math.Abs(spectral.Enob - expected)<.03,
            "spectral ENOB is at signal amplitude, not an inferred ADC full scale", spectral.SinadDb.ToString("F3", CultureInfo.InvariantCulture));
        Check(fitted.IsValid && Math.Abs(fitted.SinadDb - 40)<.15 && Math.Abs(fitted.Enob - expected)<.03,
            "sine-fit ENOB is at signal amplitude, not an inferred ADC full scale", fitted.SinadDb.ToString("F3", CultureInfo.InvariantCulture));
        double missingFullScaleCorrection = 20*Math.Log10(10.0)/(20*Math.Log10(2));
        Check(Math.Abs(missingFullScaleCorrection - 3.32192809489)<1e-9
            && Math.Abs(spectral.Enob - (expected + missingFullScaleCorrection))>3.0,
            "a hypothetical tenfold full scale would differ by 3.322 bits and is never assumed");
        Console.WriteLine("MEASUREMENT ENOB NUMERIC: " + pass + " passed / " + fail + " failed (synthetic, no ADC)");
        return fail == 0 ? 0 : 1;
    }
}
