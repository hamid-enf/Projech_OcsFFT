// =====================================================================
// ENF OcsFFT — Core / Signals / LabCurriculumEngine.cs
// ---------------------------------------------------------------------
// Unified International-Standard Guided Laboratory, Auto-Grading,
// Fault-Injection & Monte-Carlo Uncertainty Engine across DSP, RF,
// and Robotics (Diploma / BSc / MSc / PhD / Industry).
// Grounded in IEEE 1241, IEEE 1057, IEEE 181, IEEE 754, IEEE 145,
// IEEE 686, IEEE 1139, IEEE 802.11, and ISO/TS 15066.
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public enum LabDomainKind
    {
        DspSignalsAndControl = 0,
        RfMicrowaveAndRadar = 1,
        RoboticsAndMechatronics = 2
    }

    public enum AcademicTierKind
    {
        DiplomaAssociate = 0,
        BachelorBSc = 1,
        MasterMSc = 2,
        PhdPostdoc = 3,
        IndustryRnD = 4
    }

    public sealed class GuidedLabExperiment
    {
        public string Id = "";
        public string Title = "";
        public LabDomainKind Domain;
        public AcademicTierKind Tier;
        public string StandardRef = "";
        public string Objective = "";
        public string Procedure = "";
        public string TargetMetricName = "";
        public string TargetMetricUnit = "";
        public double AcceptanceMin;
        public double AcceptanceMax;
        public string FaultInjectionHint = "";
    }

    public sealed class LabGradingResult
    {
        public string ExperimentId = "";
        public double MeasuredValue;
        public bool Passed;
        public double ScorePct;
        public string VerdictText = "";
        public string Feedback = "";
        public string MarkdownReport = "";
    }

    public sealed class MonteCarloEnvelopeResult
    {
        public int Trials;
        public double[] XAxis = new double[0];
        public double[] NominalY = new double[0];
        public double[] MeanY = new double[0];
        public double[] MinEnvelopeY = new double[0];
        public double[] MaxEnvelopeY = new double[0];
        public double[] P05EnvelopeY = new double[0];
        public double[] P95EnvelopeY = new double[0];
        public double[] MetricSamples = new double[0];
        public double MetricMean;
        public double MetricStdDev;
        public double PassYieldPct;
        public string Summary = "";
    }

    public static class LabCurriculumEngine
    {
        public static GuidedLabExperiment[] GetStandardExperiments(LabDomainKind domain)
        {
            var list = new List<GuidedLabExperiment>();
            if (domain == LabDomainKind.DspSignalsAndControl)
            {
                list.Add(new GuidedLabExperiment
                {
                    Id = "DSP-01",
                    Title = "RC Low-Pass Cutoff & Time Constant (Diploma/BSc)",
                    Domain = LabDomainKind.DspSignalsAndControl,
                    Tier = AcademicTierKind.DiplomaAssociate,
                    StandardRef = "IEEE Std 181 (Step Transition) & IEC 60063",
                    Objective = "Measure -3.01 dB cutoff fc = 1/(2*pi*R*C) and 10%-90% rise time Tr = 2.197*R*C.",
                    Procedure = "Set R=1k, C=100nF (expected fc=1591.5 Hz). Run Transient+Bode and inspect fc.",
                    TargetMetricName = "Cutoff Frequency fc",
                    TargetMetricUnit = "Hz",
                    AcceptanceMin = 1500.0,
                    AcceptanceMax = 1680.0,
                    FaultInjectionHint = "Try OpenCapacitor fault to observe loss of filtering."
                });
                list.Add(new GuidedLabExperiment
                {
                    Id = "DSP-02",
                    Title = "Signals & Systems: Fourier Gibbs & LTI Convolution (BSc)",
                    Domain = LabDomainKind.DspSignalsAndControl,
                    Tier = AcademicTierKind.BachelorBSc,
                    StandardRef = "Oppenheim / MIT 6.003 & IEEE Signal Processing",
                    Objective = "Verify Gibbs overshoot (~8.95%) of N=25 harmonic square wave and discrete convolution.",
                    Procedure = "Run Fourier Series with Square Wave N=25 harmonics and check peak overshoot %.",
                    TargetMetricName = "Gibbs Peak Overshoot",
                    TargetMetricUnit = "%",
                    AcceptanceMin = 7.5,
                    AcceptanceMax = 10.5,
                    FaultInjectionHint = "Increase N to 101 and observe overshoot remains ~8.9% (non-uniform convergence)."
                });
                list.Add(new GuidedLabExperiment
                {
                    Id = "DSP-03",
                    Title = "State-Space LQR Inverted Pendulum Stabilization (MSc)",
                    Domain = LabDomainKind.DspSignalsAndControl,
                    Tier = AcademicTierKind.MasterMSc,
                    StandardRef = "IEEE Control Systems Society Benchmark",
                    Objective = "Stabilize inverted pendulum via continuous LQR (CARE) with < 2.5s settling time.",
                    Procedure = "Verify controllability rank = 4, solve CARE, check closed-loop settling time.",
                    TargetMetricName = "Settling Time",
                    TargetMetricUnit = "s",
                    AcceptanceMin = 0.2,
                    AcceptanceMax = 2.8,
                    FaultInjectionHint = "Increase Q_theta weight to reduce angular excursion."
                });
                list.Add(new GuidedLabExperiment
                {
                    Id = "DSP-04",
                    Title = "IEEE 1241 / 1057 ADC ENOB & Sigma-Delta Noise Shaping (BSc/MSc)",
                    Domain = LabDomainKind.DspSignalsAndControl,
                    Tier = AcademicTierKind.MasterMSc,
                    StandardRef = "IEEE Std 1241-2010 & IEEE Std 1057-2017",
                    Objective = "Measure 4-parameter sine-fit ENOB and verify OSR=64 2nd-order Sigma-Delta ENOB >= 11 bits.",
                    Procedure = "Run IEEE 1241 Sine-Fit & Sigma-Delta analyzer at OSR=64.",
                    TargetMetricName = "Sigma-Delta ENOB",
                    TargetMetricUnit = "bits",
                    AcceptanceMin = 10.5,
                    AcceptanceMax = 20.0,
                    FaultInjectionHint = "Compare 1st-order vs 2nd-order NTF slope (+15 dB/oct vs +9 dB/oct)."
                });
                list.Add(new GuidedLabExperiment
                {
                    Id = "DSP-05",
                    Title = "Compressed Sensing L1 Sparse Recovery vs L2 (PhD/RnD)",
                    Domain = LabDomainKind.DspSignalsAndControl,
                    Tier = AcademicTierKind.PhdPostdoc,
                    StandardRef = "IEEE Trans. Information Theory (Candes/Donoho OMP)",
                    Objective = "Recover K=3 sparse tones from M=48 sub-Nyquist samples (N=256) with SNR >= 20 dB.",
                    Procedure = "Run OMP sparse recovery and verify reconstruction SNR exceeds L2 minimum-norm.",
                    TargetMetricName = "OMP Recovery SNR",
                    TargetMetricUnit = "dB",
                    AcceptanceMin = 18.0,
                    AcceptanceMax = 120.0,
                    FaultInjectionHint = "Reduce M below 2*K*log(N/K) to observe phase transition breakdown."
                });
            }
            else if (domain == LabDomainKind.RfMicrowaveAndRadar)
            {
                list.Add(new GuidedLabExperiment
                {
                    Id = "RF-01",
                    Title = "Transmission Line VSWR & Return Loss (Diploma/BSc)",
                    Domain = LabDomainKind.RfMicrowaveAndRadar,
                    Tier = AcademicTierKind.DiplomaAssociate,
                    StandardRef = "IEEE Std 145 / Pozar Ch. 2",
                    Objective = "Confirm VSWR = (1+|Gamma|)/(1-|Gamma|) = 3.00:1 for ZL = 150 Ohm on 50 Ohm line.",
                    Procedure = "Set Z0=50, ZL=150+j0 Ohm; verify VSWR=3.0 and Return Loss = 6.02 dB.",
                    TargetMetricName = "VSWR",
                    TargetMetricUnit = ":1",
                    AcceptanceMin = 2.9,
                    AcceptanceMax = 3.1,
                    FaultInjectionHint = "Test open/short load (|Gamma|=1) and observe infinite VSWR."
                });
                list.Add(new GuidedLabExperiment
                {
                    Id = "RF-02",
                    Title = "QPSK / 16-QAM BER vs Eb/N0 in AWGN & Rayleigh (BSc)",
                    Domain = LabDomainKind.RfMicrowaveAndRadar,
                    Tier = AcademicTierKind.BachelorBSc,
                    StandardRef = "IEEE 802.11 / Proakis Ch. 4",
                    Objective = "Verify QPSK Monte-Carlo BER at Eb/N0 = 8 dB matches Q(sqrt(2*Eb/N0)) ~ 1.9e-4.",
                    Procedure = "Run BER sweep in AWGN and check simulated vs analytical error rate at 8 dB.",
                    TargetMetricName = "QPSK BER @ 8 dB",
                    TargetMetricUnit = "ratio",
                    AcceptanceMin = 5e-5,
                    AcceptanceMax = 8e-4,
                    FaultInjectionHint = "Switch channel to Rayleigh fading to observe diversity loss."
                });
                list.Add(new GuidedLabExperiment
                {
                    Id = "RF-03",
                    Title = "OFDM Cyclic Prefix & LS Channel Equalization EVM (MSc)",
                    Domain = LabDomainKind.RfMicrowaveAndRadar,
                    Tier = AcademicTierKind.MasterMSc,
                    StandardRef = "IEEE Std 802.11-2020 (OFDM PHY)",
                    Objective = "Achieve post-equalization EVM < 5% (-26 dB) under 3-tap multipath with CP >= delay spread.",
                    Procedure = "Run OFDM transceiver with 16-QAM, CP=16, SNR=28 dB.",
                    TargetMetricName = "OFDM Equalized EVM",
                    TargetMetricUnit = "%",
                    AcceptanceMin = 0.1,
                    AcceptanceMax = 6.0,
                    FaultInjectionHint = "Set CP=0 on dispersive channel to induce severe ISI/ICI."
                });
                list.Add(new GuidedLabExperiment
                {
                    Id = "RF-04",
                    Title = "Automotive FMCW 2D-FFT Radar Range-Doppler & CFAR (MSc/PhD)",
                    Domain = LabDomainKind.RfMicrowaveAndRadar,
                    Tier = AcademicTierKind.PhdPostdoc,
                    StandardRef = "IEEE Std 686 (Radar Definitions) & CA-CFAR",
                    Objective = "Resolve multiple moving vehicles in Range-Doppler beat spectrum with CA-CFAR.",
                    Procedure = "Run 77 GHz FMCW radar with B=150 MHz (1 m range res) and verify target count >= 2.",
                    TargetMetricName = "Detected Targets",
                    TargetMetricUnit = "count",
                    AcceptanceMin = 2.0,
                    AcceptanceMax = 10.0,
                    FaultInjectionHint = "Lower chirp bandwidth to observe range bin merging."
                });
                list.Add(new GuidedLabExperiment
                {
                    Id = "RF-05",
                    Title = "Memory-Polynomial DPD Linearization ACPR Improvement (PhD/RnD)",
                    Domain = LabDomainKind.RfMicrowaveAndRadar,
                    Tier = AcademicTierKind.IndustryRnD,
                    StandardRef = "IEEE Trans. MTT (GMP/MP DPD) & 3GPP ACLR",
                    Objective = "Linearize nonlinear PA with memory effects and improve ACPR by >= 12 dB.",
                    Procedure = "Run Memory-Polynomial DPD training (K=5, M=3) on wideband OFDM waveform.",
                    TargetMetricName = "ACPR Improvement",
                    TargetMetricUnit = "dB",
                    AcceptanceMin = 10.0,
                    AcceptanceMax = 45.0,
                    FaultInjectionHint = "Compare memoryless LUT vs Memory Polynomial on wideband signals."
                });
            }
            else
            {
                list.Add(new GuidedLabExperiment
                {
                    Id = "ROB-01",
                    Title = "2D Planar Yoshikawa Manipulability & Singularity (BSc)",
                    Domain = LabDomainKind.RoboticsAndMechatronics,
                    Tier = AcademicTierKind.BachelorBSc,
                    StandardRef = "IEEE RAS / Yoshikawa (1985) & Craig Ch. 5",
                    Objective = "Verify manipulability index w = L1*L2*|sin(theta2)| peaks at theta2 = 90 deg and vanishes at 0 deg.",
                    Procedure = "Solve 2-link IK near elbow=90 deg vs full extension and check condition number.",
                    TargetMetricName = "Yoshikawa Index w",
                    TargetMetricUnit = "m^2",
                    AcceptanceMin = 0.04,
                    AcceptanceMax = 0.25,
                    FaultInjectionHint = "Move target to boundary r = L1+L2 to trigger singularity warning."
                });
                list.Add(new GuidedLabExperiment
                {
                    Id = "ROB-02",
                    Title = "6-DOF Full Pose IK & MoveJ vs MoveL Deviation (BSc/MSc)",
                    Domain = LabDomainKind.RoboticsAndMechatronics,
                    Tier = AcademicTierKind.BachelorBSc,
                    StandardRef = "IEEE RAS / Standard D-H Convention",
                    Objective = "Achieve full 6-DOF pose IK (position < 15 mm, orientation < 2 deg) and compare MoveL straightness.",
                    Procedure = "Run 6-DOF Pose IK and MoveJ vs MoveL comparison between pick/place stations.",
                    TargetMetricName = "6-DOF Pose Position Err",
                    TargetMetricUnit = "mm",
                    AcceptanceMin = 0.0,
                    AcceptanceMax = 15.0,
                    FaultInjectionHint = "Pass near wrist singularity (J5 ~ 0 deg) during MoveL to observe high joint rates."
                });
                list.Add(new GuidedLabExperiment
                {
                    Id = "ROB-03",
                    Title = "Rigid-Body RNE Dynamics: Computed Torque vs PID (MSc)",
                    Domain = LabDomainKind.RoboticsAndMechatronics,
                    Tier = AcademicTierKind.MasterMSc,
                    StandardRef = "IEEE Trans. Robotics (Luh-Walker-Paul RNE)",
                    Objective = "Demonstrate Computed Torque feed-forward reduces RMS tracking error by > 2x vs uncompensated PID.",
                    Procedure = "Run dynamic trajectory simulation and compare Computed Torque vs PD/PID RMSE.",
                    TargetMetricName = "Computed Torque RMSE",
                    TargetMetricUnit = "deg",
                    AcceptanceMin = 0.0,
                    AcceptanceMax = 2.5,
                    FaultInjectionHint = "Enable Adaptive Slotine-Li mode under +100% payload uncertainty."
                });
                list.Add(new GuidedLabExperiment
                {
                    Id = "ROB-04",
                    Title = "A* / RRT* Motion Planning & EKF-SLAM Uncertainty (MSc/PhD)",
                    Domain = LabDomainKind.RoboticsAndMechatronics,
                    Tier = AcademicTierKind.MasterMSc,
                    StandardRef = "IEEE ICRA / Durrant-Whyte EKF-SLAM",
                    Objective = "Plan collision-free path via A*/RRT* and keep EKF-SLAM ATE below pure-odometry drift.",
                    Procedure = "Run EKF-SLAM with LiDAR landmarks and compare EKF ATE vs dead-reckoning drift.",
                    TargetMetricName = "EKF vs Odometry Drift Ratio",
                    TargetMetricUnit = "ratio",
                    AcceptanceMin = 0.01,
                    AcceptanceMax = 0.70,
                    FaultInjectionHint = "Reduce landmark count to observe 3-sigma covariance ellipse growth."
                });
                list.Add(new GuidedLabExperiment
                {
                    Id = "ROB-05",
                    Title = "ISO/TS 15066 Collaborative Speed/Separation & Impedance Control (PhD/Industry)",
                    Domain = LabDomainKind.RoboticsAndMechatronics,
                    Tier = AcademicTierKind.IndustryRnD,
                    StandardRef = "ISO/TS 15066:2016 & IEEE Impedance Control",
                    Objective = "Verify compliant contact force stays below ISO 15066 quasi-static threshold (140 N) via impedance control.",
                    Procedure = "Run Cartesian Impedance contact test against virtual wall stiffness.",
                    TargetMetricName = "Steady Contact Force",
                    TargetMetricUnit = "N",
                    AcceptanceMin = 1.0,
                    AcceptanceMax = 140.0,
                    FaultInjectionHint = "Increase virtual stiffness Kd to observe stiff impact transient."
                });
            }
            return list.ToArray();
        }

        public static LabGradingResult GradeExperiment(GuidedLabExperiment exp, double measuredValue, string extraNotes = "")
        {
            if (exp == null) throw new ArgumentNullException("exp");
            bool finite = !double.IsNaN(measuredValue) && !double.IsInfinity(measuredValue);
            bool passed = finite && measuredValue >= exp.AcceptanceMin && measuredValue <= exp.AcceptanceMax;
            double score = 0.0;
            if (finite)
            {
                if (passed)
                {
                    score = 100.0;
                }
                else
                {
                    double span = Math.Max(1e-6, exp.AcceptanceMax - exp.AcceptanceMin);
                    double dist = measuredValue < exp.AcceptanceMin
                        ? (exp.AcceptanceMin - measuredValue)
                        : (measuredValue - exp.AcceptanceMax);
                    score = Math.Max(0.0, 100.0 * Math.Exp(-dist / span));
                }
            }

            string verdict = passed ? "PASS (Meets Exercise Target; not a standards certification)" : "FAIL (Outside Exercise Target)";
            string feedback = passed
                ? string.Format(CultureInfo.InvariantCulture,
                    "Measured {0} = {1:G5} {2} falls within [{3:G5}, {4:G5}] per {5}.",
                    exp.TargetMetricName, measuredValue, exp.TargetMetricUnit,
                    exp.AcceptanceMin, exp.AcceptanceMax, "exercise target (" + exp.StandardRef + "; not DUT compliance)")
                : string.Format(CultureInfo.InvariantCulture,
                    "Measured {0} = {1:G5} {2} is outside [{3:G5}, {4:G5}] ({5}). Hint: {6}",
                    exp.TargetMetricName, measuredValue, exp.TargetMetricUnit,
                    exp.AcceptanceMin, exp.AcceptanceMax, exp.StandardRef, exp.FaultInjectionHint);

            var md = new StringBuilder();
            md.AppendLine("# ENF Instrument Studio Digital Lab Report — " + exp.Id + ": " + exp.Title);
            md.AppendLine("- **Academic Tier:** " + exp.Tier);
            md.AppendLine("- **International Standard:** " + exp.StandardRef);
            md.AppendLine("- **Objective:** " + exp.Objective);
            md.AppendLine("- **Verdict:** **" + verdict + "** (Score: " + score.ToString("F1", CultureInfo.InvariantCulture) + "%)");
            md.AppendLine("- **Measured Metric:** " + exp.TargetMetricName + " = `" + measuredValue.ToString("G6", CultureInfo.InvariantCulture) + " " + exp.TargetMetricUnit + "`");
            md.AppendLine("- **Acceptance Band:** `[" + exp.AcceptanceMin.ToString("G5", CultureInfo.InvariantCulture) + ", " + exp.AcceptanceMax.ToString("G5", CultureInfo.InvariantCulture) + "] " + exp.TargetMetricUnit + "`");
            md.AppendLine("- **Evaluation:** " + feedback);
            if (!string.IsNullOrWhiteSpace(extraNotes))
            {
                md.AppendLine();
                md.AppendLine("## Instrument Notes");
                md.AppendLine("```");
                md.AppendLine(extraNotes.Trim());
                md.AppendLine("```");
            }

            return new LabGradingResult
            {
                ExperimentId = exp.Id,
                MeasuredValue = measuredValue,
                Passed = passed,
                ScorePct = score,
                VerdictText = verdict,
                Feedback = feedback,
                MarkdownReport = md.ToString()
            };
        }

        /// <summary>
        /// Generic Monte Carlo Tolerance & Corner Envelope runner (IEEE reliability / Six-Sigma style).
        /// Evaluates `evaluateTrial(rng, out scalarMetric)` over `trials` iterations.
        /// </summary>
        public static MonteCarloEnvelopeResult RunToleranceMonteCarlo(
            double[] xAxis,
            double[] nominalY,
            int trials,
            double passMin,
            double passMax,
            Func<Random, double[]> evaluateCurveTrial,
            Func<double[], double> extractMetric,
            int seed = 2026)
        {
            if (xAxis == null || nominalY == null || xAxis.Length != nominalY.Length || xAxis.Length == 0)
                throw new ArgumentException("Nominal curve arrays must be non-empty and match length.");
            if (evaluateCurveTrial == null || extractMetric == null)
                throw new ArgumentNullException("evaluateCurveTrial");

            int nPts = xAxis.Length;
            int nTr = Math.Max(10, Math.Min(500, trials));
            var rng = new Random(seed);

            var allCurves = new double[nTr][];
            var metrics = new double[nTr];
            var meanY = new double[nPts];
            var minY = new double[nPts];
            var maxY = new double[nPts];
            var p05Y = new double[nPts];
            var p95Y = new double[nPts];

            for (int k = 0; k < nPts; k++)
            {
                minY[k] = double.PositiveInfinity;
                maxY[k] = double.NegativeInfinity;
            }

            int passedCount = 0;
            double mSum = 0.0;
            for (int t = 0; t < nTr; t++)
            {
                double[] y = evaluateCurveTrial(rng);
                allCurves[t] = y;
                double m = extractMetric(y);
                metrics[t] = m;
                mSum += m;
                if (!double.IsNaN(m) && m >= passMin && m <= passMax) passedCount++;

                for (int k = 0; k < nPts; k++)
                {
                    double v = k < y.Length ? y[k] : nominalY[k];
                    meanY[k] += v;
                    if (v < minY[k]) minY[k] = v;
                    if (v > maxY[k]) maxY[k] = v;
                }
            }

            var col = new double[nTr];
            int idx05 = Math.Max(0, (int)Math.Floor(0.05 * (nTr - 1)));
            int idx95 = Math.Min(nTr - 1, (int)Math.Ceiling(0.95 * (nTr - 1)));
            for (int k = 0; k < nPts; k++)
            {
                meanY[k] /= nTr;
                for (int t = 0; t < nTr; t++)
                    col[t] = k < allCurves[t].Length ? allCurves[t][k] : nominalY[k];
                Array.Sort(col);
                p05Y[k] = col[idx05];
                p95Y[k] = col[idx95];
            }

            double mMean = mSum / nTr;
            double mVar = 0.0;
            for (int t = 0; t < nTr; t++)
            {
                double d = metrics[t] - mMean;
                mVar += d * d;
            }
            double mStd = Math.Sqrt(mVar / Math.Max(1, nTr - 1));
            double yieldPct = 100.0 * passedCount / nTr;

            return new MonteCarloEnvelopeResult
            {
                Trials = nTr,
                XAxis = (double[])xAxis.Clone(),
                NominalY = (double[])nominalY.Clone(),
                MeanY = meanY,
                MinEnvelopeY = minY,
                MaxEnvelopeY = maxY,
                P05EnvelopeY = p05Y,
                P95EnvelopeY = p95Y,
                MetricSamples = metrics,
                MetricMean = mMean,
                MetricStdDev = mStd,
                PassYieldPct = yieldPct,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Monte Carlo ({0} trials): Mean={1:G5} +/- {2:G4} (1-sigma) | Yield={3:F1}% inside [{4:G4}, {5:G4}]",
                    nTr, mMean, mStd, yieldPct, passMin, passMax)
            };
        }

        public static double NextGaussian(Random rng)
        {
            double u1 = Math.Max(1e-12, rng.NextDouble());
            double u2 = rng.NextDouble();
            return Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2.0 * Math.PI * u2);
        }
    }
}
