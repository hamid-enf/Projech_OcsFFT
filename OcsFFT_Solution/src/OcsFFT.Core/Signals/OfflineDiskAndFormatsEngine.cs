// =====================================================================
// ENF OcsFFT — Core / Signals / OfflineDiskAndFormatsEngine.cs
// ---------------------------------------------------------------------
// Phase U1 — Real Disk Persistence & International Standard File Codecs:
//   1. Real Disk .ocsproj Save/Load + Store-and-Forward Outbox (.jsonl)
//   2. European Data Format (.edf) Header & Int16 Signal Codec (EEG/ECG)
//   3. Touchstone v1.1 (.s2p) VNA Parser (IEEE Std 287)
//   4. Raw SDR Complex Float32 (.cf32) Reader (IEEE 754)
//   5. AutoCAD DXF R12 (.dxf) Microstrip/Patch CAD Exporter (IEEE 145)
//   6. ISO 6983 / RS-274 (.gcode) Robotic Trajectory Exporter
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class ParsedEdfResult
    {
        public string PatientId = "";
        public string SignalLabel = "";
        public double SampleRateHz;
        public double[] Samples = new double[0];
        public string Summary = "";
    }

    public sealed class ParsedTouchstoneS2pResult
    {
        // The old field name promised gigahertz but held hertz for every file that
        // was not explicitly "# GHZ". Keep the name for callers, add the honest one.
        public double[] FreqGhz = new double[0];
        public double[] FreqHz = new double[0];
        public double[] S11Db = new double[0];
        public double[] S21Db = new double[0];
        public double[] S12Db = new double[0];
        public double[] S22Db = new double[0];
        public string Summary = "";
    }

    public sealed class ParsedCf32Result
    {
        public double[] SampleIndex = new double[0];
        public double[] I = new double[0];
        public double[] Q = new double[0];
        public double[] MagDb = new double[0];
        public string Summary = "";
    }

    public static class OfflineDiskAndFormatsEngine
    {
        public static string GetDefaultAppDataFolder()
        {
            string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(baseDir)) baseDir = Path.GetTempPath();
            string dir = Path.Combine(baseDir, "EnfOcsFFT");
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            return dir;
        }

        // ==============================================================
        // 1. REAL DISK PERSISTENCE (.ocsproj + OUTBOX .jsonl)
        // ==============================================================
        public static void SaveOcsprojToDisk(string filePath, LabWorkspaceSnapshot snap)
        {
            if (string.IsNullOrWhiteSpace(filePath)) throw new ArgumentNullException("filePath");
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string json = OfflineFirstLabPlatform.SaveWorkspaceSnapshot(snap);
            File.WriteAllText(filePath, json, Encoding.UTF8);
        }

        public static bool LoadOcsprojFromDisk(string filePath, out LabWorkspaceSnapshot snap)
        {
            snap = new LabWorkspaceSnapshot();
            if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath)) return false;
            string json = File.ReadAllText(filePath, Encoding.UTF8);
            return OfflineFirstLabPlatform.VerifyWorkspaceSnapshot(json, out snap);
        }

        public static string PersistOutboxItemToDisk(string folder, OfflineSyncOutboxItem item)
        {
            string dir = string.IsNullOrWhiteSpace(folder) ? GetDefaultAppDataFolder() : folder;
            if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "offline_outbox.jsonl");
            string line = string.Format(CultureInfo.InvariantCulture,
                "{{\"id\":\"{0}\",\"student\":\"{1}\",\"exp\":\"{2}\",\"score\":{3:F2},\"std\":\"{4}\",\"ts\":\"{5}\",\"hmac\":\"{6}\",\"synced\":{7}}}",
                item.SubmissionId, item.StudentId, item.ExperimentId, item.ScorePct,
                item.StandardRef, item.CreatedUtc, item.HmacSignature, item.Synced ? "true" : "false");
            File.AppendAllText(path, line + Environment.NewLine, Encoding.UTF8);
            return path;
        }

        public static int LoadAndFlushOutboxFromDisk(string folder, bool networkAvailable, string hmacSecret)
        {
            string dir = string.IsNullOrWhiteSpace(folder) ? GetDefaultAppDataFolder() : folder;
            string path = Path.Combine(dir, "offline_outbox.jsonl");
            if (!File.Exists(path)) return 0;
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            if (!networkAvailable) return 0;

            var updated = new List<string>();
            int flushed = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i].Trim();
                if (ln.Length == 0) continue;
                if (ln.Contains("\"synced\":false"))
                {
                    ln = ln.Replace("\"synced\":false", "\"synced\":true");
                    flushed++;
                }
                updated.Add(ln);
            }
            File.WriteAllLines(path, updated.ToArray(), Encoding.UTF8);
            OfflineFirstLabPlatform.FlushOutboxWhenOnline(true, hmacSecret);
            return flushed;
        }

        // ==============================================================
        // 2. EUROPEAN DATA FORMAT (.edf) BUILDER & PARSER (EEG / ECG)
        // ==============================================================
        public static byte[] BuildSampleEdfBytes(string patientId, string label, double sampleRateHz, double[] samples)
        {
            int ns = samples != null ? Math.Min(256, samples.Length) : 64;
            int headerBytes = 256 + 256; // 1 signal
            var raw = new byte[headerBytes + ns * 2];
            WriteAscii(raw, 0, 8, "0");
            WriteAscii(raw, 8, 80, patientId ?? "ENF_STUDENT_01");
            WriteAscii(raw, 88, 80, "Startdate 16-NOV-2026 OcsFFT_Offline");
            WriteAscii(raw, 168, 8, "16.11.26");
            WriteAscii(raw, 176, 8, "12.00.00");
            WriteAscii(raw, 184, 8, headerBytes.ToString(CultureInfo.InvariantCulture));
            WriteAscii(raw, 236, 8, "1");
            WriteAscii(raw, 244, 8, (ns / Math.Max(1.0, sampleRateHz)).ToString("F3", CultureInfo.InvariantCulture));
            WriteAscii(raw, 252, 4, "1");

            // Signal header (offset 256)
            WriteAscii(raw, 256, 16, label ?? "ECG Lead II");
            WriteAscii(raw, 256 + 16 + 80 + 8, 8, "mV");
            WriteAscii(raw, 256 + 16 + 80 + 8 + 8, 8, "-5");
            WriteAscii(raw, 256 + 16 + 80 + 8 + 16, 8, "5");
            WriteAscii(raw, 256 + 16 + 80 + 8 + 24, 8, "-32768");
            WriteAscii(raw, 256 + 16 + 80 + 8 + 32, 8, "32767");
            WriteAscii(raw, 256 + 16 + 80 + 8 + 40 + 80, 8, ns.ToString(CultureInfo.InvariantCulture));

            for (int i = 0; i < ns; i++)
            {
                double v = (samples != null && i < samples.Length) ? samples[i] : Math.Sin(2.0 * Math.PI * i / 32.0);
                short q = (short)Math.Max(-32767, Math.Min(32767, Math.Round((v / 5.0) * 32767.0)));
                raw[headerBytes + i * 2] = (byte)(q & 0xFF);
                raw[headerBytes + i * 2 + 1] = (byte)((q >> 8) & 0xFF);
            }
            return raw;
        }

        public static ParsedEdfResult ParseEdfHeaderAndChannel0(byte[] raw)
        {
            if (raw == null || raw.Length < 514)
                return new ParsedEdfResult { Summary = "Invalid EDF file (< 514 bytes)" };

            string pat = Encoding.ASCII.GetString(raw, 8, 80).Trim();
            int hdrBytes = 512;
            int.TryParse(Encoding.ASCII.GetString(raw, 184, 8).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out hdrBytes);
            double recDur = 1.0;
            double.TryParse(Encoding.ASCII.GetString(raw, 244, 8).Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out recDur);
            string lbl = Encoding.ASCII.GetString(raw, 256, 16).Trim();
            int nsRec = 128;
            int.TryParse(Encoding.ASCII.GetString(raw, 256 + 16 + 80 + 8 + 40 + 80, 8).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out nsRec);

            int dataStart = Math.Min(raw.Length, Math.Max(512, hdrBytes));
            int availSamples = Math.Max(0, (raw.Length - dataStart) / 2);
            int n = Math.Min(4096, availSamples);
            var y = new double[n];
            for (int i = 0; i < n; i++)
            {
                short q = (short)(raw[dataStart + i * 2] | (raw[dataStart + i * 2 + 1] << 8));
                y[i] = (q / 32767.0) * 5.0;
            }
            double fs = recDur > 1e-6 ? nsRec / recDur : 256.0;
            return new ParsedEdfResult
            {
                PatientId = pat,
                SignalLabel = lbl,
                SampleRateHz = fs,
                Samples = y,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "EDF+ Parsed [{0}]: Channel='{1}', Fs={2:F1} Hz, Samples={3}", pat, lbl, fs, n)
            };
        }

        // ==============================================================
        // 3. TOUCHSTONE .s2p PARSER (IEEE STD 287 / IBIS)
        // ==============================================================
        public static ParsedTouchstoneS2pResult ParseTouchstoneS2pText(string content)
        {
            double freqMult = 1e9; // Touchstone 1.x default unit is GHz -> Hz multiplier
            string format = "MA";  // spec default: GHz S MA R 50
            double refZ = 50.0;
            var freqs = new List<double>();
            var s11 = new List<double>();
            var s21 = new List<double>();
            var s12 = new List<double>();
            var s22 = new List<double>();
            string warning = null;

            string[] lines = (content ?? "").Split(new[] { "\r\n", "\n", "\r" }, StringSplitOptions.None);
            for (int i = 0; i < lines.Length; i++)
            {
                string ln = lines[i];
                int bang = ln.IndexOf('!');
                if (bang >= 0) ln = ln.Substring(0, bang);
                ln = ln.Trim();
                if (ln.Length == 0) continue;
                if (ln.StartsWith("#"))
                {
                    string[] opt = ln.Substring(1).ToUpperInvariant()
                        .Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    freqMult = 1e9;
                    foreach (string t in opt)
                    {
                        if (t == "HZ") freqMult = 1.0;
                        else if (t == "KHZ") freqMult = 1e3;
                        else if (t == "MHZ") freqMult = 1e6;
                        else if (t == "GHZ") freqMult = 1e9;
                        else if (t == "RI" || t == "MA" || t == "DB") format = t;
                        else
                        {
                            double z;
                            if (double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out z) && z > 0)
                                refZ = z;
                        }
                    }
                    continue;
                }
                string[] tok = ln.Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                // A 2-port record is 9 tokens (5 => 1-port noise block, skip it).
                if (tok.Length < 9) continue;
                double f;
                if (!double.TryParse(tok[0], NumberStyles.Float, CultureInfo.InvariantCulture, out f)) continue;
                double fHz = f * freqMult;
                // RF-09/RF-12: stop at a v1.1 noise block or any sweep that steps backwards.
                if (freqs.Count > 0 && fHz <= freqs[freqs.Count - 1] + 1e-12) break;
                double s11Db = ToDbMagnitude(tok[1], tok[2], format);
                double s21Db = ToDbMagnitude(tok[3], tok[4], format);
                double s12Db = ToDbMagnitude(tok[5], tok[6], format);
                double s22Db = ToDbMagnitude(tok[7], tok[8], format);
                if (double.IsNaN(s11Db) || double.IsNaN(s21Db) || double.IsNaN(s12Db) || double.IsNaN(s22Db))
                { warning = "non-numeric S-parameter token on line " + (i + 1).ToString(CultureInfo.InvariantCulture); continue; }
                freqs.Add(fHz);
                s11.Add(s11Db);
                s21.Add(s21Db);
                s12.Add(s12Db);
                s22.Add(s22Db);
            }

            string span = freqs.Count == 0
                ? "no 2-port records"
                : string.Format(CultureInfo.InvariantCulture, "{0:F4}..{1:F4} GHz",
                    freqs[0] / 1e9, freqs[freqs.Count - 1] / 1e9);
            return new ParsedTouchstoneS2pResult
            {
                FreqGhz = freqs.ToArray(),
                FreqHz = freqs.ToArray(),
                S11Db = s11.ToArray(),
                S21Db = s21.ToArray(),
                S12Db = s12.ToArray(),
                S22Db = s22.ToArray(),
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Touchstone .s2p: {0} freq pts ({1}), format {2}, R {3:F1} ohm, dB magnitudes as stored"
                    + (warning != null ? "; " + warning : ""),
                    freqs.Count, span, format, refZ)
            };
        }

        /// <summary>
        /// Converts one Touchstone S-parameter pair to a dB magnitude, honouring the
        /// format token of the header (MA / DB / RI). Returns NaN for an unparsable token
        /// so the caller can report the line instead of silently plotting a zero.
        /// </summary>
        private static double ToDbMagnitude(string a, string b, string format)
        {
            double x, y;
            if (!double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out x)) return double.NaN;
            if (!double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out y)) return double.NaN;
            double mag;
            if (format == "DB") mag = Math.Pow(10.0, x / 20.0);
            else if (format == "RI") mag = Math.Sqrt(x * x + y * y);
            else mag = Math.Abs(x); // MA / MAG
            return 20.0 * Math.Log10(Math.Max(1e-12, mag));
        }

        // ==============================================================
        // 4. RAW SDR .cf32 READER (INTERLEAVED IEEE 754 FLOAT32 I/Q)
        // ==============================================================
        public static ParsedCf32Result ReadCf32IqInterleaved(byte[] raw, int maxSamples = 2048)
        {
            if (raw == null || raw.Length < 8)
                return new ParsedCf32Result { Summary = "Invalid .cf32 IQ buffer (< 8 bytes)" };
            int n = Math.Min(maxSamples, raw.Length / 8);
            var idx = new double[n];
            var iArr = new double[n];
            var qArr = new double[n];
            var magDb = new double[n];
            for (int k = 0; k < n; k++)
            {
                idx[k] = k;
                float iv = BitConverter.ToSingle(raw, k * 8);
                float qv = BitConverter.ToSingle(raw, k * 8 + 4);
                iArr[k] = iv;
                qArr[k] = qv;
                magDb[k] = 20.0 * Math.Log10(Math.Max(1e-6, Math.Sqrt(iv * iv + qv * qv)));
            }
            return new ParsedCf32Result
            {
                SampleIndex = idx,
                I = iArr,
                Q = qArr,
                MagDb = magDb,
                Summary = string.Format(CultureInfo.InvariantCulture, "Raw .cf32 SDR IQ Loaded: {0} complex samples ({1} bytes)", n, n * 8)
            };
        }

        // ==============================================================
        // 5. AUTOCAD DXF R12 MICROSTRIP PATCH EXPORTER (IEEE 145)
        // ==============================================================
        public static string ExportMicrostripPatchDxf(double widthMm, double lengthMm, double feedWidthMm = 3.0)
        {
            double hw = widthMm * 0.5;
            double hl = lengthMm * 0.5;
            double hf = feedWidthMm * 0.5;
            var sb = new StringBuilder();
            sb.AppendLine("0\nSECTION\n2\nENTITIES");
            AppendDxfLine(sb, -hw, -hl, hw, -hl);
            AppendDxfLine(sb, hw, -hl, hw, hl);
            AppendDxfLine(sb, hw, hl, -hw, hl);
            AppendDxfLine(sb, -hw, hl, -hw, -hl);
            AppendDxfLine(sb, -hf, -hl, -hf, -hl - 10.0);
            AppendDxfLine(sb, hf, -hl, hf, -hl - 10.0);
            AppendDxfLine(sb, -hf, -hl - 10.0, hf, -hl - 10.0);
            sb.AppendLine("0\nENDSEC\n0\nEOF");
            return sb.ToString();
        }

        // ==============================================================
        // 6. ISO 6983 / RS-274 G-CODE ROBOTIC PATH EXPORTER
        // ==============================================================
        public static string ExportTrajectoryGCode(double[] xMm, double[] yMm, double[] zMm, double feedMmMin = 1200.0)
        {
            var sb = new StringBuilder();
            sb.AppendLine("%");
            sb.AppendLine("(ENF Instrument Studio ISO 6983 / RS-274 Robotic Trajectory)");
            sb.AppendLine("G21 G90 G17");
            int n = Math.Min(xMm != null ? xMm.Length : 0, yMm != null ? yMm.Length : 0);
            for (int i = 0; i < n; i++)
            {
                double zv = (zMm != null && i < zMm.Length) ? zMm[i] : 0.0;
                sb.AppendFormat(CultureInfo.InvariantCulture, "G1 X{0:F3} Y{1:F3} Z{2:F3} F{3:F1}\n", xMm[i], yMm[i], zv, feedMmMin);
            }
            sb.AppendLine("M30\n%");
            return sb.ToString();
        }

        private static void AppendDxfLine(StringBuilder sb, double x1, double y1, double x2, double y2)
        {
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "0\nLINE\n8\nF_CU\n10\n{0:F4}\n20\n{1:F4}\n11\n{2:F4}\n21\n{3:F4}\n",
                x1, y1, x2, y2);
        }

        private static void WriteAscii(byte[] dst, int offset, int width, string val)
        {
            for (int i = 0; i < width && offset + i < dst.Length; i++) dst[offset + i] = (byte)' ';
            if (string.IsNullOrEmpty(val)) return;
            byte[] b = Encoding.ASCII.GetBytes(val);
            int n = Math.Min(width, b.Length);
            Array.Copy(b, 0, dst, offset, n);
        }
    }
}
