// =====================================================================
// ENF OcsFFT — App / Views / ScpiConsoleWindow.xaml.cs
// ---------------------------------------------------------------------------
// R116 (Epoch 2.4): the in-app SCPI console. A thin shell around the Core
// ScpiEngine — the console itself speaks ONLY SCPI (it drives the error
// queue through SYSTem:ERRor?, the same command a remote controller would
// use); the engine owns every rule. The instrument behind it is the live
// oscilloscope (see OscilloscopeWindow.CreateScpiInstrument).
// =====================================================================

using System;
using System.Windows;
using System.Windows.Input;
using Enf.OcsFFT.Core.Automation;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class ScpiConsoleWindow : Window
    {
        private readonly ScpiEngine _engine;

        public ScpiConsoleWindow(IScpiInstrument instrument)
        {
            if (instrument == null) throw new ArgumentNullException("instrument");
            InitializeComponent();
            _engine = new ScpiEngine(instrument);
            Append("SCPI console ready — the target is the oscilloscope. "
                + "*IDN? to start; every refusal lands in SYSTem:ERRor?.");
        }

        private void OnInputKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Send(Input.Text);
            }
        }

        private void OnSend(object sender, RoutedEventArgs e)
        {
            Send(Input.Text);
        }

        private void OnIdn(object sender, RoutedEventArgs e)
        {
            Send("*IDN?");
        }

        private void OnClearHistory(object sender, RoutedEventArgs e)
        {
            History.Clear();
        }

        private void Send(string line)
        {
            line = line == null ? "" : line.Trim();
            if (line.Length == 0) return;
            Append("> " + line);

            string response;
            try
            {
                if (OfflineVirtualTwinCheck != null && OfflineVirtualTwinCheck.IsChecked == true)
                {
                    bool fault = ScpiFaultModeCheck != null && ScpiFaultModeCheck.IsChecked == true;
                    response = PhaseZ3OfflineBenchAndScpiEngine.ExecuteOfflineScpiCommand(line, 3.3, 1000.0, fault);
                }
                else
                {
                    response = _engine.Execute(line);
                }
            }
            catch (Exception ex)
            {
                // The engine documents Execute as never-throwing; if this
                // fires anyway the honest move is to say so, loudly.
                Append("!! engine threw (bug): " + ex.Message);
                return;
            }
            Append(response ?? "(no response)");

            if (AutoErrPoll.IsChecked == true)
            {
                int guard = 0;
                while (_engine.PendingErrorCount > 0 && guard < 300)
                {
                    guard++;
                    Append("  [SYSTem:ERRor?] " + _engine.Execute("SYSTem:ERRor?"));
                }
            }

            Input.Clear();
            Input.Focus();
        }

        private void Append(string line)
        {
            History.AppendText(line + Environment.NewLine);
            History.ScrollToEnd();
        }

        private void OnExportOcsprojAc3(object sender, RoutedEventArgs e)
        {
            string spice = "* OcsFFT SCPI Bench\nR1 in out 1000\nC1 out 0 1e-6\n";
            string proj = Enf.OcsFFT.Core.Signals.AnalogDigitalPhaseAC3Engine.ExportOfflineUnifiedProjectOcsproj("SCPI_Session", spice, "Industry / Research", History.Text);
            string outDir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "OcsFFT_Exports");
            System.IO.Directory.CreateDirectory(outDir);
            string path = System.IO.Path.Combine(outDir, "SCPI_Session.ocsproj");
            System.IO.File.WriteAllText(path, proj, System.Text.Encoding.UTF8);
            Append("[AC3 Offline Unified Project Exported] -> " + path);
        }
    }
}
