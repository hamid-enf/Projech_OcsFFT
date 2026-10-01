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
        public const string Tag = "R258 \u00b7 2026-10-02 \u00b7 the readability round \u2014 the bench verdict on the live analyzers, fixed one by one: the FFT render law moves the measure to the worker (the UI thread only pushes; the 1702/2007 ms freezes were the edit path's IFFT + copies + re-measure running on every 250 ms tick), the live cadence follows the block size (the sweep-time law), a live session holds the user's spectrum edit instead of silently discarding it a quarter-second later, the X span gets FIT-to-signal vs FULL modes (50 Hz on a 250 kHz axis was unreadable), the peak markers declutter through Core's separation-ruled DominantPeaks, the STFT options panel's three-controls-one-cell overlap is repaired, and the live waterfall's color ceiling rides the data instead of clipping at 0 dB";

        /// <summary>Phase/stage label for window titles.</summary>
        public const string Stage = "3.7–3.9 · 4.3 · 5.2–5.5";

        /// <summary>R251i: the ROUND ID (the short machine-readable form of
        /// the tag) — every census line and the startup log carry it, so a
        /// performance report that names its own build can never silently
        /// be from a stale build (the R251h A/B might have predated the
        /// distribution law; this closes that class of doubt).</summary>
        public const string Id = "R258";
    }
}
