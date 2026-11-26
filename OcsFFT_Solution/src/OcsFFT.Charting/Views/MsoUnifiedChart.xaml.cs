// =====================================================================
// ENF OcsFFT — Charting / Views / MsoUnifiedChart.xaml.cs
// ---------------------------------------------------------------------------
// R180 — LEGACY MSO SURFACE (not instantiated by MixedSignalWindow).
// The active control is NativeMsoUnifiedChart. This retained implementation
// is referenced by historical static/mutation probes; removing it requires
// migrating those probes and confirming external chart consumers first.
//
// Displays Analog (CH1..CH4), Digital (D0..D15, strictly orthogonal steps),
// and dynamic Cross-Domain Math (M1..M6) signals together on one calibrated
// division graticule (default [-4.4 .. +4.4] div with automatic top/bottom
// headroom) with per-signal Show/Hide, V/div, Y Position (div), and X Position
// (time skew) transforms, left-gutter live baseline badges, draggable X1/X2
// & Y1/Y2 oscilloscope cursors, and unified Left-drag = 2D Pan / Right-drag =
// 2D Cursor-Anchored Zoom ergonomics.
// =====================================================================

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Enf.OcsFFT.Core.Ui;
using Enf.OcsFFT.Core.Channels;
using Enf.OcsFFT.Charting;
using SciChart.Charting;
using SciChart.Charting.ChartModifiers;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals;
using SciChart.Charting.Visuals.Annotations;
using SciChart.Charting.Visuals.Axes;
using SciChart.Charting.Visuals.Events;
using SciChart.Charting.Visuals.RenderableSeries;
using SciChart.Data.Model;

namespace Enf.OcsFFT.Charting.Views
{
    [Obsolete("Legacy SciChart MSO surface; the active MixedSignalWindow uses NativeMsoUnifiedChart. Retained for historical probes and external compatibility.")]
    public partial class MsoUnifiedChart : UserControl, IZoomableChart, IVerticalPanChart
    {
        public const int AnalogCount = 4;
        public const int DigitalCount = ChannelCatalog.DigitalInputCount;
        public const int MathCount = 6;
        public const int TotalSlotCount = AnalogCount + DigitalCount + MathCount;
        public const int FirstDigitalSlot = AnalogCount;
        public const int FirstMathSlot = AnalogCount + DigitalCount;

        public const double DefaultYMinDiv = -4.4;
        public const double DefaultYMaxDiv = 4.4;
        private const int MaxAnalogDisplayPoints = 2400;
        private const int DigitalFastPoolThreshold = 32768;

        private sealed class SlotConfig
        {
            public bool Visible;
            public bool ShowMidline;
            public double VoltsPerDiv;
            public double YPosDiv;
            public double XOffsetSec;
            public string Label;
            public Color BadgeColor;
        }

        private readonly FastLineRenderableSeries[] _series = new FastLineRenderableSeries[TotalSlotCount];
        private readonly XyDataSeries<double, double>[] _dataSeries = new XyDataSeries<double, double>[TotalSlotCount];
        private readonly SlotConfig[] _slots = new SlotConfig[TotalSlotCount];
        private readonly List<AnnotationBase> _midlineAnnotations = new List<AnnotationBase>();

        // Retained raw data for zero-latency per-signal V/div, YPos, XPos & viewport LOD
        private readonly double[][] _analogRaw = new double[AnalogCount][];
        private readonly double[] _analogMidVolts = new double[AnalogCount];
        private readonly bool[] _hasAnalogMid = new bool[AnalogCount];
        private double _analogRateHz;
        private double _analogSkewSec;

        private uint[] _digitalRaw;
        private double _digitalRateHz;
        private int _digitalSegmentLen;
        private int _digitalSegmentOff;

        private readonly double[][] _mathRaw = new double[MathCount][];
        private readonly double[] _mathMidVolts = new double[MathCount];
        private readonly bool[] _hasMathMid = new bool[MathCount];
        private double _mathRateHz;

        private double _captureSpanSec = 0.001;
        private readonly DispatcherTimer _lodTimer = new DispatcherTimer();
        private bool _lodPending;
        private bool _suppressRangeEcho;

        // Unified Left-Pan / Right-Zoom state
        private bool _dragActive;
        private bool _dragZoom;
        private MouseButton _dragButton;
        private Point _dragStartPt;
        private double _dragStartX0, _dragStartX1;
        private double _dragStartY0, _dragStartY1;
        private double _dragAnchorX, _dragAnchorY;

        // Draggable Oscilloscope X1/X2 and Y1/Y2 Cursors
        private bool _xCursorsEnabled;
        private bool _yCursorsEnabled;
        private VerticalLineAnnotation _xLine1;
        private VerticalLineAnnotation _xLine2;
        private TextAnnotation _xTag1;
        private TextAnnotation _xTag2;
        private HorizontalLineAnnotation _yLine1;
        private HorizontalLineAnnotation _yLine2;
        private TextAnnotation _yTag1;
        private TextAnnotation _yTag2;
        private readonly List<DependencyPropertyDescriptor> _cursorWatchers = new List<DependencyPropertyDescriptor>();
        private readonly List<AnnotationBase> _cursorWatched = new List<AnnotationBase>();
        private string _cursorRefLabel = "CH1";
        private bool _cursorReferenceIsVoltage = true;
        private double _cursorRefVoltsPerDiv = 1.0;
        private double _cursorRefYPosDiv = 2.2;

        private static readonly Color[] SlotColors = new Color[]
        {
            // CH1..CH4
            Color.FromRgb(0xFF, 0xD2, 0x3F),
            Color.FromRgb(0x00, 0xD4, 0xFF),
            Color.FromRgb(0xFF, 0x5D, 0xA2),
            Color.FromRgb(0x5E, 0xE2, 0x7A),
            // D0..D15
            Color.FromRgb(0xFF, 0x8A, 0x24),
            Color.FromRgb(0x20, 0xD8, 0xE8),
            Color.FromRgb(0x86, 0xDC, 0x2E),
            Color.FromRgb(0xFF, 0x4C, 0xB2),
            Color.FromRgb(0xFF, 0xDA, 0x66),
            Color.FromRgb(0x72, 0xA4, 0xFF),
            Color.FromRgb(0xB8, 0x74, 0xF0),
            Color.FromRgb(0x52, 0xEA, 0xD0),
            Color.FromRgb(0xFF, 0xA4, 0x74),
            Color.FromRgb(0xC0, 0xCA, 0xDC),
            Color.FromRgb(0xCE, 0xE8, 0x54),
            Color.FromRgb(0x58, 0xB4, 0xEA),
            Color.FromRgb(0xEA, 0x58, 0x92),
            Color.FromRgb(0xFF, 0xC8, 0x87),
            Color.FromRgb(0x81, 0xD4, 0xAF),
            Color.FromRgb(0xD9, 0x9C, 0xF1),
            // M1..M6
            Color.FromRgb(0xB3, 0x88, 0xFF),
            Color.FromRgb(0xFF, 0x9E, 0x44),
            Color.FromRgb(0x40, 0xF2, 0xB8),
            Color.FromRgb(0xFF, 0x6E, 0x7A),
            Color.FromRgb(0xE6, 0xEE, 0x68),
            Color.FromRgb(0x7A, 0xE0, 0xFF)
        };

        private static readonly Brush CursorXBrush = FreezeBrush(Color.FromRgb(0xFF, 0xC8, 0x57));
        private static readonly Brush CursorYBrush = FreezeBrush(Color.FromRgb(0x56, 0xE3, 0x9F));
        private static readonly Brush CursorChipBg = FreezeBrush(Color.FromArgb(0xDC, 0x16, 0x1A, 0x24));

        public event EventHandler CursorsChanged;
        public event EventHandler UserViewChanged;

