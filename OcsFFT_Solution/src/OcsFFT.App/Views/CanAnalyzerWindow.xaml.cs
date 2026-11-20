// =====================================================================
// ENF OcsFFT - App / Views / CanAnalyzerWindow.xaml.cs
// ---------------------------------------------------------------------------
// R142 (E4.3, the CAN pack UI): DBC load (the frame dictionary), one-frame
// symbolic decode (id + hex bytes -> named values, units, enum labels)
// and a simple text-log replay ("id byte byte ..." per line). Unknown
// ids show as 'not in the database' - an honest verdict, never a guess.
// English-only product (R110).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Can;
using Enf.OcsFFT.Core.Capture;

namespace Enf.OcsFFT.App.Views
{
    public partial class CanAnalyzerWindow : Window
    {
        private CanDatabase _database;
        private readonly List<CanLogFrame> _logFrames = new List<CanLogFrame>();

        public CanAnalyzerWindow()
        {
            InitializeComponent();
        }

        // ---- the database ---------------------------------------------------

        private void OnLoadDbc(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load the DBC (the frame dictionary)",
                Filter = "DBC database (*.dbc)|*.dbc|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            string text;
            try
            {
                text = File.ReadAllText(dialog.FileName);
            }
            catch (Exception ex)
            {
                SetStatus("Cannot read the file - " + ex.Message, FailBrush);
                return;
            }
            CanDatabase database;
            try
            {
                database = CanDatabase.Parse(text);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID DBC - " + ex.Message, FailBrush);
                return;
            }
            _database = database;
            int signals = 0;
            MessageList.Items.Clear();
            foreach (CanMessage message in database.Messages)
            {
                signals += message.Signals.Count;
                MessageList.Items.Add(new MessageListRow
                {
                    IdHex = "0x" + message.Id.ToString("X8"),
                    Name = message.Name,
                    Dlc = message.Length.ToString(CultureInfo.InvariantCulture),
                    Sender = message.Sender,
                    Signals = message.Signals.Count.ToString(CultureInfo.InvariantCulture)
                });
            }
            DbcStat.Text = database.MessageCount + " message(s) · "
                + signals + " signal(s)";
            DbcStat.Foreground = PassBrush;
            SetStatus("DBC loaded - " + database.MessageCount + " message(s), "
                + signals + " signal(s).", PassBrush);
        }

        // ---- one frame -------------------------------------------------------

        private void OnDecodeFrame(object sender, RoutedEventArgs e)
        {
            if (_database == null)
            {
                SetStatus("Load a DBC first.", FailBrush);
                return;
            }
            uint id;
            if (!TryParseId(IdBox.Text, out id))
            {
                SetStatus("INVALID - the id must be 0x-hex or decimal.", FailBrush);
                return;
            }
            byte[] data;
            string dataError;
            if (!TryParseHexBytes(DataBox.Text, out data, out dataError))
            {
                SetStatus("INVALID - " + dataError, FailBrush);
                return;
            }
            DecodeList.Items.Clear();
            List<CanDecodedSignal> rows;
            try
            {
                rows = CanDecoder.DecodeFrame(_database, id, data);
            }
            catch (ArgumentException ex)
            {
                SetStatus("INVALID - " + ex.Message, FailBrush);
                return;
            }
            if (rows == null)
            {
                SetStatus("id 0x" + id.ToString("X8") + " is not in the database "
                    + "- an honest 'not in the database', never a guess.", FailBrush);
                return;
            }
            foreach (CanDecodedSignal row in rows)
            {
                DecodeList.Items.Add(new DecodeListRow
                {
                    Signal = row.SignalName,
                    Raw = row.RawValue.ToString(CultureInfo.InvariantCulture),
                    Value = FormatPhysical(row.PhysicalValue, row.Unit),
                    Label = row.Label ?? ""
                });
            }
            SetStatus("Decoded id 0x" + id.ToString("X8") + " - "
                + rows.Count + " signal(s).", PassBrush);
        }

        // ---- the log replay ----------------------------------------------------

