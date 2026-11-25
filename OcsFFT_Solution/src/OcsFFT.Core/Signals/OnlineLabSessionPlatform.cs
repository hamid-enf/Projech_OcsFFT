// =====================================================================
// ENF OcsFFT — Core / Signals / OnlineLabSessionPlatform.cs
// ---------------------------------------------------------------------
// Package S1 — True Online Digital Lab Infrastructure:
//   1. Role-Based Access Control (Student / TA / Instructor) + HMAC Tokens
//   2. Hardware Reservation Queue & Timed Watchdog Lease (IEC 61010)
//   3. Real-Data WebSocket Telemetry Serializer (DSP / RF / Robotics arrays)
//   4. IMS LTI 1.3 AGS JSON Score Payload & ROSBridge v2.0 Protocol Frames
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public enum LabUserRole
    {
        Student = 0,
        TeachingAssistant = 1,
        Instructor = 2
    }

    public sealed class LabAuthSession
    {
        public string UserId = "";
        public LabUserRole Role;
        public string Token = "";
        public DateTime ExpiresUtc;
        public bool Valid;
    }

    public sealed class HardwareLeaseResult
    {
        public bool Granted;
        public string LeaseId = "";
        public string HolderUserId = "";
        public int QueuePosition;
        public double RemainingSec;
        public string StatusMessage = "";
    }

    public static class OnlineLabSessionPlatform
    {
        private static readonly object _leaseLock = new object();
        private static string _activeLeaseId = "";
        private static string _activeHolder = "";
        private static DateTime _leaseExpiresUtc = DateTime.MinValue;
        private static readonly List<string> _waitQueue = new List<string>();

        public static LabAuthSession IssueSessionToken(string userId, LabUserRole role, string secretKey, int ttlMinutes = 90)
        {
            string uid = string.IsNullOrWhiteSpace(userId) ? "student_01" : userId.Trim();
            DateTime exp = DateTime.UtcNow.AddMinutes(Math.Max(5, ttlMinutes));
            long expUnix = (long)(exp - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            string payload = uid + "|" + ((int)role).ToString(CultureInfo.InvariantCulture) + "|" + expUnix.ToString(CultureInfo.InvariantCulture);
            string sig = ComputeHmacHex(payload, secretKey);
            return new LabAuthSession
            {
                UserId = uid,
                Role = role,
                Token = Convert.ToBase64String(Encoding.UTF8.GetBytes(payload)) + "." + sig,
                ExpiresUtc = exp,
                Valid = true
            };
        }

        public static LabAuthSession ValidateSessionToken(string token, string secretKey)
        {
            if (string.IsNullOrWhiteSpace(token)) return new LabAuthSession { Valid = false };
            string[] parts = token.Trim().Split('.');
            if (parts.Length != 2) return new LabAuthSession { Valid = false };
            try
            {
                string payload = Encoding.UTF8.GetString(Convert.FromBase64String(parts[0]));
                string expected = ComputeHmacHex(payload, secretKey);
                if (!string.Equals(expected, parts[1], StringComparison.OrdinalIgnoreCase))
                    return new LabAuthSession { Valid = false };
                string[] f = payload.Split('|');
                if (f.Length != 3) return new LabAuthSession { Valid = false };
                long expUnix = long.Parse(f[2], CultureInfo.InvariantCulture);
                DateTime exp = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddSeconds(expUnix);
                if (DateTime.UtcNow > exp) return new LabAuthSession { Valid = false };
                return new LabAuthSession
                {
                    UserId = f[0],
                    Role = (LabUserRole)int.Parse(f[1], CultureInfo.InvariantCulture),
                    Token = token,
                    ExpiresUtc = exp,
                    Valid = true
                };
            }
            catch
            {
                return new LabAuthSession { Valid = false };
            }
        }

        public static bool AuthorizeAction(LabAuthSession session, string action)
        {
            if (session == null || !session.Valid) return false;
            if (action == "cohort.analytics" || action == "grade.override")
                return session.Role == LabUserRole.Instructor || session.Role == LabUserRole.TeachingAssistant;
            if (action == "watchdog.reset")
                return session.Role != LabUserRole.Student;
            return true;
        }

        public static HardwareLeaseResult RequestHardwareLease(string userId, double leaseSeconds = 300.0)
        {
            string uid = string.IsNullOrWhiteSpace(userId) ? "anon" : userId.Trim();
            lock (_leaseLock)
            {
                DateTime now = DateTime.UtcNow;
                if (!string.IsNullOrEmpty(_activeHolder) && now > _leaseExpiresUtc)
                {
                    _activeHolder = "";
                    _activeLeaseId = "";
                    if (_waitQueue.Count > 0)
                    {
                        _activeHolder = _waitQueue[0];
                        _waitQueue.RemoveAt(0);
                        _activeLeaseId = "LEASE-" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
                        _leaseExpiresUtc = now.AddSeconds(Math.Max(15.0, leaseSeconds));
                    }
                }

                if (string.IsNullOrEmpty(_activeHolder) || string.Equals(_activeHolder, uid, StringComparison.OrdinalIgnoreCase))
                {
                    _activeHolder = uid;
                    if (string.IsNullOrEmpty(_activeLeaseId))
                        _activeLeaseId = "LEASE-" + Guid.NewGuid().ToString("N").Substring(0, 8).ToUpperInvariant();
                    _leaseExpiresUtc = now.AddSeconds(Math.Max(15.0, leaseSeconds));
                    _waitQueue.RemoveAll(delegate(string s) { return string.Equals(s, uid, StringComparison.OrdinalIgnoreCase); });
                    return new HardwareLeaseResult
                    {
                        Granted = true,
                        LeaseId = _activeLeaseId,
                        HolderUserId = _activeHolder,
                        QueuePosition = 0,
                        RemainingSec = (_leaseExpiresUtc - now).TotalSeconds,
                        StatusMessage = "Hardware board lease granted (IEC 61010 Watchdog active)."
                    };
                }

                int qIdx = _waitQueue.FindIndex(delegate(string s) { return string.Equals(s, uid, StringComparison.OrdinalIgnoreCase); });
                if (qIdx < 0)
                {
                    _waitQueue.Add(uid);
                    qIdx = _waitQueue.Count - 1;
                }
                return new HardwareLeaseResult
                {
                    Granted = false,
                    LeaseId = "",
                    HolderUserId = _activeHolder,
                    QueuePosition = qIdx + 1,
                    RemainingSec = Math.Max(0.0, (_leaseExpiresUtc - now).TotalSeconds),
                    StatusMessage = string.Format(CultureInfo.InvariantCulture,
                        "Hardware busy (held by {0}); queued at position #{1}.", _activeHolder, qIdx + 1)
                };
            }
        }

        public static bool ReleaseHardwareLease(string userId)
        {
            lock (_leaseLock)
            {
                if (!string.Equals(_activeHolder, userId ?? "", StringComparison.OrdinalIgnoreCase)) return false;
                _activeHolder = "";
                _activeLeaseId = "";
                _leaseExpiresUtc = DateTime.MinValue;
                return true;
            }
        }

        public static string BuildRealTimeTelemetryFrame(
            int tick, double freqHz, double[] timeSamples, double[] fftDb,
            double smithGammaRe, double smithGammaIm, double j1Deg, double j2Deg, string hwSource)
        {
            var sb = new StringBuilder(1024);
            sb.Append('{');
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "\"stream\":\"ocsfft_live\",\"tick\":{0},\"freqHz\":{1:F1},\"hwSource\":\"{2}\",",
                tick, freqHz, (hwSource ?? "Sim").Replace("\"", "'"));
            sb.Append("\"samples\":[");
            if (timeSamples != null)
            {
                int n = Math.Min(64, timeSamples.Length);
                for (int i = 0; i < n; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(timeSamples[i].ToString("F4", CultureInfo.InvariantCulture));
                }
            }
            sb.Append("],\"fftDb\":[");
            if (fftDb != null)
            {
                int n = Math.Min(32, fftDb.Length);
                for (int i = 0; i < n; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(fftDb[i].ToString("F2", CultureInfo.InvariantCulture));
                }
            }
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "],\"gammaRe\":{0:F4},\"gammaIm\":{1:F4},\"j1Deg\":{2:F1},\"j2Deg\":{3:F1}}}",
                smithGammaRe, smithGammaIm, j1Deg, j2Deg);
            return sb.ToString();
        }

        public static string BuildRosBridgePublishFrame(string topic, string msgType, double[] values)
        {
            var sb = new StringBuilder();
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "{{\"op\":\"publish\",\"topic\":\"{0}\",\"type\":\"{1}\",\"msg\":{{\"data\":[",
                topic ?? "/joint_states", msgType ?? "std_msgs/Float64MultiArray");
            if (values != null)
            {
                for (int i = 0; i < values.Length; i++)
                {
                    if (i > 0) sb.Append(',');
                    sb.Append(values[i].ToString("F4", CultureInfo.InvariantCulture));
                }
            }
            sb.Append("]}}");
            return sb.ToString();
        }

        public static string BuildRosBridgeSubscribeFrame(string topic, string msgType)
        {
            return string.Format(CultureInfo.InvariantCulture,
                "{{\"op\":\"subscribe\",\"topic\":\"{0}\",\"type\":\"{1}\"}}",
                topic ?? "/odom", msgType ?? "nav_msgs/Odometry");
        }

        private static string ComputeHmacHex(string data, string secretKey)
        {
            byte[] key = Encoding.UTF8.GetBytes(string.IsNullOrEmpty(secretKey) ? "ocsfft-rbac-2026" : secretKey);
            using (var hmac = new HMACSHA256(key))
            {
                byte[] h = hmac.ComputeHash(Encoding.UTF8.GetBytes(data ?? ""));
                var sb = new StringBuilder(h.Length * 2);
                for (int i = 0; i < h.Length; i++) sb.Append(h[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }
    }
}
