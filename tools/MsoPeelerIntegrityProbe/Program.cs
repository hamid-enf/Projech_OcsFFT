using System;
using System.Diagnostics;
using System.Reflection;
using Enf.OcsFFT.Core.Signals;

// Independent full-rate direct DFT oracle. Synthetic data only, not a board test.
internal static class Program
{
    private static int passed, failed;
    private static void Check(bool value, string name)
    {
        Console.WriteLine("[{0}] {1}", value ? "PASS" : "FAIL", name);
        if (value) passed++; else failed++;
    }
    private static bool Finite(double x) { return !double.IsNaN(x) && !double.IsInfinity(x); }
    private static bool Near(double x, double target, double tolerance)
    { return Finite(x) && Math.Abs(x - target) < tolerance; }

    private static double[] Wave(int n, double fs, double target, double unwanted, double amp)
    {
        var x = new double[n];
        for (int i = 0; i < n; i++)
            x[i] = Math.Sin(2 * Math.PI * target * i / fs + .29)
                + amp * Math.Sin(2 * Math.PI * unwanted * i / fs + 1.12);
        return x;
    }

    private static double Power(double[] windowed, double fs, double f)
    {
        // Rectangular complex oscillator recurrence over the FULL input, on an
        // explicitly Hann-weighted vector. No FFT or decimation is shared with Core.
        double w = 2 * Math.PI * f / fs, wc = Math.Cos(w), ws = Math.Sin(w);
        double c = 1, s = 0, re = 0, im = 0;
        for (int i = 0; i < windowed.Length; i++)
        {
            re += windowed[i] * c; im += windowed[i] * s;
            double nc = c * wc - s * ws; s = s * wc + c * ws; c = nc;
        }
        return re * re + im * im;
    }
    private static double FullRateOracle(double[] x, double fs, double lo, double hi)
    {
        double mean = 0;
        foreach (double v in x) mean += v;
        mean /= x.Length;
        var windowed = new double[x.Length];
        for (int i = 0; i < x.Length; i++)
            windowed[i] = (x[i] - mean) * (0.5 - 0.5 * Math.Cos(2 * Math.PI * i / (x.Length - 1)));
        // The grid spacing is below half the transform resolution in all tested
        // spectra. Refine by an independent small local grid, not Core's golden search.
        int steps = Math.Max(300, (int)Math.Ceiling((hi - lo) / (fs / x.Length * .4)));
        double bestF = lo, bestP = double.NegativeInfinity, delta = (hi - lo) / steps;
        for (int k = 0; k <= steps; k++)
        {
            double f = lo + k * delta, p = Power(windowed, fs, f);
            if (p > bestP) { bestP = p; bestF = f; }
        }
        double a = Math.Max(lo, bestF - delta), b = Math.Min(hi, bestF + delta);
        for (int k = 0; k <= 40; k++)
        {
            double f = a + (b - a) * k / 40.0, p = Power(windowed, fs, f);
            if (p > bestP) { bestP = p; bestF = f; }
        }
        return bestF;
    }
    private static MethodInfo ToneLockMethod()
    {
        // The production type has both a four-argument compatibility overload
        // and a five-argument quality overload. Name-only GetMethod is ambiguous.
        return typeof(MsoSignalPeeler).GetMethod("LockToneFrequencyHz",
            BindingFlags.NonPublic | BindingFlags.Static, null,
            new[] { typeof(double[]), typeof(double), typeof(double), typeof(double) }, null);
    }

