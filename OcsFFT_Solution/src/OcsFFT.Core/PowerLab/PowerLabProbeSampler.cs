using System;
using System.Threading;

namespace Enf.OcsFFT.Core.PowerLab
{
    /// <summary>
    /// R82.14: the probe GRID sampler — the honest fixed-cadence front
    /// end between the engine's substep solves and the scope feed /
    /// analyzers (FFT, STFT, everything downstream). The law:
    ///   * emitted sample times form the EXACT uniform grid t = k/fs
    ///     in simulated seconds — no per-tick rounding, no phase
    ///     splices at tick boundaries, no carry patches to smear the
    ///     cadence (the old per-tick law re-derived its grid from each
    ///     tick's own span and admitted to "silently compressing time"
    ///     at every boundary);
    ///   * each sample's VALUE is the linear interpolation of the two
    ///     bracketing solved substep states — the chord the engine
    ///     itself solves, never a fabricated hold;
    ///   * production is decoupled from consumption by a lock-free
    ///     SPSC ring: the engine thread is the single producer, the
    ///     feed tick the single consumer, and the engine NEVER blocks —
    ///     a full ring drops the NEWEST sample and counts it, so loss
    ///     is a measured fact (Dropped), never a silent skew.
    /// An FFT/STFT on the drained stream sees a true fs: uniform dt,
    /// monotonic time, honest counters.
    /// </summary>
    public sealed class PowerLabProbeSampler
    {
        private readonly double _tStep;     // 1/fs (simulated seconds)
        private readonly int _cap;          // ring slots (power of two)
        private readonly long _capL;
        private readonly long _mask;
        private readonly double[] _rT, _rA, _rB, _rC;

        // SPSC indexes: the producer owns head, the consumer owns
        // tail; both published with volatile write/read so the other
        // side's data writes are visible (release/acquire).
        private long _head;
        private long _tail;

        private double _tPrev;              // last solved probe time
        private double _vPrev0, _vPrev1, _vPrev2;
        private long _gridK;                // next grid index to emit
        private bool _armed;

        private long _emitted;
        private long _dropped;
        // P0 honesty (2027-01-01): time the engine JUMPED over
        // (cycle skip) is a GAP in the stream, not a segment to
        // interpolate. Gaps counts the discontinuities; GapSamples
        // estimates the grid points inside them that were honestly
        // NOT emitted (the old Push filled a 150 ms jump with
        // ~150k fabricated linearly-interpolated samples).
        private long _gaps;
        private long _gapSamples;

        /// <summary>fs in Hz (the grid the stream will carry);
        /// capacityPow2 = ring slots as a power of two (clamped
        /// 8..22 — 256 .. 4M slots).</summary>
        public PowerLabProbeSampler(double fs, int capacityPow2)
        {
            if (double.IsNaN(fs) || double.IsInfinity(fs) || fs <= 0.0)
                fs = 1e6;
            _tStep = 1.0 / fs;
            // Extremely small/large finite rates can overflow/underflow
            // the reciprocal; keep the grid finite and positive.
            if (double.IsNaN(_tStep) || double.IsInfinity(_tStep)
                || _tStep <= 0.0)
                _tStep = 1e-6;
            if (capacityPow2 < 8) capacityPow2 = 8;
            if (capacityPow2 > 22) capacityPow2 = 22;
            int cap = 1 << capacityPow2;
            _cap = cap;
            _capL = cap;
            _mask = cap - 1;
            _rT = new double[cap];
            _rA = new double[cap];
            _rB = new double[cap];
            _rC = new double[cap];
        }

        public long Emitted { get { return Volatile.Read(ref _emitted); } }
        public long Dropped { get { return Volatile.Read(ref _dropped); } }
        /// <summary>Discontinuities declared via ReArm (or the Push
        /// catastrophe guard) since Reset.</summary>
        public long Gaps { get { return Volatile.Read(ref _gaps); } }
        /// <summary>Estimated grid samples inside those gaps —
        /// deliberately never emitted.</summary>
        public long GapSamples
        { get { return Volatile.Read(ref _gapSamples); } }
        public double Fs { get { return 1.0 / _tStep; } }

        /// <summary>Clear the grid and the ring (fresh run).</summary>
        public void Reset()
        {
            Volatile.Write(ref _head, 0);
            Volatile.Write(ref _tail, 0);
            _gridK = 0;
            _armed = false;
            _tPrev = 0;
            _vPrev0 = 0; _vPrev1 = 0; _vPrev2 = 0;
            Volatile.Write(ref _emitted, 0);
            Volatile.Write(ref _dropped, 0);
            Volatile.Write(ref _gaps, 0);
            Volatile.Write(ref _gapSamples, 0);
        }

