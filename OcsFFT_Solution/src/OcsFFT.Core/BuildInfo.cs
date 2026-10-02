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
        public const string Tag = "R262 \u00b7 2026-10-02 \u2014 the mixed bench round \u2014 the FFT markers' root found and fixed (the point-marker chips STACKED on every live frame: one clear per render), the capture-overview mini chart gets an on/off toggle (off hides the strip AND stops its 250 ms repaint \u2014 the rolling-mode FPS cost he felt), the live mask survives the warm-up stream (the ride's block is the MASK's own size, never shrunk; only moving the block combo or changing the rate retires it), the harmonic comb draws a TRUE one-sample needle (the MATLAB stem he asked for), the STFT closes with a console battery (every window family calibrated in every frame, the leakage law, the time law, remove-DC) + the quantization law (6.02N+1.76) under the new ADC resolution selector (6..16 bit, threaded to the analyzers: the ADC line + ENOB)";

        /// <summary>Phase/stage label for window titles.</summary>
        public const string Stage = "3.7–3.9 · 4.3 · 5.2–5.5";

        /// <summary>R251i: the ROUND ID (the short machine-readable form of
        /// the tag) — every census line and the startup log carry it, so a
        /// performance report that names its own build can never silently
        /// be from a stale build (the R251h A/B might have predated the
        /// distribution law; this closes that class of doubt).</summary>
        public const string Id = "R262";
    }
}
