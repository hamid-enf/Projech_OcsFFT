// =====================================================================
// ENF OcsFFT — App / Views / DspLabWindow.CompleteLab.cs
// ---------------------------------------------------------------------
// Shared Analog/Control/Mixed-Signal implementation plus retained Digital/FPGA
// workspaces, filtered into the two domain-specific DSP Lab windows:
//   - Tab 1 upgrades: Live SVG-style Canvas Schematic, R/L/C sliders,
//     Swept-Sine Hardware Lock-In Bode, Nyquist/Nichols, Cursors, Ghost
//   - Tab 2: Active Analog (Op-Amp GBWP/Slew/Clip), Diode/Zener I-V,
//     and STM32 Hardware PWM-to-Analog DAC
//   - Tab 3: Control Systems Lab (Bode GM/PM, Nyquist, Root Locus,
//     Continuous vs Digital ZOH Step Response, Ziegler-Nichols)
//   - Tab 4 upgrades: Spec Mask Polygon Overlay, Stem h[n], IIR DF-I vs
//     DF-II vs TDF-II Fixed-Point Overflow Compare, Cursors, Ghost
//   - Tab 5 upgrades: Quantization Error Histogram PDF, Cursors, CSV
//   - Tab 6 upgrades: CIC + Comp FIR, Halfband, DDS/NCO SFDR, CORDIC
//   - Tab 7: Mixed-Signal Lab (Sampling, Aliasing, ADC ENOB, ZOH Droop)
//   - Tab 8 upgrades: STFT Time-Frequency Waterfall Heatmap + Cursors
//   - Top Bar: 8 Guided Lab Presets + Extended HTML Report
// Compatible with .NET Framework 4.7.2 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using Enf.OcsFFT.App.Controls;
using Enf.OcsFFT.App.Services;
using Enf.OcsFFT.Core.Calibration;
using Enf.OcsFFT.Core.Fft;
using Enf.OcsFFT.Core.Robotics;
using Enf.OcsFFT.Core.Signals;
using Enf.OcsFFT.Transport;
using Microsoft.Win32;

namespace Enf.OcsFFT.App.Views
{
    public partial class DspLabWindow
    {
        // ---- Suppress slider recursion while updating boxes programmatically ----
        private bool _suppressUiSync;

        // ---- Ghost trace caches (Pin Ghost Trace) ----
        private double[] _circuitTimeGhostX, _circuitTimeGhostY;
        private double[] _circuitBodeGhostX, _circuitBodeGhostY;
        private double[] _actGhostX, _actGhostY;
        private double[] _ctrlStepGhostX, _ctrlStepGhostY;
        private double[] _fltMagGhostX, _fltMagGhostY;
        private double[] _sbxTimeGhostX, _sbxTimeGhostY;
        private double[] _sbxSpecGhostX, _sbxSpecGhostY;

        // ---- Tab 1 Swept-Sine hardware Bode state ----
        private volatile bool _sweptSineBusy;
        private volatile bool _sweptSineCancelRequested;
        private int _sweptSineActiveDacCh = -1;
        private List<SweptSinePoint> _sweptSinePoints;

        // ---- Tab 2 state (Active / Nonlinear I-V / PWM-DAC / Transistor) ----
        private ActiveCircuitResult _actResult;
        private NonlinearIvResult _actIvResult;
        private PwmDacResult _actPwmResult;
        private TransistorCurveTraceResult _actTrResult;
        private long _pwmCmdGen;
        private int _activePwmOutput = -1;
        private readonly object _pwmGate = new object();

        // ---- Tab 3 state (Control Systems & STM32 HIL PID) ----
        private ControlLabResult _ctrlResult;
        private DispatcherTimer _ctrlHilTimer;
        private PidController _ctrlHilPid;
        private bool _ctrlHilRunning;
        private volatile bool _ctrlHilDacBusy;
        private int _ctrlHilActiveDacCh = -1;
        private int _ctrlHilLastSentCode = -1;
        private long _ctrlHilDacGen;
        private readonly object _ctrlHilGate = new object();
        private long _ctrlHilLastEndWritten;
        private long _ctrlHilRunId;
        private double _ctrlHilRunRateHz;
        private DateTime _ctrlHilLastSampleUtc;
        private double _ctrlHilFixedVref = 3.3;
        private DacClock.DacClockPlan _ctrlHilClockPlan;
        private DateTime _ctrlHilStartUtc;
        private readonly List<double> _ctrlHilTimeLog = new List<double>();
        private readonly List<double> _ctrlHilMeasLog = new List<double>();
        private readonly List<double> _ctrlHilSpLog = new List<double>();
        private readonly List<double> _ctrlHilULog = new List<double>();

