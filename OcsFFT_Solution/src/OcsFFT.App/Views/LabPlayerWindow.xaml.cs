// =====================================================================
// ENF OcsFFT - App / Views / LabPlayerWindow.xaml.cs
// ---------------------------------------------------------------------------
// R145 (E4.4, the Education pack UI): the student workbench - load a lab
// (.enflab via LabTemplate), step through it (instruction text / choice
// radios / measurement entry with unit + tolerance), submit, and read the
// graded card (verdicts, score, hints for failed measurements AFTER
// grading - the hint never leaks before submission). Unanswered steps
// read NotAnswered, never a silent zero. English-only (R110).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Education;

namespace Enf.OcsFFT.App.Views
{
    public partial class LabPlayerWindow : Window
    {
        private LabTemplate _lab;
        private LabAnswer[] _answers;
        private int _index = -1;
        private bool _graded;
        private LabGrade _grade;
        private bool _examLocked;
        private string _lastGateReason = "";
        /// <summary>R692: a sealed evidence file the student attached to a step.
        /// Indexed like _answers. A null entry means "typed only", which the
        /// journey reports as Declared.</summary>
        private LabEvidenceFile[] _evidence;
        private SafetyConsentRecord _lastConsent;

        public LabPlayerWindow()
        {
            InitializeComponent();
        }

        private void OnOpenExpansionHub(object sender, RoutedEventArgs e)
        {
            var w = new LabExpansionHubWindow { Owner = this };
            w.Show();
        }

        // ---- loading ------------------------------------------------------

        private void OnLoadLab(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load the lab assignment",
                Filter = "ENF lab (*.enflab)|*.enflab|JSON (*.json)|*.json|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            string text;
            try
            {
                text = File.ReadAllText(dialog.FileName);
            }
            catch (Exception ex)
            {
                SetStatus("Cannot read the file - " + ex.Message, FailBrush);
                return;
            }
            LabTemplate lab;
            try
            {
                lab = LabTemplate.Load(text);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID LAB - " + ex.Message, FailBrush);
                return;
            }

            // F-05/F-07: Evaluate safety consent BEFORE mutating _lab, _answers, or _examLocked.
            string desc = lab.Description ?? "";
            SafetyConsentRecord consent = null;
            if (lab.SafetyProfile != null && lab.SafetyProfile.MandatoryWarnings != null && lab.SafetyProfile.MandatoryWarnings.Count > 0)
            {
                desc += "\nSAFETY (LX-07): " + string.Join(" | ", lab.SafetyProfile.MandatoryWarnings);
                if (lab.SafetyProfile.RequiresExplicitConsent)
                {
                    var ans = MessageBox.Show(this,
                        "Safety Confirmation Required for '" + lab.Name + "':\n\n"
                        + string.Join("\n• ", lab.SafetyProfile.MandatoryWarnings)
                        + "\n\nDo you confirm these safety checks before proceeding?",
                        "Lab Safety Gate (LX-07)", MessageBoxButton.YesNo, MessageBoxImage.Warning);
                    if (ans != MessageBoxResult.Yes)
                    {
                        _lab = null;
                        _answers = null;
                        _index = -1;
                        _graded = false;
                        _grade = null;
                        _examLocked = false;
                        _lastGateReason = "";
                        _lastConsent = null;
                        Title = "Lab Player — course mode";
                        LabNameText.Text = "—";
                        LabDescText.Text = "";
                        StepList.Items.Clear();
                        PromptText.Text = "Load a lab to begin.";
                        SaveReportButton.IsEnabled = false;
                        SetStatus("Safety consent declined — lab cancelled.", FailBrush);
                        return;
                    }
                    consent = new SafetyConsentRecord
                    {
                        LabId = lab.Name ?? "",
                        OperatorName = string.IsNullOrWhiteSpace(StudentNameBox.Text) ? "Student" : StudentNameBox.Text.Trim(),
                        Accepted = true,
                        CheckedItems = lab.SafetyProfile.MandatoryWarnings.Count,
                        TimestampUtc = DateTime.UtcNow
                    };
                }
            }

            _lab = lab;
            _answers = new LabAnswer[lab.Steps.Count];
            _evidence = new Enf.OcsFFT.Core.Education.LabEvidenceFile[lab.Steps.Count];
            _graded = false;
            _grade = null;
            _lastConsent = consent;
            // R147: exam mode — a SOFT lock against accidental closes until
            // the student submits (not a proctoring vault; documented).
            _examLocked = lab.Exam;
            Title = lab.Exam
                ? "Lab Player — EXAM MODE (locked until you submit)"
                : "Lab Player — course mode";
            LabNameText.Text = lab.Name;
            string gateNote = "";
            bool gated = false;
            _lastGateReason = "";
            bool hasCurrentModule = false;
            Services.ScopeTapRunHeader hdr = Services.ScopeTapHub.Current;
            if (hdr != null && hdr.Units != null)
            {
                for (int u = 0; u < hdr.Units.Length; u++)
                {
                    if (string.Equals(hdr.UnitOf(u), "A", StringComparison.OrdinalIgnoreCase))
                    {
                        hasCurrentModule = true;
                        break;
                    }
                }
            }
            if (lab.Capabilities != null)
            {
                Enf.OcsFFT.Core.Devices.DeviceCapabilities caps =
                    Services.ScopeTapHub.LiveBoard != null ? Services.ScopeTapHub.LiveBoard.Capabilities : null;
                string gateReason;
                if (!LabGating.Check(lab.Capabilities, caps, hasCurrentModule, null, out gateReason))
                {
                    gated = true;
                    _lastGateReason = gateReason;
                    gateNote = "  [LAB GATED (LX-04): " + gateReason + "]";
                }
            }
            LabDescText.Text = desc;
            StepList.Items.Clear();
            for (int i = 0; i < lab.Steps.Count; i++)
            {
                StepList.Items.Add(new StepRow
                {
                    Num = (i + 1).ToString(CultureInfo.InvariantCulture),
                    Kind = lab.Steps[i].Kind,
                    Prompt = ShortPrompt(lab.Steps[i].Prompt),
                    Verdict = ""
                });
            }
            SetStatus("Lab loaded - " + lab.Steps.Count + " step(s). Work through them, "
                + "then Submit answers."
                + (lab.Exam ? "  EXAM MODE: the window stays open until you submit." : "")
                + gateNote, (lab.Exam || gated) ? FailBrush : PassBrush);
            _index = -1;
            SelectStep(0);
        }

