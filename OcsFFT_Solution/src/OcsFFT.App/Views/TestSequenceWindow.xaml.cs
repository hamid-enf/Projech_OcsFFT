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
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Automation;
using System.Threading.Tasks;
using Enf.OcsFFT.App.Services;

namespace Enf.OcsFFT.App.Views
{
    public partial class TestSequenceWindow : Window
    {
        private SequenceReport _lastReport;
        private bool _campaignStopRequested;
        private int _closed;
        private ScopeTapHub.Tap _scopeTap;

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
  # Live alternative (connect the scope tap first and set rate to the scope rate):
  # - acquire: {source: scope_tap, channels: [ch1]}
  # R175 (C3) - the wire steps (connect the serial console first):
  # - send: {text: *IDN?, checksum: none, terminator: lf}
  # - expect: {contains: ENF, timeout_ms: 1000}
";

        public TestSequenceWindow()
        {
            InitializeComponent();
            Editor.Text = ExampleSequence;
            LiveTapCheck.Checked += OnLiveTapChanged;
            LiveTapCheck.Unchecked += OnLiveTapChanged;
            Closed += delegate
            {
                System.Threading.Interlocked.Exchange(ref _closed, 1);
                _campaignStopRequested = true;
                ReleaseScopeTap();
            };
        }

        private void ReleaseScopeTap()
        {
            if (_scopeTap != null) { _scopeTap.Dispose(); _scopeTap = null; }
        }

        private void OnLiveTapChanged(object sender, RoutedEventArgs e)
        {
            if (LiveTapCheck.IsChecked == true)
            {
                if (_scopeTap == null) _scopeTap = ScopeTapHub.Subscribe();
                SetStatus("Scope tap connected; start acquisition and use source: scope_tap in an acquire step.", null);
            }
            else
            {
                ReleaseScopeTap();
                SetStatus("Scope tap disconnected. Simulation remains available.", null);
            }
        }

        private sealed class ScopeSequenceSource : ISequenceAcquisitionSource
        {
            private readonly TestSequenceWindow _owner;
            public ScopeSequenceSource(TestSequenceWindow owner) { _owner = owner; }

            private void RefuseClosedWindow()
            {
                if (System.Threading.Volatile.Read(ref _owner._closed) != 0)
                    throw new InvalidOperationException("Sequence window closed; Scope Tap acquisition is no longer available.");
            }

