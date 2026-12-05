// =====================================================================
// ENF OcsFFT — Core / SelfTest / LabJourneyTests.cs
// ---------------------------------------------------------------------
// R691 — the student journey's evidence rule, tested against the REAL
// engine through the REAL grader.
//
// These tests are written as "the lie is not possible", not "the code does
// X". Each one takes a journey that a student could plausibly hand in and
// asserts what the report is allowed to say about it. If someone later
// makes simulated data count as measured, or lets an unanswered step pass
// as complete, these go red.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Education;
using Enf.OcsFFT.Core.Rf;

namespace Enf.OcsFFT.Core
{
    internal static class LabJourneyTests
    {
        private static void C(bool ok, string name, string detail = "")
        {
            SelfTestHost.Check(ok, name, detail);
        }

        /// <summary>A small lab: one graded measurement, one graded question,
        /// one zero-point information step.</summary>
        private static LabTemplate MakeLab()
        {
            var lab = new LabTemplate { Name = "Series resonance" };
            lab.Steps.Add(new LabStep
            {
                Kind = "measurement",
                Prompt = "Measure the resonant frequency.",
                Points = 10.0,
                ExpectedValue = 1591549.0,      // 1/(2*pi*sqrt(1mH*100pF))
                TolerancePercent = 5.0
            });
            lab.Steps.Add(new LabStep
            {
                Kind = "question",
                Prompt = "Which element sets the bandwidth?",
                Points = 5.0,
                Choices = new System.Collections.Generic.List<string> { "R", "L", "C" },
                CorrectIndex = 0
            });
            lab.Steps.Add(new LabStep
            {
                Kind = "instruction",
                Prompt = "Record the room temperature.",
                Points = 0.0
            });
            return lab;
        }

        /// <summary>A record that declares one uncertainty term.</summary>
        private static RfMeasurementRecord MakeRecord()
        {
            var rec = new RfMeasurementRecord();
            rec.Terms.Add(UncertaintyTerm.FromRectangular(
                "frequency counter resolution", 10.0, "Hz", "instrument datasheet"));
            return rec;
        }

        private static LabEvidencedAnswer Answer(int step, double value, LabEvidenceSource src,
            bool withRecord)
        {
            return new LabEvidencedAnswer
            {
                StepIndex = step,
                Answer = new LabAnswer { MeasuredValue = value },
                Source = src,
                Record = withRecord ? MakeRecord() : null,
                Method = "swept the generator and read the peak"
            };
        }

        private static bool ThrowsFormat(Action action)
        {
            try { action(); }
            catch (FormatException) { return true; }
            catch (ArgumentException) { return true; }
            return false;
        }

        private static LabEvidenceFile MakeEvidence(double value)
        {
            var f = new LabEvidenceFile
            {
                Measurand = "S11 magnitude at the DUT",
                Value = value,
                Unit = "dB",
                Instrument = "ENF board + series-resistor VNA",
                InstrumentSerial = "ENF-0001",
                CalibrationState = "OSL solved at the reference plane",
                TakenAt = "2026-11-28",
                Caveat = "no directional coupler present",
                CoverageFactor = 2.0
            };
            f.Terms.Add(UncertaintyTerm.FromRectangular(
                "VNA magnitude accuracy", 0.05, "dB", "datasheet"));
            f.Terms.Add(UncertaintyTerm.FromRepeatedMeasurements(
                "connector repeatability", 0.02, 10, "dB"));
            return f;
        }

