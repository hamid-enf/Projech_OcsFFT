using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Storage;

namespace Enf.OcsFFT.Core.Devices
{
    /// <summary>
    /// Attach an ENFDEEP2 recorder to an ordered set of taps before their
    /// producer is started. The caller owns the recorder, taps and lifecycle;
    /// this helper does not start, stop, dispose, or claim physical delivery.
    /// Taps must be fresh: no frame may have arrived. No producer or
    /// concurrent sink mutation may run during attachment. This matters
    /// because replay into a file cannot be rolled back. If attachment fails,
    /// previously attached taps are detached, while the failing tap's
    /// pre-existing sink is left untouched. The caller must retire the file.
    /// </summary>
    public static class EarlyRecordAttachment
    {
        public static void AttachApproximate(IList<DeviceStreamSource> taps, DeepRecordStream recorder)
        {
            if (taps == null) throw new ArgumentNullException("taps");
            if (recorder == null) throw new ArgumentNullException("recorder");
            if (!recorder.ApproximateIndices) throw new ArgumentException("ENFDEEP2 recorder required.", "recorder");
            if (taps.Count != recorder.Channels || taps.Count == 0)
                throw new ArgumentException("Tap count must match recorder channels.", "taps");
            for (int i = 0; i < taps.Count; i++)
            {
                if (taps[i] == null) throw new ArgumentException("A tap is null.", "taps");
                if (taps[i].FramesReceived != 0)
                    throw new InvalidOperationException("Early recording requires fresh taps before the producer starts.");
                for (int j = 0; j < i; j++)
                    if (object.ReferenceEquals(taps[i], taps[j])) throw new ArgumentException("Taps must be distinct.", "taps");
            }
            int attached = 0;
            try
            {
                for (; attached < taps.Count; attached++)
                    taps[attached].SetApproximateRecordSink(recorder, attached);
            }
            catch
            {
                for (int i = attached - 1; i >= 0; i--) taps[i].SetRecordSink(null);
                throw;
            }
        }
    }
}
