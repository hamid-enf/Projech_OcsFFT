// =====================================================================
// ENF OcsFFT — Core / Automation / HtmlReport.cs
// ---------------------------------------------------------------------------
// R121 (Epoch 3.3): the standalone HTML report for a test-sequence run
// (and the engine behind the `report` step). Design contract:
//
//   * SELF-CONTAINED — one file, inline CSS, no scripts, no external
//     references: it opens offline in any browser and archives forever;
//   * NO SILENT DATA LOSS — every step appears, including NotRun rows
//     (marked "halted by stop-on-fail") and Error rows (message shown);
//   * ALL counts (banner, chips) are DERIVED from the step rows, never
//     from cached counters — so a mid-run snapshot (a `report` step)
//     shows exactly the state at that point (catch #24's lesson:
//     derive, do not trust the cache);
//   * every user-supplied string (sequence name, labels, details, the
//     build tag) is HTML-escaped by OUR escaper — a sequence named
//     <script>…</script> renders as text, never as code;
//   * product language: English only (R110).
//
// Verdict precedence: Error > Fail > NotRun(=INCOMPLETE) > Pass — an
// error is never dressed up as a plain FAIL, a halted run is never
// dressed up as a PASS.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Automation
{
    /// <summary>Generates the self-contained HTML report for a run.</summary>
    public static class HtmlReport
    {
        /// <summary>Builds the full HTML document for a run (or a run so far).</summary>
        public static string FromRun(SequenceReport run)
        {
            // ---- counts are DERIVED from the rows, never cached ----------
            int total = run.Steps.Count;
            int passCount = 0, failCount = 0, errorCount = 0, notRunCount = 0;
            foreach (SequenceStepResult row in run.Steps)
            {
                if (row.Status == SequenceStatus.Pass) passCount++;
                else if (row.Status == SequenceStatus.Fail) failCount++;
                else if (row.Status == SequenceStatus.Error) errorCount++;
                else notRunCount++;
            }

            string verdict;
            string bannerClass;
            if (errorCount > 0)
            {
                verdict = "ERROR";
                bannerClass = "banner-error";
            }
            else if (failCount > 0)
            {
                verdict = "FAIL";
                bannerClass = "banner-fail";
            }
            else if (notRunCount > 0)
            {
                verdict = "INCOMPLETE";
                bannerClass = "banner-incomplete";
            }
            else
            {
                verdict = "PASS";
                bannerClass = "banner-pass";
            }

            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n");
            sb.Append("<meta charset=\"utf-8\">\n");
            sb.Append("<title>ENF test report — ").Append(Esc(run.Name)).Append("</title>\n");
            sb.Append(Style());
            sb.Append("</head>\n<body>\n");

            sb.Append("<div class=\"banner ").Append(bannerClass).Append("\">")
              .Append(verdict).Append(" — ").Append(Esc(run.Name)).Append("</div>\n");

            sb.Append("<div class=\"meta\">Generated ")
              .Append(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))
              .Append(" UTC · ")
              .Append(run.RateHz.ToString("0.#", CultureInfo.InvariantCulture))
              .Append(" Hz · ")
              .Append(run.Samples.ToString(CultureInfo.InvariantCulture))
              .Append(" samples</div>\n");

            sb.Append("<div class=\"chips\">")
              .Append("<span class=\"chip\">").Append(total).Append(" steps</span>")
              .Append("<span class=\"chip chip-pass\">").Append(passCount).Append(" pass</span>")
              .Append("<span class=\"chip chip-fail\">").Append(failCount).Append(" fail</span>")
              .Append("<span class=\"chip chip-error\">").Append(errorCount).Append(" error</span>")
              .Append("<span class=\"chip chip-notrun\">").Append(notRunCount).Append(" not-run</span>")
              .Append("</div>\n");

            sb.Append("<table>\n<tr><th>#</th><th>Step</th><th>Status</th><th>Detail</th></tr>\n");
            foreach (SequenceStepResult row in run.Steps)
            {
                string statusText = StatusText(row.Status);
                sb.Append("<tr class=\"step\"><td>").Append(row.Index)
                  .Append("</td><td>").Append(Esc(row.Kind)).Append(" — ").Append(Esc(row.Label))
                  .Append("</td><td><span class=\"status status-").Append(statusText)
                  .Append("\">").Append(statusText).Append("</span></td><td>")
                  .Append(Esc(row.Detail)).Append("</td></tr>\n");
            }
            sb.Append("</table>\n");

            if (run.Values.Count > 0)
            {
                sb.Append("<h2>Measured values</h2>\n<table>\n")
                  .Append("<tr><th>Name</th><th>Value</th></tr>\n");
                foreach (KeyValuePair<string, double> entry in run.Values)
                {
                    sb.Append("<tr><td>").Append(Esc(entry.Key))
                      .Append("</td><td>")
                      .Append(entry.Value.ToString("R", CultureInfo.InvariantCulture))
                      .Append("</td></tr>\n");
                }
                sb.Append("</table>\n");
            }

            sb.Append("<div class=\"footer\">ENF Oscilloscope &amp; FFT Platform · ")
              .Append(Esc(BuildInfo.Tag))
              .Append(" · self-contained report — no external resources</div>\n")
              .Append("</body>\n</html>\n");
            return sb.ToString();
        }

        /// <summary>The visible status word (also the CSS class suffix).</summary>
        private static string StatusText(SequenceStatus status)
        {
            switch (status)
            {
                case SequenceStatus.Pass: return "pass";
                case SequenceStatus.Fail: return "fail";
                case SequenceStatus.Error: return "error";
                default: return "not-run";
            }
        }

        /// <summary>
        /// OUR escaper (so the behaviour is exactly documented and mirrored):
        /// &amp; first, then &lt;, &gt; and &quot; — nothing else is touched.
        /// </summary>
        private static string Esc(string text)
        {
            return text.Replace("&", "&amp;")
                       .Replace("<", "&lt;")
                       .Replace(">", "&gt;")
                       .Replace("\"", "&quot;");
        }

        private static string Style()
        {
            return "<style>\n"
                + "body{font-family:Consolas,'Courier New',monospace;font-size:14px;"
                + "color:#1a1a1a;background:#f4f4f4;margin:24px}\n"
                + ".banner{font-size:22px;font-weight:bold;padding:12px 16px;"
                + "border-radius:6px;margin-bottom:12px;display:inline-block}\n"
                + ".banner-pass{background:#d9f2d9;border:2px solid #2e7d32;color:#1b5e20}\n"
                + ".banner-fail{background:#fde0e0;border:2px solid #c62828;color:#b71c1c}\n"
                + ".banner-error{background:#fff0d9;border:2px solid #ef6c00;color:#e65100}\n"
                + ".banner-incomplete{background:#e8eaf6;border:2px solid #3949ab;color:#283593}\n"
                + ".meta{color:#444;margin-bottom:8px}\n"
                + ".chips{margin-bottom:16px}\n"
                + ".chip{display:inline-block;padding:2px 10px;margin-right:6px;"
                + "border:1px solid #999;border-radius:10px;background:#fff}\n"
                + ".chip-pass{border-color:#2e7d32;color:#1b5e20}\n"
                + ".chip-fail{border-color:#c62828;color:#b71c1c}\n"
                + ".chip-error{border-color:#ef6c00;color:#e65100}\n"
                + ".chip-notrun{border-color:#3949ab;color:#283593}\n"
                + "table{border-collapse:collapse;background:#fff;margin-bottom:20px}\n"
                + "th,td{border:1px solid #bbb;padding:5px 10px;text-align:left;"
                + "vertical-align:top}\n"
                + "th{background:#e0e0e0}\n"
                + ".status{display:inline-block;padding:1px 8px;border-radius:8px;"
                + "font-weight:bold}\n"
                + ".status-pass{background:#d9f2d9;color:#1b5e20}\n"
                + ".status-fail{background:#fde0e0;color:#b71c1c}\n"
                + ".status-error{background:#fff0d9;color:#e65100}\n"
                + ".status-not-run{background:#e8eaf6;color:#283593}\n"
                + "h2{font-size:16px;margin:0 0 8px}\n"
                + ".footer{color:#666;font-size:12px;margin-top:24px}\n"
                + "</style>\n";
        }
    }
}
