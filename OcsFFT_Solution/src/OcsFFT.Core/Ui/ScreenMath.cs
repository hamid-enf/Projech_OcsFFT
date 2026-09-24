// =====================================================================
// ENF OcsFFT — Core / Ui / ScreenMath.cs
// ---------------------------------------------------------------------
// R181 (the free-SKU polish, Tier-1 item 5): the multi-monitor
// containment rule for restored floating charts. A saved layout can
// reference a monitor that is no longer attached (the laptop left the
// dock, the projector went away) - restoring those bounds verbatim
// strands the floating window in the void, unreachable by mouse. This
// is the pure-math half (App supplies SystemParameters values; Core
// stays WPF-free), mirror-pinned BEFORE the C# (mirror_r181.py, 10/10).
//
// The contract (deterministic, versioned by goldens):
//   * corrupt bounds (NaN/infinity, non-positive size) are sanitized,
//     never crash - the layout is regenerable state;
//   * a broken screen rect cannot clamp anything: sanitized passthrough;
//   * the size is at least the minimum, never beyond the screen (a
//     degenerate minimum larger than the screen is capped by it);
//   * a saved rect with NO intersection with the virtual screen lands
//     at the screen origin + OffscreenMargin - never stranded;
//   * otherwise the rect is pulled fully inside the screen.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core.Ui
{
    /// <summary>A screen-space rectangle (WPF double semantics).</summary>
    public struct ScreenRect
    {
        public double Left;
        public double Top;
        public double Width;
        public double Height;

        public ScreenRect(double left, double top, double width, double height)
        {
            Left = left;
            Top = top;
            Width = width;
            Height = height;
        }
    }

    /// <summary>The multi-monitor containment math for layout restore.</summary>
    public static class ScreenMath
    {
        /// <summary>The fallback offset from the screen origin for rects
        /// stranded off-screen (a disconnected monitor).</summary>
        public const double OffscreenMargin = 32.0;

        /// <summary>Clamp a saved floating-window rect into the current
        /// virtual screen. Pure math: the caller supplies the screen.</summary>
        public static ScreenRect ClampToScreen(ScreenRect saved, ScreenRect screen,
            double minWidth, double minHeight)
        {
            // sanitize the SAVED rect first (a corrupt layout never crashes)
            if (!IsFinite(saved.Left)) saved.Left = 0.0;
            if (!IsFinite(saved.Top)) saved.Top = 0.0;
            if (!IsFinite(saved.Width) || saved.Width <= 0) saved.Width = minWidth;
            if (!IsFinite(saved.Height) || saved.Height <= 0) saved.Height = minHeight;

            // a broken screen cannot clamp anything - sanitized passthrough
            if (!IsFinite(screen.Left) || !IsFinite(screen.Top)
                || !IsFinite(screen.Width) || !IsFinite(screen.Height)
                || screen.Width <= 0 || screen.Height <= 0)
            {
                return saved;
            }

            // the size: at least the minimum, never beyond the screen (a
            // degenerate minimum larger than the screen is capped by it)
            double minWidthCapped = Math.Min(minWidth, screen.Width);
            double minHeightCapped = Math.Min(minHeight, screen.Height);
            saved.Width = Math.Min(Math.Max(saved.Width, minWidthCapped), screen.Width);
            saved.Height = Math.Min(Math.Max(saved.Height, minHeightCapped), screen.Height);

            // a saved rect with NO intersection with the virtual screen
            // (the monitor was disconnected) lands at the origin + margin
            // - never stranded in the void. Touching counts as inside
            // (strict compares only).
            if (saved.Left + saved.Width < screen.Left
                || saved.Top + saved.Height < screen.Top
                || saved.Left > screen.Left + screen.Width
                || saved.Top > screen.Top + screen.Height)
            {
                return new ScreenRect(screen.Left + OffscreenMargin,
                    screen.Top + OffscreenMargin, saved.Width, saved.Height);
            }

            // otherwise: pulled fully inside
            saved.Left = Math.Min(Math.Max(saved.Left, screen.Left),
                screen.Left + screen.Width - saved.Width);
            saved.Top = Math.Min(Math.Max(saved.Top, screen.Top),
                screen.Top + screen.Height - saved.Height);
            return saved;
        }

        private static bool IsFinite(double value)
        {
            return !double.IsNaN(value) && !double.IsInfinity(value);
        }
    }
}
