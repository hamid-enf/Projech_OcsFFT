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
        // Stopwatch timestamps are monotonic; a clock adjustment must not imply a stalled run.
        private readonly System.Diagnostics.Stopwatch _runClock = new System.Diagnostics.Stopwatch();
        private long _lastActivityTicks;
        private string _activeOperation = "Waiting for first runner message";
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
                default:
                    return null;
            }
        }

        private void OnRun(object sender, RoutedEventArgs e)
        {
            string section = SectionCombo.SelectedItem as string;
            string filter = section == AllSectionsItem ? null : section;
            if (filter != null) _lastSection = filter;

            RunButton.IsEnabled = false;
            SummaryText.Text = filter == null
                ? "Running the master suite…"
                : "Running section '" + filter + "'…";
            Output.Clear();
            lock (_pendingGate) { _pending.Clear(); }
            _runClock.Restart();
            lock (_pendingGate)
            {
                _lastActivityTicks = 0;
                _activeOperation = "Waiting for first runner message";
            }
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
                    result = SelfTestHost.RunAll(delegate(string line)
                    {
                        lock (_pendingGate)
                        {
                            _pending.Enqueue(line);
                            _lastActivityTicks = _runClock.ElapsedTicks;
                            string operation = line?.TrimStart();
                            if (operation != null && (operation.StartsWith("[RUN]", StringComparison.Ordinal)
                                || operation.StartsWith("[WORK]", StringComparison.Ordinal)))
                                _activeOperation = operation;
                        }
                    }, filter);
                }
                catch (Exception ex)
                {
                    lock (_pendingGate)
                    {
                        _pending.Enqueue("RUNNER CRASHED: " + ex);
                    }
                }

                SelfTestResult final = result;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _running = false;
                    _runClock.Stop();
                    FlushPending();
                    RunButton.IsEnabled = true;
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
                string operation;
                long lastActivity;
                lock (_pendingGate)
                {
                    operation = _activeOperation;
                    lastActivity = _lastActivityTicks;
                }
                double quietSeconds = Math.Max(0, (_runClock.ElapsedTicks - lastActivity)
                    / (double)System.Diagnostics.Stopwatch.Frequency);
                SummaryText.Text = "Running · elapsed " + _runClock.Elapsed.ToString(@"hh\:mm\:ss")
                    + " · last log " + quietSeconds.ToString("F0") + " s ago · " + operation
                    + " · elapsed time is not solver progress";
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

        private void OnOutputChanged(object sender, TextChangedEventArgs e)
        {
            Output.ScrollToEnd();
        }
    }
}
