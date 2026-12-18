// =====================================================================
// ENF OcsFFT — App / Dialogs / SelfTestWindow.xaml.cs
// ---------------------------------------------------------------------------
// The in-app Test button (per the ENF brief): runs the core self-test
// suite live and streams the results. The suite is the exact same code
// the console runner executes (Core/SelfTestHost), so what you see here is
// what CI/console would report — no divergence, no fake results.
//
// R213 (ENF directive — the targeted run): the dialog picks a WORKBENCH
// SECTION (preselected to the section you are working in; the master
// run stays available). The log lines are BATCHED — one TextBox append
// per flush, never one marshalled append per line (the runner itself
// must not be a cost of the suite).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App.Dialogs
{
    public partial class SelfTestWindow : Window
    {
        // R213 (the targeted run): the last section picked this session —
        // the epoch's section is the first default ("Signal Lab").
        private static string _lastSection = "Signal Lab";

        // R213: batched output — marshalling every log line through the
        // dispatcher (and growing the TextBox per line) made the runner
        // itself a cost of the suite. Lines queue here; a 120 ms timer
        // flushes them in ONE append.
        private readonly SelfTestActivityJournal _activity = new SelfTestActivityJournal();
        private readonly Queue<string> _pending = new Queue<string>();
        private readonly object _pendingGate = new object();
        private DispatcherTimer _flushTimer;
        // R143: true while a run is active. The flush timer may
        // retire only when NO run is active — the old stop-on-
        // empty shape froze the view at the first >120 ms silent
        // stretch while the suite ran on unseen (his bench:
        // "stops somewhere different each time").
        private bool _running;

        public SelfTestWindow()
        {
            InitializeComponent();

            SectionCombo.Items.Add(AllSectionsItem);
            foreach (string section in SelfTestHost.Sections) SectionCombo.Items.Add(section);

            string preferred = PreferredSection();
            bool set = false;
            for (int i = 0; i < SectionCombo.Items.Count; i++)
            {
                if ((string)SectionCombo.Items[i] == preferred)
                {
                    SectionCombo.SelectedIndex = i;
                    set = true;
                    break;
                }
            }
            if (!set) SectionCombo.SelectedIndex = 0;

            _flushTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(120)
            };
            _flushTimer.Tick += OnFlushTimer;
            Closed += delegate { _flushTimer.Stop(); };
        }

        private const string AllSectionsItem = "All sections (master)";

        /// <summary>
        /// R213: the section you are working in. If exactly ONE tool window
        /// is open beside the main window, its section wins; otherwise the
        /// last section used this session.
        /// </summary>
        private static string PreferredSection()
        {
            var others = new List<Window>();
            foreach (Window window in Application.Current.Windows)
            {
                if (window is MainWindow || window is SelfTestWindow) continue;
                others.Add(window);
            }
            if (others.Count == 1)
            {
                string mapped = SectionOf(others[0]);
                if (mapped != null) return mapped;
            }
            return _lastSection ?? SelfTestHost.Sections[0];
        }

        /// <summary>Window type → workbench section (the R213 map).</summary>
        private static string SectionOf(Window window)
        {
            string name = window.GetType().Name;
            switch (name)
            {
                case "SignalLabWindow":
                case "ArbWaveEditorWindow":
                case "PatternOutWindow":
                case "FilterDesignerWindow":
                case "DspLabWindow":
                    return "Signal Lab";
                case "OscilloscopeWindow":
                case "MixedSignalWindow":
                case "DigitalScopeWindow":
                case "MeasurementSuiteWindow":
                    return "Oscilloscope";
                case "FftAnalyzerWindow":
                case "SpectrogramWindow":
                case "ScalogramWindow":
                    return "FFT & spectrum";
                case "LogicAnalyzerWindow":
                    return "Logic analyzer & decoders";
                case "CanAnalyzerWindow":
                    return "CAN bus";
                case "PowerLaboratoryWindow":
                    return "Power & machines";
                case "AudioAnalyzerWindow":
                    return "Audio & acoustics";
                case "ModulationAnalyzerWindow":
                case "EyeJitterWindow":
                case "FraAnalyzerWindow":
                case "ImpedanceAnalyzerWindow":
                case "CorrelationWindow":
                    return "RF, modulation & FRA";
                case "ScpiConsoleWindow":
                case "TestSequenceWindow":
                case "ScriptLabWindow":
                    return "Automation";
                case "DashboardWindow":
                    return "Console & serial";
                case "LabPlayerWindow":
                case "KeyboardMapWindow":
                    return "Platform & system";
                // R286: the simulator window maps to its own section, so
                // "Run" from the board simulator runs the simulator's battery
                // and nothing else -- the reason the section exists.
                case "SimulatorWindow":
                    return SelfTestHost.SimulatedBoardSection;
                // The Power Lab window runs the Power Lab battery — the
                // same one-window/one-section law as the simulator.
                case "PowerLabWindow":
                    return SelfTestHost.PowerLabSection;
                default:
                    return null;
            }
        }

        private void OnRun(object sender, RoutedEventArgs e)
        {
            if (_running) return;
            if (SectionCombo.SelectedItem == null)
            {
                SummaryText.Text = "Select a section explicitly before running. No suite was started.";
                SectionCombo.Focus();
                return;
            }
            string section = SectionCombo.SelectedItem as string;
            string filter = section == AllSectionsItem ? null : section;
            if (filter != null) _lastSection = filter;

            bool verbosePasses=VerbosePassCheck.IsChecked==true;
            VerbosePassCheck.IsEnabled=false;
            RunButton.IsEnabled = false;
            SummaryText.Text = filter == null
                ? "Running the master suite…"
                : "Running section '" + filter + "'…";
            Output.Clear();
            lock (_pendingGate) { _pending.Clear(); }
            _activity.Begin(filter);
            SectionCombo.IsEnabled = false;
            _flushTimer.Start();
            _running = true;

            // The suite runs off the UI thread; log lines queue and the
            // timer flushes them in batches (R213 — the runner itself must
            // not be a cost of the suite). The timer lives on the UI
            // thread only (Start/Stop never cross threads).
            Task.Run(delegate
            {
                SelfTestResult result = null;
                try
                {
                    long compactPasses=0;
                    result = SelfTestHost.RunAll(delegate(string line)
                    {
                        if(!verbosePasses&&line.StartsWith("  [PASS] ",StringComparison.Ordinal))
                        {
                            compactPasses++;
                            if(compactPasses%1000!=0) return;
                            line="[PROGRESS] "+compactPasses+" passed assertions (individual PASS lines suppressed; all checks executed)";
                        }
                        _activity.Observe(line);
                        lock (_pendingGate) { _pending.Enqueue(line); }
                    }, filter);
                }
                catch (Exception ex)
                {
                    string crash = "RUNNER CRASHED: " + ex;
                    _activity.Observe(crash);
                    lock (_pendingGate) { _pending.Enqueue(crash); }
                }

                SelfTestResult final = result;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _running = false;
                    _activity.Complete(final == null ? "Runner crashed; inspect full log"
                        : "Runner finished; passed=" + final.Passed + "; failed=" + final.Failed + "; skipped=" + final.SkippedCases);
                    FlushPending();
                    RunButton.IsEnabled = true;
                    VerbosePassCheck.IsEnabled=true;
                    SectionCombo.IsEnabled = true;
                    if (final == null)
                    {
                        SummaryText.Text = "Runner crashed — see log";
                        Log.Error("Self-test runner crashed");
                    }
                    else if (filter == null)
                    {
                        SummaryText.Text = "Master suite — Passed: " + final.Passed
                            + "   Failed: " + final.Failed;
                        Log.Info("Self-test master run finished. Passed: " + final.Passed
                            + "  Failed: " + final.Failed
                            + "  Skipped: " + final.SkippedCases);
                    }
                    else
                    {
                        SummaryText.Text = "Section '" + filter + "' — Passed: " + final.Passed
                            + "   Failed: " + final.Failed
                            + "   Skipped: " + final.SkippedCases;
                        Log.Info("Self-test section '" + filter + "' finished. Passed: "
                            + final.Passed + "  Failed: " + final.Failed
                            + "  Skipped: " + final.SkippedCases);
                    }
                }));
            });
        }

        private void OnFlushTimer(object sender, EventArgs e)
        {
            FlushPending();
            if (_running)
            {
                SummaryText.Text = _activity.Capture().Summary + " · elapsed time is not solver progress";
            }
            lock (_pendingGate)
            {
                if (!_running && _pending.Count == 0) _flushTimer.Stop();
            }
        }

        private void FlushPending()
        {
            StringBuilder batch = null;
            lock (_pendingGate)
            {
                if (_pending.Count == 0) return;
                batch = new StringBuilder();
                while (_pending.Count > 0)
                {
                    batch.AppendLine(_pending.Dequeue());
                }
            }
            // One append per batch — the TextBox never re-renders per line.
            Output.AppendText(batch.ToString());
        }

        private void OnShowActivity(object sender, RoutedEventArgs e)
        {
            new SelfTestActivityWindow(_activity) { Owner = this }.ShowDialog();
        }

        private void OnExportLogSnapshot(object sender, RoutedEventArgs e)
        {
            // The UI cannot flush while this event is copying Output.Text. Copy
            // the pending queue without consuming it so no worker output is lost.
            string visible = Output.Text;
            string[] pending;
            lock (_pendingGate) { pending = _pending.ToArray(); }
            var activity = _activity.Capture();
            var report = new StringBuilder();
            report.AppendLine("SELF-TEST LOG SNAPSHOT — NOT A NEW TEST RUN");
            report.AppendLine("The active runner, if any, continues independently. Later messages are not part of this export.");
            report.AppendLine("Observer and log queue are captured separately; this is a diagnostic snapshot, not an atomic execution trace.");
            report.AppendLine(activity.Describe());
            report.AppendLine("DISPLAYED RUNNER LOG");
            report.Append(visible);
            if (pending.Length > 0)
            {
                report.AppendLine();
                report.AppendLine("MESSAGES QUEUED BUT NOT YET DISPLAYED AT CAPTURE");
                foreach (string line in pending) report.AppendLine(line);
            }
            Enf.OcsFFT.App.Views.SupportedLibraryWindow.SaveReport(this,
                "Export current self-test log snapshot", "self-test-log-snapshot.txt", report.ToString(), false);
        }

        private void OnOutputChanged(object sender, TextChangedEventArgs e)
        {
            if (FollowLogCheck?.IsChecked == true) Output.ScrollToEnd();
        }
    }
}
