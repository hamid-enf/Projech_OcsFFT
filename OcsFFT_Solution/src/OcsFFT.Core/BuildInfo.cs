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
        public const string Tag = "R261 \u00b7 2026-10-02 \u2014 the bench follow-up \u2014 the harmonic display becomes a COMB (one thin spike per harmonic, a pointing finger at its frequency \u2014 not the fat bars), the live mask ride is ROBUST (the analysis block is pinned to the mask's size, a short stream WAITS instead of retiring it, only a real grid change \u2014 the block combo or the run's rate \u2014 takes it off, and a mid-flight Apply no longer clobbers it: the 'happens for a moment then goes' is gone), the STFT window gains the frequency From/To boxes + Fit + a selectable history depth and its axes stop snapping back on every live update (your zoom is yours), the MATH trace gets its OWN V/div + position sliders, and Zoom A-B works in triggered mode too (it was rolling-only and opened empty)";

        /// <summary>Phase/stage label for window titles.</summary>
        public const string Stage = "3.7–3.9 · 4.3 · 5.2–5.5";

        /// <summary>R251i: the ROUND ID (the short machine-readable form of
        /// the tag) — every census line and the startup log carry it, so a
        /// performance report that names its own build can never silently
        /// be from a stale build (the R251h A/B might have predated the
        /// distribution law; this closes that class of doubt).</summary>
        public const string Id = "R261";
    }
}
