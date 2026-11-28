// =========================================================================
// Enf.OcsFFT · App / Views / MeasurementSuiteWindow.xaml.cs
// ·········································································
// R168 / R177 / R179 / R181: THE MEASUREMENT SUITE — IEEE Std 181-2011 /
// IEEE Std 1057 / JEDEC JESD65B single-pass precision measurement workbench:
//   · Sources:
//       0..3 = Scope Live Tap (CH1..CH4 via ScopeTapHub ring buffers)
//       4    = .enfcap v1 / v2 multi-channel capture file
//       5    = Demo: 48/64 Period Jitter (exact JEDEC TIE & C2C test wave)
//       6    = Demo: IEEE 181 Ringing Clock (10% overshoot bimodal wave)
//   · Single-pass sub-sample IEEE/JEDEC engine (IeeePulseMetrics.Analyze):
//       - Sub-sample linear edge crossing times (period, frequency, width+,
//         width−, duty with exact W+ + W− = T conservation, rise, fall,
//         slew+ / slew−).
//       - IEEE Std 181-2011 bimodal histogram state extraction (Vtop, Vbase,
//         Vamp, +Overshoot %, −Undershoot %) + Peak Min/Max reference toggle.
//       - IEEE Std 1057 moments: DC Mean, Total RMS, AC RMS (σ), Crest Factor.
//       - JEDEC JESD65B Period Jitter (TIE RMS, Pk-Pk) & Cycle-to-Cycle Jitter
//         (C2C RMS, C2C Pk-Pk).
//   · Gated Zoom Window mode: pan/zoom WaveChart to measure any burst/region.
//   · ● Live Auto mode (4 Hz) + Auto-Log Pass/Fail Limit Alarms + O(bins)
//     cached histogram resize redraw.
// =========================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Charting.Views;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Units;

namespace Enf.OcsFFT.App.Views
{
    public partial class MeasurementSuiteWindow : Window
    {
        private const double DemoFs = 48000.0;
        private const int VerticalBins = 48;
        private const int HorizontalBins = 32;
        private const int ChartMaxPoints = 32768;
        private const int MaxRainflowSamples = 262144;
        // Full-rate input scan is bounded separately from retained reversals so
        // very large gates cannot monopolize the UI thread without a warning.
        private const int MaxRainflowScanSamples = 4194304;

        private const int SrcScopeCh1 = 0;
        private const int SrcScopeCh2 = 1;
        private const int SrcScopeCh3 = 2;
        private const int SrcScopeCh4 = 3;
        private const int SrcEnfcap = 4;
        private const int SrcJitterDemo = 5;
        private const int SrcRingingDemo = 6;
        private const int SrcAdcSineDemo = 7;
        private const int StatMetricCount = 13;

        private sealed class WelfordMetricAccumulator
        {
            public int Count;
            public double Last = double.NaN;
            public double Mean;
            public double M2;
            public double Min = double.PositiveInfinity;
            public double Max = double.NegativeInfinity;

            public void Push(double v)
            {
                if (double.IsNaN(v) || double.IsInfinity(v)) return;
                Last = v;
                Count++;
                if (v < Min) Min = v;
                if (v > Max) Max = v;
                double delta = v - Mean;
                Mean += delta / Count;
                M2 += delta * (v - Mean);
            }

            public double StdDev
            {
                get { return Count > 1 ? Math.Sqrt(Math.Max(0.0, M2 / Count)) : 0.0; }
            }

            public void Reset()
            {
                Count = 0;
                Last = double.NaN;
                Mean = 0.0;
                M2 = 0.0;
                Min = double.PositiveInfinity;
                Max = double.NegativeInfinity;
            }
        }

        private ScopeTapHub.Tap _tap;
        private DispatcherTimer _liveTimer;
        /// <summary>R666 (MM-08): R282i's guard for the analysis worker --
        /// a second request supersedes the first, and a retired delivery
        /// writes nothing to the face.</summary>
        private int _measureGeneration;
        private bool _measureBusy;
        // A queued log belongs to the capture that requested it, not the
        // previous report or a later, superseding capture.
        private int _autoLogGeneration = -1;
        private double[] _autoLogSamples;
        // Pending population credit follows the capture across analysis
        // generations; explicit reset retires already-running passes.
        private double[] _pendingStatsRawSamples;
        private long _statisticsResetEpoch;
        // Elapsed time at logging, not a fabricated capture timestamp.
        private readonly System.Diagnostics.Stopwatch _logClock = System.Diagnostics.Stopwatch.StartNew();
        /// <summary>Passes abandoned because a newer one started first.
        /// A dropped measurement is a fact the readout owes the operator.</summary>
        private long _measureDropped;
        /// <summary>R709 (audit v2-3 M2): the exact text of the supersede
        /// note this window last appended to StatusText. It is STRIPPED
        /// before the note is written again, so the line is rebuilt and
        /// never accumulated -- see ApplyMeasurementPass.</summary>
        private string _measureDropNote = string.Empty;
        private bool _liveMeasuring;

        private double[] _rawSamples;
        private double[] _samples;
        private double[] _refSamples;
        private double _sampleRateHz = DemoFs;
        private string _sourceLabel = "synthetic demo";
        // Hub-local identity prevents polling the same tail from incrementing
        // multi-window statistics. It is not a physical capture timestamp.
        private bool _hasStatsTapSnapshot;
        private long _lastStatsTapRunId, _lastStatsTapEnd;
        private int _lastStatsTapChannel = -1;
        // These describe the displayed primary samples, not the currently
        // selected combo. Equal software positions are not physical time sync.
        private const int MeasurementSourceNone = 0, MeasurementSourceTap = 1,
            MeasurementSourceFile = 2, MeasurementSourceDemo = 3;
        private int _measurementSource = MeasurementSourceNone;
        private ScopeTapRunHeader _measurementTapHeader;
        private long _measurementTapEnd, _measurementTapVersion, _measurementTapSubscription;
        private long _measurementTapPopulationEpoch;
        private object _measurementTapWindow;
        private int _measurementTapChannel = -1;
        private bool _measurementTapIsPlanar;
        private UnifiedCapture _measurementFile;
        private int _measurementFileChannel = -1;
        private UnifiedCapture _loadedUnified;
        private string _loadedFileName = "capture.enfcap";
        private bool _suppressEnfcapChannelChange;

        private ThresholdSet _thresholds = ThresholdSet.Relative10_50_90();
        private IeeePulseReport _ieee;
        private IeeeSpectralReport _spectral;
        private IeeeSineFitReport _sineFit;
        private IeeeDualChannelReport _dualChannel;
        private readonly WelfordMetricAccumulator[] _statAccums = CreateStatAccumulators();
        private StatisticsContext _statisticsContext;

        // An accumulated population must describe one analysis contract.
        // A logical source/feed epoch is not a physical synchronization or
        // continuity proof, and rolling analysis windows may still overlap.
        private sealed class StatisticsContext
        {
            public int Source, Channel, SampleCount, GateStart, GateEnd;
            public long RunId, TapEpoch, Subscription;
            public object File;
            public string Label;
            public double Rate, Low, Mid, High;
            public bool Absolute;
            public DspConditionMode Dsp;
            public IeeeReferenceMode Reference;

            public bool SameAs(StatisticsContext other)
            {
                return other != null && Source == other.Source && Channel == other.Channel
                    && SampleCount == other.SampleCount && GateStart == other.GateStart && GateEnd == other.GateEnd
                    && RunId == other.RunId && TapEpoch == other.TapEpoch && Subscription == other.Subscription
                    && ReferenceEquals(File, other.File) && string.Equals(Label, other.Label, StringComparison.Ordinal)
                    && Rate == other.Rate && Low == other.Low && Mid == other.Mid && High == other.High
                    && Absolute == other.Absolute && Dsp == other.Dsp && Reference == other.Reference;
            }
        }

        private static WelfordMetricAccumulator[] CreateStatAccumulators()
        {
            var arr = new WelfordMetricAccumulator[StatMetricCount];
            for (int i = 0; i < arr.Length; i++) arr[i] = new WelfordMetricAccumulator();
            return arr;
        }

        private WaveHistogram _cachedVertHist;
        private WaveHistogram _cachedHorizHist;
        private bool _hasVertHist;
        private bool _hasHorizHist;

        private double[] _rainflowRef;
        private int _rainflowStart = -1;
        private int _rainflowEnd = -1;

        private double[] _trendXs;
        private double[] _trendValues;
        private double[] _trendTimesSec;
        private string _trendMetricName = "period";

        private readonly MeasurementLog _log = new MeasurementLog();
        private bool _updatingModeBoxes;
        private int _lastThresholdModeIndex;
        private bool _updatingDepthUi;
        private int _lastDepthModeIndex;
        private bool _syncingXAxes;
        private GridLength _leftDockWidth = new GridLength(336);
        private GridLength _rightDockWidth = new GridLength(346);

        public MeasurementSuiteWindow()
        {
            InitializeComponent();
            _tap = ScopeTapHub.SubscribeFftSnapshot();

            WaveChart.SetAxisStyle("Time (s)", "Voltage (V)",
                AxisTickStyle.Si, AxisTickStyle.Si);
            WaveChart.AutoStickyZoom = true;
            // The analysis owns immutable arrays until the next capture.
            // Share them with native trace/readout instead of duplicating the
            // entire deep waveform on every Live refresh.
            WaveChart.ShareStaticSamplesWithoutCopy = true;
            WaveChart.EnableMouseDragPan = true;
            WaveChart.IsOverviewVisible = false;
            WaveChart.SetLineStroke(1, 0xFF, 0xC0, 0x68, 1.6, new double[] { 5.0, 3.0 });
            WaveChart.SetLineVisible(1, false);
            WaveZoomBar.Target = WaveChart;

            TrendChart.SetAxisStyle("Time (s)", "Period (s)",
                AxisTickStyle.Si, AxisTickStyle.Si);
            TrendChart.AutoStickyZoom = true;
            TrendChart.EnableMouseDragPan = true;
            TrendChart.IsOverviewVisible = false;
            TrendZoomBar.Target = TrendChart;

            WaveChart.UserViewChanged += OnWaveViewportChanged;
            WaveChart.ViewFit += OnWaveViewFit;
            TrendChart.UserViewChanged += OnTrendViewportChanged;
            TrendChart.ViewFit += OnTrendViewFit;

            Loaded += OnFirstLoaded;
        }

        private void OnFirstLoaded(object sender, RoutedEventArgs e)
        {
            Loaded -= OnFirstLoaded;
            if (!TryCaptureFromScopeTap(0, silentIfEmpty: true, preserveZoom: false))
            {
                if (SourceCombo != null) SourceCombo.SelectedIndex = SrcRingingDemo;
                LoadSyntheticRingingDemo(16384, preserveZoom: false);
                StatusText.Text = "Oscilloscope tap has no live waveform yet — showing IEEE 181 Ringing Clock demo so every metric, histogram, and trend is ready. Start the Scope and click Capture / ● Live anytime.";
            }
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            StopLiveMeasure();
            if (_tap != null)
            {
                _tap.Dispose();
                _tap = null;
            }
        }

        // ------------------------------------------------------------------
        // Dock toggles, Overview toggles, Gate / Ref Law & X-Axis sync
        // ------------------------------------------------------------------
        private bool IsTimeTrendAxisSelected()
        {
            return TrendXAxisCombo == null || TrendXAxisCombo.SelectedIndex == 0;
        }

        private bool IsZoomGateSelected()
        {
            return GateModeCombo != null && GateModeCombo.SelectedIndex == 1;
        }

        private IeeeReferenceMode SelectedReferenceMode()
        {
            return (RefModeCombo != null && RefModeCombo.SelectedIndex == 1)
                ? IeeeReferenceMode.PeakMinMax
                : IeeeReferenceMode.Ieee181TopBase;
        }

        private DspConditionMode SelectedDspMode()
        {
            int idx = DspModeCombo != null ? DspModeCombo.SelectedIndex : 0;
            switch (idx)
            {
                case 1: return DspConditionMode.AcCoupled;
                case 2: return DspConditionMode.ZeroPhaseLpfWide;
                case 3: return DspConditionMode.ZeroPhaseLpfTight;
                case 4: return DspConditionMode.ZeroPhaseNotch50Hz;
                case 5: return DspConditionMode.ZeroPhaseNotch60Hz;
                default: return DspConditionMode.Raw;
            }
        }

