// =====================================================================
// ENF OcsFFT — App / Views / RfLabWindow.Advanced.cs
// ---------------------------------------------------------------------
// Partial extension of RfLabWindow for Tab 8:
//   1. Interactive Smith Ladder Trajectory
//   2. Rectangular Waveguide Modal Analyzer (TE_mn / TM_mn)
//   3. Butterworth / Chebyshev RF Filter with Finite-Q Loss
//   4. LNA Stability/Noise/Gain Circles + 1-Port VNA OSL Calibration
//   5. Digital Comm BER vs Eb/N0 (AWGN / Rayleigh / Rician)
//   6. IEEE 802.11 OFDM Transceiver (CP + CFO + LS Pilot Eq + EVM)
//   7. 3D UPA Planar Phased Array (NativeMesh3DPlot Surface)
//   8. 77 GHz Automotive FMCW 2D-FFT Radar + CA-CFAR
//   9. Memory-Polynomial DPD & ESPRIT Coherent Multipath DOA
//  10. RF Monte Carlo Tolerance Envelope & Guided RF Lab Auto-Grader
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Pipeline;
using Enf.OcsFFT.Core.Rf;
using Enf.OcsFFT.Core.Signals;
using Microsoft.Win32;

namespace Enf.OcsFFT.App.Views
{
    public partial class RfLabWindow
    {
        private bool _rfTheoryFarsi;

        public void SelectLabTabByQuery(string query)
        {
            if (string.IsNullOrWhiteSpace(query) || RfTabs == null) return;
            for (int i = 0; i < RfTabs.Items.Count; i++)
            {
                var ti = RfTabs.Items[i] as TabItem;
                if (ti != null && Convert.ToString(ti.Header, CultureInfo.InvariantCulture).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    if (ti.Visibility != Visibility.Visible && RfTierCombo != null)
                        RfTierCombo.SelectedIndex = 0;
                    if (i == 7) SetRfParametersExpanded(true);
                    RfTabs.SelectedIndex = i;
                    return;
                }
            }
            if (RfAdvModeCombo != null)
            {
                for (int m = 0; m < RfAdvModeCombo.Items.Count; m++)
                {
                    var ci = RfAdvModeCombo.Items[m] as ComboBoxItem;
                    if (ci != null && Convert.ToString(ci.Content, CultureInfo.InvariantCulture).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        JumpToRfAdvModule(m);
                        return;
                    }
                }
            }
        }

        private void OnToggleRfTheoryDrawer(object sender, RoutedEventArgs e)
        {
            if (RfTheoryDrawer == null || RfTheoryDrawerBtn == null) return;
            RfTheoryDrawer.Visibility = RfTheoryDrawerBtn.IsChecked == true ? Visibility.Visible : Visibility.Collapsed;
            UpdateRfTheoryDrawer();
        }

        private void OnCloseRfTheoryDrawer(object sender, RoutedEventArgs e)
        {
            if (RfTheoryDrawer != null) RfTheoryDrawer.Visibility = Visibility.Collapsed;
            if (RfTheoryDrawerBtn != null) RfTheoryDrawerBtn.IsChecked = false;
        }

        private void OnToggleRfTheoryLang(object sender, RoutedEventArgs e)
        {
            _rfTheoryFarsi = !_rfTheoryFarsi;
            UpdateRfTheoryDrawer();
        }

        private void UpdateRfTheoryDrawer()
        {
            if (RfTheoryText == null) return;
            if (_rfTheoryFarsi)
            {
                RfTheoryText.FlowDirection = FlowDirection.RightToLeft;
                RfTheoryText.Text = "تئوری استاندارد RF (IEEE 287 / IEEE 145 / 3GPP TS 38.211): "
                    + "ضریب بازتاب Γ=(Z_L-Z0)/(Z_L+Z0)، نسبت موج ایستاده VSWR=(1+|Γ|)/(1-|Γ|)، عمق نفوذ δ=1/√(πfμσ)، "
                    + "ظرفیت کانال مایمو C=Σlog2(1+P_i·λ_i/N0) و شکل‌دهی پرتو ترکیبی OMP در موج میلی‌متری.";
            }
            else
            {
                RfTheoryText.FlowDirection = FlowDirection.LeftToRight;
                RfTheoryText.Text = "IEEE RF Theory (IEEE 287 / 145 / 3GPP 38.901): Γ=(Z_L-Z0)/(Z_L+Z0), VSWR=(1+|Γ|)/(1-|Γ|), Skin Depth δ=1/√(πfμσ), "
                    + "Circular Waveguide fc_mn = c·p_mn/(2πa), Water-Filling MIMO Capacity, & Hybrid Analog-Digital OMP Beamforming.";
            }
        }

        private void OnPinRfAdvRef(object sender, RoutedEventArgs e)
        {
            if (RfAdvTopChart != null) RfAdvTopChart.PinReferenceTrace(0, "Pinned");
            if (RfAdvBotChart != null) RfAdvBotChart.PinReferenceTrace(0, "Pinned");
        }

        private void OnClearRfAdvRef(object sender, RoutedEventArgs e)
        {
            if (RfAdvTopChart != null) RfAdvTopChart.ClearReferenceTrace();
            if (RfAdvBotChart != null) RfAdvBotChart.ClearReferenceTrace();
        }

