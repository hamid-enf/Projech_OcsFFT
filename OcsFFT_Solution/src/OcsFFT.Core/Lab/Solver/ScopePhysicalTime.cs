using System;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Representation-scale endpoint comparisons. No fixed picosecond
    /// tolerance is allowed to silently widen a GHz or a short raw capture.</summary>
    internal static class ScopePhysicalTime
    {
        internal static double BoundaryTolerance(double a,double b)
        {
            if(!double.IsFinite(a)||!double.IsFinite(b)) throw new ArgumentException("Physical time boundaries must be finite.");
            double magnitude=Math.Max(Math.Abs(a),Math.Abs(b));
            double next=Math.BitIncrement(magnitude);
            double spacing=double.IsFinite(next)?next-magnitude:magnitude-Math.BitDecrement(magnitude);
            return spacing*4;
        }

        internal static bool AtOrAfter(double value,double boundary)
        {
            return value>=boundary||boundary-value<=BoundaryTolerance(value,boundary);
        }

        internal static bool AtOrBefore(double value,double boundary)
        {
            return value<=boundary||value-boundary<=BoundaryTolerance(value,boundary);
        }

        internal static double LowerSearchBoundary(double boundary)
        {
            for(int i=0;i<4;i++)
            {
                double next=Math.BitDecrement(boundary);
                if(!double.IsFinite(next)) break;
                boundary=next;
            }
            return boundary;
        }

        internal static double UpperSearchBoundary(double boundary)
        {
            for(int i=0;i<4;i++)
            {
                double next=Math.BitIncrement(boundary);
                if(!double.IsFinite(next)) break;
                boundary=next;
            }
            return boundary;
        }
    }
}