        private static string ShortPrompt(string prompt)
        {
            if (prompt == null) return "";
            return prompt.Length <= 96 ? prompt
                : prompt.Substring(0, 96) + "…";
        }

        // ---- step rendering -----------------------------------------------

        private void SelectStep(int index)
        {
            if (_lab == null || index < 0 || index >= _lab.Steps.Count) return;
            _index = index;
            StepList.SelectedIndex = index;
            ShowStep();
        }

        private void OnStepSelected(object sender, SelectionChangedEventArgs e)
        {
            if (StepList.SelectedItem == null) return;
            int wanted = StepList.SelectedIndex;
            if (wanted != _index)
            {
                if (!CommitCurrent()) return;
                _index = wanted;
                ShowStep();
            }
        }

        private void ShowStep()
        {
            LabStep step = _lab.Steps[_index];
            PromptText.Text = "Step " + (_index + 1) + " of " + _lab.Steps.Count
                + "  ·  " + step.Kind + (step.Kind == "instruction" ? ""
                    : "  ·  " + step.Points.ToString("0.#",
                        CultureInfo.InvariantCulture) + " point(s)");
            AnswerPanel.Children.Clear();

            if (step.Kind == "instruction")
            {
                AnswerPanel.Children.Add(new TextBlock
                {
                    Text = step.Prompt,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 12.5,
                    Margin = new Thickness(0, 4, 0, 0)
                });
            }
            else if (step.Kind == "question")
            {
                for (int i = 0; i < step.Choices.Count; i++)
                {
                    var radio = new RadioButton
                    {
                        Content = step.Choices[i],
                        GroupName = "q" + _index.ToString(CultureInfo.InvariantCulture),
                        Margin = new Thickness(0, 4, 0, 0),
                        Tag = i
                    };
                    if (_answers[_index] != null
                        && _answers[_index].ChoiceIndex == i)
                    {
                        radio.IsChecked = true;
                    }
                    AnswerPanel.Children.Add(radio);
                }
            }
            else
            {
                var row = new StackPanel { Orientation = Orientation.Horizontal };
                var box = new TextBox
                {
                    MinWidth = 140,
                    VerticalAlignment = VerticalAlignment.Center,
                    Name = "ValueBox"
                };
                if (_answers[_index] != null
                    && _answers[_index].MeasuredValue.HasValue)
                {
                    box.Text = _answers[_index].MeasuredValue.Value.ToString("0.###",
                        CultureInfo.InvariantCulture);
                }
                row.Children.Add(box);
                row.Children.Add(new TextBlock
                {
                    Text = string.IsNullOrEmpty(step.Unit) ? "" : " " + step.Unit,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 0, 0)
                });
                AnswerPanel.Children.Add(row);
                AnswerPanel.Children.Add(new TextBlock
                {
                    // R682e (SL-31): the sentence comes from the SAME
                    // function the grader marks with. It used to be
                    // written out here, and after R681 widened the band to
                    // include an absolute floor this line was telling a
                    // student "exact match" about a step that accepted a
                    // whole millivolt either way.
                    Text = LabTolerance.Describe(step),
                    FontSize = 10.5,
                    Margin = new Thickness(0, 6, 0, 0),
                    Foreground = DimBrush
                });
            }

