// =====================================================================
// ENF OcsFFT \u2014 Core / Education / LabReport.cs
// ---------------------------------------------------------------------------
// R146 (E4.4): the GRADED LAB CARD as a self-contained HTML document
// \u2014 the 3.3 report design applied to education (inline CSS, no
// scripts, no external references; opens offline, archives forever).
//   \u00b7 banner  = the score ("SCORED 66.67 %" / "no graded steps");
//   \u00b7 chips   = Pass / Fail / NotAnswered / Info counts, DERIVED
//     from the grade rows (never cached counters);
//   \u00b7 the step table = every step with its verdict and the
//     STUDENT'S answer ("answered: 440 VAR" / "not answered") \u2014
//     the REFERENCE VALUES never print (the player's rule: the expected
//     value is never displayed; grading notes say "of the reference");
//   \u00b7 a failed measurement row carries its hint (feedback AFTER
//     grading \u2014 same policy as the player window);
//   \u00b7 every user string rides the documented escaper
//     (&amp; &lt; &gt; &quot;) \u2014 a student named <script> renders
//     as text, never code.
// Goldens mirrored in Python BEFORE this code (the 40/60 session).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Education
{
    /// <summary>The graded lab card (self-contained HTML).</summary>
    public static class LabReport
    {
        /// <summary>Build the report. The answers must align with the
        /// lab's steps (they carry what the student actually answered;
        /// the grade carries the verdicts).</summary>
        public static string BuildHtml(LabTemplate lab, LabGrade grade,
            IList<LabAnswer> answers, string studentName)
        {
            return BuildHtml(lab, grade, answers, studentName, null);
        }

        /// <summary>LX-04: extended lab card with optional component Verdict
        /// (LX-03), FeatureSet summary (LX-02), wiring SVG, and assistant
        /// warnings (LX-21). Calling without extras keeps legacy output exact.</summary>
        public static string BuildHtml(LabTemplate lab, LabGrade grade,
            IList<LabAnswer> answers, string studentName, LabReportExtras extras)
        {
            if (lab == null) throw new ArgumentNullException("lab");
            if (grade == null) throw new ArgumentNullException("grade");
            if (answers == null) throw new ArgumentNullException("answers");
            if (answers.Count != lab.Steps.Count || grade.Rows.Count != lab.Steps.Count)
            {
                throw new ArgumentException("the answers/grade do not align with "
                    + "the lab's " + lab.Steps.Count + " step(s).");
            }

            string scoreLine = double.IsNaN(grade.PercentScore)
                ? "no graded steps"
                : "Score: " + grade.EarnedPoints.ToString("0.#",
                        CultureInfo.InvariantCulture)
                    + " / " + grade.TotalPoints.ToString("0.#",
                        CultureInfo.InvariantCulture)
                    + " \u00b7 " + grade.PercentScore.ToString("0.##",
                        CultureInfo.InvariantCulture) + " %";
            string bannerText = double.IsNaN(grade.PercentScore)
                ? "LAB CARD \u2014 " + Esc(lab.Name)
                : "SCORED " + grade.PercentScore.ToString("0.##",
                        CultureInfo.InvariantCulture) + " % \u2014 " + Esc(lab.Name);

            var sb = new StringBuilder(4096);
            sb.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n");
            sb.Append("<meta charset=\"utf-8\">\n");
            sb.Append("<title>ENF lab card \u2014 ").Append(Esc(lab.Name))
              .Append("</title>\n");
            sb.Append(Style());
            sb.Append("</head>\n<body>\n");

            sb.Append("<div class=\"banner\">").Append(bannerText).Append("</div>\n");
            sb.Append("<div class=\"meta\">Student: ").Append(Esc(studentName ?? ""))
              .Append(" \u00b7 Generated ")
              .Append(DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm",
                  CultureInfo.InvariantCulture)).Append(" UTC");
            if (extras != null)
            {
                if (!string.IsNullOrWhiteSpace(extras.GateReason))
                    sb.Append(" \u00b7 Gate: ").Append(Esc(extras.GateReason));
                if (extras.SafetyConsent != null)
                {
                    sb.Append(" \u00b7 Safety Consent: ")
                      .Append(extras.SafetyConsent.Accepted ? "Accepted" : "Declined")
                      .Append(" (").Append(extras.SafetyConsent.CheckedItems).Append(" items, operator=")
                      .Append(Esc(extras.SafetyConsent.OperatorName ?? ""))
                      .Append(" @ ").Append(extras.SafetyConsent.TimestampUtc.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))
                      .Append(" UTC)");
                }
            }
            sb.Append("</div>\n");
            sb.Append("<div class=\"chips\">")
              .Append("<span class=\"chip\">").Append(grade.PassCount)
              .Append(" pass</span>")
              .Append("<span class=\"chip chip-fail\">").Append(grade.FailCount)
              .Append(" fail</span>")
              .Append("<span class=\"chip\">").Append(grade.NotAnsweredCount)
              .Append(" not answered</span>")
              .Append("</div>\n");
            sb.Append("<div class=\"score\">").Append(scoreLine).Append("</div>\n");

            sb.Append("<table>\n<tr><th>#</th><th>Step</th><th>Verdict</th>")
              .Append("<th>The student's answer</th></tr>\n");
            for (int i = 0; i < lab.Steps.Count; i++)
            {
                LabStep step = lab.Steps[i];
                LabGradeRow row = grade.Rows[i];
                LabAnswer answer = answers[i];
                string detail;
                if (step.Kind == "instruction")
                {
                    detail = "\u2014";
                }
                else if (step.Kind == "question")
                {
                    if (answer != null && answer.ChoiceIndex.HasValue)
                    {
                        int choice = answer.ChoiceIndex.Value;
                        if (choice < 0 || choice >= step.Choices.Count)
                        {
                            throw new ArgumentException("the answer to step "
                                + (i + 1) + " picks choice " + choice
                                + " outside the " + step.Choices.Count
                                + " offered \u2014 the report refuses to guess.");
                        }
                        detail = "answered: " + Esc(step.Choices[choice]);
                    }
                    else
                    {
                        detail = "not answered";
                    }
                }
                else
                {
                    detail = answer != null && answer.MeasuredValue.HasValue
                        ? "answered: " + answer.MeasuredValue.Value.ToString("0.###",
                              CultureInfo.InvariantCulture)
                          + (string.IsNullOrEmpty(step.Unit) ? "" : " " + Esc(step.Unit))
                        : "not answered";
                    if (row.Verdict == "Fail" && !string.IsNullOrEmpty(step.Hint))
                    {
                        detail += "<br><span class=\"hint\">Hint: "
                            + Esc(step.Hint) + "</span>";
                    }
                }
                sb.Append("<tr><td>").Append(i + 1)
                  .Append("</td><td>").Append(Esc(step.Kind)).Append(" \u2014 ")
                  .Append(Esc(step.Prompt))
                  .Append("</td><td><span class=\"verdict verdict-")
                  .Append(row.Verdict).Append("\">").Append(row.Verdict)
                  .Append("</span></td><td>").Append(detail).Append("</td></tr>\n");
            }
            sb.Append("</table>\n");
            if (extras != null)
            {
                if (extras.ComponentVerdict != null)
                {
                    var v = extras.ComponentVerdict;
                    string statusName = v.Status.ToString();
                    sb.Append("<div class=\"score\">Component Verdict: ")
                      .Append("<span class=\"verdict verdict-").Append(Esc(statusName)).Append("\">")
                      .Append(Esc(statusName)).Append("</span> &middot; ")
                      .Append(Esc(v.Summary ?? "")).Append("</div>\n");
                    if (v.Evidence != null && v.Evidence.Count > 0)
                    {
                        sb.Append("<table>\n<tr><th>Feature</th><th>Measured</th><th>Baseline Median</th><th>Robust Z</th><th>Threshold</th><th>Status</th></tr>\n");
                        for (int i = 0; i < v.Evidence.Count; i++)
                        {
                            var ev = v.Evidence[i];
                            sb.Append("<tr><td>").Append(Esc(ev.Feature))
                              .Append("</td><td>").Append(ev.Value.ToString("0.###", CultureInfo.InvariantCulture))
                              .Append(string.IsNullOrEmpty(ev.Unit) ? "" : " " + Esc(ev.Unit))
                              .Append("</td><td>").Append(ev.BaselineMedian.ToString("0.###", CultureInfo.InvariantCulture))
                              .Append("</td><td>").Append(ev.RobustZ.ToString("0.00", CultureInfo.InvariantCulture))
                              .Append("</td><td>").Append(ev.Threshold.ToString("0.##", CultureInfo.InvariantCulture))
                              .Append("</td><td><span class=\"verdict verdict-").Append(Esc(ev.FeatureStatus.ToString())).Append("\">")
                              .Append(Esc(ev.FeatureStatus.ToString())).Append("</span></td></tr>\n");
                        }
                        sb.Append("</table>\n");
                    }
                }
                if (extras.AssistantWarnings != null && extras.AssistantWarnings.Count > 0)
                {
                    sb.Append("<div class=\"chips\">");
                    for (int i = 0; i < extras.AssistantWarnings.Count; i++)
                    {
                        var w = extras.AssistantWarnings[i];
                        if (w == null) continue;
                        sb.Append("<span class=\"chip\">[").Append(Esc(w.Severity)).Append("] ")
                          .Append(Esc(w.Message)).Append("</span>");
                    }
                    sb.Append("</div>\n");
                }
                if (extras.Wiring != null)
                {
                    sb.Append("<div>").Append(extras.Wiring.ToSvg()).Append("</div>\n");
                }
                if (extras.Features != null && extras.Features.Items != null && extras.Features.Items.Count > 0)
                {
                    sb.Append("<table>\n<tr><th>Extracted Feature</th><th>Value</th><th>Unit</th></tr>\n");
                    for (int i = 0; i < extras.Features.Items.Count; i++)
                    {
                        var fi = extras.Features.Items[i];
                        if (!fi.IsValid) continue;
                        sb.Append("<tr><td>").Append(Esc(fi.Name))
                          .Append("</td><td>").Append(fi.Value.ToString("G6", CultureInfo.InvariantCulture))
                          .Append("</td><td>").Append(Esc(fi.Unit ?? "")).Append("</td></tr>\n");
                    }
                    sb.Append("</table>\n");
                }
            }
            sb.Append("<div class=\"footer\">ENF Instrument Studio \u00b7 ")
              .Append(Esc(BuildInfo.Tag)).Append("</div>\n");
            sb.Append("</body>\n</html>\n");
            return sb.ToString();
        }

        /// <summary>The documented escaper (the 3.3 rules).</summary>
        private static string Esc(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var sb = new StringBuilder(text.Length + 8);
            foreach (char c in text)
            {
                switch (c)
                {
                    case '&': sb.Append("&amp;"); break;
                    case '<': sb.Append("&lt;"); break;
                    case '>': sb.Append("&gt;"); break;
                    case '"': sb.Append("&quot;"); break;
                    default: sb.Append(c); break;
                }
            }
            return sb.ToString();
        }

        private static string Style()
        {
            return "<style>\n"
                + "body{font-family:Consolas,'Courier New',monospace;background:#f4f4f4;"
                + "color:#1a1a1a;margin:16px;}\n"
                + ".banner{background:#1f4e79;color:#fff;padding:10px 14px;"
                + "font-size:18px;font-weight:bold;}\n"
                + ".meta{color:#555;font-size:12px;margin:8px 0;}\n"
                + ".chips{margin:8px 0;}\n"
                + ".chip{display:inline-block;background:#e0e0e0;border-radius:10px;"
                + "padding:2px 10px;margin-right:6px;font-size:12px;}\n"
                + ".chip-fail{background:#b71c1c;color:#fff;}\n"
                + ".score{font-size:16px;font-weight:bold;margin:10px 0;}\n"
                + "table{border-collapse:collapse;width:100%;background:#fff;"
                + "font-size:12.5px;}\n"
                + "th,td{border:1px solid #bbb;padding:5px 8px;text-align:left;"
                + "vertical-align:top;}\n"
                + "th{background:#1f4e79;color:#fff;}\n"
                + ".verdict{font-weight:bold;}\n"
                + ".verdict-Pass{color:#1b5e20;}\n"
                + ".verdict-Suspect{color:#e65100;}\n"
                + ".verdict-Fail{color:#b71c1c;}\n"
                + ".verdict-Unknown{color:#455a64;}\n"
                + ".verdict-NotAnswered{color:#e65100;}\n"
                + ".verdict-Info{color:#555;}\n"
                + ".hint{color:#b71c1c;font-size:11.5px;}\n"
                + ".footer{color:#777;font-size:11px;margin-top:12px;}\n"
                + "</style>\n";
        }
    }
}
