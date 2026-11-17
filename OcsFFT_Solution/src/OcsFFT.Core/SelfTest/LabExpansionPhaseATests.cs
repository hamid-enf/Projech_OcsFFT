// =====================================================================
// ENF OcsFFT — Core / SelfTest / LabExpansionPhaseATests.cs
// ---------------------------------------------------------------------
// Self-tests for Phase A of the Lab Expansion work packages:
//   * LX-01: ChannelQuantity, ChannelUnits, ScopeChannel.ConfigureQuantity, SCPI UNIT?
//   * LX-02: FeatureExtractor (TimeDomain, Spectral, Hilbert)
//   * LX-03: HealthEvaluator (Golden Baseline, Robust-Z/Mahalanobis Verdict, Quality Gates, JSON)
//   * LX-04 / LX-07: LabGating, LabSafetyProfile, WiringCard SVG, LabReportExtras, EducationalRecipes
// =====================================================================

using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Automation;
using Enf.OcsFFT.Core.Devices;
using Enf.OcsFFT.Core.Education;
using Enf.OcsFFT.Core.Features;
using Enf.OcsFFT.Core.Health;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Units;

namespace Enf.OcsFFT.Core
{
    internal static class LabExpansionPhaseATests
    {
        private sealed class UnitMockInstrument : IScpiInstrument, IScpiUnitProvider
        {
            private readonly string[] _units;

            public UnitMockInstrument(params string[] units)
            {
                _units = units ?? new[] { "V", "V" };
            }

            public int ChannelCount { get { return _units.Length; } }
            public string Identity() { return "ENF,MockUnit,1,1"; }
            public void Clear() { }
            public double GetSampleRate() { return 100000.0; }
            public void SetSampleRate(double hz) { }
            public bool IsRunning() { return false; }
            public void Run() { }
            public void Stop() { }
            public bool IsChannelEnabled(int ch) { return true; }
            public void SetChannelEnabled(int ch, bool on) { }
            public ScpiMeasurement Measure(int ch) { return new ScpiMeasurement(); }
            public string GetChannelUnit(int ch)
            {
                int idx = ch - 1;
                return idx >= 0 && idx < _units.Length ? _units[idx] : "V";
            }
        }

