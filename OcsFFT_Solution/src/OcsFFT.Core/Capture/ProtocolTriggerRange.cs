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
            int nextEnd = 0;
            foreach (ProtocolMatch candidate in starts)
            {
                while (nextEnd < ends.Count && ends[nextEnd].StartSeconds <= candidate.EndSeconds)
                    nextEnd++;
                if (nextEnd < ends.Count)
                {
                    // Endpoints are time-sorted: if the FIRST eligible end
                    // crosses a seam, every later end crosses it too.
                    ProtocolMatch finish = ends[nextEnd];
                    if (database.HasDiscontinuity(candidate.StartSeconds, finish.EndSeconds, true))
                        result.Interrupted = true;
                    else
                    {
                        result.Start = candidate;
                        result.End = finish;
                        result.Interrupted = false; // a later valid range can follow an earlier seam
                        return result;
                    }
                }
                if (result.Start == null) result.Start = candidate;
            }
            return result; // started, but no valid end: previous capture remains untouched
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
