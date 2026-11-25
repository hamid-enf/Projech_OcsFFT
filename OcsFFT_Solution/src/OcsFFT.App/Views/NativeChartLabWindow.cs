// ENF OcsFFT — isolated experimental chart laboratory; synthetic data only.
using System;
using System.Globalization;
using System.Diagnostics;
using System.Windows;
using System.Windows.Threading;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Charting.Native;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Fft;

namespace Enf.OcsFFT.App.Views
{
    public sealed class NativeChartLabWindow : Window
    {
        private readonly NativeChartSurface _chart;
        private readonly DispatcherTimer _persistenceTimer;
        private readonly Func<double> _persistenceNow;
        private NativePersistenceHistory _persistenceHistory;
        private int _persistencePhase;
        private bool _persistenceRunning;
        private double _persistenceHalfLife = 1.0;
        private readonly WrapPanel _persistenceControls;
        private readonly WrapPanel _editorControls;
        private readonly Button _editorDraw, _editorUndo, _editorRedo;
        private readonly Button _editorScale, _editorOffset, _editorInvert, _editorBaseline;
        private readonly Button _persistenceRun, _persistenceDecay, _persistenceClear, _persistenceOverlay;
        private readonly TextBlock _state;
        private readonly TextBlock _pointerState;
        private readonly TextBlock _cursorState;
        private readonly TextBlock _protocolBitState;
        private readonly TextBlock _spectrumBinState;
        private readonly TextBlock _persistenceCellState;
        private readonly TextBlock _editorSampleState, _editorCompareState;
        private readonly Button _timeCursors;
        private readonly Button _valueCursors;
        private readonly Button _edgeSnap, _protocolSnap, _markerSnap;
        private readonly Button _displayToggle;
        private readonly Button _xyView;
        private readonly Button _xyTrail;
        private readonly Button _xyScale;
        private readonly Button _axisSide;
        private readonly Button _gutterLabel;
        private readonly Button _analogMode;
        private readonly Button _spectrumBars, _spectrumMax, _spectrumPrev, _spectrumNext, _spectrumCenter;
        private readonly Button _pagePrev, _pageNext;
        private readonly TextBlock _pageState;
        private LabSpectrumPages _spectrumPages;
        private NativeTrace _spectrumPageTrace;
        private int _spectrumPage;
        private readonly Button _protocolFilter;
        private readonly Button _protocolBands, _protocolBits, _protocolMarkers, _protocolBitGrid, _protocolBitBadges;
        private readonly Button _cycleFirst, _cyclePrev, _cycleNext;
        private readonly TextBlock _cycleState;
        private readonly Button _markerFirst, _markerPrev, _markerNext, _markerHighlight;
        private readonly Button _frameFirst, _framePrev, _frameNext, _frameHighlight, _frameInspect, _groupBit, _groupMarker;
        private readonly TextBlock _frameState;
        private readonly Button _bitFirst, _bitPrev, _bitNext, _bitFit, _bitHighlight;
        private readonly TextBlock _markerState;
        private readonly Button _palette;
        private readonly Button _grid;
        private readonly Button _chrome;   // R675: the frame toggle
        private readonly Button _ribbon;   // R676: the decode-ribbon toggle
        private readonly Button _border;
        private readonly Button _annotations;
        private readonly WrapPanel _displayOptions;
        private readonly TextBlock _legend;
        private readonly TextBlock _legendFirst;
        private readonly TextBlock _legendSecond;
        private readonly Button _groupFirst;
        private readonly Button _groupSecond;
        private readonly Button _groupAll;
        private string _sampleName;
        private int _sampleCount;
        private const string XyTraceLegend = "X and Y are arbitrary units; input pairs are synthetic. Not synchronization or measurement.";
        private const string DenseRangeLegend = "RANGE BINS: sample min/max per time bucket, not a waveform or measurement. Dark bands: conservative gap mask (may hide samples). Zoom for DETAIL.";
        private const string DenseDetailLegend = "DETAIL: adjacent original samples joined and clipped, not a measurement. Dark bands conservatively mark gaps and may include valid endpoints. Isolated samples are not drawn as points.";
        private const string DensePointsLegend = "DETAIL: actual finite in-view sample points; isolated points are shown, never interpolated. Not a measurement.";
        private const string DenseBothLegend = "DETAIL: adjacent original sample segments plus actual finite in-view sample points. Not a measurement.";
        private const string DenseRefusedLegend = "RANGE BINS only: detail was refused for numeric safety. Only actual in-view samples are summarized; no interpolation or measurement.";

        public NativeChartLabWindow() : this(null) { }

