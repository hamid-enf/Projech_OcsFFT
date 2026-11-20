// =====================================================================
// ENF OcsFFT — App / Controls / EngineeringNumericInput.cs
// ---------------------------------------------------------------------
// Reusable parameter widget combining:
//   * Label + Live Slider (real-time parameter sweep)
//   * Validated TextBox (green/red border on parse)
//   * SI Unit Prefix ComboBox (n / u / m / 1 / k / M / G)
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Controls
{
    public sealed class EngineeringNumericInput : StackPanel
    {
        private readonly TextBlock _labelText;
        private readonly Slider _slider;
        private readonly TextBox _valueBox;
        private readonly ComboBox _unitCombo;
        private bool _updating;
        private double _multiplier = 1.0;
        private string _baseUnit = "Hz";

        public event EventHandler ValueChanged;

        public double Value
        {
            get { return (_slider != null ? _slider.Value : 0.0) * _multiplier; }
        }

        public EngineeringNumericInput()
        {
            Margin = new Thickness(0, 2, 0, 4);

            var top = new DockPanel();
            _labelText = new TextBlock { FontSize = 11, VerticalAlignment = VerticalAlignment.Center };
            top.Children.Add(_labelText);

            _unitCombo = new ComboBox { Width = 54, FontSize = 10.5, Margin = new Thickness(4, 0, 0, 0) };
            DockPanel.SetDock(_unitCombo, Dock.Right);
            top.Children.Add(_unitCombo);

            _valueBox = new TextBox { Width = 68, FontSize = 11, FontFamily = new FontFamily("Consolas"), TextAlignment = TextAlignment.Right };
            DockPanel.SetDock(_valueBox, Dock.Right);
            top.Children.Add(_valueBox);

            Children.Add(top);

            _slider = new Slider { Minimum = 1, Maximum = 1000, Value = 100, Margin = new Thickness(0, 2, 0, 0) };
            Children.Add(_slider);

            _slider.ValueChanged += delegate
            {
                if (_updating) return;
                _updating = true;
                _valueBox.Text = _slider.Value.ToString("G4", CultureInfo.InvariantCulture);
                _valueBox.BorderBrush = Brushes.SeaGreen;
                _updating = false;
                EventHandler h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            };

            _valueBox.TextChanged += delegate
            {
                if (_updating) return;
                double v;
                if (double.TryParse((_valueBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v))
                {
                    _updating = true;
                    double clamped = Math.Max(_slider.Minimum, Math.Min(_slider.Maximum, v));
                    _slider.Value = clamped;
                    _valueBox.BorderBrush = Brushes.SeaGreen;
                    _updating = false;
                    EventHandler h = ValueChanged;
                    if (h != null) h(this, EventArgs.Empty);
                }
                else
                {
                    _valueBox.BorderBrush = Brushes.IndianRed;
                }
            };

            _unitCombo.SelectionChanged += delegate
            {
                if (_updating) return;
                UpdateMultiplier();
                EventHandler h = ValueChanged;
                if (h != null) h(this, EventArgs.Empty);
            };
        }

        public void Configure(string label, string baseUnit, double minScaled, double maxScaled, double initialScaled, int defaultPrefixIndex = 3)
        {
            _updating = true;
            _baseUnit = baseUnit ?? "";
            _labelText.Text = label ?? "Param";
            _slider.Minimum = minScaled;
            _slider.Maximum = maxScaled;
            _slider.Value = Math.Max(minScaled, Math.Min(maxScaled, initialScaled));
            _valueBox.Text = _slider.Value.ToString("G4", CultureInfo.InvariantCulture);

            _unitCombo.Items.Clear();
            _unitCombo.Items.Add("n" + _baseUnit);
            _unitCombo.Items.Add("µ" + _baseUnit);
            _unitCombo.Items.Add("m" + _baseUnit);
            _unitCombo.Items.Add(_baseUnit);
            _unitCombo.Items.Add("k" + _baseUnit);
            _unitCombo.Items.Add("M" + _baseUnit);
            _unitCombo.Items.Add("G" + _baseUnit);
            _unitCombo.SelectedIndex = Math.Max(0, Math.Min(6, defaultPrefixIndex));
            UpdateMultiplier();
            _updating = false;
        }

        private void UpdateMultiplier()
        {
            double[] mults = { 1e-9, 1e-6, 1e-3, 1.0, 1e3, 1e6, 1e9 };
            int idx = _unitCombo.SelectedIndex;
            _multiplier = (idx >= 0 && idx < mults.Length) ? mults[idx] : 1.0;
        }
    }
}
