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
        /// header. CONSTRAINT (R114/F-01, the parity law): the tag's FIRST
        /// TOKEN is the Id — the two constants move together in one ship
        /// step (pinned by check #380; the header must name the build it
        /// came from — for forty-four rounds it named R270 while the Id
        /// carried the truth). CONSTRAINT (the R153a catch): the tag must stay HTML-SAFE
        /// plain text — no raw ampersand, angle brackets or quotes — because
        /// the HTML report footer embeds it ESCAPED (HtmlReport.Esc) while the
        /// self-test asserts its VERBATIM presence; R153’s “zones &amp; search
        /// marks” broke that on ENF’s machine. Guarded by static check #33
        /// (check_build_tag_html_safe).</summary>
        public const string Tag = "R282.693 · 2026-11-28 — Round Beh deepens the VNA along its three weak lines. The sweep planner could only express a linear axis, so a ten-megahertz-to-six-gigahertz sweep spent sixteen of a thousand and one points below one hundred megahertz; log and segmented axes now exist, with seams counted rather than hidden and inter-segment gaps named. More seriously, the SCPI runner built its frequency axis by assuming linearity: it never asked the instrument what sweep type it was using, so on a log sweep every interior point landed at the wrong frequency, by three point three gigahertz at midband, and the curve still looked plausible. The runner now reads the sweep type back and refuses a segmented sweep rather than inventing a uniform density through segments that are not uniform, and a trace whose type the instrument will not state is marked unverified instead of being labelled linear. TRL calibration joins OSL, solved from the chain-matrix eigenvalues and verified to machine precision before the C# was written; three published formula errors were found by that verification and avoided, and a reflect declared on the wrong side of ninety degrees is refused rather than silently inverted. Time-domain gating makes a TDR trace a measurement: reflections are isolated by delay with a raised-cosine taper, a hard edge is refused because its sinc sidelobes ripple the whole trace, the delay resolution of the sweep is reported rather than implied, and a gated response that is no longer passive is flagged as a different device. The first gating implementation used a naive quadratic transform that took more than a second at four thousand points; it now uses the same zero-padded FFT the TDR engine already uses. Suite: 8490 + 46 new assertions.";

        /// <summary>Phase/stage label for window titles.</summary>
        public const string Stage = "3.7–3.9 · 4.3 · 5.2–5.5";

        /// <summary>R251i: the ROUND ID (the short machine-readable form of
        /// the tag) — every census line and the startup log carry it, so a
        /// performance report that names its own build can never silently
        /// be from a stale build (the R251h A/B might have predated the
        /// distribution law; this closes that class of doubt).</summary>
        /// <summary>R282at-B33: the round id now bumps EVERY round. His
        /// dwell-law bench crashed with a log that cannot name its own
        /// build (zero settle lines = the B29-B32 markers never fired, and
        /// the event record only said version 0.1.0.0) — attribution by
        /// inference is exactly the guessing this project bans. From B33
        /// on, the id and the exe version carry the round number: a log
        /// line, a census row and an Event-Viewer record each name the
        /// build they came from.</summary>
        /// <summary>R19 (the V2 line-by-line audit round): the id had been
        /// DORMANT for fourteen rounds — the docs stamped R282.97 through
        /// R282.110 but this constant still said R282.96 (the B33 law —
        /// "every round self-attributes" — was being honoured only on
        /// paper; a crash log from any of those builds named the WRONG
        /// round). Both carriers (this id and the App exe version) are
        /// back on the every-round law from here.</summary>
        /// <summary>R674: DORMANT AGAIN - and for twice as long. This
        /// constant said R282.646 from R646 to R673: twenty-six recorded
        /// rounds, where the R19 lapse above was fourteen. Three separate
        /// mechanisms were supposed to prevent exactly this and not one of
        /// them could. (1) The R114 parity law pins the Tag's first token
        /// to the Id and says it exists so "the NEXT forgotten stamp breaks
        /// the battery, not his bench" - but forgetting to bump leaves the
        /// two constants AGREEING, so the law is satisfied precisely by the
        /// failure it was written to catch; it detects disagreement, never
        /// staleness. (2) tools/verify_checkout.py pinned the literal
        /// R282.646 under a comment reasoning that the pin "would break on
        /// the next bump by design" - true, and useless: it breaks when the
        /// stamp MOVES, so a stamp that never moves keeps it green forever.
        /// A guard that fires only on change cannot report that change
        /// stopped. (3) The B33 prose above simply asserts the duty. The
        /// cost was not hypothetical: the owner is being asked for a WER
        /// record for X1, and the binary he builds today would have
        /// self-attributed its crash to a build twenty-six rounds old -
        /// which is the exact misattribution B33 was written to prevent.
        /// The real mechanism is now check_r674_build_stamp_freshness:
        /// this id must equal the newest round in docs/ledger.json, so a
        /// round that ships without bumping fails the battery.</summary>
        public const string Id = "R282.693";
    }
}
