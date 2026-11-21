// A presentation filter for decoded values. It never edits raw samples or
// participates in Start/End matching: those decisions use the original stream.
using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Signals.Decoders;

namespace Enf.OcsFFT.Core.Capture
{
    public sealed class DecodedValueIgnoreFilter
    {
        private readonly HashSet<ulong> _values = new HashSet<ulong>();
        public bool IsEmpty { get { return _values.Count == 0; } }

        /// <summary>One explicitly typed value per line: Text:A,
        /// Decimal:65 or Hex:0x41. Text is one wire byte; numeric values
        /// can be wider (e.g. a parallel-bus word). A digit in Text is its wire character,
        /// never a numeric literal. Empty lines are allowed.</summary>
        public static DecodedValueIgnoreFilter Parse(string lines)
        {
            var filter = new DecodedValueIgnoreFilter();
            if (string.IsNullOrWhiteSpace(lines)) return filter;
            string[] entries = lines.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < entries.Length; i++)
            {
                string line = entries[i].TrimStart();
                if (string.IsNullOrWhiteSpace(line)) continue;
                int colon = line.IndexOf(':');
                if (colon < 1 || colon == line.Length - 1)
                    throw new ArgumentException("Ignore line " + (i + 1) + ": use Text:A, Decimal:65 or Hex:0x41.");
                string format = line.Substring(0, colon).Trim();
                string value = line.Substring(colon + 1);
                // Preserve a literal space as Text:  (two trailing spaces).
                if (!string.Equals(format, "Text", StringComparison.OrdinalIgnoreCase)) value = value.Trim();
                string kind = string.Equals(format, "Text", StringComparison.OrdinalIgnoreCase) ? "Text"
                    : string.Equals(format, "Decimal", StringComparison.OrdinalIgnoreCase) ? "Decimal"
                    : string.Equals(format, "Hex", StringComparison.OrdinalIgnoreCase) ? "Hex" : null;
                if (kind == null) throw new ArgumentException("Ignore line " + (i + 1) + ": unknown format.");
                DecodedGateCondition condition = DecodedGateCondition.Parse(value, kind);
                ulong number;
                if (condition.Bytes != null)
                {
                    if (condition.Bytes.Bytes.Length != 1)
                        throw new ArgumentException("Ignore line " + (i + 1) + ": Text must be one wire byte.");
                    number = condition.Bytes.Bytes[0];
                }
                else number = condition.Number.Value;
                filter._values.Add(number);
            }
            return filter;
        }

        /// <summary>Filter published decode results only, never matcher input or
        /// raw waveform. An annotation overlapping an ignored byte is hidden
        /// whole: showing part of an annotation as a verified frame would be
        /// less honest than leaving its neighbours alone.</summary>
        private sealed class RowIndex
        {
            public List<DecoderRow> Rows = new List<DecoderRow>();
            public double[] MaxEnd;
        }

        public int Apply(DecoderResult result)
        {
            if (IsEmpty || result == null || result.Error != null) return 0;
            var hidden = new List<DecoderRow>();
            foreach (DecoderRow row in result.Rows)
                if (row != null && Matches(row.Text, row.StartSeconds, row.EndSeconds)) hidden.Add(row);
            if (hidden.Count == 0)
            {
                // Some decoders emit an explicit numeric guide without a
                // corresponding row. Do not leak that value onto the chart.
                result.Annotations.RemoveAll(a => a != null && Matches(a.Label, a.StartSeconds, a.EndSeconds));
                result.BitAnnotations.RemoveAll(a => a != null && Matches(a.Label, a.StartSeconds, a.EndSeconds));
                return 0;
            }
            // Fast path for common byte/bit labels, and a per-lane interval
            // lookup for bit cells that contain only "0" or "1".
            var spans = new Dictionary<int, RowIndex>();
            foreach (DecoderRow row in hidden)
            {
                uint lanes = row.OwnedLaneMask;
                if (lanes == 0) lanes = row.Lane >= 0 && row.Lane < 32 ? 1u << row.Lane : 0;
                if (lanes == 0) AddHiddenSpan(spans, -1, row);
                else
                    for (int lane = 0; lane < 32; lane++)
                        if ((lanes & (1u << lane)) != 0) AddHiddenSpan(spans, lane, row);
            }
            foreach (RowIndex index in spans.Values)
            {
                index.Rows.Sort((a, b) => a.StartSeconds.CompareTo(b.StartSeconds));
                index.MaxEnd = new double[index.Rows.Count];
                for (int i = 0; i < index.Rows.Count; i++)
                    index.MaxEnd[i] = Math.Max(i == 0 ? double.NegativeInfinity : index.MaxEnd[i - 1],
                        index.Rows[i].EndSeconds);
            }
            var hiddenSet = new HashSet<DecoderRow>(hidden);
            result.Rows.RemoveAll(row => hiddenSet.Contains(row));
            result.Annotations.RemoveAll(a => Suppress(a, spans));
            result.BitAnnotations.RemoveAll(a => Suppress(a, spans));
            return hidden.Count;
        }

        private static void AddHiddenSpan(Dictionary<int, RowIndex> spans, int lane, DecoderRow row)
        {
            RowIndex index;
            if (!spans.TryGetValue(lane, out index))
                spans.Add(lane, index = new RowIndex());
            index.Rows.Add(row);
        }

        private bool Suppress(DecoderAnnotation a, Dictionary<int, RowIndex> spans)
        {
            if (a == null) return false;
            if (Matches(a.Label, a.StartSeconds, a.EndSeconds)) return true;
            RowIndex own, unknown;
            return (spans.TryGetValue(a.Lane, out own) && Intersects(a, own))
                || (spans.TryGetValue(-1, out unknown) && Intersects(a, unknown));
        }

        private static bool Intersects(DecoderAnnotation a, RowIndex index)
        {
            int lo = 0, hi = index.Rows.Count;
            while (lo < hi)
            {
                int mid = lo + ((hi - lo) >> 1);
                if (index.MaxEnd[mid] <= a.StartSeconds) lo = mid + 1;
                else hi = mid;
            }
            bool point = a.EndSeconds <= a.StartSeconds;
            for (int i = lo; i < index.Rows.Count
                && index.Rows[i].StartSeconds < (point ? a.StartSeconds + 1e-15 : a.EndSeconds); i++)
            {
                DecoderRow row = index.Rows[i];
                // Half-open intervals: sharing an endpoint does not own the
                // adjacent word's bit cell. Point labels belong to the row
                // beginning at that point, or containing it.
                if (point ? row.StartSeconds <= a.StartSeconds && row.EndSeconds > a.StartSeconds
                    : row.EndSeconds > a.StartSeconds)
                    return true;
            }
            return false;
        }

        /// <summary>Use the same first explicit 0xNN decoded-row token as
        /// the numeric gate. A number in a description is not a byte.</summary>
        public bool Matches(string label, double start, double end)
        {
            if (IsEmpty) return false;
            var entry = new CaptureEvent { Label = label, TimeSeconds = start, EndSeconds = end };
            ulong value;
            return DecodedGateCondition.TryReadNumber(entry, out value) && _values.Contains(value);
        }
    }
}