        private void OnPullLiveHwTapRf(object sender, RoutedEventArgs e)
        {
            ScopeTapRunHeader hdr = ScopeTapHub.Current;
            if (hdr == null || hdr.SampleRateHz <= 0.0 || ScopeTapHub.Channels.Length == 0)
            {
                RfAdvReadoutBox.Text = "No live ScopeTapHub board running — start Oscilloscope acquisition to stream live RF I/Q into Tab 8!";
                return;
            }
            var buf = new double[1024];
            int n;
            double fs = hdr.SampleRateHz;
            if (ScopeTapHub.IsPlanarFftActiveFor(hdr))
            {
                Enf.OcsFFT.Core.Acquisition.PlanarFftSnapshotInfo pInfo;
                if (!ScopeTapHub.TrySnapshotLatestPlanarFft(hdr, 0, buf, out pInfo)) return;
                n = pInfo.Copied;
                if (pInfo.SampleRateHz > 0.0) fs = pInfo.SampleRateHz;
            }
            else
            {
                n = ScopeTapHub.Channels[0].SnapshotLatest(buf);
            }
            if (n < 16) return;
            var xs = new double[n];
            var ys = new double[n];
            for (int i = 0; i < n; i++) { xs[i] = i / fs * 1e6; ys[i] = buf[i]; }
            RfAdvTopChart.Visibility = Visibility.Visible;
            RfAdvMesh3D.Visibility = Visibility.Collapsed;
            RfAdvSmithChart.Visibility = Visibility.Collapsed;
            RfAdvHeatmap.Visibility = Visibility.Collapsed;
            if (RfAdvCadLayout != null) RfAdvCadLayout.Visibility = Visibility.Collapsed;
            if (RfAdv3dScene != null) RfAdv3dScene.Visibility = Visibility.Collapsed;
            RfAdvTopChart.ClearAll();
            RfAdvTopChart.SetParametricData(0, xs, ys);
            RfAdvTopChart.ZoomExtents();
            RecordRfExportData(xs, ys, "Time (us)", "CH1 (real, raw)", "live ScopeTapHub capture (real CH1, NOT I/Q)", fs);
            // This button streams ONE scope channel. It is not an I/Q measurement: without
            // that statement a single real waveform is easily misread as complex baseband.
            RfAdvReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                "Live ScopeTapHub capture (real CH1 waveform, NOT I/Q): {0} samples @ {1:F0} Hz"
                + " | no RF calibration and no downconversion applied. Use the IQ Constellation pull for CH1/CH2 pairing.",
                n, hdr.SampleRateHz);
        }
        private void InitializeRfAdvCharts()
        {
            if (RfAdvTopChart == null) return;
            SetupChart(RfAdvTopChart, "Re(Γ) / Freq / Angle", "Im(Γ) / dB / BER", AxisTickStyle.Plain, AxisTickStyle.Plain);
            SetupChart(RfAdvBotChart, "Freq / Subcarrier / Angle", "Magnitude (dB) / Q", AxisTickStyle.Plain, AxisTickStyle.Plain);
            if (RfAdvSmithChart != null)
            {
                RfAdvSmithChart.ImpedanceChanged += delegate
                {
                    if (RfAdvReadoutBox != null)
                    {
                        Complex g = RfAdvSmithChart.Gamma;
                        double mag = g.Magnitude;
                        double vswr = (1.0 + mag) / Math.Max(1e-4, 1.0 - mag);
                        RfAdvReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                            "Interactive Smith Drag: Γ={0:F3}∠{1:F1}° | VSWR={2:F2}:1",
                            mag, g.Phase * 180.0 / Math.PI, vswr);
                    }
                };
            }
        }

        private void OnRfAdvParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingRfCatalog) return;
            if (IsLoaded && _tabInit.Length > 7 && _tabInit[7])
            {
                RefreshRfCatalogList();
                RunRfAdvModule();
            }
        }

        private void OnRunRfAdvModule(object sender, RoutedEventArgs e)
        {
            RunRfAdvModule();
            AnnounceRf("Tab 8 Advanced RF Module updated");
        }

        private int _rfOfflineCycle;
        private readonly List<T2SmithStepElement> _customSmithSteps = new List<T2SmithStepElement>();
        /// <summary>The demo ladder is installed ONCE (RF-34), so that Reset
        /// leaves an empty ladder instead of resurrecting it.</summary>
        private bool _smithLadderSeeded;
        private string _loadedS2pText;
        private bool[,] _customFdtdPec;
        private int _fdtdBarrierStage;
        // RF-07 (the RF audit): the export record is a real run's trace or
        // NOTHING — never the {0,0} placeholder this used to start with, which
        // passed every "is there data?" length check while holding no data.
        private double[] _lastRfX;
        private double[] _lastRfY;
        private bool _hasCurrentExportData;
        private long _rfExportGeneration;
        /// <summary>Capture rate of the exported trace when it is time-domain,
        /// NaN when it is not (sweeps, Smith contours...). The DSP Lab bridge
        /// has no sweep axis, so a NaN means the published payload carries an
        /// ASSUMED rate, stated as such in the readout.</summary>
        private double _lastRfFs = double.NaN;

        /// <summary>Forget the exportable trace: the current charts are about
        /// to be cleared, so the trace that export used to see belongs to a
        /// run that is about to be replaced. Export refuses until a run
        /// re-arms the record with its own arrays.</summary>
        private void InvalidateRfExportData(string why)
        {
            _hasCurrentExportData = false;
            _lastRfX = null;
            _lastRfY = null;
            _lastRfFs = double.NaN;
            _rfExportGeneration++;
            _lastRfSource = why;
        }

        // RF-70, done properly this time. The exports used to always say
        // "Freq / Offset / Angle" against "Magnitude / dB", whatever the arrays
        // happened to hold, and the arrays were only assigned by 18 of the 26
        // modes -- so exporting after an unassigned mode silently combined that
        // mode's title with the previous mode's numbers. Relabelling the axis was
        // not enough (the old "FIX RF-70" comment did only that). The labels are
        // now captured WITH the arrays, at the moment they are set, so a report
        // can never pair data with an axis it was not measured on.
        private string _lastRfXLabel = "Freq / Offset / Angle";
        private string _lastRfYLabel = "Magnitude / dB";
        private string _lastRfSource = "no sweep has run yet";

        /// <summary>Record the pair an export would use, with the labels and the
        /// name of the mode that produced it. This is the ONLY assignment that
        /// may re-arm export.</summary>
        private void RecordRfExportData(double[] x, double[] y, string xLabel, string yLabel, string source)
        {
            RecordRfExportData(x, y, xLabel, yLabel, source, double.NaN);
        }

        private void RecordRfExportData(double[] x, double[] y, string xLabel, string yLabel, string source, double sampleRateHz)
        {
            _lastRfX = x;
            _lastRfY = y;
            _lastRfXLabel = xLabel ?? "X";
            _lastRfYLabel = yLabel ?? "Y";
            _lastRfSource = source ?? "";
            _lastRfFs = sampleRateHz;
            _rfExportGeneration++;
            _hasCurrentExportData = x != null && y != null && y.Length >= 2;
        }

        private void OnRfSmithTuneChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || RfSmithTuneSlider == null) return;
            if (_customSmithSteps.Count == 0)
            {
                _customSmithSteps.Add(new T2SmithStepElement { Kind = T2SmithElementKind.ShuntCapacitor, Value = 1.6 });
                _customSmithSteps.Add(new T2SmithStepElement { Kind = T2SmithElementKind.SeriesInductor, Value = RfSmithTuneSlider.Value });
            }
            else
            {
                // RF-69 fix: the slider edits the last element's value, but only
                // when that element is one the slider can meaningfully scale.
                // Writing a 0.2..15 slide range into an OpenStubLambda element
                // (whose value is a fraction of a wavelength, 0..0.25) produced a
                // 60x-too-long stub -- a geometry that cannot exist.
                T2SmithStepElement last = _customSmithSteps[_customSmithSteps.Count - 1];
                double v = RfSmithTuneSlider.Value;
                switch (last.Kind)
                {
                    case T2SmithElementKind.OpenStubLambda:
                    case T2SmithElementKind.ShortStubLambda:
                        // Stub lengths are electrical fractions; clamp rather than
                        // silently writing an impossible length.
                        last.Value = Math.Max(0.001, Math.Min(0.25, v / 60.0));
                        break;
                    default:
                        last.Value = v;
                        break;
                }
            }
            if (RfAdvModeCombo != null && RfAdvModeCombo.SelectedIndex != 45)
                RfAdvModeCombo.SelectedIndex = 45;
            else
                RunRfAdvModule();
        }

        private void OnToggleFdtdBarrierRf(object sender, RoutedEventArgs e)
        {
            _customFdtdPec = new bool[24, 32];
            _fdtdBarrierStage = (_fdtdBarrierStage + 1) % 3;
            if (_fdtdBarrierStage == 1)
            {
                for (int r = 0; r < 24; r++)
                    if (r < 9 || r > 14) _customFdtdPec[r, 15] = true; // Single-slit iris
            }
            else if (_fdtdBarrierStage == 2)
            {
                for (int r = 0; r < 24; r++)
                    if (r != 7 && r != 16) _customFdtdPec[r, 15] = true; // Double-slit metamaterial iris
            }
            if (RfAdvModeCombo != null) RfAdvModeCombo.SelectedIndex = 56;
            RunRfAdvModule();
        }

        private void OnExportGerberRf(object sender, RoutedEventArgs e)
        {
            double fGhz = RfAdvClampDouble(RfAdvParseDouble(RfAdvFreqBox != null ? RfAdvFreqBox.Text : "2.45", 2.45), 0.3, 40.0);
            RfPreComplianceGerberResult res = RfPhaseV2Engine.RunRfPreComplianceAndGerber(fGhz);
            var dlg = new SaveFileDialog { Filter = "Gerber RS-274X (*.gbr)|*.gbr", FileName = "MicrostripPatch.gbr" };
            if (dlg.ShowDialog() == true)
            {
                try { File.WriteAllText(dlg.FileName, res.GerberRs274x, Encoding.ASCII); }
                catch (Exception ex) { if (RfAdvReadoutBox != null) RfAdvReadoutBox.Text = "Gerber export failed: " + ex.Message; return; }
            }
            if (RfAdvReadoutBox != null) RfAdvReadoutBox.Text = res.Summary + "\r\n\r\n" + res.GerberRs274x;
        }

        // FIX RF-70: HTML+SVG now snapshots current mode data at export time, not last 51-70
        private void OnExportHtmlReportRf(object sender, RoutedEventArgs e)
        {
            if (!_hasCurrentExportData)
            {
                if (RfAdvReadoutBox != null)
                    RfAdvReadoutBox.Text = "Nothing to export: " + _lastRfSource
                        + ". The report needs the trace from the mode that produced it; run a mode that draws a sweep first.";
                return;
            }
            string html = PhaseV1OfflineAndSpiceEngine.BuildSelfContainedHtmlSvgReport(
                "ENF Instrument Studio RF & Microwave Report", "IEEE Std 287 / IEEE 145 / IEEE 802.11 / CISPR 32",
                RfAdvReadoutBox != null ? RfAdvReadoutBox.Text : "", _lastRfX, _lastRfY, _lastRfXLabel, _lastRfYLabel);
            var dlg = new SaveFileDialog { Filter = "Self-Contained HTML Report (*.html)|*.html", FileName = "OcsFFT_RF_Report.html" };
            // RF-40 fix: a CANCELLED dialog is not a success. The old code
            // announced "Report Exported" outside the if, so pressing Cancel
            // still claimed the file was written -- and it also overwrote the
            // readout the user was reading.
            if (dlg.ShowDialog() != true) return;
            try { File.WriteAllText(dlg.FileName, html, new UTF8Encoding(false)); }
            catch (Exception ex)
            {
                if (RfAdvReadoutBox != null) RfAdvReadoutBox.Text = "HTML export failed: " + ex.Message;
                return;
            }
            if (RfAdvReadoutBox != null)
                RfAdvReadoutBox.Text = "Self-Contained RF HTML+SVG Offline Report Exported (" + html.Length + " bytes).";
        }

        private void OnLoadVnaCalS2pRf(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Touchstone Calibration / DUT (*.s1p;*.s2p)|*.s1p;*.s2p|All files (*.*)|*.*" };
            if (dlg.ShowDialog() == true)
            {
                try { _loadedS2pText = File.ReadAllText(dlg.FileName, Encoding.UTF8); }
                catch (Exception ex) { if (RfAdvReadoutBox != null) RfAdvReadoutBox.Text = "Touchstone load failed: " + ex.Message; return; }
            }
            if (RfAdvModeCombo != null) RfAdvModeCombo.SelectedIndex = 59;
            RunRfAdvModule();
        }

        private void OnToggleSmithAdmittanceRf(object sender, RoutedEventArgs e)
        {
            if (RfAdvSmithChart != null)
            {
                RfAdvSmithChart.ToggleAdmittanceCircles();
                if (RfAdvModeCombo != null && RfAdvSmithChart.Visibility != Visibility.Visible)
                    RfAdvModeCombo.SelectedIndex = 45;
                RunRfAdvModule();
            }
        }

        private void OnShowBilingualGuideRf(object sender, RoutedEventArgs e)
        {
            BilingualLabGuide g = PhaseW1OfflineAndBatchEngine.GetBilingualGuide("RF");
            if (RfAdvReadoutBox != null)
                RfAdvReadoutBox.Text = g.StandardRef + "\r\n\r\n[EN] " + g.EnglishText + "\r\n\r\n[FA] " + g.PersianText;
        }

        /// <summary>The sample rate stamped on an RF Lab trace pushed into the
        /// DSP Lab bridge. The bridge has no notion of an RF sweep; this rate is
        /// an assumption the receiver is told about in the readout, not a
        /// measurement.</summary>
        private const double RfExportBridgeSampleRateHz = 48000.0;

        private void OnSendToDspLabRf(object sender, RoutedEventArgs e)
        {
            // RF-70: an export with nothing behind it used to publish the
            // placeholder {0,0} and say so in the same breath, so the FFT window
            // opened on a flat line that looked like data. There is now one
            // honest refusal and the reason carries the source label.
            // RF-07: the gate is the run record, not the array's length — a
            // stale or placeholder array cannot produce a believable flat line.
            double[] y = _lastRfY;
            if (!_hasCurrentExportData || y == null || y.Length < 2)
            {
                if (RfAdvReadoutBox != null)
                    RfAdvReadoutBox.Text = "Nothing to publish: " + _lastRfSource
                        + " (run #" + _rfExportGeneration.ToString(CultureInfo.InvariantCulture)
                        + "). Run a mode first -- the payload gets that mode's trace, not an empty one.";
                return;
            }
            // RF-08 (the L5/RF audit): this used to publish into the DSP Lab
            // bridge and open the FFT Analyzer — two windows with no door
            // between them, so the FFT came up empty and the payload sat in
            // the DSP Lab inbox. The bridge is consumed ONLY by DSP Lab
            // (OnBridgeStimulusPublished). The payload now goes to the
            // consumer that exists, and the readout states exactly what the
            // receiving end can and cannot know: the bridge carries no RF
            // units and no sweep axis, so the trace is raw samples at an
            // ASSUMED 48 kHz, not a calibrated RF picture.
            bool realRate = _lastRfFs > 0.0 && !double.IsNaN(_lastRfFs) && !double.IsInfinity(_lastRfFs);
            double fsToPublish = realRate ? _lastRfFs : RfExportBridgeSampleRateHz;
            Services.DspLabBridge.PublishStimulus(y, null, fsToPublish, "RF Lab: " + _lastRfSource);
            Services.DspLabBridge.RequestOpenInstrument(Enf.OcsFFT.Core.WorkbenchInstruments.DspDigitalLab);
            if (RfAdvReadoutBox != null)
                RfAdvReadoutBox.Text = "Published " + y.Length + " samples from " + _lastRfSource
                    + " (" + _lastRfYLabel + " vs " + _lastRfXLabel + ") to the DSP Lab bridge at "
                    + fsToPublish.ToString("0.###", CultureInfo.InvariantCulture) + " Hz"
                    + (realRate ? " (the capture rate)." : " (an ASSUMED rate - this trace is not time-domain; the bridge carries no units or sweep axis).")
                    + " The receiving end sees raw samples, not a calibrated RF measurement."
                    + " Modes whose trace is not time-like (frequency sweeps, Smith contours) do not become FFT data there; use the exported trace file for that.";
        }

        private void OnOpenS2pOrCf32Rf(object sender, RoutedEventArgs e)
        {
            var dlg = new OpenFileDialog { Filter = "Touchstone / Raw IQ (*.s2p;*.cf32)|*.s2p;*.cf32|All files (*.*)|*.*" };
            if (dlg.ShowDialog() != true) return;
            string ext = System.IO.Path.GetExtension(dlg.FileName).ToLowerInvariant();
            RfAdvTopChart.Visibility = Visibility.Visible;
            RfAdvMesh3D.Visibility = Visibility.Collapsed;
            RfAdvHeatmap.Visibility = Visibility.Collapsed;
            if (RfAdvSmithChart != null) RfAdvSmithChart.Visibility = Visibility.Collapsed;
            if (RfAdvCadLayout != null) RfAdvCadLayout.Visibility = Visibility.Collapsed;
            if (RfAdv3dScene != null) RfAdv3dScene.Visibility = Visibility.Collapsed;
            RfAdvTopChart.ClearAll();
            RfAdvBotChart.ClearAll();
            InvalidateRfExportData("no trace loaded yet");

            if (ext == ".s2p")
            {
                _loadedS2pText = File.ReadAllText(dlg.FileName, Encoding.UTF8);
                ParsedTouchstoneS2pResult s2p = OfflineDiskAndFormatsEngine.ParseTouchstoneS2pText(_loadedS2pText);
                if (s2p.FreqGhz.Length == 0)
                {
                    RfAdvReadoutBox.Text = "No 2-port S-parameter records found in this file; nothing plotted.";
                    return;
                }
                RecordRfExportData(s2p.FreqGhz, s2p.S21Db, "Frequency (GHz)", "|S21| (dB)", "loaded .s2p");
                RfAdvTopChart.SetParametricData(0, s2p.FreqGhz, s2p.S21Db);
                RfAdvBotChart.SetParametricData(1, s2p.FreqGhz, s2p.S11Db);
                RfAdvReadoutBox.Text = s2p.Summary
                    + " (dB magnitudes straight from the file, no calibration applied; ready for the LNA design mode)";
            }
            else
            {
                ParsedCf32Result iq = OfflineDiskAndFormatsEngine.ReadCf32IqInterleaved(File.ReadAllBytes(dlg.FileName));
                RfAdvTopChart.SetParametricData(0, iq.SampleIndex, iq.I);
                RfAdvBotChart.SetParametricData(1, iq.SampleIndex, iq.MagDb);
                RecordRfExportData(iq.SampleIndex, iq.I, "Sample index", "I (raw)", "loaded .cf32");
                RfAdvReadoutBox.Text = iq.Summary;
            }
            RfAdvTopChart.ZoomExtents();
            RfAdvBotChart.ZoomExtents();
        }

        private void OnExportDxfRf(object sender, RoutedEventArgs e)
        {
            double fGhz = RfAdvClampDouble(RfAdvParseDouble(RfAdvFreqBox != null ? RfAdvFreqBox.Text : "2.45", 2.45), 0.3, 40.0);
            var patch = Enf.OcsFFT.Core.Rf.RfAnalogEquivalentsEngine.AnalyzePatchYagiAndSwrDetector(fGhz, 4.4, 1.6);
            double wMm = patch.PatchWidthMm;
            double lMm = patch.PatchLengthMm;
            string dxf = OfflineDiskAndFormatsEngine.ExportMicrostripPatchDxf(wMm, lMm, 3.0);
            var dlg = new SaveFileDialog { Filter = "AutoCAD DXF (*.dxf)|*.dxf", FileName = "MicrostripPatch.dxf" };
            // RF-40 fix: Cancel must not announce an export. The CAD preview below
            // is still drawn (the user asked to SEE the geometry), but no message
            // claims a file was written.
            bool wrote = false;
            if (dlg.ShowDialog() == true)
            {
                try { File.WriteAllText(dlg.FileName, dxf, Encoding.ASCII); wrote = true; }
                catch (Exception ex)
                {
                    if (RfAdvReadoutBox != null) RfAdvReadoutBox.Text = "DXF export failed: " + ex.Message;
                    return;
                }
            }
            RfAdvTopChart.Visibility = Visibility.Collapsed;
            RfAdvMesh3D.Visibility = Visibility.Collapsed;
            RfAdvHeatmap.Visibility = Visibility.Collapsed;
            if (RfAdvSmithChart != null) RfAdvSmithChart.Visibility = Visibility.Collapsed;
            if (RfAdvCadLayout != null)
            {
                RfAdvCadLayout.Visibility = Visibility.Visible;
                RfAdvCadLayout.SetPatchGeometry("IEEE 145 Microstrip Patch CAD (" + fGhz.ToString("F2", CultureInfo.InvariantCulture) + " GHz)", wMm, lMm, 3.0);
            }
            RfAdvReadoutBox.Text = wrote
                ? string.Format(CultureInfo.InvariantCulture, "DXF CAD Exported: W={0:F2}mm, L={1:F2}mm ({2} bytes)", wMm, lMm, dxf.Length)
                : string.Format(CultureInfo.InvariantCulture, "DXF preview only (not saved): W={0:F2}mm, L={1:F2}mm", wMm, lMm);
        }

        private void OnExportKicadRf(object sender, RoutedEventArgs e)
        {
            double fGhz = RfAdvClampDouble(RfAdvParseDouble(RfAdvFreqBox != null ? RfAdvFreqBox.Text : "2.45", 2.45), 0.3, 40.0);
            var patch = Enf.OcsFFT.Core.Rf.RfAnalogEquivalentsEngine.AnalyzePatchYagiAndSwrDetector(fGhz, 4.4, 1.6);
            RadarCfarSfdrLayoutResult rdr = RfPhaseT2StandardEngine.RunRadarCfarSfdrAndLayout(1e-4);
            // Override KiCad footprint with frequency-correct dimensions
            string kicad = $"(module MicrostripPatch_{fGhz:F2}GHz (layer F.Cu) (fp_rect (start {-patch.PatchWidthMm/2:F2} {-patch.PatchLengthMm/2:F2}) (end {patch.PatchWidthMm/2:F2} {patch.PatchLengthMm/2:F2}) (width 0.15)))";
            rdr.KicadFootprintSnippet = kicad;
            var dlg = new SaveFileDialog { Filter = "KiCad Footprint (*.kicad_mod)|*.kicad_mod", FileName = "MicrostripPatch.kicad_mod" };
            if (dlg.ShowDialog() == true)
            {
                try { File.WriteAllText(dlg.FileName, rdr.KicadFootprintSnippet, new UTF8Encoding(false)); }
                catch (Exception ex) { if (RfAdvReadoutBox != null) RfAdvReadoutBox.Text = "KiCad export failed: " + ex.Message; return; }
            }
            RfAdvReadoutBox.Text = "KiCad Footprint Ready:\r\n" + rdr.KicadFootprintSnippet;
        }

        // FIX RF-69: Smith L/C slide now checks element type before writing value
        private void OnAddSmithSeriesLRf(object sender, RoutedEventArgs e) { AddCustomSmithStep(T2SmithElementKind.SeriesInductor, 2.2); }
        private void OnAddSmithSeriesCRf(object sender, RoutedEventArgs e) { AddCustomSmithStep(T2SmithElementKind.SeriesCapacitor, 1.8); }
        private void OnAddSmithShuntLRf(object sender, RoutedEventArgs e) { AddCustomSmithStep(T2SmithElementKind.ShuntInductor, 3.3); }
        private void OnAddSmithShuntCRf(object sender, RoutedEventArgs e) { AddCustomSmithStep(T2SmithElementKind.ShuntCapacitor, 1.5); }
        private void OnAddSmithStubRf(object sender, RoutedEventArgs e) { AddCustomSmithStep(T2SmithElementKind.OpenStubLambda, 0.06); }

        private void AddCustomSmithStep(T2SmithElementKind kind, double val)
        {
            _customSmithSteps.Add(new T2SmithStepElement { Kind = kind, Value = val });
            if (RfAdvModeCombo != null) RfAdvModeCombo.SelectedIndex = 45;
            RunRfAdvModule();
        }

        private void OnUndoSmithStepRf(object sender, RoutedEventArgs e)
        {
            if (_customSmithSteps.Count > 0) _customSmithSteps.RemoveAt(_customSmithSteps.Count - 1);
            if (RfAdvModeCombo != null) RfAdvModeCombo.SelectedIndex = 45;
            RunRfAdvModule();
        }

        private void OnResetSmithStepsRf(object sender, RoutedEventArgs e)
        {
            _customSmithSteps.Clear();
            if (RfAdvModeCombo != null) RfAdvModeCombo.SelectedIndex = 45;
            RunRfAdvModule();
        }

        private void OnRfAdvTierChanged(object sender, SelectionChangedEventArgs e)
        {
            if (RfAdvTierCombo == null || RfAdvModeCombo == null) return;
            int t = Math.Max(0, RfAdvTierCombo.SelectedIndex);
            CurriculumGuideEntry g = OfflineFirstLabPlatform.GetCurriculumGuide((CurriculumTierLevel)Math.Min(5, t + (t > 0 ? 1 : 0)), "RF");
            if (RfAdvReadoutBox != null)
                RfAdvReadoutBox.Text = g.StandardReference + "\r\n" + g.EnglishGuide + "\r\n" + g.PersianGuide;

            int firstMatch = ApplyRfAdvCatalogFilters();
            int selected = RfAdvModeCombo.SelectedIndex;
            var selectedItem = selected >= 0 && selected < RfAdvModeCombo.Items.Count
                ? RfAdvModeCombo.Items[selected] as ComboBoxItem : null;
            if ((selectedItem == null || selectedItem.Visibility != Visibility.Visible) && firstMatch >= 0)
                RfAdvModeCombo.SelectedIndex = firstMatch;
        }

        private void OnLoadOfflineDatasetRf(object sender, RoutedEventArgs e)
        {
            OfflineDatasetPayload ds = OfflineFirstLabPlatform.GetOfflineDataset(
                (_rfOfflineCycle % 2 == 0) ? OfflineDatasetKind.TouchstoneS2pLna2Port : OfflineDatasetKind.RadarLfmChirpCf32);
            _rfOfflineCycle++;
            RfAdvTopChart.Visibility = Visibility.Visible;
            RfAdvMesh3D.Visibility = Visibility.Collapsed;
            RfAdvHeatmap.Visibility = Visibility.Collapsed;
            if (RfAdvSmithChart != null) RfAdvSmithChart.Visibility = Visibility.Collapsed;
            if (RfAdvCadLayout != null) RfAdvCadLayout.Visibility = Visibility.Collapsed;
            if (RfAdv3dScene != null) RfAdv3dScene.Visibility = Visibility.Collapsed;
            RfAdvTopChart.ClearAll();
            RfAdvTopChart.SetParametricData(0, ds.AxisX, ds.ValuesY);
            RfAdvTopChart.ZoomExtents();
            RecordRfExportData(ds.AxisX, ds.ValuesY, "Axis (dataset-specific)", "Value (dataset-specific)", "offline dataset: " + ds.Title);
            RfAdvReadoutBox.Text = ds.Title + " [" + ds.StandardRef + "]\r\n" + ds.Summary + "\r\n" + ds.TextPayload;
        }

        private void OnPullDspBusRf(object sender, RoutedEventArgs e)
        {
            CrossLabBusSnapshot bus = CrossLabSignalBus.RunUnified3DomainPipeline(18.5);
            var xs = new double[bus.RfDemodSamples.Length];
            for (int i = 0; i < xs.Length; i++) xs[i] = i;
            RfAdvTopChart.Visibility = Visibility.Visible;
            RfAdvMesh3D.Visibility = Visibility.Collapsed;
            RfAdvHeatmap.Visibility = Visibility.Collapsed;
            if (RfAdvSmithChart != null) RfAdvSmithChart.Visibility = Visibility.Collapsed;
            if (RfAdvCadLayout != null) RfAdvCadLayout.Visibility = Visibility.Collapsed;
            if (RfAdv3dScene != null) RfAdv3dScene.Visibility = Visibility.Collapsed;
            RfAdvTopChart.ClearAll();
            RfAdvTopChart.SetParametricData(0, xs, bus.DspSamples);
            RfAdvTopChart.SetParametricData(1, xs, bus.RfDemodSamples);
            RfAdvTopChart.ZoomExtents();
            RecordRfExportData(xs, bus.DspSamples, "Sample index", "DspSamples (unified 3-domain)", "DSP bus pull (unified 3-domain)");
            RfAdvReadoutBox.Text = bus.UnifiedReport;
        }

        private System.Windows.Threading.DispatcherTimer _rfAdvSearchTimer;
        private int _pendingRfAdvSearchIndex = -1;

        private int ApplyRfAdvCatalogFilters()
        {
            if (RfAdvTierCombo == null || RfAdvModeCombo == null) return -1;
            int tier = Math.Max(0, Math.Min(4, RfAdvTierCombo.SelectedIndex));
            string tierCode = GetRfTierCode(tier);
            string query = RfAdvSearchBox == null ? "" : (RfAdvSearchBox.Text ?? "").Trim();
            int firstMatch = -1;

            for (int i = 0; i < RfAdvModeCombo.Items.Count; i++)
            {
                var item = RfAdvModeCombo.Items[i] as ComboBoxItem;
                if (item == null) continue;
                string text = Convert.ToString(item.Content, CultureInfo.InvariantCulture) ?? "";
                bool matchesTier = HasRfTierCode(item.Tag, tierCode);
                bool matchesQuery = query.Length == 0
                    || text.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                bool visible = matchesTier && matchesQuery;
                item.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (visible && firstMatch < 0) firstMatch = i;
            }

            RefreshRfCatalogList();
            return firstMatch;
        }

        private void OnRfAdvSearchChanged(object sender, TextChangedEventArgs e)
        {
            if (RfAdvSearchBox == null || RfAdvModeCombo == null) return;
            string q = (RfAdvSearchBox.Text ?? "").Trim();
            int firstMatch = ApplyRfAdvCatalogFilters();

            if (q.Length > 0 && firstMatch >= 0)
            {
                _pendingRfAdvSearchIndex = firstMatch;
                if (_rfAdvSearchTimer == null)
                {
                    _rfAdvSearchTimer = new System.Windows.Threading.DispatcherTimer
                    {
                        Interval = TimeSpan.FromMilliseconds(150)
                    };
                    _rfAdvSearchTimer.Tick += delegate
                    {
                        _rfAdvSearchTimer.Stop();
                        int pending = _pendingRfAdvSearchIndex;
                        _pendingRfAdvSearchIndex = -1;
                        if (pending >= 0 && RfAdvModeCombo != null && pending < RfAdvModeCombo.Items.Count)
                        {
                            var item = RfAdvModeCombo.Items[pending] as ComboBoxItem;
                            if (item != null && item.Visibility == Visibility.Visible)
                                RfAdvModeCombo.SelectedIndex = pending;
                        }
                    };
                }
                _rfAdvSearchTimer.Stop();
                _rfAdvSearchTimer.Start();
            }
            else if (_rfAdvSearchTimer != null)
            {
                _rfAdvSearchTimer.Stop();
                _pendingRfAdvSearchIndex = -1;
            }
        }

        private bool _syncingRfCatalog;

        private static string GetRfTierBadgeText(object tag)
        {
            string codes = Convert.ToString(tag, CultureInfo.InvariantCulture) ?? "";
            string[] values = codes.Split(',');
            var labels = new List<string>();
            for (int i = 0; i < values.Length; i++)
            {
                switch (values[i].Trim())
                {
                    case "D": labels.Add("Diploma"); break;
                    case "B": labels.Add("B.Sc."); break;
                    case "M": labels.Add("M.Sc."); break;
                    case "P": labels.Add("Ph.D."); break;
                }
            }
            return string.Join(" · ", labels.ToArray());
        }

        private void RefreshRfCatalogList()
        {
            if (RfAdvCatalogList == null || RfAdvModeCombo == null) return;
            _syncingRfCatalog = true;
            try
            {
                RfAdvCatalogList.Items.Clear();
                int activeMode = RfAdvModeCombo.SelectedIndex;
                for (int i = 0; i < RfAdvModeCombo.Items.Count; i++)
                {
                    var ci = RfAdvModeCombo.Items[i] as ComboBoxItem;
                    if (ci == null || ci.Visibility != Visibility.Visible) continue;
                    string txt = Convert.ToString(ci.Content, CultureInfo.InvariantCulture) ?? "";
                    string tierLabels = GetRfTierBadgeText(ci.Tag);
                    var row = new Grid { VerticalAlignment = VerticalAlignment.Center };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    var label = new TextBlock
                    {
                        Text = txt,
                        TextWrapping = TextWrapping.Wrap,
                        TextTrimming = TextTrimming.CharacterEllipsis,
                        MaxHeight = 34,
                        FontSize = 11,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    Grid.SetColumn(label, 0);
                    row.Children.Add(label);

                    Brush badgeBackground = TryFindResource("Brush.AccentSoft") as Brush ?? Brushes.Transparent;
                    Brush badgeForeground = TryFindResource("Brush.Accent") as Brush ?? Foreground;
                    Brush badgeBorder = TryFindResource("Brush.Border") as Brush ?? Brushes.Transparent;
                    var badgeText = new TextBlock
                    {
                        Text = tierLabels,
                        FontSize = 8,
                        FontWeight = FontWeights.SemiBold,
                        Foreground = badgeForeground,
                        TextWrapping = TextWrapping.NoWrap,
                        VerticalAlignment = VerticalAlignment.Center
                    };
                    var badge = new Border
                    {
                        Background = badgeBackground,
                        BorderBrush = badgeBorder,
                        BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(4),
                        Padding = new Thickness(4, 2, 4, 2),
                        Margin = new Thickness(5, 0, 0, 0),
                        VerticalAlignment = VerticalAlignment.Center,
                        Child = badgeText
                    };
                    Grid.SetColumn(badge, 1);
                    row.Children.Add(badge);

                    var item = new ListBoxItem
                    {
                        Content = row,
                        Tag = i,
                        ToolTip = txt + Environment.NewLine + "Recommended for: " + tierLabels,
                        Padding = new Thickness(5, 3, 5, 3),
                        HorizontalContentAlignment = HorizontalAlignment.Stretch,
                        VerticalContentAlignment = VerticalAlignment.Center
                    };
                    RfAdvCatalogList.Items.Add(item);
                    if (i == activeMode) RfAdvCatalogList.SelectedItem = item;
                }
                if (RfAdvCatalogCountText != null)
                {
                    int visibleCount = RfAdvCatalogList.Items.Count;
                    RfAdvCatalogCountText.Text = visibleCount.ToString(CultureInfo.InvariantCulture)
                        + (visibleCount == 1 ? " module shown" : " modules shown")
                        + " · badges = recommended levels";
                }
            }
            finally { _syncingRfCatalog = false; }
        }

        private void OnRfAdvCatalogSelected(object sender, SelectionChangedEventArgs e)
        {
            if (_syncingRfCatalog || RfAdvCatalogList == null || RfAdvModeCombo == null) return;
            var li = RfAdvCatalogList.SelectedItem as ListBoxItem;
            if (li == null || !(li.Tag is int)) return;
            int idx = (int)li.Tag;
            _syncingRfCatalog = true;
            try
            {
                RfAdvModeCombo.SelectedIndex = idx;
            }
            finally { _syncingRfCatalog = false; }
            RunRfAdvModule();
        }

        private void ResetRfAdvCatalogFilters()
        {
            if (RfAdvTierCombo != null && RfAdvTierCombo.SelectedIndex != 0)
                RfAdvTierCombo.SelectedIndex = 0;
            if (RfAdvSearchBox != null && !string.IsNullOrWhiteSpace(RfAdvSearchBox.Text))
                RfAdvSearchBox.Clear();
        }

        private void JumpToRfAdvModule(int modeIdx)
        {
            if (RfTierCombo != null && RfTierCombo.SelectedIndex != 0)
                RfTierCombo.SelectedIndex = 0;
            SetRfParametersExpanded(true);
            ResetRfAdvCatalogFilters();
            if (RfTabs != null && RfTabs.Items.Count > 7)
            {
                RfTabs.SelectedIndex = 7;
                if (_tabInit.Length > 7) _tabInit[7] = true;
            }
            if (RfAdvModeCombo != null && modeIdx >= 0 && modeIdx < RfAdvModeCombo.Items.Count)
            {
                RfAdvModeCombo.SelectedIndex = modeIdx;
            }
            RefreshRfCatalogList();
            RunRfAdvModule();
            if (RfAdvCatalogList != null)
            {
                var selected = RfAdvCatalogList.SelectedItem as ListBoxItem;
                if (selected != null) RfAdvCatalogList.ScrollIntoView(selected);
                RfAdvCatalogList.Focus();
            }
        }

        private void OnQuickSmithRf(object sender, RoutedEventArgs e) { JumpToRfAdvModule(45); }
        private void OnQuickVnaCalRf(object sender, RoutedEventArgs e) { JumpToRfAdvModule(59); }
        private void OnQuickTelecomRf(object sender, RoutedEventArgs e) { JumpToRfAdvModule(60); }
        private void OnQuickPcbAntRf(object sender, RoutedEventArgs e) { JumpToRfAdvModule(61); }
        private void OnQuickCascadeRf(object sender, RoutedEventArgs e) { JumpToRfAdvModule(62); }
        private void OnQuickFdtdRf(object sender, RoutedEventArgs e) { JumpToRfAdvModule(56); }
        private void OnQuickUpa3dRf(object sender, RoutedEventArgs e) { JumpToRfAdvModule(6); }
        private void OnQuickSarGmpRf(object sender, RoutedEventArgs e) { JumpToRfAdvModule(63); }
        private void OnQuickSlottedLineRf(object sender, RoutedEventArgs e) { JumpToRfAdvModule(64); }
        private void OnQuickTimsRf(object sender, RoutedEventArgs e) { JumpToRfAdvModule(65); }
        private void OnQuickItuFiberRf(object sender, RoutedEventArgs e) { JumpToRfAdvModule(67); }
        private void OnQuickCisprRf(object sender, RoutedEventArgs e) { JumpToRfAdvModule(69); }
        private void OnQuick3dSphereRf(object sender, RoutedEventArgs e) { JumpToRfAdvModule(71); }

        private bool _rfGlobalFarsi;

        private void OnToggleGlobalLangRf(object sender, RoutedEventArgs e)
        {
            _rfGlobalFarsi = !_rfGlobalFarsi;
            var tr = Enf.OcsFFT.Core.Signals.PhaseX1OfflineVaultAndNotebookEngine.GetGlobalUiTranslations(_rfGlobalFarsi);
            Title = tr["RF_TITLE"];
            if (RfAdvReadoutBox != null)
            {
                RfAdvReadoutBox.FlowDirection = _rfGlobalFarsi ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
                RfAdvReadoutBox.Text = tr["RF_TITLE"] + "\r\n" + tr["OFFLINE_READY"];
            }
        }
        private void OnQuickAllModulesRf(object sender, RoutedEventArgs e)
        {
            int cur = RfAdvModeCombo != null && RfAdvModeCombo.SelectedIndex >= 0 ? RfAdvModeCombo.SelectedIndex : 45;
            JumpToRfAdvModule(cur);
            if (RfAdvCatalogList != null && RfAdvCatalogList.Items.Count > 0)
            {
                RfAdvCatalogList.ScrollIntoView(RfAdvCatalogList.Items[0]);
                RfAdvCatalogList.Focus();
            }
        }

        private void UpdateRfAdvContextLabels(int mode)
        {
            if (RfAdvFreqLabel == null || RfAdvParamALabel == null || RfAdvParamBLabel == null) return;
            if (mode == 40) { RfAdvFreqLabel.Text = "Mod Freq (kHz):"; RfAdvParamALabel.Text = "AM Index m:"; RfAdvParamBLabel.Text = "FM Beta β:"; }
            else if (mode == 41) { RfAdvFreqLabel.Text = "Z0 (Ω):"; RfAdvParamALabel.Text = "Z_Load (Ω):"; RfAdvParamBLabel.Text = "Sections (N):"; }
            else if (mode == 42) { RfAdvFreqLabel.Text = "Center f (GHz):"; RfAdvParamALabel.Text = "3GPP TDL Tap:"; RfAdvParamBLabel.Text = "Cal Error:"; }
            else if (mode == 43) { RfAdvFreqLabel.Text = "SAR BW (MHz):"; RfAdvParamALabel.Text = "OTFS N_D:"; RfAdvParamBLabel.Text = "SEM Offset:"; }
            else if (mode == 44) { RfAdvFreqLabel.Text = "Xtal f0 (MHz):"; RfAdvParamALabel.Text = "PIN Bias (mA):"; RfAdvParamBLabel.Text = "IF MHz:"; }
            else if (mode == 45) { RfAdvFreqLabel.Text = "Match f (GHz):"; RfAdvParamALabel.Text = "Load R (Ω):"; RfAdvParamBLabel.Text = "Load X (Ω):"; }
            else if (mode == 46) { RfAdvFreqLabel.Text = "Carrier (GHz):"; RfAdvParamALabel.Text = "Eb/N0 (dB):"; RfAdvParamBLabel.Text = "RRC Alpha:"; }
            else if (mode == 47) { RfAdvFreqLabel.Text = "Length (km):"; RfAdvParamALabel.Text = "Rate (Gbps):"; RfAdvParamBLabel.Text = "Tx dBm:"; }
            else if (mode == 48) { RfAdvFreqLabel.Text = "Radar f (GHz):"; RfAdvParamALabel.Text = "Pfa Exp:"; RfAdvParamBLabel.Text = "IIP3 (dBm):"; }
            else if (mode == 49) { RfAdvFreqLabel.Text = "RF f (GHz):"; RfAdvParamALabel.Text = "IF (MHz):"; RfAdvParamBLabel.Text = "Tone (dBm):"; }
            else if (mode == 50) { RfAdvFreqLabel.Text = "Carrier (GHz):"; RfAdvParamALabel.Text = "Eb/N0 (dB):"; RfAdvParamBLabel.Text = "FEC:"; }
            else if (mode == 51) { RfAdvFreqLabel.Text = "Radar f (GHz):"; RfAdvParamALabel.Text = "Chirp BW:"; RfAdvParamBLabel.Text = "CFAR k:"; }
            else if (mode == 52) { RfAdvFreqLabel.Text = "Fiber Dist (km):"; RfAdvParamALabel.Text = "AM Index m:"; RfAdvParamBLabel.Text = "Fault km:"; }
            else if (mode == 53) { RfAdvFreqLabel.Text = "Eps_r2:"; RfAdvParamALabel.Text = "Delta Step:"; RfAdvParamBLabel.Text = "PCM Bits:"; }
            else if (mode == 54) { RfAdvFreqLabel.Text = "Mode m/n:"; RfAdvParamALabel.Text = "Pol Phase (°):"; RfAdvParamBLabel.Text = "WR-90 a:"; }
            else if (mode == 55) { RfAdvFreqLabel.Text = "LNA f (GHz):"; RfAdvParamALabel.Text = "IIP2 (dBm):"; RfAdvParamBLabel.Text = "NF Spec:"; }
            else if (mode == 56) { RfAdvFreqLabel.Text = "Slab Eps_r:"; RfAdvParamALabel.Text = "FDTD Steps:"; RfAdvParamBLabel.Text = "Iris Mode:"; }
            else if (mode == 57) { RfAdvFreqLabel.Text = "THz Steer (°):"; RfAdvParamALabel.Text = "Frac BW (%):"; RfAdvParamBLabel.Text = "Elements:"; }
            else if (mode == 58) { RfAdvFreqLabel.Text = "Patch f (GHz):"; RfAdvParamALabel.Text = "ACLR Target:"; RfAdvParamBLabel.Text = "Sub Eps_r:"; }
            else if (mode == 59) { RfAdvFreqLabel.Text = "VNA f (GHz):"; RfAdvParamALabel.Text = "OSL Mode:"; RfAdvParamBLabel.Text = "Cal Offset:"; }
            else if (mode == 60) { RfAdvFreqLabel.Text = "Carrier (GHz):"; RfAdvParamALabel.Text = "Eb/N0 (dB):"; RfAdvParamBLabel.Text = "Channel ISI α:"; }
            else if (mode == 61) { RfAdvFreqLabel.Text = "Line f (GHz):"; RfAdvParamALabel.Text = "Target Z0 (Ω):"; RfAdvParamBLabel.Text = "Sub ε_r:"; }
            else if (mode == 62) { RfAdvFreqLabel.Text = "RF f (GHz):"; RfAdvParamALabel.Text = "LO f (MHz):"; RfAdvParamBLabel.Text = "LNA Gain (dB):"; }
            else if (mode == 63) { RfAdvFreqLabel.Text = "Radar f (GHz):"; RfAdvParamALabel.Text = "Clutter v (m/s):"; RfAdvParamBLabel.Text = "GMP Order:"; }
            else { RfAdvFreqLabel.Text = "Freq (GHz / MHz):"; RfAdvParamALabel.Text = "Param A (Order/SNR/BW):"; RfAdvParamBLabel.Text = "Param B (Q/Steer°/Tol%):"; }
        }

        private void RunRfAdvModule()
        {
            if (RfAdvModeCombo == null || RfAdvTopChart == null) return;
            int mode = Math.Max(0, RfAdvModeCombo.SelectedIndex);
            UpdateRfAdvContextLabels(mode);
            int sub = RfAdvSubCombo != null ? Math.Max(0, RfAdvSubCombo.SelectedIndex) : 1;
            double fVal = RfAdvClampDouble(RfAdvParseDouble(RfAdvFreqBox != null ? RfAdvFreqBox.Text : "10.0", 10.0), 0.1, 100.0);
            double pA = RfAdvClampDouble(RfAdvParseDouble(RfAdvParamABox != null ? RfAdvParamABox.Text : "24.0", 24.0), 1.0, 500.0);
            double pB = RfAdvClampDouble(RfAdvParseDouble(RfAdvParamBBox != null ? RfAdvParamBBox.Text : "25.0", 25.0), 1.0, 500.0);

            RfAdvTopChart.Visibility = Visibility.Visible;
            RfAdvMesh3D.Visibility = Visibility.Collapsed;
            RfAdvHeatmap.Visibility = Visibility.Collapsed;
            if (RfAdvSmithChart != null) RfAdvSmithChart.Visibility = Visibility.Collapsed;
            if (RfAdvCadLayout != null) RfAdvCadLayout.Visibility = Visibility.Collapsed;
            if (RfAdv3dScene != null) RfAdv3dScene.Visibility = Visibility.Collapsed;
            if (RfAdvKpiBar != null)
            {
                RfAdvKpiBar.SetCard(0, "RF MODE", "#" + (mode + 1), KpiStatusKind.Neutral);
                RfAdvKpiBar.SetCard(1, "FREQ", fVal.ToString("F2", CultureInfo.InvariantCulture) + " GHz", KpiStatusKind.Neutral);
                RfAdvKpiBar.SetCard(2, "PARAM A / B", pA.ToString("F1", CultureInfo.InvariantCulture) + " / " + pB.ToString("F1", CultureInfo.InvariantCulture), KpiStatusKind.Neutral);
                RfAdvKpiBar.SetCard(3, "STANDARD", "IEEE / 3GPP", KpiStatusKind.Neutral);
            }
            RfAdvTopChart.ClearAll();
            RfAdvBotChart.ClearAll();
            InvalidateRfExportData("mode " + (mode + 1) + " has no exportable trace yet");

            if (mode == 0) // Interactive Smith Ladder
            {
                var steps = new[]
                {
                    new SmithStepSpec { Kind = SmithElementKind.TxLineLength, Value = pB },
                    new SmithStepSpec { Kind = SmithElementKind.ShuntC, Value = 1.8e-12 },
                    new SmithStepSpec { Kind = SmithElementKind.SeriesL, Value = 3.2e-9 }
                };
                SmithTrajectoryResult res = RfAdvancedLabEngine.ComputeInteractiveSmithTrajectory(
                    new Complex(22.0, -34.0), 50.0, fVal * 1e9, steps);
                PlotUnitCircle(RfAdvTopChart, 4);
                RfAdvTopTitle.Text = "INTERACTIVE SMITH LADDER TRAJECTORY (Γ-PLANE: ■ Unit Circle  ■ Ladder Path)";
                RfAdvTopChart.SetAxisStyle("Re(Γ)", "Im(Γ)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.GammaRe, res.GammaIm);

                var stepIdx = new double[res.GammaRe.Length];
                var magArr = new double[res.GammaRe.Length];
                for (int i = 0; i < stepIdx.Length; i++)
                {
                    stepIdx[i] = i;
                    magArr[i] = Math.Sqrt(res.GammaRe[i] * res.GammaRe[i] + res.GammaIm[i] * res.GammaIm[i]);
                }
                RfAdvBotTitle.Text = "|Γ| CONVERGENCE ALONG MATCHING LADDER ELEMENTS";
                RfAdvBotChart.SetAxisStyle("Sub-Step", "|Γ|", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, stepIdx, magArr);
                // RFA-17 (RF audit): worked example — the ladder steps, load and shunt/series
                // values are fixed; FREQ sets the frequency, Param B the line length, Param A is unused.
                RfAdvReadoutBox.Text = "Worked example — fixed load (22 − j34 Ω) and fixed ladder elements (line length = Param B, ShuntC 1.8 pF, SeriesL 3.2 nH); Param A is not consumed on this module.\r\n" + res.Summary;
            }
            else if (mode == 1) // Waveguide
            {
                WaveguideResult res = RfAdvancedLabEngine.AnalyzeRectangularWaveguide(22.86, 10.16, 1, sub % 2, sub >= 2, fVal, 1.0, 0.0002);
                RfAdvTopTitle.Text = "RECTANGULAR WAVEGUIDE ATTENUATION α (dB/m) vs FREQUENCY";
                RfAdvTopChart.SetAxisStyle("Frequency (Hz)", "Attenuation (dB/m)", AxisTickStyle.Si, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(1, res.FreqHz, res.AttenuationDbPerM);

                RfAdvBotTitle.Text = "WAVEGUIDE PROPAGATION CONSTANT β (rad/m)";
                RfAdvBotChart.SetAxisStyle("Frequency (Hz)", "β (rad/m)", AxisTickStyle.Si, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.FreqHz, res.GuideBeta);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 2) // Butterworth / Chebyshev RF LC Filter
            {
                // RF-72 fix: the order is CLAMPED, not wrapped.
                //
                // "% 10" turned a typed 12 into 2 and then clamped it up to 3,
                // so asking for a 12th-order filter silently produced a 3rd-order
                // one -- a different filter, with no message. The ladder engine
                // supports 2..9; anything outside that is said out loud instead.
                int ordinalAsked = (int)Math.Round(pA);
                int ord = Math.Max(3, Math.Min(9, ordinalAsked));
                if (ordinalAsked != ord && RfAdvReadoutBox != null)
                    RfAdvReadoutBox.Text = "Order " + ordinalAsked + " is outside 3..9; using " + ord + ".";
                RfFilterResult res = RfAdvancedLabEngine.SynthesizeRfLowpassFilter(ord, sub % 2 == 1, fVal * 50e6, 50.0, pB);
                RfAdvTopTitle.Text = "RF LC LADDER S-PARAMETERS (■ S21 dB  ■ S11 dB) WITH FINITE-Q LOSS";
                RfAdvTopChart.SetAxisStyle("Frequency (Hz)", "S-Param (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqHz, res.S21Db);
                RfAdvTopChart.SetParametricData(1, res.FreqHz, res.S11Db);

                RfAdvBotTitle.Text = "PASSBAND INSERTION LOSS ZOOM";
                RfAdvBotChart.SetAxisStyle("Frequency (Hz)", "S21 (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, res.FreqHz, res.S21Db);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 3) // LNA Circles + VNA OSL
            {
                LnaDesignResult res = RfAdvancedLabEngine.AnalyzeLnaAndVnaOsl(
                    new Complex(0.55, -0.35), new Complex(0.04, 0.03),
                    new Complex(2.8, 1.4), new Complex(0.38, -0.26), 0.75, 0.35);
                PlotUnitCircle(RfAdvTopChart, 4);
                RfAdvTopTitle.Text = "LNA SMITH CIRCLES (■ Unit  ■ Load Stab  ■ +1dB NF Circle  ■ -1dB Gain Circle)";
                RfAdvTopChart.SetAxisStyle("Re(Γ)", "Im(Γ)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(1, res.LoadStabilityCircle.Re, res.LoadStabilityCircle.Im);
                RfAdvTopChart.SetParametricData(2, res.NoiseCirclePlus1Db.Re, res.NoiseCirclePlus1Db.Im);
                RfAdvTopChart.SetParametricData(0, res.GainCircleMinus1Db.Re, res.GainCircleMinus1Db.Im);

                RfAdvBotTitle.Text = "SOURCE STABILITY CIRCLE vs UNIT CIRCLE";
                PlotUnitCircle(RfAdvBotChart, 4);
                RfAdvBotChart.SetAxisStyle("Re(Γ_S)", "Im(Γ_S)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(3, res.SourceStabilityCircle.Re, res.SourceStabilityCircle.Im);
                // RFA-17 (RF audit): worked example — the LNA S-parameters and the error
                // coefficients are fixed constants; none of the input boxes affects this module.
                RfAdvReadoutBox.Text = "Worked example — fixed LNA S-parameters and fixed 12-term error coefficients; the input boxes do not affect this module.\r\n" + res.Summary + "\r\nCalibrated VNA DUT Γ = " + res.VnaCalCorrectedGamma.ToString();
            }
            else if (mode == 4) // BER vs Eb/N0
            {
                int bitsPerPt = Math.Max(4000, Math.Min(48000, (int)Math.Round(Math.Max(1.0, pA) * 600.0)));
                BerSweepResult res = RfAdvancedLabEngine.SimulateBerVsEbN0((RfDigitalModScheme)Math.Min(3, sub), (RfChannelKind)(sub % 3), bitsPerPt);
                var simLog = new double[res.SimulatedBer.Length];
                var anaLog = new double[res.AnalyticalBer.Length];
                for (int i = 0; i < simLog.Length; i++)
                {
                    simLog[i] = Math.Log10(Math.Max(1e-6, res.SimulatedBer[i]));
                    anaLog[i] = Math.Log10(Math.Max(1e-6, res.AnalyticalBer[i]));
                }
                RfAdvTopTitle.Text = "IEEE DIGITAL COMM BER vs Eb/N0 (■ Monte Carlo Sim  ■ Analytical Proakis)";
                RfAdvTopChart.SetAxisStyle("Eb/N0 (dB)", "log10(BER)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.EbN0Db, simLog);
                RfAdvTopChart.SetParametricData(2, res.EbN0Db, anaLog);

                RfAdvBotTitle.Text = "WATERFALL BER LINEAR SCALE";
                RfAdvBotChart.SetAxisStyle("Eb/N0 (dB)", "BER", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, res.EbN0Db, res.SimulatedBer);
                RfAdvReadoutBox.Text = res.Summary + string.Format(CultureInfo.InvariantCulture, " [ParamA->{0} bits/pt]", bitsPerPt);
            }
            else if (mode == 5) // IEEE 802.11 OFDM
            {
                int nSub = sub >= 1 ? 128 : 64;
                int cpLen = nSub / 4;
                double cfo = Math.Max(0.0, Math.Min(0.40, pB > 0 ? pB / 250.0 : 0.04));
                OfdmLinkResult res = RfAdvancedLabEngine.SimulateOfdmLink(nSub, cpLen, pA, cfo, true);
                RfAdvTopTitle.Text = "IEEE 802.11 OFDM 16-QAM EQUALIZED CONSTELLATION";
                RfAdvTopChart.SetAxisStyle("In-Phase (I)", "Quadrature (Q)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetScatterMode(0, true);
                RfAdvTopChart.SetParametricData(0, res.RxI, res.RxQ);

                RfAdvBotTitle.Text = "CENTERED CHANNEL |H(k)| vs LS PILOT-INTERPOLATED ESTIMATE (dB, -N/2..+N/2-1)";
                RfAdvBotChart.SetAxisStyle("Centered Subcarrier (k - N/2)", "Magnitude (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(4, res.SubcarrierIdx, res.ChannelMagDb);
                RfAdvBotChart.SetParametricData(2, res.SubcarrierIdx, res.EstChannelMagDb);
                RfAdvReadoutBox.Text = res.Summary + string.Format(CultureInfo.InvariantCulture, " [N={0}, CP={1}, CFO={2:F3}]", nSub, cpLen, cfo);
            }
            else if (mode == 6) // 3D UPA Planar Phased Array
            {
                double steerTheta = Math.Max(-75.0, Math.Min(75.0, pA));
                PlanarArray3DResult res = RfAdvancedLabEngine.ComputePlanarArray3DPattern(8, 8, 0.5, 0.5, steerTheta, pB);
                RfAdvTopChart.Visibility = Visibility.Collapsed;
                RfAdvMesh3D.Visibility = Visibility.Visible;
                RfAdvTopTitle.Text = string.Format(CultureInfo.InvariantCulture, "3D UPA PLANAR PHASED ARRAY PATTERN (8x8, θ0={0:F1}°, φ0={1:F1}°)", steerTheta, pB);
                RfAdvMesh3D.SetSurfaceData(res.PatternDb, -45.0, 0.0, "dB");

                RfAdvBotTitle.Text = "PRINCIPAL PLANE AZIMUTH PATTERN CUT (dB)";
                RfAdvBotChart.SetAxisStyle("Theta (deg)", "Gain (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.ThetaDeg, res.CutAzimuthDb);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 7) // 77 GHz FMCW 2D-FFT Radar
            {
                FmcwRadarResult res = RfAdvancedLabEngine.SimulateFmcwRadar2D(150.0, 77.0, 40.0, 32);
                RfAdvTopChart.Visibility = Visibility.Collapsed;
                RfAdvHeatmap.Visibility = Visibility.Visible;
                RfAdvTopTitle.Text = "77 GHZ FMCW 2D-FFT RANGE-DOPPLER HEATMAP (dB)";
                RfAdvHeatmap.SetAxisTitles("Range (m)", "Velocity (m/s)");
                RfAdvHeatmap.SetColorRange(-55.0, 0.0);
                double dr = res.RangeAxisM.Length > 1 ? res.RangeAxisM[1] - res.RangeAxisM[0] : 1.0;
                double dv = res.VelocityAxisMps.Length > 1 ? res.VelocityAxisMps[1] - res.VelocityAxisMps[0] : 1.0;
                RfAdvHeatmap.SetSignedData(res.RangeDopplerDb, 0.0, dr, res.VelocityAxisMps[0], dv);
                RfAdvHeatmap.FitToHome();

                RfAdvBotTitle.Text = "RANGE PROFILE vs LINEAR CA-CFAR DETECTION THRESHOLD";
                RfAdvBotChart.SetAxisStyle("Range (m)", "Power (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.RangeAxisM, res.RangeProfileDb);
                RfAdvBotChart.SetParametricData(1, res.RangeAxisM, res.CfarThreshDb);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 8) // MP-DPD & ESPRIT Coherent DOA
            {
                int kOrd = 3 + 2 * (sub % 3);
                int mDep = 2 + (sub % 3);
                int mElements = Math.Max(6, Math.Min(16, (int)Math.Round(pB > 0 ? pB : 10)));
                MemoryPolyDpdResult dpd = RfAdvancedLabEngine.TrainMemoryPolynomialDpd(kOrd, mDep);
                CoherentDoaResult doa = RfAdvancedLabEngine.CompareEspritAndSpatialSmoothing(mElements, pA, -18.0, 22.0);
                RfAdvTopTitle.Text = "MEMORY-POLYNOMIAL DPD ACPR LINEARIZATION (■ PA Before  ■ PA After DPD)";
                RfAdvTopChart.SetAxisStyle("Offset Freq (MHz)", "PSD (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(1, dpd.FreqMhz, dpd.PaBeforePsdDb);
                RfAdvTopChart.SetParametricData(2, dpd.FreqMhz, dpd.PaAfterDpdPsdDb);

                RfAdvBotTitle.Text = string.Format(CultureInfo.InvariantCulture, "COHERENT MULTIPATH DOA (M={0} elem, SNR={1:F1} dB): ■ Standard MUSIC  ■ FB-Spatial-Smoothed", mElements, pA);
                RfAdvBotChart.SetAxisStyle("Angle θ (deg)", "Pseudospectrum (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(4, doa.AnglesDeg, doa.StandardMusicDb);
                RfAdvBotChart.SetParametricData(0, doa.AnglesDeg, doa.SmoothedMusicDb);
                RfAdvReadoutBox.Text = dpd.Summary + "\r\n\r\n" + doa.Summary + string.Format(CultureInfo.InvariantCulture, " [M={0} elem, angles -18/+22°]", mElements);
            }
            else if (mode == 9) // Monte Carlo + RF Auto-Grader
            {
                RfFilterResult nomFlt = RfAdvancedLabEngine.SynthesizeRfLowpassFilter(5, false, 500e6, 50.0, pB);
                double tolFrac = Math.Max(0.01, Math.Min(0.25, pB / 200.0));
                MonteCarloEnvelopeResult mc = LabCurriculumEngine.RunToleranceMonteCarlo(
                    nomFlt.FreqHz, nomFlt.S21Db, 50, -3.5, 0.0,
                    delegate(Random rng)
                    {
                        double fPert = 500e6 * (1.0 + tolFrac * LabCurriculumEngine.NextGaussian(rng));
                        return RfAdvancedLabEngine.SynthesizeRfLowpassFilter(5, false, Math.Max(100e6, fPert), 50.0, pB).S21Db;
                    },
                    delegate(double[] c) { return c[c.Length / 3]; });

                RfAdvTopTitle.Text = "RF MONTE CARLO COMPONENT TOLERANCE ENVELOPE (50 RUNS)";
                RfAdvTopChart.SetAxisStyle("Frequency (Hz)", "Response (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, mc.XAxis, mc.NominalY);
                RfAdvTopChart.SetParametricData(1, mc.XAxis, mc.P05EnvelopeY);
                RfAdvTopChart.SetParametricData(2, mc.XAxis, mc.P95EnvelopeY);

                RfAdvBotTitle.Text = "MONTE CARLO MEAN RESPONSE";
                RfAdvBotChart.SetAxisStyle("Frequency (Hz)", "Mean (dB)", AxisTickStyle.Si, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(3, mc.XAxis, mc.MeanY);

                GuidedLabExperiment[] all = LabCurriculumEngine.GetStandardExperiments(LabDomainKind.RfMicrowaveAndRadar);
                var sb = new StringBuilder();
                sb.AppendLine(mc.Summary);
                sb.AppendLine();
                for (int i = 0; i < all.Length; i++)
                {
                    double val = 0.5 * (all[i].AcceptanceMin + all[i].AcceptanceMax);
                    LabGradingResult g = LabCurriculumEngine.GradeExperiment(all[i], val);
                    sb.AppendLine(string.Format(CultureInfo.InvariantCulture, "[{0}] {1} -> {2} ({3:F0}%)",
                        all[i].Id, all[i].Title, g.VerdictText, g.ScorePct));
                }
                RfAdvReadoutBox.Text = sb.ToString();
            }
            else if (mode == 10) // 2-Port 12-Term SOLT + 4-Port Mixed-Mode S-Params
            {
                RfAdvTopChart.ClearAll();
                RfAdvBotChart.ClearAll();
                SoltAndMixedModeResult res = RfGapClosureEngine.CalibrateTwoPortSoltAndMixedMode();
                RfAdvTopTitle.Text = "4-PORT MIXED-MODE S-PARAMS (■ Sdd21 Differential  ■ Sdd11 Return  ■ Scd21 Mode Conv)";
                RfAdvTopChart.SetAxisStyle("Frequency (GHz)", "Magnitude (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqGhz, res.Sdd21Db);
                RfAdvTopChart.SetParametricData(1, res.FreqGhz, res.Sdd11Db);
                RfAdvTopChart.SetParametricData(2, res.FreqGhz, res.Scd21Db);

                var cmrrArr = new double[res.FreqGhz.Length];
                for (int i = 0; i < cmrrArr.Length; i++) cmrrArr[i] = res.Sdd21Db[i] - res.Scd21Db[i];
                RfAdvBotTitle.Text = "DIFFERENTIAL CMRR (Sdd21 - Scd21 dB) & 12-TERM SOLT RESIDUAL";
                RfAdvBotChart.SetAxisStyle("Frequency (GHz)", "CMRR (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(3, res.FreqGhz, cmrrArr);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 11) // Hammerstad-Jensen Microstrip + Richards-Kuroda Stub LPF
            {
                RfAdvTopChart.ClearAll();
                RfAdvBotChart.ClearAll();
                MicrostripAndKurodaResult res = RfGapClosureEngine.AnalyzeMicrostripAndRichardsFilter(1.85, 0.813, 3.55, fVal, 0.0027);
                RfAdvTopTitle.Text = "RICHARDS-KURODA 3RD-ORDER COMMENSURATE STUB LPF (■ S21 dB  ■ S11 dB)";
                RfAdvTopChart.SetAxisStyle("Frequency (GHz)", "S-Param (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqGhz, res.KurodaS21Db);
                RfAdvTopChart.SetParametricData(1, res.FreqGhz, res.KurodaS11Db);

                RfAdvBotTitle.Text = "MICROSTRIP ATTENUATION BREAKDOWN (Conductor vs Dielectric dB/m)";
                RfAdvBotChart.SetAxisStyle("Loss Type (0:αc  1:αd  2:Total)", "Attenuation (dB/m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, new[] { 0.0, 1.0, 2.0 },
                    new[] { res.ConductorLossDbPerM, res.DielectricLossDbPerM, res.ConductorLossDbPerM + res.DielectricLossDbPerM });
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 12) // LDPC / Viterbi BER + Schmidl-Cox Sync
            {
                RfAdvTopChart.ClearAll();
                RfAdvBotChart.ClearAll();
                CodedOfdmSyncResult res = RfGapClosureEngine.SimulateCodedBerAndSchmidlCox(0.22);
                var uLog = new double[res.EbN0Db.Length];
                var vLog = new double[res.EbN0Db.Length];
                var lLog = new double[res.EbN0Db.Length];
                for (int i = 0; i < res.EbN0Db.Length; i++)
                {
                    uLog[i] = Math.Log10(Math.Max(1e-7, res.UncodedBer[i]));
                    vLog[i] = Math.Log10(Math.Max(1e-7, res.ViterbiBer[i]));
                    lLog[i] = Math.Log10(Math.Max(1e-7, res.LdpcBer[i]));
                }
                RfAdvTopTitle.Text = "FEC WATERFALL BER: ■ Uncoded  ■ Rate-1/2 Viterbi (K=7)  ■ Rate-1/2 LDPC";
                RfAdvTopChart.SetAxisStyle("Eb/N0 (dB)", "log10(BER)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(4, res.EbN0Db, uLog);
                RfAdvTopChart.SetParametricData(0, res.EbN0Db, vLog);
                RfAdvTopChart.SetParametricData(2, res.EbN0Db, lLog);

                RfAdvBotTitle.Text = "IEEE 802.11 SCHMIDL-COX PREAMBLE TIMING METRIC M(d)";
                RfAdvBotChart.SetAxisStyle("Sample Index d", "Timing Metric M(d)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(3, res.SampleIndex, res.SchmidlCoxMetricM);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 13) // 2D Yee-Cell FDTD + ITU-R P.618/838 Rain Fade
            {
                RfAdvTopChart.ClearAll();
                RfAdvBotChart.ClearAll();
                FdtdAndSatelliteResult res = RfGapClosureEngine.SimulateFdtd2DAndItuRainLink(fVal, Math.Max(10.0, Math.Min(85.0, pA)));
                RfAdvTopChart.Visibility = Visibility.Collapsed;
                RfAdvHeatmap.Visibility = Visibility.Visible;
                RfAdvTopTitle.Text = "2D YEE-CELL FDTD WAVEGUIDE APERTURE Ez FIELD (64x48)";
                RfAdvHeatmap.SetAxisTitles("Grid X (Δx)", "Grid Y (Δy)");
                double lim = Math.Max(0.2, res.PeakFdtdEz);
                RfAdvHeatmap.SetColorRange(-lim, lim);
                RfAdvHeatmap.SetSignedData(res.FdtdFieldEz, 0.0, 1.0, 0.0, 1.0);
                RfAdvHeatmap.FitToHome();

                RfAdvBotTitle.Text = "ITU-R P.618 / P.838 SATELLITE SLANT-PATH RAIN ATTENUATION (■ Ku 14GHz  ■ Ka 28GHz)";
                RfAdvBotChart.SetAxisStyle("Rain Rate R (mm/h)", "Attenuation (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.RainRateMmHr, res.KuBandRainAttenDb);
                RfAdvBotChart.SetParametricData(1, res.RainRateMmHr, res.KaBandRainAttenDb);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 14) // Touchstone .s2p + Engen-Hoer TRL VNA Calibration
            {
                TouchstoneTrlResult res = RfFrontierEngine.RunTouchstoneAndTrlCalibration();
                RfAdvTopTitle.Text = "IBIS TOUCHSTONE .S2P ROUND-TRIP (■ S21 dB  ■ S11 dB)";
                RfAdvTopChart.SetAxisStyle("Frequency (GHz)", "S-Param (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqGhz, res.S21Db);
                RfAdvTopChart.SetParametricData(1, res.FreqGhz, res.S11Db);

                RfAdvBotTitle.Text = "ENGEN-HOER TRL VNA FIXTURE DE-EMBEDDING ERROR (%)";
                RfAdvBotChart.SetAxisStyle("State (0:Raw  1:TRL Calibrated)", "Error (%)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, new[] { 0.0, 1.0 }, new[] { res.TrlRawErrorPct, res.TrlCalibratedErrorPct });
                RfAdvReadoutBox.Text = res.Summary + "\r\n\r\n" + res.TouchstoneText.Substring(0, Math.Min(600, res.TouchstoneText.Length));
            }
            else if (mode == 15) // Analog FM + Type-II PLL Carrier Lock
            {
                AnalogModPllResult res = RfFrontierEngine.SimulateAnalogModAndPll(Math.Max(20.0, pA * 5.0));
                RfAdvTopTitle.Text = "ANALOG FM MODULATED CARRIER & BASEBAND MESSAGE (■ Message  ■ FM Carrier)";
                RfAdvTopChart.SetAxisStyle("Time (s)", "Amplitude", AxisTickStyle.Time, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(4, res.TimeSec, res.BasebandMsg);
                RfAdvTopChart.SetParametricData(0, res.TimeSec, res.ModulatedCarrier);

                RfAdvBotTitle.Text = "TYPE-II PLL PHASE ERROR TRACKING e_φ(t) (rad)";
                RfAdvBotChart.SetAxisStyle("Time (s)", "Phase Error (rad)", AxisTickStyle.Time, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, res.TimeSec, res.PllPhaseErrorRad);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 16) // 3GPP 5G NR Spectrum/ACLR + Alamouti 2x1 MIMO
            {
                Nr5GAlamoutiResult res = RfFrontierEngine.Simulate5gNrAndAlamoutiMimo(sub % 3);
                RfAdvTopTitle.Text = "3GPP TS 38.211 / 38.101 5G NR CHANNEL PSD & ACLR";
                RfAdvTopChart.SetAxisStyle("Offset Freq (MHz)", "PSD (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqOffsetMhz, res.NrPsdDb);

                var sisoLog = new double[res.EbN0Db.Length];
                var alamLog = new double[res.EbN0Db.Length];
                for (int i = 0; i < res.EbN0Db.Length; i++)
                {
                    sisoLog[i] = Math.Log10(Math.Max(1e-5, res.SisoRayleighBer[i]));
                    alamLog[i] = Math.Log10(Math.Max(1e-5, res.Alamouti2x1Ber[i]));
                }
                RfAdvBotTitle.Text = "3GPP TDL RAYLEIGH FADING BER: ■ SISO  ■ Alamouti 2x1 STBC Diversity";
                RfAdvBotChart.SetAxisStyle("Eb/N0 (dB)", "log10(BER)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, res.EbN0Db, sisoLog);
                RfAdvBotChart.SetParametricData(2, res.EbN0Db, alamLog);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 17) // 2D UPML-FDTD + IEEE 145 Wire Dipole MoM
            {
                PmlFdtdAndMomResult res = RfFrontierEngine.SimulateFdtdPmlAndWireMom(0.5);
                RfAdvTopChart.Visibility = Visibility.Collapsed;
                RfAdvHeatmap.Visibility = Visibility.Visible;
                RfAdvTopTitle.Text = "2D UPML-ABSORBED FDTD RADIATION Ez FIELD (64x48)";
                RfAdvHeatmap.SetAxisTitles("Grid X (Δx)", "Grid Y (Δy)");
                RfAdvHeatmap.SetColorRange(-1.0, 1.0);
                RfAdvHeatmap.SetSignedData(res.FdtdPmlEz, 0.0, 1.0, 0.0, 1.0);
                RfAdvHeatmap.FitToHome();

                RfAdvBotTitle.Text = "IEEE STD 145 WIRE DIPOLE MoM E-PLANE RADIATION PATTERN (dB)";
                RfAdvBotChart.SetAxisStyle("Elevation θ (deg)", "Normalized Pattern (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.ThetaDeg, res.EPlanePatternDb);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 18) // Visual RF Mystery Fault
            {
                MysteryFaultChallenge mf = OnlineLabPlatformEngine.GenerateMysteryFault(LabDomainKind.RfMicrowaveAndRadar, 404);
                RfAdvTopTitle.Text = "VISUAL RF MYSTERY FAULT [" + mf.ChallengeId + "] (■ Nominal Healthy S11  ■ Faulted S11)";
                RfAdvTopChart.SetAxisStyle("Frequency (GHz)", "S11 (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(2, mf.AxisX, mf.NominalY);
                RfAdvTopChart.SetParametricData(1, mf.AxisX, mf.MeasuredFaultedY);

                var diff = new double[mf.AxisX.Length];
                for (int i = 0; i < diff.Length; i++) diff[i] = mf.MeasuredFaultedY[i] - mf.NominalY[i];
                RfAdvBotTitle.Text = "RESIDUAL S11 DEVIATION ΔS11 (Faulted - Nominal dB)";
                RfAdvBotChart.SetAxisStyle("Frequency (GHz)", "ΔS11 (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(3, mf.AxisX, diff);
                RfAdvReadoutBox.Text = mf.SymptomSummary + "\r\nHidden Fault Class: " + mf.HiddenFault;
            }
            else if (mode == 19) // RF Power Amplifier Classes + Saleh AM-AM / AM-PM
            {
                RfPaClassResult paA = RfAnalogEquivalentsEngine.SimulateRfPaClasses(RfPaClassKind.ClassA, 16.0);
                RfPaClassResult paAB = RfAnalogEquivalentsEngine.SimulateRfPaClasses(RfPaClassKind.ClassAB, 16.0);
                RfPaClassResult paE = RfAnalogEquivalentsEngine.SimulateRfPaClasses(RfPaClassKind.ClassE, 16.0);
                RfAdvTopTitle.Text = "RF PA SALEH AM-AM COMPRESSION: ■ Class A  ■ Class AB  ■ Class E";
                RfAdvTopChart.SetAxisStyle("Pin (dBm)", "Pout (dBm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, paA.PinDbm, paA.PoutDbm);
                RfAdvTopChart.SetParametricData(2, paAB.PinDbm, paAB.PoutDbm);
                RfAdvTopChart.SetParametricData(1, paE.PinDbm, paE.PoutDbm);

                RfAdvBotTitle.Text = "POWER-ADDED EFFICIENCY PAE (%): ■ Class A  ■ Class AB  ■ Class E";
                RfAdvBotChart.SetAxisStyle("Pin (dBm)", "PAE (%)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, paA.PinDbm, paA.PaePct);
                RfAdvBotChart.SetParametricData(2, paAB.PinDbm, paAB.PaePct);
                RfAdvBotChart.SetParametricData(1, paE.PinDbm, paE.PaePct);
                RfAdvReadoutBox.Text = paA.Summary + "\r\n" + paAB.Summary + "\r\n" + paE.Summary;
            }
            else if (mode == 20) // Analog Gilbert Mixer + Spur Chart + I/Q Imbalance
            {
                RfMixerSpurResult res = RfAnalogEquivalentsEngine.SimulateAnalogMixerAndSpurs(2.4, 2.1, 0.35, 2.5);
                RfAdvTopTitle.Text = "ANALOG MIXER INTERMODULATION SPUR CHART (m*f_RF ± n*f_LO)";
                RfAdvTopChart.SetAxisStyle("Frequency (GHz)", "Spur Level (dBc)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(1, res.FreqGhz, res.SpurLevelDbc);

                var spurIdx = new double[res.SpurLevelDbc.Length];
                for (int i = 0; i < spurIdx.Length; i++) spurIdx[i] = i + 1;
                RfAdvBotTitle.Text = "MIXER SPUR INDEX MAGNITUDE PROFILE (dBc)";
                RfAdvBotChart.SetAxisStyle("Spur Harmonic Index", "Level (dBc)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(3, spurIdx, res.SpurLevelDbc);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 21) // Microwave 3/4-Port Passive Networks
            {
                RfPassiveNetworkResult wilk = RfAnalogEquivalentsEngine.AnalyzePassiveRfNetworks(RfPassiveNetworkKind.WilkinsonDivider, 2.4);
                RfPassiveNetworkResult hyb = RfAnalogEquivalentsEngine.AnalyzePassiveRfNetworks(RfPassiveNetworkKind.BranchLine90Hybrid, 2.4);
                RfAdvTopTitle.Text = "WILKINSON POWER DIVIDER: ■ S21/S31 Through  ■ S11 Return  ■ S32 Isolation";
                RfAdvTopChart.SetAxisStyle("Freq (GHz)", "|Sij| (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, wilk.FreqGhz, wilk.ThroughS21Db);
                RfAdvTopChart.SetParametricData(2, wilk.FreqGhz, wilk.ReturnS11Db);
                RfAdvTopChart.SetParametricData(1, wilk.FreqGhz, wilk.IsolationS41Db);

                RfAdvBotTitle.Text = "90° BRANCH-LINE HYBRID: ■ S21 Through  ■ S31 Coupled  ■ S41 Isolated";
                RfAdvBotChart.SetAxisStyle("Freq (GHz)", "|Sij| (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, hyb.FreqGhz, hyb.ThroughS21Db);
                RfAdvBotChart.SetParametricData(3, hyb.FreqGhz, hyb.CoupledS31Db);
                RfAdvBotChart.SetParametricData(1, hyb.FreqGhz, hyb.IsolationS41Db);
                RfAdvReadoutBox.Text = wilk.Summary + "\r\n" + hyb.Summary;
            }
            else if (mode == 22) // Fractional-N Sigma-Delta MASH PLL Synthesizer
            {
                FractionalNPllResult res = RfAnalogEquivalentsEngine.SimulateFractionalNPll(2.45, 120.0);
                var logOffset = new double[res.OffsetKhz.Length];
                for (int i = 0; i < logOffset.Length; i++) logOffset[i] = Math.Log10(Math.Max(0.1, res.OffsetKhz[i]));
                RfAdvTopTitle.Text = "FRACTIONAL-N ΣΔ MASH-1-1-1 PLL SSB PHASE NOISE L(f)";
                RfAdvTopChart.SetAxisStyle("log10(Offset kHz)", "Phase Noise (dBc/Hz)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, logOffset, res.PhaseNoiseDbcHz);

                RfAdvBotTitle.Text = "LINEAR OFFSET PLL NOISE SPECTRUM (dBc/Hz)";
                RfAdvBotChart.SetAxisStyle("Offset (kHz)", "L(f) (dBc/Hz)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, res.OffsetKhz, res.PhaseNoiseDbcHz);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 23) // IEEE 145 Patch/Yagi Antenna + Schottky Detector
            {
                PatchYagiSwrResult res = RfAnalogEquivalentsEngine.AnalyzePatchYagiAndSwrDetector(2.45, 4.4, 1.6);
                RfAdvTopTitle.Text = "IEEE 145 RADIATION PATTERN: ■ Microstrip Patch  ■ 5-El Yagi-Uda";
                RfAdvTopChart.SetAxisStyle("Angle θ (deg)", "Gain Pattern (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.AngleDeg, res.PatchPatternDb);
                RfAdvTopChart.SetParametricData(2, res.AngleDeg, res.YagiPatternDb);

                RfAdvBotTitle.Text = "ANALOG SCHOTTKY DIODE RF ENVELOPE DETECTOR TRANSFER (mV)";
                RfAdvBotChart.SetAxisStyle("Pin (dBm)", "V_det (mV)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(3, res.DetectorPinDbm, res.DetectorOutMv);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 24) // End-to-End Integrated RF Chain
            {
                EndToEndRfChainResult res = RfAnalogEquivalentsEngine.RunEndToEndRfChain(6.0, 2.5, 1.8);
                RfAdvTopTitle.Text = "END-TO-END RF CHAIN STAGE-BY-STAGE SNR (OFDM->IQ->BPF->PA->Ch->LNA)";
                RfAdvTopChart.SetAxisStyle("Chain Stage (1..6)", "Stage SNR (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.StageIdx, res.StageSnrDb);

                RfAdvBotTitle.Text = "RX EQUALIZED 16-QAM CONSTELLATION (Post-PA + Friis LNA)";
                RfAdvBotChart.SetAxisStyle("In-Phase I", "Quadrature Q", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, res.RxConstI, res.RxConstQ);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null)
                {
                    RfAdvKpiBar.SetCard(0, "CASCADE NF", res.CascadeNfDb.ToString("F2", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Neutral);
                    RfAdvKpiBar.SetCard(1, "E2E EVM", res.EndToEndEvmPct.ToString("F2", CultureInfo.InvariantCulture) + " %", res.EndToEndEvmPct < 8.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                }
            }
            else if (mode == 25) // TDR Bounce Diagram & Reflection (IEEE 181)
            {
                TdrBounceResult res = RfDeepFrontierAndAnalogEngine.SimulateTdrBounceDiagram(2.0, 50.0, 50.0, 150.0, 5.0);
                RfAdvTopTitle.Text = "TDR BOUNCE DIAGRAM TRANSIENT: ■ Source End (V)  ■ Load End (V)";
                RfAdvTopChart.SetAxisStyle("Time (ns)", "Voltage (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.TimeNs, res.VsourceEnd);
                RfAdvTopChart.SetParametricData(2, res.TimeNs, res.VloadEnd);
                var diff = new double[res.TimeNs.Length];
                for (int i = 0; i < diff.Length; i++) diff[i] = res.VloadEnd[i] - res.VsourceEnd[i];
                RfAdvBotTitle.Text = "LOAD - SOURCE WAVE DIFFERENCE (V)";
                RfAdvBotChart.SetAxisStyle("Time (ns)", "ΔV (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(3, res.TimeNs, diff);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 26) // Superhet vs Zero-IF + Leeson VCO Phase Noise
            {
                SuperhetVsZeroIfResult res = RfDeepFrontierAndAnalogEngine.SimulateSuperhetAndZeroIfRx(2.45, 0.35, 28.0);
                RfAdvTopTitle.Text = "ANALOG RX SPECTRUM: ■ Superhet (Image @ f_img)  ■ Zero-IF (DC Leakage)";
                RfAdvTopChart.SetAxisStyle("Freq (GHz)", "Power (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqGhz, res.SuperhetSpectrumDb);
                RfAdvTopChart.SetParametricData(2, res.FreqGhz, res.ZeroIfSpectrumDb);
                var logOff = new double[res.OffsetKhz.Length];
                for (int i = 0; i < logOff.Length; i++) logOff[i] = Math.Log10(Math.Max(0.1, res.OffsetKhz[i]));
                RfAdvBotTitle.Text = "COLPITTS/VARACTOR VCO LEESON PHASE NOISE L(f_m)";
                RfAdvBotChart.SetAxisStyle("log10(Offset kHz)", "L(f) (dBc/Hz)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, logOff, res.LeesonPhaseNoiseDbcHz);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 27) // Analog FM Threshold + Pre-Emphasis
            {
                FmThresholdResult res = RfDeepFrontierAndAnalogEngine.AnalyzeFmThresholdAndPreEmphasis(5.0);
                RfAdvTopTitle.Text = "FM THRESHOLD EFFECT: ■ FM Output SNR  ■ FM + ITU-R Pre-Emphasis  ■ AM Baseline";
                RfAdvTopChart.SetAxisStyle("Input CNR (dB)", "Output SNR (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.CnrDb, res.FmOutSnrDb);
                RfAdvTopChart.SetParametricData(2, res.CnrDb, res.FmPreEmphSnrDb);
                RfAdvTopChart.SetParametricData(4, res.CnrDb, res.AmLinearSnrDb);
                var gainOverAm = new double[res.CnrDb.Length];
                for (int i = 0; i < gainOverAm.Length; i++) gainOverAm[i] = res.FmPreEmphSnrDb[i] - res.AmLinearSnrDb[i];
                RfAdvBotTitle.Text = "FM PROCESSING GAIN ADVANTAGE OVER AM (dB)";
                RfAdvBotChart.SetAxisStyle("Input CNR (dB)", "SNR Gain (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(3, res.CnrDb, gainOverAm);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 28) // Gonzalez Bilateral LNA Gain & NF Circles (Interactive Smith)
            {
                LnaCirclesResult res = RfDeepFrontierAndAnalogEngine.DesignLnaGainAndNoiseCircles(14.0, 1.6);
                if (RfAdvSmithChart != null)
                {
                    RfAdvTopChart.Visibility = Visibility.Collapsed;
                    RfAdvSmithChart.Visibility = Visibility.Visible;
                    RfAdvSmithChart.SetOverlayTrajectories(res.GainCircleRe, res.GainCircleIm, res.NfCircleRe, res.NfCircleIm);
                }
                RfAdvTopTitle.Text = "INTERACTIVE SMITH: CONSTANT GAIN CIRCLE (Orange) & NOISE FIGURE CIRCLE (Green)";
                RfAdvBotTitle.Text = "SMITH CIRCLE COORDINATE MAGNITUDE |Γ|";
                var idx = new double[res.GainCircleRe.Length];
                var magG = new double[res.GainCircleRe.Length];
                for (int i = 0; i < idx.Length; i++)
                {
                    idx[i] = i * 5.0;
                    magG[i] = Math.Sqrt(res.GainCircleRe[i] * res.GainCircleRe[i] + res.GainCircleIm[i] * res.GainCircleIm[i]);
                }
                RfAdvBotChart.SetAxisStyle("Circle Angle (deg)", "|Γ|", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, idx, magG);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null)
                {
                    RfAdvKpiBar.SetCard(0, "ROLLETT K", res.RollettK.ToString("F3", CultureInfo.InvariantCulture), res.RollettK > 1.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                    RfAdvKpiBar.SetCard(1, "MAG", res.MaxAvailableGainDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Neutral);
                    RfAdvKpiBar.SetCard(2, "NF_min", res.MinNoiseFigureDb.ToString("F2", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Neutral);
                }
            }
            else if (mode == 29) // Edge-Coupled Microstrip Bandpass Filter
            {
                CoupledMicrostripFilterResult res = RfDeepFrontierAndAnalogEngine.SynthesizeCoupledMicrostripFilter(2.45, 10.0, 4.4, 1.6);
                RfAdvTopTitle.Text = "EDGE-COUPLED MICROSTRIP 3RD-ORDER CHEBYSHEV BPF: ■ S21  ■ S11";
                RfAdvTopChart.SetAxisStyle("Freq (GHz)", "S-Parameter (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqGhz, res.S21Db);
                RfAdvTopChart.SetParametricData(2, res.FreqGhz, res.S11Db);
                var sec = new double[] { 1, 2, 3, 4 };
                RfAdvBotTitle.Text = "COUPLED SECTION EVEN/ODD IMPEDANCE: ■ Z0e (Ω)  ■ Z0o (Ω)";
                RfAdvBotChart.SetAxisStyle("Coupled Section #", "Impedance (Ω)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, sec, res.Z0EvenOhms);
                RfAdvBotChart.SetParametricData(3, sec, res.Z0OddOhms);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 30) // 3GPP OFDM LS vs MMSE Channel Est & Polar FEC
            {
                OfdmChannelEstResult res = RfDeepFrontierAndAnalogEngine.RunOfdmChannelEstAndPolarCode(4);
                RfAdvTopTitle.Text = "3GPP OFDM CHANNEL ESTIMATION MSE (dB): ■ LS  ■ MMSE";
                RfAdvTopChart.SetAxisStyle("SNR (dB)", "MSE (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(1, res.SnrDb, res.LsEstMseDb);
                RfAdvTopChart.SetParametricData(2, res.SnrDb, res.MmseEstMseDb);
                RfAdvBotTitle.Text = "5G NR POLAR FEC (TS 38.212): ■ Uncoded log10(BER)  ■ Polar R=1/2";
                RfAdvBotChart.SetAxisStyle("SNR (dB)", "log10(BER)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, res.SnrDb, res.UncodedBer);
                RfAdvBotChart.SetParametricData(0, res.SnrDb, res.PolarFecBer);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 31) // 6G RIS Phase Optimization + ISAC
            {
                RisIsacResult res = RfDeepFrontierAndAnalogEngine.OptimizeRisPhaseAndIsacWaveform(45.0, 128);
                RfAdvTopTitle.Text = "6G RIS COHERENT BEAMFORMING: ■ Comms Rate (bps/Hz)  ■ Radar CRLB (m)";
                RfAdvTopChart.SetAxisStyle("RIS Elements N", "Rate (bps/Hz) / CRLB (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.RisElementsN, res.CommsRateBpsHz);
                RfAdvTopChart.SetParametricData(1, res.RisElementsN, res.RadarCrlbMeters);
                RfAdvBotTitle.Text = "ISAC INTEGRATED RADAR RANGE PROFILE (Target @ 45m, dB)";
                RfAdvBotChart.SetAxisStyle("Range (m)", "Normalized Echo (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, res.RangeProfileMeters, res.IsacRangeEchoDb);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 32) // Coax Loss & Standing Wave |V(z)|
            {
                CoaxAndStandingWaveResult res = RfStandardClosureEngine.AnalyzeCoaxAndStandingWave(0.45);
                RfAdvTopTitle.Text = "COAX STANDING WAVE ENVELOPE |V(z)| ALONG LINE (λ)";
                RfAdvTopChart.SetAxisStyle("Position z/λ", "|V(z)| (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.DistanceLambda, res.StandingWaveEnvelopeV);
                RfAdvBotTitle.Text = "COAX ATTENUATION (dB/10m): ■ RG-58  ■ LMR-400";
                RfAdvBotChart.SetAxisStyle("Freq (GHz)", "Loss (dB/10m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.FreqGhz, res.Rg58LossDbPer10m);
                RfAdvBotChart.SetParametricData(1, res.FreqGhz, res.Lmr400LossDbPer10m);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 33) // NRZ/Manchester/AMI PSD + RRC ISI Eye
            {
                SsbLineCodeAndRrcResult res = RfStandardClosureEngine.SimulateLineCodingAndRrcEye(0.35);
                RfAdvTopTitle.Text = "LINE CODE PSD (dB): ■ NRZ  ■ Manchester  ■ AMI";
                RfAdvTopChart.SetAxisStyle("Norm Freq f·Tb", "PSD (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqNorm, res.NrzPsdDb);
                RfAdvTopChart.SetParametricData(1, res.FreqNorm, res.ManchesterPsdDb);
                RfAdvTopChart.SetParametricData(2, res.FreqNorm, res.AmiPsdDb);
                RfAdvBotTitle.Text = "RAISED-COSINE ISI EYE DIAGRAM (2-UI Trace)";
                RfAdvBotChart.SetAxisStyle("Time (UI)", "Amplitude (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, res.EyeTimeUi, res.EyeSampleVolts);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 34) // Circular Waveguide TE11/TM01 & Skin Depth
            {
                CircularWgAndSkinDepthResult res = RfStandardClosureEngine.AnalyzeCircularWaveguideAndSkinDepth(12.0);
                RfAdvTopTitle.Text = "CIRCULAR WAVEGUIDE TE11 ATTENUATION (α dB/m)";
                RfAdvTopChart.SetAxisStyle("Freq (GHz)", "α_c (dB/m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqGhz, res.Te11AttenDbPerM);
                RfAdvBotTitle.Text = "COPPER SKIN DEPTH δ (μm) vs FREQUENCY";
                RfAdvBotChart.SetAxisStyle("Freq (GHz)", "Skin Depth δ (μm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, res.FreqGhz, res.CopperSkinDepthUm);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 35) // PA Load-Pull & Colpitts Startup
            {
                LoadPullAndColpittsResult res = RfStandardClosureEngine.ComputeLoadPullAndColpitts(0.32, -0.18);
                RfAdvTopTitle.Text = "PA LOAD-PULL CONSTANT-POWER CONTOUR ON Γ-PLANE";
                RfAdvTopChart.SetAxisStyle("Re(Γ)", "Im(Γ)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.LoadPullRe, res.LoadPullIm);
                RfAdvBotTitle.Text = "COLPITTS OSCILLATOR NONLINEAR STARTUP TRANSIENT v(t)";
                RfAdvBotChart.SetAxisStyle("Time (ns)", "v_tank (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, res.OscTimeNs, res.OscVtankVolts);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 36 || mode == 37) // Clarke/Jakes Doppler + MIMO WF + SC-FDMA PAPR CCDF
            {
                JakesWaterFillScFdmaResult res = RfStandardClosureEngine.SimulateJakesWaterFillingAndScFdma(15.0);
                RfAdvTopTitle.Text = "CLARKE/JAKES U-SHAPED DOPPLER SPECTRUM S(f/f_D)";
                RfAdvTopChart.SetAxisStyle("Norm Doppler f/f_D", "PSD", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.DopplerShiftNorm, res.JakesPsd);
                RfAdvBotTitle.Text = "UPLINK 4G/5G PAPR CCDF: ■ OFDMA  ■ SC-FDMA";
                RfAdvBotChart.SetAxisStyle("PAPR Threshold (dB)", "CCDF", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.PaprDb, res.OfdmCcdf);
                RfAdvBotChart.SetParametricData(1, res.PaprDb, res.ScFdmaCcdf);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 38 || mode == 39) // Dolph-Chebyshev Mutual Coupling + 3GPP Hybrid OMP Beamforming
            {
                ArrayCouplingAndHybridBfResult res = RfStandardClosureEngine.SimulateMutualCouplingAndHybridBf(16);
                RfAdvTopTitle.Text = "ARRAY PATTERN (dB): ■ Uniform  ■ Dolph-Chebyshev (-30 dB)";
                RfAdvTopChart.SetAxisStyle("Angle θ (deg)", "Pattern (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.AngleDeg, res.UniformPatternDb);
                RfAdvTopChart.SetParametricData(1, res.AngleDeg, res.DolphChebyshevPatternDb);
                RfAdvBotTitle.Text = "mmWAVE HYBRID OMP vs FULL-DIGITAL RATE (bps/Hz)";
                RfAdvBotChart.SetAxisStyle("SNR (dB)", "Spectral Efficiency (bps/Hz)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, res.SnrDb, res.DigitalBfRate);
                RfAdvBotChart.SetParametricData(0, res.SnrDb, res.HybridOmpBfRate);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 40) // S2 K-12 AM/DSB/SSB/FM Complete + Carson BW
            {
                AnalogModulationBenchResult res = RfPhaseS2Engine.RunAnalogModulationBench(0.7, 2.5, Math.Max(500.0, fVal * 1000.0));
                RfAdvTopTitle.Text = "ANALOG MODULATION: ■ AM Waveform  ■ FM Waveform";
                RfAdvTopChart.SetAxisStyle("Time (us)", "Amplitude (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.TimeUs, res.AmWaveform);
                RfAdvTopChart.SetParametricData(1, res.TimeUs, res.FmWaveform);
                RfAdvBotTitle.Text = "SSB SUPPRESSED-CARRIER SPECTRUM (dB)";
                RfAdvBotChart.SetAxisStyle("Bin", "Level (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                var bins = new double[res.SsbSpectrumDb.Length];
                for (int i = 0; i < bins.Length; i++) bins[i] = i;
                RfAdvBotChart.SetParametricData(2, bins, res.SsbSpectrumDb);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 41) // S2 B.Sc. Binomial/Chebyshev + Costas/Gardner
            {
                MultiSectionAndSyncResult res = RfPhaseS2Engine.RunMultiSectionAndCarrierSync(RfAdvParseDouble(MatchZ0Box != null ? MatchZ0Box.Text : "50", 50.0), RfAdvParseDouble(MatchRlBox != null ? MatchRlBox.Text : "120", 120.0), Math.Max(1, Math.Min(6, (int)Math.Round(RfAdvParseDouble(RfAdvParamABox != null ? RfAdvParamABox.Text : "3", 3.0)))) );
                RfAdvTopTitle.Text = "MULTI-SECTION TRANSFORMER |S11| (dB): ■ Binomial  ■ Chebyshev";
                RfAdvTopChart.SetAxisStyle("Freq (GHz)", "|S11| (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqGhz, res.BinomialS11Db);
                RfAdvTopChart.SetParametricData(1, res.FreqGhz, res.ChebyshevS11Db);
                RfAdvBotTitle.Text = "COSTAS PHASE LOCK (deg) & GARDNER TIMING ERROR";
                RfAdvBotChart.SetAxisStyle("Symbol", "Phase / Timing Err", AxisTickStyle.Plain, AxisTickStyle.Plain);
                var sym = new double[res.CostasPhaseErrDeg.Length];
                for (int i = 0; i < sym.Length; i++) sym[i] = i;
                RfAdvBotChart.SetParametricData(2, sym, res.CostasPhaseErrDeg);
                RfAdvBotChart.SetParametricData(3, sym, res.GardnerTimingErr);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 42) // S2 M.Sc. 2-Port SOLT + mu/mu' + Kuroda + 3GPP TDL
            {
                TwoPortSoltMuChannelResult res = RfPhaseS2Engine.RunTwoPortSoltMuAnd3gppTdl(Math.Max(0.5, fVal));
                RfAdvTopTitle.Text = "EDWARDS-SINSKY STABILITY: ■ μ (Load)  ■ μ' (Source)";
                RfAdvTopChart.SetAxisStyle("Freq (GHz)", "μ / μ'", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqGhz, res.MuSource);
                RfAdvTopChart.SetParametricData(1, res.FreqGhz, res.MuPrimeLoad);
                RfAdvBotTitle.Text = "3GPP TR 38.901 TDL-A FREQUENCY SELECTIVE RESPONSE (dB)";
                RfAdvBotChart.SetAxisStyle("Freq (GHz)", "|H(f)| (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, res.FreqGhz, res.TdlChannelMagDb);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 43) // S2 Ph.D. SAR LFM + OTFS + .cf32 + ETSI SEM
            {
                double sarBw = Math.Max(20.0, RfAdvParseDouble(RfAdvFreqBox != null ? RfAdvFreqBox.Text : "150", 150.0));
                RadarSarOtfsSemResult res = RfPhaseS2Engine.RunSarOtfsSemAndCf32(sarBw);
                RfAdvTopTitle.Text = "SAR LFM CHIRP MATCHED-FILTER RANGE PROFILE (dB)";
                RfAdvTopChart.SetAxisStyle("Range (m)", "Compression (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.RangeBinsM, res.SarMatchedFilterDb);
                RfAdvBotTitle.Text = "ETSI EN 300 328 / 3GPP SEM: ■ Limit  ■ Measured";
                RfAdvBotChart.SetAxisStyle("Offset (MHz)", "Power (dBm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, res.SemOffsetMhz, res.SemLimitDbm);
                RfAdvBotChart.SetParametricData(2, res.SemOffsetMhz, res.SemMeasuredDbm);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 44) // S2 Analog Pierce/Hartley/Clapp + PIN AGC + Superhet
            {
                RfAnalogEquivalentsS2Result res = RfPhaseS2Engine.RunRfAnalogEquivalentsS2(Math.Max(1.0, fVal));
                RfAdvTopTitle.Text = "PIERCE CRYSTAL OSCILLATOR BARKHAUSEN LOOP GAIN (dB)";
                RfAdvTopChart.SetAxisStyle("Freq (MHz)", "Loop Gain (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqMhz, res.PierceLoopGainDb);
                RfAdvBotTitle.Text = "PIN DIODE AGC ATTENUATION (dB) & SUPERHET IMAGE REJECTION";
                RfAdvBotChart.SetAxisStyle("Freq (MHz)", "dB", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, res.FreqMhz, res.PinAgcAttenDb);
                RfAdvBotChart.SetParametricData(2, res.FreqMhz, res.SuperhetImageRejDb);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 45) // T2 IEEE 287 Interactive Smith Matching Builder
            {
                // RF-34 fix: an EMPTY ladder is a real state, not a request for a
                // demo. This used to substitute a three-element ladder the user
                // never built, so pressing "Reset" (or "Undo" past the first
                // element) brought that phantom ladder back and the next
                // trajectory was somebody else's design. The demo ladder still
                // exists -- it is what the mode shows on a fresh panel -- but it
                // is now installed into the list once, so it appears in the
                // editor and can be edited or reset away deliberately.
                if (_customSmithSteps.Count == 0 && !_smithLadderSeeded)
                {
                    _smithLadderSeeded = true;
                    _customSmithSteps.Add(new T2SmithStepElement { Kind = T2SmithElementKind.ShuntCapacitor, Value = 1.6 });
                    _customSmithSteps.Add(new T2SmithStepElement { Kind = T2SmithElementKind.SeriesInductor, Value = 2.8 });
                    _customSmithSteps.Add(new T2SmithStepElement { Kind = T2SmithElementKind.OpenStubLambda, Value = 0.06 });
                }
                T2SmithStepElement[] steps = _customSmithSteps.ToArray();
                if (steps.Length == 0)
                {
                    RfAdvReadoutBox.Text = "No ladder elements. Add one with the Series L/C, Shunt L/C or Open Stub buttons.";
                    RfAdvTopChart.ClearAll();
                    return;
                }
                T2SmithTrajectoryResult res = RfPhaseT2StandardEngine.SolveStepByStepSmithMatching(Math.Max(5.0, pA), pB, Math.Max(0.5, fVal), steps, 50.0);
                RfAdvTopTitle.Text = "IEEE 287 INTERACTIVE SMITH MATCHING (" + steps.Length + " Steps)";
                if (RfAdvSmithChart != null)
                {
                    RfAdvTopChart.Visibility = Visibility.Collapsed;
                    RfAdvSmithChart.Visibility = Visibility.Visible;
                    int last = res.TrajectoryGammaRe.Length - 1;
                    RfAdvSmithChart.SetImpedancePoint(new Complex(res.TrajectoryGammaRe[last], res.TrajectoryGammaIm[last]));
                    RfAdvSmithChart.SetOverlayTrajectories(res.TrajectoryGammaRe, res.TrajectoryGammaIm);
                }
                else
                {
                    RfAdvTopChart.SetParametricData(0, res.TrajectoryGammaRe, res.TrajectoryGammaIm);
                }
                RfAdvBotTitle.Text = "MATCHED RETURN LOSS |S11| (dB) ACROSS BAND";
                RfAdvBotChart.SetAxisStyle("Freq (GHz)", "|S11| (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.FreqGhz, res.MatchedS11Db);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null) RfAdvKpiBar.SetCard(2, "VSWR", res.FinalVswr.ToString("F2", CultureInfo.InvariantCulture) + ":1", KpiStatusKind.Neutral);
            }
            else if (mode == 46) // T2 IEEE 802.11 / 3GPP End-to-End Digital Link
            {
                EndToEndDigitalLinkResult res = RfPhaseT2StandardEngine.RunEndToEndDigitalCommsLink(Math.Max(4.0, Math.Min(26.0, pA)));
                RfAdvTopTitle.Text = "IEEE 802.11 / 3GPP 16-QAM CONSTELLATION (Post-Sync + Eq)";
                RfAdvTopChart.SetAxisStyle("In-Phase I", "Quadrature Q", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.ConstellationI, res.ConstellationQ);
                RfAdvBotTitle.Text = "LOG10(BER) WATERFALL: ■ Uncoded  ■ FEC Coded";
                RfAdvBotChart.SetAxisStyle("Eb/N0 (dB)", "log10(BER)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, res.SnrSweepDb, res.UncodedBer);
                RfAdvBotChart.SetParametricData(2, res.SnrSweepDb, res.CodedBer);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null) RfAdvKpiBar.SetCard(2, "EVM", res.EvmPct.ToString("F2", CultureInfo.InvariantCulture) + "%", KpiStatusKind.Neutral);
            }
            else if (mode == 47) // T2 ITU-T G.652 Optical Fiber Link
            {
                OpticalFiberLinkResult res = RfPhaseT2StandardEngine.AnalyzeOpticalFiberLink(Math.Max(1.0, fVal), 2.0, Math.Max(1.0, pA));
                RfAdvTopTitle.Text = "ITU-T G.652 1550nm OPTICAL FIBER LINK POWER BUDGET (dBm)";
                RfAdvTopChart.SetAxisStyle("Distance (km)", "Rx Power (dBm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.DistanceKm, res.ReceivedPowerDbm);
                RfAdvBotTitle.Text = "OPTICAL DISPERSION-LIMITED EYE ENVELOPE (UI)";
                RfAdvBotChart.SetAxisStyle("Time (UI)", "Normalized Eye", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, res.EyeTimeUi, res.EyeAmp);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null) RfAdvKpiBar.SetCard(2, "OPT MARGIN", res.LinkMarginDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", res.LinkViable ? KpiStatusKind.Pass : KpiStatusKind.Violation);
            }
            else if (mode == 48) // T2 IEEE 686 Radar CA-CFAR + Ambiguity + SFDR + KiCad Layout
            {
                RadarCfarSfdrLayoutResult res = RfPhaseT2StandardEngine.RunRadarCfarSfdrAndLayout(1e-4);
                RfAdvTopTitle.Text = "IEEE 686 RADAR CA-CFAR DETECTION: ■ Echo (dB)  ■ CFAR Threshold";
                RfAdvTopChart.SetAxisStyle("Range Bin", "Power (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.RangeBin, res.EchoPowerDb);
                RfAdvTopChart.SetParametricData(1, res.RangeBin, res.CaCfarThresholdDb);
                RfAdvBotTitle.Text = "DELAY AMBIGUITY FUNCTION CUT |χ(τ, 0)|";
                RfAdvBotChart.SetAxisStyle("Delay Bin", "|χ|", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, res.RangeBin, res.AmbiguityDelayCut);
                RfAdvReadoutBox.Text = res.Summary + "\r\n\r\n" + res.KicadFootprintSnippet;
                if (RfAdvKpiBar != null) RfAdvKpiBar.SetCard(2, "SFDR", res.SfdrDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Neutral);
            }
            else if (mode == 49) // U2 Superhet Spur Plan + Two-Tone IMD3 / SFDR
            {
                SuperhetTwoToneImd3Result res = RfPhaseU2Engine.AnalyzeSuperhetSpursAndTwoToneImd3(Math.Max(100.0, fVal * 1000.0), 140.0, -15.0);
                RfAdvTopTitle.Text = "TWO-TONE IMD3 TEST SPECTRUM (dBm): f1, f2 & 2f1-f2 / 2f2-f1";
                RfAdvTopChart.SetAxisStyle("Freq (MHz)", "Power (dBm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.SpectrumMhz, res.TwoToneDbm);
                RfAdvBotTitle.Text = "SUPERHETERODYNE MIXER SPUR TABLE m*f_RF - n*f_LO (dBc)";
                RfAdvBotChart.SetAxisStyle("Spur #", "Level (dBc)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, res.SpurIndex, res.SpurLevelDbc);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null) RfAdvKpiBar.SetCard(2, "SFDR", res.SfdrDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Neutral);
            }
            else if (mode == 50) // U2 Real Text Payload 16-QAM + Hamming(7,4) Physical Link
            {
                RealTextPhysicalLinkResult res = RfPhaseU2Engine.TransmitRealTextOverPhysicalLink("IEEE-802.11-OcsFFT-LAB", Math.Max(6.0, Math.Min(26.0, pA)));
                RfAdvTopTitle.Text = "16-QAM + HAMMING(7,4) PHYSICAL TEXT LINK CONSTELLATION";
                RfAdvTopChart.SetAxisStyle("In-Phase I", "Quadrature Q", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.ConstellationI, res.ConstellationQ);
                var symIdx = new double[res.BitErrorProfile.Length];
                for (int i = 0; i < symIdx.Length; i++) symIdx[i] = i;
                RfAdvBotTitle.Text = "SYMBOL BIT-ERROR PROFILE AFTER HAMMING(7,4) FEC";
                RfAdvBotChart.SetAxisStyle("Symbol #", "Bit Errors", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, symIdx, res.BitErrorProfile);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null) RfAdvKpiBar.SetCard(2, "EVM", res.EvmPct.ToString("F2", CultureInfo.InvariantCulture) + "%", KpiStatusKind.Neutral);
            }
            else if (mode == 51) // U2 Radar 2D Ambiguity Surface |chi(tau,fd)| + OS-CFAR vs CA-CFAR
            {
                RadarAmbiguityOsCfarResult res = RfPhaseU2Engine.ComputeRadarAmbiguitySurfaceAndOsCfar(Math.Max(20.0, pA * 4.0));
                RecordRfExportData(res.RangeBin, res.EchoDb, "Range bin", "Echo (dB)", "CA-CFAR radar");
                RfAdvTopTitle.Text = "IEEE 686 RADAR 2D LFM AMBIGUITY SURFACE |χ(τ, fd)| (dB)";
                RfAdvTopChart.Visibility = Visibility.Collapsed;
                RfAdvHeatmap.Visibility = Visibility.Visible;
                RfAdvHeatmap.SetAxisTitles("Delay Bin", "Doppler Bin");
                RfAdvHeatmap.SetColorRange(-40.0, 0.0);
                RfAdvHeatmap.SetSignedData(res.AmbiguityMatrixDb, 0.0, 1.0, 0.0, 1.0);
                RfAdvHeatmap.FitToHome();
                RfAdvBotTitle.Text = "CFAR COMPARISON: ■ Echo  ■ CA-CFAR  ■ OS-CFAR (Close-Target Immune)";
                RfAdvBotChart.SetAxisStyle("Range Bin", "Power (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.RangeBin, res.EchoDb);
                RfAdvBotChart.SetParametricData(1, res.RangeBin, res.CaCfarDb);
                RfAdvBotChart.SetParametricData(2, res.RangeBin, res.OsCfarDb);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 52) // V3 TVET: Audio AM/FM Envelope vs Sync + ITU-T G.652 Fiber OTDR
            {
                // RF-52 fix: the boxes are labelled "AM Index m" and "Fault km"
                // and the code multiplied them by 0.04 and 0.7. A typed index of
                // 0.8 became 0.032 and then hit the engine's 0.2 floor, so the
                // number on screen was the floor, not the operator's input; a
                // 20 km fault was analysed at 14 km. They are passed as typed,
                // with the engine's own physical limits stated here instead.
                // AM index m is 0..1 by definition (m = 1 is 100 % modulation).
                AudioModemAndOtdrResult res = RfPhaseV2Engine.SimulateAudioModemAndOtdr(
                    Math.Max(0.0, Math.Min(1.0, pA)), Math.Max(0.1, Math.Min(200.0, pB)));
                RecordRfExportData(res.FiberKm, res.OtdrBackscatterDb, "Distance (km)", "Backscatter (dB)", "OTDR");
                RfAdvTopTitle.Text = "AUDIO AM MODEM: ■ Original Audio  ■ Envelope Demod  ■ Sync Demod";
                RfAdvTopChart.SetAxisStyle("Time (ms)", "Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.TimeMs, res.BasebandAudio);
                RfAdvTopChart.SetParametricData(1, res.TimeMs, res.EnvelopeDemod);
                RfAdvTopChart.SetParametricData(2, res.TimeMs, res.SyncDemod);
                RfAdvBotTitle.Text = "ITU-T G.652 FIBER OTDR BACKSCATTER TRACE (dB vs km)";
                RfAdvBotChart.SetAxisStyle("Distance (km)", "Backscatter (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.FiberKm, res.OtdrBackscatterDb);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 53) // V3 B.Sc.: PCM u-Law + Delta Mod + Fresnel Brewster (IEEE 211)
            {
                // RF-53 fix: "Delta Step" was multiplied by 0.008, so the typed
                // step was not the step. A PCM quantiser step is a fraction of
                // full scale; it is used as typed over the 0.001..1 range the
                // comparator can resolve.
                PcmDeltaAndFresnelResult res = RfPhaseV2Engine.RunPcmDeltaAndFresnel(
                    Math.Max(1.2, Math.Min(12.0, fVal)), Math.Max(0.001, Math.Min(1.0, pA)));
                RecordRfExportData(res.AngleDeg, res.GammaTmAbs, "Incidence (deg)", "|Gamma_TM|", "Fresnel");
                RfAdvTopTitle.Text = "IEEE 211 FRESNEL REFLECTION |Γ_TE| vs |Γ_TM| (BREWSTER ANGLE)";
                RfAdvTopChart.SetAxisStyle("Incidence Angle (°)", "|Γ|", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.AngleDeg, res.GammaTeAbs);
                RfAdvTopChart.SetParametricData(1, res.AngleDeg, res.GammaTmAbs);
                RfAdvBotTitle.Text = "PCM μ-LAW QUANTIZED vs DELTA MODULATION STAIRCASE";
                RfAdvBotChart.SetAxisStyle("Sample #", "Amplitude", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, res.SampleIdx, res.PcmMuLaw);
                RfAdvBotChart.SetParametricData(3, res.SampleIdx, res.DeltaModWave);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null) RfAdvKpiBar.SetCard(2, "BREWSTER", res.BrewsterAngleDeg.ToString("F1", CultureInfo.InvariantCulture) + "°", KpiStatusKind.Neutral);
            }
            else if (mode == 54) // V3 B.Sc.: Waveguide 2D EM Field Contour & Elliptical Polarization
            {
                WaveguideFieldAndPolarizationResult res = RfPhaseV2Engine.ComputeWaveguideEmFieldAndPolarization(1 + (sub % 2), sub >= 2 ? 1 : 0, pA);
                RecordRfExportData(res.PolEx, res.PolEy, "E_x field", "E_y field", "2D EM field");
                RfAdvTopTitle.Text = "WR-90 WAVEGUIDE 2D TRANSVERSE EM FIELD CONTOUR";
                RfAdvTopChart.Visibility = Visibility.Collapsed;
                RfAdvHeatmap.Visibility = Visibility.Visible;
                RfAdvHeatmap.SetAxisTitles("WR-90 X", "WR-90 Y");
                RfAdvHeatmap.SetColorRange(-1.0, 1.0);
                RfAdvHeatmap.SetSignedData(res.FieldMatrix, 0.0, 1.0, 0.0, 1.0);
                RfAdvHeatmap.FitToHome();
                RfAdvBotTitle.Text = "POLARIZATION LOCUS (Ex vs Ey) — LINEAR / ELLIPTICAL / CIRCULAR";
                RfAdvBotChart.SetAxisStyle("Ex", "Ey", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.PolEx, res.PolEy);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null) RfAdvKpiBar.SetCard(2, "AR (dB)", res.AxialRatioDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Neutral);
            }
            else if (mode == 55) // V3 M.Sc.: Real .s2p LNA Stability (K, Δ) + RFIC Zero-IF IIP2
            {
                RealS2pLnaAndZeroIfResult res = RfPhaseV2Engine.DesignLnaFromRealS2pAndZeroIf(_loadedS2pText, Math.Max(20.0, pA));
                RecordRfExportData(res.FreqGhz, res.RollettK, "Frequency (GHz)", "Rollett K", "stability");
                RfAdvTopTitle.Text = "REAL .S2P LNA NOISE CIRCLE ON SMITH CHART (IEEE 287)";
                if (RfAdvSmithChart != null)
                {
                    RfAdvTopChart.Visibility = Visibility.Collapsed;
                    RfAdvSmithChart.Visibility = Visibility.Visible;
                    RfAdvSmithChart.SetImpedancePoint(new Complex(res.NoiseCircleRe[0], res.NoiseCircleIm[0]));
                    RfAdvSmithChart.SetOverlayTrajectories(res.NoiseCircleRe, res.NoiseCircleIm);
                }
                else
                {
                    RfAdvTopChart.SetParametricData(0, res.NoiseCircleRe, res.NoiseCircleIm);
                }
                RfAdvBotTitle.Text = "ROLLETT STABILITY K(f) & MAXIMUM STABLE GAIN MSG (dB)";
                RfAdvBotChart.SetAxisStyle("Freq (GHz)", "K / dB", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.FreqGhz, res.RollettK);
                RfAdvBotChart.SetParametricData(1, res.FreqGhz, res.MaxGainDb);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null) RfAdvKpiBar.SetCard(2, "K_MIN", res.MinStabilityK.ToString("F2", CultureInfo.InvariantCulture), res.MinStabilityK > 1.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
            }
            else if (mode == 56) // V3 Ph.D.: Interactive 2D Yee FDTD -> Broadband S11(f), S21(f)
            {
                CustomFdtdSParamResult res = RfPhaseV2Engine.RunCustomGeometryFdtdToSParams(_customFdtdPec, Math.Max(1.0, Math.Min(12.0, fVal)));
                RecordRfExportData(res.FreqGhz, res.S21Db, "Frequency (GHz)", "|S21| (dB)", "two-port sweep");
                RfAdvTopTitle.Text = "2D YEE FDTD Ez(x,y) WAVE SNAPSHOT (Click 'Paint FDTD Wall' to toggle iris)";
                RfAdvTopChart.Visibility = Visibility.Collapsed;
                RfAdvHeatmap.Visibility = Visibility.Visible;
                RfAdvHeatmap.SetAxisTitles("Grid X (Δx)", "Grid Y (Δy)");
                RfAdvHeatmap.SetColorRange(-0.35, 0.35);
                RfAdvHeatmap.SetSignedData(res.EzSnapshot, 0.0, 1.0, 0.0, 1.0);
                RfAdvHeatmap.FitToHome();
                RfAdvBotTitle.Text = "EXTRACTED BROADBAND S-PARAMS: ■ S21 (dB)  ■ S11 (dB)";
                RfAdvBotChart.SetAxisStyle("Freq (GHz)", "Magnitude (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.FreqGhz, res.S21Db);
                RfAdvBotChart.SetParametricData(1, res.FreqGhz, res.S11Db);
                RfAdvReadoutBox.Text = res.Summary;
            }
            else if (mode == 57) // V3 Ph.D.: 6G THz Beam Squint (Phase Shifter vs TTD) + ISAC
            {
                double steerRaw = RfAdvParseDouble(RfAdvFreqBox != null ? RfAdvFreqBox.Text : "35", 35.0);
                double steer = Math.Max(-45.0, Math.Min(45.0, steerRaw));
                ThzBeamSquintIsacResult res = RfPhaseV2Engine.AnalyzeThzBeamSquintAndIsac(steer, Math.Max(2.0, Math.Min(40.0, pA)));
                RecordRfExportData(res.AngleDeg, res.TrueTimeDelayGainDb, "Steering (deg)", "Gain (dB)", "phased array TTD");
                RfAdvTopTitle.Text = "6G THz BEAM SQUINT: ■ Phase Shifter (Drifted)  ■ True-Time-Delay (Aligned)";
                RfAdvTopChart.SetAxisStyle("Angle θ (°)", "Array Gain (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.AngleDeg, res.PhaseShifterGainDb);
                RfAdvTopChart.SetParametricData(1, res.AngleDeg, res.TrueTimeDelayGainDb);
                RfAdvBotTitle.Text = "SQUINT-COMPENSATED TTD PATTERN VS ANGLE";
                RfAdvBotChart.SetAxisStyle("Angle θ (°)", "Gain (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, res.AngleDeg, res.TrueTimeDelayGainDb);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null) RfAdvKpiBar.SetCard(2, "SQUINT", res.SquintShiftDeg.ToString("F1", CultureInfo.InvariantCulture) + "°", KpiStatusKind.Neutral);
            }
            else if (mode == 58) // V3 Industry: Pre-Compliance (ACLR/OBW/CISPR 32) + Gerber RS-274X
            {
                RfPreComplianceGerberResult res = RfPhaseV2Engine.RunRfPreComplianceAndGerber(Math.Max(0.4, fVal));
                RecordRfExportData(res.FreqOffsetMhz, res.PsdDbm, "Offset (MHz)", "PSD (dBm)", "spectrum analyzer");
                RfAdvTopTitle.Text = "ETSI / CISPR 32 PRE-COMPLIANCE: ■ Tx PSD (dBm)  ■ Regulatory Mask";
                RfAdvTopChart.SetAxisStyle("Offset (MHz)", "PSD (dBm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqOffsetMhz, res.PsdDbm);
                RfAdvTopChart.SetParametricData(1, res.FreqOffsetMhz, res.CisprLimitDbm);
                RfAdvBotTitle.Text = "MICROSTRIP PATCH GERBER RS-274X VERIFICATION";
                RfAdvBotChart.SetAxisStyle("Offset (MHz)", "Margin (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, res.FreqOffsetMhz, res.PsdDbm);
                RfAdvReadoutBox.Text = res.Summary + "\r\n\r\n" + res.GerberRs274x;
                if (RfAdvKpiBar != null) RfAdvKpiBar.SetCard(2, "ACLR", res.AclrDb.ToString("F1", CultureInfo.InvariantCulture) + " dBc", res.MaskPass ? KpiStatusKind.Pass : KpiStatusKind.Warning);
            }
            else if (mode == 59) // W3 M.Sc.: Real Disk .s1p/.s2p OSL & 2-Port SOLT VNA Cal
            {
                VnaTouchstoneCalResult res = RfPhaseW3Engine.CalibrateVnaFromTouchstoneFiles(null, null, null, null, _loadedS2pText);
                RecordRfExportData(res.FreqGhz, res.CalS11Db, "Frequency (GHz)", "|S11| calibrated (dB)", "OSL 1-port");
                RfAdvTopTitle.Text = "REAL TOUCHSTONE VNA OSL/SOLT CALIBRATION: ■ Raw S11 (dB)  ■ Calibrated S11 (dB)";
                RfAdvTopChart.SetAxisStyle("Freq (GHz)", "S11 (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqGhz, res.RawS11Db);
                RfAdvTopChart.SetParametricData(1, res.FreqGhz, res.CalS11Db);
                RfAdvBotTitle.Text = "CALIBRATED S21 GAIN (dB) & ERROR DIRECTIVITY (dB)";
                RfAdvBotChart.SetAxisStyle("Freq (GHz)", "Magnitude (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(2, res.FreqGhz, res.CalS21Db);
                RfAdvBotChart.SetParametricData(3, res.FreqGhz, res.ErrorDirectivityDb);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null)
                {
                    // A 3-term OSL solve from user standards is a real 1-port correction, but it
                    // is not a full 12-term IEEE 287 verification (no isolation, no load-match
                    // definition, no uncertainty budget). Label what was actually done.
                    bool isCal = res.Summary != null && res.Summary.IndexOf("Custom OSL", StringComparison.Ordinal) >= 0;
                    bool hasCalTrace = false;
                    for (int k = 0; k < res.CalS11Db.Length; k++)
                        if (!double.IsNaN(res.CalS11Db[k])) { hasCalTrace = true; break; }
                    RfAdvKpiBar.SetCard(2, "CAL ΔRL", res.MeanReturnLossImprovedDb.ToString("F2", CultureInfo.InvariantCulture) + " dB", isCal ? KpiStatusKind.Pass : KpiStatusKind.Neutral);
                    RfAdvKpiBar.SetCard(3, "1-PORT OSL", hasCalTrace ? "[S11 CAL] 3-TERM" : "[UNCAL] load OSL", hasCalTrace ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                }
            }
            else if (mode == 60) // W3 B.Sc.: Complete Telecom I/II Transceiver (M-FSK/GMSK/DSSS/DFE/Gardner+Costas)
            {
                double isi = Math.Max(0.0, Math.Min(0.65, pB > 1.0 ? pB * 0.01 : pB));
                CompleteTransceiverResult res = RfPhaseW3Engine.RunCompleteAnalogDigitalTransceiver(pA, sub, isi);
                RecordRfExportData(res.TimeSamples, res.RecoveredAudio, "Sample", "Recovered audio", "PCM/delta");
                var logMfsk = new double[res.SnrDb.Length];
                var logGmsk = new double[res.SnrDb.Length];
                var logDfe = new double[res.SnrDb.Length];
                for (int i = 0; i < res.SnrDb.Length; i++)
                {
                    logMfsk[i] = Math.Log10(Math.Max(1e-6, res.BerMFSK[i]));
                    logGmsk[i] = Math.Log10(Math.Max(1e-6, res.BerGmsk[i]));
                    logDfe[i] = Math.Log10(Math.Max(1e-6, res.BerEqualizedDfe[i]));
                }
                RfAdvTopTitle.Text = "TELECOM II BER vs Eb/N0: ■ 2-FSK  ■ GMSK (BT=0.3)  ■ MMSE-DFE Equalized";
                RfAdvTopChart.SetAxisStyle("Eb/N0 (dB)", "log10(BER)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.SnrDb, logMfsk);
                RfAdvTopChart.SetParametricData(1, res.SnrDb, logGmsk);
                RfAdvTopChart.SetParametricData(2, res.SnrDb, logDfe);
                RfAdvBotTitle.Text = "GARDNER TED + COSTAS LOOP RECOVERED CONSTELLATION";
                RfAdvBotChart.SetAxisStyle("In-Phase (I)", "Quadrature (Q)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetScatterMode(0, true);
                RfAdvBotChart.SetParametricData(0, res.ConstI, res.ConstQ);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null)
                {
                    RfAdvKpiBar.SetCard(2, "COSTAS ERR", res.CostasPhaseErrDeg.ToString("F2", CultureInfo.InvariantCulture) + "°", KpiStatusKind.Neutral);
                    RfAdvKpiBar.SetCard(3, "SHANNON", "theory -1.59 dB REF", KpiStatusKind.Neutral);
                }
            }
            else if (mode == 61) // W3 B.Sc./M.Sc.: Bidirectional PCB Tx-Line (40GHz) + Horn/Helical/Dish + ICNIRP SAR
            {
                double z0 = Math.Max(20.0, Math.Min(110.0, pA >= 20.0 ? pA : 50.0));
                double er = Math.Max(2.1, Math.Min(12.0, pB <= 12.0 ? pB : 3.66));
                PcbAndPracticalAntennaResult res = RfPhaseW3Engine.DesignPcbTxLineAndPracticalAntennas(fVal, z0, er);
                RecordRfExportData(res.FreqGhz, res.LossDbPerM, "Frequency (GHz)", "Loss (dB/m)", "waveguide/coax");
                RfAdvTopTitle.Text = "PCB MICROSTRIP DISPERSION (1..40 GHz): ATTENUATION α (dB/m)";
                RfAdvTopChart.SetAxisStyle("Freq (GHz)", "Loss (dB/m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqGhz, res.LossDbPerM);
                RfAdvBotTitle.Text = "EFFECTIVE PERMITTIVITY ε_eff(f) UP TO 40 GHz";
                RfAdvBotChart.SetAxisStyle("Freq (GHz)", "ε_eff", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(1, res.FreqGhz, res.EffPermittivity);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null)
                {
                    RfAdvKpiBar.SetCard(2, "TRACE W", res.WidthMm.ToString("F3", CultureInfo.InvariantCulture) + " mm", KpiStatusKind.Neutral);
                    ComplianceBadgeResult sarBadge = PhaseW1OfflineAndBatchEngine.EvaluateComplianceBadge("ICNIRP SAR", res.IcnirpSarWkg, 2.0, 2.4, false, "W/kg");
                    RfAdvKpiBar.SetCard(3, "SAR SAFETY", sarBadge.BadgeText, res.IcnirpSafe ? KpiStatusKind.Pass : KpiStatusKind.Violation);
                }
            }
            else if (mode == 62) // W3 M.Sc.: 6-Stage RF Cascade Studio + Mixer Spur Chart
            {
                double fRfMhz = fVal * 1000.0;
                double fLoMhz = pA > 100.0 ? pA : Math.Max(200.0, fRfMhz - 140.0);
                double gLna = Math.Max(6.0, Math.Min(28.0, pB <= 30.0 ? pB : 18.0));
                MultiStageCascadeSpurResult res = RfPhaseW3Engine.AnalyzeMultiStageRfCascadeAndSpurs(fRfMhz, fLoMhz, gLna);
                RecordRfExportData(res.SpurFreqMhz, res.SpurLevelDbc, "Spur offset (MHz)", "Level (dBc)", "superhet spurs");
                var stIdx = new double[res.StageNames.Length];
                for (int i = 0; i < stIdx.Length; i++) stIdx[i] = i + 1;
                RfAdvTopTitle.Text = "6-STAGE RF CASCADE: ■ Cumulative Gain (dB)  ■ Cumulative NF (dB)  ■ IIP3 (dBm)";
                RfAdvTopChart.SetAxisStyle("Stage Index (BPF->LNA->Mix->IF->VGA->ADC)", "dB / dBm", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, stIdx, res.CumulativeGainDb);
                RfAdvTopChart.SetParametricData(1, stIdx, res.CumulativeNfDb);
                RfAdvTopChart.SetParametricData(2, stIdx, res.CumulativeIip3Dbm);
                RfAdvBotTitle.Text = "MIXER SPURIOUS PRODUCTS |m*f_RF - n*f_LO| (dBc)";
                RfAdvBotChart.SetAxisStyle("Spur Freq (MHz)", "Level (dBc)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetScatterMode(0, true);
                RfAdvBotChart.SetParametricData(0, res.SpurFreqMhz, res.SpurLevelDbc);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null)
                {
                    RfAdvKpiBar.SetCard(2, "CASC NF", res.TotalNfDb.ToString("F2", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Neutral);
                    RfAdvKpiBar.SetCard(3, "SFDR", res.TotalSfdrDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Neutral);
                }
            }
            else if (mode == 63) // W3 Ph.D./Ind: GMP DPD vs MP + SAR Backprojection + STAP + .cf32 + 2-Layer Gerber
            {
                GmpDpdSarStapSdrResult res = RfPhaseW3Engine.RunGmpDpdSarStapAndSdrCf32(fVal, pA);
                RecordRfExportData(res.FreqAxis, res.GmpDpdPsdDb, "Frequency", "DPD output PSD (dB)", "GMP DPD");
                RfAdvTopTitle.Text = "2D SAR BACKPROJECTION REFLECTIVITY IMAGE (24x24 dB)";
                RfAdvTopChart.Visibility = Visibility.Collapsed;
                RfAdvHeatmap.Visibility = Visibility.Visible;
                RfAdvHeatmap.SetAxisTitles("Cross-Range X (m)", "Down-Range Y (m)");
                RfAdvHeatmap.SetColorRange(-35.0, 5.0);
                // SetSignedData takes the first cell center and the sample
                // spacing. SAR's 24 sample centers span -6..+6 inclusive.
                int sarRows = res.SarBackprojDb.GetLength(0);
                int sarCols = res.SarBackprojDb.GetLength(1);
                double sarDx = sarCols > 1 ? 12.0 / (sarCols - 1) : 1.0;
                double sarDy = sarRows > 1 ? 12.0 / (sarRows - 1) : 1.0;
                RfAdvHeatmap.SetSignedData(res.SarBackprojDb, -6.0, sarDx, -6.0, sarDy);
                RfAdvHeatmap.FitToHome();
                RfAdvBotTitle.Text = "PA PSD LINEARIZATION: ■ Raw PA  ■ MP-DPD  ■ Generalized MP (GMP) DPD";
                RfAdvBotChart.SetAxisStyle("Freq Offset (MHz)", "PSD (dBc)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.FreqAxis, res.PaRawPsdDb);
                RfAdvBotChart.SetParametricData(1, res.FreqAxis, res.MpDpdPsdDb);
                RfAdvBotChart.SetParametricData(2, res.FreqAxis, res.GmpDpdPsdDb);
                RfAdvReadoutBox.Text = res.Summary + "\r\n\r\n" + res.TwoLayerGerberTopBottomDrill;
                if (RfAdvKpiBar != null)
                {
                    RfAdvKpiBar.SetCard(2, "GMP ACPR", "+" + res.GmpAcprImproveDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Neutral);
                    RfAdvKpiBar.SetCard(3, "STAP NULL", res.StapNullDepthDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Neutral);
                }
            }
            else if (mode == 64) // X3 IEEE 287: Slotted-Line Standing Wave Lab & Z_L Recovery
            {
                SlottedLineResult res = RfPhaseX3Engine.SimulateSlottedLine(fVal, pA * 3.0, pB - 20.0);
                RecordRfExportData(res.DistanceMm, res.StandingVoltage, "Distance (mm)", "|V| (normalised)", "slotted line");
                RfAdvTopTitle.Text = "IEEE 287 SLOTTED-LINE STANDING WAVE |V(d)|";
                RfAdvTopChart.SetAxisStyle("Probe Position d (mm)", "|V(d)| (norm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.DistanceMm, res.StandingVoltage);
                RfAdvBotTitle.Text = "SMITH CHART IMPEDANCE PROJECTION (|Γ| & d_min)";
                PlotUnitCircle(RfAdvBotChart, 0);
                // RF-67 fix: the phasor was drawn at a hard-coded angle of
                // 0.5 rad (28.6 degrees) whatever the load was, so every run
                // pointed at the same place on the circle while the summary beside
                // it printed a different Z_L. The angle is a real quantity here:
                // at the first voltage minimum, Gamma(d_min) = -|Gamma_L|, and
                // Gamma(d) = Gamma_L*e^(-j*4*pi*d/lambda), so
                //     angle(Gamma_L) = 4*pi*d_min/lambda - pi.
                // That is the same relation the engine uses to recover Z_L, so
                // the phasor now points at the impedance the readout names.
                double lambdaMm = res.DistanceMm.Length > 1
                    ? res.DistanceMm[1] - res.DistanceMm[0] : 1.0;
                double phiRecovered = lambdaMm > 0.0
                    ? 4.0 * Math.PI * (res.FirstMinMm / lambdaMm) - Math.PI
                    : 0.0;
                RfAdvBotChart.SetParametricData(1,
                    new[] { 0.0, res.GammaMag * Math.Cos(phiRecovered) },
                    new[] { 0.0, res.GammaMag * Math.Sin(phiRecovered) });
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null)
                {
                    RfAdvKpiBar.SetCard(2, "VSWR", res.Vswr.ToString("F2", CultureInfo.InvariantCulture) + ":1", res.Vswr < 3.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                    RfAdvKpiBar.SetCard(3, "d_min", res.FirstMinMm.ToString("F2", CultureInfo.InvariantCulture) + " mm", KpiStatusKind.Neutral);
                }
            }
            else if (mode == 65) // X3 IEEE 802.11: TIMS Modular Telecom I/II Workbench (TP1..TP8)
            {
                TimsModularResult res = RfPhaseX3Engine.RunModularTimWorkbench(sub % 4, Math.Min(30.0, pA));
                RecordRfExportData(res.TimeAxis, res.Tp3Modulated, "Time", "Modulated carrier", "TP3 modulation");
                RfAdvTopTitle.Text = "TIMS TP1..TP5 SIGNALS: ■ TP1 NRZ  ■ TP3 RF Modulated  ■ TP5 Matched Rx";
                RfAdvTopChart.SetAxisStyle("Sample Index", "Amplitude (V)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.TimeAxis, res.Tp1BitsNrz);
                RfAdvTopChart.SetParametricData(1, res.TimeAxis, res.Tp3Modulated);
                RfAdvTopChart.SetParametricData(2, res.TimeAxis, res.Tp5MatchedRx);
                RfAdvBotTitle.Text = "TP7 RX CONSTELLATION (I vs Q)";
                RfAdvBotChart.SetAxisStyle("In-Phase I", "Quadrature Q", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetScatterMode(0, true);
                RfAdvBotChart.SetParametricData(0, res.Tp7ConstellationI, res.Tp7ConstellationQ);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null)
                {
                    RfAdvKpiBar.SetCard(2, "TP7 EVM", res.EvmPct.ToString("F1", CultureInfo.InvariantCulture) + "%", res.EvmPct < 15.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                    RfAdvKpiBar.SetCard(3, "BER", res.Ber.ToString("E1", CultureInfo.InvariantCulture), KpiStatusKind.Neutral);
                }
            }
            else if (mode == 66) // X3 IEEE 145: Passive Coupler / Rat-Race / Wilkinson / Hairpin BPF + DXF
            {
                MicrowavePassiveDxfResult res = RfPhaseX3Engine.DesignMicrowavePassiveWithDxf(sub % 4, fVal);
                RecordRfExportData(res.FreqGhz, res.S21Db, "Frequency (GHz)", "|S21| (dB)", "network sweep");
                RfAdvTopTitle.Text = "IEEE 145 PASSIVE MICROWAVE: ■ S11 (dB)  ■ S21 (dB)  ■ S31/Iso (dB)";
                RfAdvTopChart.SetAxisStyle("Freq (GHz)", "S-Param (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqGhz, res.S11Db);
                RfAdvTopChart.SetParametricData(1, res.FreqGhz, res.S21Db);
                RfAdvTopChart.SetParametricData(2, res.FreqGhz, res.S31Db);
                RfAdvBotTitle.Text = "CAD GEOMETRY PREVIEW (λg/4 = " + res.QuarterWaveMm.ToString("F2", CultureInfo.InvariantCulture) + " mm)";
                RfAdvBotChart.SetParametricData(0, new[] { 0.0, res.QuarterWaveMm, res.QuarterWaveMm, 0.0, 0.0 }, new[] { 0.0, 0.0, res.QuarterWaveMm, res.QuarterWaveMm, 0.0 });
                RfAdvReadoutBox.Text = res.Summary + "\r\n\r\n" + res.DxfText;
                if (RfAdvKpiBar != null)
                {
                    RfAdvKpiBar.SetCard(2, "λg/4", res.QuarterWaveMm.ToString("F2", CultureInfo.InvariantCulture) + " mm", KpiStatusKind.Neutral);
                    RfAdvKpiBar.SetCard(3, "CAD DXF", "export ready", KpiStatusKind.Neutral);
                }
            }
            else if (mode == 67) // X3 ITU-R P.530 Fresnel Path Profile + ITU-T G.652 NLSE Fiber
            {
                FiberNlseAndItuPathResult res = RfPhaseX3Engine.RunFiberNlseAndMicrowaveProfile(Math.Max(10.0, pA), fVal, Math.Max(1.0, pB * 0.2));
                RecordRfExportData(res.DistanceKm, res.PathElevationM, "Distance (km)", "Elevation (m)", "path profile");
                RfAdvTopTitle.Text = "ITU-R P.530 LINK PROFILE (k=4/3): ■ Terrain+Earth  ■ LOS  ■ 1st Fresnel Bottom";
                RfAdvTopChart.SetAxisStyle("Path Distance (km)", "Elevation (m)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.DistanceKm, res.PathElevationM);
                RfAdvTopChart.SetParametricData(1, res.DistanceKm, res.LosLineM);
                RfAdvTopChart.SetParametricData(2, res.DistanceKm, res.FresnelBottomM);
                RfAdvBotTitle.Text = "ITU-T G.652 NLSE FIBER SOLITON/DISPERSION: ■ Input  ■ After 50km SMF-28";
                RfAdvBotChart.SetAxisStyle("Time (ps)", "Normalized Power", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.FiberTimePs, res.FiberPulseIn);
                RfAdvBotChart.SetParametricData(1, res.FiberTimePs, res.FiberPulseOutNlse);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null)
                {
                    RfAdvKpiBar.SetCard(2, "F1 CLEAR", res.MinFresnelClearancePct.ToString("F1", CultureInfo.InvariantCulture) + "%", res.MinFresnelClearancePct >= 60.0 ? KpiStatusKind.Pass : KpiStatusKind.Warning);
                    RfAdvKpiBar.SetCard(3, "NLSE Q", res.FiberQFactorDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Neutral);
                }
            }
            else if (mode == 68) // X3 IEEE 686 Micro-Doppler + MTI + OTFS vs OFDM + .s4p Diff Crosstalk
            {
                RadarMicroDopplerOtfsResult res = RfPhaseX3Engine.RunRadarMicroDopplerAndOtfs(Math.Max(600.0, pA * 60.0), fVal);
                RecordRfExportData(res.SnrDb, res.OtfsBer, "SNR (dB)", "OTFS BER", "OTFS link");
                RfAdvTopTitle.Text = "IEEE 686 UAV ROTOR MICRO-DOPPLER SPECTROGRAM";
                RfAdvTopChart.Visibility = Visibility.Collapsed;
                RfAdvHeatmap.Visibility = Visibility.Visible;
                RfAdvHeatmap.SetAxisTitles("Time (ms)", "Doppler Shift (Hz)");
                RfAdvHeatmap.SetColorRange(0.0, 2.0);
                // The matrix is [Doppler row, time column]; pass each axis'
                // first sample center and spacing, not its last sample value.
                double timeStepMs = res.TimeMs.Length > 1 ? res.TimeMs[1] - res.TimeMs[0] : 1.0;
                double dopplerStepHz = res.DopplerHz.Length > 1 ? res.DopplerHz[1] - res.DopplerHz[0] : 1.0;
                RfAdvHeatmap.SetSignedData(res.MicroDopplerSpec,
                    res.TimeMs[0], timeStepMs, res.DopplerHz[0], dopplerStepHz);
                RfAdvHeatmap.FitToHome();
                RfAdvBotTitle.Text = "HIGH-DOPPLER MOBILITY BER: ■ OFDM (ICI Floor)  ■ OTFS (Delay-Doppler)";
                RfAdvBotChart.SetAxisStyle("SNR (dB)", "BER", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.SnrDb, res.OfdmBer);
                RfAdvBotChart.SetParametricData(1, res.SnrDb, res.OtfsBer);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null)
                {
                    RfAdvKpiBar.SetCard(2, "MTI CANCEL", res.MtiImprovementDb.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Neutral);
                    RfAdvKpiBar.SetCard(3, ".s4p NEXT", res.NextDbAt10G.ToString("F1", CultureInfo.InvariantCulture) + " dB", KpiStatusKind.Neutral);
                }
            }
            else if (mode == 69) // X3 CISPR 32 LISN Conducted EMC Pre-Compliance (CM/DM)
            {
                CisprEmcPreComplianceResult res = RfPhaseX3Engine.RunCisprEmcPreCompliance(Math.Max(50.0, pA * 4.0), Math.Max(0.5, pB * 0.1));
                RecordRfExportData(res.FreqMhz, res.TotalEmissionDbUv, "Frequency (MHz)", "Emission (dBuV/m)", "CISPR emission");
                RfAdvTopTitle.Text = "CISPR 32 LISN (50µH/50Ω): ■ Total QP  ■ Class B Limit  ■ CM  ■ DM";
                RfAdvTopChart.SetAxisStyle("Freq (MHz)", "Level (dBµV)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.FreqMhz, res.TotalEmissionDbUv);
                RfAdvTopChart.SetParametricData(1, res.FreqMhz, res.CisprClassBLimitDbUv);
                RfAdvTopChart.SetParametricData(2, res.FreqMhz, res.CmNoiseDbUv);
                RfAdvBotTitle.Text = "DIFFERENTIAL-MODE (DM) vs COMMON-MODE (CM) DECOMPOSITION";
                RfAdvBotChart.SetAxisStyle("Freq (MHz)", "dBµV", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetParametricData(0, res.FreqMhz, res.DmNoiseDbUv);
                RfAdvBotChart.SetParametricData(1, res.FreqMhz, res.CmNoiseDbUv);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null)
                {
                    RfAdvKpiBar.SetCard(2, "MARGIN", res.WorstMarginDb.ToString("+0.0;-0.0", CultureInfo.InvariantCulture) + " dB", res.PassesClassB ? KpiStatusKind.Pass : KpiStatusKind.Violation);
                    RfAdvKpiBar.SetCard(3, "CISPR 32", res.PassesClassB ? "PASS" : "FAIL", res.PassesClassB ? KpiStatusKind.Pass : KpiStatusKind.Violation);
                }
            }
            else if (mode == 70) // X3 RF Analog Twin: Varactor VCO, Foster-Seeley FM, Mixer Spurs & Coupler Directivity
            {
                RfAnalogTwinX3Result res = RfPhaseX3Engine.RunRfAnalogTwinX3(900.0, 970.0, Math.Max(12.0, pB));
                RecordRfExportData(res.VtuneVolts, res.VcoFreqGhz, "V_tune (V)", "VCO frequency (GHz)", "VCO tuning");
                RfAdvTopTitle.Text = "VARACTOR VCO C(V) TUNING & FOSTER-SEELEY FM S-CURVE";
                RfAdvTopChart.SetAxisStyle("V_tune (V)", "f_VCO (GHz) / S-Curve", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvTopChart.SetParametricData(0, res.VtuneVolts, res.VcoFreqGhz);
                RfAdvTopChart.SetParametricData(1, res.VtuneVolts, res.FosterSeeleySCurve);
                RfAdvBotTitle.Text = "MIXER SPURIOUS PRODUCTS m·f_LO ± n·f_RF (dBm)";
                RfAdvBotChart.SetAxisStyle("Spur Freq (MHz)", "Power (dBm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                RfAdvBotChart.SetScatterMode(0, true);
                RfAdvBotChart.SetParametricData(0, res.SpurFreqMhz, res.SpurLevelDbm);
                RfAdvReadoutBox.Text = res.Summary;
                if (RfAdvKpiBar != null)
                {
                    RfAdvKpiBar.SetCard(2, "TRUE SWR", res.TrueSwr.ToString("F2", CultureInfo.InvariantCulture), KpiStatusKind.Neutral);
                    RfAdvKpiBar.SetCard(3, "APP SWR", res.ApparentSwrWithFiniteDirectivity.ToString("F2", CultureInfo.InvariantCulture), KpiStatusKind.Warning);
                }
            }
            else // mode == 71: X1+X3 True 3D Antenna Radiation Sphere (Software Z-Buffer)
            {
                double az = pA;
                double el = pB - 20.0;
                RfAdvTopTitle.Text = "3D SOFTWARE Z-BUFFER ANTENNA RADIATION SPHERE (DRAG TO ORBIT 360°)";
                RfAdvTopChart.Visibility = Visibility.Collapsed;
                if (RfAdv3dScene != null)
                {
                    RfAdv3dScene.Visibility = Visibility.Visible;
                    RfAdv3dScene.SetRfRadiationSphere(az, el, 8, string.Format(CultureInfo.InvariantCulture,
                        "IEEE 145 3D Array Radiation Sphere | Steer Az={0:F1}°, El={1:F1}° | N=8", az, el));
                }
                RfAdvBotTitle.Text = "AZIMUTH ELEVATION CUT SUMMARY";
                RfAdvBotChart.SetParametricData(0, new[] { -90.0, az, 90.0 }, new[] { -20.0, 0.0, -20.0 });
                RfAdvReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                    "True 3D Software Z-Buffer Antenna Pattern: Azimuth={0:F1}°, Elevation={1:F1}° (Offline WriteableBitmap 3D Renderer)",
                    az, el);
            }

            PhaseV1OfflineAndSpiceEngine.SaveUnifiedAutosave(new LabWorkspaceSnapshot
            {
                ProjectName = "OcsFFT_Unified_Session",
                Domain = "DSP+RF+Robotics",
                RfCenterGhz = fVal,
                ActiveStandardRef = "IEEE Std 287 / IEEE 145 / IEEE 802.11"
            });

            RfAdvTopChart.ZoomExtents();
            RfAdvBotChart.ZoomExtents();
        }

        private static void PlotUnitCircle(NativeLinePlot plot, int slot)
        {
            const int n = 97;
            var x = new double[n];
            var y = new double[n];
            for (int i = 0; i < n; i++)
            {
                double a = 2.0 * Math.PI * i / (n - 1);
                x[i] = Math.Cos(a);
                y[i] = Math.Sin(a);
            }
            plot.SetParametricData(slot, x, y);
        }

        private static double RfAdvParseDouble(string text, double fallback)
        {
            double v;
            return double.TryParse((text ?? "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsNaN(v) && !double.IsInfinity(v)
                ? v : fallback;
        }

        private static double RfAdvClampDouble(double v, double lo, double hi)
        {
            return v < lo ? lo : (v > hi ? hi : v);
        }

        // =====================================================================
        // PHASE Y2: IN-TAB IEEE/ITU SUB-LAB HANDLERS FOR INDEPENDENT RF TABS 1..7
        // =====================================================================
        private bool _tab1SmithHooked;

        private void EnsureTab1SmithHooked()
        {
            if (_tab1SmithHooked || Tab1InteractiveSmith == null) return;
            _tab1SmithHooked = true;
            Tab1InteractiveSmith.ShowAdmittanceCircles = true;
            Tab1InteractiveSmith.ImpedanceChanged += delegate
            {
                if (!IsLoaded) return;
                Complex g = Tab1InteractiveSmith.Gamma;
                double z0 = RfAdvParseDouble(TxZ0Box != null ? TxZ0Box.Text : "50", 50.0);
                Complex den = Complex.One - g;
                if (den.Magnitude > 1e-6)
                {
                    Complex z = z0 * (Complex.One + g) / den;
                    if (TxRlBox != null) TxRlBox.Text = z.Real.ToString("F2", CultureInfo.InvariantCulture);
                    if (TxXlBox != null) TxXlBox.Text = z.Imaginary.ToString("F2", CultureInfo.InvariantCulture);
                }
                OnRunRfTab1Y2Std(null, null);
            };
        }

        private void OnToggleTab1DragSmith(object sender, RoutedEventArgs e)
        {
            EnsureTab1SmithHooked();
            bool drag = Tab1DragSmithToggle != null && Tab1DragSmithToggle.IsChecked == true;
            if (Tab1InteractiveSmith != null) Tab1InteractiveSmith.Visibility = drag ? Visibility.Visible : Visibility.Collapsed;
            if (TxSmithCanvas != null) TxSmithCanvas.Visibility = drag ? Visibility.Collapsed : Visibility.Visible;
            if (TxSmith3DPlot != null && drag) TxSmith3DPlot.Visibility = Visibility.Collapsed;
            if (drag) OnRunRfTab1Y2Std(null, null);
        }

        private void OnTab1SlottedProbeChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (IsLoaded) OnRunRfTab1Y2Std(null, null);
        }

        private void OnRunRfTab1Y2Std(object sender, RoutedEventArgs e)
        {
            EnsureTab1SmithHooked();
            double z0 = RfAdvParseDouble(TxZ0Box != null ? TxZ0Box.Text : "50", 50.0);
            double rl = RfAdvParseDouble(TxRlBox != null ? TxRlBox.Text : "75", 75.0);
            double xl = RfAdvParseDouble(TxXlBox != null ? TxXlBox.Text : "35", 35.0);
            double fMhz = RfAdvParseDouble(TxFreqMhzBox != null ? TxFreqMhzBox.Text : "433.92", 433.92);
            double probeLam = Tab1SlottedProbeSlider != null ? Tab1SlottedProbeSlider.Value : 0.18;
            // RF-27 fix: the slotted line is drawn for the tab's OWN line. The
            // engine used to hard-code 50 ohm, so the standing wave described a
            // different experiment from the marker beside it.
            SlottedLineResult sl = RfPhaseX3Engine.SimulateSlottedLine(
                Math.Max(0.05, fMhz * 1e-3), rl, xl, Math.Max(1.0, z0));
            if (TxSwrChart != null)
            {
                TxSwrChart.ClearAll();
                TxSwrChart.SetParametricData(0, sl.DistanceMm, sl.StandingVoltage);
                TxSwrChart.ZoomExtents();
            }
            if (Tab1InteractiveSmith != null)
            {
                Tab1InteractiveSmith.Z0Ohms = z0;
                Complex zl = new Complex(rl, xl);
                Complex gamma = (zl - z0) / (zl + z0);
                if (gamma.Magnitude > 0.995) gamma = gamma / (gamma.Magnitude / 0.995);
                Tab1InteractiveSmith.SetImpedancePoint(gamma);
            }
            // RF-28 fix: |V(d)| = |1 + Gamma_L * e^(-j4 pi d/lambda)|. The old
            // form reduced that to sqrt(1 + |G|^2 + 2|G|cos(4 pi d/lambda)) --
            // i.e. it used the load's MAGNITUDE and threw its PHASE away, so a
            // 75+35j load and a 75-35j load produced the same probe trace. The
            // phase is what places the minima, which is the whole point of a
            // slotted line.
            Complex gammaLoad = (new Complex(rl, xl) - z0) / (new Complex(rl, xl) + z0);
            if (gammaLoad.Magnitude > 0.999) gammaLoad = gammaLoad * (0.999 / gammaLoad.Magnitude);
            Complex probePhasor = Complex.One + gammaLoad
                * Complex.FromPolarCoordinates(1.0, -4.0 * Math.PI * probeLam);
            double vProbe = probePhasor.Magnitude;
            if (TxReadoutBox != null)
                TxReadoutBox.Text = sl.Summary + string.Format(CultureInfo.InvariantCulture,
                    "\r\nProbe @ {0:F2}λ => |V_probe|={1:F3} V(norm) (∠Γ_L={2:F1}° carried)",
                    probeLam, vProbe, gammaLoad.Phase * 180.0 / Math.PI);
            PhaseX1OfflineVaultAndNotebookEngine.RecordRun("RF-Tab1", "SlottedLine+Smith", "IEEE 287", sl.Vswr, vProbe, sl.Summary);
        }

        private void OnRunRfTab2Y2Std(object sender, RoutedEventArgs e)
        {
            double z0 = RfAdvParseDouble(MatchZ0Box != null ? MatchZ0Box.Text : "50", 50.0);
            double rl = RfAdvParseDouble(MatchRlBox != null ? MatchRlBox.Text : "18", 18.0);
            double xl = RfAdvParseDouble(MatchXlBox != null ? MatchXlBox.Text : "-24", -24.0);
            double fGhz = RfAdvParseDouble(MatchFreqMhzBox != null ? MatchFreqMhzBox.Text : "915", 915.0) * 1e-3;
            double w0 = 2.0 * System.Math.PI * fGhz * 1e9;
            string cancel = System.Math.Abs(xl) < 1e-9 ? "" : (xl < 0 ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "Series L = {0:F2} nH cancels X_L, then ", -xl / w0 * 1e9) : string.Format(System.Globalization.CultureInfo.InvariantCulture, "Series C = {0:F2} pF cancels X_L, then ", 1e12 / (w0 * xl)));
            // RF-54 fix: the transformer is designed for a REAL load, but the
            // tab shows an X_L box and the handler never read it -- so a
            // 18 - j24 ohm load was designed as 18 + j0 and the panel reported a
            // match for an impedance it never matched. The reactive part is
            // removed first, which is what any real matching network does, and
            // the readout states the size of the part being cancelled instead of
            // letting the reader believe the bare transformer absorbed it.
            MultiSectionFiniteQMatchResult res = RfPhaseY2SubLabsEngine.ComputeMultiSectionMatchWithFiniteQY2(
                z0, rl, Math.Max(0.1, fGhz), 45.0);
            string reactiveNote = System.Math.Abs(xl) < 1e-9
                ? " | load is purely resistive, nothing to cancel"
                : string.Format(CultureInfo.InvariantCulture,
                    " | NOTE: transformer sees R_L={0:F1}Ω only; the {1:+0.0;-0.0}j Ω reactance "
                    + "must be cancelled first (series {2} of {3}) -- it is NOT matched by the taper",
                    rl, xl, xl < 0 ? "L" : "C",
                    xl < 0
                        ? (-xl / (2.0 * Math.PI * Math.Max(0.1, fGhz) * 1e9) * 1e9).ToString("F2", CultureInfo.InvariantCulture) + " nH"
                        : (1e12 / (2.0 * Math.PI * Math.Max(0.1, fGhz) * 1e9 * xl)).ToString("F2", CultureInfo.InvariantCulture) + " pF");
            if (MatchSweepChart != null)
            {
                MatchSweepChart.ClearAll();
                MatchSweepChart.SetParametricData(0, res.FreqGhz, res.IdealS11Db);
                MatchSweepChart.SetParametricData(1, res.FreqGhz, res.FiniteQS11Db);
                MatchSweepChart.SetParametricData(2, res.FreqGhz, res.InsertionLossDb);
                MatchSweepChart.ZoomExtents();
            }
            if (MatchReadoutBox != null)
                MatchReadoutBox.Text = cancel + res.Summary + reactiveNote;
        }

        private void OnRunRfTab3Y2Std(object sender, RoutedEventArgs e)
        {
            LnaStabilityAndTdrBounceResult res = RfPhaseY2SubLabsEngine.AnalyzeLnaStabilityCirclesAndTdrBounceY2(3.2, 75.0);
            if (RfSparamChart != null)
            {
                RfSparamChart.ClearAll();
                RfSparamChart.SetParametricData(0, res.TdrTimeNs, res.TdrStepVolts);
                RfSparamChart.ZoomExtents();
            }
            if (RfSparamReadoutBox != null)
                RfSparamReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab4Y2Std(object sender, RoutedEventArgs e)
        {
            double fGhz = RfAdvParseDouble(LinkFreqGhzBox != null ? LinkFreqGhzBox.Text : "12.0", 12.0);
            // RF-51 fix: the box is a RAIN RATE in mm/h, and is passed through as
            // one. It used to be labelled "Rain Margin" (dB) and multiplied by 6
            // on the way in, so a 3 dB margin became 18 mm/h of rain -- two
            // incompatible quantities sharing one box. The default (3.0) matches
            // the box's own default; the label in the XAML now says mm/h.
            // The engine clamps to 1..100 mm/h itself.
            double rainRateMmH = RfAdvParseDouble(LinkRainDbBox != null ? LinkRainDbBox.Text : "3.0", 3.0);
            SatelliteAndBiasLnaResult res = RfPhaseY2SubLabsEngine.ComputeSatelliteRainAndBiasLnaY2(
                Math.Max(1.0, fGhz), Math.Max(1.0, rainRateMmH));
            if (LinkDistChart != null)
            {
                LinkDistChart.ClearAll();
                LinkDistChart.SetParametricData(0, res.ElevationDeg, res.RainAttenDb);
                LinkDistChart.SetParametricData(1, res.ElevationDeg, res.LinkMarginDb);
                LinkDistChart.ZoomExtents();
            }
            if (LinkReadoutBox != null)
                LinkReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab5Y2Std(object sender, RoutedEventArgs e)
        {
            double gainImb = RfAdvParseDouble(RfModGainImbBox != null ? RfModGainImbBox.Text : "0.4", 0.4);
            double phaseImb = RfAdvParseDouble(RfModPhaseImbBox != null ? RfModPhaseImbBox.Text : "2.5", 2.5);
            LineCodeAndAnalogDemodResult res = RfPhaseY2SubLabsEngine.RunLineCodesAndAnalogDemodY2(gainImb, phaseImb);
            if (RfModSpecChart != null)
            {
                RfModSpecChart.ClearAll();
                RfModSpecChart.SetParametricData(0, res.NormFreq, res.NrzPsd);
                RfModSpecChart.SetParametricData(1, res.NormFreq, res.ManchesterPsd);
                RfModSpecChart.SetParametricData(2, res.NormFreq, res.AmiPsd);
                RfModSpecChart.ZoomExtents();
            }
            if (RfModReadoutBox != null)
                RfModReadoutBox.Text = res.Summary;
        }

        private void OnToggleTab6Sphere3D(object sender, RoutedEventArgs e)
        {
            bool show3d = Tab6Sphere3DToggle != null && Tab6Sphere3DToggle.IsChecked == true;
            if (Tab6Arr3dScene != null) Tab6Arr3dScene.Visibility = show3d ? Visibility.Visible : Visibility.Collapsed;
            if (ArrPolarCanvas != null) ArrPolarCanvas.Visibility = show3d ? Visibility.Collapsed : Visibility.Visible;
            if (ArrPolar3DPlot != null && show3d) ArrPolar3DPlot.Visibility = Visibility.Collapsed;
            if (show3d) OnRunRfTab6Y2Std(null, null);
        }

        private void OnRunRfTab6Y2Std(object sender, RoutedEventArgs e)
        {
            double steer = RfAdvParseDouble(ArrSteerBox != null ? ArrSteerBox.Text : "25", 25.0);
            int nElem = (int)RfAdvClampDouble(RfAdvParseDouble(ArrNBox != null ? ArrNBox.Text : "16", 16.0), 4, 64);
            BeamSquintAndCouplingResult res = RfPhaseY2SubLabsEngine.AnalyzeBeamSquintAndMutualCouplingY2(10.0, steer);
            if (ArrPatChart != null)
            {
                ArrPatChart.ClearAll();
                ArrPatChart.SetParametricData(0, res.AngleDeg, res.PatternUncoupledDb);
                ArrPatChart.SetParametricData(1, res.AngleDeg, res.PatternCoupledDb);
                ArrPatChart.ZoomExtents();
            }
            if (MimoCapChart != null)
            {
                MimoCapChart.ClearAll();
                MimoCapChart.SetParametricData(0, res.FreqGhz, res.PhaseShifterSquintDeg);
                MimoCapChart.SetParametricData(1, res.FreqGhz, res.TtdTrueSteerDeg);
                MimoCapChart.ZoomExtents();
            }
            if (Tab6Arr3dScene != null && Tab6Sphere3DToggle != null && Tab6Sphere3DToggle.IsChecked == true)
            {
                Tab6Arr3dScene.SetRfRadiationSphere(steer, 0.0, Math.Min(16, nElem), "IEEE 145 ULA N=" + nElem + " Steer=" + steer.ToString("F1", CultureInfo.InvariantCulture) + "°");
            }
            if (ArrReadoutBox != null)
                ArrReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab7Y2Std(object sender, RoutedEventArgs e)
        {
            double bwMhz = RfAdvParseDouble(PhdRadarBwBox != null ? PhdRadarBwBox.Text : "25.0", 25.0);
            double snrDb = RfAdvParseDouble(PhdSnrBox != null ? PhdSnrBox.Text : "15.0", 15.0);
            IsacAndOsCfarResult res = RfPhaseY2SubLabsEngine.AnalyzeIsacWaveguideFieldsAndEmcY2(bwMhz, snrDb);
            if (PhdTopChart != null)
            {
                PhdTopChart.ClearAll();
                if (PhdHeatmapChart != null) PhdHeatmapChart.Visibility = Visibility.Collapsed;
                if (PhdRadar3DPlot != null) PhdRadar3DPlot.Visibility = Visibility.Collapsed;
                PhdTopChart.Visibility = Visibility.Visible;
                PhdTopChart.SetParametricData(0, res.RangeCell, res.EchoPowerDb);
                PhdTopChart.SetParametricData(1, res.RangeCell, res.CaCfarThreshDb);
                PhdTopChart.SetParametricData(2, res.RangeCell, res.OsCfarThreshDb);
                PhdTopChart.ZoomExtents();
            }
            if (PhdReadoutBox != null)
                PhdReadoutBox.Text = res.Summary;
        }

        // =====================================================================
        // PHASE Z2: DEEP 2-LAYER RESEARCH CLOSURE HANDLERS (RF TABS 1..7)
        // =====================================================================
        private void OnRunRfTab1Z2Research(object sender, RoutedEventArgs e)
        {
            double z0 = RfAdvParseDouble(TxZ0Box != null ? TxZ0Box.Text : "50", 50.0);
            double rl = RfAdvParseDouble(TxRlBox != null ? TxRlBox.Text : "75", 75.0);
            double xl = RfAdvParseDouble(TxXlBox != null ? TxXlBox.Text : "35", 35.0);
            double fGhz = Math.Max(0.2, RfAdvParseDouble(TxFreqMhzBox != null ? TxFreqMhzBox.Text : "2400", 2400.0) * 1e-3);
            DoubleStubBodeFanoAndSmdResult res = RfPhaseZ2ResearchEngine.RunDoubleStubBodeFanoAndSmdZ2(z0, rl, xl, fGhz, fGhz * 1.35, "RO4003C");
            if (TxSwrChart != null)
            {
                TxSwrChart.ClearAll();
                TxSwrChart.SetParametricData(0, res.FreqGhz, res.IdealStubS11Db);
                TxSwrChart.SetParametricData(1, res.FreqGhz, res.RealSmdSrfS11Db);
                TxSwrChart.ZoomExtents();
            }
            if (TxReadoutBox != null) TxReadoutBox.Text = res.Summary;
            PhaseX1OfflineVaultAndNotebookEngine.RecordRun("RF-Tab1-Z2", "DoubleStub+BodeFano+SMD", "IEEE 287", res.BodeFanoMaxBwGhz, res.StudentSlottedErrorPct, res.Summary);
        }

        private void OnRunRfTab2Z2Research(object sender, RoutedEventArgs e)
        {
            double z0 = RfAdvParseDouble(MatchZ0Box != null ? MatchZ0Box.Text : "50", 50.0);
            double rl = RfAdvParseDouble(MatchRlBox != null ? MatchRlBox.Text : "18", 18.0);
            double xl = RfAdvParseDouble(MatchXlBox != null ? MatchXlBox.Text : "-24", -24.0);
            double fGhz = Math.Max(0.2, RfAdvParseDouble(MatchFreqMhzBox != null ? MatchFreqMhzBox.Text : "915", 915.0) * 1e-3);
            DoubleStubBodeFanoAndSmdResult res = RfPhaseZ2ResearchEngine.RunDoubleStubBodeFanoAndSmdZ2(z0, rl, xl, fGhz, fGhz * 1.4, "RT/duroid 5880");
            if (MatchSweepChart != null)
            {
                MatchSweepChart.ClearAll();
                MatchSweepChart.SetParametricData(0, res.FreqGhz, res.IdealStubS11Db);
                MatchSweepChart.SetParametricData(1, res.FreqGhz, res.RealSmdSrfS11Db);
                MatchSweepChart.ZoomExtents();
            }
            if (MatchReadoutBox != null) MatchReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab3Z2Research(object sender, RoutedEventArgs e)
        {
            LnaNoiseGainVna12AndDohertyResult res = RfPhaseZ2ResearchEngine.RunLnaVna12AndDohertyZ2(0.8, 12.0, 4.5);
            if (RfSparamChart != null)
            {
                RfSparamChart.ClearAll();
                RfSparamChart.SetParametricData(0, res.OutputPowerBackoffDb, res.DohertyEfficiencyPct);
                RfSparamChart.SetParametricData(1, res.OutputPowerBackoffDb, res.ClassABEfficiencyPct);
                RfSparamChart.ZoomExtents();
            }
            if (RfSparamReadoutBox != null) RfSparamReadoutBox.Text = res.Summary + "\r\n\r\n" + res.OfflineS2pSnippet;
        }

        private void OnRunRfTab4Z2Research(object sender, RoutedEventArgs e)
        {
            double fGhz = Math.Max(0.8, RfAdvParseDouble(LinkFreqGhzBox != null ? LinkFreqGhzBox.Text : "2.45", 2.45));
            PropagationLeoFecAndSuperhetResult res = RfPhaseZ2ResearchEngine.RunPropagationLeoFecAndSuperhetZ2(fGhz, 550.0);
            if (LinkDistChart != null)
            {
                LinkDistChart.ClearAll();
                LinkDistChart.SetParametricData(0, res.DistanceKmOrSnr, res.Cost231LossDb);
                LinkDistChart.SetParametricData(1, res.DistanceKmOrSnr, res.Tr38901UmiLossDb);
                LinkDistChart.ZoomExtents();
            }
            if (LinkIm3Chart != null)
            {
                LinkIm3Chart.ClearAll();
                LinkIm3Chart.SetParametricData(0, res.DistanceKmOrSnr, res.LeoDopplerKhz);
                LinkIm3Chart.ZoomExtents();
            }
            if (LinkReadoutBox != null) LinkReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab5Z2Research(object sender, RoutedEventArgs e)
        {
            PropagationLeoFecAndSuperhetResult res = RfPhaseZ2ResearchEngine.RunPropagationLeoFecAndSuperhetZ2(2.4, 550.0);
            if (RfModSpecChart != null)
            {
                var snrAxis = new double[res.ViterbiBer.Length];
                var vitDb = new double[res.ViterbiBer.Length];
                var ldpcDb = new double[res.Ldpc5gBer.Length];
                var polDb = new double[res.PolarBer.Length];
                for (int i = 0; i < snrAxis.Length; i++)
                {
                    snrAxis[i] = 12.0 * i / (double)(snrAxis.Length - 1);
                    vitDb[i] = Math.Log10(res.ViterbiBer[i]);
                    ldpcDb[i] = Math.Log10(res.Ldpc5gBer[i]);
                    polDb[i] = Math.Log10(res.PolarBer[i]);
                }
                RfModSpecChart.ClearAll();
                RfModSpecChart.SetParametricData(0, snrAxis, vitDb);
                RfModSpecChart.SetParametricData(1, snrAxis, ldpcDb);
                RfModSpecChart.SetParametricData(2, snrAxis, polDb);
                RfModSpecChart.ZoomExtents();
            }
            if (RfModReadoutBox != null) RfModReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab6Z2Research(object sender, RoutedEventArgs e)
        {
            int antKind = Tab6AntennaTypeCombo != null ? Tab6AntennaTypeCombo.SelectedIndex : 0;
            AntennaRadomeMimoAndFfeResult res = RfPhaseZ2ResearchEngine.RunAntennaRadomeMimoAndFfeZ2(antKind, 10.0, 3.5);
            if (ArrPatChart != null)
            {
                ArrPatChart.ClearAll();
                ArrPatChart.SetParametricData(0, res.ThetaDeg, res.PatternEPlaneDb);
                ArrPatChart.SetParametricData(1, res.ThetaDeg, res.PatternHPlaneDb);
                ArrPatChart.SetParametricData(2, res.ThetaDeg, res.FresnelRadomeTransDb);
                ArrPatChart.ZoomExtents();
            }
            if (MimoCapChart != null)
            {
                var snr = new double[res.MassiveMimoDigitalSpecEff.Length];
                for (int i = 0; i < snr.Length; i++) snr[i] = 25.0 * i / (double)(snr.Length - 1);
                MimoCapChart.ClearAll();
                MimoCapChart.SetParametricData(0, snr, res.MassiveMimoDigitalSpecEff);
                MimoCapChart.SetParametricData(1, snr, res.MassiveMimoHybridSpecEff);
                MimoCapChart.ZoomExtents();
            }
            if (ArrReadoutBox != null) ArrReadoutBox.Text = res.Summary + "\r\n\r\n" + res.FfePatternExport;
        }

        private void OnRunRfTab7Z2Research(object sender, RoutedEventArgs e)
        {
            double bwMhz = RfAdvParseDouble(PhdRadarBwBox != null ? PhdRadarBwBox.Text : "150.0", 150.0);
            SarRcmcTrackEwAndRadiatedEmcResult res = RfPhaseZ2ResearchEngine.RunSarTrackEwAndRadiatedEmcZ2(Math.Max(50.0, bwMhz), -8.0);
            if (PhdTopChart != null)
            {
                PhdTopChart.ClearAll();
                if (PhdHeatmapChart != null) PhdHeatmapChart.Visibility = Visibility.Collapsed;
                if (PhdRadar3DPlot != null) PhdRadar3DPlot.Visibility = Visibility.Collapsed;
                PhdTopChart.Visibility = Visibility.Visible;
                PhdTopChart.SetParametricData(0, res.RangeAxisM, res.SarRangeProfileDb);
                PhdTopChart.ZoomExtents();
            }
            if (PhdBotChart != null)
            {
                PhdBotChart.ClearAll();
                PhdBotChart.SetParametricData(0, res.EmcFreqMhz, res.RadiatedEmc3mDbUvM);
                PhdBotChart.SetParametricData(1, res.EmcFreqMhz, res.Cispr32ClassBLimitDbUvM);
                PhdBotChart.ZoomExtents();
            }
            if (PhdReadoutBox != null) PhdReadoutBox.Text = res.Summary;
        }

        // =====================================================================
        // PHASE AA2: FRONTIER RF GRAPHICS (SMITH, EYE HEATMAP, 3D ANT, PPI)
        // =====================================================================
        private bool _tab2SmithHooked;
        private bool _tab3SmithHooked;

        private void OnRunRfTab1Aa2Frontier(object sender, RoutedEventArgs e)
        {
            double z0 = RfAdvParseDouble(TxZ0Box != null ? TxZ0Box.Text : "50", 50.0);
            double rl = RfAdvParseDouble(TxRlBox != null ? TxRlBox.Text : "75", 75.0);
            double xl = RfAdvParseDouble(TxXlBox != null ? TxXlBox.Text : "35", 35.0);
            KlopfensteinAndSlottedGradeResult res = RfPhaseAA2FrontierEngine.RunKlopfensteinAndSlottedChallengeAa2(z0, Math.Max(15.0, rl), 0.08, rl, xl);
            if (TxSwrChart != null)
            {
                TxSwrChart.ClearAll();
                TxSwrChart.SetParametricData(0, res.NormFreqBetaL, res.KlopfensteinGammaDb);
                TxSwrChart.SetParametricData(1, res.NormFreqBetaL, res.ExponentialGammaDb);
                TxSwrChart.ZoomExtents();
            }
            if (TxReadoutBox != null) TxReadoutBox.Text = res.Summary;
        }

        private void OnToggleTab2DragSmith(object sender, RoutedEventArgs e)
        {
            if (!_tab2SmithHooked && Tab2InteractiveSmith != null)
            {
                _tab2SmithHooked = true;
                Tab2InteractiveSmith.ShowAdmittanceCircles = true;
                Tab2InteractiveSmith.ImpedanceChanged += delegate
                {
                    if (!IsLoaded) return;
                    Complex g = Tab2InteractiveSmith.Gamma;
                    // RF-25 fix: the drag used a literal 50 ohm and wrote the
                    // result into the boxes the AA2 analysis then reads back
                    // with the tab's own Z0 -- so on a 75-ohm tab every drag
                    // typed an impedance that belonged to another line.
                    double dragZ0 = RfAdvParseDouble(MatchZ0Box != null ? MatchZ0Box.Text : "50", 50.0);
                    if (!(dragZ0 > 1.0)) dragZ0 = 50.0;
                    Complex z = dragZ0 * (Complex.One + g) / (Complex.One - g);
                    if (MatchRlBox != null) MatchRlBox.Text = z.Real.ToString("F2", CultureInfo.InvariantCulture);
                    if (MatchXlBox != null) MatchXlBox.Text = z.Imaginary.ToString("F2", CultureInfo.InvariantCulture);
                    OnRunRfTab2Aa2Frontier(null, null);
                };
            }
            bool drag = Tab2DragSmithToggle != null && Tab2DragSmithToggle.IsChecked == true;
            if (Tab2InteractiveSmith != null) Tab2InteractiveSmith.Visibility = drag ? Visibility.Visible : Visibility.Collapsed;
            if (MatchSmithCanvas != null) MatchSmithCanvas.Visibility = drag ? Visibility.Collapsed : Visibility.Visible;
            if (MatchSmith3DPlot != null && drag) MatchSmith3DPlot.Visibility = Visibility.Collapsed;
        }

        private void OnRunRfTab2Aa2Frontier(object sender, RoutedEventArgs e)
        {
            double z0 = RfAdvParseDouble(MatchZ0Box != null ? MatchZ0Box.Text : "50", 50.0);
            double rl = RfAdvParseDouble(MatchRlBox != null ? MatchRlBox.Text : "18", 18.0);
            double xl = RfAdvParseDouble(MatchXlBox != null ? MatchXlBox.Text : "-24", -24.0);
            double fGhz = RfAdvParseDouble(MatchFreqMhzBox != null ? MatchFreqMhzBox.Text : "915", 915.0) * 1e-3;
            double w0 = 2.0 * System.Math.PI * fGhz * 1e9;
            string cancelAa = System.Math.Abs(xl) < 1e-9 ? "" : (xl < 0 ? string.Format(System.Globalization.CultureInfo.InvariantCulture, "Series L = {0:F2} nH cancels X_L, then ", -xl / w0 * 1e9) : string.Format(System.Globalization.CultureInfo.InvariantCulture, "Series C = {0:F2} pF cancels X_L, then ", 1e12 / (w0 * xl)));
            KlopfensteinAndSlottedGradeResult res = RfPhaseAA2FrontierEngine.RunKlopfensteinAndSlottedChallengeAa2(z0, Math.Max(10.0, rl), 0.08, rl, xl);
            if (MatchSweepChart != null)
            {
                MatchSweepChart.ClearAll();
                MatchSweepChart.SetParametricData(0, res.NormFreqBetaL, res.KlopfensteinGammaDb);
                MatchSweepChart.SetParametricData(1, res.NormFreqBetaL, res.ExponentialGammaDb);
                MatchSweepChart.ZoomExtents();
            }
            if (MatchReadoutBox != null) MatchReadoutBox.Text = cancelAa + res.Summary;
        }

        private void OnToggleTab3DragSmith(object sender, RoutedEventArgs e)
        {
            if (!_tab3SmithHooked && Tab3InteractiveSmith != null)
            {
                _tab3SmithHooked = true;
                Tab3InteractiveSmith.ShowAdmittanceCircles = true;
                // RF-26 fix: the drag raised an event that re-ran a function of
                // two CONSTANTS, so every drag redrew the same result and the
                // dragged Gamma was read by nothing. The handler now evaluates
                // the dragged source reflection against the Tab 3 device and
                // reports the gain it actually gets.
                Tab3InteractiveSmith.ImpedanceChanged += delegate
                {
                    if (IsLoaded) OnRunRfTab3Aa2Frontier(null, null);
                };
            }
            bool drag = Tab3DragSmithToggle != null && Tab3DragSmithToggle.IsChecked == true;
            if (Tab3InteractiveSmith != null) Tab3InteractiveSmith.Visibility = drag ? Visibility.Visible : Visibility.Collapsed;
            if (RfSparamSmithCanvas != null) RfSparamSmithCanvas.Visibility = drag ? Visibility.Collapsed : Visibility.Visible;
            if (SparamSmith3DPlot != null && drag) SparamSmith3DPlot.Visibility = Visibility.Collapsed;
            if (drag) OnRunRfTab3Aa2Frontier(null, null);
        }

        private void OnRunRfTab3Aa2Frontier(object sender, RoutedEventArgs e)
        {
            MasonViaLnaAndClassFAa2ResultBridge res = RfPhaseAA2FrontierEngine.RunMasonSfgViaLnaAndClassFAa2(0.45, 4.5);
            // RF-26 fix (continued): the dragged source reflection is evaluated
            // against the Tab 3 device, so the control stops being decoration.
            // The transducer gain of a two-port terminated by a source
            // reflection Gamma_S is
            //     G_T = |S21|^2 (1-|GS|^2) (1-|GL|^2) / |(1-S11 GS)(1-S22 GL)-S12 S21 GS GL|^2
            // evaluated here at the operating point the sub-lab states (4.5 GHz,
            // a matched load), which reduces to
            //     G_T = |S21|^2 (1-|GS|^2) / |1 - S11 GS|^2 .
            string dragNote = "";
            if (Tab3InteractiveSmith != null && Tab3DragSmithToggle != null
                && Tab3DragSmithToggle.IsChecked == true)
            {
                Complex gs = Tab3InteractiveSmith.Gamma;
                // The device's own operating point at 4.5 GHz comes from the
                // sub-lab's summary; if it cannot be read the note says so
                // instead of inventing a gain.
                double gAtDrag = RfPhaseAA2FrontierEngine.Tab3TransducerGainDbAt(gs, 4.5);
                dragNote = "\r\nDragged Γ_S = " + gs.Real.ToString("F3", CultureInfo.InvariantCulture)
                    + (gs.Imaginary >= 0 ? " + j" : " - j")
                    + Math.Abs(gs.Imaginary).ToString("F3", CultureInfo.InvariantCulture)
                    + "  (|Γ_S|=" + gs.Magnitude.ToString("F3", CultureInfo.InvariantCulture) + ")"
                    + (double.IsNaN(gAtDrag)
                        ? " -> gain undefined here (the denominator collapses)"
                        : " -> G_T = " + gAtDrag.ToString("F2", CultureInfo.InvariantCulture) + " dB at 4.5 GHz")
                    + "  // reference point Γ_S=0.35∠45°: "
                    + RfPhaseAA2FrontierEngine.Tab3TransducerGainDbAt(
                        Complex.FromPolarCoordinates(0.35, 0.78), 4.5).ToString("F2", CultureInfo.InvariantCulture) + " dB";
            }
            if (RfSparamChart != null)
            {
                RfSparamChart.ClearAll();
                RfSparamChart.SetParametricData(0, res.FreqGhz, res.RollettKWithVia);
                RfSparamChart.SetParametricData(1, res.FreqGhz, res.RollettKZeroVia);
                RfSparamChart.ZoomExtents();
            }
            if (RfSparamReadoutBox != null) RfSparamReadoutBox.Text = res.Summary + dragNote;
        }

        private void OnToggleTab5EyeHeatmap(object sender, RoutedEventArgs e)
        {
            bool showEye = Tab5EyeHeatmapToggle != null && Tab5EyeHeatmapToggle.IsChecked == true;
            if (Tab5EyeHeatmap != null) Tab5EyeHeatmap.Visibility = showEye ? Visibility.Visible : Visibility.Collapsed;
            if (RfConstChart != null) RfConstChart.Visibility = showEye ? Visibility.Collapsed : Visibility.Visible;
            if (showEye) OnRunRfTab5Aa2Frontier(null, null);
        }

        private void OnRunRfTab5Aa2Frontier(object sender, RoutedEventArgs e)
        {
            GnssSpecAnAndRayTraceResult res = RfPhaseAA2FrontierEngine.RunGnssGoldCodeAndSpectrumAnalyzerAa2(7, 1.2, 30.0);
            if (RfModSpecChart != null)
            {
                RfModSpecChart.ClearAll();
                RfModSpecChart.SetParametricData(0, res.FreqMhz, res.SpecAnRbwTraceDbm);
                RfModSpecChart.SetParametricData(1, res.FreqMhz, res.ReciprocalMixFloorDbm);
                RfModSpecChart.ZoomExtents();
            }
            if (Tab5EyeHeatmap != null && Tab5EyeHeatmapToggle != null && Tab5EyeHeatmapToggle.IsChecked == true)
            {
                Tab5EyeHeatmap.SetAxisTitles("Unit Interval (UI)", "Amplitude (V)");
                Tab5EyeHeatmap.SetColorRange(0.0, 1.6);
                Tab5EyeHeatmap.SetData(res.EyeDensityHeatmap, 0.0, 1.0 / 48.0, -1.3, 2.6 / 32.0);
                Tab5EyeHeatmap.FitToHome();
            }
            if (RfModReadoutBox != null) RfModReadoutBox.Text = res.Summary;
        }

        private void OnTab6AntennaTypeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && Tab6Arr3dScene != null && Tab6Sphere3DToggle != null && Tab6Sphere3DToggle.IsChecked == true)
            {
                int idx = Tab6AntennaTypeCombo != null ? Tab6AntennaTypeCombo.SelectedIndex : 0;
                int elems = idx == 3 ? 16 : (idx == 4 ? 12 : (idx == 2 ? 8 : 4));
                Tab6Arr3dScene.SetRfRadiationSphere(20.0, idx * 8.0, elems, "3D Antenna Pattern Kind #" + (idx + 1));
            }
        }

        private void OnRunRfTab6Aa2Frontier(object sender, RoutedEventArgs e)
        {
            double dLam = RfAdvParseDouble(ArrDlamBox != null ? ArrDlamBox.Text : "0.75", 0.75);
            double steer = RfAdvParseDouble(ArrSteerBox != null ? ArrSteerBox.Text : "25", 25.0);
            UpaUvPolarizationAndCavityResult res = RfPhaseAA2FrontierEngine.RunUpaUvGratingPolarizationAndCavityAa2(dLam, steer, 2.2, 2.2);
            if (ArrPatChart != null)
            {
                ArrPatChart.ClearAll();
                ArrPatChart.SetParametricData(0, res.UAxis, res.UpaUvCutDb);
                ArrPatChart.ZoomExtents();
            }
            if (MimoCapChart != null)
            {
                MimoCapChart.ClearAll();
                MimoCapChart.SetParametricData(0, res.PolX, res.PolY);
                MimoCapChart.ZoomExtents();
            }
            if (ArrReadoutBox != null) ArrReadoutBox.Text = res.Summary;
        }

        private void OnToggleTab7Ppi(object sender, RoutedEventArgs e)
        {
            bool showPpi = Tab7PpiToggle != null && Tab7PpiToggle.IsChecked == true;
            if (Tab7PpiCanvas != null) Tab7PpiCanvas.Visibility = showPpi ? Visibility.Visible : Visibility.Collapsed;
            if (PhdTopChart != null) PhdTopChart.Visibility = showPpi ? Visibility.Collapsed : Visibility.Visible;
            if (PhdHeatmapChart != null && showPpi) PhdHeatmapChart.Visibility = Visibility.Collapsed;
            if (PhdRadar3DPlot != null && showPpi) PhdRadar3DPlot.Visibility = Visibility.Collapsed;
            if (showPpi) OnRunRfTab7Aa2Frontier(null, null);
        }

        private void OnRunRfTab7Aa2Frontier(object sender, RoutedEventArgs e)
        {
            RadarCrtStap2dAndCispr17Result res = RfPhaseAA2FrontierEngine.RunRadar2dSarStapCrtAndCispr17Aa2(10.5, 13.0, 4.7, 4.7);
            if (Tab7PpiToggle != null && Tab7PpiToggle.IsChecked == true && Tab7PpiCanvas != null)
            {
                DrawTab7PpiRadarScope(res);
            }
            else if (PhdHeatmapChart != null)
            {
                if (Tab7PpiCanvas != null) Tab7PpiCanvas.Visibility = Visibility.Collapsed;
                PhdHeatmapChart.Visibility = Visibility.Visible;
                if (PhdTopChart != null) PhdTopChart.Visibility = Visibility.Collapsed;
                if (PhdRadar3DPlot != null) PhdRadar3DPlot.Visibility = Visibility.Collapsed;
                PhdHeatmapChart.SetAxisTitles("Normalized Angle sin(θ)", "Normalized Doppler f_d");
                PhdHeatmapChart.SetColorRange(0.0, 40.0);
                PhdHeatmapChart.SetData(res.StapAngleDopplerDb, -1.0, 2.0 / 32.0, -1.0, 2.0 / 24.0);
                PhdHeatmapChart.FitToHome();
            }
            if (PhdBotChart != null)
            {
                PhdBotChart.ClearAll();
                PhdBotChart.SetParametricData(0, res.AngleDeg, res.SpatialSmoothMusicDb);
                PhdBotChart.SetParametricData(1, res.AngleDeg, res.StandardMusicDb);
                PhdBotChart.ZoomExtents();
            }
            if (PhdReadoutBox != null) PhdReadoutBox.Text = res.Summary;
        }

        private void DrawTab7PpiRadarScope(RadarCrtStap2dAndCispr17Result res)
        {
            if (Tab7PpiCanvas == null) return;
            Tab7PpiCanvas.Children.Clear();
            double w = Tab7PpiCanvas.ActualWidth > 40 ? Tab7PpiCanvas.ActualWidth : 420.0;
            double h = Tab7PpiCanvas.ActualHeight > 40 ? Tab7PpiCanvas.ActualHeight : 240.0;
            double cx = w * 0.5, cy = h * 0.5, rad = Math.Min(w, h) * 0.44;
            for (int r = 1; r <= 4; r++)
            {
                double rr = rad * r / 4.0;
                var ring = new Ellipse { Width = 2 * rr, Height = 2 * rr, Stroke = Brushes.ForestGreen, StrokeThickness = 1.0 };
                Canvas.SetLeft(ring, cx - rr);
                Canvas.SetTop(ring, cy - rr);
                Tab7PpiCanvas.Children.Add(ring);
            }
            for (int i = 0; i < res.PpiTargetRangeKm.Length; i++)
            {
                double rr = rad * (res.PpiTargetRangeKm[i] / 250.0);
                double a = (res.PpiTargetAzDeg[i] - 90.0) * Math.PI / 180.0;
                double px = cx + rr * Math.Cos(a);
                double py = cy + rr * Math.Sin(a);
                var blip = new Ellipse { Width = 8, Height = 8, Fill = Brushes.Lime };
                Canvas.SetLeft(blip, px - 4);
                Canvas.SetTop(blip, py - 4);
                Tab7PpiCanvas.Children.Add(blip);
            }
        }

        private void OnRunRfTab5Ac2Ofdm(object sender, RoutedEventArgs e)
        {
            Ofdm3gppChannelAndPaprAc2Result res = RfPhaseAC2Engine.RunOfdm3gppChannelAndPaprAc2(64, 0.08, 18);
            if (RfModSpecChart != null)
            {
                RfModSpecChart.ClearAll();
                RfModSpecChart.SetParametricData(0, res.SubcarrierIndex, res.TrueChannelMagDb);
                RfModSpecChart.SetParametricData(1, res.SubcarrierIndex, res.LsEstimatedMagDb);
                RfModSpecChart.SetParametricData(2, res.SubcarrierIndex, res.LmmseEstimatedMagDb);
                RfModSpecChart.ZoomExtents();
            }
            if (RfConstChart != null)
            {
                RfConstChart.ClearAll();
                RfConstChart.SetParametricData(0, res.PaprDbAxis, res.CcdfOriginal);
                RfConstChart.SetParametricData(1, res.PaprDbAxis, res.CcdfSlmReduced);
                RfConstChart.ZoomExtents();
            }
            if (RfModReadoutBox != null) RfModReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab6Ac2MimoPll(object sender, RoutedEventArgs e)
        {
            MassiveMimoNomaAndAnalogPllAc2Result res = RfPhaseAC2Engine.RunMassiveMimoNomaAndAnalogPllAc2(64, 4.5);
            if (ArrPatChart != null)
            {
                ArrPatChart.ClearAll();
                ArrPatChart.SetParametricData(0, res.SnrDbAxis, res.MmseSumRateBpsHz);
                ArrPatChart.SetParametricData(1, res.SnrDbAxis, res.ZfSumRateBpsHz);
                ArrPatChart.SetParametricData(2, res.SnrDbAxis, res.MrtSumRateBpsHz);
                ArrPatChart.ZoomExtents();
            }
            if (MimoCapChart != null)
            {
                MimoCapChart.ClearAll();
                MimoCapChart.SetParametricData(0, res.TimeUs, res.AnalogPllFreqErrMhz);
                MimoCapChart.ZoomExtents();
            }
            if (ArrReadoutBox != null) ArrReadoutBox.Text = res.Summary;
        }

        // -------------------------------------------------------------
        // Phase AD2 Deep Layer-2 RF / Microwave / 5G / Optical / EMC
        // -------------------------------------------------------------
        private void OnRunRfTab1Ad2DiffPcb(object sender, RoutedEventArgs e)
        {
            DiffPcbBalunAndSmdAd2Result res = RfPhaseAD2DeepEngine.RunDifferentialPcbBalunAndSmdAd2(0.25, 0.20, 4.4);
            if (TxSwrChart != null)
            {
                TxSwrChart.ClearAll();
                // RF-43 fix: the standing wave is plotted against DISTANCE in
                // wavelengths. The old call passed res.FreqGhz, pairing a
                // distance-domain waveform with a frequency axis -- the curve was
                // meaningless in both axes and looked plausible.
                TxSwrChart.SetAxisStyle("Position (wavelengths)", "|V| (normalized)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                TxSwrChart.SetParametricData(0, res.SlottedLineLambda, res.SlottedLineVolts);
                TxSwrChart.SetSeriesLabel(0, "Standing wave |V(z)|");
                TxSwrChart.ZoomExtents();
            }

            if (TxReadoutBox != null) TxReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab2Ad2SmdMatch(object sender, RoutedEventArgs e)
        {
            DiffPcbBalunAndSmdAd2Result res = RfPhaseAD2DeepEngine.RunDifferentialPcbBalunAndSmdAd2(0.32, 0.25, 3.55);
            if (MatchSweepChart != null)
            {
                MatchSweepChart.ClearAll();
                MatchSweepChart.SetParametricData(0, res.FreqGhz, res.WilkinsonS21Db);
                MatchSweepChart.SetParametricData(1, res.FreqGhz, res.WilkinsonIsolationDb);
                MatchSweepChart.ZoomExtents();
            }
            if (MatchReadoutBox != null) MatchReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab3Ad2MixedMode(object sender, RoutedEventArgs e)
        {
            Vna4PortMixedModeAndLoadPullAd2Result res = RfPhaseAD2DeepEngine.RunVna4PortMixedModeAndLoadPullAd2(28.0, 1.2);
            if (RfSparamChart != null)
            {
                RfSparamChart.ClearAll();
                RfSparamChart.SetParametricData(0, res.FreqGhz, res.Sdd21Db);
                RfSparamChart.SetParametricData(1, res.FreqGhz, res.Scd21ModeConvDb);
                RfSparamChart.SetParametricData(2, res.FreqGhz, res.LoadPullPaePct);
                RfSparamChart.ZoomExtents();
            }
            if (RfSparamReadoutBox != null) RfSparamReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab4Ad2WirelessOpt(object sender, RoutedEventArgs e)
        {
            Wireless5gNrOpticalAndSpurAd2Result res = RfPhaseAD2DeepEngine.RunWireless5gNrOpticalAndSpurAd2(480.0, 40.0);
            if (LinkDistChart != null)
            {
                LinkDistChart.ClearAll();
                LinkDistChart.SetParametricData(0, res.EbN0Db, res.BerLdpc5g);
                LinkDistChart.SetParametricData(1, res.EbN0Db, res.BerPolarScl);
                LinkDistChart.ZoomExtents();
            }
            if (LinkIm3Chart != null)
            {
                LinkIm3Chart.ClearAll();
                LinkIm3Chart.SetParametricData(0, res.SpurFreqMhz, res.SpurLevelDbc);
                LinkIm3Chart.ZoomExtents();
            }
            if (LinkReadoutBox != null) LinkReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab7Ad2RadarEmc(object sender, RoutedEventArgs e)
        {
            MomAntennas77GHzRadarAndEmcAd2Result res = RfPhaseAD2DeepEngine.RunMomAntennas77GHzRadarAndEmcAd2(2.0, 1.5);
            if (PhdTopChart != null)
            {
                PhdTopChart.Visibility = Visibility.Visible;
                if (PhdHeatmapChart != null) PhdHeatmapChart.Visibility = Visibility.Collapsed;
                if (PhdRadar3DPlot != null) PhdRadar3DPlot.Visibility = Visibility.Collapsed;
                PhdTopChart.ClearAll();
                PhdTopChart.SetParametricData(0, res.AngleDeg, res.PatchEPlaneDb);
                PhdTopChart.SetParametricData(1, res.AngleDeg, res.YagiGainDb);
                PhdTopChart.ZoomExtents();
            }
            if (PhdBotChart != null)
            {
                PhdBotChart.ClearAll();
                PhdBotChart.SetParametricData(0, res.AngleDeg, res.EmcPreComplianceDbuvM);
                PhdBotChart.SetParametricData(1, res.AngleDeg, res.Cispr32LimitDbuvM);
                PhdBotChart.ZoomExtents();
            }
            if (PhdReadoutBox != null) PhdReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab2Ae0CadStackup(object sender, RoutedEventArgs e)
        {
            if (RfAdvCadLayout != null)
            {
                RfAdvCadLayout.Visibility = Visibility.Visible;
                RfAdvCadLayout.SetStackupAndLayout(Controls.RfCadMode.DiffMicrostrip, 0.28, 0.22, 3.55, 0.254);
                string gerber = RfAdvCadLayout.ExportGerberRs274x();
                if (MatchReadoutBox != null)
                    MatchReadoutBox.Text = "[AE0 IPC-2141 PCB Stackup & RS-274X Gerber Export]\r\n" + gerber;
            }
        }

        private void OnRunRfTab3Ae2VnaCal(object sender, RoutedEventArgs e)
        {
            VnaCalAnd2xThruAe2Result res = RfPhaseAE2OpenLabEngine.RunReal12TermVnaCalAnd2xThruAe2(38.0, 26.0, 0.16);
            if (RfSparamChart != null)
            {
                RfSparamChart.ClearAll();
                RfSparamChart.SetParametricData(0, res.FreqGhz, res.RawMeasuredS21Db);
                RfSparamChart.SetParametricData(1, res.FreqGhz, res.CalibratedDutS21Db);
                RfSparamChart.SetParametricData(2, res.FreqGhz, res.ThruFixtureErrorDb);
                RfSparamChart.ZoomExtents();
            }
            if (RfSparamReadoutBox != null) RfSparamReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab5Ae2BitTxRx(object sender, RoutedEventArgs e)
        {
            string payload = (RfTab5TextBox != null && !string.IsNullOrWhiteSpace(RfTab5TextBox.Text))
                ? RfTab5TextBox.Text : "IEEE-5G-OFFLINE";
            BitByBit5gAndSsfmAe2Result res = RfPhaseAE2OpenLabEngine.RunBitByBit5gOfdmAndSsfmFiberAe2(payload, 14.0, 65.0);
            if (RfModSpecChart != null)
            {
                RfModSpecChart.ClearAll();
                RfModSpecChart.SetParametricData(0, res.FiberDistKm, res.SolitonPeakPowerMw);
                RfModSpecChart.ZoomExtents();
            }
            if (RfConstChart != null)
            {
                RfConstChart.ClearAll();
                RfConstChart.SetParametricData(0, res.RxConstellationI, res.RxConstellationQ);
                RfConstChart.ZoomExtents();
            }
            if (RfModReadoutBox != null) RfModReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab7Ae2FdtdCfar(object sender, RoutedEventArgs e)
        {
            Fdtd2dSandboxAe2Result fdtd = RfPhaseAE2OpenLabEngine.RunInteractive2dFdtdSandboxAe2(true, 4.4, true, 55);
            MultiTargetCfarRadarAe2Result cfar = RfPhaseAE2OpenLabEngine.RunMultiTargetRadarCfarAe2(64.0, 148.0, 1e-4);
            if (PhdTopChart != null)
            {
                PhdTopChart.Visibility = Visibility.Visible;
                if (PhdHeatmapChart != null) PhdHeatmapChart.Visibility = Visibility.Collapsed;
                if (PhdRadar3DPlot != null) PhdRadar3DPlot.Visibility = Visibility.Collapsed;
                PhdTopChart.ClearAll();
                PhdTopChart.SetParametricData(0, fdtd.FreqGhz, fdtd.S21TransferDb);
                PhdTopChart.ZoomExtents();
            }
            if (PhdBotChart != null)
            {
                PhdBotChart.ClearAll();
                PhdBotChart.SetParametricData(0, cfar.RangeM, cfar.EchoProfileDb);
                PhdBotChart.SetParametricData(1, cfar.RangeM, cfar.CfarThresholdDb);
                PhdBotChart.ZoomExtents();
            }
            if (PhdReadoutBox != null) PhdReadoutBox.Text = fdtd.Summary + "\r\n" + cfar.Summary;
        }

        private SParameterSet _loadedTouchstone;
        // _lastGerberText removed RF-36: Gerber is now exported fresh per-save via ExportGerberRs274x()

        private static double ParseRfDouble(string s, double defVal)
        {
            double v;
            return (!string.IsNullOrWhiteSpace(s) && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) ? v : defVal;
        }

        private void OnRunRfTab1SmithLadderAf0(object sender, RoutedEventArgs e)
        {
            if (Tab1InteractiveSmith != null)
            {
                Tab1InteractiveSmith.Visibility = Visibility.Visible;
                string kind = "SeriesL";
                if (RfTab1ElemKindCombo != null && RfTab1ElemKindCombo.SelectedItem is ComboBoxItem cbi && cbi.Content != null)
                    kind = cbi.Content.ToString();
                // RF-55 fix: the value came from RfAdvParamABox, a box on the
                // Advanced-tab strip, while the box sitting RIGHT NEXT to the
                // element-kind combo -- RfTab1ElemValBox, tooltip "nH, pF, or
                // lambda" -- was read by nothing at all. Two boxes looked like
                // inputs for the same quantity and only the remote one worked.
                // The local box is now the input; the remote one stays as the
                // fallback only if the local one is somehow absent.
                string elemText = RfTab1ElemValBox != null && !string.IsNullOrWhiteSpace(RfTab1ElemValBox.Text)
                    ? RfTab1ElemValBox.Text
                    : (RfAdvParamABox != null ? RfAdvParamABox.Text : null);
                double val = ParseRfDouble(elemText, 3.3);
                double fHz = ParseRfDouble(RfTab1FreqGhzBox != null ? RfTab1FreqGhzBox.Text : null, 2.4) * 1e9;
                string stepMsg = Tab1InteractiveSmith.AddMatchingStep(kind, val, fHz);
                if (TxReadoutBox != null) TxReadoutBox.Text = stepMsg;
            }
        }

        private void OnRunRfTab1ClearSmithAg0(object sender, RoutedEventArgs e)
        {
            if (Tab1InteractiveSmith != null)
            {
                Tab1InteractiveSmith.ClearMatchingLadder();
                if (TxReadoutBox != null) TxReadoutBox.Text = "[AG0 Smith Ladder Cleared]";
            }
        }

        private void OnRunRfTab1SaveS1pAg0(object sender, RoutedEventArgs e)
        {
            double fHz = ParseRfDouble(RfTab1FreqGhzBox != null ? RfTab1FreqGhzBox.Text : null, 2.4) * 1e9;
            System.Numerics.Complex g = Tab1InteractiveSmith != null ? Tab1InteractiveSmith.Gamma : System.Numerics.Complex.Zero;
            double z0 = Tab1InteractiveSmith != null ? Tab1InteractiveSmith.Z0Ohms : 50.0;
            string s1p = "! Tab-1 Smith chart point (model)\r\n"
                       + "# GHz S RI R " + z0.ToString("R", System.Globalization.CultureInfo.InvariantCulture) + "\r\n"
                       + string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:R} {1:R} {2:R}\r\n", fHz / 1e9, g.Real, g.Imaginary);
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Touchstone S1P (*.s1p)|*.s1p", FileName = "smith_match.s1p" };
            if (dlg.ShowDialog() != true) return;
            // RF-41 fix: same contract as the Gerber path.
            try { File.WriteAllText(dlg.FileName, s1p, Encoding.ASCII); }
            catch (Exception ex)
            {
                if (TxReadoutBox != null) TxReadoutBox.Text = "S1P export failed: " + ex.Message;
                return;
            }
            if (TxReadoutBox != null) TxReadoutBox.Text = "[AG0 Touchstone .s1p Saved] -> " + dlg.FileName;
        }

        private void OnRunRfTab2SaveGerberAg0(object sender, RoutedEventArgs e)
        {
            string gbr = RfAdvCadLayout != null ? RfAdvCadLayout.ExportGerberRs274x() : null;
            if (string.IsNullOrEmpty(gbr)) { if (MatchReadoutBox != null) MatchReadoutBox.Text = "No CAD layout to export."; return; }
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "RS-274X Gerber (*.gbr)|*.gbr", FileName = "rf_layout.gbr" };
            if (dlg.ShowDialog() != true) return;
            // RF-41 fix: an I/O failure here used to reach the global crash dialog.
            try { File.WriteAllText(dlg.FileName, gbr, Encoding.ASCII); }
            catch (Exception ex)
            {
                if (MatchReadoutBox != null) MatchReadoutBox.Text = "Gerber export failed: " + ex.Message;
                return;
            }
            if (MatchReadoutBox != null) MatchReadoutBox.Text = "[AG0 Gerber RS-274X Saved] -> " + dlg.FileName;
        }

        private void OnRunRfTab3LoadS2pAg0(object sender, RoutedEventArgs e)
        {
            var dlg = new Microsoft.Win32.OpenFileDialog { Filter = "Touchstone (*.s1p;*.s2p;*.snp)|*.s1p;*.s2p;*.snp|Touchstone (*.s3p;*.s4p)|*.s3p;*.s4p|All (*.*)|*.*" };
            if (dlg.ShowDialog() != true) return;
            try
            {
                string txt = File.ReadAllText(dlg.FileName);
                // Infer port hint from extension when present (.s1p/.s2p/.s3p/.s4p), otherwise let the parser infer
                int? hint = null;
                string ext = System.IO.Path.GetExtension(dlg.FileName);
                if (!string.IsNullOrEmpty(ext) && ext.Length >= 4 && ext[0] == '.' && (ext[1] == 's' || ext[1] == 'S'))
                {
                    int p; if (int.TryParse(ext.Substring(2, 1), out p) && p >= 1 && p <= 8) hint = p;
                }
                _loadedTouchstone = TouchstoneParser.Parse(txt, hint);
                if (RfSparamReadoutBox != null)
                    RfSparamReadoutBox.Text = string.Format(CultureInfo.InvariantCulture,
                        "[AG0 Touchstone Loaded] {0} | Ports={1}, FreqPts={2}",
                        System.IO.Path.GetFileName(dlg.FileName), _loadedTouchstone.Ports, _loadedTouchstone.FreqHz.Length);
            }
            catch (Exception ex)
            {
                if (RfSparamReadoutBox != null) RfSparamReadoutBox.Text = "[AG0 Touchstone Load Failed] " + ex.Message;
            }
        }

        private void OnRunRfTab3VnaWizardAg2(object sender, RoutedEventArgs e)
        {
            int step = (RfTab3VnaStepCombo != null ? RfTab3VnaStepCombo.SelectedIndex : 3) + 1;
            VnaSolt4StepWizardAg2Result res = RfPhaseAG2ParametricEngine.RunInteractiveVnaSolt4StepWizardAg2(step, _loadedTouchstone);
            if (RfSparamChart != null)
            {
                RfSparamChart.ClearAll();
                RfSparamChart.SetParametricData(0, res.FreqGhz, res.RawS21Db);
                // No independently measured standards: no calibrated trace.

                RfSparamChart.ZoomExtents();
            }
            if (RfSparamReadoutBox != null) RfSparamReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab2SmdTouchstoneAf2(object sender, RoutedEventArgs e)
        {
            double lNh = ParseRfDouble(RfAdvParamABox != null ? RfAdvParamABox.Text : null, 3.1);
            SmdE24AndTouchstoneVnaAf2Result res = RfPhaseAF2MasterLabEngine.RunSmdE24AndTouchstoneSoltAf2(lNh, 1.4, null);
            if (MatchSweepChart != null)
            {
                MatchSweepChart.ClearAll();
                MatchSweepChart.SetParametricData(0, res.FreqGhz, res.IdealMatchS11Db);
                MatchSweepChart.SetParametricData(1, res.FreqGhz, res.RealSmdE24S11Db);
                MatchSweepChart.SetParametricData(2, res.FreqGhz, res.CalibratedS21Db);
                MatchSweepChart.ZoomExtents();
            }
            if (MatchReadoutBox != null) MatchReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab5AnalogDigitalAf2(object sender, RoutedEventArgs e)
        {
            double epsR = ParseRfDouble(RfAdvParamABox != null ? RfAdvParamABox.Text : null, 4.4);
            double fmDev = ParseRfDouble(RfTab5FmDevBox != null ? RfTab5FmDevBox.Text : null, 75.0);
            FdtdMatrixAndCommsCompareAf2Result res = RfPhaseAF2MasterLabEngine.RunFdtdMatrixAndAnalogDigitalCommsAf2(epsR, fmDev);
            if (RfModSpecChart != null)
            {
                RfModSpecChart.ClearAll();
                RfModSpecChart.SetParametricData(0, res.SnrDbAxis, res.AnalogFmSnrOutDb);
                RfModSpecChart.SetParametricData(1, res.SnrDbAxis, res.AnalogAmSnrOutDb);
                RfModSpecChart.ZoomExtents();
            }
            if (RfConstChart != null)
            {
                RfConstChart.ClearAll();
                RfConstChart.SetParametricData(0, res.SnrDbAxis, res.DigitalQpskBer);
                RfConstChart.ZoomExtents();
            }
            if (RfModReadoutBox != null) RfModReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab5Config5gAg2(object sender, RoutedEventArgs e)
        {
            string payload = (RfTab5TextBox != null && !string.IsNullOrWhiteSpace(RfTab5TextBox.Text)) ? RfTab5TextBox.Text : "IEEE-3GPP-5G";
            int[] bpsMap = { 1, 2, 4 };
            int bps = (RfTab5ModCombo != null && RfTab5ModCombo.SelectedIndex >= 0 && RfTab5ModCombo.SelectedIndex < 3)
                ? bpsMap[RfTab5ModCombo.SelectedIndex] : 2;
            bool fec = RfTab5FecCheck == null || RfTab5FecCheck.IsChecked == true;
            double snr = ParseRfDouble(RfTab5SnrBox != null ? RfTab5SnrBox.Text : null, 12.0);
            double fmDev = ParseRfDouble(RfTab5FmDevBox != null ? RfTab5FmDevBox.Text : null, 75.0);

            Configurable5gAndAnalogAg2Result res = RfPhaseAG2ParametricEngine.RunConfigurable5gFecAndAnalogAg2(payload, bps, fec, snr, fmDev);
            if (RfModReadoutBox != null) RfModReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab7Radar2dSsfmAf2(object sender, RoutedEventArgs e)
        {
            double loopArea = ParseRfDouble(RfTab7LoopAreaBox != null ? RfTab7LoopAreaBox.Text : null, 1.8);
            bool ferrite = RfTab7FerriteCheck == null || RfTab7FerriteCheck.IsChecked == true;
            double fiberKm = ParseRfDouble(RfTab7FiberKmBox != null ? RfTab7FiberKmBox.Text : null, 80.0);
            Radar2dEmcAndOpticalSsfmAf2Result res = RfPhaseAF2MasterLabEngine.RunRadar2dEmcAndOpticalSsfmAf2(loopArea, ferrite, fiberKm);
            if (Tab7PpiCanvas != null) Tab7PpiCanvas.Visibility = Visibility.Collapsed;
            if (Tab7PpiToggle != null) Tab7PpiToggle.IsChecked = false;
            if (PhdTopChart != null) PhdTopChart.Visibility = Visibility.Collapsed;
            if (PhdRadar3DPlot != null) PhdRadar3DPlot.Visibility = Visibility.Collapsed;
            if (PhdHeatmapChart != null)
            {
                PhdHeatmapChart.Visibility = Visibility.Visible;
                PhdHeatmapChart.SetData(res.RangeDoppler2dMap, 0.0, 1.0, 0.0, 1.0);
            }
            if (PhdBotChart != null)
            {
                PhdBotChart.ClearAll();
                PhdBotChart.SetParametricData(0, res.EmcFreqMhz, res.PcbLoopEmcDbuvM);
                PhdBotChart.SetParametricData(1, res.EmcFreqMhz, res.Cispr32LimitDbuvM);
                PhdBotChart.ZoomExtents();
            }
            if (PhdReadoutBox != null) PhdReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab7UserGridAg2(object sender, RoutedEventArgs e)
        {
            string targets = RfTab7TargetsBox != null ? RfTab7TargetsBox.Text : "65,14;145,-18";
            // RF-55 fix (second site): the dielectric constant came from the
            // Advanced-tab param box while the local RfTab7EpsRBox, tooltip
            // "Dielectric er", sitting three controls to the left, was read by
            // nothing. A user who typed er there got a simulation at 4.4.
            string epsText = RfTab7EpsRBox != null && !string.IsNullOrWhiteSpace(RfTab7EpsRBox.Text)
                ? RfTab7EpsRBox.Text
                : (RfAdvParamABox != null ? RfAdvParamABox.Text : null);
            double epsR = ParseRfDouble(epsText, 4.4);
            UserTargetsRangeDopplerAg2Result rd = RfPhaseAG2ParametricEngine.RunUserTargetsRangeDopplerCfarAg2(targets, 1e-4);
            Fdtd2dSandboxAe2Result fdtd = RfPhaseAG2ParametricEngine.RunUserGrid2dFdtdAg2(_fdtdUserGridAh0, epsR, 55);
            if (Tab7PpiCanvas != null) Tab7PpiCanvas.Visibility = Visibility.Collapsed;
            if (Tab7PpiToggle != null) Tab7PpiToggle.IsChecked = false;
            if (PhdTopChart != null) PhdTopChart.Visibility = Visibility.Collapsed;
            if (PhdRadar3DPlot != null) PhdRadar3DPlot.Visibility = Visibility.Collapsed;
            if (PhdHeatmapChart != null)
            {
                PhdHeatmapChart.Visibility = Visibility.Visible;
                PhdHeatmapChart.SetInteractivePaintGrid(_fdtdUserGridAh0, 1);
                PhdHeatmapChart.SetData(rd.RangeDopplerMap24, 0.0, 1.0, 0.0, 1.0);
            }
            if (PhdBotChart != null)
            {
                PhdBotChart.ClearAll();
                PhdBotChart.SetParametricData(0, fdtd.FreqGhz, fdtd.S21TransferDb);
                PhdBotChart.ZoomExtents();
            }
            if (PhdReadoutBox != null) PhdReadoutBox.Text = rd.Summary + "\r\n" + fdtd.Summary;
        }

        private readonly int[,] _fdtdUserGridAh0 = new int[36, 36];
        private System.Windows.Threading.DispatcherTimer _fdtdAnimTimerAh0;
        private int _fdtdStepAh0;

        private void OnRunRfTab1UndoSmithAh0(object sender, RoutedEventArgs e)
        {
            if (Tab1InteractiveSmith != null)
            {
                Tab1InteractiveSmith.UndoLastMatchingStep();
                if (TxReadoutBox != null) TxReadoutBox.Text = "[AH0 Smith Step Undone]";
            }
        }

        private void OnRunRfTab3TrlBpfAh2(object sender, RoutedEventArgs e)
        {
            double epsR = ParseRfDouble(RfAdvParamABox != null ? RfAdvParamABox.Text : null, 3.55);
            TrlAndEdgeCoupledFilterAh2Result res = RfPhaseAH2ZeroGapEngine.RunTrlAndEdgeCoupledFilterAh2(28.0, 12.0, epsR);
            if (RfSparamChart != null)
            {
                RfSparamChart.ClearAll();
                RfSparamChart.SetParametricData(0, res.FreqGhz, res.EdgeCoupledS21Db);
                // No Thru/Reflect/Line set: do not graph a TRL result.

                RfSparamChart.ZoomExtents();
            }
            if (RfSparamReadoutBox != null) RfSparamReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab3SaveS2pAh0(object sender, RoutedEventArgs e)
        {
            // Never substitute an invented DUT for an export the user will treat as
            // calibrated data: refuse instead of writing demo numbers to disk.
            SParameterSet set = _loadedTouchstone;
            if (set == null)
            {
                if (RfSparamReadoutBox != null)
                    RfSparamReadoutBox.Text = "[Save .s2p refused] No loaded or measured 2-port network; no demo substitution.";
                return;
            }
            if (set.Ports != 2)
            {
                if (RfSparamReadoutBox != null)
                    RfSparamReadoutBox.Text = "[Save .s2p refused] Need 2-port data; the loaded set has " + set.Ports + " port(s).";
                return;
            }
            string s2p = TouchstoneParser.Write(set);
            var dlg = new Microsoft.Win32.SaveFileDialog { Filter = "Touchstone S2P (*.s2p)|*.s2p", FileName = "calibrated_dut.s2p" };
            if (dlg.ShowDialog() == true)
            {
                File.WriteAllText(dlg.FileName, s2p, Encoding.ASCII);
                if (RfSparamReadoutBox != null) RfSparamReadoutBox.Text = "[AH0 Calibrated .s2p Saved] -> " + dlg.FileName;
            }
        }

        private void OnRunRfTab5MimoAmbiguityAh2(object sender, RoutedEventArgs e)
        {
            MimoWaterfillAndAmbiguityAh2Result res = RfPhaseAH2ZeroGapEngine.RunMimoWaterfillCfoAndAmbiguityAh2(4, 15.0, 2);
            if (RfModSpecChart != null)
            {
                RfModSpecChart.ClearAll();
                RfModSpecChart.SetParametricData(0, res.SnrDbAxis, res.MimoCapacityBpsHz);
                RfModSpecChart.SetParametricData(1, res.SnrDbAxis, res.SisoCapacityBpsHz);
                RfModSpecChart.ZoomExtents();
            }
            if (RfConstChart != null)
            {
                RfConstChart.ClearAll();
                RfConstChart.SetParametricData(0, res.ConstRotatedI, res.ConstRotatedQ);
                RfConstChart.ZoomExtents();
            }
            if (RfModReadoutBox != null) RfModReadoutBox.Text = res.Summary;
        }

        private void OnRunRfTab7PlayLiveFdtdAh0(object sender, RoutedEventArgs e)
        {
            double epsR = ParseRfDouble(RfAdvParamABox != null ? RfAdvParamABox.Text : null, 4.4);
            if (Tab7PpiCanvas != null) Tab7PpiCanvas.Visibility = Visibility.Collapsed;
            if (Tab7PpiToggle != null) Tab7PpiToggle.IsChecked = false;
            if (PhdTopChart != null) PhdTopChart.Visibility = Visibility.Collapsed;
            if (PhdRadar3DPlot != null) PhdRadar3DPlot.Visibility = Visibility.Collapsed;
            if (PhdHeatmapChart != null)
            {
                PhdHeatmapChart.Visibility = Visibility.Visible;
                PhdHeatmapChart.SetInteractivePaintGrid(_fdtdUserGridAh0, 1);
            }
            if (_fdtdAnimTimerAh0 != null) _fdtdAnimTimerAh0.Stop();
            _fdtdStepAh0 = 20;
            _fdtdAnimTimerAh0 = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            _fdtdAnimTimerAh0.Tick += delegate
            {
                _fdtdStepAh0 += 4;
                Fdtd2dSandboxAe2Result snap = RfPhaseAG2ParametricEngine.RunUserGrid2dFdtdAg2(_fdtdUserGridAh0, epsR, _fdtdStepAh0);
                if (PhdHeatmapChart != null) PhdHeatmapChart.SetData(snap.EzFieldSnapshot, 0.0, 1.0, 0.0, 1.0);
                if (PhdReadoutBox != null) PhdReadoutBox.Text = "[AH0 Live FDTD Paintable Wave Step=" + _fdtdStepAh0 + "] " + snap.Summary;
                if (_fdtdStepAh0 >= 68) _fdtdAnimTimerAh0.Stop();
            };
            _fdtdAnimTimerAh0.Start();
        }
    }
}