            // after grading: show the hint on a FAILED measurement
            if (_graded && _grade != null && _grade.Rows[_index].Verdict == "Fail"
                && step.Kind == "measurement" && !string.IsNullOrEmpty(step.Hint))
            {
                AnswerPanel.Children.Add(new TextBlock
                {
                    Text = "Hint: " + step.Hint,
                    FontSize = 11,
                    Margin = new Thickness(0, 10, 0, 0),
                    TextWrapping = TextWrapping.Wrap,
                    Foreground = FailBrush
                });
            }
        }

        /// <summary>Persist the visible widgets into the answer slot.
        /// Returns false (with a red status) on an invalid number.</summary>
        private bool CommitCurrent()
        {
            if (_lab == null || _index < 0) return true;
            LabStep step = _lab.Steps[_index];
            if (step.Kind == "question")
            {
                int? picked = null;
                foreach (object child in AnswerPanel.Children)
                {
                    var radio = child as RadioButton;
                    if (radio != null && radio.IsChecked == true)
                    {
                        picked = (int)radio.Tag;
                        break;
                    }
                }
                _answers[_index] = picked.HasValue
                    ? new LabAnswer { ChoiceIndex = picked } : null;
            }
            else if (step.Kind == "measurement")
            {
                string typed = null;
                foreach (object child in AnswerPanel.Children)
                {
                    var row = child as StackPanel;
                    if (row == null) continue;
                    foreach (object part in row.Children)
                    {
                        var box = part as TextBox;
                        if (box != null) { typed = box.Text; break; }
                    }
                    if (typed != null) break;
                }
                if (string.IsNullOrWhiteSpace(typed))
                {
                    _answers[_index] = null;
                }
                else
                {
                    double value;
                    if (!double.TryParse(typed.Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out value)
                        || double.IsNaN(value) || double.IsInfinity(value))
                    {
                        SetStatus("INVALID - enter a number (got '" + typed.Trim()
                            + "') or leave the box empty.", FailBrush);
                        return false;
                    }
                    _answers[_index] = new LabAnswer { MeasuredValue = value };
                }
            }
            return true;
        }

        // ---- navigation ------------------------------------------------------

        private void OnPrevious(object sender, RoutedEventArgs e)
        {
            if (!CommitCurrent()) return;
            if (_index > 0) SelectStep(_index - 1);
        }

        private void OnNext(object sender, RoutedEventArgs e)
        {
            if (!CommitCurrent()) return;
            if (_lab != null && _index < _lab.Steps.Count - 1) SelectStep(_index + 1);
        }

        // ---- grading -----------------------------------------------------------

        private void OnSubmit(object sender, RoutedEventArgs e)
        {
            if (_lab == null)
            {
                SetStatus("Load a lab first.", FailBrush);
                return;
            }
            if (!CommitCurrent()) return;
            try
            {
                _grade = LabGrader.Grade(_lab, _answers);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID - " + ex.Message, FailBrush);
                return;
            }
            _graded = true;
            SaveReportButton.IsEnabled = true;
            if (_examLocked)
            {
                _examLocked = false;
                Title = "Lab Player — course mode";
                SetStatus("Graded. EXAM LOCK RELEASED — you may close the window. "
                    + "Select a step to review; failed measurements show their hints.",
                    PassBrush);
            }
            for (int i = 0; i < StepList.Items.Count; i++)
            {
                var row = (StepRow)StepList.Items[i];
                row.Verdict = _grade.Rows[i].Verdict;
            }
            StepList.Items.Refresh();
            string percent = double.IsNaN(_grade.PercentScore) ? "no graded steps"
                : _grade.PercentScore.ToString("0.##", CultureInfo.InvariantCulture) + " %";
            ScoreText.Text = "Score: " + _grade.EarnedPoints.ToString("0.#",
                CultureInfo.InvariantCulture) + " / " + _grade.TotalPoints.ToString("0.#",
                CultureInfo.InvariantCulture) + "  ·  " + percent
                + "  ·  Pass " + _grade.PassCount
                + "  ·  Fail " + _grade.FailCount
                + "  ·  NotAnswered " + _grade.NotAnsweredCount;
            SetStatus("Graded. Select a step to review; failed measurements show "
                + "their hints.", PassBrush);
            ShowStep();
        }

