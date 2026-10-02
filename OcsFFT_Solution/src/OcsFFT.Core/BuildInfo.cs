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
        public const string Tag = "R268 \u00b7 2026-10-02 \u2014 the pair/single round \u2014 the position pair completes: the Y half speaks DIVISIONS like Pos X (\u00b15 div at 0.1 steps, volts at the channel's own V/div \u2014 the old \u00b15 V slider was the mechanism all along but never read as the pair's Y), and the MATH trace gains the full pair (Math Pos Y in divisions at its own V/div + Math Pos X riding the anchored append's display offset only \u2014 the BUG-016 alignment anchor never sees it \u2014 re-anchoring mid-run and shifting the triggered t0). THE SINGLE FIX: the single's window is re-asserted on screen after the run settles (his overview on/off dance was a manual nudge of exactly this render). THE FRESH-SLATE LAW: a rolling run leaves full FIFO render series and full mirrors behind (EndStream only flips a flag) \u2014 a triggered run then re-rendered megapoints of stale scrollback every frame: his \u00ab\u062a\u0631\u06cc\u06af\u0631 \u062e\u06cc\u0644\u06cc \u0633\u0646\u06af\u06cc\u0646 \u0634\u062f\u00bb after rolling, while a fresh app was fast \u2014 every triggered run now starts from ClearAll. THE FIRST-CHECK OVERVIEW FIX: the strip drew into a zero-width canvas, ate the dirty flag, and the timer idled until the second toggle \u2014 a zero-size canvas now keeps the flag and the first show resets the envelope throttle. BOTH SIGNALS READABLE ON THE SPECTRUM: both were always drawn, but the cyan before overlaps the orange after exactly wherever the mask leaves the band untouched (z-order puts cyan on top) \u2014 one trace, 'only the colour changed' \u2014 the before is now the DASHED THIN reference in trace mode too, the peak caps keep their pink, and the header names the pair live. THE ALWAYS-ENOB QUALITY BLOCK: the ENOB line prints even when SINAD's clear-signal gate refuses (the nameplate ceiling stands in) \u2014 a real board spectrum with no clean tone read as 'not added'";

        /// <summary>Phase/stage label for window titles.</summary>
        public const string Stage = "3.7–3.9 · 4.3 · 5.2–5.5";

        /// <summary>R251i: the ROUND ID (the short machine-readable form of
        /// the tag) — every census line and the startup log carry it, so a
        /// performance report that names its own build can never silently
        /// be from a stale build (the R251h A/B might have predated the
        /// distribution law; this closes that class of doubt).</summary>
        public const string Id = "R268";
    }
}
