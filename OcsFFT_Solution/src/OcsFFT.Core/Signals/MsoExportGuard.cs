// CAP-M2: conservative export policy for the aligned MSO view.
using System;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Checks only the MSO view's known UI export state. It does not
    /// establish continuity, synchronization or an atomic sample snapshot.</summary>
    public static class MsoExportGuard
    {
        /// <summary>Return a user-facing refusal, or null if this particular
        /// state can proceed. A nonzero segment-length marker represents a
        /// multi-burst attempt, not a reliable boundary on the aligned grid.
        /// It must not be flattened into an apparently continuous export.</summary>
        public static string RefusalReason(MixedCapture expected, MixedCapture current,
            int segmentLength, bool liveActive, bool capturing)
        {
            if (liveActive || capturing)
                return "Stop Live and wait for the current capture before exporting. No file was created.";
            if (expected == null || !object.ReferenceEquals(expected, current))
                return "The MSO capture changed while exporting. No file was created; try again.";
            if (segmentLength != 0)
                return "This MSO view may contain multi-burst boundaries that the aligned export cannot preserve. Export is blocked; no file was created. Use a single-burst capture or a seam-preserving recorder.";
            return null;
        }
    }
}
