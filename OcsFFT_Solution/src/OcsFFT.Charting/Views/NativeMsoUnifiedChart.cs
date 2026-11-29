// Native mixed-signal chart: one calibrated time/division surface for analog,
// digital and math. Retains source arrays; viewport projection is display-only.
// No SciChart series, resampling marshal, or per-frame X arrays.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Charting.Native;

namespace Enf.OcsFFT.Charting.Views
{
    public sealed class NativeMsoUnifiedChart : FrameworkElement, IZoomableChart, IVerticalPanChart
    {
        public const int AnalogCount = 4;
        public const int DigitalCount = ChannelCatalog.DigitalInputCount;
        public const int MathCount = 6;
        public const int FirstDigitalSlot = AnalogCount;
        public const int FirstMathSlot = AnalogCount + DigitalCount;
        public const int TotalSlotCount = FirstMathSlot + MathCount;
        public const double DefaultYMinDiv = -4.4, DefaultYMaxDiv = 4.4;
        private const double Left = 72.0, Top = 20.0, Right = 14.0;
        private static readonly double[] Nice = { .0001, .0002, .0005, .001, .002, .005,
            .01, .02, .05, .1, .2, .5, 1, 2, 5, 10, 20 };
        private static readonly Color[] Palette = {
            Color.FromRgb(255,210,63), Color.FromRgb(0,212,255), Color.FromRgb(255,93,162), Color.FromRgb(94,226,122),
            Color.FromRgb(255,138,36), Color.FromRgb(32,216,232), Color.FromRgb(134,220,46), Color.FromRgb(255,76,178),
            Color.FromRgb(255,218,102), Color.FromRgb(114,164,255), Color.FromRgb(184,116,240), Color.FromRgb(82,234,208),
            Color.FromRgb(255,164,116), Color.FromRgb(192,202,220), Color.FromRgb(206,232,84), Color.FromRgb(88,180,234),
            Color.FromRgb(234,88,146), Color.FromRgb(255,200,135), Color.FromRgb(129,212,175), Color.FromRgb(217,156,241),
            Color.FromRgb(179,136,255), Color.FromRgb(255,158,68), Color.FromRgb(64,242,184), Color.FromRgb(255,110,122),
            Color.FromRgb(230,238,104), Color.FromRgb(122,224,255)
        };
        private sealed class Slot
        {
            public bool Visible, Midline;
            public double VoltsPerDiv = 1.0, Y, Shift;
            public string Label;
        }
        private readonly Slot[] _slots = new Slot[TotalSlotCount];
        private readonly Pen[] _pens = new Pen[TotalSlotCount];
        private readonly Pen[] _midPens = new Pen[TotalSlotCount];
        private readonly Brush[] _brushes = new Brush[TotalSlotCount];
        private readonly int[] _slotBgra = new int[TotalSlotCount];
        private readonly double[][] _analog = new double[AnalogCount][];
        private readonly double[][] _math = new double[MathCount][];
        private readonly double[] _mid = new double[TotalSlotCount];
        private readonly double[] _min = new double[TotalSlotCount], _max = new double[TotalSlotCount];
        private uint[] _digital;
        private double _analogHz, _digitalHz, _mathHz, _analogSkew, _span = .001;
        private int _segmentLen, _segmentOff;
        private double _x0 = 0, _x1 = .001, _y0 = DefaultYMinDiv, _y1 = DefaultYMaxDiv;
        private bool _overview, _xCursors, _yCursors, _referenceVoltage = true;
        private double _cx1, _cx2, _cy1 = 2.2, _cy2 = .5, _referenceY = 2.2, _referenceScale = 1.0;
        private string _referenceLabel = "CH1";
        private DrawingGroup _gridGroup;
        private double _sceneWidth, _sceneHeight;
        private bool _gridDirty = true;
        private bool _traceDirty = true;
        private int _updateDepth;
        private bool _pendingInvalidate;
        private WriteableBitmap _traceBitmap;
        private int[] _tracePixels;
        private int _traceBmpW, _traceBmpH;
        private bool _hasDensityBanner;
        private FormattedText _cachedDivText;
        private FormattedText _cachedOverviewText;
        private FormattedText _cachedDensityBannerText;
        private double _cachedTextDpi = double.NaN;
        private int _drag; // 1/2: X cursors, 3/4: Y cursors, 5: pan, 6: zoom
        private Point _dragStart;
        private double _oldX0, _oldX1, _oldY0, _oldY1, _anchorX, _anchorY;
        public event EventHandler CursorsChanged;
        public event EventHandler UserViewChanged;
        public bool CursorReferenceIsVoltage { get { return _referenceVoltage; } }

        public NativeMsoUnifiedChart()
        {
            ClipToBounds = true;
            Focusable = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
            for (int i = 0; i < TotalSlotCount; i++)
            {
                _slots[i] = new Slot();
                Color c = Palette[i];
                _slotBgra[i] = unchecked((int)((0xFFu << 24) | ((uint)c.R << 16) | ((uint)c.G << 8) | c.B));
                var b = new SolidColorBrush(c); b.Freeze(); _brushes[i] = b;
                var p = new Pen(b, i < AnalogCount ? 1.6 : 1.35); p.Freeze(); _pens[i] = p;
                var mid = new Pen(b, 1.0) { DashStyle = DashStyles.Dash }; mid.Freeze(); _midPens[i] = mid;
                _min[i] = double.NaN; _max[i] = double.NaN;
                if (i < AnalogCount)
                {
                    _slots[i].Visible = i < 2;
                    _slots[i].Y = new[] { 2.2, .5, -.5, -1.5 }[i];
                    _slots[i].Label = "CH" + (i + 1).ToString(CultureInfo.InvariantCulture);
                }
                else if (i < FirstMathSlot)
                {
                    int lane = i - FirstDigitalSlot;
                    _slots[i].Visible = lane < 3;
                    _slots[i].VoltsPerDiv = 5.0;
                    _slots[i].Y = lane < 3 ? -1.4 - lane : -1.4 - lane % 4 * .72;
                    _slots[i].Label = "D" + lane.ToString(CultureInfo.InvariantCulture);
                }
                else
                {
                    int m = i - FirstMathSlot;
                    _slots[i].Y = 1.3 - m * .9;
                    _slots[i].Label = "M" + (m + 1).ToString(CultureInfo.InvariantCulture);
                }
            }
            _cx1 = .00025; _cx2 = .00075;
        }

