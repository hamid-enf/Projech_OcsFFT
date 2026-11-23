// Independent start/end conditions over decoded byte streams. This is a
// HOST-side decision over decoder events, never a board hardware trigger.
using System;
using System.Collections.Generic;

namespace Enf.OcsFFT.Core.Capture
{
    public sealed class ProtocolTriggerRangeResult
    {
        public ProtocolMatch Start;
        public ProtocolMatch End;
        public bool Interrupted;
        public bool Started { get { return Start != null; } }
        public bool Complete { get { return Start != null && (!RequiresEnd || End != null); } }
        public bool RequiresEnd;
    }

    public static class ProtocolTriggerRange
    {
        /// <summary>Use the same byte matcher as the decoder search for ANY
        /// active decoder's typed byte events. Each pattern stays inside its
        /// own source/lane/frame run; a start/end interval cannot cross a
        /// known digital gap. No end: start alone arms the remainder.</summary>
        public static ProtocolTriggerRangeResult First(EventDatabase database,
            ProtocolPattern start, ProtocolPattern end = null)
        {
            if (database == null) throw new ArgumentNullException("database");
            if (start == null) throw new ArgumentNullException("start");
            string problem = start.Validate();
            if (problem != null) throw new ArgumentException(problem, "start");
            if (end != null && (problem = end.Validate()) != null)
                throw new ArgumentException(problem, "end");
            var result = new ProtocolTriggerRangeResult { RequiresEnd = end != null };
            List<ProtocolMatch> starts = FindAcrossSources(database, start);
            if (starts.Count == 0) return result;
            if (end == null)
            {
                result.Start = starts[0];
                return result;
            }
            List<ProtocolMatch> ends = FindAcrossSources(database, end);
            foreach (ProtocolMatch candidate in starts)
            {
                // R749 (LA logic audit L3b): find the FIRST end that begins
                // after THIS candidate ends -- per candidate, by binary
                // search.
                //
                // The old shape advanced ONE `nextEnd` pointer across the
                // whole loop, on the assumption that `candidate.EndSeconds`
                // only grows. It does not: `starts` is sorted by START
                // time, and a later start can be a SHORTER match. That is
                // the normal case, not a corner: one-byte patterns on two
                // different sources have wildly different durations (a
                // 300-baud UART byte is 33 ms, a 1 MHz SPI byte is 8 us),
                // and FindAcrossSources merges every source into one list.
                //
                // Measured consequence: a long candidate swallowed a short
                // candidate's only legal end, and the short candidate --
                // which had a perfectly good start-then-end on the wire --
                // reported "armed but never completed". 1328 of 200000
                // random duration mixes disagreed with a brute-force
                // reference; with realistic decoder timings the mismatch
                // appears on the first two sources tried.
                //
                // Binary search is safe on `ends` because FindAcrossSources
                // sorts it by StartSeconds, and that ordering IS monotonic.
                int nextEnd = FirstEndAtOrAfter(ends, candidate.EndSeconds,
                    candidate.EndSeconds > candidate.StartSeconds);
                // R751 (LA logic audit L3b): walk the ends in order until one
                // does NOT cross a seam. `ends` is sorted by START, and a
                // match's END is NOT monotonic under that sort -- a slow
                // source's span (66.7 ms for two bytes at 300 baud) reaches
                // far past a fast source's (20 us at 1 MHz) that started
                // later. The old comment claimed "if the FIRST eligible end
                // crosses a seam, every later end crosses it too"; that is
                // the same false monotonicity that starved short starts.
                // Measured: 3800 of 300000 randomised mixes answered
                // "interrupted, no end" where a gap-free end existed inside
                // the very same capture.
                //
                // An end that crosses a seam is UNUSABLE for this candidate.
                // It is not evidence about any other end.
                bool crossedSeam = false;
                for (int e = nextEnd; e < ends.Count; e++)
                {
                    ProtocolMatch finish = ends[e];
                    if (database.HasDiscontinuity(candidate.StartSeconds, finish.EndSeconds, true))
                    {
                        crossedSeam = true;
                        continue;
                    }
                    result.Start = candidate;
                    result.End = finish;
                    result.Interrupted = false; // a later valid range can follow an earlier seam
                    return result;
                }
                if (crossedSeam) result.Interrupted = true;
                if (result.Start == null) result.Start = candidate;
            }
            return result; // started, but no valid end: previous capture remains untouched
        }

        /// <summary>Index of the first end eligible to close a start match that
        /// ends at <paramref name="startEnds"/>; <paramref name="ends"/> is
        /// sorted by StartSeconds (FindAcrossSources guarantees it).</summary>
        /// <param name="startSpans">True when the start match itself occupies a
        /// non-empty span [Start..End]. Then an end beginning EXACTLY at
        /// <paramref name="startEnds"/> is legal -- back-to-back decoded bytes
        /// share that edge, and the sibling DecodedIntervalGate accepts the
        /// same edge with an epsilon (its own comment: "A following byte may
        /// begin EXACTLY where the start byte ends"). This class used to reject
        /// it, so two implementations of one semantic disagreed on identical
        /// input. When the start match is a POINT event (null EndSeconds, so
        /// Start == End) a coincident end may be the very same event and stays
        /// ineligible -- the degenerate case the old `<=` was protecting.</param>
        private static int FirstEndAtOrAfter(List<ProtocolMatch> ends, double startEnds,
            bool startSpans)
        {
            int low = 0, high = ends.Count;
            while (low < high)
            {
                int mid = low + (high - low) / 2;
                double at = ends[mid].StartSeconds;
                if (startSpans ? at < startEnds : at <= startEnds) low = mid + 1;
                else high = mid;
            }
            return low;
        }

        private static List<ProtocolMatch> FindAcrossSources(EventDatabase database, ProtocolPattern pattern)
        {
            // A legacy unscoped matcher's foreign byte resets a rolling run.
            // Decode windows may interleave UART, SPI, I2C and parallel rows;
            // searching each source separately prevents another ACTIVE decoder
            // from hiding a match without allowing bytes from two sources to
            // combine into a phantom sequence. Never mutate the UI pattern.
            var found = new List<ProtocolMatch>();
            if (!string.IsNullOrEmpty(pattern.Source))
                found.AddRange(ProtocolMatcher.Find(database, pattern));
            else
                foreach (string source in database.Sources)
                    if (database.Query(DecodeEvents.Kind, source, null, null, null, null).Count > 0)
                        found.AddRange(ProtocolMatcher.Find(database,
                            new ProtocolPattern { Bytes = pattern.Bytes, Source = source }));
            found.Sort(delegate(ProtocolMatch a, ProtocolMatch b)
            { return a.StartSeconds.CompareTo(b.StartSeconds); });
            return found;
        }
    }
}
