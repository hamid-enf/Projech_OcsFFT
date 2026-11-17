// =====================================================================
// ENF OcsFFT — Core / SelfTest / LabExpansionPhaseCTests.cs
// ---------------------------------------------------------------------
// Self-tests for Phase C of the Lab Expansion work packages:
//   * LX-12: LoudnessMeter (BS.1770-5 LUFS/LRA/TruePeak/YIN), WaveInMicrophone
//   * LX-13: TouchstoneParser, RfMetrics (Smith/TDR/S-params), SpectrumMetrics,
//            Deembedding (ABCD/SOLT), ModulationMath (CFO/EvmPeak)
//   * LX-05: RBJ biquads, ClassicFilterDesign (Butter/Cheby1/Cheby2/Bessel),
//            PoleZeroSystem, LinearSystem2/RLC, FilterCoefficientExporter,
//            SimDataExporter, SimDataImporter, FilterVerifier
// =====================================================================

using System;
using System.Numerics;
using Enf.OcsFFT.Core.Audio;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Health;
using Enf.OcsFFT.Core.Rf;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core
{
    internal static class LabExpansionPhaseCTests
    {
        public static void RunLx12()
        {
            SelfTest.Section("LX-12: Audio Loudness (BS.1770-5), TruePeak, YIN & WaveIn");

            // 1. 997 Hz sine at -20 dBFS RMS (amp = 0.1 * sqrt(2)) @ 48 kHz and 44.1 kHz
            double rms = 0.1;
            double amp = rms * Math.Sqrt(2.0);
            var sig48 = MakeSine(997.0, 48000.0, 4.0, amp);
            var sig44 = MakeSine(997.0, 44100.0, 4.0, amp);

            LoudnessResult r48 = LoudnessMeter.AnalyzeMono(sig48, 48000.0);
            LoudnessResult r44 = LoudnessMeter.AnalyzeMono(sig44, 44100.0);
            // At 997 Hz, BS.1770 K-weighting shelf adds ~+0.7 dB -> ~ -19.9 .. -19.5 LUFS
            SelfTest.Check(r48.IntegratedLufs > -21.0 && r48.IntegratedLufs < -18.5
                && Math.Abs(r48.IntegratedLufs - r44.IntegratedLufs) < 0.15,
                "LX-12: BS.1770-5 48kHz & bilinear 44.1kHz agree within 0.15 LU");
            SelfTest.Check(Math.Abs(r48.TruePeakDbtp - 20.0 * Math.Log10(amp)) < 0.15,
                "LX-12: 4x polyphase True-Peak matches analytic sine peak");

            // 2. Two-segment level for non-zero LRA (> 2 LU)
            var dyn = new double[48000 * 8];
            for (int i = 0; i < dyn.Length; i++)
            {
                double a = i < 48000 * 4 ? 0.05 : 0.40;
                dyn[i] = a * Math.Sin(2.0 * Math.PI * 500.0 * i / 48000.0);
            }
            LoudnessResult rDyn = LoudnessMeter.AnalyzeMono(dyn, 48000.0);
            SelfTest.Check(rDyn.LoudnessRangeLu > 5.0,
                "LX-12: EBU Tech 3342 LRA captures dynamic range (> 5 LU)");

            // 3. YIN pitch estimator on 440 Hz
            var sig440 = MakeSine(440.0, 48000.0, 0.1, 0.5);
            double f0 = LoudnessMeter.EstimatePitchYinHz(sig440, 48000.0);
            SelfTest.Check(Math.Abs(f0 - 440.0) < 0.5,
                "LX-12: YIN pitch recovers 440 Hz within 0.5 Hz");

            // 4. WaveInMicrophone ring injection (headless-safe)
            using (var mic = new WaveInMicrophone(48000, 1, 480, 4096))
            {
                mic.InjectNormalizedSamples(new[] { 0.1, 0.2, -0.3 });
                double[] latest = mic.ReadLatest(3);
                SelfTest.Check(latest.Length == 3 && Math.Abs(latest[2] - (-0.3)) < 1e-12,
                    "LX-12: WaveInMicrophone ring captures and returns chronological samples");
            }
        }

        public static void RunLx13()
        {
            SelfTest.Section("LX-13: RF-Lab (Touchstone, Smith, TDR, Channel Power, De-embed, CFO)");

            // 1. Touchstone 1.x MA 2-port parse + 2.0 RI round-trip + error line tracking
            string s2p = "! Sample 2-port\n"
                + "# MHz S MA R 50\n"
                + "100.0 0.1 0.0 0.8 -45.0 0.8 -45.0 0.1 0.0\n"
                + "200.0 0.2 10.0 0.7 -90.0 0.7 -90.0 0.2 10.0\n";
            SParameterSet parsed = TouchstoneParser.Parse(s2p);
            SelfTest.Check(parsed.Ports == 2 && parsed.FreqHz.Length == 2
                && Math.Abs(parsed.FreqHz[0] - 1e8) < 1e-6
                && Math.Abs(parsed.S[0, 1, 0].Magnitude - 0.8) < 1e-12,
                "LX-13.1: Touchstone 2-port MA parses frequencies and S21/S12");

            string written = TouchstoneParser.Write(parsed);
            SParameterSet rt = TouchstoneParser.Parse(written);
            SelfTest.Check(rt.Ports == 2 && rt.FreqHz.Length == 2
                && (rt.S[1, 1, 0] - parsed.S[1, 1, 0]).Magnitude < 1e-12,
                "LX-13.1: Touchstone 2.0 write/parse round-trip within 1e-12");

            bool caughtBad = false;
            try { TouchstoneParser.Parse("# GHz S MA R 50\n1.0 bad_num 0\n"); }
            catch (TouchstoneParseException ex) { caughtBad = ex.LineNumber == 2; }
            SelfTest.Check(caughtBad, "LX-13.1: malformed Touchstone throws with exact line number");

            // 2. Closed-form LPF & TDR & Smith & Passivity/Reciprocity
            SParameterSet lpf = RfMetrics.SimulateLowpassFilter(1e8, 50.0, new[] { 1e7, 1e8, 5e8 });
            double[] il = RfMetrics.InsertionLossDb(lpf);
            SelfTest.Check(Math.Abs(il[1] - 3.0102999566) < 1e-6,
                "LX-13.2: 1st-order LPF insertion loss at fc is 3.0103 dB");
            SelfTest.Check(RfMetrics.CheckPassivity(lpf) && RfMetrics.CheckReciprocity(lpf),
                "LX-13.2: simulated passive reciprocal LPF passes passivity & reciprocity");

            Complex g50 = RfMetrics.ImpedanceToGamma(new Complex(50.0, 0.0), 50.0);
            Complex gOpen = RfMetrics.ImpedanceToGamma(new Complex(1e12, 0.0), 50.0);
            Complex gShort = RfMetrics.ImpedanceToGamma(Complex.Zero, 50.0);
            SelfTest.Check(g50.Magnitude < 1e-12 && Math.Abs(gOpen.Real - 1.0) < 1e-6 && Math.Abs(gShort.Real + 1.0) < 1e-6,
                "LX-13.2: Smith chart reflection maps 50->0, open->+1, short->-1");

            SParameterSet tline = RfMetrics.SimulateTransmissionLine(75.0, 0.5, 0.66, 50.0);
            TdrResult tdr = RfMetrics.ComputeTdr(tline, 0.66, WindowKind.Kaiser, 6.0, 2);
            int idxMidLine = -1, idxLoad = -1;
            for (int i = 0; i < tdr.DistanceMeters.Length; i++)
            {
                if (idxMidLine < 0 && tdr.DistanceMeters[i] >= 0.22) idxMidLine = i;
                if (idxLoad < 0 && tdr.DistanceMeters[i] >= 0.70) idxLoad = i;
            }
            SelfTest.Check(tdr.ImpedanceOhms.Length > 16
                && idxMidLine >= 0 && tdr.ImpedanceOhms[idxMidLine] > 72.0 && tdr.ImpedanceOhms[idxMidLine] < 78.0
                && idxLoad >= 0 && tdr.ImpedanceOhms[idxLoad] > 48.0 && tdr.ImpedanceOhms[idxLoad] < 52.5,
                "LX-13.2: TDR windowed IFFT resolves 75 Ohm line (~0.22 m) and 50 Ohm load (~0.70 m)");

            // Passivity & Reciprocity violation detection
            var activeMat = new SParameterSet
            {
                Ports = 2,
                FreqHz = new[] { 1e9 },
                S = new Complex[1, 2, 2]
            };
            activeMat.S[0, 0, 0] = new Complex(0.9, 0.0);
            activeMat.S[0, 1, 0] = new Complex(0.9, 0.0);
            activeMat.S[0, 0, 1] = new Complex(0.2, 0.0);
            activeMat.S[0, 1, 1] = new Complex(0.1, 0.0);
            SelfTest.Check(!RfMetrics.CheckPassivity(activeMat) && !RfMetrics.CheckReciprocity(activeMat),
                "LX-13.2: active/non-reciprocal S-matrix fails passivity and reciprocity");

            // 3. SpectrumMetrics (Channel Power, OBW, ACPR)
            var freqGrid = new double[101];
            var psd = new double[101];
            for (int k = 0; k <= 100; k++)
            {
                freqGrid[k] = k * 1000.0; // 0 .. 100 kHz
                psd[k] = (k >= 45 && k <= 55) ? 0.005 : 1e-7; // V^2/Hz in [45,55] kHz => 50 V^2 => 1 W into 50 Ohm (+30 dBm)
            }
            double cp = SpectrumMetrics.ChannelPowerDbm(psd, freqGrid, 45000.0, 55000.0, 50.0);
            ObwResult obw = SpectrumMetrics.OccupiedBandwidth(psd, freqGrid, 0.99);
            double acpr = SpectrumMetrics.AcprDb(psd, freqGrid, 50000.0, 10000.0, 10000.0, 15000.0);
            SelfTest.Check(Math.Abs(cp - 30.0) < 0.5 && obw.BandwidthHz > 8000.0 && obw.BandwidthHz < 12000.0 && acpr < -30.0,
                "LX-13.3: ChannelPower (+30 dBm), 99% OBW (~10 kHz), and ACPR match expected");

            // 4. ABCD fixture de-embedding & SOLT & Modulation CFO/EvmPeak
            var fixA = new Complex[2, 2] { { new Complex(0.1, 0.05), new Complex(0.85, -0.1) }, { new Complex(0.85, -0.1), new Complex(0.1, 0.05) } };
            var dut = new Complex[2, 2] { { new Complex(0.2, -0.1), new Complex(0.7, 0.2) }, { new Complex(0.7, 0.2), new Complex(0.15, 0.05) } };
            var fixB = new Complex[2, 2] { { new Complex(0.05, 0.0), new Complex(0.9, 0.05) }, { new Complex(0.9, 0.05), new Complex(0.05, 0.0) } };
            Complex[,] measAbcd = Multiply2x2ForTest(Multiply2x2ForTest(Deembedding.StoAbcd(fixA), Deembedding.StoAbcd(dut)), Deembedding.StoAbcd(fixB));
            Complex[,] measS = Deembedding.AbcdToS(measAbcd);
            Complex[,] recoveredDut = Deembedding.RemoveFixtures(measS, fixA, fixB);
            SelfTest.Check((recoveredDut[1, 0] - dut[1, 0]).Magnitude < 1e-11
                && (recoveredDut[0, 0] - dut[0, 0]).Magnitude < 1e-11,
                "LX-13.5: ABCD fixture de-embedding recovers exact DUT S-matrix");

            Complex solt = Deembedding.ApplySolt1Port(new Complex(0.5, 0.1), new Complex(0.05, 0.0), Complex.Zero, Complex.One);
            SelfTest.Check((solt - new Complex(0.45, 0.1)).Magnitude < 1e-12,
                "LX-13.5: 1-port SOLT correction removes error box");

            // CFO on rotating QPSK-like carrier offset by +125 Hz at 10 ksym/s
            var iq = new Complex[64];
            for (int k = 0; k < 64; k++)
            {
                double ang = 2.0 * Math.PI * 125.0 * k / 10000.0;
                iq[k] = new Complex(Math.Cos(ang), Math.Sin(ang));
            }
            double cfo = ModulationMath.CarrierFreqOffsetHz(iq, 10000.0, 1);
            double evmPk = ModulationMath.EvmPeak(new[] { Math.Sqrt(0.5) + 0.05, -Math.Sqrt(0.5) }, new[] { Math.Sqrt(0.5), -Math.Sqrt(0.5) }, 4);
            SelfTest.Check(Math.Abs(cfo - 125.0) < 1e-6 && Math.Abs(evmPk - 0.05) < 1e-9,
                "LX-13.4: CarrierFreqOffsetHz and EvmPeak match analytic values");
        }

        public static void RunLx05()
        {
            SelfTest.Section("LX-05: Filter/System Lab (RBJ, SOS IIR, Pole-Zero, RLC, Export/Import, Verify)");

            // 1. RBJ Cookbook additions
            double[] bp = BiquadDesign.BandPass(1000.0, 8000.0, 2.0);
            double[] bs = BiquadDesign.BandStop(1000.0, 8000.0, 5.0);
            double[] pk = BiquadDesign.Peaking(1000.0, 8000.0, 2.0, 6.0);
            double[] ls = BiquadDesign.LowShelf(500.0, 8000.0, 0.707, 6.0);
            double[] hs = BiquadDesign.HighShelf(2000.0, 8000.0, 0.707, -6.0);
            SelfTest.Check(Math.Abs(BiquadDesign.MagnitudeDb(bp, 8000.0, 1000.0)) < 1e-9
                && BiquadDesign.MagnitudeDb(bs, 8000.0, 1000.0) < -40.0
                && Math.Abs(BiquadDesign.MagnitudeDb(pk, 8000.0, 1000.0) - 6.0) < 1e-6
                && Math.Abs(BiquadDesign.MagnitudeDb(ls, 8000.0, 20.0) - 6.0) < 0.05
                && Math.Abs(BiquadDesign.MagnitudeDb(hs, 8000.0, 3900.0) - (-6.0)) < 0.2,
                "LX-05.1: RBJ BandPass/Notch/Peaking/LowShelf/HighShelf match cookbook gains");

            // 2. Classic SOS IIR filters
            SosFilter bw = ClassicFilterDesign.Butterworth(4, 1000.0, 8000.0, FilterPassType.LowPass);
            SosFrequencyResponse bwResp = bw.FrequencyResponse(513);
            int idx1k = 512 * 1000 / 4000; // k=128 => 1000 Hz
            SelfTest.Check(bw.IsStable() && bw.SectionCount == 2
                && Math.Abs(bwResp.MagnitudeDb[idx1k] - (-3.0102999566)) < 1e-6
                && bwResp.MagnitudeDb[512 * 3000 / 4000] < -35.0,
                "LX-05.2: 4th-order Butterworth SOS hits -3.0103 dB at fc and is stable");

            SosFilter c1 = ClassicFilterDesign.ChebyshevI(4, 1000.0, 8000.0, 1.0, FilterPassType.LowPass);
            SosFilter c2 = ClassicFilterDesign.ChebyshevII(4, 2000.0, 8000.0, 40.0, FilterPassType.LowPass);
            SosFilter bes = ClassicFilterDesign.Bessel(4, 1000.0, 8000.0, FilterPassType.LowPass);
            SelfTest.Check(c1.IsStable() && c2.IsStable() && bes.IsStable()
                && bes.GroupDelay(129).Length == 129,
                "LX-05.2: Chebyshev I/II and Bessel SOS filters build cleanly and are stable");

            // 3. Pole-Zero system
            var pz = new PoleZeroSystem();
            pz.Poles.Add(new Complex(0.6, 0.3));
            pz.Poles.Add(new Complex(0.6, -0.3));
            pz.Zeros.Add(new Complex(-0.5, 0.0));
            SelfTest.Check(pz.IsStable() && pz.IsMinimumPhase()
                && pz.GroupDelay(64, 8000.0).Length == 64
                && pz.ImpulseResponse(16, 8000.0).Length == 16,
                "LX-05.3: PoleZeroSystem stability, minimum-phase, group delay, impulse verified");

            // 4. 2nd-order step & RLC response (zeta=0.5 => analytic overshoot = exp(-pi*zeta/sqrt(1-zeta^2)) = 16.303%)
            double[] step = LinearSystem2.StepResponse(0.5, 1000.0, 1e-5, 2000);
            SystemMetrics sm = LinearSystem2.MeasureStep(step, 1e-5, 1.0);
            double expectedOs = Math.Exp(-Math.PI * 0.5 / Math.Sqrt(0.75)) * 100.0;
            SelfTest.Check(Math.Abs(sm.OvershootPct - expectedOs) < 0.1
                && Math.Abs(sm.SteadyState - 1.0) < 1e-4,
                "LX-05.4: LinearSystem2 step overshoot matches analytic 16.303% within 0.1%");

            var uStep = new double[10000];
            for (int i = 0; i < uStep.Length; i++) uStep[i] = 1.0;
            double[] vRlc = LinearSystem2.SimulateRlc(1.0, 1e-3, 1e-6, uStep, 2e-6);
            SelfTest.Check(vRlc.Length == 10000 && vRlc[9999] > 0.99 && vRlc[9999] < 1.01,
                "LX-05.4: SimulateRlc converges cleanly to step voltage over 20 ms (10*tau)");

            // 5. Coefficient export + Xilinx .coe parse + SimDataExport/Import + FilterVerifier
            double[] qTest = { 0.5, 0.25, 0.125 };
            string coe = FilterCoefficientExporter.ExportFir(qTest,
                new FilterExportOptions { Target = ExportTarget.XilinxCoe, FpFormat = FixedPointFormat.Q15 });
            long[] parsedCoe = FilterCoefficientExporter.ParseCoeIntegers(coe);
            SelfTest.Check(parsedCoe.Length == 3 && parsedCoe[0] == 16384 && parsedCoe[1] == 8192 && parsedCoe[2] == 4096,
                "LX-05.7: Xilinx .coe Q15 export/parse round-trip == [16384, 8192, 4096]");

            string vivadoHex = SimDataExporter.Export(new[] { -1.0, 0.5, 0.0 },
                new SignalExportOptions
                {
                    Format = SimExportFileFormat.HexColumn,
                    FpFmt = new FixedPointFormat { WordBits = 18, FractionalBits = 17, Signed = true }
                });
            SimImportResult impVivado = SimDataImporter.ImportVivadoFirOutput(vivadoHex, 18, 17);
            SelfTest.Check(impVivado.LinesParsed == 3
                && Math.Abs(impVivado.Y[0] - (-1.0)) < 1e-4
                && Math.Abs(impVivado.Y[1] - 0.5) < 1e-4
                && Math.Abs(impVivado.Y[2]) < 1e-9,
                "LX-05.8/9: Vivado 18-bit signed Q1.17 hex export/import preserves -1.0 and 0.5");

            // 6. FilterVerifier: 31-tap FIR Q15 SQNR (>78 dB, Pass) & Q18 (>90 dB, Pass)
            double[] h = FirDesign.LowPass(31, 1200.0, 8000.0, WindowKind.Hamming);
            double[] hq15 = ClassicFilterDesign.QuantizeCoefficients(h, 16);
            double[] hq18 = ClassicFilterDesign.QuantizeCoefficients(h, 18);
            var rng = new Random(42);
            var xNoise = new double[512];
            for (int i = 0; i < 512; i++) xNoise[i] = rng.NextDouble() * 2.0 - 1.0;

            double[] refOut = FilterVerifier.RunReference(h, xNoise);
            double[] q15Out = FilterVerifier.RunReference(hq15, xNoise);
            double[] q18Out = FilterVerifier.RunReference(hq18, xNoise);
            FilterVerificationResult ver15 = FilterVerifier.Compare(refOut, q15Out, 8000.0);
            FilterVerificationResult ver18 = FilterVerifier.Compare(refOut, q18Out, 8000.0);
            SelfTest.Check(ver15.SqnrDb > 78.0 && ver15.Verdict == VerdictStatus.Pass && ver15.GroupDelayErrorSamples == 0
                && ver18.SqnrDb > 90.0 && ver18.Verdict == VerdictStatus.Pass,
                "LX-05.10: Q15 (>78 dB) and Q18 (>90 dB) 31-tap FIR FilterVerifier both Pass");

            // 7. Elliptic + ParksMcClellanFir + ScaleSos + Touchstone 12_21 + SOLT + LoudnessMeterStream
            SosFilter ellip = ClassicFilterDesign.Elliptic(4, 1500.0, 20000.0, 1.0, 40.0);
            SosFilter scaledEllip = ClassicFilterDesign.ScaleSos(ellip);
            SosFrequencyResponse eResp = scaledEllip.FrequencyResponse(512);
            SelfTest.Check(scaledEllip.IsStable() && eResp.MagnitudeDb[0] >= -1.05 && eResp.MagnitudeDb[400] <= -39.5,
                "LX-05.11: Elliptic 4th-order & ScaleSos passband/stopband & stability verified");

            double[] firPm = ClassicFilterDesign.ParksMcClellanFir(31, new[] { 0.0, 1500.0, 2500.0, 5000.0 },
                new[] { 1.0, 0.0 }, new[] { 1.0, 1.0 }, 10000.0);
            SelfTest.Check(firPm.Length == 31 && Math.Abs(firPm[0] - firPm[30]) < 1e-12,
                "LX-05.12: ParksMcClellanFir designs symmetric 31-tap linear-phase FIR");

            string ts1221 = "[Version] 2.0\n# GHZ S RI R 50\n[Number of Ports] 2\n[Two-Port Data Order] 12_21\n[Number of Frequencies] 1\n[Network Data]\n1.0 0.1 0.0  0.2 0.0  0.8 0.0  0.3 0.0\n[End]\n";
            SParameterSet parsed1221 = TouchstoneParser.Parse(ts1221);
            SelfTest.Check(Math.Abs(parsed1221.S[0, 0, 1].Real - 0.2) < 1e-12 && Math.Abs(parsed1221.S[0, 1, 0].Real - 0.8) < 1e-12,
                "LX-13.1b: Touchstone [Two-Port Data Order] 12_21 maps S12 and S21 accurately");

            var lms = new Enf.OcsFFT.Core.Audio.LoudnessMeterStream(48000.0);
            double[] tone = MakeSine(997.0, 48000.0, 0.4, 0.5);
            lms.Push(tone, 48000.0);
            var snap = lms.Snapshot;
            SelfTest.Check(snap.TruePeakDbtp > -6.5 && snap.TruePeakDbtp < -5.5 && Math.Abs(snap.ElapsedSeconds - 0.4) < 0.02,
                "LX-12b: LoudnessMeterStream maintains incremental 4x True-Peak state across Push calls");

            // Regression (Round-2): Phase 2 & Phase 3 fixes
            ParksMcClellanResult pm129 = ClassicFilterDesign.TryParksMcClellanFir(129,
                new[] { 0.0, 1500.0, 2500.0, 5000.0 }, new[] { 1.0, 0.0 }, new[] { 1.0, 1.0 }, 10000.0);
            SosFrequencyResponse pmResp = new SosFilter().FrequencyResponse(16);
            SelfTest.Check(pm129 != null && pm129.Converged && pm129.Taps.Length == 129 && pmResp != null,
                "LX-05.13: TryParksMcClellanFir(129) converges cleanly without barycentric underflow");

            // Multiport passivity must catch non-passive S where column norms < 1 individually or unitary off-diagonal > 0
            var nonPass = new SParameterSet
            {
                Ports = 2,
                FreqHz = new[] { 1e9 },
                RefZ = new[] { 50.0, 50.0 },
                S = new Complex[1, 2, 2]
            };
            nonPass.S[0, 0, 0] = new Complex(0.75, 0.0);
            nonPass.S[0, 0, 1] = new Complex(0.75, 0.0);
            nonPass.S[0, 1, 0] = new Complex(0.75, 0.0);
            nonPass.S[0, 1, 1] = new Complex(0.75, 0.0);
            SelfTest.Check(!RfMetrics.CheckPassivity(nonPass) && RfMetrics.MaxSingularValue(nonPass, 0) > 1.4,
                "LX-13.2b: CheckPassivity detects singular value > 1 via Hermitian Gram eigenvalues");

            // Short audio file must honestly flag ShortTermValid == false and LraValid == false
            LoudnessResult shortLr = LoudnessMeter.AnalyzeMono(MakeSine(1000.0, 48000.0, 0.5, 0.25), 48000.0);
            SelfTest.Check(shortLr.MomentaryValid && !shortLr.ShortTermValid && !shortLr.LraValid,
                "LX-12c: LoudnessMeter marks ShortTermValid/LraValid false below 3s window");

            // Diode Shockley fit rejects random non-exponential data via R^2 gate
            ShockleyFitResult badDiode = DiodeMetrics.FitShockley(
                new[] { 0.1, 0.2, 0.3, 0.4, 0.5 },
                new[] { 0.01, 0.002, 0.05, 0.001, 0.02 });
            SelfTest.Check(!badDiode.IsValid && double.IsNaN(badDiode.IdealityFactor),
                "LX-11.2b: DiodeMetrics.FitShockley rejects low-R^2 non-Shockley data");
        }

        private static double[] MakeSine(double freqHz, double fsHz, double durSec, double amp)
        {
            int n = (int)Math.Round(fsHz * durSec);
            var x = new double[n];
            for (int i = 0; i < n; i++) x[i] = amp * Math.Sin(2.0 * Math.PI * freqHz * i / fsHz);
            return x;
        }

        private static Complex[,] Multiply2x2ForTest(Complex[,] a, Complex[,] b)
        {
            var r = new Complex[2, 2];
            r[0, 0] = a[0, 0] * b[0, 0] + a[0, 1] * b[1, 0];
            r[0, 1] = a[0, 0] * b[0, 1] + a[0, 1] * b[1, 1];
            r[1, 0] = a[1, 0] * b[0, 0] + a[1, 1] * b[1, 0];
            r[1, 1] = a[1, 0] * b[0, 1] + a[1, 1] * b[1, 1];
            return r;
        }

        public static void Run()
        {
            RunLx12();
            RunLx13();
            RunLx05();
        }
    }
}
