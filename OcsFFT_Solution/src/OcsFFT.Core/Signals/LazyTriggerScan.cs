using System;
using System.Threading;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>
    /// R22/V2 S7-02: the big-file trigger-scan engine — ONE place that
    /// walks a disk-backed capture chunk-by-chunk through a stateful
    /// trigger, OFF the UI thread's back (the lazy open used to run this
    /// walk synchronously on the UI thread: a 500 M-sample file with no
    /// fire froze the window for the whole read, with no progress and no
    /// cancel).
    ///
    /// The engine is pure and caller-driven: the loader callback fetches
    /// a range (the UI wires it to CaptureFile.LoadRange), the engine
    /// feeds the trigger, honours the cancel BETWEEN chunks (a cancel
    /// costs at most one chunk of disk), reports progress at chunk
    /// granularity, and returns the REPORTED fire position — the R182
    /// law: the delayed-candidate triggers (HF reject, noise reject)
    /// fire at the crossing START, not at the confirming sample. The old
    /// lazy loop took the confirming index (t = start + i) and misplaced
    /// those windows by the reject width; the full-load path already
    /// carried the reported-position law — this engine gives the lazy
    /// path the same truth.
    /// </summary>
    public static class LazyTriggerScan
    {
        /// <summary>1 M samples per read — the lazy path's own old
        /// cadence, kept as ONE engine constant instead of a UI-thread
        /// loop local.</summary>
        public const long ChunkSamples = 1L << 20;

        /// <summary>
        /// Scan [0, count) through the trigger, one chunk at a time.
        /// Returns the reported fire position (>= 0); -1 no fire in the
        /// whole span; -2 cancelled between chunks; -3 the loader did not
        /// return exactly the requested in-range samples. A short or oversized
        /// chunk cannot be fed as if it were a complete claimed range.
        /// </summary>
        /// <param name="loadRange">Fetches [start, start+take) — the
        /// caller's disk law (clamping, sharing) lives there.</param>
        /// <param name="trigger">The stateful trigger; fed every sample
        /// in order, chunk boundaries are transparent to it.</param>
        /// <param name="count">The claimed sample count (the header is
        /// the truth — R21).</param>
        /// <param name="token">Checked between chunks; never inside the
        /// feed loop (a chunk is ~ms of work, and the trigger state must
        /// never be torn mid-chunk).</param>
        /// <param name="progress">Called after each FULLY consumed chunk
        /// with (scanned, count); the chunk a fire lands in is not
        /// reported (the delivery owns the final line).</param>
        public static long Run(Func<long, int, double[]> loadRange, IStreamTrigger trigger,
            long count, CancellationToken token, Action<long, long> progress)
        {
            if (loadRange == null) throw new ArgumentNullException("loadRange");
            if (trigger == null) throw new ArgumentNullException("trigger");
            if (count < 0) throw new ArgumentOutOfRangeException("count");
            long scanned = 0;
            while (scanned < count)
            {
                if (token.IsCancellationRequested) return -2;   // a newer owner took the screen
                int take = (int)Math.Min(ChunkSamples, count - scanned);
                double[] segment = loadRange(scanned, take);
                // Never trigger on bytes outside the claimed range, or on a
                // partial chunk whose requested tail was not actually read.
                if (segment == null || segment.Length != take) return -3;
                for (int i = 0; i < segment.Length; i++)
                {
                    long hit = trigger.Feed(scanned + i, segment[i]);
                    if (hit >= 0) return Math.Max(0, hit);   // the REPORTED position (R182)
                }
                scanned += segment.Length;
                if (progress != null) progress(scanned, count);
            }
            return -1;   // the whole claim walked, no fire
        }
    }
}