        // Injected only by the deterministic fake-WPF probe. Production uses
        // a monotonic host stopwatch, not the wall clock or a device clock.
        internal NativeChartLabWindow(Func<double> monotonicSeconds)
        {
            var stopwatch = Stopwatch.StartNew();
            _persistenceNow = monotonicSeconds ?? (() => stopwatch.Elapsed.TotalSeconds);
            _persistenceTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            _persistenceTimer.Tick += OnPersistenceTick;
            Closed += delegate { StopPersistence(); _persistenceTimer.Tick -= OnPersistenceTick; };
            Title = "ENF Chart Lab — Experimental · " + BuildInfo.Id;
            Width = 980;
            Height = 680;
            MinWidth = 640;
            MinHeight = 500;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Solid(0x12, 0x17, 0x20);
            Foreground = Solid(0xE1, 0xE8, 0xF1);
            if (Application.Current != null && Application.Current.MainWindow != null)
                Icon = Application.Current.MainWindow.Icon;

            // A ScrollViewer measures its content with unbounded height. A
            // minimum chart height prevents the star row from collapsing, and
            // the root grows to fit wrapped controls rather than clipping them.
            var root = new Grid { Margin = new Thickness(16), MinHeight = 720 };
            var page = new StackPanel();
            var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            scroll.SizeChanged += delegate { root.MinHeight = Math.Max(720.0, scroll.ActualHeight - 32.0); };
            page.Children.Add(root);
            scroll.Content = page;
            var stftSection = new StackPanel { Margin = new Thickness(16, 8, 16, 24) };
            var threeD = new StackPanel { Margin = new Thickness(16, 8, 16, 24) };
            var robotSection = new StackPanel { Margin = new Thickness(16, 8, 16, 24) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            Content = scroll;

            var header = new StackPanel { Margin = new Thickness(0, 0, 0, 10) };
            header.Children.Add(new TextBlock { Text = "ENF CHART LAB", FontSize = 20, FontWeight = FontWeights.SemiBold });
            header.Children.Add(new TextBlock { Text = "EXPERIMENTAL · SYNTHETIC DATA ONLY · NO BOARD INPUT",
                Foreground = Solid(0xF0, 0xB8, 0x65), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
            header.Children.Add(new TextBlock { Text = "Mouse: left drag moves X/Y; right drag right/up zooms in, left/down zooms out. Wheel: X zoom; double-click: fit.",
                Foreground = Solid(0xA5, 0xB3, 0xC3), Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
            Grid.SetRow(header, 0);
            root.Children.Add(header);

            var datasets = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var analog = Button("Analog clean");
            var analogGap = Button("Analog gap + peak");
            var spectrum = Button("Spectrum TEST");
            var filterResponse = Button("Filter response TEST");
            var filterUpdate = Button("Filter update TEST");
            var filterPreview = Button("Filter preview TEST");
            var fft4k = Button("FFT 4k paged TEST"); var fft16k = Button("FFT 16k paged TEST");
            var fft64k = Button("FFT 64k paged TEST"); var fft256k = Button("FFT 256k paged TEST");
            var fftHann = Button("FFT Hann TEST");
            var fftRect = Button("FFT Rect TEST");
            var fftHamming = Button("FFT Hamming TEST"); var fftBlackman = Button("FFT Blackman TEST");
            var fftFlatTop = Button("FFT FlatTop TEST");
            var fftKaiser = Button("FFT Kaiser TEST");
            var kaiserBeta = new TextBox { Text = "8.6", Width = 65, ToolTip = "Kaiser beta (0..30)", Margin = new Thickness(3, 2, 8, 2) };
            var kaiserStatus = new TextBlock { Text = "β 0–30 · symmetric N−1", VerticalAlignment = VerticalAlignment.Center,
                Foreground = Solid(0xB6, 0xC4, 0xD4), Margin = new Thickness(0, 0, 8, 0) };
            var protocol = Button("Protocol TEST");
            var uart = Button("UART ENC TEST");
            var i2c = Button("I2C ENC TEST");
            var uartParity = Button("UART parity TEST");
            var i2cDecode = Button("I2C DEC TEST");
            var i2cGap = Button("I2C DEC gap TEST");
            var decode = Button("UART DEC TEST");
            var decodeError = Button("UART DEC parity ERR");
            var decodeGap = Button("UART DEC gap TEST");
            var digital = Button("Digital clean");
            var digitalGap = Button("Digital + gaps");
            var pair = Button("Analog A+B");
            var lanes = Button("16 lanes");
            var lanesGap = Button("16 lanes + gap");
            var dense = Button("Dense 64k TEST");
            var xy = Button("XY gaps TEST");
            var xyTrailTest = Button("XY trail TEST");
            var persistenceTest = Button("Persistence TEST");
            var editorTest = Button("Editor TEST");
            var to3D = Button("3D TEST ↓");
            var toRobot = Button("Robot TEST ↓");
            var toStft = Button("STFT TEST ↓");
            analog.Click += delegate { LoadAnalog(false); };
            analogGap.Click += delegate { LoadAnalog(true); };
            spectrum.Click += delegate { LoadSpectrum(); };
            filterResponse.Click += delegate { LoadFilterResponse(); };
            filterUpdate.ToolTip = "Synthetic alternate FIR; keep a custom view only when its frequency domain and new navigation limits permit it.";
            filterUpdate.Click += delegate { UpdateFilterResponseFixture(); };
            filterPreview.Click += delegate
            {
                var preview = new NativeFilterPreviewWindow(ChartLabAnalysis.FilterResponseFixture(),
                    NativeFilterPreviewSource.SyntheticLab, "FIR [1, -1] · fs 48000 Hz");
                preview.Owner = this; preview.Show();
            };
            fft4k.Click += delegate { LoadPagedSpectrum(4096); }; fft16k.Click += delegate { LoadPagedSpectrum(16384); };
            fft64k.Click += delegate { LoadPagedSpectrum(65536); }; fft256k.Click += delegate { LoadPagedSpectrum(262144); };
            fftHann.Click += delegate { LoadCalculatedSpectrum(WindowKind.Hann); };
            fftRect.Click += delegate { LoadCalculatedSpectrum(WindowKind.Rect); };
            fftHamming.Click += delegate { LoadCalculatedSpectrum(WindowKind.Hamming); };
            fftBlackman.Click += delegate { LoadCalculatedSpectrum(WindowKind.Blackman); };
            fftFlatTop.Click += delegate { LoadCalculatedSpectrum(WindowKind.FlatTop); };
            fftKaiser.ToolTip = "Calculate the synthetic two-tone FFT using the product Kaiser window; beta must be finite and within 0–30.";
            fftKaiser.Click += delegate
            {
                double beta;
                if (!TryHeatLevel(kaiserBeta.Text, out beta) || beta < 0.0 || beta > 30.0)
                {
                    kaiserStatus.Text = "Invalid β: enter 0–30; previous view unchanged.";
                    return;
                }
                LoadKaiserSpectrum(beta);
                kaiserStatus.Text = "β " + beta.ToString("R", CultureInfo.InvariantCulture) + " · symmetric N−1";
            };
            protocol.Click += delegate { LoadProtocol(); };
            uart.Click += delegate { LoadUartEncoder(false); };
            i2c.Click += delegate { LoadI2cEncoder(); };
            uartParity.Click += delegate { LoadUartEncoder(true); };
            i2cDecode.Click += delegate { LoadI2cComparison(false); };
            i2cGap.Click += delegate { LoadI2cComparison(true); };
            decode.Click += delegate { LoadUartComparison(false, false); };
            decodeError.Click += delegate { LoadUartComparison(true, false); };
            decodeGap.Click += delegate { LoadUartComparison(false, true); };
            digital.Click += delegate { LoadDigital(false); };
            digitalGap.Click += delegate { LoadDigital(true); };
            pair.Click += delegate { LoadPair(); };
            lanes.Click += delegate { LoadLanes(false); };
            lanesGap.Click += delegate { LoadLanes(true); };
            dense.Click += delegate { LoadDense(); };
            xy.Click += delegate { LoadXy(); };
            xyTrailTest.Click += delegate { LoadXyTrail(); };
            persistenceTest.Click += delegate { LoadPersistence(); };
            editorTest.Click += delegate { LoadEditor(); };
            to3D.Click += delegate { threeD.BringIntoView(); };
            toRobot.Click += delegate { robotSection.BringIntoView(); };
            toStft.Click += delegate { stftSection.BringIntoView(); };
            editorTest.ToolTip = "Open a separate synthetic normalized table; this is not the product waveform editor.";
            persistenceTest.ToolTip = "Start synthetic timed sweeps; host presentation time only, no board input.";
            dense.ToolTip = "64k synthetic samples; range buckets mask gap intervals. Zoom in for adjacent original samples.";
            datasets.Children.Add(analog);
            datasets.Children.Add(analogGap);
            datasets.Children.Add(spectrum);
            datasets.Children.Add(filterResponse); datasets.Children.Add(filterUpdate); datasets.Children.Add(filterPreview);
            datasets.Children.Add(fft4k); datasets.Children.Add(fft16k); datasets.Children.Add(fft64k); datasets.Children.Add(fft256k);
            datasets.Children.Add(fftHann);
            datasets.Children.Add(fftRect);
            datasets.Children.Add(fftHamming); datasets.Children.Add(fftBlackman); datasets.Children.Add(fftFlatTop);
            datasets.Children.Add(fftKaiser); datasets.Children.Add(kaiserBeta); datasets.Children.Add(kaiserStatus);
            datasets.Children.Add(protocol);
            datasets.Children.Add(uart);
            datasets.Children.Add(i2c);
            datasets.Children.Add(uartParity);
            datasets.Children.Add(i2cDecode);
            datasets.Children.Add(i2cGap);
            datasets.Children.Add(decode);
            datasets.Children.Add(decodeError);
            datasets.Children.Add(decodeGap);
            datasets.Children.Add(digital);
            datasets.Children.Add(digitalGap);
            datasets.Children.Add(pair);
            datasets.Children.Add(lanes);
            datasets.Children.Add(lanesGap);
            datasets.Children.Add(dense);
            datasets.Children.Add(xy);
            datasets.Children.Add(xyTrailTest);
            datasets.Children.Add(persistenceTest);
            datasets.Children.Add(editorTest);
            datasets.Children.Add(toStft);
            datasets.Children.Add(to3D);
            datasets.Children.Add(toRobot);
            Grid.SetRow(datasets, 1);
            root.Children.Add(datasets);

            var navigation = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
            var zoomIn = Button("Zoom in +");
            var zoomOut = Button("Zoom out -");
            var panLeft = Button("Move left");
            var panRight = Button("Move right");
            var fit = Button("Fit view");
            zoomIn.Click += delegate { _chart.ZoomIn(); };
            zoomOut.Click += delegate { _chart.ZoomOut(); };
            panLeft.Click += delegate { _chart.PanLeft(); };
            panRight.Click += delegate { _chart.PanRight(); };
            fit.Click += delegate { _chart.Fit(); };
            zoomIn.ToolTip = "Halve the visible X range around its centre.";
            zoomOut.ToolTip = "Expand the X range, including bounded blank space beyond the record.";
            fit.ToolTip = "Restore the full record. If already full, the range will not change.";
            navigation.Children.Add(zoomIn);
            navigation.Children.Add(zoomOut);
            navigation.Children.Add(panLeft);
            navigation.Children.Add(panRight);
            navigation.Children.Add(fit);
            _spectrumBars = Button("Spectrum bars: OFF");
            _spectrumBars.ToolTip = "Display the largest supplied bin per bucket; conservative gap masks may hide valid bins. No peak hold or FFT.";
            _spectrumBars.Click += delegate { _chart.ToggleSpectrumBars(); };
            navigation.Children.Add(_spectrumBars);
            _spectrumMax = Button("Spectrum max known"); _spectrumPrev = Button("Bin prev"); _spectrumNext = Button("Bin next");
            _spectrumMax.ToolTip = "Select the largest finite original bin in the current X view; Y clipping is ignored and unknown bins may be larger. Not a global or calibrated peak.";
            _spectrumPrev.ToolTip = _spectrumNext.ToolTip = "Move by one original source bin, including UNKNOWN values, without wrapping or changing view.";
            _spectrumMax.Click += delegate { _chart.SelectSpectrumMaximum(); };
            _spectrumPrev.Click += delegate { _chart.MoveSpectrumBin(-1); };
            _spectrumNext.Click += delegate { _chart.MoveSpectrumBin(1); };
            navigation.Children.Add(_spectrumMax); navigation.Children.Add(_spectrumPrev); navigation.Children.Add(_spectrumNext);
            _spectrumCenter = Button("Bin center");
            _spectrumCenter.ToolTip = "Recenter on the selected original frequency while preserving X scale and Y. Bounds may limit centering; UNKNOWN or Y-clipped bins do not gain a marker. No bin width or measurement is inferred.";
            _spectrumCenter.Click += delegate { _chart.CenterSpectrumBin(); };
            navigation.Children.Add(_spectrumCenter);
            _pagePrev = Button("FFT page prev"); _pageNext = Button("FFT page next");
            _pagePrev.ToolTip = _pageNext.ToolTip = "Move to an adjacent disjoint original-bin page; viewport and bin selection reset. No cross-page interpolation.";
            _pagePrev.Click += delegate { MoveSpectrumPage(-1); }; _pageNext.Click += delegate { MoveSpectrumPage(1); };
            _pageState = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center,
                Foreground = Solid(0xB6, 0xC4, 0xD4), Margin = new Thickness(4, 0, 8, 0) };
            navigation.Children.Add(_pagePrev); navigation.Children.Add(_pageNext); navigation.Children.Add(_pageState);
            _protocolFilter = Button("Protocol: unavailable");
            _protocolFilter.ToolTip = "Cycle explicit synthetic guides: ALL, encoder, decoder, OFF. Gap-crossing guides are suppressed.";
            _protocolFilter.Click += delegate { _chart.CycleProtocolGuides(); };
            navigation.Children.Add(_protocolFilter);
            _protocolBands = Button("Protocol bands: unavailable"); _protocolBits = Button("Protocol bits: unavailable");
            _protocolMarkers = Button("Protocol markers: unavailable");
            _protocolBands.ToolTip = "Show/hide explicit frame and cycle bands; source data is unchanged.";
            _protocolBits.ToolTip = "Show/hide explicit bit cells and their supplied boundaries; no bit times are inferred.";
            _protocolMarkers.ToolTip = "Show/hide explicit markers; decoder summaries are unchanged.";
            _protocolBands.Click += delegate { _chart.ToggleProtocolDetail(NativeProtocolDetails.Bands); };
            _protocolBits.Click += delegate { _chart.ToggleProtocolDetail(NativeProtocolDetails.Bits); };
            _protocolMarkers.Click += delegate { _chart.ToggleProtocolDetail(NativeProtocolDetails.Markers); };
            navigation.Children.Add(_protocolBands); navigation.Children.Add(_protocolBits); navigation.Children.Add(_protocolMarkers);
            _protocolBitGrid = Button("Bit grid: unavailable"); _protocolBitBadges = Button("Bit badges: unavailable");
            _protocolBitGrid.ToolTip = "Show dashed boundaries from explicit known bit cells only; requires Protocol bits ON.";
            _protocolBitBadges.ToolTip = "Show the explicit bit band and label independently of its boundary grid; requires Protocol bits ON.";
            _protocolBitGrid.Click += delegate { _chart.ToggleProtocolBitGrid(); };
            _protocolBitBadges.Click += delegate { _chart.ToggleProtocolBitBadges(); };
            navigation.Children.Add(_protocolBitGrid); navigation.Children.Add(_protocolBitBadges);
            _cycleFirst = Button("Cycle first"); _cyclePrev = Button("Cycle prev"); _cycleNext = Button("Cycle next");
            _cycleFirst.ToolTip = _cyclePrev.ToolTip = _cycleNext.ToolTip =
                "Focus only known explicit encoder cycle spans on visible lanes; hidden filters and gaps are never inferred.";
            _cycleFirst.Click += delegate { _chart.FocusProtocolCycle(0); };
            _cyclePrev.Click += delegate { _chart.FocusProtocolCycle(-1); };
            _cycleNext.Click += delegate { _chart.FocusProtocolCycle(1); };
            _cycleState = new TextBlock { Text = "ENC cycle: no visible known spans", VerticalAlignment = VerticalAlignment.Center,
                Foreground = Solid(0xB6, 0xC4, 0xD4), Margin = new Thickness(5, 0, 10, 0) };
            navigation.Children.Add(_cycleFirst); navigation.Children.Add(_cyclePrev); navigation.Children.Add(_cycleNext); navigation.Children.Add(_cycleState);
            _frameFirst = Button("Frame first"); _framePrev = Button("Frame prev"); _frameNext = Button("Frame next");
            _frameFirst.ToolTip = _framePrev.ToolTip = _frameNext.ToolTip =
                "Fit supplied known frames on visible sources and lanes. Group IDs are supplied only; gaps may lie between frames.";
            _frameFirst.Click += delegate { _chart.FocusProtocolFrame(0); };
            _framePrev.Click += delegate { _chart.FocusProtocolFrame(-1); };
            _frameNext.Click += delegate { _chart.FocusProtocolFrame(1); };
            _frameState = new TextBlock { Text = "Frame: no visible known spans", VerticalAlignment = VerticalAlignment.Center,
                Foreground = Solid(0xB6, 0xC4, 0xD4), Margin = new Thickness(5, 0, 10, 0) };
            _frameInspect = Button("Click: BIT");
            _frameInspect.ToolTip = "Choose bit or frame inspection for a simple click. Overlapping frames are ambiguous; source filters can disambiguate. Drag still pans and cursors take priority.";
            _frameInspect.Click += delegate { _chart.ToggleProtocolFrameInspect(); };
            _frameHighlight = Button("Frame highlight: ON");
            _frameHighlight.ToolTip = "Accent the selected supplied known frame only. Viewport cuts are never drawn as frame boundaries.";
            _frameHighlight.Click += delegate { _chart.ToggleProtocolFrameHighlight(); };
            navigation.Children.Add(_frameFirst); navigation.Children.Add(_framePrev); navigation.Children.Add(_frameNext);
            navigation.Children.Add(_frameInspect); navigation.Children.Add(_frameHighlight); navigation.Children.Add(_frameState);
            _groupBit = Button("Group first bit"); _groupMarker = Button("Group first marker");
            _groupBit.ToolTip = _groupMarker.ToolTip = "First locally known bit/marker with the frame's explicit nonzero group ID, on the same source and lane. No containment or continuity is inferred; ordinary next/previous remains global.";
            _groupBit.Click += delegate { _chart.FocusFrameGroupMember(NativeProtocolShape.Bit); };
            _groupMarker.Click += delegate { _chart.FocusFrameGroupMember(NativeProtocolShape.Marker); };
            navigation.Children.Add(_groupBit); navigation.Children.Add(_groupMarker);
            _bitFirst = Button("Bit first"); _bitPrev = Button("Bit prev"); _bitNext = Button("Bit next");
            _bitFirst.ToolTip = _bitPrev.ToolTip = _bitNext.ToolTip =
                "Focus supplied known bits on visible sources and lanes, keeping the time scale; the selected cell may be clipped. Jumps can cross gaps and do not prove continuity.";
            _bitFirst.Click += delegate { _chart.FocusProtocolBit(0); };
            _bitPrev.Click += delegate { _chart.FocusProtocolBit(-1); };
            _bitNext.Click += delegate { _chart.FocusProtocolBit(1); };
            navigation.Children.Add(_bitFirst); navigation.Children.Add(_bitPrev); navigation.Children.Add(_bitNext);
            _bitFit = Button("Bit fit");
            _bitFit.ToolTip = "Fit the selected explicit known bit, preserving Y. Endpoint context is display-only, not a continuity claim.";
            _bitFit.Click += delegate { _chart.FitProtocolBit(); };
            navigation.Children.Add(_bitFit);
            _bitHighlight = Button("Bit highlight: ON");
            _bitHighlight.ToolTip = "Outline the selected known bit; vertical caps mark only supplied endpoints, never viewport clip edges.";
            _bitHighlight.Click += delegate { _chart.ToggleProtocolBitHighlight(); };
            navigation.Children.Add(_bitHighlight);
            _markerFirst = Button("Marker first"); _markerPrev = Button("Marker prev"); _markerNext = Button("Marker next");
            _markerFirst.ToolTip = _markerPrev.ToolTip = _markerNext.ToolTip =
                "Focus known supplied markers on visible lanes and sources, keeping the current time scale. Jumps may cross gaps; no continuity or measurement is implied.";
            _markerFirst.Click += delegate { _chart.FocusProtocolMarker(0); };
            _markerPrev.Click += delegate { _chart.FocusProtocolMarker(-1); };
            _markerNext.Click += delegate { _chart.FocusProtocolMarker(1); };
            _markerHighlight = Button("Marker highlight: ON");
            _markerHighlight.ToolTip = "Accent only the selected explicit known marker at its supplied time; this is not a measurement.";
            _markerHighlight.Click += delegate { _chart.ToggleProtocolMarkerHighlight(); };
            navigation.Children.Add(_markerHighlight);
            _markerState = new TextBlock { Text = "Marker: no visible known events", VerticalAlignment = VerticalAlignment.Center,
                Foreground = Solid(0xB6, 0xC4, 0xD4), Margin = new Thickness(5, 0, 10, 0) };
            navigation.Children.Add(_markerFirst); navigation.Children.Add(_markerPrev); navigation.Children.Add(_markerNext); navigation.Children.Add(_markerState);
            _groupFirst = Button("First group");
            _groupSecond = Button("Second group");
            _groupAll = Button("All series");
            _groupFirst.Click += delegate { ShowGroup(0); };
            _groupSecond.Click += delegate { ShowGroup(1); };
            _groupAll.Click += delegate { ShowGroup(2); };
            _groupFirst.ToolTip = _groupSecond.ToolTip = _groupAll.ToolTip =
                "Change visible series without changing the time view.";
            navigation.Children.Add(_groupFirst);
            navigation.Children.Add(_groupSecond);
            navigation.Children.Add(_groupAll);
            _timeCursors = Button("A/B time: OFF");
            _valueCursors = Button("C/D value: OFF");
            _edgeSnap = Button("Edge snap: OFF");
            _protocolSnap = Button("Bit snap: OFF");
            _markerSnap = Button("Marker snap: OFF");
            _timeCursors.Click += delegate { _chart.ToggleTimeCursors(); };
            _valueCursors.Click += delegate { _chart.ToggleValueCursors(); };
            _edgeSnap.Click += delegate { _chart.ToggleEdgeSnap(); };
            _protocolSnap.Click += delegate { _chart.ToggleProtocolBitSnap(); };
            _markerSnap.Click += delegate { _chart.ToggleProtocolMarkerSnap(); };
            _timeCursors.ToolTip = "Show draggable time-position cursors. Drag a dashed line with left mouse.";
            _valueCursors.ToolTip = "Show draggable Y-position cursors on analog views; not sampled voltages.";
            _edgeSnap.ToolTip = "Digital only: drag A/B from the desired lane. Snap only to a real edge within 12 WPF DIPs; otherwise free.";
            _protocolSnap.ToolTip = "Digital protocol only: snap A/B to visible explicit known bit endpoints within 12 DIPs. No gap, seam or inferred boundary is crossed. Mutually exclusive with edge snap.";
            navigation.Children.Add(_timeCursors);
            navigation.Children.Add(_valueCursors);
            navigation.Children.Add(_edgeSnap);
            navigation.Children.Add(_protocolSnap);
            _markerSnap.ToolTip = "Digital protocol only: snap A/B to a visible explicit known marker on the selected lane within 12 DIPs. No gap or seam is crossed. Marker, bit and edge modes are mutually exclusive.";
            navigation.Children.Add(_markerSnap);
            _xyView = Button("XY view: TRACE");
            _xyView.ToolTip = "XY only: switch between the actual-pair trace and relative sample-count cells (not a measurement).";
            _xyView.Click += delegate { _chart.ToggleXyDensity(); };
            navigation.Children.Add(_xyView);
            _xyTrail = Button("XY trail: OFF");
            _xyTrail.ToolTip = "Show older explicitly supplied synthetic frames; fixed colors, not real-time decay or acquisition.";
            _xyTrail.Click += delegate { _chart.ToggleXyTrail(); };
            navigation.Children.Add(_xyTrail);
            _xyScale = Button("XY scale: FREE");
            _xyScale.ToolTip = "Equal screen DIPs per arbitrary X/Y unit with letterboxing. Zoom may resize the plot; this is not calibration.";
            _xyScale.Click += delegate { _chart.ToggleXyEqualScale(); };
            navigation.Children.Add(_xyScale);
            _displayToggle = Button("Display options: SHOW");
            _displayToggle.ToolTip = "Show or hide chart-only display settings.";
            _displayToggle.Click += delegate
            {
                bool show = _displayOptions.Visibility != Visibility.Visible;
                _displayOptions.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
                _displayToggle.Content = show ? "Display options: HIDE" : "Display options: SHOW";
            };
            navigation.Children.Add(_displayToggle);
            Grid.SetRow(navigation, 2);
            root.Children.Add(navigation);

            _displayOptions = new WrapPanel { Margin = new Thickness(0, 0, 0, 4), Visibility = Visibility.Collapsed };
            _axisSide = Button("Y axis: RIGHT");
            _axisSide.ToolTip = "Analog Y labels on the right or left; units here are arbitrary (a.u.). Digital lane names stay left.";
            _axisSide.Click += delegate { _chart.ToggleValueAxisSide(); };
            var gutterLess = Button("Gutter −"); var gutterMore = Button("Gutter +");
            _gutterLabel = Button("Gutter +0 DIP"); _gutterLabel.IsEnabled = false;
            gutterLess.Click += delegate { _chart.AdjustAxisGutter(-1); };
            gutterMore.Click += delegate { _chart.AdjustAxisGutter(1); };
            gutterLess.ToolTip = gutterMore.ToolTip = "Adjust the axis label gutter in 10-DIP steps (0–120 extra); this is not data-range padding.";
            _analogMode = Button("Analog: LINE");
            _analogMode.ToolTip = "LINE, actual sample POINTS, or LINE + POINTS. Dense range bins become sample points only in DETAIL.";
            _analogMode.Click += delegate { _chart.CycleAnalogRenderMode(); };
            _palette = Button("Palette: COOL");
            _palette.ToolTip = "COOL, WARM, or PHOSPHOR-inspired colour; a palette alone does not provide persistence or measured glow.";
            _palette.Click += delegate { _chart.CyclePalette(); };
            // R675: the owner scored this engine 2/10 against the Encoder
            // chart and named what was missing -- a header, a sub-header,
            // separated rows, obvious dashed guides, padding. The frame is
            // off by default because switching it on MOVES the plot; this
            // button is how the difference gets looked at side by side.
            _chrome = Button("Frame: OFF");
            _chrome.ToolTip = "Header, sub-header, lane rail with colour chips and names, "
                + "dashed row separators and real padding. Off by default: enabling it "
                + "changes the plot rectangle.";
            _chrome.Click += delegate
            {
                _chart.ChromeEnabled = !_chart.ChromeEnabled;
                if (_chart.ChromeEnabled && _chart.HeaderTitle.Length == 0)
                {
                    _chart.HeaderTitle = "ENF Chart Lab";
                    _chart.HeaderSubtitle = "native engine \u00b7 synthetic data \u00b7 not a measurement";
                }
                UpdateDisplayControls();
            };
            // R676: the decode ribbon. The vendor chart draws a frame
            // header and a row of byte cells above every decoded frame;
            // this engine had the geometry for it and no caller. Off by
            // default for the same reason as the frame: it draws inside
            // the plot and moves what is already pinned there.
            _ribbon = Button("Ribbon: OFF");
            _ribbon.ToolTip = "Per-frame decode ribbon: a header naming the frame and a cell "
                + "for each byte, with green frame boundaries and blue byte boundaries. "
                + "Needs protocol guides loaded.";
            _ribbon.Click += delegate { _chart.ToggleDecodeRibbon(); UpdateDisplayControls(); };
            _grid = Button("Grid: ON"); _grid.Click += delegate { _chart.ToggleGrid(); };
            _border = Button("Border: ON"); _border.Click += delegate { _chart.ToggleBorder(); };
            _annotations = Button("TEST marks: OFF");
            _annotations.ToolTip = "Add/remove example marker, time region, and analog guide. These are reference coordinates, not signal events or measurements.";
            _annotations.Click += delegate { ToggleTestAnnotations(); };
            _displayOptions.Children.Add(_axisSide);
            _displayOptions.Children.Add(gutterLess); _displayOptions.Children.Add(gutterMore); _displayOptions.Children.Add(_gutterLabel);
            _displayOptions.Children.Add(_analogMode); _displayOptions.Children.Add(_palette);
            _displayOptions.Children.Add(_grid); _displayOptions.Children.Add(_border);
            _displayOptions.Children.Add(_chrome); _displayOptions.Children.Add(_ribbon);
            _displayOptions.Children.Add(_annotations);
            Grid.SetRow(_displayOptions, 3);
            root.Children.Add(_displayOptions);

            // A vertical parent gives the description a finite width. A
            // horizontal WrapPanel alone measures each child with unbounded
            // width, so a long TextBlock would not wrap at a narrow window.
            var legendRow = new StackPanel { Margin = new Thickness(0, 0, 0, 5) };
            _persistenceControls = new WrapPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 4) };
            _persistenceRun = Button("Sweeps: STOPPED");
            _persistenceDecay = Button("Decay: 1.0s");
            _persistenceClear = Button("Clear persistence");
            _persistenceOverlay = Button("Latest points: OFF");
            _persistenceRun.ToolTip = "HOLD stops new synthetic sweeps but host-time decay continues.";
            _persistenceDecay.ToolTip = "Half-life 1 or 3 seconds, or NO FADE. All modes retain at most 16 synthetic sweeps.";
            _persistenceClear.ToolTip = "Clear display history and eviction count. In RUN, the next timer tick adds a new synthetic sweep.";
            _persistenceOverlay.ToolTip = "Show actual finite points from the latest retained synthetic sweep. Points do not fade; masked gap columns stay hidden.";
            _persistenceRun.Click += delegate { TogglePersistenceInput(); };
            _persistenceDecay.Click += delegate { CyclePersistenceDecay(); };
            _persistenceClear.Click += delegate { ClearPersistence(); };
            _persistenceOverlay.Click += delegate { _chart.TogglePersistenceOverlay(); };
            _persistenceControls.Children.Add(_persistenceRun);
            _persistenceControls.Children.Add(_persistenceDecay);
            _persistenceControls.Children.Add(_persistenceClear);
            _persistenceControls.Children.Add(_persistenceOverlay);
            legendRow.Children.Add(_persistenceControls);
            _editorControls = new WrapPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 4) };
            _editorDraw = Button("Editor: NAV");
            _editorDraw.ToolTip = "NAV: left drag pans. DRAW: left drag edits the synthetic table; release inside to apply, leaving the plot cancels. Right drag zooms in both modes.";
            _editorDraw.Click += delegate { _chart.ToggleEditorDraw(); };
            _editorUndo = Button("Undo 0/16"); _editorRedo = Button("Redo 0");
            _editorUndo.ToolTip = "Undo one committed synthetic stroke (up to 16). A pending preview is canceled.";
            _editorRedo.ToolTip = "Redo one previously undone synthetic stroke; a new edit clears redo.";
            _editorUndo.Click += delegate { _chart.UndoEditor(); };
            _editorRedo.Click += delegate { _chart.RedoEditor(); };
            _editorControls.Children.Add(_editorDraw);
            _editorControls.Children.Add(_editorUndo); _editorControls.Children.Add(_editorRedo);
            _editorScale = Button("Editor scale: 1x"); _editorOffset = Button("Editor offset: 0");
            _editorInvert = Button("Editor invert: OFF");
            _editorScale.ToolTip = _editorOffset.ToolTip = _editorInvert.ToolTip =
                "Display-only transform: shown = ±scale × stored + offset. It may move data outside the current view; the pencil uses the inverse.";
            _editorScale.Click += delegate { CycleEditorScale(); };
            _editorOffset.Click += delegate { CycleEditorOffset(); };
            _editorInvert.Click += delegate { ToggleEditorInvert(); };
            _editorControls.Children.Add(_editorScale); _editorControls.Children.Add(_editorOffset); _editorControls.Children.Add(_editorInvert);
            _editorBaseline = Button("Baseline: OFF");
            _editorBaseline.ToolTip = "Optional dashed original synthetic table, transformed like the current view. Toggling cancels an active draft.";
            _editorBaseline.Click += delegate { _chart.ToggleEditorBaseline(); };
            _editorControls.Children.Add(_editorBaseline);
            legendRow.Children.Add(_editorControls);
            var legendKeys = new WrapPanel();
            _legendFirst = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 10, 0) };
            _legendSecond = new TextBlock { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 10, 0) };
            _legend = new TextBlock { Foreground = Solid(0xB6, 0xC4, 0xD4), TextWrapping = TextWrapping.Wrap };
            legendKeys.Children.Add(_legendFirst);
            legendKeys.Children.Add(_legendSecond);
            legendRow.Children.Add(legendKeys);
            legendRow.Children.Add(_legend);
            Grid.SetRow(legendRow, 4);
            root.Children.Add(legendRow);

            _chart = new NativeChartSurface { MinHeight = 220 };
            Grid.SetRow(_chart, 5);
            root.Children.Add(_chart);

            var footer = new StackPanel { Margin = new Thickness(0, 10, 0, 0) };
            _state = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Solid(0xB6, 0xC4, 0xD4) };
            _pointerState = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Solid(0xA5, 0xB3, 0xC3),
                Margin = new Thickness(0, 3, 0, 0) };
            _cursorState = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Solid(0xD5, 0xC9, 0x9B),
                Margin = new Thickness(0, 3, 0, 0) };
            _spectrumBinState = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Solid(0xF0, 0xD6, 0x83),
                Margin = new Thickness(0, 3, 0, 0), Visibility = Visibility.Collapsed };
            _protocolBitState = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Solid(0xF0, 0xD6, 0x83),
                Margin = new Thickness(0, 3, 0, 0), Visibility = Visibility.Collapsed };
            _persistenceCellState = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Solid(0xF0, 0xD6, 0x83),
                Margin = new Thickness(0, 3, 0, 0), Visibility = Visibility.Collapsed };
            _editorSampleState = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Solid(0xF0, 0xD6, 0x83),
                Margin = new Thickness(0, 3, 0, 0), Visibility = Visibility.Collapsed };
            _editorCompareState = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Solid(0xB5, 0xB7, 0xC1),
                Margin = new Thickness(0, 3, 0, 0), Visibility = Visibility.Collapsed };
            footer.Children.Add(_state);
            footer.Children.Add(_pointerState);
            footer.Children.Add(_cursorState);
            footer.Children.Add(_spectrumBinState);
            footer.Children.Add(_protocolBitState);
            footer.Children.Add(_persistenceCellState);
            footer.Children.Add(_editorSampleState);
            footer.Children.Add(_editorCompareState);
            Grid.SetRow(footer, 6);
            root.Children.Add(footer);

            stftSection.Children.Add(new TextBlock { Text = "STFT TEST · SYNTHETIC CELLS OR COMPUTED SYNTHETIC INPUT",
                FontSize = 18, FontWeight = FontWeights.SemiBold });
            const string cellsDescription = "Explicit synthetic cells, not an STFT, live input, or measurement. Left drag pans; right drag zooms; click a cell; double-click fits. Muted rose bands are unknown gaps, not low dB.";
            const string calculatedDescription = "Product STFT on a synthetic chirp, Hann N=64, hop=32, 48 kS/s. Not board input or measurement. Bin-centred bands clipped at Nyquist differ from product floor-cell ownership. Rose is UNKNOWN.";
            var heatDescription = new TextBlock { Text = cellsDescription,
                Foreground = Solid(0xF0, 0xB8, 0x65), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) };
            stftSection.Children.Add(heatDescription);
            var heatmap = new NativeHeatmapSurface { Height = 320, MinHeight = 220 };
            var heatButtons = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var heatPalette = Button("Heat palette: COOL"); var heatRange = Button("Heat range: -110..0 dB");
            var heatFit = Button("Heat fit");
            var floorBox = new TextBox { Text = "-110", Width = 80, ToolTip = "Heat floor dB", Margin = new Thickness(3, 2, 8, 2) };
            var ceilingBox = new TextBox { Text = "0", Width = 80, ToolTip = "Heat ceiling dB", Margin = new Thickness(3, 2, 8, 2) };
            var applyRange = Button("Apply heat range");
            var rangeFeedback = new TextBlock { Text = "Color range only; source cells are unchanged.", Foreground = Solid(0xB6, 0xC4, 0xD4),
                Margin = new Thickness(0, 3, 0, 5), TextWrapping = TextWrapping.Wrap };
            var heatCells = Button("STFT cells TEST");
            var heatCalc = Button("STFT Hann CALC");
            var heatGap = Button("STFT gap CALC");
            var heatRect = Button("STFT Rect CALC"); var heatHamming = Button("STFT Hamming CALC");
            var heatHammingGap = Button("STFT Hamming gap");
            var heatHop16 = Button("STFT H16 TEST"); var heatHop16Gap = Button("STFT H16 gap");
            var heatHop64 = Button("STFT H64 TEST"); var heatHop64Gap = Button("STFT H64 gap");
            var heat256 = Button("STFT 256 PAGE"); var heat1024 = Button("STFT 1024 PAGE");
            var heat4096 = Button("STFT 4096 PAGE"); var heatPageGap = Button("STFT page GAP");
            var freqPrev = Button("STFT F prev"); var freqNext = Button("STFT F next");
            var timePrev = Button("STFT T prev"); var timeNext = Button("STFT T next");
            var cellPrev = Button("Cell T prev"); var cellNext = Button("Cell T next");
            var cellDown = Button("Cell F down"); var cellUp = Button("Cell F up");
            var cellFit = Button("Cell fit");
            cellFit.ToolTip = "Fit the selected supplied page-local cell with display context, including UNKNOWN cells. No interpolation, resolution or measurement is inferred.";
            cellFit.Click += delegate { heatmap.FitSelection(); };
            cellPrev.ToolTip = cellNext.ToolTip = cellDown.ToolTip = cellUp.ToolTip =
                "Move one adjacent supplied cell in the current page; unknown cells are not skipped. No wrap, interpolation, page switch or view change.";
            cellPrev.Click += delegate { heatmap.MoveSelection(0, -1); };
            cellNext.Click += delegate { heatmap.MoveSelection(0, 1); };
            cellDown.Click += delegate { heatmap.MoveSelection(-1, 0); };
            cellUp.Click += delegate { heatmap.MoveSelection(1, 0); };
            heatPalette.ToolTip = "COOL/WARM plus 16-level Lab approximations of ENF, MAGMA, VIRIDIS and GRAY; not product-exact palettes.";
            heatPalette.Click += delegate { heatmap.CyclePalette(); };
            heatRange.Click += delegate
            {
                heatmap.CycleRange(); floorBox.Text = heatmap.Floor.ToString("G17", CultureInfo.InvariantCulture);
                ceilingBox.Text = heatmap.Ceiling.ToString("G17", CultureInfo.InvariantCulture);
                rangeFeedback.Text = "Color range only; source cells are unchanged.";
            };
            applyRange.Click += delegate
            {
                double low, high;
                if (!TryHeatLevel(floorBox.Text, out low) || !TryHeatLevel(ceilingBox.Text, out high) || !heatmap.TrySetRange(low, high))
                {
                    rangeFeedback.Text = "Invalid heat range: use finite -1000..1000 dB, floor below ceiling, at least 0.000001 dB apart.";
                    return;
                }
                floorBox.Text = heatmap.Floor.ToString("G17", CultureInfo.InvariantCulture);
                ceilingBox.Text = heatmap.Ceiling.ToString("G17", CultureInfo.InvariantCulture);
                rangeFeedback.Text = "Color range only; source cells are unchanged.";
            };
            heatFit.Click += delegate { heatmap.FitView(); };
            heatButtons.Children.Add(heatPalette); heatButtons.Children.Add(heatRange); heatButtons.Children.Add(heatFit);
            heatButtons.Children.Add(heatCells); heatButtons.Children.Add(heatCalc); heatButtons.Children.Add(heatGap);
            heatButtons.Children.Add(heatRect); heatButtons.Children.Add(heatHamming); heatButtons.Children.Add(heatHammingGap);
            heatButtons.Children.Add(heatHop16); heatButtons.Children.Add(heatHop16Gap);
            heatButtons.Children.Add(heatHop64); heatButtons.Children.Add(heatHop64Gap);
            heatButtons.Children.Add(heat256); heatButtons.Children.Add(heat1024); heatButtons.Children.Add(heat4096);
            heatButtons.Children.Add(heatPageGap); heatButtons.Children.Add(freqPrev); heatButtons.Children.Add(freqNext);
            heatButtons.Children.Add(timePrev); heatButtons.Children.Add(timeNext);
            heatButtons.Children.Add(cellPrev); heatButtons.Children.Add(cellNext); heatButtons.Children.Add(cellDown); heatButtons.Children.Add(cellUp); heatButtons.Children.Add(cellFit);
            stftSection.Children.Add(heatButtons);
            var rangeInputs = new WrapPanel { Margin = new Thickness(0, 0, 0, 2) };
            rangeInputs.Children.Add(new TextBlock { Text = "Floor dB", VerticalAlignment = VerticalAlignment.Center });
            rangeInputs.Children.Add(floorBox);
            rangeInputs.Children.Add(new TextBlock { Text = "Ceiling dB", VerticalAlignment = VerticalAlignment.Center });
            rangeInputs.Children.Add(ceilingBox); rangeInputs.Children.Add(applyRange);
            stftSection.Children.Add(rangeInputs); stftSection.Children.Add(rangeFeedback); stftSection.Children.Add(heatmap);
            var heatStatus = new TextBlock { Foreground = Solid(0xB6, 0xC4, 0xD4), Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap };
            var slice = new NativeHeatmapSliceSurface { Height = 220, MinHeight = 160 };
            var sliceFit = Button("Slice fit"); sliceFit.IsEnabled = false;
            var sliceStatus = new TextBlock { Foreground = Solid(0xB6, 0xC4, 0xD4), TextWrapping = TextWrapping.Wrap,
                Text = "Click a heatmap cell to show its time column; synthetic display only." };
            sliceFit.Click += delegate { slice.FitView(); };
            slice.ViewChanged += delegate
            {
                sliceFit.IsEnabled = slice.Column != null;
                if (slice.Column == null) sliceStatus.Text = "Click a heatmap cell to show its time column; synthetic display only.";
                else
                {
                    NativeHeatmapColumn selected = slice.Column;
                    sliceStatus.Text = "Synthetic column " + selected.TimeStart.ToString("G6", CultureInfo.InvariantCulture) + "–"
                        + selected.TimeEnd.ToString("G6", CultureInfo.InvariantCulture) + " s · "
                        + selected.FiniteCount.ToString(CultureInfo.InvariantCulture) + " finite · "
                        + selected.GapCount.ToString(CultureInfo.InvariantCulture) + " UNKNOWN in entire column (not only viewport).";
                }
            };
            // The source belongs only to this synthetic page section. It is
            // kept so the comparison can call the actual product CellDb.
            StftResult pageSource = null; int firstFrame = 0, firstBin = 0; bool pageHasGap = false;
            heatmap.ViewChanged += delegate
            {
                heatPalette.Content = "Heat palette: " + heatmap.PaletteName;
                heatRange.Content = "Heat range: " + heatmap.Floor.ToString("G17", CultureInfo.InvariantCulture)
                    + ".." + heatmap.Ceiling.ToString("G17", CultureInfo.InvariantCulture) + " dB";
                slice.TrySetLevelRange(heatmap.Floor, heatmap.Ceiling);
                int row = heatmap.SelectedRow, col = heatmap.SelectedColumn;
                cellPrev.IsEnabled = heatmap.CanMoveSelection(0, -1); cellNext.IsEnabled = heatmap.CanMoveSelection(0, 1);
                cellDown.IsEnabled = heatmap.CanMoveSelection(-1, 0); cellUp.IsEnabled = heatmap.CanMoveSelection(1, 0);
                cellFit.IsEnabled = heatmap.CanFitSelection;
                if (col < 0) slice.Clear();
                else if (slice.Column == null || !ReferenceEquals(slice.Column.Map, heatmap.Data) || slice.Column.Column != col)
                    slice.SetColumn(new NativeHeatmapColumn(heatmap.Data, col));
                if (row < 0 || col < 0) heatStatus.Text = "Click a cell to inspect its explicit bounds; the result is synthetic, not a measurement.";
                else
                {
                    NativeHeatmap map = heatmap.Data; double level = map.LevelAt(row, col);
                    NativeHeatmapCellProjection cell;
                    bool projected = NativeHeatmapCellProjection.TryCreate(map, row, col, heatmap.Viewport, out cell);
                    string visibility = !projected ? "outside view or too narrow to project"
                        : cell.HasTimeStart && cell.HasTimeEnd && cell.HasFrequencyStart && cell.HasFrequencyEnd ? "fully visible" : "clipped; true edges only";
                    heatStatus.Text = "Cell r" + row.ToString(CultureInfo.InvariantCulture) + " c" + col.ToString(CultureInfo.InvariantCulture)
                        + " (page-local) · t " + map.TimeEdge(col).ToString("G6", CultureInfo.InvariantCulture) + "–"
                        + map.TimeEdge(col + 1).ToString("G6", CultureInfo.InvariantCulture) + " s · f "
                        + map.FrequencyEdge(row).ToString("G6", CultureInfo.InvariantCulture) + "–"
                        + map.FrequencyEdge(row + 1).ToString("G6", CultureInfo.InvariantCulture) + " Hz · "
                        + (double.IsNaN(level) ? "UNKNOWN GAP" : level.ToString("G6", CultureInfo.InvariantCulture) + " dB")
                        + " · " + visibility + " · synthetic cell, not a measurement.";
                    if (pageSource != null)
                    {
                        LabStftOwnershipComparison ownership;
                        if (ChartLabAnalysis.TryComparePagedStftCell(pageSource, map, firstFrame, firstBin, row, col, out ownership))
                        {
                            heatStatus.Text += " Ownership probe: time midpoint, 25% of frequency interval (not mouse coordinate): "
                                + ownership.Time.ToString("G17", CultureInfo.InvariantCulture) + " s, "
                                + ownership.Frequency.ToString("G17", CultureInfo.InvariantCulture) + " Hz. Lab frame "
                                + ownership.LabFrame.ToString(CultureInfo.InvariantCulture) + ", bin " + ownership.LabBin.ToString(CultureInfo.InvariantCulture)
                                + " → " + (double.IsNaN(ownership.LabDb) ? "UNKNOWN" : ownership.LabDb.ToString("G6", CultureInfo.InvariantCulture) + " dB")
                                + "; product CellDb frame " + ownership.ProductFrame.ToString(CultureInfo.InvariantCulture)
                                + ", bin " + ownership.ProductBin.ToString(CultureInfo.InvariantCulture) + " → "
                                + (double.IsNaN(ownership.ProductDb) ? "UNKNOWN" : ownership.ProductDb.ToString("G6", CultureInfo.InvariantCulture) + " dB")
                                + (ownership.LabFrame == ownership.ProductFrame && ownership.LabBin == ownership.ProductBin ? " · same cell." : " · DIFFERENT cells.")
                                + " Comparison only; not a marker or measurement.";
                        }
                        else heatStatus.Text += " Ownership comparison unavailable for this page/cell; no value inferred.";
                    }
                }
            };
            stftSection.Children.Add(heatStatus);
            stftSection.Children.Add(new TextBlock { Text = "FREQUENCY SLICE · SELECTED SYNTHETIC TIME COLUMN",
                FontSize = 15, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 12, 0, 4) });
            const string cellsSliceDescription = "Cell intervals use supplied frequency edges; no FFT/STFT or interpolation. Rose is unknown, bars are clipped to the visible dB range. Left drag pans; right drag zooms.";
            const string calculatedSliceDescription = "Computed synthetic STFT bin bands, centred and clipped at Nyquist; no interpolation. Rose marks unknown, bars are clipped to the visible dB range. Left drag pans; right drag zooms.";
            var sliceDescription = new TextBlock { Text = cellsSliceDescription,
                Foreground = Solid(0xF0, 0xB8, 0x65), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
            stftSection.Children.Add(sliceDescription);
            stftSection.Children.Add(sliceFit); stftSection.Children.Add(slice); stftSection.Children.Add(sliceStatus);
            // The source is deliberately local to this synthetic Lab section.
            // Pages copy exact cells; changing page clears selection/zoom, and
            // never changes an acquisition buffer or product analyzer.
            Action updatePageButtons = delegate
            {
                bool active = pageSource != null;
                freqPrev.IsEnabled = active && firstBin > 0;
                freqNext.IsEnabled = active && firstBin + NativeHeatmap.MaxRows < pageSource.Bins;
                timePrev.IsEnabled = active && firstFrame > 0;
                timeNext.IsEnabled = active && firstFrame + NativeHeatmap.MaxColumns < pageSource.FrameCount;
            };
            Action showPage = delegate
            {
                if (pageSource == null) return;
                int frames = Math.Min(NativeHeatmap.MaxColumns, pageSource.FrameCount - firstFrame);
                int bins = Math.Min(NativeHeatmap.MaxRows, pageSource.Bins - firstBin);
                NativeHeatmap map = ChartLabAnalysis.StftSnapshotPage(pageSource, firstFrame, frames, firstBin, bins);
                heatDescription.Text = "Product STFT on a synthetic chirp · Hann N=" + pageSource.FftSize.ToString(CultureInfo.InvariantCulture)
                    + " hop=" + pageSource.Hop.ToString(CultureInfo.InvariantCulture) + " · 48 kS/s · frames "
                    + firstFrame.ToString(CultureInfo.InvariantCulture) + "–" + (firstFrame + frames - 1).ToString(CultureInfo.InvariantCulture)
                    + " of " + pageSource.FrameCount.ToString(CultureInfo.InvariantCulture) + " · bins "
                    + firstBin.ToString(CultureInfo.InvariantCulture) + "–" + (firstBin + bins - 1).ToString(CultureInfo.InvariantCulture)
                    + " of " + pageSource.Bins.ToString(CultureInfo.InvariantCulture)
                    + " (zero-based). This is one exact page; other frames and bins are not shown. No pooling or interpolation."
                    + " Not board input or measurement. Bin-centred bands differ from product floor-cell ownership."
                    + (pageHasGap ? " Intentional sample gap: rose means UNKNOWN." : "");
                sliceDescription.Text = "Current page only · " + calculatedSliceDescription;
                heatmap.SetData(map); updatePageButtons();
            };
            Action<int, bool> loadPage = delegate(int size, bool gap)
            {
                StftResult source = ChartLabAnalysis.CalculatedPagedStftFixture(size, gap);
                pageSource = source; firstFrame = firstBin = 0; pageHasGap = gap; showPage();
            };
            Action leavePages = delegate { pageSource = null; updatePageButtons(); };
            Action<int, bool> loadHop = delegate(int hop, bool gap)
            {
                NativeHeatmap map = ChartLabAnalysis.CalculatedStftHopFixture(gap, hop);
                leavePages();
                heatDescription.Text = "Product STFT on synthetic chirp · Hann N=64 · hop=" + hop.ToString(CultureInfo.InvariantCulture)
                    + (hop == 16 ? " · 75% overlap · " : " · 0% overlap · ")
                    + map.Columns.ToString(CultureInfo.InvariantCulture) + " frames × 33 bins · 48 kS/s. Not board input or measurement."
                    + " Bin-centred bands differ from product floor-cell ownership."
                    + (hop == 64 ? " The last 32 input samples are outside complete frames." : " Every input sample lies in at least one complete frame.")
                    + (gap ? " Intentional invalid sample: rose is UNKNOWN, never zero." : " Clean synthetic input.");
                sliceDescription.Text = calculatedSliceDescription;
                heatmap.SetData(map);
            };
            heatHop16.Click += delegate { loadHop(16, false); };
            heatHop16Gap.Click += delegate { loadHop(16, true); };
            heatHop64.Click += delegate { loadHop(64, false); };
            heatHop64Gap.Click += delegate { loadHop(64, true); };
            heat256.Click += delegate { loadPage(256, false); };
            heat1024.Click += delegate { loadPage(1024, false); };
            heat4096.Click += delegate { loadPage(4096, false); };
            heatPageGap.Click += delegate { loadPage(256, true); };
            freqPrev.Click += delegate { if (pageSource != null && firstBin > 0) { firstBin -= NativeHeatmap.MaxRows; showPage(); } };
            freqNext.Click += delegate { if (pageSource != null && firstBin + NativeHeatmap.MaxRows < pageSource.Bins) { firstBin += NativeHeatmap.MaxRows; showPage(); } };
            timePrev.Click += delegate { if (pageSource != null && firstFrame > 0) { firstFrame -= NativeHeatmap.MaxColumns; showPage(); } };
            timeNext.Click += delegate { if (pageSource != null && firstFrame + NativeHeatmap.MaxColumns < pageSource.FrameCount) { firstFrame += NativeHeatmap.MaxColumns; showPage(); } };
            freqPrev.ToolTip = freqNext.ToolTip = "Frequency page; at most 129 bins. Selection and view reset when the page changes.";
            timePrev.ToolTip = timeNext.ToolTip = "Time page; at most 128 frames. Selection and view reset when the page changes.";
            heatPageGap.ToolTip = "Synthetic N=256 example with an invalid sample across the time-page boundary.";
            updatePageButtons();
            heatCells.Click += delegate { leavePages(); heatDescription.Text = cellsDescription; sliceDescription.Text = cellsSliceDescription;
                heatmap.SetData(ChartLabSamples.HeatmapDemo()); };
            heatCalc.Click += delegate { NativeHeatmap map = ChartLabAnalysis.CalculatedStftFixture(false);
                leavePages(); heatDescription.Text = calculatedDescription; sliceDescription.Text = calculatedSliceDescription; heatmap.SetData(map); };
            heatGap.Click += delegate { NativeHeatmap map = ChartLabAnalysis.CalculatedStftFixture(true);
                leavePages(); heatDescription.Text = calculatedDescription + " Intentional invalid sample produces unknown frames.";
                sliceDescription.Text = calculatedSliceDescription; heatmap.SetData(map); };
            heatRect.Click += delegate { NativeHeatmap map = ChartLabAnalysis.CalculatedStftFixture(false, WindowKind.Rect);
                leavePages(); heatDescription.Text = calculatedDescription.Replace("Hann", "Rect");
                sliceDescription.Text = calculatedSliceDescription; heatmap.SetData(map); };
            heatHamming.Click += delegate { NativeHeatmap map = ChartLabAnalysis.CalculatedStftFixture(false, WindowKind.Hamming);
                leavePages(); heatDescription.Text = calculatedDescription.Replace("Hann", "Hamming");
                sliceDescription.Text = calculatedSliceDescription; heatmap.SetData(map); };
            heatHammingGap.Click += delegate { NativeHeatmap map = ChartLabAnalysis.CalculatedStftFixture(true, WindowKind.Hamming);
                leavePages(); heatDescription.Text = calculatedDescription.Replace("Hann", "Hamming") + " Intentional invalid sample produces unknown frames.";
                sliceDescription.Text = calculatedSliceDescription; heatmap.SetData(map); };
            heatmap.SetData(ChartLabSamples.HeatmapDemo());
            page.Children.Add(stftSection);

            threeD.Children.Add(new TextBlock { Text = "3D TEST · INDEPENDENT SYNTHETIC WIREFRAME",
                FontSize = 18, FontWeight = FontWeights.SemiBold });
            const string meshDemoDescription = "37 × 29 normalized heights, with an intentional missing patch. CPU wireframe only; not STFT, board data, or a measurement. Left drag pans or rotates; right drag right/up zooms uniformly; double-click resets.";
            var meshDescription = new TextBlock { Text = meshDemoDescription,
                Foreground = Solid(0xF0, 0xB8, 0x65), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) };
            threeD.Children.Add(meshDescription);
            var mesh = new NativeMeshSurface { Height = 340, MinHeight = 220 };
            var meshButtons = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var rotate3D = Button("3D rotate +"); var reset3D = Button("3D reset"); var drag3D = Button("3D left: PAN");
            var meshDemo = Button("3D heights TEST"); var meshStft = Button("3D STFT CALC"); var meshGap = Button("3D STFT gap");
            var colors3D = Button("3D colors: SPECTRUM"); var axes3D = Button("3D axes: ON");
            var wires3D = Button("3D wires: X+Y"); var points3D = Button("3D points: OFF");
            var rowPrev3D = Button("3D row -"); var rowNext3D = Button("3D row +");
            var colPrev3D = Button("3D col -"); var colNext3D = Button("3D col +");
            rowPrev3D.ToolTip = rowNext3D.ToolTip = colPrev3D.ToolTip = colNext3D.ToolTip =
                "Move one original grid index, not screen direction. No wrap or skipping: UNKNOWN retains selection and is reported. Camera and 2D chart are unchanged; not a measurement.";
            rowPrev3D.Click += delegate { mesh.MoveSelectedVertex(-1, 0); };
            rowNext3D.Click += delegate { mesh.MoveSelectedVertex(1, 0); };
            colPrev3D.Click += delegate { mesh.MoveSelectedVertex(0, -1); };
            colNext3D.Click += delegate { mesh.MoveSelectedVertex(0, 1); };
            var top3D = Button("3D top"); var front3D = Button("3D front");
            var side3D = Button("3D side"); var oblique3D = Button("3D oblique");
            rotate3D.Click += delegate { mesh.Rotate(); };
            reset3D.Click += delegate { mesh.ResetView(); };
            drag3D.ToolTip = "Choose whether left drag pans the view or rotates yaw and pitch. Right drag always zooms uniformly.";
            drag3D.Click += delegate { mesh.ToggleDragMode(); };
            colors3D.ToolTip = "Spectrum colors use the mean normalized height of each finite edge; the scale is display-only.";
            colors3D.Click += delegate { mesh.ToggleSpectrumColors(); };
            axes3D.ToolTip = "Positive normalized X (columns), Y (rows) and Z (height) directions rotate with the camera; edge-on is a dot. This is not calibrated data or a robot coordinate frame.";
            axes3D.Click += delegate { mesh.ToggleAxes(); };
            wires3D.ToolTip = "Show existing X-aligned rows, Y-aligned columns, or both. This filters display only; unknown vertices remain disconnected.";
            wires3D.Click += delegate { mesh.CycleDirections(); };
            points3D.ToolTip = "Show original finite grid vertices only, independently of edge filters. Click a visible dot to inspect it; screen-space overlaps can be ambiguous. Counts are before clipping. Not a measurement.";
            points3D.Click += delegate { mesh.ToggleVertices(); };
            top3D.Click += delegate { mesh.ApplyPreset(NativeMeshPreset.Top); };
            front3D.Click += delegate { mesh.ApplyPreset(NativeMeshPreset.Front); };
            side3D.Click += delegate { mesh.ApplyPreset(NativeMeshPreset.Side); };
            oblique3D.Click += delegate { mesh.ApplyPreset(NativeMeshPreset.Oblique); };
            top3D.ToolTip = front3D.ToolTip = side3D.ToolTip = oblique3D.ToolTip =
                "Camera direction only: top X/Y, front X/Z, side -Y/Z, or default oblique. Pan and zoom are preserved; not calibrated or a robot frame.";
            meshDemo.Click += delegate { meshDescription.Text = meshDemoDescription; mesh.SetMesh(ChartLabSamples.MeshDemo()); };
            meshStft.Click += delegate { LabStftMesh data = ChartLabAnalysis.CalculatedStftMeshFixture(false);
                meshDescription.Text = StftMeshDescription(data, false); mesh.SetMesh(data.Mesh, data.FloorDb, data.CeilingDb, "dB"); };
            meshGap.Click += delegate { LabStftMesh data = ChartLabAnalysis.CalculatedStftMeshFixture(true);
                meshDescription.Text = StftMeshDescription(data, true); mesh.SetMesh(data.Mesh, data.FloorDb, data.CeilingDb, "dB"); };
            meshButtons.Children.Add(meshDemo); meshButtons.Children.Add(meshStft); meshButtons.Children.Add(meshGap);
            meshButtons.Children.Add(rotate3D); meshButtons.Children.Add(reset3D); meshButtons.Children.Add(drag3D); meshButtons.Children.Add(colors3D); meshButtons.Children.Add(axes3D);
            meshButtons.Children.Add(wires3D); meshButtons.Children.Add(points3D);
            meshButtons.Children.Add(rowPrev3D); meshButtons.Children.Add(rowNext3D); meshButtons.Children.Add(colPrev3D); meshButtons.Children.Add(colNext3D);
            meshButtons.Children.Add(top3D); meshButtons.Children.Add(front3D); meshButtons.Children.Add(side3D); meshButtons.Children.Add(oblique3D);
            threeD.Children.Add(meshButtons);
            threeD.Children.Add(mesh);
            var meshStatus = new TextBlock { Foreground = Solid(0xB6, 0xC4, 0xD4), Margin = new Thickness(0, 6, 0, 0),
                TextWrapping = TextWrapping.Wrap };
            mesh.ViewChanged += delegate
            {
                drag3D.Content = "3D left: " + (mesh.RotateOnLeftDrag ? "ROTATE" : "PAN");
                colors3D.Content = "3D colors: " + (mesh.SpectrumColors ? "SPECTRUM" : "MONO");
                axes3D.Content = "3D axes: " + (mesh.AxesVisible ? "ON" : "OFF");
                points3D.Content = "3D points: " + (mesh.VerticesVisible ? "ON" : "OFF");
                rowPrev3D.IsEnabled = mesh.CanMoveSelectedVertex(-1, 0); rowNext3D.IsEnabled = mesh.CanMoveSelectedVertex(1, 0);
                colPrev3D.IsEnabled = mesh.CanMoveSelectedVertex(0, -1); colNext3D.IsEnabled = mesh.CanMoveSelectedVertex(0, 1);
                wires3D.Content = "3D wires: " + (mesh.Directions == NativeMeshDirections.Both ? "X+Y"
                    : mesh.Directions == NativeMeshDirections.XRows ? "X only" : "Y only");
                meshStatus.Text = "Orthographic · yaw " + mesh.YawDegrees.ToString("0", CultureInfo.InvariantCulture)
                    + "° · pitch " + mesh.PitchDegrees.ToString("0", CultureInfo.InvariantCulture) + "° · zoom "
                    + mesh.View.Zoom.ToString("0.00", CultureInfo.InvariantCulture) + "× · "
                    + mesh.FilteredSegmentCount.ToString(CultureInfo.InvariantCulture) + " of "
                    + mesh.SegmentCount.ToString(CultureInfo.InvariantCulture) + " adjacent segments enabled before clipping; gaps are not bridged. "
                    + mesh.FiniteVertexCount.ToString(CultureInfo.InvariantCulture) + " finite source vertices before clipping; points may overlap.";
                NativeMeshVertex selectedVertex;
                if (!mesh.VerticesVisible) meshStatus.Text += " Points hidden; click inspection disabled.";
                else
                {
                    if (mesh.PickMessage.Length > 0) meshStatus.Text += " " + mesh.PickMessage;
                    if (mesh.TryGetSelectedVertex(out selectedVertex))
                        meshStatus.Text += " Selected r" + selectedVertex.Row.ToString(CultureInfo.InvariantCulture)
                            + " c" + selectedVertex.Column.ToString(CultureInfo.InvariantCulture) + " · normalized height "
                            + selectedVertex.Height.ToString("G6", CultureInfo.InvariantCulture)
                            + (mesh.SelectedVertexVisible ? " · marker visible." : " · marker offscreen or hidden by axes.")
                            + " Screen-space only, not depth or measurement.";
                    else if (mesh.PickMessage.Length == 0)
                        meshStatus.Text += " Click a visible original dot; near-overlaps are ambiguous. Screen-space only; not depth or measurement.";
                }
            };
            threeD.Children.Add(meshStatus);
            mesh.SetMesh(ChartLabSamples.MeshDemo());
            page.Children.Add(threeD);

            robotSection.Children.Add(new TextBlock { Text = "ROBOT TEST · OFFLINE SIMULATED SCHEMATIC",
                FontSize = 18, FontWeight = FontWeights.SemiBold });
            robotSection.Children.Add(new TextBlock { Text = "Four simulated revolute joints; arbitrary scene units. WORLD = BASE, right-handed, +Z up; X coral, Y teal, Z violet. Positive pitch raises a radial link. TCP is a point only, not a calibrated tool frame. Orthographic schematic has no depth or occlusion. Floor grid is a synthetic visual reference, not a work envelope. No device, telemetry, commands or safety validation.",
                Foreground = Solid(0xF0, 0xB8, 0x65), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 8) });
            var robot = new NativeRobotSurface { Height = 340, MinHeight = 220 };
            var robotControls = new WrapPanel { Margin = new Thickness(0, 0, 0, 4) };
            var robotA = Button("Robot pose A TEST"); var robotB = Button("Robot pose B TEST");
            var robotRotate = Button("Robot view rotate +"); var robotReset = Button("Robot view reset");
            var robotDrag = Button("Robot left: PAN");
            var robotTop = Button("Robot top"); var robotFront = Button("Robot front");
            var robotSide = Button("Robot side"); var robotOblique = Button("Robot oblique");
            var robotHistory = Button("Robot dots: OFF"); var robotClear = Button("Robot dots clear");
            var robotGrid = Button("Robot grid: ON"); var robotLabels = Button("Robot labels: ON");
            var yawMinus = Button("SIM yaw −15°"); var yawPlus = Button("SIM yaw +15°");
            var shoulderMinus = Button("SIM shoulder −15°"); var shoulderPlus = Button("SIM shoulder +15°");
            var elbowMinus = Button("SIM elbow −15°"); var elbowPlus = Button("SIM elbow +15°");
            var wristMinus = Button("SIM wrist −15°"); var wristPlus = Button("SIM wrist +15°");
            yawMinus.ToolTip = yawPlus.ToolTip = shoulderMinus.ToolTip = shoulderPlus.ToolTip =
                elbowMinus.ToolTip = elbowPlus.ToolTip = wristMinus.ToolTip = wristPlus.ToolTip =
                "OFFLINE synthetic angles only. ±π radians is a numeric demo bound, not a physical limit or safety check.";
            robotA.Click += delegate { robot.SetPose(NativeRobotPose.DemoA); };
            robotB.Click += delegate { robot.SetPose(NativeRobotPose.DemoB); };
            robotRotate.Click += delegate { robot.RotateView(); }; robotReset.Click += delegate { robot.ResetView(); };
            robotDrag.Click += delegate { robot.ToggleDragMode(); };
            robotTop.Click += delegate { robot.ApplyPreset(NativeMeshPreset.Top); };
            robotFront.Click += delegate { robot.ApplyPreset(NativeMeshPreset.Front); };
            robotSide.Click += delegate { robot.ApplyPreset(NativeMeshPreset.Side); };
            robotOblique.Click += delegate { robot.ApplyPreset(NativeMeshPreset.Oblique); };
            robotHistory.Click += delegate { robot.ToggleHistory(); }; robotClear.Click += delegate { robot.ClearHistory(); };
            robotGrid.Click += delegate { robot.ToggleGrid(); }; robotLabels.Click += delegate { robot.ToggleLabels(); };
            yawMinus.Click += delegate { robot.StepJoint(0, -1); }; yawPlus.Click += delegate { robot.StepJoint(0, 1); };
            shoulderMinus.Click += delegate { robot.StepJoint(1, -1); }; shoulderPlus.Click += delegate { robot.StepJoint(1, 1); };
            elbowMinus.Click += delegate { robot.StepJoint(2, -1); }; elbowPlus.Click += delegate { robot.StepJoint(2, 1); };
            wristMinus.Click += delegate { robot.StepJoint(3, -1); }; wristPlus.Click += delegate { robot.StepJoint(3, 1); };
            robotControls.Children.Add(robotA); robotControls.Children.Add(robotB);
            robotControls.Children.Add(robotRotate); robotControls.Children.Add(robotReset); robotControls.Children.Add(robotDrag);
            robotControls.Children.Add(robotTop); robotControls.Children.Add(robotFront); robotControls.Children.Add(robotSide); robotControls.Children.Add(robotOblique);
            robotControls.Children.Add(robotHistory); robotControls.Children.Add(robotClear);
            robotControls.Children.Add(robotGrid); robotControls.Children.Add(robotLabels);
            robotControls.Children.Add(yawMinus); robotControls.Children.Add(yawPlus);
            robotControls.Children.Add(shoulderMinus); robotControls.Children.Add(shoulderPlus);
            robotControls.Children.Add(elbowMinus); robotControls.Children.Add(elbowPlus);
            robotControls.Children.Add(wristMinus); robotControls.Children.Add(wristPlus);
            robotSection.Children.Add(robotControls);
            robotSection.Children.Add(new TextBlock { Text = "SIM pose draft in degrees (decimal point): yaw, shoulder, elbow, wrist. Draft changes nothing until Apply; ±180° is a numeric demo bound, not a physical limit.",
                Foreground = Solid(0xF0, 0xB8, 0x65), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 3) });
            var poseInput = new WrapPanel { Margin = new Thickness(0, 0, 0, 3) };
            var yawDraft = RobotDraftBox("yaw", robot.Scene.Pose.Yaw);
            var shoulderDraft = RobotDraftBox("shoulder", robot.Scene.Pose.Shoulder);
            var elbowDraft = RobotDraftBox("elbow", robot.Scene.Pose.Elbow);
            var wristDraft = RobotDraftBox("wrist", robot.Scene.Pose.Wrist);
            poseInput.Children.Add(new TextBlock { Text = "Yaw° ", VerticalAlignment = VerticalAlignment.Center }); poseInput.Children.Add(yawDraft);
            poseInput.Children.Add(new TextBlock { Text = "Shoulder° ", VerticalAlignment = VerticalAlignment.Center }); poseInput.Children.Add(shoulderDraft);
            poseInput.Children.Add(new TextBlock { Text = "Elbow° ", VerticalAlignment = VerticalAlignment.Center }); poseInput.Children.Add(elbowDraft);
            poseInput.Children.Add(new TextBlock { Text = "Wrist° ", VerticalAlignment = VerticalAlignment.Center }); poseInput.Children.Add(wristDraft);
            var loadPose = Button("Load SIM angles"); var applyPose = Button("Apply SIM pose");
            poseInput.Children.Add(loadPose); poseInput.Children.Add(applyPose); robotSection.Children.Add(poseInput);
            var poseInputNotice = new TextBlock { Text = "Draft only; no robot connection or motion.",
                Foreground = Solid(0xB6, 0xC4, 0xD4), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 4) };
            robotSection.Children.Add(poseInputNotice);
            loadPose.Click += delegate
            {
                NativeRobotPose current = robot.Scene.Pose;
                yawDraft.Text = RobotDegrees(current.Yaw); shoulderDraft.Text = RobotDegrees(current.Shoulder);
                elbowDraft.Text = RobotDegrees(current.Elbow); wristDraft.Text = RobotDegrees(current.Wrist);
                poseInputNotice.Text = "Draft loaded from current SIM pose; nothing applied or sent.";
            };
            applyPose.Click += delegate
            {
                NativeRobotPose pose;
                if (!NativeRobotPose.TryParseDegrees(yawDraft.Text, shoulderDraft.Text, elbowDraft.Text, wristDraft.Text, out pose))
                {
                    poseInputNotice.Text = "SIM pose refused: enter four finite degree values within ±180, using a decimal point; previous pose remains.";
                    return;
                }
                robot.SetPose(pose);
                poseInputNotice.Text = "SIM pose applied locally only; not a physical limit, measurement or motion command.";
            };
            robotSection.Children.Add(robot);
            var robotStatus = new TextBlock { Foreground = Solid(0xB6, 0xC4, 0xD4), TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 6, 0, 0) };
            robot.ViewChanged += delegate
            {
                NativeRobotPose pose = robot.Scene.Pose; NativeRobotPoint tcp = robot.Scene.Tcp;
                robotDrag.Content = "Robot left: " + (robot.RotateOnLeftDrag ? "ROTATE" : "PAN");
                robotHistory.Content = "Robot dots: " + (robot.HistoryVisible ? "ON" : "OFF");
                robotGrid.Content = "Robot grid: " + (robot.GridVisible ? "ON" : "OFF");
                robotLabels.Content = "Robot labels: " + (robot.LabelsVisible ? "ON" : "OFF");
                robotStatus.Text = "SIMULATED ONLY · yaw/shoulder/elbow/wrist " + pose.Yaw.ToString("0.###", CultureInfo.InvariantCulture)
                    + ", " + pose.Shoulder.ToString("0.###", CultureInfo.InvariantCulture) + ", " + pose.Elbow.ToString("0.###", CultureInfo.InvariantCulture)
                    + ", " + pose.Wrist.ToString("0.###", CultureInfo.InvariantCulture) + " rad · simulated TCP ("
                    + tcp.X.ToString("0.###", CultureInfo.InvariantCulture) + ", " + tcp.Y.ToString("0.###", CultureInfo.InvariantCulture)
                    + ", " + tcp.Z.ToString("0.###", CultureInfo.InvariantCulture) + ") scene units · camera yaw "
                    + robot.View.Yaw.ToString("0", CultureInfo.InvariantCulture) + "° / pitch "
                    + robot.View.Pitch.ToString("0", CultureInfo.InvariantCulture) + "° / zoom "
                    + robot.View.Zoom.ToString("0.00", CultureInfo.InvariantCulture) + "× · "
                    + robot.HistoryCount.ToString(CultureInfo.InvariantCulture) + "/16 pose snapshots, "
                    + (robot.HistoryDropped == long.MaxValue ? "≥" : "")
                    + robot.HistoryDropped.ToString(CultureInfo.InvariantCulture) + " oldest dropped since clear. "
                    + "Dots are discrete synthetic TCP snapshots, no path, speed or timing; only changed poses are recorded. "
                    + "±π rad is a numeric demo bound, not a physical joint limit. "
                    + "Left drag pans or rotates; right drag right/up zooms in. Not real state or measurement. " + robot.PoseMessage;
            };
            robotSection.Children.Add(robotStatus); robot.SetPose(NativeRobotPose.DemoA); page.Children.Add(robotSection);

            _chart.ViewportChanged += OnViewportChanged;
            _chart.PointerChanged += OnPointerChanged;
            LoadAnalog(false);
        }

        private static string RobotDegrees(double radians)
        {
            return ((radians / Math.PI) * 180.0).ToString("R", CultureInfo.InvariantCulture);
        }
        private static TextBox RobotDraftBox(string joint, double radians)
        {
            return new TextBox { Text = RobotDegrees(radians), Width = 76, Margin = new Thickness(0, 0, 8, 3),
                ToolTip = "SIM " + joint + " draft degrees (decimal point; local only)." };
        }

        private static string StftMeshDescription(LabStftMesh data, bool gap)
        {
            return "Independent product STFT of synthetic chirp, Hann N=64, hop=32, 48 kS/s"
                + (gap ? " · intentional invalid sample" : " · clean")
                + ". CPU index-grid wireframe: X frame-cell starts " + data.TimeFirst.ToString("G6", CultureInfo.InvariantCulture)
                + "–" + data.TimeLast.ToString("G6", CultureInfo.InvariantCulture) + " s; Y bin centres "
                + data.FrequencyFirst.ToString("G6", CultureInfo.InvariantCulture) + "–"
                + data.FrequencyLast.ToString("G6", CultureInfo.InvariantCulture) + " Hz; Z relative dB clipped to "
                + data.FloorDb.ToString("G6", CultureInfo.InvariantCulture) + ".."
                + data.CeilingDb.ToString("G6", CultureInfo.InvariantCulture) + " and normalized -1..1. "
                + data.Unknown.ToString(CultureInfo.InvariantCulture) + " UNKNOWN vertices, "
                + data.ClippedBelow.ToString(CultureInfo.InvariantCulture) + " below and "
                + data.ClippedAbove.ToString(CultureInfo.InvariantCulture) + " above display range. "
                + "No pooling; independent of 2D selection. Not board data, calibrated voltage, or a measurement. "
                + "Left drag pans or rotates; right drag zooms; double-click resets.";
        }

        private void LoadEditor()
        {
            NativeTrace table = ChartLabSamples.EditorTable();
            _sampleName = "EDITOR TEST: synthetic normalized table; missing 114–124 and seam before 188";
            _sampleCount = table.Count;
            SetLegend("● EDIT", Solid(0x57, 0xD5, 0xEC), "", null,
                "Synthetic table only; click a sample time to inspect. Not acquisition or a measurement.");
            ConfigureGroups(false, false);
            _chart.SetEditor(table, -1.1, 1.1);
        }

        private void CycleEditorScale()
        {
            NativeEditorTransform t = _chart.EditorTransform;
            double scale = t.Scale == 1.0 ? .5 : (t.Scale == .5 ? .75 : 1.0);
            _chart.SetEditorTransform(new NativeEditorTransform(scale, t.Offset, t.Inverted));
        }

        private void CycleEditorOffset()
        {
            NativeEditorTransform t = _chart.EditorTransform;
            double offset = t.Offset == 0 ? .1 : (t.Offset == .1 ? -.1 : 0);
            _chart.SetEditorTransform(new NativeEditorTransform(t.Scale, offset, t.Inverted));
        }

        private void ToggleEditorInvert()
        {
            NativeEditorTransform t = _chart.EditorTransform;
            _chart.SetEditorTransform(new NativeEditorTransform(t.Scale, t.Offset, !t.Inverted));
        }

        private void LoadAnalog(bool testArtifacts)
        {
            NativeTrace trace = testArtifacts ? ChartLabSamples.AnalogWithArtifacts() : ChartLabSamples.AnalogClean();
            _sampleName = testArtifacts
                ? "Analog TEST: intentional peak at 0.268 s, gap at 0.45–0.49 s and a seam near 0.73 s"
                : "Analog CLEAN: no inserted peak or gaps";
            _sampleCount = trace.Count;
            SetLegend("● A", Solid(0x57, 0xD5, 0xEC), "", null,
                "Shared X: time in seconds. Pointer position is not a measurement.");
            ConfigureGroups(false, false);
            _chart.SetTrace(trace, testArtifacts ? -1.4 : -0.8, testArtifacts ? 1.4 : 0.8);
        }

        private bool HasSpectrumPage
        {
            get { return _spectrumPages != null && ReferenceEquals(_chart.SpectrumTrace, _spectrumPageTrace); }
        }

        private void LoadPagedSpectrum(int size)
        {
            LabSpectrumPages pages = ChartLabAnalysis.PagedSpectrumFixture(size);
            _sampleName = "FFT PAGED TEST: synthetic two-tone · Rect · " + size.ToString(CultureInfo.InvariantCulture)
                + " input samples · product analyzer · not board data";
            _sampleCount = pages.BinCount;
            SetLegend("● FFT", Solid(0x57, 0xD5, 0xEC), "", null,
                "Original bins only; disjoint pages omit the seam segment. Page change refits and clears selection. "
                + "Product dB floor is −240 dB. Synthetic input, not acquisition or calibrated measurement.");
            ConfigureGroups(false, false);
            _spectrumPages = pages;
            ShowSpectrumPage(0);
        }

        private void ShowSpectrumPage(int page)
        {
            NativeTrace trace = _spectrumPages.Page(page);
            // Set identity before the synchronous ViewportChanged callback.
            _spectrumPage = page; _spectrumPageTrace = trace;
            _chart.SetSpectrum(trace, -120.0, 0.0);
        }

        private void MoveSpectrumPage(int delta)
        {
            if (!HasSpectrumPage || (delta != -1 && delta != 1)) return;
            int next = _spectrumPage + delta;
            if (next >= 0 && next < _spectrumPages.PageCount) ShowSpectrumPage(next);
        }

        private void LoadFilterResponse()
        {
            NativeFilterResponse response = ChartLabAnalysis.FilterResponseFixture();
            _sampleName = "FILTER RESPONSE TEST: synthetic FIR [1, −1] · 48 kS/s · product Core evaluator · not board data";
            _sampleCount = response.Count;
            SetLegend("● RESP", Solid(0x57, 0xD5, 0xEC), "", null,
                "Hz / dB · boundary arrows: −∞ / +∞, not finite floor values. NaN: unknown gap. "
                + "−∞ " + response.NegativeInfinityCount.ToString(CultureInfo.InvariantCulture)
                + " · +∞ " + response.PositiveInfinityCount.ToString(CultureInfo.InvariantCulture)
                + " · unknown " + response.UnknownCount.ToString(CultureInfo.InvariantCulture)
                + ". Synthetic only; not a product Designer view or measurement.");
            ConfigureGroups(false, false);
            double dbMin, dbMax;
            // The fixture has finite values. The explicit fallback is an empty
            // display range, not a replacement for any original dB sample.
            if (!response.TryGetPaddedFiniteDbRange(out dbMin, out dbMax)) { dbMin = -120; dbMax = 8; }
            _chart.SetFilterResponse(response, dbMin, dbMax);
        }

        private void UpdateFilterResponseFixture()
        {
            NativeFilterResponse response = ChartLabAnalysis.FilterResponseUpdateFixture();
            _sampleName = "FILTER UPDATE TEST: synthetic FIR [0.5, 0.5] · 48 kS/s · product Core evaluator · not board data";
            _sampleCount = response.Count;
            SetLegend("● RESP", Solid(0x57, 0xD5, 0xEC), "", null,
                "Hz / dB · retained view may clip new values; Fit restores the new finite range. "
                + "−∞ " + response.NegativeInfinityCount.ToString(CultureInfo.InvariantCulture)
                + " · +∞ " + response.PositiveInfinityCount.ToString(CultureInfo.InvariantCulture)
                + " · unknown " + response.UnknownCount.ToString(CultureInfo.InvariantCulture)
                + ". Synthetic only; not a product Designer view or measurement.");
            ConfigureGroups(false, false);
            double dbMin, dbMax;
            if (!response.TryGetPaddedFiniteDbRange(out dbMin, out dbMax)) { dbMin = -120; dbMax = 8; }
            _chart.UpdateFilterResponse(response, dbMin, dbMax, true);
        }

        private void LoadSpectrum()
        {
            NativeTrace trace = ChartLabSamples.SpectrumDemo();
            _sampleName = "SPECTRUM TEST: synthetic frequency bins, not FFT output";
            _sampleCount = trace.Count;
            SetLegend("● SPEC", Solid(0x57, 0xD5, 0xEC), "", null,
                "Hz / dB are demonstration coordinates only; not an FFT, instrument input, or measurement.");
            ConfigureGroups(false, false);
            _chart.SetSpectrum(trace, -120.0, 0.0);
        }

        private void LoadCalculatedSpectrum(WindowKind window)
        {
            NativeTrace trace = ChartLabAnalysis.CalculatedSpectrumFixture(window);
            _sampleName = "FFT CALC TEST: synthetic two-tone input · product analyzer · " + window
                + " · 1024 samples at 48 kS/s · not board data";
            _sampleCount = trace.Count;
            SetLegend("● FFT", Solid(0x57, 0xD5, 0xEC), "", null,
                "Computed by the product analyzer from a synthetic waveform. Not acquisition or calibrated measurement.");
            ConfigureGroups(false, false);
            _chart.SetSpectrum(trace, -120.0, 0.0);
        }

        private void LoadKaiserSpectrum(double beta)
        {
            NativeTrace trace = ChartLabAnalysis.CalculatedKaiserSpectrumFixture(beta);
            _sampleName = "FFT CALC TEST: synthetic two-tone input · product analyzer · Kaiser β="
                + beta.ToString("R", CultureInfo.InvariantCulture) + " · symmetric N−1 · 1024 samples at 48 kS/s · not board data";
            _sampleCount = trace.Count;
            SetLegend("● FFT", Solid(0x57, 0xD5, 0xEC), "", null,
                "Product analyzer applied to a synthetic waveform. Not acquisition or calibrated measurement.");
            ConfigureGroups(false, false);
            _chart.SetSpectrum(trace, -120.0, 0.0);
        }

        private void LoadProtocol()
        {
            NativeChartDocument document = ChartLabSamples.ProtocolDemo();
            NativeProtocolGuides guides = ChartLabSamples.ProtocolDemoGuides(document);
            _sampleName = "PROTOCOL TEST: synthetic explicit frame, bit and marker metadata";
            _sampleCount = document.SeriesAt(0).Trace.Count + document.SeriesAt(1).Trace.Count;
            SetLegend("● ENC", Solid(0xEC, 0xB0, 0x5D), "● DEC", Solid(0x7C, 0xC9, 0xED),
                "Explicit synthetic guide times only; no product encoder/decoder connection. Unknown spans are suppressed.");
            ConfigureGroups(false, false);
            _chart.SetDocument(document);
            _chart.SetProtocolGuides(guides);
        }

        private void LoadUartEncoder(bool evenParity)
        {
            LabProtocolSnapshot snapshot = ChartLabProtocol.EncoderSnapshot(ChartLabProtocol.UartFixture(evenParity));
            _sampleName = "UART ENC TEST: product preview of synthetic 0x45 0xA5 · " + (evenParity ? "8E1" : "8N1")
                + " · no device output";
            _sampleCount = snapshot.Document.SeriesAt(0).Trace.Count;
            SetLegend("● ENC", Solid(0xEC, 0xB0, 0x5D), "", null,
                "One synthetic encoder preview pass, not hardware output. Bit times are explicit; bit group is unspecified. Encoder command/cycle lane is a display convention (TX); bit role is supplied by the plan.");
            ConfigureGroups(false, false);
            _chart.SetDocument(snapshot.Document);
            _chart.SetProtocolGuides(snapshot.Guides);
        }

        private void LoadI2cEncoder()
        {
            LabProtocolSnapshot snapshot = ChartLabProtocol.EncoderSnapshot(ChartLabProtocol.I2cFixture());
            _sampleName = "I2C ENC TEST: product preview of synthetic 0x50 W / 0x45 · no device output";
            _sampleCount = snapshot.Document.SeriesAt(0).Trace.Count + snapshot.Document.SeriesAt(1).Trace.Count;
            SetLegend("● SCL", Solid(0xEC, 0xB0, 0x5D), "● SDA", Solid(0x7C, 0xC9, 0xED),
                "Synthetic encoder preview only; ACK is a generated level, not a peripheral acknowledgement. Bit group is unspecified. Encoder command/cycle lane is a display convention (SDA); bit role is supplied by the plan.");
            ConfigureGroups(false, false);
            _chart.SetDocument(snapshot.Document);
            _chart.SetProtocolGuides(snapshot.Guides);
        }

        private void LoadI2cComparison(bool insertSeam)
        {
            LabI2cComparison comparison = ChartLabProtocol.I2cComparison(insertSeam);
            LabProtocolSnapshot snapshot = comparison.Snapshot;
            _sampleName = "I2C DEC TEST: product decoder on 8× simulated preview · "
                + (insertSeam ? "intentional seam" : "clean") + " · no device capture or output";
            _sampleCount = 0;
            for (int i = 0; i < snapshot.Document.Count; i++) _sampleCount += snapshot.Document.SeriesAt(i).Trace.Count;
            SetLegend("● ENC SCL", Solid(0xEC, 0xB0, 0x5D), "● ENC SDA", Solid(0x7C, 0xC9, 0xED),
                "SIM SCL/SDA are copies, not real bus input; ACK is generated, not observed. Decoder rows/warnings: "
                + comparison.DecoderSummary + " Decoder byte bands copy row/annotation spans, not a transaction or a complete ACK cell. START/RESTART/STOP remain conditions; markers are derived from decoder row starts; no bit group inferred. Encoder command/cycle lane is a display convention (ENC SDA); row markers are assigned to SIM SDA by convention when the row has no lane.");
            ConfigureGroups(false, false);
            _chart.SetDocument(snapshot.Document);
            _chart.SetProtocolGuides(snapshot.Guides);
        }

        private void LoadUartComparison(bool corruptParity, bool insertSeam)
        {
            LabUartComparison comparison = ChartLabProtocol.UartComparison(corruptParity, insertSeam);
            LabProtocolSnapshot snapshot = comparison.Snapshot;
            _sampleName = "UART DEC TEST: product decoder on 8× simulated preview, 8E1 · "
                + (corruptParity ? "intentional parity error" : (insertSeam ? "intentional seam" : "clean"))
                + " · no device capture or output";
            _sampleCount = snapshot.Document.SeriesAt(0).Trace.Count + snapshot.Document.SeriesAt(1).Trace.Count;
            SetLegend("● ENC preview", Solid(0xEC, 0xB0, 0x5D), "● RX sim", Solid(0x7C, 0xC9, 0xED),
                "Decoder rows/warnings: " + comparison.DecoderSummary
                + " Decoder word bands copy explicit annotation spans; row errors remain separate. Marker at a parity-error row start is derived from the decoder row; no bit group inferred. Encoder command/cycle lane is a display convention (TX); an unassigned row marker is placed on RX sim by convention.");
            ConfigureGroups(false, false);
            _chart.SetDocument(snapshot.Document);
            _chart.SetProtocolGuides(snapshot.Guides);
        }

        private void LoadDigital(bool testArtifacts)
        {
            NativeTrace trace = testArtifacts ? ChartLabSamples.DigitalWithGaps() : ChartLabSamples.DigitalClean();
            _sampleName = testArtifacts
                ? "Digital TEST: intentional gaps near 0.42 s and 0.78 s"
                : "Digital CLEAN: no inserted gaps";
            _sampleCount = trace.Count;
            SetLegend("● D", Solid(0xEC, 0xB0, 0x5D), "", null,
                "Steps change only at the synthetic sample timestamps.");
            ConfigureGroups(false, false);
            _chart.SetTrace(trace, -0.2, 1.2);
        }

        private void LoadPair()
        {
            NativeChartDocument document = ChartLabSamples.AnalogPair();
            _sampleName = "Analog PAIR: two clean synthetic traces, shared scale";
            _sampleCount = document.SeriesAt(0).Trace.Count + document.SeriesAt(1).Trace.Count;
            SetLegend("● A", Solid(0x57, 0xD5, 0xEC), "● B", Solid(0xB7, 0xE8, 0x7B),
                "Same display scale. No hardware or synchronization claim.");
            ConfigureGroups(true, false);
            _chart.SetDocument(document);
        }

        private void LoadLanes(bool testGap)
        {
            NativeChartDocument document = ChartLabSamples.DigitalLanes(testGap);
            _sampleName = testGap
                ? "16 lanes TEST: L08 missing 0.37–0.45 s and break near 0.75 s"
                : "16 lanes CLEAN: synthetic patterns without inserted gaps";
            _sampleCount = document.Count * document.SeriesAt(0).Trace.Count;
            SetLegend("", null, "", null,
                "L01–L16 · synthetic display lanes, not board ports. Enlarge the window for all labels.");
            ConfigureGroups(false, true);
            _chart.SetDocument(document);
        }

        private void LoadDense()
        {
            NativeDenseAnalog record = ChartLabSamples.DenseAnalogWithArtifacts();
            _sampleName = "Dense TEST: intentional peaks near 0.305 and 0.641 s; gap 0.45–0.49 s; seam near 0.75 s";
            _sampleCount = record.Count;
            SetLegend("● A", Solid(0x57, 0xD5, 0xEC), "", null,
                DenseRangeLegend);
            ConfigureGroups(false, false);
            _chart.SetDenseAnalog(record, -1.3, 1.3);
        }

        private void LoadXy()
        {
            NativeXyTrace trace = ChartLabSamples.XyWithGaps();
            NativeViewport fit;
            if (!NativeViewport.TryCreate(-1.1, 1.1, -1.1, 1.1, out fit)) throw new InvalidOperationException("Invalid XY fixture view.");
            _sampleName = "XY TEST: synthetic index-paired X/Y; missing pairs 250–300 and seam at 750";
            _sampleCount = trace.Count;
            SetLegend("● XY", Solid(0x57, 0xD5, 0xEC), "", null,
                XyTraceLegend);
            ConfigureGroups(false, false);
            _chart.SetXyTrace(trace, fit);
        }

        private void LoadXyTrail()
        {
            NativeXyFrameSet frames = ChartLabSamples.XyTrailFrames();
            NativeViewport fit;
            if (!NativeViewport.TryCreate(-1.1, 1.1, -1.1, 1.1, out fit)) throw new InvalidOperationException("Invalid XY fixture view.");
            _sampleName = "XY TRAIL TEST: 5 synthetic frames; missing pairs 250–300 and seam at 750 in each";
            _sampleCount = 0;
            for (int i = 0; i < frames.Count; i++) _sampleCount += frames.FrameAt(i).Count;
            SetLegend("● XY latest", Solid(0x57, 0xD5, 0xEC), "", null, XyTraceLegend);
            ConfigureGroups(false, false);
            _chart.SetXyFrames(frames, fit);
        }

        private void LoadPersistence()
        {
            StopPersistence();
            _persistenceRunning = true; _persistenceHalfLife = 1.0;
            NativeViewport fit;
            if (!NativeViewport.TryCreate(0, 1, -0.8, 0.8, out fit)) throw new InvalidOperationException("Invalid persistence fixture view.");
            _sampleName = "PERSISTENCE TEST: synthetic sweeps; gap 0.45–0.49 s and seam near 0.73 s";
            SetLegend("● PERSISTENCE", Solid(0x57, 0xD5, 0xEC), "", null, "Synthetic, not a measurement.");
            ConfigureGroups(false, false);
            var history = new NativePersistenceHistory();
            double now = _persistenceNow();
            if (!ValidPersistenceTime(now, 0))
            {
                _sampleName += " · host clock error; playback stopped";
                _chart.SetPersistence(history, fit, 0, 1.0);
                return;
            }
            history = history.Append(ChartLabSamples.PersistenceSweep(0), now);
            _persistenceHistory = history; _persistencePhase = 1;
            _chart.SetPersistence(history, fit, now, _persistenceHalfLife);
            _persistenceTimer.Start();
            OnViewportChanged(this, EventArgs.Empty); // controls see the started timer immediately
        }

        private static bool ValidPersistenceTime(double now, double previous)
        { return NativeTrace.IsFinite(now) && now >= previous && now <= NativeTrace.CoordinateLimit; }

        private void OnPersistenceTick(object sender, EventArgs e)
        {
            if (!_persistenceTimer.IsEnabled || _persistenceHistory == null || !_chart.IsPersistence) { StopPersistence(); return; }
            double now;
            if (!TryReadPersistenceTime(out now)) return;
            // One delivered tick yields at most one synthetic sweep. A delayed
            // dispatcher never fabricates the ticks or timestamps it missed.
            NativePersistenceHistory next = _persistenceHistory;
            if (_persistenceRunning)
            {
                next = _persistenceHistory.Append(ChartLabSamples.PersistenceSweep(_persistencePhase), now);
                _persistencePhase = (_persistencePhase + 1) % 32;
            }
            _persistenceHistory = next;
            _chart.UpdatePersistence(next, now, _persistenceHalfLife);
        }

        private bool TryReadPersistenceTime(out double now)
        {
            now = _persistenceNow();
            if (ValidPersistenceTime(now, _chart.PersistenceTime)) return true;
            _persistenceTimer.Stop();
            _sampleName += " · host clock error; playback stopped";
            OnViewportChanged(this, EventArgs.Empty);
            return false;
        }

        private bool CanControlPersistence()
        { return _chart.IsPersistence && _persistenceTimer.IsEnabled && _persistenceHistory != null; }

        private void TogglePersistenceInput()
        {
            if (!CanControlPersistence()) return;
            _persistenceRunning = !_persistenceRunning;
            OnViewportChanged(this, EventArgs.Empty);
        }

        private void CyclePersistenceDecay()
        {
            if (!CanControlPersistence()) return;
            double now;
            if (!TryReadPersistenceTime(out now)) return;
            _persistenceHalfLife = _persistenceHalfLife == 1.0 ? 3.0
                : (_persistenceHalfLife == 3.0 ? double.PositiveInfinity : 1.0);
            _chart.UpdatePersistence(_persistenceHistory, now, _persistenceHalfLife);
        }

        private void ClearPersistence()
        {
            if (!CanControlPersistence()) return;
            double now;
            if (!TryReadPersistenceTime(out now)) return;
            _persistenceHistory = new NativePersistenceHistory();
            _chart.UpdatePersistence(_persistenceHistory, now, _persistenceHalfLife);
        }

        private void StopPersistence()
        { _persistenceTimer.Stop(); _persistenceHistory = null; }

        private void SetLegend(string first, Brush firstBrush, string second, Brush secondBrush, string description)
        {
            _legendFirst.Text = first;
            _legendFirst.Foreground = firstBrush;
            _legendSecond.Text = second;
            _legendSecond.Foreground = secondBrush;
            _legend.Text = description;
        }

        private void ConfigureGroups(bool pair, bool lanes)
        {
            bool enabled = pair || lanes;
            _groupFirst.IsEnabled = _groupSecond.IsEnabled = _groupAll.IsEnabled = enabled;
            _groupFirst.Content = pair ? "A only" : (lanes ? "L01–L08" : "First group");
            _groupSecond.Content = pair ? "B only" : (lanes ? "L09–L16" : "Second group");
            _groupAll.Content = pair ? "A + B" : (lanes ? "All lanes" : "All series");
        }

        private void ShowGroup(int group)
        {
            if (_chart.Layout == NativeChartLayout.AnalogOverlay && _chart.SeriesCount == 2)
                _chart.SetVisibleMask(group == 0 ? 1 : (group == 1 ? 2 : 3));
            else if (_chart.Layout == NativeChartLayout.DigitalLanes && _chart.SeriesCount == 16)
                _chart.SetVisibleMask(group == 0 ? 0x00FF : (group == 1 ? 0xFF00 : 0xFFFF));
        }

        private void ToggleTestAnnotations()
        {
            if (_chart.AnnotationCount != 0)
            {
                _chart.SetAnnotations(new NativeAnnotationSet(new NativeAnnotation[0]));
                return;
            }
            NativeViewport v = _chart.Viewport;
            double start = v.XMin + .55 * v.XSpan, end = v.XMin + .8 * v.XSpan;
            if (end <= start) { start = v.XMin; end = v.XMax; }
            var marker = NativeAnnotation.Marker(v.XMin + .25 * v.XSpan, "TEST marker");
            var region = NativeAnnotation.Region(start, end, "TEST region");
            NativeAnnotation[] items = _chart.Layout == NativeChartLayout.AnalogOverlay
                ? new[] { marker, region, NativeAnnotation.Guide(v.YMin + .75 * v.YSpan, "TEST guide") }
                : new[] { marker, region };
            _chart.SetAnnotations(new NativeAnnotationSet(items));
        }

        private void UpdateDisplayControls()
        {
            bool activePersistence = _chart.IsPersistence;
            _editorControls.Visibility = _chart.IsEditor ? Visibility.Visible : Visibility.Collapsed;
            _editorDraw.IsEnabled = _chart.IsEditor && (_chart.VisibleMask & 1) != 0;
            _editorDraw.Content = "Editor: " + (_chart.EditorDrawEnabled ? "DRAW" : "NAV");
            _editorUndo.IsEnabled = _chart.CanUndoEditor; _editorRedo.IsEnabled = _chart.CanRedoEditor;
            _editorUndo.Content = "Undo " + _chart.EditorUndoDepth.ToString(CultureInfo.InvariantCulture) + "/16";
            _editorRedo.Content = "Redo " + _chart.EditorRedoDepth.ToString(CultureInfo.InvariantCulture);
            _editorScale.IsEnabled = _editorOffset.IsEnabled = _editorInvert.IsEnabled = _chart.IsEditor;
            NativeEditorTransform transform = _chart.EditorTransform;
            _editorScale.Content = "Editor scale: " + transform.Scale.ToString("0.##", CultureInfo.InvariantCulture) + "x";
            _editorOffset.Content = "Editor offset: " + transform.Offset.ToString("+0.0;-0.0;0", CultureInfo.InvariantCulture);
            _editorInvert.Content = "Editor invert: " + (transform.Inverted ? "ON" : "OFF");
            _editorBaseline.IsEnabled = _chart.IsEditor;
            _editorBaseline.Content = "Baseline: " + (_chart.EditorBaselineEnabled ? "ON" : "OFF");
            _persistenceControls.Visibility = activePersistence ? Visibility.Visible : Visibility.Collapsed;
            bool canControl = CanControlPersistence();
            _persistenceRun.IsEnabled = _persistenceDecay.IsEnabled = _persistenceClear.IsEnabled = canControl;
            _persistenceOverlay.IsEnabled = activePersistence;
            _persistenceOverlay.Content = "Latest points: " + (_chart.PersistenceOverlayEnabled ? "ON" : "OFF");
            _persistenceRun.Content = "Sweeps: " + (!canControl ? "STOPPED" : (_persistenceRunning ? "RUN" : "HOLD"));
            _persistenceDecay.Content = "Decay: " + (double.IsPositiveInfinity(_persistenceHalfLife) ? "NO FADE"
                : _persistenceHalfLife.ToString("0.0", CultureInfo.InvariantCulture) + "s");
            _axisSide.Content = "Y axis: " + (_chart.ValueAxisOnRight ? "RIGHT" : "LEFT");
            _axisSide.IsEnabled = _chart.Layout == NativeChartLayout.AnalogOverlay;
            _gutterLabel.Content = "Gutter +" + _chart.AxisGutterExtra.ToString("0", CultureInfo.InvariantCulture) + " DIP";
            _analogMode.IsEnabled = _chart.Layout == NativeChartLayout.AnalogOverlay && !_chart.IsXyDensity && !_chart.IsPersistence && !_chart.SpectrumBarsEnabled;
            _spectrumBars.IsEnabled = _chart.IsSpectrum && !_chart.IsFilterResponse;
            _spectrumBars.Content = "Spectrum bars: " + (_chart.SpectrumBarsEnabled ? "ON" : "OFF");
            _spectrumMax.IsEnabled = _chart.CanSelectSpectrumBin;
            _spectrumPrev.IsEnabled = _chart.CanMoveSpectrumBin(-1); _spectrumNext.IsEnabled = _chart.CanMoveSpectrumBin(1);
            _spectrumCenter.IsEnabled = _chart.CanCenterSpectrumBin;
            bool paged = HasSpectrumPage;
            _pagePrev.IsEnabled = paged && _spectrumPage > 0;
            _pageNext.IsEnabled = paged && _spectrumPage + 1 < _spectrumPages.PageCount;
            _pageState.Text = !paged ? "FFT pages: not active" : "FFT page "
                + (_spectrumPage + 1).ToString(CultureInfo.InvariantCulture) + "/" + _spectrumPages.PageCount.ToString(CultureInfo.InvariantCulture)
                + " · original bins " + _spectrumPages.StartOf(_spectrumPage).ToString(CultureInfo.InvariantCulture) + "–"
                + (_spectrumPages.StartOf(_spectrumPage) + _spectrumPages.CountOf(_spectrumPage) - 1).ToString(CultureInfo.InvariantCulture)
                + "/" + _spectrumPages.BinCount.ToString(CultureInfo.InvariantCulture) + " · page only";
            _protocolFilter.IsEnabled = _chart.ProtocolGuideCount > 0;
            _protocolFilter.Content = "Protocol: " + (_chart.ProtocolGuideCount == 0 ? "unavailable"
                : (_chart.ProtocolMask == 3 ? "ALL" : (_chart.ProtocolMask == 1 ? "ENC" : (_chart.ProtocolMask == 2 ? "DEC" : "OFF"))));
            bool hasGuides = _chart.ProtocolGuideCount > 0;
            _protocolBands.IsEnabled = _protocolBits.IsEnabled = _protocolMarkers.IsEnabled = hasGuides;
            _protocolBands.Content = "Protocol bands: " + (!hasGuides ? "unavailable" : ((_chart.ProtocolDetails & NativeProtocolDetails.Bands) != 0 ? "ON" : "OFF"));
            _protocolBits.Content = "Protocol bits: " + (!hasGuides ? "unavailable" : ((_chart.ProtocolDetails & NativeProtocolDetails.Bits) != 0 ? "ON" : "OFF"));
            _protocolMarkers.Content = "Protocol markers: " + (!hasGuides ? "unavailable" : ((_chart.ProtocolDetails & NativeProtocolDetails.Markers) != 0 ? "ON" : "OFF"));
            bool hasBits = hasGuides && (_chart.ProtocolDetails & NativeProtocolDetails.Bits) != 0;
            _protocolBitGrid.IsEnabled = _protocolBitBadges.IsEnabled = hasBits;
            _protocolBitGrid.Content = "Bit grid: " + (!hasGuides ? "unavailable" : (_chart.ProtocolBitGridVisible ? "ON" : "OFF"));
            _protocolBitBadges.Content = "Bit badges: " + (!hasGuides ? "unavailable" : (_chart.ProtocolBitBadgesVisible ? "ON" : "OFF"));
            int cycleCount = _chart.ProtocolCycleCount, cyclePosition = _chart.ProtocolCyclePosition;
            _cycleFirst.IsEnabled = cycleCount > 0;
            _cyclePrev.IsEnabled = cyclePosition > 0;
            _cycleNext.IsEnabled = cycleCount > 0 && cyclePosition < cycleCount - 1;
            NativeProtocolGuide cycleFocus = _chart.ProtocolCycleFocus;
            _cycleState.Text = cycleCount == 0 ? "ENC cycle: no visible known spans" : "ENC cycle: "
                + (cyclePosition < 0 ? "—" : (cyclePosition + 1).ToString(CultureInfo.InvariantCulture))
                + "/" + cycleCount.ToString(CultureInfo.InvariantCulture)
                + (cyclePosition < 0 ? " · explicit preview" : " · " + _chart.ProtocolCycleLabel + " · last focus, preview only"
                    + " · lane " + (cycleFocus.Lane + 1).ToString(CultureInfo.InvariantCulture) + ": " + LaneProvenanceText(cycleFocus.LaneProvenance));
            int frameCount = _chart.ProtocolFrameCount, framePosition = _chart.ProtocolFramePosition;
            _frameFirst.IsEnabled = frameCount > 0;
            _framePrev.IsEnabled = framePosition > 0;
            _frameNext.IsEnabled = frameCount > 0 && framePosition < frameCount - 1;
            _frameInspect.IsEnabled = _chart.CanInspectProtocolFrames;
            _frameInspect.Content = "Click: " + (_chart.ProtocolFrameInspectEnabled ? "FRAME" : "BIT");
            _frameHighlight.IsEnabled = frameCount > 0;
            _frameHighlight.Content = "Frame highlight: " + (_chart.ProtocolFrameHighlightEnabled ? "ON" : "OFF");
            NativeProtocolGuide frameFocus = _chart.ProtocolFrameFocus;
            NativeProtocolFrameProjection frameProjection;
            string frameVisibility = frameFocus == null ? "" : !NativeProtocolFrameProjection.TryCreate(frameFocus, _chart.Viewport, out frameProjection)
                ? " · offscreen or too narrow to project" : frameProjection.HasStartBoundary && frameProjection.HasEndBoundary ? " · fully visible" : " · clipped";
            _frameState.Text = frameCount == 0 ? "Frame: no visible known spans" : "Frame: "
                + (framePosition < 0 ? "—" : (framePosition + 1).ToString(CultureInfo.InvariantCulture))
                + "/" + frameCount.ToString(CultureInfo.InvariantCulture)
                + (frameFocus == null ? (_chart.ProtocolFrameMessage.Length == 0 ? " · supplied spans" : " · " + _chart.ProtocolFrameMessage) : " · " + (frameFocus.Source == NativeProtocolSource.Encoder ? "ENC" : "DEC")
                    + " · lane " + (frameFocus.Lane + 1).ToString(CultureInfo.InvariantCulture) + " · " + frameFocus.Label
                    + " · " + (frameFocus.GroupId == 0 ? "group unspecified; group links unavailable" : "group " + frameFocus.GroupId.ToString(CultureInfo.InvariantCulture))
                    + " · " + LaneProvenanceText(frameFocus.LaneProvenance) + frameVisibility + " · supplied only, not measurement");
            _groupBit.IsEnabled = _chart.CanFocusFrameGroupBit;
            _groupMarker.IsEnabled = _chart.CanFocusFrameGroupMarker;
            int bitCount = _chart.ProtocolBitCount, bitPosition = _chart.ProtocolBitPosition;
            _bitFirst.IsEnabled = bitCount > 0;
            _bitPrev.IsEnabled = bitPosition > 0;
            _bitNext.IsEnabled = bitCount > 0 && bitPosition < bitCount - 1;
            _bitFit.IsEnabled = _chart.ProtocolBitFocus != null;
            _bitHighlight.IsEnabled = _chart.CanInspectProtocolBits;
            _bitHighlight.Content = "Bit highlight: " + (_chart.ProtocolBitHighlightEnabled ? "ON" : "OFF");
            int markerCount = _chart.ProtocolMarkerCount, markerPosition = _chart.ProtocolMarkerPosition;
            _markerFirst.IsEnabled = markerCount > 0;
            _markerPrev.IsEnabled = markerPosition > 0;
            _markerNext.IsEnabled = markerCount > 0 && markerPosition < markerCount - 1;
            _markerHighlight.IsEnabled = markerCount > 0;
            _markerHighlight.Content = "Marker highlight: " + (_chart.ProtocolMarkerHighlightEnabled ? "ON" : "OFF");
            NativeProtocolGuide markerFocus = _chart.ProtocolMarkerFocus;
            _markerState.Text = markerCount == 0 ? "Marker: no visible known events" : "Marker: "
                + (markerPosition < 0 ? "—" : (markerPosition + 1).ToString(CultureInfo.InvariantCulture))
                + "/" + markerCount.ToString(CultureInfo.InvariantCulture)
                + (markerFocus == null ? " · supplied events" : " · " + (markerFocus.Source == NativeProtocolSource.Encoder ? "ENC" : "DEC")
                    + " · lane " + (markerFocus.Lane + 1).ToString(CultureInfo.InvariantCulture) + " · " + markerFocus.Label
                    + " · " + markerFocus.Start.ToString("G6", CultureInfo.InvariantCulture) + " s · last focus only"
                    + " · lane: " + LaneProvenanceText(markerFocus.LaneProvenance));
            _analogMode.Content = "Analog: " + (_chart.AnalogRenderMode == NativeAnalogRenderMode.Line ? "LINE"
                : (_chart.AnalogRenderMode == NativeAnalogRenderMode.Points ? "POINTS" : "LINE + POINTS"));
            _palette.Content = "Palette: " + _chart.PaletteName;
            _grid.Content = "Grid: " + (_chart.ShowGrid ? "ON" : "OFF");
            _chrome.Content = "Frame: " + (_chart.ChromeEnabled ? "ON" : "OFF");
            _ribbon.Content = "Ribbon: " + (_chart.DecodeRibbonVisible ? "ON" : "OFF");
            _border.Content = "Border: " + (_chart.ShowBorder ? "ON" : "OFF");
            _annotations.Content = "TEST marks: " + (_chart.AnnotationCount == 0 ? "OFF" : "ON");
            _annotations.IsEnabled = !_chart.IsXy;
            _xyView.IsEnabled = _chart.IsXy;
            _xyView.Content = "XY view: " + (_chart.IsXyDensity ? "DENSITY" : "TRACE");
            _xyTrail.IsEnabled = _chart.CanToggleXyTrail;
            _xyTrail.Content = "XY trail: " + (_chart.XyTrailEnabled ? "ON" : "OFF");
            _xyScale.IsEnabled = _chart.IsXy;
            _xyScale.Content = "XY scale: " + (_chart.XyEqualScale ? "EQUAL" : "FREE");
            _legendFirst.Foreground = _chart.SeriesBrush(0);
            if (_chart.SeriesCount > 1) _legendSecond.Foreground = _chart.SeriesBrush(1);
        }

        private static string LaneProvenanceText(NativeProtocolLaneProvenance provenance)
        {
            return provenance == NativeProtocolLaneProvenance.DisplayConvention ? "display convention"
                : provenance == NativeProtocolLaneProvenance.SourceRole ? "mapped source role" : "unspecified";
        }

        private void OnViewportChanged(object sender, EventArgs e)
        {
            if (_spectrumPages != null && !HasSpectrumPage) { _spectrumPages = null; _spectrumPageTrace = null; }
            if (!_chart.IsPersistence && _persistenceHistory != null) StopPersistence();
            UpdateDisplayControls();
            if (_chart.IsEditor)
                _legend.Text = "Synthetic table only; not acquisition or measurement. NAV: left drag moves. DRAW: left drag edits; release inside to apply, leaving cancels. Gap/seam crossings are refused; right drag zooms. Undo keeps up to 16 strokes. Scale/offset/invert affect display only and can move values outside the view.";
            if (_chart.IsPersistence)
            {
                _sampleCount = _chart.PersistenceSampleCount;
                _legend.Text = "Timed synthetic sample hits, 64×48 cells; dark bands conservatively mask gaps and may hide valid samples. Host presentation time, not acquisition; not a measurement. NO FADE is still limited to 16 sweeps."
                    + (_chart.PersistenceOverlayEnabled ? " Bright points: latest retained synthetic sweep only; they do not fade and masked columns stay hidden." : "");
            }
            if (_chart.IsDense) _legend.Text = _chart.IsDenseDetail
                ? (_chart.AnalogRenderMode == NativeAnalogRenderMode.Line ? DenseDetailLegend
                    : (_chart.AnalogRenderMode == NativeAnalogRenderMode.Points ? DensePointsLegend : DenseBothLegend))
                : (_chart.DenseDetailUnavailable ? DenseRefusedLegend : DenseRangeLegend
                    + (_chart.AnalogRenderMode == NativeAnalogRenderMode.Line ? "" : " Point mode starts only in DETAIL."));
            if (_chart.IsXy) _legend.Text = _chart.IsXyDensity
                ? "XY DENSITY: visible actual pairs per 48×32 cell; four colors relative to the maximum cell count. Not a measurement."
                : XyTraceLegend;
            if (_chart.IsXy && _chart.XyFrameCount > 1)
                _legend.Text += _chart.IsXyDensity ? " Only the latest frame is counted; older frames are hidden."
                    : " Older frames use fixed shades, not timed decay or a hardware stream; selection uses the latest frame.";
            if (_chart.Layout == NativeChartLayout.AnalogOverlay && _chart.SeriesCount == 2)
            {
                _legendFirst.Text = (_chart.VisibleMask & 1) != 0 ? "● A" : "○ A (hidden)";
                _legendSecond.Text = (_chart.VisibleMask & 2) != 0 ? "● B" : "○ B (hidden)";
            }
            NativeViewport view = _chart.Viewport;
            NativeAxisTicks time = NativeAxisTicks.Create(view.XMin, view.XMax);
            string count = _chart.DisplaySegmentCount.ToString(CultureInfo.InvariantCulture);
            string display = !_chart.IsDense ? count + " visible segments"
                : (_chart.IsDenseDetail ? "DETAIL: " + count + " original sample segments"
                    : "RANGE BINS: " + count + " ranges · " + _chart.DenseBinCount.ToString(CultureInfo.InvariantCulture)
                        + " total bins · " + _chart.DenseGapBins.ToString(CultureInfo.InvariantCulture)
                        + " gap bins · " + _chart.DenseMaskedSamples.ToString(CultureInfo.InvariantCulture) + " finite samples masked");
            if (_chart.Layout == NativeChartLayout.AnalogOverlay && !_chart.IsPersistence && _chart.AnalogRenderMode != NativeAnalogRenderMode.Line
                && (!_chart.IsDense || _chart.IsDenseDetail))
            {
                string points = _chart.DisplayPointCount.ToString(CultureInfo.InvariantCulture) + " original sample points";
                display = (_chart.IsDense ? "DETAIL: " : "")
                    + (_chart.AnalogRenderMode == NativeAnalogRenderMode.Points ? points : count + " segments + " + points);
            }
            if (_chart.ProtocolGuideCount > 0) display += " · " + _chart.ProtocolGuideCount.ToString(CultureInfo.InvariantCulture)
                + " explicit protocol guides · " + _chart.ProtocolSuppressed.ToString(CultureInfo.InvariantCulture)
                + " suppressed by missing coverage (may hide valid data)";
            if (_chart.SpectrumBarsEnabled) display = "BARS: " + _chart.SpectrumBarCount.ToString(CultureInfo.InvariantCulture)
                + " nonempty buckets · " + _chart.SpectrumGapBars.ToString(CultureInfo.InvariantCulture)
                + " conservatively masked gap buckets (display only; no peak hold)";
            if (_chart.IsPersistence) display = "PERSISTENCE: " + _chart.PersistenceFrameCount.ToString(CultureInfo.InvariantCulture)
                + "/16 retained sweeps · " + _chart.PersistenceEvicted.ToString(CultureInfo.InvariantCulture)
                + " evicted · host " + _chart.PersistenceTime.ToString("0.0", CultureInfo.InvariantCulture)
                + " s · " + _chart.PersistenceVisibleCells.ToString(CultureInfo.InvariantCulture)
                + " visible cells · " + _chart.PersistenceGapColumns.ToString(CultureInfo.InvariantCulture)
                + " gap columns · " + _chart.PersistenceMaskedSamples.ToString(CultureInfo.InvariantCulture) + " finite samples masked"
                + (_chart.PersistenceOverlayEnabled ? " · latest " + _chart.PersistenceOverlayPoints.ToString(CultureInfo.InvariantCulture)
                    + " points (" + _chart.PersistenceOverlayMasked.ToString(CultureInfo.InvariantCulture) + " masked)" : "");
            if (_chart.IsXyDensity) display = "DENSITY: " + _chart.XyDensityVisiblePairs.ToString(CultureInfo.InvariantCulture)
                + " visible pairs · " + _chart.XyDensityOccupiedCells.ToString(CultureInfo.InvariantCulture)
                + " occupied cells · max " + _chart.XyDensityMaxCellCount.ToString(CultureInfo.InvariantCulture) + " pairs/cell";
            if (_chart.IsXy && _chart.XyFrameCount > 1)
                display += _chart.IsXyDensity ? " · latest frame only; trail hidden"
                    : (_chart.XyTrailVisible ? " · " + (_chart.XyFrameCount - 1).ToString(CultureInfo.InvariantCulture) + " older frames shown"
                        : " · older frames hidden");
            if (_chart.IsXy) display += _chart.XyEqualScale ? " · XY scale EQUAL" : " · XY scale FREE";
            if (!_chart.XyEqualScaleFits) display += " · plot too small: enlarge or turn equal scale OFF";
            if (_chart.DenseDetailUnavailable) display += " · detail unavailable: numeric safety";
            _state.Text = _sampleName + " · " + _sampleCount.ToString(CultureInfo.InvariantCulture) + (HasSpectrumPage ? " original bins" : " samples")
                + " total\n" + (_chart.IsFullView ? "FULL VIEW" : "CUSTOM VIEW")
                + " · X " + time.FormatPosition(view.XMin) + "–" + time.FormatPosition(view.XMax) + (_chart.IsXy ? " (a.u.)" : (_chart.IsSpectrum ? " Hz" : " s"))
                + " · " + _chart.VisibleSeriesCount.ToString(CultureInfo.InvariantCulture) + "/"
                + _chart.SeriesCount.ToString(CultureInfo.InvariantCulture) + " series"
                + (_chart.Layout == NativeChartLayout.DigitalLanes
                    ? (_chart.HasLaneWindow ? " · rows " + _chart.LaneWindow.Start.ToString("0.0", CultureInfo.InvariantCulture)
                        + "–" + (_chart.LaneWindow.Start + _chart.LaneWindow.Span).ToString("0.0", CultureInfo.InvariantCulture)
                        + "/" + _chart.VisibleSeriesCount.ToString(CultureInfo.InvariantCulture)
                        : " · no visible lanes")
                    : " · Y " + NativeAxisTicks.Create(view.YMin, view.YMax).FormatPosition(view.YMin)
                        + "–" + NativeAxisTicks.Create(view.YMin, view.YMax).FormatPosition(view.YMax)
                        + (_chart.IsSpectrum ? " dB" : ""))
                + " · " + display + (_chart.AnnotationCount == 0 ? "" : " · reference marks (crowded labels may be omitted)")
                + " · " + _chart.NavigationMessage;
            UpdatePointerText();
            UpdateCursorText();
            UpdateProtocolBitText();
            UpdateSpectrumBinText();
            UpdatePersistenceCellText();
            UpdateEditorSampleText();
        }

        private void UpdateSpectrumBinText()
        {
            _spectrumBinState.Visibility = _chart.IsSpectrum && !_chart.IsFilterResponse ? Visibility.Visible : Visibility.Collapsed;
            if (!_chart.IsSpectrum || _chart.IsFilterResponse) return;
            int index; double frequency, level;
            if (!_chart.TryGetSpectrumBin(out index, out frequency, out level))
            {
                _spectrumBinState.Text = !_chart.CanSelectSpectrumBin ? "Spectrum bin: source hidden."
                    : (_chart.SpectrumBinMessage.Length == 0 ? "Spectrum bin: select max known in the X view."
                        : _chart.SpectrumBinMessage);
                return;
            }
            NativeViewport view = _chart.Viewport;
            bool visible = NativeTrace.IsFinite(level) && frequency >= view.XMin && frequency <= view.XMax
                && level >= view.YMin && level <= view.YMax;
            int originalIndex = HasSpectrumPage ? _spectrumPages.StartOf(_spectrumPage) + index : index;
            int totalBins = HasSpectrumPage ? _spectrumPages.BinCount : _chart.SpectrumBinCount;
            _spectrumBinState.Text = "Spectrum bin #" + originalIndex.ToString(CultureInfo.InvariantCulture) + " / "
                + totalBins.ToString(CultureInfo.InvariantCulture) + (HasSpectrumPage ? " · page-local search" : "") + " · "
                + frequency.ToString("G17", CultureInfo.InvariantCulture) + " Hz · "
                + (NativeTrace.IsFinite(level) ? level.ToString("G6", CultureInfo.InvariantCulture) + " dB" : "UNKNOWN GAP")
                + (visible ? " · marker visible" : " · no marker in view")
                + " · original bin only; may no longer be the X-view maximum; unknown bins may be higher. Not a global or calibrated peak.";
        }

        private void UpdateProtocolBitText()
        {
            _protocolBitState.Visibility = _chart.ProtocolGuideCount > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (_chart.ProtocolGuideCount == 0) return;
            NativeProtocolGuide bit = _chart.ProtocolBitFocus;
            if (bit == null)
            {
                _protocolBitState.Text = !_chart.CanInspectProtocolBits ? "Bit: hidden by source, lane or bit display filters."
                    : (_chart.ProtocolBitMessage.Length != 0 ? "Bit: " + _chart.ProtocolBitMessage
                        : _chart.ProtocolFrameInspectEnabled ? "Bit: frame click mode active; switch Click: FRAME back to BIT to inspect bits."
                        : "Bit: click a visible explicit known cell to inspect; left drag still pans.");
                return;
            }
            NativeProtocolBitProjection projection;
            bool projected = NativeProtocolBitProjection.TryCreate(bit, _chart.Viewport, out projection);
            string clipping = !projected ? "outside X view or too narrow to project"
                : projection.HasStartBoundary && projection.HasEndBoundary ? "full span"
                : !projection.HasStartBoundary && !projection.HasEndBoundary ? "clipped left and right"
                : !projection.HasStartBoundary ? "clipped left" : "clipped right";
            _protocolBitState.Text = "Bit: " + (bit.Source == NativeProtocolSource.Encoder ? "ENC" : "DEC")
                + " · lane " + (bit.Lane + 1).ToString(CultureInfo.InvariantCulture) + " (" + LaneProvenanceText(bit.LaneProvenance) + ")"
                + " · " + bit.Label + " · [" + bit.Start.ToString("G17", CultureInfo.InvariantCulture)
                + ", " + bit.End.ToString("G17", CultureInfo.InvariantCulture) + ") s"
                + " · " + (_chart.ProtocolBitPosition + 1).ToString(CultureInfo.InvariantCulture) + "/"
                + _chart.ProtocolBitCount.ToString(CultureInfo.InvariantCulture) + " · X: " + clipping
                + " · last selection; supplied metadata only, not acquisition or measurement.";
        }

        private void UpdateEditorSampleText()
        {
            _editorSampleState.Visibility = _chart.IsEditor ? Visibility.Visible : Visibility.Collapsed;
            _editorCompareState.Visibility = _chart.IsEditor ? Visibility.Visible : Visibility.Collapsed;
            if (!_chart.IsEditor) return;
            _editorCompareState.Text = "Changed: " + _chart.EditorBaselineChangedSamples.ToString(CultureInfo.InvariantCulture)
                + " finite samples vs original (committed raw bits; draft excluded). Baseline: "
                + (_chart.EditorBaselineEnabled ? ((_chart.VisibleMask & 1) != 0 ? "dashed gray" : "on; series hidden") : "hidden") + ".";
            int index; double time, value;
            _editorSampleState.Text = _chart.TryGetSelectedEditorSample(out index, out time, out value)
                ? "Editor sample #" + index.ToString(CultureInfo.InvariantCulture) + ": X "
                    + time.ToString("G6", CultureInfo.InvariantCulture) + " s · stored "
                    + value.ToString("G6", CultureInfo.InvariantCulture) + " · shown "
                    + _chart.EditorTransform.ToDisplay(value).ToString("G6", CultureInfo.InvariantCulture)
                    + " (synthetic, not a measurement)."
                : "Editor: click a sample time within 12 DIP; gaps are not selectable (synthetic, not a measurement).";
        }

        private void UpdatePersistenceCellText()
        {
            _persistenceCellState.Visibility = _chart.IsPersistence ? Visibility.Visible : Visibility.Collapsed;
            if (!_chart.IsPersistence) return;
            int col, row; double weight; bool gap;
            if (!_chart.TryGetPersistenceSelection(out col, out row, out weight, out gap))
            {
                _persistenceCellState.Text = "Persistence cell: click a bin to inspect it; pan/zoom clears the selection (not a measurement).";
                return;
            }
            NativeViewport view = _chart.Viewport;
            double x0 = view.XMin + view.XSpan * col / NativePersistenceMap.Columns;
            double x1 = view.XMin + view.XSpan * (col + 1) / NativePersistenceMap.Columns;
            double y0 = view.YMin + view.YSpan * row / NativePersistenceMap.Rows;
            double y1 = view.YMin + view.YSpan * (row + 1) / NativePersistenceMap.Rows;
            NativeAxisTicks tx = NativeAxisTicks.Create(view.XMin, view.XMax), ty = NativeAxisTicks.Create(view.YMin, view.YMax);
            _persistenceCellState.Text = "Persistence cell [" + col.ToString(CultureInfo.InvariantCulture) + ","
                + row.ToString(CultureInfo.InvariantCulture) + "]: X " + tx.FormatPosition(x0) + "–" + tx.FormatPosition(x1)
                + " s · Y " + ty.FormatPosition(y0) + "–" + ty.FormatPosition(y1) + " a.u. · "
                + (gap ? "MASKED GAP (weight unknown)" : "weighted hits " + weight.ToString("G6", CultureInfo.InvariantCulture))
                + " · approximate display bin, not a measurement.";
        }

        private void OnPointerChanged(object sender, EventArgs e) { UpdatePointerText(); }

        private void UpdatePointerText()
        {
            double x, y;
            string lane;
            NativeViewport view = _chart.Viewport;
            NativeAxisTicks time = NativeAxisTicks.Create(view.XMin, view.XMax);
            if (_chart.IsXy)
            {
                _pointerState.Text = _chart.TryGetPointer(out x, out y)
                    ? "Pointer XY: X " + time.FormatPosition(x) + ", Y "
                        + NativeAxisTicks.Create(view.YMin, view.YMax).FormatPosition(y) + " (a.u.; position only, not a measurement)"
                    : "Pointer XY: move over plot (a.u.; position only, not a measurement).";
                return;
            }
            if (_chart.IsSpectrum)
            {
                _pointerState.Text = _chart.TryGetPointer(out x, out y)
                    ? "Pointer: frequency " + time.FormatPosition(x) + " Hz, level "
                        + NativeAxisTicks.Create(view.YMin, view.YMax).FormatPosition(y) + " dB (position only; not a measurement)"
                    : "Pointer: move over spectrum (position only; not a measurement).";
                return;
            }
            if (_chart.Layout == NativeChartLayout.DigitalLanes
                && _chart.TryGetPointerTime(out x))
            {
                string position = _chart.TryGetPointerLane(out lane) ? lane : "no visible lane";
                _pointerState.Text = "Pointer: X " + time.FormatPosition(x)
                    + " s, " + position + " (position only; not a measurement)";
            }
            else _pointerState.Text = _chart.TryGetPointer(out x, out y)
                ? "Pointer: X " + time.FormatPosition(x) + " s, Y "
                    + NativeAxisTicks.Create(view.YMin, view.YMax).FormatPosition(y) + " (position only; not a measurement)"
                : "Pointer: move over plot (position only; not a measurement).";
        }

        private void UpdateCursorText()
        {
            _timeCursors.Content = (_chart.IsSpectrum ? "A/B frequency: " : "A/B time: ") + (_chart.TimeCursorsVisible ? "ON" : "OFF");
            _timeCursors.IsEnabled = _chart.CanShowTimeCursors;
            _valueCursors.Content = "C/D value: " + (_chart.ValueCursorsVisible ? "ON" : "OFF");
            _valueCursors.IsEnabled = _chart.CanShowValueCursors;
            _edgeSnap.Content = "Edge snap: " + (_chart.EdgeSnapEnabled ? "ON" : "OFF");
            _edgeSnap.IsEnabled = _chart.CanSnapEdges;
            _protocolSnap.Content = "Bit snap: " + (_chart.ProtocolBitSnapEnabled ? "ON" : "OFF");
            _protocolSnap.IsEnabled = _chart.CanSnapProtocolBits;
            _markerSnap.Content = "Marker snap: " + (_chart.ProtocolMarkerSnapEnabled ? "ON" : "OFF");
            _markerSnap.IsEnabled = _chart.CanSnapProtocolMarkers;
            if (!_chart.TimeCursorsVisible && !_chart.ValueCursorsVisible)
            {
                int index; double x, y;
                if (_chart.TryGetSelectedXySample(out index, out x, out y))
                    _cursorState.Text = "XY sample #" + index.ToString(CultureInfo.InvariantCulture) + ": X "
                        + x.ToString("G6", CultureInfo.InvariantCulture) + ", Y " + y.ToString("G6", CultureInfo.InvariantCulture)
                        + " (a.u.; original synthetic pair, not a measurement).";
                else _cursorState.Text = _chart.IsXy ? "XY: click within 12 DIP of a sample to select it; time cursors and marks unavailable."
                    : "Cursors OFF · enable A/B or C/D to drag dashed position lines.";
                return;
            }
            NativeViewport view = _chart.Viewport;
            string text = "Cursor positions only (not signal measurements): ";
            if (_chart.TimeCursorsVisible)
            {
                NativeAxisTicks ticks = NativeAxisTicks.Create(view.XMin, view.XMax);
                string unit = _chart.IsSpectrum ? " Hz" : " s";
                text += "A " + ticks.FormatPosition(_chart.CursorA) + unit + " · B " + ticks.FormatPosition(_chart.CursorB)
                    + unit + (_chart.IsSpectrum ? " · |Δf| " : " · |Δt| ") + ticks.FormatPosition(Math.Abs(_chart.CursorB - _chart.CursorA)) + unit;
                if (!_chart.IsSpectrum)
                {
                    double reciprocal;
                    text += " · 1/|Δt| " + (NativeCursorMath.TryReciprocalTime(_chart.CursorA, _chart.CursorB, out reciprocal)
                        ? reciprocal.ToString("G6", CultureInfo.InvariantCulture) + " Hz" : "—");
                }
                if (_chart.EdgeSnapEnabled || _chart.ProtocolBitSnapEnabled || _chart.ProtocolMarkerSnapEnabled)
                    text += " · snap: " + (_chart.CursorSnapInfo.Length == 0 ? "drag from desired lane" : _chart.CursorSnapInfo);
            }
            if (_chart.ValueCursorsVisible)
            {
                NativeAxisTicks ticks = NativeAxisTicks.Create(view.YMin, view.YMax);
                if (_chart.TimeCursorsVisible) text += "   |   ";
                text += "C " + ticks.FormatPosition(_chart.CursorC) + " · D " + ticks.FormatPosition(_chart.CursorD)
                    + " · |ΔY| " + ticks.FormatPosition(Math.Abs(_chart.CursorD - _chart.CursorC))
                    + (_chart.IsSpectrum ? " dB" : "");
            }
            _cursorState.Text = text;
        }

        private static bool TryHeatLevel(string text, out double value)
        {
            return (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value))
                && NativeTrace.IsFinite(value);
        }

        private static Button Button(string text)
        {
            return new Button { Content = text, Padding = new Thickness(12, 6, 12, 6),
                Margin = new Thickness(0, 0, 8, 4), MinWidth = 90 };
        }

        private static Brush Solid(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }
    }
}
