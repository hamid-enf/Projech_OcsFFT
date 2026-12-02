// =====================================================================
// ENF OcsFFT — App / Views / OscilloscopeWindow.LiveFft.cs
// ---------------------------------------------------------------------
// Integrated real-time triple-channel (CH1 · CH2 · CH3) FFT engine inside
// OscilloscopeWindow, hosted in the right-dock FFT tab (index 4, after
// HISTORY) and synchronized bidirectionally in real time with
// FftAnalyzerWindow via ScopeTapHub.
//
// Design guarantees:
//  * Computes full FFT metrics on CH1 · CH2 · CH3 directly inside the scope
//    without opening FftAnalyzerWindow or requiring chart rendering.
//  * Render gate (`RenderCharts = false`): stops all chart drawing in
//    both ScopeFftPreviewChart and FftAnalyzerWindow while background
//    spectral computation keeps running at full speed.
//  * Zero overhead when disabled: disposes its ScopeTapHub.Tap and stops
//    its timer when `Enabled == false`.
//  * Preview chart in the FFT tab is only drawn when `_optionsTab == 4`,
//    `Enabled == true`, and `RenderCharts == true`.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.App.Views
{
    public partial class OscilloscopeWindow
    {
        private static readonly WindowKind[] ScopeFftWindows =
        {
            WindowKind.Rect,
            WindowKind.Hann,
            WindowKind.Hamming,
            WindowKind.Blackman,
            WindowKind.BlackmanHarris,
            WindowKind.FlatTop,
            WindowKind.Kaiser,
            WindowKind.Gaussian
        };

        private static readonly int[] ScopeFftBlockSizes =
        {
            512, 1024, 2048, 4096, 8192, 16384, 32768, 65536, 131072, 262144
        };

        private static readonly InterpolationMethod[] ScopeFftInterpolations =
        {
            InterpolationMethod.None,
            InterpolationMethod.Parabolic,
            InterpolationMethod.Jacobsen,
            InterpolationMethod.QuinnSecond,
            InterpolationMethod.WindowMatched
        };

        private ScopeTapHub.Tap _scopeFftTap;
        private bool _scopeFftUiSyncing;
        private int _scopeFftBusy;
        private long _scopeFftSeq;
        private long _scopeFftLastConfigVersion = -1;
        private readonly double[][] _scopeFftReadBuf = new double[ChannelCatalog.AnalogInputCount][];
        private readonly long[] _scopeFftLastWritten = new long[ChannelCatalog.AnalogInputCount];
        private readonly long[] _scopeFftLastMeasurementEpoch = new long[ChannelCatalog.AnalogInputCount];
        private readonly long[] _scopeFftLastSubscriptionEpoch = new long[ChannelCatalog.AnalogInputCount];
        private readonly bool[] _scopeFftLastUsedPlanar = new bool[ChannelCatalog.AnalogInputCount];
        private readonly long[] _scopeFftLastValidRunId = new long[ChannelCatalog.AnalogInputCount];
        private long _scopeFftLastRunId = -1;
        private long _scopeFftLoggedPlanarRunId = -1;
        private object _scopeFftLastFeedEpoch;
        private double _scopeFftLastFs;
        private bool _scopeFftClosed;
        private volatile bool _scopeFftWorkerActive;
        private volatile int _scopeFftCadenceMs = 250;
        private readonly object _scopeFftGate = new object();
        private Thread _scopeFftThread;
        private long _scopeFftLastMsBits;
        private long _scopeFftMaxMsBits;

        internal double LastScopeFftMs => BitConverter.Int64BitsToDouble(Volatile.Read(ref _scopeFftLastMsBits));
        internal double TakeScopeFftMaxMs()
        {
            long bits = Interlocked.Exchange(ref _scopeFftMaxMsBits, 0L);
            return bits == 0L ? 0.0 : BitConverter.Int64BitsToDouble(bits);
        }

        private void InitScopeLiveFft()
        {
            if (ScopeFftPreviewChart != null)
            {
                ScopeFftPreviewChart.IsOverviewVisible = false;
                ScopeFftPreviewChart.SetAxisStyle("Frequency (Hz)", "Level (dB)",
                    Enf.OcsFFT.Charting.Views.AxisTickStyle.Si,
                    Enf.OcsFFT.Charting.Views.AxisTickStyle.Plain);
                ScopeFftPreviewChart.SetLineStroke(0, 0xFF, 0x7A, 0x00, 1.3, null);
                ScopeFftPreviewChart.SetLineStroke(1, 0x00, 0xC8, 0xD8, 1.3, null);
                ScopeFftPreviewChart.SetLineStroke(2, 0x00, 0xD4, 0xFF, 1.3, null);
            }

            ScopeTapHub.LiveFftConfigChanged += OnExternalLiveFftConfigChanged;
            ScopeTapHub.LiveFftResultPublished += OnExternalLiveFftResultPublished;

            ApplyLiveFftConfigToScopeUi(ScopeTapHub.GetLiveFftConfig());
        }

        private void EnsureScopeFftWorkerStarted()
        {
            if (_scopeFftClosed || _scopeFftThread != null) return;
            var t = new Thread(ScopeFftWorkerLoop)
            {
                IsBackground = true,
                Name = "OcsFFT live FFT worker",
                Priority = ThreadPriority.BelowNormal
            };
            _scopeFftThread = t;
            t.Start();
        }

        private void ScopeFftWorkerLoop()
        {
            while (!_scopeFftClosed)
            {
                int waitMs = Math.Max(40, Math.Min(1000, _scopeFftCadenceMs));
                lock (_scopeFftGate)
                {
                    if (!_scopeFftClosed && !_scopeFftWorkerActive)
                        Monitor.Wait(_scopeFftGate, 250);
                    else if (!_scopeFftClosed)
                        Monitor.Wait(_scopeFftGate, waitMs);
                }
                if (_scopeFftClosed) break;
                if (!_scopeFftWorkerActive) continue;
                TriggerScopeLiveFftCompute();
            }
        }

        private void WakeScopeFftWorker()
        {
            lock (_scopeFftGate) { Monitor.PulseAll(_scopeFftGate); }
        }

        private void DisposeScopeLiveFft()
        {
            _scopeFftClosed = true;
            _scopeFftWorkerActive = false;
            ScopeTapHub.LiveFftConfigChanged -= OnExternalLiveFftConfigChanged;
            ScopeTapHub.LiveFftResultPublished -= OnExternalLiveFftResultPublished;
            WakeScopeFftWorker();
            if (_scopeFftTap != null)
            {
                _scopeFftTap.Dispose();
                _scopeFftTap = null;
            }
        }

        private void OnExternalLiveFftConfigChanged(ScopeTapHub.LiveFftConfig cfg)
        {
            if (_scopeFftClosed || cfg == null) return;
            if (Dispatcher.CheckAccess())
                ApplyLiveFftConfigToScopeUi(cfg);
            else
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!_scopeFftClosed) ApplyLiveFftConfigToScopeUi(cfg);
                }));
        }

        private void OnExternalLiveFftResultPublished(int channel, ScopeTapHub.LiveFftChannelSnapshot snap)
        {
            if (_scopeFftClosed || snap == null
                || !object.ReferenceEquals(ScopeTapHub.GetLiveFftSnapshot(channel), snap)) return;
            LogScopeFft(channel, snap); // enqueue only; no disk or export on the FFT worker
            if (Dispatcher.CheckAccess())
                UpdateScopeFftSnapshotUi(channel, snap);
            else
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (!_scopeFftClosed) UpdateScopeFftSnapshotUi(channel, snap);
                }));
        }

        private void ApplyLiveFftConfigToScopeUi(ScopeTapHub.LiveFftConfig cfg)
        {
            if (cfg == null) return;
            if (_scopeFftLastConfigVersion != cfg.Version)
            {
                _scopeFftLastWritten[0] = 0;
                _scopeFftLastWritten[1] = 0;
                if (_scopeFftLastWritten.Length > 2) _scopeFftLastWritten[2] = 0;
            }
            _scopeFftLastConfigVersion = cfg.Version;
            _scopeFftUiSyncing = true;
            try
            {
                if (FftScopeEnableCheck != null) FftScopeEnableCheck.IsChecked = cfg.Enabled;
                if (FftScopeRenderCheck != null) FftScopeRenderCheck.IsChecked = cfg.RenderCharts;
                if (FftScopeCh1Check != null) FftScopeCh1Check.IsChecked = cfg.ComputeCh1;
                if (FftScopeCh2Check != null) FftScopeCh2Check.IsChecked = cfg.ComputeCh2;
                if (FftScopeCh3Check != null) FftScopeCh3Check.IsChecked = cfg.ComputeCh3;
                if (FftScopeRemoveDcCheck != null) FftScopeRemoveDcCheck.IsChecked = cfg.RemoveDc;
                if (FftScopeDetrendCheck != null) FftScopeDetrendCheck.IsChecked = cfg.Detrend;

                if (FftScopeWindowCombo != null)
                {
                    int wIdx = Array.IndexOf(ScopeFftWindows, cfg.Window);
                    if (wIdx >= 0 && FftScopeWindowCombo.SelectedIndex != wIdx)
                        FftScopeWindowCombo.SelectedIndex = wIdx;
                }
                if (FftScopeBlockCombo != null)
                {
                    int bIdx = Array.IndexOf(ScopeFftBlockSizes, cfg.BlockSize);
                    if (bIdx >= 0 && FftScopeBlockCombo.SelectedIndex != bIdx)
                        FftScopeBlockCombo.SelectedIndex = bIdx;
                }
                if (FftScopeInterpCombo != null)
                {
                    int iIdx = Array.IndexOf(ScopeFftInterpolations, cfg.Interpolation);
                    if (iIdx >= 0 && FftScopeInterpCombo.SelectedIndex != iIdx)
                        FftScopeInterpCombo.SelectedIndex = iIdx;
                }
            }
            finally
            {
                _scopeFftUiSyncing = false;
            }

            SyncScopeFftWorkerState(cfg);
            RefreshScopeFftTabUi();
        }

        private void SyncScopeFftWorkerState(ScopeTapHub.LiveFftConfig cfg)
        {
            if (_scopeFftClosed || cfg == null) return;
            if (cfg.Enabled)
            {
                if (_scopeFftTap == null)
                    _scopeFftTap = ScopeTapHub.SubscribeFftSnapshot();
                UpdatePlanarEligibilityUi();
                ScopeTapRunHeader hdr = ScopeTapHub.Current;
                _scopeFftCadenceMs = ScopeFftCadenceMs(cfg.BlockSize, hdr != null ? hdr.SampleRateHz : 0.0);
                _scopeFftWorkerActive = true;
                EnsureScopeFftWorkerStarted();
                WakeScopeFftWorker();
            }
            else
            {
                _scopeFftWorkerActive = false;
                WakeScopeFftWorker();
                if (_scopeFftTap != null)
                {
                    _scopeFftTap.Dispose();
                    _scopeFftTap = null;
                }
                UpdatePlanarEligibilityUi();
                ScopeTapHub.ClearSpectrumPeak();
            }
        }

        private static int ScopeFftCadenceMs(int blockSize, double sampleRateHz)
        {
            int ms = blockSize >= 131072 ? 700 : (blockSize >= 65536 ? 450 : (blockSize >= 32768 ? 320 : 240));
            if (sampleRateHz > 0)
            {
                double windowMs = (blockSize / sampleRateHz) * 1000.0;
                if (windowMs > 800.0)
                {
                    // At low Fs (e.g. 1 kS/s with N=4096 => 4.1 s window), avoid redundant FFT churn.
                    int lowFsMs = (int)Math.Min(1000.0, Math.Max(300.0, windowMs * 0.15));
                    if (lowFsMs > ms) ms = lowFsMs;
                }
            }
            return ms;
        }

        private void HandleScopeFftControlChanged()
        {
            if (!_uiReady || _scopeFftUiSyncing) return;

            bool enabled = FftScopeEnableCheck != null && FftScopeEnableCheck.IsChecked == true;
            bool render = FftScopeRenderCheck != null && FftScopeRenderCheck.IsChecked == true;
            bool ch1 = FftScopeCh1Check == null || FftScopeCh1Check.IsChecked == true;
            bool ch2 = FftScopeCh2Check == null || FftScopeCh2Check.IsChecked == true;
            bool ch3 = FftScopeCh3Check == null || FftScopeCh3Check.IsChecked == true;
            bool removeDc = FftScopeRemoveDcCheck != null && FftScopeRemoveDcCheck.IsChecked == true;
            bool detrend = FftScopeDetrendCheck != null && FftScopeDetrendCheck.IsChecked == true;

            int wIdx = (FftScopeWindowCombo != null && FftScopeWindowCombo.SelectedIndex >= 0
                && FftScopeWindowCombo.SelectedIndex < ScopeFftWindows.Length)
                ? FftScopeWindowCombo.SelectedIndex : 1;
            int bIdx = (FftScopeBlockCombo != null && FftScopeBlockCombo.SelectedIndex >= 0
                && FftScopeBlockCombo.SelectedIndex < ScopeFftBlockSizes.Length)
                ? FftScopeBlockCombo.SelectedIndex : 3;
            int iIdx = (FftScopeInterpCombo != null && FftScopeInterpCombo.SelectedIndex >= 0
                && FftScopeInterpCombo.SelectedIndex < ScopeFftInterpolations.Length)
                ? FftScopeInterpCombo.SelectedIndex : 4;

            ScopeTapHub.LiveFftConfig updated = ScopeTapHub.UpdateLiveFftConfig(delegate(ScopeTapHub.LiveFftConfig c)
            {
                c.Enabled = enabled;
                c.RenderCharts = render;
                c.ComputeCh1 = ch1;
                c.ComputeCh2 = ch2;
                c.ComputeCh3 = ch3;
                c.RemoveDc = removeDc;
                c.Detrend = detrend;
                c.Window = ScopeFftWindows[wIdx];
                c.BlockSize = ScopeFftBlockSizes[bIdx];
                c.Interpolation = ScopeFftInterpolations[iIdx];
                return c;
            }, "scope");

            SyncScopeFftWorkerState(updated);
            RefreshScopeFftTabUi();

            if (updated.Enabled)
            {
                _scopeFftLastWritten[0] = 0;
                _scopeFftLastWritten[1] = 0;
                if (_scopeFftLastWritten.Length > 2) _scopeFftLastWritten[2] = 0;
                // Wake off-UI FFT worker immediately so parameter changes compute off the UI thread.
                EnsureScopeFftWorkerStarted();
                WakeScopeFftWorker();
            }
        }

        private void HandleScopeFftPreviewFilterChanged()
        {
            if (!_uiReady) return;
            RefreshScopeFftTabUi();
        }

        private void HandleOpenFftAnalyzerFromScope()
        {
            try
            {
                if (Application.Current != null)
                {
                    foreach (Window w in Application.Current.Windows)
                    {
                        var existing = w as FftAnalyzerWindow;
                        if (existing != null && existing.IsLoaded)
                        {
                            if (existing.WindowState == WindowState.Minimized)
                                existing.WindowState = WindowState.Normal;
                            existing.Activate();
                            return;
                        }
                    }
                }
                var win = new FftAnalyzerWindow(_profile);
                win.Show();
            }
            catch (Exception ex)
            {
                Log.Error("Failed to open FFT Analyzer from scope tab", ex);
            }
        }

        private void ServiceScopeFftUiSync()
        {
            if (_scopeFftClosed) return;
            var cfg = ScopeTapHub.GetLiveFftConfig();
            if (_optionsTab == 4 && cfg.Enabled
                && ((cfg.ComputeCh1 && FftScopeCh1MetricsText != null
                        && FftScopeCh1MetricsText.Text != "— (no snapshot yet)"
                        && ScopeTapHub.GetLiveFftSnapshot(0) == null)
                    || (cfg.ComputeCh2 && FftScopeCh2MetricsText != null
                        && FftScopeCh2MetricsText.Text != "— (no snapshot yet)"
                        && ScopeTapHub.GetLiveFftSnapshot(1) == null)
                    || (cfg.ComputeCh3 && FftScopeCh3MetricsText != null
                        && FftScopeCh3MetricsText.Text != "— (no snapshot yet)"
                        && ScopeTapHub.GetLiveFftSnapshot(2) == null)))
                RefreshScopeFftTabUi();
        }

        private void TriggerScopeLiveFftCompute()
        {
            if (_scopeFftClosed) return;
            ScopeTapHub.LiveFftConfig cfg = ScopeTapHub.GetLiveFftConfig();
            if (!cfg.Enabled) return;

            ScopeTapRunHeader header = ScopeTapHub.Current;
            if (header == null || header.SampleRateHz <= 0 || header.Channels <= 0)
            {
                if (!Dispatcher.HasShutdownStarted)
                    Dispatcher.BeginInvoke(new Action(delegate { if (!_scopeFftClosed) UpdateScopeFftStatusLine(cfg, header); }));
                return;
            }
            if (!cfg.ComputeCh1 && !cfg.ComputeCh2 && !cfg.ComputeCh3)
            {
                if (!Dispatcher.HasShutdownStarted)
                    Dispatcher.BeginInvoke(new Action(delegate { if (!_scopeFftClosed) UpdateScopeFftStatusLine(cfg, header); }));
                return;
            }
            if (_scopeFftLastRunId != header.RunId || Math.Abs(_scopeFftLastFs - header.SampleRateHz) > 1e-9
                || !object.ReferenceEquals(_scopeFftLastFeedEpoch, header.MsoFeedEpoch))
            {
                _scopeFftLastRunId = header.RunId;
                _scopeFftLastFeedEpoch = header.MsoFeedEpoch;
                _scopeFftLastFs = header.SampleRateHz;
                for (int i = 0; i < ChannelCatalog.AnalogInputCount; i++)
                {
                    _scopeFftLastWritten[i] = 0;
                    _scopeFftLastMeasurementEpoch[i] = 0;
                    _scopeFftLastUsedPlanar[i] = false;
                }
                if (!Dispatcher.HasShutdownStarted)
                    Dispatcher.BeginInvoke(new Action(delegate { if (!_scopeFftClosed && _optionsTab == 4) RefreshScopeFftTabUi(); }));
                _scopeFftCadenceMs = ScopeFftCadenceMs(cfg.BlockSize, header.SampleRateHz);
            }
            if (Interlocked.CompareExchange(ref _scopeFftBusy, 1, 0) != 0)
                return;

            // Preserve bins only for visible FFT previews or individually logged channels.
            long fftT0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                ScopeTapRunHeader h = header;
                    if (h == null || h.SampleRateHz <= 0
                        || !object.ReferenceEquals(ScopeTapHub.Current, h)) return;

                    SpectrumEligibilityVerdict verdict = SpectrumEligibility.Evaluate(h.Provenance);
                    if (!verdict.SpectrumAllowed)
                    {
                        for (int ch = 0; ch < ChannelCatalog.AnalogInputCount; ch++)
                        {
                            bool wantCh = ch == 0 ? cfg.ComputeCh1 : ch == 1 ? cfg.ComputeCh2 : cfg.ComputeCh3;
                            if (!wantCh) continue;
                            ScopeTapHub.PublishLiveFftSnapshot(ch, new ScopeTapHub.LiveFftChannelSnapshot
                            {
                                Channel = ch,
                                Valid = false,
                                SampleRateHz = h.SampleRateHz,
                                Window = cfg.Window,
                                Sequence = Interlocked.Increment(ref _scopeFftSeq),
                                TimestampTicks = System.Diagnostics.Stopwatch.GetTimestamp(),
                                StatusNote = verdict.RepresentationName + " — " + verdict.Reason
                            }, h, cfg.Version);
                        }
                        return;
                    }

                    WindowParams wParams = new WindowParams
                    {
                        KaiserBeta = cfg.KaiserBeta,
                        GaussianSigma = cfg.GaussianSigma
                    };
                    wParams.Clamp();
                    bool triggered = string.Equals(h.Mode, "triggered", StringComparison.Ordinal);

                    for (int ch = 0; ch < ChannelCatalog.AnalogInputCount; ch++)
                    {
                        bool wantCh = ch == 0 ? cfg.ComputeCh1 : ch == 1 ? cfg.ComputeCh2 : cfg.ComputeCh3;
                        if (!wantCh || ch >= h.Channels) continue;

                        long chWritten, cursorEpoch;
                        long subscriptionEpoch = ScopeTapHub.MsoSubscriptionEpoch;
                        bool usePlanar = ScopeTapHub.TryGetPlanarFftCursor(h, ch, out chWritten, out cursorEpoch);
                        // A temporarily unavailable planar cursor is not a
                        // license to publish an older legacy-ring snapshot.
                        if (!usePlanar && ScopeTapHub.IsPlanarFftActiveFor(h)) continue;
                        if (!usePlanar)
                            ScopeTapHub.Channels[ch].GetMeasurementCursor(out chWritten, out cursorEpoch);

                        bool sameEpoch = _scopeFftLastUsedPlanar[ch] == usePlanar
                            && cursorEpoch == _scopeFftLastMeasurementEpoch[ch]
                            && subscriptionEpoch == _scopeFftLastSubscriptionEpoch[ch];
                        if (chWritten <= 0 || (sameEpoch && chWritten == _scopeFftLastWritten[ch])) continue;

                        int wanted = cfg.BlockSize;
                        if (wanted < 16) wanted = 16;

                        if (sameEpoch && !triggered && _scopeFftLastWritten[ch] > 0 && h.SampleRateHz > 0 && h.SampleRateHz < 10000.0)
                        {
                            long delta = chWritten - _scopeFftLastWritten[ch];
                            long minDelta = Math.Max(32L, Math.Min(wanted / 8L, (long)Math.Round(h.SampleRateHz * 0.15)));
                            if (delta > 0 && delta < minDelta) continue;
                        }

                        double[] buf = _scopeFftReadBuf[ch];
                        if (buf == null || buf.Length != wanted)
                        {
                            buf = new double[wanted];
                            _scopeFftReadBuf[ch] = buf;
                        }
                        long copiedEnd = 0L, copiedEpoch = 0L;
                        int got = 0;
                        double analysisRateHz = h.SampleRateHz;
                        bool fromPlanarSnapshot = false;
                        bool postGapPartial = false;
                        if (usePlanar)
                        {
                            PlanarFftSnapshotInfo pinfo;
                            if (ScopeTapHub.TrySnapshotLatestPlanarFft(h, ch, buf, out pinfo))
                            {
                                got = pinfo.Copied;
                                copiedEnd = pinfo.EndPublishedG;
                                copiedEpoch = pinfo.EpochToken;
                                if (pinfo.SampleRateHz > 0.0) analysisRateHz = pinfo.SampleRateHz;
                                fromPlanarSnapshot = true;
                                postGapPartial = pinfo.LastHoleMissingSamples > 0 && got < wanted;
                                if (Interlocked.Exchange(ref _scopeFftLoggedPlanarRunId, h.RunId) != h.RunId)
                                    Log.Info("PlanarFftTap active — Live FFT reads directly from PlanarAcquisitionStore.");
                            }
                            else if (pinfo.RetryOrEvicted || ScopeTapHub.IsPlanarFftActiveFor(h))
                            {
                                // On a post-gap zero-sample tail after valid snapshots exist, keep the
                                // last valid readout rather than blanking to a retry/warmup error.
                                if (!pinfo.RetryOrEvicted && _scopeFftLastValidRunId[ch] != h.RunId && pinfo.LastHoleMissingSamples > 0)
                                {
                                    var waiting = new ScopeTapHub.LiveFftChannelSnapshot
                                    {
                                        Channel = ch, Valid = false, SampleRateHz = analysisRateHz,
                                        Window = cfg.Window, Sequence = Interlocked.Increment(ref _scopeFftSeq),
                                        TimestampTicks = System.Diagnostics.Stopwatch.GetTimestamp(),
                                        StatusNote = "waiting for contiguous post-gap window"
                                    };
                                    ScopeTapHub.PublishLiveFftSnapshotPlanar(ch, waiting, h, cfg.Version, cursorEpoch, subscriptionEpoch);
                                }
                                continue;
                            }
                            else
                            {
                                long copiedVersion;
                                object copiedWindow;
                                got = ScopeTapHub.Channels[ch].SnapshotLatestForMeasurement(buf, h, out copiedEnd,
                                    out copiedWindow, out copiedVersion, out copiedEpoch);
                            }
                        }
                        else
                        {
                            // The sample copy, position, observed front-end epoch and
                            // latest trigger-window boundary must describe one snapshot.
                            long copiedVersion;
                            object copiedWindow;
                            got = ScopeTapHub.Channels[ch].SnapshotLatestForMeasurement(buf, h, out copiedEnd,
                                out copiedWindow, out copiedVersion, out copiedEpoch);
                        }

                        int minWarmup = triggered ? 16 : Math.Min(wanted, 4096);
                        bool allowPostGapShort = !triggered && postGapPartial && got >= 256 && _scopeFftLastValidRunId[ch] == h.RunId;
                        if (got < minWarmup && !allowPostGapShort)
                        {
                            if (_scopeFftLastValidRunId[ch] != h.RunId)
                            {
                                var pending = new ScopeTapHub.LiveFftChannelSnapshot
                                {
                                    Channel = ch, Valid = false, SampleRateHz = analysisRateHz,
                                    Window = cfg.Window, Sequence = Interlocked.Increment(ref _scopeFftSeq),
                                    TimestampTicks = System.Diagnostics.Stopwatch.GetTimestamp(),
                                    StatusNote = "waiting for a coherent FFT window ("
                                        + got.ToString(CultureInfo.InvariantCulture) + "/"
                                        + minWarmup.ToString(CultureInfo.InvariantCulture) + ")"
                                };
                                bool publishedPending = fromPlanarSnapshot
                                    ? ScopeTapHub.PublishLiveFftSnapshotPlanar(ch, pending, h, cfg.Version, copiedEpoch, subscriptionEpoch)
                                    : ScopeTapHub.PublishLiveFftSnapshot(ch, pending, h, cfg.Version, copiedEpoch, subscriptionEpoch);
                                if (publishedPending)
                                    AcknowledgeScopeFftSnapshot(h, cfg.Version, ch, copiedEnd, pending);
                            }
                            continue;
                        }

                        int analyzeN = LargestPowerOfTwoLE(got);
                        double[] input = buf;
                        if (analyzeN != buf.Length)
                        {
                            input = new double[analyzeN];
                            int offset = got - analyzeN;
                            Array.Copy(buf, offset, input, 0, analyzeN);
                        }

                        SpectrumResult res = SpectrumAnalyzer.Analyze(
                            input, analysisRateHz, cfg.Window, 8, wParams,
                            cfg.Interpolation, true, cfg.RemoveDc, cfg.Detrend);

                        double f0 = res.InterpolatedFundamentalHz > 0
                            ? res.InterpolatedFundamentalHz : res.FundamentalHz;
                        double ampV = res.LobeFitAmplitude > 0
                            ? res.LobeFitAmplitude : res.FundamentalAmplitude;
                        double peakDb = ampV > 0 ? 20.0 * Math.Log10(ampV) : SpectrumAnalyzer.DbFloor;

                        double snrDb, sinadDb, enob, sfdrDb;
                        ComputeFastLiveDistortionMetrics(res, cfg.Window, wParams,
                            out snrDb, out sinadDb, out enob, out sfdrDb);

                        var snap = new ScopeTapHub.LiveFftChannelSnapshot
                        {
                            Channel = ch,
                            Valid = res.NonFiniteSamples == 0,
                            SampleRateHz = res.SampleRateHz,
                            BlockLength = res.Length,
                            BinWidthHz = res.BinWidthHz,
                            Window = res.Window,
                            FundamentalHz = f0,
                            FundamentalDb = peakDb,
                            FundamentalAmplitudeV = ampV,
                            ThdPercent = res.ThdPercent,
                            SnrDb = snrDb,
                            SinadDb = sinadDb,
                            Enob = enob,
                            SfdrDb = sfdrDb,
                            NoiseFloorDb = res.NoiseFloorDb,
                            DcOffsetV = res.DcOffset,
                            RmsV = res.TotalRms,
                            SpectrumDb = (cfg.RenderCharts || WantsLogFftSpectrum(ch)) ? res.Db : null,
                            Sequence = Interlocked.Increment(ref _scopeFftSeq),
                            TimestampTicks = System.Diagnostics.Stopwatch.GetTimestamp(),
                            StatusNote = res.NonFiniteSamples > 0
                                ? (res.NonFiniteSamples.ToString(CultureInfo.InvariantCulture) + " non-finite samples")
                                : (allowPostGapShort
                                    ? ("post-gap N=" + analyzeN.ToString(CultureInfo.InvariantCulture))
                                    : (h.Mode ?? "live"))
                        };
                        if (snap.Valid) _scopeFftLastValidRunId[ch] = h.RunId;
                        bool published = fromPlanarSnapshot
                            ? ScopeTapHub.PublishLiveFftSnapshotPlanar(ch, snap, h, cfg.Version, copiedEpoch, subscriptionEpoch)
                            : ScopeTapHub.PublishLiveFftSnapshot(ch, snap, h, cfg.Version, copiedEpoch, subscriptionEpoch);
                        if (published)
                            AcknowledgeScopeFftSnapshot(h, cfg.Version, ch, copiedEnd, snap);
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("Scope live FFT compute failed", ex);
                }
                finally
                {
                    double fftMs = 1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - fftT0)
                        / System.Diagnostics.Stopwatch.Frequency;
                    Volatile.Write(ref _scopeFftLastMsBits, BitConverter.DoubleToInt64Bits(fftMs));
                    while (true)
                    {
                        long curMaxBits = Volatile.Read(ref _scopeFftMaxMsBits);
                        double curMax = curMaxBits == 0L ? 0.0 : BitConverter.Int64BitsToDouble(curMaxBits);
                        if (fftMs <= curMax) break;
                        long nextMaxBits = BitConverter.DoubleToInt64Bits(fftMs);
                        if (Interlocked.CompareExchange(ref _scopeFftMaxMsBits, nextMaxBits, curMaxBits) == curMaxBits) break;
                    }
                    Interlocked.Exchange(ref _scopeFftBusy, 0);
                }
        }

        /// <summary>The written cursor is UI-owned. A worker that finishes
        /// after a config edit must not undo the UI's zero-reset and prevent
        /// a stopped buffer from ever being recomputed with new settings.</summary>
        private void AcknowledgeScopeFftSnapshot(ScopeTapRunHeader owner, long configVersion,
            int channel, long written, ScopeTapHub.LiveFftChannelSnapshot snap)
        {
            if (_scopeFftClosed || Dispatcher.HasShutdownStarted) return;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (_scopeFftClosed || !object.ReferenceEquals(ScopeTapHub.Current, owner)
                    || ScopeTapHub.GetLiveFftConfig().Version != configVersion
                    || !object.ReferenceEquals(ScopeTapHub.GetLiveFftSnapshot(channel), snap)) return;
                bool sourceChanged = _scopeFftLastUsedPlanar[channel] != snap.FromPlanar;
                _scopeFftLastUsedPlanar[channel] = snap.FromPlanar;
                if (sourceChanged || written > _scopeFftLastWritten[channel])
                    _scopeFftLastWritten[channel] = written;
                if (snap.FromPlanar)
                {
                    _scopeFftLastMeasurementEpoch[channel] = snap.PlanarEpochToken;
                    _scopeFftLastSubscriptionEpoch[channel] = snap.SubscriptionEpoch;
                }
                else if (snap.MeasurementEpoch.HasValue)
                {
                    _scopeFftLastMeasurementEpoch[channel] = snap.MeasurementEpoch.Value;
                    _scopeFftLastSubscriptionEpoch[channel] = snap.SubscriptionEpoch;
                }
            }));
        }

        private static void ComputeFastLiveDistortionMetrics(SpectrumResult res,
            WindowKind window, WindowParams windowParams,
            out double snrDb, out double sinadDb, out double enob, out double sfdrDb)
        {
            snrDb = double.NaN;
            sinadDb = double.NaN;
            enob = double.NaN;
            sfdrDb = double.NaN;
            if (res == null || res.Re == null || res.Im == null || res.BinWidthHz <= 0 || res.SampleRateHz <= 0) return;

            int bins = Math.Min(res.Re.Length, res.Im.Length);
            if (bins < 8) return;

            QualityCleanedSpectrum q = SpectrumQualityPreprocess.Clean(res.Re, res.Im, res.EnbwBins);
            double[] qre = q.Re;
            double[] qim = q.Im;
            int qbins = q.Bins;
            int qpeak = q.PeakBin;
            int qsnrGuard = q.SnrGuard;
            int qdcPocket = q.DcPocket;
            bool qDcPresent = Math.Abs(res.DcOffset) > 0.02 * Math.Max(1e-12, res.TotalRms);

            if (!(qDcPresent && qpeak <= qsnrGuard))
            {
                try
                {
                    double qf0 = res.InterpolatedFundamentalHz > 0
                        ? res.InterpolatedFundamentalHz : res.FundamentalHz;
                    var qharmList = new List<int>();
                    if (qf0 > 0 && res.BinWidthHz > 0)
                    {
                        int qharmMax = res.HarmonicAmplitudes != null
                            ? res.HarmonicAmplitudes.Length + 1 : 1;
                        for (int h = 2; h <= qharmMax; h++)
                        {
                            int hb = (int)Math.Round(h * qf0 / res.BinWidthHz);
                            if (hb > 0 && hb < qbins) qharmList.Add(hb);
                        }
                    }
                    double pwrSnr = SpectrumAnalyzer.SnrPowerRatioDb(
                        res.Re, res.Im, qpeak, qsnrGuard, qdcPocket, qharmList.ToArray());
                    if (!double.IsNaN(pwrSnr) && !double.IsInfinity(pwrSnr))
                    {
                        snrDb = pwrSnr;
                    }
                    else
                    {
                        SnrResult snr = SpectrumPresets.SnrAnalyze(qre, qim, res.SampleRateHz,
                            window, windowParams);
                        snrDb = snr.SnrDb;
                    }
                }
                catch
                {
                    snrDb = double.NaN;
                }
            }

            if (!double.IsNaN(snrDb) && !double.IsInfinity(snrDb))
            {
                enob = (snrDb - 1.76) / 6.02;
            }

            try
            {
                ThdPlusNResult sinad = DistortionMetrics.ThdPlusNAnalyze(qre, qim, res.SampleRateHz,
                    window, windowParams);
                sinadDb = sinad.SinadDb;
                if (double.IsNaN(enob) && !double.IsNaN(sinadDb) && !double.IsInfinity(sinadDb))
                {
                    enob = (sinadDb - 1.76) / 6.02;
                }
            }
            catch
            {
                sinadDb = double.NaN;
            }

            try
            {
                SfdrResult sfdr = DistortionMetrics.SfdrAnalyze(qre, qim, res.SampleRateHz,
                    window, windowParams);
                sfdrDb = sfdr.SfdrDb;
            }
            catch
            {
                sfdrDb = double.NaN;
            }
        }

        private static int LargestPowerOfTwoLE(int value)
        {
            int p = 16;
            while (p * 2 <= value) p *= 2;
            return p;
        }

        private void UpdateScopeFftStatusLine(ScopeTapHub.LiveFftConfig cfg, ScopeTapRunHeader header)
        {
            if (FftScopeStatusText == null) return;
            if (!cfg.Enabled)
            {
                FftScopeStatusText.Text = "Live FFT: off (tick Enable to compute CH1 · CH2 · CH3 parameters directly in scope)";
                return;
            }
            string runPart = (header != null && header.Running)
                ? (FormatTrigRate(header.SampleRateHz) + " · " + (header.Mode ?? "live"))
                : "waiting for scope signal (or holding last buffer)";
            string renderPart = cfg.RenderCharts ? "render ON" : "compute-only (render OFF)";
            FftScopeStatusText.Text = "Active · " + runPart + " · N="
                + cfg.BlockSize.ToString(CultureInfo.InvariantCulture) + " · " + renderPart;
        }

        private static string FormatTrigRate(double fs)
        {
            if (fs >= 1e6) return (fs / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " MS/s";
            if (fs >= 1e3) return (fs / 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " kS/s";
            return fs.ToString("0.#", CultureInfo.InvariantCulture) + " S/s";
        }

        private bool _scopeFftPreviewQueued;

        private void UpdateScopeFftSnapshotUi(int channel, ScopeTapHub.LiveFftChannelSnapshot snap)
        {
            if (!object.ReferenceEquals(ScopeTapHub.GetLiveFftSnapshot(channel), snap)) return;
            UpdateChannelMetricText(channel, snap);
            if (_optionsTab != 4) return;
            ScopeTapHub.LiveFftConfig cfg = ScopeTapHub.GetLiveFftConfig();
            UpdateScopeFftStatusLine(cfg, ScopeTapHub.Current);
            if (cfg.Enabled && cfg.RenderCharts && !_scopeFftPreviewQueued)
            {
                _scopeFftPreviewQueued = true;
                Dispatcher.BeginInvoke((Action)(delegate
                {
                    _scopeFftPreviewQueued = false;
                    if (_optionsTab != 4) return;
                    ScopeTapHub.LiveFftConfig latestCfg = ScopeTapHub.GetLiveFftConfig();
                    if (latestCfg.Enabled && latestCfg.RenderCharts)
                        RenderScopeFftPreview(latestCfg);
                }), System.Windows.Threading.DispatcherPriority.Normal);
            }
        }

        private void RefreshScopeFftTabUi()
        {
            ScopeTapHub.LiveFftConfig cfg = ScopeTapHub.GetLiveFftConfig();
            UpdateScopeFftStatusLine(cfg, ScopeTapHub.Current);
            if (_optionsTab != 4) return;

            UpdateChannelMetricText(0, ScopeTapHub.GetLiveFftSnapshot(0));
            UpdateChannelMetricText(1, ScopeTapHub.GetLiveFftSnapshot(1));
            UpdateChannelMetricText(2, ScopeTapHub.GetLiveFftSnapshot(2));

            if (!cfg.RenderCharts)
            {
                if (ScopeFftPreviewChart != null) ScopeFftPreviewChart.Visibility = Visibility.Collapsed;
                if (ScopeFftRenderPausedBanner != null) ScopeFftRenderPausedBanner.Visibility = Visibility.Visible;
            }
            else
            {
                if (ScopeFftPreviewChart != null) ScopeFftPreviewChart.Visibility = Visibility.Visible;
                if (ScopeFftRenderPausedBanner != null) ScopeFftRenderPausedBanner.Visibility = Visibility.Collapsed;
                // Also clear the old traces when FFT is switched off.
                RenderScopeFftPreview(cfg);
            }
        }

        private void UpdateChannelMetricText(int channel, ScopeTapHub.LiveFftChannelSnapshot snap)
        {
            TextBlock tb = channel == 0 ? FftScopeCh1MetricsText : channel == 1 ? FftScopeCh2MetricsText : FftScopeCh3MetricsText;
            if (tb == null) return;
            if (snap == null)
            {
                tb.Text = "— (no snapshot yet)";
                return;
            }
            if (!snap.Valid)
            {
                tb.Text = "Invalid / paused: " + (snap.StatusNote ?? "—");
                return;
            }
            tb.Text = string.Format(CultureInfo.InvariantCulture,
                "f0   {0,-11} Peak {1,6:F1} dB ({2})\nTHD  {3,5:F2}%      SFDR {4,5} dB   Flr {5,5:F1} dB\nSNR  {6,5} dB    SINAD {7,5} dB  {12} {8}\nRMS  {9,-11} DC   {10,-10} Δf {11}",
                FormatFftFreq(snap.FundamentalHz),
                snap.FundamentalDb,
                FormatFftQuantity(snap.FundamentalAmplitudeV, snap.Unit),
                snap.ThdPercent,
                double.IsNaN(snap.SfdrDb) ? "—" : snap.SfdrDb.ToString("F1", CultureInfo.InvariantCulture),
                snap.NoiseFloorDb,
                double.IsNaN(snap.SnrDb) ? "—" : snap.SnrDb.ToString("F1", CultureInfo.InvariantCulture),
                double.IsNaN(snap.SinadDb) ? "—" : snap.SinadDb.ToString("F1", CultureInfo.InvariantCulture),
                double.IsNaN(snap.Enob) ? "—" : (snap.Enob.ToString("F2", CultureInfo.InvariantCulture) + " b"),
                FormatFftQuantity(snap.RmsV, snap.Unit),
                FormatFftQuantity(snap.DcOffsetV, snap.Unit),
                FormatFftFreq(snap.BinWidthHz),
                double.IsNaN(snap.SnrDb) ? "ENOBst" : "ENOB");
        }

        private static string FormatFftQuantity(double value, string unit)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "—";
            double abs = Math.Abs(value);
            string u = unit ?? "";
            if (abs == 0.0) return "0 " + u;
            if (abs >= 1e6) return (value / 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " M" + u;
            if (abs >= 1e3) return (value / 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " k" + u;
            if (abs >= 1.0) return value.ToString("0.###", CultureInfo.InvariantCulture) + " " + u;
            if (abs >= 1e-3) return (value * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " m" + u;
            if (abs >= 1e-6) return (value * 1e6).ToString("0.#", CultureInfo.InvariantCulture) + " µ" + u;
            return value.ToString("G3", CultureInfo.InvariantCulture) + " " + u;
        }

        private static string FormatFftFreq(double hz)
        {
            return hz > 0 && !double.IsInfinity(hz) ? FormatFftQuantity(hz, "Hz") : "—";
        }

        private void RenderScopeFftPreview(ScopeTapHub.LiveFftConfig cfg)
        {
            if (ScopeFftPreviewChart == null || !cfg.RenderCharts) return;
            int mode = FftScopePreviewChannelCombo != null ? FftScopePreviewChannelCombo.SelectedIndex : 4;
            // 0:CH1 1:CH2 2:CH3 3:CH1+CH2 4:CH1+CH2+CH3
            bool showCh1 = (mode == 0 || mode == 3 || mode == 4) && cfg.ComputeCh1;
            bool showCh2 = (mode == 1 || mode == 3 || mode == 4) && cfg.ComputeCh2;
            bool showCh3 = (mode == 2 || mode == 4) && cfg.ComputeCh3;

            ScopeTapHub.LiveFftChannelSnapshot s1 = cfg.Enabled && showCh1 ? ScopeTapHub.GetLiveFftSnapshot(0) : null;
            ScopeTapHub.LiveFftChannelSnapshot s2 = cfg.Enabled && showCh2 ? ScopeTapHub.GetLiveFftSnapshot(1) : null;
            ScopeTapHub.LiveFftChannelSnapshot s3 = cfg.Enabled && showCh3 ? ScopeTapHub.GetLiveFftSnapshot(2) : null;

            bool has1 = s1 != null && s1.Valid && s1.SpectrumDb != null && s1.BinWidthHz > 0;
            bool has2 = s2 != null && s2.Valid && s2.SpectrumDb != null && s2.BinWidthHz > 0;
            bool has3 = s3 != null && s3.Valid && s3.SpectrumDb != null && s3.BinWidthHz > 0;

            ScopeFftPreviewChart.BeginUpdate();
            try
            {
                if (!has1 && !has2 && !has3)
                {
                    ScopeFftPreviewChart.ClearAll();
                    return;
                }

                if (has1)
                    ScopeFftPreviewChart.SetLineData(0, s1.SpectrumDb, 1.0 / s1.BinWidthHz, Math.Max(4096, s1.SpectrumDb.Length));
                else
                    ScopeFftPreviewChart.ClearLine(0);

                if (has2)
                    ScopeFftPreviewChart.SetLineData(1, s2.SpectrumDb, 1.0 / s2.BinWidthHz, Math.Max(4096, s2.SpectrumDb.Length));
                else
                    ScopeFftPreviewChart.ClearLine(1);

                if (has3)
                    ScopeFftPreviewChart.SetLineData(2, s3.SpectrumDb, 1.0 / s3.BinWidthHz, Math.Max(4096, s3.SpectrumDb.Length));
                else
                    ScopeFftPreviewChart.ClearLine(2);

                if (!ScopeFftPreviewChart.IsUserZoomed)
                {
                    ScopeTapHub.LiveFftChannelSnapshot refSnap = has1 ? s1 : has2 ? s2 : s3;
                    double nyquist = refSnap.SampleRateHz * 0.5;
                    double maxF = Math.Max(Math.Max(has1 ? s1.FundamentalHz : 0, has2 ? s2.FundamentalHz : 0), has3 ? s3.FundamentalHz : 0);
                    double xHi = (maxF > 0 && maxF * 2.5 < nyquist)
                        ? Math.Max(maxF * 2.5, 20.0 * refSnap.BinWidthHz)
                        : nyquist;
                    if (xHi <= 0) xHi = 1000.0;

                    double minLevel = double.PositiveInfinity, maxLevel = double.NegativeInfinity;
                    for (int ch = 0; ch < ChannelCatalog.AnalogInputCount; ch++)
                    {
                        double[] levels = ch == 0 ? (has1 ? s1.SpectrumDb : null) : ch == 1 ? (has2 ? s2.SpectrumDb : null) : (has3 ? s3.SpectrumDb : null);
                        if (levels == null) continue;
                        for (int i = 0; i < levels.Length; i++)
                        {
                            double level = levels[i];
                            if (double.IsNaN(level) || double.IsInfinity(level)) continue;
                            if (level < minLevel) minLevel = level;
                            if (level > maxLevel) maxLevel = level;
                        }
                    }
                    if (double.IsInfinity(minLevel) || double.IsInfinity(maxLevel))
                    { minLevel = -120.0; maxLevel = 0.0; }
                    double yLo = Math.Floor((minLevel - 10.0) / 10.0) * 10.0;
                    double yHi = Math.Ceiling((maxLevel + 10.0) / 10.0) * 10.0;
                    if (yHi <= yLo) { yLo = minLevel - 10.0; yHi = maxLevel + 10.0; }

                    ScopeFftPreviewChart.SetAxisAutoRange(false, false);
                    ScopeFftPreviewChart.SetXRange(0.0, xHi);
                    ScopeFftPreviewChart.SetYRange(yLo, yHi);
                }
            }
            finally
            {
                ScopeFftPreviewChart.EndUpdate();
            }
        }
    }
}
