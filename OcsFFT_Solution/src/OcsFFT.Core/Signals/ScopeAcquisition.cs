// =====================================================================
// ENF OcsFFT — Core / Signals / ScopeAcquisition.cs
// ---------------------------------------------------------------------------
// R232 — THE ACQUISITION MODES + THE DEEP RING (ENF: «بریم سراغ بخش اصلی
// کارمون، اسیلوسکوپ... ابتدا یک تحقیق جامع... چه اپشنی بدرد بخور هست
// و ما نداریمش و بذارش توی کار... یک دیباگ اساسی از همه ابعاد...
// حداکثر پرفورمنس»).
//
// THE RESEARCHED CANON (the Tek TDS/MDO acquisition primer, the Keysight
// guide, Hantek DSO2000) — the modes every real scope carries:
//   SAMPLE      — one sample per interval (the default; what we had).
//   PEAK DETECT — the highest and lowest of each consecutive PAIR of
//                 intervals: 2 points per pair (the point rate is
//                 preserved), and a glitch narrower than the interval can
//                 never hide again.
//   HI-RES      — the average of each consecutive pair: 1 point per
//                 pair (the rate halves, the vertical resolution gains;
//                 the boxcar rolls off like a one-pole filter).
//   AVERAGE     — the running mean over N acquisitions (2..512): the
//                 repetitive signal reinforces, uncorrelated noise
//                 cancels — sigma falls exactly 1/sqrt(N).
//   (+ ENVELOPE — min/max over acquisitions; deferred to the next
//    round with the channel coupling/invert/BW-limit gaps.)
//
// THE AUDIT FIX: DeepRing — the 1M-point deep buffer was a List doing
// RemoveRange(0, ...) every tick once full (up to 8 MB of memmove per
// tick; block eviction only amortizes by the block factor). The ring
// appends in O(1) (one or two seam copies of the CHUNK), never shifts,
// and pins one 8 MB array. Twin: tools/mirrors/mirror_r232.py (14/14).
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>The researched acquisition-mode canon.</summary>
    public enum AcquireMode
    {
        Sample = 0,
        PeakDetect = 1,
        HighRes = 2,
        Average = 3,
        Envelope = 4
    }

    public static class ScopeAcquisition
    {
        // Acquisition-aligned envelope combines independent captures:
        // a single finite member can contribute its observed extremum.
        private static void PairMinMax(double a, double b, out double min, out double max)
        {
            bool aFinite = !double.IsNaN(a) && !double.IsInfinity(a);
            bool bFinite = !double.IsNaN(b) && !double.IsInfinity(b);
            if (aFinite && bFinite)
            {
                if (a < b) { min = a; max = b; } else { min = b; max = a; }
            }
            else if (aFinite) { min = a; max = a; }
            else if (bFinite) { min = b; max = b; }
            else { min = double.NaN; max = double.NaN; }
        }

        // Peak-detect occupies both input slots. If either is unknown,
        // duplicating the known neighbour would erase the gap downstream.
        private static void PeakPair(double a, double b, out double min, out double max)
        {
            if (double.IsNaN(a) || double.IsInfinity(a) || double.IsNaN(b) || double.IsInfinity(b))
            {
                min = max = double.NaN;
                return;
            }
            PairMinMax(a, b, out min, out max);
        }

        // Preserve subnormal precision in the usual case; halve the terms
        // first only when their sum could overflow.
        private static double PairMean(double a, double b)
        {
            if (Math.Abs(a) <= double.MaxValue * 0.5 && Math.Abs(b) <= double.MaxValue * 0.5)
                return (a + b) * 0.5;
            return a * 0.5 + b * 0.5;
        }

        private static double BlendFinite(double previous, double value, double alpha)
        {
            double delta = value - previous;
            // Opposite large finite values can overflow the difference even
            // when the convex weighted mean is representable.
            return double.IsInfinity(delta)
                ? (1.0 - alpha) * previous + alpha * value
                : previous + alpha * delta;
        }

        /// <summary>Peak detect emits min and max per consecutive pair,
        /// at the full point rate. An odd capture tail is dropped; use
        /// StreamPairs for rolling data. A pair containing a missing input
        /// emits two NaNs so the gap remains visible downstream.</summary>
        public static double[] PeakDetect(double[] chunk)
        {
            if (chunk == null) throw new ArgumentNullException("chunk");
            // R233 (the run's finding): the pairs are COMPLETE PAIRS ONLY —
            // length/2, not (length-1)/2 (which silently dropped the last
            // VALID pair of an even chunk). The mirror is the law: 400 in
            // = 200 pairs = 400 out; an odd tail sample drops alone.
            int pairs = chunk.Length / 2;
            var result = new double[2 * pairs];
            for (int p = 0; p < pairs; p++)
            {
                double a = chunk[2 * p], b = chunk[2 * p + 1];
                // A hole in either input slot remains visible to downstream consumers.
                double pairMin, pairMax;
                PeakPair(a, b, out pairMin, out pairMax);
                result[2 * p] = pairMin;
                result[2 * p + 1] = pairMax;
            }
            return result;
        }

        /// <summary>Hi-Res: the average of each consecutive pair — 1
        /// point per pair (the interval rate halves, the vertical
        /// resolution gains; the boxcar rolls off like a one-pole
        /// filter at the halved rate). An odd trailing sample drops.</summary>
        public static double[] HighRes(double[] chunk)
        {
            if (chunk == null) throw new ArgumentNullException("chunk");
            // R233: complete pairs only — chunk.Length / 2 (see PeakDetect)
            int pairs = chunk.Length / 2;
            var result = new double[pairs];
            for (int p = 0; p < pairs; p++)
            {
                result[p] = PairMean(chunk[2 * p], chunk[2 * p + 1]);
            }
            return result;
        }

        /// <summary>Pair-based acquisition for a continuous rolling stream.
        /// The odd tail belongs to the next chunk, not to a new capture.
        /// A mode change or explicit discontinuity discards that tail.</summary>
        public sealed class StreamPairs
        {
            private bool _hasCarry;
            private double _carry;
            private AcquireMode _mode;
            private bool _hasMode;

            public double[] Process(double[] chunk, AcquireMode mode)
            {
                if (chunk == null) throw new ArgumentNullException("chunk");
                if (!_hasMode || _mode != mode)
                {
                    _hasCarry = false;
                    _mode = mode;
                    _hasMode = true;
                }
                if (mode != AcquireMode.PeakDetect && mode != AcquireMode.HighRes) return chunk;
                if (chunk.Length == 0) return chunk;
                int extra = _hasCarry ? 1 : 0;
                int pairs = (chunk.Length + extra) / 2;
                var output = new double[mode == AcquireMode.HighRes ? pairs : 2 * pairs];
                for (int p = 0; p < pairs; p++)
                {
                    double a = p == 0 && extra != 0 ? _carry : chunk[2 * p - extra];
                    double b = chunk[2 * p + 1 - extra];
                    if (mode == AcquireMode.HighRes) output[p] = PairMean(a, b);
                    else
                    {
                        double low, high;
                        PeakPair(a, b, out low, out high);
                        output[2 * p] = low;
                        output[2 * p + 1] = high;
                    }
                }
                int consumed = 2 * pairs - extra;
                _hasCarry = chunk.Length - consumed == 1;
                if (_hasCarry) _carry = chunk[chunk.Length - 1];
                return output;
            }

            public void Reset()
            {
                _hasCarry = false;
                _carry = 0;
                _hasMode = false;
            }
        }

        /// <summary>R235 (the researched canon): ENVELOPE — the minimum
        /// and maximum of each consecutive-sample pair across the last N
        /// acquisitions (the canon: "Envelope uses peak detect over
        /// multiple acquisitions"). Each Process call is one acquisition;
        /// the holders reset after N, so a cycle is exactly N
        /// acquisitions deep. The output is the peak-detect DRAW law:
        /// two points per pair (the envelope min, then the envelope max)
        /// — 400 in, 200 pairs, 400 out — the interval rate is PRESERVED
        /// (R282as's law: two extrema per pair ride the full rate; only
        /// HighRes halves). A chunk-length change restarts the cycle (the
        /// honest reset, the Averager's law).</summary>
        public sealed class Envelope
        {
            private readonly int _n;
            private double[] _min;
            private double[] _max;
            private double[] _out;
            private int _count;

            public Envelope(int n)
            {
                if (n < 2 || n > 512) throw new ArgumentOutOfRangeException("n", "Envelope depth must be 2..512 (got " + n + ").");
                _n = n;
            }

            /// <summary>The acquisitions held in the current cycle.</summary>
            public int Count { get { return _count; } }

            public double[] Process(double[] chunk)
            {
                if (chunk == null || chunk.Length == 0) return chunk;
                int pairs = chunk.Length / 2;
                if (_min == null || _min.Length != pairs)
                {
                    _min = new double[pairs];
                    _max = new double[pairs];
                    _out = new double[2 * pairs];
                    _count = 0;   // a length change is a new experiment
                }

                if (_count == 0 || _count >= _n)
                {
                    for (int k = 0; k < pairs; k++)
                    {
                        // R63 (S3-06): the seed rides the pair law — a
                        // non-finite sample never enters the state.
                        PairMinMax(chunk[2 * k], chunk[2 * k + 1], out _min[k], out _max[k]);
                    }
                    _count = 1;
                }
                else
                {
                    for (int k = 0; k < pairs; k++)
                    {
                        // R63 (S3-06): the R19 doctrine, verbatim — a
                        // non-finite INPUT is skipped (the state keeps its
                        // last finite value; the old comparison update
                        // kept a poisoned max for up to N acquisitions);
                        // a non-finite STATE (an all-NaN seeded pair) is
                        // re-seeded from the next finite pair.
                        double pairMin, pairMax;
                        PairMinMax(chunk[2 * k], chunk[2 * k + 1], out pairMin, out pairMax);
                        if (double.IsNaN(pairMin)) continue;   // nothing observed — never happened
                        if (double.IsNaN(_min[k]) || double.IsNaN(_max[k]))
                        {
                            _min[k] = pairMin;
                            _max[k] = pairMax;
                        }
                        else
                        {
                            if (pairMin < _min[k]) _min[k] = pairMin;
                            if (pairMax > _max[k]) _max[k] = pairMax;
                        }
                    }
                    _count++;
                }

                for (int k = 0; k < pairs; k++)
                {
                    _out[2 * k] = _min[k];
                    _out[2 * k + 1] = _max[k];
                }
                return _out;
            }

            public void Reset()
            {
                _count = 0;
            }
        }

        /// <summary>The streaming AVERAGE: an exponential mean with
        /// alpha = 2/(N+1) — whose steady-state noise variance is
        /// EXACTLY 1/N (the boxcar's sigma/sqrt(N) without the N-record
        /// memory). Process returns the ACCUMULATOR itself: every hot
        /// path consumer only reads it within the same tick. A length
        /// change resets the accumulator honestly (a new acquisition
        /// geometry is a new experiment).</summary>
        public sealed class Averager
        {
            private double[] _accumulator;
            private int _count;
            private readonly int _n;

            /// <param name="acquisitions">N: the equivalent boxcar depth
            /// (2..512 — the canon's range).</param>
            public Averager(int acquisitions)
            {
                _n = Math.Max(2, Math.Min(512, acquisitions));
            }

            /// <summary>The chunks processed since the last reset.</summary>
            public int Count { get { return _count; } }

            public double[] Process(double[] chunk)
            {
                if (chunk == null) throw new ArgumentNullException("chunk");
                // S10-01: an empty chunk is a no-op — the accumulator and
                // the count survive (the Envelope's own convention a few
                // classes below). Without the guard, a zero-length
                // decimated slice (D above the slice floor, the low rates)
                // would resize the accumulator to zero and RESET the
                // stream average's state on every empty slice.
                if (chunk.Length == 0) return chunk;
                if (_accumulator == null || _accumulator.Length != chunk.Length)
                {
                    _accumulator = new double[chunk.Length];
                    Array.Copy(chunk, _accumulator, chunk.Length);
                    _count = 1;
                    return _accumulator;
                }
                double alpha = 2.0 / (_n + 1);
                for (int i = 0; i < chunk.Length; i++)
                {
                    // R19/V2 S3-03: the EMA must SURVIVE a non-finite
                    // sample. NaN + alpha*(x - NaN) = NaN — one poisoned
                    // point (a math channel's log(0), an external
                    // source's glitch) used to keep that index NaN forever
                    // (only Reset or a length change cured it). A
                    // non-finite INPUT is skipped (the accumulator keeps
                    // its last finite state); a non-finite ACCUMULATOR
                    // (seeded by a poisoned first chunk) is re-seeded from
                    // the next finite sample.
                    double x = chunk[i];
                    if (double.IsNaN(x) || double.IsInfinity(x)) continue;
                    double acc = _accumulator[i];
                    if (double.IsNaN(acc) || double.IsInfinity(acc))
                    {
                        _accumulator[i] = x;
                        continue;
                    }
                    _accumulator[i] = BlendFinite(acc, x, alpha);
                }
                _count++;
                return _accumulator;
            }

            public void Reset()
            {
                _accumulator = null;
                _count = 0;
            }
        }

        /// <summary>R26/V2 S6-02: the STREAMING average — the time-domain
        /// law for a continuous (rolling) run. The acquisition-aligned
        /// Averager above averages sample i of each ACQUISITION against
        /// sample i of the previous one — meaningful only when every
        /// acquisition starts at the same trigger; a rolling stream has
        /// no alignment (4096-sample slices of a 1 kHz sine at 1 MS/s
        /// shift 96 samples per slice = 0.096 cycle, and the
        /// index-aligned EMA attenuated the amplitude to ~20% — the
        /// audit's sinc-like factor, measured). THIS engine is the same
        /// exponential mean (alpha = 2/(N+1), the noise variance exactly
        /// 1/N) applied SAMPLE-TO-SAMPLE across the whole stream — a
        /// causal low-pass whose corner sits at fs*alpha/(2*pi): the
        /// "average N" promise, honestly kept in time. Non-finite inputs
        /// remain gaps and retire the filter state; the next finite sample
        /// seeds a new epoch rather than blending across missing data. Process returns a REUSED buffer
        /// — read-only consumers within the same tick.</summary>
        public sealed class StreamAverager
        {
            private readonly double _alpha;
            private double _y;
            private bool _has;
            private double[] _out;

            public StreamAverager(int n)
            {
                if (n < 2 || n > 512) throw new ArgumentOutOfRangeException("n",
                    "Average depth must be 2..512 (got " + n + ").");
                _alpha = 2.0 / (n + 1);
            }

            public double[] Process(double[] chunk)
            {
                if (chunk == null) throw new ArgumentNullException("chunk");
                if (chunk.Length == 0) return chunk;
                if (_out == null || _out.Length != chunk.Length) _out = new double[chunk.Length];
                for (int i = 0; i < chunk.Length; i++)
                {
                    double x = chunk[i];
                    if (double.IsNaN(x) || double.IsInfinity(x))
                    {
                        // Preserve the missing slot and do not let the
                        // pre-gap state contaminate the next epoch.
                        _out[i] = double.NaN;
                        _y = 0;
                        _has = false;
                        continue;
                    }
                    if (!_has || double.IsNaN(_y) || double.IsInfinity(_y))
                    {
                        _y = x;
                        _has = true;
                    }
                    else
                    {
                        _y = BlendFinite(_y, x, _alpha);
                    }
                    _out[i] = _y;
                }
                return _out;
            }

            public void Reset()
            {
                _y = 0;
                _has = false;
            }
        }

        /// <summary>R26/V2 S6-02: the STREAMING envelope — the time-domain
        /// law. The acquisition-aligned Envelope above holds the min/max
        /// of each sample pair across the last N ACQUISITIONS (a glitch
        /// stayed on screen for N trigger-aligned acquisitions); on an
        /// unaligned stream that degenerated into the full +/-A band —
        /// not a waveform. THIS engine slides a window of the last N
        /// SAMPLES over the stream (the monotonic wedge: O(1) amortized
        /// per sample) and emits, for each consecutive pair, the
        /// window's (min, max) — two points per pair, the count
        /// preserved (the R282as full-rate law). A glitch stays visible
        /// for N samples; a clean sine's envelope hugs its own waveform.
        /// An odd tail sample CARRIES to the next chunk (the decimator's
        /// own continuity law — never dropped, never doubled). Non-finite
        /// samples cannot define an envelope: their pair is marked NaN
        /// and the window restarts, so it never spans an unknown slot.</summary>
        public sealed class StreamEnvelope
        {
            private readonly int _n;
            private readonly long[] _minIdx;
            private readonly double[] _minVal;
            private readonly long[] _maxIdx;
            private readonly double[] _maxVal;
            private int _minHead, _minCount;
            private int _maxHead, _maxCount;
            private long _pushed;            // the absolute finite-sample counter
            private bool _carryHas;          // the odd tail's one-sample carry
            private double _carryX;
            private double[] _out;

            public StreamEnvelope(int n)
            {
                if (n < 2 || n > 512) throw new ArgumentOutOfRangeException("n",
                    "Envelope depth must be 2..512 (got " + n + ").");
                _n = n;
                int cap = n + 2;             // the wedge never holds more than n+1
                _minIdx = new long[cap]; _minVal = new double[cap];
                _maxIdx = new long[cap]; _maxVal = new double[cap];
            }

            public double[] Process(double[] chunk)
            {
                if (chunk == null) throw new ArgumentNullException("chunk");
                // R125 (A-01): an empty chunk is a no-op — the S10-01 law
                // its two sibling modes already carry. Without it a
                // pending odd carry made `consumed` -1 and the tail read
                // chunk[-1]. The carry must SURVIVE the empty call.
                if (chunk.Length == 0) return chunk;
                int extra = _carryHas ? 1 : 0;
                int pairs = (extra + chunk.Length) / 2;
                if (_out == null || _out.Length != 2 * pairs) _out = new double[2 * pairs];
                for (int k = 0; k < pairs; k++)
                {
                    double a = (k == 0 && _carryHas) ? _carryX : chunk[2 * k - extra];
                    double b = chunk[2 * k + 1 - extra];
                    if (double.IsNaN(a) || double.IsInfinity(a)
                        || double.IsNaN(b) || double.IsInfinity(b))
                    {
                        // A two-value envelope cannot represent a hole and
                        // its finite neighbour separately. Blank the pair
                        // rather than painting a false continuous band.
                        _out[2 * k] = _out[2 * k + 1] = double.NaN;
                        Reset();
                        continue;
                    }
                    Push(a);
                    Push(b);
                    long expire = _pushed - _n;   // indices below this left the window
                    while (_minCount > 0 && _minIdx[_minHead] < expire)
                    {
                        _minHead = (_minHead + 1) % _minIdx.Length;
                        _minCount--;
                    }
                    while (_maxCount > 0 && _maxIdx[_maxHead] < expire)
                    {
                        _maxHead = (_maxHead + 1) % _maxIdx.Length;
                        _maxCount--;
                    }
                    // R125 (A-02): an empty deque holds no min/max fact —
                    // emit the honest gap (R19), never the stale/default
                    // head slot (a fresh envelope drew a phantom 0.0 line;
                    // a re-run one replayed the previous run's extrema).
                    _out[2 * k] = _minCount > 0 ? _minVal[_minHead] : double.NaN;
                    _out[2 * k + 1] = _maxCount > 0 ? _maxVal[_maxHead] : double.NaN;
                }
                int consumed = 2 * pairs - extra;   // chunk samples this call consumed
                _carryHas = chunk.Length - consumed == 1;
                if (_carryHas) _carryX = chunk[chunk.Length - 1];
                return _out;
            }

            private void Push(double v)
            {
                if (double.IsNaN(v) || double.IsInfinity(v)) return;   // unordered — not a min/max fact
                long idx = _pushed++;
                while (_minCount > 0 && _minVal[(_minHead + _minCount - 1) % _minIdx.Length] >= v) _minCount--;
                int slot = (_minHead + _minCount) % _minIdx.Length;
                _minIdx[slot] = idx; _minVal[slot] = v; _minCount++;
                while (_maxCount > 0 && _maxVal[(_maxHead + _maxCount - 1) % _maxIdx.Length] <= v) _maxCount--;
                slot = (_maxHead + _maxCount) % _maxIdx.Length;
                _maxIdx[slot] = idx; _maxVal[slot] = v; _maxCount++;
            }

            public void Reset()
            {
                _minHead = 0; _minCount = 0;
                _maxHead = 0; _maxCount = 0;
                _pushed = 0;
                _carryHas = false;
                _carryX = 0;
            }
        }

        /// <summary>A circular sample buffer: O(1) Append (one or two
        /// seam copies of the chunk), zero shifting, one pinned array.
        /// The 1M-point deep buffer's List.RemoveRange(0, ...) moved up
        /// to 8 MB per tick once full; the ring never moves more than
        /// the chunk itself. Logical order: index 0 = the oldest.</summary>
        public sealed class DeepRing
        {
            // R282at A6 (the ring gate, design law 7): one LEAF lock over
            // the whole ring — AddRange/Add (the drain's appends) against
            // Count, the indexer, CopyTail/CopyHead, ToArray, RemoveHead
            // and Clear (the UI's readers: DeepMeasure, the zoom, the
            // export, the persistence/XY frames — this class also backs
            // _xyRings and _persistRings). Holds are one memcpy each
            // (microseconds); never held across anything else.
            private readonly object _gate = new object();
            private readonly double[] _buffer;
            private readonly int _capacity;
            private int _head;      // the next write slot
            private int _count;
            // R589 (his question: "does the ADC path keep every sample?").
            // It does not -- this ring WRAPS -- and until now it said nothing.
            // LiveRecord has counted its evictions since R170; DeepRing never
            // did, and it backs _deepBuffer, _persistRings, _xyRings,
            // _trendRing and ScopeTapHub's ring. A scope that had silently
            // forgotten half its deep history looked exactly like one that
            // had not. BEHAVIOUR IS UNCHANGED (still wraps, still keeps the
            // newest, still never shifts) -- it can now TELL you.
            private long _appended;
            private long _dropped;

            public DeepRing(int capacity)
            {
                if (capacity < 1) throw new ArgumentOutOfRangeException("capacity");
                _capacity = capacity;
                _buffer = new double[capacity];
            }

            public int Count { get { lock (_gate) { return _count; } } }
            public int Capacity { get { return _capacity; } }   // immutable after construction — no gate needed

            /// <summary>R589: samples ever OFFERED since the last Clear --
            /// including those the wrap later evicted and those an oversized
            /// chunk never got to store.</summary>
            public long TotalAppended { get { lock (_gate) { return _appended; } } }

            /// <summary>R589: samples lost to the wrap, counted and never
            /// hidden. RemoveHead is a consumer DRAIN, not a loss, and is
            /// deliberately excluded.</summary>
            public long DroppedSamples { get { lock (_gate) { return _dropped; } } }

            /// <summary>R589: true once the ring has had to evict anything.</summary>
            public bool Overflowed { get { lock (_gate) { return _dropped > 0; } } }

            public void AddRange(double[] chunk)
            {
                if (chunk == null || chunk.Length == 0) return;
                AddRange(chunk, 0, chunk.Length);
            }

            /// <summary>Copy a range from caller-owned scratch under the ring
            /// lock. The source can be reused as soon as this method returns.</summary>
            public void AddRange(double[] chunk, int offset, int count)
            {
                if (chunk == null) throw new ArgumentNullException("chunk");
                if (offset < 0 || count < 0 || offset > chunk.Length - count)
                    throw new ArgumentOutOfRangeException("count");
                if (count == 0) return;
                lock (_gate)
                {
                    _appended += count;
                    if (count >= _capacity)
                    {
                        _dropped += (long)_count + (count - _capacity);
                        Array.Copy(chunk, offset + count - _capacity, _buffer, 0, _capacity);
                        _head = 0;
                        _count = _capacity;
                        return;
                    }
                    long overflow = (long)_count + count - _capacity;
                    if (overflow > 0) _dropped += overflow;
                    int first = Math.Min(count, _capacity - _head);
                    Array.Copy(chunk, offset, _buffer, _head, first);
                    if (first < count)
                        Array.Copy(chunk, offset + first, _buffer, 0, count - first);
                    _head = (int)(((long)_head + count) % _capacity);
                    if (_count > _capacity - count) _count = _capacity;
                    else _count += count;
                }
            }

            /// <summary>Logical access: 0 = the oldest retained sample.</summary>
            public double this[int index]
            {
                get
                {
                    lock (_gate)
                    {
                        if (index < 0 || index >= _count)
                            throw new ArgumentOutOfRangeException("index");
                        return _buffer[(_head - _count + index + _capacity) % _capacity];
                    }
                }
            }

            /// <summary>Copy the LAST dest.Length retained samples, in
            /// order, into dest. Returns the number actually copied (the
            /// buffer may hold fewer). The stats-window scan's reader.</summary>
            public int CopyTail(double[] dest)
            {
                return CopyTail(dest, 0, dest.Length);
            }

            // R282at A6: the 3-arg CopyTail carries its own gate (the
            // 2-arg twin forwards into it — one lock, never two)

            /// <summary>R257 (the live tap law): copy `count` samples that
            /// end `skipTail` samples before the NEWEST (skipTail 0 = the
            /// newest run) into dest[0..count). Returns the number actually
            /// copied (the ring may hold fewer). Two memcpys, no per-sample
            /// modulo — the live FFT/STFT windows pull their blocks through
            /// this on their UI ticks. The cursor readers' primitive.</summary>
            public int CopyTail(double[] dest, int skipTail, int count)
            {
                if (dest == null) throw new ArgumentNullException("dest");
                if (skipTail < 0) throw new ArgumentOutOfRangeException("skipTail");
                if (count < 0) throw new ArgumentOutOfRangeException("count");
                lock (_gate)
                {
                    if (count > dest.Length) count = dest.Length;
                    int available = _count - skipTail;
                    if (available <= 0 || count == 0) return 0;
                    int n = count < available ? count : available;
                    int logicalStart = _count - skipTail - n;
                    int physicalStart = (_head - _count + logicalStart + _capacity) % _capacity;
                    int first = _capacity - physicalStart;
                    if (first > n) first = n;
                    Array.Copy(_buffer, physicalStart, dest, 0, first);
                    if (first < n)
                    {
                        Array.Copy(_buffer, 0, dest, first, n - first);   // the seam
                    }
                    return n;
                }
            }

            /// <summary>R236: append ONE sample in O(1) — zero allocation
            /// (the trend ring's one value per acquisition).</summary>
            public void Add(double value)
            {
                lock (_gate)
                {
                    _appended++;                                    // R589
                    if (_count == _capacity) _dropped++;            // R589: the oldest is overwritten
                    _buffer[_head] = value;
                    _head = (_head + 1) % _capacity;
                    if (_count < _capacity) _count++;
                }
            }

            /// <summary>R234 (the industrial-perf law): drop the OLDEST count
            /// retained samples — the queue's drain, O(1). The freed slots
            /// are reused by the next AddRange (the persistence carry's old
            /// List did RemoveRange(0, n): a shift of everything left).</summary>
            public void RemoveHead(int count)
            {
                if (count < 0) throw new ArgumentOutOfRangeException("count");
                lock (_gate)
                {
                    if (count >= _count)
                    {
                        _count = 0;
                        return;
                    }
                    _count -= count;
                }
            }

            /// <summary>Copy the OLDEST dest.Length retained samples (the
            /// queue's front), in order, into dest. Returns the number
            /// actually copied. Two segment copies — never a shift.</summary>
            public int CopyHead(double[] dest)
            {
                if (dest == null) throw new ArgumentNullException("dest");
                lock (_gate)
                {
                    int n = Math.Min(dest.Length, _count);
                    if (n <= 0) return 0;
                    int start = (_head - _count + _capacity) % _capacity;   // the oldest slot
                    int first = Math.Min(n, _capacity - start);
                    Array.Copy(_buffer, start, dest, 0, first);
                    if (first < n)
                    {
                        Array.Copy(_buffer, 0, dest, first, n - first);     // the seam
                    }
                    return n;
                }
            }

            /// <summary>Bounded-cost strided read across the trailing
            /// windowSamples samples into dest. Avoids multi-megabyte LOH
            /// allocations and full multi-million-sample scans on UI ticks
            /// at slow timebases (50 ms/div .. 1 s/div).</summary>
            public int CopyTailWindowStrided(double[] dest, int windowSamples, out int stride)
            {
                if (dest == null) throw new ArgumentNullException("dest");
                if (dest.Length == 0 || windowSamples <= 0)
                {
                    stride = 1;
                    return 0;
                }
                lock (_gate)
                {
                    int available = _count < windowSamples ? _count : windowSamples;
                    if (available <= 0)
                    {
                        stride = 1;
                        return 0;
                    }
                    if (available <= dest.Length)
                    {
                        stride = 1;
                        int logicalStart = _count - available;
                        int physicalStart = (_head - _count + logicalStart + _capacity) % _capacity;
                        int first = _capacity - physicalStart;
                        if (first > available) first = available;
                        Array.Copy(_buffer, physicalStart, dest, 0, first);
                        if (first < available)
                        {
                            Array.Copy(_buffer, 0, dest, first, available - first);
                        }
                        return available;
                    }
                    int s = (available + dest.Length - 1) / dest.Length;
                    if (s < 1) s = 1;
                    stride = s;
                    int logicalWindowStart = _count - available;
                    int outIdx = 0;
                    for (int offset = 0; offset < available && outIdx < dest.Length; offset += s)
                    {
                        int physical = (_head - _count + logicalWindowStart + offset + _capacity) % _capacity;
                        dest[outIdx++] = _buffer[physical];
                    }
                    return outIdx;
                }
            }

            public double[] ToArray()
            {
                lock (_gate)
                {
                    // R64 (S3-04): CopyHead's own law — two Array.Copy
                    // segments, never a per-sample modulo loop (the old
                    // shape held the gate for a full indexed pass; the
                    // deep buffer's snapshot is a million samples).
                    var result = new double[_count];
                    if (_count > 0)
                    {
                        int start = (_head - _count + _capacity) % _capacity;
                        int first = Math.Min(_count, _capacity - start);
                        Array.Copy(_buffer, start, result, 0, first);
                        if (first < _count)
                        {
                            Array.Copy(_buffer, 0, result, first, _count - first);
                        }
                    }
                    return result;
                }
            }

            public void Clear()
            {
                lock (_gate)
                {
                    _head = 0;
                    _count = 0;
                    _appended = 0;      // R589: Clear is a fresh start for the books too
                    _dropped = 0;
                }
            }
        }
    }
}