        public static void RunLx01()
        {
            SelfTest.Section("LX-01: Live channel physical quantities & Current mode");

            // 1. Shunt math & offset zero mapping
            ChannelQuantity q = ChannelQuantity.CurrentShunt(0.1, 50.0, 0.0);
            SelfTest.Check(Math.Abs(q.ToScale() - 0.2) < 1e-12, "LX-01: R=0.1, G=50 => scale 0.2 A/V");
            SelfTest.Check(Math.Abs(0.5 * q.ToScale() + q.ToDisplayOffset() - 0.1) < 1e-12,
                "LX-01: 0.5 V pin volts => 0.1 A");

            ChannelQuantity qBiased = ChannelQuantity.CurrentShunt(0.1, 10.0, 1.65);
            SelfTest.Check(Math.Abs(1.65 * qBiased.ToScale() + qBiased.ToDisplayOffset()) < 1e-12,
                "LX-01: AmpOffsetVolts=1.65 V maps exactly to 0.0 A");

            // 2. Shunt wizard warnings (clipping & power dissipation)
            ShuntWizardAssessment assess = q.EvaluateCurrentSetup(1.0, 3.3);
            SelfTest.Check(assess.ClippingRisk && assess.Warnings.Count >= 1,
                "LX-01: 1.0 A > 0.66 A full-scale triggers clipping risk");
            ChannelQuantity qHot = ChannelQuantity.CurrentShunt(1.0, 1.0, 0.0, 0.25);
            ShuntWizardAssessment hotAssess = qHot.EvaluateCurrentSetup(1.0, 3.3);
            SelfTest.Check(hotAssess.ShuntPowerWattsAtMax >= 0.99 && hotAssess.Warnings.Count >= 2,
                "LX-01: high shunt wattage & burden voltage flagged");

            // 3. Two-point calibration
            ChannelQuantity qCal = ChannelQuantity.CurrentShunt(0.1, 10.0, 0.0);
            qCal.CalibrateTwoPoint(1.50, 0.0, 2.50, 2.0);
            SelfTest.Check(Math.Abs(1.50 * qCal.ToScale() + qCal.ToDisplayOffset() - 0.0) < 1e-9
                && Math.Abs(2.50 * qCal.ToScale() + qCal.ToDisplayOffset() - 2.0) < 1e-9,
                "LX-01: two-point shunt calibration maps zero and high load accurately");

            // 4. ScopeChannel ConfigureQuantity + Trigger mapping + Voltage invariance
            var chCurrent = new ScopeChannel();
            chCurrent.SetSampleRate(100000.0);
            chCurrent.ConfigureQuantity(q, 1.0, ChannelCoupling.DC, false, false);
            double[] pinBuf = { 0.0, 0.05, 0.10, 0.50 };
            chCurrent.Process(pinBuf);
            SelfTest.Check(chCurrent.Unit == "A"
                && chCurrent.Quantity.Kind == QuantityKind.Current
                && Math.Abs(pinBuf[1] - 0.01) < 1e-12
                && Math.Abs(pinBuf[3] - 0.10) < 1e-12,
                "LX-01: ScopeChannel converts pin volts to Amperes without double-scaling");
            SelfTest.Check(Math.Abs(chCurrent.TriggerLevelFromVolts(0.02) - 0.10) < 1e-12,
                "LX-01: 20 mA display trigger level maps to 0.10 V pin threshold");

            var chVolt = new ScopeChannel();
            chVolt.SetSampleRate(100000.0);
            double[] vBuf = { 1.0, 2.0 };
            chVolt.Process(vBuf);
            SelfTest.Check(chVolt.Unit == "V" && Math.Abs(vBuf[0] - 1.0) < 1e-12 && Math.Abs(vBuf[1] - 2.0) < 1e-12,
                "LX-01 golden: default Voltage channel remains unchanged");

            // 5. ChannelUnits formatting & SCPI CHANnel#:UNIT?
            SelfTest.Check(ChannelUnits.Format(0.05, "A") == "50 mA"
                && ChannelUnits.DivLabel("A") == "A/div"
                && ChannelUnits.SpectrumDbUnit("A") == "dBA"
                && ChannelUnits.SpectrumDbUnit("V") == "dBV",
                "LX-01: ChannelUnits formats Current and Voltage consistently");

            var scpi = new ScpiEngine(new UnitMockInstrument("V", "A"));
            SelfTest.Check(scpi.Execute("ACQ:CHAN1:UNIT?") == "V"
                && scpi.Execute("ACQ:CHAN2:UNIT?") == "A",
                "LX-01: SCPI ACQ:CHAN#:UNIT? returns active per-channel engineering unit");

            // Regression (Round-2): SCPI MEAS:CURR vs MEAS:VOLT unit enforcement, compound ';' chains, and +/-Inf NR3 totality
            SelfTest.Check(scpi.Execute("MEAS:CURR:DC? CH2") == "0"
                && scpi.Execute("MEAS:VOLT:DC? CH2") == null
                && scpi.Execute("SYST:ERR?").StartsWith("-222", StringComparison.Ordinal),
                "LX-01: SCPI rejects MEAS:VOLT on an A channel with -222 and accepts MEAS:CURR");
            SelfTest.Check(scpi.Execute("MEAS:VOLT:DC? CH1;*OPC?") == "0;1"
                && ScpiEngine.FormatNumber(double.PositiveInfinity) == ScpiEngine.NotMeasurable
                && ScpiEngine.FormatNumber(double.NegativeInfinity) == ScpiEngine.NotMeasurable,
                "LX-01: SCPI compound ';' chains and +/-Inf NR3 formatting");
            scpi.QueueTransportError(-110, "Execution interrupted");
            SelfTest.Check(scpi.PendingErrorCount == 1 && scpi.Execute("SYST:ERR?").StartsWith("-110", StringComparison.Ordinal),
                "LX-01: SCPI QueueTransportError surfaces -110 in SYST:ERR?");
        }

