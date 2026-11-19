// =====================================================================
// ENF OcsFFT — App / Views / SpectrogramWindow.xaml.cs
// ---------------------------------------------------------------------------
// Phase 5 stage 5.4: the STFT spectrogram view — a time-frequency heatmap
// over the FFTA-aligned host engine (Core/Fft/StftAnalyzer; frame k covers
// [k·hop, k·hop+N), the FFTA scheduler). Sources (R257, the live law): the
// scope's LIVE stream through the ScopeTapHub (the demo chirp is retired)
// or a .enfcap capture. The chart is the SimpleHeatmapChart façade — this
// file never touches SciChart.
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
        private double _liveFs;
        private Enf.OcsFFT.App.Services.ScopeTapHub.Tap _liveTap;
        private int _liveChannel;
        private long _liveReadPosition;   // the ring cursor: only NEW samples feed the streamer
        private long _liveGapFed;         // P1-4: the gap watermark — the wire holes this session already handed to the streamer's Gap
        private double[] _liveBuffer;     // the reused read buffer (sized to one tick's load)
        private long _liveDropped;        // samples the reader fell behind on (ring wrapped past them)
        private long _liveRunId;          // the run the cursor belongs to (a new run re-zeros it)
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
        private long _liveFirstFrame;
        private bool _liveRunning;
        private const int LiveCapacityFrames = 300;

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
            SpectrogramChart.TimeMarkerMoved += delegate { UpdateMarkerReadout(); UpdateSlice(); HoldViewForMarkerDrag(); };
            SpectrogramChart.FreqMarkerMoved += delegate { UpdateMarkerReadout(); UpdateSlice(); HoldViewForMarkerDrag(); };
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
            LiveChannelCombo.SelectedIndex = 0;
            Closed += delegate { StopLive(); RetireAnalysisJob(); };   // the tap and any in-flight job die with the window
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
                r.CellOffsetSeconds, r.ColumnSeconds, 0.0, r.BinWidthHz);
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
            double ceiling;
            if (!TryParseCeilingBox(out ceiling))
            {
                ceiling = Math.Max(_liveCeilingDb, floor + 20.0);   // auto: keep the run's ceiling
            }
            if (ceiling < floor + 20.0) ceiling = floor + 20.0;
            _liveFloorDb = floor;
            _liveCeilingDb = ceiling;
            ApplyColorRange(floor, ceiling);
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
        }

        // ==================================================================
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
            // R78 (S16-05, his V2 audit): a parsed floor is FINITE or
            // refused by name — NumberStyles.Float accepts "NaN" and
            // "Infinity" and the value rode straight into the slice
            // chart's SetYRange and threw.
            if (double.IsNaN(floor) || double.IsInfinity(floor))
            {
                HintText.Text = "Floor must be a finite number (dB) — NaN/Infinity are refused.";
                return;
            }

            // R257: the REAL live source — the scope's stream through the
            // tap hub (the board carries one session; this window taps the
            // scope, never the wire). Rolling feeds the channel-processed
            // acquired stream; triggered feeds the raw captured windows
            // (the header's Mode says which).
            Enf.OcsFFT.App.Services.ScopeTapRunHeader header =
                Enf.OcsFFT.App.Services.ScopeTapHub.Current;
            _liveChannel = Math.Max(0, LiveChannelCombo.SelectedIndex);
            if (!header.Running || header.Channels <= _liveChannel || header.SampleRateHz <= 0)
            {
                HintText.Text = "No live run to tap — start the oscilloscope first (rolling or triggered).";
                return;
            }
            // GPT-F05 (the one policy): the STFT is a spectrum — a stream
            // the policy refuses a spectrum for (the SUM code statistic)
            // never starts a session. The scope's own chart still draws
            // sum÷K as a MEAN trace and Sigma= carries the signed code sum,
            // not energy — the waterfall is not that stream's surface.
            Enf.OcsFFT.Core.Signals.SpectrumEligibilityVerdict eligibility =
                Enf.OcsFFT.Core.Signals.SpectrumEligibility.Evaluate(header.Provenance);
            if (!eligibility.SpectrumAllowed)
            {
                HintText.Text = eligibility.RepresentationName
                    + " — the STFT is barred for this source: " + eligibility.Reason;
                return;
            }
            _liveEligibilityName = eligibility.RepresentationName;   // GPT-F05: the readout names the stream (never a silent raw claim)
            _liveProvSign = header.Provenance.Signature;   // GPT-F05: the E-2 session rides the provenance signature too
            _liveFs = header.SampleRateHz;
            RetireAnalysisJob();   // R84: the live path takes the screen — an in-flight static walk dies here
            int n = SelectedSize();
            int hop = SelectedHop(n);
            _liveStreamer = new StftStreamer(n, hop, SelectedWindow(), _liveFs,
                BuildWindowParams(), RemoveDcCheck != null && RemoveDcCheck.IsChecked == true);
            _liveRows.Clear();
            _liveFirstFrame = 0;
            _liveDropped = 0;
            _liveRunId = header.RunId;
            // E-2 (the audit's P1-6): the buffer holds ONE SECOND now (the
            // 100 ms shape lost ~36k of 50k samples through a 500 ms stall
            // at 100 kS/s), and the task's drain loop reads until the
            // ring's Written — a stall is repaid in ONE pass, never one
            // tick at a time. The old keep-the-newest clamp is GONE: the
            // loop never sacrifices; only the ring's own wrap can lose
            // data, and that hole is honest (blank rows, P1-3).
            _liveBuffer = new double[(int)Math.Ceiling(_liveFs * 1.0) + 4096];
            // the cursor starts at the ring's NOW — the waterfall begins
            // with the frames that arrive from this moment on
            _liveReadPosition = Enf.OcsFFT.App.Services.ScopeTapHub.Channels[_liveChannel].Written;
            _liveGapFed = _liveReadPosition;   // P1-4: the watermark rides the cursor (a fresh session consumed nothing)
            _liveTap = Enf.OcsFFT.App.Services.ScopeTapHub.Subscribe();

            SpectrogramChart.BeginStream(_liveCapacity, n / 2 + 1,
                hop / _liveFs, _liveFs / n);
            _liveFloorDb = floor;
            _liveCeilingDb = floor + 80.0;   // R258: the data-driven ceiling's start
            ApplyColorRange(floor, _liveCeilingDb);
            // R261: a fresh live run is a fresh VIEW — auto axes, the user's
            // freq band (if any) clamped into the new run's band.
            _viewManual = false;
            if (_freqManual)
            {
                _freqMaxHz = Math.Min(_freqMaxHz, _liveFs / 2);
                if (_freqMaxHz <= _freqMinHz) _freqManual = false;
            }
            // P2-9: the live cells ride the SAME center law as the batch —
            // the first cell's left edge is the offset (N==hop: zero, the
            // old axis bit-identical).
            double liveCellOffset = Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(
                _liveStreamer.FftSize, _liveStreamer.Hop, _liveFs);
            PinAxes(liveCellOffset, liveCellOffset + _liveCapacity * hop / _liveFs,
                _freqManual ? _freqMinHz : 0.0, _freqManual ? _freqMaxHz : _liveFs / 2);
            SpectrogramChart.ShowLegend(true);
            if (MarkerCheck.IsChecked == true)
            {
                // R259: the marker starts at the FIRST frame — the data
                // grows from the first cell's edge; the old capacity-midpoint
                // start sat in the not-yet-arrived future (the slice opened
                // EMPTY). P2-9: the first cell now starts AT the offset.
                SpectrogramChart.AddTimeMarker(liveCellOffset);
                SpectrogramChart.AddFreqMarker(_liveFs / 8.0);
            }

            // The analysis controls would invalidate the stream mid-run.
            AnalyzeButton.IsEnabled = false;
            ExportButton.IsEnabled = false;
            LiveChannelCombo.IsEnabled = false;
            WindowCombo.IsEnabled = false;
            SizeCombo.IsEnabled = false;
            HopCombo.IsEnabled = false;
            // R282h: FloorBox stays ENABLED (his live verdict — the color
            // knobs were frozen for the whole run); the TextChanged handler
            // re-applies the range the moment the number parses.
            LiveButton.Content = "Stop live";

            // E-4 (the B6 priority law, the missed sibling): the live
            // ANALYSIS reader rides NORMAL — above the Render queue. The
            // default constructor is Background, and a WPF dispatcher runs
            // Background items only when the Render queue EMPTIES; a
            // rolling scope keeps a render permanently queued (the
            // composition hook fires per pull), so the Background tick
            // starved to ZERO fires for whole runs — the FFT pane (Normal
            // since B6) kept drawing while this window's waterfall stayed
            // blank (his report). The drain loop + the 1-second buffer
            // (E-2/P1-6) repay whatever the cadence misses.
            _liveTimer = new System.Windows.Threading.DispatcherTimer(
                System.Windows.Threading.DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(100)
            };
            _liveTimer.Tick += OnLiveTick;
            System.Threading.Interlocked.Increment(ref _liveSession);   // E-2 (F-07): a fresh session — a straggler of the previous one never lands
            _liveRunning = true;
            _liveTimer.Start();
            HintText.Text = "Live waterfall · CH" + (_liveChannel + 1).ToString(CultureInfo.InvariantCulture)
                + " · " + (header.Mode ?? "?") + " · " + FormatRate(_liveFs) + "S/s — one frame per "
                + (hop / _liveFs * 1000.0).ToString("F1", CultureInfo.InvariantCulture) + " ms of signal. "
                // GPT-F05: a stream that is not raw is NAMED in the readout —
                // the waterfall is a visualization of the decoded stream.
                + (_liveEligibilityName != "RAW"
                    ? "Source: " + _liveEligibilityName + " — a named visualization of the decoded stream, not a raw waveform's spectrum. "
                    : "")
                + "Drag the amber time marker and the cyan frequency marker; the readout follows.";
            UpdateMarkerReadout();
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
            if (header.RunId != _liveRunId || header.SampleRateHz != _liveFs
                || header.Provenance.Signature != _liveProvSign)   // GPT-F05: a representation change mid-run is a new session too — two representations never share one waterfall
            {
                RebuildLiveSession(header);
            }
            if (_liveBusy) return;
            Enf.OcsFFT.App.Services.ScopeTapChannel ring =
                Enf.OcsFFT.App.Services.ScopeTapHub.Channels[_liveChannel];
            StftStreamer streamer = _liveStreamer;
            double[] buffer = _liveBuffer;
            if (streamer == null || buffer == null || buffer.Length == 0) return;
            if (ring.Written - _liveReadPosition <= 0) return;
            long cursor = _liveReadPosition;
            long gapFed = _liveGapFed;   // P1-4: the gap watermark rides the cursor
            int session = _liveSession;
            _liveBusy = true;
            System.Threading.Tasks.Task.Run(delegate
            {
                // E-2 (F-06/P1-5): the whole worker body rides
                // try/catch/finally — one exception in Feed used to leave
                // _liveBusy true FOREVER (every later tick returned at the
                // guard; the waterfall froze silently).
                long droppedTotal = 0;
                // R92 (S16-04, his V2 report — the live worker's frame
                // budget): at most `capacity` frames BUILT per pass — his
                // own cap. The worker computed EVERY frame of a repaid
                // backlog (~1953 frames/s x 16 KB = ~32 MB/s at 1 MS/s,
                // N=4096, hop=N/8) while the ring evicted all but the
                // last `capacity` UNSEEN; now the excess OLDEST frames
                // are fast-forwarded inside the streamer (their samples
                // pass through without the FFT — Gap-like, the grid
                // advances the full distance) and only the frames that
                // can still be seen earn the FFT. The budget is read
                // ONCE per pass (the window-swap law — a mid-pass depth
                // change never tears it).
                int budgetLeft = _liveCapacity;
                try
                {
                    // E-2 (P1-6): the DRAIN LOOP — read until the ring's
                    // Written; a stall's backlog is repaid in ONE pass,
                    // buffer-load by buffer-load, no tick cadence in between.
                    // P1-4 (the audit's wire-hole item): the read is the
                    // gap-aware one — the ring's own continuity would sew a
                    // wire hole shut (the scope NAMED it: a mark at the
                    // boundary), so the read STOPS at the first unconsumed
                    // mark and the loop hands it to the streamer's Gap: the
                    // staged half-frame dies, the hole's duration becomes
                    // BLANK rows, the axis stays honest. The cursor law is
                    // completed too: the wrap-skip ADVANCES the cursor
                    // (skipped + got — the E-2 shape advanced by got alone
                    // and re-fed the same oldest block, one Gap per pass,
                    // an axis that raced whole screens ahead).
                    while (true)
                    {
                        if (session != _liveSession) return;   // F-07: the session died — the straggler leaves whole
                        long skipped, gapAt, gapMissing;
                        int got = ring.ReadNew(cursor, gapFed, buffer, out skipped, out gapAt, out gapMissing);
                        if (skipped > 0)
                        {
                            // E-2 (P1-3): the ring wrapped past the cursor —
                            // an honest HOLE (the reader fell behind). One
                            // big Gap covers everything below the clamp,
                            // wire holes included — the watermark rises with
                            // the cursor so none of them fires twice.
                            cursor += skipped;
                            gapFed = cursor;
                            droppedTotal += skipped;
                            DeliverLiveHole(session, streamer, skipped);
                        }
                        if (got > 0)
                        {
                            System.Collections.Generic.List<double[]> rows = streamer.Feed(buffer, 0, got, budgetLeft);
                            cursor += got;
                            budgetLeft -= rows.Count;
                            if (budgetLeft < 0) budgetLeft = 0;
                            if (rows != null && rows.Count > 0)
                            {
                                // R92 (S16-04): after a budget fast-forward the
                                // first row sits at the NEW front — the batch's
                                // start is read from the engine's own grid
                                // (FramesEmitted - Count, the Feed docstring's
                                // law), never assumed contiguous with the
                                // previous batch.
                                long feedStart = streamer.FramesEmitted - rows.Count;
                                // R258: the batch's loudest bin — the worker
                                // scans the rows so the UI thread never does
                                // (the ceiling rides it). NaN blanks never lift
                                // it (NaN > x is false).
                                double frameMax = double.NegativeInfinity;
                                for (int i = 0; i < rows.Count; i++)
                                {
                                    double[] row = rows[i];
                                    for (int k = 0; k < row.Length; k++)
                                    {
                                        if (row[k] > frameMax) frameMax = row[k];
                                    }
                                }
                                DeliverLiveBatch(session, new LiveRowBatch(rows, feedStart, false, frameMax));
                            }
                        }
                        if (gapMissing > 0)
                        {
                            // P1-4: a WIRE hole the ring survived — the data
                            // before it is fed, the staged half-frame dies
                            // NOW, and the watermark passes the mark (the
                            // cursor does not move: a hole occupies no fed
                            // samples).
                            DeliverLiveHole(session, streamer, gapMissing);
                            gapFed = gapAt;
                        }
                        if (got <= 0 && gapMissing <= 0 && skipped <= 0) break;
                        if (ring.Written - cursor <= 0) break;   // E-2 (P1-6): the drain ends caught-up (a frontier hole rides the next tick's data)
                    }
                }
                catch (Exception ex)
                {
                    // E-2 (F-06): named, never silent — and the finally
                    // still releases the busy flag.
                    Log.Error("STFT live feed fault (session " + session.ToString(CultureInfo.InvariantCulture) + ")", ex);
                }
                finally
                {
                    long finalCursor = cursor;
                    long finalGapFed = gapFed;
                    long finalDropped = droppedTotal;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (session == _liveSession)
                        {
                            // only the LIVE session moves the cursor — a
                            // dead task's stale cursor would re-feed its
                            // old samples into the rebuilt session.
                            _liveReadPosition = finalCursor;
                            _liveGapFed = finalGapFed;   // P1-4: the watermark lands with the cursor
                            if (finalDropped > 0) _liveDropped += finalDropped;
                        }
                        _liveBusy = false;   // E-2 (F-06): ALWAYS — even when the session died
                    }));
                }
            });
        }

        /// <summary>P1-4/E-2 (the audit's holes, one delivery): hand a
        /// hole — the ring's wrap-skip or a named wire hole — to the live
        /// streamer. The staged half-frame dies (a frame is never sewn
        /// across a hole), the hole's duration becomes BLANK rows (the
        /// axis stays honest), and a capped monster hole forces a fresh
        /// segment (the pre-hole rows must never render adjacent to
        /// it).</summary>
        private void DeliverLiveHole(int session, StftStreamer streamer, long skipped)
        {
            long startFrame = streamer.FramesEmitted;
            System.Collections.Generic.List<double[]> blanks = streamer.Gap(skipped);
            long advanced = streamer.FramesEmitted - startFrame;
            if (blanks.Count > 0)
            {
                DeliverLiveBatch(session, new LiveRowBatch(blanks,
                    streamer.FramesEmitted - blanks.Count,
                    advanced > blanks.Count,
                    double.NegativeInfinity));
            }
        }

        /// <summary>E-2 (F-07): hand one row batch to the UI — it lands
        /// only when the session it was computed for is still the live
        /// one (a stale callback of a dead session never writes).</summary>
        private void DeliverLiveBatch(int session, LiveRowBatch batch)
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (session != _liveSession || !_liveRunning) return;
                AppendLiveRows(batch);
            }));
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
            _liveFs = header.SampleRateHz;
            // GPT-F05: the rebuilt session adopts the new provenance — the
            // signature (the next rebuild's key) and the representation's
            // own name (the readout never claims a raw stream it is not).
            _liveProvSign = header.Provenance.Signature;
            _liveEligibilityName = Enf.OcsFFT.Core.Signals.SpectrumEligibility
                .Evaluate(header.Provenance).RepresentationName;
            int n = SelectedSize();
            int hop = SelectedHop(n);
            _liveStreamer = new StftStreamer(n, hop, SelectedWindow(), _liveFs,
                BuildWindowParams(), RemoveDcCheck != null && RemoveDcCheck.IsChecked == true);
            _liveRows.Clear();
            _liveFirstFrame = 0;
            _liveDropped = 0;
            _liveBuffer = new double[(int)Math.Ceiling(_liveFs * 1.0) + 4096];
            _liveReadPosition = Enf.OcsFFT.App.Services.ScopeTapHub
                .Channels[_liveChannel].Written;
            // P1-4: the fresh session's watermark starts at the cursor —
            // a hole landing exactly AT the frontier is semantically
            // consumed for a FRESH streamer (nothing is staged to sew);
            // anything later fires.
            _liveGapFed = Enf.OcsFFT.App.Services.ScopeTapHub
                .Channels[_liveChannel].Written;
            SpectrogramChart.BeginStream(_liveCapacity, n / 2 + 1,
                hop / _liveFs, _liveFs / n);
            _liveCeilingDb = _liveFloorDb + 80.0;   // R258: the data-driven ceiling restarts with the session
            ApplyColorRange(_liveFloorDb, _liveCeilingDb);
            // R261: a fresh session is a fresh VIEW — the user's freq band
            // (if any) clamped into the new run's band.
            _viewManual = false;
            if (_freqManual)
            {
                _freqMaxHz = Math.Min(_freqMaxHz, _liveFs / 2);
                if (_freqMaxHz <= _freqMinHz) _freqManual = false;
            }
            // R91 (S16-03): the rebuild joins the ONE origin law (the
            // initial go-live and the live scroll already had it).
            double rebuildOff = Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(
                _liveStreamer.FftSize, hop, _liveFs);
            PinAxes(rebuildOff, rebuildOff + _liveCapacity * hop / _liveFs,
                _freqManual ? _freqMinHz : 0.0, _freqManual ? _freqMaxHz : _liveFs / 2);
            HintText.Text = "Live waterfall — new run (CH"
                + (_liveChannel + 1).ToString(CultureInfo.InvariantCulture)
                + " · " + (header.Mode ?? "?") + " · " + FormatRate(_liveFs)
                + "S/s) — the view restarted with the run.";
        }

        private void AppendLiveRows(LiveRowBatch batch)
        {
            System.Collections.Generic.List<double[]> rows = batch.Rows;
            double frameMax = batch.FrameMax;
            // R258: the ceiling only RISES (+6 dB over the loudest frame so
            // far) — monotone, so the palette never flickers frame to frame.
            // R282h: a MANUAL ceiling (the box) pins the palette — the auto
            // rise is suspended while the number holds (his DC-dims-the-
            // waterfall mystery: the auto ceiling rides the DC bin).
            double manualCeiling;
            if (TryParseCeilingBox(out manualCeiling))
            {
                if (Math.Abs(_liveCeilingDb - manualCeiling) > 0.01)
                {
                    _liveCeilingDb = manualCeiling;
                    ApplyColorRange(_liveFloorDb, _liveCeilingDb);
                }
            }
            else if (frameMax != double.NegativeInfinity && frameMax + 6.0 > _liveCeilingDb)
            {
                _liveCeilingDb = Math.Ceiling(frameMax + 6.0);
                ApplyColorRange(_liveFloorDb, _liveCeilingDb);
            }
            if (rows.Count > 0)
            {
                if (batch.ClearFirst)
                {
                    _liveRows.Clear();   // E-2 (P1-3): a capped monster hole — the pre-hole rows never render adjacent to it
                }
                if (_liveRows.Count == 0)
                {
                    _liveFirstFrame = batch.StartFrame;   // E-2: the explicit start (a hole makes the frame index jump)
                }
                else
                {
                    // R92 (S16-04): THE LANDING LAW — a mid-list batch
                    // whose StartFrame lands AHEAD of the retained tail
                    // (the budget's fast-forward: the worker skipped the
                    // frames the ring would evict unseen — the grid
                    // advanced without rows) advances the origin by
                    // exactly the difference, so the rows land at their
                    // TRUE global slots — never a silent time-shift. The
                    // origin never regresses (a stale batch never pulls
                    // the axis back).
                    long landedFrames = _liveFirstFrame + _liveRows.Count;
                    if (batch.StartFrame > landedFrames)
                    {
                        _liveFirstFrame += batch.StartFrame - landedFrames;
                    }
                }
                _liveRows.AddRange(rows);
                int hop = _liveStreamer.Hop;
                while (_liveRows.Count > _liveCapacity)
                {
                    _liveRows.RemoveAt(0);   // ring semantics: the newest stay
                    _liveFirstFrame++;
                }

                // P2-9: the live axis rides the same cell law (the offset
                // centers each cell on its window — batch/live parity).
                double liveOff = Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(
                    _liveStreamer.FftSize, hop, _liveFs);
            double firstTime = _liveFirstFrame * hop / _liveFs + liveOff;
            double lastTime = (_liveFirstFrame + _liveRows.Count) * hop / _liveFs + liveOff;
            if (batch.ClearFirst)
            {
                // GPT-F08: THE MATRIX DIES WITH THE VIEW LIST — the old
                // shape cleared only _liveRows (above) while the chart's
                // internal matrix kept the pre-hole columns; the push below
                // appended the new rows into the OLD matrix and rebound the
                // series at the NEW origin — the dead segment's cells
                // rendered at the new times (a time-shifted ghost). The
                // reset restores the BeginStream blank at the new origin;
                // the push lands from column 0.
                SpectrogramChart.ResetStreamSegment(firstTime);
            }
            SpectrogramChart.PushStreamFrames(rows, firstTime);
                PinLiveAxes(firstTime, lastTime);   // R261: the band rides, a manual view is the user's
                // R259 (ENF's verdict: «اسلاید و اون کپچر زیرش ... یه واری
                // میاد بعدش میره»): the time marker is a FIXED t, but the
                // waterfall scrolls — once the data passed it, the slice
                // went empty FOREVER (the marker sat left of the window).
                // The marker now RIDES: outside the data span, it jumps to
                // the span's centre (drag it anywhere INSIDE and it stays
                // exactly where you put it).
                double? markerT = SpectrogramChart.TimeMarkerPosition;
                if (markerT != null && (markerT.Value < firstTime || markerT.Value > lastTime))
                {
                    SpectrogramChart.AddTimeMarker(0.5 * (firstTime + lastTime));
                }
                UpdateMarkerReadout();
                UpdateSlice();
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
            if (!_liveRunning) return;
            _liveRunning = false;
            System.Threading.Interlocked.Increment(ref _liveSession);   // E-2 (F-07): a straggler task never lands after Stop
            LiveButton.Content = "Run live";
            AnalyzeButton.IsEnabled = true;
            LiveChannelCombo.IsEnabled = true;
            WindowCombo.IsEnabled = true;
            SizeCombo.IsEnabled = true;
            HopCombo.IsEnabled = true;
            FloorBox.IsEnabled = true;
            HintText.Text = "Live stopped — the last " + _liveRows.Count.ToString("N0", CultureInfo.InvariantCulture)
                + " frames stay on screen (Analyze returns to the static view)"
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
                    : "")
                + ".";
            if (_liveStreamer != null && _liveStreamer.RowsAllocated > 0)
            {
                // F-10 (the audit's measure-first step): the allocation
                // census, named in the log — the frames, the crossing rows
                // and their bytes (the sink law serves synchronous
                // consumers at zero; the live path's rows ARE the payload).
                Core.Log.Info("STFT live census (session "
                    + _liveSession.ToString(CultureInfo.InvariantCulture) + "): "
                    + _liveStreamer.FramesEmitted.ToString("N0", CultureInfo.InvariantCulture)
                    + " frames, " + _liveStreamer.RowsAllocated.ToString("N0", CultureInfo.InvariantCulture)
                    + " rows allocated for the UI ("
                    + (_liveStreamer.RowsAllocated * (_liveStreamer.Bins * 8L) / (1024.0 * 1024.0)).ToString("F1", CultureInfo.InvariantCulture)
                    + " MB) — the rows cross threads; F-10's sink law (FeedFrames) serves synchronous consumers at zero.");
            }
        }

        private void OnMarkersChanged(object sender, RoutedEventArgs e)
        {
            // IsChecked="True" in the XAML fires Checked DURING
            // InitializeComponent — before the chart field (the LAST element)
            // exists. Guard: the initial checked state needs no action here;
            // Render/live-start add the markers when there is something to
            // mark (same event-timing class as the R58b tooltip bug).
            if (SpectrogramChart == null) return;
            if (MarkerCheck.IsChecked == true)
            {
                if (_liveRunning)
                {
                    SpectrogramChart.AddTimeMarker(
                        (_liveFirstFrame + _liveRows.Count / 2.0) * _liveStreamer.Hop / _liveFs
                        + Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(
                            _liveStreamer.FftSize, _liveStreamer.Hop, _liveFs));   // P2-9: the cell law
                    SpectrogramChart.AddFreqMarker(_liveFs / 8.0);
                }
                else if (_lastPooled != null)
                {
                    SpectrogramChart.AddTimeMarker(
                        _lastPooled.CellOffsetSeconds
                        + _lastPooled.FrameCount * _lastPooled.HopSeconds / 2.0);   // P2-9: the cell law (the result's own offset — one owner)
                    SpectrogramChart.AddFreqMarker(_lastPooled.SampleRateHz / 4.0);
                }
            }
            else
            {
                SpectrogramChart.RemoveMarkers();
            }
            UpdateMarkerReadout();
            UpdateSlice();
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
            UpdateSlice();   // zoom-linked: the slice's frequency axis follows the heatmap
            // R261: the manual-view law — a view change that is NOT the echo
            // of our own programmatic pin is the USER's zoom/pan: from that
            // moment the live refreshes leave both axes alone (Fit hands
            // them back). The echo check compares all four edges: our own
            // pins update _lastSet* first, so they are recognised.
            if (_viewManual) return;
            double x0, x1, y0, y1;
            if (SpectrogramChart.TryGetVisibleRanges(out x0, out x1, out y0, out y1)
                && (Math.Abs(x0 - _lastSetX0) > 1e-9 || Math.Abs(x1 - _lastSetX1) > 1e-9
                    || Math.Abs(y0 - _lastSetY0) > 1e-9 || Math.Abs(y1 - _lastSetY1) > 1e-9))
            {
                _viewManual = true;
                HintText.Text = "Waterfall view: MANUAL — your zoom is held on every refresh (Fit hands the axes back).";
            }
        }

        /// <summary>R261: pin both axes AND remember the pin (the echo law).</summary>
        private void PinAxes(double x0, double x1, double y0, double y1)
        {
            if (x1 <= x0) x1 = x0 + 1e-6;   // SetAxisRanges refuses an empty span
            if (y1 <= y0) y1 = y0 + 1e-6;
            _lastSetX0 = x0; _lastSetX1 = x1;
            _lastSetY0 = y0; _lastSetY1 = y1;
            SpectrogramChart.SetAxisRanges(x0, x1, y0, y1);
        }

        /// <summary>R261: the live pin — the user's freq band rides it; a
        /// manual view is left completely alone.</summary>
        private void PinLiveAxes(double firstTime, double lastTime)
        {
            if (_viewManual) return;
            double fMin = _freqManual ? _freqMinHz : 0.0;
            double fMax = _freqManual ? _freqMaxHz : _liveFs / 2;
            if (fMax <= fMin) { fMin = 0.0; fMax = _liveFs / 2; }
            PinAxes(firstTime, lastTime, fMin, fMax);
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
            _lastSetY0 = from;   // the echo law: our own pin is recognised
            _lastSetY1 = to;
            SpectrogramChart.SetFreqRange(from, to);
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
            SpectrogramChart.BeginStream(_liveCapacity, n / 2 + 1,
                _liveStreamer.Hop / _liveFs, _liveFs / n);
            // R91 (S16-03): the depth change rides the ONE origin law —
            // BOTH the re-push origin and the axis pins (the anchor is
            // the cell law, never zero: a push at zero under an offset
            // axis would time-shift the whole retained history).
            double depthOff = Enf.OcsFFT.Core.Fft.StftAnalyzer.CellStartOffsetSeconds(
                _liveStreamer.FftSize, _liveStreamer.Hop, _liveFs);
            if (_liveRows.Count > 0)
            {
                SpectrogramChart.PushStreamFrames(_liveRows,
                    depthOff + _liveFirstFrame * _liveStreamer.Hop / _liveFs);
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
            double binHz = 0.0;
            if (t != null)
            {
                if (_liveRows.Count > 0 && _liveStreamer != null)
                {
                    // P2-9: the slice reads the cell the marker sits on —
                    // the same inversion LiveCellDb rides.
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
                            (t.Value - _lastPooled.CellOffsetSeconds) / _lastPooled.ColumnSeconds);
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
                SliceChart.SetLineData(0, barYs, barRate, 8192);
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
                    SliceChart.SetLineData(1, peakYs, barRate, 8192);
                }
                else
                {
                    SliceChart.ClearLine(1);
                }
            }
            else
            {
                // SetLineData builds x = i / rate — for a Hz axis, rate = 1 / binHz.
                SliceChart.SetLineData(0, row, 1.0 / binHz, 8192);
                SliceChart.ClearLine(1);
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
                                SpectrumExport.WriteStftCsvStreaming(recipe.Samples, recipe.SampleRateHz,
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
            if (_liveStreamer.UpdateWindow(SelectedWindow(), BuildWindowParams()))
            {
                var wp = BuildWindowParams();
                HintText.Text = "Live window updated \u2014 \u03b2=" 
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
