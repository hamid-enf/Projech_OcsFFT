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
        public const string Tag = "R269 \u00b7 2026-10-02 \u2014 the units + trust round \u2014 the scope's time axis speaks SI (every gridline labels its value WITH its unit, so cell-to-cell measuring reads off the graticule; X-Y retitles to volts); the math anchor's mid-run seed reads the PUMP's raw counter (the chart's stream position counted sinc-interpolated samples \u00d72/\u00d74/\u00d78 and froze under the display modes \u2014 the anchor was born ahead of the grid and the trace sat off-screen until Pos X dragged it back); the spectrum's A/B cursors are OPT-IN (his own R264 verdict on them; the checkbox brings the pair back); the IFFT waveform gets the weight law (the orange answer at 2 px, the thin cyan reference dashed in F view); the FFT's live loop NAMES every wait state with its progress (the scope stopped / the channel not in the run / the ring holds X of Y \u2014 no silent freeze ever again); the QUALITY block measures on the CLEANED spectrum (the DC pocket and the fundamental's window skirt zeroed \u2014 an off-bin tone or an un-removed DC used to collapse SINAD to his 0.02-bit readings, and the panel now SAYS what it excluded) with a new console law pinning the ENOB math on a 10-bit quantized sine (ENOB \u2248 10, the textbook 6.02N+1.76); the board's honest rate window (3.7 kS/s..2.0 MS/s) refuses LOUDLY at Run in words (1k/2k/3k were always below the floor; low-frequency work does not need a low rate \u2014 bin = fs/N); Single in rolling is a FREEZE (or a one-window capture when stopped) \u2014 never a phantom trigger arm on a cleared chart; and the TRIGGER maps through the external front end (the level box speaks displayed volts, the comparators sit on the raw pin \u2014 ScopeChannel.RawFromVolts carries the box onto the pin's scale at every capture site, console-pinned both directions). The STFT file is CLOSED (his verdict: complete). HOTFIX R269a (his compiler caught it): the new inverse-map console check landed BEFORE the R267 block that declares hvChan - CS0841, six errors, and the whole solution cascade behind it (Core's missing DLL -> every Charting/Licensing/Transport reference -> the twenty MC3074 walls). The block now sits after the declaration; nothing else moved";

        /// <summary>Phase/stage label for window titles.</summary>
        public const string Stage = "3.7–3.9 · 4.3 · 5.2–5.5";

        /// <summary>R251i: the ROUND ID (the short machine-readable form of
        /// the tag) — every census line and the startup log carry it, so a
        /// performance report that names its own build can never silently
        /// be from a stale build (the R251h A/B might have predated the
        /// distribution law; this closes that class of doubt).</summary>
        public const string Id = "R269";
    }
}