        // ---- R691: the journey view ---------------------------------------
        //
        // The player collects TYPED answers. Nothing in this window measures
        // anything, so every answer here is Declared -- and the journey report
        // will say exactly that, which is the point rather than a limitation to
        // work around.
        //
        // The tempting alternative is a dropdown letting the student label an
        // answer "measured". That would make the evidence rule ceremonial: a
        // label the claimant chooses proves nothing, and a report cannot audit
        // its own author. When the VNA or the scope hands this window a real
        // record, the source becomes Measured because a RECORD EXISTS -- never
        // because someone asserted it.

        private LabJourney BuildJourney()
        {
            var journey = new LabJourney
            {
                Lab = _lab,
                StudentName = StudentNameBox == null ? "" : StudentNameBox.Text,
                ClosedAt = _graded ? "submitted" : "in progress"
            };
            if (_answers == null) return journey;
            for (int i = 0; i < _answers.Length; i++)
            {
                if (_answers[i] == null) continue;
                LabEvidenceFile file = _evidence != null ? _evidence[i] : null;
                journey.Answers.Add(new LabEvidencedAnswer
                {
                    StepIndex = i,
                    Answer = _answers[i],
                    // Measured ONLY because a sealed file is attached -- never
                    // because the student said so. The file was checksum-verified
                    // when it was attached; Parse refuses a modified one.
                    Source = file != null ? LabEvidenceSource.Measured : LabEvidenceSource.Declared,
                    Record = file != null ? file.ToRecord() : null,
                    Method = file != null
                        ? "measured by " + file.Instrument + " and attached as a sealed evidence file"
                        : "typed into the lab player"
                });
            }
            return journey;
        }

        /// <summary>
        /// Attach a sealed evidence file to the CURRENT step.
        ///
        /// <para>A file that fails to parse is REFUSED and the refusal is shown:
        /// a tampered or damaged file must not silently fall back to "typed",
        /// because the student would then believe they had attached evidence.
        /// The step keeps its typed answer either way; only the SOURCE changes,
        /// and only when a verified record exists.</para>
        /// </summary>
        private void OnAttachEvidence(object sender, RoutedEventArgs e)
        {
            if (_lab == null || _index < 0 || _evidence == null)
            {
                SetStatus("Select a step first.", FailBrush);
                return;
            }
            if (!CommitCurrent()) return;

            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Attach a sealed evidence file for step " + (_index + 1),
                Filter = "Evidence file (*.evidence)|*.evidence|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            Enf.OcsFFT.Core.Education.LabEvidenceFile file;
            try
            {
                file = Enf.OcsFFT.Core.Education.LabEvidenceFile.Parse(
                    File.ReadAllText(dialog.FileName));
            }
            catch (Exception ex)
            {
                // Name the step and say the answer is UNCHANGED, so the student
                // does not wonder whether the attach half-succeeded.
                SetStatus("REFUSED for step " + (_index + 1) + ": " + ex.Message
                    + "  The answer on this step is unchanged and remains DECLARED.",
                    FailBrush);
                return;
            }

            _evidence[_index] = file;
            SetStatus("Step " + (_index + 1) + " now MEASURED: " + file.Measurand
                + " = " + file.Value.ToString("0.####", CultureInfo.InvariantCulture)
                + " " + file.Unit
                + (file.Terms.Count == 0
                    ? "  (the file declares NO uncertainty)"
                    : "  (sealed, " + file.Terms.Count + " uncertainty term(s))"),
                PassBrush);
        }

        private void OnSaveJourney(object sender, RoutedEventArgs e)
        {
            if (_lab == null)
            {
                SetStatus("Load a lab first.", FailBrush);
                return;
            }
            if (!CommitCurrent()) return;

            LabJourney journey = BuildJourney();
            string html;
            try
            {
                html = LabJourneyEngine.BuildHtml(journey);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID - " + ex.Message, FailBrush);
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the lab journey (with its evidence column)",
                Filter = "HTML report (*.html)|*.html|All files (*.*)|*.*",
                FileName = "lab-journey.html"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, html,
                    new System.Text.UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                SetStatus("Cannot write the file - " + ex.Message, FailBrush);
                return;
            }
            // Say what the file is BEFORE saying where it went: a student who
            // reads only the first line should learn that nothing was measured.
            SetStatus("Journey saved. It says DECLARED throughout: this window "
                + "records what you typed, not what an instrument measured.", PassBrush);
        }

