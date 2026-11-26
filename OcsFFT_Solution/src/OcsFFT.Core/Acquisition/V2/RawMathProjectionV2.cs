using System;
using System.Buffers.Binary;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    public enum RawMathOperationV2 { Add, Subtract }
    /// <summary>Project a contiguous, synchronized raw window as CH0+CH1 or
    /// CH0-CH1 in caller-owned arrays. X is seconds relative to visibleFirst;
    /// Y is raw codes divided by divisor, not calibrated volts. It deliberately
    /// covers only this short raw window, not a full reduced display history.
    /// Any gaps must have been rejected by RawSampleWindowV2 first.</summary>
    public static class RawMathProjectionV2
    {
        private static short Value(ReadOnlySpan<byte> p,byte width,int i)
        {return width==1 ? unchecked((sbyte)p[i]) : BinaryPrimitives.ReadInt16LittleEndian(p.Slice(i*2,2));}
        public static bool TryBuild(RawSampleWindowV2 w,ulong visibleFirst,RawMathOperationV2 operation,double divisor,double[] xs,double[] ys)
        {
            if(w==null || w.Count<=0 || w.ChannelCount<2 || visibleFirst>w.First || w.First-visibleFirst>9007199254740992UL ||
                (operation!=RawMathOperationV2.Add && operation!=RawMathOperationV2.Subtract) || !(divisor>0) || double.IsInfinity(divisor) ||
                double.IsInfinity(65536.0/divisor) || xs==null || ys==null || ReferenceEquals(xs,ys) || xs.Length!=w.Count || ys.Length!=w.Count)return false;
            var a=w.GetPlane(0);var b=w.GetPlane(1);double dt=(double)w.RateDenominator/w.RateNumerator;
            double x=(double)(w.First-visibleFirst),previous=double.NegativeInfinity;
            for(int i=0;i<w.Count;i++)
            {
                double t=(x+i)*dt;
                if(double.IsInfinity(t) || double.IsNaN(t) || !(t>previous))return false;
                int av=Value(a,w.BytesPerSample,i),bv=Value(b,w.BytesPerSample,i);
                xs[i]=t;ys[i]=(operation==RawMathOperationV2.Add?av+bv:av-bv)/divisor;previous=t;
            }
            return true;
        }
    }
}
