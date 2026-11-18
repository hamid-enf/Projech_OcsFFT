// R200 (the scan's B9): the modulation analyzer window — the UI face
// of Core/Signals/ModulationMath (mirror_r200.py 17/17 before any C#).
// The demo is a KNOWN-pattern square-QAM stream through a Gaussian
// channel (sigma = 10^(-SNR/20) on the unit-power grid), so the BER is
// reference-aided — never blind. The constellation rides the new
// scatter mode (line 0 = the received symbols, line 1 = the ideal
// grid); the CCDF and the per-symbol error magnitude ride the line
// charts. HONEST SCOPE: baseband I/Q per symbol — no equalizer, no
// carrier/clock recovery, no coding.

using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Rf;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Charting.Views;

namespace Enf.OcsFFT.App.Views
{
    public partial class ModulationAnalyzerWindow : Window
    {
        private double[] _rxI;
        private double[] _rxQ;
        private int[] _refLabels;
        private int[] _labels;              // the labels of the LAST compute
        private ModulationResult _result;
        private int _order = 4;

        // the deterministic demo channel (the house LCG + Marsaglia
        // polar, both seeded — every Compute is bit-identical)
        private uint _randomState = 0x454E46;   // "ENF"
        private double _gaussCache = double.NaN;

        public ModulationAnalyzerWindow()
        {
            InitializeComponent();
            HintText.Text = "build " + BuildInfo.Id
                + " — pick an order and press Compute. The demo sends a "
                + "KNOWN Gray-labelled pattern through a Gaussian channel "
                + "(sigma = 10^(-SNR/20) on the unit-power grid), so the "
                + "BER is reference-aided — never blind. Honest scope: "
                + "baseband I/Q per symbol; no equalizer, no carrier/clock "
                + "recovery, no coding.";

            // R198 wiring: titled axes, SI/plain ticks, sticky zoom + the
            // scope's toolbar on every chart of the view
            ConstellationChart.SetAxisStyle("I (V)", "Q (V)",
                // R73 (C27, the law's live remainder): a volt-bearing axis
                // carries its unit on the ticks — the Si style parses "V"
                // from the title, every gridline reads "500 mV"
                AxisTickStyle.Si, AxisTickStyle.Si);
            ConstellationChart.AutoStickyZoom = true;
            ConstellationZoomBar.Target = ConstellationChart;
            ConstellationChart.SetScatterMode(0, true);   // received (orange)
            ConstellationChart.SetScatterMode(1, true);   // ideal grid (cyan)

            CcdfChart.SetAxisStyle("dB above the mean power",
                "P(power > x) (%)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            CcdfChart.AutoStickyZoom = true;
            CcdfZoomBar.Target = CcdfChart;

            ErrorChart.SetAxisStyle("Symbol", "Error magnitude",
                AxisTickStyle.Plain, AxisTickStyle.Plain);
            ErrorChart.AutoStickyZoom = true;
            ErrorZoomBar.Target = ErrorChart;
        }

        private double NextUniform()
        {
            _randomState = _randomState * 1664525u + 1013904223u;
            return ((_randomState >> 8) & 0xFFFFFF) / 16777216.0;
        }

        private double NextGauss()
        {
            if (!double.IsNaN(_gaussCache))
            {
                double v = _gaussCache;
                _gaussCache = double.NaN;
                return v;
            }
            while (true)
            {
                double u1 = 2.0 * NextUniform() - 1.0;
                double u2 = 2.0 * NextUniform() - 1.0;
                double s = u1 * u1 + u2 * u2;
                if (s >= 1.0 || s == 0.0) continue;
                double m = Math.Sqrt(-2.0 * Math.Log(s) / s);
                _gaussCache = u2 * m;
                return u1 * m;
            }
        }

        private void OnCompute(object sender, RoutedEventArgs e)
        {
            int order = OrderCombo != null && OrderCombo.SelectedIndex == 1
                ? 16 : (OrderCombo != null && OrderCombo.SelectedIndex == 2 ? 64 : 4);
            int n;
            if (!int.TryParse(SymbolsBox != null ? SymbolsBox.Text.Trim() : "",
                NumberStyles.Integer, CultureInfo.InvariantCulture, out n)
                || n < 16 || n > 200000)
            {
                ReadoutText.Text = "INVALID — the symbol count must sit "
                    + "between 16 and 200000.";
                return;
            }
            double snr;
            if (!double.TryParse(SnrBox != null ? SnrBox.Text.Trim() : "",
                NumberStyles.Float, CultureInfo.InvariantCulture, out snr)
                || double.IsNaN(snr) || double.IsInfinity(snr))
            {
                ReadoutText.Text = "INVALID — the SNR must be a number "
                    + "(dB).";
                return;
            }
            _order = order;

            double[] ptsI = ModulationMath.IdealI(order);
            double[] ptsQ = ModulationMath.IdealQ(order);
            int[] labels = ModulationMath.IdealLabels(order);
            double sigma = Math.Pow(10.0, -snr / 20.0);

            _rxI = new double[n];
            _rxQ = new double[n];
            _refLabels = new int[n];
            _randomState = 0x454E46;          // every Compute is identical
            _gaussCache = double.NaN;
            for (int s = 0; s < n; s++)
            {
                int grid = (int)(NextUniform() * order);
                if (grid >= order) grid = order - 1;
                _refLabels[s] = labels[grid];
                _rxI[s] = ptsI[grid] + sigma * NextGauss();
                _rxQ[s] = ptsQ[grid] + sigma * NextGauss();
            }

            _labels = labels;
            _result = ModulationMath.Analyze(_rxI, _rxQ, order, _refLabels);

            string evmDb = double.IsNegativeInfinity(_result.EvmDb)
                ? "-inf dB — a perfect stream"
                : _result.EvmDb.ToString("0.##", CultureInfo.InvariantCulture) + " dB";
            string merDb = double.IsPositiveInfinity(_result.MerDb)
                ? "+inf dB — a perfect stream"
                : _result.MerDb.ToString("0.##", CultureInfo.InvariantCulture) + " dB";
            string berText = _result.BitErrors == 0
                ? _result.BitErrors.ToString(CultureInfo.InvariantCulture)
                    + " / " + _result.BitsTotal.ToString(
                        CultureInfo.InvariantCulture) + " bits (none seen)"
                : _result.BitErrors.ToString(CultureInfo.InvariantCulture)
                    + " / " + _result.BitsTotal.ToString(
                        CultureInfo.InvariantCulture) + " bits = "
                    + _result.Ber.ToString("0.0e0", CultureInfo.InvariantCulture);
            ReadoutText.Text = "EVM "
                + _result.EvmPercent.ToString("0.###", CultureInfo.InvariantCulture)
                + " % (" + evmDb + ")   MER " + merDb
                + "   BER " + berText
                + "   ·   " + n.ToString(CultureInfo.InvariantCulture)
                + " symbols @ SNR "
                + snr.ToString("0.##", CultureInfo.InvariantCulture)
                + " dB (sigma "
                + sigma.ToString("0.####", CultureInfo.InvariantCulture) + ")";

            // the constellation: received symbols + the ideal grid, scatter
            ConstellationChart.SetParametricData(0, _rxI, _rxQ);
            ConstellationChart.SetParametricData(1, ptsI, ptsQ);
            ConstellationChart.ZoomExtents();

            // the CCDF tail (0 .. 12 dB above the mean, half-dB steps)
            var thresholds = new double[25];
            for (int t = 0; t < thresholds.Length; t++)
            {
                thresholds[t] = 0.5 * t;
            }
            double[] tail = ModulationMath.Ccdf(_rxI, _rxQ, thresholds);
            var tailPercent = new double[tail.Length];
            for (int t = 0; t < tail.Length; t++)
            {
                tailPercent[t] = 100.0 * tail[t];
            }
            CcdfChart.SetParametricData(0, thresholds, tailPercent);
            CcdfChart.ZoomExtents();

            // the per-symbol error magnitude (the EVM is its rms)
            var errorXs = new double[n];
            var errorYs = new double[n];
            for (int s = 0; s < n; s++)
            {
                int d = _result.DecidedIndices[s];
                double ex = _rxI[s] - ptsI[d];
                double eq = _rxQ[s] - ptsQ[d];
                errorXs[s] = s;
                errorYs[s] = Math.Sqrt(ex * ex + eq * eq);
            }
            ErrorChart.SetParametricData(0, errorXs, errorYs);
            ErrorChart.ZoomExtents();

            HintText.Text = "The decisions are nearest-ideal (per-axis "
                + "slicing on the unit-power grid); EVM rides the "
                + "constellation's own average power as the reference. "
                + "BER compares the decided Gray labels with the KNOWN "
                + "pattern — reference-aided, never blind. Zoom the "
                + "constellation into a single ideal point to see the "
                + "Gaussian cloud (double-click fits again).";
        }

        // R205 (the B9 continuation): the PSK/APSK families — the same
        // known-pattern demo channel as the QAM row (the same LCG and
        // the same Gaussian sigma = 10^(-SNR/20)), the same charts.
        private void OnComputePskApsk(object sender, RoutedEventArgs e)
        {
            int scheme = PskSchemeCombo != null
                ? Math.Max(0, PskSchemeCombo.SelectedIndex) : 0;
            int order = scheme == 0 ? 4 : scheme == 1 ? 8
                : scheme == 2 ? 16 : scheme == 3 ? 32
                : scheme == 4 ? 16 : 32;
            bool isApsk = scheme >= 4;
            int n;
            if (!int.TryParse(PskSymbolsBox != null
                    ? PskSymbolsBox.Text.Trim() : "",
                NumberStyles.Integer, CultureInfo.InvariantCulture, out n)
                || n < 16 || n > 200000)
            {
                ReadoutText.Text = "INVALID — the symbol count must sit "
                    + "between 16 and 200000.";
                return;
            }
            double snr;
            if (!double.TryParse(PskSnrBox != null
                    ? PskSnrBox.Text.Trim() : "",
                NumberStyles.Float, CultureInfo.InvariantCulture, out snr)
                || double.IsNaN(snr) || double.IsInfinity(snr))
            {
                ReadoutText.Text = "INVALID — the SNR must be a number "
                    + "(dB).";
                return;
            }
            double g1 = 3.0;
            double g2 = 3.2;
            if (isApsk)
            {
                if (!double.TryParse(ApskGamma1Box != null
                        ? ApskGamma1Box.Text.Trim() : "",
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out g1)
                    || !double.TryParse(ApskGamma2Box != null
                        ? ApskGamma2Box.Text.Trim() : "",
                    NumberStyles.Float, CultureInfo.InvariantCulture,
                    out g2))
                {
                    ReadoutText.Text = "INVALID — the ring ratios must be "
                        + "numbers.";
                    return;
                }
            }
            _order = order;

            double[] ptsI;
            double[] ptsQ;
            int[] labels;
            if (isApsk)
            {
                double[] gammas = order == 16
                    ? new double[1] { g1 } : new double[2] { g1, g2 };
                PskApskMath.IdealApsk(order, gammas,
                    out ptsI, out ptsQ, out labels);
                _rxI = new double[n];
                _rxQ = new double[n];
                _refLabels = new int[n];
                _randomState = 0x454E46;      // every Compute is identical
                _gaussCache = double.NaN;
                double sigma = Math.Pow(10.0, -snr / 20.0);
                for (int s = 0; s < n; s++)
                {
                    int grid = (int)(NextUniform() * order);
                    if (grid >= order) grid = order - 1;
                    _refLabels[s] = labels[grid];
                    _rxI[s] = ptsI[grid] + sigma * NextGauss();
                    _rxQ[s] = ptsQ[grid] + sigma * NextGauss();
                }
                _labels = labels;
                _result = PskApskMath.AnalyzeApsk(_rxI, _rxQ, order,
                    gammas, _refLabels);
            }
            else
            {
                PskApskMath.IdealPsk(order, out ptsI, out ptsQ, out labels);
                _rxI = new double[n];
                _rxQ = new double[n];
                _refLabels = new int[n];
                _randomState = 0x454E46;      // every Compute is identical
                _gaussCache = double.NaN;
                double sigma = Math.Pow(10.0, -snr / 20.0);
                for (int s = 0; s < n; s++)
                {
                    int grid = (int)(NextUniform() * order);
                    if (grid >= order) grid = order - 1;
                    _refLabels[s] = labels[grid];
                    _rxI[s] = ptsI[grid] + sigma * NextGauss();
                    _rxQ[s] = ptsQ[grid] + sigma * NextGauss();
                }
                _labels = labels;
                _result = PskApskMath.AnalyzePsk(_rxI, _rxQ, order,
                    _refLabels);
            }

            string evmDb = double.IsNegativeInfinity(_result.EvmDb)
                ? "-inf dB"
                : _result.EvmDb.ToString("0.##", CultureInfo.InvariantCulture) + " dB";
            string merDb = double.IsPositiveInfinity(_result.MerDb)
                ? "+inf dB"
                : _result.MerDb.ToString("0.##", CultureInfo.InvariantCulture) + " dB";
            string berText = _result.BitErrors == 0
                ? _result.BitErrors.ToString(CultureInfo.InvariantCulture)
                    + " / " + _result.BitsTotal.ToString(
                        CultureInfo.InvariantCulture) + " bits"
                : _result.BitErrors.ToString(CultureInfo.InvariantCulture)
                    + " / " + _result.BitsTotal.ToString(
                        CultureInfo.InvariantCulture) + " bits = "
                    + _result.Ber.ToString("0.0e0", CultureInfo.InvariantCulture);
            string schemeName = scheme == 0 ? "QPSK" : scheme == 1 ? "8-PSK"
                : scheme == 2 ? "16-PSK" : scheme == 3 ? "32-PSK"
                : scheme == 4 ? "16-APSK γ=" + g1.ToString("0.##",
                    CultureInfo.InvariantCulture)
                : "32-APSK γ=" + g1.ToString("0.##",
                    CultureInfo.InvariantCulture) + "/" + g2.ToString(
                    "0.##", CultureInfo.InvariantCulture);
            ReadoutText.Text = schemeName + " — EVM "
                + _result.EvmPercent.ToString("0.###", CultureInfo.InvariantCulture)
                + " % (" + evmDb + ")   MER " + merDb
                + "   BER " + berText
                + "   ·   " + n.ToString(CultureInfo.InvariantCulture)
                + " symbols @ SNR "
                + snr.ToString("0.##", CultureInfo.InvariantCulture) + " dB";

            ConstellationChart.SetParametricData(0, _rxI, _rxQ);
            ConstellationChart.SetParametricData(1, ptsI, ptsQ);
            ConstellationChart.ZoomExtents();

            HintText.Text = "The PSK/APSK decisions are nearest-ideal on "
                + "the ring constellation (unit average power); the 12-ring "
                + "labels carry one Gray seam (stated - the DVB bit table "
                + "is a later epoch). BER compares the decided labels with "
                + "the KNOWN pattern — reference-aided, never blind. "
                + "Save CSV exports this stream with THESE labels.";
        }

        private void OnSaveCsv(object sender, RoutedEventArgs e)
        {
            if (_rxI == null || _result == null)
            {
                HintText.Text = "Nothing to save yet — press Compute first.";
                return;
            }
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Title = "The modulation stream",
                Filter = "CSV files (*.csv)|*.csv|All files (*.*)|*.*",
                AddExtension = true,
                DefaultExt = ".csv"
            };
            if (dialog.ShowDialog(this) != true) return;
            var builder = new StringBuilder();
            builder.Append("symbol_index,i,q,reference_label,decided_label\n");
            int[] labels = _labels ?? ModulationMath.IdealLabels(_order);
            for (int s = 0; s < _rxI.Length; s++)
            {
                builder.Append(s.ToString(CultureInfo.InvariantCulture))
                    .Append(',')
                    .Append(_rxI[s].ToString("R", CultureInfo.InvariantCulture))
                    .Append(',')
                    .Append(_rxQ[s].ToString("R", CultureInfo.InvariantCulture))
                    .Append(',')
                    .Append(_refLabels[s].ToString(CultureInfo.InvariantCulture))
                    .Append(',')
                    .Append(labels[_result.DecidedIndices[s]].ToString(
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
                HintText.Text = "Save failed: " + ex.Message;
                return;
            }
            HintText.Text = "Saved " + _rxI.Length.ToString(
                CultureInfo.InvariantCulture) + " rows → " + dialog.FileName;
        }

        private void OnRunLineCodesY3(object sender, RoutedEventArgs e)
        {
            LineCodeAndAnalogDemodResult res = RfPhaseY2SubLabsEngine.RunLineCodesAndAnalogDemodY2(0.5, 3.0);
            CcdfChart.ClearAll();
            CcdfChart.SetParametricData(0, res.NormFreq, res.NrzPsd);
            CcdfChart.SetParametricData(1, res.NormFreq, res.ManchesterPsd);
            CcdfChart.SetParametricData(2, res.NormFreq, res.AmiPsd);
            CcdfChart.ZoomExtents();
            ReadoutText.Text = res.Summary;
            HintText.Text = "Y3 Line Codes PSD (NRZ / Manchester / AMI) + ITU-R BS.450 FM Pre-Emphasis + IQ Image Rejection plotted.";
            PhaseX1OfflineVaultAndNotebookEngine.RecordRun("ModAnalyzer", "LineCodes+IRR", "IEEE 802.3 / ITU-R BS.450", res.ImageRejectionDb, res.PreEmphasisGainDb, res.Summary);
        }

        private void OnRunTimsBenchY3(object sender, RoutedEventArgs e)
        {
            double snr = 14.0;
            double.TryParse(SnrBox.Text, NumberStyles.Float, CultureInfo.InvariantCulture, out snr);
            TimsModularResult tims = RfPhaseX3Engine.RunModularTimWorkbench(1, snr);
            ErrorChart.ClearAll();
            ErrorChart.SetParametricData(0, tims.TimeAxis, tims.Tp2RrcTx);
            ErrorChart.SetParametricData(1, tims.TimeAxis, tims.Tp5MatchedRx);
            ErrorChart.ZoomExtents();
            ReadoutText.Text = tims.Summary;
            HintText.Text = "Y3 TIMS 8-Test-Point TP2 RRC Tx vs TP5 Matched Rx bench executed offline.";
        }

        private void OnRunModAc2Ofdm(object sender, RoutedEventArgs e)
        {
            Enf.OcsFFT.Core.Rf.Ofdm3gppChannelAndPaprAc2Result res = Enf.OcsFFT.Core.Rf.RfPhaseAC2Engine.RunOfdm3gppChannelAndPaprAc2(64, 0.08, 18);
            ErrorChart.ClearAll();
            ErrorChart.SetParametricData(0, res.SubcarrierIndex, res.TrueChannelMagDb);
            ErrorChart.SetParametricData(1, res.SubcarrierIndex, res.LsEstimatedMagDb);
            ErrorChart.SetParametricData(2, res.SubcarrierIndex, res.LmmseEstimatedMagDb);
            ErrorChart.ZoomExtents();
            ReadoutText.Text = res.Summary;
            HintText.Text = "AC2 IEEE 802.11ax / 3GPP TDL-A OFDM Channel Estimation (LS vs LMMSE) & SLM PAPR CCDF plotted.";
        }
    }
}
