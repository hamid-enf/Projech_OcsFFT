// =====================================================================
// ENF OcsFFT — Core / SelfTest / DspLabTests.cs
// ---------------------------------------------------------------------
// Self-tests for the unified DSP Lab:
//   1. CircuitLabEngine (RC / RL / RLC Series & Parallel transient, Bode,
//      time-constant & overshoot step-fit verification)
//   2. FirDesign BandPass / BandStop / Kaiser & FilterCoefficientExporter
//      (.coe radix 2/10/16, .fcf MATLAB) round-trip parsing
//   3. SimDataExporter / SimDataImporter Vivado XFFT packed {Im,Re} hex
//      and multi-delimiter round-trip
//   4. VivadoVerificationEngine filter round-trip (lag auto-alignment,
//      SQNR/ENOB, cutoff/stopband, scale-mismatch detection) & FFT/IFFT
//      XFFT verification (bit-reversal unscramble, 1/N scaling, EVM/SFDR)
// =====================================================================

using System;
using System.Globalization;
using System.IO;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Health;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class DspLabTests
    {
        public static void Run()
        {
            SelfTest.Section("DSP Lab: Analog Circuits, Filter Export, Vivado Round-Trip & XFFT");
            TestRcRlRlcCircuits();
            TestFilterDesignAndCoeExport();
            TestSimDataAndXfftPackedHexRoundTrip();
            TestVivadoFilterVerification();
            TestVivadoFftAndIfftVerification();
        }

        private static void TestRcRlRlcCircuits()
        {
            // 1. RC Series: R = 1 kOhm, C = 1 uF -> tau = 1 ms, fc = 159.155 Hz
            CircuitSpec rc = CircuitLabEngine.Describe(CircuitTopology.RcSeries, CircuitOutputNode.Primary, 1000.0, 1e-3, 1e-6);
            SelfTest.Check(Math.Abs(rc.TauSeconds - 1e-3) < 1e-9 && Math.Abs(rc.CutoffOrResonanceHz - 1000.0 / (2.0 * Math.PI)) < 0.05,
                "DSP Lab: RC series theoretical tau=1 ms and fc=159.15 Hz");

            double fs = 100000.0;
            int n = 1000; // 10 ms
            double[] step = CircuitLabEngine.BuildStimulus(CircuitStimulusMode.Step, fs, n, 2.5, 0.0, rc.RecommendedSquareHz, rc);
            CircuitSimulationResult rcSim = CircuitLabEngine.Simulate(CircuitTopology.RcSeries, CircuitOutputNode.Primary, 1000.0, 1e-3, 1e-6, step, fs);
            // Step starts at index 20 (t=0.2 ms); t = tau -> index 20 + 100 = 120
            double vcAtTau = rcSim.OutputVolts[120];
            double expAtTau = 2.5 * (1.0 - Math.Exp(-1.0));
            SelfTest.Check(Math.Abs(vcAtTau - expAtTau) < 0.03,
                "DSP Lab: RC step response at t=tau matches 63.21% analytical curve",
                "got " + vcAtTau.ToString("F4", CultureInfo.InvariantCulture) + " expected " + expAtTau.ToString("F4", CultureInfo.InvariantCulture));

            CircuitMeasuredComparison rcFit = CircuitLabEngine.AnalyzeMeasuredStepResponse(rc, rcSim.OutputVolts, fs, 2.5);
            SelfTest.Check(rcFit.Valid && rcFit.TauErrorPct < 2.0 && rcFit.Correlation > 0.9999,
                "DSP Lab: RC measured step fit recovers tau within 2% and r > 0.9999",
                "tauErr=" + rcFit.TauErrorPct.ToString("F2", CultureInfo.InvariantCulture) + "%");

            // 2. RL Series across resistor: R = 100 Ohm, L = 10 mH -> tau = 0.1 ms
            CircuitSpec rl = CircuitLabEngine.Describe(CircuitTopology.RlSeries, CircuitOutputNode.Resistor, 100.0, 10e-3, 1e-6);
            SelfTest.Check(Math.Abs(rl.TauSeconds - 1e-4) < 1e-9,
                "DSP Lab: RL series theoretical tau = L/R = 100 us");

            // 3. Series RLC: underdamped vs overdamped
            // L = 10 mH, C = 100 nF -> sqrt(L/C) = 316.23 Ohm; R=50 -> zeta = 50/(2*316.23) = 0.079 (underdamped)
            CircuitSpec rlcUnder = CircuitLabEngine.Describe(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 50.0, 10e-3, 100e-9);
            double[] rlcStep = CircuitLabEngine.BuildStimulus(CircuitStimulusMode.Step, 500000.0, 2000, 1.0, 0.0, rlcUnder.RecommendedSquareHz, rlcUnder);
            CircuitSimulationResult rlcUnderSim = CircuitLabEngine.Simulate(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 50.0, 10e-3, 100e-9, rlcStep, 500000.0);

            CircuitSpec rlcOver = CircuitLabEngine.Describe(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 2000.0, 10e-3, 100e-9);
            CircuitSimulationResult rlcOverSim = CircuitLabEngine.Simulate(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 2000.0, 10e-3, 100e-9, rlcStep, 500000.0);
            SelfTest.Check(rlcUnder.Zeta < 0.2 && rlcUnderSim.StepMetrics.OvershootPct > 50.0
                && rlcOver.Zeta > 2.0 && rlcOverSim.StepMetrics.OvershootPct < 0.5,
                "DSP Lab: Series RLC underdamped exhibits >50% overshoot while overdamped has <0.5%");

            CircuitBodeResult bode = CircuitLabEngine.ComputeBode(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 50.0, 10e-3, 100e-9, 100.0, 100000.0, 256);
            double peakDb = double.NegativeInfinity;
            for (int i = 0; i < bode.MagnitudeDb.Length; i++)
                if (bode.MagnitudeDb[i] > peakDb) peakDb = bode.MagnitudeDb[i];
            SelfTest.Check(peakDb > 12.0,
                "DSP Lab: Underdamped Series RLC Bode exhibits resonant Q-peaking > 12 dB",
                "peak=" + peakDb.ToString("F2", CultureInfo.InvariantCulture) + " dB");
        }

        private static void TestFilterDesignAndCoeExport()
        {
            double fs = 48000.0;
            double[] bp = FirDesign.BandPass(65, 6000.0, 12000.0, fs, WindowKind.BlackmanHarris);
            double pbDb = FirDesign.MagnitudeDb(bp, fs, 9000.0);
            double sbLowDb = FirDesign.MagnitudeDb(bp, fs, 1500.0);
            double sbHighDb = FirDesign.MagnitudeDb(bp, fs, 19000.0);
            SelfTest.Check(bp.Length == 65 && Math.Abs(pbDb) < 0.5 && sbLowDb < -45.0 && sbHighDb < -45.0,
                "DSP Lab: FirDesign.BandPass passes center 9 kHz (~0 dB) and attenuates stopbands < -45 dB");

            double[] bs = FirDesign.BandStop(65, 6000.0, 12000.0, fs, WindowKind.Hamming);
            double bsPass = FirDesign.MagnitudeDb(bs, fs, 1500.0);
            double bsNotch = FirDesign.MagnitudeDb(bs, fs, 9000.0);
            SelfTest.Check(Math.Abs(bsPass) < 0.5 && bsNotch < -35.0,
                "DSP Lab: FirDesign.BandStop passes 1.5 kHz and notches 9 kHz");

            double[] kaiser = FirDesign.DesignKaiser(51, FilterPassType.LowPass, 6000.0, 0.0, fs, 6.5);
            SelfTest.Check(kaiser.Length == 51 && Math.Abs(FirDesign.MagnitudeDb(kaiser, fs, 1000.0)) < 0.2
                && FirDesign.MagnitudeDb(kaiser, fs, 14000.0) < -50.0,
                "DSP Lab: FirDesign.DesignKaiser achieves < -50 dB stopband attenuation");

            // Export .coe in radix 10, 16, 2 and parse back
            var fp = FixedPointFormat.Q15;
            int[] radices = { 10, 16, 2 };
            bool allCoeOk = true;
            foreach (int r in radices)
            {
                string coe = FilterCoefficientExporter.ExportFir(kaiser, new FilterExportOptions
                {
                    Target = ExportTarget.XilinxCoe,
                    FpFormat = fp,
                    CoeRadix = r,
                    SampleRateHz = fs
                });
                double[] parsed = FilterCoefficientExporter.ParseCoeToDoubles(coe, 16, 15, true);
                if (parsed.Length != kaiser.Length) { allCoeOk = false; break; }
                for (int i = 0; i < kaiser.Length; i++)
                {
                    if (Math.Abs(parsed[i] - kaiser[i]) > 2e-4) { allCoeOk = false; break; }
                }
            }
            SelfTest.Check(allCoeOk,
                "DSP Lab: Xilinx .coe export/import round-trips across radix 10, 16, and 2 within Q15 LSB");

            string fcf = FilterCoefficientExporter.ExportFir(kaiser, new FilterExportOptions
            {
                Target = ExportTarget.MatlabFcf,
                FpFormat = fp,
                SampleRateHz = fs
            });
            SelfTest.Check(fcf.IndexOf("Numerator:", StringComparison.Ordinal) >= 0 && fcf.IndexOf("Sampling Frequency", StringComparison.Ordinal) >= 0,
                "DSP Lab: MATLAB .fcf export emits valid header and Numerator block");
        }

        private static void TestSimDataAndXfftPackedHexRoundTrip()
        {
            const int n = 64;
            var re = new double[n];
            var im = new double[n];
            for (int i = 0; i < n; i++)
            {
                re[i] = 0.75 * Math.Cos(2.0 * Math.PI * 5 * i / n);
                im[i] = -0.5 * Math.Sin(2.0 * Math.PI * 5 * i / n);
            }
            string packedHex = SimDataExporter.ExportComplexXfftHex(re, im, FixedPointFormat.Q15, true, 48000.0);
            SimImportResult unpacked = SimDataImporter.ImportVivadoXfftPackedHex(packedHex, 16, 15, true);
            double maxDiff = 0.0;
            for (int i = 0; i < n; i++)
            {
                maxDiff = Math.Max(maxDiff, Math.Abs(unpacked.Y[i] - re[i]));
                maxDiff = Math.Max(maxDiff, Math.Abs(unpacked.ExtraY[0][i] - im[i]));
            }
            SelfTest.Check(unpacked.Y.Length == n && unpacked.ExtraY.Length == 1 && maxDiff < 1e-4,
                "DSP Lab: Vivado XFFT packed {Im,Re} hex export/import round-trips within Q15 precision",
                "maxDiff=" + maxDiff.ToString("E2", CultureInfo.InvariantCulture));

            // Semicolon delimited CSV multi-column export + import
            string csv = SimDataExporter.ExportMulti(new[] { re, im }, new SignalExportOptions
            {
                Format = SimExportFileFormat.CsvMultiColumn,
                Delimiter = ";",
                NumFmt = SimNumberFormat.Float,
                SampleRateHz = 48000.0
            });
            SimImportOptions autoOpt = SimDataImporter.AutoDetect(csv);
            autoOpt.XColumn = 0;
            autoOpt.YColumn = 1;
            autoOpt.ExtraChannels = new[] { 2 };
            SimImportResult csvParsed = SimDataImporter.Import(csv, autoOpt);
            SelfTest.Check(autoOpt.Delimiter == ";" && csvParsed.Y.Length == n && Math.Abs(csvParsed.Y[7] - re[7]) < 1e-5,
                "DSP Lab: Multi-column semicolon CSV export + AutoDetect import round-trip");
        }

        private static void TestVivadoFilterVerification()
        {
            double fs = 48000.0;
            double fc = 6000.0;
            double[] taps = FirDesign.LowPass(51, fc, fs, WindowKind.BlackmanHarris);

            const int n = 1024;
            var input = new double[n];
            for (int i = 0; i < n; i++)
            {
                double t = i / fs;
                input[i] = 0.6 * Math.Sin(2.0 * Math.PI * 2000.0 * t)
                         + 0.35 * Math.Sin(2.0 * Math.PI * 14000.0 * t);
            }

            double[] refOut = FilterVerifier.RunReference(taps, input);
            // Simulate Vivado pipeline latency of 5 clocks + Q15 quantization
            const int delay = 5;
            var vivOut = new double[n];
            for (int i = delay; i < n; i++)
                vivOut[i] = Math.Round(refOut[i - delay] * 32768.0) / 32768.0;

            VivadoFilterVerificationReport passRep = VivadoVerificationEngine.VerifyFilterWithVivado(
                input, refOut, vivOut, fs, true, null, fc, FilterPassType.LowPass);
            SelfTest.Check(passRep.Verdict == VerdictStatus.Pass && passRep.MeasuredLatencySamples == delay && passRep.SqnrDb > 70.0,
                "DSP Lab: Vivado filter verifier auto-aligns 5-cycle pipeline delay and reports PASS with SQNR > 70 dB",
                "lag=" + passRep.MeasuredLatencySamples + ", SQNR=" + passRep.SqnrDb.ToString("F1", CultureInfo.InvariantCulture));

            // Faulty Vivado output with 0.5x scaling bug should be flagged as Suspect/Fail with diagnostic finding
            var scaledBad = new double[n];
            for (int i = 0; i < n; i++) scaledBad[i] = vivOut[i] * 0.5;
            VivadoFilterVerificationReport failRep = VivadoVerificationEngine.VerifyFilterWithVivado(
                input, refOut, scaledBad, fs, true, null, fc, FilterPassType.LowPass);
            SelfTest.Check(failRep.Verdict != VerdictStatus.Pass && Math.Abs(failRep.GainScaleRatio - 0.5) < 0.02 && failRep.Findings.Count > 0,
                "DSP Lab: Vivado filter verifier flags 0.5x fixed-point scaling mismatch");
        }

        private static void TestVivadoFftAndIfftVerification()
        {
            const int nfft = 512;
            const double fs = 48000.0;
            var inRe = new double[nfft];
            var inIm = new double[nfft];
            int binA = 24;
            for (int i = 0; i < nfft; i++)
            {
                inRe[i] = 0.8 * Math.Cos(2.0 * Math.PI * binA * i / nfft);
            }

            // Compute software reference FFT, then simulate Vivado XFFT bit-reversed output scaled by 1/N
            var vivRe = (double[])inRe.Clone();
            var vivIm = (double[])inIm.Clone();
            FftEngine.Forward(vivRe, vivIm);

            var bitRevRe = new double[nfft];
            var bitRevIm = new double[nfft];
            int bits = 9; // log2(512)
            for (int i = 0; i < nfft; i++)
            {
                int rev = 0;
                for (int b = 0; b < bits; b++) if (((i >> b) & 1) != 0) rev |= (1 << (bits - 1 - b));
                bitRevRe[rev] = vivRe[i] / nfft;
                bitRevIm[rev] = vivIm[i] / nfft;
            }

            VivadoFftVerificationReport fftRep = VivadoVerificationEngine.VerifyFftWithVivado(
                inRe, inIm, bitRevRe, bitRevIm, fs, false, WindowKind.Rect,
                unscrambleBitReversed: true, autoDetectScale: true);
            SelfTest.Check(fftRep.Verdict == VerdictStatus.Pass && fftRep.ComplexEvmPct < 0.01 && fftRep.RefPeakBin == binA && fftRep.VivadoPeakBin == binA,
                "DSP Lab: Vivado XFFT forward verifier unscrambles bit-reversed 1/N output and passes (<0.01% EVM)");

            // Inverse IFFT verification
            var specRe = (double[])inRe.Clone();
            var specIm = (double[])inIm.Clone();
            FftEngine.Forward(specRe, specIm);
            var ifftVivRe = (double[])specRe.Clone();
            var ifftVivIm = (double[])specIm.Clone();
            FftEngine.Inverse(ifftVivRe, ifftVivIm);
            VivadoFftVerificationReport ifftRep = VivadoVerificationEngine.VerifyFftWithVivado(
                specRe, specIm, ifftVivRe, ifftVivIm, fs, true, WindowKind.Rect,
                unscrambleBitReversed: false, autoDetectScale: true);
            SelfTest.Check(ifftRep.Verdict == VerdictStatus.Pass && ifftRep.IsInverse && ifftRep.ComplexEvmPct < 0.01,
                "DSP Lab: Vivado XFFT inverse IFFT verifier reconstructs time signal accurately");
        }
    }
}
