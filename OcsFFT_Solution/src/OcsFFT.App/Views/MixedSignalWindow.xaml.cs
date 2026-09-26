// =====================================================================
// Enf.OcsFFT — App / Views / MixedSignalWindow.xaml.cs
// ---------------------------------------------------------------------------
// R167 (L6): the mixed-signal window. A pure VIEW of one MixedCapture
// (the one-clock container, Core): every zoom/scroll action re-slices
// the SAME window from the capture and feeds BOTH charts — the analog
// lines and the lane lanes are always the same samples, the same t0,
// the same span. No second buffer, no second clock: the single
// timebase is structural, not synchronized-after-the-fact.
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class MixedSignalWindow : Window
    {
        private const double DemoFs = 48000;

        private MixedCapture _capture;
        private double _zoom = 1.0;
        private double _offset;

        public MixedSignalWindow()
        {
            InitializeComponent();

            // R199 (wave 2): titled axes + SI ticks + the scope's toolbar
            AnalogChart.SetAxisStyle("Time (s)", "Voltage (V)",
                AxisTickStyle.Si, AxisTickStyle.Si);
            AnalogChart.AutoStickyZoom = true;
            AnalogZoomBar.Target = AnalogChart;

        }

        private void OnCapture(object sender, RoutedEventArgs e)
        {
            double depth;
            if (!double.TryParse((DepthBox.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out depth) || depth < 1 || depth > 4000000)
            {
                MessageBox.Show(this, "Samples must be a number between 1 and 4,000,000.",
                    "Capture", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                _capture = MixedDemo.Generate(DemoFs, (int)depth);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Capture failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            _zoom = 1.0;
            _offset = 0;
            OffsetSlider.Value = 0;
            Render();
        }

        private void OnZoomIn(object sender, RoutedEventArgs e)
        {
            _zoom = Math.Max(0.001, _zoom / 2.0);
            Render();
        }

        private void OnZoomOut(object sender, RoutedEventArgs e)
        {
            _zoom = Math.Min(1.0, _zoom * 2.0);
            Render();
        }

        private void OnExtents(object sender, RoutedEventArgs e)
        {
            _zoom = 1.0;
            _offset = 0;
            OffsetSlider.Value = 0;
            Render();
        }

        private void OnOffsetChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (_capture == null) return;
            _offset = e.NewValue;
            Render();
        }

        /// <summary>Re-slice ONE window from the capture and feed BOTH
        /// charts — the single timebase, by construction.</summary>
        private void Render()
        {
            if (_capture == null) return;

            int i0, count;
            MixedViewMath.Window(_capture.SampleCount, _zoom, _offset, out i0, out count);

            var words = new uint[count];
            Array.Copy(_capture.Words, i0, words, 0, count);
            LaneChart.BeginStream(Math.Max(1000, count + 16));
            LaneChart.AppendStream(words, _capture.SampleRateHz);

            int maxPoints = Math.Max(4096, count);
            for (int ch = 0; ch < MixedCapture.MaxAnalogChannels; ch++)
            {
                if (ch < _capture.AnalogChannelCount)
                {
                    var slice = new double[count];
                    Array.Copy(_capture.Analog[ch], i0, slice, 0, count);
                    AnalogChart.SetLineData(ch, slice, _capture.SampleRateHz, maxPoints);
                }
                else
                {
                    AnalogChart.ClearLine(ch);
                }
            }

            double t0Sec = i0 / _capture.SampleRateHz;
            double spanSec = count / _capture.SampleRateHz;
            ZoomText.Text = "window: " + count.ToString("N0", CultureInfo.InvariantCulture)
                + " / " + _capture.SampleCount.ToString("N0", CultureInfo.InvariantCulture)
                + " (" + (100.0 * count / _capture.SampleCount).ToString("0.#", CultureInfo.InvariantCulture) + "%)"
                + " @ t0 " + t0Sec.ToString("0.###", CultureInfo.InvariantCulture) + " s";
            StatusText.Text = _capture.AnalogChannelCount + " analog channels + "
                + _capture.LaneCount + " lanes · " + spanSec.ToString("0.###", CultureInfo.InvariantCulture)
                + " s span · one clock";
        }
    }
}
