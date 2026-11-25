// =====================================================================
// ENF OcsFFT — Charting / FpsMeter.cs
// ---------------------------------------------------------------------------
// Render-rate and data-rate instrumentation for the benchmark harness.
// Pure timing logic (no SciChart dependency) so it is unit-testable and
// reusable by every instrument view (console, scope, spectrum).
//
// Usage: call Frame() once per rendered frame (e.g. from
// CompositionTarget.Rendering) and AddPoints(n) whenever data is appended.
// Read Fps / PointsPerSecond / TotalPoints at leisure — values are updated
// once per second on the next Frame() tick.
// =====================================================================

using System;
using System.Diagnostics;

namespace Enf.OcsFFT.Charting
{
    public sealed class FpsMeter
    {
        private readonly Stopwatch _clock = Stopwatch.StartNew();

        // R282at (part A — agent 1 F-15): one leaf gate. The drain's
        // AddPoints races the composition hook's Frame (the window close
        // zeroes _pointsInWindow under the writer's feet) and the census
        // reads 1-2 Hz — every hold is nanoseconds. The published
        // properties read under the same gate (a torn double on a 32-bit
        // CLR would print a garbage fps in the census).
        private readonly object _gate = new object();

        private long _windowStartTicks;
        private int _framesInWindow;
        private long _pointsInWindow;
        private long _lastFrameTicks;
        private double _maxGapMs;
        // R282at-B9 (the swallow fix): the run's worst gap EVER, latched.
        // The B8 bench's t=34 freeze (2052 ms, real) never showed in any
        // census fmax= — the stalled window publishes only on the next
        // Frame(), and no census sampled it (rows read 60/52 ms). The
        // biggest event must never be invisible again: fgap= carries it
        // for the whole run.
        private double _maxGapEverMs;

        // R253-c (the frame-gap distribution — the FPS forensics round):
        // the per-second AVERAGE and even fmax describe a second with two
        // numbers; the real question ("why does the pipeline lose its
        // cadence?") needs the SHAPE of the distribution — steady 16 ms
        // frames with rare 300 ms mega-gaps (an environmental stall class)
        // looks NOTHING like a wide 20-80 ms jitter (a cadence/scheduling
        // class) at the same average FPS. The gaps ride a PREALLOCATED
        // ring (240 slots ≈ 4 s at 60 fps) and are sorted ONCE per second
        // into a reused scratch array — the instrumentation itself
        // allocates nothing per frame and cannot disturb the timing it
        // measures (the R253-c design law).
        private const int GapRingSize = 240;
        private readonly double[] _gapRing = new double[GapRingSize];
        private readonly double[] _gapSort = new double[GapRingSize];
        private int _gapHead;   // S10b-07: the rolling ring's head
        private int _gapCount;

        // R282at: the published window's backed properties (locked gets)
        private double _fps;
        private double _maxGapMsPub;
        private double _gapP50Ms;
        private double _gapP95Ms;
        private double _gapP99Ms;
        private int _bigGapCount;
        private double _pointsPerSecond;
        private long _totalPoints;

        /// <summary>Frames rendered in the last completed window.</summary>
        public double Fps { get { lock (_gate) { return _fps; } } }

        /// <summary>R251g (the audit instrument): the WORST inter-frame
        /// gap in the last completed window, in ms. The per-second FPS
        /// average HIDES the dips — one 200 ms stall inside an otherwise
        /// 60 FPS second reads as 48 — so the see-saw's fingerprint is
        /// this number, not the average. fmax near the frame period =
        /// healthy; fmax in the hundreds = the dip's depth, per second,
        /// in the census log.</summary>
        public double MaxGapMs { get { lock (_gate) { return _maxGapMsPub; } } }

        /// <summary>R282at-B9: the run's worst inter-frame gap EVER, ms —
        /// latched across windows (see _maxGapEverMs). The census prints
        /// it as fgap=; a real freeze can no longer land in a window no
        /// census samples.</summary>
        public double MaxGapEverMs { get { lock (_gate) { return _maxGapEverMs; } } }

        /// <summary>R253-c: the median inter-frame gap in the last
        /// completed window, ms — the distribution's center of mass.</summary>
        public double GapP50Ms { get { lock (_gate) { return _gapP50Ms; } } }

        /// <summary>R253-c: the 95th-percentile gap, ms — the tail's
        /// leading edge; near P50 = a steady cadence, far above it =
        /// recurring disruption.</summary>
        public double GapP95Ms { get { lock (_gate) { return _gapP95Ms; } } }

        /// <summary>R253-c: the 99th-percentile gap, ms — the worst
        /// sustained behavior minus the single worst outlier.</summary>
        public double GapP99Ms { get { lock (_gate) { return _gapP99Ms; } } }

        /// <summary>R253-c: how many gaps in the last window exceeded
        /// 50 ms (three missed frames at 60 fps) — the mega-gap COUNT.
        /// A bimodal second (steady + rare stalls) reads as a small gN
        /// with a huge g99; a jittery second reads as a large gN with a
        /// moderate g99. That separation is the round's whole point.</summary>
        public int BigGapCount { get { lock (_gate) { return _bigGapCount; } } }

