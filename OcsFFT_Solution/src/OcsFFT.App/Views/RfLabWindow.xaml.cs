// =====================================================================
// ENF OcsFFT — App / Views / RfLabWindow.xaml.cs
// ---------------------------------------------------------------------
// Comprehensive Multi-Tier RF Engineering & Research Workbench:
//   Tab 1 [Diploma/Assoc]: Transmission Line, VSWR, RL, Z_in(l), Smith Chart
//   Tab 2 [Diploma/BSc]:   Impedance Matching Studio (LC / Stub / λ/4)
//   Tab 3 [BSc/MSc]:       2-Port S-Params, Touchstone, TDR, ABCD De-Embed,
//                          Rollett Stability K & MAG/MSG (Core.Rf)
//   Tab 4 [BSc/MSc]:       Link Budget (Friis/TwoRay/LogDist) + Cascade NF/IIP3
//   Tab 5 [MSc/PhD]:       IQ Modulation + Saleh PA + OBW/ACPR + Scope IQ + DAC
//   Tab 6 [MSc/PhD]:       Phased Array Beamforming (ULA) & MIMO Capacity
//   Tab 7 [PhD/Postdoc]:   MUSIC/Capon DOA, LFM Radar Range-Doppler, PA DPD
// Compatible with .NET Framework 4.7.2 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.App.Dialogs;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core;
using Enf.OcsFFT.Core.Audio;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Rf;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;
using Microsoft.Win32;
using IOPath = System.IO.Path;

namespace Enf.OcsFFT.App.Views
{
    public partial class RfLabWindow : Window
    {
        /// <summary>Ask the workbench shell to open its independent, single-instance VNA instrument.</summary>
        public event EventHandler OpenRfVnaRequested;

        private readonly bool[] _tabInit = new bool[8];
        private const double RfParametersPaneMinWidth = 320.0;
        private bool _paramsExpanded = true;
        private bool _refExpanded = false;
        private volatile bool _dacBusy;
        private bool _rfDacStarted;
        private ScopeTapHub.Tap _scopeIqTap;

        private TransmissionLineResult _txRes;
        private ImpedanceMatchResult _matchRes;
        private SParameterSet _sparamSet;
        private TwoPortStabilityResult _stabRes;
        private TdrResult _tdrRes;
        private LinkBudgetResult _linkRes;
        private RfIqChainResult _modRes;
        private PhasedArrayResult _arrRes;
        private DoaMusicResult _doaRes;
        private RadarRangeDopplerResult _radarRes;
        private DpdLinearizationResult _dpdRes;
        private readonly NativeLinePlot RfSparamChart = new NativeLinePlot();

        public RfLabWindow()
        {
            InitializeComponent();
            UpdateRfTierPresentation(0);
            Closed += delegate
            {
                if (_scopeIqTap != null) { _scopeIqTap.Dispose(); _scopeIqTap = null; }
                if (_fdtdAnimTimerAh0 != null) _fdtdAnimTimerAh0.Stop();
                if (_rfAdvSearchTimer != null) _rfAdvSearchTimer.Stop();
            };
            if (RfVnaSparamHost != null) RfVnaSparamHost.HostContent = RfSparamChart;
            SetupAllCharts();

            RfTabs.AddHandler(UIElement.PreviewMouseWheelEvent, new MouseWheelEventHandler(OnPreviewWheelForward), true);

            RfTouchstoneBox.Text =
                "# MHz S RI R 50\n"
                + "500   0.82 -0.18   0.11  0.04   0.11  0.04   0.78 -0.15\n"
                + "1000  0.65 -0.32   0.26  0.05   0.26  0.05   0.62 -0.28\n"
                + "1500  0.32 -0.38   0.58  0.02   0.58  0.02   0.30 -0.35\n"
                + "2000  0.11 -0.12   0.86 -0.12   0.86 -0.12   0.12 -0.10\n"
                + "2450  0.08  0.05   0.89 -0.24   0.89 -0.24   0.09  0.04\n"
                + "3000  0.22  0.24   0.64 -0.38   0.64 -0.38   0.24  0.22\n"
                + "4000  0.58  0.34   0.28 -0.42   0.28 -0.42   0.55  0.31\n"
                + "5000  0.79  0.18   0.12 -0.30   0.12 -0.30   0.76  0.16\n";

            UpdateReferenceCard(0);
            RunTxLineSim();
            _tabInit[0] = true;
            AnnounceRf("Tab 1 (Transmission Line & Smith Chart) ready");
        }