        public MsoUnifiedChart()
        {
            Enf.OcsFFT.Charting.ChartingBoot.EnsureInitialized();
            InitializeComponent();

            _series[0] = Ana0; _series[1] = Ana1; _series[2] = Ana2; _series[3] = Ana3;
            _series[4] = Dig0; _series[5] = Dig1; _series[6] = Dig2; _series[7] = Dig3;
            _series[8] = Dig4; _series[9] = Dig5; _series[10] = Dig6; _series[11] = Dig7;
            _series[12] = Dig8; _series[13] = Dig9; _series[14] = Dig10; _series[15] = Dig11;
            _series[16] = Dig12; _series[17] = Dig13; _series[18] = Dig14; _series[19] = Dig15;
            _series[FirstMathSlot] = Math0; _series[FirstMathSlot + 1] = Math1;
            _series[FirstMathSlot + 2] = Math2; _series[FirstMathSlot + 3] = Math3;
            _series[FirstMathSlot + 4] = Math4; _series[FirstMathSlot + 5] = Math5;

            InitDefaultSlots();

            for (int s = 0; s < TotalSlotCount; s++)
            {
                var ds = new XyDataSeries<double, double> { AcceptsUnsortedData = false };
                _dataSeries[s] = ds;
                _series[s].DataSeries = ds;
                _series[s].IsVisible = _slots[s].Visible;
            }

            var xAxis = (NumericAxis)Chart.XAxis;
            var yAxis = (NumericAxis)Chart.YAxis;
            xAxis.VisibleRange = new DoubleRange(0.0, _captureSpanSec);
            yAxis.VisibleRange = new DoubleRange(DefaultYMinDiv, DefaultYMaxDiv);

            xAxis.VisibleRangeChanged += OnXRangeChanged;
            yAxis.VisibleRangeChanged += OnYRangeChanged;
            BadgeRail.SizeChanged += delegate { RedrawBadges(); };
            OverviewCanvas.SizeChanged += delegate { RedrawOverview(); };
            Chart.SizeChanged += delegate { ScheduleLod(); RedrawBadges(); };
            Chart.Rendered += delegate { RedrawBadges(); };

            Chart.PreviewMouseDown += OnSurfaceMouseDown;
            Chart.PreviewMouseMove += OnSurfaceMouseMove;
            Chart.PreviewMouseUp += OnSurfaceMouseUp;
            Chart.LostMouseCapture += delegate { _dragActive = false; _dragZoom = false; };

            _lodTimer.Interval = TimeSpan.FromMilliseconds(16);
            _lodTimer.Tick += OnLodTick;

            Unloaded += delegate
            {
                _lodTimer.Stop();
                DetachCursorWatchers();
            };

            if (ChartingBoot.FrameCap > 0)
            {
                Chart.MaxFrameRate = ChartingBoot.FrameCap;
            }
            if (!ChartingBoot.SeriesAa)
            {
                for (int i = 0; i < _series.Length; i++)
                {
                    _series[i].AntiAliasing = false;
                }
            }
        }

        private static Brush FreezeBrush(Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            return b;
        }

        private void InitDefaultSlots()
        {
            // Analog CH1..CH4: CH1 & CH2 visible by default in upper graticule with headroom
            double[] defaultAnaY = new double[] { 2.2, 0.5, -0.5, -1.5 };
            for (int ch = 0; ch < AnalogCount; ch++)
            {
                _slots[ch] = new SlotConfig
                {
                    Visible = ch < 2,
                    VoltsPerDiv = 1.0,
                    YPosDiv = defaultAnaY[ch],
                    XOffsetSec = 0.0,
                    Label = "CH" + (ch + 1).ToString(CultureInfo.InvariantCulture),
                    BadgeColor = SlotColors[ch]
                };
            }

            // Digital D0..D15: only D0, D1, D2 visible by default in lower graticule;
            // D3..D15 unchecked by default and cleanly spaced when turned on.
            for (int d = 0; d < DigitalCount; d++)
            {
                int slot = FirstDigitalSlot + d;
                double yPos = d < 3 ? (-1.4 - d * 1.0) : (-1.4 - ((d % 4) * 0.72));
                _slots[slot] = new SlotConfig
                {
                    Visible = d < 3,
                    VoltsPerDiv = 5.0, // 3.3V / 5.0 V/div = 0.66 div crisp digital ribbon height
                    YPosDiv = yPos,
                    XOffsetSec = 0.0,
                    Label = "D" + d.ToString(CultureInfo.InvariantCulture),
                    BadgeColor = SlotColors[slot]
                };
            }

            // Math M1..M6: hidden until added
            for (int m = 0; m < MathCount; m++)
            {
                int slot = FirstMathSlot + m;
                _slots[slot] = new SlotConfig
                {
                    Visible = false,
                    VoltsPerDiv = 1.0,
                    YPosDiv = 1.3 - m * 0.9,
                    XOffsetSec = 0.0,
                    Label = "M" + (m + 1).ToString(CultureInfo.InvariantCulture),
                    BadgeColor = SlotColors[slot]
                };
            }
        }

        // ==================================================================
        // Per-Signal Configuration API (Right-Dock Controls)
        // ==================================================================

        public void ConfigureSlot(int slot, bool visible, double voltsPerDiv, double yPosDiv, double xOffsetSec, string label)
        {
            if (slot < 0 || slot >= TotalSlotCount) return;
            SlotConfig cfg = _slots[slot];
            cfg.Visible = visible;
            cfg.VoltsPerDiv = (double.IsNaN(voltsPerDiv) || double.IsInfinity(voltsPerDiv) || voltsPerDiv <= 1e-6)
                ? 1.0 : voltsPerDiv;
            cfg.YPosDiv = (double.IsNaN(yPosDiv) || double.IsInfinity(yPosDiv)) ? 0.0 : yPosDiv;
            cfg.XOffsetSec = (double.IsNaN(xOffsetSec) || double.IsInfinity(xOffsetSec)) ? 0.0 : xOffsetSec;
            if (!string.IsNullOrEmpty(label))
            {
                cfg.Label = label;
            }
            _series[slot].IsVisible = visible;
            EmitSingleSlotForViewport(slot);
            RedrawMidlines();
            RedrawBadges();
            UpdateCursorHud();
        }

        public void SetSlotMidlineVisible(int slot, bool showMidline)
        {
            if (slot < 0 || slot >= TotalSlotCount) return;
            _slots[slot].ShowMidline = showMidline;
            RedrawMidlines();
        }

        public bool IsSlotMidlineVisible(int slot)
        {
            if (slot < 0 || slot >= TotalSlotCount) return false;
            return _slots[slot].ShowMidline;
        }

        public bool TryGetSlotMidlineDiv(int slot, out double yMidDiv, out double midOffsetDiv, out double midVolts)
        {
            yMidDiv = 0.0;
            midOffsetDiv = 0.0;
            midVolts = 0.0;
            if (slot < 0 || slot >= TotalSlotCount) return false;
            SlotConfig cfg = _slots[slot];
            if (slot < FirstDigitalSlot)
            {
                midVolts = _hasAnalogMid[slot] ? _analogMidVolts[slot] : 0.0;
                midOffsetDiv = midVolts / Math.Max(1e-9, cfg.VoltsPerDiv);
                yMidDiv = cfg.YPosDiv + midOffsetDiv;
                return true;
            }
            if (slot < FirstMathSlot)
            {
                midVolts = 1.65;
                double heightDiv = Math.Max(0.18, Math.Min(3.5, 3.3 / Math.Max(0.1, cfg.VoltsPerDiv)));
                midOffsetDiv = 0.5 * heightDiv;
                yMidDiv = cfg.YPosDiv + midOffsetDiv;
                return true;
            }
            int m = slot - FirstMathSlot;
            midVolts = (m >= 0 && m < MathCount && _hasMathMid[m]) ? _mathMidVolts[m] : 0.0;
            midOffsetDiv = midVolts / Math.Max(1e-9, cfg.VoltsPerDiv);
            yMidDiv = cfg.YPosDiv + midOffsetDiv;
            return true;
        }

        private static string FormatMidVoltsTag(double volts)
        {
            double av = Math.Abs(volts);
            if (av >= 1.0 || av == 0.0)
            {
                return volts.ToString("0.###", CultureInfo.InvariantCulture) + " V";
            }
            if (av >= 1e-3)
            {
                return (volts * 1e3).ToString("0.##", CultureInfo.InvariantCulture) + " mV";
            }
            return (volts * 1e6).ToString("0.#", CultureInfo.InvariantCulture) + " \u00b5V";
        }

        private static string FormatMidlineTag(int slot, string label, double value)
        {
            if (slot >= FirstDigitalSlot && slot < FirstMathSlot) return label + " mid";
            return label + " mid " + (slot >= FirstMathSlot
                ? value.ToString("G6", CultureInfo.InvariantCulture) + " a.u."
                : FormatMidVoltsTag(value));
        }

