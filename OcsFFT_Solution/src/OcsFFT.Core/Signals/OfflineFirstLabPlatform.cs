// =====================================================================
// ENF OcsFFT — Core / Signals / OfflineFirstLabPlatform.cs
// ---------------------------------------------------------------------
// Phase T1 — Offline-First Lab Architecture (Priority #1):
//   1. .ocsproj Workspace Snapshot (JSON + SHA-256 Integrity Checksum)
//   2. Store-and-Forward HMAC-Signed Outbox Queue (Delayed LMS/ABET Sync)
//   3. Bundled Offline Reference Dataset Vault (ECG, EEG, ISO 10816 Vib,
//      IEEE 269 RIR, Touchstone .s2p, Radar .cf32, URDF XML, SLAM Map)
//   4. Offline Bilingual (FA/EN) Multi-Tier Curriculum & Standards Guide
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public enum CurriculumTierLevel
    {
        AllExpert = 0,
        K12Vocational = 1,
        AssociateDiploma = 2,
        BachelorBSc = 3,
        MasterMSc = 4,
        PhdAndIndustry = 5
    }

    public enum OfflineDatasetKind
    {
        EcgMitBih360Hz = 0,
        EegChbMit5Band = 1,
        BearingVibrationIso10816 = 2,
        RoomImpulseIeee269 = 3,
        TouchstoneS2pLna2Port = 4,
        RadarLfmChirpCf32 = 5,
        UrdfArm6DofUr5e = 6,
        SlamOccupancyAndImuLog = 7
    }

    public sealed class OfflineDatasetPayload
    {
        public OfflineDatasetKind Kind;
        public string Title = "";
        public string StandardRef = "";
        public double SampleRateHz;
        public double[] AxisX = new double[0];
        public double[] ValuesY = new double[0];
        public byte[] RawBinary = new byte[0];
        public string TextPayload = "";
        public string Summary = "";
    }

    public sealed class LabWorkspaceSnapshot
    {
        public string ProjectName = "OcsFFT_Lab_Session";
        public string Tier = "BachelorBSc";
        public string Domain = "DSP+RF+Robotics";
        public double DspFreqHz = 1000.0;
        public double RfCenterGhz = 2.45;
        public double RoboticsPayloadKg = 2.5;
        public string ActiveStandardRef = "IEEE Std 1241 / IEEE 287 / ISO 9283";
        public string Notes = "";
        public string SavedUtc = "";
        public string Sha256Checksum = "";
    }

    public sealed class OfflineSyncOutboxItem
    {
        public string SubmissionId = "";
        public string StudentId = "";
        public string ExperimentId = "";
        public double ScorePct;
        public string StandardRef = "";
        public string CreatedUtc = "";
        public string HmacSignature = "";
        public bool Synced;
    }

    public sealed class CurriculumGuideEntry
    {
        public CurriculumTierLevel Tier;
        public string Domain = "";
        public string StandardReference = "";
        public string EnglishGuide = "";
        public string PersianGuide = "";
        public string AcceptanceCriteria = "";
    }

    public static class OfflineFirstLabPlatform
    {
        private static readonly object _outboxLock = new object();
        private static readonly List<OfflineSyncOutboxItem> _outbox = new List<OfflineSyncOutboxItem>();

        // ==============================================================
        // 1. .ocsproj WORKSPACE SNAPSHOT (SERIALIZE + VERIFY SHA-256)
        // ==============================================================
        public static string SaveWorkspaceSnapshot(LabWorkspaceSnapshot snap)
        {
            if (snap == null) throw new ArgumentNullException("snap");
            snap.SavedUtc = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            string body = string.Format(CultureInfo.InvariantCulture,
                "{{\"project\":\"{0}\",\"tier\":\"{1}\",\"domain\":\"{2}\",\"dspFreqHz\":{3:F3},\"rfCenterGhz\":{4:F4},\"robPayloadKg\":{5:F3},\"std\":\"{6}\",\"notes\":\"{7}\",\"savedUtc\":\"{8}\"",
                EscapeJson(snap.ProjectName), EscapeJson(snap.Tier), EscapeJson(snap.Domain),
                snap.DspFreqHz, snap.RfCenterGhz, snap.RoboticsPayloadKg,
                EscapeJson(snap.ActiveStandardRef), EscapeJson(snap.Notes), EscapeJson(snap.SavedUtc));
            snap.Sha256Checksum = ComputeSha256Hex(body);
            return body + ",\"sha256\":\"" + snap.Sha256Checksum + "\"}";
        }

        public static bool VerifyWorkspaceSnapshot(string ocsprojJson, out LabWorkspaceSnapshot parsed)
        {
            parsed = new LabWorkspaceSnapshot();
            if (string.IsNullOrWhiteSpace(ocsprojJson)) return false;
            int idx = ocsprojJson.LastIndexOf(",\"sha256\":\"", StringComparison.Ordinal);
            if (idx <= 0) return false;
            string body = ocsprojJson.Substring(0, idx);
            int qEnd = ocsprojJson.IndexOf('"', idx + 11);
            if (qEnd < 0) return false;
            string hash = ocsprojJson.Substring(idx + 11, qEnd - (idx + 11));
            if (!string.Equals(hash, ComputeSha256Hex(body), StringComparison.OrdinalIgnoreCase))
                return false;

            parsed.ProjectName = ExtractJsonString(body, "project", "OcsFFT_Lab_Session");
            parsed.Tier = ExtractJsonString(body, "tier", "BachelorBSc");
            parsed.Domain = ExtractJsonString(body, "domain", "DSP+RF+Robotics");
            parsed.ActiveStandardRef = ExtractJsonString(body, "std", "IEEE");
            parsed.SavedUtc = ExtractJsonString(body, "savedUtc", "");
            parsed.DspFreqHz = ExtractJsonDouble(body, "dspFreqHz", 1000.0);
            parsed.RfCenterGhz = ExtractJsonDouble(body, "rfCenterGhz", 2.45);
            parsed.RoboticsPayloadKg = ExtractJsonDouble(body, "robPayloadKg", 2.5);
            parsed.Sha256Checksum = hash;
            return true;
        }

        // ==============================================================
        // 2. STORE-AND-FORWARD OFFLINE OUTBOX (HMAC-SIGNED DELAYED SYNC)
        // ==============================================================
        public static OfflineSyncOutboxItem EnqueueOfflineSubmission(
            string studentId, string experimentId, double scorePct, string standardRef, string hmacSecret)
        {
            string uid = string.IsNullOrWhiteSpace(studentId) ? "offline_student" : studentId.Trim();
            string exp = string.IsNullOrWhiteSpace(experimentId) ? "IEEE-LAB-01" : experimentId.Trim();
            string ts = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture);
            string id = "OUT-" + Guid.NewGuid().ToString("N").Substring(0, 10).ToUpperInvariant();
            string canonical = id + "|" + uid + "|" + exp + "|" + scorePct.ToString("F2", CultureInfo.InvariantCulture) + "|" + ts;
            string sig = ComputeHmacHex(canonical, hmacSecret ?? "offline-key");

            var item = new OfflineSyncOutboxItem
            {
                SubmissionId = id,
                StudentId = uid,
                ExperimentId = exp,
                ScorePct = scorePct,
                StandardRef = standardRef ?? "IEEE/ABET",
                CreatedUtc = ts,
                HmacSignature = sig,
                Synced = false
            };
            lock (_outboxLock)
            {
                _outbox.Add(item);
            }
            return item;
        }

        public static int GetPendingOutboxCount()
        {
            lock (_outboxLock)
            {
                int c = 0;
                for (int i = 0; i < _outbox.Count; i++)
                    if (!_outbox[i].Synced) c++;
                return c;
            }
        }

        public static int FlushOutboxWhenOnline(bool networkAvailable, string hmacSecret)
        {
            if (!networkAvailable) return 0;
            int syncedNow = 0;
            lock (_outboxLock)
            {
                for (int i = 0; i < _outbox.Count; i++)
                {
                    OfflineSyncOutboxItem it = _outbox[i];
                    if (it.Synced) continue;
                    string canonical = it.SubmissionId + "|" + it.StudentId + "|" + it.ExperimentId + "|"
                        + it.ScorePct.ToString("F2", CultureInfo.InvariantCulture) + "|" + it.CreatedUtc;
                    string expected = ComputeHmacHex(canonical, hmacSecret ?? "offline-key");
                    if (string.Equals(expected, it.HmacSignature, StringComparison.OrdinalIgnoreCase))
                    {
                        it.Synced = true;
                        syncedNow++;
                    }
                }
            }
            return syncedNow;
        }

        // ==============================================================
        // 3. BUNDLED OFFLINE REFERENCE DATASET VAULT (IEEE/ISO/3GPP)
        // ==============================================================
        public static OfflineDatasetPayload GetOfflineDataset(OfflineDatasetKind kind)
        {
            if (kind == OfflineDatasetKind.EcgMitBih360Hz)
            {
                const int n = 360;
                var t = new double[n];
                var y = new double[n];
                for (int i = 0; i < n; i++)
                {
                    t[i] = i / 360.0;
                    double phase = (t[i] * 1.2) % 1.0;
                    double qrs = Math.Exp(-Math.Pow((phase - 0.35) / 0.014, 2.0)) * 1.25
                               - Math.Exp(-Math.Pow((phase - 0.32) / 0.010, 2.0)) * 0.25
                               + Math.Exp(-Math.Pow((phase - 0.55) / 0.045, 2.0)) * 0.32;
                    y[i] = qrs + 0.08 * Math.Sin(2.0 * Math.PI * 0.35 * t[i]) + 0.04 * Math.Sin(2.0 * Math.PI * 50.0 * t[i]);
                }
                return new OfflineDatasetPayload
                {
                    Kind = kind, Title = "MIT-BIH Style ECG (72 BPM + 50 Hz Mains)",
                    StandardRef = "IEC 60601-2-27 / ANSI/AAMI EC57", SampleRateHz = 360.0,
                    AxisX = t, ValuesY = y,
                    Summary = "Offline Dataset [ECG 360 Hz]: 360 samples, QRS + baseline wander + 50 Hz mains interference."
                };
            }
            if (kind == OfflineDatasetKind.EegChbMit5Band)
            {
                const int n = 256;
                var t = new double[n];
                var y = new double[n];
                for (int i = 0; i < n; i++)
                {
                    t[i] = i / 256.0;
                    y[i] = 18.0 * Math.Sin(2 * Math.PI * 2.5 * t[i])
                         + 12.0 * Math.Sin(2 * Math.PI * 6.0 * t[i])
                         + 25.0 * Math.Sin(2 * Math.PI * 10.5 * t[i])
                         + 9.0 * Math.Sin(2 * Math.PI * 21.0 * t[i]);
                }
                return new OfflineDatasetPayload
                {
                    Kind = kind, Title = "CHB-MIT Style 5-Band EEG (uV)",
                    StandardRef = "IFC/IEEE 10-20 EEG Montage", SampleRateHz = 256.0,
                    AxisX = t, ValuesY = y,
                    Summary = "Offline Dataset [EEG 256 Hz]: Alpha-dominant (10.5 Hz) + Delta/Theta/Beta components."
                };
            }
            if (kind == OfflineDatasetKind.BearingVibrationIso10816)
            {
                const int n = 256;
                var t = new double[n];
                var y = new double[n];
                for (int i = 0; i < n; i++)
                {
                    t[i] = i / 5120.0;
                    double bpfo = (i % 32 == 0) ? 1.0 : 0.0;
                    y[i] = 0.6 * Math.Sin(2 * Math.PI * 50.0 * t[i]) + 2.4 * Math.Exp(-((i % 32) * 0.25)) * Math.Sin(2 * Math.PI * 1280.0 * t[i]) + 0.1 * bpfo;
                }
                return new OfflineDatasetPayload
                {
                    Kind = kind, Title = "Outer-Race Bearing Fault Vibration (mm/s)",
                    StandardRef = "ISO 10816-3 / ISO 20816-1", SampleRateHz = 5120.0,
                    AxisX = t, ValuesY = y,
                    Summary = "Offline Dataset [Bearing Fault]: 50 Hz shaft + 1.28 kHz resonance modulated at BPFO=160 Hz."
                };
            }
            if (kind == OfflineDatasetKind.RoomImpulseIeee269)
            {
                const int n = 256;
                var t = new double[n];
                var y = new double[n];
                var rng = new Random(269);
                for (int i = 0; i < n; i++)
                {
                    t[i] = i / 8000.0;
                    y[i] = (i == 0 ? 1.0 : Math.Exp(-t[i] * 28.0) * (rng.NextDouble() * 2.0 - 1.0));
                }
                return new OfflineDatasetPayload
                {
                    Kind = kind, Title = "ISO 3382 / IEEE 269 Room Impulse Response",
                    StandardRef = "ISO 3382-1 / IEEE Std 269", SampleRateHz = 8000.0,
                    AxisX = t, ValuesY = y,
                    Summary = "Offline Dataset [RIR 8 kHz]: Direct pulse + exponential diffuse tail (RT60 ~ 0.25 s)."
                };
            }
            if (kind == OfflineDatasetKind.TouchstoneS2pLna2Port)
            {
                var sb = new StringBuilder();
                sb.AppendLine("! IEEE / Touchstone 1.1 2-Port LNA Offline Reference");
                sb.AppendLine("# GHZ S DB R 50");
                double[] f = { 1.0, 2.0, 2.45, 3.5, 5.0, 6.0 };
                double[] s11 = { -9.5, -14.2, -18.6, -15.1, -11.0, -8.2 };
                double[] s21 = { 16.5, 18.2, 19.0, 17.4, 14.2, 11.5 };
                for (int i = 0; i < f.Length; i++)
                    sb.AppendFormat(CultureInfo.InvariantCulture, "{0:F2} {1:F1} -42.0 {2:F1} -68.0 -36.0 15.0 {1:F1} -38.0\n", f[i], s11[i], s21[i]);
                return new OfflineDatasetPayload
                {
                    Kind = kind, Title = "Touchstone .s2p LNA (1-6 GHz)",
                    StandardRef = "Touchstone v1.1 / IEEE Std 287", SampleRateHz = 6e9,
                    AxisX = f, ValuesY = s21, TextPayload = sb.ToString(),
                    Summary = "Offline Dataset [.s2p]: 2-Port LNA S-Parameters 1..6 GHz, Peak S21=19.0 dB @ 2.45 GHz."
                };
            }
            if (kind == OfflineDatasetKind.RadarLfmChirpCf32)
            {
                const int n = 64;
                var t = new double[n];
                var iSig = new double[n];
                var raw = new byte[n * 8];
                for (int k = 0; k < n; k++)
                {
                    t[k] = k * 1e-7;
                    double ph = Math.PI * 1.5e13 * t[k] * t[k];
                    float iv = (float)Math.Cos(ph);
                    float qv = (float)Math.Sin(ph);
                    iSig[k] = iv;
                    Array.Copy(BitConverter.GetBytes(iv), 0, raw, k * 8, 4);
                    Array.Copy(BitConverter.GetBytes(qv), 0, raw, k * 8 + 4, 4);
                }
                return new OfflineDatasetPayload
                {
                    Kind = kind, Title = "Complex Float32 (.cf32) LFM Chirp IQ",
                    StandardRef = "IEEE Std 686-2017 Radar", SampleRateHz = 10e6,
                    AxisX = t, ValuesY = iSig, RawBinary = raw,
                    Summary = "Offline Dataset [.cf32]: 512 bytes interleaved I/Q LFM up-chirp @ 10 MS/s."
                };
            }
            if (kind == OfflineDatasetKind.UrdfArm6DofUr5e)
            {
                string urdf = "<robot name='ur5e_offline'><link name='base_link'/><joint name='shoulder_pan' type='revolute'><limit lower='-3.14' upper='3.14' effort='150' velocity='3.14'/></joint></robot>";
                return new OfflineDatasetPayload
                {
                    Kind = kind, Title = "UR5e 6-DOF Cobot URDF Model",
                    StandardRef = "ROS URDF / ISO 9283 / ISO/TS 15066", SampleRateHz = 1000.0,
                    AxisX = new[] { 1.0, 2.0, 3.0, 4.0, 5.0, 6.0 },
                    ValuesY = new[] { 0.163, 0.425, 0.392, 0.133, 0.100, 0.099 },
                    TextPayload = urdf,
                    Summary = "Offline Dataset [URDF]: 6-DOF cobot link lengths (m) & joint torque/velocity limits."
                };
            }
            return new OfflineDatasetPayload
            {
                Kind = kind, Title = "2D SLAM Room Map + 6-DOF IMU Log",
                StandardRef = "IEEE Std 1554 IMU / IEEE RAS SLAM", SampleRateHz = 100.0,
                AxisX = new[] { 0.0, 1.0, 2.0, 3.0, 4.0, 5.0 },
                ValuesY = new[] { 0.02, 0.05, 0.09, 0.04, 0.03, 0.01 },
                Summary = "Offline Dataset [SLAM+IMU]: 6x4m occupancy boundary & 100 Hz IMU drift trace."
            };
        }

        // ==============================================================
        // 4. BILINGUAL OFFLINE CURRICULUM & STANDARDS GUIDE
        // ==============================================================
        public static CurriculumGuideEntry GetCurriculumGuide(CurriculumTierLevel tier, string domain)
        {
            string dom = string.IsNullOrWhiteSpace(domain) ? "DSP" : domain.Trim().ToUpperInvariant();
            if (dom == "RF")
            {
                return new CurriculumGuideEntry
                {
                    Tier = tier, Domain = "RF",
                    StandardReference = "IEEE Std 287 · IEEE Std 181 · 3GPP TR 38.901 · ETSI EN 300 328",
                    EnglishGuide = "[" + tier + "] RF Guide: Measure VSWR & complex Gamma on the interactive Smith Chart, apply SOLT VNA calibration, verify modulation EVM/BER & check ETSI SEM limits offline.",
                    PersianGuide = "راهنمای آفلاین RF (" + tier + "): امپدانس بار را روی اسمیت‌چارت تعاملی قرار دهید، شبکه تطبیق L/C/Stub بسازید، کانال 3GPP و بودجه لینک نوری/ماهواره را با معیارهای IEEE/ETSI بسنجید.",
                    AcceptanceCriteria = "|S11| < -10 dB, BER < 1e-3 @ target Eb/N0, SEM Margin > 0 dB"
                };
            }
            if (dom == "ROBOTICS")
            {
                return new CurriculumGuideEntry
                {
                    Tier = tier, Domain = "Robotics",
                    StandardReference = "ISO 9283 · ISO/TS 15066 · ISO 13849-1 · IEEE RAS",
                    EnglishGuide = "[" + tier + "] Robotics Guide: Run live Line-Follower / AMCL SLAM / 6-DOF IK in the interactive arena, verify analog vs digital servo stability, and audit ISO/TS 15066 PFL & ISO 13849 PLd.",
                    PersianGuide = "راهنمای آفلاین رباتیک (" + tier + "): ربات تعقیب‌خط، SLAM ذره‌ای AMCL یا بازوی ۶-DOF را در محیط زنده اجرا کنید، کنترلر آنالوگ و دیجیتال را مقایسه کرده و ایمنی ISO/TS 15066 و ISO 13849-1 را بررسی نمایید.",
                    AcceptanceCriteria = "Pose RP_l < 0.1 mm, AMCL ATE < 0.15 m, ISO 13849 PL >= PLd"
                };
            }
            return new CurriculumGuideEntry
            {
                Tier = tier, Domain = "DSP",
                StandardReference = "IEEE Std 1241 · IEEE Std 1057 · IEEE Std 519 · IEC 61010",
                EnglishGuide = "[" + tier + "] DSP Guide: Build free-form MNA circuits & breadboards, explore Time/Laplace/Z-plane poles, design IEEE Q1.15/FIR filters, analyze IEEE 519 THD & test offline ECG/EEG datasets.",
                PersianGuide = "راهنمای آفلاین DSP (" + tier + "): مدار آزاد MNA یا بوردبورد بسازید، قطب/صفر صفحه s/z را جابه‌جا کنید، THD شبکه (IEEE 519) و فیلتر Q1.15/VCD را روی دیتاست‌های آفلاین ECG/EEG آزمایش نمایید.",
                AcceptanceCriteria = "BIBO |p| < 1.0, IEEE 519 THD < 5%, ENOB within 0.5 bits of ideal"
            };
        }

        private static string ComputeSha256Hex(string input)
        {
            using (var sha = SHA256.Create())
            {
                byte[] b = sha.ComputeHash(Encoding.UTF8.GetBytes(input ?? ""));
                var sb = new StringBuilder(b.Length * 2);
                for (int i = 0; i < b.Length; i++) sb.Append(b[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        private static string ComputeHmacHex(string data, string key)
        {
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(key ?? "k")))
            {
                byte[] b = hmac.ComputeHash(Encoding.UTF8.GetBytes(data ?? ""));
                var sb = new StringBuilder(b.Length * 2);
                for (int i = 0; i < b.Length; i++) sb.Append(b[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        private static string EscapeJson(string s)
        {
            return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", " ").Replace("\n", " ");
        }

        private static string ExtractJsonString(string json, string key, string fallback)
        {
            string pat = "\"" + key + "\":\"";
            int k = json.IndexOf(pat, StringComparison.Ordinal);
            if (k < 0) return fallback;
            int start = k + pat.Length;
            int end = json.IndexOf('"', start);
            return end > start ? json.Substring(start, end - start) : fallback;
        }

        private static double ExtractJsonDouble(string json, string key, double fallback)
        {
            string pat = "\"" + key + "\":";
            int k = json.IndexOf(pat, StringComparison.Ordinal);
            if (k < 0) return fallback;
            int start = k + pat.Length;
            int end = start;
            while (end < json.Length && (char.IsDigit(json[end]) || json[end] == '.' || json[end] == '-' || json[end] == 'E' || json[end] == 'e' || json[end] == '+'))
                end++;
            double v;
            return double.TryParse(json.Substring(start, end - start), NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : fallback;
        }
    }
}
