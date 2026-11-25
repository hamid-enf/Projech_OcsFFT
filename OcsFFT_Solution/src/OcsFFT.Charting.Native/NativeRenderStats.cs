// ENF Chart Lab — render instrumentation. No WPF, no SciChart, no clock.
//
// R674. THE ENGINE WE INTEND TO SWAP IN HAD NO INSTRUMENT AT ALL.
//
// Enf.OcsFFT.Charting.FpsMeter measures the INCUMBENT (the SciChart
// path): fps, the worst gap in the window, the worst gap ever, the
// P50/P95/P99 shape of the gap distribution and the count of gaps past
// 50 ms. The replacement engine measured nothing. A gradual swap
// judged that way is not a comparison -- it is one number beside a
// blank, and whichever way the user feels the result, the record
// cannot contradict him.
//
// So this class is deliberately NOT a better instrument. It is the
// SAME instrument:
//
//   * the same 1-second publication window,
//   * the same 240-slot rolling gap ring, head advancing modularly,
//     oldest gap falling off (FpsMeter's S10b-07 fix -- above ~240 fps
//     one second holds more gaps than the ring, and the pre-fix code
//     overwrote a single slot and published a stale window),
//   * the same nearest-rank percentile index,
//   * the same 50 ms "big gap" threshold,
//   * the same worst-ever LATCH that survives a window roll
//     (FpsMeter's R282at-B9 fix -- a real 2052 ms freeze had never
//     appeared in any census because the stalled window publishes only
//     on the NEXT frame, and no census sampled it),
//   * and the same P50 convention, sorted[n / 2], which for an EVEN
//     count is the upper median and therefore disagrees by one slot
//     with the nearest-rank rule the other two percentiles use.
//
// That last one is copied ON PURPOSE and is the point of the whole
// file. It is a wart. Correcting it here would make this engine's g50
// disagree with the incumbent's g50 on every even-sized window, and
// the difference would be read as an effect of the SWAP. A replacement
// instrument must reproduce the incumbent bug-for-bug, or the
// comparison measures the instruments instead of the engines.
//
// The clock is a PARAMETER, never a field. Nothing here calls
// Stopwatch, DateTime or Environment.TickCount, so the pure probe and
// an independent model can drive identical frame sequences through it
// and get identical published numbers. An instrument that can only be
// observed live cannot be checked.
//
// Allocation: the two ring arrays are allocated once, in the
// constructor. Frame() allocates nothing -- instrumentation that
// allocates per frame disturbs the timing it exists to report.
using System;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>Render-rate and draw-cost instrumentation for the native
    /// chart surface, defined to be numerically comparable with
    /// Enf.OcsFFT.Charting.FpsMeter so a gradual swap can be measured on
    /// one scale. Display-only: nothing here is an acquisition figure or
    /// a benchmark claim.</summary>
    public sealed class NativeRenderStats
    {
        /// <summary>Slots in the rolling gap ring. Must equal FpsMeter's
        /// GapRingSize or the two engines' percentiles describe windows
        /// of different lengths above ~240 fps.</summary>
        public const int GapRingSize = 240;

        /// <summary>A gap past this many ms counts as a "big gap" --
        /// three missed frames at 60 fps. Must equal FpsMeter's 50.0.</summary>
        public const double BigGapMs = 50.0;

        private readonly object _gate = new object();
        private readonly double[] _gapRing = new double[GapRingSize];
        private readonly double[] _gapSort = new double[GapRingSize];
        private int _gapHead;
        private int _gapCount;

        // R674: the window opens at CONSTRUCTION, at tick zero of the
        // caller's clock, because FpsMeter does (_windowStartTicks =
        // _clock.ElapsedTicks in its constructor, with the Stopwatch
        // started on the same line). Deferring the window to the first
        // frame was the first draft here, and it looked harmless -- the
        // independent model caught it shifting every window boundary,
        // which moved fps, g50, g95, g99 and gN on a jittery second. The
        // caller must therefore pass ticks from a clock started with
        // this object, which NativeChartSurface does.
        private long _windowStartTicks;
        private long _lastFrameTicks;
        private bool _hasLastFrame;
        private int _framesInWindow;
        private long _segmentsInWindow;

        private double _maxGapMs;
        private double _maxGapEverMs;

        private double _fps;
        private double _maxGapMsPub;
        private double _gapP50Ms;
        private double _gapP95Ms;
        private double _gapP99Ms;
        private int _bigGapCount;
        private double _segmentsPerSecond;

        private long _totalFrames;
        private long _totalSegments;
        private int _lastDrawCalls;
        private int _lastSegments;
        private bool _lastWasBatched;
        private int _worstDrawCallsEver;

        /// <summary>Frames rendered per second in the last completed
        /// window. Comparable with FpsMeter.Fps.</summary>
        public double Fps { get { lock (_gate) { return _fps; } } }

        /// <summary>Worst inter-frame gap in the last completed window,
        /// ms. Comparable with FpsMeter.MaxGapMs.</summary>
        public double MaxGapMs { get { lock (_gate) { return _maxGapMsPub; } } }

        /// <summary>Worst inter-frame gap since the last Reset, ms,
        /// latched across windows. Comparable with
        /// FpsMeter.MaxGapEverMs.</summary>
        public double MaxGapEverMs { get { lock (_gate) { return _maxGapEverMs; } } }

        /// <summary>Median gap in the last completed window, ms.
        /// Comparable with FpsMeter.GapP50Ms, including its upper-median
        /// convention for even counts.</summary>
        public double GapP50Ms { get { lock (_gate) { return _gapP50Ms; } } }

        /// <summary>95th-percentile gap, ms. Comparable with
        /// FpsMeter.GapP95Ms.</summary>
        public double GapP95Ms { get { lock (_gate) { return _gapP95Ms; } } }

        /// <summary>99th-percentile gap, ms. Comparable with
        /// FpsMeter.GapP99Ms.</summary>
        public double GapP99Ms { get { lock (_gate) { return _gapP99Ms; } } }

        /// <summary>Gaps past BigGapMs in the last completed window.
        /// Comparable with FpsMeter.BigGapCount.</summary>
        public int BigGapCount { get { lock (_gate) { return _bigGapCount; } } }

        /// <summary>Line segments submitted per second in the last
        /// completed window. The native analogue of
        /// FpsMeter.PointsPerSecond: it counts what this engine actually
        /// draws, so the two are the same KIND of figure but are not the
        /// same quantity and must not be subtracted.</summary>
        public double SegmentsPerSecond { get { lock (_gate) { return _segmentsPerSecond; } } }

        /// <summary>Frames measured since the last Reset.</summary>
        public long TotalFrames { get { lock (_gate) { return _totalFrames; } } }

        /// <summary>Segments submitted since the last Reset.</summary>
        public long TotalSegments { get { lock (_gate) { return _totalSegments; } } }

        /// <summary>Drawing instructions issued by the most recent frame.
        /// The incumbent cannot report this -- SciChart owns its own
        /// submission -- so it explains a difference rather than being
        /// part of the comparison.</summary>
        public int LastDrawCalls { get { lock (_gate) { return _lastDrawCalls; } } }

        /// <summary>Segments the most recent frame put on screen,
        /// however they were submitted.</summary>
        public int LastSegments { get { lock (_gate) { return _lastSegments; } } }

        /// <summary>Whether the most recent frame used the batched
        /// geometry path. Published so a census row can never be
        /// attributed to the wrong renderer.</summary>
        public bool LastWasBatched { get { lock (_gate) { return _lastWasBatched; } } }

        /// <summary>The largest per-frame drawing-instruction count since
        /// the last Reset, latched. Same reasoning as the gap latch: the
        /// frame that hurts is rare, and an average hides it.</summary>
        public int WorstDrawCallsEver { get { lock (_gate) { return _worstDrawCallsEver; } } }

        /// <summary>Re-arm. <paramref name="nowTicks"/> opens the new
        /// window, mirroring FpsMeter.Reset reading its own clock; this
        /// class has none, so the caller supplies the same instant.</summary>
        public void Reset(long nowTicks)
        {
            lock (_gate)
            {
                _gapHead = 0;
                _gapCount = 0;
                _windowStartTicks = nowTicks;
                _lastFrameTicks = 0;
                _hasLastFrame = false;
                _framesInWindow = 0;
                _segmentsInWindow = 0;
                _maxGapMs = 0;
                _maxGapEverMs = 0;
                _fps = 0;
                _maxGapMsPub = 0;
                _gapP50Ms = 0;
                _gapP95Ms = 0;
                _gapP99Ms = 0;
                _bigGapCount = 0;
                _segmentsPerSecond = 0;
                _totalFrames = 0;
                _totalSegments = 0;
                _lastDrawCalls = 0;
                _lastSegments = 0;
                _lastWasBatched = false;
                _worstDrawCallsEver = 0;
            }
        }

        /// <summary>Record one completed frame. <paramref name="nowTicks"/>
        /// and <paramref name="tickFrequency"/> come from the caller's
        /// clock; this class never reads one of its own.
        ///
        /// FpsMeter uses a zero _lastFrameTicks as "no previous frame",
        /// which silently drops the gap whenever a Stopwatch genuinely
        /// reads 0. Here an explicit flag carries that state, so a frame
        /// at tick 0 is a real frame and the first gap is never lost.</summary>
        public void Frame(long nowTicks, long tickFrequency, int drawCalls, int segments, bool batched)
        {
            if (tickFrequency <= 0) throw new ArgumentOutOfRangeException("tickFrequency");
            if (drawCalls < 0) throw new ArgumentOutOfRangeException("drawCalls");
            if (segments < 0) throw new ArgumentOutOfRangeException("segments");
            lock (_gate)
            {
                if (_hasLastFrame)
                {
                    double gapMs = 1000.0 * (nowTicks - _lastFrameTicks) / tickFrequency;
                    if (gapMs > _maxGapMs) _maxGapMs = gapMs;
                    if (gapMs > _maxGapEverMs) _maxGapEverMs = gapMs;
                    _gapRing[_gapHead] = gapMs;
                    _gapHead = (_gapHead + 1) % GapRingSize;
                    if (_gapCount < GapRingSize) _gapCount++;
                }
                _lastFrameTicks = nowTicks;
                _hasLastFrame = true;
                _framesInWindow++;
                _segmentsInWindow += segments;
                _totalFrames++;
                _totalSegments += segments;
                _lastDrawCalls = drawCalls;
                _lastSegments = segments;
                _lastWasBatched = batched;
                if (drawCalls > _worstDrawCallsEver) _worstDrawCallsEver = drawCalls;
                CloseWindowIfDue(nowTicks, tickFrequency);
            }
        }

        /// <summary>FpsMeter's nearest-rank index: the smallest rank that
        /// covers p of the window, clamped. Copied, not reinvented.</summary>
        private static int PercentileIndex(int count, double p)
        {
            int index = (int)Math.Ceiling(p * count) - 1;
            if (index < 0) index = 0;
            if (index > count - 1) index = count - 1;
            return index;
        }

        private void CloseWindowIfDue(long nowTicks, long tickFrequency)
        {
            long elapsed = nowTicks - _windowStartTicks;
            if (elapsed < tickFrequency) return; // 1 s measurement window

            double seconds = (double)elapsed / tickFrequency;
            _fps = _framesInWindow / seconds;
            _segmentsPerSecond = _segmentsInWindow / seconds;
            _maxGapMsPub = _maxGapMs;

            int n = _gapCount;
            if (n > 0)
            {
                // The full ring is circular: copy the two runs in TIME
                // ORDER, oldest first, exactly as FpsMeter does. Order
                // cannot change a sorted percentile, but it can change
                // which gaps a future windowed read sees, and copying the
                // same way keeps the two implementations arguable against
                // each other line by line.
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
                    if (_gapSort[i] > BigGapMs) _bigGapCount++;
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
            _segmentsInWindow = 0;
            _maxGapMs = 0;
            _gapCount = 0;
            _gapHead = 0;
            _windowStartTicks = nowTicks;
        }

        /// <summary>One census line in the incumbent's vocabulary, so a
        /// native row and a SciChart row can sit in the same log and be
        /// read by the same eye. draw= and seg= have no counterpart on
        /// the SciChart side and are marked as engine-local by position,
        /// after the comparable figures.</summary>
        public string CensusLine()
        {
            lock (_gate)
            {
                return "fps=" + _fps.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                    + " fmax=" + _maxGapMsPub.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                    + " fgap=" + _maxGapEverMs.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                    + " g50=" + _gapP50Ms.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                    + " g95=" + _gapP95Ms.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                    + " g99=" + _gapP99Ms.ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
                    + " gN=" + _bigGapCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " | draw=" + _lastDrawCalls.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " seg=" + _lastSegments.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " drawmax=" + _worstDrawCallsEver.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    + " path=" + (_lastWasBatched ? "batched" : "legacy");
            }
        }
    }
}
