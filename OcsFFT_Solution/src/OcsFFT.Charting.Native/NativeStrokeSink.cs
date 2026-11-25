// ENF Chart Lab — how a run of line segments reaches the screen.
//
// R674. The surface submitted one DrawingContext.DrawLine per segment.
// With sixteen digital lanes at the 8192-sample trace limit, a step
// trace produces two segments per sample pair, so a single frame could
// record on the order of 2.6e5 individual drawing instructions into
// the element's retained visual, and every subsequent frame rebuilt
// them. Batching the same segments into ONE frozen StreamGeometry
// turns that into one instruction per layer.
//
// WHAT THIS DELIBERATELY DOES NOT DO: it does not join segments into
// polylines. Each segment becomes its own figure -- BeginFigure then a
// single LineTo -- so every endpoint keeps the butt cap it had as a
// standalone DrawLine, and no corner acquires a miter join it did not
// have before. Joining would be faster still and would CHANGE THE
// PICTURE; this change must be invisible except in the clock. The
// batched path and the legacy path put the same ink in the same place,
// and the probe asserts exactly that.
//
// The sink exists so the two paths cannot drift. The caller computes
// each segment's device coordinates ONCE and hands them over; only the
// submission differs. Writing the coordinate arithmetic twice -- once
// per path -- is the defect shape R673 had just finished paying for:
// an expression that grows on one branch and not its twin.
//
// One sink instance is reused for the life of the surface, so the
// instrumentation path allocates nothing per frame beyond the frozen
// geometry the retained visual is going to hold anyway.
using System;
using System.Windows;
using System.Windows.Media;

namespace Enf.OcsFFT.Charting.Native
{
    /// <summary>Routes a run of line segments either straight to
    /// DrawLine (legacy) or into one frozen StreamGeometry (batched).
    /// Display-only; it holds no measurement and no acquisition data.</summary>
    internal sealed class NativeStrokeSink
    {
        private StreamGeometry _geometry;
        private StreamGeometryContext _context;
        private bool _batched;
        private bool _open;
        private int _segments;
        private int _drawCalls;

        /// <summary>Segments handed to the sink since Open.</summary>
        public int Segments { get { return _segments; } }

        /// <summary>Begin a run. <paramref name="batched"/> false keeps the
        /// historical per-segment submission exactly as it was.</summary>
        public void Open(bool batched)
        {
            if (_open) throw new InvalidOperationException("Stroke sink is already open.");
            _open = true;
            _batched = batched;
            _segments = 0;
            _drawCalls = 0;
            _geometry = null;
            _context = null;
        }

        /// <summary>Submit one segment in device coordinates. The caller
        /// has already done the projection arithmetic; this method must
        /// never recompute it.</summary>
        public void Add(DrawingContext dc, Pen pen, Point a, Point b)
        {
            if (!_open) throw new InvalidOperationException("Stroke sink is not open.");
            _segments++;
            if (!_batched)
            {
                dc.DrawLine(pen, a, b);
                _drawCalls++;
                return;
            }
            if (_context == null)
            {
                _geometry = new StreamGeometry();
                _context = _geometry.Open();
            }
            // isFilled false, isClosed false, isStroked true, isSmoothJoin
            // false: a bare two-point open figure, which is what DrawLine
            // draws. Any other combination would change the picture.
            _context.BeginFigure(a, false, false);
            _context.LineTo(b, true, false);
        }

        /// <summary>Drop any run in progress without drawing it.
        ///
        /// <para>R674: a render that throws between Open and Flush would
        /// otherwise leave the sink open forever, and the NEXT frame's
        /// Open would throw too — turning one transient exception into a
        /// permanently dead surface. The frame loop calls this in a
        /// finally, so a bad frame costs exactly that frame.</para></summary>
        public void Abandon()
        {
            if (_context != null)
            {
                _context.Close();
                _context = null;
            }
            _geometry = null;
            _open = false;
            _segments = 0;
            _drawCalls = 0;
        }

        /// <summary>End the run and, when batched, issue the single
        /// DrawGeometry. Returns the number of drawing instructions this
        /// run actually cost, which is the figure the census reports.</summary>
        public int Flush(DrawingContext dc, Pen pen)
        {
            if (!_open) throw new InvalidOperationException("Stroke sink is not open.");
            _open = false;
            if (_context != null)
            {
                _context.Close();
                _context = null;
                _geometry.Freeze();
                dc.DrawGeometry(null, pen, _geometry);
                _geometry = null;
                _drawCalls++;
            }
            return _drawCalls;
        }
    }
}
