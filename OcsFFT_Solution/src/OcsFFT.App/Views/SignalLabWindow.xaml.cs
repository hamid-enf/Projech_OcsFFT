// =====================================================================
// ENF OcsFFT — App / Views / SignalLabWindow.xaml.cs
// ---------------------------------------------------------------------------
// The Create-Signal workbench (ENF brief): build a standardized signal
// (SignalRecipe), preview it live on the chart, record it into a capture
// and save/load .enfcap files. Everything runs on synthetic data — no
// hardware, no protocol (they come last, Phase 7).
//
// The chart is the SimpleLineChart façade from OcsFFT.Charting; this file
// never touches SciChart (single-boundary rule).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Audio;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Units;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class SignalLabWindow : Window
    {
        /// <summary>
        /// One editable tone row (strings — parsed tolerantly). Members are
        /// PROPERTIES: WPF bindings cannot target fields (they would bind
        /// to nothing and silently never update).
        /// </summary>
        private sealed class ToneRow
        {
            public string FrequencyText { get; set; }
            public string AmplitudeText { get; set; }
            public string PhaseText { get; set; }
            public string DutyText { get; set; }
            public int ShapeIndex { get; set; }

            public ToneRow()
            {
                FrequencyText = "1000";
                AmplitudeText = "1";
                PhaseText = "0";
                DutyText = "0.5";
            }
        }

        private readonly PerformanceProfile _profile;
        private readonly ObservableCollection<ToneRow> _tones = new ObservableCollection<ToneRow>();
        private readonly DispatcherTimer _playTimer;
        private readonly System.Diagnostics.Stopwatch _playClock = new System.Diagnostics.Stopwatch();

        private ISampleSource _playSource;
        private DualChannelSource _playPair;     // R165 (G9): dual play
        /// <summary>R666 (SL-13): the live generator runs HERE, on its own
        /// thread, and the tick only drains it. Null when nothing plays.</summary>
        private LivePlayPump _playPump;
        /// <summary>R666 (SL-22): R282i's guard for the spectrum shaper --
        /// a second Build supersedes the first, and the loaded table is
        /// never replaced by a superseded or failed one.</summary>
        private int _spectrumGeneration;
        private bool _playPairSum;
        private bool _suppressAutoPreview;
        private bool _playFollowX = true;
        private double _playWindowSeconds = 0.015;
        private double _playSampleCarry;
        private long _playedTotalSamples;
        // R719 (F-29): the "partial tick" line is rate-limited to once a
        // second. Under F-01 it used to fire almost every tick, which made
        // the accounting it carries unreadable.
        private DateTime _lastShortfallStatusUtc = DateTime.MinValue;
        private int _timedChunkTarget;
        private CaptureBuffer _recordBuffer;
        private Border[] _presetChips;   // R76: the preset recipe chips

        private CaptureSnapshot _recordedSnapshot;
        private SignalRecipe _recordedRecipe;
        private CaptureData _loadedCapture;
        private bool _playing;

        // R214 (perf wave 1): the play loop's math/sum reuses one scratch buffer
        // instead of allocating per tick — AppendStream copies what it
        // takes, so nothing downstream holds the reference.
        private double[] _sumScratch;

        // SL-2 (R216, ENF's explicit want): the speaker audition — the
        // engine owns every drop of math (mirror-pinned); WaveOutSpeaker
        // is the thin winmm pump. Null = chart-only play.
        private SpeakerEngine _speakerEngine;

        /// <summary>R669 (SL-21): the audition's imaging budget, in the
        /// status line that already admits to resampling. Empty when the
        /// engine is not interpolating (passthrough, or the decimating
        /// FIR path, which is genuinely band-limited).</summary>
        private string SpeakerImagingNote()
        {
            SpeakerEngine engine = _speakerEngine;
            if (engine == null) return "";
            double suppression = engine.ImageSuppressionDb;
            if (!(suppression > 0)) return "";
            return " · upsample imaging: first image "
                + suppression.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " dB under the tone, passband droop "
                + engine.PassbandDroopDb.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture)
                + " dB";
        }
        private WaveOutSpeaker _speaker;

        // R215 (ENF: "play for a duration"): the TIMED run state. The
        // duration is SIGNAL time — samples = duration x fs — and the last
        // tick is clamped to the exact remaining count, so the run lands
        // on the sample, never past it.
        private bool _timedActive;
        private long _timedRemaining;
        private long _timedTotal;
        private double _timedSeconds;

        /// <summary>The V/div ladder (1-2-5 per decade, 1 mV .. 50 V) —
        /// the scope's vertical sensitivity rungs. Index 0 of the combo is
        /// "auto"; ladder[i-1] pairs with combo index i.</summary>
        private static readonly double[] VdivLadder = new double[]
        {
            0.001, 0.002, 0.005, 0.01, 0.02, 0.05,
            0.1, 0.2, 0.5, 1.0, 2.0, 5.0, 10.0, 20.0, 50.0
        };

        // Stage 3.8: annotations of the CURRENT capture (recorded or loaded)
        // + which context they belong to. They never leak from one capture
        // into another: the target flips on record/open.
        private CaptureAnnotations _annotations = new CaptureAnnotations();
        private string _annotationsTarget;               // "recorded" | "loaded" | null
        private readonly List<string> _annDisplay = new List<string>();
        private string _previewShows;                    // "recipe" | "recorded" | "loaded" | null
        private int _editingLayerIndexA = -1;            // -1 = Base Layer (L0); 0..N-1 = _recipeA.Layers[i]
        private int _editingLayerIndexB = -1;            // -1 = Base Layer (L0); 0..N-1 = _recipeB.Layers[i]
        private bool _layerUiGuard;

        public SignalLabWindow(PerformanceProfile profile)
        {
            InitializeComponent();

            PreviewChart.SetAxisStyle("Time (s)", "Amplitude (V)",
                Enf.OcsFFT.Charting.Views.AxisTickStyle.Si, Enf.OcsFFT.Charting.Views.AxisTickStyle.Si);
            PreviewChart.AutoStickyZoom = true;
            PreviewChart.EnableMouseDragPan = true;
            PreviewChart.IsOverviewVisible = false;
            PreviewChart.UserViewChanged += delegate
            {
                if (_playing && !_timedActive) _playFollowX = false;
            };
            PreviewChart.ViewFit += delegate
            {
                if (_playing) _playFollowX = true;
            };

            // R71: the editor column docks LEFT by default; the preview chart owns the centre.
            SetEditorDock(EditorDockSide.Left);

            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced, HardwareCapabilities.Detect());

            _tones.Add(new ToneRow());
            ToneList.ItemsSource = _tones;

            // R219: channel B starts as the classic default pair tone.
            _recipeB = DefaultChannelB(48000);
            PaintSegment(YtButton, true);
            PaintSegment(XyButton, false);

            // R76 (stage 7.2): preset RECIPE CHIPS — one click loads (the
            // combo + Load button needed three). Built from the catalogue.
            _presetChips = new Border[SignalPresets.All.Length];
            for (int i = 0; i < SignalPresets.All.Length; i++)
            {
                int index = i;
                var label = new TextBlock
                {
                    Text = SignalPresets.All[i].Name,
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
                    ToolTip = SignalPresets.All[i].Description
                };
                chip.MouseLeftButtonUp += delegate { LoadPreset(index); };
                PresetChipPanel.Children.Add(chip);
                _presetChips[i] = chip;
            }
            HighlightPresetChip(-1);

            _playTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(Math.Max(4.0, _profile.FrameIntervalMs))
            };
            _playTimer.Tick += OnPlayTick;

            // SL-2/R217: the speaker's device list (the wave mapper first —
            // a silent DEFAULT device is the classic "no sound" mystery; the
            // picker names the way out).
            try
            {
                string[] devices = WaveOutSpeaker.ListDeviceNames();
                for (int i = 0; i < devices.Length; i++)
                {
                    SpeakerDeviceCombo.Items.Add(devices[i]);
                }
            }
            catch
            {
                SpeakerDeviceCombo.Items.Add("Default (wave mapper)");
            }
            SpeakerDeviceCombo.SelectedIndex = 0;

            // R218: the preview row is pinned to the SCROLL VIEWPORT — the
            // analog chart always fills the visible page first; the digital
            // lanes below it are reached by scrolling. The slack covers the
            // collapsed expander's header so a closed rack shows no scrollbar.
            ChartScroll.SizeChanged += OnChartScrollSizeChanged;

            Enf.OcsFFT.App.Services.BoardSession.CalibrationChanged += OnLabBoardCalibrationChanged;
            Closed += OnWindowClosed;
            UpdateEditingSelector();
            SyncLabCalibrationUi();
            RefreshBoardDacCapabilities();
            UpdateValidation();
            UpdateArbCount();

            // R163: the standard BERT PN table (26/27 are not in it)
            for (int order = 3; order <= 25; order++) PrbsOrderCombo.Items.Add("PN" + order);
            PrbsOrderCombo.Items.Add("PN28");
            PrbsOrderCombo.Items.Add("PN29");
            PrbsOrderCombo.Items.Add("PN30");
            PrbsOrderCombo.Items.Add("PN31");
            PrbsOrderCombo.Items.Add("PN32");
            PrbsOrderCombo.SelectedIndex = 4;   // PN7
            RefreshLayerStackUi();
        }

        /// <summary>
        /// Stage 3.7 hand-off: load an arbitrary-table recipe built by the
        /// waveform editor (points / expression / WAV-CSV import). Values
        /// are formatted with round-trippable "R" numbers, 16 per line.
        /// </summary>
        public void LoadArbitraryTable(double[] table, double sampleRateHz)
        {
            if (table == null || table.Length == 0)
            {
                throw new ArgumentException("Table needs at least one sample.");
            }
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0)
            {
                throw new ArgumentException("Sample rate must be positive and finite.");
            }

            KindCombo.SelectedIndex = 2;   // Arbitrary
            SampleRateBox.Text = sampleRateHz.ToString("0.###", CultureInfo.InvariantCulture);

            // Auto-detect unipolar DAC-fitted tables (e.g. 0.15..3.15 V from FFT IFFT)
            // so BoardDacCenterCheck does not add another +Vref/2 and clip at 3.3 V.
            if (BoardDacCenterCheck != null)
            {
                double minV = double.PositiveInfinity;
                double maxV = double.NegativeInfinity;
                for (int i = 0; i < table.Length; i++)
                {
                    if (table[i] < minV) minV = table[i];
                    if (table[i] > maxV) maxV = table[i];
                }
                bool looksUnipolarDacReady = minV >= -0.02 && maxV > 0.25 && maxV <= 3.6;
                if (looksUnipolarDacReady && BoardDacCenterCheck.IsChecked == true)
                {
                    BoardDacCenterCheck.IsChecked = false;
                }
            }

            ArbTableBox.Text = FormatTable(table);
            UpdateValidation();
            UpdateArbCount();
        }

        /// <summary>R223 (the arb editor goes dual): load BOTH channels in
        /// one call — A as the lab's Channel A, B as its Channel B (the
        /// coherent dual output). Rides the existing editor machinery:
        /// edit-A → load → build (stashes A) → enable B → edit-B → load →
        /// build (stashes B and pairs) → land back on A. Nothing is
        /// invented; the effective tables are the lab's arb recipes.</summary>
        public void LoadArbitraryPair(double[] tableA, double fsA, double[] tableB, double fsB)
        {
            if (tableA == null || tableA.Length == 0)
                throw new ArgumentException("Channel A's table needs at least one sample.");
            if (tableB == null || tableB.Length == 0)
                throw new ArgumentException("Channel B's table needs at least one sample.");
            if (fsA <= 0 || fsB <= 0)
                throw new ArgumentException("Both sample rates must be positive.");

            SetEditingChannel(false);
            LoadArbitraryTable(tableA, fsA);
            string error;
            BuildRecipe(out error);          // stashes _recipeA

            ChanBEnable.IsChecked = true;   // B joins the pair (the default recipe spawns on the next build)
            SetEditingChannel(true);
            LoadArbitraryTable(tableB, fsB);
            BuildRecipe(out error);          // stashes _recipeB + pairs it under A

            SetEditingChannel(false);        // land on A — the pair is loaded
        }

        // ==================================================================
        // Preset library (stage 3.8)
        // ==================================================================
        /// <summary>R76: load a preset by catalogue index (a chip click).</summary>
        private void LoadPreset(int index)
        {
            if (index < 0 || index >= SignalPresets.All.Length) return;
            SignalPreset preset = SignalPresets.All[index];
            PresetDescription.Text = preset.Description;
            ApplyRecipeToForm(SignalRecipe.FromDict(preset.Recipe.ToDict()));
            HighlightPresetChip(index);
            UpdateStatus("preset loaded: " + preset.Name);
        }

        private void HighlightPresetChip(int activeIndex)
        {
            if (_presetChips == null) return;   // during InitializeComponent
            var accent = new SolidColorBrush(Color.FromRgb(255, 122, 0));
            accent.Freeze();
            for (int i = 0; i < _presetChips.Length; i++)
            {
                _presetChips[i].BorderBrush = i == activeIndex ? accent : (Brush)FindResource("Brush.Border");
                _presetChips[i].BorderThickness = new Thickness(i == activeIndex ? 2 : 1);
            }
        }

        /// <summary>Load a recipe into every editor field (the inverse of BuildRecipe).</summary>
        /// <summary>R219: a whole PAIR recipe lands here — the EDITED
        /// channel's definition goes into the panels, the other side is
        /// stashed, and the pair-level knobs read back. (A single-channel
        /// recipe keeps the current side as-is on B.)</summary>
        private void ApplyRecipeToForm(SignalRecipe recipe)
        {
            if (recipe == null) return;
            if (_editingB && recipe.ChannelB == null)
            {
                // a SINGLE-channel recipe (a preset) loads into the channel
                // being edited — B — as a deep copy, so the two stashes can
                // never alias one object.
                _editingLayerIndexB = -1;
                _recipeB = CloneRecipe(recipe);
                LoadChannelIntoFields(_recipeB);
            }
            else
            {
                _editingLayerIndexA = -1;
                _editingLayerIndexB = -1;
                SignalRecipe edited = _editingB ? recipe.ChannelB : recipe;
                _recipeA = recipe;
                if (recipe.ChannelB != null) _recipeB = recipe.ChannelB;
                LoadChannelIntoFields(edited);

                // R165 (G9) + R219: the pair-level knobs read back
                ChanBEnable.IsChecked = recipe.ChannelB != null;
                ChanBTrackBox.Text = Num(recipe.ChannelBTrackRatio);
                ChanBAmBox.Text = Num(recipe.ChannelBMutualAmDepth);
                ChanBSumCheck.IsChecked = recipe.ChannelBSumEnabled;
            }
            UpdateEditingSelector();
            RefreshLayerStackUi();
        }

        /// <summary>Deep copy via the round-trip dict — the same cloning
        /// machinery BuildChannelB uses, so what B stashes is never the
        /// same object as A's stash.</summary>
        private static SignalRecipe CloneRecipe(SignalRecipe recipe)
        {
            return SignalRecipe.FromDict(recipe.ToDict());
        }

        private void LoadChannelIntoFields(SignalRecipe recipe)
        {
            if (recipe == null) return;
            KindCombo.SelectedIndex = KindToIndex(recipe.Kind);
            SampleRateBox.Text = Num(recipe.SampleRateHz);
            // R282at-B24: the imperfections ride back into the shared rows
            ImperNoiseBox.Text = Num(recipe.NoiseSigmaVolts);
            ImperDroopBox.Text = Num(recipe.DroopPercentPerSecond);
            ImperRuntBox.Text = recipe.RuntEveryNPulses.ToString(CultureInfo.InvariantCulture);
            ImperRuntFracBox.Text = Num(recipe.RuntAmplitudeFraction);

            switch (recipe.Kind)
            {
                case SignalRecipeKind.Sweep:
                    SweepStartBox.Text = Num(recipe.SweepStartHz);
                    SweepEndBox.Text = Num(recipe.SweepEndHz);
                    SweepPeriodBox.Text = Num(recipe.SweepPeriodSec);
                    // R220: 0/1/2/3 = Linear/Exponential/Step/List
                    SweepModeCombo.SelectedIndex = recipe.SweepMode == SweepMode.Exponential ? 1
                        : recipe.SweepMode == SweepMode.Step ? 2
                        : recipe.SweepMode == SweepMode.List ? 3 : 0;
                    SweepTargetCombo.SelectedIndex = recipe.SweepTarget == SweepTarget.Amplitude ? 1
                        : recipe.SweepTarget == SweepTarget.FrequencyAndAmplitude ? 2 : 0;
                    SweepAmplStartBox.Text = Num(recipe.SweepAmplitudeStart);
                    SweepAmplEndBox.Text = Num(recipe.SweepAmplitudeEnd);
                    SweepStepCountBox.Text = Num(recipe.SweepStepCount);
                    SweepListBox.Text = FormatTable(recipe.SweepListHz);
                    SweepDwellBox.Text = Num(recipe.SweepDwellSec);
                    if (SweepZeroPhaseCheck != null) SweepZeroPhaseCheck.IsChecked = recipe.SweepZeroPhase;
                    if (SweepBidirectionalCheck != null)
                    {
                        SweepBidirectionalCheck.IsChecked = recipe.SweepBidirectional;
                    }
                    break;

                case SignalRecipeKind.Arbitrary:
                    ArbTableBox.Text = FormatTable(recipe.Table);
                    break;

                case SignalRecipeKind.Am:
                case SignalRecipeKind.Fm:
                case SignalRecipeKind.Pm:
                case SignalRecipeKind.Fsk:
                case SignalRecipeKind.Bpsk:
                case SignalRecipeKind.Ask:
                case SignalRecipeKind.Sum:
                case SignalRecipeKind.DsbSc:
                case SignalRecipeKind.MultiFsk:
                case SignalRecipeKind.Qpsk:
                    CarrierBox.Text = Num(recipe.CarrierHz);
                    if (recipe.Kind == SignalRecipeKind.MultiFsk)
                    {
                        FskTonesBox.Text = FormatTable(recipe.FskTonesHz);
                    }
                    if (recipe.Kind == SignalRecipeKind.Iq)
                    {
                        IqOrderCombo.SelectedIndex = recipe.IqOrder == 4 ? 0 : recipe.IqOrder == 64 ? 2 : 1;
                        IqSymbolRateBox.Text = Num(recipe.SymbolRateHz);
                        IqAmpBox.Text = Num(recipe.CarrierAmplitude);
                    }
                    CarrierAmpBox.Text = Num(recipe.CarrierAmplitude);
                    DepthBox.Text = Num(recipe.Depth);
                    DeviationBox.Text = Num(recipe.DeviationHz);
                    MarkBox.Text = Num(recipe.MarkHz);
                    PhaseDevBox.Text = Num(recipe.PhaseDeviationDeg);
                    SumWeightBox.Text = Num(recipe.SumWeight);
                    if (recipe.Modulator != null && recipe.Modulator.Tones.Count > 0)
                    {
                        ModFreqBox.Text = Num(recipe.Modulator.Tones[0].FrequencyHz);
                        ModAmpBox.Text = Num(recipe.Modulator.Tones[0].Amplitude);
                    }
                    break;

                case SignalRecipeKind.Sequence:
                {
                    var sb = new StringBuilder();
                    int dropped = 0;
                    foreach (SequenceStepRecipe step in recipe.Steps)
                    {
                        if (step.Recipe != null && step.Recipe.Kind == SignalRecipeKind.Tones
                            && step.Recipe.Tones.Count == 1)
                        {
                            // R222 (SL-5): the flags ride the line when set
                            sb.Append(Num(step.DurationSec)).Append(", ").Append(step.Repeats)
                              .Append(", ").Append(Num(step.Recipe.Tones[0].FrequencyHz))
                              .Append(", ").Append(step.SyncFlag ? "S" : "-")
                              .Append(", ").Append(step.MarkerFlag ? "M" : "-")
                              .Append("\r\n");
                        }
                        else
                        {
                            dropped++;
                            sb.Append("# not editable in the v1 editor: ")
                              .Append(step.Recipe == null ? "(empty)" : step.Recipe.Describe())
                              .Append("\r\n");
                        }
                    }
                    SeqStepsBox.Text = sb.ToString();
                    SeqAdvanceCombo.SelectedIndex = recipe.SeqAdvanceMode == SequenceAdvanceMode.Trigger ? 1 : 0;
                    if (dropped > 0)
                    {
                        // R159a: HintText belongs to the FFT ANALYZER window -
                        // this lab's channel is UpdateStatus (the name bled
                        // across windows; caught by ENF's build + check #35).
                        UpdateStatus(dropped + " step(s) use non-tone recipes - shown as comments; the v1 editor saves tone steps only.");
                    }
                    break;
                }

                case SignalRecipeKind.Prbs:
                    PrbsOrderCombo.SelectedIndex = ComboIndexFromOrder(recipe.PrbsOrder);
                    PrbsRateBox.Text = Num(recipe.PrbsBitRateHz);
                    PrbsSeedBox.Text = recipe.PrbsSeed.ToString(CultureInfo.InvariantCulture);
                    break;

                case SignalRecipeKind.NoiseBand:
                    NoiseRmsBox.Text = Num(recipe.NoiseRms);
                    NoiseCutoffBox.Text = Num(recipe.NoiseCutoffHz);
                    NoiseNormalizeCheck.IsChecked = recipe.NoiseNormalizeOutputRms;
                    NoiseSeedBox.Text = recipe.Seed.ToString(CultureInfo.InvariantCulture);
                    break;

                case SignalRecipeKind.Harmonic:
                {
                    HarmFundBox.Text = Num(recipe.HarmonicFundamentalHz);
                    var sb = new StringBuilder();
                    for (int k = 0; k < recipe.HarmonicAmps.Length; k++)
                    {
                        sb.Append(Num(recipe.HarmonicAmps[k])).Append(", ")
                          .Append(Num(k < recipe.HarmonicPhasesDeg.Length ? recipe.HarmonicPhasesDeg[k] : 0))
                          .Append("\r\n");
                    }
                    HarmLinesBox.Text = sb.ToString();
                    break;
                }

                case SignalRecipeKind.Pulse:
                    PulsePeriodBox.Text = Num(recipe.PulsePeriodSec);
                    PulseWidthBox.Text = Num(recipe.PulseWidthSec);
                    PulseDelayBox.Text = Num(recipe.PulseDelaySec);
                    PulseRiseBox.Text = Num(recipe.PulseRiseSec);
                    PulseFallBox.Text = Num(recipe.PulseFallSec);
                    PulseHighBox.Text = Num(recipe.PulseHighLevel);
                    PulseLowBox.Text = Num(recipe.PulseLowLevel);
                    break;

                case SignalRecipeKind.Library:
                {
                    int presetIndex = WaveformLibrary.IsPreset(recipe.LibraryName)
                        ? Array.IndexOf(WaveformLibrary.Presets, recipe.LibraryName)
                        : WaveformLibrary.Presets.Length; // the "Expression" slot
                    LibraryPresetCombo.SelectedIndex = presetIndex;
                    LibraryPointsBox.Text = recipe.LibraryPoints.ToString(CultureInfo.InvariantCulture);
                    LibraryExpressionBox.Text = WaveformLibrary.IsPreset(recipe.LibraryName)
                        ? WaveformLibrary.Formula(recipe.LibraryName)
                        : recipe.LibraryExpression;
                    break;
                }

                case SignalRecipeKind.Burst:
                    if (recipe.Modulator != null && recipe.Modulator.Tones.Count > 0)
                    {
                        BurstFreqBox.Text = Num(recipe.Modulator.Tones[0].FrequencyHz);
                        BurstAmpBox.Text = Num(recipe.Modulator.Tones[0].Amplitude);
                    }
                    BurstDurBox.Text = Num(recipe.BurstDurationSec);
                    BurstPeriodBox.Text = Num(recipe.BurstPeriodSec);
                    BurstCountBox.Text = recipe.BurstCount.ToString(CultureInfo.InvariantCulture);
                    BurstIdleBox.Text = Num(recipe.BurstIdleLevel);
                    break;

                case SignalRecipeKind.Pwm:
                    PwmFreqBox.Text = Num(recipe.PwmFrequencyHz);
                    PwmDutyBox.Text = Num(recipe.PwmDuty);
                    break;

                default: // Tones
                    DcBox.Text = Num(recipe.DcOffset);
                    NoiseBox.Text = Num(recipe.NoiseRms);
                    SeedBox.Text = recipe.Seed.ToString(CultureInfo.InvariantCulture);
                    _tones.Clear();
                    foreach (ToneRecipe tone in recipe.Tones)
                    {
                        _tones.Add(new ToneRow
                        {
                            FrequencyText = Num(tone.FrequencyHz),
                            AmplitudeText = Num(tone.Amplitude),
                            PhaseText = Num(tone.PhaseDeg),
                            DutyText = Num(tone.Duty),
                            ShapeIndex = IndexFromShape(tone.Shape)
                        });
                    }
                    if (_tones.Count == 0) _tones.Add(new ToneRow());
                    break;
            }

            UpdateValidation();
            UpdateArbCount();
        }

        private static int KindToIndex(SignalRecipeKind kind)
        {
            switch (kind)
            {
                case SignalRecipeKind.Sweep: return 1;
                case SignalRecipeKind.Arbitrary: return 2;
                case SignalRecipeKind.Am: return 3;
                case SignalRecipeKind.Fm: return 4;
                case SignalRecipeKind.Pwm: return 5;
                case SignalRecipeKind.Pm: return 6;
                case SignalRecipeKind.Fsk: return 7;
                case SignalRecipeKind.Bpsk: return 8;
                case SignalRecipeKind.Ask: return 9;
                case SignalRecipeKind.Sum: return 10;
                case SignalRecipeKind.Sequence: return 11;
                case SignalRecipeKind.Burst: return 12;
                case SignalRecipeKind.Pulse: return 13;
                case SignalRecipeKind.Library: return 14;
                case SignalRecipeKind.Prbs: return 15;
                case SignalRecipeKind.NoiseBand: return 16;
                case SignalRecipeKind.Harmonic: return 17;
                case SignalRecipeKind.DsbSc: return 18;
                case SignalRecipeKind.MultiFsk: return 19;
                case SignalRecipeKind.Qpsk: return 20;
                case SignalRecipeKind.Iq: return 21;
                default: return 0;
            }
        }

        private static int IndexFromShape(WaveShape shape)
        {
            switch (shape)
            {
                case WaveShape.Square: return 1;
                case WaveShape.Triangle: return 2;
                case WaveShape.Sawtooth: return 3;
                default: return 0;
            }
        }

        private static string Num(double value)
        {
            return value.ToString("0.######", CultureInfo.InvariantCulture);
        }

        /// <summary>Table text: round-trippable "R" numbers, 16 per line.</summary>
        private static string FormatTable(double[] table)
        {
            if (table == null || table.Length == 0) return "";
            var sb = new StringBuilder(table.Length * 14);
            for (int i = 0; i < table.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append(i % 16 == 0 ? "\r\n" : " ");
                }
                sb.Append(table[i].ToString("R", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        // ==================================================================
        // Recipe <-> UI
        // ==================================================================
        private SignalRecipeKind SelectedKind()
        {
            switch (KindCombo.SelectedIndex)
            {
                case 1: return SignalRecipeKind.Sweep;
                case 2: return SignalRecipeKind.Arbitrary;
                case 3: return SignalRecipeKind.Am;
                case 4: return SignalRecipeKind.Fm;
                case 5: return SignalRecipeKind.Pwm;
                case 6: return SignalRecipeKind.Pm;
                case 7: return SignalRecipeKind.Fsk;
                case 8: return SignalRecipeKind.Bpsk;
                case 9: return SignalRecipeKind.Ask;
                case 10: return SignalRecipeKind.Sum;
                case 11: return SignalRecipeKind.Sequence;
                case 12: return SignalRecipeKind.Burst;
                case 13: return SignalRecipeKind.Pulse;
                case 14: return SignalRecipeKind.Library;
                case 15: return SignalRecipeKind.Prbs;
                case 16: return SignalRecipeKind.NoiseBand;
                case 17: return SignalRecipeKind.Harmonic;
                case 18: return SignalRecipeKind.DsbSc;
                case 19: return SignalRecipeKind.MultiFsk;
                case 20: return SignalRecipeKind.Qpsk;
                case 21: return SignalRecipeKind.Iq;
                default: return SignalRecipeKind.Tones;
            }
        }

        private static int LayerPickerIndexFromKind(SignalRecipeKind kind)
        {
            switch (kind)
            {
                case SignalRecipeKind.Tones: return 0;
                case SignalRecipeKind.Sweep: return 1;
                case SignalRecipeKind.Am: return 2;
                case SignalRecipeKind.Fm: return 3;
                case SignalRecipeKind.Ask: return 4;
                case SignalRecipeKind.Fsk: return 5;
                case SignalRecipeKind.Pm: return 6;
                case SignalRecipeKind.Bpsk: return 7;
                case SignalRecipeKind.Qpsk: return 8;
                case SignalRecipeKind.DsbSc: return 9;
                case SignalRecipeKind.MultiFsk: return 10;
                case SignalRecipeKind.Pulse: return 11;
                case SignalRecipeKind.Burst: return 12;
                case SignalRecipeKind.Harmonic: return 13;
                case SignalRecipeKind.Library: return 14;
                case SignalRecipeKind.Prbs: return 15;
                case SignalRecipeKind.NoiseBand: return 16;
                case SignalRecipeKind.Pwm: return 17;
                default: return -1;
            }
        }

        private static string SummarizeLayerCompact(SignalRecipe r)
        {
            if (r == null) return "none";
            switch (r.Kind)
            {
                case SignalRecipeKind.Tones:
                    if (r.Tones != null && r.Tones.Count > 0)
                    {
                        ToneRecipe t0 = r.Tones[0];
                        string extra = r.Tones.Count > 1 ? (" +" + (r.Tones.Count - 1).ToString(CultureInfo.InvariantCulture)) : "";
                        return "Tones (" + EngineeringFormat.Format(t0.FrequencyHz, "Hz") + " " + t0.Shape + extra + ")";
                    }
                    return "Tones (DC)";
                case SignalRecipeKind.Sweep:
                    return "Sweep (" + EngineeringFormat.Format(r.SweepStartHz, "Hz") + "\u2192" + EngineeringFormat.Format(r.SweepEndHz, "Hz") + ")";
                case SignalRecipeKind.Am:
                case SignalRecipeKind.Fm:
                case SignalRecipeKind.Ask:
                case SignalRecipeKind.Fsk:
                case SignalRecipeKind.Pm:
                case SignalRecipeKind.Bpsk:
                case SignalRecipeKind.Qpsk:
                case SignalRecipeKind.DsbSc:
                    return r.Kind.Label() + " (Fc " + EngineeringFormat.Format(r.CarrierHz, "Hz") + ")";
                case SignalRecipeKind.Harmonic:
                    return "Harmonic (" + EngineeringFormat.Format(r.HarmonicFundamentalHz, "Hz") + ")";
                case SignalRecipeKind.Pwm:
                    return "PWM (" + EngineeringFormat.Format(r.PwmFrequencyHz, "Hz") + ")";
                case SignalRecipeKind.Pulse:
                    double pf = r.PulsePeriodSec > 0.0 ? (1.0 / r.PulsePeriodSec) : 0.0;
                    return "Pulse (" + EngineeringFormat.Format(pf, "Hz") + ")";
                default:
                    return r.Kind.Label();
            }
        }

        /// <summary>Build a recipe from the form. Returns null + error text on parse failure.</summary>
        /// <summary>The EDITED channel's recipe from the panels (no pair
        /// assembly, no pair validation — the switching path uses this to
        /// stash a half-edited definition without punishing the user).</summary>
        private SignalRecipe BuildPanelsRecipe(out string error)
        {
            error = null;
            var recipe = new SignalRecipe();
            recipe.Kind = SelectedKind();

            recipe.SampleRateHz = Parse(SampleRateBox.Text, 48000, ref error, "sample rate");

            // R282at-B24: the imperfections — shared by EVERY kind (they
            // wrap whatever the switch below builds)
            recipe.NoiseSigmaVolts = Parse(ImperNoiseBox.Text, 0, ref error, "imperfection noise sigma");
            recipe.DroopPercentPerSecond = Parse(ImperDroopBox.Text, 0, ref error, "imperfection droop");
            recipe.RuntEveryNPulses = (int)Parse(ImperRuntBox.Text, 0, ref error, "imperfection runt period");
            recipe.RuntAmplitudeFraction = Parse(ImperRuntFracBox.Text, 0.4, ref error, "imperfection runt fraction");

            switch (recipe.Kind)
            {
                case SignalRecipeKind.Sweep:
                    // R220 (SL-4): 0/1/2/3 = Linear/Exponential/Step/List
                    // and the target combo picks WHAT the sweep sweeps.
                    recipe.SweepMode = SweepModeCombo.SelectedIndex == 3 ? SweepMode.List
                        : SweepModeCombo.SelectedIndex == 2 ? SweepMode.Step
                        : SweepModeCombo.SelectedIndex == 1 ? SweepMode.Exponential : SweepMode.Linear;
                    recipe.SweepTarget = SweepTargetCombo.SelectedIndex == 1 ? SweepTarget.Amplitude
                        : SweepTargetCombo.SelectedIndex == 2 ? SweepTarget.FrequencyAndAmplitude
                        : SweepTarget.Frequency;
                    recipe.SweepAmplitudeStart = Parse(SweepAmplStartBox.Text, 1, ref error, "sweep amplitude start");
                    recipe.SweepAmplitudeEnd = Parse(SweepAmplEndBox.Text, 1, ref error, "sweep amplitude end");
                    recipe.SweepStepCount = (int)Parse(SweepStepCountBox.Text, 10, ref error, "sweep step count");
                    recipe.SweepBidirectional = SweepBidirectionalCheck == null || SweepBidirectionalCheck.IsChecked == true;
                    recipe.SweepZeroPhase = SweepZeroPhaseCheck != null && SweepZeroPhaseCheck.IsChecked == true;
                    if (recipe.SweepMode == SweepMode.List)
                    {
                        recipe.SweepListHz = ParseTable(SweepListBox.Text, ref error, "sweep list");
                        if (recipe.SweepListHz.Length == 0 && error == null)
                        {
                            error = "Sweep list needs at least one frequency.";
                        }
                        recipe.SweepDwellSec = Parse(SweepDwellBox.Text, 0, ref error, "sweep dwell");
                    }
                    else
                    {
                        recipe.SweepStartHz = Parse(SweepStartBox.Text, 0, ref error, "sweep start");
                        recipe.SweepEndHz = Parse(SweepEndBox.Text, 0, ref error, "sweep end");
                        recipe.SweepPeriodSec = Parse(SweepPeriodBox.Text, 0, ref error, "sweep period");
                        // the amplitude target HOLDS the carrier — a self-consistent
                        // recipe (the end box is hidden in the UI; the round-trip
                        // stays sane).
                        if (recipe.SweepTarget == SweepTarget.Amplitude)
                        {
                            recipe.SweepEndHz = recipe.SweepStartHz;
                        }
                    }
                    break;

                case SignalRecipeKind.Arbitrary:
                    recipe.Table = ParseTable(ArbTableBox.Text, ref error, "arbitrary table");
                    if (recipe.Table.Length == 0 && error == null)
                    {
                        error = "Arbitrary table needs at least one number.";
                    }
                    break;

                case SignalRecipeKind.Am:
                case SignalRecipeKind.Fm:
                case SignalRecipeKind.Pm:
                case SignalRecipeKind.Fsk:
                case SignalRecipeKind.Bpsk:
                case SignalRecipeKind.Ask:
                case SignalRecipeKind.Sum:
                case SignalRecipeKind.DsbSc:
                case SignalRecipeKind.MultiFsk:
                case SignalRecipeKind.Qpsk:
                    recipe.CarrierHz = Parse(CarrierBox.Text, 0, ref error, "carrier");
                    if (recipe.Kind == SignalRecipeKind.MultiFsk)
                    {
                        // R222: the tone table IS the carrier set; the first
                        // tone rides the (unused) carrier field so the family
                        // validation passes honestly.
                        recipe.FskTonesHz = ParseTable(FskTonesBox.Text, ref error, "FSK tones");
                        if (recipe.FskTonesHz.Length >= 1) recipe.CarrierHz = recipe.FskTonesHz[0];
                    }
                    recipe.CarrierAmplitude = Parse(CarrierAmpBox.Text, 1, ref error, "carrier amplitude");
                    recipe.Depth = Parse(DepthBox.Text, 0, ref error, "depth");
                    recipe.DeviationHz = Parse(DeviationBox.Text, 0, ref error, "deviation");
                    recipe.MarkHz = Parse(MarkBox.Text, 0, ref error, "FSK mark");
                    recipe.PhaseDeviationDeg = Parse(PhaseDevBox.Text, 0, ref error, "phase deviation");
                    recipe.SumWeight = Parse(SumWeightBox.Text, 0.5, ref error, "sum weight");
                    var modulator = new SignalRecipe();
                    modulator.Kind = SignalRecipeKind.Tones;
                    modulator.SampleRateHz = recipe.SampleRateHz;
                    modulator.Seed = 1;
                    modulator.Tones.Add(new ToneRecipe
                    {
                        FrequencyHz = Parse(ModFreqBox.Text, 0, ref error, "modulator frequency"),
                        Amplitude = Parse(ModAmpBox.Text, 1, ref error, "modulator amplitude")
                    });
                    recipe.Modulator = modulator;
                    break;

                case SignalRecipeKind.Iq:
                    recipe.IqOrder = IqOrderCombo.SelectedIndex == 0 ? 4
                        : IqOrderCombo.SelectedIndex == 2 ? 64 : 16;
                    recipe.SymbolRateHz = Parse(IqSymbolRateBox.Text, 1000, ref error, "IQ symbol rate");
                    recipe.CarrierAmplitude = Parse(IqAmpBox.Text, 1, ref error, "IQ peak amplitude");
                    break;

                case SignalRecipeKind.Sequence:
                    recipe.Steps = ParseSequenceSteps(SeqStepsBox.Text, ref error);
                    foreach (SequenceStepRecipe step in recipe.Steps)
                    {
                        if (step.Recipe != null) step.Recipe.SampleRateHz = recipe.SampleRateHz;
                    }
                    recipe.SeqAdvanceMode = SeqAdvanceCombo.SelectedIndex == 1
                        ? SequenceAdvanceMode.Trigger : SequenceAdvanceMode.Auto;
                    break;

                case SignalRecipeKind.Prbs:
                {
                    int orderIndex = PrbsOrderCombo.SelectedIndex;
                    recipe.PrbsOrder = orderIndex < 0 ? 7 : OrderFromComboIndex(orderIndex);
                    recipe.PrbsBitRateHz = Parse(PrbsRateBox.Text, 0, ref error, "bit rate");
                    recipe.PrbsSeed = (uint)Parse(PrbsSeedBox.Text, 0, ref error, "seed");
                    break;
                }

                case SignalRecipeKind.NoiseBand:
                    recipe.NoiseRms = Parse(NoiseRmsBox.Text, 0, ref error, "noise RMS");
                    recipe.NoiseCutoffHz = Parse(NoiseCutoffBox.Text, 0, ref error, "bandwidth");
                    recipe.NoiseNormalizeOutputRms = NoiseNormalizeCheck != null && NoiseNormalizeCheck.IsChecked == true;
                    recipe.Seed = (int)Parse(NoiseSeedBox.Text, 0, ref error, "seed");
                    break;

                case SignalRecipeKind.Harmonic:
                {
                    recipe.HarmonicFundamentalHz = Parse(HarmFundBox.Text, 0, ref error, "fundamental");
                    ParseHarmonicLines(HarmLinesBox.Text, recipe, ref error);
                    break;
                }

                case SignalRecipeKind.Pulse:
                    recipe.PulsePeriodSec = Parse(PulsePeriodBox.Text, 0, ref error, "pulse period");
                    recipe.PulseWidthSec = Parse(PulseWidthBox.Text, 0, ref error, "pulse width");
                    recipe.PulseDelaySec = Parse(PulseDelayBox.Text, 0, ref error, "pulse delay");
                    recipe.PulseRiseSec = Parse(PulseRiseBox.Text, 0, ref error, "rise time");
                    recipe.PulseFallSec = Parse(PulseFallBox.Text, 0, ref error, "fall time");
                    recipe.PulseHighLevel = Parse(PulseHighBox.Text, 0, ref error, "high level");
                    recipe.PulseLowLevel = Parse(PulseLowBox.Text, 0, ref error, "low level");
                    break;

                case SignalRecipeKind.Library:
                {
                    int presetIndex = LibraryPresetCombo.SelectedIndex;
                    recipe.LibraryName = presetIndex >= 0 && presetIndex < WaveformLibrary.Presets.Length
                        ? WaveformLibrary.Presets[presetIndex]
                        : WaveformLibrary.ExpressionKind;
                    recipe.LibraryPoints = (int)Parse(LibraryPointsBox.Text, 0, ref error, "points");
                    recipe.LibraryExpression = LibraryExpressionBox.Text;
                    break;
                }

                case SignalRecipeKind.Burst:
                    recipe.BurstDurationSec = Parse(BurstDurBox.Text, 0, ref error, "burst length");
                    recipe.BurstPeriodSec = Parse(BurstPeriodBox.Text, 0, ref error, "burst period");
                    recipe.BurstCount = (int)Parse(BurstCountBox.Text, 1, ref error, "burst count");
                    recipe.BurstIdleLevel = Parse(BurstIdleBox.Text, 0, ref error, "idle level");
                    var gated = new SignalRecipe();
                    gated.Kind = SignalRecipeKind.Tones;
                    gated.SampleRateHz = recipe.SampleRateHz;
                    gated.Seed = 1;
                    gated.Tones.Add(new ToneRecipe
                    {
                        FrequencyHz = Parse(BurstFreqBox.Text, 0, ref error, "burst signal frequency"),
                        Amplitude = Parse(BurstAmpBox.Text, 1, ref error, "burst signal amplitude")
                    });
                    recipe.Modulator = gated;
                    break;

                case SignalRecipeKind.Pwm:
                    recipe.PwmFrequencyHz = Parse(PwmFreqBox.Text, 0, ref error, "PWM frequency");
                    recipe.PwmDuty = Parse(PwmDutyBox.Text, 0.5, ref error, "PWM duty");
                    break;

                default: // Tones
                    recipe.DcOffset = Parse(DcBox.Text, 0, ref error, "DC offset");
                    recipe.NoiseRms = Parse(NoiseBox.Text, 0, ref error, "noise RMS");
                    recipe.Seed = (int)Parse(SeedBox.Text, 1, ref error, "seed");
                    foreach (ToneRow row in _tones)
                    {
                        var tone = new ToneRecipe
                        {
                            FrequencyHz = Parse(row.FrequencyText, 0, ref error, "tone frequency"),
                            Amplitude = Parse(row.AmplitudeText, 0, ref error, "tone amplitude"),
                            PhaseDeg = Parse(row.PhaseText, 0, ref error, "tone phase"),
                            Duty = Parse(row.DutyText, 0.5, ref error, "tone duty"),
                            Shape = ShapeFromIndex(row.ShapeIndex)
                        };
                        recipe.Tones.Add(tone);
                    }
                    break;
            }
            return recipe;
        }

        /// <summary>R219 (ENF: channel B must have EVERYTHING channel A
        /// has): the full-parity pair assembly. The panels hold the EDITED
        /// channel's definition (any kind); the other channel comes from
        /// its stash. Both channels share the sample-rate box (the model's
        /// coherence rule); the pair-level knobs (track / mutual AM / sum)
        /// ride the base recipe as before.</summary>
        private SignalRecipe CommitPanelsIntoChannel(bool channelB, SignalRecipe panels)
        {
            if (panels == null) return null;
            SignalRecipe root = channelB ? _recipeB : _recipeA;
            int layerIdx = channelB ? _editingLayerIndexB : _editingLayerIndexA;
            if (layerIdx < 0 || root == null || root.Layers == null || layerIdx >= root.Layers.Count)
            {
                if (root != null)
                {
                    panels.BaseEnabled = root.BaseEnabled;
                    if (root.Layers != null && root.Layers.Count > 0 && (panels.Layers == null || panels.Layers.Count == 0))
                    {
                        panels.Layers = root.Layers;
                    }
                }
                PropagateChannelSampleRate(panels, panels.SampleRateHz);
                if (channelB) { _editingLayerIndexB = -1; _recipeB = panels; }
                else { _editingLayerIndexA = -1; _recipeA = panels; }
                return panels;
            }
            panels.Layers = new List<SignalLayerRecipe>();
            root.Layers[layerIdx].Recipe = panels;
            PropagateChannelSampleRate(root, panels.SampleRateHz);
            return root;
        }

        private static void PropagateChannelSampleRate(SignalRecipe r, double fs)
        {
            if (r == null || !(fs > 0.0)) return;
            r.SampleRateHz = fs;
            // Noise bandwidth at or above Nyquist is a valid full-band
            // request; do not silently turn it into a filtered recipe.
            if (r.Modulator != null) PropagateChannelSampleRate(r.Modulator, fs);
            if (r.Steps != null)
            {
                for (int i = 0; i < r.Steps.Count; i++)
                {
                    if (r.Steps[i] != null && r.Steps[i].Recipe != null)
                        PropagateChannelSampleRate(r.Steps[i].Recipe, fs);
                }
            }
            if (r.Layers != null)
            {
                for (int i = 0; i < r.Layers.Count; i++)
                {
                    if (r.Layers[i] != null && r.Layers[i].Recipe != null)
                        PropagateChannelSampleRate(r.Layers[i].Recipe, fs);
                }
            }
        }

        private SignalRecipe BuildRecipe(out string error)
        {
            SignalRecipe edited = BuildPanelsRecipe(out error);
            if (edited == null) return null;

            SignalRecipe pair;
            if (_editingB)
            {
                if (ChanBEnable.IsChecked != true)
                {
                    error = "Channel B is disabled - enable it to edit CH B.";
                    return null;
                }
                if (_recipeA == null)
                {
                    error = "Channel A has no definition yet - switch to CH A and build one.";
                    return null;
                }
                _recipeB = CommitPanelsIntoChannel(true, edited);
                PropagateChannelSampleRate(_recipeA, edited.SampleRateHz);
                pair = _recipeA;
                pair.ChannelB = _recipeB;
            }
            else
            {
                _recipeA = CommitPanelsIntoChannel(false, edited);
                pair = _recipeA;
                if (ChanBEnable.IsChecked == true)
                {
                    if (_recipeB == null) _recipeB = DefaultChannelB(pair.SampleRateHz);
                    PropagateChannelSampleRate(_recipeB, pair.SampleRateHz);
                    pair.ChannelB = _recipeB;
                }
            }
            if (ChanBEnable.IsChecked == true)
            {
                // the shared box governs BOTH channels (the coherence
                // rule) — A's stash may predate the box's latest edit.
                pair.SampleRateHz = edited.SampleRateHz;
                pair.ChannelBTrackRatio = Parse(ChanBTrackBox.Text, 0, ref error, "channel B track ratio");
                pair.ChannelBMutualAmDepth = Parse(ChanBAmBox.Text, 0, ref error, "channel B mutual AM depth");
                pair.ChannelBSumEnabled = ChanBSumCheck.IsChecked == true;
                if (pair.ChannelB != null) PropagateChannelSampleRate(pair.ChannelB, pair.SampleRateHz);
            }
            else if (pair.ChannelB != null)
            {
                pair.ChannelB = null;
            }
            return pair;
        }

        /// <summary>The B stash's birth state: the classic default pair
        /// tone (300 Hz, half amplitude) — what the old three boxes meant,
        /// now as a full Tones recipe.</summary>
        private static SignalRecipe DefaultChannelB(double sampleRateHz)
        {
            var b = new SignalRecipe();
            b.Kind = SignalRecipeKind.Tones;
            b.SampleRateHz = sampleRateHz;
            b.Tones.Add(new ToneRecipe
            {
                FrequencyHz = 300,
                Amplitude = 0.5,
                PhaseDeg = 0
            });
            return b;
        }

        /// <summary>R159: the sequence editor's line format - one step
        /// per line "duration_s, repeats, tone_hz"; lines starting with #
        /// are comments (shown for steps the v1 editor cannot express -
        /// the drop is VISIBLE here, never silent).</summary>
        /// <summary>R160: picking a preset loads ITS formula into the
        /// editor - the library's source of truth is the formula, and it
        /// is editable (any formula is a new waveform).</summary>
        private void OnLibraryPresetChanged(object sender, SelectionChangedEventArgs e)
        {
            int index = LibraryPresetCombo.SelectedIndex;
            if (index >= 0 && index < WaveformLibrary.Presets.Length && LibraryExpressionBox != null)
            {
                LibraryExpressionBox.Text = WaveformLibrary.Formula(WaveformLibrary.Presets[index]);
            }
        }

        private static int OrderFromComboIndex(int index)
        {
            // items: PN3..PN25 (indices 0..22), then PN28..PN32 (23..27)
            if (index <= 22) return index + 3;
            return index + 5;
        }

        private static int ComboIndexFromOrder(int order)
        {
            if (order >= 3 && order <= 25) return order - 3;
            if (order >= 28 && order <= 32) return order - 5;
            return 4;   // PN7
        }

        /// <summary>R163: the harmonic editor's line format - one
        /// harmonic per line "amplitude, phase_deg".</summary>
        private static void ParseHarmonicLines(string text, SignalRecipe recipe, ref string error)
        {
            var amps = new System.Collections.Generic.List<double>();
            var phases = new System.Collections.Generic.List<double>();
            string[] lines = (text ?? "").Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim().TrimEnd('\r');
                if (line.Length == 0) continue;
                string[] parts = line.Split(new[] { ',', ' ', '\t' },
                    System.StringSplitOptions.RemoveEmptyEntries);
                double amp, phase;
                if (parts.Length != 2
                    || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out amp)
                    || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out phase))
                {
                    if (error == null) error = "Harmonic line needs two numbers (amplitude, phase_deg): \"" + line + "\"";
                    continue;
                }
                amps.Add(amp);
                phases.Add(phase);
            }
            if (amps.Count == 0 && error == null)
            {
                error = "The harmonic editor needs at least the fundamental (amplitude, phase_deg).";
            }
            recipe.HarmonicAmps = amps.ToArray();
            recipe.HarmonicPhasesDeg = phases.ToArray();
        }

        private static List<SequenceStepRecipe> ParseSequenceSteps(string text, ref string error)
        {
            var steps = new List<SequenceStepRecipe>();
            string[] lines = (text ?? "").Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim().TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] parts = line.Split(new[] { ',', ' ', '\t' },
                    System.StringSplitOptions.RemoveEmptyEntries);
                // R222 (SL-5): 3 numbers = the classic step; 5 = with the
                // per-step flags (sync / marker: "S" or "-", "M" or "-").
                if (parts.Length != 3 && parts.Length != 5)
                {
                    if (error == null) error = "Sequence line needs three numbers (duration_s, repeats, tone_hz) or five (…, sync, marker): \"" + line + "\"";
                    continue;
                }
                double duration;
                int repeats;
                double freq;
                if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out duration)
                    || !int.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out repeats)
                    || !double.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out freq))
                {
                    if (error == null) error = "Sequence line needs three numbers (duration_s, repeats, tone_hz): \"" + line + "\"";
                    continue;
                }
                bool sync = false, marker = false;
                if (parts.Length == 5)
                {
                    if ((parts[3] != "S" && parts[3] != "s" && parts[3] != "-")
                        || (parts[4] != "M" && parts[4] != "m" && parts[4] != "-"))
                    {
                        if (error == null) error = "Sequence flags must be S or - and M or -: \"" + line + "\"";
                        continue;
                    }
                    sync = parts[3] == "S" || parts[3] == "s";
                    marker = parts[4] == "M" || parts[4] == "m";
                }
                var tone = new SignalRecipe();
                tone.Kind = SignalRecipeKind.Tones;
                tone.SampleRateHz = 48000; // overwritten by the caller's rate
                tone.Tones.Add(new ToneRecipe { FrequencyHz = freq, Amplitude = 1 });
                steps.Add(new SequenceStepRecipe
                {
                    Recipe = tone,
                    DurationSec = duration,
                    Repeats = repeats,
                    SyncFlag = sync,
                    MarkerFlag = marker
                });
            }
            if (steps.Count == 0 && error == null)
            {
                error = "Sequence needs at least one step (duration_s, repeats, tone_hz).";
            }
            return steps;
        }

        private static WaveShape ShapeFromIndex(int index)
        {
            switch (index)
            {
                case 1: return WaveShape.Square;
                case 2: return WaveShape.Triangle;
                case 3: return WaveShape.Sawtooth;
                default: return WaveShape.Sine;
            }
        }

        private static double Parse(string text, double fallback, ref string error, string field)
        {
            double value;
            if (double.TryParse((text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return value;
            }
            if (error == null) error = "Invalid number for " + field + ": \"" + (text ?? "").Trim() + "\"";
            return fallback;
        }

        private static double[] ParseTable(string text, ref string error, string field)
        {
            double[] values;
            string detail;
            if (!SignalTableParser.TryParse(text, out values, out detail) && error == null)
                error = "Invalid " + field + ": " + detail;
            return values;
        }

        private void UpdateValidation()
        {
            string error;
            SignalRecipe recipe = BuildRecipe(out error);
            if (error != null)
            {
                ValidationText.Text = "✗ " + error;
                ValidationText.Foreground = FindBrush("Brush.Error", System.Windows.Media.Brushes.OrangeRed);
                return;
            }
            string invalid = recipe.Validate();
            if (invalid != null)
            {
                ValidationText.Text = "✗ " + invalid;
                ValidationText.Foreground = FindBrush("Brush.Error", System.Windows.Media.Brushes.OrangeRed);
                return;
            }
            ValidationText.Text = "✓ " + recipe.Describe();
            ValidationText.Foreground = FindBrush("Brush.TextDim", System.Windows.Media.Brushes.Gray);
        }

        private static System.Windows.Media.Brush FindBrush(string key, System.Windows.Media.Brush fallback)
        {
            object found = Application.Current != null ? Application.Current.TryFindResource(key) : null;
            return found as System.Windows.Media.Brush ?? fallback;
        }

        // ==================================================================
        // Preview / play
        // ==================================================================
        private double ResolvePreviewWindowSeconds(SignalRecipe recipe)
        {
            if (recipe == null) return 0.015;
            double loopA = EstimatePreviewLoopHz(recipe);
            double loopB = recipe.ChannelB != null ? EstimatePreviewLoopHz(recipe.ChannelB) : 0.0;
            double refLoop = (loopA > 0.0 && loopB > 0.0) ? Math.Min(loopA, loopB) : Math.Max(loopA, loopB);
            return SignalLabDacPlanner.ComputePreviewWindowSeconds(refLoop);
        }

        private int ResolvePreviewSampleCount(SignalRecipe recipe)
        {
            if (recipe == null) return 1024;
            double loopA = EstimatePreviewLoopHz(recipe);
            double loopB = recipe.ChannelB != null ? EstimatePreviewLoopHz(recipe.ChannelB) : 0.0;
            double refLoop = (loopA > 0.0 && loopB > 0.0) ? Math.Min(loopA, loopB) : Math.Max(loopA, loopB);
            return SignalLabDacPlanner.ComputePreviewSampleCount(recipe.SampleRateHz, refLoop);
        }

        private void EnableChannelBSilently()
        {
            if (ChanBEnable == null || ChanBEnable.IsChecked == true) return;
            _suppressAutoPreview = true;
            try
            {
                ChanBEnable.IsChecked = true;
            }
            finally
            {
                _suppressAutoPreview = false;
            }
            UpdateEditingSelector();
            UpdateValidation();
        }

        private void OnPreview(object sender, RoutedEventArgs e)
        {
            RenderRecipePreview(sender, e);
        }

        private void OnNativeTimePreview(object sender, RoutedEventArgs e)
        {
            ShowNativeRecipePreview();
        }

        private void OnPlay(object sender, RoutedEventArgs e)
        {
            if (_playing)
            {
                StopPlay();
                return;
            }

            string error;
            SignalRecipe recipe = BuildRecipe(out error);
            if (error == null) error = recipe.Validate();
            if (error != null)
            {
                MessageBox.Show(this, error, "Signal invalid", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            StartPlay(recipe, false, 0, 0.0);
        }

        /// <summary>R215 (ENF: "simulate for a duration"): parse the box +
        /// unit, refuse anything below one sample, and start the timed run.
        /// The duration is SIGNAL time (samples = duration x fs), not wall
        /// time — the same rule the record path uses.</summary>
        private void OnPlayTimed(object sender, RoutedEventArgs e)
        {
            if (_playing)
            {
                StopPlay();
                return;
            }

            string error;
            SignalRecipe recipe = BuildRecipe(out error);
            if (error == null) error = recipe.Validate();
            if (error != null)
            {
                MessageBox.Show(this, error, "Signal invalid", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            double value;
            if (!double.TryParse(TimedPlayBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value) || value <= 0)
            {
                MessageBox.Show(this,
                    "The timed play needs a positive duration (e.g. 10 ms).",
                    "Timed play", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            double seconds = value * TimedUnitMultiplier();
            long samples = (long)Math.Round(seconds * recipe.SampleRateHz,
                MidpointRounding.AwayFromZero);
            if (samples < 1)
            {
                MessageBox.Show(this,
                    "At " + Format.Points((int)Math.Min(int.MaxValue, recipe.SampleRateHz)) +
                    " S/s the smallest playable duration is one sample = " +
                    EngineeringFormat.Format(1.0 / recipe.SampleRateHz, "s") +
                    " — the entered duration is below it.",
                    "Timed play", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            StartPlay(recipe, true, samples, seconds);
        }

        private double TimedUnitMultiplier()
        {
            switch (TimedPlayUnit.SelectedIndex)
            {
                case 0: return 1.0;        // s
                case 2: return 1e-6;       // µs
                case 3: return 1e-9;       // ns
                default: return 1e-3;      // ms
            }
        }

        private void StartPlay(SignalRecipe recipe, bool timed, long timedSamples, double timedSeconds)
        {
            _timedActive = timed;
            _timedRemaining = timedSamples;
            _timedTotal = timedSamples;
            _timedSeconds = timedSeconds;
            try
            {
                int viewMode = SelectedChartViewIndex();
                if ((viewMode != 0 || _xyMode) && recipe.ChannelB == null && ChanBEnable != null && ChanBEnable.IsChecked != true)
                {
                    EnableChannelBSilently();
                    string rebuildErr;
                    SignalRecipe rebuilt = BuildRecipe(out rebuildErr);
                    if (rebuildErr == null && rebuilt != null) recipe = rebuilt;
                }

                _playSource = SignalFactory.Create(recipe);
                _playPair = recipe.ChannelB != null ? SignalFactory.CreatePair(recipe) : null;
                _playPairSum = recipe.ChannelBSumEnabled;
                playingSequenceStepCount = recipe.Kind == SignalRecipeKind.Sequence && recipe.Steps != null
                    ? recipe.Steps.Count : 0;

                // SL-2 (R216): the speaker audition — per ENF's tick, AO1
                // routes LEFT and AO2 routes RIGHT; one live level. A bad
                // level or an over-cap source rate refuses the PLAY loudly
                // (the house rule); a failed device open is SOFT (the chart
                // keeps playing, only the sound is gone).
                _speakerEngine = null;
                _speaker = null;
                bool routeA = SpeakerACheck.IsChecked == true;
                bool routeB = SpeakerBCheck.IsChecked == true;
                if (routeA || routeB)
                {
                    double levelPercent;
                    if (!double.TryParse(SpeakerLevelBox.Text, NumberStyles.Float,
                            CultureInfo.InvariantCulture, out levelPercent)
                        || levelPercent < 0 || levelPercent > 400)
                    {
                        MessageBox.Show(this,
                            "The speaker level must be a number in 0..400 %.",
                            "Speaker playback", MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                        return;
                    }
                    try
                    {
                        _speakerEngine = new SpeakerEngine(
                            recipe.SampleRateHz, routeA, routeB,
                            levelPercent / 100.0, SpeakerEngine.DeviceRateHz * 2);
                    }
                    catch (Exception ex)
                    {
                        MessageBox.Show(this, ex.Message, "Speaker playback",
                            MessageBoxButton.OK, MessageBoxImage.Warning);
                        return;
                    }
                    int deviceId = SpeakerDeviceCombo.SelectedIndex - 1;
                    _speaker = new WaveOutSpeaker(_speakerEngine, deviceId);
                    if (!_speaker.IsOpen)
                    {
                        SpeakerStatus.Text = _speaker.OpenError;
                        _speaker.Dispose();
                        _speaker = null;
                        _speakerEngine = null;
                    }
                    else
                    {
                        SpeakerStatus.Text = "speaker streaming - " +
                            (routeA ? "AO1→left " : "") +
                            (routeB ? "AO2→right " : "") +
                            "@ " + Format.Points((int)Math.Min(int.MaxValue,
                                recipe.SampleRateHz)) + " S/s" +
                            (recipe.SampleRateHz != SpeakerEngine.DeviceRateHz
                                ? " (resampled to " + Format.Points(SpeakerEngine.DeviceRateHz) + " S/s)"
                                : "")
                            // R669 (SL-21): name the cost of that resample.
                            // The word "resampled" was the whole disclosure,
                            // and upsampling was documented as incapable of
                            // aliasing — it is not. Below the device rate the
                            // linear interpolator leaves the source's images
                            // in the audio band; at 8 kS/s the first one sits
                            // about 4.3 dB under the tone it accompanies.
                            + SpeakerImagingNote()
                            + " → " + _speaker.DeviceName + ".";
                    }
                }

                // SL-3: XY needs both channels — a single-channel recipe
                // switches back to YT with an honest notice.
                EnsureXyUsable(recipe);
                if (_xyMode) XyChart.BeginTrail(20000);

                _previewShows = null;
                PreviewChart.ClearAll();
                PreviewChart.ClearMarkers();
                bool autoY = VdivCombo == null || VdivCombo.SelectedIndex <= 0;
                PreviewChart.SetAxisAutoRange(true, autoY);
                if (autoY)
                {
                    PreviewChart.ZoomExtents();
                }

                _playWindowSeconds = ResolvePreviewWindowSeconds(recipe);
                _playFollowX = true;
                _playedTotalSamples = 0;
                _playSampleCarry = 0.0;
                _timedChunkTarget = (timed && timedSeconds < 0.40)
                    ? (int)Math.Max(16L, Math.Min(2048L, (timedSamples + 23L) / 24L))
                    : 0;

                int rollingCap = Math.Max(4096, Math.Min(32768, ResolvePreviewSampleCount(recipe) * 8));
                int streamCap = timed
                    ? (int)Math.Min(200000L, Math.Max(256L, timedSamples + 64L))
                    : rollingCap;
                _retainedPlayCap = streamCap;
                _retainedPlayRateHz = recipe.SampleRateHz;
                _retainedPlayA.Clear();
                _retainedPlayB.Clear();
                PreviewChart.BeginStream(streamCap);
                if (timed && !_xyMode && timedSeconds > 0.0)
                {
                    PreviewChart.SetXRange(0.0, Math.Max(1.0 / recipe.SampleRateHz, timedSeconds));
                }
                _playClock.Restart();
                StartPlayPump();   // R666 (SL-13): generation off the UI thread.
                _playTimer.Start();
                _playing = true;
                PlayButton.Content = "\u25a0 Stop";
                if (TimedPlayButton != null)
                {
                    TimedPlayButton.Content = timed ? "\u25a0 Stop" : "Play for";
                    TimedPlayButton.IsEnabled = timed;
                }
                UpdateStatus(timed
                    ? "timed play running (" + EngineeringFormat.Format(timedSeconds, "s") + " = " + Format.Points((int)Math.Min(int.MaxValue, timedSamples)) + " samples)…"
                    : "streaming live (" + ViewModeLabel(viewMode) + ") @ " + Format.Points((int)Math.Min(int.MaxValue, recipe.SampleRateHz)) + " S/s");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Play failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private int ComputeStreamTickPoints(double sampleRateHz)
        {
            double elapsed = _playClock.Elapsed.TotalSeconds;
            _playClock.Restart();
            // R719 (F-02): the old guard also replaced anything above 250 ms
            // with 16 ms — so the LARGEST stalls were the only ones that
            // produced no debt at all. The clamp below already bounds the
            // per-tick work and books the difference through NotePacingDebt;
            // there is nothing the upper bound protected.
            if (elapsed <= 0.0) elapsed = 0.016;
            double exact = elapsed * sampleRateHz + _playSampleCarry;
            int pts = (int)Math.Floor(exact);
            if (pts < 64) pts = 64;
            if (pts > 4096)
            {
                // R666 (SL-13): the clamp bounds the per-tick work, which is
                // right. Zeroing the carry did something else entirely: it
                // FORGOT the samples the stream owed. A 50 ms stall at
                // 192 kS/s owes 9,600, takes 4,096 and lost 5,504 -- a
                // 28.7 ms slip in the time base with nothing on screen to
                // say so. The debt is now measured and reported; it is
                // still not paid, because paying it would mean generating
                // a burst the clock never asked for.
                long abandoned = (long)Math.Floor(exact) - 4096L;
                pts = 4096;
                _playSampleCarry = 0.0;
                if (_playPump != null && abandoned > 0) _playPump.NotePacingDebt(abandoned);
            }
            else
            {
                _playSampleCarry = Math.Max(0.0, exact - pts);
            }
            return pts;
        }

        /// <summary>R719 (F-29): a real drain shortfall (the ring ran dry),
        /// reported at most once a second so the status bar stays readable.
        /// The old unconditional line described the drain's block
        /// granularity, not a fault, and was printed on nearly every tick.</summary>
        private void NoteTickShortfall(int got, int wanted)
        {
            DateTime now = DateTime.UtcNow;
            if ((now - _lastShortfallStatusUtc).TotalMilliseconds < 1000.0) return;
            _lastShortfallStatusUtc = now;
            string acct = _playPump != null ? _playPump.Accounting() : "";
            UpdateStatus("tick short by " + (wanted - got) + " of " + wanted
                + " sample(s) — the ring was empty \u00b7 " + acct + ".");
        }

        private void AdvanceLivePlayViewport(int appendedCount, double sampleRateHz)
        {
            _playedTotalSamples += appendedCount;
            if (_xyMode || _timedActive || !_playFollowX || !(sampleRateHz > 0.0)) return;
            double tEnd = _playedTotalSamples / sampleRateHz;
            double win = Math.Max(4.0 / sampleRateHz, _playWindowSeconds);
            double tStart = Math.Max(0.0, tEnd - win);
            double xRight = Math.Max(tStart + win, tEnd);
            PreviewChart.SetXRange(tStart, xRight);
        }

        private void RefreshSequencePlayHud()
        {
            var playingSequence = (_playSource as SequenceSource)
                ?? (_playPair != null ? (_playPair.RawChannelA as SequenceSource ?? _playPair.RawChannelB as SequenceSource) : null);
            if (playingSequence != null)
            {
                DateTime nowSeq = DateTime.UtcNow;
                if ((nowSeq - _seqLastUi).TotalMilliseconds >= 100)
                {
                    _seqLastUi = nowSeq;
                    SeqLiveText.Text = "step " + (playingSequence.CurrentStepIndex + 1) + "/" +
                        playingSequenceStepCount + (playingSequence.WaitingForTrigger ? " · WAITING for trigger" : "")
                        + (playingSequence.CurrentSync ? " · S" : "")
                        + (playingSequence.CurrentMarker ? " · M" : "");
                }
            }
            if (SeqAdvanceButton != null)
            {
                bool waiting = playingSequence != null && playingSequence.WaitingForTrigger;
                if (SeqAdvanceButton.IsEnabled != waiting) SeqAdvanceButton.IsEnabled = waiting;
            }
        }

        /// <summary>R666 (SL-13): build the pump for whichever source is
        /// about to play. Only this delegate ever calls the generator, and
        /// it is called on exactly one thread, so a stateful source is
        /// never re-entered.</summary>
        private void StartPlayPump()
        {
            StopPlayPump();
            DualChannelSource pair = _playPair;
            ISampleSource single = _playSource;
            if (pair == null && single == null) return;
            LivePlayPump.BlockGenerator gen;
            if (pair != null)
            {
                gen = delegate(int want)
                {
                    double[][] both = pair.GeneratePair(want);
                    if (both == null || both[0] == null) return null;
                    return new LivePlayBlock { A = both[0], B = both[1] };
                };
            }
            else
            {
                gen = delegate(int want)
                {
                    double[] block = single.Generate(want);
                    if (block == null) return null;
                    if (block.Length > want)
                    {
                        throw new InvalidOperationException("The source returned an oversized block.");
                    }
                    return new LivePlayBlock { A = block, B = null };
                };
            }
            // R719 (F-25): the prefetch depth is a TIME, not a sample count.
            // 1024 samples was ~85 ms at 48 kS/s, 4.1 s at 1 kS/s (Stop's
            // join could never win, and the first drain was starved for a
            // second) and 4 ms at 1 MS/s (under one scheduler quantum).
            // 20 ms is scale-free: the same ride-a-hiccup depth at any rate.
            double fs = pair != null ? pair.SampleRateHz
                : (single != null ? single.SampleRateHz : 0.0);
            int chunk = LivePlayPump.DefaultChunkSamples;
            if (fs > 0.0 && !double.IsNaN(fs) && !double.IsInfinity(fs))
            {
                long wanted = (long)Math.Round(fs * 0.020);
                if (wanted < LivePlayPump.MinChunkSamples) wanted = LivePlayPump.MinChunkSamples;
                if (wanted > 8192) wanted = 8192;
                chunk = (int)wanted;
            }
            _playPump = new LivePlayPump(gen, chunk, 4 * chunk);
            _playPump.Start();
        }

        private void StopPlayPump()
        {
            if (_playPump == null) return;
            _playPump.Dispose();
            _playPump = null;
        }

        private void OnPlayTick(object sender, EventArgs e)
        {
            if (!_playing) return;
            double activeFs = _playPair != null
                ? _playPair.SampleRateHz
                : (_playSource != null ? _playSource.SampleRateHz : _retainedPlayRateHz);
            int pointsPerTick = (_timedActive && _timedChunkTarget > 0)
                ? _timedChunkTarget
                : ComputeStreamTickPoints(activeFs > 0.0 ? activeFs : 48000.0);
            if (_timedActive)
            {
                if (_timedRemaining <= 0)
                {
                    FinishTimedRun();
                    return;
                }
                pointsPerTick = (int)Math.Min(pointsPerTick, _timedRemaining);
            }

            RefreshSequencePlayHud();

            int viewMode = SelectedChartViewIndex();
            SignalLabMathOp mathOp = SelectedMathOp();

            if (_playPair != null)
            {
                // R666 (SL-13): the tick DRAINS; it does not generate. The
                // samples were built on the pump's own thread while this
                // thread was drawing the previous ones.
                double[][] both;
                if (!TryDrainPumpPair(pointsPerTick, out both)) return;
                // R719 (F-01 + F-29): the drain now honours the request, so
                // this is a genuine shortfall (an empty ring) and not the
                // drain's old 1024-sample granularity. It is also no longer
                // printed 60 times a second: the accounting line is only
                // worth reading when something is actually wrong.
                if (both[0].Length < pointsPerTick)
                    NoteTickShortfall(both[0].Length, pointsPerTick);
                AppendRetainedPlayChunks(both[0], both[1]);
                if (_speakerEngine != null) _speakerEngine.WriteChunk(both[0], both[1]);
                if (_xyMode) XyChart.AppendTrail(both[0], both[1]);

                bool showAllThree = viewMode == 4 || (viewMode == 3 && _playPairSum);
                bool needMath = viewMode == 2 || showAllThree;
                double[] mathChunk = null;
                if (needMath)
                {
                    if (_sumScratch == null || _sumScratch.Length != both[0].Length)
                    {
                        _sumScratch = new double[both[0].Length];
                    }
                    double[] calc = SignalLabDacPlanner.ComputeMath(both[0], both[1], mathOp);
                    Array.Copy(calc, _sumScratch, both[0].Length);
                    mathChunk = _sumScratch;
                }

                if (viewMode == 0)
                {
                    PreviewChart.AppendStream(0, both[0], _playPair.SampleRateHz);
                    ShowChannelLegend(true, false, false);
                }
                else if (viewMode == 1)
                {
                    PreviewChart.AppendStream(1, both[1], _playPair.SampleRateHz);
                    ShowChannelLegend(false, true, false);
                }
                else if (viewMode == 2)
                {
                    PreviewChart.AppendStream(2, mathChunk, _playPair.SampleRateHz);
                    ShowChannelLegend(false, false, true);
                }
                else
                {
                    PreviewChart.AppendStream(0, both[0], _playPair.SampleRateHz);
                    PreviewChart.AppendStream(1, both[1], _playPair.SampleRateHz);
                    ShowChannelLegend(true, true, showAllThree);
                    if (showAllThree && mathChunk != null)
                    {
                        PreviewChart.AppendStream(2, mathChunk, _playPair.SampleRateHz);
                    }
                }

                AdvanceLivePlayViewport(both[0].Length, _playPair.SampleRateHz);

                if (_timedActive)
                {
                    _timedRemaining -= both[0].Length;
                    if (_timedRemaining <= 0)
                    {
                        FinishTimedRun();
                        return;
                    }
                }
                return;
            }
            if (_playSource == null) return;
            double[] chunk;
            // R666 (SL-13): drained, not generated, for the same reason.
            if (!TryDrainPumpSingle(pointsPerTick, out chunk)) return;
            if (chunk.Length == 0)
            {
                if (_timedActive)
                {
                    long done = _timedTotal - _timedRemaining;
                    UpdateStatus("source exhausted after " +
                        Format.Points((int)Math.Min(int.MaxValue, done)) +
                        " of " + Format.Points((int)Math.Min(int.MaxValue, _timedTotal)) +
                        " samples - before the timed duration.");
                }
                StopPlay();
                return;
            }
            AppendRetainedPlayChunks(chunk, null);
            if (_speakerEngine != null) _speakerEngine.WriteChunk(chunk, null);
            PreviewChart.AppendStream(0, chunk, _playSource.SampleRateHz);
            ShowChannelLegend(true, false, false);
            AdvanceLivePlayViewport(chunk.Length, _playSource.SampleRateHz);
            if (_timedActive)
            {
                _timedRemaining -= chunk.Length;
                if (_timedRemaining <= 0)
                {
                    FinishTimedRun();
                }
            }
        }

        // A single source can fail after consuming part of a request. Do not
        // paint or play a fabricated replacement; stop and name the unknown
        // tail instead. A short, non-null block keeps the existing semantics.
        /// <summary>R666 (SL-13): take what the pump really has. A
        /// shortfall is an UNDERRUN and is reported, never padded with
        /// zeros and never hidden by generating inline (which would
        /// re-enter a stateful source from the wrong thread).</summary>
        private bool TryDrainPumpPair(int requested, out double[][] both)
        {
            both = null;
            if (_playPump == null) return false;
            if (_playPump.Failure != null)
            {
                string why = _playPump.Failure;
                string acct = _playPump.Accounting();
                StopPlay();
                UpdateStatus("pair stopped: " + why + " \u00b7 " + acct
                    + "; the unseen source tail is unknown.");
                return false;
            }
            int shortfall;
            List<LivePlayBlock> taken = _playPump.Drain(requested, out shortfall);
            int total = 0;
            for (int i = 0; i < taken.Count; i++) total += taken[i].Length;
            if (total == 0)
            {
                if (_playPump.Exhausted && _playPump.Queued == 0)
                {
                    string acct = _playPump.Accounting();
                    StopPlay();
                    UpdateStatus("paired source exhausted \u00b7 " + acct + ".");
                    return false;
                }
                UpdateStatus("waiting for paired samples \u00b7 " + _playPump.Accounting()
                    + ". A dry source is not assumed finished.");
                return false;
            }
            var a = new double[total];
            var b = new double[total];
            int at = 0;
            for (int i = 0; i < taken.Count; i++)
            {
                LivePlayBlock blk = taken[i];
                // R719 (F-01): a block may be a window onto a split one, so
                // read from its Offset. Copying from 0 here would replay the
                // head of every split block and desynchronise the pair.
                Array.Copy(blk.A, blk.Offset, a, at, blk.Length);
                if (blk.B != null) Array.Copy(blk.B, blk.Offset, b, at, blk.Length);
                at += blk.Length;
            }
            both = new double[][] { a, b };
            return true;
        }

        private bool TryDrainPumpSingle(int requested, out double[] chunk)
        {
            chunk = null;
            if (_playPump == null) return false;
            if (_playPump.Failure != null)
            {
                string why = _playPump.Failure;
                string acct = _playPump.Accounting();
                StopPlay();
                UpdateStatus("source stopped: " + why + " \u00b7 " + acct
                    + "; the unseen source tail is unknown.");
                return false;
            }
            int shortfall;
            List<LivePlayBlock> taken = _playPump.Drain(requested, out shortfall);
            int total = 0;
            for (int i = 0; i < taken.Count; i++) total += taken[i].Length;
            if (total == 0)
            {
                // Exhausted AND drained is the end of the source; dry but
                // not exhausted is only a slow producer.
                chunk = (_playPump.Exhausted && _playPump.Queued == 0) ? new double[0] : null;
                if (chunk == null)
                {
                    UpdateStatus("waiting for samples \u00b7 " + _playPump.Accounting()
                        + ". A dry source is not assumed finished.");
                    return false;
                }
                return true;
            }
            var block = new double[total];
            int at = 0;
            for (int i = 0; i < taken.Count; i++)
            {
                // R719 (F-01): read from the block's Offset — a split block's
                // tail lives past the samples the previous drain already took.
                Array.Copy(taken[i].A, taken[i].Offset, block, at, taken[i].Length);
                at += taken[i].Length;
            }
            chunk = block;
            return true;
        }

        /// <summary>R215: the timed run reached its exact sample count —
        /// stop, auto-frame when V/div is on auto, and report exact sample count.</summary>
        private void FinishTimedRun()
        {
            double seconds = _timedSeconds;
            long total = _timedTotal;
            double fs = 0;
            if (_playSource != null) fs = _playSource.SampleRateHz;
            else if (_playPair != null) fs = _playPair.SampleRateHz;
            StopPlay();
            if (!_xyMode)
            {
                if (VdivCombo != null && VdivCombo.SelectedIndex <= 0)
                {
                    PreviewChart.ZoomExtents();
                }
                if (seconds > 0.0 && fs > 0.0)
                {
                    PreviewChart.SetXRange(0.0, Math.Max(1.0 / fs, seconds));
                }
            }
            else
            {
                XyChart.ZoomExtents();
            }
            UpdateStatus("timed run finished - " + EngineeringFormat.Format(seconds, "s") +
                " = " + Format.Points((int)Math.Min(int.MaxValue, total)) + " samples" +
                (fs > 0 ? " @ " + Format.Points((int)Math.Min(int.MaxValue, fs)) + " S/s" : "") +
                " - framed cleanly on chart.");
        }

        private void StopPlay()
        {
            _playTimer.Stop();
            _playClock.Stop();
            _playing = false;
            // R666 (SL-13): stop the producer FIRST, then account for what
            // it had built and nobody drew. Generated == drawn + discarded
            // + queued, and the operator is told all four.
            string pumpAccount = null;
            if (_playPump != null)
            {
                _playPump.Stop();
                pumpAccount = _playPump.Accounting();
                // R666 (SL-13): the pump counts SAMPLES because it owns no
                // clock -- this window owns the rate, so converting the
                // accounting into TIME belongs here. "5,504 samples of
                // pacing debt" means nothing at a bench; "28.7 ms of stream
                // time that never reached the chart" is the fact the
                // operator needs in order to distrust the time axis.
                double stopFs = _playPair != null
                    ? _playPair.SampleRateHz
                    : (_playSource != null ? _playSource.SampleRateHz : _retainedPlayRateHz);
                long slipSamples = _playPump.PacingDebtSamples + _playPump.UnderrunSamples;
                if (stopFs > 0.0)
                {
                    pumpAccount += " \u00b7 " + (_playPump.Drained / stopFs).ToString("0.000",
                            CultureInfo.InvariantCulture)
                        + " s of signal actually drawn";
                    if (slipSamples > 0L)
                    {
                        pumpAccount += ", and the time base SLIPPED by "
                            + (1000.0 * slipSamples / stopFs).ToString("0.0",
                                CultureInfo.InvariantCulture)
                            + " ms ("
                            + _playPump.PacingDebtSamples.ToString("N0", CultureInfo.InvariantCulture)
                            + " abandoned by the tick clamp + "
                            + _playPump.UnderrunSamples.ToString("N0", CultureInfo.InvariantCulture)
                            + " the generator never produced in time) \u2014 the x axis is"
                            + " that much shorter than the wall clock";
                    }
                    else if (_playPump.ProducerStalls > 0L)
                    {
                        // Stalls alone are the HEALTHY direction: the
                        // generator kept ahead and parked on a full ring.
                        pumpAccount += ", no slip \u2014 the generator stayed ahead of"
                            + " the draw the whole time";
                    }
                    else
                    {
                        pumpAccount += ", no slip";
                    }
                }
                StopPlayPump();
            }
            _timedActive = false;
            _timedRemaining = 0;
            _timedChunkTarget = 0;
            _playSource = null;
            _playPair = null;
            if (TimedPlayButton != null)
            {
                TimedPlayButton.Content = "Play for";
                TimedPlayButton.IsEnabled = true;
            }
            // R220: the rack's LEDs/status are the DIGITAL section's — its
            // own Stop (StopRackPlay) resets them, not the analog stop.

            // SL-2: stop the audition and account for it honestly (the
            // underrun/overrun counters are facts, not decorations)
            if (_speakerEngine != null)
            {
                long played = _speakerEngine.FramesPlayed;
                long underruns = _speakerEngine.Underruns;
                long overruns = _speakerEngine.Overruns;
                long submitted = _speaker != null ? _speaker.BuffersSubmitted : 0;
                int writeResult = _speaker != null ? _speaker.LastWriteResult : 0;
                if (_speaker != null) _speaker.Dispose();
                _speaker = null;
                _speakerEngine = null;
                if (SpeakerStatus != null)
                {
                    SpeakerStatus.Text = "speaker stopped - " +
                        Format.Points((int)Math.Min(int.MaxValue, played)) +
                        " frames played" +
                        (underruns > 0 ? " · " + underruns + " underruns" : "") +
                        (overruns > 0 ? " · " + overruns + " overruns" : "") +
                        (writeResult != 0
                            ? " · DEVICE WRITE ERROR (winmm result " + writeResult + ")"
                            : " · " + submitted + " buffers accepted by the device") + ".";
                }
            }
            PlayButton.Content = "\u25b6 Play";
            LoadPlayButton.Content = "Play as AWG";
            PreviewChart.EndStream();
            if (pumpAccount != null)
            {
                // Every sample the generator built is accounted for here:
                // drawn, still queued, or discarded at stop -- plus the
                // underruns and the pacing debt the clamp abandoned.
                UpdateStatus("play stopped \u00b7 " + pumpAccount + ".");
            }
            if (_retainedPlayA.Count > 0 && _previewShows == null)
            {
                _previewShows = "played";
            }
        }

        private void OnClearChart(object sender, RoutedEventArgs e)
        {
            StopPlay();
            _retainedPlayA.Clear();
            _retainedPlayB.Clear();
            PreviewChart.ClearAll();
            PreviewChart.ClearMarkers();
            XyChart.ClearAll();
            // R220: the digital lanes are the DIGITAL section's — its own
            // Clear button (OnRackClear) clears them.
            ShowChannelLegend(false, false, false);
            _previewShows = null;
            PreviewStatus.Text = "";
            UpdateStatus("cleared");
        }

        // ==================================================================
        // Record
        // ==================================================================
        private void OnRecord(object sender, RoutedEventArgs e)
        {
            string error;
            SignalRecipe recipe = BuildRecipe(out error);
            if (error == null) error = recipe.Validate();
            if (error != null)
            {
                MessageBox.Show(this, error, "Signal invalid", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            double duration = Parse(DurationBox.Text, 0, ref error, "duration");
            if (error != null || duration <= 0 || duration > 3600)
            {
                MessageBox.Show(this, "Duration must be between 0 and 3600 seconds.", "Duration",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            StopPlay();
            _previewShows = null;
            PreviewChart.ClearMarkers();
            _annotations = new CaptureAnnotations();
            _annotationsTarget = "recorded";
            RefreshAnnUi();
            RecordButton.IsEnabled = false;
            SaveButton.IsEnabled = false;
            RecordStatus.Text = "Recording…";

            // R131e: a shaved relative epsilon so float noise never
            // manufactures an extra sample (1.1 s x 100 Hz must be 110,
            // not Ceiling(110.00000000000001) = 111).
            long sampleCount = (long)Math.Ceiling(
                duration * recipe.SampleRateHz * (1.0 - 1e-9));
            // Hard ceiling: 200 M samples (1.6 GB) — beyond this refuse politely.
            if (sampleCount > 200L * 1000 * 1000)
            {
                MessageBox.Show(this, "Recording too large: " + sampleCount + " samples. Reduce duration or sample rate.",
                    "Recording", MessageBoxButton.OK, MessageBoxImage.Warning);
                RecordButton.IsEnabled = true;
                RecordStatus.Text = "";
                return;
            }

            // Stage 3.9: one capture recording at a time (workbench arbitration).
            string recordOwner;
            if (!Workbench.Current.TryClaim(WorkbenchResources.CaptureRecording,
                WorkbenchInstruments.SignalLab, out recordOwner))
            {
                MessageBox.Show(this,
                    "Another capture recording is already running ("
                    + (WorkbenchInstruments.LabelOf(recordOwner) ?? recordOwner)
                    + ") — stop it first.", "Recording",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                RecordButton.IsEnabled = true;
                RecordStatus.Text = "";
                return;
            }
            Workbench.Current.SetBusy(WorkbenchInstruments.SignalLab, true, "recording");

            int recordViewMode = SelectedChartViewIndex();
            SignalLabMathOp recordMathOp = SelectedMathOp();
            // R719 (F-68): the capture's provenance must describe the samples
            // it carries, not channel A by default. Recording view 1 stored
            // channel B's data under A's Describe()/ToDict(); recording the
            // math view stored A*B under "kind = Tones".
            string recordWhat = recordViewMode == 1 && recipe.ChannelB != null ? "CH2"
                : (recordViewMode == 2 && recipe.ChannelB != null)
                    ? ("Math(" + MathOpShortName(recordMathOp) + ")")
                : "CH1";
            Dictionary<string, object> recordMeta = recipe.ToDict();
            if (recordMeta != null)
            {
                recordMeta["recorded_view"] = recordViewMode;
                recordMeta["recorded_source"] = recordWhat;
                if (recordViewMode == 2) recordMeta["recorded_math_op"] = recordMathOp.ToString();
            }
            var buffer = new CaptureBuffer((int)Math.Min(int.MaxValue, sampleCount),
                CaptureOverflowPolicy.StopWhenFull,
                recipe.SampleRateHz,
                recipe.Describe() + " · recorded " + recordWhat,
                recordMeta);
            _recordBuffer = buffer;
            _recordedRecipe = recipe;

            Task.Run(delegate
            {
                long recorded = 0;
                try
                {
                    ISampleSource source;
                    // R719 (F-67): follow the SELECTED VIEW. The old rule let
                    // the ChannelBSum DISPLAY switch override an explicit
                    // "Signal 2", so a user who picked view 1 recorded the
                    // sum. The sum is recorded only when the view IS the math
                    // view (2) or the "all three" view with the sum shown.
                    bool recordSum = recipe.ChannelB != null
                        && (recordViewMode == 2 || (recordViewMode >= 3 && recipe.ChannelBSumEnabled));
                    if (recordSum)
                    {
                        source = SignalFactory.CreatePair(recipe).MathView(recordMathOp);
                    }
                    else if (recipe.ChannelB != null && recordViewMode == 1)
                    {
                        source = SignalFactory.Create(recipe.ChannelB);
                    }
                    else
                    {
                        source = SignalFactory.Create(recipe);
                    }
                    recorded = CaptureRecorder.Record(source, sampleCount, buffer,
                        delegate (long done)
                        {
                            Dispatcher.BeginInvoke(new Action(delegate
                            {
                                RecordStatus.Text = "Recording… " + Format.Points((int)Math.Min(int.MaxValue, done)) +
                                                    " / " + Format.Points((int)Math.Min(int.MaxValue, sampleCount)) + " samples";
                            }));
                        }, null);
                }
                catch (Exception ex)
                {
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        Workbench.Current.Release(WorkbenchResources.CaptureRecording,
                            WorkbenchInstruments.SignalLab);
                        Workbench.Current.SetBusy(WorkbenchInstruments.SignalLab, false, null);
                        RecordStatus.Text = "Recording failed: " + ex.Message;
                        RecordButton.IsEnabled = true;
                    }));
                    return;
                }

                long finalRecorded = recorded;
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    Workbench.Current.Release(WorkbenchResources.CaptureRecording,
                        WorkbenchInstruments.SignalLab);
                    Workbench.Current.SetBusy(WorkbenchInstruments.SignalLab, false, null);
                    CaptureSnapshot snap = buffer.Snapshot();
                    _recordedSnapshot = snap;
                    RecordStatus.Text = "Recorded " + Format.Points((int)Math.Min(int.MaxValue, snap.TotalAppended)) +
                                        " samples (" + (snap.TotalAppended / recipe.SampleRateHz).ToString("0.###") + " s)" +
                                        (snap.DroppedCount > 0 ? " · dropped " + snap.DroppedCount : "");
                    RecordButton.IsEnabled = true;
                    SaveButton.IsEnabled = snap.Samples.Length > 0;
                    UpdateStatus("recorded: " + snap.Samples.Length + " retained samples");

                    // R37: show the fresh capture immediately — annotations
                    // become visible as they are added, instead of only
                    // after save + reopen.
                    if (snap.Samples.Length > 0)
                    {
                        _previewShows = "recorded";
                        PreviewChart.SetLineData(0, snap.Samples, recipe.SampleRateHz,
                            _profile.ScopeMaxPointsPerRender);
                        ShowChannelLegend(true, false, false);
                        RefreshAnnMarkers();
                        PreviewStatus.Text = "recorded capture (annotations draw on it)";
                    }
                }));
            });
        }

        private void OnSaveCapture(object sender, RoutedEventArgs e)
        {
            if (_recordedSnapshot == null || _recordedRecipe == null) return;

            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save capture",
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*",
                FileName = "signal.enfcap"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                var data = new CaptureData
                {
                    SampleRateHz = _recordedRecipe.SampleRateHz,
                    Samples = _recordedSnapshot.Samples,
                    CreatedUtc = DateTime.UtcNow,
                    SourceType = "recipe/" + _recordedRecipe.Kind.ConfigValue(),
                    SourceParams = _recordedRecipe.ToDict(),
                    // Annotations travel with their own capture only — a set
                    // built on a different (loaded) capture never leaks in.
                    Annotations = _annotationsTarget == "recorded" ? _annotations : null
                };
                CaptureFile.Save(dialog.FileName, data);
                RecordStatus.Text = "Saved " + dialog.FileName;
                Log.Info("SignalLab: saved capture " + dialog.FileName + " (" + data.Samples.Length + " samples)");
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Save failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        // ==================================================================
        // Capture file
        // ==================================================================
        private void OnBrowseScopeSession(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog { Filter = "Native scope session (*.enflog)|*.enflog" };
            if (dialog.ShowDialog(this) != true) return;
            new ScopeSessionBrowserWindow(dialog.FileName, _profile) { Owner = this }.Show();
        }

        private void OnOpenCapture(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open capture",
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                _loadedCapture = CaptureFile.Load(dialog.FileName);
                _annotations = _loadedCapture.Annotations ?? new CaptureAnnotations();
                _annotationsTarget = "loaded";
                RefreshAnnUi();
                LoadedInfo.Text = dialog.FileName + "\n" +
                                  _loadedCapture.Samples.Length + " samples @ " +
                                  _loadedCapture.SampleRateHz.ToString("0.##") + " Hz · " +
                                  (_loadedCapture.Samples.Length / _loadedCapture.SampleRateHz).ToString("0.###") + " s · " +
                                  "source: " + (string.IsNullOrEmpty(_loadedCapture.SourceType) ? "unknown" : _loadedCapture.SourceType) + " · " +
                                  (_loadedCapture.CreatedUtc == default(DateTime) ? "date unknown" : _loadedCapture.CreatedUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss"));
                LoadPlayButton.IsEnabled = LoadPreviewButton.IsEnabled = true;
                LoadToEditorButton.IsEnabled = true;
                Log.Info("SignalLab: loaded capture " + dialog.FileName);
            }
            catch (Exception ex)
            {
                _loadedCapture = null;
                LoadPlayButton.IsEnabled = LoadPreviewButton.IsEnabled = false;
                LoadedInfo.Text = "";
                MessageBox.Show(this, ex.Message, "Cannot open capture", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        /// <summary>R166 (G11): the one-click replay — a loaded capture
        /// becomes the AWG output. A recipe capture restores THE recipe
        /// (exact, parametric); anything else plays its samples as the
        /// table. The play path is the standard one (streaming, the rate
        /// ladder, Stop) — only the source differs.</summary>
        private void OnPlayLoadedCapture(object sender, RoutedEventArgs e)
        {
            if (_loadedCapture == null) return;
            if (_playing)
            {
                StopPlay();
                return;
            }
            try
            {
                bool parametric;
                SignalRecipe recipe = CaptureToRecipe.FromCapture(_loadedCapture, out parametric);
                string error = recipe.Validate();
                if (error != null)
                {
                    MessageBox.Show(this, error, "Capture cannot replay", MessageBoxButton.OK, MessageBoxImage.Warning);
                    return;
                }
                _playSource = SignalFactory.Create(recipe);
                _playPair = null;
                _previewShows = "loaded";
                PreviewChart.ClearMarkers();
                PreviewChart.BeginStream(Math.Max(10000, _profile.ScopeMaxPointsPerRender));
                StartPlayPump();   // R666 (SL-13): generation off the UI thread.
                _playTimer.Start();
                _playing = true;
                PlayButton.Content = "Stop";
                LoadPlayButton.Content = "Stop";
                UpdateStatus("playing the capture " + (parametric
                    ? "parametrically (the original recipe restored)"
                    : "as the AWG table (" + Format.Points((int)Math.Min(int.MaxValue, _loadedCapture.Samples.Length)) + " samples)"));
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Capture cannot replay", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnShowLoaded(object sender, RoutedEventArgs e)
        {
            if (_loadedCapture == null) return;
            StopPlay();
            _previewShows = "loaded";
            PreviewChart.SetLineData(0, _loadedCapture.Samples, _loadedCapture.SampleRateHz,
                _profile.ScopeMaxPointsPerRender);
            ShowChannelLegend(true, false, false);
            RefreshAnnMarkers();
            PreviewStatus.Text = "capture: " + _loadedCapture.SourceType;
            UpdateStatus("showing " + Format.Points((int)Math.Min(int.MaxValue, _loadedCapture.Samples.Length)) +
                         " loaded samples (display-decimated to " +
                         Format.Points(_profile.ScopeMaxPointsPerRender) + ")");
        }

        // ==================================================================
        // Capture annotations (stage 3.8): points + regions on the current
        // capture, drawn as chart markers, persisted in the .enfcap header.
        // ==================================================================
        private double AnnDurationSeconds()
        {
            if (_annotationsTarget == "loaded" && _loadedCapture != null)
            {
                return _loadedCapture.Samples.Length / _loadedCapture.SampleRateHz;
            }
            if (_annotationsTarget == "recorded" && _recordedSnapshot != null && _recordedRecipe != null)
            {
                return _recordedSnapshot.Samples.Length / _recordedRecipe.SampleRateHz;
            }
            return -1;
        }

        private void OnAddPointAnn(object sender, RoutedEventArgs e)
        {
            double duration = AnnDurationSeconds();
            if (duration < 0)
            {
                AnnHint.Text = "Record or open a capture first — annotations belong to a capture.";
                return;
            }
            double t;
            if (!double.TryParse((AnnPointBox.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out t))
            {
                AnnHint.Text = "Point time must be a number (seconds).";
                return;
            }
            string label = (AnnLabelBox.Text ?? "").Trim();
            if (label.Length == 0)
            {
                AnnHint.Text = "Annotations need a label.";
                return;
            }

            var candidate = CloneAnnotations();
            candidate.AddPoint(t, label);
            string error = candidate.Validate(duration);
            if (error != null)
            {
                AnnHint.Text = error;
                return;
            }
            _annotations = candidate;
            AnnLabelBox.Text = "";
            RefreshAnnUi();
        }

        private void OnAddRegionAnn(object sender, RoutedEventArgs e)
        {
            double duration = AnnDurationSeconds();
            if (duration < 0)
            {
                AnnHint.Text = "Record or open a capture first — annotations belong to a capture.";
                return;
            }
            double start, end;
            if (!double.TryParse((AnnStartBox.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out start)
                || !double.TryParse((AnnEndBox.Text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out end))
            {
                AnnHint.Text = "Region start/end must be numbers (seconds).";
                return;
            }
            string label = (AnnLabelBox.Text ?? "").Trim();
            if (label.Length == 0)
            {
                AnnHint.Text = "Annotations need a label.";
                return;
            }

            var candidate = CloneAnnotations();
            candidate.AddRegion(start, end, label);
            string error = candidate.Validate(duration);
            if (error != null)
            {
                AnnHint.Text = error;
                return;
            }
            _annotations = candidate;
            AnnLabelBox.Text = "";
            RefreshAnnUi();
        }

        private void OnRemoveAnn(object sender, RoutedEventArgs e)
        {
            int index = AnnList.SelectedIndex;
            if (index < 0 || index >= _annDisplay.Count) return;
            if (index < _annotations.Points.Count)
            {
                _annotations.Points.RemoveAt(index);
            }
            else
            {
                _annotations.Regions.RemoveAt(index - _annotations.Points.Count);
            }
            RefreshAnnUi();
        }

        private void OnClearAnn(object sender, RoutedEventArgs e)
        {
            _annotations = new CaptureAnnotations();
            RefreshAnnUi();
        }

        private CaptureAnnotations CloneAnnotations()
        {
            var clone = new CaptureAnnotations();
            clone.Points.AddRange(_annotations.Points);
            clone.Regions.AddRange(_annotations.Regions);
            return clone;
        }

        /// <summary>Rebuild the annotation list + markers to match the model.</summary>
        private void RefreshAnnUi()
        {
            _annDisplay.Clear();
            foreach (CaptureAnnotation point in _annotations.Points)
            {
                _annDisplay.Add("Point  " + point.TimeSeconds.ToString("0.####", CultureInfo.InvariantCulture)
                    + " s — " + point.Label);
            }
            foreach (CaptureRegion region in _annotations.Regions)
            {
                _annDisplay.Add("Region " + region.StartSeconds.ToString("0.####", CultureInfo.InvariantCulture)
                    + "–" + region.EndSeconds.ToString("0.####", CultureInfo.InvariantCulture)
                    + " s — " + region.Label);
            }
            AnnList.ItemsSource = null;
            AnnList.ItemsSource = _annDisplay.ToArray();
            AnnHint.Text = _annotationsTarget == null
                ? "record or open a capture first — annotations belong to a capture"
                : _annotations.Count + " annotation" + (_annotations.Count == 1 ? "" : "s")
                  + " on the " + (_annotationsTarget == "loaded" ? "loaded" : "recorded") + " capture"
                  + (_annotations.Count > 0 ? " — saved with Save .enfcap…" : "");
            RefreshAnnMarkers();
        }

        /// <summary>Draw markers only when the chart is showing THIS capture.</summary>
        private void RefreshAnnMarkers()
        {
            if (_previewShows == null || _previewShows != _annotationsTarget)
            {
                return;
            }
            PreviewChart.ClearMarkers();
            if (_annotations.Points.Count > 0)
            {
                var times = new double[_annotations.Points.Count];
                var labels = new string[_annotations.Points.Count];
                for (int i = 0; i < times.Length; i++)
                {
                    times[i] = _annotations.Points[i].TimeSeconds;
                    labels[i] = _annotations.Points[i].Label;
                }
                PreviewChart.SetPointMarkers(times, labels);
            }
            if (_annotations.Regions.Count > 0)
            {
                var starts = new double[_annotations.Regions.Count];
                var ends = new double[_annotations.Regions.Count];
                var labels = new string[_annotations.Regions.Count];
                for (int i = 0; i < starts.Length; i++)
                {
                    starts[i] = _annotations.Regions[i].StartSeconds;
                    ends[i] = _annotations.Regions[i].EndSeconds;
                    labels[i] = _annotations.Regions[i].Label;
                }
                PreviewChart.SetRegionMarkers(starts, ends, labels);
            }
        }

        // ==================================================================
        // Editor events
        // ==================================================================
        private void OnKindChanged(object sender, SelectionChangedEventArgs e)
        {
            if (TonesPanel == null) return; // during InitializeComponent
            SignalRecipeKind kind = SelectedKind();
            TonesPanel.Visibility = kind == SignalRecipeKind.Tones ? Visibility.Visible : Visibility.Collapsed;
            SweepPanel.Visibility = kind == SignalRecipeKind.Sweep ? Visibility.Visible : Visibility.Collapsed;
            ArbPanel.Visibility = kind == SignalRecipeKind.Arbitrary ? Visibility.Visible : Visibility.Collapsed;
            // R157: the whole modulation family shares the panel; each kind
            // shows only the rows it uses (honest UI - no dead fields).
            bool modFamily = kind == SignalRecipeKind.Am || kind == SignalRecipeKind.Fm
                || kind == SignalRecipeKind.Pm || kind == SignalRecipeKind.Fsk
                || kind == SignalRecipeKind.Bpsk || kind == SignalRecipeKind.Ask
                || kind == SignalRecipeKind.Sum
                || kind == SignalRecipeKind.DsbSc || kind == SignalRecipeKind.MultiFsk
                || kind == SignalRecipeKind.Qpsk;
            ModPanel.Visibility = modFamily ? Visibility.Visible : Visibility.Collapsed;
            UpdateModRowVisibility(kind);
            IqPanel.Visibility = kind == SignalRecipeKind.Iq ? Visibility.Visible : Visibility.Collapsed;
            UpdateSweepModeRows();
            PwmPanel.Visibility = kind == SignalRecipeKind.Pwm ? Visibility.Visible : Visibility.Collapsed;
            SeqPanel.Visibility = kind == SignalRecipeKind.Sequence ? Visibility.Visible : Visibility.Collapsed;
            BurstPanel.Visibility = kind == SignalRecipeKind.Burst ? Visibility.Visible : Visibility.Collapsed;
            PulsePanel.Visibility = kind == SignalRecipeKind.Pulse ? Visibility.Visible : Visibility.Collapsed;
            LibraryPanel.Visibility = kind == SignalRecipeKind.Library ? Visibility.Visible : Visibility.Collapsed;
            PrbsPanel.Visibility = kind == SignalRecipeKind.Prbs ? Visibility.Visible : Visibility.Collapsed;
            NoisePanel.Visibility = kind == SignalRecipeKind.NoiseBand ? Visibility.Visible : Visibility.Collapsed;
            HarmonicPanel.Visibility = kind == SignalRecipeKind.Harmonic ? Visibility.Visible : Visibility.Collapsed;
            int mappedAddIdx = LayerPickerIndexFromKind(kind);
            if (AddLayerKindCombo != null && mappedAddIdx >= 0 && AddLayerKindCombo.SelectedIndex != mappedAddIdx)
            {
                AddLayerKindCombo.SelectedIndex = mappedAddIdx;
            }
            UpdateValidation();
            RefreshLayerStackUi();
        }

        /// <summary>R157: per-kind row visibility in the shared modulation
        /// panel - only the fields the selected kind actually uses.</summary>
        private void UpdateModRowVisibility(SignalRecipeKind kind)
        {
            if (DepthRow == null) return; // during InitializeComponent
            bool amOrAsk = kind == SignalRecipeKind.Am || kind == SignalRecipeKind.Ask;
            DepthRow.Visibility = amOrAsk ? Visibility.Visible : Visibility.Collapsed;
            DeviationRow.Visibility = kind == SignalRecipeKind.Fm ? Visibility.Visible : Visibility.Collapsed;
            MarkRow.Visibility = kind == SignalRecipeKind.Fsk ? Visibility.Visible : Visibility.Collapsed;
            FskTonesRow.Visibility = kind == SignalRecipeKind.MultiFsk ? Visibility.Visible : Visibility.Collapsed;
            PhaseDevRow.Visibility = kind == SignalRecipeKind.Pm ? Visibility.Visible : Visibility.Collapsed;
            SumWeightRow.Visibility = kind == SignalRecipeKind.Sum ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>R157: the sweep panel switches between start/end/period
        /// (chirp) and the frequency list + dwell (list sweep).</summary>
        private void UpdateSweepModeRows()
        {
            if (SweepListRow == null) return; // during InitializeComponent
            // R220 (SL-4): 0/1/2/3 = Linear/Exponential/Step/List; the
            // target combo picks the frequency, the amplitude, or both.
            bool list = SweepModeCombo.SelectedIndex == 3;
            bool step = SweepModeCombo.SelectedIndex == 2;
            bool amplOnly = SweepTargetCombo != null && SweepTargetCombo.SelectedIndex == 1;
            bool ampl = SweepTargetCombo != null && SweepTargetCombo.SelectedIndex != 0;
            SweepListRow.Visibility = list ? Visibility.Visible : Visibility.Collapsed;
            SweepStartRow.Visibility = list ? Visibility.Collapsed : Visibility.Visible;
            SweepEndRow.Visibility = (list || amplOnly) ? Visibility.Collapsed : Visibility.Visible;
            SweepPeriodRow.Visibility = (list || step) ? Visibility.Collapsed : Visibility.Visible;
            SweepTargetRow.Visibility = list ? Visibility.Collapsed : Visibility.Visible;
            SweepAmplRow.Visibility = (list || !ampl) ? Visibility.Collapsed : Visibility.Visible;
            SweepStepRow.Visibility = step ? Visibility.Visible : Visibility.Collapsed;
            SweepDwellRow.Visibility = (list || step) ? Visibility.Visible : Visibility.Collapsed;
            if (SweepStartLabel != null)
            {
                SweepStartLabel.Content = amplOnly ? "Carrier (Hz)" : "Start (Hz)";
            }
        }

        private void OnChannelBOptionChanged(object sender, RoutedEventArgs e)
        {
            if (ValidationText == null) return;   // during InitializeComponent
            if (ChanBEnable.IsChecked != true && _editingB) SetEditingChannel(false);
            if (_playing && ChanBSumCheck != null)
            {
                _playPairSum = ChanBSumCheck.IsChecked == true;
            }
            UpdateEditingSelector();
            UpdateValidation();
            if (_suppressAutoPreview) return;
            if (!_playing && _previewShows == "played" && _retainedPlayA.Count > 0)
            {
                RenderRetainedPlayedFrame();
            }
            else if (!_playing && _previewShows == "recipe")
            {
                OnPreview(this, new RoutedEventArgs());
            }
        }

        private void OnToggleChanBPower(object sender, RoutedEventArgs e)
        {
            if (ChanBEnable == null) return;
            bool next = ChanBEnable.IsChecked != true;
            ChanBEnable.IsChecked = next;
            if (!next && _editingB)
            {
                SetEditingChannel(false);
            }
            UpdateEditingSelector();
        }

        /// <summary>R219 (the Keysight copy-model, upgraded to full
        /// parity): copy the WHOLE channel-A definition into B — any
        /// kind, every option — as a deep copy. Editing B afterwards
        /// starts from that copy; B never aliases A's object.</summary>
        private void OnCopyCh1ToCh2(object sender, RoutedEventArgs e)
        {
            string error;
            SignalRecipe current = BuildPanelsRecipe(out error);
            if (error != null || current == null)
            {
                UpdateStatus("copy: fix the definition first (" + error + ")");
                return;
            }
            if (_editingB) CommitPanelsIntoChannel(true, current);
            else CommitPanelsIntoChannel(false, current);
            SignalRecipe source = _recipeA;
            if (source == null)
            {
                UpdateStatus("copy: channel A has no definition yet");
                return;
            }
            _editingLayerIndexB = -1;
            _recipeB = CloneRecipe(source);
            ChanBEnable.IsChecked = true;
            if (_editingB) LoadChannelIntoFields(_recipeB);
            UpdateEditingSelector();
            RefreshLayerStackUi();
            UpdateStatus("copied channel A's full definition to channel B (kind: " + _recipeB.Kind + ")");
        }

        /// <summary>R219: which channel the definition editor below is
        /// editing. Switching stashes the current panels (tolerantly — a
        /// half-edited definition must survive the switch, the pair is
        /// only validated on play/record) and loads the other side.</summary>
        private void SetEditingChannel(bool b)
        {
            if (b && ChanBEnable.IsChecked != true)
            {
                UpdateStatus("enable Channel B first — then CH B becomes editable");
                return;
            }
            if (b == _editingB) { UpdateEditingSelector(); RefreshLayerStackUi(); return; }
            string error;
            SignalRecipe panels = BuildPanelsRecipe(out error);
            if (panels == null)
            {
                UpdateStatus("switch: fix the current definition first (" + error + ")");
                return;
            }
            CommitPanelsIntoChannel(_editingB, panels);
            _editingB = b;
            SignalRecipe targetRoot = b ? _recipeB : _recipeA;
            int targetIdx = b ? _editingLayerIndexB : _editingLayerIndexA;
            SignalRecipe toLoad = (targetIdx >= 0 && targetRoot != null && targetRoot.Layers != null && targetIdx < targetRoot.Layers.Count)
                ? targetRoot.Layers[targetIdx].Recipe
                : targetRoot;
            LoadChannelIntoFields(toLoad);
            UpdateEditingSelector();
            RefreshLayerStackUi();
            UpdateValidation();
        }

        private void OnEditChA(object sender, RoutedEventArgs e) { SetEditingChannel(false); }
        private void OnEditChB(object sender, RoutedEventArgs e)
        {
            // R180: clicking CH2 · Signal 2 in the top Switchboard automatically
            // activates Channel 2 if it was inactive so the user never hunts for a checkbox.
            if (ChanBEnable != null && ChanBEnable.IsChecked != true)
            {
                ChanBEnable.IsChecked = true;
            }
            SetEditingChannel(true);
        }

        /// <summary>R181: symmetrical channel-coded Studio Switchboard styling —
        /// CH1 carries warm amber accent, CH2 carries electric cyan accent, and CH2
        /// Output badge reflects live synthesis power state.</summary>
        private void UpdateEditingSelector()
        {
            if (EditChAButton == null) return;   // during InitializeComponent
            bool ch2Active = ChanBEnable != null && ChanBEnable.IsChecked == true;
            EditingSelectorPanel.Visibility = Visibility.Visible;
            if (!ch2Active && _editingB) _editingB = false;

            bool editA = !_editingB;
            bool editB = ch2Active && _editingB;

            EditChAButton.Content = (editA ? "\u25cf " : "\u25cb ") + "CH1 \u00b7 Signal 1";
            EditChAButton.Background = new SolidColorBrush(editA
                ? Color.FromRgb(0x33, 0x24, 0x16)
                : Color.FromRgb(0x1C, 0x1F, 0x28));
            EditChAButton.BorderBrush = new SolidColorBrush(editA
                ? Color.FromRgb(0xFF, 0x8A, 0x1F)
                : Color.FromRgb(0x32, 0x37, 0x46));
            EditChAButton.Foreground = new SolidColorBrush(editA
                ? Color.FromRgb(0xFF, 0xB8, 0x6C)
                : Color.FromRgb(0x9B, 0xA3, 0xB4));

            EditChBButton.Content = (editB ? "\u25cf " : "\u25cb ") + "CH2 \u00b7 Signal 2";
            EditChBButton.Background = new SolidColorBrush(editB
                ? Color.FromRgb(0x14, 0x29, 0x32)
                : Color.FromRgb(0x1C, 0x1F, 0x28));
            EditChBButton.BorderBrush = new SolidColorBrush(editB
                ? Color.FromRgb(0x00, 0xC8, 0xD8)
                : (ch2Active ? Color.FromRgb(0x28, 0x62, 0x70) : Color.FromRgb(0x32, 0x37, 0x46)));
            EditChBButton.Foreground = new SolidColorBrush(editB
                ? Color.FromRgb(0x66, 0xEA, 0xF5)
                : (ch2Active ? Color.FromRgb(0xC2, 0xDC, 0xE6) : Color.FromRgb(0x8E, 0x96, 0xA8)));

            if (ChanBPowerButton != null)
            {
                ChanBPowerButton.Content = ch2Active ? "\u25cf CH2 Output: ON" : "\u25cb CH2 Output: OFF";
                ChanBPowerButton.Background = new SolidColorBrush(ch2Active
                    ? Color.FromRgb(0x18, 0x2B, 0x20)
                    : Color.FromRgb(0x1C, 0x1F, 0x28));
                ChanBPowerButton.BorderBrush = new SolidColorBrush(ch2Active
                    ? Color.FromRgb(0x52, 0xB7, 0x65)
                    : Color.FromRgb(0x32, 0x37, 0x46));
                ChanBPowerButton.Foreground = new SolidColorBrush(ch2Active
                    ? Color.FromRgb(0x8C, 0xE9, 0x9A)
                    : Color.FromRgb(0x9B, 0xA3, 0xB4));
            }
            if (ChanBStatusPillText != null)
            {
                ChanBStatusPillText.Text = ch2Active
                    ? (_editingB
                        ? "CH2 ACTIVE \u00b7 Currently editing CH2 (Signal 2)"
                        : "CH2 ACTIVE \u00b7 Currently editing CH1 (switch CH1/CH2 at top)")
                    : "CH2 status: Inactive (click CH2 \u00b7 Signal 2 or CH2 Output at top to activate)";
            }
        }

        /// <summary>R219: the segmented paint — the ACTIVE side carries
        /// the theme accent, the idle side stays a surface button. Used
        /// by the YT/XY view pair and the A/B editor selector.</summary>
        private static void PaintSegment(System.Windows.Controls.Button button, bool active)
        {
            button.Background = (System.Windows.Media.Brush)button.FindResource(
                active ? "Brush.Accent" : "Brush.Surface");
            button.Foreground = (System.Windows.Media.Brush)button.FindResource(
                active ? "Brush.AccentText" : "Brush.Text");
        }

        private void OnNoiseRmsModeChanged(object sender, RoutedEventArgs e)
        {
            if (ValidationText != null) UpdateValidation(); // also safe during InitializeComponent
        }

        private void OnParameterTextChanged(object sender, TextChangedEventArgs e)
        {
            if (ValidationText == null) return; // during InitializeComponent
            UpdateValidation();
            UpdateOutputLevelText();   // R222 (SL-8): the honest level readout
            if (ArbCountText != null) UpdateArbCount();
        }

        private void OnParameterSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ValidationText == null) return; // during InitializeComponent
            UpdateSweepModeRows();
            UpdateValidation();
        }

        private void UpdateArbCount()
        {
            if (ArbCountText == null) return;
            string parseError = null;
            double[] table = ParseTable(ArbTableBox == null ? "" : ArbTableBox.Text,
                ref parseError, "arbitrary table");
            if (parseError != null)
            {
                ArbCountText.Text = "Invalid table — " + parseError;
                return;
            }
            // R225: the loop-seam law on the OUTPUT table — the wrap step may
            // not exceed the table's own biggest natural step (ρ ≤ 1.05)
            string seam = "";
            if (table.Length >= 2)
            {
                double rho = LoopSeam.SeamRatio(table);
                seam = " · seam ρ=" + (double.IsInfinity(rho) ? "∞"
                        : rho.ToString("0.###", CultureInfo.InvariantCulture))
                    + (LoopSeam.IsSeamless(table) ? " ✓" : " ✗");
            }
            ArbCountText.Text = table.Length + " samples in table" + seam;
        }

        private void OnAddTone(object sender, RoutedEventArgs e)
        {
            _tones.Add(new ToneRow());
            UpdateValidation();
        }

        private void OnRemoveTone(object sender, RoutedEventArgs e)
        {
            var row = (sender as FrameworkElement).DataContext as ToneRow;
            if (row != null && _tones.Count > 0)
            {
                _tones.Remove(row);
                UpdateValidation();
            }
        }

        // ==================================================================
        // misc
        // ==================================================================
        private void UpdateStatus(string text)
        {
            StatusLine.Text = text;
        }

        private void OnWindowClosed(object sender, EventArgs e)
        {
            Enf.OcsFFT.App.Services.BoardSession.CalibrationChanged -= OnLabBoardCalibrationChanged;
            StopPlay();
        }
        // ------------------------------------------------------------------
        // R71 / R179: Editor-panel dock system + Right Output/Capture Dock toggle
        // ------------------------------------------------------------------
        private enum EditorDockSide { Left, Right, Top, Bottom }

        private EditorDockSide _editorDock = EditorDockSide.Left;
        private GridLength _editorPanelSize = new GridLength(356);
        private GridLength _rightDockSize = new GridLength(328);

        private void OnToggleEditorPanel(object sender, RoutedEventArgs e)
        {
            if (EditorPanel == null) return;   // during InitializeComponent
            bool open = EditorPanel.Visibility != Visibility.Visible;
            EditorPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            EditorSplitter.Visibility = EditorPanel.Visibility;
            ApplyEditorDock();
            EditorPanelToggle.Content = open ? "\u2715 Signal Editor" : "\u2630 Signal Editor";
        }

        private void OnToggleOutputDock(object sender, RoutedEventArgs e)
        {
            if (OutputDockPanel == null) return;
            bool open = OutputDockPanel.Visibility != Visibility.Visible;
            if (!open && RightStudioCol.ActualWidth > 40)
            {
                _rightDockSize = new GridLength(RightStudioCol.ActualWidth);
            }
            OutputDockPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            OutputDockSplitter.Visibility = OutputDockPanel.Visibility;
            RightStudioSplitCol.Width = open ? GridLength.Auto : new GridLength(0);
            RightStudioCol.Width = open ? _rightDockSize : new GridLength(0);
            OutputDockToggle.Content = open ? "\u2715 Output & Capture" : "\u26a1 Output & Capture";
        }

        private void OnDockEditorLeft(object sender, RoutedEventArgs e) { SetEditorDock(EditorDockSide.Left); }
        private void OnDockEditorRight(object sender, RoutedEventArgs e) { SetEditorDock(EditorDockSide.Right); }
        private void OnDockEditorTop(object sender, RoutedEventArgs e) { SetEditorDock(EditorDockSide.Top); }
        private void OnDockEditorBottom(object sender, RoutedEventArgs e) { SetEditorDock(EditorDockSide.Bottom); }

        private void CaptureEditorPanelSize()
        {
            if (EditorPanel == null || EditorPanel.Visibility != Visibility.Visible) return;
            switch (_editorDock)
            {
                case EditorDockSide.Left:
                    if (DockLeftCol.ActualWidth > 10) _editorPanelSize = new GridLength(DockLeftCol.ActualWidth);
                    break;
                case EditorDockSide.Right:
                    if (DockRightCol.ActualWidth > 10) _editorPanelSize = new GridLength(DockRightCol.ActualWidth);
                    break;
                case EditorDockSide.Top:
                    if (DockTopRow.ActualHeight > 10) _editorPanelSize = new GridLength(DockTopRow.ActualHeight);
                    break;
                case EditorDockSide.Bottom:
                    if (DockBottomRow.ActualHeight > 10) _editorPanelSize = new GridLength(DockBottomRow.ActualHeight);
                    break;
            }
        }

        private void SetEditorDock(EditorDockSide side)
        {
            if (EditorPanel == null) return;
            CaptureEditorPanelSize();
            _editorDock = side;
            ApplyEditorDock();
            EditorDockLeftButton.FontWeight = side == EditorDockSide.Left ? FontWeights.Bold : FontWeights.Normal;
            EditorDockRightButton.FontWeight = side == EditorDockSide.Right ? FontWeights.Bold : FontWeights.Normal;
            EditorDockTopButton.FontWeight = side == EditorDockSide.Top ? FontWeights.Bold : FontWeights.Normal;
            EditorDockBottomButton.FontWeight = side == EditorDockSide.Bottom ? FontWeights.Bold : FontWeights.Normal;
        }

        private void ApplyEditorDock()
        {
            if (EditorPanel == null || EditorSplitter == null) return;
            bool open = EditorPanel.Visibility == Visibility.Visible;
            var zero = new GridLength(0);
            var auto = new GridLength(1, GridUnitType.Auto);
            var size = _editorPanelSize;

            DockLeftCol.Width = zero; DockLeftSplitCol.Width = zero;
            DockRightCol.Width = zero; DockRightSplitCol.Width = zero;
            DockTopRow.Height = zero; DockTopSplitRow.Height = zero;
            DockBottomRow.Height = zero; DockBottomSplitRow.Height = zero;

            bool vertical = _editorDock == EditorDockSide.Left || _editorDock == EditorDockSide.Right;
            EditorSplitter.Width = vertical ? 4 : double.NaN;
            EditorSplitter.Height = vertical ? double.NaN : 4;
            EditorSplitter.HorizontalAlignment = vertical ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            EditorSplitter.VerticalAlignment = vertical ? VerticalAlignment.Stretch : VerticalAlignment.Center;
            EditorSplitter.Margin = vertical ? new Thickness(2, 0, 2, 0) : new Thickness(0, 6, 0, 6);

            switch (_editorDock)
            {
                case EditorDockSide.Left:
                    Grid.SetRow(EditorPanel, 2); Grid.SetColumn(EditorPanel, 0);
                    Grid.SetRow(EditorSplitter, 2); Grid.SetColumn(EditorSplitter, 1);
                    if (open) { DockLeftCol.Width = size; DockLeftSplitCol.Width = auto; }
                    break;
                case EditorDockSide.Right:
                    Grid.SetRow(EditorPanel, 2); Grid.SetColumn(EditorPanel, 4);
                    Grid.SetRow(EditorSplitter, 2); Grid.SetColumn(EditorSplitter, 3);
                    if (open) { DockRightCol.Width = size; DockRightSplitCol.Width = auto; }
                    break;
                case EditorDockSide.Top:
                    Grid.SetRow(EditorPanel, 0); Grid.SetColumn(EditorPanel, 2);
                    Grid.SetRow(EditorSplitter, 1); Grid.SetColumn(EditorSplitter, 2);
                    if (open) { DockTopRow.Height = size; DockTopSplitRow.Height = auto; }
                    break;
                case EditorDockSide.Bottom:
                    Grid.SetRow(EditorPanel, 4); Grid.SetColumn(EditorPanel, 2);
                    Grid.SetRow(EditorSplitter, 3); Grid.SetColumn(EditorSplitter, 2);
                    if (open) { DockBottomRow.Height = size; DockBottomSplitRow.Height = auto; }
                    break;
            }
        }

        // ------------------------------------------------------------------
        // R72: the STANDARD rate ladder preset (identical to the
        // oscilloscope's 13 rungs, 1-2.5-5 per decade, 1 MHz..10 GS/s).
        // The sample-rate box stays free-form (audio and arbitrary rates
        // belong to this lab); the combo just fills it.
        // ------------------------------------------------------------------
        private static readonly double[] RatePresetValues =
        {
            1e6, 2.5e6, 5e6, 1e7, 2.5e7, 5e7, 1e8, 2.5e8, 5e8,
            1e9, 2.5e9, 5e9, 1e10
        };

        private void OnRatePresetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (RatePresetCombo == null || SampleRateBox == null) return;   // during InitializeComponent
            int index = RatePresetCombo.SelectedIndex - 1;   // item 0 is the "preset…" header
            if (index < 0 || index >= RatePresetValues.Length) return;
            SampleRateBox.Text = RatePresetValues[index].ToString("0.#", CultureInfo.InvariantCulture);
            // Drop the selection back so the same rung can be picked again.
            RatePresetCombo.SelectedIndex = -1;
        }

        // SL-3 (R218): the XY/Lissajous mode — AO2 (Y) vs AO1 (X).
        private bool _xyMode;

        // R219: full channel parity — the ONE definition editor serves
        // both channels; the side not being edited is stashed here.
        // _recipeA/_recipeB are the live stashes (BuildRecipe keeps them
        // fresh on every build, so nothing is ever lost on a switch).
        private bool _editingB;
        private SignalRecipe _recipeA;
        private SignalRecipe _recipeB;
        // R222 (SL-5): the sequence live readout's throttle + step count.
        private DateTime _seqLastUi;
        private int playingSequenceStepCount;

        private void OnChartScrollSizeChanged(object sender, SizeChangedEventArgs e)
        {
            double viewport = ChartScroll.ViewportHeight;
            if (viewport > 0)
            {
                PreviewRow.MinHeight = Math.Max(320.0, viewport - 32.0);
            }
        }

        private void OnYtToggle(object sender, RoutedEventArgs e)
        {
            SetDisplayMode(false);
            if (!_playing)
            {
                if (_previewShows == "played" && _retainedPlayA.Count > 0)
                {
                    RenderRetainedPlayedFrame();
                }
                else
                {
                    OnPreview(this, new RoutedEventArgs());
                }
            }
        }

        private void OnXyToggle(object sender, RoutedEventArgs e)
        {
            // A fresh B cannot be aligned retroactively with A already played.
            // Do not silently replace A's live source with a new pair either.
            if (_playing && _playPair == null)
            {
                UpdateStatus("XY needs a real paired play: stop, enable Signal 2 and start Play again.");
                return;
            }
            EnableChannelBSilently();
            SetDisplayMode(true);

            if (_playing)
            {
                XyChart.BeginTrail(20000);
                if (_retainedPlayA.Count > 0 && _retainedPlayB.Count == _retainedPlayA.Count)
                {
                    XyChart.AppendTrail(_retainedPlayA.ToArray(), _retainedPlayB.ToArray());
                }
                ShowChannelLegend(true, true, false);
                return;
            }

            if (_retainedPlayA.Count > 0)
            {
                // R719 (F-04): a retained pair is only a Lissajous when it
                // came from an actual PLAY and it really has a B of the same
                // length. The old test was the length equality alone, so a
                // preview that had just been drawn (recipe branch) could be
                // presented as the played frame — and before the fix the
                // single-channel preview did not even clear the buffers.
                if (_previewShows == "played" && _retainedPlayB.Count == _retainedPlayA.Count
                    && _retainedPlayB.Count > 0)
                {
                    XyChart.SetParametricData(0, _retainedPlayA.ToArray(), _retainedPlayB.ToArray());
                    ShowChannelLegend(true, true, false);
                    PreviewStatus.Text = "XY Lissajous (CH1 on X vs CH2 on Y) — " + _retainedPlayA.Count + " samples";
                    return;
                }
                if (_previewShows == "played")
                {
                    XyChart.ClearAll();
                    ShowChannelLegend(false, false, false);
                    PreviewStatus.Text = "No paired B history was retained; XY is unavailable for this play.";
                    UpdateStatus("Stop and start a new dual-channel Play, or press Preview for a new recipe.");
                    return;
                }
            }

            OnPreview(this, new RoutedEventArgs());
        }

        // ==================================================================
        // R179 / R180: 5-Mode Real-Time Chart View Selector, Retained Playback
        // Projection, Math Studio & Cycle Continuity
        // ==================================================================

        private readonly List<double> _retainedPlayA = new List<double>();
        private readonly List<double> _retainedPlayB = new List<double>();
        private double _retainedPlayRateHz = 48000.0;
        private int _retainedPlayCap = 20000;

        private void AppendRetainedPlayChunks(double[] chA, double[] chB)
        {
            if (chA == null || chA.Length == 0) return;
            int cap = Math.Max(1024, _retainedPlayCap);
            if (_retainedPlayA.Count + chA.Length > cap)
            {
                int drop = (_retainedPlayA.Count + chA.Length) - cap;
                if (drop >= _retainedPlayA.Count) _retainedPlayA.Clear();
                else _retainedPlayA.RemoveRange(0, drop);
            }
            _retainedPlayA.AddRange(chA);

            if (chB != null && chB.Length == chA.Length)
            {
                if (_retainedPlayB.Count + chB.Length > cap)
                {
                    int dropB = (_retainedPlayB.Count + chB.Length) - cap;
                    if (dropB >= _retainedPlayB.Count) _retainedPlayB.Clear();
                    else _retainedPlayB.RemoveRange(0, dropB);
                }
                _retainedPlayB.AddRange(chB);
            }
        }

        private void RenderRetainedPlayedFrame()
        {
            if (_retainedPlayA.Count == 0 || !(_retainedPlayRateHz > 0)) return;
            int mode = SelectedChartViewIndex();
            SignalLabMathOp mathOp = SelectedMathOp();
            double[] arrA = _retainedPlayA.ToArray();
            double[] arrB = null;
            double[] arrMath = null;
            bool showOverlaySum = ChanBSumCheck != null && ChanBSumCheck.IsChecked == true;

            if (mode != 0 || showOverlaySum)
            {
                if (_retainedPlayB.Count != arrA.Length)
                {
                    if (mode == 1 || mode == 2) PreviewChart.ClearLine(0);
                    else PreviewChart.SetLineData(0, arrA, _retainedPlayRateHz, _profile.ScopeMaxPointsPerRender);
                    PreviewChart.ClearLine(1);
                    PreviewChart.ClearLine(2);
                    ShowChannelLegend(mode != 1 && mode != 2, false, false);
                    PreviewStatus.Text = "Only Signal 1 was retained; Signal 2 and math history are unavailable.";
                    UpdateStatus("Start a new dual-channel Play or press Preview for a new recipe.");
                    return;
                }
                arrB = _retainedPlayB.ToArray();
                if (mode == 2 || mode == 4 || (mode == 3 && showOverlaySum))
                {
                    arrMath = SignalLabDacPlanner.ComputeMath(arrA, arrB, mathOp);
                }
            }

            if (mode == 0)
            {
                PreviewChart.SetLineData(0, arrA, _retainedPlayRateHz, _profile.ScopeMaxPointsPerRender);
                PreviewChart.ClearLine(1);
                PreviewChart.ClearLine(2);
                ShowChannelLegend(true, false, false);
                PreviewStatus.Text = "Signal 1 (CH A) — " + arrA.Length + " retained samples";
            }
            else if (mode == 1)
            {
                PreviewChart.ClearLine(0);
                PreviewChart.SetLineData(1, arrB, _retainedPlayRateHz, _profile.ScopeMaxPointsPerRender);
                PreviewChart.ClearLine(2);
                ShowChannelLegend(false, true, false);
                PreviewStatus.Text = "Signal 2 (CH B) — " + arrB.Length + " retained samples";
            }
            else if (mode == 2)
            {
                PreviewChart.ClearLine(0);
                PreviewChart.ClearLine(1);
                PreviewChart.SetLineData(2, arrMath, _retainedPlayRateHz, _profile.ScopeMaxPointsPerRender);
                ShowChannelLegend(false, false, true);
                PreviewStatus.Text = "Math / Result (" + MathOpShortName(mathOp) + ") — " + arrMath.Length + " samples";
            }
            else if (mode == 4)
            {
                PreviewChart.SetLineData(0, arrA, _retainedPlayRateHz, _profile.ScopeMaxPointsPerRender);
                PreviewChart.SetLineData(1, arrB, _retainedPlayRateHz, _profile.ScopeMaxPointsPerRender);
                PreviewChart.SetLineData(2, arrMath, _retainedPlayRateHz, _profile.ScopeMaxPointsPerRender);
                ShowChannelLegend(true, true, true);
                PreviewStatus.Text = "All 3 (CH1 + CH2 + " + MathOpShortName(mathOp) + ") — " + arrA.Length + " samples";
            }
            else
            {
                PreviewChart.SetLineData(0, arrA, _retainedPlayRateHz, _profile.ScopeMaxPointsPerRender);
                PreviewChart.SetLineData(1, arrB, _retainedPlayRateHz, _profile.ScopeMaxPointsPerRender);
                if (showOverlaySum && arrMath != null)
                {
                    PreviewChart.SetLineData(2, arrMath, _retainedPlayRateHz, _profile.ScopeMaxPointsPerRender);
                }
                else
                {
                    PreviewChart.ClearLine(2);
                }
                ShowChannelLegend(true, true, showOverlaySum);
                PreviewStatus.Text = "Both (CH1 + CH2" + (showOverlaySum ? " + " + MathOpShortName(mathOp) : "") + ") — " + arrA.Length + " samples";
            }

            if (VdivCombo != null && VdivCombo.SelectedIndex <= 0)
            {
                PreviewChart.ZoomExtents();
            }
        }

        private int SelectedChartViewIndex()
        {
            return ChartViewCombo != null && ChartViewCombo.SelectedIndex >= 0
                ? ChartViewCombo.SelectedIndex : 0;
        }

        private static string ViewModeLabel(int mode)
        {
            switch (mode)
            {
                case 1: return "Signal 2";
                case 2: return "Math / Result";
                case 3: return "Both CH1+CH2";
                case 4: return "All 3 CH1+CH2+Math";
                default: return "Signal 1";
            }
        }

        private SignalLabMathOp SelectedMathOp()
        {
            if (MathOperationCombo == null) return SignalLabMathOp.Sum;
            switch (MathOperationCombo.SelectedIndex)
            {
                case 1: return SignalLabMathOp.Subtract;
                case 2: return SignalLabMathOp.Multiply;
                case 3: return SignalLabMathOp.AmModulate;
                case 4: return SignalLabMathOp.EnvelopeMax;
                case 5: return SignalLabMathOp.SoftClipSum;
                default: return SignalLabMathOp.Sum;
            }
        }

        private static string MathOpShortName(SignalLabMathOp op)
        {
            switch (op)
            {
                case SignalLabMathOp.Subtract: return "A\u2212B";
                case SignalLabMathOp.Multiply: return "A\u00d7B";
                case SignalLabMathOp.AmModulate: return "AM";
                case SignalLabMathOp.EnvelopeMax: return "max(A,B)";
                case SignalLabMathOp.SoftClipSum: return "tanh(A+B)";
                default: return "A+B";
            }
        }

        private void OnChartViewModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PreviewChart == null) return;   // during InitializeComponent
            int mode = SelectedChartViewIndex();
            if (_playing)
            {
                if (mode != 0 && _playPair == null)
                {
                    // Keep the running A source and do not invent B history.
                    // Switching to a fresh pair requires an explicit new Play.
                    if (ChartViewCombo != null) ChartViewCombo.SelectedIndex = 0;
                    UpdateStatus("Signal 2 was not part of this play: stop, enable it and start Play again.");
                    return;
                }
                // Replay retained live stream in the newly chosen view mode immediately without blanking!
                int cap = Math.Max(4096, _retainedPlayCap);
                PreviewChart.BeginStream(cap);
                _playedTotalSamples = 0;
                if (_retainedPlayA.Count > 0 && _retainedPlayRateHz > 0)
                {
                    double[] arrA = _retainedPlayA.ToArray();
                    double[] arrB = _retainedPlayB.Count == arrA.Length ? _retainedPlayB.ToArray() : null;
                    bool showAllThree = mode == 4 || (mode == 3 && _playPairSum);
                    double[] arrM = ((mode == 2 || showAllThree) && arrB != null)
                        ? SignalLabDacPlanner.ComputeMath(arrA, arrB, SelectedMathOp())
                        : null;
                    if (mode == 0) { PreviewChart.AppendStream(0, arrA, _retainedPlayRateHz); ShowChannelLegend(true, false, false); }
                    else if (mode == 1 && arrB != null) { PreviewChart.AppendStream(1, arrB, _retainedPlayRateHz); ShowChannelLegend(false, true, false); }
                    else if (mode == 2 && arrM != null) { PreviewChart.AppendStream(2, arrM, _retainedPlayRateHz); ShowChannelLegend(false, false, true); }
                    else if (arrB != null)
                    {
                        PreviewChart.AppendStream(0, arrA, _retainedPlayRateHz);
                        PreviewChart.AppendStream(1, arrB, _retainedPlayRateHz);
                        if (showAllThree && arrM != null) PreviewChart.AppendStream(2, arrM, _retainedPlayRateHz);
                        ShowChannelLegend(true, true, showAllThree);
                    }
                    AdvanceLivePlayViewport(arrA.Length, _retainedPlayRateHz);
                }
                return;
            }

            if (_previewShows == "played" && _retainedPlayA.Count > 0)
            {
                RenderRetainedPlayedFrame();
                return;
            }
            if (_previewShows == "recipe" || _previewShows == null)
            {
                OnPreview(this, new RoutedEventArgs());
            }
        }

        private void OnMathOperationChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PreviewChart == null) return;
            string shortOp = MathOpShortName(SelectedMathOp());
            if (LegendSumText != null) LegendSumText.Text = "Math (" + shortOp + ")";
            if (_playing)
            {
                int vm = SelectedChartViewIndex();
                if (vm == 2 || vm == 4 || (vm == 3 && _playPairSum))
                {
                    OnChartViewModeChanged(this, e);
                }
                return;
            }
            if (_previewShows == "played" && _retainedPlayA.Count > 0)
            {
                RenderRetainedPlayedFrame();
                return;
            }
            if (_previewShows == "recipe" || _previewShows == null)
            {
                OnPreview(this, new RoutedEventArgs());
            }
        }

        private void OnSeamlessCheckChanged(object sender, RoutedEventArgs e)
        {
            if (PreviewChart == null) return;
            if (!_playing && _previewShows == "recipe")
            {
                OnPreview(this, new RoutedEventArgs());
            }
        }

        private void OnSignalLabOverviewToggled(object sender, RoutedEventArgs e)
        {
            if (PreviewChart == null || SignalLabOverviewCheck == null) return;
            PreviewChart.IsOverviewVisible = SignalLabOverviewCheck.IsChecked == true;
        }

        private static double EstimatePreviewLoopHz(SignalRecipe r)
        {
            return SignalLabDacPlanner.EstimateLoopHz(r, 1024);
        }

        private void UpdateContinuityBadge(double[] samples, double sampleRateHz, double loopHz, bool intentionalStep)
        {
            if (ContinuityBadgeText == null) return;
            if (samples == null || samples.Length < 4)
            {
                ContinuityBadgeText.Text = "seam \u03c1 = \u2014";
                return;
            }
            if (intentionalStep)
            {
                ContinuityBadgeText.Text = "step edges preserved";
                ContinuityBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(0x00, 0xC8, 0xD8));
                return;
            }
            double ratio = LoopSeam.SeamRatio(samples);
            if (double.IsNaN(ratio) || double.IsInfinity(ratio))
            {
                ContinuityBadgeText.Text = "seam \u03c1 = \u2014";
                ContinuityBadgeText.Foreground = new SolidColorBrush(Color.FromRgb(0xFF, 0xA0, 0x20));
                return;
            }
            bool seamless = LoopSeam.IsSeamless(samples);
            ContinuityBadgeText.Text = "seam \u03c1 = " + ratio.ToString("0.00", CultureInfo.InvariantCulture)
                + (seamless ? " \u2713" : " \u26a0");
            ContinuityBadgeText.Foreground = seamless
                ? new SolidColorBrush(Color.FromRgb(0x7A, 0xC8, 0x20))
                : new SolidColorBrush(Color.FromRgb(0xFF, 0xA0, 0x20));
        }

        // ==================================================================
        // R222 / R179 — Live Trim Knobs & Sequence Trigger
        // ==================================================================

        private void OnLiveKnobsApply(object sender, RoutedEventArgs e)
        {
            double fm, am, ph;
            if (!double.TryParse(LiveFreqBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out fm) || fm <= 0
                || !double.TryParse(LiveAmpBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out am) || am < 0
                || !double.TryParse(LivePhaseBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out ph))
            {
                UpdateStatus("live knobs: multipliers must be valid numbers (freq > 0, amp >= 0, phase in degrees)");
                return;
            }

            if (_playing)
            {
                var targets = new List<SignalGenerator>();
                if (_playSource is SignalGenerator sgSingle && sgSingle.LiveTones.Length > 0)
                {
                    targets.Add(sgSingle);
                }
                if (_playPair != null)
                {
                    int vm = SelectedChartViewIndex();
                    if ((vm == 0 || vm == 2 || vm == 3 || vm == 4) && _playPair.RawChannelA is SignalGenerator sgA && sgA.LiveTones.Length > 0)
                    {
                        targets.Add(sgA);
                    }
                    if ((vm == 1 || vm == 2 || vm == 3 || vm == 4) && _playPair.RawChannelB is SignalGenerator sgB && sgB.LiveTones.Length > 0)
                    {
                        targets.Add(sgB);
                    }
                }
                if (targets.Count == 0)
                {
                    UpdateStatus("live knobs: play a Tones recipe first (the live trim rides Tone 1 phase-continuously)");
                    return;
                }
                double f0 = targets[0].LiveTones[0].FrequencyHz;
                foreach (SignalGenerator g in targets)
                {
                    var tone = g.LiveTones[0];
                    tone.FrequencyHz *= fm;
                    tone.Amplitude *= am;
                    tone.PhaseDeg += ph;
                }
                double fNew = targets[0].LiveTones[0].FrequencyHz;
                UpdateStatus("live: tone 1 is now " + EngineeringFormat.Format(fNew, "Hz") +
                    " (was " + EngineeringFormat.Format(f0, "Hz") + "), amplitude x" + am.ToString("0.###", CultureInfo.InvariantCulture) +
                    ", phase +" + ph.ToString("0.###", CultureInfo.InvariantCulture) + "\u00b0");
                return;
            }

            // When stopped on a Tones recipe, apply directly to Tone 1 in the editor and re-preview!
            if (SelectedKind() == SignalRecipeKind.Tones && _tones.Count > 0)
            {
                double fCur, aCur, pCur;
                if (double.TryParse(_tones[0].FrequencyText, NumberStyles.Float, CultureInfo.InvariantCulture, out fCur)
                    && double.TryParse(_tones[0].AmplitudeText, NumberStyles.Float, CultureInfo.InvariantCulture, out aCur)
                    && double.TryParse(_tones[0].PhaseText, NumberStyles.Float, CultureInfo.InvariantCulture, out pCur))
                {
                    double fNew = fCur * fm;
                    _tones[0].FrequencyText = Num(fNew);
                    _tones[0].AmplitudeText = Num(aCur * am);
                    _tones[0].PhaseText = Num(pCur + ph);
                    ToneList.Items.Refresh();
                    OnPreview(this, new RoutedEventArgs());
                    UpdateStatus("live trim applied to Tone 1: " + EngineeringFormat.Format(fNew, "Hz")
                        + " (was " + EngineeringFormat.Format(fCur, "Hz") + ")");
                    return;
                }
            }
            UpdateStatus("live knobs: select or play a Tones recipe to trim Tone 1");
        }

        /// <summary>SL-5: the software trigger — releases ONE step boundary
        /// of a Trigger-advance sequence across single or dual-channel play.</summary>
        private void OnSeqAdvance(object sender, RoutedEventArgs e)
        {
            SequenceSource seq = (_playSource as SequenceSource)
                ?? (_playPair != null ? (_playPair.RawChannelA as SequenceSource ?? _playPair.RawChannelB as SequenceSource) : null);
            if (seq == null || !seq.WaitingForTrigger)
            {
                UpdateStatus("advance: nothing is waiting (play a Trigger-advance sequence to its boundary)");
                return;
            }
            seq.SoftwareTrigger();
            if (_playPair != null && _playPair.RawChannelB is SequenceSource seqB && seqB != seq && seqB.WaitingForTrigger)
            {
                seqB.SoftwareTrigger();
            }
            UpdateStatus("sequence: trigger accepted — the next step plays");
        }

        /// <summary>SL-12: the spectrum shaper — lines to an exact waveform,
        /// loaded into the Arbitrary editor (editable, live preview).</summary>
        private void OnSynthesizeSpectrum(object sender, RoutedEventArgs e)
        {
            var freqs = new List<double>();
            var amps = new List<double>();
            var phases = new List<double>();
            string[] lines = (SpecLinesBox.Text ?? "").Split('\n');
            foreach (string raw in lines)
            {
                string line = raw.Trim().TrimEnd('\r');
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] parts = line.Split(new[] { ',', ' ', '\t' },
                    System.StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2 || parts.Length > 3)
                {
                    UpdateStatus("spectrum shaper: each line is freq_hz, amplitude[, phase_deg]");
                    return;
                }
                double f, a, ph = 0;
                if (!double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out f)
                    || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out a)
                    || (parts.Length == 3 && !double.TryParse(parts[2], NumberStyles.Float,
                        CultureInfo.InvariantCulture, out ph)))
                {
                    UpdateStatus("spectrum shaper: line '" + line + "' is not freq_hz, amplitude[, phase_deg]");
                    return;
                }
                freqs.Add(f); amps.Add(a); phases.Add(ph);
            }
            if (freqs.Count == 0)
            {
                UpdateStatus("spectrum shaper: add at least one line (freq_hz, amplitude[, phase_deg])");
                return;
            }
            string fsError = null;
            double fs = Parse(SampleRateBox.Text, 48000, ref fsError, "sample rate");
            if (fsError != null) { UpdateStatus("spectrum shaper: " + fsError); return; }
            int length = (int)Parse(SpecLengthBox.Text, 4096, ref fsError, "table length");
            if (fsError != null || length < 16 || length > 1000000)
            {
                UpdateStatus("spectrum shaper: the table length must be 16..1,000,000 samples");
                return;
            }
            // R666 (SL-22): THE SHAPER LEAVES THE UI THREAD.
            //
            // Synthesize() is O(length x lines) transcendental work and
            // BOTH factors are operator input: the table reaches 1,000,000
            // samples and the line list is unbounded. One hundred lines on
            // a million-point table is a hundred million sin() calls inside
            // the Click handler -- the window stops answering, there is no
            // progress and no cancel, and the only hint that anything is
            // happening is that nothing is.
            //
            // The data is kept: the editor's current table is NOT touched
            // until the new one exists. A superseded or failed build leaves
            // what was loaded exactly as it was.
            int generation = ++_spectrumGeneration;
            int lineCount = freqs.Count;
            var fArr = new List<double>(freqs);
            var aArr = new List<double>(amps);
            var pArr = new List<double>(phases);
            UpdateStatus("spectrum shaper: building " + Format.Points(length) + " samples from "
                + lineCount + " line" + (lineCount == 1 ? "" : "s") + "…");
            System.Threading.Tasks.Task.Run(delegate
            {
                double[] built = null;
                string failure = null;
                try
                {
                    built = SpectrumSynthesizer.Synthesize(fs, length, fArr, aArr, pArr);
                }
                catch (Exception ex)
                {
                    failure = ex.Message;
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (generation != _spectrumGeneration) return;   // superseded
                    if (failure != null)
                    {
                        UpdateStatus("spectrum shaper: " + failure
                            + " — the table already loaded was not replaced.");
                        return;
                    }
                    LoadArbitraryTable(built, fs);
                    UpdateStatus("spectrum shaper: " + lineCount + " line" + (lineCount == 1 ? "" : "s") +
                        " → " + Format.Points(length) + " samples @ " +
                        Format.Points((int)Math.Min(int.MaxValue, fs)) + " S/s — loaded into the Arbitrary editor; non-coherent lines may jump on repeat");
                }));
            });
        }

        /// <summary>SL-14: the carrier+noise one-click — the honest SNR math
        /// (noiseRms = carrierRms / 10^(SNR/20)), built as a Sum recipe.</summary>
        private void OnBuildCarrierNoise(object sender, RoutedEventArgs e)
        {
            double carrierHz, snrDb;
            if (!double.TryParse(CnCarrierBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out carrierHz)
                || carrierHz <= 0
                || !double.TryParse(CnSnrBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out snrDb))
            {
                UpdateStatus("carrier+noise: the carrier (Hz) and SNR (dB) must be numbers");
                return;
            }
            string fsError = null;
            double fs = Parse(SampleRateBox.Text, 48000, ref fsError, "sample rate");
            if (fsError != null) { UpdateStatus("carrier+noise: " + fsError); return; }
            const double amp = 1.0;
            double noiseRms = SnrMath.NoiseRmsForSnr(amp, snrDb);
            var recipe = new SignalRecipe();
            recipe.Kind = SignalRecipeKind.Sum;
            recipe.SampleRateHz = fs;
            recipe.CarrierHz = carrierHz;
            recipe.CarrierAmplitude = amp;
            recipe.SumWeight = noiseRms;   // unit-RMS noise, weighted to the target
            var noise = new SignalRecipe();
            noise.Kind = SignalRecipeKind.NoiseBand;
            noise.SampleRateHz = fs;
            noise.NoiseRms = 1.0;
            noise.NoiseCutoffHz = fs * 0.5;
            noise.Seed = 1;
            recipe.Modulator = noise;
            string error = recipe.Validate();
            if (error != null) { UpdateStatus("carrier+noise: " + error); return; }
            ApplyRecipeToForm(recipe);
            OnPreview(sender, e);
            UpdateStatus("carrier+noise: " + EngineeringFormat.Format(carrierHz, "Hz") + " @ 1 V plus noise RMS " +
                EngineeringFormat.Format(noiseRms, "V") + " = SNR " + snrDb.ToString("0.##", CultureInfo.InvariantCulture) +
                " dB (the Sum recipe — tweak anything you like)");
        }

        // ==================================================================
        // R183 — Universal Multi-Kind Signal Layer Stacker
        // ==================================================================
        private static SignalRecipeKind LayerPickerKindFromIndex(int idx)
        {
            switch (idx)
            {
                case 1: return SignalRecipeKind.Sweep;
                case 2: return SignalRecipeKind.Am;
                case 3: return SignalRecipeKind.Fm;
                case 4: return SignalRecipeKind.Ask;
                case 5: return SignalRecipeKind.Fsk;
                case 6: return SignalRecipeKind.Pm;
                case 7: return SignalRecipeKind.Bpsk;
                case 8: return SignalRecipeKind.Qpsk;
                case 9: return SignalRecipeKind.DsbSc;
                case 10: return SignalRecipeKind.MultiFsk;
                case 11: return SignalRecipeKind.Pulse;
                case 12: return SignalRecipeKind.Burst;
                case 13: return SignalRecipeKind.Harmonic;
                case 14: return SignalRecipeKind.Library;
                case 15: return SignalRecipeKind.Prbs;
                case 16: return SignalRecipeKind.NoiseBand;
                case 17: return SignalRecipeKind.Pwm;
                default: return SignalRecipeKind.Tones;
            }
        }

        private static SignalRecipe CreateDefaultLayerRecipe(SignalRecipeKind kind, double fs, int ordinal)
        {
            if (!(fs > 0.0)) fs = 48000.0;
            double safeCarrier = Math.Min(fs * 0.12, 2000.0 + ordinal * 1500.0);
            if (safeCarrier <= 0.0 || safeCarrier >= fs * 0.45) safeCarrier = fs * 0.1;
            double safeMod = Math.Max(1.0, Math.Min(safeCarrier * 0.1, 250.0));

            var r = new SignalRecipe();
            r.Kind = kind;
            r.SampleRateHz = fs;
            r.Seed = 1 + ordinal;

            var mod = new SignalRecipe { Kind = SignalRecipeKind.Tones, SampleRateHz = fs };
            mod.Tones.Add(new ToneRecipe { FrequencyHz = safeMod, Amplitude = 1.0, Shape = kind == SignalRecipeKind.Ask || kind == SignalRecipeKind.Fsk || kind == SignalRecipeKind.Bpsk ? WaveShape.Square : WaveShape.Sine, Duty = 0.5 });

            switch (kind)
            {
                case SignalRecipeKind.Sweep:
                    r.SweepStartHz = Math.Max(10.0, safeCarrier * 0.25);
                    r.SweepEndHz = Math.Min(fs * 0.4, safeCarrier * 2.0);
                    r.SweepPeriodSec = 0.010;
                    r.SweepAmplitudeStart = 0.6;
                    r.SweepAmplitudeEnd = 0.6;
                    r.SweepBidirectional = true;
                    break;
                case SignalRecipeKind.Am:
                    r.CarrierHz = safeCarrier;
                    r.CarrierAmplitude = 0.6;
                    r.Depth = 0.7;
                    r.Modulator = mod;
                    break;
                case SignalRecipeKind.Fm:
                    r.CarrierHz = safeCarrier;
                    r.CarrierAmplitude = 0.7;
                    r.DeviationHz = Math.Min(safeCarrier * 0.25, fs * 0.08);
                    r.Modulator = mod;
                    break;
                case SignalRecipeKind.Ask:
                    r.CarrierHz = safeCarrier;
                    r.CarrierAmplitude = 0.6;
                    r.Depth = 0.85;
                    r.Modulator = mod;
                    break;
                case SignalRecipeKind.Fsk:
                    r.CarrierHz = safeCarrier * 0.75;
                    r.MarkHz = Math.Min(fs * 0.42, safeCarrier * 1.5);
                    r.CarrierAmplitude = 0.6;
                    r.Modulator = mod;
                    break;
                case SignalRecipeKind.Pm:
                    r.CarrierHz = safeCarrier;
                    r.CarrierAmplitude = 0.6;
                    r.PhaseDeviationDeg = 90.0;
                    r.Modulator = mod;
                    break;
                case SignalRecipeKind.Bpsk:
                case SignalRecipeKind.Qpsk:
                case SignalRecipeKind.DsbSc:
                    r.CarrierHz = safeCarrier;
                    r.CarrierAmplitude = 0.6;
                    r.Modulator = mod;
                    break;
                case SignalRecipeKind.MultiFsk:
                    r.CarrierAmplitude = 0.6;
                    r.FskTonesHz = new double[] { safeCarrier * 0.5, safeCarrier, Math.Min(fs * 0.4, safeCarrier * 1.5), Math.Min(fs * 0.44, safeCarrier * 2.0) };
                    r.Modulator = mod;
                    break;
                case SignalRecipeKind.Pulse:
                    r.PulsePeriodSec = 1.0 / Math.Max(50.0, safeMod * 2.0);
                    r.PulseWidthSec = r.PulsePeriodSec * 0.25;
                    r.PulseRiseSec = r.PulsePeriodSec * 0.02;
                    r.PulseFallSec = r.PulsePeriodSec * 0.02;
                    r.PulseHighLevel = 0.5;
                    r.PulseLowLevel = 0.0;
                    break;
                case SignalRecipeKind.Burst:
                    r.BurstDurationSec = 3.0 / safeCarrier;
                    r.BurstPeriodSec = 8.0 / safeCarrier;
                    r.BurstCount = 3;
                    r.BurstIdleLevel = 0.0;
                    var carrier = new SignalRecipe { Kind = SignalRecipeKind.Tones, SampleRateHz = fs };
                    carrier.Tones.Add(new ToneRecipe { FrequencyHz = safeCarrier, Amplitude = 0.6 });
                    r.Modulator = carrier;
                    break;
                case SignalRecipeKind.Harmonic:
                    r.HarmonicFundamentalHz = Math.Max(50.0, safeMod * 2.0);
                    r.HarmonicAmps = new double[] { 0.6, 0.2, 0.1 };
                    r.HarmonicPhasesDeg = new double[] { 0.0, 0.0, 0.0 };
                    break;
                case SignalRecipeKind.Library:
                    r.LibraryName = "Sinc";
                    r.LibraryPoints = 256;
                    break;
                case SignalRecipeKind.Prbs:
                    r.PrbsOrder = 7;
                    r.PrbsBitRateHz = Math.Min(fs * 0.2, safeCarrier);
                    r.PrbsSeed = 127;
                    break;
                case SignalRecipeKind.NoiseBand:
                    r.NoiseRms = 0.15;
                    r.NoiseCutoffHz = fs * 0.25;
                    r.NoiseNormalizeOutputRms = true;
                    break;
                case SignalRecipeKind.Pwm:
                    r.PwmFrequencyHz = Math.Min(fs * 0.2, safeCarrier);
                    r.PwmDuty = 0.5;
                    break;
                default:
                    r.Tones.Add(new ToneRecipe { FrequencyHz = safeCarrier, Amplitude = 0.5, Shape = WaveShape.Sine, Duty = 0.5 });
                    break;
            }
            return r;
        }

        private void SelectEditingLayerSlot(int layerIndex)
        {
            string err;
            SignalRecipe panels = BuildPanelsRecipe(out err);
            if (panels != null) CommitPanelsIntoChannel(_editingB, panels);

            SignalRecipe root = _editingB ? _recipeB : _recipeA;
            if (root == null) return;
            if (layerIndex < 0 || root.Layers == null || layerIndex >= root.Layers.Count)
            {
                if (_editingB) _editingLayerIndexB = -1; else _editingLayerIndexA = -1;
                LoadChannelIntoFields(root);
            }
            else
            {
                if (_editingB) _editingLayerIndexB = layerIndex; else _editingLayerIndexA = layerIndex;
                LoadChannelIntoFields(root.Layers[layerIndex].Recipe);
            }
            RefreshLayerStackUi();
            UpdateValidation();
        }

        /// <summary>R719 (F-76): layer identity is a monotone COUNTER, not the
        /// list's Count. Position is not identity: deleting "L1 Tones" left
        /// L2 at index 0, so the next layer was named "L2 ..." again (two
        /// different layers with one name) AND got CreateDefaultLayerRecipe's
        /// seed for ordinal 1 — the same seed a surviving layer was using, so
        /// two "independent" noise layers played the SAME noise. The counter
        /// only ever grows, so a deleted name and seed are never reissued.</summary>
        private int _nextLayerOrdinal = 1;

        private void OnAddSignalLayer(object sender, RoutedEventArgs e)
        {
            string err;
            SignalRecipe panels = BuildPanelsRecipe(out err);
            if (panels == null)
            {
                UpdateStatus("layer stack: fix current parameters before adding a layer (" + err + ")");
                return;
            }
            SignalRecipe root = CommitPanelsIntoChannel(_editingB, panels);
            if (root == null) return;
            if (root.Layers == null) root.Layers = new List<SignalLayerRecipe>();
            if (root.Layers.Count >= 32)
            {
                UpdateStatus("layer stack: maximum 32 layers per channel reached.");
                return;
            }
            SignalRecipeKind kind = LayerPickerKindFromIndex(AddLayerKindCombo != null ? AddLayerKindCombo.SelectedIndex : 3);
            // R719 (F-76): the ordinal is taken from the counter and consumed
            // once, so name and seed stay unique for the life of the stack.
            int ordinal = _nextLayerOrdinal++;
            SignalRecipe layerRec = CreateDefaultLayerRecipe(kind, root.SampleRateHz, ordinal);
            var layer = new SignalLayerRecipe
            {
                Name = "L" + ordinal.ToString(CultureInfo.InvariantCulture) + " " + kind.Label(),
                Enabled = true,
                Gain = 1.0,
                Recipe = layerRec
            };
            root.Layers.Add(layer);
            int newIdx = root.Layers.Count - 1;
            if (_editingB) _editingLayerIndexB = newIdx; else _editingLayerIndexA = newIdx;
            LoadChannelIntoFields(layer.Recipe);
            RefreshLayerStackUi();
            OnPreview(sender, e);
            UpdateStatus("Stacked Layer L" + (newIdx + 1).ToString(CultureInfo.InvariantCulture) + " (" + kind.Label()
                + ") — tweak its full parameters below or add more layers!");
        }

        private void OnCloneCurrentLayer(object sender, RoutedEventArgs e)
        {
            string err;
            SignalRecipe panels = BuildPanelsRecipe(out err);
            if (panels == null)
            {
                UpdateStatus("layer clone: fix current parameters first (" + err + ")");
                return;
            }
            SignalRecipe root = CommitPanelsIntoChannel(_editingB, panels);
            if (root == null) return;
            if (root.Layers == null) root.Layers = new List<SignalLayerRecipe>();
            if (root.Layers.Count >= 32) return;
            SignalRecipe copy = CloneRecipe(panels);
            copy.Layers = new List<SignalLayerRecipe>();
            var layer = new SignalLayerRecipe
            {
                Name = "L" + (_nextLayerOrdinal++).ToString(CultureInfo.InvariantCulture) + " " + copy.Kind.Label(),
                Enabled = true,
                Gain = 0.5,
                Recipe = copy
            };
            root.Layers.Add(layer);
            int newIdx = root.Layers.Count - 1;
            if (_editingB) _editingLayerIndexB = newIdx; else _editingLayerIndexA = newIdx;
            LoadChannelIntoFields(layer.Recipe);
            RefreshLayerStackUi();
            OnPreview(sender, e);
        }

        private void OnClearSignalLayers(object sender, RoutedEventArgs e)
        {
            string err;
            SignalRecipe panels = BuildPanelsRecipe(out err);
            if (panels != null) CommitPanelsIntoChannel(_editingB, panels);
            SignalRecipe root = _editingB ? _recipeB : _recipeA;
            if (root == null) return;
            root.BaseEnabled = true;
            root.Layers = new List<SignalLayerRecipe>();
            if (_editingB) _editingLayerIndexB = -1; else _editingLayerIndexA = -1;
            LoadChannelIntoFields(root);
            RefreshLayerStackUi();
            OnPreview(sender, e);
            UpdateStatus("Cleared stacked overlay layers; returned to Base Layer (L0).");
        }

        private void OnQuickStackFmAsk(object sender, RoutedEventArgs e)
        {
            string fsErr = null;
            double fs = Parse(SampleRateBox != null ? SampleRateBox.Text : "48000", 48000, ref fsErr, "sample rate");
            if (!(fs >= 16000.0)) fs = 48000.0;

            var baseFm = new SignalRecipe { Kind = SignalRecipeKind.Fm, SampleRateHz = fs, CarrierHz = Math.Min(fs * 0.08, 4000.0), CarrierAmplitude = 0.75, DeviationHz = Math.Min(fs * 0.025, 1200.0) };
            var fmMod = new SignalRecipe { Kind = SignalRecipeKind.Tones, SampleRateHz = fs };
            fmMod.Tones.Add(new ToneRecipe { FrequencyHz = 250.0, Amplitude = 1.0, Shape = WaveShape.Sine, Duty = 0.5 });
            baseFm.Modulator = fmMod;

            var askLayerRec = new SignalRecipe { Kind = SignalRecipeKind.Ask, SampleRateHz = fs, CarrierHz = Math.Min(fs * 0.18, 9000.0), CarrierAmplitude = 0.55, Depth = 0.90 };
            var askMod = new SignalRecipe { Kind = SignalRecipeKind.Tones, SampleRateHz = fs };
            askMod.Tones.Add(new ToneRecipe { FrequencyHz = 500.0, Amplitude = 1.0, Shape = WaveShape.Square, Duty = 0.5 });
            askLayerRec.Modulator = askMod;

            baseFm.Layers.Add(new SignalLayerRecipe
            {
                Name = "L1 ASK",
                Enabled = true,
                Gain = 1.0,
                Recipe = askLayerRec
            });

            if (_editingB && ChanBEnable.IsChecked == true)
            {
                _editingLayerIndexB = -1;
                _recipeB = baseFm;
                LoadChannelIntoFields(_recipeB);
                RefreshLayerStackUi();
            }
            else
            {
                _editingLayerIndexA = -1;
                if (_recipeA != null && _recipeA.ChannelB != null) baseFm.ChannelB = _recipeA.ChannelB;
                _recipeA = baseFm;
                LoadChannelIntoFields(_recipeA);
                RefreshLayerStackUi();
            }
            OnPreview(sender, e);
            UpdateStatus("Built IEEE-continuous FM + ASK multi-layer stack (L0 = FM 4 kHz ±1.2 kHz + L1 = ASK 9 kHz OOK) — click Edit on L0 or L1 or + Add Layer for more!");
        }

        private void RefreshLayerStackUi()
        {
            if (LayerStackListPanel == null || _layerUiGuard) return;
            _layerUiGuard = true;
            try
            {
                LayerStackListPanel.Children.Clear();
                SignalRecipe root = _editingB ? _recipeB : _recipeA;
                int activeIdx = _editingB ? _editingLayerIndexB : _editingLayerIndexA;
                string chTag = _editingB ? "CH2" : "CH1";
                int extraCount = (root != null && root.Layers != null) ? root.Layers.Count : 0;
                if (ClearLayersBtn != null) ClearLayersBtn.Visibility = extraCount > 0 ? Visibility.Visible : Visibility.Collapsed;

                if (EditingLayerStatusText != null)
                {
                    var activeTerms = new List<string>();
                    if (root != null && root.BaseEnabled) activeTerms.Add("L0(" + SummarizeLayerCompact(root) + ")");
                    if (root != null && root.Layers != null)
                    {
                        for (int k = 0; k < root.Layers.Count; k++)
                        {
                            SignalLayerRecipe sl = root.Layers[k];
                            if (sl != null && sl.Enabled && sl.Gain != 0.0 && sl.Recipe != null)
                            {
                                string gStr = sl.Gain == 1.0 ? "" : (sl.Gain.ToString("0.##", CultureInfo.InvariantCulture) + "\u00d7");
                                activeTerms.Add(gStr + "L" + (k + 1).ToString(CultureInfo.InvariantCulture) + "(" + SummarizeLayerCompact(sl.Recipe) + ")");
                            }
                        }
                    }
                    string sumExpr = activeTerms.Count > 0 ? string.Join(" + ", activeTerms.ToArray()) : "0 V (all layers muted)";
                    string editingWho = (activeIdx < 0 || root == null || root.Layers == null || activeIdx >= root.Layers.Count)
                        ? "L0 Base"
                        : ("L" + (activeIdx + 1).ToString(CultureInfo.InvariantCulture));
                    EditingLayerStatusText.Text = chTag + " Output = " + sumExpr + "  [Editing " + editingWho + "]";
                }

                if (root == null) return;

                // Row 0: Base Layer (L0) — with explicit Enable/Mute checkbox + live parameter summary
                bool baseSelected = activeIdx < 0;
                var baseRow = new Border
                {
                    Background = new SolidColorBrush(baseSelected ? Color.FromRgb(0x21, 0x2F, 0x42) : Color.FromRgb(0x1B, 0x1F, 0x29)),
                    BorderBrush = new SolidColorBrush(baseSelected ? Color.FromRgb(0x38, 0xBD, 0xF8) : Color.FromRgb(0x2E, 0x35, 0x46)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(5, 3, 6, 3),
                    Margin = new Thickness(0, 0, 0, 3)
                };
                var baseGrid = new Grid();
                baseGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                baseGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
                baseGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                var baseChk = new CheckBox
                {
                    IsChecked = root.BaseEnabled,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 5, 0),
                    ToolTip = "Enable or mute L0 Base Layer (uncheck to output ONLY your stacked L1..LN layers without L0)."
                };
                baseChk.Checked += delegate { root.BaseEnabled = true; RefreshLayerStackUi(); OnPreview(this, new RoutedEventArgs()); };
                baseChk.Unchecked += delegate { root.BaseEnabled = false; RefreshLayerStackUi(); OnPreview(this, new RoutedEventArgs()); };
                baseGrid.Children.Add(baseChk);

                var baseTxt = new TextBlock
                {
                    Text = (baseSelected ? "\u25cf " : "") + "L0 Base \u00b7 " + SummarizeLayerCompact(root) + (root.BaseEnabled ? "" : " [Muted]"),
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 11,
                    FontWeight = baseSelected ? FontWeights.SemiBold : FontWeights.Normal,
                    Foreground = new SolidColorBrush(!root.BaseEnabled
                        ? Color.FromRgb(0x7C, 0x85, 0x98)
                        : (baseSelected ? Color.FromRgb(0x7E, 0xE8, 0xFA) : Color.FromRgb(0xD4, 0xDC, 0xEC))),
                    VerticalAlignment = VerticalAlignment.Center
                };
                Grid.SetColumn(baseTxt, 1);
                baseGrid.Children.Add(baseTxt);
                var editBaseBtn = new Button
                {
                    Content = baseSelected ? "Editing" : "Edit L0",
                    Height = 21,
                    MinWidth = 56,
                    Padding = new Thickness(6, 0, 6, 0),
                    FontSize = 10
                };
                editBaseBtn.Click += delegate { SelectEditingLayerSlot(-1); };
                Grid.SetColumn(editBaseBtn, 2);
                baseGrid.Children.Add(editBaseBtn);
                baseRow.Child = baseGrid;
                LayerStackListPanel.Children.Add(baseRow);

                if (root.Layers == null) return;
                for (int i = 0; i < root.Layers.Count; i++)
                {
                    int idx = i;
                    SignalLayerRecipe layer = root.Layers[idx];
                    if (layer == null || layer.Recipe == null) continue;
                    bool sel = activeIdx == idx;

                    var rowBorder = new Border
                    {
                        Background = new SolidColorBrush(sel ? Color.FromRgb(0x21, 0x2F, 0x42) : Color.FromRgb(0x1B, 0x1F, 0x29)),
                        BorderBrush = new SolidColorBrush(sel ? Color.FromRgb(0x38, 0xBD, 0xF8) : Color.FromRgb(0x2E, 0x35, 0x46)),
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(3),
                        Padding = new Thickness(5, 3, 5, 3),
                        Margin = new Thickness(0, 0, 0, 3)
                    };
                    var g = new Grid();
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

                    var chk = new CheckBox
                    {
                        IsChecked = layer.Enabled,
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 5, 0),
                        ToolTip = "Enable or mute this signal layer."
                    };
                    chk.Checked += delegate { layer.Enabled = true; RefreshLayerStackUi(); OnPreview(this, new RoutedEventArgs()); };
                    chk.Unchecked += delegate { layer.Enabled = false; RefreshLayerStackUi(); OnPreview(this, new RoutedEventArgs()); };
                    g.Children.Add(chk);

                    var lbl = new TextBlock
                    {
                        Text = (sel ? "\u25cf " : "") + "L" + (idx + 1).ToString(CultureInfo.InvariantCulture) + " \u00b7 " + SummarizeLayerCompact(layer.Recipe),
                        FontFamily = new FontFamily("Consolas"),
                        FontSize = 11,
                        FontWeight = sel ? FontWeights.SemiBold : FontWeights.Normal,
                        Foreground = new SolidColorBrush(sel ? Color.FromRgb(0x7E, 0xE8, 0xFA) : Color.FromRgb(0xD4, 0xDC, 0xEC)),
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(lbl, 1);
                    g.Children.Add(lbl);

                    var gainWrap = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 4, 0) };
                    gainWrap.Children.Add(new TextBlock
                    {
                        Text = "\u00d7",
                        FontSize = 10.5,
                        Foreground = new SolidColorBrush(Color.FromRgb(0x9A, 0xA4, 0xB8)),
                        VerticalAlignment = VerticalAlignment.Center,
                        Margin = new Thickness(0, 0, 2, 0)
                    });
                    var gainBox = new TextBox
                    {
                        Width = 42,
                        Height = 21,
                        Padding = new Thickness(3, 1, 3, 1),
                        FontSize = 10.5,
                        FontFamily = new FontFamily("Consolas"),
                        VerticalContentAlignment = VerticalAlignment.Center,
                        Text = layer.Gain.ToString("0.###", CultureInfo.InvariantCulture),
                        ToolTip = "Linear mixing gain for this layer (e.g. 1.0, 0.5, -0.5)."
                    };
                    gainBox.LostFocus += delegate
                    {
                        double gv;
                        if (double.TryParse(gainBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out gv) && !double.IsNaN(gv) && !double.IsInfinity(gv))
                        {
                            layer.Gain = gv;
                            OnPreview(this, new RoutedEventArgs());
                        }
                    };
                    gainWrap.Children.Add(gainBox);
                    Grid.SetColumn(gainWrap, 2);
                    g.Children.Add(gainWrap);

                    var editBtn = new Button
                    {
                        Content = sel ? "Editing" : "Edit",
                        Height = 21,
                        MinWidth = 48,
                        Padding = new Thickness(5, 0, 5, 0),
                        FontSize = 10,
                        Margin = new Thickness(0, 0, 3, 0)
                    };
                    editBtn.Click += delegate { SelectEditingLayerSlot(idx); };
                    Grid.SetColumn(editBtn, 3);
                    g.Children.Add(editBtn);

                    var delBtn = new Button
                    {
                        Content = "\u2715",
                        Width = 22,
                        Height = 21,
                        Padding = new Thickness(0),
                        FontSize = 10,
                        ToolTip = "Delete this layer from the stack."
                    };
                    delBtn.Click += delegate
                    {
                        string pErr;
                        SignalRecipe curPanels = BuildPanelsRecipe(out pErr);
                        if (curPanels != null) CommitPanelsIntoChannel(_editingB, curPanels);
                        if (idx >= 0 && idx < root.Layers.Count) root.Layers.RemoveAt(idx);
                        int curEdit = _editingB ? _editingLayerIndexB : _editingLayerIndexA;
                        if (curEdit == idx) curEdit = -1;
                        else if (curEdit > idx) curEdit--;
                        if (_editingB) _editingLayerIndexB = curEdit; else _editingLayerIndexA = curEdit;
                        SignalRecipe nextLoad = (curEdit >= 0 && curEdit < root.Layers.Count) ? root.Layers[curEdit].Recipe : root;
                        LoadChannelIntoFields(nextLoad);
                        RefreshLayerStackUi();
                        OnPreview(this, new RoutedEventArgs());
                    };
                    Grid.SetColumn(delBtn, 4);
                    g.Children.Add(delBtn);

                    rowBorder.Child = g;
                    LayerStackListPanel.Children.Add(rowBorder);
                }
            }
            finally
            {
                _layerUiGuard = false;
            }
        }

        /// <summary>SL-11: save the whole lab state — the A/B pair recipe +
        /// the output assignment + the load — on the proven .enfcap rails
        /// (the recipe rides the header parametrically; one dummy sample
        /// carries the format's body).</summary>
        private void OnSaveState(object sender, RoutedEventArgs e)
        {
            string error;
            SignalRecipe recipe = BuildRecipe(out error);
            if (error == null) error = recipe.Validate();
            if (error != null) { UpdateStatus("save state: fix the recipe first (" + error + ")"); return; }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save lab state",
                Filter = "ENF lab state (*.enfcap)|*.enfcap|All files|*.*",
                FileName = "labstate.enfcap"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var parameters = recipe.ToDict();
                parameters["enf_state"] = true;
                parameters["state_ao1"] = Ao1SourceCombo.SelectedIndex;
                parameters["state_ao2"] = Ao2SourceCombo.SelectedIndex;
                parameters["state_load"] = OutputLoadCombo.SelectedIndex;
                var capture = new CaptureData();
                capture.CreatedUtc = DateTime.UtcNow;
                capture.SampleRateHz = recipe.SampleRateHz;
                capture.Samples = new double[1];   // the body's placeholder — the recipe rides the header
                capture.SourceType = "recipe/" + recipe.Kind.ConfigValue();
                capture.SourceParams = parameters;
                CaptureFile.Save(dialog.FileName, capture);
                UpdateStatus("state saved: " + dialog.FileName + " (the recipe + the assignment + the load)");
            }
            catch (Exception ex)
            {
                UpdateStatus("save state failed: " + ex.Message);
            }
        }

        /// <summary>SL-11: recall a state file — the recipe lands in the
        /// editor (parametrically when the file carries it), the assignment
        /// and the load come back.</summary>
        private void OnRecallState(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Recall lab state",
                Filter = "ENF lab state / capture (*.enfcap)|*.enfcap|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                CaptureData capture = CaptureFile.Load(dialog.FileName);
                bool parametric;
                SignalRecipe recipe = CaptureToRecipe.FromCapture(capture, out parametric);
                if (!parametric)
                {
                    UpdateStatus("recall state: this file carries no recipe (a plain capture) — use To editor for those");
                    return;
                }
                ApplyRecipeToForm(recipe);
                var p = capture.SourceParams;
                if (p != null && Dicts.Get(p, "state_ao1") != null)
                {
                    Ao1SourceCombo.SelectedIndex = Dicts.AsInt(p, "state_ao1", 0);
                    Ao2SourceCombo.SelectedIndex = Dicts.AsInt(p, "state_ao2", 1);
                    OutputLoadCombo.SelectedIndex = Dicts.AsInt(p, "state_load", 0);
                }
                UpdateStatus("state recalled: " + recipe.Describe());
            }
            catch (Exception ex)
            {
                UpdateStatus("recall state failed: " + ex.Message);
            }
        }

        /// <summary>SL-13: the capture → EDITOR rail (the drag-from-scope
        /// one-click): a recipe capture restores its recipe parametrically;
        /// a plain capture becomes the Arbitrary table.</summary>
        private void OnCaptureToEditor(object sender, RoutedEventArgs e)
        {
            if (_loadedCapture == null)
            {
                UpdateStatus("to editor: open a capture first (the Open capture button)");
                return;
            }
            try
            {
                bool parametric;
                SignalRecipe recipe = CaptureToRecipe.FromCapture(_loadedCapture, out parametric);
                if (parametric)
                {
                    ApplyRecipeToForm(recipe);
                    UpdateStatus("capture → editor: the recipe restored parametrically (" +
                        recipe.Describe() + ")");
                }
                else
                {
                    double[] samples = _loadedCapture.Samples;
                    if (samples != null && samples.Length > 0)
                    {
                        LoadArbitraryTable((double[])samples.Clone(), _loadedCapture.SampleRateHz);
                        UpdateStatus("capture → editor: " + Format.Points(samples.Length) +
                            " samples as the Arbitrary table");
                    }
                    else
                    {
                        UpdateStatus("capture → editor: the capture carries no samples");
                    }
                }
            }
            catch (Exception ex)
            {
                UpdateStatus("capture → editor failed: " + ex.Message);
            }
        }

        /// <summary>SL-8: the load selector — only the custom box shows.</summary>
        private void OnOutputLoadChanged(object sender, SelectionChangedEventArgs e)
        {
            if (OutputLoadOhmsBox == null || OutputLevelText == null) return;   // during InitializeComponent
            OutputLoadOhmsBox.Visibility = OutputLoadCombo.SelectedIndex == 2
                ? Visibility.Visible : Visibility.Collapsed;
            UpdateOutputLevelText();
        }

        /// <summary>A conservative bound for the currently edited panel,
        /// never a measured pin level or an RMS/power estimate. Other layers,
        /// channel B, routing and calibration are outside this calculation.</summary>
        private void UpdateOutputLevelText()
        {
            if (OutputLevelText == null || KindCombo == null || OutputLoadCombo == null || OutputLoadOhmsBox == null) return;
            string error;
            SignalRecipe recipe = BuildPanelsRecipe(out error);
            if (error == null && recipe != null) error = recipe.Validate();
            if (error != null)
            {
                OutputLevelText.Text = "Level: fix the definition (" + error + ")";
                return;
            }
            double bound;
            if (!SignalLevelBound.TryPanelBound(recipe, out bound))
            {
                OutputLevelText.Text = "Level: unknown for this panel (noise, layers, unsupported source or invalid values); not measured."
                    + " Routing, other channels and calibration are excluded.";
                return;
            }
            string loadText;
            double loadOhms = 0.0;   // R540: 0 means no declared load (Hi-Z)
            if (OutputLoadCombo.SelectedIndex == 1) { loadText = "50 Ω"; loadOhms = 50.0; }
            else if (OutputLoadCombo.SelectedIndex == 2)
            {
                double custom;
                if (!double.TryParse(OutputLoadOhmsBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out custom)
                    || double.IsNaN(custom) || double.IsInfinity(custom) || custom <= 0.0)
                {
                    OutputLevelText.Text = "Level: the custom load must be finite and positive (ohms).";
                    return;
                }
                loadText = EngineeringFormat.Format(custom, "Ω");
                loadOhms = custom;
            }
            else loadText = "Hi-Z";

            // R540 (SL-06): the effective amplitude is COMPUTED in closed form
            // for the plain sine/AM/DSB/Sum family and labelled as such; every
            // other panel keeps the honest unknown. The bound above is not used
            // as a stand-in for a mean square, and the load power is only a
            // calculation into the load the user declared — never a measurement.
            double rms;
            string powerText;
            if (SignalLevelBound.TryEffectiveRms(recipe, out rms))
            {
                powerText = "effective RMS ≈ " + EngineeringFormat.Format(rms, "V")
                    + " (computed from the recipe, not measured)";
                if (loadOhms > 0.0 && rms > 0.0)
                {
                    double dbm = 10.0 * Math.Log10(rms * rms / (loadOhms * 1e-3));
                    powerText += " · into " + loadText + " ≈ " + dbm.ToString("0.0", CultureInfo.InvariantCulture)
                        + " dBm into the declared load (computed, not measured)";
                }
                else if (loadOhms <= 0.0) powerText += " · dBm needs a declared load";
            }
            else powerText = "RMS/dBm unknown";
            // R668 (SL-06): the sideband fold. R537 taught FM/PM to
            // refuse an instantaneous frequency that reaches Nyquist;
            // AM/DSB-SC/Sum were never asked, and they are the family
            // where the HIGHEST component is not the one on screen. The
            // carrier can sit comfortably below Nyquist while
            // carrier+modulator is above it, and the fold is silent:
            // the level text above stays correct to twelve digits
            // because folding relocates power without losing any.
            string foldText = "";
            try
            {
                double highestHz, foldedHz;
                string foldNote;
                if (SignalLevelBound.TrySidebandFold(recipe, recipe.SampleRateHz,
                        out highestHz, out foldedHz, out foldNote))
                {
                    foldText = "  \u2014 " + foldNote;
                }
            }
            catch (Exception)
            {
            }
            string vpp = bound <= double.MaxValue / 2.0
                ? EngineeringFormat.Format(2.0 * bound, "Vpp") : "unrepresentable";
            OutputLevelText.Text = "Level (edited panel bound, rounded, not measured): |signal| ≈ at most "
                + EngineeringFormat.Format(bound, "V") + " · Vpp bound ≈ " + vpp
                + " · " + loadText + ": " + powerText + " · excludes layers, channel B, routing and calibration"
                + (bound > 10.0 ? " · bound exceeds ±10 V: output may exceed this reference; actual clipping depends on samples and DAC rail." : "")
                + foldText;
        }

        /// <summary>R219 / R176: the per-DAC output assignment — maps AO1 (PA4)
        /// and AO2 (PA5) to Channel A, Channel B, A + B (sum), or Off. Changing
        /// the dropdown never silently mutates the pin until the user clicks
        /// → DAC1 / → DAC2 / → Both + Sync.</summary>
        private void OnOutputAssignmentChanged(object sender, SelectionChangedEventArgs e)
        {
            if (OutputAssignmentText == null) return;   // during InitializeComponent
            if (Ao1SourceCombo == null || Ao2SourceCombo == null) return;
            string ao1 = ((System.Windows.Controls.ComboBoxItem)Ao1SourceCombo.SelectedItem)?.Content?.ToString();
            string ao2 = ((System.Windows.Controls.ComboBoxItem)Ao2SourceCombo.SelectedItem)?.Content?.ToString();
            OutputAssignmentText.Text = "AO1 (PA4) ← " + ao1 + " · AO2 (PA5) ← " + ao2
                + " — nothing pretends to send automatically; click → DAC1 (PA4), → DAC2 (PA5), or → Both + Sync below to program the STM32H743 DAC.";
            UpdateOutputLevelText();
        }

        private bool _boardDacBusy;
        private int _boardSupportedDacCount = 2;

        private void OnRefreshBoardDacCaps(object sender, RoutedEventArgs e)
        {
            var app = Application.Current as App;
            EnfBoardSettings link = app != null && app.Config != null ? app.Config.EnfBoard : null;
            if (Enf.OcsFFT.App.Services.BoardSession.Device == null && link != null && !string.IsNullOrEmpty(link.Port))
            {
                try
                {
                    Enf.OcsFFT.App.Services.BoardSession.EnsureOpen(link);
                }
                catch (Exception) { }
            }
            RefreshBoardDacCapabilities();
        }

        /// <summary>R180: query the connected board's hardware DAC capability
        /// (GET_INFO tags 0x43/0x44 -> DeviceCapabilities.DacChannelCount) so
        /// single-DAC or zero-DAC boards lock out non-existent AO2 hardware controls.</summary>
        private void RefreshBoardDacCapabilities()
        {
            Enf.OcsFFT.Transport.EnfDevice dev = Enf.OcsFFT.App.Services.BoardSession.Device;
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = dev != null ? dev.Capabilities : null;
            _boardSupportedDacCount = SignalLabDacPlanner.SupportedDacChannels(caps);
            if (BoardDacCapabilityBadge != null)
            {
                BoardDacCapabilityBadge.Text = SignalLabDacPlanner.DescribeBoardDacCapability(caps);
                BoardDacCapabilityBadge.Foreground = (_boardSupportedDacCount >= 2 || caps == null)
                    ? new SolidColorBrush(Color.FromRgb(0x7A, 0xC8, 0x20))
                    : new SolidColorBrush(Color.FromRgb(0xFF, 0xB3, 0x47));
            }
            if (Ao1SourceCombo != null) Ao1SourceCombo.IsEnabled = _boardSupportedDacCount >= 1;
            if (Ao2SourceCombo != null) Ao2SourceCombo.IsEnabled = _boardSupportedDacCount >= 2;
            SetBoardDacButtonsEnabled(!_boardDacBusy);
        }

        private void SetBoardDacButtonsEnabled(bool enabled)
        {
            bool hasAo1 = _boardSupportedDacCount >= 1;
            bool hasAo2 = _boardSupportedDacCount >= 2;
            if (SendAo1DacButton != null) SendAo1DacButton.IsEnabled = enabled && hasAo1;
            if (SendAo2DacButton != null) SendAo2DacButton.IsEnabled = enabled && hasAo2;
            if (SendBothSyncDacButton != null) SendBothSyncDacButton.IsEnabled = enabled && hasAo1 && hasAo2;
            if (StopAo1DacButton != null) StopAo1DacButton.IsEnabled = enabled && hasAo1;
            if (StopAo2DacButton != null) StopAo2DacButton.IsEnabled = enabled && hasAo2;
        }

        private int SelectedBoardDacPoints()
        {
            if (BoardDacPointsCombo == null) return 0;
            switch (BoardDacPointsCombo.SelectedIndex)
            {
                case 0: return 0;   // Auto (H743 optimal solver)
                case 1: return 250;
                case 2: return 500;
                case 3: return 1000;
                case 4: return 2000;
                case 5: return 4096;
                default: return SignalLabDacPlanner.DefaultPoints;
            }
        }

        private SignalLabDacRoute SelectedRouteForCombo(ComboBox combo)
        {
            if (combo == null) return SignalLabDacRoute.Off;
            var item = combo.SelectedItem as ComboBoxItem;
            string label = item != null && item.Content != null ? item.Content.ToString() : "";
            SignalLabDacRoute byLabel = SignalLabDacPlanner.RouteFromLabel(label);
            if (byLabel != SignalLabDacRoute.Off || label.IndexOf("Off", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return byLabel;
            }
            return SignalLabDacPlanner.RouteFromComboIndex(combo.SelectedIndex);
        }

        private void OnSendAo1BoardDac(object sender, RoutedEventArgs e)
        {
            UploadBoardDac(true, false);
        }

        private void OnSendAo2BoardDac(object sender, RoutedEventArgs e)
        {
            UploadBoardDac(false, true);
        }

        private void OnSendBothBoardDac(object sender, RoutedEventArgs e)
        {
            UploadBoardDac(true, true);
        }

        private void OnStopAo1BoardDac(object sender, RoutedEventArgs e)
        {
            StopBoardDacPin(0);
        }

        private void OnStopAo2BoardDac(object sender, RoutedEventArgs e)
        {
            StopBoardDacPin(1);
        }

        /// <summary>R700 (his buffer order, default ON): the DAC's internal
        /// output buffer is a SWITCH. 1 = ON (MODE=000, the characterised
        /// buffered path), 0 = OFF (MODE=010, raw R_DAC ≈ 13 kΩ, ~1.7 µs
        /// settle). One reader for every send and for the live toggle.</summary>
        private byte BoardDacBufferMode()
        {
            return (BoardDacBufferCheck != null && BoardDacBufferCheck.IsChecked == true)
                ? (byte)1 : (byte)0;
        }

        private string BoardDacBufferLabel()
        {
            return BoardDacBufferMode() == 0 ? "buffer OFF (MODE=010, R_DAC ~13k)"
                                             : "buffer ON (MODE=000)";
        }

        /// <summary>Flipping the switch while a channel plays applies at once —
        /// the firmware takes a bare channel+buffer frame, so the table, the
        /// pace and the phase never move for a mode change.</summary>
        private void OnBoardDacBufferChanged(object sender, RoutedEventArgs e)
        {
            if (BoardDacStatusText == null) return;      // during InitializeComponent
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.Device;
            if (board == null)
            {
                BoardDacStatusText.Text = "DAC output " + BoardDacBufferLabel()
                    + " — applies to the next upload.";
                return;
            }
            byte mode = BoardDacBufferMode();
            string bufferLabel = BoardDacBufferLabel(); // WPF control: UI thread only
            System.Threading.Tasks.Task.Run(delegate
            {
                string verdict;
                try
                {
                    bool a = board.TrySetDacBuffer(0, mode);
                    bool b = board.TrySetDacBuffer(1, mode);
                    verdict = (a && b)
                        ? "DAC output " + bufferLabel
                            + " on PA4 and PA5 (firmware ACK; pin not measured)."
                        : "DAC output " + bufferLabel
                            + " is set for the next upload (this flash does not take the live switch).";
                }
                catch (Exception ex)
                {
                    verdict = "DAC output " + bufferLabel + " NOT applied — "
                        + ex.Message;
                }
                Dispatcher.BeginInvoke(new Action(delegate { BoardDacStatusText.Text = verdict; }));
            });
        }

        private void UploadBoardDac(bool sendAo1, bool sendAo2)
        {
            if (_boardDacBusy) return;
            string held = Workbench.Current.DisabledReason(WorkbenchInstruments.SignalLab);
            if (held != null)
            {
                BoardDacStatusText.Text = "\u26a0 Signal Lab DAC held down: " + held
                    + " — untick Max performance in the Logic Analyzer to re-enable PA4 / PA5 DAC output.";
                return;
            }

            string recipeError;
            SignalRecipe recipe = BuildRecipe(out recipeError);
            if (recipe == null)
            {
                BoardDacStatusText.Text = "Board DAC refused — recipe invalid: " + (recipeError ?? "unknown error");
                return;
            }

            double vref;
            if (!double.TryParse(BoardDacVrefBox != null ? BoardDacVrefBox.Text : "3.3",
                NumberStyles.Float, CultureInfo.InvariantCulture, out vref) || vref <= 0.1 || vref > 10.0)
            {
                BoardDacStatusText.Text = "Board DAC refused — Vref must be a number in (0.1 .. 10.0] V (e.g. 3.3).";
                return;
            }

            int reqPoints = SelectedBoardDacPoints();
            bool centerHalf = BoardDacCenterCheck != null && BoardDacCenterCheck.IsChecked == true;
            bool zohPrecomp = BoardDacZohCompCheck != null && BoardDacZohCompCheck.IsChecked == true;
            bool an4566Span = BoardDacAn4566Check != null && BoardDacAn4566Check.IsChecked == true;
            bool enforceSeamless = SeamlessLoopCheck == null || SeamlessLoopCheck.IsChecked == true;
            SignalLabMathOp mathOp = SelectedMathOp();

            CalTable activeCal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
            // Plan both requested routes before the worker sends anything.
            // The planner refuses a missing B explicitly; sending must never
            // enable a channel or silently rebuild the user's recipe. IQ is
            // already a dual-output source even without a ChannelB recipe.
            SignalLabDacPlan plan1 = null;
            SignalLabDacPlan plan2 = null;
            if (sendAo1)
            {
                SignalLabDacRoute r1 = SelectedRouteForCombo(Ao1SourceCombo);
                plan1 = SignalLabDacPlanner.PlanWithMath(recipe, r1, mathOp, reqPoints, vref, centerHalf, enforceSeamless, SignalLabDacPlanner.DefaultTimclkHz, activeCal.FindDac(0), zohPrecomp, an4566Span);
                if (!plan1.Ok)
                {
                    BoardDacStatusText.Text = "AO1 (PA4) refused — " + plan1.Refusal;
                    return;
                }
            }
            if (sendAo2)
            {
                SignalLabDacRoute r2 = SelectedRouteForCombo(Ao2SourceCombo);
                plan2 = SignalLabDacPlanner.PlanWithMath(recipe, r2, mathOp, reqPoints, vref, centerHalf, enforceSeamless, SignalLabDacPlanner.DefaultTimclkHz, activeCal.FindDac(1), zohPrecomp, an4566Span);
                if (!plan2.Ok)
                {
                    BoardDacStatusText.Text = "AO2 (PA5) refused — " + plan2.Refusal;
                    return;
                }
            }

            var app = Application.Current as App;
            EnfBoardSettings link = app != null && app.Config != null
                ? app.Config.EnfBoard : new EnfBoardSettings();

            // Capture WPF state on the dispatcher. Reading the checkbox (or
            // its label helper) from the worker throws before any upload.
            byte bufferMode = BoardDacBufferMode();
            string bufferLabel = BoardDacBufferLabel();
            _boardDacBusy = true;
            SetBoardDacButtonsEnabled(false);
            BoardDacStatusText.Text = "Uploading to STM32H743 DAC (" + link.Port + ")\u2026";

            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string verdict;
                bool ok1 = false;
                bool ok2 = false;
                try
                {
                    Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.Device
                        ?? Enf.OcsFFT.App.Services.BoardSession.EnsureOpen(link);
                    Enf.OcsFFT.Core.Devices.DeviceCapabilities liveCaps = board != null ? board.Capabilities : null;
                    if (plan1 != null && !SignalLabDacPlanner.IsHardwareChannelSupported(liveCaps, 0))
                    {
                        throw new InvalidOperationException("Connected board exposes 0 hardware DAC channels — AO1 unavailable.");
                    }
                    if (plan2 != null && !SignalLabDacPlanner.IsHardwareChannelSupported(liveCaps, 1))
                    {
                        throw new InvalidOperationException("Connected board exposes only "
                            + SignalLabDacPlanner.SupportedDacChannels(liveCaps)
                            + " hardware DAC channel — AO2 (Channel 2) hardware output is unavailable on this board.");
                    }
                    var parts = new List<string>();
                    if (plan1 != null)
                    {
                        Enf.OcsFFT.Transport.EnfDacEcho e1 = board.SetDacWaveform(
                            0, plan1.Codes, plan1.ClockPlan.Psc, plan1.ClockPlan.Arr, plan1.TargetLoopHz,
                            bufferMode);   // R700b: the switch rides the config frame
                        ok1 = e1.Received == e1.Points;
                        parts.Add("PA4 RUNNING per firmware (" + plan1.Summary + ")");
                    }
                    if (plan2 != null)
                    {
                        Enf.OcsFFT.Transport.EnfDacEcho e2 = board.SetDacWaveform(
                            1, plan2.Codes, plan2.ClockPlan.Psc, plan2.ClockPlan.Arr, plan2.TargetLoopHz,
                            bufferMode);   // R700b: the switch rides the config frame
                        ok2 = e2.Received == e2.Points;
                        parts.Add("PA5 RUNNING per firmware (" + plan2.Summary + ")");
                    }
                    if (plan1 != null && plan2 != null)
                    {
                        int syncMask = board.SetDacSync();
                        parts.Add("SYNC mask=" + syncMask + " (tables reset; timers enabled back-to-back, physical phase not measured)");
                    }
                    verdict = "Board DAC ACK (" + bufferLabel + "; PA4/PA5 voltage NOT measured): "
                        + string.Join("  |  ", parts.ToArray());
                }
                catch (Exception ex)
                {
                    verdict = "Board DAC upload failed: " + ex.Message;
                }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _boardDacBusy = false;
                    RefreshBoardDacCapabilities();
                    if (ok1 && plan1 != null)
                    {
                        Enf.OcsFFT.App.Services.ScopeTapHub.ReportAwgLive(
                            0, plan1.ClockPlan.Fout, plan1.ClockPlan.Path == "exact");
                    }
                    if (ok2 && plan2 != null)
                    {
                        Enf.OcsFFT.App.Services.ScopeTapHub.ReportAwgLive(
                            1, plan2.ClockPlan.Fout, plan2.ClockPlan.Path == "exact");
                    }
                    BoardDacStatusText.Text = verdict;
                }));
            });
        }

        private void StopBoardDacPin(int channel)
        {
            if (_boardDacBusy) return;
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.BoardSession.Device;
            if (board == null)
            {
                BoardDacStatusText.Text = "Board DAC: session is not open — nothing playing on "
                    + (channel == 0 ? "PA4" : "PA5") + ".";
                return;
            }
            _boardDacBusy = true;
            SetBoardDacButtonsEnabled(false);
            string pinLabel = channel == 0 ? "DAC1 (PA4)" : "DAC2 (PA5)";
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string verdict;
                try
                {
                    board.SetDacStop(channel);
                    verdict = "Board DAC: " + pinLabel + " parked cleanly.";
                }
                catch (Exception ex)
                {
                    verdict = "Board DAC stop failed (" + pinLabel + "): " + ex.Message;
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _boardDacBusy = false;
                    SetBoardDacButtonsEnabled(true);
                    BoardDacStatusText.Text = verdict;
                }));
            });
        }

        /// <summary>Swap the preview between the time view (YT, the
        /// default) and the Lissajous view (XY: AO1 on X, AO2 on Y — the
        /// phase-relationship instrument). The V/div selector pins the YT
        /// axis only, so it disables in XY; XY needs BOTH analog channels —
        /// a single-channel recipe switches back to YT with an honest
        /// notice (never a fake empty plot).</summary>
        /// <summary>R719 (F-33): whether CH B was ALREADY enabled when the user
        /// entered XY. OnXyToggle enables B silently (the XY view is
        /// meaningless without it) but never said so on the way out, so the
        /// recipe kept a second channel the user never asked for — changing
        /// Describe(), the DAC route selection and the pair hand-off, with the
        /// only clue being an enabled panel.</summary>
        private bool _chanBWasEnabledBeforeXy;

        private void SetDisplayMode(bool xy)
        {
            if (xy && !_xyMode)
            {
                // entering XY: remember whether B was the user's own choice
                _chanBWasEnabledBeforeXy = ChanBEnable != null
                    && ChanBEnable.IsChecked == true;
            }
            else if (!xy && _xyMode && !_chanBWasEnabledBeforeXy)
            {
                // R719 (F-33): leaving XY restores what the user had. The
                // restore is SAID in the status line, never silent, and it
                // suppresses the auto-preview exactly as the enable did.
                if (ChanBEnable != null && ChanBEnable.IsChecked == true)
                {
                    _suppressAutoPreview = true;
                    try
                    {
                        ChanBEnable.IsChecked = false;
                    }
                    finally
                    {
                        _suppressAutoPreview = false;
                    }
                    UpdateEditingSelector();
                    UpdateValidation();
                    UpdateStatus("Left XY: Signal 2 was enabled only for the XY view — disabled again.");
                }
            }
            _xyMode = xy;
            // R219: the themed segmented pair (no stock ToggleButton chrome)
            PaintSegment(YtButton, !xy);
            PaintSegment(XyButton, xy);
            PreviewChart.Visibility = xy ? Visibility.Collapsed : Visibility.Visible;
            XyChart.Visibility = xy ? Visibility.Visible : Visibility.Collapsed;
            VdivCombo.IsEnabled = !xy;
            if (xy)
            {
                XyChart.SetAxisStyle("AO1 (V)", "AO2 (V)", Enf.OcsFFT.Charting.Views.AxisTickStyle.Si, Enf.OcsFFT.Charting.Views.AxisTickStyle.Si);
                UpdateStatus("XY view: AO1 on X, AO2 on Y - needs Channel B "
                    + "(wheel/rubber-band zoom sticks; double-click fits).");
            }
        }

        private void OnPreviewFit(object sender, RoutedEventArgs e)
        {
            var active = _xyMode ? XyChart : PreviewChart;
            if (active != null) active.ZoomExtents();
        }

        private void OnPreviewZoomIn(object sender, RoutedEventArgs e)
        {
            var active = _xyMode ? XyChart : PreviewChart;
            if (active != null) active.ZoomIn();
        }

        private void OnPreviewZoomOut(object sender, RoutedEventArgs e)
        {
            var active = _xyMode ? XyChart : PreviewChart;
            if (active != null) active.ZoomOut();
        }

        /// <summary>True when the recipe can drive the XY view (both
        /// analog channels). A single-channel recipe in XY mode falls back
        /// to YT with an honest notice.</summary>
        private bool EnsureXyUsable(SignalRecipe recipe)
        {
            if (!_xyMode) return true;
            if (recipe.ChannelB != null) return true;
            SetDisplayMode(false);
            PreviewStatus.Text = "XY needs Channel B (two analog channels) - "
                + "switched back to the time view.";
            return false;
        }

        /// <summary>SL-2: the live speaker level — a mid-play edit lands
        /// on the next chunk (the engine applies it at WRITE time). A
        /// non-numeric box is ignored here; Play validates it loudly.</summary>
        private void OnSpeakerLevelChanged(object sender, TextChangedEventArgs e)
        {
            if (_speakerEngine == null) return;
            double percent;
            if (double.TryParse(SpeakerLevelBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out percent)
                && percent >= 0 && percent <= 400)
            {
                _speakerEngine.Level = percent / 100.0;
            }
        }

        /// <summary>R215 (ENF: "a V/div selector — shrink/grow the amplitude
        /// scale for different signals"): the scope-style vertical
        /// sensitivity. 'auto' = fit the data (the old behaviour); a rung
        /// pins the Y axis to 8 divisions, zero-centred, and it STICKS
        /// (Y auto-range off — the zoom/pan rules are unchanged). Both
        /// analog traces share the scale (the coupled-vertical v1; the
        /// axis title carries the unit).</summary>
        private void OnVdivChanged(object sender, SelectionChangedEventArgs e)
        {
            if (PreviewChart == null) return;   // during InitializeComponent
            int index = VdivCombo.SelectedIndex;
            if (index <= 0)
            {
                PreviewChart.SetAxisAutoRange(false, true);
                return;
            }
            double vdiv = VdivLadder[index - 1];
            PreviewChart.SetAxisAutoRange(true, false);
            PreviewChart.SetYRange(-4.0 * vdiv, 4.0 * vdiv);
        }

        /// <summary>R214 (ENF's machine feedback — "no separation between
        /// analog ch1/ch2"): the preview legend. Colored chips name the
        /// drawn traces — AO1 orange / AO2 cyan / the sum green — exactly
        /// the trace colours SimpleLineChart draws, shown only while the
        /// corresponding line carries data.</summary>
        private void ShowChannelLegend(bool ao1, bool ao2, bool sum)
        {
            LegendAo1.Visibility = ao1 ? Visibility.Visible : Visibility.Collapsed;
            LegendAo2.Visibility = ao2 ? Visibility.Visible : Visibility.Collapsed;
            LegendSum.Visibility = sum ? Visibility.Visible : Visibility.Collapsed;
        }

        // ==================================================================
        // R184: Calibration sync + Signal Lab <-> Arb Wave Editor hand-off
        // ==================================================================

        private void OnLabBoardCalibrationChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(new Action(SyncLabCalibrationUi));
        }

        private void SyncLabCalibrationUi()
        {
            CalTable cal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
            if (BoardDacVrefBox != null)
                BoardDacVrefBox.Text = cal.EffectiveVrefVolts.ToString("0.0000", CultureInfo.InvariantCulture);
            if (BoardDacCalBadge != null)
            {
                BoardDacCalBadge.Text = "Metro: " + cal.ProvenanceBadge;
                BoardDacCalBadge.Foreground = cal.IsCalibrated
                    ? new SolidColorBrush(Color.FromRgb(46, 204, 113))
                    : (Brush)TryFindResource("Brush.TextDim");
            }
        }

        // R719 (F-28): the editor is owned by THIS window, not discovered by
        // enumerating every window in the application. Enumeration returned
        // an editor created by the FIRST Signal Lab instance — wrong Owner,
        // wrong rendering profile — so closing the second Signal Lab left it
        // behind while closing the first took it away.
        private ArbWaveEditorWindow _arbEditor;

        private ArbWaveEditorWindow AcquireArbEditorWindow()
        {
            if (_arbEditor == null || !_arbEditor.IsLoaded)
            {
                ArbWaveEditorWindow created = new ArbWaveEditorWindow(_profile) { Owner = this.Owner ?? this };
                created.Closed += delegate { if (ReferenceEquals(_arbEditor, created)) _arbEditor = null; };
                _arbEditor = created;
            }
            else
            {
                _arbEditor.Owner = this.Owner ?? this;
            }
            return _arbEditor;
        }

        private void OnSendToArbEditor(object sender, RoutedEventArgs e)
        {
            string err;
            SignalRecipe recipe = BuildRecipe(out err);
            if (recipe == null)
            {
                UpdateStatus("Arb Editor hand-off refused — " + (err ?? "invalid recipe"));
                return;
            }
            SignalLabDacRoute route = _editingB && (recipe.ChannelB != null || recipe.Kind == SignalRecipeKind.Iq)
                ? SignalLabDacRoute.ChannelB
                : SignalLabDacRoute.ChannelA;
            int pts = SelectedBoardDacPoints();
            bool seamless = SeamlessLoopCheck == null || SeamlessLoopCheck.IsChecked == true;
            double fsHz, loopHz;
            string synthErr, verdict;
            // R719 (F-08): the plan's OWN clip/seam verdict comes back with
            // the table and rides the status line and the source note. It
            // used to be computed and thrown away here, while the sentence
            // claimed success unconditionally.
            double[] table = SignalLabDacPlanner.SynthesizeEditorTable(recipe, route, SelectedMathOp(), pts, seamless,
                out fsHz, out loopHz, out synthErr, out verdict);
            if (table == null)
            {
                UpdateStatus("Arb Editor hand-off refused — " + synthErr);
                return;
            }
            ArbWaveEditorWindow editor;
            try
            {
                editor = AcquireArbEditorWindow();
                // R719 (F-27): LoadExternalWave CAN refuse (empty table, a
                // non-positive or non-finite rate). Reporting success before
                // it returned made a refusal look like a hand-off.
                editor.LoadExternalWave(table, fsHz, "Signal Lab ("
                    + (route == SignalLabDacRoute.ChannelB ? "Signal 2" : "Signal 1")
                    + ", f0=" + loopHz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz)"
                    + (string.IsNullOrEmpty(verdict) ? "" : " · " + verdict));
            }
            catch (Exception ex)
            {
                UpdateStatus("Arb Editor hand-off failed — " + ex.Message);
                return;
            }
            editor.Show();
            editor.Activate();
            bool isSeamless = LoopSeam.IsSeamless(table);
            UpdateStatus("Opened " + table.Length.ToString("N0", CultureInfo.InvariantCulture)
                + (isSeamless ? "-pt seamless period" : "-pt period (open seam)")
                + " in Arb Wave Editor"
                + (string.IsNullOrEmpty(verdict) ? "" : " · " + verdict) + ".");
        }

        private void OnSendPairToArbEditor(object sender, RoutedEventArgs e)
        {
            if (ChanBEnable != null && ChanBEnable.IsChecked != true)
                ChanBEnable.IsChecked = true;
            string err;
            SignalRecipe recipe = BuildRecipe(out err);
            if (recipe == null)
            {
                UpdateStatus("Arb Editor pair hand-off refused — " + (err ?? "invalid recipe"));
                return;
            }
            int pts = SelectedBoardDacPoints();
            bool seamless = SeamlessLoopCheck == null || SeamlessLoopCheck.IsChecked == true;
            double fsA, loopA, fsB, loopB;
            string errA, errB;
            double[] tableA = SignalLabDacPlanner.SynthesizeEditorTable(recipe, SignalLabDacRoute.ChannelA, SelectedMathOp(), pts, seamless, out fsA, out loopA, out errA);
            double[] tableB = SignalLabDacPlanner.SynthesizeEditorTable(recipe, SignalLabDacRoute.ChannelB, SelectedMathOp(), pts, seamless, out fsB, out loopB, out errB);
            if (tableA == null || tableB == null)
            {
                UpdateStatus("Arb Editor pair hand-off refused — " + (errA ?? errB ?? "dual synthesis failed"));
                return;
            }
            ArbWaveEditorWindow editor;
            try
            {
                editor = AcquireArbEditorWindow();
                editor.LoadExternalPair(tableA, fsA, tableB, fsB, "Signal Lab Pair");
            }
            catch (Exception ex)
            {
                UpdateStatus("Arb Editor pair hand-off failed — " + ex.Message);
                return;
            }
            editor.Show();
            editor.Activate();
            // R719 (F-09): both rates, named. The two tables are synthesised
            // independently; nothing upstream requires one clock, so a pair
            // at two rates must not look like a matched pair on screen.
            bool ratesMatch = Math.Abs(fsA - fsB) <= 1e-9 * Math.Max(Math.Abs(fsA), Math.Abs(fsB));
            string pairWarn = !ratesMatch
                ? " (warning: NOT time-aligned — A @ " + Format.Points((int)Math.Min(int.MaxValue, fsA))
                    + " S/s, B @ " + Format.Points((int)Math.Min(int.MaxValue, fsB)) + " S/s; the XY view refuses two clocks)"
                : (tableA.Length != tableB.Length ? " (warning: lengths differ)" : "");
            UpdateStatus("Opened Signal 1 (" + tableA.Length.ToString("N0", CultureInfo.InvariantCulture) + " pts @ "
                + Format.Points((int)Math.Min(int.MaxValue, fsA)) + " S/s) + Signal 2 ("
                + tableB.Length.ToString("N0", CultureInfo.InvariantCulture) + " pts @ "
                + Format.Points((int)Math.Min(int.MaxValue, fsB)) + " S/s) in Arb Wave Editor" + pairWarn + ".");
        }

        private bool TryBuildSimExportText(out string formatted, out string suggestedExt, out string statusSummary)
        {
            formatted = null;
            suggestedExt = ".txt";
            statusSummary = "";

            string recipeErr;
            SignalRecipe recipe = BuildRecipe(out recipeErr);
            if (recipe == null)
            {
                statusSummary = "Recipe invalid: " + (recipeErr ?? "unknown error");
                return false;
            }

            int count;
            if (!int.TryParse(SimExportCountBox != null ? SimExportCountBox.Text.Trim() : "1024",
                NumberStyles.Integer, CultureInfo.InvariantCulture, out count) || count < 8 || count > 2000000)
            {
                statusSummary = "Samples (N) must be an integer between 8 and 2,000,000.";
                return false;
            }

            int wordBits = 16, fracBits = 15;
            if (!int.TryParse(SimExportWordBitsBox != null ? SimExportWordBitsBox.Text.Trim() : "16",
                NumberStyles.Integer, CultureInfo.InvariantCulture, out wordBits) || wordBits < 2 || wordBits > 48)
            {
                statusSummary = "Word bits must be between 2 and 48.";
                return false;
            }
            if (!int.TryParse(SimExportFracBitsBox != null ? SimExportFracBitsBox.Text.Trim() : "15",
                NumberStyles.Integer, CultureInfo.InvariantCulture, out fracBits) || fracBits < 0 || fracBits > 46)
            {
                statusSummary = "Frac bits must be between 0 and 46.";
                return false;
            }

            double[] ch1;
            double[] ch2 = null;
            int srcIdx = SimExportSourceCombo != null ? SimExportSourceCombo.SelectedIndex : 0;
            try
            {
                if (srcIdx == 0)
                {
                    ch1 = SignalFactory.Create(recipe).Generate(count);
                }
                else if (srcIdx == 1 || srcIdx == 2 || srcIdx == 3 || srcIdx == 4)
                {
                    if (recipe.ChannelB == null && recipe.Kind != SignalRecipeKind.Iq)
                    {
                        if (srcIdx == 1 || srcIdx == 2 || srcIdx == 3)
                        {
                            statusSummary = "Enable CH2 (Signal 2) first for CH2 / Dual / Math export.";
                            return false;
                        }
                        ch1 = SignalFactory.Create(recipe).Generate(count);
                        ch2 = new double[count]; // Q = 0 for real-only XFFT stimulus
                    }
                    else
                    {
                        DualChannelSource dual = SignalFactory.CreatePair(recipe);
                        double[][] pair = dual.GeneratePair(count);
                        ch1 = pair[0];
                        ch2 = pair[1];
                        if (srcIdx == 1)
                        {
                            ch1 = ch2;
                            ch2 = null;
                        }
                        else if (srcIdx == 3)
                        {
                            ch1 = SignalLabDacPlanner.ComputeMath(ch1, ch2, SelectedMathOp());
                            ch2 = null;
                        }
                    }
                }
                else
                {
                    ch1 = SignalFactory.Create(recipe).Generate(count);
                }
            }
            catch (Exception ex)
            {
                statusSummary = "Synthesis failed: " + ex.Message;
                return false;
            }

            string delim = ",";
            switch (SimExportDelimCombo != null ? SimExportDelimCombo.SelectedIndex : 0)
            {
                case 1: delim = " "; break;
                case 2: delim = "\t"; break;
                case 3: delim = ";"; break;
                case 4: delim = "|"; break;
                default: delim = ","; break;
            }

            SimNumberFormat numFmt = SimNumberFormat.Float;
            switch (SimExportNumCombo != null ? SimExportNumCombo.SelectedIndex : 0)
            {
                case 1: numFmt = SimNumberFormat.DecimalInt; break;
                case 2: numFmt = SimNumberFormat.QFixed; break;
                case 3: numFmt = SimNumberFormat.Hex; break;
                case 4: numFmt = SimNumberFormat.BinaryInt; break;
                default: numFmt = SimNumberFormat.Float; break;
            }

            SimExportFileFormat fmt = SimExportFileFormat.PlainColumn;
            switch (SimExportFormatCombo != null ? SimExportFormatCombo.SelectedIndex : 0)
            {
                case 0: fmt = SimExportFileFormat.PlainColumn; suggestedExt = ".txt"; break;
                case 1: fmt = SimExportFileFormat.CsvTwoColumn; suggestedExt = ".csv"; break;
                case 2: fmt = SimExportFileFormat.VerilogMemory; numFmt = SimNumberFormat.Hex; suggestedExt = ".mem"; break;
                case 3: fmt = SimExportFileFormat.VerilogMemory; numFmt = SimNumberFormat.BinaryInt; suggestedExt = ".mem"; break;
                case 4: fmt = SimExportFileFormat.XilinxCoe; suggestedExt = ".coe"; break;
                case 5: fmt = SimExportFileFormat.VivadoXfftPackedHex; suggestedExt = ".mem"; break;
                case 6: fmt = SimExportFileFormat.VhdlArray; suggestedExt = ".vhd"; break;
                case 7: fmt = SimExportFileFormat.CHeaderArray; suggestedExt = ".h"; break;
                case 8: fmt = SimExportFileFormat.MatlabLoad; suggestedExt = ".txt"; break;
            }

            // R719 (F-12): REFUSE the impossible pair instead of substituting.
            // The IQ (packed-XFFT) source needs both columns; asking for a
            // single-column text/CSV/COE/.mem file used to be silently
            // rewritten to packed hex, so the user's "Plain column" choice was
            // neither honoured nor refused and the dialog's own default name
            // and extension changed under them after they pressed Export.
            // F-31: every supported extension stays listed in the dialog (the
            // filter is built from the full set below), so the requested
            // format is always a visible choice.
            if (srcIdx == 4 && fmt != SimExportFileFormat.CsvMultiColumn
                && fmt != SimExportFileFormat.CsvTwoColumn
                && fmt != SimExportFileFormat.VhdlArray
                && fmt != SimExportFileFormat.CHeaderArray)
            {
                statusSummary = "The IQ (packed-XFFT) source carries TWO columns — choose a dual-column CSV, a VHDL array or a C header. The single-column formats cannot describe it.";
                return false;
            }

            var opt = new SignalExportOptions
            {
                Format = fmt,
                Delimiter = delim,
                NumFmt = numFmt,
                FpFmt = new FixedPointFormat { WordBits = wordBits, FractionalBits = fracBits, Signed = true },
                IncludeIndex = true,
                UseTimeAxis = SimExportTimeCheck != null && SimExportTimeCheck.IsChecked == true,
                IncludeHeader = SimExportHeaderCheck == null || SimExportHeaderCheck.IsChecked == true,
                SampleRateHz = recipe.SampleRateHz
            };

            double[][] cols = (ch2 != null && (srcIdx == 2 || srcIdx == 4)) ? new[] { ch1, ch2 } : new[] { ch1 };
            if (fmt == SimExportFileFormat.CsvTwoColumn && cols.Length > 1)
                opt.Format = SimExportFileFormat.CsvMultiColumn;

            formatted = SimDataExporter.ExportMulti(cols, opt);
            statusSummary = count.ToString("N0", CultureInfo.InvariantCulture) + " samples @ "
                + recipe.SampleRateHz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz ("
                + opt.Format + ", " + opt.NumFmt + ")";
            return true;
        }

        private void OnExportSimData(object sender, RoutedEventArgs e)
        {
            string text, ext, summary;
            if (!TryBuildSimExportText(out text, out ext, out summary))
            {
                if (SimExportStatusText != null) SimExportStatusText.Text = summary;
                return;
            }

            var dlg = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Export Signal Vector for Vivado / MATLAB / Simulation",
                DefaultExt = ext,
                FileName = "signal_stimulus" + ext,
                // R719 (F-31): the filter is the FULL supported set, with the
                // chosen one first — the old string led with `ext` alone, so a
                // dialog opened for a `.csv` request could not offer `.csv` at
                // all after the IQ branch rewrote the extension.
                Filter = "Chosen format (*" + ext + ")|*" + ext
                    + "|All supported|*.txt;*.csv;*.mem;*.coe;*.vhd;*.h"
                    + "|Text (*.txt)|*.txt|CSV (*.csv)|*.csv|Vivado Memory (*.mem)|*.mem|Xilinx COE (*.coe)|*.coe|VHDL (*.vhd)|*.vhd|C Header (*.h)|*.h|All files (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            // R719 (F-11): the write had no boundary at all. A read-only
            // target, a file open in another editor, a full disk or a
            // vanished network drive threw out of the Click handler and took
            // the window down AFTER the user had chosen a path. The
            // clipboard half was already guarded; this is its twin.
            try
            {
                File.WriteAllText(dlg.FileName, text, new UTF8Encoding(false));
            }
            catch (Exception ex)
            {
                if (SimExportStatusText != null)
                    SimExportStatusText.Text = "Save failed (" + dlg.FileName + "): " + ex.Message;
                return;
            }
            if (SimExportStatusText != null)
                SimExportStatusText.Text = "Saved " + summary + " -> " + Path.GetFileName(dlg.FileName);
        }

        private void OnCopySimData(object sender, RoutedEventArgs e)
        {
            string text, ext, summary;
            if (!TryBuildSimExportText(out text, out ext, out summary))
            {
                if (SimExportStatusText != null) SimExportStatusText.Text = summary;
                return;
            }
            try
            {
                Clipboard.SetText(text);
                if (SimExportStatusText != null)
                    SimExportStatusText.Text = "Copied " + summary + " to clipboard.";
            }
            catch (Exception ex)
            {
                if (SimExportStatusText != null)
                    SimExportStatusText.Text = "Clipboard copy failed: " + ex.Message;
            }
        }

        private void OnSendToDspLab(object sender, RoutedEventArgs e)
        {
            string recipeErr;
            SignalRecipe recipe = BuildRecipe(out recipeErr);
            if (recipe == null)
            {
                if (SimExportStatusText != null) SimExportStatusText.Text = "Recipe invalid: " + (recipeErr ?? "unknown error");
                return;
            }
            int count;
            if (!int.TryParse(SimExportCountBox != null ? SimExportCountBox.Text.Trim() : "1024",
                NumberStyles.Integer, CultureInfo.InvariantCulture, out count) || count < 16 || count > 262144)
            {
                if (SimExportStatusText != null) SimExportStatusText.Text = "Sample count must be an integer between 16 and 262144.";
                return;
            }

            int srcIdx = SimExportSourceCombo != null ? SimExportSourceCombo.SelectedIndex : 0;
            bool hasPair = recipe.ChannelB != null || recipe.Kind == SignalRecipeKind.Iq;
            if (srcIdx == 1 && !hasPair)
            {
                if (SimExportStatusText != null) SimExportStatusText.Text = "CH B is not enabled in the current recipe.";
                return;
            }

            try
            {
                double[] ch1;
                double[] ch2 = null;
                if (hasPair && (srcIdx == 1 || srcIdx == 2 || srcIdx == 3 || srcIdx == 4))
                {
                    DualChannelSource dual = SignalFactory.CreatePair(recipe);
                    double[][] pair = dual.GeneratePair(count);
                    ch1 = pair[0];
                    ch2 = pair[1];
                    if (srcIdx == 1) { ch1 = ch2; ch2 = null; }
                    else if (srcIdx == 3) { ch1 = SignalLabDacPlanner.ComputeMath(ch1, ch2, SelectedMathOp()); ch2 = null; }
                }
                else
                {
                    ch1 = SignalFactory.Create(recipe).Generate(count);
                }

                Services.DspLabBridge.PublishStimulus(ch1, ch2, recipe.SampleRateHz,
                    "Signal Lab · " + recipe.Kind + " (" + count.ToString(CultureInfo.InvariantCulture) + " pts)");
                Services.DspLabBridge.RequestOpenInstrument(WorkbenchInstruments.DspLab);
                if (SimExportStatusText != null)
                {
                    // R719 (F-55): name the SOURCE that was sent. The refusal
                    // for a missing CH B is already loud; this closes the
                    // other half — the success line used to read identically
                    // whether it carried Signal 1, Signal 2 or the math.
                    string sentWhat = srcIdx == 1 ? "CH2"
                        : srcIdx == 3 ? ("Math (" + MathOpShortName(SelectedMathOp()) + ")")
                        : srcIdx == 2 ? "Both CH1+CH2"
                        : srcIdx == 4 ? "Both CH1+CH2"
                        : "CH1";
                    SimExportStatusText.Text = "Sent " + sentWhat + " · "
                        + count.ToString("N0", CultureInfo.InvariantCulture) + " samples @ "
                        + recipe.SampleRateHz.ToString("0.###", CultureInfo.InvariantCulture) + " Hz to DSP Lab.";
                }
            }
            catch (Exception ex)
            {
                if (SimExportStatusText != null) SimExportStatusText.Text = "Send to DSP Lab failed: " + ex.Message;
            }
        }

        private void OnRunSigLabAa3Twin(object sender, RoutedEventArgs e)
        {
            bool twin = Aa3TwinCheck != null && Aa3TwinCheck.IsChecked == true;
            bool fault = Aa3FaultCheck != null && Aa3FaultCheck.IsChecked == true;
            var conv = Enf.OcsFFT.Core.Signals.DspPhaseAA1FrontierEngine.RunConvolutionStepperAndRocAa1(0.65, true, fault ? 1.05 : 0.72);
            string audit = Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine.RunBenchStandardAudit("SignalLab", twin, fault, 2e6, 50e3);
            if (EditingLayerStatusText != null)
                EditingLayerStatusText.Text = "[AA3 SignalLab] BIBO=" + conv.IsBiboStable + " | " + audit;
        }
    }
}