        private void OnLoadLog(object sender, RoutedEventArgs e)
        {
            if (_database == null)
            {
                SetStatus("Load a DBC first (the log decodes against it).", FailBrush);
                return;
            }
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load a CAN log (one frame per line: id byte byte ...)",
                Filter = "CAN log (*.txt;*.log)|*.txt;*.log|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            string[] lines;
            try
            {
                lines = File.ReadAllLines(dialog.FileName);
            }
            catch (Exception ex)
            {
                SetStatus("Cannot read the file - " + ex.Message, FailBrush);
                return;
            }
            LogList.Items.Clear();
            _logFrames.Clear();
            int ok = 0, unknown = 0, skipped = 0;
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0) continue;
                string[] parts = line.Split(
                    new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2)
                {
                    AddLogRow(i + 1, "?", "", "", "SKIPPED - no data bytes");
                    skipped++;
                    continue;
                }
                // R143: an optional LEADING TIMESTAMP (a token with a '.',
                // e.g. "0.500 0x7B 01 02") positions the frame on the event
                // timeline; without one the frame ordinal is the time.
                double timeSeconds = _logFrames.Count;
                int idIndex = 0;
                if (parts[0].IndexOf('.') >= 0 && parts.Length >= 3)
                {
                    double explicitTime;
                    if (double.TryParse(parts[0], NumberStyles.Float,
                        CultureInfo.InvariantCulture, out explicitTime))
                    {
                        if (double.IsNaN(explicitTime) || double.IsInfinity(explicitTime) || explicitTime < 0)
                        {
                            AddLogRow(i + 1, "?", "", "", "SKIPPED - invalid timestamp");
                            skipped++;
                            continue;
                        }
                        timeSeconds = explicitTime;
                        idIndex = 1;
                    }
                }
                uint id;
                byte[] data;
                string dataError;
                if (!TryParseId(parts[idIndex], out id))
                {
                    AddLogRow(i + 1, parts[idIndex], "", "", "SKIPPED - bad id");
                    skipped++;
                    continue;
                }
                string joined = string.Join(" ", parts, idIndex + 1,
                    parts.Length - idIndex - 1);
                if (!TryParseHexBytes(joined, out data, out dataError))
                {
                    AddLogRow(i + 1, "0x" + id.ToString("X8"), "", "",
                        "SKIPPED - " + dataError);
                    skipped++;
                    continue;
                }
                CanMessage message;
                _database.TryGetMessage(id, out message);
                List<CanDecodedSignal> rows;
                try
                {
                    rows = CanDecoder.DecodeFrame(_database, id, data);
                }
                catch (ArgumentException ex)
                {
                    AddLogRow(i + 1, "0x" + id.ToString("X8"), "", "",
                        "SKIPPED - " + ex.Message);
                    skipped++;
                    continue;
                }
                // Only frames the timeline can reproduce are retained.
                _logFrames.Add(new CanLogFrame
                {
                    TimeSeconds = timeSeconds,
                    Id = id,
                    Data = data
                });
                if (rows == null)
                {
                    AddLogRow(i + 1, "0x" + id.ToString("X8"),
                        "(not in the database)", "", "UNKNOWN");
                    unknown++;
                    continue;
                }
                AddLogRow(i + 1, "0x" + id.ToString("X8"),
                    message.Name, CanEventBridge.Describe(message, rows), "OK");
                ok++;
            }
            LogStat.Text = ok + " ok · " + unknown + " unknown · " + skipped + " skipped";
            SetStatus("Log replayed - " + ok + " decoded, " + unknown
                + " not in the database, " + skipped + " skipped.", PassBrush);
        }

        // ---- the Event DB bridge (R143) ----------------------------------

        private void OnBuildEventTimeline(object sender, RoutedEventArgs e)
        {
            if (_database == null)
            {
                SetStatus("Load a DBC first.", FailBrush);
                return;
            }
            if (_logFrames.Count == 0)
            {
                SetStatus("Load a log first (the timeline is built from its frames).",
                    FailBrush);
                return;
            }
            UnifiedCapture capture;
            try
            {
                capture = CanEventBridge.Build(_database, _logFrames);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID - " + ex.Message, FailBrush);
                return;
            }
            var events = new EventDatabase(capture);
            int decodes = events.CountOfKind("decode");
            int errors = events.CountOfKind("error");
            EventStat.Text = events.Count + " event(s) · " + decodes
                + " decode · " + errors + " error — " + events.Summary();
            SetStatus("Event timeline built — " + events.Count
                + " typed event(s) on the CAN log capture (query by kind/source, "
                + "search by text — the same Event DB the Logic Analyzer uses).",
                PassBrush);
        }


        private void AddLogRow(int line, string idHex, string message,
            string summary, string verdict)
        {
            LogList.Items.Add(new LogListRow
            {
                Line = line.ToString(CultureInfo.InvariantCulture),
                IdHex = idHex,
                Message = message,
                Summary = summary,
                Verdict = verdict
            });
        }

        // ---- parsing ----------------------------------------------------------

        private static bool TryParseId(string text, out uint id)
        {
            id = 0;
            if (text == null) return false;
            string t = text.Trim();
            if (t.Length == 0) return false;
            if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            {
                return uint.TryParse(t.Substring(2), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out id);
            }
            return uint.TryParse(t, NumberStyles.Integer,
                CultureInfo.InvariantCulture, out id);
        }

        private static bool TryParseHexBytes(string text, out byte[] data,
            out string error)
        {
            data = null;
            error = null;
            if (text == null || text.Trim().Length == 0)
            {
                error = "no data bytes.";
                return false;
            }
            string[] tokens = text.Split(
                new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries);
            if (tokens.Length > 8)
            {
                error = "a classic CAN frame carries at most 8 bytes (got "
                    + tokens.Length + ").";
                return false;
            }
            var bytes = new List<byte>();
            foreach (string token in tokens)
            {
                byte value;
                if (token.Length > 2 || !byte.TryParse(token,
                    NumberStyles.HexNumber, CultureInfo.InvariantCulture, out value))
                {
                    error = "'" + token + "' is not a hex byte.";
                    return false;
                }
                bytes.Add(value);
            }
            data = bytes.ToArray();
            return true;
        }

        private static string FormatPhysical(double value, string unit)
        {
            string text = value.ToString("0.###", CultureInfo.InvariantCulture);
            return unit.Length > 0 ? text + " " + unit : text;
        }

        // ---- status -------------------------------------------------------------

        private void SetStatus(string text, SolidColorBrush brush)
        {
            StatusText.Text = text;
            StatusText.Foreground = brush ?? StatusText.Foreground;
        }

        private static readonly SolidColorBrush PassBrush = MakeBrush(0x1B, 0x5E, 0x20);
        private static readonly SolidColorBrush WarnBrush = MakeBrush(0x9A, 0x4B, 0x00);
        private static readonly SolidColorBrush FailBrush = MakeBrush(0xB7, 0x1C, 0x1C);

        private static SolidColorBrush MakeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private sealed class MessageListRow
        {
            public string IdHex { get; set; }
            public string Name { get; set; }
            public string Dlc { get; set; }
            public string Sender { get; set; }
            public string Signals { get; set; }
        }

        private sealed class DecodeListRow
        {
            public string Signal { get; set; }
            public string Raw { get; set; }
            public string Value { get; set; }
            public string Label { get; set; }
        }

        private void OnRunCanAa3Twin(object sender, RoutedEventArgs e)
        {
            bool twin = Aa3TwinCheck != null && Aa3TwinCheck.IsChecked == true;
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            string audit = Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine.RunBenchStandardAudit("CanAnalyzer", twin, fault, 500000.0, fault ? 0.35 : 0.03);
            SetStatus("[AA3 ISO 11898-1 / J1939 Twin] " + audit, fault ? WarnBrush : PassBrush);
        }

        private void OnRunCanAb3Phy(object sender, RoutedEventArgs e)
        {
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            var res = Enf.OcsFFT.Core.Signals.AnalogDigitalPhaseAB3Engine.RunDigitalLogicBusAndProbeAb3(fault, 1.0);
            SetStatus("[AB3 CAN Physical Diff] " + res.Summary, fault ? WarnBrush : PassBrush);
        }

        private sealed class LogListRow
        {
            public string Line { get; set; }
            public string IdHex { get; set; }
            public string Message { get; set; }
            public string Summary { get; set; }
            public string Verdict { get; set; }
        }
    }
}
