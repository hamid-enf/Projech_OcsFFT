// =====================================================================
// ENF OcsFFT — App / Views / FftAnalyzerWindow.LiveSync.cs
// ---------------------------------------------------------------------
// Real-time bidirectional sync & compute-only render toggle between
// FftAnalyzerWindow and OscilloscopeWindow (right-dock FFT tab) via
// ScopeTapHub.
// =====================================================================

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.App.Views
{
    public partial class FftAnalyzerWindow
    {
        private bool _syncingFromScopeHub;
        private bool _liveSyncReady;
        private long _lastSyncedConfigVersion = -1;

        private void InitFftScopeLiveSync()
        {
            if (InterpCombo != null) InterpCombo.SelectionChanged += OnAnalyzerSyncedParamChanged;
            if (RemoveDcCheck != null)
            {
                RemoveDcCheck.Checked += OnAnalyzerSyncedCheckChanged;
                RemoveDcCheck.Unchecked += OnAnalyzerSyncedCheckChanged;
            }
            if (DetrendCheck != null)
            {
                DetrendCheck.Checked += OnAnalyzerSyncedCheckChanged;
                DetrendCheck.Unchecked += OnAnalyzerSyncedCheckChanged;
            }
            if (LiveChannelCombo != null) LiveChannelCombo.SelectionChanged += OnAnalyzerSyncedParamChanged;

            ScopeTapHub.LiveFftConfigChanged += OnScopeFftConfigChangedInAnalyzer;

            ScopeTapHub.LiveFftConfig cfg = ScopeTapHub.GetLiveFftConfig();
            ApplyScopeFftConfigToAnalyzer(cfg, true);
            _liveSyncReady = true;

            // Inherit running scope FFT immediately when the analyzer window opens
            if (cfg.Enabled)
            {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate
                {
                    if (_analyzerClosed || _liveRunning || _loadedCapture != null) return;
                    ScopeTapRunHeader hdr = ScopeTapHub.Current;
                    int reqCh = LiveChannelCount;
                    if (hdr != null && hdr.Running && hdr.Channels >= reqCh && hdr.SampleRateHz > 0)
                    {
                        _syncingFromScopeHub = true;
                        try { OnLiveToggle(this, new RoutedEventArgs()); }
                        finally { _syncingFromScopeHub = false; }
                    }
                }));
            }
        }

        private void DisposeFftScopeLiveSync()
        {
            ScopeTapHub.LiveFftConfigChanged -= OnScopeFftConfigChangedInAnalyzer;
        }

        private void OnAnalyzerSyncedParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_liveSyncReady || _syncingFromScopeHub || _analyzerClosed) return;
            if (ReferenceEquals(sender, LiveChannelCombo) && LiveChannelCombo != null)
            {
                _liveChannel = Math.Max(0, Math.Min(LiveChannelCombo.SelectedIndex, Enf.OcsFFT.Core.Channels.ChannelCatalog.AnalogInputCount+1)); // F-91 clamp
                _liveLastWritten[0] = 0;
                _liveLastWritten[1] = 0;
                _liveLastWritten[2] = 0;
                if (!_liveRunning || (!IsDualLive && !IsTripleLive)) _lastMeasureCh2 = null;
                if (!IsTripleLive || !_liveRunning) _lastMeasureCh3 = null;
                if (_liveRunning)
                {
                    PullLiveSnapshot();
                    if (_liveBlock != null && !_analyzing) RunAnalysis();
                }
            }
            PushAnalyzerConfigToScopeHub(null);
            if (_liveRunning && !_analyzing && !ReferenceEquals(sender, LiveChannelCombo)) RunAnalysis();
        }

        private void OnAnalyzerSyncedCheckChanged(object sender, RoutedEventArgs e)
        {
            if (!_liveSyncReady || _syncingFromScopeHub || _analyzerClosed) return;
            PushAnalyzerConfigToScopeHub(null);
            if (_liveRunning && !_analyzing) RunAnalysis();
        }

        private void HandleRenderChartsToggled()
        {
            if (_analyzerClosed) return;
            bool render = RenderChartsCheck != null && RenderChartsCheck.IsChecked == true;
            UpdateFftRenderPausedBanner(render);
            if (!_liveSyncReady) return;
            if (!_syncingFromScopeHub)
                PushAnalyzerConfigToScopeHub(null);
            if (render && _lastMeasure != null && _editor != null)
                ApplySpectrumRender(_lastMeasure);
        }

        private void HandleResumeFftChartRender()
        {
            if (RenderChartsCheck != null)
                RenderChartsCheck.IsChecked = true;
        }

        private void UpdateFftRenderPausedBanner(bool render)
        {
            if (FftRenderPausedBanner != null)
                FftRenderPausedBanner.Visibility = render ? Visibility.Collapsed : Visibility.Visible;
        }

        private void OnScopeFftConfigChangedInAnalyzer(ScopeTapHub.LiveFftConfig cfg)
        {
            if (_analyzerClosed || cfg == null) return;
            if (string.Equals(cfg.LastUpdatedBy, "fft-window", StringComparison.Ordinal)
                && cfg.Version == _lastSyncedConfigVersion)
                return;

            if (Dispatcher.CheckAccess())
                ApplyScopeFftConfigToAnalyzer(cfg, false);
            else
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!_analyzerClosed) ApplyScopeFftConfigToAnalyzer(cfg, false);
                }));
        }

        private void ApplyScopeFftConfigToAnalyzer(ScopeTapHub.LiveFftConfig cfg, bool initialLoad)
        {
            if (cfg == null || _analyzerClosed) return;
            if (!initialLoad && cfg.Version == _lastSyncedConfigVersion) return;
            _lastSyncedConfigVersion = cfg.Version;

            bool needReanalyze = false;
            bool renderChanged = false;
            _syncingFromScopeHub = true;
            try
            {
                bool inheritRender = !initialLoad || cfg.Enabled || cfg.Version > 0;
                if (inheritRender && RenderChartsCheck != null && RenderChartsCheck.IsChecked != cfg.RenderCharts)
                {
                    RenderChartsCheck.IsChecked = cfg.RenderCharts;
                    renderChanged = true;
                }
                bool effectiveRender = RenderChartsCheck != null && RenderChartsCheck.IsChecked == true;
                UpdateFftRenderPausedBanner(effectiveRender);

                int wIdx = Array.IndexOf(WindowKinds, cfg.Window);
                if (wIdx >= 0 && wIdx != _windowIndex)
                {
                    _windowIndex = wIdx;
                    HighlightSelectorChips();
                    UpdateParamKnobArmed();
                    needReanalyze = true;
                }

                int bIdx = NearestBlockChipIndex(cfg.BlockSize);
                if (bIdx != _blockIndex)
                {
                    _blockIndex = bIdx;
                    ScopeTapHub.LiveFftBlockSamples = BlockSizes[_blockIndex];
                    HighlightSelectorChips();
                    needReanalyze = true;
                }

                // F-12 safe mapping: enum -> combo index via switch (not raw int)
                int interpIdx = 4;
                switch (cfg.Interpolation)
                {
                    case InterpolationMethod.None: interpIdx = 0; break;
                    case InterpolationMethod.Parabolic: interpIdx = 1; break;
                    case InterpolationMethod.Jacobsen: interpIdx = 2; break;
                    case InterpolationMethod.QuinnSecond: interpIdx = 3; break;
                    case InterpolationMethod.WindowMatched: interpIdx = 4; break;
                    default: interpIdx = 4; break;
                }
                if (InterpCombo != null && interpIdx >= 0 && interpIdx < InterpCombo.Items.Count
                    && InterpCombo.SelectedIndex != interpIdx)
                {
                    InterpCombo.SelectedIndex = interpIdx;
                    needReanalyze = true;
                }

                if (RemoveDcCheck != null && RemoveDcCheck.IsChecked != cfg.RemoveDc)
                {
                    RemoveDcCheck.IsChecked = cfg.RemoveDc;
                    needReanalyze = true;
                }
                if (DetrendCheck != null && DetrendCheck.IsChecked != cfg.Detrend)
                {
                    DetrendCheck.IsChecked = cfg.Detrend;
                    needReanalyze = true;
                }

                int targetChIdx = (cfg.ComputeCh1 && cfg.ComputeCh2 && cfg.ComputeCh3)
                    ? Enf.OcsFFT.Core.Channels.ChannelCatalog.AnalogInputCount+1
                    : (cfg.ComputeCh1 && cfg.ComputeCh2)
                    ? Enf.OcsFFT.Core.Channels.ChannelCatalog.AnalogInputCount
                    : (cfg.ComputeCh3 && !cfg.ComputeCh1 && !cfg.ComputeCh2 ? 2
                    : (cfg.ComputeCh2 && !cfg.ComputeCh1 ? 1 : 0));
                // F-91 clamp targetChIdx to available items
                if (LiveChannelCombo != null
                    && targetChIdx >= 0 && targetChIdx < LiveChannelCombo.Items.Count
                    && LiveChannelCombo.SelectedIndex != targetChIdx)
                {
                    LiveChannelCombo.SelectedIndex = targetChIdx;
                    _liveChannel = targetChIdx;
                    _liveLastWritten[0] = 0;
                    _liveLastWritten[1] = 0;
                    _liveLastWritten[2] = 0;
                    if (!IsDualLive && !IsTripleLive) _lastMeasureCh2 = null;
                    if (!IsTripleLive) _lastMeasureCh3 = null;
                    if (_liveRunning) needReanalyze = true;
                }

                if (!initialLoad && _loadedCapture == null)
                {
                    ScopeTapRunHeader hdr = ScopeTapHub.Current;
                    int reqCh = LiveChannelCount;
                    if (cfg.Enabled && !_liveRunning && hdr != null && hdr.Running
                        && hdr.Channels >= reqCh && hdr.SampleRateHz > 0)
                    {
                        OnLiveToggle(this, new RoutedEventArgs());
                    }
                    else if (!cfg.Enabled && _liveRunning)
                    {
                        StopLive();
                    }
                }
            }
            finally
            {
                _syncingFromScopeHub = false;
            }

            if (!initialLoad)
            {
                if (needReanalyze && !_analyzing && (_liveRunning || _rawBlock != null))
                    RunAnalysis();
                else if (renderChanged && cfg.RenderCharts && _lastMeasure != null && _editor != null)
                    ApplySpectrumRender(_lastMeasure);
            }
        }

        private void PushAnalyzerConfigToScopeHub(bool? explicitEnabled)
        {
            if (_analyzerClosed || _syncingFromScopeHub) return;

            WindowKind win = SelectedWindow();
            int blockSize = SelectedBlock();
            InterpolationMethod interp = SelectedInterpolation();
            bool removeDc = RemoveDcCheck != null && RemoveDcCheck.IsChecked == true;
            bool detrend = DetrendCheck != null && DetrendCheck.IsChecked == true;
            bool render = RenderChartsCheck != null && RenderChartsCheck.IsChecked == true;
            int activeCh = (LiveChannelCombo != null && LiveChannelCombo.SelectedIndex >= 0)
                ? LiveChannelCombo.SelectedIndex : 0;

            double beta = 8.6;
            if (KaiserBetaBox != null)
                double.TryParse((KaiserBetaBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out beta);
            if (!(beta >= 0.5 && beta <= 30.0)) beta = 8.6;

            double sigma = 0.5;
            if (GaussianSigmaBox != null)
                double.TryParse((GaussianSigmaBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out sigma);
            if (!(sigma >= 0.05 && sigma <= 2.0)) sigma = 0.5;

            ScopeTapHub.LiveFftConfig next = ScopeTapHub.UpdateLiveFftConfig(delegate(ScopeTapHub.LiveFftConfig c)
            {
                if (explicitEnabled.HasValue)
                    c.Enabled = explicitEnabled.Value;
                c.RenderCharts = render;
                c.Window = win;
                c.BlockSize = blockSize;
                c.Interpolation = interp;
                c.RemoveDc = removeDc;
                c.Detrend = detrend;
                c.KaiserBeta = beta;
                c.GaussianSigma = sigma;
                c.ActiveChannel = activeCh;
                if (activeCh == Enf.OcsFFT.Core.Channels.ChannelCatalog.AnalogInputCount + 1)
                {
                    c.ComputeCh1 = true;
                    c.ComputeCh2 = true;
                    c.ComputeCh3 = true;
                }
                else if (activeCh >= Enf.OcsFFT.Core.Channels.ChannelCatalog.AnalogInputCount)
                {
                    c.ComputeCh1 = true;
                    c.ComputeCh2 = true;
                    c.ComputeCh3 = false;
                }
                else if (activeCh == 0)
                {
                    c.ComputeCh1 = true;
                    c.ComputeCh2 = false;
                    c.ComputeCh3 = false;
                }
                else if (activeCh == 1)
                {
                    c.ComputeCh1 = false;
                    c.ComputeCh2 = true;
                    c.ComputeCh3 = false;
                }
                else if (activeCh == 2)
                {
                    c.ComputeCh1 = false;
                    c.ComputeCh2 = false;
                    c.ComputeCh3 = true;
                }
                return c;
            }, "fft-window");

            _lastSyncedConfigVersion = next.Version;
        }

        private static int NearestBlockChipIndex(int blockSize)
        {
            int bestIdx = 0;
            int bestDiff = int.MaxValue;
            for (int i = 0; i < BlockSizes.Length; i++)
            {
                int diff = Math.Abs(BlockSizes[i] - blockSize);
                if (diff < bestDiff)
                {
                    bestDiff = diff;
                    bestIdx = i;
                }
            }
            return bestIdx;
        }
    }
}
