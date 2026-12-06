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
using System.Reflection;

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
        public const string Tag = "R282.700 · 2026-11-28 — Three tests written and all three thrown away, then the real error found in my own log analysis. The first test confirmed the hypothesis it existed to test; the second duplicated limitBoard, which already pins the window edge. The third had a bug: it raised packet 1 to create a hole, and raising packet 1 fills the hole, so it would have gone green while measuring nothing. A test that confirms its author's assumption spends credibility that a missing test leaves intact. The analysis error underneath: I reported a lag of 12,634 by subtracting 272,393 ingress datagrams from dseq 259,759, but ingress also counts replay replies, so the two counts are not comparable, and spanHigh=8192 on the same line already refuted my own arithmetic. Simulation then showed every path above the window drives spanHigh to 8193, so 8192 proves the lag never left the window at all -- the 7,693 missing packets were never held and released, only never held. The host now records the highest dseq it has seen and reports highestSeen and streamLag in every abandonment, computed from dseq alone.";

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
        private static string _stampId;

        /// <summary>
        /// Unique identifier of this Core binary, stamped at compile time.
        /// Returns "unstamped" when the assembly metadata is absent and never throws.
        /// </summary>
        public static string StampId
        {
            get
            {
                string cached = System.Threading.Volatile.Read(ref _stampId);
                if (cached != null) return cached;

                string value = "unstamped";
                try
                {
                    object[] attrs = typeof(BuildInfo).Assembly
                        .GetCustomAttributes(typeof(AssemblyMetadataAttribute), false);
                    for (int i = 0; i < attrs.Length; i++)
                    {
                        AssemblyMetadataAttribute meta = attrs[i] as AssemblyMetadataAttribute;
                        if (meta != null
                            && string.Equals(meta.Key, "BuildStampId", StringComparison.Ordinal)
                            && !string.IsNullOrWhiteSpace(meta.Value))
                        {
                            value = meta.Value.Trim();
                            break;
                        }
                    }
                }
                catch
                {
                    value = "unstamped";
                }

                return System.Threading.Interlocked.CompareExchange(ref _stampId, value, null) ?? value;
            }
        }

        /// <summary>Runtime build identity used by acquisition and fault logs.</summary>
        public static string RuntimeId
        {
            get { return Id + "+" + StampId; }
        }

        public const string Id = "R282.700";
    }
}
