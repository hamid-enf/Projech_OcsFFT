// =====================================================================
// ENF OcsFFT — App / Views / ArbWaveEditorWindow.xaml.cs
// ---------------------------------------------------------------------------
// R223 (ENF: "دو تا سیگنال رو ساپورت بکنه ... time division و volt division
// و سایر optionها"): the editor goes DUAL. Two independent channels
// (A → AO1, B → AO2), each with its own table + anchors + expression +
// import + output arithmetic; the scope-style view rungs (V/div, s/div)
// live in BARS ABOVE the charts (the R221 law); the SUM view shows the
// honest LCM beat of two looping tables (one clock), the XY view the
// Lissajous pair (the shortest table). Both channels send to the Signal
// Lab as a PAIR (A + ChannelB).
//
// The three-layer model (mirror-pinned, mirror_r223.py):
//   TABLE    — ArbTableOps geometry (reverse / rotate / normalize /
//              resample): destructive, the anchors stay authored;
//   CHANNEL  — ±scale·v + dc (the offset survives an invert — the
//              Keysight law): live, never touches the stored table;
//   VIEW     — V/div (8 zero-centred divisions) + s/div (10 divisions of
//              window) per chart; SUM at LCM; XY at min(lenA, lenB).
//
// Numeric-entry convention; errors to HintText; invariant culture.
// =====================================================================

