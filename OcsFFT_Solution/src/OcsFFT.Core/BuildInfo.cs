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
        public const string Tag = "R264 \u00b7 2026-10-02 \u2014 the realtime round \u2014 the math trace anchors at the LIVE edge when applied mid-run (it used to draw at the run's origin \u2014 the queues now adopt the channels' absolute position), the blue A/B cursors are draggable while live (SetCursors moves in place instead of destroying the drag target every frame), the live mask's KILLER is fixed (the diff panel read a null frame, threw inside the commit and the refresh died forever \u2014 the unmasked frame rides the worker too, a fresh array per frame, and the ride never touches the undo history), both FFT analyzer charts get Overview checkboxes (OFF by default \u2014 off hides the strip AND stops its 250 ms repaint), and the ADC resolution is the FULL CHAIN at last: the combo (the H7's native 8/10/12/14/16) rides the request, the SET payload's TagResolution (the wire field that always existed), the firmware's engine_start, the REAL ADC resolution register and the code normalize into the 16-bit container \u2014 lower bits are REAL quantization, the volts law never moves (firmware host tests 85/85; reflash the board)";

        /// <summary>Phase/stage label for window titles.</summary>
        public const string Stage = "3.7–3.9 · 4.3 · 5.2–5.5";

        /// <summary>R251i: the ROUND ID (the short machine-readable form of
        /// the tag) — every census line and the startup log carry it, so a
        /// performance report that names its own build can never silently
        /// be from a stale build (the R251h A/B might have predated the
        /// distribution law; this closes that class of doubt).</summary>
        public const string Id = "R264";
    }
}
