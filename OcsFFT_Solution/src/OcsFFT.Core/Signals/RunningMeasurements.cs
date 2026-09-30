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
//
// R248-3 (the live ENF round): the FREQUENCY law is the bench's proven
// estimator, in running form. The live 50 Hz board tone measured
// "160 Hz drifting down" with the old bare mid-level crossing count:
// at 1 MS/s a 50 Hz tone's per-sample slew is ~0.3 mV while its noise
// is tens of mV, so a signal hugging the (still-converging) mid-level
// minted spurious crossings that the since-start average then diluted
// for minutes. The new law, per sample (chunk-invariance untouched):
//   * SCHMITT HYSTERESIS — a crossing fires only when the signal exits
//     mid + band, and re-arms only below mid - band;
//   * a CHATTER-PROOF band floor: band = max(5% of the running Vpp,
//     2 x the largest REVERSAL seen so far). A reversal is the smaller
//     of an in-step and an out-step (an up-then-down wobble) — noise
//     chatter, never a square edge (an edge's neighbours are quiet).
//     With the floor, no wobble can bridge the hysteresis gap;
//   * a LAST-64-CROSSINGS ring — the reported rate is the pace of the
//     most recent crossings, so it converges within a few cycles
//     instead of averaging over the whole run (startup contamination
//     evicts itself).
// A flat stream (no Vpp) never crosses. Everything else (Vpp, mean,
// RMS, duty) keeps its exact since-Reset semantics.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    public sealed class RunningMeasurements
    {
        private const int CrossingRing = 64;

        private long _count;
        private double _min;
        private double _max;
        private double _sum;
        private double _sumSquares;
        private long _aboveMidCount;
        private bool _aboveBand;          // the Schmitt state (R248-3)
        private double _previous;         // the reversal tracker's window
        private double _previous2;
        private bool _hasPrevious;
        private bool _hasTwoPrevious;
        private double _maxReversal;      // the largest up-down wobble — chatter, never an edge
        private readonly long[] _crossings = new long[CrossingRing];
        private int _crossingCount;       // crossings held in the ring (<= 64)
        private int _crossingHead;        // next write position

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
            _aboveMidCount = 0;
            _aboveBand = false;
            _previous = 0;
            _previous2 = 0;
            _hasPrevious = false;
            _hasTwoPrevious = false;
            _maxReversal = 0;
            _crossingCount = 0;
            _crossingHead = 0;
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
        /// Measured frequency in Hz: the pace of the LAST 64 up-crossings
        /// (the Schmitt law below) — (crossings - 1) / (sample span) — so
        /// the reading converges within a few cycles and startup
        /// contamination evicts itself. Returns 0 until two crossings
        /// exist. See the file header for the full metrology notes.
        /// </summary>
        public double FrequencyHz(double sampleRateHz)
        {
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (_crossingCount < 2) return 0.0;
            long newest = _crossings[(_crossingHead - 1 + CrossingRing) % CrossingRing];
            long oldest = _crossings[(_crossingHead - _crossingCount + CrossingRing) % CrossingRing];
            if (newest <= oldest) return 0.0;
            return (_crossingCount - 1) * sampleRateHz / (double)(newest - oldest);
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

            // R248-3: the reversal tracker — the smaller of the in-step and
            // the out-step around the previous sample. A noise wobble is
            // two sizeable steps back to back; a square edge is one big
            // step between quiet ones. The running max of the reversal is
            // the chatter amplitude, edge-immune.
            if (_hasPrevious)
            {
                if (_hasTwoPrevious)
                {
                    double stepIn = Math.Abs(sample - _previous);
                    double stepOut = Math.Abs(_previous - _previous2);
                    double reversal = stepIn < stepOut ? stepIn : stepOut;
                    if (reversal > _maxReversal) _maxReversal = reversal;
                }
                _previous2 = _previous;
                _hasTwoPrevious = true;
            }
            _previous = sample;
            _hasPrevious = true;

            // R248-3: the Schmitt law. The band is 5% of the running Vpp
            // with the chatter floor 2 x the largest reversal — no wobble
            // can bridge the hysteresis gap, so a counted crossing is a
            // real excursion. Flat streams (no Vpp) never cross.
            if (_max > _min)
            {
                double band = 0.05 * (_max - _min);
                if (2.0 * _maxReversal > band) band = 2.0 * _maxReversal;
                if (!_aboveBand && sample >= mid + band)
                {
                    _aboveBand = true;
                    _crossings[_crossingHead] = _count - 1;   // this sample's stream index
                    _crossingHead = (_crossingHead + 1) % CrossingRing;
                    if (_crossingCount < CrossingRing) _crossingCount++;
                }
                else if (_aboveBand && sample < mid - band)
                {
                    _aboveBand = false;
                }
            }
        }
    }
}
