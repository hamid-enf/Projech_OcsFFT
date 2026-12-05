// =====================================================================
// ENF OcsFFT - App / Views / MotorAnalyzerView.xaml.cs
// ---------------------------------------------------------------------------
// R138 (E4.2, the Motor pack UI): the tach + order workbench - RPM from
// the tach channel (hysteresis edges -> revolutions), the order
// amplitudes/phases on the vibration channel at N x rotation (the two
// captures may run at different rates - RPM is physical), and the
// non-synchronous probe (bearing/gearbox components live BETWEEN
// orders). Plain-language refusals everywhere; English-only (R110).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Motor;

namespace Enf.OcsFFT.App.Views
{
    public partial class MotorAnalyzerView : UserControl
    {
        private double[] _tach;
        private double _tachFs;
        private double[] _vibration;
        private double _vibFs;
        private OrderWaterfallResult _waterfall;

        public MotorAnalyzerView()
        {
            InitializeComponent();
        }

        // ---- loading ------------------------------------------------------

        private void OnLoadTach(object sender, RoutedEventArgs e)
        {
            CaptureData capture = LoadCapture("Load the TACH channel (encoder/one-per-rev)");
            if (capture == null) return;
            _tach = capture.Samples;
            _tachFs = capture.SampleRateHz;
            TachStat.Text = capture.Samples.Length.ToString("N0",
                CultureInfo.InvariantCulture) + " @ "
                + FormatValue(capture.SampleRateHz, "Hz");
            TachStat.Foreground = PassBrush;
            SetStatus("Tach loaded. Set the levels and pulses/rev, then Analyze.", null);
        }

        private void OnLoadVibration(object sender, RoutedEventArgs e)
        {
            CaptureData capture = LoadCapture("Load the VIBRATION channel (orders are measured here)");
            if (capture == null) return;
            _vibration = capture.Samples;
            _vibFs = capture.SampleRateHz;
            VibStat.Text = capture.Samples.Length.ToString("N0",
                CultureInfo.InvariantCulture) + " @ "
                + FormatValue(capture.SampleRateHz, "Hz");
            VibStat.Foreground = PassBrush;
            SetStatus("Vibration loaded. Analyze measures the orders on it.", null);
        }

