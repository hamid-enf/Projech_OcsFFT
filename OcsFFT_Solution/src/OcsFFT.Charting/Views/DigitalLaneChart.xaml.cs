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
using System.Windows.Controls;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals.Axes;
using SciChart.Charting.Visuals.RenderableSeries;
using SciChart.Data.Model;

namespace Enf.OcsFFT.Charting.Views
{
    public partial class DigitalLaneChart : UserControl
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
        }

        private static int LevelOf(uint word, int lane)
        {
            return (int)((word >> lane) & 1u);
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
