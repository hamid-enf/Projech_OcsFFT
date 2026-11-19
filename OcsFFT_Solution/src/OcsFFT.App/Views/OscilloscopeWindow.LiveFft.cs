// =====================================================================
// ENF OcsFFT — App / Views / OscilloscopeWindow.LiveFft.cs
// ---------------------------------------------------------------------
// Integrated real-time dual-channel (CH1 & CH2) FFT engine inside
// OscilloscopeWindow, hosted in the right-dock FFT tab (index 4, after
// HISTORY) and synchronized bidirectionally in real time with
// FftAnalyzerWindow via ScopeTapHub.
//
// Design guarantees:
//  * Computes full FFT metrics on CH1 & CH2 directly inside the scope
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

        private DispatcherTimer _scopeFftTimer;
        private ScopeTapHub.Tap _scopeFftTap;
        private bool _scopeFftUiSyncing;
        private int _scopeFftBusy;
        private long _scopeFftSeq;
        private long _scopeFftLastConfigVersion = -1;
        private readonly double[][] _scopeFftReadBuf = new double[2][];
        private bool _scopeFftClosed;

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
            }

            _scopeFftTimer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(250)
            };
            _scopeFftTimer.Tick += OnScopeFftTimerTick;

            ScopeTapHub.LiveFftConfigChanged += OnExternalLiveFftConfigChanged;
            ScopeTapHub.LiveFftResultPublished += OnExternalLiveFftResultPublished;

            ApplyLiveFftConfigToScopeUi(ScopeTapHub.GetLiveFftConfig());
        }

        private void DisposeScopeLiveFft()
        {
            _scopeFftClosed = true;
            ScopeTapHub.LiveFftConfigChanged -= OnExternalLiveFftConfigChanged;
            ScopeTapHub.LiveFftResultPublished -= OnExternalLiveFftResultPublished;
            if (_scopeFftTimer != null)
            {
                _scopeFftTimer.Stop();
                _scopeFftTimer = null;
            }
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
            if (_scopeFftClosed || snap == null) return;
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
            _scopeFftLastConfigVersion = cfg.Version;
            _scopeFftUiSyncing = true;
            try
            {
                if (FftScopeEnableCheck != null) FftScopeEnableCheck.IsChecked = cfg.Enabled;
                if (FftScopeRenderCheck != null) FftScopeRenderCheck.IsChecked = cfg.RenderCharts;
                if (FftScopeCh1Check != null) FftScopeCh1Check.IsChecked = cfg.ComputeCh1;
                if (FftScopeCh2Check != null) FftScopeCh2Check.IsChecked = cfg.ComputeCh2;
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
                    _scopeFftTap = ScopeTapHub.Subscribe();
                int ms = ScopeFftCadenceMs(cfg.BlockSize);
                if (_scopeFftTimer != null)
                {
                    if (_scopeFftTimer.Interval != TimeSpan.FromMilliseconds(ms))
                        _scopeFftTimer.Interval = TimeSpan.FromMilliseconds(ms);
                    if (!_scopeFftTimer.IsEnabled)
                        _scopeFftTimer.Start();
                }
            }
            else
            {
                if (_scopeFftTimer != null && _scopeFftTimer.IsEnabled)
                    _scopeFftTimer.Stop();
                if (_scopeFftTap != null)
                {
                    _scopeFftTap.Dispose();
                    _scopeFftTap = null;
                }
            }
        }

        private static int ScopeFftCadenceMs(int blockSize)
        {
            if (blockSize >= 131072) return 700;
            if (blockSize >= 65536) return 450;
            if (blockSize >= 32768) return 320;
            return 220;
        }

        private void HandleScopeFftControlChanged()
        {
            if (!_uiReady || _scopeFftUiSyncing) return;

            bool enabled = FftScopeEnableCheck != null && FftScopeEnableCheck.IsChecked == true;
            bool render = FftScopeRenderCheck == null || FftScopeRenderCheck.IsChecked == true;
            bool ch1 = FftScopeCh1Check == null || FftScopeCh1Check.IsChecked == true;
            bool ch2 = FftScopeCh2Check == null || FftScopeCh2Check.IsChecked == true;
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
                // Trigger an immediate compute pass so parameter changes apply immediately
                TriggerScopeLiveFftCompute();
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

        private void OnScopeFftTimerTick(object sender, EventArgs e)
        {
            if (_scopeFftClosed) return;
            TriggerScopeLiveFftCompute();
        }

        private void TriggerScopeLiveFftCompute()
        {
            if (_scopeFftClosed) return;
            ScopeTapHub.LiveFftConfig cfg = ScopeTapHub.GetLiveFftConfig();
            if (!cfg.Enabled) return;

            ScopeTapRunHeader header = ScopeTapHub.Current;
            if (header == null || header.SampleRateHz <= 0 || header.Channels <= 0)
            {
                UpdateScopeFftStatusLine(cfg, header);
                return;
            }
            if (!cfg.ComputeCh1 && !cfg.ComputeCh2)
            {
                UpdateScopeFftStatusLine(cfg, header);
                return;
            }
            if (Interlocked.CompareExchange(ref _scopeFftBusy, 1, 0) != 0)
                return;

            // Keep spectrum arrays only if charts are actually rendered somewhere
            bool needSpectrumArray = cfg.RenderCharts;

            Task.Run(delegate
            {
                try
                {
                    ScopeTapRunHeader h = ScopeTapHub.Current;
                    if (h == null || h.SampleRateHz <= 0) return;

                    SpectrumEligibilityVerdict verdict = SpectrumEligibility.Evaluate(h.Provenance);
                    if (!verdict.SpectrumAllowed)
                    {
                        for (int ch = 0; ch < 2; ch++)
                        {
                            bool wantCh = ch == 0 ? cfg.ComputeCh1 : cfg.ComputeCh2;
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
                            });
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

                    for (int ch = 0; ch < 2; ch++)
                    {
                        bool wantCh = ch == 0 ? cfg.ComputeCh1 : cfg.ComputeCh2;
                        if (!wantCh || ch >= h.Channels) continue;

                        int wanted = cfg.BlockSize;
                        if (triggered)
                        {
                            int winLen = ScopeTapHub.Channels[ch].LastChunkLength;
                            if (winLen >= 16 && winLen < wanted)
                                wanted = LargestPowerOfTwoLE(winLen);
                        }
                        if (wanted < 16) wanted = 16;

                        double[] buf = _scopeFftReadBuf[ch];
                        if (buf == null || buf.Length != wanted)
                        {
                            buf = new double[wanted];
                            _scopeFftReadBuf[ch] = buf;
                        }
                        int got = ScopeTapHub.Channels[ch].SnapshotLatest(buf);
                        if (got < 16) continue;

                        int analyzeN = LargestPowerOfTwoLE(got);
                        double[] input = buf;
                        if (analyzeN != buf.Length)
                        {
                            // SnapshotLatest fills tail or head? Copy tail/head exact valid slice
                            input = new double[analyzeN];
                            int offset = got - analyzeN;
                            Array.Copy(buf, offset, input, 0, analyzeN);
                        }

                        SpectrumResult res = SpectrumAnalyzer.Analyze(
                            input, h.SampleRateHz, cfg.Window, 8, wParams,
                            cfg.Interpolation, true, cfg.RemoveDc, cfg.Detrend);

                        double f0 = res.InterpolatedFundamentalHz > 0
                            ? res.InterpolatedFundamentalHz : res.FundamentalHz;
                        double ampV = res.LobeFitAmplitude > 0
                            ? res.LobeFitAmplitude : res.FundamentalAmplitude;
                        double peakDb = ampV > 0 ? 20.0 * Math.Log10(ampV) : SpectrumAnalyzer.DbFloor;

                        double snrDb = double.NaN;
                        double sinadDb = double.NaN;
                        double enob = double.NaN;
                        double sfdrDb = double.NaN;
                        try
                        {
                            QualityCleanedSpectrum q = SpectrumQualityPreprocess.Clean(res.Re, res.Im, res.EnbwBins);
                            var harmBins = new List<int>();
                            if (f0 > 0 && res.BinWidthHz > 0 && res.HarmonicAmplitudes != null)
                            {
                                int maxH = res.HarmonicAmplitudes.Length + 1;
                                for (int hh = 2; hh <= maxH; hh++)
                                {
                                    int hb = (int)Math.Round(hh * f0 / res.BinWidthHz);
                                    if (hb > 0 && hb < q.Bins) harmBins.Add(hb);
                                }
                            }
                            snrDb = SpectrumAnalyzer.SnrPowerRatioDb(
                                res.Re, res.Im, q.PeakBin, q.SnrGuard, q.DcPocket, harmBins.ToArray());
                            if (double.IsNaN(snrDb))
                            {
                                SnrResult snrPreset = SpectrumPresets.SnrAnalyze(
                                    q.Re, q.Im, res.SampleRateHz, cfg.Window, wParams);
                                snrDb = snrPreset.SnrDb;
                            }
                            ThdPlusNResult thdn = DistortionMetrics.ThdPlusNAnalyze(
                                q.Re, q.Im, res.SampleRateHz, cfg.Window, wParams);
                            sinadDb = thdn.SinadDb;
                            enob = !double.IsNaN(snrDb)
                                ? (snrDb - 1.76) / 6.02
                                : (sinadDb - 1.76) / 6.02;
                            SfdrResult sfdr = DistortionMetrics.SfdrAnalyze(
                                q.Re, q.Im, res.SampleRateHz, cfg.Window, wParams);
                            sfdrDb = sfdr.SfdrDb;
                        }
                        catch { }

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
                            SpectrumDb = needSpectrumArray ? res.Db : null,
                            Sequence = Interlocked.Increment(ref _scopeFftSeq),
                            TimestampTicks = System.Diagnostics.Stopwatch.GetTimestamp(),
                            StatusNote = res.NonFiniteSamples > 0
                                ? (res.NonFiniteSamples.ToString(CultureInfo.InvariantCulture) + " non-finite samples")
                                : (h.Mode ?? "live")
                        };
                        ScopeTapHub.PublishLiveFftSnapshot(ch, snap);
                    }
                }
                catch (Exception ex)
                {
                    Log.Error("Scope live FFT compute failed", ex);
                }
                finally
                {
                    Interlocked.Exchange(ref _scopeFftBusy, 0);
                }
            });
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
                FftScopeStatusText.Text = "Live FFT: off (tick Enable to compute CH1/CH2 parameters directly in scope)";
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

        private void UpdateScopeFftSnapshotUi(int channel, ScopeTapHub.LiveFftChannelSnapshot snap)
        {
            if (_optionsTab != 4) return;
            ScopeTapHub.LiveFftConfig cfg = ScopeTapHub.GetLiveFftConfig();
            UpdateScopeFftStatusLine(cfg, ScopeTapHub.Current);
            UpdateChannelMetricText(channel, snap);
            if (cfg.Enabled && cfg.RenderCharts)
                RenderScopeFftPreview(cfg);
        }

        private void RefreshScopeFftTabUi()
        {
            ScopeTapHub.LiveFftConfig cfg = ScopeTapHub.GetLiveFftConfig();
            UpdateScopeFftStatusLine(cfg, ScopeTapHub.Current);
            if (_optionsTab != 4) return;

            UpdateChannelMetricText(0, ScopeTapHub.GetLiveFftSnapshot(0));
            UpdateChannelMetricText(1, ScopeTapHub.GetLiveFftSnapshot(1));

            if (!cfg.RenderCharts)
            {
                if (ScopeFftPreviewChart != null) ScopeFftPreviewChart.Visibility = Visibility.Collapsed;
                if (ScopeFftRenderPausedBanner != null) ScopeFftRenderPausedBanner.Visibility = Visibility.Visible;
            }
            else
            {
                if (ScopeFftPreviewChart != null) ScopeFftPreviewChart.Visibility = Visibility.Visible;
                if (ScopeFftRenderPausedBanner != null) ScopeFftRenderPausedBanner.Visibility = Visibility.Collapsed;
                if (cfg.Enabled) RenderScopeFftPreview(cfg);
            }
        }

        private void UpdateChannelMetricText(int channel, ScopeTapHub.LiveFftChannelSnapshot snap)
        {
            TextBlock tb = channel == 0 ? FftScopeCh1MetricsText : FftScopeCh2MetricsText;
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
                "f0: {0}   Peak: {1:F1} dB ({2})\nTHD: {3:F2}%   SFDR: {4} dB   Floor: {5:F1} dB\nSNR: {6} dB   SINAD: {7} dB   ENOB: {8}\nRMS: {9}   DC: {10}   Δf: {11:F2} Hz",
                FormatFftFreq(snap.FundamentalHz),
                snap.FundamentalDb,
                FormatTrigVolt(snap.FundamentalAmplitudeV),
                snap.ThdPercent,
                double.IsNaN(snap.SfdrDb) ? "—" : snap.SfdrDb.ToString("F1", CultureInfo.InvariantCulture),
                snap.NoiseFloorDb,
                double.IsNaN(snap.SnrDb) ? "—" : snap.SnrDb.ToString("F1", CultureInfo.InvariantCulture),
                double.IsNaN(snap.SinadDb) ? "—" : snap.SinadDb.ToString("F1", CultureInfo.InvariantCulture),
                double.IsNaN(snap.Enob) ? "—" : (snap.Enob.ToString("F2", CultureInfo.InvariantCulture) + " b"),
                FormatTrigVolt(snap.RmsV),
                FormatTrigVolt(snap.DcOffsetV),
                snap.BinWidthHz);
        }

        private static string FormatFftFreq(double hz)
        {
            if (!(hz > 0)) return "—";
            if (hz >= 1e6) return (hz / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("0.##", CultureInfo.InvariantCulture) + " Hz";
        }

        private void RenderScopeFftPreview(ScopeTapHub.LiveFftConfig cfg)
        {
            if (ScopeFftPreviewChart == null || !cfg.RenderCharts) return;
            int mode = FftScopePreviewChannelCombo != null ? FftScopePreviewChannelCombo.SelectedIndex : 2;
            bool showCh1 = (mode == 0 || mode == 2) && cfg.ComputeCh1;
            bool showCh2 = (mode == 1 || mode == 2) && cfg.ComputeCh2;

            ScopeTapHub.LiveFftChannelSnapshot s1 = showCh1 ? ScopeTapHub.GetLiveFftSnapshot(0) : null;
            ScopeTapHub.LiveFftChannelSnapshot s2 = showCh2 ? ScopeTapHub.GetLiveFftSnapshot(1) : null;

            bool has1 = s1 != null && s1.Valid && s1.SpectrumDb != null && s1.BinWidthHz > 0;
            bool has2 = s2 != null && s2.Valid && s2.SpectrumDb != null && s2.BinWidthHz > 0;

            if (!has1 && !has2)
            {
                ScopeFftPreviewChart.ClearAll();
                return;
            }

            if (has1)
                ScopeFftPreviewChart.SetLineData(0, s1.SpectrumDb, 1.0 / s1.BinWidthHz, 4096);
            else
                ScopeFftPreviewChart.ClearLine(0);

            if (has2)
                ScopeFftPreviewChart.SetLineData(1, s2.SpectrumDb, 1.0 / s2.BinWidthHz, 4096);
            else
                ScopeFftPreviewChart.ClearLine(1);

            ScopeTapHub.LiveFftChannelSnapshot refSnap = has1 ? s1 : s2;
            double nyquist = refSnap.SampleRateHz * 0.5;
            double maxF = Math.Max(has1 ? s1.FundamentalHz : 0, has2 ? s2.FundamentalHz : 0);
            double xHi = (maxF > 0 && maxF * 2.5 < nyquist)
                ? Math.Max(maxF * 2.5, 20.0 * refSnap.BinWidthHz)
                : nyquist;
            if (xHi <= 0) xHi = 1000.0;

            double minFloor = Math.Min(
                has1 ? s1.NoiseFloorDb : 0.0,
                has2 ? s2.NoiseFloorDb : 0.0);
            double maxPeak = Math.Max(
                has1 ? s1.FundamentalDb : -120.0,
                has2 ? s2.FundamentalDb : -120.0);
            double yLo = Math.Max(-200.0, Math.Floor((minFloor - 15.0) / 10.0) * 10.0);
            double yHi = Math.Min(40.0, Math.Ceiling((maxPeak + 12.0) / 10.0) * 10.0);
            if (yHi <= yLo + 20.0) { yLo = -120.0; yHi = 0.0; }

            ScopeFftPreviewChart.SetAxisAutoRange(false, false);
            ScopeFftPreviewChart.SetXRange(0.0, xHi);
            ScopeFftPreviewChart.SetYRange(yLo, yHi);
        }
    }
}
