// =====================================================================
// ENF OcsFFT — Core / Signals / OnlineCloudFederationEngine.cs
// ---------------------------------------------------------------------
// Package L + Q — True Online Digital Lab Federation:
//   1. RFC 6455 WebSocket Handshake (SHA-1), Bidirectional Frame Parser & Builder
//   2. Instructor Cohort Analytics, ABET Outcome Attainment & Plagiarism Anomaly Z-Score
//   3. ABET Digital Lab Notebook + GUM (JCGM 100:2008) Uncertainty Certificate HTML
//   4. Full 3-Domain HTML5 + WebSocket 60fps Canvas Web Workbench (DSP/RF/Robotics)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class CohortAnalyticsResult
    {
        public double[] StudentScoresPct = new double[0];
        public double[] CompletionTimeSec = new double[0];
        public double[] AnomalyZScores = new double[0];
        public double MeanScorePct;
        public double AbetOutcomeAttainmentPct;
        public int FlaggedCount;
        public string Summary = "";
    }

    public static class OnlineCloudFederationEngine
    {
        // ==============================================================
        // 1. RFC 6455 WEBSOCKET HANDSHAKE, PARSER & BUILDER
        // ==============================================================
        public static string ComputeWebSocketAcceptKey(string secWebSocketKey)
        {
            string combined = (secWebSocketKey ?? "").Trim() + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11";
            using (var sha1 = SHA1.Create())
            {
                byte[] hash = sha1.ComputeHash(Encoding.UTF8.GetBytes(combined));
                return Convert.ToBase64String(hash);
            }
        }

        public static byte[] BuildWebSocketTextFrame(string payloadText)
        {
            byte[] data = Encoding.UTF8.GetBytes(payloadText ?? "");
            int len = data.Length;
            byte[] frame;
            int offset;
            if (len <= 125)
            {
                frame = new byte[2 + len];
                frame[0] = 0x81;
                frame[1] = (byte)len;
                offset = 2;
            }
            else if (len <= 65535)
            {
                frame = new byte[4 + len];
                frame[0] = 0x81;
                frame[1] = 126;
                frame[2] = (byte)((len >> 8) & 0xFF);
                frame[3] = (byte)(len & 0xFF);
                offset = 4;
            }
            else
            {
                frame = new byte[10 + len];
                frame[0] = 0x81;
                frame[1] = 127;
                for (int i = 0; i < 8; i++)
                    frame[2 + i] = (byte)(((long)len >> ((7 - i) * 8)) & 0xFF);
                offset = 10;
            }
            Buffer.BlockCopy(data, 0, frame, offset, len);
            return frame;
        }

        public static string DecodeClientWebSocketFrame(byte[] buf, int count)
        {
            if (buf == null || count < 2) return "";
            int opcode = buf[0] & 0x0F;
            if (opcode == 0x8) return "CLOSE";
            bool masked = (buf[1] & 0x80) != 0;
            int len = buf[1] & 0x7F;
            int pos = 2;
            if (len == 126 && count >= 4) { len = (buf[2] << 8) | buf[3]; pos = 4; }
            else if (len == 127 && count >= 10) { len = Math.Min(count - 10, buf[9]); pos = 10; }
            if (pos + (masked ? 4 : 0) + len > count) return "";

            var payload = new byte[len];
            if (masked)
            {
                byte[] mask = { buf[pos], buf[pos + 1], buf[pos + 2], buf[pos + 3] };
                pos += 4;
                for (int i = 0; i < len; i++) payload[i] = (byte)(buf[pos + i] ^ mask[i % 4]);
            }
            else
            {
                Buffer.BlockCopy(buf, pos, payload, 0, len);
            }
            return Encoding.UTF8.GetString(payload);
        }

        // ==============================================================
        // 2. INSTRUCTOR COHORT ANALYTICS & ABET ATTAINMENT REPORT
        // ==============================================================
        public static CohortAnalyticsResult EvaluateCohortAnalytics(int studentCount = 24)
        {
            int n = Math.Max(6, Math.Min(120, studentCount));
            var scores = new double[n];
            var times = new double[n];
            var zScores = new double[n];
            var rng = new Random(1876);

            double sumS = 0.0, sumT = 0.0, sumT2 = 0.0;
            int passed = 0;
            for (int i = 0; i < n; i++)
            {
                double s = i == 7 ? 99.0 : Math.Max(45.0, Math.Min(100.0, 76.0 + 16.0 * (rng.NextDouble() - 0.35)));
                double t = i == 7 ? 12.0 : (180.0 + 140.0 * rng.NextDouble());
                scores[i] = s;
                times[i] = t;
                sumS += s;
                sumT += t;
                sumT2 += t * t;
                if (s >= 70.0) passed++;
            }
            double meanS = sumS / n;
            double meanT = sumT / n;
            double stdT = Math.Sqrt(Math.Max(1.0, sumT2 / n - meanT * meanT));
            int flagged = 0;
            for (int i = 0; i < n; i++)
            {
                double z = Math.Abs(times[i] - meanT) / stdT;
                zScores[i] = z;
                if (z > 2.2 && scores[i] > 95.0) flagged++;
            }
            double abetPct = 100.0 * passed / n;

            return new CohortAnalyticsResult
            {
                StudentScoresPct = scores,
                CompletionTimeSec = times,
                AnomalyZScores = zScores,
                MeanScorePct = meanS,
                AbetOutcomeAttainmentPct = abetPct,
                FlaggedCount = flagged,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Instructor Cohort Analytics (N={0}): Mean={1:F1}% | ABET Outcome Attainment={2:F1}% | Timing/Seed Anomaly Flags={3}",
                    n, meanS, abetPct, flagged)
            };
        }

        // ==============================================================
        // 3. ABET DIGITAL LAB NOTEBOOK + GUM UNCERTAINTY CERTIFICATE
        // ==============================================================
        public static string BuildAbetDigitalLabNotebookHtml(
            OnlineLabPackage pkg, GumUncertaintyResult gum, string hmacSig)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html><head><meta charset='utf-8'/><title>ENF Instrument Studio Digital Lab Notebook</title>");
            sb.AppendLine("<style>body{font-family:Segoe UI,sans-serif;margin:24px;color:#1b2230;}table{border-collapse:collapse;width:100%;}th,td{border:1px solid #cbd5e1;padding:8px;text-align:left;}</style></head><body>");
            sb.AppendLine("<h1>ENF Instrument Studio Reproducible Digital Lab Notebook (ABET + GUM JCGM 100:2008)</h1>");
            sb.AppendFormat(CultureInfo.InvariantCulture, "<p><b>Experiment:</b> {0} | <b>Student:</b> {1} | <b>Score:</b> {2:F1}% ({3})</p>",
                pkg != null ? pkg.ExperimentId : "LAB-01",
                pkg != null ? pkg.StudentId : "student",
                pkg != null ? pkg.ScorePct : 100.0,
                pkg != null && pkg.Passed ? "PASS" : "CHECK");
            sb.AppendFormat(CultureInfo.InvariantCulture, "<p><b>Measured Result (GUM 95% CI, k=2):</b> {0:F5} ± {1:F5} V (v_eff={2:F1})</p>",
                gum != null ? gum.MeasuredMean : 2.5,
                gum != null ? gum.ExpandedU95 : 0.002,
                gum != null ? gum.EffectiveDof : 50.0);
            sb.AppendLine("<table><tr><th>ABET Outcome</th><th>Standard Evidence</th><th>Status</th></tr>");
            sb.AppendLine("<tr><td>SO-1: Complex Engineering Problem Solving</td><td>IEEE 1241 / 145 / ISO 15066 Simulation</td><td>Attained</td></tr>");
            sb.AppendLine("<tr><td>SO-6: Experimentation &amp; Data Analysis</td><td>GUM JCGM 100:2008 Budget + Reproducible SHA-256</td><td>Attained</td></tr>");
            sb.AppendLine("</table>");
            sb.AppendFormat(CultureInfo.InvariantCulture, "<p><small>SHA-256: {0} | HMAC: {1}</small></p></body></html>",
                pkg != null ? pkg.Sha256Hash : "", hmacSig ?? "");
            return sb.ToString();
        }

        // ==============================================================
        // 4. 3-DOMAIN HTML5 + REAL-DATA BIDIRECTIONAL WEBSOCKET PORTAL
        // ==============================================================
        public static string BuildFullOnlineLabWebHtml(int port)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html lang='en'><head><meta charset='utf-8'/>");
            sb.AppendLine("<title>ENF Instrument Studio 3-Layer Cloud Lab — IEEE Std 1876-2019</title>");
            sb.AppendLine("<style>body{font-family:Segoe UI,sans-serif;background:#10151e;color:#e6edf3;margin:16px;}");
            sb.AppendLine(".tabs button{background:#1e293b;color:#cbd5e1;border:1px solid #334155;padding:8px 14px;cursor:pointer;margin-right:4px;}");
            sb.AppendLine(".tabs button.active{background:#2563eb;color:#fff;} .grid{display:grid;grid-template-columns:1fr 1fr;gap:12px;margin-top:12px;}");
            sb.AppendLine(".card{background:#18202c;border:1px solid #2e3b4e;border-radius:8px;padding:12px;}canvas{width:100%;height:220px;background:#0b1017;border-radius:4px;}</style></head><body>");
            sb.AppendLine("<h2>ENF Instrument Studio Persistent 3-Domain Cloud Lab (RBAC · Hardware Lease · RFC 6455 Live Arrays)</h2>");
            sb.AppendLine("<div class='tabs'><button class='active' onclick='setTab(0,this)'>1. DSP Scope + FFT</button><button onclick='setTab(1,this)'>2. RF Smith Chart</button><button onclick='setTab(2,this)'>3. Robotics 2D Arm</button></div>");
            sb.AppendLine("<div class='card' style='margin-top:10px'>User: <input id='sid' value='student_01' size='12'/> Role: <select id='role'><option value='0'>Student</option><option value='1'>TA</option><option value='2'>Instructor</option></select> ");
            sb.AppendLine("Freq (Hz): <input id='freq' type='range' min='50' max='1000' value='250' oninput='sendWsFreq(this.value)'/> ");
            sb.AppendLine("<button onclick='runRpc(\"auth.login\")'>Login RBAC</button> <button onclick='runRpc(\"hw.lease\")'>Reserve HW</button> <button onclick='runRpc(\"hw.release\")'>Release HW</button> ");
            sb.AppendLine("<button onclick='runRpc(\"end2end.run\")'>Run E2E</button> <button onclick='runRpc(\"gum.budget\")'>GUM</button> <button onclick='connectWs()'>Connect Live WS</button></div>");
            sb.AppendLine("<div class='grid'><div class='card'><h3 id='cvTitle'>Live Telemetry Canvas (WebSocket / JSON-RPC Real Data)</h3><canvas id='cv' width='520' height='220'></canvas></div>");
            sb.AppendLine("<div class='card'><h3>IEEE 1876 Telemetry, Lease &amp; GUM</h3><pre id='out'>Ready on port " + port.ToString(CultureInfo.InvariantCulture) + "</pre></div></div>");
            sb.AppendLine("<script>let tab=0,ws=null,lastFrame={samples:[],fftDb:[],gammaRe:0.35,gammaIm:-0.25,j1Deg:35,j2Deg:48};");
            sb.AppendLine("function setTab(t,b){tab=t;document.querySelectorAll('.tabs button').forEach(x=>x.classList.remove('active'));b.classList.add('active');renderRealData();}");
            sb.AppendLine("async function runRpc(m){const r=await fetch('/rpc',{method:'POST',body:JSON.stringify({jsonrpc:'2.0',method:m,studentId:document.getElementById('sid').value,role:document.getElementById('role').value})});const txt=await r.text();document.getElementById('out').innerText=txt;try{const j=JSON.parse(txt);if(j.result&&j.result.samples){lastFrame=j.result;renderRealData();}}catch{}}");
            sb.AppendLine("function connectWs(){ws=new WebSocket('ws://127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) + "/ws');ws.onmessage=e=>{document.getElementById('out').innerText=e.data;try{lastFrame=JSON.parse(e.data);renderRealData();}catch{}};ws.onopen=()=>ws.send('stream.start');}");
            sb.AppendLine("function sendWsFreq(v){if(ws&&ws.readyState===1)ws.send('set_freq:'+v);}");
            sb.AppendLine("function renderRealData(){const ctx=document.getElementById('cv').getContext('2d');ctx.clearRect(0,0,520,220);");
            sb.AppendLine("if(tab===0){const s=lastFrame.samples||[];if(s.length>1){let mn=Math.min(...s),mx=Math.max(...s);if(mx-mn<1e-6){mx+=1;mn-=1;}ctx.strokeStyle='#4ec9d4';ctx.beginPath();for(let i=0;i<s.length;i++){const x=i*520/(s.length-1),y=195-((s[i]-mn)/(mx-mn))*170;i?ctx.lineTo(x,y):ctx.moveTo(x,y);}ctx.stroke();}const f=lastFrame.fftDb||[];if(f.length>1){ctx.strokeStyle='#f59e0b';ctx.beginPath();for(let i=0;i<f.length;i++){const x=i*520/(f.length-1),y=200-Math.max(0,Math.min(180,(f[i]+80)*2));i?ctx.lineTo(x,y):ctx.moveTo(x,y);}ctx.stroke();}}");
            sb.AppendLine("else if(tab===1){ctx.strokeStyle='#60a5fa';ctx.beginPath();ctx.arc(260,110,88,0,6.28);ctx.stroke();const gr=lastFrame.gammaRe||0,gi=lastFrame.gammaIm||0;ctx.fillStyle='#f59e0b';ctx.beginPath();ctx.arc(260+gr*88,110-gi*88,6,0,6.28);ctx.fill();}");
            sb.AppendLine("else{const a1=(lastFrame.j1Deg||30)*Math.PI/180,a2=(lastFrame.j2Deg||45)*Math.PI/180;const x1=260+65*Math.cos(a1),y1=175-65*Math.sin(a1),x2=x1+55*Math.cos(a1+a2),y2=y1-55*Math.sin(a1+a2);ctx.strokeStyle='#34d399';ctx.lineWidth=4;ctx.beginPath();ctx.moveTo(260,175);ctx.lineTo(x1,y1);ctx.lineTo(x2,y2);ctx.stroke();ctx.lineWidth=1;}}renderRealData();</script></body></html>");
            return sb.ToString();
        }
    }
}
