using System;
using Enf.OcsFFT.Core.Acquisition;
using Enf.OcsFFT.Core.Signals;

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

        internal static long FeedAc(PlanarLiveSession session, PlanarChannelStreamSource[] sources,
            IStreamTrigger trigger, PlanarAdvancedTriggerCapture capture, PlanarStoreSnapshot boundary,
            double rate, out long observedMatches)
        {
            return PlanarAdvancedTriggerRunner.FeedPacedRearm(session, sources, trigger, 0, -1, capture,
                rate, boundary, null, out observedMatches);
        }

        internal static long RecoverGap(PlanarLiveSession session, PlanarChannelStreamSource[] sources,
            PlanarAdvancedTriggerCapture capture, PlanarStoreSnapshot boundary, double rate)
        {
            return PlanarAdvancedTriggerRunner.RecoverPacedRearmGap(session, sources, capture, rate, boundary);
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
            var rate = new PlanarOutputRateEstimate();
            bool rateAccessible = rate.Add(6, 3, 2) == 3;
            var progress = new PlanarIngressProgressMonitor();
            var run = new object(); double age;
            bool progressAccessible = !progress.Observe(run, 1, 0, 3000000, out age)
                && progress.Observe(run, 1, 3000, 3000000, out age);
            return same && foreign && reset && nullRefused && rateAccessible && progressAccessible;
        }
    }
}
