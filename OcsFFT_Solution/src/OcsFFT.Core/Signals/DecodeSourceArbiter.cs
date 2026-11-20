// =====================================================================
// ENF OcsFFT — Core / Signals / DecodeSourceArbiter.cs
// ---------------------------------------------------------------------------
// R655 — B-5 and B15, which are the same sentence written twice:
//
//   B-5  «منبع hardware/software، fallback، نمایش Reconstructed و
//         raw-window صادقانه لازم‌اند.»
//   B15  «HardwareDecodeSource، fallback، برچسب بازسازی و raw retention
//         لازم‌اند.»
//
// R604 built the three-way "run on" chooser and wrote, in its own XML
// doc above OnDecodeSourceChanged:
//
//     Old firmware refuses the opcode; we fall back to host decoding
//     and SAY so rather than quietly producing nothing.
//
// THE DEFECT: nothing did that. The handler's whole body is
//
//     _decodeSourceRequested = combo.SelectedIndex;
//     _decodeSourceActual    = DecodeSourceLabel(_decodeSourceRequested);
//
// so "actual" is the REQUEST with a different variable name. The field
// comment two hundred lines above even distinguishes them — "and
// `_decodeSourceActual` is the one the rows are labelled with" — and
// then the assignment collapses the distinction. Every decoded row
// carries that label (UpdateDecodeTable appends it). Select "board"
// against a flash that does not have the engine, or against CAN which
// has no board engine at all and never will, and 100 % of the rows say
// "board" while 100 % of the work happened on this PC. A provenance
// field that reports the user's WISH is worse than no provenance
// field: it converts an honest unknown into a confident lie.
//
// What makes it sharper is that the answer was already computed.
// DecoderFleet.PlanFor(name, caps) returns, today,
//
//     "host (this firmware does not offer Spi)"
//     "host (CAN destuffing and the 15-bit CRC stay on this side)"
//     "board"  |  "board + host layer"
//
// — the fallback, with its reason, sitting one call away from the
// label that contradicts it. DescribeDecodeOffload prints it into the
// wire-budget line while the rows beneath say the opposite.
//
// THE ARBITER: one place that takes the request and everything that
// can refuse it — the decoder's tier, the caps word the board actually
// answered with, the decode wire version, whether a board answered at
// all — and returns what WILL happen, the label the rows must carry,
// and the sentence that explains it. Four consequences fall out of it
// and each one is a law below:
//
//   * a fallback is never silent: Actual != Requested implies both a
//     reason and FellBack;
//   * the label follows the ACTUAL source, so a row read on this PC
//     says "host" no matter what the combo says;
//   * "board" and "board + rebuilt clock" mean the raw lanes are NOT
//     on the wire. The raw view cannot show measured samples it never
//     received, and the honest raw window is therefore "whatever the
//     host still holds from before the switch", with a length — not a
//     blank chart and not a redraw of the decoded rows;
//   * "board + rebuilt clock" means the clock lane is a DRAWING.
//     HardwareDecode.cs has carried that rail as a comment since R604
//     ("Reconstructed is a DRAWING, not a measurement"); the word
//     appears in exactly one comment in the whole repository and on no
//     surface the user can see. Here it becomes a flag with a label
//     attached to it.
//
// Nothing in this file talks to a board. It is the decision, which is
// why it can be tested without one.
// =====================================================================

