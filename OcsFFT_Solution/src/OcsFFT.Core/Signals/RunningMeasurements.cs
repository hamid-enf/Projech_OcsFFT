// =====================================================================
// ENF OcsFFT — Core / Signals / RunningMeasurements.cs
// ---------------------------------------------------------------------------
// Chunk-continuous running measurements over a live sample stream: V
// min/max/Vpp, mean, RMS, plus frequency (the median pace of the last
// Schmitt up-crossings) and duty (R254-a: the EDGE law — the median of the
// last complete cycles' high-times, measured Schmitt up-crossing to
// down-crossing over the full period; the old "fraction of samples above
// the running mid-level" answered a different question and wobbled with
// the startup-converging reference).
//
// Every accumulator advances per sample in stream order, so the result is
// identical no matter how the stream was chunked (the Signals/ house
// rule — verified by self-test).
//
// Honest-metrology notes (shown to users, not hidden): the mid-level
// reference is (min+max)/2 of everything seen so far, so the first cycle
// of a run contributes a small startup error; frequency accuracy is
// bounded by the crossing jitter of the last 64 crossings (the Schmitt
// level rides the running extremes) and by one sample of the median
// period. Nothing is windowed, smoothed or invented silently.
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
//   * a LAST-64-CROSSINGS ring, read as the MEDIAN interval between
//     them — converges within a few cycles instead of averaging over
//     the whole run. The median (round 6; round 5 read the ring as a
//     density (n-1)/span) because a SHORT capture never fills the ring,
//     so startup contamination is never evicted: the machine's round-5
//     run read 50.99 Hz for a true noisy 50 Hz — a noise spike rode the
//     still-tiny startup band (crossing #1 at sample 3 of a 1 s
//     capture), and density counted 51 crossings over 49 true periods.
//     The median outvotes stowaways (half the intervals must lie at
//     once); genuine periods agree to the sample. Bit-exact Random
//     replication of the failing stream: 50.99 -> 50.01; a 12-seed
//     sweep stays within 0.02 Hz; clean families read exact.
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
        private bool _aboveBand;          // the Schmitt state (R248-3)
        private double _previous;         // the reversal tracker's window
        private double _previous2;
        private bool _hasPrevious;
        private bool _hasTwoPrevious;
        private double _maxReversal;      // the largest up-down wobble — chatter, never an edge
        private readonly long[] _crossings = new long[CrossingRing];
        private int _crossingCount;       // crossings held in the ring (<= 64)
        private int _crossingHead;        // next write position
        // R254-a (the duty EDGE law): the down-crossing ring — the Schmitt
        // law's other half, recorded when the armed state falls below
        // mid - band. Together with the up-ring it yields complete cycles:
        // duty_k = (down_k - up_k) / (up_(k+1) - up_k).
        private readonly long[] _downCrossings = new long[CrossingRing];
        private int _downCount;
        private int _downHead;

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

        /// <summary>R254-a (the duty EDGE law): the median high-time
        /// fraction over the LAST COMPLETE CYCLES in the crossing rings —
        /// per cycle, duty = (Schmitt down-crossing - up-crossing) /
        /// (next up-crossing - up-crossing), exactly what a scope's duty
        /// measurement is: edge to edge, immune to where the reference
        /// level sits, converging within a few cycles and stabilized by
        /// the same median outvoting as the frequency law. The OLD law
        /// (fraction of samples at/above the running mid-level) answered a
        /// different question: its reference converges FROM THE START of
        /// the run (early samples are misclassified forever), it has no
        /// hysteresis, and on a square whose period divides the sample
        /// rate unevenly it quantizes in phase-dependent steps (ENF's
        /// board round read 32%/36% "jumping every reading" on a signal
        /// he knew was 50%). A flat stream (no Vpp) reports 1.0 — always
        /// at the level; a stream with no COMPLETE cycle yet reports 0
        /// (nothing measured, honestly).</summary>
        public double Duty
        {
            get
            {
                if (_count == 0) return 0.0;
                if (_max == _min) return 1.0;   // flat: the level IS the high
                if (_crossingCount < 2 || _downCount < 1) return 0.0;   // no complete cycle yet

                // Walk both rings oldest -> newest (they are in stream
                // order by construction) and pair each up-crossing with
                // the first down-crossing after it; a cycle is complete
                // when that down precedes the NEXT up.
                int ups = _crossingCount;
                int oldestUp = (_crossingHead - _crossingCount + CrossingRing) % CrossingRing;
                int oldestDown = (_downHead - _downCount + CrossingRing) % CrossingRing;
                double[] duties = new double[ups - 1 < _downCount ? ups - 1 : _downCount];
                int found = 0;
                int downCursor = 0;   // index into the walked downs (0 = oldest)
                for (int k = 0; k + 1 < ups; k++)
                {
                    long up = _crossings[(oldestUp + k) % CrossingRing];
                    long nextUp = _crossings[(oldestUp + k + 1) % CrossingRing];
                    // advance the cursor to the first down AFTER this up
                    while (downCursor < _downCount
                        && _downCrossings[(oldestDown + downCursor) % CrossingRing] <= up)
                    {
                        downCursor++;
                    }
                    if (downCursor >= _downCount) break;
                    long down = _downCrossings[(oldestDown + downCursor) % CrossingRing];
                    if (down < nextUp && nextUp > up)
                    {
                        duties[found++] = (double)(down - up) / (nextUp - up);
                    }
                }
                if (found == 0) return 0.0;
                // the median over the complete cycles (reuse the tail
                // array; sort the filled prefix only)
                Array.Sort(duties, 0, found);
                return found % 2 == 1
                    ? duties[found / 2]
                    : 0.5 * (duties[found / 2 - 1] + duties[found / 2]);
            }
        }

        /// <summary>Return to the initial state (nothing measured).</summary>
        public void Reset()
        {
            _count = 0;
            _min = 0;
            _max = 0;
            _sum = 0;
            _sumSquares = 0;
            _aboveBand = false;
            _previous = 0;
            _previous2 = 0;
            _hasPrevious = false;
            _hasTwoPrevious = false;
            _maxReversal = 0;
            _crossingCount = 0;
            _crossingHead = 0;
            _downCount = 0;
            _downHead = 0;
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
        /// Measured frequency in Hz: the MEDIAN interval between the LAST
        /// 64 up-crossings (the Schmitt law below), so the reading
        /// converges within a few cycles and stays honest on SHORT
        /// captures too — a density estimate ((crossings-1)/span) is
        /// dragged by every single crossing, and the machine's round-5
        /// run read 50.99 Hz for a true noisy 50 Hz because one noise
        /// spike rode the still-tiny startup band (crossing #1 at sample
        /// 3) and a 1 s capture never fills the ring to evict it. The
        /// median needs HALF the intervals to agree before it moves:
        /// stowaways are outvoted, genuine periods agree to the sample.
        /// Returns 0 until two crossings exist. See the file header for
        /// the full metrology notes.
        /// </summary>
        public double FrequencyHz(double sampleRateHz)
        {
            if (sampleRateHz <= 0) throw new ArgumentOutOfRangeException("sampleRateHz");
            if (_crossingCount < 2) return 0.0;

            // The intervals between consecutive crossings in the ring,
            // oldest to newest. Each is >= 1 (crossing indices strictly
            // increase), so the median can never divide by zero.
            int intervals = _crossingCount - 1;
            long[] spans = new long[intervals];
            int oldest = (_crossingHead - _crossingCount + CrossingRing) % CrossingRing;
            for (int k = 0; k < intervals; k++)
            {
                long before = _crossings[(oldest + k) % CrossingRing];
                long after = _crossings[(oldest + k + 1) % CrossingRing];
                spans[k] = after - before;
            }
            Array.Sort(spans);
            double median = intervals % 2 == 1
                ? (double)spans[intervals / 2]
                : 0.5 * (spans[intervals / 2 - 1] + spans[intervals / 2]);
            return sampleRateHz / median;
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
                    _downCrossings[_downHead] = _count - 1;   // R254-a: the duty law's other half
                    _downHead = (_downHead + 1) % CrossingRing;
                    if (_downCount < CrossingRing) _downCount++;
                }
            }
        }
    }
}
