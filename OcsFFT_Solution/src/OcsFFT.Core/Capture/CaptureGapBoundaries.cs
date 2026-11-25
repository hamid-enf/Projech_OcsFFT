// =====================================================================
// ENF OcsFFT — Core / Capture / CaptureGapBoundaries.cs
// Map retained-file gap indices into a selected sample window. No missing
// samples, wall-clock timestamps or unreported gaps are reconstructed.
// =====================================================================
using System;
using System.Collections.Generic;
using System.IO;

namespace Enf.OcsFFT.Core.Capture
{
    public static class CaptureGapBoundaries
    {
        /// <summary>
        /// Validate a complete typed gap ledger and return distinct, strictly
        /// increasing indices inside [start, start + length), relative to
        /// start. An entry at either window edge has no pair of samples on
        /// both sides in this window and is omitted. Equal file indices are
        /// legal: their missing counts add, but they mark only one seam.
        /// A truncated ledger or recovered, checksum-unverified capture is
        /// refused. A missing/empty legacy ledger is NOT proof that the
        /// acquisition had no gaps. This method does not verify bytes or
        /// authenticate the header; callers must name their input's status.
        /// </summary>
        public static int[] ForWindow(CaptureData capture, long sampleCount, long start, int length)
        {
            if (capture == null) throw new ArgumentNullException("capture");
            if (sampleCount < 0 || sampleCount > CaptureFile.MaxSamples)
                throw new ArgumentOutOfRangeException("sampleCount");
            if (start < 0 || start > sampleCount) throw new ArgumentOutOfRangeException("start");
            if (length < 0 || (long)length > sampleCount - start)
                throw new ArgumentOutOfRangeException("length");
            if (capture.Samples != null && capture.Samples.LongLength != sampleCount)
                throw new InvalidDataException("Capture sample count does not match its loaded samples.");
            if (capture.Recovered)
                throw new InvalidDataException("Recovered samples are checksum-unverified; this file window cannot be analyzed as a verified capture.");
            if (capture.GapsTruncated)
                throw new InvalidDataException("The capture's gap ledger is truncated; later seam positions are unknown.");
            if (capture.GapsTotalMissing < 0)
                throw new InvalidDataException("Capture gap total must not be negative.");

            CaptureGap[] gaps = capture.Gaps;
            var mapped = new List<int>();
            long previous = -1, total = 0, end = start + length;
            if (gaps != null)
            {
                foreach (CaptureGap gap in gaps)
                {
                    if (gap == null || gap.Index < 0 || gap.Index > sampleCount || gap.Index < previous || gap.Missing <= 0)
                        throw new InvalidDataException("Capture gaps must be ordered, in the retained sample span, and have positive loss.");
                    if (gap.Missing > long.MaxValue - total)
                        throw new InvalidDataException("Capture gap total overflows Int64.");
                    total += gap.Missing;
                    if (gap.Index > start && gap.Index < end && gap.Index != previous)
                        mapped.Add((int)(gap.Index - start));
                    previous = gap.Index;
                }
            }
            if (total != capture.GapsTotalMissing)
                throw new InvalidDataException("Capture gap total disagrees with the complete ledger.");
            return mapped.ToArray();
        }
    }
}