        private void RedrawMidlines()
        {
            if (Chart == null || Chart.Annotations == null) return;
            for (int i = 0; i < _midlineAnnotations.Count; i++)
            {
                Chart.Annotations.Remove(_midlineAnnotations[i]);
            }
            _midlineAnnotations.Clear();

            for (int slot = 0; slot < TotalSlotCount; slot++)
            {
                SlotConfig cfg = _slots[slot];
                if (cfg == null || !cfg.Visible || !cfg.ShowMidline) continue;

                double yMidDiv;
                double midOffsetDiv;
                double midVolts;
                if (!TryGetSlotMidlineDiv(slot, out yMidDiv, out midOffsetDiv, out midVolts)) continue;

                Color c = cfg.BadgeColor;
                var lineBrush = new SolidColorBrush(Color.FromArgb(0xCC, c.R, c.G, c.B));
                lineBrush.Freeze();
                var textBrush = new SolidColorBrush(c);
                textBrush.Freeze();

                var hLine = new HorizontalLineAnnotation
                {
                    Y1 = yMidDiv,
                    Stroke = lineBrush,
                    StrokeThickness = 1.25,
                    StrokeDashArray = new DoubleCollection { 5, 3 },
                    IsEditable = false
                };
                string tagText = FormatMidlineTag(slot, cfg.Label, midVolts);
                var tag = new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeX,
                    X1 = 0.988,
                    Y1 = yMidDiv,
                    Text = tagText,
                    Foreground = textBrush,
                    Background = CursorChipBg,
                    FontSize = 10.0,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Right,
                    VerticalAnchorPoint = VerticalAnchorPoint.Center,
                    IsEditable = false
                };
                Chart.Annotations.Add(hLine);
                Chart.Annotations.Add(tag);
                _midlineAnnotations.Add(hLine);
                _midlineAnnotations.Add(tag);
            }
        }

        public bool IsSlotVisible(int slot)
        {
            if (slot < 0 || slot >= TotalSlotCount) return false;
            return _slots[slot].Visible;
        }

        public double GetSlotVoltsPerDiv(int slot)
        {
            if (slot < 0 || slot >= TotalSlotCount) return 1.0;
            return _slots[slot].VoltsPerDiv;
        }

        public double GetSlotYPosDiv(int slot)
        {
            if (slot < 0 || slot >= TotalSlotCount) return 0.0;
            return _slots[slot].YPosDiv;
        }

        public Color GetSlotColor(int slot)
        {
            if (slot < 0 || slot >= TotalSlotCount) return Colors.White;
            return _slots[slot].BadgeColor;
        }

        /// <summary>Find a clean non-overlapping vertical YPosDiv in [-3.7 .. +3.5]
        /// when the user enables an additional Digital or Math signal.</summary>
        public double SuggestCleanYPosDiv(int targetSlot)
        {
            bool isDigital = targetSlot >= FirstDigitalSlot && targetSlot < FirstMathSlot;
            double start = isDigital ? -1.2 : 1.4;
            double step = isDigital ? -0.75 : -0.95;
            for (int k = 0; k < 16; k++)
            {
                double cand = start + k * step;
                if (cand < -3.8) cand = 3.6 - ((k % 8) * 0.85);
                bool clash = false;
                for (int s = 0; s < TotalSlotCount; s++)
                {
                    if (s == targetSlot || !_slots[s].Visible) continue;
                    if (Math.Abs(_slots[s].YPosDiv - cand) < 0.42)
                    {
                        clash = true;
                        break;
                    }
                }
                if (!clash) return Math.Round(cand, 2);
            }
            return isDigital ? -2.0 : 0.0;
        }

        // ==================================================================
        // Capture & Math Data Ingestion
        // ==================================================================

        public void SetAnalogData(double[][] channels, double sampleRateHz, double analogSkewSec)
        {
            _analogRateHz = (sampleRateHz > 0.0 && !double.IsNaN(sampleRateHz) && !double.IsInfinity(sampleRateHz))
                ? sampleRateHz : 0.0;
            _analogSkewSec = (!double.IsNaN(analogSkewSec) && !double.IsInfinity(analogSkewSec))
                ? analogSkewSec : 0.0;
            for (int ch = 0; ch < AnalogCount; ch++)
            {
                double[] chData = (channels != null && ch < channels.Length) ? channels[ch] : null;
                _analogRaw[ch] = chData;
                if (chData != null && chData.Length > 0)
                {
                    double mid;
                    ComputePeakToPeak(chData, out mid);
                    _analogMidVolts[ch] = mid;
                    _hasAnalogMid[ch] = true;
                }
                else
                {
                    _analogMidVolts[ch] = 0.0;
                    _hasAnalogMid[ch] = false;
                }
            }
            RecomputeCaptureSpan();
            RedrawMidlines();
        }

        public void SetDigitalData(uint[] words, double sampleRateHz, int segmentLength, int segmentOffset)
        {
            _digitalRaw = words;
            _digitalRateHz = (sampleRateHz > 0.0 && !double.IsNaN(sampleRateHz) && !double.IsInfinity(sampleRateHz))
                ? sampleRateHz : 0.0;
            _digitalSegmentLen = segmentLength > 1 ? segmentLength : 0;
            _digitalSegmentOff = _digitalSegmentLen > 1
                ? (((segmentOffset % _digitalSegmentLen) + _digitalSegmentLen) % _digitalSegmentLen)
                : 0;
            RecomputeCaptureSpan();
            RedrawMidlines();
        }

        public void SetMathSlotData(int mathIndex, double[] samples, double sampleRateHz, string label)
        {
            if (mathIndex < 0 || mathIndex >= MathCount) return;
            _mathRaw[mathIndex] = samples;
            if (samples != null && samples.Length > 0)
            {
                double mid;
                ComputePeakToPeak(samples, out mid);
                _mathMidVolts[mathIndex] = mid;
                _hasMathMid[mathIndex] = true;
            }
            else
            {
                _mathMidVolts[mathIndex] = 0.0;
                _hasMathMid[mathIndex] = false;
            }
            if (sampleRateHz > 0.0 && !double.IsNaN(sampleRateHz) && !double.IsInfinity(sampleRateHz))
            {
                _mathRateHz = sampleRateHz;
            }
            else
            {
                bool anyMath = false;
                for (int m = 0; m < MathCount; m++)
                {
                    if (_mathRaw[m] != null && _mathRaw[m].Length > 0) { anyMath = true; break; }
                }
                if (!anyMath) _mathRateHz = 0.0;
            }
            int slot = FirstMathSlot + mathIndex;
            _slots[slot].Label = !string.IsNullOrEmpty(label)
                ? label
                : ("M" + (mathIndex + 1).ToString(CultureInfo.InvariantCulture));
            RecomputeCaptureSpan();
            EmitSingleSlotForViewport(slot);
            RedrawMidlines();
            RedrawBadges();
            RedrawOverview();
            UpdateCursorHud();
        }

        public void ResetMathSlot(int mathIndex)
        {
            if (mathIndex < 0 || mathIndex >= MathCount) return;
            int slot = FirstMathSlot + mathIndex;
            _mathRaw[mathIndex] = null;
            _mathMidVolts[mathIndex] = 0.0;
            _hasMathMid[mathIndex] = false;
            bool anyMath = false;
            for (int m = 0; m < MathCount; m++)
            {
                if (_mathRaw[m] != null && _mathRaw[m].Length > 0) { anyMath = true; break; }
            }
            if (!anyMath) _mathRateHz = 0.0;

            SlotConfig cfg = _slots[slot];
            cfg.Visible = false;
            cfg.ShowMidline = false;
            cfg.VoltsPerDiv = 1.0;
            cfg.YPosDiv = 1.3 - mathIndex * 0.9;
            cfg.XOffsetSec = 0.0;
            cfg.Label = "M" + (mathIndex + 1).ToString(CultureInfo.InvariantCulture);
            _series[slot].IsVisible = false;
            using (_dataSeries[slot].SuspendUpdates())
            {
                _dataSeries[slot].Clear();
            }
            RecomputeCaptureSpan();
            RedrawMidlines();
            RedrawBadges();
            RedrawOverview();
            UpdateCursorHud();
        }

