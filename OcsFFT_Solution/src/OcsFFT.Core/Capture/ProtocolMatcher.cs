// =====================================================================
// ENF OcsFFT — Core / Capture / ProtocolMatcher.cs
// ---------------------------------------------------------------------------
// R117 (Epoch 2.5): protocol SEARCH + protocol TRIGGER over the Event
// Database. Every decoded byte already lands there as a typed event
// (DecodeEvents: kind "decode", source = the row kind — uart-rx,
// spi-mosi... — label = the row text, lane paired from annotations).
// This engine finds byte SEQUENCES across consecutive decode events of
// one stream: "where does 48 69 appear on the UART RX lane?".
//
// Matching contract (documented, honest):
//   * one stream = consecutive decode events sharing (source, lane) in
//     time order; an event whose label carries no parseable 0xNN byte
//     BREAKS the run — a sequence never matches across unknown content;
//   * the byte value comes from the FIRST 0xNN token of the label
//     (the decoders' stable row format: "0x48 'H'", "0x2A '*' ACK");
//   * a match of N bytes spans N events: StartSeconds = the first
//     event's start, EndSeconds = the last event's end;
//   * overlapping occurrences are all reported (nothing is consumed);
//   * the TRIGGER flavour is FindNext: the first match starting at or
//     after a time — the jump-to-match primitive. Live re-arm against a
//     STREAMING decode is the 2.6+ concern; v1 arms against what has
//     been decoded, and says so.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Capture
{
    /// <summary>A byte sequence to find, optionally scoped to one decode
    /// stream (by event source, e.g. "uart-rx").</summary>
    public sealed class ProtocolPattern
    {
        /// <summary>The bytes to find (at least one).</summary>
        public byte[] Bytes = new byte[0];

        /// <summary>Decode source scope: null or empty = every decode
        /// stream. Examples: "uart-rx", "spi-mosi", "i2c" (R103: I2C's
        /// address+data bytes ride ONE stream).</summary>
        public string Source;

        /// <summary>Parse a hex sequence: "48 69", "0x48, 0x69", "4869"
        /// (an even-length run reads as byte pairs). Throws
        /// ArgumentException with a plain-language message on bad input.</summary>
        public static ProtocolPattern Parse(string hex)
        {
            if (hex == null) throw new ArgumentException("Pattern text is required.");
            List<byte> bytes = new List<byte>();
            int i = 0;
            while (i < hex.Length)
            {
                char c = hex[i];
                if (c == ' ' || c == ',' || c == ';' || c == '\t' || c == '\r' || c == '\n')
                {
                    i++;
                    continue;
                }
                // Catch #22: the 0x/0X PREFIX must be skipped as a unit —
                // parsing its '0' as a digit produced a phantom 0x00 byte.
                if (c == '0' && i + 1 < hex.Length
                    && (hex[i + 1] == 'x' || hex[i + 1] == 'X'))
                {
                    i += 2;
                    continue;
                }
                if (!IsHex(c))
                {
                    throw new ArgumentException("Invalid hex digit '" + c + "' in pattern.");
                }
                int value = HexValue(c);
                if (i + 1 < hex.Length && IsHex(hex[i + 1]))
                {
                    value = value * 16 + HexValue(hex[i + 1]);
                    i += 2;
                }
                else
                {
                    i++;
                }
                if (value > 255)
                {
                    throw new ArgumentException("Byte value " + value.ToString(CultureInfo.InvariantCulture)
                        + " is above 255.");
                }
                bytes.Add((byte)value);
            }
            if (bytes.Count == 0)
            {
                throw new ArgumentException("Pattern needs at least one byte.");
            }
            return new ProtocolPattern { Bytes = bytes.ToArray() };
        }

        /// <summary>An ASCII text pattern ("Hi" == "48 69").</summary>
        public static ProtocolPattern Text(string ascii)
        {
            if (ascii == null || ascii.Length == 0)
            {
                throw new ArgumentException("Pattern text is required.");
            }
            byte[] bytes = new byte[ascii.Length];
            for (int i = 0; i < ascii.Length; i++)
            {
                char c = ascii[i];
                if (c > 255)
                {
                    throw new ArgumentException("Character '" + c + "' is outside byte range.");
                }
                bytes[i] = (byte)c;
            }
            return new ProtocolPattern { Bytes = bytes };
        }

        /// <summary>null when the pattern is usable; otherwise the
        /// plain-language problem.</summary>
        public string Validate()
        {
            if (Bytes == null || Bytes.Length == 0)
            {
                return "Pattern needs at least one byte.";
            }
            return null;
        }

        private static bool IsHex(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
        }

        private static int HexValue(char c)
        {
            if (c <= '9') return c - '0';
            if (c >= 'a') return c - 'a' + 10;
            return c - 'A' + 10;
        }
    }

    /// <summary>One found occurrence of a pattern.</summary>
    public sealed class ProtocolMatch
    {
        public double StartSeconds;
        public double EndSeconds;
        /// <summary>The decode stream it belongs to (row kind: uart-rx...).</summary>
        public string Source;
        public int? Lane;
        /// <summary>How many bytes the match spans (== pattern length).</summary>
        public int ByteCount;
    }

    public static class ProtocolMatcher
    {
        /// <summary>R96 (S17a4-05, his number): the adaptive temporal
        /// wall — a gap between consecutive bytes must stay under 20x
        /// the previous inter-byte interval or the run breaks (a
        /// frame's bytes sit at the byte period; idle sits far
        /// above).</summary>
        public const double InterByteGapFactor = 20.0;

        /// <summary>Find every occurrence of the pattern in the decoded
        /// streams of the database (whole timeline).</summary>
        public static List<ProtocolMatch> Find(EventDatabase database, ProtocolPattern pattern)
        {
            return Find(database, pattern, null, null);
        }

        /// <summary>Find occurrences with optional time-window bounds
        /// (from/to seconds; null = unbounded; the window filters by event
        /// START time).</summary>
        public static List<ProtocolMatch> Find(EventDatabase database, ProtocolPattern pattern,
            double? fromSeconds, double? toSeconds)
        {
            return Find(database, pattern, fromSeconds, toSeconds, null);
        }

        /// <summary>R96 (S17a4-05, his catch): the TEMPORAL WALL overload —
        /// maxGapSeconds pins the largest legal gap between consecutive
        /// bytes of one match (null = the ADAPTIVE wall: 20x the previous
        /// inter-byte interval, his own number). The old shape reset the
        /// run only on an unknown byte or a source/lane change: the
        /// pattern glued the LAST byte of frame A to the FIRST byte of
        /// frame B across a whole frame-gap — a protocol trigger fired on
        /// a sequence that never existed on the wire.</summary>
        public static List<ProtocolMatch> Find(EventDatabase database, ProtocolPattern pattern,
            double? fromSeconds, double? toSeconds, double? maxGapSeconds)
        {
            if (database == null) throw new ArgumentNullException("database");
            if (pattern == null) throw new ArgumentNullException("pattern");
            if (maxGapSeconds.HasValue && (maxGapSeconds.Value < 0 || double.IsNaN(maxGapSeconds.Value)
                || double.IsInfinity(maxGapSeconds.Value)))
            {
                throw new ArgumentException("maxGapSeconds must be a finite value >= 0 (S17a4-05).");
            }
            string problem = pattern.Validate();
            if (problem != null) throw new ArgumentException(problem);

            List<CaptureEvent> events = database.Query(
                DecodeEvents.Kind,
                string.IsNullOrEmpty(pattern.Source) ? null : pattern.Source,
                null, null, fromSeconds, toSeconds);

            var matches = new List<ProtocolMatch>();
            byte[] needle = pattern.Bytes;
            int n = needle.Length;

            // The rolling window over the current stream run.
            byte[] window = new byte[n];
            double[] starts = new double[n];
            double ends = 0;
            int filled = 0;
            string runSource = null;
            string runFrameGroup = null;
            int? runLane = null;
            bool haveRun = false;
            double prevEndSeconds = double.NaN;      // R96 (S17a4-05): the previous byte's end
            double prevStartSeconds = double.NaN;
            double lastIntervalSeconds = double.NaN; // R96: the previous inter-byte interval (the baseline)

            foreach (CaptureEvent entry in events)
            {
                byte? value = ParseLabelByte(entry.Label);
                // A byte-shaped row from a decoder that did not respect a
                // seam is itself unreliable, even for a one-byte search.
                if (value.HasValue && entry.EndSeconds.HasValue
                    && database.HasDiscontinuity(entry.TimeSeconds, entry.EndSeconds.Value, false))
                {
                    filled = 0;
                    haveRun = false;
                    prevStartSeconds = double.NaN;
                    prevEndSeconds = double.NaN;
                    lastIntervalSeconds = double.NaN;
                    continue;
                }
                bool sameRun = haveRun && entry.Source == runSource && entry.Lane == runLane
                    && string.Equals(entry.FrameGroup, runFrameGroup, StringComparison.Ordinal);
                // R116 (his bench — the R103 whole-stream search, 'whole
                // 0'): THE INVISIBLE-CONDITIONS LAW. A FOREIGN event
                // carrying no byte value (an I2C START/STOP marker on
                // its own source — R105 designed them to "never touch
                // the byte stream") neither joins nor breaks a byte run.
                // The old shape reset the run at every source change, so
                // the conditions chopped the ONE byte stream at every
                // transaction boundary and the whole-stream pattern
                // could never match. Same-source non-byte content still
                // breaks the run (the R96 unknown-content law below),
                // and a foreign BYTE still ends the run (the reset
                // below) — only valueless foreign markers are invisible.
                if (!value.HasValue && haveRun && !sameRun)
                {
                    continue;
                }
                if (!sameRun)
                {
                    filled = 0;
                    runSource = entry.Source;
                    runFrameGroup = entry.FrameGroup;
                    runLane = entry.Lane;
                    haveRun = true;
                    prevStartSeconds = double.NaN;
                    prevEndSeconds = double.NaN;      // R96: the gap ledger dies with the run
                    lastIntervalSeconds = double.NaN;
                }

                if (!value.HasValue)
                {
                    filled = 0;   // unknown content breaks the sequence
                    prevStartSeconds = double.NaN;
                    prevEndSeconds = double.NaN;   // R96: the gap ledger dies with the run
                    lastIntervalSeconds = double.NaN;
                    continue;
                }
                if (!double.IsNaN(prevStartSeconds)
                    && database.HasDiscontinuity(prevStartSeconds, entry.TimeSeconds, true))
                {
                    filled = 0;
                    prevEndSeconds = double.NaN;
                    lastIntervalSeconds = double.NaN;
                }

                // R96 (S17a4-05, his catch): THE TEMPORAL WALL — a run is
                // consecutive bytes of one (source, lane) WITH bounded
                // gaps. The gap is measured from the previous byte's END;
                // the adaptive wall is 20x the previous inter-byte
                // interval (a frame's bytes sit at the byte period, an
                // idle sits far above — no signature change, every
                // existing caller gets the law), and an explicit
                // maxGapSeconds pins it for wire-aware callers. The first
                // pair of a run DEFINES the baseline (nothing to compare
                // against yet); after a break the new frame's first pair
                // re-baselines.
                if (!double.IsNaN(prevEndSeconds))
                {
                    double interval = entry.TimeSeconds - prevEndSeconds;
                    bool breakRun;
                    if (maxGapSeconds.HasValue)
                    {
                        breakRun = interval > maxGapSeconds.Value;
                    }
                    else if (!double.IsNaN(lastIntervalSeconds) && lastIntervalSeconds > 0)
                    {
                        breakRun = interval > InterByteGapFactor * lastIntervalSeconds;
                    }
                    else
                    {
                        breakRun = false;
                    }
                    if (breakRun)
                    {
                        filled = 0;   // bytes of separate frames never glue
                        lastIntervalSeconds = double.NaN;   // the new frame re-baselines
                    }
                    else
                    {
                        // R103 (the mirror's own catch, verifying the I2C
                        // unification against the real wall): a ZERO
                        // interval (contiguous byte rows — one byte's end is
                        // the next byte's start, the I2C row shape) never
                        // arms nor poisons the baseline. The old shape wrote
                        // the 0: the `> 0` arm never passed, so the wall
                        // NEVER broke for a contiguous-byte stream (a
                        // pattern glued bytes across an arbitrary idle gap),
                        // and after one glued gap the baseline became the
                        // GAP ITSELF — the wall inverted. THE LAW: a
                        // positive interval updates the baseline; a zero
                        // interval keeps the standing positive baseline, or
                        // arms it from the byte's OWN span the first time
                        // (a frame's contiguous bytes sit at the byte
                        // period; the row's span IS that period); a
                        // degenerate all-zero point stream stays unarmed
                        // (nothing to measure — the old honest shape).
                        if (interval > 0)
                        {
                            lastIntervalSeconds = interval;
                        }
                        else if (!(lastIntervalSeconds > 0))
                        {
                            double byteSpan = entry.EndSeconds.HasValue
                                ? entry.EndSeconds.Value - entry.TimeSeconds
                                : 0.0;
                            if (byteSpan > 0) lastIntervalSeconds = byteSpan;
                        }
                    }
                }

                window[filled % n] = value.Value;
                starts[filled % n] = entry.TimeSeconds;
                ends = entry.EndSeconds.HasValue ? entry.EndSeconds.Value : entry.TimeSeconds;
                prevStartSeconds = entry.TimeSeconds;
                prevEndSeconds = ends;   // R96: the next byte's gap measures from HERE
                filled++;

                if (filled >= n)
                {
                    bool equal = true;
                    for (int k = 0; k < n; k++)
                    {
                        if (window[(filled + k) % n] != needle[k]) { equal = false; break; }
                    }
                    if (equal)
                    {
                        matches.Add(new ProtocolMatch
                        {
                            StartSeconds = starts[filled % n],
                            EndSeconds = ends,
                            Source = runSource,
                            Lane = runLane,
                            ByteCount = n
                        });
                    }
                }
            }
            return matches;
        }

        /// <summary>The protocol-trigger primitive: the first match
        /// starting at or after <paramref name="fromSeconds"/>, or null.
        /// v1 arms against what has been decoded (a capture / the decode
        /// feed so far) — live streaming re-arm arrives with 2.6+.</summary>
        public static ProtocolMatch FindNext(EventDatabase database, ProtocolPattern pattern,
            double fromSeconds)
        {
            List<ProtocolMatch> matches = Find(database, pattern, fromSeconds, null);
            return matches.Count > 0 ? matches[0] : null;
        }

        /// <summary>The first 0xNN byte value in a decoder row label
        /// ("0x48 'H'" -> 0x48), or null when the label carries no byte
        /// (the sequence breaks there — nothing is invented).</summary>
        public static byte? ParseLabelByte(string label)
        {
            if (label == null) return null;
            // Keep the observed SPI value visible in the event database, but
            // do not promote an explicitly uncertain word or a non-eight-bit
            // SPI word into a byte match or sew a sequence across it.
            if (label.IndexOf(Enf.OcsFFT.Core.Signals.Decoders.SpiDecoder.UncertaintyPrefix,
                StringComparison.Ordinal) >= 0
                || label.IndexOf(Enf.OcsFFT.Core.Signals.Decoders.SpiDecoder.NonByteWordPrefix,
                    StringComparison.Ordinal) >= 0) return null;
            for (int i = 0; i + 1 < label.Length; i++)
            {
                if (label[i] != '0' || (label[i + 1] != 'x' && label[i + 1] != 'X')) continue;
                int j = i + 2;
                int digits = 0;
                int value = 0;
                while (j < label.Length && digits < 2)
                {
                    char c = label[j];
                    int d;
                    if (c >= '0' && c <= '9') d = c - '0';
                    else if (c >= 'a' && c <= 'f') d = c - 'a' + 10;
                    else if (c >= 'A' && c <= 'F') d = c - 'A' + 10;
                    else break;
                    value = value * 16 + d;
                    digits++;
                    j++;
                }
                if (digits == 0) continue;             // a bare "0x" — keep scanning
                if (j < label.Length && IsHexDigit(label[j])) continue;   // 3+ digits: not our format
                return (byte)value;
            }
            return null;
        }

        private static bool IsHexDigit(char c)
        {
            return (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
        }
    }
}
