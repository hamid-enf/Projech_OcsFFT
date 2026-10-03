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
        public const string Tag = "R270 \u00b7 2026-10-02 \u2014 the precision round \u2014 the FFT's measurements become trustworthy end to end. THE WINDOW-MATCHED ESTIMATOR (his verdict: \u00ab\u0646\u0645\u06cc\u0634\u0647 \u06a9\u0647 \u062a\u0648\u06cc \u06cc\u0647 \u0645\u0639\u0627\u062f\u0644\u0647 \u0633\u0627\u062f\u0647 \u0641\u0631\u06a9\u0627\u0646\u0633 \u062f\u0642\u06cc\u0642 \u062f\u0631 \u0628\u06cc\u0627\u062f \u0648\u0644\u06cc \u062a\u0648\u06cc FFT \u0641\u0631\u06a9\u0627\u0646\u0633 \u062f\u0642\u06cc\u0642 \u062f\u0631 \u0646\u06cc\u0627\u062f\u00bb): his 50 Hz at bin 20.48 (10 kS/s, 4096, Blackman) read 48.8 \u2014 HALF A BIN of window bias (the classic estimators assume the rectangular kernel). The new default fits the window's OWN main lobe (the cosine-sum coefficients) to the measured neighbour-bin ratio \u2014 exact for every cosine-sum window, three console laws (his exact bench case included), the harmonics ride the interpolated f0, and the parametric windows fall back to Jacobsen honestly. THE SI TICKS CARRY THE UNIT (\u00ab\u0645\u062d\u0648\u0631 X \u0648\u0627\u062d\u062f \u0646\u062f\u0627\u0634\u062a\u0647 \u0628\u0627\u0634\u0647\u00bb): every gridline reads 2 ms / 5 kHz \u2014 the unit parsed from the axis title rides the tick, not just the far title. THE QUALITY v3 (his wandering and negative ENOBs + \u00ab\u06a9\u0644\u06cc\u0647 \u0645\u062d\u0627\u0633\u0628\u0627\u062a FFT \u0631\u0648 \u0628\u0627\u06cc\u062f \u0686\u06a9 \u06a9\u0646\u06cc\u00bb): the R269 cleaning was window/position-blind \u2014 a fixed guard under Blackman's 6-bin skirt and a 3-bin DC pocket that ATE a tone at bin ~2 (his 100 kS/s case). The guard is now the WINDOW's own lobe width (ENBW-based), the pocket can never reach the tone, the NOISE-ONLY ENOB is the headline (the ADC question's real answer) and the sine-test ENOB is labelled with the non-sine caveat (a PWM/square signal's harmonics are SIGNAL \u2014 his 0.2-bit and negative readings were the metric wearing the wrong input, not the math). THE LOW-RATE PATH (his reopened demand: \u00ab\u0627\u0632 \u0641\u0631\u06a9\u0627\u0646\u0633 1 \u0647\u0631\u062a\u0632 \u062a\u0627 n+1 \u062f\u0642\u062a\u00bb): below the board's 3.7 kS/s floor the scope now DECIMATES \u2014 the board at the floor, every D samples averaged into one (the Hi-Res timebase law: real samples, an honest effective rate, a free anti-alias filter and a sqrt(D) noise cut) \u2014 rolling only; triggered still refuses honestly. THE TRIGGERED FFT ANALYSES ONE WINDOW (his own diagnosis was right): the tap hub exposes the window size, the analyzer caps the pull at ONE window and never stitches captures. HOTFIX R270a (his console run caught it — the round's own laws did exactly their job): the window-matched estimator modeled the WRONG kernel — the leakage lobe belongs to the CENTERED window (cos(2*PI*i*(n-N/2)/N) = (-1)^i * cos(2*PI*i*n/N), every other coefficient flipped), and the raw time-domain signs grow a spurious interior zero inside the neighbour band, so the measured ratio never bracketed and both off-bin laws fell back to the raw bin (his 48.828 again, laundered through a different path — the on-bin law passed vacuously). The kernel is now built centered (mirror-verified: 50.000 / 1234.500 recovered, the whole cosine family swept to under 0.0001 bin of error). The flow census's zero-churn law flaked in the same run — a background Gen2 COMPLETING mid-stream moved its bare counter baseline (the bigger 100k/200k legs passed; the R270 laws had not even run yet) — the baseline now isolates the stream behind a full blocking collect";

        /// <summary>Phase/stage label for window titles.</summary>
        public const string Stage = "3.7–3.9 · 4.3 · 5.2–5.5";

        /// <summary>R251i: the ROUND ID (the short machine-readable form of
        /// the tag) — every census line and the startup log carry it, so a
        /// performance report that names its own build can never silently
        /// be from a stale build (the R251h A/B might have predated the
        /// distribution law; this closes that class of doubt).</summary>
        public const string Id = "R270";
    }
}
