// R193 (A6): the Filter Designer window — the UI face of Core's
// FilterDesign engine (mirror-verified). The design and the response
// are the EXACT twins of FilterDesignTests: FirDesign's windowed-sinc
// (sum-normalized, the HP by spectral inversion) and BiquadDesign's
// RBJ biquads, evaluated with the polynomial / transfer-function
// magnitude. The formula line carries the design into the scope's MATH
// box — fir/firhp/bq apply AS MATH FUNCTIONS (MathEngine, R193).

using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting.Views;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.App.Views
{
    public partial class FilterDesignerWindow : Window
    {
        private const int SweepPoints = 257;   // DC .. Nyquist inclusive

        private double[] _freqs;
        private double[] _magDb;
        // References to the last COMPLETED design, not editable controls or a
        // partially populated next sweep. The native window clones on request.
        private double[] _previewFreqs;
        private double[] _previewMagDb;
        private string _previewDescription;

        public FilterDesignerWindow()
        {
            InitializeComponent();
            HintText.Text = "build " + BuildInfo.Id
                + " — pick a design and press Compute response. The FIR is "
                + "the sum-normalized windowed sinc (the HP by spectral "
                + "inversion); the biquads are the RBJ cookbook (Q 0.7071 = "
                + "the Butterworth corner, −3.01 dB at fc).";
            // R198: titled axes + SI ticks, zoom that sticks, the scope's
            // navigation toolbar — the chart-epoch wiring
            ResponseChart.SetAxisStyle("Frequency (Hz)", "Magnitude (dB)",
                AxisTickStyle.Si, AxisTickStyle.Plain);
            ResponseChart.AutoStickyZoom = true;
            ResponseChart.SetAxisAutoRange(true, true);
            ResponseZoomBar.Target = ResponseChart;
        }

        private void OnCompute(object sender, RoutedEventArgs e)
        {
            double fs;
            int taps;
            double cutoff;
            double q;
            if (!double.TryParse(FsBox.Text.Trim(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out fs)
                || !int.TryParse(TapsBox.Text.Trim(), NumberStyles.Integer,
                    CultureInfo.InvariantCulture, out taps)
                || !double.TryParse(CutoffBox.Text.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out cutoff)
                || !double.TryParse(QBox.Text.Trim(), NumberStyles.Float,
                    CultureInfo.InvariantCulture, out q))
            {
                HintText.Text = "Design failed: fs, cutoff, taps and Q must "
                    + "be numbers.";
                return;
            }
            int mode = Math.Max(0, ModeCombo.SelectedIndex);
            int window = Math.Max(0, WindowCombo.SelectedIndex);
            double[] firTaps = null;
            double[] biquad = null;
            try
            {
                var kind = (WindowKind)window;
                if (mode == 0) firTaps = FirDesign.LowPass(taps, cutoff, fs, kind);
                else if (mode == 1) firTaps = FirDesign.HighPass(taps, cutoff, fs, kind);
                else if (mode == 2) biquad = BiquadDesign.LowPass(cutoff, fs, q);
                else biquad = BiquadDesign.HighPass(cutoff, fs, q);
            }
            catch (ArgumentException ex)
            {
                HintText.Text = "Design failed: " + ex.Message;
                return;
            }
            // Construct the whole sweep before publishing it to the chart or
            // CSV. For extreme valid inputs intermediate frequency arithmetic
            // can overflow; a refused point must not become a partial export.
            var nextFreqs = new double[SweepPoints];
            var nextMagDb = new double[SweepPoints];
            try
            {
                for (int i = 0; i < SweepPoints; i++)
                {
                    double f = fs / 2.0 * i / (SweepPoints - 1);
                    nextFreqs[i] = f;
                    nextMagDb[i] = firTaps != null
                        ? FirDesign.MagnitudeDb(firTaps, fs, f)
                        : BiquadDesign.MagnitudeDb(biquad, fs, f);
                }
            }
            catch (ArgumentException ex)
            {
                HintText.Text = "Response failed: " + ex.Message
                    + " Previous response, CSV and native preview remain unchanged.";
                return;
            }
            ResponseChart.SetParametricData(0, nextFreqs, nextMagDb);
            ResponseChart.ZoomExtents();   // R198: every design refits both axes
            _freqs = nextFreqs; _magDb = nextMagDb;
            double dc = firTaps != null
                ? FirDesign.MagnitudeDb(firTaps, fs, 0.0)
                : BiquadDesign.MagnitudeDb(biquad, fs, 0.0);
            double atCut = firTaps != null
                ? FirDesign.MagnitudeDb(firTaps, fs, cutoff)
                : BiquadDesign.MagnitudeDb(biquad, fs, cutoff);
            double nyq = firTaps != null
                ? FirDesign.MagnitudeDb(firTaps, fs, fs / 2.0)
                : BiquadDesign.MagnitudeDb(biquad, fs, fs / 2.0);
            AnchorText.Text = "DC " + DbText(dc)
                + " · fc " + DbText(atCut)
                + " · Nyquist " + DbText(nyq);
            if (mode <= 1)
            {
                double sum = 0;
                for (int i = 0; i < firTaps.Length; i++) sum += firTaps[i];
                AnchorText.Text = "taps " + firTaps.Length.ToString(
                    CultureInfo.InvariantCulture)
                    + " (sum " + sum.ToString("0.######",
                        CultureInfo.InvariantCulture) + ") · " + AnchorText.Text;
                FormulaText.Text = "MATH box: " + (mode == 0 ? "fir" : "firhp")
                    + "(CH1, " + cutoff.ToString("0.###",
                        CultureInfo.InvariantCulture) + ", "
                    + firTaps.Length.ToString(CultureInfo.InvariantCulture)
                    + ", " + window.ToString(CultureInfo.InvariantCulture) + ")";
                HintText.Text = "FIR designed — the cutoff is the −6.0206 dB "
                    + "half-gain point by construction; the DC gain is "
                    + "exactly 1 (sum-normalized).";
            }
            else
            {
                AnchorText.Text = "b0..a2 " + biquad[0].ToString("0.######",
                    CultureInfo.InvariantCulture) + " / "
                    + biquad[1].ToString("0.######", CultureInfo.InvariantCulture)
                    + " / " + biquad[2].ToString("0.######",
                        CultureInfo.InvariantCulture) + " / "
                    + biquad[3].ToString("0.######", CultureInfo.InvariantCulture)
                    + " / " + biquad[4].ToString("0.######",
                        CultureInfo.InvariantCulture) + " · " + AnchorText.Text;
                FormulaText.Text = "MATH box: bq(CH1, "
                    + (mode == 2 ? 0 : 1) + ", "
                    + cutoff.ToString("0.###", CultureInfo.InvariantCulture)
                    + ", " + q.ToString("0.####", CultureInfo.InvariantCulture)
                    + ")";
                HintText.Text = "Biquad designed — the coefficients are "
                    + "a0-normalized; type the formula into the scope's "
                    + "MATH box to apply the filter to a channel.";
            }
            SummaryText.Text = ModeName(mode) + " · fs "
                + fs.ToString("0.###", CultureInfo.InvariantCulture) + " Hz";
            _previewFreqs = _freqs;
            _previewMagDb = _magDb;
            _previewDescription = ModeName(mode) + " · fs " + fs.ToString("R", CultureInfo.InvariantCulture)
                + " Hz · fc " + cutoff.ToString("R", CultureInfo.InvariantCulture) + " Hz · "
                + (mode <= 1 ? taps.ToString(CultureInfo.InvariantCulture) + " taps · window index "
                    + window.ToString(CultureInfo.InvariantCulture) : "Q " + q.ToString("R", CultureInfo.InvariantCulture));
        }

        private void OnNativePreview(object sender, RoutedEventArgs e)
        {
            if (_previewFreqs == null || _previewMagDb == null || _previewDescription == null)
            {
                HintText.Text = "Compute a successful response before opening the native preview.";
                return;
            }
            try
            {
                var response = new NativeFilterResponse(_previewFreqs, _previewMagDb);
                var preview = new NativeFilterPreviewWindow(response, NativeFilterPreviewSource.FilterDesignerSnapshot,
                    _previewDescription);
                preview.Owner = this;
                preview.BindRefresh(delegate
                {
                    try
                    {
                        var latest = new NativeFilterResponse(_previewFreqs, _previewMagDb);
                        preview.ReplaceSnapshot(latest, NativeFilterPreviewSource.FilterDesignerSnapshot,
                            _previewDescription, true);
                        preview.ReportRefreshSuccess();
                    }
                    catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
                    {
                        preview.ReportRefreshFailure(ex.Message);
                    }
                });
                preview.Closed += delegate { preview.BindRefresh(null); };
                preview.Show();
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException)
            {
                HintText.Text = "Native preview unavailable: " + ex.Message + " The original chart and CSV are unchanged.";
            }
        }

        private static string DbText(double db)
        {
            if (double.IsNegativeInfinity(db))
            {
                return "-inf dB";
            }
            return db.ToString("0.###", CultureInfo.InvariantCulture) + " dB";
        }

        private static string ModeName(int mode)
        {
            if (mode == 1) return "FIR high-pass";
            if (mode == 2) return "IIR biquad low-pass";
            if (mode == 3) return "IIR biquad high-pass";
            return "FIR low-pass";
        }

        private void OnSaveCsv(object sender, RoutedEventArgs e)
        {
            if (_freqs == null || _freqs.Length == 0)
            {
                HintText.Text = "Compute a response first — there is no "
                    + "sweep to save yet.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the filter response",
                Filter = "CSV response (*.csv)|*.csv|All files|*.*",
                FileName = "filter-response-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmss",
                        CultureInfo.InvariantCulture) + ".csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var builder = new System.Text.StringBuilder();
                builder.Append("freq_hz,mag_db\n");
                for (int i = 0; i < _freqs.Length; i++)
                {
                    builder.Append(_freqs[i].ToString("R",
                        CultureInfo.InvariantCulture));
                    builder.Append(',');
                    builder.Append(_magDb[i].ToString("R",
                        CultureInfo.InvariantCulture));
                    builder.Append('\n');
                }
                File.WriteAllText(dialog.FileName, builder.ToString(),
                    new System.Text.UTF8Encoding(true));   // BOM
                HintText.Text = "Response saved: " + dialog.FileName;
            }
            catch (Exception ex)
            {
                HintText.Text = "Response save failed: " + ex.Message;
            }
        }

        private void OnComputeAnalogY3(object sender, RoutedEventArgs e)
        {
            double fc = 1000.0;
            double.TryParse(CutoffBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out fc);
            if (fc <= 1.0) fc = 1000.0;
            AnalogSallenKeyFilterResult res = DspPhaseY1SubLabsEngine.DesignEllipticBesselAndSallenKeyY1(fc);
            ResponseChart.ClearAll();
            ResponseChart.SetParametricData(0, res.FreqHz, res.BesselDb);
            ResponseChart.SetParametricData(1, res.FreqHz, res.EllipticDb);
            ResponseChart.ZoomExtents();
            SummaryText.Text = string.Format(CultureInfo.InvariantCulture,
                "Y3 Sallen-Key E96: R1={0:F0}Ω R2={1:F0}Ω C1={2:F1}nF C2={3:F1}nF",
                res.E96R1Ohms, res.E96R2Ohms, res.E24C1Nf, res.E24C2Nf);
            AnchorText.Text = res.Summary;
            FormulaText.Text = "IEEE Std 181 / IEC 60063 E96+E24 Sallen-Key Active Twin";
            HintText.Text = "Plotted Bessel-Thomson (slot 0) vs Elliptic Cauer (slot 1) with standard E96/E24 hardware values.";
            PhaseX1OfflineVaultAndNotebookEngine.RecordRun("FilterDesigner", "Bessel+Elliptic+E96", "IEEE 181 / IEC 60063", res.E96R1Ohms, res.E24C1Nf, res.Summary);
        }

        private void OnShowFilterDiffY3(object sender, RoutedEventArgs e)
        {
            string diff = PhaseX1OfflineVaultAndNotebookEngine.CompareLastTwoRuns("FilterDesigner");
            AnchorText.Text = diff;
            HintText.Text = "Run History Diff updated from offline LabNotebookStore.";
        }

        private void OnRunFltAb2Remez(object sender, RoutedEventArgs e)
        {
            var res = DspPhaseAB2StandardEngine.RunFilterAndAnalogLadderAb2(41, 0.22, 5.0);
            ResponseChart.ClearAll();
            ResponseChart.SetParametricData(0, res.NormFreq, res.RemezEquirippleMagDb);
            ResponseChart.SetParametricData(1, res.NormFreq, res.AnalogLcWorstCaseDb);
            ResponseChart.ZoomExtents();
            SummaryText.Text = "AB2 Remez vs Analog LC +/-5%";
            AnchorText.Text = res.Summary;
            FormulaText.Text = "Parks-McClellan Equiripple FIR vs 4th-Order LC Ladder Monte Carlo";
            HintText.Text = "Plotted Remez FIR (slot 0) vs Analog LC Ladder Worst-Case (slot 1).";
        }
    }
}