            public SequenceAcquisition Capture(int[] channels, int sampleCount, double sampleRateHz)
            {
                RefuseClosedWindow();
                if (sampleCount < 1 || sampleCount > ScopeTapHub.MaxRetainedMsoScratchSamples)
                    throw new InvalidOperationException("Scope Tap supports 1 to 65,536 samples per sequence acquisition.");
                ScopeTapRunHeader hdr = ScopeTapHub.Current;
                if (hdr == null || !hdr.Running || !(hdr.SampleRateHz > 0.0))
                    throw new InvalidOperationException("Scope Tap is idle; start the oscilloscope acquisition first.");
                foreach (int channel in channels)
                    if (channel < 0 || channel >= hdr.Channels || channel >= ScopeTapHub.Channels.Length)
                        throw new InvalidOperationException("A requested scope channel is not available.");

                long epoch = ScopeTapHub.MsoSubscriptionEpoch;
                var capture = new SequenceAcquisition { Provenance = "software epoch only; physical continuity unverified" };
                if (ScopeTapHub.IsPlanarFftActiveFor(hdr))
                {
                    double[][] analog;
                    double actualRate;
                    long end;
                    string refusal;
                    if (!ScopeTapHub.TrySnapshotPlanarMso(hdr, sampleCount, out analog, out actualRate, out end, out refusal))
                        throw new InvalidOperationException(refusal ?? "No synchronized planar samples available yet.");
                    capture.SampleRateHz = actualRate;
                    foreach (int channel in channels)
                    {
                        if (analog[channel] == null || analog[channel].Length != sampleCount)
                            throw new InvalidOperationException("Not enough synchronized samples on every requested channel.");
                        capture.Channels.Add(channel, analog[channel]);
                    }
                }
                else
                {
                    // A non-planar single-channel capture is safe; separate
                    // channel copies cannot prove synchronization.
                    if (channels.Length != 1)
                        throw new InvalidOperationException("Synchronized multi-channel Scope Tap requires the planar feed.");
                    var data = new double[sampleCount];
                    long end;
                    int copied = ScopeTapHub.Channels[channels[0]].SnapshotLatestForMeasurement(data, hdr, out end);
                    if (copied != sampleCount) throw new InvalidOperationException("Not enough contiguous samples yet.");
                    capture.SampleRateHz = hdr.SampleRateHz;
                    capture.Channels.Add(channels[0], data);
                }
                RefuseClosedWindow();
                if (!ReferenceEquals(hdr, ScopeTapHub.Current) || epoch != ScopeTapHub.MsoSubscriptionEpoch)
                    throw new InvalidOperationException("Scope source changed while copying; retry.");
                if (capture.SampleRateHz != sampleRateHz)
                    throw new InvalidOperationException("Sequence rate does not match the Scope Tap rate; set the YAML rate to the actual rate.");
                return capture;
            }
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
            // R206: the run-until campaign — Single run keeps the classic
            // one-shot path; every other combo entry loops the sequence
            // until the goal or the budget. The button doubles as the
            // STOP request between runs (a running sequence is never
            // aborted mid-flight — the verdict of a half-run is no
            // verdict).
            int policy = RunUntilCombo != null
                ? Math.Max(0, RunUntilCombo.SelectedIndex) : 0;
            RunUntilConfig config = null;
            if (policy > 0)
            {
                int n;
                int budget;
                if (!int.TryParse(RunUntilNBox != null
                        ? RunUntilNBox.Text.Trim() : "",
                        NumberStyles.Integer, CultureInfo.InvariantCulture,
                        out n)
                    || !int.TryParse(RunUntilBudgetBox != null
                        ? RunUntilBudgetBox.Text.Trim() : "",
                        NumberStyles.Integer, CultureInfo.InvariantCulture,
                        out budget))
                {
                    SetStatus("INVALID — the campaign target and budget "
                        + "must be integers.", FailBrush);
                    return;
                }
                try
                {
                    RunUntilMode mode = policy == 1
                        ? RunUntilMode.FailCount
                        : policy == 2 ? RunUntilMode.PassCount
                        : policy == 3 ? RunUntilMode.ConsecutivePass
                        : policy == 4 ? RunUntilMode.ConsecutiveFail
                        : policy == 5 ? RunUntilMode.PassCount
                        : RunUntilMode.FailCount;
                    config = new RunUntilConfig(mode,
                        policy <= 2 ? 1 : n, budget);
                }
                catch (ArgumentException ex)
                {
                    SetStatus("INVALID — " + ex.Message, FailBrush);
                    return;
                }
            }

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
            if (sequence.UsesScopeTap && _scopeTap == null)
            {
                SetStatus("Connect live scope tap and start acquisition before running this sequence.", FailBrush);
                return;
            }
            ISequenceAcquisitionSource liveSource = sequence.UsesScopeTap ? new ScopeSequenceSource(this) : null;
            // R175 (C3): the send/expect steps talk through the serial
            // console's wire when it is connected; without one they Error
            // honestly. The run is off the UI thread — an expect WAITS
            // (up to its timeout) and must never freeze the app.
            ISequenceWire wire = SequenceWireHost.TryCreate();
            var campaign = config != null
                ? new RunUntilCampaign(config) : null;
            ClearResults();
            LiveTapCheck.IsEnabled = false;
            _campaignStopRequested = false;
            RunButton.Content = config != null ? "Stop ■" : "Run ▶";
            if (campaign != null)
            {
                RunButton.Click -= OnRun;
                RunButton.Click += OnCampaignStopRequest;
            }
            try
            {
                if (campaign == null)
                {
                    RunButton.IsEnabled = false;
                    _lastReport = await Task.Run(delegate
                        { return sequence.Run(wire, liveSource); });
                }
                else
                {
                    while (true)
                    {
                        SequenceReport one = await Task.Run(delegate
                            { return sequence.Run(wire, liveSource); });
                        if (_closed != 0) return;
                        _lastReport = one;
                        RenderResults(one);
                        bool stopped = campaign.Record(one.Passed);
                        CampaignText.Text = campaign.StatusLine();
                        if (stopped || _campaignStopRequested)
                        {
                            break;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                ClearResults();
                SetStatus("Run failed — " + ex.Message, ErrorBrush);
                return;
            }
            finally
            {
                RunButton.Content = "Run ▶";
                RunButton.IsEnabled = true;
                LiveTapCheck.IsEnabled = true;
                if (campaign != null)
                {
                    RunButton.Click -= OnCampaignStopRequest;
                    RunButton.Click += OnRun;
                }
            }
            if (_closed != 0) return;
            RenderResults(_lastReport);
            SaveReportButton.IsEnabled = true;
            string tail;
            if (campaign != null)
            {
                tail = campaign.StatusLine() + " — "
                    + (campaign.Reason.Length > 0 ? campaign.Reason
                        : "stopped by the operator.");
                CampaignText.Text = campaign.StatusLine();
            }
            else if (_lastReport.GeneratedReports.Count > 0)
            {
                tail = "Run complete — the report step also captured "
                    + _lastReport.GeneratedReports.Count + " in-memory snapshot(s); "
                    + "Save HTML report… writes the FULL run.";
            }
            else
            {
                tail = "Run complete — " + _lastReport.Steps.Count + " step(s).";
            }
            SetStatus(tail, VerdictBrush(_lastReport));
        }

        // The STOP request between campaign runs (the button keeps its
        // click while a campaign loops; a running sequence is never
        // aborted mid-flight — the verdict of a half-run is no verdict).
        private void OnCampaignStopRequest(object sender,
            RoutedEventArgs e)
        {
            _campaignStopRequested = true;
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

        private void OnRunOfflineScpiSelfTest(object sender, RoutedEventArgs e)
        {
            string[] cmds = { "*IDN?", ":MEAS:VPP?", ":MEAS:FREQ?", ":CALC:DATA? SDATA", ":SYST:ERR?" };
            ResultsList.Items.Clear();
            for (int i = 0; i < cmds.Length; i++)
            {
                string resp = Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine.ExecuteOfflineScpiCommand(cmds[i], 3.3, 1000.0, false);
                // The twin answers every command, so a non-empty reply only proves the
                // parser ran. That is an execution record, not a passing measurement.
                bool replied = !string.IsNullOrWhiteSpace(resp);
                ResultsList.Items.Add(new StepRow(i + 1, cmds[i], replied ? "REPLIED" : "NO REPLY", resp));
            }
            StatusText.Text = "Offline Virtual SCPI Twin campaign finished (5 commands answered by the simulator).";
            SummaryText.Text = "IEEE 488.2 / SCPI-1999 virtual responder executed offline. No physical instrument "
                + "was commanded; these replies are simulated and were not compared against limit lines.";
        }

        private void OnRunAc3BatchReport(object sender, RoutedEventArgs e)
        {
            var m = Enf.OcsFFT.Core.Signals.AnalogDigitalPhaseAC3Engine.RunMotorTestsBatteryAndBusAc3(400.0, 1.5, true);
            var n = Enf.OcsFFT.Core.Signals.AnalogDigitalPhaseAC3Engine.RunAnalogNoiseAndLoopCompAc3(1000.0, 0.5, 35.0);
            ResultsList.Items.Clear();
            // Seeded simulation: report execution, not a measurement verdict.
            ResultsList.Items.Add(new StepRow(1, "IEEE 112 Motor Test (seeded sim)", "SIMULATED", m.Summary));
            ResultsList.Items.Add(new StepRow(2, "Type-III FRA & Noise (seeded sim)", "SIMULATED", n.Summary));
            string html = Enf.OcsFFT.Core.Signals.AnalogDigitalPhaseAC3Engine.BuildIeeeAbetHtmlReport("TestSequence IEEE Batch", "Industry / ABET", m.Summary + "\n" + n.Summary, "* TestSequence Bench");
            string outDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OcsFFT_Exports");
            System.IO.Directory.CreateDirectory(outDir);
            string htmlPath = System.IO.Path.Combine(outDir, "TestSequence_IEEE_Report.html");
            System.IO.File.WriteAllText(htmlPath, html, System.Text.Encoding.UTF8);
            StatusText.Text = "AC3 IEEE 112/1241 simulated batch + HTML exported -> " + htmlPath + " | " + ProLabsCompletion.SequencerStatus;
            SummaryText.Text = m.Summary + " | " + n.Summary;
        }
    }
}
