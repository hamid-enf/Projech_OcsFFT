using System;
using System.Buffers.Binary;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Find the latest rising threshold crossing within a validated,
    /// contiguous raw window. The returned integer G is the first sample at or
    /// above threshold, not a sub-sample timestamp. This stateless bounded
    /// search is not a hardware trigger, does not provide hysteresis, holdoff,
    /// hold-last or guarantee an event was observed outside this window.</summary>
    public static class RawEdgeTriggerV2
    {
        private static short Value(ReadOnlySpan<byte> p,byte width,int i)
        {return width==1 ? unchecked((sbyte)p[i]) : BinaryPrimitives.ReadInt16LittleEndian(p.Slice(i*2,2));}
        public static bool TryFindLatest(RawSampleWindowV2 window,int channel,double threshold,out ulong sample)
        {
            sample=0;
            if(window==null || window.Count<2 || channel<0 || channel>=window.ChannelCount || double.IsNaN(threshold) || double.IsInfinity(threshold))return false;
            var p=window.GetPlane(channel);byte width=window.BytesPerSample;
            for(int i=window.Count-1;i>=1;i--)
                if(Value(p,width,i-1)<threshold && Value(p,width,i)>=threshold)
                {sample=window.First+(ulong)i;return true;}
            return false;
        }
    }
}
