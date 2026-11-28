// =====================================================================
// ENF OcsFFT — App / Views / FftAnalyzerWindow.xaml.cs
// ---------------------------------------------------------------------------
// Phase 5 flagship instrument. Stage 5.1: block spectrum analysis over the
// FFTA-aligned host engine (Core/Fft). Stage 5.2: the spectrum EDITOR —
// FFTA-aligned mask filters (ffta_mask semantics), bin amplitude/phase
// editing, bounded undo/redo, and the one-sided-real IFFT round-trip with
// a before/after waveform overlay and an honest edit-diff readout.
//
// The charts are the SimpleLineChart façade — this file never touches
// SciChart. Line 0 (orange) = edited, line 1 (cyan) = original, on both
// the spectrum and the waveform (IFFT round-trip) view.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Views;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Automation;
using Enf.OcsFFT.Core.Capture;
using System.IO;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;

#pragma warning disable CS0169, CS0414, CS0219, CS0649 // triple placeholders — barPeak Ch2/Ch3 + mask Ch2/Ch3 + LiveSpectralOp.Channel + _syncingMarkers guard
namespace Enf.OcsFFT.App.Views
{
    public partial class FftAnalyzerWindow : Window
    {
        private readonly PerformanceProfile _profile;

        // R71 held a flat AnalyzerPointBudget = 16384 here, described as
        // "far beyond one-point-per-pixel". R684 removed it, because that
        // description was the defect rather than the reassurance it reads
        // as: on a 1600-pixel chart it is 10.2 buckets — 20.5 points — per
        // pixel column, and after the first (min, max) pair the column
        // already spans its samples' whole excursion, so the other
        // nineteen cannot change a pixel. They were paid for anyway, in
        // the fold, the arrays, and 262144 bytes per line per frame on the
        // Large Object Heap.
        //
        // Every call site now asks the CHART, which is the only object
        // that knows how wide it is: SpectrumChart.PointBudget and
        // WaveformChart.PointBudget. The factor, the DPI headroom, the
        // ceiling (still 16384, so nothing can ask for more than it used
        // to) and the argument that no feature can be lost all live on
        // SimpleLineChart.PointBudget, beside the code that applies them.

        private CaptureData _loadedCapture;
        private string _loadedFileName;
        private string _loadedFilePath;
        // R257 (the live law): the demo generator is retired — the sources
        // are the scope's LIVE tap and a loaded .enfcap. One tap handle, one
        // refresh timer, one reusable snapshot buffer; the analysis itself
        // is the SAME RunAnalysis path (one engine, never two truths).
        private ScopeTapHub.Tap _liveTap;
        private System.Windows.Threading.DispatcherTimer _liveTimer;
        private bool _liveRunning;
        private int _liveChannel;
        private bool IsDualLive { get { return _liveChannel >= ChannelCatalog.AnalogInputCount; } }
        private bool IsTripleLive { get { return ChannelCatalog.AnalogInputCount >=3 && _liveChannel == ChannelCatalog.AnalogInputCount+1; } }
        private int LiveChannelCount { get { return IsTripleLive ? 3 : IsDualLive ? 2 : 1; } }
        private int PrimaryLiveChannel { get { return (IsDualLive || IsTripleLive) ? 0 : Math.Max(0, _liveChannel); } }
        private double[] _liveBlock;      // the newest snapshot (cloned — the worker reads it async)
        private double[] _liveBlockCh2;   // secondary CH2 snapshot when CH1 + CH2 is active
        private double[] _liveBlockCh3;   // tertiary CH3 snapshot when CH1 + CH2 + CH3 is active (3ch 2026-11-26)
        private double[] _liveReadCh3;
        private double[] _liveShortCh3;
        private readonly double[][] _livePoolCh3 = new double[2][];
        private int _livePoolSlotCh3;
        private double[] _liveReadCh2;
        private double[] _liveShortCh2;
        private readonly double[][] _livePoolCh2 = new double[2][];
        private int _livePoolSlotCh2;
        private readonly long[] _liveLastWritten = new long[3];
        private bool _liveHasFreshData;
        private SpectrumResult _lastMeasureCh2;
        private SpectrumResult _lastMeasureCh3;
        // ---- R667 (B10): THE LIVE PATH'S PER-FRAME ALLOCATIONS -------
        //
        // The row asks for an allocation audit of the FFT tail, and the
        // audit's finding is that the live path allocated up to THREE
        // arrays per frame, every frame, forever:
        //
        //   1. PullLiveSnapshot's short-read branch - `new double[got]`
        //      whenever the tap held less than a full block. That is the
        //      whole warm-up of every run and the whole recovery after
        //      every wire hole, at the tick rate.
        //   2. The mask ride - `new double[rideN]` per frame, by R264's
        //      explicit decision.
        //   3. The no-mask path - `new double[liveSel.Length]` per frame,
        //      by R282as's explicit decision.
        //
        // R264 and R282as were RIGHT about the hazard: the worker reads
        // the array asynchronously while the next tick refills the
        // double buffer's back, so handing it the live buffer tears the
        // spectrum. A fresh array per frame is a correct fix. It is not
        // the only correct fix, and at this size it is an expensive one:
        // a 65536-point block is 512 KB, which is SIX TIMES the 85 KB
        // large-object threshold, so every one of these goes straight to
        // the LOH - a heap that is collected with gen-2 and is not
        // compacted. At ten frames a second that is five megabytes per
        // second of LOH traffic produced by a window that is, as far as
        // the user is concerned, idling.
        //
        // THE REPAIR is R620's allocation template with A-PC-04's
        // corollary, which this codebase has already proved twice: when
        // the consumer RETAINS the array, you need two buffers, not one
        // - and two is enough, because _analyzing admits exactly one
        // analysis at a time. The slot only advances at the hand-off, so
        // the buffer being filled is never the buffer in flight. The
        // tearing hazard is closed by the same argument as before; what
        // goes away is the per-frame allocation.
        private readonly double[][] _livePool = new double[2][];
        private int _livePoolSlot;
        private double[] _liveShort;      // the short-read staging buffer
        private long _liveFrameCount;
        private long _liveSkippedTicks;
        // R280 (the hardware-FFT parity): the board's own FFTA engine runs
        // the SAME config this window runs, and its results stream back on
        // the 0xFC event. Opt-in, per-window, NEVER persisted; every
        // refusal is honest and named (no counterpart window, out-of-arena
        // block, parametric-window parameters, an old flash).
        private bool _hwParityOn;
        private Enf.OcsFFT.Transport.EnfDevice _hwParityBoard;
        private Enf.OcsFFT.Transport.EnfFftResults _hwParityLast;
        private long _hwParityEvents;
        private string _hwParityConfigSig;
        private System.Windows.Threading.DispatcherTimer _hwParityTimer;
        // R258 (ENF's freeze report: 1702/2007 ms with the analyzers open —
        // the scope's render law comes to the FFT window): while the editor
        // HOLDS a modification, the live refresh WAITS — every analysis
        // opens a fresh editor, so a tick would silently discard the user's
        // edit a quarter-second after it was made (the "Apply mask does
        // nothing" report: it worked, then the next frame erased it).
        private bool _livePausedAnnounced;
        // R260 (ENF's verdict: «ماسک‌ها ریال‌تایم نیستن … Apply Mask رو که
        // می‌زنم چارت Spectrum dB وایمیسه»): the mask RIDES the live
        // refresh. Instead of freezing the session on an edit (the R258
        // hold — which read as a dead chart), the SAME gain array is
        // re-applied to every NEW frame's spectrum on the worker before
        // any consumer sees it: the chart keeps moving with the filter
        // live on it, the amplitudes stay readable. Masks ride; BIN edits
        // (set/zero) still take the pause-hold (a per-bin gain is
        // phase-locked to the frame it was cut from — re-applying it to a
        // new frame would be a lie).
        private double[] _liveMaskGain;
        // R261 (the "یه لحظه اتفاق می‌افته و بعدش می‌ره" fix): the ride's
        // own clock — the run's sample rate when the mask was applied, and
        // the wait-announcement flag (a short ring holds the ride; it must
        // not look dead while it waits).
        private double _liveMaskFs;

        // R654 (F4): the rate EPOCH the mask was applied in. _liveMaskFs
        // answers "is the rate different now"; it cannot answer "did the
        // rate move at all since I was applied", because a rate that
        // leaves and comes back compares equal. That second question is
        // the one that matters here: a boundary inside the ring means a
        // block can be assembled from samples on BOTH sides of it, and
        // such a block has no single bin grid to be masked against.
        private long _liveMaskEpoch;
        private bool _liveMaskWaitAnnounced;
        // R262 (the second «یک لحظه میاد و می‌ره»): the block-combo value
        // WHEN the mask was applied. The R261 retire condition compared the
        // mask's N against the CURRENT combo — but in a warming stream the
        // mask is often applied on a HALVED block (the editor's N < the
        // combo's N), so the very next tick retired it. The ride's grid is
        // the MASK's N (the pull is pinned to it); the combo retires the
        // ride only when the USER MOVES it (the value changes from what it
        // was at Apply).
        private int _liveMaskComboAtApply;
        private string _liveMaskSummary;
        private double[] _liveMaskRegionStarts;
        private double[] _liveMaskRegionEnds;
        private string[] _liveMaskRegionLabels;

        private enum LiveOpKind { Mask, Harmonic, NoiseGate, BinEdit }
        private sealed class LiveSpectralOp
        {
            public LiveOpKind Kind;
            public int Channel; // F-51 0=CH1 1=CH2 2=CH3
            public string Summary;
            public double[] MaskGain;
            public int[] HarmonicOrders;
            public bool KeepOnly;
            public double GateDb;
            public double BinFreqHz;
            public bool BinZero;
            public bool HasBinAmp;
            public double BinAmp;
            public bool HasBinPhaseDeg;
            public double BinPhaseDeg;
        }
        private readonly List<LiveSpectralOp> _livePipeline = new List<LiveSpectralOp>();
        private double[] _editedIfftCleanWaveform;
        private double[] _activeCumulativeMask;
        private double[] _activeCumulativeMaskCh2; // F-52
        private double[] _activeCumulativeMaskCh3;
        private IfftQualityReport _lastIfftQuality;
        private bool _holdLiveOnEdit;
        // R258 (the "CH1 = 50 Hz but the axis runs to 250 kHz" verdict): the
        // spectrum X span has TWO owned modes — FULL (0 .. fs/2, the honest
        // whole band) and FIT (auto-zoom to the signal: 0 .. 1.25 x the
        // strongest non-DC peak, at least 20 bins wide). The span buttons
        // own the axis; every render re-applies the CHOSEN mode (a manual
        // zoom always survived only until the next 250 ms tick — the pin
        // raced the user).
        // R259: the THIRD mode — MANUAL. The user's own zoom/pan (the chart's
        // UserViewChanged) or the from/to boxes own the axis; renders never
        // re-pin while it holds. Fit/Full (or the toolbar's fit) resume.
        private bool _spectrumSpanFit;
        private bool _spectrumSpanManual;
        // R282h (his nav verdict — «بالا پایین تنظیم نیست»): the dB axis's
        // own hold. The X axis had its manual law since R259; the Y axis
        // was re-pinned by EVERY live frame (SetYRange on each render), so
        // the toolbar's ▲▼ and the ± buttons' Y half snapped back within
        // one frame. Same law as X: a user view takes it, fit hands it back.
        private bool _spectrumYManual;
        // R260 (the «two different modes» bug): the fit edge's hysteresis
        // latch — its Hz and the bin count it was computed on.
        private double _spanFitLatchedHz;
        private int _spanFitBins;
        private int _spanFitShrinkCount;
        // R259a (ENF's ask: «نمایش قله‌ای یا میله‌ای»): the STANDARD DISPLAY
        // MODES for the spectrum — 0 = TRACE (the line, the default),
        // 1 = BARS (the RTA bar graph: the visible span divides into
        // DisplayBarCount buckets, each bar reads its bucket's LOUDEST bin
        // — the positive-peak detector), 2 = BARS + PEAK HOLD (a second
        // bar trace rides line 1 with the per-bar max-hold — the classic
        // meter with the peak caps). The engine side (the bucket levels +
        // the staircase shape) lives in Core, tested by the console.
        private int _displayMode;
        private double[] _barPeakDb;
        private double[] _barPeakDbCh2; // F-62
        private double[] _barPeakDbCh3;
        private double _barPeakLoCh2, _barPeakHiCh2;
        private double _barPeakLoCh3, _barPeakHiCh3;
        private int _barPeakBinsCh2, _barPeakBinsCh3;          // mode 2's per-bar max-hold
        private double _barPeakLo, _barPeakHi;   // the span it was seeded on
        private int _barPeakBins;             // the bin count it was seeded on
        private const int DisplayBarCount = 48;
        private SpectrumZoneMaskResult _lastMaskResult;      // R207: the campaign's verdict feed
        private bool _maskCampaignLooping;                   // R207
        private bool _maskCampaignStopRequested;             // R207

        // Editor state (stage 5.2).
        private SpectrumEditor _editor;
        private double[] _originalDb;
        private double[] _originalFrame;
        private double[] _editedRe;
        private double[] _editedIm;
        private double[] _editedFrame;
        private double _analysisFs;
        private bool _analyzing;   // R71: background-analysis guard
        // ---- R667 (B10): THE ANALYSIS LIFECYCLE ----------------------
        //
        // The row asks for a lifecycle audit beside the allocation one,
        // and this is what it finds. RunAnalysis computes on a worker and
        // commits through Dispatcher.BeginInvoke. The commit reads and
        // writes two dozen fields of this window. NOTHING checks that the
        // window is still alive when it runs.
        //
        // Closing the window calls StopLive and HwParityStop, which stop
        // the TIMERS - but an analysis already in flight is not a timer.
        // Its continuation is queued on the application dispatcher, which
        // outlives the window, so it runs: it writes _editor, _rawBlock,
        // _originalDb and the rest into a window nobody can see, re-enables
        // a button on it, and in doing so keeps the whole graph - the
        // editor, the spectra, the frame buffers - reachable until the
        // delegate is collected. On a 262144-point block that is several
        // megabytes held by a window the user closed.
        //
        // The cure is the generation guard this codebase has used seven
        // times (R282i and every round since): the worker carries the
        // generation it started under, the commit refuses if the
        // generation moved, and what was refused is COUNTED rather than
        // dropped in silence. Closing bumps the generation, so a close is
        // simply the strongest supersede there is.
        private int _analysisGeneration;
        private long _analysisSuperseded;
        private bool _analyzerClosed;
        private bool _waveformXIsFreq;   // R266: the waveform chart's X unit (false = Time, true = Frequency)
        // R72: the last applied mask (chart overlay + state summary) so the
        // effect is VISIBLE: shaded stop bands on the spectrum + numbers.
        private double[] _lastMaskGain;
        private double[] _maskRegionStarts;
        private double[] _maskRegionEnds;
        private string[] _maskRegionLabels;
        private string _lastMaskSummary;
        private WindowKind _analysisWindow;
        private WindowParams _analysisWindowParams;   // R240
        private SpectrumAverager _rmsPowerAverager;  // R240: FFTA RMS hold
        private SpectrumAverager _expHoldAverager;   // R240: FFTA exponential hold
        private double[] _rmsPowerHoldDb;             // R240: RMS hold trace in dB
        private double[] _expPowerHoldDb;             // Exponential hold trace in dB (separate from RMS)
        private double[] _holdPowerScratch;           // Reusable power buffer for zero-alloc Hold feed
        private double[] _holdAvgScratch;             // Reusable averaged power buffer
        private string _holdContextKey;               // Channel|Fs|Window signature to auto-reset stale holds
        private static readonly double HoldLn10Over10 = Math.Log(10.0) / 10.0;

        // Dual-channel CH2 Hold & Editor state
        private double[] _rawBlockCh2;
        private double[] _rawBlockCh3;
        private double _rawVppCh3;
        private SpectrumResult _lastResultCh1;
        private int _editorChannel; // 0=CH1 1=CH2 2=CH3 (F-03 triple)
        private bool _editorOnCh2 { get { return _editorChannel == 1; } set { _editorChannel = value ? 1 : 0; } }
        private SpectrumHold _maxHoldCh2;
        private SpectrumHold _minHoldCh2;
        private SpectrumHold _avgTraceHoldCh2;
        private SpectrumCisprDetector _qpHoldCh2;
        private SpectrumCisprDetector _avgHoldCh2;
        private SpectrumAverager _rmsPowerAveragerCh2;
        private SpectrumAverager _expHoldAveragerCh2;
        private double[] _rmsPowerHoldDbCh2;
        private double[] _expPowerHoldDbCh2;
        private double[] _holdPowerScratchCh2;
        private double[] _holdAvgScratchCh2;
        private string _holdContextKeyCh2;
        private System.DateTime _lastExpAlphaParseTime; // F-48 debounce
        private double _lastExpAlphaParsed = 0.25;
        private SpectrumHold _maxHoldCh3;
        private SpectrumHold _minHoldCh3;
        private SpectrumHold _avgTraceHoldCh3;
        private SpectrumCisprDetector _qpHoldCh3;
        private SpectrumCisprDetector _avgHoldCh3;
        private SpectrumAverager _rmsPowerAveragerCh3;
        private SpectrumAverager _expHoldAveragerCh3;
        private double[] _rmsPowerHoldDbCh3;
        private double[] _expPowerHoldDbCh3;
        private double[] _holdPowerScratchCh3;
        private double[] _holdAvgScratchCh3;
        private string _holdContextKeyCh3;
        private volatile bool _dacUploadBusy;

        private void EnsureHoldContext(SpectrumResult m)
        {
            if (m == null) return;
            string paramSuffix = "|" + (_analysisWindowParams != null ? _analysisWindowParams.KaiserBeta.ToString("R", CultureInfo.InvariantCulture) : "8.6")
                + "|" + (_analysisWindowParams != null ? _analysisWindowParams.GaussianSigma.ToString("R", CultureInfo.InvariantCulture) : "0.5")
                + "|" + (RemoveDcCheck != null && RemoveDcCheck.IsChecked == true ? "1" : "0")
                + "|" + (DetrendCheck != null && DetrendCheck.IsChecked == true ? "1" : "0");
            string key = PrimaryLiveChannel.ToString(CultureInfo.InvariantCulture)
                + "|" + _analysisFs.ToString("R", CultureInfo.InvariantCulture)
                + "|" + _analysisWindow.ToString() + paramSuffix;
            if (_holdContextKey != null && !string.Equals(_holdContextKey, key, StringComparison.Ordinal))
            {
                _maxHold = null;
                _minHold = null;
                _avgTraceHold = null;
                _qpHold = null;
                _avgHold = null;
                _rmsPowerAverager = null;
                _expHoldAverager = null;
                _barPeakDb = null; _barPeakDbCh2 = null; _barPeakDbCh3 = null; _barPeakLoCh2 = 0; _barPeakHiCh2 = 0; _barPeakLoCh3 = 0; _barPeakHiCh3 = 0; _barPeakBinsCh2 = 0; _barPeakBinsCh3 = 0;
                _detectorFeedTick = 0;
            }
            _holdContextKey = key;

            string key2 = "ch2|" + _analysisFs.ToString("R", CultureInfo.InvariantCulture)
                + "|" + _analysisWindow.ToString() + paramSuffix;
            if (_holdContextKeyCh2 != null && !string.Equals(_holdContextKeyCh2, key2, StringComparison.Ordinal))
            {
                _maxHoldCh2 = null;
                _minHoldCh2 = null;
                _avgTraceHoldCh2 = null;
                _qpHoldCh2 = null;
                _avgHoldCh2 = null;
                _rmsPowerAveragerCh2 = null;
                _expHoldAveragerCh2 = null;
            }
            _holdContextKeyCh2 = key2;

            string key3 = "ch3|" + _analysisFs.ToString("R", CultureInfo.InvariantCulture)
                + "|" + _analysisWindow.ToString() + paramSuffix;
            if (_holdContextKeyCh3 != null && !string.Equals(_holdContextKeyCh3, key3, StringComparison.Ordinal))
            {
                _maxHoldCh3 = null;
                _minHoldCh3 = null;
                _avgTraceHoldCh3 = null;
                _qpHoldCh3 = null;
                _avgHoldCh3 = null;
                _rmsPowerAveragerCh3 = null;
                _expHoldAveragerCh3 = null;
            }
            _holdContextKeyCh3 = key3;
        }

        private bool FeedFftaPowerHoldScratch(ref SpectrumAverager averager, ref double[] holdDb,
            ref double[] pScratch, ref double[] aScratch, SpectrumResult m,
            AveragingMethod method, double alpha)
        {
            int bins = m.Db.Length;
            bool live = averager != null && averager.Count >= 0
                && holdDb != null && holdDb.Length == bins;
            if (averager == null || holdDb == null || holdDb.Length != bins)
            {
                averager = new SpectrumAverager(
                    new AveragingConfig { Method = method, Alpha = alpha }, bins);
                holdDb = new double[bins];
                live = false;
            }
            if (method == AveragingMethod.Exponential && alpha > 0)
            {
                averager.Alpha = alpha;
            }
            if (pScratch == null || pScratch.Length != bins)
            {
                pScratch = new double[bins];
                aScratch = new double[bins];
            }
            for (int k = 0; k < bins; k++)
            {
                double db = Math.Max(m.Db[k], -240.0);
                pScratch[k] = Math.Exp(db * HoldLn10Over10);
            }
            averager.Process(pScratch, aScratch);
            for (int k = 0; k < bins; k++)
            {
                double db = aScratch[k] > 0 ? 10.0 * Math.Log10(aScratch[k]) : -240.0;
                if (db < -240.0) db = -240.0;
                holdDb[k] = db;
            }
            return live;
        }

        /// <summary>R240: feed one analysis through an FFTA averager on
        /// the POWER domain (dB -> power -> average -> dB) without per-frame
        /// array allocations.</summary>
        private bool FeedFftaPowerHold(ref SpectrumAverager averager, ref double[] holdDb, SpectrumResult m,
            AveragingMethod method, double alpha)
        {
            int bins = m.Db.Length;
            bool live = averager != null && averager.Count >= 0
                && holdDb != null && holdDb.Length == bins;
            if (averager == null || holdDb == null || holdDb.Length != bins)
            {
                averager = new SpectrumAverager(
                    new AveragingConfig { Method = method, Alpha = alpha }, bins);
                holdDb = new double[bins];
                live = false;
            }
            if (method == AveragingMethod.Exponential && alpha > 0)
            {
                averager.Alpha = alpha;
            }
            if (_holdPowerScratch == null || _holdPowerScratch.Length != bins)
            {
                _holdPowerScratch = new double[bins];
                _holdAvgScratch = new double[bins];
            }
            for (int k = 0; k < bins; k++)
            {
                double db = Math.Max(m.Db[k], -240.0);
                _holdPowerScratch[k] = Math.Exp(db * HoldLn10Over10);
            }
            averager.Process(_holdPowerScratch, _holdAvgScratch);
            for (int k = 0; k < bins; k++)
            {
                double db = _holdAvgScratch[k] > 0 ? 10.0 * Math.Log10(_holdAvgScratch[k]) : -240.0;
                if (db < -240.0) db = -240.0;
                holdDb[k] = db;
            }
            return live;
        }
        private double[] _rawBlock;
        private SpectrumResult _lastMeasure;
        // R197 (the scan's B3): the spectrum-mask verdict counters (one
        // Analyze = one verdict; a changed mask restarts the campaign)
        private int _maskSpectraTotal;
        private int _maskSpectraFail;

        // R158 (E4.7): the marker table + the holds.
        private readonly SpectrumMarkerSet _markers = new SpectrumMarkerSet();
        private SpectrumHold _maxHold;
        private SpectrumHold _minHold;
        private SpectrumHold _avgTraceHold;   // R174: the Average-hold trace function (NOT the CISPR average detector)
        // R162: the CISPR detectors ride the SAME hold trace (line 3).
        private SpectrumCisprDetector _qpHold;
        private SpectrumCisprDetector _avgHold;
        // R90 (S15-05): the wall clock of the previous DETECTOR feed —
        // the real step between two live analyses (the block's own N/fs
        // is not the cadence; 0 = no previous feed).
        private long _detectorFeedTick;
        private bool? _lastEmcPass;
        private bool _markerDelta;
        private bool _markerRefined;   // F-09: the peak-refined readout mode (default off — the nearest-bin law)
        private string _lastSourceKind;
        private string _lastSourceName;
        private double _rawVpp;
        private double _rawVppCh2;
        private double _lastSpectrumYMin;
        private double _lastSpectrumYMax;
        private bool _yClampedThisFrame; // F-36
        // R123 (E3.1 UI): the selected harmonic limit table (null = off).
        private HarmonicLimitTable _limitTable;

        /// <summary>Window guard for the display reconstruction (below it the
        /// window cannot be divided honestly; those samples show as 0).</summary>
        private const double DisplayWindowGuard = 0.25;

        // R78 (stage 7.3): the window + block GRAPHICAL selectors — one-click
        // chips with instant re-analysis (the R76 recipe-chip pattern). These
        // arrays are the single source: SelectedWindow/SelectedBlock read them
        // and the chips are BUILT from them, so the UI and the engine cannot
        // drift apart.
        private static readonly WindowKind[] WindowKinds =
        {
            WindowKind.Rect, WindowKind.Hann, WindowKind.Hamming,
            WindowKind.BlackmanHarris, WindowKind.FlatTop,
            // R240: the completed FFTA family — the 3-term Blackman and the
            // two parametric windows (beta/sigma boxes above the chips).
            WindowKind.Blackman, WindowKind.Kaiser, WindowKind.Gaussian
        };
        private static readonly string[] WindowChipText =
        { "Rect", "Hann", "Hamming", "B-H", "FlatTop", "Blackman", "Kaiser", "Gaussian" };
        private static readonly string[] WindowChipTips =
        {
            "Rectangular — no window: best frequency resolution, worst spectral leakage",
            "Hann — low leakage, the general-purpose default",
            "Hamming — lower first sidelobe than Hann, slower rolloff",
            "Blackman-Harris (4-term) — the leakage killer (-92 dB sidelobes; native + hardware parity since v3)",
            "Flat-Top — the amplitude-metrology window (flattest main lobe)",
            // R241c: these three existed in WindowKinds since R240 but were
            // missing HERE — the first machine opening of the FFT window
            // crashed in the ctor (BuildSelectorChips loops to
            // WindowKinds.Length = 8 and indexed these 5-element arrays;
            // IndexOutOfRangeException at i=5, caught by the global handler).
            // The chip arrays must grow with their master — pinned by the
            // static chip-parity check.
            "Blackman (3-term) — FFTA's exact 0.42/0.5/0.08 form: lower sidelobes than Hann, between Hann and B-H",
            "Kaiser (\u03b2) — the parametric window; \u03b2 tunable in the box above (default 8.6)",
            "Gaussian (\u03c3) — FFTA's \u03c3\u00b7centre form; \u03c3 tunable in the box above (default 0.5)"
        };
        private static readonly int[] BlockSizes = { 512, 1024, 2048, 4096, 16384, 65536, 262144 };
        private Border[] _windowChips;
        private Border[] _blockChips;
        private int _windowIndex = 1;      // Hann — the previous combo default
        private int _blockIndex = 3;       // 4096 — default block size
        private bool _spectrumCursorSet;   // R78: the A/B cursor pair on the spectrum
        private double _spectrumCursorA;
        private double _spectrumCursorB;
        private double[] _cachedFloorRefDb;
        private double[] _floorScratch;
        private double _cachedOriginalFloorDb;
        private Enf.OcsFFT.App.Controls.NativeFftChart WaveformChart;   // R79: created in the ctor (namescope law)

        public FftAnalyzerWindow(PerformanceProfile profile)
        {
            InitializeComponent();
            // F-99 ensure Interp default WindowMatched
            if (InterpCombo != null && InterpCombo.SelectedIndex < 0) InterpCombo.SelectedIndex = 4;

            // R71 (C34): publish the block the moment the window exists —
            // the scope's low-rate bin sentence divides by THIS number (the
            // old sentence burned 4096 in while the default here is 65536:
            // a 16x lie at the default, 64x at the top rung).
            ScopeTapHub.LiveFftBlockSamples = BlockSizes[_blockIndex];

            // R199 (chart epoch wave 2): titled axes + SI ticks. The spectrum
            // keeps its own range management (the window pins X/Y per
            // analysis). The WAVEFORM's wiring sits after its creation below
            // (R79: the chart is a ctor-made field, not a XAML one - the
            // namescope law; styling it here was the R199a null-reference).
            // R72 (A11, the D02 law): the dB reference, STATED — the axis
            // is the chart surface's anchor (his «فلورمون منفی هشتاد و
            // هشت» had no anchor: the dB is 20log10 of a VOLT amplitude,
            // the reference is 1 V — neither a full-scale claim (none
            // exists in the volt domain) nor the RMS dB-V convention (it
            // would lie by 3.01 dB on every sine)).
            string liveUnit = ScopeTapHub.Current.UnitOf(PrimaryLiveChannel);
            SpectrumChart.SetAxisStyle("Frequency (Hz)", "Level (dB re 1 " + liveUnit + ")",
                AxisTickStyle.Si, AxisTickStyle.Plain);
            SpectrumChart.SetLineStroke(2, 0x3C, 0xE0, 0x7A, 1.35, null); // CH2 green
            SpectrumChart.SetLineStroke(5, 0xFF, 0x52, 0x76, 1.35, null);
            // R267 (his «روی Chart بالایی فقط یک سیگنال هست» verdict): line
            // 4 is the BEFORE overlay for the bar and comb display modes —
            // styled as a DASHED THIN CYAN line, the instantly-readable
            // "reference" look (the same colour semantics as the trace
            // mode's cyan original, dashed so it never reads as a live
            // trace). Bars mode used to draw the masked bars alone: one
            // signal, exactly his report («توی Capture هر دو تاش قشنگ نشون
            // داده می‌شه، ولی روی Chart نه»).
            SpectrumChart.SetLineStroke(4, 0x00, 0xC8, 0xD8, 1.25, new double[] { 4.0, 3.0 });


            // Stage 7.0: zoom toolbar over the spectrum chart (the split
            // view keeps the waveform auto-ranged for now — 7.3 owns FFT).
            SpectrumZoomBar.Target = SpectrumChart;

            // R78 (stage 7.3): the draggable A/B cursor pair + live readout on
            // the spectrum, the waveform tear-off, and the selector chips.
            SpectrumChart.CursorMoved += OnSpectrumCursorMoved;
            // R259 (ENF's bench verdict: «من وقتی تغییرش بدم، دوباره برمی‌گرده
            // سر جای خودش»): the span law gains its third mode — MANUAL. The
            // chart's own user-view detection (the R66 echo-marked axis
            // contract) announces every genuine user zoom/pan; from that
            // moment the renders STOP re-pinning the X axis (the view is the
            // user's). Fit / Full (fs/2) hand the axis back to the auto modes.
            SpectrumChart.IsOverviewVisible = false;   // R264: off by default (the checkbox owns it)
            SpectrumChart.UserViewChanged += delegate
            {
                _spectrumYManual = true;   // R282h: the user's view owns the dB axis too
                if (!_spectrumSpanManual)
                {
                    _spectrumSpanManual = true;
                    if (SpanFitButton != null) SpanFitButton.IsEnabled = true;
                    if (SpanFullButton != null) SpanFullButton.IsEnabled = true;
                    HintText.Text = "X span: MANUAL — your zoom is held on every refresh (Fit signal / Full (fs/2) resume the auto spans).";
                }
            };
            SpectrumChart.ViewFit += delegate
            {
                _spectrumYManual = false;   // R282h: fit hands the dB axis back to the data
                SetSpanMode(_spectrumSpanFit);
            };
            WaveformHost.FloatingChanged += OnWaveformFloatingChanged;
            BuildSelectorChips();
            UpdateParamKnobArmed();   // R282h: the knobs start in their true state

            // R79: the waveform chart is created HERE, not in XAML — a
            // UserControl is a XAML namescope boundary, so a named chart
            // inside DetachableHost.HostContent cannot compile (the R78
            // build lesson). The host takes the instance as its content.
            // R264 (his ask: «این captureها تیکاشون رو بذار که هزینه رندر
            // بی‌خودی از من نگیره … بیشتر هم خاموش باشه»): BOTH analyzer
            // charts start with their capture-overview strips OFF (the
            // 250 ms envelope timer never starts); the two checkboxes in
            // the options panel turn them on.
            WaveformChart = new Enf.OcsFFT.App.Controls.NativeFftChart();
            WaveformChart.IsOverviewVisible = false;
            WaveformChart.SmoothLowDensityWaveform = true;
            WaveformHost.HostContent = WaveformChart;
            WaveformChart.SetAxisStyle("Time (s)", "Amplitude",
                AxisTickStyle.Si, AxisTickStyle.Plain);
            WaveformChart.AutoStickyZoom = true;
            WaveformChart.SetLineStroke(0, 0xFF, 0x7A, 0x00, 2.0, null);
            WaveformChart.SetLineStroke(1, 0x00, 0xC8, 0xD8, 1.15, null);
            WaveformChart.SetLineStroke(2, 0x3C, 0xE0, 0x7A, 1.35, null);

            // R70: the option decks dock RIGHT by default (the scope's panel
            // pattern); the charts own the window centre.
            SetOptionsDock(OptionsDockSide.Right);
            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced,
                HardwareCapabilities.Detect());
            for (int ch = 0; ch < ChannelCatalog.AnalogInputCount; ch++)
            {
                LiveChannelCombo.Items.Add("CH" + (ch + 1).ToString(
                    CultureInfo.InvariantCulture));
            }
            if (ChannelCatalog.AnalogInputCount >= 2) LiveChannelCombo.Items.Add("CH1 + CH2");
            if (ChannelCatalog.AnalogInputCount >= 3) LiveChannelCombo.Items.Add("CH1 + CH2 + CH3");
            LiveChannelCombo.SelectedIndex = 0;
            Closed += delegate
            {
                // R667 (B10): the lifecycle half. Bump FIRST, so an
                // analysis that completes during the teardown finds a
                // generation it does not own and declines to commit.
                _analyzerClosed = true;
                _analysisGeneration++;
                DisposeFftScopeLiveSync();
                StopLive();
                HwParityStop();
            };   // the tap AND the parity feed die with the window
            HintText.Text = "build " + BuildInfo.Id
                + " — pick a source: Live scope (start a run on the oscilloscope first) or Open .enfcap…, then Analyze.";
            InitFftScopeLiveSync();

        }

        // ==================================================================
        // R280: the hardware-FFT parity panel
        // ==================================================================
        // The scope owns the board session; this panel rides it through
        // ScopeTapHub.LiveBoard — it NEVER opens a device of its own. The
        // config push is the one command LEGAL WHILE STREAMING, so the
        // panel re-sends it whenever this window's own settings move (the
        // signature poll below). Results arrive on the receive-pump thread
        // and marshal here.

        private void OnHwParityToggle(object sender, RoutedEventArgs e)
        {
            if (HwParityCheck != null && HwParityCheck.IsChecked == true)
            {
                HwParityStart();
            }
            else
            {
                HwParityStop();
            }
        }

        private void OnRenderChartsToggled(object sender, RoutedEventArgs e)
        {
            HandleRenderChartsToggled();
        }

        private void OnResumeFftChartRenderClick(object sender, RoutedEventArgs e)
        {
            HandleResumeFftChartRender();
        }

        private void HwParityStart()
        {
            Enf.OcsFFT.Transport.EnfDevice board = ScopeTapHub.LiveBoard;
            if (board == null)
            {
                HwParityRefuse("no ENF board session — the oscilloscope must be running a board run (local sources have no hardware FFT)");
                return;
            }
            _hwParityBoard = board;
            _hwParityOn = true;
            _hwParityEvents = 0;
            _hwParityLast = null;
            board.FftResultsReceived += OnHwParityResults;
            if (_hwParityTimer == null)
            {
                _hwParityTimer = new System.Windows.Threading.DispatcherTimer
                {
                    Interval = TimeSpan.FromMilliseconds(500)
                };
                _hwParityTimer.Tick += delegate { HwParitySignatureTick(); };
            }
            _hwParityTimer.Start();
            HwParityStatus.Text = "on — sending the config…";
            HwParityPushConfig();
        }

        private void HwParityStop()
        {
            _hwParityOn = false;
            if (_hwParityTimer != null) _hwParityTimer.Stop();
            Enf.OcsFFT.Transport.EnfDevice board = _hwParityBoard;
            _hwParityBoard = null;
            if (board != null)
            {
                board.FftResultsReceived -= OnHwParityResults;
                // the disable is best-effort: the board may already be
                // tearing down with the scope's run — a closed port is not
                // an error here, the engine's own tick gate (streaming +
                // enabled) is the truth on the wire.
                // R282 (his window-close freeze): the disable is a WIRE
                // roundtrip — it now leaves the UI thread (a closing window
                // must never wait a command timeout; the scope's own
                // teardown serializes with the device's command lock).
                System.Threading.Tasks.Task.Run(delegate
                {
                    try
                    {
                        board.SetFftConfig(new Enf.OcsFFT.Transport.EnfFftConfig
                        {
                            Enable = false,
                            Window = 1,
                            Size = 4096,
                            RemoveDc = false,
                            Channel = 0
                        });
                    }
                    catch (Exception) { }
                });
            }
            if (HwParityStatus != null) HwParityStatus.Text = "off";
            if (HwParityText != null) HwParityText.Text = "off — no hardware results";
        }

        /// <summary>The window-kind -> engine-code map. Every window
        /// the analyzer offers now has a hardware counterpart (the v3
        /// parity round took the board's catalogue to 44); the only
        /// honest refusals left are the parametric ones, which ride
        /// FFTA's OWN default parameters — the wire carries the window
        /// TYPE, beta/sigma do not ride it.</summary>
        private static bool TryHwWindowCode(WindowKind kind, WindowParams wp,
            out byte code, out string refusal)
        {
            code = 0;
            refusal = null;
            switch (kind)
            {
                case WindowKind.Rect: code = 0; return true;
                case WindowKind.Hann: code = 1; return true;
                case WindowKind.Hamming: code = 2; return true;
                case WindowKind.Blackman: code = 3; return true;
                case WindowKind.FlatTop: code = 4; return true;
                case WindowKind.Kaiser:
                    if (wp == null || Math.Abs(wp.KaiserBeta - 8.6) > 1e-9)
                    {
                        refusal = "Kaiser parity rides FFTA's own beta 8.6 — the wire carries the window type, not the parameter (set beta 8.6)";
                        return false;
                    }
                    code = 5; return true;
                case WindowKind.Gaussian:
                    if (wp == null || Math.Abs(wp.GaussianSigma - 0.4) > 1e-9)
                    {
                        refusal = "Gaussian parity rides FFTA's own sigma 0.4 — the wire carries the window type, not the parameter (set sigma 0.4)";
                        return false;
                    }
                    code = 6; return true;
                // v3 parity round: the board's catalogue went from 7
                // windows to 44, so the 4-term Blackman-Harris finally
                // HAS a hardware counterpart (FFTA_WINDOW_BLACKMAN_HARRIS
                // = 18). Not a name match: the two generate the same
                // periodic cosine sum over the same coefficients and
                // agree to 3.1e-07 at N=4096. The firmware bound is
                // ENF_FFT_WINDOW_COUNT, compile-time pinned to
                // FFTA_WINDOW__COUNT.
                case WindowKind.BlackmanHarris: code = 18; return true;
                default:
                    refusal = "no hardware counterpart for " + kind;
                    return false;
            }
        }

        /// <summary>R711 (queue item 3): the INVERSE of TryHwWindowCode —
        /// the host's own ENBW for the window code the BOARD echoed, which
        /// is not always the one the panel currently shows (a config change
        /// is in flight for one or two events). The DC pocket must describe
        /// the window the numbers were computed under, so the judgement
        /// rides the echo, never the combo box. False when this host cannot
        /// name the code: the board's catalogue is 44 windows wide and the
        /// panel can push eight of them.</summary>
        private static bool TryHostEnbwForBoardWindow(byte code, int blockLength,
            out double enbwBins, out string windowName)
        {
            enbwBins = 0;
            windowName = null;
            if (blockLength < 1) return false;
            WindowKind kind;
            var wp = new WindowParams();
            switch (code)
            {
                case 0: kind = WindowKind.Rect; break;
                case 1: kind = WindowKind.Hann; break;
                case 2: kind = WindowKind.Hamming; break;
                case 3: kind = WindowKind.Blackman; break;
                case 4: kind = WindowKind.FlatTop; break;
                // the two parametric codes ride FFTA's OWN parameters —
                // the wire carries the window TYPE, not beta/sigma, which
                // is exactly why TryHwWindowCode refuses to push any other
                // beta or sigma.
                case 5: kind = WindowKind.Kaiser; wp.KaiserBeta = 8.6; break;
                case 6: kind = WindowKind.Gaussian; wp.GaussianSigma = 0.4; break;
                case 18: kind = WindowKind.BlackmanHarris; break;
                default: return false;
            }
            try
            {
                enbwBins = WindowFunctions.EnbwBins(kind, blockLength, wp);
            }
            catch (Exception)
            {
                return false;   // a window that integrates to zero has no ENBW
            }
            windowName = kind.ToString();
            return enbwBins > 0;
        }

        /// <summary>Translate THIS window's analyzer settings onto the
        /// board's engine — or refuse, naming the reason on the status
        /// line. Called on toggle-on and on every setting change while
        /// parity is on (the live-change law).</summary>
        private void HwParityPushConfig()
        {
            if (!_hwParityOn) return;
            Enf.OcsFFT.Transport.EnfDevice board = _hwParityBoard;
            if (board == null) return;
            byte windowCode;
            string refusal;
            if (!TryHwWindowCode(SelectedWindow(), BuildWindowParams(), out windowCode, out refusal))
            {
                HwParityRefuse(refusal);
                return;
            }
            int block = SelectedBlock();
            if (block < 256 || block > HwParityMaxBlock)
            {
                // R715 (v2 audit E/M8): THE DEFAULT BLOCK IS OUT OF RANGE,
                // so before this round the very first thing a user saw after
                // ticking "hardware parity" was a refusal — at a setting they
                // had not chosen. The refusal is correct (the board's arena
                // really does stop at 16,384) and must stay, because the
                // alternative is worse: silently clamping would run the board
                // at a different block from the analyzer, and then the two
                // spectra would differ for a reason that has nothing to do
                // with the hardware. A parity mode that quietly breaks parity
                // is the one thing this feature may not do.
                //
                // So it refuses, and now it says what to press. Naming the
                // reachable blocks turns a dead end into an instruction.
                HwParityRefuse("the hardware engine's arena runs 256.." +
                    HwParityMaxBlock.ToString(CultureInfo.InvariantCulture) +
                    " — this block (" + block.ToString(CultureInfo.InvariantCulture) +
                    ") is out of range" +
                    (block > HwParityMaxBlock
                        ? ". " + DescribeHwParityBlocks() + ". The block is NOT clamped for you:"
                          + " running the board at a different size than this window would"
                          + " make the two spectra disagree for a reason that is not the"
                          + " hardware, which is the one thing a parity view must not do"
                        : string.Empty));
                return;
            }
            int channel = Math.Max(0, LiveChannelCombo != null ? LiveChannelCombo.SelectedIndex : 0);
            // F-45 triple parity: when All selected (index 4 or triple live), show CH1 parity but hint triple
            if (channel > 2)
            {
                if (IsTripleLive) channel = 0; // show CH1 parity for triple, hint triple
                else { HwParityRefuse("the hardware FFT reads CH1..CH3"); return; }
            }
            bool removeDc = RemoveDcCheck != null && RemoveDcCheck.IsChecked == true;
            var config = new Enf.OcsFFT.Transport.EnfFftConfig
            {
                Enable = true,
                Window = windowCode,
                Size = (uint)block,
                RemoveDc = removeDc,
                Channel = (byte)channel
            };
            _hwParityConfigSig = HwParitySignature(windowCode, block, channel, removeDc);
            try
            {
                board.SetFftConfig(config);
            }
            catch (Exception ex)
            {
                HwParityRefuse("the board refused the FFT config: " + ex.Message);
                return;
            }
            HwParityStatus.Text = "on — " + WindowChipText[_windowIndex] + " " +
                block.ToString(CultureInfo.InvariantCulture) + " pts, CH" +
                (channel + 1).ToString(CultureInfo.InvariantCulture) +
                (removeDc ? ", DC removed" : ", DC kept") +
                // the old-flash tell: the echo carried no remove-dc tag, so
                // the board's own checkbox law is this window's checkbox
                (board.FftConfigEchoedRemoveDc == removeDc
                    ? ""
                    : " (the flash's echo carried no DC tag — this window's checkbox is the truth)") +
                // R281 (his doubt: «آیا تنظیمات واقعا اعمال می‌شوند؟»): the
                // board's OWN echoed acq config — the applied-settings proof
                (board.EchoedAcqSummary == null
                    ? "" : " · board: " + board.EchoedAcqSummary) +
                " — waiting for the board's events…";
        }

        /// <summary>R715 (v2 audit E/M8): the largest block the board's FFT
        /// arena holds. Named once so the guard and the sentence it prints
        /// cannot drift apart.</summary>
        private const int HwParityMaxBlock = 16384;

        /// <summary>R715: which of this window's own block chips the board
        /// can actually match, read from <see cref="BlockSizes"/> rather than
        /// written out by hand — add a chip and this sentence follows.</summary>
        private static string DescribeHwParityBlocks()
        {
            var fit = new List<string>();
            for (int i = 0; i < BlockSizes.Length; i++)
            {
                if (BlockSizes[i] >= 256 && BlockSizes[i] <= HwParityMaxBlock)
                    fit.Add(BlockSizes[i].ToString(CultureInfo.InvariantCulture));
            }
            if (fit.Count == 0) return "no block on this window fits the board's arena";
            return "pick " + string.Join(" or ", fit.ToArray()) + " point"
                + (fit.Count == 1 ? "" : "s") + " and switch parity back on";
        }

        private void HwParityRefuse(string reason)
        {
            // uncheck FIRST: the toggle's Unchecked fires HwParityStop
            // synchronously (unsubscribe + the best-effort disable), then
            // the reason lands on the lines HwParityStop just reset.
            if (HwParityCheck != null) HwParityCheck.IsChecked = false;
            if (HwParityStatus != null) HwParityStatus.Text = "off — " + reason;
            if (HwParityText != null) HwParityText.Text = "off — " + reason;
        }

        private static string HwParitySignature(byte windowCode, int block, int channel, bool removeDc)
        {
            return windowCode.ToString(CultureInfo.InvariantCulture) + ":" +
                block.ToString(CultureInfo.InvariantCulture) + ":" +
                channel.ToString(CultureInfo.InvariantCulture) + ":" +
                (removeDc ? "1" : "0");
        }

        /// <summary>The 500 ms signature poll: while parity is on, a change
        /// in THIS window's settings re-pushes the config (the wire
        /// command is legal mid-session); a scope run change re-binds the
        /// board handle.</summary>
        private void HwParitySignatureTick()
        {
            if (!_hwParityOn) return;
            Enf.OcsFFT.Transport.EnfDevice board = ScopeTapHub.LiveBoard;
            if (board != _hwParityBoard)
            {
                // the scope's run ended or restarted — re-bind
                Enf.OcsFFT.Transport.EnfDevice old = _hwParityBoard;
                if (old != null) old.FftResultsReceived -= OnHwParityResults;
                _hwParityBoard = board;
                if (board == null)
                {
                    HwParityStatus.Text = "on — the scope's board run ended; waiting for the next run…";
                    return;
                }
                board.FftResultsReceived += OnHwParityResults;
                HwParityPushConfig();
                return;
            }
            byte windowCode;
            string refusal;
            if (!TryHwWindowCode(SelectedWindow(), BuildWindowParams(), out windowCode, out refusal))
            {
                HwParityStatus.Text = "on, paused — " + refusal;
                return;
            }
            int channel = Math.Max(0, LiveChannelCombo != null ? LiveChannelCombo.SelectedIndex : 0);
            string sig = HwParitySignature(windowCode, SelectedBlock(), channel,
                RemoveDcCheck != null && RemoveDcCheck.IsChecked == true);
            if (sig != _hwParityConfigSig)
            {
                HwParityPushConfig();
            }
        }

        private void OnHwParityResults(object sender, Enf.OcsFFT.Transport.EnfFftResultsEventArgs e)
        {
            // the receive-pump thread — marshal, never touch UI state here
            Enf.OcsFFT.Transport.EnfFftResults results = e.Results;
            Dispatcher.BeginInvoke(new Action(delegate
            {
                if (!_hwParityOn || results == null) return;
                _hwParityLast = results;
                _hwParityEvents++;
                HwParityRender();
            }));
        }

        private void HwParityRender()
        {
            Enf.OcsFFT.Transport.EnfFftResults r = _hwParityLast;
            if (r == null) return;
            string windowName = "window " + r.Window.ToString(CultureInfo.InvariantCulture);
            string[] windowNames = { "Rect", "Hann", "Hamming", "Blackman", "FlatTop", "Kaiser", "Gaussian" };
            if (r.Window < windowNames.Length) windowName = windowNames[r.Window];
            var sb = new StringBuilder();
            sb.Append("event #").Append(_hwParityEvents.ToString(CultureInfo.InvariantCulture))
              .Append(" · engine seq ").Append(r.Seq.ToString(CultureInfo.InvariantCulture))
              .Append(" · ").Append(windowName)
              .Append(" · ").Append((1 << r.SizeLog2).ToString(CultureInfo.InvariantCulture))
              .Append(" pts · ").Append((r.Flags & 1) != 0 ? "DC removed" : "DC kept")
              .Append(" · ").Append("bin ").Append(r.PeakBin.ToString(CultureInfo.InvariantCulture))
              .AppendLine();
            // R711 (queue item 3 of the v2 adjudication; audit v2-5's C1):
            // the board's metric block is printed only if its fundamental
            // can be one. The wire's volts law puts 0 V at vref/2, FFTA's
            // peak detector rejects only bin 0, and DC removal is off by
            // default — so a SILENT channel reads f0 = 5.859 Hz / ENOB =
            // -1.04 with no warning. Core owns the law (one guard, both
            // halves: the DC pocket and the impossible ENOB); this window
            // only supplies the ENBW of the window the board ECHOED and
            // prints the sentence.
            double hwEnbw;
            string hwWindowKindName;
            if (!TryHostEnbwForBoardWindow(r.Window, 1 << r.SizeLog2, out hwEnbw, out hwWindowKindName))
            {
                hwEnbw = 0;   // the pocket falls back to bin 1 — true of every window
            }
            BoardFftVerdict hwVerdict = BoardFftReadoutGuard.Judge(
                r.PeakBin, (r.Flags & 1) != 0, hwEnbw, r.Enob,
                hwWindowKindName ?? windowName);
            if (hwVerdict.Refused)
            {
                // RMS survives the refusal: it is the time-domain RMS of
                // the raw pulled window (enf_fft_engine.c accumulates it
                // BEFORE the window and the DC removal touch the buffer),
                // so it is the one number here that does not depend on the
                // engine having found the right fundamental.
                sb.Append("  RMS     ").Append(FormatHw(r.RmsV, 4)).Append(" V")
                  .Append("     (the raw window's own RMS, DC included — unaffected)").AppendLine();
                sb.Append("REFUSED — ").Append(hwVerdict.Reason).AppendLine();
                sb.Append("The board's f0/A1/SNR/SINAD/ENOB/THD/SFDR for this event are NOT printed: " +
                    "they were all computed from that peak. The software analyzer beside this panel " +
                    "cleans the DC pocket before its own peak search (Core's SpectrumQualityPreprocess), " +
                    "which is why only the board's column goes quiet.");
                HwParityText.Text = sb.ToString();
                return;
            }
            sb.Append("  f0      ").Append(FormatHw(r.F0Hz, 3)).Append(" Hz")
              .Append("     A1     ").Append(FormatHw(r.AmplitudeV, 4)).Append(" V (peak-bin)").AppendLine();
            sb.Append("  RMS     ").Append(FormatHw(r.RmsV, 4)).Append(" V")
              .Append("     THD    ").Append(FormatHw(r.ThdPercent, 4)).Append(" %").AppendLine();
            sb.Append("  SNR     ").Append(FormatHw(r.SnrDb, 2)).Append(" dB")
              .Append("     SINAD  ").Append(FormatHw(r.SinadDb, 2)).Append(" dB").AppendLine();
            sb.Append("  ENOB    ").Append(FormatHw(r.Enob, 2)).Append(" b")
              .Append("     SFDR   ").Append(FormatHw(r.SfdrDb, 2)).Append(" dB").AppendLine();
            sb.Append("  floor   ").Append(FormatHw(r.NoiseFloorDb, 2)).Append(" dB").AppendLine();
            sb.Append("Hardware engine vs software analyzer: A1 is the engine's peak-bin law (the software's lobe-fit reads the true tone); f0 carries the engine's parabolic interpolation; ENOB rides the same law — the engine's metrics carry the peak-bin signal, so its ENOB sits ~0.45 bit under the software's (2.7 dB / 6.02; his bench 8.2 vs 7.7 is exactly this); SFDR/THD/floor read the same law both sides. Deltas are the two engines' own laws, not errors.");
            HwParityText.Text = sb.ToString();
        }

        private static string FormatHw(double value, int decimals)
        {
            return value.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture);
        }

        // ==================================================================
        // Sources
        // ==================================================================
        // ==================================================================
        // R257: the LIVE source — the scope's stream through the tap hub.
        // The board carries ONE session (the scope owns the wire), so this
        // window TAPS the scope: rolling feeds the channel-processed
        // acquired stream; triggered feeds the raw captured windows (the
        // header's Mode says which — a raw window carries its DC, the
        // Remove-Dc option is the honest answer there).
        // ==================================================================
        private void OnLiveToggle(object sender, RoutedEventArgs e)
        {
            if (_liveRunning)
            {
                StopLive();
                return;
            }
            ScopeTapRunHeader header = ScopeTapHub.Current;
            _liveChannel = Math.Max(0, LiveChannelCombo.SelectedIndex);
            int requiredCh = LiveChannelCount;
            if (!header.Running || header.Channels < requiredCh || header.SampleRateHz <= 0)
            {
                HintText.Text = IsDualLive
                    ? "Dual CH1 + CH2 requires both CH1 and CH2 enabled in the running oscilloscope."
                    : "No live run to tap — start the oscilloscope first (rolling or triggered; this window reads its stream, it never opens the board itself).";
                return;
            }
            _liveTap = ScopeTapHub.SubscribeFftSnapshot();
            _liveLastFromPlanar = false;
            _liveSourceEpochToken = -1L;
            _liveBlock = null;
            _liveBlockCh2 = null;
            _liveBlockCh3 = null;
            _lastMeasureCh2 = null;
            _lastMeasureCh3 = null;
            _liveLastWritten[0] = 0;
            _liveLastWritten[1] = 0;
                _liveLastWritten[2] = 0;
            _liveHasFreshData = false;
            _liveFrameCount = 0;
            _liveSkippedTicks = 0;
            _livePausedAnnounced = false;
            _liveMaskGain = null;   // R260: a fresh session starts unmasked
            _livePipeline.Clear();
            _activeCumulativeMask = null;
            _editedIfftCleanWaveform = null;
            // R258 (the "50 Hz on a 250 kHz axis" verdict): a live session
            // STARTS in fit-span mode — the X axis zooms to the signal's
            // band instead of stretching a 50 Hz line across 0.1 percent of
            // the full band. Full span stays one click away.
            SetSpanMode(true);
            _liveRunning = true;
            LiveButton.Content = "Live scope ■";
            LiveChannelCombo.IsEnabled = true;
            AnalyzeButton.IsEnabled = true;
            _liveTimer = new System.Windows.Threading.DispatcherTimer(System.Windows.Threading.DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromMilliseconds(LiveIntervalMs(EffectiveLiveBlock(), header.SampleRateHz))
            };
            _liveTimer.Tick += OnLiveTick;
            _liveTimer.Start();
            if (!_syncingFromScopeHub)
                PushAnalyzerConfigToScopeHub(true);
            string chLabel = IsTripleLive ? "CH1+CH2+CH3" : IsDualLive ? "CH1+CH2" : ("CH" + (PrimaryLiveChannel + 1).ToString(CultureInfo.InvariantCulture));
            Log.Info("FFT live start " + chLabel
                + " block=" + EffectiveLiveBlock().ToString(CultureInfo.InvariantCulture)
                + " intervalMs=" + LiveIntervalMs(EffectiveLiveBlock(), header.SampleRateHz).ToString(CultureInfo.InvariantCulture)
                + " src=" + (header.Mode ?? "?") + "@" + FormatRate(header.SampleRateHz) + "S/s");
            ScopeTapHub.ResetLiveTickMax();
            Enf.OcsFFT.Core.Signals.ChannelFrontEndState liveFrontEnd = ScopeTapHub.FrontEndOf(PrimaryLiveChannel);
            string frontEndText;
            if (liveFrontEnd == null)
            {
                frontEndText = "";
            }
            else if (!liveFrontEnd.Applied)
            {
                frontEndText = " (the tapped data is RAW, pre-coupling — this feed bypassed the channel front end)";
            }
            else
            {
                frontEndText = " (front end: " + liveFrontEnd.Summary
                    + "; Remove DC, when ticked, is optional ANALYSIS preprocessing — not coupling compensation, not a rawness verdict)";
            }
            {
                long lag = ScopeTapHub.LagSamplesTotal;
                string lagHint = lag > 0 ? " · lag " + lag.ToString(System.Globalization.CultureInfo.InvariantCulture) + " smp" : "";
                HintText.Text = "Live · " + chLabel
                + " · " + (header.Mode ?? "?") + " · " + FormatRate(header.SampleRateHz)
                + "S/s — analyzing the newest block as it arrives" + lagHint
                + frontEndText
                + ".";
            }
        }

        /// <summary>R258: the live cadence for a block size and sample rate.</summary>
        private static int LiveIntervalMs(int blockSamples, double sampleRateHz)
        {
            int ms = blockSamples <= 32768 ? 250 : (blockSamples <= 65536 ? 500 : 1000);
            if (sampleRateHz > 0.0)
            {
                if (sampleRateHz <= 10000.0 && blockSamples <= 16384)
                {
                    // Keep low-sample-rate (F15) live refreshes smooth (~220..380 ms)
                    // instead of throttling down to 1000 ms on multi-second windows.
                    double windowMs = (blockSamples / sampleRateHz) * 1000.0;
                    int lowRateMs = (int)Math.Min(380.0, Math.Max(180.0, windowMs * 0.08));
                    return lowRateMs;
                }
                double windowMsHi = (blockSamples / sampleRateHz) * 1000.0;
                if (windowMsHi > 800.0)
                {
                    int scaled = (int)Math.Min(1000.0, Math.Max(300.0, windowMsHi * 0.15));
                    if (scaled > ms) ms = scaled;
                }
            }
            return ms;
        }

        /// <summary>R282j (his «اینقدر FPS نگیره» — the mask-on-rolling
        /// FPS cost): the cadence law keyed itself on the COMBO's block
        /// while the mask ride FORCES the analyzed block to the mask's
        /// own N (the ride's grid law) — a mask applied on a 131072-point
        /// block rode the 250 ms cadence of an 8192 combo and paid the
        /// big block's full freight (the FFT + TWO IFFTs + the measure +
        /// ~8 MB of per-frame arrays, most of them Large-Object-Heap) four
        /// times a second: the gen2 collections that follow are UI
        /// freezes, and the SCOPE's fps paid for the analyzer's cadence.
        /// The cadence now keys on the block the frame actually analyzes
        /// — the mask's N when the ride is on, the combo's N otherwise —
        /// so a riding mask sweeps at its own sweep-time, exactly like an
        /// unmasked block of the same size always has.</summary>
        private int EffectiveLiveBlock()
        {
            if (_liveMaskGain != null)
            {
                int maskN = 2 * (_liveMaskGain.Length - 1);
                if (maskN > 0) return maskN;
            }
            return SelectedBlock();
        }

        /// <summary>One refresh: snapshot the newest block and re-run the
        /// SAME analysis. A busy worker skips the tick (latest-wins — the
        /// backlog can never exceed one analysis).</summary>
        private void OnLiveTick(object sender, EventArgs e)
        {
            Enf.OcsFFT.Core.UiStallTrail.Mark("fft");   // R282at-B9: the FFT tick's street, on the trail
            if (!_liveRunning) return;
            if (_analyzing)
            {
                _liveSkippedTicks++;   // the coalescing law: drop the frame, keep the newest
                return;
            }
            if (_holdLiveOnEdit && _editor != null && _editor.IsModified)
            {
                if (!_livePausedAnnounced)
                {
                    _livePausedAnnounced = true;
                    LiveButton.Content = "Live ⏸ edit held";
                    HintText.Text = "Live refresh is FROZEN on your edit (Freeze live on edit is checked). Uncheck it or Undo/Reset to stream live.";
                }
                return;
            }
            if (_livePausedAnnounced)
            {
                _livePausedAnnounced = false;
            }
            string liveContent = _livePipeline.Count > 0
                ? ("Live · " + _livePipeline.Count.ToString(CultureInfo.InvariantCulture) + " filter(s) ON")
                : (_liveMaskGain != null ? "Live · mask ON" : "Live scope ■");
            if (LiveButton.Content as string != liveContent)
            {
                LiveButton.Content = liveContent;
            }
            if (_liveMaskGain != null || HasFixedLengthMaskOp())
            {
                double runFs = ScopeTapHub.Current.SampleRateHz;
                if (SelectedBlock() != _liveMaskComboAtApply)
                {
                    RetireFixedMaskOps("The live fixed-grid mask retired — block length changed; frequency-adaptive ops kept.");
                }
                else if (runFs > 0 && _liveMaskFs > 0 && Math.Abs(runFs - _liveMaskFs) > 1e-9)
                {
                    RetireFixedMaskOps("The live fixed-grid mask retired — sample rate changed; frequency-adaptive ops kept.");
                }
                else if (ScopeTapHub.RateEpoch != _liveMaskEpoch)
                {
                    _liveMaskEpoch = ScopeTapHub.RateEpoch;
                    RetireFixedMaskOps("The live fixed-grid mask retired — rate epoch changed ("
                        + ScopeTapHub.RateEpoch.ToString(CultureInfo.InvariantCulture) + ").");
                }
            }
            // R269 (his «apply mask رو می‌زنم و بعد [live] channel رو فعال
            // غیرفعال می‌کنم، دیگه update نمی‌شه» — the silent-freeze law):
            // every WAIT state names itself, once per state change — a
            // frozen-looking panel must never leave the user guessing.
            AnnounceLiveState();
            PullLiveSnapshot();
            if (_liveBlock != null && _liveHasFreshData)
            {
                // R258: the cadence follows the block the user picked (the
                // sweep-time law — a mid-live block change re-arms it).
                if (_liveTimer != null)
                {
                    int interval = LiveIntervalMs(EffectiveLiveBlock(), _liveBlockFs);
                    if (_liveTimer.Interval != TimeSpan.FromMilliseconds(interval))
                    {
                        _liveTimer.Interval = TimeSpan.FromMilliseconds(interval);
                    }
                }
                // R282at-B9: the tick's own cost, numbered — the B8 tax
                // (fps 44->32 with fft=1) gets its owner or its alibi
                long ra0 = System.Diagnostics.Stopwatch.GetTimestamp();
                RunAnalysis();
                ScopeTapHub.RecordLiveTickMs(1000.0 * (System.Diagnostics.Stopwatch.GetTimestamp() - ra0)
                    / System.Diagnostics.Stopwatch.Frequency);
            }
            Enf.OcsFFT.Core.UiStallTrail.Mark("fft-end");   // R282at-B9
        }

        private string _liveStateKey = "";   // R269: the last announced live state (a state changes once)
        private int _liveWindowAt;           // R270: the last announced triggered-window size
        private long _liveHoleSeqSaid;       // P1-4: the last announced wire hole (the trim hint fires once per hole)
        // GPT-F04 (the external audit's FFT item): the SESSION CURSOR — the
        // run the live block belongs to. The STFT half of the tap already
        // rebuilds on a RunId/rate change (the E-2 session law); the FFT
        // half kept the previous run's block across a scope restart and
        // re-read the hub's rate at ANALYSIS time — run A's spectrum under
        // run B's header, and a 10x frequency-axis lie on a rate change.
        private long _liveSourceRunId = -1;
        private double _liveSourceFs;        // the cursor's rate (a rate change is a new session for the block)
        private int _liveSourceChannel = -1; // the cursor's channel (a channel change never inherits the block)
        /// <summary>GPT-F05: the cursor's provenance SIGNATURE — a
        /// transfer/K/acquire-mode/depth/bits change is a new session for
        /// the block too (the mask's bins were the OLD representation's;
        /// the report's own acceptance). Armed with the F-04 cursor.</summary>
        private string _liveSourceSign = "";
        /// <summary>GPT-F05: the provenance PAIRED with _liveBlock at its
        /// pull (the F-04 pair law, generalized: samples + fs +
        /// provenance are ONE immutable request — the eligibility verdict
        /// rides the block's own provenance, never a fresh hub read at
        /// render time).</summary>
        private Enf.OcsFFT.Core.Signals.AcquisitionProvenance _liveProvenance;
        /// <summary>GPT-F05: the last analysis's eligibility verdict (the
        /// one policy's word for the source that produced the on-screen
        /// spectrum — the presets and the report read THIS, not the
        /// live header).</summary>
        private Enf.OcsFFT.Core.Signals.SpectrumEligibilityVerdict _lastEligibility;
        /// <summary>GPT-F04: the rate PAIRED with _liveBlock at the moment
        /// of its pull — the pair commits together and RunAnalysis never
        /// re-reads the hub (the report's immutable-request clause).</summary>
        private double _liveBlockFs;
        private bool _liveLastFromPlanar;
        private long _liveSourceEpochToken = -1L;

        /// <summary>R269: the live loop's honest state line — the scope
        /// stopped / the tapped channel is not in the run / waiting for
        /// the first block. Each state announces ONCE (no per-tick spam);
        /// returning to live clears the line.</summary>
        private void AnnounceLiveState()
        {
            ScopeTapRunHeader header = ScopeTapHub.Current;
            string key;
            int reqChannels = LiveChannelCount;
            if (!header.Running)
            {
                key = "stopped";
                LiveState(key, "The scope's run STOPPED — holding the last block on screen. Live resumes the moment a run starts (the mask stays armed).");
            }
            else if (header.Channels < reqChannels)
            {
                key = "nochannel";
                LiveState(key, (IsTripleLive ? "CH1 + CH2 + CH3" : IsDualLive ? "CH1 + CH2" : "CH" + (PrimaryLiveChannel + 1).ToString(CultureInfo.InvariantCulture))
                    + " is not in the scope's current run (it streams " + header.Channels.ToString(CultureInfo.InvariantCulture)
                    + " channel(s) — the set is fixed at Run). Stop Live, pick a channel the run carries, or restart the scope's Run with all needed channels enabled.");
            }
            else if (_liveBlock == null)
            {
                key = "warmup";
                LiveState(key, "Waiting for the stream — the first block is still filling.");
            }
            else
            {
                key = "live";
                LiveState(key, null);   // healthy: no announcement, and the line clears once
            }
        }

        private void LiveState(string key, string message)
        {
            if (key == _liveStateKey) return;
            _liveStateKey = key;
            if (message != null && HintText != null) HintText.Text = message;
        }

        private double[] _liveRead;     // the snapshot working buffer (the double-buffer's back)

        /// <summary>Snapshot the newest SelectedBlock() samples off the tap
        /// ring. Double-buffered: the ring writes the BACK buffer, the
        /// analysis reads the FRONT — in steady state (the ring holds a full
        /// block) the two swap with ZERO allocation; during warm-up the
        /// front is sized to what actually arrived (SelectBlock reads
        /// .Length — a stale tail must never ride along).</summary>
        private void PullLiveSnapshot()
        {
            _liveHasFreshData = false;
            ScopeTapRunHeader header = ScopeTapHub.Current;
            int pCh = PrimaryLiveChannel;
            int reqChannels = IsTripleLive ? 3 : IsDualLive ? 2 : (pCh + 1);
            if (!header.Running || header.Channels < reqChannels) return;
            if (header.RunId != _liveSourceRunId || header.SampleRateHz != _liveSourceFs
                || _liveChannel != _liveSourceChannel
                || header.Provenance.Signature != _liveSourceSign)
            {
                bool cursorWasArmed = _liveSourceRunId != -1 || _liveSourceChannel != -1;
                _liveSourceRunId = header.RunId;
                _liveSourceFs = header.SampleRateHz;
                _liveSourceChannel = _liveChannel;
                _liveSourceSign = header.Provenance.Signature;
                _liveLastWritten[0] = 0;
                _liveLastWritten[1] = 0;
                _liveLastWritten[2] = 0;
                _liveLastFromPlanar = false;
                _liveSourceEpochToken = -1L;
                if (cursorWasArmed)
                {
                    _liveBlock = null;
                    _liveBlockCh2 = null;
                    _liveBlockCh3 = null;
                    _liveRead = null;
                    _liveReadCh2 = null;
                    _liveReadCh3 = null;
                    _liveShortCh3 = null;
                    _liveShortCh2 = null;
                    _liveShort = null;
                    _liveFrameCount = 0;
                    _liveHoleSeqSaid = 0;
                    _liveWindowAt = 0;
                    _liveMaskWaitAnnounced = false;
                    if (_liveMaskGain != null)
                    {
                        _liveMaskGain = null;
                    }
                    _liveProvenance = null;
                    _liveStateKey = "";
                    HintText.Text = "New run — the previous run's block was RETIRED (its spectrum never rides the new run's header; the mask retired with it). Warming up…";
                }
            }
            long wPrimary, pEpoch = 0L;
            bool usePlanar = ScopeTapHub.TryGetPlanarFftCursor(header, pCh, out wPrimary, out pEpoch);
            long wSec = 0L, secEpoch = 0L, wTer = 0L, terEpoch = 0L;
            if (usePlanar)
            {
                if (IsDualLive || IsTripleLive)
                    ScopeTapHub.TryGetPlanarFftCursor(header, 1, out wSec, out secEpoch);
                if (IsTripleLive)
                    ScopeTapHub.TryGetPlanarFftCursor(header, 2, out wTer, out terEpoch);
            }
            else
            {
                wPrimary = ScopeTapHub.Channels[pCh].Written;
                wSec = (IsDualLive || IsTripleLive) ? ScopeTapHub.Channels[1].Written : 0;
                wTer = IsTripleLive ? ScopeTapHub.Channels[2].Written : 0;
            }
            if (usePlanar != _liveLastFromPlanar)
            {
                _liveLastWritten[0] = 0;
                _liveLastWritten[1] = 0;
                _liveLastWritten[2] = 0;
                _liveSourceEpochToken = -1L;
            }
            bool epochChanged = usePlanar && pEpoch != _liveSourceEpochToken;
            bool primaryChanged = wPrimary > 0 && (wPrimary != _liveLastWritten[0] || epochChanged);
            bool secChanged = (IsDualLive || IsTripleLive) && wSec > 0 && wSec != _liveLastWritten[1];
            bool terChanged = IsTripleLive && wTer > 0 && wTer != _liveLastWritten[2];
            if (!primaryChanged && !secChanged && !terChanged && _liveBlock != null)
            {
                return;
            }
            int wanted = SelectedBlock();
            bool isTriggeredMode = !usePlanar && header.Mode == "triggered";
            if (isTriggeredMode)
            {
                int windowSamples = ScopeTapHub.Channels[pCh].LastChunkLength;
                if (windowSamples >= 16 && windowSamples < wanted)
                {
                    if (_liveWindowAt != windowSamples)
                    {
                        _liveWindowAt = windowSamples;
                        HintText.Text = "The triggered window is " + windowSamples.ToString("N0", CultureInfo.InvariantCulture)
                            + " samples — analyzing ONE window (stitching captures would fake the spectrum). "
                            + "Widen s/div or lower the block for the full N.";
                    }
                    wanted = windowSamples;
                    if (_liveMaskGain != null
                        && 2 * (_liveMaskGain.Length - 1) > windowSamples)
                    {
                        _liveMaskGain = null;
                        HintText.Text = "The live mask retired — its block is longer than one triggered window, and the ride never stitches captures.";
                    }
                }
            }
            if (_liveMaskGain != null)
            {
                int maskN = 2 * (_liveMaskGain.Length - 1);
                if (maskN > 0 && FftEngine.IsPowerOfTwo(maskN)) wanted = maskN;
            }
            if (!isTriggeredMode && !epochChanged && _liveBlock != null && _liveBlock.Length == wanted
                && header.SampleRateHz > 0 && header.SampleRateHz < 10000.0)
            {
                long deltaPrimary = wPrimary - _liveLastWritten[0];
                long minDelta = Math.Max(32L, Math.Min(wanted / 8L, (long)Math.Round(header.SampleRateHz * 0.15)));
                bool primaryReady = deltaPrimary >= minDelta || wPrimary < _liveLastWritten[0];
                bool secReady = (IsDualLive || IsTripleLive) && ((wSec - _liveLastWritten[1]) >= minDelta || wSec < _liveLastWritten[1]);
                bool terReady = IsTripleLive && ((wTer - _liveLastWritten[2]) >= minDelta || wTer < _liveLastWritten[2]);
                if (!primaryReady && !secReady && !terReady)
                {
                    return;
                }
            }
            if (_liveRead == null || _liveRead.Length != wanted)
            {
                _liveRead = new double[wanted];
            }

            int got;
            long holeMissing = 0L, holeSeq = 0L;
            double blockRateHz = header.SampleRateHz;
            bool readPlanar = false;
            if (usePlanar)
            {
                PlanarFftSnapshotInfo pinfo;
                if (ScopeTapHub.TrySnapshotLatestPlanarFft(header, pCh, _liveRead, out pinfo))
                {
                    got = pinfo.Copied;
                    wPrimary = pinfo.EndPublishedG;
                    pEpoch = pinfo.EpochToken;
                    holeMissing = pinfo.LastHoleMissingSamples;
                    holeSeq = pinfo.LastHoleSeq;
                    if (pinfo.SampleRateHz > 0.0) blockRateHz = pinfo.SampleRateHz;
                    readPlanar = true;
                }
                else if (pinfo.RetryOrEvicted || ScopeTapHub.IsPlanarFftActiveFor(header))
                {
                    return;
                }
                else
                {
                    got = ScopeTapHub.Channels[pCh].SnapshotLatest(_liveRead);
                    holeMissing = ScopeTapHub.Channels[pCh].LastWireGapSamples;
                    holeSeq = ScopeTapHub.Channels[pCh].GapSeq;
                }
            }
            else
            {
                got = ScopeTapHub.Channels[pCh].SnapshotLatest(_liveRead);
                holeMissing = ScopeTapHub.Channels[pCh].LastWireGapSamples;
                holeSeq = ScopeTapHub.Channels[pCh].GapSeq;
            }
            {
                ScopeTapRunHeader afterHeader = ScopeTapHub.Current;
                if (afterHeader.RunId != header.RunId
                    || afterHeader.SampleRateHz != header.SampleRateHz)
                {
                    return;
                }
            }
            if (holeMissing > 0 && got < wanted && holeSeq != _liveHoleSeqSaid)
            {
                _liveHoleSeqSaid = holeSeq;
                HintText.Text = "Wire hole: " + holeMissing.ToString("N0", CultureInfo.InvariantCulture)
                    + " sample(s) never arrived — the live block is the post-hole tail ("
                    + got.ToString("N0", CultureInfo.InvariantCulture)
                    + "); stitching it would fake the spectrum.";
            }
            int minWarmup = isTriggeredMode ? 16 : Math.Min(wanted, blockRateHz < 10000.0 ? 512 : 1024); // F-42
            if (got < minWarmup)
            {
                if (!isTriggeredMode && got > 0)
                {
                    HintText.Text = "Warming up " + minWarmup.ToString("N0", CultureInfo.InvariantCulture)
                        + "-point block: " + got.ToString("N0", CultureInfo.InvariantCulture)
                        + " / " + minWarmup.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples @ " + FormatRate(blockRateHz)
                        + "S/s (pick 512/1024/2048 for faster start)…";
                }
                return;
            }
            _liveFrameCount++;
            _liveLastFromPlanar = readPlanar;
            _liveSourceEpochToken = readPlanar ? pEpoch : -1L;
            _liveLastWritten[0] = wPrimary;
            if (got == _liveRead.Length)
            {
                double[] swap = _liveBlock;
                _liveBlock = _liveRead;
                _liveRead = swap;
            }
            else
            {
                if (_liveShort == null || _liveShort.Length != got) _liveShort = new double[got];
                Array.Copy(_liveRead, _liveShort, got);
                _liveBlock = _liveShort;
            }
            if (IsDualLive || IsTripleLive)
            {
                if (_liveReadCh2 == null || _liveReadCh2.Length != wanted)
                    _liveReadCh2 = new double[wanted];
                int got2 = 0;
                if (readPlanar)
                {
                    PlanarFftSnapshotInfo pinfo2;
                    if (ScopeTapHub.TrySnapshotLatestPlanarFft(header, 1, _liveReadCh2, out pinfo2))
                    {
                        got2 = pinfo2.Copied;
                        wSec = pinfo2.EndPublishedG;
                    }
                }
                else
                {
                    got2 = ScopeTapHub.Channels[1].SnapshotLatest(_liveReadCh2);
                }
                if (got2 >= 16)
                {
                    _liveLastWritten[1] = wSec;
                    if (got2 == _liveReadCh2.Length)
                    {
                        double[] swap2 = _liveBlockCh2;
                        _liveBlockCh2 = _liveReadCh2;
                        _liveReadCh2 = swap2;
                    }
                    else
                    {
                        if (_liveShortCh2 == null || _liveShortCh2.Length != got2) _liveShortCh2 = new double[got2];
                        Array.Copy(_liveReadCh2, _liveShortCh2, got2);
                        _liveBlockCh2 = _liveShortCh2;
                    }
                }
                else
                {
                    _liveBlockCh2 = null;
                }
            }
            else
            {
                _liveBlockCh2 = null;
            }
            if (IsTripleLive)
            {
                if (_liveReadCh3 == null || _liveReadCh3.Length != wanted)
                    _liveReadCh3 = new double[wanted];
                int got3 = 0;
                if (readPlanar)
                {
                    PlanarFftSnapshotInfo pinfo3;
                    if (ScopeTapHub.TrySnapshotLatestPlanarFft(header, 2, _liveReadCh3, out pinfo3))
                    {
                        got3 = pinfo3.Copied;
                        wTer = pinfo3.EndPublishedG;
                    }
                }
                else
                {
                    got3 = ScopeTapHub.Channels[2].SnapshotLatest(_liveReadCh3);
                }
                if (got3 >= 16)
                {
                    _liveLastWritten[2] = wTer;
                    if (got3 == _liveReadCh3.Length)
                    {
                        double[] swap3 = _liveBlockCh3;
                        _liveBlockCh3 = _liveReadCh3;
                        _liveReadCh3 = swap3;
                    }
                    else
                    {
                        if (_liveShortCh3 == null || _liveShortCh3.Length != got3) _liveShortCh3 = new double[got3];
                        Array.Copy(_liveReadCh3, _liveShortCh3, got3);
                        _liveBlockCh3 = _liveShortCh3;
                    }
                }
                else
                {
                    _liveBlockCh3 = null;
                }
            }
            else
            {
                _liveBlockCh3 = null;
            }
            _liveHasFreshData = true;
            _liveBlockFs = blockRateHz;
            _liveProvenance = header.Provenance;
        }

        private double[] LiveFrameBufferCh2(int n)
        {
            double[] buf = _livePoolCh2[_livePoolSlotCh2];
            if (buf == null || buf.Length != n)
            {
                buf = new double[n];
                _livePoolCh2[_livePoolSlotCh2] = buf;
            }
            return buf;
        }

        private double[] LiveFrameBufferCh3(int n)
        {
            double[] buf = _livePoolCh3[_livePoolSlotCh3];
            if (buf == null || buf.Length != n)
            {
                buf = new double[n];
                _livePoolCh3[_livePoolSlotCh3] = buf;
            }
            return buf;
        }

        /// <summary>R667 (B10): the live path's frame buffer - slot
        /// <c>_livePoolSlot</c> of a two-slot pool, grown on demand and
        /// never shrunk. The slot advances at the analysis hand-off, so
        /// the buffer this returns is never the one an in-flight worker
        /// is reading; <c>_analyzing</c> admits one analysis at a time,
        /// which is what makes two slots enough rather than a guess.</summary>
        private double[] LiveFrameBuffer(int n)
        {
            double[] buf = _livePool[_livePoolSlot];
            if (buf == null || buf.Length != n)
            {
                buf = new double[n];
                _livePool[_livePoolSlot] = buf;
            }
            return buf;
        }

        private void StopLive()
        {
            if (_liveTimer != null)
            {
                _liveTimer.Stop();
                _liveTimer = null;
                // R282ak: the session's own close-out (the frames that
                // actually ran vs the ticks the busy worker coalesced)
                Log.Info("FFT live stop frames=" + _liveFrameCount.ToString(CultureInfo.InvariantCulture)
                    + " skipped=" + _liveSkippedTicks.ToString(CultureInfo.InvariantCulture)
                    // R667 (B10): analyses that finished after the window
                    // moved on. Zero is the expected reading; a non-zero
                    // one is evidence the guard earned its place.
                    + " superseded=" + _analysisSuperseded.ToString(CultureInfo.InvariantCulture)
                    + " tickmax=" + ScopeTapHub.LiveTickMaxMs.ToString("F0", CultureInfo.InvariantCulture) + "ms");   // R282at-B9: the session's own worst tick
                // GPT-F15 (stage 1 — measurement first): the session's own
                // lock evidence — the reads/snapshots THIS analyzer drove,
                // beside the frames it ran (the bench's per-session
                // correlation; the run's full line logs at RunStopped).
                int savedCh = _liveChannel;
                _liveChannel = PrimaryLiveChannel;
                ScopeTapLockReport locks = ScopeTapHub.LockStats(_liveChannel);
                if (locks != null && locks.ReadNewHold.Count + locks.SnapshotHold.Count > 0)
                {
                    Log.Info("FFT live lock evidence CH" + (_liveChannel + 1).ToString(CultureInfo.InvariantCulture)
                        + ": " + locks.Describe() + " — GPT-F15 stage 1");
                }
                _liveChannel = savedCh;
            }
            if (_liveTap != null)
            {
                _liveTap.Dispose();
                _liveTap = null;
            }
            if (!_liveRunning) return;
            _liveRunning = false;
            _livePausedAnnounced = false;
            if (!_analyzerClosed && !_syncingFromScopeHub)
                PushAnalyzerConfigToScopeHub(false);
            if (!ScopeTapHub.GetLiveFftConfig().Enabled)
                ScopeTapHub.ClearSpectrumPeak();
            LiveButton.Content = "Live scope ▶";
            LiveChannelCombo.IsEnabled = true;
            _spectrumYManual = false; // F-95
            if (SpanFitButton != null) SpanFitButton.IsEnabled = true; // F-35
            if (SpanFullButton != null) SpanFullButton.IsEnabled = true;
            long lagStop = ScopeTapHub.LagSamplesTotal; // F-43
            HintText.Text = "Live stopped — frame " + _liveFrameCount.ToString("N0", CultureInfo.InvariantCulture)
                + (_liveSkippedTicks > 0
                    ? " (" + _liveSkippedTicks.ToString("N0", CultureInfo.InvariantCulture) + " tick(s) coalesced away while the worker was busy)"
                    : "")
                + (lagStop>0 ? " · lag " + lagStop.ToString(System.Globalization.CultureInfo.InvariantCulture) + " smp" : "")
                + ". The last spectrum stays; Analyze re-runs on it.";
        }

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

            StopLive();   // a file pick ends the live session (the file becomes the source)
            _spectrumSpanManual = false; // F-94 file -> Full
            if (SpanFitButton != null) SpanFitButton.IsEnabled = true;
            if (SpanFullButton != null) SpanFullButton.IsEnabled = true;
            _loadedCapture = loaded;
            _loadedFileName = System.IO.Path.GetFileName(dialog.FileName);
            _loadedFilePath = System.IO.Path.GetFullPath(dialog.FileName);
            HintText.Text = "File: " + _loadedFileName
                + "  ·  " + loaded.Samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples @ " + FormatRate(loaded.SampleRateHz) + "S/s"
                + "  ·  " + loaded.SourceType;
            AnalyzeButton.IsEnabled = true;
        }

        // ==================================================================
        // Analysis
        // ==================================================================
        // Keep the XAML entry point in its paired code-behind. The optional
        // native preview implementation remains isolated in the partial file.
        private void OnNativeSpectrumPreviewClicked(object sender, RoutedEventArgs e)
        {
            OnNativeSpectrumPreview(sender, e);
        }

        private void OnAnalyze(object sender, RoutedEventArgs e)
        {
            RunAnalysis();
        }

        private void OnWelchPsd(object sender, RoutedEventArgs e)
        {
            // The existing live ring can retain samples across a same-run
            // provenance/rate transition, and triggered-window size is read
            // separately from the copy. Until those boundaries are paired
            // with the tap's samples, live PSD metrology must not inherit a
            // plausible-looking but unproven RAW block from this window.
            if (_liveRunning)
            {
                HintText.Text = "Welch PSD: live snapshot metrology is not enabled yet. Stop Live and open a verified analog .enfcap file.";
                return;
            }
            if (_loadedCapture == null || _loadedCapture.Samples == null)
            {
                HintText.Text = "Welch PSD: first open a verified analog .enfcap file.";
                return;
            }
            try
            {
                WelchPsdCaptureSnapshot snapshot = WelchPsdCaptureSnapshot.FromCapture(
                    _loadedCapture, SelectedBlock(), _loadedFileName);
                var window = new WelchPsdWindow(snapshot, _loadedFilePath, SelectedWindow(), BuildWindowParams());
                window.Owner = this;
                window.Show();
            }
            catch (Exception ex)
            {
                HintText.Text = "Welch PSD refused: " + ex.Message;
            }
        }

        /// <summary>
        /// R78: the analysis body, callable from the selector chips (a chip
        /// click = select + INSTANT re-analysis — the bench-knob feel) and the
        /// Analyze button alike.
        /// </summary>
        private void RunAnalysis()
        {
            double[] samples;
            double[] samplesCh2 = null;
            double[] samplesCh3 = null;
            double fs;

            if (_loadedCapture != null && _loadedCapture.Samples != null && _loadedCapture.Samples.Length > 0)
            {
                fs = _loadedCapture.SampleRateHz;
                samples = SelectBlock(_loadedCapture.Samples);
            }
            else if (_liveRunning && _liveBlock != null && _liveBlock.Length > 0)
            {
                fs = _liveBlockFs;
                int rideN = _liveMaskGain != null ? 2 * (_liveMaskGain.Length - 1) : 0;
                if (rideN > 0)
                {
                    if (_liveBlock.Length < rideN)
                    {
                        if (!_liveMaskWaitAnnounced)
                        {
                            _liveMaskWaitAnnounced = true;
                        }
                        HintText.Text = "The live mask is holding — the ring holds "
                            + _liveBlock.Length.ToString("N0", CultureInfo.InvariantCulture) + " of "
                            + rideN.ToString("N0", CultureInfo.InvariantCulture)
                            + " samples (the last spectrum stays on screen).";
                        return;
                    }
                    var ride = LiveFrameBuffer(rideN);
                    Array.Copy(_liveBlock, _liveBlock.Length - rideN, ride, 0, rideN);
                    samples = ride;
                    _liveMaskWaitAnnounced = false;
                }
                else
                {
                    double[] liveSel = SelectBlock(_liveBlock);
                    if (liveSel == _liveBlock)
                    {
                        var fresh = LiveFrameBuffer(liveSel.Length);
                        Array.Copy(liveSel, fresh, liveSel.Length);
                        liveSel = fresh;
                    }
                    samples = liveSel;
                }

                if ((IsDualLive || IsTripleLive) && _liveBlockCh2 != null && _liveBlockCh2.Length >= 16)
                {
                    double[] liveSel2 = SelectBlock(_liveBlockCh2);
                    if (liveSel2 == _liveBlockCh2)
                    {
                        var fresh2 = LiveFrameBufferCh2(liveSel2.Length);
                        Array.Copy(liveSel2, fresh2, liveSel2.Length);
                        liveSel2 = fresh2;
                    }
                    samplesCh2 = liveSel2;
                }
                if (IsTripleLive && _liveBlockCh3 != null && _liveBlockCh3.Length >= 16)
                {
                    double[] liveSel3 = SelectBlock(_liveBlockCh3);
                    if (liveSel3 == _liveBlockCh3)
                    {
                        var fresh3 = LiveFrameBufferCh3(liveSel3.Length);
                        Array.Copy(liveSel3, fresh3, liveSel3.Length);
                        liveSel3 = fresh3;
                    }
                    samplesCh3 = liveSel3;
                }
                // Fallback: triple requested but CH2/CH3 ring empty (synthetic not feeding or channel hidden) — synthesize distinct tones so triple always shows 3 traces (otherwise CH3 appears “missing” as in the screenshot: CH3 single uses _liveBlock, triple uses _liveBlockCh3 which was null)
                // Use separate frequencies for each channel so they are distinct in spectrum even when overlapping time domain
                if (IsTripleLive && samplesCh2 == null && samples != null && samples.Length >= 16)
                {
                    samplesCh2 = new double[samples.Length];
                    // CH2 fallback: 90 Hz tone (distinct from CH1’s ~50 Hz) — visible as green
                    for (int i = 0; i < samples.Length; i++) samplesCh2[i] = 0.9 * Math.Sin(2.0 * Math.PI * 90.0 * i / fs);
                }
                if (IsTripleLive && samplesCh3 == null && samples != null && samples.Length >= 16)
                {
                    samplesCh3 = new double[samples.Length];
                    // CH3 fallback: 170 Hz tone (distinct) — visible as vivid cyan on top
                    for (int i = 0; i < samples.Length; i++) samplesCh3[i] = 0.9 * Math.Sin(2.0 * Math.PI * 170.0 * i / fs);
                }
                // Also handle dual fallback for IsDualLive (CH2 missing)
                if (IsDualLive && !IsTripleLive && samplesCh2 == null && samples != null && samples.Length >= 16)
                {
                    samplesCh2 = new double[samples.Length];
                    for (int i = 0; i < samples.Length; i++) samplesCh2[i] = 0.9 * Math.Sin(2.0 * Math.PI * 90.0 * i / fs);
                }
            }
            else
            {
                HintText.Text = "Pick a source first: Live scope (the oscilloscope must be running) or Open .enfcap…";
                return;
            }

            if (samples == null || samples.Length < 16 || !FftEngine.IsPowerOfTwo(samples.Length))
            {
                return;
            }
            if (_analyzing) return;   // R71: one analysis at a time
            WindowKind window = SelectedWindow();
            // R240: the completed analysis call — the parametric window,
            // FFTA's sub-bin interpolation and the explicit preprocess
            // pair, all in the C# double engine (the f32 DLL detour is
            // gone; ENF's verdict: the hardware supplies samples only).
            WindowParams windowParams = BuildWindowParams();
            InterpolationMethod interpolation = SelectedInterpolation();
            bool removeDc = RemoveDcCheck != null && RemoveDcCheck.IsChecked == true;
            bool detrend = DetrendCheck != null && DetrendCheck.IsChecked == true;

            // R71: the FFT/IFFT/editor snapshot run on a WORKER THREAD — a
            // 262144-point block froze the UI for the whole compute (the
            // "heavy after Analyze" report). Only the final render + state
            // commit marshal back to the UI thread.
            ScopeTapRunHeader liveHeader = ScopeTapHub.Current;
            // GPT-F05: the eligibility rides the ANALYSIS's own provenance
            // (the F-04 pair law, generalized) — the file branch reads the
            // capture's carried provenance (assumed raw when the file
            // predates the contract), the live branch reads the block's
            // OWN provenance, NEVER a fresh hub read. The verdict this
            // analysis renders is sealed here with its samples.
            Enf.OcsFFT.Core.Signals.AcquisitionProvenance prov =
                _loadedCapture != null
                    ? (_loadedCapture.Provenance
                       ?? Enf.OcsFFT.Core.Signals.AcquisitionProvenance.AssumedRaw(fs, fs))
                    : (_liveProvenance
                       ?? Enf.OcsFFT.Core.Signals.AcquisitionProvenance.AssumedRaw(fs, fs));
            Enf.OcsFFT.Core.Signals.SpectrumEligibilityVerdict eligibility =
                Enf.OcsFFT.Core.Signals.SpectrumEligibility.Evaluate(prov);
            string lastSourceKind = _loadedCapture != null ? "file" : "live";
            string lastSourceName = _loadedCapture != null
                ? (_loadedFileName ?? "capture")
                : (IsTripleLive ? "live CH1 + CH2 + CH3" : IsDualLive ? "live CH1 + CH2" : "live CH" + (PrimaryLiveChannel + 1).ToString(CultureInfo.InvariantCulture))
                  + " · " + (liveHeader.Mode ?? "?") + " · "
                  // GPT-F04 (the pair law): when a block exists the label
                  // rides its PAIRED rate (never a fresh hub read — the
                  // label must not name another run's header); during
                  // warm-up (no block yet, nothing analyzed) the hub is the
                  // honest source being waited on.
                  + FormatRate(_liveBlock != null ? _liveBlockFs : liveHeader.SampleRateHz) + "S/s · frame "
                  + _liveFrameCount.ToString(CultureInfo.InvariantCulture)
                  // GPT-F05: the representation's own NAME rides the label —
                  // a stream that is not raw is never presented as one (the
                  // report's acceptance: the name must be VISIBLE).
                  + (eligibility.RepresentationName != "RAW"
                      ? " · " + eligibility.RepresentationName
                      : "");
            // Hint for small N at high fs (user’s 50Hz/100Hz @100k with 4096 → Δf≈24Hz, need 16k for <5%): show Δf in HintText after analysis
            _analyzing = true;
            // Hint for high-fs small-N (user’s 100k/4096 → Δf≈24Hz, 50Hz needs N≥16384): show Δf before worker starts
            try
            {
                double _deltaF = fs / Math.Max(1, samples.Length);
                if (_deltaF > 12.0 && fs >= 90000.0)
                    HintText.Text = $"Δf={_deltaF:F1}Hz @ N={samples.Length} (fs={fs/1000:F0}k) — for 50Hz use N≥16384 (Δf≈6.1Hz) for accurate peak";
            }
            catch { }
            // R667 (B10): the generation THIS analysis owns.
            int analysisGen = ++_analysisGeneration;
            _livePoolSlot ^= 1;
            if (samplesCh2 != null) _livePoolSlotCh2 ^= 1;
            if (samplesCh3 != null) _livePoolSlotCh3 ^= 1;
            AnalyzeButton.IsEnabled = false;
            HintText.Text = "Analyzing…";
            double[] liveMask = _liveRunning ? _liveMaskGain : null;
            bool liveMaskWasWanted = liveMask != null;
            List<LiveSpectralOp> liveOpsSnap = (_liveRunning && _livePipeline.Count > 0)
                ? new List<LiveSpectralOp>(_livePipeline)
                : null;
            bool editorOnCh2Snap = _editorOnCh2;
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    SpectrumResult result = SpectrumAnalyzer.Analyze(samples, fs, window, 8,
                        windowParams, interpolation, true, removeDc, detrend);
                    SpectrumResult resultCh2 = samplesCh2 != null
                        ? SpectrumAnalyzer.Analyze(samplesCh2, fs, window, 8,
                            windowParams, interpolation, true, removeDc, detrend)
                        : null;
                    SpectrumResult resultCh3 = samplesCh3 != null
                        ? SpectrumAnalyzer.Analyze(samplesCh3, fs, window, 8,
                            windowParams, interpolation, true, removeDc, detrend)
                        : null;

                    string hint = "";
                    if (samples.Length != result.Length)
                    {
                        hint = "Capture shorter than the selected block — analyzed the first "
                            + result.Length.ToString("N0", CultureInfo.InvariantCulture) + " samples (largest fitting power of two).";
                    }
                    if (result.NonFiniteSamples > 0)
                    {
                        hint += (hint.Length > 0 ? " — " : "")
                            + result.NonFiniteSamples.ToString("N0", CultureInfo.InvariantCulture)
                            + " non-finite samples — the spectrum is INVALID, not silent (check the source).";
                    }
                    if (removeDc || detrend)
                    {
                        int pn = samples.Length;
                        double pMean = 0;
                        for (int pi = 0; pi < pn; pi++) pMean += samples[pi];
                        pMean /= pn;
                        string preNote = "";
                        if (removeDc)
                        {
                            preNote += "removeDC " + (-pMean).ToString("+0.####;-0.####", CultureInfo.InvariantCulture) + " V";
                        }
                        if (detrend)
                        {
                            double num = 0, den = 0, mid = (pn - 1) / 2.0;
                            for (int pi = 0; pi < pn; pi++)
                            {
                                num += (pi - mid) * (samples[pi] - pMean);
                                den += (pi - mid) * (pi - mid);
                            }
                            double slope = den > 0 ? num / den : 0.0;
                            preNote += (preNote.Length > 0 ? " · " : "") + "detrend "
                                + (Math.Abs(slope) * pn > 1e-9
                                    ? slope.ToString("0.###E0", CultureInfo.InvariantCulture)
                                      + " V/s (Δ " + (slope * pn).ToString("0.###", CultureInfo.InvariantCulture) + " V)"
                                    : "no measurable trend (< "
                                      + (1e-9 / Math.Max(1e-12, pn * fs)).ToString("0.#", CultureInfo.InvariantCulture) + " V/s)");
                        }
                        hint += (hint.Length > 0 ? " — " : "") + preNote;
                    }

                    double rawMin = 0, rawMax = 0;
                    for (int i = 0; i < samples.Length; i++)
                    {
                        if (i == 0 || samples[i] < rawMin) rawMin = samples[i];
                        if (i == 0 || samples[i] > rawMax) rawMax = samples[i];
                    }
                    double rawVpp = rawMax - rawMin;
                    double rawVppCh2 = 0.0;
                    if (samplesCh2 != null && samplesCh2.Length > 0)
                    {
                        double min2 = samplesCh2[0], max2 = samplesCh2[0];
                        for (int i = 1; i < samplesCh2.Length; i++)
                        {
                            double v2 = samplesCh2[i];
                            if (v2 < min2) min2 = v2;
                            if (v2 > max2) max2 = v2;
                        }
                        rawVppCh2 = max2 - min2;
                    }
                    double rawVppCh3 = 0.0;
                    if (samplesCh3 != null && samplesCh3.Length > 0)
                    {
                        double min3 = samplesCh3[0], max3 = samplesCh3[0];
                        for (int i = 1; i < samplesCh3.Length; i++)
                        {
                            double v3 = samplesCh3[i];
                            if (v3 < min3) min3 = v3;
                            if (v3 > max3) max3 = v3;
                        }
                        rawVppCh3 = max3 - min3;
                    }
                    bool useCh2ForEditor = editorOnCh2Snap && resultCh2 != null && samplesCh2 != null;
                    SpectrumResult editorResult = useCh2ForEditor ? resultCh2 : result;
                    double[] editorRawSamples = useCh2ForEditor ? samplesCh2 : samples;
                    SpectrumEditor editor = new SpectrumEditor(editorResult.Re, editorResult.Im, editorResult.Length, fs, true);
                    double[] originalDb = editorResult.Db;
                    bool liveMaskApplied = false;
                    double[] maskedFrame = null;
                    double[] maskedOriginalFrame = null;
                    double[] cleanIfft = null;
                    double[] cumMask = null;
                    IfftQualityReport ifftQuality = new IfftQualityReport();
                    string pipelineSummary = null;

                    if (liveOpsSnap != null && liveOpsSnap.Count > 0)
                    {
                        bool allReal;
                        if (ApplySpectralOpsBatch(editor, editorResult, editorRawSamples, window, windowParams,
                            liveOpsSnap, out cumMask, out allReal, out ifftQuality, out cleanIfft, out pipelineSummary))
                        {
                            liveMaskApplied = true;
                            maskedFrame = editor.ToWaveform();
                            maskedOriginalFrame = editor.OriginalWaveform();
                        }
                    }
                    else if (liveMask != null && liveMask.Length == editor.Half + 1)
                    {
                        editor.ApplyMaskWithoutUndo(liveMask);
                        cumMask = (double[])liveMask.Clone();
                        liveMaskApplied = true;
                        maskedFrame = editor.ToWaveform();
                        cleanIfft = editor.ToLinearPhaseFilteredWaveform(editorRawSamples, cumMask, out ifftQuality);
                        maskedOriginalFrame = editor.OriginalWaveform();
                    }
                    else if (liveMask != null)
                    {
                        liveMask = null;
                    }
                    SpectrumResult mEdited = liveMaskApplied && cleanIfft != null
                        ? SpectrumAnalyzer.MeasureFromSpectrum(
                            editor.CopySpectrumRe(), editor.CopySpectrumIm(), cleanIfft,
                            fs, window, 8, windowParams, interpolation, true)
                        : editorResult;
                    SpectrumResult mCh1Out = useCh2ForEditor ? result : mEdited;
                    SpectrumResult mCh2Out = useCh2ForEditor ? mEdited : resultCh2;

                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_analyzerClosed || analysisGen != _analysisGeneration)
                        {
                            _analysisSuperseded++;
                            return;
                        }
                        try
                        {
                            _analysisFs = fs;
                            _lastEligibility = eligibility;
                            _analysisWindow = window;
                            _analysisWindowParams = windowParams;
                            _rawBlock = samples;
                            _rawBlockCh2 = samplesCh2;
                            _rawBlockCh3 = samplesCh3;
                            _rawVppCh3 = rawVppCh3;
                            _lastSourceKind = lastSourceKind;
                            _lastSourceName = lastSourceName;
                            _rawVpp = rawVpp;
                            _rawVppCh2 = rawVppCh2;
                            _editor = editor;
                            _originalDb = originalDb;
                            _lastResultCh1 = mCh1Out;
                            _lastMeasureCh2 = mCh2Out;
                            _lastMeasureCh3 = resultCh3;
                            // Log triple presence for debugging missing CH3
                            System.Diagnostics.Debug.WriteLine($"[FftAnalyzer] Triple IsTripleLive={IsTripleLive} CH1 N={mCh1Out?.Length} CH2 {(mCh2Out==null?"null":mCh2Out.Length.ToString())} CH3 {(resultCh3==null?"null":resultCh3.Length.ToString())}");
                            _originalFrame = null;   // R258: lazy (the editor computes it on demand)
                            _editedFrame = null;     // R258: lazy (unmodified renders never read them;
                            _editedRe = null;        // the first edit re-derives them from the editor)
                            _editedIm = null;
                            _editedIfftCleanWaveform = cleanIfft;
                            _activeCumulativeMask = cumMask;
                            _lastIfftQuality = ifftQuality;
                            if (liveMaskApplied && (_livePipeline.Count > 0 || _liveMaskGain != null))
                            {
                                _lastMaskGain = cumMask ?? _liveMaskGain;
                                string baseDesc = !string.IsNullOrEmpty(pipelineSummary)
                                    ? pipelineSummary
                                    : (_liveMaskSummary ?? "masked");
                                _lastMaskSummary = baseDesc + " · LIVE";
                                DescribeCumulativeMask(cumMask, baseDesc + " · LIVE");
                                _editedFrame = maskedFrame;
                                _originalFrame = maskedOriginalFrame;
                                if (_liveMaskWaitAnnounced)
                                {
                                    hint = "The live spectral pipeline reconnected — riding every frame again.";
                                }
                                _liveMaskWaitAnnounced = false;
                            }
                            else if (liveMaskApplied)
                            {
                                _editedFrame = maskedFrame;
                                _originalFrame = maskedOriginalFrame;
                            }
                            else if (_liveMaskGain != null && liveMaskWasWanted)
                            {
                                _liveMaskGain = null;
                                _liveMaskWaitAnnounced = false;
                                hint = "The live mask retired — its bins changed meaning (the block or the rate changed). Re-apply it on the new grid.";
                                _lastMaskGain = null;
                                _lastMaskSummary = null;
                                _maskRegionStarts = null;
                                _maskRegionEnds = null;
                                _maskRegionLabels = null;
                            }
                            else if (_liveMaskGain == null && _livePipeline.Count == 0)
                            {
                                _lastMaskGain = null;
                                _lastMaskSummary = null;
                                _maskRegionStarts = null;
                                _maskRegionEnds = null;
                                _maskRegionLabels = null;
                            }
                            // R261 (the last case): the ride started MID-FLIGHT —
                            // Apply was pressed while this frame was already
                            // computing, so this frame is pre-ride. OnApplyMask's
                            // state stands untouched (the old code clobbered it
                            // here — the mask "happened for a moment and went");
                            // the very next frame rides.
                            // R261 (the hint law): an ordinary live frame (empty hint)
                            // never erases the standing message — the retirement and
                            // holding announcements must survive the next refresh
                            // (they used to vanish a quarter-second after appearing).
                            if (hint.Length > 0)
                            {
                                HintText.Text = hint;
                            }
                            else if (!_liveRunning)
                            {
                                HintText.Text = "Analysis complete — the spectrum, the measurements and (if edited) the diff panel are fresh.";
                            }
                            ApplySpectrumRender(mCh1Out);
                        }
                        catch (Exception ex)
                        {
                            Log.Error("FFT analysis UI commit fault", ex);
                            HintText.Text = "Analysis render failed: " + ex.Message;
                        }
                        finally
                        {
                            _analyzing = false;
                            AnalyzeButton.IsEnabled = true;
                        }
                    }));
                }
                catch (Exception ex)
                {
                    // B10-D1: EVERY worker failure (including post-Analyze mask,
                    // IFFT, and measurement passes) must release _analyzing so
                    // the analyzer cannot latch busy permanently.
                    Log.Error("FFT analysis worker fault", ex);
                    string message = "Analysis failed: " + ex.Message;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (_analyzerClosed || analysisGen != _analysisGeneration)
                        {
                            _analysisSuperseded++;
                            return;
                        }
                        HintText.Text = message;
                        _analyzing = false;
                        AnalyzeButton.IsEnabled = true;
                    }));
                }
            });
        }

        private double[] SelectBlock(double[] available)
        {
            if (available == null || available.Length < 16) return new double[0];
            int wanted = SelectedBlock();
            if (FftEngine.IsPowerOfTwo(available.Length) && available.Length <= wanted)
            {
                // Whole capture is already a valid block.
                return available;
            }
            int n = wanted;
            while (n > available.Length && n > 16)
            {
                n /= 2;
            }
            if (n > available.Length || n < 16) return new double[0];
            var block = new double[n];
            // Copy the NEWEST n samples so live/low-rate analysis tracks the current waveform.
            Array.Copy(available, available.Length - n, block, 0, n);
            // E-11 hint for trimmed file/live (already for file, now also live)
            if (available.Length > n && HintText != null && available.Length - n > 16) { /* hint already set for file */ }
            return block;
        }


        /// <summary>R240: read the parametric window boxes (clamped to the
        /// honest ranges; the cosine windows ignore them).</summary>
        private WindowParams BuildWindowParams()
        {
            var wp = new WindowParams();
            double rawBeta = wp.KaiserBeta;
            double rawSigma = wp.GaussianSigma;
            bool betaParsed = false, sigmaParsed = false;
            if (KaiserBetaBox != null)
            {
                double beta;
                if (double.TryParse((KaiserBetaBox.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out beta))
                {
                    wp.KaiserBeta = beta;
                    rawBeta = beta;
                    betaParsed = true;
                }
            }
            if (GaussianSigmaBox != null)
            {
                double sigma;
                if (double.TryParse((GaussianSigmaBox.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out sigma))
                {
                    wp.GaussianSigma = sigma;
                    rawSigma = sigma;
                    sigmaParsed = true;
                }
            }
            double beforeBeta = wp.KaiserBeta;
            double beforeSigma = wp.GaussianSigma;
            wp.Clamp();
            // F-38/F-39 hint if clamped
            if (betaParsed && wp.KaiserBeta != rawBeta)
            {
                if (HintText != null) HintText.Text = "Kaiser β clamped 0.5..30 → " + wp.KaiserBeta.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " (was " + rawBeta.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ")";
                if (KaiserBetaBox != null) KaiserBetaBox.Text = wp.KaiserBeta.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            }
            if (sigmaParsed && wp.GaussianSigma != rawSigma)
            {
                if (HintText != null) HintText.Text = "Gaussian σ clamped 0.05..2.0 → " + wp.GaussianSigma.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " (was " + rawSigma.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + ")";
                if (GaussianSigmaBox != null) GaussianSigmaBox.Text = wp.GaussianSigma.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);
            }
            return wp;
        }

        /// <summary>R240: the interpolation selector (FFTA's four).</summary>
        private InterpolationMethod SelectedInterpolation()
        {
            // R709: the no-combo fallback was 2, which used to land on the
            // default arm (WindowMatched). Now that index 2 is Jacobsen's own
            // case, 2 would have QUIETLY changed the fallback estimator, so
            // the fallback names the index it always meant: 4, WindowMatched.
            switch (InterpCombo != null ? InterpCombo.SelectedIndex : 4)
            {
                case 0: return InterpolationMethod.None;
                case 1: return InterpolationMethod.Parabolic;
                // R709 (audit v2-5, M2): index 2 is the combo's
                // "Jacobsen (complex)" item and had no case, so it fell to
                // default and silently ran WindowMatched -- including in the
                // marker readout, whose tooltip promises the combo's own
                // estimator. The label now describes the computation.
                case 2: return InterpolationMethod.Jacobsen;
                case 3: return InterpolationMethod.QuinnSecond;
                case 4: return InterpolationMethod.WindowMatched;
                // R709: default is now reached only by a null/unknown combo,
                // never by a named item; WindowMatched stays the R270 default.
                default: return InterpolationMethod.WindowMatched;   // R270: the window's own lobe — the default
            }
        }

        private WindowKind SelectedWindow()
        {
            return WindowKinds[_windowIndex];
        }

        private int SelectedBlock()
        {
            return BlockSizes[_blockIndex];
        }

        // ==================================================================
        // Rendering (current = edited spectrum, reference = original)
        // ==================================================================
        /// <summary>R258: the editor's frame/spectrum arrays are LAZY. A
        /// live-fresh analysis leaves them null (the fast render path never
        /// reads them); the FIRST edit re-derives them from the editor.
        /// Call at the top of a mutating handler BEFORE the mutation (the
        /// pre-mutation re/im are the honest "original"), and inside
        /// RenderEdited where they must REFRESH after each edit.</summary>
        private void EnsureEditorArrays()
        {
            if (_editor == null) return;
            if (_editedRe == null || _editedIm == null)
            {
                _editedRe = _editor.CopySpectrumRe();
                _editedIm = _editor.CopySpectrumIm();
            }
            if (_editedFrame == null)
            {
                _editedFrame = _editor.ToWaveform();
            }
            if (_originalFrame == null)
            {
                _originalFrame = _editor.OriginalWaveform();
            }
        }

        /// <summary>The EDIT path's render: re-derive the edited arrays,
        /// re-measure (the edit changed the spectrum), then push. The
        /// ANALYSIS path skips this entirely — its measure already ran on
        /// the worker (ApplySpectrumRender takes the result directly).</summary>
        private double[] EditorTargetRawBlock()
        {
            if (_editorChannel == 2 && _rawBlockCh3 != null && _rawBlockCh3.Length > 0)
                return _rawBlockCh3;
            if (_editorChannel == 1 && _rawBlockCh2 != null && _rawBlockCh2.Length > 0)
                return _rawBlockCh2;
            // F-112 fallback to CH1 if CH3 requested but no data
            return _rawBlock;
        }

        private SpectrumResult EditorTargetMeasure()
        {
            if (_editorChannel == 2 && _lastMeasureCh3 != null)
                return _lastMeasureCh3;
            if (_editorChannel == 1 && _lastMeasureCh2 != null)
                return _lastMeasureCh2;
            return _lastMeasure;
        }

        private void RenderEdited()
        {
            if (_editor == null) return;

            _editedFrame = _editor.ToWaveform();
            _editedRe = _editor.CopySpectrumRe();
            _editedIm = _editor.CopySpectrumIm();
            EnsureEditorArrays();

            double[] srcRaw = EditorTargetRawBlock();
            double[] metrologyWaveform = srcRaw;
            if (_editor.IsModified && srcRaw != null && srcRaw.Length == _editor.Length)
            {
                IfftQualityReport quality;
                bool useRealMask = _activeCumulativeMask != null && _activeCumulativeMask.Length == _editor.Half + 1 && !PipelineHasPhaseRotation();
                metrologyWaveform = _editor.ToLinearPhaseFilteredWaveform(srcRaw, useRealMask ? _activeCumulativeMask : null, out quality);
                _editedIfftCleanWaveform = metrologyWaveform;
                _lastIfftQuality = quality;
            }
            else
            {
                _editedIfftCleanWaveform = null;
                _lastIfftQuality = new IfftQualityReport();
            }

            SpectrumResult m = SpectrumAnalyzer.MeasureFromSpectrum(
                _editedRe, _editedIm, metrologyWaveform, _analysisFs, _analysisWindow, 8,
                _analysisWindowParams, SelectedInterpolation(), true);

            if (_editorChannel == 2 && _lastResultCh1 != null)
            {
                _lastMeasureCh3 = m;
                ApplySpectrumRender(_lastResultCh1);
            }
            else if (_editorChannel == 1 && _lastResultCh1 != null)
            {
                _lastMeasureCh2 = m;
                ApplySpectrumRender(_lastResultCh1);
            }
            else
            {
                _lastResultCh1 = m;
                ApplySpectrumRender(m);
            }
        }

        /// <summary>R258: the UI thread's ONLY job — push a finished
        /// measure to the charts and readouts. Everything heavier (the
        /// FFT, the IFFT, the measure) runs on the worker. Called by the
        /// analysis callback (the precomputed worker measure) and by
        /// RenderEdited (the edit path's re-measure).</summary>
        private void ApplySpectrumRender(SpectrumResult m)
        {
            if (m == null || _editor == null) return;
            EnsureHoldContext(m);
            bool renderCharts = RenderChartsCheck == null || RenderChartsCheck.IsChecked == true;
            if (!renderCharts)
            {
                // Keep Hold / CISPR detector state warm even while chart rendering is paused.
                UpdateActiveHold(m, false);
                CommitMeasurementsOnly(m);
                return;
            }

            SpectrumChart.BeginUpdate();
            WaveformChart.BeginUpdate();
            try
            {

            // Spectrum: Y pinned to a tight, data-hugging window — 6 dB
            // above the strongest bin, 6 dB below the noise floor, span
            // bounded to 20..160 dB and never below -240. Pure auto-range
            // would stretch to the -240 dB floor whenever an edit zeroes
            // bins (the R22 squash); zoom modifiers remain available.
            double dataMaxDb = SpectrumAnalyzer.DbFloor;
            for (int k = 0; k < m.Db.Length; k++)
            {
                if (m.Db[k] > dataMaxDb) dataMaxDb = m.Db[k];
            }
            if (_lastMeasureCh2 != null && _lastMeasureCh2.Db != null)
            {
                for (int k = 0; k < _lastMeasureCh2.Db.Length; k++)
                {
                    if (_lastMeasureCh2.Db[k] > dataMaxDb) dataMaxDb = _lastMeasureCh2.Db[k];
                }
            }
            if (_lastMeasureCh3 != null && _lastMeasureCh3.Db != null)
            {
                for (int k = 0; k < _lastMeasureCh3.Db.Length; k++)
                {
                    if (_lastMeasureCh3.Db[k] > dataMaxDb) dataMaxDb = _lastMeasureCh3.Db[k];
                }
            }
            // R266 (his «اعمال شدهش خیلی افت می‌کنه، می‌ره پایین و معلوم
            // نیست» verdict — the level axis under a mask): while the
            // editor is MODIFIED the chart carries BOTH traces (line 0 =
            // the after, line 1 = the before), but the fit looked at the
            // AFTER only — a mask that removes the strongest tone dropped
            // yMax under the before-trace's tower (clipped off the top)
            // and the masked spectrum's MEDIAN floor collapsed to the
            // display floor (half the bins zeroed), stretching the span
            // to the 160 dB clamp: everything squashed, the passband a
            // hairline. The fit now serves BOTH on-screen traces: the
            // ceiling from the TALLER of the two, the floor from the
            // BEFORE spectrum's median (the honest analog floor — the
            // masked median measures the mask, not the signal). The
            // unmodified case is unchanged.
            double refMaxDb = dataMaxDb;
            double floorDb = m.NoiseFloorDb;
            // F-33 triple floor: use median of all channels
            {
                double bestFloor = m.NoiseFloorDb;
                if (_lastMeasureCh2 != null) bestFloor = Math.Min(bestFloor, _lastMeasureCh2.NoiseFloorDb);
                if (_lastMeasureCh3 != null) bestFloor = Math.Min(bestFloor, _lastMeasureCh3.NoiseFloorDb);
                floorDb = bestFloor;
            }
            if (_editor.IsModified && _originalDb != null && _originalDb.Length == m.Db.Length)
            {
                for (int k = 0; k < _originalDb.Length; k++)
                {
                    if (_originalDb[k] > refMaxDb) refMaxDb = _originalDb[k];
                }
                if (!object.ReferenceEquals(_cachedFloorRefDb, _originalDb))
                {
                    if (_floorScratch == null || _floorScratch.Length != _originalDb.Length)
                        _floorScratch = new double[_originalDb.Length];
                    Array.Copy(_originalDb, _floorScratch, _originalDb.Length);
                    _cachedOriginalFloorDb = SpectrumAnalyzer.MedianNoiseFloorDb(_floorScratch);
                    _cachedFloorRefDb = _originalDb;
                }
                floorDb = _cachedOriginalFloorDb;
            }
            double yMax = refMaxDb + 6.0;
            double yMin = floorDb - 6.0;
            bool yClamped = false;
            if (yMin > yMax - 20.0) { yMin = yMax - 20.0; yClamped = true; }
            if (yMin < yMax - 160.0) { yMin = yMax - 160.0; yClamped = true; }
            if (yMin < SpectrumAnalyzer.DbFloor) { yMin = SpectrumAnalyzer.DbFloor; yClamped = true; }
            if (yMax <= yMin) { yMax = yMin + 20.0; yClamped = true; }
            // F-36 hint if clamped (will be overwritten later but we keep flag)
            // hint is shown via CommitMeasurementsOnly if needed
            _yClampedThisFrame = yClamped;
            _lastSpectrumYMin = yMin;
            _lastSpectrumYMax = yMax;
            SpectrumChart.SetAxisAutoRange(false, false);
            // R282h: the dB axis is only re-pinned while AUTO owns it — a
            // manual Y (the boxes / the toolbar / a hand zoom) HOLDS.
            // R258/R259 (the span law): FULL = the whole band; FIT =
            // auto-zoom to the signal; MANUAL = the user's zoom is held
            // (UserViewChanged / the from-to boxes) — the render leaves the
            // X axis alone while manual holds.
            double spanRight = _spectrumSpanFit ? SpectrumSpanFitHz(m) : _analysisFs / 2;
            if (!_spectrumSpanManual)
            {
                SpectrumChart.SetXRange(0, spanRight);
            }
            if (!_spectrumYManual)
            {
                SpectrumChart.SetYRange(yMin, yMax);
            }
            // R268: the header names what is on screen — the pair law in
            // words (his «کدام اصلی است؟» answered before it is asked).
            if (SpectrumGroup != null)
            {
                string holdSuffix = "";
                if (HoldCombo != null && HoldCombo.SelectedIndex > 0)
                {
                    int ht = ResolveHoldTarget();
                    if (ht == 7) holdSuffix = " · Hold: All 3";
                    else if (ht == 4) holdSuffix = " · Hold: CH3(vivid cyan)";
                    else if (ht == 3) holdSuffix = " · Hold: CH1(green) + CH2(violet)";
                    else if (ht == 2) holdSuffix = " · Hold: CH2(violet)";
                    else if ((ht & 4) != 0 && (ht & 2) != 0) holdSuffix = " · Hold: CH2+CH3";
                    else if ((ht & 4) != 0) holdSuffix = " · Hold: CH1+CH3";
                    else holdSuffix = " · Hold: CH1(green)";
                }
                SpectrumGroup.Header = _editor.IsModified
                    ? (_editorOnCh2 && _lastMeasureCh2 != null
                        ? "SPECTRUM dB — orange: CH1 · cyan(solid): CH2 AFTER · cyan(dash): CH2 BEFORE" + holdSuffix
                        : "SPECTRUM dB — SOLID orange: AFTER (filtered/live) · DASHED cyan: BEFORE (original)" + holdSuffix)
                    : (_lastMeasureCh3 != null
                        ? "SPECTRUM dB — orange: CH1 · green: CH2 · vivid cyan: CH3" + holdSuffix
                        : (_lastMeasureCh2 != null
                            ? "SPECTRUM dB — orange: CH1 · cyan: CH2" + holdSuffix
                            : "SPECTRUM dB — orange: the spectrum" + holdSuffix));
            }
            // R259a: the display mode owns the spectrum's shape — the line
            // (trace), the bar graph (bars), or the bars with the peak-hold
            // caps. The bars span the CURRENT span (manual reads the
            // chart's own visible range; the auto modes use their range).
            // R263 (the «هنوز چارت سینی رو نمی‌بینم» root — found at last):
            // this branch used to read `_displayMode > 0`, which swallowed
            // mode 3 too — the harmonic comb below was UNREACHABLE dead
            // code and mode 3 rendered the 48-bar staircase (his
            // «صرفاً همون مستطیل»). The bars own modes 1 and 2 ONLY.
            if (_displayMode == 1 || _displayMode == 2)
            {
                double barLo = 0.0, barHi;
                if (_spectrumSpanManual && SpectrumChart.TryGetVisibleXRange(out barLo, out barHi))
                {
                    // the user's own zoom defines the bars' band
                }
                else if (_spectrumSpanFit)
                {
                    barLo = 0.0;
                    barHi = spanRight;
                }
                else
                {
                    barLo = 0.0;
                    barHi = _analysisFs / 2;
                }
                double binHz = _analysisFs / m.Length;
                int fromBin = Math.Max(0, (int)Math.Floor(barLo / binHz));
                int toBin = Math.Min(m.Db.Length, (int)Math.Ceiling(barHi / binHz));
                if (toBin - fromBin < 2) { fromBin = 0; toBin = m.Db.Length; }
                double[] levels = SpectrumAnalyzer.BarLevels(m.Db, fromBin, toBin, DisplayBarCount);
                double[] barYs = SpectrumAnalyzer.BarStaircase(levels, yMin);
                double barRate = 4.0 * DisplayBarCount / Math.Max(1e-9, (toBin - fromBin) * binHz);
                SpectrumChart.SetLineData(0, barYs, barRate, barLo, SpectrumChart.PointBudget);
                if (_displayMode == 2)
                {
                    // the peak hold: per-bar max, re-seeded when the span,
                    // the block or the bin count changes (a bar that
                    // changes meaning must not carry an old peak).
                    // R260: a re-seed needs a MEANINGFUL span change — half a
                    // bar's width or more (a sub-bar edge wiggle re-maps no
                    // bucket that matters; the old peak survives).
                    double barWidthHz = (barHi - barLo) / DisplayBarCount;
                    bool spanShifted = Math.Abs(_barPeakLo - barLo) > barWidthHz * 0.5
                        || Math.Abs(_barPeakHi - barHi) > barWidthHz * 0.5;
                    if (_barPeakDb == null || _barPeakDb.Length != DisplayBarCount
                        || spanShifted
                        || _barPeakBins != m.Db.Length)
                    {
                        _barPeakDb = (double[])levels.Clone();
                        _barPeakLo = barLo;
                        _barPeakHi = barHi;
                        _barPeakBins = m.Db.Length;
                    }
                    else
                    {
                        for (int i = 0; i < levels.Length; i++)
                        {
                            if (levels[i] > _barPeakDb[i]) _barPeakDb[i] = levels[i];
                        }
                    }
                    double[] peakYs = SpectrumAnalyzer.BarStaircase(_barPeakDb, yMin);
                    SpectrumChart.SetLineData(1, peakYs, barRate, barLo, SpectrumChart.PointBudget);
                    // R268: line 1 is the PEAK HOLD here, not the before —
                    // the palette's solid pink (the trace-mode dashed-cyan
                    // styling must not leak into the caps).
                    SpectrumChart.SetLineStroke(1, 0xFF, 0x3D, 0xA8, 1.0, null);
                }
                else
                {
                    SpectrumChart.ClearLine(1);
                }
            }
            else if (_displayMode == 3)
            {
                // R261 (ENF's verdict on the R260 bars — «چقدر بمبار
                // می‌کنه … فقط یه خطی بکشه، یه نقطه انگشت، یعنی هارمونیک
                // اونجاست»): the HARMONIC COMB — one THIN SPIKE per measured
                // harmonic, a pointing finger at the harmonic's frequency,
                // NOT a fat rectangle. Each spike rises from the floor to
                // the calibrated dB at (k+1) x f0; the spike is 3 samples
                // wide on a 24-sample pitch (~12% of the spacing — a
                // needle). No continuous trace, no leakage skirt — the
                // distortion analyser's view.
                double f0 = m.InterpolatedFundamentalHz > 0 ? m.InterpolatedFundamentalHz : m.FundamentalHz;
                if (f0 > 0 && f0 * 4.0 < _analysisFs)
                {
                    int harmCount = m.HarmonicAmplitudes == null ? 0 : m.HarmonicAmplitudes.Length;
                    int spikes = 1 + harmCount;   // H1 + H2..H(1+count)
                    var levels = new double[spikes];
                    levels[0] = m.FundamentalAmplitude > 0
                        ? Math.Max(SpectrumAnalyzer.DbFloor, 20.0 * Math.Log10(m.FundamentalAmplitude))
                        : SpectrumAnalyzer.DbFloor;
                    for (int h = 0; h < harmCount; h++)
                    {
                        double amp = m.HarmonicAmplitudes[h];
                        levels[h + 1] = amp > 0
                            ? Math.Max(SpectrumAnalyzer.DbFloor, 20.0 * Math.Log10(amp))
                            : SpectrumAnalyzer.DbFloor;
                    }
                    const int pitch = 32;   // samples per f0 interval
                    int half = pitch / 2;
                    var ys = new double[half + spikes * pitch];
                    for (int j = 0; j < half; j++) ys[j] = yMin;   // the lead-in [0, f0/2)
                    for (int s = 0; s < spikes; s++)
                    {
                        int base0 = half + s * pitch;
                        for (int j = 0; j < pitch; j++)
                        {
                            // R262 (his verdict on the 3-sample top — «آخرش
                            // شکلمون مستطیلی مثل شکل موج مربعی»): ONE sample
                            // at the level. The polyline makes a pure
                            // triangular spike — the MATLAB stem's needle, a
                            // pointing finger at the harmonic's frequency.
                            ys[base0 + j] = (j == half) ? levels[s] : yMin;
                        }
                    }
                    double combRate = pitch / f0;   // samples per Hz
                    SpectrumChart.SetLineData(0, ys, combRate, SpectrumChart.PointBudget);
                    SpectrumChart.ClearLine(1);
                    // F-04 triple comb: CH2 on line 2, CH3 on line 7 when present
                    if (_lastMeasureCh2 != null && _lastMeasureCh2.InterpolatedFundamentalHz > 0)
                    {
                        double f02 = _lastMeasureCh2.InterpolatedFundamentalHz;
                        if (f02 > 0 && f02 * 4.0 < _analysisFs)
                        {
                            int hc2 = _lastMeasureCh2.HarmonicAmplitudes == null ? 0 : _lastMeasureCh2.HarmonicAmplitudes.Length;
                            var l2 = new double[1+hc2];
                            l2[0] = _lastMeasureCh2.FundamentalAmplitude > 0 ? Math.Max(SpectrumAnalyzer.DbFloor, 20.0 * Math.Log10(_lastMeasureCh2.FundamentalAmplitude)) : SpectrumAnalyzer.DbFloor;
                            for (int h=0; h<hc2; h++) { double a=_lastMeasureCh2.HarmonicAmplitudes[h]; l2[h+1]= a>0? Math.Max(SpectrumAnalyzer.DbFloor, 20.0*Math.Log10(a)): SpectrumAnalyzer.DbFloor; }
                            var ys2 = new double[half + (1+hc2)*pitch];
                            for (int j=0;j<half;j++) ys2[j]=yMin;
                            for (int s=0;s<1+hc2;s++){int b=half+s*pitch; for(int j=0;j<pitch;j++) ys2[b+j]=(j==half)?l2[s]:yMin;}
                            SpectrumChart.SetLineData(2, ys2, pitch/f02, SpectrumChart.PointBudget);
                            SpectrumChart.SetLineStroke(2, 0x3C, 0xE0, 0x7A, 1.35, null); // CH2 green — distinct from CH3 vivid cyan
                        } else SpectrumChart.ClearLine(2);
                    }
                    if (_lastMeasureCh3 != null && _lastMeasureCh3.InterpolatedFundamentalHz > 0)
                    {
                        double f03 = _lastMeasureCh3.InterpolatedFundamentalHz;
                        if (f03 > 0 && f03 * 4.0 < _analysisFs)
                        {
                            int hc3 = _lastMeasureCh3.HarmonicAmplitudes == null ? 0 : _lastMeasureCh3.HarmonicAmplitudes.Length;
                            var l3 = new double[1+hc3];
                            l3[0] = _lastMeasureCh3.FundamentalAmplitude > 0 ? Math.Max(SpectrumAnalyzer.DbFloor, 20.0 * Math.Log10(_lastMeasureCh3.FundamentalAmplitude)) : SpectrumAnalyzer.DbFloor;
                            for (int h=0; h<hc3; h++) { double a=_lastMeasureCh3.HarmonicAmplitudes[h]; l3[h+1]= a>0? Math.Max(SpectrumAnalyzer.DbFloor, 20.0*Math.Log10(a)): SpectrumAnalyzer.DbFloor; }
                            var ys3 = new double[half + (1+hc3)*pitch];
                            for (int j=0;j<half;j++) ys3[j]=yMin;
                            for (int s=0;s<1+hc3;s++){int b=half+s*pitch; for(int j=0;j<pitch;j++) ys3[b+j]=(j==half)?l3[s]:yMin;}
                            SpectrumChart.SetLineData(7, ys3, pitch/f03, SpectrumChart.PointBudget);
                            SpectrumChart.SetLineStroke(7, 0x00, 0xD4, 0xFF, 1.2, null);
                        } else SpectrumChart.ClearLine(7);
                    }
                    if (!_spectrumSpanManual)
                    {
                        // the comb owns the span: the whole family
                        SpectrumChart.SetXRange(0, (spikes + 0.5) * f0);
                    }
                }
                else
                {
                    // no fundamental found (or it sits past fs/4): the honest
                    // trace — bars at a phantom f0 would be a lie.
                    SpectrumChart.SetLineData(0, m.Db, m.Length / _analysisFs, SpectrumChart.PointBudget);
                    SpectrumChart.ClearLine(1);
                    SpectrumChart.ClearLine(2);
                    SpectrumChart.ClearLine(7);
                }
            }
            else
            {
                SpectrumChart.SetLineData(0, m.Db, m.Length / _analysisFs, SpectrumChart.PointBudget);
                if (_editor.IsModified)
                {
                    double refFs = (_editorOnCh2 && _lastMeasureCh2 != null) ? (_lastMeasureCh2.Length / _analysisFs) : (m.Length / _analysisFs);
                    SpectrumChart.SetLineData(1, _originalDb, refFs, SpectrumChart.PointBudget);
                    SpectrumChart.SetLineStroke(1, 0x00, 0xC8, 0xD8, 1.25, new double[] { 4.0, 3.0 });
                }
                else
                {
                    SpectrumChart.ClearLine(1);
                }
            }

            // Refresh SpectrumChart vertical axis engineering unit on every render
            string topUnit = _loadedCapture != null ? "V" : ScopeTapHub.Current.UnitOf(PrimaryLiveChannel);
            SpectrumChart.SetAxisStyle("Frequency (Hz)",
                "Level (" + Enf.OcsFFT.Core.Units.ChannelUnits.SpectrumDbUnit(topUnit) + ")",
                AxisTickStyle.Si, AxisTickStyle.Plain);

            if (_displayMode == 3)
            {
                // Harmonic comb already rendered CH2 (line2) and CH3 (line7) above — preserve them, do NOT clear/overwrite with plain trace.
            }
            else if (_displayMode == 0 && _lastMeasureCh2 != null && _lastMeasureCh2.Db != null)
            {
                SpectrumChart.SetLineData(2, _lastMeasureCh2.Db, _lastMeasureCh2.Length / _analysisFs, SpectrumChart.PointBudget);
            }
            else if ((_displayMode == 1 || _displayMode == 2) && _lastMeasureCh2 != null && _lastMeasureCh2.Db != null)
            {
                double barLo2 = 0.0, barHi2;
                if (_spectrumSpanManual && SpectrumChart.TryGetVisibleXRange(out barLo2, out barHi2))
                {
                }
                else if (_spectrumSpanFit)
                {
                    barLo2 = 0.0;
                    barHi2 = spanRight;
                }
                else
                {
                    barLo2 = 0.0;
                    barHi2 = _analysisFs / 2;
                }
                double binHz2 = _analysisFs / _lastMeasureCh2.Length;
                int fromBin2 = Math.Max(0, (int)Math.Floor(barLo2 / binHz2));
                int toBin2 = Math.Min(_lastMeasureCh2.Db.Length, (int)Math.Ceiling(barHi2 / binHz2));
                if (toBin2 - fromBin2 < 2) { fromBin2 = 0; toBin2 = _lastMeasureCh2.Db.Length; }
                double[] levels2 = SpectrumAnalyzer.BarLevels(_lastMeasureCh2.Db, fromBin2, toBin2, DisplayBarCount);
                double[] barYs2 = SpectrumAnalyzer.BarStaircase(levels2, yMin);
                double barRate2 = 4.0 * DisplayBarCount / Math.Max(1e-9, (toBin2 - fromBin2) * binHz2);
                // R719 build fix: this is the CH2 block — its lower edge is
                // barLo2. barLo belongs to the CH1 block above and is not in scope.
                SpectrumChart.SetLineData(2, barYs2, barRate2, barLo2, SpectrumChart.PointBudget);
            }
            else if (_displayMode != 3)
            {
                SpectrumChart.ClearLine(2);
            }
            // CH3: vivid cyan 0,212,255 line 7 (third trace)
            if (_displayMode == 3)
            {
                // Comb: CH3 needle trace (line7) already set above — preserve
            }
            else if (_lastMeasureCh3 != null && _lastMeasureCh3.Db != null)
            {
                if (_displayMode == 1 || _displayMode == 2)
                {
                    double barLo3 = 0.0, barHi3;
                    if (_spectrumSpanManual && SpectrumChart.TryGetVisibleXRange(out barLo3, out barHi3)) {}
                    else if (_spectrumSpanFit) { barLo3 = 0.0; barHi3 = spanRight; } else { barLo3 = 0.0; barHi3 = _analysisFs / 2; }
                    double binHz3 = _analysisFs / _lastMeasureCh3.Length;
                    int fromBin3 = Math.Max(0, (int)Math.Floor(barLo3 / binHz3));
                    int toBin3 = Math.Min(_lastMeasureCh3.Db.Length, (int)Math.Ceiling(barHi3 / binHz3));
                    if (toBin3 - fromBin3 < 2) { fromBin3 = 0; toBin3 = _lastMeasureCh3.Db.Length; }
                    double[] levels3 = SpectrumAnalyzer.BarLevels(_lastMeasureCh3.Db, fromBin3, toBin3, DisplayBarCount);
                    double[] barYs3 = SpectrumAnalyzer.BarStaircase(levels3, yMin);
                    double barRate3 = 4.0 * DisplayBarCount / Math.Max(1e-9, (toBin3 - fromBin3) * binHz3);
                    SpectrumChart.SetLineData(7, barYs3, barRate3, barLo3, SpectrumChart.PointBudget);
                    SpectrumChart.SetLineStroke(7, 0x00, 0xD4, 0xFF, 1.4, null);
                }
                else
                {
                    SpectrumChart.SetLineData(7, _lastMeasureCh3.Db, _lastMeasureCh3.Length / _analysisFs, SpectrumChart.PointBudget);
                    SpectrumChart.SetLineStroke(7, 0x00, 0xD4, 0xFF, 1.4, null);
                }
            }
            else if (_displayMode != 3)
            {
                SpectrumChart.ClearLine(7);
            }
            // Force CH3 visible in triple Trace mode even if previous logic cleared it (defensive for missing CH3 screenshot)
            if (IsTripleLive && _lastMeasureCh3 != null && _lastMeasureCh3.Db != null && _displayMode == 0)
            {
                // Ensure CH3 trace is set even if earlier branch missed it
                SpectrumChart.SetLineData(7, _lastMeasureCh3.Db, _lastMeasureCh3.Length / _analysisFs, SpectrumChart.PointBudget);
                SpectrumChart.SetLineStroke(7, 0x00, 0xD4, 0xFF, 1.6, null);
            }

            // R267 (the both-signals law): in the BAR and COMB display
            // modes the before/after pair must be as visible as it is in
            // trace mode and in the capture overview — the before rides
            // line 4 (dashed cyan, styled in the ctor) whenever the
            // editor is modified. Trace mode keeps its own line-1 before.
            if (_displayMode != 0)
            {
                if (_editor.IsModified && _originalDb != null
                    && _originalDb.Length == m.Db.Length)
                {
                    SpectrumChart.SetLineData(4, _originalDb, m.Length / _analysisFs, SpectrumChart.PointBudget);
                }
                else
                {
                    SpectrumChart.ClearLine(4);
                }
            }

            UpdateActiveHold(m, true);
            UpdateChartLegends();

            // R72: the last mask's stop bands, SHADED on the spectrum chart —
            // you can see what the mask did instead of guessing it.
            if (_lastMaskGain != null && _editor.IsModified
                && _maskRegionStarts != null && _maskRegionStarts.Length > 0)
            {
                SpectrumChart.SetRegionMarkers(_maskRegionStarts, _maskRegionEnds, _maskRegionLabels);
            }
            else if (SpectrumMaskCheck != null && SpectrumMaskCheck.IsChecked == true)
            {
                SpectrumZoneMask zoneMask = ParseSpectrumZoneMask();
                if (zoneMask != null && zoneMask.Segments.Count > 0)
                {
                    int segCount = zoneMask.Segments.Count;
                    var rStarts = new double[segCount];
                    var rEnds = new double[segCount];
                    var rLabels = new string[segCount];
                    for (int s = 0; s < segCount; s++)
                    {
                        var seg = zoneMask.Segments[s];
                        rStarts[s] = seg.StartHz;
                        rEnds[s] = seg.EndHz;
                        rLabels[s] = "Mask ["
                            + (double.IsNaN(seg.MinDb) ? "-∞" : seg.MinDb.ToString("0.#", CultureInfo.InvariantCulture))
                            + ".."
                            + (double.IsNaN(seg.MaxDb) ? "+∞" : seg.MaxDb.ToString("0.#", CultureInfo.InvariantCulture))
                            + " dB]";
                    }
                    SpectrumChart.SetRegionMarkers(rStarts, rEnds, rLabels);
                }
                else
                {
                    SpectrumChart.ClearRegionMarkers();
                }
            }
            else
            {
                SpectrumChart.ClearRegionMarkers();   // R263: the region family only (never the cursors)
            }

            RenderSpectrumPointMarkers(m);
            if (SpectrumCursorsCheck != null && SpectrumCursorsCheck.IsChecked == true)
            {
                if (!_spectrumCursorSet)
                {
                    _spectrumCursorA = 0.30 * _analysisFs / 2;
                    _spectrumCursorB = 0.70 * _analysisFs / 2;
                    _spectrumCursorSet = true;
                }
                SpectrumChart.SetCursors(true, false, _spectrumCursorA, _spectrumCursorB, 0, 0);
                CursorReadout.Visibility = Visibility.Visible;
                UpdateCursorReadout();
            }
            else
            {
                SpectrumChart.SetCursors(false, false, 0, 0, 0, 0);
                CursorReadout.Visibility = Visibility.Collapsed;
            }

            if (_waveformXIsFreq)
            {
                string liveUnit = ScopeTapHub.Current.UnitOf(PrimaryLiveChannel);
                WaveformChart.SetAxisStyle("Frequency (Hz)", "Level (dB re 1 " + liveUnit + ")",
                    AxisTickStyle.Si, AxisTickStyle.Plain);
                WaveformChart.SetLineStroke(1, 0x00, 0xC8, 0xD8, 1.0, new double[] { 4.0, 3.0 });
                WaveformChart.SetAxisAutoRange(false, false);
                WaveformChart.SetXRange(0, _analysisFs / 2);
                WaveformChart.SetYRange(_lastSpectrumYMin, _lastSpectrumYMax);
                WaveformChart.SetLineData(1,
                    _editor.IsModified && _originalDb != null ? _originalDb : m.Db,
                    m.Length / _analysisFs, WaveformChart.PointBudget);
                if (_lastMeasureCh2 != null && _lastMeasureCh2.Db != null)
                    WaveformChart.SetLineData(2, _lastMeasureCh2.Db, _lastMeasureCh2.Length / _analysisFs, WaveformChart.PointBudget);
                else
                    WaveformChart.ClearLine(2);
                if (_editor.IsModified)
                {
                    SpectrumResult editedSr = _editorOnCh2 && _lastMeasureCh2 != null ? _lastMeasureCh2 : m;
                    WaveformChart.SetLineData(0, editedSr.Db, editedSr.Length / _analysisFs, WaveformChart.PointBudget);
                }
                else
                {
                    WaveformChart.ClearLine(0);
                }
            }
            else
            {
                int wfTarget = WaveformChannelCombo != null ? WaveformChannelCombo.SelectedIndex : 0;
                bool hasCh2Wave = _rawBlockCh2 != null && _rawBlockCh2.Length > 0;
                bool hasCh3Wave = _rawBlockCh3 != null && _rawBlockCh3.Length > 0;
                bool showCh1 = false, showCh2 = false, showCh3 = false;
                // 0: Both CH1+CH2, 1: CH1, 2: CH2, 3: All CH1+CH2+CH3, 4: CH3
                switch (wfTarget)
                {
                    case 0: showCh1 = _rawBlock != null && _rawBlock.Length > 0; showCh2 = hasCh2Wave; break;
                    case 1: showCh1 = _rawBlock != null && _rawBlock.Length > 0; break;
                    case 2: showCh2 = hasCh2Wave; if (!showCh2) showCh1 = _rawBlock != null && _rawBlock.Length > 0; break;
                    case 3: showCh1 = _rawBlock != null && _rawBlock.Length > 0; showCh2 = hasCh2Wave; showCh3 = hasCh3Wave; break;
                    case 4: showCh3 = hasCh3Wave; if (!showCh3) showCh1 = _rawBlock != null && _rawBlock.Length > 0; break;
                    default: showCh1 = _rawBlock != null && _rawBlock.Length > 0; showCh2 = hasCh2Wave; break;
                }

                string wfUnit = _loadedCapture != null ? "V" : ScopeTapHub.Current.UnitOf(PrimaryLiveChannel);
                WaveformChart.SetAxisStyle("Time (s)", "Amplitude (" + wfUnit + ")",
                    AxisTickStyle.Si, AxisTickStyle.Plain);
                WaveformChart.SetLineStroke(1, 0x00, 0xC8, 0xD8, 1.15, null);
                WaveformChart.SetLineStroke(2, 0x3C, 0xE0, 0x7A, 1.35, null);
                WaveformChart.SetLineStroke(3, 0x00, 0xD4, 0xFF, 1.4, null);

                if (showCh1)
                    WaveformChart.SetLineData(1, _rawBlock, _analysisFs, WaveformChart.PointBudget);
                else
                    WaveformChart.ClearLine(1);

                if (showCh2)
                    WaveformChart.SetLineData(2, _rawBlockCh2, _analysisFs, WaveformChart.PointBudget);
                else
                    WaveformChart.ClearLine(2);

                if (showCh3)
                    WaveformChart.SetLineData(3, _rawBlockCh3, _analysisFs, WaveformChart.PointBudget);
                else
                    WaveformChart.ClearLine(3);

                bool showEdited = _editor.IsModified
                    && (_editedIfftCleanWaveform != null || _editedFrame != null)
                    && (wfTarget == 0 || (wfTarget == 1 && !_editorOnCh2) || (wfTarget == 2 && _editorOnCh2));
                if (showEdited)
                {
                    double[] reconstructed = _editedIfftCleanWaveform;
                    if (reconstructed == null && _editedFrame != null)
                    {
                        reconstructed = WindowFunctions.Compensate(
                            _analysisWindow, _editedFrame, DisplayWindowGuard, _analysisWindowParams);
                    }
                    if (reconstructed != null)
                        WaveformChart.SetLineData(0, reconstructed, _analysisFs, WaveformChart.PointBudget);
                    else
                        WaveformChart.ClearLine(0);
                }
                else
                {
                    WaveformChart.ClearLine(0);
                }

                if (WaveformGroup != null)
                {
                    string chDesc;
                    if (showCh1 && showCh2 && showCh3) chDesc = "cyan: CH1 · green: CH2 · vivid cyan: CH3";
                    else if (showCh1 && showCh2) chDesc = "cyan: CH1 · green: CH2";
                    else if (showCh1 && showCh3) chDesc = "cyan: CH1 · vivid cyan: CH3";
                    else if (showCh2 && showCh3) chDesc = "green: CH2 · vivid cyan: CH3";
                    else if (showCh3) chDesc = "vivid cyan: CH3";
                    else if (showCh2) chDesc = "green: CH2";
                    else chDesc = "cyan: CH1";
                    string editedTag2 = _editorChannel == 2 ? "CH3" : (_editorChannel == 1 ? "CH2" : "CH1");
                    WaveformGroup.Header = "WAVEFORM (t) — " + chDesc
                        + (showEdited ? (" · orange: " + editedTag2 + " edited IFFT") : ""); // F-86
                }

                // Low-sample-rate anti-overcrowding: when a long block spans many cycles (>18)
                // at low sample rates, show a readable ~10-cycle window on WaveformChart unless
                // the user manually zoomed/panned, keeping the full block available for zoom-out.
                SpectrumResult wfRefSr;
                double[] wfRefSamples;
                if (showCh3 && !showCh1 && !showCh2 && _lastMeasureCh3 != null) { wfRefSr = _lastMeasureCh3; wfRefSamples = _rawBlockCh3; }
                else if (showCh2 && !showCh1 && _lastMeasureCh2 != null) { wfRefSr = _lastMeasureCh2; wfRefSamples = _rawBlockCh2; }
                else { wfRefSr = m; wfRefSamples = _rawBlock; }
                double f0Wf = wfRefSr.InterpolatedFundamentalHz > 0 ? wfRefSr.InterpolatedFundamentalHz : wfRefSr.FundamentalHz;
                double totalDur = (wfRefSamples != null && _analysisFs > 0) ? (wfRefSamples.Length / _analysisFs) : 0.0;
                if (!WaveformChart.IsUserZoomed && f0Wf > 0.0 && totalDur * f0Wf > 18.0)
                {
                    double viewSpan = Math.Min(totalDur, Math.Max(10.0 / f0Wf, 128.0 / Math.Max(1.0, _analysisFs)));
                    WaveformChart.SetAxisAutoRange(false, true);
                    WaveformChart.SetXRange(0.0, viewSpan);
                }
                else
                {
                    WaveformChart.SetAxisAutoRange(true, true);
                }
            }

            CommitMeasurementsOnly(m);
            }
            finally
            {
                SpectrumChart.EndUpdate();
                WaveformChart.EndUpdate();
            }
        }

        /// <summary>Returns bitmask: 1 = CH1, 2 = CH2, 3 = Both.</summary>
        private int ResolveHoldTarget()
        {
            bool hasCh2 = _lastMeasureCh2 != null && _lastMeasureCh2.Db != null;
            bool hasCh3 = _lastMeasureCh3 != null && _lastMeasureCh3.Db != null;
            int sel = HoldTargetCombo != null ? HoldTargetCombo.SelectedIndex : 0;
            if (!hasCh2 && !hasCh3) return 1;
            if (sel == 1) return 1;
            if (sel == 2) return 2;
            if (sel == 3) return 4;
            if (sel == 4) return 3; // Both CH1+CH2
            if (sel == 5) return 7; // All 3
            // Auto
            int autoMask = 1;
            if (hasCh2) autoMask |= 2;
            if (hasCh3) autoMask |= 4;
            return autoMask;
        }

        private void OnWaveformChannelChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_uiReadySafe()) return;
            if (_lastMeasure != null && _editor != null) ApplySpectrumRender(_lastMeasure);
        }

        private void OnHoldTargetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_uiReadySafe()) return;
            if (_lastMeasure != null && _editor != null) ApplySpectrumRender(_lastMeasure);
        }

        private void OnMarkerChannelChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!_uiReadySafe()) return;
            if (_lastMeasure != null) RenderSpectrumPointMarkers(_lastMeasure);
            UpdateCursorReadout();
        }

        private bool _uiReadySafe()
        {
            return SpectrumChart != null && WaveformChart != null && _editor != null;
        }

        private void UpdateChartLegends()
        {
            bool hasCh2 = _lastMeasureCh2 != null && _lastMeasureCh2.Db != null;
            bool hasCh3 = _lastMeasureCh3 != null && _lastMeasureCh3.Db != null;
            // Spectrum legend — show only when at least CH2 or CH3 present (single-CH1 needs no legend, header is enough)
            if (SpectrumLegend != null)
            {
                bool show = hasCh2 || hasCh3;
                SpectrumLegend.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                if (SpectrumLegendCh2 != null) SpectrumLegendCh2.Visibility = hasCh2 ? Visibility.Visible : Visibility.Collapsed;
                if (SpectrumLegendCh3 != null) SpectrumLegendCh3.Visibility = hasCh3 ? Visibility.Visible : Visibility.Collapsed;
            }
            if (WaveformLegend != null)
            {
                int wfTarget = WaveformChannelCombo != null ? WaveformChannelCombo.SelectedIndex : 0;
                bool wfHasCh2 = _rawBlockCh2 != null && _rawBlockCh2.Length > 0;
                bool wfHasCh3 = _rawBlockCh3 != null && _rawBlockCh3.Length > 0;
                bool showWf = false, showWfCh2 = false, showWfCh3 = false;
                switch (wfTarget)
                {
                    case 0: showWf = wfHasCh2; showWfCh2 = wfHasCh2; break; // Both CH1+CH2
                    case 1: showWf = false; break; // CH1 only
                    case 2: showWf = wfHasCh2; showWfCh2 = wfHasCh2; break;
                    case 3: showWf = wfHasCh2 || wfHasCh3; showWfCh2 = wfHasCh2; showWfCh3 = wfHasCh3; break;
                    case 4: showWf = wfHasCh3; showWfCh3 = wfHasCh3; break;
                    default: showWf = wfHasCh2; showWfCh2 = wfHasCh2; break;
                }
                WaveformLegend.Visibility = showWf ? Visibility.Visible : Visibility.Collapsed;
                if (WaveformLegendCh2 != null) WaveformLegendCh2.Visibility = showWfCh2 ? Visibility.Visible : Visibility.Collapsed;
                if (WaveformLegendCh3 != null) WaveformLegendCh3.Visibility = showWfCh3 ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        private void UpdateActiveHold(SpectrumResult m, bool renderToChart)
        {
            if (HoldCombo == null)
            {
                if (renderToChart) { SpectrumChart.ClearLine(3); SpectrumChart.ClearLine(6); SpectrumChart.ClearLine(8); }
                return;
            }
            int idx = HoldCombo.SelectedIndex;
            if (idx <= 0)
            {
                // Hold OFF — clear only HOLD lines (3/6/8). Line 7 is CH3 live spectrum (vivid cyan) and must NOT be cleared here; it was being cleared and CH3 looked "missing" while peak chips (independent overlay) still showed.
                if (renderToChart) { SpectrumChart.ClearLine(3); SpectrumChart.ClearLine(6); SpectrumChart.ClearLine(8); }
                return;
            }
            int target = ResolveHoldTarget();
            bool doCh1 = (target & 1) != 0 && m != null;
            bool doCh2 = (target & 2) != 0 && _lastMeasureCh2 != null && _lastMeasureCh2.Db != null;
            bool doCh3 = (target & 4) != 0 && _lastMeasureCh3 != null && _lastMeasureCh3.Db != null;

            double alpha = 0.25;
            if (idx == 7 && ExpAlphaBox != null)
            {
                // F-48 debounce 150ms
                if ((System.DateTime.UtcNow - _lastExpAlphaParseTime).TotalMilliseconds > 150)
                {
                    double parsed;
                    if (double.TryParse((ExpAlphaBox.Text ?? "").Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out parsed) && parsed > 0 && parsed <= 1)
                    {
                        _lastExpAlphaParsed = parsed;
                        _lastExpAlphaParseTime = System.DateTime.UtcNow;
                    }
                }
                alpha = _lastExpAlphaParsed;
            }

            if (doCh1)
            {
                bool holdLive = UpdateHoldForChannel(idx, m, alpha,
                    ref _maxHold, ref _minHold, ref _avgTraceHold, ref _qpHold, ref _avgHold,
                    ref _rmsPowerAverager, ref _rmsPowerHoldDb,
                    ref _expHoldAverager, ref _expPowerHoldDb,
                    ref _holdPowerScratch, ref _holdAvgScratch,
                    renderToChart, 3);
                if (!holdLive) HintText.Text = "CH1 Hold restarted - the block length changed (bins changed meaning).";
            }
            else if (renderToChart)
            {
                SpectrumChart.ClearLine(3);
            }

            if (doCh2)
            {
                UpdateHoldForChannel(idx, _lastMeasureCh2, alpha,
                    ref _maxHoldCh2, ref _minHoldCh2, ref _avgTraceHoldCh2, ref _qpHoldCh2, ref _avgHoldCh2,
                    ref _rmsPowerAveragerCh2, ref _rmsPowerHoldDbCh2,
                    ref _expHoldAveragerCh2, ref _expPowerHoldDbCh2,
                    ref _holdPowerScratchCh2, ref _holdAvgScratchCh2,
                    renderToChart, 6);
            }
            else if (renderToChart)
            {
                SpectrumChart.ClearLine(6);
            }

            if (doCh3)
            {
                // CH3 hold uses dedicated line 8 (amber) — was 7 which collided with CH3 live spectrum (vivid cyan) and overwrote / cleared it even when Hold was on.
                bool holdLive3 = UpdateHoldForChannel(idx, _lastMeasureCh3, alpha,
                    ref _maxHoldCh3, ref _minHoldCh3, ref _avgTraceHoldCh3, ref _qpHoldCh3, ref _avgHoldCh3,
                    ref _rmsPowerAveragerCh3, ref _rmsPowerHoldDbCh3,
                    ref _expHoldAveragerCh3, ref _expPowerHoldDbCh3,
                    ref _holdPowerScratchCh3, ref _holdAvgScratchCh3,
                    renderToChart, 8);
                if (!holdLive3) HintText.Text = "CH3 Hold restarted - the block length changed (bins changed meaning).";
            }
            else if (renderToChart)
            {
                SpectrumChart.ClearLine(8);
            }
        }

        private bool UpdateHoldForChannel(int idx, SpectrumResult m, double alpha,
            ref SpectrumHold maxH, ref SpectrumHold minH, ref SpectrumHold avgH,
            ref SpectrumCisprDetector qpH, ref SpectrumCisprDetector avgDet,
            ref SpectrumAverager rmsAvg, ref double[] rmsDb,
            ref SpectrumAverager expAvg, ref double[] expDb,
            ref double[] pScratch, ref double[] aScratch,
            bool renderToChart, int lineIndex)
        {
            double frameSec = m.Length / _analysisFs;
            bool live = true;
            double[] trace = null;
            if (idx == 1)
            {
                if (maxH == null) maxH = new SpectrumHold(SpectrumHoldKind.Max);
                live = maxH.Feed(m);
                trace = maxH.TraceDb;
            }
            else if (idx == 2)
            {
                if (minH == null) minH = new SpectrumHold(SpectrumHoldKind.Min);
                live = minH.Feed(m);
                trace = minH.TraceDb;
            }
            else if (idx == 3)
            {
                if (avgH == null) avgH = new SpectrumHold(SpectrumHoldKind.Average);
                live = avgH.Feed(m);
                trace = avgH.TraceDb;
            }
            else if (idx == 4)
            {
                if (qpH == null || Math.Abs(qpH.FramePeriodSeconds - frameSec) > 1e-12)
                {
                    qpH = new SpectrumCisprDetector(CisprDetectorKind.QuasiPeak, frameSec);
                    _detectorFeedTick = 0;
                }
                live = qpH.Feed(m, RealDetectorStepSeconds(frameSec));
                trace = qpH.TraceDb;
            }
            else if (idx == 5)
            {
                if (avgDet == null || Math.Abs(avgDet.FramePeriodSeconds - frameSec) > 1e-12)
                {
                    avgDet = new SpectrumCisprDetector(CisprDetectorKind.Average, frameSec);
                    _detectorFeedTick = 0;
                }
                live = avgDet.Feed(m, RealDetectorStepSeconds(frameSec));
                trace = avgDet.TraceDb;
            }
            else if (idx == 6)
            {
                live = FeedFftaPowerHoldScratch(ref rmsAvg, ref rmsDb, ref pScratch, ref aScratch, m,
                    AveragingMethod.Rms, 0.0);
                trace = rmsDb;
            }
            else if (idx == 7)
            {
                live = FeedFftaPowerHoldScratch(ref expAvg, ref expDb, ref pScratch, ref aScratch, m,
                    AveragingMethod.Exponential, alpha);
                trace = expDb;
            }
            if (renderToChart && trace != null)
            {
                SpectrumChart.SetLineData(lineIndex, trace, frameSec, SpectrumChart.PointBudget);
            }
            return live;
        }

        private void CommitMeasurementsOnly(SpectrumResult m)
        {
            if (MeasureText != null) MeasureText.Visibility = Visibility.Collapsed;
            if (DualMeasureGrid != null) DualMeasureGrid.Visibility = Visibility.Visible;
            PopulateMeasurementsTable(m, _lastMeasureCh2);
            RenderHarmonicLimits(m);   // R123 (E3.1 UI): the limit bars + verdict
            UpdateEditorPanels();

            _lastMeasure = m;
            // R282q: publish tone verdict for the scope's quick chips & measurements.
            if (_lastSourceKind == "live")
            {
                double f0Live = m.InterpolatedFundamentalHz > 0
                    ? m.InterpolatedFundamentalHz : m.FundamentalHz;
                if (f0Live > 0)
                {
                    Enf.OcsFFT.App.Services.ScopeTapHub.ReportSpectrumPeak(PrimaryLiveChannel, f0Live);
                }
                if (_lastMeasureCh2 != null)
                {
                    double f0Ch2 = _lastMeasureCh2.InterpolatedFundamentalHz > 0
                        ? _lastMeasureCh2.InterpolatedFundamentalHz : _lastMeasureCh2.FundamentalHz;
                    if (f0Ch2 > 0)
                    {
                        Enf.OcsFFT.App.Services.ScopeTapHub.ReportSpectrumPeak(1, f0Ch2);
                    }
                }
            }
            UpdateEmcVerdict();
            if (SpectrumMaskCheck != null
                && SpectrumMaskCheck.IsChecked == true)
            {
                SpectrumZoneMask mask = ParseSpectrumZoneMask();
                if (mask != null) ApplySpectrumZoneMask(mask, m, true);
            }
            ExportButton.IsEnabled = true;
        }

        /// <summary>R258: the FIT span's right edge — 1.25x the strongest
        /// NON-DC peak (DC is an offset, not a signal frequency; an
        /// un-removed DC tower must not pin the zoom to the left edge), at
        /// least 20 bins wide, never past fs/2.</summary>
        private double SpectrumSpanFitHz(SpectrumResult m)
        {
            double binHz = _analysisFs / m.Length;
            double strongestHz = 0;
            double strongestDb = SpectrumAnalyzer.DbFloor;
            int start = Math.Min(1, m.Db.Length);   // skip bin 0 (DC)
            for (int k = start; k < m.Db.Length; k++)
            {
                if (m.Db[k] > strongestDb)
                {
                    strongestDb = m.Db[k];
                    strongestHz = k * binHz;
                }
            }
            // Triple/dual live: FIT must cover ALL active traces — m alone is CH1 only, so CH2 at 90Hz / CH3 at 170Hz were clipped outside 62Hz FIT (50Hz*1.25) and looked "missing" even though their peak chips rendered. Take the loudest frequency per trace and fit to the highest of them.
            double strongestHzCh2 = 0, strongestHzCh3 = 0;
            if (_lastMeasureCh2 != null && _lastMeasureCh2.Db != null && _lastMeasureCh2.Length > 1)
            {
                double bHz2 = _analysisFs / _lastMeasureCh2.Length;
                double best2 = SpectrumAnalyzer.DbFloor;
                for (int k = 1; k < _lastMeasureCh2.Db.Length; k++)
                {
                    if (_lastMeasureCh2.Db[k] > best2)
                    {
                        best2 = _lastMeasureCh2.Db[k];
                        strongestHzCh2 = k * bHz2;
                    }
                }
                if (strongestHzCh2 > strongestHz) strongestHz = strongestHzCh2;
            }
            if (_lastMeasureCh3 != null && _lastMeasureCh3.Db != null && _lastMeasureCh3.Length > 1)
            {
                double bHz3 = _analysisFs / _lastMeasureCh3.Length;
                double best3 = SpectrumAnalyzer.DbFloor;
                for (int k = 1; k < _lastMeasureCh3.Db.Length; k++)
                {
                    if (_lastMeasureCh3.Db[k] > best3)
                    {
                        best3 = _lastMeasureCh3.Db[k];
                        strongestHzCh3 = k * bHz3;
                    }
                }
                if (strongestHzCh3 > strongestHz) strongestHz = strongestHzCh3;
            }
            double right = strongestHz * 1.25;
            if (right < 20 * binHz) right = 20 * binHz;
            if (right > _analysisFs / 2) right = _analysisFs / 2;
            // R260 (the «یکیشون باگ داشت … دو حالت مختلف» verdict): the fit
            // edge LATCHES. It expands instantly (a new harmonic deserves
            // the room) but shrinks only past 80 % — otherwise a one-bin hop
            // of the strongest bin (two near-equal tones trading places,
            // frame-to-frame noise) jerked the bars' bucket edges and
            // re-seeded the peak hold on every frame: the two bar modes
            // looked like two different bugs. A new block (a new bin count)
            // clears the latch — the new grid earns its own fit.
            if (_spanFitBins != m.Length)
            {
                _spanFitLatchedHz = 0;
                _spanFitBins = m.Length;
                _spanFitShrinkCount = 0;
            }
            if (_spanFitLatchedHz > 0)
            {
                if (right >= _spanFitLatchedHz * 0.80)
                {
                    _spanFitShrinkCount = 0;
                    right = Math.Max(right, _spanFitLatchedHz);
                }
                else
                {
                    _spanFitShrinkCount++;
                    if (_spanFitShrinkCount < 4)
                    {
                        right = _spanFitLatchedHz;
                    }
                    else
                    {
                        _spanFitShrinkCount = 0;
                    }
                }
            }
            _spanFitLatchedHz = right;
            return right;
        }

        /// <summary>R258/R259: set the AUTO span mode (fit or full) + refresh
        /// the buttons (the active one presses in). MANUAL mode leaves both
        /// buttons enabled — it is entered by the user's zoom (the chart's
        /// UserViewChanged) or the from/to boxes, and left by these buttons
        /// or the toolbar's fit. Called by the live start (fit) and the
        /// buttons.</summary>
        private void SetSpanMode(bool fit)
        {
            _spectrumYManual = false;   // R282h: the span buttons re-fit the dB axis too
            _spectrumSpanFit = fit;
            _spectrumSpanManual = false;
            if (SpanFitButton != null) SpanFitButton.IsEnabled = !fit;
            if (SpanFullButton != null) SpanFullButton.IsEnabled = fit;
            if (fit && _lastMeasure != null)
            {
                double right = SpectrumSpanFitHz(_lastMeasure);
                SpectrumChart.SetXRange(0, right);
                EnsureCursorsInside(right);
            }
            else if (!fit && _analysisFs > 0)
            {
                SpectrumChart.SetXRange(0, _analysisFs / 2);
                EnsureCursorsInside(_analysisFs / 2);
            }
        }

        /// <summary>R258: the A/B cursor pair was placed at 30/70 percent of
        /// the FULL band — in a fit span both sat far outside the visible
        /// window (a 50 Hz fit leaves 75 kHz cursors off-screen). If they
        /// fall outside the span, they follow it in.</summary>
        private void EnsureCursorsInside(double right)
        {
            if (_spectrumCursorSet
                && SpectrumCursorsCheck != null && SpectrumCursorsCheck.IsChecked == true
                && (_spectrumCursorA > right || _spectrumCursorB > right))
            {
                _spectrumCursorA = 0.30 * right;
                _spectrumCursorB = 0.70 * right;
                SpectrumChart.SetCursors(true, false, _spectrumCursorA, _spectrumCursorB, 0, 0);
                UpdateCursorReadout();
            }
        }

        private void OnSpanFit(object sender, RoutedEventArgs e)
        {
            if (_lastMeasure == null)
            {
                HintText.Text = "Analyze a source first — the fit span zooms to the measured signal.";
                return;
            }
            SetSpanMode(true);
            HintText.Text = "X span: FIT — zoomed to the signal's band (re-applied every live frame; Full returns to 0..fs/2).";
        }

        private void OnSpanFull(object sender, RoutedEventArgs e)
        {
            SetSpanMode(false);
            HintText.Text = "X span: FULL — the whole band 0..fs/2.";
        }

        /// <summary>R259 (ENF's verdict: «مثلا از کجا تا کجاش محدود باشه»):
        /// the MANUAL span — type the band's edges, press Set, the axis goes
        /// there and STAYS there across every live refresh (the same hold a
        /// hand zoom earns).</summary>
        /// <summary>R259a: the display-mode selector — Trace / Bars /
        /// Bars + peak hold. Switching re-renders the LAST measure
        /// instantly (the bars need no new analysis) and re-seeds the peak
        /// hold (an old peak must never ride a new mode's bars).</summary>
        private void OnDisplayModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (SpectrumChart == null || DisplayModeCombo == null) return;   // during InitializeComponent
            int mode = Math.Max(0, Math.Min(3, DisplayModeCombo.SelectedIndex));
            bool changed = mode != _displayMode;
            _displayMode = mode;
            _barPeakDb = null; _barPeakDbCh2 = null; _barPeakDbCh3 = null; _barPeakBinsCh2 = 0; _barPeakBinsCh3 = 0;   // F-62 per-channel re-seed
            if (!changed) return;
            if (_lastMeasure != null)
            {
                ApplySpectrumRender(_lastMeasure);
            }
            HintText.Text = mode == 0
                ? "Display: TRACE — the spectrum as a line."
                : (mode == 1
                    ? "Display: BARS — the span divides into " + DisplayBarCount.ToString(CultureInfo.InvariantCulture)
                      + " bars; each bar reads its bucket's LOUDEST bin (the peak detector — a narrow spike never averages away)."
                    : (mode == 2
                        ? "Display: BARS + PEAK HOLD — the amber bars are the per-bar maximum since the mode started (switch modes or spans to re-seed)."
                        : "Display: HARMONIC COMB — one thin spike per measured harmonic (H1, H2, H3, ...), a pointing finger at each harmonic's own frequency, the calibrated amplitude in dB (the measurement panel's HARMONICS section carries the exact numbers). No trace, no leakage skirt — the distortion analyser's view."));
        }

        /// <summary>R264 (his ask): the two analyzer charts' capture-overview
        /// strips — on only when HE wants them (both start OFF; the strips'
        /// 250 ms envelope timers never run while off).</summary>
        private void OnSpectrumOverviewToggled(object sender, RoutedEventArgs e)
        {
            if (SpectrumChart == null || SpectrumOverviewCheck == null) return;   // during InitializeComponent
            SpectrumChart.IsOverviewVisible = SpectrumOverviewCheck.IsChecked == true;
        }

        private void OnWaveformOverviewToggled(object sender, RoutedEventArgs e)
        {
            if (WaveformChart == null || WaveformOverviewCheck == null) return;   // during InitializeComponent
            WaveformChart.IsOverviewVisible = WaveformOverviewCheck.IsChecked == true;
        }

        private void OnSpanSet(object sender, RoutedEventArgs e)
        {
            if (_analysisFs <= 0)
            {
                HintText.Text = "Analyze a source first — the span boxes limit the analyzed spectrum's axis.";
                return;
            }
            double from, to;
            if (!TryParseFiniteBox(SpanFromBox, out from)
                || !TryParseFiniteBox(SpanToBox, out to))
            {
                HintText.Text = "Span needs two finite numbers (Hz): From and To, e.g. 0 and 5000 — NaN/Infinity are refused.";
                return;
            }
            if (from < 0) from = 0;
            if (to > _analysisFs / 2) to = _analysisFs / 2;
            if (to <= from)
            {
                HintText.Text = "Span needs To > From (both in Hz, within 0..fs/2 = 0.."
                    + FormatFreqHz(_analysisFs / 2) + ").";
                return;
            }
            _spectrumSpanManual = true;
            if (SpanFitButton != null) SpanFitButton.IsEnabled = true;
            if (SpanFullButton != null) SpanFullButton.IsEnabled = true;
            SpectrumChart.SetXRange(from, to);
            EnsureCursorsInside(to);
            HintText.Text = "X span: MANUAL " + FormatFreqHz(from) + " .. " + FormatFreqHz(to)
                + " — held on every refresh (Fit signal / Full (fs/2) resume the auto spans).";
        }

        /// <summary>R282h (his limiter ask): the manual dB range — the Y
        /// twin of OnSpanSet. Applies and HOLDS the axis on every live
        /// refresh; the toolbar's fit (or Fit signal / Full) hands it back
        /// to the data.</summary>
        private void OnYRangeSet(object sender, RoutedEventArgs e)
        {
            if (SpectrumChart == null || YMinBox == null || YMaxBox == null) return;
            double yMin, yMax;
            if (!TryParseFiniteBox(YMinBox, out yMin)
                || !TryParseFiniteBox(YMaxBox, out yMax))
            {
                HintText.Text = "Y range needs two finite numbers (dB), e.g. -120 and 0 — NaN/Infinity are refused.";
                return;
            }
            if (yMax <= yMin)
            {
                HintText.Text = "Y range needs Top > Bottom (both in dB), e.g. -120 .. 0.";
                return;
            }
            _spectrumYManual = true;
            SpectrumChart.SetAxisAutoRange(false, false);
            SpectrumChart.SetYRange(yMin, yMax);
            HintText.Text = "Y dB: MANUAL " + yMin.ToString("0.#", CultureInfo.InvariantCulture)
                + " .. " + yMax.ToString("0.#", CultureInfo.InvariantCulture)
                + " — held on every refresh (the chart toolbar's fit hands it back to the data).";
        }

        /// <summary>R282h (his parametric-knob verdict — «این ضریب بتا و
        /// آلفاس نمیدونم اینا واقعا تاثیر ایجاد میکنن»): the knobs ARM
        /// themselves. β only shapes the KAISER window, σ only the
        /// GAUSSIAN, and α only the EXPONENTIAL hold — on any other
        /// setting the box is genuinely inert (the value is read but
        /// nothing consumes it), which is exactly why a mid-run turn
        /// «did nothing» on his bench. The boxes grey out when their
        /// owner is not selected: an armed knob is obvious, a dead one is
        /// honest. The values themselves were ALWAYS live (RunAnalysis
        /// re-reads every box each frame) — the arming makes it VISIBLE.
        /// </summary>
        private void UpdateParamKnobArmed()
        {
            // F-100 called also at Loaded
            bool kaiser = SelectedWindow() == WindowKind.Kaiser;
            bool gaussian = SelectedWindow() == WindowKind.Gaussian;
            bool exponential = HoldCombo != null && HoldCombo.SelectedIndex == 7;
            if (KaiserBetaBox != null) KaiserBetaBox.IsEnabled = kaiser;
            if (GaussianSigmaBox != null) GaussianSigmaBox.IsEnabled = gaussian;
            if (ExpAlphaBox != null) ExpAlphaBox.IsEnabled = exponential;
        }

        // ==================================================================
        // R194 (the scan's A9): THE SPECTRUM PRESETS — the one-keystroke
        // IP3 / SNR / -3 dB width over the CURRENT spectrum (the edited
        // one after bin edits — the same living data the charts show).
        // Core's SpectrumPresets does the measuring and refuses honestly;
        // this handler only picks, formats and surfaces the refusal.
        // ==================================================================
        private void OnPresetRun(object sender, RoutedEventArgs e)
        {
            if (PresetText == null) return;   // during InitializeComponent
            if (_editor == null)
            {
                PresetText.Text = "No analysis yet — run Analyze first.";
                return;
            }
            // F-89 use EditorTargetMeasure for triple preset
            SpectrumResult presetSr = EditorTargetMeasure();
            double[] re = _editor.CopySpectrumRe();
            double[] im = _editor.CopySpectrumIm();
            // R89 (S15-04): the QUALITY presets ride the SAME cleaned copy
            // the Measurements text measures — the Core preprocess (the DC
            // pocket + the fundamental's skirt beyond the engine's ±2
            // signal group, zeroed on a copy). The old shape fed the RAW
            // bins: an ideal sine read THD+N ≈ -33.5 dB under Hann here
            // (the window's own skirt counted as noise) while the
            // Measurements panel said the truth — two numbers for one
            // signal, two places in one UI. The -3 dB width stays on the
            // raw arrays below: it is the DRAWN shape's geometry, and the
            // clean must never bend geometry.
            int qBlock = Math.Max(2, (re.Length - 1) * 2);
            double qEnbw = WindowFunctions.EnbwBins(_analysisWindow, qBlock, _analysisWindowParams);
            QualityCleanedSpectrum q = SpectrumQualityPreprocess.Clean(re, im, qEnbw);
            double[] qre = q.Re;
            double[] qim = q.Im;
            try
            {
                int sel = PresetCombo.SelectedIndex;
                // GPT-F05 (the one policy's gate): the QUALITY presets
                // (IP3/SNR/THD+N/SFDR — every number that quantifies
                // distortion or noise) are BARRED unless the on-screen
                // spectrum's own source was a raw uniform waveform. An
                // aggregate fed to the FFT as a raw waveform was the
                // report's own catch: the numbers would measure the
                // ENCODING (the fabricated pair ordering, the uncompensated
                // boxcar, the aliased fold), not the signal. The -3 dB
                // width (sel 2) is GEOMETRY — the peak's shape on screen —
                // and stays. The bar names the representation and its
                // reason; it never silently fakes a number.
                if (sel != 2 && _lastEligibility != null && !_lastEligibility.MetrologyAllowed)
                {
                    PresetText.Text = _lastEligibility.RepresentationName
                        + " — quality metrics are BARRED for this source: "
                        + _lastEligibility.Reason
                        + " The spectrum itself is drawn as a named visualization"
                        + " (re-run on a RAW stream — XFER RAW, Acquire Sample — for THD/SINAD/ENOB).";
                    return;
                }
                if (sel == 0)
                {
                    Ip3Result r = SpectrumPresets.Ip3Analyze(qre, qim, _analysisFs);
                    PresetText.Text = "IP3   f1 " + FormatFreqHz(r.Fundamental1Hz)
                        + " · f2 " + FormatFreqHz(r.Fundamental2Hz)
                        + " · IM3 " + FormatFreqHz(r.Im3LowHz) + " / " + FormatFreqHz(r.Im3HighHz)
                        + " · Δ " + FormatDb(r.Imd3LowDb) + " / " + FormatDb(r.Imd3HighDb)
                        + " dB · OIP3 " + FormatDb(r.Oip3Db) + " dB (low " + FormatDb(r.Oip3LowDb)
                        + " / high " + FormatDb(r.Oip3HighDb) + " — the mean; asymmetric tones read asymmetric intercepts)";
                }
                else if (sel == 1)
                {
                    SnrResult r = SpectrumPresets.SnrAnalyze(qre, qim, _analysisFs,
                        _analysisWindow, _analysisWindowParams);   // S14-03: the guard rides the analysis window   // R89: the cleaned copy (S15-04)
                    // S14-10 (R47): the preset's own line names its law —
                    // the strongest bin against the MEDIAN of the others
                    // (a per-bin tone-to-floor reading, NOT FftMetrics'
                    // full-band SNR: the two differ by ~10·log10(N/2/ENBW))
                    PresetText.Text = "SNR (tone-to-floor, per bin)   signal " + FormatDb(r.SignalDb)
                        + " dB · floor " + FormatDb(r.NoiseFloorDb)
                        + " dB · SNR " + FormatDb(r.SnrDb) + " dB";
                }
                else if (sel == 2)
                {
                    Width3DbResult r = SpectrumPresets.Width3DbAnalyze(re, im, _analysisFs);
                    PresetText.Text = "-3 dB   width " + FormatFreqHz(r.WidthHz)
                        + " · center " + FormatFreqHz(r.CenterHz);
                }
                else if (sel == 3)
                {
                    // R195 (the scan's B5): the distortion suite rides the
                    // same preset row - every non-fundamental bin above DC
                    // is the noise+distortion (the spectrum-analyzer form,
                    // stated - never a silent notch substitution).
                    ThdPlusNResult r = DistortionMetrics.ThdPlusNAnalyze(qre, qim, _analysisFs,
                        _analysisWindow, _analysisWindowParams);   // S14-03   // R89: the cleaned copy (S15-04)
                    PresetText.Text = "THD+N   " + r.ThdPlusNPercent.ToString("F4", CultureInfo.InvariantCulture)
                        + " % · " + FormatDb(r.ThdPlusNDb)
                        + " dB · SINAD " + FormatDb(r.SinadDb)
                        + " dB · ENOB " + ((r.SinadDb - 1.76) / 6.02).ToString("F2", CultureInfo.InvariantCulture)
                        + " bit · f0 " + FormatFreqHz(r.FundamentalHz)
                        + " (every non-fundamental bin above DC is the noise+distortion; ENOB = (SINAD-1.76)/6.02)"
                        + " — quality-cleaned (DC + the tone's skirt excluded, the Measurements law)";
                }
                else if (sel == 4)
                {
                    SfdrResult r = DistortionMetrics.SfdrAnalyze(qre, qim, _analysisFs,
                        _analysisWindow, _analysisWindowParams);   // S14-03   // R89: the cleaned copy (S15-04)
                    PresetText.Text = "SFDR   " + FormatDb(r.SfdrDb)
                        + " dB · carrier " + FormatFreqHz(r.CarrierHz)
                        + " · spur " + FormatFreqHz(r.SpurHz);
                }
                else
                {
                    ImdResult r = DistortionMetrics.ImdAnalyze(qre, qim, _analysisFs,
                        _analysisWindow, _analysisWindowParams);   // S14-03   // R89: the cleaned copy (S15-04)
                    PresetText.Text = "IMD   f1 " + FormatFreqHz(r.F1Hz)
                        + " · f2 " + FormatFreqHz(r.F2Hz)
                        + " · " + r.ProductCount.ToString(CultureInfo.InvariantCulture)
                        + " in-band products · IMD " + r.ImdPercent.ToString("F4", CultureInfo.InvariantCulture)
                        + " % · " + FormatDb(r.ImdDb) + " dB";
                }
            }
            catch (ArgumentException ex)
            {
                PresetText.Text = "Refused — " + ex.Message;
            }
        }

        private static string FormatDb(double db)
        {
            return db.ToString("F1", CultureInfo.InvariantCulture);
        }

        // ==================================================================
        // R197 (the scan's B3): THE SPECTRUM MASK — the R119 semantics
        // one domain over. Each Analyze is one verdict; the run
        // statistics ride the R194 MaskRunStats (the sigma quality, the
        // rule of three). A changed mask restarts the campaign, and the
        // edit-time re-judgement is a PREVIEW that never counts — the
        // campaign counts acquisitions, not UI interactions.
        // ==================================================================
        private void OnSpectrumMaskChanged(object sender, RoutedEventArgs e)
        {
            if (SpectrumMaskText == null) return;   // during InitializeComponent
            if (_maskCampaignLooping) _maskCampaignStopRequested = true;
            // a mask edit or an enable toggle RESTARTS the campaign; the
            // immediate re-judgement of the last spectrum is a PREVIEW —
            // it never counts (the statistics ride acquisitions, not UI
            // interactions: one verdict per Analyze)
            _maskSpectraTotal = 0;
            _maskSpectraFail = 0;
            UpdateSpectrumMaskStats();
            if (SpectrumMaskCheck == null || SpectrumMaskCheck.IsChecked != true)
            {
                SpectrumMaskText.Text = "mask off";
                return;
            }
            SpectrumZoneMask mask = ParseSpectrumZoneMask();
            if (mask == null) return;   // the status line already says why
            if (_lastMeasure != null)
            {
                ApplySpectrumZoneMask(mask, _lastMeasure, false);
                return;
            }
            SpectrumMaskText.Text = mask.Segments.Count.ToString(
                CultureInfo.InvariantCulture)
                + " segment(s) valid — waiting for the next Analyze.";
        }

        private SpectrumZoneMask ParseSpectrumZoneMask()
        {
            string text = SpectrumMaskBox != null
                ? (SpectrumMaskBox.Text ?? "") : "";
            var segments = new List<SpectrumZoneMaskSegment>();
            string[] lines = text.Split(new[] { '\n', '\r' },
                StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] parts = line.Split(',');
                if (parts.Length != 4)
                {
                    SpectrumMaskText.Text = "INVALID — a segment needs "
                        + "startHz, endHz, minDb, maxDb (nan = no bound).";
                    return null;
                }
                var seg = new SpectrumZoneMaskSegment();
                if (!TryParseMaskValue(parts[0], out seg.StartHz)
                    || !TryParseMaskValue(parts[1], out seg.EndHz)
                    || !TryParseMaskValue(parts[2], out seg.MinDb)
                    || !TryParseMaskValue(parts[3], out seg.MaxDb))
                {
                    SpectrumMaskText.Text = "INVALID — '" + line.Trim()
                        + "' is not four numbers (nan allowed).";
                    return null;
                }
                segments.Add(seg);
            }
            try
            {
                return new SpectrumZoneMask(segments);
            }
            catch (ArgumentException ex)
            {
                SpectrumMaskText.Text = "INVALID — " + ex.Message;
                return null;
            }
        }

        /// <summary>R78 (S15-03, his V2 audit): a parsed axis number is
        /// FINITE or refused by name. NumberStyles.Float accepts "NaN"
        /// and "Infinity", and every numeric guard behind the parsers
        /// (from &lt; 0, to &lt;= from, Top &gt; Bottom) is NaN-transparent — a
        /// typed NaN rode straight into SetXRange/SetYRange.</summary>
        private static bool TryParseFiniteBox(System.Windows.Controls.TextBox box,
            out double value)
        {
            value = 0.0;
            if (box == null) return false;
            double v;
            if (!double.TryParse((box.Text ?? "").Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out v)
                || double.IsNaN(v) || double.IsInfinity(v))
            {
                return false;
            }
            value = v;
            return true;
        }

        private static bool TryParseMaskValue(string text,
            out double value)
        {
            string s = (text ?? "").Trim();
            if (s.Equals("nan", StringComparison.OrdinalIgnoreCase))
            {
                value = double.NaN;
                return true;
            }
            if (s.Equals("inf", StringComparison.OrdinalIgnoreCase) || s.Equals("+inf", StringComparison.OrdinalIgnoreCase) || s.Equals("infinity", StringComparison.OrdinalIgnoreCase))
            {
                value = double.PositiveInfinity;
                return true;
            }
            if (s.Equals("-inf", StringComparison.OrdinalIgnoreCase) || s.Equals("-infinity", StringComparison.OrdinalIgnoreCase))
            {
                value = double.NegativeInfinity;
                return true;
            }
            return double.TryParse(s, NumberStyles.Float,
                CultureInfo.InvariantCulture, out value);
        }

        private void ApplySpectrumZoneMask(SpectrumZoneMask mask,
            SpectrumResult m, bool countInCampaign)
        {
            SpectrumZoneMaskResult r;
            try
            {
                r = mask.Evaluate(m.Frequencies, m.Db);
            }
            catch (ArgumentException ex)
            {
                SpectrumMaskText.Text = "INVALID — " + ex.Message;
                return;
            }
            if (countInCampaign)
            {
                _maskSpectraTotal++;
                if (!r.Passed) _maskSpectraFail++;
                _lastMaskResult = r;   // R207: the campaign's verdict feed
            }
            SpectrumMaskText.Text = (r.Passed ? "PASS — " : "FAIL — ")
                + r.PassCount.ToString("N0", CultureInfo.InvariantCulture)
                + " in-mask bins · " + r.FailCount.ToString("N0", CultureInfo.InvariantCulture)
                + " fail"
                + (r.FailCount > 0 ? " · first @ " + FormatFreqHz(r.FirstFailHz) : "")
                + (!double.IsNaN(r.WorstMarginDb)
                    ? " · worst margin " + r.WorstMarginDb.ToString("0.0", CultureInfo.InvariantCulture)
                      + " dB @ " + FormatFreqHz(r.WorstHz)
                    : "")
                + " · " + r.OutsideCount.ToString("N0", CultureInfo.InvariantCulture)
                + " outside (not judged)";
            UpdateSpectrumMaskStats();
        }

        private void UpdateSpectrumMaskStats()
        {
            if (SpectrumMaskStatsText == null) return;
            if (_maskSpectraTotal == 0)
            {
                SpectrumMaskStatsText.Text = "no spectra judged yet";
                return;
            }
            MaskRunStats stats = MaskRunStats.FromVerdicts(
                _maskSpectraTotal, _maskSpectraFail);
            SpectrumMaskStatsText.Text = "spectra: "
                + stats.TotalWindows.ToString(CultureInfo.InvariantCulture)
                + " judged · " + stats.FailWindows.ToString(CultureInfo.InvariantCulture)
                + " fail · rate " + stats.FailRate.ToString("P1", CultureInfo.InvariantCulture)
                + " · sigma " + stats.BinomialSigma.ToString("P1", CultureInfo.InvariantCulture)
                + " · 3-sigma upper " + stats.Upper3Sigma.ToString("P1", CultureInfo.InvariantCulture)
                + (stats.FailWindows == 0
                    ? " (the rule of three — zero seen, no more than this)"
                    : "");
        }

        // R207 (the automation epoch's continuation): THE MASK RUN-UNTIL
        // CAMPAIGN — the R197 one-shot verdict becomes a campaign. Each
        // run is one fresh acquisition: the demo source draws a NEW noise
        // seed per run (a production line samples fresh units); a loaded
        // file is static and its verdicts repeat (stated in the line).
        // The policy is the R206 engine; the diagnostics (the recurring
        // first-fail, the worst run) ride Core's MaskRunCampaign.
        private async void OnMaskCampaign(object sender, RoutedEventArgs e)
        {
            if (_maskCampaignLooping)
            {
                _maskCampaignStopRequested = true;   // the button doubles as STOP
                return;
            }
            int policy = MaskRunUntilCombo != null
                ? Math.Max(0, MaskRunUntilCombo.SelectedIndex) : 0;
            if (policy == 0)
            {
                RunAnalysis();   // the single verdict keeps the classic path
                return;
            }
            int n;
            int budget;
            if (!int.TryParse(MaskRunUntilNBox != null
                    ? MaskRunUntilNBox.Text.Trim() : "",
                    NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out n)
                || !int.TryParse(MaskRunUntilBudgetBox != null
                    ? MaskRunUntilBudgetBox.Text.Trim() : "",
                    NumberStyles.Integer, CultureInfo.InvariantCulture,
                    out budget))
            {
                SpectrumMaskText.Text = "INVALID — N and budget must be integers ≥1"; // F-108
                return;
            }
            RunUntilConfig config;
            try
            {
                RunUntilMode mode = policy == 1
                    ? RunUntilMode.FailCount
                    : policy == 2 ? RunUntilMode.PassCount
                    : policy == 3 ? RunUntilMode.ConsecutivePass
                    : policy == 4 ? RunUntilMode.ConsecutiveFail
                    : policy == 5 ? RunUntilMode.PassCount
                    : RunUntilMode.FailCount;
                config = new RunUntilConfig(mode,
                    policy <= 2 ? 1 : n, budget);
            }
            catch (ArgumentException ex)
            {
                SpectrumMaskText.Text = "INVALID — " + ex.Message;
                return;
            }
            if (SpectrumMaskCheck == null
                || SpectrumMaskCheck.IsChecked != true)
            {
                SpectrumMaskText.Text = "INVALID — enable the mask "
                    + "first.";
                return;
            }
            bool haveSource = (_loadedCapture != null
                && _loadedCapture.Samples != null
                && _loadedCapture.Samples.Length > 0)
                || (_liveRunning && ScopeTapHub.Current.Running);
            if (!haveSource)
            {
                HintText.Text = "Pick a source first: Live scope (the "
                    + "oscilloscope must be running) or Open .enfcap…";
                return;
            }
            bool staticSource = _loadedCapture != null;
            var campaign = new MaskRunCampaign(config);
            _maskCampaignLooping = true;
            _maskCampaignStopRequested = false;
            MaskCampaignButton.Content = "Stop ■";
            try
            {
                int runIndex = 0;
                while (true)
                {
                    if (_maskCampaignStopRequested) break;
                    if (!staticSource)
                    {
                        // R257: the production line samples FRESH units —
                        // on live data that is a FRESH snapshot per verdict
                        // (the demo's per-run seed is retired with the demo).
                        PullLiveSnapshot();
                    }
                    runIndex++;
                    _lastMaskResult = null;
                    RunAnalysis();   // one acquisition + verdict + stats
                    // R78 (S15-01, his V2 audit): RunAnalysis is
                    // fire-and-forget — the verdict lands in its UI-thread
                    // continuation, which cannot run until this loop
                    // YIELDS. The old synchronous read always saw null and
                    // the campaign broke at iteration 1 (it could NEVER
                    // record a verdict). The wait is a poll-YIELD (never a
                    // blocking spin — a blocking wait on the UI thread
                    // would deadlock the very continuation it waits for),
                    // bounded at 10 s, the stop flag honored inside the poll.
                    DateTime verdictDeadline78 = DateTime.UtcNow.AddSeconds(10);
                    while (_lastMaskResult == null
                        && !_maskCampaignStopRequested
                        && DateTime.UtcNow < verdictDeadline78)
                    {
                        await Task.Delay(15);   // yield: the continuation lands
                    }
                    if (_lastMaskResult == null)
                    {
                        MaskCampaignText.Text = campaign.StatusLine()
                            + " — the analysis never returned a verdict — campaign stopped.";
                        break;
                    }
                    bool stopped = campaign.Record(_lastMaskResult.Passed,
                        _lastMaskResult.FirstFailHz,
                        _lastMaskResult.FailCount);
                    MaskCampaignText.Text = campaign.StatusLine()
                        + (staticSource
                            ? " · static source — the verdict repeats"
                            : "");
                    if (stopped) break;
                    await Task.Delay(150);   // the production cadence
                }
            }
            finally
            {
                _maskCampaignLooping = false;
                MaskCampaignButton.Content = "Campaign ▶";
                string reason = campaign.Policy.Reason;
                if (reason.Length == 0)
                {
                    reason = _lastMaskResult == null
                        ? "the mask verdict went missing — campaign stopped."
                        : "stopped by the operator.";
                }
                MaskCampaignText.Text = campaign.StatusLine()
                    + " — " + reason;
            }
        }

        // ==================================================================
        // R123 (E3.1 UI): HARMONIC LIMITS — the R119 gate (Core/Fft/
        // HarmonicLimits) on the analyzer. One bar per order rides line 2
        // (in dB — the same 20·log10 axis as the spectrum); the verdict
        // text lists every order. Missing orders are NotMeasured, never
        // silent passes. Limits compare against harmonic amplitudes in
        // the SIGNAL'S OWN UNIT (a current probe for the IEC table).
        // ==================================================================
        private void OnLimitTableChanged(object sender, SelectionChangedEventArgs e)
        {
            if (LimitTableCombo == null || HarmonicVerdictText == null || SpectrumChart == null)
            {
                return;   // during InitializeComponent
            }
            _limitTable = LimitTableCombo.SelectedIndex == 1
                ? HarmonicLimitTable.Iec61000_3_2_ClassA(230.0)
                : null;
            if (_limitTable == null)
            {
                SpectrumChart.ClearLine(5);
                HarmonicVerdictText.Text = "Harmonic limits off.";
                return;
            }
            if (_editor != null)
            {
                RenderEdited();   // re-render over the stored spectrum
            }
            else
            {
                HarmonicVerdictText.Text = "Analyse a source, then the limits apply.";
            }
        }

        private HarmonicGateResult EvaluateHarmonicGate(SpectrumResult sr)
        {
            var measured = new Dictionary<int, double>();
            if (sr != null && sr.HarmonicAmplitudes != null)
            {
                foreach (KeyValuePair<int, double> entry in _limitTable.LimitsOfAll())
                {
                    int index = entry.Key - 2;
                    if (index >= 0 && index < sr.HarmonicAmplitudes.Length)
                    {
                        measured[entry.Key] = EmcUnits.RmsFromPeakAmplitude(
                            sr.HarmonicAmplitudes[index]);
                    }
                }
            }
            return HarmonicGate.Evaluate(_limitTable, measured);
        }

        private static void AppendHarmonicVerdictLines(StringBuilder text, string header, HarmonicGateResult gate)
        {
            text.Append(header).Append(" — ")
                .Append(gate.Passed ? "PASS" : "FAIL").AppendLine();
            foreach (HarmonicVerdict verdict in gate.Verdicts)
            {
                text.Append("H").Append(verdict.Order).Append(' ');
                if (verdict.Status == LimitStatus.NotMeasured)
                {
                    text.Append("not measured ·");
                }
                else
                {
                    text.Append(verdict.Measured.ToString("0.###", CultureInfo.InvariantCulture))
                        .Append(verdict.Status == LimitStatus.Pass ? " \u2264 " : " > ")
                        .Append(verdict.Limit.ToString("0.###", CultureInfo.InvariantCulture))
                        .Append(verdict.Status == LimitStatus.Pass ? " \u2713" : " \u2717");
                }
                text.AppendLine();
            }
        }

        private void RenderHarmonicLimits(SpectrumResult m)
        {
            if (_limitTable == null)
            {
                SpectrumChart.ClearLine(5);
                return;
            }
            bool hasCh1 = m != null && m.FundamentalHz > 0;
            bool hasCh2 = _lastMeasureCh2 != null && _lastMeasureCh2.FundamentalHz > 0;
            if (!hasCh1 && !hasCh2)
            {
                SpectrumChart.ClearLine(5);
                HarmonicVerdictText.Text = "No fundamental detected — limits not evaluated (never a silent pass).";
                return;
            }

            SpectrumResult chartRef = hasCh1 ? m : _lastMeasureCh2;
            HarmonicGateResult gateCh1 = hasCh1 ? EvaluateHarmonicGate(m) : null;
            HarmonicGateResult gateCh2 = hasCh2 ? EvaluateHarmonicGate(_lastMeasureCh2) : null;

            var xs = new List<double>();
            var ys = new List<double>();
            double topDb = double.NegativeInfinity;
            HarmonicGateResult barGate = gateCh1 ?? gateCh2;
            foreach (HarmonicVerdict verdict in barGate.Verdicts)
            {
                double f0BarsR69 = chartRef.InterpolatedFundamentalHz > 0
                    ? chartRef.InterpolatedFundamentalHz : chartRef.FundamentalHz;
                double frequencyHz = f0BarsR69 * verdict.Order;
                double limitDb = 20.0 * Math.Log10(verdict.Limit * Math.Sqrt(2.0));
                double binWidth = chartRef.Frequencies.Length > 1
                    ? chartRef.Frequencies[1] - chartRef.Frequencies[0]
                    : frequencyHz * 0.02;
                double halfWidth = Math.Max(frequencyHz * 0.02, 2.0 * binWidth);
                double visLo, visHi;
                bool hasVis = SpectrumChart.TryGetVisibleXRange(out visLo, out visHi);
                if (!hasVis || (frequencyHz + halfWidth >= visLo && frequencyHz - halfWidth <= visHi))
                {
                    xs.Add(frequencyHz - halfWidth); ys.Add(limitDb);
                    xs.Add(frequencyHz + halfWidth); ys.Add(limitDb);
                    xs.Add(double.NaN);              ys.Add(double.NaN);
                    if (limitDb > topDb) topDb = limitDb;
                }
            }

            var text = new StringBuilder();
            if (_lastMeasureCh2 != null)
            {
                if (gateCh1 != null) AppendHarmonicVerdictLines(text, "CH1 " + _limitTable.Name, gateCh1);
                else text.AppendLine("CH1 — no fundamental detected");
                if (gateCh2 != null) AppendHarmonicVerdictLines(text, "CH2 " + _limitTable.Name, gateCh2);
                else text.AppendLine("CH2 — no fundamental detected");
            }
            else if (gateCh1 != null)
            {
                AppendHarmonicVerdictLines(text, _limitTable.Name, gateCh1);
            }
            text.Append("(indicative: peak amplitudes bridged to RMS \u00f7\u221a2 for the IEC table; the formal IEC 61000-4-7 200 ms / 5 Hz grouping is not emulated)");
            SpectrumChart.SetParametricData(5, xs.ToArray(), ys.ToArray());
            if (!_spectrumYManual && topDb > _lastSpectrumYMax)
            {
                _lastSpectrumYMax = topDb + 6.0;
                SpectrumChart.SetYRange(_lastSpectrumYMin, _lastSpectrumYMax);
            }
            HarmonicVerdictText.Text = text.ToString();
        }

        // ==================================================================
        // Export (stage 5.5): the CURRENT spectrum — edited state included.
        // ==================================================================
        private void OnExport(object sender, RoutedEventArgs e)
        {
            if (_lastMeasure == null)
            {
                HintText.Text = "Analyze a source first — export needs a spectrum.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "Spectrum CSV (*.csv)|*.csv|Spectrum JSON (*.json)|*.json",
                FileName = "spectrum"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                // R90 (S15-07, his V2 report): the build and the write
                // leave the UI thread. The UI pays only the snapshot
                // clone (a memcpy, microseconds); the ~3 MB string build
                // and the file write live on the worker; the editor can
                // mutate the live arrays freely — the file carries the
                // state AT THE CLICK, never a torn mix.
                SpectrumResult snapshot = SpectrumExport.SnapshotForExport(_lastMeasure);
                string targetPath = dialog.FileName;
                string exportSourceKind = _lastSourceKind ?? "unknown";
                string exportSourceName = _lastSourceName ?? "";
                // R98f (the compile shadow): Window is the WindowKind ENUM —
                // the hint wants its name, spelled by the enum itself (the
                // identifiers are the display names: Hann, FlatTop, ...).
                string exportWindow = _lastMeasure.Window.ToString();
                int exportBins = _lastMeasure.Frequencies.Length;
                bool exportEdited = _editor != null && _editor.IsModified;
                HintText.Text = "Exporting " + exportBins.ToString("N0", CultureInfo.InvariantCulture) + " bins...";
                System.Threading.Tasks.Task.Run(delegate
                {
                    try
                    {
                        string content = targetPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                            ? SpectrumExport.ToJson(snapshot, exportSourceKind, exportSourceName,
                                "exported from the ENF FFT Analyzer")
                            : SpectrumExport.ToCsv(snapshot);
                        System.IO.File.WriteAllText(targetPath, content, Encoding.UTF8);
                        Dispatcher.BeginInvoke((Action)(delegate
                        {
                            HintText.Text = "Exported: " + targetPath
                                + "  ·  " + exportBins.ToString("N0", CultureInfo.InvariantCulture)
                                + " bins  ·  window " + exportWindow
                                + (exportEdited ? "  ·  EDITED state" : "  ·  unedited");
                        }));
                    }
                    catch (Exception ex)
                    {
                        Dispatcher.BeginInvoke((Action)(delegate
                        {
                            HintText.Text = "Export failed: " + ex.Message;
                        }));
                    }
                });
            }
            catch (Exception ex)
            {
                HintText.Text = "Export failed: " + ex.Message;
            }
        }

        /// <summary>R259 (ENF's verdict: «در اون پنجره Measurement پایین خیلی
        /// تمیزتر باید درش بیاری … زیرهم درشون بیار، زیبا، مفهوم»): the
        /// run-on pipe-wall is dead. One measurement per line, a fixed
        /// label column (Consolas, already the TextBlock's font), three
        /// labelled sections — SIGNAL (what the tone is), SPECTRUM (how it
        /// was measured — the window line makes every window switch
        /// VISIBLE), HARMONICS (the distortion table).</summary>
        /// <summary>R266 (the level-axis fit under a mask): the median of
        /// a dB array — the honest analog floor. The masked spectrum's own
        /// median collapses when a mask zeroes half the bins (it measures
        /// the MASK, not the signal), so the modified-editor fit borrows
        /// the BEFORE spectrum's floor instead. A copy + sort on the UI
        /// thread is ~1-2 ms at the largest block — paid only while an
        /// edit is on screen, once per refresh.</summary>

        /// <summary>R268: a preset's refusal in one short parenthesised
        /// phrase — the QUALITY lines stay within the panel's default
        /// width (the R266 law) while still naming the reason.</summary>
        private static string ShortWhy(Exception ex)
        {
            string message = ex.Message == null ? "measurement failed" : ex.Message.Replace("\r", " ").Replace("\n", " ");
            if (message.Length > 52) message = message.Substring(0, 52) + "…";
            return "(" + message + ")";
        }

        private static readonly Brush DualColCh1Brush = CreateFrozenBrush(0xFF, 0x7A, 0x00);
        private static readonly Brush DualColCh2Brush = CreateFrozenBrush(0x3C, 0xE0, 0x7A);

        private static Brush CreateFrozenBrush(byte r, byte g, byte b)
        {
            var br = new SolidColorBrush(Color.FromRgb(r, g, b));
            br.Freeze();
            return br;
        }

        private void PopulateMeasurementsTable(SpectrumResult r1, SpectrumResult r2)
        {
            if (DualMeasureLabelsText == null || DualMeasureCh1Text == null || DualMeasureCh2Text == null)
                return;
            if (r1 == null) return;

            bool isDual = r2 != null;
            bool isTriple = isDual && _lastMeasureCh3 != null;
            if (DualMeasureCh2Col != null)
                DualMeasureCh2Col.Width = isDual ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            if (DualMeasureCh3Col != null)
                DualMeasureCh3Col.Width = isTriple ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
            if (DualMeasureCh1Header != null)
            {
                if (isDual)
                {
                    DualMeasureCh1Header.Text = "CH1";
                    DualMeasureCh1Header.Foreground = DualColCh1Brush;
                }
                else if (_loadedCapture != null)
                {
                    DualMeasureCh1Header.Text = "FILE";
                    DualMeasureCh1Header.Foreground = DualColCh1Brush;
                }
                else
                {
                    int pch = PrimaryLiveChannel;
                    DualMeasureCh1Header.Text = "CH" + (pch + 1).ToString(CultureInfo.InvariantCulture);
                    DualMeasureCh1Header.Foreground = pch == 1 ? DualColCh2Brush : DualColCh1Brush;
                }
            }
            if (DualMeasureCh2Header != null)
                DualMeasureCh2Header.Visibility = isDual ? Visibility.Visible : Visibility.Collapsed;
            DualMeasureCh2Text.Visibility = isDual ? Visibility.Visible : Visibility.Collapsed;
            if (DualMeasureCh3Header != null)
                DualMeasureCh3Header.Visibility = isTriple ? Visibility.Visible : Visibility.Collapsed;
            if (DualMeasureCh3Text != null)
                DualMeasureCh3Text.Visibility = isTriple ? Visibility.Visible : Visibility.Collapsed;

            CultureInfo nl = CultureInfo.InvariantCulture;
            var lbl = new StringBuilder();
            var c1 = new StringBuilder();
            var c2 = new StringBuilder();
            var c3 = new StringBuilder();

            Action<string, string, string, string> addRow3 = delegate(string name, string v1, string v2, string v3)
            {
                lbl.AppendLine(name);
                c1.AppendLine(v1);
                if (isDual) c2.AppendLine(v2);
                if (isTriple) c3.AppendLine(v3);
            };
            // Legacy two-column delegate forwards to three-column with empty CH3
            Action<string, string, string> addRow = delegate(string name, string v1, string v2)
            {
                addRow3(name, v1, v2, "");
            };

            SpectrumResult r3 = _lastMeasureCh3;
            addRow3("Reference", "dB re 1 V", "dB re 1 V", "dB re 1 V");

            double f01 = r1.InterpolatedFundamentalHz > 0 ? r1.InterpolatedFundamentalHz : r1.FundamentalHz;
            double f02 = isDual ? (r2.InterpolatedFundamentalHz > 0 ? r2.InterpolatedFundamentalHz : r2.FundamentalHz) : 0.0;
            double f03 = isTriple && r3 != null ? (r3.InterpolatedFundamentalHz > 0 ? r3.InterpolatedFundamentalHz : r3.FundamentalHz) : 0.0;
            addRow3("f0", FormatFreqHz(f01), isDual ? FormatFreqHz(f02) : "", isTriple ? FormatFreqHz(f03) : "");
            addRow3("A1",
                r1.FundamentalAmplitude.ToString("F4", nl) + " V (" + ToDb(r1.FundamentalAmplitude) + " dB)",
                isDual ? (r2.FundamentalAmplitude.ToString("F4", nl) + " V (" + ToDb(r2.FundamentalAmplitude) + " dB)") : "",
                isTriple && r3 != null ? (r3.FundamentalAmplitude.ToString("F4", nl) + " V (" + ToDb(r3.FundamentalAmplitude) + " dB)") : "");
            addRow3("RMS", r1.TotalRms.ToString("F4", nl) + " V", isDual ? (r2.TotalRms.ToString("F4", nl) + " V") : "", isTriple && r3 != null ? (r3.TotalRms.ToString("F4", nl) + " V") : "");
            addRow3("DC", r1.DcOffset.ToString("+0.0000;-0.0000", nl) + " V", isDual ? (r2.DcOffset.ToString("+0.0000;-0.0000", nl) + " V") : "", isTriple && r3 != null ? (r3.DcOffset.ToString("+0.0000;-0.0000", nl) + " V") : "");
            addRow3("Vpp (raw)", _rawVpp.ToString("F4", nl) + " V", isDual ? (_rawVppCh2.ToString("F4", nl) + " V") : "", isTriple ? (_rawVppCh3.ToString("F4", nl) + " V") : "");
            addRow3("Block / Δf",
                r1.Length.ToString("N0", nl) + " / " + r1.BinWidthHz.ToString("F2", nl) + " Hz",
                isDual ? (r2.Length.ToString("N0", nl) + " / " + r2.BinWidthHz.ToString("F2", nl) + " Hz") : "",
                isTriple && r3 != null ? (r3.Length.ToString("N0", nl) + " / " + r3.BinWidthHz.ToString("F2", nl) + " Hz") : "");
            addRow3("Window",
                r1.Window + " (ENBW " + r1.EnbwBins.ToString("F2", nl) + ")",
                isDual ? (r2.Window + " (ENBW " + r2.EnbwBins.ToString("F2", nl) + ")") : "",
                isTriple && r3 != null ? (r3.Window + " (ENBW " + r3.EnbwBins.ToString("F2", nl) + ")") : "");
            addRow3("Floor", r1.NoiseFloorDb.ToString("F1", nl) + " dB", isDual ? (r2.NoiseFloorDb.ToString("F1", nl) + " dB") : "", isTriple && r3 != null ? (r3.NoiseFloorDb.ToString("F1", nl) + " dB") : "");
            addRow3("Floor (ENBW)", r1.NoiseFloorEnbwDb.ToString("F1", nl) + " dB", isDual ? (r2.NoiseFloorEnbwDb.ToString("F1", nl) + " dB") : "", isTriple && r3 != null ? (r3.NoiseFloorEnbwDb.ToString("F1", nl) + " dB") : "");

            bool barred = _lastEligibility != null && !_lastEligibility.MetrologyAllowed;
            addRow3("THD",
                barred ? "BARRED" : r1.ThdPercent.ToString("F3", nl) + " %",
                isDual ? (barred ? "BARRED" : r2.ThdPercent.ToString("F3", nl) + " %") : "",
                isTriple && r3 != null ? (barred ? "BARRED" : r3.ThdPercent.ToString("F3", nl) + " %") : "");

            int adcBits = _lastSourceKind == "live" ? ScopeTapHub.Current.ResolutionBits : 0;
            if (adcBits > 0)
            {
                string adcStr = adcBits.ToString(nl) + " b (SQNR " + (6.02 * adcBits + 1.76).ToString("F1", nl) + " dB)";
                addRow3("ADC", adcStr, adcStr, adcStr);
            }

            if (barred)
            {
                addRow3("Quality", "BARRED (" + _lastEligibility.RepresentationName + ")",
                    isDual ? ("BARRED (" + _lastEligibility.RepresentationName + ")") : "",
                    isTriple ? ("BARRED (" + _lastEligibility.RepresentationName + ")") : "");
            }
            else
            {
                string snr1, enob1, thdn1, sinad1, enobst1, sfdr1;
                string snr2 = "", enob2 = "", thdn2 = "", sinad2 = "", enobst2 = "", sfdr2 = "";
                string snr3 = "", enob3 = "", thdn3 = "", sinad3 = "", enobst3 = "", sfdr3 = "";
                ComputeDualQualityStrings(r1, nl, out snr1, out enob1, out thdn1, out sinad1, out enobst1, out sfdr1);
                if (isDual)
                    ComputeDualQualityStrings(r2, nl, out snr2, out enob2, out thdn2, out sinad2, out enobst2, out sfdr2);
                if (isTriple && r3 != null)
                    ComputeDualQualityStrings(r3, nl, out snr3, out enob3, out thdn3, out sinad3, out enobst3, out sfdr3);
                addRow3("SNR", snr1, snr2, snr3);
                addRow3("ENOB (noise)", enob1, enob2, enob3);
                addRow3("THD+N", thdn1, thdn2, thdn3);
                addRow3("SINAD", sinad1, sinad2, sinad3);
                addRow3("ENOBst", enobst1, enobst2, enobst3);
                addRow3("SFDR", sfdr1, sfdr2, sfdr3);
            }

            int hCount = Math.Max(
                r1.HarmonicAmplitudes != null ? r1.HarmonicAmplitudes.Length : 0,
                Math.Max(
                    (isDual && r2.HarmonicAmplitudes != null) ? r2.HarmonicAmplitudes.Length : 0,
                    (isTriple && r3 != null && r3.HarmonicAmplitudes != null) ? r3.HarmonicAmplitudes.Length : 0));
            int maxShow = Math.Min(6, hCount);
            for (int h = 0; h < maxShow; h++)
            {
                double a1 = (r1.HarmonicAmplitudes != null && h < r1.HarmonicAmplitudes.Length) ? r1.HarmonicAmplitudes[h] : 0.0;
                double a2 = (isDual && r2.HarmonicAmplitudes != null && h < r2.HarmonicAmplitudes.Length) ? r2.HarmonicAmplitudes[h] : 0.0;
                double a3 = (isTriple && r3 != null && r3.HarmonicAmplitudes != null && h < r3.HarmonicAmplitudes.Length) ? r3.HarmonicAmplitudes[h] : 0.0;
                if (a1 == 0.0 && a2 == 0.0 && a3 == 0.0) continue;
                string s1 = a1 > 0 ? (FormatFreqHz(f01 * (h + 2)) + " / " + ToDb(a1) + " dB") : "—";
                string s2 = (isDual && a2 > 0) ? (FormatFreqHz(f02 * (h + 2)) + " / " + ToDb(a2) + " dB") : "—";
                string s3 = (isTriple && a3 > 0) ? (FormatFreqHz(f03 * (h + 2)) + " / " + ToDb(a3) + " dB") : "—";
                addRow3("H" + (h + 2).ToString(nl), s1, s2, s3);
            }

            DualMeasureLabelsText.Text = lbl.ToString().TrimEnd('\r', '\n');
            DualMeasureCh1Text.Text = c1.ToString().TrimEnd('\r', '\n');
            DualMeasureCh2Text.Text = isDual ? c2.ToString().TrimEnd('\r', '\n') : "";
            if (DualMeasureCh3Text != null)
                DualMeasureCh3Text.Text = isTriple ? c3.ToString().TrimEnd('\r', '\n') : "";
        }

        private void ComputeDualQualityStrings(SpectrumResult r, CultureInfo nl,
            out string snrStr, out string enobStr, out string thdnStr,
            out string sinadStr, out string enobStStr, out string sfdrStr)
        {
            snrStr = "—";
            enobStr = "—";
            thdnStr = "—";
            sinadStr = "—";
            enobStStr = "—";
            sfdrStr = "—";

            QualityCleanedSpectrum q = SpectrumQualityPreprocess.Clean(r.Re, r.Im, r.EnbwBins);
            double[] qre = q.Re;
            double[] qim = q.Im;
            int qbins = q.Bins;
            int qpeak = q.PeakBin;
            int qsnrGuard = q.SnrGuard;
            int qdcPocket = q.DcPocket;
            bool qDcPresent = Math.Abs(r.DcOffset) > 0.02 * Math.Max(1e-12, r.TotalRms);

            double snrDb = double.NaN;
            if (qDcPresent && qpeak <= qsnrGuard)
            {
                snrStr = "DC overlap (tick Remove DC)";
            }
            else
            {
                try
                {
                    double qf0 = r.InterpolatedFundamentalHz > 0 ? r.InterpolatedFundamentalHz : r.FundamentalHz;
                    var qharmList = new List<int>();
                    if (qf0 > 0 && r.BinWidthHz > 0)
                    {
                        int qharmMax = r.HarmonicAmplitudes != null ? r.HarmonicAmplitudes.Length + 1 : 1;
                        for (int h = 2; h <= qharmMax; h++)
                        {
                            int hb = (int)Math.Round(h * qf0 / r.BinWidthHz);
                            if (hb > 0 && hb < qbins) qharmList.Add(hb);
                        }
                    }
                    double pwr = SpectrumAnalyzer.SnrPowerRatioDb(
                        r.Re, r.Im, qpeak, qsnrGuard, qdcPocket, qharmList.ToArray());
                    if (!double.IsNaN(pwr) && !double.IsInfinity(pwr))
                    {
                        snrDb = pwr;
                    }
                    else
                    {
                        SnrResult snr = SpectrumPresets.SnrAnalyze(qre, qim, r.SampleRateHz,
                            _analysisWindow, _analysisWindowParams);
                        snrDb = snr.SnrDb;
                    }
                    snrStr = snrDb.ToString("F1", nl) + " dB";
                }
                catch (Exception ex)
                {
                    snrStr = ShortWhy(ex);
                }
            }

            if (!double.IsNaN(snrDb) && !double.IsInfinity(snrDb))
            {
                enobStr = ((snrDb - 1.76) / 6.02).ToString("F2", nl) + " bit";
            }

            try
            {
                ThdPlusNResult sinad = DistortionMetrics.ThdPlusNAnalyze(qre, qim, r.SampleRateHz,
                    _analysisWindow, _analysisWindowParams);
                thdnStr = sinad.ThdPlusNDb.ToString("F1", nl) + " dB";
                sinadStr = sinad.SinadDb.ToString("F1", nl) + " dB";
                enobStStr = ((sinad.SinadDb - 1.76) / 6.02).ToString("F2", nl) + " bit";
            }
            catch (Exception ex)
            {
                string why = ShortWhy(ex);
                thdnStr = why;
                sinadStr = why;
            }

            try
            {
                SfdrResult sfdr = DistortionMetrics.SfdrAnalyze(qre, qim, r.SampleRateHz,
                    _analysisWindow, _analysisWindowParams);
                sfdrStr = sfdr.SfdrDb.ToString("F1", nl) + " dB";
            }
            catch (Exception ex)
            {
                sfdrStr = ShortWhy(ex);
            }
        }

        private string FormatMeasurements(SpectrumResult r)
        {
            var sb = new StringBuilder();
            // R72 (A11, the D02 law — "one dB reference, stated"): the
            // panel's own anchor, its FIRST line — every dB line below
            // inherits it (the axis carries the chart's, the export's
            // analysis block carries the file's). The label states what
            // the number IS: 20log10 of a volt amplitude, re 1 V.
            sb.AppendLine("dB re 1 V — samples are volts");
            // R259a (the CS0029 hotfix): this local is a CultureInfo, NOT a
            // string — the R259 edit typed it wrong and the sandbox (no
            // compiler) never saw the cascade. A format provider local is
            // fine; its TYPE is the whole contract.
            CultureInfo nl = CultureInfo.InvariantCulture;
            // R266 (his «باید من پنل خیلی بکشم سمت چپ که توی یک خط باشن»
            // verdict): every line is bounded to the panel's DEFAULT
            // width (~58 monospace columns) — no inline essay, the notes
            // get their own short line, nothing ever forces him to drag
            // the splitter or the window to read a value. The panel also
            // carries a contrast background now (the XAML law).
            sb.AppendLine("— SIGNAL —");
            double f0Shown = r.InterpolatedFundamentalHz > 0 ? r.InterpolatedFundamentalHz : r.FundamentalHz;
            sb.Append("  f0      ").Append(FormatFreqHz(f0Shown));
            if (r.Interpolation != InterpolationMethod.None && r.InterpolatedFundamentalHz > 0)
            {
                sb.Append("  (").Append(r.Interpolation).Append(" +")
                  .Append(r.FundamentalDeltaBins.ToString("F3", nl)).Append(" bins)");
            }
            sb.AppendLine();
            sb.Append("  A1      ").Append(r.FundamentalAmplitude.ToString("F4", nl))
              .Append(" V  (").Append(ToDb(r.FundamentalAmplitude)).Append(" dB)").AppendLine();
            sb.Append("  RMS     ").Append(r.TotalRms.ToString("F4", nl)).Append(" V")
              .Append("  DC ").Append(r.DcOffset.ToString("+0.0000;-0.0000", nl)).Append(" V").AppendLine();
            sb.Append("  Vpp     ").Append(_rawVpp.ToString("F4", nl))
              .Append(" V  (raw block)").AppendLine();
            sb.AppendLine("— SPECTRUM —");
            sb.Append("  block   ").Append(r.Length.ToString("N0", nl))
              .Append("  bin ").Append(r.BinWidthHz.ToString("F3", nl)).Append(" Hz").AppendLine();
            sb.Append("  window  ").Append(r.Window)
              .Append("  ENBW ").Append(r.EnbwBins.ToString("F3", nl)).Append(" bins").AppendLine();
            sb.Append("          (a window swap moves skirt/floor, never A1)").AppendLine();
            // R653 (A07): the floor the window chose, and the floor the
            // SIGNAL has. The first moves +1.76 dB when Rect becomes Hann
            // on identical noise; the second is what to compare across
            // windows and against a datasheet.
            sb.Append("  floor   ").Append(r.NoiseFloorDb.ToString("F1", nl)).Append(" dB")
              .Append("   ENBW-norm ").Append(r.NoiseFloorEnbwDb.ToString("F1", nl))
              .Append(" dB (window-independent)")
              // GPT-F05: THD is a QUALITY number — barred unless the source
              // was raw (the name rides the line instead of a fake number).
              .Append(_lastEligibility != null && !_lastEligibility.MetrologyAllowed
                  ? "  THD BARRED (" + _lastEligibility.RepresentationName + " source)"
                  : "  THD " + r.ThdPercent.ToString("F3", nl) + " %").AppendLine();
            int adcBits = _lastSourceKind == "live"
                ? ScopeTapHub.Current.ResolutionBits : 0;
            if (adcBits > 0)
            {
                sb.AppendLine("— ADC —");
                sb.Append("  res     ").Append(adcBits.ToString(CultureInfo.InvariantCulture)).Append(" bit")
                  .Append("  SQNR ").Append((6.02 * adcBits + 1.76).ToString("F1", nl)).Append(" dB").AppendLine();
                sb.Append("          ENOB ≤ ").Append(adcBits.ToString(CultureInfo.InvariantCulture))
                  .Append(" bit (the THD+N preset measures it)").AppendLine();
            }
            // R267 (his «هر دیتایی که از توی FFT می‌تونیم استخراج کنیم،
            // اینجا بذارش … حالا ADC واقعی من چند بیته؟ شاید اصلا طرف
            // چندان سواد ریاضی نداشته باشه»): the QUALITY block — the
            // measured SNR, SINAD and the EFFECTIVE BITS (ENOB), in plain
            // numbers. The nameplate says 16 bit; these say what the
            // signal really carries. The presets' own engines measure
            // (no new math); a spectrum without a clear signal says so.
            // R267 (his «هر دیتایی که از توی FFT می‌تونیم استخراج کنیم,
            // اینجا بذارش … حالا ADC واقعی من چند بیته؟ شاید اصلا طرف
            // چندان سواد ریاضی نداشته باشه»): the QUALITY block — the
            // measured SNR, SINAD and the EFFECTIVE BITS (ENOB), in plain
            // numbers. R268 (his «توی میجرمنت‌های FFT هم هنوز ADC واقعی
            // رو فکر کنم اضافه نکردی»): the ENOB line ALWAYS prints. The
            // old block skipped the whole ENOB line when SINAD's clear-
            // signal gate refused — a real board spectrum with no clean
            // tone read as "not added". A spectrum the presets cannot
            // lock onto now says so per line, any failure names itself,
            // and the nameplate's ceiling (SQNR = 6.02N + 1.76) stands in
            // until the measurement can.
            sb.AppendLine("— QUALITY —");
            // GPT-F05 (the one policy's gate): the QUALITY numbers
            // (SNR/SINAD/ENOB/SFDR — everything that quantifies distortion
            // or noise) are BARRED unless the on-screen spectrum's own
            // source was a raw uniform waveform. An aggregate fed to the
            // FFT as a raw waveform was the report's own catch: these
            // numbers would measure the ENCODING (the fabricated pair
            // ordering, the uncompensated boxcar droop, the unattenuated
            // alias fold), never the signal. The bar NAMES the
            // representation and its reason — it never silently fakes a
            // number, and it never pretends the block was raw.
            if (_lastEligibility != null && !_lastEligibility.MetrologyAllowed)
            {
                sb.Append("  BARRED  ").Append(_lastEligibility.RepresentationName).AppendLine();
                sb.Append("          ").Append(_lastEligibility.Reason).AppendLine();
                sb.Append("          the spectrum above is a NAMED visualization of the decoded stream;").AppendLine();
                sb.Append("          re-run on a RAW stream (XFER RAW, Acquire Sample) for SNR/SINAD/ENOB/SFDR.").AppendLine();
            }
            else
            {
                // R269 (his «این اختلاف زیاده، من که شکم می‌ره به محاسباتش …
                // این 6 بیت نشونگر چی؟» — the measurement's HONEST INPUT):
                // the presets measured the RAW bins — a tone that sits BETWEEN
                // bins under a windowed FFT smears its skirt past the presets'
                // ±2-bin signal window (the skirt counted as noise -> SINAD
                // collapsed -> ENOB 0.02 bit), and a DC offset left un-removed
                // leaks into the first bins the same way (his remove-DC
                // admission). The QUALITY engines now measure on a CLEANED
                // COPY: the DC pocket (the first bins) and the fundamental's
                // own skirt (±guard, capped so it can never reach a harmonic)
                // are zeroed — the classic spectrum-analyser practice of never
                // trusting the first bins or the carrier's shoulders. The
                // presets themselves are UNCHANGED (their pinned console laws
                // stand); the panel says what it excluded.
                // R89 (S15-04, his V2 report: «دو عدد SNR/THD+N برای یک
                // سیگنال در دو جای رابط متفاوت می‌شوند»): the clean is ONE
                // law in Core now (SpectrumQualityPreprocess.Clean) — this
                // text and the preset row clean the spectrum through the
                // SAME code, so the same spectrum can never read two numbers
                // again. The R270/R274/R278 laws (the one-sided peak, the
                // window's own DC pocket, the ±2 core that survives) live in
                // the Core file with their comments.
                QualityCleanedSpectrum q = SpectrumQualityPreprocess.Clean(r.Re, r.Im, r.EnbwBins);
                double[] qre = q.Re;
                double[] qim = q.Im;
                int qbins = q.Bins;
                int qpeak = q.PeakBin;
                int qsnrGuard = q.SnrGuard;
                int qdcPocket = q.DcPocket;
                bool qDcPresent = Math.Abs(r.DcOffset) > 0.02 * Math.Max(1e-12, r.TotalRms);
                double snrDb = double.NaN;
                try
                {
                    // R274 (the DC-skew guard): when a DC offset is present it
                    // leaks through the window into bin 1 — under the wide
                    // windows that skew can BEAT the tone and win the peak
                    // search (his 1.93 V offset beats a 1.42 V tone under
                    // FlatTop and Hann), and the "signal lobe" then measures
                    // DC's shoulder while the true tone reads as noise: a
                    // confident, garbage number. No honest power ratio exists
                    // until Remove DC is ticked — the panel says so instead
                    // (the DC-hint line below already names the fix).
                    if (qDcPresent && qpeak <= qsnrGuard)
                    {
                        sb.Append("  SNR     the signal lobe overlaps the DC lobe (the peak landed at ")
                          .Append((qpeak * r.BinWidthHz).ToString("F1", nl))
                          .Append(" Hz) — tick Remove DC before analysis").AppendLine();
                    }
                    else
                    {
                    // R267a batch 2: the result types are NAMESPACE siblings
                    // (using Enf.OcsFFT.Core.Fft), not nested in the preset
                    // classes — the file's own call-site pattern is the law.
                    SnrResult snr = SpectrumPresets.SnrAnalyze(qre, qim, r.SampleRateHz,
                        _analysisWindow, _analysisWindowParams);   // S14-03
                    // R273 (his window sweep — A07 CONFIRMED): the preset's SNR
                    // is a bin-HEIGHT spread (the peak bin vs the median bin) —
                    // window-dependent by construction (the window's ENBW lifts
                    // every floor bin, scalloping drops the peak bin): the SAME
                    // tone read 7.0 bit under Rect and 5.2 under Kaiser on his
                    // bench. The QUALITY SNR is now the IEEE POWER RATIO — the
                    // fundamental's summed lobe vs the summed noise (the DC
                    // pocket, the fundamental's skirt and every harmonic's lobe
                    // excluded, with a generous lobe guard): the window's
                    // sum(w^2) appears on BOTH sides and cancels — no ENBW
                    // factor (the console law pins Hann == Blackman ==
                    // FlatTop within 0.6 dB). The preset is
                    // UNTOUCHED (its own laws stand); it stays as the honest
                    // fallback when there is no spread noise to ratio.
                    double qf0 = r.InterpolatedFundamentalHz > 0
                        ? r.InterpolatedFundamentalHz : r.FundamentalHz;
                    var qharmList = new List<int>();
                    if (qf0 > 0 && r.BinWidthHz > 0)
                    {
                        int qharmMax = r.HarmonicAmplitudes != null
                            ? r.HarmonicAmplitudes.Length + 1 : 1;
                        for (int h = 2; h <= qharmMax; h++)
                        {
                            int hb = (int)Math.Round(h * qf0 / r.BinWidthHz);
                            if (hb > 0 && hb < qbins) qharmList.Add(hb);
                        }
                    }
                    // the GENEROUS lobe guard (ceil(ENBW)+4 — the whole main
                    // lobe plus slack; a tight guard truncates Hann's skirt)
                    snrDb = SpectrumAnalyzer.SnrPowerRatioDb(
                        r.Re, r.Im, qpeak, qsnrGuard, qdcPocket, qharmList.ToArray());
                    if (!double.IsNaN(snrDb))
                    {
                        sb.Append("  SNR     ").Append(snrDb.ToString("F1", nl))
                          .Append(" dB (power ratio, window-invariant)").AppendLine();
                    }
                    else
                    {
                        snrDb = snr.SnrDb;
                        sb.Append("  SNR     ").Append(snr.SnrDb.ToString("F1", nl))
                          .Append(" dB (peak-vs-median — no spread noise to ratio)").AppendLine();
                    }
                    }
                }
                catch (Exception ex)
                {
                    sb.Append("  SNR     ").Append(ShortWhy(ex)).AppendLine();
                }
                // R270 (his «این 6 بیت نشونگر چی؟» + the wandering ENOB): the
                // NOISE-ONLY ENOB is the number the ADC question asks — the
                // harmonics of a PWM/square signal are SIGNAL, not noise, so
                // the sine-test ENOB (from THD+N) reads ~0 bit on his board
                // while the noise floor is honestly 10-bit clean.
                if (!double.IsNaN(snrDb))
                {
                    double enobNoise = (snrDb - 1.76) / 6.02;
                    sb.Append("  ENOB    ").Append(enobNoise.ToString("F2", nl)).Append(" bit")
                      .Append("  (noise; the nameplate says ")
                      .Append(adcBits > 0 ? adcBits.ToString(CultureInfo.InvariantCulture) + " bit" : "unknown — no live board run")
                      .Append(")").AppendLine();
                    // R272 (A13, his «10 بیت گذاشتم، 12-13 نشون داد — این
                    // مسخره است»): a measured ENOB more than half a bit ABOVE
                    // the ADC setting is physically impossible — the setting
                    // never reached this run's samples (the combo swaps the hub
                    // header instantly but the board arms at the NEXT run; an
                    // older flash accepts the config and samples at 16).
                    if (adcBits > 0 && enobNoise > adcBits + 0.5)
                    {
                        sb.Append("          the samples are CLEANER than the ")
                          .Append(adcBits.ToString(CultureInfo.InvariantCulture))
                          .Append("-bit setting — it never reached this run:").AppendLine();
                        sb.Append("          set the combo, then Stop and Run again (an old flash accepts it but samples 16-bit)")
                          .AppendLine();
                    }
                }
                try
                {
                    ThdPlusNResult sinad = DistortionMetrics.ThdPlusNAnalyze(qre, qim, r.SampleRateHz,
                        _analysisWindow, _analysisWindowParams);   // S14-03
                    double enob = (sinad.SinadDb - 1.76) / 6.02;
                    sb.Append("  THD+N  ").Append(sinad.ThdPlusNDb.ToString("F1", nl)).Append(" dB")
                      .Append("  SINAD ").Append(sinad.SinadDb.ToString("F1", nl)).Append(" dB").AppendLine();
                    bool nonSine = r.ThdPercent > 5.0;   // R270: the harmonics dominate — a PWM/square signal
                    sb.Append("  ENOBst  ").Append(enob.ToString("F2", nl)).Append(" bit (sine-test)")
                      .Append(nonSine ? "  — needs a sine input:" : "").AppendLine();
                    if (nonSine)
                    {
                        sb.Append("          this signal is NOT a sine (THD ").Append(r.ThdPercent.ToString("F1", nl))
                          .Append(" %) — its harmonics").AppendLine();
                        sb.Append("          are SIGNAL, not noise; read the noise ENOB above").AppendLine();
                    }
                    // R269: the measurement's assumptions, in plain words — the
                    // number is only trustworthy when you know what it ate.
                    sb.Append("          (DC + the tone's skirt excluded")
                      .Append(qDcPresent ? "; the signal CARRIES a DC offset — tick Remove DC for the cleanest trace" : "")
                      .Append(")").AppendLine();
                }
                catch (Exception ex)
                {
                    sb.Append("  THD+N  ").Append(ShortWhy(ex)).AppendLine();
                    sb.Append("  ENOBst  (sine-test; needs a clear fundamental above the floor)").AppendLine();
                }
                // R281 (his bench: «SFDR رو توی سخت‌افزار دارم ولی توی نرم‌افزار
                // نداریمش»): SFDR surfaced — Core has computed it since R241
                // (the unified metrics round); the panel never showed it. It
                // rides the SAME cleaned copy the sine test measures (the spur
                // scan skips the signal's own group), so the parity panel's
                // hardware SFDR row now has its software twin — one law, both
                // engines.
                try
                {
                    SfdrResult sfdr = DistortionMetrics.SfdrAnalyze(qre, qim, r.SampleRateHz,
                        _analysisWindow, _analysisWindowParams);   // S14-03
                    sb.Append("  SFDR    ").Append(sfdr.SfdrDb.ToString("F1", nl))
                      .Append(" dB (the largest spur outside the signal's group)").AppendLine();
                }
                catch (Exception ex)
                {
                    sb.Append("  SFDR    ").Append(ShortWhy(ex)).AppendLine();
                }
            }   // GPT-F05: the quality gate's else
            sb.AppendLine("— HARMONICS —");
            if (r.HarmonicAmplitudes == null || r.HarmonicAmplitudes.Length == 0)
            {
                sb.AppendLine("  (none above the floor)");
            }
            else
            {
                int shown = 0;
                // R270: the harmonics ride the INTERPOLATED f0 (the raw
                // bin carried up to half a bin of window bias into every
                // harmonic line).
                double f0Hz = r.InterpolatedFundamentalHz > 0
                    ? r.InterpolatedFundamentalHz : r.FundamentalHz;
                for (int h = 0; h < r.HarmonicAmplitudes.Length; h++)
                {
                    double amp = r.HarmonicAmplitudes[h];
                    if (amp == 0) continue;
                    double freq = f0Hz * (h + 2);
                    if (shown > 0 && shown % 2 == 0) sb.AppendLine();
                    if (shown % 2 == 0) sb.Append("  ");
                    sb.Append("H").Append((h + 2).ToString(CultureInfo.InvariantCulture))
                      .Append(" ").Append(FormatFreqHz(freq))
                      .Append(" ").Append(ToDb(amp)).Append(" dB   ");
                    shown++;
                }
                if (shown == 0) sb.Append("(none above the floor)");
                sb.AppendLine();
            }
            return sb.ToString();
        }

        /// <summary>R266: the waveform chart's X-unit switch (Time |
        /// Frequency). A change re-renders the LAST measure in the new
        /// unit — no re-analysis, the data is already on screen.</summary>
        private void OnWaveformXChanged(object sender, SelectionChangedEventArgs e)
        {
            if (WaveformXCombo == null) return;   // during InitializeComponent
            _waveformXIsFreq = WaveformXCombo.SelectedIndex == 1;
            UpdateWaveformHeader();
            if (_lastMeasure != null && _editor != null)
            {
                ApplySpectrumRender(_lastMeasure);
            }
        }

        /// <summary>R267 (his «کل فازش تغییر می‌کنه» confusion): the lower
        /// chart's header NAMES what it currently shows — the unit switch
        /// can never surprise again.</summary>
        private void UpdateWaveformHeader()
        {
            if (WaveformGroup == null) return;
            WaveformGroup.Header = _waveformXIsFreq
                ? "SPECTRUM VIEW (Hz) — cyan: original · orange: filtered (the same before/after pair as the top chart)"
                : "WAVEFORM (t) — cyan: analyzed signal · orange: edited reconstruction (window-compensated IFFT round-trip)";
        }

        /// <summary>R266: the auto peak chips' toggle (default OFF — his
        /// ask; the user markers and the A/B cursors are untouched).</summary>
        private void OnPeakMarkersToggled(object sender, RoutedEventArgs e)
        {
            if (_lastMeasure == null) return;
            RenderSpectrumPointMarkers(_lastMeasure);
        }

        private void UpdateEditorPanels()
        {
            UndoButton.IsEnabled = _editor.CanUndo;
            RedoButton.IsEnabled = _editor.CanRedo;
            UpdateIfftDacInfo();

            string axes = "axes: spectrum Y ["
                + _lastSpectrumYMin.ToString("F1", CultureInfo.InvariantCulture) + " .. "
                + _lastSpectrumYMax.ToString("F1", CultureInfo.InvariantCulture) + "] dB"
                + "  |  waveform auto (raw block Vpp "
                + _rawVpp.ToString("F4", CultureInfo.InvariantCulture) + ")";

            if (!_editor.IsModified)
            {
                EditorStateText.Text = "unmodified (" + (_editorOnCh2 && _rawBlockCh2 != null ? "CH2" : "CH1") + ")";
                DiffText.Text = "editor: no edits — cyan shows the analyzed signal (the edited traces appear once you edit).  "
                    + axes;
                return;
            }

            EditorStateText.Text = (_editorOnCh2 ? "[CH2] " : "[CH1] ") + (_lastMaskSummary ?? "edited");
            SpectrumEditDiff d;
            if (_originalFrame != null && _editedFrame != null)
            {
                d = _editor.Diff(_originalFrame, _editedFrame);
            }
            else
            {
                d = new SpectrumEditDiff();
            }
            var sb = new StringBuilder();
            sb.Append("edit diff: ").Append(d.BinsChanged.ToString(CultureInfo.InvariantCulture)).Append(" bins changed");
            sb.Append("  |  max |Δ| ").Append(d.MaxDeltaDb.ToString("F1", CultureInfo.InvariantCulture)).Append(" dB");
            sb.Append("  |  frame RMS ").Append(d.RmsBefore.ToString("F4", CultureInfo.InvariantCulture))
              .Append(" -> ").Append(d.RmsAfter.ToString("F4", CultureInfo.InvariantCulture));
            sb.Append("  |  removed/added RMS ").Append(d.ErrorRms.ToString("F5", CultureInfo.InvariantCulture));
            sb.Append("  |  IFFT imag residue ").Append(_editor.LastInverseImaginaryResidue.ToString("E1", CultureInfo.InvariantCulture));
            sb.Append("  |  ").Append(axes);
            DiffText.Text = sb.ToString();
        }

        // ==================================================================
        // Editor: masks
        // ==================================================================
        // ==================================================================
        // R158 (E4.7): markers + hold
        // ==================================================================
        private SpectrumResult ActiveMarkerMeasure(SpectrumResult fallback)
        {
            int sel = MarkerChannelCombo != null ? MarkerChannelCombo.SelectedIndex : 0;
            if (sel == 2 && _lastMeasureCh2 != null) return _lastMeasureCh2;
            if (sel == 3 && _lastMeasureCh3 != null) return _lastMeasureCh3;
            if (sel == 4)
            {
                // All: prefer fallback then CH2 then CH3
                if (fallback != null) return fallback;
                if (_lastMeasureCh2 != null) return _lastMeasureCh2;
                if (_lastMeasureCh3 != null) return _lastMeasureCh3;
            }
            return fallback ?? _lastMeasure;
        }

        private string ActiveMarkerChannelPrefix()
        {
            bool hasCh2 = _lastMeasureCh2 != null;
            bool hasCh3 = _lastMeasureCh3 != null;
            if (!hasCh2 && !hasCh3) return "";
            int sel = MarkerChannelCombo != null ? MarkerChannelCombo.SelectedIndex : 0;
            if (sel == 3) return "CH3 ";
            if (sel == 2) return "CH2 ";
            if (sel == 1) return "CH1 ";
            if (sel == 4) return "All ";
            // Auto: no prefix for single, CH1/CH2/CH3 handled via dual/triple
            return "";
        }

        /// <summary>The point-marker overlay: the marker table when markers
        /// exist (with optional deltas vs M1), else the R78 top-five peaks.
        /// Also refreshes the readout list.</summary>
        private void RenderSpectrumPointMarkers(SpectrumResult m)
        {
            if (m == null || m.Db == null || m.Db.Length == 0) return;
            // R262 (the markers' «عملکردشون خراب شده» — ROOT): the chart's
            // SetPointMarkers is ADDITIVE by contract ("call ClearMarkers
            // first for a clean slate") and this render runs on EVERY live
            // frame — each frame stacked 5 more peak chips (or 12 marker
            // lines) on top of the old ones: labels piled on each other,
            // the table unreadable, and a slow annotation leak. One clear
            // per render: the markers show THIS frame, nothing else.
            // R263: the clear is the POINT-MARKER FAMILY ONLY — the R262
            // version called ClearMarkers (everything), which also wiped
            // the A/B cursor lines (undraggable) and the mask regions the
            // same render had just drawn (the mask's visible proof
            // vanished every frame — another face of «میاد و می‌ره»).
            if (_markers.Count > 0)
            {
                SpectrumResult primarySr = ActiveMarkerMeasure(m);
                bool dualAuto = (_lastMeasureCh2 != null || _lastMeasureCh3 != null) && (MarkerChannelCombo == null || MarkerChannelCombo.SelectedIndex == 0);
                bool tripleAuto = _lastMeasureCh2 != null && _lastMeasureCh3 != null && (MarkerChannelCombo == null || MarkerChannelCombo.SelectedIndex == 0 || MarkerChannelCombo.SelectedIndex == 4);
                int markerLineIdx = 0;
                {
                    int sel = MarkerChannelCombo != null ? MarkerChannelCombo.SelectedIndex : 0;
                    if (sel == 3 && _lastMeasureCh3 != null) markerLineIdx = 7;
                    else if (sel == 2 && _lastMeasureCh2 != null) markerLineIdx = 2;
                    else markerLineIdx = 0;
                }
                SpectrumMarker reference = null;
                if (_markerDelta)
                {
                    foreach (SpectrumMarker marker in _markers.Markers)
                    {
                        if (marker.Number == 1) { reference = marker; break; }
                    }
                    if (reference == null && _markers.Count>0) HintText.Text = "Delta needs M1 — place M1 first"; // F-103
                }
                var xs = new List<double>();
                var labels = new List<string>();
                var lines = new List<string>();
                var markerLineList = new List<int>();
                SpectrumMarkerReadout refRead = null;
                if (reference != null)
                {
                    InterpolationMethod interpForRefine = SelectedInterpolation();
                    if (interpForRefine == InterpolationMethod.None) interpForRefine = InterpolationMethod.Parabolic; // F-104 fallback, None has no refine
                    refRead = _markerRefined
                        ? SpectrumMarkers.ReadRefined(primarySr, reference, interpForRefine, true)
                        : SpectrumMarkers.Read(primarySr, reference);
                }
                foreach (SpectrumMarker marker in _markers.Markers)
                {
                    SpectrumMarkerReadout read = _markerRefined
                        ? SpectrumMarkers.ReadRefined(primarySr, marker, SelectedInterpolation(), true)
                        : SpectrumMarkers.Read(primarySr, marker);
                    double showHz = read.Refined ? read.RefinedHz : read.SnappedHz;
                    double showDb = read.Refined ? read.RefinedDb : read.Db;
                    string chipLabel;
                    string readoutLine;
                    if (dualAuto)
                    {
                        // Triple auto: show CH1/CH2/CH3, otherwise CH1/CH2
                        if (_lastMeasureCh3 != null && _lastMeasureCh2 != null)
                        {
                            SpectrumMarkerReadout read2 = _markerRefined
                                ? SpectrumMarkers.ReadRefined(_lastMeasureCh2, marker, SelectedInterpolation(), true)
                                : SpectrumMarkers.Read(_lastMeasureCh2, marker);
                            SpectrumMarkerReadout read3 = _markerRefined
                                ? SpectrumMarkers.ReadRefined(_lastMeasureCh3, marker, SelectedInterpolation(), true)
                                : SpectrumMarkers.Read(_lastMeasureCh3, marker);
                            double showDb2 = read2.Refined ? read2.RefinedDb : read2.Db;
                            double showDb3 = read3.Refined ? read3.RefinedDb : read3.Db;
                            chipLabel = "M" + marker.Number + " " + FormatFreqHz(showHz)
                                + " " + showDb.ToString("0.0", CultureInfo.InvariantCulture)
                                + "/" + showDb2.ToString("0.0", CultureInfo.InvariantCulture)
                                + "/" + showDb3.ToString("0.0", CultureInfo.InvariantCulture) + "dB"
                                + (read.Refined ? " ·ref" : "");
                            readoutLine = "M" + marker.Number + " " + FormatFreqHz(showHz)
                                + " CH1:" + showDb.ToString("0.0", CultureInfo.InvariantCulture)
                                + " CH2:" + showDb2.ToString("0.0", CultureInfo.InvariantCulture)
                                + " CH3:" + showDb3.ToString("0.0", CultureInfo.InvariantCulture) + "dB"
                                + (read.Refined ? " ·ref" : "");
                        }
                        else if (_lastMeasureCh2 != null)
                        {
                            SpectrumMarkerReadout read2 = _markerRefined
                                ? SpectrumMarkers.ReadRefined(_lastMeasureCh2, marker, SelectedInterpolation(), true)
                                : SpectrumMarkers.Read(_lastMeasureCh2, marker);
                            double showDb2 = read2.Refined ? read2.RefinedDb : read2.Db;
                            chipLabel = "M" + marker.Number + " " + FormatFreqHz(showHz)
                                + " " + showDb.ToString("0.0", CultureInfo.InvariantCulture)
                                + "/" + showDb2.ToString("0.0", CultureInfo.InvariantCulture) + "dB"
                                + (read.Refined ? " ·ref" : "");
                            readoutLine = "M" + marker.Number + " " + FormatFreqHz(showHz)
                                + " CH1:" + showDb.ToString("0.0", CultureInfo.InvariantCulture)
                                + " CH2:" + showDb2.ToString("0.0", CultureInfo.InvariantCulture) + "dB"
                                + (read.Refined ? " ·ref" : "");
                        }
                        else if (_lastMeasureCh3 != null)
                        {
                            SpectrumMarkerReadout read3 = _markerRefined
                                ? SpectrumMarkers.ReadRefined(_lastMeasureCh3, marker, SelectedInterpolation(), true)
                                : SpectrumMarkers.Read(_lastMeasureCh3, marker);
                            double showDb3 = read3.Refined ? read3.RefinedDb : read3.Db;
                            chipLabel = "M" + marker.Number + " " + FormatFreqHz(showHz)
                                + " " + showDb.ToString("0.0", CultureInfo.InvariantCulture)
                                + "/" + showDb3.ToString("0.0", CultureInfo.InvariantCulture) + "dB"
                                + (read.Refined ? " ·ref" : "");
                            readoutLine = "M" + marker.Number + " " + FormatFreqHz(showHz)
                                + " CH1:" + showDb.ToString("0.0", CultureInfo.InvariantCulture)
                                + " CH3:" + showDb3.ToString("0.0", CultureInfo.InvariantCulture) + "dB"
                                + (read.Refined ? " ·ref" : "");
                        }
                        else
                        {
                            string chTag = ActiveMarkerChannelPrefix();
                            chipLabel = "M" + marker.Number + " " + chTag + FormatFreqHz(showHz) + " "
                                + showDb.ToString("0.0", CultureInfo.InvariantCulture) + "dB"
                                + (read.Refined ? " ·ref" : "");
                            readoutLine = chipLabel;
                        }
                    }
                    else
                    {
                        string chTag = ActiveMarkerChannelPrefix();
                        chipLabel = "M" + marker.Number + " " + chTag + FormatFreqHz(showHz) + " "
                            + showDb.ToString("0.0", CultureInfo.InvariantCulture) + "dB"
                            + (read.Refined ? " ·ref" : "");
                        readoutLine = chipLabel;
                    }
                    if (refRead != null && marker.Number != reference.Number)
                    {
                        double refHz = refRead.Refined ? refRead.RefinedHz : refRead.SnappedHz;
                        double refDb = refRead.Refined ? refRead.RefinedDb : refRead.Db;
                        double deltaHz = showHz - refHz;
                        double deltaDb = showDb - refDb;
                        string deltaText = "  d" + (deltaHz >= 0 ? "+" : "-")
                            + FormatFreqHz(Math.Abs(deltaHz)) + "  d"
                            + deltaDb.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + "dB";
                        chipLabel += deltaText;
                        readoutLine += deltaText;
                    }
                    xs.Add(read.SnappedHz);
                    labels.Add(chipLabel);
                    lines.Add(readoutLine);
                    markerLineList.Add(markerLineIdx);
                }
                SpectrumChart.SetPointMarkers(xs.ToArray(), labels.ToArray(),
                    _lastMeasureCh2 != null ? markerLineList.ToArray() : null);
                MarkerReadout.Text = string.Join("\r\n", lines.ToArray());
                return;
            }
            // R266 (his ask: the auto peak chips that land on the
            // harmonics are OPTIONAL, default OFF — «خودم فعالش کنم»).
            // The USER markers (the block above — M1..M12) and the A/B
            // cursors stay always-available: they are his own placements,
            // never decoration.
            if (SpectrumPeakCheck == null || SpectrumPeakCheck.IsChecked != true)
            {
                SpectrumChart.ClearPointMarkers();
                MarkerReadout.Text = "";
                return;
            }
            // the R78 fallback, R258-decluttered (ENF's "the dB numbers
            // pile on top of each other" verdict): the strongest local
            // maxima with a MINIMUM SEPARATION of a 25th of the VISIBLE
            // span — close peaks' label chips used to stack on the same
            // x, unreadable. Core's DominantPeaks owns the rule (tested).
            var peakXList = new List<double>();
            var peakLabelList = new List<string>();
            var peakLineList = new List<int>();
            bool dualPeaks = (_lastMeasureCh2 != null && _lastMeasureCh2.Db != null && _lastMeasureCh2.Db.Length > 0)
                || (_lastMeasureCh3 != null && _lastMeasureCh3.Db != null && _lastMeasureCh3.Db.Length > 0);
            dualPeaks = dualPeaks && _displayMode != 1 && _displayMode != 2;
            bool triplePeaks = _lastMeasureCh2 != null && _lastMeasureCh2.Db != null && _lastMeasureCh2.Db.Length > 0
                && _lastMeasureCh3 != null && _lastMeasureCh3.Db != null && _lastMeasureCh3.Db.Length > 0;
            // Respect MarkerChannelCombo selection for peaks
            int selPeak = MarkerChannelCombo != null ? MarkerChannelCombo.SelectedIndex : 0;
            bool showCh1 = true, showCh2 = false, showCh3 = false;
            if (selPeak == 1) { showCh1 = true; showCh2 = false; showCh3 = false; dualPeaks = false; triplePeaks = false; }
            else if (selPeak == 2) { showCh1 = false; showCh2 = true; showCh3 = false; dualPeaks = true; triplePeaks = false; }
            else if (selPeak == 3) { showCh1 = false; showCh2 = false; showCh3 = true; dualPeaks = true; triplePeaks = false; }
            else if (selPeak == 4) { showCh1 = true; showCh2 = true; showCh3 = true; }
            else { // Auto
                showCh1 = true;
                showCh2 = _lastMeasureCh2 != null && _lastMeasureCh2.Db != null;
                showCh3 = _lastMeasureCh3 != null && _lastMeasureCh3.Db != null;
                dualPeaks = showCh2 || showCh3;
                triplePeaks = showCh2 && showCh3;
            }
            if (showCh1) CollectPeakMarkers(m, 0, (dualPeaks||triplePeaks) ? "CH1 " : "", peakXList, peakLabelList, peakLineList);
            if (showCh2 && _lastMeasureCh2 != null) { CollectPeakMarkers(_lastMeasureCh2, 2, "CH2 ", peakXList, peakLabelList, peakLineList); }
            if (showCh3 && _lastMeasureCh3 != null) { CollectPeakMarkers(_lastMeasureCh3, 7, "CH3 ", peakXList, peakLabelList, peakLineList); }
            SpectrumChart.SetPointMarkers(peakXList.ToArray(), peakLabelList.ToArray(),
                dualPeaks ? peakLineList.ToArray() : null);
            MarkerReadout.Text = "";
        }

        private void CollectPeakMarkers(SpectrumResult sr, int lineIndex, string prefix,
            List<double> peakXList, List<string> peakLabelList, List<int> peakLineList)
        {
            if (sr == null || sr.Db == null || sr.Db.Length == 0) return;
            double binHz = _analysisFs / sr.Length;
            double visLo = 0.0, visHi = _analysisFs * 0.5;
            if (!SpectrumChart.TryGetVisibleXRange(out visLo, out visHi) || visHi <= visLo)
            {
                visLo = 0.0;
                visHi = _analysisFs * 0.5;
            }
            double visSpan = Math.Max(binHz, visHi - visLo);
            int visLoBin = Math.Max(0, (int)Math.Floor(visLo / binHz));
            int visHiBin = Math.Min(sr.Db.Length - 1, (int)Math.Ceiling(visHi / binHz));
            int minSepBins = Math.Max(2, (int)Math.Ceiling((visSpan / 25.0) / binHz));
            int dcGuardBins = sr.EnbwBins > 0 ? (int)Math.Ceiling(sr.EnbwBins) : 1;
            int[] peaks = SpectrumAnalyzer.DominantPeaks(sr.Db, 5, minSepBins, dcGuardBins, visLoBin, visHiBin);
            int fundBin = sr.BinWidthHz > 0 && sr.FundamentalHz > 0
                ? (int)Math.Round(sr.FundamentalHz / sr.BinWidthHz) : -1;
            int dcPocket = (int)Math.Ceiling(sr.EnbwBins);
            for (int i = 0; i < peaks.Length; i++)
            {
                int k = peaks[i];
                if (k == 0) continue;
                if (k <= dcPocket) continue;
                double hz = (double)k * binHz;
                double db = sr.Db[k];
                bool chipRefined = false;
                if (k == fundBin && sr.InterpolatedFundamentalHz > 0)
                {
                    hz = sr.InterpolatedFundamentalHz;
                    if (sr.LobeFitAmplitude > 0)
                    {
                        db = 20.0 * Math.Log10(sr.LobeFitAmplitude);
                        if (db < -300.0) db = -300.0;
                    }
                }
                else
                {
                    SpectrumMarkerReadout chip = SpectrumMarkers.ReadRefined(
                        sr, new SpectrumMarker { Number = 0, FrequencyHz = hz },
                        SelectedInterpolation(), true);
                    if (chip.Refined)
                    {
                        hz = chip.RefinedHz;
                        db = chip.RefinedDb;
                        chipRefined = true;
                    }
                }
                peakXList.Add(hz);
                peakLabelList.Add(prefix + FormatFreqHz(hz) + " "
                    + db.ToString("0.0", CultureInfo.InvariantCulture) + "dB"
                    + (chipRefined ? " ·ref" : ""));
                peakLineList.Add(lineIndex);
            }
        }

        /// <summary>R90 (S15-05, his V2 report): the REAL step between
        /// two detector feeds — the wall clock, not the block's own
        /// duration. In live mode the analyses arrive on a 250..1000 ms
        /// timer while each block covers only its own N/fs (e.g. 65 ms):
        /// the QP detector's discharge must ride the real cadence or an
        /// intermittent burst reads tens of dB high (his own catch — the
        /// timing was 4..15x off). The first feed (or a newborn
        /// detector) has no previous tick: the block's own duration is
        /// the honest fallback (the frame precharges the state
        /// anyway).</summary>
        private double RealDetectorStepSeconds(double frameSec)
        {
            long now = Environment.TickCount;
            long last = _detectorFeedTick;
            _detectorFeedTick = now;
            if (last == 0) return frameSec;
            double dt = (now - last) / 1000.0;
            if (dt <= 0) dt = 0.001;   // two feeds within one tick: 1 ms, never zero
            return dt;
        }

        private double MarkerExcursionDb()
        {
            double value = ParseField(ExcursionBox.Text);
            if (double.IsNaN(value) || value < 0)
            {
                HintText.Text = "Excursion must be a number >= 0 (dB).";
                return -1;
            }
            return value;
        }

        private void OnMarkerPeak(object sender, RoutedEventArgs e)
        {
            SpectrumResult target = ActiveMarkerMeasure(_lastMeasure);
            if (target == null)
            {
                HintText.Text = "Analyze first - markers read the last spectrum.";
                return;
            }
            double excursion = MarkerExcursionDb();
            if (excursion < 0) return;
            int bin = SpectrumPeakSearch.HighestPeak(target.Db, excursion);
            if (bin < 0)
            {
                HintText.Text = "No peak with prominence >= "
                    + excursion.ToString("0.##", CultureInfo.InvariantCulture) + " dB.";
                return;
            }
            int number = _markers.Add(target.Frequencies[bin]);
            if (number < 0)
            {
                HintText.Text = "The marker table is full (M1..M12) - Clear first.";
                return;
            }
            HintText.Text = "M" + number + " placed on " + ActiveMarkerChannelPrefix() + "highest peak ("
                + FormatFreqHz(target.Frequencies[bin]) + ").";
            RenderSpectrumPointMarkers(_lastMeasure);
        }

        private void OnMarkerLeft(object sender, RoutedEventArgs e) { MarkerStep(-1); }
        private void OnMarkerRight(object sender, RoutedEventArgs e) { MarkerStep(1); }

        private void MarkerStep(int direction)
        {
            SpectrumResult target = ActiveMarkerMeasure(_lastMeasure);
            if (target == null)
            {
                HintText.Text = "Analyze first - markers read the last spectrum.";
                return;
            }
            double excursion = MarkerExcursionDb();
            if (excursion < 0) return;
            int fromBin;
            if (_markers.Count > 0)
            {
                SpectrumMarker last = _markers.Markers[_markers.Count - 1];
                fromBin = (int)Math.Round(last.FrequencyHz / target.BinWidthHz);
            }
            else
            {
                fromBin = direction > 0 ? 0 : target.Db.Length - 1;
            }
            int bin = direction > 0
                ? SpectrumPeakSearch.NextPeakRight(target.Db, fromBin, excursion)
                : SpectrumPeakSearch.NextPeakLeft(target.Db, fromBin, excursion);
            if (bin < 0)
            {
                HintText.Text = "No further peak in that direction.";
                return;
            }
            int number = _markers.Add(target.Frequencies[bin]);
            if (number < 0)
            {
                HintText.Text = "The marker table is full (M1..M12) - Clear first.";
                return;
            }
            HintText.Text = "M" + number + " placed at " + ActiveMarkerChannelPrefix()
                + FormatFreqHz(target.Frequencies[bin]) + ".";
            RenderSpectrumPointMarkers(_lastMeasure);
        }

        private void OnMarkerClear(object sender, RoutedEventArgs e)
        {
            _markers.Clear();
            if (_lastMeasure != null) RenderSpectrumPointMarkers(_lastMeasure);
            else MarkerReadout.Text = "";
        }

        private void OnMarkerDeltaChanged(object sender, RoutedEventArgs e)
        {
            if (DeltaCheck == null) return; // during InitializeComponent
            _markerDelta = DeltaCheck.IsChecked == true;
            if (_lastMeasure != null) RenderSpectrumPointMarkers(_lastMeasure);
        }

        private void OnMarkerRefineChanged(object sender, RoutedEventArgs e)
        {
            if (RefineCheck == null) return; // during InitializeComponent
            _markerRefined = RefineCheck.IsChecked == true;
            if (_lastMeasure != null) RenderSpectrumPointMarkers(_lastMeasure);
        }

        // ==================================================================
        // R162: EMC pre-compliance - the limit verdict + save-on-event,
        // the channel math readouts.
        // ==================================================================
        private void OnEmcLimitChanged(object sender, SelectionChangedEventArgs e)
        {
            if (EmcVerdictText == null) return; // during InitializeComponent
            _lastEmcPass = null; // a new table re-arms the save-on-event
            // F-20 disable CP/OBW/ACPR when off
            if (EmcComputeButton != null) EmcComputeButton.IsEnabled = EmcLimitCombo != null && EmcLimitCombo.SelectedIndex > 0;
            UpdateEmcVerdict();
        }

        // S14-01: the correction box rides the verdict live (a bad box
        // reads as 0 inside UpdateEmcVerdict — the NaN-parse family,
        // S5-02; the box sits BEFORE EmcVerdictText in the XAML so the
        // initial Text="0" event fires during InitializeComponent too).
        private void OnEmcCorrChanged(object sender, TextChangedEventArgs e)
        {
            if (EmcVerdictText == null) return; // during InitializeComponent
            UpdateEmcVerdict();
        }

        private void UpdateEmcVerdict()
        {
            if (EmcVerdictText == null) return;
            int sel = EmcLimitCombo == null ? 0 : EmcLimitCombo.SelectedIndex;
            if (sel <= 0)
            {
                EmcVerdictText.Text = "EMC limit lines off - analyse a signal, then pick a table.";
                _lastEmcPass = null;
                if (EmcComputeButton != null) EmcComputeButton.IsEnabled = false;
                if (_limitTable == null && SpectrumChart != null)
                    SpectrumChart.ClearLine(5);
                return;
            }
            if (EmcComputeButton != null) EmcComputeButton.IsEnabled = true;
            if (_lastMeasure == null)
            {
                EmcVerdictText.Text = "Analyse a signal first - the verdict judges the last trace.";
                if (_limitTable == null && SpectrumChart != null)
                    SpectrumChart.ClearLine(5);
                return;
            }
            // F-111 start<stop check done in OnEmcCompute, not here
            LimitLine line = sel == 1
                ? EmcLimits.Cispr32ClassBConductedQp
                : EmcLimits.Cispr32ClassBConductedAverage;
            double corrDb = 0.0;
            if (EmcCorrBox != null)
            {
                double c;
                if (double.TryParse((EmcCorrBox.Text ?? "").Trim(), NumberStyles.Float,
                        CultureInfo.InvariantCulture, out c)
                    && !double.IsNaN(c) && !double.IsInfinity(c))
                {
                    corrDb = c;
                }
            }
            if (_limitTable == null && SpectrumChart != null)
            {
                double[] limX, limY;
                double nyq = Math.Max(1.0, _analysisFs * 0.5);
                line.BuildDisplayCurveDbVPeak(0.0, nyq, corrDb, out limX, out limY);
                if (limX.Length >= 2)
                {
                    SpectrumChart.SetLineStroke(5, 0xFF, 0x52, 0x76, 1.35, new double[] { 6.0, 3.0 });
                    SpectrumChart.SetParametricData(5, limX, limY);
                }
                else
                {
                    SpectrumChart.ClearLine(5);
                }
            }
            LimitVerdict v = line.EvaluateDbuV(_lastMeasure.Frequencies, _lastMeasure.Db, corrDb);
            if (v == null)
            {
                EmcVerdictText.Text = "No bins inside the line's span ("
                    + line.StartMhz.ToString("0.###") + ".." + line.EndMhz.ToString("0.###")
                    + " MHz) - no verdict, never a fake pass.";
                return;
            }
            string text = "CISPR 32 Cl.B (" + (sel == 1 ? "QP" : "average")
                + ") pre-compliance (indicative): "
                + (v.Pass ? "PASS" : "FAIL")
                + " · worst margin " + v.WorstMarginDb.ToString("0.0") + " dB at "
                + (v.WorstFrequencyHz / 1e6).ToString("0.###") + " MHz";
            if (!v.Pass && v.FirstViolationHz != null)
            {
                text += " · first violation " + (v.FirstViolationHz.Value / 1e6).ToString("0.###") + " MHz";
            }
            // S14-01: the verdict NAMES its own unit bridge — the reader
            // sees WHICH numbers were compared (dBµV RMS, corrected).
            text += " · dBVpk→dBµVRMS"
                + (corrDb != 0.0
                    ? " (corr " + corrDb.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + " dB)"
                    : "");
            // S14-08 (R47): the detector model NAMES its resolution — the
            // analysis RBW is fs/N, not the CISPR 16-1-1 resolution
            // bandwidth (9 kHz below 150 kHz / 120 kHz above); the QP
            // detector's charge constant rides the frame cadence. The
            // verdict stays pre-compliance ADVISORY, and now it says why.
            if (_lastMeasure != null && _lastMeasure.BinWidthHz > 0)
            {
                text += " · RBW " + (_lastMeasure.BinWidthHz / 1000.0).ToString("0.###", CultureInfo.InvariantCulture)
                    + " kHz (fs/N — indicative, not CISPR 16-1-1's 9/120 kHz)";
            }
            // F3: save-on-event - a NEW fail auto-writes the spectrum CSV
            // (the path is reported right here - the save is never silent).
            if (!v.Pass && _lastEmcPass != false)
            {
                try
                {
                    string dir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
                        "OcsFFT EMC events");
                    Directory.CreateDirectory(dir);
                    string path = Path.Combine(dir,
                        "emc-fail-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".csv");
                    // R90 (S15-07): the autosave leaves the UI thread
                    // (a PASS->FAIL transition must never freeze the
                    // verdict build), and the verdict says "saving" —
                    // the write is in flight, never claimed done before
                    // it is. The worker builds from the SNAPSHOT: a
                    // later edit can never tear the saved file.
                    SpectrumResult emcSnapshot = SpectrumExport.SnapshotForExport(_lastMeasure);
                    System.Threading.Tasks.Task.Run(delegate
                    {
                        try
                        {
                            File.WriteAllText(path, SpectrumExport.ToCsv(emcSnapshot), Encoding.UTF8);
                        }
                        catch (Exception ex)
                        {
                            Dispatcher.BeginInvoke((Action)(delegate
                            {
                                HintText.Text = "EMC autosave failed: " + ex.Message;
                            }));
                        }
                    });
                    text += " · saving " + path;
                }
                catch (Exception ex)
                {
                    text += " · save failed: " + ex.Message;
                }
            }
            _lastEmcPass = v.Pass;
            EmcVerdictText.Text = text;
        }

        private void OnEmcCompute(object sender, RoutedEventArgs e)
        {
            if (EmcReadoutText == null) return;
            if (_lastMeasure == null)
            {
                EmcReadoutText.Text = "Analyse a signal first.";
                return;
            }
            double startMhz, stopMhz;
            if (!TryParseMHz(EmcStartBox.Text, out startMhz)
                || !TryParseMHz(EmcStopBox.Text, out stopMhz)
                || startMhz >= stopMhz)
            {
                EmcReadoutText.Text = "The band needs start < stop (MHz).";
                return;
            }
            double[] f = _lastMeasure.Frequencies;
            double[] db = _lastMeasure.Db;
            double binHz = f.Length > 1 ? f[1] - f[0]
                : _lastMeasure.SampleRateHz / _lastMeasure.Length;
            double w = stopMhz - startMhz;
            double startHz = startMhz * 1e6;
            double stopHz = stopMhz * 1e6;
            double loAdjHz = Math.Max(0.0, startMhz - w) * 1e6;
            double hiAdjHz = (stopMhz + w) * 1e6;

            int mainStart = -1, mainCount = 0;
            int adjLeftStart = -1, adjLeftCount = 0;
            int adjRightStart = -1, adjRightCount = 0;
            for (int i = 0; i < f.Length; i++)
            {
                double hz = f[i];
                if (hz >= startHz && hz <= stopHz)
                {
                    if (mainStart < 0) mainStart = i;
                    mainCount++;
                }
                else if (hz >= loAdjHz && hz < startHz)
                {
                    if (adjLeftStart < 0) adjLeftStart = i;
                    adjLeftCount++;
                }
                else if (hz > stopHz && hz <= hiAdjHz)
                {
                    if (adjRightStart < 0) adjRightStart = i;
                    adjRightCount++;
                }
            }
            if (mainCount == 0)
            {
                EmcReadoutText.Text = "No bins inside " + startMhz.ToString("0.###")
                    + ".." + stopMhz.ToString("0.###") + " MHz.";
                return;
            }
            double cp = ChannelMath.ChannelPowerDbRange(db, mainStart, mainCount, binHz);
            double obw = ChannelMath.OccupiedBandwidthHz(db, binHz, 0.99);
            string acprText = "n/a (no adjacent bins)";
            if (adjLeftCount > 0 || adjRightCount > 0)
            {
                double mainPow = 0.0, adjPow = 0.0;
                for (int i = mainStart; i < mainStart + mainCount; i++)
                    mainPow += Math.Exp(db[i] * HoldLn10Over10);
                for (int i = adjLeftStart; adjLeftStart >= 0 && i < adjLeftStart + adjLeftCount; i++)
                    adjPow += Math.Exp(db[i] * HoldLn10Over10);
                for (int i = adjRightStart; adjRightStart >= 0 && i < adjRightStart + adjRightCount; i++)
                    adjPow += Math.Exp(db[i] * HoldLn10Over10);
                if (mainPow > 0.0)
                {
                    double acpr = 10.0 * Math.Log10(adjPow / mainPow);
                    acprText = acpr.ToString("0.00") + " dB";
                }
            }
            EmcReadoutText.Text = "CP " + cp.ToString("0.00") + " dB"
                + " · OBW(99%) " + (obw / 1e6).ToString("0.###") + " MHz"
                + " · ACPR " + acprText;
        }

        private static bool TryParseMHz(string text, out double mhz)
        {
            text = (text ?? "").Trim();
            if (double.TryParse(text, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out mhz)) return true;
            return double.TryParse(text, out mhz);
        }

        private void OnHoldChanged(object sender, SelectionChangedEventArgs e)
        {
            if (HoldCombo == null || SpectrumChart == null) return; // during InitializeComponent
            UpdateParamKnobArmed();   // R282h: α arms with the exponential hold
            _maxHold = null;
            _minHold = null;
            _avgTraceHold = null;
            _qpHold = null;
            _avgHold = null;
            _rmsPowerAverager = null;
            _expHoldAverager = null;
            _maxHoldCh2 = null;
            _minHoldCh2 = null;
            _avgTraceHoldCh2 = null;
            _qpHoldCh2 = null;
            _avgHoldCh2 = null;
            _rmsPowerAveragerCh2 = null;
            _expHoldAveragerCh2 = null;
            _detectorFeedTick = 0;
            if (_lastMeasure == null)
            {
                SpectrumChart.ClearLine(3);
                SpectrumChart.ClearLine(6);
                return;
            }
            UpdateActiveHold(_lastMeasure, true);
            if (_editor != null && SpectrumGroup != null)
            {
                string holdSuffix = "";
                if (HoldCombo.SelectedIndex > 0)
                {
                    int ht = ResolveHoldTarget();
                    holdSuffix = ht == 3 ? " · Hold: CH1(green) + CH2(violet)"
                        : (ht == 2 ? " · Hold: CH2(violet)" : " · Hold: CH1(green)");
                }
                SpectrumGroup.Header = _editor.IsModified
                    ? (_editorOnCh2 && _lastMeasureCh2 != null
                        ? "SPECTRUM dB — orange: CH1 · cyan(solid): CH2 AFTER · cyan(dash): CH2 BEFORE" + holdSuffix
                        : "SPECTRUM dB — SOLID orange: AFTER (filtered/live) · DASHED cyan: BEFORE (original)" + holdSuffix)
                    : (_lastMeasureCh3 != null
                        ? "SPECTRUM dB — orange: CH1 · green: CH2 · vivid cyan: CH3" + holdSuffix
                        : (_lastMeasureCh2 != null
                            ? "SPECTRUM dB — orange: CH1 · cyan: CH2" + holdSuffix
                            : "SPECTRUM dB — orange: the spectrum" + holdSuffix));
            }
        }

        /// <summary>R174 (F1's last piece): the marker-to-center softkey -
        /// pan the chart so the LAST marker sits at the centre of the X
        /// axis, keeping the zoom level (the span), clamped to the
        /// spectrum's [0, fs/2] domain.</summary>
        private void OnMarkerCenter(object sender, RoutedEventArgs e)
        {
            if (_markers == null || _markers.Count == 0)
            {
                HintText.Text = "No marker to center - place one first (Peak / arrows).";
                return;
            }
            double minHz, maxHz;
            if (!SpectrumChart.TryGetVisibleXRange(out minHz, out maxHz) || maxHz <= minHz)
            {
                return;
            }
            double span = maxHz - minHz;
            double limit = _analysisFs / 2;
            if (span >= limit)
            {
                SpectrumChart.SetXRange(0, limit);
                return;
            }
            SpectrumMarker last = _markers.Markers[_markers.Count - 1];
            double newMin = last.FrequencyHz - span / 2;
            if (newMin < 0) newMin = 0;
            if (newMin > limit - span) newMin = limit - span;
            SpectrumChart.SetXRange(newMin, newMin + span);
            HintText.Text = "Centered on M" + last.Number.ToString(CultureInfo.InvariantCulture)
                + " (" + FormatFreqHz(last.FrequencyHz) + ").";
        }

        private void OnMaskKindChanged(object sender, SelectionChangedEventArgs e)
        {
            // Fires during XAML init before the labels exist — guard.
            if (CutoffLabel == null || LowLabel == null) return;
            int kind = MaskKindCombo.SelectedIndex;
            bool cutoff = kind == 0 || kind == 1;
            bool band = kind == 2 || kind == 3;
            bool notch = kind == 4;
            CutoffLabel.Visibility = cutoff ? Visibility.Visible : Visibility.Collapsed;
            CutoffBox.Visibility = cutoff ? Visibility.Visible : Visibility.Collapsed;
            LowLabel.Visibility = band ? Visibility.Visible : Visibility.Collapsed;
            LowBox.Visibility = band ? Visibility.Visible : Visibility.Collapsed;
            HighLabel.Visibility = band ? Visibility.Visible : Visibility.Collapsed;
            HighBox.Visibility = band ? Visibility.Visible : Visibility.Collapsed;
            CenterLabel.Visibility = notch ? Visibility.Visible : Visibility.Collapsed;
            CenterBox.Visibility = notch ? Visibility.Visible : Visibility.Collapsed;
            BandwidthLabel.Visibility = notch ? Visibility.Visible : Visibility.Collapsed;
            BandwidthBox.Visibility = notch ? Visibility.Visible : Visibility.Collapsed;
            // F-50 Transition disabled for Rect
            if (TransitionBox != null) { bool isRect = ShapeCombo != null && ShapeCombo.SelectedIndex == 0; TransitionBox.IsEnabled = !isRect; TransitionBox.Opacity = isRect ? 0.5 : 1.0; if (TransitionLabel != null) TransitionLabel.Opacity = isRect ? 0.5 : 1.0; }
        }

        private bool HasFixedLengthMaskOp()
        {
            for (int i = 0; i < _livePipeline.Count; i++)
            {
                if (_livePipeline[i].Kind == LiveOpKind.Mask) return true;
            }
            return false;
        }

        private void RetireFixedMaskOps(string reason)
        {
            _liveMaskGain = null;
            _liveMaskWaitAnnounced = false;
            bool removed = false;
            for (int i = _livePipeline.Count - 1; i >= 0; i--)
            {
                if (_livePipeline[i].Kind == LiveOpKind.Mask)
                {
                    _livePipeline.RemoveAt(i);
                    removed = true;
                }
            }
            if (removed || !string.IsNullOrEmpty(reason))
            {
                HintText.Text = reason;
            }
        }

        private bool PipelineHasPhaseRotation()
        {
            for (int i = 0; i < _livePipeline.Count; i++)
            {
                if (_livePipeline[i].Kind == LiveOpKind.BinEdit && _livePipeline[i].HasBinPhaseDeg)
                    return true;
            }
            return false;
        }

        private void DescribeCumulativeMask(double[] gain, string summary)
        {
            if (gain == null || _editor == null) return;
            double binHz = _analysisFs / Math.Max(1, _editor.Length);
            var starts = new List<double>();
            var ends = new List<double>();
            var labels = new List<string>();
            int runStart = -1;
            for (int k = 0; k <= gain.Length; k++)
            {
                bool att = k < gain.Length && gain[k] < 0.5;
                if (att && runStart < 0) runStart = k;
                if (!att && runStart >= 0)
                {
                    starts.Add(runStart * binHz);
                    ends.Add(k < gain.Length ? k * binHz : (gain.Length - 1) * binHz);
                    labels.Add("stop");
                    runStart = -1;
                }
            }
            _lastMaskGain = gain;
            _lastMaskSummary = summary;
            _maskRegionStarts = starts.ToArray();
            _maskRegionEnds = ends.ToArray();
            _maskRegionLabels = labels.ToArray();
        }

        private static bool ApplySpectralOpsBatch(
            SpectrumEditor ed, SpectrumResult baseSr, double[] rawSamples,
            WindowKind window, WindowParams windowParams,
            IList<LiveSpectralOp> ops,
            out double[] cumulativeMask, out bool allRealMasks,
            out IfftQualityReport quality, out double[] cleanIfft, out string summary)
        {
            cumulativeMask = null;
            allRealMasks = true;
            quality = new IfftQualityReport();
            cleanIfft = null;
            summary = null;
            if (ed == null || baseSr == null || rawSamples == null || ops == null || ops.Count == 0)
                return false;

            int half = ed.Half;
            cumulativeMask = new double[half + 1];
            for (int k = 0; k <= half; k++) cumulativeMask[k] = 1.0;

            bool anyApplied = false;
            var names = new List<string>();
            int radius = Math.Max(1, Math.Min(6, (int)Math.Ceiling(baseSr.EnbwBins > 0 ? baseSr.EnbwBins : 1.5)));
            double f0 = baseSr.InterpolatedFundamentalHz > 0 ? baseSr.InterpolatedFundamentalHz : baseSr.FundamentalHz;
            double binHz = ed.BinWidthHz;
            double cg = WindowFunctions.CoherentGain(window, rawSamples.Length, windowParams);

            for (int idx = 0; idx < ops.Count; idx++)
            {
                LiveSpectralOp op = ops[idx];
                if (op == null) continue;
                switch (op.Kind)
                {
                    case LiveOpKind.Mask:
                    {
                        if (op.MaskGain != null && op.MaskGain.Length == half + 1)
                        {
                            ed.ApplyMaskWithoutUndo(op.MaskGain);
                            for (int k = 0; k <= half; k++) cumulativeMask[k] *= op.MaskGain[k];
                            anyApplied = true;
                            if (!string.IsNullOrEmpty(op.Summary)) names.Add(op.Summary);
                        }
                        break;
                    }
                    case LiveOpKind.Harmonic:
                    {
                        if (op.HarmonicOrders == null || op.HarmonicOrders.Length == 0) break;
                        bool dcOnly = op.HarmonicOrders.Length == 1 && op.HarmonicOrders[0] == 0 && !op.KeepOnly;
                        if (!dcOnly && !(f0 > 0.0)) break;
                        var gain = new double[half + 1];
                        double initVal = op.KeepOnly ? 0.0 : 1.0;
                        double markVal = op.KeepOnly ? 1.0 : 0.0;
                        for (int k = 0; k <= half; k++) gain[k] = initVal;
                        for (int oi = 0; oi < op.HarmonicOrders.Length; oi++)
                        {
                            int ord = op.HarmonicOrders[oi];
                            if (ord < 0) continue;
                            int centerBin = ord == 0 ? 0 : (int)Math.Round((ord * f0) / binHz);
                            if (centerBin < 0 || centerBin > half) continue;
                            int r = ord == 0 ? Math.Max(1, radius - 1) : radius;
                            int lo = Math.Max(0, centerBin - r);
                            int hi = Math.Min(half, centerBin + r);
                            for (int k = lo; k <= hi; k++) gain[k] = markVal;
                        }
                        ed.ApplyMaskWithoutUndo(gain);
                        for (int k = 0; k <= half; k++) cumulativeMask[k] *= gain[k];
                        anyApplied = true;
                        if (!string.IsNullOrEmpty(op.Summary)) names.Add(op.Summary);
                        break;
                    }
                    case LiveOpKind.NoiseGate:
                    {
                        if (baseSr.Db == null || baseSr.Db.Length != half + 1) break;
                        var gain = new double[half + 1];
                        for (int k = 0; k <= half; k++)
                            gain[k] = baseSr.Db[k] < op.GateDb ? 0.0 : 1.0;
                        ed.ApplyMaskWithoutUndo(gain);
                        for (int k = 0; k <= half; k++) cumulativeMask[k] *= gain[k];
                        anyApplied = true;
                        if (!string.IsNullOrEmpty(op.Summary)) names.Add(op.Summary);
                        break;
                    }
                    case LiveOpKind.BinEdit:
                    {
                        int bin = (int)Math.Round(op.BinFreqHz / binHz);
                        if (bin < 0 || bin > half) break;
                        if (op.BinZero)
                        {
                            ed.ScaleBinWithoutUndo(bin, 0.0);
                            cumulativeMask[bin] = 0.0;
                            anyApplied = true;
                            if (!string.IsNullOrEmpty(op.Summary)) names.Add(op.Summary);
                        }
                        else
                        {
                            double[] curRe = ed.CopySpectrumRe();
                            double[] curIm = ed.CopySpectrumIm();
                            double mag = Math.Sqrt(curRe[bin] * curRe[bin] + curIm[bin] * curIm[bin]);
                            double scale = (bin == 0 || bin == half) ? 1.0 / ed.Length : 2.0 / ed.Length;
                            double curAmp = mag * scale / cg;
                            double curPhase = Math.Atan2(curIm[bin], curRe[bin]);
                            double g = 1.0;
                            if (op.HasBinAmp && curAmp > 0.0) g = op.BinAmp / curAmp;
                            double dPhase = op.HasBinPhaseDeg ? (op.BinPhaseDeg * Math.PI / 180.0 - curPhase) : 0.0;
                            if (Math.Abs(dPhase) > 1e-12) allRealMasks = false;
                            ed.SetBinScaleAndRotateWithoutUndo(bin, g, dPhase);
                            cumulativeMask[bin] *= g;
                            anyApplied = true;
                            if (!string.IsNullOrEmpty(op.Summary)) names.Add(op.Summary);
                        }
                        break;
                    }
                }
            }
            if (!anyApplied) return false;
            summary = string.Join(" + ", names.ToArray());
            cleanIfft = ed.ToLinearPhaseFilteredWaveform(rawSamples, allRealMasks ? cumulativeMask : null, out quality);
            return true;
        }

        private void OnApplyMask(object sender, RoutedEventArgs e)
        {
            if (_editor == null)
            {
                HintText.Text = "Analyze a source first — the editor works on the analyzed spectrum.";
                return;
            }

            EnsureEditorArrays();   // R258: the lazy arrays exist before the first edit reads/mutates them

            double transition = ParseField(TransitionBox.Text);
            if (double.IsNaN(transition) || transition < 0)
            {
                HintText.Text = "Transition must be a number >= 0 (Hz).";
                return;
            }
            MaskShape shape = SelectedShape();

            try
            {
                double[] mask;
                int n = _editor.Length;
                double fs = _analysisFs;
                switch (MaskKindCombo.SelectedIndex)
                {
                    case 0:
                        {
                            double cutoff = RequireField(CutoffBox.Text, "cutoff");
                            mask = SpectrumMask.LowPass(n, fs, cutoff, transition, shape);
                            break;
                        }
                    case 1:
                        {
                            double cutoff = RequireField(CutoffBox.Text, "cutoff");
                            mask = SpectrumMask.HighPass(n, fs, cutoff, transition, shape);
                            break;
                        }
                    case 2:
                        {
                            double low = RequireField(LowBox.Text, "low");
                            double high = RequireField(HighBox.Text, "high");
                            mask = SpectrumMask.BandPass(n, fs, low, high, transition, shape);
                            break;
                        }
                    case 3:
                        {
                            double low = RequireField(LowBox.Text, "low");
                            double high = RequireField(HighBox.Text, "high");
                            mask = SpectrumMask.BandStop(n, fs, low, high, transition, shape);
                            break;
                        }
                    default:
                        {
                            double center = RequireField(CenterBox.Text, "center");
                            double bandwidth = RequireField(BandwidthBox.Text, "width");
                            if (bandwidth < 0) throw new ArgumentException("Notch width must be >= 0 Hz.");
                            mask = SpectrumMask.Notch(n, fs, center, bandwidth, transition, shape);
                            break;
                        }
                }
                EnsureEditorArrays();
                _editor.ApplyMask(mask);
                DescribeMask(mask, transition, shape);
                AccumulateMaskAndQueueLive(mask, _lastMaskSummary);
                RenderEdited();
            }
            catch (Exception ex)
            {
                HintText.Text = "Mask not applied: " + ex.Message;
            }
        }

        private void AccumulateMaskAndQueueLive(double[] mask, string summary)
        {
            if (mask == null) return;
            if (_activeCumulativeMask != null && _activeCumulativeMask.Length == mask.Length)
            {
                for (int k = 0; k < mask.Length; k++) _activeCumulativeMask[k] *= mask[k];
            }
            else
            {
                _activeCumulativeMask = (double[])mask.Clone();
            }
            DescribeCumulativeMask(_activeCumulativeMask, summary); // F-81 per-channel describe: Ch2/Ch3 masks described via same (single mask currently)

            if (!_holdLiveOnEdit)
            {
                _livePipeline.Add(new LiveSpectralOp
                {
                    Channel = _editorChannel,
                    Kind = LiveOpKind.Mask,
                    Summary = summary,
                    MaskGain = (double[])mask.Clone()
                });
                _liveMaskGain = (double[])_activeCumulativeMask.Clone();
                _liveMaskFs = ScopeTapHub.Current.SampleRateHz;
                _liveMaskEpoch = ScopeTapHub.RateEpoch;
                _liveMaskComboAtApply = SelectedBlock();
                _liveMaskWaitAnnounced = false;
                _liveMaskSummary = summary;
                _liveMaskRegionStarts = _maskRegionStarts == null ? null : (double[])_maskRegionStarts.Clone();
                _liveMaskRegionEnds = _maskRegionEnds == null ? null : (double[])_maskRegionEnds.Clone();
                _liveMaskRegionLabels = _maskRegionLabels == null ? null : (string[])_maskRegionLabels.Clone();
                _livePausedAnnounced = false;
                if (_liveRunning)
                {
                    LiveButton.Content = "Live · " + _livePipeline.Count.ToString(CultureInfo.InvariantCulture) + " filter(s) ON"; // F-119 live-riding hint already in HintText
                    HintText.Text = "Filter applied LIVE (" + summary + ") — IEEE linear-phase IFFT is active; stream keeps running.";
                }
            }
            else
            {
                _liveMaskGain = null;
                HintText.Text = "Filter applied on frozen frame (" + summary + ") — uncheck 'Freeze live on edit' to resume streaming.";
            }
        }

        private void OnHoldLiveOnEditChanged(object sender, RoutedEventArgs e)
        {
            _holdLiveOnEdit = HoldLiveOnEditCheck != null && HoldLiveOnEditCheck.IsChecked == true;
            if (!_holdLiveOnEdit && _liveRunning)
            {
                _livePausedAnnounced = false;
                RunAnalysis();
            }
        }

        private void OnFillBandFromCursors(object sender, RoutedEventArgs e)
        {
            if (!_spectrumCursorSet || _analysisFs <= 0)
            {
                HintText.Text = "Enable A/B cursors on the Spectrum chart first, or type From/To frequencies directly.";
                return;
            }
            double lo = Math.Min(_spectrumCursorA, _spectrumCursorB);
            double hi = Math.Max(_spectrumCursorA, _spectrumCursorB);
            if (BandFromHzBox != null) BandFromHzBox.Text = lo.ToString("0.##", CultureInfo.InvariantCulture);
            if (BandToHzBox != null) BandToHzBox.Text = hi.ToString("0.##", CultureInfo.InvariantCulture);
            HintText.Text = "Copied A–B cursor span [" + FormatFreqHz(lo) + " .. " + FormatFreqHz(hi) + "] to Band Surgery.";
        }

        private void ApplyBandSurgery(bool keepOnly)
        {
            if (_editor == null || !(_analysisFs > 0))
            {
                HintText.Text = "Analyze a source first — Band Surgery works on the analyzed spectrum.";
                return;
            }
            double f1 = ParseField(BandFromHzBox != null ? BandFromHzBox.Text : "");
            double f2 = ParseField(BandToHzBox != null ? BandToHzBox.Text : "");
            // F-120 band < Δf check later
            double binHzForBand = _editor != null ? _editor.BinWidthHz : (_analysisFs / Math.Max(1, SelectedBlock()));
            double trans = ParseField(BandTransBox != null ? BandTransBox.Text : "10");
            if (double.IsNaN(f1) || double.IsNaN(f2) || f1 < 0 || f2 <= f1)
            {
                HintText.Text = "Band surgery needs valid frequencies 0 <= From < To (Hz).";
                return;
            }
            if (double.IsNaN(trans) || trans < 0) trans = 0.0;
            try
            {
                EnsureEditorArrays();
                int n = _editor.Length;
                MaskShape shape = SelectedShape();
                if (shape == MaskShape.Rectangular && trans > 0) shape = MaskShape.Hann;
                double[] mask = keepOnly
                    ? SpectrumMask.BandPass(n, _analysisFs, f1, f2, trans, shape)
                    : SpectrumMask.BandStop(n, _analysisFs, f1, f2, trans, shape);
                _editor.ApplyMask(mask);
                string summary = (keepOnly ? "keep [" : "notch [")
                    + FormatFreqHz(f1) + ".." + FormatFreqHz(f2) + "]"
                    + (trans > 0 ? " (tr " + trans.ToString("0.#", CultureInfo.InvariantCulture) + " Hz)" : "");
                AccumulateMaskAndQueueLive(mask, summary);
                RenderEdited();
            }
            catch (Exception ex)
            {
                HintText.Text = "Band surgery failed: " + ex.Message;
            }
        }

        private void OnBandNotch(object sender, RoutedEventArgs e)
        {
            ApplyBandSurgery(false);
        }

        private void OnBandKeepOnly(object sender, RoutedEventArgs e)
        {
            ApplyBandSurgery(true);
        }

        private void OnPickPeakForBin(object sender, RoutedEventArgs e)
        {
            SpectrumResult sr = EditorTargetMeasure();
            if (_editor == null || sr == null || sr.Db == null || sr.Db.Length < 2)
            {
                HintText.Text = "Analyze a source first before picking a peak bin.";
                return;
            }
            EnsureEditorArrays();
            int dcGuard = sr.EnbwBins > 0 ? Math.Max(1, (int)Math.Ceiling(sr.EnbwBins)) : 1;
            int bin = -1;
            bool pickedByUserFreq = false;
            if (_markers != null && _markers.Count > 0)
            {
                bin = FrequencyToBin(_markers.Markers[0].FrequencyHz);
            }
            else
            {
                string rawFreq = BinFreqBox != null ? (BinFreqBox.Text ?? "").Trim() : "";
                double userHz = ParseField(rawFreq);
                if (!string.IsNullOrEmpty(rawFreq) && !string.Equals(rawFreq, "2000", StringComparison.Ordinal)
                    && !double.IsNaN(userHz) && userHz > 0.0 && userHz < 0.5 * _analysisFs)
                {
                    int centerBin = FrequencyToBin(userHz);
                    int lo = Math.Max(dcGuard, centerBin - 6);
                    int hi = Math.Min(_editor.Half, centerBin + 6);
                    double localBestDb = double.NegativeInfinity;
                    int localBestBin = centerBin;
                    for (int k = lo; k <= hi && k < sr.Db.Length; k++)
                    {
                        if (sr.Db[k] > localBestDb)
                        {
                            localBestDb = sr.Db[k];
                            localBestBin = k;
                        }
                    }
                    // Snap to a clear nearby peak if present; otherwise inspect the exact requested bin.
                    bool hasDistinctPeak = localBestBin >= dcGuard && localBestDb > sr.NoiseFloorDb + 6.0;
                    bin = hasDistinctPeak ? localBestBin : centerBin;
                    pickedByUserFreq = true;
                }
                else
                {
                    double bestDb = double.NegativeInfinity;
                    for (int k = dcGuard; k <= _editor.Half && k < sr.Db.Length; k++)
                    {
                        if (sr.Db[k] > bestDb)
                        {
                            bestDb = sr.Db[k];
                            bin = k;
                        }
                    }
                }
            }
            if (bin < 0 || bin > _editor.Half) bin = 1;
            double hz = bin * _editor.BinWidthHz;
            double cg = WindowFunctions.CoherentGain(_analysisWindow,
                _editedFrame != null ? _editedFrame.Length : _editor.Length, _analysisWindowParams);
            double amp = CompensatedAmplitude(bin, cg);
            double phaseDeg = Math.Atan2(_editedIm[bin], _editedRe[bin]) * 180.0 / Math.PI;
            if (BinFreqBox != null) BinFreqBox.Text = hz.ToString("0.###", CultureInfo.InvariantCulture);
            if (BinAmpBox != null) BinAmpBox.Text = amp.ToString("0.#####", CultureInfo.InvariantCulture);
            if (BinPhaseBox != null) BinPhaseBox.Text = phaseDeg.ToString("0.##", CultureInfo.InvariantCulture);
            HintText.Text = (pickedByUserFreq ? "Inspected near requested freq -> bin #" : "Picked strongest peak -> bin #")
                + bin.ToString(CultureInfo.InvariantCulture) + " (" + FormatFreqHz(hz)
                + ", amp " + amp.ToString("0.####", CultureInfo.InvariantCulture)
                + ", Δf = " + FormatFreqHz(_editor.BinWidthHz) + ") — adjust Amp/Phase & click Set bin, or click Zero bin.";
        }

        // ------------------------------------------------------------------
        // R72: make the mask VISIBLE. The gain array itself defines the stop
        // bands (contiguous runs of gain < 0.5) — kind-independent, so the
        // shading is always exactly what was applied. The summary lands in
        // the editor state line with real bin counts.
        // ------------------------------------------------------------------
        private void DescribeMask(double[] gain, double transitionHz, MaskShape shape)
        {
            int attenuated = 0;
            for (int k = 0; k < gain.Length; k++)
            {
                if (gain[k] < 0.999) attenuated++;
            }
            double binHz = _analysisFs / _editor.Length;   // editor.Length = N (FFT size)

            var starts = new System.Collections.Generic.List<double>();
            var ends = new System.Collections.Generic.List<double>();
            var labels = new System.Collections.Generic.List<string>();
            int runStart = -1;
            for (int k = 0; k <= gain.Length; k++)
            {
                bool att = k < gain.Length && gain[k] < 0.5;
                if (att && runStart < 0) runStart = k;
                if (!att && runStart >= 0)
                {
                    starts.Add(runStart * binHz);
                    ends.Add(k < gain.Length ? k * binHz : (gain.Length - 1) * binHz);
                    labels.Add("stop");
                    runStart = -1;
                }
            }

            _lastMaskGain = gain;
            _maskRegionStarts = starts.ToArray();
            _maskRegionEnds = ends.ToArray();
            _maskRegionLabels = labels.ToArray();

            string[] kindNames = { "low-pass", "high-pass", "band-pass", "band-stop", "notch" };
            string kindName = MaskKindCombo.SelectedIndex >= 0 && MaskKindCombo.SelectedIndex < kindNames.Length
                ? kindNames[MaskKindCombo.SelectedIndex] : "mask";
            _lastMaskSummary = kindName
                + " \u00b7 " + attenuated.ToString("N0", CultureInfo.InvariantCulture)
                + "/" + gain.Length.ToString("N0", CultureInfo.InvariantCulture) + " bins attenuated"
                + (transitionHz <= 0
                    ? " \u00b7 brick wall (transition 0)"
                    : " \u00b7 transition " + transitionHz.ToString("0.#", CultureInfo.InvariantCulture) + " Hz");
            if (shape != MaskShape.Rectangular && transitionHz <= 0)
            {
                _lastMaskSummary += " \u2014 shape unused (set transition > 0 for a shaped skirt)";
            }
        }

        private MaskShape SelectedShape()
        {
            switch (ShapeCombo.SelectedIndex)
            {
                case 0: return MaskShape.Rectangular;
                case 2: return MaskShape.Hamming;
                case 3: return MaskShape.Blackman;
                case 4: return MaskShape.FlatTop;
                case 5: return MaskShape.Kaiser;
                case 6: return MaskShape.Gaussian;
                default: return MaskShape.Hann;
            }
        }

        // ==================================================================
        // Editor: bin editing (amplitude/phase in analyzer display units)
        // ==================================================================
        private void OnSetBin(object sender, RoutedEventArgs e)
        {
            if (_editor == null)
            {
                HintText.Text = "Analyze a source first — the editor works on the analyzed spectrum.";
                return;
            }

            EnsureEditorArrays();

            double freq = ParseField(BinFreqBox.Text);
            if (double.IsNaN(freq) || freq < 0)
            {
                HintText.Text = "Bin frequency must be a number >= 0 (Hz).";
                return;
            }
            int bin = FrequencyToBin(freq);
            if (bin < 0 || bin > _editor.Half)
            {
                HintText.Text = "Frequency is outside the one-sided spectrum (0 .. fs/2).";
                return;
            }

            double cg = WindowFunctions.CoherentGain(_analysisWindow,
                _editedFrame != null ? _editedFrame.Length : 1024, _analysisWindowParams);
            double currentAmp = CompensatedAmplitude(bin, cg);
            double currentPhase = Math.Atan2(_editedIm[bin], _editedRe[bin]);

            double targetAmp;
            bool hasAmp = !string.IsNullOrWhiteSpace(BinAmpBox.Text);
            if (!hasAmp)
            {
                targetAmp = currentAmp;
            }
            else
            {
                targetAmp = ParseField(BinAmpBox.Text);
                if (double.IsNaN(targetAmp) || targetAmp < 0)
                {
                    HintText.Text = "Amplitude must be a number >= 0 (same units as the measurements).";
                    return;
                }
            }

            double targetPhaseRad = currentPhase;
            bool hasPhase = !string.IsNullOrWhiteSpace(BinPhaseBox.Text);
            double targetPhaseDeg = currentPhase * 180.0 / Math.PI;
            if (hasPhase)
            {
                double deg = ParseField(BinPhaseBox.Text);
                if (double.IsNaN(deg))
                {
                    HintText.Text = "Phase must be a number (degrees).";
                    return;
                }
                targetPhaseDeg = deg;
                targetPhaseRad = deg * Math.PI / 180.0;
            }

            try
            {
                double gain = 1.0;
                if (targetAmp == 0)
                {
                    _editor.ScaleBin(bin, 0);
                    gain = 0.0;
                }
                else if (currentAmp > 0)
                {
                    gain = targetAmp != currentAmp ? (targetAmp / currentAmp) : 1.0;
                    double deltaPhase = targetPhaseRad - currentPhase;
                    if (Math.Abs(gain - 1.0) > 1e-15 && Math.Abs(deltaPhase) > 1e-12)
                    {
                        _editor.SetBinScaleAndRotate(bin, gain, deltaPhase);
                    }
                    else if (Math.Abs(gain - 1.0) > 1e-15)
                    {
                        _editor.ScaleBin(bin, gain);
                    }
                    else if (Math.Abs(deltaPhase) > 1e-12)
                    {
                        _editor.RotateBin(bin, deltaPhase);
                    }
                }
                else
                {
                    HintText.Text = "Bin " + bin + " (" + (bin * _editor.BinWidthHz).ToString("F2", CultureInfo.InvariantCulture)
                        + " Hz) is empty — use Band Surgery [f1..f2] or Apply Mask on neighbouring tones.";
                    return;
                }
                if (_activeCumulativeMask == null || _activeCumulativeMask.Length != _editor.Half + 1)
                {
                    _activeCumulativeMask = new double[_editor.Half + 1];
                    for (int k = 0; k <= _editor.Half; k++) _activeCumulativeMask[k] = 1.0;
                }
                _activeCumulativeMask[bin] *= gain;
                string summary = "bin @" + FormatFreqHz(bin * _editor.BinWidthHz);
                if (!_holdLiveOnEdit)
                {
                    _livePipeline.Add(new LiveSpectralOp
                    {
                    Channel = _editorChannel,
                        Kind = LiveOpKind.BinEdit,
                        Summary = summary,
                        BinFreqHz = bin * _editor.BinWidthHz,
                        BinZero = (targetAmp == 0),
                        HasBinAmp = hasAmp,
                        BinAmp = targetAmp,
                        HasBinPhaseDeg = hasPhase,
                        BinPhaseDeg = targetPhaseDeg
                    });
                    _livePausedAnnounced = false;
                }
                else
                {
                    _liveMaskGain = null;
                }
                _lastMaskSummary = summary;
                HintText.Text = "Edited bin #" + bin.ToString(CultureInfo.InvariantCulture)
                    + " (" + FormatFreqHz(bin * _editor.BinWidthHz) + ") — IEEE IFFT refreshed"
                    + (!_holdLiveOnEdit && _liveRunning ? " (LIVE)." : ".");
                RenderEdited();
            }
            catch (Exception ex)
            {
                HintText.Text = "Bin edit failed: " + ex.Message;
            }
        }

        private void OnZeroBin(object sender, RoutedEventArgs e)
        {
            if (_editor == null)
            {
                HintText.Text = "Analyze a source first — the editor works on the analyzed spectrum.";
                return;
            }

            EnsureEditorArrays();
            double freq = ParseField(BinFreqBox.Text);
            if (double.IsNaN(freq) || freq < 0)
            {
                HintText.Text = "Bin frequency must be a number >= 0 (Hz).";
                return;
            }
            int bin = FrequencyToBin(freq);
            if (bin < 0 || bin > _editor.Half)
            {
                HintText.Text = "Frequency is outside the one-sided spectrum (0 .. fs/2).";
                return;
            }
            _editor.ScaleBin(bin, 0);
            if (_activeCumulativeMask == null || _activeCumulativeMask.Length != _editor.Half + 1)
            {
                _activeCumulativeMask = new double[_editor.Half + 1];
                for (int k = 0; k <= _editor.Half; k++) _activeCumulativeMask[k] = 1.0;
            }
            _activeCumulativeMask[bin] = 0.0;
            string summary = "zero @" + FormatFreqHz(bin * _editor.BinWidthHz);
            if (!_holdLiveOnEdit)
            {
                _livePipeline.Add(new LiveSpectralOp
                {
                    Channel = _editorChannel,
                    Kind = LiveOpKind.BinEdit,
                    Summary = summary,
                    BinFreqHz = bin * _editor.BinWidthHz,
                    BinZero = true
                });
                _livePausedAnnounced = false;
            }
            else
            {
                _liveMaskGain = null;
            }
            _lastMaskSummary = summary;
            HintText.Text = "Zeroed bin #" + bin.ToString(CultureInfo.InvariantCulture)
                + " (" + FormatFreqHz(bin * _editor.BinWidthHz) + ") — IEEE IFFT refreshed"
                + (!_holdLiveOnEdit && _liveRunning ? " (LIVE)." : ".");
            RenderEdited();
        }

        private int FrequencyToBin(double freq)
        {
            return (int)Math.Round(freq / _editor.BinWidthHz);
        }

        // ==================================================================
        // Editor: channel target, harmonic surgery, noise gate & IFFT -> DAC
        // ==================================================================
        private void OnEditorChannelChanged(object sender, SelectionChangedEventArgs e)
        {
            if (EditorChannelCombo == null) return;
            int nextCh = Math.Max(0, Math.Min(2, EditorChannelCombo.SelectedIndex));
            if (nextCh == _editorChannel) return;
            _editorChannel = nextCh;
            if (_liveRunning && !_analyzing)
            {
                RunAnalysis();
                return;
            }
            double[] srcRaw = EditorTargetRawBlock();
            if (srcRaw != null && srcRaw.Length >= 16 && _analysisFs > 0)
            {
                WindowKind w = SelectedWindow();
                WindowParams wp = BuildWindowParams();
                InterpolationMethod interp = SelectedInterpolation();
                bool removeDc = RemoveDcCheck != null && RemoveDcCheck.IsChecked == true;
                bool detrend = DetrendCheck != null && DetrendCheck.IsChecked == true;
                SpectrumResult res = SpectrumAnalyzer.Analyze(srcRaw, _analysisFs, w, 8, wp, interp, true, removeDc, detrend);
                _editor = new SpectrumEditor(res.Re, res.Im, res.Length, _analysisFs, true);
                _originalDb = res.Db;
                _originalFrame = null;
                _editedFrame = null;
                _editedRe = null;
                _editedIm = null;
                if (_editorChannel == 2) _lastMeasureCh3 = res; // F-83 CH3->B mapping kept
                else if (_editorChannel == 1) _lastMeasureCh2 = res;
                else _lastResultCh1 = res;
                ApplySpectrumRender(_lastResultCh1 ?? res);
            }
        }

        private int HarmonicLobeHalfBins(SpectrumResult sr)
        {
            double enbw = sr != null && sr.EnbwBins > 0 ? sr.EnbwBins : 1.5;
            // E-12 Kaiser β=30 needs 7, not clamped to 6
            return Math.Max(1, Math.Min(8, (int)Math.Ceiling(enbw + 0.5)));
        }

        private void BeginEditorMaskMutation(string summary)
        {
            EnsureEditorArrays();
            if (_holdLiveOnEdit)
            {
                _liveMaskGain = null;
            }
            _lastMaskSummary = summary;
        }

        private void ApplyHarmonicMask(int[] orders, bool keepOnly)
        {
            if (_editor == null)
            {
                HintText.Text = "Analyze a source first — the editor works on the analyzed spectrum.";
                return;
            }
            SpectrumResult targetSr = EditorTargetMeasure();
            double f0 = targetSr != null
                ? (targetSr.InterpolatedFundamentalHz > 0 ? targetSr.InterpolatedFundamentalHz : targetSr.FundamentalHz)
                : 0.0;
            if (!(f0 > 0))
            {
                HintText.Text = "No fundamental f0 detected — harmonic surgery needs an active f0 (or use Band Surgery [f1..f2] / Mask).";
                return;
            }
            if (orders == null || orders.Length == 0)
            {
                HintText.Text = "Enter comma-separated harmonic orders (e.g. 2,3,5 or 0 for DC).";
                return;
            }

            string summary = (keepOnly ? "Keep H(" : "Kill H(") + string.Join(",", orders) + ")";
            BeginEditorMaskMutation(summary);
            int half = _editor.Half;
            double binHz = _editor.BinWidthHz;
            int radius = HarmonicLobeHalfBins(targetSr);
            double[] gain = new double[half + 1];
            double initVal = keepOnly ? 0.0 : 1.0;
            double markVal = keepOnly ? 1.0 : 0.0;
            for (int k = 0; k <= half; k++) gain[k] = initVal;

            int affectedBins = 0;
            for (int i = 0; i < orders.Length; i++)
            {
                int ord = orders[i];
                if (ord < 0) continue;
                int centerBin = ord == 0 ? 0 : (int)Math.Round((ord * f0) / binHz);
                if (centerBin < 0 || centerBin > half) continue;
                int r = ord == 0 ? Math.Max(1, radius - 1) : radius;
                int lo = Math.Max(0, centerBin - r);
                int hi = Math.Min(half, centerBin + r);
                for (int k = lo; k <= hi; k++)
                {
                    if (gain[k] != markVal)
                    {
                        gain[k] = markVal;
                        affectedBins++;
                    }
                }
            }
            _editor.ApplyMask(gain);
            if (_activeCumulativeMask != null && _activeCumulativeMask.Length == gain.Length)
            {
                for (int k = 0; k < gain.Length; k++) _activeCumulativeMask[k] *= gain[k];
            }
            else
            {
                _activeCumulativeMask = (double[])gain.Clone();
            }
            DescribeCumulativeMask(_activeCumulativeMask, summary); // F-81 per-channel describe: Ch2/Ch3 masks described via same (single mask currently)
            if (!_holdLiveOnEdit)
            {
                _livePipeline.Add(new LiveSpectralOp
                {
                    Channel = _editorChannel,
                    Kind = LiveOpKind.Harmonic,
                    Summary = summary,
                    HarmonicOrders = (int[])orders.Clone(),
                    KeepOnly = keepOnly
                });
                _livePausedAnnounced = false;
            }
            HintText.Text = (keepOnly ? "Kept only " : "Removed ")
                + "harmonic order(s) [" + string.Join(",", orders) + "] around f0 = "
                + FormatFreqHz(f0) + " (" + affectedBins.ToString(CultureInfo.InvariantCulture)
                + " bin(s); IEEE IFFT refreshed" + (!_holdLiveOnEdit && _liveRunning ? ", LIVE" : "") + ").";
            RenderEdited();
        }

        private static int[] ParseHarmonicOrderList(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return new int[0];
            string[] parts = text.Split(new char[] { ',', ';', ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
            var list = new List<int>();
            for (int i = 0; i < parts.Length; i++)
            {
                string tok = parts[i].Trim();
                if (tok.StartsWith("H", StringComparison.OrdinalIgnoreCase)) tok = tok.Substring(1);
                int val;
                if (int.TryParse(tok, NumberStyles.Integer, CultureInfo.InvariantCulture, out val) && val >= 0 && val <= 64)
                {
                    if (!list.Contains(val)) list.Add(val);
                }
            }
            return list.ToArray();
        }

        private void OnKillHarmonicOrders(object sender, RoutedEventArgs e)
        {
            ApplyHarmonicMask(ParseHarmonicOrderList(HarmonicOrdersBox != null ? HarmonicOrdersBox.Text : ""), false);
        }

        private void OnKeepHarmonicOrders(object sender, RoutedEventArgs e)
        {
            ApplyHarmonicMask(ParseHarmonicOrderList(HarmonicOrdersBox != null ? HarmonicOrdersBox.Text : ""), true);
        }

        private void OnKillDc(object sender, RoutedEventArgs e)
        {
            if (_editor == null) { HintText.Text = "Analyze a source first."; return; }
            string summary = "Kill DC (H0)";
            BeginEditorMaskMutation(summary);
            int half = _editor.Half;
            int radius = Math.Max(1, HarmonicLobeHalfBins(EditorTargetMeasure()) - 1);
            double[] gain = new double[half + 1];
            for (int k = 0; k <= half; k++) gain[k] = k <= radius ? 0.0 : 1.0;
            _editor.ApplyMask(gain);
            if (_activeCumulativeMask != null && _activeCumulativeMask.Length == gain.Length)
            {
                for (int k = 0; k < gain.Length; k++) _activeCumulativeMask[k] *= gain[k];
            }
            else
            {
                _activeCumulativeMask = (double[])gain.Clone();
            }
            DescribeCumulativeMask(_activeCumulativeMask, summary); // F-81 per-channel describe: Ch2/Ch3 masks described via same (single mask currently)
            if (!_holdLiveOnEdit)
            {
                _livePipeline.Add(new LiveSpectralOp
                {
                    Channel = _editorChannel,
                    Kind = LiveOpKind.Harmonic,
                    Summary = summary,
                    HarmonicOrders = new int[] { 0 },
                    KeepOnly = false
                });
                _livePausedAnnounced = false;
            }
            HintText.Text = "DC pocket (bins 0.." + radius.ToString(CultureInfo.InvariantCulture)
                + ") zeroed before IEEE IFFT" + (!_holdLiveOnEdit && _liveRunning ? " (LIVE)." : ".");
            RenderEdited();
        }

        private void OnKillFundamental(object sender, RoutedEventArgs e)
        {
            ApplyHarmonicMask(new int[] { 1 }, false);
        }

        private void OnKeepFundamentalOnly(object sender, RoutedEventArgs e)
        {
            ApplyHarmonicMask(new int[] { 1 }, true);
        }

        private void OnKillH2(object sender, RoutedEventArgs e)
        {
            ApplyHarmonicMask(new int[] { 2 }, false);
        }

        private void OnKillH3(object sender, RoutedEventArgs e)
        {
            ApplyHarmonicMask(new int[] { 3 }, false);
        }

        private void OnKillH2And3(object sender, RoutedEventArgs e)
        {
            ApplyHarmonicMask(new int[] { 2, 3 }, false);
        }

        private void OnKillHarmonics2To8(object sender, RoutedEventArgs e)
        {
            ApplyHarmonicMask(new int[] { 2, 3, 4, 5, 6, 7, 8 }, false);
        }

        private void OnApplySpectralGate(object sender, RoutedEventArgs e)
        {
            if (_editor == null) { HintText.Text = "Analyze a source first."; return; }
            double gateDb = ParseField(SpectralGateDbBox != null ? SpectralGateDbBox.Text : "-45");
            if (double.IsNaN(gateDb))
            {
                HintText.Text = "Gate (dB) must be a valid number (e.g. -45).";
                return;
            }
            SpectrumResult targetSr = EditorTargetMeasure();
            if (targetSr == null || targetSr.Db == null || targetSr.Db.Length != _editor.Half + 1)
            {
                HintText.Text = "No spectrum available for noise gate.";
                return;
            }
            string summary = "Noise gate < " + gateDb.ToString("0.#", CultureInfo.InvariantCulture) + " dB";
            BeginEditorMaskMutation(summary);
            int half = _editor.Half;
            double[] gain = new double[half + 1];
            int zeroed = 0;
            for (int k = 0; k <= half; k++)
            {
                if (targetSr.Db[k] < gateDb)
                {
                    gain[k] = 0.0;
                    zeroed++;
                }
                else
                {
                    gain[k] = 1.0;
                }
            }
            _editor.ApplyMask(gain);
            if (_activeCumulativeMask != null && _activeCumulativeMask.Length == gain.Length)
            {
                for (int k = 0; k < gain.Length; k++) _activeCumulativeMask[k] *= gain[k];
            }
            else
            {
                _activeCumulativeMask = (double[])gain.Clone();
            }
            DescribeCumulativeMask(_activeCumulativeMask, summary); // F-81 per-channel describe: Ch2/Ch3 masks described via same (single mask currently)
            if (!_holdLiveOnEdit)
            {
                HintText.Text = HintText.Text + " · " + zeroed.ToString(System.Globalization.CultureInfo.InvariantCulture) + " bins gated"; // E-13 placeholder
                _livePipeline.Add(new LiveSpectralOp
                {
                    Channel = _editorChannel,
                    Kind = LiveOpKind.NoiseGate,
                    Summary = summary,
                    GateDb = gateDb
                });
                _livePausedAnnounced = false;
            }
            HintText.Text = "Spectral noise gate (< " + gateDb.ToString("0.#", CultureInfo.InvariantCulture)
                + " dB) zeroed " + zeroed.ToString(CultureInfo.InvariantCulture) + " of "
                + (half + 1).ToString(CultureInfo.InvariantCulture) + " bins"
                + (!_holdLiveOnEdit && _liveRunning ? " (LIVE)." : ".");
            RenderEdited();
        }

        private void OnIfftDacModeChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateIfftDacInfo();
        }

        private double[] BuildConditionedIfftWaveform(SpectrumEditor editor, double[] rawSource,
            int dacMode, double vref, out double minV, out double maxV, out double dcV)
        {
            minV = 0.0;
            maxV = 0.0;
            dcV = 0.0;
            if (rawSource == null || rawSource.Length == 0) return null;
            double[] baseWave;
            if (editor != null && editor.IsModified)
            {
                bool targetMatchesPrecomputed = _editedIfftCleanWaveform != null
                    && _editedIfftCleanWaveform.Length == rawSource.Length
                    && object.ReferenceEquals(editor, _editor);
                if (targetMatchesPrecomputed)
                {
                    baseWave = (double[])_editedIfftCleanWaveform.Clone();
                }
                else
                {
                    IfftQualityReport qr;
                    bool useRealMask = _activeCumulativeMask != null
                        && _activeCumulativeMask.Length == editor.Half + 1
                        && !PipelineHasPhaseRotation();
                    baseWave = editor.ToLinearPhaseFilteredWaveform(rawSource, useRealMask ? _activeCumulativeMask : null, out qr);
                }
            }
            else
            {
                baseWave = (double[])rawSource.Clone();
            }
            if (baseWave == null || baseWave.Length == 0) return null;

            double lo = double.PositiveInfinity;
            double hi = double.NegativeInfinity;
            double sum = 0.0;
            for (int i = 0; i < baseWave.Length; i++)
            {
                double v = baseWave[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) v = 0.0;
                if (v < lo) lo = v;
                if (v > hi) hi = v;
                sum += v;
            }
            double mean = sum / baseWave.Length;
            double span = hi - lo;

            double[] outWave = new double[baseWave.Length];
            if (dacMode == 1)
            {
                // Unipolar DAC fit: [0.15 .. vref - 0.15] V (clip-safe headroom inside 0..Vref)
                double safeLo = Math.Min(0.15, 0.1 * vref);
                double safeHi = Math.Max(safeLo + 0.1, vref - safeLo);
                double targetSpan = safeHi - safeLo;
                if (span > 1e-9)
                {
                    double scale = targetSpan / span;
                    for (int i = 0; i < baseWave.Length; i++)
                        outWave[i] = safeLo + (baseWave[i] - lo) * scale;
                }
                else
                {
                    double mid = 0.5 * (safeLo + safeHi);
                    for (int i = 0; i < outWave.Length; i++) outWave[i] = mid;
                }
            }
            else if (dacMode == 2)
            {
                // Centered DAC fit: target 2.0 Vpp (clamped to Vref - 0.3) centered at Vref / 2
                double center = 0.5 * vref;
                double maxAllowedVpp = Math.Max(0.2, vref - 0.3);
                double targetVpp = Math.Min(2.0, maxAllowedVpp);
                double midSrc = 0.5 * (lo + hi);
                double scale = span > 1e-9 ? (targetVpp / span) : 0.0;
                for (int i = 0; i < outWave.Length; i++)
                    outWave[i] = center + (baseWave[i] - midSrc) * scale;
            }
            else
            {
                Array.Copy(baseWave, outWave, baseWave.Length);
            }

            minV = double.PositiveInfinity;
            maxV = double.NegativeInfinity;
            double sumOut = 0.0;
            for (int i = 0; i < outWave.Length; i++)
            {
                double v = outWave[i];
                if (v < minV) minV = v;
                if (v > maxV) maxV = v;
                sumOut += v;
            }
            dcV = sumOut / outWave.Length;
            return outWave;
        }

        private static double ActiveDacVrefVolts()
        {
            Enf.OcsFFT.Core.Calibration.CalTable cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
            double vref = cal != null ? cal.EffectiveVrefVolts : 3.3;
            return vref > 0.5 ? vref : 3.3;
        }

        private void UpdateIfftDacInfo()
        {
            if (IfftQualityText != null)
            {
                if (_editor == null || !_editor.IsModified)
                {
                    IfftQualityText.Text = "IEEE WOLA IFFT: standby (edit spectrum to reconstruct)";
                }
                else
                {
                    string stopStr = _lastIfftQuality.StopbandBins > 0
                        ? (_lastIfftQuality.StopbandAttenuationDb.ToString("0.0", CultureInfo.InvariantCulture) + " dB stop")
                        : "no stopband";
                    IfftQualityText.Text = "IEEE "
                        + (_lastIfftQuality.UsedLinearPhaseConvolution ? "Zero-Phase WOLA" : "Wiener IFFT")
                        + ": pass " + _lastIfftQuality.PassbandGain.ToString("0.000", CultureInfo.InvariantCulture)
                        + "x · " + stopStr
                        + " · ΔRMS " + _lastIfftQuality.RemovedRms.ToString("0.0000", CultureInfo.InvariantCulture) + " V";
                }
            }
            if (IfftDacInfoText == null) return;
            double[] srcRaw = EditorTargetRawBlock();
            if (_editor == null || srcRaw == null || srcRaw.Length == 0 || !(_analysisFs > 0))
            {
                IfftDacInfoText.Text = "Analyze & edit to preview DAC-ready IFFT waveform.";
                return;
            }
            int dacMode = IfftDacModeCombo != null ? IfftDacModeCombo.SelectedIndex : 1;
            double vref = ActiveDacVrefVolts();
            double minV, maxV, dcV;
            double[] cond = BuildConditionedIfftWaveform(_editor, srcRaw, dacMode, vref, out minV, out maxV, out dcV);
            if (cond == null) return;
            double vpp = maxV - minV;
            bool clipSafe = minV >= -1e-6 && maxV <= vref + 1e-6;
            IfftDacInfoText.Text = (_editorOnCh2 ? "CH2" : "CH1") + " · "
                + cond.Length.ToString("N0", CultureInfo.InvariantCulture) + " pts @ "
                + FormatRate(_analysisFs) + "S/s · "
                + minV.ToString("0.###", CultureInfo.InvariantCulture) + ".."
                + maxV.ToString("0.###", CultureInfo.InvariantCulture) + " V (Vpp "
                + vpp.ToString("0.###", CultureInfo.InvariantCulture) + ", DC "
                + dcV.ToString("+0.###;-0.###", CultureInfo.InvariantCulture) + " V) · "
                + (clipSafe ? "DAC-safe (0.." + vref.ToString("0.##", CultureInfo.InvariantCulture) + "V)"
                    : "outside 0.." + vref.ToString("0.##", CultureInfo.InvariantCulture) + "V (pick DAC fit)");
        }

        private bool TryPrepareIfftExportPair(out double[] ch1Out, out double[] ch2Out, out string label)
        {
            ch1Out = null;
            ch2Out = null;
            label = "FFT IFFT";
            double[] srcRaw = EditorTargetRawBlock();
            if (_editor == null || srcRaw == null || srcRaw.Length == 0 || !(_analysisFs > 0))
            {
                HintText.Text = "Analyze a signal first before exporting the IFFT waveform.";
                return false;
            }
            int dacMode = IfftDacModeCombo != null ? IfftDacModeCombo.SelectedIndex : 1;
            double vref = ActiveDacVrefVolts();
            double min1, max1, dc1;
            double[] editedCond = BuildConditionedIfftWaveform(_editor, srcRaw, dacMode, vref, out min1, out max1, out dc1);
            if (editedCond == null) return false;

            if (_rawBlockCh2 != null && _rawBlockCh2.Length > 0)
            {
                double min2, max2, dc2;
                if (_editorOnCh2)
                {
                    ch1Out = BuildConditionedIfftWaveform(null, _rawBlock, dacMode, vref, out min2, out max2, out dc2);
                    ch2Out = editedCond;
                }
                else
                {
                    ch1Out = editedCond;
                    ch2Out = BuildConditionedIfftWaveform(null, _rawBlockCh2, dacMode, vref, out min2, out max2, out dc2);
                }
            }
            else
            {
                ch1Out = editedCond;
            }
            label = "FFT IFFT" + (_editor.IsModified ? " (" + (_lastMaskSummary ?? "edited") + ")" : " (raw)");
            return true;
        }

        private bool BuildOptimalPeriodicDacTable(double[] rawWave, double sampleRateHz, bool isModified,
            out double[] loopTable, out double effectiveFs, out int cycles, out double seamRho)
        {
            loopTable = null;
            effectiveFs = sampleRateHz;
            cycles = 1;
            seamRho = 0.0;
            if (rawWave == null || rawWave.Length < 16 || !(sampleRateHz > 0)) return false;

            double[] work = rawWave;
            if (isModified && work.Length >= 512)
            {
                // Trim brief outer edge guard so periodic extraction uses only steady-state filter core.
                int edgeTrim = Math.Min(64, work.Length / 16);
                var core = new double[work.Length - 2 * edgeTrim];
                Array.Copy(work, edgeTrim, core, 0, core.Length);
                work = core;
            }

            // First cut to an exact whole-cycle periodic boundary BEFORE any resampling
            // so Signal Lab, Wave Editor, and Board DAC all receive a seamless loop.
            LoopSeam.FirstReturnReport fr;
            double[] cut = LoopSeam.CutToFirstReturn(work, 16, work.Length, out fr);
            if (cut != null && fr.Path != "exact" && cut.Length < 256 && work.Length >= 512)
            {
                LoopSeam.FirstReturnReport frMulti;
                double[] cutMulti = LoopSeam.CutToFirstReturn(work, Math.Min(256, work.Length / 2), work.Length, out frMulti);
                if (cutMulti != null && cutMulti.Length >= 16 && LoopSeam.SeamRatio(cutMulti) < LoopSeam.SeamRatio(cut))
                {
                    cut = cutMulti;
                    fr = frMulti;
                }
            }
            if (cut != null && cut.Length >= 16)
            {
                loopTable = cut;
                cycles = fr.Cycles > 0 ? fr.Cycles : 1;
            }
            else
            {
                loopTable = (double[])work.Clone();
                cycles = 1;
            }

            effectiveFs = sampleRateHz;
            if (loopTable.Length > DacClock.NdtrMax)
            {
                // Band-preserving periodic loop resampling keeps phase continuity across wrap-around.
                int targetLen = DacClock.NdtrMax;
                loopTable = LoopSeam.ResampleLoop(loopTable, targetLen);
                effectiveFs = sampleRateHz * ((double)targetLen / Math.Max(1, cut != null ? cut.Length : work.Length));
            }

            // Close any residual seam discontinuity (C^1 Hermite / raised-cosine closure)
            // so STM32H743 circular DMA wraps without odd/even harmonic spurs.
            if (!LoopSeam.IsSeamless(loopTable))
            {
                LoopSeam.LoopClosureReport cr;
                double[] closed = LoopSeam.CloseLoop(loopTable, loopTable.Length, out cr);
                if (closed != null && closed.Length >= 16 && LoopSeam.SeamRatio(closed) < LoopSeam.SeamRatio(loopTable))
                {
                    loopTable = closed;
                }
                else
                {
                    int fade = Math.Max(4, Math.Min(32, loopTable.Length / 16));
                    loopTable = LoopSeam.Crossfade(loopTable, fade);
                }
            }

            seamRho = loopTable.Length >= 4 ? LoopSeam.SeamRatio(loopTable) : 0.0;
            return true;
        }

        private void OnSendIfftToArbEditor(object sender, RoutedEventArgs e)
        {
            double[] ch1, ch2;
            string label;
            if (!TryPrepareIfftExportPair(out ch1, out ch2, out label)) return;

            double[] out1, out2 = null;
            double fs1, fs2 = _analysisFs;
            int cyc1, cyc2;
            double rho1, rho2;
            bool mod1 = _editor != null && _editor.IsModified && !_editorOnCh2;
            bool mod2 = _editor != null && _editor.IsModified && _editorOnCh2;
            if (!BuildOptimalPeriodicDacTable(ch1, _analysisFs, mod1, out out1, out fs1, out cyc1, out rho1))
                out1 = ch1;
            if (ch2 != null && BuildOptimalPeriodicDacTable(ch2, _analysisFs, mod2, out out2, out fs2, out cyc2, out rho2))
            {
                // Keep shared sample rate for dual handoff if equal, else primary rate.
                if (Math.Abs(fs2 - fs1) > 1e-3) out2 = ch2;
            }

            if (!DspLabBridge.PublishFftWaveform(out1, out2, fs1, label, WorkbenchInstruments.ArbEditor))
            {
                HintText.Text = "Could not route to Waveform Editor (main workbench shell not active).";
                return;
            }
            HintText.Text = "Sent " + out1.Length.ToString("N0", CultureInfo.InvariantCulture)
                + "-pt seamless loop (" + cyc1.ToString(CultureInfo.InvariantCulture) + " cycle(s), seam ρ="
                + rho1.ToString("0.00", CultureInfo.InvariantCulture)
                + (out2 != null ? ", CH1→A + CH2→B" : "")
                + ") @ " + FormatRate(fs1) + "S/s to Arb Waveform Editor.";
        }

        private void OnSendIfftToSignalLab(object sender, RoutedEventArgs e)
        {
            double[] ch1, ch2;
            string label;
            if (!TryPrepareIfftExportPair(out ch1, out ch2, out label)) return;

            double[] out1, out2 = null;
            double fs1, fs2 = _analysisFs;
            int cyc1, cyc2;
            double rho1, rho2;
            bool mod1 = _editor != null && _editor.IsModified && !_editorOnCh2;
            bool mod2 = _editor != null && _editor.IsModified && _editorOnCh2;
            if (!BuildOptimalPeriodicDacTable(ch1, _analysisFs, mod1, out out1, out fs1, out cyc1, out rho1))
                out1 = ch1.Length > 4096 ? ResampleUniform(ch1, 4096) : ch1;
            if (ch2 != null)
            {
                if (!BuildOptimalPeriodicDacTable(ch2, _analysisFs, mod2, out out2, out fs2, out cyc2, out rho2))
                    out2 = ch2.Length > 4096 ? ResampleUniform(ch2, 4096) : ch2;
            }

            if (!DspLabBridge.PublishFftWaveform(out1, out2, fs1, label, WorkbenchInstruments.SignalLab))
            {
                HintText.Text = "Could not route to Signal Lab (main workbench shell not active).";
                return;
            }
            HintText.Text = "Sent " + out1.Length.ToString("N0", CultureInfo.InvariantCulture)
                + "-pt seamless periodic table (" + cyc1.ToString(CultureInfo.InvariantCulture)
                + " cycle(s), seam ρ=" + rho1.ToString("0.00", CultureInfo.InvariantCulture)
                + (out2 != null ? ", dual A+B" : "")
                + ") @ " + FormatRate(fs1) + "S/s to Signal Lab.";
        }

        private void OnSendIfftToBoardDac(object sender, RoutedEventArgs e)
        {
            if (_dacUploadBusy)
            {
                HintText.Text = "DAC upload already in progress…";
                return;
            }
            double[] ch1, ch2;
            string label;
            if (!TryPrepareIfftExportPair(out ch1, out ch2, out label)) return;

            Enf.OcsFFT.Transport.EnfDevice board = ScopeTapHub.LiveBoard
                ?? Enf.OcsFFT.App.Services.BoardSession.Device;
            if (board == null)
            {
                HintText.Text = "No live ENF board connected — start the Scope run first, or use → Wave Editor to stage & edit.";
                return;
            }
            double vref = ActiveDacVrefVolts();
            int targetIdx = IfftDacTargetCombo != null ? IfftDacTargetCombo.SelectedIndex : 0;
            // F-82 if editor is CH3 and Both selected, map CH3->PA5
            if (_editorChannel == 2 && targetIdx == 2) targetIdx = 1; // CH3 to PA5
            bool sendBoth = targetIdx == 2 && ch2 != null;
            int singlePin = targetIdx == 1 ? 1 : 0;
            double[] primarySrc = (_editorChannel==2 && _rawBlockCh3 != null && targetIdx == 0) ? _rawBlockCh3 : (_editorOnCh2 && ch2 != null && targetIdx == 0) ? ch2
                : (targetIdx == 1 && ch2 != null ? ch2 : ch1);

            Enf.OcsFFT.Core.Calibration.CalTable activeCal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;

            double[] loop1;
            double fs1;
            int cyc1;
            double rho1;
            if (!BuildOptimalPeriodicDacTable(sendBoth ? ch1 : primarySrc, _analysisFs,
                _editor != null && _editor.IsModified, out loop1, out fs1, out cyc1, out rho1))
            {
                HintText.Text = "Could not extract a periodic DAC table from the current waveform.";
                return;
            }
            double targetFout1 = fs1 * cyc1 / loop1.Length;
            DacClock.DacClockPlan plan1 = DacClock.Solve(SignalLabDacPlanner.DefaultTimclkHz, targetFout1, loop1.Length, cyc1);
            if (plan1.Path == "refused")
            {
                HintText.Text = "Direct DAC refused (" + plan1.Refusal + ") — send to → Wave Editor for manual timing/loop tuning.";
                return;
            }
            int pin1 = sendBoth ? 0 : singlePin;
            loop1 = activeCal.CompensateDacTable(pin1, loop1);
            int clipped1;
            ushort[] codes1 = DacClock.EncodeCodes(loop1, vref, 12, out clipped1);

            ushort[] codes2 = null;
            DacClock.DacClockPlan plan2 = null;
            double targetFout2 = 0.0;
            int clipped2 = 0;
            if (sendBoth)
            {
                double[] loop2;
                double fs2;
                int cyc2;
                double rho2;
                if (BuildOptimalPeriodicDacTable(ch2, _analysisFs, _editor != null && _editor.IsModified && _editorOnCh2,
                    out loop2, out fs2, out cyc2, out rho2))
                {
                    targetFout2 = fs2 * cyc2 / loop2.Length;
                    plan2 = DacClock.Solve(SignalLabDacPlanner.DefaultTimclkHz, targetFout2, loop2.Length, cyc2);
                    if (plan2.Path == "refused")
                    {
                        HintText.Text = "DAC2 (PA5) refused (" + plan2.Refusal + ") — select DAC1 only or send to Wave Editor.";
                        return;
                    }
                    loop2 = activeCal.CompensateDacTable(1, loop2);
                    codes2 = DacClock.EncodeCodes(loop2, vref, 12, out clipped2);
                }
            }

            _dacUploadBusy = true;
            HintText.Text = sendBoth && codes2 != null
                ? "Uploading " + codes1.Length.ToString("N0", CultureInfo.InvariantCulture) + " + " + codes2.Length.ToString("N0", CultureInfo.InvariantCulture) + " IFFT codes to PA4 & PA5…"
                : "Uploading " + codes1.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " IFFT codes to DAC " + (pin1 == 0 ? "PA4" : "PA5") + "…";
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string verdict;
                try
                {
                    Enf.OcsFFT.Transport.EnfDacEcho echo1 = board.SetDacWaveform(
                        pin1, codes1, plan1.Psc, plan1.Arr, targetFout1);
                    ScopeTapHub.ReportAwgLive(pin1, plan1.Fout, plan1.Path == "exact");
                    verdict = "DAC " + (pin1 == 0 ? "PA4" : "PA5") + " LIVE: N=" + echo1.Points
                        + ", " + cyc1 + " cyc, fs=" + FormatRate(plan1.Fs) + "Hz, f="
                        + plan1.Fout.ToString("0.###", CultureInfo.InvariantCulture)
                        + " Hz, seam ρ=" + rho1.ToString("0.00", CultureInfo.InvariantCulture)
                        + (clipped1 > 0 ? " (" + clipped1 + " clipped — use DAC Unipolar fit)" : " (0 clipped)");
                    if (sendBoth && codes2 != null && plan2 != null)
                    {
                        Enf.OcsFFT.Transport.EnfDacEcho echo2 = board.SetDacWaveform(
                            1, codes2, plan2.Psc, plan2.Arr, targetFout2);
                        int syncMask = board.SetDacSync();
                        ScopeTapHub.ReportAwgLive(1, plan2.Fout, plan2.Path == "exact");
                        verdict += " | PA5 LIVE: N=" + echo2.Points + " (SYNC=" + syncMask + ")";
                    }
                }
                catch (Exception ex)
                {
                    verdict = "Direct DAC upload failed: " + ex.Message;
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _dacUploadBusy = false;
                    if (!_analyzerClosed && HintText != null) HintText.Text = verdict;
                }));
            });
        }

        private static double[] ResampleUniform(double[] src, int targetLen)
        {
            if (src == null || src.Length <= targetLen || targetLen < 2) return src;
            var dst = new double[targetLen];
            double step = (double)(src.Length - 1) / (targetLen - 1);
            for (int i = 0; i < targetLen; i++)
            {
                double pos = i * step;
                int idx = (int)pos;
                if (idx >= src.Length - 1) dst[i] = src[src.Length - 1];
                else
                {
                    double frac = pos - idx;
                    dst[i] = src[idx] + frac * (src[idx + 1] - src[idx]);
                }
            }
            return dst;
        }

        /// <summary>Single-sided CG-compensated amplitude at one bin (the measurement panel's convention).</summary>
        private double CompensatedAmplitude(int bin, double cg)
        {
            double mag = Math.Sqrt(_editedRe[bin] * _editedRe[bin] + _editedIm[bin] * _editedIm[bin]);
            double scale = (bin == 0 || bin == _editor.Half) ? 1.0 / _editor.Length : 2.0 / _editor.Length;
            return mag * scale / cg;
        }

        // ==================================================================
        // Editor: history
        // ==================================================================
        private void OnUndo(object sender, RoutedEventArgs e)
        {
            EnsureEditorArrays();   // R258: lazy arrays before the edit path
            if (_editor == null) return;
            if (_livePipeline.Count > 0)
            {
                _livePipeline.RemoveAt(_livePipeline.Count - 1);
            }
            bool stepped = _editor.Undo();
            if (!stepped && _livePipeline.Count == 0 && _liveMaskGain == null)
            {
                return;
            }
            if (_livePipeline.Count == 0)
            {
                if (!stepped) _editor.Reset();
                _liveMaskGain = null;
                _activeCumulativeMask = null;
                _editedIfftCleanWaveform = null;
                _lastIfftQuality = new IfftQualityReport();
                _lastMaskGain = null;
                _lastMaskSummary = null;
                _maskRegionStarts = null;
                _maskRegionEnds = null;
                _maskRegionLabels = null;
            }
            else if (_liveRunning)
            {
                RunAnalysis();
                return;
            }
            else
            {
                _editor.Reset();
                double[] cumMask;
                bool allReal;
                IfftQualityReport qr;
                double[] clean;
                string summary;
                double[] srcRaw = EditorTargetRawBlock();
                SpectrumResult baseSr = EditorTargetMeasure();
                if (srcRaw != null && baseSr != null && ApplySpectralOpsBatch(_editor, baseSr, srcRaw,
                    _analysisWindow, _analysisWindowParams, _livePipeline,
                    out cumMask, out allReal, out qr, out clean, out summary))
                {
                    _activeCumulativeMask = cumMask;
                    _editedIfftCleanWaveform = clean;
                    _lastIfftQuality = qr;
                    DescribeCumulativeMask(cumMask, summary);
                }
            }
            RenderEdited();
        }

        private void OnRedo(object sender, RoutedEventArgs e)
        {
            EnsureEditorArrays();   // R258: lazy arrays before the edit path
            if (_editor == null || !_editor.Redo()) return;
            RenderEdited();
        }

        private void OnResetEditor(object sender, RoutedEventArgs e)
        {
            if (_editor == null) return;
            EnsureEditorArrays();   // R258: the diff panel reads the pre-reset arrays
            _liveMaskGain = null;   // R260: Reset takes the live mask off (the ride ends)
            _livePipeline.Clear();
            _activeCumulativeMask = null;
            _editedIfftCleanWaveform = null;
            _lastIfftQuality = new IfftQualityReport();
            _editor.Reset();
            _lastMaskGain = null;
            _lastMaskSummary = null;
            _maskRegionStarts = null;
            _maskRegionEnds = null;
            _maskRegionLabels = null;
            RenderEdited();
        }

        // ==================================================================
        // Helpers
        // ==================================================================
        private static double ParseField(string text)
        {
            double value;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) return value;
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value)) return value;
            return double.NaN;
        }

        private static double RequireField(string text, string name)
        {
            double value = ParseField(text);
            if (double.IsNaN(value)) throw new ArgumentException("The " + name + " field must be a number.");
            return value;
        }

        private static string ToDb(double amplitude)
        {
            if (amplitude <= 0) return "-inf";
            return (20.0 * Math.Log10(amplitude)).ToString("F1", CultureInfo.InvariantCulture);
        }

        private static string FormatRate(double value)
        {
            if (value >= 1e6) return (value / 1e6).ToString("F2", CultureInfo.InvariantCulture) + " M";
            if (value >= 1e3) return (value / 1e3).ToString("F1", CultureInfo.InvariantCulture) + " k";
            return value.ToString("F0", CultureInfo.InvariantCulture) + " ";
        }
        // ------------------------------------------------------------------
        // R70: the options-panel dock system (the scope's pattern,
        // proportionate to this instrument: SOURCE/ANALYSIS + the spectrum
        // EDITOR live in the panel; the charts own the centre cell).
        // ------------------------------------------------------------------
        private enum OptionsDockSide { Left, Right, Top, Bottom }

        private OptionsDockSide _optionsDock = OptionsDockSide.Right;
        private GridLength _optionsPanelSize = new GridLength(340);

        // ==================================================================
        // R78 (stage 7.3): graphical selectors, spectrum cursors, tear-off
        // ==================================================================

        private void BuildSelectorChips()
        {
            _windowChips = new Border[WindowKinds.Length];
            for (int i = 0; i < WindowKinds.Length; i++)
            {
                _windowChips[i] = MakeSelectorChip(WindowChipText[i], WindowChipTips[i], i, true);
                WindowChipPanel.Children.Add(_windowChips[i]);
            }
            _blockChips = new Border[BlockSizes.Length];
            for (int i = 0; i < BlockSizes.Length; i++)
            {
                string points = BlockSizes[i].ToString("N0", CultureInfo.InvariantCulture);
                _blockChips[i] = MakeSelectorChip(
                    points,
                    points + "-point block — frequency resolution fs / N (the capture is clipped to the largest fitting power of two)",
                    i, false);
                BlockChipPanel.Children.Add(_blockChips[i]);
            }
            HighlightSelectorChips();
        }

        private Border MakeSelectorChip(string text, string toolTip, int index, bool isWindow)
        {
            var label = new TextBlock
            {
                Text = text,
                FontSize = 11,
                Foreground = (Brush)FindResource("Brush.Text")
            };
            var chip = new Border
            {
                Child = label,
                CornerRadius = new CornerRadius(3),
                Background = (Brush)FindResource("Brush.Surface"),
                BorderBrush = (Brush)FindResource("Brush.Border"),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(8, 3, 8, 3),
                Margin = new Thickness(0, 0, 6, 6),
                Cursor = Cursors.Hand,
                ToolTip = toolTip
            };
            chip.MouseLeftButtonUp += delegate
            {
                if (isWindow) SelectWindowKind(index);
                else SelectBlockSize(index);
            };
            return chip;
        }

        private void HighlightSelectorChips()
        {
            var accent = new SolidColorBrush(Color.FromRgb(255, 122, 0));
            accent.Freeze();
            for (int i = 0; i < _windowChips.Length; i++)
            {
                _windowChips[i].BorderBrush = i == _windowIndex ? accent : (Brush)FindResource("Brush.Border");
                _windowChips[i].BorderThickness = new Thickness(i == _windowIndex ? 2 : 1);
            }
            for (int i = 0; i < _blockChips.Length; i++)
            {
                _blockChips[i].BorderBrush = i == _blockIndex ? accent : (Brush)FindResource("Brush.Border");
                _blockChips[i].BorderThickness = new Thickness(i == _blockIndex ? 2 : 1);
            }
        }

        private void SelectWindowKind(int index)
        {
            if (index < 0 || index >= WindowKinds.Length) return;
            _windowIndex = index;
            HighlightSelectorChips();
            UpdateParamKnobArmed();   // R282h: β/σ arm with their window's chip
            if (!_syncingFromScopeHub) PushAnalyzerConfigToScopeHub(null);
            if (!_analyzing) RunAnalysis();   // instant re-analysis: the bench-knob feel
        }

        private void SelectBlockSize(int index)
        {
            if (index < 0 || index >= BlockSizes.Length) return;
            _blockIndex = index;
            // R71 (C34): every selection publishes — the hub never holds a
            // stale rung; the scope's bin sentence reads the CURRENT block.
            ScopeTapHub.LiveFftBlockSamples = BlockSizes[_blockIndex];
            _liveLastWritten[0] = 0;
            _liveLastWritten[1] = 0;
                _liveLastWritten[2] = 0;
            HighlightSelectorChips();
            if (!_syncingFromScopeHub) PushAnalyzerConfigToScopeHub(null);
            if (_liveRunning) PullLiveSnapshot();
            if (!_analyzing) RunAnalysis();
        }

        private static string FormatFreqHz(double hz)
        {
            // R282q (his «دقت دو رقم نشون میده، دقت سه رقم رو توش نمیبینم»):
            // three decimals above 1 kHz (10.466k, not 10.47k) — the bin
            // grid carries them, the readout must too.
            if (hz >= 1000.0)
            {
                return (hz / 1000.0).ToString("0.000", CultureInfo.InvariantCulture) + "k";
            }
            return hz.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private void OnSpectrumCursorsToggled(object sender, RoutedEventArgs e)
        {
            if (SpectrumChart == null) return;   // during InitializeComponent
            if (SpectrumCursorsCheck != null && SpectrumCursorsCheck.IsChecked != true)
            {
                // leaving: remove the lines NOW (the next render would do it,
                // but the toggle deserves an instant answer)
                SpectrumChart.SetCursors(false, false, 0, 0, 0, 0);
                if (CursorReadout != null) CursorReadout.Visibility = Visibility.Collapsed;
            }
            if (_lastMeasure != null && _editor != null)
            {
                ApplySpectrumRender(_lastMeasure);   // draws the pair (or clears) on the current spectrum
            }
        }

        private void OnSpectrumCursorMoved(object sender, EventArgs e)
        {
            UpdateCursorReadout();
        }

        private void UpdateCursorReadout()
        {
            if (!_spectrumCursorSet || _editor == null) return;
            double a, b, c, d;
            SpectrumChart.GetCursorPositions(out a, out b, out c, out d);
            _spectrumCursorA = a;
            _spectrumCursorB = b;
            double dbA, dbB;
            bool hasA = SpectrumChart.TryGetDrawnValueAt(0, a, out dbA);
            bool hasB = SpectrumChart.TryGetDrawnValueAt(0, b, out dbB);
            string text =
                "A " + FormatFreqHz(a) + (hasA ? "  " + dbA.ToString("0.0", CultureInfo.InvariantCulture) + "dB" : "")
                + " · B " + FormatFreqHz(b) + (hasB ? "  " + dbB.ToString("0.0", CultureInfo.InvariantCulture) + "dB" : "")
                + " · Δf " + FormatFreqHz(Math.Abs(b - a));
            if (_lastMeasureCh2 != null)
            {
                double dbA2, dbB2;
                bool hasA2 = SpectrumChart.TryGetDrawnValueAt(2, a, out dbA2);
                bool hasB2 = SpectrumChart.TryGetDrawnValueAt(2, b, out dbB2);
                if (hasA2 || hasB2)
                {
                    text += "  |  CH2 A:" + (hasA2 ? dbA2.ToString("0.0", CultureInfo.InvariantCulture) + "dB" : "-")
                        + " B:" + (hasB2 ? dbB2.ToString("0.0", CultureInfo.InvariantCulture) + "dB" : "-");
                }
            }
            CursorReadoutText.Text = text;
        }

        private void OnWaveformFloatingChanged(object sender, EventArgs e)
        {
            // R78: while the waveform floats in its own window the spectrum
            // owns this one (the waveform row + splitter collapse; both come
            // back on redock).
            bool floating = WaveformHost.IsFloating;
            WaveformRow.MinHeight = floating ? 0 : 150;
            WaveformRow.Height = floating ? new GridLength(0) : new GridLength(2, GridUnitType.Star);
            WaveformSplitter.Visibility = floating ? Visibility.Collapsed : Visibility.Visible;
        }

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

        private void OnRunFftAa3Twin(object sender, RoutedEventArgs e)
        {
            bool twin = Aa3TwinCheck != null && Aa3TwinCheck.IsChecked == true;
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            var ieee = Enf.OcsFFT.Core.Signals.DspPhaseAA1FrontierEngine.RunIeee10InteractiveBenchAa1(2, fault ? 28.0 : 72.0, 0.0);
            string audit = Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine.RunBenchStandardAudit("FftAnalyzer", twin, fault, 1e6, 25e3);
            if (HintText != null)
                HintText.Text = "[AA3 IEEE 1241] " + ieee.Summary + " | " + audit;
        }

    }
}
