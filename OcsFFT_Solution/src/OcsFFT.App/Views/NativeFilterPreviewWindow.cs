// Experimental, display-only response preview. No acquisition, design or CSV authority.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core;

namespace Enf.OcsFFT.App.Views
{
    public enum NativeFilterPreviewSource { SyntheticLab, FilterDesignerSnapshot }

    /// <summary>A separate, opt-in display of a copied filter response. It does
    /// not calculate a filter, export data, or replace an existing chart.</summary>
    public sealed class NativeFilterPreviewWindow : Window
    {
        private readonly NativeChartSurface _chart;
        private readonly TextBlock _sourceText, _statusText, _sampleText;
        private readonly Button _refreshButton, _previousSample, _nextSample;
        private readonly Button _axisButton, _gridButton, _borderButton, _paletteButton, _modeButton;
        private readonly TextBlock _gutterText;
        private readonly TextBox _sampleFrequency;
        private string _sampleNotice = "";
        private NativeFilterResponse _response;
        private Action _refreshAction;
        private string _refreshNotice;
        private bool _updating, _hasFiniteRange;

        public NativeFilterPreviewWindow(NativeFilterResponse response, NativeFilterPreviewSource source, string description)
        {
            Title = "ENF Native Filter Preview — Experimental · " + BuildInfo.Id;
            Width = 880; Height = 600; MinWidth = 600; MinHeight = 440;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Solid(0x12, 0x17, 0x20); Foreground = Solid(0xE1, 0xE8, 0xF1);
            if (Application.Current != null && Application.Current.MainWindow != null)
                Icon = Application.Current.MainWindow.Icon;

            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = root;
            _sourceText = new TextBlock { FontSize = 13, TextWrapping = TextWrapping.Wrap,
                Foreground = Solid(0xF0, 0xB8, 0x65), Margin = new Thickness(0, 0, 0, 6) };
            Grid.SetRow(_sourceText, 0); root.Children.Add(_sourceText);
            var controls = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var fit = Button("Fit response"); var zoomIn = Button("Zoom +"); var zoomOut = Button("Zoom −");
            var left = Button("Pan ←"); var right = Button("Pan →");
            _refreshButton = Button("Refresh snapshot"); _refreshButton.IsEnabled = false;
            _refreshButton.ToolTip = "Available only when a source provides an explicit refresh.";
            _refreshButton.Click += delegate { if (_refreshAction != null) _refreshAction(); };
            _chart = new NativeChartSurface { MinHeight = 180 };
            fit.Click += delegate { _chart.Fit(); };
            zoomIn.Click += delegate { _chart.ZoomIn(); }; zoomOut.Click += delegate { _chart.ZoomOut(); };
            left.Click += delegate { _chart.PanLeft(); }; right.Click += delegate { _chart.PanRight(); };
            controls.Children.Add(fit); controls.Children.Add(zoomIn); controls.Children.Add(zoomOut);
            controls.Children.Add(left); controls.Children.Add(right); controls.Children.Add(_refreshButton);
            var displayToggle = Button("Appearance: SHOW"); controls.Children.Add(displayToggle);
            Grid.SetRow(controls, 1); root.Children.Add(controls);
            var appearance = new WrapPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 4) };
            displayToggle.ToolTip = "Display only; original response and CSV are unchanged.";
            displayToggle.Click += delegate
            {
                appearance.Visibility = appearance.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                displayToggle.Content = appearance.Visibility == Visibility.Visible ? "Appearance: HIDE" : "Appearance: SHOW";
            };
            _axisButton = Button("Y axis: RIGHT"); _gridButton = Button("Grid: ON"); _borderButton = Button("Border: ON");
            _paletteButton = Button("Palette: COOL"); _modeButton = Button("Response: LINE");
            var less = Button("Gutter −"); var more = Button("Gutter +");
            _gutterText = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 3) };
            _axisButton.Click += delegate { _chart.ToggleValueAxisSide(); };
            _gridButton.Click += delegate { _chart.ToggleGrid(); }; _borderButton.Click += delegate { _chart.ToggleBorder(); };
            _paletteButton.Click += delegate { _chart.CyclePalette(); }; _modeButton.Click += delegate { _chart.CycleAnalogRenderMode(); };
            less.Click += delegate { _chart.AdjustAxisGutter(-1); }; more.Click += delegate { _chart.AdjustAxisGutter(1); };
            appearance.Children.Add(_axisButton); appearance.Children.Add(less); appearance.Children.Add(more); appearance.Children.Add(_gutterText);
            appearance.Children.Add(_gridButton); appearance.Children.Add(_borderButton); appearance.Children.Add(_paletteButton); appearance.Children.Add(_modeButton);
            Grid.SetRow(appearance, 2); root.Children.Add(appearance);
            var sampleControls = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            sampleControls.Children.Add(new TextBlock { Text = "Sample Hz: ", VerticalAlignment = VerticalAlignment.Center });
            _sampleFrequency = new TextBox { Text = "0", Width = 105, Margin = new Thickness(0, 0, 6, 3),
                ToolTip = "Query within the snapshot frequency domain; decimal point, not comma." };
            var findSample = Button("Find nearest"); _previousSample = Button("Previous sample"); _nextSample = Button("Next sample");
            findSample.Click += delegate { FindSample(); };
            _previousSample.Click += delegate { MoveSample(-1); }; _nextSample.Click += delegate { MoveSample(1); };
            sampleControls.Children.Add(_sampleFrequency); sampleControls.Children.Add(findSample);
            sampleControls.Children.Add(_previousSample); sampleControls.Children.Add(_nextSample);
            Grid.SetRow(sampleControls, 3); root.Children.Add(sampleControls);
            Grid.SetRow(_chart, 4); root.Children.Add(_chart);
            _sampleText = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap,
                Foreground = Solid(0xF0, 0xD0, 0x87), Margin = new Thickness(0, 6, 0, 0) };
            Grid.SetRow(_sampleText, 5); root.Children.Add(_sampleText);
            _statusText = new TextBlock { FontSize = 11, TextWrapping = TextWrapping.Wrap,
                Foreground = Solid(0xB6, 0xC4, 0xD4), Margin = new Thickness(0, 6, 0, 0) };
            Grid.SetRow(_statusText, 6); root.Children.Add(_statusText);
            _chart.ViewportChanged += delegate { if (!_updating) { UpdateStatus(); UpdateSample(); UpdateAppearance(); } };
            ReplaceSnapshot(response, source, description, false);
            UpdateAppearance();
        }

        /// <summary>Replace the displayed immutable snapshot. Refusal leaves the
        /// old source and view intact. Retention is optional and conservative;
        /// a retained view can clip the new response without changing samples.</summary>
        public bool ReplaceSnapshot(NativeFilterResponse response, NativeFilterPreviewSource source,
            string description, bool retainView)
        {
            if (response == null) throw new ArgumentNullException("response");
            if (source != NativeFilterPreviewSource.SyntheticLab && source != NativeFilterPreviewSource.FilterDesignerSnapshot)
                throw new ArgumentOutOfRangeException("source");
            if (string.IsNullOrWhiteSpace(description) || description.Length > 200)
                throw new ArgumentException("A short source description is required.", "description");
            foreach (char c in description)
                if (char.IsControl(c)) throw new ArgumentException("Source description must not contain control characters.", "description");
            double dbMin, dbMax;
            bool finite = response.TryGetPaddedFiniteDbRange(out dbMin, out dbMax);
            if (!finite) { dbMin = -120; dbMax = 8; }
            bool retained;
            _updating = true;
            try { retained = _chart.UpdateFilterResponse(response, dbMin, dbMax, retainView && finite); }
            finally { _updating = false; }
            _response = response; _hasFiniteRange = finite; _refreshNotice = null;
            _sampleNotice = "New snapshot: sample selection cleared. ";
            UpdateSample();
            _sourceText.Text = (source == NativeFilterPreviewSource.SyntheticLab
                ? "SOURCE: SYNTHETIC LAB TEST" : "SOURCE: FILTER DESIGNER · EXPLICIT SNAPSHOT")
                + " · " + description + " · snapshot only, not acquired data or measurement. Does not update automatically."
                + (source == NativeFilterPreviewSource.FilterDesignerSnapshot
                    ? " Refresh snapshot copies the latest successful design on request." : "");
            UpdateStatus();
            return retained;
        }

        private void UpdateAppearance()
        {
            _axisButton.Content = "Y axis: " + (_chart.ValueAxisOnRight ? "RIGHT" : "LEFT");
            _gridButton.Content = "Grid: " + (_chart.ShowGrid ? "ON" : "OFF");
            _borderButton.Content = "Border: " + (_chart.ShowBorder ? "ON" : "OFF");
            _paletteButton.Content = "Palette: " + _chart.PaletteName;
            _modeButton.Content = "Response: " + (_chart.AnalogRenderMode == NativeAnalogRenderMode.Line ? "LINE"
                : (_chart.AnalogRenderMode == NativeAnalogRenderMode.Points ? "POINTS" : "LINE + POINTS"));
            _gutterText.Text = "Gutter +" + _chart.AxisGutterExtra.ToString("0", CultureInfo.InvariantCulture) + " DIP";
        }

        private void FindSample()
        {
            double frequency; int index;
            if (_sampleFrequency.Text == null || _sampleFrequency.Text.Length > 64
                || !double.TryParse(_sampleFrequency.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out frequency)
                || !_response.TryNearestSample(frequency, out index))
            {
                _sampleNotice = "Query refused: enter finite Hz within the snapshot domain; previous selection remains. ";
                UpdateSample(); return;
            }
            if (!_chart.SelectFilterSample(index))
            {
                _sampleNotice = "Selection refused: the displayed response is unavailable. "; UpdateSample(); return;
            }
            _sampleNotice = ""; UpdateSample();
        }

        private void MoveSample(int direction)
        {
            int current = _chart.SelectedFilterSample;
            int next = current + direction;
            if (current < 0 || (direction != -1 && direction != 1) || next < 0 || next >= _response.Count) return;
            if (!_chart.SelectFilterSample(next))
            {
                _sampleNotice = "Selection refused: the displayed response is unavailable. "; UpdateSample(); return;
            }
            _sampleNotice = ""; UpdateSample();
        }

        private void UpdateSample()
        {
            // The marker itself owns selection: the text and buttons must not
            // relabel a separate, potentially stale preview index.
            int selected = _chart.SelectedFilterSample;
            _previousSample.IsEnabled = selected > 0;
            _nextSample.IsEnabled = selected >= 0 && selected + 1 < _response.Count;
            if (selected < 0) { _sampleText.Text = _sampleNotice + "No sample selected."; return; }
            double hz = _response.Trace.XAt(selected), db = _response.Trace.YAt(selected);
            NativeResponseValueKind kind = _response.KindAt(selected);
            string value = kind == NativeResponseValueKind.Unknown ? "NaN (unknown)"
                : (kind == NativeResponseValueKind.NegativeInfinity ? "−∞"
                : (kind == NativeResponseValueKind.PositiveInfinity ? "+∞" : db.ToString("R", CultureInfo.InvariantCulture)));
            _sampleText.Text = _sampleNotice + "Original sample index " + selected.ToString(CultureInfo.InvariantCulture)
                + " of " + _response.Count.ToString(CultureInfo.InvariantCulture) + " (zero-based): "
                + hz.ToString("R", CultureInfo.InvariantCulture) + " Hz · " + value + " dB. "
                + "Nearest original, ties lower; no interpolation or measurement. "
                + (hz < _chart.Viewport.XMin || hz > _chart.Viewport.XMax
                    ? "Frequency outside current X view; Fit response can reveal it."
                    : (kind != NativeResponseValueKind.Finite ? "Frequency guide in view; nonfinite value has no fabricated Y point."
                        : (db < _chart.Viewport.YMin || db > _chart.Viewport.YMax
                            ? "Frequency guide in view; finite value outside current Y view."
                            : "Frequency guide and finite point within current view.")));
        }

        // The source owns refresh policy. No timer or background update is
        // installed, and closing an owned preview disconnects its callback.
        internal void BindRefresh(Action refresh)
        {
            _refreshAction = refresh;
            _refreshButton.IsEnabled = refresh != null;
        }

        internal void ReportRefreshSuccess()
        {
            _refreshNotice = "Latest successful design copied by request. ";
            UpdateStatus();
        }

        internal void ReportRefreshFailure(string reason)
        {
            _refreshNotice = "Refresh refused; previous snapshot remains. " + reason + " ";
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            if (_response == null) return;
            NativeViewport v = _chart.Viewport;
            _statusText.Text = _response.Count.ToString(CultureInfo.InvariantCulture) + " original points · finite "
                + _response.FiniteCount.ToString(CultureInfo.InvariantCulture) + " · −∞ "
                + _response.NegativeInfinityCount.ToString(CultureInfo.InvariantCulture) + " · +∞ "
                + _response.PositiveInfinityCount.ToString(CultureInfo.InvariantCulture) + " · unknown "
                + _response.UnknownCount.ToString(CultureInfo.InvariantCulture) + ". "
                + (_hasFiniteRange ? "Y fit from finite values. " : "No finite dB: default empty view, not a data floor. ")
                + "Infinity arrows are boundary symbols; NaN breaks the line. "
                + "View " + v.XMin.ToString("G5", CultureInfo.InvariantCulture) + ".."
                + v.XMax.ToString("G5", CultureInfo.InvariantCulture) + " Hz / "
                + v.YMin.ToString("G5", CultureInfo.InvariantCulture) + ".."
                + v.YMax.ToString("G5", CultureInfo.InvariantCulture) + " dB. "
                + _chart.NavigationMessage + " " + _refreshNotice;
        }

        private static Button Button(string text)
        {
            return new Button { Content = text, Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(0, 0, 6, 3) };
        }
        private static Brush Solid(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b)); brush.Freeze(); return brush;
        }
    }
}
