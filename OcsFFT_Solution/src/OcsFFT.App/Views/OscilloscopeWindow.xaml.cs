// =====================================================================
// ENF OcsFFT — App / Views / OscilloscopeWindow.xaml.cs
// ---------------------------------------------------------------------------
// Phase 4 analog instrument, stage 1: four channels (CH1..CH4) over one
// shared time axis in rolling mode. Per channel: enable + declared test
// source (sine/square/triangle/sawtooth/noise/DC with frequency,
// amplitude, offset, duty, noise). Live measurements (Vpp/min/max/mean/
// RMS/frequency/duty) are computed by RunningMeasurements on the REAL
// sample stream; the status line reports the achieved throughput per
// channel so the point budget is transparent, never silently slowed.
//
// Stage 2 (next): manual V/div + s/div, edge trigger, cursors, capture
// (Single) and .enfcap replay into this view. The chart is the
// SimpleLineChart façade -- this file never touches SciChart.
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting;

namespace Enf.OcsFFT.App.Views
{
    public partial class OscilloscopeWindow : Window
    {
        private const int MetricCount = 8;

        private static readonly string[] MetricNames =
        {
            "Samples", "Vpp", "Vmin", "Vmax", "Mean", "RMS", "Frequency", "Duty"
        };

        private readonly PerformanceProfile _profile;
        private readonly FpsMeter _fps = new FpsMeter();
        private readonly DispatcherTimer _streamTimer;
        private readonly DispatcherTimer _statusTimer;

        private readonly CheckBox[] _enable;
        private readonly ComboBox[] _shape;
        private readonly TextBox[] _freq;
        private readonly TextBox[] _amp;
        private readonly TextBox[] _offset;
        private readonly TextBox[] _duty;
        private readonly TextBox[] _noise;

        private readonly ISampleSource[] _sources = new ISampleSource[ChannelCatalog.AnalogInputCount];
        private readonly RunningMeasurements[] _measurements = new RunningMeasurements[ChannelCatalog.AnalogInputCount];
        private readonly TextBlock[,] _cells = new TextBlock[MetricCount, ChannelCatalog.AnalogInputCount];

        private bool _running;
        private int _pointsPerTick;
        private int _enabledCount;
        private double _activeSampleRate;

        public OscilloscopeWindow(PerformanceProfile profile)
        {
            InitializeComponent();
            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced, HardwareCapabilities.Detect());

            _enable = new[] { Ch1Enable, Ch2Enable, Ch3Enable, Ch4Enable };
            _shape = new[] { Ch1Shape, Ch2Shape, Ch3Shape, Ch4Shape };
            _freq = new[] { Ch1Freq, Ch2Freq, Ch3Freq, Ch4Freq };
            _amp = new[] { Ch1Amp, Ch2Amp, Ch3Amp, Ch4Amp };
            _offset = new[] { Ch1Offset, Ch2Offset, Ch3Offset, Ch4Offset };
            _duty = new[] { Ch1Duty, Ch2Duty, Ch3Duty, Ch4Duty };
            _noise = new[] { Ch1Noise, Ch2Noise, Ch3Noise, Ch4Noise };
            for (int ch = 0; ch < _measurements.Length; ch++)
            {
                _measurements[ch] = new RunningMeasurements();
            }

            BuildMeasurementGrid();

            // Show the selected rate on the status line before the first Run.
            _activeSampleRate = SelectedSampleRate();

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
            UpdateStatus();
        }

