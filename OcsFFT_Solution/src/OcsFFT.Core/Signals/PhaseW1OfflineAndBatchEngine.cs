// =====================================================================
// ENF OcsFFT — Core / Signals / PhaseW1OfflineAndBatchEngine.cs
// ---------------------------------------------------------------------
// Phase W1 — Offline-First Full-State Workspace Bundle, Instructor Batch
// Grader (.ocslab -> CSV/HTML+SVG + ABET Attainment), Extended Offline
// Dataset & Component Vault, and Bilingual (FA/EN) Compliance Badges:
//   1. FullLabWorkspaceBundle (.ocsproj v2 JSON + SHA-256 Integrity)
//   2. OfflineBatchGrader (HMAC Verification + ABET Outcome Summary)
//   3. Extended Offline Vault (3-Phase PQ, Multi-Mic GCC-PHAT, OSLT .s2p,
//      SCARA/UR5e URDF, Extended Analog IC & Power Vault)
//   4. Bilingual (FA/EN) Experiment Guides & IEEE/IEC/ISO Compliance Badge
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public enum ComplianceLevel
    {
        Pass = 0,
        Marginal = 1,
        Fail = 2
    }

    public sealed class ComplianceBadgeResult
    {
        public ComplianceLevel Level;
        public string StandardCode = "";
        public string MetricSummary = "";
        public string BadgeText = "";
    }

    public sealed class FullLabWorkspaceBundle
    {
        public string FormatVersion = "2.0-offline";
        public string ProjectName = "OcsFFT_Full_Workspace";
        public string ActiveLab = "DSP";
        public int DspModeIndex;
        public int RfModeIndex;
        public int RoboticsModeIndex;
        public double DspParamA = 5.0;
        public double DspParamB = 1000.0;
        public double RfFreqGhz = 2.45;
        public double RfParamA = 24.0;
        public double RfParamB = 25.0;
        public double RobX = 0.42;
        public double RobY = 0.18;
        public double RobZ = 0.34;
        public double RobLoadKg = 3.5;
        public string BreadboardNetSpec = "R:2:6:330;LED:6:10:1.85";
        public string SmithLadderSpec = "ShuntC:1.6;SeriesL:2.8";
        public string SlamWallsSpec = "3.0,0.5,3.0,3.2";
        public string ImportedTouchstonePath = "";
        public string ImportedEdfPath = "";
        public string ImportedCf32Path = "";
        public string ImportedUrdfPath = "";
        public string Notes = "";
        public string SavedUtc = "";
        public string Sha256 = "";
    }

    public sealed class StudentSubmissionRecord
    {
        public string FileName = "";
        public string StudentId = "";
        public string ExperimentId = "";
        public string StandardRef = "";
        public string AbetOutcome = "SO-1/SO-6";
        public double ScorePct;
        public bool SignatureValid;
        public string Status = "";
    }

    public sealed class OfflineBatchGradeReport
    {
        public int TotalSubmissions;
        public int ValidSignatures;
        public double MeanScorePct;
        public double PassRatePct;
        public string AbetSummary = "";
        public string CsvExport = "";
        public string HtmlReport = "";
        public StudentSubmissionRecord[] Records = new StudentSubmissionRecord[0];
    }

    public sealed class ExtendedOfflineAsset
    {
        public string AssetId = "";
        public string Domain = "";
        public string Title = "";
        public string StandardRef = "";
        public string TextPayload = "";
        public double[] AxisX = new double[0];
        public double[] SeriesA = new double[0];
        public double[] SeriesB = new double[0];
        public double[] SeriesC = new double[0];
        public string Summary = "";
    }

    public sealed class BilingualLabGuide
    {
        public string ModuleKey = "";
        public string StandardRef = "";
        public string EnglishText = "";
        public string PersianText = "";
    }

    public static class PhaseW1OfflineAndBatchEngine
    {
        // ==============================================================
        // 1. FULL-STATE .ocsproj v2 SNAPSHOT (SERIALIZE + VERIFY + DISK)
        // ==============================================================
        public static string SerializeFullWorkspace(FullLabWorkspaceBundle b)
        {
            if (b == null) b = new FullLabWorkspaceBundle();
            b.SavedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            var sb = new StringBuilder();
            sb.Append("{");
            AppendJsonStr(sb, "ver", b.FormatVersion, true);
            AppendJsonStr(sb, "project", b.ProjectName, false);
            AppendJsonStr(sb, "activeLab", b.ActiveLab, false);
            AppendJsonInt(sb, "dspMode", b.DspModeIndex);
            AppendJsonInt(sb, "rfMode", b.RfModeIndex);
            AppendJsonInt(sb, "robMode", b.RoboticsModeIndex);
            AppendJsonDbl(sb, "dspA", b.DspParamA);
            AppendJsonDbl(sb, "dspB", b.DspParamB);
            AppendJsonDbl(sb, "rfGHz", b.RfFreqGhz);
            AppendJsonDbl(sb, "rfA", b.RfParamA);
            AppendJsonDbl(sb, "rfB", b.RfParamB);
            AppendJsonDbl(sb, "robX", b.RobX);
            AppendJsonDbl(sb, "robY", b.RobY);
            AppendJsonDbl(sb, "robZ", b.RobZ);
            AppendJsonDbl(sb, "robLoad", b.RobLoadKg);
            AppendJsonStr(sb, "bbNet", b.BreadboardNetSpec, false);
            AppendJsonStr(sb, "smith", b.SmithLadderSpec, false);
            AppendJsonStr(sb, "walls", b.SlamWallsSpec, false);
            AppendJsonStr(sb, "s2pPath", b.ImportedTouchstonePath, false);
            AppendJsonStr(sb, "edfPath", b.ImportedEdfPath, false);
            AppendJsonStr(sb, "cf32Path", b.ImportedCf32Path, false);
            AppendJsonStr(sb, "urdfPath", b.ImportedUrdfPath, false);
            AppendJsonStr(sb, "notes", b.Notes, false);
            AppendJsonStr(sb, "savedUtc", b.SavedUtc, false);
            string body = sb.ToString();
            b.Sha256 = ComputeSha256(body);
            return body + ",\"sha256\":\"" + b.Sha256 + "\"}";
        }

        public static bool DeserializeFullWorkspace(string json, out FullLabWorkspaceBundle b)
        {
            b = new FullLabWorkspaceBundle();
            if (string.IsNullOrWhiteSpace(json)) return false;
            int idx = json.LastIndexOf(",\"sha256\":\"", StringComparison.Ordinal);
            if (idx <= 0) return false;
            string body = json.Substring(0, idx);
            int qEnd = json.IndexOf('"', idx + 11);
            if (qEnd <= idx + 11) return false;
            string sig = json.Substring(idx + 11, qEnd - (idx + 11));
            if (!string.Equals(sig, ComputeSha256(body), StringComparison.OrdinalIgnoreCase)) return false;

            b.FormatVersion = ReadStr(body, "ver", b.FormatVersion);
            b.ProjectName = ReadStr(body, "project", b.ProjectName);
            b.ActiveLab = ReadStr(body, "activeLab", b.ActiveLab);
            b.DspModeIndex = ReadInt(body, "dspMode", 0);
            b.RfModeIndex = ReadInt(body, "rfMode", 0);
            b.RoboticsModeIndex = ReadInt(body, "robMode", 0);
            b.DspParamA = ReadDbl(body, "dspA", 5.0);
            b.DspParamB = ReadDbl(body, "dspB", 1000.0);
            b.RfFreqGhz = ReadDbl(body, "rfGHz", 2.45);
            b.RfParamA = ReadDbl(body, "rfA", 24.0);
            b.RfParamB = ReadDbl(body, "rfB", 25.0);
            b.RobX = ReadDbl(body, "robX", 0.42);
            b.RobY = ReadDbl(body, "robY", 0.18);
            b.RobZ = ReadDbl(body, "robZ", 0.34);
            b.RobLoadKg = ReadDbl(body, "robLoad", 3.5);
            b.BreadboardNetSpec = ReadStr(body, "bbNet", b.BreadboardNetSpec);
            b.SmithLadderSpec = ReadStr(body, "smith", b.SmithLadderSpec);
            b.SlamWallsSpec = ReadStr(body, "walls", b.SlamWallsSpec);
            b.ImportedTouchstonePath = ReadStr(body, "s2pPath", "");
            b.ImportedEdfPath = ReadStr(body, "edfPath", "");
            b.ImportedCf32Path = ReadStr(body, "cf32Path", "");
            b.ImportedUrdfPath = ReadStr(body, "urdfPath", "");
            b.Notes = ReadStr(body, "notes", "");
            b.SavedUtc = ReadStr(body, "savedUtc", "");
            b.Sha256 = sig;
            return true;
        }

        public static string SaveFullWorkspaceToDisk(string filePath, FullLabWorkspaceBundle bundle)
        {
            if (string.IsNullOrWhiteSpace(filePath))
                filePath = Path.Combine(OfflineDiskAndFormatsEngine.GetDefaultAppDataFolder(), "full_workspace_v2.ocsproj");
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string json = SerializeFullWorkspace(bundle);
            File.WriteAllText(filePath, json, Encoding.UTF8);
            return filePath;
        }

        public static bool LoadFullWorkspaceFromDisk(string filePath, out FullLabWorkspaceBundle bundle)
        {
            bundle = new FullLabWorkspaceBundle();
            if (string.IsNullOrWhiteSpace(filePath))
                filePath = Path.Combine(OfflineDiskAndFormatsEngine.GetDefaultAppDataFolder(), "full_workspace_v2.ocsproj");
            if (!File.Exists(filePath)) return false;
            return DeserializeFullWorkspace(File.ReadAllText(filePath, Encoding.UTF8), out bundle);
        }

        // ==============================================================
        // 2. OFFLINE INSTRUCTOR BATCH GRADER (.ocslab -> CSV / HTML)
        // ==============================================================
        public static string BuildSignedOcslabSubmission(string studentId, string experimentId, string standardRef,
            string abetOutcome, double scorePct, string hmacSecret)
        {
            string ts = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            double clamped = Math.Max(0.0, Math.Min(100.0, scorePct));
            string payload = string.Format(CultureInfo.InvariantCulture,
                "{0}|{1}|{2}|{3}|{4:F2}|{5}",
                studentId ?? "STU_ANON", experimentId ?? "EXP-01", standardRef ?? "IEEE",
                abetOutcome ?? "SO-1", clamped, ts);
            string hmac = ComputeHmacHex(payload, hmacSecret ?? "OCSFFT_OFFLINE_KEY");
            return "OCSLAB-V2\n"
                + "STUDENT=" + (studentId ?? "STU_ANON") + "\n"
                + "EXPERIMENT=" + (experimentId ?? "EXP-01") + "\n"
                + "STANDARD=" + (standardRef ?? "IEEE") + "\n"
                + "ABET=" + (abetOutcome ?? "SO-1") + "\n"
                + "SCORE=" + clamped.ToString("F2", CultureInfo.InvariantCulture) + "\n"
                + "TIMESTAMP=" + ts + "\n"
                + "HMAC=" + hmac + "\n";
        }

        public static OfflineBatchGradeReport GradeOcslabPayloads(string[] fileNames, string[] payloads, string hmacSecret)
        {
            var rep = new OfflineBatchGradeReport();
            if (payloads == null || payloads.Length == 0) return rep;
            var recs = new List<StudentSubmissionRecord>();
            var csv = new StringBuilder();
            csv.AppendLine("File,StudentId,ExperimentId,Standard,ABET,ScorePct,SignatureValid,Status");

            var abetMap = new Dictionary<string, List<double>>();
            double sum = 0.0;
            int valid = 0, passed = 0;
            string secret = hmacSecret ?? "OCSFFT_OFFLINE_KEY";

            for (int i = 0; i < payloads.Length; i++)
            {
                string fn = (fileNames != null && i < fileNames.Length) ? fileNames[i] : ("submission_" + (i + 1) + ".ocslab");
                string txt = payloads[i] ?? "";
                var r = new StudentSubmissionRecord { FileName = fn };
                string ts = "";
                string hmac = "";
                string[] lines = txt.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                for (int k = 0; k < lines.Length; k++)
                {
                    string ln = lines[k];
                    int eq = ln.IndexOf('=');
                    if (eq <= 0) continue;
                    string key = ln.Substring(0, eq).Trim().ToUpperInvariant();
                    string val = ln.Substring(eq + 1).Trim();
                    if (key == "STUDENT") r.StudentId = val;
                    else if (key == "EXPERIMENT") r.ExperimentId = val;
                    else if (key == "STANDARD") r.StandardRef = val;
                    else if (key == "ABET") r.AbetOutcome = val;
                    else if (key == "SCORE") double.TryParse(val, NumberStyles.Float, CultureInfo.InvariantCulture, out r.ScorePct);
                    else if (key == "TIMESTAMP") ts = val;
                    else if (key == "HMAC") hmac = val;
                }

                string verifyPayload = string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}|{3}|{4:F2}|{5}",
                    r.StudentId, r.ExperimentId, r.StandardRef, r.AbetOutcome, r.ScorePct, ts);
                string expected = ComputeHmacHex(verifyPayload, secret);
                r.SignatureValid = hmac.Length > 8 && string.Equals(hmac, expected, StringComparison.OrdinalIgnoreCase);
                r.Status = !r.SignatureValid ? "TAMPERED_OR_INVALID" : (r.ScorePct >= 60.0 ? "PASS" : "NEEDS_REVIEW");

                if (r.SignatureValid)
                {
                    valid++;
                    sum += r.ScorePct;
                    if (r.ScorePct >= 60.0) passed++;
                }
                List<double> abList;
                if (!abetMap.TryGetValue(r.AbetOutcome, out abList))
                {
                    abList = new List<double>();
                    abetMap[r.AbetOutcome] = abList;
                }
                abList.Add(r.SignatureValid ? r.ScorePct : 0.0);

                recs.Add(r);
                csv.AppendFormat(CultureInfo.InvariantCulture, "{0},{1},{2},{3},{4},{5:F2},{6},{7}\n",
                    r.FileName, r.StudentId, r.ExperimentId, r.StandardRef, r.AbetOutcome, r.ScorePct, r.SignatureValid, r.Status);
            }

            rep.Records = recs.ToArray();
            rep.TotalSubmissions = recs.Count;
            rep.ValidSignatures = valid;
            rep.MeanScorePct = valid > 0 ? sum / valid : 0.0;
            rep.PassRatePct = recs.Count > 0 ? 100.0 * passed / recs.Count : 0.0;

            var abSb = new StringBuilder();
            var idxX = new double[recs.Count];
            var scoreY = new double[recs.Count];
            for (int i = 0; i < recs.Count; i++) { idxX[i] = i + 1; scoreY[i] = recs[i].SignatureValid ? recs[i].ScorePct : 0.0; }
            foreach (KeyValuePair<string, List<double>> kv in abetMap)
            {
                double s = 0.0;
                for (int j = 0; j < kv.Value.Count; j++) s += kv.Value[j];
                double avg = kv.Value.Count > 0 ? s / kv.Value.Count : 0.0;
                abSb.AppendFormat(CultureInfo.InvariantCulture, "{0}={1:F1}% ({2} students) | ", kv.Key, avg, kv.Value.Count);
            }
            rep.AbetSummary = abSb.ToString().TrimEnd(' ', '|');
            rep.CsvExport = csv.ToString();
            rep.HtmlReport = PhaseV1OfflineAndSpiceEngine.BuildSelfContainedHtmlSvgReport(
                "ENF Instrument Studio Offline Instructor Batch Grade Report",
                "IEEE 1876 / ABET Outcome Attainment",
                string.Format(CultureInfo.InvariantCulture,
                    "Submissions: {0} | Valid HMAC: {1} | Mean: {2:F1}% | Pass Rate: {3:F1}% | {4}",
                    rep.TotalSubmissions, rep.ValidSignatures, rep.MeanScorePct, rep.PassRatePct, rep.AbetSummary),
                idxX, scoreY, "Submission #", "Verified Score (%)");
            return rep;
        }

        public static OfflineBatchGradeReport GradeOcslabFolderFromDisk(string folderPath, string hmacSecret)
        {
            if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
                return new OfflineBatchGradeReport();
            string[] files = Directory.GetFiles(folderPath, "*.ocslab", SearchOption.TopDirectoryOnly);
            if (files.Length == 0) return new OfflineBatchGradeReport();
            var names = new string[files.Length];
            var texts = new string[files.Length];
            for (int i = 0; i < files.Length; i++)
            {
                names[i] = Path.GetFileName(files[i]);
                texts[i] = File.ReadAllText(files[i], Encoding.UTF8);
            }
            return GradeOcslabPayloads(names, texts, hmacSecret);
        }

        // ==============================================================
        // 3. EXTENDED OFFLINE DATASET & COMPONENT VAULT
        // ==============================================================
        public static AnalogComponentSpec[] GetExtendedOfflineComponentVault()
        {
            var baseVault = PhaseV1OfflineAndSpiceEngine.GetAnalogComponentVault();
            var extra = new[]
            {
                new AnalogComponentSpec { PartNumber = "2N3904", Category = AnalogPartCategory.Bjt, StandardRef = "JEDEC TO-92", SaturationCurrentA = 6.73e-15, BetaOrKn = 210.0, VthOrVbeOn = 0.68, GbwpHz = 300e6, ThermalResistanceCPerW = 200.0, MaxTjC = 150.0, DatasheetNote = "Small-signal NPN general-purpose amplifier" },
                new AnalogComponentSpec { PartNumber = "IRF540N", Category = AnalogPartCategory.Mosfet, StandardRef = "JEDEC TO-220", BetaOrKn = 18.0, VthOrVbeOn = 3.2, ThermalResistanceCPerW = 62.0, MaxTjC = 175.0, DatasheetNote = "100V 33A N-Ch Power MOSFET (Rds_on=44 mΩ)" },
                new AnalogComponentSpec { PartNumber = "LM317", Category = AnalogPartCategory.Regulator, StandardRef = "IEEE Std 141", VthOrVbeOn = 1.25, ThermalResistanceCPerW = 23.0, MaxTjC = 125.0, DatasheetNote = "1.25V-37V Adjustable Linear Regulator, Vref=1.25V" },
                new AnalogComponentSpec { PartNumber = "INA240", Category = AnalogPartCategory.OpAmp, StandardRef = "IEC 61158", GbwpHz = 400e3, SlewRateVus = 2.0, InputNoiseNvRtHz = 35.0, ThermalResistanceCPerW = 140.0, DatasheetNote = "Enhanced PWM Rejection Current-Sense Amp (20 V/V)" },
                new AnalogComponentSpec { PartNumber = "TL431", Category = AnalogPartCategory.Regulator, StandardRef = "JEDEC", VthOrVbeOn = 2.495, ThermalResistanceCPerW = 180.0, MaxTjC = 150.0, DatasheetNote = "Programmable Shunt Voltage Reference 2.495V" },
                new AnalogComponentSpec { PartNumber = "BFR92A", Category = AnalogPartCategory.RfTransistor, StandardRef = "IEEE 287", SaturationCurrentA = 1.5e-15, BetaOrKn = 90.0, GbwpHz = 5.0e9, InputNoiseNvRtHz = 1.2, ThermalResistanceCPerW = 350.0, DatasheetNote = "5 GHz Wideband NPN RF Transistor" }
            };
            var merged = new AnalogComponentSpec[baseVault.Length + extra.Length];
            Array.Copy(baseVault, 0, merged, 0, baseVault.Length);
            Array.Copy(extra, 0, merged, baseVault.Length, extra.Length);
            return merged;
        }

        public static ExtendedOfflineAsset GetBundledAsset(string assetKey)
        {
            string key = (assetKey ?? "").Trim().ToUpperInvariant();
            if (key == "PQ3PHASE")
            {
                const int n = 256;
                var t = new double[n];
                var va = new double[n];
                var vb = new double[n];
                var vc = new double[n];
                for (int i = 0; i < n; i++)
                {
                    t[i] = i / 3200.0;
                    double w = 2.0 * Math.PI * 50.0 * t[i];
                    double sag = (i >= 80 && i <= 140) ? 0.72 : 1.0;
                    va[i] = 325.0 * sag * (Math.Sin(w) + 0.065 * Math.Sin(5.0 * w) + 0.038 * Math.Sin(7.0 * w));
                    vb[i] = 325.0 * 0.98 * Math.Sin(w - 2.0 * Math.PI / 3.0);
                    vc[i] = 325.0 * 1.02 * Math.Sin(w + 2.0 * Math.PI / 3.0);
                }
                return new ExtendedOfflineAsset
                {
                    AssetId = "PQ3PHASE",
                    Domain = "DSP",
                    Title = "3-Phase 50 Hz Industrial Power Quality Capture (Sag + 5th/7th Harmonics)",
                    StandardRef = "IEC 61000-4-30 Class A / IEEE 519",
                    AxisX = t,
                    SeriesA = va,
                    SeriesB = vb,
                    SeriesC = vc,
                    Summary = "Offline 3-Phase 3.2 kHz capture with 28% voltage sag + IEEE 519 5th/7th harmonics."
                };
            }
            if (key == "VNA_OSLT")
            {
                string s2pCal = "# GHZ S RI R 50\n"
                    + "! Bundled Offline VNA OSLT Calibration + Raw LNA DUT\n"
                    + "1.0  0.98 -0.05  0.002 0.001  0.002 0.001  0.97 -0.04\n"
                    + "2.0  0.96 -0.10  0.003 0.001  0.003 0.001  0.95 -0.09\n"
                    + "3.0  0.93 -0.15  0.004 0.002  0.004 0.002  0.92 -0.14\n"
                    + "4.0  0.90 -0.21  0.005 0.002  0.005 0.002  0.89 -0.20\n";
                return new ExtendedOfflineAsset
                {
                    AssetId = "VNA_OSLT",
                    Domain = "RF",
                    Title = "Offline 1..4 GHz VNA Touchstone Standard Reference",
                    StandardRef = "IEEE Std 287 / EURAMET VNA Guide",
                    TextPayload = s2pCal,
                    Summary = "Offline bundled Touchstone v1.1 calibration & reference dataset."
                };
            }
            return new ExtendedOfflineAsset
            {
                AssetId = "SCARA_URDF",
                Domain = "Robotics",
                Title = "Bundled 4-DOF SCARA RRPR & 6-DOF Workcell URDF",
                StandardRef = "ISO 9283 / ROS 2 URDF",
                TextPayload = "<robot name=\"ocsfft_scara_rrpr\">\n"
                    + "  <link name=\"base_link\"/><link name=\"link1\"/><link name=\"link2\"/><link name=\"quill\"/><link name=\"tool\"/>\n"
                    + "  <joint name=\"j1\" type=\"revolute\"><parent link=\"base_link\"/><child link=\"link1\"/><origin xyz=\"0 0 0.25\" rpy=\"0 0 0\"/><axis xyz=\"0 0 1\"/><limit lower=\"-2.4\" upper=\"2.4\" effort=\"45\" velocity=\"4.5\"/></joint>\n"
                    + "  <joint name=\"j2\" type=\"revolute\"><parent link=\"link1\"/><child link=\"link2\"/><origin xyz=\"0.35 0 0\" rpy=\"0 0 0\"/><axis xyz=\"0 0 1\"/><limit lower=\"-2.6\" upper=\"2.6\" effort=\"35\" velocity=\"5.0\"/></joint>\n"
                    + "  <joint name=\"j3\" type=\"prismatic\"><parent link=\"link2\"/><child link=\"quill\"/><origin xyz=\"0.30 0 0\" rpy=\"0 0 0\"/><axis xyz=\"0 0 -1\"/><limit lower=\"0\" upper=\"0.20\" effort=\"60\" velocity=\"1.2\"/></joint>\n"
                    + "  <joint name=\"j4\" type=\"revolute\"><parent link=\"quill\"/><child link=\"tool\"/><origin xyz=\"0 0 -0.05\" rpy=\"0 0 0\"/><axis xyz=\"0 0 1\"/><limit lower=\"-3.14\" upper=\"3.14\" effort=\"15\" velocity=\"8.0\"/></joint>\n"
                    + "</robot>",
                Summary = "Offline bundled 4-DOF SCARA RRPR URDF model with joint limits."
            };
        }

        // ==============================================================
        // 4. BILINGUAL GUIDE (FA/EN) & COMPLIANCE BADGE EVALUATOR
        // ==============================================================
        public static ComplianceBadgeResult EvaluateComplianceBadge(string standardCode, double value, double passLimit, double marginalLimit, bool higherIsBetter, string unit)
        {
            bool pass = higherIsBetter ? (value >= passLimit) : (value <= passLimit);
            bool marginal = !pass && (higherIsBetter ? (value >= marginalLimit) : (value <= marginalLimit));
            ComplianceLevel lvl = pass ? ComplianceLevel.Pass : (marginal ? ComplianceLevel.Marginal : ComplianceLevel.Fail);
            string tag = lvl == ComplianceLevel.Pass ? "PASS" : (lvl == ComplianceLevel.Marginal ? "MARGINAL" : "FAIL");
            return new ComplianceBadgeResult
            {
                Level = lvl,
                StandardCode = standardCode ?? "IEEE/ISO",
                MetricSummary = string.Format(CultureInfo.InvariantCulture, "{0:F2} {1}", value, unit ?? ""),
                BadgeText = string.Format(CultureInfo.InvariantCulture, "[{0}] {1}: {2:F2} {3}", tag, standardCode ?? "STD", value, unit ?? "")
            };
        }

        public static BilingualLabGuide GetBilingualGuide(string domain)
        {
            string d = (domain ?? "DSP").Trim().ToUpperInvariant();
            if (d == "RF")
            {
                return new BilingualLabGuide
                {
                    ModuleKey = "RF",
                    StandardRef = "IEEE Std 287 / 145 / 802.11 / 3GPP TS 38.101",
                    EnglishText = "RF & Communications Lab: Use Touchstone .s1p/.s2p OSL/SOLT calibration, bidirectional PCB Tx-line (W <-> Z0), AM/FM/GMSK/16-QAM transceiver with Gardner+Costas sync, cascade NF/IIP3/Spurs, and GMP DPD / SAR / .cf32 SDR demodulator — 100% offline.",
                    PersianText = "آزمایشگاه RF و مخابرات: کالیبراسیون واقعی VNA از فایل .s1p/.s2p، طراحی دوطرفه خطوط PCB، زنجیره کامل مخابرات ۱ و ۲ (AM/FM/GMSK/DSSS/QAM با همگام‌سازی Gardner/Costas و تساوی‌ساز ZF/MMSE/DFE)، بودجه چندطبقه با جدول Spur، رادار SAR/STAP و دمودولاسیون SDR (.cf32) به‌صورت کاملاً آفلاین."
                };
            }
            if (d == "ROBOTICS")
            {
                return new BilingualLabGuide
                {
                    ModuleKey = "Robotics",
                    StandardRef = "ISO 9283 / ISO/TS 15066 / ISO 13849-1 / IEEE RAS",
                    EnglishText = "Robotics & Autonomous Systems Lab: Simulate full 6-DOF 3D RNE dynamics & computed torque, classical 4-bar/SCARA mechanisms, Jerk-limited S-Curve/LSPB, dynamic D* Lite + multi-robot consensus, Zhang camera/stereo/PBVS vs IBVS vision, and 4-point TCP/ISO 15066 workcell audit.",
                    PersianText = "آزمایشگاه رباتیک و سیستم‌های خودمختار: دینامیک فضایی کامل ۶-DOF و کنترل گشتاور محاسبه‌شده، مکانیزم‌های ۴-میله و SCARA، پروفیل سرعت S-Curve، ناوبری پویا با D* Lite و ربات‌های همکار چندگانه، بینایی ماشین (Zhang/Stereo/PBVS-IBVS) و کالیبراسیون ۴-نقطه‌ای TCP و ایمنی ISO/TS 15066."
                };
            }
            return new BilingualLabGuide
            {
                ModuleKey = "DSP",
                StandardRef = "IEEE Std 1241 / 1364 / 519 / IEC 61000-4-30 / ISO 13373",
                EnglishText = "DSP & Analog Twin Lab: Wire free-form SPICE breadboard nodes with 10 MΩ DMM fault probes, minimize logic via K-Map/Quine-McCluskey & graphical FSM->Verilog, run DTFT + Sinc reconstruction, system block diagrams, JPEG 2D-DCT/MDCT, 2D GCC-PHAT acoustic localization, and IEC 61000-4-30 Class A PQ.",
                PersianText = "آزمایشگاه DSP و دوقلوی آنالوگ: سیم‌کشی آزاد مدار روی بردبورد متصل به حلگر SPICE MNA و پراپ 10MΩ، جدول کارنو و کامپایلر FSM به Verilog/VCD، تبدیل DTFT و بازسازی Sinc، بلوک‌دیاگرام سیستم‌محور، فشرده‌سازی JPEG/MDCT، مکان‌یابی صوتی ۲بعدی GCC-PHAT و کیفیت توان IEC 61000-4-30."
            };
        }

        // ==============================================================
        // HELPERS (C# 7.3)
        // ==============================================================
        private static void AppendJsonStr(StringBuilder sb, string k, string v, bool first)
        {
            if (!first) sb.Append(',');
            sb.Append('"').Append(k).Append("\":\"").Append(Escape(v)).Append('"');
        }
        private static void AppendJsonInt(StringBuilder sb, string k, int v)
        {
            sb.Append(",\"").Append(k).Append("\":").Append(v.ToString(CultureInfo.InvariantCulture));
        }
        private static void AppendJsonDbl(StringBuilder sb, string k, double v)
        {
            sb.Append(",\"").Append(k).Append("\":").Append(v.ToString("G9", CultureInfo.InvariantCulture));
        }
        private static string Escape(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
        }
        private static string ReadStr(string json, string key, string defVal)
        {
            string pat = "\"" + key + "\":\"";
            int i = json.IndexOf(pat, StringComparison.Ordinal);
            if (i < 0) return defVal;
            int s = i + pat.Length;
            int e = json.IndexOf('"', s);
            return e > s ? json.Substring(s, e - s) : defVal;
        }
        private static int ReadInt(string json, string key, int defVal)
        {
            double d = ReadDbl(json, key, defVal);
            return (int)Math.Round(d);
        }
        private static double ReadDbl(string json, string key, double defVal)
        {
            string pat = "\"" + key + "\":";
            int i = json.IndexOf(pat, StringComparison.Ordinal);
            if (i < 0) return defVal;
            int s = i + pat.Length;
            int e = s;
            while (e < json.Length && json[e] != ',' && json[e] != '}') e++;
            double v;
            return double.TryParse(json.Substring(s, e - s).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : defVal;
        }
        private static string ComputeSha256(string s)
        {
            using (SHA256 sha = SHA256.Create())
            {
                byte[] h = sha.ComputeHash(Encoding.UTF8.GetBytes(s ?? ""));
                var sb = new StringBuilder(h.Length * 2);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
        private static string ComputeHmacHex(string msg, string secret)
        {
            using (var hm = new HMACSHA256(Encoding.UTF8.GetBytes(secret ?? "key")))
            {
                byte[] h = hm.ComputeHash(Encoding.UTF8.GetBytes(msg ?? ""));
                var sb = new StringBuilder(h.Length * 2);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
    }
}