        private static bool Finite(double v) { return !double.IsNaN(v) && !double.IsInfinity(v); }
        public void BeginUpdate() { _updateDepth++; }
        public void EndUpdate()
        {
            if (_updateDepth <= 0) { _updateDepth = 0; return; }
            _updateDepth--;
            if (_updateDepth == 0 && _pendingInvalidate)
            {
                _pendingInvalidate = false;
                InvalidateVisual();
            }
        }
        private void RequestInvalidate()
        {
            if (_updateDepth > 0) _pendingInvalidate = true;
            else InvalidateVisual();
        }
        private void Dirty() { _gridDirty = true; _traceDirty = true; RequestInvalidate(); }
        private void DirtyTracesOnly() { _traceDirty = true; RequestInvalidate(); }
        private static int PackBgra(byte a, byte r, byte g, byte b)
        {
            return unchecked((int)(((uint)a << 24) | ((uint)r << 16) | ((uint)g << 8) | b));
        }
        private static readonly int AmberBgra = PackBgra(255, 255, 193, 88);
        private static readonly int SeamBgra = PackBgra(255, 255, 177, 60);
        private static readonly int DensityBgra = PackBgra(95, 255, 164, 80);
        private static Brush BrushOf(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        private static Pen PenOf(Color c, double width) { var p = new Pen(BrushOf(c), width); p.Freeze(); return p; }
        private static readonly Brush Background = BrushOf(Color.FromRgb(22,24,30));
        private static readonly Brush Rail = BrushOf(Color.FromRgb(20,22,28));
        private static readonly Brush Text = BrushOf(Color.FromRgb(194,207,224));
        private static readonly Brush Dim = BrushOf(Color.FromRgb(135,151,172));
        private static readonly Brush Amber = BrushOf(Color.FromRgb(255,193,88));
        private static readonly Pen GridPen = PenOf(Color.FromArgb(65,89,101,122), .7);
        private static readonly Pen CursorPen = PenOf(Color.FromRgb(255,204,102), 1.1);
        private static readonly Pen SeamPen = PenOf(Color.FromRgb(255,177,60), 1.2);
        private static readonly Brush Density = BrushOf(Color.FromArgb(85,255,164,80));
        private static readonly Typeface Mono = new Typeface("Consolas");
        private double Bottom { get { return ActualHeight - (_overview ? 74.0 : 34.0); } }
        private double WidthPlot { get { return Math.Max(1.0, ActualWidth - Left - Right); } }
        private double HeightPlot { get { return Math.Max(1.0, Bottom - Top); } }
        private double Px(double x) { return Left + (x - _x0) / (_x1 - _x0) * WidthPlot; }
        private double Py(double y) { return Top + (_y1 - y) / (_y1 - _y0) * HeightPlot; }
        private double Xat(double px) { return _x0 + (px - Left) / WidthPlot * (_x1 - _x0); }
        private double Yat(double py) { return _y1 - (py - Top) / HeightPlot * (_y1 - _y0); }
        private void Label(DrawingContext dc, string text, double x, double y, Brush brush, double size = 10)
        {
            dc.DrawText(new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                Mono, size, brush, VisualTreeHelper.GetDpi(this).PixelsPerDip), new Point(x, y));
        }

