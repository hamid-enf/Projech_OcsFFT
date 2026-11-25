// =====================================================================
// ENF OcsFFT — Core / Signals / OnlineLabPlatformEngine.cs
// ---------------------------------------------------------------------
// IEEE 1876-2019 / IMS LTI 1.3 / ISO-IEC 17025 Online Lab Platform:
//   1. .ocslab Reproducible Experiment Package (SHA-256 integrity hash)
//   2. Mystery Fault Diagnosis Engine (blind fault injection & grading)
//   3. Multi-User Hardware Queue/Reservation Broker (STM32 / Remote Rig)
//   4. IEEE 1876 JSON-RPC Dispatcher & IMS LTI 1.3 Grade Passback Payload
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public enum MysteryFaultCategory
    {
        DspOpenCapacitor = 0,
        DspShortedCapacitor = 1,
        DspDriftedResistor50 = 2,
        RfBrokenMatchShunt = 3,
        RfPaCompressionDrift = 4,
        RoboticsPayloadOverload = 5,
        RoboticsEncoderBias = 6
    }

    public sealed class MysteryFaultChallenge
    {
        public string ChallengeId = "";
        public LabDomainKind Domain;
        public MysteryFaultCategory HiddenFault;
        public double[] AxisX = new double[0];
        public double[] NominalY = new double[0];
        public double[] MeasuredFaultedY = new double[0];
        public string SymptomSummary = "";
        public string[] CandidateLabels = new string[0];
    }

    public sealed class MysteryFaultGrade
    {
        public bool Correct;
        public double ScorePct;
        public string Verdict = "";
        public string Explanation = "";
    }

    public sealed class HardwareReservationSlot
    {
        public string ReservationId = "";
        public string StudentId = "";
        public string InstrumentName = "STM32H743-DAQ";
        public DateTime ExpiresUtc;
        public bool IsActive;
    }

    public sealed class OnlineLabPackage
    {
        public string FormatVersion = "OCSLAB-1.0";
        public string StandardRef = "IEEE Std 1876-2019 / ISO-IEC 17025";
        public string ExperimentId = "";
        public string StudentId = "";
        public string Domain = "";
        public int Seed;
        public string CreatedUtc = "";
        public double MeasuredValue;
        public double ScorePct;
        public bool Passed;
        public string Notes = "";
        public string Sha256Hash = "";
    }

    public static class OnlineLabPlatformEngine
    {
        private static readonly List<HardwareReservationSlot> _queue = new List<HardwareReservationSlot>();

        // ==============================================================
        // 1. .OCSLAB REPRODUCIBLE PACKAGE & SHA-256 INTEGRITY
        // ==============================================================
        public static OnlineLabPackage CreateLabPackage(
            string experimentId,
            string studentId,
            LabDomainKind domain,
            int seed,
            double measuredValue,
            double scorePct,
            bool passed,
            string notes)
        {
            var pkg = new OnlineLabPackage
            {
                ExperimentId = string.IsNullOrWhiteSpace(experimentId) ? "LAB-01" : experimentId.Trim(),
                StudentId = string.IsNullOrWhiteSpace(studentId) ? "student" : studentId.Trim(),
                Domain = domain.ToString(),
                Seed = seed,
                CreatedUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture),
                MeasuredValue = measuredValue,
                ScorePct = scorePct,
                Passed = passed,
                Notes = notes ?? ""
            };
            pkg.Sha256Hash = ComputePackageHash(pkg);
            return pkg;
        }

        public static string SerializeLabPackageJson(OnlineLabPackage pkg)
        {
            if (pkg == null) throw new ArgumentNullException("pkg");
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"format\": \"" + EscapeJson(pkg.FormatVersion) + "\",");
            sb.AppendLine("  \"standard\": \"" + EscapeJson(pkg.StandardRef) + "\",");
            sb.AppendLine("  \"experimentId\": \"" + EscapeJson(pkg.ExperimentId) + "\",");
            sb.AppendLine("  \"studentId\": \"" + EscapeJson(pkg.StudentId) + "\",");
            sb.AppendLine("  \"domain\": \"" + EscapeJson(pkg.Domain) + "\",");
            sb.AppendLine("  \"seed\": " + pkg.Seed.ToString(CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"createdUtc\": \"" + EscapeJson(pkg.CreatedUtc) + "\",");
            sb.AppendLine("  \"measuredValue\": " + pkg.MeasuredValue.ToString("G9", CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"scorePct\": " + pkg.ScorePct.ToString("F2", CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"passed\": " + (pkg.Passed ? "true" : "false") + ",");
            sb.AppendLine("  \"notes\": \"" + EscapeJson(pkg.Notes) + "\",");
            sb.AppendLine("  \"sha256\": \"" + EscapeJson(pkg.Sha256Hash) + "\"");
            sb.Append("}");
            return sb.ToString();
        }

        public static bool VerifyLabPackageIntegrity(OnlineLabPackage pkg)
        {
            if (pkg == null || string.IsNullOrEmpty(pkg.Sha256Hash)) return false;
            return string.Equals(pkg.Sha256Hash, ComputePackageHash(pkg), StringComparison.OrdinalIgnoreCase);
        }

        public static string BuildLti13GradePassbackJson(OnlineLabPackage pkg, string ltiLineItemUrl)
        {
            if (pkg == null) throw new ArgumentNullException("pkg");
            string url = string.IsNullOrWhiteSpace(ltiLineItemUrl) ? "https://lms.example.edu/lti/lineitems/1/scores" : ltiLineItemUrl.Trim();
            var sb = new StringBuilder();
            sb.AppendLine("{");
            sb.AppendLine("  \"ltiVersion\": \"1.3\",");
            sb.AppendLine("  \"service\": \"IMS-LTI-AGS-Score\",");
            sb.AppendLine("  \"lineItem\": \"" + EscapeJson(url) + "\",");
            sb.AppendLine("  \"userId\": \"" + EscapeJson(pkg.StudentId) + "\",");
            sb.AppendLine("  \"scoreGiven\": " + pkg.ScorePct.ToString("F2", CultureInfo.InvariantCulture) + ",");
            sb.AppendLine("  \"scoreMaximum\": 100.0,");
            sb.AppendLine("  \"activityProgress\": \"Completed\",");
            sb.AppendLine("  \"gradingProgress\": \"FullyGraded\",");
            sb.AppendLine("  \"timestamp\": \"" + EscapeJson(pkg.CreatedUtc) + "\",");
            sb.AppendLine("  \"comment\": \"" + EscapeJson(pkg.ExperimentId + " SHA256=" + pkg.Sha256Hash.Substring(0, Math.Min(12, pkg.Sha256Hash.Length))) + "\"");
            sb.Append("}");
            return sb.ToString();
        }

        // ==============================================================
        // 2. MYSTERY FAULT DIAGNOSIS ENGINE (BLIND ABET LAB CHALLENGE)
        // ==============================================================
        public static MysteryFaultChallenge GenerateMysteryFault(LabDomainKind domain, int seed)
        {
            var rng = new Random(seed);
            if (domain == LabDomainKind.DspSignalsAndControl)
            {
                MysteryFaultCategory[] pool =
                {
                    MysteryFaultCategory.DspOpenCapacitor,
                    MysteryFaultCategory.DspShortedCapacitor,
                    MysteryFaultCategory.DspDriftedResistor50
                };
                MysteryFaultCategory pick = pool[rng.Next(pool.Length)];
                CircuitSpec nomSpec = CircuitLabEngine.Describe(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 100.0, 10e-3, 100e-9);
                double fs = Math.Max(20000.0, nomSpec.RecommendedSampleRateHz);
                double[] step = CircuitLabEngine.BuildStimulus(CircuitStimulusMode.Step, fs, 300, 5.0, 0.0, nomSpec.RecommendedSquareHz, nomSpec);
                CircuitSimulationResult nom = CircuitLabEngine.Simulate(CircuitTopology.RlcSeries, CircuitOutputNode.Primary, 100.0, 10e-3, 100e-9, step, fs);
                CircuitFaultKind fk = pick == MysteryFaultCategory.DspOpenCapacitor ? CircuitFaultKind.OpenCapacitor
                    : (pick == MysteryFaultCategory.DspShortedCapacitor ? CircuitFaultKind.ShortedCapacitor : CircuitFaultKind.DriftedResistorPlus50Pct);
                CircuitSimulationResult fault = ModernControlAndCircuitsEngine.SimulateCircuitWithFault(nomSpec, fk);

                return new MysteryFaultChallenge
                {
                    ChallengeId = "MF-DSP-" + seed,
                    Domain = domain,
                    HiddenFault = pick,
                    AxisX = nom.TimeSeconds,
                    NominalY = nom.OutputVolts,
                    MeasuredFaultedY = fault.OutputVolts,
                    SymptomSummary = string.Format(CultureInfo.InvariantCulture,
                        "Mystery DSP/Circuit Fault #{0}: Nominal Steady={1:F2}V (OS={2:F1}%) vs Measured Steady={3:F2}V (OS={4:F1}%). Inspect transient curve and diagnose.",
                        seed, nom.StepMetrics.SteadyState, nom.StepMetrics.OvershootPct,
                        fault.StepMetrics.SteadyState, fault.StepMetrics.OvershootPct),
                    CandidateLabels = new[] { "DspOpenCapacitor", "DspShortedCapacitor", "DspDriftedResistor50" }
                };
            }
            if (domain == LabDomainKind.RfMicrowaveAndRadar)
            {
                MysteryFaultCategory pick = rng.Next(2) == 0 ? MysteryFaultCategory.RfBrokenMatchShunt : MysteryFaultCategory.RfPaCompressionDrift;
                const int n = 81;
                var x = new double[n];
                var nom = new double[n];
                var meas = new double[n];
                for (int i = 0; i < n; i++)
                {
                    double f = 2.0 + 0.0125 * i; // 2.0..3.0 GHz
                    x[i] = f;
                    double d = (f - 2.45) / 0.12;
                    nom[i] = -24.0 / (1.0 + d * d);
                    meas[i] = pick == MysteryFaultCategory.RfBrokenMatchShunt
                        ? -3.2 / (1.0 + 0.25 * d * d) // lost resonance match -> poor S11
                        : -17.0 / (1.0 + d * d) + 3.5 * Math.Sin(d * 2.0); // compression / drift
                }
                return new MysteryFaultChallenge
                {
                    ChallengeId = "MF-RF-" + seed,
                    Domain = domain,
                    HiddenFault = pick,
                    AxisX = x,
                    NominalY = nom,
                    MeasuredFaultedY = meas,
                    SymptomSummary = string.Format(CultureInfo.InvariantCulture,
                        "Mystery RF Fault #{0}: Measured S11 minimum={1:F1} dB vs Nominal -24.0 dB at 2.45 GHz.",
                        seed, MinArray(meas)),
                    CandidateLabels = new[] { "RfBrokenMatchShunt", "RfPaCompressionDrift" }
                };
            }

            // Robotics Mystery Fault
            MysteryFaultCategory robPick = rng.Next(2) == 0 ? MysteryFaultCategory.RoboticsPayloadOverload : MysteryFaultCategory.RoboticsEncoderBias;
            const int nR = 100;
            var tR = new double[nR];
            var nomR = new double[nR];
            var measR = new double[nR];
            for (int i = 0; i < nR; i++)
            {
                double t = i * 0.02;
                tR[i] = t;
                nomR[i] = 45.0 * (1.0 - Math.Exp(-3.5 * t) * Math.Cos(5.0 * t));
                measR[i] = robPick == MysteryFaultCategory.RoboticsPayloadOverload
                    ? 45.0 * (1.0 - Math.Exp(-1.4 * t) * Math.Cos(3.2 * t)) // heavy sluggish overshoot
                    : 45.0 * (1.0 - Math.Exp(-3.5 * t) * Math.Cos(5.0 * t)) + 4.8; // steady-state encoder offset
            }
            return new MysteryFaultChallenge
            {
                ChallengeId = "MF-ROB-" + seed,
                Domain = domain,
                HiddenFault = robPick,
                AxisX = tR,
                NominalY = nomR,
                MeasuredFaultedY = measR,
                SymptomSummary = string.Format(CultureInfo.InvariantCulture,
                    "Mystery Robotics Fault #{0}: Steady-State={1:F2}° (Ref=45.0°), Peak={2:F2}°. Diagnose root cause.",
                    seed, measR[nR - 1], MaxArray(measR)),
                CandidateLabels = new[] { "RoboticsPayloadOverload", "RoboticsEncoderBias" }
            };
        }

        public static MysteryFaultGrade GradeMysteryFault(MysteryFaultChallenge challenge, MysteryFaultCategory studentGuess)
        {
            if (challenge == null) throw new ArgumentNullException("challenge");
            bool ok = (studentGuess == challenge.HiddenFault);
            return new MysteryFaultGrade
            {
                Correct = ok,
                ScorePct = ok ? 100.0 : 0.0,
                Verdict = ok ? "CORRECT DIAGNOSIS (100%)" : "INCORRECT DIAGNOSIS (0%)",
                Explanation = string.Format(CultureInfo.InvariantCulture,
                    "Challenge {0}: Hidden fault was [{1}], your diagnosis was [{2}].",
                    challenge.ChallengeId, challenge.HiddenFault, studentGuess)
            };
        }

        // ==============================================================
        // 3. REMOTE HARDWARE QUEUE & IEEE 1876 JSON-RPC DISPATCHER
        // ==============================================================
        public static HardwareReservationSlot ReserveHardwareSlot(string studentId, string instrumentName, int minutes = 15)
        {
            DateTime now = DateTime.UtcNow;
            for (int i = _queue.Count - 1; i >= 0; i--)
                if (_queue[i].ExpiresUtc <= now) _queue.RemoveAt(i);

            var slot = new HardwareReservationSlot
            {
                ReservationId = "RES-" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant(),
                StudentId = string.IsNullOrWhiteSpace(studentId) ? "student" : studentId.Trim(),
                InstrumentName = string.IsNullOrWhiteSpace(instrumentName) ? "STM32H743-DAQ" : instrumentName.Trim(),
                ExpiresUtc = now.AddMinutes(Math.Max(1, Math.Min(120, minutes))),
                IsActive = _queue.Count == 0
            };
            _queue.Add(slot);
            return slot;
        }

        public static string HandleIeee1876JsonRpc(string method, string studentId)
        {
            string m = (method ?? "").Trim();
            if (m == "lab.list")
                return "{\"jsonrpc\":\"2.0\",\"result\":{\"domains\":[\"DSP\",\"RF\",\"Robotics\"],\"standard\":\"IEEE 1876-2019\"}}";
            if (m == "hw.reserve")
            {
                HardwareReservationSlot s = ReserveHardwareSlot(studentId, "STM32H743-HIL", 15);
                return string.Format(CultureInfo.InvariantCulture,
                    "{{\"jsonrpc\":\"2.0\",\"result\":{{\"reservationId\":\"{0}\",\"active\":{1},\"queueDepth\":{2}}}}}",
                    s.ReservationId, s.IsActive ? "true" : "false", _queue.Count);
            }
            if (m == "lab.ping")
                return "{\"jsonrpc\":\"2.0\",\"result\":{\"status\":\"online\",\"protocol\":\"IEEE-1876-JSON-RPC\"}}";
            return "{\"jsonrpc\":\"2.0\",\"error\":{\"code\":-32601,\"message\":\"Method not found\"}}";
        }

        private static string ComputePackageHash(OnlineLabPackage pkg)
        {
            string canonical = string.Format(CultureInfo.InvariantCulture,
                "{0}|{1}|{2}|{3}|{4}|{5:G9}|{6:F2}|{7}",
                pkg.FormatVersion, pkg.ExperimentId, pkg.StudentId, pkg.Domain, pkg.Seed,
                pkg.MeasuredValue, pkg.ScorePct, pkg.Passed);
            using (SHA256 sha = SHA256.Create())
            {
                byte[] bytes = sha.ComputeHash(Encoding.UTF8.GetBytes(canonical));
                var sb = new StringBuilder(bytes.Length * 2);
                for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        private static string EscapeJson(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            return s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n");
        }

        private static double MinArray(double[] a)
        {
            double m = double.PositiveInfinity;
            for (int i = 0; i < a.Length; i++) if (a[i] < m) m = a[i];
            return m;
        }

        private static double MaxArray(double[] a)
        {
            double m = double.NegativeInfinity;
            for (int i = 0; i < a.Length; i++) if (a[i] > m) m = a[i];
            return m;
        }
    }
}