        private void SetupAllCharts()
        {
            SetupChart(TxSwrChart, "Distance from Load (z/λ)", "Normalized |V(z)| / |I(z)|", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(MatchSweepChart, "Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
            SetupChart(RfSparamChart, "Frequency (Hz)", "Magnitude (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
            SetupChart(LinkDistChart, "Distance (km)", "Level (dBm) / SNR (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(LinkIm3Chart, "Input Power Pin (dBm)", "Output Power Pout (dBm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(RfConstChart, "In-Phase (I)", "Quadrature (Q)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(RfModSpecChart, "Baseband Offset (Hz)", "PSD (dBm/Hz)", AxisTickStyle.Si, AxisTickStyle.Plain);
            SetupChart(ArrPatChart, "Angle θ (deg)", "Normalized Array Factor (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(MimoCapChart, "SNR (dB)", "Spectral Efficiency (bps/Hz)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(PhdTopChart, "Angle / Freq", "Magnitude (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(PhdBotChart, "Index / Envelope", "Value", AxisTickStyle.Plain, AxisTickStyle.Plain);
            InitializeRfAdvCharts();
        }

        private static void SetupChart(NativeLinePlot chart, string xTitle, string yTitle, AxisTickStyle xTick, AxisTickStyle yTick)
        {
            chart.SetAxisStyle(xTitle, yTitle, xTick, yTick);
            chart.AutoStickyZoom = true;
            chart.EnableMouseDragPan = true;
            chart.IsOverviewVisible = false;
        }

        private void AnnounceRf(string msg)
        {
            string stamp = DateTime.Now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
            if (RfStatusBadge != null) RfStatusBadge.Text = "Updated @ " + stamp;
            if (RfHintText != null && !string.IsNullOrEmpty(msg)) RfHintText.Text = "[" + stamp + "] " + msg;
        }

        private void OnPreviewWheelForward(object sender, MouseWheelEventArgs e)
        {
            var dep = e.OriginalSource as DependencyObject;
            DependencyObject cur = dep;
            TextBox tb = null;
            while (cur != null)
            {
                if (cur is TextBox found) { tb = found; break; }
                cur = VisualTreeHelper.GetParent(cur);
            }
            if (tb != null && tb.IsReadOnly)
            {
                cur = VisualTreeHelper.GetParent(tb);
                while (cur != null)
                {
                    if (cur is ScrollViewer sv)
                    {
                        bool atTop = tb.VerticalOffset <= 0.5 && e.Delta > 0;
                        bool atBot = (tb.VerticalOffset + tb.ViewportHeight >= tb.ExtentHeight - 0.5) && e.Delta < 0;
                        bool noScroll = tb.ExtentHeight <= tb.ViewportHeight + 1.0;
                        if (noScroll || atTop || atBot)
                        {
                            sv.ScrollToVerticalOffset(sv.VerticalOffset - e.Delta * 0.45);
                            e.Handled = true;
                        }
                        break;
                    }
                    cur = VisualTreeHelper.GetParent(cur);
                }
            }
        }

        // ---- Top Bar: Docks, Tiers, Lazy Tabs, Exports ----
        private void OnRfToggleParamsDock(object sender, RoutedEventArgs e)
        {
            SetRfParametersExpanded(RfToggleParamsBtn != null && RfToggleParamsBtn.IsChecked == true);
        }

        private void SetRfParametersExpanded(bool expanded)
        {
            _paramsExpanded = expanded;
            if (RfToggleParamsBtn != null)
            {
                RfToggleParamsBtn.IsChecked = expanded;
                RfToggleParamsBtn.Content = expanded ? "◀ Parameters" : "Parameters ▶";
            }
            ApplyCollapseToTabs(RfTabs, expanded);
        }

        private static void ApplyCollapseToTabs(DependencyObject root, bool expanded)
        {
            if (root == null) return;
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject ch = VisualTreeHelper.GetChild(root, i);
                if (ch is Grid g && g.ColumnDefinitions.Count >= 2)
                {
                    FrameworkElement parametersPane = null;
                    FrameworkElement splitter = null;
                    foreach (UIElement el in g.Children)
                    {
                        if (el is ScrollViewer s && Grid.GetColumn(s) == 0) parametersPane = s;
                        else if (el is FrameworkElement fe && fe.Name == "RfAdvParametersPane"
                                 && Grid.GetColumn(fe) == 0) parametersPane = fe;
                        else if (el is GridSplitter gs && Grid.GetColumn(gs) == 1) splitter = gs;
                    }
                    if (parametersPane != null)
                    {
                        ColumnDefinition c0 = g.ColumnDefinitions[0];
                        if (expanded)
                        {
                            if (!(c0.Tag is GridLength)) c0.Tag = c0.Width;
                            c0.MinWidth = RfParametersPaneMinWidth;
                            c0.Width = (GridLength)c0.Tag;
                            parametersPane.Visibility = Visibility.Visible;
                            if (splitter != null) splitter.Visibility = Visibility.Visible;
                        }
                        else
                        {
                            if (c0.Width.Value > 0.0) c0.Tag = c0.Width;
                            c0.MinWidth = 0.0;
                            c0.Width = new GridLength(0.0);
                            parametersPane.Visibility = Visibility.Collapsed;
                            if (splitter != null) splitter.Visibility = Visibility.Collapsed;
                        }
                    }
                }
                ApplyCollapseToTabs(ch, expanded);
            }
        }

        private void OnRfToggleRefDock(object sender, RoutedEventArgs e)
        {
            _refExpanded = RfToggleRefBtn != null && RfToggleRefBtn.IsChecked == true;
            SetRefDockVisible(_refExpanded);
        }

        private void OnRfCloseRefDock(object sender, RoutedEventArgs e)
        {
            _refExpanded = false;
            if (RfToggleRefBtn != null) RfToggleRefBtn.IsChecked = false;
            SetRefDockVisible(false);
        }

        private void SetRefDockVisible(bool visible)
        {
            if (RfRefDock != null) RfRefDock.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (RfRefSplitter != null) RfRefSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (RfRefDockCol != null) RfRefDockCol.Width = visible ? new GridLength(285.0) : new GridLength(0.0);
        }

        private static string GetRfTierCode(int tier)
        {
            switch (tier)
            {
                case 1: return "D";
                case 2: return "B";
                case 3: return "M";
                case 4: return "P";
                default: return "";
            }
        }

        private static bool HasRfTierCode(object tag, string code)
        {
            if (string.IsNullOrWhiteSpace(code)) return true;
            string codes = Convert.ToString(tag, CultureInfo.InvariantCulture) ?? "";
            string[] values = codes.Split(',');
            for (int i = 0; i < values.Length; i++)
                if (string.Equals(values[i].Trim(), code, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static int GetRfPrimaryTabForTier(int tier)
        {
            switch (tier)
            {
                case 1: return 0;
                case 2: return 2;
                case 3: return 4;
                case 4: return 6;
                default: return 0;
            }
        }

        private int CountRfTierModules(string code)
        {
            if (string.IsNullOrWhiteSpace(code) || RfAdvModeCombo == null)
                return RfAdvModeCombo == null ? 0 : RfAdvModeCombo.Items.Count;

            int count = 0;
            for (int i = 0; i < RfAdvModeCombo.Items.Count; i++)
            {
                var item = RfAdvModeCombo.Items[i] as ComboBoxItem;
                if (item != null && HasRfTierCode(item.Tag, code)) count++;
            }
            return count;
        }

        private int CountRfTierWorkspaces(string code)
        {
            if (string.IsNullOrWhiteSpace(code) || RfTabs == null)
                return RfTabs == null ? 0 : Math.Max(0, RfTabs.Items.Count - 1);

            int count = 0;
            for (int i = 0; i < RfTabs.Items.Count; i++)
            {
                if (i == 7) continue; // The shared Advanced catalog is available on every path.
                var tab = RfTabs.Items[i] as TabItem;
                if (tab != null && HasRfTierCode(tab.Tag, code)) count++;
            }
            return count;
        }

        private static string GetRfTierFocus(int tier)
        {
            switch (tier)
            {
                case 1: return "foundations & matching";
                case 2: return "RF core, measurement & link budgets";
                case 3: return "microwave, IQ & array systems";
                case 4: return "research, radar & implementation";
                default: return "full laboratory";
            }
        }

        private static string GetRfTierRoute(int tier)
        {
            switch (tier)
            {
                case 1:
                    return "PATH  Foundations (Γ, VSWR) → Tx-Line & Smith → L/C and stub matching → slotted-line measurement  |  CHECKPOINT  Recover ZL and justify the match.";
                case 2:
                    return "PATH  Network matching → S-parameters & SOLT calibration → link / cascade budget → validate a 2-port design  |  CHECKPOINT  Explain S-parameter and margin trade-offs.";
                case 3:
                    return "PATH  Stability & noise → IQ / coded links → phased array & MIMO → robustness analysis  |  CHECKPOINT  Balance EVM, gain, capacity and robustness.";
                case 4:
                    return "PATH  Form a radar / DOA question → array or full-wave model → PA / DPD study → standards & export  |  CHECKPOINT  Document assumptions and independent validation.";
                default:
                    return "Choose a level for a recommended sequence; all workspaces and modules remain available under All levels.";
            }
        }

        private void UpdateRfTierPresentation(int tier)
        {
            string code = GetRfTierCode(tier);
            int workspaces = CountRfTierWorkspaces(code);
            int modules = CountRfTierModules(code);
            string summary = tier <= 0
                ? string.Format(CultureInfo.InvariantCulture, "All levels · {0} workspaces · {1} RF modules",
                    RfTabs == null ? 0 : RfTabs.Items.Count, modules)
                : string.Format(CultureInfo.InvariantCulture,
                    "{0} · {1} · {2} core workspaces · {3} curated modules",
                    tier == 1 ? "Diploma / Associate" : (tier == 2 ? "B.Sc." : (tier == 3 ? "M.Sc." : "Ph.D. / Industry")),
                    GetRfTierFocus(tier), workspaces, modules);
            string route = GetRfTierRoute(tier);
            if (RfTierSummaryText != null) RfTierSummaryText.Text = summary;
            if (RfTierRouteText != null)
            {
                RfTierRouteText.Text = route;
                RfTierRouteText.ToolTip = route;
            }
        }

        private void OnRfTierChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || RfTierCombo == null || RfTabs == null) return;
            int tier = Math.Max(0, Math.Min(4, RfTierCombo.SelectedIndex));
            string code = GetRfTierCode(tier);
            int currentTab = RfTabs.SelectedIndex;
            bool stayInCatalog = currentTab == 7;

            for (int i = 0; i < RfTabs.Items.Count; i++)
            {
                var tab = RfTabs.Items[i] as TabItem;
                if (tab != null)
                    tab.Visibility = HasRfTierCode(tab.Tag, code) ? Visibility.Visible : Visibility.Collapsed;
            }

            if (RfAdvTierCombo != null && RfAdvTierCombo.SelectedIndex != tier)
                RfAdvTierCombo.SelectedIndex = tier;

            int targetTab = tier == 0 && currentTab >= 0 && currentTab < RfTabs.Items.Count
                ? currentTab : (stayInCatalog ? 7 : GetRfPrimaryTabForTier(tier));
            if (targetTab < 0 || targetTab >= RfTabs.Items.Count)
                targetTab = GetRfPrimaryTabForTier(tier);
            if (RfTabs.SelectedIndex != targetTab) RfTabs.SelectedIndex = targetTab;

            UpdateReferenceCard(RfTabs.SelectedIndex);
            UpdateRfTierPresentation(tier);
        }

        private void OnRfTabSelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || RfTabs == null || e.Source != RfTabs) return;
            int idx = RfTabs.SelectedIndex;
            if (idx < 0 || idx >= _tabInit.Length) return;
            if (!_tabInit[idx])
            {
                _tabInit[idx] = true;
                switch (idx)
                {
                    case 0: RunTxLineSim(); break;
                    case 1: RunMatchSim(); break;
                    case 2: RunSparamSim(); break;
                    case 3: RunLinkBudgetSim(); break;
                    case 4: RunRfModSim(); break;
                    case 5: RunPhasedArraySim(); break;
                    case 6: RunPhdLabSim(); break;
                    case 7: RefreshRfCatalogList(); RunRfAdvModule(); break;
                }
            }
            UpdateReferenceCard(idx);
            ApplyCollapseToTabs(RfTabs, _paramsExpanded);
        }

        private void UpdateReferenceCard(int tabIdx)
        {
            if (RfReferenceBox == null) return;
            string[] cards =
            {
                "TIER: DIPLOMA / ASSOCIATE\r\n" +
                "Transmission Line Fundamentals\r\n\r\n" +
                "• Reflection Coefficient:\r\n  Γ_L = (Z_L - Z0) / (Z_L + Z0)\r\n" +
                "• Input Impedance:\r\n  Z_in(l) = Z0 · (Z_L + jZ0·tan(βl)) / (Z0 + jZ_L·tan(βl))\r\n" +
                "• Standing Wave Ratio:\r\n  VSWR = (1 + |Γ|) / (1 - |Γ|)\r\n" +
                "• Return Loss:\r\n  RL = -20·log10(|Γ|) dB\r\n" +
                "• Mismatch Loss:\r\n  ML = -10·log10(1 - |Γ|²) dB\r\n\r\n" +
                "Smith Chart Guide:\r\n" +
                "• Center = Z0 match (Γ=0)\r\n" +
                "• Upper half = Inductive (+jX)\r\n" +
                "• Lower half = Capacitive (-jX)",

                "TIER: DIPLOMA / BSc\r\n" +
                "Impedance Matching Networks\r\n\r\n" +
                "• L-Section Q-Factor:\r\n  Q = √(R_high / R_low - 1)\r\n" +
                "  BW ≈ f0 / Q\r\n" +
                "• Quarter-Wave Transformer:\r\n  Z_T = √(Z0 · R_L) @ l = λ/4\r\n" +
                "• Shunt Stub Matching:\r\n  1) Move along line until Re(y)=1\r\n  2) Cancel ±jB with short/open stub\r\n\r\n" +
                "Rule of thumb: S11 <= -10 dB means >= 90% power delivered.",

                "TIER: BSc / MSc\r\n" +
                "2-Port S-Params · TDR · De-Embed\r\n\r\n" +
                "• ABCD Fixture De-Embedding:\r\n  T_DUT = T_A⁻¹ · T_meas · T_B⁻¹\r\n" +
                "• 1-Port SOLT Correction:\r\n  S_dut = (S_m - E_D)/(E_R + E_S(S_m - E_D))\r\n" +
                "• Rollett Unconditional Stability:\r\n  K = (1-|S11|²-|S22|²+|Δ|²)/(2|S12S21|) > 1\r\n  and |Δ| = |S11S22 - S12S21| < 1\r\n" +
                "• TDR Impedance:\r\n  Z(d) = Z0 · (1 + ρ_step) / (1 - ρ_step)",

                "TIER: BSc / MSc\r\n" +
                "Link Budget & Cascade RF Front-End\r\n\r\n" +
                "• Friis Free-Space Path Loss:\r\n  FSPL = 20·log10(4πd/λ) dB\r\n" +
                "• Friis Noise Figure:\r\n  F_tot = F1 + (F2-1)/G1 + (F3-1)/(G1G2)\r\n" +
                "• Cascaded OIP3 (Power-Sum):\r\n  1/OIP3² = 1/OIP3_3² + 1/(G3·OIP3_2)² + ...\r\n" +
                "• Thermal Noise:\r\n  N0 = 10·log10(k_B·T·BW·1000) dBm\r\n" +
                "• SFDR = 2/3 · (IIP3 - (N0 + NF))",

                "TIER: MSc / PhD\r\n" +
                "Digital RF Links, PA & Spectrum\r\n\r\n" +
                "• EVM & MER:\r\n  MER(dB) = -20·log10(EVM_rms)\r\n" +
                "• Saleh PA AM/AM & AM/PM:\r\n  A(r) = α_a·r / (1 + β_a·r²)\r\n  Φ(r) = α_φ·r² / (1 + β_φ·r²)\r\n" +
                "• 99% OBW & ACPR:\r\n  Computed via Core.Rf.SpectrumMetrics\r\n" +
                "• Live I/O: Pull Scope CH1+CH2 as IQ,\r\n  Export IQ WAV, or drive Board DAC1.",

                "TIER: MSc / PhD\r\n" +
                "Phased Arrays & MIMO Capacity\r\n\r\n" +
                "• Array Factor (ULA):\r\n  AF(θ) = Σ w_n · exp(j·n·kd(sinθ - sinθ0))\r\n" +
                "• Grating Lobe Condition:\r\n  d/λ · (1 + |sinθ0|) < 1\r\n" +
                "• MIMO Waterfilling:\r\n  C = Σ log2(1 + P_i·λ_i / N0)\r\n  P_i = max(0, μ - 1/λ_i)",

                "TIER: PhD / POSTDOC RESEARCH\r\n" +
                "Array Subspace DOA · Radar · DPD\r\n\r\n" +
                "• MUSIC Spatial Spectrum:\r\n  P_MUSIC(θ) = 1 / (a^H(θ) · U_n · U_n^H · a(θ))\r\n" +
                "• Capon MVDR:\r\n  P_MVDR(θ) = 1 / (a^H(θ) · R_xx⁻¹ · a(θ))\r\n" +
                "• LFM Radar Resolution:\r\n  ΔR = c / (2·BW), Δv = λ / (2·M·PRI)\r\n" +
                "• Memory Polynomial DPD:\r\n  u[n] = Σ_m Σ_k w_{k,m} x[n-m]|x[n-m]|^{2k}",

                "TIER: ALL TIERS (DIPLOMA -> PHD)\r\n" +
                "Waveguide · LNA · OFDM · 3D UPA · FMCW\r\n\r\n" +
                "• Rectangular Waveguide TE_mn:\r\n  fc = (c/2√εr)·√((m/a)²+(n/b)²)\r\n" +
                "• 1-Port VNA OSL Calibration:\r\n  Γ_dut = (Γ_m - e00)/(e10e01 + e11(Γ_m-e00))\r\n" +
                "• IEEE 802.11 OFDM:\r\n  CP > τ_max eliminates ISI; LS pilot eq\r\n" +
                "• 77 GHz FMCW 2D-FFT:\r\n  Fast-time -> Range; Slow-time -> Doppler\r\n" +
                "• ESPRIT & FB-Spatial Smoothing:\r\n  Decorrelates coherent multipath!"
            };
            int c = Math.Max(0, Math.Min(cards.Length - 1, tabIdx));
            RfReferenceBox.Text = cards[c];
        }

        private void OnRfOpenScope(object sender, RoutedEventArgs e)
        {
            DspLabBridge.RequestOpenInstrument(WorkbenchInstruments.Oscilloscope);
        }

        private void OnRfExportPng(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Export Active RF Lab Chart PNG",
                Filter = "PNG Image (*.png)|*.png",
                FileName = "rflab_chart.png"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                FrameworkElement target = RfTabs;
                var bmp = new RenderTargetBitmap(Math.Max(1, (int)target.ActualWidth), Math.Max(1, (int)target.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                bmp.Render(target);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bmp));
                using (var fs = File.Create(dlg.FileName)) enc.Save(fs);
                AnnounceRf("Exported PNG -> " + IOPath.GetFileName(dlg.FileName));
            }
            catch (Exception ex) { RfHintText.Text = "PNG export failed: " + ex.Message; }
        }

        private void OnRfExportReport(object sender, RoutedEventArgs e)
        {
            var dlg = new SaveFileDialog
            {
                Title = "Export RF Lab Engineering Report (.html)",
                Filter = "HTML Report (*.html)|*.html",
                FileName = "ENF_RFLab_Report.html"
            };
            if (dlg.ShowDialog(this) != true) return;
            var sb = new StringBuilder();
            sb.AppendLine("<html><head><meta charset='utf-8'><title>ENF RF Lab Report</title></head><body style='font-family:Consolas,monospace;background:#11141c;color:#e4e9f2;padding:24px;'>");
            sb.AppendLine("<h2 style='color:#00d2e0;'>ENF RF Engineering & Research Lab Report</h2><pre>");
            if (_txRes != null) sb.AppendLine("[1. Tx-Line]\n" + WebUtility.HtmlEncode(_txRes.Summary) + "\n");
            if (_matchRes != null) sb.AppendLine("[2. Impedance Match]\n" + WebUtility.HtmlEncode(_matchRes.Summary) + "\n");
            if (_stabRes != null) sb.AppendLine("[3. 2-Port Stability]\n" + WebUtility.HtmlEncode(_stabRes.Summary) + "\n");
            if (_linkRes != null) sb.AppendLine("[4. Link & Cascade]\n" + WebUtility.HtmlEncode(_linkRes.Summary) + "\n");
            if (_modRes != null) sb.AppendLine("[5. IQ Modulation & Spectrum]\n" + WebUtility.HtmlEncode(_modRes.Summary) + "\n");
            if (_arrRes != null) sb.AppendLine("[6. Phased Array & MIMO]\n" + WebUtility.HtmlEncode(_arrRes.Summary) + "\n");
            if (_doaRes != null) sb.AppendLine("[7A. MUSIC DOA]\n" + WebUtility.HtmlEncode(_doaRes.Summary) + "\n");
            if (_radarRes != null) sb.AppendLine("[7B. LFM Radar]\n" + WebUtility.HtmlEncode(_radarRes.Summary) + "\n");
            if (_dpdRes != null) sb.AppendLine("[7C. PA DPD]\n" + WebUtility.HtmlEncode(_dpdRes.Summary) + "\n");
            sb.AppendLine("</pre></body></html>");
            try
            {
                File.WriteAllText(dlg.FileName, sb.ToString(), new UTF8Encoding(false));
                AnnounceRf("Exported RF HTML Report -> " + IOPath.GetFileName(dlg.FileName));
            }
            catch (Exception ex) { RfHintText.Text = "HTML report export failed: " + ex.Message; }
        }

        // ==================================================================
        // TAB 1: TRANSMISSION LINE & SMITH CHART
        // ==================================================================
        private void OnRunTxLine(object sender, RoutedEventArgs e)
        {
            RunTxLineSim();
            AnnounceRf("Tab 1 Transmission Line & Smith Chart simulated");
        }

        private void OnTxSmithResized(object sender, SizeChangedEventArgs e)
        {
            if (IsLoaded && _txRes != null)
                DrawSmithChart(TxSmithCanvas, _txRes.SmithTrackRe, _txRes.SmithTrackIm, _txRes.GammaLoad, _txRes.GammaIn);
        }

        private void OnTxSmithModeToggle(object sender, RoutedEventArgs e)
        {
            bool is3d = TxSmith3DToggle != null && TxSmith3DToggle.IsChecked == true;
            if (TxSmithCanvas != null) TxSmithCanvas.Visibility = is3d ? Visibility.Collapsed : Visibility.Visible;
            if (TxSmith3DPlot != null) TxSmith3DPlot.Visibility = is3d ? Visibility.Visible : Visibility.Collapsed;
            if (is3d && _txRes != null && TxSmith3DPlot != null)
                TxSmith3DPlot.SetSmith3D(_txRes.SmithTrackRe, _txRes.SmithTrackIm, _txRes.GammaLoad, _txRes.GammaIn);
        }

        private void RunTxLineSim()
        {
            double z0 = ParseD(TxZ0Box, 50.0);
            double rL = ParseD(TxRlBox, 75.0);
            double xL = ParseD(TxXlBox, 35.0);
            double fMhz = ParseD(TxFreqMhzBox, 433.92);
            double lenM = ParseD(TxLenMBox, 0.35);
            double vf = ParseD(TxVfBox, 0.66);
            double alpha = ParseD(TxAlphaBox, 0.45);

            _txRes = RfLabEngine.AnalyzeTransmissionLine(z0, rL, xL, fMhz * 1e6, lenM, vf, alpha);
            if (TxReadoutBox != null) TxReadoutBox.Text = _txRes.Summary;
            DrawSmithChart(TxSmithCanvas, _txRes.SmithTrackRe, _txRes.SmithTrackIm, _txRes.GammaLoad, _txRes.GammaIn);
            if (TxSmith3DPlot != null && TxSmith3DToggle != null && TxSmith3DToggle.IsChecked == true)
                TxSmith3DPlot.SetSmith3D(_txRes.SmithTrackRe, _txRes.SmithTrackIm, _txRes.GammaLoad, _txRes.GammaIn);

            TxSwrChart.ClearAll();
            TxSwrChart.SetParametricData(2, _txRes.DistZ, _txRes.StandingV);
            TxSwrChart.SetParametricData(0, _txRes.DistZ, _txRes.StandingI);
            TxSwrChart.ZoomExtents();
        }

        private void OnExportTxLineS1p(object sender, RoutedEventArgs e)
        {
            double z0 = ParseD(TxZ0Box, 50.0);
            double rL = ParseD(TxRlBox, 75.0);
            double xL = ParseD(TxXlBox, 35.0);
            double fMhz = ParseD(TxFreqMhzBox, 433.92);
            var freqs = new double[21];
            var imps = new Impedance[21];
            for (int i = 0; i < 21; i++)
            {
                double f = (fMhz * 1e6) * (0.5 + 1.0 * i / 20.0);
                freqs[i] = f;
                // RF-31 fix: an INDUCTIVE reactance rises with frequency (X = wL)
                // and a CAPACITIVE one falls (X = -1/(wC)), i.e. it scales as
                // 1/f. Scaling every sign by f/f0 modelled a capacitive load as
                // a negative inductor -- a real, exportable, wrong .s1p file.
                // This is the same rule DesignImpedanceMatch already used.
                double fr = f / (fMhz * 1e6);
                imps[i] = new Impedance
                {
                    ReOhms = rL,
                    ImOhms = xL * (xL >= 0.0 ? fr : 1.0 / fr)
                };
            }
            string s1p = TouchstoneOnePort.Format(freqs, imps, z0, ImpedanceSweepOrigin.Model);
            var dlg = new SaveFileDialog { Filter = "Touchstone 1-Port (*.s1p)|*.s1p", FileName = "txline_load.s1p" };
            if (dlg.ShowDialog(this) == true)
            {
                try
                {
                    File.WriteAllText(dlg.FileName, s1p, Encoding.ASCII);
                    AnnounceRf("Exported Touchstone .s1p -> " + IOPath.GetFileName(dlg.FileName));
                }
                catch (Exception ex) { RfHintText.Text = "Touchstone .s1p export failed: " + ex.Message; }
            }
        }

        // ==================================================================
        // TAB 2: IMPEDANCE MATCHING STUDIO
        // ==================================================================
        private void OnMatchParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && _tabInit[1]) RunMatchSim();
        }

        private void OnRunMatch(object sender, RoutedEventArgs e)
        {
            RunMatchSim();
            AnnounceRf("Tab 2 Impedance Matching Network synthesized");
        }

        private void OnMatchSmithResized(object sender, SizeChangedEventArgs e)
        {
            if (IsLoaded && _matchRes != null)
            {
                Complex gL = (new Complex(_matchRes.LoadROhms, _matchRes.LoadXOhms) - _matchRes.Z0Ohms)
                           / (new Complex(_matchRes.LoadROhms, _matchRes.LoadXOhms) + _matchRes.Z0Ohms);
                DrawSmithChart(MatchSmithCanvas, _matchRes.SmithTrajectoryRe, _matchRes.SmithTrajectoryIm, gL, Complex.Zero);
            }
        }

        private void OnMatchSmithModeToggle(object sender, RoutedEventArgs e)
        {
            bool is3d = MatchSmith3DToggle != null && MatchSmith3DToggle.IsChecked == true;
            if (MatchSmithCanvas != null) MatchSmithCanvas.Visibility = is3d ? Visibility.Collapsed : Visibility.Visible;
            if (MatchSmith3DPlot != null) MatchSmith3DPlot.Visibility = is3d ? Visibility.Visible : Visibility.Collapsed;
            if (is3d && _matchRes != null && MatchSmith3DPlot != null)
            {
                Complex gL = (new Complex(_matchRes.LoadROhms, _matchRes.LoadXOhms) - _matchRes.Z0Ohms)
                           / (new Complex(_matchRes.LoadROhms, _matchRes.LoadXOhms) + _matchRes.Z0Ohms);
                MatchSmith3DPlot.SetSmith3D(_matchRes.SmithTrajectoryRe, _matchRes.SmithTrajectoryIm, gL, Complex.Zero);
            }
        }

        private void RunMatchSim()
        {
            int mode = MatchTopoCombo != null ? Math.Max(0, MatchTopoCombo.SelectedIndex) : 0;
            double z0 = ParseD(MatchZ0Box, 50.0);
            double rL = ParseD(MatchRlBox, 18.0);
            double xL = ParseD(MatchXlBox, -24.0);
            double fMhz = ParseD(MatchFreqMhzBox, 915.0);

            _matchRes = RfLabEngine.DesignImpedanceMatch(mode, z0, rL, xL, fMhz * 1e6);
            if (MatchReadoutBox != null) MatchReadoutBox.Text = _matchRes.Summary;

            Complex gL = (new Complex(rL, xL) - z0) / (new Complex(rL, xL) + z0);
            DrawSmithChart(MatchSmithCanvas, _matchRes.SmithTrajectoryRe, _matchRes.SmithTrajectoryIm, gL, Complex.Zero);
            if (MatchSmith3DPlot != null && MatchSmith3DToggle != null && MatchSmith3DToggle.IsChecked == true)
                MatchSmith3DPlot.SetSmith3D(_matchRes.SmithTrajectoryRe, _matchRes.SmithTrajectoryIm, gL, Complex.Zero);

            MatchSweepChart.ClearAll();
            MatchSweepChart.SetParametricData(0, _matchRes.SweepFreqHz, _matchRes.S11Db);
            MatchSweepChart.SetParametricData(2, _matchRes.SweepFreqHz, _matchRes.S21Db);
            MatchSweepChart.ZoomExtents();
        }

        // ==================================================================
        // TAB 3: 2-PORT S-PARAMETERS, TDR, ABCD DE-EMBEDDING, STABILITY
        // ==================================================================
        private void OnSparamPresetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || RfSparamPresetCombo == null || RfTouchstoneBox == null) return;
            int p = RfSparamPresetCombo.SelectedIndex;
            if (p == 0)
            {
                RfTouchstoneBox.Text =
                    "# MHz S RI R 50\n"
                    + "500   0.82 -0.18   0.11  0.04   0.11  0.04   0.78 -0.15\n"
                    + "1000  0.65 -0.32   0.26  0.05   0.26  0.05   0.62 -0.28\n"
                    + "1500  0.32 -0.38   0.58  0.02   0.58  0.02   0.30 -0.35\n"
                    + "2000  0.11 -0.12   0.86 -0.12   0.86 -0.12   0.12 -0.10\n"
                    + "2450  0.08  0.05   0.89 -0.24   0.89 -0.24   0.09  0.04\n"
                    + "3000  0.22  0.24   0.64 -0.38   0.64 -0.38   0.24  0.22\n"
                    + "4000  0.58  0.34   0.28 -0.42   0.28 -0.42   0.55  0.31\n"
                    + "5000  0.79  0.18   0.12 -0.30   0.12 -0.30   0.76  0.16\n";
            }
            else if (p == 1)
            {
                // Active LNA example (|S21| > 1)
                RfTouchstoneBox.Text =
                    "# MHz S RI R 50\n"
                    + "800   0.45 -0.35   3.80 -1.20   0.04  0.02   0.38 -0.22\n"
                    + "1500  0.22 -0.28   4.50 -2.10   0.06  0.03   0.24 -0.18\n"
                    + "2400  0.12 -0.10   4.90 -2.60   0.08  0.02   0.14 -0.09\n"
                    + "3500  0.28  0.14   3.10 -1.90   0.10 -0.02   0.29  0.12\n"
                    + "5000  0.54  0.29   1.70 -0.95   0.12 -0.05   0.48  0.22\n";
            }
            else
            {
                RfTouchstoneBox.Text =
                    "# MHz S RI R 50\n"
                    + "100   0.04 -0.02   0.94 -0.12   0.94 -0.12   0.04 -0.02\n"
                    + "500   0.07 -0.08   0.91 -0.48   0.91 -0.48   0.07 -0.08\n"
                    + "1000  0.11 -0.14   0.85 -0.82   0.85 -0.82   0.11 -0.14\n"
                    + "2000  0.17 -0.20   0.75 -1.15   0.75 -1.15   0.17 -0.20\n"
                    + "3500  0.24 -0.18   0.62 -1.28   0.62 -1.28   0.24 -0.18\n"
                    + "5000  0.31 -0.10   0.51 -1.12   0.51 -1.12   0.31 -0.10\n";
            }
            if (_tabInit[2]) RunSparamSim();
        }

        private void OnSparamViewChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && _sparamSet != null) RenderSparamRightChart();
        }

