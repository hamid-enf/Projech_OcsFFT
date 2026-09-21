// =====================================================================
// ENF OcsFFT - App / Views / MotorAnalyzerWindow.xaml.cs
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
    public partial class MotorAnalyzerWindow : Window
    {
        private double[] _tach;
        private double _tachFs;
        private double[] _vibration;
        private double _vibFs;

        public MotorAnalyzerWindow()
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
            if (dialog.ShowDialog(this) != true) return null;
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
        private static readonly SolidColorBrush FailBrush = MakeBrush(0xB7, 0x1C, 0x1C);

        private static SolidColorBrush MakeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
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