        /// <summary>PRODUCER: declare a discontinuity at tNow — the
        /// engine jumped (cycle skip) or restarted its clock, so
        /// NO solved states bracket the interval before tNow.
        /// Re-arms the grid at the first grid point after tNow and
        /// counts the gap; nothing is interpolated across it.
        /// The scope draws a break, the counters tell the truth.
        /// Bracketing PUSHES (consecutive marched sub-steps) keep
        /// the original interpolation semantics untouched.</summary>
        public void ReArm(double tNow, double v0, double v1, double v2)
        {
            if (double.IsNaN(tNow) || double.IsInfinity(tNow)) return;
            if (_armed && tNow > _tPrev)
            {
                Volatile.Write(ref _gaps,
                    Volatile.Read(ref _gaps) + 1);
                long missing =
                    (long)Math.Round((tNow - _tPrev) / _tStep);
                if (missing > 0)
                {
                    Volatile.Write(ref _gapSamples,
                        Volatile.Read(ref _gapSamples) + missing);
                }
            }
            _armed = true;
            _tPrev = tNow;
            _vPrev0 = v0; _vPrev1 = v1; _vPrev2 = v2;
            _gridK = 1 + (long)Math.Round(tNow / _tStep);
        }

        /// <summary>PRODUCER (engine thread): one solved substep.
        /// Emits every grid point inside (tPrev, tNow], each value
        /// interpolated between the two bracketing states. Non-
        /// advancing calls are ignored. The arming call emits
        /// NOTHING — the grid begins at the first grid point after
        /// the first solved substep, so EVERY emitted sample sits
        /// exactly on k/fs with no off-grid head sample
        /// (R82.15; the R82.14 first cut emitted the arming state
        /// itself, which put one off-grid dt at the stream head).</summary>
        public void Push(double tNow, double v0, double v1, double v2)
        {
            if (double.IsNaN(tNow) || double.IsInfinity(tNow)) return;
            if (!_armed)
            {
                _armed = true;
                _tPrev = tNow;
                _vPrev0 = v0; _vPrev1 = v1; _vPrev2 = v2;
                _gridK = 1 + (long)Math.Round(tNow / _tStep);
                return;
            }
            double dt = tNow - _tPrev;
            if (dt <= 0.0) return;
            // Catastrophe guard: no single marched sub-step can
            // exceed the engine's 0.3 s step cap (ChooseStep), so
            // a longer interval is a clock discontinuity somebody
            // forgot to ReArm — declare the gap instead of
            // fabricating up to hundreds of thousands of samples
            // along a straight chord. Threshold also scales with
            // the grid so a slow-rate sampler stays honest.
            double gapLimit = Math.Max(0.3, 1000.0 * _tStep);
            if (dt > gapLimit)
            {
                ReArm(tNow, v0, v1, v2);
                return;
            }
            for (;;)
            {
                double tg = _gridK * _tStep;
                if (tg <= _tPrev + _tStep * 1e-9)
                {
                    _gridK++;
                    continue;
                }
                if (tg > tNow + _tStep * 1e-9) break;
                double f = (tg - _tPrev) / dt;
                if (f < 0.0) f = 0.0; else if (f > 1.0) f = 1.0;
                Emit(tg,
                    _vPrev0 + (v0 - _vPrev0) * f,
                    _vPrev1 + (v1 - _vPrev1) * f,
                    _vPrev2 + (v2 - _vPrev2) * f);
                _gridK++;
            }
            _tPrev = tNow;
            _vPrev0 = v0; _vPrev1 = v1; _vPrev2 = v2;
        }

        private void Emit(double t, double v0, double v1, double v2)
        {
            long seq = Volatile.Read(ref _head);
            long tail = Volatile.Read(ref _tail);
            if (seq - tail >= _capL)
            {
                // DROP-NEWEST: the consumer is a full ring behind.
                // Never block the engine; count the loss honestly.
                Volatile.Write(ref _dropped,
                    Volatile.Read(ref _dropped) + 1);
                return;
            }
            int slot = (int)(seq & _mask);
            _rT[slot] = t; _rA[slot] = v0;
            _rB[slot] = v1; _rC[slot] = v2;
            Volatile.Write(ref _head, seq + 1);
            Volatile.Write(ref _emitted,
                Volatile.Read(ref _emitted) + 1);
        }

        /// <summary>CONSUMER (feed tick): drain up to max samples
        /// into the caller's buffers. Returns the count taken.</summary>
        public int Drain(double[] tBuf, double[] aBuf, double[] bBuf,
            double[] cBuf, int max)
        {
            if (tBuf == null || aBuf == null || bBuf == null
                || cBuf == null || max <= 0) return 0;
            // Every destination must be able to hold the requested
            // batch; otherwise a caller's short buffer is not a
            // reason to write past its end.
            int capacity = Math.Min(Math.Min(tBuf.Length, aBuf.Length),
                Math.Min(bBuf.Length, cBuf.Length));
            int requested = Math.Min(max, capacity);
            if (requested <= 0) return 0;
            long head = Volatile.Read(ref _head);
            long tail = Volatile.Read(ref _tail);
            long avail = head - tail;
            if (avail <= 0) return 0;
            int n = (int)Math.Min(avail, (long)requested);
            for (int i = 0; i < n; i++)
            {
                int slot = (int)(tail & _mask);
                tBuf[i] = _rT[slot]; aBuf[i] = _rA[slot];
                bBuf[i] = _rB[slot]; cBuf[i] = _rC[slot];
                tail++;
            }
            Volatile.Write(ref _tail, tail);
            return n;
        }
    }
}
