// =====================================================================
// ENF OcsFFT — Core / Signals / BitGuideCoverage.cs
// ---------------------------------------------------------------------------
// R655 — R-06: «پوشش تمام پروتکل‌ها (bit-cell/LOD/قالب‌ها) کامل نیست.»
//
// The row names three things. This file is the first: bit cells.
//
// WHAT WAS ACTUALLY WRONG
// -----------------------
// The repo already had the hard part. ObservedClockBitGuide draws a
// cell bounded by the two OBSERVED opposite clock edges around a
// decoder's real sampling edge, and UartBytes.AddBitAnnotations lays
// out an asynchronous frame from the configured baud and the observed
// start edge, declaring in the result that those boundaries are
// derived rather than measured (B-7's law: a cell is never a word's
// span divided by its bit count). Both were correct. Neither was
// finished.
//
// Counting CALL SITES rather than grepping whole files — a decoder can
// mention the guide in a comment and never call it — exactly NINE of
// the eighteen catalogued decoders produced a single bit cell:
//
//     SPI, UART, I2C, PS/2, I2S, SMBus, Modbus RTU, Modbus ASCII, LIN
//
// The nine that did not fell into two very different groups, and the
// whole value of this file is that the product could not tell them
// apart. JTAG, the parallel bus and DMX512 had nothing stopping them:
// JTAG has TCK on the wire and samples TDI/TDO on its edges, the
// parallel bus has a strobe and is the one protocol whose entire
// meaning is "these N lanes on THIS edge", and DMX is 8N2 on one wire
// — literally the shape UartBytes already builds for UART, Modbus and
// LIN. Those three were an omission, and this round closed them.
//
// The other six cannot have an honest cell, each for its own reason,
// and until now the chart said so by being empty. An empty chart is
// indistinguishable from a broken one. They are declared here instead.
//
// WHY A TABLE IN CORE RATHER THAN A SENTENCE IN EACH DECODER
// ----------------------------------------------------------
// Because a claim about coverage is only worth what verifies it.
// DecoderFleet's own comment records that its first draft guessed six
// decoder names wrong and the feature would have silently done
// nothing; the cure there was a battery that enumerates the real
// registry against the table. The same cure applies here, and more
// sharply: this table says "I2S produces measured cells" and
// "Manchester produces none", and both halves are checkable by
// running the decoder and counting result.BitAnnotations. A mirror
// does exactly that. If someone adds cells to Manchester and forgets
// this file, the check fails — the table cannot rot quietly.
//
// THE THREE KINDS, AND WHY THE DISTINCTION IS NOT PEDANTRY
// --------------------------------------------------------
//   Measured  — both boundaries are edges that were seen on a clock
//               line in the same continuous segment. Reading a cell
//               edge off the screen is reading the wire.
//   Derived   — the layout comes from a rate the USER configured plus
//               one observed edge. If the configured baud is wrong,
//               the cells are wrong in a way the capture cannot
//               contradict. Useful, and not a measurement.
//   None      — nothing on the wire bounds a bit here. Saying so is
//               the honest answer; inventing a boundary would be the
//               span division B-7 forbids.
//
// A user deciding whether a setup/hold violation is real is entitled
// to know which of those three they are looking at.
// =====================================================================
using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Where a decoder's drawn bit boundaries come from.</summary>
    public enum EnfBitCellEvidence
    {
        /// <summary>No bit cells are drawn; the reason is stated.</summary>
        None = 0,
        /// <summary>Laid out from a user-configured rate and one observed
        /// edge — a guide, explicitly declared as such in the result.</summary>
        Derived = 1,
        /// <summary>Both boundaries are observed clock edges in the same
        /// continuous segment — a measurement.</summary>
        Measured = 2,
    }

    /// <summary>One catalogued decoder's bit-cell standing.</summary>
    public sealed class EnfBitGuideEntry
    {
        /// <summary>The decoder's own IDecoder.Name — the same string
        /// DecoderFleet keys on, not a parallel spelling.</summary>
        public readonly string Decoder;
        /// <summary>Measured, Derived, or None.</summary>
        public readonly EnfBitCellEvidence Evidence;
        /// <summary>What bounds a cell — or, for None, what is missing.
        /// This is the sentence the user is shown; it is written to be
        /// read by someone holding a probe, not by a compiler.</summary>
        public readonly string Reason;

        public EnfBitGuideEntry(string decoder, EnfBitCellEvidence evidence, string reason)
        {
            if (string.IsNullOrEmpty(decoder)) throw new ArgumentException("decoder");
            if (string.IsNullOrEmpty(reason)) throw new ArgumentException("reason");
            Decoder = decoder;
            Evidence = evidence;
            Reason = reason;
        }
    }

    /// <summary>R655 (R-06): the bit-cell census, as the one table both
    /// the product and its checks read.</summary>
    public static class BitGuideCoverage
    {
        private static readonly EnfBitGuideEntry[] _all = new EnfBitGuideEntry[]
        {
            // ---- measured: a clock line bounds every cell ----
            new EnfBitGuideEntry("SPI", EnfBitCellEvidence.Measured,
                "each cell is bounded by the observed SCK edges around the sampling edge"),
            new EnfBitGuideEntry("I2C", EnfBitCellEvidence.Measured,
                "each bit and the ACK are bounded by the observed SCL edges around them"),
            new EnfBitGuideEntry("SMBus", EnfBitCellEvidence.Measured,
                "the I2C layer below it draws the cells from the observed SCL edges"),
            new EnfBitGuideEntry("PS/2", EnfBitCellEvidence.Measured,
                "ten data/parity/stop cells per word; start is not drawn, bounded by observed clock edges"),
            new EnfBitGuideEntry("I2S", EnfBitCellEvidence.Measured,
                "each sample bit is bounded by the observed SCK edges around it"),
            new EnfBitGuideEntry("JTAG", EnfBitCellEvidence.Measured,
                "TDI and TDO cells are bounded by the observed TCK edges around each shift clock"),
            new EnfBitGuideEntry("Parallel bus", EnfBitCellEvidence.Measured,
                "every mapped data lane gets a cell per strobe, bounded by the observed clock "
                + "edges; an unclocked bus gets none, and says so"),

            // ---- derived: a configured rate plus one observed edge ----
            new EnfBitGuideEntry("UART", EnfBitCellEvidence.Derived,
                "cells are laid out from the configured baud starting at the observed start edge"),
            new EnfBitGuideEntry("Modbus RTU", EnfBitCellEvidence.Derived,
                "the UART layer below it lays out cells from the configured baud"),
            new EnfBitGuideEntry("Modbus ASCII", EnfBitCellEvidence.Derived,
                "the UART layer below it lays out cells from the configured baud"),
            new EnfBitGuideEntry("LIN", EnfBitCellEvidence.Derived,
                "the UART layer below it lays out cells from the configured baud"),
            new EnfBitGuideEntry("DMX512", EnfBitCellEvidence.Derived,
                "every kept byte is 8N2 at the configured baud, from its observed start edge"),

            // ---- none: nothing on the wire bounds a bit ----
            new EnfBitGuideEntry("Manchester", EnfBitCellEvidence.None,
                "the clock is recovered from mid-bit transitions, so a cell boundary falls where "
                + "an edge is only PRESENT when the next bit differs; half of them would be "
                + "invented from the recovered period rather than seen"),
            new EnfBitGuideEntry("1-Wire", EnfBitCellEvidence.None,
                "the bit IS the low duration — the decoded row already spans exactly the "
                + "measured pulse, so a cell inside it would be the same edges drawn twice"),
            new EnfBitGuideEntry("NEC-IR", EnfBitCellEvidence.None,
                "pulse-distance coding has no bit cell: a bit is the gap between two observed "
                + "bursts, and the row already spans it"),
            new EnfBitGuideEntry("CAN", EnfBitCellEvidence.None,
                "bit stuffing means the drawn bit positions and the transmitted ones differ; "
                + "cells would need the stuffing resolved per frame, which this round does not claim"),
            new EnfBitGuideEntry("CAN FD", EnfBitCellEvidence.None,
                "the same, and the bit rate changes inside the frame, so one cell width "
                + "would be wrong for part of every frame"),
            new EnfBitGuideEntry("Activity", EnfBitCellEvidence.None,
                "it decodes no protocol — it reports where lanes moved, and a bit cell "
                + "would be a claim about a protocol it never read"),
        };

        /// <summary>All eighteen, in the order above (measured, derived,
        /// none) — deliberately NOT DecoderFleet's catalogue order, because
        /// the grouping is the point.</summary>
        public static IList<EnfBitGuideEntry> All { get { return Array.AsReadOnly(_all); } }

        /// <summary>The entry for a decoder's IDecoder.Name, or null when
        /// the name is not catalogued. Null is a real answer: a decoder
        /// outside the eighteen has no claim in this table, and callers
        /// must not invent one for it.</summary>
        public static EnfBitGuideEntry Find(string decoderName)
        {
            if (string.IsNullOrEmpty(decoderName)) return null;
            for (int i = 0; i < _all.Length; i++)
            {
                if (string.Equals(_all[i].Decoder, decoderName, StringComparison.Ordinal))
                    return _all[i];
            }
            return null;
        }

        /// <summary>How many of the eighteen draw cells at all.</summary>
        public static int CoveredCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _all.Length; i++)
                    if (_all[i].Evidence != EnfBitCellEvidence.None) n++;
                return n;
            }
        }

        /// <summary>How many draw cells bounded by observed clock edges.</summary>
        public static int MeasuredCount
        {
            get
            {
                int n = 0;
                for (int i = 0; i < _all.Length; i++)
                    if (_all[i].Evidence == EnfBitCellEvidence.Measured) n++;
                return n;
            }
        }

        /// <summary>The prefix every declaration starts with, so a result
        /// can be asked whether it already carries one without matching on
        /// prose that may be reworded.</summary>
        public const string DeclarationPrefix = "Bit cells: ";

        /// <summary>Put this decoder's bit-cell standing into the result,
        /// once. Called from the single decode dispatch point so no
        /// decoder can be forgotten — the failure mode this replaces was a
        /// chart that drew nothing and said nothing, which reads to a user
        /// exactly like a bug in the feature they just turned on.</summary>
        public static void Declare(DecoderResult result, string decoderName)
        {
            if (result == null) return;
            EnfBitGuideEntry entry = Find(decoderName);
            if (entry == null) return;
            for (int i = 0; i < result.Warnings.Count; i++)
            {
                if (result.Warnings[i].StartsWith(DeclarationPrefix, StringComparison.Ordinal))
                    return;
            }
            // A decoder that errored out produced no rows to annotate; the
            // error is the message, and a coverage note under it is noise.
            if (!string.IsNullOrEmpty(result.Error)) return;
            result.Warnings.Add(DeclarationPrefix + Describe(entry));
        }

        /// <summary>The user-facing sentence for one entry.</summary>
        public static string Describe(EnfBitGuideEntry entry)
        {
            if (entry == null) return "not catalogued.";
            switch (entry.Evidence)
            {
                case EnfBitCellEvidence.Measured:
                    return "MEASURED \u2014 " + entry.Reason + ".";
                case EnfBitCellEvidence.Derived:
                    return "DERIVED from a configured rate, not measured from a clock line \u2014 "
                        + entry.Reason + ".";
                default:
                    return "none are drawn for " + entry.Decoder + " \u2014 " + entry.Reason + ".";
            }
        }

        /// <summary>One line for a log or a book row: the census itself.</summary>
        public static string Summary()
        {
            return CoveredCount.ToString(CultureInfo.InvariantCulture) + " of "
                + _all.Length.ToString(CultureInfo.InvariantCulture)
                + " decoders draw bit cells ("
                + MeasuredCount.ToString(CultureInfo.InvariantCulture)
                + " measured from an observed clock, "
                + (CoveredCount - MeasuredCount).ToString(CultureInfo.InvariantCulture)
                + " derived from a configured rate); the remaining "
                + (_all.Length - CoveredCount).ToString(CultureInfo.InvariantCulture)
                + " state why no honest cell exists.";
        }
    }
}
