// Explicit decoded-only capture. No raw waveform or invented clock is shown.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;

namespace Enf.OcsFFT.App.Views
{
    internal sealed class BoardDecodedOnlyWindow : Window
    {
        private readonly EnfDevice _device;
        private readonly HwDecodeConfig _slot;
        private readonly int _rate, _depth, _groups, _lanes;
        private readonly ushort _mask;
        private readonly bool _primaryIsMiso;
        private readonly Action _onFinished;
        private readonly Action<string> _onStartupFallback;
        private readonly TextBlock _status;
        private readonly ListBox _rows;
        private readonly Button _stop;
        private volatile bool _cancel;
        private bool _running, _closeWhenStopped;
        private long _frames, _frameDrops, _rawGaps, _uiOmitted, _pendingFrameDrops;

        public BoardDecodedOnlyWindow(EnfDevice device, HwDecodeConfig slot, int rate,
            int depth, int groups, ushort mask, int lanes, bool primaryIsMiso,
            Action onFinished, Action<string> onStartupFallback)
        {
            _device = device ?? throw new ArgumentNullException("device");
            _slot = slot ?? throw new ArgumentNullException("slot");
            _rate = rate; _depth = depth; _groups = groups; _mask = mask;
            _lanes = lanes; _primaryIsMiso = primaryIsMiso; _onFinished = onFinished;
            _onStartupFallback = onStartupFallback;
            Title = "ENF LA · BOARD decoded-only SPI (no raw lanes)";
            Width = 950; Height = 540; MinWidth = 540; MinHeight = 350;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            var root = new DockPanel { Margin = new Thickness(14) };
            Content = root;
            var banner = new TextBlock {
                Text = "NEW BOARD SPI capture · " + (primaryIsMiso ? "MISO" : "MOSI")
                     + " primary data · decoded frames only (no raw chart or measured clock). "
                     + "The main chart still shows the previous HOST record. Stop may leave an unknown tail.",
                ToolTip = "Exclusive non-push DMA reader. MISO-only uses the SPI primary data input; "
                    + "its wire frame kind is MOSI, but the displayed kind is MISO from the explicit pin map. "
                    + "Time = board sample index / applied sample rate. "
                    + "This is not a re-decode of the previous raw record: compare only against a separately "
                    + "verified identical reference. No reconstructed physical level is available. "
                    + "An undrained stop tail is not proof of a complete capture. On refusal the main LA stays HOST.",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(banner, Dock.Top); root.Children.Add(banner);
            _stop = new Button { Content = "Stop decoded-only capture", MinHeight = 30,
                HorizontalAlignment = HorizontalAlignment.Left, Padding = new Thickness(8, 2, 8, 2) };
            _stop.Click += delegate { _cancel = true; _stop.IsEnabled = false; };
            DockPanel.SetDock(_stop, Dock.Top); root.Children.Add(_stop);
            _status = new TextBlock { Text = "Arming exclusive non-push reader…",
                TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 8) };
            DockPanel.SetDock(_status, Dock.Top); root.Children.Add(_status);
            _rows = new ListBox();
            root.Children.Add(_rows);
            Loaded += delegate { if (!_running) Start(); };
            Closed += delegate { if (_onFinished != null) _onFinished(); };
        }

        public void RequestStopAndClose()
        {
            _closeWhenStopped = true;
            _cancel = true;
            if (!_running) Close();
            else _status.Text = "Stopping board reader and releasing its decoder slot…";
        }

        protected override void OnClosing(CancelEventArgs e)
        {
            if (_running)
            {
                e.Cancel = true;
                _closeWhenStopped = true;
                _cancel = true;
                _status.Text = "Stopping board reader and releasing its decoder slot…";
            }
            base.OnClosing(e);
        }