using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Units;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class ArbWaveEditorWindow : Window
    {
        /// <summary>One channel's whole state: the built table (the shape,
        /// in table units), its fs, its authored sources (anchors /
        /// expression / interpolation / length), and the channel output
        /// arithmetic. A and B are fully independent (per-channel fs is
        /// the canon — the SUM asks for one clock, honestly).</summary>
        private sealed class ChannelState
        {
            public double[] Table;
            public double Fs;
            public string SourceNote = "";
            public string PointsText = "0, 0\n256, 1\n512, 0\n768, -1\n1023, 0";
            public string ExpressionText = "sin(2*pi*1000*t) * exp(-3*t)";
            public string LengthText = "1024";
            public string ScaleText = "1";
            public string OffsetText = "0";
            public bool Invert;
            // R226: the per-channel measurement cursors (A/B time, C/D voltage)
            public double CursorTimeA, CursorTimeB, CursorVoltC, CursorVoltD;
            public bool CursorsPlaced;
        }

        private readonly PerformanceProfile _profile;
        private readonly ChannelState _chA = new ChannelState();
        private readonly ChannelState _chB = new ChannelState();
        private bool _editingB;
        // R228: EVERY channel owns its page — the controls live per
        // channel (Tag "A"/"B"), one handler set, no field swapping
        private sealed class ChannelControls
        {
            public TextBox SampleRate, Length, Points, Expression, Rotate, Peak, Resample, SmoothWindow, Scale, Offset, Crossfade;
            public ComboBox Interpolation, Library, HwLength;
            public CheckBox Invert;
            public Button Build, Export;
            public TextBlock Seam;
        }
        private ChannelControls[] _ui;
        private ChannelState[] _chs;

        private ChannelState ChAt(int i) { return i == 1 ? _chB : _chA; }
        private ArbEditStack UndoAt(int i) { return i == 1 ? _undoB : _undoA; }
        private ChannelControls UiAt(int i) { return _ui[i]; }

        /// <summary>The channel a control belongs to (Tag "A"/"B" — every
        /// per-channel control carries one).</summary>
        private static int ChIndexOf(object sender)
        {
            var fe = sender as System.Windows.FrameworkElement;
            string tag = fe != null ? fe.Tag as string : null;
            return tag == "B" ? 1 : 0;
        }
        // R224: the per-channel undo/redo (every destructive edit pushes first)
        private readonly ArbEditStack _undoA = new ArbEditStack(64);
        private readonly ArbEditStack _undoB = new ArbEditStack(64);
        private ArbEditStack UndoStack
        {
            get { return _editingB ? _undoB : _undoA; }
        }
        // R224: the draw-on-chart state (one stroke = one undo entry)
        private bool _drawMode;
        private int _drawLastIndex = -1;
        private double _drawLastValue;
        // R224: the peak markers
        private bool _markPeaks;
        // R226: the seam guides (midline + start/end) + the measurement cursors
        private bool _seamGuides;
        /// <summary>The draw cap: a chart-editable table (beyond this the
        /// ops and the sources stay the honest editors).</summary>
        private const int DrawMaxSamples = 1000000;

        /// <summary>The V/div ladder (the R215 law, the same 15 rungs as
        /// the Signal Lab; combo index 0 = "auto", rung[i-1] pairs with
        /// combo index i).</summary>
        private static readonly double[] VdivLadder = new double[]
        {
            0.001, 0.002, 0.005, 0.01, 0.02, 0.05,
            0.1, 0.2, 0.5, 1.0, 2.0, 5.0, 10.0, 20.0, 50.0
        };

        /// <summary>The s/div ladder: 1-2.5-5 from 100 ns to 10 s; the
        /// window is 10 divisions (the scope law).</summary>
        private static readonly double[] SdivLadder = new double[]
        {
            100e-9, 200e-9, 500e-9, 1e-6, 2e-6, 5e-6, 10e-6, 20e-6, 50e-6,
            100e-6, 200e-6, 500e-6, 1e-3, 2e-3, 5e-3, 10e-3, 20e-3, 50e-3,
            100e-3, 200e-3, 500e-3, 1.0, 2.0, 5.0, 10.0
        };

        /// <summary>The LCM cap: the honest beat window never exceeds the
        /// length pin (16,777,216 samples).</summary>
        private const int SumCapSamples = 16 * 1024 * 1024;

        public ArbWaveEditorWindow(PerformanceProfile profile)
        {
            InitializeComponent();

            foreach (SimpleLineChart chart in new[] { ChartA, ChartB, ChartSum })
            {
                chart.SetAxisStyle("Time (s)", "Voltage (V)",
                    AxisTickStyle.Si, AxisTickStyle.Si);
                chart.AutoStickyZoom = true;
            }
            ZoomA.Target = ChartA;
            ZoomB.Target = ChartB;
            ZoomSum.Target = ChartSum;
            ChartXy.SetAxisTitles("AO1 · A (V)", "AO2 · B (V)");

            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced, HardwareCapabilities.Detect());

            // R228: the per-channel plumbing — both channels' controls
            _chs = new ChannelState[] { _chA, _chB };
            _ui = new ChannelControls[]
            {
                new ChannelControls
                {
                    SampleRate = SampleRateBox, Length = LengthBox, Points = PointsBox,
                    Expression = ExpressionBox, Rotate = RotateBox, Peak = PeakBox,
                    Resample = ResampleBox, SmoothWindow = SmoothWindowBox,
                    Scale = ScaleBox, Offset = OffsetBox, Crossfade = CrossfadeBox,
                    Interpolation = InterpolationCombo, Library = LibraryCombo,
                    HwLength = HwLengthCombo, Invert = InvertToggle,
                    Build = BuildButton, Export = ExportButton, Seam = SeamText
                },
                new ChannelControls
                {
                    SampleRate = SampleRateBox_B, Length = LengthBox_B, Points = PointsBox_B,
                    Expression = ExpressionBox_B, Rotate = RotateBox_B, Peak = PeakBox_B,
                    Resample = ResampleBox_B, SmoothWindow = SmoothWindowBox_B,
                    Scale = ScaleBox_B, Offset = OffsetBox_B, Crossfade = CrossfadeBox_B,
                    Interpolation = InterpolationCombo_B, Library = LibraryCombo_B,
                    HwLength = HwLengthCombo_B, Invert = InvertToggle_B,
                    Build = BuildButton_B, Export = ExportButton_B, Seam = SeamText_B
                }
            };
            // R224: the library combo (the built-in presets) — BOTH channels now
            foreach (string preset in WaveformLibrary.Presets)
            {
                LibraryCombo.Items.Add(preset);
                LibraryCombo_B.Items.Add(preset);
            }
            if (LibraryCombo.Items.Count > 0) LibraryCombo.SelectedIndex = 0;
            if (LibraryCombo_B.Items.Count > 0) LibraryCombo_B.SelectedIndex = 0;
            RefreshChannelFields(0);
            RefreshChannelFields(1);

            // R224: the freehand edit hook (both charts; the handler checks
            // which one is ACTIVE)
            ChartA.FreehandEdit += OnFreehandEdit;
            ChartB.FreehandEdit += OnFreehandEdit;
            // R226: the draggable measurement cursors (per channel)
            ChartA.CursorMoved += delegate { OnChartCursorMoved(_chA, ChartA); };
            ChartB.CursorMoved += delegate { OnChartCursorMoved(_chB, ChartB); };

            SetEditingChannel(false);
            SetView(ViewMode.Ab);
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            // the house shortcut pattern (TestSequenceWindow): the STATIC
            // Keyboard.Modifiers — KeyEventArgs has no KeyboardModifiers
            // member in WPF (that name belongs to other UI stacks).
            if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (UndoStack.CanUndo) { OnUndo(this, e); e.Handled = true; }
            }
            else if (e.Key == Key.Y && Keyboard.Modifiers == ModifierKeys.Control)
            {
                if (UndoStack.CanRedo) { OnRedo(this, e); e.Handled = true; }
            }
            else if (e.Key == Key.Z && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                if (UndoStack.CanRedo) { OnRedo(this, e); e.Handled = true; }
            }
        }

        private enum ViewMode { Ab, Sum, Xy }
        private ViewMode _view;

        // ==================================================================
        // Channel selection + the field swap (nothing is ever lost)
        // ==================================================================
        private ChannelState Active
        {
            get { return _editingB ? _chB : _chA; }
        }

        private void SetEditingChannel(bool b)
        {
            _editingB = b;
            // R228: the fields live in each channel's own page — switching
            // only steers the FOCUS (the pencil, the charts) and scrolls
            // the left column to that channel's page
            PaintSegment(EditChAButton, !_editingB);
            PaintSegment(EditChBButton, _editingB);
            ScrollToChannel(_editingB ? 1 : 0);
            if (_drawMode) ApplyDrawMode();   // the pencil follows the edited channel
            UpdateOpButtons();
        }

        /// <summary>Scroll the left column to a channel's page (page 1 =
        /// channel A; channel B sits below it).</summary>
        private void ScrollToChannel(int i)
        {
            if (LeftScroll == null || i != 1) return;   // A is the top — home
            LeftScroll.UpdateLayout();
            LeftScroll.ScrollToVerticalOffset(LeftScroll.ScrollableHeight);
        }

        /// <summary>Push one channel's authored state into ITS controls
        /// (its own page — the fields never swap between channels).</summary>
        private void RefreshChannelFields(int i)
        {
            ChannelState ch = ChAt(i);
            ChannelControls ui = UiAt(i);
            if (ui == null || ui.Points == null) return;   // during InitializeComponent
            ui.Points.Text = ch.PointsText;
            ui.Expression.Text = ch.ExpressionText;
            ui.SampleRate.Text = ch.Fs > 0
                ? ch.Fs.ToString("0.###", CultureInfo.InvariantCulture) : "48000";
            ui.Length.Text = ch.LengthText;
            ui.Interpolation.SelectedIndex = 0;   // per-build choice, honest v1
            ui.Scale.Text = ch.ScaleText;
            ui.Offset.Text = ch.OffsetText;
            ui.Invert.IsChecked = ch.Invert;
        }

        private void OnEditChA(object sender, RoutedEventArgs e) { SetEditingChannel(false); }
        private void OnEditChB(object sender, RoutedEventArgs e) { SetEditingChannel(true); }

        private static void PaintSegment(Button button, bool active)
        {
            button.Background = (System.Windows.Media.Brush)button.FindResource(
                active ? "Brush.Accent" : "Brush.Surface");
            button.Foreground = (System.Windows.Media.Brush)button.FindResource(
                active ? "Brush.AccentText" : "Brush.Text");
        }

        private void UpdateOpButtons()
        {
            bool has = Active.Table != null && Active.Table.Length > 0;
            string side = _editingB ? "B" : "A";
            for (int i = 0; i < 2; i++)
            {
                UiAt(i).Build.IsEnabled = true;
                UiAt(i).Export.IsEnabled = ChAt(i).Table != null && ChAt(i).Table.Length > 0;
            }
            SendButton.IsEnabled = _chA.Table != null && _chA.Table.Length > 0;
            SendPairButton.IsEnabled = SendButton.IsEnabled
                && _chB.Table != null && _chB.Table.Length > 0;
            UndoButton.IsEnabled = UndoStack.CanUndo;
            RedoButton.IsEnabled = UndoStack.CanRedo;
            DrawToggleButton.Content = "Draw: " + side + (_drawMode ? " ●" : "");
            HintText.Text = has
                ? "Editing channel " + side + " — its table has " + Active.Table.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples. Ops and the output arithmetic apply to " + side + "."
                : "Editing channel " + side + " — build its table first (points · expression · import).";
        }

        /// <summary>R224: record the ACTIVE table BEFORE a destructive
        /// edit (an op, a math result, a draw stroke). Non-destructive
        /// loads (a fresh build/import) clear the history — the new table
        /// is a new authoring, not an edit of the old one.</summary>
        private void PushUndo(string label)
        {
            if (Active.Table != null && Active.Table.Length > 0)
            {
                UndoStack.Push(Active.Table, label);
            }
        }

        private void PushUndoOn(ChannelState ch, ArbEditStack stack, string label)
        {
            if (ch.Table != null && ch.Table.Length > 0)
            {
                stack.Push(ch.Table, label);
            }
        }

        private void OnUndo(object sender, RoutedEventArgs e)
        {
            double[] table;
            string label;
            if (!UndoStack.Undo(out table, out label))
            {
                HintText.Text = "Nothing to undo on channel " + (_editingB ? "B" : "A") + ".";
                return;
            }
            Active.Table = table;
            Active.LengthText = table.Length.ToString(CultureInfo.InvariantCulture);
            Active.SourceNote = Active.SourceNote + " · undone '" + label + "'";
            RenderAll();
            UpdateOpButtons();
            HintText.Text = "Undone on " + (_editingB ? "B" : "A") + ": '" + label + "'.";
        }

        private void OnRedo(object sender, RoutedEventArgs e)
        {
            double[] table;
            string label;
            if (!UndoStack.Redo(out table, out label))
            {
                HintText.Text = "Nothing to redo on channel " + (_editingB ? "B" : "A") + ".";
                return;
            }
            Active.Table = table;
            Active.LengthText = table.Length.ToString(CultureInfo.InvariantCulture);
            RenderAll();
            UpdateOpButtons();
            HintText.Text = "Re-done on " + (_editingB ? "B" : "A") + ": '" + label + "'.";
        }

        // ==================================================================
        // Table sources (the ACTIVE channel; Track builds both)
        // ==================================================================
        private PointInterpolation SelectedInterpolation(int i)
        {
            switch (UiAt(i).Interpolation.SelectedIndex)
            {
                case 1: return PointInterpolation.Step;
                case 2: return PointInterpolation.Smooth;
                default: return PointInterpolation.Linear;
            }
        }

        private bool TryGetSettings(int i, out double fs, out int length)
        {
            fs = 0;
            length = 0;
            if (!TryParseDouble(UiAt(i).SampleRate.Text, out fs) || fs <= 0)
            {
                HintText.Text = "Sample rate must be a positive number (channel "
                    + (i == 1 ? "B" : "A") + ").";
                return false;
            }
            if (!TryParseInt(UiAt(i).Length.Text, out length) || length <= 0 || length > 16 * 1024 * 1024)
            {
                HintText.Text = "Length must be 1..16777216 samples (channel "
                    + (i == 1 ? "B" : "A") + ").";
                return false;
            }
            return true;
        }

        private void StashFields(int i)
        {
            ChannelState ch = ChAt(i);
            ChannelControls ui = UiAt(i);
            ch.PointsText = ui.Points.Text;
            ch.ExpressionText = ui.Expression.Text;
            ch.LengthText = ui.Length.Text;
        }

        /// <summary>Build into channel i — and, when Track is on and i is
        /// A, into BOTH (the Siglent canon: B mirrors A).</summary>
        private void BuiltTable(int i, double[] table, double fs, string source)
        {
            ChannelState ch = ChAt(i);
            UndoAt(i).Clear();   // a fresh build is a new authoring, not an edit
            ch.Table = table;
            ch.Fs = fs;
            ch.SourceNote = source;
            ch.LengthText = table.Length.ToString(CultureInfo.InvariantCulture);
            UiAt(i).Length.Text = ch.LengthText;
            StashFields(i);
            if (TrackToggle.IsChecked == true && i == 0)
            {
                _chB.Table = (double[])table.Clone();
                _chB.Fs = fs;
                _chB.SourceNote = source + " (tracked)";
                _chB.LengthText = ch.LengthText;
                RefreshChannelFields(1);
            }
            UpdateOpButtons();
            RenderAll();
        }

        private void OnBuildFromPoints(object sender, RoutedEventArgs e)
        {
            int i = ChIndexOf(sender);
            double fs;
            int length;
            if (!TryGetSettings(i, out fs, out length)) return;

            try
            {
                PointInterpolation interpolation = SelectedInterpolation(i);
                double[] table = PointWave.Build(PointWave.Parse(UiAt(i).Points.Text), interpolation, length);
                BuiltTable(i, table, fs, "points (" + interpolation + ")");
            }
            catch (Exception ex)
            {
                HintText.Text = "Points: " + ex.Message;
            }
        }

        private void OnGenerate(object sender, RoutedEventArgs e)
        {
            int i = ChIndexOf(sender);
            double fs;
            int length;
            if (!TryGetSettings(i, out fs, out length)) return;

            string expression = UiAt(i).Expression.Text;
            double result;
            string error;
            if (!ExpressionEvaluator.TryEvaluate(expression, 0, 0, fs, out result, out error))
            {
                HintText.Text = "Expression: " + error;
                return;
            }

            try
            {
                double[] table = ExpressionEvaluator.Sample(expression, fs, length);
                BuiltTable(i, table, fs, "expression");
            }
            catch (Exception ex)
            {
                HintText.Text = "Expression: " + ex.Message;
            }
        }

        private void OnImportWav(object sender, RoutedEventArgs e)
        {
            int i = ChIndexOf(sender);
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "WAV files (*.wav)|*.wav|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                double[][] channels;
                double fs;
                int bits;
                bool isFloat;
                WaveImport.FromWavMulti(File.ReadAllBytes(dialog.FileName),
                    out channels, out fs, out bits, out isFloat);
                if (channels.Length >= 2)
                {
                    // R224: the STEREO SPLIT — L lands in THIS channel, R in
                    // the other (both histories preserved).
                    ChannelState ch = ChAt(i);
                    ChannelState other = ChAt(1 - i);
                    PushUndoOn(ch, UndoAt(i), "stereo import (was L)");
                    PushUndoOn(other, UndoAt(1 - i), "stereo import (was R)");
                    ch.Table = channels[0];
                    ch.Fs = fs;
                    ch.SourceNote = "WAV stereo L (" + bits + "-bit " + (isFloat ? "float" : "PCM") + ")";
                    ch.LengthText = channels[0].Length.ToString(CultureInfo.InvariantCulture);
                    other.Table = channels[1];
                    other.Fs = fs;
                    other.SourceNote = "WAV stereo R (" + bits + "-bit " + (isFloat ? "float" : "PCM") + ")";
                    other.LengthText = channels[1].Length.ToString(CultureInfo.InvariantCulture);
                    RefreshChannelFields(0);
                    RefreshChannelFields(1);
                    UpdateOpButtons();
                    RenderAll();
                    HintText.Text = "Stereo WAV: L -> channel " + (i == 1 ? "B" : "A")
                        + ", R -> channel " + (i == 1 ? "A" : "B") + " (" + channels[0].Length.ToString("N0", CultureInfo.InvariantCulture)
                        + " frames @ " + fs.ToString("0.###", CultureInfo.InvariantCulture) + " Hz; undo brings both back).";
                }
                else
                {
                    BuiltTable(i, channels[0], fs, "WAV import (" + bits + "-bit "
                        + (isFloat ? "float" : "PCM") + ", mono)");
                    UiAt(i).SampleRate.Text = fs.ToString("0.###", CultureInfo.InvariantCulture);
                }
            }
            catch (Exception ex)
            {
                HintText.Text = "WAV import: " + ex.Message;
            }
        }

        private void OnImportCsv(object sender, RoutedEventArgs e)
        {
            int i = ChIndexOf(sender);
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "CSV files (*.csv)|*.csv|Text files (*.txt)|*.txt|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                double fs;
                int length;
                if (!TryGetSettings(i, out fs, out length))
                {
                    return;   // fs needed for the preview time axis
                }
                double[] table = WaveImport.FromCsv(File.ReadAllText(dialog.FileName));
                if (table.Length == 0)
                {
                    HintText.Text = "CSV import: no samples found in the file.";
                    return;
                }
                BuiltTable(i, table, fs, "CSV import");
            }
            catch (Exception ex)
            {
                HintText.Text = "CSV import: " + ex.Message;
            }
        }

        private void OnExportCsv(object sender, RoutedEventArgs e)
        {
            int i = ChIndexOf(sender);
            double[] table = Effective(ChAt(i));
            if (table == null || table.Length == 0)
            {
                HintText.Text = "Build channel " + (i == 1 ? "B" : "A") + " first — export needs samples.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV sample table (*.csv)|*.csv",
                FileName = "arbitrary-wave-" + (i == 1 ? "B" : "A")
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                File.WriteAllText(dialog.FileName, WaveImport.ToCsv(table), System.Text.Encoding.UTF8);
                HintText.Text = "Exported " + table.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples (the channel's OUTPUT table) to " + dialog.FileName;
            }
            catch (Exception ex)
            {
                HintText.Text = "Export failed: " + ex.Message;
            }
        }

        // ==================================================================
        // TABLE ops (geometry — ArbTableOps, mirror-pinned)
        // ==================================================================
        private void OnOpReverse(object sender, RoutedEventArgs e)
        {
            int i = ChIndexOf(sender);
            if (NoTable(i)) return;
            PushUndoOn(ChAt(i), UndoAt(i), "reverse");
            ChannelState ch = ChAt(i);
            ch.Table = ArbTableOps.Reverse(ch.Table);
            ch.SourceNote = ch.SourceNote + " · reversed";
            RenderAll();
            HintText.Text = "Reversed channel " + (i == 1 ? "B" : "A") + " (the anchors stay authored — a rebuild starts clean).";
        }

        private void OnOpRotate(object sender, RoutedEventArgs e)
        {
            int i = ChIndexOf(sender);
            if (NoTable(i)) return;
            int samples;
            if (!TryParseInt(UiAt(i).Rotate.Text, out samples))
            {
                HintText.Text = "Rotate: the sample count must be a whole number (negative = advanced).";
                return;
            }
            PushUndoOn(ChAt(i), UndoAt(i), "rotate " + samples);
            ChannelState ch = ChAt(i);
            ch.Table = ArbTableOps.Rotate(ch.Table, samples);
            ch.SourceNote = ch.SourceNote + " · rotated " + samples;
            RenderAll();
        }

        private void OnOpNormalize(object sender, RoutedEventArgs e)
        {
            int i = ChIndexOf(sender);
            if (NoTable(i)) return;
            double peak;
            if (!TryParseDouble(UiAt(i).Peak.Text, out peak))
            {
                HintText.Text = "Normalize: the peak must be a number.";
                return;
            }
            try
            {
                PushUndoOn(ChAt(i), UndoAt(i), "normalize");
                ChannelState ch = ChAt(i);
                ch.Table = ArbTableOps.NormalizeToPeak(ch.Table, peak);
                ch.SourceNote = ch.SourceNote + " · normalized";
                RenderAll();
            }
            catch (Exception ex)
            {
                HintText.Text = "Normalize: " + ex.Message;
            }
        }

        private void OnOpResample(object sender, RoutedEventArgs e)
        {
            int i = ChIndexOf(sender);
            if (NoTable(i)) return;
            int newLength;
            if (!TryParseInt(UiAt(i).Resample.Text, out newLength))
            {
                HintText.Text = "Resample: the length must be a whole number of samples.";
                return;
            }
            try
            {
                PushUndoOn(ChAt(i), UndoAt(i), "resample");
                ChannelState ch = ChAt(i);
                ch.Table = ArbTableOps.Resample(ch.Table, newLength);
                ch.LengthText = newLength.ToString(CultureInfo.InvariantCulture);
                UiAt(i).Length.Text = ch.LengthText;
                ch.SourceNote = ch.SourceNote + " · resampled";
                RenderAll();
            }
            catch (Exception ex)
            {
                HintText.Text = "Resample: " + ex.Message;
            }
        }

        // ==================================================================
        // R224: the library load, the table math, the smooth
        // ==================================================================
        private void OnLoadLibrary(object sender, RoutedEventArgs e)
        {
            int i = ChIndexOf(sender);
            double fs;
            int length;
            if (!TryGetSettings(i, out fs, out length)) return;
            string name = UiAt(i).Library.SelectedItem as string;
            if (string.IsNullOrEmpty(name))
            {
                HintText.Text = "Library: pick a preset first.";
                return;
            }
            try
            {
                double[] table = WaveformLibrary.Build(name, length);
                BuiltTable(i, table, fs, "library: " + name);
                HintText.Text = "Loaded '" + name + "' (" + length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples, one period) into channel " + (i == 1 ? "B" : "A") + ".";
            }
            catch (Exception ex)
            {
                HintText.Text = "Library: " + ex.Message;
            }
        }

        private void OnMathApply(object sender, RoutedEventArgs e)
        {
            double[] a = Effective(_chA);
            double[] b = Effective(_chB);
            if (a == null || b == null)
            {
                HintText.Text = "Math: both channels need tables (A and B).";
                return;
            }
            char op = MathOpCombo.SelectedIndex == 1 ? '-' : MathOpCombo.SelectedIndex == 2 ? '*' : '+';
            bool intoB = MathTargetCombo.SelectedIndex == 1;
            ChannelState target = intoB ? _chB : _chA;
            ArbEditStack targetUndo = intoB ? _undoB : _undoA;
            try
            {
                bool truncated;
                long lcm;
                double[] result = ArbTableOps.CombineLoop(a, _chA.Fs, b, _chB.Fs, op,
                    SumCapSamples, out truncated, out lcm);
                PushUndoOn(target, targetUndo, "math " + (op == '+' ? "A+B" : op == '-' ? "A-B" : "A*B"));
                target.Table = result;
                target.Fs = _chA.Fs;   // one clock (CombineLoop enforced it)
                target.LengthText = result.Length.ToString(CultureInfo.InvariantCulture);
                target.SourceNote = target.SourceNote + " · math "
                    + (op == '+' ? "A+B" : op == '-' ? "A-B" : "A*B");
                RefreshChannelFields(0);
                RefreshChannelFields(1);
                UpdateOpButtons();
                RenderAll();
                HintText.Text = "Math: " + (op == '+' ? "A+B" : op == '-' ? "A-B" : "A*B")
                    + " landed in " + (intoB ? "B" : "A") + " — " + result.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples (the LCM beat; " + (truncated ? "capped at 16M — honest truncation)" : "the full period)");
            }
            catch (Exception ex)
            {
                HintText.Text = "Math: " + ex.Message;
            }
        }

        private void OnSmooth(object sender, RoutedEventArgs e)
        {
            int i = ChIndexOf(sender);
            if (NoTable(i)) return;
            ChannelState ch = ChAt(i);
            int window;
            if (!TryParseInt(UiAt(i).SmoothWindow.Text, out window) || window < 1 || window > ch.Table.Length)
            {
                HintText.Text = "Smooth: the window must be 1.." + ch.Table.Length.ToString("N0", CultureInfo.InvariantCulture) + " samples.";
                return;
            }
            PushUndoOn(ch, UndoAt(i), "smooth " + window);
            ch.Table = ArbTableOps.Smooth(ch.Table, window);
            ch.SourceNote = ch.SourceNote + " · smoothed";
            RenderAll();
            UpdateOpButtons();
        }

        // ==================================================================
        // R224: the DRAW-ON-CHART (the freehand pencil) + the peak markers
        // ==================================================================
        private void OnDrawToggle(object sender, RoutedEventArgs e)
        {
            if (!_drawMode)
            {
                if (Active.Table == null || Active.Table.Length == 0)
                {
                    HintText.Text = "Draw: build channel " + (_editingB ? "B" : "A") + " first.";
                    return;
                }
                if (Active.Table.Length > DrawMaxSamples)
                {
                    HintText.Text = "Draw: the table holds " + Active.Table.Length.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples (the cap is " + DrawMaxSamples.ToString("N0", CultureInfo.InvariantCulture)
                        + ") - use the ops and the sources for edits this large.";
                    return;
                }
                _drawMode = true;
                // R226: the pencil owns the pointer — the cursors step aside
                if (CursorsToggle != null && CursorsToggle.IsChecked == true)
                {
                    CursorsToggle.IsChecked = false;   // its handler just re-renders
                }
            }
            else
            {
                _drawMode = false;
            }
            ApplyDrawMode();
            UpdateOpButtons();
            HintText.Text = _drawMode
                ? "Draw ON for channel " + (_editingB ? "B" : "A") + ": left-drag on its chart paints samples (gaps fill linearly); one stroke = one undo."
                : "Draw off - the chart's rubber-band zoom is back.";
        }

        /// <summary>The pencil rides the ACTIVE channel's chart only; the
        /// other chart keeps its normal modifiers.</summary>
        private void ApplyDrawMode()
        {
            ChartA.SetEditMode(_drawMode && !_editingB);
            ChartB.SetEditMode(_drawMode && _editingB);
        }

        private void OnFreehandEdit(object sender, SimpleLineChart.FreehandEditEventArgs e)
        {
            if (!_drawMode) return;
            SimpleLineChart chart = sender as SimpleLineChart;
            if (_editingB != (chart == ChartB)) return;   // only the ACTIVE channel's chart
            if (Active.Table == null || Active.Table.Length == 0 || Active.Fs <= 0) return;

            int index = (int)Math.Round(e.TimeSec * Active.Fs);
            if (index < 0 || index >= Active.Table.Length) return;   // the drag left the span

            // WYSIWYG: the chart shows out = sign*scale*v + dc, so the pen
            // writes the INVERSE: v = (y - dc) / (sign*scale).
            double scale, offset;
            if (!TryParseDouble(Active.ScaleText, out scale)) scale = 1;
            if (!TryParseDouble(Active.OffsetText, out offset)) offset = 0;
            double sign = Active.Invert ? -1.0 : 1.0;
            double divisor = sign * scale;
            double value = divisor != 0 ? (e.Value - offset) / divisor : e.Value;

            if (e.IsStrokeStart)
            {
                PushUndo("draw stroke");
                _drawLastIndex = -1;
            }
            Active.Table = ArbTableOps.GapFill(Active.Table, _drawLastIndex, _drawLastValue, index, value);
            _drawLastIndex = index;
            _drawLastValue = value;
            RenderAll();
        }

        private void OnPeaksToggle(object sender, RoutedEventArgs e)
        {
            if (PeaksToggle == null) return;   // during InitializeComponent
            _markPeaks = PeaksToggle.IsChecked == true;
            RenderAll();
        }

        private bool NoTable(int i)
        {
            ChannelState ch = ChAt(i);
            if (ch.Table == null || ch.Table.Length == 0)
            {
                HintText.Text = "Build channel " + (i == 1 ? "B" : "A") + " first — the ops need a table.";
                return true;
            }
            return false;
        }

        // ==================================================================
        // CHANNEL arithmetic (live: scale / offset / invert)
        // ==================================================================
        private void OnChannelParameterChanged(object sender, RoutedEventArgs e)
        {
            if (_ui == null) return;   // during InitializeComponent
            int i = ChIndexOf(sender);
            ChannelState ch = ChAt(i);
            ChannelControls ui = UiAt(i);
            if (ui.Scale == null) return;
            ch.ScaleText = ui.Scale.Text;
            ch.OffsetText = ui.Offset.Text;
            ch.Invert = ui.Invert.IsChecked == true;
            if (ch.Table != null && ch.Table.Length > 0) RenderAll();
        }

        /// <summary>The channel's OUTPUT table: out = ±scale·v + dc (the
        /// Keysight law — the offset survives the invert).</summary>
        private double[] Effective(ChannelState ch)
        {
            if (ch.Table == null || ch.Table.Length == 0) return null;
            double scale, offset;
            if (!TryParseDouble(ch.ScaleText, out scale)) scale = 1;
            if (!TryParseDouble(ch.OffsetText, out offset)) offset = 0;
            return ArbTableOps.ApplyChannel(ch.Table, scale, offset, ch.Invert);
        }

        // ==================================================================
        // R225: THE LOOP SEAM — the wrap continuity law
        // (ρ = |x[0] − x[N−1]| / max natural step; SEAMLESS ⟺ ρ ≤ 1.05)
        // ==================================================================
        private static string FormatRho(double rho)
        {
            return double.IsInfinity(rho) ? "∞" : rho.ToString("0.###", CultureInfo.InvariantCulture);
        }

        /// <summary>One channel's seam story for the panel.</summary>
        private string DescribeSeam(ChannelState ch)
        {
            double[] effective = Effective(ch);
            if (effective == null) return "no table yet";
            double rho = LoopSeam.SeamRatio(effective);
            return "ρ=" + FormatRho(rho) + (LoopSeam.IsSeamless(effective)
                ? " ✓ seamless (N=" + effective.Length.ToString("N0", CultureInfo.InvariantCulture) + ")"
                : " ✗ FAILS — SNAP or crossfade");
        }

        private void UpdateSeamText()
        {
            if (_ui == null || UiAt(0).Seam == null) return;   // during InitializeComponent
            UiAt(0).Seam.Text = "A: " + DescribeSeam(_chA);
            UiAt(1).Seam.Text = "B: " + DescribeSeam(_chB);
        }

        private void OnSeamSnap(object sender, RoutedEventArgs e)
        {
            int idx = ChIndexOf(sender);
            if (NoTable(idx)) return;
            double[] table = ChAt(idx).Table;
            if (table.Length < 16)
            {
                HintText.Text = "Seam snap: the table needs at least 16 samples.";
                return;
            }
            double rhoBefore = LoopSeam.SeamRatio(table);
            if (LoopSeam.IsSeamless(table))
            {
                HintText.Text = "Channel " + (idx == 1 ? "B" : "A") + " already passes the seam law (ρ="
                    + FormatRho(rhoBefore) + ") — nothing to fix.";
                return;
            }
            double period, strength, rhoAfter;
            int cycles;
            LoopSeam.LoopClosureReport closure;
            // R228: the EQUILIBRIUM CLOSURE — both axes, absolute volts
            double[] snapped = LoopSeam.SnapToLength(table, table.Length,
                out period, out strength, out rhoAfter, out cycles, out closure);
            if (snapped == null)
            {
                HintText.Text = "Seam snap REFUSED for channel " + (_editingB ? "B" : "A")
                    + (strength <= 0
                        ? " — the period is not measurable (fewer than ~2.5 cycles in the table; record a longer table)"
                        : " — the content is not stationary enough (strength "
                            + strength.ToString("0.00", CultureInfo.InvariantCulture) + " < 0.75)")
                    + ". Crossfade instead: the wrap step becomes a ramp.";
                return;
            }
            if (closure.Path == "noop")
            {
                HintText.Text = "Channel " + (idx == 1 ? "B" : "A") + " already passes the seam law (ρ="
                    + FormatRho(rhoBefore) + ") — a BIT-EXACT no-op, not one sample touched.";
                return;
            }
            ChannelState ch = ChAt(idx);
            PushUndoOn(ch, UndoAt(idx), "seam closure (pinned)");
            ch.Table = snapped;
            ch.SourceNote = ch.SourceNote + " · seam-closed in place (ρ "
                + FormatRho(rhoBefore) + "→" + FormatRho(rhoAfter) + ")";
            RenderAll();
            string fold = "";
            if (cycles > 0 && ch.Fs > 0)
            {
                fold = " The loop pitch lands on the fs/N grid: f' = K·fs/N = "
                    + (cycles * ch.Fs / snapped.Length).ToString("0.########", CultureInfo.InvariantCulture)
                    + " Hz (the fold — an N-point table cannot hold every frequency; measure it with the cursors).";
            }
            HintText.Text = "Seam closed for channel " + (idx == 1 ? "B" : "A") + " — EQUILIBRIUM, both axes: "
                + "the wrap's value error "
                + EngineeringFormat.Format(closure.ValidationErrorBefore, "V") + " → "
                + EngineeringFormat.Format(Math.Abs(closure.ValidationErrorAfter) < 1e-12
                    ? 0 : closure.ValidationErrorAfter, "V")
                + ", the slope kink "
                + EngineeringFormat.Format(closure.SlopeErrorBefore, "V") + " → "
                + EngineeringFormat.Format(Math.Abs(closure.SlopeErrorAfter) < 1e-12
                    ? 0 : closure.SlopeErrorAfter, "V")
                + " (" + closure.Path + (closure.Path == "refined" ? " to sub-sample precision" : "") + "). "
                + snapped.Length.ToString("N0", CultureInfo.InvariantCulture) + " samples stay "
                + snapped.Length.ToString("N0", CultureInfo.InvariantCulture)
                + (cycles > 0 ? " (K=" + cycles + " whole cycles)" : "")
                + ", ρ " + FormatRho(rhoBefore) + " → " + FormatRho(rhoAfter)
                + (LoopSeam.IsSeamless(snapped) ? " ✓ seamless — the wrap now continues naturally." : " (still failing — crossfade).")
                + fold;
        }

        private void OnSeamCrossfade(object sender, RoutedEventArgs e)
        {
            int i = ChIndexOf(sender);
            if (NoTable(i)) return;
            ChannelState ch = ChAt(i);
            int window;
            if (!TryParseInt(UiAt(i).Crossfade.Text, out window))
            {
                HintText.Text = "Crossfade: the window must be a whole number of samples.";
                return;
            }
            if (window < 1 || window >= ch.Table.Length)
            {
                HintText.Text = "Crossfade: the window must be 1.." + (ch.Table.Length - 1)
                    + " samples (the table has " + ch.Table.Length.ToString("N0", CultureInfo.InvariantCulture) + ").";
                return;
            }
            double rhoBefore = LoopSeam.SeamRatio(ch.Table);
            PushUndoOn(ch, UndoAt(i), "seam crossfade " + window);
            ch.Table = LoopSeam.Crossfade(ch.Table, window);
            double rhoAfter = LoopSeam.SeamRatio(ch.Table);
            ch.SourceNote = ch.SourceNote + " · crossfaded w=" + window
                + " (ρ " + FormatRho(rhoBefore) + "→" + FormatRho(rhoAfter) + ")";
            RenderAll();
            HintText.Text = "Crossfaded channel " + (i == 1 ? "B" : "A") + " over " + window
                + " samples: ρ " + FormatRho(rhoBefore) + " → " + FormatRho(rhoAfter)
                + (LoopSeam.IsSeamless(ch.Table) ? " ✓ seamless." : " — still failing (try a longer window or SNAP).");
        }

        private void OnBuildHwTable(object sender, RoutedEventArgs e)
        {
            int hwIdx = ChIndexOf(sender);
            if (NoTable(hwIdx)) return;
            ComboBoxItem item = UiAt(hwIdx).HwLength.SelectedItem as ComboBoxItem;
            int target;
            if (item == null || !TryParseInt(item.Content.ToString(), out target))
            {
                HintText.Text = "HW table: pick a ladder length first.";
                return;
            }
            ChannelState ch = ChAt(hwIdx);
            double[] table = ch.Table;
            if (table.Length < 16)
            {
                HintText.Text = "HW table: the source needs at least 16 samples.";
                return;
            }
            // 1) the law first: a seamless table goes straight to the ladder
            // 2) a failing table tries the snap (whole cycles); a refusal
            //    keeps the content and takes the crossfade path
            // 3) the loop resample maps the loop onto the loop — whole
            //    cycles survive ANY ladder length
            // 4) if the law still fails at the ladder: crossfade, reported
            string story = "";
            // R226: the pinned snap covers every path — a seamless table at
            // the target is a no-op, at another length it resamples, a
            // failing one snaps to K whole cycles THEN resamples to exactly
            // the ladder length (the cycles survive any length)
            double hwPeriod, hwStrength, hwRho;
            int hwCycles;
            double[] hw = LoopSeam.SnapToLength(table, target,
                out hwPeriod, out hwStrength, out hwRho, out hwCycles);
            if (hw == null)
            {
                story = "snap refused (content not stationary), ";
                hw = LoopSeam.ResampleLoop(table, target);
            }
            else if (hwCycles > 0)
            {
                story = "snapped to " + hwCycles + " whole cycles (ρ→" + FormatRho(hwRho) + "), ";
            }
            if (!LoopSeam.IsSeamless(hw))
            {
                int window = Math.Min(64, Math.Max(8, target / 32));
                hw = LoopSeam.Crossfade(hw, window);
                story += "crossfaded w=" + window + ", ";
            }
            double rhoFinal = LoopSeam.SeamRatio(hw);
            PushUndoOn(ch, UndoAt(hwIdx), "HW table " + target);
            ch.Table = hw;
            ch.LengthText = target.ToString(CultureInfo.InvariantCulture);
            UiAt(hwIdx).Length.Text = ch.LengthText;
            ch.SourceNote = ch.SourceNote + " · HW " + target + " (ρ " + FormatRho(rhoFinal) + ")";
            RenderAll();
            HintText.Text = "HW table built for channel " + (hwIdx == 1 ? "B" : "A") + ": " + story
                + table.Length.ToString("N0", CultureInfo.InvariantCulture) + "→"
                + target.ToString("N0", CultureInfo.InvariantCulture)
                + " samples, ρ=" + FormatRho(rhoFinal)
                + (LoopSeam.IsSeamless(hw) ? " ✓ seamless — this is what the micro's pin plays."
                    : " ✗ STILL FAILING — the content fights the ladder; record it longer or crossfade by hand.")
                + " The loop duration is now " + target.ToString("N0", CultureInfo.InvariantCulture)
                + " samples (the pitch follows the length).";
        }

        // ==================================================================
        // R226: THE MEASUREMENT CURSORS (A/B time · C/D voltage) + the seam
        // guides (midline + start/end) — the sample-exact readout that
        // feeds the Signal Generator
        // ==================================================================
        private void OnSeamGuidesToggle(object sender, RoutedEventArgs e)
        {
            if (SeamGuidesToggle == null) return;   // during InitializeComponent
            _seamGuides = SeamGuidesToggle.IsChecked == true;
            RenderAll();
        }

        private void OnCursorsToggle(object sender, RoutedEventArgs e)
        {
            if (CursorsToggle == null) return;   // during InitializeComponent
            if (CursorsToggle.IsChecked == true && _drawMode)
            {
                CursorsToggle.IsChecked = false;   // re-fires this handler (off): plain re-render
                HintText.Text = "Cursors: turn Draw off first — the pencil owns the pointer while it is on.";
                return;
            }
            RenderAll();
        }

        /// <summary>Place/re-place the cursors on one chart: the stored
        /// positions when they exist, otherwise the honest defaults — A/B
        /// at the measured period (the first two rising midline crossings),
        /// C/D at the table's max/min (ΔV = Vpp).</summary>
        private void ApplyCursors(ChannelState ch, SimpleLineChart chart)
        {
            if (CursorsToggle == null) return;
            double[] eff = Effective(ch);
            bool on = CursorsToggle.IsChecked == true && eff != null && eff.Length >= 2 && ch.Fs > 0;
            if (!on)
            {
                chart.SetCursors(false, false, 0, 0, 0, 0);
                return;
            }
            double duration = (eff.Length - 1) / ch.Fs;
            if (!ch.CursorsPlaced)
            {
                int s1, s2;
                ArbTableOps.AutoTimeCursors(eff, out s1, out s2);
                double min = eff[0], max = eff[0];
                for (int i = 1; i < eff.Length; i++)
                {
                    if (eff[i] < min) min = eff[i];
                    if (eff[i] > max) max = eff[i];
                }
                ch.CursorTimeA = s1 / ch.Fs;
                ch.CursorTimeB = s2 / ch.Fs;
                ch.CursorVoltC = max;
                ch.CursorVoltD = min;
                ch.CursorsPlaced = true;
            }
            // clamp into the window (a rebuild may have shortened it)
            if (ch.CursorTimeA < 0) ch.CursorTimeA = 0;
            if (ch.CursorTimeB < 0) ch.CursorTimeB = 0;
            if (ch.CursorTimeA > duration) ch.CursorTimeA = duration;
            if (ch.CursorTimeB > duration) ch.CursorTimeB = duration;
            chart.SetCursors(true, true, ch.CursorTimeA, ch.CursorTimeB, ch.CursorVoltC, ch.CursorVoltD);
        }

        private void OnChartCursorMoved(ChannelState ch, SimpleLineChart chart)
        {
            if (CursorsToggle == null || CursorsToggle.IsChecked != true) return;
            double a, b, c, d;
            chart.GetCursorPositions(out a, out b, out c, out d);
            ch.CursorTimeA = a;
            ch.CursorTimeB = b;
            ch.CursorVoltC = c;
            ch.CursorVoltD = d;
            UpdateCursorReadout();
        }

        private void UpdateCursorReadout()
        {
            if (CursorReadoutText == null) return;
            if (CursorsToggle == null || CursorsToggle.IsChecked != true)
            {
                CursorReadoutText.Text = "";
                return;
            }
            string a = DescribeCursors("A", _chA);
            string b = DescribeCursors("B", _chB);
            CursorReadoutText.Text = a.Length == 0 && b.Length == 0
                ? ""
                : (a + b).TrimEnd(' ', '·');
        }

        /// <summary>One channel's cursor story, SAMPLE-EXACT: the readout
        /// snaps the dragged positions to the sample grid, so Δt and
        /// f = fs/Δsmp are the honest numbers you can type into the Signal
        /// Generator (a 1024-point table holds 984.375 Hz, not 1000.000).</summary>
        private string DescribeCursors(string label, ChannelState ch)
        {
            double[] eff = Effective(ch);
            if (eff == null || eff.Length < 2 || ch.Fs <= 0) return "";
            int n = eff.Length;
            int s1 = (int)Math.Round(ch.CursorTimeA * ch.Fs);
            int s2 = (int)Math.Round(ch.CursorTimeB * ch.Fs);
            if (s1 < 0) s1 = 0;
            if (s1 > n - 1) s1 = n - 1;
            if (s2 < 0) s2 = 0;
            if (s2 > n - 1) s2 = n - 1;
            int span = Math.Abs(s2 - s1);
            double dt = span / ch.Fs;
            // R227: the measured fs/Δsmp is the PIN frequency only on the
            // loop grid (the span divides the table); otherwise the looping
            // pin plays the nearest grid point — the readout says so. Real
            // metrology, not a display number.
            string f = "—";
            if (span > 0)
            {
                int gridK;
                bool onGrid;
                double gridHz = LoopSeam.LoopFrequency(ch.Fs / span, ch.Fs, n, out gridK, out onGrid);
                f = onGrid
                    ? (ch.Fs / span).ToString("0.########", CultureInfo.InvariantCulture) + " Hz ✓grid"
                    : (ch.Fs / span).ToString("0.########", CultureInfo.InvariantCulture)
                        + " → pin " + gridHz.ToString("0.########", CultureInfo.InvariantCulture)
                        + " Hz (K=" + gridK + ")";
            }
            return label + ": Δt " + EngineeringFormat.Format(dt, "s")
                + " (" + s1.ToString(CultureInfo.InvariantCulture)
                + "→" + s2.ToString(CultureInfo.InvariantCulture) + " smp)"
                + " · f " + f
                + " · C " + EngineeringFormat.Format(ch.CursorVoltC, "V")
                + " · D " + EngineeringFormat.Format(ch.CursorVoltD, "V")
                + " · ΔV " + EngineeringFormat.Format(Math.Abs(ch.CursorVoltD - ch.CursorVoltC), "V")
                + "   ·   ";
        }

        // ==================================================================
        // Copy / swap / track (the pair tools)
        // ==================================================================
        private void OnCopyToB(object sender, RoutedEventArgs e) { CopyChannel(_chA, _chB, "A→B"); }
        private void OnCopyToA(object sender, RoutedEventArgs e) { CopyChannel(_chB, _chA, "B→A"); }

        private void CopyChannel(ChannelState from, ChannelState to, string label)
        {
            if (from.Table == null || from.Table.Length == 0)
            {
                HintText.Text = "Nothing to copy — channel " + (from == _chA ? "A" : "B") + " has no table.";
                return;
            }
            to.Table = (double[])from.Table.Clone();
            to.Fs = from.Fs;
            to.SourceNote = from.SourceNote + " (copied " + label + ")";
            to.PointsText = from.PointsText;
            to.ExpressionText = from.ExpressionText;
            to.LengthText = from.LengthText;
            to.ScaleText = from.ScaleText;
            to.OffsetText = from.OffsetText;
            to.Invert = from.Invert;
            RefreshChannelFields(0);
            RefreshChannelFields(1);
            UpdateOpButtons();
            RenderAll();
            HintText.Text = "Copied " + label + " (" + to.Table.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples + the channel settings).";
        }

        private void OnSwapChannels(object sender, RoutedEventArgs e)
        {
            if ((_chA.Table == null || _chA.Table.Length == 0)
                && (_chB.Table == null || _chB.Table.Length == 0))
            {
                HintText.Text = "Nothing to swap — build a channel first.";
                return;
            }
            var t = _chA.Table; _chA.Table = _chB.Table; _chB.Table = t;
            double fs = _chA.Fs; _chA.Fs = _chB.Fs; _chB.Fs = fs;
            string s = _chA.SourceNote; _chA.SourceNote = _chB.SourceNote; _chB.SourceNote = s;
            s = _chA.PointsText; _chA.PointsText = _chB.PointsText; _chB.PointsText = s;
            s = _chA.ExpressionText; _chA.ExpressionText = _chB.ExpressionText; _chB.ExpressionText = s;
            s = _chA.LengthText; _chA.LengthText = _chB.LengthText; _chB.LengthText = s;
            s = _chA.ScaleText; _chA.ScaleText = _chB.ScaleText; _chB.ScaleText = s;
            s = _chA.OffsetText; _chA.OffsetText = _chB.OffsetText; _chB.OffsetText = s;
            bool inv = _chA.Invert; _chA.Invert = _chB.Invert; _chB.Invert = inv;
            RefreshChannelFields(0);        // R228: both channels' own pages reload
            RefreshChannelFields(1);
            SetEditingChannel(_editingB);   // focus + scroll (same side)
            RenderAll();
            HintText.Text = "Swapped A and B.";
        }

        // ==================================================================
        // Views: A·B / SUM / XY  (+ the V/div + s/div rungs)
        // ==================================================================
        private void SetView(ViewMode mode)
        {
            _view = mode;
            ViewAbPanel.Visibility = mode == ViewMode.Ab ? Visibility.Visible : Visibility.Collapsed;
            ViewSumPanel.Visibility = mode == ViewMode.Sum ? Visibility.Visible : Visibility.Collapsed;
            ViewXyPanel.Visibility = mode == ViewMode.Xy ? Visibility.Visible : Visibility.Collapsed;
            PaintSegment(ViewAbButton, mode == ViewMode.Ab);
            PaintSegment(ViewSumButton, mode == ViewMode.Sum);
            PaintSegment(ViewXyButton, mode == ViewMode.Xy);
            RenderAll();
        }

        private void OnViewAb(object sender, RoutedEventArgs e) { SetView(ViewMode.Ab); }
        private void OnViewSum(object sender, RoutedEventArgs e) { SetView(ViewMode.Sum); }
        private void OnViewXy(object sender, RoutedEventArgs e) { SetView(ViewMode.Xy); }

        private void OnAvDivChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ChartA == null) return;
            ApplyVdiv(AvDivCombo, ChartA);
        }

        private void OnBvDivChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ChartB == null) return;
            ApplyVdiv(BvDivCombo, ChartB);
        }

        private void OnSumVdivChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ChartSum == null) return;
            ApplyVdiv(SumVdivCombo, ChartSum);
        }

        /// <summary>The R215 law: 'auto' fits the data; a rung pins the Y
        /// axis to 8 zero-centred divisions and it STICKS.</summary>
        private static void ApplyVdiv(ComboBox combo, SimpleLineChart chart)
        {
            int index = combo.SelectedIndex;
            if (index <= 0)
            {
                chart.SetAxisAutoRange(true, true);
                return;
            }
            double vdiv = VdivLadder[index - 1];
            chart.SetAxisAutoRange(true, false);
            chart.SetYRange(-4.0 * vdiv, 4.0 * vdiv);
        }

        private void OnAsDivChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ChartA == null || _chA.Table == null) return;
            ApplySdiv(AsDivCombo, ChartA, _chA.Table.Length / _chA.Fs);
        }

        private void OnBsDivChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ChartB == null || _chB.Table == null) return;
            ApplySdiv(BsDivCombo, ChartB, _chB.Table.Length / _chB.Fs);
        }

        /// <summary>The time law: 'auto' fits the whole table; a rung
        /// windows 10 divisions from t = 0 (the scope graticule — the
        /// signal may occupy part of it).</summary>
        private static void ApplySdiv(ComboBox combo, SimpleLineChart chart, double duration)
        {
            int index = combo.SelectedIndex;
            if (index <= 0 || double.IsNaN(duration) || duration <= 0)
            {
                chart.SetAxisAutoRange(true, true);
                return;
            }
            double window = 10.0 * SdivLadder[index - 1];
            chart.SetAxisAutoRange(false, true);
            chart.SetXRange(0, window);
        }

        // ==================================================================
        // Render (the honest WYSIWYG: charts carry the EFFECTIVE tables)
        // ==================================================================
        private void RenderAll()
        {
            RenderChannel(_chA, ChartA, ReadoutAText, "A", AvDivCombo, AsDivCombo);
            RenderChannel(_chB, ChartB, ReadoutBText, "B", BvDivCombo, BsDivCombo);
            RenderSum();
            RenderXy();
            UpdateSeamText();
            ApplyCursors(_chA, ChartA);
            ApplyCursors(_chB, ChartB);
            UpdateCursorReadout();
        }

        private void RenderChannel(ChannelState ch, SimpleLineChart chart, TextBlock readout,
            string label, ComboBox vdivCombo, ComboBox sdivCombo)
        {
            double[] effective = Effective(ch);
            if (effective == null)
            {
                chart.ClearAll();
                readout.Text = label + ": no table yet";
                return;
            }
            chart.SetLineData(0, effective, ch.Fs, _profile.ScopeMaxPointsPerRender);
            // re-apply the rungs (SetLineData re-ranges)
            if (vdivCombo.SelectedIndex > 0) ApplyVdiv(vdivCombo, chart);
            if (sdivCombo.SelectedIndex > 0) ApplySdiv(sdivCombo, chart, effective.Length / ch.Fs);

            int maxAt = 0, minAt = 0;
            double min = double.PositiveInfinity, max = double.NegativeInfinity, sumSquares = 0;
            for (int i = 0; i < effective.Length; i++)
            {
                double v = effective[i];
                if (v < min) { min = v; minAt = i; }
                if (v > max) { max = v; maxAt = i; }
                sumSquares += v * v;
            }
            // R226: ONE deterministic annotation pipeline — clear, then add
            // exactly what is on (this also ends the old additive leak, where
            // repeated renders stacked duplicate peak markers while peaks stayed on)
            chart.ClearMarkers();
            // R224: the peak markers (each channel's own max/min)
            if (_markPeaks)
            {
                chart.SetPointMarkers(
                    new double[] { maxAt / ch.Fs, minAt / ch.Fs },
                    new string[]
                    {
                        "max " + EngineeringFormat.Format(max, "V") + " @ " + EngineeringFormat.Format(maxAt / ch.Fs, "s"),
                        "min " + EngineeringFormat.Format(min, "V") + " @ " + EngineeringFormat.Format(minAt / ch.Fs, "s")
                    });
            }
            // R226: the SEAM GAUGE — the dashed midline + the start/end lines.
            // The start line sits at the FIRST sample's value, the end line at
            // the LAST sample's value: when the loop is continuous they LAND ON
            // EACH OTHER (the pin output never pops at the repeat point); their
            // separation IS the seam step. Judged on the EFFECTIVE (output)
            // table — the pin is the judge, not the picture.
            if (_seamGuides && effective.Length >= 2)
            {
                double mid = 0.5 * (min + max);
                chart.SetHorizontalGuides(
                    new double[] { mid, effective[0], effective[effective.Length - 1] },
                    new string[]
                    {
                        "mid " + EngineeringFormat.Format(mid, "V"),
                        "start " + EngineeringFormat.Format(effective[0], "V"),
                        "end " + EngineeringFormat.Format(effective[effective.Length - 1], "V")
                    },
                    new bool[] { true, true, false });
            }
            double rms = Math.Sqrt(sumSquares / effective.Length);
            double peak = Math.Max(Math.Abs(min), Math.Abs(max));
            readout.Text = label + ": " + effective.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " smp @ " + EngineeringFormat.Format(ch.Fs, "Hz")
                + " · loop " + EngineeringFormat.Format(effective.Length / ch.Fs, "s")
                + " (f " + EngineeringFormat.Format(ch.Fs / effective.Length, "Hz") + ")"
                + " · " + EngineeringFormat.Format(max - min, "Vpp")
                + " · peak " + EngineeringFormat.Format(peak, "V")
                + " · RMS " + EngineeringFormat.Format(rms, "V")
                + " · " + ArbTableOps.DbmInto(peak, 50).ToString("0.##", CultureInfo.InvariantCulture) + " dBm@50Ω"
                + (peak > 10 ? " · OVER ±10 V" : "")
                + (ch.Invert ? " · inverted" : "");
            // R225: the seam verdict on the OUTPUT table (the pin is the judge)
            double seamRho = LoopSeam.SeamRatio(effective);
            readout.Text += " · seam ρ=" + FormatRho(seamRho) + (LoopSeam.IsSeamless(effective) ? " ✓" : " ✗");
        }

        private void RenderSum()
        {
            if (_view != ViewMode.Sum) return;
            double[] a = Effective(_chA);
            double[] b = Effective(_chB);
            if (a == null || b == null)
            {
                ChartSum.ClearAll();
                SumReadoutText.Text = "SUM: both channels need tables.";
                return;
            }
            try
            {
                bool truncated;
                long lcm;
                double[] sum = ArbTableOps.SumLoop(a, _chA.Fs, b, _chB.Fs, SumCapSamples,
                    out truncated, out lcm);
                ChartSum.SetLineData(0, sum, _chA.Fs, _profile.ScopeMaxPointsPerRender);
                if (SumVdivCombo.SelectedIndex > 0) ApplyVdiv(SumVdivCombo, ChartSum);
                SumReadoutText.Text = "SUM: period LCM(" + a.Length + ", " + b.Length + ") = "
                    + lcm.ToString("N0", CultureInfo.InvariantCulture) + " samples ("
                    + EngineeringFormat.Format(lcm / _chA.Fs, "s") + " — the true beat)"
                    + (truncated ? " · window capped at " + SumCapSamples.ToString("N0", CultureInfo.InvariantCulture)
                        + " (honest truncation)" : "")
                    + (a.Length != b.Length ? " · lengths differ — the beat is real, not an artifact" : "");
                ViewNoteText.Text = "";
            }
            catch (Exception ex)
            {
                ChartSum.ClearAll();
                SumReadoutText.Text = "SUM: " + ex.Message;
            }
        }

        private void RenderXy()
        {
            if (_view != ViewMode.Xy) return;
            double[] a = Effective(_chA);
            double[] b = Effective(_chB);
            if (a == null || b == null)
            {
                ChartXy.ClearTrace();
                XyReadoutText.Text = "XY: both channels need tables.";
                return;
            }
            double[] xs, ys;
            ArbTableOps.XyPairs(a, b, out xs, out ys);
            ChartXy.SetTrace(xs, ys, _profile.ScopeMaxPointsPerRender);
            XyReadoutText.Text = "XY: " + xs.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " points (the shortest table: " + a.Length + " vs " + b.Length + ")"
                + (a.Length != b.Length
                    ? " · the lengths differ — the real trace DRIFTS; resample one channel to see the steady figure"
                    : "");
        }

        // ==================================================================
        // Hand-off (A alone, or the PAIR)
        // ==================================================================
        private void OnSendToSignalLab(object sender, RoutedEventArgs e)
        {
            double[] table = Effective(_chA);
            if (table == null || table.Length == 0)
            {
                HintText.Text = "Build channel A first.";
                return;
            }
            try
            {
                var lab = new SignalLabWindow(_profile) { Owner = this };
                lab.LoadArbitraryTable(table, _chA.Fs);
                lab.Show();
                HintText.Text = "Sent A's output table (" + table.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples) to the Signal Lab.";
            }
            catch (Exception ex)
            {
                HintText.Text = "Signal Lab hand-off failed: " + ex.Message;
            }
        }

        private void OnSendPairToSignalLab(object sender, RoutedEventArgs e)
        {
            double[] tableA = Effective(_chA);
            double[] tableB = Effective(_chB);
            if (tableA == null || tableA.Length == 0 || tableB == null || tableB.Length == 0)
            {
                HintText.Text = "The PAIR needs both channels built (A and B).";
                return;
            }
            try
            {
                var lab = new SignalLabWindow(_profile) { Owner = this };
                lab.LoadArbitraryPair(tableA, _chA.Fs, tableB, _chB.Fs);
                lab.Show();
                HintText.Text = "Sent the PAIR to the Signal Lab: A (" + tableA.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " smp) + B (" + tableB.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " smp) — B lands as the lab's Channel B.";
            }
            catch (Exception ex)
            {
                HintText.Text = "Signal Lab pair hand-off failed: " + ex.Message;
            }
        }

        // ==================================================================
        // R224: the session (both channels + the authored sources)
        // ==================================================================
        private void OnSaveSession(object sender, RoutedEventArgs e)
        {
            try
            {
                var a = new ArbEditorChannelData
                {
                    Table = _chA.Table, SampleRateHz = _chA.Fs,
                    ScaleText = _chA.ScaleText, OffsetText = _chA.OffsetText, Invert = _chA.Invert,
                    PointsText = _chA.PointsText, ExpressionText = _chA.ExpressionText,
                    LengthText = _chA.LengthText, SourceNote = _chA.SourceNote
                };
                var b = new ArbEditorChannelData
                {
                    Table = _chB.Table, SampleRateHz = _chB.Fs,
                    ScaleText = _chB.ScaleText, OffsetText = _chB.OffsetText, Invert = _chB.Invert,
                    PointsText = _chB.PointsText, ExpressionText = _chB.ExpressionText,
                    LengthText = _chB.LengthText, SourceNote = _chB.SourceNote
                };
                UnifiedCapture capture = ArbEditorSession.ToCapture(a, b);
                var dialog = new Microsoft.Win32.SaveFileDialog
                {
                    Title = "Save the editor session",
                    Filter = "ENF arb editor session (*.enfcap)|*.enfcap|All files|*.*",
                    FileName = "arb-session.enfcap"
                };
                if (dialog.ShowDialog(this) != true) return;
                CaptureFile.SaveUnified(dialog.FileName, capture);
                HintText.Text = "Session saved: " + dialog.FileName
                    + " (both tables + both channels' settings + the authored sources).";
            }
            catch (Exception ex)
            {
                HintText.Text = "Save session: " + ex.Message;
            }
        }

        private void OnOpenSession(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Open an editor session",
                Filter = "ENF arb editor session (*.enfcap)|*.enfcap|All files|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                UnifiedCapture capture = CaptureFile.LoadUnified(dialog.FileName);
                ArbEditorChannelData a, b;
                ArbEditorSession.FromCapture(capture, out a, out b);
                LoadChannelData(_chA, a);
                LoadChannelData(_chB, b);
                _undoA.Clear();
                _undoB.Clear();
                RefreshChannelFields(0);
                RefreshChannelFields(1);
                SetEditingChannel(false);
                UpdateOpButtons();
                RenderAll();
                HintText.Text = "Session recalled: A (" + _chA.Table.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " smp) + B (" + _chB.Table.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " smp) — the settings and the authored sources came back too.";
            }
            catch (Exception ex)
            {
                HintText.Text = "Open session: " + ex.Message;
            }
        }

        private static void LoadChannelData(ChannelState target, ArbEditorChannelData data)
        {
            target.Table = data.Table;
            target.Fs = data.SampleRateHz;
            target.ScaleText = data.ScaleText;
            target.OffsetText = data.OffsetText;
            target.Invert = data.Invert;
            target.PointsText = data.PointsText;
            target.ExpressionText = data.ExpressionText;
            target.LengthText = data.LengthText;
            target.SourceNote = data.SourceNote;
        }

        // ==================================================================
        // Invariant numeric parsing (UI convention)
        // ==================================================================
        private static bool TryParseDouble(string text, out double value)
        {
            return double.TryParse((text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value);
        }

        private static bool TryParseInt(string text, out int value)
        {
            return int.TryParse((text ?? "").Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value);
        }
    }
}
