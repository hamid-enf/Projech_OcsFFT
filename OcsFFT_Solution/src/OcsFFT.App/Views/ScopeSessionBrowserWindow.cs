// Bounded, file-backed ENFLOG browser shared by Scope and Signal Lab.
// Visual playback is PC-only. This window has NO route to an AWG or DAC.
using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public sealed class ScopeSessionBrowserWindow : Window
    {
        private readonly string _path;
        private readonly PerformanceProfile _profile;
        private readonly ComboBox _epochs = new ComboBox { MinWidth = 280, Margin = new Thickness(4) };
        private readonly TextBox _start = new TextBox { Width = 105, Text = "0", Margin = new Thickness(4) };
        private readonly TextBox _count = new TextBox { Width = 105, Margin = new Thickness(4) };
        private readonly TextBlock _status = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8) };
        private readonly SimpleLineChart _chart = new SimpleLineChart();
        private readonly DispatcherTimer _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(100) };
        private readonly Stopwatch _clock = new Stopwatch();
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly SemaphoreSlim _viewGate = new SemaphoreSlim(1, 1);
        private ScopeSessionIndexedView _session;
        private long _playStart, _playCount;
        private int _viewGeneration;
        private bool _playing;

        public ScopeSessionBrowserWindow(string path, PerformanceProfile profile)
        {
            _path = path; _profile = profile;
            Title = "ENFLOG · continuous-epoch browser · PC preview only";
            Width = 1050; Height = 670; MinWidth = 690; MinHeight = 410;
            var layout = new DockPanel(); Content = layout;
            var tools = new StackPanel(); DockPanel.SetDock(tools, Dock.Top); layout.Children.Add(tools);
            var row1 = new WrapPanel { Margin = new Thickness(6) }; tools.Children.Add(row1);
            row1.Children.Add(new TextBlock { Text = "Epoch (channel · unit · rate · mode):", VerticalAlignment = VerticalAlignment.Center });
            row1.Children.Add(_epochs);
            row1.Children.Add(new TextBlock { Text = "Start sample:", VerticalAlignment = VerticalAlignment.Center }); row1.Children.Add(_start);
            row1.Children.Add(new TextBlock { Text = "Count:", VerticalAlignment = VerticalAlignment.Center }); row1.Children.Add(_count);
            var row2 = new WrapPanel { Margin = new Thickness(6, 0, 6, 0) }; tools.Children.Add(row2);
            Add(row2, "Preview selection", (s, e) => RefreshSelection());
            Add(row2, "Entire epoch", (s, e) => { var epoch = Epoch; if (epoch == null) return;
                _start.Text = "0"; _count.Text = epoch.SampleCount.ToString(CultureInfo.InvariantCulture); RefreshSelection(); });
            Add(row2, "PC visual Play / Pause", (s, e) => TogglePlay());
            Add(row2, "Save exact range .enflog…", async (s, e) => await SaveSelection());
            Add(row2, "Send <= 8192 exact samples to Waveform Editor…", (s, e) => SendToEditor());
            tools.Children.Add(_status);
            _status.Text = "Checking integrity and indexing frames on a worker; large sessions may take time. No full waveform is loaded into memory.";
            layout.Children.Add(_chart);
            _epochs.SelectionChanged += (s, e) => { StopPlay(); var epoch = Epoch;
                if (epoch == null) return; _start.Text = "0";
                _count.Text = epoch.SampleCount.ToString(CultureInfo.InvariantCulture);
                _chart.SetAxisStyle("Time within epoch (s)", epoch.Unit == "A" ? "Current (A)" : "Voltage (V)", AxisTickStyle.Si, AxisTickStyle.Si);
                RefreshSelection(); };
            _chart.UserViewChanged += (s, e) => RefreshViewport();
            _timer.Tick += (s, e) => AdvancePlay();
            Closing += (s, e) => { StopPlay(); _lifetime.Cancel(); ++_viewGeneration; };
            Loaded += async (s, e) => await LoadIndex();
        }
        private static Button Add(Panel row, string title, RoutedEventHandler handler)
        {
            var b = new Button { Content = title, Padding = new Thickness(7, 3, 7, 3), Margin = new Thickness(3) };
            b.Click += handler; row.Children.Add(b); return b;
        }
        private ScopeSessionEpoch Epoch { get { return _session == null || _epochs.SelectedIndex < 0
            || _epochs.SelectedIndex >= _session.Epochs.Count ? null : _session.Epochs[_epochs.SelectedIndex]; } }
        private async Task LoadIndex()
        {
            try
            {
                var result = await Task.Run(() => ScopeSessionIndexedView.Open(_path, _lifetime.Token));
                if (_lifetime.IsCancellationRequested) return;
                _session = result;
                foreach (var epoch in result.Epochs)
                    _epochs.Items.Add("CH" + (epoch.Channel + 1) + " · " + epoch.Unit + " · "
                        + epoch.RateHz.ToString("G8", CultureInfo.InvariantCulture) + " Hz · " + epoch.Mode
                        + " · " + epoch.SampleCount.ToString("N0", CultureInfo.InvariantCulture) + " samples");
                _status.Text = result.Epochs.Count == 0 ? "No acquired waveform epochs in this sealed session."
                    : (result.Inspection.Recovered ? "RECOVERED PREFIX · unknown tail is omitted. " : "CRC-verified sealed session. ")
                      + "Choose ONE contiguous epoch. Chart points are display-only; save and editor handoff read originals.";
                if (_epochs.Items.Count > 0) _epochs.SelectedIndex = 0;
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { if (!_lifetime.IsCancellationRequested) _status.Text =
                "Cannot open: " + ex.Message + " · Recover an interrupted/corrupt session first (Scope > Replay & Recovery)."; }
        }
        private bool TrySelection(out ScopeSessionEpoch epoch, out long start, out long count)
        {
            epoch = Epoch; start = count = 0;
            if (epoch == null || !long.TryParse(_start.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out start)
                || !long.TryParse(_count.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out count)
                || start < 0 || count <= 0 || start >= epoch.SampleCount || count > epoch.SampleCount - start)
            { _status.Text = "Enter a nonempty start/count entirely inside ONE selected epoch; no gap filling or cross-epoch splice."; return false; }
            return true;
        }
        private void RefreshSelection()
        {
            ScopeSessionEpoch epoch; long start, count;
            if (!TrySelection(out epoch, out start, out count)) return;
            StopPlay();
            RequestView(epoch, start, count, true);
        }
        private void RefreshViewport()
        {
            var epoch = Epoch; if (epoch == null || _playing) return;
            double a, b;
            if (!_chart.TryGetVisibleXRange(out a, out b) || double.IsNaN(a) || double.IsNaN(b) || double.IsInfinity(a) || double.IsInfinity(b)) return;
            long start = (long)Math.Max(0, Math.Min(epoch.SampleCount - 1, Math.Floor(a * epoch.RateHz)));
            long end = (long)Math.Max(start + 1, Math.Min(epoch.SampleCount, Math.Ceiling(b * epoch.RateHz)));
            RequestView(epoch, start, end - start, false);
        }
        private void RequestView(ScopeSessionEpoch epoch, long start, long count, bool fit)
        {
            int generation = ++_viewGeneration;
            _status.Text = "Fetching bounded " + (fit ? "selection" : "visible viewport") + " from disk…";
            Task.Run(async () =>
            {
                await _viewGate.WaitAsync(_lifetime.Token);
                try
                {
                    if (_lifetime.IsCancellationRequested || generation != Volatile.Read(ref _viewGeneration))
                        return null;
                    return _session.View(epoch, start, count, 2048);
                }
                finally { _viewGate.Release(); }
            }, _lifetime.Token).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_lifetime.IsCancellationRequested || generation != _viewGeneration || epoch != Epoch) return;
                    if (t.IsFaulted) { _status.Text = "Viewport read failed: " + t.Exception.GetBaseException().Message; return; }
                    if (t.IsCanceled || t.Result == null) return;
                    try
                    {
                        var window = t.Result;
                        _chart.SetCaptureSparseData(0, window.Seconds, window.Values);
                        if (fit) _chart.SetXRange(start / epoch.RateHz, (start + count) / epoch.RateHz);
                        _status.Text = "CH" + (epoch.Channel + 1) + " · " + count.ToString("N0")
                            + " original samples · " + window.Seconds.Length + " rendered "
                            + (window.IsEnvelope ? "min/max envelope points (DISPLAY ONLY)" : "exact points")
                            + " · " + epoch.Unit + " · " + epoch.RateHz.ToString("G8", CultureInfo.InvariantCulture) + " Hz";
                    }
                    catch (Exception ex) { _status.Text = "Chart could not display viewport: " + ex.Message; }
                })), TaskScheduler.Default);
        }
        private void TogglePlay()
        {
            if (_playing) { StopPlay(); _status.Text = "PC visual play paused. No DAC output."; return; }
            ScopeSessionEpoch epoch; long start, count;
            if (!TrySelection(out epoch, out start, out count)) return;
            _playStart = start; _playCount = count; _clock.Restart(); _playing = true; _timer.Start();
            _status.Text = "PC visual play: one exact epoch, no hardware/AWG/DAC output. Stop with Play / Pause.";
        }
        private void AdvancePlay()
        {
            var epoch = Epoch; if (epoch == null) { StopPlay(); return; }
            double elapsedSamples = _clock.Elapsed.TotalSeconds * epoch.RateHz;
            if (elapsedSamples >= _playCount) { StopPlay(); _status.Text = "PC visual play complete; no DAC output."; return; }
            long position = _playStart + (long)elapsedSamples;
            long width = Math.Max(1, Math.Min(_playCount, (long)Math.Min(epoch.RateHz, 131072)));
            long first = Math.Max(_playStart, position - width / 2);
            long last = Math.Min(_playStart + _playCount, first + width);
            RequestView(epoch, first, last - first, true);
        }
        private void StopPlay() { _timer.Stop(); _clock.Stop(); _playing = false; }
        private async Task SaveSelection()
        {
            ScopeSessionEpoch epoch; long start, count;
            if (!TrySelection(out epoch, out start, out count)) return;
            var d = new Microsoft.Win32.SaveFileDialog { Filter = "ENF session (*.enflog)|*.enflog", FileName = "selection.enflog" };
            if (d.ShowDialog(this) != true) return;
            try
            {
                _status.Text = "Saving exact CRC-checked original samples on worker…";
                await Task.Run(() => _session.SaveRange(epoch, start, count, d.FileName, _lifetime.Token));
                if (!_lifetime.IsCancellationRequested) _status.Text = "Saved exact selection: " + d.FileName;
            }
            catch (Exception ex) { if (!_lifetime.IsCancellationRequested) _status.Text = "Save failed: " + ex.Message; }
        }
        private void SendToEditor()
        {
            ScopeSessionEpoch epoch; long start, count;
            if (!TrySelection(out epoch, out start, out count)) return;
            if (count > ScopeSessionIndexedView.MaxEditorTransfer)
            { _status.Text = "Editor handoff limited to 8192 EXACT samples. Reduce Count or save the full selection as .enflog."; return; }
            if (epoch.Unit != "V")
            { _status.Text = "Current (A) cannot be loaded as voltage (V): explicit calibrated A→V mapping is required. No implicit DAC scaling."; return; }
            if (MessageBox.Show(this, "Send " + count + " original V samples to Waveform Editor? This does NOT enable DAC output; inspect voltage limits, rate and calibration separately before hardware use.",
                    "Explicit editor transfer", MessageBoxButton.OKCancel, MessageBoxImage.Warning) != MessageBoxResult.OK) return;
            try
            {
                double[] originals = _session.ReadRange(epoch, start, (int)count);
                var editor = new ArbWaveEditorWindow(_profile);
                if (Owner != null) editor.Owner = Owner; // transfer remains open if browser closes
                editor.LoadExternalWaveform(originals, epoch.RateHz, "ENFLOG CH" + (epoch.Channel + 1) + " exact selection (V)");
                editor.Show(); _status.Text = "Sent exact V selection to editor. DAC output requires separate validation and confirmation.";
            }
            catch (Exception ex) { _status.Text = "Editor transfer failed: " + ex.Message; }
        }
    }
}