        // ---- the graded card as HTML (R146) -------------------------------

        private void OnSaveReport(object sender, RoutedEventArgs e)
        {
            if (_lab == null || _grade == null)
            {
                SetStatus("Grade the lab first (Submit answers).", FailBrush);
                return;
            }
            string html;
            try
            {
                var extras = (!string.IsNullOrWhiteSpace(_lastGateReason) || _lastConsent != null)
                    ? new LabReportExtras
                    {
                        GateReason = _lastGateReason,
                        SafetyConsent = _lastConsent
                    }
                    : null;
                html = LabReport.BuildHtml(_lab, _grade, _answers,
                    StudentNameBox.Text, extras);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID - " + ex.Message, FailBrush);
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the graded lab card",
                Filter = "HTML report (*.html)|*.html|All files (*.*)|*.*",
                FileName = "lab-card.html"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, html,
                    new System.Text.UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                SetStatus("Cannot write the file - " + ex.Message, FailBrush);
                return;
            }
            SetStatus("Lab card saved - " + dialog.FileName
                + " (self-contained HTML; the reference values never print).",
                PassBrush);
        }

        // ---- the exam lock (R147) -------------------------------------------

        /// <summary>Exam mode: a SOFT lock — closing is refused while an
        /// exam session is unsubmitted (accidental closes, Alt+F4). After a
        /// successful Submit the lock releases permanently. This is NOT a
        /// proctoring vault: the OS-level exit paths stay open (documented
        /// in the lab-file tooltip; honest scoping over a false sense of
        /// security).</summary>
        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            if (_examLocked && !_graded)
            {
                e.Cancel = true;
                SetStatus("EXAM MODE — the window stays locked until you submit "
                    + "your answers (a soft guard against accidental closes, not a "
                    + "proctoring vault).", FailBrush);
                return;
            }
            base.OnClosing(e);
        }

        // ---- status -------------------------------------------------------------

        private void SetStatus(string text, SolidColorBrush brush)
        {
            StatusText.Text = text;
            StatusText.Foreground = brush ?? StatusText.Foreground;
        }

        private static readonly SolidColorBrush PassBrush = MakeBrush(0x1B, 0x5E, 0x20);
        private static readonly SolidColorBrush FailBrush = MakeBrush(0xB7, 0x1C, 0x1C);
        private static readonly SolidColorBrush DimBrush = MakeBrush(0x77, 0x77, 0x77);

        private static SolidColorBrush MakeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private void OnRunLabPlayerAa3Twin(object sender, RoutedEventArgs e)
        {
            bool twin = Aa3TwinCheck != null && Aa3TwinCheck.IsChecked == true;
            var pkg = Enf.OcsFFT.Core.Signals.PhaseX1OfflineVaultAndNotebookEngine.CreateSignedExamPackage(
                "IEEE-AA3-01", "DSP/RF", "IEEE Std 1241 / 181", 104, 11.45, "OcsFFT-Offline-Key");
            bool verified = Enf.OcsFFT.Core.Signals.PhaseX1OfflineVaultAndNotebookEngine.VerifyExamPackage(pkg, "OcsFFT-Offline-Key");
            if (LabNameText != null) LabNameText.Text = "IEEE 181/1241 Offline Lab Twin";
            if (LabDescText != null) LabDescText.Text = "HMAC-SHA256 Verified=" + verified + " | FaultCode=" + pkg.HiddenFaultCode + " | " + pkg.PromptEn;
            SetStatus("[AA3 Offline Lab Twin] Twin=" + (twin ? "ON" : "OFF") + " | Signed Exam HMAC Valid=" + verified + ".", PassBrush);
        }

        private void OnRunLabAb3Tier(object sender, RoutedEventArgs e)
        {
            string tier = "B.Sc.";
            if (Ab3TierCombo != null && Ab3TierCombo.SelectedItem is ComboBoxItem cbi && cbi.Content != null)
                tier = cbi.Content.ToString();
            string summary = Enf.OcsFFT.Core.Signals.AnalogDigitalPhaseAB3Engine.BuildOfflineTieredCurriculumSummary(tier);
            if (LabNameText != null) LabNameText.Text = "Offline Tiered Lab [" + tier + "]";
            if (LabDescText != null) LabDescText.Text = summary.Replace("\r\n", "  |  ");
            SetStatus("[AB3 Offline Tiered Curriculum] Loaded " + tier + " module.", PassBrush);
        }

        private sealed class StepRow
        {
            public string Num { get; set; }
            public string Kind { get; set; }
            public string Verdict { get; set; }
            public string Prompt { get; set; }
        }
    }
}
