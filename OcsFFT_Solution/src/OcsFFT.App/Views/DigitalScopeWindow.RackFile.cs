// =====================================================================
// ENF OcsFFT — App / Views / DigitalScopeWindow.RackFile.cs (partial)
// ---------------------------------------------------------------------------
// R158 (the last Digital Output gap): the rack — rows, duties, inversions,
// the pattern shapes and their payloads — survives the window.
//
//   Save rack…  writes the .rack file (a text document he can read)
//   Open rack…  loads it, matching each row by TIMER + CHANNEL + POLARITY
//               (so the same file lands on the same pin on the next board)
//
// The rules the panels already live by, unchanged: a row this board does
// not have is REPORTED and skipped (never silently dropped), a foreign
// file is REFUSED whole (never half-applied), and the summary line names
// every skipped row and every unknown key.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class DigitalScopeWindow
    {
        /// <summary>The current panel state, row by row.</summary>
        private List<RackPin> SnapshotRack()
        {
            var states = new List<RackPin>();
            foreach (PwmRow row in _rows)
            {
                var state = new RackPin
                {
                    Timer = row.Info.Timer,
                    Channel = row.Info.Channel,
                    Negative = row.Info.IsNegative,
                    DutyPercent = ParseDutyPercent(row),
                    Invert = row.InvertBox != null && row.InvertBox.IsChecked == true,
                    Enabled = row.EnableBox == null || row.EnableBox.IsChecked == true
                };
                if (row.PatternKindBox != null) state.PatternKind = row.PatternKindBox.SelectedIndex;
                int points;
                if (row.PatternPointsBox != null
                    && int.TryParse(row.PatternPointsBox.Text, NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out points))
                {
                    state.PatternPoints = points;
                }
                double value;
                if (row.PatternMinBox != null
                    && double.TryParse(row.PatternMinBox.Text, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out value))
                {
                    state.PatternMin = value;
                }
                if (row.PatternMaxBox != null
                    && double.TryParse(row.PatternMaxBox.Text, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out value))
                {
                    state.PatternMax = value;
                }
                int param;
                if (row.PatternParamBox != null
                    && int.TryParse(row.PatternParamBox.Text, NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out param))
                {
                    state.PatternParam = param;
                }
                if (row.PatternFormulaBox != null) state.Formula = row.PatternFormulaBox.Text ?? "";
                if (row.PatternUartBox != null) state.Uart = row.PatternUartBox.Text ?? "";
                states.Add(state);
            }
            return states;
        }

        /// <summary>The duty field as a percent (the same parse the panel
        /// uses before it applies — one law, no second opinion).</summary>
        private static double ParseDutyPercent(PwmRow row)
        {
            double value;
            if (row.DutyBox != null
                && double.TryParse((row.DutyBox.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value))
            {
                if (double.IsNaN(value) || double.IsInfinity(value)) return 50.0;
                return value < 0 ? 0 : value > 100 ? 100 : value;
            }
            return 50.0;
        }

        private void SaveRackTo()
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the PWM rack",
                Filter = "ENF rack (*.rack)|*.rack|All files (*.*)|*.*",
                DefaultExt = ".rack",
                FileName = "rack.rack"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                List<RackPin> states = SnapshotRack();
                string title = SessionBoard() != null
                    ? (SessionBoard().Capabilities != null ? SessionBoard().Capabilities.Model : "rack")
                    : "assumed board";
                File.WriteAllText(dialog.FileName, RackFile.Save(title, states));
                HintText.Text = "Rack saved: " + states.Count + " row(s) → " + Path.GetFileName(dialog.FileName);
            }
            catch (Exception ex)
            {
                HintText.Text = "The rack could NOT be saved: " + ex.Message;
            }
        }

        private void OpenRackFrom()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open a PWM rack",
                Filter = "ENF rack (*.rack)|*.rack|All files (*.*)|*.*",
                DefaultExt = ".rack"
            };
            if (dialog.ShowDialog(this) != true) return;
            string text;
            try
            {
                text = File.ReadAllText(dialog.FileName);
            }
            catch (Exception ex)
            {
                HintText.Text = "The rack file could not be read: " + ex.Message;
                return;
            }
            RackDocument doc = RackFile.Load(text);
            if (doc.Error != null)
            {
                HintText.Text = "Rack NOT loaded — " + doc.Error;
                return;
            }
            ApplyRackDocument(doc);
        }

        /// <summary>Apply a parsed file to the panels: match by identity,
        /// report what the board does not have, then repaint.</summary>
        private void ApplyRackDocument(RackDocument doc)
        {
            int applied = 0;
            var missing = new List<string>();
            foreach (RackPin state in doc.Rows)
            {
                PwmRow target = null;
                foreach (PwmRow row in _rows)
                {
                    if (row.Info.Timer == state.Timer && row.Info.Channel == state.Channel
                        && row.Info.IsNegative == state.Negative)
                    {
                        target = row;
                        break;
                    }
                }
                if (target == null)
                {
                    missing.Add(state.Key);
                    continue;
                }
                ApplyRackRow(target, state);
                SyncPatternRowUi(target);      // re-label the shape from the loaded combo
                RefreshPatternCache(target);   // rebake the table for the preview
                applied++;
            }
            if (missing.Count > 0)
            {
                doc.Warnings.Add("this board has no " + string.Join(", ", missing.ToArray())
                    + " — those row(s) were skipped.");
            }
            RequestPreview();
            RefreshMotorSummary();
            string summary = "Rack: " + applied + " of " + doc.Rows.Count + " row(s) applied."
                + (doc.Warnings.Count > 0 ? " " + string.Join(" · ", doc.Warnings.ToArray()) : "");
            HintText.Text = summary;
        }

        /// <summary>One row's controls, set without firing the edit handlers
        /// twice (the guards the panel already uses).</summary>
        private void ApplyRackRow(PwmRow row, RackPin state)
        {
            _building = true;
            try
            {
                if (row.EnableBox != null) row.EnableBox.IsChecked = state.Enabled;
                if (row.DutyBox != null) row.DutyBox.Text = state.DutyPercent.ToString("0.####", CultureInfo.InvariantCulture);
                if (row.DutySlider != null) row.DutySlider.Value = state.DutyPercent;
                row.DutyFraction = state.DutyPercent / 100.0;
                if (row.InvertBox != null) row.InvertBox.IsChecked = state.Invert;
                if (row.PatternKindBox != null)
                {
                    int index = state.PatternKind;
                    if (index < 0) index = 0;
                    if (index > PatternSelUart) index = PatternSelUart;
                    row.PatternKindBox.SelectedIndex = index;
                }
                if (row.PatternPointsBox != null)
                {
                    row.PatternPointsBox.Text = state.PatternPoints.ToString(CultureInfo.InvariantCulture);
                }
                if (row.PatternMinBox != null)
                {
                    row.PatternMinBox.Text = state.PatternMin.ToString("0.####", CultureInfo.InvariantCulture);
                }
                if (row.PatternMaxBox != null)
                {
                    row.PatternMaxBox.Text = state.PatternMax.ToString("0.####", CultureInfo.InvariantCulture);
                }
                if (row.PatternParamBox != null)
                {
                    row.PatternParamBox.Text = state.PatternParam.ToString(CultureInfo.InvariantCulture);
                }
                if (row.PatternFormulaBox != null) row.PatternFormulaBox.Text = state.Formula ?? "";
                if (row.PatternUartBox != null) row.PatternUartBox.Text = state.Uart ?? "";
            }
            finally
            {
                _building = false;
            }
        }
    }
}