        private CaptureData LoadCapture(string title)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = title,
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files (*.*)|*.*"
            };
            Window owner = Window.GetWindow(this);
            bool? accepted = owner == null ? dialog.ShowDialog() : dialog.ShowDialog(owner);
            if (accepted != true) return null;
            try
            {
                CaptureData capture = CaptureFile.Load(dialog.FileName);
                if (capture == null || capture.Samples == null
                    || capture.Samples.Length == 0)
                {
                    SetStatus("Cannot load - the capture is empty.", FailBrush);
                    return null;
                }
                return capture;
            }
            catch (Exception ex)
            {
                SetStatus("Cannot load - " + ex.Message, FailBrush);
                return null;
            }
        }

        // ---- analysis -------------------------------------------------------

        private void OnAnalyze(object sender, RoutedEventArgs e)
        {
            if (_tach == null)
            {
                SetStatus("Load a tach channel first.", FailBrush);
                return;
            }
            double low, high;
            int ppr;
            if (!TryParseNumber(LowBox.Text, out low) || !TryParseNumber(HighBox.Text, out high)
                || !int.TryParse(PprBox.Text, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out ppr))
            {
                SetStatus("INVALID - the levels and pulses/rev must be numbers.", FailBrush);
                return;
            }

            RpmProfile profile;
            try
            {
                profile = RpmAnalysis.Analyze(_tach, _tachFs, low, high, ppr);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID - " + ex.Message, FailBrush);
                return;
            }

            MeanValue.Text = profile.MeanRpm.ToString("0.##", CultureInfo.InvariantCulture);
            MinValue.Text = profile.MinRpm.ToString("0.##", CultureInfo.InvariantCulture);
            MaxValue.Text = profile.MaxRpm.ToString("0.##", CultureInfo.InvariantCulture);
            RevsValue.Text = profile.CompleteRevolutions.ToString(CultureInfo.InvariantCulture)
                + " of " + (profile.PulseCount / (double)profile.PulsesPerRevolution).ToString("0.#",
                    CultureInfo.InvariantCulture);
            PulsesValue.Text = profile.PulseCount.ToString(CultureInfo.InvariantCulture);
            double rotationHz = profile.MeanRpm / 60.0;
            RotValue.Text = rotationHz.ToString("0.###", CultureInfo.InvariantCulture)
                + " Hz (" + FormatValue(rotationHz, "rad/s") + ")";

            // ---- orders (need the vibration channel) ----------------------
            OrdersList.Items.Clear();
            ProbeValue.Text = "—";
            if (_vibration == null)
            {
                SetStatus("Analyzed - " + profile.CompleteRevolutions
                    + " revolutions, mean " + MeanValue.Text
                    + " RPM. Load a vibration channel for the orders.", PassBrush);
                return;
            }
            int[] orders;
            if (!TryParseOrders(OrdersBox.Text, out orders)) return;
            OrderRow[] rows;
            try
            {
                rows = OrderAnalysis.AmplitudesAtOrders(_vibration, _vibFs,
                    rotationHz, orders);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID - " + ex.Message, FailBrush);
                return;
            }
            foreach (OrderRow row in rows)
            {
                OrdersList.Items.Add(new OrderListRow
                {
                    Order = row.Order.ToString(CultureInfo.InvariantCulture),
                    F = row.FrequencyHz.ToString("0.##", CultureInfo.InvariantCulture),
                    Peak = FormatValue(row.PeakAmplitude, ""),
                    Rms = FormatValue(row.RmsAmplitude, ""),
                    Phase = (row.PhaseDeg >= 0 ? "+" : "")
                        + row.PhaseDeg.ToString("0.#", CultureInfo.InvariantCulture)
                });
            }

            // ---- the non-synchronous probe ----------------------------------
            double probeHz;
            if (ProbeBox.Text.Trim().Length > 0 && TryParseNumber(ProbeBox.Text, out probeHz)
                && probeHz > 0)
            {
                try
                {
                    double peak = OrderAnalysis.PeakAmplitudeAt(_vibration, _vibFs, probeHz);
                    ProbeValue.Text = FormatValue(probeHz, "Hz") + ": "
                        + FormatValue(peak, "") + " pk";
                }
                catch (Exception ex)
                {
                    SetStatus("INVALID - " + ex.Message, FailBrush);
                    return;
                }
            }

            SetStatus("Analyzed - mean " + MeanValue.Text + " RPM, rotation "
                + rotationHz.ToString("0.###", CultureInfo.InvariantCulture)
                + " Hz; " + rows.Length + " order(s) measured on the vibration channel.",
                PassBrush);
        }

        // ---- the waterfall (the RPM sweep) -----------------------------------

        private void OnAnalyzeSweep(object sender, RoutedEventArgs e)
        {
            if (_tach == null || _vibration == null)
            {
                SetStatus("The waterfall needs BOTH the tach and the vibration "
                    + "channel.", FailBrush);
                return;
            }
            if (_tachFs != _vibFs)
            {
                SetStatus("INVALID - the waterfall needs both channels on ONE "
                    + "clock (tach " + FormatValue(_tachFs, "Hz") + ", vibration "
                    + FormatValue(_vibFs, "Hz") + "). Capture them together; the "
                    + "steady-state tab is the cross-rate tool.", FailBrush);
                return;
            }
            double low, high;
            int ppr, blockSamples, hopSamples;
            if (!TryParseNumber(LowBox.Text, out low) || !TryParseNumber(HighBox.Text, out high)
                || !int.TryParse(PprBox.Text, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out ppr)
                || !int.TryParse(BlockBox.Text, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out blockSamples)
                || !int.TryParse(HopBox.Text, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out hopSamples))
            {
                SetStatus("INVALID - the levels, pulses/rev, block and hop must "
                    + "be numbers.", FailBrush);
                return;
            }
            int[] orders;
            if (!TryParseOrders(OrdersBox.Text, out orders)) return;
            try
            {
                int[] edges = RpmAnalysis.DetectRisingEdges(_tach, low, high);
                _waterfall = OrderWaterfall.Analyze(_vibration, _vibFs, edges,
                    ppr, orders, blockSamples, hopSamples);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID - " + ex.Message, FailBrush);
                return;
            }
            RenderWaterfall();

            int measured = _waterfall.Blocks.Count - _waterfall.SkippedBlocks;
            double minRpm = double.PositiveInfinity, maxRpm = double.NegativeInfinity;
            foreach (WaterfallBlock block in _waterfall.Blocks)
            {
                if (block.OrderPeaks == null) continue;
                if (block.Rpm < minRpm) minRpm = block.Rpm;
                if (block.Rpm > maxRpm) maxRpm = block.Rpm;
            }
            WaterfallStat.Text = _waterfall.Blocks.Count + " block(s), "
                + measured + " measured, " + _waterfall.SkippedBlocks
                + " without a tach reference";
            if (measured == 0)
            {
                SetStatus("INVALID - no block holds a measurable revolution; "
                    + "check the tach levels and pulses/rev.", FailBrush);
                return;
            }
            SetStatus("Sweep analyzed - RPM " + minRpm.ToString("0.#",
                CultureInfo.InvariantCulture) + " to " + maxRpm.ToString("0.#",
                CultureInfo.InvariantCulture) + " over " + measured
                + " block(s); brighter = stronger.", PassBrush);
        }

        private void OnWaterfallSizeChanged(object sender, SizeChangedEventArgs e)
        {
            RenderWaterfall();   // R132's lesson: a canvas redraws on resize
        }

        private void RenderWaterfall()
        {
            RpmCanvas.Children.Clear();
            HeatCanvas.Children.Clear();
            OrderWaterfallResult w = _waterfall;
            if (w == null) return;
            const double LeftPad = 52, RightPad = 10, TopPad = 6, BottomPad = 20;
            double heatW = HeatCanvas.ActualWidth, heatH = HeatCanvas.ActualHeight;
            double rpmH = RpmCanvas.ActualHeight;
            if (heatW < LeftPad + RightPad + 20 || heatH < TopPad + BottomPad + 20
                || RpmCanvas.ActualWidth < LeftPad + RightPad + 20 || rpmH < 12) return;

            int blocks = w.Blocks.Count;
            double colW = (heatW - LeftPad - RightPad) / blocks;
            double plotH = heatH - TopPad - BottomPad;
            int orderCount = w.Orders.Length;
            double rowH = plotH / orderCount;

            double maxAmp = 0;
            foreach (WaterfallBlock block in w.Blocks)
            {
                if (block.OrderPeaks == null) continue;
                foreach (double amp in block.OrderPeaks)
                {
                    if (amp > maxAmp) maxAmp = amp;
                }
            }

            for (int c = 0; c < blocks; c++)
            {
                WaterfallBlock block = w.Blocks[c];
                double x = LeftPad + c * colW;
                if (block.OrderPeaks == null)
                {
                    AddRect(HeatCanvas, x, TopPad, Math.Max(colW - 0.5, 0.5), plotH,
                        Color.FromArgb(40, 128, 128, 128));   // no reference
                    continue;
                }
                for (int r = 0; r < orderCount; r++)
                {
                    double t = maxAmp > 0 ? block.OrderPeaks[r] / maxAmp : 0;
                    byte alpha = (byte)(235 * Math.Pow(t, 0.6));
                    if (alpha > 0)
                    {
                        AddRect(HeatCanvas, x, TopPad + r * rowH,
                            Math.Max(colW - 0.5, 0.5), Math.Max(rowH - 0.5, 0.5),
                            Color.FromArgb(alpha, 0x1E, 0x88, 0xE5));
                    }
                }
            }
            for (int r = 0; r < orderCount; r++)
            {
                AddText(HeatCanvas, "o" + w.Orders[r].ToString(
                    CultureInfo.InvariantCulture), 6,
                    TopPad + r * rowH + Math.Max(rowH / 2 - 9, 0), 11);
            }
            int step = Math.Max(1, blocks / 10);
            for (int c = 0; c < blocks; c += step)
            {
                AddText(HeatCanvas, w.Blocks[c].TimeSec.ToString("0.##",
                    CultureInfo.InvariantCulture) + " s",
                    LeftPad + c * colW, heatH - BottomPad + 2, 10);
            }
            if (maxAmp <= 0)
            {
                AddText(HeatCanvas, "no amplitude in the measured blocks",
                    LeftPad + 4, TopPad + 2, 11);
            }

            // the RPM strip (a gap wherever a block has no reference)
            double minRpm = double.PositiveInfinity, maxRpm = double.NegativeInfinity;
            foreach (WaterfallBlock block in w.Blocks)
            {
                if (block.OrderPeaks == null) continue;
                if (block.Rpm < minRpm) minRpm = block.Rpm;
                if (block.Rpm > maxRpm) maxRpm = block.Rpm;
            }
            AddText(RpmCanvas, "RPM", 6, rpmH / 2 - 9, 10);
            if (minRpm == double.PositiveInfinity)
            {
                AddText(RpmCanvas, "no measured blocks", LeftPad + 4, 2, 11);
                return;
            }
            double span = Math.Max(maxRpm - minRpm, 1e-9);
            double lo = minRpm - span * 0.15, hi = maxRpm + span * 0.15;
            AddText(RpmCanvas, maxRpm.ToString("0.#", CultureInfo.InvariantCulture),
                28, 0, 10);
            AddText(RpmCanvas, minRpm.ToString("0.#", CultureInfo.InvariantCulture),
                28, rpmH - 14, 10);

            System.Windows.Shapes.Polyline line = null;
            for (int c = 0; c < blocks; c++)
            {
                WaterfallBlock block = w.Blocks[c];
                if (block.OrderPeaks == null) { line = null; continue; }
                if (line == null)
                {
                    var brush = new SolidColorBrush(Color.FromRgb(0x1B, 0x5E, 0x20));
                    brush.Freeze();
                    line = new System.Windows.Shapes.Polyline
                    {
                        Stroke = brush,
                        StrokeThickness = 1.4
                    };
                    RpmCanvas.Children.Add(line);
                }
                double px = LeftPad + (c + 0.5) * colW;
                double py = rpmH - 4 - (block.Rpm - lo) / (hi - lo) * (rpmH - 18);
                line.Points.Add(new Point(px, py));
            }
        }

        private static void AddRect(System.Windows.Controls.Canvas canvas,
            double x, double y, double width, double height, Color color)
        {
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = width,
                Height = height
            };
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            rect.Fill = brush;
            System.Windows.Controls.Canvas.SetLeft(rect, x);
            System.Windows.Controls.Canvas.SetTop(rect, y);
            canvas.Children.Add(rect);
        }

        private static void AddText(System.Windows.Controls.Canvas canvas,
            string text, double x, double y, double size)
        {
            var label = new TextBlock
            {
                Text = text,
                FontSize = size,
                FontFamily = new FontFamily("Consolas")
            };
            System.Windows.Controls.Canvas.SetLeft(label, x);
            System.Windows.Controls.Canvas.SetTop(label, y);
            canvas.Children.Add(label);
        }

        // ---- parsing ---------------------------------------------------------

        private static bool TryParseNumber(string text, out double value)
        {
            value = 0.0;
            if (text == null) return false;
            if (!double.TryParse(text.Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value)) return false;
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private bool TryParseOrders(string text, out int[] orders)
        {
            orders = null;
            var parsed = new List<int>();
            foreach (string part in (text ?? "").Split(','))
            {
                string trimmed = part.Trim();
                if (trimmed.Length == 0) continue;
                int order;
                if (!int.TryParse(trimmed, NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out order) || order < 1)
                {
                    SetStatus("INVALID - orders are integers >= 1, comma-separated "
                        + "(got '" + trimmed + "').", FailBrush);
                    return false;
                }
                parsed.Add(order);
            }
            if (parsed.Count == 0)
            {
                SetStatus("INVALID - specify at least one order (e.g. 1, 3, 5).", FailBrush);
                return false;
            }
            orders = parsed.ToArray();
            return true;
        }

        // ---- formatting + status ----------------------------------------------

        private static string FormatValue(double value, string unit)
        {
            if (double.IsInfinity(value)) return "∞";
            double abs = Math.Abs(value);
            string spacer = unit.Length > 0 ? " " : "";
            if (abs != 0 && abs < 1e-6) return (value * 1e9).ToString("0.##", CultureInfo.InvariantCulture) + " n" + unit;
            if (abs != 0 && abs < 1e-3) return (value * 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " u" + unit;
            if (abs < 1.0) return (value * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " m" + unit;
            if (abs < 1e6) return value.ToString("0.##", CultureInfo.InvariantCulture) + spacer + unit;
            return (value / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " M" + unit;
        }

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

        private void OnRunMotorAa3Twin(object sender, RoutedEventArgs e)
        {
            bool twin = Aa3TwinCheck != null && Aa3TwinCheck.IsChecked == true;
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            var foc = Enf.OcsFFT.Core.Signals.DspPhaseAA1FrontierEngine.RunLdoFlybackAndFocMotorAa1(2.2, fault ? 0.45 : 0.15, 8.0);
            var bearing = Enf.OcsFFT.Core.Signals.DspPhaseZ1ResearchEngine.RunBiomedDrlAndBearingOrderZ1(2400.0, 10.0);
            if (RotValue != null) RotValue.Text = "40.00 Hz (2400 RPM)";
            if (ProbeValue != null) ProbeValue.Text = "FOC Te=" + foc.FocTorqueNm.ToString("F2") + " N·m | BPFO=" + bearing.BpfoHz.ToString("F1") + " Hz";
            if (OrdersList != null)
            {
                OrdersList.Items.Clear();
                OrdersList.Items.Add(new OrderListRow { Order = "1X", F = "40.0", Peak = fault ? "1.85" : "0.28", Rms = fault ? "1.31" : "0.20", Phase = "12.4" });
                OrdersList.Items.Add(new OrderListRow { Order = "BPFO", F = bearing.BpfoHz.ToString("F1"), Peak = fault ? "2.40" : "0.05", Rms = fault ? "1.70" : "0.03", Phase = "45.0" });
                OrdersList.Items.Add(new OrderListRow { Order = "BPFI", F = bearing.BpfiHz.ToString("F1"), Peak = fault ? "1.12" : "0.04", Rms = fault ? "0.79" : "0.03", Phase = "-28.0" });
            }
            SetStatus("[AA3 IEEE 112 FOC/Bearing Twin] Twin=" + (twin ? "ON" : "OFF") + " | Fault=" + (fault ? "OUTER-RACE" : "HEALTHY")
                + " | BPFO=" + bearing.BpfoHz.ToString("F1") + " Hz | FOC Te=" + foc.FocTorqueNm.ToString("F2") + " N·m.", PassBrush);
        }

        private void OnRunMotAb3Kurtogram(object sender, RoutedEventArgs e)
        {
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            var res = Enf.OcsFFT.Core.Signals.AnalogDigitalPhaseAB3Engine.RunControlLeadLagAndKurtogramAb3(0.35, fault ? 2450.0 : 1200.0);
            SetStatus("[AB3 Lead-Lag & Kurtogram] " + res.Summary, fault ? WarnBrush : PassBrush);
        }

        private sealed class OrderListRow
        {
            public string Order { get; set; }
            public string F { get; set; }
            public string Peak { get; set; }
            public string Rms { get; set; }
            public string Phase { get; set; }
        }
    }
}
