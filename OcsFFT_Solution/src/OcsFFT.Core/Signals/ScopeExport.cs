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
// t0_s, source, channels[{name, full_count, samples[]}].
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Scope channel-data export (CSV + JSON).</summary>
    public static class ScopeExport
    {
        /// <summary>
        /// CSV table of the channels (END-aligned, min row count).
        /// Header: time_s,&lt;name&gt;_V per channel.
        /// </summary>
        public static string ToCsv(double[][] channels, string[] channelNames,
            double sampleRateHz, double t0Seconds)
        {
            int rows = Validate(channels, channelNames, sampleRateHz);
            var sb = new StringBuilder(32 * rows * channels.Length + 64);
            sb.Append("time_s");
            for (int c = 0; c < channels.Length; c++)
            {
                sb.Append(',').Append(channelNames[c]).Append("_V");
            }
            sb.Append("\r\n");
            for (int i = 0; i < rows; i++)
            {
                sb.Append(R(t0Seconds + i / sampleRateHz));
                for (int c = 0; c < channels.Length; c++)
                {
                    sb.Append(',').Append(R(channels[c][channels[c].Length - rows + i]));
                }
                sb.Append("\r\n");
            }
            return sb.ToString();
        }

        /// <summary>
        /// JSON document of the channels (END-aligned, min row count) with
        /// metadata; parseable with the app's own Json.Read.
        /// </summary>
        public static string ToJson(double[][] channels, string[] channelNames,
            double sampleRateHz, double t0Seconds, string sourceDescription)
        {
            int rows = Validate(channels, channelNames, sampleRateHz);
            var channelObjects = new List<object>(channels.Length);
            for (int c = 0; c < channels.Length; c++)
            {
                var samples = new List<double>(rows);
                for (int i = 0; i < rows; i++)
                {
                    samples.Add(channels[c][channels[c].Length - rows + i]);
                }
                channelObjects.Add(new Dictionary<string, object>
                {
                    { "name", channelNames[c] },
                    { "full_count", (long)channels[c].Length },
                    { "samples", samples }
                });
            }
            var document = new Dictionary<string, object>
            {
                { "schema", "enf-scope-export" },
                { "version", 1 },
                { "created_utc", DateTime.UtcNow.ToString("o") },
                { "sample_rate", sampleRateHz },
                { "t0_s", t0Seconds },
                { "source", sourceDescription ?? "" },
                { "channels", channelObjects }
            };
            return Json.Write(document);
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
            if (sampleRateHz <= 0)
            {
                throw new ArgumentOutOfRangeException("sampleRateHz");
            }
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
    }
}
