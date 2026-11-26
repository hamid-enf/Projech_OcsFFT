using System;
using System.Buffers.Binary;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>A zero-threshold, rising-edge phase estimate on two planes of
    /// the same validated contiguous window. Positive degrees mean channel B
    /// rises later than channel A. Phase is wrapped to [-180, 180). This is not
    /// a broadband, calibrated or noise-resistant phase measurement.</summary>
    public static class RawPhaseAnalysisV2
    {
        private struct Edges
        {
            public double First,Last,MinPeriod,MaxPeriod;
            public int Count;
        }
        private static Edges Find(ReadOnlySpan<byte> plane,byte width,int count,double threshold)
        {
            var e=new Edges {MinPeriod=double.PositiveInfinity};
            double previous=Value(plane,width,0);
            for(int i=1;i<count;i++)
            {
                double current=Value(plane,width,i);
                if(previous<threshold && current>=threshold)
                {
                    double edge=(i-1)+(threshold-previous)/(current-previous);
                    if(e.Count==0)e.First=edge;
                    else {double p=edge-e.Last;e.MinPeriod=Math.Min(e.MinPeriod,p);e.MaxPeriod=Math.Max(e.MaxPeriod,p);}
                    e.Last=edge;e.Count++;
                }
                previous=current;
            }
            return e;
        }
        private static short Value(ReadOnlySpan<byte> p,byte width,int i)
        {return width==1 ? unchecked((sbyte)p[i]) : BinaryPrimitives.ReadInt16LittleEndian(p.Slice(i*2,2));}
        public static bool TryMeasure(RawSampleWindowV2 window,int channelA,int channelB,double threshold,out double degrees)
        {
            degrees=double.NaN;
            if(window==null || window.Count<3 || channelA<0 || channelB<0 || channelA>=window.ChannelCount || channelB>=window.ChannelCount ||
                channelA==channelB || double.IsNaN(threshold) || double.IsInfinity(threshold))return false;
            Edges a=Find(window.GetPlane(channelA),window.BytesPerSample,window.Count,threshold);
            Edges b=Find(window.GetPlane(channelB),window.BytesPerSample,window.Count,threshold);
            // Two full rising-to-rising periods per channel are required.
            if(a.Count<3 || b.Count<3)return false;
            double pa=(a.Last-a.First)/(a.Count-1),pb=(b.Last-b.First)/(b.Count-1);
            if(!(pa>0) || !(pb>0) || Math.Abs(pa-pb)>0.02*Math.Max(pa,pb) ||
                a.MaxPeriod-a.MinPeriod>0.05*pa || b.MaxPeriod-b.MinPeriod>0.05*pb)return false;
            double period=(pa+pb)*0.5;
            double fraction=(b.First-a.First)/period;
            fraction-=Math.Floor(fraction+0.5);
            degrees=fraction*360.0;
            return true;
        }
    }
}