using System;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Which end of the wire the user ASKED to decode on. The
    /// values match the "run on" combo's indices exactly, because a
    /// second numbering would be a second thing to get wrong.</summary>
    public enum DecodeSource
    {
        /// <summary>The board streams lanes; this PC decodes them.
        /// Every sample is real and the link is the limit.</summary>
        Host = 0,
        /// <summary>The board decodes and streams results only.</summary>
        Board = 1,
        /// <summary>Only the data line is carried; the clock waveform is
        /// DRAWN here from the configured frequency.</summary>
        BoardRebuiltClock = 2
    }

    /// <summary>What will actually happen, why, and what the views are
    /// allowed to claim because of it.</summary>
    public sealed class DecodeSourceDecision
    {
        /// <summary>What the user asked for.</summary>
        public DecodeSource Requested;

        /// <summary>What the instrument will do.</summary>
        public DecodeSource Actual;

        /// <summary>True when those two differ.</summary>
        public bool FellBack;

        /// <summary>The one-line reason, shown — never only logged.
        /// Empty exactly when nothing had to be refused.</summary>
        public string Reason = string.Empty;

        /// <summary>The word that rides every decoded row: "host",
        /// "board" or "reconstructed". Derived from Actual, never from
        /// Requested — that substitution is the defect this type
        /// exists to end.</summary>
        public string Label = "host";

        /// <summary>True when the lanes themselves arrive, so the raw
        /// view is showing measured samples.</summary>
        public bool RawLanesOnWire;

        /// <summary>True when a lane on screen is drawn from a
        /// configured frequency rather than received.</summary>
        public bool ClockIsDrawn;

        /// <summary>True when the caps used were an assumption about a
        /// current flash rather than an answer from the board in front
        /// of the user (R631's rail).</summary>
        public bool CapsAssumed;

        /// <summary>The honest sentence for the raw window under this
        /// source, including how much raw the host still holds.</summary>
        public string RawWindowNote = string.Empty;

        public override string ToString()
        {
            return Label + (FellBack ? " (fell back: " + Reason + ")" : "");
        }
    }

    /// <summary>The one place a decode source is decided.</summary>
    public static class DecodeSourceArbiter
    {
        /// <summary>The label for a source that is actually in force.</summary>
        public static string LabelOf(DecodeSource source)
        {
            if (source == DecodeSource.Board) return "board";
            if (source == DecodeSource.BoardRebuiltClock) return "reconstructed";
            return "host";
        }

        /// <summary>Decide.
        ///
        /// <param name="requested">the combo's index, as a source.</param>
        /// <param name="decoderName">one of the app's decoders, as the
        /// fleet catalogue names it.</param>
        /// <param name="caps">the protocol mask — EnfDevice.QueryDecodeCaps'
        /// answer, or HwProtocols.CurrentCaps when nobody answered.</param>
        /// <param name="capsAssumed">true when <paramref name="caps"/> is
        /// the assumption and not the board's answer.</param>
        /// <param name="wireVersion">the decode wire version the board
        /// speaks; pass HwProtocols.CapsVersion when unknown.</param>
        /// <param name="rawSecondsHeld">how many seconds of raw lane data
        /// the host still holds, for the raw-window sentence.</param>
        /// </summary>
        public static DecodeSourceDecision Decide(DecodeSource requested,
            string decoderName, int caps, bool capsAssumed, int wireVersion,
            double rawSecondsHeld)
        {
            DecodeSourceDecision d = new DecodeSourceDecision();
            d.Requested = requested;
            d.Actual = requested;
            d.CapsAssumed = capsAssumed;

            if (requested != DecodeSource.Host)
            {
                string why = RefusalReason(decoderName, caps, wireVersion);
                if (why != null)
                {
                    d.Actual = DecodeSource.Host;
                    d.FellBack = true;
                    d.Reason = why;
                }
            }

            d.Label = LabelOf(d.Actual);
            d.RawLanesOnWire = d.Actual == DecodeSource.Host;
            d.ClockIsDrawn = d.Actual == DecodeSource.BoardRebuiltClock;
            if (!d.FellBack && capsAssumed && requested != DecodeSource.Host)
            {
                d.Reason = "no board has answered — this is what a current "
                    + "flash would do, not what yours will";
            }
            d.RawWindowNote = RawWindowNote(d, rawSecondsHeld);
            return d;
        }

        /// <summary>Apply the execution path to a capability decision. A board
        /// may support a primitive without the caller ever configuring or
        /// reading its decode engine. In that case raw lanes still travel to
        /// the host and the rows must never be labelled as board-produced.
        /// Keep the original request and explain the fallback.</summary>
        public static DecodeSourceDecision ExecutedOnHost(DecodeSourceDecision d,
            double rawSecondsHeld)
        {
            if (d == null) throw new ArgumentNullException("d");
            if (d.Requested == DecodeSource.Host) return d;
            if (d.Actual != DecodeSource.Host)
            {
                d.Reason = "this capture streams raw lanes and runs DecodePlanned on the host; "
                    + "board decode is not wired into this window";
            }
            d.Actual = DecodeSource.Host;
            d.FellBack = true;
            d.Label = LabelOf(d.Actual);
            d.RawLanesOnWire = true;
            d.ClockIsDrawn = false;
            d.RawWindowNote = RawWindowNote(d, rawSecondsHeld);
            return d;
        }

        /// <summary>Why the board cannot serve this decoder, or null when
        /// it can. The order matters: the decoder's own tier is a fact
        /// about the protocol and outranks any firmware, so it is asked
        /// first and its answer never mentions a version.</summary>
        public static string RefusalReason(string decoderName, int caps, int wireVersion)
        {
            HwDecoderEntry entry = DecoderFleet.Find(decoderName);
            if (entry == null)
            {
                return "'" + (decoderName ?? "(none)")
                    + "' is not one of this app's decoders";
            }
            if (entry.Tier == HwDecodeTier.HostOnly)
            {
                return entry.Name + " has no board engine — " + entry.Reason;
            }
            if (wireVersion != HwProtocols.CapsVersion)
            {
                return "the board speaks decode wire version "
                    + wireVersion.ToString(CultureInfo.InvariantCulture)
                    + " and this build speaks "
                    + HwProtocols.CapsVersion.ToString(CultureInfo.InvariantCulture);
            }
            int bit = 1 << (int)entry.Primitive;
            if ((caps & bit) == 0)
            {
                return "this firmware does not offer " + entry.Primitive;
            }
            return null;
        }

        /// <summary>The raw window's own sentence. The raw view is the
        /// one that cannot bluff: under a board source the lanes were
        /// never sent, so whatever it draws is history, and the length
        /// of that history is the only honest thing to print.</summary>
        public static string RawWindowNote(DecodeSourceDecision d, double rawSecondsHeld)
        {
            if (d == null) return string.Empty;
            if (d.Actual == DecodeSource.Host)
            {
                return "raw: live — every lane sample on screen was received";
            }
            string held = rawSecondsHeld > 0
                ? Seconds(rawSecondsHeld) + " of raw lanes still held from before the switch"
                : "no raw lanes held";
            if (d.Actual == DecodeSource.BoardRebuiltClock)
            {
                return "raw: " + held
                    + " · the clock lane is RECONSTRUCTED (drawn from the "
                    + "configured frequency, not received)";
            }
            return "raw: " + held
                + " · the board sent results, not lanes — nothing new can appear here";
        }

        /// <summary>The sentence the decode bar shows: what ran, where,
        /// and what was refused. One line, always built the same way.</summary>
        public static string Describe(DecodeSourceDecision d, string decoderName)
        {
            if (d == null) return string.Empty;
            string head = (decoderName ?? string.Empty) + ": " + d.Label;
            if (d.FellBack)
            {
                return head + " (asked for " + LabelOf(d.Requested)
                    + ", fell back — " + d.Reason + ")";
            }
            if (d.Reason.Length != 0) return head + " · " + d.Reason;
            return head;
        }

        /// <summary>R660 (B-8) — EVERY reading, not just a decoded row.
        ///
        /// R655 gave decoded bytes a provenance label and stopped
        /// there, which left the three readings that are just as
        /// capable of coming from either end wearing no label at all:
        ///
        ///   • a TRIGGER position — BusPatternTrigger.Feed here, or
        ///     ENF_LogicFindPattern on the board;
        ///   • a SEARCH hit — the same two engines, same ambiguity;
        ///   • a per-slot CENSUS — ENF_DecodeGetStats on the board, or
        ///     counted here from raw lanes.
        ///
        /// R657 proved how much that silence costs: the two search
        /// engines were answering two DIFFERENT questions (level
        /// versus entry) and the answer depended on where it ran, with
        /// nothing on screen to say where that was. The fix was to make
        /// the question explicit; this is the other half — making the
        /// ANSWER say where it came from.</summary>
        public enum ReadingKind
        {
            /// <summary>A decoded frame.</summary>
            Decode = 0,
            /// <summary>Where the trigger condition was met.</summary>
            Trigger = 1,
            /// <summary>A pattern-search hit.</summary>
            Search = 2,
            /// <summary>Frames, errors, timeouts, edges for one slot.</summary>
            Census = 3
        }

        /// <summary>The noun for a kind of reading, for the sentence
        /// below. Kept beside the enum so adding a reading cannot
        /// silently inherit another one's word.</summary>
        public static string NameOf(ReadingKind kind)
        {
            if (kind == ReadingKind.Trigger) return "trigger";
            if (kind == ReadingKind.Search) return "search";
            if (kind == ReadingKind.Census) return "census";
            return "decode";
        }

        /// <summary>Where a reading of this kind actually came from.
        ///
        /// The decision that was made for DECODING does not carry over
        /// unexamined, because the ends do not have the same abilities
        /// for every kind:
        ///
        ///   • a CENSUS is counted by the engine that did the decoding,
        ///     so it follows the decode source exactly;
        ///   • a TRIGGER or a SEARCH is a question about raw lanes.
        ///     The board can answer it whatever it is decoding, but if
        ///     the lanes are being streamed here anyway this PC
        ///     answers it, because the answer then covers the whole
        ///     retained record instead of the board's live window.
        ///
        /// Returns the label that must ride the reading: "host",
        /// "board" or "reconstructed".</summary>
        public static string LabelFor(ReadingKind kind,
                                      DecodeSourceDecision d)
        {
            if (d == null) return "host";
            if (kind == ReadingKind.Census) return d.Label;
            if (kind == ReadingKind.Trigger || kind == ReadingKind.Search)
            {
                // Raw lanes are here, so the search runs here and sees
                // more than the board could.
                if (d.RawLanesOnWire) return "host";
                // A drawn clock is not a measured lane, and a search
                // must never claim to have looked at one.
                if (d.ClockIsDrawn) return "board";
                return d.Label;
            }
            return d.Label;
        }

        /// <summary>The one line that goes beside any reading: what it
        /// is, where it came from, and — when the two engines can
        /// disagree — which question was asked. Never only logged.</summary>
        /// <param name="entrySemantics">true when the answer is "the
        /// first sample that ENTERS the pattern", false when it is "the
        /// first sample where the pattern HOLDS", and null when the
        /// question does not arise — a search over decoded ROWS has no
        /// such ambiguity, because a row is already an event. Passing a
        /// bool here instead of a nullable would force every caller to
        /// claim one of two answers to a question it may not have
        /// asked, which is how the original defect got in.</param>
        public static string DescribeReading(ReadingKind kind,
                                             DecodeSourceDecision d,
                                             bool? entrySemantics)
        {
            string label = LabelFor(kind, d);
            string head = NameOf(kind) + ": " + label;
            if (entrySemantics.HasValue
                && (kind == ReadingKind.Trigger || kind == ReadingKind.Search))
            {
                // R657: "first sample where the pattern HOLDS" and
                // "first sample where the bus ENTERS the pattern" are
                // different answers on the same record. Showing the
                // label without the question would only move the
                // ambiguity, not end it.
                head += entrySemantics.Value ? " · on entry" : " · while true";
            }
            if (d != null && d.ClockIsDrawn && kind != ReadingKind.Census)
            {
                head += " · clock drawn, not measured";
            }
            return head;
        }

        private static string Seconds(double s)
        {
            if (s >= 1.0) return s.ToString("0.###", CultureInfo.InvariantCulture) + " s";
            if (s >= 1e-3) return (s * 1e3).ToString("0.###", CultureInfo.InvariantCulture) + " ms";
            return (s * 1e6).ToString("0.###", CultureInfo.InvariantCulture) + " \u00b5s";
        }
    }
}