    private static void ToneCase(string name, int n, double fs, double target, double unwanted,
                                 double amp, double lo, double hi)
    {
        var input = Wave(n, fs, target, unwanted, amp);
        MethodInfo method = ToneLockMethod();
        if (method == null) throw new Exception("Product tone-lock method missing");
        double oracle = FullRateOracle(input, fs, lo, hi);
        var sw = Stopwatch.StartNew();
        double actual = (double)method.Invoke(null, new object[] { input, fs, lo, hi });
        sw.Stop();
        Console.WriteLine("  {0}: oracle={1:F4} Hz, Core={2:F4} Hz, {3} ms, N={4}", name, oracle, actual, sw.ElapsedMilliseconds, n);
        Check(Near(oracle, target, .35 * fs / n), name + " independent oracle resolves target");
        Check(Near(actual, oracle, .35 * fs / n), name + " Core agrees with full-rate reference");
    }
    private static double AmplitudeAt(double[] x, double fs, double f)
    {
        double w = 2 * Math.PI * f / fs, re = 0, im = 0;
        for (int i = 0; i < x.Length; i++)
        { re += x[i] * Math.Cos(w*i); im += x[i] * Math.Sin(w*i); }
        return 2 * Math.Sqrt(re*re + im*im) / x.Length;
    }
    private static bool MathUnavailable(MsoMathResult r)
    { return r != null && r.Samples == null && r.Impact != null && !string.IsNullOrEmpty(r.Impact.SummaryText); }
    private static bool PeelUnavailable(MsoPeelerResult r)
    { return r != null && r.OutputSamples == null && !string.IsNullOrEmpty(r.TelemetrySummary); }
    private static MsoPeelerRequest Request(MsoPeelerMode mode)
    { return new MsoPeelerRequest { Mode = mode, SampleRateHz = 200000, ApproxFreqHz = 2700, SearchTolerancePct = 15, Harmonics = 1 }; }

