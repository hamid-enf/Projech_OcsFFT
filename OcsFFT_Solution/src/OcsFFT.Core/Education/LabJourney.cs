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

                audit.Rows.Add(row);
            }

            audit.WeakestSource = weakestName;

            var parts = new List<string>();
            parts.Add(audit.EvidencedCount + " of "
                + (audit.EvidencedCount + audit.UnderEvidencedCount + audit.UnansweredCount)
                + " step(s) carry measurement evidence");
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
