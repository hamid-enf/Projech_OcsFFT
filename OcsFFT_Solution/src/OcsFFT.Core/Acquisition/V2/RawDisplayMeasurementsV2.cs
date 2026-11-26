using System;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public readonly struct RawDisplayMeasurementV2
    {
        public readonly ulong Count,Missing;
        public readonly short Min,Max;
        public readonly double Mean,Rms;
        public RawDisplayMeasurementV2(ulong count,ulong missing,short min,short max,double mean,double rms)
        {Count=count;Missing=missing;Min=min;Max=max;Mean=mean;Rms=rms;}
    }
    public static class RawDisplayMeasurementsV2
    {
        /// <summary>Summarize already-reduced visible pixels. Missing samples
        /// are never treated as zero: mean/RMS cover present codes only, with
        /// Missing reporting incomplete coverage. Values are raw ADC codes,
        /// not calibrated volts. Input must not mutate during the call.</summary>
        public static bool TrySummarize(IRawDisplayFrameV2 frame,int channelIndex,out RawDisplayMeasurementV2 result)
        {
            result=default(RawDisplayMeasurementV2);
            if(frame==null || frame.Count<=0 || frame.Channels==null || frame.Buckets==null || channelIndex<0 ||
                channelIndex>=frame.Channels.Length || channelIndex>=frame.Buckets.Length)return false;
            var buckets=frame.Buckets[channelIndex];if(buckets==null || buckets.Length<frame.Count)return false;
            ulong total=0,missing=0;short min=short.MaxValue,max=short.MinValue;double sum=0,sq=0;ulong prevEnd=0;
            for(int i=0;i<frame.Count;i++)
            {
                var b=buckets[i];
                if(b.End<=b.First || (i>0 && prevEnd!=b.First) || b.Count<0 || (ulong)b.Count>b.End-b.First ||
                    (b.Count>0 && b.Min>b.Max))return false;
                ulong absent=b.End-b.First-(ulong)b.Count;
                if(total>ulong.MaxValue-(ulong)b.Count || missing>ulong.MaxValue-absent)return false;
                total+=(ulong)b.Count;missing+=absent;prevEnd=b.End;
                if(b.Count>0){if(b.Min<min)min=b.Min;if(b.Max>max)max=b.Max;sum+=b.Sum;sq+=b.SumSquares;}
            }
            if(total==0){result=new RawDisplayMeasurementV2(0,missing,0,0,double.NaN,double.NaN);return true;}
            result=new RawDisplayMeasurementV2(total,missing,min,max,sum/total,Math.Sqrt(sq/total));return true;
        }
    }
}
