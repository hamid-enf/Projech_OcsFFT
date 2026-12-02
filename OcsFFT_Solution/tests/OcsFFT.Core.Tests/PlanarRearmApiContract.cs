using System;
using Enf.OcsFFT.Core.Acquisition;

namespace Enf.OcsFFT.Core.Tests
{
    // This is deliberately compiled in the separate test assembly, not in
    // Core: it catches inaccessible members in the same call shape as App.
    internal static class PlanarRearmApiContract
    {
        internal static long Rearm(PlanarLiveSession session,
            PlanarChannelStreamSource[] sources, double rate)
        {
            PlanarStoreSnapshot boundary = session.Store.CaptureSnapshot();
            return PlanarAdvancedTriggerRunner.RearmAtPublishedTail(session, sources, rate, boundary);
        }

        internal static bool Verify()
        {
            var a = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            var b = new PlanarAcquisitionStore(1, SampleCodeFormat.Int16, 65536, null);
            var original = a.CaptureSnapshot();
            bool same = original.HasSameStoreGeneration(a.CaptureSnapshot());
            bool foreign = !original.HasSameStoreGeneration(b.CaptureSnapshot());
            a.Reset(true);
            bool reset = !original.HasSameStoreGeneration(a.CaptureSnapshot());
            bool nullRefused = false;
            try { PlanarAdvancedTriggerRunner.RearmAtPublishedTail(null, null, 1, original); }
            catch (ArgumentNullException) { nullRefused = true; }
            return same && foreign && reset && nullRefused;
        }
    }
}