        private void Start()
        {
            _running = true;
            Task.Run(delegate
            {
                string problem = null;
                int appliedRate = _rate;
                bool configured = false, armed = false, armAttempted = false, enteredLoop = false;
                try
                {
                    var session = _device.ConfigureLogicLive(_rate, _depth, _groups, _mask);
                    if (session.ActualRateHz > 0) appliedRate = session.ActualRateHz;
                    if (_cancel) return;
                    string refusal = _device.ConfigureDecode(new[] { _slot }, _lanes);
                    if (!string.IsNullOrEmpty(refusal)) throw new InvalidOperationException(refusal);
                    configured = true;
                    if (_cancel) return;
                    armAttempted = true;
                    if (!_device.TryArmLogicDecodeOnly(out refusal))
                        throw new InvalidOperationException(refusal ?? "non-push arm was refused");
                    armed = true;
                    EnfDecodeStats initial = _device.ReadDecodeStats();
                    if (initial.Refusal.Length != 0)
                        throw new InvalidOperationException(initial.Refusal);
                    uint lastGaps = initial.RawGapSamples;
                    uint lastPending = initial.PendingFrameDrops;
                    ulong lastIndex = initial.SampleIndex;
                    long lastFrameStart = -1;
                    int sampleRate = appliedRate;
                    Dispatcher.BeginInvoke(new Action(delegate {
                        _status.Text = "BOARD active · applied " + sampleRate.ToString("N0", CultureInfo.InvariantCulture)
                            + " samples/s · raw retention: NONE · max 48 frames/scan; excess lost and reported later"
                            + " · source gaps: monitored, not assumed zero";
                    }));
                    enteredLoop = true;
                    while (!_cancel)
                    {
                        EnfDecodeBatch batch = _device.ReadDecodeFrames(48);
                        if (batch.Refusal.Length != 0) throw new InvalidOperationException(batch.Refusal);
                        EnfDecodeStats stats = _device.ReadDecodeStats();
                        if (stats.Refusal.Length != 0) throw new InvalidOperationException(stats.Refusal);
                        if (stats.SampleIndex < lastIndex)
                            throw new InvalidOperationException("board decode cursor moved backwards; session provenance lost");
                        if (stats.SampleIndex - lastIndex >= (1UL << 32))
                            throw new InvalidOperationException("more than one 32-bit raw-gap counter lap passed between stats reads; loss is unknown");
                        lastIndex = stats.SampleIndex;
                        uint delta = unchecked(stats.RawGapSamples - lastGaps);
                        lastGaps = stats.RawGapSamples;
                        HwDecodeFrame[] copy = batch.Frames.ToArray();
                        foreach (HwDecodeFrame frame in copy)
                        {
                            if (frame.StartSample < lastFrameStart || frame.StartSample < 0
                                || (ulong)frame.StartSample > lastIndex)
                                throw new InvalidOperationException("board frame is outside the monotonic decoded sample cursor");
                            lastFrameStart = frame.StartSample;
                        }
                        long dropped = batch.Dropped;
                        ulong index = stats.SampleIndex;
                        uint pendingDrops = stats.PendingFrameDrops;
                        bool pendingChanged = pendingDrops != lastPending;
                        lastPending = pendingDrops;
                        if (delta != 0 || dropped != 0 || copy.Length != 0 || pendingChanged)
                        {
                            Dispatcher.BeginInvoke(new Action(delegate {
                                _rawGaps += delta;
                                _frameDrops += dropped;
                                _pendingFrameDrops = pendingDrops;
                                if (delta != 0)
                                    AddRow("GAP · " + delta.ToString("N0", CultureInfo.InvariantCulture)
                                        + " raw sample(s) lost since prior stats; exact boundary within this reply UNKNOWN; "
                                        + "firmware resets partial words, but do not infer continuity from row order");
                                if (dropped != 0)
                                    AddRow("DROP · " + dropped.ToString("N0", CultureInfo.InvariantCulture)
                                        + " decoded frame(s) omitted by board; not raw samples");
                                foreach (HwDecodeFrame frame in copy)
                                {
                                    _frames++;
                                    // Only the semantic label changes for a
                                    // MISO-only slot; values, flags, indices and
                                    // source remain the board's actual reply.
                                    HwDecodeFrame shown = frame;
                                    shown.Kind = BoardSpiDecodePlan.DisplayKind(frame.Kind, _primaryIsMiso);
                                    AddRow((shown.StartSample / (double)sampleRate).ToString("0.#########", CultureInfo.InvariantCulture)
                                        + " s · sample " + shown.StartSample.ToString(CultureInfo.InvariantCulture)
                                        + " · " + shown.KindLabel() + " · 0x" + shown.Value.ToString("X", CultureInfo.InvariantCulture)
                                        + " · " + shown.DescribeFlags());
                                }
                                _status.Text = "BOARD · " + _frames.ToString("N0", CultureInfo.InvariantCulture)
                                    + " frames · " + _frameDrops.ToString("N0", CultureInfo.InvariantCulture)
                                    + " reported frame drops + " + _pendingFrameDrops.ToString("N0", CultureInfo.InvariantCulture)
                                    + " pending · " + _rawGaps.ToString("N0", CultureInfo.InvariantCulture)
                                    + " known raw gap samples · board cursor " + index.ToString(CultureInfo.InvariantCulture)
                                    + " · " + _uiOmitted.ToString("N0", CultureInfo.InvariantCulture)
                                    + " oldest displayed rows evicted (UI only). No raw waveform.";
                            }));
                        }
                        if (copy.Length == 0 && delta == 0) Thread.Yield();
                    }
                }
                catch (Exception ex) { problem = ex.Message; }
                finally
                {
                    // An ARM with no confirmed ACK might have started the
                    // board. Do not auto-rearm HOST (or stop a different
                    // owner's run) in this uncertain state.
                    bool released = !armAttempted || armed;
                    if (armed) try { _device.StopLogic(); } catch (Exception ex)
                    { released = false; problem = (problem == null ? "" : problem + "; ") + "stop failed: " + ex.Message; }
                    if (configured) try
                    {
                        string refused = _device.ConfigureDecode(new HwDecodeConfig[0], _lanes);
                        if (refused.Length != 0)
                        { released = false; problem = (problem == null ? "" : problem + "; ") + "disarm refused: " + refused; }
                    }
                    catch (Exception ex)
                    { released = false; problem = (problem == null ? "" : problem + "; ") + "disarm failed: " + ex.Message; }
                    string verdict = problem;
                    bool fallback = released && verdict != null && !enteredLoop && !_cancel;
                    Dispatcher.BeginInvoke(new Action(delegate {
                        _running = false;
                        _stop.IsEnabled = false;
                        if (verdict != null)
                            AddRow("BOARD stopped/refused: " + verdict + " · HOST raw capture remains available; no board frames are relabelled HOST");
                        _status.Text = verdict == null
                            ? "BOARD stopped · no raw waveform retained · " + _frames + " frames / "
                                + _frameDrops + " reported frame drops / " + _pendingFrameDrops
                                + " pending frame drops / " + _rawGaps + " raw gap samples · undrained tail UNKNOWN"
                            : "BOARD stopped/refused: " + verdict + " · use HOST raw capture for fallback";
                        if (_closeWhenStopped || fallback) Close();
                        // Close first: its callback releases the exclusive
                        // owner before the ordinary HOST raw capture arms.
                        // A mid-stream fault does NOT splice two unrelated
                        // captures together; its partial BOARD rows remain.
                        if (fallback && _onStartupFallback != null)
                            _onStartupFallback(verdict);
                    }));
                }
            });
        }

        private void AddRow(string text)
        {
            if (_rows.Items.Count >= 2000) { _rows.Items.RemoveAt(0); _uiOmitted++; }
            _rows.Items.Add(text);
            _rows.ScrollIntoView(_rows.Items[_rows.Items.Count - 1]);
        }
    }
}
