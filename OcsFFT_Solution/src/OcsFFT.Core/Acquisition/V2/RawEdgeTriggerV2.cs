using System;
using System.Buffers.Binary;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public enum RawTriggerDirectionV2 { Rising, Falling }

    /// <summary>Find a threshold crossing within a validated,
    /// contiguous raw window. The returned integer G is a threshold-crossing
    /// sample, not a sub-sample timestamp. This stateless bounded
    /// search is not a hardware trigger, does not provide holdoff or hold-last,
    /// and cannot guarantee an event was observed outside this window.</summary>
    public static class RawEdgeTriggerV2
    {
        private static short Value(ReadOnlySpan<byte> p,byte width,int i)
        {return width==1 ? unchecked((sbyte)p[i]) : BinaryPrimitives.ReadInt16LittleEndian(p.Slice(i*2,2));}
        /// <summary>Find the latest confirmed edge in one contiguous window.
        /// For rising edges arm at or below level-hysteresis, note the first
        /// sample at/above level, and confirm at/above level+hysteresis; falling
        /// reverses the comparisons. A return to the arming boundary cancels a
        /// pending unconfirmed crossing. At zero hysteresis arming is strictly
        /// below/above level, preventing plateau-only edges. The result is the
        /// grid position of the threshold crossing, not the confirmation point.
        /// Search is stateless and never looks across a missing interval.</summary>
        public static bool TryFindLatest(RawSampleWindowV2 window,int channel,int threshold,int hysteresis,
            RawTriggerDirectionV2 direction,out ulong sample)
        {
            sample=0;
            if(window==null || window.Count<2 || channel<0 || channel>=window.ChannelCount || hysteresis<0 ||
                (direction!=RawTriggerDirectionV2.Rising && direction!=RawTriggerDirectionV2.Falling))return false;
            int min=window.BytesPerSample==1 ? sbyte.MinValue : short.MinValue;
            int max=window.BytesPerSample==1 ? sbyte.MaxValue : short.MaxValue;
            if(threshold<min || threshold>max || hysteresis>max-min ||
                threshold-hysteresis<min || threshold+hysteresis>max)return false;
            int low=threshold-hysteresis,high=threshold+hysteresis;
            bool rising=direction==RawTriggerDirectionV2.Rising,armed=false,pending=false,found=false;
            ulong candidate=0;var plane=window.GetPlane(channel);byte width=window.BytesPerSample;
            for(int i=0;i<window.Count;i++)
            {
                int value=Value(plane,width,i);
                bool arm=rising ? (hysteresis==0 ? value<threshold : value<=low) : (hysteresis==0 ? value>threshold : value>=high);
                if(!armed) {if(arm)armed=true;continue;}
                if(!pending && (rising ? value>=threshold : value<=threshold)) {candidate=window.First+(ulong)i;pending=true;}
                if(pending && (rising ? value>=high : value<=low))
                {sample=candidate;found=true;armed=false;pending=false;}
                else if(pending && arm)pending=false;
            }
            return found;
        }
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