    private static void MainCases(bool quick)
    {
        ToneCase("stride16 outside-band alias", 65536, 200000, 2700, 9200, 2.0, 2500, 3500);
        ToneCase("stride8 outside-band alias", 32768, 200000, 2780, 21680, 2.0, 2500, 3500);
        ToneCase("stride4 outside-band alias", 20000, 200000, 2600, 46400, 2.0, 2400, 3800);
        ToneCase("stride2 outside-band alias", 8192, 8192, 320, 3596, 2.0, 250, 550);
        ToneCase("no decimation", 4096, 20000, 1100, 6900, 2.0, 900, 1300);
        ToneCase("non-power-of-two length", 27001, 96000, 3700, 2300, 1.5, 3500, 3900);
        ToneCase("Welch long capture", 131101, 200000, 2700, 9200, 2.0, 2500, 3500);
        if (!quick)
        {
            ToneCase("long off-grid A", 524289, 200000, 2697.123, 9200, 2.0, 2687, 2708);
            ToneCase("long off-grid B", 524289, 200000, 2700.781, 9200, 2.0, 2691, 2711);
            ToneCase("long off-grid C", 1000000, 200000, 2701.227, 9200, 2.0, 2691, 2711);

            // Sweep fractional long-record bins; the full-record peak is known
            // analytically because the second sine lies well outside this band.
            var lockMethod = ToneLockMethod();
            int longBad = 0; string longExample = ""; const int longN = 524289; const double longFs = 200000;
            for (int k = 0; k < 40; k++)
            {
                double expected = 2696.0 + k * .137;
                var signal = Wave(longN, longFs, expected, 9200, 2);
                double actual = (double)lockMethod.Invoke(null, new object[] { signal, longFs, 2686.0, 2712.0 });
                if (!Near(actual, expected, .35 * longFs / longN))
                { longBad++; if (longExample.Length == 0) longExample = "expected=" + expected + " actual=" + actual; }
            }
            Check(longBad == 0, "40 fractional long-record tones retain the full-rate fundamental: bad=" + longBad + " " + longExample);
            int deepBad = 0; string deepExample = ""; const int deepN = 4000000;
            for (int k = 0; k < 12; k++)
            {
                double expected = 2696.01 + k * .271;
                var signal = Wave(deepN, longFs, expected, 9200, 2);
                double actual = (double)lockMethod.Invoke(null, new object[] { signal, longFs, 2686.0, 2712.0 });
                if (!Near(actual, expected, .35 * longFs / deepN))
                { deepBad++; if (deepExample.Length == 0) deepExample = "expected=" + expected + " actual=" + actual; }
            }
            Check(deepBad == 0, "12 maximum-depth tones retain the full-rate fundamental: bad=" + deepBad + " " + deepExample);
        }

        var toneWithAlias = Wave(65536, 200000, 2700, 9200, 2);
        var toneReq = Request(MsoPeelerMode.PeelToneHarmonics); toneReq.ApproxFreqHz = 3000; toneReq.SearchTolerancePct = 20;
        var peeled = MsoSignalPeeler.Process(toneWithAlias, null, toneReq);
        Check(peeled.OutputSamples != null && Near(peeled.LockedFrequencyHz, 2700, .1),
            "end-to-end tone peel locks in-band fundamental despite stronger out-of-band signal");
        if (peeled.OutputSamples != null && peeled.ExtractedComponent != null)
        {
            double removed = AmplitudeAt(peeled.ExtractedComponent, 200000, 2700);
            double residualTarget = AmplitudeAt(peeled.OutputSamples, 200000, 2700);
            double residualOther = AmplitudeAt(peeled.OutputSamples, 200000, 9200);
            Check(Near(removed, 1, .02) && residualTarget < .02 && Near(residualOther, 2, .02),
                "end-to-end residual removes target without removing stronger outside-band tone");
        }
        else Check(false, "end-to-end residual removes target without removing stronger outside-band tone");

        var tail = new double[70000];
        for (int i = 65536; i < tail.Length; i++) tail[i] = Math.Sin(2*Math.PI*7000*i/200000);
        var spectrumMethod = typeof(MsoSignalPeeler).GetMethod("ComputeHannWelchSpectrum", BindingFlags.NonPublic|BindingFlags.Static);
        object[] spectrumArgs = {tail, true, 0, 0};
        var spectrum = (double[])spectrumMethod.Invoke(null, spectrumArgs);
        int fftLen = (int)spectrumArgs[2]; int fBin = (int)Math.Round(7000.0*fftLen/200000);
        Check(spectrum != null && spectrum[fBin] > 1e-6,
            "Welch includes a tone located only after the first full segment");

        int modesChecked = 0, modeFailures = 0; string modeExample = "";
        var allModeInput = Wave(4096, 200000, 2700, 9200, .3);
        foreach(MsoPeelerMode mode in Enum.GetValues(typeof(MsoPeelerMode)))
        {
            var modeReq = Request(mode); modeReq.BandwidthOrModHz = 1000;
            var result = MsoSignalPeeler.Process(allModeInput, mode == MsoPeelerMode.CancelReferenceChannel ? allModeInput : null, modeReq);
            modesChecked++;
            if (result == null || result.OutputSamples == null || result.OutputSamples.Length != allModeInput.Length)
            { modeFailures++; if(modeExample.Length == 0) modeExample = mode + ": " + (result == null ? "null result" : result.TelemetrySummary); }
            else foreach(double v in result.OutputSamples) if(!Finite(v)) { modeFailures++; modeExample = mode + ": non-finite"; break; }
        }
        Check(modeFailures == 0 && modesChecked == 14,
            "all 14 peeler modes retain finite synthetic positive paths: checked="+modesChecked+" bad="+modeFailures+" "+modeExample);

        double[] a = { 1, 2, 3 }, b = { 2, 4, 5 };
        var add = MsoMathEngine.Evaluate(a, b, MsoMathOp.Add, 1000);
        Check(add.Samples != null && add.Samples.Length == 3 && add.Samples[0] == 3 && add.Samples[2] == 8,
            "valid math still evaluates on the shared grid");
        Check(MathUnavailable(MsoMathEngine.Evaluate(null, b, MsoMathOp.Add, 1000)), "missing Source A is not invented as zeros");
        Check(MathUnavailable(MsoMathEngine.Evaluate(a, null, MsoMathOp.Add, 1000)), "missing Source B is not invented as zeros");
        Check(MathUnavailable(MsoMathEngine.Evaluate(a, new double[] { 1, 2 }, MsoMathOp.Add, 1000)),
            "mismatched operand lengths are not extended without provenance");
        Check(MathUnavailable(MsoMathEngine.Evaluate(new[] { 1.0, double.NaN, 2.0 }, b, MsoMathOp.Add, 1000)),
            "non-finite primary is not replaced by zero in math");
        Check(MathUnavailable(MsoMathEngine.Evaluate(a, new[] { 1.0, double.PositiveInfinity, 2.0 }, MsoMathOp.GateHigh, 1000)),
            "non-finite gate is not turned into a false low");
        Check(MathUnavailable(MsoMathEngine.Evaluate(a, null, MsoMathOp.Derivative, double.NaN)), "unknown math sample rate is not invented");
        Check(MathUnavailable(MsoMathEngine.Evaluate(a, new[] { 1.0, 0.0, 1.0 }, MsoMathOp.Divide, 1000)),
            "division by zero is unavailable, not a clipped value");
        var div = MsoMathEngine.Evaluate(new[] { 1.0, -2.0, .5 }, new[] { .0001, .001, .5 }, MsoMathOp.Divide, 1000);
        Check(div.Samples != null && Near(div.Samples[0], 10000, 1e-8) && Near(div.Samples[1], -2000, 1e-8)
            && div.Samples[2] == 1, "finite division is neither floored nor clipped");
        Check(MathUnavailable(MsoMathEngine.Evaluate(new[] { double.MaxValue }, new[] { 2.0 }, MsoMathOp.Multiply, 1000)),
            "non-finite arithmetic output is not graphed as a valid trace");
        Check(MathUnavailable(MsoMathEngine.Evaluate(a, b, (MsoMathOp)12345, 1000)), "unknown math operation is unavailable");
        var unary = MsoMathEngine.Evaluate(a, null, MsoMathOp.Derivative, 1000);
        Check(unary.Samples != null && unary.Samples.Length == a.Length, "unary math does not require Source B");

        var finiteWave = Wave(512, 200000, 2700, 9200, .3);
        var badWave = (double[])finiteWave.Clone(); badWave[247] = double.NaN;
        var r = Request(MsoPeelerMode.PeelToneHarmonics);
        Check(PeelUnavailable(MsoSignalPeeler.Process(badWave, null, r)), "peeler refuses non-finite input rather than replacing it");
        r.SampleRateHz = double.PositiveInfinity;
        Check(PeelUnavailable(MsoSignalPeeler.Process(finiteWave, null, r)), "peeler refuses non-finite sample rate");
        r.SampleRateHz = 0;
        Check(PeelUnavailable(MsoSignalPeeler.Process(finiteWave, null, r)), "peeler does not invent a 1000 S/s rate");
        r.SampleRateHz = 200000; r.ApproxFreqHz = double.NaN;
        Check(PeelUnavailable(MsoSignalPeeler.Process(finiteWave, null, r)), "peeler refuses non-finite frequency parameter");
        var refReq = Request(MsoPeelerMode.CancelReferenceChannel);
        Check(PeelUnavailable(MsoSignalPeeler.Process(finiteWave, null, refReq)), "missing reference does not return unmodified data as a processed result");
        Check(PeelUnavailable(MsoSignalPeeler.Process(finiteWave, new double[100], refReq)), "unequal reference length does not invent alignment");
        var badRef = (double[])finiteWave.Clone(); badRef[123] = double.NegativeInfinity;
        Check(PeelUnavailable(MsoSignalPeeler.Process(finiteWave, badRef, refReq)), "non-finite reference does not enter the estimator");
        Check(PeelUnavailable(MsoSignalPeeler.Process(finiteWave, null, Request((MsoPeelerMode)12345))), "unknown peeler mode is unavailable");
        double fc, bw;
        Check(!MsoSignalPeeler.AutoEstimateCarrierAndMod(badWave, 200000, MsoPeelerMode.PeelToneHarmonics, out fc, out bw),
            "auto estimate refuses non-finite input");
        Check(!MsoSignalPeeler.AutoEstimateCarrierAndMod(finiteWave, double.PositiveInfinity, MsoPeelerMode.PeelToneHarmonics, out fc, out bw),
            "auto estimate refuses non-finite sample rate");
        Check(!MsoSignalPeeler.AutoEstimateCarrierAndMod(finiteWave, 200000, (MsoPeelerMode)12345, out fc, out bw),
            "auto estimate refuses an unknown mode");
        var tone = MsoSignalPeeler.Process(Wave(4096, 20000, 1100, 6900, 2), null,
            new MsoPeelerRequest { Mode = MsoPeelerMode.PeelToneHarmonics, SampleRateHz = 20000,
                ApproxFreqHz = 1100, SearchTolerancePct = 10, Harmonics = 1 });
        Check(tone.OutputSamples != null && Near(tone.LockedFrequencyHz, 1100, 1), "valid peeler still returns a real tone fit");
    }
    private static int Main(string[] args)
    {
        bool quick = args.Length == 1 && args[0] == "--quick";
        if (args.Length > 0 && !quick) { Console.WriteLine("Unknown option"); return 2; }
        try { MainCases(quick); }
        catch (Exception e) { failed++; Console.WriteLine("[ERROR] " + e); }
        Console.WriteLine("RESULT: {0} passed / {1} failed", passed, failed);
        return failed == 0 ? 0 : 1;
    }
}
