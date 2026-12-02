// =====================================================================
// ENF OcsFFT — App / Views / SpectrogramWindow.xaml.cs
// ---------------------------------------------------------------------------
// Phase 5 stage 5.4: the STFT spectrogram view — a time-frequency heatmap
// over the FFTA-aligned host engine (Core/Fft/StftAnalyzer; frame k covers
// [k·hop, k·hop+N), the FFTA scheduler). Sources (R257, the live law): the
// scope's LIVE stream through the ScopeTapHub (the demo chirp is retired)
// or a .enfcap capture. The chart uses NativeHeatmapChart backed by
// NativeHeatmapSurface (100% native WPF engine; zero SciChart dependency).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class SpectrogramWindow : Window
    {
        private CaptureData _loadedCapture;
        private string _loadedFileName;

        private PooledStft _lastPooled;   // R84 (S16-02): the BOUNDED static result — the full frames x bins matrix never exists
        // R84 (S16-02, his V2 report): the static analysis is a BACKGROUND
        // job — the OnDeepMeasure pattern (R22/V2 S7-02's lazy-scan shape:
        // Task.Run + cancel + progress): the UI thread never walks the
        // payload, and a 100M-sample capture keeps the window responsive.
        private int _analyzeGeneration;                  // the screen's owner — a delivery with a stale generation is dropped
        private CancellationTokenSource _analyzeCts;     // cancels the in-flight analysis/export (Esc, the button itself, close, live start)
        private double[] _sliceRow;                      // R84: the pooled-column scratch the slice reads into (reused, never re-allocated)
        // R84: the last analysis's OWN recipe — the export re-runs the
        // frame engine FROM THE SOURCE (the R52 law's endgame), so a
        // pooled DISPLAY never degrades the exported matrix.
        private sealed class AnalysisRecipe
        {
            public double[] Samples;
            public double SampleRateHz;
            public int FftSize;
            public int Hop;
            public WindowKind Window;
            public WindowParams WindowParams;
            public bool RemoveDc;
        }
        private AnalysisRecipe _lastRecipe;
        private string _lastSourceKind;
        private string _lastSourceName;

        // Stage 5.7 / R257: live waterfall + markers — on the scope's REAL
        // stream (the demo wobble is retired). One tap handle, one cursor
        // into the ring (only what is NEW feeds the streamer — the frames
        // stay continuous), one reused read buffer.
        private System.Windows.Threading.DispatcherTimer _liveTimer;
        // P2-10 (the audit's debounce item): the trailing debounce for the
        // parametric window boxes — a keystroke burst rebuilds the window
        // table ONCE, 150ms after the LAST keystroke (the audit's own
        // number), on the final text.
        private System.Windows.Threading.DispatcherTimer _windowParamDebounce;
        private const double WindowParamDebounceSeconds = 0.150;   // P2-10: the audit's 150ms
        private StftStreamer _liveStreamer;
        private StftStreamer _liveStreamer2;
        private StftStreamer _liveStreamer3;
        private double _liveFs;
        private double _liveHeaderRate;
        private Enf.OcsFFT.App.Services.ScopeTapHub.Tap _liveTap;
        private int _liveChannel;
        private bool _liveDual;
        private bool _liveTriple;
        private bool _syncingMarkers; // S-13/14 guard
        private long _liveReadPosition;   // the ring cursor: only NEW samples feed the streamer
        private long _liveGapFed;         // P1-4: the gap watermark — the wire holes this session already handed to the streamer's Gap
        private long _liveReadPosition2;
        private long _liveGapFed2;
        private long _liveReadPosition3;
        private long _liveGapFed3;
        private double[] _liveBuffer;     // the reused read buffer (sized to one tick's load)
        private double[] _liveBuffer2;
        private double[] _liveBuffer3;
        private long _liveDropped;        // samples the reader fell behind on (ring wrapped past them)
        private long _liveRunId;          // the run the cursor belongs to (a new run re-zeros it)
        private bool _liveUsesPlanar;     // Option B: reading directly from PlanarStftTap (M2 stays paused)
        private long _livePlanarGeneration;
        private long _livePlanarProcessingRevision;
        private PlanarStftChannelEpoch? _livePlanarChannelEpoch, _livePlanarChannelEpoch2, _livePlanarChannelEpoch3;
        private long _loggedPlanarStftRunId = -1L;
        // GPT-F05: the session's provenance signature (a transfer/K/mode/
        // depth/bits change mid-run rebuilds the streamer — the frames of
        // two representations never share one waterfall) + the
        // representation's own name for the readout.
        private string _liveProvSign = "";
        private string _liveEligibilityName = "RAW";
        private volatile bool _liveBusy;  // a Feed is running on the worker (coalescing: newest stays in the ring)
        // E-2 (the audit's F-07): the live SESSION generation — bumped on
        // start, on stop and on every rebuild. A task in flight captures
        // it and its rows/callbacks land ONLY when the session still
        // matches; a bool alone could not tell a stale callback of a dead
        // session from the new one's. int: Interlocked + atomic reads
        // (a long tears on win-x86).
        private int _liveSession;
        // E-4 (his rolling bench: «در حالت رولینگ داده‌ای روی چارت STFT رسم
        // نمیشه ریل‌تایم» — the B6 starvation class, the sibling that round
        // missed): the tick's own SURVIVAL meter + the worst observed gap
        // between fires. The waterfall went blank with a healthy scope and
        // zero errors because a Background-priority timer under a saturated
        // Render queue fires NEVER — the count is the proof the next bench
        // reads (B6's tf= pattern, this window's own).
        private long _liveTickFires;
        private long _liveLastTickTs;      // Stopwatch timestamps (0 = first fire)
        private double _liveWorstTickMs;   // the worst gap between two fires
        private bool _liveStarveLogged;    // the one-shot: the class, named in the log
        private readonly System.Collections.Generic.List<double[]> _liveRows =
            new System.Collections.Generic.List<double[]>();
        private readonly System.Collections.Generic.List<double[]> _liveRows2 =
            new System.Collections.Generic.List<double[]>();
        private readonly System.Collections.Generic.List<double[]> _liveRows3 =
            new System.Collections.Generic.List<double[]>();
        private readonly System.Collections.Concurrent.ConcurrentQueue<double[]>[] _liveRowPools =
            new System.Collections.Concurrent.ConcurrentQueue<double[]>[]
            {
                new System.Collections.Concurrent.ConcurrentQueue<double[]>(),
                new System.Collections.Concurrent.ConcurrentQueue<double[]>(),
                new System.Collections.Concurrent.ConcurrentQueue<double[]>()
            };
        private readonly int[] _livePoolBins = new int[3];
        private readonly double[][] _liveWorkRows = new double[3][];
        private long _liveRowPoolHits;
        private long _liveRowPoolAllocs;
        private long _liveFirstFrame;
        private long _liveFirstFrame2;
        private long _liveFirstFrame3;
        private bool _liveRunning;
        private bool _programmaticPin;
        private const int LiveCapacityFrames = 300;
        private const int LiveDrainChunkSamples = 131072; // 1 MB chunked ring reads instead of 24 MB LOH arrays
        private const int MaxDualBitmapRows = 320;
        private const int MaxTripleBitmapRows = 256;

        // R81 (stage 7.5): colormap chips (the R76/R78 chip pattern) + the
        // zoom-linked spectrum slice. The maps are design constants — the
        // ENF map mirrors the façade's default palette byte for byte.
        private static readonly string[] ColormapNames = { "ENF", "Magma", "Viridis", "Gray" };
        private static readonly string[] ColormapTips =
        {
            "The ENF house map — deep navy through teal and green to signal orange",
            "Magma — black through purple and red to pale yellow (the publication standard)",
            "Viridis — purple through teal and green to yellow (perceptually uniform, colour-blind safe)",
            "Grayscale — the classic print look"
        };
        private static readonly GradientStop[][] ColormapStops =
        {
            new GradientStop[]
            {
                new GradientStop(Color.FromRgb(0x13, 0x13, 0x26), 0.0),
                new GradientStop(Color.FromRgb(0x1B, 0x3A, 0x6B), 0.2),
                new GradientStop(Color.FromRgb(0x1F, 0x7A, 0x8C), 0.45),
                new GradientStop(Color.FromRgb(0x3F, 0xA3, 0x4D), 0.7),
                new GradientStop(Color.FromRgb(0xE8, 0xC5, 0x16), 0.85),
                new GradientStop(Color.FromRgb(0xFF, 0x7A, 0x00), 1.0)
            },
            new GradientStop[]
            {
                new GradientStop(Color.FromRgb(0x00, 0x00, 0x04), 0.0),
                new GradientStop(Color.FromRgb(0x3B, 0x0F, 0x70), 0.25),
                new GradientStop(Color.FromRgb(0x8C, 0x29, 0x81), 0.5),
                new GradientStop(Color.FromRgb(0xDE, 0x49, 0x68), 0.7),
                new GradientStop(Color.FromRgb(0xFE, 0x9F, 0x6D), 0.85),
                new GradientStop(Color.FromRgb(0xFC, 0xFD, 0xBF), 1.0)
            },
            new GradientStop[]
            {
                new GradientStop(Color.FromRgb(0x44, 0x01, 0x54), 0.0),
                new GradientStop(Color.FromRgb(0x3B, 0x52, 0x8B), 0.25),
                new GradientStop(Color.FromRgb(0x21, 0x91, 0x8C), 0.5),
                new GradientStop(Color.FromRgb(0x5E, 0xC9, 0x62), 0.75),
                new GradientStop(Color.FromRgb(0xFD, 0xE7, 0x25), 1.0)
            },
            new GradientStop[]
            {
                new GradientStop(Color.FromRgb(0x0B, 0x0B, 0x0B), 0.0),
                new GradientStop(Color.FromRgb(0xF2, 0xF2, 0xF2), 1.0)
            }
        };
        private Border[] _colormapChips;
        private int _colormapIndex;
        private double _colorMin = -120.0;   // R81: the slice's Y axis = the colormap range
        private double _colorMax = 0.0;
        // R258 (ENF's "the STFT display was not compelling" verdict): the
        // live waterfall's color CEILING used to be pinned at 0 dB — but
        // this spectrogram's dB is the CG-compensated AMPLITUDE dB, so a
        // 1.4 V-amplitude sine peaks at +2.9 dB: the top of the signal was
        // CLIPPED into the ceiling color, and any smaller signal rendered
        // all-dark. The ceiling now RIDES the data: it starts at
        // floor+80 and only RISES (frame max + 6 dB, monotone — no color
        // flicker), recomputed on the worker alongside the frames.
        private double _liveFloorDb = -110.0;
        private double _liveCeilingDb = -30.0;
        private double _liveCeilingDb2 = -30.0;
        private double _liveCeilingDb3 = -30.0;
        private bool _liveCeilingSeeded1;
        private bool _liveCeilingSeeded2;
        private bool _liveCeilingSeeded3;
        // R259a: the slice chart's display mode (Trace / Bars / Bars+peak)
        // — the same law as the FFT spectrum's, over the slice's own band.
        private int _sliceDisplayMode;
        private double[] _sliceBarPeakDb;
        private double _sliceBarPeakLo, _sliceBarPeakHi;
        private int _sliceBarPeakBins;
        private const int SliceBarCount = 48;

        // R261 (ENF's asks: «توی پنجرهٔ STFT هم نمایشی فرکانس رو محدود کنیم
        // مثل FFT» + «منظورم دامنه فرکانسی و عمق»): the waterfall's OWN view
        // law. The old code re-pinned BOTH axes on every live batch
        // (SetAxisRanges(firstTime, lastTime, 0, fs/2)) — a zoom never
        // survived the next update, and the frequency axis was stuck at the
        // full band. Now: the FREQ boxes hold a band (the time axis keeps
        // scrolling); a genuine user zoom/pan holds BOTH (the echo of our
        // own pin is recognised and ignored); Fit hands everything back.
        private bool _freqManual;
        private double _freqMinHz, _freqMaxHz;
        private bool _viewManual;
        private double _lastSetX0, _lastSetX1, _lastSetY0, _lastSetY1;
        // R261 (the depth ask): the live history is selectable (was a fixed
        // 300 frames — «اجازه نمی‌ده» — the waterfall forgot too fast).
        private int _liveCapacity = LiveCapacityFrames;

        public SpectrogramWindow(PerformanceProfile profile)
        {
            InitializeComponent();

            // R199 (wave 2): SI ticks on both axes
            SpectrogramChart.SetAxisTicks(AxisTickStyle.Si, AxisTickStyle.Si);
            if (SpectrogramChart2 != null) SpectrogramChart2.SetAxisTicks(AxisTickStyle.Si, AxisTickStyle.Si);
            if (SpectrogramChart3 != null) SpectrogramChart3.SetAxisTicks(AxisTickStyle.Si, AxisTickStyle.Si);
            SliceChart.IsOverviewVisible = false;
            SliceChart.SetAxisStyle("Frequency (Hz)", "Level (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
            SliceChart.SetLineStroke(0, 0xFF, 0x7A, 0x00, 1.4, null);
            SliceChart.SetLineStroke(1, 0x00, 0xC8, 0xD8, 1.2, null);

            // The profile parameter keeps the window-factory signature uniform
            // across instrument views (the heatmap needs no point budget —
            // the data series is one cell per frame×bin).
            HintText.Text = "build " + BuildInfo.Id
                + " — pick a source: Demo chirp or Open .enfcap…, then Analyze.";

            // R71: the source deck docks RIGHT by default (the scope/FFT
            // panel pattern); the heatmap owns the window centre.
            SetOptionsDock(OptionsDockSide.Right);

            // Stage 5.7: draggable-marker readouts (the markers themselves are
            // added per render / live start when the checkbox is on).
            SpectrogramChart.TimeMarkerMoved += delegate(double nt)
            {
                if ((_liveDual || _liveTriple) && SpectrogramChart2 != null) SpectrogramChart2.AddTimeMarker(nt);
                if (_liveTriple && SpectrogramChart3 != null) SpectrogramChart3.AddTimeMarker(nt);
                UpdateMarkerReadout(); UpdateSlice(); HoldViewForMarkerDrag();
            };
            SpectrogramChart.FreqMarkerMoved += delegate(double nf)
            {
                if ((_liveDual || _liveTriple) && SpectrogramChart2 != null) SpectrogramChart2.AddFreqMarker(nf);
                if (_liveTriple && SpectrogramChart3 != null) SpectrogramChart3.AddFreqMarker(nf);
                UpdateMarkerReadout(); UpdateSlice(); HoldViewForMarkerDrag();
            };
            if (SpectrogramChart2 != null)
            {
                SpectrogramChart2.TimeMarkerMoved += delegate(double nt)
                {
                    SpectrogramChart.AddTimeMarker(nt);
                    if (_liveTriple && SpectrogramChart3 != null) SpectrogramChart3.AddTimeMarker(nt);
                    UpdateMarkerReadout(); UpdateSlice(); HoldViewForMarkerDrag();
                };
                SpectrogramChart2.FreqMarkerMoved += delegate(double nf)
                {
                    SpectrogramChart.AddFreqMarker(nf);
                    if (_liveTriple && SpectrogramChart3 != null) SpectrogramChart3.AddFreqMarker(nf);
                    UpdateMarkerReadout(); UpdateSlice(); HoldViewForMarkerDrag();
                };
                SpectrogramChart2.ViewChanged += OnHeatmapViewChanged;
            }
            if (SpectrogramChart3 != null)
            {
                SpectrogramChart3.TimeMarkerMoved += delegate(double nt)
                {
                    SpectrogramChart.AddTimeMarker(nt);
                    if ((_liveDual || _liveTriple) && SpectrogramChart2 != null) SpectrogramChart2.AddTimeMarker(nt);
                    UpdateMarkerReadout(); UpdateSlice(); HoldViewForMarkerDrag();
                };
                SpectrogramChart3.FreqMarkerMoved += delegate(double nf)
                {
                    SpectrogramChart.AddFreqMarker(nf);
                    if ((_liveDual || _liveTriple) && SpectrogramChart2 != null) SpectrogramChart2.AddFreqMarker(nf);
                    UpdateMarkerReadout(); UpdateSlice(); HoldViewForMarkerDrag();
                };
                SpectrogramChart3.ViewChanged += OnHeatmapViewChanged;
            }
            // R81: zoom-linked axes — when the heatmap's view changes, the
            // slice's frequency axis follows it.
            SpectrogramChart.ViewChanged += OnHeatmapViewChanged;
            BuildColormapChips();
            UpdateParamKnobArmed();   // R282i: the knobs start in their true state
            for (int ch = 0; ch < Enf.OcsFFT.Core.Channels.ChannelCatalog.AnalogInputCount; ch++)
            {
                LiveChannelCombo.Items.Add("CH" + (ch + 1).ToString(
                    CultureInfo.InvariantCulture));
            }
            LiveChannelCombo.Items.Add("CH1 + CH2");
            if (Enf.OcsFFT.Core.Channels.ChannelCatalog.AnalogInputCount >=3) LiveChannelCombo.Items.Add("CH1 + CH2 + CH3");
            LiveChannelCombo.SelectedIndex = 0;
            Closed += delegate
            {
                StopLive();
                RetireAnalysisJob();
                ReleaseLiveBuffersAndPools();
            };   // the tap and any in-flight job die with the window
            // R84 (S16-02): Esc cancels the in-flight analysis/export —
            // the lazy-scan law (R22/V2 S7-02), joined by this window.
            PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.Escape && _analyzeCts != null)
                {
                    CancelAnalysisByUser();
                    e.Handled = true;
                }
            };
        }

        // ==================================================================
        // Sources
        // ==================================================================
        private void OnOpenCapture(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            CaptureData loaded;
            try
            {
                loaded = CaptureFile.Load(dialog.FileName);
            }
            catch (Exception ex)
            {
                HintText.Text = "Could not open capture: " + ex.Message;
                return;
            }

            StopLive();   // a file pick ends the live session
            _loadedCapture = loaded;
            _loadedFileName = System.IO.Path.GetFileName(dialog.FileName);
            HintText.Text = "File: " + _loadedFileName
                + "  ·  " + loaded.Samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + FormatRate(loaded.SampleRateHz) + "S/s"
                + "  ·  " + loaded.SourceType;
            AnalyzeButton.IsEnabled = true;
        }

        // ==================================================================
        // Analysis
        // ==================================================================
        private void OnAnalyze(object sender, RoutedEventArgs e)
        {
            double[] samples;
            double fs;

            if (_loadedCapture != null && _loadedCapture.Samples != null && _loadedCapture.Samples.Length > 0)
            {
                fs = _loadedCapture.SampleRateHz;
                samples = _loadedCapture.Samples;
            }
            else
            {
                HintText.Text = "Open a .enfcap to analyze, or press Run live (the oscilloscope must be running).";
                return;
            }
            _liveDual = false;
            SetDualHeatVisibility(false);

            double floor;
            if (!double.TryParse(FloorBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out floor)
                && !double.TryParse(FloorBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out floor))
            {
                HintText.Text = "Floor must be a number (dB), e.g. -110.";
                return;
            }
            // R78 (S16-05, his V2 audit): a parsed floor is FINITE or
            // refused by name — NumberStyles.Float accepts "NaN" and
            // "Infinity" and the value rode straight into the slice
            // chart's SetYRange and threw.
            if (double.IsNaN(floor) || double.IsInfinity(floor))
            {
                HintText.Text = "Floor must be a finite number (dB) — NaN/Infinity are refused.";
                return;
            }

            int n = SelectedSize();
            int hop = SelectedHop(n);
            WindowKind window = SelectedWindow();
            WindowParams windowParams = BuildWindowParams();   // R240
            bool removeDc = RemoveDcCheck != null && RemoveDcCheck.IsChecked == true;

            // R84 (S16-02): the WHOLE walk rides a background worker —
            // the OnDeepMeasure pattern. The button IS the cancel arm
            // while a job runs (Esc too); an idle click starts the job.
            if (_analyzeCts != null)
            {
                CancelAnalysisByUser();
                return;
            }
            StartBackgroundAnalysis(samples, fs, n, hop, window, windowParams, removeDc, floor);
        }

        /// <summary>R84 (S16-02): the bounded analysis as a background
        /// job. The boxes were parsed ON the UI thread (the pattern's
        /// own law); the frame walk rides Task.Run through
        /// StftAnalyzer.AnalyzePooled (the ONE bounded matrix, built on
        /// the worker); progress lands on the one-line hint (200 ms
        /// throttle — the dispatcher is never flooded); the result
        /// lands via the Dispatcher — only if this job still owns the
        /// screen.</summary>
        private void StartBackgroundAnalysis(double[] samples, double fs, int n, int hop,
            WindowKind window, WindowParams windowParams, bool removeDc, double floor)
        {
            RetireAnalysisJob();   // any older job (an export too) is stale now
            int generation = _analyzeGeneration;
            var cts = new CancellationTokenSource();
            _analyzeCts = cts;
            CancellationToken token = cts.Token;
            AnalyzeButton.Content = "Cancel…";
            string sourceKind = _loadedCapture != null ? "file" : "live";
            string sourceName = _loadedCapture != null
                ? (_loadedFileName ?? "capture")
                : "live CH" + (_liveChannel + 1).ToString(CultureInfo.InvariantCulture);
            // R655 (F7): MonoClock, not Environment.TickCount. The old
            // seed stored a 32-bit counter in a long, so a scan that
            // crossed the counter's 24.9-day wrap compared a NEGATIVE
            // now against a large positive base and the gate never
            // opened again -- the progress line froze for the rest of
            // the file, with no error. Same defect, same cure, as the
            // scope's lazy trigger scan.
            long[] lastReport = { MonoClock.Ticks };   // the 200 ms progress throttle
            System.Threading.Tasks.Task.Run(delegate
            {
                PooledStft pooled;
                try
                {
                    pooled = StftAnalyzer.AnalyzePooled(samples, fs, window, n, hop,
                        windowParams, removeDc, token,
                        delegate(long done, long all)
                        {
                            long now = MonoClock.Ticks;
                            if (MonoClock.MsBetween(lastReport[0], now) < 200) return;   // the hint is one line, refreshed at most 5x/s
                            lastReport[0] = now;
                            int pct = all > 0 ? (int)(100L * done / all) : 0;
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                if (generation != _analyzeGeneration) return;
                                HintText.Text = "Analyzing… "
                                    + pct.ToString(CultureInfo.InvariantCulture)
                                    + " %  ·  Esc or the button cancels";
                            }));
                        });
                }
                catch (OperationCanceledException)
                {
                    return;   // retired before delivery
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (generation != _analyzeGeneration) return;
                        RetireAnalysisJobCts(cts);
                        RestoreAnalysisButtons();
                        HintText.Text = "Analysis failed: " + ex.Message;
                    }));
                    return;
                }
                if (token.IsCancellationRequested) return;   // retired before delivery
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (generation != _analyzeGeneration) return;   // a newer owner took the screen
                    RetireAnalysisJobCts(cts);
                    RestoreAnalysisButtons();
                    _lastSourceKind = sourceKind;
                    _lastSourceName = sourceName;
                    _lastRecipe = new AnalysisRecipe
                    {
                        Samples = samples,
                        SampleRateHz = fs,
                        FftSize = n,
                        Hop = hop,
                        Window = window,
                        WindowParams = windowParams,
                        RemoveDc = removeDc
                    };
                    Render(pooled, fs, floor);
                }));
            });
        }

        /// <summary>R84: the user's cancel — the job dies, the buttons
        /// return, and the last COMPLETED analysis stands (a cancel
        /// never wipes the screen).</summary>
        private void CancelAnalysisByUser()
        {
            if (_analyzeCts == null) return;
            RetireAnalysisJob();
            RestoreAnalysisButtons();
            HintText.Text = "Cancelled — the last completed analysis stands.";
        }

        /// <summary>R84: retire the in-flight job (a new owner, Esc,
        /// close, live start): every delivery still in flight is stale
        /// now, and the token is cancelled and disposed (the R22
        /// lazy-scan shape).</summary>
        private void RetireAnalysisJob()
        {
            _analyzeGeneration++;
            if (_analyzeCts != null)
            {
                try { _analyzeCts.Cancel(); }
                catch (ObjectDisposedException) { }
                try { _analyzeCts.Dispose(); }
                catch (ObjectDisposedException) { }
                _analyzeCts = null;
            }
        }

        /// <summary>R84: the delivery's own retire — this job still
        /// owns the screen, so only its cts goes (the generation does
        /// not move).</summary>
        private void RetireAnalysisJobCts(CancellationTokenSource cts)
        {
            if (_analyzeCts == cts)
            {
                try { cts.Dispose(); }
                catch (ObjectDisposedException) { }
                _analyzeCts = null;
            }
        }

        /// <summary>R84: the buttons' idle faces (each is its own
        /// cancel arm while a job runs).</summary>
        private void RestoreAnalysisButtons()
        {
            AnalyzeButton.Content = "Analyze";
            ExportButton.Content = "Export…";
        }

        private void Render(PooledStft r, double fs, double floor)
        {
            // R84 (S16-02): THE COPY IS DEAD. The old law rebuilt the
            // whole grid into a fresh double[Bins, FrameCount] (a second
            // 1.6 GB at 100M samples, after Analyze's own 1.6 GB of
            // rows); the worker already built the ONE bounded matrix —
            // the chart takes it whole (its own S10b-01 cell budget
            // pools the payload further, associatively — max of maxes).
            // Heatmap orientation: X = time (columns), Y = frequency
            // (bins). P2-9 rides the result's OWN two numbers — the
            // first drawn cell's left edge and the column width — the
            // same numbers the marker readout inverts (one owner each).
            SpectrogramChart.SetData(r.Z,
                r.CellOffsetSeconds, r.ColumnSeconds /* S-35 per-channel */, 0.0, r.BinWidthHz);
            // R282h: the manual ceiling (empty box = the honest auto: the
            // loudest bin). His faint-line-at-zero mystery was the AUTO
            // ceiling's: with DC present and remove-DC off, the DC bin owns
            // MaxDb and the palette stretches over it (everything else
            // dims); with remove-DC on, the ceiling rides the signal and
            // the low-frequency residue near 0 becomes visible. The box
            // pins the palette so both states read at their own scale.
            double ceiling;
            if (!TryParseCeilingBox(out ceiling))
            {
                ceiling = Math.Ceiling(r.MaxDb);
            }
            ApplyColorRange(floor, Math.Max(ceiling, floor + 20.0));
            // R261: a fresh analysis is a fresh VIEW (auto axes) — but the
            // user's freq band, if any, rides it (clamped to the new fs/2).
            _viewManual = false;
            double bandHi = _freqManual ? Math.Min(_freqMaxHz, fs / 2) : fs / 2;
            double bandLo = _freqManual ? Math.Min(_freqMinHz, bandHi - 1e-6) : 0.0;
            // R91 (S16-03, his V2 report): the ONE time-axis origin —
            // the heatmap's first drawn cell starts AT
            // r.CellOffsetSeconds, so the axis pins
            // [offset, offset + F*hop]; the old [0, F*hop] cut the last
            // (N-hop)/(2fs) of the data off-screen (a full window's
            // half-overlap at small hops).
            PinAxes(r.CellOffsetSeconds, r.CellOffsetSeconds + r.FrameCount * r.HopSeconds,
                bandLo, bandHi);

            var sb = new StringBuilder();
            sb.Append("frames ").Append(r.FrameCount.ToString("N0", CultureInfo.InvariantCulture));
            if (r.Pooled)
            {
                // R84: pooling is NAMED — the TRUE frame count stands,
                // the display columns say themselves (never silent).
                sb.Append(" -> ").Append(r.Columns.ToString("N0", CultureInfo.InvariantCulture))
                  .Append(" columns (max-pool)");
            }
            sb.Append("  |  window ").Append(r.Window).Append(" N = ").Append(r.FftSize.ToString("N0", CultureInfo.InvariantCulture));
            sb.Append(" (").Append(r.WindowSeconds.ToString("F2", CultureInfo.InvariantCulture)).Append(" s)");
            sb.Append("  |  hop ").Append(r.Hop.ToString("N0", CultureInfo.InvariantCulture));
            sb.Append(" = ").Append((100.0 * (r.FftSize - r.Hop) / r.FftSize).ToString("F0", CultureInfo.InvariantCulture)).Append(" % overlap");
            sb.Append("  |  bin ").Append(r.BinWidthHz.ToString("F2", CultureInfo.InvariantCulture)).Append(" Hz");
            sb.Append("  |  duration ").Append((r.FrameCount * r.HopSeconds).ToString("F3", CultureInfo.InvariantCulture)).Append(" s");
            if (r.NonFiniteFrames > 0)
            {
                // R91 (S16-06): a blank band is BROKEN data, never
                // measured quiet — the counter says so.
                sb.Append("  |  ").Append(r.NonFiniteFrames.ToString("N0", CultureInfo.InvariantCulture))
                  .Append(" non-finite frame(s) — hole row(s), never silence");
            }
            sb.Append("  |  colors ").Append(floor.ToString("F0", CultureInfo.InvariantCulture)).Append(" .. ")
              .Append(Math.Max(Math.Ceiling(r.MaxDb), floor + 20.0).ToString("F0", CultureInfo.InvariantCulture)).Append(" dB");
            sb.Append("  |  strongest ").Append(r.MaxDb.ToString("F1", CultureInfo.InvariantCulture)).Append(" dB");
            MeasureText.Text = sb.ToString();
            _lastPooled = r;
            ExportButton.IsEnabled = true;
            ReturnLiveRows(0, _liveRows);
            _liveRows.Clear();   // the static view replaces any frozen live image (readout follows _lastPooled)

            // Stage 5.7: colormap legend + draggable markers with a readout.
            SpectrogramChart.ShowLegend(true);
            if (MarkerCheck.IsChecked == true)
            {
                SpectrogramChart.AddTimeMarker(
                    Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(r.FftSize, r.Hop, r.SampleRateHz)
                    + r.FrameCount * r.HopSeconds / 2.0);   // P2-9: the axis spans [offset, offset + frames*hop]
                SpectrogramChart.AddFreqMarker(fs / 4.0);
            }
            UpdateMarkerReadout();
            UpdateSlice();
        }

        /// <summary>R282h: the manual ceiling parser (empty or unparsable
        /// = auto — never a crash on a half-typed number).</summary>
        private bool TryParseCeilingBox(out double ceiling)
        {
            ceiling = 0.0;
            if (CeilingBox == null) return false;
            string text = (CeilingBox.Text ?? "").Trim();
            if (text.Length == 0) return false;
            double value;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                && !double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value))
            {
                return false;
            }
            // R78 (S16-05): non-finite falls back to AUTO (this parser's
            // own unparsable semantics) — never into SetYRange.
            if (double.IsNaN(value) || double.IsInfinity(value))
            {
                return false;
            }
            ceiling = value;
            return true;
        }

        /// <summary>R282h (his live verdict — the color knobs were frozen
        /// for the whole run): floor and ceiling re-apply the MOMENT the
        /// number parses, live or not.</summary>
        private void OnColorRangeChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (FloorBox == null || SpectrogramChart == null) return;   // during InitializeComponent
            double floor;
            if (!double.TryParse(FloorBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out floor)
                && !double.TryParse(FloorBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out floor))
            {
                return;   // a half-typed number waits honestly
            }
            _liveFloorDb = floor;
            double manualCeil;
            if (TryParseCeilingBox(out manualCeil))
            {
                if (manualCeil < floor + 20.0) manualCeil = floor + 20.0;
                _liveCeilingDb = manualCeil;
                _liveCeilingDb2 = manualCeil;
                _liveCeilingDb3 = manualCeil;
                _liveCeilingSeeded1 = _liveCeilingSeeded2 = _liveCeilingSeeded3 = true;
                ApplyColorRange(floor, manualCeil);
                return;
            }
            // Auto ceiling: preserve each chart's independent ceiling and clamp above floor + 20 dB.
            _liveCeilingDb = Math.Max(_liveCeilingDb, floor + 20.0);
            _liveCeilingDb2 = Math.Max(_liveCeilingDb2, floor + 20.0);
            _liveCeilingDb3 = Math.Max(_liveCeilingDb3, floor + 20.0);
            _colorMin = floor;
            _colorMax = Math.Max(_liveCeilingDb,
                Math.Max((_liveDual || _liveTriple) ? _liveCeilingDb2 : _liveCeilingDb,
                         _liveTriple ? _liveCeilingDb3 : _liveCeilingDb));
            SpectrogramChart.SetColorRange(floor, _liveCeilingDb);
            if ((_liveDual || _liveTriple) && SpectrogramChart2 != null)
                SpectrogramChart2.SetColorRange(floor, _liveCeilingDb2);
            if (_liveTriple && SpectrogramChart3 != null)
                SpectrogramChart3.SetColorRange(floor, _liveCeilingDb3);
        }

        /// <summary>R282h (his remove-DC verdict): the tick turns LIVE —
        /// the running waterfall's very next frame already obeys it. (The
        /// static Analyze path re-reads the tick on every click anyway.)
        /// </summary>
        private void OnRemoveDcChanged(object sender, RoutedEventArgs e)
        {
            if (RemoveDcCheck == null) return;   // during InitializeComponent
            bool removeDc = RemoveDcCheck.IsChecked == true;
            if (_liveStreamer != null)
            {
                _liveStreamer.RemoveDcPerFrame = removeDc;
            }
            if (_liveStreamer2 != null)
            {
                _liveStreamer2.RemoveDcPerFrame = removeDc;
            }
            if (_liveStreamer3 != null)
            {
                _liveStreamer3.RemoveDcPerFrame = removeDc;
            }
        }

        // ==================================================================
        private void SetDualHeatVisibility(bool dual)
        {
            SetHeatVisibility(dual, false);
        }

        private void SetHeatVisibility(bool dual, bool triple)
        {
            bool show2 = dual || triple;
            bool show3 = triple;
            if (HeatRow2 == null || HeatPane2 == null || DualHeatSplitter == null || HeatLabel1 == null) return;
            HeatRow2.Height = show2 ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            HeatRow2.MinHeight = show2 ? 110 : 0;
            HeatPane2.Visibility = show2 ? Visibility.Visible : Visibility.Collapsed;
            DualHeatSplitter.Visibility = show2 ? Visibility.Visible : Visibility.Collapsed;
            HeatLabel1.Visibility = show2 ? Visibility.Visible : Visibility.Collapsed;
            if (HeatRow3 != null)
            {
                HeatRow3.Height = show3 ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
                HeatRow3.MinHeight = show3 ? 110 : 0;
            }
            if (HeatPane3 != null) HeatPane3.Visibility = show3 ? Visibility.Visible : Visibility.Collapsed;
            if (TripleHeatSplitter != null) TripleHeatSplitter.Visibility = show3 ? Visibility.Visible : Visibility.Collapsed;
            if (HeatLabel3 != null) HeatLabel3.Visibility = show3 ? Visibility.Visible : Visibility.Collapsed;
            if (HeatLabel2 != null) HeatLabel2.Visibility = show2 ? Visibility.Visible : Visibility.Collapsed;
            if (show3 && HeatLabel1 != null) HeatLabel1.Visibility = Visibility.Visible;
        }

        private void SetTripleHeatVisibility(bool triple)
        {
            SetHeatVisibility(triple, triple);
            // For triple, also ensure CH2 pane visible
            if (triple)
            {
                if (HeatRow2 != null) HeatRow2.Height = new GridLength(1, GridUnitType.Star);
                if (HeatPane2 != null) HeatPane2.Visibility = Visibility.Visible;
                if (DualHeatSplitter != null) DualHeatSplitter.Visibility = Visibility.Visible;
            }
        }

        private int StreamBitmapRowCap()
        {
            if (_liveTriple) return MaxTripleBitmapRows;
            if (_liveDual) return MaxDualBitmapRows;
            return 512;
        }

        private static int LiveTimerIntervalMs(int hop, double fs, int activeCharts = 1)
        {
            if (fs <= 0.0) return 100;
            double frameMs = hop * 1000.0 / fs;
            int minMs = activeCharts >= 3 ? 45 : (activeCharts == 2 ? 40 : 35);
            int ms = (int)Math.Round(frameMs * 0.5);
            if (ms < minMs) ms = minMs;
            if (ms > 220) ms = 220;
            return ms;
        }

        // Stage 5.7: live waterfall (simulated real-time stream) + markers.
        // ==================================================================
        private void OnLiveToggle(object sender, RoutedEventArgs e)
        {
            if (_liveRunning)
            {
                StopLive();
                return;
            }

            double floor;
            if (!double.TryParse(FloorBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out floor)
                && !double.TryParse(FloorBox.Text, NumberStyles.Float, CultureInfo.CurrentCulture, out floor))
            {
                HintText.Text = "Floor must be a number (dB), e.g. -110.";
                return;
            }
            if (double.IsNaN(floor) || double.IsInfinity(floor))
            {
                HintText.Text = "Floor must be a finite number (dB) — NaN/Infinity are refused.";
                return;
            }

            Enf.OcsFFT.App.Services.ScopeTapRunHeader header =
                Enf.OcsFFT.App.Services.ScopeTapHub.Current;
            _liveChannel = Math.Max(0, LiveChannelCombo.SelectedIndex);
            _liveTriple = Enf.OcsFFT.Core.Channels.ChannelCatalog.AnalogInputCount >=3 && _liveChannel == Enf.OcsFFT.Core.Channels.ChannelCatalog.AnalogInputCount+1;
            _liveDual = !_liveTriple && _liveChannel >= Enf.OcsFFT.Core.Channels.ChannelCatalog.AnalogInputCount;
            int primaryCh = (_liveDual || _liveTriple) ? 0 : _liveChannel;
            int reqChannels = _liveTriple ? 3 : _liveDual ? 2 : (primaryCh + 1);
            if (!header.Running || header.Channels < reqChannels || header.SampleRateHz <= 0)
            {
                if (_liveTriple)
                    HintText.Text = "Triple CH1 + CH2 + CH3 requires all three channels enabled in the running oscilloscope.";
                else if (_liveDual)
                    HintText.Text = "Dual CH1 + CH2 requires both CH1 and CH2 enabled in the running oscilloscope.";
                else
                    HintText.Text = "No live run to tap — start the oscilloscope first (rolling or triggered).";
                return;
            }
            Enf.OcsFFT.Core.Signals.SpectrumEligibilityVerdict eligibility =
                Enf.OcsFFT.Core.Signals.SpectrumEligibility.Evaluate(header.Provenance);
            if (!eligibility.SpectrumAllowed)
            {
                HintText.Text = eligibility.RepresentationName
                    + " — the STFT is barred for this source: " + eligibility.Reason;
                return;
            }
            _liveEligibilityName = eligibility.RepresentationName;
            _liveProvSign = header.Provenance.Signature;
            PlanarStftHeadInfo pHead;
            bool usePlanar = Enf.OcsFFT.App.Services.ScopeTapHub.TryGetPlanarStftHead(header, out pHead)
                && pHead.IsValid;
            _liveHeaderRate = header.SampleRateHz;
            _liveFs = usePlanar ? pHead.SampleRateHz : header.SampleRateHz;
            RetireAnalysisJob();
            int n = SelectedSize();
            int hop = SelectedHop(n);
            bool remDc = RemoveDcCheck != null && RemoveDcCheck.IsChecked == true;
            WindowKind wk = SelectedWindow();
            WindowParams wp = BuildWindowParams();
            _liveStreamer = new StftStreamer(n, hop, wk, _liveFs, wp, remDc);
            _liveStreamer2 = (_liveDual || _liveTriple) ? new StftStreamer(n, hop, wk, _liveFs, wp, remDc) : null;
            _liveStreamer3 = _liveTriple ? new StftStreamer(n, hop, wk, _liveFs, wp, remDc) : null;
            ConfigureLiveRowPools(n / 2 + 1);
            _liveRows.Clear();
            _liveRows2.Clear();
            _liveRows3.Clear();
            _liveFirstFrame = 0;
            _liveFirstFrame2 = 0;
            _liveFirstFrame3 = 0;
            _liveDropped = 0;
            _liveRunId = header.RunId;

            int bufCap = LiveDrainChunkSamples;
            _liveBuffer = new double[bufCap];
            _liveBuffer2 = (_liveDual || _liveTriple) ? new double[bufCap] : null;
            _liveBuffer3 = _liveTriple ? new double[bufCap] : null;

            _liveTap = Enf.OcsFFT.App.Services.ScopeTapHub.SubscribeStftStream();

            long prefillSamples = (long)n + Math.Min(24, Math.Max(4, _liveCapacity / 4)) * (long)hop;
            _livePlanarChannelEpoch = _livePlanarChannelEpoch2 = _livePlanarChannelEpoch3 = null;
            if (usePlanar)
            {
                _liveUsesPlanar = true;
                _livePlanarGeneration = pHead.Generation;
                _livePlanarProcessingRevision = pHead.ProcessingRevision;
                long prefillRaw = PlanarStftTap.RawSpanForOutputSamples(prefillSamples, pHead.RawSamplesPerOutput);
                long startG = pHead.PublishedG > prefillRaw ? (pHead.PublishedG - prefillRaw) : pHead.FirstValidG;
                if (startG < pHead.FirstValidG) startG = pHead.FirstValidG;
                _liveReadPosition = startG;
                _liveGapFed = startG;
                _liveReadPosition2 = (_liveDual || _liveTriple) ? startG : 0;
                _liveGapFed2 = _liveReadPosition2;
                _liveReadPosition3 = _liveTriple ? startG : 0;
                _liveGapFed3 = _liveReadPosition3;
                if (_loggedPlanarStftRunId != header.RunId)
                {
                    _loggedPlanarStftRunId = header.RunId;
                    Log.Info("PlanarStftTap active — Spectrogram/STFT reads directly from PlanarAcquisitionStore.");
                }
            }
            else
            {
                _liveUsesPlanar = false;
                _livePlanarGeneration = 0;
                _livePlanarProcessingRevision = 0;
                long w0 = Enf.OcsFFT.App.Services.ScopeTapHub.Channels[primaryCh].Written;
                _liveReadPosition = w0 > prefillSamples ? (w0 - prefillSamples) : 0;
                _liveGapFed = _liveReadPosition;

                if (_liveDual || _liveTriple)
                {
                    long w1 = Enf.OcsFFT.App.Services.ScopeTapHub.Channels[1].Written;
                    _liveReadPosition2 = w1 > prefillSamples ? (w1 - prefillSamples) : 0;
                    _liveGapFed2 = _liveReadPosition2;
                }
                else
                {
                    _liveReadPosition2 = 0;
                    _liveGapFed2 = 0;
                }
                if (_liveTriple)
                {
                    long w2 = Enf.OcsFFT.App.Services.ScopeTapHub.Channels[2].Written;
                    _liveReadPosition3 = w2 > prefillSamples ? (w2 - prefillSamples) : 0;
                    _liveGapFed3 = _liveReadPosition3;
                }
                else
                {
                    _liveReadPosition3 = 0;
                    _liveGapFed3 = 0;
                }
            }

            int bmpRowCap = StreamBitmapRowCap();
            double manualCeil;
            bool hasManualCeil = TryParseCeilingBox(out manualCeil);
            double initCeil = hasManualCeil ? Math.Max(floor + 20.0, manualCeil) : (floor + 80.0);
            _liveFloorDb = floor;
            _liveCeilingDb = initCeil;
            _liveCeilingDb2 = initCeil;
            _liveCeilingDb3 = initCeil;
            _liveCeilingSeeded1 = hasManualCeil;
            _liveCeilingSeeded2 = hasManualCeil;
            _liveCeilingSeeded3 = hasManualCeil;
            _viewManual = false;
            if (_freqManual)
            {
                _freqMaxHz = Math.Min(_freqMaxHz, _liveFs / 2);
                if (_freqMaxHz <= _freqMinHz) _freqManual = false;
            }
            double liveCellOffset = Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(
                _liveStreamer.FftSize, _liveStreamer.Hop, _liveFs);
            int initialCols = Math.Min(_liveCapacity, 32);

            if (_liveTriple) SetTripleHeatVisibility(true); else SetDualHeatVisibility(_liveDual);
            SpectrogramChart.BeginUpdate();
            try
            {
                SpectrogramChart.BeginStream(_liveCapacity, n / 2 + 1, hop / _liveFs, _liveFs / n, bmpRowCap);
                SpectrogramChart.SetColorRange(floor, _liveCeilingDb);
                SpectrogramChart.ShowLegend(true);
            }
            finally { SpectrogramChart.EndUpdate(); }
            if ((_liveDual || _liveTriple) && SpectrogramChart2 != null)
            {
                SpectrogramChart2.BeginUpdate();
                try
                {
                    SpectrogramChart2.BeginStream(_liveCapacity, n / 2 + 1, hop / _liveFs, _liveFs / n, bmpRowCap);
                    SpectrogramChart2.SetColormap(ColormapStops[_colormapIndex]);
                    SpectrogramChart2.SetColorRange(floor, _liveCeilingDb2);
                    SpectrogramChart2.ShowLegend(true);
                }
                finally { SpectrogramChart2.EndUpdate(); }
            }
            if (_liveTriple && SpectrogramChart3 != null)
            {
                SpectrogramChart3.BeginUpdate();
                try
                {
                    SpectrogramChart3.BeginStream(_liveCapacity, n / 2 + 1, hop / _liveFs, _liveFs / n, bmpRowCap);
                    SpectrogramChart3.SetColormap(ColormapStops[_colormapIndex]);
                    SpectrogramChart3.SetColorRange(floor, _liveCeilingDb3);
                    SpectrogramChart3.ShowLegend(true);
                }
                finally { SpectrogramChart3.EndUpdate(); }
            }
            _colorMin = floor;
            _colorMax = initCeil;
            PinAxes(liveCellOffset, liveCellOffset + initialCols * hop / _liveFs,
                _freqManual ? _freqMinHz : 0.0, _freqManual ? _freqMaxHz : _liveFs / 2);
            if (MarkerCheck.IsChecked == true)
            {
                SpectrogramChart.AddTimeMarker(liveCellOffset);
                SpectrogramChart.AddFreqMarker(_liveFs / 8.0);
                if ((_liveDual || _liveTriple) && SpectrogramChart2 != null)
                {
                    SpectrogramChart2.AddTimeMarker(liveCellOffset);
                    SpectrogramChart2.AddFreqMarker(_liveFs / 8.0);
                }
                if (_liveTriple && SpectrogramChart3 != null)
                {
                    SpectrogramChart3.AddTimeMarker(liveCellOffset);
                    SpectrogramChart3.AddFreqMarker(_liveFs / 8.0);
                }
            }

            AnalyzeButton.IsEnabled = false;
            ExportButton.IsEnabled = false;
            LiveChannelCombo.IsEnabled = false;
            WindowCombo.IsEnabled = false;
            SizeCombo.IsEnabled = false;
            HopCombo.IsEnabled = false;
            LiveButton.Content = "Stop live";

            int chartCount = _liveTriple ? 3 : (_liveDual ? 2 : 1);
            _liveTimer = new System.Windows.Threading.DispatcherTimer(
                System.Windows.Threading.DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(LiveTimerIntervalMs(hop, _liveFs, chartCount))
            };
            _liveTimer.Tick += OnLiveTick;
            System.Threading.Interlocked.Increment(ref _liveSession);
            _liveRunning = true;
            _liveTimer.Start();
            string chTitle = _liveTriple ? "CH1 + CH2 + CH3" : _liveDual ? "CH1 + CH2" : ("CH" + (primaryCh + 1).ToString(CultureInfo.InvariantCulture));
            HintText.Text = "Live waterfall · " + chTitle
                + " · " + (header.Mode ?? "?") + " · " + FormatRate(_liveFs) + "S/s — one frame per "
                + (hop / _liveFs * 1000.0).ToString("F1", CultureInfo.InvariantCulture) + " ms of signal. "
                + (_liveEligibilityName != "RAW"
                    ? "Source: " + _liveEligibilityName + " — a named visualization of the decoded stream, not a raw waveform's spectrum. "
                    : "")
                + "Drag the amber time marker and the cyan frequency marker; the readout follows.";
            UpdateMarkerReadout();
            OnLiveTick(this, EventArgs.Empty);
        }

        private void OnLiveTick(object sender, EventArgs e)
        {
            // E-4: the survival meter rides the VERY TOP — even a tick that
            // returns early (no new data, a busy worker) proves the timer
            // is ALIVE; the gap witness names the starvation class the one
            // time it fires (a gap past 3x the 100 ms ask).
            _liveTickFires++;
            long nowTs = System.Diagnostics.Stopwatch.GetTimestamp();
            if (_liveLastTickTs != 0)
            {
                double gapMs = (nowTs - _liveLastTickTs) * 1000.0
                    / System.Diagnostics.Stopwatch.Frequency;
                if (gapMs > _liveWorstTickMs) _liveWorstTickMs = gapMs;
                if (!_liveStarveLogged && gapMs > 300.0)
                {
                    _liveStarveLogged = true;
                    Core.Log.Warn("STFT live tick starved: " + gapMs.ToString("F0",
                        CultureInfo.InvariantCulture)
                        + " ms between fires (ask 100 ms) — the render queue held the "
                        + "dispatcher; the waterfall blanks while this holds (the B6 class)");
                }
            }
            _liveLastTickTs = nowTs;
            // R257: one tick = whatever is NEW on the tap ring since the
            // last task. Only the new samples feed the streamer (the
            // frames stay continuous); a reader that fell behind is named
            // by the dropped count (never a silent hole — P1-3's blank
            // rows). The Feed runs on a WORKER (the coalescing law: while
            // the worker is busy the tick drops out — the newest data
            // stays in the ring, nothing queues).
            // E-2 (the audit's P0-2/F-05): a NEW RUN — or a mid-run RATE
            // change (SetStreamRate swaps the header without a RunId) —
            // rebuilds the session WHOLE: a fresh streamer at the fresh
            // fs, the rows cleared, the axes re-pinned. The old shape only
            // re-zeroed the cursor, so a half-frame of the old run sewed
            // onto the new one and the axes kept the old fs labels.
            Enf.OcsFFT.App.Services.ScopeTapRunHeader header =
                Enf.OcsFFT.App.Services.ScopeTapHub.Current;
            bool canPlanarNow = header.Running && Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarStftActiveFor(header);
            PlanarStftHeadInfo pHead = default(PlanarStftHeadInfo);
            bool havePlanarHead = canPlanarNow && Enf.OcsFFT.App.Services.ScopeTapHub.TryGetPlanarStftHead(header, out pHead) && pHead.IsValid;
            bool sourceChanged = header.Running && (canPlanarNow != _liveUsesPlanar
                || (_liveUsesPlanar && havePlanarHead && (pHead.Generation != _livePlanarGeneration
                    || pHead.ProcessingRevision != _livePlanarProcessingRevision
                    || pHead.SampleRateHz != _liveFs)));
            int epochPrimaryCh = (_liveDual || _liveTriple) ? 0 : _liveChannel;
            bool conditioningChanged = _liveUsesPlanar && header.Running
                && ((_livePlanarChannelEpoch.HasValue && !Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarStftChannelEpochCurrent(header, epochPrimaryCh, _livePlanarChannelEpoch.Value))
                    || (_livePlanarChannelEpoch2.HasValue && !Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarStftChannelEpochCurrent(header, 1, _livePlanarChannelEpoch2.Value))
                    || (_livePlanarChannelEpoch3.HasValue && !Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarStftChannelEpochCurrent(header, 2, _livePlanarChannelEpoch3.Value)));
            if (header.RunId != _liveRunId || header.SampleRateHz != _liveHeaderRate
                || header.Provenance.Signature != _liveProvSign || sourceChanged || conditioningChanged)   // representation/source/conditioning change is a new session
            {
                RebuildLiveSession(header);
                canPlanarNow = header.Running && Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarStftActiveFor(header);
                havePlanarHead = canPlanarNow && Enf.OcsFFT.App.Services.ScopeTapHub.TryGetPlanarStftHead(header, out pHead) && pHead.IsValid;
            }
            if (!header.Running && _liveUsesPlanar) return;
            if (_liveBusy) return;
            int primaryCh = (_liveDual || _liveTriple) ? 0 : _liveChannel;
            StftStreamer streamer = _liveStreamer;
            StftStreamer streamer2 = (_liveDual || _liveTriple) ? _liveStreamer2 : null;
            StftStreamer streamer3 = _liveTriple ? _liveStreamer3 : null;
            double[] buffer = _liveBuffer;
            double[] buffer2 = (_liveDual || _liveTriple) ? _liveBuffer2 : null;
            double[] buffer3 = _liveTriple ? _liveBuffer3 : null;
            if (streamer == null || buffer == null || buffer.Length == 0) return;

            bool usePlanarTick = _liveUsesPlanar;
            Enf.OcsFFT.App.Services.ScopeTapChannel ring = usePlanarTick
                ? null
                : Enf.OcsFFT.App.Services.ScopeTapHub.Channels[primaryCh];
            Enf.OcsFFT.App.Services.ScopeTapChannel ring2 = (!usePlanarTick && (_liveDual || _liveTriple))
                ? Enf.OcsFFT.App.Services.ScopeTapHub.Channels[1]
                : null;
            Enf.OcsFFT.App.Services.ScopeTapChannel ring3 = (!usePlanarTick && _liveTriple)
                ? Enf.OcsFFT.App.Services.ScopeTapHub.Channels[2]
                : null;

            bool needCh1;
            bool needCh2;
            bool needCh3;
            if (usePlanarTick)
            {
                if (!havePlanarHead) return;
                needCh1 = pHead.PublishedG - _liveReadPosition > 0;
                needCh2 = (_liveDual || _liveTriple) && streamer2 != null && buffer2 != null
                    && (pHead.PublishedG - _liveReadPosition2 > 0);
                needCh3 = _liveTriple && streamer3 != null && buffer3 != null
                    && (pHead.PublishedG - _liveReadPosition3 > 0);
                if (!needCh1 && !needCh2 && !needCh3)
                {
                    if (_liveRows.Count == 0 && streamer.FftSize > 0)
                    {
                        long avail = Math.Max(0L, pHead.PublishedG - pHead.FirstValidG);
                        long have = Math.Min(avail / pHead.RawSamplesPerOutput, streamer.FftSize);
                        if (have > 0 && have < streamer.FftSize)
                        {
                            HintText.Text = "Warming up first STFT window: "
                                + have.ToString("N0", CultureInfo.InvariantCulture) + " / "
                                + streamer.FftSize.ToString("N0", CultureInfo.InvariantCulture) + " samples…";
                        }
                    }
                    return;
                }
            }
            else
            {
                needCh1 = ring.Written - _liveReadPosition > 0;
                needCh2 = (_liveDual || _liveTriple) && ring2 != null && streamer2 != null && buffer2 != null
                    && (ring2.Written - _liveReadPosition2 > 0);
                needCh3 = _liveTriple && ring3 != null && streamer3 != null && buffer3 != null
                    && (ring3.Written - _liveReadPosition3 > 0);
                if (!needCh1 && !needCh2 && !needCh3)
                {
                    if (_liveRows.Count == 0 && streamer.FftSize > 0)
                    {
                        long have = Math.Min(ring.Written, streamer.FftSize);
                        if (have > 0 && have < streamer.FftSize)
                        {
                            HintText.Text = "Warming up first STFT window: "
                                + have.ToString("N0", CultureInfo.InvariantCulture) + " / "
                                + streamer.FftSize.ToString("N0", CultureInfo.InvariantCulture) + " samples…";
                        }
                    }
                    return;
                }
            }
            long cursor = _liveReadPosition;
            long gapFed = _liveGapFed;
            long cursor2 = _liveReadPosition2;
            long gapFed2 = _liveGapFed2;
            long cursor3 = _liveReadPosition3;
            long gapFed3 = _liveGapFed3;
            PlanarStftChannelEpoch? channelEpoch = _livePlanarChannelEpoch;
            PlanarStftChannelEpoch? channelEpoch2 = _livePlanarChannelEpoch2;
            PlanarStftChannelEpoch? channelEpoch3 = _livePlanarChannelEpoch3;
            int session = _liveSession;
            double liveFsSnap = _liveFs;
            long expectedPlanarGen = _livePlanarGeneration;
            long expectedPlanarProcessing = _livePlanarProcessingRevision;
            long planarRawPerOutput = havePlanarHead ? pHead.RawSamplesPerOutput : 1L;
            long planarTargetG = havePlanarHead ? pHead.PublishedG : -1L;
            Enf.OcsFFT.App.Services.ScopeTapRunHeader expectedHeader = header;
            _liveBusy = true;
            System.Threading.Tasks.Task.Run(delegate
            {
                long droppedTotal = 0;
                int budgetLeft = _liveCapacity;
                bool planarRateChanged = false;
                bool planarConditioningChanged = false;
                bool feedFault = false;
                var ch1Batches = new System.Collections.Generic.List<LiveRowBatch>();
                var ch2Batches = new System.Collections.Generic.List<LiveRowBatch>();
                var ch3Batches = new System.Collections.Generic.List<LiveRowBatch>();
                try
                {
                    if (usePlanarTick)
                    {
                        if (needCh1)
                        {
                            DrainPlanarChannelToStft(expectedHeader, primaryCh, 0, liveFsSnap, expectedPlanarGen,
                                planarTargetG, expectedPlanarProcessing, planarRawPerOutput, streamer, buffer, session, ref cursor, ref budgetLeft,
                                ref droppedTotal, true, ref planarRateChanged, ref planarConditioningChanged, ref channelEpoch, ch1Batches);
                            gapFed = cursor;
                        }
                        if (needCh2 && streamer2 != null && buffer2 != null)
                        {
                            int budgetLeft2 = _liveCapacity;
                            DrainPlanarChannelToStft(expectedHeader, 1, 1, liveFsSnap, expectedPlanarGen,
                                planarTargetG, expectedPlanarProcessing, planarRawPerOutput, streamer2, buffer2, session, ref cursor2, ref budgetLeft2,
                                ref droppedTotal, false, ref planarRateChanged, ref planarConditioningChanged, ref channelEpoch2, ch2Batches);
                            gapFed2 = cursor2;
                        }
                        if (needCh3 && streamer3 != null && buffer3 != null)
                        {
                            int budgetLeft3 = _liveCapacity;
                            DrainPlanarChannelToStft(expectedHeader, 2, 2, liveFsSnap, expectedPlanarGen,
                                planarTargetG, expectedPlanarProcessing, planarRawPerOutput, streamer3, buffer3, session, ref cursor3, ref budgetLeft3,
                                ref droppedTotal, false, ref planarRateChanged, ref planarConditioningChanged, ref channelEpoch3, ch3Batches);
                            gapFed3 = cursor3;
                        }
                        return;
                    }
                    if (needCh1)
                    {
                        DrainRingChannelToStft(ring, streamer, buffer, session, 0, true,
                            ref cursor, ref gapFed, ref droppedTotal, ch1Batches);
                    }

                    if (needCh2 && ring2 != null && streamer2 != null && buffer2 != null)
                    {
                        DrainRingChannelToStft(ring2, streamer2, buffer2, session, 1, false,
                            ref cursor2, ref gapFed2, ref droppedTotal, ch2Batches);
                    }

                    if (needCh3 && ring3 != null && streamer3 != null && buffer3 != null)
                    {
                        DrainRingChannelToStft(ring3, streamer3, buffer3, session, 2, false,
                            ref cursor3, ref gapFed3, ref droppedTotal, ch3Batches);
                    }
                }
                catch (Exception ex)
                {
                    // A feed or a sink can fail after advancing a streamer or
                    // delivering rows. Nothing in this batch can be committed
                    // and the streamer must not be retried from the old cursor.
                    feedFault = true;
                    Log.Error("STFT live feed fault (session " + session.ToString(CultureInfo.InvariantCulture) + ")", ex);
                }
                finally
                {
                    long finalCursor = cursor;
                    long finalGapFed = gapFed;
                    long finalCursor2 = cursor2;
                    long finalGapFed2 = gapFed2;
                    long finalCursor3 = cursor3;
                    long finalGapFed3 = gapFed3;
                    long finalDropped = droppedTotal;
                    bool rateTrigger = planarRateChanged;
                    bool conditioningTrigger = planarConditioningChanged;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        // A setting can change after a read or between channel
                        // drains. Do not publish a mixed/stale processing epoch.
                        PlanarStftHeadInfo commitHead;
                        bool planarEpochStale = usePlanarTick
                            && (conditioningTrigger
                                || !Enf.OcsFFT.App.Services.ScopeTapHub.TryGetPlanarStftHead(expectedHeader, out commitHead)
                                || !commitHead.IsValid || commitHead.Generation != expectedPlanarGen
                                || commitHead.ProcessingRevision != expectedPlanarProcessing
                                || (channelEpoch.HasValue && !Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarStftChannelEpochCurrent(expectedHeader, primaryCh, channelEpoch.Value))
                                || (channelEpoch2.HasValue && !Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarStftChannelEpochCurrent(expectedHeader, 1, channelEpoch2.Value))
                                || (channelEpoch3.HasValue && !Enf.OcsFFT.App.Services.ScopeTapHub.IsPlanarStftChannelEpochCurrent(expectedHeader, 2, channelEpoch3.Value)));
                        if (session == _liveSession && _liveRunning && !planarEpochStale && !feedFault)
                        {
                            _liveReadPosition = finalCursor;
                            _liveGapFed = finalGapFed;
                            _liveReadPosition2 = finalCursor2;
                            _liveGapFed2 = finalGapFed2;
                            _liveReadPosition3 = finalCursor3;
                            _liveGapFed3 = finalGapFed3;
                            _livePlanarChannelEpoch = channelEpoch;
                            _livePlanarChannelEpoch2 = channelEpoch2;
                            _livePlanarChannelEpoch3 = channelEpoch3;
                            if (finalDropped > 0) _liveDropped += finalDropped;
                            AppendLiveBatchesSynchronized(ch1Batches, ch2Batches, ch3Batches);
                        }
                        else
                        {
                            ReturnLiveBatches(0, ch1Batches);
                            ReturnLiveBatches(1, ch2Batches);
                            ReturnLiveBatches(2, ch3Batches);
                        }
                        _liveBusy = false;
                        if ((rateTrigger || planarEpochStale || feedFault) && session == _liveSession && _liveRunning)
                        {
                            var latestHdr = Enf.OcsFFT.App.Services.ScopeTapHub.Current;
                            if (latestHdr.Running) RebuildLiveSession(latestHdr);
                            else if (feedFault) StopLive();
                        }
                    }));
                }
            });
        }

        private void DrainRingChannelToStft(
            Enf.OcsFFT.App.Services.ScopeTapChannel ring,
            StftStreamer streamer,
            double[] buffer,
            int session,
            int chartIdx,
            bool countDrops,
            ref long cursor,
            ref long gapFed,
            ref long droppedTotal,
            System.Collections.Generic.List<LiveRowBatch> outBatches)
        {
            long tailWindow = (long)streamer.FftSize + (long)_liveCapacity * streamer.Hop;
            while (true)
            {
                if (session != _liveSession) return;
                long skipped, gapAt, gapMissing;
                int got = ring.ReadNew(cursor, gapFed, buffer, out skipped, out gapAt, out gapMissing);
                if (skipped > 0)
                {
                    cursor += skipped;
                    gapFed = cursor;
                    if (countDrops) droppedTotal += skipped;
                    if (ring.Written - cursor > tailWindow)
                        streamer.SkipGap(skipped);
                    else
                        CollectLiveHole(chartIdx, streamer, skipped, _liveCapacity, outBatches);
                }
                if (got > 0)
                {
                    cursor += got;
                    long remaining = ring.Written - cursor;
                    if (remaining > tailWindow)
                    {
                        FeedStreamerFastForward(streamer, buffer, got, chartIdx);
                    }
                    else
                    {
                        double frameMax;
                        System.Collections.Generic.List<double[]> rows = FeedStreamerPooled(
                            streamer, buffer, got, _liveCapacity, chartIdx, out frameMax);
                        if (rows.Count > 0)
                        {
                            long feedStart = streamer.FramesEmitted - rows.Count;
                            outBatches.Add(new LiveRowBatch(rows, feedStart, false, frameMax));
                        }
                    }
                }
                if (gapMissing > 0)
                {
                    gapFed = gapAt;
                    if (ring.Written - gapAt > tailWindow)
                        streamer.SkipGap(gapMissing);
                    else
                        CollectLiveHole(chartIdx, streamer, gapMissing, _liveCapacity, outBatches);
                }
                if (got <= 0 && gapMissing <= 0 && skipped <= 0) break;
                if (ring.Written - cursor <= 0) break;
            }
            TrimOutBatchesToCapacity(chartIdx, outBatches, _liveCapacity);
        }

        private void DrainPlanarChannelToStft(
            Enf.OcsFFT.App.Services.ScopeTapRunHeader expectedHeader,
            int scopeCh,
            int chartIdx,
            double expectedFs,
            long expectedGen,
            long maxEndExclusiveG,
            long expectedProcessingRevision,
            long rawPerOutput,
            StftStreamer streamer,
            double[] buffer,
            int session,
            ref long cursor,
            ref int budgetLeft,
            ref long droppedTotal,
            bool countDrops,
            ref bool rateChanged,
            ref bool conditioningChanged,
            ref PlanarStftChannelEpoch? channelEpoch,
            System.Collections.Generic.List<LiveRowBatch> outBatches)
        {
            long tailWindow = (long)streamer.FftSize + (long)_liveCapacity * streamer.Hop;
            long tailWindowRaw = PlanarStftTap.RawSpanForOutputSamples(tailWindow, rawPerOutput);
            while (true)
            {
                if (session != _liveSession) return;
                if (maxEndExclusiveG >= 0L && cursor >= maxEndExclusiveG) break;
                PlanarStftReadResult r;
                if (!Enf.OcsFFT.App.Services.ScopeTapHub.TryReadNewPlanarStftAtEnd(
                        expectedHeader, scopeCh, cursor, maxEndExclusiveG, expectedFs, expectedGen,
                        expectedProcessingRevision, channelEpoch, buffer, out r))
                {
                    if (r.RateMismatch || r.ProcessingMismatch) rateChanged = true;
                    if (r.ConditioningMismatch) conditioningChanged = true;
                    break;
                }
                if (r.Copied > 0)
                {
                    if (!r.HasChannelEpoch || (channelEpoch.HasValue && !channelEpoch.Value.Equals(r.ChannelEpoch)))
                    {
                        conditioningChanged = true;
                        break;
                    }
                    channelEpoch = r.ChannelEpoch;
                }
                if (r.RateMismatch)
                {
                    rateChanged = true;
                    break;
                }
                long previousCursor = cursor;
                if (r.SkippedFromOldest > 0)
                {
                    // cursor is raw G; SkippedFromOldest is an output-grid
                    // count. The tap reports the actual post-eviction raw
                    // position separately, including for empty reads.
                    cursor = r.ReadStartG;
                    if (countDrops) droppedTotal += r.SkippedFromOldest;
                    long remAfterSkip = maxEndExclusiveG >= 0L ? (maxEndExclusiveG - cursor) : 0L;
                    if (remAfterSkip > tailWindowRaw)
                        streamer.SkipGap(r.SkippedFromOldest);
                    else
                        CollectLiveHole(chartIdx, streamer, r.SkippedFromOldest, _liveCapacity, outBatches);
                }
                if (r.Copied > 0)
                {
                    long remaining = maxEndExclusiveG >= 0L ? (maxEndExclusiveG - r.NextG) : 0L;
                    if (remaining > tailWindowRaw)
                    {
                        FeedStreamerFastForward(streamer, buffer, r.Copied, chartIdx);
                    }
                    else
                    {
                        double frameMax;
                        System.Collections.Generic.List<double[]> rows = FeedStreamerPooled(
                            streamer, buffer, r.Copied, _liveCapacity, chartIdx, out frameMax);
                        if (rows.Count > 0)
                        {
                            long feedStart = streamer.FramesEmitted - rows.Count;
                            outBatches.Add(new LiveRowBatch(rows, feedStart, false, frameMax));
                        }
                    }
                }
                if (r.GapMissing > 0)
                {
                    long remAfterGap = maxEndExclusiveG >= 0L ? (maxEndExclusiveG - r.NextG) : 0L;
                    if (remAfterGap > tailWindowRaw)
                        streamer.SkipGap(r.GapMissing);
                    else
                        CollectLiveHole(chartIdx, streamer, r.GapMissing, _liveCapacity, outBatches);
                }
                cursor = r.NextG;
                if (r.RateBoundaryReached)
                {
                    // All preceding data/gaps were fed at the old rate.
                    // Never carry that STFT state into the new epoch.
                    rateChanged = true;
                    break;
                }
                if (r.Copied <= 0 && r.GapMissing <= 0 && r.SkippedFromOldest <= 0
                    && cursor <= previousCursor) break;
                if (maxEndExclusiveG >= 0L && cursor >= maxEndExclusiveG) break;
                PlanarStftHeadInfo headNow;
                if (!Enf.OcsFFT.App.Services.ScopeTapHub.TryGetPlanarStftHead(expectedHeader, out headNow)
                    || !headNow.IsValid || headNow.Generation != expectedGen
                    || headNow.ProcessingRevision != expectedProcessingRevision
                    || (headNow.PublishedG - cursor) <= 0)
                {
                    break;
                }
            }
            budgetLeft = 0;
            TrimOutBatchesToCapacity(chartIdx, outBatches, _liveCapacity);
        }

        private void FeedStreamerFastForward(StftStreamer streamer, double[] samples, int count, int chartIdx)
        {
            if (streamer == null || samples == null || count <= 0) return;
            int bins = streamer.Bins;
            double[] workRow = (chartIdx >= 0 && chartIdx < _liveWorkRows.Length) ? _liveWorkRows[chartIdx] : null;
            if (workRow == null || workRow.Length != bins)
            {
                workRow = new double[bins];
                if (chartIdx >= 0 && chartIdx < _liveWorkRows.Length) _liveWorkRows[chartIdx] = workRow;
            }
            streamer.FeedFrames(samples, 0, count, 0, workRow, NoOpFrameSink);
        }

        private static void NoOpFrameSink(double[] row, long frameIdx) { }

        private void TrimOutBatchesToCapacity(int chartIdx,
            System.Collections.Generic.List<LiveRowBatch> batches, int cap)
        {
            if (batches == null || batches.Count == 0 || cap <= 0) return;
            int total = 0;
            for (int i = 0; i < batches.Count; i++)
            {
                if (batches[i].ClearFirst)
                {
                    // Earlier batches before a ClearFirst are superseded completely.
                    for (int k = 0; k < i; k++)
                        ReturnLiveRows(chartIdx, batches[k].Rows);
                    batches.RemoveRange(0, i);
                    i = 0;
                    total = 0;
                }
                if (batches[i].Rows != null) total += batches[i].Rows.Count;
            }
            if (total <= cap) return;
            int excess = total - cap;
            bool forceClearFirst = false;
            while (batches.Count > 0 && excess > 0)
            {
                LiveRowBatch first = batches[0];
                if (first.ClearFirst) forceClearFirst = true;
                int count = first.Rows != null ? first.Rows.Count : 0;
                if (count <= excess)
                {
                    ReturnLiveRows(chartIdx, first.Rows);
                    batches.RemoveAt(0);
                    excess -= count;
                }
                else
                {
                    for (int r = 0; r < excess; r++)
                        ReturnLiveRow(chartIdx, first.Rows[r]);
                    first.Rows.RemoveRange(0, excess);
                    batches[0] = new LiveRowBatch(first.Rows, first.StartFrame + excess,
                        first.ClearFirst || forceClearFirst, first.FrameMax);
                    excess = 0;
                }
            }
            if (forceClearFirst && batches.Count > 0 && !batches[0].ClearFirst)
            {
                LiveRowBatch head = batches[0];
                batches[0] = new LiveRowBatch(head.Rows, head.StartFrame, true, head.FrameMax);
            }
        }

        private void CollectLiveHole(int chartIdx, StftStreamer streamer, long skipped, int maxCap,
            System.Collections.Generic.List<LiveRowBatch> outBatches)
        {
            long blankFrames = streamer.SkipGap(skipped);
            if (blankFrames <= 0) return;
            int bins = streamer.Bins;
            bool clearFirst = maxCap > 0 && blankFrames >= maxCap;
            // When the hole spans >= full capacity, a single pooled blank marker
            // keeps cross-channel frame timing aligned without allocating a
            // screenful of NaN rows that will immediately be trimmed/overwritten.
            int matCount = clearFirst ? 1 : (int)blankFrames;
            var blanks = new System.Collections.Generic.List<double[]>(matCount);
            for (int i = 0; i < matCount; i++)
                blanks.Add(RentBlankRow(chartIdx, bins));
            long batchStart = streamer.FramesEmitted - matCount;
            outBatches.Add(new LiveRowBatch(blanks, batchStart, clearFirst, double.NegativeInfinity));
        }

        private void ReturnLiveBatches(int chartIdx, System.Collections.Generic.List<LiveRowBatch> batches)
        {
            if (batches == null) return;
            for (int i = 0; i < batches.Count; i++)
                ReturnLiveRows(chartIdx, batches[i].Rows);
        }

        private void ConfigureLiveRowPools(int bins)
        {
            for (int ch = 0; ch < _liveRowPools.Length; ch++)
            {
                int prev = System.Threading.Volatile.Read(ref _livePoolBins[ch]);
                if (prev != bins)
                {
                    System.Threading.Volatile.Write(ref _livePoolBins[ch], bins);
                    double[] discarded;
                    while (_liveRowPools[ch].TryDequeue(out discarded)) { }
                    _liveWorkRows[ch] = new double[bins];
                }
                else if (_liveWorkRows[ch] == null || _liveWorkRows[ch].Length != bins)
                {
                    _liveWorkRows[ch] = new double[bins];
                }
            }
        }

        private double[] RentLiveRow(int chartIdx, int bins)
        {
            if (chartIdx >= 0 && chartIdx < _liveRowPools.Length
                && System.Threading.Volatile.Read(ref _livePoolBins[chartIdx]) == bins)
            {
                double[] pooled;
                while (_liveRowPools[chartIdx].TryDequeue(out pooled))
                {
                    if (pooled != null && pooled.Length == bins)
                    {
                        System.Threading.Interlocked.Increment(ref _liveRowPoolHits);
                        return pooled;
                    }
                }
            }
            System.Threading.Interlocked.Increment(ref _liveRowPoolAllocs);
            return new double[bins];
        }

        private void ReturnLiveRow(int chartIdx, double[] row)
        {
            if (row == null || chartIdx < 0 || chartIdx >= _liveRowPools.Length) return;
            int bins = System.Threading.Volatile.Read(ref _livePoolBins[chartIdx]);
            if (bins <= 0 || row.Length != bins) return;
            int maxPool = Math.Max(_liveCapacity + 128, 512);
            if (_liveRowPools[chartIdx].Count < maxPool)
            {
                _liveRowPools[chartIdx].Enqueue(row);
            }
        }

        private void ReturnLiveRows(int chartIdx, System.Collections.Generic.List<double[]> rows)
        {
            if (rows == null || rows.Count == 0) return;
            for (int i = 0; i < rows.Count; i++)
            {
                ReturnLiveRow(chartIdx, rows[i]);
            }
        }

        private System.Collections.Generic.List<double[]> FeedStreamerPooled(
            StftStreamer streamer, double[] samples, int count, int budgetLeft, int chartIdx, out double frameMax)
        {
            int bins = streamer.Bins;
            double[] workRow = (chartIdx >= 0 && chartIdx < _liveWorkRows.Length) ? _liveWorkRows[chartIdx] : null;
            if (workRow == null || workRow.Length != bins)
            {
                workRow = new double[bins];
                if (chartIdx >= 0 && chartIdx < _liveWorkRows.Length) _liveWorkRows[chartIdx] = workRow;
            }
            var rows = new System.Collections.Generic.List<double[]>(Math.Min(Math.Max(16, budgetLeft), 256));
            double maxDb = double.NegativeInfinity;
            try
            {
                streamer.FeedFrames(samples, 0, count, budgetLeft, workRow, delegate(double[] row, long frameIdx)
                {
                    double[] dest = RentLiveRow(chartIdx, bins);
                    try
                    {
                        Buffer.BlockCopy(row, 0, dest, 0, bins * sizeof(double));
                        for (int k = 0; k < bins; k++)
                        {
                            double v = dest[k];
                            if (v > maxDb) maxDb = v;
                        }
                        rows.Add(dest);
                    }
                    catch { ReturnLiveRow(chartIdx, dest); throw; }
                });
            }
            catch
            {
                ReturnLiveRows(chartIdx, rows);
                throw;
            }
            frameMax = maxDb;
            return rows;
        }

        /// <summary>E-2: one delivery unit — the rows, the GLOBAL frame
        /// index they start at (a hole makes the index jump, so the first
        /// frame can no longer be derived from the count alone), whether
        /// a capped monster hole forces a fresh segment, and the batch's
        /// own loudest bin (the ceiling law; NaN-safe).</summary>
        private sealed class LiveRowBatch
        {
            public readonly List<double[]> Rows;
            public readonly long StartFrame;
            public readonly bool ClearFirst;
            public readonly double FrameMax;

            public LiveRowBatch(List<double[]> rows, long startFrame,
                bool clearFirst, double frameMax)
            {
                Rows = rows;
                StartFrame = startFrame;
                ClearFirst = clearFirst;
                FrameMax = frameMax;
            }
        }

        /// <summary>E-2 (the audit's P0-2/F-05): a new run — or a mid-run
        /// rate change — is a NEW SESSION: a fresh streamer at the fresh
        /// fs (the same frozen grid — N/hop/window cannot change
        /// mid-live), the rows cleared, the axes and the palette
        /// re-pinned, the cursor re-zeroed to the ring's now. The session
        /// bump (F-07) retires any task still in flight from the old run
        /// — its rows and its cursor never land.</summary>
        private void RebuildLiveSession(
            Enf.OcsFFT.App.Services.ScopeTapRunHeader header)
        {
            System.Threading.Interlocked.Increment(ref _liveSession);
            _liveRunId = header.RunId;
            PlanarStftHeadInfo pHead = default(PlanarStftHeadInfo);
            bool usePlanar = header.Running
                && Enf.OcsFFT.App.Services.ScopeTapHub.TryGetPlanarStftHead(header, out pHead)
                && pHead.IsValid;
            _liveHeaderRate = header.SampleRateHz;
            _liveFs = (usePlanar && pHead.SampleRateHz > 0.0) ? pHead.SampleRateHz : header.SampleRateHz;
            _liveProvSign = header.Provenance.Signature;
            _liveEligibilityName = Enf.OcsFFT.Core.Signals.SpectrumEligibility
                .Evaluate(header.Provenance).RepresentationName;
            int n = SelectedSize();
            int hop = SelectedHop(n);
            bool remDc = RemoveDcCheck != null && RemoveDcCheck.IsChecked == true;
            WindowKind wk = SelectedWindow();
            WindowParams wp = BuildWindowParams();
            int primaryCh = (_liveDual || _liveTriple) ? 0 : _liveChannel;
            _liveTriple = Enf.OcsFFT.Core.Channels.ChannelCatalog.AnalogInputCount >=3 && _liveChannel == Enf.OcsFFT.Core.Channels.ChannelCatalog.AnalogInputCount+1 && header.Channels >= 3;
            _liveDual = !_liveTriple && _liveChannel >= Enf.OcsFFT.Core.Channels.ChannelCatalog.AnalogInputCount && header.Channels >= 2;
            if (_liveTriple) SetTripleHeatVisibility(true); else SetDualHeatVisibility(_liveDual);

            _liveStreamer = new StftStreamer(n, hop, wk, _liveFs, wp, remDc);
            _liveStreamer2 = (_liveDual || _liveTriple) ? new StftStreamer(n, hop, wk, _liveFs, wp, remDc) : null;
            _liveStreamer3 = _liveTriple ? new StftStreamer(n, hop, wk, _liveFs, wp, remDc) : null;
            ConfigureLiveRowPools(n / 2 + 1);
            _liveRows.Clear();
            _liveRows2.Clear();
            _liveRows3.Clear();
            _liveFirstFrame = 0;
            _liveFirstFrame2 = 0;
            _liveFirstFrame3 = 0;
            _liveDropped = 0;
            int bufCap = LiveDrainChunkSamples;
            if (_liveBuffer == null || _liveBuffer.Length != bufCap) _liveBuffer = new double[bufCap];
            if (_liveDual || _liveTriple)
            {
                if (_liveBuffer2 == null || _liveBuffer2.Length != bufCap) _liveBuffer2 = new double[bufCap];
            }
            else
            {
                _liveBuffer2 = null;
            }
            if (_liveTriple)
            {
                if (_liveBuffer3 == null || _liveBuffer3.Length != bufCap) _liveBuffer3 = new double[bufCap];
            }
            else
            {
                _liveBuffer3 = null;
            }
            _livePlanarChannelEpoch = _livePlanarChannelEpoch2 = _livePlanarChannelEpoch3 = null;
            if (usePlanar)
            {
                _liveUsesPlanar = true;
                _livePlanarGeneration = pHead.Generation;
                _livePlanarProcessingRevision = pHead.ProcessingRevision;
                _liveReadPosition = pHead.PublishedG;
                _liveGapFed = pHead.PublishedG;
                _liveReadPosition2 = (_liveDual || _liveTriple) ? pHead.PublishedG : 0;
                _liveGapFed2 = _liveReadPosition2;
                _liveReadPosition3 = _liveTriple ? pHead.PublishedG : 0;
                _liveGapFed3 = _liveReadPosition3;
                if (_loggedPlanarStftRunId != header.RunId)
                {
                    _loggedPlanarStftRunId = header.RunId;
                    Log.Info("PlanarStftTap active — Spectrogram/STFT reads directly from PlanarAcquisitionStore.");
                }
            }
            else
            {
                _liveUsesPlanar = false;
                _livePlanarGeneration = 0;
                _livePlanarProcessingRevision = 0;
                _liveReadPosition = Enf.OcsFFT.App.Services.ScopeTapHub.Channels[primaryCh].Written;
                _liveGapFed = _liveReadPosition;
                if (_liveDual || _liveTriple)
                {
                    _liveReadPosition2 = Enf.OcsFFT.App.Services.ScopeTapHub.Channels[1].Written;
                    _liveGapFed2 = _liveReadPosition2;
                }
                if (_liveTriple)
                {
                    _liveReadPosition3 = Enf.OcsFFT.App.Services.ScopeTapHub.Channels[2].Written;
                    _liveGapFed3 = _liveReadPosition3;
                }
            }
            int bmpRowCap = StreamBitmapRowCap();
            double manualCeil;
            bool hasManualCeil = TryParseCeilingBox(out manualCeil);
            double initCeil = hasManualCeil ? Math.Max(_liveFloorDb + 20.0, manualCeil) : (_liveFloorDb + 80.0);
            _liveCeilingDb = initCeil;
            _liveCeilingDb2 = initCeil;
            _liveCeilingDb3 = initCeil;
            _liveCeilingSeeded1 = hasManualCeil;
            _liveCeilingSeeded2 = hasManualCeil;
            _liveCeilingSeeded3 = hasManualCeil;
            _colorMin = _liveFloorDb;
            _colorMax = initCeil;
            _viewManual = false;
            if (_freqManual)
            {
                _freqMaxHz = Math.Min(_freqMaxHz, _liveFs / 2);
                if (_freqMaxHz <= _freqMinHz) _freqManual = false;
            }
            double rebuildOff = Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(
                _liveStreamer.FftSize, hop, _liveFs);
            int initialCols = Math.Min(_liveCapacity, 32);

            SpectrogramChart.BeginUpdate();
            try
            {
                SpectrogramChart.BeginStream(_liveCapacity, n / 2 + 1, hop / _liveFs, _liveFs / n, bmpRowCap);
                SpectrogramChart.SetColorRange(_liveFloorDb, _liveCeilingDb);
            }
            finally { SpectrogramChart.EndUpdate(); }
            if ((_liveDual || _liveTriple) && SpectrogramChart2 != null)
            {
                SpectrogramChart2.BeginUpdate();
                try
                {
                    SpectrogramChart2.BeginStream(_liveCapacity, n / 2 + 1, hop / _liveFs, _liveFs / n, bmpRowCap);
                    SpectrogramChart2.SetColormap(ColormapStops[_colormapIndex]);
                    SpectrogramChart2.SetColorRange(_liveFloorDb, _liveCeilingDb2);
                }
                finally { SpectrogramChart2.EndUpdate(); }
            }
            if (_liveTriple && SpectrogramChart3 != null)
            {
                SpectrogramChart3.BeginUpdate();
                try
                {
                    SpectrogramChart3.BeginStream(_liveCapacity, n / 2 + 1, hop / _liveFs, _liveFs / n, bmpRowCap);
                    SpectrogramChart3.SetColormap(ColormapStops[_colormapIndex]);
                    SpectrogramChart3.SetColorRange(_liveFloorDb, _liveCeilingDb3);
                }
                finally { SpectrogramChart3.EndUpdate(); }
            }
            PinAxes(rebuildOff, rebuildOff + initialCols * hop / _liveFs,
                _freqManual ? _freqMinHz : 0.0, _freqManual ? _freqMaxHz : _liveFs / 2);
            int chartCount = _liveTriple ? 3 : (_liveDual ? 2 : 1);
            if (_liveTimer != null)
                _liveTimer.Interval = TimeSpan.FromMilliseconds(LiveTimerIntervalMs(hop, _liveFs, chartCount));
            string chTitle = _liveTriple ? "CH1 + CH2 + CH3" : _liveDual ? "CH1 + CH2" : ("CH" + (primaryCh + 1).ToString(CultureInfo.InvariantCulture));
            HintText.Text = "Live waterfall — new run (" + chTitle
                + " · " + (header.Mode ?? "?") + " · " + FormatRate(_liveFs)
                + "S/s) — the view restarted with the run.";
        }

        private static double MaxBatchDb(System.Collections.Generic.List<LiveRowBatch> batches, out bool hasRows)
        {
            hasRows = false;
            double maxDb = double.NegativeInfinity;
            if (batches == null) return maxDb;
            for (int i = 0; i < batches.Count; i++)
            {
                if (batches[i].FrameMax > maxDb) maxDb = batches[i].FrameMax;
                if (batches[i].Rows != null && batches[i].Rows.Count > 0) hasRows = true;
            }
            return maxDb;
        }

        private void UpdateChannelAutoCeiling(
            double batchMaxDb,
            bool manualMode,
            double manualCeil,
            ref double ceilingField,
            ref bool seededField,
            Controls.NativeSpectrogramChart chart)
        {
            if (chart == null) return;
            if (manualMode)
            {
                double target = Math.Max(_liveFloorDb + 20.0, manualCeil);
                if (Math.Abs(ceilingField - target) > 0.01)
                {
                    ceilingField = target;
                    chart.SetColorRange(_liveFloorDb, ceilingField);
                }
                return;
            }
            if (double.IsNaN(batchMaxDb) || double.IsInfinity(batchMaxDb)) return;
            if (!seededField)
            {
                // First finite frame snaps once to a 10 dB grid above signal peak (+12 dB headroom)
                // so low/medium channels keep their own dynamic range and stop triggering reblits.
                double next = Math.Ceiling((batchMaxDb + 12.0) / 10.0) * 10.0;
                if (next < _liveFloorDb + 20.0) next = _liveFloorDb + 20.0;
                seededField = true;
                if (Math.Abs(ceilingField - next) > 0.01)
                {
                    ceilingField = next;
                    chart.SetColorRange(_liveFloorDb, ceilingField);
                }
                return;
            }
            if (batchMaxDb + 2.0 > ceilingField)
            {
                double next = Math.Ceiling((batchMaxDb + 10.0) / 10.0) * 10.0;
                if (next < ceilingField + 10.0) next = ceilingField + 10.0;
                ceilingField = next;
                chart.SetColorRange(_liveFloorDb, ceilingField);
            }
        }

        private void AppendLiveBatchesSynchronized(
            System.Collections.Generic.List<LiveRowBatch> ch1Batches,
            System.Collections.Generic.List<LiveRowBatch> ch2Batches,
            System.Collections.Generic.List<LiveRowBatch> ch3Batches)
        {
            bool has1, has2, has3;
            double max1 = MaxBatchDb(ch1Batches, out has1);
            double max2 = MaxBatchDb(ch2Batches, out has2);
            double max3 = MaxBatchDb(ch3Batches, out has3);
            if (!has1 && !has2 && !has3) return;

            double manualCeiling;
            bool manualMode = TryParseCeilingBox(out manualCeiling);

            if (ch1Batches != null && ch1Batches.Count > 0 && _liveStreamer != null)
            {
                SpectrogramChart.BeginUpdate();
                try
                {
                    UpdateChannelAutoCeiling(max1, manualMode, manualCeiling,
                        ref _liveCeilingDb, ref _liveCeilingSeeded1, SpectrogramChart);
                    AppendChannelBatchesToChart(ch1Batches, 0, _liveRows, ref _liveFirstFrame, _liveStreamer, SpectrogramChart);
                }
                finally { SpectrogramChart.EndUpdate(); }
            }
            else
            {
                ReturnLiveBatches(0, ch1Batches);
            }

            if (ch2Batches != null && ch2Batches.Count > 0 && (_liveDual || _liveTriple) && _liveStreamer2 != null && SpectrogramChart2 != null)
            {
                SpectrogramChart2.BeginUpdate();
                try
                {
                    UpdateChannelAutoCeiling(max2, manualMode, manualCeiling,
                        ref _liveCeilingDb2, ref _liveCeilingSeeded2, SpectrogramChart2);
                    AppendChannelBatchesToChart(ch2Batches, 1, _liveRows2, ref _liveFirstFrame2, _liveStreamer2, SpectrogramChart2);
                }
                finally { SpectrogramChart2.EndUpdate(); }
            }
            else
            {
                ReturnLiveBatches(1, ch2Batches);
            }

            if (ch3Batches != null && ch3Batches.Count > 0 && _liveTriple && _liveStreamer3 != null && SpectrogramChart3 != null)
            {
                SpectrogramChart3.BeginUpdate();
                try
                {
                    UpdateChannelAutoCeiling(max3, manualMode, manualCeiling,
                        ref _liveCeilingDb3, ref _liveCeilingSeeded3, SpectrogramChart3);
                    AppendChannelBatchesToChart(ch3Batches, 2, _liveRows3, ref _liveFirstFrame3, _liveStreamer3, SpectrogramChart3);
                }
                finally { SpectrogramChart3.EndUpdate(); }
            }
            else
            {
                ReturnLiveBatches(2, ch3Batches);
            }

            _colorMin = _liveFloorDb;
            _colorMax = Math.Max(_liveCeilingDb,
                Math.Max((_liveDual || _liveTriple) ? _liveCeilingDb2 : _liveCeilingDb,
                         _liveTriple ? _liveCeilingDb3 : _liveCeilingDb));

            double firstTime = 0.0, lastTime = 0.0;
            bool hasBounds = false;
            if (_liveRows.Count > 0 && _liveStreamer != null)
            {
                int hop = _liveStreamer.Hop;
                double liveOff = Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(_liveStreamer.FftSize, hop, _liveFs);
                firstTime = _liveFirstFrame * hop / _liveFs + liveOff;
                lastTime = (_liveFirstFrame + _liveRows.Count) * hop / _liveFs + liveOff;
                hasBounds = true;
            }
            else if ((_liveDual || _liveTriple) && _liveRows2.Count > 0 && _liveStreamer2 != null)
            {
                int hop2 = _liveStreamer2.Hop;
                double liveOff2 = Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(_liveStreamer2.FftSize, hop2, _liveFs);
                firstTime = _liveFirstFrame2 * hop2 / _liveFs + liveOff2;
                lastTime = (_liveFirstFrame2 + _liveRows2.Count) * hop2 / _liveFs + liveOff2;
                hasBounds = true;
            }
            else if (_liveTriple && _liveRows3.Count > 0 && _liveStreamer3 != null)
            {
                int hop3 = _liveStreamer3.Hop;
                double liveOff3 = Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(_liveStreamer3.FftSize, hop3, _liveFs);
                firstTime = _liveFirstFrame3 * hop3 / _liveFs + liveOff3;
                lastTime = (_liveFirstFrame3 + _liveRows3.Count) * hop3 / _liveFs + liveOff3;
                hasBounds = true;
            }

            if (hasBounds)
            {
                PinLiveAxes(firstTime, lastTime);
                double? markerT = SpectrogramChart.TimeMarkerPosition;
                if (markerT != null && (markerT.Value < firstTime || markerT.Value > lastTime))
                {
                    double midT = 0.5 * (firstTime + lastTime);
                    SpectrogramChart.AddTimeMarker(midT);
                    if ((_liveDual || _liveTriple) && SpectrogramChart2 != null) SpectrogramChart2.AddTimeMarker(midT);
                    if (_liveTriple && SpectrogramChart3 != null) SpectrogramChart3.AddTimeMarker(midT);
                }
            }
            UpdateMarkerReadout();
            UpdateSlice();
        }

        private double[] RentBlankRow(int chartIdx, int bins)
        {
            double[] r = RentLiveRow(chartIdx, bins);
            for (int k = 0; k < r.Length; k++) r[k] = double.NaN;
            return r;
        }

        private void AppendChannelBatchesToChart(
            System.Collections.Generic.List<LiveRowBatch> batches,
            int chartIdx,
            System.Collections.Generic.List<double[]> rowList,
            ref long firstFrame,
            StftStreamer streamer,
            Controls.NativeSpectrogramChart chart)
        {
            if (batches == null || batches.Count == 0) return;
            int cap = _liveCapacity;
            int bins = streamer.Bins;
            var pendingRows = new System.Collections.Generic.List<double[]>(cap);
            bool replacePrevious = false;

            for (int b = 0; b < batches.Count; b++)
            {
                LiveRowBatch batch = batches[b];
                System.Collections.Generic.List<double[]> rows = batch.Rows;
                if (rows == null || rows.Count == 0) continue;

                if (batch.ClearFirst)
                {
                    ReturnLiveRows(chartIdx, rowList);
                    rowList.Clear();
                    ReturnLiveRows(chartIdx, pendingRows);
                    pendingRows.Clear();
                    firstFrame = batch.StartFrame;
                    replacePrevious = true;
                }
                else if (rowList.Count == 0)
                {
                    firstFrame = batch.StartFrame;
                }
                else
                {
                    long landedFrames = firstFrame + rowList.Count;
                    long gapFrames = batch.StartFrame - landedFrames;
                    if (gapFrames >= cap)
                    {
                        ReturnLiveRows(chartIdx, rowList);
                        rowList.Clear();
                        ReturnLiveRows(chartIdx, pendingRows);
                        pendingRows.Clear();
                        firstFrame = batch.StartFrame;
                        replacePrevious = true;
                    }
                    else if (gapFrames > 0)
                    {
                        // Preserve exact time alignment across channels by filling small gaps
                        // with NaN columns instead of shifting existing frames forward.
                        for (long g = 0; g < gapFrames; g++)
                        {
                            double[] blank = RentBlankRow(chartIdx, bins);
                            rowList.Add(blank);
                            pendingRows.Add(blank);
                        }
                    }
                }

                rowList.AddRange(rows);
                pendingRows.AddRange(rows);
            }

            if (rowList.Count > cap)
            {
                int excess = rowList.Count - cap;
                for (int i = 0; i < excess; i++)
                    ReturnLiveRow(chartIdx, rowList[i]);
                rowList.RemoveRange(0, excess);
                firstFrame += excess;
            }
            if (pendingRows.Count > cap)
            {
                int excessPending = pendingRows.Count - cap;
                pendingRows.RemoveRange(0, excessPending);
                replacePrevious = true;
            }
            if (pendingRows.Count == 0) return;

            int hop = streamer.Hop;
            double liveOff = Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(streamer.FftSize, hop, _liveFs);
            double firstTime = firstFrame * hop / _liveFs + liveOff;
            chart.PushStreamFrames(pendingRows, firstTime, replacePrevious);
        }

        private void ReleaseLiveBuffersAndPools()
        {
            _liveBuffer = null;
            _liveBuffer2 = null;
            _liveBuffer3 = null;
            _liveRows.Clear();
            _liveRows2.Clear();
            _liveRows3.Clear();
            for (int ch = 0; ch < _liveRowPools.Length; ch++)
            {
                double[] discarded;
                while (_liveRowPools[ch].TryDequeue(out discarded)) { }
                _liveWorkRows[ch] = null;
            }
        }

        private void StopLive()
        {
            if (_liveTimer != null)
            {
                _liveTimer.Stop();
                _liveTimer = null;
            }
            if (_windowParamDebounce != null)
            {
                _windowParamDebounce.Stop();   // P2-10: a pending debounced apply dies with the session (the guards would no-op it anyway)
            }
            if (_liveTap != null)
            {
                _liveTap.Dispose();
                _liveTap = null;
            }
            // Channel epochs hold their originating tap; release them even
            // when Stop is called again while the window remains open.
            _livePlanarChannelEpoch = _livePlanarChannelEpoch2 = _livePlanarChannelEpoch3 = null;
            if (!_liveRunning) return;
            _liveRunning = false;
            System.Threading.Interlocked.Increment(ref _liveSession);   // E-2 (F-07): a straggler task never lands after Stop
            LiveButton.Content = "Run live";
            AnalyzeButton.IsEnabled = true;
            if (ExportButton != null) ExportButton.IsEnabled = (_lastPooled != null && _liveRows.Count == 0);
            LiveChannelCombo.IsEnabled = true;
            WindowCombo.IsEnabled = true;
            SizeCombo.IsEnabled = true;
            HopCombo.IsEnabled = true;
            FloorBox.IsEnabled = true;
            long poolHits = System.Threading.Interlocked.Read(ref _liveRowPoolHits);
            long poolAllocs = System.Threading.Interlocked.Read(ref _liveRowPoolAllocs);
            long poolTotal = poolHits + poolAllocs;
            HintText.Text = "Live stopped — the last " + _liveRows.Count.ToString("N0", CultureInfo.InvariantCulture)
                + " frames stay on screen (Analyze returns to the static view"
                + (_liveRows.Count > 0 ? "; export is unavailable while live frames remain on screen" : "")
                + ")"
                + (_liveWorstTickMs > 300.0
                    ? " (tick fired " + _liveTickFires.ToString("N0", CultureInfo.InvariantCulture)
                      + " times, worst gap " + _liveWorstTickMs.ToString("F0", CultureInfo.InvariantCulture)
                      + " ms — the cadence starved)"
                    : "")
                + (_liveDropped > 0
                    ? " (" + _liveDropped.ToString("N0", CultureInfo.InvariantCulture)
                      + " sample(s) dropped — the reader fell behind the ring; a larger hop keeps up)"
                    : "")
                + (_liveStreamer != null && _liveStreamer.RowsAllocated > 0
                    ? " (F-10 census: " + _liveStreamer.RowsAllocated.ToString("N0", CultureInfo.InvariantCulture)
                      + " rows allocated for the UI — "
                      + (_liveStreamer.RowsAllocated * (_liveStreamer.Bins * 8L) / (1024.0 * 1024.0)).ToString("F1", CultureInfo.InvariantCulture)
                      + " MB; the rows are the crossing data)"
                    : poolTotal > 0
                    ? " (F-10 pool: " + poolHits.ToString("N0", CultureInfo.InvariantCulture)
                      + " pooled reuses, " + poolAllocs.ToString("N0", CultureInfo.InvariantCulture)
                      + " warm-up allocs)"
                    : "")
                + ".";
            if (_liveStreamer != null && (_liveStreamer.RowsAllocated > 0 || poolTotal > 0))
            {
                // F-10 (the audit's measure-first step): the allocation
                // census, named in the log — the frames, the crossing rows
                // and their bytes (the sink law serves synchronous
                // consumers at zero; the live path's rows ARE the payload).
                Core.Log.Info("STFT live census (session "
                    + _liveSession.ToString(CultureInfo.InvariantCulture) + "): "
                    + _liveStreamer.FramesEmitted.ToString("N0", CultureInfo.InvariantCulture)
                    + " frames, " + _liveStreamer.RowsAllocated.ToString("N0", CultureInfo.InvariantCulture)
                    + " streamer-rows allocated for the UI ("
                    + (_liveStreamer.RowsAllocated * (_liveStreamer.Bins * 8L) / (1024.0 * 1024.0)).ToString("F1", CultureInfo.InvariantCulture)
                    + " MB), row-pool hits=" + poolHits.ToString("N0", CultureInfo.InvariantCulture)
                    + " warmUpAllocs=" + poolAllocs.ToString("N0", CultureInfo.InvariantCulture)
                    + " — F-10 sink + pooled transfer rows.");
            }
        }

        private void OnMarkersChanged(object sender, RoutedEventArgs e)
        {
            // IsChecked="True" in the XAML fires Checked DURING
            // InitializeComponent — before the chart field (the LAST element)
            // exists. Guard: the initial checked state needs no action here;
            // Render/live-start add the markers when there is something to
            // mark (same event-timing class as the R58b tooltip bug).
            if (_syncingMarkers) return;
            if (SpectrogramChart == null) return;
            _syncingMarkers = true;
            try
            {
            if (MarkerCheck.IsChecked == true)
            {
                if (_liveRunning)
                {
                    double tm = (_liveFirstFrame + _liveRows.Count / 2.0) * _liveStreamer.Hop / _liveFs
                        + Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(
                            _liveStreamer.FftSize, _liveStreamer.Hop, _liveFs);
                    double fm = _liveFs / 8.0;
                    SpectrogramChart.AddTimeMarker(tm);
                    SpectrogramChart.AddFreqMarker(fm);
                    if ((_liveDual || _liveTriple) && SpectrogramChart2 != null)
                    {
                        SpectrogramChart2.AddTimeMarker(tm);
                        SpectrogramChart2.AddFreqMarker(fm);
                    }
                    if (_liveTriple && SpectrogramChart3 != null)
                    {
                        SpectrogramChart3.AddTimeMarker(tm);
                        SpectrogramChart3.AddFreqMarker(fm);
                    }
                }
                else if (_lastPooled != null)
                {
                    SpectrogramChart.AddTimeMarker(
                        _lastPooled.CellOffsetSeconds
                        + _lastPooled.FrameCount * _lastPooled.HopSeconds / 2.0);
                    SpectrogramChart.AddFreqMarker(_lastPooled.SampleRateHz / 4.0);
                }
            }
            else
            {
                SpectrogramChart.RemoveMarkers();
                if (SpectrogramChart2 != null) SpectrogramChart2.RemoveMarkers();
                if (SpectrogramChart3 != null) SpectrogramChart3.RemoveMarkers();
            }
            UpdateMarkerReadout();
            UpdateSlice();
            }
            finally { _syncingMarkers = false; }
        }

        /// <summary>
        /// The marker-intersection readout: dB at (time marker, frequency
        /// marker). Static view: the batch result via StftAnalyzer.CellDb;
        /// live view: the rolling row ring. "—" anywhere outside the grid.
        /// </summary>
        private void UpdateMarkerReadout()
        {
            double? t = SpectrogramChart.TimeMarkerPosition;
            double? f = SpectrogramChart.FreqMarkerPosition;
            string levelText = "—";
            if (t != null && f != null)
            {
                double? db = null;
                int cellColumn = -1, cellBin = -1;   // R84: the readout names the drawn column (the pooled cell law)
                double cellHz = 0.0;
                if (_liveRows.Count > 0)
                {
                    // R98f (the compile shadow): the R84 column local owns
                    // the name — the live branch still passed the pre-R84
                    // phantom `cellFrame` (CS0103; the App layer's first
                    // compile since the round chain began).
                    db = LiveCellDb(t.Value, f.Value, out cellColumn, out cellBin);
                    if (cellBin >= 0) cellHz = cellBin * (_liveFs / _liveStreamer.FftSize);
                }
                else if (_lastPooled != null)
                {
                    // R84: the pooled readout — ONE law with the renderer
                    // (it inverts the DRAWN cell; the same two numbers the
                    // heatmap was drawn from).
                    db = StftAnalyzer.PooledCellDb(_lastPooled, t.Value, f.Value, out cellColumn, out cellBin);
                    if (cellBin >= 0) cellHz = cellBin * _lastPooled.BinWidthHz;
                }
                if (db != null)
                {
                    // P2-9: the level NAMES its cell — a marker at 1950 Hz
                    // with bw 976.56 reads cell 1 [976.56, 1953.12) (the
                    // pixel it sits on); the readout says so, never a silent
                    // neighbor.
                    levelText = db.Value.ToString("F1", CultureInfo.InvariantCulture) + " dB"
                        + " @ " + FormatFreq(cellHz) + " cell";
                }
            }
            MarkerText.Text = "markers: t = " + (t == null ? "—" : t.Value.ToString("F3", CultureInfo.InvariantCulture) + " s")
                + " · f = " + (f == null ? "—" : FormatFreq(f.Value))
                + " · level = " + levelText;
        }

        /// <summary>P2-9: the LIVE cell readout — the same two laws the
        /// static CellDb rides: the time inverts the drawn cell (offset +
        /// k·hop; the offset centers each cell on its window), the bin is
        /// SciChart's own floor (the cell the pixel shows). The out
        /// parameters NAME the cell (the marker readout says which one it
        /// read).</summary>
        private double? LiveCellDb(double t, double f, out int cellFrame, out int cellBin)
        {
            cellFrame = -1;
            cellBin = -1;
            // S-07 channel-aware: pick CH3/CH2 when triple/live channel selects them
            // S-07: channel-aware readout — LiveChannelCombo.SelectedIndex drives CH2/CH3 directly below (wantCh2/Ch3 locals removed)
            int hop = _liveStreamer.Hop;
            int n = _liveStreamer.FftSize;
            int frame = (int)Math.Floor((t * _liveFs
                - Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(n, hop, _liveFs) * _liveFs) / hop);
            int bin = (int)Math.Floor(f / (_liveFs / n));
            int index = frame - (int)_liveFirstFrame;
            if (index < 0 || index >= _liveRows.Count || bin < 0 || bin >= _liveStreamer.Bins)
            {
                return null;
            }
            cellFrame = frame;
            cellBin = bin;
            // Prefer CH3/CH2 when explicitly requested via marker heat (S-07): try CH3 then CH2 then CH1
            if (_liveTriple && _liveRows3 != null && _liveRows3.Count > 0 && _liveStreamer3 != null)
            {
                int idx3 = frame - (int)_liveFirstFrame3;
                if (idx3 >= 0 && idx3 < _liveRows3.Count && bin < _liveRows3[idx3].Length)
                {
                    // If CH3 heat is visible and has data, return it when CH1 is also present? Keep CH1 for now to avoid breaking existing readout, but S-07 fix: allow CH3 read when LiveChannelCombo selects CH3
                    if (LiveChannelCombo != null && LiveChannelCombo.SelectedIndex == 2) return _liveRows3[idx3][bin];
                }
            }
            if ((_liveDual || _liveTriple) && _liveRows2 != null && _liveRows2.Count > 0 && _liveStreamer2 != null)
            {
                int idx2 = frame - (int)_liveFirstFrame2;
                if (idx2 >= 0 && idx2 < _liveRows2.Count && bin < _liveRows2[idx2].Length)
                {
                    if (LiveChannelCombo != null && LiveChannelCombo.SelectedIndex == 1) return _liveRows2[idx2][bin];
                }
            }
            return _liveRows[index][bin];
        }

        private static string FormatFreq(double hz)
        {
            if (hz >= 1e6) return (hz / 1e6).ToString("F3", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("F3", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("F1", CultureInfo.InvariantCulture) + " Hz";
        }

        // ==================================================================
        // R81 (stage 7.5): colormap chips + the zoom-linked spectrum slice
        // ==================================================================

        private void ApplyColorRange(double minimum, double maximum)
        {
            _colorMin = minimum;
            _colorMax = maximum;
            SpectrogramChart.SetColorRange(minimum, maximum);
            if ((_liveDual || _liveTriple) && SpectrogramChart2 != null)
                SpectrogramChart2.SetColorRange(minimum, maximum);
            if (_liveTriple && SpectrogramChart3 != null)
                SpectrogramChart3.SetColorRange(minimum, maximum);
        }

        private void BuildColormapChips()
        {
            _colormapChips = new Border[ColormapNames.Length];
            for (int i = 0; i < ColormapNames.Length; i++)
            {
                _colormapChips[i] = MakeColormapChip(i);
                ColormapChipPanel.Children.Add(_colormapChips[i]);
            }
            HighlightColormapChips();
        }

        private Border MakeColormapChip(int index)
        {
            var gradient = new LinearGradientBrush();
            gradient.StartPoint = new Point(0, 0);
            gradient.EndPoint = new Point(1, 0);
            foreach (GradientStop stop in ColormapStops[index])
            {
                gradient.GradientStops.Add(new GradientStop(stop.Color, stop.Offset));
            }
            gradient.Freeze();
            var content = new StackPanel { Orientation = Orientation.Horizontal };
            content.Children.Add(new Rectangle
            {
                Width = 30,
                Height = 12,
                Fill = gradient,
                RadiusX = 2,
                RadiusY = 2,
                VerticalAlignment = VerticalAlignment.Center
            });
            content.Children.Add(new TextBlock
            {
                Text = ColormapNames[index],
                FontSize = 11,
                Margin = new Thickness(6, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Foreground = (Brush)FindResource("Brush.Text")
            });
            var chip = new Border
            {
                Child = content,
                CornerRadius = new CornerRadius(3),
                Background = (Brush)FindResource("Brush.Surface"),
                BorderBrush = (Brush)FindResource("Brush.Border"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(6, 3, 8, 3),
                Margin = new Thickness(0, 0, 6, 6),
                Cursor = Cursors.Hand,
                ToolTip = ColormapTips[index]
            };
            chip.MouseLeftButtonUp += delegate { SelectColormap(index); };
            return chip;
        }

        private void HighlightColormapChips()
        {
            var accent = new SolidColorBrush(Color.FromRgb(255, 122, 0));
            accent.Freeze();
            for (int i = 0; i < _colormapChips.Length; i++)
            {
                _colormapChips[i].BorderBrush = i == _colormapIndex ? accent : (Brush)FindResource("Brush.Border");
                _colormapChips[i].BorderThickness = new Thickness(i == _colormapIndex ? 2 : 1);
            }
        }

        private void SelectColormap(int index)
        {
            if (index < 0 || index >= ColormapNames.Length) return;
            _colormapIndex = index;
            HighlightColormapChips();
            SpectrogramChart.SetColormap(ColormapStops[index]);
            if (SpectrogramChart2 != null) SpectrogramChart2.SetColormap(ColormapStops[index]);
            if (SpectrogramChart3 != null) SpectrogramChart3.SetColormap(ColormapStops[index]);
        }

        /// <summary>R262 (his marker report: «مارکرش روی شکل حرکت می‌کنه …
        /// نمی‌تونم مارکر رو جابه‌جا کنم مگر اینکه استاپش بکنم»): the moment
        /// he GRABS a marker, the view goes MANUAL — the auto axis pinning
        /// stops, so the waterfall scrolls under a still axis and the
        /// marker stays put under his pointer. Dragging beats the scroll;
        /// Fit hands the axes back.</summary>
        private void HoldViewForMarkerDrag()
        {
            if (!_liveRunning || _viewManual) return;
            _viewManual = true;
            HintText.Text = "Waterfall view: MANUAL — your zoom is held, drag the markers freely (Fit hands the axes back).";
        }

        private void OnHeatmapViewChanged(object sender, EventArgs e)
        {
            if (_programmaticPin) return;
            UpdateSlice();
            Controls.NativeSpectrogramChart src = ReferenceEquals(sender, SpectrogramChart3)
                ? SpectrogramChart3
                : ReferenceEquals(sender, SpectrogramChart2)
                    ? SpectrogramChart2
                    : SpectrogramChart;
            double x0, x1, y0, y1;
            if (src != null && src.TryGetVisibleRanges(out x0, out x1, out y0, out y1))
            {
                if (_liveDual || _liveTriple)
                {
                    _programmaticPin = true;
                    try
                    {
                        if (!ReferenceEquals(src, SpectrogramChart) && SpectrogramChart != null)
                            SpectrogramChart.SetAxisRanges(x0, x1, y0, y1);
                        if (!ReferenceEquals(src, SpectrogramChart2) && SpectrogramChart2 != null)
                            SpectrogramChart2.SetAxisRanges(x0, x1, y0, y1);
                        if (_liveTriple && !ReferenceEquals(src, SpectrogramChart3) && SpectrogramChart3 != null)
                            SpectrogramChart3.SetAxisRanges(x0, x1, y0, y1);
                    }
                    finally { _programmaticPin = false; }
                }
                if (!_viewManual
                    && (Math.Abs(x0 - _lastSetX0) > 1e-9 || Math.Abs(x1 - _lastSetX1) > 1e-9
                        || Math.Abs(y0 - _lastSetY0) > 1e-9 || Math.Abs(y1 - _lastSetY1) > 1e-9))
                {
                    _viewManual = true;
                    HintText.Text = "Waterfall view: MANUAL — your zoom is held on every refresh (Fit hands the axes back).";
                }
            }
        }

        private void PinAxes(double x0, double x1, double y0, double y1)
        {
            if (x1 <= x0) x1 = x0 + 1e-6;
            if (y1 <= y0) y1 = y0 + 1e-6;
            _lastSetX0 = x0; _lastSetX1 = x1;
            _lastSetY0 = y0; _lastSetY1 = y1;
            _programmaticPin = true;
            try
            {
                SpectrogramChart.SetAxisRanges(x0, x1, y0, y1);
                if ((_liveDual || _liveTriple) && SpectrogramChart2 != null)
                    SpectrogramChart2.SetAxisRanges(x0, x1, y0, y1);
                if (_liveTriple && SpectrogramChart3 != null)
                    SpectrogramChart3.SetAxisRanges(x0, x1, y0, y1);
            }
            finally
            {
                _programmaticPin = false;
            }
        }

        private void PinLiveAxes(double firstTime, double lastTime)
        {
            if (_viewManual) return;
            double fMin = _freqManual ? _freqMinHz : 0.0;
            double fMax = _freqManual ? _freqMaxHz : _liveFs / 2;
            if (fMax <= fMin) { fMin = 0.0; fMax = _liveFs / 2; }
            double xEnd = lastTime;
            if (_liveStreamer != null && _liveFs > 0.0)
            {
                int minCols = Math.Min(_liveCapacity, Math.Max(32, _liveRows.Count));
                double minSpanEnd = firstTime + minCols * (_liveStreamer.Hop / _liveFs);
                if (minSpanEnd > xEnd) xEnd = minSpanEnd;
            }
            PinAxes(firstTime, xEnd, fMin, fMax);
        }

        /// <summary>R261 (ENF's ask: «از صفر تا چه فرکانسی رو نمایش بده»):
        /// the freq boxes — type the band, Set, it holds on every live
        /// refresh (the time axis keeps scrolling).</summary>
        private void OnSpanSet(object sender, RoutedEventArgs e)
        {
            double fs = 0.0;
            if (_liveRunning) fs = _liveFs;
            else if (_lastPooled != null) fs = _lastPooled.BinWidthHz * _lastPooled.FftSize;
            if (fs <= 0)
            {
                HintText.Text = "Pick a source first — the span boxes limit the waterfall's frequency axis.";
                return;
            }
            double from, to;
            if (!double.TryParse((SpanFromBox.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out from)
                || !double.TryParse((SpanToBox.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out to))
            {
                HintText.Text = "Freq span needs two numbers (Hz): from and to, e.g. 0 and 5000.";
                return;
            }
            if (from < 0) from = 0;
            if (to > fs / 2) to = fs / 2;
            if (to <= from)
            {
                HintText.Text = "Freq span needs To > From (both within 0..fs/2 = 0.."
                    + FormatFreqHz(fs / 2) + ").";
                return;
            }
            _freqManual = true;
            _freqMinHz = from;
            _freqMaxHz = to;
            _lastSetY0 = from;
            _lastSetY1 = to;
            _programmaticPin = true;
            try
            {
                SpectrogramChart.SetFreqRange(from, to);
                if ((_liveDual || _liveTriple) && SpectrogramChart2 != null)
                    SpectrogramChart2.SetFreqRange(from, to);
                if (_liveTriple && SpectrogramChart3 != null)
                    SpectrogramChart3.SetFreqRange(from, to);
            }
            finally
            {
                _programmaticPin = false;
            }
            HintText.Text = "Freq span: " + FormatFreqHz(from) + " .. " + FormatFreqHz(to)
                + " — held on every live refresh (Fit hands it back).";
        }

        /// <summary>R261: Fit — the freq band and any manual zoom are
        /// released; both axes return to the auto ranges.</summary>
        private void OnSpanFit(object sender, RoutedEventArgs e)
        {
            _freqManual = false;
            _viewManual = false;
            if (_liveRunning && _liveStreamer != null)
            {
                // R91 (S16-03): the span fit rides the ONE origin law.
                double fitOff = Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(
                    _liveStreamer.FftSize, _liveStreamer.Hop, _liveFs);
                double firstTime = fitOff + _liveFirstFrame * _liveStreamer.Hop / _liveFs;
                double lastTime = fitOff + (_liveFirstFrame + Math.Max(1, _liveRows.Count))
                    * _liveStreamer.Hop / _liveFs;
                PinAxes(firstTime, lastTime, 0.0, _liveFs / 2);
            }
            else if (_lastPooled != null)
            {
                double fs = _lastPooled.BinWidthHz * _lastPooled.FftSize;
                // R91 (S16-03): the static branch joins the law.
                PinAxes(_lastPooled.CellOffsetSeconds,
                    _lastPooled.CellOffsetSeconds + _lastPooled.FrameCount * _lastPooled.HopSeconds,
                    0.0, fs / 2);
            }
            HintText.Text = "Waterfall axes: AUTO — the time axis scrolls with the data, the frequency axis spans 0..fs/2.";
        }

        /// <summary>R261 (the depth ask — «عمق»): the live history depth.
        /// Mid-live it rebuilds the chart's frame ring and repushes the
        /// retained rows — the waterfall just gets deeper, nothing is lost.</summary>
        private void OnDepthChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SpectrogramChart == null || DepthCombo == null) return;   // during InitializeComponent
            int[] caps = { 300, 600, 1200, 2400, 4800 };
            int index = Math.Max(0, Math.Min(caps.Length - 1, DepthCombo.SelectedIndex));
            _liveCapacity = caps[index];
            if (!_liveRunning || _liveStreamer == null || _liveFs <= 0)
            {
                return;   // applies at the next live start
            }
            int n = _liveStreamer.FftSize;
            int bmpRowCap = StreamBitmapRowCap();
            double depthOff = Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(
                _liveStreamer.FftSize, _liveStreamer.Hop, _liveFs);
            SpectrogramChart.BeginUpdate();
            try
            {
                SpectrogramChart.BeginStream(_liveCapacity, n / 2 + 1,
                    _liveStreamer.Hop / _liveFs, _liveFs / n, bmpRowCap);
                if (_liveRows.Count > 0)
                {
                    SpectrogramChart.PushStreamFrames(_liveRows,
                        depthOff + _liveFirstFrame * _liveStreamer.Hop / _liveFs);
                }
            }
            finally { SpectrogramChart.EndUpdate(); }
            if ((_liveDual || _liveTriple) && _liveStreamer2 != null && SpectrogramChart2 != null)
            {
                SpectrogramChart2.BeginUpdate();
                try
                {
                    SpectrogramChart2.BeginStream(_liveCapacity, n / 2 + 1,
                        _liveStreamer2.Hop / _liveFs, _liveFs / n, bmpRowCap);
                    if (_liveRows2.Count > 0)
                    {
                        SpectrogramChart2.PushStreamFrames(_liveRows2,
                            depthOff + _liveFirstFrame2 * _liveStreamer2.Hop / _liveFs);
                    }
                }
                finally { SpectrogramChart2.EndUpdate(); }
            }
            if (_liveTriple && _liveStreamer3 != null && SpectrogramChart3 != null)
            {
                SpectrogramChart3.BeginUpdate();
                try
                {
                    SpectrogramChart3.BeginStream(_liveCapacity, n / 2 + 1,
                        _liveStreamer3.Hop / _liveFs, _liveFs / n, bmpRowCap);
                    if (_liveRows3.Count > 0)
                    {
                        SpectrogramChart3.PushStreamFrames(_liveRows3,
                            depthOff + _liveFirstFrame3 * _liveStreamer3.Hop / _liveFs);
                    }
                }
                finally { SpectrogramChart3.EndUpdate(); }
            }
            PinLiveAxes(depthOff + _liveFirstFrame * _liveStreamer.Hop / _liveFs,
                depthOff + (_liveFirstFrame + Math.Max(1, _liveRows.Count)) * _liveStreamer.Hop / _liveFs);
            HintText.Text = "Waterfall depth: " + _liveCapacity.ToString("N0", CultureInfo.InvariantCulture)
                + " frames (" + (_liveCapacity * _liveStreamer.Hop / _liveFs).ToString("F1",
                    CultureInfo.InvariantCulture) + " s of history at the current hop).";
        }

        /// <summary>R261: a short Hz formatter for the span hints.</summary>
        private static string FormatFreqHz(double hz)
        {
            if (hz >= 1e6) return (hz / 1e6).ToString("F2", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("F1", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("F0", CultureInfo.InvariantCulture) + " Hz";
        }

        /// <summary>
        /// The SPECTRUM SLICE: the instantaneous spectrum (dB vs frequency)
        /// at the amber time marker's column. Static view reads the batch
        /// result; live view reads the rolling row ring (same indexing as
        /// LiveCellDb). The X axis mirrors the heatmap's visible FREQUENCY
        /// range; the Y axis is the colormap range (the legend doubles as
        /// the slice's dB key).
        /// </summary>
        private void UpdateSlice()
        {
            double? t = SpectrogramChart.TimeMarkerPosition;
            double[] row = null;
            double[] rowCh2 = null;
            double[] rowCh3 = null;
            double binHz = 0.0;
            if (t != null)
            {
                if (_liveRows.Count > 0 && _liveStreamer != null)
                {
                    int frame = (int)Math.Floor((t.Value * _liveFs
                        - Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(
                            _liveStreamer.FftSize, _liveStreamer.Hop, _liveFs) * _liveFs)
                        / _liveStreamer.Hop);
                    int index = frame - (int)_liveFirstFrame;
                    if (index >= 0 && index < _liveRows.Count)
                    {
                        row = _liveRows[index];
                        binHz = _liveFs / _liveStreamer.FftSize;
                    }
                    if ((_liveDual || _liveTriple) && _liveRows2.Count > 0 && _liveStreamer2 != null)
                    {
                        int idx2 = frame - (int)_liveFirstFrame2;
                        if (idx2 >= 0 && idx2 < _liveRows2.Count)
                            rowCh2 = _liveRows2[idx2];
                    }
                    if (_liveTriple && _liveRows3.Count > 0 && _liveStreamer3 != null)
                    {
                        int idx3 = frame - (int)_liveFirstFrame3;
                        if (idx3 >= 0 && idx3 < _liveRows3.Count)
                            rowCh3 = _liveRows3[idx3];
                    }
                }
                else if (_lastPooled != null)
                {
                    // P2-9: the static slice rides the same cell law.
                    // R84 + P2-9: the slice reads the DRAWN pooled cell —
                    // the same inversion the readout rides (floor over the
                    // result's own offset and column width), through the
                    // reused scratch row (the slice never re-allocates).
                    if (t.Value >= _lastPooled.CellOffsetSeconds)
                    {
                        int column = (int)Math.Floor(
                            (t.Value - _lastPooled.CellOffsetSeconds) / _lastPooled.ColumnSeconds /* S-35 per-channel */);
                        if (column >= 0 && column < _lastPooled.Columns)
                        {
                            if (_sliceRow == null || _sliceRow.Length != _lastPooled.Bins)
                            {
                                _sliceRow = new double[_lastPooled.Bins];
                            }
                            for (int k = 0; k < _lastPooled.Bins; k++)
                            {
                                _sliceRow[k] = _lastPooled.Z[k, column];
                            }
                            row = _sliceRow;
                            binHz = _lastPooled.BinWidthHz;
                        }
                    }
                }
            }
            if (row == null)
            {
                SliceChart.ClearAll();
                return;
            }
            SliceChart.SetAxisAutoRange(false, false);
            SliceChart.SetYRange(_colorMin, _colorMax);
            double heatXMin, heatXMax, heatYMin, heatYMax;
            double sliceLo = 0.0, sliceHi = binHz * row.Length;
            if (SpectrogramChart.TryGetVisibleRanges(
                    out heatXMin, out heatXMax, out heatYMin, out heatYMax)
                && heatYMax > heatYMin)
            {
                sliceLo = heatYMin; sliceHi = heatYMax;
            }
            SliceChart.SetXRange(sliceLo, sliceHi);   // zoom-linked
            // R259a: the display mode owns the slice's shape — the line, the
            // bar graph over the visible band, or the bars with peak caps.
            if (_sliceDisplayMode > 0)
            {
                int fromBin = Math.Max(0, (int)Math.Floor(sliceLo / binHz));
                int toBin = Math.Min(row.Length, (int)Math.Ceiling(sliceHi / binHz));
                if (toBin - fromBin < 2) { fromBin = 0; toBin = row.Length; }
                double[] levels = Enf.OcsFFT.Core.Fft.SpectrumAnalyzer.BarLevels(
                    row, fromBin, toBin, SliceBarCount);
                double[] barYs = Enf.OcsFFT.Core.Fft.SpectrumAnalyzer.BarStaircase(
                    levels, _colorMin);
                double barRate = 4.0 * SliceBarCount / Math.Max(1e-9, (toBin - fromBin) * binHz);
                SliceChart.SetLineData(0, barYs, barRate, sliceLo, 8192);
                if (_sliceDisplayMode == 2)
                {
                    if (_sliceBarPeakDb == null || _sliceBarPeakDb.Length != SliceBarCount
                        || Math.Abs(_sliceBarPeakLo - sliceLo) > 1e-9
                        || Math.Abs(_sliceBarPeakHi - sliceHi) > 1e-9
                        || _sliceBarPeakBins != row.Length)
                    {
                        _sliceBarPeakDb = (double[])levels.Clone();
                        _sliceBarPeakLo = sliceLo;
                        _sliceBarPeakHi = sliceHi;
                        _sliceBarPeakBins = row.Length;
                    }
                    else
                    {
                        for (int i = 0; i < levels.Length; i++)
                        {
                            if (levels[i] > _sliceBarPeakDb[i]) _sliceBarPeakDb[i] = levels[i];
                        }
                    }
                    double[] peakYs = Enf.OcsFFT.Core.Fft.SpectrumAnalyzer.BarStaircase(
                        _sliceBarPeakDb, _colorMin);
                    SliceChart.SetLineData(1, peakYs, barRate, sliceLo, 8192);
                    // S-03 CH3 peak caps share line 2 when triple
                    if (rowCh3 != null && _liveTriple)
                    {
                        int toBin3 = Math.Min(rowCh3.Length, toBin);
                        double[] levels3 = Enf.OcsFFT.Core.Fft.SpectrumAnalyzer.BarLevels(rowCh3, fromBin, toBin3, SliceBarCount);
                        double[] barYs3 = Enf.OcsFFT.Core.Fft.SpectrumAnalyzer.BarStaircase(levels3, _colorMin);
                        SliceChart.SetLineData(2, barYs3, barRate, sliceLo, 8192);
                        SliceChart.SetLineStroke(2, 0x00, 0xD4, 0xFF, 1.2, null);
                    } else SliceChart.ClearLine(2);
                }
                else if (rowCh2 != null && (_liveDual || _liveTriple))
                {
                    int toBin2 = Math.Min(rowCh2.Length, toBin);
                    double[] levels2 = Enf.OcsFFT.Core.Fft.SpectrumAnalyzer.BarLevels(
                        rowCh2, fromBin, toBin2, SliceBarCount);
                    double[] barYs2 = Enf.OcsFFT.Core.Fft.SpectrumAnalyzer.BarStaircase(
                        levels2, _colorMin);
                    SliceChart.SetLineData(1, barYs2, barRate, sliceLo, 8192);
                    if (rowCh3 != null && _liveTriple)
                    {
                        int toBin3 = Math.Min(rowCh3.Length, toBin);
                        double[] levels3 = Enf.OcsFFT.Core.Fft.SpectrumAnalyzer.BarLevels(rowCh3, fromBin, toBin3, SliceBarCount);
                        double[] barYs3 = Enf.OcsFFT.Core.Fft.SpectrumAnalyzer.BarStaircase(levels3, _colorMin);
                        SliceChart.SetLineData(2, barYs3, barRate, sliceLo, 8192);
                        SliceChart.SetLineStroke(2, 0x00, 0xD4, 0xFF, 1.2, null);
                    } else SliceChart.ClearLine(2);
                }
                else if (rowCh3 != null && _liveTriple)
                {
                    int toBin3 = Math.Min(rowCh3.Length, toBin);
                    double[] levels3 = Enf.OcsFFT.Core.Fft.SpectrumAnalyzer.BarLevels(rowCh3, fromBin, toBin3, SliceBarCount);
                    double[] barYs3 = Enf.OcsFFT.Core.Fft.SpectrumAnalyzer.BarStaircase(levels3, _colorMin);
                    SliceChart.SetLineData(1, barYs3, barRate, sliceLo, 8192);
                    SliceChart.ClearLine(2);
                }
                else
                {
                    SliceChart.ClearLine(1);
                    SliceChart.ClearLine(2);
                }
            }
            else
            {
                // SetLineData builds x = i / rate — for a Hz axis, rate = 1 / binHz.
                SliceChart.SetLineData(0, row, 1.0 / binHz, 8192);
                if (rowCh2 != null)
                    SliceChart.SetLineData(1, rowCh2, 1.0 / binHz, 8192);
                else
                    SliceChart.ClearLine(1);
                if (rowCh3 != null)
                    SliceChart.SetLineData(2, rowCh3, 1.0 / binHz, 8192);
                else
                    SliceChart.ClearLine(2);
                if (rowCh2 != null) SliceChart.SetLineStroke(1, 0x00, 0xC8, 0xD8, 1.2, null);
                if (rowCh3 != null) SliceChart.SetLineStroke(2, 0x00, 0xD4, 0xFF, 1.2, null);
            }
        }

        /// <summary>R259a: the slice's display-mode selector (the FFT
        /// spectrum's law, over the slice's own band).</summary>
        private void OnSliceDisplayChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SliceChart == null || SliceDisplayCombo == null) return;   // during InitializeComponent
            _sliceDisplayMode = Math.Max(0, Math.Min(2, SliceDisplayCombo.SelectedIndex));
            _sliceBarPeakDb = null;   // a new mode re-seeds the peak hold
            UpdateSlice();
        }

        // ==================================================================
        // Export (stage 5.5): CSV matrix (time x frequency) or JSON metadata.
        // ==================================================================
        private void OnExport(object sender, RoutedEventArgs e)
        {
            if (_lastPooled == null)
            {
                HintText.Text = "Analyze a source first — export needs a spectrogram.";
                return;
            }
            // R84: the export button is a cancel arm too (the same job
            // machinery owns both walks).
            if (_analyzeCts != null)
            {
                CancelAnalysisByUser();
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Spectrogram CSV matrix (*.csv)|*.csv|Spectrogram JSON metadata (*.json)|*.json",
                FileName = "spectrogram"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                if (dialog.FileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                {
                    // R84: the metadata rides the BOUNDED result — the
                    // TRUE frame count AND the pooled columns (never
                    // silent about pooling).
                    string content = SpectrumExport.StftToJson(_lastPooled, _lastSourceKind ?? "unknown",
                        _lastSourceName ?? "", "exported from the ENF STFT Spectrogram");
                    System.IO.File.WriteAllText(dialog.FileName, content, Encoding.UTF8);
                    HintText.Text = "Exported: " + dialog.FileName
                        + "  ·  " + _lastPooled.FrameCount.ToString("N0", CultureInfo.InvariantCulture)
                        + " frames x " + _lastPooled.Bins.ToString("N0", CultureInfo.InvariantCulture)
                        + " bins — metadata (JSON)";
                }
                else
                {
                    // R84 (S16-02): the CSV re-runs the frame engine FROM
                    // THE SOURCE, on a worker — the R52 law's endgame: the
                    // matrix never exists, not even in the writer, and a
                    // POOLED display never degrades the file (every frame
                    // of the grid is written, at FULL resolution).
                    var recipe = _lastRecipe;
                    if (recipe == null || recipe.Samples == null)
                    {
                        HintText.Text = "Export needs the analysis's own source — analyze again first.";
                        return;
                    }
                    RetireAnalysisJob();
                    int generation = _analyzeGeneration;
                    var cts = new CancellationTokenSource();
                    _analyzeCts = cts;
                    CancellationToken token = cts.Token;
                    ExportButton.Content = "Cancel…";
                    string path = dialog.FileName;
                    long totalFrames = _lastPooled.FrameCount;
                    // R655 (F7): the one clock -- see the note on the
                    // other scan above; this site had the identical wrap.
                    long[] lastReport = { MonoClock.Ticks };   // the 200 ms progress throttle
                    System.Threading.Tasks.Task.Run(delegate
                    {
                        try
                        {
                            using (var writer = new System.IO.StreamWriter(path, false, Encoding.UTF8))
                            {
                                // S-05 triple: when _liveTriple or _lastPooledCh2/*Ch3 present, also export them as _ch2.csv / _ch3.csv
            SpectrumExport.WriteStftCsvStreaming /* S-25 triple */(recipe.Samples, recipe.SampleRateHz,
                                    recipe.Window, recipe.FftSize, recipe.Hop, recipe.WindowParams, recipe.RemoveDc,
                                    writer, token,
                                    delegate(long done, long all)
                                    {
                                        long now = MonoClock.Ticks;
                                        if (MonoClock.MsBetween(lastReport[0], now) < 200) return;   // one line, at most 5x/s
                                        lastReport[0] = now;
                                        int pct = all > 0 ? (int)(100L * done / all) : 0;
                                        Dispatcher.BeginInvoke(new Action(delegate
                                        {
                                            if (generation != _analyzeGeneration) return;
                                            HintText.Text = "Exporting… "
                                                + pct.ToString(CultureInfo.InvariantCulture)
                                                + " %  ·  Esc or the button cancels";
                                        }));
                                    });
                            }
                        }
                        catch (OperationCanceledException)
                        {
                            return;   // retired before delivery
                        }
                        catch (Exception ex)
                        {
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                if (generation != _analyzeGeneration) return;
                                RetireAnalysisJobCts(cts);
                                RestoreAnalysisButtons();
                                HintText.Text = "Export failed: " + ex.Message;
                            }));
                            return;
                        }
                        if (token.IsCancellationRequested) return;
                        Dispatcher.BeginInvoke(new Action(delegate
                        {
                            if (generation != _analyzeGeneration) return;
                            RetireAnalysisJobCts(cts);
                            RestoreAnalysisButtons();
                            HintText.Text = "Exported: " + path
                                + "  ·  " + totalFrames.ToString("N0", CultureInfo.InvariantCulture)
                                + " frames (CSV, full frame resolution"
                                + (_lastPooled != null && _lastPooled.Pooled
                                    ? " — the display was pooled, the file is not" : "")
                                + ")";
                        }));
                    });
                    return;
                }
            }
            catch (Exception ex)
            {
                HintText.Text = "Export failed: " + ex.Message;
            }
        }

        /// <summary>R282i: the window combo's change re-arms the parametric
        /// knobs (β with Kaiser, σ with Gaussian). The re-ANALYSIS stays on
        /// the Analyze button — the STFT's own cadence.</summary>
        private void OnWindowChanged(object sender, SelectionChangedEventArgs e)
        {
            if (WindowCombo == null) return;   // during InitializeComponent
            UpdateParamKnobArmed();
            if (_liveRunning && _liveStreamer != null)
            {
                ApplyLiveWindowParams();
            }
        }

        /// <summary>R282i (his STFT verdict — «توی پنل STFT دوباره این مقدار
        /// بتا و آلفا برای همه پنجره ها فعال اگر قرار مثل همون FFTش بکن»):
        /// the parametric knobs ARM with their owner, exactly like the FFT
        /// panel — β only shapes the KAISER window, σ only the GAUSSIAN; on
        /// any other window the box is genuinely inert (the value is read
        /// but nothing consumes it). An armed knob is obvious, a dead one
        /// is honest.</summary>
        private void UpdateParamKnobArmed()
        {
            if (KaiserBetaBox == null || GaussianSigmaBox == null) return;
            KaiserBetaBox.IsEnabled = WindowCombo != null && WindowCombo.SelectedIndex == 6;
            GaussianSigmaBox.IsEnabled = WindowCombo != null && WindowCombo.SelectedIndex == 7;
        }

        /// <summary>R282k (his verdict: «مقدار آلفا و بتا به صورت ریل
        /// تایم در پنل STFT آپدیت نمیشم و من باید برنامه رو استاپ کنم
        /// دوباره رانش کنم»): the parametric boxes are LIVE — every parse
        /// of β/σ swaps the live streamer's window coefficients, so the
        /// very next frame carries the new shaping (no stop, no restart;
        /// the frame grid N/hop keeps its shape). The offline Analyze
        /// path always read the boxes at click time — nothing to do there.
        /// Mid-typing non-numbers are ignored (the last good window keeps
        /// running); the XAML-load-time TextChanged finds both boxes but
        /// no live session and is a no-op.</summary>
        /// <summary>P2-10 (the audit's debounce item: «UpdateWindow در هر
        /// keystroke کل پنجره را روی UI می‌سازد ... debounce ۱۵۰ms
        /// پیشنهاد می‌شود»): the rebuild walks the FULL coefficient table
        /// (N × WindowFunctions.Value — the parametric kinds pay a BesselI0
        /// PER SAMPLE) on the UI thread; a keystroke burst paid it PER
        /// CHARACTER. THE TRAILING DEBOUNCE (the audit's own 150ms): each
        /// keystroke only RESTARTS the clock; the rebuild runs ONCE, 150ms
        /// after the last keystroke, on the FINAL text — the intermediate
        /// half-typed windows were garbage anyway (they would each have
        /// shaped at most one 100ms frame before being replaced). The
        /// R282k law is untouched: the apply still swaps the coefficients
        /// atomically and the very next frame carries the new shaping.</summary>
        private void OnWindowParamChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (KaiserBetaBox == null || GaussianSigmaBox == null) return;   // still parsing the XAML
            if (!_liveRunning || _liveStreamer == null) return;
            if (_windowParamDebounce == null)
            {
                // P2-10: NORMAL priority — the B6 law (his 229-line bench:
                // a Background timer starves to ZERO fires under the live
                // render load; the Render queue never empties while the
                // waterfall draws, and this debounce would look exactly
                // like the dead box it was built to fix).
                _windowParamDebounce = new System.Windows.Threading.DispatcherTimer(
                    System.Windows.Threading.DispatcherPriority.Normal);
                _windowParamDebounce.Interval = TimeSpan.FromSeconds(WindowParamDebounceSeconds);
                _windowParamDebounce.Tick += OnWindowParamDebounceTick;
            }
            _windowParamDebounce.Stop();   // the trailing edge: the clock restarts on EVERY keystroke
            _windowParamDebounce.Start();
        }

        private void OnWindowParamDebounceTick(object sender, EventArgs e)
        {
            if (_windowParamDebounce != null) _windowParamDebounce.Stop();   // one shot
            ApplyLiveWindowParams();
        }

        /// <summary>P2-10: the debounced apply — the R282k body verbatim
        /// (guards re-checked at FIRE time: the session may have stopped,
        /// the boxes may hold a mid-typing non-number — both no-ops, the
        /// last good window keeps running).</summary>
        private void ApplyLiveWindowParams()
        {
            if (!_liveRunning || _liveStreamer == null) return;
            double beta, sigma;
            if (!double.TryParse((KaiserBetaBox.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out beta)
                || !double.TryParse((GaussianSigmaBox.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out sigma))
            {
                return;   // mid-typing: the last good window keeps shaping the frames
            }
            WindowKind win = SelectedWindow();
            WindowParams wp = BuildWindowParams();
            bool updated1 = _liveStreamer.UpdateWindow(win, wp);
            bool updated2 = _liveStreamer2 != null && _liveStreamer2.UpdateWindow(win, wp);
            bool updated3 = _liveStreamer3 != null && _liveStreamer3.UpdateWindow(win, wp);
            if (updated1 || updated2 || updated3)
            {
                HintText.Text = "Live window updated (" + win + ") \u2014 \u03b2="
                    + wp.KaiserBeta.ToString("0.###", CultureInfo.InvariantCulture)
                    + " \u00b7 \u03c3=" + wp.GaussianSigma.ToString("0.###", CultureInfo.InvariantCulture)
                    + " rides the NEXT frame (the frames already on the waterfall keep their own shaping \u2014 the history is honest).";
            }
        }

        private WindowKind SelectedWindow()
        {
            switch (WindowCombo.SelectedIndex)
            {
                case 0: return WindowKind.Rect;
                case 2: return WindowKind.Hamming;
                case 3: return WindowKind.BlackmanHarris;
                case 4: return WindowKind.FlatTop;
                case 5: return WindowKind.Blackman;      // R240: the family completes
                case 6: return WindowKind.Kaiser;
                case 7: return WindowKind.Gaussian;
                default: return WindowKind.Hann;
            }
        }

        /// <summary>R240: the parametric window boxes (clamped).</summary>
        private WindowParams BuildWindowParams()
        {
            var wp = new WindowParams();
            if (KaiserBetaBox != null)
            {
                double beta;
                if (double.TryParse((KaiserBetaBox.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out beta))
                {
                    wp.KaiserBeta = beta;
                }
            }
            if (GaussianSigmaBox != null)
            {
                double sigma;
                if (double.TryParse((GaussianSigmaBox.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out sigma))
                {
                    wp.GaussianSigma = sigma;
                }
            }
            wp.Clamp();
            return wp;
        }

        private int SelectedSize()
        {
            switch (SizeCombo.SelectedIndex)
            {
                case 0: return 256;
                case 2: return 4096;
                default: return 1024;
            }
        }

        private int SelectedHop(int n)
        {
            switch (HopCombo.SelectedIndex)
            {
                case 0: return Math.Max(1, n / 8);   // R240: 87.5% overlap
                case 2: return n / 2;
                case 3: return n;
                default: return n / 4;
            }
        }

        private static string FormatRate(double value)
        {
            if (value >= 1e6) return (value / 1e6).ToString("F2", CultureInfo.InvariantCulture) + " M";
            if (value >= 1e3) return (value / 1e3).ToString("F1", CultureInfo.InvariantCulture) + " k";
            return value.ToString("F0", CultureInfo.InvariantCulture) + " ";
        }
        // ------------------------------------------------------------------
        // R71: the options-panel dock system (the scope/FFT pattern,
        // proportionate to this instrument: one source deck in the panel;
        // the heatmap owns the centre cell).
        // ------------------------------------------------------------------
        private enum OptionsDockSide { Left, Right, Top, Bottom }

        private OptionsDockSide _optionsDock = OptionsDockSide.Right;
        private GridLength _optionsPanelSize = new GridLength(320);

        private void OnToggleOptionsPanel(object sender, RoutedEventArgs e)
        {
            if (OptionsPanel == null) return;   // during InitializeComponent
            bool open = OptionsPanel.Visibility != Visibility.Visible;
            OptionsPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            OptionsSplitter.Visibility = OptionsPanel.Visibility;
            ApplyOptionsDock();
            OptionsPanelToggle.Content = open ? "\u2715 Options" : "\u2630 Options";
        }

        private void OnDockOptionsLeft(object sender, RoutedEventArgs e) { SetOptionsDock(OptionsDockSide.Left); }
        private void OnDockOptionsRight(object sender, RoutedEventArgs e) { SetOptionsDock(OptionsDockSide.Right); }
        private void OnDockOptionsTop(object sender, RoutedEventArgs e) { SetOptionsDock(OptionsDockSide.Top); }
        private void OnDockOptionsBottom(object sender, RoutedEventArgs e) { SetOptionsDock(OptionsDockSide.Bottom); }

        private void CaptureOptionsPanelSize()
        {
            if (OptionsPanel == null || OptionsPanel.Visibility != Visibility.Visible) return;
            switch (_optionsDock)
            {
                case OptionsDockSide.Left:
                    if (DockLeftCol.ActualWidth > 10) _optionsPanelSize = new GridLength(DockLeftCol.ActualWidth);
                    break;
                case OptionsDockSide.Right:
                    if (DockRightCol.ActualWidth > 10) _optionsPanelSize = new GridLength(DockRightCol.ActualWidth);
                    break;
                case OptionsDockSide.Top:
                    if (DockTopRow.ActualHeight > 10) _optionsPanelSize = new GridLength(DockTopRow.ActualHeight);
                    break;
                case OptionsDockSide.Bottom:
                    if (DockBottomRow.ActualHeight > 10) _optionsPanelSize = new GridLength(DockBottomRow.ActualHeight);
                    break;
            }
        }

        private void SetOptionsDock(OptionsDockSide side)
        {
            if (OptionsPanel == null) return;
            CaptureOptionsPanelSize();
            _optionsDock = side;
            ApplyOptionsDock();
            OptionsDockLeftButton.FontWeight = side == OptionsDockSide.Left ? FontWeights.Bold : FontWeights.Normal;
            OptionsDockRightButton.FontWeight = side == OptionsDockSide.Right ? FontWeights.Bold : FontWeights.Normal;
            OptionsDockTopButton.FontWeight = side == OptionsDockSide.Top ? FontWeights.Bold : FontWeights.Normal;
            OptionsDockBottomButton.FontWeight = side == OptionsDockSide.Bottom ? FontWeights.Bold : FontWeights.Normal;
        }

        private void ApplyOptionsDock()
        {
            if (OptionsPanel == null || OptionsSplitter == null) return;
            bool open = OptionsPanel.Visibility == Visibility.Visible;
            var zero = new GridLength(0);
            var auto = new GridLength(1, GridUnitType.Auto);
            var size = _optionsPanelSize;

            DockLeftCol.Width = zero; DockLeftSplitCol.Width = zero;
            DockRightCol.Width = zero; DockRightSplitCol.Width = zero;
            DockTopRow.Height = zero; DockTopSplitRow.Height = zero;
            DockBottomRow.Height = zero; DockBottomSplitRow.Height = zero;

            bool vertical = _optionsDock == OptionsDockSide.Left || _optionsDock == OptionsDockSide.Right;
            OptionsSplitter.Width = vertical ? 4 : double.NaN;
            OptionsSplitter.Height = vertical ? double.NaN : 4;
            OptionsSplitter.HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            OptionsSplitter.VerticalAlignment = vertical ? VerticalAlignment.Stretch : VerticalAlignment.Center;
            OptionsSplitter.Margin = vertical ? new Thickness(2, 0, 2, 0) : new Thickness(0, 6, 0, 6);

            switch (_optionsDock)
            {
                case OptionsDockSide.Left:
                    Grid.SetRow(OptionsPanel, 2); Grid.SetColumn(OptionsPanel, 0);
                    Grid.SetRow(OptionsSplitter, 2); Grid.SetColumn(OptionsSplitter, 1);
                    if (open) { DockLeftCol.Width = size; DockLeftSplitCol.Width = auto; }
                    break;
                case OptionsDockSide.Right:
                    Grid.SetRow(OptionsPanel, 2); Grid.SetColumn(OptionsPanel, 4);
                    Grid.SetRow(OptionsSplitter, 2); Grid.SetColumn(OptionsSplitter, 3);
                    if (open) { DockRightCol.Width = size; DockRightSplitCol.Width = auto; }
                    break;
                case OptionsDockSide.Top:
                    Grid.SetRow(OptionsPanel, 0); Grid.SetColumn(OptionsPanel, 2);
                    Grid.SetRow(OptionsSplitter, 1); Grid.SetColumn(OptionsSplitter, 2);
                    if (open) { DockTopRow.Height = size; DockTopSplitRow.Height = auto; }
                    break;
                case OptionsDockSide.Bottom:
                    Grid.SetRow(OptionsPanel, 4); Grid.SetColumn(OptionsPanel, 2);
                    Grid.SetRow(OptionsSplitter, 3); Grid.SetColumn(OptionsSplitter, 2);
                    if (open) { DockBottomRow.Height = size; DockBottomSplitRow.Height = auto; }
                    break;
            }
        }

        private void OnRunSpecgramAa3Twin(object sender, RoutedEventArgs e)
        {
            bool twin = Aa3TwinCheck != null && Aa3TwinCheck.IsChecked == true;
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            var ieee = Enf.OcsFFT.Core.Signals.DspPhaseAA1FrontierEngine.RunIeee10InteractiveBenchAa1(3, fault ? 12.0 : 5.5, 0.0);
            string audit = Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine.RunBenchStandardAudit("Spectrogram", twin, fault, 48000.0, 2048.0);
            if (MeasureText != null)
                MeasureText.Text = "[AA3 IEEE 1241 STFT/Gabor] " + ieee.Summary + " | " + audit;
        }

    }
}
