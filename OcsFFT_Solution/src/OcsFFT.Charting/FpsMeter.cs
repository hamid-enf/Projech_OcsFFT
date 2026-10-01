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
            Fps = 0;
            MaxGapMs = 0;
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
            }
            _lastFrameTicks = now;
            _framesInWindow++;
            CloseWindowIfDue();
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

            _framesInWindow = 0;
            _pointsInWindow = 0;
            _maxGapMs = 0;
            _windowStartTicks = _clock.ElapsedTicks;
        }
    }
}
