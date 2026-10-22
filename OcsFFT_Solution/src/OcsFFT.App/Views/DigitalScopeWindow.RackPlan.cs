// =====================================================================
// ENF OcsFFT — App / Views / DigitalScopeWindow.RackPlan.cs (partial)
// ---------------------------------------------------------------------------
// R159, two things he asked for on Digital Output:
//
//   1. EXPORT THE COMPUTED PLAN — every timer's PSC/ARR, every pin's CCR and
//      polarity — as a text document (clipboard + file). The numbers come
//      from the SAME solved plans the panel shows, so the document cannot
//      disagree with Apply.
//
//   2. REMEMBER THE RACK — on close the current rack is written to the
//      app-data folder, and on the next open it comes back (restored for the
//      board the file was written for; rows the board lacks are named and
//      skipped). The explicit Save rack… file stays his own long-term record.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class DigitalScopeWindow
    {
        // R159: the board key the last rack was restored for (declared here,
        // where it is read — the census scans per file)
        private string _rackRestoredFor;

        /// <summary>Fill the plan document from the LIVE rack (the same
        /// PwmClockSolver plans the rows print, the same duty the wire
        /// gets).</summary>
        private string BuildRackPlan()
        {
            var groups = new List<RackPlanGroup>();
            foreach (PwmGroup group in _groups)
            {
                var plan = new RackPlanGroup { Timer = group.Timer };
                if (group.Plan != null)
                {
                    plan.Psc = group.Plan.Psc;
                    plan.Arr = group.Plan.Arr;
                    plan.ActualHz = group.Plan.Fout;
                    plan.ErrorPpm = group.Plan.ErrorPpm;
                    plan.Refused = group.Plan.Refused;
                    plan.Refusal = group.Plan.Refusal ?? "";
                }
                double target;
                if (group.FreqBox != null
                    && double.TryParse(group.FreqBox.Text, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out target))
                {
                    plan.TargetHz = target;
                }
                else if (plan.ActualHz > 0)
                {
                    plan.TargetHz = plan.ActualHz;
                }
                double deadNanos = 0.0;
                if (group.DeadBox != null)
                {
                    double.TryParse(group.DeadBox.Text, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out deadNanos);
                }
                foreach (PwmRow row in group.Rows)
                {
                    var line = new RackPlanRow
                    {
                        Pin = row.Info.PinName,
                        Channel = row.Info.Channel,
                        Negative = row.Info.IsNegative,
                        DutyPercent = ParseDutyPercent(row),
                        Invert = row.InvertBox != null && row.InvertBox.IsChecked == true,
                        Enabled = row.EnableBox == null || row.EnableBox.IsChecked == true,
                        DeadNanos = group.HasPair ? deadNanos : 0.0
                    };
                    if (row.PatternDuties != null && row.PatternDuties.Length > 0)
                    {
                        line.PatternPoints = row.PatternDuties.Length;
                    }
                    plan.Rows.Add(line);
                }
                groups.Add(plan);
            }
            string title = SessionBoard() != null && SessionBoard().Capabilities != null
                ? SessionBoard().Capabilities.Model
                : "assumed EWB-NANO-FULL V6 rack";
            return RackPlanText.Describe(groups, _timerClockHz, title);
        }

        /// <summary>Clipboard + file: the document he can paste or keep.</summary>
        private void ExportRackPlanToFile()
        {
            string text = BuildRackPlan();
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export the computed PWM plan",
                Filter = "Text files (*.txt)|*.txt|All files (*.*)|*.*",
                DefaultExt = ".txt",
                FileName = "rack-plan.txt"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, text, new UTF8Encoding(false));
                Clipboard.SetText(text);
                HintText.Text = "Plan exported to " + Path.GetFileName(dialog.FileName)
                    + " (and copied to the clipboard) — PSC/ARR per timer, CCR per pin, exactly as Apply would send them.";
            }
            catch (Exception ex)
            {
                HintText.Text = "The plan could NOT be exported: " + ex.Message;
            }
        }

        /// <summary>Copy the same document without a dialog (the fast path).</summary>
        private void CopyRackPlanToClipboard()
        {
            try
            {
                Clipboard.SetText(BuildRackPlan());
                HintText.Text = "Plan copied to the clipboard — PSC/ARR per timer, CCR per pin, exactly as Apply would send them.";
            }
            catch (Exception ex)
            {
                HintText.Text = "The plan could NOT be copied: " + ex.Message;
            }
        }

        /// <summary>R159: write the rack to the app-data slot on close.</summary>
        private void SaveLastRackOnClose()
        {
            try
            {
                string path = AppPaths.LastRackFile();
                string title = SessionBoard() != null && SessionBoard().Capabilities != null
                    ? SessionBoard().Capabilities.Model : "assumed";
                File.WriteAllText(path, RackFile.Save(title, SnapshotRack()), new UTF8Encoding(false));
            }
            catch (Exception)
            {
                // a close must never throw — the explicit Save rack… is the
                // durable path, this one is a courtesy
            }
        }

        /// <summary>R159: read the app-data slot back, once per board key
        /// (the assumed rack first, then the live board's own list).</summary>
        private void RestoreLastRack(string boardKey)
        {
            if (boardKey == _rackRestoredFor) return;
            _rackRestoredFor = boardKey;
            try
            {
                string path = AppPaths.LastRackFile();
                if (!File.Exists(path)) return;
                RackDocument doc = RackFile.Load(File.ReadAllText(path));
                if (doc.Error != null || doc.Rows.Count == 0) return;
                ApplyRackDocument(doc);
                HintText.Text = "Resumed the last rack (" + doc.Rows.Count
                    + " row(s) from the previous session). Clear a row or load another file to change it.";
            }
            catch (Exception)
            {
                // an unreadable courtesy slot is not an error the user must see
            }
        }
    }
}
