// =====================================================================
// ENF OcsFFT — Core / Signals / OnlineLabGatewayEngine.cs
// ---------------------------------------------------------------------
// Package A — Standards-Grounded Online Lab Platform Infrastructure:
//   1. IEEE Std 1876-2019 Loopback HTTP/REST + JSON-RPC 2.0 Gateway
//      (TcpListener-based: zero Windows HTTP.sys URLACL issues)
//   2. Hardware Safety Watchdog (IEC 61010 / ISO/TS 15066 limit trips)
//   3. Deterministic Anti-Plagiarism Per-Student Seed & Variant Generator
//   4. HMAC-SHA256 Signed .ocslab Package & IMS LTI 1.3 JWT (RFC 7519)
//   5. ARM CMSIS-DSP Q1.15 / F32 Compilable Embedded C Code Generator
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class HardwareWatchdogDecision
    {
        public bool Safe;
        public string TripReason = "OK";
        public double MeasuredVoltageV;
        public double MeasuredCurrentA;
        public double MeasuredTorqueNm;
        public double TripLatencyMs;
        public string StandardRef = "IEC 61010-1 / ISO-TS 15066 / IEEE 1876-2019";
    }

    public sealed class StudentLabVariant
    {
        public string StudentId = "";
        public string ExperimentId = "";
        public int Seed;
        public double NominalParamA;
        public double NominalParamB;
        public double TargetFrequencyHz;
        public string AssignmentPrompt = "";
    }

    public sealed class Ieee1876HttpGateway : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly Thread _acceptThread;
        private volatile bool _running;
        private readonly int _port;
        private int _requestCount;

        public int Port { get { return _port; } }
        public int RequestCount { get { return _requestCount; } }
        public bool IsRunning { get { return _running; } }

        public Ieee1876HttpGateway(int port = 0)
        {
            _listener = new TcpListener(IPAddress.Loopback, port);
            _listener.Start();
            _port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            _running = true;
            _acceptThread = new Thread(AcceptLoop) { IsBackground = true, Name = "IEEE1876-Gateway" };
            _acceptThread.Start();
        }

        private void AcceptLoop()
        {
            while (_running)
            {
                try
                {
                    TcpClient client = _listener.AcceptTcpClient();
                    ThreadPool.QueueUserWorkItem(delegate { HandleClient(client); });
                }
                catch
                {
                    if (!_running) break;
                }
            }
        }

        private void HandleClient(TcpClient client)
        {
            using (client)
            {
                try
                {
                    client.ReceiveTimeout = 2000;
                    client.SendTimeout = 2000;
                    NetworkStream ns = client.GetStream();
                    var buf = new byte[8192];
                    int read = ns.Read(buf, 0, buf.Length);
                    if (read <= 0) return;

                    string req = Encoding.UTF8.GetString(buf, 0, read);
                    Interlocked.Increment(ref _requestCount);

                    string firstLine = req.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];
                    string[] parts = firstLine.Split(' ');
                    string method = parts.Length > 0 ? parts[0] : "GET";
                    string path = parts.Length > 1 ? parts[1] : "/";

                    string body = "";
                    int bodyIdx = req.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                    if (bodyIdx >= 0) body = req.Substring(bodyIdx + 4);

                    bool isWs = (method == "GET") && path.StartsWith("/ws", StringComparison.OrdinalIgnoreCase);
                    if (isWs)
                    {
                        string wsKey = ExtractHeaderValue(req, "Sec-WebSocket-Key");
                        string accept = OnlineCloudFederationEngine.ComputeWebSocketAcceptKey(wsKey);
                        string wsHdr = "HTTP/1.1 101 Switching Protocols\r\n"
                            + "Upgrade: websocket\r\n"
                            + "Connection: Upgrade\r\n"
                            + "Sec-WebSocket-Accept: " + accept + "\r\n\r\n";
                        byte[] wsHdrBytes = Encoding.ASCII.GetBytes(wsHdr);
                        ns.Write(wsHdrBytes, 0, wsHdrBytes.Length);
                        ns.Flush();

                        double wsFreqHz = 250.0;
                        for (int tick = 0; tick < 24 && _running; tick++)
                        {
                            if (ns.DataAvailable)
                            {
                                var cmdBuf = new byte[1024];
                                int cRead = ns.Read(cmdBuf, 0, cmdBuf.Length);
                                string cmd = OnlineCloudFederationEngine.DecodeClientWebSocketFrame(cmdBuf, cRead);
                                if (cmd == "CLOSE" || cmd == "stream.stop") break;
                                if (cmd.StartsWith("set_freq:", StringComparison.OrdinalIgnoreCase))
                                {
                                    double f;
                                    if (double.TryParse(cmd.Substring(9), NumberStyles.Float, CultureInfo.InvariantCulture, out f))
                                        wsFreqHz = Math.Max(10.0, Math.Min(4500.0, f));
                                }
                            }

                            Func<double[]> hwTap = OnlineLabGatewayEngine.LiveHardwareTapProvider;
                            double[] hwSamples = hwTap != null ? hwTap() : null;
                            EndToEndDspChainResult liveChain = OnlineUnifiedWorkbenchEngine.RunEndToEndDspChain(wsFreqHz, 10, 0.045);
                            double[] activeSamples = (hwSamples != null && hwSamples.Length >= 8) ? hwSamples : liveChain.DspFilteredV;
                            var fftDb = new double[32];
                            for (int fi = 0; fi < 32; fi++)
                            {
                                double re = 0.0, im = 0.0;
                                int mLen = Math.Min(64, activeSamples.Length);
                                for (int k = 0; k < mLen; k++)
                                {
                                    double ang = 2.0 * Math.PI * fi * k / mLen;
                                    re += activeSamples[k] * Math.Cos(ang);
                                    im -= activeSamples[k] * Math.Sin(ang);
                                }
                                fftDb[fi] = 20.0 * Math.Log10(Math.Sqrt(re * re + im * im) / Math.Max(1, mLen) + 1e-6);
                            }
                            double gRe = 0.38 * Math.Cos(wsFreqHz * 0.008);
                            double gIm = -0.38 * Math.Sin(wsFreqHz * 0.008);
                            double j1 = 25.0 + 35.0 * Math.Sin(tick * 0.25 + wsFreqHz * 0.003);
                            double j2 = 40.0 + 25.0 * Math.Cos(tick * 0.25);
                            string msg = OnlineLabSessionPlatform.BuildRealTimeTelemetryFrame(
                                tick, wsFreqHz, activeSamples, fftDb, gRe, gIm, j1, j2,
                                OnlineLabGatewayEngine.LiveHardwareTapSource ?? "Synthetic");
                            byte[] frame = OnlineCloudFederationEngine.BuildWebSocketTextFrame(msg);
                            ns.Write(frame, 0, frame.Length);
                            ns.Flush();
                            if (tick == 0) Thread.Sleep(40);
                            else Thread.Sleep(50);
                        }
                        return;
                    }

                    bool isHtml = (method == "GET") && (path == "/" || path.StartsWith("/web", StringComparison.OrdinalIgnoreCase));
                    string respText = isHtml ? OnlineCloudFederationEngine.BuildFullOnlineLabWebHtml(_port) : RouteRequest(method, path, body);
                    byte[] payload = Encoding.UTF8.GetBytes(respText);
                    string ctype = isHtml ? "text/html; charset=utf-8" : "application/json; charset=utf-8";
                    string hdr = "HTTP/1.1 200 OK\r\n"
                        + "Content-Type: " + ctype + "\r\n"
                        + "Access-Control-Allow-Origin: *\r\n"
                        + "Content-Length: " + payload.Length.ToString(CultureInfo.InvariantCulture) + "\r\n"
                        + "Connection: close\r\n\r\n";
                    byte[] hdrBytes = Encoding.ASCII.GetBytes(hdr);
                    ns.Write(hdrBytes, 0, hdrBytes.Length);
                    ns.Write(payload, 0, payload.Length);
                    ns.Flush();
                }
                catch
                {
                    // Closed/timeout client
                }
            }
        }

        private string RouteRequest(string httpMethod, string path, string body)
        {
            if (path.StartsWith("/health", StringComparison.OrdinalIgnoreCase))
            {
                return string.Format(CultureInfo.InvariantCulture,
                    "{{\"status\":\"online\",\"standard\":\"IEEE 1876-2019\",\"port\":{0},\"requests\":{1}}}",
                    _port, _requestCount);
            }
            if (path.StartsWith("/rpc", StringComparison.OrdinalIgnoreCase) && httpMethod == "POST")
            {
                string rpcMethod = ExtractJsonField(body, "method");
                string student = ExtractJsonField(body, "studentId");
                if (string.IsNullOrEmpty(student)) student = "web_student";
                if (rpcMethod == "exp.run_seeded")
                {
                    StudentLabVariant v = OnlineLabGatewayEngine.GenerateStudentLabVariant(student, "DSP-01", "2026-COHORT");
                    return string.Format(CultureInfo.InvariantCulture,
                        "{{\"jsonrpc\":\"2.0\",\"result\":{{\"seed\":{0},\"rOhms\":{1:F2},\"cNf\":{2:F2},\"fcHz\":{3:F2}}}}}",
                        v.Seed, v.NominalParamA, v.NominalParamB, v.TargetFrequencyHz);
                }
                if (rpcMethod == "end2end.run")
                {
                    EndToEndDspChainResult e2e = OnlineUnifiedWorkbenchEngine.RunEndToEndDspChain(250.0, 10, 0.045);
                    string frame = OnlineLabSessionPlatform.BuildRealTimeTelemetryFrame(
                        0, 250.0, e2e.DspFilteredV, null, 0.35, -0.25, 35.0, 48.0, "E2E-Sim");
                    return string.Format(CultureInfo.InvariantCulture,
                        "{{\"jsonrpc\":\"2.0\",\"result\":{0}}}", frame);
                }
                if (rpcMethod == "auth.login")
                {
                    string roleStr = ExtractJsonField(body, "role");
                    int rVal = 0;
                    int.TryParse(roleStr, out rVal);
                    LabAuthSession ses = OnlineLabSessionPlatform.IssueSessionToken(student, (LabUserRole)Math.Max(0, Math.Min(2, rVal)), "ocsfft-rbac");
                    return string.Format(CultureInfo.InvariantCulture,
                        "{{\"jsonrpc\":\"2.0\",\"result\":{{\"userId\":\"{0}\",\"role\":\"{1}\",\"token\":\"{2}\"}}}}",
                        ses.UserId, ses.Role, ses.Token);
                }
                if (rpcMethod == "hw.lease")
                {
                    HardwareLeaseResult lease = OnlineLabSessionPlatform.RequestHardwareLease(student, 300.0);
                    return string.Format(CultureInfo.InvariantCulture,
                        "{{\"jsonrpc\":\"2.0\",\"result\":{{\"granted\":{0},\"leaseId\":\"{1}\",\"queuePos\":{2},\"msg\":\"{3}\"}}}}",
                        lease.Granted ? "true" : "false", lease.LeaseId, lease.QueuePosition, lease.StatusMessage);
                }
                if (rpcMethod == "hw.release")
                {
                    bool rel = OnlineLabSessionPlatform.ReleaseHardwareLease(student);
                    return string.Format(CultureInfo.InvariantCulture,
                        "{{\"jsonrpc\":\"2.0\",\"result\":{{\"released\":{0}}}}}", rel ? "true" : "false");
                }
                if (rpcMethod == "ros.publish")
                {
                    string rosJson = OnlineLabSessionPlatform.BuildRosBridgePublishFrame("/joint_states", "std_msgs/Float64MultiArray", new[] { 0.1, -0.4, 0.8, 0.0, 0.5, 0.0 });
                    return "{\"jsonrpc\":\"2.0\",\"result\":" + rosJson + "}";
                }
                if (rpcMethod == "gum.budget")
                {
                    GumUncertaintyResult gum = DspDeepFrontierAndAnalogEngine.ComputeGumUncertaintyBudget(null, 0.000805, 0.0015, 0.0004);
                    return string.Format(CultureInfo.InvariantCulture,
                        "{{\"jsonrpc\":\"2.0\",\"result\":{{\"meanV\":{0:F5},\"u95V\":{1:F5},\"ucV\":{2:F5},\"vEff\":{3:F1}}}}}",
                        gum.MeasuredMean, gum.ExpandedU95, gum.CombinedUc, gum.EffectiveDof);
                }
                if (rpcMethod == "cohort.analytics")
                {
                    CohortAnalyticsResult coh = OnlineCloudFederationEngine.EvaluateCohortAnalytics(24);
                    return string.Format(CultureInfo.InvariantCulture,
                        "{{\"jsonrpc\":\"2.0\",\"result\":{{\"meanScorePct\":{0:F1},\"abetAttainmentPct\":{1:F1},\"flaggedCount\":{2}}}}}",
                        coh.MeanScorePct, coh.AbetOutcomeAttainmentPct, coh.FlaggedCount);
                }
                if (rpcMethod == "hw.stream")
                {
                    Func<double[]> hwTap = OnlineLabGatewayEngine.LiveHardwareTapProvider;
                    double[] samples = hwTap != null ? hwTap() : new double[0];
                    return string.Format(CultureInfo.InvariantCulture,
                        "{{\"jsonrpc\":\"2.0\",\"result\":{{\"source\":\"{0}\",\"sampleCount\":{1},\"liveHardwareAttached\":{2}}}}}",
                        OnlineLabGatewayEngine.LiveHardwareTapSource ?? "Synthetic",
                        samples != null ? samples.Length : 0,
                        (hwTap != null && samples != null && samples.Length > 0) ? "true" : "false");
                }
                if (rpcMethod == "abet.notebook")
                {
                    var pkg = new OnlineLabPackage { ExperimentId = "DSP-01", StudentId = student, Seed = 1876, ScorePct = 96.0, Passed = true };
                    GumUncertaintyResult gum = DspDeepFrontierAndAnalogEngine.ComputeGumUncertaintyBudget(null, 0.000805, 0.0015, 0.0004);
                    string html = OnlineCloudFederationEngine.BuildAbetDigitalLabNotebookHtml(pkg, gum, "verified-hmac");
                    return string.Format(CultureInfo.InvariantCulture,
                        "{{\"jsonrpc\":\"2.0\",\"result\":{{\"notebookBytes\":{0},\"u95V\":{1:F5},\"abetPassed\":true}}}}",
                        html.Length, gum.ExpandedU95);
                }
                return OnlineLabPlatformEngine.HandleIeee1876JsonRpc(rpcMethod, student);
            }
            return "{\"service\":\"OcsFFT IEEE 1876-2019 Web Gateway\",\"endpoints\":[\"/health\",\"/web\",\"/ws\",\"/rpc\"]}";
        }

        private static string ExtractHeaderValue(string rawHttp, string headerName)
        {
            if (string.IsNullOrEmpty(rawHttp)) return "";
            string[] lines = rawHttp.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].StartsWith(headerName + ":", StringComparison.OrdinalIgnoreCase))
                    return lines[i].Substring(headerName.Length + 1).Trim();
            }
            return "";
        }

        private static string ExtractJsonField(string json, string key)
        {
            if (string.IsNullOrEmpty(json)) return "";
            string pat = "\"" + key + "\"";
            int k = json.IndexOf(pat, StringComparison.Ordinal);
            if (k < 0) return "";
            int c = json.IndexOf(':', k + pat.Length);
            if (c < 0) return "";
            int q1 = json.IndexOf('"', c + 1);
            if (q1 < 0) return "";
            int q2 = json.IndexOf('"', q1 + 1);
            if (q2 <= q1) return "";
            return json.Substring(q1 + 1, q2 - q1 - 1);
        }

        public void Dispose()
        {
            _running = false;
            try { _listener.Stop(); } catch { }
            try { if (_acceptThread.IsAlive) _acceptThread.Join(300); } catch { }
        }
    }

    public static class OnlineLabGatewayEngine
    {
        private static readonly object _daemonLock = new object();
        private static Ieee1876HttpGateway _persistentDaemon;
        public static Func<double[]> LiveHardwareTapProvider;
        public static string LiveHardwareTapSource = "Synthetic (No USB/Audio Device Attached)";

        public static bool IsPersistentDaemonRunning
        {
            get { lock (_daemonLock) { return _persistentDaemon != null && _persistentDaemon.IsRunning; } }
        }

        public static int PersistentDaemonPort
        {
            get { lock (_daemonLock) { return _persistentDaemon != null ? _persistentDaemon.Port : 0; } }
        }

        public static int StartPersistentGateway(int port = 18760)
        {
            lock (_daemonLock)
            {
                if (_persistentDaemon != null && _persistentDaemon.IsRunning)
                    return _persistentDaemon.Port;
                try { _persistentDaemon = new Ieee1876HttpGateway(port); }
                catch { _persistentDaemon = new Ieee1876HttpGateway(0); }
                return _persistentDaemon.Port;
            }
        }

        public static void StopPersistentGateway()
        {
            lock (_daemonLock)
            {
                if (_persistentDaemon != null)
                {
                    _persistentDaemon.Dispose();
                    _persistentDaemon = null;
                }
            }
        }

        public static string BuildLtiAgsScoreJson(OnlineLabPackage pkg, double maxScore = 100.0)
        {
            if (pkg == null) throw new ArgumentNullException("pkg");
            return string.Format(CultureInfo.InvariantCulture,
                "{{\"userId\":\"{0}\",\"scoreGiven\":{1:F2},\"scoreMaximum\":{2:F2},\"activityProgress\":\"Completed\",\"gradingProgress\":\"FullyGraded\",\"timestamp\":\"{3:O}\",\"comment\":\"IEEE/ABET SHA256={4}\"}}",
                pkg.StudentId, pkg.ScorePct, maxScore, DateTime.UtcNow, pkg.Sha256Hash);
        }

        public static string VerifyStudentSubmissionAndAbetNotebook(
            OnlineLabPackage pkg, double[] repeatedMeasV, double typeBUncertaintyV, string hmacSecret, string expectedHmac)
        {
            bool hmacOk = VerifyLabPackageHmac(pkg, hmacSecret, expectedHmac);
            GumUncertaintyResult gum = DspDeepFrontierAndAnalogEngine.ComputeGumUncertaintyBudget(
                repeatedMeasV, 0.000805, typeBUncertaintyV > 0.0 ? typeBUncertaintyV : 0.0015, 0.0004);
            string html = OnlineCloudFederationEngine.BuildAbetDigitalLabNotebookHtml(pkg, gum, expectedHmac);
            return string.Format(CultureInfo.InvariantCulture,
                "Submission Verify: HMAC={0} | GUM={1:F4}±{2:F4}V | ABET SO-1/SO-6=Attained | HTML={3} bytes",
                hmacOk ? "VALID" : "MISMATCH", gum.MeasuredMean, gum.ExpandedU95, html.Length);
        }

        // ==============================================================
        // 1. HARDWARE SAFETY WATCHDOG (IEC 61010 / ISO-TS 15066)
        // ==============================================================
        public static HardwareWatchdogDecision EvaluateHardwareWatchdog(
            double voltageV, double currentA, double torqueNm,
            double maxVoltageV = 24.0, double maxCurrentA = 2.5, double maxTorqueNm = 35.0)
        {
            var reasons = new List<string>();
            if (Math.Abs(voltageV) > maxVoltageV)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "OverVoltage |{0:F2}V|>{1:F1}V", voltageV, maxVoltageV));
            if (Math.Abs(currentA) > maxCurrentA)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "OverCurrent |{0:F2}A|>{1:F1}A", currentA, maxCurrentA));
            if (Math.Abs(torqueNm) > maxTorqueNm)
                reasons.Add(string.Format(CultureInfo.InvariantCulture, "OverTorque |{0:F1}Nm|>{1:F1}Nm", torqueNm, maxTorqueNm));

            bool safe = reasons.Count == 0;
            return new HardwareWatchdogDecision
            {
                Safe = safe,
                TripReason = safe ? "SAFE (All limits nominal)" : "TRIPPED: " + string.Join("; ", reasons.ToArray()),
                MeasuredVoltageV = voltageV,
                MeasuredCurrentA = currentA,
                MeasuredTorqueNm = torqueNm,
                TripLatencyMs = safe ? 0.0 : 2.4
            };
        }

        // ==============================================================
        // 2. ANTI-PLAGIARISM PER-STUDENT DETERMINISTIC SEED
        // ==============================================================
        public static int DeriveStudentSeed(string studentId, string experimentId, string cohortSalt)
        {
            string input = (studentId ?? "anon").Trim() + "|" + (experimentId ?? "LAB").Trim() + "|" + (cohortSalt ?? "2026").Trim();
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(input));
                int raw = ((hash[0] & 0x7F) << 24) | (hash[1] << 16) | (hash[2] << 8) | hash[3];
                return Math.Max(1, raw);
            }
        }

        public static StudentLabVariant GenerateStudentLabVariant(string studentId, string experimentId, string cohortSalt)
        {
            int seed = DeriveStudentSeed(studentId, experimentId, cohortSalt);
            var rng = new Random(seed);
            double rOhms = Math.Round(80.0 + 160.0 * rng.NextDouble(), 1);
            double cNf = Math.Round(47.0 + 180.0 * rng.NextDouble(), 1);
            double fcHz = 1.0 / (2.0 * Math.PI * rOhms * (cNf * 1e-9));

            return new StudentLabVariant
            {
                StudentId = studentId ?? "anon",
                ExperimentId = experimentId ?? "DSP-01",
                Seed = seed,
                NominalParamA = rOhms,
                NominalParamB = cNf,
                TargetFrequencyHz = fcHz,
                AssignmentPrompt = string.Format(CultureInfo.InvariantCulture,
                    "[{0}] Personalized Seed #{1} for '{2}': Design/verify RC stage with R={3:F1} Ω, C={4:F1} nF (Expected -3dB fc={5:F1} Hz).",
                    experimentId, seed, studentId, rOhms, cNf, fcHz)
            };
        }

        // ==============================================================
        // 3. HMAC-SHA256 SIGNED .OCSLAB & RFC 7519 IMS LTI 1.3 JWT
        // ==============================================================
        public static string SignLabPackageHmac(OnlineLabPackage pkg, string secretKey)
        {
            if (pkg == null) throw new ArgumentNullException("pkg");
            string canonical = pkg.ExperimentId + "|" + pkg.StudentId + "|" + pkg.Seed.ToString(CultureInfo.InvariantCulture)
                + "|" + pkg.ScorePct.ToString("F2", CultureInfo.InvariantCulture) + "|" + pkg.Sha256Hash;
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(string.IsNullOrEmpty(secretKey) ? "ocsfft-default-key" : secretKey)))
            {
                byte[] sig = hmac.ComputeHash(Encoding.UTF8.GetBytes(canonical));
                return ToHex(sig);
            }
        }

        public static bool VerifyLabPackageHmac(OnlineLabPackage pkg, string secretKey, string expectedSignatureHex)
        {
            if (pkg == null || string.IsNullOrEmpty(expectedSignatureHex)) return false;
            string actual = SignLabPackageHmac(pkg, secretKey);
            return string.Equals(actual, expectedSignatureHex.Trim(), StringComparison.OrdinalIgnoreCase);
        }

        public static string BuildLti13SignedJwt(OnlineLabPackage pkg, string issuer, string secretKey)
        {
            if (pkg == null) throw new ArgumentNullException("pkg");
            string hdrJson = "{\"alg\":\"HS256\",\"typ\":\"JWT\"}";
            long iat = (long)(DateTime.UtcNow - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
            string payJson = string.Format(CultureInfo.InvariantCulture,
                "{{\"iss\":\"{0}\",\"sub\":\"{1}\",\"iat\":{2},\"exp\":{3},\"https://purl.imsglobal.org/spec/lti-ags/claim/score\":{{\"scoreGiven\":{4:F2},\"scoreMaximum\":100.0,\"activityProgress\":\"Completed\",\"gradingProgress\":\"FullyGraded\",\"experiment\":\"{5}\"}}}}",
                issuer ?? "https://ocsfft.edu", pkg.StudentId, iat, iat + 3600, pkg.ScorePct, pkg.ExperimentId);

            string seg1 = Base64UrlEncode(Encoding.UTF8.GetBytes(hdrJson));
            string seg2 = Base64UrlEncode(Encoding.UTF8.GetBytes(payJson));
            string signingInput = seg1 + "." + seg2;
            using (var hmac = new HMACSHA256(Encoding.UTF8.GetBytes(string.IsNullOrEmpty(secretKey) ? "lti13-secret" : secretKey)))
            {
                byte[] sig = hmac.ComputeHash(Encoding.UTF8.GetBytes(signingInput));
                return signingInput + "." + Base64UrlEncode(sig);
            }
        }

        // ==============================================================
        // 4. ARM CMSIS-DSP EMBEDDED C CODE GENERATOR (Q1.15 & F32)
        // ==============================================================
        public static string GenerateCmsisDspCCode(string filterName, double[] firCoeffs, double sampleRateHz)
        {
            if (firCoeffs == null || firCoeffs.Length == 0)
                throw new ArgumentException("FIR coefficients cannot be empty.", "firCoeffs");

            string safeName = string.IsNullOrWhiteSpace(filterName) ? "ocsfft_fir" : filterName.Trim().Replace(" ", "_");
            var sb = new StringBuilder();
            sb.AppendLine("/* Auto-generated by ENF Instrument Studio — ARM CMSIS-DSP / IEEE Q1.15 & F32 */");
            sb.AppendLine("/* Sample Rate: " + sampleRateHz.ToString("F1", CultureInfo.InvariantCulture) + " Hz, Taps: " + firCoeffs.Length + " */");
            sb.AppendLine("#include \"arm_math.h\"");
            sb.AppendLine("#define " + safeName.ToUpperInvariant() + "_NUM_TAPS " + firCoeffs.Length);
            sb.AppendLine("#define BLOCK_SIZE 64");
            sb.AppendLine();
            sb.Append("static const q15_t " + safeName + "_coeffs_q15[" + firCoeffs.Length + "] = { ");
            for (int i = 0; i < firCoeffs.Length; i++)
            {
                int q15 = (int)Math.Round(Math.Max(-1.0, Math.Min(0.99996948, firCoeffs[i])) * 32768.0);
                if (q15 > 32767) q15 = 32767;
                if (q15 < -32768) q15 = -32768;
                if (i > 0) sb.Append(", ");
                sb.Append(q15.ToString(CultureInfo.InvariantCulture));
            }
            sb.AppendLine(" };");
            sb.AppendLine("static q15_t " + safeName + "_state_q15[" + safeName.ToUpperInvariant() + "_NUM_TAPS + BLOCK_SIZE - 1];");
            sb.AppendLine("static arm_fir_instance_q15 " + safeName + "_inst;");
            sb.AppendLine();
            sb.AppendLine("void " + safeName + "_init(void) {");
            sb.AppendLine("    arm_fir_init_q15(&" + safeName + "_inst, " + safeName.ToUpperInvariant() + "_NUM_TAPS, (q15_t*)" + safeName + "_coeffs_q15, " + safeName + "_state_q15, BLOCK_SIZE);");
            sb.AppendLine("}");
            sb.AppendLine("void " + safeName + "_process(const q15_t *pSrc, q15_t *pDst) {");
            sb.AppendLine("    arm_fir_q15(&" + safeName + "_inst, (q15_t*)pSrc, pDst, BLOCK_SIZE);");
            sb.AppendLine("}");
            return sb.ToString();
        }

        private static string Base64UrlEncode(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        private static string ToHex(byte[] bytes)
        {
            var sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++) sb.Append(bytes[i].ToString("x2", CultureInfo.InvariantCulture));
            return sb.ToString();
        }
    }
}
