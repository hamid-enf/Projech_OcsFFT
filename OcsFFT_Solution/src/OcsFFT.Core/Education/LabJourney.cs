// =====================================================================
// ENF OcsFFT — Core / Education / LabJourney.cs
// ---------------------------------------------------------------------
// R691 — the STUDENT JOURNEY that ends in a report a teacher can defend.
//
// What already existed (and is not duplicated here):
//   · LabTemplate / LabStep / LabGrader  — the lab's steps and verdicts
//   · LabReport.BuildHtml                — the grade card as offline HTML
//   · RfMeasurementRecord                — provenance and GUM uncertainty
//
// What did NOT exist: nothing connected them. A student could answer
// steps and get a score, or take a measurement and get a record, but no
// object said "this answer came from THIS measurement, taken under THESE
// conditions, with THIS uncertainty, and here is the evidence".
//
// That gap is not cosmetic. A lab report that prints a number without
// saying where it came from is a claim, not a measurement; the whole
// point of RfMeasurementRecord's header is that "S21 = -3.02 dB" is not
// a measurement until it says with what. A student report has the same
// obligation, and it fails the same way when it is missing.
//
// SO THE RULE OF THIS FILE IS ONE RULE: AN ANSWER IS EITHER EVIDENCED OR
// IT IS NOT, AND THE REPORT SAYS WHICH. It never upgrades an unevidenced
// answer, never prints an uncertainty it was not given, and never lets a
// synthetic data source look like hardware.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core.Education
{
    /// <summary>Where a student's number came from. Ordered from strongest
    /// evidence to weakest, and the order is used by <see cref="LabEvidence"/>
    /// when it reports the weakest link in a report.</summary>
    public enum LabEvidenceSource
    {
        /// <summary>A calibrated instrument measured it just now.</summary>
        Measured = 0,
        /// <summary>A previously saved measurement file (Touchstone, CSV).</summary>
        Imported = 1,
        /// <summary>A simulation the student ran; real arithmetic on an
        /// idealised model. Honest, but not a measurement.</summary>
        Simulated = 2,
        /// <summary>Typed in from a textbook, a datasheet, or a classmate.</summary>
        Declared = 3,
        /// <summary>No source was recorded at all.</summary>
        Unknown = 4
    }

    /// <summary>One student answer plus everything needed to defend it.</summary>
    public sealed class LabEvidencedAnswer
    {
        /// <summary>Which step of the lab this answers (0-based).</summary>
        public int StepIndex;
        /// <summary>The answer itself, in the step's own unit or as a choice index.</summary>
        public LabAnswer Answer = new LabAnswer();

        public LabEvidenceSource Source = LabEvidenceSource.Unknown;

        /// <summary>The measurement record behind the answer, when there is one.
        /// Null is allowed and means "no record" — which the report prints as
        /// such rather than filling in zeros.</summary>
        public RfMeasurementRecord Record;

        /// <summary>What the student says they did, in their own words. The
        /// teacher reads this before the number.</summary>
        public string Method = "";

        /// <summary>Free-text note: a difficulty, an anomaly, a suspicion.
        /// Deliberately kept unparsed — a student's own description of what
        /// went wrong is data, and summarising it away loses the only part a
        /// teacher can act on.</summary>
        public string Observation = "";

        public bool HasRecord { get { return Record != null; } }
    }

    /// <summary>The journey: an ordered set of evidenced answers against a lab.</summary>
    public sealed class LabJourney
    {
        public LabTemplate Lab;
        public string StudentName = "";
        /// <summary>When the journey was started/closed. Free strings: this is
        /// not a scheduling system and pretending to parse dates would add a
        /// failure mode without adding a fact.</summary>
        public string StartedAt = "";
        public string ClosedAt = "";

        public List<LabEvidencedAnswer> Answers = new List<LabEvidencedAnswer>();

        /// <summary>The student's overall conclusion, in their words. Empty is
        /// allowed and is reported as missing rather than hidden.</summary>
        public string Conclusion = "";
    }

    /// <summary>One row of the evidence audit.</summary>
    public sealed class LabEvidenceRow
    {
        public int StepIndex;
        /// <summary>The step's prompt, trimmed for a table cell.</summary>
        public string Prompt = "";
        /// <summary>"measured" | "imported" | "simulated" | "declared" | "unknown".</summary>
        public string Source = "unknown";
        public bool HasRecord;
        public bool HasUncertainty;
        /// <summary>The verdict this answer earned, or "NotAnswered".</summary>
        public string Verdict = "NotAnswered";
        /// <summary>True when a graded step carries no evidence strong enough to
        /// support it. The report fails the journey on these.</summary>
        public bool UnderEvidenced;
        /// <summary>A sentence saying what is wrong, or "".</summary>
        public string Note = "";
    }

    /// <summary>The result of auditing a journey. Everything here is DERIVED —
    /// there are no counters to drift out of step with the rows.</summary>
    public sealed class LabEvidenceAudit
    {
        public List<LabEvidenceRow> Rows = new List<LabEvidenceRow>();

        /// <summary>Count of graded answers backed by Measured source AND a record.</summary>
        public int EvidencedCount;
        /// <summary>Count of graded answers whose evidence is too weak for their points.</summary>
        public int UnderEvidencedCount;
        /// <summary>Count of graded answers left unanswered.</summary>
        public int UnansweredCount;
        /// <summary>Steps that carry no points, so no evidence can be owed for
        /// them (instructions, observations). Counted so that the report's
        /// arithmetic is a true partition: evidenced + under-evidenced +
        /// unanswered + ungraded == every step in the lab. Without this, a
        /// skipped instruction is counted nowhere and the report says "1 of 2"
        /// about a three-step lab.</summary>
        public int UngradedCount;
        /// <summary>Steps where the student got graded credit but the evidence
        /// does not support it. A non-empty list BLOCKS the report from claiming
        /// to be a completed lab.</summary>
        public List<int> BlockedSteps = new List<int>();

        /// <summary>The weakest source present anywhere in the journey.</summary>
        public string WeakestSource = "none";
        /// <summary>A plain sentence a teacher can read first.</summary>
        public string Summary = "";
    }

    public static class LabJourneyEngine
    {
        /// <summary>
        /// Audit a journey against the lab it claims to answer.
        ///
        /// <para>The rule: a step worth points is EVIDENCED when its source is
        /// Measured or Imported <b>and</b> it carries a record. Simulated work
        /// is legitimate and the report says so, but it cannot carry graded
        /// credit as if it were measured — that is the single most common way a
        /// student report becomes untrue without anyone lying.</para>
        /// </summary>
        public static LabEvidenceAudit Audit(LabJourney journey)
        {
            if (journey == null) throw new ArgumentNullException("journey");
            if (journey.Lab == null)
                throw new ArgumentException("the journey has no lab to audit against.");
            journey.Lab.Validate();

            int stepCount = journey.Lab.Steps.Count;
            var byStep = new LabEvidencedAnswer[stepCount];
            for (int i = 0; i < journey.Answers.Count; i++)
            {
                LabEvidencedAnswer a = journey.Answers[i];
                if (a == null) continue;
                if (a.StepIndex < 0 || a.StepIndex >= stepCount)
                    throw new ArgumentException("answer for step " + a.StepIndex
                        + " but the lab has " + stepCount + " step(s).");
                if (byStep[a.StepIndex] != null)
                    throw new ArgumentException("two answers for step " + a.StepIndex
                        + "; a step is answered once, or not at all.");
                byStep[a.StepIndex] = a;
            }

            // Grade through the EXISTING grader rather than re-deriving verdicts:
            // two implementations of the same rule is two answers waiting to
            // disagree.
            var graded = new List<LabAnswer>();
            for (int i = 0; i < stepCount; i++)
                graded.Add(byStep[i] == null ? null : byStep[i].Answer);
            LabGrade grade = LabGrader.Grade(journey.Lab, graded);

            var audit = new LabEvidenceAudit();
            int weakestRank = -1;
            string weakestName = "none";
            var notes = new List<string>();

            for (int i = 0; i < stepCount; i++)
            {
                LabStep step = journey.Lab.Steps[i];
                LabEvidencedAnswer a = byStep[i];
                LabGradeRow verdict = grade.Rows[i];

                var row = new LabEvidenceRow
                {
                    StepIndex = i,
                    Prompt = Shorten(step.Prompt, 70),
                    Source = (a == null ? LabEvidenceSource.Unknown : a.Source).ToString().ToLowerInvariant(),
                    HasRecord = a != null && a.HasRecord,
                    // The property on the record is UncertaintyUndeclared (true when the
                // caller supplied no terms). Reading it the other way round would
                // mark every honestly-declared record as undeclared -- so this
                // wraps the existing name rather than inventing a second one.
                HasUncertainty = a != null && a.Record != null && !a.Record.UncertaintyUndeclared,
                    Verdict = verdict.Verdict
                };

                // The enum's declared order IS the ranking (Measured = 0 ...
                // Unknown = 4), so a cast is the whole computation. An earlier
                // version restated the order in a ternary as well, which is two
                // places for one fact to live and therefore one place for it to
                // become wrong.
                //
                // Unanswered steps are SKIPPED here: "the student did not answer"
                // is not a statement about the quality of evidence, and folding
                // it in reported "weakest source: unknown" for a journey whose
                // every ANSWERED step was measured. The unanswered count is
                // reported separately, where it belongs.
                if (a != null)
                {
                    int rank = (int)a.Source;
                    if (rank > weakestRank) { weakestRank = rank; weakestName = row.Source; }
                }

                // Is this step graded at all? An Info step carries no points and
                // therefore needs no evidence to support a claim of nothing.
                bool gradedStep = step.Points > 0.0;

                if (verdict.Verdict == "NotAnswered")
                {
                    audit.UnansweredCount++;
                    if (gradedStep) row.UnderEvidenced = false;  // nothing was claimed, so nothing is misrepresented
                    row.Note = "no answer given";
                }
                else if (gradedStep)
                {
                    bool strong = a != null && a.HasRecord
                        && (a.Source == LabEvidenceSource.Measured
                            || a.Source == LabEvidenceSource.Imported);
                    if (strong && verdict.Verdict == "Pass")
                    {
                        audit.EvidencedCount++;
                    }
                    else if (strong && verdict.Verdict == "Fail")
                    {
                        // A wrong answer with good evidence is a RESULT, not a
                        // failure of honesty. It is counted as evidenced so the
                        // report can say "measured, and it does not match".
                        audit.EvidencedCount++;
                        row.Note = "measured, and the value does not match the reference";
                    }
                    else
                    {
                        row.UnderEvidenced = true;
                        audit.UnderEvidencedCount++;
                        audit.BlockedSteps.Add(i);
                        if (a == null) row.Note = "answered without a record";
                        else if (a.Source == LabEvidenceSource.Simulated)
                            row.Note = "SIMULATED \u2014 real arithmetic on an idealised model, not a measurement";
                        else if (a.Source == LabEvidenceSource.Declared)
                            row.Note = "DECLARED \u2014 typed in from outside; no measurement backs this";
                        else if (a.Source == LabEvidenceSource.Unknown)
                            row.Note = "no source recorded";
                        else row.Note = "source " + row.Source + " carries no measurement record";
                    }
                }
                else
                {
                    row.Note = "information step (no points)";
                }

                // R695: count the steps that owe no evidence. Without this the
                // audit's three counters did not partition the lab: a skipped
                // instruction matched neither "NotAnswered" (the grader calls
                // it "Info") nor the graded branch, so it was counted NOWHERE
                // and the summary said "1 of 2 step(s)" about a three-step lab.
                if (!gradedStep) audit.UngradedCount++;

                audit.Rows.Add(row);
            }

            audit.WeakestSource = weakestName;

            var parts = new List<string>();
            // R695: the denominator is the GRADED steps -- the ones that can owe
            // evidence. An instruction owes none, so folding it in would drag the
            // fraction down for a step no measurement could ever support.
            int gradedTotal = audit.EvidencedCount + audit.UnderEvidencedCount + audit.UnansweredCount;
            parts.Add(audit.EvidencedCount + " of " + gradedTotal
                + " graded step(s) carry measurement evidence");
            if (audit.UngradedCount > 0)
                parts.Add(audit.UngradedCount + " ungraded step(s) owe no evidence");
            if (audit.UnderEvidencedCount > 0)
                parts.Add(audit.UnderEvidencedCount
                    + " claim(s) rest on simulated, declared, or missing evidence");
            if (audit.UnansweredCount > 0)
                parts.Add(audit.UnansweredCount + " unanswered");
            if (journey.Answers.Count == 0)
                parts.Add("the journey has no answers at all");
            audit.Summary = string.Join("; ", parts.ToArray()) + ".";

            notes.Clear();
            return audit;
        }

        /// <summary>
        /// True when the journey is complete enough to hand in: every graded
        /// step has an answer, and no graded answer is under-evidenced.
        ///
        /// <para>Deliberately separate from the score. A student can score 100 %
        /// on simulated data and still not have done the lab this report claims
        /// to describe — conflating those two facts is how a lab report becomes
        /// a fiction with a good grade attached.</para>
        /// </summary>
        public static bool IsHandInReady(LabJourney journey, LabEvidenceAudit audit)
        {
            if (journey == null || audit == null) return false;
            return audit.BlockedSteps.Count == 0 && audit.UnansweredCount == 0;
        }

        /// <summary>
        /// The report's own front matter: what this document is, who it is for,
        /// and — first — what it does NOT claim. Written as plain sentences
        /// because the reader is a person under time pressure.
        /// </summary>
        public static string BuildCoverNote(LabJourney journey, LabEvidenceAudit audit)
        {
            if (journey == null) throw new ArgumentNullException("journey");
            if (audit == null) throw new ArgumentNullException("audit");

            var sb = new StringBuilder();
            sb.AppendLine("LAB JOURNEY \u2014 " + (journey.Lab == null ? "(no lab)" : journey.Lab.Name));
            if (!string.IsNullOrWhiteSpace(journey.StudentName))
                sb.AppendLine("Student: " + journey.StudentName);
            if (!string.IsNullOrWhiteSpace(journey.StartedAt) || !string.IsNullOrWhiteSpace(journey.ClosedAt))
                sb.AppendLine("Sessions: " + journey.StartedAt + " \u2192 " + journey.ClosedAt);
            sb.AppendLine();
            sb.AppendLine(audit.Summary);
            sb.AppendLine();

            bool ready = IsHandInReady(journey, audit);
            if (ready)
            {
                sb.AppendLine("STATUS: complete. Every graded step is answered and each one carries "
                    + "measurement evidence.");
            }
            else
            {
                sb.AppendLine("STATUS: NOT complete \u2014 do not present this as a finished lab.");
                for (int i = 0; i < audit.BlockedSteps.Count; i++)
                    sb.AppendLine("  \u00b7 step " + (audit.BlockedSteps[i] + 1) + " " + audit.Rows[audit.BlockedSteps[i]].Prompt
                        + "  \u2014 " + audit.Rows[audit.BlockedSteps[i]].Note);
                if (audit.UnansweredCount > 0)
                    sb.AppendLine("  \u00b7 " + audit.UnansweredCount + " step(s) have no answer");
            }
            sb.AppendLine();

            // The "does not claim" block. Saying what a document cannot support
            // is the cheapest form of honesty and the first thing a reader needs.
            sb.AppendLine("WHAT THIS DOCUMENT DOES NOT CLAIM:");
            if (audit.UnderEvidencedCount > 0)
                sb.AppendLine("  \u00b7 not every number was measured \u2014 see the evidence column");
            if (string.IsNullOrWhiteSpace(journey.Conclusion))
                sb.AppendLine("  \u00b7 the student wrote no conclusion");
            sb.Append("  \u00b7 it is not a calibration certificate: no accredited procedure, "
                + "no traceability statement, and no claim of conformance.");
            return sb.ToString();
        }

        /// <summary>
        /// The journey as a self-contained HTML document: the same offline,
        /// no-script, no-external-reference shape as LabReport, because a lab
        /// report that needs the internet to open is not an archive.
        ///
        /// <para>The table's EVIDENCE column is the point of this document. A
        /// teacher reading a score cannot tell a measured 100 % from a
        /// simulated one; a column that says "measured" or "SIMULATED — real
        /// arithmetic on an idealised model, not a measurement" makes that
        /// distinction impossible to miss.</para>
        /// </summary>
        public static string BuildHtml(LabJourney journey)
        {
            if (journey == null) throw new ArgumentNullException("journey");
            LabEvidenceAudit audit = Audit(journey);
            LabGrade grade = GradeOf(journey);
            bool ready = IsHandInReady(journey, audit);

            var sb = new StringBuilder(8192);
            sb.Append("<!DOCTYPE html>\n<html lang=\"en\">\n<head>\n<meta charset=\"utf-8\"/>\n");
            sb.Append("<title>Lab journey \u2014 ").Append(Esc(journey.Lab.Name)).Append("</title>\n");
            // Inline CSS only: no <link>, no <script>, no font fetch. The card
            // must render identically on a machine with no network.
            sb.Append("<style>");
            sb.Append("body{font-family:Segoe UI,Arial,sans-serif;margin:28px;color:#1b1b1b;background:#fff}");
            sb.Append("h1{font-size:20px;margin:0 0 4px 0} .sub{color:#666;font-size:12.5px;margin-bottom:18px}");
            sb.Append("table{border-collapse:collapse;width:100%;font-size:12.5px}");
            sb.Append("th,td{border:1px solid #ddd;padding:6px 8px;text-align:left;vertical-align:top}");
            sb.Append("th{background:#f4f4f6;font-weight:600}");
            sb.Append(".ok{color:#12651f} .bad{color:#a1111b;font-weight:600} .warn{color:#8a5600}");
            sb.Append(".banner{padding:10px 12px;border-radius:4px;margin:14px 0;font-size:13.5px}");
            sb.Append(".pass{background:#eaf6ec;border:1px solid #b7dfbe}");
            sb.Append(".fail{background:#fdecec;border:1px solid #f0bcbc}");
            sb.Append(".mono{font-family:Consolas,monospace;font-size:12px}");
            sb.Append("ul.claims{margin:8px 0 0 0;padding-left:18px;font-size:12.5px;color:#333}");
            sb.Append("</style>\n</head>\n<body>\n");

            sb.Append("<h1>").Append(Esc(journey.Lab.Name)).Append("</h1>\n");
            sb.Append("<div class=\"sub\">");
            if (!string.IsNullOrWhiteSpace(journey.StudentName))
                sb.Append(Esc(journey.StudentName)).Append(" \u00b7 ");
            sb.Append(Esc(journey.StartedAt)).Append(" \u2192 ").Append(Esc(journey.ClosedAt));
            sb.Append("</div>\n");

            // The banner states the STATUS, not the score: a score says how well
            // the answers matched, the status says whether the document is
            // supported by evidence. They are different questions.
            sb.Append("<div class=\"banner ").Append(ready ? "pass" : "fail").Append("\">");
            sb.Append(ready
                ? "<b>COMPLETE</b> \u2014 every graded step is answered and carries measurement evidence."
                : "<b>NOT COMPLETE</b> \u2014 this document must not be presented as a finished lab.");
            sb.Append("</div>\n");

            sb.Append("<p class=\"sub\"><b>").Append(Esc(audit.Summary)).Append("</b>");
            if (!double.IsNaN(grade.PercentScore))
                sb.Append(" Score: ").Append(grade.EarnedPoints.ToString("0.#", CultureInfo.InvariantCulture))
                  .Append(" / ").Append(grade.TotalPoints.ToString("0.#", CultureInfo.InvariantCulture))
                  .Append(" \u00b7 ").Append(grade.PercentScore.ToString("0.##", CultureInfo.InvariantCulture)).Append(" %.");
            sb.Append("</p>\n");

            sb.Append("<table>\n<tr><th style=\"width:28px\">#</th><th>Step</th>");
            sb.Append("<th style=\"width:82px\">Verdict</th><th style=\"width:96px\">Evidence</th>");
            sb.Append("<th>What the evidence is, and what it is not</th></tr>\n");
            for (int i = 0; i < audit.Rows.Count; i++)
            {
                LabEvidenceRow row = audit.Rows[i];
                string cls = row.Verdict == "Pass" ? "ok"
                           : row.Verdict == "Fail" ? "bad"
                           : row.Verdict == "NotAnswered" ? "warn" : "";
                string evCls = (row.Source == "measured" || row.Source == "imported") ? "ok"
                             : row.Source == "unknown" ? "warn" : "bad";
                sb.Append("<tr><td>").Append(i + 1).Append("</td>");
                sb.Append("<td>").Append(Esc(row.Prompt)).Append("</td>");
                sb.Append("<td class=\"").Append(cls).Append("\">").Append(Esc(row.Verdict)).Append("</td>");
                sb.Append("<td class=\"").Append(evCls).Append("\">")
                  .Append(Esc(row.Source.ToUpperInvariant())).Append("</td>");
                sb.Append("<td>").Append(Esc(row.Note)).Append("</td></tr>\n");
            }
            sb.Append("</table>\n");

            // The student's own words. Printed verbatim and escaped, never
            // summarised: this is the part a teacher can act on.
            sb.Append("<h2 style=\"font-size:15px;margin:22px 0 6px\">Method, as the student describes it</h2>\n<ul class=\"claims\">");
            for (int i = 0; i < journey.Answers.Count; i++)
            {
                LabEvidencedAnswer a = journey.Answers[i];
                if (a == null || string.IsNullOrWhiteSpace(a.Method)) continue;
                sb.Append("<li><b>Step ").Append(a.StepIndex + 1).Append(":</b> ")
                  .Append(Esc(a.Method)).Append("</li>");
                if (!string.IsNullOrWhiteSpace(a.Observation))
                    sb.Append("<li><i>Observation:</i> ").Append(Esc(a.Observation)).Append("</li>");
            }
            sb.Append("</ul>\n");

            sb.Append("<h2 style=\"font-size:15px;margin:22px 0 6px\">Conclusion</h2>\n");
            sb.Append(string.IsNullOrWhiteSpace(journey.Conclusion)
                ? "<p class=\"warn\">The student wrote no conclusion.</p>\n"
                : "<p>" + Esc(journey.Conclusion) + "</p>\n");

            // Front matter's "does not claim" list, at the end where a reader
            // lands after seeing the numbers rather than before.
            sb.Append("<h2 style=\"font-size:15px;margin:22px 0 6px\">What this document does not claim</h2>\n<ul class=\"claims\">");
            sb.Append("<li>It is not a calibration certificate: no accredited procedure, no traceability statement, and no claim of conformance.</li>");
            if (audit.UnderEvidencedCount > 0)
                sb.Append("<li>").Append(audit.UnderEvidencedCount)
                  .Append(" graded answer(s) rest on simulated, declared, or missing evidence \u2014 each is named in the table above.</li>");
            if (audit.UnansweredCount > 0)
                sb.Append("<li>").Append(audit.UnansweredCount).Append(" step(s) were not answered.</li>");
            if (string.IsNullOrWhiteSpace(journey.Conclusion))
                sb.Append("<li>No conclusion was written.</li>");
            sb.Append("</ul>\n");

            sb.Append("</body>\n</html>\n");
            return sb.ToString();
        }

        /// <summary>The grade, through the existing grader (one rule, one place).</summary>
        private static LabGrade GradeOf(LabJourney journey)
        {
            var answers = new List<LabAnswer>();
            for (int i = 0; i < journey.Lab.Steps.Count; i++)
            {
                LabAnswer found = null;
                for (int j = 0; j < journey.Answers.Count; j++)
                    if (journey.Answers[j] != null && journey.Answers[j].StepIndex == i)
                        found = journey.Answers[j].Answer;
                answers.Add(found);
            }
            return LabGrader.Grade(journey.Lab, answers);
        }

        /// <summary>The same escaper the existing lab card uses, char for char:
        /// a second escaper is a second chance to get it wrong.</summary>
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

        private static string Shorten(string s, int max)
        {
            if (string.IsNullOrEmpty(s)) return "";
            s = s.Trim().Replace("\r", " ").Replace("\n", " ");
            while (s.IndexOf("  ", StringComparison.Ordinal) >= 0)
                s = s.Replace("  ", " ");
            return s.Length <= max ? s : s.Substring(0, max - 1) + "\u2026";
        }
    }
}
