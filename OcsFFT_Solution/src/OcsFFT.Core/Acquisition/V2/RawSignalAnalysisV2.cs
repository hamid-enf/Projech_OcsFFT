using System;
using System.Buffers.Binary;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public readonly struct RawCycleMeasurementV2
    {
        public readonly int CompleteCycles;
        public readonly double FrequencyHz,DutyPercent;
        public RawCycleMeasurementV2(int cycles,double frequency,double duty)
        {CompleteCycles=cycles;FrequencyHz=frequency;DutyPercent=duty;}
    }
    /// <summary>Threshold-crossing analysis of one already validated,
    /// contiguous raw window. Rising and falling crossings are linearly
    /// interpolated, and only complete rising-to-rising cycles contribute.
    /// Missing samples must be rejected by RawSampleWindowV2 before calling.
    /// Raw threshold and rates are not calibrated physical measurements;
    /// noise, aliasing and short windows can make the result unrepresentative.
    /// One owner per window, no allocations, O(window samples).</summary>
    public static class RawSignalAnalysisV2
    {
        public static bool TryMeasure(RawSampleWindowV2 window,int channel,double threshold,out RawCycleMeasurementV2 result)
        {
            result=default(RawCycleMeasurementV2);
            if(window==null || window.Count<2 || channel<0 || channel>=window.ChannelCount || double.IsNaN(threshold) || double.IsInfinity(threshold))return false;
            ReadOnlySpan<byte> p=window.GetPlane(channel);byte width=window.BytesPerSample;
            double previous=Value(p,0,width),firstRise=0,lastRise=0,highStart=0,cycleHigh=0,allHigh=0;
            bool started=false,high=false;int cycles=0;
            for(int i=1;i<window.Count;i++)
            {
                double current=Value(p,i,width);
                bool rising=previous<threshold && current>=threshold;
                bool falling=previous>=threshold && current<threshold;
                if(rising || falling)
                {
                    double edge=(i-1)+(threshold-previous)/(current-previous);
                    if(rising)
                    {
                        if(!started) {started=true;firstRise=edge;}
                        else {cycles++;allHigh+=cycleHigh;cycleHigh=0;}
                        lastRise=edge;highStart=edge;high=true;
                    }
                    else if(started && high) {cycleHigh+=edge-highStart;high=false;}
                }
                previous=current;
            }
            if(cycles==0){result=new RawCycleMeasurementV2(0,double.NaN,double.NaN);return true;}
            double span=lastRise-firstRise;
            if(!(span>0))return false;
            double rate=(double)window.RateNumerator/window.RateDenominator;
            result=new RawCycleMeasurementV2(cycles,cycles*rate/span,100.0*allHigh/span);
            return true;
        }
        private static short Value(ReadOnlySpan<byte> p,int i,byte width)
        {return width==1 ? unchecked((sbyte)p[i]) : BinaryPrimitives.ReadInt16LittleEndian(p.Slice(i*2,2));}
    }
}
