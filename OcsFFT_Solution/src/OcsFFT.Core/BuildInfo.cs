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
        public const string Tag = "R267 \u00b7 2026-10-02 \u2014 the ergonomics + front-end round \u2014 the log rate dial gets its OWN full-width row under the acquisition row and the sliders STRETCH with the window (no more 112/88 px pebbles), the left column under s/div earns its space with the DISPLAY deck (Trend Vpp, Ref A, Zoom, Auto-scale, Overview, the recorder), every channel gains the position PAIR \u2014 the vertical Position it already had plus the new Pos X (div), live in rolling (the trace re-anchors on its own mirror ring, sorted by construction) and in the triggered windows, and the EXTERNAL front end lands: per-channel Scale and Offset (v = raw \u00d7 probe \u00d7 scale + offset, run before the coupling \u2014 his 1000 V rail behind a \u00f7200 divider with a +1.65 V bias for the unipolar ADC: scale 200, offset \u2212330, full double precision, both regimes, the session persists it). The spectrum chart shows BOTH signals in every display mode now \u2014 the bar and comb modes draw the BEFORE trace as a dashed thin cyan line (it used to draw the masked bars alone: exactly his \u00ab\u0631\u0648\u06cc Chart \u0628\u0627\u0644\u0627\u06cc\u06cc \u0641\u0642\u0637 \u06cc\u06a9 \u0633\u06cc\u06af\u0646\u0627\u0644 \u0647\u0633\u062a\u00bb), and the measurement panel gains the QUALITY block \u2014 the measured SNR, SINAD and the ENOB in plain numbers (\u00abADC \u0648\u0627\u0642\u0639\u06cc \u0645\u0646 \u0686\u0646\u062f \u0628\u06cc\u062a\u0647\u061f\u00bb answered on screen). The FFT options' checkbox family wraps into shared rows, and the waveform chart's header NAMES its current unit (t or Hz) so the view switch can never surprise again. HOTFIX R267a (his compiler is the sandbox\u2019s missing one): the twenty MC3074 \u201ctag does not exist\u201d errors across every window were ONE broken Charting build cascading \u2014 SciChart\u2019s FastLineRenderableSeries is not a WPF Shape: StrokeThickness is INTEGER pixels and StrokeDashArray a plain double[], so SetLineStroke now rounds the thickness to whole device pixels (never below 1) and hands the double[] over directly. SECOND REVEAL BATCH: the QUALITY block's result types (SnrResult, ThdPlusNResult) are namespace-level siblings of the preset classes, not nested inside them - the QUALITY block now mirrors the file's own unqualified call-site pattern, and a full-diff sweep found no other qualified-type declaration in the round";

        /// <summary>Phase/stage label for window titles.</summary>
        public const string Stage = "3.7–3.9 · 4.3 · 5.2–5.5";

        /// <summary>R251i: the ROUND ID (the short machine-readable form of
        /// the tag) — every census line and the startup log carry it, so a
        /// performance report that names its own build can never silently
        /// be from a stale build (the R251h A/B might have predated the
        /// distribution law; this closes that class of doubt).</summary>
        public const string Id = "R267";
    }
}