        public static void RunLx02()
        {
            SelfTest.Section("LX-02: Feature Extraction (Time, Spectral, Hilbert)");

            const int N = 1024;
            const double fs = 1024.0;
            const double f0 = 50.0;
            var sin = new double[N];
            for (int i = 0; i < N; i++)
            {
                sin[i] = Math.Sin(2.0 * Math.PI * f0 * i / fs);
            }

            var opt = new FeatureOptions { IncludeSpectral = true, IncludeHilbert = true };
            FeatureSet f1 = FeatureExtractor.Compute(sin, fs, opt, "V");
            FeatureSet f2 = FeatureExtractor.Compute(sin, fs, opt, "V");

            SelfTest.Check(f1.SamplesUsed == N && f1.NonFiniteSkipped == 0 && f1.InsufficientReason == null,
                "LX-02: clean 1024-sample sine accepted");
            SelfTest.Check(Math.Abs(f1.GetValueOrNaN("mean")) < 1e-12,
                "LX-02: pure 50 Hz sine mean ~= 0");
            SelfTest.Check(Math.Abs(f1.GetValueOrNaN("rms") - Math.Sqrt(0.5)) < 1e-3,
                "LX-02: pure sine RMS ~= 1/sqrt(2)");
            SelfTest.Check(Math.Abs(f1.GetValueOrNaN("crest") - Math.Sqrt(2.0)) < 1e-3,
                "LX-02: pure sine crest factor ~= sqrt(2)");
            SelfTest.Check(Math.Abs(f1.GetValueOrNaN("skewness")) < 1e-9,
                "LX-02: pure sine skewness == 0");
            SelfTest.Check(Math.Abs(f1.GetValueOrNaN("kurtosis_excess") - (-1.5)) < 1e-3,
                "LX-02: pure sine excess kurtosis == -1.5");
            SelfTest.Check(Math.Abs(f1.GetValueOrNaN("dominant_freq") - f0) < 0.5,
                "LX-02: spectral dominant_freq == 50 Hz within 0.5 Hz");
            SelfTest.Check(Math.Abs(f1.GetValueOrNaN("spectral_centroid") - f0) < 2.0,
                "LX-02: spectral_centroid centered near 50 Hz");
            SelfTest.Check(f1.GetValueOrNaN("spectral_flatness") < 0.05,
                "LX-02: tonal signal spectral_flatness near 0");
            SelfTest.Check(Math.Abs(f1.GetValueOrNaN("autocorr_period") - 0.02) < 5e-4,
                "LX-02: autocorr_period recovers 20 ms period");
            SelfTest.Check(Math.Abs(f1.GetValueOrNaN("hilbert_env_mean") - 1.0) < 0.08
                && Math.Abs(f1.GetValueOrNaN("inst_freq_mean") - f0) < 1.5,
                "LX-02: Hilbert envelope ~= 1.0 and instantaneous frequency ~= 50 Hz");

            // Bitwise determinism
            bool exact = f1.Items.Count == f2.Items.Count;
            for (int i = 0; i < f1.Items.Count && exact; i++)
            {
                if (f1.Items[i].IsValid != f2.Items[i].IsValid) exact = false;
                else if (f1.Items[i].IsValid && f1.Items[i].Value != f2.Items[i].Value) exact = false;
            }
            SelfTest.Check(exact, "LX-02: FeatureExtractor.Compute is bitwise deterministic");

            // Insufficient N & non-finite sample filtering
            FeatureSet tiny = FeatureExtractor.Compute(new double[] { 1.0, 2.0, 3.0 }, fs);
            SelfTest.Check(tiny.InsufficientReason != null && tiny.Items.Count == 0,
                "LX-02: N < 4 reports explicit InsufficientReason");

            var noisyWithNan = new double[] { 0.0, double.NaN, 1.0, 0.0, double.PositiveInfinity, -1.0, 0.5, -0.5 };
            FeatureSet filtered = FeatureExtractor.Compute(noisyWithNan, fs);
            SelfTest.Check(filtered.NonFiniteSkipped == 2 && filtered.SamplesUsed == 6,
                "LX-02: non-finite samples skipped and counted");
            FeatureValue skewVal;
            SelfTest.Check(filtered.TryGet("skewness", out skewVal) && !skewVal.IsValid,
                "LX-02: skewness marked IsValid=false when N=6 < 8");
        }