        public void ConfigureSlot(int slot, bool visible, double voltsPerDiv, double yPosDiv, double xOffsetSec, string label)
        {
            if (slot < 0 || slot >= TotalSlotCount) return;
            Slot s = _slots[slot];
            double nextVpd = Finite(voltsPerDiv) && voltsPerDiv > 1e-6 ? voltsPerDiv : 1;
            double nextY = Finite(yPosDiv) ? yPosDiv : 0;
            double nextShift = Finite(xOffsetSec) ? xOffsetSec : 0;
            string nextLabel = !string.IsNullOrEmpty(label) ? label : s.Label;
            if (s.Visible == visible && s.VoltsPerDiv == nextVpd && s.Y == nextY
                && s.Shift == nextShift && string.Equals(s.Label, nextLabel, StringComparison.Ordinal))
            {
                return;
            }
            s.Visible = visible;
            s.VoltsPerDiv = nextVpd;
            s.Y = nextY;
            s.Shift = nextShift;
            if (!string.Equals(s.Label, nextLabel, StringComparison.Ordinal))
                _slotLabelTexts[slot] = null;
            s.Label = nextLabel;
            Dirty();
        }
        public void SetSlotMidlineVisible(int slot, bool visible)
        { if (slot >= 0 && slot < TotalSlotCount && _slots[slot].Midline != visible) { _slots[slot].Midline = visible; DirtyTracesOnly(); } }
        public bool IsSlotMidlineVisible(int slot) { return slot >= 0 && slot < TotalSlotCount && _slots[slot].Midline; }
        public bool IsSlotVisible(int slot) { return slot >= 0 && slot < TotalSlotCount && _slots[slot].Visible; }
        public double GetSlotVoltsPerDiv(int slot) { return slot >= 0 && slot < TotalSlotCount ? _slots[slot].VoltsPerDiv : 1; }
        public double GetSlotYPosDiv(int slot) { return slot >= 0 && slot < TotalSlotCount ? _slots[slot].Y : 0; }
        public Color GetSlotColor(int slot) { return slot >= 0 && slot < TotalSlotCount ? Palette[slot] : Colors.White; }
        public double SuggestCleanYPosDiv(int slot)
        {
            bool digital = slot >= FirstDigitalSlot && slot < FirstMathSlot;
            double start = digital ? -1.2 : 1.4, step = digital ? -.75 : -.95;
            for (int k = 0; k < 16; k++)
            {
                double candidate = start + k * step;
                if (candidate < -3.8) candidate = 3.6 - k % 8 * .85;
                bool occupied = false;
                for (int i = 0; i < TotalSlotCount; i++)
                    if (i != slot && _slots[i].Visible && Math.Abs(_slots[i].Y - candidate) < .42)
                    { occupied = true; break; }
                if (!occupied) return Math.Round(candidate, 2);
            }
            return digital ? -2 : 0;
        }
        public bool TryGetSlotMidlineDiv(int slot, out double yMidDiv, out double midOffsetDiv, out double midVolts)
        {
            yMidDiv = midOffsetDiv = midVolts = 0;
            if (slot < 0 || slot >= TotalSlotCount) return false;
            Slot s = _slots[slot];
            midVolts = slot >= FirstDigitalSlot && slot < FirstMathSlot ? 1.65 : _mid[slot];
            midOffsetDiv = slot >= FirstDigitalSlot && slot < FirstMathSlot
                ? .5 * Math.Max(.18, Math.Min(3.5, 3.3 / Math.Max(.1, s.VoltsPerDiv)))
                : midVolts / s.VoltsPerDiv;
            yMidDiv = s.Y + midOffsetDiv;
            return true;
        }
        private void Bounds(double[] samples, int slot)
        {
            double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
            if (samples != null)
                for (int i = 0; i < samples.Length; i++)
                    if (Finite(samples[i])) { if (samples[i] < lo) lo = samples[i]; if (samples[i] > hi) hi = samples[i]; }
            _min[slot] = lo == double.PositiveInfinity ? double.NaN : lo;
            _max[slot] = hi == double.NegativeInfinity ? double.NaN : hi;
            _mid[slot] = Finite(_min[slot]) ? (_min[slot] / 2 + _max[slot] / 2) : 0;
        }
        public void SetAnalogData(double[][] channels, double sampleRateHz, double analogSkewSec)
        {
            _analogHz = Finite(sampleRateHz) && sampleRateHz > 0 ? sampleRateHz : 0;
            _analogSkew = Finite(analogSkewSec) ? analogSkewSec : 0;
            for (int i = 0; i < AnalogCount; i++)
            { _analog[i] = channels != null && i < channels.Length ? channels[i] : null; Bounds(_analog[i], i); }
            RecomputeSpan();
            DirtyTracesOnly();
        }
        public void SetDigitalData(uint[] words, double sampleRateHz, int segmentLength, int segmentOffset)
        {
            _digital = words; _digitalHz = Finite(sampleRateHz) && sampleRateHz > 0 ? sampleRateHz : 0;
            _segmentLen = segmentLength > 1 ? segmentLength : 0;
            _segmentOff = _segmentLen > 0 ? ((segmentOffset % _segmentLen) + _segmentLen) % _segmentLen : 0;
            RecomputeSpan(); DirtyTracesOnly();
        }
        public void SetMathSlotData(int mathIndex, double[] samples, double sampleRateHz, string label)
        {
            if (mathIndex < 0 || mathIndex >= MathCount) return;
            int slot = FirstMathSlot + mathIndex;
            _math[mathIndex] = samples; Bounds(samples, slot);
            if (Finite(sampleRateHz) && sampleRateHz > 0) _mathHz = sampleRateHz;
            if (!string.IsNullOrEmpty(label)) _slots[slot].Label = label;
            RecomputeSpan(); Dirty();
        }
        public void ResetMathSlot(int index)
        {
            if (index < 0 || index >= MathCount) return;
            int slot = FirstMathSlot + index;
            _math[index] = null; _slots[slot].Visible = _slots[slot].Midline = false;
            _slots[slot].Y = 1.3 - index * .9; _slots[slot].VoltsPerDiv = 1; _slots[slot].Shift = 0;
            _slots[slot].Label = "M" + (index + 1).ToString(CultureInfo.InvariantCulture);
            Bounds(null, slot); RecomputeSpan(); Dirty();
        }
        private void RecomputeSpan()
        {
            double span = 0;
            for (int i = 0; i < AnalogCount; i++) if (_analogHz > 0 && _analog[i] != null && _analog[i].Length > 1)
                span = Math.Max(span, _analogSkew + (_analog[i].Length - 1) / _analogHz + _slots[i].Shift);
            if (_digital != null && _digitalHz > 0 && _digital.Length > 1)
                span = Math.Max(span, (_digital.Length - 1) / _digitalHz);
            for (int i = 0; i < MathCount; i++) if (_mathHz > 0 && _math[i] != null && _math[i].Length > 1)
                span = Math.Max(span, (_math[i].Length - 1) / _mathHz + _slots[FirstMathSlot + i].Shift);
            if (span > 0) _span = span;
        }
        public void RenderCapture(bool fitFullSpan) { RecomputeSpan(); if (fitFullSpan) ZoomExtents(); else DirtyTracesOnly(); }
        public void AutoScaleVisibleAnalogWithHeadroom()
        {
            for (int i = 0; i < TotalSlotCount; i++)
            {
                if (i >= AnalogCount && i < FirstMathSlot) continue;
                if (!_slots[i].Visible || !Finite(_min[i]) || !Finite(_max[i])) continue;
                double target = Math.Max(.0001, (_max[i] - _min[i]) / (i < AnalogCount ? 2.0 : 1.8));
                double chosen = Nice[Nice.Length - 1];
                for (int k = 0; k < Nice.Length; k++) if (Nice[k] >= target) { chosen = Nice[k]; break; }
                _slots[i].VoltsPerDiv = chosen;
            }
            Dirty();
        }
        public void SetOverviewVisible(bool value) { if (_overview != value) { _overview = value; Dirty(); } }
        public bool TryGetVisibleXRange(out double a, out double b) { a = _x0; b = _x1; return b > a; }
        public bool TryGetVisibleYRange(out double a, out double b) { a = _y0; b = _y1; return b > a; }
        public void SetViewportRange(double x0, double x1, double y0, double y1)
        {
            if (!Finite(x0) || !Finite(x1) || x1 <= x0 || !Finite(y0) || !Finite(y1) || y1 <= y0) return;
            _x0 = x0; _x1 = x1; _y0 = y0; _y1 = y1; Dirty();
        }
        public void ZoomExtents() { SetViewportRange(0, Math.Max(1e-9, _span), DefaultYMinDiv, DefaultYMaxDiv); }
        public void ZoomIn() { ZoomAround((_x0 + _x1) / 2, .8); }
        public void ZoomOut() { ZoomAround((_x0 + _x1) / 2, 1.25); }
        private void ZoomAround(double x, double factor)
        {
            double span = Math.Max(1e-10, (_x1 - _x0) * factor), f = (x - _x0) / (_x1 - _x0);
            SetViewportRange(x - f * span, x + (1 - f) * span, _y0, _y1);
        }
        public void JumpStart() { double w = _x1 - _x0; SetViewportRange(0, w, _y0, _y1); }
        public void JumpEnd() { double w = _x1 - _x0; SetViewportRange(Math.Max(0, _span - w), Math.Max(w, _span), _y0, _y1); }
        public void PanX(double fraction) { double d = (_x1 - _x0) * fraction; SetViewportRange(_x0 + d, _x1 + d, _y0, _y1); }
        public void PanY(double fraction) { double d = (_y1 - _y0) * fraction; SetViewportRange(_x0, _x1, _y0 + d, _y1 + d); }
        public void SetCursorReferenceScale(string label, double voltsPerDiv, double yPosDiv, bool isVoltage)
        {
            _referenceLabel = label; _referenceScale = voltsPerDiv > 0 ? voltsPerDiv : 1;
            _referenceY = yPosDiv; _referenceVoltage = isVoltage; InvalidateVisual();
        }
        public void SetTimeCursors(bool enabled)
        {
            if (enabled && !_xCursors) { _cx1 = _x0 + .25 * (_x1 - _x0); _cx2 = _x0 + .75 * (_x1 - _x0); }
            _xCursors = enabled; InvalidateVisual();
        }
        public void SetVoltageCursors(bool enabled)
        { if (enabled && !_yCursors) { _cy1 = _referenceY + .5; _cy2 = _referenceY - .5; }
          _yCursors = enabled; InvalidateVisual(); }
        public bool TryGetTimeCursors(out double x1, out double x2)
        { x1 = _cx1; x2 = _cx2; return _xCursors; }
        public bool TryGetCursorValues(out double a, out double b)
        { a = (_cy1 - _referenceY) * _referenceScale; b = (_cy2 - _referenceY) * _referenceScale; return _yCursors; }
        private void CursorMoved() { InvalidateVisual(); EventHandler h = CursorsChanged; if (h != null) h(this, EventArgs.Empty); }
        private void ViewMoved() { Dirty(); EventHandler h = UserViewChanged; if (h != null) h(this, EventArgs.Empty); }
        private bool Seam(int index)
        { return _segmentLen > 1 && _digital != null && _digital.Length > _segmentLen
            && ((long)index + _segmentOff) % _segmentLen == 0; }

