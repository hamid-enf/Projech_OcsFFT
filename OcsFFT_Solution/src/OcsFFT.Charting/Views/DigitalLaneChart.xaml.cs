// =====================================================================
// ENF OcsFFT — Charting / Views / DigitalLaneChart.xaml.cs
// ---------------------------------------------------------------------------
// Logic-lane chart façade for the digital instrument (D0..D9). Consumers
// never touch SciChart: they call BeginStream / AppendStream / ClearAll.
//
// Word-to-points conversion is EDGE-PRESERVING: per lane, only real level
// transitions plus one anchor at each chunk end become points (a vertical
// edge is drawn as two points at the transition sample time). There is no
// decimation by design -- dropping samples of a digital signal would
// invent a waveform that never existed (no-fake-data rule). Memory stays
// bounded by the per-lane FIFO capacity.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Enf.OcsFFT.Core.Ui;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals.Annotations;
using SciChart.Charting.Visuals.Axes;
using SciChart.Charting.Visuals.RenderableSeries;
using SciChart.Data.Model;

namespace Enf.OcsFFT.Charting.Views
{
    /// <summary>
    /// One inline decoder overlay (stage 6.2): a translucent band with a
    /// centered label in the gap ABOVE the lane's trace. Pure data — the
    /// App layer maps Core decoder annotations to these.
    /// </summary>
    public sealed class LaneBand
    {
        public readonly double StartSeconds;
        public readonly double EndSeconds;
        public readonly int Lane;
        public readonly string Label;
        public readonly Color Color;
        public LaneBand(int lane, double startSeconds, double endSeconds, string label, Color color)
        {
            Lane = lane;
            StartSeconds = startSeconds;
            EndSeconds = endSeconds;
            Label = label ?? "";
            Color = color;
        }
    }

    public partial class DigitalLaneChart : UserControl, IZoomableChart
    {
        public const int LaneCount = 10;

        private readonly FastLineRenderableSeries[] _lanes;
        private readonly bool[] _hasLastLevel = new bool[LaneCount];
        private readonly int[] _lastLevel = new int[LaneCount];
        // Scratch point buffers per lane (reused, grow-only) so streaming
        // does not churn the garbage collector.
        private readonly double[][] _scratchX = new double[LaneCount][];
        private readonly double[][] _scratchY = new double[LaneCount][];
        private long _position;
        // Stage 7.0: total captured span (seconds) — the zoom clamp bound.
        private double _maxTimeSeconds;

        // Stage 6.1: draggable A/B time markers (amber/cyan) — the same
        // verified annotation pattern as SimpleHeatmapChart (IsEditable +
        // XyDirection.XDirection + typed DragDelta/DragEnded handlers).
        private readonly VerticalLineAnnotation[] _timeMarkers = new VerticalLineAnnotation[2];

        // Stage 6.2: inline decoder bands (translucent BoxAnnotation + a
        // centered TextAnnotation per band — the annotation API verified
        // against the official AnnotationsAreEasy example: BoxAnnotation
        // uses Background/BorderBrush, NOT Fill).
        private readonly List<AnnotationBase> _bandAnnotations = new List<AnnotationBase>();

        public DigitalLaneChart()
        {
            InitializeComponent();
            _lanes = new[] { Lane0, Lane1, Lane2, Lane3, Lane4, Lane5, Lane6, Lane7, Lane8, Lane9 };

            // Fixed lane geometry: one lane unit apart, half a unit of
            // padding top and bottom. D0 (lane 0) is the top lane.
            ((NumericAxis)Chart.YAxis).VisibleRange =
                new DoubleRange(-0.5, LaneCount * 2 - 0.5);
        }

        /// <summary>
        /// Switch to streaming: every lane's series becomes a FIFO buffer
        /// of the given capacity. Call before AppendStream.
        /// </summary>
        public void BeginStream(int fifoCapacity)
        {
            if (fifoCapacity < 100) fifoCapacity = 100;
            for (int i = 0; i < LaneCount; i++)
            {
                var series = new XyDataSeries<double, double>
                {
                    FifoCapacity = fifoCapacity
                };
                _lanes[i].DataSeries = series;
                _hasLastLevel[i] = false;
            }
            _position = 0;
        }

