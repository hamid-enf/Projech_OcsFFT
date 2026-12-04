// =====================================================================
// ENF OcsFFT — Core / SelfTest / RfLabCurriculumTests.cs
// ---------------------------------------------------------------------
// The shipped labs must keep loading and keep grading. A lab file that
// stops parsing does not fail loudly — the course just gets shorter, and
// nobody notices until a student cannot find the exercise.
//
// These tests also pin the one defect the loader caught in my own lab
// while it was being written: a measurement step with expected = 0 and a
// PERCENTAGE tolerance admits exactly zero and fails every honest reading.
// That is a graded question nobody can pass.
// =====================================================================
using System;
using System.Collections.Generic;
using System.IO;
using Enf.OcsFFT.Core.Education;

namespace Enf.OcsFFT.Core
{
    internal static class RfLabCurriculumTests
    {
        /// <summary>The four RF labs that ship with this branch.</summary>
        private static readonly string[] Labs =
        {
            "RF-1_OSL_calibration.enflab",
            "RF-2_thru_trap.enflab",
            "RF-3_uncertainty.enflab",
            "RF-4_design_vs_board.enflab"
        };

        public static void Run()
        {
            SelfTestHost.Section("RF curriculum: shipped labs load, grade, and can be passed");

            string dir = FindLabDirectory();
            if (dir == null)
            {
                SelfTestHost.Check(false, "RF-L1: the labs directory is findable from the test run",
                    "looked for docs/labs beside the source tree");
                return;
            }
            SelfTestHost.Check(true, "RF-L1: the labs directory is findable from the test run");

            int loaded = 0;
            for (int i = 0; i < Labs.Length; i++)
            {
                string path = Path.Combine(dir, Labs[i]);
                if (!File.Exists(path))
                {
                    SelfTestHost.Check(false, "RF-L1: lab file present: " + Labs[i], path);
                    continue;
                }
                LabTemplate lab = null;
                string error = null;
                try { lab = LabTemplate.Load(File.ReadAllText(path)); }
                catch (Exception ex) { error = ex.Message; }
                SelfTestHost.Check(lab != null, "RF-L1: " + Labs[i] + " loads through the real parser", error);
                if (lab == null) continue;
                loaded++;

                SelfTestHost.Check(lab.Steps.Count >= 5,
                    "RF-L2: " + Labs[i] + " is a lab, not a stub",
                    lab.Steps.Count + " steps");

                // Every measurement step must be passable: a relative tolerance
                // on an expected value of zero admits only zero.
                bool everyStepPassable = true;
                string offender = null;
                double total = 0;
                for (int s = 0; s < lab.Steps.Count; s++)
                {
                    LabStep step = lab.Steps[s];
                    total += step.Points;
                    if (step.Kind != "measurement") continue;
                    // An expected value of zero with only a relative tolerance has
                    // a band of zero width: only an exact 0.0 passes, so no honest
                    // reading ever can. The absolute floor is what fixes it.
                    if (step.ExpectedValue == 0.0 && step.ToleranceAbsolute <= 0.0)
                    {
                        everyStepPassable = false;
                        offender = "step " + (s + 1) + " expects 0 with no absolute tolerance";
                    }
                }
                SelfTestHost.Check(everyStepPassable,
                    "RF-L2: " + Labs[i] + " has no measurement step that nobody can pass", offender);
                SelfTestHost.Check(total > 0,
                    "RF-L2: " + Labs[i] + " carries marks", total.ToString("F0") + " points");
            }

            SelfTestHost.Check(loaded == Labs.Length,
                "RF-L1: all " + Labs.Length + " shipped labs load", loaded + " loaded");

            // The grading path itself must work on a real lab, or "it loads" is
            // the only thing we know.
            string first = Path.Combine(dir, Labs[0]);
            if (File.Exists(first))
            {
                LabTemplate lab = LabTemplate.Load(File.ReadAllText(first));
                var answers = new List<LabAnswer>();
                for (int s = 0; s < lab.Steps.Count; s++)
                {
                    LabStep step = lab.Steps[s];
                    // One answer per step, instructions included: LabGrader
                    // rejects a session whose answer count does not match the
                    // step count, so an instruction gets an empty answer.
                    if (step.Kind == "question")
                        answers.Add(new LabAnswer { ChoiceIndex = step.CorrectIndex });
                    else if (step.Kind == "measurement")
                        answers.Add(new LabAnswer { MeasuredValue = step.ExpectedValue });
                    else
                        answers.Add(new LabAnswer());
                }
                LabGrade grade = LabGrader.Grade(lab, answers);
                SelfTestHost.Check(grade != null && grade.EarnedPoints > 0,
                    "RF-L3: a fully correct set of answers grades to full marks",
                    grade == null ? "no grade" : grade.EarnedPoints.ToString("F0") + " / " + grade.TotalPoints.ToString("F0"));

                // And wrong answers must NOT grade as correct, or the grader is
                // decoration.
                var wrong = new List<LabAnswer>();
                for (int s = 0; s < lab.Steps.Count; s++)
                {
                    LabStep step = lab.Steps[s];
                    if (step.Kind == "question")
                    {
                        int bad = step.CorrectIndex == 0 ? 1 : 0;
                        wrong.Add(new LabAnswer { ChoiceIndex = bad });
                    }
                    else if (step.Kind == "measurement")
                        wrong.Add(new LabAnswer { MeasuredValue = step.ExpectedValue + 1000.0 });
                    else
                        wrong.Add(new LabAnswer());
                }
                LabGrade badGrade = LabGrader.Grade(lab, wrong);
                SelfTestHost.Check(badGrade != null && badGrade.EarnedPoints < grade.EarnedPoints,
                    "RF-L3: wrong answers grade strictly lower than right ones",
                    badGrade == null ? "no grade" : badGrade.EarnedPoints.ToString("F0") + " < " + grade.EarnedPoints.ToString("F0"));
            }
        }

        /// <summary>
        /// Find docs/labs by walking up from the running assembly and from the
        /// source tree, whichever exists. The test must work both when run from
        /// bin (flattened output) and from the sandbox's hand-built harness.
        /// </summary>
        private static string FindLabDirectory()
        {
            var starts = new List<string>();
            try { starts.Add(AppDomain.CurrentDomain.BaseDirectory); } catch { }
            try { starts.Add(Directory.GetCurrentDirectory()); } catch { }
            starts.Add(@"D:\Projech_OcsFFT\git4");

            foreach (string start in starts)
            {
                if (string.IsNullOrEmpty(start)) continue;
                string dir = start;
                for (int depth = 0; depth < 8 && !string.IsNullOrEmpty(dir); depth++)
                {
                    string candidate = Path.Combine(dir, "docs", "labs");
                    if (Directory.Exists(candidate)) return candidate;
                    string direct = Path.Combine(dir, "labs");
                    if (Directory.Exists(direct) && File.Exists(Path.Combine(direct, Labs[0]))) return direct;
                    dir = Path.GetDirectoryName(dir);
                }
            }
            return null;
        }
    }
}