        public void RenderCapture(bool fitFullSpan)
        {
            RecomputeCaptureSpan();
            if (fitFullSpan && _captureSpanSec > 0.0)
            {
                SetViewportRange(0.0, _captureSpanSec, DefaultYMinDiv, DefaultYMaxDiv);
            }
            EmitAllSlotsForViewport();
            RedrawBadges();
            RedrawOverview();
            UpdateCursorHud();
        }

        /// <summary>Auto-scales visible Analog and Math V/div so waveforms fit cleanly
        /// inside their upper/mid graticule bands with comfortable vertical headroom.</summary>
        public void AutoScaleVisibleAnalogWithHeadroom()
        {
            double[] niceSteps = new double[]
            {
                0.0001, 0.0002, 0.0005, 0.001, 0.002, 0.005,
                0.01, 0.02, 0.05, 0.1, 0.2, 0.5, 1.0, 2.0, 5.0, 10.0, 20.0
            };
            double mid;
            for (int ch = 0; ch < AnalogCount; ch++)
            {
                if (!_slots[ch].Visible || _analogRaw[ch] == null || _analogRaw[ch].Length == 0) continue;
                double vpp = ComputePeakToPeak(_analogRaw[ch], out mid);
                double targetDivSpan = 2.0; // occupy ~2.0 div out of 8.8 div -> plentiful headroom
                double rawVpd = Math.Max(0.0001, vpp / targetDivSpan);
                double chosen = niceSteps[niceSteps.Length - 1];
                for (int k = 0; k < niceSteps.Length; k++)
                {
                    if (niceSteps[k] >= rawVpd) { chosen = niceSteps[k]; break; }
                }
                _slots[ch].VoltsPerDiv = chosen;
            }
            for (int m = 0; m < MathCount; m++)
            {
                int slot = FirstMathSlot + m;
                if (!_slots[slot].Visible || _mathRaw[m] == null || _mathRaw[m].Length == 0) continue;
                double vpp = ComputePeakToPeak(_mathRaw[m], out mid);
                double rawVpd = Math.Max(0.0001, vpp / 1.8);
                double chosen = niceSteps[niceSteps.Length - 1];
                for (int k = 0; k < niceSteps.Length; k++)
                {
                    if (niceSteps[k] >= rawVpd) { chosen = niceSteps[k]; break; }
                }
                _slots[slot].VoltsPerDiv = chosen;
            }
            EmitAllSlotsForViewport();
            RedrawMidlines();
            RedrawBadges();
            UpdateCursorHud();
        }

        private static double ComputePeakToPeak(double[] data, out double mid)
        {
            mid = 0.0;
            if (data == null || data.Length == 0) return 0.0;
            double lo = double.PositiveInfinity, hi = double.NegativeInfinity;
            for (int i = 0; i < data.Length; i++)
            {
                double v = data[i];
                if (double.IsNaN(v) || double.IsInfinity(v)) continue;
                if (v < lo) lo = v;
                if (v > hi) hi = v;
            }
            if (hi < lo) return 0.0;
            mid = 0.5 * (lo + hi);
            return hi - lo;
        }

        private void RecomputeCaptureSpan()
        {
            double span = 0.0;
            if (_analogRateHz > 0.0)
            {
                for (int ch = 0; ch < AnalogCount; ch++)
                {
                    if (_analogRaw[ch] != null && _analogRaw[ch].Length > 1)
                    {
                        double s = _analogSkewSec + (_analogRaw[ch].Length - 1) / _analogRateHz;
                        if (s > span) span = s;
                    }
                }
            }
            if (_digitalRaw != null && _digitalRaw.Length > 1 && _digitalRateHz > 0.0)
            {
                double ds = (_digitalRaw.Length - 1) / _digitalRateHz;
                if (ds > span) span = ds;
            }
            if (_mathRateHz > 0.0)
            {
                for (int m = 0; m < MathCount; m++)
                {
                    if (_mathRaw[m] != null && _mathRaw[m].Length > 1)
                    {
                        double ms = (_mathRaw[m].Length - 1) / _mathRateHz;
                        if (ms > span) span = ms;
                    }
                }
            }
            if (span > 0.0) _captureSpanSec = span;
        }

        // ==================================================================
        // Viewport-Driven Fast LOD Emission (Analog + Orthogonal Digital + Math)
        // ==================================================================

        private void ScheduleLod()
        {
            _lodPending = true;
            _lodTimer.Stop();
            _lodTimer.Start();
        }

        private void OnLodTick(object sender, EventArgs e)
        {
            _lodTimer.Stop();
            if (_lodPending)
            {
                _lodPending = false;
                EmitAllSlotsForViewport();
                RedrawOverview();
            }
        }

        private void EmitAllSlotsForViewport()
        {
            for (int s = 0; s < TotalSlotCount; s++)
            {
                EmitSingleSlotForViewport(s);
            }
        }

        private void EmitSingleSlotForViewport(int slot)
        {
            if (slot < 0 || slot >= TotalSlotCount) return;
            XyDataSeries<double, double> ds = _dataSeries[slot];
            SlotConfig cfg = _slots[slot];
            if (!cfg.Visible)
            {
                using (ds.SuspendUpdates())
                {
                    ds.Clear();
                }
                return;
            }

            double vx0, vx1;
            if (!TryGetVisibleXRange(out vx0, out vx1))
            {
                vx0 = 0.0;
                vx1 = _captureSpanSec > 0.0 ? _captureSpanSec : 0.001;
            }
            double pad = 0.15 * Math.Max(1e-12, vx1 - vx0);
            double queryStart = vx0 - pad;
            double queryEnd = vx1 + pad;

            if (slot < FirstDigitalSlot)
            {
                double[] raw = _analogRaw[slot];
                EmitAnalogLikeSeries(ds, raw, _analogRateHz, _analogSkewSec + cfg.XOffsetSec,
                    cfg.VoltsPerDiv, cfg.YPosDiv, queryStart, queryEnd);
            }
            else if (slot < FirstMathSlot)
            {
                int lane = slot - FirstDigitalSlot;
                EmitDigitalLaneSeries(ds, _digitalRaw, lane, _digitalRateHz, cfg.XOffsetSec,
                    cfg.VoltsPerDiv, cfg.YPosDiv, queryStart, queryEnd);
            }
            else
            {
                int m = slot - FirstMathSlot;
                EmitAnalogLikeSeries(ds, _mathRaw[m], _mathRateHz, cfg.XOffsetSec,
                    cfg.VoltsPerDiv, cfg.YPosDiv, queryStart, queryEnd);
            }
        }

        private static void EmitAnalogLikeSeries(
            XyDataSeries<double, double> ds,
            double[] raw,
            double fs,
            double t0,
            double voltsPerDiv,
            double yPosDiv,
            double queryStart,
            double queryEnd)
        {
            using (ds.SuspendUpdates())
            {
                ds.Clear();
                if (raw == null || raw.Length == 0 || !(fs > 0.0)) return;
                int n = raw.Length;
                double dt = 1.0 / fs;
                double invVpd = 1.0 / Math.Max(1e-9, voltsPerDiv);
                int i0 = (int)Math.Floor((queryStart - t0) / dt);
                int i1 = (int)Math.Ceiling((queryEnd - t0) / dt);
                if (i0 < 0) i0 = 0;
                if (i1 >= n) i1 = n - 1;
                if (i1 < i0) return;

                int count = i1 - i0 + 1;
                if (count <= MaxAnalogDisplayPoints)
                {
                    var xs = new double[count];
                    var ys = new double[count];
                    for (int k = 0; k < count; k++)
                    {
                        int idx = i0 + k;
                        xs[k] = t0 + idx * dt;
                        double v = raw[idx];
                        if (double.IsNaN(v) || double.IsInfinity(v)) v = 0.0;
                        ys[k] = yPosDiv + v * invVpd;
                    }
                    ds.Append(xs, ys);
                }
                else
                {
                    int buckets = MaxAnalogDisplayPoints / 2;
                    var xs = new double[buckets * 2];
                    var ys = new double[buckets * 2];
                    int outIdx = 0;
                    for (int b = 0; b < buckets; b++)
                    {
                        int s = i0 + (int)((long)b * count / buckets);
                        int e = i0 + (int)((long)(b + 1) * count / buckets);
                        if (e <= s) e = s + 1;
                        if (e > i1 + 1) e = i1 + 1;
                        int minAt = s, maxAt = s;
                        double lo = raw[s], hi = raw[s];
                        for (int i = s + 1; i < e; i++)
                        {
                            double v = raw[i];
                            if (v < lo) { lo = v; minAt = i; }
                            if (v > hi) { hi = v; maxAt = i; }
                        }
                        if (minAt <= maxAt)
                        {
                            xs[outIdx] = t0 + minAt * dt;
                            ys[outIdx] = yPosDiv + lo * invVpd;
                            outIdx++;
                            xs[outIdx] = t0 + Math.Max(minAt, maxAt) * dt;
                            ys[outIdx] = yPosDiv + hi * invVpd;
                            outIdx++;
                        }
                        else
                        {
                            xs[outIdx] = t0 + maxAt * dt;
                            ys[outIdx] = yPosDiv + hi * invVpd;
                            outIdx++;
                            xs[outIdx] = t0 + minAt * dt;
                            ys[outIdx] = yPosDiv + lo * invVpd;
                            outIdx++;
                        }
                    }
                    ds.Append(xs, ys);
                }
            }
        }

