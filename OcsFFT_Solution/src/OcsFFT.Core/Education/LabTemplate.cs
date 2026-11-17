// =====================================================================
// ENF OcsFFT \u2014 Core / Education / LabTemplate.cs
// ---------------------------------------------------------------------------
// R144 (E4.4, the Education pack opens): the LAB TEMPLATE + GRADER \u2014
// the core of course mode. A lab is a sequence of steps:
//   \u00b7 instruction  \u2014 shown to the student, not graded (Points 0);
//   \u00b7 question     \u2014 multiple choice (Choices + CorrectIndex);
//   \u00b7 measurement  \u2014 the student enters THEIR measured/computed
//     value; graded by the band in LabTolerance.BandFor, INCLUSIVE on
//     the boundary: |value \u2212 expected| <= band, where the band is
//     the WIDER of tolerancePercent/100 \u00d7 |expected| and
//     ToleranceAbsolute (R681 \u2014 so an expected value of zero stops
//     having a band of zero width). Tolerance 0 with no absolute floor
//     is still exact-match-only.
//     R682e: this paragraph, the grader and the sentence the player
//     shows the student were THREE statements of one rule and only the
//     grader got updated in R681 \u2014 which is how a step could
//     announce "(exact match)" and then accept a millivolt. There is
//     one function now, and the other two call it.
// Grading: Pass / Fail / NotAnswered (an unanswered step is NEVER a
// silent zero-fail \u2014 it is counted separately); instructions grade
// "Info". Score = earned/total over GRADED steps only; a template with
// no graded steps has PercentScore = NaN (no verdict, never 0 %).
// Persistence: the repo's own Json (round-trippable; hostile strings
// ride the documented escaper). Every refusal is plain-language.
// Goldens mirrored in Python BEFORE this code (the RLC fixture).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Education
{
    /// <summary>One lab step (instruction / question / measurement).</summary>
    public sealed class LabStep
    {
        public string Kind;
        public string Prompt;
        public double Points;
        /// <summary>Question: the answer choices. Initialized (catch #38:
        /// the C# collection-initializer-without-new syntax, Choices = { .. },
        /// only CALLS Add on the existing list — a null here crashed the
        /// first R144 run on ENF's machine; every collection property in a
        /// public model starts life non-null).</summary>
        public List<string> Choices = new List<string>();
        /// <summary>Question: the index of the correct choice.</summary>
        public int CorrectIndex = -1;
        /// <summary>Measurement: the expected value.</summary>
        public double ExpectedValue;
        /// <summary>Measurement: the relative tolerance in percent
        /// (0 = exact match only).</summary>
        public double TolerancePercent;
        /// <summary>R681 (SL-31) — the absolute half-width of the accept
        /// band, in this step's own <see cref="Unit"/>. A measurement
        /// passes when it is inside EITHER band, so this is a floor under
        /// the relative one and can never narrow it.
        ///
        /// <para>It exists because a purely relative tolerance COLLAPSES
        /// AT ZERO. "The offset should read 0 V, ±5%" admits exactly one
        /// value — 0.0 itself — so a student who measures 0.4 mV on a real
        /// instrument is marked wrong by arithmetic rather than by
        /// physics, and the author is never told. Validate() now refuses
        /// to author that step at all, and this field is the fix it
        /// points at.</para>
        ///
        /// <para>Default 0 keeps every pre-R681 template grading exactly
        /// as before: a zero floor is no floor, and max(rel, 0) is
        /// rel.</para></summary>
        public double ToleranceAbsolute;
        /// <summary>Measurement: the engineering unit ("V", "VAR", ...).</summary>
        public string Unit;
        /// <summary>Measurement: an optional hint shown after a wrong
        /// answer.</summary>
        public string Hint;
    }

    /// <summary>A lab definition.</summary>
    public sealed class LabTemplate
    {
        public string Name;
        public string Description = "";
        /// <summary>R147: exam mode — the Lab Player locks itself against
        /// accidental closes until the student submits (a SOFT lock, not a
        /// proctoring vault; documented). Absent in the file = false (the
        /// additive-key rule).</summary>
        public bool Exam;
        public List<LabStep> Steps = new List<LabStep>();
        /// <summary>LX-04: optional hardware capability requirements (null = no gate).</summary>
        public LabCapabilityRequirement Capabilities;
        /// <summary>LX-07: optional lab safety profile (null = default board gate).</summary>
        public LabSafetyProfile SafetyProfile;
        /// <summary>LX-04: optional schematic wiring diagram card.</summary>
        public WiringCard Wiring;

        /// <summary>Validate the template; every rule speaks plainly.</summary>
        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Name))
            {
                throw new ArgumentException("the lab needs a name.");
            }
            if (Steps == null || Steps.Count == 0)
            {
                throw new ArgumentException("the lab needs at least one step.");
            }
            for (int i = 0; i < Steps.Count; i++)
            {
                LabStep step = Steps[i];
                if (step == null)
                {
                    throw new ArgumentException("step " + (i + 1) + " is null.");
                }
                if (string.IsNullOrWhiteSpace(step.Prompt))
                {
                    throw new ArgumentException("step " + (i + 1)
                        + " needs a prompt.");
                }
                if (step.Kind == "instruction")
                {
                    if (step.Points != 0)
                    {
                        throw new ArgumentException("step " + (i + 1)
                            + " is an instruction \u2014 instructions carry no points.");
                    }
                    continue;
                }
                if (double.IsNaN(step.Points) || step.Points <= 0)
                {
                    throw new ArgumentException("step " + (i + 1) + " needs "
                        + "points > 0 (graded steps are worth something).");
                }
                if (step.Kind == "question")
                {
                    if (step.Choices == null || step.Choices.Count < 2)
                    {
                        throw new ArgumentException("step " + (i + 1)
                            + " is a question and needs at least two choices.");
                    }
                    if (step.CorrectIndex < 0
                        || step.CorrectIndex >= step.Choices.Count)
                    {
                        throw new ArgumentException("step " + (i + 1)
                            + " has CorrectIndex " + step.CorrectIndex
                            + " outside its " + step.Choices.Count + " choice(s).");
                    }
                    foreach (string choice in step.Choices)
                    {
                        if (string.IsNullOrWhiteSpace(choice))
                        {
                            throw new ArgumentException("step " + (i + 1)
                                + " has an empty choice.");
                        }
                    }
                }
                else if (step.Kind == "measurement")
                {
                    if (double.IsNaN(step.ExpectedValue)
                        || double.IsInfinity(step.ExpectedValue))
                    {
                        throw new ArgumentException("step " + (i + 1)
                            + " needs a finite expected value.");
                    }
                    if (double.IsNaN(step.TolerancePercent)
                        || step.TolerancePercent < 0)
                    {
                        throw new ArgumentException("step " + (i + 1)
                            + " needs a tolerance >= 0 percent.");
                    }
                    if (double.IsNaN(step.ToleranceAbsolute)
                        || double.IsInfinity(step.ToleranceAbsolute)
                        || step.ToleranceAbsolute < 0)
                    {
                        throw new ArgumentException("step " + (i + 1)
                            + " needs a finite absolute tolerance >= 0.");
                    }
                    // R681 (SL-31): a RELATIVE band around zero has zero
                    // width. Authored as-is, the step accepts exactly the
                    // double 0.0 and fails every real measurement, and it
                    // does so silently — the author sees "±5%" and believes
                    // it. Refuse the step instead of grading it wrongly.
                    if (step.ExpectedValue == 0.0 && step.ToleranceAbsolute <= 0.0)
                    {
                        throw new ArgumentException("step " + (i + 1)
                            + " expects 0 " + (step.Unit ?? "")
                            + " with only a relative tolerance, which admits"
                            + " exactly 0.0 and fails every real reading \u2014"
                            + " give it an absolute tolerance.");
                    }
                }
                else
                {
                    throw new ArgumentException("step " + (i + 1) + " has an "
                        + "unknown kind '" + step.Kind
                        + "' (instruction / question / measurement).");
                }
            }
        }

        // ---- persistence (the repo's own Json) --------------------------

        /// <summary>Serialize to a JSON document string (round-trippable
        /// by <see cref="Load"/>).</summary>
        public string Save()
        {
            Validate();
            return Json.Write(ToJson());
        }

        /// <summary>Parse a JSON document back into a validated template.</summary>
        public static LabTemplate Load(string json)
        {
            object tree = Json.Read(json);
            if (tree == null)
            {
                throw new ArgumentException("the lab file is empty.");
            }
            LabTemplate template = FromJson(tree);
            template.Validate();
            return template;
        }

        internal Dictionary<string, object> ToJson()
        {
            var stepList = new List<object>();
            foreach (LabStep step in Steps)
            {
                var stepMap = new Dictionary<string, object>
                {
                    { "kind", step.Kind },
                    { "prompt", step.Prompt },
                    { "points", step.Points }
                };
                if (step.Kind == "question")
                {
                    var choices = new List<object>();
                    foreach (string choice in step.Choices) choices.Add(choice);
                    stepMap["choices"] = choices;
                    stepMap["correct"] = step.CorrectIndex;
                }
                else if (step.Kind == "measurement")
                {
                    stepMap["expected"] = step.ExpectedValue;
                    stepMap["tolerance"] = step.TolerancePercent;
                    // R681 (SL-31): additive, written only when set, so a
                    // template authored before this field round-trips to
                    // the same bytes it was loaded from.
                    if (step.ToleranceAbsolute != 0.0)
                    {
                        stepMap["tolerance_abs"] = step.ToleranceAbsolute;
                    }
                    stepMap["unit"] = step.Unit ?? "";
                    stepMap["hint"] = step.Hint ?? "";
                }
                stepList.Add(stepMap);
            }
            var root = new Dictionary<string, object>
            {
                { "name", Name },
                { "description", Description ?? "" },
                { "steps", stepList }
            };
            if (Exam)
            {
                root["exam"] = true;   // additive: written only when set
            }
            if (Capabilities != null)
            {
                root["capabilities"] = new Dictionary<string, object>
                {
                    { "min_adc", Capabilities.MinAdcChannels },
                    { "min_dac", Capabilities.MinDacChannels },
                    { "min_rate_hz", Capabilities.MinSampleRateHz },
                    { "requires_pwm", Capabilities.RequiresPwm },
                    { "requires_current", Capabilities.RequiresCurrentModule },
                    { "required_labs", Capabilities.RequiredLabs ?? new List<string>() }
                };
            }
            if (SafetyProfile != null)
            {
                root["safety_profile"] = new Dictionary<string, object>
                {
                    { "max_v", SafetyProfile.MaxInputVoltage },
                    { "max_ma", SafetyProfile.MaxInputCurrentMa },
                    { "max_dac_vpp", SafetyProfile.MaxDacOutputVpp },
                    { "max_pwm_duty", SafetyProfile.MaxPwmDutyCycle },
                    { "requires_consent", SafetyProfile.RequiresExplicitConsent },
                    { "warnings", SafetyProfile.MandatoryWarnings ?? new List<string>() },
                    { "checklist", SafetyProfile.SafetyChecklist ?? new List<string>() }
                };
            }
            if (Wiring != null)
            {
                var wNodes = new List<object>();
                foreach (var wn in Wiring.Nodes)
                {
                    if (wn == null) continue;
                    wNodes.Add(new Dictionary<string, object> { { "id", wn.Id }, { "label", wn.Label }, { "x", wn.X }, { "y", wn.Y } });
                }
                var wEdges = new List<object>();
                foreach (var we in Wiring.Edges)
                {
                    if (we == null) continue;
                    wEdges.Add(new Dictionary<string, object> { { "from", we.From }, { "to", we.To }, { "label", we.Label }, { "color", we.Color } });
                }
                root["wiring"] = new Dictionary<string, object>
                {
                    { "title", Wiring.Title ?? "" },
                    { "nodes", wNodes },
                    { "edges", wEdges }
                };
            }
            return root;
        }

        /// <summary>Normalize a JSON array from the reader. Catch #39:
        /// the JavaScriptSerializer stack returns arrays as object[] (the
        /// repo's own convention — see CaptureAnnotations); List&lt;object&gt;
        /// is accepted defensively.</summary>
        private static List<object> AsObjectList(object value)
        {
            var list = value as List<object>;
            if (list != null) return list;
            var array = value as object[];
            if (array != null) return new List<object>(array);
            return null;
        }

        private static LabTemplate FromJson(object tree)
        {
            var map = tree as Dictionary<string, object>;
            if (map == null)
            {
                throw new ArgumentException("the lab file is not a JSON object.");
            }
            var template = new LabTemplate
            {
                Name = Dicts.AsString(map, "name", null),
                Description = Dicts.AsString(map, "description", ""),
                Exam = Dicts.AsBool(map, "exam", false)
            };
            object stepsObj;
            List<object> steps;
            if (!map.TryGetValue("steps", out stepsObj)
                || (steps = AsObjectList(stepsObj)) == null)
            {
                throw new ArgumentException("the lab file has no steps array.");
            }
            foreach (object stepObj in steps)
            {
                var stepMap = stepObj as Dictionary<string, object>;
                if (stepMap == null)
                {
                    throw new ArgumentException("a step is not a JSON object.");
                }
                var step = new LabStep
                {
                    Kind = Dicts.AsString(stepMap, "kind", null),
                    Prompt = Dicts.AsString(stepMap, "prompt", null),
                    Points = Dicts.AsDouble(stepMap, "points", double.NaN)
                };
                if (step.Kind == "question")
                {
                    step.Choices = new List<string>();
                    object choicesObj;
                    List<object> choices = null;
                    if (stepMap.TryGetValue("choices", out choicesObj))
                    {
                        choices = AsObjectList(choicesObj);
                    }
                    if (choices != null)
                    {
                        foreach (object choice in choices)
                        {
                            step.Choices.Add(Convert.ToString(choice,
                                CultureInfo.InvariantCulture));
                        }
                    }
                    // never cast a missing/NaN 'correct' to int (NaN -> 0
                    // would silently bless choice 0); -1 -> Validate refuses.
                    double correct = Dicts.AsDouble(stepMap, "correct",
                        double.NaN);
                    step.CorrectIndex = double.IsNaN(correct) ? -1 : (int)correct;
                }
                else if (step.Kind == "measurement")
                {
                    step.ExpectedValue = Dicts.AsDouble(stepMap, "expected",
                        double.NaN);
                    step.TolerancePercent = Dicts.AsDouble(stepMap, "tolerance",
                        double.NaN);
                    // R681 (SL-31): absent in every pre-R681 file, and 0 is
                    // exactly "no absolute floor" — so the default is the
                    // old behaviour rather than a guess.
                    step.ToleranceAbsolute = Dicts.AsDouble(stepMap,
                        "tolerance_abs", 0.0);
                    step.Unit = Dicts.AsString(stepMap, "unit", "");
                    step.Hint = Dicts.AsString(stepMap, "hint", "");
                }
                template.Steps.Add(step);
            }
            object capObj;
            if (map.TryGetValue("capabilities", out capObj) && capObj is Dictionary<string, object>)
            {
                var cm = (Dictionary<string, object>)capObj;
                var cap = new LabCapabilityRequirement
                {
                    MinAdcChannels = (int)Dicts.AsDouble(cm, "min_adc", 0),
                    MinDacChannels = (int)Dicts.AsDouble(cm, "min_dac", 0),
                    MinSampleRateHz = Dicts.AsDouble(cm, "min_rate_hz", 0.0),
                    RequiresPwm = Dicts.AsBool(cm, "requires_pwm", false),
                    RequiresCurrentModule = Dicts.AsBool(cm, "requires_current", false)
                };
                object rlObj;
                if (cm.TryGetValue("required_labs", out rlObj))
                {
                    var rl = AsObjectList(rlObj);
                    if (rl != null) foreach (var x in rl) if (x != null) cap.RequiredLabs.Add(Convert.ToString(x, CultureInfo.InvariantCulture));
                }
                template.Capabilities = cap;
            }
            object spObj;
            if (map.TryGetValue("safety_profile", out spObj) && spObj is Dictionary<string, object>)
            {
                var sm = (Dictionary<string, object>)spObj;
                var sp = new LabSafetyProfile
                {
                    MaxInputVoltage = Dicts.AsDouble(sm, "max_v", 3.3),
                    MaxInputCurrentMa = Dicts.AsDouble(sm, "max_ma", 500.0),
                    MaxDacOutputVpp = Dicts.AsDouble(sm, "max_dac_vpp", 2.81),
                    MaxPwmDutyCycle = Dicts.AsDouble(sm, "max_pwm_duty", 1.0),
                    RequiresExplicitConsent = Dicts.AsBool(sm, "requires_consent", true)
                };
                object wObj;
                if (sm.TryGetValue("warnings", out wObj))
                {
                    var wl = AsObjectList(wObj);
                    if (wl != null) foreach (var x in wl) if (x != null) sp.MandatoryWarnings.Add(Convert.ToString(x, CultureInfo.InvariantCulture));
                }
                object clObj;
                if (sm.TryGetValue("checklist", out clObj))
                {
                    var cl = AsObjectList(clObj);
                    if (cl != null) foreach (var x in cl) if (x != null) sp.SafetyChecklist.Add(Convert.ToString(x, CultureInfo.InvariantCulture));
                }
                template.SafetyProfile = sp;
            }
            object wirObj;
            if (map.TryGetValue("wiring", out wirObj) && wirObj is Dictionary<string, object>)
            {
                var wm = (Dictionary<string, object>)wirObj;
                var wc = new WiringCard { Title = Dicts.AsString(wm, "title", "") };
                object nObj;
                if (wm.TryGetValue("nodes", out nObj))
                {
                    var nl = AsObjectList(nObj);
                    if (nl != null)
                    {
                        foreach (var item in nl)
                        {
                            var nm = item as Dictionary<string, object>;
                            if (nm == null) continue;
                            wc.Nodes.Add(new WiringNode
                            {
                                Id = Dicts.AsString(nm, "id", ""),
                                Label = Dicts.AsString(nm, "label", ""),
                                X = Dicts.AsDouble(nm, "x", 0.0),
                                Y = Dicts.AsDouble(nm, "y", 0.0)
                            });
                        }
                    }
                }
                object eObj;
                if (wm.TryGetValue("edges", out eObj))
                {
                    var el = AsObjectList(eObj);
                    if (el != null)
                    {
                        foreach (var item in el)
                        {
                            var em = item as Dictionary<string, object>;
                            if (em == null) continue;
                            wc.Edges.Add(new WiringEdge
                            {
                                From = Dicts.AsString(em, "from", ""),
                                To = Dicts.AsString(em, "to", ""),
                                Label = Dicts.AsString(em, "label", ""),
                                Color = Dicts.AsString(em, "color", "#1f4e79")
                            });
                        }
                    }
                }
                template.Wiring = wc;
            }
            return template;
        }
    }

    /// <summary>One student answer (both null = unanswered).</summary>
    public sealed class LabAnswer
    {
        /// <summary>Question answers: the chosen index.</summary>
        public int? ChoiceIndex;
        /// <summary>Measurement answers: the student's value.</summary>
        public double? MeasuredValue;
    }

    /// <summary>One graded step row.</summary>
    public sealed class LabGradeRow
    {
        public int StepIndex;
        /// <summary>"Info" | "Pass" | "Fail" | "NotAnswered".</summary>
        public string Verdict;
        public double EarnedPoints;
    }

    /// <summary>The graded result.</summary>
    public sealed class LabGrade
    {
        public List<LabGradeRow> Rows = new List<LabGradeRow>();
        public double EarnedPoints;
        public double TotalPoints;
        /// <summary>100 x earned/total over graded steps; NaN when the
        /// template has no graded steps (no verdict, never 0 %).</summary>
        public double PercentScore;
        public int PassCount;
        public int FailCount;
        public int NotAnsweredCount;
    }

    /// <summary>R682e (SL-31): the accept band, in one place.
    ///
    /// <para>R681 made the band the WIDER of the relative and the
    /// absolute tolerance so that an expected value of zero stops having
    /// a band of zero width. It changed the grader and nothing else, and
    /// the player kept printing the OLD rule to the student: a step with
    /// TolerancePercent = 0 and an absolute floor still announced
    /// "(exact match)" while the grader quietly accepted anything inside
    /// the floor.</para>
    ///
    /// <para>A rule stated in one place and applied in another is two
    /// rules. This is the one, and both the grader and the player now
    /// call it — so the sentence the student reads cannot drift from the
    /// arithmetic that marks them.</para>
    /// </summary>
    public static class LabTolerance
    {
        /// <summary>Half-width of the accepted interval around
        /// <see cref="LabStep.ExpectedValue"/>, in the step's own
        /// units.</summary>
        public static double BandFor(LabStep step)
        {
            if (step == null) throw new ArgumentNullException("step");
            double band = step.TolerancePercent / 100.0
                * Math.Abs(step.ExpectedValue);
            return step.ToleranceAbsolute > band ? step.ToleranceAbsolute : band;
        }

        /// <summary>The same band, as the sentence the student is shown.
        /// It names whichever tolerance actually decides the step, because
        /// quoting the percentage of a zero reference tells them
        /// nothing.</summary>
        public static string Describe(LabStep step)
        {
            if (step == null) throw new ArgumentNullException("step");
            double band = BandFor(step);
            string unit = string.IsNullOrEmpty(step.Unit) ? "" : " " + step.Unit;
            if (band <= 0.0)
            {
                return "Accepted only on an exact match.";
            }
            double relative = step.TolerancePercent / 100.0
                * Math.Abs(step.ExpectedValue);
            string which = step.ToleranceAbsolute > relative
                ? " (an absolute floor, not a percentage of the reference)"
                : " (\u00b1" + step.TolerancePercent.ToString("0.###",
                      System.Globalization.CultureInfo.InvariantCulture)
                  + " % of the reference)";
            return "Accepted within \u00b1" + band.ToString("0.###",
                       System.Globalization.CultureInfo.InvariantCulture)
                + unit + which + ".";
        }
    }

    /// <summary>Grade a session against a lab template.</summary>
    public static class LabGrader
    {
        /// <summary>Grade the answers. The answers list must align with
        /// the steps (one per step; null entries = unanswered).</summary>
        public static LabGrade Grade(LabTemplate template, IList<LabAnswer> answers)
        {
            if (template == null) throw new ArgumentNullException("template");
            template.Validate();
            if (answers == null) throw new ArgumentNullException("answers");
            if (answers.Count != template.Steps.Count)
            {
                throw new ArgumentException("the session has " + answers.Count
                    + " answer(s) but the lab has " + template.Steps.Count
                    + " step(s).");
            }

            var grade = new LabGrade();
            for (int i = 0; i < template.Steps.Count; i++)
            {
                LabStep step = template.Steps[i];
                LabAnswer answer = answers[i];
                var row = new LabGradeRow { StepIndex = i };

                if (step.Kind == "instruction")
                {
                    row.Verdict = "Info";
                    grade.Rows.Add(row);
                    continue;
                }
                grade.TotalPoints += step.Points;

                bool answered;
                bool correct;
                if (step.Kind == "question")
                {
                    answered = answer != null && answer.ChoiceIndex.HasValue;
                    if (answered)
                    {
                        int choice = answer.ChoiceIndex.Value;
                        if (choice < 0 || choice >= step.Choices.Count)
                        {
                            throw new ArgumentException("the answer to step "
                                + (i + 1) + " picks choice " + choice
                                + " outside the " + step.Choices.Count
                                + " offered.");
                        }
                        correct = choice == step.CorrectIndex;
                    }
                    else
                    {
                        correct = false;
                    }
                }
                else
                {
                    answered = answer != null && answer.MeasuredValue.HasValue;
                    if (answered)
                    {
                        double value = answer.MeasuredValue.Value;
                        if (double.IsNaN(value))
                        {
                            throw new ArgumentException("the answer to step "
                                + (i + 1) + " is NaN \u2014 enter a number "
                                + "or leave it unanswered.");
                        }
                        // R681 (SL-31): the accept band is the WIDER of the
                        // relative and the absolute one, INCLUSIVE on the
                        // boundary. Taking the max (rather than summing, or
                        // preferring one) means the absolute entry is a
                        // FLOOR: it rescues the expected-zero case without
                        // ever narrowing a band an author already has.
                        // R682e: and it is computed ONCE, where the player
                        // reads it from too.
                        double band = LabTolerance.BandFor(step);
                        correct = Math.Abs(value - step.ExpectedValue) <= band;
                    }
                    else
                    {
                        correct = false;
                    }
                }

                if (!answered)
                {
                    row.Verdict = "NotAnswered";
                    grade.NotAnsweredCount++;
                }
                else if (correct)
                {
                    row.Verdict = "Pass";
                    row.EarnedPoints = step.Points;
                    grade.EarnedPoints += step.Points;
                    grade.PassCount++;
                }
                else
                {
                    row.Verdict = "Fail";
                    grade.FailCount++;
                }
                grade.Rows.Add(row);
            }
            grade.PercentScore = grade.TotalPoints > 0
                ? 100.0 * grade.EarnedPoints / grade.TotalPoints
                : double.NaN;
            return grade;
        }
    }
}