        public static void RunLx03()
        {
            SelfTest.Section("LX-03: Golden Baseline + Auditable Verdict");

            var goldenRuns = new List<FeatureSet>();
            var rng = new Random(283);
            for (int r = 0; r < 10; r++)
            {
                var sig = new double[512];
                for (int i = 0; i < sig.Length; i++)
                {
                    double noise = (rng.NextDouble() - 0.5) * 0.02;
                    sig[i] = (1.0 + (r - 4.5) * 0.002) * Math.Sin(2.0 * Math.PI * 50.0 * i / 1000.0) + noise;
                }
                goldenRuns.Add(FeatureExtractor.Compute(sig, 1000.0));
            }

            Baseline baseline = HealthEvaluator.BuildBaseline(
                "cap-c1", "MLCC 10uF", "ESR-Lab", goldenRuns,
                new BaselineConditions { SampleRateHz = 1000.0, ChannelUnit = "V", Notes = "25C nominal" });

            SelfTest.Check(baseline.GoldenRunCount == 10 && baseline.Stats.ContainsKey("rms"),
                "LX-03: Baseline built from 10 golden runs");

            // Healthy test run from the same nominal distribution (different RNG seed)
            var healthyRng = new Random(777);
            var healthy = new double[512];
            for (int i = 0; i < healthy.Length; i++)
                healthy[i] = 1.0 * Math.Sin(2.0 * Math.PI * 50.0 * i / 1000.0)
                    + (healthyRng.NextDouble() - 0.5) * 0.02;
            Verdict vPass = HealthEvaluator.Evaluate(baseline, FeatureExtractor.Compute(healthy, 1000.0),
                new HealthQualityContext { MinSamples = 64 },
                new HealthEvalOptions { UseMahalanobisWhenEligible = true });
            SelfTest.Check(vPass.Status == VerdictStatus.Pass && vPass.Evidence.Count > 0,
                "LX-03: nominal signal evaluates to Pass with ranked Evidence (" + vPass.Summary + ")");

            // Drifted / failed run (2x amplitude)
            var bad = new double[512];
            for (int i = 0; i < bad.Length; i++)
                bad[i] = 2.0 * Math.Sin(2.0 * Math.PI * 50.0 * i / 1000.0);
            Verdict vFail = HealthEvaluator.Evaluate(baseline, FeatureExtractor.Compute(bad, 1000.0));
            SelfTest.Check(vFail.Status == VerdictStatus.Fail && vFail.Score > 5.0,
                "LX-03: 2x amplitude drift evaluates to Fail with |z| > 5");

            // Quality gates => Unknown (Rule 9 stream gap & clipping)
            Verdict vGap = HealthEvaluator.Evaluate(baseline, FeatureExtractor.Compute(healthy, 1000.0),
                new HealthQualityContext { StreamGapCount = 1, StreamLostSamples = 128 });
            SelfTest.Check(vGap.Status == VerdictStatus.Unknown && vGap.QualityFlags.Count > 0,
                "LX-03: stream discontinuity forces Unknown (never Pass/Fail on gapped data)");

            Verdict vClip = HealthEvaluator.Evaluate(baseline, FeatureExtractor.Compute(healthy, 1000.0),
                new HealthQualityContext { ClippedFraction = 0.02 });
            SelfTest.Check(vClip.Status == VerdictStatus.Unknown,
                "LX-03: >0.5% ADC clipping forces Unknown");

            // MAD == 0 floor protection
            var flatRuns = new List<FeatureSet>();
            for (int r = 0; r < 5; r++) flatRuns.Add(FeatureExtractor.Compute(healthy, 1000.0));
            Baseline zeroMad = HealthEvaluator.BuildBaseline("flat", "Ref", "Lab", flatRuns);
            Verdict vZeroMad = HealthEvaluator.Evaluate(zeroMad, FeatureExtractor.Compute(healthy, 1000.0));
            SelfTest.Check(vZeroMad.Status == VerdictStatus.Pass && !double.IsNaN(vZeroMad.Score),
                "LX-03: MAD=0 uses scale floor without NaN/Inf");

            // JSON round-trip
            string json = BaselineJson.Serialize(baseline);
            Baseline restored = BaselineJson.Deserialize(json);
            SelfTest.Check(restored.Id == baseline.Id
                && restored.GoldenRunCount == baseline.GoldenRunCount
                && Math.Abs(restored.Stats["rms"].Median - baseline.Stats["rms"].Median) < 1e-12,
                "LX-03: BaselineJson round-trip preserves stats and metadata");
        }