        /// <summary>
        /// Append bus words (one uint per sample step, bit k = lane k
        /// level). Time axis = absolute sample time at sampleRateHz.
        /// </summary>
        public void AppendStream(uint[] words, double sampleRateHz)
        {
            if (words == null || words.Length == 0) return;
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");

            double dt = 1.0 / sampleRateHz;
            double t0 = _position / sampleRateHz;

            for (int lane = 0; lane < LaneCount; lane++)
            {
                var series = _lanes[lane].DataSeries as XyDataSeries<double, double>;
                if (series == null)
                {
                    BeginStream(100000);
                    series = (XyDataSeries<double, double>)_lanes[lane].DataSeries;
                }

                int baseY = (LaneCount - 1 - lane) * 2;
                int firstLevel = LevelOf(words[0], lane);
                int previous = _hasLastLevel[lane] ? _lastLevel[lane] : firstLevel;
                int pointCount = 0;

                // Anchor at the chunk start (connects to the previous
                // chunk; if the level changed at this sample the vertical
                // edge lands exactly on it).
                Emit(lane, ref pointCount, t0, baseY + previous);
                if (firstLevel != previous)
                {
                    Emit(lane, ref pointCount, t0, baseY + firstLevel);
                    previous = firstLevel;
                }

                // Real transitions only: two points per edge (horizontal
                // to the edge, vertical at the edge).
                for (int i = 1; i < words.Length; i++)
                {
                    int level = LevelOf(words[i], lane);
                    if (level != previous)
                    {
                        double x = t0 + i * dt;
                        Emit(lane, ref pointCount, x, baseY + previous);
                        Emit(lane, ref pointCount, x, baseY + level);
                        previous = level;
                    }
                }

                // End anchor so the final level segment is visible even
                // when the stream stops here.
                Emit(lane, ref pointCount, t0 + (words.Length - 1) * dt, baseY + previous);

                _lastLevel[lane] = previous;
                _hasLastLevel[lane] = true;

                if (pointCount > 0)
                {
                    var xs = new double[pointCount];
                    var ys = new double[pointCount];
                    Array.Copy(_scratchX[lane], xs, pointCount);
                    Array.Copy(_scratchY[lane], ys, pointCount);
                    series.Append(xs, ys);
                }
            }

            _position += words.Length;
            _maxTimeSeconds = Math.Max(_maxTimeSeconds, _position / sampleRateHz);
        }

        /// <summary>Raised while/after a time marker is dragged (slot, seconds).</summary>
        public event Action<int, double> TimeMarkerMoved;

        /// <summary>
        /// Add draggable time marker slot 0 (A, amber) or 1 (B, cyan) at the
        /// given seconds; replaces any existing marker in that slot.
        /// </summary>
        public void AddTimeMarker(int slot, double seconds)
        {
            if (slot < 0 || slot > 1) throw new ArgumentOutOfRangeException("slot");
            if (seconds < 0) throw new ArgumentOutOfRangeException("seconds");
            RemoveTimeMarker(slot);
            byte r = slot == 0 ? (byte)0xFF : (byte)0x4D;
            byte g = slot == 0 ? (byte)0xB8 : (byte)0xC3;
            byte b = slot == 0 ? (byte)0x3D : (byte)0xFF;
            var marker = new VerticalLineAnnotation
            {
                X1 = seconds,
                IsEditable = true,
                DragDirections = SciChart.Charting.XyDirection.XDirection,
                Stroke = new System.Windows.Media.SolidColorBrush(
                    System.Windows.Media.Color.FromRgb(r, g, b)),
                StrokeThickness = 1
            };
            marker.DragDelta += delegate { OnTimeMarkerMoved(slot); };
            marker.DragEnded += delegate { OnTimeMarkerMoved(slot); };
            _timeMarkers[slot] = marker;
            Chart.Annotations.Add(marker);
        }

        /// <summary>The marker's current position (seconds); null when absent.</summary>
        public double? TimeMarkerPosition(int slot)
        {
            if (slot < 0 || slot > 1) throw new ArgumentOutOfRangeException("slot");
            if (_timeMarkers[slot] == null) return null;
            try { return Convert.ToDouble(_timeMarkers[slot].X1); }
            catch (Exception) { return null; }
        }

        public void RemoveTimeMarker(int slot)
        {
            if (slot < 0 || slot > 1) throw new ArgumentOutOfRangeException("slot");
            if (_timeMarkers[slot] != null)
            {
                Chart.Annotations.Remove(_timeMarkers[slot]);
                _timeMarkers[slot] = null;
            }
        }

        /// <summary>Remove both time markers.</summary>
        public void RemoveTimeMarkers()
        {
            RemoveTimeMarker(0);
            RemoveTimeMarker(1);
        }

        private void OnTimeMarkerMoved(int slot)
        {
            double? t = TimeMarkerPosition(slot);
            if (t != null)
            {
                var h = TimeMarkerMoved;
                if (h != null) h(slot, t.Value);
            }
        }

