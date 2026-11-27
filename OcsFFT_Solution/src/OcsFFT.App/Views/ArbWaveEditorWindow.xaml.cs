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
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Core.Units;
using Enf.OcsFFT.App.Controls;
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
            // R282ak (his «مینیموم و ماکسیمومش ... دست من باشه» order): the
            // OUTPUT RANGE mode — when RangeFit is on the channel's output
            // is the affine fit of the table's own min/max onto
            // (RangeMin..RangeMax); off (the default) the scale/offset law
            // is the channel's law (auto — his «اگه تعیین نکرده بودم
            // اتوماتیک خودش»).
            public bool RangeFit;
            public string RangeMinText = "-1";
            public string RangeMaxText = "1";
            /// <summary>R282ak: the source table's own min/max at the last
            /// render — the range fit's span and the freehand pen's
            /// inverse.</summary>
            public double TableMin, TableMax;
            public bool TableSpanKnown;
            // R226: the per-channel measurement cursors (A/B time, C/D voltage)
            public double CursorTimeA, CursorTimeB, CursorVoltC, CursorVoltD;
            public bool CursorsPlaced;
            /// <summary>R719 (F-59): true when the placement came from a
            /// MEASURED period (AutoTimeCursors returned found). The readout
            /// must not print fs/span as a frequency when this is false.</summary>
            public bool CursorMeasured;
            /// <summary>R719 (F-59): the measured span in samples, carried
            /// from the engine rather than re-derived from the two placed
            /// cursors. The engine may legitimately return sample2 == n for a
            /// one-cycle table (the NEXT occurrence of the same phase, i.e.
            /// the whole table); the cursor is then drawn on the last real
            /// sample so it stays on screen, and re-measuring from the drawing
            /// would quietly turn n back into n-1 -- the very 1.6 % error this
            /// round removed. 0 means "no measured span".</summary>
            public int CursorMeasuredSpan;
            /// <summary>R282n: the channel's last DAC plan verdict (the PIN's
            /// own numbers — PSC/ARR, fs, f, exact-or-ppm — set by Compute or
            /// the → DAC upload; the readout carries it beside the authoring
            /// numbers so the two can never be confused again).</summary>
            public string PinNote;
            /// <summary>R282ah: the channel's PIN VOLTS — the actual
            /// min..max the pin will play (from the codes), the Vpp and
            /// the midline, beside the Vref ceiling. His Vref bench
            /// («وی رف رو سه و سه بذارم ... پیک تو پیک دو ولته») proved
            /// the encode law right but SILENT: the readout spoke in
            /// authoring volts and %FS, never in the pin's own volts —
            /// the number the scope's Vpp must match.</summary>
            public string PinVoltsNote;
        }

        private readonly PerformanceProfile _profile;
        private readonly ChannelState _chA = new ChannelState();
        private readonly ChannelState _chB = new ChannelState();
        private bool _editingB;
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
        // R719 (F-63): the range-fit law FROZEN at stroke start. The inverse
        // was re-derived from Active.TableMin/TableMax on every mouse-move,
        // and RenderAll() recomputes those from the table the pen is itself
        // writing -> the moment a stroke overshot the top the same screen
        // height mapped to a smaller volts value for the rest of the stroke,
        // so the drawn trace was not the line the pointer described.
        private bool _drawLawFrozen;
        private double _drawLawA, _drawLawB, _drawLawRMin, _drawLawRMax;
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

            ScopeChart.SetAxisStyle("Time (s)", "Voltage (V)",
                Enf.OcsFFT.Charting.Views.AxisTickStyle.Si, Enf.OcsFFT.Charting.Views.AxisTickStyle.Si);
            ScopeChart.AutoStickyZoom = true;

            _profile = profile ?? PerformanceProfile.For(PerformanceTier.Balanced, HardwareCapabilities.Detect());

            // R224: the library combo (the built-in presets)
            foreach (string preset in WaveformLibrary.Presets)
            {
                LibraryCombo.Items.Add(preset);
            }
            if (LibraryCombo.Items.Count > 0) LibraryCombo.SelectedIndex = 0;

            // R224: the freehand edit hook on unified NativeScopeChart
            ScopeChart.FreehandEdit += OnFreehandEdit;
            // R226: the draggable measurement cursors (for active channel view)
            ScopeChart.CursorMoved += delegate { OnChartCursorMoved(); };

            SetEditingChannel(false);
            SetView(ViewMode.ChA);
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

        private enum ViewMode { ChA, ChB, Overlay, MathResult, Xy }
        private ViewMode _view;

        // ==================================================================
        // Channel selection + the field swap (nothing is ever lost)
        // ==================================================================
        private ChannelState Active
        {
            get { return _editingB ? _chB : _chA; }
        }

        private bool _switchingChannel;

        private void SetEditingChannel(bool b)
        {
            _editingB = b;
            _switchingChannel = true;
            try
            {
                // the fields carry the ACTIVE channel's own authored state
                PointsBox.Text = Active.PointsText;
                ExpressionBox.Text = Active.ExpressionText;
                SampleRateBox.Text = Active.Fs > 0
                    ? Active.Fs.ToString("0.###", CultureInfo.InvariantCulture) : "48000";
                LengthBox.Text = Active.LengthText;
                InterpolationCombo.SelectedIndex = 0;   // per-build choice, honest v1
                ScaleBox.Text = Active.ScaleText;
                OffsetBox.Text = Active.OffsetText;
                InvertToggle.IsChecked = Active.Invert;
                RangeFitToggle.IsChecked = Active.RangeFit;
                RangeMinBox.Text = Active.RangeMinText;
                RangeMaxBox.Text = Active.RangeMaxText;
            }
            finally
            {
                _switchingChannel = false;
            }
            ApplyRangeFitMode();
            PaintSegment(EditChAButton, !_editingB);
            PaintSegment(EditChBButton, _editingB);
            if (_drawMode) ApplyDrawMode();   // the pencil follows the edited channel
            if (_view == ViewMode.ChA || _view == ViewMode.ChB)
            {
                _view = _editingB ? ViewMode.ChB : ViewMode.ChA;
                PaintSegment(ViewChAButton, _view == ViewMode.ChA);
                PaintSegment(ViewChBButton, _view == ViewMode.ChB);
                PaintSegment(ViewOverlayButton, false);
                PaintSegment(ViewSumButton, false);
                PaintSegment(ViewXyButton, false);
                RenderAll();
            }
            UpdateOpButtons();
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
            BuildButton.IsEnabled = true;
            SendButton.IsEnabled = _chA.Table != null && _chA.Table.Length > 0;
            SendPairButton.IsEnabled = SendButton.IsEnabled
                && _chB.Table != null && _chB.Table.Length > 0;
            ExportButton.IsEnabled = has;
            UndoButton.IsEnabled = UndoStack.CanUndo;
            RedoButton.IsEnabled = UndoStack.CanRedo;
            DrawToggleButton.Content = "Draw: " + side + (_drawMode ? " ●" : "");
            // R700 (his «اون متنای پایین صفحه هم زیاد شلوغن»): one line, the
            // two facts that change what the next click does — which channel
            // owns the fields and whether it has a table at all.
            HintText.Text = has
                ? side + " · " + Active.Table.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " pts · ops & output maths apply to " + side
                : side + " · no table yet — build one (points / f(t) / import)";
        }

        /// <summary>R224: record the ACTIVE table BEFORE a destructive
        /// edit (an op, a math result, a draw stroke). Non-destructive
        /// loads (a fresh build/import) clear the history — the new table
        /// is a new authoring, not an edit of the old one.</summary>
        private void PushUndo(string label)
        {
            if (Active.Table != null && Active.Table.Length > 0)
            {
                UndoStack.Push(Active.Table, label, Active.Fs, Active.SourceNote);
            }
        }

        private void PushUndoOn(ChannelState ch, ArbEditStack stack, string label)
        {
            if (ch.Table != null && ch.Table.Length > 0)
            {
                stack.Push(ch.Table, label, ch.Fs, ch.SourceNote);
            }
        }

        private void OnUndo(object sender, RoutedEventArgs e)
        {
            double[] table;
            string label, note;
            double rate;
            if (Active.Table == null || !UndoStack.Undo(Active.Table, Active.Fs, Active.SourceNote,
                out table, out label, out rate, out note))
            {
                HintText.Text = "Nothing to undo on channel " + (_editingB ? "B" : "A") + ".";
                return;
            }
            Active.Table = table;
            Active.Fs = rate;
            Active.SourceNote = note;
            Active.LengthText = table.Length.ToString(CultureInfo.InvariantCulture);
            SampleRateBox.Text = rate.ToString("R", CultureInfo.InvariantCulture);
            LengthBox.Text = Active.LengthText;
            RenderAll();
            UpdateOpButtons();
            HintText.Text = "Undone on " + (_editingB ? "B" : "A") + ": '" + label
                + "'. Table, rate and source note restored; output settings are unchanged.";
        }

        private void OnRedo(object sender, RoutedEventArgs e)
        {
            double[] table;
            string label, note;
            double rate;
            if (Active.Table == null || !UndoStack.Redo(Active.Table, Active.Fs, Active.SourceNote,
                out table, out label, out rate, out note))
            {
                HintText.Text = "Nothing to redo on channel " + (_editingB ? "B" : "A") + ".";
                return;
            }
            Active.Table = table;
            Active.Fs = rate;
            Active.SourceNote = note;
            Active.LengthText = table.Length.ToString(CultureInfo.InvariantCulture);
            SampleRateBox.Text = rate.ToString("R", CultureInfo.InvariantCulture);
            LengthBox.Text = Active.LengthText;
            RenderAll();
            UpdateOpButtons();
            HintText.Text = "Re-done on " + (_editingB ? "B" : "A") + ": '" + label
                + "'. Table, rate and source note restored; output settings are unchanged.";
        }

        // ==================================================================
        // Table sources (the ACTIVE channel; Track builds both)
        // ==================================================================
        private PointInterpolation SelectedInterpolation()
        {
            switch (InterpolationCombo.SelectedIndex)
            {
                case 1: return PointInterpolation.Step;
                case 2: return PointInterpolation.Smooth;
                case 3: return PointInterpolation.MonotoneCubic;
                default: return PointInterpolation.Linear;
            }
        }

        private bool TryGetSettings(out double fs, out int length)
        {
            fs = 0;
            length = 0;
            if (!TryParseDouble(SampleRateBox.Text, out fs) || fs <= 0)
            {
                HintText.Text = "Sample rate must be a positive number.";
                return false;
            }
            if (!TryParseInt(LengthBox.Text, out length) || length <= 0 || length > 16 * 1024 * 1024)
            {
                HintText.Text = "Length must be 1..16777216 samples.";
                return false;
            }
            return true;
        }

        private void StashFields()
        {
            Active.PointsText = PointsBox.Text;
            Active.ExpressionText = ExpressionBox.Text;
            Active.LengthText = LengthBox.Text;
        }

        /// <summary>Build into the ACTIVE channel — and, when Track is on,
        /// into BOTH (the Siglent canon: B mirrors A).</summary>
        private void BuiltTable(double[] table, double fs, string source)
        {
            if (Active.Table != null && Active.Table.Length > 0)
                PushUndo("build " + source);
            Active.Table = table;
            Active.Fs = fs;
            Active.SourceNote = source;
            Active.LengthText = table.Length.ToString(CultureInfo.InvariantCulture);
            LengthBox.Text = Active.LengthText;
            StashFields();
            // R282ak (his standing ask — «هر پارامتری که شک داری توی لاگ
            // بذارش که با حدس و گمان نری»): the editor's own audit line.
            // This round's bench questions (the ±0.8 V preview, the
            // 3012 Hz plan) were unanswerable from the log because NONE
            // of the editor's numbers reached it. Now every build names
            // its channel, fs, length, source, the table's own min/max
            // and the active output law — the amplitude story starts on
            // the line.
            try
            {
                double bmin = double.PositiveInfinity, bmax = double.NegativeInfinity;
                for (int i = 0; i < table.Length; i++)
                {
                    if (table[i] < bmin) bmin = table[i];
                    if (table[i] > bmax) bmax = table[i];
                }
                Log.Info("ARB build ch=" + (_editingB ? "B" : "A")
                    + " fs=" + fs.ToString("0.###", CultureInfo.InvariantCulture)
                    + " len=" + table.Length.ToString(CultureInfo.InvariantCulture)
                    + " src=" + source
                    + " table " + bmin.ToString("0.###", CultureInfo.InvariantCulture)
                    + ".." + bmax.ToString("0.###", CultureInfo.InvariantCulture) + " V"
                    + " · out: " + OutputLawNote(Active));
            }
            catch { }   // the audit line must never break a build
            if (TrackToggle.IsChecked == true && !_editingB)
            {
                double[] tracked = (double[])table.Clone();
                // R719 (F-35): a tracked build REPLACES B, so B's previous
                // table belongs on B's undo stack — the same law every other
                // destructive path in this file follows. Clearing it made the
                // one click that overwrites two channels also the one click
                // that cannot be taken back on either of them.
                PushUndoOn(_chB, _undoB, "build (tracked from A) " + source);
                _chB.Table = tracked;
                _chB.Fs = fs;
                _chB.SourceNote = source + " (tracked)";
                _chB.LengthText = Active.LengthText;
            }
            UpdateOpButtons();
            RenderAll();
        }

        /// <summary>R186: 1-click capture-grade waveform handoff from MixedSignalWindow
        /// (Signal Peeler / Zero-Phase Filter / Demodulator) into ArbWaveEditor Channel A.</summary>
        public void LoadExternalWaveform(double[] samples, double sampleRateHz, string sourceLabel)
        {
            LoadExternalDualWaveform(samples, null, sampleRateHz, sourceLabel);
        }

        /// <summary>1-click dual-channel waveform handoff (e.g. from FFT Spectrum Editor IFFT reconstruction)
        /// into ArbWaveEditor Channel A (and optional Channel B).</summary>
        public void LoadExternalDualWaveform(double[] chA, double[] chB, double sampleRateHz, string sourceLabel)
        {
            if (chA == null || chA.Length == 0) return;
            double fs = sampleRateHz > 0.0 ? sampleRateHz : 48000.0;
            string label = string.IsNullOrEmpty(sourceLabel) ? "External waveform" : sourceLabel;
            if (chB != null && chB.Length > 0)
            {
                // R719 (F-79): this call writes a PAIR. With Track armed the
                // very next build mirrors A over B — for the handoff the loss
                // is immediate, because BuiltTable(chA) below runs with
                // !_editingB. Disable it visibly, the way OnBuildXyArt does.
                if (TrackToggle != null && TrackToggle.IsChecked == true) TrackToggle.IsChecked = false;
                SetEditingChannel(true);
                SampleRateBox.Text = fs.ToString("0.###", CultureInfo.InvariantCulture);
                BuiltTable((double[])chB.Clone(), fs, label + " (CH2)");
            }
            SetEditingChannel(false);
            SampleRateBox.Text = fs.ToString("0.###", CultureInfo.InvariantCulture);
            BuiltTable((double[])chA.Clone(), fs, label + (chB != null && chB.Length > 0 ? " (CH1)" : ""));
            HintText.Text = "Loaded " + chA.Length.ToString(CultureInfo.InvariantCulture)
                + (chB != null && chB.Length > 0 ? " (CH1+CH2)" : "")
                + " samples @ " + fs.ToString("0.###", CultureInfo.InvariantCulture)
                + " Hz from " + label + ".";
        }

        private void OnBuildFromPoints(object sender, RoutedEventArgs e)
        {
            double fs;
            int length;
            if (!TryGetSettings(out fs, out length)) return;

            try
            {
                PointInterpolation mode = SelectedInterpolation();
                double[] table = PointWave.Build(PointWave.Parse(PointsBox.Text), mode, length);
                BuiltTable(table, fs, "points (" + mode + ")");
                string method = mode == PointInterpolation.Smooth
                    ? "Smooth is raised cosine and flattens at each anchor. "
                    : mode == PointInterpolation.MonotoneCubic
                        ? "Monotone cubic preserves segment shape without overshoot; it is not a periodic spline or anti-alias filter. "
                        : "Values outside the anchors hold the nearest endpoint. ";
                HintText.Text = "Points built. " + method
                    + (table[0] != table[table.Length - 1]
                        ? "Loop warning: unequal first/last samples produce a wrap jump when repeated; a one-sample step may be normal for a discrete waveform."
                        : "Equal endpoint values do not guarantee matching loop slopes or a seamless physical output.");
            }
            catch (Exception ex)
            {
                HintText.Text = "Points: " + ex.Message;
            }
        }

        private void OnGenerate(object sender, RoutedEventArgs e)
        {
            double fs;
            int length;
            if (!TryGetSettings(out fs, out length)) return;

            string expression = ExpressionBox.Text;
            try
            {
                // Sample parses once and checks every sample. A separate
                // TryEvaluate(0) parsed the same expression a second time
                // without catching singularities elsewhere in the table.
                double[] table = ExpressionEvaluator.Sample(expression, fs, length);
                BuiltTable(table, fs, "expression");
            }
            catch (Exception ex)
            {
                HintText.Text = "Expression: " + ex.Message;
            }
        }

        private void OnImportWav(object sender, RoutedEventArgs e)
        {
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
                    // R224: the STEREO SPLIT — L lands in the edited
                    // channel, R in the other (both histories preserved).
                    ChannelState other = _editingB ? _chA : _chB;
                    ArbEditStack otherUndo = _editingB ? _undoA : _undoB;
                    // R719 (F-79): a stereo import is a PAIR. Leaving Track
                    // armed let the next ordinary build replace R with a
                    // copy of L — after the import's own hint had promised
                    // that each channel could be restored separately.
                    if (TrackToggle != null && TrackToggle.IsChecked == true) TrackToggle.IsChecked = false;
                    PushUndo("stereo import (was L)");
                    PushUndoOn(other, otherUndo, "stereo import (was R)");
                    Active.Table = channels[0];
                    Active.Fs = fs;
                    Active.SourceNote = "WAV stereo L (" + bits + "-bit " + (isFloat ? "float" : "PCM") + ")";
                    Active.LengthText = channels[0].Length.ToString(CultureInfo.InvariantCulture);
                    other.Table = channels[1];
                    other.Fs = fs;
                    other.SourceNote = "WAV stereo R (" + bits + "-bit " + (isFloat ? "float" : "PCM") + ")";
                    other.LengthText = channels[1].Length.ToString(CultureInfo.InvariantCulture);
                    SampleRateBox.Text = fs.ToString("0.###", CultureInfo.InvariantCulture);
                    LengthBox.Text = Active.LengthText;
                    UpdateOpButtons();
                    RenderAll();
                    HintText.Text = "Stereo WAV: L -> channel " + (_editingB ? "B" : "A")
                        + ", R -> channel " + (_editingB ? "A" : "B") + " (" + channels[0].Length.ToString("N0", CultureInfo.InvariantCulture)
                        + " frames @ " + fs.ToString("0.###", CultureInfo.InvariantCulture) + " Hz; undo each channel separately to restore its previous table, rate and source note, when available).";
                }
                else
                {
                    BuiltTable(channels[0], fs, "WAV import (" + bits + "-bit "
                        + (isFloat ? "float" : "PCM") + ", mono)");
                    SampleRateBox.Text = fs.ToString("0.###", CultureInfo.InvariantCulture);
                }
            }
            catch (Exception ex)
            {
                HintText.Text = "WAV import: " + ex.Message;
            }
        }

        private void OnImportCsv(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Filter = "CSV files (*.csv)|*.csv|Text files (*.txt)|*.txt|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                double fs;
                if (!TryParseDouble(SampleRateBox.Text, out fs) || fs <= 0)
                {
                    HintText.Text = "Sample rate must be a positive finite number.";
                    return;   // fs needed for the preview time axis
                }
                double[] table = WaveImport.FromCsv(File.ReadAllText(dialog.FileName));
                if (table.Length == 0)
                {
                    HintText.Text = "CSV import: no samples found in the file.";
                    return;
                }
                BuiltTable(table, fs, "CSV import");
            }
            catch (Exception ex)
            {
                HintText.Text = "CSV import: " + ex.Message;
            }
        }

        private void OnExportCsv(object sender, RoutedEventArgs e)
        {
            double[] table = Effective(Active);
            if (table == null || table.Length == 0)
            {
                HintText.Text = "Build a table first — export needs samples.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = "CSV sample table (*.csv)|*.csv",
                FileName = "arbitrary-wave-" + (_editingB ? "B" : "A")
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
            if (NoTable()) return;
            PushUndo("reverse");
            Active.Table = ArbTableOps.Reverse(Active.Table);
            Active.SourceNote = Active.SourceNote + " · reversed";
            RenderAll();
            HintText.Text = "Reversed channel " + (_editingB ? "B" : "A") + " (the anchors stay authored — a rebuild starts clean).";
        }

        private void OnOpRotate(object sender, RoutedEventArgs e)
        {
            if (NoTable()) return;
            int samples;
            if (!TryParseInt(RotateBox.Text, out samples))
            {
                HintText.Text = "Rotate: the sample count must be a whole number (negative = advanced).";
                return;
            }
            PushUndo("rotate " + samples);
            Active.Table = ArbTableOps.Rotate(Active.Table, samples);
            Active.SourceNote = Active.SourceNote + " · rotated " + samples;
            RenderAll();
        }

        private void OnOpNormalize(object sender, RoutedEventArgs e)
        {
            if (NoTable()) return;
            double peak;
            if (!TryParseDouble(PeakBox.Text, out peak))
            {
                HintText.Text = "Normalize: the peak must be a number.";
                return;
            }
            try
            {
                double[] normalized = ArbTableOps.NormalizeToPeak(Active.Table, peak);
                PushUndo("normalize");
                Active.Table = normalized;
                Active.SourceNote = Active.SourceNote + " · normalized";
                RenderAll();
                // R282ak: the amplitude ops ride the audit line too (the
                // ±0.8 V question resolves HERE next bench — the peak box
                // and the resulting table span, on the record)
                try
                {
                    double nmin = double.PositiveInfinity, nmax = double.NegativeInfinity;
                    for (int i = 0; i < Active.Table.Length; i++)
                    {
                        if (Active.Table[i] < nmin) nmin = Active.Table[i];
                        if (Active.Table[i] > nmax) nmax = Active.Table[i];
                    }
                    Log.Info("ARB normalize ch=" + (_editingB ? "B" : "A")
                        + " peak=" + peak.ToString("0.###", CultureInfo.InvariantCulture)
                        + " -> table " + nmin.ToString("0.###", CultureInfo.InvariantCulture)
                        + ".." + nmax.ToString("0.###", CultureInfo.InvariantCulture) + " V");
                }
                catch { }
            }
            catch (Exception ex)
            {
                HintText.Text = "Normalize: " + ex.Message;
            }
        }

        private void OnOpResample(object sender, RoutedEventArgs e)
        {
            if (NoTable()) return;
            int newLength;
            if (!TryParseInt(ResampleBox.Text, out newLength))
            {
                HintText.Text = "Resample: the length must be a whole number of samples.";
                return;
            }
            try
            {
                bool periodic = BoundaryModeCombo == null || BoundaryModeCombo.SelectedIndex == 0;
                double[] result = periodic
                    ? ArbTableOps.ResamplePeriodic(Active.Table, newLength)
                    : ArbTableOps.Resample(Active.Table, newLength);
                PushUndo("resample");
                Active.Table = result;
                Active.LengthText = newLength.ToString(CultureInfo.InvariantCulture);
                LengthBox.Text = Active.LengthText;
                Active.SourceNote = Active.SourceNote + (periodic ? " · resampled (loop)" : " · resampled (endpoints)");
                RenderAll();
                UpdateOpButtons();
                HintText.Text = periodic
                    ? "Loop resample: linear phase interpolation, no anti-alias filter. At fixed sample rate, changing length changes the output period."
                    : "Endpoint resample: one-shot record; endpoints are retained. No anti-alias filter.";
            }
            catch (Exception ex)
            {
                HintText.Text = "Resample: " + ex.Message;
            }
        }

        // ==================================================================
        // R224: the library load, the table math, the smooth
        // ==================================================================
        private double[] _xyArtTableA, _xyArtTableB;
        private int _xyArtTurns, _xyArtShape;
        private double _xyPairTargetHz, _xyPairTimclkHz;

        private bool HasIntactXyArtPair()
        {
            return _xyArtTurns > 0 && ReferenceEquals(_chA.Table, _xyArtTableA)
                && ReferenceEquals(_chB.Table, _xyArtTableB)
                && _chA.Table != null && _chA.Table.Length == _chB.Table.Length
                && _chA.Fs > 0 && _chA.Fs == _chB.Fs;
        }

        private double[] ResolveXyAwareLoop(double[] table, int cap,
            out LoopSeam.FirstReturnReport fr, out string note)
        {
            if (HasIntactXyArtPair() && table.Length == _chA.Table.Length)
            {
                // A Fourier/polar shape is one TWO-AXIS closed orbit. The
                // generic per-channel first-return detector can cut X at a
                // different harmonic than Y and destroy the geometry.
                fr = new LoopSeam.FirstReturnReport
                    { Path = "xy-closed", CutLength = table.Length, Cycles = _xyArtTurns };
                note = " · XY pair: no independent cut/resample";
                return table;
            }
            return ResolveHardwareLoop(table, cap, out fr, out note);
        }

        private void UpdateXyArtClockReadout()
        {
            if (XyArtClockText == null || XyArtTargetBox == null || HwTimclkBox == null) return;
            if (!HasIntactXyArtPair())
            {
                XyArtClockText.Text = "Build a matched pair to see its loop/turn frequencies.";
                return;
            }
            double target, timclk;
            if (!double.TryParse(XyArtTargetBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out target)
                || !double.TryParse(HwTimclkBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out timclk)
                || !(target > 0) || !(timclk > 0) || double.IsInfinity(target) || double.IsInfinity(timclk))
            {
                XyArtClockText.Text = "XY hardware f*: enter a positive target and TIMxCLK.";
                return;
            }
            var plan = DacClock.Solve(timclk, target, _chA.Table.Length, _xyArtTurns);
            if (plan.Path == "refused")
            {
                XyArtClockText.Text = "XY hardware plan refused: " + plan.Refusal;
                return;
            }
            double fLoop = plan.Fs / _chA.Table.Length;
            int detailHarmonic = _xyArtShape == 3 ? 16 : _xyArtShape == 2 ? 10
                : _xyArtShape == 1 ? 6 : _xyArtShape == 0 ? 4 : 3;
            double fDetail = detailHarmonic * plan.Fout; // display guidance, not a bandwidth proof
            double maxXyStep = 0;
            if (_xyArtShape == 8)
            {
                for (int i = 0; i < _chA.Table.Length; i++)
                {
                    int next = (i + 1) % _chA.Table.Length;
                    double dx = _chA.Table[next] - _chA.Table[i];
                    double dy = _chB.Table[next] - _chB.Table[i];
                    maxXyStep = Math.Max(maxXyStep, Math.Sqrt(dx * dx + dy * dy));
                }
            }
            XyArtClockText.Text = "XY board: full table " + fLoop.ToString("0.######", CultureInfo.InvariantCulture)
                + " loops/s · figure " + plan.Fout.ToString("0.######", CultureInfo.InvariantCulture)
                + " turns/s · fs " + EngineeringFormat.Format(plan.Fs, "Hz")
                + " (PSC=" + plan.Psc + ", ARR=" + plan.Arr + ", " + plan.Path + ")"
                + " · scope XY: start near " + EngineeringFormat.Format(0.2 / plan.Fout, "s")
                + (_xyArtShape == 8
                    ? "/div; custom formula detail bandwidth unknown — use ≥20 real samples across the smallest feature, inspect spectrum and pin output."
                    : "/div, ADC ≥ " + EngineeringFormat.Format(20 * fDetail, "S/s")
                        + " for fine detail (if available; no physical phase guarantee).")
                + (_xyArtShape == 8 && maxXyStep > 0.25
                    ? " [!] Max XY step " + maxXyStep.ToString("0.###", CultureInfo.InvariantCulture)
                        + " / sample: increase Points or simplify detail; discrete samples can alias (this check cannot detect every alias)."
                    : "")
                + (plan.Fs > 1000000.0
                    ? " [!] Above DAC's 1 Msps buffered spec (AN4566 ~1.7µs settle) — use high-Z load or expect slew; monitor underruns."
                    : plan.Fs > 500000.0
                        ? " [i] High-rate buffered (>500 kS/s): DMA VERY_HIGH + TIM 240 MHz — stable to 1 Msps with correct table length."
                        : "");
        }

        private void OnXyArtClockChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (XyArtClockText != null) UpdateXyArtClockReadout();
        }

        private void OnXyShapeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (XyArtClockText == null || _xyArtTurns == 0
                || XyArtShape.SelectedIndex == _xyArtShape) return;
            _xyArtTurns = 0;
            UpdateXyArtClockReadout();
            if (HintText != null) HintText.Text = "XY shape changed; Build A+B before uploading a new pair.";
        }

        private void OnXyGeometryChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (XyArtClockText == null || _xyArtTurns == 0) return;
            _xyArtTurns = 0;
            UpdateXyArtClockReadout();
            if (HintText != null) HintText.Text = "XY geometry changed; Build A+B before uploading the new shape.";
        }

        private void OnXyFormulaChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (XyArtClockText == null || _xyArtShape != 8 || _xyArtTurns == 0) return;
            // A formula edit changes authoring intent, not the already-built
            // DAC tables. Require an explicit rebuild before another pair send.
            _xyArtTurns = 0;
            UpdateXyArtClockReadout();
        }

        private void OnXyInsertExample(object sender, RoutedEventArgs e)
        {
            if (XyFormulaExample == null) return;
            switch (XyFormulaExample.SelectedIndex)
            {
                case 1:
                    XyFormulaX.Text = "(sin(a)+0.25*sin(5*a))/1.25";
                    XyFormulaY.Text = "(sin(2*a)+0.2*cos(7*a))/1.2";
                    break;
                case 2:
                    XyFormulaX.Text = "cos(a)";
                    XyFormulaY.Text = "sin(a)";
                    break;
                default:
                    XyFormulaX.Text = "(cos(a)+0.4*cos(7*a))/1.4";
                    XyFormulaY.Text = "(sin(a)-0.4*sin(7*a))/1.4";
                    break;
            }
            XyArtShape.SelectedIndex = 8;
            HintText.Text = "Editable XY formulas inserted; Build A+B to validate closure, sample both axes and preview.";
        }

        // XY Art: build a coherent PAIR in one transaction. Do not call
        // BuiltTable twice: Track would overwrite B with A and separate
        // render passes would briefly show an unpaired figure. The outputs'
        // individual scale/offset, DAC code encoding and buffer switch still
        // belong to their own channels.
        private void OnBuildXyArt(object sender, RoutedEventArgs e)
        {
            if (_xyPairStage != 0 || _dacUploadBusy)
            {
                HintText.Text = "XY Art: wait for the current board upload before rebuilding.";
                return;
            }
            try
            {
                double fs;
                int n, turns;
                if (!double.TryParse(SampleRateBox.Text, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out fs) || fs <= 0 || double.IsInfinity(fs)
                    || !int.TryParse(XyArtPoints.Text, NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out n)
                    || !int.TryParse(XyArtTurns.Text, NumberStyles.Integer,
                        CultureInfo.InvariantCulture, out turns))
                    throw new ArgumentException("XY: enter positive fs, integer points and integer turns.");
                double[] values = new double[6];
                TextBox[] boxes = { XyArtRotation, XyArtWidth, XyArtHeight,
                    XyArtCenterX, XyArtCenterY, XyArtPhase };
                for (int i = 0; i < boxes.Length; i++)
                    if (!double.TryParse(boxes[i].Text, NumberStyles.Float,
                            CultureInfo.InvariantCulture, out values[i]))
                        throw new ArgumentException("XY: rotation, width, height, centers and phase must be numbers (decimal point).");
                double[] x, y;
                if (XyArtShape.SelectedIndex == 8)
                    ParametricXyArt.BuildCustom(XyFormulaX.Text, XyFormulaY.Text,
                        n, turns, fs, values[0], values[1], values[2], values[3], values[4],
                        out x, out y);
                else
                    ParametricXyArt.Build(XyArtShape.SelectedIndex, n, turns,
                        values[0], values[1], values[2], values[3], values[4], values[5],
                        out x, out y);
                PushUndoOn(_chA, _undoA, "XY Art A");
                PushUndoOn(_chB, _undoB, "XY Art B");
                _chA.Table = x; _chB.Table = y;
                _xyArtTableA = x; _xyArtTableB = y;
                _xyArtTurns = turns; _xyArtShape = XyArtShape.SelectedIndex;
                _chA.Fs = _chB.Fs = fs;
                _chA.LengthText = _chB.LengthText = n.ToString(CultureInfo.InvariantCulture);
                string label = ((ComboBoxItem)XyArtShape.SelectedItem).Content.ToString();
                _chA.SourceNote = "XY Art " + label + " · X";
                _chB.SourceNote = "XY Art " + label + " · Y";
                // Tracking duplicates A into B on the next ordinary build;
                // disable it visibly instead of silently losing Y.
                if (TrackToggle.IsChecked == true) TrackToggle.IsChecked = false;
                SetEditingChannel(false);
                SetView(ViewMode.Xy);
                UpdateXyArtClockReadout();
                HintText.Text = "XY Art: " + label + " · A=X, B=Y · preview fs="
                    + EngineeringFormat.Format(fs, "Hz") + " · figure "
                    + (turns * fs / n).ToString("0.######", CultureInfo.InvariantCulture)
                    + " turns/s (" + turns + " turns / " + n + " points). Board uses Figure turns/s above, not preview fs.";
            }
            catch (Exception ex) { HintText.Text = "XY Art: " + ex.Message; }
        }

        private int _xyPairStage; // 0 idle, 1 A upload, 2 B upload, then sync
        private double[] _xyUploadA, _xyUploadB;
        private string _xyUploadLawA, _xyUploadLawB;
        private bool XyUploadStillMatches()
        {
            return HasIntactXyArtPair() && ReferenceEquals(_chA.Table, _xyUploadA)
                && ReferenceEquals(_chB.Table, _xyUploadB)
                && OutputLawNote(_chA) == _xyUploadLawA
                && OutputLawNote(_chB) == _xyUploadLawB;
        }
        private void OnUploadXyPair(object sender, RoutedEventArgs e)
        {
            if (_xyPairStage != 0 || _dacUploadBusy)
            {
                BoardOutText.Text = "XY pair: an upload is already in progress.";
                return;
            }
            if (!HasIntactXyArtPair())
            {
                BoardOutText.Text = "XY pair: geometry was edited independently or the sample clocks changed; rebuild A+B first.";
                return;
            }
            if (!double.TryParse(XyArtTargetBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out _xyPairTargetHz)
                || !double.TryParse(HwTimclkBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out _xyPairTimclkHz)
                || !(_xyPairTargetHz > 0) || !(_xyPairTimclkHz > 0)
                || double.IsInfinity(_xyPairTargetHz) || double.IsInfinity(_xyPairTimclkHz))
            {
                BoardOutText.Text = "XY pair: enter a finite positive figure-turn frequency f* and timer clock.";
                return;
            }
            _xyUploadA = _chA.Table; _xyUploadB = _chB.Table;
            _xyUploadLawA = OutputLawNote(_chA); _xyUploadLawB = OutputLawNote(_chB);
            _xyPairStage = 1;
            SendToBoard(false);
            if (!_dacUploadBusy) _xyPairStage = 0; // early guard refusal
        }

        private void OnLoadLibrary(object sender, RoutedEventArgs e)
        {
            double fs;
            int length;
            if (!TryGetSettings(out fs, out length)) return;
            string name = LibraryCombo.SelectedItem as string;
            if (string.IsNullOrEmpty(name))
            {
                HintText.Text = "Library: pick a preset first.";
                return;
            }
            try
            {
                double[] table = WaveformLibrary.Build(name, length);
                BuiltTable(table, fs, "library: " + name);
                HintText.Text = "Loaded '" + name + "' (" + length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples, one period) into channel " + (_editingB ? "B" : "A") + ".";
            }
            catch (Exception ex)
            {
                HintText.Text = "Library: " + ex.Message;
            }
        }

        private void OnMathApply(object sender, RoutedEventArgs e)
        {
            // R719 (F-60): the math combines the RAW tables, then stores the
            // result as a RAW table. `Effective` returns the channel's
            // OUTPUT volts (sign·scale·table + offset, or the range fit);
            // feeding those back into `target.Table` made the target's law
            // apply a second time — A at ×2 asked for A+B and rendered
            // 4·A + 2·B. The output law is a view of the table, not an input
            // to it (ArbTableOps' own header draws this line), and the
            // target's law is reset below in the same undoable step.
            double[] a = _chA.Table;
            double[] b = _chB.Table;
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
                target.ScaleText = "1";
                target.OffsetText = "0";
                target.Invert = false;
                target.RangeFit = false;
                target.SourceNote = target.SourceNote + " · math "
                    + (op == '+' ? "A+B" : op == '-' ? "A-B" : "A*B");
                if (intoB == _editingB) SetEditingChannel(_editingB);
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
            if (NoTable()) return;
            int window;
            if (!TryParseInt(SmoothWindowBox.Text, out window) || window < 1 || window > Active.Table.Length)
            {
                HintText.Text = "Smooth: the window must be 1.." + Active.Table.Length.ToString("N0", CultureInfo.InvariantCulture) + " samples.";
                return;
            }
            bool periodic = BoundaryModeCombo == null || BoundaryModeCombo.SelectedIndex == 0;
            double[] result = periodic
                ? ArbTableOps.SmoothPeriodic(Active.Table, window)
                : ArbTableOps.Smooth(Active.Table, window);
            PushUndo("smooth " + window);
            Active.Table = result;
            Active.SourceNote = Active.SourceNote + (periodic ? " · smoothed (loop)" : " · smoothed (partial edges)");
            RenderAll();
            UpdateOpButtons();
            HintText.Text = periodic
                ? "Loop smooth: centered wrap; an even window is half a sample left."
                : "One-shot smooth: centered partial edges; an even window is half a sample left.";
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
            // R719 (F-72): say the Overlay refusal out loud. A pencil that is
            // ON but paints nothing in the current view is the silent
            // substitution this round exists to remove.
            bool penHasRate = _view == ViewMode.ChA || _view == ViewMode.ChB;
            HintText.Text = _drawMode
                ? (penHasRate
                    ? "Draw ON for channel " + (_editingB ? "B" : "A") + ": left-drag on its chart paints samples (gaps fill linearly); one stroke = one undo."
                    : "Draw ON, but the pen answers only in the Signal 1 / Signal 2 views - Overlay shows two rates on one axis, so a stroke has no single sample index. Switch the view to paint.")
                : "Draw off - the chart's rubber-band zoom is back.";
        }

        /// <summary>The pencil rides the unified chart for the active channel.</summary>
        private void ApplyDrawMode()
        {
            if (ScopeChart == null) return;
            // R719 (F-72): NOT Overlay. The pencil converts the pointer's time
            // to a sample index with Active.Fs, and Overlay draws A at its own
            // rate and B at B's on ONE axis (RenderOverlayView). With A at
            // 48 kS/s and B at 96 kS/s, painting along B's trace wrote at half
            // the index the pointer was over -- the stroke landed compressed
            // into the left half of the wrong table, and nothing on screen or
            // in the status line said so. The edit event carries no trace
            // identity (SimpleLineChart.FreehandEditEventArgs has TimeSec,
            // Value, IsStrokeStart), so the pen answers only in the view where
            // ONE rate owns the axis; Overlay is a viewing mode.
            bool canDraw = _drawMode && (_view == ViewMode.ChA || _view == ViewMode.ChB);
            ScopeChart.SetEditMode(canDraw);
        }

        private void OnFreehandEdit(object sender, SimpleLineChart.FreehandEditEventArgs e)
        {
            if (!_drawMode) return;
            // R719 (F-72): the same rule as ApplyDrawMode -- one rate, one
            // axis, one table. See the note there.
            if (_view != ViewMode.ChA && _view != ViewMode.ChB) return;
            if (Active.Table == null || Active.Table.Length == 0 || Active.Fs <= 0) return;

            int index = (int)Math.Round(e.TimeSec * Active.Fs);
            if (index < 0 || index >= Active.Table.Length) return;   // the drag left the span

            // WYSIWYG: the chart shows out = sign*scale*v + dc, so the pen
            // writes the INVERSE: v = (y - dc) / (sign*scale).
            // R282ak: with the RANGE FIT owning the channel the chart shows
            // out = a·v + b (a = (max-min)/(tmax-tmin) off the cached
            // source span, b = min - a·tmin; the invert mirrors about the
            // range's midpoint) — the pen writes THAT inverse.
            double value;
            // R719 build fix: rmin/rmax are filled by the TryParseDouble calls
            // in the rangeLaw chain below; definite assignment does not follow a
            // conjunctive chain held in a local bool, so seed them. They are read
            // only when rangeLaw is true, which requires both parses to succeed.
            double rmin = 0, rmax = 0;
            bool rangeLaw = Active.RangeFit
                && TryParseDouble(Active.RangeMinText, out rmin)
                && TryParseDouble(Active.RangeMaxText, out rmax)
                && rmax > rmin
                && Active.TableSpanKnown;
            if (rangeLaw)
            {
                if (e.IsStrokeStart || !_drawLawFrozen)
                {
                    // R719 (F-63): the ONE capture. a, b and the range
                    // mid-point are read from the table AS IT STANDS BEFORE
                    // the stroke's first sample lands, and never again.
                    _drawLawA = (rmax - rmin) / (Active.TableMax - Active.TableMin);
                    _drawLawB = rmin - _drawLawA * Active.TableMin;
                    _drawLawRMin = rmin;
                    _drawLawRMax = rmax;
                    _drawLawFrozen = true;
                }
                double a = _drawLawA;
                double b = _drawLawB;
                double shown = Active.Invert
                    ? (_drawLawRMin + _drawLawRMax - e.Value) : e.Value;
                value = a != 0 ? (shown - b) / a : e.Value;
            }
            else
            {
                _drawLawFrozen = false;
                double scale, offset;
                if (!TryParseDouble(Active.ScaleText, out scale)) scale = 1;
                if (!TryParseDouble(Active.OffsetText, out offset)) offset = 0;
                double sign = Active.Invert ? -1.0 : 1.0;
                double divisor = sign * scale;
                value = divisor != 0 ? (e.Value - offset) / divisor : e.Value;
            }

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

        private bool NoTable()
        {
            if (Active.Table == null || Active.Table.Length == 0)
            {
                HintText.Text = "Build channel " + (_editingB ? "B" : "A") + " first — the ops need a table.";
                return true;
            }
            return false;
        }

        // ==================================================================
        // CHANNEL arithmetic (live: scale / offset / invert)
        // ==================================================================
        private void OnChannelParameterChanged(object sender, RoutedEventArgs e)
        {
            if (_switchingChannel) return;
            if (ScaleBox == null || OffsetBox == null || InvertToggle == null) return;   // during InitializeComponent
            Active.ScaleText = ScaleBox.Text;
            Active.OffsetText = OffsetBox.Text;
            Active.Invert = InvertToggle.IsChecked == true;
            // R282ak: the range-mode stash + the mutual exclusion (ONE
            // output law at a time — the Keysight amplitude/offset vs
            // high/low precedent)
            if (RangeFitToggle != null && RangeMinBox != null && RangeMaxBox != null)
            {
                Active.RangeFit = RangeFitToggle.IsChecked == true;
                Active.RangeMinText = RangeMinBox.Text;
                Active.RangeMaxText = RangeMaxBox.Text;
                ApplyRangeFitMode();
            }
            if (Active.Table != null && Active.Table.Length > 0) RenderAll();
        }

        /// <summary>R282ak: the output-law switch's own UI truth — while the
        /// range fit owns the channel the scale/offset boxes stand down
        /// (greyed, not cleared: their stash survives, one click brings
        /// them back).</summary>
        private void ApplyRangeFitMode()
        {
            if (ScaleBox == null || OffsetBox == null || RangeFitToggle == null) return;
            bool fit = RangeFitToggle.IsChecked == true;
            ScaleBox.IsEnabled = !fit;
            OffsetBox.IsEnabled = !fit;
        }

        /// <summary>The channel's OUTPUT table: out = ±scale·v + dc (the
        /// Keysight law — the offset survives the invert).</summary>
        private double[] Effective(ChannelState ch)
        {
            if (ch.Table == null || ch.Table.Length == 0) return null;
            // R282ak: the OUTPUT RANGE law — when the fit is on (and its
            // boxes parse to a real min < max) the channel's output is the
            // affine fit of the table's own span onto the requested range;
            // anything unreadable falls back to the scale/offset law and
            // the readout names it (a silent fallback is a lie).
            if (ch.RangeFit)
            {
                double rmin, rmax;
                if (TryParseDouble(ch.RangeMinText, out rmin)
                    && TryParseDouble(ch.RangeMaxText, out rmax)
                    && rmax > rmin)
                {
                    return ArbTableOps.ApplyRange(ch.Table, rmin, rmax, ch.Invert);
                }
            }
            double scale, offset;
            if (!TryParseDouble(ch.ScaleText, out scale)) scale = 1;
            if (!TryParseDouble(ch.OffsetText, out offset)) offset = 0;
            return ArbTableOps.ApplyChannel(ch.Table, scale, offset, ch.Invert);
        }

        /// <summary>R282ak: the channel's ACTIVE output law, as a sentence
        /// for the readout and the ARB log lines — the fit when it owns the
        /// channel, the scale/offset otherwise.</summary>
        private string OutputLawNote(ChannelState ch)
        {
            if (ch.RangeFit)
            {
                double rmin, rmax;
                if (TryParseDouble(ch.RangeMinText, out rmin)
                    && TryParseDouble(ch.RangeMaxText, out rmax)
                    && rmax > rmin)
                {
                    return "range " + rmin.ToString("+0.###;-0.###", CultureInfo.InvariantCulture)
                        + ".." + rmax.ToString("+0.###;-0.###", CultureInfo.InvariantCulture) + " V";
                }
                return "range UNREADABLE (min<max required) — the scale law carries the output";
            }
            double scale, offset;
            if (!TryParseDouble(ch.ScaleText, out scale)) scale = 1;
            if (!TryParseDouble(ch.OffsetText, out offset)) offset = 0;
            return "x" + scale.ToString("0.###", CultureInfo.InvariantCulture)
                + " " + offset.ToString("+0.###;-0.###", CultureInfo.InvariantCulture) + " V";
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
                ? " ✓ perfect loop (N=" + effective.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + "; the end sits one natural step below the start — the wrap supplies it)"
                : " ✗ FAILS — SNAP or crossfade");
        }

        private void UpdateSeamText()
        {
            if (SeamText == null) return;   // during InitializeComponent
            SeamText.Text = "A: " + DescribeSeam(_chA) + "\nB: " + DescribeSeam(_chB);
        }

        private void OnSeamSnap(object sender, RoutedEventArgs e)
        {
            if (NoTable()) return;
            double[] table = Active.Table;
            if (table.Length < 16)
            {
                HintText.Text = "Seam snap: the table needs at least 16 samples.";
                return;
            }
            // R229: THE FIRST-RETURN CUT — no pinned length, no resampling,
            // no fold: the samples are NEVER touched; the loop simply ends
            // at the signal's own first return (>= the ladder minimum), and
            // the exactness lives in the clock (f = K·fs/S; any target f*
            // needs the timer fs' = f*·S/K), never in bent data.
            LoopSeam.FirstReturnReport fr;
            double[] cut = LoopSeam.CutToFirstReturn(table,
                Math.Min(16, table.Length), table.Length, out fr);
            if (cut == null)
            {
                // R719 (F-38): the engine refuses for THREE reasons, but this
                // message had two branches — so a period WITH strength 0.94
                // whose residual gate still failed printed "strength 0.94 <
                // 0.750", a sentence that contradicts itself and sends the
                // user to the wrong repair (more stationary content would not
                // help; a shorter table or a crossfade would). The third
                // branch below keeps the printed comparison inside the branch
                // that owns it.
                string why38;
                if (fr.Period <= 0 || fr.Strength <= 0)
                {
                    why38 = " — the return is not identifiable (fewer than ~2.5 cycles in the table; record a longer table)";
                }
                else if (fr.Strength < 0.75)
                {
                    why38 = " — the content is not stationary enough (strength "
                        + fr.Strength.ToString("0.000", CultureInfo.InvariantCulture) + " < 0.750)";
                }
                else
                {
                    // strength passed, so the REFUSAL came from the wrap
                    // residual (bestScore > 25 % of the table's span)
                    why38 = " — a periodic candidate exists (strength "
                        + fr.Strength.ToString("0.000", CultureInfo.InvariantCulture)
                        + " >= 0.750) but its wrap residual exceeds 25 % of the table's span:"
                        + " the content is not repeating closely enough";
                }
                HintText.Text = "Seam cut REFUSED for channel " + (_editingB ? "B" : "A")
                    + why38
                    + ". Crossfade instead: the wrap step becomes a ramp.";
                return;
            }
            double eyBefore, exBefore;
            LoopSeam.SeamErrorsPublic(table, out eyBefore, out exBefore);
            if (fr.Path == "noop")
            {
                HintText.Text = "Channel " + (_editingB ? "B" : "A")
                    + " already loops at its own length — no shorter return exists, nothing to cut (the wrap still steps "
                    + EngineeringFormat.Format(fr.SeamValueError, "V") + " value / "
                    + EngineeringFormat.Format(fr.SeamSlopeError, "V")
                    + " slope — the sampling grid's own curvature; crossfade, or record at a length the grid supports).";
                return;
            }
            PushUndo("first-return cut");
            Active.Table = cut;
            Active.LengthText = fr.CutLength.ToString(CultureInfo.InvariantCulture);
            LengthBox.Text = Active.LengthText;
            Active.SourceNote = Active.SourceNote + " · cut at the first return ("
                + fr.CutLength.ToString("N0", CultureInfo.InvariantCulture) + ", K=" + fr.Cycles + ")";
            RenderAll();
            double fLoop = Active.Fs > 0 ? fr.Cycles * Active.Fs / fr.CutLength : 0;
            if (BoardOutText != null)
            {
                BoardOutText.Text = "SNAP (ch " + (_editingB ? "B" : "A") + "): S="
                    + fr.CutLength.ToString("N0", CultureInfo.InvariantCulture) + " pts (K=" + fr.Cycles
                    + " cycles, " + fr.DroppedPoints.ToString("N0", CultureInfo.InvariantCulture) + " dropped)"
                    + (fLoop > 0 ? " · loop f=" + fLoop.ToString("0.###", CultureInfo.InvariantCulture) + " Hz" : "")
                    + " · ρ=" + FormatRho(LoopSeam.SeamRatio(cut)) + " (" + fr.Path + ").";
            }
            // R700 (his «اون متنای پایین صفحه هم زیاد شلوغن، فقط چیزایی به
            // درد بخور بذار»): the seam verdict is now the four numbers a
            // bench acts on — S, K, the loop frequency with its exactness,
            // and ρ — plus ONE line of consequence when the cut could not be
            // exact. The essays moved into the log (Log.Info) where an audit
            // can still read them.
            double frStep = cut.Length >= 2 ? cut[1] - cut[0] : 0;
            string seam = "SNAP " + (_editingB ? "B" : "A") + ": S="
                + fr.CutLength.ToString("N0", CultureInfo.InvariantCulture)
                + " · K=" + fr.Cycles.ToString(CultureInfo.InvariantCulture)
                + " · loop " + (fLoop > 0
                    ? fLoop.ToString("0.####", CultureInfo.InvariantCulture) + " Hz"
                    : "—")
                + (fr.Path == "exact"
                    ? " EXACT (f = K·fs/S)"
                    : " (period " + fr.Period.ToString("0.###", CultureInfo.InvariantCulture)
                        + " samples is not whole — crossfade or move fs)")
                + " · ρ=" + FormatRho(LoopSeam.SeamRatio(cut));
            Log.Info("ARB snap ch=" + (_editingB ? "B" : "A")
                + " S=" + fr.CutLength.ToString(CultureInfo.InvariantCulture)
                + " K=" + fr.Cycles.ToString(CultureInfo.InvariantCulture)
                + " dropped=" + fr.DroppedPoints.ToString(CultureInfo.InvariantCulture)
                + " seam value " + EngineeringFormat.Format(fr.SeamValueError, "V")
                + " slope " + EngineeringFormat.Format(fr.SeamSlopeError, "V")
                + " (was " + EngineeringFormat.Format(eyBefore, "V") + " / "
                + EngineeringFormat.Format(exBefore, "V") + ")"
                + " end-step " + EngineeringFormat.Format(frStep, "V")
                + " path=" + fr.Path);
            HintText.Text = seam;
        }

        private void OnSeamCrossfade(object sender, RoutedEventArgs e)
        {
            if (NoTable()) return;
            int window;
            if (!TryParseInt(CrossfadeBox.Text, out window))
            {
                HintText.Text = "Crossfade: the window must be a whole number of samples.";
                return;
            }
            if (window < 1 || window >= Active.Table.Length)
            {
                HintText.Text = "Crossfade: the window must be 1.." + (Active.Table.Length - 1)
                    + " samples (the table has " + Active.Table.Length.ToString("N0", CultureInfo.InvariantCulture) + ").";
                return;
            }
            double rhoBefore = LoopSeam.SeamRatio(Active.Table);
            PushUndo("seam crossfade " + window);
            Active.Table = LoopSeam.Crossfade(Active.Table, window);
            double rhoAfter = LoopSeam.SeamRatio(Active.Table);
            Active.SourceNote = Active.SourceNote + " · crossfaded w=" + window
                + " (ρ " + FormatRho(rhoBefore) + "→" + FormatRho(rhoAfter) + ")";
            RenderAll();
            HintText.Text = "Crossfaded channel " + (_editingB ? "B" : "A") + " over " + window
                + " samples: ρ " + FormatRho(rhoBefore) + " → " + FormatRho(rhoAfter)
                + (LoopSeam.IsSeamless(Active.Table) ? " ✓ seamless." : " — still failing (try a longer window or SNAP).");
        }

        // Compare unchanged authored volts with the code-equivalent span.
        // Nonfinite authored values are counted, not silently hidden.
        private static string BuildAuthoredRangeNote(double[] table)
        {
            double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
            int nonfinite = 0;
            for (int i = 0; i < table.Length; i++)
            {
                double value = table[i];
                if (double.IsNaN(value) || double.IsInfinity(value)) { nonfinite++; continue; }
                if (value < lo) lo = value;
                if (value > hi) hi = value;
            }
            string range = lo <= hi
                ? "authored range " + lo.ToString("0.000", CultureInfo.InvariantCulture) + ".."
                    + hi.ToString("0.000", CultureInfo.InvariantCulture) + " V"
                : "authored range has no finite samples";
            return range + (nonfinite == 0 ? "" : " (non-finite samples: "
                + nonfinite.ToString(CultureInfo.InvariantCulture) + ")") + ".";
        }

        private int SelectedDacLutResolution()
        {
            if (DacLutResCombo == null) return 0;
            switch (DacLutResCombo.SelectedIndex)
            {
                case 1: return 512;
                case 2: return 1024;
                case 3: return 2048;
                case 4: return 4096;
                default: return 0;
            }
        }

        private double[] ResolveHardwareLoop(double[] table, int maxCap, out LoopSeam.FirstReturnReport fr, out string lutNote)
        {
            lutNote = "";
            double[] loop = LoopSeam.CutToFirstReturn(table, 16, maxCap, out fr);
            if (loop == null) return null;
            int targetPts = SelectedDacLutResolution();
            // User 2026-11-27: 290k wall, request min 512 for continuity. Auto (0) means no explicit LUT choice —
            // upscale small loops (<512) to 512 via periodic resample (ArbTableOps.ResamplePeriodic) — preserves
            // seamless wrap (no epsilon discontinuity), same law as explicit 512/1024/2048 choices. Capped by board 4096 later.
            if (targetPts == 0 && loop.Length < 512 && loop.Length >= 16 && maxCap >= 512)
            {
                // Only if it keeps fs in buffered spec when possible; otherwise keep original (seamless is law, rate is polite)
                // We don't know target fs here — defer to Solve; just ensure loop has minimum fidelity for high-rate DMA.
                // Resample periodic keeps phase continuity; verified by LoopSeam.SeamRatio in later H7 plan.
                int desired = 512;
                loop = ArbTableOps.ResamplePeriodic(loop, desired);
                fr.CutLength = desired;
                lutNote = " · LUT auto-upscaled → 512 pts (min fidelity for >290k stable, periodic — no discontinuity)";
                return loop;
            }
            if (targetPts > 0 && loop.Length != targetPts)
            {
                loop = ArbTableOps.ResamplePeriodic(loop, targetPts);
                fr.CutLength = targetPts;
                lutNote = " · LUT resampled → " + targetPts.ToString(CultureInfo.InvariantCulture) + " pts";
            }
            return loop;
        }

        // R230 H7 program estimate: integer timer/loop laws and an ideal
        // zero-order-hold model, using current UI/calibration snapshots.
        // No pin is measured; Send may later use different settings. The
        // authored table is never mutated here.
        private void OnHardwarePlan(object sender, RoutedEventArgs e)
        {
            if (NoTable())
            {
                if (BoardOutText != null) BoardOutText.Text = HintText.Text;
                return;
            }
            // R282al (his 1638-line bench caught it): the plan encodes the
            // channel's OUTPUT table, the range fit included, exactly like
            // the send — the compute line read codes 807..3289 / 2.000 Vpp
            // over an active "range -1.5..+1.5 V" law while the pin played
            // 186..3910 / 3.001 Vpp. The preview's own promise (Compute
            // shows EXACTLY what the DAC encodes) now holds on both paths.
            double[] table = Effective(Active);
            if (table == null || table.Length < 16)
            {
                string msg = "H7 program: the table needs at least 16 samples.";
                HintText.Text = msg;
                if (BoardOutText != null) BoardOutText.Text = msg;
                return;
            }
            double target, timclk, vref;
            string targetText = HasIntactXyArtPair() ? XyArtTargetBox.Text : HwTargetBox.Text;
            if (!double.TryParse(targetText, System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture, out target) || !(target > 0) || double.IsInfinity(target)
                || !double.TryParse(HwTimclkBox.Text, System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture, out timclk) || timclk <= 0
                || !double.TryParse(HwVrefBox.Text, System.Globalization.NumberStyles.Float,
                    CultureInfo.InvariantCulture, out vref) || vref <= 0)
            {
                string msg = "H7 program: f*, TIMxCLK and Vref must be positive numbers.";
                HintText.Text = msg;
                if (BoardOutText != null) BoardOutText.Text = msg;
                return;
            }
            // 1) the seamless loop: the first-return cut (reported, not materialized)
            LoopSeam.FirstReturnReport fr;
            string lutNote;
            double[] loop = ResolveXyAwareLoop(table, DacClock.NdtrMax, out fr, out lutNote);
            if (loop == null)
            {
                // R719 (F-38): the SAME self-contradiction as the seam-cut
                // path above — three refusal causes, two message branches.
                string why38b;
                if (fr.Period <= 0 || fr.Strength <= 0)
                {
                    why38b = " — the return is not identifiable (fewer than ~2.5 cycles in the table; record a longer table)";
                }
                else if (fr.Strength < 0.75)
                {
                    why38b = " — the content is not stationary enough (strength "
                        + fr.Strength.ToString("0.000", CultureInfo.InvariantCulture) + " < 0.750)";
                }
                else
                {
                    why38b = " — a periodic candidate exists (strength "
                        + fr.Strength.ToString("0.000", CultureInfo.InvariantCulture)
                        + " >= 0.750) but its wrap residual exceeds 25 % of the table's span:"
                        + " the content is not repeating closely enough";
                }
                string msg = "H7 program REFUSED for channel " + (_editingB ? "B" : "A")
                    + why38b + ".";
                HintText.Text = msg;
                if (BoardOutText != null) BoardOutText.Text = msg;
                return;
            }
            // 2) the integer clock
            DacClock.DacClockPlan plan = DacClock.Solve(timclk, target, fr.CutLength, fr.Cycles);
            if (plan.Path == "refused")
            {
                string msg = "H7 program REFUSED for channel " + (_editingB ? "B" : "A")
                    + ": " + plan.Refusal + ".";
                HintText.Text = msg;
                if (BoardOutText != null) BoardOutText.Text = msg;
                return;
            }
            // 3) the 12-bit staircase model — R282n's scaling, R282p's two
            // knobs: the DC fit (the pin swings 0..Vref only) and the
            // EFFECTIVE bits — use the same calibration snapshot and then
            // the same EncodeForPin law as send. Compute is only a plan: the
            // calibration/settings can change before upload and no pin is read.
            CalTable activeCal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
            bool dcShiftEnabled = DcShiftBox == null || DcShiftBox.IsChecked == true;
            double dcOffset;
            int dacBits, clipped, codeMin, codeMax;
            ushort[] codes = EncodeForPin(loop, vref,
                out dcOffset, out dacBits, out clipped, out codeMin, out codeMax,
                activeCal, _editingB ? 1 : 0);
            // R666 (SL-05): the staircase numbers now ride the PLAN
            // (plan.ZohGain / ZohDroopDb / ZohPrecompGain / FirstImage*),
            // computed once by the solver that knows fs, so the report and
            // the verdict cannot drift apart. DacClock.ZohGain is still the
            // one owner of the sinc law; the plan just calls it.
            // 4) the program
            string seamNote = fr.Path == "approx"
                ? " The loop's own wrap still steps " + EngineeringFormat.Format(fr.SeamValueError, "V")
                    + " (the period is not a whole number of samples — crossfade first if you need it cleaner)."
                : "";
            HintText.Text = "H7 PROGRAM for channel " + (_editingB ? "B" : "A") + " — plan preview, not a pin measurement:"
                + (fr.Path == "xy-closed" ? " XY complete paired table: " : " Loop: the first return at ")
                + fr.CutLength.ToString("N0", CultureInfo.InvariantCulture)
                + " points (" + fr.Cycles + (fr.Path == "xy-closed" ? " figure turns)" : " whole cycles)")
                + (fr.Path == "noop" || fr.Path == "xy-closed"
                    ? " (no per-axis cut)"
                    : ", " + fr.DroppedPoints.ToString("N0", CultureInfo.InvariantCulture) + " dropped")
                + " — the authored table is untouched; the plan uses the effective table and current DAC calibration. "
                + BuildAuthoredRangeNote(Active.Table) + seamNote
                + " Timer: PSC=" + plan.Psc + ", ARR=" + plan.Arr
                + " (TIM7 paces DAC A/PA4, TIM2 paces DAC B/PA5 — both APB1 at TIMxCLK)"
                + " → TRGO at fs = TIMxCLK/((PSC+1)(ARR+1)) = "
                + plan.Fs.ToString("0.########", CultureInfo.InvariantCulture) + " Hz — the DAC's trigger."
                + " Frequency: f = K·fs/S = " + plan.Fout.ToString("0.########", CultureInfo.InvariantCulture) + " Hz"
                + (plan.Path == "exact"
                    ? " — EXACT (the error is identically zero: every term an integer)."
                    : " — the best the integers allow (Δ "
                        + plan.ErrorHz.ToString("+0.######;-0.######", CultureInfo.InvariantCulture) + " Hz = "
                        + plan.ErrorPpm.ToString("+0.0;-0.0", CultureInfo.InvariantCulture)
                        + " ppm; a different TIMxCLK or a different table length can close it — never bent data).")
                + (fr.Path == "xy-closed"
                    ? " XY law: table repetition " + (plan.Fs / fr.CutLength).ToString("0.######", CultureInfo.InvariantCulture)
                        + " Hz; f*=" + plan.Fout.ToString("0.######", CultureInfo.InvariantCulture)
                        + " figure turns/s (the X/Y harmonics are shape-dependent)."
                    : " Loop law: K=" + fr.Cycles.ToString(CultureInfo.InvariantCulture)
                        + " whole cycle(s) per loop — f* is the LOOP's own repetition rate"
                        + (fr.Cycles > 1
                            ? "; an m-th harmonic plays at m times the loop base"
                            : " (one cycle of a single tone plays at f*)") + ".")
                + " DMA: circular, half-word, NDTR = " + fr.CutLength.ToString("N0", CultureInfo.InvariantCulture)
                + " → " + plan.DmaBytes.ToString("N0", CultureInfo.InvariantCulture)
                + " bytes — the loop replays forever, zero CPU."
                + (fr.CutLength > 4096
                    ? " [!] the BOARD's table caps at 4096 points (the R282m wire) — this loop is "
                        + fr.CutLength.ToString("N0", CultureInfo.InvariantCulture)
                        + "; cut or resample shorter before → DAC."
                    : "")
                + (dcShiftEnabled
                    ? " DC shift " + dcOffset.ToString("+0.###;-0.###;0", CultureInfo.InvariantCulture)
                        + " V enabled (midline → Vref/2; midline is (min+max)/2, not the waveform mean)."
                    : " DC shift OFF — negative or excessive values may clip; centering is not implied.")
                + " DAC: 12-bit right-aligned (DHR12Rx), " + dacBits.ToString(CultureInfo.InvariantCulture)
                + " effective bits — codes " + codeMin.ToString(CultureInfo.InvariantCulture)
                + ".." + codeMax.ToString(CultureInfo.InvariantCulture)
                + " (" + ((codeMax - codeMin) * 100.0 / ((1 << dacBits) - 1.0)).ToString("0", CultureInfo.InvariantCulture)
                + "% of the pin's full scale)"
                + " = volts/Vref × " + (1 << dacBits).ToString(CultureInfo.InvariantCulture)
                + (dacBits < 12
                    ? " << " + (12 - dacBits).ToString(CultureInfo.InvariantCulture)
                        + " (the smaller scale rides the 12-bit wire at FULL scale)"
                    : "")
                + ", LSB " + EngineeringFormat.Format(vref / (1 << dacBits), "V")
                + ", worst ±" + EngineeringFormat.Format(vref / (2 << dacBits), "V")
                + ", SQNR ≈ " + (6.02 * dacBits + 1.76).ToString("0.0", CultureInfo.InvariantCulture) + " dB"
                + " (the frequency never depends on the bits — the timer makes it)"
                + (clipped > 0
                    ? " — [!] " + clipped.ToString("N0", CultureInfo.InvariantCulture)
                        + " samples CLIPPED in the code model (the table leaves 0..Vref)"
                    : " — nothing clipped")
                // R666 (SL-05): the staircase line used to print a bare
                // gain factor and leave the operator to take its logarithm.
                // The number that matters on a bench is the dB the tone
                // comes out LOW, the pre-emphasis that would cancel it (and
                // the headroom that costs), where the first image actually
                // sits, and the fact that a longer table SPENDS the
                // frequency ceiling it buys resolution with.
                + " The pin is a zero-order-hold staircase — it holds each"
                + " code for a whole sample period, so the fundamental comes"
                + " out LOW by "
                + Math.Abs(plan.ZohDroopDb).ToString("0.000", CultureInfo.InvariantCulture)
                + " dB (×" + plan.ZohGain.ToString("0.######", CultureInfo.InvariantCulture)
                + ", at " + (plan.Fs / Math.Max(1e-12, plan.Fout)).ToString("0.0", CultureInfo.InvariantCulture)
                + " samples per cycle). This is the IDEAL staircase alone;"
                + " the analog chain is extra and is not modelled here."
                + (plan.ZohPrecompGain > 1.0 && !double.IsInfinity(plan.ZohPrecompGain)
                    ? " To cancel it the table would have to be pre-emphasised ×"
                        + plan.ZohPrecompGain.ToString("0.####", CultureInfo.InvariantCulture)
                        + " at this frequency — which costs "
                        + (100.0 - 100.0 / plan.ZohPrecompGain).ToString("0.0", CultureInfo.InvariantCulture)
                        + "% of full scale, so a full-scale table must shrink first."
                    : "")
                + " First image: " + EngineeringFormat.Format(plan.FirstImageHz, "Hz")
                + " (fs − f), itself " + Math.Abs(plan.FirstImageDb).ToString("0.00", CultureInfo.InvariantCulture)
                + " dB down — real, in the output, and only your"
                + " reconstruction filter removes it."
                + " Ceiling: S=" + fr.CutLength.ToString("N0", CultureInfo.InvariantCulture)
                + " and K=" + fr.Cycles.ToString(CultureInfo.InvariantCulture)
                + " cap this channel at " + EngineeringFormat.Format(plan.MaxInSpecFoutHz, "Hz")
                + " with fs at the 1 Msps spec — the table length and the"
                + " rate ceiling are ONE constraint (f = K·fs/S), not two."
                + (plan.RateAboveSpec
                    ? " [!] fs = " + EngineeringFormat.Format(plan.Fs, "Hz")
                        + " is ABOVE the DAC's 1 Msps spec (the buffer settles a full-scale step in ~1.7 µs typ)"
                        + " — full-scale steps may not settle; lower fs or accept the slew."
                    : "")
                // Ideal code-equivalent span is not a measured pin voltage.
                + " " + BuildPinVoltsNote(codeMin, codeMax, vref) + ".";
            // The channel readout also carries the model, labeled ideal.
            Active.PinVoltsNote = BuildPinVoltsNote(codeMin, codeMax, vref);
            Active.PinNote = "PSC=" + plan.Psc + " ARR=" + plan.Arr
                + " → fs " + EngineeringFormat.Format(plan.Fs, "Hz")
                + ", f " + plan.Fout.ToString("0.########", CultureInfo.InvariantCulture) + " Hz "
                + (plan.Path == "exact" ? "EXACT"
                    : "(" + plan.ErrorHz.ToString("+0.######;-0.######", CultureInfo.InvariantCulture)
                        + " Hz, " + plan.ErrorPpm.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + " ppm)");
            if (BoardOutText != null)
            {
                BoardOutText.Text = "Compute (ch " + (_editingB ? "B" : "A") + "): N="
                    + fr.CutLength.ToString("N0", CultureInfo.InvariantCulture)
                    + " (K=" + fr.Cycles.ToString(CultureInfo.InvariantCulture) + ")" + lutNote
                    + " · " + Active.PinNote
                    + " · codes " + codeMin.ToString(CultureInfo.InvariantCulture)
                    + ".." + codeMax.ToString(CultureInfo.InvariantCulture)
                    + " (" + ((codeMax - codeMin) * 100.0 / ((1 << dacBits) - 1.0)).ToString("0", CultureInfo.InvariantCulture) + "% FS)"
                    + (clipped > 0 ? " · [!] " + clipped.ToString(CultureInfo.InvariantCulture) + " clipped" : " · 0 clipped")
                    + (fr.CutLength > 4096 ? " · [!] >4096 LUT (select 512..4096 in DAC LUT)" : "");
            }
            // R282ak: the PLAN's audit line — every number the pin will
            // obey, on the record BEFORE the send (the 3012 Hz mystery of
            // this bench would have been one grep)
            Log.Info("ARB compute ch=" + (_editingB ? "B" : "A")
                + " f*=" + target.ToString("0.###", CultureInfo.InvariantCulture)
                + " S=" + fr.CutLength.ToString(CultureInfo.InvariantCulture)
                + " K=" + fr.Cycles.ToString(CultureInfo.InvariantCulture)
                + " PSC=" + plan.Psc.ToString(CultureInfo.InvariantCulture)
                + " ARR=" + plan.Arr.ToString(CultureInfo.InvariantCulture)
                + " fs=" + plan.Fs.ToString("0.########", CultureInfo.InvariantCulture)
                + " f=" + plan.Fout.ToString("0.########", CultureInfo.InvariantCulture)
                + (plan.Path == "exact" ? " EXACT"
                    : " d=" + plan.ErrorHz.ToString("+0.######;-0.######", CultureInfo.InvariantCulture)
                        + "Hz " + plan.ErrorPpm.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + "ppm")
                + " Vref=" + vref.ToString("0.###", CultureInfo.InvariantCulture)
                + " bits=" + dacBits.ToString(CultureInfo.InvariantCulture)
                + " codes=" + codeMin.ToString(CultureInfo.InvariantCulture)
                + ".." + codeMax.ToString(CultureInfo.InvariantCulture)
                + " dc=" + dcOffset.ToString("+0.###;-0.###", CultureInfo.InvariantCulture)
                + " clipped=" + clipped.ToString(CultureInfo.InvariantCulture)
                + " · out: " + OutputLawNote(Active)
                + " · " + Active.PinVoltsNote);
            RenderAll();
        }

        // ==================================================================
        // R282n: THE BOARD OUTPUT — the → DAC buttons. The R282m wire
        // (SET_DAC 0x17 + SET_DAC_DATA 0x18, EnfDevice.SetDacWaveform) is
        // the road; this is the truck. THE LAWS:
        //   * the board handle is the SCOPE'S live session (ScopeTapHub.
        //     LiveBoard — the one-session law: the editor never opens its
        //     own device; no live run, no upload, and the hint says so);
        //   * the plan is the channel's own table: the first-return cut
        //     (S points, K cycles) + the integer clock for f* — N is what
        //     was AUTHORED, the timer does the frequency (never bent data);
        //   * the board's table law: 16..4096 points (the R282m wire) —
        //     anything longer is refused HERE with the numbers;
        //   * the 1 Msps DAC spec wall: pre-refused here with the numbers
        //     (the port guards it too — a stale host cannot wedge the pin);
        //   * the scaling is the PIN's own: 12-bit codes 0..4095 against
        //     Vref (EncodeCodes — every clamp COUNTED; a clipped table is
        //     WARNED, never silently shipped);
        //   * the verdict is the BOARD'S OWN ECHO (N/PSC/ARR/received/
        //     running — the device's state, not our request).
        // The upload blocks (wire roundtrips) — it runs on a background
        // thread and the verdict marshals home.
        // ==================================================================
        private bool _dacUploadBusy;

        /// <summary>R700 (his buffer order): the DAC output buffer switch.
        /// ON (default, checked) = MODE 1 (buffered, the path the DAC is
        /// characterised at); OFF = MODE 0 (the raw R_DAC ≈ 13 kΩ path —
        /// full 0..Vref swing, ~1.7 µs settle, high-Z load only). One law
        /// for every send, the preview and the status line.</summary>
        private byte DacBufferMode()
        {
            return (BoardDacBufferCheck != null && BoardDacBufferCheck.IsChecked == true)
                ? (byte)1 : (byte)0;
        }

        private static string DacBufferLabel(byte mode)
        {
            return mode == 0 ? "buffer OFF (MODE=010)" : "buffer ON (MODE=000)";
        }

        /// <summary>Flipping the switch while a channel is playing applies at
        /// once — the firmware takes a bare channel+buffer frame, so the
        /// table, the pace and the phase never move for a mode change.</summary>
        private void OnDacBufferChanged(object sender, RoutedEventArgs e)
        {
            if (BoardOutText == null) return;      // during InitializeComponent
            byte mode = DacBufferMode();
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.ScopeTapHub.LiveBoard;
            if (board == null)
            {
                BoardOutText.Text = "Board: DAC output " + DacBufferLabel(mode)
                    + " — applies to the next Send (no live board session yet).";
                return;
            }
            System.Threading.Tasks.Task.Run(delegate
            {
                string verdict;
                try
                {
                    bool a = board.TrySetDacBuffer(0, mode);
                    bool b = board.TrySetDacBuffer(1, mode);
                    verdict = (a && b)
                        ? "Board: DAC output " + DacBufferLabel(mode)
                            + " on BOTH channels (the running pin switched path; table, pace and phase kept)."
                        : "Board: DAC output " + DacBufferLabel(mode)
                            + " is set for the next Send (this flash does not take the live switch).";
                }
                catch (Exception ex)
                {
                    verdict = "Board: DAC output " + DacBufferLabel(mode)
                        + " NOT applied — " + ex.Message
                        + (ex.Message.IndexOf("bad command", StringComparison.OrdinalIgnoreCase) >= 0
                            ? " → the flash predates R700 (reflash the board); a Send still plans it."
                            : "");
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    Log.Info("ARB dac-buffer mode=" + mode + " " + verdict);
                    BoardOutText.Text = verdict;
                }));
            });
        }

        private void OnSendDacA(object sender, RoutedEventArgs e) { SendToBoard(false); }
        private void OnSendDacB(object sender, RoutedEventArgs e) { SendToBoard(true); }
        private void OnStopDacA(object sender, RoutedEventArgs e) { StopBoardDac(false); }
        private void OnStopDacB(object sender, RoutedEventArgs e) { StopBoardDac(true); }

        private void SetDacButtonsEnabled(bool enabled)
        {
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.ScopeTapHub.LiveBoard
                ?? Enf.OcsFFT.App.Services.BoardSession.Device;
            Enf.OcsFFT.Core.Devices.DeviceCapabilities caps = board != null ? board.Capabilities : null;
            bool chASupported = !enabled || caps == null || SignalLabDacPlanner.IsHardwareChannelSupported(caps, 0);
            bool chBSupported = !enabled || caps == null || SignalLabDacPlanner.IsHardwareChannelSupported(caps, 1);
            SendDacAButton.IsEnabled = enabled && chASupported;
            SendDacBButton.IsEnabled = enabled && chBSupported;
            StopDacAButton.IsEnabled = enabled && chASupported;
            StopDacBButton.IsEnabled = enabled && chBSupported;
            SyncDacButton.IsEnabled = enabled && chASupported && chBSupported;
        }

        /// <summary>R282p: the EFFECTIVE bits off the panel's combo
        /// (12/10/8 — the pin's silicon is 12; fewer bits quantize
        /// harder, the frequency never moves).</summary>
        private int ReadDacBits()
        {
            int idx = DacBitsBox == null ? 0 : DacBitsBox.SelectedIndex;
            if (idx == 1) return 10;
            if (idx == 2) return 8;
            return 12;
        }

        /// <summary>R282ah (his Vref bench — «وی رف رو سه و سه بذارم و
        /// حسابش بکنم ولتاجی که ایدیسی میخونه پیک تو پیک دو ولته من یه
        /// رفع آوردم روی دو و یک دهم که اون طرف پیک تو پیک توی اسکوپ
        /// شد سه و یک دهم ولت»): the PIN'S OWN VOLTS, from the codes the
        /// pin will actually play — the number the scope's Vpp must
        /// match. His two cases, by exactly this arithmetic: a 2.00 Vpp
        /// authored table at Vref=3.3 encodes to codes 806..3282 → the
        /// pin plays 0.649..2.645 V (his log's own meas= 1.99 V, mean
        /// 1.645 = the Vref/2 midline); the SAME table told Vref=2.1
        /// encodes to 97..4003 → 0.078..3.219 V (3.14 Vpp — his reading).
        /// THE LAW WAS ALWAYS code = volts/Vref × 2^bits (Vref is the
        /// DIVISOR of the volt→code map and the pin's CEILING — a bigger
        /// Vref entry makes the codes SMALLER); what was missing is the
        /// sentence that says it in pin volts, where the scope can
        /// judge it.</summary>
        private static string BuildPinVoltsNote(int codeMin, int codeMax, double vref)
        {
            // R719 (F-05): the divisor is the ENCODE law's own container —
            // 2^bits, the same `levels` DacClock.EncodeCodes scales by —
            // never 4095. The old `% of the Vref ceiling` figure below still
            // divided by 4095 at 12 bits, so it disagreed with the volts on
            // the same line by 1 LSB (0.024 %, 0.8 mV at Vref 3.3 V).
            double fullScale = 4096.0;
            double lo = codeMin / fullScale * vref;
            double hi = codeMax / fullScale * vref;
            // R282ak (his 2.77 V question): the pin rides the DAC's OUTPUT
            // BUFFER, whose linear span is ~0.2 V short of each rail
            // (AN4566 typ) — his own bench proves it: the boot default
            // sine (codes 298..3798 = 0.24..3.06 V) reads its full 2.77 Vpp
            // while the FULL-SCALE square (0..4095) reads ~2.9 Vpp, not
            // 3.3 — the buffer clips the tips. A plan whose pin span
            // leaves the buffered window says so HERE, next to its own
            // numbers (the encode law itself never changes).
            double railLo = 0.2, railHi = vref - 0.2;
            string rail = (lo < railLo || hi > railHi)
                ? " [!] beyond the output buffer's ~" + railLo.ToString("0.0", CultureInfo.InvariantCulture)
                    + ".." + railHi.ToString("0.0", CultureInfo.InvariantCulture)
                    + " V linear span (~0.2 V/rail typ, AN4566) — the tips may clip"
                : "";
            return "ideal code-equivalent " + lo.ToString("0.000", CultureInfo.InvariantCulture)
                + ".." + hi.ToString("0.000", CultureInfo.InvariantCulture) + " V ("
                + (hi - lo).ToString("0.000", CultureInfo.InvariantCulture) + " Vpp · mid "
                + ((lo + hi) / 2.0).ToString("0.000", CultureInfo.InvariantCulture)
                + " V · " + ((codeMax - codeMin) * 100.0 / (fullScale - 1.0)).ToString("0",
                    CultureInfo.InvariantCulture)
                + "% of the " + vref.ToString("0.###", CultureInfo.InvariantCulture)
                + " V ceiling; before physical gain/offset, not measured)" + rail;
        }

        /// <summary>R282p (his two scale orders): the PIN's own encode —
        /// ONE law for the Compute preview and the → DAC send. The DC fit
        /// first (the pin swings 0..Vref only: the loop's midline moves to
        /// Vref/2 when the box is checked — his bipolar cos table clamping
        /// at 0 V was exactly the «لبِ بریده» he saw on the pin), then
        /// EncodeCodes at the effective bits, then the code span. Every
        /// clamp is COUNTED (the R282m law).</summary>
        private ushort[] EncodeForPin(double[] loop, double vref,
            out double dcOffset, out int bits, out int clipped,
            out int codeMin, out int codeMax,
            CalTable cal = null, int dacChannel = -1)
        {
            bits = ReadDacBits();
            dcOffset = 0.0;
            double[] encodeLoop = loop;
            if (DcShiftBox == null || DcShiftBox.IsChecked == true)
            {
                double lo = double.MaxValue, hi = double.MinValue;
                for (int i = 0; i < loop.Length; i++)
                {
                    if (loop[i] < lo) lo = loop[i];
                    if (loop[i] > hi) hi = loop[i];
                }
                dcOffset = vref / 2.0 - (lo + hi) / 2.0;
                if (dcOffset != 0.0)
                {
                    encodeLoop = new double[loop.Length];
                    for (int i = 0; i < loop.Length; i++) encodeLoop[i] = loop[i] + dcOffset;
                }
            }
            if (cal != null && dacChannel >= 0)
            {
                encodeLoop = cal.CompensateDacTable(dacChannel, encodeLoop);
            }
            ushort[] codes = DacClock.EncodeCodes(encodeLoop, vref, bits, out clipped);
            codeMin = int.MaxValue; codeMax = int.MinValue;
            for (int ci = 0; ci < codes.Length; ci++)
            {
                if (codes[ci] < codeMin) codeMin = codes[ci];
                if (codes[ci] > codeMax) codeMax = codes[ci];
            }
            return codes;
        }

        private void SendToBoard(bool channelB)
        {
            string held = Workbench.Current.DisabledReason(WorkbenchInstruments.ArbEditor);
            if (held != null)
            {
                BoardOutText.Text = "\u26a0 DAC / Arbitrary Generator held down: " + held
                    + " — untick Max performance in the Logic Analyzer to re-enable DAC output.";
                return;
            }
            if (_dacUploadBusy)
            {
                BoardOutText.Text = "Board: an upload is already in flight — waiting for its verdict.";
                return;
            }
            string label = channelB ? "B" : "A";
            ChannelState ch = channelB ? _chB : _chA;
            if (_xyPairStage != 0 && !XyUploadStillMatches())
            {
                BoardOutText.Text = "XY pair changed while uploading; B/sync refused. A may still run: STOP A explicitly, then rebuild the pair.";
                return;
            }
            double target, timclk, vref;
            target = _xyPairStage != 0 ? _xyPairTargetHz : 0;
            timclk = _xyPairStage != 0 ? _xyPairTimclkHz : 0;
            string targetText = HasIntactXyArtPair() ? XyArtTargetBox.Text : HwTargetBox.Text;
            if ((_xyPairStage == 0 && (!double.TryParse(targetText, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out target) || !(target > 0) || double.IsInfinity(target)
                || !double.TryParse(HwTimclkBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out timclk) || !(timclk > 0) || double.IsInfinity(timclk)))
                || !double.TryParse(HwVrefBox.Text, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out vref) || !(vref > 0) || double.IsInfinity(vref))
            {
                BoardOutText.Text = "Board: f*, TIMxCLK and Vref must be finite positive numbers.";
                return;
            }
            double[] table = Effective(ch);
            if (table == null || table.Length < 16)
            {
                BoardOutText.Text = "Board: channel " + label + " needs a table (at least 16 samples).";
                return;
            }
            // the seamless loop, capped at the BOARD'S table law (4096)
            LoopSeam.FirstReturnReport fr;
            string lutNote;
            double[] loop = ResolveXyAwareLoop(table, 4096, out fr, out lutNote);
            if (loop == null)
            {
                BoardOutText.Text = "Board: channel " + label + " REFUSED — the first return is not identifiable ("
                    + (fr.Period > 0 ? "period " + fr.Period.ToString("0.###", CultureInfo.InvariantCulture)
                        + " samples, strength " + fr.Strength.ToString("0.00", CultureInfo.InvariantCulture)
                        : "fewer than ~2.5 cycles") + "); SNAP/crossfade the table first.";
                return;
            }
            if (fr.CutLength > 4096)
            {
                BoardOutText.Text = "Board: channel " + label + " REFUSED — the loop is "
                    + fr.CutLength.ToString("N0", CultureInfo.InvariantCulture)
                    + " points but the board's table is 16..4096 (the R282m wire); cut or resample shorter.";
                return;
            }
            DacClock.DacClockPlan plan = DacClock.Solve(timclk, target, fr.CutLength, fr.Cycles);
            if (plan.Path == "refused")
            {
                BoardOutText.Text = "Board: channel " + label + " REFUSED — " + plan.Refusal;
                return;
            }
            // R282y (his ceiling bench: «نهایتا سیگنالی که میتونیم درست
            // کنیم 20800 هرتز ... مگه این دک ما تا یک مگا سمپل نباید
            // بتونه خروج بده پس مشکلش کجاست»): the ceiling WAS this
            // refusal — the port had no guard of its own (the firmware
            // paces whatever PSC/ARR it is given), only this editor-side
            // wall at fs > 1 Msps, and his 48-point loop put 21 kHz just
            // past it (1.0084 MHz). The 1 Msps number is the OUTPUT
            // BUFFER's SETTLE spec (AN4566: ~1.7 µs for a full-scale
            // step), not a pacing limit — the timer is exact at any rate
            // and small steps settle faster. The instrument's law (the
            // R282q precedent: accept and NAME, never refuse and hide):
            // the plan proceeds, and the verdict carries the honest slew
            // warning with its own numbers. The Compute report keeps its
            // [!] warning line verbatim.
            double dcOffset;
            int dacBits, clipped, codeMin, codeMax;
            CalTable activeCal = Enf.OcsFFT.App.Services.BoardSession.ActiveCalibration;
            ushort[] codes = EncodeForPin(loop, vref,
                out dcOffset, out dacBits, out clipped, out codeMin, out codeMax,
                activeCal, channelB ? 1 : 0);
            // R282ah: the pin's own volts + the ZOH number ride the verdict
            // (his >21 kHz attenuation bench needs BOTH on the line: the
            // pin volts are what the scope must read, the ZOH is what the
            // staircase itself costs — the rest is the analog chain)
            string pinVolts = BuildPinVoltsNote(codeMin, codeMax, vref);
            double zohGain = DacClock.ZohGain(plan.Fout, plan.Fs);
            ch.PinVoltsNote = pinVolts;
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.ScopeTapHub.LiveBoard
                ?? Enf.OcsFFT.App.Services.BoardSession.Device;
            if (board == null)
            {
                var appRef = Application.Current as App;
                if (appRef != null && appRef.Config != null && !string.IsNullOrWhiteSpace(appRef.Config.EnfBoard.Port))
                {
                    try { board = Enf.OcsFFT.App.Services.BoardSession.EnsureOpen(appRef.Config.EnfBoard); }
                    catch (Exception) { board = null; }
                }
            }
            if (board == null)
            {
                BoardOutText.Text = "Board: NO live board — start a board run on the scope first"
                    + " (the one-session law: the editor never opens its own device; the scope owns the board).";
                return;
            }
            int hwChannel = channelB ? 1 : 0;
            if (!SignalLabDacPlanner.IsHardwareChannelSupported(board.Capabilities, hwChannel))
            {
                BoardOutText.Text = "Board: DAC " + label + " (" + (channelB ? "PA5" : "PA4")
                    + ") unavailable — connected board exposes "
                    + SignalLabDacPlanner.SupportedDacChannels(board.Capabilities) + " hardware DAC channel(s).";
                return;
            }
            // WPF controls belong to the dispatcher. Snapshot the buffer
            // checkbox before dispatch: reading it in the worker throws a
            // cross-thread exception BEFORE SET_DAC is ever put on the wire.
            byte bufferMode = DacBufferMode();
            _dacUploadBusy = true;
            SetDacButtonsEnabled(false);
            BoardOutText.Text = "Board: uploading channel " + label + " — "
                + codes.Length.ToString("N0", CultureInfo.InvariantCulture) + " codes ("
                + (codes.Length + Enf.OcsFFT.Transport.EnfDacWave.CodesPerChunk - 1)
                    / Enf.OcsFFT.Transport.EnfDacWave.CodesPerChunk + " frames)…";
            string pinNote = "PSC=" + plan.Psc + " ARR=" + plan.Arr
                + " → fs " + EngineeringFormat.Format(plan.Fs, "Hz")
                + ", f " + plan.Fout.ToString("0.########", CultureInfo.InvariantCulture) + " Hz "
                + (plan.Path == "exact" ? "EXACT"
                    : "(" + plan.ErrorHz.ToString("+0.######;-0.######", CultureInfo.InvariantCulture)
                        + " Hz, " + plan.ErrorPpm.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + " ppm)");
            // R282ak: the SEND's audit line (the pin's whole program)
            Log.Info("ARB send ch=" + label
                + " N=" + codes.Length.ToString(CultureInfo.InvariantCulture)
                + " PSC=" + plan.Psc.ToString(CultureInfo.InvariantCulture)
                + " ARR=" + plan.Arr.ToString(CultureInfo.InvariantCulture)
                + " fs=" + plan.Fs.ToString("0.########", CultureInfo.InvariantCulture)
                + " f=" + plan.Fout.ToString("0.########", CultureInfo.InvariantCulture)
                + (plan.Path == "exact" ? " EXACT"
                    : " " + plan.ErrorPpm.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + "ppm")
                + " Vref=" + vref.ToString("0.###", CultureInfo.InvariantCulture)
                + " bits=" + dacBits.ToString(CultureInfo.InvariantCulture)
                + " codes=" + codeMin.ToString(CultureInfo.InvariantCulture)
                + ".." + codeMax.ToString(CultureInfo.InvariantCulture)
                + " dc=" + dcOffset.ToString("+0.###;-0.###", CultureInfo.InvariantCulture)
                + " clipped=" + clipped.ToString(CultureInfo.InvariantCulture)
                + " · out: " + OutputLawNote(ch)
                + " · " + pinVolts);
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string verdict;
                try
                {
                    // R700b: the buffer state rides the CONFIG frame of this
                    // very upload. A separate call first was fatal on an older
                    // flash: SET_DAC with no N/PSC/ARR is refused there, and the
                    // upload never happened (his "the DAC stopped reacting").
                    Enf.OcsFFT.Transport.EnfDacEcho echo = board.SetDacWaveform(
                        channelB ? 1 : 0, codes, plan.Psc, plan.Arr, target,
                        bufferMode);
                    verdict = "Board ACK: DAC " + label + (channelB ? " (PA5)" : " (PA4)")
                        + " RUNNING per firmware (pin voltage NOT measured) — echo: N=" + echo.Points
                        + " PSC=" + echo.Psc + " ARR=" + echo.Arr
                        + " stored " + echo.Received + "/" + echo.Points
                        + " · " + pinNote
                        + " · DC " + dcOffset.ToString("+0.###;-0.###", CultureInfo.InvariantCulture)
                        + " V" + (dacBits < 12
                            ? " · " + dacBits.ToString(CultureInfo.InvariantCulture) + "b"
                            : "")
                        + " · K=" + fr.Cycles.ToString(CultureInfo.InvariantCulture) + "/loop"
                        + " · codes " + codeMin.ToString(CultureInfo.InvariantCulture)
                        + ".." + codeMax.ToString(CultureInfo.InvariantCulture)
                        + " (" + ((codeMax - codeMin) * 100.0 / ((1 << dacBits) - 1.0)).ToString("0", CultureInfo.InvariantCulture)
                        + "% FS, 12-bit wire, Vref " + vref.ToString("0.###", CultureInfo.InvariantCulture) + " V)"
                        + " · " + pinVolts
                        + " · ZOH ×" + zohGain.ToString("0.####", CultureInfo.InvariantCulture)
                        + (clipped > 0
                            ? " — [!] " + clipped.ToString("N0", CultureInfo.InvariantCulture)
                                + " samples CLIPPED (the pin saturates at 0/Vref — lower the scale/offset)"
                            : " — nothing clipped")
                        + " · " + (bufferMode == 0
                            ? "buffer OFF (MODE=010, R_DAC ~13k)"
                            : "buffer ON (MODE=000)")
                        + (plan.RateAboveSpec
                            ? " — [!] fs " + EngineeringFormat.Format(plan.Fs, "Hz")
                                + (bufferMode == 0
                                    ? " above 1 Msps on the unbuffered path: use a high-Z load"
                                    : " is above the DAC's 1 Msps buffered spec — untick \"DAC output buffer ON\" for the unbuffered path")
                            : "");
                }
                catch (Exception ex)
                {
                    verdict = "Board: DAC " + label + " REFUSED — " + ex.Message
                        + (ex.Message.IndexOf("bad command", StringComparison.OrdinalIgnoreCase) >= 0
                            ? " → the flash predates R282m (reflash the board)."
                            : "")
                        // Preflight refusal may preserve the old program;
                        // config/data-stage refusal may have stopped it.
                        // Never infer the pin's state from this exception.
                        + " — output state unknown; check board log and PA4/PA5.";
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    Log.Info("ARB dac ch=" + label + " " + verdict);
                    BoardOutText.Text = verdict;
                    if (verdict.IndexOf("RUNNING", StringComparison.Ordinal) >= 0)
                    {
                        ch.PinNote = pinNote;
                        // R282s (his «یه هشداری داده بشه ... که الان ورودی
                        // جدید اومده»): the pin changed — the scope says so
                        // on its hint line, once per upload (the FFT and the
                        // meters see the new tone immediately; the human is
                        // TOLD, and the rolling trace honestly follows from
                        // the right edge).
                        Enf.OcsFFT.App.Services.ScopeTapHub.ReportAwgLive(
                            channelB ? 1 : 0, plan.Fout, plan.Path == "exact");
                    }
                    _dacUploadBusy = false;
                    SetDacButtonsEnabled(true);
                    RenderAll();
                    if (_xyPairStage != 0)
                    {
                        if (verdict.IndexOf("RUNNING", StringComparison.Ordinal) < 0)
                            _xyPairStage = 0; // never sync a half-programmed pair
                        else if (_xyPairStage == 1 && !channelB)
                        {
                            if (!XyUploadStillMatches())
                            {
                                _xyPairStage = 0;
                                BoardOutText.Text = "XY geometry/output changed during A upload; B/sync cancelled. A may run: STOP A explicitly and rebuild.";
                            }
                            else
                            {
                                _xyPairStage = 2;
                                SendToBoard(true);
                                if (!_dacUploadBusy) _xyPairStage = 0;
                            }
                        }
                        else if (_xyPairStage == 2 && channelB)
                        {
                            _xyPairStage = 0;
                            if (XyUploadStillMatches()) OnSyncDac(this, new RoutedEventArgs());
                            else BoardOutText.Text = "XY pair changed during B upload; no sync. STOP A/B explicitly and rebuild.";
                        }
                    }
                }));
            });
        }

        // R118 (his dual-DAC bench): the phase-sync. Each Send started
        // its own timer at its own instant, so A/B sat at whatever phase
        // the two clicks left. Sync resets both tables, then starts their
        // timers back-to-back, not with one hardware-simultaneous trigger.
        // The mask reports which channels restarted, not measured phase.
        private void OnSyncDac(object sender, RoutedEventArgs e)
        {
            string held = Workbench.Current.DisabledReason(WorkbenchInstruments.ArbEditor);
            if (held != null)
            {
                BoardOutText.Text = "\u26a0 DAC / Arbitrary Generator held down: " + held
                    + " — untick Max performance in the Logic Analyzer to re-enable DAC output.";
                return;
            }
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.ScopeTapHub.LiveBoard;
            if (board == null)
            {
                BoardOutText.Text = "Board: NO live board — start a board run on the scope first.";
                return;
            }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string verdict;
                try
                {
                    int mask = board.SetDacSync();
                    if (mask == 3)
                    {
                        verdict = "Board: A + B tables restarted from sample 0; timers enabled back-to-back, "
                            + "not hardware-simultaneously. Physical phase and residual skew are not measured; "
                            + "different frequencies continue at their own periods.";
                    }
                    else if (mask == 1)
                    {
                        verdict = "Board: only A is playing — restarted from sample 0 (B is stopped; sync never starts a channel).";
                    }
                    else if (mask == 2)
                    {
                        verdict = "Board: only B is playing — restarted from sample 0 (A is stopped; sync never starts a channel).";
                    }
                    else
                    {
                        verdict = "Board: nothing was playing — sync did nothing (send A and/or B first).";
                    }
                }
                catch (Exception ex)
                {
                    verdict = "Board: sync refused — " + ex.Message
                        + " (an older firmware lacks the SYNC verb — reflash the R118 firmware).";
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    Log.Info("ARB dac sync: " + verdict);
                    BoardOutText.Text = verdict;
                }));
            });
        }

        private void StopBoardDac(bool channelB)
        {
            string label = channelB ? "B" : "A";
            Enf.OcsFFT.Transport.EnfDevice board = Enf.OcsFFT.App.Services.ScopeTapHub.LiveBoard;
            if (board == null)
            {
                BoardOutText.Text = "Board: NO live board — start a board run on the scope first.";
                return;
            }
            // the stop is a wire roundtrip too (timeouts live here) — never
            // on the UI thread (the freeze law)
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string verdict;
                try
                {
                    board.SetDacStop(channelB ? 1 : 0);
                    verdict = "Board ACK: DAC " + label + (channelB ? " (PA5)" : " (PA4)")
                        + " STOP accepted (pin voltage not measured; older firmware may leave boot tones playing).";
                }
                catch (Exception ex)
                {
                    verdict = "Board: stopping DAC " + label + " refused — " + ex.Message;
                }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    Log.Info("ARB dac ch=" + label + " " + verdict);
                    BoardOutText.Text = verdict;
                }));
            });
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

        private void ApplyCursors(ChannelState ch)
        {
            if (CursorsToggle == null || ScopeChart == null) return;
            double[] eff = Effective(ch);
            bool allowView = _view == ViewMode.ChA || _view == ViewMode.ChB || _view == ViewMode.Overlay;
            bool on = allowView && CursorsToggle.IsChecked == true && eff != null && eff.Length >= 2 && ch.Fs > 0;
            if (!on)
            {
                ScopeChart.SetCursors(false, false, 0, 0, 0, 0);
                return;
            }
            double duration = (eff.Length - 1) / ch.Fs;
            if (!ch.CursorsPlaced)
            {
                int s1, s2;
                // R719 (F-59): the bool was DISCARDED. When no period could
                // be measured the engine returns the honest fallback (0, n-1)
                // with found=false, and this code stamped CursorsPlaced=true
                // and printed fs/(n-1) in the same format as a real
                // measurement -- a number the editor never measured. The
                // fallback still places the cursors (the span is useful); the
                // readout is what must know the difference.
                bool periodFound = ArbTableOps.AutoTimeCursors(eff, out s1, out s2);
                double min = eff[0], max = eff[0];
                for (int i = 1; i < eff.Length; i++)
                {
                    if (eff[i] < min) min = eff[i];
                    if (eff[i] > max) max = eff[i];
                }
                ch.CursorTimeA = s1 / ch.Fs;
                // The engine may return s2 == n (one whole table on, the true
                // loop for a single-cycle table). Pin the VISIBLE cursor to
                // the last real sample -- clamping it here is what keeps the
                // drawn cursor on screen -- and carry the measured span
                // separately so the readout still reports n, not n-1.
                ch.CursorMeasuredSpan = periodFound ? Math.Abs(s2 - s1) : 0;
                if (s2 > eff.Length - 1) s2 = eff.Length - 1;
                ch.CursorTimeB = s2 / ch.Fs;
                ch.CursorVoltC = max;
                ch.CursorVoltD = min;
                ch.CursorsPlaced = true;
                // The engine's found==false is the honest "no period
                // measured"; the cursors still bracket the table, but the
                // readout must not present fs/(n-1) as a measurement. The
                // flag rides the same field the hand-placed path uses.
                ch.CursorMeasured = periodFound;
            }
            if (ch.CursorTimeA < 0) ch.CursorTimeA = 0;
            if (ch.CursorTimeB < 0) ch.CursorTimeB = 0;
            if (ch.CursorTimeA > duration) ch.CursorTimeA = duration;
            if (ch.CursorTimeB > duration) ch.CursorTimeB = duration;
            ScopeChart.SetCursors(true, true, ch.CursorTimeA, ch.CursorTimeB, ch.CursorVoltC, ch.CursorVoltD);
        }

        private void OnChartCursorMoved()
        {
            if (CursorsToggle == null || CursorsToggle.IsChecked != true || ScopeChart == null) return;
            ChannelState ch = (_view == ViewMode.ChB) ? _chB : (_view == ViewMode.ChA ? _chA : Active);
            double a, b, c, d;
            ScopeChart.GetCursorPositions(out a, out b, out c, out d);
            ch.CursorTimeA = a;
            ch.CursorTimeB = b;
            ch.CursorMeasured = true;   // R719 (F-59): a hand-placed pair is measured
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
            // R719 build fix: ViewMode.Sum is a dead name — the enum's sum view
            // has been MathResult since the enum was written, and OnViewSum
            // already selects it. This lone reference survived the rename.
            bool showA = _view == ViewMode.ChA || _view == ViewMode.MathResult || (_view == ViewMode.Overlay && !_editingB);
            bool showB = _view == ViewMode.ChB || (_view == ViewMode.Overlay && _editingB);
            string a = showA ? DescribeCursors("A", _chA) : "";
            string b = showB ? DescribeCursors("B", _chB) : "";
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
            // R719 (F-59): prefer the span the ENGINE measured over the one
            // re-derived from the two drawn cursors. For a one-cycle table the
            // engine reports n samples while the cursor is pinned to n-1 to
            // stay on screen; measuring the drawing would report fs/(n-1),
            // the 1.6 %-at-64-points error the report measured (at 1024
            // points 46.9208 Hz where the table's true loop is 46.875).
            // A hand-placed pair has no engine span, so it falls through to
            // the drawn positions -- which is exactly right for a human.
            int span = ch.CursorMeasured && ch.CursorMeasuredSpan > 0
                ? ch.CursorMeasuredSpan
                : Math.Abs(s2 - s1);
            double dt = span / ch.Fs;
            // R227: the measured fs/Δsmp is the PIN frequency only on the
            // loop grid (the span divides the table); otherwise the looping
            // pin plays the nearest grid point — the readout says so. Real
            // metrology, not a display number.
            string f = "—";
            // R719 (F-59): with no measured period the span is the table's
            // own length (n-1 samples), and fs/(n-1) is NOT the loop
            // frequency -- it is the frequency the table would run at if n-1
            // samples were one cycle. Printing it in the measured format was
            // the report's 1.6 %-at-64-points error. Say what it is.
            if (span > 0 && !ch.CursorMeasured)
            {
                f = "— (no period measured; span is the table's "
                    + (n - 1).ToString(CultureInfo.InvariantCulture) + "-sample fallback)";
            }
            else if (span > 0)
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
            double[] copied = (double[])from.Table.Clone();
            ArbEditStack targetUndo = to == _chA ? _undoA : _undoB;
            targetUndo.Clear(); // copy replaces table AND settings; do not restore an unrelated old table
            to.Table = copied;
            to.Fs = from.Fs;
            to.SourceNote = from.SourceNote + " (copied " + label + ")";
            to.PointsText = from.PointsText;
            to.ExpressionText = from.ExpressionText;
            to.LengthText = from.LengthText;
            to.ScaleText = from.ScaleText;
            to.OffsetText = from.OffsetText;
            to.Invert = from.Invert;
            UpdateOpButtons();
            RenderAll();
            HintText.Text = "Copied " + label + " (" + to.Table.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " samples + the channel settings); target undo/redo history cleared.";
        }

        private void OnSwapChannels(object sender, RoutedEventArgs e)
        {
            if ((_chA.Table == null || _chA.Table.Length == 0)
                && (_chB.Table == null || _chB.Table.Length == 0))
            {
                HintText.Text = "Nothing to swap — build a channel first.";
                return;
            }
            _undoA.Clear(); _undoB.Clear(); // swap replaces both channel states
            var t = _chA.Table; _chA.Table = _chB.Table; _chB.Table = t;
            double fs = _chA.Fs; _chA.Fs = _chB.Fs; _chB.Fs = fs;
            string s = _chA.SourceNote; _chA.SourceNote = _chB.SourceNote; _chB.SourceNote = s;
            s = _chA.PointsText; _chA.PointsText = _chB.PointsText; _chB.PointsText = s;
            s = _chA.ExpressionText; _chA.ExpressionText = _chB.ExpressionText; _chB.ExpressionText = s;
            s = _chA.LengthText; _chA.LengthText = _chB.LengthText; _chB.LengthText = s;
            s = _chA.ScaleText; _chA.ScaleText = _chB.ScaleText; _chB.ScaleText = s;
            bool rf = _chA.RangeFit; _chA.RangeFit = _chB.RangeFit; _chB.RangeFit = rf;
            s = _chA.RangeMinText; _chA.RangeMinText = _chB.RangeMinText; _chB.RangeMinText = s;
            s = _chA.RangeMaxText; _chA.RangeMaxText = _chB.RangeMaxText; _chB.RangeMaxText = s;
            double ct = _chA.CursorTimeA; _chA.CursorTimeA = _chB.CursorTimeA; _chB.CursorTimeA = ct;
            ct = _chA.CursorTimeB; _chA.CursorTimeB = _chB.CursorTimeB; _chB.CursorTimeB = ct;
            s = _chA.OffsetText; _chA.OffsetText = _chB.OffsetText; _chB.OffsetText = s;
            bool inv = _chA.Invert; _chA.Invert = _chB.Invert; _chB.Invert = inv;
            SetEditingChannel(_editingB);   // reload the fields (same side, new content)
            RenderAll();
            HintText.Text = "Swapped A and B; both undo/redo histories cleared.";
        }

        // ==================================================================
        // Views: CH A / CH B / A&B Overlay / Math Result / XY
        // ==================================================================
        private void SetView(ViewMode mode)
        {
            _view = mode;
            PaintSegment(ViewChAButton, mode == ViewMode.ChA);
            PaintSegment(ViewChBButton, mode == ViewMode.ChB);
            PaintSegment(ViewOverlayButton, mode == ViewMode.Overlay);
            PaintSegment(ViewSumButton, mode == ViewMode.MathResult);
            PaintSegment(ViewXyButton, mode == ViewMode.Xy);
            if (_drawMode) ApplyDrawMode();
            RenderAll();
        }

        private void OnViewChA(object sender, RoutedEventArgs e)
        {
            SetEditingChannel(false);
            SetView(ViewMode.ChA);
        }

        private void OnViewChB(object sender, RoutedEventArgs e)
        {
            SetEditingChannel(true);
            SetView(ViewMode.ChB);
        }

        private void OnViewOverlay(object sender, RoutedEventArgs e) { SetView(ViewMode.Overlay); }
        private void OnViewSum(object sender, RoutedEventArgs e) { SetView(ViewMode.MathResult); }
        private void OnViewXy(object sender, RoutedEventArgs e) { SetView(ViewMode.Xy); }
        private void OnNativeRawTablePreviewClicked(object sender, RoutedEventArgs e)
        {
            OnNativeRawTablePreview(sender, e);
        }

        private void OnZoomFit(object sender, RoutedEventArgs e) { if (ScopeChart != null) ScopeChart.ZoomExtents(); }
        private void OnZoomIn(object sender, RoutedEventArgs e) { if (ScopeChart != null) ScopeChart.ZoomIn(); }
        private void OnZoomOut(object sender, RoutedEventArgs e) { if (ScopeChart != null) ScopeChart.ZoomOut(); }

        private void OnChartVdivChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ScopeChart == null) return;
            ApplyRungs();
        }

        private void OnChartSdivChanged(object sender, SelectionChangedEventArgs e)
        {
            if (ScopeChart == null) return;
            ApplyRungs();
        }

        private void ApplyRungs()
        {
            if (ScopeChart == null || ChartVdivCombo == null || ChartSdivCombo == null) return;
            if (_view == ViewMode.Xy)
            {
                ScopeChart.SetAxisAutoRange(true, true);
                return;
            }
            bool autoX = ChartSdivCombo.SelectedIndex <= 0;
            bool autoY = ChartVdivCombo.SelectedIndex <= 0;
            ScopeChart.SetAxisAutoRange(autoX, autoY);
            if (!autoY)
            {
                double vdiv = VdivLadder[ChartVdivCombo.SelectedIndex - 1];
                ScopeChart.SetYRange(-4.0 * vdiv, 4.0 * vdiv);
            }
            if (!autoX)
            {
                double window = 10.0 * SdivLadder[ChartSdivCombo.SelectedIndex - 1];
                ScopeChart.SetXRange(0, window);
            }
        }

        // ==================================================================
        // Render (unified NativeScopeChart WYSIWYG)
        // ==================================================================
        private void UpdateCachedSpan(ChannelState ch)
        {
            if (ch.Table != null && ch.Table.Length > 0)
            {
                double tmin = double.PositiveInfinity, tmax = double.NegativeInfinity;
                for (int i = 0; i < ch.Table.Length; i++)
                {
                    if (ch.Table[i] < tmin) tmin = ch.Table[i];
                    if (ch.Table[i] > tmax) tmax = ch.Table[i];
                }
                ch.TableMin = tmin;
                ch.TableMax = tmax;
                ch.TableSpanKnown = tmax > tmin;
            }
        }

        private string FormatChannelReadout(ChannelState ch, string label, double[] effective)
        {
            int maxAt = 0, minAt = 0;
            double min = double.PositiveInfinity, max = double.NegativeInfinity, sumSquares = 0;
            for (int i = 0; i < effective.Length; i++)
            {
                double v = effective[i];
                if (v < min) { min = v; minAt = i; }
                if (v > max) { max = v; maxAt = i; }
                sumSquares += v * v;
            }
            double rms = Math.Sqrt(sumSquares / effective.Length);
            double peak = Math.Max(Math.Abs(min), Math.Abs(max));
            double seamRho = LoopSeam.SeamRatio(effective);
            return label + ": " + effective.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " smp · fs " + EngineeringFormat.Format(ch.Fs, "Hz")
                + " · loop " + EngineeringFormat.Format(effective.Length / ch.Fs, "s")
                + " (f " + EngineeringFormat.Format(ch.Fs / effective.Length, "Hz") + ")"
                + (string.IsNullOrEmpty(ch.PinNote) ? "" : " · PIN: " + ch.PinNote)
                + (string.IsNullOrEmpty(ch.PinVoltsNote) ? "" : " · " + ch.PinVoltsNote)
                + " · " + EngineeringFormat.Format(max - min, "Vpp")
                + " · out: " + OutputLawNote(ch)
                + " · RMS " + EngineeringFormat.Format(rms, "V")
                // R719 (F-62): dBm from the TRUE rms into the load, not from
                // the peak through the sine law. `DbmInto(peak)` answers "the
                // power of a SINE with this peak"; printed unqualified it was
                // 3.01 dB low on a square and 6.02 dB low on a 25 % pulse.
                + " · " + (10.0 * Math.Log10(rms * rms / 50.0 / 0.001)).ToString("0.##", CultureInfo.InvariantCulture) + " dBm@50Ω (rms)"
                + (ch.Invert ? " · inverted" : "")
                + " · seam ρ=" + FormatRho(seamRho) + (LoopSeam.IsSeamless(effective) ? " ✓" : " ✗");
        }

        private void SetBadge(string text, byte r, byte g, byte b)
        {
            if (ViewBadgeText != null) ViewBadgeText.Text = text;
            if (ViewBadgeBorder != null)
            {
                ViewBadgeBorder.Background = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(r, g, b));
            }
        }

        private void RenderAll()
        {
            if (ScopeChart == null) return;
            UpdateCachedSpan(_chA);
            UpdateCachedSpan(_chB);
            ScopeChart.ClearAll();
            ScopeChart.ClearHorizontalGuides();

            if (_view == ViewMode.ChA)
            {
                SetBadge("AO1 · A", 0xF0, 0x8C, 0x1E);
                RenderSingleChannelView(_chA, "A", 0xF0, 0x8C, 0x1E);
            }
            else if (_view == ViewMode.ChB)
            {
                SetBadge("AO2 · B", 0x39, 0xB7, 0xD8);
                RenderSingleChannelView(_chB, "B", 0x39, 0xB7, 0xD8);
            }
            else if (_view == ViewMode.Overlay)
            {
                SetBadge("AO1 + AO2 · OVERLAY", 0x7A, 0xC6, 0xF0);
                RenderOverlayView();
            }
            else if (_view == ViewMode.MathResult)
            {
                SetBadge("MATH (A op B)", 0x5F, 0xBF, 0x6E);
                RenderMathView();
            }
            else
            {
                SetBadge("A (X) vs B (Y) · XY", 0xB4, 0x8C, 0xE0);
                RenderXyView();
            }

            UpdateSeamText();
            ApplyCursors(_view == ViewMode.ChB ? _chB : (_view == ViewMode.ChA ? _chA : Active));
            UpdateCursorReadout();
        }

        private void RenderSingleChannelView(ChannelState ch, string label, byte r, byte g, byte b)
        {
            ScopeChart.SetAxisStyle("Time (s)", "Voltage (V)", Enf.OcsFFT.Charting.Views.AxisTickStyle.Si, Enf.OcsFFT.Charting.Views.AxisTickStyle.Si);
            double[] effective = Effective(ch);
            if (effective == null)
            {
                ChartReadoutText.Text = label + ": no table yet";
                ViewNoteText.Text = "";
                return;
            }
            ScopeChart.SetLineStroke(0, r, g, b, 1.8, null);
            ScopeChart.SetLineData(0, effective, ch.Fs, _profile.ScopeMaxPointsPerRender);
            ScopeChart.SetLineVisible(0, true);
            int ghostLen = Math.Min(64, Math.Max(4, effective.Length / 8));
            if (effective.Length >= 16)
            {
                var ghost = new double[ghostLen];
                Array.Copy(effective, ghost, ghostLen);
                ScopeChart.SetLineStroke(1, 0x6E, 0x76, 0x8C, 1.1, new double[] { 2, 3 });
                ScopeChart.SetLineData(1, ghost, ch.Fs,
                    effective.Length / ch.Fs, _profile.ScopeMaxPointsPerRender);
                ScopeChart.SetLineVisible(1, true);
            }
            else
            {
                ScopeChart.SetLineVisible(1, false);
            }
            ApplyRungs();

            int maxAt = 0, minAt = 0;
            double min = double.PositiveInfinity, max = double.NegativeInfinity;
            for (int i = 0; i < effective.Length; i++)
            {
                if (effective[i] < min) { min = effective[i]; minAt = i; }
                if (effective[i] > max) { max = effective[i]; maxAt = i; }
            }
            if (_markPeaks)
            {
                ScopeChart.SetPointMarkers(
                    new double[] { maxAt / ch.Fs, minAt / ch.Fs },
                    new string[]
                    {
                        "max " + EngineeringFormat.Format(max, "V") + " @ " + EngineeringFormat.Format(maxAt / ch.Fs, "s"),
                        "min " + EngineeringFormat.Format(min, "V") + " @ " + EngineeringFormat.Format(minAt / ch.Fs, "s")
                    });
            }
            if (_seamGuides && effective.Length >= 2)
            {
                double mid = 0.5 * (min + max);
                ScopeChart.SetHorizontalGuides(
                    new double[] { mid, effective[0], effective[effective.Length - 1] },
                    new string[]
                    {
                        "mid " + EngineeringFormat.Format(mid, "V"),
                        "start " + EngineeringFormat.Format(effective[0], "V"),
                        "end " + EngineeringFormat.Format(effective[effective.Length - 1], "V")
                    },
                    new bool[] { true, true, false });
            }
            ChartReadoutText.Text = FormatChannelReadout(ch, label, effective);
            ViewNoteText.Text = "";
        }

        private void RenderOverlayView()
        {
            ScopeChart.SetAxisStyle("Time (s)", "Voltage (V)", Enf.OcsFFT.Charting.Views.AxisTickStyle.Si, Enf.OcsFFT.Charting.Views.AxisTickStyle.Si);
            double[] a = Effective(_chA);
            double[] b = Effective(_chB);
            if (a == null && b == null)
            {
                ChartReadoutText.Text = "A & B Overlay: build A and/or B first.";
                return;
            }
            if (a != null)
            {
                ScopeChart.SetLineStroke(0, 0xF0, 0x8C, 0x1E, 1.8, null);
                ScopeChart.SetLineData(0, a, _chA.Fs, _profile.ScopeMaxPointsPerRender);
                ScopeChart.SetLineVisible(0, true);
            }
            else ScopeChart.SetLineVisible(0, false);

            if (b != null)
            {
                ScopeChart.SetLineStroke(1, 0x39, 0xB7, 0xD8, 1.6, null);
                ScopeChart.SetLineData(1, b, _chB.Fs, _profile.ScopeMaxPointsPerRender);
                ScopeChart.SetLineVisible(1, true);
            }
            else ScopeChart.SetLineVisible(1, false);

            ApplyRungs();
            ChartReadoutText.Text = (a != null ? "A: " + a.Length + " smp @ " + EngineeringFormat.Format(_chA.Fs, "Hz") : "A: —")
                + "   |   "
                + (b != null ? "B: " + b.Length + " smp @ " + EngineeringFormat.Format(_chB.Fs, "Hz") : "B: —");
            ViewNoteText.Text = "Orange = A · Cyan = B";
        }

        private void RenderMathView()
        {
            ScopeChart.SetAxisStyle("Time (s)", "Voltage (V)", Enf.OcsFFT.Charting.Views.AxisTickStyle.Si, Enf.OcsFFT.Charting.Views.AxisTickStyle.Si);
            double[] a = Effective(_chA);
            double[] b = Effective(_chB);
            if (a == null || b == null)
            {
                ChartReadoutText.Text = "Math (A op B): both channels need tables.";
                ViewNoteText.Text = "";
                return;
            }
            try
            {
                char op = MathOpCombo != null && MathOpCombo.SelectedIndex == 1 ? '-'
                    : (MathOpCombo != null && MathOpCombo.SelectedIndex == 2 ? '*' : '+');
                string opName = op == '+' ? "A + B" : (op == '-' ? "A − B" : "A × B");
                bool truncated;
                long lcm;
                double[] combined = ArbTableOps.CombineLoop(a, _chA.Fs, b, _chB.Fs, op, SumCapSamples,
                    out truncated, out lcm);
                ScopeChart.SetLineStroke(0, 0x5F, 0xBF, 0x6E, 1.8, null);
                ScopeChart.SetLineData(0, combined, _chA.Fs, _profile.ScopeMaxPointsPerRender);
                ScopeChart.SetLineVisible(0, true);
                ScopeChart.SetLineVisible(1, false);
                ApplyRungs();
                ChartReadoutText.Text = opName + ": period LCM(" + a.Length + ", " + b.Length + ") = "
                    + lcm.ToString("N0", CultureInfo.InvariantCulture) + " samples ("
                    + EngineeringFormat.Format(lcm / _chA.Fs, "s") + " — the true beat)"
                    + (truncated ? " · window capped at " + SumCapSamples.ToString("N0", CultureInfo.InvariantCulture) : "")
                    + (a.Length != b.Length ? " · lengths differ — beat is real" : "");
                ViewNoteText.Text = "";
            }
            catch (Exception ex)
            {
                ScopeChart.ClearAll();
                ChartReadoutText.Text = "Math view: " + ex.Message;
            }
        }

        private void RenderXyView()
        {
            ScopeChart.SetAxisStyle("AO1 · A (V)", "AO2 · B (V)", Enf.OcsFFT.Charting.Views.AxisTickStyle.Si, Enf.OcsFFT.Charting.Views.AxisTickStyle.Si);
            double[] a = Effective(_chA);
            double[] b = Effective(_chB);
            if (a == null || b == null)
            {
                ChartReadoutText.Text = "XY: both channels need tables.";
                ViewNoteText.Text = "";
                return;
            }
            // R719 (F-80): XyPairs pairs sample k with sample k, which is
            // only a physical Lissajous when both channels share ONE clock
            // (the hardware clocks both DACs from one sample clock, and
            // ArbTableOps.CombineLoop already REFUSES two rates for exactly
            // this reason). Equal-length tables at 48 k and 96 k used to be
            // drawn with no note at all. The view now says so on the chart,
            // not just in the readout, and names the alignment it used.
            bool ratesDiffer = Math.Abs(_chA.Fs - _chB.Fs) > 1e-9 * Math.Max(Math.Abs(_chA.Fs), Math.Abs(_chB.Fs));
            if (ratesDiffer)
            {
                ScopeChart.ClearAll();
                ChartReadoutText.Text = "XY: the two channels run at DIFFERENT sample rates (A @ "
                    + _chA.Fs.ToString("0.###", CultureInfo.InvariantCulture) + " S/s, B @ "
                    + _chB.Fs.ToString("0.###", CultureInfo.InvariantCulture)
                    + " S/s). Index k is a different instant in each, so a Lissajous here"
                    + " would show a phase relationship no pair of DACs can produce."
                    + " Set both channels to one rate (the SUM requires this too), or"
                    + " resample one table.";
                ViewNoteText.Text = "XY refused: two clocks, one trace.";
                return;
            }
            double[] xs, ys;
            ArbTableOps.XyPairs(a, b, out xs, out ys);
            ScopeChart.SetAxisAutoRange(true, true);
            ScopeChart.SetLineStroke(0, 0xB4, 0x8C, 0xE0, 1.7, null);
            ScopeChart.SetParametricData(0, xs, ys);
            ScopeChart.SetLineVisible(0, true);
            ScopeChart.SetLineVisible(1, false);
            ChartReadoutText.Text = "XY: " + xs.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " points (A=" + a.Length + ", B=" + b.Length + ")"
                + (HasIntactXyArtPair()
                    ? " · PREVIEW figure " + EngineeringFormat.Format(_xyArtTurns * _chA.Fs / a.Length, "Hz")
                        + " (" + _xyArtTurns + " turns/table; board frequency is f* in XY Studio)"
                    : a.Length != b.Length
                        ? " · lengths differ — real trace drifts; resample to stabilize"
                        : " · no paired-shape frequency metadata");
            ViewNoteText.Text = "";
        }

        // ==================================================================
        // Hand-off (A alone, or the PAIR) <-> Signal Lab bidirectional bridge
        // ==================================================================
        // R719 (F-28, the mirror of the Signal Lab's own acquisition): the
        // lab is owned by THIS window, not discovered by enumerating every
        // window in the application — enumeration hands back a lab created
        // by the first caller, with that caller's Owner and profile.
        private SignalLabWindow _signalLab;

        private SignalLabWindow AcquireSignalLabWindow()
        {
            if (_signalLab == null || !_signalLab.IsLoaded)
            {
                SignalLabWindow created = new SignalLabWindow(_profile) { Owner = this.Owner ?? this };
                created.Closed += delegate { if (ReferenceEquals(_signalLab, created)) _signalLab = null; };
                _signalLab = created;
            }
            else
            {
                _signalLab.Owner = this.Owner ?? this;
            }
            return _signalLab;
        }

        public void LoadExternalWave(double[] samples, double sampleRateHz, string sourceNote)
        {
            if (samples == null || samples.Length == 0) throw new ArgumentException("External waveform needs at least one sample.");
            if (double.IsNaN(sampleRateHz) || double.IsInfinity(sampleRateHz) || sampleRateHz <= 0) throw new ArgumentOutOfRangeException(nameof(sampleRateHz));
            if (_chA.Table != null && _chA.Table.Length > 0) _undoA.Push(_chA.Table, "load Signal Lab wave", _chA.Fs, _chA.SourceNote);
            _chA.Table = (double[])samples.Clone();
            _chA.Fs = sampleRateHz;
            _chA.LengthText = samples.Length.ToString(CultureInfo.InvariantCulture);
            _chA.PointsText = "";
            _chA.ScaleText = "1";
            _chA.OffsetText = "0";
            _chA.Invert = false;
            _chA.RangeFit = false;
            _chA.SourceNote = string.IsNullOrWhiteSpace(sourceNote) ? "Signal Lab" : sourceNote.Trim();
            // R719 (F-06): the rate box IS the editor's time base. Every
            // import here sets _chA.Fs but the old code left the box
            // showing the previous rate, so the next Build re-timed the
            // table the user had just been handed — silently. The sibling
            // LoadExternalDualWaveform already wrote it (line ~427).
            if (SampleRateBox != null)
                SampleRateBox.Text = sampleRateHz.ToString("0.###", CultureInfo.InvariantCulture);
            if (ChartVdivCombo != null) ChartVdivCombo.SelectedIndex = 0;
            if (ChartSdivCombo != null) ChartSdivCombo.SelectedIndex = 0;
            SetEditingChannel(false);
            UpdateOpButtons();
            RenderAll();
            if (HintText != null)
            {
                HintText.Text = "Loaded " + samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples from " + _chA.SourceNote + " into Channel A @ "
                    + sampleRateHz.ToString("0.###", CultureInfo.InvariantCulture) + " S/s"
                    + " — ready for pen, anchor, or CSV editing.";
            }
        }

        public void LoadExternalPair(double[] samplesA, double fsA, double[] samplesB, double fsB, string sourceNote)
        {
            if (samplesA == null || samplesA.Length == 0 || samplesB == null || samplesB.Length == 0)
                throw new ArgumentException("External waveform pair requires non-empty A and B sample tables.");
            // R719 (F-07): one rate per clause, each naming ITSELF. The
            // single compound test always threw ParamName "fsA", so a bad
            // fsB's diagnostic pointed at the innocent argument.
            if (!(fsA > 0) || double.IsInfinity(fsA))
                throw new ArgumentOutOfRangeException(nameof(fsA));
            if (!(fsB > 0) || double.IsInfinity(fsB))
                throw new ArgumentOutOfRangeException(nameof(fsB));
            if (_chA.Table != null && _chA.Table.Length > 0) _undoA.Push(_chA.Table, "load Signal Lab pair", _chA.Fs, _chA.SourceNote);
            if (_chB.Table != null && _chB.Table.Length > 0) _undoB.Push(_chB.Table, "load Signal Lab pair", _chB.Fs, _chB.SourceNote);
            string baseNote = string.IsNullOrWhiteSpace(sourceNote) ? "Signal Lab" : sourceNote.Trim();
            _chA.Table = (double[])samplesA.Clone();
            _chA.Fs = fsA;
            _chA.LengthText = samplesA.Length.ToString(CultureInfo.InvariantCulture);
            _chA.PointsText = "";
            _chA.ScaleText = "1";
            _chA.OffsetText = "0";
            _chA.Invert = false;
            _chA.RangeFit = false;
            _chA.SourceNote = baseNote + " (A)";
            _chB.Table = (double[])samplesB.Clone();
            _chB.Fs = fsB;
            _chB.LengthText = samplesB.Length.ToString(CultureInfo.InvariantCulture);
            _chB.PointsText = "";
            _chB.ScaleText = "1";
            _chB.OffsetText = "0";
            _chB.Invert = false;
            _chB.RangeFit = false;
            _chB.SourceNote = baseNote + " (B)";
            // R719 (F-06 + F-26): state the time base in the box and in the
            // hint. The pair can legitimately carry two different rates
            // (F-09/F-80); the box gets A's and the hint says so, instead of
            // leaving the editor's scale silently inherited from whatever
            // document was open before this one.
            if (SampleRateBox != null)
                SampleRateBox.Text = fsA.ToString("0.###", CultureInfo.InvariantCulture);
            if (ChartVdivCombo != null) ChartVdivCombo.SelectedIndex = 0;
            if (ChartSdivCombo != null) ChartSdivCombo.SelectedIndex = 0;
            if (TrackToggle != null && TrackToggle.IsChecked == true) TrackToggle.IsChecked = false;
            SetEditingChannel(false);
            UpdateOpButtons();
            RenderAll();
            if (HintText != null)
            {
                bool sameRate = Math.Abs(fsA - fsB) <= 1e-9 * Math.Max(1.0, Math.Abs(fsA));
                HintText.Text = "Loaded pair from " + baseNote + ": A ("
                    + samplesA.Length.ToString("N0", CultureInfo.InvariantCulture) + " smp) + B ("
                    + samplesB.Length.ToString("N0", CultureInfo.InvariantCulture) + " smp)"
                    + (sameRate
                        ? " @ " + fsA.ToString("0.###", CultureInfo.InvariantCulture) + " S/s."
                        : " — RATES DIFFER: A @ " + fsA.ToString("0.###", CultureInfo.InvariantCulture)
                            + " S/s, B @ " + fsB.ToString("0.###", CultureInfo.InvariantCulture)
                            + " S/s. The box and the axis show A's; the XY view"
                            + " cannot align two rates and says so.");
            }
        }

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
                SignalLabWindow lab = AcquireSignalLabWindow();
                lab.LoadArbitraryTable(table, _chA.Fs);
                lab.Show();
                lab.Activate();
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
                SignalLabWindow lab = AcquireSignalLabWindow();
                lab.LoadArbitraryPair(tableA, _chA.Fs, tableB, _chB.Fs);
                lab.Show();
                lab.Activate();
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
                    LengthText = _chA.LengthText, SourceNote = _chA.SourceNote,
                    // R719 (F-46): the range law travels IN the session now,
                    // not in a SourceParams sidecar the recall forgot.
                    RangeFit = _chA.RangeFit, RangeMinText = _chA.RangeMinText,
                    RangeMaxText = _chA.RangeMaxText
                };
                var b = new ArbEditorChannelData
                {
                    Table = _chB.Table, SampleRateHz = _chB.Fs,
                    ScaleText = _chB.ScaleText, OffsetText = _chB.OffsetText, Invert = _chB.Invert,
                    PointsText = _chB.PointsText, ExpressionText = _chB.ExpressionText,
                    LengthText = _chB.LengthText, SourceNote = _chB.SourceNote,
                    RangeFit = _chB.RangeFit, RangeMinText = _chB.RangeMinText,
                    RangeMaxText = _chB.RangeMaxText
                };
                UnifiedCapture capture = ArbEditorSession.ToCapture(a, b);
                // R719 (F-46): these mirror keys stay for OLD readers; the
                // recall now uses the per-channel records above, so the two
                // can no longer disagree about what "the settings" were.
                capture.SourceParams["chA_range_fit"] = _chA.RangeFit;
                capture.SourceParams["chA_range_min"] = _chA.RangeMinText;
                capture.SourceParams["chA_range_max"] = _chA.RangeMaxText;
                capture.SourceParams["chB_range_fit"] = _chB.RangeFit;
                capture.SourceParams["chB_range_min"] = _chB.RangeMinText;
                capture.SourceParams["chB_range_max"] = _chB.RangeMaxText;
                if (HasIntactXyArtPair())
                {
                    capture.SourceParams["xy_art_shape"] = _xyArtShape;
                    capture.SourceParams["xy_art_turns"] = _xyArtTurns;
                    capture.SourceParams["xy_art_target_hz"] = XyArtTargetBox.Text;
                    if (_xyArtShape == 8)
                    {
                        capture.SourceParams["xy_art_formula_x"] = XyFormulaX.Text;
                        capture.SourceParams["xy_art_formula_y"] = XyFormulaY.Text;
                    }
                }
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
                // R719 (F-47): the recall is a DESTRUCTIVE edit of both
                // channels, so it goes through the same undo path as every
                // other one. The old code cleared both stacks instead, which
                // made the one load that could not be taken back the one that
                // replaces BOTH tables at once.
                if (_chA.Table != null && _chA.Table.Length > 0)
                    _undoA.Push(_chA.Table, "open session", _chA.Fs, _chA.SourceNote);
                if (_chB.Table != null && _chB.Table.Length > 0)
                    _undoB.Push(_chB.Table, "open session", _chB.Fs, _chB.SourceNote);
                LoadChannelData(_chA, a);
                LoadChannelData(_chB, b);
                _xyArtTableA = _xyArtTableB = null;
                _xyArtTurns = 0;
                var p = capture.SourceParams;
                if (p != null && _chA.SourceNote.StartsWith("XY Art ", StringComparison.Ordinal)
                    && _chA.SourceNote.EndsWith(" · X", StringComparison.Ordinal)
                    && _chB.SourceNote.StartsWith("XY Art ", StringComparison.Ordinal)
                    && _chB.SourceNote.EndsWith(" · Y", StringComparison.Ordinal))
                {
                    int shape = Dicts.AsInt(p, "xy_art_shape", -1);
                    int turns = Dicts.AsInt(p, "xy_art_turns", 0);
                    if (shape >= 0 && shape <= 8 && turns >= 1 && turns <= 16
                        && _chA.Table.Length == _chB.Table.Length
                        && _chA.Table.Length >= 64 * turns && _chA.Fs == _chB.Fs
                        && (shape != 8 || (p.ContainsKey("xy_art_formula_x")
                            && p.ContainsKey("xy_art_formula_y")
                            && _chA.Table.Length % turns == 0)))
                    {
                        if (shape == 8)
                        {
                            XyFormulaX.Text = Dicts.AsString(p, "xy_art_formula_x", "");
                            XyFormulaY.Text = Dicts.AsString(p, "xy_art_formula_y", "");
                        }
                        _xyArtShape = shape;
                        XyArtShape.SelectedIndex = shape;
                        XyArtTurns.Text = turns.ToString(CultureInfo.InvariantCulture);
                        XyArtPoints.Text = _chA.Table.Length.ToString(CultureInfo.InvariantCulture);
                        XyArtTargetBox.Text = Dicts.AsString(p, "xy_art_target_hz", "200");
                        _xyArtTableA = _chA.Table; _xyArtTableB = _chB.Table;
                        _xyArtTurns = turns;
                    }
                }
                // R719 (F-46/F-48): the range law now comes back through
                // FromCapture/LoadChannelData like every other channel
                // setting. This sidecar restore is gone on purpose: it and
                // the field-by-field recall could disagree, and the length
                // box used to be overwritten below from the TABLE while the
                // session's own LengthText was silently dropped.
                // R719 (F-48): LengthText is the authoring field, restored
                // by LoadChannelData from the session. The old code replaced
                // it with the TABLE length here, so the box could disagree
                // with what was saved (e.g. a table resampled after the
                // length was typed) and the next Build silently used the
                // table's number instead of the user's.
                SetEditingChannel(false);
                UpdateOpButtons();
                RenderAll();
                UpdateXyArtClockReadout();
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
            // R719 (F-46): the output-range law is part of the channel state
            // and is restored here with everything else.
            target.RangeFit = data.RangeFit;
            if (!string.IsNullOrEmpty(data.RangeMinText)) target.RangeMinText = data.RangeMinText;
            if (!string.IsNullOrEmpty(data.RangeMaxText)) target.RangeMaxText = data.RangeMaxText;
        }

        // ==================================================================
        // Invariant numeric parsing (UI convention)
        // ==================================================================
        private static bool TryParseDouble(string text, out double value)
        {
            return double.TryParse((text ?? "").Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value)
                && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static bool TryParseInt(string text, out int value)
        {
            return int.TryParse((text ?? "").Trim(), NumberStyles.Integer,
                CultureInfo.InvariantCulture, out value);
        }

        private void OnLoadIecEsdStd(object sender, RoutedEventArgs e) { LoadStandardArbZ3(0, false); }
        private void OnLoadIeee181Std(object sender, RoutedEventArgs e) { LoadStandardArbZ3(1, false); }
        private void OnLoadPrbs7Std(object sender, RoutedEventArgs e) { LoadStandardArbZ3(2, false); }
        private void OnLoadSincCompStd(object sender, RoutedEventArgs e) { LoadStandardArbZ3(3, true); }

        private void LoadStandardArbZ3(int kind, bool useSincComp)
        {
            double fs = 100000.0;
            int len = 256;
            TryParseDouble(SampleRateBox.Text, out fs);
            TryParseInt(LengthBox.Text, out len);
            // R719 (F-49): the rate the box called too low was replaced by
            // 100 kS/s and WRITTEN BACK, but nothing on screen said so -- the
            // user's own number vanished from the box with no explanation.
            bool rateRaised49 = false;
            double boxRate49 = fs;
            if (fs < 1000.0)
            {
                fs = 100000.0;
                rateRaised49 = true;
                if (SampleRateBox != null) SampleRateBox.Text = "100000";
            }
            if (len < 64) len = 256;
            ArbStandardPulseResult res = PhaseZ3OfflineBenchAndScpiEngine.GenerateStandardArbWaveform(kind, len, fs);
            BuiltTable(useSincComp ? res.SincCompensatedVolts : res.WaveformVolts, fs, res.Summary);
            HintText.Text = rateRaised49
                ? "Rate raised to 100 kS/s (the standard table needs at least 1 kS/s; the box read "
                    + boxRate49.ToString("0.###", CultureInfo.InvariantCulture)
                    + "). " + res.Summary
                : res.Summary;
        }

        private void OnLoadAc2WaveletArb(object sender, RoutedEventArgs e)
        {
            double fs = 100000.0;
            TryParseDouble(SampleRateBox.Text, out fs);
            // R719 (F-49): see LoadStandardArbZ3 — the substitution is SAID.
            bool rateRaised49 = false;
            double boxRate49 = fs;
            if (fs < 1000.0)
            {
                fs = 100000.0;
                rateRaised49 = true;
                if (SampleRateBox != null) SampleRateBox.Text = "100000";
            }
            WaveletDenoiseAndMatchedAc2Result res = DspPhaseAC2Engine.RunWaveletDenoiseAndMatchedAc2(0.28, 16.0);
            BuiltTable(res.DwtVisuShrinkClean, fs, res.Summary);
            HintText.Text = "AC2 DWT VisuShrink Denoised & Savitzky-Golay Pulse Loaded to ARB Buffer: "
                + res.Summary
                + (rateRaised49
                    ? " · rate raised to 100 kS/s (the box read "
                        + boxRate49.ToString("0.###", CultureInfo.InvariantCulture) + ")"
                    : "");
        }
    }
}
