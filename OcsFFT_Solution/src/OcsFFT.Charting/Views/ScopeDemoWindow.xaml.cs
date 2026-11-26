// =====================================================================
// ENF OcsFFT — Charting / Views / ScopeDemoWindow.xaml.cs
// ---------------------------------------------------------------------------
// Phase 2 smoke test: SciChart v8 wired end-to-end with a deterministic
// synthetic source (no hardware, no protocol — test-data-first rule).
//
// What this window proves:
//   1. SciChart renders in our process with the runtime licence applied;
//   2. FIFO streaming at performance-profile-driven tick rate and point
//      budget is smooth and measurable (FPS + points/s on screen);
//   3. The signal is *declared* — 1 MHz sine of amplitude 1 V + 20 mV RMS
//      noise — so the picture itself is a correctness check (0.707 V RMS).
//
// The chart surface lives in the XAML (colour properties are type-converted
// from strings, which survives SciChart SDK type changes); this file owns
// the data series, the stream loop and the benchmark readout.
// =====================================================================

using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals.Axes;

namespace Enf.OcsFFT.Charting.Views
{
    public partial class ScopeDemoWindow : Window
    {
        // ---- services / state ----
        private readonly PerformanceProfile _profile;
        private readonly FpsMeter _fps = new FpsMeter();
        private readonly DispatcherTimer _streamTimer;
        private readonly DispatcherTimer _statusTimer;

        private XyDataSeries<double, double> _series;
        private SignalGenerator _generator;
        private int _pointsPerTick = 20000;
        private long _totalAppended;
        private bool _running;

        public ScopeDemoWindow(PerformanceProfile profile)
        {
            Enf.OcsFFT.Charting.ChartingBoot.EnsureInitialized();
            InitializeComponent();
            _profile = profile;

            // Point budgets come from the performance tier — bounded, never
            // above the documented ScopeMaxPointsPerRender.
            int fifoCapacity = Math.Max(10000, Math.Min(2000000, profile.ScopeMaxPointsPerRender));
            _pointsPerTick = Math.Max(1000, Math.Min(500000, profile.ScopeMaxPointsPerRender / 10));

            _series = new XyDataSeries<double, double>
            {
                FifoCapacity = fifoCapacity
            };
            MainSeries.DataSeries = _series;

            PointsBox.Text = _pointsPerTick.ToString(System.Globalization.CultureInfo.InvariantCulture);

            ApplyPreset(0);

            _streamTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(Math.Max(4.0, _profile.FrameIntervalMs))
            };
            _streamTimer.Tick += OnStreamTick;

            _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            _statusTimer.Tick += OnStatusTick;
            _statusTimer.Start();

            CompositionTarget.Rendering += OnCompositionFrame;

            Closed += OnWindowClosed;
            UpdateBenchmarkText();
        }

        // ==================================================================
        // Source presets (declared parameters — the no-fake-data rule)
        // ==================================================================
        private void ApplyPreset(int index)
        {
            switch (index)
            {
                case 1: // 3-tone multitone
                    _generator = new SignalGenerator(
                        100000,
                        new[]
                        {
                            new Tone(10000, 0.50, 0),
                            new Tone(20000, 0.25, 90),
                            new Tone(35000, 0.10, 45)
                        },
                        noiseRms: 0.005,
                        dcOffset: 0,
                        seed: 0x454E46);
                    break;
                case 2: // broadband noise
                    _generator = new SignalGenerator(1000000, null, noiseRms: 0.25, dcOffset: 0, seed: 0x454E46);
                    break;
                default: // 1 MHz sine + noise — the smoke headline
                    _generator = SignalGenerator.DefaultSmoke(2500000);
                    break;
            }
            _series.Clear();
            _totalAppended = 0;
            _fps.Reset();
            UpdateBenchmarkText();
        }

        // ==================================================================
        // Streaming
        // ==================================================================
        private void OnStreamTick(object sender, EventArgs e)
        {
            if (!_running) return;

            int count = _pointsPerTick;
            double[] y = _generator.Generate(count);
            double t0 = ((double)_generator.SamplesEmitted - count) / _generator.SampleRateHz;
            double dt = 1.0 / _generator.SampleRateHz;
            double[] x = new double[count];
            for (int i = 0; i < count; i++)
            {
                x[i] = t0 + i * dt;
            }
            _series.Append(x, y);

            _totalAppended += count;
            _fps.AddPoints(count);
        }

        private void OnCompositionFrame(object sender, EventArgs e)
        {
            _fps.Frame();
        }

        private void OnStatusTick(object sender, EventArgs e)
        {
            UpdateBenchmarkText();
        }

        private void UpdateBenchmarkText()
        {
            long fifo = _series != null ? (_series.FifoCapacity ?? 0) : 0;
            string tier = _profile != null ? _profile.Tier.Label() : "?";
            BenchmarkText.Text =
                "profile " + tier.PadRight(8) +
                "| render " + _fps.Fps.ToString("0", System.Globalization.CultureInfo.InvariantCulture).PadLeft(4) + " FPS" +
                "| data " + Format.Rate((long)_fps.PointsPerSecond) +
                "| total " + Format.Points((int)Math.Min(int.MaxValue, _totalAppended)) +
                "| FIFO window " + Format.Points((int)Math.Min(int.MaxValue, fifo)) +
                "| tick " + (_profile != null ? _profile.FrameIntervalMs.ToString("0") : "?") + " ms";
        }

        // ==================================================================
        // UI events
        // ==================================================================
        private void OnStartStop(object sender, RoutedEventArgs e)
        {
            _running = !_running;
            if (_running)
            {
                _streamTimer.Start();
                StartStopButton.Content = "Stop";
            }
            else
            {
                _streamTimer.Stop();
                StartStopButton.Content = "Start";
            }
        }

        private void OnClear(object sender, RoutedEventArgs e)
        {
            _series.Clear();
            _generator.Reset();
            _totalAppended = 0;
            _fps.Reset();
            UpdateBenchmarkText();
        }

        private void OnPresetChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_series == null) return; // during InitializeComponent
            ApplyPreset(PresetCombo.SelectedIndex);
        }

        private void OnPointsChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            int parsed;
            if (int.TryParse(PointsBox.Text, out parsed))
            {
                _pointsPerTick = Math.Max(100, Math.Min(2000000, parsed));
            }
        }

        private void OnAutoRangeChanged(object sender, RoutedEventArgs e)
        {
            if (Chart == null) return; // event can fire during InitializeComponent
            AutoRange mode = AutoRangeCheck.IsChecked == true ? AutoRange.Always : AutoRange.Never;
            ((NumericAxis)Chart.XAxis).AutoRange = mode;
            ((NumericAxis)Chart.YAxis).AutoRange = mode;
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _streamTimer.Stop();
            _statusTimer.Stop();
            CompositionTarget.Rendering -= OnCompositionFrame;
        }
    }
}
