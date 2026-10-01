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
        private long _windowStartTicks;
        private int _framesInWindow;
        private long _pointsInWindow;
        private long _lastFrameTicks;
        private double _maxGapMs;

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
        private int _gapCount;

        /// <summary>Frames rendered in the last completed window.</summary>
        public double Fps { get; private set; }

        /// <summary>R251g (the audit instrument): the WORST inter-frame
        /// gap in the last completed window, in ms. The per-second FPS
        /// average HIDES the dips — one 200 ms stall inside an otherwise
        /// 60 FPS second reads as 48 — so the see-saw's fingerprint is
        /// this number, not the average. fmax near the frame period =
        /// healthy; fmax in the hundreds = the dip's depth, per second,
        /// in the census log.</summary>
        public double MaxGapMs { get; private set; }

        /// <summary>R253-c: the median inter-frame gap in the last
        /// completed window, ms — the distribution's center of mass.</summary>
        public double GapP50Ms { get; private set; }

        /// <summary>R253-c: the 95th-percentile gap, ms — the tail's
        /// leading edge; near P50 = a steady cadence, far above it =
        /// recurring disruption.</summary>
        public double GapP95Ms { get; private set; }

        /// <summary>R253-c: the 99th-percentile gap, ms — the worst
        /// sustained behavior minus the single worst outlier.</summary>
        public double GapP99Ms { get; private set; }

        /// <summary>R253-c: how many gaps in the last window exceeded
        /// 50 ms (three missed frames at 60 fps) — the mega-gap COUNT.
        /// A bimodal second (steady + rare stalls) reads as a small gN
        /// with a huge g99; a jittery second reads as a large gN with a
        /// moderate g99. That separation is the round's whole point.</summary>
        public int BigGapCount { get; private set; }

        /// <summary>Data points appended per second (last completed window).</summary>
        public double PointsPerSecond { get; private set; }

        /// <summary>Total points counted since construction/reset.</summary>
        public long TotalPoints { get; private set; }

        public FpsMeter()
        {
            _windowStartTicks = _clock.ElapsedTicks;
        }

        public void Reset()
        {
            _windowStartTicks = _clock.ElapsedTicks;
            _framesInWindow = 0;
            _pointsInWindow = 0;
            _lastFrameTicks = 0;
            _maxGapMs = 0;
            _gapCount = 0;
            Fps = 0;
            MaxGapMs = 0;
            GapP50Ms = 0;
            GapP95Ms = 0;
            GapP99Ms = 0;
            BigGapCount = 0;
            PointsPerSecond = 0;
            TotalPoints = 0;
        }

        /// <summary>Call once per rendered frame.</summary>
        public void Frame()
        {
            long now = _clock.ElapsedTicks;
            if (_lastFrameTicks != 0)
            {
                double gapMs = 1000.0 * (now - _lastFrameTicks) / Stopwatch.Frequency;
                if (gapMs > _maxGapMs) _maxGapMs = gapMs;
                _gapRing[_gapCount < GapRingSize ? _gapCount : GapRingSize - 1] = gapMs;
                if (_gapCount < GapRingSize) _gapCount++;
            }
            _lastFrameTicks = now;
            _framesInWindow++;
            CloseWindowIfDue();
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
            _pointsInWindow += count;
            TotalPoints += count;
        }

        private void CloseWindowIfDue()
        {
            long elapsed = _clock.ElapsedTicks - _windowStartTicks;
            if (elapsed < Stopwatch.Frequency) return; // 1 s measurement window

            double seconds = (double)elapsed / Stopwatch.Frequency;
            Fps = _framesInWindow / seconds;
            PointsPerSecond = _pointsInWindow / seconds;
            MaxGapMs = _maxGapMs;

            // R253-c: the distribution — sort a COPY of the ring's live
            // prefix (the ring itself stays unsorted for the next window's
            // appends; overwriting the tail beyond the prefix is fine).
            int n = _gapCount;
            if (n > 0)
            {
                Array.Copy(_gapRing, _gapSort, n);
                Array.Sort(_gapSort, 0, n);
                GapP50Ms = _gapSort[n / 2];
                GapP95Ms = _gapSort[PercentileIndex(n, 0.95)];
                GapP99Ms = _gapSort[PercentileIndex(n, 0.99)];
                BigGapCount = 0;
                for (int i = 0; i < n; i++)
                {
                    if (_gapRing[i] > 50.0) BigGapCount++;
                }
            }
            else
            {
                GapP50Ms = 0;
                GapP95Ms = 0;
                GapP99Ms = 0;
                BigGapCount = 0;
            }

            _framesInWindow = 0;
            _pointsInWindow = 0;
            _maxGapMs = 0;
            _gapCount = 0;
            _windowStartTicks = _clock.ElapsedTicks;
        }
    }
}