        private void StopHardwareSweepAndPwmOnClose()
        {
            _sweptSineCancelRequested = true;
            Interlocked.Increment(ref _pwmCmdGen);
            int pwmCh = _activePwmOutput;
            _activePwmOutput = -1;
            EnfDevice board = BoardSession.Device;
            if (board != null && pwmCh >= 0)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    lock (_pwmGate) { try { board.SetPwmStop(pwmCh); } catch { } }
                });
            }
        }

        private bool TryReadFiniteDouble(TextBox tb, string name, double minVal, double maxVal, out double value, TextBox errTarget = null)
        {
            value = 0.0;
            if (tb == null || !double.TryParse(tb.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out value)
                || double.IsNaN(value) || double.IsInfinity(value) || value < minVal || value > maxVal)
            {
                string msg = string.Format(CultureInfo.InvariantCulture,
                    "Invalid {0}: expected finite number in [{1:G4}, {2:G4}].", name, minVal, maxVal);
                if (errTarget != null) errTarget.Text = msg;
                if (GlobalHintText != null) GlobalHintText.Text = msg;
                return false;
            }
            return true;
        }

        private bool TryReadFiniteSi(TextBox tb, string name, double minVal, double maxVal, out double value, TextBox errTarget = null)
        {
            value = 0.0;
            if (tb == null || !TryParseSi(tb.Text, out value) || value < minVal || value > maxVal)
            {
                string msg = string.Format(CultureInfo.InvariantCulture,
                    "Invalid {0}: expected finite value in [{1:G4}, {2:G4}].", name, minVal, maxVal);
                if (errTarget != null) errTarget.Text = msg;
                if (GlobalHintText != null) GlobalHintText.Text = msg;
                return false;
            }
            return true;
        }

        private bool TryReadIntRange(TextBox tb, string name, int minVal, int maxVal, out int value, TextBox errTarget = null)
        {
            value = 0;
            if (tb == null || !int.TryParse(tb.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value)
                || value < minVal || value > maxVal)
            {
                string msg = string.Format(CultureInfo.InvariantCulture,
                    "Invalid {0}: expected integer in [{1}, {2}].", name, minVal, maxVal);
                if (errTarget != null) errTarget.Text = msg;
                if (GlobalHintText != null) GlobalHintText.Text = msg;
                return false;
            }
            return true;
        }

        // ---- Tab 6 state (FPGA IPs: CIC, Halfband, DDS, CORDIC, DDC) ----
        private CicDesignResult _cicResult;
        private HalfbandFirResult _hbResult;
        private DdsSimResult _ddsResult;
        private CordicSimResult _cordicResult;
        private DdcChainResult _ddcResult;

        // ---- Tab 7 state (Mixed-Signal) ----
        private MixedSignalResult _mixResult;

        // ==================================================================
        // CURSOR, GHOST, STEM, AND CSV EXPORT SHARED HELPERS
        // ==================================================================
        private static void ToggleChartCursors(NativeLinePlot chart, CheckBox check, double[] xs, double[] ys)
        {
            if (chart == null || check == null) return;
            bool on = check.IsChecked == true;
            if (!on)
            {
                chart.SetCursors(false, false, 0, 0, 0, 0);
                return;
            }
            double x0 = 0.0, x1 = 1.0, y0 = -1.0, y1 = 1.0;
            if (xs != null && xs.Length >= 4)
            {
                double minX = xs[0], maxX = xs[xs.Length - 1];
                if (maxX < minX) { double tmp = minX; minX = maxX; maxX = tmp; }
                double span = Math.Max(1e-9, maxX - minX);
                x0 = minX + span * 0.25;
                x1 = minX + span * 0.75;
            }
            if (ys != null && ys.Length >= 4)
            {
                double minY = ys[0], maxY = ys[0];
                for (int i = 1; i < ys.Length; i++)
                {
                    if (double.IsNaN(ys[i]) || double.IsInfinity(ys[i])) continue;
                    if (ys[i] < minY) minY = ys[i];
                    if (ys[i] > maxY) maxY = ys[i];
                }
                double spanY = Math.Max(1e-6, maxY - minY);
                y0 = minY + spanY * 0.25;
                y1 = minY + spanY * 0.75;
            }
            chart.SetCursors(true, true, x0, x1, y0, y1);
        }

        private static void UpdateCursorReadout(NativeLinePlot chart, TextBlock label, bool xIsTime)
        {
            if (chart == null || label == null) return;
            double a, b, c, d;
            chart.GetCursorPositions(out a, out b, out c, out d);
            double dx = b - a;
            double dy = d - c;
            if (xIsTime)
            {
                double freq = Math.Abs(dx) > 1e-12 ? (1.0 / Math.Abs(dx)) : 0.0;
                label.Text = string.Format(CultureInfo.InvariantCulture,
                    "A={0}  B={1}  Δt={2} ({3})  |  C={4:F3}  D={5:F3}  ΔY={6:F3}",
                    FormatSiSec(a), FormatSiSec(b), FormatSiSec(dx), FormatSiHz(freq), c, d, dy);
            }
            else
            {
                label.Text = string.Format(CultureInfo.InvariantCulture,
                    "A={0:G4}  B={1:G4}  ΔX={2:G4}  |  C={3:F2}  D={4:F2}  ΔY={5:F2}",
                    a, b, dx, c, d, dy);
            }
        }

        private static void PlotStemSeries(NativeLinePlot chart, int stemLine, int dotLine, double[] xs, double[] ys)
        {
            if (chart == null || xs == null || ys == null) return;
            int n = Math.Min(xs.Length, ys.Length);
            var sx = new double[n * 3];
            var sy = new double[n * 3];
            for (int i = 0; i < n; i++)
            {
                sx[i * 3] = xs[i];
                sx[i * 3 + 1] = xs[i];
                sx[i * 3 + 2] = double.NaN;
                sy[i * 3] = 0.0;
                sy[i * 3 + 1] = ys[i];
                sy[i * 3 + 2] = double.NaN;
            }
            chart.SetGapMode(stemLine, true);
            chart.SetParametricData(stemLine, sx, sy);
            chart.SetParametricData(dotLine, xs, ys);
            chart.SetScatterMode(dotLine, true);
        }

        private static void ExportTwoColumnsCsv(string defaultName, string headerLine, double[] xs, params double[][] cols)
        {
            if (xs == null || xs.Length == 0 || cols == null || cols.Length == 0) return;
            var dlg = new SaveFileDialog
            {
                Title = "Export Chart Data CSV",
                Filter = "CSV File (*.csv)|*.csv",
                FileName = defaultName
            };
            if (dlg.ShowDialog() != true) return;

            var sb = new StringBuilder();
            sb.AppendLine(headerLine);
            for (int i = 0; i < xs.Length; i++)
            {
                sb.Append(xs[i].ToString("G9", CultureInfo.InvariantCulture));
                for (int c = 0; c < cols.Length; c++)
                {
                    double val = (cols[c] != null && i < cols[c].Length) ? cols[c][i] : 0.0;
                    sb.Append(',');
                    sb.Append(val.ToString("G9", CultureInfo.InvariantCulture));
                }
                sb.AppendLine();
            }
            File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
        }

        // ==================================================================
        // TAB 1 UPGRADES: SCHEMATIC, SLIDERS, SWEPT-SINE, NYQUIST/NICHOLS, GHOST
        // ==================================================================
        private void DrawCircuitSchematic()
        {
            if (CircuitSchematicCanvas == null) return;
            Canvas cv = CircuitSchematicCanvas;
            cv.Children.Clear();

            var gridBrush = new SolidColorBrush(Color.FromArgb(26, 130, 160, 200));
            for (int gx = 16; gx < 280; gx += 20)
                AddSchematicLine(cv, gx, 8, gx, 250, gridBrush, 1);
            for (int gy = 16; gy < 250; gy += 20)
                AddSchematicLine(cv, 8, gy, 278, gy, gridBrush, 1);

            var stroke = new SolidColorBrush(Color.FromRgb(190, 205, 225));
            var accent = new SolidColorBrush(Color.FromRgb(0, 210, 224));
            var orange = new SolidColorBrush(Color.FromRgb(255, 148, 48));
            var green = new SolidColorBrush(Color.FromRgb(64, 214, 134));
            var textBrush = new SolidColorBrush(Color.FromRgb(226, 232, 242));

            int activeTab = MainTabs != null ? MainTabs.SelectedIndex : 0;
            if (activeTab == 1 && ActModeCombo != null)
            {
                int m = ActModeCombo.SelectedIndex;
                if (m == 0)
                {
                    var topo = ActTopoCombo != null
                        ? (ActiveCircuitTopology)Math.Max(0, ActTopoCombo.SelectedIndex)
                        : ActiveCircuitTopology.SallenKeyLowPass;
                    double r1 = 1000.0, r2 = 10000.0, c1 = 10e-9, c2 = 10e-9;
                    if (ActR1Box != null) TryParseSi(ActR1Box.Text, out r1);
                    if (ActR2Box != null) TryParseSi(ActR2Box.Text, out r2);
                    if (ActC1Box != null) TryParseSi(ActC1Box.Text, out c1);
                    if (ActC2Box != null) TryParseSi(ActC2Box.Text, out c2);
                    string r1S = FormatSiValue(r1, "Ω");
                    string r2S = FormatSiValue(r2, "Ω");
                    string c1S = FormatSiValue(c1, "F");
                    string c2S = FormatSiValue(c2, "F");

                    if (topo == ActiveCircuitTopology.InvertingAmp)
                    {
                        AddSchematicLabel(cv, 10, 12, "TAB 2 · INVERTING OP-AMP", accent, 10.5);
                        AddSchematicDot(cv, 20, 134, orange);
                        AddSchematicLabel(cv, 10, 112, "Vin", orange, 10);
                        AddSchematicLine(cv, 20, 134, 44, 134, stroke, 2);
                        AddSchematicBox(cv, 44, 122, 54, 24, orange, "R1 " + r1S);
                        AddSchematicLine(cv, 98, 134, 136, 134, stroke, 2);
                        AddSchematicDot(cv, 116, 134, accent);
                        AddSchematicLine(cv, 116, 134, 116, 62, stroke, 2);
                        AddSchematicLine(cv, 116, 62, 136, 62, stroke, 2);
                        AddSchematicBox(cv, 136, 50, 72, 24, green, "R2 " + r2S);
                        AddSchematicLine(cv, 208, 62, 232, 62, stroke, 2);
                        AddSchematicLine(cv, 232, 62, 232, 122, stroke, 2);
                        var tri = new Polygon { Points = new PointCollection { new Point(136, 86), new Point(136, 158), new Point(206, 122) }, Stroke = accent, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromRgb(22, 30, 42)) };
                        cv.Children.Add(tri);
                        AddSchematicLabel(cv, 142, 124, "-", orange, 12);
                        AddSchematicLabel(cv, 142, 101, "+", accent, 12);
                        AddSchematicLine(cv, 112, 110, 136, 110, stroke, 2);
                        AddSchematicLine(cv, 112, 110, 112, 188, stroke, 2);
                        AddSchematicLine(cv, 96, 188, 128, 188, stroke, 2);
                        AddSchematicLabel(cv, 100, 193, "GND", textBrush, 9.5);
                        AddSchematicLine(cv, 206, 122, 256, 122, stroke, 2);
                        AddSchematicDot(cv, 232, 122, green);
                        AddSchematicDot(cv, 256, 122, green);
                        AddSchematicLabel(cv, 232, 100, "Vout", green, 10.5);
                        if (SchematicFormulaText != null)
                            SchematicFormulaText.Text = string.Format(CultureInfo.InvariantCulture,
                                "Inverting Amplifier (G = -{0:F2})\r\nH(s) = -(R2/R1) / (1 + s/ω_cl)\r\nR1={1}, R2={2}", r2 / Math.Max(1.0, r1), r1S, r2S);
                    }
                    else if (topo == ActiveCircuitTopology.NonInvertingAmp)
                    {
                        AddSchematicLabel(cv, 10, 12, "TAB 2 · NON-INVERTING OP-AMP", accent, 10.5);
                        AddSchematicDot(cv, 22, 106, orange);
                        AddSchematicLabel(cv, 10, 84, "Vin", orange, 10);
                        AddSchematicLine(cv, 22, 106, 136, 106, stroke, 2);
                        var tri = new Polygon { Points = new PointCollection { new Point(136, 84), new Point(136, 156), new Point(206, 120) }, Stroke = accent, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromRgb(22, 30, 42)) };
                        cv.Children.Add(tri);
                        AddSchematicLabel(cv, 142, 96, "+", accent, 12);
                        AddSchematicLabel(cv, 142, 124, "-", orange, 12);
                        AddSchematicLine(cv, 112, 134, 136, 134, stroke, 2);
                        AddSchematicDot(cv, 112, 134, orange);
                        AddSchematicLine(cv, 112, 134, 112, 184, stroke, 2);
                        AddSchematicBox(cv, 44, 172, 62, 22, orange, "R1 " + r1S);
                        AddSchematicLine(cv, 24, 183, 44, 183, stroke, 2);
                        AddSchematicLine(cv, 24, 183, 24, 206, stroke, 2);
                        AddSchematicLine(cv, 10, 206, 38, 206, stroke, 2);
                        AddSchematicLabel(cv, 12, 210, "GND", textBrush, 9);
                        AddSchematicLine(cv, 106, 183, 112, 183, stroke, 2);
                        AddSchematicLine(cv, 112, 183, 140, 183, stroke, 2);
                        AddSchematicBox(cv, 140, 172, 66, 22, green, "R2 " + r2S);
                        AddSchematicLine(cv, 206, 183, 232, 183, stroke, 2);
                        AddSchematicLine(cv, 232, 120, 232, 183, stroke, 2);
                        AddSchematicLine(cv, 206, 120, 256, 120, stroke, 2);
                        AddSchematicDot(cv, 256, 120, green);
                        AddSchematicLabel(cv, 232, 98, "Vout", green, 10.5);
                        if (SchematicFormulaText != null)
                            SchematicFormulaText.Text = string.Format(CultureInfo.InvariantCulture,
                                "Non-Inverting Amp (G = 1 + R2/R1 = {0:F2})\r\nZin ≈ ∞ | f_cl = GBWP / G\r\nR1={1}, R2={2}", 1.0 + r2 / Math.Max(1.0, r1), r1S, r2S);
                    }
                    else if (topo == ActiveCircuitTopology.SallenKeyLowPass)
                    {
                        AddSchematicLabel(cv, 10, 12, "TAB 2 · SALLEN-KEY 2nd-ORDER LPF", accent, 10.5);
                        AddSchematicDot(cv, 18, 112, orange);
                        AddSchematicLabel(cv, 10, 92, "Vin", orange, 9.5);
                        AddSchematicLine(cv, 18, 112, 34, 112, stroke, 2);
                        AddSchematicBox(cv, 34, 101, 46, 22, orange, r1S);
                        AddSchematicLine(cv, 80, 112, 96, 112, stroke, 2);
                        AddSchematicDot(cv, 88, 112, accent);
                        AddSchematicLine(cv, 88, 112, 88, 60, stroke, 2);
                        AddSchematicBox(cv, 108, 49, 64, 22, accent, "C1 " + c1S);
                        AddSchematicLine(cv, 88, 60, 108, 60, stroke, 2);
                        AddSchematicLine(cv, 172, 60, 236, 60, stroke, 2);
                        AddSchematicLine(cv, 236, 60, 236, 126, stroke, 2);
                        AddSchematicBox(cv, 96, 101, 46, 22, orange, r2S);
                        AddSchematicLine(cv, 142, 112, 168, 112, stroke, 2);
                        AddSchematicDot(cv, 155, 112, accent);
                        AddSchematicLine(cv, 155, 112, 155, 176, stroke, 2);
                        AddSchematicBox(cv, 124, 176, 62, 22, accent, "C2 " + c2S);
                        AddSchematicLine(cv, 155, 198, 155, 214, stroke, 2);
                        AddSchematicLine(cv, 141, 214, 169, 214, stroke, 2);
                        var tri = new Polygon { Points = new PointCollection { new Point(168, 94), new Point(168, 158), new Point(224, 126) }, Stroke = accent, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromRgb(22, 30, 42)) };
                        cv.Children.Add(tri);
                        AddSchematicLabel(cv, 172, 104, "+", accent, 11);
                        AddSchematicLabel(cv, 172, 130, "-", orange, 11);
                        AddSchematicLine(cv, 156, 140, 168, 140, stroke, 2);
                        AddSchematicLine(cv, 156, 140, 156, 166, stroke, 2);
                        AddSchematicLine(cv, 156, 166, 236, 166, stroke, 2);
                        AddSchematicLine(cv, 236, 126, 236, 166, stroke, 2);
                        AddSchematicLine(cv, 224, 126, 260, 126, stroke, 2);
                        AddSchematicDot(cv, 260, 126, green);
                        AddSchematicLabel(cv, 236, 105, "Vout", green, 10);
                        double fc = 1.0 / (2.0 * Math.PI * Math.Sqrt(Math.Max(1e-24, r1 * r2 * c1 * c2)));
                        if (SchematicFormulaText != null)
                            SchematicFormulaText.Text = string.Format(CultureInfo.InvariantCulture,
                                "Sallen-Key 2nd-Order Low-Pass\r\nfc = 1/(2π√(R1·R2·C1·C2)) = {0}\r\nBootstrap C1->Vout sets Q", FormatSiValue(fc, "Hz"));
                    }
                    else if (topo == ActiveCircuitTopology.SallenKeyHighPass)
                    {
                        AddSchematicLabel(cv, 10, 12, "TAB 2 · SALLEN-KEY 2nd-ORDER HPF", accent, 10.5);
                        AddSchematicDot(cv, 18, 112, orange);
                        AddSchematicLabel(cv, 10, 92, "Vin", orange, 9.5);
                        AddSchematicLine(cv, 18, 112, 34, 112, stroke, 2);
                        AddSchematicBox(cv, 34, 101, 46, 22, accent, c1S);
                        AddSchematicLine(cv, 80, 112, 96, 112, stroke, 2);
                        AddSchematicDot(cv, 88, 112, orange);
                        AddSchematicLine(cv, 88, 112, 88, 60, stroke, 2);
                        AddSchematicBox(cv, 108, 49, 64, 22, orange, "R1 " + r1S);
                        AddSchematicLine(cv, 88, 60, 108, 60, stroke, 2);
                        AddSchematicLine(cv, 172, 60, 236, 60, stroke, 2);
                        AddSchematicLine(cv, 236, 60, 236, 126, stroke, 2);
                        AddSchematicBox(cv, 96, 101, 46, 22, accent, c2S);
                        AddSchematicLine(cv, 142, 112, 168, 112, stroke, 2);
                        AddSchematicDot(cv, 155, 112, orange);
                        AddSchematicLine(cv, 155, 112, 155, 176, stroke, 2);
                        AddSchematicBox(cv, 124, 176, 62, 22, orange, "R2 " + r2S);
                        AddSchematicLine(cv, 155, 198, 155, 214, stroke, 2);
                        AddSchematicLine(cv, 141, 214, 169, 214, stroke, 2);
                        var tri = new Polygon { Points = new PointCollection { new Point(168, 94), new Point(168, 158), new Point(224, 126) }, Stroke = accent, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromRgb(22, 30, 42)) };
                        cv.Children.Add(tri);
                        AddSchematicLabel(cv, 172, 104, "+", accent, 11);
                        AddSchematicLabel(cv, 172, 130, "-", orange, 11);
                        AddSchematicLine(cv, 156, 140, 168, 140, stroke, 2);
                        AddSchematicLine(cv, 156, 140, 156, 166, stroke, 2);
                        AddSchematicLine(cv, 156, 166, 236, 166, stroke, 2);
                        AddSchematicLine(cv, 236, 126, 236, 166, stroke, 2);
                        AddSchematicLine(cv, 224, 126, 260, 126, stroke, 2);
                        AddSchematicDot(cv, 260, 126, green);
                        AddSchematicLabel(cv, 236, 105, "Vout", green, 10);
                        double fc = 1.0 / (2.0 * Math.PI * Math.Sqrt(Math.Max(1e-24, r1 * r2 * c1 * c2)));
                        if (SchematicFormulaText != null)
                            SchematicFormulaText.Text = string.Format(CultureInfo.InvariantCulture,
                                "Sallen-Key 2nd-Order High-Pass\r\nfc = 1/(2π√(R1·R2·C1·C2)) = {0}\r\n+40 dB/dec below fc", FormatSiValue(fc, "Hz"));
                    }
                    else if (topo == ActiveCircuitTopology.ActiveIntegrator)
                    {
                        AddSchematicLabel(cv, 10, 12, "TAB 2 · ACTIVE INVERTING INTEGRATOR", accent, 10.5);
                        AddSchematicDot(cv, 20, 134, orange);
                        AddSchematicLabel(cv, 10, 112, "Vin", orange, 10);
                        AddSchematicLine(cv, 20, 134, 44, 134, stroke, 2);
                        AddSchematicBox(cv, 44, 122, 54, 24, orange, "R1 " + r1S);
                        AddSchematicLine(cv, 98, 134, 136, 134, stroke, 2);
                        AddSchematicDot(cv, 116, 134, accent);
                        AddSchematicLine(cv, 116, 134, 116, 62, stroke, 2);
                        AddSchematicLine(cv, 116, 62, 136, 62, stroke, 2);
                        AddSchematicBox(cv, 136, 50, 72, 24, accent, "C1 " + c1S);
                        AddSchematicLine(cv, 208, 62, 232, 62, stroke, 2);
                        AddSchematicLine(cv, 232, 62, 232, 122, stroke, 2);
                        var tri = new Polygon { Points = new PointCollection { new Point(136, 86), new Point(136, 158), new Point(206, 122) }, Stroke = accent, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromRgb(22, 30, 42)) };
                        cv.Children.Add(tri);
                        AddSchematicLabel(cv, 142, 124, "-", orange, 12);
                        AddSchematicLabel(cv, 142, 101, "+", accent, 12);
                        AddSchematicLine(cv, 112, 110, 136, 110, stroke, 2);
                        AddSchematicLine(cv, 112, 110, 112, 188, stroke, 2);
                        AddSchematicLine(cv, 96, 188, 128, 188, stroke, 2);
                        AddSchematicLabel(cv, 100, 193, "GND", textBrush, 9.5);
                        AddSchematicLine(cv, 206, 122, 256, 122, stroke, 2);
                        AddSchematicDot(cv, 256, 122, green);
                        AddSchematicLabel(cv, 232, 100, "Vout", green, 10.5);
                        if (SchematicFormulaText != null)
                            SchematicFormulaText.Text = string.Format(CultureInfo.InvariantCulture,
                                "Active Integrator (τ = R1·C1 = {0})\r\nVout(t) = -(1/τ) ∫ Vin dt\r\nSquare -> Triangle wave", FormatSiValue(r1 * c1, "s"));
                    }
                    else if (topo == ActiveCircuitTopology.ActiveDifferentiator)
                    {
                        AddSchematicLabel(cv, 10, 12, "TAB 2 · ACTIVE DIFFERENTIATOR", accent, 10.5);
                        AddSchematicDot(cv, 20, 134, orange);
                        AddSchematicLabel(cv, 10, 112, "Vin", orange, 10);
                        AddSchematicLine(cv, 20, 134, 44, 134, stroke, 2);
                        AddSchematicBox(cv, 44, 122, 54, 24, accent, "C1 " + c1S);
                        AddSchematicLine(cv, 98, 134, 136, 134, stroke, 2);
                        AddSchematicDot(cv, 116, 134, accent);
                        AddSchematicLine(cv, 116, 134, 116, 62, stroke, 2);
                        AddSchematicLine(cv, 116, 62, 136, 62, stroke, 2);
                        AddSchematicBox(cv, 136, 50, 72, 24, green, "R2 " + r2S);
                        AddSchematicLine(cv, 208, 62, 232, 62, stroke, 2);
                        AddSchematicLine(cv, 232, 62, 232, 122, stroke, 2);
                        var tri = new Polygon { Points = new PointCollection { new Point(136, 86), new Point(136, 158), new Point(206, 122) }, Stroke = accent, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromRgb(22, 30, 42)) };
                        cv.Children.Add(tri);
                        AddSchematicLabel(cv, 142, 124, "-", orange, 12);
                        AddSchematicLabel(cv, 142, 101, "+", accent, 12);
                        AddSchematicLine(cv, 112, 110, 136, 110, stroke, 2);
                        AddSchematicLine(cv, 112, 110, 112, 188, stroke, 2);
                        AddSchematicLine(cv, 96, 188, 128, 188, stroke, 2);
                        AddSchematicLabel(cv, 100, 193, "GND", textBrush, 9.5);
                        AddSchematicLine(cv, 206, 122, 256, 122, stroke, 2);
                        AddSchematicDot(cv, 256, 122, green);
                        AddSchematicLabel(cv, 232, 100, "Vout", green, 10.5);
                        if (SchematicFormulaText != null)
                            SchematicFormulaText.Text = string.Format(CultureInfo.InvariantCulture,
                                "Active Differentiator (τ = R2·C1 = {0})\r\nVout(t) = -R2·C1 · dVin/dt\r\nTriangle -> Square wave", FormatSiValue(r2 * c1, "s"));
                    }
                    else if (topo == ActiveCircuitTopology.SchmittTrigger)
                    {
                        AddSchematicLabel(cv, 10, 12, "TAB 2 · SCHMITT TRIGGER (HYSTERESIS)", accent, 10.5);
                        AddSchematicDot(cv, 22, 134, orange);
                        AddSchematicLabel(cv, 10, 114, "Vin", orange, 10);
                        AddSchematicLine(cv, 22, 134, 136, 134, stroke, 2);
                        var tri = new Polygon { Points = new PointCollection { new Point(136, 84), new Point(136, 156), new Point(206, 120) }, Stroke = accent, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromRgb(22, 30, 42)) };
                        cv.Children.Add(tri);
                        AddSchematicLabel(cv, 142, 96, "+", green, 12);
                        AddSchematicLabel(cv, 142, 124, "-", orange, 12);
                        // Hysteresis loop glyph inside op-amp
                        AddSchematicLine(cv, 158, 112, 174, 112, accent, 1.5);
                        AddSchematicLine(cv, 174, 112, 174, 128, accent, 1.5);
                        AddSchematicLine(cv, 162, 128, 178, 128, accent, 1.5);
                        AddSchematicLine(cv, 162, 112, 162, 128, accent, 1.5);
                        // Positive feedback to +
                        AddSchematicLine(cv, 116, 106, 136, 106, stroke, 2);
                        AddSchematicLine(cv, 116, 106, 116, 56, stroke, 2);
                        AddSchematicBox(cv, 136, 45, 70, 22, green, "Rf " + r2S);
                        AddSchematicLine(cv, 116, 56, 136, 56, stroke, 2);
                        AddSchematicLine(cv, 206, 56, 232, 56, stroke, 2);
                        AddSchematicLine(cv, 232, 56, 232, 120, stroke, 2);
                        AddSchematicBox(cv, 44, 172, 62, 22, orange, "R1 " + r1S);
                        AddSchematicLine(cv, 106, 183, 116, 183, stroke, 2);
                        AddSchematicLine(cv, 116, 106, 116, 183, stroke, 1.4);
                        AddSchematicLine(cv, 28, 183, 44, 183, stroke, 2);
                        AddSchematicLine(cv, 28, 183, 28, 206, stroke, 2);
                        AddSchematicLine(cv, 14, 206, 42, 206, stroke, 2);
                        AddSchematicLine(cv, 206, 120, 256, 120, stroke, 2);
                        AddSchematicDot(cv, 256, 120, green);
                        AddSchematicLabel(cv, 232, 98, "Vout", green, 10.5);
                        if (SchematicFormulaText != null)
                            SchematicFormulaText.Text = "Schmitt Trigger (Positive Feedback)\r\nVth+ / Vth- = ±Vrail · Hyst\r\nClean noise-immune comparator";
                    }
                    else
                    {
                        AddSchematicLabel(cv, 10, 12, "TAB 2 · CASCADED 2-STAGE RC + BUFFER", accent, 10.5);
                        AddSchematicDot(cv, 18, 112, orange);
                        AddSchematicLabel(cv, 10, 92, "Vin", orange, 9.5);
                        AddSchematicLine(cv, 18, 112, 32, 112, stroke, 2);
                        AddSchematicBox(cv, 32, 101, 46, 22, orange, r1S);
                        AddSchematicLine(cv, 78, 112, 98, 112, stroke, 2);
                        AddSchematicDot(cv, 88, 112, accent);
                        AddSchematicLine(cv, 88, 112, 88, 168, stroke, 2);
                        AddSchematicBox(cv, 62, 168, 52, 22, accent, c1S);
                        AddSchematicLine(cv, 88, 190, 88, 208, stroke, 2);
                        AddSchematicBox(cv, 98, 101, 46, 22, orange, r2S);
                        AddSchematicLine(cv, 144, 112, 174, 112, stroke, 2);
                        AddSchematicDot(cv, 158, 112, accent);
                        AddSchematicLine(cv, 158, 112, 158, 168, stroke, 2);
                        AddSchematicBox(cv, 132, 168, 52, 22, accent, c2S);
                        AddSchematicLine(cv, 158, 190, 158, 208, stroke, 2);
                        AddSchematicLine(cv, 74, 208, 172, 208, stroke, 2);
                        var tri = new Polygon { Points = new PointCollection { new Point(174, 94), new Point(174, 154), new Point(224, 124) }, Stroke = accent, StrokeThickness = 2, Fill = new SolidColorBrush(Color.FromRgb(22, 30, 42)) };
                        cv.Children.Add(tri);
                        AddSchematicLabel(cv, 178, 104, "+", accent, 11);
                        AddSchematicLabel(cv, 178, 128, "-", orange, 11);
                        AddSchematicLine(cv, 166, 138, 174, 138, stroke, 2);
                        AddSchematicLine(cv, 166, 138, 166, 160, stroke, 2);
                        AddSchematicLine(cv, 166, 160, 236, 160, stroke, 2);
                        AddSchematicLine(cv, 236, 124, 236, 160, stroke, 2);
                        AddSchematicLine(cv, 224, 124, 258, 124, stroke, 2);
                        AddSchematicDot(cv, 258, 124, green);
                        AddSchematicLabel(cv, 234, 102, "Vout", green, 10);
                        if (SchematicFormulaText != null)
                            SchematicFormulaText.Text = string.Format(CultureInfo.InvariantCulture,
                                "Cascaded 2-Stage Passive RC + Buffer\r\nLoading term: s(R1C1+R2C2+R1C2)\r\nReal poles (ζ >= 1), -40 dB/dec");
                    }
                }
                else if (m == 1)
                {
                    AddSchematicLabel(cv, 12, 12, "TAB 2 · DIODE / ZENER I-V TRACER", accent, 10.5);
                    AddSchematicDot(cv, 28, 120, orange);
                    AddSchematicLabel(cv, 12, 98, "Vsweep", orange, 10);
                    AddSchematicLine(cv, 28, 120, 74, 120, stroke, 2);
                    AddSchematicBox(cv, 74, 108, 52, 24, orange, "R_s");
                    AddSchematicLine(cv, 126, 120, 172, 120, stroke, 2);
                    var diode = new Polygon
                    {
                        Points = new PointCollection { new Point(172, 102), new Point(172, 138), new Point(204, 120) },
                        Stroke = accent, StrokeThickness = 2, Fill = accent
                    };
                    cv.Children.Add(diode);
                    AddSchematicLine(cv, 204, 100, 204, 140, accent, 2.5);
                    AddSchematicLine(cv, 204, 120, 244, 120, stroke, 2);
                    AddSchematicLine(cv, 244, 120, 244, 176, stroke, 2);
                    AddSchematicLine(cv, 228, 176, 260, 176, stroke, 2);
                    AddSchematicLabel(cv, 232, 182, "GND", textBrush, 9.5);
                    if (SchematicFormulaText != null)
                        SchematicFormulaText.Text = "Shockley + Zener Model\r\nI = Is·(exp(Vd / n·Vt) - 1)\r\nVt = kT/q ≈ 25.85 mV @ 25°C";
                }
                else if (m == 2)
                {
                    AddSchematicLabel(cv, 12, 12, "TAB 2 · PWM-TO-ANALOG RC DAC", accent, 10.5);
                    AddSchematicBox(cv, 16, 104, 62, 32, orange, "STM32 PWM");
                    AddSchematicLine(cv, 78, 120, 112, 120, stroke, 2);
                    AddSchematicBox(cv, 112, 108, 52, 24, orange, "R_filt");
                    AddSchematicLine(cv, 164, 120, 206, 120, stroke, 2);
                    AddSchematicDot(cv, 206, 120, accent);
                    AddSchematicLine(cv, 206, 120, 206, 148, stroke, 2);
                    AddSchematicLine(cv, 190, 148, 222, 148, accent, 3);
                    AddSchematicLine(cv, 190, 156, 222, 156, accent, 3);
                    AddSchematicLine(cv, 206, 156, 206, 190, stroke, 2);
                    AddSchematicLine(cv, 190, 190, 222, 190, stroke, 2);
                    AddSchematicLabel(cv, 228, 144, "C_filt", accent, 10);
                    AddSchematicLine(cv, 206, 120, 254, 120, stroke, 2);
                    AddSchematicDot(cv, 254, 120, green);
                    AddSchematicLabel(cv, 226, 98, "V_dac", green, 10.5);
                    if (SchematicFormulaText != null)
                        SchematicFormulaText.Text = "PWM-DAC Reconstruction\r\nV_dc = Duty · Vdd\r\nRipple ΔVpp ≈ Vdd / (8·f_pwm·R·C)";
                }
                else
                {
                    AddSchematicLabel(cv, 12, 12, "TAB 2 · BJT / MOSFET CURVE TRACER", accent, 10.5);
                    AddSchematicCircle(cv, 120, 90, 32, accent);
                    AddSchematicLine(cv, 120, 62, 120, 180, stroke, 2);
                    AddSchematicLine(cv, 44, 120, 120, 120, orange, 2);
                    AddSchematicLabel(cv, 20, 102, "Ib/Vgs", orange, 10);
                    AddSchematicLine(cv, 152, 56, 152, 92, green, 2);
                    AddSchematicLabel(cv, 160, 62, "Ic/Id -> Vce/Vds", green, 10);
                    AddSchematicLine(cv, 152, 150, 152, 192, stroke, 2);
                    AddSchematicLine(cv, 136, 192, 168, 192, stroke, 2);
                    AddSchematicLabel(cv, 140, 196, "GND", textBrush, 9.5);
                    if (SchematicFormulaText != null)
                        SchematicFormulaText.Text = "Active Transistor Output\r\nBJT: Ic = β·Ib·(1 + Vce/Va)\r\nMOSFET: Id = ½μCox(W/L)(Vgs-Vth)²";
                }
                return;
            }

            if (activeTab == 2)
            {
                var plant = CtrlPlantCombo != null
                    ? (ControlPlantPreset)Math.Max(0, CtrlPlantCombo.SelectedIndex)
                    : ControlPlantPreset.SecondOrderRlc;
                var loopKind = CtrlLoopKindCombo != null
                    ? (ControlLoopKind)Math.Max(0, CtrlLoopKindCombo.SelectedIndex)
                    : ControlLoopKind.Pid;

                AddSchematicLabel(cv, 10, 12, "TAB 3 · CLOSED-LOOP CONTROL MODEL", accent, 10.5);

                // Input r(t)
                AddSchematicDot(cv, 18, 108, orange);
                AddSchematicLabel(cv, 10, 86, "r(t)", orange, 10);
                AddSchematicLine(cv, 18, 108, 46, 108, stroke, 2);

                // Summing junction
                AddSchematicCircle(cv, 46, 94, 28, accent);
                AddSchematicLabel(cv, 54, 98, "Σ", accent, 13);
                AddSchematicLabel(cv, 36, 92, "+", green, 10);
                AddSchematicLabel(cv, 62, 122, "-", orange, 10.5);
                AddSchematicLine(cv, 74, 108, 92, 108, stroke, 2);

                // Controller block C(s) / C(z)
                string ctrlLbl = loopKind == ControlLoopKind.Proportional ? "P (Kp)"
                    : loopKind == ControlLoopKind.Pi ? "PI (s)"
                    : loopKind == ControlLoopKind.Pd ? "PD (s)"
                    : loopKind == ControlLoopKind.LeadLag ? "Lead-Lag"
                    : "PID C(s)/C(z)";
                AddSchematicBox(cv, 92, 92, 66, 32, orange, ctrlLbl);
                AddSchematicLine(cv, 158, 108, 180, 108, stroke, 2);
                AddSchematicLabel(cv, 162, 88, "u", textBrush, 9.5);

                // Plant block G(s)
                string plantShort = plant == ControlPlantPreset.FirstOrderRc ? "RC 1st"
                    : plant == ControlPlantPreset.SecondOrderRlc ? "RLC ωn,ζ"
                    : plant == ControlPlantPreset.DcServoPosition ? "DC Servo"
                    : plant == ControlPlantPreset.DcMotorSpeed ? "DC Motor"
                    : plant == ControlPlantPreset.ThermalLagProcess ? "Thermal τ"
                    : plant == ControlPlantPreset.UnstableMagneticLev ? "MagLev"
                    : "Custom G(s)";
                AddSchematicBox(cv, 180, 92, 66, 32, accent, plantShort);
                AddSchematicLine(cv, 246, 108, 268, 108, stroke, 2);
                AddSchematicDot(cv, 256, 108, green);
                AddSchematicDot(cv, 268, 108, green);
                AddSchematicLabel(cv, 244, 86, "y(t)", green, 10);

                // Negative feedback path + ZOH comparison indicator
                AddSchematicLine(cv, 256, 108, 256, 182, stroke, 2);
                AddSchematicLine(cv, 256, 182, 60, 182, stroke, 2);
                AddSchematicLine(cv, 60, 182, 60, 122, stroke, 2);
                AddSchematicBox(cv, 122, 170, 74, 22, green, "H=1 | ZOH Ts");

                if (SchematicFormulaText != null)
                {
                    string plantEq = plant == ControlPlantPreset.FirstOrderRc ? "G(s) = K / (τs + 1)"
                        : plant == ControlPlantPreset.SecondOrderRlc ? "G(s) = K·ωn² / (s² + 2ζωn·s + ωn²)"
                        : plant == ControlPlantPreset.DcServoPosition ? "G(s) = K / (s·(τs + 1))"
                        : plant == ControlPlantPreset.DcMotorSpeed ? "G(s) = K / (τs + 1)"
                        : plant == ControlPlantPreset.ThermalLagProcess ? "G(s) = K / ((τs+1)(0.5τs+1))"
                        : plant == ControlPlantPreset.UnstableMagneticLev ? "G(s) = K / (s² - ωn²) [RHP pole]"
                        : "G(s) = Num(s) / Den(s)";
                    SchematicFormulaText.Text = string.Format(CultureInfo.InvariantCulture,
                        "Plant: {0}\r\nCtrl : {1} (Kp={2}, Ki={3}, Kd={4})\r\nCL Poles = Roots(1 + C·G = 0)",
                        plantEq, ctrlLbl,
                        CtrlKpBox != null ? CtrlKpBox.Text : "2.5",
                        CtrlKiBox != null ? CtrlKiBox.Text : "8.0",
                        CtrlKdBox != null ? CtrlKdBox.Text : "0.15");
                }
                return;
            }

            if (_lastCircuitSpec == null) return;
            CircuitSpec s = _lastCircuitSpec;

            AddSchematicLabel(cv, 12, 12, "TAB 1 · " + s.Topology.ToString().ToUpperInvariant(), accent, 10.5);

            double yMid = 104.0;
            // Vin node
            AddSchematicLabel(cv, 12, yMid - 28, "DAC -> Vin (CH1)", orange, 10.5);
            AddSchematicDot(cv, 24, yMid, orange);
            AddSchematicLine(cv, 24, yMid, 58, yMid, stroke, 2);

            // Series R
            AddSchematicBox(cv, 58, yMid - 13, 66, 26, orange, "R=" + FormatSiValue(s.ROhms, "Ω"));
            AddSchematicLine(cv, 124, yMid, 160, yMid, stroke, 2);

            if (s.Topology == CircuitTopology.RcSeries)
            {
                AddSchematicDot(cv, 160, yMid, accent);
                AddSchematicLine(cv, 160, yMid, 160, yMid + 32, stroke, 2);
                AddSchematicLine(cv, 142, yMid + 32, 178, yMid + 32, accent, 3);
                AddSchematicLine(cv, 142, yMid + 41, 178, yMid + 41, accent, 3);
                AddSchematicLine(cv, 160, yMid + 41, 160, 196, stroke, 2);
                AddSchematicLine(cv, 144, 196, 176, 196, stroke, 2);
                AddSchematicLabel(cv, 184, yMid + 28, "C=" + FormatSiValue(s.CFarads, "F"), accent, 10.5);
                AddSchematicLabel(cv, 148, 202, "GND", textBrush, 9.5);
                AddSchematicLine(cv, 160, yMid, 242, yMid, stroke, 2);
                AddSchematicDot(cv, 242, yMid, green);
                AddSchematicLabel(cv, 198, yMid - 28, "Vout (CH2)", green, 10.5);
                AddSchematicLabel(cv, 198, yMid + 6, s.OutputNode.ToString(), textBrush, 9.5);
            }
            else if (s.Topology == CircuitTopology.RlSeries)
            {
                AddSchematicDot(cv, 160, yMid, accent);
                AddSchematicBox(cv, 130, yMid + 26, 62, 26, accent, "L=" + FormatSiValue(s.LHenries, "H"));
                AddSchematicLine(cv, 160, yMid, 160, yMid + 26, stroke, 2);
                AddSchematicLine(cv, 160, yMid + 52, 160, 196, stroke, 2);
                AddSchematicLine(cv, 144, 196, 176, 196, stroke, 2);
                AddSchematicLabel(cv, 148, 202, "GND", textBrush, 9.5);
                AddSchematicLine(cv, 160, yMid, 242, yMid, stroke, 2);
                AddSchematicDot(cv, 242, yMid, green);
                AddSchematicLabel(cv, 198, yMid - 28, "Vout (CH2)", green, 10.5);
                AddSchematicLabel(cv, 198, yMid + 6, s.OutputNode.ToString(), textBrush, 9.5);
            }
            else if (s.Topology == CircuitTopology.RlcSeries)
            {
                AddSchematicBox(cv, 144, yMid - 13, 66, 26, accent, "L=" + FormatSiValue(s.LHenries, "H"));
                AddSchematicLine(cv, 210, yMid, 232, yMid, stroke, 2);
                AddSchematicDot(cv, 232, yMid, accent);
                AddSchematicLine(cv, 232, yMid, 232, yMid + 32, stroke, 2);
                AddSchematicLine(cv, 216, yMid + 32, 248, yMid + 32, accent, 3);
                AddSchematicLine(cv, 216, yMid + 41, 248, yMid + 41, accent, 3);
                AddSchematicLine(cv, 232, yMid + 41, 232, 196, stroke, 2);
                AddSchematicLine(cv, 216, 196, 248, 196, stroke, 2);
                AddSchematicLabel(cv, 162, yMid + 28, "C=" + FormatSiValue(s.CFarads, "F"), accent, 10.5);
                AddSchematicLabel(cv, 220, 202, "GND", textBrush, 9.5);
                AddSchematicLine(cv, 232, yMid, 266, yMid, stroke, 2);
                AddSchematicDot(cv, 266, yMid, green);
                AddSchematicLabel(cv, 206, yMid - 34, "Vout (CH2)", green, 10.5);
            }
            else
            {
                AddSchematicDot(cv, 152, yMid, accent);
                AddSchematicLine(cv, 152, yMid, 220, yMid, stroke, 2);
                AddSchematicBox(cv, 124, yMid + 26, 58, 26, accent, "L=" + FormatSiValue(s.LHenries, "H"));
                AddSchematicLine(cv, 152, yMid, 152, yMid + 26, stroke, 2);
                AddSchematicLine(cv, 152, yMid + 52, 152, 196, stroke, 2);
                AddSchematicLine(cv, 220, yMid, 220, yMid + 32, stroke, 2);
                AddSchematicLine(cv, 204, yMid + 32, 236, yMid + 32, accent, 3);
                AddSchematicLine(cv, 204, yMid + 41, 236, yMid + 41, accent, 3);
                AddSchematicLine(cv, 220, yMid + 41, 220, 196, stroke, 2);
                AddSchematicLine(cv, 138, 196, 236, 196, stroke, 2);
                AddSchematicLabel(cv, 178, yMid + 62, "C=" + FormatSiValue(s.CFarads, "F"), accent, 10.5);
                AddSchematicLabel(cv, 176, 202, "GND", textBrush, 9.5);
                AddSchematicLine(cv, 220, yMid, 264, yMid, stroke, 2);
                AddSchematicDot(cv, 264, yMid, green);
                AddSchematicLabel(cv, 208, yMid - 30, "Vout (CH2)", green, 10.5);
            }

            if (SchematicFormulaText != null)
            {
                SchematicFormulaText.Text = string.Format(CultureInfo.InvariantCulture,
                    "fc / f0 = {0}\r\nτ = {1} | Q = {2:F3}\r\nOutput Node: {3}",
                    FormatSiValue(s.CutoffOrResonanceHz, "Hz"),
                    FormatSiValue(s.TauSeconds, "s"),
                    s.QualityFactor,
                    s.OutputNode);
            }
        }

        private static void AddSchematicCircle(Canvas cv, double x, double y, double size, Brush stroke)
        {
            var e = new Ellipse { Width = size, Height = size, Stroke = stroke, StrokeThickness = 2 };
            Canvas.SetLeft(e, x);
            Canvas.SetTop(e, y);
            cv.Children.Add(e);
        }

        private static void AddSchematicLine(Canvas cv, double x1, double y1, double x2, double y2, Brush b, double w)
        {
            cv.Children.Add(new Line { X1 = x1, Y1 = y1, X2 = x2, Y2 = y2, Stroke = b, StrokeThickness = w });
        }

        private static void AddSchematicDot(Canvas cv, double cx, double cy, Brush b)
        {
            var e = new Ellipse { Width = 7, Height = 7, Fill = b };
            Canvas.SetLeft(e, cx - 3.5);
            Canvas.SetTop(e, cy - 3.5);
            cv.Children.Add(e);
        }

        private static void AddSchematicBox(Canvas cv, double x, double y, double w, double h, Brush border, string text)
        {
            var r = new Rectangle
            {
                Width = w,
                Height = h,
                Stroke = border,
                StrokeThickness = 1.5,
                RadiusX = 3,
                RadiusY = 3,
                Fill = new SolidColorBrush(Color.FromRgb(28, 32, 42))
            };
            Canvas.SetLeft(r, x);
            Canvas.SetTop(r, y);
            cv.Children.Add(r);
            AddSchematicLabel(cv, x + 4, y + 3, text, border, 9.5);
        }

        private static void AddSchematicLabel(Canvas cv, double x, double y, string text, Brush b, double size)
        {
            var tb = new TextBlock { Text = text, Foreground = b, FontSize = size, FontFamily = new FontFamily("Consolas") };
            Canvas.SetLeft(tb, x);
            Canvas.SetTop(tb, y);
            cv.Children.Add(tb);
        }

        private static string FormatSiValue(double v, string unit)
        {
            double a = Math.Abs(v);
            if (a >= 1e3) return (v / 1e3).ToString("0.##", CultureInfo.InvariantCulture) + "k" + unit;
            if (a >= 1.0) return v.ToString("0.##", CultureInfo.InvariantCulture) + unit;
            if (a >= 1e-3) return (v * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + "m" + unit;
            if (a >= 1e-6) return (v * 1e6).ToString("0.##", CultureInfo.InvariantCulture) + "u" + unit;
            if (a >= 1e-9) return (v * 1e9).ToString("0.##", CultureInfo.InvariantCulture) + "n" + unit;
            return (v * 1e12).ToString("0.##", CultureInfo.InvariantCulture) + "p" + unit;
        }

        private void OnCircuitLiveSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || _suppressUiSync) return;
            _suppressUiSync = true;
            try
            {
                if (ReferenceEquals(sender, CircuitRSlider))
                    CircuitRBox.Text = FormatSiValue(CircuitRSlider.Value, "");
                else if (ReferenceEquals(sender, CircuitLSlider))
                    CircuitLBox.Text = FormatSiValue(CircuitLSlider.Value, "");
                else if (ReferenceEquals(sender, CircuitCSlider))
                    CircuitCBox.Text = FormatSiValue(CircuitCSlider.Value, "");
            }
            finally { _suppressUiSync = false; }

            if (CircuitAutoLiveCheck != null && CircuitAutoLiveCheck.IsChecked == true)
                RunCircuitSimulation();
        }

        private void OnCircuitCursorsToggled(object sender, RoutedEventArgs e)
        {
            if (_lastCircuitSim == null) return;
            ToggleChartCursors(CircuitTimeChart, CircuitCursorsCheck, _lastCircuitSim.TimeSeconds, _lastCircuitSim.OutputVolts);
            if (CircuitCursorsCheck.IsChecked == true)
                UpdateCursorReadout(CircuitTimeChart, CircuitCursorReadout, true);
            else
                CircuitCursorReadout.Text = "■ Vin  ■ Vout  ■ Hardware  --- Ghost";
        }

        private void OnPinCircuitGhost(object sender, RoutedEventArgs e)
        {
            if (_lastCircuitSim == null || _lastCircuitBode == null) return;
            _circuitTimeGhostX = (double[])_lastCircuitSim.TimeSeconds.Clone();
            _circuitTimeGhostY = (double[])_lastCircuitSim.OutputVolts.Clone();

            int n = _lastCircuitBode.FrequenciesHz.Length;
            _circuitBodeGhostX = new double[n];
            for (int i = 0; i < n; i++) _circuitBodeGhostX[i] = Math.Log10(_lastCircuitBode.FrequenciesHz[i]);
            bool ph = CircuitBodeModeCombo != null && CircuitBodeModeCombo.SelectedIndex == 1;
            _circuitBodeGhostY = (double[])(ph ? _lastCircuitBode.PhaseDeg : _lastCircuitBode.MagnitudeDb).Clone();

            CircuitTimeChart.SetParametricData(4, _circuitTimeGhostX, _circuitTimeGhostY);
            CircuitBodeChart.SetParametricData(4, _circuitBodeGhostX, _circuitBodeGhostY);
            GlobalHintText.Text = "Tab 1 reference ghost trace pinned (dashed gray Line4).";
        }

        private void OnExportCircuitCsv(object sender, RoutedEventArgs e)
        {
            if (_lastCircuitSim == null) return;
            ExportTwoColumnsCsv("circuit_sim.csv", "time_s,vin_v,vout_v",
                _lastCircuitSim.TimeSeconds, _lastCircuitSim.InputVolts, _lastCircuitSim.OutputVolts);
        }

        private void OnRunHardwareSweptSine(object sender, RoutedEventArgs e)
        {
            if (_sweptSineBusy)
            {
                _sweptSineCancelRequested = true;
                HilSweptSineBtn.IsEnabled = false;
                HilSweptSineBtn.Content = "Stopping…";
                HilStatusText.Text = "Swept-Sine cancellation requested; the current point will finish before the DAC STOP.";
                return;
            }
            if (_sweptSineActiveDacCh >= 0)
            {
                EnfDevice recoveryBoard = BoardSession.Device;
                if (recoveryBoard == null)
                {
                    HilStatusText.Text = "Swept-Sine DAC state is unknown; reconnect the board before retrying STOP.";
                    return;
                }
                int recoveryCh = _sweptSineActiveDacCh;
                HilSweptSineBtn.IsEnabled = false;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string stopResult;
                    bool stopped = StopSharedDspDacOutput(recoveryBoard, recoveryCh, _sweepDacLease, out stopResult);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (stopped) _sweptSineActiveDacCh = -1;
                        HilSweptSineBtn.Content = stopped ? "Swept-Sine Bode (HW)" : "Retry DAC STOP";
                        HilSweptSineBtn.IsEnabled = true;
                        HilStatusText.Text = stopResult;
                    }));
                });
                return;
            }
            if (!EnsureAnalogHardwareAccess("Hardware swept-sine HIL") || _lastCircuitSpec == null) return;
            EnfDevice board = BoardSession.Device;
            if (board == null)
            {
                HilStatusText.Text = "Swept-Sine HW Bode requires a connected STM32 board + running 2-Ch Oscilloscope.";
                return;
            }
            CircuitSpec spec = _lastCircuitSpec;
            double vref = 3.3;
            double.TryParse(HilVrefBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out vref);
            if (vref < 0.5) vref = 3.3;
            int dacCh = HilDacPinCombo != null ? HilDacPinCombo.SelectedIndex : 0;
            if (dacCh < 0 || dacCh > 1)
            {
                HilStatusText.Text = "Swept-Sine refused: select DAC1 or DAC2.";
                return;
            }
            int vinCh = HilVinChCombo != null ? HilVinChCombo.SelectedIndex : 0;
            int voutCh = HilScopeChCombo != null ? HilScopeChCombo.SelectedIndex : 1;
            ScopeTapRunHeader initialHdr = ScopeTapHub.Current;
            if (initialHdr == null || !initialHdr.Running || initialHdr.Channels < 2
                || vinCh < 0 || voutCh < 0 || vinCh == voutCh
                || vinCh >= ScopeTapHub.Channels.Length || voutCh >= ScopeTapHub.Channels.Length
                || !SignalLabDacPlanner.IsHardwareChannelSupported(board.Capabilities, dacCh))
            {
                HilStatusText.Text = "Swept-Sine refused: running two-channel Scope, distinct Vin/Vout, and supported DAC required.";
                return;
            }

            string leaseRefusal;
            if (!TryAcquireSharedDspDacLease(dacCh, _sweepDacLease, "Hardware swept-sine HIL", out leaseRefusal))
            {
                HilStatusText.Text = leaseRefusal;
                return;
            }
            bool usePlanarSweep = ScopeTapHub.IsPlanarFftActiveFor(initialHdr);
            if (!usePlanarSweep) EnsureScopeTapSubscribed();

            _sweptSineBusy = true;
            _sweptSineCancelRequested = false;
            _sweptSineActiveDacCh = dacCh;
            HilSweptSineBtn.Content = "Cancel Swept-Sine";
            HilSweptSineBtn.IsEnabled = true;
            HilStatusText.Text = "Running 12-point hardware Swept-Sine Lock-In Bode… click again to cancel.";

            ThreadPool.QueueUserWorkItem(delegate
            {
                var pts = new List<SweptSinePoint>();
                int rejected = 0;
                bool commandAttempted = false;
                string statusMsg = "Swept-Sine stopped before measurement.";
                try
                {
                    double fCenter = Math.Max(50.0, spec.CutoffOrResonanceHz);
                    double fMin = Math.Max(20.0, fCenter * 0.1);
                    double fMax = Math.Min(20000.0, fCenter * 6.0);
                    CalTable cal = BoardSession.ActiveCalibration;
                    const int steps = 12;

                    for (int k = 0; k < steps; k++)
                    {
                        if (_sweptSineCancelRequested)
                        {
                            statusMsg = "Swept-Sine cancelled (" + pts.Count + " points).";
                            break;
                        }
                        double f = fMin * Math.Pow(fMax / fMin, (double)k / (steps - 1));
                        var recipe = new SignalRecipe
                        {
                            SampleRateHz = Math.Max(48000.0, Math.Min(500000.0, f * 64.0)),
                            DcOffset = 1.4,
                            Kind = SignalRecipeKind.Tones,
                            Tones = new List<ToneRecipe> { new ToneRecipe { FrequencyHz = f, Amplitude = 1.0, Shape = WaveShape.Sine } }
                        };
                        SignalLabDacPlan plan = SignalLabDacPlanner.PlanWithMath(
                            recipe, SignalLabDacRoute.ChannelA, SignalLabMathOp.Sum, 512, vref, false, true,
                            SignalLabDacPlanner.DefaultTimclkHz, cal.FindDac(dacCh));
                        if (!plan.Ok)
                        {
                            statusMsg = "Swept-Sine partial: point " + (k + 1) + " plan refused — " + plan.Refusal;
                            break;
                        }

                        ScopeTapRunHeader startHdr = ScopeTapHub.Current;
                        if (startHdr == null || !startHdr.Running || startHdr.RunId <= 0 || startHdr.SampleRateHz <= 0.0)
                        {
                            statusMsg = "Swept-Sine aborted: Oscilloscope stream stopped.";
                            break;
                        }
                        bool stepPlanar = ScopeTapHub.IsPlanarFftActiveFor(startHdr);
                        long endBeforePlanar = 0;
                        if (stepPlanar)
                        {
                            double[][] preSlots;
                            double preFs;
                            string preRefusal;
                            ScopeTapHub.TrySnapshotPlanarMso(startHdr, 64, out preSlots, out preFs, out endBeforePlanar, out preRefusal);
                        }
                        long endBeforeIn = stepPlanar ? endBeforePlanar : ScopeTapHub.Channels[vinCh].Written;
                        long endBeforeOut = stepPlanar ? endBeforePlanar : ScopeTapHub.Channels[voutCh].Written;

                        commandAttempted = true;
                        EnfDacEcho echo = SendSharedDspDacWaveform(board, dacCh, _sweepDacLease,
                            plan.Codes, plan.ClockPlan.Psc, plan.ClockPlan.Arr, plan.TargetLoopHz);
                        if (!echo.Running || echo.Received != plan.Codes.Length
                            || echo.Points != plan.Codes.Length || echo.Psc != plan.ClockPlan.Psc
                            || echo.Arr != plan.ClockPlan.Arr)
                        {
                            statusMsg = "Swept-Sine partial: point " + (k + 1) + " DAC ACK mismatch; output state unknown.";
                            break;
                        }
                        double actualStimHz = plan.ClockPlan.Fout;
                        int settleMs = Math.Max(180, Math.Min(450, (int)Math.Ceiling(1000.0 * 6.0 / Math.Max(20.0, actualStimHz))));
                        Thread.Sleep(settleMs);

                        ScopeTapRunHeader hdr = ScopeTapHub.Current;
                        if (hdr != null && ReferenceEquals(hdr, startHdr) && hdr.Running
                            && hdr.SampleRateHz > 0.0)
                        {
                            if (ScopeTapHub.IsPlanarFftActiveFor(hdr))
                            {
                                double[][] planarSlots;
                                double planarFs;
                                long planarEnd;
                                string planarRefusal;
                                if (ScopeTapHub.TrySnapshotPlanarMso(hdr, 4096, out planarSlots, out planarFs, out planarEnd, out planarRefusal)
                                    && planarSlots != null && vinCh < planarSlots.Length && voutCh < planarSlots.Length
                                    && planarSlots[vinCh] != null && planarSlots[voutCh] != null
                                    && planarEnd > endBeforeIn && ReferenceEquals(hdr, ScopeTapHub.Current))
                                {
                                    int n = Math.Min(planarSlots[vinCh].Length, planarSlots[voutCh].Length);
                                    if (n >= 128)
                                    {
                                        double[] sIn = planarSlots[vinCh].Length == n ? planarSlots[vinCh] : new double[n];
                                        double[] sOut = planarSlots[voutCh].Length == n ? planarSlots[voutCh] : new double[n];
                                        if (sIn.Length != planarSlots[vinCh].Length) Array.Copy(planarSlots[vinCh], planarSlots[vinCh].Length - n, sIn, 0, n);
                                        if (sOut.Length != planarSlots[voutCh].Length) Array.Copy(planarSlots[voutCh], planarSlots[voutCh].Length - n, sOut, 0, n);
                                        pts.Add(AnalogActiveLabEngine.AnalyzeSweptSineLockIn(sIn, sOut, planarFs, actualStimHz));
                                    }
                                    else rejected++;
                                }
                                else rejected++;
                            }
                            else
                            {
                                var bufIn = new double[4096];
                                var bufOut = new double[4096];
                                long endIn, verIn, epIn, endOut, verOut, epOut;
                                object winIn, winOut;
                                int gotIn = ScopeTapHub.Channels[vinCh].SnapshotLatestForMeasurement(
                                    bufIn, hdr, out endIn, out winIn, out verIn, out epIn);
                                int gotOut = ScopeTapHub.Channels[voutCh].SnapshotLatestForMeasurement(
                                    bufOut, hdr, out endOut, out winOut, out verOut, out epOut);
                                int n = Math.Min(gotIn, gotOut);
                                if (n >= 128 && epIn == epOut && endIn == endOut
                                    && Equals(winIn, winOut) && endIn > endBeforeIn
                                    && endOut > endBeforeOut
                                    && ScopeTapHub.Channels[vinCh].IsMsoSnapshotCurrent(verIn)
                                    && ScopeTapHub.Channels[voutCh].IsMsoSnapshotCurrent(verOut)
                                    && ReferenceEquals(hdr, ScopeTapHub.Current))
                                {
                                    var sIn = new double[n];
                                    var sOut = new double[n];
                                    Array.Copy(bufIn, gotIn - n, sIn, 0, n);
                                    Array.Copy(bufOut, gotOut - n, sOut, 0, n);
                                    pts.Add(AnalogActiveLabEngine.AnalyzeSweptSineLockIn(sIn, sOut, hdr.SampleRateHz, actualStimHz));
                                }
                                else rejected++;
                            }
                        }
                        else rejected++;
                    }
                    if (!_sweptSineCancelRequested && rejected > 0)
                        statusMsg = "HW Swept-Sine partial: " + pts.Count + "/12 software-paired points; "
                            + rejected + " rejected (stale/unequal Scope windows). Physical phase alignment unverified.";
                    else if (!_sweptSineCancelRequested && pts.Count == 12)
                        statusMsg = "HW Swept-Sine: 12/12 software-paired points (physical phase alignment unverified).";
                }
                catch (Exception ex)
                {
                    statusMsg = "Swept-Sine failed: " + ex.Message;
                }
                finally
                {
                    bool stopped = false;
                    string stopResult = null;
                    if (commandAttempted)
                    {
                        try
                        {
                            stopped = StopSharedDspDacOutput(board, dacCh, _sweepDacLease, out stopResult);
                        }
                        catch (Exception ex)
                        {
                            stopResult = "DAC" + (dacCh + 1) + " STOP failed; output state UNKNOWN: " + ex.Message;
                        }
                    }
                    else
                    {
                        ReleaseSharedDspDacLeaseIfIdle(dacCh, _sweepDacLease);
                        stopped = true;
                        stopResult = "No DAC waveform was uploaded; STOP was not needed.";
                    }
                    _sweptSineActiveDacCh = stopped ? -1 : dacCh;
                    if (!string.IsNullOrWhiteSpace(stopResult)) statusMsg += " | " + stopResult;
                }

                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _sweptSineBusy = false;
                    ReleaseScopeTapSubscriptionIfUnused();
                    HilSweptSineBtn.Content = _sweptSineActiveDacCh >= 0
                        ? "Retry DAC STOP" : "Swept-Sine Bode (HW)";
                    HilSweptSineBtn.IsEnabled = true;
                    // No-reference bins are not zero-gain DUT measurements.
                    int skipped = pts.RemoveAll(p => double.IsNaN(p.MagDb)
                        || double.IsInfinity(p.MagDb) || double.IsNaN(p.PhaseDeg)
                        || double.IsInfinity(p.PhaseDeg));
                    _sweptSinePoints = pts;
                    HilStatusText.Text = statusMsg + (skipped > 0
                        ? " | " + skipped + " no-reference bin(s) excluded" : "");
                    if (pts.Count >= 2)
                    {
                        var fArr = new double[pts.Count];
                        var mArr = new double[pts.Count];
                        var pArr = new double[pts.Count];
                        for (int i = 0; i < pts.Count; i++)
                        {
                            fArr[i] = pts[i].FreqHz;
                            mArr[i] = pts[i].MagDb;
                            pArr[i] = pts[i].PhaseDeg;
                        }
                        _lastMeasuredBode = new MeasuredBodeResult
                        {
                            FrequenciesHz = fArr,
                            MagnitudeDb = mArr,
                            PhaseDeg = pArr,
                            FramesAveraged = pts.Count
                        };
                        RenderCircuitBode();
                    }
                }));
            });
        }

        // ==================================================================
        // TAB 2: ACTIVE ANALOG (OP-AMP), DIODE I-V & PWM-TO-ANALOG
        // ==================================================================
        private void OnActModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || ActModeCombo == null) return;
            int idx = ActModeCombo.SelectedIndex;
            ActOpAmpGroup.Visibility = idx == 0 ? Visibility.Visible : Visibility.Collapsed;
            ActDiodeGroup.Visibility = idx == 1 ? Visibility.Visible : Visibility.Collapsed;
            ActPwmGroup.Visibility = idx == 2 ? Visibility.Visible : Visibility.Collapsed;
            ActTransistorGroup.Visibility = idx == 3 ? Visibility.Visible : Visibility.Collapsed;
            RunActiveLab();
        }

        private void OnActTransistorKindChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || ActTrKindCombo == null) return;
            bool isMos = ActTrKindCombo.SelectedIndex >= 2;
            _suppressUiSync = true;
            try
            {
                if (ActTrStepLabel != null)
                    ActTrStepLabel.Text = isMos ? "Vgs Min/Max (V):" : "Ib Min/Max (µA):";
                if (ActTrStepMinBox != null && ActTrStepMaxBox != null)
                {
                    if (!isMos) { ActTrStepMinBox.Text = "10"; ActTrStepMaxBox.Text = "50"; }
                    else if (ActTrKindCombo.SelectedIndex == 2) { ActTrStepMinBox.Text = "2.2"; ActTrStepMaxBox.Text = "4.2"; }
                    else { ActTrStepMinBox.Text = "1.8"; ActTrStepMaxBox.Text = "3.4"; }
                }
            }
            finally { _suppressUiSync = false; }
            if (ActModeCombo.SelectedIndex == 3) RunActiveLab();
        }

        private void OnActParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync)
            {
                RunActiveLab();
                DrawCircuitSchematic();
            }
        }

        private void OnActSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || _suppressUiSync) return;
            _suppressUiSync = true;
            try
            {
                if (ReferenceEquals(sender, ActFreqSlider))
                    ActFreqBox.Text = FormatSiValue(ActFreqSlider.Value, "");
                else if (ReferenceEquals(sender, ActSlewSlider))
                    ActSlewBox.Text = ActSlewSlider.Value.ToString("0.00", CultureInfo.InvariantCulture);
            }
            finally { _suppressUiSync = false; }
            if (ActModeCombo.SelectedIndex == 0)
            {
                RunActiveLab();
                DrawCircuitSchematic();
            }
        }

        private void OnActPwmDutySliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || _suppressUiSync) return;
            _suppressUiSync = true;
            try { ActPwmDutyBox.Text = ActPwmDutySlider.Value.ToString("0.#", CultureInfo.InvariantCulture); }
            finally { _suppressUiSync = false; }
            if (ActModeCombo.SelectedIndex == 2) RunActiveLab();
        }

        private void OnRunActiveLab(object sender, RoutedEventArgs e)
        {
            RunActiveLab();
            DrawCircuitSchematic();
            AnnounceSim("Tab 2 Active/Nonlinear Lab simulated (Mode " + (ActModeCombo != null ? ActModeCombo.SelectedIndex : 0) + ")");
        }

        private void RunActiveLab()
        {
            if (ActModeCombo == null) return;
            int mode = ActModeCombo.SelectedIndex;
            ActTopChart.ClearAll();
            ActBottomChart.ClearAll();
            ActTopChart.SetHorizontalGuides(new double[0], new string[0], new bool[0]);
            ActTopChart.SetScatterMode(1, false);
            ActTopChart.SetScatterMode(2, false);
            ActTopChart.SetScatterMode(6, false);

            if (mode == 0)
            {
                // Op-Amp Active Circuits
                double r1 = 1000.0, r2 = 10000.0, c1 = 10e-9, c2 = 10e-9, gbwp = 1e6, slew = 0.5, rail = 3.3, hyst = 0.25, f = 5000.0, amp = 1.2;
                TryParseSi(ActR1Box.Text, out r1);
                TryParseSi(ActR2Box.Text, out r2);
                TryParseSi(ActC1Box.Text, out c1);
                TryParseSi(ActC2Box.Text, out c2);
                TryParseSi(ActGbwpBox.Text, out gbwp);
                double.TryParse(ActSlewBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out slew);
                double.TryParse(ActRailBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out rail);
                if (ActHystBox != null)
                    double.TryParse(ActHystBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out hyst);
                TryParseSi(ActFreqBox.Text, out f);
                double.TryParse(ActAmpBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out amp);

                f = Math.Max(20.0, f);
                double fs = Math.Max(48000.0, Math.Min(2000000.0, f * 64.0));
                int n = 720;
                var vin = new double[n];
                int stim = ActStimCombo.SelectedIndex;
                for (int i = 0; i < n; i++)
                {
                    double t = i / fs;
                    double phase = (f * t) % 1.0;
                    if (stim == 0) vin[i] = amp * Math.Sin(2.0 * Math.PI * f * t);
                    else if (stim == 1) vin[i] = phase < 0.5 ? amp : -amp;
                    else vin[i] = amp * (4.0 * Math.Abs(phase - 0.5) - 1.0);
                }

                var cfg = new ActiveCircuitConfig
                {
                    Topology = (ActiveCircuitTopology)Math.Max(0, ActTopoCombo.SelectedIndex),
                    R1Ohms = Math.Max(10.0, r1),
                    R2Ohms = Math.Max(10.0, r2),
                    C1Farads = Math.Max(1e-12, c1),
                    C2Farads = Math.Max(1e-12, c2),
                    GbwpHz = Math.Max(1000.0, gbwp),
                    SlewRateVPerUs = Math.Max(0.01, slew),
                    VSupplyPos = Math.Abs(rail),
                    VSupplyNeg = -Math.Abs(rail),
                    HysteresisVolts = Math.Max(0.01, Math.Abs(hyst)),
                    SampleRateHz = fs
                };

                _actResult = AnalogActiveLabEngine.SimulateActiveCircuit(cfg, vin, f);

                ActTopChart.SetAxisStyle("Time (s)", "Voltage (V)", AxisTickStyle.Time, AxisTickStyle.Si);
                ActTopChart.SetParametricData(0, _actResult.TimeSeconds, _actResult.InputVolts);
                ActTopChart.SetParametricData(1, _actResult.TimeSeconds, _actResult.IdealOutputVolts);
                ActTopChart.SetParametricData(2, _actResult.TimeSeconds, _actResult.RealOpAmpOutputVolts);
                if (_actGhostX != null && _actGhostY != null)
                    ActTopChart.SetParametricData(4, _actGhostX, _actGhostY);
                ActTopChart.ZoomExtents();

                ActBottomChart.SetAxisStyle("Frequency (Hz)", "Gain |H(f)| (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                var logF = new double[_actResult.FreqHz.Length];
                for (int i = 0; i < logF.Length; i++) logF[i] = Math.Log10(_actResult.FreqHz[i]);
                ActBottomChart.SetParametricData(1, logF, _actResult.IdealMagDb);
                ActBottomChart.SetParametricData(2, logF, _actResult.RealMagDb);
                ActBottomChart.ZoomExtents();

                ActTopTitleText.Text = "OP-AMP TIME: ■ Input  ■ Ideal  ■ Real (GBWP/Slew/Rail)";
                ActBottomTitleText.Text = "FREQUENCY RESPONSE: ■ Ideal TF  ■ Real Op-Amp (GBWP Roll-Off)";
                ActMetricsBox.Text = _actResult.Summary + Environment.NewLine
                    + "fs=" + FormatSiHz(fs) + " | Supply ±" + cfg.VSupplyPos.ToString("F2", CultureInfo.InvariantCulture)
                    + " V | Hyst=" + cfg.HysteresisVolts.ToString("F2", CultureInfo.InvariantCulture) + " V";
            }
            else if (mode == 1)
            {
                // Diode / Zener I-V Curve Tracer
                double rSer = 220.0, vMin = -6.0, vMax = 3.3, tempC = 25.0;
                TryParseSi(ActDiodeRserBox.Text, out rSer);
                double.TryParse(ActDiodeVminBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out vMin);
                double.TryParse(ActDiodeVmaxBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out vMax);
                double.TryParse(ActDiodeTempBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tempC);

                _actIvResult = AnalogActiveLabEngine.SimulateAndAnalyzeDiodeIv(
                    (NonlinearDeviceKind)Math.Max(0, ActDiodeKindCombo.SelectedIndex),
                    Math.Max(1.0, rSer), vMin, vMax, 240, tempC);
                RenderDiodeIvCharts();
            }
            else if (mode == 2)
            {
                // PWM-to-Analog DAC
                double fPwm = 20000.0, dutyPct = 45.0, vHigh = 3.3, r = 10000.0, c = 100e-9;
                TryParseSi(ActPwmFreqBox.Text, out fPwm);
                double.TryParse(ActPwmDutyBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out dutyPct);
                double.TryParse(ActPwmVhighBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out vHigh);
                TryParseSi(ActPwmRBox.Text, out r);
                TryParseSi(ActPwmCBox.Text, out c);

                _actPwmResult = AnalogActiveLabEngine.PlanAndSimulatePwmDac(
                    SignalLabDacPlanner.DefaultTimclkHz, fPwm, dutyPct / 100.0, vHigh, r, c, 36);

                ActTopChart.SetAxisStyle("Time (s)", "Voltage (V)", AxisTickStyle.Time, AxisTickStyle.Si);
                ActTopChart.SetParametricData(0, _actPwmResult.TimeSeconds, _actPwmResult.PwmSignalVolts);
                ActTopChart.SetParametricData(2, _actPwmResult.TimeSeconds, _actPwmResult.FilteredOutputVolts);
                ActTopChart.SetParametricData(4, _actPwmResult.TimeSeconds, _actPwmResult.IdealDcVolts);
                ActTopChart.ZoomExtents();

                // Zoomed steady-state ripple in bottom chart
                int half = _actPwmResult.TimeSeconds.Length / 2;
                int rem = _actPwmResult.TimeSeconds.Length - half;
                var tRip = new double[rem];
                var vRip = new double[rem];
                var vId = new double[rem];
                Array.Copy(_actPwmResult.TimeSeconds, half, tRip, 0, rem);
                Array.Copy(_actPwmResult.FilteredOutputVolts, half, vRip, 0, rem);
                Array.Copy(_actPwmResult.IdealDcVolts, half, vId, 0, rem);
                ActBottomChart.SetAxisStyle("Time (s)", "Filtered Vout (V)", AxisTickStyle.Time, AxisTickStyle.Si);
                ActBottomChart.SetParametricData(2, tRip, vRip);
                ActBottomChart.SetParametricData(4, tRip, vId);
                ActBottomChart.ZoomExtents();

                ActTopTitleText.Text = "PWM-TO-ANALOG: ■ Raw PWM  ■ RC Filtered Vout  --- Target Vdc";
                ActBottomTitleText.Text = "STEADY-STATE RIPPLE ZOOM (mVpp)";
                ActMetricsBox.Text = _actPwmResult.Summary;
            }
            else
            {
                // BJT / MOSFET Family Curve Tracer + DC Load Line + Q-Point
                double vcc = 10.0, rl = 470.0, sMin = 0.0, sMax = 0.0;
                double.TryParse(ActTrVccBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out vcc);
                TryParseSi(ActTrRloadBox.Text, out rl);
                double.TryParse(ActTrStepMinBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out sMin);
                double.TryParse(ActTrStepMaxBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out sMax);

                var kind = (TransistorKind)Math.Max(0, ActTrKindCombo.SelectedIndex);
                _actTrResult = AnalogActiveLabEngine.SimulateTransistorCurves(kind, vcc, rl, sMin, sMax, 120);

                string xLbl = _actTrResult.IsMosfet ? "Vds (V)" : "Vce (V)";
                string yLbl = _actTrResult.IsMosfet ? "Drain Current Id (mA)" : "Collector Current Ic (mA)";
                ActTopChart.SetAxisStyle(xLbl, yLbl, AxisTickStyle.Plain, AxisTickStyle.Plain);
                for (int c = 0; c < _actTrResult.CurvesMa.Length && c < 5; c++)
                    ActTopChart.SetParametricData(c, _actTrResult.VceOrVdsVolts, _actTrResult.CurvesMa[c]);
                ActTopChart.SetParametricData(5, _actTrResult.VceOrVdsVolts, _actTrResult.LoadLineMa);
                ActTopChart.SetParametricData(6, new[] { _actTrResult.QPointV }, new[] { _actTrResult.QPointIMa });
                ActTopChart.SetScatterMode(6, true);
                ActTopChart.ZoomExtents();

                ActBottomChart.SetAxisStyle(_actTrResult.IsMosfet ? "Vgs (V)" : "Base Current Ib (µA)",
                    yLbl + " @ Vcc/2", AxisTickStyle.Plain, AxisTickStyle.Plain);
                ActBottomChart.SetParametricData(2, _actTrResult.TransferAxis, _actTrResult.TransferCurrentMa);
                ActBottomChart.ZoomExtents();

                ActTopTitleText.Text = (_actTrResult.IsMosfet ? "MOSFET" : "BJT") + " FAMILY CURVES + DC LOAD LINE + Q-POINT";
                ActBottomTitleText.Text = _actTrResult.IsMosfet ? "TRANSFER CURVE: Id vs Vgs" : "TRANSFER CURVE: Ic vs Ib";
                ActMetricsBox.Text = _actTrResult.Summary;
            }
        }

        private void RenderDiodeIvCharts()
        {
            if (_actIvResult == null) return;
            ActTopChart.SetAxisStyle("Diode Voltage Vd (V)", "Current I (mA)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            ActTopChart.SetParametricData(2, _actIvResult.DiodeVolts, _actIvResult.CurrentMa);
            ActTopChart.SetHorizontalGuides(new[] { 0.0 }, new[] { "0 mA" }, new[] { true });
            ActTopChart.ZoomExtents();

            ActBottomChart.SetAxisStyle("Diode Voltage Vd (V)", "Dynamic Resistance rd (Ohm)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            ActBottomChart.SetParametricData(1, _actIvResult.DiodeVolts, _actIvResult.DynamicResistanceOhms);
            ActBottomChart.ZoomExtents();

            ActTopTitleText.Text = "DIODE / ZENER I-V CHARACTERISTIC CURVE (mA vs Vd)";
            ActBottomTitleText.Text = "DYNAMIC DIFFERENTIAL RESISTANCE rd = dV/dI (Ohm)";
            ActMetricsBox.Text = _actIvResult.Summary;
        }

        private void OnCaptureHardwareIv(object sender, RoutedEventArgs e)
        {
            ScopeTapRunHeader hdr = ScopeTapHub.Current;
            if (hdr == null || hdr.RunId <= 0 || hdr.Channels < 2)
            {
                ActMetricsBox.Text = "Connect STM32 board, drive a triangle sweep on DAC1 -> Series R -> Diode -> GND, and run 2-Ch Oscilloscope (CH1=Vin, CH2=Vd).";
                return;
            }
            double[] vin, vd;
            if (!TrySnapshotDspScopeDualChannels(hdr, 0, 1, 4096, out vin, out vd) || vin.Length < 32 || vd.Length < 32)
            {
                ActMetricsBox.Text = "Insufficient or unaligned CH1/CH2 scope samples. Re-capture steady 2-Ch frame.";
                return;
            }

            double rSer;
            if (!TryReadFiniteSi(ActDiodeRserBox, "Series Resistor Rser", 1.0, 1e8, out rSer, ActMetricsBox)) return;

            _actIvResult = AnalogActiveLabEngine.AnalyzeMeasuredDiodeIv(vin, vd, rSer, "HW Scope CH1/CH2 (run=" + hdr.RunId + ")");
            RenderDiodeIvCharts();
        }

        private void OnDriveBoardPwm(object sender, RoutedEventArgs e)
        {
            RunActiveLab();
            if (_actPwmResult == null) return;
            EnfDevice board = BoardSession.Device;
            if (board == null)
            {
                ActMetricsBox.Text += Environment.NewLine + "Board offline — simulated only. Connect STM32 board to drive physical PWM pin.";
                return;
            }
            int output = ActPwmPinCombo != null ? ActPwmPinCombo.SelectedIndex : 0;
            long myGen = Interlocked.Increment(ref _pwmCmdGen);
            var req = new EnfPwmRequest
            {
                Output = output,
                Psc = _actPwmResult.TimerPrescaler,
                Arr = _actPwmResult.TimerArr,
                Ccr = _actPwmResult.TimerCompare
            };
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                lock (_pwmGate)
                {
                    if (Interlocked.Read(ref _pwmCmdGen) != myGen)
                    {
                        msg = "PWM#" + output + " upload superseded by newer Stop/Drive command.";
                    }
                    else
                    {
                        try
                        {
                            EnfPwmEcho echo = board.SetPwm(req);
                            _activePwmOutput = echo.Output;
                            msg = "STM32 PWM#" + echo.Output + " CONFIRMED LIVE (PSC=" + echo.Psc + ", ARR=" + echo.Arr + ", CCR=" + echo.Ccr + ")";
                        }
                        catch (Exception ex) { msg = "SetPwm failed (output state UNKNOWN): " + ex.Message; }
                    }
                }
                Dispatcher.BeginInvoke(new Action(delegate { ActMetricsBox.Text = _actPwmResult.Summary + Environment.NewLine + msg; }));
            });
        }

        private void OnStopBoardPwm(object sender, RoutedEventArgs e)
        {
            long stopGen = Interlocked.Increment(ref _pwmCmdGen);
            EnfDevice board = BoardSession.Device;
            int selOutput = ActPwmPinCombo != null ? ActPwmPinCombo.SelectedIndex : 0;
            int activeOut = _activePwmOutput;
            _activePwmOutput = -1;
            if (board == null)
            {
                ActMetricsBox.Text += Environment.NewLine + "Board offline — PWM stop recorded (gen #" + stopGen + ").";
                return;
            }
            ThreadPool.QueueUserWorkItem(delegate
            {
                string msg;
                lock (_pwmGate)
                {
                    try
                    {
                        if (activeOut >= 0 && activeOut != selOutput)
                            board.SetPwmStop(activeOut);
                        board.SetPwmStop(selOutput);
                        msg = "PWM#" + selOutput + (activeOut >= 0 && activeOut != selOutput ? (" & PWM#" + activeOut) : "") + " confirmed STOPPED.";
                    }
                    catch (Exception ex) { msg = "PWM stop failed (output state UNKNOWN): " + ex.Message; }
                }
                Dispatcher.BeginInvoke(new Action(delegate { ActMetricsBox.Text += Environment.NewLine + msg; }));
            });
        }

        private void OnActCursorsToggled(object sender, RoutedEventArgs e)
        {
            int m = ActModeCombo.SelectedIndex;
            if (m == 0 && _actResult != null)
                ToggleChartCursors(ActTopChart, ActCursorsCheck, _actResult.TimeSeconds, _actResult.RealOpAmpOutputVolts);
            else if (m == 1 && _actIvResult != null)
                ToggleChartCursors(ActTopChart, ActCursorsCheck, _actIvResult.DiodeVolts, _actIvResult.CurrentMa);
            else if (m == 2 && _actPwmResult != null)
                ToggleChartCursors(ActTopChart, ActCursorsCheck, _actPwmResult.TimeSeconds, _actPwmResult.FilteredOutputVolts);
            else if (m == 3 && _actTrResult != null)
                ToggleChartCursors(ActTopChart, ActCursorsCheck, _actTrResult.VceOrVdsVolts, _actTrResult.LoadLineMa);

            if (ActCursorsCheck.IsChecked == true)
                UpdateCursorReadout(ActTopChart, ActCursorReadout, m == 0 || m == 2);
        }

        private void OnPinActGhost(object sender, RoutedEventArgs e)
        {
            int m = ActModeCombo.SelectedIndex;
            if (m == 0 && _actResult != null)
            {
                _actGhostX = (double[])_actResult.TimeSeconds.Clone();
                _actGhostY = (double[])_actResult.RealOpAmpOutputVolts.Clone();
                ActTopChart.SetParametricData(4, _actGhostX, _actGhostY);
            }
            else if (m == 3 && _actTrResult != null)
            {
                _actGhostX = (double[])_actTrResult.VceOrVdsVolts.Clone();
                _actGhostY = (double[])_actTrResult.LoadLineMa.Clone();
                ActTopChart.SetParametricData(4, _actGhostX, _actGhostY);
            }
        }

        private void OnExportActCsv(object sender, RoutedEventArgs e)
        {
            int m = ActModeCombo.SelectedIndex;
            if (m == 0 && _actResult != null)
                ExportTwoColumnsCsv("active_circuit.csv", "time_s,vin_v,ideal_v,real_v", _actResult.TimeSeconds, _actResult.InputVolts, _actResult.IdealOutputVolts, _actResult.RealOpAmpOutputVolts);
            else if (m == 1 && _actIvResult != null)
                ExportTwoColumnsCsv("diode_iv.csv", "vd_v,id_ma,rd_ohm", _actIvResult.DiodeVolts, _actIvResult.CurrentMa, _actIvResult.DynamicResistanceOhms);
            else if (m == 2 && _actPwmResult != null)
                ExportTwoColumnsCsv("pwm_dac.csv", "time_s,pwm_v,filtered_v", _actPwmResult.TimeSeconds, _actPwmResult.PwmSignalVolts, _actPwmResult.FilteredOutputVolts);
            else if (m == 3 && _actTrResult != null && _actTrResult.CurvesMa.Length >= 5)
                ExportTwoColumnsCsv("transistor_curves.csv", "v_ce_ds,curve0_ma,curve1_ma,curve2_ma,curve3_ma,curve4_ma,load_line_ma",
                    _actTrResult.VceOrVdsVolts, _actTrResult.CurvesMa[0], _actTrResult.CurvesMa[1], _actTrResult.CurvesMa[2],
                    _actTrResult.CurvesMa[3], _actTrResult.CurvesMa[4], _actTrResult.LoadLineMa);
        }

        // ==================================================================
        // TAB 3: CONTROL SYSTEMS LAB (BODE · NYQUIST · ROOT LOCUS · ZOH)
        // ==================================================================
        private void OnCtrlParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RunControlLab();
        }

        private void OnCtrlSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || _suppressUiSync) return;
            _suppressUiSync = true;
            try
            {
                if (ReferenceEquals(sender, CtrlKpSlider)) CtrlKpBox.Text = CtrlKpSlider.Value.ToString("0.00", CultureInfo.InvariantCulture);
                else if (ReferenceEquals(sender, CtrlKiSlider)) CtrlKiBox.Text = CtrlKiSlider.Value.ToString("0.00", CultureInfo.InvariantCulture);
                else if (ReferenceEquals(sender, CtrlKdSlider)) CtrlKdBox.Text = CtrlKdSlider.Value.ToString("0.000", CultureInfo.InvariantCulture);
                else if (ReferenceEquals(sender, CtrlTsSlider)) CtrlTsMsBox.Text = CtrlTsSlider.Value.ToString("0.#", CultureInfo.InvariantCulture);
            }
            finally { _suppressUiSync = false; }

            if (CtrlAutoCheck != null && CtrlAutoCheck.IsChecked == true) RunControlLab();
        }

        private void OnRunControlLab(object sender, RoutedEventArgs e)
        {
            RunControlLab();
            AnnounceSim("Tab 3 Control System PID/Lead-Lag & Root Locus simulated");
        }

        private void RunControlLab()
        {
            if (CtrlPlantCombo == null) return;
            double k = 1.0, wn = 12.0, zeta = 0.25, tau = 0.1;
            double kp = 2.5, ki = 8.0, kd = 0.15, uLim = 10.0, leadT = 0.12, lagT = 0.02, tsMs = 15.0, dur = 2.5, kMax = 40.0;
            double.TryParse(CtrlPlantKBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out k);
            double.TryParse(CtrlWnBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out wn);
            double.TryParse(CtrlZetaBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out zeta);
            double.TryParse(CtrlTauBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tau);
            double.TryParse(CtrlKpBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out kp);
            double.TryParse(CtrlKiBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out ki);
            double.TryParse(CtrlKdBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out kd);
            double.TryParse(CtrlUlimBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out uLim);
            double.TryParse(CtrlLeadTauBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out leadT);
            double.TryParse(CtrlLagTauBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out lagT);
            double.TryParse(CtrlTsMsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out tsMs);
            double.TryParse(CtrlDurBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out dur);
            double.TryParse(CtrlKmaxBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out kMax);

            var cfg = new ControlLabConfig
            {
                PlantPreset = (ControlPlantPreset)Math.Max(0, CtrlPlantCombo.SelectedIndex),
                ControllerKind = (ControlLoopKind)Math.Max(0, CtrlLoopKindCombo.SelectedIndex),
                CustomNumDesc = ParseNumList(CtrlCustomNumBox.Text),
                CustomDenDesc = ParseNumList(CtrlCustomDenBox.Text),
                PlantGainK = k,
                NaturalFreqRadS = wn,
                DampingRatio = zeta,
                TimeConstantSec = tau,
                Kp = kp,
                Ki = ki,
                Kd = kd,
                ActuatorLimit = Math.Max(0.5, uLim),
                LeadTauSec = leadT,
                LagTauSec = lagT,
                DigitalSamplePeriodSec = Math.Max(0.0005, tsMs * 1e-3),
                SimDurationSec = Math.Max(0.2, dur),
                RootLocusMaxK = Math.Max(1.0, kMax)
            };

            _ctrlResult = ControlSystemLabEngine.AnalyzeAndSimulate(cfg);

            // 1. Step Response (+ control effort u(t))
            CtrlStepChart.ClearAll();
            CtrlStepChart.SetParametricData(4, _ctrlResult.TimeSeconds, _ctrlResult.ReferenceStep);
            CtrlStepChart.SetParametricData(0, _ctrlResult.TimeSeconds, _ctrlResult.OpenLoopStepY);
            CtrlStepChart.SetParametricData(2, _ctrlResult.TimeSeconds, _ctrlResult.ContinuousClosedY);
            CtrlStepChart.SetParametricData(1, _ctrlResult.TimeSeconds, _ctrlResult.DigitalZohClosedY);
            CtrlStepChart.SetParametricData(3, _ctrlResult.TimeSeconds, _ctrlResult.ControlEffortU);
            CtrlStepChart.SetLineVisible(3, CtrlShowUCheck == null || CtrlShowUCheck.IsChecked == true);
            if (_ctrlStepGhostX != null && _ctrlStepGhostY != null)
                CtrlStepChart.SetParametricData(5, _ctrlStepGhostX, _ctrlStepGhostY);
            CtrlStepChart.ZoomExtents();

            // 2. Bode Mag / Bode Phase / Nichols
            RenderControlFreqChart();

            // 3. Nyquist Polar + Unit Circle + Critical Point (-1, 0)
            CtrlNyquistChart.ClearAll();
            CtrlNyquistChart.SetParametricData(4, _ctrlResult.UnitCircleRe, _ctrlResult.UnitCircleIm);
            CtrlNyquistChart.SetParametricData(1, _ctrlResult.NyquistRe, _ctrlResult.NyquistIm);
            CtrlNyquistChart.SetParametricData(6, new[] { -1.0 }, new[] { 0.0 });
            CtrlNyquistChart.SetScatterMode(6, true);
            CtrlNyquistChart.ZoomExtents();

            // 4. Root Locus (s-plane) + OL Zeros + Damping Ratio Rays (zeta=0.2, 0.5, 0.707)
            CtrlRootLocusChart.ClearAll();
            CtrlRootLocusChart.SetScatterMode(0, false);
            CtrlRootLocusChart.SetScatterMode(1, false);
            CtrlRootLocusChart.SetScatterMode(2, false);
            CtrlRootLocusChart.SetScatterMode(6, false);
            CtrlRootLocusChart.SetGapMode(0, true);
            CtrlRootLocusChart.SetParametricData(0, _ctrlResult.RootLocusRe, _ctrlResult.RootLocusIm);
            // Imaginary axis stability boundary (Re = 0)
            CtrlRootLocusChart.SetGapMode(4, true);
            CtrlRootLocusChart.SetParametricData(4, new[] { 0.0, 0.0 }, new[] { -25.0, 25.0 });

            // Constant damping-ratio rays in LHP: zeta = 0.2, 0.5, 0.707
            double rayR = 25.0;
            var zetas = new[] { 0.2, 0.5, 0.7071 };
            var rayX = new List<double>();
            var rayY = new List<double>();
            for (int zi = 0; zi < zetas.Length; zi++)
            {
                double sinT = Math.Sqrt(Math.Max(0.0, 1.0 - zetas[zi] * zetas[zi]));
                double rx = -rayR * zetas[zi];
                double ry = rayR * sinT;
                rayX.Add(0.0); rayY.Add(0.0);
                rayX.Add(rx); rayY.Add(ry);
                rayX.Add(double.NaN); rayY.Add(double.NaN);
                rayX.Add(0.0); rayY.Add(0.0);
                rayX.Add(rx); rayY.Add(-ry);
                rayX.Add(double.NaN); rayY.Add(double.NaN);
            }
            CtrlRootLocusChart.SetGapMode(5, true);
            CtrlRootLocusChart.SetParametricData(5, rayX.ToArray(), rayY.ToArray());

            if (_ctrlResult.OpenLoopPolesRe.Length > 0)
            {
                CtrlRootLocusChart.SetParametricData(1, _ctrlResult.OpenLoopPolesRe, _ctrlResult.OpenLoopPolesIm);
                CtrlRootLocusChart.SetScatterMode(1, true);
            }
            if (_ctrlResult.OpenLoopZerosRe.Length > 0)
            {
                CtrlRootLocusChart.SetParametricData(2, _ctrlResult.OpenLoopZerosRe, _ctrlResult.OpenLoopZerosIm);
                CtrlRootLocusChart.SetScatterMode(2, true);
            }
            if (_ctrlResult.ClosedLoopPolesRe.Length > 0)
            {
                CtrlRootLocusChart.SetParametricData(6, _ctrlResult.ClosedLoopPolesRe, _ctrlResult.ClosedLoopPolesIm);
                CtrlRootLocusChart.SetScatterMode(6, true);
            }
            CtrlRootLocusChart.ZoomExtents();

            var sb = new StringBuilder();
            sb.AppendLine("Stability   : " + (_ctrlResult.ClosedLoopStable ? "CLOSED-LOOP STABLE" : "UNSTABLE (RHP POLES!)"));
            sb.AppendLine("Gain Margin : " + (double.IsInfinity(_ctrlResult.GainMarginDb) ? "Inf dB" : _ctrlResult.GainMarginDb.ToString("F2", CultureInfo.InvariantCulture) + " dB")
                + " @ wpc=" + (double.IsNaN(_ctrlResult.PhaseCrossoverRadS) ? "-" : _ctrlResult.PhaseCrossoverRadS.ToString("F2", CultureInfo.InvariantCulture) + " rad/s"));
            sb.AppendLine("Phase Margin: " + (double.IsNaN(_ctrlResult.PhaseMarginDeg) ? "N/A" : _ctrlResult.PhaseMarginDeg.ToString("F1", CultureInfo.InvariantCulture) + " deg")
                + " @ wgc=" + (double.IsNaN(_ctrlResult.GainCrossoverRadS) ? "-" : _ctrlResult.GainCrossoverRadS.ToString("F2", CultureInfo.InvariantCulture) + " rad/s"));
            sb.AppendLine("Peak Sens Ms: " + _ctrlResult.PeakSensitivityMs.ToString("F2", CultureInfo.InvariantCulture));
            sb.AppendLine("Continuous  : Tr=" + FormatSiSec(_ctrlResult.ContinuousMetrics.RiseTime)
                + " | OS=" + _ctrlResult.ContinuousMetrics.OvershootPct.ToString("F1", CultureInfo.InvariantCulture)
                + "% | Ts2%=" + FormatSiSec(_ctrlResult.ContinuousMetrics.SettlingTime2Pct)
                + " | IAE=" + _ctrlResult.ContinuousMetrics.Iae.ToString("F3", CultureInfo.InvariantCulture));
            sb.AppendLine("Digital ZOH : OS=" + _ctrlResult.DigitalMetrics.OvershootPct.ToString("F1", CultureInfo.InvariantCulture)
                + "% | Ts2%=" + FormatSiSec(_ctrlResult.DigitalMetrics.SettlingTime2Pct)
                + " | SSE=" + _ctrlResult.DigitalMetrics.SteadyStateError.ToString("F4", CultureInfo.InvariantCulture));
            sb.AppendLine("ZN Auto-Tune: Kp=" + _ctrlResult.SuggestedZnGains.Kp.ToString("F2", CultureInfo.InvariantCulture)
                + ", Ki=" + _ctrlResult.SuggestedZnGains.Ki.ToString("F2", CultureInfo.InvariantCulture)
                + ", Kd=" + _ctrlResult.SuggestedZnGains.Kd.ToString("F3", CultureInfo.InvariantCulture));
            CtrlMetricsBox.Text = sb.ToString();
            DrawCircuitSchematic();
        }

        private void OnCtrlFreqViewChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded) RenderControlFreqChart();
        }

        private void OnCtrlLayerChanged(object sender, RoutedEventArgs e)
        {
            if (CtrlStepChart != null && CtrlShowUCheck != null)
                CtrlStepChart.SetLineVisible(3, CtrlShowUCheck.IsChecked == true);
        }

        private void RenderControlFreqChart()
        {
            if (_ctrlResult == null || CtrlBodeChart == null) return;
            int mode = CtrlFreqViewCombo != null ? CtrlFreqViewCombo.SelectedIndex : 0;
            CtrlBodeChart.ClearAll();
            CtrlBodeChart.SetScatterMode(6, false);

            if (mode == 2)
            {
                CtrlBodeChart.SetAxisStyle("Open-Loop Phase ∠L(jω) (deg)", "Open-Loop Mag |L(jω)| (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
                CtrlBodeChart.SetParametricData(0, _ctrlResult.OpenLoopPhaseDeg, _ctrlResult.OpenLoopMagDb);
                CtrlBodeChart.SetParametricData(6, new[] { -180.0 }, new[] { 0.0 });
                CtrlBodeChart.SetScatterMode(6, true);
                CtrlBodeChart.SetHorizontalGuides(new[] { 0.0 }, new[] { "0 dB" }, new[] { true });
                CtrlBodeChart.ZoomExtents();
                return;
            }

            var logW = new double[_ctrlResult.FreqRadPerSec.Length];
            for (int i = 0; i < logW.Length; i++) logW[i] = Math.Log10(_ctrlResult.FreqRadPerSec[i]);

            if (mode == 1)
            {
                CtrlBodeChart.SetAxisStyle("Frequency (rad/s)", "Phase (deg)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                CtrlBodeChart.SetParametricData(0, logW, _ctrlResult.OpenLoopPhaseDeg);
                CtrlBodeChart.SetParametricData(2, logW, _ctrlResult.ClosedLoopPhaseDeg);
                CtrlBodeChart.SetHorizontalGuides(new[] { -180.0 }, new[] { "-180°" }, new[] { true });
            }
            else
            {
                CtrlBodeChart.SetAxisStyle("Frequency (rad/s)", "Magnitude (dB)", AxisTickStyle.LogDecade, AxisTickStyle.Plain);
                CtrlBodeChart.SetParametricData(0, logW, _ctrlResult.OpenLoopMagDb);
                CtrlBodeChart.SetParametricData(2, logW, _ctrlResult.ClosedLoopMagDb);
                CtrlBodeChart.SetHorizontalGuides(new[] { 0.0, -3.01 }, new[] { "0 dB", "-3 dB" }, new[] { true, false });
            }
            CtrlBodeChart.ZoomExtents();
        }

        private void OnControlZnTune(object sender, RoutedEventArgs e)
        {
            if (_ctrlResult == null) RunControlLab();
            if (_ctrlResult == null) return;
            _suppressUiSync = true;
            try
            {
                CtrlLoopKindCombo.SelectedIndex = 3; // PID
                CtrlKpBox.Text = Math.Max(0.05, _ctrlResult.SuggestedZnGains.Kp).ToString("F2", CultureInfo.InvariantCulture);
                CtrlKiBox.Text = Math.Max(0.0, _ctrlResult.SuggestedZnGains.Ki).ToString("F2", CultureInfo.InvariantCulture);
                CtrlKdBox.Text = Math.Max(0.0, _ctrlResult.SuggestedZnGains.Kd).ToString("F3", CultureInfo.InvariantCulture);
            }
            finally { _suppressUiSync = false; }
            RunControlLab();
        }

        private void OnPinControlGhost(object sender, RoutedEventArgs e)
        {
            if (_ctrlResult == null) return;
            _ctrlStepGhostX = (double[])_ctrlResult.TimeSeconds.Clone();
            _ctrlStepGhostY = (double[])_ctrlResult.ContinuousClosedY.Clone();
            CtrlStepChart.SetParametricData(5, _ctrlStepGhostX, _ctrlStepGhostY);
        }

        private void OnExportControlCsv(object sender, RoutedEventArgs e)
        {
            if (_ctrlResult == null) return;
            ExportTwoColumnsCsv("control_step.csv", "time_s,ref,open_loop,cont_closed,digital_zoh_closed,u",
                _ctrlResult.TimeSeconds, _ctrlResult.ReferenceStep, _ctrlResult.OpenLoopStepY,
                _ctrlResult.ContinuousClosedY, _ctrlResult.DigitalZohClosedY, _ctrlResult.ControlEffortU);
        }

        private void OnCtrlCursorsToggled(object sender, RoutedEventArgs e)
        {
            if (_ctrlResult == null) return;
            ToggleChartCursors(CtrlStepChart, CtrlStepCursorsCheck, _ctrlResult.TimeSeconds, _ctrlResult.ContinuousClosedY);
            if (CtrlStepCursorsCheck.IsChecked == true)
                UpdateCursorReadout(CtrlStepChart, CtrlStepCursorReadout, true);
            else if (CtrlStepCursorReadout != null)
                CtrlStepCursorReadout.Text = "";
        }

        // ---- Hardware-In-The-Loop STM32 PID (Scope -> PidController -> DAC) ----
        private void OnToggleControlHilPid(object sender, RoutedEventArgs e)
        {
            if (_ctrlHilRunning || _ctrlHilActiveDacCh >= 0)
            {
                StopControlHilPid();
                return;
            }
            if (!EnsureAnalogHardwareAccess("Control HIL PID")) return;
            EnfDevice board = BoardSession.Device;
            ScopeTapRunHeader hdr = ScopeTapHub.Current;
            if (board == null || hdr == null || hdr.RunId <= 0 || hdr.SampleRateHz <= 0.0)
            {
                if (CtrlHilStatusText != null)
                    CtrlHilStatusText.Text = "HIL PID requires connected STM32 board + running Oscilloscope (connect DAC -> Plant -> Scope CH).";
                return;
            }

            CalTable cal = BoardSession.ActiveCalibration;
            if (cal != null && cal.EffectiveVrefVolts > 0.5 && CtrlHilVrefBox != null && string.IsNullOrWhiteSpace(CtrlHilVrefBox.Text))
            {
                CtrlHilVrefBox.Text = cal.EffectiveVrefVolts.ToString("0.###", CultureInfo.InvariantCulture);
            }

            double kp, ki, kd, vref, dtMs;
            if (!TryReadFiniteDouble(CtrlKpBox, "Kp", 0.0, 1e5, out kp)
                || !TryReadFiniteDouble(CtrlKiBox, "Ki", 0.0, 1e5, out ki)
                || !TryReadFiniteDouble(CtrlKdBox, "Kd", 0.0, 1e5, out kd)
                || !TryReadFiniteDouble(CtrlHilVrefBox, "Vref", 0.5, 10.0, out vref)
                || !TryReadFiniteDouble(CtrlHilDtBox, "HIL dt (ms)", 10.0, 500.0, out dtMs))
            {
                if (CtrlHilStatusText != null) CtrlHilStatusText.Text = "HIL PID aborted: fix invalid control parameter(s).";
                return;
            }

            int reqDacCh = CtrlHilDacCombo != null ? CtrlHilDacCombo.SelectedIndex : 0;
            if (!SignalLabDacPlanner.IsHardwareChannelSupported(board.Capabilities, reqDacCh))
            {
                if (CtrlHilStatusText != null)
                    CtrlHilStatusText.Text = "HIL PID refused: DAC" + (reqDacCh + 1) + " (" + (reqDacCh == 0 ? "PA4" : "PA5")
                        + ") is unavailable — connected board exposes "
                        + SignalLabDacPlanner.SupportedDacChannels(board.Capabilities) + " hardware DAC channel(s).";
                return;
            }

            DacClock.DacClockPlan clk = DacClock.Solve(SignalLabDacPlanner.DefaultTimclkHz, 1000.0, 16, 1);
            if (!string.IsNullOrEmpty(clk.Refusal))
            {
                if (CtrlHilStatusText != null) CtrlHilStatusText.Text = "HIL PID DAC clock refused: " + clk.Refusal;
                return;
            }
            string leaseRefusal;
            if (!TryAcquireSharedDspDacLease(reqDacCh, _controlHilDacLease, "Control HIL PID", out leaseRefusal))
            {
                if (CtrlHilStatusText != null) CtrlHilStatusText.Text = leaseRefusal;
                return;
            }

            _ctrlHilClockPlan = clk;
            _ctrlHilFixedVref = vref;
            _ctrlHilActiveDacCh = reqDacCh;
            _ctrlHilLastSentCode = -1;
            _ctrlHilLastEndWritten = 0;
            _ctrlHilRunId = hdr.RunId;
            _ctrlHilRunRateHz = hdr.SampleRateHz;
            _ctrlHilLastSampleUtc = DateTime.UtcNow;
            _ctrlHilPid = new PidController
            {
                Kp = kp,
                Ki = ki,
                Kd = kd,
                UMin = 0.0,
                UMax = vref
            };
            _ctrlHilPid.Reset();
            _ctrlHilTimeLog.Clear();
            _ctrlHilMeasLog.Clear();
            _ctrlHilSpLog.Clear();
            _ctrlHilULog.Clear();
            _ctrlHilStartUtc = DateTime.UtcNow;
            _ctrlHilRunning = true;
            if (!ScopeTapHub.IsPlanarFftActiveFor(hdr)) EnsureScopeTapSubscribed();

            if (_ctrlHilTimer == null)
            {
                _ctrlHilTimer = new DispatcherTimer();
                _ctrlHilTimer.Tick += OnCtrlHilTick;
            }
            _ctrlHilTimer.Interval = TimeSpan.FromMilliseconds(dtMs);
            _ctrlHilTimer.Start();
            if (CtrlHilToggleBtn != null) CtrlHilToggleBtn.Content = "Stop HIL PID";
            if (CtrlHilStatusText != null) CtrlHilStatusText.Text = "HIL PID RUNNING (nominal dt=" + dtMs.ToString("F0", CultureInfo.InvariantCulture) + " ms)...";
        }

        private void OnStepControlHilSetpoint(object sender, RoutedEventArgs e)
        {
            if (CtrlHilSetpointBox == null) return;
            double sp = 1.65, vref = _ctrlHilFixedVref;
            TryReadFiniteDouble(CtrlHilSetpointBox, "Setpoint", 0.0, 10.0, out sp);
            sp = (sp + 0.5 > vref - 0.1) ? 0.5 : (sp + 0.5);
            CtrlHilSetpointBox.Text = sp.ToString("F2", CultureInfo.InvariantCulture);
        }

        private void OnCtrlHilTick(object sender, EventArgs e)
        {
            if (!_ctrlHilRunning || _ctrlHilDacBusy) return;
            EnfDevice board = BoardSession.Device;
            ScopeTapRunHeader hdr = ScopeTapHub.Current;
            if (board == null || hdr == null || !hdr.Running || hdr.RunId <= 0 || hdr.SampleRateHz <= 0.0
                || hdr.RunId != _ctrlHilRunId || hdr.SampleRateHz != _ctrlHilRunRateHz)
            {
                // An old _ctrlHilLastEndWritten can exceed the new run's
                // cursor indefinitely; do not keep the previous DAC code.
                StopControlHilPid(); // serialized STOP after any in-flight update
                if (CtrlHilStatusText != null)
                    CtrlHilStatusText.Text = "HIL PID stopped: Scope run/rate changed or capture ended; DAC STOP queued.";
                return;
            }

            int scopeCh = CtrlHilScopeCombo != null ? CtrlHilScopeCombo.SelectedIndex : 0;
            if (scopeCh < 0 || scopeCh >= ScopeTapHub.Channels.Length) scopeCh = 0;
            double[] buf = null;
            int got = 0;
            long endWritten = 0;
            if (ScopeTapHub.IsPlanarFftActiveFor(hdr))
            {
                double[][] planarSlots;
                double planarFs;
                string planarRefusal;
                if (ScopeTapHub.TrySnapshotPlanarMso(hdr, 256, out planarSlots, out planarFs, out endWritten, out planarRefusal)
                    && planarSlots != null && scopeCh < planarSlots.Length && planarSlots[scopeCh] != null)
                {
                    buf = planarSlots[scopeCh];
                    got = buf.Length;
                }
            }
            else
            {
                EnsureScopeTapSubscribed();
                buf = new double[256];
                long snapVer, epoch;
                object winId;
                got = ScopeTapHub.Channels[scopeCh].SnapshotLatestForMeasurement(
                    buf, hdr, out endWritten, out winId, out snapVer, out epoch);
            }
            if (got < 4) return;
            if (endWritten <= _ctrlHilLastEndWritten)
            {
                if ((DateTime.UtcNow - _ctrlHilLastSampleUtc).TotalSeconds > 1.0 && CtrlHilStatusText != null)
                    CtrlHilStatusText.Text = "HIL PID stalled: waiting for fresh Scope samples (stale capture).";
                return;
            }

            DateTime nowUtc = DateTime.UtcNow;
            double dt = Math.Max(0.005, Math.Min(0.5, (nowUtc - _ctrlHilLastSampleUtc).TotalSeconds));
            _ctrlHilLastEndWritten = endWritten;
            _ctrlHilLastSampleUtc = nowUtc;

            int avgCount = Math.Min(16, got);
            double ySum = 0.0;
            for (int i = got - avgCount; i < got; i++) ySum += buf[i];
            double yMeas = ySum / avgCount;

            double sp;
            if (!TryReadFiniteDouble(CtrlHilSetpointBox, "Setpoint", 0.0, _ctrlHilFixedVref, out sp))
            {
                if (CtrlHilStatusText != null) CtrlHilStatusText.Text = "HIL PID: invalid Setpoint (holding previous output).";
                return;
            }
            double kp, ki, kd;
            if (TryReadFiniteDouble(CtrlKpBox, "Kp", 0.0, 1e5, out kp)
                && TryReadFiniteDouble(CtrlKiBox, "Ki", 0.0, 1e5, out ki)
                && TryReadFiniteDouble(CtrlKdBox, "Kd", 0.0, 1e5, out kd))
            {
                _ctrlHilPid.Kp = kp;
                _ctrlHilPid.Ki = ki;
                _ctrlHilPid.Kd = kd;
            }

            double vref = _ctrlHilFixedVref;
            double uVolts = _ctrlHilPid.Update(sp, yMeas, dt);
            var volts = new double[16];
            for (int i = 0; i < 16; i++) volts[i] = uVolts;
            int dacCh = _ctrlHilActiveDacCh;
            CalTable cal = BoardSession.ActiveCalibration;
            int clipped;
            double[] encVolts = cal != null ? cal.CompensateDacTable(dacCh, volts) : volts;
            ushort[] codes = DacClock.EncodeCodes(encVolts, vref, out clipped);
            ushort code = codes[0];
            if (code == _ctrlHilLastSentCode)
            {
                if (CtrlHilStatusText != null)
                    CtrlHilStatusText.Text = string.Format(CultureInfo.InvariantCulture,
                        "HIL PID LIVE (hold) | dt={0:F0}ms | SP={1:F3}V | Meas={2:F3}V | u={3:F3}V | code={4}",
                        dt * 1000.0, sp, yMeas, uVolts, code);
            }
            else
            {
                DacClock.DacClockPlan clk = _ctrlHilClockPlan;
                long myGen = Interlocked.Increment(ref _ctrlHilDacGen);
                _ctrlHilDacBusy = true;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string ackText;
                    bool ok = false;
                    lock (_ctrlHilGate)
                    {
                        if (Interlocked.Read(ref _ctrlHilDacGen) != myGen || !_ctrlHilRunning)
                        {
                            ackText = "HIL PID DAC update skipped (stopped/superseded).";
                        }
                        else
                        {
                            try
                            {
                                EnfDacEcho echo = SendSharedDspDacWaveform(board, dacCh, _controlHilDacLease,
                                    codes, clk.Psc, clk.Arr, 1000.0);
                                ok = echo.Running && echo.Received == codes.Length && echo.Points == codes.Length;
                                if (ok) _ctrlHilLastSentCode = code;
                                ackText = ok
                                    ? string.Format(CultureInfo.InvariantCulture,
                                        "HIL PID LIVE | dt={0:F0}ms | SP={1:F3}V | Meas={2:F3}V | Req u={3:F3}V | ACK code={4}",
                                        dt * 1000.0, sp, yMeas, uVolts, code)
                                    : ("HIL PID ACK mismatch (rx=" + echo.Received + "/" + echo.Points + ")");
                            }
                            catch (Exception ex)
                            {
                                ackText = "HIL PID DAC upload FAILED (output UNKNOWN): " + ex.Message;
                            }
                        }
                    }
                    _ctrlHilDacBusy = false;
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (CtrlHilStatusText != null) CtrlHilStatusText.Text = ackText;
                    }));
                });
            }

            double tNow = (nowUtc - _ctrlHilStartUtc).TotalSeconds;
            _ctrlHilTimeLog.Add(tNow);
            _ctrlHilMeasLog.Add(yMeas);
            _ctrlHilSpLog.Add(sp);
            _ctrlHilULog.Add(uVolts);
            if (_ctrlHilTimeLog.Count > 300)
            {
                _ctrlHilTimeLog.RemoveAt(0);
                _ctrlHilMeasLog.RemoveAt(0);
                _ctrlHilSpLog.RemoveAt(0);
                _ctrlHilULog.RemoveAt(0);
            }

            if (_ctrlHilTimeLog.Count >= 2)
            {
                double[] ts = _ctrlHilTimeLog.ToArray();
                CtrlStepChart.ClearAll();
                CtrlStepChart.SetParametricData(4, ts, _ctrlHilSpLog.ToArray());
                CtrlStepChart.SetParametricData(2, ts, _ctrlHilMeasLog.ToArray());
                CtrlStepChart.SetParametricData(3, ts, _ctrlHilULog.ToArray());
                CtrlStepChart.SetLineVisible(3, CtrlShowUCheck == null || CtrlShowUCheck.IsChecked == true);
                CtrlStepChart.ZoomExtents();
            }
        }

        private void StopControlHilPid()
        {
            _ctrlHilRunning = false;
            ReleaseScopeTapSubscriptionIfUnused();
            Interlocked.Increment(ref _ctrlHilDacGen);
            if (_ctrlHilTimer != null) _ctrlHilTimer.Stop();
            EnfDevice board = BoardSession.Device;
            int dacCh = _ctrlHilActiveDacCh;
            if (CtrlHilToggleBtn != null)
            {
                CtrlHilToggleBtn.Content = dacCh >= 0 ? "Stopping HIL PID…" : "Start HIL PID";
                CtrlHilToggleBtn.IsEnabled = dacCh < 0;
            }
            if (board != null && dacCh >= 0)
            {
                ThreadPool.QueueUserWorkItem(delegate
                {
                    string msg;
                    bool stopped = false;
                    try
                    {
                        lock (_ctrlHilGate)
                            stopped = StopSharedDspDacOutput(board, dacCh, _controlHilDacLease, out msg);
                    }
                    catch (Exception ex)
                    {
                        msg = "HIL PID: STOP failed; DAC state UNKNOWN: " + ex.Message;
                    }
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (stopped) _ctrlHilActiveDacCh = -1;
                        if (CtrlHilToggleBtn != null)
                        {
                            CtrlHilToggleBtn.Content = stopped ? "Start HIL PID" : "Retry DAC STOP";
                            CtrlHilToggleBtn.IsEnabled = true;
                        }
                        if (CtrlHilStatusText != null) CtrlHilStatusText.Text = msg;
                    }));
                });
            }
            else
            {
                if (CtrlHilToggleBtn != null)
                {
                    CtrlHilToggleBtn.Content = dacCh >= 0 ? "Retry DAC STOP" : "Start HIL PID";
                    CtrlHilToggleBtn.IsEnabled = true;
                }
                if (CtrlHilStatusText != null)
                    CtrlHilStatusText.Text = dacCh >= 0
                        ? "HIL PID stopped; DAC connection is unavailable and output state remains UNKNOWN. Reconnect, then retry STOP."
                        : "HIL PID: Stopped.";
            }
        }

        // ==================================================================
        // TAB 4 EXTRAS: SPEC MASK, STEM h[n], IIR DF-I/II COMPARE, GHOST
        // ==================================================================
        private void OnFilterLiveSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || _suppressUiSync) return;
            _suppressUiSync = true;
            try
            {
                if (ReferenceEquals(sender, FltFc1Slider))
                    FltFc1Box.Text = Math.Round(FltFc1Slider.Value).ToString(CultureInfo.InvariantCulture);
                else if (ReferenceEquals(sender, FltOrderSlider))
                    FltOrderBox.Text = Math.Round(FltOrderSlider.Value).ToString(CultureInfo.InvariantCulture);
            }
            finally { _suppressUiSync = false; }

            if (FltAutoLiveCheck != null && FltAutoLiveCheck.IsChecked == true)
                RunFilterDesign();
        }

        private void OnFilterOverlayChanged(object sender, RoutedEventArgs e)
        {
            if (!IsLoaded) return;
            RenderFilterCharts();
        }

        private void OnFilterCursorsToggled(object sender, RoutedEventArgs e)
        {
            if (_fltFreqGrid == null || _fltMagFloat == null) return;
            ToggleChartCursors(FilterMagChart, FltCursorsCheck, _fltFreqGrid, _fltMagFloat);
            if (FltCursorsCheck.IsChecked == true)
                UpdateCursorReadout(FilterMagChart, FltCursorReadout, false);
            else
                FltCursorReadout.Text = "■ Float64  ■ Quantized  ■ Spec Mask  --- Ghost";
        }

        private void OnPinFilterGhost(object sender, RoutedEventArgs e)
        {
            if (_fltFreqGrid == null || _fltMagFloat == null) return;
            _fltMagGhostX = (double[])_fltFreqGrid.Clone();
            _fltMagGhostY = (double[])_fltMagFloat.Clone();
            FilterMagChart.SetParametricData(4, _fltMagGhostX, _fltMagGhostY);
            GlobalHintText.Text = "Filter magnitude ghost trace pinned (dashed gray Line4).";
        }

        private void OnExportFilterCsv(object sender, RoutedEventArgs e)
        {
            if (_fltFreqGrid == null || _fltMagFloat == null) return;
            ExportTwoColumnsCsv("filter_bode.csv", "freq_hz,mag_float_db,mag_quant_db,phase_deg",
                _fltFreqGrid, _fltMagFloat, _fltMagQuant, _fltPhaseDeg);
        }

        private void OnCompareIirStructures(object sender, RoutedEventArgs e)
        {
            if (_fltSos == null || _fltSos.SectionCount == 0)
            {
                // Auto-switch to Butterworth IIR if currently FIR
                FltFamilyCombo.SelectedIndex = 2;
                FltOrderBox.Text = "6";
                RunFilterDesign();
            }
            if (_fltSos == null || _fltSos.SectionCount == 0) return;

            int wb = 16, fb = 12;
            int.TryParse(FltWordBitsBox.Text.Trim(), out wb);
            int.TryParse(FltFracBitsBox.Text.Trim(), out fb);
            var stim = new double[512];
            for (int i = 0; i < stim.Length; i++)
            {
                double t = i / _fltFs;
                stim[i] = 0.65 * Math.Sin(2.0 * Math.PI * (_fltFc1 * 0.6) * t)
                        + 0.30 * Math.Sin(2.0 * Math.PI * (_fltFc1 * 1.4) * t);
            }
            IirStructureComparisonResult cmp = FpgaMixedSignalEngine.CompareIirFixedPointStructures(_fltSos, stim, fb, wb);
            FilterSummaryBox.Text = cmp.Summary + Environment.NewLine
                + "DF-I  : SNR=" + cmp.DirectFormI.SnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB, MaxErr=" + cmp.DirectFormI.MaxAbsError.ToString("E2", CultureInfo.InvariantCulture) + ", Overflows=" + cmp.DirectFormI.InternalOverflows + Environment.NewLine
                + "DF-II : SNR=" + cmp.DirectFormII.SnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB, MaxErr=" + cmp.DirectFormII.MaxAbsError.ToString("E2", CultureInfo.InvariantCulture) + ", Overflows=" + cmp.DirectFormII.InternalOverflows + Environment.NewLine
                + "TDF-II: SNR=" + cmp.TransposedDirectFormII.SnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB, MaxErr=" + cmp.TransposedDirectFormII.MaxAbsError.ToString("E2", CultureInfo.InvariantCulture) + ", Overflows=" + cmp.TransposedDirectFormII.InternalOverflows + Environment.NewLine
                + FilterSummaryBox.Text;
        }

        private void RenderFilterOverlaysHook()
        {
            if (FilterMagChart == null || _fltFreqGrid == null) return;
            if (_fltMagGhostX != null && _fltMagGhostY != null)
                FilterMagChart.SetParametricData(4, _fltMagGhostX, _fltMagGhostY);

            if (FltMaskOverlayCheck != null && FltMaskOverlayCheck.IsChecked == true)
            {
                double rip = 0.5, atten = 60.0;
                double.TryParse(FltParamBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out rip);
                double.TryParse(FltAttenBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out atten);
                rip = Math.Max(0.05, Math.Min(6.0, rip));
                atten = Math.Max(15.0, Math.Min(120.0, atten));
                double nyq = _fltFs * 0.5;
                double f1 = Math.Min(nyq * 0.9, Math.Max(10.0, _fltFc1));
                double f2 = Math.Min(nyq * 0.95, Math.Max(f1 * 1.2, _fltFc2));

                double[] mx, my;
                if (_fltPassType == FilterPassType.LowPass)
                {
                    mx = new[] { 0.0, f1, f1, double.NaN, f1, nyq, nyq };
                    my = new[] { -rip, -rip, -atten, double.NaN, -atten, -atten, 0.0 };
                }
                else if (_fltPassType == FilterPassType.HighPass)
                {
                    mx = new[] { 0.0, f1, f1, double.NaN, f1, nyq };
                    my = new[] { -atten, -atten, -rip, double.NaN, -rip, -rip };
                }
                else if (_fltPassType == FilterPassType.BandPass)
                {
                    mx = new[] { 0.0, f1, f1, f2, f2, nyq };
                    my = new[] { -atten, -atten, -rip, -rip, -atten, -atten };
                }
                else // BandStop
                {
                    mx = new[] { 0.0, f1, f1, f2, f2, nyq };
                    my = new[] { -rip, -rip, -atten, -atten, -rip, -rip };
                }
                FilterMagChart.SetGapMode(6, true);
                FilterMagChart.SetParametricData(6, mx, my);
            }
        }

        // ==================================================================
        // TAB 5 EXTRAS: QUANTIZATION ERROR HISTOGRAM & CURSORS
        // ==================================================================
        private void RenderVerifyHistogram()
        {
            if (_vfyReport == null) return;
            ErrorHistogramResult h = FpgaMixedSignalEngine.ComputeErrorHistogram(
                _vfyReport.AlignedRef, _vfyReport.AlignedVivado, 31);
            VfySpecChart.ClearAll();
            VfySpecChart.SetAxisStyle("Error Bin (Vivado - Ref)", "Sample Count", AxisTickStyle.Plain, AxisTickStyle.Plain);
            PlotStemSeries(VfySpecChart, 3, 5, h.BinCenters, h.Counts);
            VfySpecLegendText.Text = h.Summary;
            VfySpecChart.ZoomExtents();
        }

        private void OnVfyCursorsToggled(object sender, RoutedEventArgs e)
        {
            if (_vfyReport == null) return;
            ToggleChartCursors(VfyTimeChart, VfyCursorsCheck, _vfyReport.TimeSeconds, _vfyReport.AlignedVivado);
            if (VfyCursorsCheck.IsChecked == true)
                UpdateCursorReadout(VfyTimeChart, VfyCursorReadout, true);
            else if (VfyCursorReadout != null)
                VfyCursorReadout.Text = "";
        }

        private void OnExportVfyCsv(object sender, RoutedEventArgs e)
        {
            if (_vfyReport == null) return;
            ExportTwoColumnsCsv("vivado_verify.csv", "time_s,input,sw_ref,vivado,error",
                _vfyReport.TimeSeconds, _vfyReport.AlignedInput, _vfyReport.AlignedRef, _vfyReport.AlignedVivado, _vfyReport.ResidualError);
        }

        // ==================================================================
        // TAB 6: FPGA IP CORES (CIC + COMP FIR, HALFBAND, DDS, CORDIC)
        // ==================================================================
        private void OnDesignCicComp(object sender, RoutedEventArgs e)
        {
            RunCicCompDesign();
            AnnounceSim("Tab 6A CIC + Compensation FIR + Halfband simulated");
        }

        private void RunCicCompDesign()
        {
            if (CicStagesBox == null) return;
            int n, r, inBits, compTaps;
            double fs, fEdge;
            if (!TryReadIntRange(CicStagesBox, "CIC Stages N", 1, 10, out n, CicSummaryBox)
                || !TryReadIntRange(CicRateBox, "CIC Rate R", 2, 1024, out r, CicSummaryBox)
                || !TryReadIntRange(CicInBitsBox, "Input Bits", 4, 32, out inBits, CicSummaryBox)
                || !TryReadIntRange(CicCompTapsBox, "Comp FIR Taps", 3, 255, out compTaps, CicSummaryBox)
                || !TryReadFiniteSi(CicFsBox, "Sample Rate Fs", 1000.0, 1e10, out fs, CicSummaryBox)
                || !TryReadFiniteSi(CicPassEdgeBox, "Passband Edge", 10.0, fs * 0.48, out fEdge, CicSummaryBox))
            {
                return;
            }

            var cfg = new CicDesignConfig
            {
                StagesN = n,
                RateChangeR = r,
                DifferentialDelayM = CicDelayMCombo.SelectedIndex == 1 ? 2 : 1,
                InputBits = inBits,
                SampleRateHz = Math.Max(1000.0, fs),
                PassbandEdgeHz = Math.Max(10.0, fEdge),
                CompFirTaps = compTaps,
                IsInterpolator = CicInterpCheck != null && CicInterpCheck.IsChecked == true
            };
            _cicResult = FpgaMixedSignalEngine.DesignCicAndCompensation(cfg);

            CicMagChart.ClearAll();
            CicMagChart.SetParametricData(0, _cicResult.FreqHz, _cicResult.CicMagDb);
            CicMagChart.SetParametricData(1, _cicResult.FreqHz, _cicResult.CompMagDb);
            CicMagChart.SetParametricData(2, _cicResult.FreqHz, _cicResult.CascadeMagDb);
            CicMagChart.ZoomExtents();

            CicStemChart.ClearAll();
            PlotStemSeries(CicStemChart, 2, 5, IndexAxis(_cicResult.CompFirTaps.Length), _cicResult.CompFirTaps);
            CicStemChart.ZoomExtents();

            CicSummaryBox.Text = _cicResult.Summary + Environment.NewLine + Environment.NewLine + _cicResult.CompCoeText;
        }

        private void OnDesignHalfband(object sender, RoutedEventArgs e)
        {
            int ord = 22;
            int.TryParse(HbOrderBox.Text.Trim(), out ord);
            _hbResult = FpgaMixedSignalEngine.DesignHalfbandFir(ord, WindowKind.Kaiser);

            CicMagChart.ClearAll();
            CicMagChart.SetAxisStyle("Normalized Freq (cycles/sample)", "Magnitude (dB)", AxisTickStyle.Plain, AxisTickStyle.Plain);
            CicMagChart.SetParametricData(2, _hbResult.FreqNorm, _hbResult.MagDb);
            CicMagChart.ZoomExtents();

            CicStemChart.ClearAll();
            PlotStemSeries(CicStemChart, 2, 5, IndexAxis(_hbResult.Taps.Length), _hbResult.Taps);
            CicStemChart.ZoomExtents();

            CicSummaryBox.Text = _hbResult.Summary + Environment.NewLine
                + "Notice every even tap away from center is EXACTLY 0.0 (saves ~50% DSP48 slices in Vivado FIR Compiler)!";
        }

        private void OnSaveCicCompCoe(object sender, RoutedEventArgs e)
        {
            if (_cicResult == null) RunCicCompDesign();
            var dlg = new SaveFileDialog { Filter = "Vivado COE (*.coe)|*.coe", FileName = "cic_comp_fir.coe" };
            if (dlg.ShowDialog() == true)
                File.WriteAllText(dlg.FileName, _cicResult.CompCoeText, Encoding.UTF8);
        }

        private void OnGenerateCicTestbench(object sender, RoutedEventArgs e)
        {
            if (_cicResult == null) RunCicCompDesign();
            string tb = VivadoTestbenchGenerator.GenerateCicTestbench(
                "cic_compiler_0", _cicResult.InputBits, _cicResult.FullOutputBits, _cicResult.RateChangeR, 256);
            var dlg = new SaveFileDialog { Filter = "Verilog Testbench (*.v)|*.v", FileName = "tb_cic_compiler_0.v" };
            if (dlg.ShowDialog() == true)
                File.WriteAllText(dlg.FileName, tb, Encoding.UTF8);
        }

        private void OnDdsSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || _suppressUiSync) return;
            _suppressUiSync = true;
            try { DdsLutBitsBox.Text = Math.Round(DdsLutSlider.Value).ToString(CultureInfo.InvariantCulture); }
            finally { _suppressUiSync = false; }
            RunDdsSimulation();
        }

        private void OnSimulateDds(object sender, RoutedEventArgs e)
        {
            RunDdsSimulation();
            AnnounceSim("Tab 6C DDS/NCO SFDR simulated");
        }

        private void RunDdsSimulation()
        {
            if (DdsClkBox == null) return;
            double clk, fOut;
            int accBits, lutBits, outBits;
            if (!TryReadFiniteSi(DdsClkBox, "DDS Clock", 1000.0, 2e10, out clk, DdsSummaryBox)
                || !TryReadFiniteSi(DdsFoutBox, "DDS Output Freq", 1.0, clk * 0.49, out fOut, DdsSummaryBox)
                || !TryReadIntRange(DdsAccBitsBox, "Phase Acc Bits", 8, 48, out accBits, DdsSummaryBox)
                || !TryReadIntRange(DdsLutBitsBox, "LUT Addr Bits", 4, 18, out lutBits, DdsSummaryBox)
                || !TryReadIntRange(DdsOutBitsBox, "Output Bits", 4, 24, out outBits, DdsSummaryBox))
            {
                return;
            }

            var cfg = new DdsConfig
            {
                ClockHz = Math.Max(1000.0, clk),
                OutputFreqHz = Math.Max(1.0, fOut),
                PhaseAccBits = accBits,
                LutAddrBits = lutBits,
                OutputBits = outBits,
                UsePhaseDither = DdsDitherCheck != null && DdsDitherCheck.IsChecked == true,
                UseTaylorCorrection = DdsTaylorCheck != null && DdsTaylorCheck.IsChecked == true,
                SampleCount = 2048
            };
            _ddsResult = FpgaMixedSignalEngine.SimulateDdsNco(cfg);

            DdsSpecChart.ClearAll();
            DdsSpecChart.SetParametricData(1, _ddsResult.FreqHz, _ddsResult.SpectrumDb);
            DdsSpecChart.ZoomExtents();

            int showN = Math.Min(256, _ddsResult.TimeSamples.Length);
            var tShow = new double[showN];
            var qShow = new double[showN];
            var iShow = new double[showN];
            for (int i = 0; i < showN; i++)
            {
                tShow[i] = i;
                qShow[i] = _ddsResult.TimeSamples[i];
                iShow[i] = _ddsResult.IdealSamples[i];
            }
            DdsTimeChart.ClearAll();
            DdsTimeChart.SetParametricData(4, tShow, iShow);
            DdsTimeChart.SetParametricData(2, tShow, qShow);
            DdsTimeChart.ZoomExtents();

            DdsSummaryBox.Text = _ddsResult.Summary + Environment.NewLine
                + "Phase Increment Word (PINC): 0x" + _ddsResult.PhaseIncrementWord.ToString("X", CultureInfo.InvariantCulture)
                + " (" + _ddsResult.PhaseIncrementWord + ")" + Environment.NewLine
                + "Predicted SFDR: unavailable (no calibrated combined phase/output model)" + Environment.NewLine
                + "Simulated windowed peak/spur estimate (leakage included): "
                + _ddsResult.MeasuredSfdrDbc.ToString("F2", CultureInfo.InvariantCulture) + " dBc" + Environment.NewLine
                + "Measured SNR / ENOB      : " + _ddsResult.SnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB / " + _ddsResult.EnobBits.ToString("F2", CultureInfo.InvariantCulture) + " bits";
        }

        private void OnGenerateDdsTestbench(object sender, RoutedEventArgs e)
        {
            if (_ddsResult == null) RunDdsSimulation();
            int accBits = 28, outBits = 14;
            int.TryParse(DdsAccBitsBox.Text.Trim(), out accBits);
            int.TryParse(DdsOutBitsBox.Text.Trim(), out outBits);
            string tb = VivadoTestbenchGenerator.GenerateDdsTestbench(
                "dds_compiler_0", accBits, outBits, _ddsResult.PhaseIncrementWord, 1024);
            var dlg = new SaveFileDialog { Filter = "Verilog Testbench (*.v)|*.v", FileName = "tb_dds_compiler_0.v" };
            if (dlg.ShowDialog() == true)
                File.WriteAllText(dlg.FileName, tb, Encoding.UTF8);
        }

        private void OnCordicSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || _suppressUiSync) return;
            _suppressUiSync = true;
            try { CordicIterBox.Text = Math.Round(CordicIterSlider.Value).ToString(CultureInfo.InvariantCulture); }
            finally { _suppressUiSync = false; }
            RunCordicSimulation();
        }

        private void OnRunCordic(object sender, RoutedEventArgs e)
        {
            RunCordicSimulation();
            AnnounceSim("Tab 6C Fixed-Point CORDIC vs Math.Sin/Cos simulated");
        }

        private void RunCordicSimulation()
        {
            if (CordicIterBox == null) return;
            int iters, bits;
            double ang, x, y;
            if (!TryReadIntRange(CordicIterBox, "CORDIC Iterations", 2, 26, out iters, CordicSummaryBox)
                || !TryReadIntRange(CordicBitsBox, "Data Bits", 6, 28, out bits, CordicSummaryBox)
                || !TryReadFiniteDouble(CordicAngleBox, "Angle (deg)", -1e6, 1e6, out ang, CordicSummaryBox)
                || !TryReadFiniteDouble(CordicXBox, "Input X", -1000.0, 1000.0, out x, CordicSummaryBox)
                || !TryReadFiniteDouble(CordicYBox, "Input Y", -1000.0, 1000.0, out y, CordicSummaryBox))
            {
                return;
            }

            var cfg = new CordicConfig
            {
                IsVectoring = CordicModeCombo != null && CordicModeCombo.SelectedIndex == 1,
                Iterations = iters,
                DataBits = bits,
                InputAngleDeg = ang,
                InputX = x,
                InputY = y
            };
            _cordicResult = FpgaMixedSignalEngine.SimulateCordic(cfg);

            CordicConvChart.ClearAll();
            CordicConvChart.SetParametricData(0, _cordicResult.IterAxis, _cordicResult.AngleErrorVsIterDeg);
            CordicConvChart.SetParametricData(1, _cordicResult.IterAxis, _cordicResult.MagErrorVsIterPct);
            CordicConvChart.ZoomExtents();

            CordicSummaryBox.Text = _cordicResult.Summary + Environment.NewLine
                + "True Target : (" + _cordicResult.TrueX.ToString("F6", CultureInfo.InvariantCulture) + ", " + _cordicResult.TrueY.ToString("F6", CultureInfo.InvariantCulture) + ") Ang=" + _cordicResult.TrueAngleDeg.ToString("F4", CultureInfo.InvariantCulture) + " deg" + Environment.NewLine
                + "CORDIC Out  : (" + _cordicResult.OutX.ToString("F6", CultureInfo.InvariantCulture) + ", " + _cordicResult.OutY.ToString("F6", CultureInfo.InvariantCulture) + ") Ang=" + _cordicResult.OutAngleDeg.ToString("F4", CultureInfo.InvariantCulture) + " deg";
        }

        private void OnGenerateCordicTestbench(object sender, RoutedEventArgs e)
        {
            bool vec = CordicModeCombo != null && CordicModeCombo.SelectedIndex == 1;
            int bits = 16;
            int.TryParse(CordicBitsBox.Text.Trim(), out bits);
            string tb = VivadoTestbenchGenerator.GenerateCordicTestbench("cordic_0", vec, bits);
            var dlg = new SaveFileDialog { Filter = "Verilog Testbench (*.v)|*.v", FileName = "tb_cordic_0.v" };
            if (dlg.ShowDialog() == true)
                File.WriteAllText(dlg.FileName, tb, Encoding.UTF8);
        }

        // ---- Sub-Tab 6E: Full DDC Receiver Chain (NCO + CIC + Comp + HB) ----
        private void OnSimulateDdcChain(object sender, RoutedEventArgs e)
        {
            RunDdcChainSimulation();
            AnnounceSim("Tab 6E Full DDC Receiver Chain simulated");
        }

        private void OnDdcSpecViewChanged(object sender, SelectionChangedEventArgs e)
        {
            if (IsLoaded && _ddcResult != null) RenderDdcCharts();
        }

        private void RunDdcChainSimulation()
        {
            if (DdcFsBox == null) return;
            double fsIn, fTone, fInterf, fNco;
            int lutBits, cicN, cicR, compTaps, hbOrd;
            if (!TryReadFiniteSi(DdcFsBox, "DDC Fs_in", 1000.0, 1e10, out fsIn, DdcSummaryBox)
                || !TryReadFiniteSi(DdcToneBox, "Desired Tone", 0.0, fsIn * 0.49, out fTone, DdcSummaryBox)
                || !TryReadFiniteSi(DdcInterfBox, "Interferer Freq", 0.0, fsIn * 0.49, out fInterf, DdcSummaryBox)
                || !TryReadFiniteSi(DdcNcoBox, "NCO Freq", 0.0, fsIn * 0.49, out fNco, DdcSummaryBox)
                || !TryReadIntRange(DdcLutBitsBox, "NCO LUT Bits", 4, 18, out lutBits, DdcSummaryBox)
                || !TryReadIntRange(DdcCicNBox, "CIC Stages N", 1, 8, out cicN, DdcSummaryBox)
                || !TryReadIntRange(DdcCicRBox, "CIC Rate R", 2, 256, out cicR, DdcSummaryBox)
                || !TryReadIntRange(DdcCompTapsBox, "Comp Taps", 3, 127, out compTaps, DdcSummaryBox)
                || !TryReadIntRange(DdcHbOrderBox, "Halfband Order", 6, 94, out hbOrd, DdcSummaryBox))
            {
                return;
            }

            var cfg = new DdcChainConfig
            {
                FsInHz = fsIn,
                CarrierPlusToneHz = fTone,
                InterfererHz = fInterf,
                NcoFreqHz = fNco,
                NcoLutBits = lutBits,
                CicStagesN = cicN,
                CicRateR = cicR,
                CompFirTaps = compTaps,
                HalfbandOrder = hbOrd,
                SampleCount = 4096
            };
            _ddcResult = FpgaMixedSignalEngine.SimulateDdcChain(cfg);
            RenderDdcCharts();

            DdcSummaryBox.Text = _ddcResult.Summary + Environment.NewLine
                + "Output Fs_out        : " + FormatSiHz(_ddcResult.OutputSampleRateHz) + " (Decimation x" + _ddcResult.TotalDecimation + ")" + Environment.NewLine
                + "CIC Reg Width        : " + _ddcResult.CicInfo.FullOutputBits + " bits" + Environment.NewLine
                + "Halfband Zero Taps   : " + (_ddcResult.HalfbandInfo.TotalTaps - _ddcResult.HalfbandInfo.NonZeroTaps)
                    + " / " + _ddcResult.HalfbandInfo.TotalTaps + " (saves " + _ddcResult.HalfbandInfo.MultiplierSavingsPct.ToString("F0", CultureInfo.InvariantCulture) + "% DSP48)" + Environment.NewLine
                + "Baseband Peak        : " + FormatSiHz(_ddcResult.BasebandToneMeasuredHz) + " (" + _ddcResult.BasebandPeakDb.ToString("F2", CultureInfo.InvariantCulture) + " dBFS)" + Environment.NewLine
                + "Interferer Rejection : " + _ddcResult.InterfererRejectionDb.ToString("F1", CultureInfo.InvariantCulture) + " dB | Baseband SNR: " + _ddcResult.BasebandSnrDb.ToString("F1", CultureInfo.InvariantCulture) + " dB";
        }

        private void RenderDdcCharts()
        {
            if (_ddcResult == null || DdcSpecChart == null) return;
            if (Tab6VcdWave != null) Tab6VcdWave.Visibility = Visibility.Collapsed;
            DdcSpecChart.Visibility = Visibility.Visible;
            bool showRf = DdcSpecViewCombo != null && DdcSpecViewCombo.SelectedIndex == 1;
            DdcSpecChart.ClearAll();
            if (showRf)
            {
                DdcSpecChart.SetAxisStyle("RF/IF Input Frequency (Hz)", "Magnitude (dBFS)", AxisTickStyle.Si, AxisTickStyle.Plain);
                DdcSpecChart.SetParametricData(0, _ddcResult.InputFreqHz, _ddcResult.InputSpecDb);
            }
            else
            {
                DdcSpecChart.SetAxisStyle("Baseband Offset Frequency (Hz)", "Magnitude (dBFS)", AxisTickStyle.Si, AxisTickStyle.Plain);
                DdcSpecChart.SetParametricData(2, _ddcResult.OutputFreqHz, _ddcResult.OutputSpecDb);
            }
            DdcSpecChart.ZoomExtents();

            DdcTimeChart.ClearAll();
            DdcTimeChart.SetParametricData(0, _ddcResult.OutputTimeS, _ddcResult.OutputI);
            DdcTimeChart.SetParametricData(1, _ddcResult.OutputTimeS, _ddcResult.OutputQ);
            DdcTimeChart.ZoomExtents();
        }

        // ==================================================================
        // TAB 7: MIXED-SIGNAL LAB (SAMPLING · ALIASING · ADC · ZOH)
        // ==================================================================
        private void OnMixedSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || _suppressUiSync) return;
            _suppressUiSync = true;
            try
            {
                if (ReferenceEquals(sender, MixF1Slider)) MixF1Box.Text = Math.Round(MixF1Slider.Value).ToString(CultureInfo.InvariantCulture);
                else if (ReferenceEquals(sender, MixFsSlider)) MixFsBox.Text = Math.Round(MixFsSlider.Value).ToString(CultureInfo.InvariantCulture);
                else if (ReferenceEquals(sender, MixBitsSlider)) MixBitsBox.Text = Math.Round(MixBitsSlider.Value).ToString(CultureInfo.InvariantCulture);
            }
            finally { _suppressUiSync = false; }

            if (MixAutoCheck != null && MixAutoCheck.IsChecked == true) RunMixedSignalLab();
        }

        private void OnMixedCheckChanged(object sender, RoutedEventArgs e)
        {
            if (IsLoaded && !_suppressUiSync) RunMixedSignalLab();
        }

        private void OnRunMixedSignal(object sender, RoutedEventArgs e)
        {
            RunMixedSignalLab();
            AnnounceSim("Tab 7 Mixed-Signal Aliasing/ZOH simulated");
        }

        private void RunMixedSignalLab()
        {
            if (MixF1Box == null) return;
            double f1, f2, fs, aaFc, recFc, durMs;
            int bits;
            if (!TryReadFiniteSi(MixF1Box, "Tone f1", 10.0, 1e8, out f1, MixMetricsBox)
                || !TryReadFiniteSi(MixF2Box, "Tone f2", 0.0, 1e8, out f2, MixMetricsBox)
                || !TryReadFiniteSi(MixFsBox, "Sample Rate Fs", 500.0, 1e8, out fs, MixMetricsBox)
                || !TryReadIntRange(MixBitsBox, "ADC Bits", 2, 16, out bits, MixMetricsBox)
                || !TryReadFiniteSi(MixAaFcBox, "AA Cutoff", 50.0, 1e8, out aaFc, MixMetricsBox)
                || !TryReadFiniteSi(MixReconFcBox, "Recon Cutoff", 50.0, 1e8, out recFc, MixMetricsBox)
                || !TryReadFiniteDouble(MixDurBox, "Duration (ms)", 0.5, 200.0, out durMs, MixMetricsBox))
            {
                return;
            }

            var cfg = new MixedSignalConfig
            {
                SignalFreqHz = f1,
                SignalFreq2Hz = f2,
                SampleRateHz = fs,
                AdcBits = bits,
                UseAntiAliasing = MixAaCheck != null && MixAaCheck.IsChecked == true,
                AntiAliasCutoffHz = aaFc,
                UseReconFilter = MixReconCheck != null && MixReconCheck.IsChecked == true,
                ReconCutoffHz = recFc,
                DurationMs = durMs
            };
            _mixResult = FpgaMixedSignalEngine.SimulateMixedSignalSampling(cfg);

            if (Tab7LogicBoard != null) Tab7LogicBoard.Visibility = Visibility.Collapsed;
            if (Tab7LogicBoardBtn != null) Tab7LogicBoardBtn.IsChecked = false;
            MixTimeChart.Visibility = Visibility.Visible;
            MixTimeChart.ClearAll();
            MixTimeChart.SetParametricData(4, _mixResult.TimeAnalogS, _mixResult.AnalogInputV);
            MixTimeChart.SetParametricData(0, _mixResult.TimeAnalogS, _mixResult.ZohWaveformV);
            MixTimeChart.SetParametricData(2, _mixResult.TimeAnalogS, _mixResult.ReconstructedV);
            MixTimeChart.SetParametricData(1, _mixResult.SampleTimeS, _mixResult.SampledQuantizedV);
            MixTimeChart.SetScatterMode(1, true);
            MixTimeChart.ZoomExtents();

            MixSpecChart.ClearAll();
            MixSpecChart.SetParametricData(4, _mixResult.SpecFreqHz, _mixResult.AnalogSpecDb);
            MixSpecChart.SetParametricData(0, _mixResult.SpecFreqHz, _mixResult.SampledSpecDb);
            MixSpecChart.SetParametricData(2, _mixResult.SpecFreqHz, _mixResult.ReconstructedSpecDb);
            MixSpecChart.SetPointMarkers(new[] { fs * 0.5, _mixResult.AliasedFreqHz }, new[] { "Nyquist fs/2", "f_alias" });
            MixSpecChart.ZoomExtents();

            MixMetricsBox.Text = _mixResult.Summary + Environment.NewLine
                + "Nyquist Limit fs/2 : " + FormatSiHz(fs * 0.5) + Environment.NewLine
                + "Primary Alias Freq : " + FormatSiHz(_mixResult.AliasedFreqHz) + (_mixResult.IsAliased ? " (FOLDED BACK!)" : " (No Aliasing)") + Environment.NewLine
                + "Ideal SQNR (6.02B) : " + _mixResult.TheoreticalSqnrDb.ToString("F2", CultureInfo.InvariantCulture) + " dB" + Environment.NewLine
                + "Model reference/error power ratio (NOT measured SINAD): " + _mixResult.MeasuredSinadDb.ToString("F2", CultureInfo.InvariantCulture) + " dB (single-tone ENOB N/A for two tones)" + Environment.NewLine
                + "ZOH sinc(f/fs) Drop: " + _mixResult.ZohDroopAtSignalDb.ToString("F2", CultureInfo.InvariantCulture) + " dB";
        }

        private void OnMixCursorsToggled(object sender, RoutedEventArgs e)
        {
            if (_mixResult == null) return;
            ToggleChartCursors(MixTimeChart, MixCursorsCheck, _mixResult.TimeAnalogS, _mixResult.ReconstructedV);
            if (MixCursorsCheck.IsChecked == true)
                UpdateCursorReadout(MixTimeChart, MixCursorReadout, true);
            else
                MixCursorReadout.Text = "■ Analog  ■ ZOH  ■ Recon  ● Samples";
        }

        private void OnExportMixedCsv(object sender, RoutedEventArgs e)
        {
            if (_mixResult == null) return;
            ExportTwoColumnsCsv("mixed_signal.csv", "time_s,analog_v,zoh_v,reconstructed_v",
                _mixResult.TimeAnalogS, _mixResult.AnalogInputV, _mixResult.ZohWaveformV, _mixResult.ReconstructedV);
        }

        // ==================================================================
        // TAB 8 EXTRAS: LIVE SLIDERS, STFT WATERFALL HEATMAP, CURSORS, GHOST
        // ==================================================================
        private void OnSbxSliderChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded || _suppressUiSync) return;
            _suppressUiSync = true;
            try
            {
                if (ReferenceEquals(sender, SbxF1Slider) && SbxF1Box != null)
                    SbxF1Box.Text = Math.Round(SbxF1Slider.Value).ToString(CultureInfo.InvariantCulture);
                else if (ReferenceEquals(sender, SbxNoiseSlider) && SbxNoiseBox != null)
                    SbxNoiseBox.Text = SbxNoiseSlider.Value.ToString("0.000", CultureInfo.InvariantCulture);
                else if (ReferenceEquals(sender, SbxAdcBitsSlider) && SbxAdcBitsBox != null)
                    SbxAdcBitsBox.Text = Math.Round(SbxAdcBitsSlider.Value).ToString(CultureInfo.InvariantCulture);
            }
            finally { _suppressUiSync = false; }

            if (SbxAutoLiveCheck != null && SbxAutoLiveCheck.IsChecked == true)
                RunSandboxPipeline();
        }

        private void OnSbxStftParamChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || SbxBottomModeCombo == null) return;
            if (SbxBottomModeCombo.SelectedIndex == 1) RenderSandboxHeatmap();
        }

        private void OnSbxBottomModeChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || SbxBottomModeCombo == null) return;
            bool heatmap = SbxBottomModeCombo.SelectedIndex == 1;
            SbxSpecChart.Visibility = heatmap ? Visibility.Collapsed : Visibility.Visible;
            SbxHeatmapChart.Visibility = heatmap ? Visibility.Visible : Visibility.Collapsed;
            if (heatmap) RenderSandboxHeatmap();
        }

        private void RenderSandboxHeatmap()
        {
            if (_sbxResult == null || SbxHeatmapChart == null) return;
            double fs = 48000.0;
            double.TryParse(SbxFsBox.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out fs);
            if (!(fs > 0.0)) fs = 48000.0;

            int[] nffts = { 128, 256, 512 };
            int[] hops = { 32, 64, 128 };
            int nfft = (SbxStftNfftCombo != null && SbxStftNfftCombo.SelectedIndex >= 0 && SbxStftNfftCombo.SelectedIndex < nffts.Length)
                ? nffts[SbxStftNfftCombo.SelectedIndex] : 256;
            int hop = (SbxStftHopCombo != null && SbxStftHopCombo.SelectedIndex >= 0 && SbxStftHopCombo.SelectedIndex < hops.Length)
                ? hops[SbxStftHopCombo.SelectedIndex] : 64;

            StftHeatmapResult stft = FpgaMixedSignalEngine.ComputeStftHeatmap(
                _sbxResult.ProcessedSignal, fs, nfft, hop);
            SbxHeatmapChart.SetAxisTitles("Time (s)", "Frequency (Hz)");
            SbxHeatmapChart.SetData(stft.PowerDb, 0.0, stft.TimeStepSeconds, 0.0, stft.FreqStepHz);
            SbxHeatmapChart.SetColorRange(stft.MinDb, stft.MaxDb);
            SbxHeatmapChart.ShowLegend(true);
            SbxHeatmapChart.FitToHome();
        }

        private void OnSbxCursorsToggled(object sender, RoutedEventArgs e)
        {
            if (_sbxResult == null) return;
            ToggleChartCursors(SbxTimeChart, SbxCursorsCheck, _sbxResult.TimeSeconds, _sbxResult.ProcessedSignal);
            if (SbxCursorsCheck.IsChecked == true)
                UpdateCursorReadout(SbxTimeChart, SbxCursorReadout, true);
            else
                SbxCursorReadout.Text = "■ Ideal  ■ Noisy+ADC  ■ Output  --- Ghost";
        }

        private void OnPinSbxGhost(object sender, RoutedEventArgs e)
        {
            if (_sbxResult == null) return;
            _sbxTimeGhostX = (double[])_sbxResult.TimeSeconds.Clone();
            _sbxTimeGhostY = (double[])_sbxResult.ProcessedSignal.Clone();
            _sbxSpecGhostX = (double[])_sbxResult.FreqHz.Clone();
            _sbxSpecGhostY = (double[])_sbxResult.ProcessedSpectrumDb.Clone();
            SbxTimeChart.SetParametricData(4, _sbxTimeGhostX, _sbxTimeGhostY);
            SbxSpecChart.SetParametricData(4, _sbxSpecGhostX, _sbxSpecGhostY);
        }

        private void OnExportSbxCsv(object sender, RoutedEventArgs e)
        {
            if (_sbxResult == null) return;
            ExportTwoColumnsCsv("sandbox_pipeline.csv", "time_s,clean,processed",
                _sbxResult.TimeSeconds, _sbxResult.CleanSignal, _sbxResult.ProcessedSignal);
        }

        // ==================================================================
        // TOP BAR: GUIDED LAB PRESETS + EXTENDED HTML REPORT
        // ==================================================================
        private void OnLabPresetChanged(object sender, SelectionChangedEventArgs e)
        {
            if (!IsLoaded || LabPresetCombo == null) return;
            int idx = LabPresetCombo.SelectedIndex;
            if (idx <= 0) return;

            ComboBoxItem selectedPreset = LabPresetCombo.SelectedItem as ComboBoxItem;
            if (selectedPreset == null || !IsDomainVisible(Convert.ToString(selectedPreset.Tag, CultureInfo.InvariantCulture)))
                return;

            _suppressUiSync = true;
            try
            {
                if (idx == 1) // RC Low-Pass
                {
                    CircuitTopoCombo.SelectedIndex = 0; CircuitNodeCombo.SelectedIndex = 0;
                    CircuitRBox.Text = "1k"; CircuitCBox.Text = "100n";
                    CircuitStimCombo.SelectedIndex = 0; CircuitFreqBox.Text = "auto";
                    MainTabs.SelectedItem = CircuitTabItem;
                    RunCircuitSimulation();
                }
                else if (idx == 2) // Underdamped RLC
                {
                    CircuitTopoCombo.SelectedIndex = 2; CircuitNodeCombo.SelectedIndex = 0;
                    CircuitRBox.Text = "120"; CircuitLBox.Text = "10m"; CircuitCBox.Text = "100n";
                    CircuitStimCombo.SelectedIndex = 0; CircuitFreqBox.Text = "auto";
                    MainTabs.SelectedItem = CircuitTabItem;
                    RunCircuitSimulation();
                }
                else if (idx == 3) // Op-Amp Sallen-Key GBWP & Slew
                {
                    ActModeCombo.SelectedIndex = 0; ActTopoCombo.SelectedIndex = 2;
                    ActR1Box.Text = "1k"; ActR2Box.Text = "1k"; ActC1Box.Text = "10n"; ActC2Box.Text = "10n";
                    ActGbwpBox.Text = "500k"; ActSlewBox.Text = "0.25"; ActFreqBox.Text = "15k"; ActAmpBox.Text = "2.2";
                    MainTabs.SelectedItem = ActiveTabItem;
                    RunActiveLab();
                }
                else if (idx == 4) // PID Control Loop (Cont vs ZOH)
                {
                    CtrlPlantCombo.SelectedIndex = 1; CtrlLoopKindCombo.SelectedIndex = 3;
                    CtrlWnBox.Text = "12"; CtrlZetaBox.Text = "0.2";
                    CtrlKpBox.Text = "3.0"; CtrlKiBox.Text = "12.0"; CtrlKdBox.Text = "0.25"; CtrlTsMsBox.Text = "25";
                    MainTabs.SelectedItem = ControlTabItem;
                    RunControlLab();
                }
                else if (idx == 5) // Nyquist Aliasing
                {
                    MixF1Box.Text = "6500"; MixF2Box.Text = "1200"; MixFsBox.Text = "10000";
                    MixBitsBox.Text = "6"; MixAaCheck.IsChecked = false; MixReconCheck.IsChecked = true;
                    MainTabs.SelectedItem = MixedTabItem;
                    RunMixedSignalLab();
                }
                else if (idx == 6) // CIC + Comp FIR
                {
                    CicStagesBox.Text = "4"; CicRateBox.Text = "16"; CicFsBox.Text = "1M"; CicPassEdgeBox.Text = "15k";
                    MainTabs.SelectedItem = FpgaTabItem;
                    FpgaSubTabs.SelectedIndex = 1;
                    RunCicCompDesign();
                }
                else if (idx == 7) // DDS SFDR
                {
                    DdsClkBox.Text = "100M"; DdsFoutBox.Text = "7.1M"; DdsAccBitsBox.Text = "28";
                    DdsLutBitsBox.Text = "8"; DdsOutBitsBox.Text = "14";
                    DdsDitherCheck.IsChecked = false; DdsTaylorCheck.IsChecked = false;
                    MainTabs.SelectedItem = FpgaTabItem;
                    FpgaSubTabs.SelectedIndex = 2;
                    RunDdsSimulation();
                }
                else if (idx == 8) // IIR Q12 DF-I vs DF-II Overflow
                {
                    FltFamilyCombo.SelectedIndex = 5;
                    FltOrderBox.Text = "6"; FltFc1Box.Text = "4000";
                    FltWordBitsBox.Text = "16"; FltFracBitsBox.Text = "11";
                    MainTabs.SelectedItem = FilterTabItem;
                    RunFilterDesign();
                    OnCompareIirStructures(null, null);
                }
                else if (idx == 9) // Audio: Analog IMD & RIAA Phono
                {
                    if (AudAnalogModeCombo != null) AudAnalogModeCombo.SelectedIndex = 2; // RIAA Phono
                    MainTabs.SelectedItem = AudioTabItem;
                    if (AudioSubTabs != null) AudioSubTabs.SelectedIndex = 1;
                    RunAudioAnalogLab();
                }
                else if (idx == 10) // Audio: TPDF Dither & Farina ESS
                {
                    if (AudDigModeCombo != null) AudDigModeCombo.SelectedIndex = 0;
                    MainTabs.SelectedItem = AudioTabItem;
                    if (AudioSubTabs != null) AudioSubTabs.SelectedIndex = 4;
                    RunAudioDigitalLab();
                }
                else if (idx == 11) // IEEE 1241/1057 Non-Coherent ADC & SineFit
                {
                    if (IeeeCoherentCheck != null) IeeeCoherentCheck.IsChecked = false;
                    if (IeeeAdcBitsBox != null) IeeeAdcBitsBox.Text = "10";
                    if (IeeeAdcFinBox != null) IeeeAdcFinBox.Text = "113456";
                    MainTabs.SelectedItem = IeeeTabItem;
                    if (IeeeSubTabs != null) IeeeSubTabs.SelectedIndex = 0;
                    RunIeee1241Lab();
                }
                else if (idx == 12) // IEEE Spectral: MUSIC Super-Res & CWT
                {
                    if (IeeeSpecF1Box != null) IeeeSpecF1Box.Text = "1000";
                    if (IeeeSpecF2Box != null) IeeeSpecF2Box.Text = "1022";
                    MainTabs.SelectedItem = IeeeTabItem;
                    if (IeeeSubTabs != null) IeeeSubTabs.SelectedIndex = 2;
                    RunIeeeSpectralLab();
                }
            }
            finally { _suppressUiSync = false; }
        }

        // ==================================================================
        // CHART / TAB PNG EXPORT (WPF RenderTargetBitmap -> PngBitmapEncoder)
        // ==================================================================
        private void OnExportActiveTabPng(object sender, RoutedEventArgs e)
        {
            if (MainTabs == null) return;
            var tab = MainTabs.SelectedItem as TabItem;
            var content = tab != null ? tab.Content as FrameworkElement : MainTabs;
            ExportVisualToPng(content ?? MainTabs, "dsp_lab_tab.png");
        }

        private void OnExportCircuitTimePng(object sender, RoutedEventArgs e) { ExportVisualToPng(CircuitTimeChart, "circuit_time.png"); }
        private void OnExportActPng(object sender, RoutedEventArgs e) { ExportVisualToPng(ActTopChart, "active_lab.png"); }
        private void OnExportCtrlPng(object sender, RoutedEventArgs e) { ExportVisualToPng(CtrlStepChart, "control_step.png"); }
        private void OnExportFilterPng(object sender, RoutedEventArgs e) { ExportVisualToPng(FilterMagChart, "filter_mag.png"); }
        private void OnExportVfyPng(object sender, RoutedEventArgs e) { ExportVisualToPng(VfyTimeChart, "vivado_verify.png"); }
        private void OnExportMixedPng(object sender, RoutedEventArgs e) { ExportVisualToPng(MixTimeChart, "mixed_signal.png"); }
        private void OnExportSbxPng(object sender, RoutedEventArgs e) { ExportVisualToPng(SbxTimeChart, "sandbox_time.png"); }

        private void OnSbxTimeZoomIn(object sender, RoutedEventArgs e) { if (SbxTimeChart != null) SbxTimeChart.ZoomIn(); }
        private void OnSbxTimeZoomOut(object sender, RoutedEventArgs e) { if (SbxTimeChart != null) SbxTimeChart.ZoomOut(); }
        private void OnSbxTimeFit(object sender, RoutedEventArgs e) { if (SbxTimeChart != null) SbxTimeChart.ZoomExtents(); }
        private void OnSbxSpecZoomIn(object sender, RoutedEventArgs e) { if (SbxSpecChart != null) SbxSpecChart.ZoomIn(); }
        private void OnSbxSpecZoomOut(object sender, RoutedEventArgs e) { if (SbxSpecChart != null) SbxSpecChart.ZoomOut(); }
        private void OnSbxSpecFit(object sender, RoutedEventArgs e) { if (SbxSpecChart != null) SbxSpecChart.ZoomExtents(); }

        private void ExportVisualToPng(FrameworkElement visual, string defaultFileName)
        {
            if (visual == null) return;
            int w = (int)Math.Ceiling(visual.ActualWidth);
            int h = (int)Math.Ceiling(visual.ActualHeight);
            if (w <= 8 || h <= 8)
            {
                GlobalHintText.Text = "PNG export skipped: target view has not been laid out yet.";
                return;
            }
            var dlg = new SaveFileDialog
            {
                Title = "Export Chart / View as PNG",
                Filter = "PNG Image (*.png)|*.png",
                FileName = defaultFileName
            };
            if (dlg.ShowDialog(this) != true) return;

            try
            {
                var rtb = new RenderTargetBitmap(w, h, 96.0, 96.0, PixelFormats.Pbgra32);
                rtb.Render(visual);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(rtb));
                using (var fs = File.Create(dlg.FileName))
                    encoder.Save(fs);
                GlobalHintText.Text = "Exported PNG -> " + dlg.FileName + " (" + w + "x" + h + ")";
            }
            catch (Exception ex)
            {
                GlobalHintText.Text = "PNG export failed: " + ex.Message;
            }
        }

        private void AppendCompleteLabHtmlSections(StringBuilder sb)
        {
            sb.AppendLine("<h2>Extended Analog, Control, FPGA IP &amp; Mixed-Signal Labs</h2><pre>");
            if (_actResult != null) sb.AppendLine("[Active Op-Amp] " + WebUtility.HtmlEncode(_actResult.Summary));
            if (_actIvResult != null) sb.AppendLine("[Diode I-V] " + WebUtility.HtmlEncode(_actIvResult.Summary));
            if (_actPwmResult != null) sb.AppendLine("[PWM-DAC] " + WebUtility.HtmlEncode(_actPwmResult.Summary));
            if (_actTrResult != null) sb.AppendLine("[Transistor Tracer] " + WebUtility.HtmlEncode(_actTrResult.Summary));
            if (_ctrlResult != null) sb.AppendLine("[Control Loop] " + WebUtility.HtmlEncode(_ctrlResult.Summary));
            if (_cicResult != null) sb.AppendLine("[FPGA CIC+Comp] " + WebUtility.HtmlEncode(_cicResult.Summary));
            if (_ddsResult != null) sb.AppendLine("[FPGA DDS/NCO] " + WebUtility.HtmlEncode(_ddsResult.Summary));
            if (_cordicResult != null) sb.AppendLine("[FPGA CORDIC] " + WebUtility.HtmlEncode(_cordicResult.Summary));
            if (_ddcResult != null) sb.AppendLine("[FPGA DDC Chain] " + WebUtility.HtmlEncode(_ddcResult.Summary));
            if (_mixResult != null) sb.AppendLine("[Mixed-Signal] " + WebUtility.HtmlEncode(_mixResult.Summary));
            AppendAudioLabHtmlSection(sb);
            AppendIeeeLabHtmlSection(sb);
            sb.AppendLine("</pre>");
        }
    }
}
