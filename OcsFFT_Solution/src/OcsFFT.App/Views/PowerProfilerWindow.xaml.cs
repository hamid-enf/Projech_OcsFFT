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

        private double[] _amps;
        private double _fs;
        private PowerProfile _profile;
        private PowerProfile _baseline;

        public PowerProfilerWindow()
        {
            InitializeComponent();

            // R199 (wave 2): titled axes + SI ticks + the scope's toolbar
            TraceChart.SetAxisStyle("Time (s)", "Current (A)",
                AxisTickStyle.Si, AxisTickStyle.Si);
            TraceChart.AutoStickyZoom = true;
            TraceZoomBar.Target = TraceChart;

        }

        // ---- toolbar -----------------------------------------------------

        private void OnLoad(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load a current capture",
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                CaptureData capture = CaptureFile.Load(dialog.FileName);
                double shunt;
                if (double.TryParse(ShuntBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out shunt) && shunt > 0)
                {
                    _amps = PowerProfiler.FromShunt(capture.Samples, shunt);
                }
                else
                {
                    _amps = capture.Samples;
                }
                _fs = capture.SampleRateHz;
                _profile = null;
                SetStatus("Loaded — " + _amps.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples @ " + FormatValue(_fs, "Hz")
                    + (shunt > 0 ? " (shunt " + shunt.ToString("0.###", CultureInfo.InvariantCulture)
                        + " ohms applied)" : " (treated as amps)"), null);
            }
            catch (Exception ex)
            {
                SetStatus("Cannot load — " + ex.Message, FailBrush);
            }
        }

        private void OnAnalyze(object sender, RoutedEventArgs e)
        {
            if (_amps == null)
            {
                SetStatus("Load a .enfcap current capture first.", FailBrush);
                return;
            }
            PowerBand[] bands;
            if (!TryParseBands(out bands)) return;
            double volts;
            if (!double.TryParse(VoltageBox.Text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out volts) || volts < 0)
            {
                SetStatus("INVALID — the supply voltage must be a number >= 0.", FailBrush);
                return;
            }
            try
            {
                _profile = PowerProfiler.Analyze(_amps, _fs, bands, volts);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID — " + ex.Message, FailBrush);
                return;
            }
            RenderProfile(_profile);
            SetStatus("Analyzed — " + _profile.SampleCount.ToString("N0", CultureInfo.InvariantCulture)
                + " samples, " + _profile.Segments.Count + " segment(s), "
                + _profile.States.Count + " state(s).", PassBrush);
        }

        // ---- battery -----------------------------------------------------

        private void OnBattery(object sender, RoutedEventArgs e)
        {
            double sleep, events, charge, capacity;
            if (!TryParseAmps(SleepBox.Text, out sleep) || sleep < 0
                || !TryParseNumber(EventsBox.Text, out events) || events < 0
                || !TryParseNumber(ChargeBox.Text, out charge) || charge < 0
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
                BatteryText.Text = "avg " + FormatValue(avg, "A")
                    + "  →  life " + days.ToString("0.##", CultureInfo.InvariantCulture)
                    + " days (" + (days / 365.0).ToString("0.#", CultureInfo.InvariantCulture) + " years)";
                BatteryText.Foreground = PassBrush;
            }
            catch (Exception ex)
            {
                BatteryText.Text = "INVALID — " + ex.Message;
                BatteryText.Foreground = FailBrush;
            }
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
            SetStatus("Baseline set — " + _baseline.States.Count + " state(s), mean "
                + FormatValue(_baseline.MeanAmps, "A") + ". Load the candidate capture and Compare.", PassBrush);
        }

        private void OnCompare(object sender, RoutedEventArgs e)
        {
            if (_baseline == null || _profile == null)
            {
                CompareText.Text = "Set a baseline and analyze a candidate first.";
                CompareText.Foreground = FailBrush;
                return;
            }
            double tolerance;
            if (!double.TryParse(ToleranceBox.Text, NumberStyles.Float,
                CultureInfo.InvariantCulture, out tolerance) || tolerance < 0)
            {
                CompareText.Text = "INVALID — the tolerance must be a number >= 0 (%).";
                CompareText.Foreground = FailBrush;
                return;
            }
            PowerCompareResult result = PowerCompare.Compare(_baseline, _profile, tolerance);
            var text = new System.Text.StringBuilder();
            text.Append(result.OverallPassed ? "PASS" : "FAIL").AppendLine();
            foreach (PowerCompareRow row in result.Rows)
            {
                text.Append(row.State).Append(' ')
                    .Append(FormatValue(row.BaselineMeanAmps, "A")).Append(" -> ")
                    .Append(FormatValue(row.CandidateMeanAmps, "A")).Append("  ")
                    .Append(row.DeltaPercent >= 0 ? "+" : "")
                    .Append(row.DeltaPercent.ToString("0.#", CultureInfo.InvariantCulture))
                    .Append("% ").AppendLine(row.Pass ? "ok" : "REGRESSION");
            }
            if (result.BaselineOnlyStates > 0)
            {
                text.Append(result.BaselineOnlyStates + " state(s) only in the baseline (reported, not judged)").AppendLine();
            }
            if (result.CandidateOnlyStates > 0)
            {
                text.Append(result.CandidateOnlyStates + " state(s) only in the candidate (reported, not judged)").AppendLine();
            }
            CompareText.Text = text.ToString();
            CompareText.Foreground = result.OverallPassed ? PassBrush : FailBrush;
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
                + (profile.EnergyJoules > 0
                    ? " · energy " + FormatValue(profile.EnergyJoules, "J") : "")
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
            if (!double.TryParse(text.Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value)) return false;
            return !double.IsNaN(value) && !double.IsInfinity(value);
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
            if (!double.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return false;
            value *= scale;
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        // ---- formatting + status --------------------------------------------

        /// <summary>Adaptive engineering format: 12.3 uA, 1.04 mA, 405.9 uJ …</summary>
        private static string FormatValue(double value, string unit)
        {
            if (double.IsInfinity(value)) return "∞";
            double abs = Math.Abs(value);
            if (abs != 0 && abs < 1e-6) return (value * 1e9).ToString("0.##", CultureInfo.InvariantCulture) + " n" + unit;
            if (abs != 0 && abs < 1e-3) return (value * 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " u" + unit;
            if (abs < 1.0) return (value * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " m" + unit;
            if (abs < 1e6) return value.ToString("0.##", CultureInfo.InvariantCulture) + " " + unit;
            return (value / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " M" + unit;
        }

        private void SetStatus(string text, SolidColorBrush brush)
        {
            StatusText.Text = text;
            StatusText.Foreground = brush ?? StatusText.Foreground;
        }

        private static readonly SolidColorBrush PassBrush = MakeBrush(0x1B, 0x5E, 0x20);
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
