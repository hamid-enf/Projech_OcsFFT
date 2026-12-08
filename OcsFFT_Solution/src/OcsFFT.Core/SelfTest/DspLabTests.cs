// =====================================================================
// ENF OcsFFT — Core / SelfTestHost / DspLabTests.cs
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
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using Enf.OcsFFT.Core.Audio;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Health;
using Enf.OcsFFT.Core.Rf;
using Enf.OcsFFT.Core.Robotics;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class DspLabTests
    {
        public static void Run()
        {
            SelfTestHost.Section("DSP Lab: Analog Circuits, Filter Export, Vivado Round-Trip & XFFT");
            TestRcRlRlcCircuits();
            TestFilterDesignAndCoeExport();
            TestSimDataAndXfftPackedHexRoundTrip();
            TestVivadoFilterVerification();
            TestVivadoFftAndIfftVerification();
            TestAdvancedRnDCapabilities();
            TestCompleteAnalogDigitalLab();
            TestIeeeStandardsLab();
            TestRoboticsLabWorldEngine();
            TestDigitalSignalMixer();
            TestActiveNoiseCanceller();
            TestRfLabEngine();
            TestAuditV7Regressions();
            TestRoadmap3LayerEnhancements();
            TestGapClosure4Packages();
            TestFrontierPackagesABCD();
            TestAnalogAndUnifiedPackagesEFGH();
            TestDeepFrontierPackagesIJKL();
            TestStandardClosurePackagesNOPQ();
            TestPhaseS1S2S3();
            TestPhaseT1T2T3();
            TestPhaseU1U2U3();
            TestPhaseV1V2V3V4();
            TestPhaseW1W2W3W4();
            TestPhaseX1X2X3X4();
            TestPhaseY1Y2Y3();
            TestPhaseZ1Z2Z3();
            TestPhaseAA1AA2AA3();
            TestPhaseAB1AB2AB3();
            TestPhaseAC1AC2AC3();
            TestPhaseAD1AD2AD3();
            TestPhaseAE0AE1AE2AE3();
            TestPhaseAF0AF1AF2AF3();
            TestPhaseAG0AG1AG2AG3();
            TestPhaseAH0AH1AH2AH3();
            TestReportV11Guards();
        }

        private static void TestRcRlRlcCircuits()
        {
            // 1. RC Series: R = 1 kOhm, C = 1 uF -> tau = 1 ms, fc = 159.155 Hz
            CircuitSpec rc = CircuitLabEngine.Describe(CircuitTopology.RcSeries, CircuitOutputNode.Primary, 1000.0, 1e-3, 1e-6);
            SelfTestHost.Check(Math.Abs(rc.TauSeconds - 1e-3) < 1e-9 && Math.Abs(rc.CutoffOrResonanceHz - 1000.0 / (2.0 * Math.PI)) < 0.05,
                "DSP Lab: RC series theoretical tau=1 ms and fc=159.15 Hz");

            double fs = 100000.0;
            int n = 1000; // 10 ms
            double[] step = CircuitLabEngine.BuildStimulus(CircuitStimulusMode.Step, fs, n, 2.5, 0.0, rc.RecommendedSquareHz, rc);
            CircuitSimulationResult rcSim = CircuitLabEngine.Simulate(CircuitTopology.RcSeries, CircuitOutputNode.Primary, 1000.0, 1e-3, 1e-6, step, fs);
            // Step starts at index n/20 = 50 (t=0.5 ms); t = tau -> index 50 + 100 = 150
            double vcAtTau = rcSim.OutputVolts[150];
            double expAtTau = 2.5 * (1.0 - Math.Exp(-1.0));
            SelfTestHost.Check(Math.Abs(vcAtTau - expAtTau) < 0.03,
                "DSP Lab: RC step response at t=tau matches 63.21% analytical curve",
                "got " + vcAtTau.ToString("F4", CultureInfo.InvariantCulture) + " expected " + expAtTau.ToString("F4", CultureInfo.InvariantCulture));

            CircuitMeasuredComparison rcFit = CircuitLabEngine.AnalyzeMeasuredStepResponse(rc, rcSim.OutputVolts, fs, 2.5);
            SelfTestHost.Check(rcFit.Valid && rcFit.TauErrorPct < 2.0 && rcFit.Correlation > 0.9999,
                "DSP Lab: RC measured step fit recovers tau within 2% and r > 0.9999",
                "tauErr=" + rcFit.TauErrorPct.ToString("F2", CultureInfo.InvariantCulture) + "%");

            // 2. RL Series across resistor: R = 100 Ohm, L = 10 mH -> tau = 0.1 ms
            CircuitSpec rl = CircuitLabEngine.Describe(CircuitTopology.RlSeries, CircuitOutputNode.Resistor, 100.0, 10e-3, 1e-6);
            SelfTestHost.Check(Math.Abs(rl.TauSeconds - 1e-4) < 1e-9,
                "DSP Lab: RL series theoretical tau = L/R = 100 us");

            // 3. Series RLC: underdamped vs overdamped
            // L = 10 mH, C = 100 nF -> sqrt(L/C) = 316.23 Ohm; R=50 -> zeta = 50/(2*316.23) = 0.079 (underdamped)
            CircuitSpec rlcUnder = CircuitLabEngine.Describe(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 50.0, 10e-3, 100e-9);
            double[] rlcStep = CircuitLabEngine.BuildStimulus(CircuitStimulusMode.Step, 500000.0, 2000, 1.0, 0.0, rlcUnder.RecommendedSquareHz, rlcUnder);
            CircuitSimulationResult rlcUnderSim = CircuitLabEngine.Simulate(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 50.0, 10e-3, 100e-9, rlcStep, 500000.0);

            CircuitSpec rlcOver = CircuitLabEngine.Describe(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 2000.0, 10e-3, 100e-9);
            CircuitSimulationResult rlcOverSim = CircuitLabEngine.Simulate(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 2000.0, 10e-3, 100e-9, rlcStep, 500000.0);
            SelfTestHost.Check(rlcUnder.Zeta < 0.2 && rlcUnderSim.StepMetrics.OvershootPct > 50.0
                && rlcOver.Zeta > 2.0 && rlcOverSim.StepMetrics.OvershootPct < 0.5,
                "DSP Lab: Series RLC underdamped exhibits >50% overshoot while overdamped has <0.5%");

            CircuitBodeResult bode = CircuitLabEngine.ComputeBode(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 50.0, 10e-3, 100e-9, 100.0, 100000.0, 256);
            double peakDb = double.NegativeInfinity;
            for (int i = 0; i < bode.MagnitudeDb.Length; i++)
                if (bode.MagnitudeDb[i] > peakDb) peakDb = bode.MagnitudeDb[i];
            SelfTestHost.Check(peakDb > 12.0,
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
            SelfTestHost.Check(bp.Length == 65 && Math.Abs(pbDb) < 0.5 && sbLowDb < -45.0 && sbHighDb < -45.0,
                "DSP Lab: FirDesign.BandPass passes center 9 kHz (~0 dB) and attenuates stopbands < -45 dB");

            double[] bs = FirDesign.BandStop(65, 6000.0, 12000.0, fs, WindowKind.Hamming);
            double bsPass = FirDesign.MagnitudeDb(bs, fs, 1500.0);
            double bsNotch = FirDesign.MagnitudeDb(bs, fs, 9000.0);
            SelfTestHost.Check(Math.Abs(bsPass) < 0.5 && bsNotch < -35.0,
                "DSP Lab: FirDesign.BandStop passes 1.5 kHz and notches 9 kHz");

            double[] kaiser = FirDesign.DesignKaiser(51, FilterPassType.LowPass, 6000.0, 0.0, fs, 6.5);
            SelfTestHost.Check(kaiser.Length == 51 && Math.Abs(FirDesign.MagnitudeDb(kaiser, fs, 1000.0)) < 0.2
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
            SelfTestHost.Check(allCoeOk,
                "DSP Lab: Xilinx .coe export/import round-trips across radix 10, 16, and 2 within Q15 LSB");

            string fcf = FilterCoefficientExporter.ExportFir(kaiser, new FilterExportOptions
            {
                Target = ExportTarget.MatlabFcf,
                FpFormat = fp,
                SampleRateHz = fs
            });
            SelfTestHost.Check(fcf.IndexOf("Numerator:", StringComparison.Ordinal) >= 0 && fcf.IndexOf("Sampling Frequency", StringComparison.Ordinal) >= 0,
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
            SelfTestHost.Check(unpacked.Y.Length == n && unpacked.ExtraY.Length == 1 && maxDiff < 1e-4,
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
            SelfTestHost.Check(autoOpt.Delimiter == ";" && csvParsed.Y.Length == n && Math.Abs(csvParsed.Y[7] - re[7]) < 1e-5,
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
            SelfTestHost.Check(passRep.Verdict == VerdictStatus.Pass && passRep.MeasuredLatencySamples == delay && passRep.SqnrDb > 70.0,
                "DSP Lab: Vivado filter verifier auto-aligns 5-cycle pipeline delay and reports PASS with SQNR > 70 dB",
                "lag=" + passRep.MeasuredLatencySamples + ", SQNR=" + passRep.SqnrDb.ToString("F1", CultureInfo.InvariantCulture));

            // Faulty Vivado output with 0.5x scaling bug should be flagged as Suspect/Fail with diagnostic finding
            var scaledBad = new double[n];
            for (int i = 0; i < n; i++) scaledBad[i] = vivOut[i] * 0.5;
            VivadoFilterVerificationReport failRep = VivadoVerificationEngine.VerifyFilterWithVivado(
                input, refOut, scaledBad, fs, true, null, fc, FilterPassType.LowPass);
            SelfTestHost.Check(failRep.Verdict != VerdictStatus.Pass && Math.Abs(failRep.GainScaleRatio - 0.5) < 0.02 && failRep.Findings.Count > 0,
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
            SelfTestHost.Check(fftRep.Verdict == VerdictStatus.Pass && fftRep.ComplexEvmPct < 0.01 && fftRep.RefPeakBin == binA && fftRep.VivadoPeakBin == binA,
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
            SelfTestHost.Check(ifftRep.Verdict == VerdictStatus.Pass && ifftRep.IsInverse && ifftRep.ComplexEvmPct < 0.01,
                "DSP Lab: Vivado XFFT inverse IFFT verifier reconstructs time signal accurately");
        }

        private static void TestAdvancedRnDCapabilities()
        {
            // 1. Dual-Channel HIL + Measured Hardware Bode + Inverse Component Fit (+25% capacitor tolerance)
            CircuitSpec nomRc = CircuitLabEngine.Describe(CircuitTopology.RcSeries, CircuitOutputNode.Primary, 1000.0, 1e-3, 100e-9);
            double hilFs = 100000.0;
            double[] chirp = CircuitLabEngine.BuildStimulus(CircuitStimulusMode.Chirp, hilFs, 4096, 2.0, 1.0, nomRc.RecommendedSquareHz, nomRc);
            // Actual breadboard capacitor is 125 nF (+25% over nominal 100 nF)
            double[] realVout = CircuitLabEngine.Simulate(CircuitTopology.RcSeries, CircuitOutputNode.Primary, 1000.0, 1e-3, 125e-9, chirp, hilFs).OutputVolts;

            CircuitMeasuredComparison dualCmp = CircuitLabEngine.AnalyzeDualChannelTransient(nomRc, chirp, realVout, hilFs);
            MeasuredBodeResult measBode = CircuitLabEngine.ComputeMeasuredBode(chirp, realVout, hilFs, 1024);
            ComponentFitResult compFit = CircuitLabEngine.EstimateComponentValues(nomRc, chirp, realVout, hilFs);
            SelfTestHost.Check(dualCmp.Valid && measBode.FrequenciesHz.Length > 10 && measBode.FramesAveraged >= 3
                && Math.Abs(compFit.CDeltaPct - 25.0) < 3.0,
                "DSP Lab R&D: 2-Ch HIL Measured Bode & inverse component fit recover +25% C tolerance",
                "CDeltaPct=" + compFit.CDeltaPct.ToString("F2", CultureInfo.InvariantCulture) + "%");

            // 2. Spec-Driven Filter Order + Bit-Growth + Verilog Testbench Generator
            FilterSpecEstimate specEst = DspLabAdvancedEngine.EstimateFilterSpecOrder(
                FilterPassType.LowPass, 4000.0, 6500.0, 0.0, 0.0, 0.1, 60.0, 48000.0);
            double[] kaiserTaps = FirDesign.DesignKaiser(specEst.KaiserTaps, FilterPassType.LowPass, 5250.0, 0.0, 48000.0, specEst.KaiserBeta);
            FilterHardwareMetrics hw = DspLabAdvancedEngine.AnalyzeFilterHardware(kaiserTaps, null, null, null, null, 16, 16);
            string firTb = VivadoTestbenchGenerator.GenerateFirTestbenchVerilog("fir_compiler_0", "stim.mem", "out.txt", 1024, 16, 34);
            string xfftTb = VivadoTestbenchGenerator.GenerateXfftTestbenchVerilog("xfft_0", "xfft.mem", "xout.txt", 1024, 16, false, 0x2AA);
            SelfTestHost.Check(specEst.KaiserTaps >= 21 && hw.MinSafeAccumulatorBits >= 32
                && firTb.IndexOf("s_axis_data_tdata", StringComparison.Ordinal) >= 0
                && xfftTb.IndexOf("s_axis_config_tdata", StringComparison.Ordinal) >= 0,
                "DSP Lab R&D: Spec order estimator, FPGA bit-growth, and Vivado AXI4-Stream FIR/XFFT testbenches");

            // 3. Vivado Black-Box Deconvolution + Fault Classifier (Saturation & Signed/Unsigned)
            var inChirp = new double[1024];
            for (int i = 0; i < inChirp.Length; i++)
            {
                double t = i / 48000.0;
                double fInst = 200.0 + (12000.0 - 200.0) * i / (2.0 * inChirp.Length);
                inChirp[i] = 0.8 * Math.Sin(2.0 * Math.PI * fInst * t);
            }
            double[] refF = FilterVerifier.RunReference(kaiserTaps, inChirp);
            var unsignedBug = new double[refF.Length];
            for (int i = 0; i < refF.Length; i++)
                unsignedBug[i] = refF[i] < 0.0 ? (refF[i] + 2.0) : refF[i];
            VivadoFilterVerificationReport bugRep = VivadoVerificationEngine.VerifyFilterWithVivado(
                inChirp, refF, unsignedBug, 48000.0, false, null, 5250.0, FilterPassType.LowPass);
            SelfTestHost.Check(bugRep.FaultTags.Contains("SIGNED/UNSIGNED MISMATCH") && bugRep.RefTransferDb.Length == bugRep.FreqHz.Length,
                "DSP Lab R&D: Vivado fault classifier flags SIGNED/UNSIGNED MISMATCH and computes transfer H(f)");

            // 4. XFFT SCALE_SCH Optimizer & Goertzel Scalloping Loss
            const int xN = 256;
            var xRe = new double[xN];
            for (int i = 0; i < xN; i++) xRe[i] = 0.7 * Math.Sin(2.0 * Math.PI * 19.5 * i / xN);
            XfftScaleScheduleResult sch = DspLabAdvancedEngine.SimulateXfftScaleSchedule(xRe, null, 16, false);
            GoertzelToneResult goertzel = DspLabAdvancedEngine.ComputeGoertzelAndScalloping(xRe, 48000.0, 19.5 * 48000.0 / xN);
            SelfTestHost.Check(sch.OverflowCount == 0 && sch.ScaledSqnrDb > 55.0
                && Math.Abs(goertzel.Magnitude - 0.7) < 0.03 && goertzel.RectScallopingLossDb < -1.0,
                "DSP Lab R&D: XFFT SCALE_SCH avoids overflow (SQNR > 55 dB) and Goertzel measures off-grid tone + Rect scalloping");

            // 5. Sandbox Pipeline & HTML Lab Report
            SandboxPipelineResult sbx = DspLabAdvancedEngine.RunSandboxPipeline(new SandboxPipelineConfig
            {
                SourceKind = 0, SampleRateHz = 48000.0, SampleCount = 1024, Freq1Hz = 2000.0,
                InputAdcBits = 12, OutputBits = 16, ApplyActiveFilter = true
            }, kaiserTaps, null, null, null);
            string html = DspLabAdvancedEngine.BuildHtmlLabReport("RC OK", "C +25%", "Kaiser", hw.Recommendation, "PASS", "PASS", sch.Summary, "ENOB 11.5");
            SelfTestHost.Check(sbx.EnobBits > 8.0 && sbx.SfdrDb > 40.0 && html.IndexOf("ENF Instrument Studio", StringComparison.Ordinal) >= 0,
                "DSP Lab R&D: End-to-end Sandbox Pipeline computes ENOB/SFDR and generates HTML Lab Report");
        }

        private static void TestCompleteAnalogDigitalLab()
        {
            // 1. Active Op-Amp (Sallen-Key + GBWP + Slew Limiting), Diode I-V, Swept-Sine Lock-In & PWM-DAC
            double fsAct = 100000.0;
            var vinAct = new double[600];
            for (int i = 0; i < vinAct.Length; i++)
                vinAct[i] = 2.0 * Math.Sin(2.0 * Math.PI * 10000.0 * i / fsAct);
            ActiveCircuitResult actRes = AnalogActiveLabEngine.SimulateActiveCircuit(new ActiveCircuitConfig
            {
                Topology = ActiveCircuitTopology.SallenKeyLowPass,
                R1Ohms = 1000.0, R2Ohms = 1000.0, C1Farads = 10e-9, C2Farads = 10e-9,
                GbwpHz = 500000.0, SlewRateVPerUs = 0.05, VSupplyPos = 3.3, VSupplyNeg = -3.3, SampleRateHz = fsAct
            }, vinAct, 10000.0);
            SelfTestHost.Check(actRes.SlewRateLimited && actRes.ThdPercent > 1.0 && actRes.RealCutoffHz <= actRes.IdealCutoffHz * 1.1,
                "Complete Lab: Op-Amp Sallen-Key captures slew-rate THD & GBWP roll-off");

            NonlinearIvResult ivRes = AnalogActiveLabEngine.SimulateAndAnalyzeDiodeIv(NonlinearDeviceKind.Zener3V3, 220.0, -5.5, 3.0, 200);
            SelfTestHost.Check(ivRes.DiodeVolts.Length == 200 && ivRes.ForwardVoltageAt1Ma > 0.45 && ivRes.ZenerKneeVolts.HasValue,
                "Complete Lab: Nonlinear Diode/Zener I-V tracer extracts Vf & Zener knee");

            SweptSinePoint lockIn = AnalogActiveLabEngine.AnalyzeSweptSineLockIn(vinAct, vinAct, fsAct, 10000.0);
            PwmDacResult pwmRes = AnalogActiveLabEngine.PlanAndSimulatePwmDac(240000000.0, 20000.0, 0.5, 3.3, 10000.0, 100e-9, 200);
            SelfTestHost.Check(Math.Abs(lockIn.MagLinear - 1.0) < 0.02 && Math.Abs(pwmRes.DcOutputVolts - 1.65) < 0.05 && pwmRes.RippleVppMv < 50.0,
                "Complete Lab: Lock-In Swept-Sine & STM32 PWM-to-Analog planner accurate");

            // 2. Control Systems Lab (Bode GM/PM, Nyquist, Root Locus, Continuous vs Digital ZOH Step, ZN)
            ControlLabResult ctrlRes = ControlSystemLabEngine.AnalyzeAndSimulate(new ControlLabConfig
            {
                PlantPreset = ControlPlantPreset.SecondOrderRlc,
                ControllerKind = ControlLoopKind.Pid,
                NaturalFreqRadS = 12.0, DampingRatio = 0.25,
                Kp = 2.5, Ki = 8.0, Kd = 0.15, DigitalSamplePeriodSec = 0.01, SimDurationSec = 2.5
            });
            SelfTestHost.Check(ctrlRes.ClosedLoopStable && ctrlRes.RootLocusRe.Length > 20
                && ctrlRes.ContinuousMetrics.SettlingTime2Pct > 0.0 && ctrlRes.NyquistRe.Length > 50,
                "Complete Lab: Control Lab computes GM/PM, Nyquist, Root Locus & Cont vs ZOH step");

            // 3. FPGA IPs: CIC + Comp FIR, Halfband, DDS SFDR, CORDIC, IIR DF-I vs DF-II & Testbenches
            CicDesignResult cicRes = FpgaMixedSignalEngine.DesignCicAndCompensation(new CicDesignConfig
            {
                StagesN = 4, RateChangeR = 16, DifferentialDelayM = 1, InputBits = 16, SampleRateHz = 1000000.0, PassbandEdgeHz = 15000.0
            });
            HalfbandFirResult hbRes = FpgaMixedSignalEngine.DesignHalfbandFir(22);
            DdsSimResult ddsRes = FpgaMixedSignalEngine.SimulateDdsNco(new DdsConfig { PhaseAccBits = 28, LutAddrBits = 9, OutputBits = 14 });
            CordicSimResult cordicRes = FpgaMixedSignalEngine.SimulateCordic(new CordicConfig { IsVectoring = false, Iterations = 16, InputAngleDeg = 37.5 });
            string cicTb = VivadoTestbenchGenerator.GenerateCicTestbench("cic_compiler_0", 16, cicRes.FullOutputBits, 16, 256);
            string ddsTb = VivadoTestbenchGenerator.GenerateDdsTestbench("dds_compiler_0", 28, 14, ddsRes.PhaseIncrementWord, 512);
            string cordicTb = VivadoTestbenchGenerator.GenerateCordicTestbench("cordic_0", false, 16);
            SelfTestHost.Check(cicRes.BitGrowth == 16 && cicRes.CompensatedRippleDb < Math.Abs(cicRes.DroopAtPassbandDb)
                && hbRes.MultiplierSavingsPct > 40.0
                && ddsRes.MeasuredSfdrDbc > 45.0
                && cordicRes.AngleErrorDeg < 0.05
                && cicTb.IndexOf("cic_compiler_0", StringComparison.Ordinal) >= 0
                && ddsTb.IndexOf("s_axis_phase_tdata", StringComparison.Ordinal) >= 0
                && cordicTb.IndexOf("s_axis_cartesian_tdata", StringComparison.Ordinal) >= 0,
                "Complete Lab: CIC+Comp, Halfband, DDS SFDR, CORDIC & Vivado .v testbenches verified");

            // 4. IIR DF-I vs DF-II vs TDF-II + Mixed-Signal Aliasing + Histogram + STFT
            SosFilter ellip = ClassicFilterDesign.Elliptic(6, 4000.0, 48000.0, 0.5, 60.0, FilterPassType.LowPass, 0.0);
            var iirStim = new double[512];
            for (int i = 0; i < iirStim.Length; i++) iirStim[i] = 0.75 * Math.Sin(2.0 * Math.PI * 2500.0 * i / 48000.0);
            IirStructureComparisonResult iirCmp = FpgaMixedSignalEngine.CompareIirFixedPointStructures(ellip, iirStim, 16, 12);
            MixedSignalResult mixRes = FpgaMixedSignalEngine.SimulateMixedSignalSampling(new MixedSignalConfig
            {
                SignalFreqHz = 6500.0, SignalFreq2Hz = 0.0, SampleRateHz = 10000.0, AdcBits = 8, UseAntiAliasing = false
            });
            ErrorHistogramResult hist = FpgaMixedSignalEngine.ComputeErrorHistogram(iirCmp.FloatReference, iirCmp.DirectFormI.Output, 25);
            StftHeatmapResult stft = FpgaMixedSignalEngine.ComputeStftHeatmap(iirStim, 48000.0, 128, 32);

            SelfTestHost.Check(iirCmp.TransposedDirectFormII.SnrDb > 30.0
                && mixRes.IsAliased && Math.Abs(mixRes.AliasedFreqHz - 3500.0) < 1.0
                && hist.BinCenters.Length == 25 && stft.Bins == 64 && stft.Frames > 1,
                "Complete Lab: IIR DF-I/DF-II/TDF-II, Aliasing (6.5k@10k->3.5k), Error Histogram & STFT Waterfall");

            // 5. BJT/MOSFET Curve Tracer, Complex Impedance Analyzer, Full DDC Receiver Chain & Schmitt Hysteresis
            TransistorCurveTraceResult bjt = AnalogActiveLabEngine.SimulateTransistorCurves(TransistorKind.NpnBjt2N2222, 10.0, 470.0, 10.0, 50.0, 100);
            TransistorCurveTraceResult mos = AnalogActiveLabEngine.SimulateTransistorCurves(TransistorKind.Nmos2N7000, 10.0, 470.0, 2.2, 4.2, 100);
            SelfTestHost.Check(!bjt.IsMosfet && bjt.CurvesMa.Length == 5 && bjt.QPointV > 0.5 && bjt.QPointV < 10.0 && bjt.QPointIMa > 0.5
                && mos.IsMosfet && mos.GainMetric > 1.0 && mos.QPointV > 0.2 && mos.QPointV < 10.0,
                "Complete Lab: BJT 2N2222 & NMOS 2N7000 Curve Tracer + DC Load Line Q-Point");

            CircuitSpec rlcSpec = CircuitLabEngine.Describe(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 12.0, 10e-3, 100e-9);
            ImpedanceAnalyzerResult impRes = AnalogActiveLabEngine.ComputeComplexImpedance(rlcSpec, 500.0, 50000.0, 200);
            SelfTestHost.Check(Math.Abs(impRes.EsrOhms - 12.0) < 1.5
                && !double.IsNaN(impRes.SrfHz) && Math.Abs(impRes.SrfHz - rlcSpec.CutoffOrResonanceHz) < rlcSpec.CutoffOrResonanceHz * 0.12,
                "Complete Lab: Complex Impedance |Z(f)| extracts ESR & Series Resonant Frequency");

            DdcChainResult ddc = FpgaMixedSignalEngine.SimulateDdcChain(new DdcChainConfig
            {
                FsInHz = 10000000.0, CarrierPlusToneHz = 2490000.0, InterfererHz = 3250000.0, NcoFreqHz = 2450000.0,
                CicStagesN = 3, CicRateR = 16, CompFirTaps = 21, HalfbandOrder = 18, SampleCount = 4096
            });
            SelfTestHost.Check(ddc.TotalDecimation == 32 && Math.Abs(ddc.OutputSampleRateHz - 312500.0) < 1.0
                && Math.Abs(ddc.BasebandToneMeasuredHz - 40000.0) < 3500.0
                && ddc.InterfererRejectionDb > 25.0 && ddc.BasebandSnrDb > 20.0,
                "Complete Lab: Full DDC Receiver Chain (NCO + CIC + Comp + HB) tracks +40 kHz baseband tone & rejects blocker");

            TestAudioEngineeringLab();
        }

        private static void TestAudioEngineeringLab()
        {
            // 1. Signal metrics (dBFS/dBu/dBV, THD, THD+N, SINAD, ENOB) & Stereo Correlation
            double fs = 48000.0;
            var mono = new double[4096];
            var inv = new double[4096];
            for (int i = 0; i < mono.Length; i++)
            {
                double s = 0.5 * Math.Sin(2.0 * Math.PI * 1000.0 * i / fs);
                mono[i] = s;
                inv[i] = -s;
            }
            AudioSignalMetrics m = AudioLabEngine.AnalyzeSignalMetrics(mono, fs, 1.0);
            StereoCorrelationResult corrSame = AudioLabEngine.AnalyzeStereoCorrelation(mono, mono);
            StereoCorrelationResult corrInv = AudioLabEngine.AnalyzeStereoCorrelation(mono, inv);
            SelfTestHost.Check(Math.Abs(m.FundamentalHz - 1000.0) < 5.0 && m.SinadDb > 60.0
                && Math.Abs(corrSame.CorrelationRho - 1.0) < 1e-6
                && Math.Abs(corrInv.CorrelationRho + 1.0) < 1e-6,
                "Audio Lab: Level/THD+N/SINAD & Stereo Phase Correlation (+1.0 / -1.0)");

            // 2. IMD SMPTE & CCIF
            ImdAnalysisResult smpte = AudioLabEngine.AnalyzeImd(ImdTestMode.Smpte60Hz7kHz, fs, 0.01, 0.03, 5.0);
            ImdAnalysisResult ccif = AudioLabEngine.AnalyzeImd(ImdTestMode.Ccif19k20k, fs, 0.01, 0.03, 1.0);
            SelfTestHost.Check(smpte.ImdPercent > 0.1 && ccif.ImdPercent > 0.05 && smpte.FreqHz.Length == 8192,
                "Audio Lab: SMPTE (60Hz+7kHz) & CCIF (19+20kHz) Intermodulation Distortion");

            // 3. RIAA Phono & LR4 Crossover Flat Summation
            RiaaAnalysisResult riaa = AudioLabEngine.AnalyzeRiaaPhono(fs, false);
            CrossoverEqResult lr4 = AudioLabEngine.AnalyzeCrossoverAndEq(fs, 2000.0, true, ParametricEqKind.Peaking, 1000.0, 6.0, 1.41);
            SelfTestHost.Check(riaa.MaxErrorDb20To20k < 0.35 && Math.Abs(lr4.SumRippleAtFcDb) < 0.05,
                "Audio Lab: RIAA Phono curve & LR4 Crossover coherent 0 dB summation");

            // 4. Farina ESS Deconvolution & TPDF Dither / Noise Shaping & Compressor
            FarinaEssResult ess = AudioLabEngine.RunFarinaEssDeconvolution(fs, 50.0, 16000.0, 0.5, 0.02, 0.015, 0.3);
            DitherNoiseShapingResult dith = AudioLabEngine.AnalyzeDitherAndNoiseShaping(fs, 10, 997.0, -48.0);
            CompressorResult comp = AudioLabEngine.SimulateCompressor(fs, -18.0, 4.0, 6.0, 5.0, 80.0, 4.0);
            SelfTestHost.Check(ess.H2OffsetSec < 0.0 && ess.H3OffsetSec < ess.H2OffsetSec
                && dith.TpdfThdPercent < dith.TruncThdPercent
                && dith.ShapedAWeightedSnrDb > dith.TruncSnrDb
                && comp.MaxGainReductionDb > 5.0,
                "Audio Lab: Farina ESS harmonic separation, TPDF/Noise Shaping & Compressor ballistics");

            // 5. Phase-2 Deep Audio Lab (CCIR-468, AES17/Hum, Hockey/Crosstalk/CMRR, Class-AB/D, Waterfall/Modes/AutoEQ, Full T/S+Box, J-Test/ASRC, NLMS, PDM+I2S)
            double g1k = AudioLabAdvancedEngine.Ccir468GainDb(1000.0);
            double g6k3 = AudioLabAdvancedEngine.Ccir468GainDb(6300.0);
            double[] calPts = AudioLabAdvancedEngine.ParseAndInterpolateMicCal("100 -2.0\n1000 0.0\n10000 4.0", new[] { 316.227766, 1000.0, 5000.0 });
            ExtendedAudioDiagnostics ext = AudioLabAdvancedEngine.AnalyzeExtendedDiagnostics(mono, fs, 50.0, 94.0);
            SelfTestHost.Check(Math.Abs(g1k) < 0.3 && g6k3 > 11.0 && g6k3 < 13.0
                && Math.Abs(calPts[1]) < 1e-6 && ext.Aes17DynamicRangeDb > 50.0,
                "Audio Lab Phase-2: CCIR-468 weighting (+12.2dB @ 6.3k), Mic .cal interp & AES17/SPL");

            ThdNLevelResult hock = AudioLabAdvancedEngine.AnalyzeThdNHockeyAndCrosstalk(fs, -94.0, 0.004, 0.015, 45.0, 0.25);
            ClassAbVsClassDResult abcd = AudioLabAdvancedEngine.SimulateClassAbVsClassD(1000.0, 4.0, 0.28, 35.0, 300.0);
            SelfTestHost.Check(hock.MinThdNPercent < 0.5 && hock.CrosstalkDb[0] < -80.0 && hock.CmrrDb[0] < -40.0
                && abcd.ClassAbThdPercent > 0.2 && abcd.ClassDThdPercent > 0.02,
                "Audio Lab Phase-2: THD+N Hockey curve, Crosstalk/CMRR & Class-AB vs Class-D PWM+LC");

            var irSynth = new double[8192];
            irSynth[0] = 1.0;
            for (int i = 1; i < irSynth.Length; i++)
                irSynth[i] = 0.08 * Math.Sin(i * 0.37) * Math.Exp(-i / (0.08 * fs));
            AdvancedRoomResult advRm = AudioLabAdvancedEngine.AnalyzeAdvancedRoom(irSynth, fs, 5.2, 4.1, 2.8, 12.0);
            FullThieleSmallResult fullTs = AudioLabAdvancedEngine.AnalyzeFullSpeakerAndBox(6.4, 42.0, 4.2, 0.48, 0.45, 20.0, 135.0, 22.0, 38.0, 5.0);
            SelfTestHost.Check(advRm.Modes.Count > 5 && advRm.SchroederFreqHz > 50.0
                && advRm.CsdWaterfallDb.GetLength(0) == 36 && advRm.AutoEqFreqHz.Length == 128
                && fullTs.VasLiters > 5.0 && fullTs.BlTeslaMeters > 2.0 && fullTs.PortLengthCm > 2.0,
                "Audio Lab Phase-2: 3D Waterfall CSD, Room Modes, Kirkeby Auto-EQ, Full T/S (Vas/Bl/Mms/Le) & Box");

            JitterAsrcResult jit = AudioLabAdvancedEngine.SimulateJTestAndAsrc(120.0, 50.0);
            AdaptiveFilterResult nlms = AudioLabAdvancedEngine.SimulateAdaptiveNlms(16000.0, 0.35, 32);
            DigitalAudioBusResult bus = AudioLabAdvancedEngine.SimulatePdmAndI2sAudioBridge(true);
            SelfTestHost.Check(jit.JitterSidebandPeakDbc < -20.0 && jit.AsrcImageSuppressionDb > 30.0
                && nlms.CancellationDb > 12.0
                && bus.PdmSnrDb > 30.0 && bus.I2sDecodedWords > 400 && bus.I2sSnrDb > 50.0,
                "Audio Lab Phase-2: Dunn J-Test Jitter, ASRC 44.1->48k, NLMS ANC/AEC, PDM CIC4+HB & I2S Decoder");
        }

        private static void TestIeeeStandardsLab()
        {
            // 10A: IEEE 1241 / 1057 / 1658
            Ieee1241AdcResult adc = IeeeDspStandardsEngine.AnalyzeIeee1241Adc(10, 1000000.0, 113456.0, false, 1.2, 35.0);
            SelfTestHost.Check(adc.MaxAbsInlLsb > 0.2 && adc.SineFitEnob > 7.5 && (double.IsNaN(adc.ErbwHz) || adc.ErbwHz > 5000.0) && adc.DacGlitchAreaPvs > 0.0,
                "IEEE 1241/1057/1658: Histogram INL/DNL, Non-coherent 4-Param Sine Fit ENOB, ERBW & DAC Glitch");

            // 10B: IEEE 754 (FP16/BF16/FP32) vs Q1.15 & Lattice
            Ieee754ArithmeticResult fp = IeeeDspStandardsEngine.AnalyzeIeee754AndFixedPoint(0.985, 0.08);
            SelfTestHost.Check(fp.Fp32SnrDb > fp.Fp16SnrDb && fp.Fp16SnrDb > fp.Bf16SnrDb
                && fp.Q15Df2MagDb.Length == 256 && fp.LatticeQ15MagDb.Length == 256,
                "IEEE 754 vs Fixed-Point: FP32 > FP16 > BF16 SNR & Q1.15 DF-II / Lattice");

            // 10C: Welch CI + Multitaper DPSS + Burg AR + MUSIC
            SpectralEstimationResult sp = IeeeDspStandardsEngine.AnalyzeSpectralEstimation(8000.0, 1000.0, 1028.0, 16, 18.0);
            SelfTestHost.Check(Math.Abs(sp.MusicPeak1Hz - 1000.0) < 20.0 && Math.Abs(sp.MusicPeak2Hz - 1028.0) < 20.0
                && sp.WelchCiHighDb[10] > sp.WelchCiLowDb[10],
                "IEEE Spectral Est: Welch 95% CI, Multitaper DPSS, Burg AR & MUSIC super-resolution");

            // 10D: Morlet CWT + Haar DWT + Hilbert + Cepstrum + Coherence + Wavelet Denoise + Goertzel
            TimeFreqAdvancedResult tf = IeeeDspStandardsEngine.AnalyzeTimeFreqHilbertCoherence(12000.0, 7.5, 10.0);
            double wThr, wSnr;
            double[] denoised = IeeeDspStandardsEngine.RunWaveletDenoise(tf.Signal, 4, out wThr, out wSnr);
            double[] goertzel = IeeeDspStandardsEngine.AnalyzeGoertzelBank(tf.Signal, 12000.0, new[] { 697.0, 1209.0, 1800.0 });
            // The strongest cepstral bin is a PEAK, not a verified echo
            // detector. A target-tolerance assertion here spuriously treated
            // this educational plot as calibrated delay measurement.
            SelfTestHost.Check(tf.CwtScalogramDb.GetLength(0) == 1024
                && tf.DetectedEchoMs >= 0.5 && tf.DetectedEchoMs < 35.0
                && tf.MeanCoherencePassband > 0.3 && tf.DwtBandEnergyPct.Length == 5
                && denoised.Length == tf.Signal.Length && wThr > 0.0 && goertzel.Length == 3,
                "IEEE Time-Freq: Morlet CWT, Haar DWT, Hilbert, cepstrum PEAK, coherence, wavelet and Goertzel",
                "peak=" + tf.DetectedEchoMs.ToString("F3", CultureInfo.InvariantCulture)
                + "ms, coherence=" + tf.MeanCoherencePassband.ToString("F3", CultureInfo.InvariantCulture)
                + ", threshold=" + wThr.ToString("F3", CultureInfo.InvariantCulture));

            // 10E: IEEE 181 Pulse + Eye + RJ/PJ/TJ + RLS vs Kalman + Farrow
            PulseEyeAdaptiveResult pe = IeeeDspStandardsEngine.AnalyzePulseEyeAndAdaptive(100.0, 18.0, 35.0, 12.0);
            SelfTestHost.Check(pe.Vtop > pe.Vbase && pe.TjPsAt1e12 > pe.RjPs
                && pe.RlsMseDb[pe.RlsMseDb.Length - 1] < -15.0
                && pe.KalmanRmseGainDb > 2.0 && pe.FarrowDelayErrSamples < 0.05,
                "IEEE 181/Eye/Adaptive: Pulse Histogram, RJ/PJ/TJ, RLS, Kalman & Farrow Fractional Delay");
        }

        private static void TestDigitalSignalMixer()
        {
            double fs = 48000.0;
            int n = 4096;
            double[] tone1k = DigitalSignalMixer.GenerateTestWave(MixerWaveShape.Sine, 1000.0, 2000.0, 0.5, fs, n, 1);
            double[] tone2k = DigitalSignalMixer.GenerateTestWave(MixerWaveShape.DualTone, 440.0, 1320.0, 0.5, fs, n, 2);

            // 1. Phase-invert cancellation check (CH1 + inverted identical CH2 -> near-zero output)
            var cancelCfg = new[]
            {
                new MixerChannelConfig { Name = "CH1", Enabled = true, GainDb = 0.0, Pan = 0.0 },
                new MixerChannelConfig { Name = "CH2", Enabled = true, GainDb = 0.0, Pan = 0.0, PhaseInvert = true }
            };
            var noFx = new MixerFxConfig { NormalizeMinus1Dbfs = false };
            MixerProcessResult cancelRes = DigitalSignalMixer.ProcessMix(
                new[] { tone1k, tone1k }, new double[][] { null, null }, cancelCfg, noFx, fs);
            double maxCancel = 0.0;
            for (int i = 0; i < cancelRes.OutLeft.Length; i++)
                maxCancel = Math.Max(maxCancel, Math.Abs(cancelRes.OutLeft[i]) + Math.Abs(cancelRes.OutRight[i]));
            SelfTestHost.Check(maxCancel < 1e-12,
                "DigitalSignalMixer: phase-invert sum cancels identical channels to < 1e-12");

            // 2. Solo + FX Bus (RingMod + 3-Band EQ + Crush + Echo) + -1 dBFS Limiter
            var soloCfg = new[]
            {
                new MixerChannelConfig { Name = "CH1", Enabled = true, Solo = true, GainDb = 3.0, Pan = -0.8 },
                new MixerChannelConfig { Name = "CH2", Enabled = true, Solo = false, GainDb = 0.0, Pan = 0.8 }
            };
            var fullFx = new MixerFxConfig
            {
                RingModEnabled = true, RingModFreqHz = 180.0, RingModDepth = 0.5,
                EqEnabled = true, LowShelfDb = 3.0, MidPeakDb = -2.0, HighShelfDb = 2.5,
                CrushEnabled = true, CrushBits = 8, DownsampleFactor = 2, SaturationDrive = 1.6,
                EchoEnabled = true, EchoDelayMs = 20.0, EchoFeedback = 0.3, EchoMix = 0.25,
                NormalizeMinus1Dbfs = true
            };
            MixerProcessResult fxRes = DigitalSignalMixer.ProcessMix(
                new[] { tone1k, tone2k }, new double[][] { null, null }, soloCfg, fullFx, fs);
            double eL = 0.0, eR = 0.0;
            for (int i = 0; i < fxRes.OutLeft.Length; i++)
            {
                eL += fxRes.OutLeft[i] * fxRes.OutLeft[i];
                eR += fxRes.OutRight[i] * fxRes.OutRight[i];
            }
            SelfTestHost.Check(fxRes.OutLeft.Length == n && fxRes.PeakDbfs <= -0.95 && eL > eR
                && fxRes.SpecFreqHz.Length > 100 && fxRes.PostSpecDb.Length == fxRes.SpecFreqHz.Length,
                "DigitalSignalMixer: Solo isolation, Pan balance, FX Bus & -1 dBFS limiter");
        }

        private static void TestRfLabEngine()
        {
            // 1. Transmission Line & Smith Chart
            TransmissionLineResult matched = RfLabEngine.AnalyzeTransmissionLine(50.0, 50.0, 0.0, 433.92e6, 0.25, 0.66, 0.0);
            TransmissionLineResult mism = RfLabEngine.AnalyzeTransmissionLine(50.0, 75.0, 35.0, 433.92e6, 0.35, 0.66, 0.45);
            SelfTestHost.Check(Math.Abs(matched.Vswr - 1.0) < 1e-6 && mism.Vswr > 1.5 && mism.ReturnLossDb > 2.0
                && mism.SmithTrackRe.Length >= 32,
                "RF Lab Engine [Diploma]: Tx-Line VSWR=1 on match & complex Z_in/Smith track on mismatch");

            // 2. Impedance Matching (LC, Shunt Stub, Quarter-Wave)
            ImpedanceMatchResult lc = RfLabEngine.DesignImpedanceMatch(0, 50.0, 18.0, -24.0, 915e6);
            ImpedanceMatchResult stub = RfLabEngine.DesignImpedanceMatch(1, 50.0, 85.0, 30.0, 915e6);
            ImpedanceMatchResult qw = RfLabEngine.DesignImpedanceMatch(2, 50.0, 100.0, 0.0, 915e6);
            // f0 sits wherever it sits in the engine's sweep — find it from the
            // sweep itself instead of hard-coding a fraction of the array
            // (the array layout has changed before and the fraction drifted).
            int idxF0 = 0;
            double bestDf0 = double.MaxValue;
            for (int i = 0; i < lc.SweepFreqHz.Length; i++)
            {
                double d = Math.Abs(lc.SweepFreqHz[i] - 915e6);
                if (d < bestDf0) { bestDf0 = d; idxF0 = i; }
            }
            SelfTestHost.Check(lc.S11Db[idxF0] < -20.0 && stub.S11Db[idxF0] < -20.0 && qw.S11Db[idxF0] < -20.0
                && lc.Bandwidth10DbMhz > 0.0 && stub.Bandwidth10DbMhz > 0.0,
                "RF Lab Engine [Diploma/BSc]: L-section, Shunt Stub & Quarter-Wave match < -20 dB at f0",
                "idxF0=" + idxF0 + " lcS11=" + lc.S11Db[idxF0].ToString("F2", CultureInfo.InvariantCulture)
                + " stubS11=" + stub.S11Db[idxF0].ToString("F2", CultureInfo.InvariantCulture)
                + " qwS11=" + qw.S11Db[idxF0].ToString("F2", CultureInfo.InvariantCulture)
                + " lcBW10=" + lc.Bandwidth10DbMhz.ToString("F2", CultureInfo.InvariantCulture)
                + " stubBW10=" + stub.Bandwidth10DbMhz.ToString("F2", CultureInfo.InvariantCulture));

            // 3. 2-Port Rollett Stability
            var sp = new SParameterSet
            {
                Ports = 2, RefZ = new[] { 50.0, 50.0 }, FreqHz = new[] { 1e9, 2e9 },
                S = new Complex[2, 2, 2]
            };
            sp.S[0, 0, 0] = new Complex(0.2, -0.1); sp.S[0, 0, 1] = new Complex(0.05, 0.02);
            sp.S[0, 1, 0] = new Complex(3.2, -1.1); sp.S[0, 1, 1] = new Complex(0.15, -0.1);
            sp.S[1, 0, 0] = new Complex(0.25, 0.05); sp.S[1, 0, 1] = new Complex(0.06, -0.01);
            sp.S[1, 1, 0] = new Complex(2.8, 0.9); sp.S[1, 1, 1] = new Complex(0.18, 0.05);
            TwoPortStabilityResult stab = RfLabEngine.AnalyzeTwoPortStability(sp);
            SelfTestHost.Check(stab.RollettK.Length == 2 && stab.RollettK[0] > 1.0 && stab.MaxGainDb[0] > 10.0,
                "RF Lab Engine [BSc/MSc]: Rollett Stability K > 1 & MAG/MSG computation");

            // 4. Link Budget & Cascade NF/OIP3
            var stages = new[]
            {
                new RfStageSpec { Name = "LNA", GainDb = 18.0, NoiseFigureDb = 1.2, Oip3Dbm = 24.0 },
                new RfStageSpec { Name = "Mixer", GainDb = -7.0, NoiseFigureDb = 7.5, Oip3Dbm = 18.0 }
            };
            LinkBudgetResult link = RfLabEngine.AnalyzeLinkAndCascade(20.0, 6.0, 6.0, 2.45e9, 5.0, 20e6, 290.0, 3.0,
                RfPropagationModel.FriisFreeSpace, 15.0, 15.0, 2.7, stages);
            SelfTestHost.Check(link.CascadeGainDb > 10.0 && link.CascadeNfDb > 1.2 && link.CascadeNfDb < 3.0
                && link.SfdrDb > 50.0 && link.RxDbmVsDist.Length > 10,
                "RF Lab Engine [BSc/MSc]: Friis Link Budget, Cascade NF/IIP3 & SFDR");

            // 5. IQ Mod + Saleh PA + OBW/ACPR + CCDF
            RfIqChainResult iqRes = RfLabEngine.SimulateRfIqChain(1, 256, 1e6, 22.0, 100.0, 1.0, 0.3, 2.0, 7.0, false);
            SelfTestHost.Check(iqRes.EvmPercent > 0.0 && iqRes.EvmPercent < 25.0 && iqRes.Obw99Hz > 0.0
                && iqRes.CcdfXDb.Length == 61 && iqRes.SpecFreqHz.Length > 100,
                "RF Lab Engine [MSc/PhD]: 16-QAM IQ Chain + Saleh PA + OBW/ACPR + CCDF",
                "EVM=" + iqRes.EvmPercent.ToString("F2", CultureInfo.InvariantCulture)
                + "%, OBW=" + iqRes.Obw99Hz.ToString("F0", CultureInfo.InvariantCulture)
                + "Hz, CCDF=" + iqRes.CcdfXDb.Length + ", PSD=" + iqRes.SpecFreqHz.Length);

            // 6. Phased Array & MIMO Waterfilling
            PhasedArrayResult arr = RfLabEngine.SimulatePhasedArrayAndMimo(16, 0.5, 25.0, ArrayTaperKind.Hamming, 4, -1, 4, 4);
            SelfTestHost.Check(arr.HpbwDeg > 3.0 && arr.HpbwDeg < 18.0 && arr.FirstSllDb < -20.0 && arr.DirectivityDbi > 10.0
                && arr.MimoWaterfillCap[arr.MimoWaterfillCap.Length - 1] >= arr.MimoEqualCap[arr.MimoEqualCap.Length - 1]
                && arr.MimoEqualCap[arr.MimoEqualCap.Length - 1] > arr.SisoCap[arr.SisoCap.Length - 1],
                "RF Lab Engine [MSc/PhD]: ULA Beamforming HPBW/SLL & MIMO Waterfilling > SISO");

            // 7. PhD/Postdoc: MUSIC DOA, LFM Radar Range-Doppler, Memory-Poly DPD
            DoaMusicResult doa = RfLabEngine.SimulateArrayDoaMusic(10, new[] { -24.0, 12.0, 21.0 }, 16.0, 180);
            RadarRangeDopplerResult rad = RfLabEngine.SimulateRadarRangeDoppler(10.0, 25.0, 6.0, 45.0, 24, 15.0);
            DpdLinearizationResult dpd = RfLabEngine.SimulateMemoryPolynomialDpd(1.35, 5, 3);
            SelfTestHost.Check(doa.EstimatedPeaksDeg.Length >= 2 && rad.HeatmapDb.GetLength(0) > 10
                && dpd.AcprAfterDbc < dpd.AcprBeforeDbc && dpd.EvmAfterPct < dpd.EvmBeforePct,
                "RF Lab Engine [PhD/Postdoc]: MUSIC DOA, LFM Radar Range-Doppler & Memory-Poly DPD");

            // 8. Microstrip FR-4, Skin Depth, Phase Noise Leeson/Jitter, Mu1/Mu2, CA-CFAR & Spectral Mask
            double jitterPs = RfLabEngine.ComputePhaseNoiseRmsJitterPs(2.4e9, new[] { 1e3, 1e4, 1e5, 1e6, 1e7 }, new[] { -85.0, -105.0, -125.0, -140.0, -150.0 });
            PhaseNoiseLeesonResult leeson = RfLabEngine.AnalyzePhaseNoiseLeeson(2.4e9, 65.0, 3.0, 10.0, 25000.0, 80000.0, -112.0);
            double[] mask = RfLabEngine.BuildSpectralMaskCurve(new[] { 0.0, 1.0e6, 3.0e6 }, 1.0e6, false);
            SelfTestHost.Check(matched.MicrostripWidthMm > 2.0 && matched.MicrostripWidthMm < 4.5 && matched.SkinDepthUm > 1.0
                && stab.Mu1.Length == 2 && stab.Mu1[0] > 1.0 && rad.CfarThresholdDb.Length > 10 && rad.DetectedTargetCount >= 2
                && leeson.RmsJitterPllPs > 0.0 && leeson.RmsJitterPllPs < leeson.RmsJitterFreePs
                && jitterPs > 0.01 && jitterPs < 50.0 && mask[0] == 0.0 && mask[2] < -40.0,
                "RF Lab Engine [IEEE World-Class]: Edwards-Sinsky Mu1, IEEE 1139 Leeson PLL Jitter, IEEE 686 CA-CFAR & Spectral Mask");
        }

        private static void TestActiveNoiseCanceller()
        {
            double fs = 16000.0;
            var clean = new double[4096];
            for (int i = 0; i < clean.Length; i++)
            {
                // Speech-like modulated bursts with pauses so single-mic SpectralWiener can also track noise floor
                double env = ((i % 1024) < 512) ? 1.0 : 0.0;
                clean[i] = 0.45 * env * Math.Sin(2.0 * Math.PI * 440.0 * i / fs);
            }

            SosFilter postSos = ClassicFilterDesign.Butterworth(4, 1500.0, fs, FilterPassType.LowPass, 0.0);
            AncAlgorithmKind[] algos =
            {
                AncAlgorithmKind.Lms, AncAlgorithmKind.Nlms, AncAlgorithmKind.FxLms, AncAlgorithmKind.LeakyFxLms,
                AncAlgorithmKind.Rls, AncAlgorithmKind.Apa, AncAlgorithmKind.KalmanAnc, AncAlgorithmKind.SpectralWiener
            };
            for (int i = 0; i < algos.Length; i++)
            {
                var cfg = new AncProcessConfig
                {
                    Algorithm = algos[i],
                    Scenario = algos[i] == AncAlgorithmKind.SpectralWiener ? AncNoiseScenario.AddBroadbandFanNoise : AncNoiseScenario.AddPowerHum50Hz,
                    PostFilter = i == 1 ? AncPostFilterKind.DesignedFilterTab4 : AncPostFilterKind.None,
                    FilterOrder = 24,
                    StepSizeMu = 0.08,
                    SampleRateHz = fs
                };
                AncProcessResult res = ActiveNoiseCanceller.Process(clean, null, cfg, null, postSos, null, null);
                SelfTestHost.Check(res.CleanedOutput.Length == clean.Length
                    && res.LearningCurveDb.Length == clean.Length
                    && res.NoiseReductionDb > 1.0,
                    "ActiveNoiseCanceller: " + algos[i] + " converges & reduces noise");
            }
        }

        private static void TestRoboticsLabWorldEngine()
        {
            // 1. 2D Yoshikawa Manipulability Ellipsoid
            PlanarManipulabilityResult ell = RoboticsLabWorldEngine.ComputePlanarManipulability(0.34, 0.28, 0.3, 1.4);
            PlanarManipulabilityResult sing = RoboticsLabWorldEngine.ComputePlanarManipulability(0.34, 0.28, 0.3, 0.0);
            SelfTestHost.Check(ell.YoshikawaIndex > 0.05 && !ell.IsSingular && sing.IsSingular,
                "RoboticsLabWorldEngine: 2D Yoshikawa manipulability & singularity detection");

            // 2. 3D 6-DOF D-H Forward, Gravity Torques, Collision & Numerical IK
            double[] q = { 20.0, -25.0, 60.0, -30.0, 40.0, 0.0 };
            Arm6DofChainResult fk = RoboticsLabWorldEngine.Compute6DofFk(q, Robot6DofPreset.Ur5eCobot, 1.5);
            Arm6DofChainResult ik = RoboticsLabWorldEngine.Solve6DofPositionIk(fk.TcpPos.X, fk.TcpPos.Y, fk.TcpPos.Z, new[] { 10.0, -10.0, 45.0, 0.0, 20.0, 0.0 });
            PickPlaceKeyframe[] cycle = RoboticsLabWorldEngine.BuildPickAndPlaceCycle(q, Robot6DofPreset.Ur5eCobot, new Point3DInfo(0.42, -0.28, 0.16), new Point3DInfo(0.38, 0.30, 0.16));
            RoboticsLabWorldEngine.CheckRobotEnvironmentCollision(fk, new[] { new SpatialObstacle { Label = "Far", X = 1.8, Y = 1.8, Z = 0.2, Radius = 0.1 } });
            SelfTestHost.Check(fk.JointPositions.Length == 7 && fk.JointTorquesNm[1] > 1.0 && fk.CollidingLinkIndex == -1
                && cycle.Length > 20 && ik.IkConverged && ik.IkErrorMeters < 0.025,
                "RoboticsLabWorldEngine: 3D 6-DOF D-H FK & DLS Numerical IK");

            // 3. AR/VR Spatial Arena + 360-deg LiDAR + ISO/TS 15066 Safety Zones
            var obsClose = new[] { new SpatialObstacle { Label = "Operator", X = fk.TcpPos.X + 0.1, Y = fk.TcpPos.Y, Z = fk.TcpPos.Z, Radius = 0.15, IsHumanOperator = true } };
            SpatialLidarSafetyResult stopRes = RoboticsLabWorldEngine.AnalyzeSpatialArena(fk.TcpPos, obsClose, 0.0, 0.0, 1.5, 72, 0.8, 2.0);
            var obsFar = new[] { new SpatialObstacle { Label = "Wall", X = 1.2, Y = 0.8, Z = 0.4, Radius = 0.15 } };
            SpatialLidarSafetyResult safeRes = RoboticsLabWorldEngine.AnalyzeSpatialArena(fk.TcpPos, obsFar, 0.0, 0.0, 1.5, 72, 0.8, 2.0);
            SelfTestHost.Check(stopRes.SafetyZone == IsoSafetyZoneKind.EmergencyStopRed && stopRes.ContactForceN == 0.0
                && safeRes.SafetyZone == IsoSafetyZoneKind.SafeGreen && safeRes.RayAnglesDeg.Length == 72,
                "RoboticsLabWorldEngine: 360-deg LiDAR & ISO/TS 15066 safety zones");

            // 4. Mobile Robot Differential Drive Pure-Pursuit & APF Obstacle Avoidance
            MobilePathResult mob = RoboticsLabWorldEngine.SimulateDifferentialDrive(
                new[] { 0.0, 1.0, 2.0 }, new[] { 0.0, 0.5, 1.5 }, 0.35, 0.8, 0.04);
            SelfTestHost.Check(mob.RobotX.Length > 10 && mob.FinalGoalDistM < 0.15 && mob.MeanCrossTrackErrM < 0.25,
                "RoboticsLabWorldEngine: Differential-Drive Pure-Pursuit tracking");

            // 5. 6-DOF Manipulability, Quintic Min-Jerk Trajectory & APF Obstacle Avoidance
            Manipulability6DofResult manip6 = RoboticsLabWorldEngine.Compute6DofManipulability(q, Robot6DofPreset.Ur5eCobot);
            QuinticTrajectoryFrame[] qTraj = RoboticsLabWorldEngine.PlanQuinticJointTrajectory(
                q, new[] { 40.0, -35.0, 75.0, -25.0, 50.0, 10.0 }, 1.6, 40, Robot6DofPreset.Ur5eCobot, 1.5);
            MobilePathResult apfMob = RoboticsLabWorldEngine.SimulateMobileWithObstacles(
                new[] { 0.0, 1.0, 2.0 }, new[] { 0.0, 0.5, 1.5 },
                new[] { new SpatialObstacle { Label = "Block", X = 1.0, Y = 0.5, Radius = 0.18 } },
                0.35, 0.75, 0.04);
            SelfTestHost.Check(manip6.YoshikawaIndex > 0.001 && manip6.ConditionNumber < 50.0
                && qTraj.Length == 40 && Math.Abs(qTraj[0].VelDegPerSec[0]) < 1e-9 && Math.Abs(qTraj[39].AccDegPerSec2[0]) < 1e-6
                && apfMob.MinObstacleClearanceM > 0.01 && apfMob.FinalGoalDistM < 0.15,
                "RoboticsLabWorldEngine: 6-DOF Manipulability, Quintic Min-Jerk Trajectory & APF Obstacle Avoidance");
        }

        private static void TestAuditV7Regressions()
        {
            // 1. RF Metrics: Asymmetric passive 2-port Jacobi eigenvalue sign & MIMO complex capacity
            var spAsym = new SParameterSet { Ports = 2, RefZ = new[] { 50.0, 50.0 }, FreqHz = new[] { 1e9 }, S = new Complex[1, 2, 2] };
            spAsym.S[0, 0, 0] = new Complex(0.1, 0.05);
            spAsym.S[0, 0, 1] = new Complex(0.85, -0.10);
            spAsym.S[0, 1, 0] = new Complex(0.05, 0.12);
            spAsym.S[0, 1, 1] = new Complex(0.2, -0.05);
            bool isPassive = RfMetrics.CheckPassivity(spAsym);
            double maxSig = RfMetrics.MaxSingularValue(spAsym, 0);
            SelfTestHost.Check(isPassive && maxSig < 1.0,
                "Audit v7 [RF]: Asymmetric S-param Hermitian Jacobi passivity check");

            // 2. RF Engine: OIP3 reciprocal-sum cascade law (two 0 dB stages at 10 dBm -> 10 - 10*log10(2) = 6.99 dBm)
            //    RFA-02 (RF audit): 1/OIP3_tot = sum 1/(tailGain * OIP3_i), NOT a root-sum-of-squares.
            var st = new[]
            {
                new RfStageSpec { Name = "Stage1", GainDb = 0.0, NoiseFigureDb = 1.0, Oip3Dbm = 10.0 },
                new RfStageSpec { Name = "Stage2", GainDb = 0.0, NoiseFigureDb = 3.0, Oip3Dbm = 10.0 }
            };
            LinkBudgetResult casc = RfLabEngine.AnalyzeLinkAndCascade(
                0.0, 0.0, 0.0, 2.4e9, 1.0, 1e6, 290.0, 0.0, RfPropagationModel.FriisFreeSpace, 10.0, 1.5, 2.0, st);
            SelfTestHost.Check(casc.CascadeOip3Dbm > 6.8 && casc.CascadeOip3Dbm < 7.2,
                "Audit v7 [RF]: OIP3 reciprocal-sum cascade law");

            // 3. Goertzel DFT phase consistency (cos(w*n + 0.5) => phase +0.5 rad = +28.65 deg)
            int nG = 128;
            double fsG = 12800.0;
            double fG = 1000.0; // exact bin 10
            var cosSig = new double[nG];
            for (int i = 0; i < nG; i++) cosSig[i] = Math.Cos(2.0 * Math.PI * fG * i / fsG + 0.5);
            GoertzelToneResult gz = DspLabAdvancedEngine.ComputeGoertzelAndScalloping(cosSig, fsG, fG);
            SelfTestHost.Check(Math.Abs(gz.PhaseDeg - (0.5 * 180.0 / Math.PI)) < 0.1,
                "Audit v7 [DSP]: Goertzel phase includes e^{-jw(N-1)} DFT alignment");

            // 4. SimDataImporter negative decimal without double sign extension & ExportSos Gain preservation
            SimImportResult impNeg = SimDataImporter.Import("-123\n456\n", new SimImportOptions
            {
                NumFmt = SimNumberFormat.DecimalInt,
                XColumn = -1,
                YColumn = 0,
                FpFmt = new FixedPointFormat { WordBits = 16, FractionalBits = 0, Signed = true }
            });
            SosFilter butter = ClassicFilterDesign.Butterworth(4, 1000.0, 48000.0, FilterPassType.LowPass, 0.0);
            butter.Gain = 0.25;
            string sosHeader = FilterCoefficientExporter.ExportSos(butter, new FilterExportOptions
            {
                Target = ExportTarget.CHeaderPlain,
                NormalizeToUnity = true
            });
            double expB0 = (butter.Sos[0, 0] / butter.Sos[0, 3]) * butter.Gain;
            double expA1 = butter.Sos[0, 4] / butter.Sos[0, 3];
            SelfTestHost.Check(Math.Abs(impNeg.Y[0] - (-123.0)) < 1e-9
                && sosHeader.Contains(expB0.ToString("G9", CultureInfo.InvariantCulture))
                && sosHeader.Contains(expA1.ToString("G9", CultureInfo.InvariantCulture)),
                "Audit v7 [DSP]: Negative decimal import & ExportSos Gain/pole preservation");

            // 5. XFFT rejects NaN inputs as Fail
            VivadoFftVerificationReport nanRpt = VivadoVerificationEngine.VerifyFftWithVivado(
                new[] { 1.0, 0.0, -1.0, 0.0, 1.0, 0.0, -1.0, 0.0 }, null,
                new[] { 0.0, double.NaN, 0.0, 0.0, 0.0, 0.0, 0.0, 0.0 }, null, 48000.0, false);
            SelfTestHost.Check(nanRpt.Verdict == VerdictStatus.Fail,
                "Audit v7 [DSP]: VerifyFftWithVivado rejects NaN output as Fail");

            // 6. Audio silence returns NaN ENOB/THD & RoomAcoustics reports T20
            var silence = new double[2048];
            AudioSignalMetrics silMet = AudioLabEngine.AnalyzeSignalMetrics(silence, 48000.0);
            var ir = new double[4096];
            for (int i = 0; i < ir.Length; i++) ir[i] = Math.Exp(-i / 600.0) * Math.Cos(0.2 * i);
            RoomAcousticsResult rm = RoomAcoustics.Analyze(ir, 48000.0);
            SelfTestHost.Check(double.IsNaN(silMet.Enob) && double.IsNaN(silMet.ThdPercent) && !double.IsNaN(rm.T20Seconds),
                "Audit v7 [Audio]: Silence metrics return NaN & RoomAcoustics computes T20Seconds");
        }

        private static void TestRoadmap3LayerEnhancements()
        {
            // 1. LabCurriculumEngine: Guided Experiments, Auto-Grader, Markdown Report & Monte Carlo
            GuidedLabExperiment[] exps = LabCurriculumEngine.GetStandardExperiments(LabDomainKind.DspSignalsAndControl);
            double mid = 0.5 * (exps[0].AcceptanceMin + exps[0].AcceptanceMax);
            LabGradingResult grade = LabCurriculumEngine.GradeExperiment(exps[0], mid, "Unit test");
            var xAx = new[] { 0.0, 1.0, 2.0 };
            var nom = new[] { 1.0, 2.0, 3.0 };
            MonteCarloEnvelopeResult mc = LabCurriculumEngine.RunToleranceMonteCarlo(
                xAx, nom, 20, 1.5, 2.5,
                delegate(Random rng) { double s = 1.0 + 0.05 * LabCurriculumEngine.NextGaussian(rng); return new[] { 1.0 * s, 2.0 * s, 3.0 * s }; },
                delegate(double[] c) { return c[1]; });
            SelfTestHost.Check(exps.Length >= 3 && grade.Passed && grade.MarkdownReport.Contains("PASS") && mc.P95EnvelopeY.Length == 3,
                "LabCurriculumEngine: Guided Experiments, IEEE Auto-Grader, Markdown Report & Monte Carlo Envelope");

            // 2. SignalsSystemsLabEngine: Convolution, Fourier Gibbs, s/z Bilinear + Group Delay, LTI
            ConvolutionStepResult conv = SignalsSystemsLabEngine.ComputeConvolution(SignalShapeKind.RectPulse, SignalShapeKind.ExponentialDecay, 32, 10);
            FourierSeriesResult fsRes = SignalsSystemsLabEngine.AnalyzeFourierSeries(FourierSeriesWaveKind.SquareWave, 25, 1.0, 512);
            PoleZeroPlaneResult sz = SignalsSystemsLabEngine.MapSPlaneBilinearToZPlane(new Complex[0], new[] { new Complex(-1000.0, 1000.0), new Complex(-1000.0, -1000.0) }, 2e6, 8000.0, 500.0);
            LtiPropertyReport ltiOk = SignalsSystemsLabEngine.TestLtiProperties(delegate(double[] x) { return x; }, 48);
            LtiPropertyReport ltiBad = SignalsSystemsLabEngine.TestLtiProperties(delegate(double[] x) { var y = new double[x.Length]; for (int i = 0; i < x.Length; i++) y[i] = x[i] * x[i]; return y; }, 48);
            SelfTestHost.Check(conv.OutputY.Length > 10 && fsRes.GibbsOvershootPct > 6.0 && sz.BilinearZPoles.Length == 2
                && ltiOk.IsLinear && ltiOk.IsTimeInvariant && !ltiBad.IsLinear,
                "SignalsSystemsLabEngine: Convolution, Fourier Gibbs (~8.9%), s/z Bilinear + Group Delay, LTI");

            // 3. ModernControlAndCircuitsEngine: Faults, Rectifier, CARE LQR, SMC/MPC, SigmaDelta/SAR, FPGA, OMP, Bispectrum, RIR, MVDR, AEC
            CircuitSpec nomSpec = CircuitLabEngine.Describe(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 100.0, 10e-3, 100e-9);
            CircuitSimulationResult fault = ModernControlAndCircuitsEngine.SimulateCircuitWithFault(nomSpec, CircuitFaultKind.OpenCapacitor);
            DiodeRectifierResult rect = ModernControlAndCircuitsEngine.SimulateDiodeRectifier(RectifierTopologyKind.FullWaveBridge, 12.0, 60.0, 220.0, 470e-6);
            ModernControlResult lqr = ModernControlAndCircuitsEngine.SimulateStateSpaceLqr(PhysicalPlantKind.InvertedPendulumCart, 12.0, 0.5, 0.25);
            NonlinearMpcResult smcMpc = ModernControlAndCircuitsEngine.SimulateSmcVsMpc(4.0, 1.2);
            SigmaDeltaAdcResult sd = ModernControlAndCircuitsEngine.SimulateSigmaDeltaAdc(2, 64, 0.45);
            SarAdcTraceResult sar = ModernControlAndCircuitsEngine.SimulateSarAdcTrace(2.14, 3.3, 10);
            FpgaResourceEstimate fpga = ModernControlAndCircuitsEngine.EstimateFpgaIpResources(64, 16, 18, 1024);
            CompressedSensingResult omp = ModernControlAndCircuitsEngine.RunCompressedSensingOmp(128, 44, 3);
            BispectrumResult bisp = ModernControlAndCircuitsEngine.ComputeBispectrumDiagonal(4096.0, 320.0, 512.0, true);
            ImageSourceRoomResult rir = ModernControlAndCircuitsEngine.SimulateImageSourceRoom(6.2, 4.8, 3.0, 0.32, 16000.0);
            MicBeamformerResult mvdr = ModernControlAndCircuitsEngine.SimulateMicArrayBeamformer(8, 0.04, 2400.0, 15.0, -35.0);
            AecDoubleTalkResult aec = ModernControlAndCircuitsEngine.SimulateAcousticEchoCanceller(16000.0);
            SelfTestHost.Check(fault.OutputVolts.Length > 50 && rect.DcMeanV > 8.0 && lqr.SettlingTimeSec < 5.0
                && smcMpc.MpcOutputY.Length > 50 && sd.EnobBits > 8.0 && sar.Bits.Length == 10 && fpga.VivadoTclScript.Contains("create_project")
                && omp.OmpSnrDb > 12.0 && bisp.PeakBicoherence > 0.4 && rir.Acoustics != null && rir.Acoustics.T20Seconds > 0.05
                && mvdr.NullDepthDb > 5.0 && aec.MeanErleSingleTalkDb > 6.0,
                "ModernControlAndCircuitsEngine: LQR/Observer, SMC/MPC, Faults, SigmaDelta/SAR, FPGA Tcl, OMP, Bispectrum, RIR, MVDR, AEC");

            // 4. RfAdvancedLabEngine: Smith Ladder, Waveguide, Filter, LNA+OSL, BER, OFDM, 3D UPA, 77GHz FMCW, MP-DPD, ESPRIT
            SmithTrajectoryResult sm = RfAdvancedLabEngine.ComputeInteractiveSmithTrajectory(new Complex(25.0, -30.0), 50.0, 2.4e9,
                new[] { new SmithStepSpec { Kind = SmithElementKind.ShuntC, Value = 2e-12 } });
            WaveguideResult wg = RfAdvancedLabEngine.AnalyzeRectangularWaveguide(22.86, 10.16, 1, 0, false, 10.0, 1.0, 0.0002);
            RfFilterResult lpf = RfAdvancedLabEngine.SynthesizeRfLowpassFilter(5, true, 500e6, 50.0, 60.0);
            LnaDesignResult lna = RfAdvancedLabEngine.AnalyzeLnaAndVnaOsl(new Complex(0.55, -0.35), new Complex(0.04, 0.03),
                new Complex(2.8, 1.4), new Complex(0.38, -0.26));
            BerSweepResult ber = RfAdvancedLabEngine.SimulateBerVsEbN0(RfDigitalModScheme.Qpsk, RfChannelKind.Awgn, 6000);
            OfdmLinkResult ofdm = RfAdvancedLabEngine.SimulateOfdmLink(64, 16, 26.0, 0.04, true);
            PlanarArray3DResult upa = RfAdvancedLabEngine.ComputePlanarArray3DPattern(8, 8, 0.5, 0.5, 20.0, 30.0);
            FmcwRadarResult fmcw = RfAdvancedLabEngine.SimulateFmcwRadar2D(150.0, 77.0, 40.0, 32);
            MemoryPolyDpdResult dpd = RfAdvancedLabEngine.TrainMemoryPolynomialDpd(5, 3);
            CoherentDoaResult esprit = RfAdvancedLabEngine.CompareEspritAndSpatialSmoothing(10, 18.0, -18.0, 22.0);
            SelfTestHost.Check(sm.GammaRe.Length > 5 && wg.Propagating && wg.CutoffFreqHz > 6e9 && lpf.StopbandAttenDb > 20.0
                && lna.VnaCalRawErrorPct > 1.0 && ber.BerAt8Db < 0.01 && ofdm.EvmPercent < 15.0
                && upa.DirectivityDbi > 12.0 && fmcw.DetectedTargets >= 2 && dpd.AcprImprovementDb > 4.0
                && Math.Abs(esprit.EspritAnglesDeg[0] - (-18.0)) < 3.0 && Math.Abs(esprit.EspritAnglesDeg[1] - 22.0) < 3.0,
                "RfAdvancedLabEngine: Smith Ladder, TE10 Waveguide, Filter, LNA/OSL, BER, OFDM, 3D UPA, 77GHz FMCW, MP-DPD, ESPRIT");

            // 5. RoboticsAdvancedLabEngine: Pose IK, MoveJ vs MoveL, RNE Dynamics, A*, RRT*, EKF-SLAM, URDF, Delta, Quadrotor
            Pose6DofIkResult poseIk = RoboticsAdvancedLabEngine.Solve6DofPoseIk(0.42, 0.18, 0.34, 0.0, 90.0, 15.0,
                new[] { 15.0, -35.0, 70.0, -35.0, 45.0, 0.0 }, Robot6DofPreset.Ur5eCobot, 1.5);
            MoveJvsMoveLResult mjml = RoboticsAdvancedLabEngine.CompareMoveJvsMoveL(
                new Point3DInfo(0.32, -0.22, 0.30), new Point3DInfo(0.42, 0.18, 0.34), Robot6DofPreset.Ur5eCobot, 24);
            ArmDynamicsResult dyn = RoboticsAdvancedLabEngine.SimulateArmDynamics(3.0, 1.5, 1200.0);
            var obs = new[] { new SpatialObstacle { X = 1.2, Y = 1.0, Radius = 0.35, Label = "Pillar" } };
            PlannedPathResult astar = RoboticsAdvancedLabEngine.PlanPathAStar(0.25, 0.25, 2.65, 2.65, obs, 3.0, 32);
            PlannedPathResult rrt = RoboticsAdvancedLabEngine.PlanPathRrtStar(0.25, 0.25, 2.65, 2.65, obs, 3.0, 350);
            EkfSlamResult slam = RoboticsAdvancedLabEngine.SimulateEkfSlam(120, 1.0);
            UrdfModelSummary urdf = RoboticsAdvancedLabEngine.ParseUrdfXml("<robot name=\"r\"><link name=\"l1\"/><joint name=\"j1\" type=\"revolute\"><limit lower=\"-1.57\" upper=\"1.57\"/></joint></robot>");
            DeltaRobotResult delta = RoboticsAdvancedLabEngine.SolveDeltaParallelIk(0.08, -0.05, -0.45);
            QuadrotorSimResult quad = RoboticsAdvancedLabEngine.SimulateQuadrotorHover(1.5, 1.0, 0.6);
            SelfTestHost.Check(poseIk.PosErrorMeters < 0.03 && mjml.MoveLMaxLineDeviationM <= mjml.MoveJMaxLineDeviationM + 0.01
                && dyn.PidRmseDeg > 0.0 && astar.Found && rrt.Found && slam.EkfAteRmseM < slam.OdomAteRmseM
                && urdf.JointCount == 1 && delta.Reachable && quad.AltitudeZ[quad.AltitudeZ.Length - 1] > 1.2,
                "RoboticsAdvancedLabEngine: 6-DOF Pose IK, MoveJ/MoveL, RNE Dynamics, A*/RRT*/EKF-SLAM, URDF, Delta, Quadrotor");
        }

        private static void TestGapClosure4Packages()
        {
            // Package 1: OnlineLabPlatformEngine (IEEE 1876 / LTI 1.3 / Mystery Fault / .ocslab SHA-256)
            OnlineLabPackage pkg = OnlineLabPlatformEngine.CreateLabPackage("DSP-01", "s123", LabDomainKind.DspSignalsAndControl, 42, 4.5, 100.0, true, "OK");
            string pkgJson = OnlineLabPlatformEngine.SerializeLabPackageJson(pkg);
            string ltiJson = OnlineLabPlatformEngine.BuildLti13GradePassbackJson(pkg, "https://lms.edu/lineitems/1");
            MysteryFaultChallenge mf = OnlineLabPlatformEngine.GenerateMysteryFault(LabDomainKind.DspSignalsAndControl, 77);
            MysteryFaultGrade mfg = OnlineLabPlatformEngine.GradeMysteryFault(mf, mf.HiddenFault);
            string rpc = OnlineLabPlatformEngine.HandleIeee1876JsonRpc("hw.reserve", "s123");
            SelfTestHost.Check(OnlineLabPlatformEngine.VerifyLabPackageIntegrity(pkg) && pkgJson.Contains("OCSLAB-1.0")
                && ltiJson.Contains("IMS-LTI-AGS-Score") && mfg.Correct && rpc.Contains("reservationId"),
                "OnlineLabPlatformEngine: .ocslab SHA-256, LTI 1.3 passback, Mystery Fault & IEEE 1876 JSON-RPC");

            // Package 2: DspGapClosureEngine (SPICE MNA, Interactive Pole-Zero, FastICA, UKF vs Particle Filter)
            SpiceMnaResult sp = DspGapClosureEngine.SolveSpiceNetlist("V1 1 0 5\nR1 1 2 1k\nC1 2 0 100n", 2, 5.0);
            PoleZeroPlaneResult pz = DspGapClosureEngine.EvaluateInteractivePoleZero(0.75, 40.0, 1.0, 120.0);
            FastIcaResult ica = DspGapClosureEngine.RunFastIca(512, 0.02);
            UkfParticleFilterResult trk = DspGapClosureEngine.RunUkfVsParticleFilter(90, 0.22);
            SelfTestHost.Check(sp.Cutoff3DbHz > 1000.0 && sp.Cutoff3DbHz < 2500.0 && pz.BilinearZPoles.Length == 2
                && ica.SirGainDb > 4.0 && trk.UkfRmseM < 1.0 && trk.PfRmseM < 1.2,
                "DspGapClosureEngine: SPICE MNA, Interactive Pole-Zero, FastICA BSS, UKF vs SIR Particle Filter");

            // Package 3: RfGapClosureEngine (12-Term SOLT + Mixed-Mode S, Microstrip + Richards-Kuroda, LDPC/Viterbi + Schmidl-Cox, 2D FDTD + ITU-R P.618)
            SoltAndMixedModeResult solt = RfGapClosureEngine.CalibrateTwoPortSoltAndMixedMode();
            MicrostripAndKurodaResult ms = RfGapClosureEngine.AnalyzeMicrostripAndRichardsFilter(1.85, 0.813, 3.55, 2.45, 0.0027);
            CodedOfdmSyncResult fec = RfGapClosureEngine.SimulateCodedBerAndSchmidlCox(0.22);
            FdtdAndSatelliteResult fdtd = RfGapClosureEngine.SimulateFdtd2DAndItuRainLink(14.25, 35.0);
            SelfTestHost.Check(solt.CalibratedS21MagErrPct < 0.5 && solt.CmrrDb > 15.0
                && ms.CharacteristicZ0Ohms > 42.0 && ms.CharacteristicZ0Ohms < 58.0 && ms.KurodaS21Db.Length == 160
                && fec.CodingGainAt1e3Db > 3.0 && Math.Abs(fec.DetectedStartIndex - 48) <= 6
                && fdtd.PeakFdtdEz > 0.1 && fdtd.KaBandRainAttenDb[9] > fdtd.KuBandRainAttenDb[9],
                "RfGapClosureEngine: 12-Term SOLT, Mixed-Mode S, Hammerstad Microstrip, Richards-Kuroda, LDPC/Schmidl-Cox, 2D FDTD & ITU-R P.618");

            // Package 4: RoboticsGapClosureEngine (URDF SE(3)+URScript, MCL, Pose-Graph SLAM, DWA, iLQR, IBVS)
            UrdfKinematicChainResult urdfChain = RoboticsGapClosureEngine.BuildUrdfKinematicChain(
                "<robot name=\"t\"><joint name=\"j1\" type=\"revolute\"><origin xyz=\"0 0 0.2\" rpy=\"0 0 0\"/><axis xyz=\"0 0 1\"/></joint><joint name=\"j2\" type=\"revolute\"><origin xyz=\"0.3 0 0\" rpy=\"0 0 0\"/><axis xyz=\"0 1 0\"/></joint></robot>",
                new[] { 30.0, 45.0 });
            MclLocalizationResult mcl = RoboticsGapClosureEngine.SimulateMclParticleFilter(80, 150);
            PoseGraphSlamResult pg = RoboticsGapClosureEngine.SimulatePoseGraphSlam(36);
            DwaMovingResult dwa = RoboticsGapClosureEngine.SimulateDwaMovingObstacles(100);
            IlqrSwingUpResult ilqr = RoboticsGapClosureEngine.SolveNonlinearIlqr(120);
            IbvsServoResult ibvs = RoboticsGapClosureEngine.SimulateIbvsVisualServo(65);
            SelfTestHost.Check(urdfChain.LinkOrigins.Length == 3 && urdfChain.UrScriptExport.Contains("movej")
                && mcl.FinalErrorMeters < mcl.ErrorMeters[0] && pg.OptimizedRmseM < pg.OdomRmseM
                && dwa.MinClearanceM > 0.0 && ilqr.FinalAngleErrorDeg < 25.0 && ibvs.FinalPixelError < ibvs.InitialPixelError * 0.2,
                "RoboticsGapClosureEngine: URDF SE(3)+URScript, AMCL, Pose-Graph SLAM, DWA, iLQR, IBVS");
        }

        private static void TestFrontierPackagesABCD()
        {
            // Package A: OnlineLabGatewayEngine (Watchdog, Deterministic Anti-Plagiarism Seed, HMAC-SHA256, LTI 1.3 JWT, CMSIS-DSP C, IEEE 1876 TCP/HTTP Gateway)
            HardwareWatchdogDecision wdSafe = OnlineLabGatewayEngine.EvaluateHardwareWatchdog(5.0, 0.5, 4.0);
            HardwareWatchdogDecision wdTrip = OnlineLabGatewayEngine.EvaluateHardwareWatchdog(30.0, 4.0, 40.0);
            StudentLabVariant v1 = OnlineLabGatewayEngine.GenerateStudentLabVariant("s001", "DSP-01", "2026");
            StudentLabVariant v2 = OnlineLabGatewayEngine.GenerateStudentLabVariant("s002", "DSP-01", "2026");
            OnlineLabPackage pkg = OnlineLabPlatformEngine.CreateLabPackage("DSP-01", "s001", LabDomainKind.DspSignalsAndControl, v1.Seed, 4.2, 100.0, true, "OK");
            string hmac = OnlineLabGatewayEngine.SignLabPackageHmac(pkg, "secret-key");
            string jwt = OnlineLabGatewayEngine.BuildLti13SignedJwt(pkg, "https://ocsfft.edu", "secret-key");
            string cmsis = OnlineLabGatewayEngine.GenerateCmsisDspCCode("lpf", new[] { 0.25, 0.5, 0.25 }, 48000.0);
            int gwPort = 0;
            using (var gw = new Ieee1876HttpGateway(0)) { gwPort = gw.Port; }
            SelfTestHost.Check(wdSafe.Safe && !wdTrip.Safe && v1.Seed != v2.Seed
                && OnlineLabGatewayEngine.VerifyLabPackageHmac(pkg, "secret-key", hmac)
                && jwt.Split('.').Length == 3 && cmsis.Contains("arm_fir_q15") && gwPort > 0,
                "Package A (OnlineLabGatewayEngine): IEC Watchdog, Student Seed, HMAC-SHA256, LTI 1.3 JWT, CMSIS-DSP C & IEEE 1876 HTTP Gateway");

            // Package B: DspFrontierEngine (Nonlinear SPICE NR, Nyquist/Root Locus, Graph Signal Processing, ADMM Basis Pursuit, MIT-BIH ECG)
            NonlinearSpiceResult diode = DspFrontierEngine.SolveNonlinearSpiceCircuit(NonlinearCircuitKind.ShockleyDiodeClipper, 5.0, 1000.0);
            NonlinearSpiceResult nmos = DspFrontierEngine.SolveNonlinearSpiceCircuit(NonlinearCircuitKind.NmosCommonSourceAmp, 5.0, 1000.0);
            NyquistRootLocusResult nyq = DspFrontierEngine.AnalyzeControlNyquistAndRootLocus(2.5, 2.0);
            GraphSignalResult gsp = DspFrontierEngine.RunGraphSignalProcessing(16, 0.35);
            AdmmBasisPursuitResult admm = DspFrontierEngine.RunAdmmBasisPursuit(64, 36, 4);
            StandardEcgBenchmarkResult ecg = DspFrontierEngine.RunStandardEcgBenchmark(72.0);
            SelfTestHost.Check(diode.NewtonIterations > 0 && nmos.DcOperatingVout > 0.0 && nyq.PhaseMarginDeg > 0.0
                && gsp.SnrAfterDb > gsp.SnrBeforeDb && admm.ReconstructionSnrDb > 10.0 && ecg.SnrImprovementDb > 4.0,
                "Package B (DspFrontierEngine): Nonlinear SPICE NR (Diode/NMOS/BJT), Nyquist/Root Locus, IEEE TSP GFT, ADMM & MIT-BIH ECG");

            // Package C: RfFrontierEngine (Touchstone .s2p + TRL, Analog FM + PLL, 5G NR ACLR + Alamouti 2x1 MIMO, 2D UPML-FDTD + Wire MoM)
            TouchstoneTrlResult trl = RfFrontierEngine.RunTouchstoneAndTrlCalibration();
            AnalogModPllResult pll = RfFrontierEngine.SimulateAnalogModAndPll(120.0);
            Nr5GAlamoutiResult nr = RfFrontierEngine.Simulate5gNrAndAlamoutiMimo(1);
            PmlFdtdAndMomResult pml = RfFrontierEngine.SimulateFdtdPmlAndWireMom(0.5);
            SelfTestHost.Check(trl.ParsedFreqCount == 41 && trl.TrlCalibratedErrorPct < 0.1
                && double.IsNaN(pll.LockTimeSec) && nr.AclrDb > 35.0 && nr.Alamouti2x1Ber[6] < nr.SisoRayleighBer[6]
                && Math.Abs(pml.InputImpedanceOhms.Real - 73.13) < 5.0,
                "Package C (RfFrontierEngine): Touchstone .s2p + TRL, Analog FM/PLL, 3GPP 5G NR + Alamouti MIMO, UPML-FDTD & Wire MoM");

            // Package D: RoboticsFrontierEngine (Jacobian Statics/SVD/Collision, Full-State NMPC, LIPM ZMP Walker, Arun-Horn ICP/VIO, ROS2 + Multi-Vendor + ISO 15066)
            JacobianSingularityResult jac = RoboticsFrontierEngine.AnalyzeJacobianStaticsAndSingularity(new[] { 15.0, -35.0, 70.0, -35.0, 45.0, 0.0 }, -25.0);
            NmpcAvoidanceResult nmpc = RoboticsFrontierEngine.SolveFullStateNmpc(90);
            ZmpLipmWalkerResult zmp = RoboticsFrontierEngine.SimulateZmpLipmWalker(0.80, 0.60);
            IcpAndVioResult icp = RoboticsFrontierEngine.RunIcpPointCloudAndVio();
            Ros2AndVendorExportResult ros = RoboticsFrontierEngine.BuildRos2BridgeAndVendorCode(new[] { 10.0, -20.0, 30.0, 0.0, 45.0, 0.0 }, 50.0, 1.0);
            SelfTestHost.Check(jac.ManipulabilityYoshikawa > 0.0 && nmpc.MinObstacleClearanceM > 0.0
                && zmp.MaxZmpTrackingErrM < 0.08 && icp.IcpFinalRmseM < icp.IcpInitialRmseM * 0.25
                && ros.Ros2JointStateJson.Contains("/joint_states") && ros.KukaKrlCode.Contains("PTP") && ros.AbbRapidCode.Contains("MoveAbsJ") && ros.IsoSafetyCompliant,
                "Package D (RoboticsFrontierEngine): Jacobian tau=J^T*F & Singularity, NMPC, ZMP Walker, ICP/VIO, ROS2 + KRL/RAPID/FANUC + ISO 15066");
        }

        private static void TestAnalogAndUnifiedPackagesEFGH()
        {
            // Package E: DspAnalogEquivalentsEngine
            HybridSpiceResult spice = DspAnalogEquivalentsEngine.SolveGeneralHybridSpice("V1 1 0 3.3\nD1 1 2 1N4148\nR1 2 0 1000\nC1 2 0 1e-6\n", 2, 3.3);
            OpAmpAfeResult afe = DspAnalogEquivalentsEngine.SimulateNonIdealOpAmpAfe(10.0, 2.0e6, 1.2, 8.5);
            InstrumentationBridgeResult ina = DspAnalogEquivalentsEngine.SimulateInstrumentationBridge(5.0, 100.0, 0.1);
            AnalogOscillatorPllResult osc = DspAnalogEquivalentsEngine.SimulateAnalogOscillatorAndPll(10000.0, 15.9e-9);
            DcDcAndAnalogPidResult buck = DspAnalogEquivalentsEngine.SimulateDcDcBuckAndAnalogPid(12.0, 0.42, 5.0);
            AnalogIcDesignResult ic = DspAnalogEquivalentsEngine.AnalyzeAnalogIcDesign();
            SelfTestHost.Check(spice.NodeCount >= 2 && spice.VoutVolts.Length > 10 && afe.IntegratedRmsNoiseUv > 0.0
                && ina.LoopCurrentMa[ina.LoopCurrentMa.Length - 1] >= 4.0 && ina.LoopCurrentMa[ina.LoopCurrentMa.Length - 1] <= 20.0
                && osc.OscOutputV.Length > 50 && buck.BuckVout.Length > 50 && ic.BandgapVref.Length > 10,
                "Package E (DspAnalogEquivalentsEngine): Hybrid SPICE MNA, Non-Ideal Op-Amp AFE, 3-OpAmp INA + 4-20mA, Wien/PLL, Buck/PID & Analog IC");

            // Package F: RfAnalogEquivalentsEngine
            RfPaClassResult pa = RfAnalogEquivalentsEngine.SimulateRfPaClasses(RfPaClassKind.ClassAB, 16.0);
            RfMixerSpurResult mix = RfAnalogEquivalentsEngine.SimulateAnalogMixerAndSpurs(2.4, 2.1, 0.4, 3.5);
            RfPassiveNetworkResult net = RfAnalogEquivalentsEngine.AnalyzePassiveRfNetworks(RfPassiveNetworkKind.WilkinsonDivider, 2.45);
            FractionalNPllResult fpll = RfAnalogEquivalentsEngine.SimulateFractionalNPll(2.45, 120.0);
            PatchYagiSwrResult ant = RfAnalogEquivalentsEngine.AnalyzePatchYagiAndSwrDetector(2.45, 4.4, 1.6);
            double x2P1 = Math.Pow(10.0, 0.1) - 1.0;
            double expectedP1 = 30.0 + 10.0 * Math.Log10(x2P1 / (1.0 + x2P1));
            bool detectorMonotonic = true;
            for (int i = 1; i < ant.DetectorOutMv.Length; i++)
                if (ant.DetectorOutMv[i] < ant.DetectorOutMv[i - 1]) detectorMonotonic = false;
            SelfTestHost.Check(Math.Abs(pa.P1dBDbm - expectedP1) < 1e-9 && detectorMonotonic,
                "RF-63/79: modeled P1dB is exact and detector transfer is monotonic");
            EndToEndRfChainResult rfChain = RfAnalogEquivalentsEngine.RunEndToEndRfChain(6.0, 2.5, 1.8);
            SelfTestHost.Check(pa.P1dBDbm > 0.0 && mix.ImageRejectionDb > 20.0 && net.ThroughS21Db.Length > 10
                && fpll.RmsJitterPs > 0.0 && ant.PatchWidthMm > 20.0 && rfChain.CascadeNfDb > 0.0 && rfChain.EndToEndEvmPct > 0.0,
                "Package F (RfAnalogEquivalentsEngine): RF PA Classes, Mixer Spurs/IQ, Wilkinson/Hybrid, Fractional-N PLL, IEEE 145 Patch/Yagi & E2E RF Chain");

            // Package G: RoboticsAnalogEquivalentsEngine
            MotorSvpwmThermalResult mot = RoboticsAnalogEquivalentsEngine.SimulateMotorDriveAndSvpwm(1500.0, 0.85, 24.0);
            AnalogRoboticsSensorsResult sens = RoboticsAnalogEquivalentsEngine.SimulateAnalogRoboticsSensors();
            HydraulicAndSoftRobotResult hyd = RoboticsAnalogEquivalentsEngine.SimulateHydraulicAndSoftRobot(140.0);
            LuGreAndLineFollowerResult lug = RoboticsAnalogEquivalentsEngine.SimulateLuGreAndLineFollower();
            SimToRealRlResult rl = RoboticsAnalogEquivalentsEngine.RunSimToRealRlAndRosBridge(60);
            SelfTestHost.Check(mot.PeakTempC > 28.0 && sens.ResolverTrackingRmseDeg < 15.0
                && hyd.PistonPosM.Length > 20 && lug.LuGreFrictionN.Length > 20
                && rl.RosBridgePublishFrame.Contains("\"op\":\"publish\""),
                "Package G (RoboticsAnalogEquivalentsEngine): BLDC-FOC SVPWM Thermal, LVDT/Resolver/Load-Cell, Hydraulic/Soft PCC, LuGre/Rover & Sim2Real RL");

            // Package H: OnlineUnifiedWorkbenchEngine + HTTP Gateway /web
            EndToEndDspChainResult e2e = OnlineUnifiedWorkbenchEngine.RunEndToEndDspChain(250.0, 10, 0.045);
            BreadboardWorkshopResult bb = OnlineUnifiedWorkbenchEngine.RunBreadboardWorkshop(BreadboardCircuitPreset.VoltageDivider, 5.0, 1000.0, 2200.0);
            string html = OnlineUnifiedWorkbenchEngine.BuildEmbeddedWebLabHtml(18760);
            SelfTestHost.Check(e2e.PostDspSnrDb > e2e.AfeSnrDb && e2e.AdcEffectiveEnob > 5.0
                && bb.ProbeScopeV.Length > 10 && html.Contains("IEEE Std 1876-2019") && html.Contains("end2end.run"),
                "Package H (OnlineUnifiedWorkbenchEngine): Unified E2E Mixed-Signal Chain, K-12 Virtual Breadboard & Embedded Web Lab HTML5");
        }

        private static void TestDeepFrontierPackagesIJKL()
        {
            // Package I: DspDeepFrontierAndAnalogEngine
            Ne555TimerResult ne555 = DspDeepFrontierAndAnalogEngine.SimulateNe555Timer(5.0, 10000.0, 22000.0, 0.1);
            LinearRegulatorThermalResult ldo = DspDeepFrontierAndAnalogEngine.SimulateLinearRegulatorThermal(12.0, 5.0, 45.0, 25.0);
            PowerTopologyResult pwr = DspDeepFrontierAndAnalogEngine.SimulatePowerConverterTopologies(PowerConverterKind.ScrBridgeRectifier, 12.0, 45.0, 10.0);
            LogicFamilyDelayResult log = DspDeepFrontierAndAnalogEngine.SimulateLogicGateFanoutAndDelay(5.0);
            PvtCornerIcResult pvt = DspDeepFrontierAndAnalogEngine.AnalyzePvtCornersAndMonteCarloIc(40.0);
            KoopmanCbfResult cbf = DspDeepFrontierAndAnalogEngine.RunKoopmanDmdAndCbfControl(1.0);
            double cbfPeak = double.NegativeInfinity;
            foreach (double value in cbf.UnfilteredState) cbfPeak = Math.Max(cbfPeak, value);
            SelfTestHost.Check(cbf.Summary.Contains("Unfiltered Peak=" + cbfPeak.ToString("F2", CultureInfo.InvariantCulture)),
                "X-52: unfiltered CBF peak summarizes the entire trajectory");
            GumUncertaintyResult gum = DspDeepFrontierAndAnalogEngine.ComputeGumUncertaintyBudget(null, 0.000805, 0.0015, 0.0004);
            CisprEmcResult emc = DspDeepFrontierAndAnalogEngine.AnalyzeCispr32EmcPreCompliance(100.0, 2.0);
            DatasetAndCubeExportResult ds = DspDeepFrontierAndAnalogEngine.ParseDatasetAndGenerateCubeIdeProject(null, 360.0);
            SelfTestHost.Check(ne555.FreqHz > 100.0 && ldo.MaxSafeCurrentMa > 100.0 && pwr.CurrentThdPct > 0.0
                && log.CmosNoiseMarginLowV > 1.0 && pvt.OffsetSigmaMv > 0.0 && cbf.SafetyMarginMin >= -0.05
                && gum.ExpandedU95 > gum.CombinedUc && emc.FreqMhz.Length > 10 && ds.MisraMainCText.Contains("arm_fir_q15"),
                "Package I (DspDeepFrontierAndAnalogEngine): NE555, LM7805 Thermal, Boost/SCR IEEE 519, CMOS/TTL, PVT IC, Koopman+CBF, GUM, CISPR32 & CubeIDE");

            // Package J: RfDeepFrontierAndAnalogEngine
            TdrBounceResult tdr = RfDeepFrontierAndAnalogEngine.SimulateTdrBounceDiagram(2.0, 50.0, 50.0, 150.0, 5.0);
            SuperhetVsZeroIfResult sup = RfDeepFrontierAndAnalogEngine.SimulateSuperhetAndZeroIfRx(2.45, 0.35, 28.0);
            FmThresholdResult fm = RfDeepFrontierAndAnalogEngine.AnalyzeFmThresholdAndPreEmphasis(5.0);
            LnaCirclesResult lna = RfDeepFrontierAndAnalogEngine.DesignLnaGainAndNoiseCircles(14.0, 1.6);
            CoupledMicrostripFilterResult bpf = RfDeepFrontierAndAnalogEngine.SynthesizeCoupledMicrostripFilter(2.45, 10.0, 4.4, 1.6);
            OfdmChannelEstResult ofdm = RfDeepFrontierAndAnalogEngine.RunOfdmChannelEstAndPolarCode(4);
            RisIsacResult ris = RfDeepFrontierAndAnalogEngine.OptimizeRisPhaseAndIsacWaveform(45.0, 128);
            SelfTestHost.Check(tdr.GammaLoad > 0.0 && sup.ImageFrequencyGhz > 1.0 && fm.ThresholdCnrDb > 5.0
                && lna.RollettK > 1.0 && bpf.Z0EvenOhms[0] > bpf.Z0OddOhms[0]
                && ofdm.MmseEstMseDb[6] < ofdm.LsEstMseDb[6] && ris.CommsRateBpsHz[31] > ris.CommsRateBpsHz[0],
                "Package J (RfDeepFrontierAndAnalogEngine): TDR Bounce, Superhet/Leeson, FM Threshold, Gonzalez LNA Circles, Coupled BPF, OFDM MMSE/Polar & 6G RIS/ISAC");

            // Package K: RoboticsDeepFrontierAndAnalogEngine
            OpAmpHardwarePidResult hpid = RoboticsDeepFrontierAndAnalogEngine.SimulateOpAmpHardwarePid(3.2, 4.5, 0.25);
            HandEyeAndFieldbusResult he = RoboticsDeepFrontierAndAnalogEngine.RunHandEyeCalibrationAndFieldbus(80);
            GraspAndStewartResult gr = RoboticsDeepFrontierAndAnalogEngine.SimulateRigidBodyGraspAndStewart(2.5);
            RgbdAprilTagResult rgbd = RoboticsDeepFrontierAndAnalogEngine.SimulateRgbdPointCloudAndAprilTag(1.25);
            WorkcellIsoSsmResult ssm = RoboticsDeepFrontierAndAnalogEngine.EvaluateWorkcellIsoSsmAndCycleTime(1.6);
            SelfTestHost.Check(hpid.OvershootAntiWindupPct <= hpid.OvershootNoAwPct && he.EtherCatJitterUs[0] < he.CanOpenJitterUs[0]
                && gr.ForceClosureValid && rgbd.FinalPoseErrMm < 5.0 && ssm.CycleEnergyJoules > 0.0,
                "Package K (RoboticsDeepFrontierAndAnalogEngine): OpAmp Zener PID, AX=XB + EtherCAT, LCP Grasp + Stewart, RGB-D AprilTag & ISO/TS 15066 SSM");

            // Package L: OnlineCloudFederationEngine (RFC 6455 WebSocket + Cohort Analytics + Web Workbench)
            string wsAccept = OnlineCloudFederationEngine.ComputeWebSocketAcceptKey("dGhlIHNhbXBsZSBub25jZQ==");
            byte[] wsFrame = OnlineCloudFederationEngine.BuildWebSocketTextFrame("{\"ok\":true}");
            CohortAnalyticsResult coh = OnlineCloudFederationEngine.EvaluateCohortAnalytics(24);
            string fullHtml = OnlineCloudFederationEngine.BuildFullOnlineLabWebHtml(18760);
            SelfTestHost.Check(wsAccept == "s3pPLMBiTxaQ9kYGzzhZRbK+xOo=" && wsFrame[0] == 0x81
                && coh.AbetOutcomeAttainmentPct > 0.0 && fullHtml.Contains("WebSocket"),
                "Package L (OnlineCloudFederationEngine): RFC 6455 WebSocket SHA-1 Handshake, Framing, ABET Cohort Analytics & 60fps Canvas Web Lab");
        }

        private static void TestStandardClosurePackagesNOPQ()
        {
            // Package N: DspStandardClosureEngine
            BreadboardSafetyResult k12 = DspStandardClosureEngine.SimulateBreadboardPinNetlist(1, 0, 2, 5.0, false, false);
            DigitalLogicTrainerResult gate = DspStandardClosureEngine.SimulateDigitalLogicTrainer(16);
            ThreeDomainSigSysResult td = DspStandardClosureEngine.SimulateThreeDomainSigSys(1.5, 0.4, -2.2);
            EquirippleAndFixedIirResult eq = DspStandardClosureEngine.DesignEquirippleAndTestFixedIir(0.25);
            Electronics123BenchResult elec = DspStandardClosureEngine.SimulateElectronics123Bench(12.0, 2200.0);
            ControlRouthAckermannResult routh = DspStandardClosureEngine.AnalyzeRouthLeadLagAndLqg(4.0);
            TimeFreqWvdEmdResult wvd = DspStandardClosureEngine.ComputeWvdAndEmd(5.0, 35.0);
            PanTompkinsHrvAndRtlResult ecg = DspStandardClosureEngine.RunPanTompkinsHrvAndVerilogRtl(72.0);
            SelfTestHost.Check(Math.Abs(k12.NodeVoltageV - 2.05) < 0.05 && gate.SevenSegHex.Length > 0 && td.IsCausalAndStable
                && eq.EquirippleMagDb.Length > 8 && elec.QPointVce > 0.0 && routh.RouthStable
                && wvd.Imf1.Length > 16 && ecg.MeanHrBpm > 40.0 && ecg.VerilogRtlFir.Contains("module"),
                "Package N (DspStandardClosureEngine): K-12 Breadboard, 74xx Logic, 3-Domain, Equiripple/Q1.15, Electronics 1-3, Routh/LQG, WVD/EMD, ECG & Verilog RTL");

            // Package O: RfStandardClosureEngine
            CoaxAndStandingWaveResult coax = RfStandardClosureEngine.AnalyzeCoaxAndStandingWave(0.45);
            SsbLineCodeAndRrcResult eye = RfStandardClosureEngine.SimulateLineCodingAndRrcEye(0.35);
            CircularWgAndSkinDepthResult cwg = RfStandardClosureEngine.AnalyzeCircularWaveguideAndSkinDepth(12.0);
            LoadPullAndColpittsResult lp = RfStandardClosureEngine.ComputeLoadPullAndColpitts(0.32, -0.18);
            JakesWaterFillScFdmaResult mimo = RfStandardClosureEngine.SimulateJakesWaterFillingAndScFdma(15.0);
            ArrayCouplingAndHybridBfResult bf = RfStandardClosureEngine.SimulateMutualCouplingAndHybridBf(16);
            SelfTestHost.Check(coax.Vswr > 1.5 && eye.NrzPsdDb.Length > 16 && cwg.CutoffTe11Ghz < cwg.CutoffTm01Ghz
                && lp.LoadPullRe.Length > 8 && mimo.WaterFillCapacityBpsHz > 0.0
                && bf.DolphChebyshevPatternDb.Length > 16 && bf.HybridOmpBfRate.Length > 4,
                "Package O (RfStandardClosureEngine): Coax Standing Wave, Line Coding/ISI Eye, Circular WG/Skin Depth, Load-Pull/Colpitts, MIMO WF, SC-FDMA PAPR, Array Coupling & Hybrid OMP");

            // Package P: RoboticsStandardClosureEngine
            LineFollowerArenaResult lf = RoboticsStandardClosureEngine.SimulateLineFollowerArena(1.8, 0.25);
            AckermannMecanumQuatResult mob = RoboticsStandardClosureEngine.SimulateAckermannAndMecanum(22.0);
            HBridgeBatteryAndAnalogSensResult hb = RoboticsStandardClosureEngine.SimulateHBridgeBatterySagAndSensors(0.35);
            HybridForcePositionResult hfc = RoboticsStandardClosureEngine.SimulateHybridForcePositionControl(25.0);
            Iso9283AndEffectiveMassResult iso = RoboticsStandardClosureEngine.EvaluateIso15066EffectiveMassAndIso9283(3.0);
            SelfTestHost.Check(lf.CrossTrackRmseMm < 200.0 && mob.AckermannX.Length > 8 && hb.VbusNoBulkCap.Length > 8
                && hfc.ForceRmseN < 25.0 && iso.EffectiveMassKg.Length > 4 && iso.Iso9283RepeatabilityRpMm >= 0.0,
                "Package P (RoboticsStandardClosureEngine): 8-IR Line Follower, Ackermann/Mecanum/SLERP, H-Bridge Stall, Industrial Sensors, Hybrid Force/Pos & ISO 15066/9283");

            // Package Q: Cross-Domain PipelineGraph + ABET/GUM Notebook + Bidirectional Gateway
            var pkg = new OnlineLabPackage { ExperimentId = "DSP-01", StudentId = "stu_q", Seed = 1876, ScorePct = 97.5, Passed = true };
            string hmac = OnlineLabGatewayEngine.SignLabPackageHmac(pkg, "secret");
            string abetVerify = OnlineLabGatewayEngine.VerifyStudentSubmissionAndAbetNotebook(pkg, null, 0.0015, "secret", hmac);
            string fullPortal = OnlineCloudFederationEngine.BuildFullOnlineLabWebHtml(18760);
            var pipe = new Enf.OcsFFT.Core.Pipeline.PipelineGraph();
            pipe.Nodes.Add(new Enf.OcsFFT.Core.Pipeline.SignalSourceNode { Id = "src", SignalSamples = new[] { 0.1, 0.2, 0.3 } });
            pipe.Nodes.Add(new Enf.OcsFFT.Core.Pipeline.CircuitAfePipelineNode { Id = "afe" });
            pipe.Nodes.Add(new Enf.OcsFFT.Core.Pipeline.RfChainPipelineNode { Id = "rf" });
            pipe.Nodes.Add(new Enf.OcsFFT.Core.Pipeline.RoboticsPidPipelineNode { Id = "rob" });
            pipe.Edges.Add(new Enf.OcsFFT.Core.Pipeline.PipelineEdge { SourceId = "src", TargetId = "afe" });
            pipe.Edges.Add(new Enf.OcsFFT.Core.Pipeline.PipelineEdge { SourceId = "afe", TargetId = "rf" });
            pipe.Edges.Add(new Enf.OcsFFT.Core.Pipeline.PipelineEdge { SourceId = "rf", TargetId = "rob" });
            var pipeOrder = pipe.TopologicalSort();
            SelfTestHost.Check(abetVerify.Contains("HMAC=VALID") && fullPortal.Contains("RF Smith Chart") && pipeOrder.Count == 4,
                "Package Q (OnlineCloudFederation + Gateway + PipelineGraph): Bidirectional WebSocket Portal, ABET/GUM Notebook & Cross-Domain Pipeline");
        }

        private static void TestPhaseS1S2S3()
        {
            // S1: RBAC HMAC Session, Hardware Lease Queue, Real Telemetry Frame, ROSBridge v2, Persistent Gateway + LTI AGS
            LabAuthSession sStu = OnlineLabSessionPlatform.IssueSessionToken("stu_01", LabUserRole.Student, "key123");
            LabAuthSession sIns = OnlineLabSessionPlatform.IssueSessionToken("prof_01", LabUserRole.Instructor, "key123");
            LabAuthSession vStu = OnlineLabSessionPlatform.ValidateSessionToken(sStu.Token, "key123");
            LabAuthSession vIns = OnlineLabSessionPlatform.ValidateSessionToken(sIns.Token, "key123");
            bool stuOk = vStu.Valid
                && !OnlineLabSessionPlatform.AuthorizeAction(vStu, "grade.override")
                && vIns.Valid
                && OnlineLabSessionPlatform.AuthorizeAction(vIns, "grade.override");
            HardwareLeaseResult l1 = OnlineLabSessionPlatform.RequestHardwareLease("stu_01", 60.0);
            HardwareLeaseResult l2 = OnlineLabSessionPlatform.RequestHardwareLease("stu_02", 60.0);
            bool rel = OnlineLabSessionPlatform.ReleaseHardwareLease("stu_01");
            string wsFrame = OnlineLabSessionPlatform.BuildRealTimeTelemetryFrame(1, 250.0, new[] { 0.1, 0.2, -0.1 }, new[] { -20.0, -35.0 }, 0.2, -0.1, 30.0, 45.0, "TestSrc");
            string rosFrame = OnlineLabSessionPlatform.BuildRosBridgePublishFrame("/joint_states", "std_msgs/Float64MultiArray", new[] { 0.1, 0.2 });
            string portalHtml = OnlineCloudFederationEngine.BuildFullOnlineLabWebHtml(18760);
            string ltiJson = OnlineLabGatewayEngine.BuildLtiAgsScoreJson(new OnlineLabPackage { StudentId = "stu_01", ScorePct = 95.0, Sha256Hash = "abc" });
            SelfTestHost.Check(stuOk && l1.Granted && !l2.Granted && l2.QueuePosition >= 1 && rel
                && wsFrame.Contains("\"samples\":[") && rosFrame.Contains("\"op\":\"publish\"")
                && portalHtml.Contains("renderRealData") && portalHtml.Contains("lastFrame.samples") && ltiJson.Contains("scoreGiven"),
                "Phase S1 (OnlineLabSessionPlatform + Gateway): RBAC HMAC, Hardware Lease Queue, Real Telemetry Array WS, ROSBridge v2 & LTI 1.3 AGS");

            // S2 DSP: Breadboard/DMM, Arbitrary Pole-Zero, 2D DCT, PR-QMF/EEG, GSP/Systolic VCD, Analog Lorenz/KHN
            InteractiveBreadboardDmmResult bb = DspPhaseS2Engine.SimulateInteractiveBreadboardAndDmm(5.0, 220.0, 330.0);
            PoleZeroFilterEvalResult pz = DspPhaseS2Engine.EvaluateArbitraryPoleZeroFilter(null, null, 10000.0);
            int pzPeak = 0;
            for (int i = 1; i < pz.MagDb.Length; i++) if (pz.MagDb[i] > pz.MagDb[pzPeak]) pzPeak = i;
            SelfTestHost.Check(pz.Summary.Contains("Peak=" + pz.MagDb[pzPeak].ToString("F1", CultureInfo.InvariantCulture)
                + " dB @ " + pz.FreqNorm[pzPeak].ToString("F0", CultureInfo.InvariantCulture) + " Hz"),
                "X-48: pole-zero readout reports the peak and frequency, not DC");
            Image2dDspResult img2d = DspPhaseS2Engine.Run2dImageFftAndDct(16);
            MultirateWienerEegResult qmf = DspPhaseS2Engine.RunMultirateQmfAndWienerEeg(0.2);
            GspAndSystolicRtlResult gsp = DspPhaseS2Engine.RunGspAndBitTrueSystolicFir(8);
            DspAnalogEquivalentsS2Result anaDsp = DspPhaseS2Engine.RunDspAnalogEquivalentsS2(10000.0, 300.0);
            SelfTestHost.Check(bb.LedLit && !bb.FuseBlown && pz.BiboStable && pz.GroupDelaySamples.Length == 128
                && img2d.CompressionPsnrDb > 10.0 && qmf.QmfTotalMagDb.Length == 64
                && gsp.VcdWaveform.Contains("$enddefinitions") && anaDsp.LorenzX.Length == 400 && anaDsp.TotalInputNoiseNvrthz > 5.0,
                "Phase S2 [DSP]: Interactive Breadboard/DMM, Pole-Zero Z-Filter, 2D Sobel/DCT, PR-QMF/EEG, GSP/Systolic .vcd & Analog Lorenz/KHN");

            // S2 RF: AM/FM Carson, Binomial/Chebyshev + Costas, 2-Port SOLT mu/mu' + TDL, SAR/OTFS/SEM, Analog Pierce/PIN/Superhet
            AnalogModulationBenchResult amfm = RfPhaseS2Engine.RunAnalogModulationBench(0.7, 2.5, 2500.0);
            MultiSectionAndSyncResult xfm = RfPhaseS2Engine.RunMultiSectionAndCarrierSync(50.0, 120.0, 3);
            TwoPortSoltMuChannelResult solt = RfPhaseS2Engine.RunTwoPortSoltMuAnd3gppTdl(3.5);
            RadarSarOtfsSemResult sar = RfPhaseS2Engine.RunSarOtfsSemAndCf32(150.0);
            RfAnalogEquivalentsS2Result anaRf = RfPhaseS2Engine.RunRfAnalogEquivalentsS2(24.0);
            SelfTestHost.Check(amfm.CarsonBandwidthHz > 15000.0 && xfm.SectionImpedancesOhms.Length == 3
                && solt.MuSource.Length == 48 && sar.SemPass && sar.Cf32ByteLength == 512 && anaRf.PinAgcIip3Dbm > 30.0,
                "Phase S2 [RF]: AM/DSB/SSB/FM Carson, Binomial/Chebyshev + Costas, SOLT mu/mu' + 3GPP TDL, SAR/OTFS/.cf32/SEM & Pierce/PIN/Superhet");

            // S2 Robotics: Line Arena + Arduino .ino, 7-DOF DLS IK + Stepper, AMCL + Pose-Graph, Quad SE(3) + ISO 13849-1 + Teleop
            LineArenaAndImuResult arena = RoboticsPhaseS2Engine.RunLineArenaAndImuAllan(2.4, 0.8);
            StepperMicrostepAnd7DofIkResult ik7 = RoboticsPhaseS2Engine.RunStepperAnd7DofDlsIk(0.05);
            AmclLidarAndPoseGraphResult amcl = RoboticsPhaseS2Engine.RunAmclLidarAndPoseGraphSlam(72);
            QuadSe3SafetyAndAnalogTeleopResult quad = RoboticsPhaseS2Engine.RunQuadSe3IsoSafetyAndTeleop(45.0);
            SelfTestHost.Check(arena.ArduinoInoCode.Contains("void loop") && ik7.JointAnglesDeg.Length == 7
                && amcl.LidarRangeM.Length == 72 && quad.Iso13849MttfdYears > 30.0 && quad.ScatteringPassivityMargin > 0.5,
                "Phase S2 [Robotics]: Line Arena + Arduino .ino, IMU Allan, Stepper + 7-DOF DLS IK, AMCL SLAM, Quad SE(3), ISO 13849-1 & Teleop");
        }

        private static void TestPhaseT1T2T3()
        {
            // T1 Offline-First: .ocsproj SHA-256 Snapshot, Outbox Queue, Bundled Datasets & Bilingual Curriculum
            var snap = new LabWorkspaceSnapshot { ProjectName = "Test_Offline", DspFreqHz = 2500.0 };
            string ocsproj = OfflineFirstLabPlatform.SaveWorkspaceSnapshot(snap);
            LabWorkspaceSnapshot loaded;
            bool snapOk = OfflineFirstLabPlatform.VerifyWorkspaceSnapshot(ocsproj, out loaded) && Math.Abs(loaded.DspFreqHz - 2500.0) < 0.01;
            OfflineSyncOutboxItem outItem = OfflineFirstLabPlatform.EnqueueOfflineSubmission("stu_t1", "EXP-T1", 98.0, "IEEE 1241", "sec");
            int flushed = OfflineFirstLabPlatform.FlushOutboxWhenOnline(true, "sec");
            OfflineDatasetPayload ecgDs = OfflineFirstLabPlatform.GetOfflineDataset(OfflineDatasetKind.EcgMitBih360Hz);
            OfflineDatasetPayload s2pDs = OfflineFirstLabPlatform.GetOfflineDataset(OfflineDatasetKind.TouchstoneS2pLna2Port);
            CurriculumGuideEntry guide = OfflineFirstLabPlatform.GetCurriculumGuide(CurriculumTierLevel.BachelorBSc, "DSP");
            SelfTestHost.Check(snapOk && outItem.SubmissionId.StartsWith("OUT-") && flushed >= 1
                && ecgDs.ValuesY.Length == 360 && s2pDs.TextPayload.Contains("# GHZ S DB R 50") && guide.PersianGuide.Length > 20,
                "Phase T1 (OfflineFirstLabPlatform): .ocsproj SHA-256 Snapshot, Outbox Queue, Offline Dataset Vault & Bilingual Guide");

            // T2 DSP: Free-Form MNA + DMM Load Error, IEEE 519 Harmonics, Static-1 Hazard + VCD, Root Locus + Analog/Digital PID + IEEE 1241
            MnaSolverResult mna = DspPhaseT2StandardEngine.SolveFreeFormMnaCircuit(2, null, 1e7);
            PowerElectronicsIeee519Result pe = DspPhaseT2StandardEngine.AnalyzePowerElectronicsIeee519(15.0, 20.0);
            DigitalHazardAndVcdResult haz = DspPhaseT2StandardEngine.SimulateDigitalHazardAndVcd(5.0);
            ControlRootLocusAnalogDigitalResult ctrl = DspPhaseT2StandardEngine.RunControlRootLocusAnalogAndIeee1241(12.0, 20.0);
            SelfTestHost.Check(mna.DmmLoadedVoltageV > 4.0 && mna.DmmLoadingErrorPct < 1.0 && pe.ThdPct >= 0.0
                && haz.StaticHazardDetected && haz.Ieee1364Vcd.Contains("$enddefinitions") && ctrl.MaxInlLsb < 1.0,
                "Phase T2 [DSP]: Free-Form MNA, IEEE 519 Harmonics, IEEE 1364 Hazard/.vcd, Root Locus + Analog/Digital PID & IEEE 1241");

            // T2 RF: IEEE 287 Step Smith Matching, IEEE 802.11 16-QAM Link, ITU-T G.652 Fiber, IEEE 686 CFAR + SFDR + KiCad
            var steps = new[] { new T2SmithStepElement { Kind = T2SmithElementKind.ShuntCapacitor, Value = 1.6 }, new T2SmithStepElement { Kind = T2SmithElementKind.SeriesInductor, Value = 2.8 } };
            T2SmithTrajectoryResult sm = RfPhaseT2StandardEngine.SolveStepByStepSmithMatching(25.0, -20.0, 2.45, steps);
            EndToEndDigitalLinkResult link = RfPhaseT2StandardEngine.RunEndToEndDigitalCommsLink(14.0);
            OpticalFiberLinkResult opt = RfPhaseT2StandardEngine.AnalyzeOpticalFiberLink(40.0, 2.0, 10.0);
            RadarCfarSfdrLayoutResult rdr = RfPhaseT2StandardEngine.RunRadarCfarSfdrAndLayout(1e-4);
            SelfTestHost.Check(sm.TrajectoryGammaRe.Length == 3 && link.EvmPct < 30.0 && opt.LinkViable && rdr.SfdrDb > 70.0 && rdr.KicadFootprintSnippet.Contains("fp_rect"),
                "Phase T2 [RF]: IEEE 287 Step Smith, IEEE 802.11 BER/EVM, ITU-T G.652 Fiber & IEEE 686 CFAR/SFDR/KiCad");

            // T2 Robotics: Live Arena, SLAM Costmap, IEC 61158 HART + Analog Tach Servo, ISO 9283/13849 Audit
            LiveMobileArenaStepResult mob = RoboticsPhaseT2StandardEngine.SimulateLiveMobileArena(2.6, 0.7, 0.65);
            SlamCostmapNavResult slam = RoboticsPhaseT2StandardEngine.RunSlamCostmapAndLidarNav(0.55);
            IndustrialHartAndAnalogServoResult hart = RoboticsPhaseT2StandardEngine.RunHart420MaAndAnalogServo(24.0, 15.0);
            Iso9283And13849AuditResult iso = RoboticsPhaseT2StandardEngine.RunIso9283And13849Audit(3.0);
            SelfTestHost.Check(mob.Ir8Readings.Length == 8 && slam.MinObstacleMarginM > 0.2 && hart.LoopBudgetOhms >= 500.0 && iso.Iso9283RpMm > 0.0,
                "Phase T2 [Robotics]: Live 2D Arena, SLAM Costmap, IEC 61158 4-20mA HART, Analog Servo & ISO 9283/13849");

            // T3 Cross-Lab Signal Bus
            Enf.OcsFFT.Core.Pipeline.CrossLabSignalBus.PublishDspSignal("SelfTestHost", 10000.0, ecgDs.ValuesY);
            Enf.OcsFFT.Core.Pipeline.CrossLabBusSnapshot bus = Enf.OcsFFT.Core.Pipeline.CrossLabSignalBus.RunUnified3DomainPipeline(20.0);
            SelfTestHost.Check(bus.RfDemodSamples.Length > 8 && bus.RoboticsTorqueNm.Length > 8 && bus.UnifiedReport.Contains("Cross-Lab Pipeline Bus"),
                "Phase T3 (CrossLabSignalBus): Live DSP -> AFE -> RF -> Robotics Unified Pipeline Bus");
        }

        private static void TestPhaseU1U2U3()
        {
            // U1 Disk Persistence (.ocsproj + .jsonl outbox) & Standard File Formats (.edf, .s2p, .cf32, .dxf, .gcode)
            string tmpDir = Path.Combine(Path.GetTempPath(), "ocsfft_u1_test_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                string projPath = Path.Combine(tmpDir, "test.ocsproj");
                var snap = new LabWorkspaceSnapshot { ProjectName = "U1_Disk_Test", DspFreqHz = 3200.0 };
                OfflineDiskAndFormatsEngine.SaveOcsprojToDisk(projPath, snap);
                LabWorkspaceSnapshot diskLoaded;
                bool diskOk = OfflineDiskAndFormatsEngine.LoadOcsprojFromDisk(projPath, out diskLoaded)
                    && Math.Abs(diskLoaded.DspFreqHz - 3200.0) < 0.01;

                OfflineSyncOutboxItem outItem = OfflineFirstLabPlatform.EnqueueOfflineSubmission("stu_u1", "EXP-U1", 99.0, "IEEE 1241", "sec");
                string outFile = OfflineDiskAndFormatsEngine.PersistOutboxItemToDisk(tmpDir, outItem);
                int diskFlushed = OfflineDiskAndFormatsEngine.LoadAndFlushOutboxFromDisk(tmpDir, true, "sec");

                byte[] edfBytes = OfflineDiskAndFormatsEngine.BuildSampleEdfBytes("P01", "EEG Fp1-F7", 256.0, new[] { 12.5, -8.2, 4.1, 15.0 });
                ParsedEdfResult edf = OfflineDiskAndFormatsEngine.ParseEdfHeaderAndChannel0(edfBytes);
                ParsedTouchstoneS2pResult s2p = OfflineDiskAndFormatsEngine.ParseTouchstoneS2pText("# GHZ S DB R 50\n2.45 -18.2 14.5 -22.0 -15.1 -25.0 10.0 -19.0 175.0\n");
                // RF-R2: the dB column must survive the parse unchanged and the frequency
                // must be exposed in hertz even though the header said GHz.
                ParsedTouchstoneS2pResult s2pDb = OfflineDiskAndFormatsEngine.ParseTouchstoneS2pText(
                    "# GHZ S DB R 50\n2.45 -18.2 0 -22.0 0 -25.0 0 -19.0 0\n5.0 -20.0 0 -24.0 0 -27.0 0 -21.0 0\n");
                bool s2pDbKept = s2pDb.FreqGhz.Length == 2
                    && Math.Abs(s2pDb.S21Db[0] - (-22.0)) < 1e-9
                    && Math.Abs(s2pDb.S11Db[1] - (-20.0)) < 1e-9
                    && Math.Abs(s2pDb.FreqHz[0] - 2.45e9) < 1.0
                    && Math.Abs(s2pDb.FreqHz[1] - 5.0e9) < 1.0;
                byte[] cf32 = new byte[16];
                Array.Copy(BitConverter.GetBytes(0.5f), 0, cf32, 0, 4);
                Array.Copy(BitConverter.GetBytes(-0.25f), 0, cf32, 4, 4);
                Array.Copy(BitConverter.GetBytes(0.8f), 0, cf32, 8, 4);
                Array.Copy(BitConverter.GetBytes(0.6f), 0, cf32, 12, 4);
                ParsedCf32Result iq = OfflineDiskAndFormatsEngine.ReadCf32IqInterleaved(cf32);
                string dxf = OfflineDiskAndFormatsEngine.ExportMicrostripPatchDxf(37.2, 29.4, 3.0);
                string gcode = OfflineDiskAndFormatsEngine.ExportTrajectoryGCode(new[] { 10.0, 20.0 }, new[] { 5.0, 15.0 }, new[] { 2.0, 4.0 });

                SelfTestHost.Check(diskOk && File.Exists(outFile) && diskFlushed >= 1
                    && edf.Samples.Length >= 4 && s2p.FreqGhz.Length == 1 && s2pDbKept && iq.I.Length == 2
                    && dxf.Contains("ENTITIES") && gcode.Contains("G21 G90 G17"),
                    "Phase U1 (OfflineDiskAndFormatsEngine): Disk .ocsproj/Outbox, .edf, .s2p, .cf32, .dxf & .gcode",
                    "diskOk=" + diskOk + " outFileExists=" + File.Exists(outFile) + " flushed=" + diskFlushed
                    + " edfSamples=" + edf.Samples.Length + " s2pRows=" + s2p.FreqGhz.Length
                    + " s2pDbKept=" + s2pDbKept + " s2pHz0=" + s2pDb.FreqHz[0].ToString("G6", CultureInfo.InvariantCulture)
                    + " iqI=" + iq.I.Length + " dxfEntities=" + dxf.Contains("ENTITIES")
                    + " gcodeHeader=" + gcode.Contains("G21 G90 G17"));
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }

            // U2 DSP: DC-DC CCM/DCM, 2D-FFT Moire Notch + SSIM, Nyquist + Backlash N(X), IEEE 1241 ADC Calibration
            DcDcConverterResult buck = DspPhaseU2Engine.SimulateDcDcConverter(DcDcConverterTopology.Buck, 24.0, 0.5, 4.0);
            Image2dMoireFilterResult img = DspPhaseU2Engine.Run2dImageMoireNotchAndSsim(16);
            NyquistAndBacklashResult nyq = DspPhaseU2Engine.ComputeNyquistAndBacklash(4.0);
            AdcCalibrationIeee1241Result adc = DspPhaseU2Engine.RunIeee1241AdcDnlInlCalibration(15.0);
            SelfTestHost.Check(buck.EfficiencyPct > 70.0 && img.PsnrAfterDb > img.PsnrBeforeDb && img.SsimAfter > 0.5
                && nyq.GainMarginDb > 0.0 && adc.EnobAfter > adc.EnobBefore,
                "Phase U2 [DSP]: DC-DC Buck/Boost, 2D-FFT Moire SSIM, Nyquist+Backlash N(X) & IEEE 1241 ADC LUT");

            // U2 RF: Superhet IMD3/SFDR, Real Text 16-QAM + Hamming(7,4), Radar 2D Ambiguity + OS-CFAR
            SuperhetTwoToneImd3Result sup = RfPhaseU2Engine.AnalyzeSuperhetSpursAndTwoToneImd3(2440.0, 140.0, -15.0);
            RealTextPhysicalLinkResult txt = RfPhaseU2Engine.TransmitRealTextOverPhysicalLink("IEEE-802.11", 18.0);
            RadarAmbiguityOsCfarResult rdr = RfPhaseU2Engine.ComputeRadarAmbiguitySurfaceAndOsCfar(100.0);
            SelfTestHost.Check(sup.SfdrDb > 50.0 && txt.RecoveredText.Length > 4 && txt.EvmPct < 25.0
                && rdr.AmbiguityMatrixDb.GetLength(0) > 8 && rdr.OsCfarDb.Length == rdr.EchoDb.Length,
                "Phase U2 [RF]: Superhet IMD3/SFDR, 16-QAM Hamming(7,4) Text Link & 2D Ambiguity OS-CFAR");

            // U2 Robotics: URDF XML Chain, Wall-Aware SLAM Sandbox, Full Analog Servo vs Digital ZOH
            ParsedUrdfChainResult urdf = RoboticsPhaseU2Engine.ParseUrdfKinematicsXml(null);
            InteractiveSlamSandboxResult slam = RoboticsPhaseU2Engine.StepInteractiveSlamSandbox(1.2, 2.0,
                new[] { new WallSegment2D { X1 = 3.0, Y1 = 0.5, X2 = 3.0, Y2 = 3.2 } });
            FullAnalogTachInaServoResult srv = RoboticsPhaseU2Engine.SimulateFullAnalogServoVsDigital(20.0);
            SelfTestHost.Check(urdf.JointCount == 6 && slam.RayEndX.Length == 72 && srv.AnalogOvershootPct < srv.DigitalOvershootPct,
                "Phase U2 [Robotics]: URDF XML Parser, Draw-Walls SLAM Sandbox & Full Analog Lead-Lag/Class-AB/Tach Servo");
        }

        private static void TestPhaseV1V2V3V4()
        {
            // V1: Analog Vault, Nonlinear Newton-Raphson SPICE, Unified Autosave & HTML+SVG / LaTeX TikZ Exporters
            AnalogComponentSpec[] vault = PhaseV1OfflineAndSpiceEngine.GetAnalogComponentVault();
            SpiceNonlinearResult spice = PhaseV1OfflineAndSpiceEngine.SimulateNonlinearSpice(SpiceCircuitTopology.FullWaveBridgeRectifier, 12.0, 470.0, 35.0);
            string html = PhaseV1OfflineAndSpiceEngine.BuildSelfContainedHtmlSvgReport("V1 Report", "IEEE Std 315", spice.Summary, spice.TimeMs, spice.VoutV, "t (ms)", "Vout (V)");
            string tex = PhaseV1OfflineAndSpiceEngine.ExportIeeeLatexTikzPlot("SPICE Bridge", "t (ms)", "Vout (V)", spice.TimeMs, spice.VoutV);
            SelfTestHost.Check(vault.Length >= 10 && spice.NewtonIterationsTotal > 50 && spice.DcOperatingPointV > 5.0
                && html.Contains("<svg") && tex.Contains("\\begin{tikzpicture}"),
                "Phase V1 (Offline+SPICE): Component Vault, Newton-Raphson MNA, HTML+SVG & LaTeX TikZ");

            // V2 DSP: Rectifier+NE555, Convolution+Fourier, Multi-Stage Temp, Sequential VCD, NLMS/ARX, ISO 10816 + IEC 61000, Pelgrom MC
            Rectifier555PowerResult pwr = DspPhaseV2Engine.SimulateRectifierRegulatorAnd555(220.0, 4700.0, 10000.0, 0.1);
            ConvolutionAndFourierResult conv = DspPhaseV2Engine.ComputeAnimatedConvolutionAndFourier(1.2, 7);
            MultiStageTempSweepResult amp = DspPhaseV2Engine.AnalyzeMultiStageAmpAndTempSweep(2200.0, 12.0);
            SequentialTimingVcdResult fsm = DspPhaseV2Engine.SimulateSequentialFsmAndTiming(1.0);
            LmsSystemIdAndScBiquadResult sysId = DspPhaseV2Engine.RunLmsAdaptiveAndArxSystemId(0.25);
            BearingAndPowerQualityResult pq = DspPhaseV2Engine.RunIso10816BearingAndIec61000Pq(1800.0);
            PelgromMismatchResult pel = DspPhaseV2Engine.RunPelgromMismatchMonteCarlo(4.0, 5.0);
            SelfTestHost.Check(pwr.Ne555FreqHz > 100.0 && conv.GibbsOvershootPct > 4.0 && amp.MidbandGainDb > 20.0
                && fsm.SetupOrHoldViolation && fsm.Ieee1364Vcd.Contains("$enddefinitions") && sysId.ArxFitPct > 70.0
                && pq.BpfoHz > 80.0 && pq.CbemaPass && pel.Yield3SigmaPct >= 90.0,
                "Phase V2 [DSP]: 7805/NE555, Animated Conv+Fourier, CE-CC Temp Sweep, FSM VCD, NLMS/ARX, ISO 10816/IEC 61000 & Pelgrom MC");

            // V3 RF: Audio Modem + OTDR, PCM/Fresnel, Waveguide EM Field, .s2p LNA + Zero-IF, Custom FDTD->S21, 6G THz Squint, Pre-Compliance + Gerber
            AudioModemAndOtdrResult otdr = RfPhaseV2Engine.SimulateAudioModemAndOtdr(0.85, 18.5);
            PcmDeltaAndFresnelResult fres = RfPhaseV2Engine.RunPcmDeltaAndFresnel(4.2, 0.14);
            WaveguideFieldAndPolarizationResult em = RfPhaseV2Engine.ComputeWaveguideEmFieldAndPolarization(1, 0, 90.0);
            RealS2pLnaAndZeroIfResult lna = RfPhaseV2Engine.DesignLnaFromRealS2pAndZeroIf(null, 45.0);
            CustomFdtdSParamResult fdtd = RfPhaseV2Engine.RunCustomGeometryFdtdToSParams(null, 4.4);
            ThzBeamSquintIsacResult thz = RfPhaseV2Engine.AnalyzeThzBeamSquintAndIsac(35.0, 15.0);
            RfPreComplianceGerberResult gbr = RfPhaseV2Engine.RunRfPreComplianceAndGerber(2.45);
            SelfTestHost.Check(otdr.OtdrBackscatterDb.Length == 100 && fres.BrewsterAngleDeg > 55.0 && em.AxialRatioDb < 3.0
                && lna.MinStabilityK > 1.0 && fdtd.S21Db.Length == 32 && thz.SquintShiftDeg > 1.0
                && gbr.GerberRs274x.Contains("%FSLAX36Y36*%"),
                "Phase V3 [RF]: Audio Modem + OTDR, PCM/Fresnel, Waveguide Field, .s2p LNA, Custom FDTD, 6G THz Squint & Gerber RS-274X");

            // V4 Robotics: Analog Braitenberg, H-Bridge X4, Full Dynamic URDF, Real A* SLAM, RK4 Wrench, LCP + Wave Teleop, ISO 15066 + KRL
            AnalogBraitenbergRoverResult br = RoboticsPhaseV2Engine.StepAnalogBraitenbergAndTrack(2.2);
            HBridgeAndQuadratureResult hb = RoboticsPhaseV2Engine.SimulateHBridgeDeadTimeAndEncoder(65.0, 180.0);
            FullDynamicUrdfResult dynUrdf = RoboticsPhaseV2Engine.ParseFullUrdfModel(null, new[] { 10.0, -20.0, 30.0, 0.0, 15.0, 0.0 });
            RealAStarAndLogOddsSlamResult astar = RoboticsPhaseV2Engine.RunRealAStarAndIncrementalSlam(0.8, 1.0, 4.3, 3.2, null);
            Rk4DisturbanceDynamicsResult rk4 = RoboticsPhaseV2Engine.StepRk4ArmWithDisturbance(18.0);
            LcpGraspAndWaveTeleopResult lcp = RoboticsPhaseV2Engine.SimulateLcpGraspAndWaveTeleop(0.45, 60.0);
            IsoSafetyZonesAndKrlResult krl = RoboticsPhaseV2Engine.ExportIndustrialKrlAndIsoZones(0.85);
            SelfTestHost.Check(br.TrackingErrorMm < 500.0 && hb.X4EdgeCount > 10 && dynUrdf.Joints.Length == 6
                && astar.PathFound && astar.PathX.Length > 4 && rk4.MaxRecoveryErrDeg > 0.0
                && lcp.ForceClosureStable && lcp.PassivityPreserved && krl.KukaKrlProgram.Contains("DEF OCSFFT_WORKCELL"),
                "Phase V4 [Robotics]: Analog Braitenberg, H-Bridge X4, Dynamic URDF, Real A* SLAM, RK4 Wrench, LCP/Wave & KRL/G02-G03");
        }

        private static void TestPhaseW1W2W3W4()
        {
            // W1: Full-State Workspace v2 SHA-256, Offline Instructor Batch Grader (.ocslab -> ABET + CSV + HTML), Extended Vault & Bilingual Guides
            var b = new FullLabWorkspaceBundle
            {
                ProjectName = "W1_Full_Verify",
                ActiveLab = "RF",
                DspModeIndex = 34,
                RfModeIndex = 59,
                RoboticsModeIndex = 49,
                BreadboardNetSpec = "R:2:6:330;LED:6:10:1.85"
            };
            string bJson = PhaseW1OfflineAndBatchEngine.SerializeFullWorkspace(b);
            FullLabWorkspaceBundle bParsed;
            bool bOk = PhaseW1OfflineAndBatchEngine.DeserializeFullWorkspace(bJson, out bParsed)
                && bParsed.DspModeIndex == 34 && bParsed.RfModeIndex == 59 && bParsed.RoboticsModeIndex == 49;

            string sub1 = PhaseW1OfflineAndBatchEngine.BuildSignedOcslabSubmission("s01", "EXP-W1", "IEEE 1241", "SO-1", 92.0, "k_w1");
            string sub2 = PhaseW1OfflineAndBatchEngine.BuildSignedOcslabSubmission("s02", "EXP-W1", "ISO 9283", "SO-6", 78.0, "k_w1");
            OfflineBatchGradeReport batch = PhaseW1OfflineAndBatchEngine.GradeOcslabPayloads(
                new[] { "s01.ocslab", "s02.ocslab" }, new[] { sub1, sub2 }, "k_w1");
            AnalogComponentSpec[] extVault = PhaseW1OfflineAndBatchEngine.GetExtendedOfflineComponentVault();
            ExtendedOfflineAsset pqAsset = PhaseW1OfflineAndBatchEngine.GetBundledAsset("PQ3PHASE");
            BilingualLabGuide faGuide = PhaseW1OfflineAndBatchEngine.GetBilingualGuide("DSP");
            SelfTestHost.Check(bOk && batch.ValidSignatures == 2 && Math.Abs(batch.MeanScorePct - 85.0) < 0.01
                && batch.HtmlReport.Contains("<svg") && extVault.Length >= 15 && pqAsset.SeriesA.Length == 256
                && faGuide.PersianText.Length > 20,
                "Phase W1 (Offline-First & Batch Grader): Full .ocsproj v2 SHA-256, .ocslab Batch Grader, Extended Vault & Bilingual Guides");

            // W2 DSP: Free-Form SPICE MNA, K-Map Quine-McCluskey + FSM Verilog/VCD, DTFT + Sinc, Block Diagram, JPEG/MDCT, GCC-PHAT + SST, IEC 61000-4-30
            CustomSchematicMnaResult mna = DspPhaseW2Engine.SolveCustomSchematicMna(null, 5.0, 2, 1e7, 0);
            KMapAndFsmVerilogResult fsm = DspPhaseW2Engine.SolveKMapAndCompileFsm(4, null, 0);
            DtftAndSincResult dtft = DspPhaseW2Engine.SimulateDtftAndSincReconstruction(450.0, 2000.0);
            BlockDiagramSimResult blk = DspPhaseW2Engine.SimulateSystemBlockDiagram(3.2, 1.2, 12.0);
            JpegAndMdctResult jpg = DspPhaseW2Engine.RunJpeg2dCompressionAndMdctAudio(75.0);
            Acoustic2dAndSstResult ac2d = DspPhaseW2Engine.Run2dAcousticGccPhatAndSst(1.8, 3.2);
            Iec61000AndBitTrueResult pq = DspPhaseW2Engine.RunIec61000ClassAPqAndBitTrueGum(12.0, 16);
            SelfTestHost.Check(mna.ProbeMeasuredV > 1.5 && mna.DmmLoadingErrorPct < 1.0 && fsm.VerilogRtl.Contains("module fsm_seq_detector")
                && fsm.Ieee1364Vcd.Contains("$enddefinitions") && dtft.ReconstructionSnrDb > 18.0 && blk.SteadyStateError < 0.1
                && jpg.PsnrAtSelectedQ > 25.0 && ac2d.LocalizationErrorM < 0.35 && pq.Iec61000Pass && pq.MaxUlpError <= 2,
                "Phase W2 [DSP]: Free Breadboard MNA, K-Map/FSM Verilog, DTFT/Sinc, Block Diagram, JPEG/MDCT, 2D GCC-PHAT & IEC 61000-4-30");

            // W3 RF: Real .s1p/.s2p OSL/SOLT Cal, Telecom I/II Transceiver, 40GHz PCB W<->Z0 + Antennas + ICNIRP, 6-Stage Cascade + Spurs, GMP DPD + SAR + STAP + .cf32 + Gerber
            VnaTouchstoneCalResult vna = RfPhaseW3Engine.CalibrateVnaFromTouchstoneFiles(null, null, null, null, null);
            CompleteTransceiverResult trx = RfPhaseW3Engine.RunCompleteAnalogDigitalTransceiver(14.0, 1, 0.2);
            PcbAndPracticalAntennaResult pcb = RfPhaseW3Engine.DesignPcbTxLineAndPracticalAntennas(10.0, 50.0, 3.66);
            MultiStageCascadeSpurResult casc = RfPhaseW3Engine.AnalyzeMultiStageRfCascadeAndSpurs(2440.0, 2300.0, 18.0);
            GmpDpdSarStapSdrResult gmp = RfPhaseW3Engine.RunGmpDpdSarStapAndSdrCf32(10.0, 25.0);
            SelfTestHost.Check(vna.CalS11Db.Length == 4 && trx.CostasPhaseErrDeg < 5.0 && pcb.WidthMm > 0.2 && pcb.DishGainDbi > 25.0 && pcb.IcnirpSafe
                && casc.TotalSfdrDb > 50.0 && casc.SpurFreqMhz.Length == 16 && gmp.GmpAcprImproveDb > 20.0
                && gmp.SarBackprojDb.GetLength(0) == 24 && gmp.TwoLayerGerberTopBottomDrill.Contains("TOP_COPPER"),
                "Phase W3 [RF]: Touchstone VNA OSL/SOLT, Telecom I/II Gardner/Costas, 40GHz PCB/Dish/SAR, Cascade/Spurs & GMP/SAR/STAP/.cf32/Gerber");

            // W4 Robotics: Full 6-DOF RNE, 4-Bar Grashof + S-Curve, D* Lite + Multi-Robot, Zhang/Stereo + PBVS/IBVS, 4-Pt TCP + ISO 13849 PLd
            Full6DofRneResult rne6 = RoboticsPhaseW4Engine.RunFull6DofRneAndComputedTorque(3.5, 20.0);
            MechanismAndSCurveResult mech = RoboticsPhaseW4Engine.SimulateMechanismsAndSCurveLspb(45.0, 90.0);
            DynamicDStarMultiRobotResult dstar = RoboticsPhaseW4Engine.RunDynamicNavigationAndDStarLite(2.3, 1.9);
            RobotVisionLabResult vis = RoboticsPhaseW4Engine.RunRobotVisionZhangStereoAndPbvs(800.0, 120.0);
            IndustrialTcpWorkcellResult tcp = RoboticsPhaseW4Engine.RunIndustrialTcpCalibAndWorkcellAudit(0.45, false);
            SelfTestHost.Check(rne6.RmseDeg < 1.5 && rne6.DiagonalInertiaM.Length == 6 && mech.GrashofClass.Contains("Crank-Rocker")
                && dstar.ReplanSucceeded && dstar.FinalFormationErrM < 0.25 && vis.ReprojectionRmsePx < 1.0 && vis.IbvsPixelErrPx[39] < 2.0
                && tcp.WorkcellIsoPass && tcp.SafetyRelayDualChannelHealthy && tcp.GCodeAndKrlProgram.Contains("TOOL_DATA"),
                "Phase W4 [Robotics]: 6-DOF RNE Computed Torque, 4-Bar+S-Curve, D* Lite+Multi-Robot, Zhang/PBVS Vision & 4-Pt TCP/ISO 13849 PLd");
        }

        private static void TestPhaseX1X2X3X4()
        {
            // X1: Offline Vault, Signed Exam Package, Local Lab Notebook & Academic Course Tree
            SpiceComponentModel[] spiceLib = PhaseX1OfflineVaultAndNotebookEngine.GetStandardSpiceLibrary();
            string edfHdr = PhaseX1OfflineVaultAndNotebookEngine.BuildSyntheticEdfPlusHeader("P01", "EEG", 256, 2, 10);
            string s4p = PhaseX1OfflineVaultAndNotebookEngine.BuildOfflineDifferentialS4pSample();
            OfflineExamPackage exam = PhaseX1OfflineVaultAndNotebookEngine.CreateSignedExamPackage("EX-01", "DSP", "IEEE 1241", 2, 5.0, "sec-x1");
            bool examValid = PhaseX1OfflineVaultAndNotebookEngine.VerifyExamPackage(exam, "sec-x1");
            LabRunRecord r1 = PhaseX1OfflineVaultAndNotebookEngine.RecordRun("DSP", "MNA", "IEEE 141", 5.0, 1.2, "A");
            LabRunRecord r2 = PhaseX1OfflineVaultAndNotebookEngine.RecordRun("DSP", "MNA", "IEEE 141", 4.8, 1.5, "B");
            LabRunComparisonResult diff = PhaseX1OfflineVaultAndNotebookEngine.CompareRuns(r1, r2);
            CourseCurriculumNode[] tree = PhaseX1OfflineVaultAndNotebookEngine.GetAcademicCourseTree();
            SelfTestHost.Check(spiceLib.Length >= 9 && edfHdr.Contains("EDF+C") && s4p.Contains("GHz S MA R 50")
                && examValid && Math.Abs(diff.DeltaPrimary - (-0.2)) < 1e-6 && tree.Length >= 10,
                "Phase X1 (Offline-First Vault & Course Tree): JEDEC/SPICE Lib, EDF+, .s4p, HMAC Exam, Run Diff & Curriculum");

            // X2 DSP: IEEE 141 Step MNA/Thevenin, IEEE 1164/1364 ALU+7Seg, Parseval/BIBO, Polyphase QMF+SST, IEEE 754 Sat/TPDF+MISRA-C, IEC 61000 PQ+EDF+ & Switched-Cap
            StepByStepCircuitResult mnaStep = DspPhaseX2Engine.SolveStepByStepCircuitMna(10.0, 330.0, 680.0, 470.0, 100.0, 0.47, 0.8);
            DigitalLogicSuiteResult alu = DspPhaseX2Engine.RunDigitalLogicSuite(9, 4, 0);
            SignalTheoremsResult thm = DspPhaseX2Engine.VerifySignalTheorems(800.0, 8000.0);
            MultiratePolyphaseQmfResult qmf = DspPhaseX2Engine.RunPolyphaseMultirateQmf(256);
            SynchrosqueezingResult sst = DspPhaseX2Engine.ComputeSynchrosqueezingAndRenyi(1000.0);
            FixedPointCycleAuditResult fp = DspPhaseX2Engine.RunCycleAccurateFixedPointAudit(1.15);
            ThreePhasePqAndEdfResult pq3 = DspPhaseX2Engine.RunEdfBciAndPowerQuality(2.5, 0.15);
            AnalogTwinX2Result sc = DspPhaseX2Engine.RunAnalogTwinX2(1000.0, 50000.0, 3.3);
            SelfTestHost.Check(mnaStep.VThevenin > 6.0 && alu.AluResult4Bit == 13 && alu.VerilogModule.Contains("ocsfft_alu_seg7")
                && thm.ParsevalRelError < 1e-9 && thm.BiboStableOk && qmf.ReconstructionSnrDb > 180.0
                && sst.SstRenyiEntropy <= sst.StftRenyiEntropy + 0.5 && fp.MisraCStm32Snippet.Contains("__SSAT")
                && pq3.PositiveSeqV > 180.0 && sc.DualSlopeMeasuredV > 3.2 && sc.ThermalNoiseRmsUv > 0.0,
                "Phase X2 [DSP IEEE/IEC]: Step MNA/Phasor, ALU+7Seg, Parseval, PR-QMF+SST, MISRA-C, 3-Ph PQ/EDF+ & Switched-Cap");

            double maxQmfAlias = 0.0, maxQmfReconstructionError = 0.0;
            for (int i = 0; i < qmf.AliasError.Length; i++)
                if (Math.Abs(qmf.AliasError[i]) > maxQmfAlias) maxQmfAlias = Math.Abs(qmf.AliasError[i]);
            for (int i = 0; i < qmf.ReconstructionError.Length; i++)
                if (Math.Abs(qmf.ReconstructionError[i]) > maxQmfReconstructionError)
                    maxQmfReconstructionError = Math.Abs(qmf.ReconstructionError[i]);
            SelfTestHost.Check(qmf.AliasError.Length == 256 && qmf.ReconstructionError.Length == 256
                && qmf.AliasCancellationDb >= 200.0 && qmf.ReconstructionSnrDb > 180.0
                && maxQmfAlias < 1e-14 && maxQmfReconstructionError < 1e-10,
                "Phase X2 PR-QMF: alias-branch rejection and finite-record reconstruction are independently bounded",
                string.Format(CultureInfo.InvariantCulture,
                    "S/A={0:F1} dB, recon SNR={1:F1} dB, max alias={2:E2}, max recon error={3:E2}",
                    qmf.AliasCancellationDb, qmf.ReconstructionSnrDb, maxQmfAlias, maxQmfReconstructionError));

            // X3 RF: IEEE 287 Slotted Line, TIMS TP1..TP8, IEEE 145 Coupler/BPF DXF, ITU-R P.530 + G.652 NLSE, IEEE 686 Micro-Doppler/OTFS/.s4p, CISPR 32 LISN & Analog Twin
            SlottedLineResult slot = RfPhaseX3Engine.SimulateSlottedLine(2.4, 100.0, 25.0);
            TimsModularResult tims = RfPhaseX3Engine.RunModularTimWorkbench(1, 18.0);
            MicrowavePassiveDxfResult dxf = RfPhaseX3Engine.DesignMicrowavePassiveWithDxf(0, 2.45);
            FiberNlseAndItuPathResult itu = RfPhaseX3Engine.RunFiberNlseAndMicrowaveProfile(25.0, 7.5, 8.0);
            RadarMicroDopplerOtfsResult rad = RfPhaseX3Engine.RunRadarMicroDopplerAndOtfs(1800.0, 24.0);
            CisprEmcPreComplianceResult emc = RfPhaseX3Engine.RunCisprEmcPreCompliance(150.0, 4.0);
            RfAnalogTwinX3Result rfAna = RfPhaseX3Engine.RunRfAnalogTwinX3(900.0, 970.0, 25.0);
            SelfTestHost.Check(slot.Vswr > 1.8 && Math.Abs(slot.RecoveredZl.Real - 100.0) < 5.0 && tims.EvmPct < 25.0
                && dxf.DxfText.Contains("ENTITIES") && itu.MinFresnelClearancePct > 40.0 && rad.OtfsBer[5] < rad.OfdmBer[5]
                && emc.FreqMhz.Length == 80 && rfAna.ApparentSwrWithFiniteDirectivity > rfAna.TrueSwr,
                "Phase X3 [RF IEEE/ITU/CISPR]: Slotted Line, TIMS TP1..8, DXF Coupler, ITU-R P.530/NLSE, Micro-Doppler/OTFS, CISPR 32 & Analog Twin");

            // X4 Robotics: 8-Branch 6R IK + Singularity, Slider-Crank/Cam/Harmonic, Impedance Drag/C-Space, ORCA/HC-SR04, 3D Workcell ISO 9283 & Analog vs Digital Servo
            EightBranchIkResult ik8 = RoboticsPhaseX4Engine.SolveAll8IkBranchesAndSingularity(0.42, 0.18, 0.34, 25.0);
            MechanismsAndHarmonicResult mechX4 = RoboticsPhaseX4Engine.RunMechanismsAndHarmonicDrive(120.0, 3.0);
            ComplianceAndCSpaceResult comp = RoboticsPhaseX4Engine.RunComplianceDragAndCSpacePlanner(800.0, 4.0);
            SwarmAndBeginnerSensorsResult swm = RoboticsPhaseX4Engine.RunSwarmOrCaAndBeginnerSensors(120.0, 450.0);
            WorkcellAndIso9283Result iso = RoboticsPhaseX4Engine.RunIndustrialWorkcellAndIso9283Audit(75.0, 800.0);
            RoboticsAnalogTwinX4Result robAna = RoboticsPhaseX4Engine.RunRoboticsAnalogTwinX4(18.0, 50.0);
            SelfTestHost.Check(ik8.BranchValid[0] && ik8.BranchValid[7] && ik8.ConditionNumber > 1.0 && mechX4.SliderPosMm.Length == 72
                && comp.RestoringForceN[0] < 0.0 && swm.MinInterRobotDistM > 0.5 && swm.Quadrature4XCounts == 4096
                && iso.Iso9283RepeatabilityMm > 0.0 && iso.Iso9283RepeatabilityMm < 0.25 && iso.MultiVendorProgram.Contains("movel")
                && robAna.AnalogServoPos[99] > 0.8 && robAna.LvdtDemodMvPerMm > 200.0,
                "Phase X4 [Robotics IEEE/ISO]: 8-Branch IK, Mechanisms/Harmonic, Compliance/C-Space, ORCA/HC-SR04, ISO 9283 Workcell & Analog Servo");
        }

        private static void TestPhaseY1Y2Y3()
        {
            // Y1 DSP Tabs 1..10: IEEE 141/315 Delta-Wye+ESL/ESR, BJT Q-Point+Miller, Routh/Nyquist+Analog PID, Bessel/Elliptic E96, AXI4-Stream VCD/Artix-7, IEEE 1241 Histogram, LPC Speech+Speaker Box
            PassiveDeltaWyeAndParasiticResult passive = DspPhaseY1SubLabsEngine.SolvePassiveCircuitAndPhasorY1(1200.0, 1.0, 0.15, 18.0);
            ActiveQPointAndOpAmpResult qpt = DspPhaseY1SubLabsEngine.AnalyzeBjtMosfetQPointAndOpAmpY1(12.0, 2200.0, 2.5, 65.0);
            ControlRouthNyquistResult ctrl = DspPhaseY1SubLabsEngine.AnalyzeControlRouthNyquistAndAnalogPidY1(3.2, 100.0);
            ControlRouthNyquistResult nominalPm = DspPhaseY1SubLabsEngine.AnalyzeControlRouthNyquistAndAnalogPidY1(2.5, 100.0);
            ControlRouthNyquistResult marginalPm = DspPhaseY1SubLabsEngine.AnalyzeControlRouthNyquistAndAnalogPidY1(6.0, 100.0);
            ControlRouthNyquistResult unstablePm = DspPhaseY1SubLabsEngine.AnalyzeControlRouthNyquistAndAnalogPidY1(9.5, 100.0);
            SelfTestHost.Check(Math.Abs(nominalPm.PhaseMarginDeg - 25.65) < 0.02
                && Math.Abs(marginalPm.PhaseMarginDeg) < 1e-8
                && Math.Abs(unstablePm.PhaseMarginDeg - (-11.77)) < 0.02 && unstablePm.RhpPoleCount == 2,
                "X-07: phase margin follows the plant crossover, including marginal and unstable gains");
            AnalogSallenKeyFilterResult flt = DspPhaseY1SubLabsEngine.DesignEllipticBesselAndSallenKeyY1(1000.0);
            SelfTestHost.Check(Math.Abs(flt.E96R1Ohms - 11300.0) < 1e-6
                && Math.Abs(DspPhaseY1SubLabsEngine.DesignEllipticBesselAndSallenKeyY1(1540.0).E96R1Ohms - 7320.0) < 1e-6
                && Math.Abs(DspPhaseY1SubLabsEngine.DesignEllipticBesselAndSallenKeyY1(3300.0).E96R1Ohms - 3400.0) < 1e-6
                && Math.Abs(DspPhaseY1SubLabsEngine.SnapToE96(9950.0) - 10000.0) < 1e-6,
                "X-08: true E96 values and next-decade wrap are selected");
            FpgaVcdAndResourceResult fpga = DspPhaseY1SubLabsEngine.RunFpgaVcdAndResourceAuditY1(21, 1024);
            Ieee1241AdcAuditResult adc = DspPhaseY1SubLabsEngine.RunIeee1241AdcHistogramAndCoherentY1(8, 10000.0, 8.0);
            SpeechLpcAndSpeakerBoxResult spk = DspPhaseY1SubLabsEngine.RunSpeechLpcFormantAndSpeakerBoxY1(135.0, 22.0);
            SelfTestHost.Check(Math.Abs(passive.RY1 - 400.0) < 1e-6 && passive.SelfResonantFreqHz > 5.0e5
                && qpt.MillerLowPoleHz > 0.0 && qpt.MillerHighPoleHz > qpt.MillerLowPoleHz
                && ctrl.PhaseMarginDeg > -180.0 && flt.E96R1Ohms > 100.0 && fpga.AxiVcdText.Contains("aclk")
                && adc.EnobBits > 5.5 && spk.Formant1Hz > 200.0 && spk.PortTuneFbHz > 20.0,
                "Phase Y1 [DSP Independent Tabs IEEE]: Delta-Wye+SRF, Q-Point+Miller, Routh/Nyquist, E96 Sallen-Key, AXI VCD, IEEE 1241 & LPC/Box");

            // Y2 RF Tabs 1..7: Multi-section Finite-Q, LNA K/mu + TDR Bounce, ITU-R P.618 Rain + Bias-T, Line Codes + IRR, Squint/TTD + Coupling, ISAC + OS-CFAR
            MultiSectionFiniteQMatchResult ms = RfPhaseY2SubLabsEngine.ComputeMultiSectionMatchWithFiniteQY2(50.0, 12.5, 2.4, 45.0);
            LnaStabilityAndTdrBounceResult lna = RfPhaseY2SubLabsEngine.AnalyzeLnaStabilityCirclesAndTdrBounceY2(3.2, 75.0);
            SatelliteAndBiasLnaResult sat = RfPhaseY2SubLabsEngine.ComputeSatelliteRainAndBiasLnaY2(12.0, 45.0);
            LineCodeAndAnalogDemodResult lc = RfPhaseY2SubLabsEngine.RunLineCodesAndAnalogDemodY2(0.5, 3.0);
            BeamSquintAndCouplingResult sq = RfPhaseY2SubLabsEngine.AnalyzeBeamSquintAndMutualCouplingY2(10.0, 30.0);
            IsacAndOsCfarResult isac = RfPhaseY2SubLabsEngine.AnalyzeIsacWaveguideFieldsAndEmcY2(40.0, 15.0);
            SelfTestHost.Check(ms.IdealS11Db.Length > 20 && ms.Bandwidth2to1Ghz > 0.1
                && lna.StabilityMu > 0.0 && lna.TdrStepVolts.Length > 10
                && sat.RainAttenDb.Length > 5 && sat.BiasCurrentMa > 0.0
                && lc.ImageRejectionDb > 15.0 && sq.PhaseShifterSquintDeg.Length == sq.TtdTrueSteerDeg.Length
                && isac.CommsRateGbps > 0.0 && isac.OsCfarThreshDb.Length == isac.CaCfarThreshDb.Length,
                "Phase Y2 [RF Independent Tabs IEEE/ITU]: Multi-section Q, Gonzalez K/mu+TDR, ITU-R P.618, LineCodes+IRR, TTD Squint & ISAC/OS-CFAR");

            // Y3 Standalone Bench Tools: Offline Notebook Run History Diff
            PhaseX1OfflineVaultAndNotebookEngine.RecordRun("Y3Test", "RunA", "IEEE 141", 10.0, 20.0, "A");
            PhaseX1OfflineVaultAndNotebookEngine.RecordRun("Y3Test", "RunB", "IEEE 141", 12.5, 18.0, "B");
            string diff = PhaseX1OfflineVaultAndNotebookEngine.CompareLastTwoRuns("Y3Test");
            SelfTestHost.Check(diff.Contains("ΔM1") || diff.Contains("Diff"),
                "Phase Y3 [Bench Tools]: LabNotebookStore CompareLastTwoRuns produces run history diff");
        }

        private static void TestPhaseZ1Z2Z3()
        {
            // Z1 DSP Research Closure: Mutual-L + Sensitivity + .cir, Curve Tracer + SVPWM IEEE 519, Smith Predictor + Phase Portrait, Digital SI + TI-ADC, SOS Quantization + ROC + Biomed DRL + Bearing BPFO
            TransformerAndSensitivityResult tr = DspPhaseZ1ResearchEngine.RunTransformerSensitivityAndSpiceZ1(2.0, 2.0, 0.9, 100.0, 1.0);
            SemiconductorCurveAndSvpwmResult sv = DspPhaseZ1ResearchEngine.RunCurveTracerAndSvpwmZ1(0, 65.0, 0.9);
            NonlinearControlAndSmithPredResult nl = DspPhaseZ1ResearchEngine.RunNonlinearPhasePortraitAndSmithPredZ1(0.45, 1.0, 1.5);
            DigitalSiProtocolAndTiAdcResult si = DspPhaseZ1ResearchEngine.RunDigitalSiProtocolAndTiAdcZ1(2.0, 35.0);
            SosQuantAndSignalsRocResult sq = DspPhaseZ1ResearchEngine.RunSosQuantAndSignalsTheoremsZ1(8, 0.85);
            BiomedDrLAndBearingOrderResult bio = DspPhaseZ1ResearchEngine.RunBiomedDrlAndBearingOrderZ1(1800.0, 10.0);
            SelfTestHost.Check(tr.MutualInductanceMh > 1.7 && tr.SpiceNetlistCir.Contains(".AC DEC")
                && sv.DiffPairCmrrDb > 75.0 && sv.PhaseAVolts.Length == 120 && sv.SpiceLibSnippet.Contains(".MODEL")
                && nl.SmithPredStep.Length == 160 && nl.PhaseX.Length == 160
                && si.DecodedProtocolFrame.Contains("0x5A") && si.TiAdcCalDb.Length == 64
                && sq.LinearityPassed && sq.TimeInvariancePassed && sq.RocInnerRadius > 0.8
                && bio.Ina128CmrrDb >= 100.0 && bio.BpfiHz > bio.BpfoHz,
                "Phase Z1 [DSP Research IEEE/IEC/JEDEC]: Mutual-L/.cir, CurveTracer+SVPWM, SmithPred+VanDerPol, SI+TI-ADC, SOS+ROC & INA128-DRL/Bearing");

            // Z2 RF Research Closure: Double-Stub+Bode-Fano+SMD, LNA NF+12-Term VNA+Doherty, COST-231/LEO Doppler/FEC, Antenna+Radome+.ffe, 2D SAR+Kalman+CISPR 32 3m+ESD
            DoubleStubBodeFanoAndSmdResult ds = RfPhaseZ2ResearchEngine.RunDoubleStubBodeFanoAndSmdZ2(50.0, 75.0, 35.0, 2.4, 3.2, "RO4003C");
            LnaNoiseGainVna12AndDohertyResult lna = RfPhaseZ2ResearchEngine.RunLnaVna12AndDohertyZ2(0.8, 12.0, 4.0);
            PropagationLeoFecAndSuperhetResult pr = RfPhaseZ2ResearchEngine.RunPropagationLeoFecAndSuperhetZ2(2.4, 550.0);
            AntennaRadomeMimoAndFfeResult ant = RfPhaseZ2ResearchEngine.RunAntennaRadomeMimoAndFfeZ2(0, 10.0, 3.5);
            SarRcmcTrackEwAndRadiatedEmcResult sar = RfPhaseZ2ResearchEngine.RunSarTrackEwAndRadiatedEmcZ2(150.0, -8.0);
            SelfTestHost.Check(ds.BodeFanoMaxBwGhz > 0.05 && ds.SubstrateSummary.Contains("RO4003C")
                && lna.DohertyEfficiencyPct[28] > lna.ClassABEfficiencyPct[28] && lna.OfflineS2pSnippet.Contains("BFP740")
                && pr.Ldpc5gBer[20] < pr.ViterbiBer[20] && Math.Abs(pr.LeoDopplerKhz[0]) > 10.0
                && ant.FarFieldBoundaryM > 0.1 && ant.FfePatternExport.Contains("FEKO .ffe")
                && sar.KalmanTrackErrorM[63] < sar.KalmanTrackErrorM[0] && sar.EsdIec61000PulseAmps[2] > 10.0,
                "Phase Z2 [RF Research IEEE/3GPP/ITU/CISPR]: DoubleStub+BodeFano, LNA-NF+Doherty, COST231/LEO/FEC, Radome+.ffe & SAR/Kalman/CISPR32-3m");

            // Z3 Bench Tools & Offline Virtual SCPI Responder (IEEE 488.2 / IEC 61000-4-2 / IEEE 181)
            string idn = PhaseZ3OfflineBenchAndScpiEngine.ExecuteOfflineScpiCommand("*IDN?", 3.3, 1000.0, false);
            string errFault = PhaseZ3OfflineBenchAndScpiEngine.ExecuteOfflineScpiCommand(":SYST:ERR?", 3.3, 1000.0, true);
            ArbStandardPulseResult esd = PhaseZ3OfflineBenchAndScpiEngine.GenerateStandardArbWaveform(0, 256, 100000.0);
            string audit = PhaseZ3OfflineBenchAndScpiEngine.RunBenchStandardAudit("EyeJitter", true, false, 2.0, 0.9);
            SelfTestHost.Check(idn.Contains("IEEE488.2-SCPI99") && errFault.Contains("201")
                && esd.WaveformVolts.Length == 256 && audit.Contains("Offline Physics Twin"),
                "Phase Z3 [Bench & SCPI IEEE 488.2]: Virtual SCPI Responder, IEC 61000-4-2 ESD Arb & Bench Twin/Fault Audit");
        }

        private static void TestPhaseAA1AA2AA3()
        {
            // AA1 DSP Frontier: LDO/Flyback/FOC/IEEE 1159, UKF/Particle/FastICA, ConvStepper/ROC/ZOH, CSD/Gray-FIFO, Live IEEE 10A-10E
            LdoFlybackAndFocMotorResult ldo = DspPhaseAA1FrontierEngine.RunLdoFlybackAndFocMotorAa1(2.5, 0.35, 8.0);
            UkfParticleAndFastIcaResult ukf = DspPhaseAA1FrontierEngine.RunUkfParticleAndFastIcaAa1(0.12, 0.25);
            ConvStepperAndRocResult conv = DspPhaseAA1FrontierEngine.RunConvolutionStepperAndRocAa1(0.65, true, 0.72);
            FpgaCsdGrayFifoResult fpga = DspPhaseAA1FrontierEngine.RunFpgaCsdGrayFifoAndBitGrowthAa1(32, 16);
            Ieee10InteractiveBenchResult i10 = DspPhaseAA1FrontierEngine.RunIeee10InteractiveBenchAa1(0, 1.5, 25.0);
            SelfTestHost.Check(ldo.LdoPsrrDb.Length > 10 && ldo.FocTorqueNm > 0.0 && ldo.Ieee1159EventClass.Contains("IEEE 1159")
                && ukf.UkfRmse >= 0.0 && ukf.IcaSeparationSirDb > 3.0
                && conv.IsBiboStable && conv.ConvOutputCurve.Length == conv.TimeAxis.Length
                && fpga.LutSavingPct > 0.0 && fpga.SafeBusWidthBits >= 16
                && i10.XAxis.Length > 10,
                "Phase AA1 [DSP Frontier]: LDO/Flyback/FOC/1159, UKF/SMC/FastICA, ConvStepper/ROC, CSD/Gray-FIFO & IEEE 10A-10E");

            // AA2 RF Frontier: Klopfenstein+Slotted, Mason+ViaLNA+ClassF, GNSS C/A+SpecAn+Eye, UPA(u,v)+Pol+TE101, CRT+STAP2D+CISPR17
            KlopfensteinAndSlottedGradeResult klop = RfPhaseAA2FrontierEngine.RunKlopfensteinAndSlottedChallengeAa2(50.0, 100.0, 0.08, 75.0, 35.0);
            MasonViaLnaAndClassFAa2ResultBridge mason = RfPhaseAA2FrontierEngine.RunMasonSfgViaLnaAndClassFAa2(0.45, 4.5);
            GnssSpecAnAndRayTraceResult gnss = RfPhaseAA2FrontierEngine.RunGnssGoldCodeAndSpectrumAnalyzerAa2(7, 1.2, 30.0);
            UpaUvPolarizationAndCavityResult upa = RfPhaseAA2FrontierEngine.RunUpaUvGratingPolarizationAndCavityAa2(0.75, 25.0, 2.2, 2.2);
            RadarCrtStap2dAndCispr17Result stap = RfPhaseAA2FrontierEngine.RunRadar2dSarStapCrtAndCispr17Aa2(10.5, 13.0, 4.7, 4.7);
            SelfTestHost.Check(klop.KlopfensteinGammaDb.Length == klop.NormFreqBetaL.Length && klop.StudentScorePct >= 0.0
                && mason.ClassFEfficiencyPct > 65.0 && mason.RollettKWithVia.Length == mason.FreqGhz.Length
                && gnss.PeakCorrSnrDb > 12.0 && gnss.EyeDensityHeatmap.GetLength(0) == 32
                && upa.CavityResonantFreqGhz > 1.0 && upa.CavityUnloadedQ > 100.0
                && stap.StapAngleDopplerDb.GetLength(0) == 24 && stap.UnfoldedRangeKm > 10.0,
                "Phase AA2 [RF Frontier]: Klopfenstein+Slotted, Mason+ViaLNA+ClassF, GNSS C/A+SpecAn+Eye, UPA(u,v)+TE101 & CRT+STAP2D+CISPR17");

            // AA3 Standalone Bench Standards & Offline Exam Package
            OfflineExamPackage pkg = PhaseX1OfflineVaultAndNotebookEngine.CreateSignedExamPackage("AA3-TEST", "DSP/RF", "IEEE Std 1241", 104, 11.5, "k");
            SelfTestHost.Check(PhaseX1OfflineVaultAndNotebookEngine.VerifyExamPackage(pkg, "k"),
                "Phase AA3 [Bench & Offline Exam]: Signed HMAC-SHA256 Offline Exam Package + 14 Bench Twin/Fault Handlers");
        }

        private static void TestPhaseAB1AB2AB3()
        {
            // AB2 Layer-1 DSP: Signals&Systems (Gibbs/Parseval/ZIR+ZSR/Bilinear), Filters (Remez/LimitCycle/LC Ladder), IEEE 1241 DNL/INL+PHAT, Adaptive/ESPRIT, Audio/Biomed/AXI4
            SignalsSystemsAb2Result sig = DspPhaseAB2StandardEngine.RunSignalsSystemsAb2(25, 10000.0, 1200.0);
            FilterAndAnalogLadderAb2Result flt = DspPhaseAB2StandardEngine.RunFilterAndAnalogLadderAb2(41, 0.22, 5.0);
            Ieee1241FullHistAndEmDAb2Result hist = DspPhaseAB2StandardEngine.RunIeee1241FullHistAndEmDAb2(8, 16384, 0.10);
            AdaptiveArrayAndEdgeAb2Result adp = DspPhaseAB2StandardEngine.RunAdaptiveArrayAndEdgeAb2(0.04, 24);
            AudioBiomedAndFpgaAb2Result abf = DspPhaseAB2StandardEngine.RunAudioBiomedAndFpgaAb2(74.0, true);
            SelfTestHost.Check(sig.GibbsOvershootPct > 6.0 && sig.ParsevalEnergyErrorPct < 5.0
                && flt.SosLimitCycleRms < flt.DirectFormLimitCycleRms
                && hist.DnlLsb.Length == 256 && Math.Abs(hist.EstimatedTdoaMs - 1.75) < 0.25
                && adp.RlsMseDb[40] < adp.LmsMseDb[40]
                && Math.Abs(abf.MeasuredHrBpm - 74.0) < 0.1 && abf.CmsisDspHeader.Contains("arm_math.h"),
                "Phase AB2 [DSP IEEE Layer-1]: Gibbs+ZIR/ZSR+Bilinear, Remez+LimitCycle+LC, IEEE1241 DNL/INL+PHAT, RLS/ESPRIT & ECG/AXI4-Stream");

            // AB3 Layer-2 Analog/IC/Power/Digital/Control/Tiered Offline Curriculum
            SemiconductorIcAndGmIdAb3Result ic = AnalogDigitalPhaseAB3Engine.RunSemiconductorIcAndGmIdAb3(12.0, 1000.0, 25.0);
            CircuitsPowerAndConvertersAb3Result pwr = AnalogDigitalPhaseAB3Engine.RunCircuitsPowerAndConvertersAb3(0.45, 5.0, false);
            DigitalLogicBusAndProbeAb3Result dig = AnalogDigitalPhaseAB3Engine.RunDigitalLogicBusAndProbeAb3(true, 1.25);
            ControlLeadLagAndKurtogramAb3Result ctl = AnalogDigitalPhaseAB3Engine.RunControlLeadLagAndKurtogramAb3(0.35, 1650.0);
            string tier = AnalogDigitalPhaseAB3Engine.BuildOfflineTieredCurriculumSummary("M.Sc.");
            SelfTestHost.Check(ic.QPointVceV > 5.0 && ic.PelgromSigmaVthMv > 0.1
                && pwr.IsCcmMode && pwr.Ieee519ThdPct > 0.0
                && dig.CanEyeHeightV < 1.2 && dig.ProbeStatus.Contains("OVER")
                && ctl.PhaseMarginDeg > 45.0 && tier.Contains("IEEE 1241"),
                "Phase AB3 [Analog/Digital/IC Layer-2]: Q-Point/gmId/Pelgrom, Buck CCM/IEEE519, CAN-Term/10X-Probe, Lead-Lag/Kurtogram & Tiered Offline");
        }

        private static void TestPhaseAC1AC2AC3()
        {
            // AC2 DSP Core Engine
            OverlapBlockAnd2dSignalsAc2Result ovl = DspPhaseAC2Engine.RunOverlapBlockAnd2dSignalsAc2(64, 50000.0);
            WaveletDenoiseAndMatchedAc2Result dwt = DspPhaseAC2Engine.RunWaveletDenoiseAndMatchedAc2(0.35, 18.0);
            DualDiracJitterAndCycloAc2Result jit = DspPhaseAC2Engine.RunDualDiracJitterAndCycloAc2(2.8, 16.5, 10.0);
            SpeechHrtfEmgAndSystolicAc2Result sp = DspPhaseAC2Engine.RunSpeechHrtfEmgAndSystolicAc2(142.0, 35.0, 16);
            SelfTestHost.Check(ovl.BlockMaxError < 1e-6 && ovl.RadonPeakAngleDeg > 20.0
                && dwt.SnrAfterDwtDb > dwt.SnrBeforeDb && dwt.MatchedSnrGainDb > 3.0
                && jit.TjAt1e12Ps > jit.DjDualDiracPs && jit.SarInlAfterCalLsb < jit.SarInlBeforeLsb
                && sp.PitchYinHz > 80.0 && sp.SystolicFmaxMhz > 150.0 && sp.VerilogMemHex.Contains("@00"),
                "Phase AC2 [DSP Deep Engine]: Overlap-Add/Radon/SC, DWT VisuShrink/Matched/S-G, IEEE 2414 Dual-Dirac/SCD/DPSS & Speech/HRTF/EMG/Systolic");

            // AC2 RF/Telecom Core Engine
            Enf.OcsFFT.Core.Rf.Ofdm3gppChannelAndPaprAc2Result ofdm = Enf.OcsFFT.Core.Rf.RfPhaseAC2Engine.RunOfdm3gppChannelAndPaprAc2(64, 0.08, 18);
            Enf.OcsFFT.Core.Rf.MassiveMimoNomaAndAnalogPllAc2Result mimo = Enf.OcsFFT.Core.Rf.RfPhaseAC2Engine.RunMassiveMimoNomaAndAnalogPllAc2(64, 4.5);
            SelfTestHost.Check(ofdm.PaprReductionDb > 1.0 && ofdm.ChannelMseLmmseDb < 0.0
                && mimo.MmseSumRateBpsHz[5] > mimo.MrtSumRateBpsHz[5] && mimo.WeaverImageRejectionDb > 25.0 && mimo.NomaSicGainPct > 10.0,
                "Phase AC2 [RF/Telecom Engine]: 802.11ax/3GPP TDL-A LMMSE, SLM PAPR CCDF, Costas, 64-Ant MMSE/ZF/MRT, NOMA SIC & Analog PLL/Weaver IRR");

            // AC3 Analog Noise, Type-III FRA, IEEE 112 Motor, 2-RC Battery, I2C/UART Phy & .ocsproj / IEEE ABET HTML
            AnalogNoiseAndLoopCompAc3Result noise = AnalogDigitalPhaseAC3Engine.RunAnalogNoiseAndLoopCompAc3(1000.0, 0.5, 35.0);
            MotorTestsBatteryAndBusAc3Result bus = AnalogDigitalPhaseAC3Engine.RunMotorTestsBatteryAndBusAc3(400.0, 3.2, true);
            string ocsproj = AnalogDigitalPhaseAC3Engine.ExportOfflineUnifiedProjectOcsproj("TestProj", "R1 n1 0 1k", "B.Sc.", bus.Summary);
            string html = AnalogDigitalPhaseAC3Engine.BuildIeeeAbetHtmlReport("TestReport", "B.Sc.", noise.Summary, "R1 n1 0 1k");
            SelfTestHost.Check(noise.ThermalFloorNvSqrtHz > 2.0 && noise.CompensatedPhaseMarginDeg > 50.0
                && bus.BreakdownTorqueNm > 10.0 && bus.I2c10kRiseNs > 1000.0 && bus.UartBaudErrorPct > 2.5
                && ocsproj.Contains("ENF-OCSPROJ-1.0") && html.Contains("ABET"),
                "Phase AC3 [Analog/Power/Bus/Project]: Noise/Type-III FRA, IEEE 112 Motor, 2-RC Battery, I2C/UART Phy & Offline .ocsproj + IEEE/ABET HTML");
        }

        private static void TestPhaseAD1AD2AD3()
        {
            // AD1 Layer-1 DSP Deep Gap Closure (IEEE 1459/519, 421.5, 1364, 1241/1658, ITU-T G.711, IEC 60601)
            PowerAndAnalogStageAd1Result pwr = DspPhaseAD1DeepEngine.RunPowerElectronicsAndOpAmpCircuitsAd1(400.0, 18.0, 1.2);
            ControlHInfAndPhasePortraitAd1Result ctl = DspPhaseAD1DeepEngine.RunControlHInfFractionalAndPhasePortraitAd1(4.5, 0.75, 10.0);
            MultiRateCeemdanAnd2dAd1Result qmf = DspPhaseAD1DeepEngine.RunMultiRateQmfCeemdanAnd2dAd1(48000.0, 30.0, 5.0);
            RtlSimAndDataConvertersAd1Result rtl = DspPhaseAD1DeepEngine.RunRtlVerilogSimAndDataConvertersAd1(125.0, 15.0, 28.0);
            SpeechCodecKlippelAndIcaAd1Result spk = DspPhaseAD1DeepEngine.RunSpeechCodecsFastIcaHrvAd1(142.0, 4.5);
            SelfTestHost.Check(pwr.PfcPowerFactor > 0.90 && pwr.SwitchingLossWatts > 1.0 && pwr.WienFreqHz > 1000.0
                && ctl.IsRouthStable && ctl.HInfGammaMargin > 1.0 && ctl.RouthTableText.Contains("s^3")
                && qmf.PolyphaseMacsPerSec < qmf.DirectMacsPerSec && qmf.OrderSpectrumDb.Length == 100
                && rtl.MaxClockMhz > 100.0 && rtl.TiAdcSpurReductionDb > 20.0 && rtl.GeneratedVcdSnippet.Contains("$timescale")
                && spk.MosG711 > 3.8 && spk.Ina128DrlCmrrDb > 100.0,
                "Phase AD1 [DSP Deep Layer-1]: SiC/PFC/Class-AB, Hinf/PI^lam/Routh, QMF/ISO18436/BiquadMC, IEEE1364 RTL/TI-ADC & G.711/Klippel/FastICA");

            // AD2 Layer-2 RF/Microwave Deep Gap Closure (IPC-2141, IEEE 287, IEEE 370/802.3ck, 3GPP, IEEE 145/686, CISPR 32)
            Enf.OcsFFT.Core.Rf.DiffPcbBalunAndSmdAd2Result pcb = Enf.OcsFFT.Core.Rf.RfPhaseAD2DeepEngine.RunDifferentialPcbBalunAndSmdAd2(0.25, 0.20, 4.4);
            Enf.OcsFFT.Core.Rf.Vna4PortMixedModeAndLoadPullAd2Result vna = Enf.OcsFFT.Core.Rf.RfPhaseAD2DeepEngine.RunVna4PortMixedModeAndLoadPullAd2(28.0, 1.2);
            Enf.OcsFFT.Core.Rf.Wireless5gNrOpticalAndSpurAd2Result nr = Enf.OcsFFT.Core.Rf.RfPhaseAD2DeepEngine.RunWireless5gNrOpticalAndSpurAd2(480.0, 40.0);
            Enf.OcsFFT.Core.Rf.MomAntennas77GHzRadarAndEmcAd2Result emc = Enf.OcsFFT.Core.Rf.RfPhaseAD2DeepEngine.RunMomAntennas77GHzRadarAndEmcAd2(2.0, 1.5);
            SelfTestHost.Check(pcb.ZDiffOhms > 40.0 && pcb.SmdSelfResonantGhz > 0.3 && pcb.NearEndCrosstalkDb < 0.0
                && vna.ChannelOperatingMarginDb > 2.0 && vna.KurokawaNegResOhms < 0.0 && vna.MaxPaePct > 60.0
                && nr.OpticalOsnrDb > 20.0 && nr.OtfsDopplerGainDb > 2.5
                && emc.Radar77GHzRangeResCm < 10.0 && emc.ShieldingEffectivenessDb > 50.0,
                "Phase AD2 [RF/Microwave Layer-2]: IPC-2141 DiffPCB/SMD-SRF, IEEE370 112G COM/Load-Pull, 5G-LDPC/400G-PAM4 & 77GHz-Radar/CISPR32");

            // AD3 Layer-3 Robotics Deep Gap Closure (IEEE 1872/1451, ISO 9787/15066/9283, ROS2 Nav2, IEC 61131-3, JCGM 100)
            Enf.OcsFFT.Core.Robotics.MechanismsParallelAndDriveAd3Result mech = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAD3DeepEngine.RunMechanismsParallel7DofAndLcpGraspAd3(55.0, 6.0, 8.5);
            Enf.OcsFFT.Core.Robotics.SensorsVisionEskfSafetyAd3Result vis = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAD3DeepEngine.RunSensorsZhangVisionIbvsEskfSafetyAd3(0.8, 0.85, 250.0);
            Enf.OcsFFT.Core.Robotics.NavSlamQuadAndSwarmAd3Result nav = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAD3DeepEngine.RunHybridAStarMppiGraphSlamQuadSwarmAd3(4.5, 0.75);
            Enf.OcsFFT.Core.Robotics.AdaptiveImpedanceIso9283AndCodegenAd3Result iso = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAD3DeepEngine.RunSlotineLiImpedanceIso9283AndCodegenAd3(4.2, 0.35, 380.0);
            SelfTestHost.Check(mech.IsGrashofCrankRocker && mech.StewartConditionNumber > 1.0 && mech.LcpForceClosureMargin > 0.5
                && vis.ZhangFocalPx > 500.0 && vis.HandEyeResidualMm < 1.5 && vis.Iso15066MaxForceN > 0.0
                && nav.MppiClearanceM > 0.8 && nav.LoopClosureErrorCm < 10.0 && nav.CbfMinInterRobotDistM >= 0.75
                && iso.SlotineLiAdaptiveErrDeg[99] < iso.ComputedTorqueErrDeg[99] && iso.EtherCatJitterUs < 5.0 && iso.IndustrialCodePack.Contains("KUKA KRL"),
                "Phase AD3 [Robotics Layer-3]: Grashof/7DOF/LCP/FOC, Zhang/IBVS/ESKF/ISO15066, MPPI/GraphSLAM/SE3/CBF & Slotine-Li/ISO9283/Codegen");
        }

        private static void TestPhaseAE0AE1AE2AE3()
        {
            // AE1 Open Layer-1 DSP (User Expr H(s), IEEE 1364 RTL Evaluator, 2D Shepp-Logan/EMD, IEEE 1057 Sine-Fit + ISO 3382)
            OpenSignalAndTransferAe1Result sig = DspPhaseAE1OpenLabEngine.EvaluateUserSignalAndTransferAe1("0.8*sin(2*pi*50*t)+0.4*cos(2*pi*140*t)", 45.0, 0.35);
            VerilogRtlEvalAe1Result rtl = DspPhaseAE1OpenLabEngine.RunVerilogRtlCycleEvalAe1("always @(posedge clk) count <= count + 1;", 32);
            Radon2dAndEmdAe1Result r2d = DspPhaseAE1OpenLabEngine.RunTrue2dRadonAndEmdAe1(128, 0.05);
            Adc1057AndRoomModeAe1Result adc = DspPhaseAE1OpenLabEngine.RunRealAdc1057SineFitAndRoomAe1(null, 48000.0, 6.2, 4.4, 0.22);
            SelfTestHost.Check(sig.UserSignalXt.Length == 128 && sig.SystemStepYt[127] > 0.5
                && rtl.VcdText.Contains("$timescale") && rtl.FinalRegisterValue > 0
                && r2d.SheppLoganSlice[12, 12] >= 0.0 && r2d.FbpReconstructionPnsrDb > 20.0
                && adc.SineFitEnobBits > 8.0 && adc.Rt60SabineSec > 0.1,
                "Phase AE1 [Open Layer-1 DSP]: Custom Expr+H(s), IEEE1364 RTL Eval, 2D Shepp-Logan/EMD & IEEE1057 Sine-Fit/ISO3382");

            // AE2 Open Layer-2 RF (2D Yee FDTD, IEEE 370 2x-Thru VNA Cal, Bit-by-Bit 5G/SSFM Fiber, Multi-Target CA-CFAR)
            Enf.OcsFFT.Core.Rf.Fdtd2dSandboxAe2Result fdtd = Enf.OcsFFT.Core.Rf.RfPhaseAE2OpenLabEngine.RunInteractive2dFdtdSandboxAe2(true, 4.4, true, 50);
            Enf.OcsFFT.Core.Rf.VnaCalAnd2xThruAe2Result cal = Enf.OcsFFT.Core.Rf.RfPhaseAE2OpenLabEngine.RunReal12TermVnaCalAnd2xThruAe2(38.0, 26.0, 0.16);
            Enf.OcsFFT.Core.Rf.BitByBit5gAndSsfmAe2Result tx = Enf.OcsFFT.Core.Rf.RfPhaseAE2OpenLabEngine.RunBitByBit5gOfdmAndSsfmFiberAe2("IEEE-5G-OFFLINE", 18.0, 60.0);
            Enf.OcsFFT.Core.Rf.MultiTargetCfarRadarAe2Result cfar = Enf.OcsFFT.Core.Rf.RfPhaseAE2OpenLabEngine.RunMultiTargetRadarCfarAe2(64.0, 148.0, 1e-4);
            SelfTestHost.Check(fdtd.PeakEzAmplitude > 0.0 && fdtd.S21TransferDb.Length == 64
                && cal.CalibratedDutS21Db[99] > cal.RawMeasuredS21Db[99]
                && tx.TransmittedBits == 120 && tx.ReceivedText == "IEEE-5G-OFFLINE"
                && cfar.DetectedTargetsCount >= 2,
                "Phase AE2 [Open Layer-2 RF]: 2D Yee FDTD, IEEE370 2x-Thru VNA Cal, Bit-by-Bit Tx/Rx+SSFM & IEEE686 CA-CFAR");

            // AE3 Open Layer-3 Robotics (5-Topology Kinematics, Zhang+Live IBVS, 30-Cycle ISO 9283 + ROS 2 Package)
            Enf.OcsFFT.Core.Robotics.MultiRobotTopologyAe3Result topo = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAE3OpenLabEngine.RunMultiRobotTopology3dAe3(1, 30.0, 42.0, -18.0);
            Enf.OcsFFT.Core.Robotics.ZhangCalibAndIbvsLiveAe3Result ibvs = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAE3OpenLabEngine.RunZhangCalibAndLiveIbvsAe3(0.95, 110.0);
            Enf.OcsFFT.Core.Robotics.Iso9283Cube30AndRos2PackAe3Result iso30 = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAE3OpenLabEngine.RunFull30CycleIso9283AndRos2PackAe3(0.24, 0.12, 3.5);
            SelfTestHost.Check(topo.YoshikawaManipulability > 0.0 && topo.DhTableText.Contains("ISO 9787")
                && ibvs.PixelErrPx[39] < ibvs.PixelErrPx[0] && ibvs.ReprojectionErrPx < 1.0
                && iso30.CycleAxis.Length == 30 && iso30.ExpandedUncertaintyU95Mm > 0.0 && iso30.Ros2PackageManifest.Contains("rclcpp"),
                "Phase AE3 [Open Layer-3 Robotics]: Multi-Topology/Yoshikawa, Zhang+Live IBVS & 30-Cycle ISO9283/GUM+ROS2");
        }

        private static void TestPhaseAF0AF1AF2AF3()
        {
            // AF1 Master Layer-1 (AST Expr + Flip-Slide + OpAmp, Multi-Node Monte Carlo, Q1.N + Swept SpecAn, Multi-Line Verilog + CMOS VTC, CartPole + PCA/KNN)
            SignalsFlipSlideAndAnalogOpAmpAf1Result sig = DspPhaseAF1MasterLabEngine.RunSignalsAstConvAndOpAmpAf1("0.8*sin(2*pi*120*t)+0.4*cos(2*pi*350*t)", 0.55, 1.2);
            MultiNodeMnaMonteCarloAf1Result mc = DspPhaseAF1MasterLabEngine.RunMultiNodeMonteCarloSpiceAf1(470.0, 1.0, 5.0);
            QuantizedFilterAndSweptSpecAf1Result qf = DspPhaseAF1MasterLabEngine.RunFixedPointFilterAndSweptSpecAf1(10, 45.0, 25.0);
            MultiLineVerilogAndCmosVtcAf1Result rtl = DspPhaseAF1MasterLabEngine.RunMultiLineVerilogAndCmosVtcAf1(null, 3.3);
            CartPoleSignalMlAnd4fAf1Result ml = DspPhaseAF1MasterLabEngine.RunCartPoleSignalMlAnd4fAf1(8.5, 1850.0);
            SelfTestHost.Check(sig.ConvYt.Length == 128 && sig.AnalogGbwErrorPct >= 0.0
                && mc.YieldPassPct >= 0.0 && mc.WorstMaxMagDb[0] >= mc.WorstMinMagDb[0]
                && qf.PoleMaxRadius < 1.0 && qf.AnalogSweptSpecDb.Length == 96
                && rtl.ParsedAssignCount >= 1 && rtl.NoiseMarginHighV > 1.0
                && !string.IsNullOrEmpty(ml.PredictedBearingFault) && ml.Optical4fMask2D[12, 12] > 0.5,
                "Phase AF1 [Master Layer-1 DSP]: AST+FlipSlide+OpAmp, MonteCarlo N=50, Q1.10+SweptSpecAn, MultiLine RTL+VTC & CartPole+PCA/KNN");

            // AF2 Master Layer-2 (E12 SMD + Touchstone .s2p, 2D FDTD Matrix + AM/FM vs QPSK, 2D Range-Doppler + CISPR32 + ITU-T G.652)
            Enf.OcsFFT.Core.Rf.SmdE24AndTouchstoneVnaAf2Result smd = Enf.OcsFFT.Core.Rf.RfPhaseAF2MasterLabEngine.RunSmdE24AndTouchstoneSoltAf2(3.1, 1.4, null);
            Enf.OcsFFT.Core.Rf.FdtdMatrixAndCommsCompareAf2Result fdtd = Enf.OcsFFT.Core.Rf.RfPhaseAF2MasterLabEngine.RunFdtdMatrixAndAnalogDigitalCommsAf2(4.4, 75.0);
            Enf.OcsFFT.Core.Rf.Radar2dEmcAndOpticalSsfmAf2Result rad = Enf.OcsFFT.Core.Rf.RfPhaseAF2MasterLabEngine.RunRadar2dEmcAndOpticalSsfmAf2(1.8, true, 80.0);
            SelfTestHost.Check(smd.TouchstonePointsParsed == 3 && smd.SnappedInductorNh > 0.0
                && fdtd.EzField2D[18, 18] != 0.0 && fdtd.AnalogFmSnrOutDb[29] > fdtd.AnalogAmSnrOutDb[29]
                && rad.RangeDoppler2dMap[8, 17] > rad.RangeDoppler2dMap[0, 0] && rad.Pulse100KmMw[32] > 0.0,
                "Phase AF2 [Master Layer-2 RF]: E12 SMD+Touchstone .s2p, 2D FDTD+AM/FM vs QPSK & 2D Range-Doppler/CISPR32/G.652");

            // AF3 Master Layer-3 + AF4 Certificate (Custom DH + Payload I2t, Wrist IBVS + ISO15066 Body, Complete ROS2/URDF/KRL/RAPID + Cert HTML)
            Enf.OcsFFT.Core.Robotics.CustomDhAndMotorThermalAf3Result dh = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAF3MasterLabEngine.RunCustomDhPayloadAndAnalogServoAf3(null, null, 5.5, 0.14);
            Enf.OcsFFT.Core.Robotics.WristIbvsOpticalAndIso15066Af3Result vis = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAF3MasterLabEngine.RunWristIbvsOpticalAndIso15066Af3(1, 0.45, 8.0);
            Enf.OcsFFT.Core.Robotics.OfflineRos2AndUrdfAf3Result ros = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAF3MasterLabEngine.BuildCompleteOfflineRos2AndIndustrialPackAf3("ocsfft_arm", 0.42, 0.38);
            string cert = Enf.OcsFFT.Core.Education.LabCertificateAf4Engine.BuildOfflineCertificateHtml("Test", "Eng", "IEEE 1241", 10.5, 9.0, "ENOB", true);
            SelfTestHost.Check(dh.JointTorqueNm.Length == 60 && dh.ThermalI2tPct > 0.0
                && vis.Corner1ErrPx[39] < vis.Corner1ErrPx[0] && vis.Iso15066PermittedForceN == 140.0
                && ros.GeneratedUrdfXml.Contains("<robot") && ros.KukaKrlSrc.Contains("PTP") && cert.Contains("PASS"),
                "Phase AF3/AF4 [Master Layer-3 Robotics & Offline Cert]: Custom DH+I2t, Wrist IBVS+ISO15066, ROS2/URDF/KRL & HTML Cert");
        }

        private static void TestPhaseAG0AG1AG2AG3()
        {
            // AG1 Parametric Layer-1 DSP (Arbitrary H(s), Multi-Node MNA @ Temp, CSV Signal-ML, True 2D-DFT & 4f)
            ArbitraryTransferAg1Result hs = DspPhaseAG1ParametricEngine.SolveArbitraryTransferAndAnalogComputerAg1(new[] { 100.0 }, new[] { 1.0, 6.0, 100.0 }, 1.5);
            GeneralMultiNodeMnaAg1Result mna = DspPhaseAG1ParametricEngine.SolveGeneralMultiNodeNonlinearMnaAg1(null, 55.0);
            CsvSignalMlAg1Result ml = DspPhaseAG1ParametricEngine.RunCsvSignalMlFaultDiagnosisAg1(
                "0.14,0.20,2.9,Healthy\n0.16,0.22,2.95,Healthy\n0.18,0.23,3.0,Healthy\n0.21,0.25,3.1,Healthy\n"
                + "1.40,2.8,5.4,InnerRace\n1.48,2.95,5.55,InnerRace\n1.55,3.1,5.7,InnerRace\n1.62,3.3,5.9,InnerRace\n"
                + "2.55,5.0,7.2,OuterRace\n2.62,5.2,7.35,OuterRace\n2.70,5.4,7.5,OuterRace\n2.80,5.6,7.8,OuterRace");
            Image2dFftAnd4fAg1Result im = DspPhaseAG1ParametricEngine.Run2dImageFftAnd4fCorrelatorAg1(null, 0.45);
            SelfTestHost.Check(hs.IsBibStable && hs.StepResponse.Length == 128 && hs.AnalogOpAmpStep.Length == 128
                && mna.NewtonIterations >= 1 && mna.NodeVoltagesDc[2] > 0.1
                && ml.AccuracyPct >= 60.0 && ml.MeanHotellingT2 > 0.0
                && im.PsnrDb > 10.0,
                "Phase AG1 [Parametric Layer-1 DSP]: Arbitrary H(s)+OpAmp, MultiNode MNA @ Temp, CSV Signal-ML & 2D-DFT 4f");

            // AG2 Parametric Layer-2 RF (4-Step VNA SOLT Wizard, User-Grid 2D FDTD, Configurable 5G Hamming(7,4), User Targets Range-Doppler)
            Enf.OcsFFT.Core.Rf.VnaSolt4StepWizardAg2Result vna = Enf.OcsFFT.Core.Rf.RfPhaseAG2ParametricEngine.RunInteractiveVnaSolt4StepWizardAg2(4, null);
            Enf.OcsFFT.Core.Rf.Fdtd2dSandboxAe2Result fdtd = Enf.OcsFFT.Core.Rf.RfPhaseAG2ParametricEngine.RunUserGrid2dFdtdAg2(null, 4.4, 50);
            Enf.OcsFFT.Core.Rf.Configurable5gAndAnalogAg2Result tx = Enf.OcsFFT.Core.Rf.RfPhaseAG2ParametricEngine.RunConfigurable5gFecAndAnalogAg2("IEEE-AG2", 2, true, 14.0, 75.0);
            Enf.OcsFFT.Core.Rf.UserTargetsRangeDopplerAg2Result rd = Enf.OcsFFT.Core.Rf.RfPhaseAG2ParametricEngine.RunUserTargetsRangeDopplerCfarAg2("65,14;145,-18", 1e-4);
            SelfTestHost.Check(vna.CompletedStep == 4 && double.IsNaN(vna.CalibratedS21Db[47])
                && fdtd.PeakEzAmplitude > 0.0
                && tx.CorrectedBitErrors <= tx.RawBitErrors && tx.AnalogFmSnrOutDb > tx.AnalogAmSnrOutDb
                && rd.DetectionsCount >= 2,
                "Phase AG2 [Parametric Layer-2 RF]: 4-Step SOLT Wizard, User-Grid FDTD, Configurable 5G FEC & User Range-Doppler");

            // AG3 Parametric Layer-3 Robotics (Arbitrary N-DOF D-H Solver, Live SLAM + Quad SE(3) + 3-Robot CBF)
            Enf.OcsFFT.Core.Robotics.ArbitraryDhTableAg3Result dh = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAG3ParametricEngine.SolveArbitraryDhTableAg3(
                new[] { 0.42, 0.38, 0.18 }, null, null, new[] { 35.0, 48.0, -25.0 }, 5.5);
            Enf.OcsFFT.Core.Robotics.LiveSlamAndSwarmAg3Result slam = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAG3ParametricEngine.RunLiveSlamAndSwarmCbfAg3(40, 0.35, 4.5, 0.85);
            SelfTestHost.Check(dh.JointCount == 3 && dh.YoshikawaIndex > 0.0 && dh.PeakJointTorqueNm > 0.0
                && slam.CoveragePct > 10.0 && slam.SwarmMinSepM[20] >= 0.85 && slam.QuadAltM[39] > 3.5,
                "Phase AG3 [Parametric Layer-3 Robotics]: Arbitrary N-DOF D-H, Live Occupancy SLAM + UAV SE(3) + Swarm CBF");
        }

        private static void TestPhaseAH0AH1AH2AH3()
        {
            // AH1 Zero-Gap Layer-1 (True NxN MNA, Partial Fraction + ROC, IEEE 1241 DNL/INL + IEEE 1459, Testbench + CDC MTBF, Pan-Tompkins + Wavelet)
            TrueNxNMnaAh1Result mna = DspPhaseAH1ZeroGapEngine.SolveTrueNxNSpiceMatrixMnaAh1(null, 35.0);
            PartialFractionRocAh1Result pfe = DspPhaseAH1ZeroGapEngine.ComputePartialFractionAndRocAh1(new[] { 10.0, 20.0 }, new[] { 1.0, 5.0, 6.0 }, true);
            Ieee1241And1459PowerAh1Result pwr = DspPhaseAH1ZeroGapEngine.RunIeee1241DnlInlAndIeee1459PowerAh1(8, 3.5, 14.2);
            TestbenchCdcMtbfAh1Result tb = DspPhaseAH1ZeroGapEngine.RunVerilogTestbenchAndCdcMtbfAh1("0,1,1,0,1,0,1,1", 100.0, 125.0);
            PanTompkinsWaveletAh1Result ecg = DspPhaseAH1ZeroGapEngine.RunPanTompkinsEcgAndWaveletShrinkageAh1(null, 250.0, 0.12);
            SelfTestHost.Check(mna.NodeCount >= 3 && mna.NewtonSteps >= 1
                && pfe.Residues.Length == 2 && pfe.RocRegion.Contains("Re(s)")
                && pwr.MaxDnlLsb < 1.0 && pwr.Ieee1459PowerFactor > 0.85
                && tb.CdcMtbfYears > 1.0 && tb.VcdText.Contains("$timescale")
                && ecg.DetectedQrsCount >= 1 && ecg.SnrImprovementDb > 0.0,
                "Phase AH1 [Zero-Gap Layer-1 DSP]: True NxN MNA, Partial-Fraction ROC, IEEE1241/1459, Testbench+CDC & Pan-Tompkins+Wavelet");

            // AH2 Zero-Gap Layer-2 (TRL + Edge-Coupled BPF, MIMO Water-Fill + CFO + Ambiguity Surface)
            Enf.OcsFFT.Core.Rf.TrlAndEdgeCoupledFilterAh2Result trl = Enf.OcsFFT.Core.Rf.RfPhaseAH2ZeroGapEngine.RunTrlAndEdgeCoupledFilterAh2(28.0, 12.0, 3.55);
            Enf.OcsFFT.Core.Rf.MimoWaterfillAndAmbiguityAh2Result mimo = Enf.OcsFFT.Core.Rf.RfPhaseAH2ZeroGapEngine.RunMimoWaterfillCfoAndAmbiguityAh2(4, 15.0, 2);
            SelfTestHost.Check(trl.SectionGapMm[0] > 0.0 && trl.EdgeCoupledS21Db.Length == 80
                && mimo.MimoCapacityBpsHz[31] > mimo.SisoCapacityBpsHz[31] && mimo.PeakSidelobeDb < -20.0,
                "Phase AH2 [Zero-Gap Layer-2 RF]: IEEE287 TRL+EdgeCoupled BPF, 4x4 MIMO Water-Fill & Barker-13 Ambiguity");

            // AH3 Zero-Gap Layer-3 (N-Link RNE, Zhang Calibration SVD, Ackermann + Nav2 Costmap Inflation)
            Enf.OcsFFT.Core.Robotics.GeneralNLinkRneAh3Result rne = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAH3ZeroGapEngine.RunGeneralNLinkRneDynamicsAh3(
                new[] { 0.42, 0.38, 0.18 }, null, null, new[] { 35.0, 48.0, -25.0 }, 5.5);
            Enf.OcsFFT.Core.Robotics.ZhangCalibSvdAh3Result zh = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAH3ZeroGapEngine.RunRealZhangSvdCalibrationAh3(8, 0.25);
            Enf.OcsFFT.Core.Robotics.AckermannNav2Ah3Result ack = Enf.OcsFFT.Core.Robotics.RoboticsPhaseAH3ZeroGapEngine.RunAckermannMpcAndNav2InflationAh3(null, 28.0, 4.2);
            SelfTestHost.Check(rne.RneTorqueNm[0] > rne.RneTorqueNm[2] && rne.TotalKineticEnergyJ > 0.0
                && zh.FxPx > 700.0 && zh.MeanReprojErrPx < 2.0
                && ack.MinTurningRadiusM > 2.0 && ack.InflatedCostmap24[10, 11] > 50.0,
                "Phase AH3 [Zero-Gap Layer-3 Robotics]: N-Link RNE, Zhang SVD Calibration & Ackermann+Nav2 Inflation");
        }
        private static void TestReportV11Guards()
        {
            SelfTestHost.Section("Report v11: invalid data cannot become a PASS");
            CircuitSpec rc = CircuitLabEngine.Describe(CircuitTopology.RcSeries,
                CircuitOutputNode.Primary, 1000.0, 1e-3, 1e-6);
            Complex dc = CircuitLabEngine.TransferFunction(rc, Complex.Zero);
            SelfTestHost.Check(Math.Abs(dc.Real - 1.0) < 1e-12 && dc.Imaginary == 0,
                "v11/1 RC DC is the analytic limit, not NaN");
            TrueNxNMnaAh1Result floating = DspPhaseAH1ZeroGapEngine.SolveTrueNxNSpiceMatrixMnaAh1(
                "V1 1 2 DC 1\nR1 1 0 1000\nR2 2 0 1000", 25);
            SelfTestHost.Check(Math.Abs((floating.NodeVoltagesDc[1] - floating.NodeVoltagesDc[2]) - 1.0) < 0.01,
                "v11/2-3 named DC syntax and complete floating-source Norton stamp");
            bool rejected = false;
            try { VivadoVerificationEngine.VerifyFftWithVivado(new double[8], null, null, null, 48000); }
            catch (ArgumentException) { rejected = true; }
            SelfTestHost.Check(rejected, "v11/8 null DUT output cannot be verified");
            var silent = VivadoVerificationEngine.VerifyFftWithVivado(
                new double[8], null, new double[8], null, 48000);
            SelfTestHost.Check(silent.Verdict == VerdictStatus.Fail && double.IsNaN(silent.ComplexEvmPct),
                "v11/8 silent reference has undefined relative EVM, not Pass");
            var mixed = FpgaMixedSignalEngine.SimulateMixedSignalSampling(new MixedSignalConfig {
                SampleRateHz=1000, SignalFreqHz=100, SignalFreq2Hz=0,
                UseAntiAliasing=true, AntiAliasCutoffHz=1e6, DurationMs=10 });
            bool allFinite = true;
            foreach (double x in mixed.AntiAliasedV)
                if (double.IsNaN(x) || double.IsInfinity(x)) allFinite = false;
            SelfTestHost.Check(allFinite, "v11/11 anti-alias model stays finite at 1 MHz cutoff");
            bool shortAudioRejected = false;
            try { AudioLabEngine.AnalyzeSignalMetrics(new double[32], 48000); }
            catch (ArgumentException) { shortAudioRejected = true; }
            SelfTestHost.Check(shortAudioRejected, "v11/14 short audio rejects before FFT access");
            var unstable = DspPhaseAG1ParametricEngine.SolveArbitraryTransferAndAnalogComputerAg1(
                new[] { 1.0 }, new[] { 1.0, 1.0, 1.0, 2.0 }, 1.0);
            SelfTestHost.Check(!unstable.IsBibStable,
                "v11/28 Routh first column 1,1,-1,2 cannot pass BIBO");
            double[] tone = new double[48000];
            for (int i = 0; i < tone.Length; i++) tone[i] = Math.Sin(Math.PI * i / 2.0);
            double goertzel = IeeeDspStandardsEngine.AnalyzeGoertzelBank(tone, 48000,
                new[] { 12000.0 })[0];
            SelfTestHost.Check(Math.Abs(goertzel) < 0.05,
                "v11/25 48k-sample Goertzel has no Int32 overflow");
            var dcTone = new double[128];
            var nyquistTone = new double[128];
            for (int i = 0; i < 128; i++)
            {
                dcTone[i] = 1.0;
                nyquistTone[i] = (i & 1) == 0 ? 1.0 : -1.0;
            }
            double dcDb = IeeeDspStandardsEngine.AnalyzeGoertzelBank(dcTone, 48000, new[] { 0.0 })[0];
            double nyquistDb = IeeeDspStandardsEngine.AnalyzeGoertzelBank(nyquistTone, 48000, new[] { 24000.0 })[0];
            SelfTestHost.Check(Math.Abs(dcDb) < 0.05 && Math.Abs(nyquistDb) < 0.05,
                "v11/25 Goertzel DC/Nyquist endpoint amplitudes are 0 dB, not +6 dB");
            bool fakeCsvRejected = false;
            try { DspPhaseAG1ParametricEngine.RunCsvSignalMlFaultDiagnosisAg1("not,a,dataset"); }
            catch (ArgumentException) { fakeCsvRejected = true; }
            SelfTestHost.Check(fakeCsvRejected, "v11/32 invalid CSV never becomes fabricated N=3");
            // Source-only until .NET/WPF and independent golden runs exist.
            double halfOver = IeeeDspStandardsEngine.QuantizeMantissa(65536.0, 10);
            double halfTie = IeeeDspStandardsEngine.QuantizeMantissa(Math.Pow(2, -25), 10);
            double halfSub = IeeeDspStandardsEngine.QuantizeMantissa(Math.Pow(2, -24), 10);
            SelfTestHost.Check(double.IsPositiveInfinity(halfOver) && halfTie == 0.0
                && halfSub == Math.Pow(2, -24),
                "v11/20 binary16 overflow, subnormal, and ties-to-even boundary");
            bool badSchedule = false;
            try { DspLabAdvancedEngine.SimulateXfftScaleSchedule(
                new double[8], null, 16, false, new[] { 2, 2, 0 }); }
            catch (ArgumentException) { badSchedule = true; }
            SelfTestHost.Check(badSchedule, "v11/10 unencodable SCALE_SCH pair rejected");
            double[] wave = new double[65];
            for (int i = 0; i < wave.Length; i++) wave[i] = Math.Sin(i * 0.23);
            double lambda, gain;
            double[] cleaned = IeeeDspStandardsEngine.RunWaveletDenoise(wave, 2, out lambda, out gain);
            SelfTestHost.Check(cleaned.Length == wave.Length && !double.IsNaN(cleaned[64])
                && double.IsNaN(gain),
                "v11/24 non-power-of-two extension/crop, no invented SNR gain");
            var vnaUncal = Enf.OcsFFT.Core.Rf.RfPhaseAG2ParametricEngine.RunInteractiveVnaSolt4StepWizardAg2(4, null);
            var trlUncal = Enf.OcsFFT.Core.Rf.RfPhaseAH2ZeroGapEngine.RunTrlAndEdgeCoupledFilterAh2(28, 12, 3.55);
            SelfTestHost.Check(double.IsNaN(vnaUncal.CalibratedS21Db[0])
                && double.IsNaN(trlUncal.TrlCalibratedS21Db[0]),
                "v11 RF1-2 missing complex standards cannot yield calibrated S21");
            var silentMixer = DigitalSignalMixer.ProcessMix(new[] { new double[256] },
                new double[][] { null }, new[] { new MixerChannelConfig { Enabled = true } },
                new MixerFxConfig { NormalizeMinus1Dbfs = false }, 48000);
            SelfTestHost.Check(double.IsNaN(silentMixer.StereoCorrelation),
                "v11/35 zero-energy stereo correlation is undefined");
            double[] xArt, yArt;
            ParametricXyArt.Build(0, 512, 1, 0, 0.8, 0.8, 0, 0, 0, out xArt, out yArt);
            SelfTestHost.Check(xArt.Length == yArt.Length && xArt.Length == 512
                && Math.Abs(xArt[0] - xArt[511]) < 0.02,
                "XY Art heart has two coherent 512-point closed-loop DAC tables");
            for (int shape = 0; shape < 8; shape++)
            {
                double[] xPair, yPair;
                ParametricXyArt.Build(shape, 1024, 2, 0, 0.8, 0.8, 0, 0, 17,
                    out xPair, out yPair);
                bool closed = xPair.Length == yPair.Length && xPair.Length == 1024;
                for (int k = 0; k < 512 && closed; k++)
                    closed = Math.Abs(xPair[k] - xPair[k + 512]) < 1e-9
                        && Math.Abs(yPair[k] - yPair[k + 512]) < 1e-9
                        && Math.Abs(xPair[k]) <= 1 && Math.Abs(yPair[k]) <= 1;
                SelfTestHost.Check(closed,
                    "XY Art shape " + shape + " is bounded and repeats its two-axis orbit on both turns");
            }
            double[] starX, starY, heartX, heartY, butterflyX, butterflyY;
            ParametricXyArt.Build(2, 1024, 1, 0, 0.8, 0.8, 0, 0, 0,
                out starX, out starY);
            ParametricXyArt.Build(0, 1024, 1, 0, 0.8, 0.8, 0, 0, 0,
                out heartX, out heartY);
            ParametricXyArt.Build(3, 1024, 1, 0, 0.8, 0.8, 0, 0, 0,
                out butterflyX, out butterflyY);
            double starTip = Math.Sqrt(starX[0] * starX[0] + starY[0] * starY[0]);
            // The inner vertex is at 36° (index ~102), NOT halfway along
            // the outer-to-inner edge (index 51). The old index measured
            // radius ~0.55, so tip/edge ~1.46 falsely failed a good star.
            double starValley = Math.Sqrt(starX[102] * starX[102] + starY[102] * starY[102]);
            SelfTestHost.Check(starTip > 2 * starValley,
                "XY star outer/inner vertex radius ratio exceeds two");
            SelfTestHost.Check(heartY[0] > heartY[512],
                "XY heart notch is above its bottom cusp");
            SelfTestHost.Check(Math.Abs(butterflyX[0] - butterflyX[1023]) < 0.06
                && Math.Abs(butterflyY[0] - butterflyY[1023]) < 0.06,
                "XY butterfly has a small loop seam");
            var xyClock = DacClock.Solve(240000000, 200, 512, 1);
            SelfTestHost.Check(xyClock.Path != "refused" && Math.Abs(xyClock.Fs - 102400) < 20
                && Math.Abs(xyClock.Fout - 200) < 0.05,
                "XY figure target 200 turns/s at 512 points plans 102.4 kS/s on both channels");
            bool xyAliasedRefused = false;
            try { ParametricXyArt.Build(2, 32, 2, 0, 0.8, 0.8, 0, 0, 0, out xArt, out yArt); }
            catch (ArgumentException) { xyAliasedRefused = true; }
            SelfTestHost.Check(xyAliasedRefused, "XY Art star refuses fewer than 64 samples per turn");
            var compiledXy = ExpressionEvaluator.Compile("sin(a)+p", "p", "a");
            var inputsXy = new[] { 0.25, Math.PI / 2.0 };
            SelfTestHost.Check(Math.Abs(compiledXy.Evaluate(0, 0, 48000, inputsXy) - 1.25) < 1e-12,
                "XY formula compiler binds phase variables and evaluates without reparsing");
            double[] customX, customY;
            ParametricXyArt.BuildCustom("cos(a)", "sin(a)", 512, 2, 48000,
                0, 0.8, 0.8, 0, 0, out customX, out customY);
            bool customRepeated = customX.Length == 512 && customY.Length == 512;
            for (int i = 0; i < 256 && customRepeated; i++)
                customRepeated = Math.Abs(customX[i] - customX[i + 256]) < 1e-12
                    && Math.Abs(customY[i] - customY[i + 256]) < 1e-12;
            SelfTestHost.Check(customRepeated && Math.Abs(customX[0] - 0.8) < 1e-12,
                "XY user formulas build a repeated, synchronized two-channel orbit");
            bool openRejected = false, nonfiniteRejected = false, outsideRejected = false;
            try { ParametricXyArt.BuildCustom("p", "sin(a)", 512, 1, 48000,
                0, 0.8, 0.8, 0, 0, out customX, out customY); }
            catch (ArgumentException) { openRejected = true; }
            try { ParametricXyArt.BuildCustom("1/(sin(a)-1)", "sin(a)", 512, 1, 48000,
                0, 0.8, 0.8, 0, 0, out customX, out customY); }
            catch (ArgumentException) { nonfiniteRejected = true; }
            try { ParametricXyArt.BuildCustom("2*cos(a)", "sin(a)", 512, 1, 48000,
                0, 0.8, 0.8, 0, 0, out customX, out customY); }
            catch (ArgumentException) { outsideRejected = true; }
            SelfTestHost.Check(openRejected && nonfiniteRejected && outsideRejected,
                "XY custom formula refuses open seams, non-finite samples and out-of-range DAC codes");
            bool invalidFormulaRejected = false, fractionalOrbitRejected = false;
            try { ParametricXyArt.BuildCustom("sin(", "sin(a)", 512, 1, 48000,
                0, 0.8, 0.8, 0, 0, out customX, out customY); }
            catch (FormatException) { invalidFormulaRejected = true; }
            try { ParametricXyArt.BuildCustom("cos(a)", "sin(a)", 511, 2, 48000,
                0, 0.8, 0.8, 0, 0, out customX, out customY); }
            catch (ArgumentException) { fractionalOrbitRejected = true; }
            SelfTestHost.Check(invalidFormulaRejected && fractionalOrbitRejected,
                "XY custom formula rejects malformed syntax and non-integral samples per turn");
        }
    }
}
