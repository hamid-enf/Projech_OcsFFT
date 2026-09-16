// =====================================================================
// ENF OcsFFT — App / Views / SignalLabWindow.xaml.cs
// ---------------------------------------------------------------------------
// The Create-Signal workbench (ENF brief): build a standardized signal
// (SignalRecipe), preview it live on the chart, record it into a capture
// and save/load .enfcap files. Everything runs on synthetic data — no
// hardware, no protocol (they come last, Phase 7).
//
// The chart is the SimpleLineChart façade from OcsFFT.Charting; this file
// never touches SciChart (single-boundary rule).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class SignalLabWindow : Window
    {
        /// <summary>
        /// One editable tone row (strings — parsed tolerantly). Members are
        /// PROPERTIES: WPF bindings cannot target fields (they would bind
        /// to nothing and silently never update).
        /// </summary>
        private sealed class ToneRow
        {
            public string FrequencyText { get; set; }
            public string AmplitudeText { get; set; }
            public string PhaseText { get; set; }
            public string DutyText { get; set; }
            public int ShapeIndex { get; set; }

            public ToneRow()
            {
                FrequencyText = "1000";
                AmplitudeText = "1";
                PhaseText = "0";
                DutyText = "0.5";
            }
        }

        private const int PreviewSamples = 65536;

        private readonly PerformanceProfile _profile;
        private readonly ObservableCollection<ToneRow> _tones = new ObservableCollection<ToneRow>();
        private readonly DispatcherTimer _playTimer;

        private ISampleSource _playSource;
        private CaptureBuffer _recordBuffer;
        private CaptureSnapshot _recordedSnapshot;
        private SignalRecipe _recordedRecipe;
        private CaptureData _loadedCapture;
        private bool _playing;

        public SignalLabWindow(PerformanceProfile profile)
        {
            InitializeComponent();
            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced, HardwareCapabilities.Detect());

            _tones.Add(new ToneRow());
            ToneList.ItemsSource = _tones;

            _playTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(Math.Max(4.0, _profile.FrameIntervalMs))
            };
            _playTimer.Tick += OnPlayTick;

            Closed += OnWindowClosed;
            UpdateValidation();
            UpdateArbCount();
        }

        /// <summary>
        /// Stage 3.7 hand-off: load an arbitrary-table recipe built by the
        /// waveform editor (points / expression / WAV-CSV import). Values
        /// are formatted with round-trippable "R" numbers, 16 per line.
        /// </summary>
        public void LoadArbitraryTable(double[] table, double sampleRateHz)
        {
            if (table == null || table.Length == 0)
            {
                throw new ArgumentException("Table needs at least one sample.");
            }
            if (sampleRateHz <= 0)
            {
                throw new ArgumentException("Sample rate must be positive.");
            }

            KindCombo.SelectedIndex = 2;   // Arbitrary
            SampleRateBox.Text = sampleRateHz.ToString("0.###", CultureInfo.InvariantCulture);

            var sb = new StringBuilder(table.Length * 14);
            for (int i = 0; i < table.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(i % 16 == 0 ? "\r\n" : " ");
                }
                sb.Append(table[i].ToString("R", CultureInfo.InvariantCulture));
            }
            ArbTableBox.Text = sb.ToString();
            UpdateValidation();
            UpdateArbCount();
        }

        // ==================================================================
        // Recipe <-> UI
        // ==================================================================
        private SignalRecipeKind SelectedKind()
        {
            switch (KindCombo.SelectedIndex)
            {
                case 1: return SignalRecipeKind.Sweep;
                case 2: return SignalRecipeKind.Arbitrary;
                case 3: return SignalRecipeKind.Am;
                case 4: return SignalRecipeKind.Fm;
                case 5: return SignalRecipeKind.Pwm;
                default: return SignalRecipeKind.Tones;
            }
        }

        /// <summary>Build a recipe from the form. Returns null + error text on parse failure.</summary>
        private SignalRecipe BuildRecipe(out string error)
        {
            error = null;
            var recipe = new SignalRecipe();
            recipe.Kind = SelectedKind();

            recipe.SampleRateHz = Parse(SampleRateBox.Text, 48000, ref error, "sample rate");

            switch (recipe.Kind)
            {
                case SignalRecipeKind.Sweep:
                    recipe.SweepStartHz = Parse(SweepStartBox.Text, 0, ref error, "sweep start");
                    recipe.SweepEndHz = Parse(SweepEndBox.Text, 0, ref error, "sweep end");
                    recipe.SweepPeriodSec = Parse(SweepPeriodBox.Text, 0, ref error, "sweep period");
                    recipe.SweepMode = SweepModeCombo.SelectedIndex == 1 ? SweepMode.Exponential : SweepMode.Linear;
                    break;

                case SignalRecipeKind.Arbitrary:
                    recipe.Table = ParseTable(ArbTableBox.Text);
                    if (recipe.Table.Length == 0)
                    {
                        error = "Arbitrary table needs at least one number.";
                    }
                    break;

                case SignalRecipeKind.Am:
                case SignalRecipeKind.Fm:
                    recipe.CarrierHz = Parse(CarrierBox.Text, 0, ref error, "carrier");
                    recipe.CarrierAmplitude = Parse(CarrierAmpBox.Text, 1, ref error, "carrier amplitude");
                    recipe.Depth = Parse(DepthBox.Text, 0, ref error, "depth");
                    recipe.DeviationHz = Parse(DeviationBox.Text, 0, ref error, "deviation");
                    var modulator = new SignalRecipe();
                    modulator.Kind = SignalRecipeKind.Tones;
                    modulator.SampleRateHz = recipe.SampleRateHz;
                    modulator.Seed = 1;
                    modulator.Tones.Add(new ToneRecipe
                    {
                        FrequencyHz = Parse(ModFreqBox.Text, 0, ref error, "modulator frequency"),
                        Amplitude = Parse(ModAmpBox.Text, 1, ref error, "modulator amplitude")
                    });
                    recipe.Modulator = modulator;
                    break;

                case SignalRecipeKind.Pwm:
                    recipe.PwmFrequencyHz = Parse(PwmFreqBox.Text, 0, ref error, "PWM frequency");
                    recipe.PwmDuty = Parse(PwmDutyBox.Text, 0.5, ref error, "PWM duty");
                    break;

                default: // Tones
                    recipe.DcOffset = Parse(DcBox.Text, 0, ref error, "DC offset");
                    recipe.NoiseRms = Parse(NoiseBox.Text, 0, ref error, "noise RMS");
                    recipe.Seed = (int)Parse(SeedBox.Text, 1, ref error, "seed");
                    foreach (ToneRow row in _tones)
                    {
                        var tone = new ToneRecipe
                        {
                            FrequencyHz = Parse(row.FrequencyText, 0, ref error, "tone frequency"),
                            Amplitude = Parse(row.AmplitudeText, 0, ref error, "tone amplitude"),
                            PhaseDeg = Parse(row.PhaseText, 0, ref error, "tone phase"),
                            Duty = Parse(row.DutyText, 0.5, ref error, "tone duty"),
                            Shape = ShapeFromIndex(row.ShapeIndex)
                        };
                        recipe.Tones.Add(tone);
                    }
                    break;
            }
            return recipe;
        }

        private static WaveShape ShapeFromIndex(int index)
        {
            switch (index)
            {
                case 1: return WaveShape.Square;
                case 2: return WaveShape.Triangle;
                case 3: return WaveShape.Sawtooth;
                default: return WaveShape.Sine;
            }
        }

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

        private static double[] ParseTable(string text)
        {
            var values = new List<double>();
            if (string.IsNullOrEmpty(text)) return values.ToArray();
            string normalized = text.Replace(',', ' ').Replace(';', ' ').Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
            foreach (string token in normalized.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                double value;
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                {
                    values.Add(value);
                }
            }
            return values.ToArray();
        }

        private void UpdateValidation()
        {
            string error;
            SignalRecipe recipe = BuildRecipe(out error);
            if (error != null)
            {
                ValidationText.Text = "✗ " + error;
                ValidationText.Foreground = FindBrush("Brush.Error", System.Windows.Media.Brushes.OrangeRed);
                return;
            }
            string invalid = recipe.Validate();
            if (invalid != null)
            {
                ValidationText.Text = "✗ " + invalid;
                ValidationText.Foreground = FindBrush("Brush.Error", System.Windows.Media.Brushes.OrangeRed);
                return;
            }
            ValidationText.Text = "✓ " + recipe.Describe();
            ValidationText.Foreground = FindBrush("Brush.TextDim", System.Windows.Media.Brushes.Gray);
        }

        private static System.Windows.Media.Brush FindBrush(string key, System.Windows.Media.Brush fallback)
        {
            object found = Application.Current != null ? Application.Current.TryFindResource(key) : null;
            return found as System.Windows.Media.Brush ?? fallback;
        }

        // ==================================================================
        // Preview / play
        // ==================================================================
        private void OnPreview(object sender, RoutedEventArgs e)
        {
            string error;
            SignalRecipe recipe = BuildRecipe(out error);
            if (error == null) error = recipe.Validate();
            if (error != null)
            {
                MessageBox.Show(this, error, "Signal invalid", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            StopPlay();
            try
            {
                ISampleSource source = SignalFactory.Create(recipe);
                int count = (int)Math.Min(PreviewSamples, Math.Max(1024, _profile.ScopeMaxPointsPerRender));
                double[] samples = source.Generate(count);
                PreviewChart.SetLineData(0, samples, recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                PreviewStatus.Text = recipe.Describe();
                UpdateStatus("preview: " + samples.Length + " samples @ " +
                             Format.Points((int)Math.Min(int.MaxValue, recipe.SampleRateHz)) + " Hz");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Preview failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnPlay(object sender, RoutedEventArgs e)
        {
            if (_playing)
            {
                StopPlay();
                return;
            }

            string error;
            SignalRecipe recipe = BuildRecipe(out error);
            if (error == null) error = recipe.Validate();
            if (error != null)
            {
                MessageBox.Show(this, error, "Signal invalid", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            try
            {
                _playSource = SignalFactory.Create(recipe);
                PreviewChart.BeginStream(Math.Max(10000, _profile.ScopeMaxPointsPerRender));
                _playTimer.Start();
                _playing = true;
                PlayButton.Content = "Stop";
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Play failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnPlayTick(object sender, EventArgs e)
        {
            if (!_playing || _playSource == null) return;
            int pointsPerTick = 2048;
            double[] chunk = _playSource.Generate(pointsPerTick);
            if (chunk.Length == 0)
            {
                StopPlay();
                return;
            }
            PreviewChart.AppendStream(0, chunk, _playSource.SampleRateHz);
        }

        private void StopPlay()
        {
            _playTimer.Stop();
            _playing = false;
            _playSource = null;
            PlayButton.Content = "Play";
            PreviewChart.EndStream();
        }

        private void OnClearChart(object sender, RoutedEventArgs e)
        {
            StopPlay();
            PreviewChart.ClearAll();
            PreviewStatus.Text = "";
            UpdateStatus("cleared");
        }

        // ==================================================================
        // Record
        // ==================================================================
        private void OnRecord(object sender, RoutedEventArgs e)
        {
            string error;
            SignalRecipe recipe = BuildRecipe(out error);
            if (error == null) error = recipe.Validate();
            if (error != null)
            {
                MessageBox.Show(this, error, "Signal invalid", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            double duration = Parse(DurationBox.Text, 0, ref error, "duration");
            if (error != null || duration <= 0 || duration > 3600)
            {
                MessageBox.Show(this, "Duration must be between 0 and 3600 seconds.", "Duration",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            StopPlay();
            RecordButton.IsEnabled = false;
            SaveButton.IsEnabled = false;
            RecordStatus.Text = "Recording…";

            long sampleCount = (long)Math.Ceiling(duration * recipe.SampleRateHz);
            // Hard ceiling: 200 M samples (1.6 GB) — beyond this refuse politely.
            if (sampleCount > 200L * 1000 * 1000)
            {
                MessageBox.Show(this, "Recording too large: " + sampleCount + " samples. Reduce duration or sample rate.",
                    "Recording", MessageBoxButton.OK, MessageBoxImage.Warning);
                RecordButton.IsEnabled = true;
                RecordStatus.Text = "";
                return;
            }

            var buffer = new CaptureBuffer((int)Math.Min(int.MaxValue, sampleCount),
                CaptureOverflowPolicy.StopWhenFull,
                recipe.SampleRateHz,
                recipe.Describe(),
                recipe.ToDict());
            _recordBuffer = buffer;
            _recordedRecipe = recipe;

            Task.Run(delegate
            {
                long recorded = 0;
                try
                {
                    ISampleSource source = SignalFactory.Create(recipe);
                    recorded = CaptureRecorder.Record(source, sampleCount, buffer,
                        delegate (long done)
                        {
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                RecordStatus.Text = "Recording… " + Format.Points((int)Math.Min(int.MaxValue, done)) +
                                                    " / " + Format.Points((int)Math.Min(int.MaxValue, sampleCount)) + " samples";
                            }));
                        }, null);
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        RecordStatus.Text = "Recording failed: " + ex.Message;
                        RecordButton.IsEnabled = true;
                    }));
                    return;
                }

                long finalRecorded = recorded;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    CaptureSnapshot snap = buffer.Snapshot();
                    _recordedSnapshot = snap;
                    RecordStatus.Text = "Recorded " + Format.Points((int)Math.Min(int.MaxValue, snap.TotalAppended)) +
                                        " samples (" + (snap.TotalAppended / recipe.SampleRateHz).ToString("0.###") + " s)" +
                                        (snap.DroppedCount > 0 ? " · dropped " + snap.DroppedCount : "");
                    RecordButton.IsEnabled = true;
                    SaveButton.IsEnabled = snap.Samples.Length > 0;
                    UpdateStatus("recorded: " + snap.Samples.Length + " retained samples");
                }));
            });
        }

        private void OnSaveCapture(object sender, RoutedEventArgs e)
        {
            if (_recordedSnapshot == null || _recordedRecipe == null) return;

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save capture",
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*",
                FileName = "signal.enfcap"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                var data = new CaptureData
                {
                    SampleRateHz = _recordedRecipe.SampleRateHz,
                    Samples = _recordedSnapshot.Samples,
                    CreatedUtc = DateTime.UtcNow,
                    SourceType = "recipe/" + _recordedRecipe.Kind.ConfigValue(),
                    SourceParams = _recordedRecipe.ToDict()
                };
                CaptureFile.Save(dialog.FileName, data);
                RecordStatus.Text = "Saved " + dialog.FileName;
                Log.Info("SignalLab: saved capture " + dialog.FileName + " (" + data.Samples.Length + " samples)");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Save failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ==================================================================
        // Capture file
        // ==================================================================
        private void OnOpenCapture(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open capture",
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                _loadedCapture = CaptureFile.Load(dialog.FileName);
                LoadedInfo.Text = dialog.FileName + "\n" +
                                  _loadedCapture.Samples.Length + " samples @ " +
                                  _loadedCapture.SampleRateHz.ToString("0.##") + " Hz · " +
                                  (_loadedCapture.Samples.Length / _loadedCapture.SampleRateHz).ToString("0.###") + " s · " +
                                  "source: " + (string.IsNullOrEmpty(_loadedCapture.SourceType) ? "unknown" : _loadedCapture.SourceType) + " · " +
                                  (_loadedCapture.CreatedUtc == default(DateTime) ? "date unknown" : _loadedCapture.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"));
                LoadPreviewButton.IsEnabled = true;
                Log.Info("SignalLab: loaded capture " + dialog.FileName);
            }
            catch (Exception ex)
            {
                _loadedCapture = null;
                LoadPreviewButton.IsEnabled = false;
                LoadedInfo.Text = "";
                MessageBox.Show(this, ex.Message, "Cannot open capture", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnShowLoaded(object sender, RoutedEventArgs e)
        {
            if (_loadedCapture == null) return;
            StopPlay();
            PreviewChart.SetLineData(0, _loadedCapture.Samples, _loadedCapture.SampleRateHz,
                _profile.ScopeMaxPointsPerRender);
            PreviewStatus.Text = "capture: " + _loadedCapture.SourceType;
            UpdateStatus("showing " + Format.Points((int)Math.Min(int.MaxValue, _loadedCapture.Samples.Length)) +
                         " loaded samples (display-decimated to " +
                         Format.Points(_profile.ScopeMaxPointsPerRender) + ")");
        }

        // ==================================================================
        // Editor events
        // ==================================================================
        private void OnKindChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TonesPanel == null) return; // during InitializeComponent
            SignalRecipeKind kind = SelectedKind();
            TonesPanel.Visibility = kind == SignalRecipeKind.Tones ? Visibility.Visible : Visibility.Collapsed;
            SweepPanel.Visibility = kind == SignalRecipeKind.Sweep ? Visibility.Visible : Visibility.Collapsed;
            ArbPanel.Visibility = kind == SignalRecipeKind.Arbitrary ? Visibility.Visible : Visibility.Collapsed;
            ModPanel.Visibility = (kind == SignalRecipeKind.Am || kind == SignalRecipeKind.Fm)
                ? Visibility.Visible : Visibility.Collapsed;
            PwmPanel.Visibility = kind == SignalRecipeKind.Pwm ? Visibility.Visible : Visibility.Collapsed;
            UpdateValidation();
        }

        private void OnParameterTextChanged(object sender, TextChangedEventArgs e)
        {
            if (ValidationText == null) return; // during InitializeComponent
            UpdateValidation();
            if (ArbCountText != null) UpdateArbCount();
        }

        private void OnParameterSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ValidationText == null) return; // during InitializeComponent
            UpdateValidation();
        }

        private void UpdateArbCount()
        {
            if (ArbCountText == null) return;
            ArbCountText.Text = ParseTable(ArbTableBox == null ? "" : ArbTableBox.Text).Length + " samples in table";
        }

        private void OnAddTone(object sender, RoutedEventArgs e)
        {
            _tones.Add(new ToneRow());
            UpdateValidation();
        }

        private void OnRemoveTone(object sender, RoutedEventArgs e)
        {
            var row = (sender as FrameworkElement).DataContext as ToneRow;
            if (row != null && _tones.Count > 0)
            {
                _tones.Remove(row);
                UpdateValidation();
            }
        }

        // ==================================================================
        // misc
        // ==================================================================
        private void UpdateStatus(string text)
        {
            StatusLine.Text = text;
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            StopPlay();
        }
    }
}
