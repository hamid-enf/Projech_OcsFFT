// R193 (A8): the correlation view window — the UI face of Core's
// CorrelationMath (mirror-verified). The demo pairs are the EXACT
// twins of CorrelationMathTests: the same 64-bit LCG (never Random()),
// the same echo (0.5 × delay-40), the same leading-silence delay (17),
// the same bin-centered tone (1875 Hz = bin 20 of 512 @ 48 kHz). Three
// views: the coeff-normalized cross-correlation function (POSITIVE lag
// = b lags a), the Welch coherence (a signal with itself is exactly 1
// at every bin), and the real cepstrum (an echo peaks at its
// quefrency).

using System;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class CorrelationWindow : Window
    {
        private const double Fs = 48000.0;

        private double[] _xs;
        private double[] _ys;
        private string _xCsvHeader;

        public CorrelationWindow()
        {
            InitializeComponent();
            HintText.Text = "build " + BuildInfo.Id
                + " — pick a pair and a view, then Compute. The delayed "
                + "copy peaks at lag +17 with the value exactly 1; the "
                + "echo pair's cepstrum peaks at quefrency 40; a signal "
                + "with itself reads coherence exactly 1 at every bin.";
            // R198: zoom that sticks + the scope's navigation toolbar (the
            // axis style rides every Compute — it follows the view)
            CorrChart.AutoStickyZoom = true;
            CorrChart.SetAxisAutoRange(true, true);
            CorrZoomBar.Target = CorrChart;
        }

        private void OnCompute(object sender, RoutedEventArgs e)
        {
            int source = Math.Max(0, SourceCombo.SelectedIndex);
            int view = Math.Max(0, ViewCombo.SelectedIndex);
            double[] a;
            double[] b;
            BuildPair(source, out a, out b);
            try
            {
                if (view == 0)
                {
                    CorrelationResult r = CorrelationMath.CrossCorrelation(
                        a, b, 64);
                    _xs = new double[r.Values.Length];
                    for (int i = 0; i < r.Values.Length; i++)
                    {
                        _xs[i] = r.Lags[i];
                    }
                    _ys = r.Values;
                    ChartTitle.Text = "Cross-correlation (normalized) vs lag";
                    CorrChart.SetAxisStyle("Lag (samples)",
                        "Correlation (normalized)",
                        AxisTickStyle.Plain, AxisTickStyle.Plain);
                    _xCsvHeader = "lag,value";
                    int peak = 0;
                    for (int i = 1; i < r.Values.Length; i++)
                    {
                        if (r.Values[i] > r.Values[peak]) peak = i;
                    }
                    StatsText.Text = "peak lag " + r.Lags[peak].ToString(
                        CultureInfo.InvariantCulture)
                        + " · value " + r.Values[peak].ToString("0.######",
                            CultureInfo.InvariantCulture)
                        + " (POSITIVE = b lags a)";
                }
                else if (view == 1)
                {
                    CoherenceResult c = CorrelationMath.Coherence(a, b,
                        Fs, 512, WindowKind.Hann);
                    _xs = c.FrequenciesHz;
                    _ys = c.Values;
                    ChartTitle.Text = "Coherence (0..1) vs f (Hz)";
                    CorrChart.SetAxisStyle("Frequency (Hz)", "Coherence",
                        AxisTickStyle.Si, AxisTickStyle.Plain);
                    _xCsvHeader = "freq_hz,coherence";
                    double mean = 0;
                    for (int i = 0; i < c.Values.Length; i++)
                    {
                        mean += c.Values[i];
                    }
                    mean /= c.Values.Length;
                    StatsText.Text = "mean coherence "
                        + mean.ToString("0.###", CultureInfo.InvariantCulture)
                        + " over " + c.Values.Length.ToString(
                            CultureInfo.InvariantCulture)
                        + " bins · " + c.Averages.ToString(
                            CultureInfo.InvariantCulture)
                        + " averages (bias floor ~1/"
                        + c.Averages.ToString(
                            CultureInfo.InvariantCulture)
                        + "; 1.0 at every bin for a signal with "
                        + "itself)";
                }
                else
                {
                    double[] c = CorrelationMath.Cepstrum(a);
                    int shown = Math.Min(512, c.Length);
                    _xs = new double[shown];
                    _ys = new double[shown];
                    for (int i = 0; i < shown; i++)
                    {
                        _xs[i] = i;
                        _ys[i] = c[i];
                    }
                    ChartTitle.Text = "Real cepstrum vs quefrency (samples)";
                    CorrChart.SetAxisStyle("Quefrency (samples)",
                        "Cepstrum magnitude",
                        AxisTickStyle.Plain, AxisTickStyle.Plain);
                    _xCsvHeader = "quefrency,value";
                    int peak = 8;
                    for (int q = 9; q < shown; q++)
                    {
                        if (c[q] > c[peak]) peak = q;
                    }
                    StatsText.Text = "peak quefrency "
                        + peak.ToString(CultureInfo.InvariantCulture)
                        + " (the echo pair peaks at 40)";
                }
            }
            catch (ArgumentException ex)
            {
                HintText.Text = "Compute failed: " + ex.Message;
                return;
            }
            CorrChart.SetParametricData(0, _xs, _ys);
            CorrChart.ZoomExtents();   // R198: every curve refits both axes
            HintText.Text = SourceName(source) + " — "
                + (view == 0 ? "the correlation function, coeff-normalized"
                    : view == 1 ? "the Welch coherence, 512-sample frames, "
                        + "50% overlap, Hann"
                    : "the real cepstrum, padded to the next power of two")
                + ".";
        }

        /// <summary>The demo pairs — the CorrelationMathTests twins (the
        /// same 64-bit LCG, never Random()).</summary>
        private static void BuildPair(int source, out double[] a,
            out double[] b)
        {
            if (source == 0)
            {
                a = Lcg(4242, 1024);
                b = new double[1024];
                for (int k = 0; k < 1024; k++)
                {
                    b[k] = k >= 40 ? a[k] + 0.5 * a[k - 40] : a[k];
                }
            }
            else if (source == 1)
            {
                a = Lcg(20260926, 2048);
                b = new double[a.Length + 17];
                for (int k = 0; k < a.Length; k++)
                {
                    b[k + 17] = a[k];
                }
            }
            else if (source == 2)
            {
                a = Lcg(20260926, 2048);
                b = Lcg(777, 2048);
            }
            else
            {
                a = new double[4096];
                double[] noise = Lcg(777, 2048);
                b = new double[4096];
                for (int k = 0; k < 4096; k++)
                {
                    a[k] = Math.Cos(2.0 * Math.PI * 1875.0 * k / Fs);
                    b[k] = a[k] + 0.01 * noise[k % 2048];
                }
            }
        }

        private static string SourceName(int source)
        {
            if (source == 1) return "Delayed copy (lag 17)";
            if (source == 2) return "Independent noise pair";
            if (source == 3) return "Tone 1875 Hz + 1% noise";
            return "Echo pair (0.5 × delay-40)";
        }

        /// <summary>The mirror's 64-bit LCG twin (deterministic — never
        /// Random()).</summary>
        private static double[] Lcg(long seed, int count)
        {
            ulong state = (ulong)seed;
            var data = new double[count];
            for (int i = 0; i < count; i++)
            {
                state = unchecked(state * 6364136223846793005UL
                    + 1442695040888963407UL);
                data[i] = (state / (double)ulong.MaxValue) * 2.0 - 1.0;
            }
            return data;
        }

        private void OnSaveCsv(object sender, RoutedEventArgs e)
        {
            if (_xs == null || _xs.Length == 0)
            {
                HintText.Text = "Compute a view first — there is no curve "
                    + "to save yet.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "Save the computed curve",
                Filter = "CSV curve (*.csv)|*.csv|All files|*.*",
                FileName = "correlation-"
                    + DateTime.Now.ToString("yyyyMMdd-HHmmss",
                        CultureInfo.InvariantCulture) + ".csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                var builder = new System.Text.StringBuilder();
                builder.Append(_xCsvHeader).Append('\n');
                for (int i = 0; i < _xs.Length; i++)
                {
                    builder.Append(_xs[i].ToString("R",
                        CultureInfo.InvariantCulture));
                    builder.Append(',');
                    builder.Append(_ys[i].ToString("R",
                        CultureInfo.InvariantCulture));
                    builder.Append('\n');
                }
                File.WriteAllText(dialog.FileName, builder.ToString(),
                    new System.Text.UTF8Encoding(true));   // BOM
                HintText.Text = "Curve saved: " + dialog.FileName;
            }
            catch (Exception ex)
            {
                HintText.Text = "Curve save failed: " + ex.Message;
            }
        }

        private void OnRunCorrAuditZ3(object sender, RoutedEventArgs e)
        {
            bool twin = CorrTwinCheck == null || CorrTwinCheck.IsChecked == true;
            bool fault = CorrFaultCheck != null && CorrFaultCheck.IsChecked == true;
            string audit = Enf.OcsFFT.Core.Signals.PhaseZ3OfflineBenchAndScpiEngine.RunBenchStandardAudit("Correlation", twin, fault, 0.96, 1.25);
            StatsText.Text = audit;
            HintText.Text = "IEEE MSC Coherence Audit recorded to Offline Lab Notebook.";
        }

        private void OnRunCorrAc2Matched(object sender, RoutedEventArgs e)
        {
            Enf.OcsFFT.Core.Signals.WaveletDenoiseAndMatchedAc2Result res = Enf.OcsFFT.Core.Signals.DspPhaseAC2Engine.RunWaveletDenoiseAndMatchedAc2(0.32, 16.0);
            CorrChart.ClearAll();
            CorrChart.SetParametricData(0, res.SampleAxis, res.MatchedFilterPeakOut);
            CorrChart.SetParametricData(1, res.SampleAxis, res.SavitzkyGolayOut);
            CorrChart.ZoomExtents();
            StatsText.Text = res.Summary;
            HintText.Text = "AC2 Matched-Filter SNR Gain & Savitzky-Golay Peak Preservation plotted.";
        }
    }
}