        private void OnSparamSmithResized(object sender, SizeChangedEventArgs e)
        {
            if (IsLoaded && _sparamSet != null) DrawSparamSmith(_sparamSet);
        }

        private void OnRunSparams(object sender, RoutedEventArgs e)
        {
            if (RunSparamSim())
                AnnounceRf("Tab 3 S-parameters analyzed (port count and TDR status in the readout)");
        }

        private int? SelectedSparamPortHint()
        {
            int n = RfSparamPortCombo == null ? 0 : RfSparamPortCombo.SelectedIndex;
            return n >= 1 && n <= 4 ? (int?)n : null;
        }

        private static int? TouchstonePortHintFromPath(string path)
        {
            string ext = IOPath.GetExtension(path);
            if (ext.Length == 4 && (ext[1] == 's' || ext[1] == 'S')
                && (ext[3] == 'p' || ext[3] == 'P') && ext[2] >= '1' && ext[2] <= '4')
                return ext[2] - '0';
            return null;
        }

        /// <summary>
        /// Build a measurement record for the S-parameters currently in the box and
        /// write it next to the Touchstone file. The uncertainty terms are the ones a
        /// reader can actually justify from this app's own path: repeated-measurement
        /// scatter of the data itself, plus a rectangular term for what the source
        /// states about its own level accuracy. Nothing is invented — if the user
        /// leaves the accuracy fields blank, those terms are simply not added and the
        /// record prints its budget as it really is.
        /// </summary>
        /// <summary>Open the real measurement window: the DAC and both ADCs, a
        /// series resistor, and an OSL calibration. Nothing in that window is
        /// simulated — if the board is not connected it says so and stops.</summary>
        private void OnOpenRfVnaWindow(object sender, RoutedEventArgs e)
        {
            try
            {
                EventHandler request = OpenRfVnaRequested;
                if (request != null)
                {
                    request(this, EventArgs.Empty);
                    return;
                }

                // Preserve the standalone-window fallback for callers that create
                // RF Lab outside the main workbench shell.
                var w = new RfVnaWindow { Owner = this };
                w.ShowDialog();
            }
            catch (Exception ex)
            {
                RfSparamReadoutBox.Text = "VNA window error: " + ex.Message;
            }
        }

