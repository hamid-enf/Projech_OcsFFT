using System;
using System.Buffers.Binary;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public readonly struct RawCursorResultV2
    {
        public readonly ulong A,B;
        public readonly short A0,A1,B0,B1;
        public readonly double DeltaSeconds;
        public RawCursorResultV2(ulong a,ulong b,short a0,short a1,short b0,short b1,double seconds)
        {A=a;B=b;A0=a0;A1=a1;B0=b0;B1=b1;DeltaSeconds=seconds;}
    }
    /// <summary>Numerical cursor endpoints on the raw grid. Both endpoints
    /// must still be retained and have two validated planes. Only endpoints
    /// are checked: data between them can contain gaps. The caller owns the
    /// sample window and must not concurrently use it. Values are raw codes,
    /// not calibrated volts. G positions stay integer until conversion of the
    /// elapsed delta to seconds.</summary>
    public static class RawCursorReadoutV2
    {
        private static short Value(RawSampleWindowV2 w,int channel)
        {
            var p=w.GetPlane(channel);
            return w.BytesPerSample==1 ? unchecked((sbyte)p[0]) : BinaryPrimitives.ReadInt16LittleEndian(p);
        }
        public static bool TryRead(RawSampleWindowV2 w,ulong firstSeq,ulong lastSeq,ulong a,ulong b,out RawCursorResultV2 result)
        {
            result=default(RawCursorResultV2);
            if(w==null || w.ChannelCount<2 || b<a || b==ulong.MaxValue || !w.TryRead(firstSeq,lastSeq,a,a+1))return false;
            short a0=Value(w,0),a1=Value(w,1);
            if(!w.TryRead(firstSeq,lastSeq,b,b+1))return false;
            result=new RawCursorResultV2(a,b,a0,a1,Value(w,0),Value(w,1),
                (double)(b-a)*w.RateDenominator/w.RateNumerator);
            return true;
        }
    }
}
