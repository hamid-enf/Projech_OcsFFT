using System;
using System.Threading;

namespace Enf.OcsFFT.Core.Signals
{
    /// <summary>Full-rate reference's first reported trigger position.
    /// The caller owns scheduling and the immutable sample/ledger snapshot;
    /// this engine only walks it and checks cancellation throughout.</summary>
    public static class ReferenceTriggerScan
    {
        public static long FirstHit(double[] samples, IStreamTrigger trigger,
            int[] seams, CancellationToken cancellation)
        {
            if (samples == null) throw new ArgumentNullException("samples");
            if (trigger == null) throw new ArgumentNullException("trigger");
            cancellation.ThrowIfCancellationRequested();
            var segmented = new SegmentedTrigger(trigger, samples.LongLength, seams);
            for (int i = 0; i < samples.Length; i++)
            {
                if ((i & 4095) == 0) cancellation.ThrowIfCancellationRequested();
                long hit = segmented.Feed(i, samples[i]);
                if (hit >= 0)
                {
                    cancellation.ThrowIfCancellationRequested();
                    return hit; // the reported crossing, not a delayed confirmation sample
                }
            }
            cancellation.ThrowIfCancellationRequested();
            return -1;
        }
    }
}
