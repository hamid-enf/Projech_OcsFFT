// =====================================================================
// ENF OcsFFT — Charting / Views / SimpleLineChart.xaml.cs
// ---------------------------------------------------------------------------
// Reusable chart façade. Consumers (Signal Lab, scope views) never touch
// SciChart: they call SetLineData / BeginStream / AppendStream / ClearAll.
// This keeps the single-SciChart-boundary rule intact and pins the whole
// SDK surface to the verified API set.
//
// Display decimation: when a static view gets more samples than
// maxPoints, an evenly-spaced stride subset is drawn (standard rendering
// practice — the DATA is never modified, only the drawn subset).
// =====================================================================

using System;
using System.Windows.Controls;
using SciChart.Charting.Model.DataSeries;
using SciChart.Charting.Visuals.Axes;
using SciChart.Charting.Visuals.RenderableSeries;

namespace Enf.OcsFFT.Charting.Views
{
    public partial class SimpleLineChart : UserControl
    {
        private readonly FastLineRenderableSeries[] _lines;
        private readonly long[] _streamPosition;
        private bool _streaming;

        public const int LineCount = 4;

        public SimpleLineChart()
        {
            InitializeComponent();
            _lines = new[] { Line0, Line1, Line2, Line3 };
            _streamPosition = new long[LineCount];
        }

        // ------------------------------------------------------------------
        // Static mode
        // ------------------------------------------------------------------
        /// <summary>
        /// Replace the data of one line (static view). Samples are spaced at
        /// 1 / sampleRateHz seconds; decimated to maxPoints for drawing.
        /// </summary>
        public void SetLineData(int line, double[] samples, double sampleRateHz, int maxPoints)
        {
            CheckLine(line);
            if (samples == null) throw new ArgumentNullException("samples");
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");

            int stride = Math.Max(1, (int)Math.Ceiling((double)samples.Length / Math.Max(1, maxPoints)));
            int drawn = (samples.Length + stride - 1) / stride;

            var series = new XyDataSeries<double, double>();
            double[] x = new double[drawn];
            double[] y = new double[drawn];
            for (int i = 0; i < drawn; i++)
            {
                int index = i * stride;
                x[i] = index / sampleRateHz;
                y[i] = samples[index];
            }
            series.Append(x, y);
            _lines[line].DataSeries = series;
        }

        // ------------------------------------------------------------------
        // Stream mode
        // ------------------------------------------------------------------
        /// <summary>
        /// Switch to streaming: every line's series becomes a FIFO buffer of
        /// the given capacity. Call before AppendStream.
        /// </summary>
        public void BeginStream(int fifoCapacity)
        {
            if (fifoCapacity < 100) fifoCapacity = 100;
            for (int i = 0; i < LineCount; i++)
            {
                _streamPosition[i] = 0;
                var series = new XyDataSeries<double, double>
                {
                    FifoCapacity = fifoCapacity
                };
                _lines[i].DataSeries = series;
            }
            _streaming = true;
        }

        /// <summary>Append streaming samples to one line (time axis = absolute sample time).</summary>
        public void AppendStream(int line, double[] samples, double sampleRateHz)
        {
            CheckLine(line);
            if (samples == null || samples.Length == 0) return;
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");

            var series = _lines[line].DataSeries as XyDataSeries<double, double>;
            if (series == null)
            {
                BeginStream(100000);
                series = (XyDataSeries<double, double>)_lines[line].DataSeries;
            }

            double t0 = _streamPosition[line] / sampleRateHz;
            double dt = 1.0 / sampleRateHz;
            double[] x = new double[samples.Length];
            for (int i = 0; i < samples.Length; i++)
            {
                x[i] = t0 + i * dt;
            }
            series.Append(x, samples);
            _streamPosition[line] += samples.Length;
        }

        /// <summary>Leave stream mode (lines keep their last data until replaced/cleared).</summary>
        public void EndStream()
        {
            _streaming = false;
        }

        /// <summary>True while in stream mode.</summary>
        public bool IsStreaming
        {
            get { return _streaming; }
        }

        /// <summary>Detach all data (chart goes blank; nothing is retained).</summary>
        public void ClearAll()
        {
            for (int i = 0; i < LineCount; i++)
            {
                _lines[i].DataSeries = null;
                _streamPosition[i] = 0;
            }
            _streaming = false;
        }

        /// <summary>
        /// Toggle axis auto-ranging (off = manual/zoomed). Named
        /// "AutoRangeEnabled" — a member named AutoRange would shadow the
        /// SciChart AutoRange enum inside this class (CS0154 trap).
        /// </summary>
        public bool AutoRangeEnabled
        {
            get { return _autoRangeEnabled; }
            set
            {
                _autoRangeEnabled = value;
                AutoRange mode = value ? AutoRange.Always : AutoRange.Never;
                ((NumericAxis)Chart.XAxis).AutoRange = mode;
                ((NumericAxis)Chart.YAxis).AutoRange = mode;
            }
        }

        private bool _autoRangeEnabled = true;

        private void CheckLine(int line)
        {
            if (line < 0 || line >= LineCount)
            {
                throw new ArgumentOutOfRangeException("line", "Line index must be 0.." + (LineCount - 1) + ".");
            }
        }
    }
}