        private void EmitDigitalLaneSeries(
            XyDataSeries<double, double> ds,
            uint[] words,
            int lane,
            double fs,
            double t0,
            double voltsPerDiv,
            double yPosDiv,
            double queryStart,
            double queryEnd)
        {
            using (ds.SuspendUpdates())
            {
                ds.Clear();
                if (words == null || words.Length == 0 || !(fs > 0.0) || lane < 0 || lane >= 32) return;
                int n = words.Length;
                double dt = 1.0 / fs;
                double heightDiv = Math.Max(0.18, Math.Min(3.5, 3.3 / Math.Max(0.1, voltsPerDiv)));
                double lowY = yPosDiv;
                double highY = yPosDiv + heightDiv;

                int i0 = (int)Math.Floor((queryStart - t0) / dt);
                int i1 = (int)Math.Ceiling((queryEnd - t0) / dt) + 1;
                if (i0 < 0) i0 = 0;
                if (i1 > n) i1 = n;
                if (i1 <= i0) return;

                uint mask = 1u << lane;
                int span = i1 - i0;
                int segLen = _digitalSegmentLen;
                int segOff = _digitalSegmentOff;
                bool segActive = segLen > 1 && n > segLen;

                if (span > DigitalFastPoolThreshold)
                {
                    int blocks = 800;
                    var xs = new List<double>(blocks * 3 + 2);
                    var ys = new List<double>(blocks * 3 + 2);
                    for (int b = 0; b < blocks; b++)
                    {
                        int s = i0 + (int)((long)b * span / blocks);
                        int e = Math.Max(s + 1, i0 + (int)((long)(b + 1) * span / blocks));
                        if (e > i1) e = i1;
                        bool sawLow = false, sawHigh = false;
                        for (int i = s; i < e; i++)
                        {
                            if ((words[i] & mask) != 0u) sawHigh = true;
                            else sawLow = true;
                            if (sawLow && sawHigh) break;
                        }
                        double ts = t0 + s * dt;
                        xs.Add(ts);
                        ys.Add(sawLow ? lowY : highY);
                        xs.Add(ts);
                        ys.Add(sawHigh ? highY : lowY);
                        int eEnd = e - 1;
                        if (eEnd < s) eEnd = s;
                        xs.Add(t0 + eEnd * dt);
                        ys.Add(((words[eEnd] & mask) != 0u) ? highY : lowY);
                    }
                    ds.Append(xs, ys);
                }
                else
                {
                    var xs = new List<double>(Math.Min(span * 2 + 4, 8192));
                    var ys = new List<double>(Math.Min(span * 2 + 4, 8192));
                    int prev = (words[i0] & mask) != 0u ? 1 : 0;
                    xs.Add(t0 + i0 * dt);
                    ys.Add(prev == 1 ? highY : lowY);
                    for (int i = i0 + 1; i < i1; i++)
                    {
                        int cur = (words[i] & mask) != 0u ? 1 : 0;
                        if (segActive && ((i + segOff) % segLen) == 0)
                        {
                            xs.Add(t0 + (i - 0.75) * dt);
                            ys.Add(prev == 1 ? highY : lowY);
                            xs.Add(t0 + (i - 0.50) * dt);
                            ys.Add(double.NaN);
                            xs.Add(t0 + i * dt);
                            ys.Add(cur == 1 ? highY : lowY);
                            prev = cur;
                            continue;
                        }
                        if (cur != prev)
                        {
                            // IsDigitalLine="True" draws the horizontal plateau then vertical step automatically
                            xs.Add(t0 + i * dt);
                            ys.Add(cur == 1 ? highY : lowY);
                            prev = cur;
                        }
                    }
                    if (i1 - 1 > i0)
                    {
                        xs.Add(t0 + (i1 - 1) * dt);
                        ys.Add(prev == 1 ? highY : lowY);
                    }
                    ds.Append(xs, ys);
                }
            }
        }

        // ==================================================================
        // Left-Gutter Baseline Badges & Optional Capture Overview Strip
        // ==================================================================

        private double PlotTopInsetPx()
        {
            return Chart != null && Chart.AxisAreaTop != null ? Chart.AxisAreaTop.ActualHeight : 0.0;
        }

        private double PlotBottomInsetPx()
        {
            var xAx = Chart != null ? Chart.XAxis as NumericAxis : null;
            return xAx != null ? xAx.ActualHeight : 0.0;
        }

        private double YDivToPixel(double yDiv, double y0, double y1)
        {
            double topInset = PlotTopInsetPx();
            try
            {
                var yAx = Chart != null ? Chart.YAxis as NumericAxis : null;
                var calc = yAx != null ? yAx.GetCurrentCoordinateCalculator() : null;
                if (calc != null)
                {
                    double c = calc.GetCoordinate(yDiv);
                    if (!double.IsNaN(c) && !double.IsInfinity(c))
                    {
                        return topInset + c;
                    }
                }
            }
            catch (Exception)
            {
                // Fall back to exact plot-box affine mapping below
            }
            double totalH = BadgeRail != null ? BadgeRail.ActualHeight : 0.0;
            double plotH = Math.Max(1.0, totalH - topInset - PlotBottomInsetPx());
            return topInset + (1.0 - (yDiv - y0) / (y1 - y0)) * plotH;
        }

