using System;
using System.Buffers.Binary;

namespace Enf.OcsFFT.Core.Acquisition.V2
{
    /// <summary>Copies an already validated synchronous two-channel raw
    /// window into caller-owned reusable X/Y arrays. All points have the same
    /// G in both planes. Incomplete windows never produce a curve. Values are
    /// raw codes scaled to chart divisions, not calibrated volts. Single-owner
    /// arrays must not be modified while the UI renders them.</summary>
    public static class RawXyProjectionV2
    {
        public static bool TryBuild(RawSampleWindowV2 window,int xChannel,int yChannel,double divisor,double[] xs,double[] ys)
        {
            return TryBuild(window,xChannel,yChannel,divisor,0,divisor,0,xs,ys);
        }
        /// <summary>Independent raw-code divisors and display offsets in chart
        /// divisions. Positive offset moves the displayed trace upward. This
        /// does not calibrate raw codes to volts.</summary>
        public static bool TryBuild(RawSampleWindowV2 window,int xChannel,int yChannel,double xDivisor,double xOffset,
            double yDivisor,double yOffset,double[] xs,double[] ys)
        {
            if(window==null || window.Count<=0 || xs==null || ys==null || ReferenceEquals(xs,ys) || xs.Length!=window.Count || ys.Length!=window.Count ||
                xChannel<0 || yChannel<0 || xChannel>=window.ChannelCount || yChannel>=window.ChannelCount || xChannel==yChannel ||
                !(xDivisor>0) || double.IsInfinity(xDivisor) || !(yDivisor>0) || double.IsInfinity(yDivisor) ||
                double.IsNaN(xOffset) || double.IsInfinity(xOffset) || double.IsNaN(yOffset) || double.IsInfinity(yOffset))return false;
            double max=window.BytesPerSample==1 ? 128.0 : 32768.0;
            if(double.IsInfinity(max/xDivisor+Math.Abs(xOffset)) || double.IsInfinity(max/yDivisor+Math.Abs(yOffset)))return false;
            var x=window.GetPlane(xChannel);var y=window.GetPlane(yChannel);byte width=window.BytesPerSample;
            for(int i=0;i<window.Count;i++)
            {
                short xv=width==1 ? unchecked((sbyte)x[i]) : BinaryPrimitives.ReadInt16LittleEndian(x.Slice(i*2,2));
                short yv=width==1 ? unchecked((sbyte)y[i]) : BinaryPrimitives.ReadInt16LittleEndian(y.Slice(i*2,2));
                xs[i]=xv/xDivisor+xOffset;ys[i]=yv/yDivisor+yOffset;
            }
            return true;
        }
    }
}
