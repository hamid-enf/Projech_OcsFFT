// =====================================================================
// ENF OcsFFT — App / Views / ScriptLabWindow.xaml.cs
// ---------------------------------------------------------------------------
// R178 (E3.7): the in-app script editor — the last open generation gap
// (G13 / D4 / 3.7): drive instruments, automate captures, without
// leaving the app. A thin shell around the Core ScriptHost (which owns
// every rule — the skeleton, the guard, the honest outcomes); this
// window owns the EDITOR, the worker thread and the marshalling.
//
// THREADING (the R75 doctrine + the R116 engine contract):
//   * Run executes ScriptHost.Run on a WORKER TASK — the UI never
//     freezes; Run disables itself, Stop enables itself meanwhile;
//   * the completion continuation runs on the UI scheduler (the UI
//     thread NEVER waits synchronously on the script — that is the
//     deadlock rule when the script marshals onto the UI thread);
//   * Log marshals asynchronously (BeginInvoke — the script never
//     blocks on the display);
//   * Scpi marshals SYNCHRONOUSLY onto the UI thread that owns the
//     ScpiEngine (single-threaded by the R116 contract) and blocks the
//     script until the response returns — safe because the UI thread
//     is free (it is not waiting on the script);
//   * Stop sets a volatile flag only — the guard cancels the script at
//     its next api call (cooperative, no Thread.Abort).
// =====================================================================
// R282at-B41 (migration stage B): on net10.0-windows this window is an
// honest inert shell - the script engine (Core's ScriptHost, the in-box
// CodeDom compiler) is Framework-only; every script-typed member carries
// #if !NET10_0_OR_GREATER. His daily net472 build keeps the full engine.
// =====================================================================

using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Enf.OcsFFT.Core.Automation;

namespace Enf.OcsFFT.App.Views
{
    public partial class ScriptLabWindow : Window
    {
        private readonly ScpiEngine _engine;
#if !NET10_0_OR_GREATER
        private readonly ScriptApi _api;
#endif
        private bool _running;

        public ScriptLabWindow(IScpiInstrument instrument)
        {
            if (instrument == null) throw new ArgumentNullException("instrument");
            InitializeComponent();
            _engine = new ScpiEngine(instrument);
#if !NET10_0_OR_GREATER
            _api = new ScriptApi(this, _engine);
            ScriptBox.Text = ExampleScript;
            AppendOutput("Script Lab ready — C# 5 scripts drive the oscilloscope through SCPI.");
#else
            ScriptBox.Text = ExampleScript;
            AppendOutput("Script Lab — the script engine is OFF on the .NET 10 pilot (stage B: the in-box compiler is Framework-only). The net472 build runs scripts.");
#endif
        }

        /// <summary>The starter script (C# 5: no string interpolation).</summary>
        private const string ExampleScript =
            "// Script Lab — the 'app' surface:\n"
            + "//   app.Log(text)            one line to the output\n"
            + "//   app.Scpi(command)        drive the scope (queries return string)\n"
            + "//   app.Sleep(milliseconds)  wait, Stop-aware\n"
            + "//   app.StopRequested        true after the Stop button\n"
            + "app.Log(\"hello from the script\");\n"
            + "string idn = app.Scpi(\"*IDN?\");\n"
            + "app.Log(\"identity: \" + idn);\n"
            + "app.Scpi(\"ACQuire:RUN\");\n"
            + "app.Sleep(500);\n"
            + "app.Log(\"VDC(CH1) = \" + app.Scpi(\"MEAS:VOLTage:DC? CH1\"));\n"
            + "app.Scpi(\"ACQuire:STOP\");\n"
            + "app.Log(\"done\");\n";

