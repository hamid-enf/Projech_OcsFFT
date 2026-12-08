// =====================================================================
// ENF OcsFFT — Core / Signals / Decoders / ProtocolTrigger.cs
// ---------------------------------------------------------------------------
// R158 (his plan: «روی لاجیک می‌تونیم همه رو تست بزنیم … دیکودرها، انکودرها،
// موتورها»). A capture is a haystack; the decode is the index. This finds
// the FIRST instant where a DECODED EVENT matches a filter — so a bench
// session can say "take me to the moment address 0x50 was written" instead
// of hunting through the table.
//
// Honest scope, stated where it is used: this is a POST-CAPTURE arm. The
// record is already in memory, so the match is arithmetic, not a hardware
// trigger — no pre-trigger depth is lost, nothing is claimed about the
// board's own trigger unit.
// =====================================================================

using System;
using System.Collections.Generic;
using System.Globalization;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    /// <summary>The first decoded event that matched, and where it sits.</summary>
    public sealed class ProtocolHit
    {
        public bool Found;
        public int Sample;
        public double Seconds;
        public string Kind = "";
        public string Text = "";
        public int Lane = -1;
        /// <summary>How many rows matched in the whole capture (so "1 of 12"
        /// can be shown instead of pretending the first is the only one).</summary>
        public int Total;

        public override string ToString()
        {
            return Found
                ? Kind + " \"" + Text + "\" at " + Seconds.ToString("0.######", CultureInfo.InvariantCulture)
                  + " s (" + (Total > 1 ? "1 of " + Total : "the only match") + ")"
                : "no match";
        }
    }

    /// <summary>Filter + find, over a decoded capture.</summary>
    public static class ProtocolTrigger
    {
        /// <summary>Find the earliest decoded row whose kind OR text contains
        /// <paramref name="filter"/> (case-insensitive). An empty filter
        /// matches the first row of any kind. The decoder is the SAME
        /// instance the window runs — the trigger can never disagree with
        /// the table beside it.</summary>
        public static ProtocolHit First(LogicCapture capture, IDecoder decoder,
            DecoderConfig config, string filter)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (decoder == null) throw new ArgumentNullException("decoder");
            var hit = new ProtocolHit();
            DecoderResult result = decoder.Decode(capture, config ?? new DecoderConfig());
            // MIN-7 (V2 LA audit): subtractive seam law at the trigger
            // boundary as well — never match on a row stitched across a gap.
            SeamSafeRows.Enforce(capture, result);
            if (result.Error != null) return hit;
            string needle = (filter ?? "").Trim();
            DecoderRow best = null;
            foreach (DecoderRow row in result.Rows)
            {
                if (row == null || double.IsNaN(row.StartSeconds) || double.IsInfinity(row.StartSeconds)) continue;
                bool matches = needle.Length == 0
                    || row.Kind.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0
                    || row.Text.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!matches) continue;
                hit.Total++;
                if (best == null || row.StartSeconds < best.StartSeconds) best = row;
            }
            if (best == null) return hit;
            hit.Found = true;
            hit.Seconds = best.StartSeconds;
            hit.Kind = best.Kind;
            hit.Text = best.Text;
            hit.Lane = best.Lane;
            hit.Sample = NearestSample(best.StartSeconds, capture.SampleRateHz);
            return hit;
        }

        /// <summary>Every match, in time order (the found list the UI walks
        /// with "next match").</summary>
        public static List<ProtocolHit> All(LogicCapture capture, IDecoder decoder,
            DecoderConfig config, string filter)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (decoder == null) throw new ArgumentNullException("decoder");
            var hits = new List<ProtocolHit>();
            DecoderResult result = decoder.Decode(capture, config ?? new DecoderConfig());
            // MIN-7 (V2 LA audit): same subtractive seam law as First().
            SeamSafeRows.Enforce(capture, result);
            if (result.Error != null) return hits;
            string needle = (filter ?? "").Trim();
            foreach (DecoderRow row in result.Rows)
            {
                if (row == null || double.IsNaN(row.StartSeconds) || double.IsInfinity(row.StartSeconds)) continue;
                bool matches = needle.Length == 0
                    || row.Kind.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0
                    || row.Text.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
                if (!matches) continue;
                var hit = new ProtocolHit
                {
                    Found = true, Seconds = row.StartSeconds, Kind = row.Kind,
                    Text = row.Text, Lane = row.Lane
                };
                hit.Sample = NearestSample(row.StartSeconds, capture.SampleRateHz);
                hits.Add(hit);
            }
            hits.Sort(delegate(ProtocolHit a, ProtocolHit b) { return a.Seconds.CompareTo(b.Seconds); });
            for (int i = 0; i < hits.Count; i++) hits[i].Total = hits.Count;
            return hits;
        }

        // Rows carry seconds; for sample-grid timestamps the division and
        // multiplication are not always bit-exact (21/fs * fs may be just
        // below 21). Nearest-index conversion restores the observed grid; it
        // does not infer a new protocol edge or change the row's timestamp.
        private static int NearestSample(double seconds, double sampleRateHz)
        {
            double sample = seconds * sampleRateHz;
            if (sample <= 0.0) return 0;
            if (sample >= int.MaxValue) return int.MaxValue;
            return (int)Math.Floor(sample + 0.5);
        }
    }
}
