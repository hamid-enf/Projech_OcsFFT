// =====================================================================
// Display ordering for multi-lane decoder results. A decoder may append
// all MOSI rows before all MISO rows; insertion order is not time order.
// =====================================================================
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Signals.Decoders
{
    public static class DecoderDisplayOrder
    {
        /// <summary>Stable chronological order, preserving decoder order for
        /// simultaneous rows/cells. This makes display caps operate on time,
        /// rather than accidentally keeping just the last decoded lane.</summary>
        public static void SortChronologically(DecoderResult result)
        {
            if (result == null) return;
            Sort(result.Rows, delegate(DecoderRow row) { return row.StartSeconds; });
            Sort(result.Annotations, delegate(DecoderAnnotation ann) { return ann.StartSeconds; });
            Sort(result.BitAnnotations, delegate(DecoderAnnotation ann) { return ann.StartSeconds; });
        }

        /// <summary>Call after SortChronologically. The newest available
        /// records are retained; a producer may already have capped guides.</summary>
        public static bool KeepLatest(DecoderResult result, int count)
        {
            if (result == null) return false;
            count = Math.Max(0, count);
            bool rowsTrimmed = Trim(result.Rows, count);
            bool clipped = Trim(result.Annotations, count) || rowsTrimmed;
            // Bit cells outnumber words (up to 32 per word). Keep guides
            // aligned with the retained row timeline, not merely the last
            // count cells, while imposing a separate finite memory budget.
            // F-15: ONLY when rows were actually trimmed. When nothing was
            // dropped, a bit cell that starts before the first row (e.g. b7
            // of the word that opens the record) is legitimate and dropping
            // it produced a false "clipped" verdict on every live pass. And
            // the predicate is EndSeconds <= firstRow: a straddling cell is
            // still visible on the retained part of the timeline.
            if (rowsTrimmed && result.Rows.Count > 0)
            {
                double firstRow = result.Rows[0].StartSeconds;
                int before = result.BitAnnotations.Count;
                result.BitAnnotations.RemoveAll(a => a.EndSeconds <= firstRow);
                clipped = clipped || result.BitAnnotations.Count != before;
            }
            int guideCap = count > int.MaxValue / 32 ? int.MaxValue : count * 32;
            clipped = Trim(result.BitAnnotations, guideCap) || clipped;
            return clipped;
        }

        private static bool Trim<T>(List<T> list, int count)
        {
            if (list.Count <= count) return false;
            list.RemoveRange(0, list.Count - count);
            return true;
        }

        private static void Sort<T>(List<T> list, Func<T, double> time)
        {
            int n = list.Count;
            bool ordered = true;
            for (int i = 1; i < n; i++)
                if (time(list[i - 1]) > time(list[i])) { ordered = false; break; }
            if (ordered) return;
            var order = new int[n];
            for (int i = 0; i < n; i++) order[i] = i;
            Array.Sort(order, delegate(int a, int b)
            {
                int compare = time(list[a]).CompareTo(time(list[b]));
                return compare != 0 ? compare : a.CompareTo(b);
            });
            var sorted = new T[n];
            for (int i = 0; i < n; i++) sorted[i] = list[order[i]];
            list.Clear();
            list.AddRange(sorted);
        }
    }
}