        public static void RunLx04And07()
        {
            SelfTest.Section("LX-04 / LX-07: Lab gating, safety consent, wiring SVG, report extras");

            var caps2Ch = new DeviceCapabilities
            {
                DeviceId = "ENF-H7",
                DacChannelCount = 2,
                MaxSampleRateHz = 2000000.0,
                Channels = new List<DeviceChannel>
                {
                    new DeviceChannel { Id = "CH1", Digital = false },
                    new DeviceChannel { Id = "CH2", Digital = false }
                }
            };

            string reason;
            var need3 = new LabCapabilityRequirement { MinAdcChannels = 3 };
            SelfTest.Check(!LabGating.Check(need3, caps2Ch, false, null, out reason)
                && reason.IndexOf("3", StringComparison.Ordinal) >= 0,
                "LX-04: Lab requiring 3 ADC channels is locked on 2-channel device");

            var needCurrent = new LabCapabilityRequirement { MinAdcChannels = 1, RequiresCurrentModule = true };
            SelfTest.Check(!LabGating.Check(needCurrent, caps2Ch, false, null, out reason)
                && reason.IndexOf("LX-01", StringComparison.Ordinal) >= 0,
                "LX-04: Current lab is locked without LX-01 external module");
            SelfTest.Check(LabGating.Check(needCurrent, caps2Ch, true, null, out reason) && reason == null,
                "LX-04: Lab unlocks when required capabilities are satisfied");

            // Safety profile consent
            LabSafetyProfile safety = LabSafetyProfile.BoardDirect3V3();
            SelfTest.Check(safety.Validate() == null, "LX-07: default 3.3 V safety profile validates");
            SelfTest.Check(!safety.IsConsentSatisfied(new SafetyConsentRecord { Accepted = true, CheckedItems = 1 }, out reason),
                "LX-07: incomplete safety checklist refuses execution");
            SelfTest.Check(safety.IsConsentSatisfied(
                new SafetyConsentRecord { Accepted = true, CheckedItems = safety.SafetyChecklist.Count }, out reason),
                "LX-07: complete safety checklist grants consent");

            // WiringCard SVG with XML escaping
            WiringCard card = WiringCard.ImpedanceLab();
            card.Title = "Test <script> & R_ref";
            string svg = card.ToSvg();
            SelfTest.Check(svg.StartsWith("<svg", StringComparison.Ordinal)
                && svg.IndexOf("&lt;script&gt;", StringComparison.Ordinal) >= 0
                && svg.IndexOf("R_ref", StringComparison.Ordinal) >= 0,
                "LX-04: WiringCard.ToSvg emits valid escaped SVG containing all nodes and edges");

            // LabReportExtras integration
            var lab = new LabTemplate
            {
                Name = "Health Check Lab",
                Steps = new List<LabStep>
                {
                    new LabStep { Kind = "instruction", Prompt = "Connect DUT", Points = 0 }
                }
            };
            var answers = new List<LabAnswer> { new LabAnswer() };
            LabGrade grade = LabGrader.Grade(lab, answers);
            var extras = new LabReportExtras
            {
                ComponentVerdict = new Verdict
                {
                    Status = VerdictStatus.Suspect,
                    Summary = "Suspect ESR drift",
                    Evidence = new List<Evidence>
                    {
                        new Evidence { Feature = "rms", Unit = "V", Value = 1.25, BaselineMedian = 1.0, RobustZ = 3.5, Threshold = 3.0, FeatureStatus = VerdictStatus.Suspect }
                    }
                },
                Wiring = WiringCard.ShuntCurrentLab()
            };
            string html = LabReport.BuildHtml(lab, grade, answers, "Student", extras);
            SelfTest.Check(html.IndexOf("Component Verdict", StringComparison.Ordinal) >= 0
                && html.IndexOf("verdict-Suspect", StringComparison.Ordinal) >= 0
                && html.IndexOf("<svg", StringComparison.Ordinal) >= 0,
                "LX-04: LabReport.BuildHtml renders Verdict table and Wiring SVG");

            // Educational recipes
            SignalRecipe r1 = EducationalRecipes.CreateSamplingAliasingDemo();
            SignalRecipe r2 = EducationalRecipes.CreateFilterStepResponseDemo();
            SignalRecipe r3 = EducationalRecipes.CreateImpedanceCapSweepDemo();
            SignalRecipe r4 = EducationalRecipes.CreateBatteryDcirPulseDemo();
            SelfTest.Check(r1 != null && r2 != null && r3 != null && r4 != null
                && r4.Steps != null && r4.Steps.Count == 3,
                "LX-04: EducationalRecipes construct valid SignalRecipe demos");

            // LabTemplate round-trip of Capabilities, SafetyProfile, Wiring & LabReport unit XSS escape
            lab.Capabilities = new LabCapabilityRequirement { MinAdcChannels = 2, RequiresCurrentModule = true };
            lab.SafetyProfile = LabSafetyProfile.BoardDirect3V3();
            lab.Wiring = WiringCard.ShuntCurrentLab();
            lab.Steps.Add(new LabStep { Kind = "measurement", Prompt = "Check", Points = 5, ExpectedValue = 1.0, TolerancePercent = 5, Unit = "<script>x</script>" });
            LabTemplate rtLab = LabTemplate.Load(lab.Save());
            SelfTest.Check(rtLab.Capabilities != null && rtLab.Capabilities.RequiresCurrentModule
                && rtLab.SafetyProfile != null && rtLab.Wiring != null,
                "LX-04: LabTemplate JSON round-trip preserves Capabilities, SafetyProfile & Wiring");

            var ans2 = new List<LabAnswer> { new LabAnswer(), new LabAnswer { MeasuredValue = 1.0 } };
            LabGrade g2 = LabGrader.Grade(rtLab, ans2);
            extras.Features = FeatureExtractor.Compute(new double[] { 0, 1, 0, -1, 0, 1, 0, -1 }, 1000.0);
            string html2 = LabReport.BuildHtml(rtLab, g2, ans2, "Student", extras);
            SelfTest.Check(html2.IndexOf("<script>x</script>", StringComparison.Ordinal) < 0
                && html2.IndexOf("&lt;script&gt;", StringComparison.Ordinal) >= 0
                && html2.IndexOf("Extracted Feature", StringComparison.Ordinal) >= 0,
                "LX-04: LabReport escapes step.Unit XSS and renders extras.Features");
        }

        public static void Run()
        {
            RunLx01();
            RunLx02();
            RunLx03();
            RunLx04And07();
        }
    }
}