        private void RedrawBadges()
        {
            if (BadgeCanvas == null || BadgeRail == null) return;
            BadgeCanvas.Children.Clear();
            double h = BadgeRail.ActualHeight;
            if (h <= 8.0) return;
            double y0, y1;
            if (!TryGetVisibleYRange(out y0, out y1) || y1 <= y0) return;

            double topLim = Math.Max(1.0, PlotTopInsetPx());
            double botLim = Math.Max(topLim + 20.0, h - PlotBottomInsetPx());

            for (int s = 0; s < TotalSlotCount; s++)
            {
                SlotConfig cfg = _slots[s];
                if (!cfg.Visible) continue;

                // R181: project Analog/Math onto exact 0-baseline (YPosDiv) and Digital onto
                // the geometric midpoint of its [YPosDiv .. YPosDiv + heightDiv] step trace
                // via SciChart's YAxis coordinate calculator + AxisAreaTop (sub-pixel alignment).
                double digitalHeightDiv = Math.Max(0.18, Math.Min(3.5, 3.3 / Math.Max(0.1, cfg.VoltsPerDiv)));
                double targetDiv = (s >= FirstDigitalSlot && s < FirstMathSlot)
                    ? (cfg.YPosDiv + 0.5 * digitalHeightDiv)
                    : cfg.YPosDiv;
                if (targetDiv < y0 - 0.15 * (y1 - y0) || targetDiv > y1 + 0.15 * (y1 - y0)) continue;

                double py = YDivToPixel(targetDiv, y0, y1);
                if (py < topLim - 8.0 || py > botLim + 8.0) continue;

                double boxTop = Math.Max(topLim, Math.Min(botLim - 18.0, py - 9.0));
                var strokeBrush = new SolidColorBrush(cfg.BadgeColor);

                var tick = new System.Windows.Shapes.Line
                {
                    X1 = 56.0,
                    Y1 = py,
                    X2 = 64.0,
                    Y2 = py,
                    Stroke = strokeBrush,
                    StrokeThickness = 1.5
                };
                BadgeCanvas.Children.Add(tick);

                var border = new Border
                {
                    Background = new SolidColorBrush(Color.FromArgb(0x2E, cfg.BadgeColor.R, cfg.BadgeColor.G, cfg.BadgeColor.B)),
                    BorderBrush = strokeBrush,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(4, 0, 4, 0),
                    Width = 53,
                    Height = 18
                };
                var txt = new TextBlock
                {
                    Text = cfg.Label,
                    FontFamily = new FontFamily("Consolas"),
                    FontSize = 10,
                    FontWeight = FontWeights.SemiBold,
                    VerticalAlignment = VerticalAlignment.Center,
                    Foreground = strokeBrush,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                border.Child = txt;
                Canvas.SetLeft(border, 3.0);
                Canvas.SetTop(border, boxTop);
                BadgeCanvas.Children.Add(border);
            }
        }

        public void SetOverviewVisible(bool visible)
        {
            if (OverviewHost == null) return;
            OverviewHost.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (visible) RedrawOverview();
        }

        private void RedrawOverview()
        {
            if (OverviewCanvas == null || OverviewHost == null || OverviewHost.Visibility != Visibility.Visible) return;
            OverviewCanvas.Children.Clear();
            double w = OverviewCanvas.ActualWidth;
            double h = OverviewCanvas.ActualHeight;
            if (w <= 8.0 || h <= 6.0 || _captureSpanSec <= 0.0) return;

            double vx0, vx1;
            if (!TryGetVisibleXRange(out vx0, out vx1)) return;
            double f0 = Math.Max(0.0, Math.Min(1.0, vx0 / _captureSpanSec));
            double f1 = Math.Max(f0, Math.Min(1.0, vx1 / _captureSpanSec));
            var winRect = new Rectangle
            {
                Width = Math.Max(4.0, (f1 - f0) * w),
                Height = Math.Max(4.0, h - 4.0),
                Fill = new SolidColorBrush(Color.FromArgb(0x38, 0x4C, 0x9A, 0xFF)),
                Stroke = new SolidColorBrush(Color.FromRgb(0x4C, 0x9A, 0xFF)),
                StrokeThickness = 1
            };
            Canvas.SetLeft(winRect, f0 * w);
            Canvas.SetTop(winRect, 2.0);
            OverviewCanvas.Children.Add(winRect);
        }

        // ==================================================================
        // Draggable Oscilloscope Cursors (X1/X2 Time + Y1/Y2 Voltage/Div)
        // ==================================================================

        // Preserve the old overload for physical-voltage callers. Math
        // dimensions are not tracked through cascaded stages, so its cursor
        // uses generic numeric units rather than labeling every result volts.
        public void SetCursorReferenceScale(string label, double voltsPerDiv, double yPosDiv)
        {
            SetCursorReferenceScale(label, voltsPerDiv, yPosDiv, true);
        }

        public void SetCursorReferenceScale(string label, double unitsPerDiv, double yPosDiv, bool isVoltage)
        {
            _cursorRefLabel = string.IsNullOrEmpty(label) ? "CH1" : label;
            _cursorRefVoltsPerDiv = unitsPerDiv > 1e-6 ? unitsPerDiv : 1.0;
            _cursorRefYPosDiv = yPosDiv;
            _cursorReferenceIsVoltage = isVoltage;
            UpdateCursorHud();
        }

        public bool CursorReferenceIsVoltage { get { return _cursorReferenceIsVoltage; } }

        public void SetTimeCursors(bool enabled)
        {
            _xCursorsEnabled = enabled;
            RebuildCursors();
        }

        public void SetVoltageCursors(bool enabled)
        {
            _yCursorsEnabled = enabled;
            RebuildCursors();
        }

        public bool TryGetTimeCursors(out double x1Sec, out double x2Sec)
        {
            x1Sec = 0.0;
            x2Sec = 0.0;
            if (!_xCursorsEnabled || _xLine1 == null || _xLine2 == null) return false;
            x1Sec = Convert.ToDouble(_xLine1.X1, CultureInfo.InvariantCulture);
            x2Sec = Convert.ToDouble(_xLine2.X1, CultureInfo.InvariantCulture);
            return true;
        }

        public bool TryGetVoltageCursors(out double v1Volts, out double v2Volts)
        {
            if (_cursorReferenceIsVoltage) return TryGetCursorValues(out v1Volts, out v2Volts);
            v1Volts = v2Volts = 0.0;
            return false; // a math value is not necessarily a voltage
        }

        public bool TryGetCursorValues(out double first, out double second)
        {
            first = second = 0.0;
            if (!_yCursorsEnabled || _yLine1 == null || _yLine2 == null) return false;
            double d1 = Convert.ToDouble(_yLine1.Y1, CultureInfo.InvariantCulture);
            double d2 = Convert.ToDouble(_yLine2.Y1, CultureInfo.InvariantCulture);
            first = (d1 - _cursorRefYPosDiv) * _cursorRefVoltsPerDiv;
            second = (d2 - _cursorRefYPosDiv) * _cursorRefVoltsPerDiv;
            return true;
        }

        private void RebuildCursors()
        {
            double prevX1 = 0.0, prevX2 = 0.0;
            bool hadX = _xLine1 != null && _xLine2 != null;
            if (hadX)
            {
                prevX1 = Convert.ToDouble(_xLine1.X1, CultureInfo.InvariantCulture);
                prevX2 = Convert.ToDouble(_xLine2.X1, CultureInfo.InvariantCulture);
            }
            double prevY1 = 0.0, prevY2 = 0.0;
            bool hadY = _yLine1 != null && _yLine2 != null;
            if (hadY)
            {
                prevY1 = Convert.ToDouble(_yLine1.Y1, CultureInfo.InvariantCulture);
                prevY2 = Convert.ToDouble(_yLine2.Y1, CultureInfo.InvariantCulture);
            }

            DetachCursorWatchers();
            Chart.Annotations.Clear();
            _xLine1 = _xLine2 = null;
            _xTag1 = _xTag2 = null;
            _yLine1 = _yLine2 = null;
            _yTag1 = _yTag2 = null;

            double vx0, vx1, vy0, vy1;
            if (!TryGetVisibleXRange(out vx0, out vx1)) { vx0 = 0.0; vx1 = _captureSpanSec; }
            if (!TryGetVisibleYRange(out vy0, out vy1)) { vy0 = DefaultYMinDiv; vy1 = DefaultYMaxDiv; }

            if (_xCursorsEnabled)
            {
                double xSpan = Math.Max(1e-12, vx1 - vx0);
                double t1 = (hadX && prevX1 >= vx0 && prevX1 <= vx1) ? prevX1 : (vx0 + 0.28 * xSpan);
                double t2 = (hadX && prevX2 >= vx0 && prevX2 <= vx1) ? prevX2 : (vx0 + 0.72 * xSpan);

                _xLine1 = new VerticalLineAnnotation
                {
                    X1 = t1,
                    Stroke = CursorXBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 6, 3 },
                    IsEditable = true,
                    DragDirections = XyDirection.XDirection
                };
                _xTag1 = new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeY,
                    X1 = t1,
                    Y1 = 0.02,
                    Text = "X1",
                    Foreground = CursorXBrush,
                    Background = CursorChipBg,
                    FontSize = 10.5,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Center,
                    VerticalAnchorPoint = VerticalAnchorPoint.Top
                };
                Chart.Annotations.Add(_xLine1);
                Chart.Annotations.Add(_xTag1);
                WatchCursor(_xLine1, AnnotationBase.X1Property);

                _xLine2 = new VerticalLineAnnotation
                {
                    X1 = t2,
                    Stroke = CursorXBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 3, 3 },
                    IsEditable = true,
                    DragDirections = XyDirection.XDirection
                };
                _xTag2 = new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeY,
                    X1 = t2,
                    Y1 = 0.02,
                    Text = "X2",
                    Foreground = CursorXBrush,
                    Background = CursorChipBg,
                    FontSize = 10.5,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Center,
                    VerticalAnchorPoint = VerticalAnchorPoint.Top
                };
                Chart.Annotations.Add(_xLine2);
                Chart.Annotations.Add(_xTag2);
                WatchCursor(_xLine2, AnnotationBase.X1Property);
            }

            if (_yCursorsEnabled)
            {
                double ySpan = Math.Max(0.2, vy1 - vy0);
                double d1 = (hadY && prevY1 >= vy0 && prevY1 <= vy1) ? prevY1 : (vy0 + 0.72 * ySpan);
                double d2 = (hadY && prevY2 >= vy0 && prevY2 <= vy1) ? prevY2 : (vy0 + 0.34 * ySpan);

                _yLine1 = new HorizontalLineAnnotation
                {
                    Y1 = d1,
                    Stroke = CursorYBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 6, 3 },
                    IsEditable = true,
                    DragDirections = XyDirection.YDirection
                };
                _yTag1 = new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeX,
                    X1 = 0.015,
                    Y1 = d1,
                    Text = "Y1",
                    Foreground = CursorYBrush,
                    Background = CursorChipBg,
                    FontSize = 10.5,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Left,
                    VerticalAnchorPoint = VerticalAnchorPoint.Center
                };
                Chart.Annotations.Add(_yLine1);
                Chart.Annotations.Add(_yTag1);
                WatchCursor(_yLine1, AnnotationBase.Y1Property);

                _yLine2 = new HorizontalLineAnnotation
                {
                    Y1 = d2,
                    Stroke = CursorYBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 3, 3 },
                    IsEditable = true,
                    DragDirections = XyDirection.YDirection
                };
                _yTag2 = new TextAnnotation
                {
                    CoordinateMode = AnnotationCoordinateMode.RelativeX,
                    X1 = 0.015,
                    Y1 = d2,
                    Text = "Y2",
                    Foreground = CursorYBrush,
                    Background = CursorChipBg,
                    FontSize = 10.5,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Left,
                    VerticalAnchorPoint = VerticalAnchorPoint.Center
                };
                Chart.Annotations.Add(_yLine2);
                Chart.Annotations.Add(_yTag2);
                WatchCursor(_yLine2, AnnotationBase.Y1Property);
            }

            RedrawMidlines();
            UpdateCursorHud();
        }

        private void WatchCursor(AnnotationBase annotation, DependencyProperty prop)
        {
            DependencyPropertyDescriptor desc = DependencyPropertyDescriptor.FromProperty(prop, annotation.GetType());
            if (desc == null) return;
            desc.AddValueChanged(annotation, OnCursorMoved);
            _cursorWatchers.Add(desc);
            _cursorWatched.Add(annotation);
        }

        private void DetachCursorWatchers()
        {
            for (int i = 0; i < _cursorWatchers.Count; i++)
            {
                _cursorWatchers[i].RemoveValueChanged(_cursorWatched[i], OnCursorMoved);
            }
            _cursorWatchers.Clear();
            _cursorWatched.Clear();
        }

        private void OnCursorMoved(object sender, EventArgs e)
        {
            if (sender == _xLine1 && _xTag1 != null) _xTag1.X1 = _xLine1.X1;
            else if (sender == _xLine2 && _xTag2 != null) _xTag2.X1 = _xLine2.X1;
            else if (sender == _yLine1 && _yTag1 != null) _yTag1.Y1 = _yLine1.Y1;
            else if (sender == _yLine2 && _yTag2 != null) _yTag2.Y1 = _yLine2.Y1;
            UpdateCursorHud();
            EventHandler h = CursorsChanged;
            if (h != null) h(this, EventArgs.Empty);
        }

        private void UpdateCursorHud()
        {
            if (CursorHudBorder == null || CursorHudText == null) return;
            if (!_xCursorsEnabled && !_yCursorsEnabled)
            {
                CursorHudBorder.Visibility = Visibility.Collapsed;
                return;
            }
            var lines = new List<string>(2);
            double t1, t2;
            if (TryGetTimeCursors(out t1, out t2))
            {
                double dt = t2 - t1;
                double adt = Math.Abs(dt);
                string freqPart = adt > 1e-12 ? ("  1/\u0394t=" + FormatHz(1.0 / adt)) : "";
                lines.Add("X1=" + FormatSec(t1) + "  X2=" + FormatSec(t2) + "  \u0394t=" + FormatSec(dt) + freqPart);
            }
            double v1, v2;
            if (TryGetCursorValues(out v1, out v2))
            {
                double dv = v2 - v1;
                string unit = _cursorReferenceIsVoltage ? " V" : " a.u.";
                string delta = _cursorReferenceIsVoltage ? "\u0394V=" : "\u0394Y=";
                lines.Add("Y[" + _cursorRefLabel + "] Y1="
                    + v1.ToString("G6", CultureInfo.InvariantCulture) + unit + "  Y2="
                    + v2.ToString("G6", CultureInfo.InvariantCulture) + unit + "  " + delta
                    + (dv >= 0.0 ? "+" : "") + dv.ToString("G6", CultureInfo.InvariantCulture) + unit);
            }
            CursorHudText.Text = string.Join("\n", lines.ToArray());
            CursorHudBorder.Visibility = Visibility.Visible;
        }

        private static string FormatSec(double s)
        {
            double a = Math.Abs(s);
            string sign = s < 0.0 ? "-" : "";
            if (a >= 1.0) return sign + a.ToString("0.####", CultureInfo.InvariantCulture) + " s";
            if (a >= 1e-3) return sign + (a * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " ms";
            if (a >= 1e-6) return sign + (a * 1e6).ToString("0.##", CultureInfo.InvariantCulture) + " \u00b5s";
            return sign + (a * 1e9).ToString("0.#", CultureInfo.InvariantCulture) + " ns";
        }

        private static string FormatHz(double hz)
        {
            if (hz >= 1e6) return (hz / 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " MHz";
            if (hz >= 1e3) return (hz / 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " kHz";
            return hz.ToString("0.##", CultureInfo.InvariantCulture) + " Hz";
        }

        // ==================================================================
        // Unified Mouse Drag Law (Left-drag = 2D Pan, Right-drag = 2D Zoom)
        // ==================================================================

        private static bool HitEditableCursor(DependencyObject hit)
        {
            DependencyObject cur = hit;
            while (cur != null)
            {
                var ann = cur as AnnotationBase;
                if (ann != null && ann.IsEditable) return true;
                cur = VisualTreeHelper.GetParent(cur);
            }
            return false;
        }

        private void OnSurfaceMouseDown(object sender, MouseButtonEventArgs e)
        {
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (RubberBandModifier != null)
            {
                RubberBandModifier.IsEnabled = shift && !ctrl;
            }
            if (e.ChangedButton == MouseButton.Left && shift && !ctrl)
            {
                return;
            }
            if (e.ChangedButton == MouseButton.Left && !ctrl && HitEditableCursor(e.OriginalSource as DependencyObject))
            {
                return;
            }
            if (e.ChangedButton == MouseButton.Left && !ctrl && e.ClickCount == 2)
            {
                ZoomExtents();
                e.Handled = true;
                return;
            }
            if (e.ChangedButton != MouseButton.Left
                && e.ChangedButton != MouseButton.Right
                && e.ChangedButton != MouseButton.Middle)
            {
                return;
            }

            double x0, x1, y0, y1;
            if (!TryGetVisibleXRange(out x0, out x1) || !TryGetVisibleYRange(out y0, out y1))
            {
                return;
            }

            Point grab = e.GetPosition(Chart);
            double fx = Math.Max(0.0, Math.Min(1.0, grab.X / Math.Max(1.0, Chart.ActualWidth)));
            double fy = Math.Max(0.0, Math.Min(1.0, 1.0 - (grab.Y / Math.Max(1.0, Chart.ActualHeight))));
            try
            {
                var xc = ((NumericAxis)Chart.XAxis).GetCurrentCoordinateCalculator();
                var yc = ((NumericAxis)Chart.YAxis).GetCurrentCoordinateCalculator();
                if (xc != null && yc != null)
                {
                    double ax = xc.GetDataValue(grab.X);
                    double ay = yc.GetDataValue(grab.Y);
                    if (!double.IsNaN(ax) && !double.IsInfinity(ax) && x1 > x0)
                        fx = Math.Max(0.0, Math.Min(1.0, (ax - x0) / (x1 - x0)));
                    if (!double.IsNaN(ay) && !double.IsInfinity(ay) && y1 > y0)
                        fy = Math.Max(0.0, Math.Min(1.0, (ay - y0) / (y1 - y0)));
                }
            }
            catch (Exception) { }

            _dragActive = true;
            _dragZoom = (e.ChangedButton == MouseButton.Right) || ctrl;
            _dragButton = e.ChangedButton;
            _dragStartPt = grab;
            _dragStartX0 = x0;
            _dragStartX1 = x1;
            _dragStartY0 = y0;
            _dragStartY1 = y1;
            _dragAnchorX = x0 + fx * (x1 - x0);
            _dragAnchorY = y0 + fy * (y1 - y0);
            Chart.CaptureMouse();
            e.Handled = true;
        }

        private void OnSurfaceMouseMove(object sender, MouseEventArgs e)
        {
            if (!_dragActive) return;
            bool pressed =
                (_dragButton == MouseButton.Left && e.LeftButton == MouseButtonState.Pressed) ||
                (_dragButton == MouseButton.Right && e.RightButton == MouseButtonState.Pressed) ||
                (_dragButton == MouseButton.Middle && e.MiddleButton == MouseButtonState.Pressed);
            if (!pressed)
            {
                _dragActive = false;
                _dragZoom = false;
                if (Chart.IsMouseCaptured) Chart.ReleaseMouseCapture();
                return;
            }

            Point now = e.GetPosition(Chart);
            double dx = now.X - _dragStartPt.X;
            double dy = now.Y - _dragStartPt.Y;
            double xSpan = _dragStartX1 - _dragStartX0;
            double ySpan = _dragStartY1 - _dragStartY0;
            if (xSpan <= 0.0 || ySpan <= 0.0) return;

            if (_dragZoom)
            {
                double xFactor = Math.Exp(-dx / 240.0);
                double yFactor = Math.Exp(dy / 240.0);
                double newXSpan = Math.Max(1e-10, Math.Min(1e4, xSpan * xFactor));
                double newYSpan = Math.Max(0.4, Math.Min(60.0, ySpan * yFactor));
                double fx = (_dragAnchorX - _dragStartX0) / xSpan;
                double fy = (_dragAnchorY - _dragStartY0) / ySpan;
                double nx0 = _dragAnchorX - fx * newXSpan;
                double ny0 = _dragAnchorY - fy * newYSpan;
                SetViewportRange(nx0, nx0 + newXSpan, ny0, ny0 + newYSpan);
            }
            else
            {
                double w = Math.Max(40.0, Chart.ActualWidth - 52.0);
                double h = Math.Max(40.0, Chart.ActualHeight - 32.0);
                double shiftX = -dx / w * xSpan;
                double shiftY = dy / h * ySpan;
                SetViewportRange(_dragStartX0 + shiftX, _dragStartX1 + shiftX,
                                 _dragStartY0 + shiftY, _dragStartY1 + shiftY);
            }
            ScheduleLod();
            RaiseUserViewChanged();
            e.Handled = true;
        }

        private void OnSurfaceMouseUp(object sender, MouseButtonEventArgs e)
        {
            if (!_dragActive || e.ChangedButton != _dragButton) return;
            _dragActive = false;
            _dragZoom = false;
            if (Chart.IsMouseCaptured) Chart.ReleaseMouseCapture();
            EmitAllSlotsForViewport();
            e.Handled = true;
        }

        // ==================================================================
        // Axis Range Helpers & IZoomableChart / IVerticalPanChart
        // ==================================================================

        private void OnXRangeChanged(object sender, VisibleRangeChangedEventArgs e)
        {
            if (_suppressRangeEcho) return;
            ScheduleLod();
            RedrawOverview();
        }

        private void OnYRangeChanged(object sender, VisibleRangeChangedEventArgs e)
        {
            if (_suppressRangeEcho) return;
            RedrawBadges();
        }

        public bool TryGetVisibleXRange(out double min, out double max)
        {
            min = 0.0;
            max = 0.0;
            var ax = Chart != null ? Chart.XAxis as NumericAxis : null;
            if (ax == null || ax.VisibleRange == null) return false;
            min = Convert.ToDouble(ax.VisibleRange.Min, CultureInfo.InvariantCulture);
            max = Convert.ToDouble(ax.VisibleRange.Max, CultureInfo.InvariantCulture);
            return !double.IsNaN(min) && !double.IsNaN(max) && max > min;
        }

        public bool TryGetVisibleYRange(out double min, out double max)
        {
            min = DefaultYMinDiv;
            max = DefaultYMaxDiv;
            var ax = Chart != null ? Chart.YAxis as NumericAxis : null;
            if (ax == null || ax.VisibleRange == null) return false;
            min = Convert.ToDouble(ax.VisibleRange.Min, CultureInfo.InvariantCulture);
            max = Convert.ToDouble(ax.VisibleRange.Max, CultureInfo.InvariantCulture);
            return !double.IsNaN(min) && !double.IsNaN(max) && max > min;
        }

        public void SetViewportRange(double x0, double x1, double y0, double y1)
        {
            if (double.IsNaN(x0) || double.IsNaN(x1) || double.IsInfinity(x0) || double.IsInfinity(x1) || x1 <= x0) return;
            if (double.IsNaN(y0) || double.IsNaN(y1) || double.IsInfinity(y0) || double.IsInfinity(y1) || y1 <= y0) return;
            _suppressRangeEcho = true;
            try
            {
                ((NumericAxis)Chart.XAxis).VisibleRange = new DoubleRange(x0, x1);
                ((NumericAxis)Chart.YAxis).VisibleRange = new DoubleRange(y0, y1);
            }
            finally
            {
                _suppressRangeEcho = false;
            }
            RedrawBadges();
            RedrawOverview();
        }

        public void ZoomIn()
        {
            ZoomX(0.8);
        }

        public void ZoomOut()
        {
            ZoomX(1.25);
        }

        private void ZoomX(double factor)
        {
            if (factor <= 0.0) return;
            double x0, x1, y0, y1;
            if (!TryGetVisibleXRange(out x0, out x1) || !TryGetVisibleYRange(out y0, out y1)) return;
            double mid = 0.5 * (x0 + x1);
            double half = 0.5 * (x1 - x0) * factor;
            SetViewportRange(mid - half, mid + half, y0, y1);
            EmitAllSlotsForViewport();
        }

        public void JumpStart()
        {
            double x0, x1, y0, y1;
            if (!TryGetVisibleXRange(out x0, out x1) || !TryGetVisibleYRange(out y0, out y1)) return;
            double span = Math.Max(1e-9, x1 - x0);
            SetViewportRange(0.0, span, y0, y1);
            EmitAllSlotsForViewport();
        }

        public void JumpEnd()
        {
            double x0, x1, y0, y1;
            if (!TryGetVisibleXRange(out x0, out x1) || !TryGetVisibleYRange(out y0, out y1)) return;
            double span = Math.Max(1e-9, x1 - x0);
            double end = _captureSpanSec > 0.0 ? _captureSpanSec : x1;
            SetViewportRange(Math.Max(0.0, end - span), end, y0, y1);
            EmitAllSlotsForViewport();
        }

        public void PanX(double fractionOfSpan)
        {
            double x0, x1, y0, y1;
            if (!TryGetVisibleXRange(out x0, out x1) || !TryGetVisibleYRange(out y0, out y1)) return;
            double shift = (x1 - x0) * fractionOfSpan;
            SetViewportRange(x0 + shift, x1 + shift, y0, y1);
            EmitAllSlotsForViewport();
        }

        public void PanY(double fractionOfSpan)
        {
            double x0, x1, y0, y1;
            if (!TryGetVisibleXRange(out x0, out x1) || !TryGetVisibleYRange(out y0, out y1)) return;
            double shift = (y1 - y0) * fractionOfSpan;
            SetViewportRange(x0, x1, y0 + shift, y1 + shift);
        }

        public void ZoomExtents()
        {
            double end = _captureSpanSec > 0.0 ? _captureSpanSec : 0.001;
            SetViewportRange(0.0, end, DefaultYMinDiv, DefaultYMaxDiv);
            EmitAllSlotsForViewport();
        }

        private void RaiseUserViewChanged()
        {
            EventHandler h = UserViewChanged;
            if (h != null) h(this, EventArgs.Empty);
        }
    }
}
