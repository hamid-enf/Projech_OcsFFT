// =====================================================================
// ENF OcsFFT — App / Views / PowerProfilerWindow.xaml.cs
// ---------------------------------------------------------------------------
// R128 (E3.6 UI): the IoT power-profiler workbench — the R127 core made
// reachable: Load a current capture (shunt conversion on the way in),
// classify it into disjoint current bands, see the state segments on the
// trace + the per-state statistics, estimate battery life (the event
// model) and A/B-compare firmware builds for power regressions.
// English-only product (R110).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Power;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class PowerProfilerWindow : Window
    {
        private const int ChartPointBudget = 20000;
        private const int MaxSegmentMarkers = 400;   // catch #27: annotations never overload

        private CaptureData _capture;
        private string _captureName;
        private double[] _amps;
        private double _fs;
        private PowerProfile _profile;
        private PowerProfile _baseline;
        private string _baselineName;
        private bool _viewReady;

        public PowerProfilerWindow()
        {
            InitializeComponent();

            // R199 (wave 2): titled axes + SI ticks + the scope's toolbar
            TraceChart.SetAxisStyle("Time (s)", "Current (A)",
                AxisTickStyle.Si, AxisTickStyle.Si);
            TraceChart.AutoStickyZoom = true;
            TraceZoomBar.Target = TraceChart;
            _viewReady = true;
        }

        // ---- toolbar -----------------------------------------------------

        private void OnLoad(object sender, RoutedEventArgs e)
        {
            ClearResult();
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load a current capture",
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true)
            {
                SetStatus("Load canceled — prior input remains; the prior result was cleared.", WarnBrush);
                return;
            }
            try
            {
                // Load verifies the stored payload checksum; the guard checks
                // provenance and the loss ledger, not physical continuity.
                CaptureData capture = CaptureFile.Load(dialog.FileName);
                PowerCaptureGuard.ValidateCapture(capture);
                string captureName = System.IO.Path.GetFileName(dialog.FileName);
                _capture = capture;
                _captureName = captureName;
                SetStatus("Loaded " + _captureName + " — " + capture.Samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples @ " + FormatValue(capture.SampleRateHz, "Hz")
                    + ". The current shunt setting is applied at Analyze; units and calibration are not verified.", WarnBrush);
            }
            catch (Exception ex)
            {
                SetStatus("Cannot load — " + ex.Message + " Prior input remains; the prior result was cleared.", FailBrush);
            }
        }

        private void OnAnalyze(object sender, RoutedEventArgs e)
        {
            ClearResult();
            if (_capture == null)
            {
                SetStatus("Load a .enfcap current capture first.", FailBrush);
                return;
            }
            PowerBand[] bands;
            if (!TryParseBands(out bands)) return;
            double volts;
            if (!TryParseNumber(VoltageBox.Text, out volts) || volts < 0)
            {
                SetStatus("INVALID — supply voltage must be finite and >= 0 (0 disables energy).", FailBrush);
                return;
            }
            try
            {
                PowerCaptureGuard.ValidateCapture(_capture);
                double shunt = PowerCaptureGuard.ParseOptionalPositive(ShuntBox.Text, "Shunt resistance");
                double[] amps = shunt == 0.0 ? _capture.Samples : PowerProfiler.FromShunt(_capture.Samples, shunt);
                PowerProfile result = PowerProfiler.Analyze(amps, _capture.SampleRateHz, bands, volts);
                _amps = amps;
                _fs = _capture.SampleRateHz;
                RenderProfile(result);
                _profile = result;
                SetStatus("CONDITIONAL — " + _captureName + ": units and calibration assumed, not verified; no reported gap does not prove continuity"
                    + (_capture.Interrupted ? "; interrupted stored prefix" : "")
                    + (_capture.Provenance == null ? "; legacy RAW assumed" : "")
                    + ". " + result.SampleCount.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples, " + result.Segments.Count + " segment(s), " + result.States.Count + " state(s)"
                    + (result.Segments.Count > MaxSegmentMarkers ? "; only the first " + MaxSegmentMarkers + " markers shown" : "")
                    + ". The chart may show a decimated envelope; analysis uses all loaded samples.", WarnBrush);
            }
            catch (Exception ex)
            {
                ClearResult();
                SetStatus("INVALID — " + ex.Message + " No result is displayed.", FailBrush);
            }
        }

        private void OnProfileInputsChanged(object sender, RoutedEventArgs e)
        {
            if (!_viewReady) return;
            ClearResult();
            SetStatus("Profile settings changed — Analyze again; units and calibration remain unverified.", WarnBrush);
        }

        private void ClearResult()
        {
            _profile = null;
            _amps = null;
            _fs = 0.0;
            TraceChart.ClearLine(0);
            TraceChart.ClearMarkers();
            StatesList.Items.Clear();
            SummaryText.Text = "—";
            CompareText.Text = "No current comparison.";
            CompareText.Foreground = WarnBrush;
        }

        // ---- battery -----------------------------------------------------

        private void OnBattery(object sender, RoutedEventArgs e)
        {
            double sleep, events, charge, capacity;
            if (!TryParseAmps(SleepBox.Text, out sleep) || sleep < 0
                || !TryParseNumber(EventsBox.Text, out events) || events < 0
                || !TryParseEngineering(ChargeBox.Text, out charge) || charge < 0
                || !TryParseNumber(CapacityBox.Text, out capacity) || capacity <= 0)
            {
                BatteryText.Text = "INVALID — sleep (A), events/day, charge/event (C) and capacity (mAh) must be numbers >= 0 (capacity > 0).";
                BatteryText.Foreground = FailBrush;
                return;
            }
            try
            {
                double avg = BatteryLife.AverageCurrent(sleep, events, charge);
                double days = BatteryLife.EstimateDays(capacity, avg);
                BatteryText.Text = "IDEAL ESTIMATE — avg " + FormatValue(avg, "A")
                    + "  →  life " + days.ToString("G6", CultureInfo.InvariantCulture) + " days"
                    + "; ignores self-discharge, temperature, aging and usable-capacity variation.";
                BatteryText.Foreground = WarnBrush;
            }
            catch (Exception ex)
            {
                BatteryText.Text = "INVALID — " + ex.Message;
                BatteryText.Foreground = FailBrush;
            }
        }

        private void OnBatteryInputChanged(object sender, RoutedEventArgs e)
        {
            if (!_viewReady || BatteryText == null) return;
            BatteryText.Text = "Battery inputs changed — estimate again.";
            BatteryText.Foreground = WarnBrush;
        }

        private void OnToleranceChanged(object sender, RoutedEventArgs e)
        {
            if (!_viewReady || CompareText == null) return;
            CompareText.Text = "Tolerance changed — compare again.";
            CompareText.Foreground = WarnBrush;
        }

        // ---- A/B ----------------------------------------------------------

        private void OnSetBaseline(object sender, RoutedEventArgs e)
        {
            if (_profile == null)
            {
                SetStatus("Analyze a profile first, then set it as the baseline.", FailBrush);
                return;
            }
            _baseline = _profile;
            _baselineName = _captureName;
            CompareText.Text = "Baseline changed — analyze a candidate and compare again.";
            CompareText.Foreground = WarnBrush;
            SetStatus("Baseline set — " + _baseline.States.Count + " state(s), mean "
                + FormatValue(_baseline.MeanAmps, "A") + ". Load the candidate capture and Compare; conditions and calibration are not verified.", WarnBrush);
        }

        private void OnCompare(object sender, RoutedEventArgs e)
        {
            CompareText.Text = "No current comparison.";
            CompareText.Foreground = WarnBrush;
            if (_baseline == null || _profile == null)
            {
                CompareText.Text = "Set a baseline and analyze a candidate first.";
                CompareText.Foreground = FailBrush;
                return;
            }
            if (object.ReferenceEquals(_baseline, _profile))
            {
                CompareText.Text = "The current profile is the baseline — analyze a candidate first.";
                CompareText.Foreground = WarnBrush;
                return;
            }
            double tolerance;
            if (!TryParseNumber(ToleranceBox.Text, out tolerance) || tolerance < 0)
            {
                CompareText.Text = "INVALID — tolerance must be finite and >= 0 (%).";
                CompareText.Foreground = FailBrush;
                return;
            }
            try
            {
                PowerCompareResult result = PowerCompare.Compare(_baseline, _profile, tolerance);
                bool regression = false;
                foreach (PowerCompareRow row in result.Rows)
                    if (row.IsComparable && !row.Pass) regression = true;
                var text = new System.Text.StringBuilder();
                text.AppendLine(result.ComparisonComplete
                    ? (result.OverallPassed ? "STATE-MEAN PASS (conditional)" : "STATE-MEAN REGRESSION")
                    : (regression ? "STATE-MEAN REGRESSION (INCOMPLETE coverage)" : "INCOMPLETE — no overall PASS"));
                text.Append("Baseline: ").Append(_baselineName).Append("; candidate: ").AppendLine(_captureName);
                foreach (PowerCompareRow row in result.Rows)
                {
                    text.Append(row.State).Append(' ')
                        .Append(FormatValue(row.BaselineMeanAmps, "A")).Append(" -> ")
                        .Append(FormatValue(row.CandidateMeanAmps, "A")).Append("  ");
                    if (!row.IsComparable)
                        text.AppendLine("n/m (different band or signed/non-finite mean)");
                    else if (double.IsPositiveInfinity(row.DeltaPercent))
                        text.AppendLine(row.BaselineMeanAmps == 0.0
                            ? "unbounded increase from zero — REGRESSION"
                            : "increase exceeds numeric range — REGRESSION");
                    else
                        text.Append(row.DeltaPercent >= 0 ? "+" : "")
                            .Append(FormatPercent(row.DeltaPercent)).Append("% ")
                            .AppendLine(row.Pass ? "ok" : "REGRESSION");
                }
                if (!result.BandDefinitionsMatch) text.AppendLine("Band definitions differ or are unavailable.");
                if (result.HasUnclassifiedSamples) text.AppendLine("Unclassified samples are not compared.");
                if (result.BaselineOnlyStates > 0)
                    text.Append(result.BaselineOnlyStates + " state(s) only in the baseline (not judged)").AppendLine();
                if (result.CandidateOnlyStates > 0)
                    text.Append(result.CandidateOnlyStates + " state(s) only in the candidate (not judged)").AppendLine();
                text.Append("State means only; dwell time and total power are not judged. Conditions, units and calibration are not verified.");
                CompareText.Text = text.ToString();
                CompareText.Foreground = regression ? FailBrush : result.ComparisonComplete ? PassBrush : WarnBrush;
            }
            catch (Exception ex)
            {
                CompareText.Text = "INVALID — " + ex.Message + " No comparison is displayed.";
                CompareText.Foreground = FailBrush;
            }
        }

        // ---- rendering -----------------------------------------------------

        private void RenderProfile(PowerProfile profile)
        {
            // the trace + the segment bands (bounded — catch #27's lesson)
            TraceChart.SetLineData(0, _amps, _fs, ChartPointBudget);
            TraceChart.ClearMarkers();
            int marked = Math.Min(profile.Segments.Count, MaxSegmentMarkers);
            if (marked > 0)
            {
                var starts = new double[marked];
                var ends = new double[marked];
                var labels = new string[marked];
                for (int i = 0; i < marked; i++)
                {
                    PowerSegment segment = profile.Segments[i];
                    starts[i] = segment.StartIndex / _fs;
                    ends[i] = (segment.EndIndexInclusive + 1) / _fs;
                    labels[i] = segment.State;
                }
                TraceChart.SetRegionMarkers(starts, ends, labels);
            }

            // the state table
            StatesList.Items.Clear();
            foreach (PowerStateStats state in profile.States)
            {
                StatesList.Items.Add(new StateRow
                {
                    State = state.State,
                    Samples = state.SampleCount.ToString("N0", CultureInfo.InvariantCulture),
                    Duration = FormatValue(state.DurationSeconds, "s"),
                    Mean = FormatValue(state.MeanAmps, "A"),
                    Charge = FormatValue(state.ChargeCoulombs, "C"),
                    Segments = state.SegmentCount.ToString(CultureInfo.InvariantCulture)
                });
            }
            if (profile.UnclassifiedCount > 0)
            {
                StatesList.Items.Add(new StateRow
                {
                    State = "unclassified",
                    Samples = profile.UnclassifiedCount.ToString("N0", CultureInfo.InvariantCulture),
                    Duration = "—",
                    Mean = "—",
                    Charge = FormatValue(profile.UnclassifiedChargeCoulombs, "C"),
                    Segments = "—"
                });
            }

            SummaryText.Text = "mean " + FormatValue(profile.MeanAmps, "A")
                + " · charge " + FormatValue(profile.TotalChargeCoulombs, "C")
                + (profile.HasEnergy
                    ? " · energy " + FormatValue(profile.EnergyJoules, "J") : " · energy n/m (supply disabled)")
                + " · duration " + FormatValue(profile.DurationSeconds, "s")
                + (profile.UnclassifiedCount > 0
                    ? " · " + profile.UnclassifiedCount + " sample(s) outside every band (not judged)"
                    : "");
        }

        // ---- parsing -------------------------------------------------------

        /// <summary>Bands: one per line "name, min, max" (n/u/m suffixes).</summary>
        private bool TryParseBands(out PowerBand[] bands)
        {
            bands = null;
            var parsed = new List<PowerBand>();
            int lineNumber = 0;
            foreach (string rawLine in BandsBox.Text.Replace("\r\n", "\n").Split('\n'))
            {
                lineNumber++;
                string line = rawLine.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] fields = line.Split(',');
                double min, max;
                if (fields.Length != 3 || fields[0].Trim().Length == 0
                    || !TryParseAmps(fields[1], out min) || !TryParseAmps(fields[2], out max))
                {
                    SetStatus("INVALID — line " + lineNumber
                        + ": expected 'name, min, max' (amps with n/u/m suffixes).", FailBrush);
                    return false;
                }
                parsed.Add(new PowerBand(fields[0].Trim(), min, max));
            }
            if (parsed.Count == 0)
            {
                SetStatus("INVALID — define at least one band (e.g. sleep, 0, 100u).", FailBrush);
                return false;
            }
            bands = parsed.ToArray();
            return true;
        }

        private static bool TryParseAmps(string text, out double value)
        {
            return TryParseEngineering(text, out value);
        }

        private static bool TryParseNumber(string text, out double value)
        {
            value = 0.0;
            if (text == null) return false;
            string trimmed = text.Trim();
            if (!double.TryParse(trimmed, NumberStyles.Float,
                CultureInfo.InvariantCulture, out value)) return false;
            if (double.IsNaN(value) || double.IsInfinity(value)) return false;
            // Some runtimes successfully parse a nonzero decimal such as
            // 1e-500 as 0. Reject that loss before a zero can disable energy,
            // an event contribution or a tolerance. A true zero is allowed.
            return value != 0.0 || !HasNonZeroMantissa(trimmed);
        }

        private static bool HasNonZeroMantissa(string text)
        {
            foreach (char c in text)
            {
                if (c == 'e' || c == 'E') break;
                if (c >= '1' && c <= '9') return true;
            }
            return false;
        }

        /// <summary>A number with an optional n/u/m/k engineering suffix.</summary>
        private static bool TryParseEngineering(string text, out double value)
        {
            value = 0.0;
            if (text == null) return false;
            string t = text.Trim();
            if (t.Length == 0) return false;
            double scale = 1.0;
            char last = t[t.Length - 1];
            if (last == 'n') { scale = 1e-9; t = t.Substring(0, t.Length - 1); }
            else if (last == 'u') { scale = 1e-6; t = t.Substring(0, t.Length - 1); }
            else if (last == 'm') { scale = 1e-3; t = t.Substring(0, t.Length - 1); }
            else if (last == 'k') { scale = 1e3; t = t.Substring(0, t.Length - 1); }
            if (t.Length == 0) return false;
            if (!TryParseNumber(t, out value)) return false;
            double unscaled = value;
            value *= scale;
            return !double.IsNaN(value) && !double.IsInfinity(value)
                && (unscaled == 0.0 || value != 0.0);
        }

        // ---- formatting + status --------------------------------------------

        /// <summary>Adaptive engineering format: 12.3 uA, 1.04 mA, 405.9 uJ …</summary>
        private static string FormatValue(double value, string unit)
        {
            if (double.IsNaN(value)) return "n/m";
            if (double.IsInfinity(value)) return "out of range";
            double abs = Math.Abs(value);
            if (abs == 0.0) return "0 " + unit;
            // Do not round a nonzero sub-nano value to an apparent zero.
            if (abs < 1e-11 || abs >= 1e12) return value.ToString("G6", CultureInfo.InvariantCulture) + " " + unit;
            if (abs < 1e-6) return (value * 1e9).ToString("0.##", CultureInfo.InvariantCulture) + " n" + unit;
            if (abs < 1e-3) return (value * 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " u" + unit;
            if (abs < 1.0) return (value * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " m" + unit;
            if (abs < 1e6) return value.ToString("0.##", CultureInfo.InvariantCulture) + " " + unit;
            return (value / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " M" + unit;
        }

        private static string FormatPercent(double value)
        {
            return value != 0.0 && Math.Abs(value) < 0.005
                ? value.ToString("G6", CultureInfo.InvariantCulture)
                : value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        private void SetStatus(string text, SolidColorBrush brush)
        {
            StatusText.Text = text;
            StatusText.Foreground = brush ?? StatusText.Foreground;
        }

        private static readonly SolidColorBrush PassBrush = MakeBrush(0x1B, 0x5E, 0x20);
        private static readonly SolidColorBrush WarnBrush = MakeBrush(0xA1, 0x5C, 0x00);
        private static readonly SolidColorBrush FailBrush = MakeBrush(0xB7, 0x1C, 0x1C);

        private static SolidColorBrush MakeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        /// <summary>One state-statistics row (property names bind the GridView).</summary>
        private sealed class StateRow
        {
            public string State { get; set; }
            public string Samples { get; set; }
            public string Duration { get; set; }
            public string Mean { get; set; }
            public string Charge { get; set; }
            public string Segments { get; set; }
        }
    }
}
