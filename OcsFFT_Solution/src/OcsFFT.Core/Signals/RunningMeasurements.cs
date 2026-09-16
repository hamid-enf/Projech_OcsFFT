// =====================================================================
// ENF OcsFFT — Core / Signals / RunningMeasurements.cs
// ---------------------------------------------------------------------------
// Chunk-continuous running measurements over a live sample stream: V
// min/max/Vpp, mean, RMS, plus frequency (up-crossings of the running
// mid-level) and duty (fraction of samples at/above the mid-level).
//
// Every accumulator advances per sample in stream order, so the result is
// identical no matter how the stream was chunked (the Signals/ house
// rule — verified by self-test).
//
// Honest-metrology notes (shown to users, not hidden): the mid-level
// reference is (min+max)/2 of everything seen so far, so the first cycle
// of a run contributes a small startup error; frequency accuracy is
// bounded by one cycle over the whole run and by the sample rate.
// Nothing is windowed, smoothed or invented silently.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class RunningMeasurements
    {
        private long _count;
        private double _min;
        private double _max;
        private double _sum;
        private double _sumSquares;
        private long _upCrossings;
        private long _aboveMidCount;
        private double _previous;
        private bool _hasPrevious;

        /// <summary>Samples measured since the last Reset.</summary>
        public long Count
        {
            get { return _count; }
        }

        /// <summary>Minimum sample so far (0 before the first sample).</summary>
        public double Min
        {
            get { return _count == 0 ? 0.0 : _min; }
        }

        /// <summary>Maximum sample so far (0 before the first sample).</summary>
        public double Max
        {
            get { return _count == 0 ? 0.0 : _max; }
        }

        /// <summary>Peak-to-peak amplitude (0 before the first sample).</summary>
        public double Vpp
        {
            get { return _count == 0 ? 0.0 : _max - _min; }
        }

        /// <summary>Arithmetic mean of all samples (0 before the first sample).</summary>
        public double Mean
        {
            get { return _count == 0 ? 0.0 : _sum / _count; }
        }

        /// <summary>Population RMS of all samples (0 before the first sample).</summary>
        public double Rms
        {
            get { return _count == 0 ? 0.0 : Math.Sqrt(_sumSquares / _count); }
        }

        /// <summary>Fraction of samples at/above the running mid-level (0..1).</summary>
        public double Duty
        {
            get { return _count == 0 ? 0.0 : (double)_aboveMidCount / _count; }
        }

        /// <summary>Return to the initial state (nothing measured).</summary>
        public void Reset()
        {
            _count = 0;
            _min = 0;
            _max = 0;
            _sum = 0;
            _sumSquares = 0;
            _upCrossings = 0;
            _aboveMidCount = 0;
            _previous = 0;
            _hasPrevious = false;
        }

        /// <summary>Measure a chunk of the stream (in stream order).</summary>
        public void Add(double[] samples)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            for (int i = 0; i < samples.Length; i++)
            {
                AddSample(samples[i]);
            }
        }

        /// <summary>
        /// Measured frequency in Hz: upward crossings of the running
        /// mid-level per second of measured stream. Returns 0 until at
        /// least two samples exist.
        /// </summary>
        public double FrequencyHz(double sampleRateHz)
        {
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (_count < 2) return 0.0;
            return _upCrossings * sampleRateHz / _count;
        }

        private void AddSample(double sample)
        {
            if (_count == 0)
            {
                _min = sample;
                _max = sample;
            }
            else
            {
                if (sample < _min) _min = sample;
                if (sample > _max) _max = sample;
            }

            _sum += sample;
            _sumSquares += sample * sample;
            _count++;

            // Reference level = mid of everything seen so far (a pure
            // function of the sample sequence, so chunking cannot change
            // any decision below).
            double mid = 0.5 * (_min + _max);
            if (sample >= mid)
            {
                _aboveMidCount++;
            }

            if (_hasPrevious)
            {
                if (_previous < mid && sample >= mid)
                {
                    _upCrossings++;
                }
            }

            _previous = sample;
            _hasPrevious = true;
        }
    }
}