        // ==================================================================
        // Measurement grid (built in code: 8 metrics x 4 channels)
        // ==================================================================
        private void BuildMeasurementGrid()
        {
            for (int row = 0; row < MetricCount + 1; row++)
            {
                MeasurementGrid.RowDefinitions.Add(new RowDefinition());
            }
            MeasurementGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(90) });
            for (int ch = 0; ch < ChannelCatalog.AnalogInputCount; ch++)
            {
                MeasurementGrid.ColumnDefinitions.Add(new ColumnDefinition
                {
                    Width = new GridLength(1, GridUnitType.Star)
                });
            }

            AddCell(0, 0, "", false, false);
            for (int ch = 0; ch < ChannelCatalog.AnalogInputCount; ch++)
            {
                AddCell(0, ch + 1, ChannelCatalog.AnalogInputName(ch), true, false);
            }
            for (int metric = 0; metric < MetricCount; metric++)
            {
                AddCell(metric + 1, 0, MetricNames[metric], true, false);
                for (int ch = 0; ch < ChannelCatalog.AnalogInputCount; ch++)
                {
                    AddCell(metric + 1, ch + 1, "\u2014", false, true);
                }
            }
        }

        private void AddCell(int row, int column, string text, bool bold, bool mono)
        {
            var cell = new TextBlock
            {
                Text = text,
                Margin = new Thickness(4, 1, 4, 1)
            };
            if (bold) cell.FontWeight = FontWeights.SemiBold;
            if (mono) cell.FontFamily = new FontFamily("Consolas");
            Grid.SetRow(cell, row);
            Grid.SetColumn(cell, column);
            MeasurementGrid.Children.Add(cell);
            if (mono)
            {
                _cells[row - 1, column - 1] = cell;
            }
        }

        // ==================================================================
        // Run / Stop
        // ==================================================================
        private void OnRunStop(object sender, RoutedEventArgs e)
        {
            if (_running)
            {
                Stop("Stopped.");
                return;
            }

            string error;
            if (!TryBuildSources(out error))
            {
                ConfigHint.Text = error;
                return;
            }

            for (int ch = 0; ch < _measurements.Length; ch++)
            {
                _measurements[ch].Reset();
            }

            // Bounded budgets from the performance tier (industrial rule:
            // never strain the system silently; achieved throughput is
            // reported on the status line).
            _pointsPerTick = Math.Max(1000, Math.Min(100000,
                _profile.ScopeMaxPointsPerRender / 10 / Math.Max(1, _enabledCount)));
            ScopeChart.BeginStream(Math.Max(10000, _profile.ScopeMaxPointsPerRender));
            ScopeChart.AutoRangeEnabled = AutoRangeCheck.IsChecked == true;

            _fps.Reset();
            _running = true;
            RunButton.Content = "Stop";
            ConfigHint.Text = "";
            _streamTimer.Start();
            UpdateStatus();
        }

        private bool TryBuildSources(out string error)
        {
            error = null;
            _enabledCount = 0;
            double fs = SelectedSampleRate();

            for (int ch = 0; ch < _sources.Length; ch++)
            {
                _sources[ch] = null;
                if (_enable[ch].IsChecked != true) continue;
                string name = ChannelCatalog.AnalogInputName(ch);

                double freq = Parse(_freq[ch].Text, 0, ref error, name + " frequency");
                double amp = Parse(_amp[ch].Text, 0, ref error, name + " amplitude");
                double off = Parse(_offset[ch].Text, 0, ref error, name + " offset");
                double duty = Parse(_duty[ch].Text, 0.5, ref error, name + " duty");
                double noise = Parse(_noise[ch].Text, 0, ref error, name + " noise");
                if (error != null) return false;

                if (amp < 0 || noise < 0)
                {
                    error = name + ": amplitude and noise must be >= 0.";
                    return false;
                }

                int shape = _shape[ch].SelectedIndex;
                if (shape >= 0 && shape <= 3)
                {
                    if (freq <= 0 || freq >= fs / 2)
                    {
                        error = name + ": frequency must be > 0 and < " +
                            (fs / 2).ToString("F0", CultureInfo.InvariantCulture) + " Hz at this sample rate.";
                        return false;
                    }
                    if (duty <= 0 || duty >= 1)
                    {
                        error = name + ": duty must be between 0 and 1 (exclusive).";
                        return false;
                    }
                    var tone = new Tone(freq, amp, 0, (WaveShape)shape, duty);
                    _sources[ch] = new SignalGenerator(fs, new[] { tone }, noise, off, 0x454E46 + ch);
                }
                else if (shape == 4)
                {
                    // Noise: the amplitude field is the RMS of the noise.
                    _sources[ch] = new SignalGenerator(fs, null, amp, off, 0x454E46 + ch);
                }
                else
                {
                    // DC level from the offset field.
                    _sources[ch] = new SignalGenerator(fs, null, 0, off, 0x454E46 + ch);
                }
                _enabledCount++;
            }

            if (_enabledCount == 0)
            {
                error = "Enable at least one channel.";
                return false;
            }

            _activeSampleRate = fs;
            return true;
        }

        private double SelectedSampleRate()
        {
            switch (RateCombo.SelectedIndex)
            {
                case 0: return 1000000;
                case 2: return 5000000;
                case 3: return 10000000;
                default: return 2500000;
            }
        }

        private void Stop(string reason)
        {
            _streamTimer.Stop();
            _running = false;
            RunButton.Content = "Run";
            ScopeChart.EndStream();
            if (reason != null)
            {
                ConfigHint.Text = reason;
            }
            UpdateStatus();
        }

        // ==================================================================
        // Streaming
        // ==================================================================
        private void OnStreamTick(object sender, EventArgs e)
        {
            if (!_running) return;

            for (int ch = 0; ch < _sources.Length; ch++)
            {
                ISampleSource source = _sources[ch];
                if (source == null) continue;

                double[] chunk = source.Generate(_pointsPerTick);
                if (chunk.Length == 0) continue;

                ScopeChart.AppendStream(ch, chunk, _activeSampleRate);
                _measurements[ch].Add(chunk);
                _fps.AddPoints(chunk.Length);
            }
        }

        private void OnCompositionFrame(object sender, EventArgs e)
        {
            _fps.Frame();
        }

        // ==================================================================
        // Status + measurements readout
        // ==================================================================
        private void OnStatusTick(object sender, EventArgs e)
        {
            UpdateStatus();
        }

        private void UpdateStatus()
        {
            double achievedPerChannel = _enabledCount > 0 ? _fps.PointsPerSecond / _enabledCount : 0;
            string tier = _profile.Tier.Label();
            StatusText.Text =
                "profile " + tier +
                "  |  fs " + FormatRate(_activeSampleRate) + "S/s" +
                "  |  achieved " + FormatRate(achievedPerChannel) + "S/s per channel" +
                "  |  " + _fps.Fps.ToString("F0", CultureInfo.InvariantCulture) + " FPS";

            for (int ch = 0; ch < ChannelCatalog.AnalogInputCount; ch++)
            {
                RunningMeasurements m = _measurements[ch];
                if (m.Count == 0)
                {
                    for (int metric = 0; metric < MetricCount; metric++)
                    {
                        _cells[metric, ch].Text = "\u2014";
                    }
                    continue;
                }

                _cells[0, ch].Text = m.Count.ToString("N0", CultureInfo.InvariantCulture);
                _cells[1, ch].Text = FormatValue(m.Vpp);
                _cells[2, ch].Text = FormatValue(m.Min);
                _cells[3, ch].Text = FormatValue(m.Max);
                _cells[4, ch].Text = FormatValue(m.Mean);
                _cells[5, ch].Text = FormatValue(m.Rms);
                _cells[6, ch].Text = FormatFrequency(m.FrequencyHz(_activeSampleRate));
                _cells[7, ch].Text = (m.Duty * 100).ToString("F1", CultureInfo.InvariantCulture) + " %";
            }
        }

        private static string FormatValue(double value)
        {
            return value.ToString("F4", CultureInfo.InvariantCulture);
        }

        private static string FormatFrequency(double hz)
        {
            if (hz >= 1e6) return (hz / 1e6).ToString("F3", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("F3", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("F1", CultureInfo.InvariantCulture) + " Hz";
        }

        private static string FormatRate(double value)
        {
            if (value >= 1e6) return (value / 1e6).ToString("F2", CultureInfo.InvariantCulture) + " M";
            if (value >= 1e3) return (value / 1e3).ToString("F1", CultureInfo.InvariantCulture) + " k";
            return value.ToString("F0", CultureInfo.InvariantCulture) + " ";
        }

        // ==================================================================
        // Config edits (restart acquisition, like rewiring a probe)
        // ==================================================================
        private void OnParameterTextChanged(object sender, TextChangedEventArgs e)
        {
            ConfigChanged();
        }

        private void OnSourceSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            ConfigChanged();
        }

        private void OnEnableToggled(object sender, RoutedEventArgs e)
        {
            ConfigChanged();
        }

        private void ConfigChanged()
        {
            if (_running)
            {
                Stop("Configuration changed \u2014 press Run to restart acquisition.");
            }
        }

        private void OnAutoRangeChanged(object sender, RoutedEventArgs e)
        {
            // Fires during XAML parsing before the chart exists; guard.
            if (ScopeChart == null) return;
            ScopeChart.AutoRangeEnabled = AutoRangeCheck.IsChecked == true;
        }

        private void OnClear(object sender, RoutedEventArgs e)
        {
            Stop(null);
            ScopeChart.ClearAll();
            for (int ch = 0; ch < _measurements.Length; ch++)
            {
                _measurements[ch].Reset();
            }
            ConfigHint.Text = "";
            UpdateStatus();
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            _running = false;
            _streamTimer.Stop();
            _statusTimer.Stop();
            CompositionTarget.Rendering -= OnCompositionFrame;
        }

        // ==================================================================
        // Tolerant parsing (Signal Lab conventions)
        // ==================================================================
        private static double Parse(string text, double fallback, ref string error, string field)
        {
            double value;
            if (double.TryParse((text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return value;
            }
            if (error == null) error = "Invalid number for " + field + ": \"" + (text ?? "").Trim() + "\"";
            return fallback;
        }
    }
}
