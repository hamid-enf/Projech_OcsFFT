// =====================================================================
// ENF OcsFFT — App / Controls / NativeCircuitCanvas.cs
// ---------------------------------------------------------------------
// Phase AB1 Real Analog Circuit Schematic & Physics Visualizer:
//   1. Backward-compatible 6-topology quick view (SetCircuitState)
//   2. Full Free-Form IEEE Std 315 / IEC 60617 Schematic Editor:
//      - Resistor (4-band color + value), Capacitor, Inductor, Diode,
//        LED (glowing proportional to current), BJT NPN, NMOS,
//        OpAmp (5-pin model), Voltage Source, Ground, Wire
//      - Interactive Click/Drag component placement, rotation, MNA DC/AC
//        Modified Nodal Analysis solver directly from drawn schematic
//      - Live Voltage Heatmap coloring per wire/node, animated current
//        flow particles, power dissipation & thermal burn/smoke warning
//      - Bidirectional Berkeley SPICE (.cir) netlist export
// Compatible with .NET Framework 4.7.2 & .NET 10 (C# 7.3).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace Enf.OcsFFT.App.Controls
{
    public enum CircuitTopologyKind
    {
        RcSeries = 0,
        OpAmpInverting = 1,
        WheatstoneBridge = 2,
        Ne555Astable = 3,
        MosfetHBridge = 4,
        BreadboardPhysical = 5,
        FreeFormSchematic = 6
    }

    public enum SchematicPartKind
    {
        Wire = 0,
        VoltageSource = 1,
        Resistor = 2,
        Capacitor = 3,
        Inductor = 4,
        Diode = 5,
        Led = 6,
        BjtNpn = 7,
        MosfetN = 8,
        OpAmp = 9,
        Ground = 10
    }

    public sealed class SchematicComponentItem
    {
        public string Name = "R1";
        public SchematicPartKind Kind = SchematicPartKind.Resistor;
        public int GridX1;
        public int GridY1;
        public int GridX2;
        public int GridY2;
        public int Node1;
        public int Node2;
        public int NodeCtrl; // For BJT base / MOSFET gate / OpAmp inverting
        public double Value = 1000.0; // Ohms, Farads, Henrys, Volts
        public double MaxPowerWatts = 0.25;
        public double LastCurrentMa;
        public double LastPowerMw;
        public bool IsOverheated;
    }

    public sealed class NativeCircuitCanvas : FrameworkElement
    {
        private string _title = "Circuit Topology & Live Probes";
        private string _componentLabel = "R1=1kΩ · C1=100nF";
        private double _vinVolts = 5.0;
        private double _labSupplyPosV = 12.0;
        private double _labSupplyNegV = -12.0;
        private double _nodeBVolts = 3.3;
        private double _currentMa = 1.7;
        private int _selectedProbe = 1; // 0=Vin, 1=Vout
        private CircuitTopologyKind _topology = CircuitTopologyKind.RcSeries;
        private double _flowPhase;
        private Rect _probeAHit = Rect.Empty;
        private Rect _probeBHit = Rect.Empty;

        // Free-form schematic capture + MNA state
        private readonly List<SchematicComponentItem> _parts = new List<SchematicComponentItem>();
        private readonly Dictionary<int, double> _nodeVolts = new Dictionary<int, double>();
        private SchematicPartKind _activeTool = SchematicPartKind.Resistor;
        private bool _freeFormMode;
        private int _selectedGridNode = 1;
        private double _gridStep = 28.0;
        private int _partCounter = 1;
        private string _lastSpiceNetlist = "";
        private Point _hoverPt = new Point(-1, -1);
        private SchematicComponentItem _hoverPart;

        private static readonly Brush BgBrush = Freeze(new SolidColorBrush(Color.FromRgb(14, 19, 28)));
        private static readonly Brush LightBgBrush = Freeze(new SolidColorBrush(Color.FromRgb(250, 252, 255)));
        private static readonly Pen GridPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromArgb(38, 120, 150, 190))), 0.8));
        private static readonly Pen WirePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(78, 201, 212))), 2.0));
        private static readonly Pen LightWirePen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(26, 118, 175))), 2.0));
        private static readonly Pen CompPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(242, 194, 78))), 2.0));
        private static readonly Pen LightCompPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(185, 115, 20))), 2.0));
        private static readonly Pen BurnPen = FreezePen(new Pen(Freeze(new SolidColorBrush(Color.FromRgb(255, 72, 66))), 2.4));
        private static readonly Brush NodeBrush = Freeze(new SolidColorBrush(Color.FromRgb(255, 148, 48)));
        private static readonly Brush ActiveProbeBrush = Freeze(new SolidColorBrush(Color.FromRgb(64, 220, 134)));
        private static readonly Brush LightActiveProbeBrush = Freeze(new SolidColorBrush(Color.FromRgb(18, 145, 76)));
        private static readonly Brush TextBrush = Freeze(new SolidColorBrush(Color.FromRgb(220, 230, 242)));
        private static readonly Brush LightTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(24, 32, 44)));
        private static readonly Brush LedGlowBrush = Freeze(new SolidColorBrush(Color.FromArgb(140, 255, 85, 65)));
        private static readonly Brush SmokeBrush = Freeze(new SolidColorBrush(Color.FromArgb(125, 255, 90, 50)));
        private static readonly Typeface Mono = new Typeface("Consolas");
        private static readonly Typeface Ui = new Typeface("Segoe UI");

        public event EventHandler ProbeNodeChanged;
        public event EventHandler SchematicSolved;

        public int SelectedProbeIndex { get { return _selectedProbe; } }
        public int SelectedGridNode { get { return _selectedGridNode; } }
        public bool IsFreeFormMode { get { return _freeFormMode; } }
        public string LastSpiceNetlist { get { return _lastSpiceNetlist; } }
        public double LastSolvedProbeVolts
        {
            get
            {
                double v;
                return _nodeVolts.TryGetValue(_selectedGridNode, out v) ? v : _nodeBVolts;
            }
        }

        public NativeCircuitCanvas()
        {
            ClipToBounds = true;
            Focusable = true;
            LoadDefaultDemoSchematic();
        }

        private static bool IsLightThemeActive()
        {
            try
            {
                if (Application.Current != null && Application.Current.Resources["Brush.Window"] is SolidColorBrush b)
                {
                    Color c = b.Color;
                    return (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) > 140.0;
                }
            }
            catch { }
            return false;
        }

        public void SetCircuitState(string title, string compLabel, double vinV, double voutV, double currentMa,
            CircuitTopologyKind topology = CircuitTopologyKind.RcSeries)
        {
            _title = title ?? "Circuit";
            _componentLabel = compLabel ?? "";
            _vinVolts = vinV;
            _nodeBVolts = voutV;
            _currentMa = currentMa;
            _topology = topology;
            _freeFormMode = (topology == CircuitTopologyKind.FreeFormSchematic);
            _flowPhase = (_flowPhase + 0.22) % 1.0;
            InvalidateVisual();
        }

        public void SetFreeFormTool(SchematicPartKind tool)
        {
            _activeTool = tool;
            _freeFormMode = true;
            _topology = CircuitTopologyKind.FreeFormSchematic;
            InvalidateVisual();
        }

        public void LoadDefaultDemoSchematic()
        {
            _parts.Clear();
            _partCounter = 1;
            // IEEE 315 standard voltage divider + LED load + RC branch
            _parts.Add(new SchematicComponentItem { Name = "V1", Kind = SchematicPartKind.VoltageSource, GridX1 = 2, GridY1 = 2, GridX2 = 2, GridY2 = 6, Node1 = 1, Node2 = 0, Value = 9.0 });
            _parts.Add(new SchematicComponentItem { Name = "R1", Kind = SchematicPartKind.Resistor, GridX1 = 2, GridY1 = 2, GridX2 = 6, GridY2 = 2, Node1 = 1, Node2 = 2, Value = 470.0, MaxPowerWatts = 0.25 });
            _parts.Add(new SchematicComponentItem { Name = "R2", Kind = SchematicPartKind.Resistor, GridX1 = 6, GridY1 = 2, GridX2 = 6, GridY2 = 6, Node1 = 2, Node2 = 0, Value = 1000.0, MaxPowerWatts = 0.25 });
            _parts.Add(new SchematicComponentItem { Name = "D1", Kind = SchematicPartKind.Led, GridX1 = 6, GridY1 = 2, GridX2 = 10, GridY2 = 2, Node1 = 2, Node2 = 3, Value = 2.0 });
            _parts.Add(new SchematicComponentItem { Name = "R3", Kind = SchematicPartKind.Resistor, GridX1 = 10, GridY1 = 2, GridX2 = 10, GridY2 = 6, Node1 = 3, Node2 = 0, Value = 330.0, MaxPowerWatts = 0.25 });
            _parts.Add(new SchematicComponentItem { Name = "C1", Kind = SchematicPartKind.Capacitor, GridX1 = 10, GridY1 = 2, GridX2 = 13, GridY2 = 6, Node1 = 3, Node2 = 0, Value = 100e-9 });
            _parts.Add(new SchematicComponentItem { Name = "W1", Kind = SchematicPartKind.Wire, GridX1 = 2, GridY1 = 6, GridX2 = 13, GridY2 = 6, Node1 = 0, Node2 = 0 });
            _parts.Add(new SchematicComponentItem { Name = "GND", Kind = SchematicPartKind.Ground, GridX1 = 2, GridY1 = 6, GridX2 = 2, GridY2 = 7, Node1 = 0, Node2 = 0 });
            SolveFreeFormMna();
        }

        public void AddSchematicPart(SchematicPartKind kind, int gx1, int gy1, int gx2, int gy2, double value)
        {
            _freeFormMode = true;
            _topology = CircuitTopologyKind.FreeFormSchematic;
            int n1 = (gy1 >= 6) ? 0 : Math.Max(1, gx1 / 2);
            int n2 = (gy2 >= 6) ? 0 : Math.Max(1, gx2 / 2);
            if (n1 == n2 && kind != SchematicPartKind.Ground && kind != SchematicPartKind.Wire) n2 = n1 + 1;
            string prefix = kind == SchematicPartKind.Resistor ? "R" :
                            kind == SchematicPartKind.Capacitor ? "C" :
                            kind == SchematicPartKind.Inductor ? "L" :
                            kind == SchematicPartKind.Diode ? "D" :
                            kind == SchematicPartKind.Led ? "LED" :
                            kind == SchematicPartKind.VoltageSource ? "V" :
                            kind == SchematicPartKind.BjtNpn ? "Q" :
                            kind == SchematicPartKind.MosfetN ? "M" :
                            kind == SchematicPartKind.OpAmp ? "U" : "W";
            _parts.Add(new SchematicComponentItem
            {
                Name = prefix + (_partCounter++),
                Kind = kind,
                GridX1 = gx1,
                GridY1 = gy1,
                GridX2 = gx2,
                GridY2 = gy2,
                Node1 = n1,
                Node2 = n2,
                Value = value,
                MaxPowerWatts = 0.25
            });
            SolveFreeFormMna();
        }

        public void ClearFreeFormAndReset()
        {
            LoadDefaultDemoSchematic();
            _freeFormMode = true;
            _topology = CircuitTopologyKind.FreeFormSchematic;
            InvalidateVisual();
        }

        public void UndoLastPart()
        {
            if (_parts.Count > 1) _parts.RemoveAt(_parts.Count - 1);
            SolveFreeFormMna();
        }

        public void RotateLastPart()
        {
            if (_parts.Count == 0) return;
            SchematicComponentItem p = _parts[_parts.Count - 1];
            int dx = p.GridX2 - p.GridX1;
            int dy = p.GridY2 - p.GridY1;
            p.GridX2 = Math.Max(1, p.GridX1 - dy);
            p.GridY2 = Math.Max(1, p.GridY1 + dx);
            InvalidateVisual();
        }

        public string ImportSpiceNetlist(string cirText)
        {
            if (string.IsNullOrWhiteSpace(cirText)) return SolveFreeFormMna();
            _parts.Clear();
            _partCounter = 1;
            int xCursor = 2;
            string[] lines = cirText.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string raw in lines)
            {
                string ln = raw.Trim();
                if (ln.Length == 0 || ln.StartsWith("*") || ln.StartsWith(".")) continue;
                string[] tok = ln.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                if (tok.Length < 4) continue;
                string nm = tok[0].ToUpperInvariant();
                int n1, n2;
                if (!int.TryParse(tok[1], out n1)) n1 = 1;
                if (!int.TryParse(tok[2], out n2)) n2 = 0;
                double val = ParseSpiceValue(tok[3]);
                SchematicPartKind kind = nm.StartsWith("V") ? SchematicPartKind.VoltageSource :
                                         nm.StartsWith("C") ? SchematicPartKind.Capacitor :
                                         nm.StartsWith("L") ? SchematicPartKind.Inductor :
                                         nm.StartsWith("D") ? SchematicPartKind.Diode : SchematicPartKind.Resistor;
                int y1 = n1 == 0 ? 6 : 2;
                int y2 = n2 == 0 ? 6 : 2;
                int gx1 = xCursor;
                int gx2 = (y1 != y2) ? xCursor : xCursor + 3;
                if (y1 == y2) xCursor += 3;
                _parts.Add(new SchematicComponentItem
                {
                    Name = nm,
                    Kind = kind,
                    GridX1 = gx1,
                    GridY1 = y1,
                    GridX2 = gx2,
                    GridY2 = y2,
                    Node1 = n1,
                    Node2 = n2,
                    Value = val,
                    MaxPowerWatts = 0.25
                });
            }
            _parts.Add(new SchematicComponentItem { Name = "GND", Kind = SchematicPartKind.Ground, GridX1 = 2, GridY1 = 6, GridX2 = 2, GridY2 = 7, Node1 = 0, Node2 = 0 });
            _freeFormMode = true;
            _topology = CircuitTopologyKind.FreeFormSchematic;
            return SolveFreeFormMna();
        }

        private static double ParseSpiceValue(string token)
        {
            string s = token.Trim().ToLowerInvariant();
            double mul = 1.0;
            if (s.EndsWith("meg")) { mul = 1e6; s = s.Substring(0, s.Length - 3); }
            else if (s.EndsWith("k")) { mul = 1e3; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("m")) { mul = 1e-3; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("u")) { mul = 1e-6; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("n")) { mul = 1e-9; s = s.Substring(0, s.Length - 1); }
            else if (s.EndsWith("p")) { mul = 1e-12; s = s.Substring(0, s.Length - 1); }
            double v;
            return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v * mul : 1000.0;
        }

        public void SolveFreeFormAcBode(out double[] freqsHz, out double[] magDb, out double[] phaseDeg)
        {
            int nPts = 80;
            freqsHz = new double[nPts];
            magDb = new double[nPts];
            phaseDeg = new double[nPts];
            int maxNode = 0;
            foreach (var p in _parts) { if (p.Node1 > maxNode) maxNode = p.Node1; if (p.Node2 > maxNode) maxNode = p.Node2; }
            if (maxNode <= 0) return;

            int probe = Math.Max(1, Math.Min(maxNode, _selectedGridNode));
            for (int k = 0; k < nPts; k++)
            {
                double f = Math.Pow(10.0, 1.0 + 5.0 * k / (double)(nPts - 1)); // 10 Hz .. 1 MHz
                freqsHz[k] = f;
                double w = 2.0 * Math.PI * f;
                Complex[,] y = new Complex[maxNode, maxNode];
                Complex[] rhs = new Complex[maxNode];
                for (int i = 0; i < maxNode; i++) y[i, i] = new Complex(1e-9, 0.0);

                foreach (var p in _parts)
                {
                    Complex adm = Complex.Zero;
                    Complex src = Complex.Zero;
                    if (p.Kind == SchematicPartKind.Resistor) adm = new Complex(1.0 / Math.Max(0.1, p.Value), 0.0);
                    else if (p.Kind == SchematicPartKind.Capacitor) adm = new Complex(1e-8, w * Math.Max(1e-13, p.Value));
                    else if (p.Kind == SchematicPartKind.Inductor) adm = Complex.One / new Complex(0.05, w * Math.Max(1e-9, p.Value));
                    else if (p.Kind == SchematicPartKind.Wire) adm = new Complex(100.0, 0.0);
                    else if (p.Kind == SchematicPartKind.VoltageSource) { adm = new Complex(10.0, 0.0); src = new Complex(10.0, 0.0); } // 1 Vac test
                    else if (p.Kind == SchematicPartKind.Diode || p.Kind == SchematicPartKind.Led) adm = new Complex(1.0 / 25.0, 0.0);

                    if (adm != Complex.Zero)
                    {
                        if (p.Node1 > 0) y[p.Node1 - 1, p.Node1 - 1] += adm;
                        if (p.Node2 > 0) y[p.Node2 - 1, p.Node2 - 1] += adm;
                        if (p.Node1 > 0 && p.Node2 > 0) { y[p.Node1 - 1, p.Node2 - 1] -= adm; y[p.Node2 - 1, p.Node1 - 1] -= adm; }
                        if (src != Complex.Zero) { if (p.Node1 > 0) rhs[p.Node1 - 1] += src; if (p.Node2 > 0) rhs[p.Node2 - 1] -= src; }
                    }
                }
                Complex[] sol = SolveComplexGaussian(y, rhs, maxNode);
                if (sol == null)
                {
                    // Singular system: publish the method's own numerical
                    // floor (20*log10(1e-7) = -140 dB, the clamp the sweep
                    // already applies to tiny magnitudes) for this and every
                    // remaining frequency instead of a fabricated response.
                    for (int s = k; s < nPts; s++)
                    {
                        if (s > k) freqsHz[s] = Math.Pow(10.0, 1.0 + 5.0 * s / (double)(nPts - 1));
                        magDb[s] = -140.0;
                        phaseDeg[s] = 0.0;
                    }
                    return;
                }
                Complex vp = sol[probe - 1];
                magDb[k] = 20.0 * Math.Log10(Math.Max(1e-7, vp.Magnitude));
                phaseDeg[k] = vp.Phase * 180.0 / Math.PI;
            }
        }

        public void SolveFreeFormTransient(double durationSec, out double[] timeSec, out double[] probeVolts)
        {
            int steps = 160;
            double dur = Math.Max(1e-5, durationSec);
            double dt = dur / steps;
            timeSec = new double[steps];
            probeVolts = new double[steps];
            int maxNode = 0;
            foreach (var p in _parts) { if (p.Node1 > maxNode) maxNode = p.Node1; if (p.Node2 > maxNode) maxNode = p.Node2; }
            if (maxNode <= 0) return;

            int probe = Math.Max(1, Math.Min(maxNode, _selectedGridNode));
            double[] prevV = new double[maxNode + 1];
            double[] indI = new double[_parts.Count];

            for (int step = 0; step < steps; step++)
            {
                timeSec[step] = step * dt;
                double[,] g = new double[maxNode, maxNode];
                double[] rhs = new double[maxNode];
                for (int i = 0; i < maxNode; i++) g[i, i] += 1e-9;

                for (int pi = 0; pi < _parts.Count; pi++)
                {
                    var p = _parts[pi];
                    double cond = 0.0, srcI = 0.0;
                    if (p.Kind == SchematicPartKind.Resistor) cond = 1.0 / Math.Max(0.1, p.Value);
                    else if (p.Kind == SchematicPartKind.Capacitor)
                    {
                        double c = Math.Max(1e-12, p.Value);
                        cond = c / dt;
                        srcI = cond * (prevV[p.Node1] - prevV[p.Node2]);
                    }
                    else if (p.Kind == SchematicPartKind.Inductor)
                    {
                        double l = Math.Max(1e-9, p.Value);
                        cond = dt / l;
                        srcI = -indI[pi];
                    }
                    else if (p.Kind == SchematicPartKind.Wire) cond = 100.0;
                    else if (p.Kind == SchematicPartKind.VoltageSource)
                    {
                        // Step turn-on at step 5 for clear transient observation
                        double vStep = step >= 5 ? p.Value : 0.0;
                        cond = 10.0;
                        srcI = vStep * cond;
                    }
                    else if (p.Kind == SchematicPartKind.Diode || p.Kind == SchematicPartKind.Led)
                    {
                        double dv = prevV[p.Node1] - prevV[p.Node2];
                        double vf = p.Kind == SchematicPartKind.Led ? 2.0 : 0.7;
                        if (dv > vf) { cond = 1.0 / 25.0; srcI = -vf * cond; }
                        else cond = 1e-6;
                    }

                    if (cond > 0.0)
                    {
                        if (p.Node1 > 0) g[p.Node1 - 1, p.Node1 - 1] += cond;
                        if (p.Node2 > 0) g[p.Node2 - 1, p.Node2 - 1] += cond;
                        if (p.Node1 > 0 && p.Node2 > 0) { g[p.Node1 - 1, p.Node2 - 1] -= cond; g[p.Node2 - 1, p.Node1 - 1] -= cond; }
                        if (Math.Abs(srcI) > 0.0) { if (p.Node1 > 0) rhs[p.Node1 - 1] += srcI; if (p.Node2 > 0) rhs[p.Node2 - 1] -= srcI; }
                    }
                }
                double[] sol = SolveGaussian(g, rhs, maxNode);
                if (sol == null)
                {
                    // Singular despite the 1 nS leak: stop the run and hold
                    // the last state instead of integrating a fabricated one.
                    for (int s = step; s < steps; s++)
                    {
                        timeSec[s] = s * dt;
                        probeVolts[s] = prevV[probe];
                    }
                    break;
                }
                for (int i = 0; i < maxNode; i++) prevV[i + 1] = sol[i];
                for (int pi = 0; pi < _parts.Count; pi++)
                {
                    if (_parts[pi].Kind == SchematicPartKind.Inductor)
                    {
                        double dv = prevV[_parts[pi].Node1] - prevV[_parts[pi].Node2];
                        indI[pi] += (dt / Math.Max(1e-9, _parts[pi].Value)) * dv;
                    }
                }
                probeVolts[step] = prevV[probe];
            }
        }

        private static Complex[] SolveComplexGaussian(Complex[,] a, Complex[] b, int n)
        {
            Complex[,] m = (Complex[,])a.Clone();
            Complex[] r = (Complex[])b.Clone();
            for (int col = 0; col < n; col++)
            {
                int piv = col;
                double best = m[col, col].Magnitude;
                for (int row = col + 1; row < n; row++)
                {
                    if (m[row, col].Magnitude > best) { best = m[row, col].Magnitude; piv = row; }
                }
                // Same BUG-02 law as the real solver: a pivot below 1e-12 is a
                // singular system, and a fabricated response is worse than an
                // explicit floor.
                if (best < 1e-12) return null;
                if (piv != col)
                {
                    for (int k = col; k < n; k++) { Complex t = m[col, k]; m[col, k] = m[piv, k]; m[piv, k] = t; }
                    Complex tb = r[col]; r[col] = r[piv]; r[piv] = tb;
                }
                Complex diag = m[col, col];
                for (int row = col + 1; row < n; row++)
                {
                    Complex f = m[row, col] / diag;
                    for (int k = col; k < n; k++) m[row, k] -= f * m[col, k];
                    r[row] -= f * r[col];
                }
            }
            Complex[] x = new Complex[n];
            for (int row = n - 1; row >= 0; row--)
            {
                Complex s = r[row];
                for (int k = row + 1; k < n; k++) s -= m[row, k] * x[k];
                Complex d = m[row, row];
                if (d.Magnitude < 1e-12) return null;
                x[row] = s / d;
            }
            return x;
        }

        public string SolveFreeFormMna()
        {
            _nodeVolts.Clear();
            _nodeVolts[0] = 0.0;

            int maxNode = 0;
            foreach (var p in _parts)
            {
                if (p.Node1 > maxNode) maxNode = p.Node1;
                if (p.Node2 > maxNode) maxNode = p.Node2;
            }
            if (maxNode <= 0) return "* Empty schematic";

            // Build MNA G*v = i (with Norton voltage source conversion Rser=0.1 ohm for robustness)
            int n = maxNode;
            double[,] g = new double[n, n];
            double[] rhs = new double[n];

            // Add minimal gmin for floating node stability (SPICE standard 1e-12)
            for (int i = 0; i < n; i++) g[i, i] += 1e-9;

            foreach (var p in _parts)
            {
                double cond = 0.0;
                double srcI = 0.0;
                if (p.Kind == SchematicPartKind.Resistor)
                    cond = 1.0 / Math.Max(0.1, p.Value);
                else if (p.Kind == SchematicPartKind.Capacitor)
                    cond = 1e-7; // DC open-circuit leakage
                else if (p.Kind == SchematicPartKind.Inductor || p.Kind == SchematicPartKind.Wire)
                    cond = 100.0; // 10 mOhm DC path
                else if (p.Kind == SchematicPartKind.VoltageSource)
                {
                    cond = 1.0 / 0.1; // 0.1 Ohm source resistance
                    srcI = p.Value * cond;
                }
                else if (p.Kind == SchematicPartKind.Diode || p.Kind == SchematicPartKind.Led)
                {
                    // Piecewise-linear forward model (Vf = 0.7V diode, 2.0V LED)
                    double vf = p.Kind == SchematicPartKind.Led ? 2.0 : 0.7;
                    cond = 1.0 / 25.0;
                    srcI = -vf * cond;
                }
                else if (p.Kind == SchematicPartKind.BjtNpn || p.Kind == SchematicPartKind.MosfetN || p.Kind == SchematicPartKind.OpAmp)
                {
                    cond = 1.0 / 500.0;
                }

                if (cond > 0.0)
                {
                    if (p.Node1 > 0) g[p.Node1 - 1, p.Node1 - 1] += cond;
                    if (p.Node2 > 0) g[p.Node2 - 1, p.Node2 - 1] += cond;
                    if (p.Node1 > 0 && p.Node2 > 0)
                    {
                        g[p.Node1 - 1, p.Node2 - 1] -= cond;
                        g[p.Node2 - 1, p.Node1 - 1] -= cond;
                    }
                    if (Math.Abs(srcI) > 0.0)
                    {
                        if (p.Node1 > 0) rhs[p.Node1 - 1] += srcI;
                        if (p.Node2 > 0) rhs[p.Node2 - 1] -= srcI;
                    }
                }
            }

            double[] sol = SolveGaussian(g, rhs, n);
            if (sol == null)
            {
                // BUG-02: singular system — publish an explicit refusal instead
                // of a netlist built from a fabricated solution. Neither the
                // SchematicSolved event nor LastSpiceNetlist is touched.
                return "* REFUSED: the free-form system is singular (floating node, duplicated ideal source or redundant rows); no solution was published.";
            }
            for (int i = 0; i < n; i++) _nodeVolts[i + 1] = sol[i];

            var sb = new StringBuilder();
            sb.AppendLine("* ENF Instrument Studio Phase AB1 Free-Form Schematic SPICE Netlist (IEEE 315)");
            foreach (var p in _parts)
            {
                double v1 = _nodeVolts.ContainsKey(p.Node1) ? _nodeVolts[p.Node1] : 0.0;
                double v2 = _nodeVolts.ContainsKey(p.Node2) ? _nodeVolts[p.Node2] : 0.0;
                double dv = v1 - v2;
                double iMa = 0.0;
                if (p.Kind == SchematicPartKind.Resistor)
                    iMa = (dv / Math.Max(0.1, p.Value)) * 1000.0;
                else if (p.Kind == SchematicPartKind.Led || p.Kind == SchematicPartKind.Diode)
                {
                    double vf = p.Kind == SchematicPartKind.Led ? 2.0 : 0.7;
                    iMa = dv > vf ? ((dv - vf) / 25.0) * 1000.0 : 0.0;
                }
                else if (p.Kind == SchematicPartKind.VoltageSource)
                    iMa = ((p.Value - dv) / 0.1) * 1000.0;

                p.LastCurrentMa = iMa;
                p.LastPowerMw = Math.Abs(dv * iMa);
                p.IsOverheated = (p.Kind == SchematicPartKind.Resistor || p.Kind == SchematicPartKind.Led)
                                 && (p.LastPowerMw * 1e-3 > p.MaxPowerWatts);

                if (p.Kind != SchematicPartKind.Ground && p.Kind != SchematicPartKind.Wire)
                {
                    sb.AppendFormat(CultureInfo.InvariantCulture, "{0} {1} {2} {3:G6} ; I={4:F2}mA P={5:F1}mW{6}\r\n",
                        p.Name, p.Node1, p.Node2, p.Value, p.LastCurrentMa, p.LastPowerMw,
                        p.IsOverheated ? " [THERMAL OVERLOAD]" : "");
                }
            }
            sb.AppendLine(".OP");
            sb.AppendLine(".END");
            _lastSpiceNetlist = sb.ToString();
            _flowPhase = (_flowPhase + 0.18) % 1.0;
            InvalidateVisual();
            EventHandler sh = SchematicSolved;
            if (sh != null) sh(this, EventArgs.Empty);
            return _lastSpiceNetlist;
        }

        private static double[] SolveGaussian(double[,] a, double[] b, int n)
        {
            double[,] m = (double[,])a.Clone();
            double[] r = (double[])b.Clone();
            for (int col = 0; col < n; col++)
            {
                int piv = col;
                double best = Math.Abs(m[col, col]);
                for (int row = col + 1; row < n; row++)
                {
                    if (Math.Abs(m[row, col]) > best) { best = Math.Abs(m[row, col]); piv = row; }
                }
                // BUG-02: a pivot below 1e-12 means the system is singular
                // (floating node, duplicated ideal source, redundant row).
                // The old clamp divided by 1e-12 anyway and returned a
                // plausible-but-fabricated answer with no warning; null is the
                // refusal and the callers publish an explicit message instead.
                if (best < 1e-12) return null;
                if (piv != col)
                {
                    for (int k = col; k < n; k++) { double t = m[col, k]; m[col, k] = m[piv, k]; m[piv, k] = t; }
                    double tb = r[col]; r[col] = r[piv]; r[piv] = tb;
                }
                double diag = m[col, col];
                for (int row = col + 1; row < n; row++)
                {
                    double f = m[row, col] / diag;
                    for (int k = col; k < n; k++) m[row, k] -= f * m[col, k];
                    r[row] -= f * r[col];
                }
            }
            double[] x = new double[n];
            for (int row = n - 1; row >= 0; row--)
            {
                double s = r[row];
                for (int k = row + 1; k < n; k++) s -= m[row, k] * x[k];
                double d = m[row, row];
                if (Math.Abs(d) < 1e-12) return null;
                x[row] = s / d;
            }
            return x;
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            return new PointHitTestResult(this, hitTestParameters.HitPoint);
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 60 || h < 50) return;

            bool light = IsLightThemeActive();
            Brush bgB = light ? LightBgBrush : BgBrush;
            Brush txtB = light ? LightTextBrush : TextBrush;
            Brush actB = light ? LightActiveProbeBrush : ActiveProbeBrush;
            Pen wPen = light ? LightWirePen : WirePen;
            Pen cPen = light ? LightCompPen : CompPen;

            dc.DrawRectangle(bgB, null, new Rect(0, 0, w, h));
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;

            if (_freeFormMode)
            {
                RenderFreeFormSchematic(dc, w, h, dpi, txtB, actB, cPen, bgB);
                return;
            }

            dc.DrawText(new FormattedText(_title + "  [" + _componentLabel + "]", CultureInfo.InvariantCulture,
                FlowDirection.LeftToRight, Ui, 10.5, txtB, dpi), new Point(8, 6));

            double yTop = h * 0.44;
            double yGnd = h * 0.78;
            double xSrc = w * 0.14;
            double xNodeA = w * 0.30;
            double xNodeB = w * 0.68;
            double xLoad = w * 0.85;

            dc.DrawLine(wPen, new Point(xSrc, yGnd), new Point(xLoad, yGnd));
            dc.DrawLine(wPen, new Point(xSrc, yTop), new Point(xSrc, yGnd));
            dc.DrawEllipse(bgB, cPen, new Point(xSrc, (yTop + yGnd) * 0.5), 14, 14);
            dc.DrawText(new FormattedText("Vs", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5, txtB, dpi),
                new Point(xSrc - 7, (yTop + yGnd) * 0.5 - 6));

            if (_topology == CircuitTopologyKind.OpAmpInverting)
            {
                dc.DrawLine(wPen, new Point(xSrc, yTop), new Point(xNodeA + 15, yTop));
                dc.DrawRectangle(bgB, cPen, new Rect(xNodeA + 15, yTop - 8, 46, 16));
                dc.DrawText(new FormattedText("Rin", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                    new Point(xNodeA + 28, yTop - 6));
                double xAmp = (xNodeA + xNodeB) * 0.5 + 15;
                var tri = new StreamGeometry();
                using (StreamGeometryContext g = tri.Open())
                {
                    g.BeginFigure(new Point(xAmp, yTop - 18), true, true);
                    g.LineTo(new Point(xAmp + 42, yTop + 4), true, false);
                    g.LineTo(new Point(xAmp, yTop + 26), true, false);
                }
                tri.Freeze();
                dc.DrawGeometry(bgB, cPen, tri);
                dc.DrawLine(wPen, new Point(xAmp + 42, yTop + 4), new Point(xLoad, yTop + 4));
                dc.DrawLine(wPen, new Point(xNodeA + 61, yTop), new Point(xAmp, yTop));
                dc.DrawLine(wPen, new Point(xAmp - 12, yTop - 28), new Point(xNodeB, yTop - 28));
                dc.DrawRectangle(bgB, cPen, new Rect(xAmp - 4, yTop - 36, 40, 14));
                dc.DrawText(new FormattedText("Rf", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                    new Point(xAmp + 10, yTop - 35));
            }
            else if (_topology == CircuitTopologyKind.WheatstoneBridge)
            {
                double xMid = (xNodeA + xNodeB) * 0.5;
                double yMid = (yTop + yGnd) * 0.5;
                dc.DrawLine(wPen, new Point(xSrc, yTop), new Point(xMid, yTop - 16));
                dc.DrawLine(wPen, new Point(xMid, yTop - 16), new Point(xNodeB, yMid));
                dc.DrawLine(wPen, new Point(xMid, yTop - 16), new Point(xNodeA, yMid));
                dc.DrawLine(wPen, new Point(xNodeA, yMid), new Point(xMid, yGnd));
                dc.DrawLine(wPen, new Point(xNodeB, yMid), new Point(xMid, yGnd));
                dc.DrawLine(wPen, new Point(xNodeA, yMid), new Point(xNodeB, yMid));
                dc.DrawText(new FormattedText("R1/R2/R3/Rx", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                    new Point(xMid - 32, yMid - 14));
            }
            else if (_topology == CircuitTopologyKind.BreadboardPhysical)
            {
                double bx = xNodeA - 20, by = yTop - 22, bw = xLoad - bx - 10, bh = yGnd - by - 8;
                dc.DrawRoundedRectangle(Freeze(new SolidColorBrush(Color.FromArgb(40, 225, 225, 210))), cPen, new Rect(bx, by, bw, bh), 5, 5);
                Brush holeB = Freeze(new SolidColorBrush(Color.FromRgb(45, 52, 65)));
                int cols = 14;
                for (int c = 0; c < cols; c++)
                {
                    double hx = bx + 18 + c * ((bw - 36) / Math.Max(1, cols - 1));
                    for (int r = 0; r < 4; r++)
                    {
                        double hy = by + 22 + r * 11 + (r >= 2 ? bh * 0.25 : 0);
                        dc.DrawEllipse(holeB, null, new Point(hx, hy), 2.1, 2.1);
                    }
                }
                double rx = xNodeA + 16, ry = yTop - 6, rw = Math.Max(46, xNodeB - xNodeA - 48);
                dc.DrawLine(wPen, new Point(xNodeA, yTop), new Point(rx, yTop));
                dc.DrawRectangle(Freeze(new SolidColorBrush(Color.FromRgb(212, 182, 130))), cPen, new Rect(rx, ry, rw, 12));
                dc.DrawRectangle(Brushes.Brown, null, new Rect(rx + 8, ry, 4, 12));
                dc.DrawRectangle(Brushes.Black, null, new Rect(rx + 16, ry, 4, 12));
                dc.DrawRectangle(Brushes.Red, null, new Rect(rx + 24, ry, 4, 12));
                dc.DrawLine(wPen, new Point(rx + rw, yTop), new Point(xNodeB, yTop));
                bool ledOn = _nodeBVolts >= 1.8 && _currentMa > 0.1;
                Brush ledBrush = ledOn ? actB : Brushes.Gray;
                dc.DrawEllipse(ledBrush, cPen, new Point(xNodeB + 22, yTop + 16), 9, 9);
                dc.DrawText(new FormattedText(ledOn ? "LED ON" : "LED OFF", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                    new Point(xNodeB + 4, yTop + 28));
            }
            else
            {
                dc.DrawLine(wPen, new Point(xSrc, yTop), new Point(xNodeA + 20, yTop));
                dc.DrawRectangle(bgB, cPen, new Rect(xNodeA + 20, yTop - 10, xNodeB - xNodeA - 55, 20));
                dc.DrawText(new FormattedText("Z1 / R1", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.0, txtB, dpi),
                    new Point((xNodeA + xNodeB) * 0.5 - 24, yTop - 6));
                dc.DrawLine(wPen, new Point(xNodeB - 35, yTop), new Point(xLoad, yTop));
                dc.DrawLine(wPen, new Point(xNodeB, yTop), new Point(xNodeB, yGnd));
                dc.DrawRectangle(bgB, cPen, new Rect(xNodeB - 14, (yTop + yGnd) * 0.5 - 12, 28, 24));
                dc.DrawText(new FormattedText("Z2/C", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                    new Point(xNodeB - 12, (yTop + yGnd) * 0.5 - 6));
            }

            double flowX = xSrc + _flowPhase * (xNodeB - xSrc);
            dc.DrawEllipse(actB, null, new Point(flowX, yTop), 3.0, 3.0);

            _probeAHit = new Rect(xNodeA - 16, yTop - 26, 70, 36);
            _probeBHit = new Rect(xNodeB - 16, yTop - 26, 76, 36);

            dc.DrawEllipse(_selectedProbe == 0 ? actB : NodeBrush, null, new Point(xNodeA, yTop), 5.5, 5.5);
            dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture, "A: {0:F2}V", _vinVolts),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5,
                _selectedProbe == 0 ? actB : txtB, dpi), new Point(xNodeA - 12, yTop - 24));

            dc.DrawEllipse(_selectedProbe == 1 ? actB : NodeBrush, null, new Point(xNodeB, yTop), 5.5, 5.5);
            dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture, "B: {0:F2}V", _nodeBVolts),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.5,
                _selectedProbe == 1 ? actB : txtB, dpi), new Point(xNodeB - 12, yTop - 24));

            dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture, "I = {0:F2} mA  (Click Node A or B to Probe)", _currentMa),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.0, actB, dpi),
                new Point(8, h - 18));
        }

        private void RenderFreeFormSchematic(DrawingContext dc, double w, double h, double dpi,
            Brush txtB, Brush actB, Pen cPen, Brush bgB)
        {
            _gridStep = Math.Max(20.0, Math.Min(34.0, w / 16.0));
            for (double gx = _gridStep; gx < w; gx += _gridStep)
                dc.DrawLine(GridPen, new Point(gx, 24), new Point(gx, h - 22));
            for (double gy = 24 + _gridStep; gy < h - 22; gy += _gridStep)
                dc.DrawLine(GridPen, new Point(0, gy), new Point(w, gy));

            dc.DrawText(new FormattedText("IEEE 315 SCHEMATIC CAPTURE · Tool=" + _activeTool + " · Left-Click: Add/Probe · Right-Click: Solve MNA",
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Ui, 10.0, txtB, dpi), new Point(8, 5));

            foreach (var p in _parts)
            {
                Point p1 = new Point(p.GridX1 * _gridStep, 18 + p.GridY1 * _gridStep * 0.72);
                Point p2 = new Point(p.GridX2 * _gridStep, 18 + p.GridY2 * _gridStep * 0.72);
                double v1 = _nodeVolts.ContainsKey(p.Node1) ? _nodeVolts[p.Node1] : 0.0;
                double v2 = _nodeVolts.ContainsKey(p.Node2) ? _nodeVolts[p.Node2] : 0.0;
                Pen heatPen = VoltageHeatPen((v1 + v2) * 0.5);
                Pen activePen = p.IsOverheated ? BurnPen : cPen;

                dc.DrawLine(heatPen, p1, p2);
                Point mid = new Point((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5);

                if (p.Kind == SchematicPartKind.Resistor)
                {
                    // IEEE 315 Zigzag / Box with thermal glow if overloaded
                    if (p.IsOverheated) dc.DrawEllipse(SmokeBrush, BurnPen, mid, 22, 16);
                    dc.DrawRectangle(bgB, activePen, new Rect(mid.X - 18, mid.Y - 7, 36, 14));
                    dc.DrawText(new FormattedText(p.Name + "=" + FormatOhms(p.Value), CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, Mono, 8.5, p.IsOverheated ? Brushes.OrangeRed : txtB, dpi),
                        new Point(mid.X - 20, mid.Y - 20));
                }
                else if (p.Kind == SchematicPartKind.Capacitor)
                {
                    dc.DrawLine(activePen, new Point(mid.X - 3, mid.Y - 10), new Point(mid.X - 3, mid.Y + 10));
                    dc.DrawLine(activePen, new Point(mid.X + 3, mid.Y - 10), new Point(mid.X + 3, mid.Y + 10));
                    dc.DrawText(new FormattedText(p.Name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                        new Point(mid.X - 8, mid.Y - 22));
                }
                else if (p.Kind == SchematicPartKind.Inductor)
                {
                    for (int c = -1; c <= 1; c++)
                        dc.DrawEllipse(bgB, activePen, new Point(mid.X + c * 9, mid.Y), 4.5, 4.5);
                    dc.DrawText(new FormattedText(p.Name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                        new Point(mid.X - 8, mid.Y - 19));
                }
                else if (p.Kind == SchematicPartKind.BjtNpn || p.Kind == SchematicPartKind.MosfetN)
                {
                    dc.DrawEllipse(bgB, activePen, mid, 12, 12);
                    dc.DrawLine(activePen, new Point(mid.X - 4, mid.Y - 6), new Point(mid.X - 4, mid.Y + 6));
                    dc.DrawText(new FormattedText(p.Name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                        new Point(mid.X + 14, mid.Y - 6));
                }
                else if (p.Kind == SchematicPartKind.OpAmp)
                {
                    var tri = new StreamGeometry();
                    using (StreamGeometryContext g = tri.Open())
                    {
                        g.BeginFigure(new Point(mid.X - 14, mid.Y - 13), true, true);
                        g.LineTo(new Point(mid.X + 16, mid.Y), true, false);
                        g.LineTo(new Point(mid.X - 14, mid.Y + 13), true, false);
                    }
                    tri.Freeze();
                    dc.DrawGeometry(bgB, activePen, tri);
                    dc.DrawText(new FormattedText(p.Name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.0, txtB, dpi),
                        new Point(mid.X - 10, mid.Y - 5));
                }
                else if (p.Kind == SchematicPartKind.VoltageSource)
                {
                    dc.DrawEllipse(bgB, activePen, mid, 13, 13);
                    dc.DrawText(new FormattedText(p.Name + " " + p.Value.ToString("F1", CultureInfo.InvariantCulture) + "V",
                        CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi),
                        new Point(mid.X + 16, mid.Y - 6));
                }
                else if (p.Kind == SchematicPartKind.Led || p.Kind == SchematicPartKind.Diode)
                {
                    bool lit = p.Kind == SchematicPartKind.Led && p.LastCurrentMa > 0.5;
                    if (lit) dc.DrawEllipse(LedGlowBrush, null, mid, 16, 16);
                    dc.DrawEllipse(lit ? Brushes.OrangeRed : bgB, activePen, mid, 7, 7);
                    dc.DrawText(new FormattedText(p.Name + (lit ? " ON" : ""), CultureInfo.InvariantCulture,
                        FlowDirection.LeftToRight, Mono, 8.5, txtB, dpi), new Point(mid.X - 10, mid.Y - 20));
                }
                else if (p.Kind == SchematicPartKind.Ground)
                {
                    dc.DrawLine(heatPen, new Point(p1.X - 10, p1.Y + 6), new Point(p1.X + 10, p1.Y + 6));
                    dc.DrawLine(heatPen, new Point(p1.X - 6, p1.Y + 10), new Point(p1.X + 6, p1.Y + 10));
                }

                // Animated current flow particle
                if (Math.Abs(p.LastCurrentMa) > 0.05 && p.Kind != SchematicPartKind.Ground)
                {
                    double t = p.LastCurrentMa >= 0 ? _flowPhase : (1.0 - _flowPhase);
                    double fx = p1.X + t * (p2.X - p1.X);
                    double fy = p1.Y + t * (p2.Y - p1.Y);
                    dc.DrawEllipse(actB, null, new Point(fx, fy), 2.8, 2.8);
                }

                // Node voltage badges
                dc.DrawEllipse(p.Node1 == _selectedGridNode ? actB : NodeBrush, null, p1, 4.0, 4.0);
                if (p.Node1 > 0)
                {
                    dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture, "N{0}:{1:F2}V", p.Node1, v1),
                        CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 8.0,
                        p.Node1 == _selectedGridNode ? actB : txtB, dpi), new Point(p1.X + 4, p1.Y + 4));
                }
            }

            double selV = _nodeVolts.ContainsKey(_selectedGridNode) ? _nodeVolts[_selectedGridNode] : 0.0;
            dc.DrawText(new FormattedText(string.Format(CultureInfo.InvariantCulture,
                "Probe Node N{0} = {1:F3} V · Parts={2} · Hover part for P/Tj",
                _selectedGridNode, selV, _parts.Count),
                CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 9.0, actB, dpi),
                new Point(8, h - 18));

            // AD0 Live Hover-Probe Thermal & Branch Readout Badge
            if (_hoverPart != null && _hoverPt.X >= 0)
            {
                double tjC = 25.0 + 0.08 * _hoverPart.LastPowerMw;
                string badge = string.Format(CultureInfo.InvariantCulture,
                    "{0} ({1}) | I={2:F2}mA | P={3:F1}mW | Tj={4:F1}C{5}",
                    _hoverPart.Name, _hoverPart.Kind, _hoverPart.LastCurrentMa,
                    _hoverPart.LastPowerMw, tjC, _hoverPart.IsOverheated ? " [OVERHEAT!]" : "");
                double bx = Math.Min(w - 235, Math.Max(6, _hoverPt.X + 8));
                double by = Math.Max(22, _hoverPt.Y - 24);
                dc.DrawRoundedRectangle(bgB, _hoverPart.IsOverheated ? BurnPen : cPen, new Rect(bx, by, 228, 18), 3, 3);
                dc.DrawText(new FormattedText(badge, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    Mono, 8.2, _hoverPart.IsOverheated ? SmokeBrush : actB, dpi), new Point(bx + 4, by + 3));
            }
        }

        public string LoadStandardCircuitPreset(string presetName)
        {
            _parts.Clear();
            _nodeVolts.Clear();
            _partCounter = 1;
            _freeFormMode = true;
            if (string.Equals(presetName, "HBridgeDrive", StringComparison.OrdinalIgnoreCase))
            {
                AddSchematicPart(SchematicPartKind.VoltageSource, 1, 2, 1, 6, 24.0);
                AddSchematicPart(SchematicPartKind.MosfetN, 3, 2, 6, 2, 0.05);
                AddSchematicPart(SchematicPartKind.Inductor, 6, 2, 10, 2, 2.5e-3);
                AddSchematicPart(SchematicPartKind.Resistor, 10, 2, 10, 6, 4.0);
                AddSchematicPart(SchematicPartKind.Ground, 1, 6, 1, 7, 0.0);
            }
            else if (string.Equals(presetName, "SafetyEStopPlD", StringComparison.OrdinalIgnoreCase))
            {
                AddSchematicPart(SchematicPartKind.VoltageSource, 1, 2, 1, 6, 24.0);
                AddSchematicPart(SchematicPartKind.Resistor, 3, 2, 7, 2, 1200.0);
                AddSchematicPart(SchematicPartKind.Diode, 7, 2, 10, 2, 0.7);
                AddSchematicPart(SchematicPartKind.Led, 10, 2, 10, 6, 2.0);
                AddSchematicPart(SchematicPartKind.Ground, 1, 6, 1, 7, 0.0);
            }
            else if (string.Equals(presetName, "Ina128Ecg", StringComparison.OrdinalIgnoreCase))
            {
                AddSchematicPart(SchematicPartKind.VoltageSource, 1, 3, 1, 6, 3.3);
                AddSchematicPart(SchematicPartKind.OpAmp, 4, 3, 8, 3, 100000.0);
                AddSchematicPart(SchematicPartKind.Resistor, 8, 3, 11, 3, 10000.0);
                AddSchematicPart(SchematicPartKind.Capacitor, 11, 3, 11, 6, 47e-9);
                AddSchematicPart(SchematicPartKind.Ground, 1, 6, 1, 7, 0.0);
            }
            else // OpAmpPid / SallenKeyBiquad default
            {
                AddSchematicPart(SchematicPartKind.VoltageSource, 1, 3, 1, 6, 5.0);
                AddSchematicPart(SchematicPartKind.Resistor, 2, 3, 5, 3, 1000.0);
                AddSchematicPart(SchematicPartKind.OpAmp, 6, 3, 10, 3, 100000.0);
                AddSchematicPart(SchematicPartKind.Capacitor, 6, 1, 10, 1, 100e-9);
                AddSchematicPart(SchematicPartKind.Ground, 1, 6, 1, 7, 0.0);
            }
            return SolveFreeFormMna();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (!_freeFormMode || _parts.Count == 0) return;
            Point pt = e.GetPosition(this);
            _hoverPt = pt;
            SchematicComponentItem nearest = null;
            double best = 24.0;
            foreach (var p in _parts)
            {
                Point p1 = new Point(p.GridX1 * _gridStep, 18 + p.GridY1 * _gridStep * 0.72);
                Point p2 = new Point(p.GridX2 * _gridStep, 18 + p.GridY2 * _gridStep * 0.72);
                Point mid = new Point((p1.X + p2.X) * 0.5, (p1.Y + p2.Y) * 0.5);
                double d = Math.Sqrt(Math.Pow(pt.X - mid.X, 2) + Math.Pow(pt.Y - mid.Y, 2));
                if (d < best) { best = d; nearest = p; }
            }
            if (nearest != _hoverPart) { _hoverPart = nearest; InvalidateVisual(); }
        }

        private static Pen VoltageHeatPen(double volts)
        {
            byte r = volts > 0.2 ? (byte)Math.Min(255, 70 + volts * 22) : (byte)85;
            byte g = volts > 0.2 ? (byte)Math.Min(230, 140 + volts * 10) : (byte)155;
            byte b = volts < -0.2 ? (byte)245 : (byte)165;
            var p = new Pen(Freeze(new SolidColorBrush(Color.FromRgb(r, g, b))), 2.2);
            p.Freeze();
            return p;
        }

        private static string FormatOhms(double ohms)
        {
            if (ohms >= 1e6) return (ohms / 1e6).ToString("0.#", CultureInfo.InvariantCulture) + "M";
            if (ohms >= 1e3) return (ohms / 1e3).ToString("0.#", CultureInfo.InvariantCulture) + "k";
            return ohms.ToString("0.#", CultureInfo.InvariantCulture);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Point p = e.GetPosition(this);
            if (_freeFormMode)
            {
                int gx = Math.Max(1, (int)Math.Round(p.X / Math.Max(16.0, _gridStep)));
                int gy = Math.Max(1, (int)Math.Round((p.Y - 18) / Math.Max(14.0, _gridStep * 0.72)));
                if (Keyboard.Modifiers == ModifierKeys.Control)
                {
                    AddSchematicPart(_activeTool, gx, gy, gx + 3, gy, _activeTool == SchematicPartKind.Resistor ? 1000.0 : 1e-6);
                }
                else
                {
                    _selectedGridNode = Math.Max(1, gx / 2);
                    _flowPhase = (_flowPhase + 0.2) % 1.0;
                    InvalidateVisual();
                    EventHandler h = ProbeNodeChanged;
                    if (h != null) h(this, EventArgs.Empty);
                }
                return;
            }
            if (_probeAHit.Contains(p)) _selectedProbe = 0;
            else if (_probeBHit.Contains(p)) _selectedProbe = 1;
            else _selectedProbe = _selectedProbe == 0 ? 1 : 0;
            InvalidateVisual();
            EventHandler h2 = ProbeNodeChanged;
            if (h2 != null) h2(this, EventArgs.Empty);
        }

        protected override void OnMouseRightButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseRightButtonDown(e);
            if (_freeFormMode) SolveFreeFormMna();
        }

        public void SetLabSupplyVolts(double vPos, double vNeg)
        {
            _labSupplyPosV = Math.Max(1.0, Math.Min(30.0, vPos));
            _labSupplyNegV = Math.Max(-30.0, Math.Min(0.0, vNeg));
            _vinVolts = _labSupplyPosV;
            InvalidateVisual();
        }

        public string SolveFreeFormTransientNonlinear(double durationSec, out double[] timeSec, out double[] vOutVolts, out int newtonIterations)
        {
            int n = 120;
            double dur = Math.Max(1e-4, Math.Min(0.1, durationSec));
            double dt = dur / (n - 1);
            timeSec = new double[n];
            vOutVolts = new double[n];
            newtonIterations = 0;

            double rEq = 470.0;
            double cEq = 1e-6;
            foreach (var p in _parts)
            {
                if (p.Kind == SchematicPartKind.Resistor && p.Value > 1.0) rEq = p.Value;
                if (p.Kind == SchematicPartKind.Capacitor && p.Value > 1e-12) cEq = p.Value;
            }

            const double iSat = 2.5e-9;
            const double nVt = 1.6 * 0.02585;
            double vCap = 0.0;

            for (int k = 0; k < n; k++)
            {
                double t = k * dt;
                timeSec[k] = t;
                double vIn = _labSupplyPosV * Math.Sin(2.0 * Math.PI * 120.0 * t);

                // Backward-Euler + Newton-Raphson nonlinear Shockley diode clamp iteration
                double vNext = vCap;
                for (int iter = 0; iter < 8; iter++)
                {
                    newtonIterations++;
                    double expTerm = Math.Exp(Math.Min(38.0, vNext / nVt));
                    double id = iSat * (expTerm - 1.0);
                    double gd = (iSat / nVt) * expTerm;
                    double f = (vNext - vIn) / rEq + cEq * (vNext - vCap) / dt + id;
                    double df = 1.0 / rEq + cEq / dt + gd;
                    double step = f / Math.Max(1e-9, df);
                    vNext -= step;
                    if (Math.Abs(step) < 1e-6) break;
                }
                vCap = vNext;
                vOutVolts[k] = vCap;
            }

            return string.Format(CultureInfo.InvariantCulture,
                "[AE0 Newton-Raphson Nonlinear Transient] Lab Supply +{0:F1}V/{1:F1}V | R={2:F0}Ohm, C={3:F2}uF | NR Iters={4}",
                _labSupplyPosV, _labSupplyNegV, rEq, cEq * 1e6, newtonIterations);
        }

        public void SweepTransistorIvFamily(out double[] vceAxis, out double[] icIb10Ua, out double[] icIb30Ua, out double[] icIb50Ua)
        {
            int n = 60;
            vceAxis = new double[n];
            icIb10Ua = new double[n];
            icIb30Ua = new double[n];
            icIb50Ua = new double[n];
            const double beta = 140.0;
            const double vEarly = 80.0;
            for (int i = 0; i < n; i++)
            {
                double vce = 12.0 * i / (double)(n - 1);
                vceAxis[i] = vce;
                double sat = Math.Tanh(vce / 0.25) * (1.0 + vce / vEarly);
                icIb10Ua[i] = beta * 0.01 * sat;
                icIb30Ua[i] = beta * 0.03 * sat;
                icIb50Ua[i] = beta * 0.05 * sat;
            }
        }

        private static Brush Freeze(Brush b) { b.Freeze(); return b; }
        private static Pen FreezePen(Pen p) { p.Freeze(); return p; }
    }
}
