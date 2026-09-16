// =====================================================================
// ENF OcsFFT — App / Dialogs / SelfTestWindow.xaml.cs
// ---------------------------------------------------------------------------
// The in-app Test button (per the ENF brief): runs the core self-test
// suite live and streams the results. The suite is the exact same code
// the console runner executes (Core/SelfTest), so what you see here is
// what CI/console would report — no divergence, no fake results.
// =====================================================================

using System;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App.Dialogs
{
    public partial class SelfTestWindow : Window
    {
        private readonly StringBuilder _buffer = new StringBuilder();

        public SelfTestWindow()
        {
            InitializeComponent();
        }

        private void OnRun(object sender, RoutedEventArgs e)
        {
            RunButton.IsEnabled = false;
            SummaryText.Text = "Running…";
            Output.Clear();
            _buffer.Length = 0;

            // The suite is fast (< a few seconds) but keep the UI alive:
            // run off the UI thread, marshal each log line back.
            Task.Run(delegate
            {
                SelfTestResult result = null;
                try
                {
                    result = SelfTest.RunAll(delegate(string line)
                    {
                        Dispatcher.BeginInvoke(new Action(delegate { AppendLine(line); }));
                    });
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        AppendLine("RUNNER CRASHED: " + ex);
                    }));
                }

                SelfTestResult final = result;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    RunButton.IsEnabled = true;
                    if (final != null)
                    {
                        SummaryText.Text = final.AllPassed
                            ? "✓ " + final.Passed + " checks passed"
                            : "✗ " + final.Failed + " FAILED / " + final.Passed + " passed";
                        Log.Info("Self-test: passed " + final.Passed + ", failed " + final.Failed);
                    }
                    else
                    {
                        SummaryText.Text = "Runner crashed — see output";
                    }
                }));
            });
        }

        private void AppendLine(string line)
        {
            _buffer.AppendLine(line);
            Output.Text = _buffer.ToString();
        }

        private void OnOutputChanged(object sender, TextChangedEventArgs e)
        {
            Output.ScrollToEnd();
        }
    }
}
