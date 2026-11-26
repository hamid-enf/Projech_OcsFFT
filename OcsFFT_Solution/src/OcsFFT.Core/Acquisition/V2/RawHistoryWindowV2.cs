using System;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Integer-G navigation over a bounded retained interval. The
    /// caller obtains the retention bounds and sequence hints separately; these
    /// can be evicted before a subsequent query, which must expose missing data.
    /// Offsets are measured backward from the current live end, not a frozen
    /// bookmark. This class does not claim that retained bounds contain data.</summary>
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
    }
}
