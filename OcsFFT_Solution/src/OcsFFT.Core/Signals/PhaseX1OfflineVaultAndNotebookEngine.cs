// =====================================================================
// ENF OcsFFT — Core / Signals / PhaseX1OfflineVaultAndNotebookEngine.cs
// ---------------------------------------------------------------------
// Phase X1 — Offline-First Vault, Local Lab Run Notebook, Academic Course
// Tree (Diploma/TVET -> PhD/Industry), Global EN/FA Localization, and
// International Standards Reference Engine (IEEE / IEC / ISO / ITU / CISPR).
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
    public sealed class SpiceComponentModel
    {
        public string PartNumber = "";
        public string Category = "";
        public string StandardRef = "";
        public string SpiceNetlistCard = "";
        public double NominalParamA;
        public double NominalParamB;
        public string ParamLabel = "";
    }

    public sealed class OfflineExamPackage
    {
        public string ExamId = "";
        public string Domain = "";
        public string StandardRef = "";
        public string PromptEn = "";
        public string PromptFa = "";
        public int HiddenFaultCode;
        public double TargetMetric;
        public string HmacSha256 = "";
    }

    public sealed class LabRunRecord
    {
        public string RunId = "";
        public string Domain = "";
        public string ModuleName = "";
        public string StandardRef = "";
        public double PrimaryMetric;
        public double SecondaryMetric;
        public string Summary = "";
        public string TimestampUtc = "";
    }

    public sealed class LabRunComparisonResult
    {
        public string RunAId = "";
        public string RunBId = "";
        public double DeltaPrimary;
        public double DeltaSecondary;
        public string Report = "";
    }

    public sealed class CourseCurriculumNode
    {
        public string CourseId = "";
        public string Domain = "";
        public string Tier = "";
        public string TitleEn = "";
        public string TitleFa = "";
        public string StandardRef = "";
        public int TargetModeIndex;
        public string QuizQuestionEn = "";
        public string[] QuizOptions = new string[0];
        public int CorrectOptionIndex;
    }

    public static class PhaseX1OfflineVaultAndNotebookEngine
    {
        private static readonly List<LabRunRecord> _localRuns = new List<LabRunRecord>();

        public static SpiceComponentModel[] GetStandardSpiceLibrary()
        {
            return new[]
            {
                new SpiceComponentModel { PartNumber = "1N4148", Category = "Fast Switching Diode", StandardRef = "JEDEC / IEEE Std 315", SpiceNetlistCard = ".model D1N4148 D(Is=2.52n Rs=0.568 N=1.752 Bv=100 Ibv=100u)", NominalParamA = 0.70, NominalParamB = 4e-9, ParamLabel = "Vf=0.70V, trr=4ns" },
                new SpiceComponentModel { PartNumber = "1N4007", Category = "Power Rectifier Diode", StandardRef = "JEDEC / IEEE 519", SpiceNetlistCard = ".model D1N4007 D(Is=14.11n N=1.984 Rs=0.033 Bv=1000)", NominalParamA = 0.72, NominalParamB = 1000.0, ParamLabel = "Vf=0.72V, PIV=1000V" },
                new SpiceComponentModel { PartNumber = "2N2222A", Category = "NPN General BJT", StandardRef = "JEDEC / IEEE Std 315", SpiceNetlistCard = ".model Q2N2222A NPN(Is=14.34f Bf=255.9 Vaf=74.03 Ikf=0.284)", NominalParamA = 255.9, NominalParamB = 74.0, ParamLabel = "Beta=256, Vaf=74V" },
                new SpiceComponentModel { PartNumber = "IRF540N", Category = "Power N-MOSFET", StandardRef = "JEDEC / IEC 60747-8", SpiceNetlistCard = ".model MIRF540N NMOS(Vto=3.6 Kp=22.5 Rd=0.044)", NominalParamA = 3.6, NominalParamB = 0.044, ParamLabel = "Vth=3.6V, Rds(on)=44mOhm" },
                new SpiceComponentModel { PartNumber = "LM741", Category = "General Op-Amp (DIP-8)", StandardRef = "IEEE Std 181 / Sedra", SpiceNetlistCard = "* LM741 Macromodel: GBP=1MHz, SR=0.5V/us, AOL=200k", NominalParamA = 1.0e6, NominalParamB = 0.5, ParamLabel = "GBP=1MHz, SR=0.5V/us" },
                new SpiceComponentModel { PartNumber = "TL072", Category = "Low-Noise JFET Op-Amp (DIP-8)", StandardRef = "IEEE Std 1241 AFE", SpiceNetlistCard = "* TL072 Macromodel: GBP=3MHz, SR=13V/us, en=18nV/rtHz", NominalParamA = 3.0e6, NominalParamB = 13.0, ParamLabel = "GBP=3MHz, SR=13V/us" },
                new SpiceComponentModel { PartNumber = "LM7805", Category = "+5V Linear Regulator", StandardRef = "IEC 61010 / Thermal", SpiceNetlistCard = "* LM7805: Vout=5.00V, Vdrop=2.0V, RthJA=65C/W", NominalParamA = 5.0, NominalParamB = 2.0, ParamLabel = "Vout=5.0V, Vdrop=2.0V" },
                new SpiceComponentModel { PartNumber = "NE555", Category = "Precision Timer (DIP-8)", StandardRef = "IEC 61000 / Timing", SpiceNetlistCard = "* NE555: f=1.44/((Ra+2Rb)*C), Duty=(Ra+Rb)/(Ra+2Rb)", NominalParamA = 1.44, NominalParamB = 0.667, ParamLabel = "f=1.44/((Ra+2Rb)C)" },
                new SpiceComponentModel { PartNumber = "74HC00", Category = "Quad 2-In NAND (DIP-14)", StandardRef = "IEEE Std 1164", SpiceNetlistCard = "* 74HC00: Vcc=2..6V, tpd=8ns, Vih=3.15V, Vil=1.35V", NominalParamA = 8e-9, NominalParamB = 5.0, ParamLabel = "tpd=8ns, CMOS 5V" }
            };
        }

        public static string BuildSyntheticEdfPlusHeader(string patientId, string recordingDesc, double sampleRateHz, int numChannels, int durationSec)
        {
            int sr = Math.Max(10, (int)Math.Round(sampleRateHz));
            int ch = Math.Max(1, Math.Min(8, numChannels));
            int recs = Math.Max(1, durationSec);
            var sb = new StringBuilder();
            sb.Append("0       "); // EDF version (8)
            sb.Append((patientId + "                                                                                ").Substring(0, 80));
            sb.Append((recordingDesc + "                                                                                ").Substring(0, 80));
            sb.Append("16.11.2612.00.00"); // startdate + starttime
            sb.Append(string.Format(CultureInfo.InvariantCulture, "{0,-8}", 256 * (ch + 1)));
            sb.Append("EDF+C                                       ");
            sb.Append(string.Format(CultureInfo.InvariantCulture, "{0,-8}", recs));
            sb.Append("1       ");
            sb.Append(string.Format(CultureInfo.InvariantCulture, "{0,-4}", ch));
            sb.Append(" | fs=" + sr + "Hz, Standard=IEC 60601-2-25/26");
            return sb.ToString();
        }

        public static string BuildOfflineDifferentialS4pSample()
        {
            return "! Touchstone v1.0 4-Port Differential PCB Trace (IEEE Std 287 / IEEE 802.3ck)\n"
                 + "# GHz S MA R 50\n"
                 + "1.0  0.04 165  0.89 -42  0.018 -75  0.011 110  0.89 -42  0.04 165  0.011 110  0.018 -75\n"
                 + "5.0  0.09 135  0.76 -140 0.042 -50  0.025  85  0.76 -140 0.09 135  0.025  85  0.042 -50\n"
                 + "10.0 0.16  98  0.61 -225 0.075 -20  0.048  40  0.61 -225 0.16  98  0.048  40  0.075 -20\n"
                 + "15.0 0.24  55  0.46 -310 0.112  10  0.072  -5  0.46 -310 0.24  55  0.072  -5  0.112  10\n";
        }

        public static OfflineExamPackage CreateSignedExamPackage(string examId, string domain, string stdRef, int faultCode, double targetMetric, string secret)
        {
            var pkg = new OfflineExamPackage
            {
                ExamId = string.IsNullOrWhiteSpace(examId) ? "EXAM-01" : examId.Trim(),
                Domain = string.IsNullOrWhiteSpace(domain) ? "DSP" : domain.Trim(),
                StandardRef = string.IsNullOrWhiteSpace(stdRef) ? "IEEE Std 1241 / ABET SO-6" : stdRef.Trim(),
                PromptEn = "Diagnose the hidden hardware/system fault offline and restore compliance within standard tolerance.",
                PromptFa = "خطای پنهان مدار یا سیستم را به‌صورت آفلاین عیب‌یابی کرده و پاسخ را به محدوده استاندارد برگردانید.",
                HiddenFaultCode = faultCode,
                TargetMetric = targetMetric
            };
            pkg.HmacSha256 = ComputeHmac(string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}|{3}|{4:G8}",
                pkg.ExamId, pkg.Domain, pkg.StandardRef, pkg.HiddenFaultCode, pkg.TargetMetric), secret ?? "ocsfft-offline");
            return pkg;
        }

        public static bool VerifyExamPackage(OfflineExamPackage pkg, string secret)
        {
            if (pkg == null) return false;
            string expected = ComputeHmac(string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}|{3}|{4:G8}",
                pkg.ExamId, pkg.Domain, pkg.StandardRef, pkg.HiddenFaultCode, pkg.TargetMetric), secret ?? "ocsfft-offline");
            return string.Equals(expected, pkg.HmacSha256, StringComparison.OrdinalIgnoreCase);
        }

        public static LabRunRecord RecordRun(string domain, string moduleName, string standardRef, double m1, double m2, string summary)
        {
            var rec = new LabRunRecord
            {
                RunId = "RUN-" + (_localRuns.Count + 1).ToString("D4", CultureInfo.InvariantCulture),
                Domain = domain ?? "DSP",
                ModuleName = moduleName ?? "Experiment",
                StandardRef = standardRef ?? "IEEE",
                PrimaryMetric = m1,
                SecondaryMetric = m2,
                Summary = summary ?? "",
                TimestampUtc = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)
            };
            _localRuns.Add(rec);
            return rec;
        }

        public static LabRunRecord[] GetRecordedRuns()
        {
            return _localRuns.ToArray();
        }

        public static LabRunComparisonResult CompareRuns(LabRunRecord a, LabRunRecord b)
        {
            if (a == null || b == null) return new LabRunComparisonResult { Report = "Need two runs to compare." };
            double d1 = b.PrimaryMetric - a.PrimaryMetric;
            double d2 = b.SecondaryMetric - a.SecondaryMetric;
            return new LabRunComparisonResult
            {
                RunAId = a.RunId,
                RunBId = b.RunId,
                DeltaPrimary = d1,
                DeltaSecondary = d2,
                Report = string.Format(CultureInfo.InvariantCulture,
                    "Offline Notebook Diff [{0} -> {1}] ({2}): ΔM1={3:+0.###;-0.###;0} | ΔM2={4:+0.###;-0.###;0}",
                    a.RunId, b.RunId, b.StandardRef, d1, d2)
            };
        }

        public static bool SaveRunHistoryToDisk(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            try
            {
                var sb = new StringBuilder();
                foreach (var r in _localRuns)
                {
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "{0}\t{1}\t{2}\t{3}\t{4:G8}\t{5:G8}\t{6}\t{7}",
                        r.RunId, r.Domain, r.ModuleName, r.StandardRef, r.PrimaryMetric, r.SecondaryMetric, r.TimestampUtc,
                        (r.Summary ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ')));
                }
                string dir = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
                return true;
            }
            catch { return false; }
        }

        public static CourseCurriculumNode[] GetAcademicCourseTree()
        {
            return new[]
            {
                new CourseCurriculumNode
                {
                    CourseId = "TVET-EL-01", Domain = "DSP", Tier = "TVET / Associate",
                    TitleEn = "Circuits & Breadboard Safety (Wire/DIP/Probes)",
                    TitleFa = "آزمایشگاه مبانی برق و بردبورد ایمن (سیم آزاد و آی‌سی DIP)",
                    StandardRef = "IEC 61010-1 / IEEE Std 315", TargetModeIndex = 34,
                    QuizQuestionEn = "Per IEC 61010 & KVL, what limits LED current on a 5V breadboard rail?",
                    QuizOptions = new[] { "Series current-limiting resistor R", "Shunt open wire", "Floating ground" },
                    CorrectOptionIndex = 0
                },
                new CourseCurriculumNode
                {
                    CourseId = "BSC-CIR-02", Domain = "DSP", Tier = "B.Sc.",
                    TitleEn = "Circuit Analysis II: Step-by-Step MNA, Thevenin & Phasors",
                    TitleFa = "مدار الکتریکی ۱ و ۲: تحلیل گره/مش گام‌به‌گام، تونن و فازور چرخان",
                    StandardRef = "IEEE Std 141 / IEEE Std 315", TargetModeIndex = 41,
                    QuizQuestionEn = "In AC steady-state, maximum power transfer occurs when Z_L equals:",
                    QuizOptions = new[] { "Z_th", "Z_th* (Complex Conjugate)", "0 Ohm" },
                    CorrectOptionIndex = 1
                },
                new CourseCurriculumNode
                {
                    CourseId = "BSC-LOG-03", Domain = "DSP", Tier = "B.Sc.",
                    TitleEn = "Digital Logic Lab: 4-Bit ALU, 7-Segment & Verilog FSM",
                    TitleFa = "آزمایشگاه مدار منطقی: ALU چهاربیتی، سگمنت ۷تایی و ماشین حالت Verilog",
                    StandardRef = "IEEE Std 1164 / IEEE Std 1364", TargetModeIndex = 42,
                    QuizQuestionEn = "Which IEEE standard defines STD_LOGIC multi-valued logic states?",
                    QuizOptions = new[] { "IEEE 754", "IEEE 1164", "IEEE 519" },
                    CorrectOptionIndex = 1
                },
                new CourseCurriculumNode
                {
                    CourseId = "MSC-DSP-04", Domain = "DSP", Tier = "M.Sc.",
                    TitleEn = "Multirate Polyphase QMF & Synchrosqueezing (SST)",
                    TitleFa = "پردازش چندنرخی پلی‌فیز (QMF) و تبدیل زمان-فرکانس SST",
                    StandardRef = "IEEE TSP / IEEE Std 1241", TargetModeIndex = 44,
                    QuizQuestionEn = "In a 2-channel PR-QMF bank, alias cancellation relies on:",
                    QuizOptions = new[] { "H1(z) = H0(-z) quadrature mirror symmetry", "Zero padding only", "Rectangular window" },
                    CorrectOptionIndex = 0
                },
                new CourseCurriculumNode
                {
                    CourseId = "IND-PQ-05", Domain = "DSP", Tier = "Industry / Ph.D.",
                    TitleEn = "3-Phase IEC 61000 PQ, EDF+ EEG/ECG & Switched-Cap Twin",
                    TitleFa = "کیفیت توان سه‌فاز، فایل‌های EDF+ پزشکی و معادل آنالوگ خازن-سوئیچی",
                    StandardRef = "IEC 61000-4-30 Class A / IEC 60601 / IEEE 519", TargetModeIndex = 47,
                    QuizQuestionEn = "IEC 61000-4-30 Class A voltage dip measurement uses:",
                    QuizOptions = new[] { "Half-cycle RMS (Urms(1/2)) refreshed every half-cycle", "10-second average", "Peak-to-peak only" },
                    CorrectOptionIndex = 0
                },
                new CourseCurriculumNode
                {
                    CourseId = "BSC-RF-01", Domain = "RF", Tier = "TVET / B.Sc.",
                    TitleEn = "Slotted Line SWR & TIMS 8-Test-Point Telecom I/II",
                    TitleFa = "آزمایشگاه خط شکاف‌دار SWR و میز مخابرات ۱ و ۲ با ۸ نقطه تست",
                    StandardRef = "IEEE Std 287 / IEEE 802.11", TargetModeIndex = 65,
                    QuizQuestionEn = "On a lossless slotted line, adjacent voltage minima are separated by:",
                    QuizOptions = new[] { "λ / 4", "λ / 2", "λ" },
                    CorrectOptionIndex = 1
                },
                new CourseCurriculumNode
                {
                    CourseId = "MSC-RF-02", Domain = "RF", Tier = "M.Sc. / Ph.D.",
                    TitleEn = "Coupler/Filter DXF, NLSE Fiber, ITU-R P.530 & Micro-Doppler",
                    TitleFa = "کوپلر و فیلتر مایکروویو + DXF، فیبر NLSE، لینک ITU-R و میکرو-داپلر",
                    StandardRef = "IEEE Std 145 / 686 / ITU-T G.652 / ITU-R P.530", TargetModeIndex = 67,
                    QuizQuestionEn = "First Fresnel zone clearance avoids diffraction loss when unobstructed ≥:",
                    QuizOptions = new[] { "10% of F1", "60% of F1", "5% of F1" },
                    CorrectOptionIndex = 1
                },
                new CourseCurriculumNode
                {
                    CourseId = "IND-RF-03", Domain = "RF", Tier = "Industry",
                    TitleEn = "CISPR 32 LISN EMC, .s4p Diff Crosstalk & RF Analog Twin",
                    TitleFa = "پیش‌انطباق CISPR 32 با LISN، کراس‌تاک .s4p و معادل آنالوگ RF",
                    StandardRef = "CISPR 32 / FCC Part 15 / IEEE Std 287", TargetModeIndex = 69,
                    QuizQuestionEn = "In CISPR 32 conducted emissions, the standard LISN impedance is:",
                    QuizOptions = new[] { "50 µH // 50 Ω", "1 mH // 600 Ω", "5 µH // 75 Ω" },
                    CorrectOptionIndex = 0
                },
                new CourseCurriculumNode
                {
                    CourseId = "BSC-ROB-01", Domain = "ROBOTICS", Tier = "TVET / B.Sc.",
                    TitleEn = "8-Branch 6-DOF IK, Singularity & HC-SR04 / Stepper / Servo",
                    TitleFa = "۸ جواب IK ربات ۶-درجه، تکینگی و سنسورهای HC-SR04/Stepper",
                    StandardRef = "IEEE RAS / ISO 9787", TargetModeIndex = 54,
                    QuizQuestionEn = "A standard 6R spherical-wrist manipulator reaches wrist singularity when:",
                    QuizOptions = new[] { "θ5 = 0° (axes 4 and 6 align)", "θ1 = 90°", "θ2 = 45°" },
                    CorrectOptionIndex = 0
                },
                new CourseCurriculumNode
                {
                    CourseId = "IND-ROB-02", Domain = "ROBOTICS", Tier = "M.Sc. / Industry",
                    TitleEn = "3D Workcell Pick&Place, ISO 9283 Repeatability & Analog Servo",
                    TitleFa = "سلول کاری سه‌بعدی، تکرارپذیری ISO 9283 و مقایسه سروو آنالوگ/دیجیتال",
                    StandardRef = "ISO 9283 / ISO 10218 / ISO/TS 15066 / ISO 13849-1", TargetModeIndex = 58,
                    QuizQuestionEn = "Under ISO 9283, pose repeatability RP_l is computed from:",
                    QuizOptions = new[] { "Mean distance l̄ + 3·S_l over 30 cycles", "Single-shot peak error", "Motor shaft RPM" },
                    CorrectOptionIndex = 0
                }
            };
        }

        public static Dictionary<string, string> GetGlobalUiTranslations(bool farsi)
        {
            var d = new Dictionary<string, string>(StringComparer.Ordinal);
            if (farsi)
            {
                d["DSP_TITLE"] = "آزمایشگاه جامع دیجیتال و آنالوگ DSP · مدار · کنترل · FPGA";
                d["RF_TITLE"] = "آزمایشگاه جامع RF، مخابرات، مایکروویو و استانداردهای مخابراتی";
                d["ROB_TITLE"] = "آزمایشگاه رباتیک سه‌بعدی، مکاترونیک، SLAM و ایمنی صنعتی ISO";
                d["QUICK_STUDIO"] = "راه‌انداز سریع:";
                d["BREADBOARD"] = "🔌 بردبورد و شبیه‌ساز SPICE";
                d["ALL_MODULES"] = "📋 همه ماژول‌ها";
                d["OFFLINE_READY"] = "آماده (آفلاین کامل · منطبق با IEEE/IEC/ISO)";
            }
            else
            {
                d["DSP_TITLE"] = "ENF DSP, Circuits, Control, FPGA & Analog Twin Workbench";
                d["RF_TITLE"] = "RF & MICROWAVE ENGINEERING LAB";
                d["ROB_TITLE"] = "ROBOTICS 2D / 3D / VR-AR DIGITAL TWIN LAB";
                d["QUICK_STUDIO"] = "Quick Studio:";
                d["BREADBOARD"] = "🔌 Breadboard & SPICE";
                d["ALL_MODULES"] = "📋 All Modules";
                d["OFFLINE_READY"] = "Ready (100% Offline · IEEE/IEC/ISO Verified)";
            }
            return d;
        }

        public static string CompareLastTwoRuns(string domain)
        {
            LabRunRecord[] all = GetRecordedRuns();
            var filtered = new List<LabRunRecord>();
            for (int i = 0; i < all.Length; i++)
            {
                if (string.IsNullOrEmpty(domain) || string.Equals(all[i].Domain, domain, StringComparison.OrdinalIgnoreCase))
                    filtered.Add(all[i]);
            }
            if (filtered.Count < 2)
                return "Need at least 2 recorded runs in [" + domain + "] to compute Diff (currently " + filtered.Count + ").";
            LabRunComparisonResult cmp = CompareRuns(filtered[filtered.Count - 2], filtered[filtered.Count - 1]);
            return cmp.Report;
        }

        private static string ComputeHmac(string payload, string secret)
        {
            using (var h = new HMACSHA256(Encoding.UTF8.GetBytes(secret)))
            {
                byte[] hash = h.ComputeHash(Encoding.UTF8.GetBytes(payload));
                var sb = new StringBuilder(hash.Length * 2);
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
    }
}
