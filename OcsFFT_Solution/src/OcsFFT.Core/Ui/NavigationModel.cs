// =====================================================================
// ENF OcsFFT — Core / Ui / NavigationModel.cs
// ---------------------------------------------------------------------------
// R66: the viewport-over-capture model behind EVERY zoom/pan gesture on
// the scope charts (analog + digital). A navigable REGION
// [base, base+span] (the captured/retained data) and a WINDOW
// [offset, offset+width] (what the chart shows). FOLLOWING means the
// window tracks the whole region (live); any zoom/pan/jump breaks the
// follow; Follow() restores it. All operations are clamped and guarded —
// nothing throws, degenerate input is an honest no-op.
//
// Verified by mirror71 BEFORE this file existed (35 checks), then
// transcribed 1:1 into NavigationModelTests.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Ui
{
    /// <summary>Viewport-over-region navigation state (zoom / pan / follow).</summary>
    public sealed class NavigationModel
    {
        private readonly double _minWidth;

        /// <summary>Create with the deepest zoom-in width allowed (min_width).</summary>
        public NavigationModel(double minWidth)
        {
            if (double.IsNaN(minWidth) || minWidth <= 0) minWidth = 1e-12;
            _minWidth = minWidth;
        }

        /// <summary>Create with the default deepest zoom-in width.</summary>
        public NavigationModel()
            : this(1e-12)
        {
        }

        /// <summary>Left edge of the navigable region.</summary>
        public double Base { get; private set; }

        /// <summary>Span of the navigable region (never negative).</summary>
        public double Span { get; private set; }

        /// <summary>Left edge of the window.</summary>
        public double Offset { get; private set; }

        /// <summary>Width of the window (never exceeds the region span).</summary>
        public double Width { get; private set; }

        /// <summary>True while the window tracks the whole region (live).</summary>
        public bool Following { get; private set; } = true;   // mirror71: following starts True (the R66 build shipped it default-false — 26 test failures)

        /// <summary>Right edge of the window.</summary>
        public double WindowMax { get { return Offset + Width; } }

        /// <summary>Right edge of the region.</summary>
        public double RegionMax { get { return Base + Span; } }

        /// <summary>The deepest zoom-in width allowed.</summary>
        public double MinWidth { get { return _minWidth; } }

        // ------------------------------------------------------------------
        // Region
        // ------------------------------------------------------------------
        /// <summary>
        /// Set the navigable region. While following, the window becomes the
        /// region; while zoomed, the window is kept and clamped inside.
        /// </summary>
        public void SetRegion(double @base, double span)
        {
            if (double.IsNaN(span) || span < 0) span = 0.0;
            Base = @base;
            Span = span;
            if (Following)
            {
                Offset = @base;
                Width = span;
            }
            else
            {
                ClampWindowIntoRegion();
            }
        }

        private void ClampWindowIntoRegion()
        {
            // The window can never exceed the region (the minimap must stay sane).
            if (Width > Span) Width = Span;
            if (Width < 0) Width = 0.0;
            double lo = Base;
            double hi = Base + Span - Width;
            if (Offset < lo) Offset = lo;
            if (Offset > hi) Offset = hi;
            if (hi < lo) Offset = lo;   // empty region
        }

        /// <summary>Resume live tracking: the window becomes the whole region.</summary>
        public void Follow()
        {
            Following = true;
            Offset = Base;
            Width = Span;
        }

        // ------------------------------------------------------------------
        // Zoom
        // ------------------------------------------------------------------
        /// <summary>
        /// Zoom by a factor (&lt; 1 zooms in) around a focus point (default:
        /// the window centre). Clamped to the region and min-width.
        /// </summary>
        public void Zoom(double factor, double? focus)
        {
            if (double.IsNaN(factor) || double.IsInfinity(factor) || factor <= 0) return;
            if (Span <= 0 || Width <= 0) return;
            Following = false;
            double newWidth = Width * factor;
            if (newWidth > Span) newWidth = Span;
            if (newWidth < _minWidth) newWidth = _minWidth;
            double focusValue = focus.HasValue ? focus.Value : Offset + Width / 2.0;
            double newOffset = focusValue - newWidth / 2.0;
            double lo = Base;
            double hi = Base + Span - newWidth;
            if (newOffset < lo) newOffset = lo;
            if (newOffset > hi) newOffset = hi;
            Offset = newOffset;
            Width = newWidth;
        }

        /// <summary>Zoom by a factor around the window centre.</summary>
        public void Zoom(double factor)
        {
            Zoom(factor, null);
        }

        /// <summary>
        /// Zoom exactly onto [a, b] (a rubber-band region), clamped into the
        /// region and min-width. Inverted/empty requests are no-ops.
        /// </summary>
        public void ZoomTo(double a, double b)
        {
            if (double.IsNaN(a) || double.IsNaN(b)) return;
            if (b <= a) return;
            if (Span <= 0) return;
            Following = false;
            double lo = Base;
            double hi = Base + Span;
            if (a < lo) a = lo;
            if (b > hi) b = hi;
            if (b <= a)
            {
                // The region does not overlap the request: centre the min window.
                a = Math.Max(lo, Math.Min(a, hi - _minWidth));
                b = a + _minWidth;
            }
            double width = b - a;
            if (width < _minWidth)
            {
                width = _minWidth;
                b = a + width;
                if (b > hi)
                {
                    b = hi;
                    a = b - width;
                }
            }
            if (width > Span)
            {
                width = Span;
                a = Base;
                b = a + width;
            }
            Offset = a;
            Width = width;
        }

        // ------------------------------------------------------------------
        // Pan / jump
        // ------------------------------------------------------------------
        /// <summary>Pan by a fraction of the window width (positive = right).</summary>
        public void Pan(double fraction)
        {
            if (Width <= 0 || Span <= 0) return;
            Following = false;
            Drag(fraction * Width);
        }

        /// <summary>Put the window's left edge at x (clamped into the region).</summary>
        public void PanTo(double x)
        {
            if (Span <= 0) return;
            Following = false;
            Offset = x;
            ClampWindowIntoRegion();
        }

        /// <summary>Move the window by an absolute span delta.</summary>
        public void Drag(double delta)
        {
            if (Width <= 0 || Span <= 0) return;
            Following = false;
            Offset += delta;
            ClampWindowIntoRegion();
        }

        /// <summary>Jump to the start of the region (window width kept).</summary>
        public void JumpStart()
        {
            if (Span <= 0) return;
            Following = false;
            Offset = Base;
        }

        /// <summary>Jump to the end of the region (window width kept).</summary>
        public void JumpEnd()
        {
            if (Span <= 0 || Width <= 0) return;
            Following = false;
            Offset = Base + Span - Width;
        }

        // ------------------------------------------------------------------
        // Minimap edge resize
        // ------------------------------------------------------------------
        /// <summary>Drag the window's LEFT edge to x (minimap left handle).</summary>
        public void ResizeLeft(double x)
        {
            if (Span <= 0) return;
            Following = false;
            double newOffset = x;
            double newWidth = WindowMax - x;
            if (newWidth < _minWidth)
            {
                newWidth = _minWidth;
                newOffset = WindowMax - newWidth;
            }
            if (newWidth > Span)
            {
                newWidth = Span;
                newOffset = Base;
            }
            if (newOffset < Base) newOffset = Base;
            Offset = newOffset;
            Width = newWidth;
        }

        /// <summary>Drag the window's RIGHT edge to x (minimap right handle).</summary>
        public void ResizeRight(double x)
        {
            if (Span <= 0) return;
            Following = false;
            double newMax = x;
            if (newMax > Base + Span) newMax = Base + Span;
            double newWidth = newMax - Offset;
            if (newWidth < _minWidth)
            {
                newWidth = _minWidth;
                newMax = Offset + newWidth;
            }
            Offset = newWidth <= Span ? Offset : Base;
            Width = Math.Min(newWidth, Span);
        }

        // ------------------------------------------------------------------
        // External view (an axis range someone else / the user set)
        // ------------------------------------------------------------------
        /// <summary>
        /// Adopt an externally-set view [a, b] (user modifier zoom). The view
        /// is clamped into the region; the follow is broken.
        /// </summary>
        public void ViewFromAxis(double a, double b)
        {
            if (double.IsNaN(a) || double.IsNaN(b) || b <= a) return;
            Following = false;
            if (Span <= 0)
            {
                Offset = a;
                Width = b - a;
                return;
            }
            double lo = Base;
            double hi = Base + Span;
            double width = b - a;
            if (width > Span)
            {
                width = Span;
                a = lo;
                b = a + width;
            }
            else
            {
                if (a < lo)
                {
                    b += lo - a;
                    a = lo;
                }
                if (b > hi)
                {
                    a -= b - hi;
                    b = hi;
                    if (a < lo) a = lo;
                }
            }
            Offset = a;
            Width = width;
        }
    }
}
