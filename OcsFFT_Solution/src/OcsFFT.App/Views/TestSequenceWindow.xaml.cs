// =====================================================================
// ENF OcsFFT — App / Views / TestSequenceWindow.xaml.cs
// ---------------------------------------------------------------------------
// R122 (E3.2/E3.3 UI): the ATE workbench window. The YAML test sequences
// (R120/R120c engine) and the HTML report (R121 engine), reachable in
// the app: Load a sequence file or paste one, Validate (load-time
// refusals are plain-language — never a silent misparse), Run (Ctrl+Enter)
// and read the EVERY-STEP results table — NotRun and Error rows included,
// nothing hidden — then Save HTML report… (the self-contained document).
// English-only product (R110).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Core.Automation;
using System.Threading.Tasks;
using Enf.OcsFFT.App.Services;

namespace Enf.OcsFFT.App.Views
{
    public partial class TestSequenceWindow : Window
    {
        private SequenceReport _lastReport;

        // the preloaded example — the mirrored R120 golden: vpp = 6.6 exact
        // on the coherent 1 kHz tone @ 100 kHz, 101 in-mask samples, plus
        // an in-memory `report` snapshot step (R121)
        private const string ExampleSequence = @"
name: sine-check
rate: 100000
samples: 10000
steps:
  - acquire:
      channels: [ch1]
      ch1.freq: 1000
      ch1.amp: 3.3
  - measure: {channel: ch1, metric: vpp, as: vpp1}
  - assert: {value: vpp1, op: ~=, limit: 6.6, tolerance: 0.001}
  - mask:
      channel: ch1
      segments:
        - {start: 0.0, end: 0.001, min: -4.0, max: 4.0}
  - report: {}
  # R175 (C3) - the wire steps (connect the serial console first):
  # - send: {text: "*IDN?", checksum: none, terminator: lf}
  # - expect: {contains: "ENF", timeout_ms: 1000}
";

        public TestSequenceWindow()
        {
            InitializeComponent();
            Editor.Text = ExampleSequence;
        }

        // ---- toolbar ---------------------------------------------------

        private void OnLoad(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load a YAML test sequence",
                Filter = "YAML sequence (*.yaml;*.yml;*.txt)|*.yaml;*.yml;*.txt|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                Editor.Text = File.ReadAllText(dialog.FileName);
                ClearResults();
                SetStatus("Loaded — " + Path.GetFileName(dialog.FileName), null);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot load the sequence",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnSaveSequence(object sender, RoutedEventArgs e)
        {
            // R122c: the save half of the round-trip (ENF tried it — the
            // window only offered Save HTML report before).
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the sequence",
                Filter = "YAML sequence (*.yaml)|*.yaml|YAML sequence (*.yml)|*.yml|Text file (*.txt)|*.txt",
                FileName = "sequence.yaml"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, Editor.Text);
                SetStatus("Sequence saved — " + dialog.FileName, PassBrush);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot save the sequence",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnValidate(object sender, RoutedEventArgs e)
        {
            TestSequence sequence;
            try
            {
                sequence = TestSequence.Load(Editor.Text);
            }
            catch (Exception ex)
            {
                // the UI boundary never crashes (catch #26): plain-language
                // refusals AND unexpected engine faults both land here —
                // root fixes live in Core with regression tests.
                SetStatus("INVALID — " + ex.Message, FailBrush);
                return;
            }
            SetStatus("Valid — " + sequence.Steps.Count + " step(s) · "
                + sequence.RateHz.ToString("0.#", CultureInfo.InvariantCulture) + " Hz · "
                + sequence.Samples.ToString(CultureInfo.InvariantCulture) + " samples",
                PassBrush);
        }

        private async void OnRun(object sender, RoutedEventArgs e)
        {
            TestSequence sequence;
            try
            {
                sequence = TestSequence.Load(Editor.Text);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID — " + ex.Message, FailBrush);
                return;
            }
            // R175 (C3): the send/expect steps talk through the serial
            // console's wire when it is connected; without one they Error
            // honestly. The run is off the UI thread — an expect WAITS
            // (up to its timeout) and must never freeze the app.
            ISequenceWire wire = SequenceWireHost.TryCreate();
            RunButton.IsEnabled = false;
            try
            {
                _lastReport = await Task.Run(delegate { return sequence.Run(wire); });
            }
            finally
            {
                RunButton.IsEnabled = true;
            }
            RenderResults(_lastReport);
            SaveReportButton.IsEnabled = true;
            if (_lastReport.GeneratedReports.Count > 0)
            {
                SetStatus("Run complete — the report step also captured "
                    + _lastReport.GeneratedReports.Count + " in-memory snapshot(s); "
                    + "Save HTML report… writes the FULL run.", VerdictBrush(_lastReport));
            }
            else
            {
                SetStatus("Run complete — " + _lastReport.Steps.Count + " step(s).",
                    VerdictBrush(_lastReport));
            }
        }

        private void OnSaveReport(object sender, RoutedEventArgs e)
        {
            if (_lastReport == null) return;
            string baseName = _lastReport.Name.Length > 0 ? _lastReport.Name : "enf-report";
            foreach (char c in Path.GetInvalidFileNameChars())
            {
                baseName = baseName.Replace(c, '-');
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the HTML report",
                Filter = "HTML report (*.html)|*.html|HTML report (*.htm)|*.htm",
                FileName = baseName + ".html"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, HtmlReport.FromRun(_lastReport));
                SetStatus("Report saved — " + dialog.FileName
                    + " (self-contained: open it in any browser, offline).", PassBrush);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Cannot save the report",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            }
        }

        private void OnWindowKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
            {
                OnRun(null, e);
                e.Handled = true;
            }
        }