        public static void Run()
        {
            SelfTestHost.Section("R691 — student journey: an answer is evidenced or it is not");

            LabTemplate lab = MakeLab();

            // ---------- 1. a fully evidenced journey is hand-in ready ----------
            {
                var j = new LabJourney { Lab = MakeLab(), StudentName = "Test" };
                j.Answers.Add(Answer(0, 1591549.0, LabEvidenceSource.Measured, true));
                j.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = 1, Source = LabEvidenceSource.Measured,
                    Record = MakeRecord(),
                    Answer = new LabAnswer { ChoiceIndex = 0 }
                });
                // The zero-point info step still has to be WRITTEN DOWN. "Complete"
                // means every step is answered, including the ones worth nothing:
                // a lab book with the temperature page left blank is an incomplete
                // record even though nothing was graded on it. Found by modelling
                // IsHandInReady before trusting it -- this test first omitted the
                // info step and asserted readiness, which would have failed.
                j.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = 2, Source = LabEvidenceSource.Declared,
                    Answer = new LabAnswer { MeasuredValue = 22.0 }
                });
                j.ClosedAt = "today";
                LabEvidenceAudit a = LabJourneyEngine.Audit(j);
                C(a.EvidencedCount == 2, "journey: both graded steps count as evidenced",
                    a.EvidencedCount.ToString());
                C(a.UnderEvidencedCount == 0, "journey: nothing is under-evidenced");
                C(LabJourneyEngine.IsHandInReady(j, a), "journey: a fully measured journey is hand-in ready");
                // "declared", not "measured": the info step was typed in, and the
                // weakest source in the journey is the weakest source in the
                // journey. This is the deliberate reading -- a reader deciding how
                // much to trust the document cares about its worst link, not its
                // best one. (Asserting "measured" here would have been wrong, and
                // was what I first wrote.)
                C(a.WeakestSource == "declared",
                    "journey: the weakest source is reported, not the best", a.WeakestSource);
            }

            // ---------- 2. SIMULATED data cannot carry graded credit ----------
            {
                // This is the important one. The value is EXACTLY right and the
                // arithmetic that produced it is real, so the score is 100 % —
                // and the journey still must not pass as a completed lab,
                // because nobody measured anything.
                var j = new LabJourney { Lab = MakeLab() };
                j.Answers.Add(Answer(0, 1591549.0, LabEvidenceSource.Simulated, true));
                j.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = 1, Source = LabEvidenceSource.Simulated,
                    Record = MakeRecord(),
                    Answer = new LabAnswer { ChoiceIndex = 0 }
                });
                LabEvidenceAudit a = LabJourneyEngine.Audit(j);
                C(a.EvidencedCount == 0,
                    "journey: a PERFECT simulated answer earns no evidence credit");
                C(a.UnderEvidencedCount == 2,
                    "journey: both simulated answers are named under-evidenced",
                    a.UnderEvidencedCount.ToString());
                C(!LabJourneyEngine.IsHandInReady(j, a),
                    "journey: simulated work is NOT hand-in ready, even at full marks");
                C(a.BlockedSteps.Count == 2, "journey: both steps are blocked by name");
                string note = a.Rows[0].Note;
                C(note.IndexOf("SIMULATED", StringComparison.Ordinal) >= 0,
                    "journey: the row says SIMULATED in capitals", note);
            }

            // ---------- 3. measured but NO record is still not evidence ----------
            {
                var j = new LabJourney { Lab = MakeLab() };
                j.Answers.Add(Answer(0, 1591549.0, LabEvidenceSource.Measured, false));
                j.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = 1, Source = LabEvidenceSource.Measured,
                    Answer = new LabAnswer { ChoiceIndex = 0 }
                });
                LabEvidenceAudit a = LabJourneyEngine.Audit(j);
                C(a.UnderEvidencedCount == 2,
                    "journey: 'measured' WITHOUT a record does not count as evidence",
                    a.UnderEvidencedCount.ToString());
                C(!LabJourneyEngine.IsHandInReady(j, a),
                    "journey: a claim of measurement with no record blocks hand-in");
            }

            // ---------- 4. a wrong answer with GOOD evidence is a result ----------
            {
                var j = new LabJourney { Lab = MakeLab() };
                j.Answers.Add(Answer(0, 2.0e6, LabEvidenceSource.Measured, true));  // way off
                j.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = 1, Source = LabEvidenceSource.Measured, Record = MakeRecord(),
                    Answer = new LabAnswer { ChoiceIndex = 0 }
                });
                LabEvidenceAudit a = LabJourneyEngine.Audit(j);
                C(a.Rows[0].Verdict == "Fail", "journey: the wrong value is graded Fail",
                    a.Rows[0].Verdict);
                C(a.EvidencedCount == 2,
                    "journey: a WRONG answer that was properly measured still counts as evidenced",
                    a.EvidencedCount.ToString());
                C(a.UnderEvidencedCount == 0,
                    "journey: being wrong is not the same as being unevidenced");
                C(a.Rows[0].Note.IndexOf("does not match", StringComparison.Ordinal) >= 0,
                    "journey: the note says measured-but-does-not-match", a.Rows[0].Note);
            }

            // ---------- 5. an unanswered graded step blocks hand-in ----------
            {
                var j = new LabJourney { Lab = MakeLab() };
                j.Answers.Add(Answer(0, 1591549.0, LabEvidenceSource.Measured, true));
                LabEvidenceAudit a = LabJourneyEngine.Audit(j);
                // One unanswered GRADED step: the question. The other skipped
                // step is the zero-point instruction, which owes no evidence --
                // it belongs in UngradedCount, not here. The first version of
                // this test said 2 and was simply wrong about the template:
                // it had counted the instruction as if it were graded.
                C(a.UnansweredCount == 1, "journey: the one unanswered GRADED step is counted",
                    a.UnansweredCount.ToString());
                C(a.UngradedCount == 1, "journey: and the skipped instruction is counted as ungraded",
                    a.UngradedCount.ToString());
                // The property that actually matters: no step may be counted
                // NOWHERE. This is the assertion that would have caught the bug
                // the first version of this test walked past -- when an
                // instruction was counted in neither branch, the summary
                // reported "1 of 2" for a three-step lab.
                C(a.EvidencedCount + a.UnderEvidencedCount + a.UnansweredCount + a.UngradedCount
                    == j.Lab.Steps.Count,
                    "journey: every step is accounted for exactly once (no step vanishes)",
                    (a.EvidencedCount + a.UnderEvidencedCount + a.UnansweredCount + a.UngradedCount)
                        + " counted of " + j.Lab.Steps.Count);
                C(!LabJourneyEngine.IsHandInReady(j, a),
                    "journey: an unanswered graded step blocks hand-in");
            }

            // ---------- 6. an INFO step needs no evidence ----------
            {
                // A zero-point step is where the student writes down the room
                // temperature. Demanding a measurement record for it would teach
                // the wrong lesson and make every real lab fail.
                var j = new LabJourney { Lab = MakeLab() };
                j.Answers.Add(Answer(0, 1591549.0, LabEvidenceSource.Measured, true));
                j.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = 1, Source = LabEvidenceSource.Measured, Record = MakeRecord(),
                    Answer = new LabAnswer { ChoiceIndex = 0 }
                });
                j.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = 2, Source = LabEvidenceSource.Declared,
                    Answer = new LabAnswer { MeasuredValue = 22.0 }
                });
                LabEvidenceAudit a = LabJourneyEngine.Audit(j);
                C(a.UnderEvidencedCount == 0,
                    "journey: a zero-point info step never blocks, whatever its source",
                    a.UnderEvidencedCount.ToString());
                C(LabJourneyEngine.IsHandInReady(j, a),
                    "journey: a complete journey with an open info step is hand-in ready");
            }

            // ---------- 7. the cover note leads with what is NOT claimed ----------
            {
                var j = new LabJourney { Lab = MakeLab(), StudentName = "Test" };
                j.Answers.Add(Answer(0, 1591549.0, LabEvidenceSource.Simulated, true));
                LabEvidenceAudit a = LabJourneyEngine.Audit(j);
                string cover = LabJourneyEngine.BuildCoverNote(j, a);
                C(cover.IndexOf("NOT complete", StringComparison.Ordinal) >= 0,
                    "cover: an unevidenced journey says NOT complete, in capitals");
                C(cover.IndexOf("not a calibration certificate", StringComparison.Ordinal) >= 0,
                    "cover: every journey states that it is not a calibration certificate");
                C(cover.IndexOf("step 1", StringComparison.Ordinal) >= 0,
                    "cover: the blocked step is named by number");
            }

            // ---------- 8. the HTML is offline, escaped, and honest ----------
            {
                var j = new LabJourney
                {
                    Lab = MakeLab(),
                    StudentName = "Ana <script>alert(1)</script>",
                    Conclusion = "ok"
                };
                j.Answers.Add(Answer(0, 1591549.0, LabEvidenceSource.Simulated, true));
                string html = LabJourneyEngine.BuildHtml(j);

                C(html.IndexOf("<script>", StringComparison.Ordinal) < 0,
                    "html: a student name containing <script> is escaped, never executed");
                C(html.IndexOf("&lt;script&gt;", StringComparison.Ordinal) >= 0,
                    "html: the escaped name is present as text");
                C(html.IndexOf("http://", StringComparison.Ordinal) < 0
                    && html.IndexOf("https://", StringComparison.Ordinal) < 0,
                    "html: no external reference at all -- the card opens offline");
                C(html.IndexOf("<link", StringComparison.Ordinal) < 0,
                    "html: no stylesheet link; the CSS is inline");
                C(html.IndexOf("SIMULATED", StringComparison.Ordinal) >= 0,
                    "html: the evidence column names SIMULATED rather than hiding it");
                C(html.IndexOf("NOT COMPLETE", StringComparison.Ordinal) >= 0,
                    "html: the banner says NOT COMPLETE for unevidenced work");
                C(html.IndexOf("<!DOCTYPE html>", StringComparison.Ordinal) == 0,
                    "html: starts with a doctype");
                C(html.TrimEnd().EndsWith("</html>", StringComparison.Ordinal),
                    "html: ends with </html>");
            }

            // ---------- 8b. a fully-answered TYPED session is still not measured ----------
            {
                // This pins the rule the Lab Player depends on. The player can
                // only collect typed answers, so a student can answer every step
                // perfectly and still have measured nothing. If a later change
                // makes "declared" count toward hand-in readiness, this test goes
                // red -- which is the point: it would be a quiet redefinition of
                // what the word "lab" means.
                var j = new LabJourney { Lab = MakeLab(), StudentName = "Typed" };
                j.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = 0, Source = LabEvidenceSource.Declared,
                    Answer = new LabAnswer { MeasuredValue = 1591549.0 }   // the measurement
                });
                // Step 1 is Kind="question": the grader reads ChoiceIndex there
                // and never looks at MeasuredValue. The first version of this
                // test put a NUMBER in it, so the step graded NotAnswered and
                // the audit counted it as MISSING rather than as unevidenced --
                // the test was asserting a rule the engine does not have.
                j.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = 1, Source = LabEvidenceSource.Declared,
                    Answer = new LabAnswer { ChoiceIndex = 0 }              // "R", the correct one
                });
                j.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = 2, Source = LabEvidenceSource.Declared,
                    Answer = new LabAnswer { MeasuredValue = 22.0 }        // the room temperature
                });
                LabEvidenceAudit a = LabJourneyEngine.Audit(j);
                C(a.UnansweredCount == 0, "typed: every step is answered (nothing is missing)");
                C(a.EvidencedCount == 0, "typed: answering everything earns NO evidence credit",
                    a.EvidencedCount.ToString());
                C(a.UnderEvidencedCount == 2, "typed: the two graded steps are named under-evidenced",
                    a.UnderEvidencedCount.ToString());
                C(!LabJourneyEngine.IsHandInReady(j, a),
                    "typed: a perfect typed session is NOT hand-in ready");
                C(a.EvidencedCount + a.UnderEvidencedCount + a.UnansweredCount + a.UngradedCount
                    == j.Lab.Steps.Count,
                    "typed: every step is still accounted for exactly once",
                    (a.EvidencedCount + a.UnderEvidencedCount + a.UnansweredCount + a.UngradedCount)
                        + " counted of " + j.Lab.Steps.Count);
                C(a.WeakestSource == "declared", "typed: the weakest source is declared, honestly",
                    a.WeakestSource);
            }

            // ---------- 8c. an evidence FILE makes an answer Measured ----------
            {
                // This is the bridge: an instrument writes a sealed file, the
                // player reads it, and the answer is Measured because a RECORD
                // EXISTS rather than because a student ticked a box.
                LabEvidenceFile file = MakeEvidence(-3.02);
                file.Seal();
                string text = file.ToText();
                LabEvidenceFile back = LabEvidenceFile.Parse(text);
                C(Math.Abs(back.Value - (-3.02)) < 1e-12,
                    "evidence: the value survives the round trip", back.Value.ToString("R"));
                C(back.Terms.Count == 2, "evidence: both uncertainty terms survive",
                    back.Terms.Count.ToString());
                C(back.Terms[0].StandardUncertainty > 0.0
                    && back.Terms[1].StandardUncertainty > 0.0,
                    "evidence: both parsed terms carry a non-zero standard uncertainty",
                    back.Terms[0].StandardUncertainty.ToString("R") + " / "
                        + back.Terms[1].StandardUncertainty.ToString("R"));

                var j = new LabJourney { Lab = MakeLab() };
                RfMeasurementRecord rec = back.ToRecord();
                C(!rec.UncertaintyUndeclared,
                    "evidence: the record carries a real uncertainty budget");
                j.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = 0, Source = LabEvidenceSource.Measured, Record = rec,
                    Answer = new LabAnswer { MeasuredValue = 1591549.0 }
                });
                j.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = 1, Source = LabEvidenceSource.Measured,
                    Record = back.ToRecord(),
                    Answer = new LabAnswer { ChoiceIndex = 0 }
                });
                j.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = 2, Source = LabEvidenceSource.Declared,
                    Answer = new LabAnswer { MeasuredValue = 22.0 }
                });
                LabEvidenceAudit a = LabJourneyEngine.Audit(j);
                C(a.EvidencedCount == 2,
                    "evidence: a file-backed answer IS evidenced (the bridge works)",
                    a.EvidencedCount.ToString());
                C(LabJourneyEngine.IsHandInReady(j, a),
                    "evidence: a journey backed by sealed files is hand-in ready");
            }

            // ---------- 8d. a TAMPERED file is refused ----------
            {
                // The one thing an evidence reader must never do is accept an
                // edited number. Each of these is the edit someone would make.
                LabEvidenceFile f = MakeEvidence(-3.02);
                f.Seal();
                string good = f.ToText();

                C(ThrowsFormat(() => LabEvidenceFile.Parse(
                        good.Replace("value=-3.02", "value=-1.02"))),
                    "evidence: changing the VALUE is detected");

                C(ThrowsFormat(() => LabEvidenceFile.Parse(
                        good.Replace("unit=dB", "unit=linear"))),
                    "evidence: changing the UNIT is detected");

                C(ThrowsFormat(() => LabEvidenceFile.Parse(
                        good.Replace("calibration=OSL solved at the reference plane",
                                     "calibration=uncalibrated"))),
                    "evidence: softening the CALIBRATION STATE is detected");

                // Dropping a term is the subtle one: the number and unit still
                // look right, and the uncertainty just quietly shrinks.
                string noTerm = "";
                string[] lines = good.Replace("\r\n", "\n").Split('\n');
                for (int i = 0; i < lines.Length; i++)
                    if (lines[i].IndexOf("connector repeatability", StringComparison.Ordinal) < 0
                        && lines[i].Length > 0)
                        noTerm += lines[i] + "\n";
                C(ThrowsFormat(() => LabEvidenceFile.Parse(noTerm)),
                    "evidence: DELETING a term is detected, so uncertainty cannot be quietly shrunk");

                C(ThrowsFormat(() => LabEvidenceFile.Parse(
                        "format=ENF-EVIDENCE-1\nmeasurand=x\nvalue=1\n")),
                    "evidence: a file with no checksum is refused, not accepted by default");

                C(ThrowsFormat(() => LabEvidenceFile.Parse(
                        "format=ENF-EVIDENCE-9\nmeasurand=x\nvalue=1\nchecksum=00\n")),
                    "evidence: an unknown FORMAT version is refused, not guessed at");

                C(ThrowsFormat(() => LabEvidenceFile.Parse(
                        good + "extra_key=surprise\n")),
                    "evidence: an unknown KEY is refused, because dropping evidence is not an option");
            }

            // ---------- 9. malformed journeys are refused, not guessed at ----------
            {
                var j = new LabJourney { Lab = MakeLab() };
                j.Answers.Add(Answer(0, 1.0, LabEvidenceSource.Measured, true));
                j.Answers.Add(Answer(0, 2.0, LabEvidenceSource.Measured, true));
                bool threw = false;
                try { LabJourneyEngine.Audit(j); }
                catch (ArgumentException) { threw = true; }
                C(threw, "journey: two answers for one step is refused, not silently merged");
            }
            {
                var j = new LabJourney { Lab = MakeLab() };
                j.Answers.Add(Answer(7, 1.0, LabEvidenceSource.Measured, true));
                bool threw = false;
                try { LabJourneyEngine.Audit(j); }
                catch (ArgumentException) { threw = true; }
                C(threw, "journey: an answer for a step the lab does not have is refused");
            }
            {
                var j = new LabJourney();
                bool threw = false;
                try { LabJourneyEngine.Audit(j); }
                catch (ArgumentException) { threw = true; }
                C(threw, "journey: a journey with no lab is refused");
            }
        }
    }
}
