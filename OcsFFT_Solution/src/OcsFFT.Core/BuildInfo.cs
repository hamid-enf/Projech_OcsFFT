// =====================================================================
// ENF OcsFFT — Core / BuildInfo.cs
// ---------------------------------------------------------------------------
// Single source of truth for the human-readable build tag. Bumped every
// shipped round (see docs/SESSION_LOG.md) so a screenshot or a pasted
// self-test header always identifies the exact build — the lesson of run
// rounds 19/23, where stale binaries and torn copies cost whole rounds.
// The tag is printed by the self-test header and shown in the FFT
// Analyzer title + hint line. It is deliberately manual (no timestamps,
// no git calls at runtime): each round's ship step updates this constant.
// =====================================================================

using System;

namespace Enf.OcsFFT.Core
{
    /// <summary>Build identification (updated per shipped round).</summary>
    public static class BuildInfo
    {
        /// <summary>Human-readable build tag — shown in the UI and the self-test
        /// header. CONSTRAINT (the R153a catch): the tag must stay HTML-SAFE
        /// plain text — no raw ampersand, angle brackets or quotes — because
        /// the HTML report footer embeds it ESCAPED (HtmlReport.Esc) while the
        /// self-test asserts its VERBATIM presence; R153’s “zones &amp; search
        /// marks” broke that on ENF’s machine. Guarded by static check #33
        /// (check_build_tag_html_safe).</summary>
        public const string Tag = "R263 \u00b7 2026-10-02 \u2014 the reachability round \u2014 the harmonic comb was DEAD CODE since the day it was written (the bars branch's greater-than-zero test swallowed mode 3 first, so he kept seeing rectangles — now the bars own modes 1+2 and the comb finally renders its one-sample needles), the annotation-group law (ClearMarkers used to wipe Chart.Annotations \u2014 the A/B cursor lines died mid-drag, his «مارکرهای آبی جابجا نمی‌شن», and the mask regions the same render had just drawn vanished: each marker family now owns a tracked group and the cursors are never touched), the leakage test's skirt init fixed (the 2764/1 he pasted \u2014 a skirt is BELOW the peak, not above), and the ADC resolution's scope stated honestly in the UI itself: display + metrology only, the board's real register is commanded in the hardware-protocol round";

        /// <summary>Phase/stage label for window titles.</summary>
        public const string Stage = "3.7–3.9 · 4.3 · 5.2–5.5";

        /// <summary>R251i: the ROUND ID (the short machine-readable form of
        /// the tag) — every census line and the startup log carry it, so a
        /// performance report that names its own build can never silently
        /// be from a stale build (the R251h A/B might have predated the
        /// distribution law; this closes that class of doubt).</summary>
        public const string Id = "R263";
    }
}
