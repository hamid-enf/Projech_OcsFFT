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
using Enf.OcsFFT.Core;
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
        }

        private readonly PerformanceProfile _profile;
        private readonly ChannelState _chA = new ChannelState();
        private readonly ChannelState _chB = new ChannelState();
        private bool _editingB;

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

            SetEditingChannel(false);
            SetView(ViewMode.Ab);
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
            PaintSegment(EditChAButton, !_editingB);
            PaintSegment(EditChBButton, _editingB);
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
            HintText.Text = has
                ? "Editing channel " + side + " — its table has " + Active.Table.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples. Ops and the output arithmetic apply to " + side + "."
                : "Editing channel " + side + " — build its table first (points · expression · import).";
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
            Active.Table = table;
            Active.Fs = fs;
            Active.SourceNote = source;
            Active.LengthText = table.Length.ToString(CultureInfo.InvariantCulture);
            LengthBox.Text = Active.LengthText;
            StashFields();
            if (TrackToggle.IsChecked == true && !_editingB)
            {
                _chB.Table = (double[])table.Clone();
                _chB.Fs = fs;
                _chB.SourceNote = source + " (tracked)";
                _chB.LengthText = Active.LengthText;
            }
            UpdateOpButtons();
            RenderAll();
        }

        private void OnBuildFromPoints(object sender, RoutedEventArgs e)
        {
            double fs;
            int length;
            if (!TryGetSettings(out fs, out length)) return;

            try
            {
                double[] table = PointWave.Build(PointWave.Parse(PointsBox.Text), SelectedInterpolation(), length);
                BuiltTable(table, fs, "points (" + SelectedInterpolation() + ")");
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
                WaveFile wave = WaveImport.FromWav(File.ReadAllBytes(dialog.FileName));
                BuiltTable(wave.Samples, wave.SampleRateHz, "WAV import (" + wave.BitsPerSample + "-bit "
                    + (wave.IsFloat ? "float" : "PCM") + ", " + wave.Channels
                    + (wave.Channels == 1 ? " channel" : " channels — first taken") + ")");
                SampleRateBox.Text = wave.SampleRateHz.ToString("0.###", CultureInfo.InvariantCulture);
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
                int length;
                if (!TryGetSettings(out fs, out length))
                {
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
                Active.Table = ArbTableOps.NormalizeToPeak(Active.Table, peak);
                Active.SourceNote = Active.SourceNote + " · normalized";
                RenderAll();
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
                Active.Table = ArbTableOps.Resample(Active.Table, newLength);
                Active.LengthText = newLength.ToString(CultureInfo.InvariantCulture);
                Active.SourceNote = Active.SourceNote + " · resampled";
                RenderAll();
            }
            catch (Exception ex)
            {
                HintText.Text = "Resample: " + ex.Message;
            }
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
            if (ScaleBox == null || OffsetBox == null || InvertToggle == null) return;   // during InitializeComponent
            Active.ScaleText = ScaleBox.Text;
            Active.OffsetText = OffsetBox.Text;
            Active.Invert = InvertToggle.IsChecked == true;
            if (Active.Table != null && Active.Table.Length > 0) RenderAll();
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
            SetEditingChannel(_editingB);   // reload the fields (same side, new content)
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

            double min = double.PositiveInfinity, max = double.NegativeInfinity, sumSquares = 0;
            for (int i = 0; i < effective.Length; i++)
            {
                double v = effective[i];
                if (v < min) min = v;
                if (v > max) max = v;
                sumSquares += v * v;
            }
            double rms = Math.Sqrt(sumSquares / effective.Length);
            double peak = Math.Max(Math.Abs(min), Math.Abs(max));
            readout.Text = label + ": " + effective.Length.ToString("N0", CultureInfo.InvariantCulture)
                + " smp @ " + EngineeringFormat.Format(ch.Fs, "Hz")
                + " · " + EngineeringFormat.Format(effective.Length / ch.Fs, "s")
                + " · " + EngineeringFormat.Format(max - min, "Vpp")
                + " · peak " + EngineeringFormat.Format(peak, "V")
                + " · RMS " + EngineeringFormat.Format(rms, "V")
                + " · " + ArbTableOps.DbmInto(peak, 50).ToString("0.##", CultureInfo.InvariantCulture) + " dBm@50Ω"
                + (peak > 10 ? " · OVER ±10 V" : "")
                + (ch.Invert ? " · inverted" : "");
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
