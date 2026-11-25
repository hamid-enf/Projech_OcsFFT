// =====================================================================
// ENF OcsFFT — Core / Education / LabCertificateAf4Engine.cs
// ---------------------------------------------------------------------
// Phase AF4 — Offline International-Standard Metrology Lab Certificate
// Generator (HTML / Markdown) covering IEEE / IEC / ISO / 3GPP / JCGM:
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Education
{
    public static class LabCertificateAf4Engine
    {
        public static string BuildOfflineCertificateHtml(
            string domainName, string studentOrEngineer, string standardRef,
            double measuredMetric, double limitMetric, string unit, bool passed)
        {
            var sb = new StringBuilder();
            sb.AppendLine("<!DOCTYPE html><html><head><meta charset=\"utf-8\"/>");
            sb.AppendLine("<title>ENF Instrument Studio Offline Metrology Lab Certificate</title></head>");
            sb.AppendLine("<body style=\"font-family:Segoe UI,Arial;background:#0e1420;color:#e5eef8;padding:24px;\">");
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "<h2>OcsFFT Offline Digital Lab Metrology Certificate — {0}</h2>\n", domainName ?? "DSP/RF/Robotics");
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "<p><b>Candidate:</b> {0} &nbsp;|&nbsp; <b>Standard:</b> {1}</p>\n",
                string.IsNullOrWhiteSpace(studentOrEngineer) ? "Lab User" : studentOrEngineer,
                string.IsNullOrWhiteSpace(standardRef) ? "IEEE Std 1241 / ISO 9283" : standardRef);
            sb.AppendFormat(CultureInfo.InvariantCulture,
                "<p><b>Measured:</b> {0:F4} {1} &nbsp;|&nbsp; <b>Limit:</b> {2:F4} {1} &nbsp;|&nbsp; <b>Status:</b> <span style=\"color:{3};\">{4}</span></p>\n",
                measuredMetric, unit ?? "", limitMetric, passed ? "#4ade80" : "#f87171", passed ? "PASS" : "FAIL");
            sb.AppendLine("<p><i>Generated 100% offline by ENF Instrument Studio Phase AF4 Engine.</i></p></body></html>");
            return sb.ToString();
        }
    }
}