        /// <summary>Data points appended per second (last completed window).</summary>
        public double PointsPerSecond { get { lock (_gate) { return _pointsPerSecond; } } }

        /// <summary>Total points counted since construction/reset.</summary>
        public long TotalPoints { get { lock (_gate) { return _totalPoints; } } }

        public FpsMeter()
        {
            _windowStartTicks = _clock.ElapsedTicks;
        }

        public void Reset()
        {
            lock (_gate)
            {
                _windowStartTicks = _clock.ElapsedTicks;
                _framesInWindow = 0;
                _pointsInWindow = 0;
                _lastFrameTicks = 0;
                _maxGapMs = 0;
                _maxGapEverMs = 0;   // R282at-B9: the latch re-arms with the run
                _gapCount = 0;
                _fps = 0;
                _maxGapMsPub = 0;
                _gapP50Ms = 0;
                _gapP95Ms = 0;
                _gapP99Ms = 0;
                _bigGapCount = 0;
                _pointsPerSecond = 0;
                _totalPoints = 0;
            }
        }

        /// <summary>Call once per rendered frame.</summary>
        public void Frame()
        {
            lock (_gate)
            {
            long now = _clock.ElapsedTicks;
            if (_lastFrameTicks != 0)
            {
                double gapMs = 1000.0 * (now - _lastFrameTicks) / Stopwatch.Frequency;
                if (gapMs > _maxGapMs) _maxGapMs = gapMs;
                if (gapMs > _maxGapEverMs) _maxGapEverMs = gapMs;   // R282at-B9: the latch
                // S10b-07 (the V2 audit's ring item): once full, the old
                // write kept overwriting ONLY the last slot — the
                // percentiles read a stale window with one fresh sample
                // (visible above ~240 fps, where 1 s holds more gaps than
                // the ring). A true rolling ring: the head advances
                // modularly, the oldest gap falls off.
                _gapRing[_gapHead] = gapMs;
                _gapHead = (_gapHead + 1) % GapRingSize;
                if (_gapCount < GapRingSize) _gapCount++;
            }
            _lastFrameTicks = now;
            _framesInWindow++;
            CloseWindowIfDue();
            }
        }

        /// <summary>R253-c: the sorted-gap index for percentile p — the
        /// smallest value whose rank covers p of the window (nearest-rank
        /// method, clamped to the array).</summary>
        private static int PercentileIndex(int count, double p)
        {
            int index = (int)Math.Ceiling(p * count) - 1;
            if (index < 0) index = 0;
            if (index > count - 1) index = count - 1;
            return index;
        }

        /// <summary>Call whenever data points are appended to any series.</summary>
        public void AddPoints(long count)
        {
            lock (_gate)
            {
                _pointsInWindow += count;
                _totalPoints += count;
            }
        }

        private void CloseWindowIfDue()
        {
            long elapsed = _clock.ElapsedTicks - _windowStartTicks;
            if (elapsed < Stopwatch.Frequency) return; // 1 s measurement window

            double seconds = (double)elapsed / Stopwatch.Frequency;
            _fps = _framesInWindow / seconds;
            _pointsPerSecond = _pointsInWindow / seconds;
            _maxGapMsPub = _maxGapMs;

            // R253-c: the distribution — sort a COPY of the ring's live
            // window (the ring itself stays unsorted for the next window's
            // appends). S10b-07: the FULL ring is circular — the two
            // segments copy in TIME ORDER (oldest first); the window's
            // reset returns the head to slot 0 with the count.
            int n = _gapCount;
            if (n > 0)
            {
                if (n == GapRingSize)
                {
                    int tail = GapRingSize - _gapHead;
                    Array.Copy(_gapRing, _gapHead, _gapSort, 0, tail);
                    Array.Copy(_gapRing, 0, _gapSort, tail, _gapHead);
                }
                else
                {
                    Array.Copy(_gapRing, _gapSort, n);
                }
                Array.Sort(_gapSort, 0, n);
                _gapP50Ms = _gapSort[n / 2];
                _gapP95Ms = _gapSort[PercentileIndex(n, 0.95)];
                _gapP99Ms = _gapSort[PercentileIndex(n, 0.99)];
                _bigGapCount = 0;
                for (int i = 0; i < n; i++)
                {
                    if (_gapSort[i] > 50.0) _bigGapCount++;
                }
            }
            else
            {
                _gapP50Ms = 0;
                _gapP95Ms = 0;
                _gapP99Ms = 0;
                _bigGapCount = 0;
            }

            _framesInWindow = 0;
            _pointsInWindow = 0;
            _maxGapMs = 0;
            _gapCount = 0;
            _gapHead = 0;   // S10b-07: the new window starts at slot 0
            _windowStartTicks = _clock.ElapsedTicks;
        }
    }
}
