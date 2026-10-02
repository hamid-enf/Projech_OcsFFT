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
        public const string Tag = "R265 \u00b7 2026-10-02 \u2014 the IFFT realtime round \u2014 his verdict confirmed the draggable cursors and reopened the IFFT panel («من یه لحظه می‌زنم، میاد و می‌ره»), and the root was found at last: the live mask is ONE-SIDED (N/2+1 gains, the editor's own contract) but the gate compared it against the FULL N-point transform \u2014 never equal at any real block, so every live frame retired the mask with a lying hint; the ride had been dead at that gate since R260, under every later fix. The gate now compares mask vs editor.Half + 1, the mid-flight-off case (Undo/Reset during a computing frame) keeps its frame's arrays instead of throwing Compensate(null) inside the commit, and both the render and the diff panel carry null belts \u2014 a modified editor can never kill the live refresh again. His «مطمئن بشیم» ADC ask got the register READBACK: the firmware reads the ADC's CFGR RES field back after HAL_ADC_Init and REFUSES to arm on a mismatch \u2014 a running stream is now proof the register holds the asked resolution (host tests 88/88; the stub's constants now mirror the real HAL's in-place field convention), and the hint names the old-firmware trap. Auto-scale Y left the acquisition row (it wrapped under the Stop button on his window) and joined the display row beside Zoom and Overview. His console run caught the R264 test\u0027s own mask built at the wrong length (SpectrumMask.LowPass takes the FFT size, Unity a length \u2014 the no-undo test passed the bin count as the size and died at the very gate it was testing; this sandbox has no dotnet, his machine was the first to run it) \u2014 the gains are pinned with exact laws now: DC bit-identical, Nyquist exactly zero";

        /// <summary>Phase/stage label for window titles.</summary>
        public const string Stage = "3.7–3.9 · 4.3 · 5.2–5.5";

        /// <summary>R251i: the ROUND ID (the short machine-readable form of
        /// the tag) — every census line and the startup log carry it, so a
        /// performance report that names its own build can never silently
        /// be from a stale build (the R251h A/B might have predated the
        /// distribution law; this closes that class of doubt).</summary>
        public const string Id = "R265";
    }
}