        /// <summary>
        /// Replace all inline decoder bands (stage 6.2). Each band renders as
        /// a translucent box with a centered label in the gap above the
        /// lane's trace; null clears them.
        /// </summary>
        public void SetDecoderBands(IList<LaneBand> bands)
        {
            ClearDecoderBands();
            if (bands == null) return;
            foreach (LaneBand band in bands)
            {
                if (band == null) continue;
                if (band.Lane < 0 || band.Lane >= LaneCount) continue;
                double baseY = (LaneCount - 1 - band.Lane) * 2;
                var box = new BoxAnnotation
                {
                    X1 = band.StartSeconds,
                    X2 = band.EndSeconds,
                    Y1 = baseY + 1.1,
                    Y2 = baseY + 1.9,
                    Background = new SolidColorBrush(
                        Color.FromArgb(0x30, band.Color.R, band.Color.G, band.Color.B)),
                    BorderBrush = new SolidColorBrush(
                        Color.FromArgb(0x80, band.Color.R, band.Color.G, band.Color.B)),
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(2)
                };
                var label = new TextAnnotation
                {
                    X1 = (band.StartSeconds + band.EndSeconds) / 2.0,
                    Y1 = baseY + 1.5,
                    Text = band.Label,
                    HorizontalAnchorPoint = HorizontalAnchorPoint.Center,
                    VerticalAnchorPoint = VerticalAnchorPoint.Center,
                    FontSize = 10,
                    Foreground = new SolidColorBrush(
                        Color.FromRgb(band.Color.R, band.Color.G, band.Color.B))
                };
                Chart.Annotations.Add(box);
                Chart.Annotations.Add(label);
                _bandAnnotations.Add(box);
                _bandAnnotations.Add(label);
            }
        }

        /// <summary>Remove all inline decoder bands.</summary>
        public void ClearDecoderBands()
        {
            foreach (AnnotationBase annotation in _bandAnnotations)
            {
                Chart.Annotations.Remove(annotation);
            }
            _bandAnnotations.Clear();
        }

        /// <summary>Detach all lane data (chart goes blank; nothing retained).</summary>
        public void ClearAll()
        {
            for (int i = 0; i < LaneCount; i++)
            {
                _lanes[i].DataSeries = null;
                _hasLastLevel[i] = false;
            }
            _position = 0;
            RemoveTimeMarkers();
            ClearDecoderBands();
        }

        private static int LevelOf(uint word, int lane)
        {
            return (int)((word >> lane) & 1u);
        }

        // ==================================================================
        // Stage 7.0: zoom toolbar support — the X axis zooms (the Y axis is
        // fixed lane geometry); the visible range is clamped to the capture
        // [0 .. captured span]; "fit" hands ranging back to auto.
        // ==================================================================
        /// <summary>Zoom one step in around the viewport centre.</summary>
        public void ZoomIn()
        {
            ApplyXZoom(0.8);
        }

        /// <summary>Zoom one step out around the viewport centre.</summary>
        public void ZoomOut()
        {
            ApplyXZoom(1.25);
        }

        /// <summary>Fit the whole capture again (automatic ranging).</summary>
        public void ZoomExtents()
        {
            ((NumericAxis)Chart.XAxis).AutoRange = AutoRange.Always;
        }

        private void ApplyXZoom(double factor)
        {
            if (_maxTimeSeconds <= 0) return;
            var axis = (NumericAxis)Chart.XAxis;
            double min, max;
            try
            {
                if (axis.VisibleRange == null) return;
                min = Convert.ToDouble(axis.VisibleRange.Min);
                max = Convert.ToDouble(axis.VisibleRange.Max);
            }
            catch (Exception)
            {
                return;
            }
            if (max <= min) return;
            double newMin, newMax;
            ZoomMath.ZoomRange(min, max, factor, out newMin, out newMax);
            if (newMin < 0)
            {
                newMax -= newMin;
                newMin = 0;
            }
            if (newMax > _maxTimeSeconds)
            {
                newMin -= newMax - _maxTimeSeconds;
                newMax = _maxTimeSeconds;
                if (newMin < 0) newMin = 0;
            }
            if (newMax - newMin < 1e-12) return;
            axis.AutoRange = AutoRange.Never;
            axis.VisibleRange = new DoubleRange(newMin, newMax);
        }

        private void Emit(int lane, ref int pointCount, double x, double y)
        {
            if (_scratchX[lane] == null || _scratchX[lane].Length <= pointCount)
            {
                int newSize = _scratchX[lane] == null ? 256 : _scratchX[lane].Length * 2;
                while (newSize <= pointCount) newSize *= 2;
                var newX = new double[newSize];
                var newY = new double[newSize];
                if (_scratchX[lane] != null)
                {
                    Array.Copy(_scratchX[lane], newX, _scratchX[lane].Length);
                    Array.Copy(_scratchY[lane], newY, _scratchY[lane].Length);
                }
                _scratchX[lane] = newX;
                _scratchY[lane] = newY;
            }
            _scratchX[lane][pointCount] = x;
            _scratchY[lane][pointCount] = y;
            pointCount++;
        }
    }
}
