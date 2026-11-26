// =====================================================================
// ENF OcsFFT — App / Dialogs / LicenseDiagnosticsWindow.xaml.cs
// ---------------------------------------------------------------------------
// Read-only licence diagnostics (run round 16): which runtime key the app
// resolved, its length and SHA-256, and the result of applying it. Exists
// so key problems are reported as verifiable copy-and-paste text, never
// guessed from a screenshot.
// =====================================================================

using System;
using System.Text;
using System.Windows;

namespace Enf.OcsFFT.App.Dialogs
{
    public partial class LicenseDiagnosticsWindow : Window
    {
        public LicenseDiagnosticsWindow()
        {
            InitializeComponent();
            Output.Text = BuildReport();
        }

        private string BuildReport()
        {
            string key = SciChartRuntimeLicense.ResolvedKey ?? SciChartRuntimeLicense.Key;
            string source = SciChartRuntimeLicense.ResolvedSource
                ?? "embedded constant (not resolved until a SciChart view opens)";

            StringBuilder sb = new StringBuilder();
            sb.AppendLine("Runtime key in use");
            sb.AppendLine("==================");
            sb.AppendLine("Source              : " + source);
            sb.AppendLine("Length              : " + key.Length + " characters");
            sb.AppendLine("SHA-256 (first 16)  : " + SciChartRuntimeLicense.Sha256Hex(key).Substring(0, 16));
            sb.AppendLine("First 12 characters : " + key.Substring(0, Math.Min(12, key.Length)));
            sb.AppendLine("Last 12 characters  : " + key.Substring(Math.Max(0, key.Length - 12)));
            sb.AppendLine();
            sb.AppendLine("Apply result");
            sb.AppendLine("============");
            if (Enf.OcsFFT.Charting.ChartingBoot.WasApplied)
            {
                sb.AppendLine("SciChartSurface.SetRuntimeLicenseKey accepted the key without");
                sb.AppendLine("throwing. NOTE: SciChart validates the token when the first");
                sb.AppendLine("chart is created — the absence of the startup warning dialog");
                sb.AppendLine("is the real success signal.");
            }
            else if (Enf.OcsFFT.Charting.ChartingBoot.LastApplyError != null)
            {
                sb.AppendLine("SetRuntimeLicenseKey THREW: "
                    + Enf.OcsFFT.Charting.ChartingBoot.LastApplyError);
            }
            else
            {
                sb.AppendLine("Not applied yet: SciChart initialization is deferred until its first view opens.");
            }
            sb.AppendLine();
            sb.AppendLine("Swapping the key without a rebuild");
            sb.AppendLine("=================================");
            sb.AppendLine("Place the key file — one bare token, copied byte-exact from its");
            sb.AppendLine("source, never retyped — at one of these paths and restart the app:");
            sb.AppendLine("  1. next to OcsFFT.exe: SciChartRuntimeLicense.txt  (highest priority)");
            sb.AppendLine("  2. <repo>\\libs\\SciChart\\RuntimeLicense.txt        (development checkout)");
            sb.AppendLine("A wrapped or partial file is rejected with a log warning and the");
            sb.AppendLine("next candidate is used instead. The log (Tools → Open logs folder)");
            sb.AppendLine("records the chosen source and SHA-256 when SciChart is first initialized.");
            return sb.ToString();
        }

        private void OnCopyDetails(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(Output.Text);
            }
            catch (Exception)
            {
                // The clipboard can be locked by another process; non-fatal.
            }
        }

        private void OnClose(object sender, RoutedEventArgs e)
        {
            Close();
        }
    }
}
