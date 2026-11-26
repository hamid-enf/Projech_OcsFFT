using System;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public struct PixelEnvelopeV2
    {
        public ulong FirstSample, EndSample;
        public double Min, Max, Mean;
        public long RawSum;
        public ulong RawSumSquares;
    }
    /// <summary>Frame-local exact pixel summaries from a prebuilt raw index.
    /// Calibrates only pixel results, never the sample stream. Caller pins the
    /// frame throughout build and query and supplies reusable output memory.
    /// Not yet a WPF renderer, cross-segment assembler or physical-time axis.</summary>
    public static class RawPixelEnvelopeV2
    {
        public static bool TryBuild(RawEnvelopeIndexV2 index, FrameV2 frame, ReadOnlySpan<byte> payload,
            ulong first, ulong end, double slope, double offset, Span<PixelEnvelopeV2> output, out int written)
        {
            written=0;
            if(index==null || output.Length==0 || end<=first || first<frame.FirstSample ||
                frame.IsGap || frame.Count==0 || end-first>int.MaxValue || frame.FirstSample>ulong.MaxValue-frame.Count || end>frame.FirstSample+frame.Count ||
                double.IsNaN(slope) || double.IsInfinity(slope) || double.IsNaN(offset) || double.IsInfinity(offset)) return false;
            int samples=checked((int)(end-first));
            int pixels=Math.Min(samples,output.Length);
            for(int i=0;i<pixels;i++)
            {
                ulong a=first+(ulong)((long)samples*i/pixels);
                ulong b=first+(ulong)((long)samples*(i+1)/pixels);
                RawBlockStatsV2 s;
                if(!index.TryQuery(frame,payload,a,b,out s)) return false;
                double lo=s.Min*slope+offset, hi=s.Max*slope+offset;
                double mean=((double)s.Sum/s.Count)*slope+offset;
                if(double.IsNaN(lo) || double.IsInfinity(lo) || double.IsNaN(hi) || double.IsInfinity(hi)
                    || double.IsNaN(mean) || double.IsInfinity(mean)) return false;
                if(lo>hi) { double tmp=lo;lo=hi;hi=tmp; }
                output[i]=new PixelEnvelopeV2 { FirstSample=a, EndSample=b, Min=lo, Max=hi, Mean=mean,
                    RawSum=s.Sum, RawSumSquares=s.SumSquares };
            }
            written=pixels;
            return true;
        }
    }
}
