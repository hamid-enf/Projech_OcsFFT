// =====================================================================
// ENF OcsFFT — App / Views / AudioAnalyzerWindow.xaml.cs
// ---------------------------------------------------------------------------
// R149 (E4.5, the Audio pack UI): the sound-meter workbench — load a
// channel (.enfcap), choose the band set (1/1 or 1/3 octave, IEC 61260
// base-10) and the weighting (Z/A/C, IEC 61672-1), read the bars. The
// math lives in Core/Audio/AudioAnalysis.cs (pinned by AudioTests, 17
// checks); this window only renders it. Honest notes, kept in the
// user's face:
//   * the FFT block is the LARGEST POWER-OF-TWO PREFIX of the capture —
//     any remainder is reported in the status line, never silently
//     dropped (the spectrum engine's power-of-two rule);
//   * the Y axis is dB re 1 V RMS — an ELECTRICAL reference; an acoustic
//     dB(SPL) needs a microphone calibration (a settings pane later,
//     not a hidden constant);
//   * out-of-band energy (DC · Nyquist · beyond-range) draws as a gray
//     bar and reads in the READOUT — reported, never dropped;
//   * the energy check shows the Parseval identity live: in-band² +
//     out-of-band² = the analyzed block's own RMS².
// English-only (R110).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Audio;
using Enf.OcsFFT.Core.Capture;
using Enf.OcsFFT.Charting.Views;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.App.Views
{
    public partial class AudioAnalyzerWindow : Window
    {
        private double[] _samples;
        private double _fs;
        private OctaveResult _result;
        private double[] _block;        // the power-of-two prefix actually analyzed
        private string _truncationNote; // honest: what the FFT block did NOT see

        public AudioAnalyzerWindow()
        {
            InitializeComponent();
            // R201: the distortion-sweep panel's chart rides the epoch
            // standard (sticky zoom + the scope's toolbar; the axis
            // style follows the campaign on every Run)
            SweepChart.AutoStickyZoom = true;
            SweepChart.SetAxisAutoRange(true, true);
            RbChart.SetAxisAutoRange(true, true);
            SweepZoomBar.Target = SweepChart;
        }

        // ---- loading ------------------------------------------------------

        private void OnLoadChannel(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Load the sound channel",
                Filter = "ENF capture (*.enfcap)|*.enfcap|All files (*.*)|*.*"
            };
            if (dialog.ShowDialog(this) != true) return;
            CaptureData capture;
            try
            {
                capture = CaptureFile.Load(dialog.FileName);
            }
            catch (Exception ex)
            {
                SetStatus("Cannot load — " + ex.Message, FailBrush);
                return;
            }
            if (capture == null || capture.Samples == null || capture.Samples.Length == 0)
            {
                SetStatus("Cannot load — the capture is empty.", FailBrush);
                return;
            }
            _samples = capture.Samples;
            _fs = capture.SampleRateHz;
            double seconds = _samples.Length / _fs;
            SourceStat.Text = _samples.Length.ToString("N0",
                CultureInfo.InvariantCulture) + " @ " + FormatValue(_fs, "Hz")
                + " · " + seconds.ToString("0.###", CultureInfo.InvariantCulture) + " s";
            RunAnalysis();
        }

        // ---- analysis -----------------------------------------------------

        private void OnAnalyze(object sender, RoutedEventArgs e)
        {
            RunAnalysis();
        }

        // ------------------------------------------------------------------
        // R197 (the scan's B6): the room-acoustics metrics — the Schroeder
        // family. The demos are the SELF-TEST constructions verbatim (the
        // closed-form anchors: the exponential's RT60 = 3*ln(10)*tau, the
        // delta's D50 = 1 and C50 = +inf, the flat box's honest T30
        // absence).
        // ------------------------------------------------------------------
        private void OnComputeAcoustics(object sender, RoutedEventArgs e)
        {
            const double fs = 48000.0;
            const double tau = 0.05;
            double[] ir;
            string name;
            int demo = AcousticsDemoCombo != null
                ? AcousticsDemoCombo.SelectedIndex : 0;
            if (demo == 1)
            {
                ir = new double[1000];
                ir[100] = 1.0;                       // the delta at 2.083 ms
                name = "delta at 2.1 ms";
            }
            else if (demo == 2)
            {
                ir = new double[100];                // the flat box
                for (int i = 0; i < ir.Length; i++) ir[i] = 1.0;
                name = "flat box, 100 samples";
            }
            else
            {
                ir = new double[48000];              // 1 s of decay
                for (int i = 0; i < ir.Length; i++)
                {
                    ir[i] = Math.Exp(-i / (fs * tau));
                }
                name = "exponential τ = 50 ms";
            }
            try
            {
                RoomAcousticsResult r = RoomAcoustics.Analyze(ir, fs);
                AcousticsText.Text = "RT60 (T30) " + FormatSeconds(r.Rt60Seconds)
                    + " · EDT " + FormatSeconds(r.EdtSeconds)
                    + " · D50 " + FormatPercent(r.D50)
                    + " · C50 " + FormatDbInf(r.C50Db)
                    + " · D80 " + FormatPercent(r.D80)
                    + " · C80 " + FormatDbInf(r.C80Db)
                    + "   (" + name + " @ 48 kS/s — an unreached fitting range reads —, an honest absence)";
            }
            catch (Exception ex)
            {
                AcousticsText.Text = "Refused — " + ex.Message;
            }
        }

        private static string FormatSeconds(double s)
        {
            if (double.IsNaN(s)) return "—";
            if (s < 0.001)
            {
                // a delta's single-sample cliff reads in microseconds -
                // never a "0 s" that hides a real (tiny) number
                return (s * 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " µs";
            }
            return s.ToString("0.####", CultureInfo.InvariantCulture) + " s";
        }

        private static string FormatPercent(double fraction)
        {
            return (100.0 * fraction).ToString("0.##", CultureInfo.InvariantCulture) + " %";
        }

        private static string FormatDbInf(double db)
        {
            if (double.IsPositiveInfinity(db)) return "∞ dB";
            return db.ToString("0.##", CultureInfo.InvariantCulture) + " dB";
        }

        // NOTE: these also fire once during InitializeComponent (the XAML
        // SelectedIndex="0") — the _samples guard keeps them harmless.
        private void OnFractionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_samples != null) RunAnalysis();
        }

        private void OnWeightingChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_samples != null) RunAnalysis();
        }

        private void RunAnalysis()
        {
            if (_samples == null)
            {
                SetStatus("Load a channel first.", FailBrush);
                return;
            }
            double minHz, maxHz;
            if (!TryParseNumber(MinBox.Text, out minHz) || !TryParseNumber(MaxBox.Text, out maxHz))
            {
                SetStatus("INVALID — the range must be two numbers (Hz).", FailBrush);
                return;
            }
            // The spectrum engine's rule: a power-of-two block. The honest
            // cut: the largest prefix, with the remainder REPORTED here —
            // never a silent drop, never a padded invention.
            int block = 2;
            while ((long)block * 2 <= _samples.Length) block *= 2;
            if (_block == null || _block.Length != block)
            {
                _block = new double[block];
            }
            Array.Copy(_samples, _block, block);
            _truncationNote = block == _samples.Length ? null
                : "FFT block: the first " + block.ToString("N0", CultureInfo.InvariantCulture)
                    + " of " + _samples.Length.ToString("N0", CultureInfo.InvariantCulture)
                    + " samples (a power of two — the spectrum engine's rule); the remainder is unused, reported here.";

            int fraction = FractionCombo.SelectedIndex == 1 ? 3 : 1;
            SoundWeighting weighting = ReadWeighting();
            try
            {
                _result = OctaveAnalysis.Analyze(_block, _fs, minHz, maxHz,
                    fraction, weighting);
            }
            catch (Exception ex)
            {
                SetStatus("INVALID — " + ex.Message, FailBrush);
                return;
            }
            RenderAll(fraction, minHz, maxHz);
        }

        private SoundWeighting ReadWeighting()
        {
            switch (WeightingCombo.SelectedIndex)
            {
                case 1: return SoundWeighting.A;
                case 2: return SoundWeighting.C;
                default: return SoundWeighting.None;
            }
        }

        // ---- rendering ------------------------------------------------------

        private void RenderAll(int fraction, double minHz, double maxHz)
        {
            OctaveResult r = _result;

            BandList.Items.Clear();
            foreach (OctaveBand band in r.Bands)
            {
                BandList.Items.Add(new BandRow
                {
                    Band = NominalLabel(band.CenterHz),
                    Range = band.LowerHz.ToString("0.##", CultureInfo.InvariantCulture)
                        + " – " + band.UpperHz.ToString("0.##", CultureInfo.InvariantCulture),
                    Rms = FormatValue(band.Rms, "V"),
                    Weighted = FormatValue(band.WeightedRms, "V")
                });
            }

            InBandValue.Text = FormatValue(r.TotalInBandRms, "Vrms")
                + "  (" + DbText(r.TotalInBandRms) + ")";
            OutOfBandValue.Text = FormatValue(r.OutOfBandRms, "Vrms")
                + "  (" + DbText(r.OutOfBandRms) + ")";
            BandsValue.Text = r.Bands.Count + " × " + (fraction == 1 ? "1/1" : "1/3")
                + " in [" + minHz.ToString("0.##", CultureInfo.InvariantCulture)
                + " .. " + maxHz.ToString("0.##", CultureInfo.InvariantCulture) + "] Hz";

            // The energy check, live: Parseval over the analyzed block —
            // in-band² + out-of-band² must equal the block's own RMS²
            // (the core's no-silent-loss promise, verified at the surface).
            double sumSquares = 0;
            for (int i = 0; i < _block.Length; i++)
            {
                sumSquares += _block[i] * _block[i];
            }
            double captureRms = Math.Sqrt(sumSquares / _block.Length);
            double sumPowers = r.TotalInBandRms * r.TotalInBandRms
                + r.OutOfBandRms * r.OutOfBandRms;
            double capturePower = captureRms * captureRms;
            bool balanced = Math.Abs(sumPowers - capturePower)
                <= 1e-6 * Math.Max(capturePower, 1e-30);
            EnergyCheckValue.Text = balanced
                ? "✓ in² + out² = capture RMS² (" + FormatValue(captureRms, "Vrms") + ")"
                : "✗ books do NOT balance — " + sumPowers.ToString("0.######",
                    CultureInfo.InvariantCulture) + " vs " + capturePower.ToString("0.######",
                    CultureInfo.InvariantCulture);
            EnergyCheckValue.Foreground = balanced ? PassBrush : FailBrush;

            RenderBands();

            string weightingName = "Z (flat)";
            if (r.Weighting == SoundWeighting.A) weightingName = "A-weighted";
            if (r.Weighting == SoundWeighting.C) weightingName = "C-weighted";
            string note = "Analyzed — " + r.Bands.Count + " " + (fraction == 1 ? "1/1" : "1/3")
                + "-octave band(s), " + weightingName + ": in-band "
                + FormatValue(r.TotalInBandRms, "Vrms") + " · out-of-band "
                + FormatValue(r.OutOfBandRms, "Vrms")
                + " (DC · Nyquist · beyond-range — reported, never dropped).";
            if (_truncationNote != null) note += "  " + _truncationNote;
            if (maxHz > _fs / 2.0)
            {
                note += "  Bands above Nyquist (fs/2 = " + FormatValue(_fs / 2.0, "Hz")
                    + ") are empty — the capture cannot contain them.";
            }
            SetStatus(note, PassBrush);
        }

        private void OnCanvasSizeChanged(object sender, SizeChangedEventArgs e)
        {
            RenderBands();   // R132's lesson: a canvas redraws on resize
        }

        private void RenderBands()
        {
            System.Windows.Controls.Canvas canvas = BandCanvas;
            if (canvas == null) return;
            canvas.Children.Clear();
            OctaveResult r = _result;
            if (r == null)
            {
                AddText(canvas, "load a channel, then Analyze", 14, 12, 12);
                return;
            }
            double w = canvas.ActualWidth, h = canvas.ActualHeight;
            const double LeftPad = 46, RightPad = 12, TopPad = 10, BottomPad = 34;
            if (w < LeftPad + RightPad + 60 || h < TopPad + BottomPad + 60) return;
            double plotW = w - LeftPad - RightPad;
            double plotH = h - TopPad - BottomPad;

            int count = r.Bands.Count;
            if (count == 0)
            {
                AddText(canvas, "no bands in the requested range", LeftPad + 4, TopPad + 4, 12);
                return;
            }
            bool hasOob = r.OutOfBandRms > 1e-12;
            double colW = plotW / (count + (hasOob ? 1.7 : 0.0));

            // The displayed value per band (weighted per the selection) in
            // dB re 1 V RMS; a 120 dB display floor keeps the axis finite.
            const double DbFloor = -120.0;
            double[] dbs = new double[count];
            double maxDb = double.NegativeInfinity;
            for (int i = 0; i < count; i++)
            {
                double value = r.Weighting == SoundWeighting.None
                    ? r.Bands[i].Rms : r.Bands[i].WeightedRms;
                double db = value > 0 ? 20.0 * Math.Log10(value) : DbFloor;
                if (db < DbFloor) db = DbFloor;
                if (db > maxDb) maxDb = db;
                dbs[i] = db;
            }
            double oobDb = DbFloor;
            if (hasOob)
            {
                oobDb = 20.0 * Math.Log10(r.OutOfBandRms);
                if (oobDb < DbFloor) oobDb = DbFloor;
                if (oobDb > maxDb) maxDb = oobDb;
            }
            if (maxDb <= DbFloor)
            {
                AddText(canvas, "no energy above " + DbFrame(DbFloor) + " dB re 1 V",
                    LeftPad + 4, TopPad + 4, 12);
                return;
            }

            double top = Math.Ceiling((maxDb + 10.0) / 20.0) * 20.0;
            double bottom = top - 120.0;
            if (bottom < DbFloor) bottom = DbFloor;

            // grid lines + dB labels (every 20 dB)
            for (double db = top; db >= bottom - 1e-9; db -= 20.0)
            {
                double y = TopPad + (top - db) / (top - bottom) * plotH;
                AddRect(canvas, LeftPad, y, plotW, 1.0,
                    Color.FromArgb(0x30, 0x80, 0x80, 0x80));
                AddText(canvas, DbFrame(db), 8, y - 8, 10);
            }
            AddText(canvas, "dB re 1 V", 2, 2, 9);

            double barW = Math.Max(colW * 0.62, 2.0);
            int labelStep = colW < 18 ? 3 : (colW < 32 ? 2 : 1);
            for (int i = 0; i < count; i++)
            {
                // the unweighted tick (only meaningful under a weighting —
                // under Z the bar and the tick are the same number)
                if (r.Weighting != SoundWeighting.None && r.Bands[i].Rms > 0)
                {
                    double raw = 20.0 * Math.Log10(r.Bands[i].Rms);
                    if (raw > bottom)
                    {
                        double y = TopPad + plotH - (raw - bottom) / (top - bottom) * plotH;
                        AddRect(canvas, LeftPad + i * colW + colW * 0.07, y - 1.0,
                            colW * 0.86, 2.0, Color.FromArgb(0xA0, 0x60, 0x60, 0x60));
                    }
                }
                if (dbs[i] > bottom)
                {
                    double x = LeftPad + i * colW + (colW - barW) / 2;
                    double barH = (dbs[i] - bottom) / (top - bottom) * plotH;
                    AddRect(canvas, x, TopPad + plotH - barH, barW, Math.Max(barH, 1.0),
                        Color.FromArgb(0xEB, 0x1E, 0x88, 0xE5));
                }
                if (i % labelStep == 0)
                {
                    string label = NominalLabel(r.Bands[i].CenterHz);
                    AddText(canvas, label,
                        LeftPad + i * colW + (colW - label.Length * 6.2) / 2,
                        h - BottomPad + 8, 10);
                }
            }

            // the out-of-band marker: separated, gray, labeled — energy
            // that is REPORTED, never dropped (DC · Nyquist · beyond-range).
            if (hasOob && oobDb > bottom)
            {
                double x = LeftPad + (count + 0.7) * colW + (colW - barW) / 2;
                double barH = (oobDb - bottom) / (top - bottom) * plotH;
                AddRect(canvas, LeftPad + count * colW + colW * 0.35, TopPad, 1.0,
                    plotH, Color.FromArgb(0x60, 0x80, 0x80, 0x80));
                AddRect(canvas, x, TopPad + plotH - barH, barW, Math.Max(barH, 1.0),
                    Color.FromArgb(0xC0, 0x9E, 0x9E, 0x9E));
                AddText(canvas, "OOB", x + barW / 2 - 10, h - BottomPad + 8, 10);
            }
        }

        // ---- helpers ---------------------------------------------------------

        /// <summary>The R80 nominal label of an exact base-10 center
        /// (31.62 Hz → "31.5", 1258.9 Hz → "1.25k").</summary>
        private static readonly double[] R80Series =
            { 1.0, 1.25, 1.6, 2.0, 2.5, 3.15, 4.0, 5.0, 6.3, 8.0 };

        private static string NominalLabel(double centerHz)
        {
            if (centerHz <= 0 || double.IsNaN(centerHz)) return "?";
            int decade = (int)Math.Floor(Math.Log10(centerHz));
            double mantissa = centerHz / Math.Pow(10.0, decade);
            double best = R80Series[0];
            foreach (double candidate in R80Series)
            {
                if (Math.Abs(Math.Log(mantissa / candidate))
                    < Math.Abs(Math.Log(mantissa / best)))
                {
                    best = candidate;
                }
            }
            double value = best * Math.Pow(10.0, decade);
            if (decade >= 3)
            {
                return (value / 1000.0).ToString("0.###",
                    CultureInfo.InvariantCulture) + "k";
            }
            return value.ToString("0.###", CultureInfo.InvariantCulture);
        }

        private static string DbText(double rms)
        {
            return rms > 0
                ? (20.0 * Math.Log10(rms)).ToString("0.##",
                    CultureInfo.InvariantCulture) + " dB"
                : "-∞ dB";
        }

        private static string DbFrame(double db)
        {
            return db.ToString("0", CultureInfo.InvariantCulture);
        }

        private static string FormatValue(double value, string unit)
        {
            if (double.IsNaN(value) || double.IsInfinity(value)) return "—";
            double magnitude = Math.Abs(value);
            if (magnitude >= 1e9) return (value / 1e9).ToString("0.###",
                CultureInfo.InvariantCulture) + " G" + unit;
            if (magnitude >= 1e6) return (value / 1e6).ToString("0.###",
                CultureInfo.InvariantCulture) + " M" + unit;
            if (magnitude >= 1e3) return (value / 1e3).ToString("0.###",
                CultureInfo.InvariantCulture) + " k" + unit;
            if (magnitude >= 1.0) return value.ToString("0.###",
                CultureInfo.InvariantCulture) + " " + unit;
            if (magnitude >= 1e-3) return (value / 1e-3).ToString("0.###",
                CultureInfo.InvariantCulture) + " m" + unit;
            if (magnitude >= 1e-6) return (value / 1e-6).ToString("0.###",
                CultureInfo.InvariantCulture) + " u" + unit;
            if (magnitude >= 1e-9) return (value / 1e-9).ToString("0.###",
                CultureInfo.InvariantCulture) + " n" + unit;
            return value.ToString("0.###", CultureInfo.InvariantCulture) + " " + unit;
        }

        private static bool TryParseNumber(string text, out double value)
        {
            value = 0.0;
            if (text == null) return false;
            if (!double.TryParse(text.Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out value)) return false;
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }

        private static void AddRect(System.Windows.Controls.Canvas canvas,
            double x, double y, double width, double height, Color color)
        {
            var rect = new System.Windows.Shapes.Rectangle
            {
                Width = width,
                Height = height
            };
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            rect.Fill = brush;
            System.Windows.Controls.Canvas.SetLeft(rect, x);
            System.Windows.Controls.Canvas.SetTop(rect, y);
            canvas.Children.Add(rect);
        }

        private static void AddText(System.Windows.Controls.Canvas canvas,
            string text, double x, double y, double size)
        {
            var label = new TextBlock
            {
                Text = text,
                FontSize = size,
                FontFamily = new FontFamily("Consolas")
            };
            System.Windows.Controls.Canvas.SetLeft(label, x);
            System.Windows.Controls.Canvas.SetTop(label, y);
            canvas.Children.Add(label);
        }

        // ---- status -----------------------------------------------------------

        private void SetStatus(string text, SolidColorBrush brush)
        {
            StatusText.Text = text;
            StatusText.Foreground = brush ?? StatusText.Foreground;
        }

        private static readonly SolidColorBrush PassBrush = MakeBrush(0x1B, 0x5E, 0x20);
        private static readonly SolidColorBrush FailBrush = MakeBrush(0xB7, 0x1C, 0x1C);

        private static SolidColorBrush MakeBrush(byte r, byte g, byte b)
        {
            var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
            brush.Freeze();
            return brush;
        }

        private sealed class BandRow
        {
            public string Band { get; set; }
            public string Range { get; set; }
            public string Rms { get; set; }
            public string Weighted { get; set; }
        }
        // ==================================================================
        // R201 (the B5 completion): THE STEPPED-DISTORTION CAMPAIGN —
        // THD vs frequency and vs level over the demo DUT (a memoryless
        // cubic + a one-pole lowpass). The engine is Core/Audio/
        // SteppedDistortion (mirror_r201.py 12/12); the measurement is
        // the coherent lock-in. A step with no in-band harmonic reads
        // THD = — (an honest absence, never a fake perfect 0).
        // ==================================================================
        private SteppedPoint[] _sweepPoints;

        private static string FormatThd(double thd)
        {
            return double.IsNaN(thd)
                ? "—"
                : thd.ToString("0.0000", CultureInfo.InvariantCulture) + " %";
        }

        private void OnRunDistortionSweep(object sender, RoutedEventArgs e)
        {
            const double fs = 48000.0;
            const int n = 48000;
            const int settle = 4800;
            const double a2 = 0.005, a3 = 0.02, fc = 5000.0;
            int mode = SweepModeCombo != null
                ? Math.Max(0, SweepModeCombo.SelectedIndex) : 0;
            if (mode == 1)
            {
                _sweepPoints = SteppedDistortion.SweepLevel(fs, 1000.0,
                    0.1, 1.0, 10, a2, a3, fc, n, settle);
                var xs = new List<double>();
                var ys = new List<double>();
                for (int i = 0; i < _sweepPoints.Length; i++)
                {
                    if (double.IsNaN(_sweepPoints[i].ThdPercent)) continue;
                    xs.Add(_sweepPoints[i].Level);
                    ys.Add(_sweepPoints[i].ThdPercent);
                }
                SweepChart.SetAxisStyle("Level (V)", "THD (%)",
                    // R73 (C27): the volt-bearing level axis joins the Si
                    // law (the unit parses from the title); THD % stays
                    // Plain — the enum's own doc for unitless readings.
                    AxisTickStyle.Si, AxisTickStyle.Plain);
                SweepChart.SetParametricData(0, xs.ToArray(), ys.ToArray());
                SweepChart.ZoomExtents();
                SweepStatusText.Text = "10 steps @ 1 kHz · 0.1 V → "
                    + FormatThd(_sweepPoints[0].ThdPercent)
                    + " · 0.5 V → " + FormatThd(_sweepPoints[4].ThdPercent)
                    + " · 1.0 V → " + FormatThd(_sweepPoints[9].ThdPercent)
                    + "   (H2 ∝ A², H3 ∝ A³ — the memoryless laws; the demo "
                    + "DUT: y = x + 0.005x² + 0.02x³ through a one-pole 5 kHz)";
            }
            else
            {
                _sweepPoints = SteppedDistortion.SweepFrequency(fs, 1.0,
                    100.0, 20000.0, 41, a2, a3, fc, n, settle);
                var xs = new List<double>();
                var ys = new List<double>();
                for (int i = 0; i < _sweepPoints.Length; i++)
                {
                    if (double.IsNaN(_sweepPoints[i].ThdPercent)) continue;
                    xs.Add(Math.Log10(_sweepPoints[i].FreqHz));
                    ys.Add(_sweepPoints[i].ThdPercent);
                }
                SweepChart.SetAxisStyle("Frequency (Hz)", "THD (%)",
                    AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                SweepChart.SetParametricData(0, xs.ToArray(), ys.ToArray());
                SweepChart.ZoomExtents();
                SweepStatusText.Text = "41 log steps · 100 Hz .. 20 kHz @ 1.0 V — "
                    + "100 Hz → " + FormatThd(_sweepPoints[0].ThdPercent)
                    + " · 1414 Hz → " + FormatThd(_sweepPoints[20].ThdPercent)
                    + " · 5318 Hz → " + FormatThd(_sweepPoints[30].ThdPercent)
                    + " · 20 kHz → " + FormatThd(_sweepPoints[40].ThdPercent)
                    + " (no harmonic in band — every harmonic sits above the "
                    + "Nyquist rate, an honest absence)";
            }
        }

        private void OnSaveDistortionCsv(object sender, RoutedEventArgs e)
        {
            if (_sweepPoints == null || _sweepPoints.Length == 0)
            {
                SweepStatusText.Text = "Nothing to save yet — Run sweep first.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "The distortion sweep",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                AddExtension = true,
                DefaultExt = ".csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            var builder = new StringBuilder();
            builder.Append("freq_hz,level_v,dc_v,h1_v,h2_v,h3_v,harmonics_measured,thd_percent\n");
            for (int i = 0; i < _sweepPoints.Length; i++)
            {
                SteppedPoint p = _sweepPoints[i];
                builder.Append(p.FreqHz.ToString("R", CultureInfo.InvariantCulture))
                    .Append(',')
                    .Append(p.Level.ToString("R", CultureInfo.InvariantCulture))
                    .Append(',')
                    .Append(p.Dc.ToString("R", CultureInfo.InvariantCulture))
                    .Append(',')
                    .Append(p.H[1].ToString("R", CultureInfo.InvariantCulture))
                    .Append(',')
                    .Append(p.H[2].ToString("R", CultureInfo.InvariantCulture))
                    .Append(',')
                    .Append(p.H[3].ToString("R", CultureInfo.InvariantCulture))
                    .Append(',')
                    .Append(p.HarmonicsMeasured.ToString(
                        CultureInfo.InvariantCulture))
                    .Append(',')
                    .Append(double.IsNaN(p.ThdPercent)
                        ? "nan"
                        : p.ThdPercent.ToString("R",
                            CultureInfo.InvariantCulture))
                    .Append('\n');
            }
            try
            {
                File.WriteAllText(dialog.FileName,
                    builder.ToString(), new UTF8Encoding(true));
            }
            catch (Exception ex)
            {
                SweepStatusText.Text = "Save failed: " + ex.Message;
                return;
            }
            SweepStatusText.Text = "Saved " + _sweepPoints.Length.ToString(
                CultureInfo.InvariantCulture) + " rows → " + dialog.FileName;
        }

        // ==================================================================
        // R202 (the B6 tail): THE SPEECH TRANSMISSION INDEX — the
        // classical IEC 60268-16 modulation method over the MTF (the
        // engine: Core/Audio/SpeechIntelligibility, mirror_r202.py
        // 13/13). Honest scope: the classical unweighted form; STIPA,
        // the sex weightings and the auditory-masking model are later
        // epochs. The demos are exact constructions.
        // ==================================================================
        private static string StiRating(double sti)
        {
            if (sti < 0.30) return "bad";
            if (sti < 0.45) return "poor";
            if (sti < 0.60) return "fair";
            if (sti < 0.75) return "good";
            return "excellent";
        }

        // R204 (the B6 tail's last piece): the Rub & Buzz fault scan —
        // the stepped sine, the harmonics at and above the 7th
        // referenced to H1. The steps whose 7th harmonic sits above
        // the Nyquist rate are drawn not (an honest absence).
        private void OnRunRubBuzz(object sender, RoutedEventArgs e)
        {
            const double fs = 48000.0;
            const int n = 48000;
            const int settle = 2400;
            const int kMax = 24;
            const double amp = 0.8;
            int dut = RbDutCombo != null
                ? Math.Max(0, RbDutCombo.SelectedIndex) : 0;
            RubBuzzPoint[] pts = RubAndBuzz.SweepFrequency(dut, fs, amp,
                100.0, 5000.0, 21, kMax, 0.02, 10.0, 0.5, 0.2, 7,
                n, settle);
            var xs = new List<double>();
            var ys = new List<double>();
            double peak = double.NegativeInfinity;
            double peakF = 0.0;
            int drawn = 0;
            for (int i = 0; i < pts.Length; i++)
            {
                if (double.IsNaN(pts[i].HighDb))
                {
                    continue;
                }
                xs.Add(Math.Log10(pts[i].FreqHz));
                ys.Add(pts[i].HighDb);
                drawn++;
                if (pts[i].HighDb > peak)
                {
                    peak = pts[i].HighDb;
                    peakF = pts[i].FreqHz;
                }
            }
            RbChart.SetAxisStyle("Frequency (Hz)", "High harmonics (dB re H1)",
                AxisTickStyle.LogDecade, AxisTickStyle.Plain);
            RbChart.SetParametricData(0, xs.ToArray(), ys.ToArray());
            RbChart.ZoomExtents();
            string name = dut == 2 ? "rub — the coil scrape"
                : dut == 1 ? "clean — the healthy cubic (the honest zero)"
                : "buzz — the loose part";
            RbStatusText.Text = "21 log steps · 100 Hz .. 5 kHz @ 0.8 V — "
                + name
                + " · worst " + peak.ToString("F1", CultureInfo.InvariantCulture)
                + " dB re H1 @ " + peakF.ToString("F0", CultureInfo.InvariantCulture)
                + " Hz · " + drawn + "/21 drawn · the steps past 3.4 kHz read — "
                + "(7·f above the 24 kHz Nyquist — an honest absence)"
                + " · demo DUTs are computed models (a real line needs a real"
                + " microphone and a limit file).";
        }

        private void OnComputeSti(object sender, RoutedEventArgs e)
        {
            int demo = StiDemoCombo != null
                ? Math.Max(0, StiDemoCombo.SelectedIndex) : 0;
            var mtf = new double[7][];
            for (int b = 0; b < 7; b++)
            {
                mtf[b] = new double[14];
            }
            string name;
            if (demo == 1 || demo == 2 || demo == 3)
            {
                double snr = demo == 1 ? 6.0 : (demo == 2 ? 0.0 : -9.0);
                double m = SpeechIntelligibility.MFromSnr(snr);
                for (int b = 0; b < 7; b++)
                {
                    for (int k = 0; k < 14; k++) mtf[b][k] = m;
                }
                name = "uniform SNR "
                    + (snr >= 0 ? "+" : "")
                    + snr.ToString("0", CultureInfo.InvariantCulture)
                    + " dB (m = "
                    + m.ToString("0.####", CultureInfo.InvariantCulture) + ")";
            }
            else if (demo == 4)
            {
                for (int b = 0; b < 7; b++)
                {
                    for (int k = 0; k < 14; k++) mtf[b][k] = 0.0001;
                }
                name = "dead channel (m → 0)";
            }
            else if (demo == 5)
            {
                for (int b = 0; b < 7; b++)
                {
                    for (int k = 0; k < 14; k++)
                    {
                        mtf[b][k] = b == 5 ? 0.0001 : 0.99;
                    }
                }
                name = "one broken band (4 kHz dead)";
            }
            else
            {
                for (int b = 0; b < 7; b++)
                {
                    for (int k = 0; k < 14; k++) mtf[b][k] = 0.99;
                }
                name = "perfect channel (m = 0.99)";
            }
            StiResult r = SpeechIntelligibility.Analyze(mtf);
            var bands = new System.Text.StringBuilder();
            for (int b = 0; b < 7; b++)
            {
                if (b > 0) bands.Append(' ');
                bands.Append(r.BandIndices[b].ToString("0.###",
                    CultureInfo.InvariantCulture));
            }
            StiText.Text = "STI "
                + r.Sti.ToString("0.000", CultureInfo.InvariantCulture)
                + " — " + StiRating(r.Sti)
                + "   band indices (125 .. 8 kHz):   " + bands
                + "   (" + name + " @ 7 bands × 14 mod freqs — the classical "
                + "IEC 60268-16 modulation method; snr_eff = 10·log10(m/(1−m)), "
                + "ti = (snr+15)/30 clipped, the band = the mean of 14, STI = "
                + "the mean of 7)";
        }

        private void OnRunAudioBiomedZ3(object sender, RoutedEventArgs e)
        {
            bool twin = AudTwinCheck == null || AudTwinCheck.IsChecked == true;
            bool fault = AudFaultCheck != null && AudFaultCheck.IsChecked == true;
            Enf.OcsFFT.Core.Signals.BiomedDrLAndBearingOrderResult res = Enf.OcsFFT.Core.Signals.DspPhaseZ1ResearchEngine.RunBiomedDrlAndBearingOrderZ1(fault ? 3600.0 : 1800.0, fault ? 25.0 : 5.0);
            StatusText.Text = string.Format(System.Globalization.CultureInfo.InvariantCulture, "[{0}] {1}", twin ? "Offline Twin" : "Hardware", res.Summary);
            AcousticsText.Text = res.Summary;
        }

        private void OnRunAudAb2Biomed(object sender, RoutedEventArgs e)
        {
            bool fault = AudFaultCheck != null && AudFaultCheck.IsChecked == true;
            var res = Enf.OcsFFT.Core.Signals.DspPhaseAB2StandardEngine.RunAudioBiomedAndFpgaAb2(fault ? 128.0 : 72.0, false);
            StatusText.Text = "[AB2 Biomed/Audio] " + res.Summary;
            AcousticsText.Text = res.Summary;
        }
    }
}