        // ---- rendering ---------------------------------------------------

        private void RenderResults(SequenceReport report)
        {
            ResultsList.Items.Clear();
            ValuesPanel.Children.Clear();
            foreach (SequenceStepResult step in report.Steps)
            {
                var row = new StepRow(step.Index,
                    step.Kind + " — " + step.Label,
                    StatusWord(step.Status), step.Detail);
                var item = new ListViewItem
                {
                    Content = row,
                    Foreground = StatusBrush(step.Status)
                };
                ResultsList.Items.Add(item);
            }
            SummaryText.Text = report.Summary();
            SummaryText.Foreground = VerdictBrush(report);
            foreach (KeyValuePair<string, double> value in report.Values)
            {
                var chip = new Border
                {
                    BorderBrush = BrushBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(9),
                    Padding = new Thickness(9, 1, 9, 2),
                    Margin = new Thickness(0, 0, 6, 0),
                    Child = new TextBlock
                    {
                        Text = value.Key + " = "
                            + value.Value.ToString("R", CultureInfo.InvariantCulture)
                    }
                };
                ValuesPanel.Children.Add(chip);
            }
        }

        private void ClearResults()
        {
            _lastReport = null;
            ResultsList.Items.Clear();
            ValuesPanel.Children.Clear();
            SummaryText.Text = "";
            SaveReportButton.IsEnabled = false;
        }

        private void SetStatus(string text, SolidColorBrush brush)
        {
            StatusText.Text = text;
            StatusText.Foreground = brush ?? StatusText.Foreground;
        }

        private static string StatusWord(SequenceStatus status)
        {
            switch (status)
            {
                case SequenceStatus.Pass: return "pass";
                case SequenceStatus.Fail: return "fail";
                case SequenceStatus.Error: return "error";
                default: return "not-run";
            }
        }

        private static SolidColorBrush StatusBrush(SequenceStatus status)
        {
            switch (status)
            {
                case SequenceStatus.Pass: return PassBrush;
                case SequenceStatus.Fail: return FailBrush;
                case SequenceStatus.Error: return ErrorBrush;
                default: return NotRunBrush;
            }
        }

        /// <summary>The overall verdict colour: Error > Fail > NotRun > Pass.</summary>
        private static SolidColorBrush VerdictBrush(SequenceReport report)
        {
            if (report.ErrorCount > 0) return ErrorBrush;
            if (report.FailCount > 0) return FailBrush;
            if (!report.Passed) return NotRunBrush;
            return PassBrush;
        }

        // the palette mirrors the R121 HTML report exactly
        private static readonly SolidColorBrush PassBrush = MakeBrush(0x1B, 0x5E, 0x20);
        private static readonly SolidColorBrush FailBrush = MakeBrush(0xB7, 0x1C, 0x1C);
        private static readonly SolidColorBrush ErrorBrush = MakeBrush(0xE6, 0x51, 0x00);
        private static readonly SolidColorBrush NotRunBrush = MakeBrush(0x28, 0x35, 0x93);
        private static readonly SolidColorBrush BrushBorder = MakeBrush(0x99, 0x99, 0x99);

        private static SolidColorBrush MakeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        /// <summary>One results-table row (property names bind the GridView).</summary>
        private sealed class StepRow
        {
            public int Number { get; private set; }
            public string Step { get; private set; }
            public string Status { get; private set; }
            public string Detail { get; private set; }

            public StepRow(int number, string step, string status, string detail)
            {
                Number = number;
                Step = step;
                Status = status;
                Detail = detail;
            }
        }
    }
}
