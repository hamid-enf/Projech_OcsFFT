// =====================================================================
// ENF OcsFFT — Core / Signals / ScopeExport.cs
// ---------------------------------------------------------------------------
// Stage 4.9: data export for the OSCILLOSCOPE — the live rolling buffers,
// the last triggered window, or an opened capture as CSV (machine-readable
// table) and JSON (metadata + arrays). Same conventions as the FFT export
// (stage 5.5): CULTURE-INVARIANT (dot decimal), round-trippable "R"
// formatting, CRLF rows, STRINGS ONLY (no IO — the views own the dialogs,
// the tests own the verification).
//
// Multi-channel honesty rule: rolling buffers can hold DIFFERENT sample
// counts per channel (a serial-tap channel produces samples only as lines
// arrive). Channels are aligned BY THE END (the last exported row is the
// NEWEST sample of every channel) and the row count is the MINIMUM —
// nothing is padded or invented. JSON carries each channel's full_count
// so the alignment is visible after the fact.
//
// CSV: header `time_s` + `<name>_V` per channel; row i carries
// t0 + i/fs (t0 = the caller's window origin: 0 for rolling buffers,
// -pre/fs for a trigger-centred window).
//
// JSON: `enf-scope-export` version 1 — schema, created_utc, sample_rate,
// t0_s, source, channels[{name, full_count, samples[]}]. Unlike the
// house CONFIG writer's legacy bare NaN/Infinity literals, an exported
// JSON document must be valid for strict third-party JSON readers: reject
// non-finite emitted samples and origin before writing any bytes.
//
// R67 (S8-03 — the streaming twin): the string twins used to build the
// WHOLE document in memory (ToCsv reserved 32*rows*channels bytes of
// StringBuilder before writing a row — 320 MB at the 2ch x 5M bench —
// then ToString() doubled it; ToJson materialised a List per channel
// plus the final string). THE LAW: one implementation, two doors —
// WriteCsv/WriteJson stream row-by-row into the CALLER'S TextWriter
// (Core still owns no IO — the caller owns the stream), and the string
// twins DELEGATE through a StringWriter, so byte-identity is by
// construction. The optional progress callback fires every 1 Mi rows
// (the export's hint line, off the UI thread).
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Scope channel-data export (CSV + JSON).</summary>
    public static class ScopeExport
    {
        /// <summary>
        /// CSV table of the channels (END-aligned, min row count).
        /// Header: time_s,&lt;name&gt;_V per channel.
        /// R67: delegates through a StringWriter to the streaming twin —
        /// one implementation, byte-identical by construction.
        /// </summary>
        public static string ToCsv(double[][] channels, string[] channelNames,
            double sampleRateHz, double t0Seconds)
        {
            var sw = new StringWriter(CultureInfo.InvariantCulture);
            WriteCsv(sw, channels, channelNames, sampleRateHz, t0Seconds);
            return sw.ToString();
        }

        /// <summary>
        /// R67 (S8-03): the streaming CSV twin — writes row-by-row into the
        /// caller's TextWriter (never materialises the document; the 2ch x
        /// 5M export holds the caller's buffer, not 320 MB of StringBuilder).
        /// Byte-identical to ToCsv (the string twin delegates here). The
        /// optional progress callback fires every 1 Mi rows with the rows
        /// written so far.
        /// </summary>
        public static void WriteCsv(TextWriter writer, double[][] channels, string[] channelNames,
            double sampleRateHz, double t0Seconds, Action<long> progress = null)
        {
            WriteCsv(writer, channels, channelNames, sampleRateHz, t0Seconds, null, progress);
        }

        /// <summary>R667: the same table with each channel's UNIT in its
        /// header. The suffix used to be the literal "_V" for every
        /// channel, so a shunt channel the app prints as 0.100 A left the
        /// building labelled CH1_V with 0.1 under it — a silently wrong
        /// unit in the one artefact that outlives the screen. Callers that
        /// do not know a unit keep the old spelling by passing null.</summary>
        public static void WriteCsv(TextWriter writer, double[][] channels, string[] channelNames,
            double sampleRateHz, double t0Seconds, string[] channelUnits, Action<long> progress = null)
        {
            if (writer == null) throw new ArgumentNullException("writer");
            int rows = Validate(channels, channelNames, sampleRateHz);
            if (channelUnits != null && channelUnits.Length != channels.Length)
                throw new ArgumentException("Channel units must match the channels array.", "channelUnits");
            writer.Write("time_s");
            for (int c = 0; c < channels.Length; c++)
            {
                string unit = channelUnits != null && !string.IsNullOrWhiteSpace(channelUnits[c])
                    ? channelUnits[c].Trim() : "V";
                writer.Write(','); writer.Write(channelNames[c]); writer.Write("_" + unit);
            }
            writer.Write("\r\n");
            long doneR67 = 0;
            long nextProgressR67 = 1 << 20;
            for (int i = 0; i < rows; i++)
            {
                writer.Write(R(t0Seconds + i / sampleRateHz));
                for (int c = 0; c < channels.Length; c++)
                {
                    writer.Write(',');
                    writer.Write(R(channels[c][channels[c].Length - rows + i]));
                }
                writer.Write("\r\n");
                doneR67++;
                if (progress != null && doneR67 >= nextProgressR67)
                {
                    progress(doneR67);
                    nextProgressR67 += 1 << 20;
                }
            }
        }

        /// <summary>
        /// JSON document of the channels (END-aligned, min row count) with
        /// metadata; parseable with the app's own Json.Read.
        /// R67: delegates through a StringWriter to the streaming twin —
        /// one implementation, byte-identical by construction.
        /// </summary>
        public static string ToJson(double[][] channels, string[] channelNames,
            double sampleRateHz, double t0Seconds, string sourceDescription)
        {
            var sw = new StringWriter(CultureInfo.InvariantCulture);
            WriteJson(sw, channels, channelNames, sampleRateHz, t0Seconds, sourceDescription);
            return sw.ToString();
        }

        /// <summary>
        /// R67 (S8-03): the streaming JSON twin — the document is written
        /// straight into the caller's TextWriter, sample by sample (the old
        /// twin materialised a List per channel plus the final string —
        /// ~2x the payload in RAM before the first byte reached the disk).
        /// BYTE-IDENTICAL to the old ToJson: the same indented shape the
        /// house Json.Write emits for the same document (2-space indents,
        /// ": " after every key, LF between members and samples, the
        /// trailing newline) — the string twin delegates here, so the
        /// bytes never moved. The optional progress callback fires every
        /// 1 Mi samples with the samples written so far.
        /// </summary>
        public static void WriteJson(TextWriter writer, double[][] channels, string[] channelNames,
            double sampleRateHz, double t0Seconds, string sourceDescription, Action<long> progress = null)
        {
            WriteJson(writer, channels, channelNames, sampleRateHz, t0Seconds, sourceDescription, null, progress);
        }

        /// <summary>R667: the JSON document with each channel's UNIT. The
        /// document carried no unit at all, so a reader had to assume volts
        /// — and under a shunt it was wrong. A null array keeps the
        /// document byte-identical to the pre-R667 shape (no "unit" key),
        /// so existing readers and the pinned self-tests stay honest about
        /// what the writer actually knows.</summary>
        public static void WriteJson(TextWriter writer, double[][] channels, string[] channelNames,
            double sampleRateHz, double t0Seconds, string sourceDescription,
            string[] channelUnits, Action<long> progress = null)
        {
            if (writer == null) throw new ArgumentNullException("writer");
            int rows = Validate(channels, channelNames, sampleRateHz);
            if (channelUnits != null && channelUnits.Length != channels.Length)
                throw new ArgumentException("Channel units must match the channels array.", "channelUnits");
            RequireFiniteJsonNumbers(channels, t0Seconds); // no partial or non-standard JSON
            // The document's own head, at Json.Write's exact indentation.
            writer.Write('{');
            writer.Write('\n'); IndentR67(writer, 1);
            writer.Write("\"schema\": \"enf-scope-export\",");
            writer.Write('\n'); IndentR67(writer, 1);
            writer.Write("\"version\": 1,");
            writer.Write('\n'); IndentR67(writer, 1);
            // R75 (his bench — the console debt): the container comma the R67
            // streaming rewrite dropped; six sites, the parser died at the
            // first (his stack: line 4 byte 2, the "sample_rate" quote where
            // a comma belonged).
            writer.Write("\"created_utc\": "); writer.Write(JsonString(DateTime.UtcNow.ToString("o")));
            writer.Write(',');
            writer.Write('\n'); IndentR67(writer, 1);
            writer.Write("\"sample_rate\": "); writer.Write(Json.FormatDouble(sampleRateHz));
            writer.Write(',');
            writer.Write('\n'); IndentR67(writer, 1);
            writer.Write("\"t0_s\": "); writer.Write(Json.FormatDouble(t0Seconds));
            writer.Write(',');
            writer.Write('\n'); IndentR67(writer, 1);
            writer.Write("\"source\": "); writer.Write(JsonString(sourceDescription ?? ""));
            writer.Write(',');
            writer.Write('\n'); IndentR67(writer, 1);
            writer.Write("\"channels\": [");
            long doneR67 = 0;
            long nextProgressR67 = 1 << 20;
            for (int c = 0; c < channels.Length; c++)
            {
                if (c > 0) writer.Write(',');
                writer.Write('\n'); IndentR67(writer, 2);
                writer.Write('{');
                writer.Write('\n'); IndentR67(writer, 3);
                writer.Write("\"name\": "); writer.Write(JsonString(channelNames[c]));
                writer.Write(',');
                writer.Write('\n'); IndentR67(writer, 3);
                writer.Write("\"full_count\": ");
                writer.Write(channels[c].Length.ToString(CultureInfo.InvariantCulture));
                writer.Write(',');
                writer.Write('\n'); IndentR67(writer, 3);
                if (channelUnits != null)
                {
                    writer.Write("\"unit\": ");
                    writer.Write(JsonString(string.IsNullOrWhiteSpace(channelUnits[c]) ? "V" : channelUnits[c].Trim()));
                    writer.Write(',');
                    writer.Write('\n'); IndentR67(writer, 3);
                }
                writer.Write("\"samples\": [");
                for (int i = 0; i < rows; i++)
                {
                    if (i > 0) writer.Write(',');
                    writer.Write('\n'); IndentR67(writer, 4);
                    writer.Write(Json.FormatDouble(channels[c][channels[c].Length - rows + i]));
                    doneR67++;
                    if (progress != null && doneR67 >= nextProgressR67)
                    {
                        progress(doneR67);
                        nextProgressR67 += 1 << 20;
                    }
                }
                writer.Write('\n'); IndentR67(writer, 3);
                writer.Write(']');
                writer.Write('\n'); IndentR67(writer, 2);
                writer.Write('}');
            }
            writer.Write('\n'); IndentR67(writer, 1);
            writer.Write(']');
            writer.Write('\n'); IndentR67(writer, 0);
            writer.Write('}');
            writer.Write('\n');
        }

        /// <summary>Refuse non-standard JSON numbers before opening an export
        /// file or writing any bytes. Only the common END-aligned tail is
        /// emitted; a discarded prefix is not part of the JSON document.
        /// CSV/MAT retain their own gap representations.</summary>
        public static void RequireFiniteJsonNumbers(double[][] channels, double t0Seconds)
        {
            if (double.IsNaN(t0Seconds) || double.IsInfinity(t0Seconds))
                throw new ArgumentOutOfRangeException("t0Seconds", "JSON scope export needs a finite time origin.");
            int rows = RowCount(channels);
            if (rows == 0)
                throw new ArgumentException("JSON scope export needs at least one nonempty channel.", "channels");
            for (int c = 0; c < channels.Length; c++)
            {
                for (int i = channels[c].Length - rows; i < channels[c].Length; i++)
                {
                    double sample = channels[c][i];
                    if (double.IsNaN(sample) || double.IsInfinity(sample))
                        throw new ArgumentException("JSON scope export cannot represent a non-finite sample; use CSV/MAT or a finite window.", "channels");
                }
            }
        }

        /// <summary>The END-aligned row count (minimum channel length).</summary>
        public static int RowCount(double[][] channels)
        {
            if (channels == null || channels.Length == 0) return 0;
            int rows = int.MaxValue;
            for (int c = 0; c < channels.Length; c++)
            {
                if (channels[c] == null || channels[c].Length == 0) return 0;
                if (channels[c].Length < rows) rows = channels[c].Length;
            }
            return rows == int.MaxValue ? 0 : rows;
        }

        // ------------------------------------------------------------------
        // helpers
        // ------------------------------------------------------------------
        private static int Validate(double[][] channels, string[] names, double sampleRateHz)
        {
            if (channels == null || channels.Length == 0)
            {
                throw new ArgumentException("No channels to export.");
            }
            if (names == null || names.Length != channels.Length)
            {
                throw new ArgumentException("Channel names must match the channels array.");
            }
            NumericGuard.PositiveFinite(sampleRateHz, "sampleRateHz");
            for (int c = 0; c < channels.Length; c++)
            {
                if (channels[c] == null || channels[c].Length == 0)
                {
                    throw new ArgumentException("Channel " + (c + 1) + " carries no samples.");
                }
                if (string.IsNullOrWhiteSpace(names[c]))
                {
                    throw new ArgumentException("Channel " + (c + 1) + " has a blank name.");
                }
            }
            return RowCount(channels);
        }

        private static string R(double value)
        {
            return value.ToString("R", CultureInfo.InvariantCulture);
        }

        /// <summary>R67: Json.Write's indent, the TextWriter twin — 2 spaces
        /// per depth, so the streamed document keeps the house writer's
        /// exact bytes.</summary>
        private static void IndentR67(TextWriter writer, int depth)
        {
            for (int i = 0; i < depth; i++) writer.Write("  ");
        }

        /// <summary>R67: the streaming JSON twin's string escaper — the
        /// standard JSON escapes (backslash, quote, and every control char
        /// below 0x20 as a short escape or a 4-hex \\uXXXX), so the
        /// streamed document parses with the app's own Json.Read.</summary>
        private static string JsonString(string value)
        {
            var sb = new StringBuilder(value.Length + 2);
            sb.Append('"');
            for (int i = 0; i < value.Length; i++)
            {
                char c = value[i];
                if (c == '\\' || c == '"') { sb.Append('\\').Append(c); }
                else if (c == '\b') sb.Append("\\b");
                else if (c == '\f') sb.Append("\\f");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4", CultureInfo.InvariantCulture));
                else sb.Append(c);
            }
            sb.Append('"');
            return sb.ToString();
        }
    }
}