        private readonly FormattedText[] _slotLabelTexts = new FormattedText[TotalSlotCount];

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Background, null, new Rect(0, 0, w, h));
            if (w < 120 || h < 100) return;

            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (Math.Abs(_cachedTextDpi - dpi) > 1e-6)
            {
                _cachedTextDpi = dpi;
                _cachedDivText = new FormattedText("Div", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10, Dim, dpi);
                _cachedOverviewText = new FormattedText("record overview \u00b7 click to navigate", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10, Dim, dpi);
                _cachedDensityBannerText = new FormattedText("orange: transition density, not exact edges  \u00b7  amber: seam bin", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Mono, 10, Amber, dpi);
                for (int i = 0; i < TotalSlotCount; i++) _slotLabelTexts[i] = null;
                _gridDirty = true;
            }

            if (_gridGroup == null || _gridDirty || _sceneWidth != w || _sceneHeight != h)
            {
                var grid = new DrawingGroup();
                using (DrawingContext layer = grid.Open()) DrawGridAndAxes(layer, dpi);
                grid.Freeze();
                _gridGroup = grid;
                _gridDirty = false;
                _sceneWidth = w;
                _sceneHeight = h;
            }
            dc.DrawDrawing(_gridGroup);

            double plotW = WidthPlot, plotH = HeightPlot;
            int bw = Math.Max(1, Math.Min(1800, (int)Math.Round(plotW)));
            int bh = Math.Max(1, Math.Min(1000, (int)Math.Round(plotH)));
            if (_traceBitmap == null || _traceDirty || _traceBmpW != bw || _traceBmpH != bh)
            {
                RebuildTraceBitmap(bw, bh, dpi);
                _traceDirty = false;
            }
            if (_traceBitmap != null && plotW > 0 && plotH > 0)
            {
                dc.DrawImage(_traceBitmap, new Rect(Left, Top, plotW, plotH));
            }
            if (_hasDensityBanner && _cachedDensityBannerText != null)
            {
                dc.DrawText(_cachedDensityBannerText, new Point(Left + 6, Top + 2));
            }