        private void OnDspModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || _rawSamples == null) return;
            RenderFullCapture(fitWaveform: false);
        }

        private void OnRefChannelChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || _rawSamples == null) return;
            RenderFullCapture(fitWaveform: false);
        }

        /// <summary>R668 (MM-12): the alignment the LAST ResolveReferenceWave
        /// call earned. Read on the UI thread beside _refSamples, which is
        /// where it is written.</summary>
        private TimeAlignment _refAlignment =
            TimeAlignment.Unknown("no reference has been resolved");

        private double[] ResolveReferenceWave()
        {
            // R668 (MM-12): THE EVIDENCE WAS BEING THROWN AWAY HERE.
            //
            // Everything below this line is a chain of software checks —
            // one run header, one subscription epoch, one end position,
            // the same producer window object in triggered mode, equal
            // rates and lengths — and the old method answered all of it
            // with a double[] and nothing else. Downstream, the window
            // then RE-DERIVED the strength of that evidence from the
            // combo box index:
            //
            //     string evidence = refSel <= 4 ? "software-aligned only"
            //                     : refSel == 5 ? "file-index aligned only"
            //                     : "approximate circular synthetic";
            //
            // A sentence picked by which row of a dropdown is selected is
            // not a report of what was verified. Add a clause to the match
            // test and that sentence does not change; delete one and it
            // still does not change. So the resolver now returns the claim
            // it actually earned, and the UI prints THAT.
            _refAlignment = TimeAlignment.Unknown("no reference is selected");
            int idx = RefChannelCombo != null ? RefChannelCombo.SelectedIndex : 0;
            if (idx <= 0 || _samples == null || _samples.Length < 16) return null;

            if (idx >= 1 && idx <= 4)
            {
                if (_tap == null || _measurementSource != MeasurementSourceTap) return null;
                int ch = idx - 1;
                ScopeTapRunHeader header = _measurementTapHeader;
                if (header == null || !(header.SampleRateHz > 0.0) || header.SampleRateHz != _sampleRateHz
                    || ch < 0 || ch >= ScopeTapHub.Channels.Length || _measurementTapChannel < 0
                    || _measurementTapChannel >= ScopeTapHub.Channels.Length
                    || !ReferenceEquals(header, ScopeTapHub.Current)
                    || _measurementTapSubscription != ScopeTapHub.MsoSubscriptionEpoch) return null;

                var buf = new double[_samples.Length];
                if (_measurementTapIsPlanar)
                {
                    if (string.Equals(header.Mode, "triggered", StringComparison.Ordinal)) return null;
                    if (!ScopeTapHub.IsPlanarFftEpochCurrent(header, _measurementTapChannel, _measurementTapVersion))
                        return null;
                    PlanarFftSnapshotInfo refInfo;
                    if (!ScopeTapHub.TrySnapshotPlanarFftAtEnd(header, ch, buf, _measurementTapEnd, out refInfo)
                        || refInfo.Copied != buf.Length
                        || refInfo.EndPublishedG != _measurementTapEnd
                        || !ScopeTapHub.IsPlanarFftEpochCurrent(header, _measurementTapChannel, _measurementTapVersion)
                        || !ScopeTapHub.IsPlanarFftEpochCurrent(header, ch, refInfo.EpochToken)
                        || !ReferenceEquals(header, ScopeTapHub.Current)
                        || _measurementTapSubscription != ScopeTapHub.MsoSubscriptionEpoch)
                        return null;
                    for (int i = 0; i < buf.Length; i++)
                    {
                        if (double.IsNaN(buf[i]) || double.IsInfinity(buf[i])) return null;
                    }
                    _refAlignment = TimeAlignment.SharedClockOnly(
                        "one planar acquisition store, one tap run header, one subscription epoch, one exact published boundary; "
                        + "no per-channel trigger timestamp exists");
                    return IeeePulseMetrics.ConditionWave(buf, header.SampleRateHz, SelectedDspMode());
                }

                var primary = ScopeTapHub.Channels[_measurementTapChannel];
                var reference = ScopeTapHub.Channels[ch];
                if (!primary.IsMsoSnapshotCurrent(_measurementTapVersion)) return null;
                long referenceEnd, referenceVersion;
                object referenceWindow;
                int got = reference.SnapshotLatestForMeasurement(buf, header,
                    out referenceEnd, out referenceWindow, out referenceVersion);
                // Counts and positions are necessary software checks, not a
                // common physical timestamp. Triggered channels additionally
                // need the very same producer-supplied logical window key.
                if (got != buf.Length || referenceEnd != _measurementTapEnd
                    || (string.Equals(header.Mode, "triggered", StringComparison.Ordinal)
                        && (_measurementTapWindow == null || !ReferenceEquals(referenceWindow, _measurementTapWindow)))
                    || !primary.IsMsoSnapshotCurrent(_measurementTapVersion)
                    || !reference.IsMsoSnapshotCurrent(referenceVersion)
                    || !ReferenceEquals(header, ScopeTapHub.Current)
                    || _measurementTapSubscription != ScopeTapHub.MsoSubscriptionEpoch) return null;
                // R668 (MM-12): every clause above passed, and that is
                // worth exactly what it is worth. Both rows came out of
                // ONE run header at ONE end position under ONE
                // subscription epoch, so they were digitised against the
                // same clock and no sample of one can have come from a
                // different run of the other. That buys comparable
                // INTERVALS. It does not buy an absolute skew: the host
                // never receives a per-channel trigger timestamp, so the
                // constant offset between the two front ends — probe
                // cables, input filters, the ADC's own channel-to-channel
                // delay — was never measured by anything. Constant and
                // unknown is still unknown.
                _refAlignment = TimeAlignment.SharedClockOnly(
                    "one tap run header, one subscription epoch, one end position"
                    + (string.Equals(header.Mode, "triggered", StringComparison.Ordinal)
                        ? ", one producer window" : "")
                    + "; no per-channel trigger timestamp exists");
                return IeeePulseMetrics.ConditionWave(buf, header.SampleRateHz, SelectedDspMode());
            }

            if (idx == 5)
            {
                if (_measurementSource != MeasurementSourceFile || _measurementFile == null
                    || _measurementFile.Analog == null || _measurementFile.Analog.Count < 2
                    || _measurementFileChannel < 0 || _measurementFileChannel >= _measurementFile.Analog.Count) return null;
                AnalogChannel primary = _measurementFile.Analog[_measurementFileChannel];
                int refIdx = (_measurementFileChannel + 1) % _measurementFile.Analog.Count;
                AnalogChannel aCh = _measurementFile.Analog[refIdx];
                // Unified analog records do not carry a proven shared source
                // clock. Equal lengths/rates permit an index comparison only.
                if (primary == null || aCh == null || primary.Samples == null || aCh.Samples == null
                    || primary.Samples.Length != _samples.Length || aCh.Samples.Length != _samples.Length
                    || !(primary.SampleRateHz > 0) || double.IsInfinity(primary.SampleRateHz)
                    || primary.SampleRateHz != _sampleRateHz || aCh.SampleRateHz != _sampleRateHz) return null;
                double[] scaled;
                try { scaled = DirectAnalysisIntegrity.CopyVolts(aCh); }
                catch (ArgumentException) { return null; }
                // R668 (MM-12): two rows of one unified file with equal
                // length and equal rate. The format permits a file to be
                // assembled from channels captured minutes apart, and
                // nothing in it records whether this one was, so the two
                // index grids may be compared and nothing more.
                _refAlignment = TimeAlignment.Unknown(
                    "two rows of one unified file with equal length and rate; "
                    + "the format records no common trigger or timestamp");
                return IeeePulseMetrics.ConditionWave(scaled, _sampleRateHz, SelectedDspMode());
            }

            if (idx == 6)
            {
                // Synthetic circular sample shift near -45 degrees. Rounding
                // and wrapping make this approximate for arbitrary records;
                // it is never an independently captured reference.
                IeeeSpectralReport sp = IeeePulseMetrics.AnalyzeSpectralQuality(_samples, _sampleRateHz);
                double f0 = (sp != null && sp.IsValid && sp.FundamentalHz > 0.0) ? sp.FundamentalHz : (_sampleRateHz / 64.0);
                int shiftSamples = Math.Max(1, (int)Math.Round((_sampleRateHz / f0) * (45.0 / 360.0)));
                shiftSamples %= _samples.Length;
                var delayed = new double[_samples.Length];
                for (int i = 0; i < delayed.Length; i++)
                {
                    int src = i - shiftSamples;
                    if (src < 0) src += _samples.Length;
                    delayed[i] = _samples[src] * 0.7071067811865476; // -3.01 dB reference
                }
                // R668 (MM-12): the one reference in this window whose
                // offset is not merely provable but CONSTRUCTED — this
                // code chose shiftSamples itself. Declaring it turns the
                // demo row from a shape that merely looks like a pair
                // into the suite's own end-to-end check: the lock-in's
                // reported skew must come back equal to the shift that
                // was applied, to within the floor, or the lock-in is
                // wrong. The uncertainty is the interpolated-pair floor
                // at this rate, never zero — the shift is exact in
                // SAMPLES, and a sample is not a point.
                _refAlignment = TimeAlignment.MeasuredOffset(
                    shiftSamples / _sampleRateHz,
                    TimeAlignment.PairFloorSamples / _sampleRateHz,
                    "synthetic reference: this window circularly shifted the "
                    + "primary by " + shiftSamples.ToString(CultureInfo.InvariantCulture)
                    + " sample(s) — an authored offset, not a second probe");
                return delayed;
            }
            return null;
        }

        private static void StyleStudioDockButton(Button btn, bool open, string title)
        {
            if (btn == null) return;
            btn.Content = (open ? "\u2715 " : "\u2630 ") + title;
            btn.Background = new SolidColorBrush(open
                ? Color.FromRgb(0x1E, 0x2D, 0x3D)
                : Color.FromRgb(0x23, 0x26, 0x32));
            btn.Foreground = new SolidColorBrush(open
                ? Color.FromRgb(0xD8, 0xEE, 0xFF)
                : Color.FromRgb(0x9C, 0xA8, 0xBE));
            btn.BorderBrush = new SolidColorBrush(open
                ? Color.FromRgb(0x3E, 0x6B, 0x89)
                : Color.FromRgb(0x36, 0x3C, 0x4E));
        }

        private void OnToggleLeftDock(object sender, RoutedEventArgs e)
        {
            if (LeftStudioPanel == null) return;
            bool open = LeftStudioPanel.Visibility != Visibility.Visible;
            if (!open && LeftStudioCol.ActualWidth > 40) _leftDockWidth = new GridLength(LeftStudioCol.ActualWidth);
            LeftStudioPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            LeftStudioSplitter.Visibility = LeftStudioPanel.Visibility;
            LeftSplitCol.Width = open ? GridLength.Auto : new GridLength(0);
            LeftStudioCol.Width = open ? _leftDockWidth : new GridLength(0);
            StyleStudioDockButton(LeftDockToggle, open, "Thresholds");
        }

        private void OnToggleRightDock(object sender, RoutedEventArgs e)
        {
            if (RightStudioPanel == null) return;
            bool open = RightStudioPanel.Visibility != Visibility.Visible;
            if (!open && RightStudioCol.ActualWidth > 40) _rightDockWidth = new GridLength(RightStudioCol.ActualWidth);
            RightStudioPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            RightStudioSplitter.Visibility = RightStudioPanel.Visibility;
            RightSplitCol.Width = open ? GridLength.Auto : new GridLength(0);
            RightStudioCol.Width = open ? _rightDockWidth : new GridLength(0);
            StyleStudioDockButton(RightDockToggle, open, "Hist & Log");
        }

        private void OnOverviewToggled(object sender, RoutedEventArgs e)
        {
            if (WaveChart != null && WaveOverviewCheck != null)
            {
                WaveChart.IsOverviewVisible = WaveOverviewCheck.IsChecked == true;
            }
            if (TrendChart != null && TrendOverviewCheck != null)
            {
                TrendChart.IsOverviewVisible = TrendOverviewCheck.IsChecked == true;
            }
        }

        private void OnGuidesToggled(object sender, RoutedEventArgs e)
        {
            if (_samples != null) UpdateWaveformGuides();
        }

        private void OnGateModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || _samples == null) return;
            RefreshMeasurementsOnly();
        }

        private void OnRefModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || _samples == null) return;
            RefreshMeasurementsOnly();
        }

        private void OnFitCharts(object sender, RoutedEventArgs e)
        {
            _syncingXAxes = true;
            try
            {
                WaveChart.ZoomExtents();
                TrendChart.ZoomExtents();
            }
            finally
            {
                _syncingXAxes = false;
            }
            if (IsZoomGateSelected() && _samples != null && _samples.Length >= 4)
            {
                RefreshMeasurementsOnly();
            }
        }

        private void OnWaveViewportChanged(object sender, EventArgs e)
        {
            if (_syncingXAxes || _samples == null) return;
            if (LinkTimeAxesCheck != null && LinkTimeAxesCheck.IsChecked == true && IsTimeTrendAxisSelected())
            {
                double x0, x1;
                if (WaveChart.TryGetVisibleXRange(out x0, out x1) && x1 > x0)
                {
                    _syncingXAxes = true;
                    try
                    {
                        TrendChart.SetXRange(x0, x1);
                    }
                    finally
                    {
                        _syncingXAxes = false;
                    }
                }
            }
            if (IsZoomGateSelected() && _samples.Length >= 4)
            {
                RefreshMeasurementsOnly();
            }
        }

        private void OnWaveViewFit(object sender, EventArgs e)
        {
            if (_syncingXAxes) return;
            if (LinkTimeAxesCheck != null && LinkTimeAxesCheck.IsChecked == true && IsTimeTrendAxisSelected())
            {
                _syncingXAxes = true;
                try { TrendChart.ZoomExtents(); }
                finally { _syncingXAxes = false; }
            }
            if (IsZoomGateSelected() && _samples != null && _samples.Length >= 4)
            {
                RefreshMeasurementsOnly();
            }
        }

        private void OnTrendViewportChanged(object sender, EventArgs e)
        {
            if (_syncingXAxes || _samples == null || LinkTimeAxesCheck == null || LinkTimeAxesCheck.IsChecked != true || !IsTimeTrendAxisSelected()) return;
            double x0, x1;
            if (!TrendChart.TryGetVisibleXRange(out x0, out x1) || !(x1 > x0)) return;
            _syncingXAxes = true;
            try
            {
                WaveChart.SetXRange(x0, x1);
            }
            finally
            {
                _syncingXAxes = false;
            }
            if (IsZoomGateSelected() && _samples.Length >= 4)
            {
                RefreshMeasurementsOnly();
            }
        }

        private void OnTrendViewFit(object sender, EventArgs e)
        {
            if (_syncingXAxes || LinkTimeAxesCheck == null || LinkTimeAxesCheck.IsChecked != true || !IsTimeTrendAxisSelected()) return;
            _syncingXAxes = true;
            try { WaveChart.ZoomExtents(); }
            finally { _syncingXAxes = false; }
            if (IsZoomGateSelected() && _samples != null && _samples.Length >= 4)
            {
                RefreshMeasurementsOnly();
            }
        }

        // ------------------------------------------------------------------
        // Depth mode (Samples vs Duration s / ms), Capture & ● Live Auto
        // ------------------------------------------------------------------
        private double EffectiveRefSampleRate()
        {
            int src = SourceCombo != null ? SourceCombo.SelectedIndex : 0;
            if (src >= SrcScopeCh1 && src <= SrcScopeCh4)
            {
                ScopeTapRunHeader h = ScopeTapHub.Current;
                if (h != null && h.SampleRateHz > 0) return h.SampleRateHz;
            }
            if (src == SrcJitterDemo) return DemoFs;
            if (src == SrcRingingDemo) return 1000000.0;
            if (src == SrcAdcSineDemo) return 100000.0;
            return _sampleRateHz > 0 ? _sampleRateHz : DemoFs;
        }

        private void OnDepthModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (DepthModeCombo == null || DepthBox == null || _updatingDepthUi) return;
            int newMode = DepthModeCombo.SelectedIndex;
            double fs = EffectiveRefSampleRate();
            double raw;
            if (double.TryParse((DepthBox.Text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out raw) && raw > 0 && fs > 0)
            {
                double pts = _lastDepthModeIndex == 1 ? raw * fs
                    : (_lastDepthModeIndex == 2 ? (raw * 1e-3) * fs : raw);
                pts = Math.Max(MeasurementDemo.MinimumDepth, Math.Min(4000000.0, Math.Round(pts)));
                _updatingDepthUi = true;
                try
                {
                    if (newMode == 0) DepthBox.Text = ((int)pts).ToString(CultureInfo.InvariantCulture);
                    else if (newMode == 1) DepthBox.Text = (pts / fs).ToString("0.######", CultureInfo.InvariantCulture);
                    else DepthBox.Text = ((pts / fs) * 1e3).ToString("0.###", CultureInfo.InvariantCulture);
                }
                finally { _updatingDepthUi = false; }
            }
            _lastDepthModeIndex = newMode;
        }

        private bool TryResolveRequestedSamples(double sampleRateHz, bool showErrorOnInvalid, out int want)
        {
            double raw;
            int dMode = DepthModeCombo != null ? DepthModeCombo.SelectedIndex : 0;
            if (!double.TryParse((DepthBox != null ? DepthBox.Text : "16384").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out raw) || raw <= 0)
            {
                if (showErrorOnInvalid)
                {
                    MessageBox.Show(this,
                        dMode == 0
                            ? ("Samples must be a number between " + MeasurementDemo.MinimumDepth + " and 4,000,000.")
                            : "Duration must be a positive number (s or ms).",
                        "Capture", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                want = 16384;
                return !showErrorOnInvalid;
            }
            double pts = dMode == 1 ? raw * sampleRateHz
                : (dMode == 2 ? (raw * 1e-3) * sampleRateHz : raw);
            if (dMode == 0 && (pts < MeasurementDemo.MinimumDepth || pts > 4000000))
            {
                if (showErrorOnInvalid)
                {
                    MessageBox.Show(this, "Samples must be between "
                        + MeasurementDemo.MinimumDepth.ToString(CultureInfo.InvariantCulture)
                        + " and 4,000,000.", "Capture",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                want = 16384;
                return !showErrorOnInvalid;
            }
            want = (int)Math.Max(MeasurementDemo.MinimumDepth, Math.Min(4000000.0, Math.Round(pts)));
            return true;
        }

        private void OnSourceComboChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || SourceCombo == null) return;
            int idx = SourceCombo.SelectedIndex;
            DiscardPendingStatistics();
            ResetAllStatAccumulators();
            _statisticsContext = null;
            _hasStatsTapSnapshot = false;
            if (EnfcapChannelCombo != null && idx != SrcEnfcap)
            {
                EnfcapChannelCombo.Visibility = Visibility.Collapsed;
            }
            if (idx == SrcEnfcap)
            {
                StatusText.Text = "Click Open .enfcap… (or Capture) to load an .enfcap v1 or v2 multi-channel capture file.";
            }
        }

        private void OnToggleLiveMeasure(object sender, RoutedEventArgs e)
        {
            if (_liveMeasuring)
            {
                StopLiveMeasure();
                StatusText.Text = "Live measurement stopped.";
                return;
            }

            int src = SourceCombo != null ? SourceCombo.SelectedIndex : 0;
            if (src == SrcEnfcap && SourceCombo != null)
            {
                SourceCombo.SelectedIndex = SrcScopeCh1;
            }

            _liveMeasuring = true;
            if (LiveMeasureButton != null)
            {
                LiveMeasureButton.Content = "\u25a0 Stop";
                LiveMeasureButton.Background = new SolidColorBrush(Color.FromRgb(0x6E, 0x22, 0x26));
                LiveMeasureButton.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xD8, 0xDA));
            }
            if (_liveTimer == null)
            {
                _liveTimer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher)
                {
                    Interval = TimeSpan.FromMilliseconds(250)
                };
                _liveTimer.Tick += OnLiveMeasureTick;
            }
            _liveTimer.Start();
            ExecuteSingleCapture(preserveZoomOnLive: false, interactiveErrors: false);
        }

        private void StopLiveMeasure()
        {
            _liveMeasuring = false;
            if (_liveTimer != null) _liveTimer.Stop();
            if (LiveMeasureButton != null)
            {
                LiveMeasureButton.Content = "\u25cf Live";
                LiveMeasureButton.Background = new SolidColorBrush(Color.FromRgb(0x19, 0x2B, 0x22));
                LiveMeasureButton.Foreground = new SolidColorBrush(Color.FromRgb(0x8C, 0xE9, 0x9A));
            }
        }

        private void OnLiveMeasureTick(object sender, EventArgs e)
        {
            if (!_liveMeasuring) return;
            if (_measureBusy)
            {
                _measureDropped++;
                return;
            }
            ExecuteSingleCapture(preserveZoomOnLive: true, interactiveErrors: false);
        }

        private void OnCapture(object sender, RoutedEventArgs e)
        {
            int mode = SourceCombo != null ? SourceCombo.SelectedIndex : 0;
            if (mode == SrcEnfcap)
            {
                OnOpenEnfcap(sender, e);
                return;
            }
            ExecuteSingleCapture(preserveZoomOnLive: false, interactiveErrors: true);
        }

        private void ExecuteSingleCapture(bool preserveZoomOnLive, bool interactiveErrors)
        {
            int mode = SourceCombo != null ? SourceCombo.SelectedIndex : 0;
            if (mode >= SrcScopeCh1 && mode <= SrcScopeCh4)
            {
                int ch = mode - SrcScopeCh1;
                if (!TryCaptureFromScopeTap(ch, silentIfEmpty: preserveZoomOnLive, preserveZoom: preserveZoomOnLive))
                {
                    if (!preserveZoomOnLive)
                    {
                        StatusText.Text = "Scope Live Tap (CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                            + ") has no active run — start Oscilloscope first, or choose a Demo / .enfcap source.";
                    }
                }
                return;
            }

            if (mode == SrcJitterDemo)
            {
                int want;
                if (!TryResolveRequestedSamples(DemoFs, interactiveErrors, out want)) return;
                try
                {
                    _rawSamples = MeasurementDemo.Generate(DemoFs, want);
                    _samples = _rawSamples;
                    _sampleRateHz = DemoFs;
                    _sourceLabel = "Demo 48/64 Period Jitter";
                    _measurementSource = MeasurementSourceDemo;
                }
                catch (Exception ex)
                {
                    if (interactiveErrors)
                    {
                        MessageBox.Show(this, ex.Message, "Capture failed",
                            MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                    return;
                }
                RenderFullCapture(fitWaveform: !preserveZoomOnLive, countAsCapture: true);
                StatusText.Text = "Captured " + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples (" + EngineeringFormat.Format(_samples.Length / _sampleRateHz, "s") + ") @ "
                    + EngineeringFormat.Format(_sampleRateHz, "S/s") + " — " + _sourceLabel;
                MaybeAutoLog();
                return;
            }

            if (mode == SrcRingingDemo)
            {
                int wantRing;
                if (!TryResolveRequestedSamples(1000000.0, interactiveErrors, out wantRing)) return;
                LoadSyntheticRingingDemo(wantRing, preserveZoom: preserveZoomOnLive);
                StatusText.Text = "Captured " + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples (" + EngineeringFormat.Format(_samples.Length / _sampleRateHz, "s") + ") @ "
                    + EngineeringFormat.Format(_sampleRateHz, "S/s") + " — " + _sourceLabel;
                MaybeAutoLog();
                return;
            }

            if (mode == SrcAdcSineDemo)
            {
                int wantSine;
                if (!TryResolveRequestedSamples(100000.0, interactiveErrors, out wantSine)) return;
                LoadSyntheticAdcSineDemo(wantSine, preserveZoom: preserveZoomOnLive);
                StatusText.Text = "Captured " + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples (" + EngineeringFormat.Format(_samples.Length / _sampleRateHz, "s") + ") @ "
                    + EngineeringFormat.Format(_sampleRateHz, "S/s") + " — " + _sourceLabel;
                MaybeAutoLog();
            }
        }

        private bool TryCaptureFromScopeTap(int ch, bool silentIfEmpty, bool preserveZoom)
        {
            ScopeTapRunHeader header = ScopeTapHub.Current;
            if (header == null || !(header.SampleRateHz > 0) || ch < 0 || ch >= ScopeTapHub.Channels.Length)
            {
                return false;
            }
            int tapWant;
            if (!TryResolveRequestedSamples(header.SampleRateHz, !silentIfEmpty, out tapWant)) return false;

            var buf = new double[tapWant];
            int got;
            long endWritten, snapshotVersion, populationEpoch;
            object windowId;
            long subscriptionEpoch = ScopeTapHub.MsoSubscriptionEpoch;
            bool capturedPlanar = false;
            PlanarFftSnapshotInfo planarInfo;
            if (ScopeTapHub.TrySnapshotLatestPlanarFft(header, ch, buf, out planarInfo)
                && planarInfo.Copied > 0
                && planarInfo.SampleRateHz > 0.0
                && Math.Abs(planarInfo.SampleRateHz - header.SampleRateHz)
                    <= 1e-6 * Math.Max(1.0, header.SampleRateHz))
            {
                got = planarInfo.Copied;
                endWritten = planarInfo.EndPublishedG;
                snapshotVersion = planarInfo.EpochToken;
                populationEpoch = planarInfo.EpochToken;
                windowId = null;
                capturedPlanar = true;
                for (int i = 0; i < got; i++)
                {
                    if (double.IsNaN(buf[i]) || double.IsInfinity(buf[i])) return false;
                }
            }
            else
            {
                got = ScopeTapHub.Channels[ch].SnapshotLatestForMeasurement(buf, header,
                    out endWritten, out windowId, out snapshotVersion, out populationEpoch);
            }
            // The run/rate/mode/subscription may have changed while copying.
            if (!ReferenceEquals(header, ScopeTapHub.Current)
                || subscriptionEpoch != ScopeTapHub.MsoSubscriptionEpoch) return false;
            if (got < 16)
            {
                if (!silentIfEmpty)
                {
                    StatusText.Text = "Scope Live Tap (CH" + (ch + 1).ToString(CultureInfo.InvariantCulture)
                        + ") holds " + got.ToString(CultureInfo.InvariantCulture)
                        + " samples (need >= 16) — wait for scope data or pick another source.";
                }
                return false;
            }
            if (got < buf.Length)
            {
                var trimmed = new double[got];
                Array.Copy(buf, 0, trimmed, 0, got);
                _rawSamples = trimmed;
                _samples = trimmed;
            }
            else
            {
                _rawSamples = buf;
                _samples = buf;
            }
            _sampleRateHz = header.SampleRateHz;
            _sourceLabel = "Scope Live Tap CH" + (ch + 1).ToString(CultureInfo.InvariantCulture);
            _measurementSource = MeasurementSourceTap;
            _measurementTapHeader = header;
            _measurementTapEnd = endWritten;
            _measurementTapVersion = snapshotVersion;
            _measurementTapPopulationEpoch = populationEpoch;
            _measurementTapWindow = windowId;
            _measurementTapSubscription = subscriptionEpoch;
            _measurementTapChannel = ch;
            _measurementTapIsPlanar = capturedPlanar;
            bool freshWindow = !_hasStatsTapSnapshot || _lastStatsTapRunId != header.RunId
                || _lastStatsTapChannel != ch || _lastStatsTapEnd != endWritten;
            RenderFullCapture(fitWaveform: !preserveZoom, countAsCapture: freshWindow);
            _hasStatsTapSnapshot = true;
            _lastStatsTapRunId = header.RunId;
            _lastStatsTapChannel = ch;
            _lastStatsTapEnd = endWritten;
            if (!silentIfEmpty)
            {
                StatusText.Text = "Captured " + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples (" + EngineeringFormat.Format(_samples.Length / _sampleRateHz, "s") + ") @ "
                    + EngineeringFormat.Format(_sampleRateHz, "S/s") + " — " + _sourceLabel;
            }
            MaybeAutoLog();
            return true;
        }

        private void LoadSyntheticRingingDemo(int sampleCount, bool preserveZoom)
        {
            const double fs = 1000000.0; // 1 MS/s -> 10 kHz clock (100 samples/cycle)
            const int period = 100;
            var samples = new double[sampleCount];
            double liveShift = _liveMeasuring ? (DateTime.UtcNow.Millisecond * 0.004) : 0.0;
            for (int n = 0; n < sampleCount; n++)
            {
                int k = n % period;
                double v;
                if (k < 6)
                {
                    v = 3.3 * (k / 6.0);
                }
                else if (k < 50)
                {
                    double tau = k - 6.0;
                    v = 3.3 + 0.33 * Math.Exp(-tau / 3.8) * Math.Cos(1.18 * tau + liveShift);
                }
                else if (k < 56)
                {
                    v = 3.3 * (1.0 - (k - 50.0) / 6.0);
                }
                else
                {
                    double tau = k - 56.0;
                    v = -0.264 * Math.Exp(-tau / 3.8) * Math.Cos(1.18 * tau + liveShift);
                }
                samples[n] = v;
            }
            _rawSamples = samples;
            _samples = samples;
            _sampleRateHz = fs;
            _sourceLabel = "Demo IEEE-181 3.3V Ringing Clock";
            _measurementSource = MeasurementSourceDemo;
            RenderFullCapture(fitWaveform: !preserveZoom, countAsCapture: true);
        }

        private void LoadSyntheticAdcSineDemo(int sampleCount, bool preserveZoom)
        {
            const double fs = 100000.0; // 1.015625 kHz; record coherence depends on sampleCount
            const double f0 = 1015.625;
            const double fullScaleVpp = 3.30;
            const double lsb = fullScaleVpp / 4096.0; // Ideal 12-bit ADC quantization step
            var samples = new double[sampleCount];
            double phase0 = _liveMeasuring ? (DateTime.UtcNow.Millisecond * 0.006283185) : 0.17;
            double twoPiF = 2.0 * Math.PI * f0 / fs;
            for (int n = 0; n < sampleCount; n++)
            {
                double ph = twoPiF * n + phase0;
                double analog = 1.65
                    + 1.62 * Math.Sin(ph)
                    + 0.00020 * Math.Sin(3.0 * ph + 0.4); // ~-78 dBc H3 distortion
                double code = Math.Round((analog / lsb));
                if (code < 0.0) code = 0.0;
                else if (code > 4095.0) code = 4095.0;
                samples[n] = code * lsb;
            }
            _rawSamples = samples;
            _samples = samples;
            _sampleRateHz = fs;
            _sourceLabel = "Demo IEEE-1241 12-Bit ADC Sine";
            _measurementSource = MeasurementSourceDemo;
            RenderFullCapture(fitWaveform: !preserveZoom, countAsCapture: true);
        }

        private void OnOpenEnfcap(object sender, RoutedEventArgs e)
        {
            StopLiveMeasure();
            var dlg = new OpenFileDialog
            {
                Title = "Open Analog or Unified Capture (.enfcap)",
                Filter = "ENF Capture (*.enfcap)|*.enfcap|All Files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            bool fileAccepted = false;
            try
            {
                UnifiedCapture unified = CaptureFile.LoadUnified(dlg.FileName);
                if (unified == null || unified.Analog == null || unified.Analog.Count == 0
                    || unified.Analog[0].Samples == null || unified.Analog[0].Samples.Length < 16)
                {
                    StatusText.Text = "No measurement from the file; the previous source remains displayed.";
                    MessageBox.Show(this, "This .enfcap file contains fewer than 16 analog samples. The previous source remains displayed.",
                        "Open .enfcap", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                DirectAnalysisIntegrity.RequireSupported(unified);

                _loadedUnified = unified;
                fileAccepted = true;
                _loadedFileName = Path.GetFileName(dlg.FileName);

                if (EnfcapChannelCombo != null)
                {
                    _suppressEnfcapChannelChange = true;
                    try
                    {
                        EnfcapChannelCombo.Items.Clear();
                        for (int ch = 0; ch < unified.Analog.Count; ch++)
                        {
                            string lbl = unified.Analog[ch].Name;
                            if (string.IsNullOrWhiteSpace(lbl))
                            {
                                lbl = "CH" + (ch + 1).ToString(CultureInfo.InvariantCulture);
                            }
                            EnfcapChannelCombo.Items.Add(new ComboBoxItem { Content = lbl });
                        }
                        EnfcapChannelCombo.SelectedIndex = 0;
                        EnfcapChannelCombo.Visibility = unified.Analog.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
                    }
                    finally
                    {
                        _suppressEnfcapChannelChange = false;
                    }
                }

                if (SourceCombo != null) SourceCombo.SelectedIndex = SrcEnfcap;
                LoadChannelFromUnified(0);
            }
            catch (Exception ex)
            {
                string state = fileAccepted
                    ? "File accepted, but the view failed; displayed state may be incomplete."
                    : "No measurement from this file; the previous source remains displayed.";
                StatusText.Text = state;
                MessageBox.Show(this, ex.Message + "\n\n" + state,
                    "Open .enfcap failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnEnfcapChannelChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_suppressEnfcapChannelChange || _loadedUnified == null || EnfcapChannelCombo == null) return;
            int idx = EnfcapChannelCombo.SelectedIndex;
            if (idx >= 0 && idx < _loadedUnified.Analog.Count)
            {
                try { LoadChannelFromUnified(idx); }
                catch (ArgumentException ex)
                {
                    if (ReferenceEquals(_measurementFile, _loadedUnified))
                    {
                        _suppressEnfcapChannelChange = true;
                        try { EnfcapChannelCombo.SelectedIndex = _measurementFileChannel; }
                        finally { _suppressEnfcapChannelChange = false; }
                    }
                    StatusText.Text = "Channel refused; the previous measurement remains displayed.";
                    MessageBox.Show(this, ex.Message, "Channel refused", MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }
        }

        private void LoadChannelFromUnified(int chIdx)
        {
            if (_loadedUnified == null || _loadedUnified.Analog == null || chIdx < 0 || chIdx >= _loadedUnified.Analog.Count) return;
            AnalogChannel aCh = _loadedUnified.Analog[chIdx];
            if (aCh.Samples == null || aCh.Samples.Length < 16) return;

            double[] scaled = DirectAnalysisIntegrity.CopyVolts(aCh);

            _rawSamples = scaled;
            _samples = scaled;
            _sampleRateHz = aCh.SampleRateHz > 0 ? aCh.SampleRateHz : DemoFs;
            string name = string.IsNullOrWhiteSpace(aCh.Name)
                ? ("CH" + (chIdx + 1).ToString(CultureInfo.InvariantCulture))
                : aCh.Name;
            _sourceLabel = _loadedFileName + " (" + name + ") " + DirectAnalysisIntegrity.UnverifiedLabel;
            _measurementSource = MeasurementSourceFile;
            _measurementFile = _loadedUnified;
            _measurementFileChannel = chIdx;
            DiscardPendingStatistics();
            ResetAllStatAccumulators();

            RenderFullCapture(fitWaveform: true, countAsCapture: true);
            StatusText.Text = "Loaded " + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples (" + EngineeringFormat.Format(_samples.Length / _sampleRateHz, "s") + ") @ "
                + EngineeringFormat.Format(_sampleRateHz, "S/s") + " — " + _sourceLabel;
        }

        // ------------------------------------------------------------------
        // Thresholds (S4): auto-conversion between % and V + logic presets
        // ------------------------------------------------------------------
        private void GetReferenceBounds(out double vmin, out double vmax)
        {
            if (_ieee != null && _ieee.Vamp > 1e-9 && SelectedReferenceMode() == IeeeReferenceMode.Ieee181TopBase)
            {
                vmin = _ieee.Vbase;
                vmax = _ieee.Vtop;
                return;
            }
            if (_samples != null && _samples.Length > 0)
            {
                vmin = _samples[0];
                vmax = _samples[0];
                for (int i = 1; i < _samples.Length; i++)
                {
                    if (_samples[i] < vmin) vmin = _samples[i];
                    if (_samples[i] > vmax) vmax = _samples[i];
                }
                if (vmax - vmin > 1e-9) return;
            }
            vmin = 0.0;
            vmax = 3.3;
        }

        private void OnThresholdModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ModeBox == null || LowBox == null || MidBox == null || HighBox == null || _updatingModeBoxes) return;
            int newMode = ModeBox.SelectedIndex;
            bool toAbs = newMode == 1;
            if (LowLabel != null) LowLabel.Text = toAbs ? "Low (V)" : "Low (%)";
            if (MidLabel != null) MidLabel.Text = toAbs ? "Mid (V)" : "Mid (%)";
            if (HighLabel != null) HighLabel.Text = toAbs ? "High (V)" : "High (%)";

            double l, m, h;
            if (newMode != _lastThresholdModeIndex
                && ParseBox(LowBox, out l) && ParseBox(MidBox, out m) && ParseBox(HighBox, out h))
            {
                double vmin, vmax;
                GetReferenceBounds(out vmin, out vmax);
                double span = vmax - vmin;
                if (span > 1e-9)
                {
                    _updatingModeBoxes = true;
                    try
                    {
                        if (toAbs)
                        {
                            LowBox.Text = (vmin + (l / 100.0) * span).ToString("0.####", CultureInfo.InvariantCulture);
                            MidBox.Text = (vmin + (m / 100.0) * span).ToString("0.####", CultureInfo.InvariantCulture);
                            HighBox.Text = (vmin + (h / 100.0) * span).ToString("0.####", CultureInfo.InvariantCulture);
                        }
                        else
                        {
                            double lp = Math.Max(0.1, Math.Min(99.7, 100.0 * (l - vmin) / span));
                            double mp = Math.Max(lp + 0.1, Math.Min(99.8, 100.0 * (m - vmin) / span));
                            double hp = Math.Max(mp + 0.1, Math.Min(99.9, 100.0 * (h - vmin) / span));
                            LowBox.Text = lp.ToString("0.##", CultureInfo.InvariantCulture);
                            MidBox.Text = mp.ToString("0.##", CultureInfo.InvariantCulture);
                            HighBox.Text = hp.ToString("0.##", CultureInfo.InvariantCulture);
                        }
                    }
                    finally { _updatingModeBoxes = false; }
                }
            }
            _lastThresholdModeIndex = newMode;
        }

        private void ApplyPresetBoxes(bool absolute, string low, string mid, string high)
        {
            _updatingModeBoxes = true;
            try
            {
                ModeBox.SelectedIndex = absolute ? 1 : 0;
                _lastThresholdModeIndex = ModeBox.SelectedIndex;
                if (LowLabel != null) LowLabel.Text = absolute ? "Low (V)" : "Low (%)";
                if (MidLabel != null) MidLabel.Text = absolute ? "Mid (V)" : "Mid (%)";
                if (HighLabel != null) HighLabel.Text = absolute ? "High (V)" : "High (%)";
                LowBox.Text = low;
                MidBox.Text = mid;
                HighBox.Text = high;
            }
            finally { _updatingModeBoxes = false; }
            OnApplyThresholds(this, new RoutedEventArgs());
        }

        private void OnPreset10_90(object sender, RoutedEventArgs e) { ApplyPresetBoxes(false, "10", "50", "90"); }
        private void OnPreset20_80(object sender, RoutedEventArgs e) { ApplyPresetBoxes(false, "20", "50", "80"); }
        private void OnPresetCmos18(object sender, RoutedEventArgs e) { ApplyPresetBoxes(true, "0.54", "0.90", "1.26"); }
        private void OnPresetCmos33(object sender, RoutedEventArgs e) { ApplyPresetBoxes(true, "0.99", "1.65", "2.31"); }
        private void OnPresetTtl(object sender, RoutedEventArgs e) { ApplyPresetBoxes(true, "0.8", "1.4", "2.0"); }

        private void OnApplyThresholds(object sender, RoutedEventArgs e)
        {
            bool absolute = ModeBox.SelectedIndex == 1;
            double low, mid, high;
            if (!ParseBox(LowBox, out low) || !ParseBox(MidBox, out mid) || !ParseBox(HighBox, out high))
            {
                MessageBox.Show(this, "Thresholds (Low, Mid, High) must be valid numbers.", "Thresholds",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                _thresholds = absolute
                    ? ThresholdSet.Absolute(low, mid, high)
                    : ThresholdSet.Relative(low, mid, high);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Thresholds refused",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            if (_samples != null)
            {
                RefreshMeasurementsOnly();
                StatusText.Text = "Applied thresholds ("
                    + (absolute ? "Absolute V" : "Relative %") + ": "
                    + low.ToString("0.###", CultureInfo.InvariantCulture) + " / "
                    + mid.ToString("0.###", CultureInfo.InvariantCulture) + " / "
                    + high.ToString("0.###", CultureInfo.InvariantCulture) + ") — IEEE 181/1057 metrics, histograms & trend updated.";
            }
            else
            {
                StatusText.Text = "Thresholds armed — capture or open a waveform to measure.";
            }
        }

        private static bool ParseBox(TextBox box, out double value)
        {
            return double.TryParse((box.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value);
        }

        private void UpdateWaveformGuides()
        {
            if (WaveChart == null || _samples == null || _samples.Length == 0) return;
            WaveChart.ClearMarkers();
            if (ThresholdGuidesCheck != null && ThresholdGuidesCheck.IsChecked != true) return;

            double lo, mid, hi;
            if (_ieee != null)
            {
                lo = _ieee.ResolvedLowVolts;
                mid = _ieee.ResolvedMidVolts;
                hi = _ieee.ResolvedHighVolts;
            }
            else
            {
                double vmin, vmax;
                GetReferenceBounds(out vmin, out vmax);
                _thresholds.Levels(vmin, vmax, out lo, out mid, out hi);
            }
            WaveChart.SetHorizontalGuides(
                new double[] { mid, lo, hi },
                new string[]
                {
                    "Mid " + FormatVolts(mid) + " V",
                    "Low " + FormatVolts(lo) + " V",
                    "High " + FormatVolts(hi) + " V"
                },
                new bool[] { true, false, true });
        }

        // ------------------------------------------------------------------
        // Render — Waveform + Single-Pass IEEE 181 / 1057 / JEDEC Engine
        // ------------------------------------------------------------------
        private void ResolveGateSampleSpan(out int startIdx, out int endIdx)
        {
            startIdx = 0;
            endIdx = (_samples != null && _samples.Length > 0) ? (_samples.Length - 1) : 0;
            if (_samples == null || _samples.Length < 4 || !IsZoomGateSelected()) return;

            double t0, t1;
            if (WaveChart != null && WaveChart.TryGetVisibleXRange(out t0, out t1) && t1 > t0 && _sampleRateHz > 0)
            {
                int s0 = (int)Math.Floor(t0 * _sampleRateHz);
                int s1 = (int)Math.Ceiling(t1 * _sampleRateHz);
                if (s0 < 0) s0 = 0;
                if (s1 > _samples.Length - 1) s1 = _samples.Length - 1;
                if (s1 - s0 >= 3)
                {
                    startIdx = s0;
                    endIdx = s1;
                }
            }
        }

        private void RenderFullCapture(bool fitWaveform, bool countAsCapture = false)
        {
            if (_rawSamples != null && _rawSamples.Length > 0)
            {
                _samples = IeeePulseMetrics.ConditionWave(_rawSamples, _sampleRateHz, SelectedDspMode());
            }
            if (_samples == null || _samples.Length == 0) return;

            _refSamples = ResolveReferenceWave();

            // The old DeepMeasure result was never read here. Scope retains
            // its separate DeepMeasure path; this view computes IEEE below.
            _syncingXAxes = true;
            try
            {
                WaveChart.SetLineData(0, _samples, _sampleRateHz, Math.Max(ChartMaxPoints, Math.Min(262144, _samples.Length)));
                if (_refSamples != null && _refSamples.Length >= 16)
                {
                    WaveChart.SetLineData(1, _refSamples, _sampleRateHz, Math.Max(ChartMaxPoints, Math.Min(262144, _refSamples.Length)));
                    WaveChart.SetLineVisible(1, true);
                }
                else
                {
                    WaveChart.ClearLine(1);
                    WaveChart.SetLineVisible(1, false);
                }
                if (fitWaveform)
                {
                    WaveChart.ZoomExtents();
                }
            }
            finally
            {
                _syncingXAxes = false;
            }

            RefreshMeasurementsOnly(countAsCapture);
        }

        /// <summary>R666 (MM-08): THE ANALYSIS LEAVES THE UI THREAD.
        ///
        /// Four unbounded passes ran inside the handler that asked for
        /// them -- the IEEE pulse analysis, the spectral quality FFT, the
        /// four-parameter sine fit and the two-channel correlation -- and
        /// the Live button fires all four on a 250 ms DispatcherTimer. A
        /// tick that takes longer than 250 ms does not get skipped by a
        /// DispatcherTimer; the next one is already queued, so the window
        /// stops answering the mouse and the queue only grows. Changing a
        /// threshold or the gate ran the same four passes synchronously.
        ///
        /// Now they run on a worker, with R282i's generation guard, and a
        /// live tick that arrives while a pass is still running is DROPPED
        /// and COUNTED rather than queued -- a measurement the operator
        /// never sees is not worth the freeze, but pretending it did not
        /// happen is worse.</summary>
        private void RefreshMeasurementsOnly(bool countAsCapture = false)
        {
            if (_samples == null || _samples.Length < 4) return;

            int gateStart, gateEnd;
            ResolveGateSampleSpan(out gateStart, out gateEnd);
            IeeeReferenceMode refMode = SelectedReferenceMode();
            bool restartWithCurrent = ObserveStatisticsContext(gateStart, gateEnd, refMode);
            if (countAsCapture || restartWithCurrent)
                _pendingStatsRawSamples = _rawSamples;
            else if (!ReferenceEquals(_pendingStatsRawSamples, _rawSamples))
                _pendingStatsRawSamples = null;
            countAsCapture = _pendingStatsRawSamples != null
                && ReferenceEquals(_pendingStatsRawSamples, _rawSamples);
            long statisticsEpoch = _statisticsResetEpoch;

            if (_measureBusy)
            {
                // A pass is in flight. Supersede it rather than queue
                // behind it, and say so when the drops are the live
                // timer's rather than the operator's.
                _measureDropped++;
            }
            int generation = ++_measureGeneration;
            // A settings refresh of the same captured samples supersedes
            // the old pass, but should still deliver its pending auto-log.
            if (_autoLogGeneration >= 0)
            {
                if (ReferenceEquals(_autoLogSamples, _samples)) _autoLogGeneration = generation;
                else { _autoLogGeneration = -1; _autoLogSamples = null; }
            }
            double[] samples = _samples;
            double[] reference = _refSamples;
            // R668 (MM-12): flattened with the samples it describes. The
            // worker must not reach back for _refAlignment — by the time
            // it runs, the operator may have picked another reference,
            // and a claim about channel 2 pinned onto channel 3's numbers
            // is worse than no claim at all.
            TimeAlignment refAlignment = _refAlignment;
            double rate = _sampleRateHz;
            ThresholdSet thresholds = _thresholds;
            bool whole = gateStart == 0 && gateEnd == samples.Length - 1;
            _measureBusy = true;
            System.Threading.Tasks.Task.Run(delegate
            {
                try
                {
                    IeeePulseReport ieee;
                    IeeeSpectralReport spectral;
                    if (whole)
                    {
                        ieee = IeeePulseMetrics.Analyze(samples, rate, thresholds, refMode);
                        spectral = ieee.NonFiniteSamples == 0
                            ? IeeePulseMetrics.AnalyzeSpectralQuality(samples, rate) : null;
                    }
                    else
                    {
                        ieee = IeeePulseMetrics.Analyze(samples, rate, gateStart, gateEnd, thresholds, refMode);
                        spectral = ieee.NonFiniteSamples == 0
                            ? IeeePulseMetrics.AnalyzeSpectralQuality(samples, rate, gateStart, gateEnd) : null;
                    }
                    double hint = (ieee != null && !double.IsNaN(ieee.MeanFrequencyHz) && ieee.MeanFrequencyHz > 0.0)
                        ? ieee.MeanFrequencyHz
                        : ((spectral != null && spectral.IsValid) ? spectral.FundamentalHz : double.NaN);
                    IeeeSineFitReport sine = IeeePulseMetrics.AnalyzeSineFit(samples, rate, gateStart, gateEnd, hint);
                    IeeeDualChannelReport dual = (reference != null && reference.Length >= 16)
                        ? IeeePulseMetrics.AnalyzeDualChannel(samples, reference, rate, gateStart, gateEnd, hint, refAlignment)
                        : null;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        ApplyMeasurementPass(generation, ieee, spectral, sine, dual,
                            gateStart, gateEnd, countAsCapture, restartWithCurrent, statisticsEpoch);
                    }));
                }
                catch (Exception ex)
                {
                    string message = ex.Message;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (generation != _measureGeneration) return;
                        _measureBusy = false;
                        _ieee = null;
                        _spectral = null;
                        _sineFit = null;
                        _dualChannel = null;
                        _autoLogGeneration = -1;
                        _autoLogSamples = null;
                        _pendingStatsRawSamples = null;
                        if (StatusText != null) StatusText.Text = "Analysis failed: " + message;
                    }));
                }
            });
        }

        /// <summary>R666 (MM-08): the delivery. A superseded pass draws
        /// nothing: the capture, the gate or the thresholds it answered
        /// about are no longer the ones on screen.</summary>
        private void ApplyMeasurementPass(int generation,
            IeeePulseReport ieee, IeeeSpectralReport spectral,
            IeeeSineFitReport sine, IeeeDualChannelReport dual,
            int gateStart, int gateEnd, bool countAsCapture, bool restartWithCurrent, long statisticsEpoch)
        {
            if (generation != _measureGeneration) return;
            _measureBusy = false;
            _ieee = ieee;
            _spectral = spectral;
            _sineFit = sine;
            _dualChannel = dual;
            if (_autoLogGeneration == generation)
            {
                _autoLogGeneration = -1;
                _autoLogSamples = null;
                AppendCurrentMeasurementsToLog(showErrorDialog: false);
            }

            UpdateWaveformGuides();
            UpdateLeftMeasurements(_ieee, _spectral);
            UpdateRainflow(gateStart, gateEnd);
            UpdateHistograms(gateStart, gateEnd);
            // A changed analysis contract starts a new population with the
            // currently displayed capture once; redraws do not add it again.
            // Explicit Reset leaves all accumulators empty and therefore is
            // not undone by a subsequent settings-only refresh.
            if (statisticsEpoch == _statisticsResetEpoch && (countAsCapture || restartWithCurrent))
            {
                _pendingStatsRawSamples = null;
                AccumulateCaptureStatistics();
            }
            UpdateCaptureStatsCard();
            RefreshLogReadout();
            UpdateTrend();
            // R709 (audit v2-3, M2 -- R707's defect class in the window
            // R707 did not audit): this note is REBUILT, never appended.
            // Before R709 every applied pass concatenated it onto whatever
            // StatusText already held, and ApplyMeasurementPass runs on
            // every live tick (250 ms), so once a single pass had been
            // superseded the line grew by ~110 characters a tick with no
            // ceiling -- an unbounded TextBlock, and a sentence the reader
            // sees repeated instead of counted. The previous note is
            // remembered and removed first, so the base sentence stays
            // whatever its real writer set.
            if (StatusText != null)
            {
                string statusBase = StatusText.Text ?? string.Empty;
                if (_measureDropNote.Length > 0
                    && statusBase.EndsWith(_measureDropNote, StringComparison.Ordinal))
                {
                    statusBase = statusBase.Substring(0, statusBase.Length - _measureDropNote.Length);
                }
                _measureDropNote = _measureDropped > 0
                    ? " \u00b7 " + _measureDropped.ToString("N0", CultureInfo.InvariantCulture)
                        + " analysis pass(es) skipped or superseded before they finished."
                    : string.Empty;
                StatusText.Text = statusBase + _measureDropNote;
            }
        }

        private bool ObserveStatisticsContext(int gateStart, int gateEnd, IeeeReferenceMode referenceMode)
        {
            bool tap = _measurementSource == MeasurementSourceTap && _measurementTapHeader != null;
            bool file = _measurementSource == MeasurementSourceFile;
            var next = new StatisticsContext
            {
                Source = _measurementSource,
                Channel = tap ? _measurementTapChannel : (file ? _measurementFileChannel : -1),
                RunId = tap ? _measurementTapHeader.RunId : 0,
                TapEpoch = tap ? _measurementTapPopulationEpoch : 0,
                Subscription = tap ? _measurementTapSubscription : 0,
                File = file ? _measurementFile : null,
                Label = _sourceLabel,
                Rate = _sampleRateHz,
                SampleCount = _samples.Length,
                GateStart = gateStart,
                GateEnd = gateEnd,
                Dsp = SelectedDspMode(),
                Reference = referenceMode,
                Absolute = _thresholds.IsAbsolute,
                Low = _thresholds.Low,
                Mid = _thresholds.Mid,
                High = _thresholds.High
            };
            bool changed = _statisticsContext != null && !_statisticsContext.SameAs(next);
            bool hadPopulation = false;
            if (changed)
            {
                for (int i = 0; i < _statAccums.Length; i++)
                    hadPopulation |= _statAccums[i].Count > 0;
                ResetAllStatAccumulators();
            }
            _statisticsContext = next;
            return changed && hadPopulation;
        }

        private void ResetAllStatAccumulators()
        {
            for (int i = 0; i < _statAccums.Length; i++)
            {
                _statAccums[i].Reset();
            }
            UpdateCaptureStatsCard();
        }

        private void DiscardPendingStatistics()
        {
            unchecked { _statisticsResetEpoch++; }
            _pendingStatsRawSamples = null;
        }

        private void OnResetCaptureStats(object sender, RoutedEventArgs e)
        {
            DiscardPendingStatistics();
            ResetAllStatAccumulators();
            // Reset really means N=0. The next NEW tap window or explicit
            // demo/file analysis begins the population; the displayed old
            // result is not silently pushed a second time.
            StatusText.Text = "Measurement-window statistics reset; the next new window starts N at 1.";
        }

        private void OnStatsMetricChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateCaptureStatsCard();
        }

        private void AccumulateCaptureStatistics()
        {
            // Partial gates have finite-only block moments, not a complete
            // capture. Do not silently mix them into complete-window history.
            if (_ieee == null || _ieee.NonFiniteSamples != 0) return;
            _statAccums[0].Push(_ieee.MeanFrequencyHz);
            _statAccums[1].Push(_ieee.MeanPeriodSeconds);
            _statAccums[2].Push(double.IsNaN(_ieee.MeanDuty) ? double.NaN : (_ieee.MeanDuty * 100.0));
            _statAccums[3].Push(_ieee.MeanRiseSeconds);
            _statAccums[4].Push(_ieee.MeanFallSeconds);
            _statAccums[5].Push(_ieee.Vpp);
            _statAccums[6].Push(double.IsNaN(_ieee.CycleRms) ? _ieee.Rms : _ieee.CycleRms);
            _statAccums[7].Push(_ieee.AcRms);
            _statAccums[8].Push(_ieee.OvershootPosPercent);
            _statAccums[9].Push(_ieee.TieRmsSeconds);
            _statAccums[10].Push(_ieee.C2CJitterRmsSeconds);
            if (_spectral != null && _spectral.IsValid)
            {
                _statAccums[11].Push(_spectral.SinadDb);
                _statAccums[12].Push(_spectral.Enob);
            }
        }

        private static string FormatStatMetricValue(int idx, double val)
        {
            if (double.IsNaN(val) || double.IsInfinity(val)) return "—";
            switch (idx)
            {
                case 0: return EngineeringFormat.Format(val, "Hz");
                case 1:
                case 3:
                case 4:
                case 9:
                case 10: return FormatSeconds(Math.Abs(val));
                case 2:
                case 8: return val.ToString("0.###", CultureInfo.InvariantCulture) + " %";
                case 5: return EngineeringFormat.Format(val, "Vpp");
                case 6: return EngineeringFormat.Format(val, "Vrms");
                case 7: return EngineeringFormat.Format(val, "V");
                case 11: return val.ToString("0.##", CultureInfo.InvariantCulture) + " dB";
                case 12: return val.ToString("0.###", CultureInfo.InvariantCulture) + " bits";
                default: return val.ToString("0.#####", CultureInfo.InvariantCulture);
            }
        }

        private void UpdateCaptureStatsCard()
        {
            if (CaptureStatsText == null) return;
            int idx = StatsMetricCombo != null ? StatsMetricCombo.SelectedIndex : 0;
            if (idx < 0 || idx >= _statAccums.Length) idx = 0;
            WelfordMetricAccumulator acc = _statAccums[idx];
            if (acc.Count <= 0)
            {
                CaptureStatsText.Text = "N = 0 valid analyzed windows for selected metric\r\n"
                    + "Reset or no valid current value; the next eligible window starts N at 1.";
                return;
            }
            double span = acc.Max - acc.Min;
            CaptureStatsText.Text = "N = " + acc.Count.ToString("N0", CultureInfo.InvariantCulture)
                + "  \u00b7  Now " + FormatStatMetricValue(idx, acc.Last)
                + "\r\n\u03bc = " + FormatStatMetricValue(idx, acc.Mean)
                + "  \u00b7  \u03c3 (population) = " + FormatStatMetricValue(idx, acc.StdDev)
                + "\r\nMin " + FormatStatMetricValue(idx, acc.Min)
                + "  \u00b7  Max " + FormatStatMetricValue(idx, acc.Max)
                + " (\u0394 " + FormatStatMetricValue(idx, span) + ")"
                + "\r\nNew settings start a population with the current window once; live windows may overlap.";
        }

        private void UpdateLeftMeasurements(IeeePulseReport r, IeeeSpectralReport s)
        {
            if (r == null) return;

            string refDesc = _thresholds.IsAbsolute
                ? "absolute V"
                : (r.IsBimodal && SelectedReferenceMode() == IeeeReferenceMode.Ieee181TopBase
                    ? ("IEEE-181 Vbase..Vtop " + FormatVolts(r.Vbase) + ".." + FormatVolts(r.Vtop) + " V")
                    : ("excursion " + FormatVolts(r.Vmin) + ".." + FormatVolts(r.Vmax) + " V"));

            LevelsText.Text = "Low " + FormatVolts(r.ResolvedLowVolts) + " V · Mid "
                + FormatVolts(r.ResolvedMidVolts) + " V · High " + FormatVolts(r.ResolvedHighVolts)
                + " V (" + refDesc + ")"
                + (r.NonFiniteSamples > 0
                    ? " — partial gate: " + r.NonFiniteSamples.ToString(CultureInfo.InvariantCulture)
                      + " non-finite sample(s); moments use " + r.ValidSamples.ToString(CultureInfo.InvariantCulture)
                      + " finite sample(s), timing unavailable"
                    : "");

            if (FreqText != null)
            {
                FreqText.Text = double.IsNaN(r.MeanFrequencyHz)
                    ? "—"
                    : EngineeringFormat.Format(r.MeanFrequencyHz, "Hz");
            }
            if (PeriodText != null) PeriodText.Text = FormatSeconds(r.MeanPeriodSeconds);
            if (DutyText != null)
            {
                DutyText.Text = double.IsNaN(r.MeanDuty)
                    ? "—"
                    : (r.MeanDuty * 100.0).ToString("0.###", CultureInfo.InvariantCulture) + " %";
            }
            // R646/MM-01: every edge panel says which wave it is describing.
            // On a conditioned wave the transition, the ringing and the
            // jitter are the FILTER's properties, not the signal's.
            ConditionedMetricFloorReport floor =
                ConditionedMetricFloor.Measure(SelectedDspMode(), _sampleRateHz);
            bool edgeIsFilter = ConditionedMetricFloor.RiseIsTheFilters(floor, r.MeanRiseSeconds);
            if (RiseText != null)
            {
                RiseText.Text = FormatSeconds(r.MeanRiseSeconds)
                    + (edgeIsFilter ? "  \u2248 filter" : "");
                RiseText.ToolTip = ConditionedMetricFloor.EdgeNote(floor, r.MeanRiseSeconds);
            }
            if (FallText != null)
            {
                FallText.Text = FormatSeconds(r.MeanFallSeconds)
                    + (ConditionedMetricFloor.RiseIsTheFilters(floor, r.MeanFallSeconds)
                        ? "  \u2248 filter" : "");
                FallText.ToolTip = ConditionedMetricFloor.EdgeNote(floor, r.MeanFallSeconds);
            }

            if (SlewRateText != null)
            {
                SlewRateText.Text = "+" + FormatSlewRate(r.MeanRisingSlewVoltsPerSec)
                    + "  /  −" + FormatSlewRate(r.MeanFallingSlewVoltsPerSec);
            }
            if (PosWidthText != null)
            {
                PosWidthText.Text = FormatSeconds(r.MeanPositiveWidthSeconds)
                    + "  /  " + FormatSeconds(r.MeanNegativeWidthSeconds);
            }
            if (NegWidthText != null) NegWidthText.Text = FormatSeconds(r.MeanNegativeWidthSeconds);

            if (VppText != null)
            {
                VppText.Text = EngineeringFormat.Format(r.Vpp, "Vpp")
                    + " [" + FormatVolts(r.Vmin) + " .. " + FormatVolts(r.Vmax) + " V]";
            }
            if (StateLevelsText != null)
            {
                StateLevelsText.Text = "Top " + FormatVolts(r.Vtop) + " V · Base " + FormatVolts(r.Vbase)
                    + " V (Vamp " + FormatVolts(r.Vamp) + " V)";
            }
            if (OvershootText != null)
            {
                OvershootText.Text = "+" + FormatPercent(r.OvershootPosPercent)
                    + "  /  −" + FormatPercent(r.OvershootNegPercent)
                    + (floor.FabricatesRinging ? "  (filter rings \u00b1"
                        + floor.StepOvershootPercent.ToString("0.00", CultureInfo.InvariantCulture)
                        + "%)" : "");
                OvershootText.ToolTip = ConditionedMetricFloor.RingingNote(floor);
            }
            if (MeanRmsText != null)
            {
                MeanRmsText.Text = EngineeringFormat.Format(r.Mean, "V")
                    + "  /  " + EngineeringFormat.Format(r.Rms, "Vrms");
            }
            if (AcRmsCrestText != null)
            {
                AcRmsCrestText.Text = EngineeringFormat.Format(r.AcRms, "V\u03c3")
                    + "  ·  CF " + (double.IsNaN(r.CrestFactor)
                        ? "—"
                        : r.CrestFactor.ToString("0.###", CultureInfo.InvariantCulture));
            }
            if (CycleMomentsText != null)
            {
                CycleMomentsText.Text = (double.IsNaN(r.CycleMean) || double.IsNaN(r.CycleRms))
                    ? "need \u2265 1 cycle"
                    : (EngineeringFormat.Format(r.CycleMean, "V")
                        + "  /  " + EngineeringFormat.Format(r.CycleRms, "Vrms"));
            }
            if (PulseAreaText != null)
            {
                PulseAreaText.Text = (double.IsNaN(r.CycleAcRms) || double.IsNaN(r.PulseAreaVoltSeconds))
                    ? "—"
                    : (EngineeringFormat.Format(r.CycleAcRms, "V\u03c3")
                        + "  \u00b7  " + EngineeringFormat.Format(r.PulseAreaVoltSeconds, "V\u00b7s"));
            }
            if (JitterText != null)
            {
                if (r.CycleCount < 2 || double.IsNaN(r.PeriodJitterRmsSeconds))
                {
                    JitterText.Text = r.CycleCount == 1 ? "need \u2265 2 cycles" : "—";
                }
                else
                {
                    JitterText.Text = FormatJitterSummary(r)
                        + (floor.EdgeMetricsAreFilterLimited ? "  \u00b7 conditioned" : "");
                }
                JitterText.ToolTip = ConditionedMetricFloor.JitterNote(floor);
            }
            if (CycleSummaryText != null)
            {
                double t0 = r.StartIndex / _sampleRateHz;
                double t1 = r.EndIndex / _sampleRateHz;
                string gateTag = IsZoomGateSelected()
                    ? ("Zoom [" + FormatSeconds(t0) + ".." + FormatSeconds(t1) + "]")
                    : ("Full (" + FormatSeconds(Math.Max(0.0, t1 - t0)) + ")");
                CycleSummaryText.Text = r.CycleCount.ToString("N0", CultureInfo.InvariantCulture)
                    + " cyc · " + r.SampleCount.ToString("N0", CultureInfo.InvariantCulture)
                    + " pts · " + gateTag;
            }

            if (SinadEnobText != null)
            {
                if (s == null || !s.IsValid)
                {
                    SinadEnobText.Text = "need \u2265 64 AC samples";
                    if (ThdSnrText != null) ThdSnrText.Text = "—";
                    if (SfdrSpurText != null) SfdrSpurText.Text = "—";
                    if (SpectralMetaText != null) SpectralMetaText.Text = "—";
                }
                else
                {
                    SinadEnobText.Text = s.SinadDb.ToString("0.##", CultureInfo.InvariantCulture)
                        + " dB  \u00b7  " + s.Enob.ToString("0.##", CultureInfo.InvariantCulture) + " bits (input amplitude; not FS-corrected)";
                    if (ThdSnrText != null)
                    {
                        string thdStr = s.ThdDb <= -135.0
                            ? "< -135 dB"
                            : (s.ThdDb.ToString("0.#", CultureInfo.InvariantCulture) + " dB ("
                                + s.ThdPercent.ToString("0.####", CultureInfo.InvariantCulture) + "%)");
                        ThdSnrText.Text = thdStr + "  \u00b7  SNR " + s.SnrDb.ToString("0.#", CultureInfo.InvariantCulture) + " dB";
                    }
                    if (SfdrSpurText != null)
                    {
                        SfdrSpurText.Text = s.SfdrDb.ToString("0.#", CultureInfo.InvariantCulture)
                            + " dBc @ " + EngineeringFormat.Format(s.SpurHz, "Hz");
                    }
                    if (SpectralMetaText != null)
                    {
                        SpectralMetaText.Text = "f\u2080 " + EngineeringFormat.Format(s.FundamentalHz, "Hz")
                            + " \u00b7 " + s.FftLength.ToString("N0", CultureInfo.InvariantCulture) + "-pt BH4";
                    }
                }
            }

            // ---- R183: AC/DC Power, Step Settling, IEEE 1057 4-Param Sine-Fit & Dual-CH Transfer ----
            if (SettlingTimeText != null)
            {
                SettlingTimeText.Text = double.IsNaN(r.SettlingTime2PctSeconds)
                    ? "— (no settled step)"
                    : FormatSeconds(r.SettlingTime2PctSeconds);
            }
            if (RippleFactorText != null)
            {
                RippleFactorText.Text = double.IsNaN(r.RippleFactorPercent)
                    ? "AC-centered (Vdc \u2248 0 V)"
                    : ("\u03b3 " + r.RippleFactorPercent.ToString("0.###", CultureInfo.InvariantCulture)
                        + "% rms  \u00b7  " + r.RipplePpPercent.ToString("0.##", CultureInfo.InvariantCulture) + "% pp");
            }
            if (FormFactorDriftText != null)
            {
                string kfStr = double.IsNaN(r.FormFactor)
                    ? "kf —"
                    : ("kf " + r.FormFactor.ToString("0.####", CultureInfo.InvariantCulture));
                string driftStr = EngineeringFormat.Format(r.DcDriftVoltsPerSec, "V/s");
                FormFactorDriftText.Text = kfStr + "  \u00b7  Drift " + driftStr;
            }
            if (SineFitText != null)
            {
                if (_sineFit == null || !_sineFit.IsValid)
                {
                    SineFitText.Text = "—";
                }
                else
                {
                    SineFitText.Text = EngineeringFormat.Format(_sineFit.AmplitudePeak, "Vpk")
                        + " \u2220" + _sineFit.PhaseDeg.ToString("0.##", CultureInfo.InvariantCulture) + "\u00b0"
                        + " \u00b7 " + _sineFit.SinadDb.ToString("0.#", CultureInfo.InvariantCulture) + " dB ("
                        + _sineFit.Enob.ToString("0.##", CultureInfo.InvariantCulture) + "b input amplitude; not FS-corrected)";
                }
            }
            if (DualChannelText != null)
            {
                int refSel = RefChannelCombo != null ? RefChannelCombo.SelectedIndex : 0;
                if (refSel <= 0)
                {
                    DualChannelText.Text = "Select Ref above";
                }
                else if (_dualChannel == null || !_dualChannel.IsValid)
                {
                    DualChannelText.Text = "Ref unavailable or source/window/rate mismatch";
                }
                else
                {
                    string phiStr = double.IsNaN(_dualChannel.PhaseDiffDeg)
                        ? "\u0394\u03c6 —"
                        : ("\u0394\u03c6 " + _dualChannel.PhaseDiffDeg.ToString("+0.##;-0.##;0", CultureInfo.InvariantCulture) + "\u00b0");
                    // R668 (MM-07): the skew is printed only when the
                    // alignment licenses an absolute interval AND the
                    // number clears its own floor. Otherwise the reason
                    // is printed in its place — the phase difference
                    // above is still a true statement about the two
                    // index grids, and stays.
                    string dtStr;
                    if (double.IsNaN(_dualChannel.SkewSeconds)) dtStr = "";
                    else if (!_dualChannel.SkewIsAbsolute)
                        dtStr = " (\u0394t WITHHELD: skew not measurable from this pair)";
                    else if (!_dualChannel.SkewIsResolvable)
                        dtStr = " (\u0394t BELOW FLOOR \u00b1"
                            + FormatSeconds(_dualChannel.SkewFloorSeconds) + ")";
                    else
                        dtStr = " (" + (_dualChannel.SkewSeconds >= 0 ? "+" : "\u2212")
                            + FormatSeconds(Math.Abs(_dualChannel.SkewSeconds))
                            + " \u00b1" + FormatSeconds(_dualChannel.SkewFloorSeconds) + ")";
                    string gainStr = double.IsNaN(_dualChannel.GainDb)
                        ? ""
                        : (" \u00b7 " + _dualChannel.GainDb.ToString("+0.##;-0.##;0.00", CultureInfo.InvariantCulture) + " dB");
                    string corrStr = double.IsNaN(_dualChannel.CorrelationR)
                        ? ""
                        : (" \u00b7 r=" + _dualChannel.CorrelationR.ToString("0.###", CultureInfo.InvariantCulture));
                    // R668 (MS-10): the withheld case is not one case.
                    // A shared clock buys INTERVALS -- period, jitter,
                    // the correlation coefficient printed two lines up,
                    // every figure that compares one span against
                    // another -- and buys nothing about which channel
                    // came first. No common axis at all buys neither.
                    // Collapsing the two into one blank skew teaches the
                    // operator that a missing number always means the
                    // same thing, and here it does not: in the first
                    // case r= is a measurement and in the second it is
                    // an artefact of two unrelated records being the
                    // same length.
                    string reach = "";
                    if (!_dualChannel.SkewIsAbsolute)
                    {
                        reach = _dualChannel.Alignment.RelativeTimingIsMeasurable
                            ? " \u00b7 intervals comparable, origin not"
                            : " \u00b7 NO COMMON TIME AXIS \u2014 r= and \u0394\u03c6 are not measurements of this pair";
                    }
                    // R668 (MM-12): the evidence sentence comes from the
                    // match test that ran, not from which row of a combo
                    // box is selected.
                    string evidence = " · " + _dualChannel.Alignment.Describe();
                    // R668 (MM-07): and the ambiguity nobody ever
                    // declared. The skew is recovered from a phase
                    // wrapped into (-180, +180], so whole reference
                    // periods are invisible to it: a pair skewed by 1.25
                    // periods reads as 0.25 of one. Printed only when a
                    // skew was printed, because only then can it mislead.
                    string ambiguity = (_dualChannel.SkewIsResolvable
                        && !double.IsNaN(_dualChannel.SkewAmbiguityPeriodSeconds))
                        ? (" · modulo " + FormatSeconds(_dualChannel.SkewAmbiguityPeriodSeconds)
                            + " (whole cycles are not observable in a wrapped phase)")
                        : "";
                    string floorNote = (!double.IsNaN(_dualChannel.PhaseFloorDeg))
                        ? (" · phase floor ±"
                            + _dualChannel.PhaseFloorDeg.ToString("0.##", CultureInfo.InvariantCulture) + "°")
                        : "";
                    DualChannelText.Text = phiStr + dtStr + gainStr + corrStr
                        + floorNote + ambiguity + reach + evidence;
                }
            }
        }

        // ------------------------------------------------------------------
        // R195: Cached Rainflow Fatigue Count (ASTM E1049 four-point extraction)
        // ------------------------------------------------------------------
        private void UpdateRainflow(int gateStart, int gateEnd)
        {
            if (RainflowText == null) return;
            if (_samples == null || _samples.Length == 0)
            {
                RainflowText.Text = "no capture yet";
                return;
            }
            if (gateStart < 0 || gateEnd < gateStart || gateEnd >= _samples.Length)
            {
                RainflowText.Text = "Refused: Rainflow gate is outside the capture.";
                return;
            }
            int len = gateEnd - gateStart + 1;
            if (len < 3)
            {
                RainflowText.Text = "no capture yet (Rainflow needs at least 3 points)";
                return;
            }
            if (ReferenceEquals(_rainflowRef, _samples) && _rainflowStart == gateStart && _rainflowEnd == gateEnd)
            {
                return;
            }
            _rainflowRef = _samples;
            _rainflowStart = gateStart;
            _rainflowEnd = gateEnd;

            if (len > MaxRainflowScanSamples)
            {
                RainflowText.Text = "Refused: gate exceeds the full-rate Rainflow scan limit ("
                    + MaxRainflowScanSamples.ToString(CultureInfo.InvariantCulture)
                    + " samples); narrow the gate. No samples were skipped to compute a result.";
                return;
            }
            try
            {
                // Scan the complete gated waveform and retain its actual turning
                // points. Refuse excess reversals; never invent a stride-based
                // fatigue count or silently drop an isolated spike/NaN.
                // R667 (MM-11): the ungated count first - it is the exact
                // ASTM four-point extraction and nothing may change it.
                //
                // WHAT CHANGED IS THE REFUSAL. "Too many reversals;
                // narrow the gate" is sound advice when the record really
                // holds that many cycles and useless advice when the
                // reversals are ADC dither on a slow ramp: narrowing the
                // gate removes real cycles and leaves the noise, so the
                // user narrows and narrows and never gets an answer. A
                // record can hold a hundred thousand "reversals" and a
                // dozen cycles. When the ceiling fires we therefore
                // MEASURE the record's own sample-to-sample jitter and
                // retry with an amplitude gate of twice that scale -- and
                // we say so on the face of the result, with the gate in
                // volts and the number of turns it absorbed, because a
                // filtered count that does not declare its filter is a
                // different defect, not a fix.
                RainflowReport r;
                try
                {
                    r = RainflowAnalysis.AnalyzeBounded(_samples, gateStart, len, MaxRainflowSamples);
                }
                catch (ArgumentException)
                {
                    double jitter = RainflowAnalysis.SampleJitterScale(_samples, gateStart, len);
                    if (!(jitter > 0.0))
                        throw;      // no measurable floor: the reversals are real
                    r = RainflowAnalysis.AnalyzeBounded(
                        _samples, gateStart, len, MaxRainflowSamples, 2.0 * jitter);
                }
                int full = r.FullCycles;
                int half = r.HalfCycles;
                double eq = r.EquivalentCycles;
                double maxRange = r.MaxRange;
                var top = new List<RainflowCycle>(r.Cycles);
                top.Sort(delegate(RainflowCycle a, RainflowCycle b) { return b.Range.CompareTo(a.Range); });
                var sb = new StringBuilder();
                DspConditionMode mode = SelectedDspMode();
                sb.Append("input: ").Append(mode == DspConditionMode.Raw ? "raw" : "conditioned (" + mode.ToString() + ")")
                  .Append(" · full-rate gate ").Append(len.ToString(CultureInfo.InvariantCulture)).Append(" samples\n");
                sb.Append("cycles: ").Append(full.ToString(CultureInfo.InvariantCulture)).Append(" full + ")
                  .Append(half.ToString(CultureInfo.InvariantCulture)).Append(" half = ")
                  .Append(eq.ToString("0.##", CultureInfo.InvariantCulture)).Append(" eq\n");
                sb.Append("max range: ").Append(EngineeringFormat.Format(maxRange, "V"))
                  .Append(" · ").Append(r.ReversalCount.ToString(CultureInfo.InvariantCulture)).Append(" reversals");
                // R667 (MM-11): a gated count never passes itself off as
                // an ungated one.
                if (r.NoiseGate > 0.0)
                {
                    sb.Append("\nASTM E1049 amplitude gate ")
                      .Append(EngineeringFormat.Format(r.NoiseGate, "V"))
                      .Append(" (2× the measured sample-to-sample jitter) absorbed ")
                      .Append(r.ReversalsRejectedByGate.ToString(CultureInfo.InvariantCulture))
                      .Append(" turns; the ungated count exceeded the reversal ceiling");
                }
                int shown = Math.Min(4, top.Count);
                if (shown > 0)
                {
                    sb.Append("\ntop: ");
                    for (int i = 0; i < shown; i++)
                    {
                        if (i > 0) sb.Append(" / ");
                        sb.Append(EngineeringFormat.Format(top[i].Range, "V"))
                          .Append(" (×").Append(top[i].Count.ToString("0.#", CultureInfo.InvariantCulture)).Append(")");
                    }
                }
                RainflowText.Text = sb.ToString();
            }
            catch (ArgumentException ex)
            {
                RainflowText.Text = "Refused: " + ex.Message;
            }
        }

        private static string FormatJitterSummary(IeeePulseReport r)
        {
            return "TIE RMS (K edges) " + FormatSeconds(r.TieRmsSeconds)
                + " (pp " + FormatSeconds(r.TiePpSeconds) + ")"
                + " \u00b7 OLS s (K-2 dof) " + FormatSeconds(r.TieResidualStdErrorSeconds)
                + " \u00b7 Period \u03c3pop (N cycles) " + FormatSeconds(r.PeriodJitterRmsSeconds)
                + " \u00b7 C2C RMS (N-1 differences) " + FormatSeconds(r.C2CJitterRmsSeconds);
        }

        private void UpdateHistograms(int gateStart, int gateEnd)
        {
            if (_samples == null || gateEnd < gateStart) return;
            int len = gateEnd - gateStart + 1;

            try
            {
                if (gateStart == 0 && len == _samples.Length)
                    _cachedVertHist = WaveHistogram.Build(_samples, VerticalBins);
                else
                    _cachedVertHist = WaveHistogram.Build(_samples, gateStart, len, VerticalBins);
                _hasVertHist = true;
                DrawBars(VerticalCanvas, _cachedVertHist, true);
                VerticalStatsText.Text = _cachedVertHist.TotalCount.ToString("N0", CultureInfo.InvariantCulture)
                    + " pts · mode (bins) " + FormatVolts(_cachedVertHist.ModeLevel) + " V · mean (samples) "
                    + FormatVolts(_cachedVertHist.SampleMean) + " V · \u03c3pop (samples) " + FormatVolts(_cachedVertHist.SamplePopulationStdDev)
                    + " V · median (bins) " + FormatVolts(_cachedVertHist.MedianLevel) + " V";
            }
            catch (Exception ex)
            {
                _hasVertHist = false;
                VerticalCanvas.Children.Clear();
                VerticalStatsText.Text = "vertical histogram skipped: " + ex.Message;
            }

            if (_ieee == null || _ieee.Cycles == null || _ieee.Cycles.Count == 0)
            {
                _hasHorizHist = false;
                HorizontalCanvas.Children.Clear();
                HorizontalStatsText.Text = "no complete cycle in the active gate (check threshold levels)";
                return;
            }

            var periods = new double[_ieee.Cycles.Count];
            for (int i = 0; i < _ieee.Cycles.Count; i++)
            {
                periods[i] = _ieee.Cycles[i].PeriodSeconds;
            }
            try
            {
                _cachedHorizHist = WaveHistogram.Build(periods, HorizontalBins);
                _hasHorizHist = true;
                DrawBars(HorizontalCanvas, _cachedHorizHist, false);
                HorizontalStatsText.Text = _ieee.Cycles.Count.ToString("N0", CultureInfo.InvariantCulture)
                    + " cycles · mode (bins) " + FormatSeconds(_cachedHorizHist.ModeLevel)
                    + " · mean (periods) " + FormatSeconds(_cachedHorizHist.SampleMean)
                    + " · \u03c3pop (periods) " + FormatSeconds(_cachedHorizHist.SamplePopulationStdDev);
            }
            catch (Exception ex)
            {
                _hasHorizHist = false;
                HorizontalCanvas.Children.Clear();
                HorizontalStatsText.Text = "period histogram skipped: " + ex.Message;
            }
        }

        // ------------------------------------------------------------------
        // R191 / R179 / R181: Standardized 13-Metric Per-Cycle IEEE Trend
        // ------------------------------------------------------------------
        private string SelectedTrendMetric()
        {
            if (TrendMetricCombo == null) return "period";
            var item = TrendMetricCombo.SelectedItem as ComboBoxItem;
            if (item != null && item.Content != null)
            {
                string s = item.Content.ToString().Trim();
                if (s.Length > 0) return s;
            }
            return TrendMetricCombo.Text != null && TrendMetricCombo.Text.Trim().Length > 0
                ? TrendMetricCombo.Text.Trim() : "period";
        }

        private static void TrendMetricAxisSpec(string metric, out string yTitle, out AxisTickStyle yStyle, out double scale, out string statUnit)
        {
            scale = 1.0;
            yStyle = AxisTickStyle.Si;
            string m = (metric ?? "period").Trim().ToLowerInvariant();
            switch (m)
            {
                case "period":
                    yTitle = "Period (s)"; statUnit = "s"; break;
                case "frequency":
                    yTitle = "Frequency (Hz)"; statUnit = "Hz"; break;
                case "duty":
                    yTitle = "Duty (%)"; yStyle = AxisTickStyle.Plain; scale = 100.0; statUnit = "%"; break;
                case "pos width":
                    yTitle = "Width + (s)"; statUnit = "s"; break;
                case "neg width":
                    yTitle = "Width − (s)"; statUnit = "s"; break;
                case "rise":
                    yTitle = "Rise Time (s)"; statUnit = "s"; break;
                case "fall":
                    yTitle = "Fall Time (s)"; statUnit = "s"; break;
                case "slew +":
                    yTitle = "Slew + (V/s)"; statUnit = "V/s"; break;
                case "slew -":
                    yTitle = "Slew − (V/s)"; statUnit = "V/s"; break;
                case "tie jitter":
                    yTitle = "TIE Phase Error (s)"; statUnit = "s"; break;
                case "c2c jitter":
                    yTitle = "|ΔPeriod| C2C (s)"; statUnit = "s"; break;
                case "vpp":
                    yTitle = "Cycle Amplitude (Vpp)"; statUnit = "Vpp"; break;
                case "mean":
                    yTitle = "Cycle Mean (V)"; statUnit = "V"; break;
                case "rms":
                    yTitle = "Cycle RMS (Vrms)"; statUnit = "Vrms"; break;
                case "area":
                    yTitle = "Cycle Area (V·s)"; statUnit = "V·s"; break;
                default:
                    yTitle = "Value"; yStyle = AxisTickStyle.Plain; statUnit = ""; break;
            }
        }

        private static double ExtractCycleMetric(IeeeCycleRecord c, string metric)
        {
            switch ((metric ?? "period").Trim().ToLowerInvariant())
            {
                case "period": return c.PeriodSeconds;
                case "frequency": return c.FrequencyHz;
                case "duty": return c.Duty;
                case "pos width": return c.PositiveWidthSeconds;
                case "neg width": return c.NegativeWidthSeconds;
                case "rise": return c.RiseSeconds;
                case "fall": return c.FallSeconds;
                case "slew +": return c.RisingSlewVoltsPerSec;
                case "slew -": return c.FallingSlewVoltsPerSec;
                case "tie jitter": return c.TieSeconds;
                case "c2c jitter": return c.C2CJitterSeconds;
                case "vpp": return c.Vpp;
                case "mean": return c.Mean;
                case "rms": return c.Rms;
                case "area": return c.AreaVoltSeconds;
                default: return c.PeriodSeconds;
            }
        }

        private static string FormatTrendStat(double val, string statUnit)
        {
            if (double.IsNaN(val) || double.IsInfinity(val)) return "—";
            if (statUnit == "%") return val.ToString("0.###", CultureInfo.InvariantCulture) + " %";
            if (statUnit == "s") return (val < 0.0 ? "-" : "") + FormatSeconds(Math.Abs(val));
            if (statUnit.Length > 0) return EngineeringFormat.Format(val, statUnit);
            return val.ToString("0.######", CultureInfo.InvariantCulture);
        }

        private void UpdateTrend()
        {
            if (TrendStatsText == null || TrendChart == null) return;
            if (_ieee == null || _ieee.Cycles == null || _ieee.Cycles.Count == 0)
            {
                _trendXs = null;
                _trendValues = null;
                _trendTimesSec = null;
                TrendChart.ClearAll();
                TrendStatsText.Text = _samples == null ? "no capture yet" : "0 complete cycles for current thresholds / gate";
                return;
            }

            string metric = SelectedTrendMetric();
            _trendMetricName = metric;

            string yTitle;
            AxisTickStyle yStyle;
            double yScale;
            string statUnit;
            TrendMetricAxisSpec(metric, out yTitle, out yStyle, out yScale, out statUnit);

            bool useTimeX = IsTimeTrendAxisSelected();
            string xTitle = useTimeX ? "Time (s)" : "Cycle (#)";
            AxisTickStyle xStyle = useTimeX ? AxisTickStyle.Si : AxisTickStyle.Plain;

            var xsList = new List<double>(_ieee.Cycles.Count);
            var ysList = new List<double>(_ieee.Cycles.Count);
            var tsList = new List<double>(_ieee.Cycles.Count);
            int skipped = 0;

            double vMin = double.PositiveInfinity;
            double vMax = double.NegativeInfinity;
            double m = 0.0;
            double m2 = 0.0;
            int valid = 0;

            for (int i = 0; i < _ieee.Cycles.Count; i++)
            {
                IeeeCycleRecord cyc = _ieee.Cycles[i];
                double raw = ExtractCycleMetric(cyc, metric);
                if (double.IsNaN(raw) || double.IsInfinity(raw))
                {
                    skipped++;
                    continue;
                }
                double scaled = raw * yScale;
                tsList.Add(cyc.StartTimeSeconds);
                xsList.Add(useTimeX ? cyc.StartTimeSeconds : i);
                ysList.Add(scaled);

                valid++;
                if (scaled < vMin) vMin = scaled;
                if (scaled > vMax) vMax = scaled;
                double d = scaled - m;
                m += d / valid;
                m2 += d * (scaled - m);
            }

            _trendXs = xsList.ToArray();
            _trendValues = ysList.ToArray();
            _trendTimesSec = tsList.ToArray();

            _syncingXAxes = true;
            try
            {
                TrendChart.SetAxisStyle(xTitle, yTitle, xStyle, yStyle);
                if (valid > 0)
                {
                    TrendChart.SetParametricData(0, _trendXs, _trendValues);
                    TrendChart.ZoomExtents();
                    if (useTimeX && _samples != null && _sampleRateHz > 0 && !IsZoomGateSelected())
                    {
                        double w0, w1;
                        if (LinkTimeAxesCheck != null && LinkTimeAxesCheck.IsChecked == true
                            && WaveChart.TryGetVisibleXRange(out w0, out w1) && w1 > w0)
                        {
                            TrendChart.SetXRange(w0, w1);
                        }
                    }
                }
                else
                {
                    TrendChart.ClearAll();
                }
            }
            finally
            {
                _syncingXAxes = false;
            }

            if (valid == 0)
            {
                TrendStatsText.Text = metric + " · no valid per-cycle transitions (" + skipped.ToString(CultureInfo.InvariantCulture) + " skipped)";
                return;
            }

            double std = valid > 1 ? Math.Sqrt(Math.Max(0.0, m2 / valid)) : 0.0;
            TrendStatsText.Text = metric + " · " + valid.ToString("N0", CultureInfo.InvariantCulture)
                + " cycles" + (skipped > 0 ? " (" + skipped.ToString(CultureInfo.InvariantCulture) + " skipped)" : "")
                + " · min " + FormatTrendStat(vMin, statUnit)
                + " · max " + FormatTrendStat(vMax, statUnit)
                + " · mean " + FormatTrendStat(m, statUnit)
                + " · \u03c3 " + FormatTrendStat(std, statUnit);
        }

        private void OnTrendMetricChanged(object sender, SelectionChangedEventArgs e)
        {
            UpdateTrend();
        }

        private void OnSaveTrendCsv(object sender, RoutedEventArgs e)
        {
            if (_trendValues == null || _trendValues.Length == 0)
            {
                StatusText.Text = "No trend data to save yet — capture a waveform first.";
                return;
            }
            string metric = _trendMetricName ?? SelectedTrendMetric();
            var dialog = new SaveFileDialog
            {
                Filter = "CSV trend (*.csv)|*.csv|All files|*.*",
                FileName = "trend-" + metric.Replace(' ', '_') + "-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + ".csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var builder = new StringBuilder();
                builder.Append("point_index,time_s,").Append(metric).Append("\n");
                for (int i = 0; i < _trendValues.Length; i++)
                {
                    double tSec = (_trendTimesSec != null && i < _trendTimesSec.Length) ? _trendTimesSec[i] : 0.0;
                    builder.Append(i.ToString(CultureInfo.InvariantCulture))
                        .Append(',')
                        .Append(tSec.ToString("R", CultureInfo.InvariantCulture))
                        .Append(',')
                        .Append(_trendValues[i].ToString("R", CultureInfo.InvariantCulture))
                        .Append("\n");
                }
                File.WriteAllText(dialog.FileName, builder.ToString(), new UTF8Encoding(true));
                StatusText.Text = "Trend saved: " + dialog.FileName;
            }
            catch (Exception ex)
            {
                StatusText.Text = "Trend save failed: " + ex.Message;
            }
        }

        // ------------------------------------------------------------------
        // Histogram canvas drawing (O(bins) resize redraw from cached bins)
        // ------------------------------------------------------------------
        private void DrawBars(Canvas canvas, WaveHistogram histogram, bool isVoltage)
        {
            canvas.Children.Clear();
            if (canvas.ActualWidth < 20 || canvas.ActualHeight < 20 || histogram.TotalCount == 0 || histogram.ModeCount == 0) return;

            double left = 6, right = 6, top = 6, bottom = 16;
            double plotWidth = canvas.ActualWidth - left - right;
            double plotHeight = canvas.ActualHeight - top - bottom;
            double barWidth = plotWidth / histogram.BinCount;

            Brush barBrush = FindResource("Brush.Accent") as Brush ?? Brushes.SteelBlue;
            Brush modeBrush = FindResource("Brush.Rx") as Brush ?? Brushes.Teal;
            Brush labelBrush = FindResource("Brush.TextDim") as Brush ?? Brushes.Gray;

            for (int k = 0; k < histogram.BinCount; k++)
            {
                if (histogram.Counts[k] == 0) continue;
                double height = plotHeight * histogram.Counts[k] / histogram.ModeCount;
                var bar = new System.Windows.Shapes.Rectangle
                {
                    Width = Math.Max(1.0, barWidth - 1),
                    Height = Math.Max(1.0, height),
                    Fill = k == histogram.ModeIndex ? modeBrush : barBrush
                };
                Canvas.SetLeft(bar, left + k * barWidth);
                Canvas.SetTop(bar, top + plotHeight - bar.Height);
                canvas.Children.Add(bar);
            }

            string lowStr = isVoltage ? (FormatVolts(histogram.Low) + " V") : FormatSeconds(histogram.Low);
            string highStr = isVoltage ? (FormatVolts(histogram.High) + " V") : FormatSeconds(histogram.High);

            var lowLabel = new TextBlock
            {
                Text = lowStr,
                Foreground = labelBrush,
                FontSize = 10
            };
            Canvas.SetLeft(lowLabel, left);
            Canvas.SetTop(lowLabel, canvas.ActualHeight - bottom + 1);
            canvas.Children.Add(lowLabel);

            var highLabel = new TextBlock
            {
                Text = highStr,
                Foreground = labelBrush,
                FontSize = 10
            };
            highLabel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Canvas.SetLeft(highLabel, canvas.ActualWidth - right - highLabel.DesiredSize.Width);
            Canvas.SetTop(highLabel, canvas.ActualHeight - bottom + 1);
            canvas.Children.Add(highLabel);
        }

        private void OnCanvasSizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (_samples == null) return;
            try
            {
                if (_hasVertHist && ReferenceEquals(sender, VerticalCanvas))
                {
                    DrawBars(VerticalCanvas, _cachedVertHist, true);
                }
                else if (_hasHorizHist && ReferenceEquals(sender, HorizontalCanvas))
                {
                    DrawBars(HorizontalCanvas, _cachedHorizHist, false);
                }
            }
            catch
            {
                // resize during torn state ignored safely
            }
        }

        // ------------------------------------------------------------------
        // Measurement Log & Limit Alarms (S6 + Auto-Log)
        // ------------------------------------------------------------------
        private void MaybeAutoLog()
        {
            if (AutoLogOnCaptureCheck != null && AutoLogOnCaptureCheck.IsChecked == true && _measureBusy)
            {
                _autoLogGeneration = _measureGeneration;
                _autoLogSamples = _samples;
            }
        }

        private void OnLog(object sender, RoutedEventArgs e)
        {
            if (_measureBusy)
            {
                StatusText.Text = "Log unavailable while analysis is running; try again when it finishes.";
                return;
            }
            if (_samples == null || _ieee == null)
            {
                MessageBox.Show(this, "Capture or open a waveform first.", "Log",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            AppendCurrentMeasurementsToLog(showErrorDialog: true);
        }

        private void AppendCurrentMeasurementsToLog(bool showErrorDialog)
        {
            if (_ieee == null) return;
            int targetIdx = LogTargetCombo != null ? LogTargetCombo.SelectedIndex : 0;
            double stampSec = _logClock.Elapsed.TotalSeconds;
            int logged = 0;
            double? minLimit, maxLimit;

            try
            {
                minLimit = ParseLimit(MinLimitBox);
                maxLimit = ParseLimit(MaxLimitBox);
                if (minLimit.HasValue && maxLimit.HasValue && minLimit.Value > maxLimit.Value)
                    throw new ArgumentException("Minimum limit must not exceed maximum limit.");
                switch (targetIdx)
                {
                    case 1: LogOne(stampSec, "Frequency (Hz)", _ieee.MeanFrequencyHz, minLimit, maxLimit, ref logged); break;
                    case 2: LogOne(stampSec, "Period (s)", _ieee.MeanPeriodSeconds, minLimit, maxLimit, ref logged); break;
                    case 3: LogOne(stampSec, "Duty (%)", double.IsNaN(_ieee.MeanDuty) ? double.NaN : _ieee.MeanDuty * 100.0, minLimit, maxLimit, ref logged); break;
                    case 4: LogOne(stampSec, "Rise (s)", _ieee.MeanRiseSeconds, minLimit, maxLimit, ref logged); break;
                    case 5: LogOne(stampSec, "Fall (s)", _ieee.MeanFallSeconds, minLimit, maxLimit, ref logged); break;
                    case 6: LogOne(stampSec, "Vpp (V)", _ieee.Vpp, minLimit, maxLimit, ref logged); break;
                    case 7: LogOne(stampSec, "AC RMS (V)", _ieee.AcRms, minLimit, maxLimit, ref logged); break;
                    case 8: LogOne(stampSec, "Overshoot + (%)", _ieee.OvershootPosPercent, minLimit, maxLimit, ref logged); break;
                    case 9: LogOne(stampSec, "C2C Jitter RMS (s)", _ieee.C2CJitterRmsSeconds, minLimit, maxLimit, ref logged); break;
                    case 10: LogOne(stampSec, "Cycle RMS (V)", double.IsNaN(_ieee.CycleRms) ? _ieee.Rms : _ieee.CycleRms, minLimit, maxLimit, ref logged); break;
                    case 11: LogOne(stampSec, "TIE Jitter RMS (s)", _ieee.TieRmsSeconds, minLimit, maxLimit, ref logged); break;
                    case 12:
                        if (_spectral != null && _spectral.IsValid) LogOne(stampSec, "SINAD (dB)", _spectral.SinadDb, minLimit, maxLimit, ref logged);
                        break;
                    case 13:
                        if (_spectral != null && _spectral.IsValid) LogOne(stampSec, "ENOB (bits) [input amplitude; no FS correction]", _spectral.Enob, minLimit, maxLimit, ref logged);
                        break;
                    default:
                        LogOne(stampSec, "Rise (s)", _ieee.MeanRiseSeconds, minLimit, maxLimit, ref logged);
                        LogOne(stampSec, "Fall (s)", _ieee.MeanFallSeconds, minLimit, maxLimit, ref logged);
                        LogOne(stampSec, "Width+ (s)", _ieee.MeanPositiveWidthSeconds, minLimit, maxLimit, ref logged);
                        LogOne(stampSec, "Width- (s)", _ieee.MeanNegativeWidthSeconds, minLimit, maxLimit, ref logged);
                        LogOne(stampSec, "Duty (%)", double.IsNaN(_ieee.MeanDuty) ? double.NaN : _ieee.MeanDuty * 100.0, minLimit, maxLimit, ref logged);
                        break;
                }
            }
            catch (Exception ex)
            {
                StatusText.Text = "Log refused: " + ex.Message;
                if (showErrorDialog)
                {
                    MessageBox.Show(this, ex.Message, "Log refused",
                        MessageBoxButton.OK, MessageBoxImage.Warning);
                }
                return;
            }

            StatusText.Text = "Logged " + logged.ToString(CultureInfo.InvariantCulture)
                + " IEEE measurement(s) with limits ["
                + (minLimit == null ? "-\u221e" : minLimit.Value.ToString("0.######", CultureInfo.InvariantCulture))
                + " .. "
                + (maxLimit == null ? "+\u221e" : maxLimit.Value.ToString("0.######", CultureInfo.InvariantCulture))
                + "]";
            RefreshLogReadout();
        }

        private void OnClearLog(object sender, RoutedEventArgs e)
        {
            _log.Entries.Clear();
            RefreshLogReadout();
            StatusText.Text = "Measurement log cleared.";
        }

        private void LogOne(double timeSec, string label, double value, double? minLimit, double? maxLimit, ref int logged)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return;
            _log.Add(timeSec, label, value, minLimit, maxLimit);
            logged++;
        }

        private static double? ParseLimit(TextBox box)
        {
            string text = box == null ? "" : (box.Text ?? "").Trim();
            if (text.Length == 0) return null;
            double value;
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || double.IsNaN(value) || double.IsInfinity(value))
                throw new ArgumentException("Limits must be finite numbers or left blank.");
            return value;
        }

        private void RefreshLogReadout()
        {
            IList<MeasurementLogEntry> alarms = _log.Alarms();
            LogCountText.Text = _log.Entries.Count.ToString(CultureInfo.InvariantCulture)
                + " entries · " + alarms.Count.ToString(CultureInfo.InvariantCulture) + " alarms";
            AlarmsList.Items.Clear();
            for (int i = alarms.Count - 1; i >= 0; i--)
            {
                MeasurementLogEntry alarm = alarms[i];
                AlarmsList.Items.Add("[ALARM] #" + alarm.Index.ToString(CultureInfo.InvariantCulture)
                    + " " + alarm.Label + " = " + alarm.Value.ToString("0.######", CultureInfo.InvariantCulture)
                    + " [" + (alarm.MinLimit == null ? "-\u221e" : alarm.MinLimit.Value.ToString("0.####", CultureInfo.InvariantCulture))
                    + ".." + (alarm.MaxLimit == null ? "+\u221e" : alarm.MaxLimit.Value.ToString("0.####", CultureInfo.InvariantCulture)) + "]");
            }
            int passShown = 0;
            for (int i = _log.Entries.Count - 1; i >= 0 && passShown < 25; i--)
            {
                MeasurementLogEntry entry = _log.Entries[i];
                if (!entry.InLimits) continue;
                AlarmsList.Items.Add("[PASS]  #" + entry.Index.ToString(CultureInfo.InvariantCulture)
                    + " " + entry.Label + " = " + entry.Value.ToString("0.######", CultureInfo.InvariantCulture));
                passShown++;
            }
        }

        private void OnSaveCsv(object sender, RoutedEventArgs e)
        {
            if (_log.Entries.Count == 0)
            {
                MessageBox.Show(this, "The log is empty — click Log Now first.", "Save CSV",
                    MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            var dialog = new SaveFileDialog
            {
                Title = "Save the measurement log",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                FileName = "measurements.csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                File.WriteAllText(dialog.FileName, _log.ToCsv(), new UTF8Encoding(true));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Save failed",
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }
            StatusText.Text = "Saved " + dialog.FileName;
        }

        // ------------------------------------------------------------------
        // Formatting helpers
        // ------------------------------------------------------------------
        private static string FormatSeconds(double seconds)
        {
            if (double.IsNaN(seconds) || double.IsInfinity(seconds)) return "—";
            if (seconds >= 1.0) return seconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";
            if (seconds >= 1e-3) return (seconds * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " ms";
            if (seconds >= 1e-6) return (seconds * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " \u00b5s";
            return (seconds * 1e9).ToString("0.###", CultureInfo.InvariantCulture) + " ns";
        }

        private static string FormatVolts(double volts)
        {
            if (double.IsNaN(volts) || double.IsInfinity(volts)) return "—";
            return volts.ToString("0.####", CultureInfo.InvariantCulture);
        }

        private static string FormatPercent(double pct)
        {
            if (double.IsNaN(pct) || double.IsInfinity(pct)) return "—";
            return pct.ToString("0.##", CultureInfo.InvariantCulture) + "%";
        }

        private static string FormatSlewRate(double voltsPerSec)
        {
            if (double.IsNaN(voltsPerSec) || double.IsInfinity(voltsPerSec)) return "—";
            double magnitude = Math.Abs(voltsPerSec);
            if (magnitude >= 1e9) return (voltsPerSec * 1e-9).ToString("0.###", CultureInfo.InvariantCulture) + " V/ns";
            if (magnitude >= 1e6) return (voltsPerSec * 1e-6).ToString("0.###", CultureInfo.InvariantCulture) + " V/\u00b5s";
            if (magnitude >= 1e3) return (voltsPerSec * 1e-3).ToString("0.###", CultureInfo.InvariantCulture) + " V/ms";
            return voltsPerSec.ToString("0.###", CultureInfo.InvariantCulture) + " V/s";
        }

        private void OnRunMeasSuiteAa3Twin(object sender, RoutedEventArgs e)
        {
            bool twin = Aa3TwinCheck != null && Aa3TwinCheck.IsChecked == true;
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            var pq = Enf.OcsFFT.Core.Signals.DspPhaseAA1FrontierEngine.RunLdoFlybackAndFocMotorAa1(2.2, fault ? 0.65 : 0.15, 8.0);
            var skin = Enf.OcsFFT.Core.Signals.DspPhaseAA1FrontierEngine.RunIeee10InteractiveBenchAa1(4, fault ? 18.0 : 4.0, 0.0);
            if (StatusText != null)
            {
                StatusText.Text = "[AA3 IEEE 181/1159 Suite] Twin=" + (twin ? "ON" : "OFF") + " | Class=" + pq.Ieee1159EventClass
                    + " | " + skin.Summary;
            }
        }
    }
}
