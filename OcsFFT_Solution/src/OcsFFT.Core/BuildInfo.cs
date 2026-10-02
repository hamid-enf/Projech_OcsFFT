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
        public const string Tag = "R266 \u00b7 2026-10-02 \u2014 the display round \u2014 his bench CONFIRMED the IFFT panel applies in realtime at last, and the round answers the rest of his verdict. The level axis under a mask: while the editor is modified the chart carries BOTH traces, but the fit looked at the after only \u2014 a mask that removes the strongest tone dropped the ceiling under the before-trace's tower and the masked median floor collapsed to the display floor, stretching the span to its clamp and squashing the passband to a hairline («اعمال شدهش خیلی افت می‌کنه، می‌ره پایین و معلوم نیست»); the fit now takes the ceiling from the taller of the two traces and the floor from the BEFORE spectrum's median (the honest analog floor \u2014 the masked median measures the mask, not the signal). The auto peak chips that land on the harmonics are optional now, default OFF (his own markers and the A/B cursors untouched). The measurement panel: every line bounded to the panel's default width (no inline essays), the readouts on a contrast card \u2014 nothing forces him to drag the splitter to read a value. The waveform chart's X unit is optional: Time (s) or Frequency (Hz) \u2014 the F view carries the same before/after pair at full height, pinned end-to-end 0..fs/2. The rate picklist retired for the classic two-knob LOG DIAL \u2014 the decade stair (10^0..10^10 Hz) times the mantissa knob (x1.0..x9.9) \u2014 any rate from 1.0 Hz to 9.9 GHz (his 15/100 Hz low-frequency order; the board refuses outside its real 3.7 kS/s..2.0 MS/s window, honestly, and the SET payload always carried the value). And the IFFT precision audit is pinned in the console: two exact-bin tones, zero one bin, the other tone must come back bit-exact (1e-9)";

        /// <summary>Phase/stage label for window titles.</summary>
        public const string Stage = "3.7–3.9 · 4.3 · 5.2–5.5";

        /// <summary>R251i: the ROUND ID (the short machine-readable form of
        /// the tag) — every census line and the startup log carry it, so a
        /// performance report that names its own build can never silently
        /// be from a stale build (the R251h A/B might have predated the
        /// distribution law; this closes that class of doubt).</summary>
        public const string Id = "R266";
    }
}
