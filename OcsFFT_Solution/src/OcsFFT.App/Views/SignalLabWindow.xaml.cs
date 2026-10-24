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
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Units;
using Enf.OcsFFT.Core.Signals;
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

        private const int PreviewSamples = 65536;

        private readonly PerformanceProfile _profile;
        private readonly ObservableCollection<ToneRow> _tones = new ObservableCollection<ToneRow>();
        private readonly DispatcherTimer _playTimer;
        private readonly DispatcherTimer _rackPlayTimer;   // R220: the digital section's own

        private ISampleSource _playSource;
        private DualChannelSource _playPair;     // R165 (G9): dual play
        private bool _playPairSum;
        private CaptureBuffer _recordBuffer;
        private Border[] _presetChips;   // R76: the preset recipe chips

        private CaptureSnapshot _recordedSnapshot;
        private SignalRecipe _recordedRecipe;
        private CaptureData _loadedCapture;
        private bool _playing;
        // R212 (SL-1): the 16-line digital output rack (latch / PWM per line).
        private readonly OutputLineConfig[] _rackConfigs = OutputRack.DefaultConfigs();

        // R214 (ENF's machine feedback — "the digital LEDs don't respond"):
        // the LED now answers at every stage. IDLE shows the CONFIGURED
        // level (latch state / PWM duty) the moment a knob changes;
        // STREAMING shows the MEASURED level of the tick's words — a
        // duty-weighted glow, immune to the last-word aliasing that made
        // fast PWM lines look dead. The brushes are quantised to 17 steps
        // and frozen once; the last-step cache keeps unchanged LEDs out of
        // the WPF property system entirely (perf wave 1).
        private int[] _rackHighCounts = new int[0];
        private int[] _rackLedLastStep = new int[0];
        private static readonly Brush[] RackLevelBrushes = BuildRackLevelBrushes();

        /// <summary>The LED's always-visible ring (frozen once).</summary>
        private static readonly Brush RackLedRingBrush = MakeFrozenBrush(0x6A, 0x6A, 0x75);

        private static Brush MakeFrozenBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        /// <summary>The LED level ramp, dark → full green, 17 frozen steps.
        /// A fresh brush per LED per tick was avoidable garbage; one step of
        /// 1/16 is far below what a 12 px LED can express anyway.</summary>
        private static Brush[] BuildRackLevelBrushes()
        {
            var brushes = new Brush[17];
            brushes[0] = new SolidColorBrush(Color.FromRgb(0x33, 0x33, 0x3A));
            brushes[0].Freeze();
            for (int step = 1; step <= 16; step++)
            {
                byte r = (byte)(0x24 + (0x50 - 0x24) * step / 16);
                byte g = (byte)(0x50 + (0xE8 - 0x50) * step / 16);
                byte b = (byte)(0x28 + (0x40 - 0x28) * step / 16);
                var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
                brush.Freeze();
                brushes[step] = brush;
            }
            return brushes;
        }

        // R214 (perf wave 1): the play loop's sum reuses one scratch buffer
        // instead of allocating per tick — AppendStream copies what it
        // takes, so nothing downstream holds the reference.
        private double[] _sumScratch;

        // SL-2 (R216, ENF's explicit want): the speaker audition — the
        // engine owns every drop of math (mirror-pinned); WaveOutSpeaker
        // is the thin winmm pump. Null = chart-only play.
        private SpeakerEngine _speakerEngine;
        private WaveOutSpeaker _speaker;

        // R217: the rack trace rides the play stream (the words, drawn).
        // R220: the DIGITAL section's OWN playback (the separation round) —
        // the analog tick never touches the rack anymore; this timer, its
        // engine and its timed-run state belong to the digital command row
        // inside the DIGITAL TIMING expander.
        private double _rackRate;
        private OutputRack _rackEngine;
        private bool _rackPlaying;
        private bool _rackTimedActive;
        private long _rackTimedRemaining;
        private long _rackTimedTotal;
        private double _rackTimedSeconds;
        private DateTime _rackLastWordUi;      // the word readout throttle (perf)
        private string _rackLastWordText;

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
        private Border[] _rackLeds;                // per-line live level indicators
        private TextBox[] _rackFreqBoxes;
        private TextBox[] _rackDutyBoxes;
        private CheckBox[] _rackLatchToggles;

        // Stage 3.8: annotations of the CURRENT capture (recorded or loaded)
        // + which context they belong to. They never leak from one capture
        // into another: the target flips on record/open.
        private CaptureAnnotations _annotations = new CaptureAnnotations();
        private string _annotationsTarget;               // "recorded" | "loaded" | null
        private readonly List<string> _annDisplay = new List<string>();
        private string _previewShows;                    // "recipe" | "recorded" | "loaded" | null

        public SignalLabWindow(PerformanceProfile profile)
        {
            InitializeComponent();

            // R199 (wave 2): titled axes + SI ticks. R214 (ENF's machine
            // feedback — "the Y axis grows big, nothing is legible in it"):
            // BOTH axes in SI now — the Y axis was Plain, which prints
            // sub-mV ticks as bare "0"s, and it carried no unit. The unit
            // rides the title (the R211 constitution: standard units on
            // every axis). R215: the ▲▼ toolbar buttons are GONE (ENF's
            // call — "they are no use"); the vertical control is the
            // V/div selector below (PanY stays as chart API, unused here).
            PreviewChart.SetAxisStyle("Time (s)", "Amplitude (V)",
                AxisTickStyle.Si, AxisTickStyle.Si);
            PreviewChart.AutoStickyZoom = true;
            PreviewZoomBar.Target = PreviewChart;


            // R71: the editor column docks LEFT by default (the scope/FFT panel
            // pattern); the preview chart owns the window centre.
            SetEditorDock(EditorDockSide.Left);

            // Stage 7.0: the zoom toolbar over the preview chart (its
            // target is set once, with the axis style above).
            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced, HardwareCapabilities.Detect());

            _tones.Add(new ToneRow());
            ToneList.ItemsSource = _tones;

            // R219: channel B starts as the classic default pair tone (a
            // full Tones recipe now, not three boxes); the A stash is born
            // on the first BuildRecipe. The view segment starts on YT.
            _recipeB = DefaultChannelB(48000);
            PaintSegment(YtButton, true);
            PaintSegment(XyButton, false);

            // R219: the digital view states its axis basis (X = seconds SI,
            // Y = logic level per lane D0..D15 — see the options row text).
            RackTraceChart.SetTimeAxisTitle("Time (s)");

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

            // R220: the digital section's own tick — same pacing law, its own
            // engine (the separation: pressing the analog Play never starts
            // this, and this never touches the analog charts).
            _rackPlayTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(Math.Max(4.0, _profile.FrameIntervalMs))
            };
            _rackPlayTimer.Tick += OnRackPlayTick;

            BuildRackPanel();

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

            Closed += OnWindowClosed;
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
            ApplyRecipeToForm(preset.Recipe);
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
                _recipeB = CloneRecipe(recipe);
                LoadChannelIntoFields(_recipeB);
            }
            else
            {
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
                    if (recipe.SweepMode == SweepMode.List)
                    {
                        recipe.SweepListHz = ParseTable(SweepListBox.Text);
                        if (recipe.SweepListHz.Length == 0)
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
                    recipe.Table = ParseTable(ArbTableBox.Text);
                    if (recipe.Table.Length == 0)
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
                        recipe.FskTonesHz = ParseTable(FskTonesBox.Text);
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
                _recipeB = edited;
                pair = _recipeA;
                pair.ChannelB = _recipeB;
            }
            else
            {
                _recipeA = edited;
                pair = edited;
                if (ChanBEnable.IsChecked == true)
                {
                    if (_recipeB == null) _recipeB = DefaultChannelB(pair.SampleRateHz);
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
                if (pair.ChannelB != null) pair.ChannelB.SampleRateHz = pair.SampleRateHz;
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

        private static double[] ParseTable(string text)
        {
            var values = new List<double>();
            if (string.IsNullOrEmpty(text)) return values.ToArray();
            string normalized = text.Replace(',', ' ').Replace(';', ' ').Replace('\n', ' ').Replace('\r', ' ').Replace('\t', ' ');
            foreach (string token in normalized.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                double value;
                if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
                {
                    values.Add(value);
                }
            }
            return values.ToArray();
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
        private void OnPreview(object sender, RoutedEventArgs e)
        {
            string error;
            SignalRecipe recipe = BuildRecipe(out error);
            if (error == null) error = recipe.Validate();
            if (error != null)
            {
                MessageBox.Show(this, error, "Signal invalid", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            StopPlay();
            _previewShows = "recipe";
            PreviewChart.ClearMarkers();
            try
            {
                EnsureXyUsable(recipe);
                int count = (int)Math.Min(PreviewSamples, Math.Max(1024, _profile.ScopeMaxPointsPerRender));
                if (recipe.ChannelB != null)
                {
                    // R165 (G9): the coherent pair - line 0 = channel A,
                    // line 1 = channel B (post mutual AM), line 2 = the sum.
                    DualChannelSource pair = SignalFactory.CreatePair(recipe);
                    double[][] both = pair.GeneratePair(count);
                    if (_xyMode)
                    {
                        XyChart.SetTrace(both[0], both[1], _profile.ScopeMaxPointsPerRender);
                    }
                    PreviewChart.SetLineData(0, both[0], recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                    PreviewChart.SetLineData(1, both[1], recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                    ShowChannelLegend(true, true, recipe.ChannelBSumEnabled);
                    if (recipe.ChannelBSumEnabled)
                    {
                        var summed = new double[both[0].Length];
                        for (int i = 0; i < summed.Length; i++) summed[i] = both[0][i] + both[1][i];
                        PreviewChart.SetLineData(2, summed, recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                    }
                    else
                    {
                        PreviewChart.ClearLine(2);
                    }
                    PreviewStatus.Text = recipe.Describe() + " · dual: CH B"
                        + (recipe.ChannelBSumEnabled ? " · summed" : "");
                    UpdateStatus("preview: " + both[0].Length + " samples @ " +
                                 Format.Points((int)Math.Min(int.MaxValue, recipe.SampleRateHz)) + " Hz");
                }
                else
                {
                    ISampleSource source = SignalFactory.Create(recipe);
                    double[] samples = source.Generate(count);
                    PreviewChart.SetLineData(0, samples, recipe.SampleRateHz, _profile.ScopeMaxPointsPerRender);
                    PreviewChart.ClearLine(1);
                    PreviewChart.ClearLine(2);
                    ShowChannelLegend(true, false, false);
                    PreviewStatus.Text = recipe.Describe();
                    UpdateStatus("preview: " + samples.Length + " samples @ " +
                                 Format.Points((int)Math.Min(int.MaxValue, recipe.SampleRateHz)) + " Hz");
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Preview failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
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
                _playSource = SignalFactory.Create(recipe);
                _playPair = recipe.ChannelB != null ? SignalFactory.CreatePair(recipe) : null;
                _playPairSum = recipe.ChannelBSumEnabled;
                playingSequenceStepCount = recipe.Kind == SignalRecipeKind.Sequence && recipe.Steps != null
                    ? recipe.Steps.Count : 0;

                // R220 (the separation round): the 16-line rack does NOT ride
                // the analog stream anymore — the DIGITAL TIMING section has
                // its own Preview / Play / Clear / Timed command row, and it
                // plays independently. (R212's "one stream, two consumers"
                // law served its epoch; ENF's order is the new law: each
                // section its own controls.)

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
                                : "") + " → " + _speaker.DeviceName + ".";
                    }
                }

                // SL-3: XY needs both channels — a single-channel recipe
                // switches back to YT with an honest notice.
                EnsureXyUsable(recipe);
                if (_xyMode) XyChart.BeginTrail(20000);

                _previewShows = null;
                PreviewChart.ClearMarkers();
                PreviewChart.BeginStream(Math.Max(10000, _profile.ScopeMaxPointsPerRender));
                _playTimer.Start();
                _playing = true;
                PlayButton.Content = "Stop";
                TimedPlayButton.IsEnabled = false;
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Play failed", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void OnPlayTick(object sender, EventArgs e)
        {
            if (!_playing) return;
            int pointsPerTick = 2048;
            if (_timedActive)
            {
                // R215: the timed run — clamp the last tick to the exact
                // remaining sample count so the run LANDS ON THE SAMPLE.
                if (_timedRemaining <= 0)
                {
                    FinishTimedRun();
                    return;
                }
                pointsPerTick = (int)Math.Min(pointsPerTick, _timedRemaining);
            }

            // R220: the rack streams ONLY from its own timer now (the
            // digital command row inside DIGITAL TIMING) — this tick is the
            // analog section's alone.

            // R222 (SL-5): the sequence's live step readout (throttled — the
            // word-readout law: human eyes, 10 Hz) + the Advance button arms
            // exactly while a boundary waits.
            var playingSequence = _playSource as SequenceSource;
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

            if (_playPair != null)
            {
                // R165 (G9): the coherent pair streams BOTH channels
                // (line 0 = A, line 1 = B, line 2 = the sum when enabled).
                double[][] both = _playPair.GeneratePair(pointsPerTick);
                if (_speakerEngine != null) _speakerEngine.WriteChunk(both[0], both[1]);
                if (_xyMode) XyChart.AppendTrail(both[0], both[1]);
                PreviewChart.AppendStream(0, both[0], _playPair.SampleRateHz);
                PreviewChart.AppendStream(1, both[1], _playPair.SampleRateHz);
                ShowChannelLegend(true, true, _playPairSum);
                if (_playPairSum)
                {
                    // R214 (perf wave 1): one scratch buffer, reused every
                    // tick — AppendStream copies what it takes. R215a: the
                    // buffer must be EXACTLY the chunk length (a grow-only
                    // buffer would hand AppendStream a stale tail on the
                    // clamped final tick of a timed run — wrong data and a
                    // count mismatch). Exact-length-or-reallocate: the
                    // steady state still never allocates.
                    if (_sumScratch == null || _sumScratch.Length != both[0].Length)
                    {
                        _sumScratch = new double[both[0].Length];
                    }
                    double[] summed = _sumScratch;
                    for (int i = 0; i < both[0].Length; i++)
                    {
                        summed[i] = both[0][i] + both[1][i];
                    }
                    PreviewChart.AppendStream(2, summed, _playPair.SampleRateHz);
                }
                if (_timedActive)
                {
                    // after the sum too — the finishing tick must not lose
                    // its A+B samples (all three lines stay consistent)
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
            double[] chunk = _playSource.Generate(pointsPerTick);
            if (chunk.Length == 0)
            {
                // a finite source (arb table, sequence) ended before the
                // timed duration elapsed — honest stop, not a fake finish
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
            if (_speakerEngine != null) _speakerEngine.WriteChunk(chunk, null);
            PreviewChart.AppendStream(0, chunk, _playSource.SampleRateHz);
            ShowChannelLegend(true, false, false);
            if (_timedActive)
            {
                _timedRemaining -= chunk.Length;
                if (_timedRemaining <= 0)
                {
                    FinishTimedRun();
                }
            }
        }

        /// <summary>R215: the timed run reached its exact sample count —
        /// stop and say so (duration in engineering units + samples).</summary>
        private void FinishTimedRun()
        {
            double seconds = _timedSeconds;
            long total = _timedTotal;
            double fs = 0;
            if (_playSource != null) fs = _playSource.SampleRateHz;
            else if (_playPair != null) fs = _playPair.SampleRateHz;
            StopPlay();
            UpdateStatus("timed run finished - " + EngineeringFormat.Format(seconds, "s") +
                " = " + Format.Points((int)Math.Min(int.MaxValue, total)) + " samples" +
                (fs > 0 ? " @ " + Format.Points((int)Math.Min(int.MaxValue, fs)) + " S/s" : "") +
                " - the chart holds the trailing window.");
        }

        private void StopPlay()
        {
            _playTimer.Stop();
            _playing = false;
            _timedActive = false;
            _timedRemaining = 0;
            _playSource = null;
            _playPair = null;
            if (TimedPlayButton != null) TimedPlayButton.IsEnabled = true;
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
            PlayButton.Content = "Play";
            LoadPlayButton.Content = "Play as AWG";
            PreviewChart.EndStream();
        }

        private void OnClearChart(object sender, RoutedEventArgs e)
        {
            StopPlay();
            PreviewChart.ClearAll();
            PreviewChart.ClearMarkers();
            XyChart.ClearTrace();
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

            var buffer = new CaptureBuffer((int)Math.Min(int.MaxValue, sampleCount),
                CaptureOverflowPolicy.StopWhenFull,
                recipe.SampleRateHz,
                recipe.Describe(),
                recipe.ToDict());
            _recordBuffer = buffer;
            _recordedRecipe = recipe;

            Task.Run(delegate
            {
                long recorded = 0;
                try
                {
                    // R165 (G9): recording captures channel A - or the
                    // SUMMED pair when Sum is enabled (how a 2-channel AWG
                    // drives one load).
                    ISampleSource source = recipe.ChannelB != null && recipe.ChannelBSumEnabled
                        ? SignalFactory.CreatePair(recipe).SummedView()
                        : SignalFactory.Create(recipe);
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
            UpdateValidation();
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
            // R219: turning B off while editing B would strand the editor —
            // fall back to A first (the selector hides with the panel).
            if (ChanBEnable.IsChecked != true && _editingB) SetEditingChannel(false);
            UpdateEditingSelector();
            UpdateValidation();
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
            SignalRecipe source = _editingB ? _recipeA : current;
            if (source == null)
            {
                UpdateStatus("copy: channel A has no definition yet");
                return;
            }
            _recipeB = CloneRecipe(source);
            ChanBEnable.IsChecked = true;
            if (_editingB) LoadChannelIntoFields(_recipeB);
            UpdateEditingSelector();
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
            if (b == _editingB) { UpdateEditingSelector(); return; }
            string error;
            SignalRecipe panels = BuildPanelsRecipe(out error);
            if (panels == null)
            {
                UpdateStatus("switch: fix the current definition first (" + error + ")");
                return;
            }
            if (_editingB) _recipeB = panels; else _recipeA = panels;
            _editingB = b;
            LoadChannelIntoFields(b ? _recipeB : _recipeA);
            UpdateEditingSelector();
            UpdateValidation();
        }

        private void OnEditChA(object sender, RoutedEventArgs e) { SetEditingChannel(false); }
        private void OnEditChB(object sender, RoutedEventArgs e) { SetEditingChannel(true); }

        /// <summary>The selector's honest state: visible exactly when B
        /// is enabled; the active side painted with the theme accent (the
        /// same segmented treatment as the YT/XY pair).</summary>
        private void UpdateEditingSelector()
        {
            if (EditChAButton == null) return;   // during InitializeComponent
            bool show = ChanBEnable.IsChecked == true;
            EditingSelectorPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (!show && _editingB) _editingB = false;
            PaintSegment(EditChAButton, !_editingB);
            PaintSegment(EditChBButton, _editingB);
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
            double[] table = ParseTable(ArbTableBox == null ? "" : ArbTableBox.Text);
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
            StopPlay();
            StopRackPlay();   // R220: the digital section's own playback
        }
        // ------------------------------------------------------------------
        // R71: the editor-panel dock system (the scope/FFT pattern).
        // ------------------------------------------------------------------
        private enum EditorDockSide { Left, Right, Top, Bottom }

        private EditorDockSide _editorDock = EditorDockSide.Left;
        private GridLength _editorPanelSize = new GridLength(400);

        private void OnToggleEditorPanel(object sender, RoutedEventArgs e)
        {
            if (EditorPanel == null) return;   // during InitializeComponent
            bool open = EditorPanel.Visibility != Visibility.Visible;
            EditorPanel.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
            EditorSplitter.Visibility = EditorPanel.Visibility;
            ApplyEditorDock();
            EditorPanelToggle.Content = open ? "\u2715 Editor" : "\u2630 Editor";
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


        // ------------------------------------------------------------------
        // R212 (SL-1): the 16-line digital output rack panel. The cards are
        // code-built (the preset-chip pattern): each line = label + mode
        // combo + (latch toggle | PWM freq/duty boxes) + a live LED. The
        // layout is a 2-column UniformGrid inside a MaxHeight ScrollViewer
        // (LAW-C3/C4: collapsible, multi-row, never one long row), and the
        // Expander starts collapsed so the chart keeps its space.
        // ------------------------------------------------------------------
        private void BuildRackPanel()
        {
            int count = _rackConfigs.Length;
            _rackHighCounts = new int[count];
            _rackLedLastStep = new int[count];
            for (int k = 0; k < count; k++) _rackLedLastStep[k] = -1;
            _rackLeds = new Border[count];
            _rackFreqBoxes = new TextBox[count];
            _rackDutyBoxes = new TextBox[count];
            _rackLatchToggles = new CheckBox[count];

            for (int k = 0; k < count; k++)
            {
                int line = k;
                var card = new Border
                {
                    CornerRadius = new CornerRadius(3),
                    Background = (Brush)FindResource("Brush.Surface"),
                    BorderBrush = (Brush)FindResource("Brush.Border"),
                    BorderThickness = new Thickness(1),
                    Padding = new Thickness(6, 4, 6, 4),
                    Margin = new Thickness(0, 0, 6, 6)
                };
                var row = new StackPanel { Orientation = Orientation.Horizontal };

                var name = new TextBlock
                {
                    Text = "D" + line,
                    Width = 34,
                    VerticalAlignment = VerticalAlignment.Center,
                    FontSize = 11.5,
                    Foreground = (Brush)FindResource("Brush.Text")
                };

                var mode = new ComboBox { Width = 66 };
                mode.Items.Add("Latch");
                mode.Items.Add("PWM");
                // R214: select AFTER the items exist — the old
                // SelectedIndex=0 rode in the object initializer, where an
                // empty selector can drop it (the "blank combo" trap).
                mode.SelectedIndex = 0;

                var latchBox = new CheckBox
                {
                    Content = "High",
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(6, 0, 0, 0)
                };

                var freqBox = new TextBox { Width = 62, Text = "1000", Margin = new Thickness(6, 0, 0, 0) };
                var dutyBox = new TextBox { Width = 40, Text = "50", Margin = new Thickness(4, 0, 0, 0) };
                var dutyLabel = new TextBlock
                {
                    Text = "%",
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(2, 0, 0, 0),
                    FontSize = 11
                };
                var pwmPanel = new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Visibility = Visibility.Collapsed
                };
                pwmPanel.Children.Add(freqBox);
                pwmPanel.Children.Add(dutyBox);
                pwmPanel.Children.Add(dutyLabel);

                // R214: a 12 px LED with an always-visible ring — the old
                // 10 px DimGray dot vanished into the dark card surface,
                // which read as "the LEDs do nothing".
                var led = new Border
                {
                    Width = 12,
                    Height = 12,
                    CornerRadius = new CornerRadius(6),
                    Background = RackLevelBrushes[0],
                    BorderBrush = RackLedRingBrush,
                    BorderThickness = new Thickness(1),
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(8, 0, 0, 0),
                    ToolTip = "The line's level. Idle: the CONFIGURED level "
                            + "(latch state / PWM duty). Streaming: the MEASURED "
                            + "level of this tick's words (digital simulation)."
                };

                mode.SelectionChanged += delegate
                {
                    bool pwm = mode.SelectedIndex == 1;
                    pwmPanel.Visibility = pwm ? Visibility.Visible : Visibility.Collapsed;
                    latchBox.Visibility = pwm ? Visibility.Collapsed : Visibility.Visible;
                    _rackConfigs[line].Mode = pwm ? OutputLineMode.Pwm : OutputLineMode.Latch;
                    UpdateRackLedsIdle();   // R214: the LED answers immediately
                };
                latchBox.Checked += delegate
                {
                    _rackConfigs[line].LatchLevel = true;
                    UpdateRackLedsIdle();
                };
                latchBox.Unchecked += delegate
                {
                    _rackConfigs[line].LatchLevel = false;
                    UpdateRackLedsIdle();
                };
                // R214: an edited duty box re-glows the LED at once (Play
                // still re-parses and validates loudly — this is feedback,
                // not validation).
                freqBox.TextChanged += delegate { UpdateRackLedsIdle(); };
                dutyBox.TextChanged += delegate { UpdateRackLedsIdle(); };

                row.Children.Add(name);
                row.Children.Add(mode);
                row.Children.Add(latchBox);
                row.Children.Add(pwmPanel);
                row.Children.Add(led);
                card.Child = row;
                RackLinesHost.Children.Add(card);

                _rackLeds[k] = led;
                _rackFreqBoxes[k] = freqBox;
                _rackDutyBoxes[k] = dutyBox;
                _rackLatchToggles[k] = latchBox;
            }
        }

        /// <summary>
        /// Parse the PWM text boxes into the configs (duty in PERCENT on the
        /// card; the engine wants the fraction). A non-numeric box refuses
        /// with the line's name — never a silent default.
        /// </summary>
        private bool TryUpdateRackPwmValues(out string error)
        {
            for (int k = 0; k < _rackConfigs.Length; k++)
            {
                if (_rackConfigs[k].Mode != OutputLineMode.Pwm) continue;
                double freq, dutyPercent;
                if (!double.TryParse(_rackFreqBoxes[k].Text, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out freq)
                    || !double.TryParse(_rackDutyBoxes[k].Text, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out dutyPercent))
                {
                    error = "Digital output D" + k +
                        ": frequency and duty must be numbers (duty in percent, e.g. 50).";
                    return false;
                }
                _rackConfigs[k].FrequencyHz = freq;
                _rackConfigs[k].Duty = dutyPercent / 100.0;
            }
            error = null;
            return true;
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
        }

        private void OnXyToggle(object sender, RoutedEventArgs e)
        {
            SetDisplayMode(true);
        }

        /// <summary>R219 (the digital options row): "All 16 lanes" vs
        /// "Active lines only" — an idle rack's dead lanes stop eating the
        /// view. With no configured line the chart would go blind, so the
        /// choice falls back to all 16 with an honest notice.</summary>
        private void OnRackLanesChanged(object sender, SelectionChangedEventArgs e)
        {
            if (RackTraceChart == null || _rackConfigs == null) return;   // during InitializeComponent
            if (RackLanesCombo.SelectedIndex != 1) { RackTraceChart.SetVisibleLanes(null); return; }
            var active = new bool[DigitalLaneChart.LaneCount];
            int count = 0;
            for (int k = 0; k < _rackConfigs.Length && k < active.Length; k++)
            {
                active[k] = _rackConfigs[k].Mode == OutputLineMode.Pwm || _rackConfigs[k].LatchLevel;
                if (active[k]) count++;
            }
            if (count == 0)
            {
                RackTraceChart.SetVisibleLanes(null);
                UpdateStatus("no configured lines — showing all 16 lanes");
                return;
            }
            RackTraceChart.SetVisibleLanes(active);
            UpdateStatus("digital view: " + count + " active line" + (count == 1 ? "" : "s")
                + " only (configure more lines on the rack cards)");
        }

        /// <summary>R219: fit everything captured and resume following the
        /// live edge (zooming away is sticky — this is the way back).</summary>
        private void OnRackTraceFit(object sender, RoutedEventArgs e)
        {
            RackTraceChart.ZoomExtents();
            UpdateStatus("digital timing: fitted — following the live edge again");
        }

        // ==================================================================
        // R220 — THE DIGITAL SECTION'S OWN PLAYBACK (the separation round:
        // ENF: "the play buttons too — each section its own; not that I
        // press Play at the top then scroll down for the digital ones").
        // Preview / Play / Clear / Timed live INSIDE the DIGITAL TIMING
        // expander and drive ONLY the rack: lanes + LEDs + the word readout.
        // The analog strip at the top never touches the rack, and this
        // never touches the analog charts or the speaker.
        // ==================================================================

        /// <summary>The rack's timebase: the SESSION's sample rate (the
        /// shared fs box — the latch and the analog stream ride one clock;
        /// an honest parse, never a silent default).</summary>
        private double RackTimebaseHz(out string error)
        {
            error = null;   // assigned before any return (the CS0177 class)
            return Parse(SampleRateBox.Text, 48000, ref error, "rack sample rate (the session fs)");
        }

        private void OnRackPlay(object sender, RoutedEventArgs e)
        {
            if (_rackPlaying)
            {
                StopRackPlay();
                return;
            }
            StartRackPlay(false, 0, 0.0);
        }

        /// <summary>The digital timed run — the same law as the analog's
        /// (R215): rack time, words = duration x fs, the last tick clamped
        /// so the run LANDS ON THE WORD.</summary>
        private void OnRackPlayTimed(object sender, RoutedEventArgs e)
        {
            if (_rackPlaying)
            {
                StopRackPlay();
                return;
            }
            double value;
            if (!double.TryParse(RackTimedBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value) || value <= 0)
            {
                MessageBox.Show(this,
                    "The timed digital run needs a positive duration (e.g. 10 ms).",
                    "Timed digital run", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            string error;
            double fs = RackTimebaseHz(out error);
            if (error != null)
            {
                MessageBox.Show(this, error, "Timed digital run",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            double seconds = value * RackTimedUnitMultiplier();
            long words = (long)Math.Round(seconds * fs, MidpointRounding.AwayFromZero);
            if (words < 1)
            {
                MessageBox.Show(this,
                    "At " + Format.Points((int)Math.Min(int.MaxValue, fs)) +
                    " S/s the smallest duration is one word = " +
                    EngineeringFormat.Format(1.0 / fs, "s") +
                    " — the entered duration is below it.",
                    "Timed digital run", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            StartRackPlay(true, words, seconds);
        }

        private double RackTimedUnitMultiplier()
        {
            switch (RackTimedUnit.SelectedIndex)
            {
                case 0: return 1.0;        // s
                case 2: return 1e-6;       // µs
                case 3: return 1e-9;       // ns
                default: return 1e-3;      // ms
            }
        }

        private void StartRackPlay(bool timed, long timedWords, double timedSeconds)
        {
            string error;
            double fs = RackTimebaseHz(out error);
            if (error != null)
            {
                UpdateStatus("digital: " + error);
                return;
            }
            if (!TryUpdateRackPwmValues(out error))
            {
                MessageBox.Show(this, error, "Digital outputs",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            try
            {
                _rackEngine = new OutputRack(fs, _rackConfigs);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Digital outputs",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            _rackRate = fs;
            _rackTimedActive = timed;
            _rackTimedRemaining = timedWords;
            _rackTimedTotal = timedWords;
            _rackTimedSeconds = timedSeconds;
            _rackLastWordUi = DateTime.UtcNow - TimeSpan.FromSeconds(1);   // force the first readout
            RackTraceChart.BeginStream(20000);
            RackStatus.Text = "16-line rack streaming @ " +
                Format.Points((int)Math.Min(int.MaxValue, fs)) +
                " Hz - the words the output latch will carry." +
                (timed ? " Timed run: " + EngineeringFormat.Format(timedSeconds, "s") +
                    " = " + Format.Points((int)Math.Min(int.MaxValue, timedWords)) +
                    " words." : "");
            _rackPlayTimer.Start();
            _rackPlaying = true;
            RackPlayButton.Content = "Stop";
            RackTimedButton.IsEnabled = false;
            UpdateStatus("digital timing: streaming on its own playback (the analog Play is untouched)");
        }

        private void OnRackPlayTick(object sender, EventArgs e)
        {
            if (!_rackPlaying || _rackEngine == null) return;
            int wordsPerTick = 2048;
            if (_rackTimedActive)
            {
                if (_rackTimedRemaining <= 0)
                {
                    FinishRackTimedRun();
                    return;
                }
                wordsPerTick = (int)Math.Min(wordsPerTick, _rackTimedRemaining);
            }
            uint[] rackWords = _rackEngine.GenerateWords(wordsPerTick);
            UpdateRackLedsFromWords(rackWords);
            UpdateRackWordText(rackWords.Length > 0 ? rackWords[rackWords.Length - 1] : 0, false);
            if (RackTraceExpander.IsExpanded)
            {
                RackTraceChart.AppendStream(rackWords, _rackRate);
            }
            if (_rackTimedActive)
            {
                _rackTimedRemaining -= rackWords.Length;
                if (_rackTimedRemaining <= 0)
                {
                    FinishRackTimedRun();
                }
            }
        }

        /// <summary>R219's live word readout, now R220-throttled: a string
        /// build + text set at most every 100 ms (the readout is for human
        /// eyes — the words still stream at full rate into the lanes).</summary>
        private void UpdateRackWordText(uint word, bool force)
        {
            DateTime now = DateTime.UtcNow;
            if (!force && (now - _rackLastWordUi).TotalMilliseconds < 100) return;
            _rackLastWordUi = now;
            string text = "0x" + word.ToString("X4");
            if (text == _rackLastWordText) return;
            _rackLastWordText = text;
            if (RackWordText != null) RackWordText.Text = text;
        }

        /// <summary>The digital PREVIEW: a static 50 ms capture of the
        /// rack's words (FIFO-capped), drawn in one shot — no timer, no
        /// playback, exactly like the analog Preview.</summary>
        private void OnRackPreview(object sender, RoutedEventArgs e)
        {
            StopRackPlay();
            string error;
            double fs = RackTimebaseHz(out error);
            if (error != null)
            {
                UpdateStatus("digital: " + error);
                return;
            }
            if (!TryUpdateRackPwmValues(out error))
            {
                MessageBox.Show(this, error, "Digital outputs",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            OutputRack engine;
            try
            {
                engine = new OutputRack(fs, _rackConfigs);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "Digital outputs",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            int count = (int)Math.Min(20000, Math.Max(64, (long)Math.Ceiling(fs * 0.05)));
            uint[] rackWords = engine.GenerateWords(count);
            RackTraceChart.BeginStream(20000);
            RackTraceChart.AppendStream(rackWords, fs);
            UpdateRackLedsFromWords(rackWords);
            UpdateRackWordText(rackWords.Length > 0 ? rackWords[rackWords.Length - 1] : 0, true);
            RackStatus.Text = "digital preview - " + Format.Points(count) +
                " words = 50 ms @ " + Format.Points((int)Math.Min(int.MaxValue, fs)) + " S/s.";
            UpdateStatus("digital preview: " + Format.Points(count) + " words = 50 ms @ " +
                Format.Points((int)Math.Min(int.MaxValue, fs)) + " S/s (a static capture)");
        }

        private void OnRackClear(object sender, RoutedEventArgs e)
        {
            StopRackPlay();
            RackTraceChart.ClearAll();
            UpdateRackWordText(0, true);
            UpdateStatus("digital view cleared");
        }

        private void FinishRackTimedRun()
        {
            double seconds = _rackTimedSeconds;
            long total = _rackTimedTotal;
            double fs = _rackRate;
            StopRackPlay();
            UpdateStatus("digital timed run finished - " + EngineeringFormat.Format(seconds, "s") +
                " = " + Format.Points((int)Math.Min(int.MaxValue, total)) + " words @ " +
                Format.Points((int)Math.Min(int.MaxValue, fs)) + " S/s - the lanes hold the trailing window.");
        }

        private void StopRackPlay()
        {
            _rackPlayTimer.Stop();
            _rackPlaying = false;
            _rackTimedActive = false;
            _rackTimedRemaining = 0;
            _rackEngine = null;
            if (RackTimedButton != null) RackTimedButton.IsEnabled = true;
            if (RackPlayButton != null) RackPlayButton.Content = "Play";
            if (RackStatus != null)
            {
                RackStatus.Text = "rack stopped - the LEDs show the configured levels.";
            }
            UpdateRackLedsIdle();   // R214: idle = the configured level
        }

        // ==================================================================
        // R222 — the queue closed: live knobs (SL-13), the sequence
        // software trigger (SL-5), the spectrum shaper (SL-12), the
        // carrier+noise quick build (SL-14), the state store (SL-11),
        // capture→editor (SL-13), the honest load/level readout (SL-8).
        // ==================================================================

        /// <summary>SL-13: apply the live knobs to the PLAYING tone — no
        /// stop, no rebuild (the engine's LiveTones handle; the play timer
        /// and this button both run on the UI thread, so the mutation is
        /// single-threaded by construction). Tones recipes only — anything
        /// else gets the honest status, never a silent no-op.</summary>
        private void OnLiveKnobsApply(object sender, RoutedEventArgs e)
        {
            var generator = _playSource as SignalGenerator;
            if (!_playing || generator == null || generator.LiveTones.Length == 0)
            {
                UpdateStatus("live knobs: play a Tones recipe first (the knobs ride its first tone)");
                return;
            }
            double fm, am, ph;
            if (!double.TryParse(LiveFreqBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out fm) || fm <= 0
                || !double.TryParse(LiveAmpBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out am) || am < 0
                || !double.TryParse(LivePhaseBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out ph))
            {
                UpdateStatus("live knobs: the multipliers must be numbers (freq > 0, amp >= 0, phase in degrees)");
                return;
            }
            var tone = generator.LiveTones[0];
            double f0 = tone.FrequencyHz;
            tone.FrequencyHz *= fm;
            tone.Amplitude *= am;
            tone.PhaseDeg += ph;
            UpdateStatus("live: tone 1 is now " + EngineeringFormat.Format(tone.FrequencyHz, "Hz") +
                " (was " + EngineeringFormat.Format(f0, "Hz") + "), amplitude x" + am.ToString("0.###", CultureInfo.InvariantCulture) +
                ", phase +" + ph.ToString("0.###", CultureInfo.InvariantCulture) + "°");
        }

        /// <summary>SL-5: the software trigger — releases ONE step boundary
        /// of a Trigger-advance sequence.</summary>
        private void OnSeqAdvance(object sender, RoutedEventArgs e)
        {
            var seq = _playSource as SequenceSource;
            if (seq == null || !seq.WaitingForTrigger)
            {
                UpdateStatus("advance: nothing is waiting (play a Trigger-advance sequence to its boundary)");
                return;
            }
            seq.SoftwareTrigger();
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
            try
            {
                double[] table = SpectrumSynthesizer.Synthesize(fs, length, freqs, amps, phases);
                LoadArbitraryTable(table, fs);
                UpdateStatus("spectrum shaper: " + freqs.Count + " line" + (freqs.Count == 1 ? "" : "s") +
                    " → " + Format.Points(length) + " samples @ " +
                    Format.Points((int)Math.Min(int.MaxValue, fs)) + " S/s — loaded into the Arbitrary editor");
            }
            catch (Exception ex)
            {
                UpdateStatus("spectrum shaper: " + ex.Message);
            }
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
            noise.Seed = 1;
            recipe.Modulator = noise;
            string error = recipe.Validate();
            if (error != null) { UpdateStatus("carrier+noise: " + error); return; }
            ApplyRecipeToForm(recipe);
            UpdateStatus("carrier+noise: " + EngineeringFormat.Format(carrierHz, "Hz") + " @ 1 V plus noise RMS " +
                EngineeringFormat.Format(noiseRms, "V") + " = SNR " + snrDb.ToString("0.##", CultureInfo.InvariantCulture) +
                " dB (the Sum recipe — tweak anything you like)");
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

        /// <summary>SL-8: the honest level readout — what the CURRENT recipe
        /// would deliver into the selected load (Vpp in SI + dBm). The peak
        /// is read from the recipe's own fields (no generation, no cost);
        /// kinds without a meaningful single peak say so honestly.</summary>
        private void UpdateOutputLevelText()
        {
            if (OutputLevelText == null || KindCombo == null) return;
            string error;
            SignalRecipe recipe = BuildPanelsRecipe(out error);
            double peak = 0;
            bool known = error == null && recipe != null;
            if (known)
            {
                switch (recipe.Kind)
                {
                    case SignalRecipeKind.Tones:
                        foreach (ToneRecipe tone in recipe.Tones) peak += tone.Amplitude;
                        break;
                    case SignalRecipeKind.Sweep:
                        peak = recipe.SweepTarget == SweepTarget.Frequency
                            ? recipe.SweepAmplitudeStart
                            : Math.Max(recipe.SweepAmplitudeStart, recipe.SweepAmplitudeEnd);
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
                        peak = recipe.CarrierAmplitude;
                        break;
                    case SignalRecipeKind.Iq:
                        peak = recipe.CarrierAmplitude;
                        break;
                    default:
                        known = false;   // arb/library/sequence/…: no single honest peak
                        break;
                }
            }
            if (!known || peak <= 0)
            {
                OutputLevelText.Text = "Level: " + (error != null ? "fix the definition (" + error + ")"
                    : "this kind carries no single peak level (arb table / sequence / …) — the chart shows the truth");
                return;
            }
            double vpp = 2.0 * peak;
            string loadText;
            double ohms;
            if (OutputLoadCombo.SelectedIndex == 1) { loadText = "50 Ω"; ohms = 50; }
            else if (OutputLoadCombo.SelectedIndex == 2)
            {
                double custom;
                if (double.TryParse(OutputLoadOhmsBox.Text, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out custom) && custom > 0)
                {
                    ohms = custom;
                    loadText = custom.ToString("0.##", CultureInfo.InvariantCulture) + " Ω";
                }
                else
                {
                    OutputLevelText.Text = "Level: the custom load must be a positive number of ohms";
                    return;
                }
            }
            else { loadText = "Hi-Z"; ohms = 0; }
            string text = "Level: " + EngineeringFormat.Format(vpp, "Vpp") + " (peak " +
                EngineeringFormat.Format(peak, "V") + ")" +
                (ohms > 0
                    ? " · into " + loadText + ": " +
                      (10.0 * Math.Log10(peak * peak / 2.0 / ohms / 0.001)).ToString("0.##",
                          CultureInfo.InvariantCulture) + " dBm"
                    : " · Hi-Z: no power is drawn") +
                (vpp > 20.0 ? " · OVER the ±10 V arch — the transport will clip" : "");
            OutputLevelText.Text = text;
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

        private void SetBoardDacButtonsEnabled(bool enabled)
        {
            if (SendAo1DacButton != null) SendAo1DacButton.IsEnabled = enabled;
            if (SendAo2DacButton != null) SendAo2DacButton.IsEnabled = enabled;
            if (SendBothSyncDacButton != null) SendBothSyncDacButton.IsEnabled = enabled;
            if (StopAo1DacButton != null) StopAo1DacButton.IsEnabled = enabled;
            if (StopAo2DacButton != null) StopAo2DacButton.IsEnabled = enabled;
        }

        private int SelectedBoardDacPoints()
        {
            if (BoardDacPointsCombo == null) return SignalLabDacPlanner.DefaultPoints;
            switch (BoardDacPointsCombo.SelectedIndex)
            {
                case 0: return 250;
                case 1: return 500;
                case 2: return 1000;
                case 3: return 2000;
                case 4: return 4096;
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

            SignalLabDacPlan plan1 = null;
            SignalLabDacPlan plan2 = null;
            if (sendAo1)
            {
                SignalLabDacRoute r1 = SelectedRouteForCombo(Ao1SourceCombo);
                plan1 = SignalLabDacPlanner.Plan(recipe, r1, reqPoints, vref, centerHalf);
                if (!plan1.Ok)
                {
                    BoardDacStatusText.Text = "AO1 (PA4) refused — " + plan1.Refusal;
                    return;
                }
            }
            if (sendAo2)
            {
                SignalLabDacRoute r2 = SelectedRouteForCombo(Ao2SourceCombo);
                plan2 = SignalLabDacPlanner.Plan(recipe, r2, reqPoints, vref, centerHalf);
                if (!plan2.Ok)
                {
                    BoardDacStatusText.Text = "AO2 (PA5) refused — " + plan2.Refusal;
                    return;
                }
            }

            var app = Application.Current as App;
            EnfBoardSettings link = app != null && app.Config != null
                ? app.Config.EnfBoard : new EnfBoardSettings();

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
                    var parts = new List<string>();
                    if (plan1 != null)
                    {
                        Enf.OcsFFT.Transport.EnfDacEcho e1 = board.SetDacWaveform(
                            0, plan1.Codes, plan1.ClockPlan.Psc, plan1.ClockPlan.Arr, plan1.TargetLoopHz);
                        ok1 = e1.Received == e1.Points;
                        parts.Add("PA4 RUNNING (" + plan1.Summary + ")");
                    }
                    if (plan2 != null)
                    {
                        Enf.OcsFFT.Transport.EnfDacEcho e2 = board.SetDacWaveform(
                            1, plan2.Codes, plan2.ClockPlan.Psc, plan2.ClockPlan.Arr, plan2.TargetLoopHz);
                        ok2 = e2.Received == e2.Points;
                        parts.Add("PA5 RUNNING (" + plan2.Summary + ")");
                    }
                    if (plan1 != null && plan2 != null)
                    {
                        int syncMask = board.SetDacSync();
                        parts.Add("SYNC mask=" + syncMask + " (phase-aligned @ sample 0)");
                    }
                    verdict = "Board DAC: " + string.Join("  |  ", parts.ToArray());
                }
                catch (Exception ex)
                {
                    verdict = "Board DAC upload failed: " + ex.Message;
                }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _boardDacBusy = false;
                    SetBoardDacButtonsEnabled(true);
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
        private void SetDisplayMode(bool xy)
        {
            _xyMode = xy;
            // R219: the themed segmented pair (no stock ToggleButton chrome)
            PaintSegment(YtButton, !xy);
            PaintSegment(XyButton, xy);
            PreviewChart.Visibility = xy ? Visibility.Collapsed : Visibility.Visible;
            XyChart.Visibility = xy ? Visibility.Visible : Visibility.Collapsed;
            VdivCombo.IsEnabled = !xy;
            if (xy)
            {
                XyChart.SetAxisTitles("AO1 (V)", "AO2 (V)");
                UpdateStatus("XY view: AO1 on X, AO2 on Y - needs Channel B "
                    + "(wheel/rubber-band zoom sticks; double-click fits).");
            }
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
                PreviewChart.SetAxisAutoRange(true, true);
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

        /// <summary>Set one LED's glow from a 0..1 level. The step is
        /// cached per LED — an unchanged line never touches the WPF
        /// property system (perf wave 1).</summary>
        private void SetLedLevel(int k, double level)
        {
            if (level < 0) level = 0;
            if (level > 1) level = 1;
            int step = (int)Math.Round(level * 16.0);
            if (step == _rackLedLastStep[k]) return;
            _rackLedLastStep[k] = step;
            _rackLeds[k].Background = RackLevelBrushes[step];
        }

        /// <summary>R214: the IDLE glow — the CONFIGURED level. Latch lines
        /// show their held 0/1 at once; PWM lines glow at their edited duty.
        /// The boxes are feedback only here — Play re-parses and refuses
        /// loudly on bad values (the no-silent-default rule stands).</summary>
        private void UpdateRackLedsIdle()
        {
            if (_rackPlaying || _rackLeds == null) return;
            for (int k = 0; k < _rackConfigs.Length; k++)
            {
                if (_rackLeds[k] == null) continue;   // mid-BuildRackPanel
                OutputLineConfig cfg = _rackConfigs[k];
                double level;
                if (cfg.Mode == OutputLineMode.Pwm)
                {
                    double dutyPercent;
                    level = _rackDutyBoxes[k] != null
                        && double.TryParse(_rackDutyBoxes[k].Text, NumberStyles.Float,
                            CultureInfo.InvariantCulture, out dutyPercent)
                        && dutyPercent > 0
                            ? Math.Min(1.0, dutyPercent / 100.0)
                            : cfg.Duty;
                }
                else
                {
                    level = cfg.LatchLevel ? 1.0 : 0.0;
                }
                SetLedLevel(k, level);
            }
        }

        /// <summary>R214: the STREAMING glow — the MEASURED level of this
        /// tick's words, per line (bit k = line k). A duty-weighted glow
        /// instead of the last word's instant level: the old sampling
        /// aliased at high sample rates (a 250 Hz train at a 1 MS/s rate
        /// never completes a period inside one tick — the LED looked
        /// dead). One pass over the words; latch lines settle at 0/1.</summary>
        private void UpdateRackLedsFromWords(uint[] words)
        {
            if (words == null || words.Length == 0) return;
            int lines = _rackLeds.Length;
            for (int k = 0; k < lines; k++) _rackHighCounts[k] = 0;
            for (int w = 0; w < words.Length; w++)
            {
                uint word = words[w];
                for (int k = 0; k < lines; k++)
                {
                    if ((word & (1u << k)) != 0) _rackHighCounts[k]++;
                }
            }
            double scale = 1.0 / words.Length;
            for (int k = 0; k < lines; k++)
            {
                SetLedLevel(k, _rackHighCounts[k] * scale);
            }
        }
    }
}
