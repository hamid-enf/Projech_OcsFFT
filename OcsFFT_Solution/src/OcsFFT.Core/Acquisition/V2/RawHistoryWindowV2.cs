using System;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Integer-G navigation over a bounded retained interval. The
    /// caller obtains the retention bounds and sequence hints separately; these
    /// can be evicted before a subsequent query, which must expose missing data.
    /// The live selector measures offsets from the current live end. The
    /// frozen selector uses captured bounds, not a retained snapshot. Neither
    /// claims that retained bounds contain data.</summary>
    public static class RawHistoryWindowV2
    {
        public static bool TrySelect(ulong earliest,ulong liveEnd,ulong offsetSamples,ulong windowSamples,out ulong first,out ulong end)
        {
            first=end=0;
            if(liveEnd<=earliest || windowSamples==0 || windowSamples>int.MaxValue || offsetSamples>=liveEnd-earliest)return false;
            end=liveEnd-offsetSamples;
            first=end-earliest>windowSamples ? end-windowSamples : earliest;
            return true;
        }
        /// <summary>Select relative to frozen retention bounds, while checking
        /// the current earliest retained G. Never silently slide a frozen start
        /// forward when retention expires. Bounds are still hints: eviction can
        /// race the later query, which must expose missing coverage.</summary>
        public static bool TrySelectFrozen(ulong capturedFirst,ulong capturedEnd,ulong currentFirst,ulong currentEnd,
            ulong offsetSamples,ulong windowSamples,out ulong first,out ulong end)
        {
            first=end=0;
            if(currentFirst>currentEnd || currentEnd<capturedEnd ||
                !TrySelect(capturedFirst,capturedEnd,offsetSamples,windowSamples,out first,out end) || first<currentFirst)
            {first=end=0;return false;}
            return true;
        }
    }
}