        // ------------------------------------------------------------------
        // Run / Stop
        // ------------------------------------------------------------------
        private void OnRun(object sender, RoutedEventArgs e)
        {
#if !NET10_0_OR_GREATER
            if (_running) return;
            OutputBox.Clear();
            SetRunning(true);
            StatusText.Text = "running…";
            string source = ScriptBox.Text;

            Task<ScriptOutcome> run = Task.Run(delegate
            {
                return ScriptHost.Run(source, _api);
            });
            run.ContinueWith(OnRunFinished, TaskScheduler.FromCurrentSynchronizationContext());
#else
            OutputBox.Clear();
            StatusText.Text = "engine off (net10 pilot)";
            AppendOutput("[net10] the script engine is off in migration stage B — the in-box CodeDom compiler does not exist on .NET (docs/MIGRATION_NET10.md). The net472 build runs scripts.");
#endif
        }

#if !NET10_0_OR_GREATER
        private void OnRunFinished(Task<ScriptOutcome> task)
        {
            SetRunning(false);
            if (task.IsFaulted)
            {
                // ScriptHost documents itself as never-throwing for script
                // problems; a fault here is a host bug - reported honestly.
                // A faulted task ALWAYS carries a non-null Exception whose
                // InnerException is the real fault (the Task invariant) -
                // flat unwrap, no conditional (hunt #33: a mixed-type
                // ternary does not compile in C# 7.3, CS8957).
                StatusText.Text = "host error";
                AppendOutput("[host] " + task.Exception.InnerException.Message);
                return;
            }
            ScriptOutcome outcome = task.Result;
            switch (outcome.Status)
            {
                case ScriptStatus.Ok:
                    StatusText.Text = "OK · " +
                        outcome.DurationSeconds.ToString("0.0#", System.Globalization.CultureInfo.InvariantCulture)
                        + " s";
                    break;
                case ScriptStatus.CompileError:
                    StatusText.Text = "compile error";
                    AppendOutput("[compile]");
                    AppendOutput(outcome.Error);
                    break;
                case ScriptStatus.RuntimeError:
                    StatusText.Text = "runtime error";
                    AppendOutput("[error] " + outcome.Error);
                    break;
                case ScriptStatus.Cancelled:
                    StatusText.Text = "cancelled";
                    AppendOutput("[cancelled]");
                    break;
            }
        }
#endif

        private void OnStop(object sender, RoutedEventArgs e)
        {
            if (!_running) return;
#if !NET10_0_OR_GREATER
            _api.RequestStop();
            StatusText.Text = "stopping…";
#endif
        }

        private void SetRunning(bool running)
        {
            _running = running;
            RunButton.IsEnabled = !running;
            StopButton.IsEnabled = running;
        }

        // ------------------------------------------------------------------
        // Open / Save / Example
        // ------------------------------------------------------------------
        private void OnOpen(object sender, RoutedEventArgs e)
        {
            if (_running) return;
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open script",
                Filter = "C# scripts (*.cs)|*.cs|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) == true)
            {
                try
                {
                    ScriptBox.Text = File.ReadAllText(dialog.FileName);
                    StatusText.Text = "opened " + Path.GetFileName(dialog.FileName);
                }
                catch (Exception ex)
                {
                    StatusText.Text = "open failed";
                    MessageBox.Show(this, ex.Message, "Open script",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void OnSave(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save script",
                Filter = "C# scripts (*.cs)|*.cs|All files (*.*)|*.*",
                FileName = "script.cs"
            };
            if (dialog.ShowDialog(this) == true)
            {
                try
                {
                    File.WriteAllText(dialog.FileName, ScriptBox.Text);
                    StatusText.Text = "saved " + Path.GetFileName(dialog.FileName);
                }
                catch (Exception ex)
                {
                    StatusText.Text = "save failed";
                    MessageBox.Show(this, ex.Message, "Save script",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void OnExample(object sender, RoutedEventArgs e)
        {
            if (_running) return;
            ScriptBox.Text = ExampleScript;
            StatusText.Text = "example loaded";
        }

        internal void AppendOutput(string line)
        {
            OutputBox.AppendText((line ?? "") + Environment.NewLine);
            OutputBox.ScrollToEnd();
        }

        // ------------------------------------------------------------------
        // The script's world (the App side of IScriptApi)
        // ------------------------------------------------------------------
#if !NET10_0_OR_GREATER
        private sealed class ScriptApi : IScriptApi
        {
            private readonly ScriptLabWindow _owner;
            private readonly ScpiEngine _engine;
            private volatile bool _stopRequested;

            public ScriptApi(ScriptLabWindow owner, ScpiEngine engine)
            {
                _owner = owner;
                _engine = engine;
            }

            public bool StopRequested
            {
                get { return _stopRequested; }
            }

            public void RequestStop()
            {
                _stopRequested = true;
            }

            public void Log(string text)
            {
                string line = text ?? "";
                _owner.Dispatcher.BeginInvoke(new Action(delegate
                {
                    _owner.AppendOutput(line);
                }));
            }

            public string Scpi(string command)
            {
                // The engine is single-threaded BY CONTRACT (R116) — marshal
                // onto the UI thread that owns it and block the script until
                // the response returns. Deadlock-free because the UI thread
                // never waits on the script task (see the class header).
                return _owner.Dispatcher.Invoke(new Func<string>(delegate
                {
                    return _engine.Execute(command);
                }));
            }

            public void Sleep(int milliseconds)
            {
                Thread.Sleep(milliseconds);
            }
        }
#endif
    }
}