            // Left-rail dynamic slot badges (at live signal midpoint). Text is cached per label/DPI.
            for (int i = 0; i < TotalSlotCount; i++)
            {
                if (!_slots[i].Visible) continue;
                double y, off, volts;
                TryGetSlotMidlineDiv(i, out y, out off, out volts);
                if (y >= _y0 && y <= _y1)
                {
                    FormattedText ft = _slotLabelTexts[i];
                    if (ft == null)
                    {
                        ft = new FormattedText(_slots[i].Label ?? "", CultureInfo.InvariantCulture,
                            FlowDirection.LeftToRight, Mono, 10, _brushes[i], dpi);
                        _slotLabelTexts[i] = ft;
                    }
                    dc.DrawText(ft, new Point(3, Py(y) - 6));
                }
            }

            if (_xCursors)
            {
                DrawCursor(dc, _cx1, "X1", true); DrawCursor(dc, _cx2, "X2", true);
            }
            if (_yCursors)
            {
                DrawCursor(dc, _cy1, "Y1", false); DrawCursor(dc, _cy2, "Y2", false);
            }
            if (_xCursors || _yCursors)
            {
                string caption = _referenceLabel;
                if (_xCursors) caption += "  \u0394t " + Math.Abs(_cx2 - _cx1).ToString("G4", CultureInfo.InvariantCulture) + " s";
                if (_yCursors) caption += "  \u0394" + (_referenceVoltage ? "V " : "Y ")
                    + (Math.Abs(_cy2 - _cy1) * _referenceScale).ToString("G4", CultureInfo.InvariantCulture);
                Label(dc, caption, Left + 6, Top + 4, Text);
            }
        }

        private void DrawGridAndAxes(DrawingContext dc, double dpi)
        {
            double w = ActualWidth, b = Bottom;
            dc.DrawRectangle(Rail, null, new Rect(0, 0, Left - 2, ActualHeight));
            double plotW = WidthPlot, plotH = HeightPlot;
            for (int i = 0; i <= 10; i++)
            { double px = Left + i * plotW / 10; dc.DrawLine(GridPen, new Point(px, Top), new Point(px, b)); }
            for (int i = 0; i <= 8; i++)
            { double py = Top + i * plotH / 8; dc.DrawLine(GridPen, new Point(Left, py), new Point(w - Right, py)); }

            for (int tick = 0; tick <= 8; tick++)
            {
                double y = _y1 - tick * (_y1 - _y0) / 8;
                Label(dc, y.ToString("0.#", CultureInfo.InvariantCulture), Left - 28, Py(y) - 7, Dim);
            }
            for (int tick = 2; tick <= 8; tick += 2)
            {
                double time = _x0 + tick * (_x1 - _x0) / 10;
                Label(dc, time.ToString("G3", CultureInfo.InvariantCulture),
                    Left + tick * plotW / 10 - 12, b + 4, Dim);
            }
            Label(dc, _x0.ToString("G4", CultureInfo.InvariantCulture) + " s", Left, b + 4, Dim);
            Label(dc, _x1.ToString("G4", CultureInfo.InvariantCulture) + " s", Math.Max(Left, w - 107), b + 4, Dim);
            if (_cachedDivText != null) dc.DrawText(_cachedDivText, new Point(4, 3));
            if (_overview)
            {
                double top = ActualHeight - 43, width = plotW;
                dc.DrawRectangle(Rail, GridPen, new Rect(Left, top, width, 26));
                if (_span > 0)
                {
                    double l = Left + Math.Max(0, Math.Min(1, _x0 / _span)) * width;
                    double r = Left + Math.Max(0, Math.Min(1, _x1 / _span)) * width;
                    dc.DrawRectangle(Density, SeamPen, new Rect(l, top + 2, Math.Max(1, r - l), 22));
                }
                if (_cachedOverviewText != null) dc.DrawText(_cachedOverviewText, new Point(Left, ActualHeight - 16));
            }
        }

        private void RebuildTraceBitmap(int bw, int bh, double dpi)
        {
            if (_traceBitmap == null || _traceBmpW != bw || _traceBmpH != bh)
            {
                _traceBmpW = bw;
                _traceBmpH = bh;
                _tracePixels = new int[bw * bh];
                _traceBitmap = new WriteableBitmap(bw, bh, 96.0, 96.0, PixelFormats.Bgra32, null);
            }
            Array.Clear(_tracePixels, 0, _tracePixels.Length);
            _density = null;
            _hasDensityBanner = false;

            if (_x1 > _x0 && _y1 > _y0)
            {
                for (int i = 0; i < TotalSlotCount; i++)
                {
                    Slot s = _slots[i];
                    if (!s.Visible) continue;
                    int bgra = _slotBgra[i];
                    if (s.Midline)
                    {
                        double yMid, off, volts;
                        if (TryGetSlotMidlineDiv(i, out yMid, out off, out volts))
                        {
                            double by = (_y1 - yMid) / (_y1 - _y0) * (bh - 1.0);
                            int iy = (int)Math.Round(by);
                            if (iy >= 0 && iy < bh)
                            {
                                int row = iy * bw;
                                for (int x = 0; x < bw; x++)
                                    if (((x >> 2) & 1) == 0) _tracePixels[row + x] = bgra;
                            }
                        }
                    }
                    if (i < AnalogCount) RasterizeAnalog(_tracePixels, bw, bh, _analog[i], _analogHz, _analogSkew + s.Shift, s, bgra);
                    else if (i < FirstMathSlot) RasterizeDigital(_tracePixels, bw, bh, i - FirstDigitalSlot, s, bgra);
                    else RasterizeAnalog(_tracePixels, bw, bh, _math[i - FirstMathSlot], _mathHz, s.Shift, s, bgra);
                }
            }

            _traceBitmap.WritePixels(new Int32Rect(0, 0, bw, bh), _tracePixels, bw * 4, 0);
        }

        private static int ClampIndex(double v, int len)
        { if (v <= 0) return 0; if (v >= len - 1) return len - 1; return (int)v; }

        private double BmpX(double x, int bw) { return (x - _x0) / (_x1 - _x0) * (bw - 1.0); }
        private double BmpY(double y, int bh) { return (_y1 - y) / (_y1 - _y0) * (bh - 1.0); }

        private static void StampPixel(int[] buf, int w, int h, int x, int y, int bgra, int thickness)
        {
            if (x >= 0 && x < w && y >= 0 && y < h) buf[y * w + x] = bgra;
            if (thickness > 1)
            {
                if (y + 1 >= 0 && y + 1 < h && x >= 0 && x < w) buf[(y + 1) * w + x] = bgra;
                if (x + 1 >= 0 && x + 1 < w && y >= 0 && y < h) buf[y * w + x + 1] = bgra;
            }
        }

        private static void DrawBmpSegment(int[] buf, int w, int h, double x0, double y0, double x1, double y1, int bgra, int thickness)
        {
            if ((x0 < -2 && x1 < -2) || (x0 > w + 1 && x1 > w + 1)
                || (y0 < -2 && y1 < -2) || (y0 > h + 1 && y1 > h + 1)) return;
            double dx = x1 - x0, dy = y1 - y0;
            double steps = Math.Max(Math.Abs(dx), Math.Abs(dy));
            if (steps < 0.75)
            {
                StampPixel(buf, w, h, (int)Math.Round(x1), (int)Math.Round(y1), bgra, thickness);
                return;
            }
            int n = (int)Math.Ceiling(steps);
            if (n > 4096) n = 4096;
            double ix = dx / n, iy = dy / n;
            double cx = x0, cy = y0;
            for (int s = 0; s <= n; s++)
            {
                StampPixel(buf, w, h, (int)Math.Round(cx), (int)Math.Round(cy), bgra, thickness);
                cx += ix;
                cy += iy;
            }
        }

        private static void DrawBmpVertical(int[] buf, int w, int h, double x, double yA, double yB, int bgra, int thickness)
        {
            int ix = (int)Math.Round(x);
            if (ix < -1 || ix > w) return;
            int ya = (int)Math.Round(Math.Min(yA, yB));
            int yb = (int)Math.Round(Math.Max(yA, yB));
            if (yb < 0 || ya >= h) return;
            if (ya < 0) ya = 0;
            if (yb >= h) yb = h - 1;
            int xStart = ix < 0 ? 0 : ix;
            int xEnd = (thickness > 1 && ix + 1 < w) ? ix + 1 : xStart;
            if (xStart >= w) return;
            for (int y = ya; y <= yb; y++)
            {
                int row = y * w;
                for (int px = xStart; px <= xEnd; px++) buf[row + px] = bgra;
            }
        }

        private static void DrawBmpHorizontal(int[] buf, int w, int h, double xA, double xB, double y, int bgra, int thickness)
        {
            int iy = (int)Math.Round(y);
            if (iy < -1 || iy > h) return;
            int xa = (int)Math.Round(Math.Min(xA, xB));
            int xb = (int)Math.Round(Math.Max(xA, xB));
            if (xb < 0 || xa >= w) return;
            if (xa < 0) xa = 0;
            if (xb >= w) xb = w - 1;
            int yStart = iy < 0 ? 0 : iy;
            int yEnd = (thickness > 1 && iy + 1 < h) ? iy + 1 : yStart;
            if (yStart >= h) return;
            for (int py = yStart; py <= yEnd; py++)
            {
                int row = py * w;
                for (int px = xa; px <= xb; px++) buf[row + px] = bgra;
            }
        }

        private static void FillBmpRect(int[] buf, int w, int h, double xA, double xB, double yA, double yB, int bgra)
        {
            int xa = (int)Math.Floor(Math.Min(xA, xB));
            int xb = (int)Math.Ceiling(Math.Max(xA, xB));
            int ya = (int)Math.Floor(Math.Min(yA, yB));
            int yb = (int)Math.Ceiling(Math.Max(yA, yB));
            if (xb <= xa) xb = xa + 1;
            if (yb <= ya) yb = ya + 1;
            if (xb < 0 || xa >= w || yb < 0 || ya >= h) return;
            if (xa < 0) xa = 0;
            if (xb > w) xb = w;
            if (ya < 0) ya = 0;
            if (yb > h) yb = h;
            for (int y = ya; y < yb; y++)
            {
                int row = y * w;
                for (int x = xa; x < xb; x++) buf[row + x] = bgra;
            }
        }

        private void RasterizeAnalog(int[] buf, int bw, int bh, double[] data, double hz, double t0, Slot s, int bgra)
        {
            if (data == null || data.Length < 2 || hz <= 0) return;
            int first = ClampIndex(Math.Floor((_x0 - t0) * hz) - 1, data.Length);
            int after = ClampIndex(Math.Ceiling((_x1 - t0) * hz) + 1, data.Length) + 1;
            if (after - first < 2) return;
            int count = after - first;
            int thickness = 2;
            if (count <= 8192)
            {
                bool open = false;
                double prevX = 0, prevY = 0;
                for (int i = first; i < after; i++)
                {
                    double v = data[i];
                    if (!Finite(v)) { open = false; continue; }
                    double px = BmpX(t0 + i / hz, bw);
                    double py = BmpY(s.Y + v / s.VoltsPerDiv, bh);
                    if (open) DrawBmpSegment(buf, bw, bh, prevX, prevY, px, py, bgra, thickness);
                    else StampPixel(buf, bw, bh, (int)Math.Round(px), (int)Math.Round(py), bgra, thickness);
                    prevX = px; prevY = py; open = true;
                }
                return;
            }
            int bins = Math.Min(bw * 2, 2048);
            if (bins < 1) bins = 1;
            bool lastValid = false;
            int lastAfter = first;
            double lastEndX = 0, lastEndY = 0;
            for (int k = 0; k < bins; k++)
            {
                int lo = first + (int)((long)k * count / bins);
                int hi = first + (int)((long)(k + 1) * count / bins);
                double min = double.PositiveInfinity, max = double.NegativeInfinity;
                bool gap = false;
                for (int i = lo; i < hi; i++)
                {
                    double v = data[i];
                    if (!Finite(v)) { gap = true; break; }
                    if (v < min) min = v;
                    if (v > max) max = v;
                }
                if (gap || min == double.PositiveInfinity) { lastValid = false; continue; }
                double xLo = BmpX(t0 + lo / hz, bw);
                double yFirst = BmpY(s.Y + data[lo] / s.VoltsPerDiv, bh);
                if (lastValid && lastAfter == lo)
                    DrawBmpSegment(buf, bw, bh, lastEndX, lastEndY, xLo, yFirst, bgra, thickness);
                double xMid = BmpX(t0 + (lo + hi - 1) * .5 / hz, bw);
                double pyMin = BmpY(s.Y + min / s.VoltsPerDiv, bh);
                double pyMax = BmpY(s.Y + max / s.VoltsPerDiv, bh);
                if (min == max)
                    DrawBmpHorizontal(buf, bw, bh, xLo, BmpX(t0 + (hi - 1) / hz, bw), pyMin, bgra, thickness);
                else
                    DrawBmpVertical(buf, bw, bh, xMid, pyMin, pyMax, bgra, thickness);
                lastValid = true;
                lastAfter = hi;
                lastEndX = BmpX(t0 + (hi - 1) / hz, bw);
                lastEndY = BmpY(s.Y + data[hi - 1] / s.VoltsPerDiv, bh);
            }
        }

        private void RasterizeDigital(int[] buf, int bw, int bh, int lane, Slot s, int bgra)
        {
            if (_digital == null || _digital.Length < 2 || _digitalHz <= 0) return;
            double t0 = s.Shift;
            int first = ClampIndex(Math.Floor((_x0 - t0) * _digitalHz) - 1, _digital.Length);
            int after = ClampIndex(Math.Ceiling((_x1 - t0) * _digitalHz) + 1, _digital.Length) + 1;
            if (after - first < 2) return;
            double high = s.Y + Math.Max(.18, Math.Min(3.5, 3.3 / Math.Max(.1, s.VoltsPerDiv)));
            double pyLow = BmpY(s.Y, bh);
            double pyHigh = BmpY(high, bh);
            uint mask = 1u << lane;
            int thickness = 2;
            if (after - first <= 8192)
            {
                bool was = (_digital[first] & mask) != 0;
                double prevX = BmpX(t0 + first / _digitalHz, bw);
                for (int i = first + 1; i < after; i++)
                {
                    bool now = (_digital[i] & mask) != 0;
                    double curX = BmpX(t0 + i / _digitalHz, bw);
                    if (!Seam(i))
                    {
                        double yLevel = was ? pyHigh : pyLow;
                        DrawBmpHorizontal(buf, bw, bh, prevX, curX, yLevel, bgra, thickness);
                        if (was != now)
                            DrawBmpVertical(buf, bw, bh, curX, pyLow, pyHigh, bgra, thickness);
                    }
                    else
                    {
                        DrawBmpVertical(buf, bw, bh, curX, pyLow, pyHigh, SeamBgra, 2);
                    }
                    prevX = curX;
                    was = now;
                }
                return;
            }
            if (_density == null || first != _densityFirst || after != _densityAfter)
            {
                uint maskAll = 0;
                for (int d = 0; d < DigitalCount; d++)
                    if (_slots[FirstDigitalSlot + d].Visible) maskAll |= 1u << d;
                if (maskAll == 0) return;
                _density = NativeLogicDensityProjection.Build(_digital, first, after - first,
                    DigitalCount, maskAll, _segmentLen, _segmentOff, null,
                    Math.Min(2048, Math.Max(1, bw)));
                _densityFirst = first; _densityAfter = after;
            }
            _hasDensityBanner = true;
            for (int b = 0; b < _density.BinCount; b++)
            {
                NativeLogicDensityBin bin = _density.BinAt(b);
                double x = BmpX(t0 + bin.First / _digitalHz, bw);
                double xEnd = BmpX(t0 + (bin.After - 1) / _digitalHz, bw);
                if (bin.SeamCount > 0)
                    FillBmpRect(buf, bw, bh, x, xEnd, pyHigh, pyLow, AmberBgra);
                if (bin.EdgesForLane(lane) > 0 && bin.SeamCount == 0)
                    FillBmpRect(buf, bw, bh, x, xEnd, pyHigh, pyLow, DensityBgra);
                else if (bin.SeamCount == 0)
                {
                    bool level = (bin.FirstLevel & mask) != 0;
                    DrawBmpHorizontal(buf, bw, bh, x, xEnd, level ? pyHigh : pyLow, bgra, thickness);
                }
            }
        }
        private NativeLogicDensity _density;
        private int _densityFirst, _densityAfter;
        private void DrawCursor(DrawingContext dc, double value, string name, bool xAxis)
        {
            if (xAxis)
            { double x = Px(value); if (x < Left || x > ActualWidth - Right) return;
              dc.DrawLine(CursorPen, new Point(x, Top), new Point(x, Bottom)); Label(dc, name, x + 3, Bottom - 18, Amber); }
            else
            { double y = Py(value); if (y < Top || y > Bottom) return;
              dc.DrawLine(CursorPen, new Point(Left, y), new Point(ActualWidth - Right, y)); Label(dc, name, Left + 4, y - 16, Amber); }
        }
        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            base.OnMouseDown(e);
            Point p = e.GetPosition(this); if (p.X < Left || p.X > ActualWidth - Right) return;
            if (_overview && p.Y > ActualHeight - 43 && p.Y < ActualHeight - 17 && _span > 0)
            { double mid = (p.X - Left) / WidthPlot * _span, span = _x1 - _x0;
              SetViewportRange(mid - span / 2, mid + span / 2, _y0, _y1); ViewMoved(); e.Handled = true; return; }
            if (p.Y < Top || p.Y > Bottom) return;
            _drag = 0;
            if (e.ChangedButton == MouseButton.Left)
            {
                if (_xCursors && Math.Abs(p.X - Px(_cx1)) < 9) _drag = 1;
                else if (_xCursors && Math.Abs(p.X - Px(_cx2)) < 9) _drag = 2;
                else if (_yCursors && Math.Abs(p.Y - Py(_cy1)) < 9) _drag = 3;
                else if (_yCursors && Math.Abs(p.Y - Py(_cy2)) < 9) _drag = 4;
                else _drag = Keyboard.Modifiers == ModifierKeys.Control ? 6 : 5;
            }
            else if (e.ChangedButton == MouseButton.Right) _drag = 6;
            if (_drag == 0) return;
            _dragStart = p; _oldX0 = _x0; _oldX1 = _x1; _oldY0 = _y0; _oldY1 = _y1;
            _anchorX = Xat(p.X); _anchorY = Yat(p.Y);
            CaptureMouse(); e.Handled = true;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e); if (_drag == 0) return;
            Point p = e.GetPosition(this);
            if (_drag == 1) { _cx1 = Xat(p.X); CursorMoved(); }
            else if (_drag == 2) { _cx2 = Xat(p.X); CursorMoved(); }
            else if (_drag == 3) { _cy1 = Yat(p.Y); CursorMoved(); }
            else if (_drag == 4) { _cy2 = Yat(p.Y); CursorMoved(); }
            else if (_drag == 5)
            { double dx = (p.X - _dragStart.X) / WidthPlot * (_oldX1 - _oldX0);
              double dy = (p.Y - _dragStart.Y) / HeightPlot * (_oldY1 - _oldY0);
              SetViewportRange(_oldX0 - dx, _oldX1 - dx, _oldY0 + dy, _oldY1 + dy); ViewMoved(); }
            else
            { double wx = Math.Max(1e-10, Math.Min(1e4, (_oldX1 - _oldX0) * Math.Exp(-(p.X - _dragStart.X) / 240)));
              double wy = Math.Max(.4, Math.Min(60, (_oldY1 - _oldY0) * Math.Exp((p.Y - _dragStart.Y) / 240)));
              double fx = (_anchorX - _oldX0) / (_oldX1 - _oldX0), fy = (_anchorY - _oldY0) / (_oldY1 - _oldY0);
              SetViewportRange(_anchorX - fx * wx, _anchorX + (1 - fx) * wx,
                _anchorY - fy * wy, _anchorY + (1 - fy) * wy); ViewMoved(); }
            e.Handled = true;
        }
        protected override void OnMouseUp(MouseButtonEventArgs e)
        { base.OnMouseUp(e); if (_drag != 0) { _drag = 0; ReleaseMouseCapture(); e.Handled = true; } }
        protected override void OnLostMouseCapture(MouseEventArgs e) { _drag = 0; base.OnLostMouseCapture(e); }
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        { base.OnMouseWheel(e); if (e.GetPosition(this).X < Left) return;
          ZoomAround(Xat(e.GetPosition(this).X), e.Delta > 0 ? .8 : 1.25); ViewMoved(); e.Handled = true; }
    }
}