        private void OnSaveMeasurementRecord(object sender, RoutedEventArgs e)
        {
            try
            {
                SParameterSet set = TouchstoneParser.Parse(RfTouchstoneBox.Text ?? "", SelectedSparamPortHint());
                var input = new RfMeasurementInputDialog(this, set);
                if (input.ShowDialog() != true) return;   // user cancelled: nothing is written

                RfMeasurementRecord rec = input.BuildRecord(set);
                var dlg = new SaveFileDialog
                {
                    Title = "Save RF measurement record",
                    Filter = "Text record (*.txt)|*.txt|Markdown (*.md)|*.md",
                    FileName = "rflab_measurement_record.txt"
                };
                if (dlg.ShowDialog(this) != true) return;
                File.WriteAllText(dlg.FileName, rec.ToReportText(), new UTF8Encoding(false));
                AnnounceRf("Measurement record saved: " + IOPath.GetFileName(dlg.FileName)
                    + " — " + rec.ResultWithUncertainty());
            }
            catch (Exception ex)
            {
                RfSparamReadoutBox.Text = "Measurement record error: " + ex.Message;
            }
        }

        private void OnLoadTouchstone(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog
            {
                Title = "Load Touchstone File (.s1p to .s4p / .snp)",
                Filter = "Touchstone (*.s1p;*.s2p;*.s3p;*.s4p;*.snp)|*.s1p;*.s2p;*.s3p;*.s4p;*.snp|All (*.*)|*.*"
            };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                string text = File.ReadAllText(dlg.FileName, Encoding.UTF8);
                int? hint = TouchstonePortHintFromPath(dlg.FileName);
                // Validate before replacing the previous input: the file extension states
                // the port count explicitly and wins over the ambiguous 1.x inference.
                TouchstoneParser.Parse(text, hint);
                RfSparamPortCombo.SelectedIndex = hint ?? 0;
                RfTouchstoneBox.Text = text;
                if (RunSparamSim()) AnnounceRf("Loaded Touchstone: " + IOPath.GetFileName(dlg.FileName));
            }
            catch (Exception ex)
            {
                RfSparamReadoutBox.Text = "Touchstone load error (previous input retained): " + ex.Message;
            }
        }

        private void OnSaveTouchstone(object sender, RoutedEventArgs e)
        {
            try
            {
                string text = RfTouchstoneBox.Text ?? "";
                SParameterSet parsed = TouchstoneParser.Parse(text, SelectedSparamPortHint());
                if (parsed.Ports != 1 && parsed.Ports != 2)
                    throw new InvalidOperationException("This save dialog supports 1- or 2-port data only.");
                // One dialog per dialect, so the chosen filter IS the format choice.
                // The labels name the exact option line the file will carry: a reader
                // that only understands MA/GHz picks the right file instead of guessing.
                var dlg = new SaveFileDialog
                {
                    Filter =
                        "Touchstone 2.0 GHZ S MA (interchange: ADS/AWR/Qucs)|*.s" + parsed.Ports + "p"
                        + "|Touchstone 2.0 GHZ S DB (dB magnitudes)|*.s" + parsed.Ports + "p"
                        + "|Touchstone 1.1 MHZ S MA (legacy VNA readers)|*.s" + parsed.Ports + "p"
                        + "|Touchstone 2.0 HZ S RI (exact, magnitude/phase in radians)|*.s" + parsed.Ports + "p",
                    FilterIndex = 1,
                    FileName = "rflab_network.s" + parsed.Ports.ToString(CultureInfo.InvariantCulture) + "p"
                };
                if (dlg.ShowDialog(this) != true) return;
                if (TouchstonePortHintFromPath(dlg.FileName) != parsed.Ports)
                    throw new InvalidOperationException("File extension must match the parsed port count (.s1p or .s2p).");

                TouchstoneParser.TouchstoneFileOptions options;
                switch (dlg.FilterIndex)
                {
                    case 2:
                        options = new TouchstoneParser.TouchstoneFileOptions
                        {
                            Version = TouchstoneParser.TouchstoneVersion.V2_0,
                            FreqUnit = TouchstoneParser.TouchstoneFreqUnit.GHZ,
                            Format = TouchstoneParser.TouchstoneDataFormat.DB
                        };
                        break;
                    case 3:
                        options = TouchstoneParser.TouchstoneFileOptions.ForLegacyReader();
                        break;
                    case 4:
                        options = new TouchstoneParser.TouchstoneFileOptions
                        {
                            Version = TouchstoneParser.TouchstoneVersion.V2_0,
                            FreqUnit = TouchstoneParser.TouchstoneFreqUnit.HZ,
                            Format = TouchstoneParser.TouchstoneDataFormat.RI,
                            SignificantDigits = 17
                        };
                        break;
                    default:
                        options = TouchstoneParser.TouchstoneFileOptions.ForVnaInterchange();
                        break;
                }
                // Re-emit through the writer: the saved file always states its version,
                // port count and option line, and is re-readable by this same parser.
                string written = TouchstoneParser.Write(parsed, options);
                File.WriteAllText(dlg.FileName, written, new UTF8Encoding(false));
                AnnounceRf("Saved " + IOPath.GetFileName(dlg.FileName) + " as "
                    + options.BuildOptionLine(parsed) + " ("
                    + (options.Version == TouchstoneParser.TouchstoneVersion.V2_0 ? "2.0" : "1.1") + ")");
            }
            catch (Exception ex)
            {
                RfSparamReadoutBox.Text = "Touchstone save error: " + ex.Message;
            }
        }

        private bool RunSparamSim()
        {
            try
            {
                _sparamSet = TouchstoneParser.Parse(RfTouchstoneBox.Text ?? "", SelectedSparamPortHint());
                double[] rl = RfMetrics.ReturnLossDb(_sparamSet, 0);
                double[] vswr = RfMetrics.Vswr(_sparamSet, 0);
                bool passive = RfMetrics.CheckPassivity(_sparamSet);
                bool recip = RfMetrics.CheckReciprocity(_sparamSet);
                _tdrRes = null;
                string tdrUnavailable = null;
                // A short/sparse sweep can exceed the TDR synthesis limits; that must not
                // discard the S-parameter results that were computed successfully.
                try { _tdrRes = RfMetrics.ComputeTdr(_sparamSet, 0.66, WindowKind.Kaiser, 6.0, 2); }
                catch (ArgumentException ex) { tdrUnavailable = ex.Message; }
                _stabRes = _sparamSet.Ports >= 2 ? RfLabEngine.AnalyzeTwoPortStability(_sparamSet) : null;

                var sb = new StringBuilder();
                sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "Ports: {0} | Points: {1} | Passive: {2} | Reciprocal: {3}",
                    _sparamSet.Ports, _sparamSet.FreqHz.Length, passive, recip));
                if (_stabRes != null) sb.AppendLine(_stabRes.Summary);
                if (tdrUnavailable != null) sb.AppendLine("TDR unavailable: " + tdrUnavailable);
                else
                {
                    if (_tdrRes.StartHzWarning) sb.AppendLine("Note: Start f > 50 kHz; TDR DC bin extrapolated.");
                    if (_tdrRes.HasNonPassiveStep)
                        sb.AppendLine("Note: the TDR step exceeds the passivity bound (|Gamma|>1) in this sweep; the "
                            + "impedance trace is shown, but the fixture is active or the data carries calibration error.");
                    sb.AppendLine("TDR assumptions: velocity factor 0.66, Kaiser beta 6; the distance axis is electrical "
                        + "length (one-way) computed from that assumption, not a VNA-measured physical length.");
                }

                double[] il = _sparamSet.Ports >= 2 ? RfMetrics.InsertionLossDb(_sparamSet, 1, 0) : null;
                for (int i = 0; i < _sparamSet.FreqHz.Length; i++)
                {
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "f={0:F0} MHz | RL={1:F2} dB | VSWR={2:F2}{3}",
                        _sparamSet.FreqHz[i] / 1e6, rl[i], vswr[i],
                        il != null ? string.Format(CultureInfo.InvariantCulture, " | IL={0:F2} dB", il[i]) : ""));
                }
                RfSparamReadoutBox.Text = sb.ToString();

                DrawSparamSmith(_sparamSet);
                RenderSparamRightChart();
                return true;
            }
            catch (Exception ex)
            {
                // Do not leave the previous network's charts next to a new error message.
                _sparamSet = null; _tdrRes = null; _stabRes = null;
                RfSparamChart.ClearAll();
                if (RfSparamSmithCanvas != null) RfSparamSmithCanvas.Children.Clear();
                RfSparamReadoutBox.Text = "Touchstone analysis error: " + ex.Message;
                return false;
            }
        }

        private void OnRunDeembed(object sender, RoutedEventArgs e)
        {
            try
            {
                SParameterSet net = TouchstoneParser.Parse(RfTouchstoneBox.Text ?? "", SelectedSparamPortHint());
                if (net.Ports != 2) { RfSparamReadoutBox.Text = "Exactly 2 ports required; .s4p cannot be de-embedded by this 2-port ABCD path."; return; }
                int nf = net.FreqHz.Length;
                var fixS = new Complex[nf, 2, 2];
                for (int i = 0; i < nf; i++)
                {
                    double th = 0.06 * (net.FreqHz[i] / 1e9);
                    Complex s21f = Complex.FromPolarCoordinates(0.92, -th);
                    Complex s11f = Complex.FromPolarCoordinates(0.05, -0.5 * th);
                    fixS[i, 0, 0] = s11f; fixS[i, 0, 1] = s21f;
                    fixS[i, 1, 0] = s21f; fixS[i, 1, 1] = s11f;
                }
                var fix = new SParameterSet { Ports = 2, RefZ = net.RefZ, FreqHz = (double[])net.FreqHz.Clone(), S = fixS };
                DeembedSweepResult de = Deembedding.RemoveFixturesSweep(net, fix, fix);
                double[] ilRaw = RfMetrics.InsertionLossDb(net, 1, 0);
                double[] ilDut = RfMetrics.InsertionLossDb(de.Dut, 1, 0);
                for (int i = 0; i < nf; i++)
                    if (de.ValidMask == null || !de.ValidMask[i]) ilDut[i] = double.NaN;

                var sb = new StringBuilder();
                sb.AppendLine("=== 2-Port ABCD Fixture De-Embedding (Core.Rf.Deembedding) ===");
                if (de.FailedIndices != null && de.FailedIndices.Length > 0)
                {
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "WARNING: {0} bin(s) failed or fell outside fixture coverage (flagged invalid).",
                        de.FailedIndices.Length));
                }
                for (int i = 0; i < nf; i++)
                {
                    string tag = (de.ValidMask != null && i < de.ValidMask.Length && de.ValidMask[i])
                        ? "OK"
                        : ("INVALID: " + (de.FailureReasons != null && i < de.FailureReasons.Length ? de.FailureReasons[i] : "error"));
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture,
                        "f={0:F0} MHz | IL_meas={1:F2} dB -> IL_DUT={2:F2} dB [{3}]",
                        net.FreqHz[i] / 1e6, ilRaw[i], ilDut[i], tag));
                }
                RfSparamReadoutBox.Text = sb.ToString();

                RfSparamChart.ClearAll();
                RfSparamChartTitle.Text = "ABCD DEMO (assumed fixtures): measured IL / valid-only estimated DUT; not calibrated DUT data";
                RfSparamChart.SetAxisStyle("Frequency (Hz)", "Insertion Loss (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                RfSparamChart.SetParametricData(0, net.FreqHz, ilRaw);
                var validHz = new List<double>(); var validIl = new List<double>();
                for (int i = 0; i < nf; i++)
                    if (de.ValidMask != null && de.ValidMask[i])
                    { validHz.Add(net.FreqHz[i]); validIl.Add(ilDut[i]); }
                // Never bridge a failed bin: points are markers only in the
                // textual readout. No DUT line from synthetic fixtures.
                if (validHz.Count > 1 && de.FailedIndices.Length == 0)
                    RfSparamChart.SetParametricData(2, validHz.ToArray(), validIl.ToArray());
                RfSparamChart.ZoomExtents();
                AnnounceRf("2-port ABCD educational demo (assumed fixtures); not a measured DUT calibration");
            }
            catch (Exception ex) { RfSparamReadoutBox.Text = "De-embed error: " + ex.Message; }
        }

        private void OnSparamSmithModeToggle(object sender, RoutedEventArgs e)
        {
            bool is3d = SparamSmith3DToggle != null && SparamSmith3DToggle.IsChecked == true;
            if (RfSparamSmithCanvas != null) RfSparamSmithCanvas.Visibility = is3d ? Visibility.Collapsed : Visibility.Visible;
            if (SparamSmith3DPlot != null) SparamSmith3DPlot.Visibility = is3d ? Visibility.Visible : Visibility.Collapsed;
            if (is3d && _sparamSet != null) DrawSparamSmith(_sparamSet);
        }

        private void DrawSparamSmith(SParameterSet s)
        {
            int nf = s.FreqHz.Length;
            var re = new double[nf];
            var im = new double[nf];
            for (int i = 0; i < nf; i++) { re[i] = s.S[i, 0, 0].Real; im[i] = s.S[i, 0, 0].Imaginary; }
            Complex start = nf > 0 ? s.S[0, 0, 0] : Complex.Zero;
            Complex end = nf > 0 ? s.S[nf - 1, 0, 0] : Complex.Zero;
            DrawSmithChart(RfSparamSmithCanvas, re, im, start, end);
            if (SparamSmith3DPlot != null && SparamSmith3DToggle != null && SparamSmith3DToggle.IsChecked == true)
                SparamSmith3DPlot.SetSmith3D(re, im, start, end);
        }

        private void RenderSparamRightChart()
        {
            if (_sparamSet == null) return;
            int view = RfSparamViewCombo != null ? RfSparamViewCombo.SelectedIndex : 0;
            RfSparamChart.ClearAll();
            if (view == 0)
            {
                RfSparamChartTitle.Text = "S-PARAMETERS: ■ Return Loss (-dB)  ■ Insertion Loss (-dB)";
                RfSparamChart.SetAxisStyle("Frequency (Hz)", "Loss (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                RfSparamChart.SetParametricData(0, _sparamSet.FreqHz, RfMetrics.ReturnLossDb(_sparamSet, 0));
                if (_sparamSet.Ports >= 2)
                    RfSparamChart.SetParametricData(2, _sparamSet.FreqHz, RfMetrics.InsertionLossDb(_sparamSet, 1, 0));
            }
            else if (view == 1 && _tdrRes != null)
            {
                RfSparamChartTitle.Text = "TDR STEP IMPEDANCE Z(distance)";
                RfSparamChart.SetAxisStyle("Distance (m)", "Impedance (Ω)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfSparamChart.SetParametricData(1, _tdrRes.DistanceMeters, _tdrRes.ImpedanceOhms);
            }
            else if (view == 2 && _sparamSet.Ports >= 2 && _sparamSet.FreqHz.Length >= 2)
            {
                GroupDelayResult gd = RfMetrics.GroupDelayDetailed(_sparamSet, 1, 0);
                var ns = new double[gd.DelaysSeconds.Length];
                for (int i = 0; i < ns.Length; i++) ns[i] = double.IsNaN(gd.DelaysSeconds[i]) ? double.NaN : gd.DelaysSeconds[i] * 1e9;
                RfSparamChartTitle.Text = "2-PORT GROUP DELAY τ_g(f) (ns)";
                RfSparamChart.SetAxisStyle("Frequency (Hz)", "Group Delay (ns)", AxisTickStyle.Si, AxisTickStyle.Plain);
                RfSparamChart.SetParametricData(2, _sparamSet.FreqHz, ns);
            }
            else if (view == 3 && _stabRes != null)
            {
                RfSparamChartTitle.Text = "IEEE STABILITY: ■ Rollett K (Cyan)  ■ Edwards-Sinsky μ1 (Yellow)  ■ MAG/MSG dB (Green)";
                RfSparamChart.SetAxisStyle("Frequency (Hz)", "K / μ1 / Gain (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                RfSparamChart.SetParametricData(2, _stabRes.FreqHz, _stabRes.RollettK);
                RfSparamChart.SetParametricData(3, _stabRes.FreqHz, _stabRes.Mu1);
                RfSparamChart.SetParametricData(1, _stabRes.FreqHz, _stabRes.MaxGainDb);
            }
            else
            {
                RfSparamChartTitle.Text = "Selected view unavailable for this dataset; see readout";
            }
            RfSparamChart.ZoomExtents();
        }

        // ==================================================================
        // TAB 4: LINK BUDGET & CASCADED NONLINEAR FRONT-END
        // ==================================================================
        private void OnRunLinkBudget(object sender, RoutedEventArgs e)
        {
            RunLinkBudgetSim();
            AnnounceRf("Tab 4 RF Link Budget & Cascade NF/IIP3 computed");
        }

        private void RunLinkBudgetSim()
        {
            var model = (RfPropagationModel)(LinkModelCombo != null ? Math.Max(0, LinkModelCombo.SelectedIndex) : 0);
            double ptx = ParseD(LinkPtxBox, 20.0);
            double antGain = ParseD(LinkAntGainBox, 12.0);
            double fGhz = ParseD(LinkFreqGhzBox, 2.45);
            double distKm = ParseD(LinkDistKmBox, 5.0);
            double bwMhz = ParseD(LinkBwMhzBox, 20.0);
            double rainDb = ParseD(LinkRainDbBox, 3.0);
            double expN = ParseD(LinkExpBox, 2.7);
            double antH = ParseD(LinkHeightBox, 15.0);

            var stages = new[]
            {
                new RfStageSpec { Name = "LNA", GainDb = ParseD(St1GainBox, 18.0), NoiseFigureDb = ParseD(St1NfBox, 1.2), Oip3Dbm = ParseD(St1Oip3Box, 24.0) },
                new RfStageSpec { Name = "Mixer", GainDb = ParseD(St2GainBox, -7.0), NoiseFigureDb = ParseD(St2NfBox, 7.5), Oip3Dbm = ParseD(St2Oip3Box, 18.0) },
                new RfStageSpec { Name = "IF Amp", GainDb = ParseD(St3GainBox, 24.0), NoiseFigureDb = ParseD(St3NfBox, 4.0), Oip3Dbm = ParseD(St3Oip3Box, 30.0) }
            };

            _linkRes = RfLabEngine.AnalyzeLinkAndCascade(
                ptx, antGain * 0.5, antGain * 0.5, fGhz * 1e9, distKm, bwMhz * 1e6, 290.0, rainDb,
                model, antH, antH, expN, stages);
            _pnRes = RfLabEngine.AnalyzePhaseNoiseLeeson(fGhz * 1e9, 65.0, Math.Max(1.0, _linkRes.CascadeNfDb), ptx, 25000.0, 80000.0, -112.0);

            if (LinkReadoutBox != null)
                LinkReadoutBox.Text = _linkRes.Summary + "\r\n\r\n" + _pnRes.Summary;

            LinkDistChart.ClearAll();
            LinkDistChart.SetParametricData(2, _linkRes.DistKm, _linkRes.RxDbmVsDist);
            LinkDistChart.SetParametricData(1, _linkRes.DistKm, _linkRes.SnrVsDist);
            LinkDistChart.ZoomExtents();

            RenderLinkBottomChart();
        }

        private PhaseNoiseLeesonResult _pnRes;

        private void OnLinkBotModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && _linkRes != null) RenderLinkBottomChart();
        }

        private void RenderLinkBottomChart()
        {
            if (LinkIm3Chart == null || _linkRes == null) return;
            int mode = LinkBotModeCombo != null ? Math.Max(0, LinkBotModeCombo.SelectedIndex) : 0;
            LinkIm3Chart.ClearAll();
            if (mode == 1 && _pnRes != null)
            {
                if (LinkBotTitle != null)
                    LinkBotTitle.Text = "IEEE 1139 PHASE NOISE: ■ Free-Running VCO (Orange)  ■ Closed-Loop PLL (Cyan)";
                LinkIm3Chart.SetAxisStyle("Offset Frequency (Hz)", "L(f) (dBc/Hz)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                LinkIm3Chart.SetParametricData(0, _pnRes.LogOffsetHz, _pnRes.FreeRunningDbcHz);
                LinkIm3Chart.SetParametricData(2, _pnRes.LogOffsetHz, _pnRes.PllClosedLoopDbcHz);
            }
            else
            {
                if (LinkBotTitle != null)
                    LinkBotTitle.Text = "TWO-TONE NONLINEARITY: ■ Fundamental (Cyan)  ■ IM3 Product (Orange)";
                LinkIm3Chart.SetAxisStyle("Pin (dBm)", "Pout (dBm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                LinkIm3Chart.SetParametricData(2, _linkRes.PinSweepDbm, _linkRes.PoutFundDbm);
                LinkIm3Chart.SetParametricData(0, _linkRes.PinSweepDbm, _linkRes.PoutIm3Dbm);
            }
            LinkIm3Chart.ZoomExtents();
        }

        // ==================================================================
        // TAB 5: RF IQ MODULATION + PA + OBW/ACPR + SCOPE IQ + DAC
        // ==================================================================
        private void OnRfModViewChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && _modRes != null) RenderModBottomChart();
        }

        private void OnRunRfMod(object sender, RoutedEventArgs e)
        {
            RunRfModSim();
            AnnounceRf("Tab 5 RF IQ Link, Saleh PA & Spectrum analyzed");
        }

        private void RunRfModSim()
        {
            int scheme = RfModSchemeCombo != null ? Math.Max(0, RfModSchemeCombo.SelectedIndex) : 1;
            double snr = ParseD(RfModSnrBox, 22.0);
            double rateKhz = ParseD(RfModRateBox, 1000.0);
            double cfo = ParseD(RfModCfoBox, 150.0);
            double pn = ParseD(RfModPnBox, 1.5);
            double gImb = ParseD(RfModGainImbBox, 0.4);
            double pImb = ParseD(RfModPhaseImbBox, 2.5);
            double bo = ParseD(RfModBackoffBox, 7.0);
            bool fade = RfModFadingCheck != null && RfModFadingCheck.IsChecked == true;

            // RFA-13 (RF audit): the estimator's unambiguous CFO window is ±Rs/2; beyond it
            // the estimate wraps and would be printed as truth. Refuse the run instead.
            double cfoLimHz = 0.5 * rateKhz * 1000.0;
            if (Math.Abs(cfo) >= cfoLimHz)
            {
                if (RfModReadoutBox != null)
                    RfModReadoutBox.Text = "CFO of " + cfo.ToString("G4", System.Globalization.CultureInfo.InvariantCulture)
                        + " Hz is outside the estimator's unambiguous window (±"
                        + cfoLimHz.ToString("G4", System.Globalization.CultureInfo.InvariantCulture)
                        + " Hz = ±Rs/2). The estimate would alias; refusing. Lower |CFO| below ±Rs/2 or raise the symbol rate.";
                return;
            }

            _modRes = RfLabEngine.SimulateRfIqChain(scheme, 512, rateKhz * 1000.0, snr, cfo, pn, gImb, pImb, bo, fade);
            RenderModPlotsAndMetrics();
        }

        private void RenderModPlotsAndMetrics()
        {
            if (_modRes == null) return;
            if (RfModReadoutBox != null) RfModReadoutBox.Text = _modRes.Summary;

            RfConstChart.ClearAll();
            RfConstChart.SetScatterMode(2, true);
            RfConstChart.SetScatterMode(0, true);
            RfConstChart.SetParametricData(2, _modRes.RxI, _modRes.RxQ);
            RfConstChart.SetParametricData(0, _modRes.IdealI, _modRes.IdealQ);
            RfConstChart.ZoomExtents();

            RenderModBottomChart();
        }

        private void RenderModBottomChart()
        {
            if (_modRes == null) return;
            RfModSpecChart.ClearAll();
            if (_modRes.SourceKind == "live-raw-adc")
            {
                RfModBotTitle.Text = "RAW SCOPE I/Q · PSD/CCDF not computed (no symbol timing)";
                RfModSpecChart.SetAxisStyle("Baseband Offset (Hz)", "Not available",
                    AxisTickStyle.Si, AxisTickStyle.Plain);
                return;
            }
            bool ccdf = RfModBotCombo != null && RfModBotCombo.SelectedIndex == 1;
            if (!ccdf)
            {
                RfModBotTitle.Text = "IF / BASEBAND PSD (■ Spectrum dBm/Hz  ■ Illustrative Spectral Mask)";
                RfModSpecChart.SetAxisStyle("Baseband Offset (Hz)", "PSD (dBm/Hz)", AxisTickStyle.Si, AxisTickStyle.Plain);
                RfModSpecChart.SetParametricData(1, _modRes.SpecFreqHz, _modRes.SpecDbmHz);
                if (_modRes.SpecFreqHz != null && _modRes.SpecFreqHz.Length > 4 && _modRes.SpecDbmHz != null && _modRes.SpecDbmHz.Length > 4)
                {
                    double peakPsd = _modRes.SpecDbmHz[0];
                    for (int i = 1; i < _modRes.SpecDbmHz.Length; i++)
                        if (_modRes.SpecDbmHz[i] > peakPsd) peakPsd = _modRes.SpecDbmHz[i];
                    double symHz = ParseD(RfModRateBox, 1000.0) * 1000.0;
                    double[] maskRel = RfLabEngine.BuildSpectralMaskCurve(_modRes.SpecFreqHz, symHz * 1.35, false);
                    var maskAbs = new double[maskRel.Length];
                    for (int i = 0; i < maskRel.Length; i++) maskAbs[i] = peakPsd + maskRel[i];
                    RfModSpecChart.SetParametricData(0, _modRes.SpecFreqHz, maskAbs);
                }
            }
            else
            {
                RfModBotTitle.Text = "CCDF POWER CURVE (P(Power > Mean + x dB))";
                RfModSpecChart.SetAxisStyle("Peak Above Mean (dB)", "Probability", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfModSpecChart.SetParametricData(2, _modRes.CcdfXDb, _modRes.CcdfProb);
            }
            RfModSpecChart.ZoomExtents();
        }

        private void OnPullScopeIq(object sender, RoutedEventArgs e)
        {
            ScopeTapRunHeader hdr = ScopeTapHub.Current;
            if (hdr == null || !hdr.Running || hdr.Channels < 2 || ScopeTapHub.Channels.Length < 2)
            {
                RfHintText.Text = "Start a two-channel Oscilloscope capture before pulling CH1(I) + CH2(Q).";
                return;
            }
            // The scope copies only while someone owns a Tap. Subscribe on
            // demand and wait for a NEW feed, never consume a stale ring.
            if (_scopeIqTap == null)
            {
                _scopeIqTap = ScopeTapHub.Subscribe();
                RfHintText.Text = "RF Scope tap armed. Wait for the next CH1+CH2 feed, then pull again.";
                return;
            }
            var bI = new double[4096];
            var bQ = new double[4096];
            int nI = 0, nQ = 0, n = 0;
            double tapFs = hdr.SampleRateHz;
            if (ScopeTapHub.IsPlanarFftActiveFor(hdr))
            {
                double[][] planarSlots;
                double planarFs;
                long planarEnd;
                string planarRefusal;
                if (!ScopeTapHub.TrySnapshotPlanarMso(hdr, 4096, out planarSlots, out planarFs, out planarEnd, out planarRefusal)
                    || planarSlots == null || planarSlots.Length < 2
                    || planarSlots[0] == null || planarSlots[1] == null
                    || !ReferenceEquals(hdr, ScopeTapHub.Current))
                {
                    RfHintText.Text = string.IsNullOrEmpty(planarRefusal)
                        ? "No coherent CH1/CH2 planar snapshot yet; retry after the next feed."
                        : planarRefusal;
                    return;
                }
                int len = Math.Min(bI.Length, Math.Min(planarSlots[0].Length, planarSlots[1].Length));
                Array.Copy(planarSlots[0], planarSlots[0].Length - len, bI, 0, len);
                Array.Copy(planarSlots[1], planarSlots[1].Length - len, bQ, 0, len);
                nI = nQ = n = len;
                if (planarFs > 0.0) tapFs = planarFs;
                if (n < 64)
                {
                    RfHintText.Text = "No coherent CH1/CH2 snapshot yet (<64 samples); retry after the next paired feed.";
                    return;
                }
            }
            else
            {
                long endI, endQ, verI, verQ;
                object windowI, windowQ;
                nI = ScopeTapHub.Channels[0].SnapshotLatestForMeasurement(
                    bI, hdr, out endI, out windowI, out verI);
                nQ = ScopeTapHub.Channels[1].SnapshotLatestForMeasurement(
                    bQ, hdr, out endQ, out windowQ, out verQ);
                n = Math.Min(nI, nQ);
                // Equal feed positions and window keys are software evidence,
                // not proof that independent ADC channels share a physical time
                // origin. Refuse the constellation rather than invent I/Q pairs
                // across unequal tails, changed runs or interleaving feeds.
                if (n < 64 || endI != endQ || !Equals(windowI, windowQ)
                    || !ReferenceEquals(hdr, ScopeTapHub.Current)
                    || !ScopeTapHub.Channels[0].IsMsoSnapshotCurrent(verI)
                    || !ScopeTapHub.Channels[1].IsMsoSnapshotCurrent(verQ))
                {
                    RfHintText.Text = "No coherent CH1/CH2 software snapshot yet (run/feed/window differs or <64 samples); retry after the next paired feed.";
                    return;
                }
            }
            var rxI = new double[n];
            var rxQ = new double[n];
            double rms = 0.0, meanI = 0.0, meanQ = 0.0;
            int offI = nI - n, offQ = nQ - n;
            for (int i = 0; i < n; i++) { meanI += bI[offI + i]; meanQ += bQ[offQ + i]; }
            meanI /= n; meanQ /= n;
            for (int i = 0; i < n; i++)
            {
                rxI[i] = bI[offI + i] - meanI;
                rxQ[i] = bQ[offQ + i] - meanQ;
                rms += rxI[i] * rxI[i] + rxQ[i] * rxQ[i];
            }
            rms = Math.Sqrt(rms / n);
            if (!(rms > 1e-9)) { RfHintText.Text = "Scope I/Q has no AC content after DC removal."; return; }
            for (int i = 0; i < n; i++) { rxI[i] /= rms; rxQ[i] /= rms; }

            // ADC samples are NOT symbol decisions. No timing recovery,
            // reference bits or symbol rate: QPSK EVM/BER here is undefined.
            _modRes = new RfIqChainResult
            {
                ModLabel = "Scope CH1/CH2 (raw normalized I/Q)",
                SourceKind = "live-raw-adc",
                SampleRateHz = tapFs,
                SymbolMetricsValid = false,
                RxI = rxI, RxQ = rxQ,
                BasebandWaveI = rxI, BasebandWaveQ = rxQ,
                EvmPercent = double.NaN, EvmDb = double.NaN,
                MerDb = double.NaN, Ber = double.NaN,
                Summary = string.Format(CultureInfo.InvariantCulture,
                    "Raw Scope I/Q ({0} pts @ {1:F0} S/s); DC removed ({2:F3}/{3:F3} V), unit-RMS display only."
                    + " No symbol timing/reference: EVM/MER/BER N/A. Software alignment only; physical simultaneity unverified.",
                    n, hdr.SampleRateHz, meanI, meanQ)
            };
            RenderModPlotsAndMetrics();
            AnnounceRf("Pulled Scope CH1/CH2 into RF IQ Constellation");
        }

        private void OnExportIqWav(object sender, RoutedEventArgs e)
        {
            if (_modRes == null || _modRes.BasebandWaveI.Length == 0)
            {
                RfHintText.Text = "Simulate RF link or pull live I/Q before exporting; no demo substitution.";
                return;
            }
            double fs = _modRes.SampleRateHz;
            if (!(fs > 0) || double.IsInfinity(fs) || fs > int.MaxValue / 8.0
                || Math.Abs(fs - Math.Round(fs)) > 1e-6)
            {
                RfHintText.Text = "IQ WAV refused: unknown/unsupported source sample rate.";
                return;
            }
            var dlg = new SaveFileDialog { Filter = "Stereo IQ WAV (*.wav)|*.wav", FileName = "rflab_iq_baseband.wav" };
            if (dlg.ShowDialog(this) != true) return;
            try
            {
                WavFile.Write(dlg.FileName, new[] { _modRes.BasebandWaveI, _modRes.BasebandWaveQ }, fs, WavDepth.Float32);
                AnnounceRf("Exported " + _modRes.SourceKind + " I/Q @ "
                    + fs.ToString("0.###", CultureInfo.InvariantCulture) + " S/s -> " + IOPath.GetFileName(dlg.FileName));
            }
            catch (Exception ex) { RfHintText.Text = "IQ WAV export refused: " + ex.Message; }
        }

        private void OnSendRfDac(object sender, RoutedEventArgs e)
        {
            if (_dacBusy) { RfHintText.Text = "RF DAC command in flight; wait for its ACK."; return; }
            if (_modRes == null || _modRes.BasebandWaveI.Length < 16)
            {
                RfHintText.Text = "Simulate RF link or pull live I/Q first; no implicit demo waveform.";
                return;
            }
            double fsTarget = _modRes.SampleRateHz;
            if (!(fsTarget > 0) || double.IsInfinity(fsTarget) || fsTarget > 1000000.0)
            {
                RfHintText.Text = "RF DAC with buffer ON refused: source sample clock "
                    + fsTarget.ToString("0.###", CultureInfo.InvariantCulture)
                    + " S/s exceeds the specified 1 MS/s buffered settling path. Resample explicitly or use the Waveform Editor; no silent 1 kHz retime.";
                return;
            }
            int pts = Math.Min(4096, _modRes.BasebandWaveI.Length);
            double vref = 3.3;
            var volts = new double[pts];
            for (int i = 0; i < pts; i++) volts[i] = 1.65 + 0.55 * _modRes.BasebandWaveI[i];
            int clipped;
            ushort[] codes = DacClock.EncodeCodes(volts, vref, out clipped);
            double loopHz = fsTarget / pts;
            DacClock.DacClockPlan clk = DacClock.Solve(SignalLabDacPlanner.DefaultTimclkHz, loopHz, pts, 1);
            if (!string.IsNullOrEmpty(clk.Refusal)) { RfHintText.Text = "DAC refused: " + clk.Refusal; return; }
            if (clk.Fs > 1000000.0)
            {
                RfHintText.Text = "DAC refused: rounded timer clock exceeds 1 MS/s buffered settling limit.";
                return;
            }

            var app = Application.Current as App;
            EnfBoardSettings link = app != null && app.Config != null ? app.Config.EnfBoard : new EnfBoardSettings();
            _dacBusy = true;
            RfHintText.Text = "Sending RF baseband I-channel (" + pts + " pts) to Board DAC1 (PA4)…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                bool started = false;
                try
                {
                    EnfDevice board = BoardSession.Device ?? BoardSession.EnsureOpen(link);
                    if (!SignalLabDacPlanner.IsHardwareChannelSupported(board.Capabilities, 0))
                        throw new InvalidOperationException("Connected board has no PA4 hardware DAC.");
                    EnfDacEcho echo = board.SetDacWaveform(0, codes, clk.Psc, clk.Arr, loopHz, 1);
                    started = echo.Running && echo.Received == echo.Points && echo.Points == pts
                        && echo.Psc == clk.Psc && echo.Arr == clk.Arr;
                    if (!started) throw new InvalidOperationException("DAC echo incomplete or mismatched; output state unknown (STOP if necessary).");
                    msg = "RF I -> PA4: firmware RUNNING ACK (pin NOT measured; "
                        + echo.Received + " pts, clipped=" + clipped + ", PSC=" + echo.Psc
                        + ", ARR=" + echo.Arr + ", f=" + clk.Fout.ToString("G9", CultureInfo.InvariantCulture)
                        + " Hz loop; fs=" + clk.Fs.ToString("G9", CultureInfo.InvariantCulture)
                        + " S/s, " + clk.Path + ", buffer ON). IQ table repeats; boundary spurs possible."
                        + (clk.Fs > 1000000.0 ? " [!] Above DAC's 1 Msps buffered spec — slew limited; high-Z load recommended." : clk.Fs > 500000.0 ? " [i] High-rate buffered (>500 kS/s): DMA VERY_HIGH + TIM 240 MHz — stable to 1 Msps." : "");
                }
                catch (Exception ex) { msg = "RF DAC upload skipped: " + ex.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _dacBusy = false;
                    if (started) _rfDacStarted = true;
                    AnnounceRf(msg);
                }));
            });
        }

        private void OnStopRfDac(object sender, RoutedEventArgs e)
        {
            if (_dacBusy) { RfHintText.Text = "Wait for RF DAC upload ACK before STOP."; return; }
            EnfDevice board = BoardSession.Device;
            if (board == null) { RfHintText.Text = "RF DAC STOP: no board session."; return; }
            bool wasRfOutput = _rfDacStarted;
            _dacBusy = true;
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                bool stopped = false;
                try
                {
                    board.SetDacStop(0);
                    stopped = true;
                    msg = "RF DAC1 STOP ACK (" + (wasRfOutput ? "RF table" : "no RF upload tracked")
                        + "; PA4 voltage not measured; older firmware may keep boot tone).";
                }
                catch (Exception ex) { msg = "RF DAC1 STOP refused: " + ex.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (stopped) _rfDacStarted = false;
                    _dacBusy = false;
                    AnnounceRf(msg);
                }));
            });
        }

        // ==================================================================
        // TAB 6: PHASED ARRAY BEAMFORMING & MIMO CAPACITY
        // ==================================================================
        private void OnRunPhasedArray(object sender, RoutedEventArgs e)
        {
            RunPhasedArraySim();
            AnnounceRf("Tab 6 Phased Array Pattern & MIMO Capacity simulated");
        }

        private void OnArrPolarResized(object sender, SizeChangedEventArgs e)
        {
            if (IsLoaded && _arrRes != null) DrawArrayPolarPattern(_arrRes);
        }

        private void OnArrModeToggle(object sender, RoutedEventArgs e)
        {
            bool is3d = Arr3DToggle != null && Arr3DToggle.IsChecked == true;
            if (ArrPolarCanvas != null) ArrPolarCanvas.Visibility = is3d ? Visibility.Collapsed : Visibility.Visible;
            if (ArrPolar3DPlot != null) ArrPolar3DPlot.Visibility = is3d ? Visibility.Visible : Visibility.Collapsed;
            if (is3d && _arrRes != null && ArrPolar3DPlot != null)
                ArrPolar3DPlot.SetPolar3D(_arrRes.AnglesDeg, _arrRes.PatternDb);
        }

        private void RunPhasedArraySim()
        {
            int n = Math.Max(2, (int)Math.Round(ParseD(ArrNBox, 16)));
            double dLam = ParseD(ArrDlamBox, 0.5);
            double steer = ParseD(ArrSteerBox, 25.0);
            var taper = (ArrayTaperKind)(ArrTaperCombo != null ? Math.Max(0, ArrTaperCombo.SelectedIndex) : 2);
            int pBits = (int)Math.Round(ParseD(ArrPhaseBitsBox, 4));
            int fail = (int)Math.Round(ParseD(ArrFailIdxBox, -1));
            int nt = Math.Max(1, (int)Math.Round(ParseD(MimoNtBox, 4)));
            int nr = Math.Max(1, (int)Math.Round(ParseD(MimoNrBox, 4)));

            _arrRes = RfLabEngine.SimulatePhasedArrayAndMimo(n, dLam, steer, taper, pBits, fail, nt, nr);
            if (ArrReadoutBox != null) ArrReadoutBox.Text = _arrRes.Summary;

            DrawArrayPolarPattern(_arrRes);
            if (ArrPolar3DPlot != null && Arr3DToggle != null && Arr3DToggle.IsChecked == true)
                ArrPolar3DPlot.SetPolar3D(_arrRes.AnglesDeg, _arrRes.PatternDb);
            ArrPatChart.ClearAll();
            ArrPatChart.SetParametricData(2, _arrRes.AnglesDeg, _arrRes.PatternDb);
            ArrPatChart.ZoomExtents();

            MimoCapChart.ClearAll();
            MimoCapChart.SetParametricData(1, _arrRes.SnrSweepDb, _arrRes.MimoWaterfillCap);
            MimoCapChart.SetParametricData(2, _arrRes.SnrSweepDb, _arrRes.MimoEqualCap);
            MimoCapChart.SetParametricData(3, _arrRes.SnrSweepDb, _arrRes.SisoCap);
            MimoCapChart.ZoomExtents();
        }

        // ==================================================================
        // TAB 7: PhD / POSTDOC — DOA MUSIC · RADAR · DPD
        // ==================================================================
        private void OnPhdModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && _tabInit[6]) RunPhdLabSim();
        }

        private void OnRunPhdLab(object sender, RoutedEventArgs e)
        {
            RunPhdLabSim();
            AnnounceRf("Tab 7 PhD/Postdoc simulation completed");
        }

        private void OnPhdModeToggle(object sender, RoutedEventArgs e)
        {
            bool is3d = Phd3DToggle != null && Phd3DToggle.IsChecked == true;
            int mode = PhdModeCombo != null ? Math.Max(0, PhdModeCombo.SelectedIndex) : 0;
            if (mode == 1)
            {
                PhdHeatmapChart.Visibility = is3d ? Visibility.Collapsed : Visibility.Visible;
                PhdRadar3DPlot.Visibility = is3d ? Visibility.Visible : Visibility.Collapsed;
                if (is3d && _radarRes != null) PhdRadar3DPlot.SetSurfaceData(_radarRes.HeatmapDb, -50.0, 0.0, "dB");
            }
        }

        private void RunPhdLabSim()
        {
            int mode = PhdModeCombo != null ? Math.Max(0, PhdModeCombo.SelectedIndex) : 0;
            PhdTopChart.ClearAll();
            PhdBotChart.ClearAll();
            if (Phd3DToggle != null) Phd3DToggle.Visibility = (mode == 1) ? Visibility.Visible : Visibility.Collapsed;

            if (mode == 0)
            {
                PhdHeatmapChart.Visibility = Visibility.Collapsed;
                PhdRadar3DPlot.Visibility = Visibility.Collapsed;
                PhdTopChart.Visibility = Visibility.Visible;

                int m = Math.Max(4, (int)Math.Round(ParseD(PhdSensorsBox, 10)));
                double snr = ParseD(PhdSnrBox, 15.0);
                var angList = new List<double>();
                foreach (string tok in (PhdAnglesBox.Text ?? "-24,12,21").Split(','))
                {
                    double a;
                    if (double.TryParse(tok.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out a))
                        angList.Add(a);
                }
                if (angList.Count == 0) angList.Add(15.0);

                _doaRes = RfLabEngine.SimulateArrayDoaMusic(m, angList.ToArray(), snr, 200);
                PhdTopTitle.Text = "SUBSPACE DOA: ■ MUSIC (Cyan)  ■ Capon MVDR (Green)  --- Bartlett";
                PhdTopChart.SetAxisStyle("Angle θ (deg)", "Normalized Pseudospectrum (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                PhdTopChart.SetParametricData(2, _doaRes.AnglesDeg, _doaRes.MusicDb);
                PhdTopChart.SetParametricData(1, _doaRes.AnglesDeg, _doaRes.CaponDb);
                PhdTopChart.SetParametricData(3, _doaRes.AnglesDeg, _doaRes.BartlettDb);
                PhdTopChart.ZoomExtents();

                var idx = new double[_doaRes.Eigenvalues.Length];
                for (int i = 0; i < idx.Length; i++) idx[i] = i + 1;
                PhdBotTitle.Text = "SPATIAL COVARIANCE EIGENVALUES λ_i (Signal vs Noise Subspace)";
                PhdBotChart.SetAxisStyle("Eigenvalue Index", "λ_i", AxisTickStyle.Plain, AxisTickStyle.Plain);
                PhdBotChart.SetParametricData(0, idx, _doaRes.Eigenvalues);
                PhdBotChart.ZoomExtents();

                PhdReadoutBox.Text = _doaRes.Summary;
            }
            else if (mode == 1)
            {
                PhdTopChart.Visibility = Visibility.Collapsed;
                bool is3d = Phd3DToggle != null && Phd3DToggle.IsChecked == true;
                PhdHeatmapChart.Visibility = is3d ? Visibility.Collapsed : Visibility.Visible;
                PhdRadar3DPlot.Visibility = is3d ? Visibility.Visible : Visibility.Collapsed;

                double fcGhz = ParseD(PhdRadarFcBox, 10.0);
                double bwMhz = ParseD(PhdRadarBwBox, 25.0);
                int pulses = Math.Max(8, (int)Math.Round(ParseD(PhdRadarPulsesBox, 24)));
                double priUs = ParseD(PhdRadarPriBox, 45.0);
                double snr = ParseD(PhdSnrBox, 15.0);

                _radarRes = RfLabEngine.SimulateRadarRangeDoppler(fcGhz, bwMhz, 6.0, priUs, pulses, snr);
                PhdTopTitle.Text = "2D LFM RADAR RANGE-DOPPLER AMBIGUITY MAP (dB)";
                double rStep = _radarRes.RangeAxisKm.Length > 1 ? _radarRes.RangeAxisKm[1] - _radarRes.RangeAxisKm[0] : 0.01;
                double v0 = _radarRes.VelocityAxisMps.Length > 0 ? _radarRes.VelocityAxisMps[0] : -100.0;
                double vStep = _radarRes.VelocityAxisMps.Length > 1 ? _radarRes.VelocityAxisMps[1] - _radarRes.VelocityAxisMps[0] : 1.0;

                PhdHeatmapChart.SetAxisTitles("Range (km)", "Doppler Velocity (m/s)");
                PhdHeatmapChart.SetSignedData(_radarRes.HeatmapDb, 0.0, rStep, v0, vStep);
                PhdHeatmapChart.SetColorRange(-50.0, 0.0);
                PhdHeatmapChart.ShowLegend(true);
                PhdHeatmapChart.FitToHome();
                if (is3d) PhdRadar3DPlot.SetSurfaceData(_radarRes.HeatmapDb, -50.0, 0.0, "dB");

                PhdBotTitle.Text = "COMPRESSED RANGE PROFILE (Cyan) + IEEE Std 686 CA-CFAR THRESHOLD (Orange)";
                PhdBotChart.SetAxisStyle("Range (km)", "Magnitude (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                PhdBotChart.SetParametricData(2, _radarRes.RangeAxisKm, _radarRes.ZeroDopplerProfileDb);
                PhdBotChart.SetParametricData(0, _radarRes.RangeAxisKm, _radarRes.CfarThresholdDb);
                PhdBotChart.ZoomExtents();

                PhdReadoutBox.Text = _radarRes.Summary;
            }
            else
            {
                PhdHeatmapChart.Visibility = Visibility.Collapsed;
                PhdRadar3DPlot.Visibility = Visibility.Collapsed;
                PhdTopChart.Visibility = Visibility.Visible;

                double drive = ParseD(PhdDpdDriveBox, 1.35);
                int order = Math.Max(3, (int)Math.Round(ParseD(PhdDpdOrderBox, 5)));
                int mem = Math.Max(1, (int)Math.Round(ParseD(PhdDpdMemBox, 3)));

                _dpdRes = RfLabEngine.SimulateMemoryPolynomialDpd(drive, order, mem);
                PhdTopTitle.Text = "PA SPECTRAL REGROWTH: ■ Without DPD (Orange)  ■ With Memory-Poly DPD (Green)";
                PhdTopChart.SetAxisStyle("Baseband Offset (Hz)", "PSD (dB/Hz)", AxisTickStyle.Si, AxisTickStyle.Plain);
                PhdTopChart.SetParametricData(0, _dpdRes.FreqHz, _dpdRes.SpecBeforeDpdDb);
                PhdTopChart.SetParametricData(1, _dpdRes.FreqHz, _dpdRes.SpecAfterDpdDb);
                PhdTopChart.ZoomExtents();

                PhdBotTitle.Text = "AM/AM ENVELOPE LINEARITY: ■ Uncorrected PA  ■ DPD Linearized";
                PhdBotChart.SetAxisStyle("|x_in|", "|y_out|", AxisTickStyle.Plain, AxisTickStyle.Plain);
                PhdBotChart.SetScatterMode(0, true);
                PhdBotChart.SetScatterMode(1, true);
                PhdBotChart.SetParametricData(0, _dpdRes.PinEnv, _dpdRes.PoutBeforeEnv);
                PhdBotChart.SetParametricData(1, _dpdRes.PinEnv, _dpdRes.PoutAfterEnv);
                PhdBotChart.ZoomExtents();

                PhdReadoutBox.Text = _dpdRes.Summary;
            }
        }

        // ==================================================================
        // CANVAS SMITH CHART & POLAR RADIATION RENDERERS
        // ==================================================================
        private static void DrawSmithChart(Canvas cv, double[] trackRe, double[] trackIm, Complex startPt, Complex endPt)
        {
            if (cv == null) return;
            cv.Children.Clear();
            double w = cv.ActualWidth > 40 ? cv.ActualWidth : 340.0;
            double h = cv.ActualHeight > 40 ? cv.ActualHeight : 340.0;
            double cx = w * 0.5, cy = h * 0.5;
            double rad = Math.Max(40.0, Math.Min(w, h) * 0.44);

            var gridBrush = new SolidColorBrush(Color.FromArgb(85, 110, 145, 185));
            var outerBrush = new SolidColorBrush(Color.FromRgb(120, 175, 220));
            var trackBrush = new SolidColorBrush(Color.FromRgb(0, 215, 230));
            var startBrush = new SolidColorBrush(Color.FromRgb(255, 148, 48));
            var endBrush = new SolidColorBrush(Color.FromRgb(64, 220, 134));

            // Constant-r circles: r = 0, 0.2, 0.5, 1.0, 2.0, 5.0
            double[] rVals = { 0.0, 0.2, 0.5, 1.0, 2.0, 5.0 };
            for (int i = 0; i < rVals.Length; i++)
            {
                double r = rVals[i];
                double cr = rad / (1.0 + r);
                double uCenter = r / (1.0 + r);
                var ell = new Ellipse
                {
                    Width = 2.0 * cr,
                    Height = 2.0 * cr,
                    Stroke = i == 0 ? outerBrush : gridBrush,
                    StrokeThickness = i == 0 ? 1.6 : 0.9
                };
                Canvas.SetLeft(ell, cx + uCenter * rad - cr);
                Canvas.SetTop(ell, cy - cr);
                cv.Children.Add(ell);
            }
            // Real axis
            cv.Children.Add(new Line { X1 = cx - rad, Y1 = cy, X2 = cx + rad, Y2 = cy, Stroke = gridBrush, StrokeThickness = 1.0 });

            // Constant-x arcs clipped inside unit circle: x = ±0.5, ±1.0, ±2.0
            double[] xVals = { 0.5, -0.5, 1.0, -1.0, 2.0, -2.0 };
            foreach (double x in xVals)
            {
                var poly = new Polyline { Stroke = gridBrush, StrokeThickness = 0.8 };
                for (int k = 0; k <= 64; k++)
                {
                    double r = 0.0 + 12.0 * k / 64.0;
                    Complex z = new Complex(r, x);
                    Complex g = (z - 1.0) / (z + 1.0);
                    poly.Points.Add(new Point(cx + g.Real * rad, cy - g.Imaginary * rad));
                }
                cv.Children.Add(poly);
            }

            // Constant-Q = 2.0 arcs (|X|/R = Q -> upper & lower impedance Q-contours)
            var qBrush = new SolidColorBrush(Color.FromArgb(95, 110, 220, 145));
            for (int sign = -1; sign <= 1; sign += 2)
            {
                var qPoly = new Polyline { Stroke = qBrush, StrokeThickness = 0.9, StrokeDashArray = new DoubleCollection { 3, 3 } };
                for (int k = 0; k <= 72; k++)
                {
                    double r = 0.02 + 12.0 * k / 72.0;
                    Complex z = new Complex(r, sign * 2.0 * r);
                    Complex g = (z - 1.0) / (z + 1.0);
                    qPoly.Points.Add(new Point(cx + g.Real * rad, cy - g.Imaginary * rad));
                }
                cv.Children.Add(qPoly);
            }

            // VSWR = 2.0 circle (|Gamma| = 1/3)
            double rSwr2 = rad / 3.0;
            var swr2 = new Ellipse
            {
                Width = 2.0 * rSwr2,
                Height = 2.0 * rSwr2,
                Stroke = new SolidColorBrush(Color.FromArgb(145, 242, 201, 76)),
                StrokeThickness = 1.0,
                StrokeDashArray = new DoubleCollection { 4, 3 }
            };
            Canvas.SetLeft(swr2, cx - rSwr2);
            Canvas.SetTop(swr2, cy - rSwr2);
            cv.Children.Add(swr2);

            // Trace trajectory
            if (trackRe != null && trackIm != null && trackRe.Length > 1)
            {
                var trace = new Polyline { Stroke = trackBrush, StrokeThickness = 2.2 };
                for (int i = 0; i < trackRe.Length; i++)
                    trace.Points.Add(new Point(cx + trackRe[i] * rad, cy - trackIm[i] * rad));
                cv.Children.Add(trace);
            }

            DrawSmithMarker(cv, cx + startPt.Real * rad, cy - startPt.Imaginary * rad, startBrush, "Load / Start");
            DrawSmithMarker(cv, cx + endPt.Real * rad, cy - endPt.Imaginary * rad, endBrush, "In / Match");
        }

        private static void DrawSmithMarker(Canvas cv, double x, double y, Brush b, string label)
        {
            var dot = new Ellipse { Width = 9, Height = 9, Fill = b, Stroke = Brushes.White, StrokeThickness = 1.2 };
            Canvas.SetLeft(dot, x - 4.5);
            Canvas.SetTop(dot, y - 4.5);
            cv.Children.Add(dot);
            var tb = new TextBlock { Text = label, Foreground = b, FontSize = 10, FontFamily = new FontFamily("Consolas") };
            Canvas.SetLeft(tb, x + 7);
            Canvas.SetTop(tb, y - 7);
            cv.Children.Add(tb);
        }

        private void DrawArrayPolarPattern(PhasedArrayResult arr)
        {
            if (ArrPolarCanvas == null || arr == null) return;
            Canvas cv = ArrPolarCanvas;
            cv.Children.Clear();
            double w = cv.ActualWidth > 40 ? cv.ActualWidth : 280.0;
            double h = cv.ActualHeight > 40 ? cv.ActualHeight : 240.0;
            double cx = w * 0.5, cy = h * 0.85;
            double rad = Math.Max(40.0, Math.Min(w * 0.45, h * 0.75));
            var grid = new SolidColorBrush(Color.FromArgb(80, 120, 150, 190));
            var beam = new SolidColorBrush(Color.FromRgb(0, 215, 230));

            for (int r = 1; r <= 4; r++)
            {
                double rr = rad * r / 4.0;
                var arc = new Polyline { Stroke = grid, StrokeThickness = 0.9 };
                for (int a = -90; a <= 90; a += 5)
                {
                    double th = a * Math.PI / 180.0;
                    arc.Points.Add(new Point(cx + rr * Math.Sin(th), cy - rr * Math.Cos(th)));
                }
                cv.Children.Add(arc);
            }
            cv.Children.Add(new Line { X1 = cx - rad, Y1 = cy, X2 = cx + rad, Y2 = cy, Stroke = grid, StrokeThickness = 1.0 });
            cv.Children.Add(new Line { X1 = cx, Y1 = cy, X2 = cx, Y2 = cy - rad, Stroke = grid, StrokeThickness = 1.0 });

            var pat = new Polyline { Stroke = beam, StrokeThickness = 2.2 };
            for (int i = 0; i < arr.PolarX.Length; i++)
                pat.Points.Add(new Point(cx + arr.PolarX[i] * rad, cy - arr.PolarY[i] * rad));
            cv.Children.Add(pat);
        }

        private static double ParseD(TextBox tb, double fallback)
        {
            if (tb == null) return fallback;
            double v;
            return double.TryParse(tb.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)
                && !double.IsNaN(v) && !double.IsInfinity(v)
                ? v
                : fallback;
        }
    }
}
