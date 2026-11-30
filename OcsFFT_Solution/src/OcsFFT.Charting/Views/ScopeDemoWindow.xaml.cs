// =====================================================================
// ENF OcsFFT — Charting / Views / ScopeDemoWindow.xaml.cs
// ---------------------------------------------------------------------------
// Native chart smoke test wired end-to-end with a deterministic
// synthetic source (no hardware, no protocol — test-data-first rule).
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Charting.Views
{
    public partial class ScopeDemoWindow : Window
    {
        private readonly PerformanceProfile _profile;
        private readonly FpsMeter _fps = new FpsMeter();
        private readonly DispatcherTimer _streamTimer;
        private readonly DispatcherTimer _statusTimer;

        private readonly int _fifoCapacity;
        private double[] _fifoX;
        private double[] _fifoY;
        private int _fifoCount;
        private int _fifoWrite;
        private SignalGenerator _generator;
        private int _pointsPerTick = 20000;
        private long _totalAppended;
        private bool _running;
        private bool _autoRange = true;
        private double _fixedYMin = -1.5;
        private double _fixedYMax = 1.5;

        public ScopeDemoWindow(PerformanceProfile profile)
        {
            InitializeComponent();
            try
            {
                if (Application.Current != null
                    && Application.Current.MainWindow != null
                    && Application.Current.MainWindow.Icon != null)
                {
                    Icon = Application.Current.MainWindow.Icon;
                }
            }
            catch { }
            _profile = profile;

            _fifoCapacity = Math.Max(4096, Math.Min(NativeDenseAnalog.MaxSamples, profile.ScopeMaxPointsPerRender));
            _fifoX = new double[_fifoCapacity];
            _fifoY = new double[_fifoCapacity];
            _pointsPerTick = Math.Max(1000, Math.Min(_fifoCapacity, profile.ScopeMaxPointsPerRender / 10));

            PointsBox.Text = _pointsPerTick.ToString(CultureInfo.InvariantCulture);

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

        private void ApplyPreset(int index)
        {
            switch (index)
            {
                case 1:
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
                case 2:
                    _generator = new SignalGenerator(1000000, null, noiseRms: 0.25, dcOffset: 0, seed: 0x454E46);
                    break;
                default:
                    _generator = SignalGenerator.DefaultSmoke(2500000);
                    break;
            }
            _fifoCount = 0;
            _fifoWrite = 0;
            if (Chart != null) Chart.Clear();
            _totalAppended = 0;
            _fps.Reset();
            if (BenchmarkText != null) UpdateBenchmarkText();
        }

        private void OnStreamTick(object sender, EventArgs e)
        {
            if (!_running || _generator == null) return;

            int count = _pointsPerTick;
            double[] y = _generator.Generate(count);
            double t0 = ((double)_generator.SamplesEmitted - count) / _generator.SampleRateHz;
            double dt = 1.0 / _generator.SampleRateHz;

            if (count >= _fifoCapacity)
            {
                int start = count - _fifoCapacity;
                for (int i = 0; i < _fifoCapacity; i++)
                {
                    _fifoX[i] = t0 + (start + i) * dt;
                    _fifoY[i] = y[start + i];
                }
                _fifoCount = _fifoCapacity;
                _fifoWrite = 0;
            }
            else
            {
                for (int i = 0; i < count; i++)
                {
                    _fifoX[_fifoWrite] = t0 + i * dt;
                    _fifoY[_fifoWrite] = y[i];
                    _fifoWrite++;
                    if (_fifoWrite >= _fifoCapacity) _fifoWrite = 0;
                    if (_fifoCount < _fifoCapacity) _fifoCount++;
                }
            }

            if (_fifoCount >= 2 && Chart != null)
            {
                double[] xs = new double[_fifoCount];
                double[] ys = new double[_fifoCount];
                int oldest = _fifoCount < _fifoCapacity ? 0 : _fifoWrite;
                double minY = double.PositiveInfinity;
                double maxY = double.NegativeInfinity;
                for (int i = 0; i < _fifoCount; i++)
                {
                    int idx = oldest + i;
                    if (idx >= _fifoCapacity) idx -= _fifoCapacity;
                    xs[i] = _fifoX[idx];
                    double val = _fifoY[idx];
                    ys[i] = val;
                    if (val < minY) minY = val;
                    if (val > maxY) maxY = val;
                }

                double yMin = _fixedYMin;
                double yMax = _fixedYMax;
                if (_autoRange && minY <= maxY)
                {
                    double pad = Math.Max(0.05, (maxY - minY) * 0.1);
                    yMin = minY - pad;
                    yMax = maxY + pad;
                    _fixedYMin = yMin;
                    _fixedYMax = yMax;
                }
                if (yMax - yMin < 1e-3)
                {
                    double mid = 0.5 * (yMin + yMax);
                    yMin = mid - 0.5e-3;
                    yMax = mid + 0.5e-3;
                }

                if (xs[_fifoCount - 1] - xs[0] >= NativeTrace.MinimumSpan)
                {
                    Chart.SetDenseAnalog(new NativeDenseAnalog(xs, ys, null), yMin, yMax);
                }
            }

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
            string tier = _profile != null ? _profile.Tier.Label() : "?";
            string tickMs = _profile != null ? _profile.FrameIntervalMs.ToString("0", CultureInfo.InvariantCulture) : "?";
            BenchmarkText.Text =
                "profile " + tier.PadRight(8) +
                "| render " + _fps.Fps.ToString("0", CultureInfo.InvariantCulture).PadLeft(4) + " FPS" +
                "| data " + Format.Rate((long)_fps.PointsPerSecond) +
                "| total " + Format.Points((int)Math.Min(int.MaxValue, _totalAppended)) +
                "| FIFO window " + Format.Points(_fifoCapacity) +
                "| tick " + tickMs + " ms";
        }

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
            _fifoCount = 0;
            _fifoWrite = 0;
            if (Chart != null) Chart.Clear();
            if (_generator != null) _generator.Reset();
            _totalAppended = 0;
            _fps.Reset();
            UpdateBenchmarkText();
        }

        private void OnPresetChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (_fifoX == null) return;
            ApplyPreset(PresetCombo.SelectedIndex);
        }

        private void OnPointsChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            int parsed;
            if (int.TryParse(PointsBox.Text, out parsed))
            {
                _pointsPerTick = Math.Max(100, Math.Min(NativeDenseAnalog.MaxSamples, parsed));
            }
        }

        private void OnAutoRangeChanged(object sender, RoutedEventArgs e)
        {
            _autoRange = AutoRangeCheck != null && AutoRangeCheck.IsChecked == true;
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _streamTimer.Stop();
            _statusTimer.Stop();
            CompositionTarget.Rendering -= OnCompositionFrame;
        }
    }
}
