// =====================================================================
// ENF OcsFFT — Core / Capture / CaptureRecorder.cs
// ---------------------------------------------------------------------------
// Chunked recording loop shared by every capture path (Signal Lab record,
// later scope acquisitions). Keeps the loop OUT of UI code so it is
// unit-testable and identical everywhere.
//
// Honesty rules: a cancelled or exhausted recording simply stops — the
// capture keeps exactly the samples it really got (never padded, never
// invented), and the buffer's drop counters report anything lost.
// =====================================================================

using System;
using Enf.OcsFFT.Core.Signals;

namespace Enf.OcsFFT.Core.Capture
{
    public static class CaptureRecorder
    {
        private const int ChunkSize = 65536;

        /// <summary>
        /// Record up to <paramref name="sampleCount"/> samples from the
        /// source into the buffer, in bounded chunks. Stops early (and
        /// honestly) on cancellation or source exhaustion.
        /// </summary>
        /// <param name="source">Any sample source.</param>
        /// <param name="sampleCount">Requested sample count.</param>
        /// <param name="buffer">Destination (thread-safe CaptureBuffer).</param>
        /// <param name="progress">Optional callback: samples recorded so far.</param>
        /// <param name="shouldCancel">Optional predicate: return true to stop.</param>
        /// <returns>Actual number of samples recorded.</returns>
        public static long Record(ISampleSource source,
                                  long sampleCount,
                                  CaptureBuffer buffer,
                                  Action<long> progress,
                                  Func<bool> shouldCancel)
        {
            if (source == null) throw new ArgumentNullException("source");
            if (buffer == null) throw new ArgumentNullException("buffer");
            if (sampleCount < 0) throw new ArgumentOutOfRangeException("sampleCount");

            long done = 0;
            while (done < sampleCount)
            {
                if (shouldCancel != null && shouldCancel()) break;

                int requested = (int)Math.Min(ChunkSize, sampleCount - done);
                double[] chunk = source.Generate(requested);
                // R97 (S17a4-07, the adjudication): an empty chunk reads as
                // "source exhausted" — CORRECT for every finite source, and
                // ISampleSource carries no liveness signal (every user
                // today is finite or a simulator, his own note). The S5-01
                // class (a LIVE source's momentary empty tail ending the
                // recording early) needs a liveness signal of its own —
                // its own round if ever; the honest stop stays until then.
                if (chunk.Length == 0) break; // exhausted non-looping source

                buffer.Append(chunk);
                done += chunk.Length;

                if (progress != null) progress(done);

                if (chunk.Length < requested) break; // exhausted mid-chunk
            }
            return done;
        }
    }
}
