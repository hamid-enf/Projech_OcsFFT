using System;
using System.Collections.Generic;
namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class CableGeometry
    {
        public static BenchCablePoint Add(BenchCablePoint a,BenchCablePoint b)
        {
            return new BenchCablePoint(a.X+b.X,a.Y+b.Y,a.Z+b.Z);
        }
        public static BenchCablePoint Subtract(BenchCablePoint a,BenchCablePoint b)
        {
            return new BenchCablePoint(a.X-b.X,a.Y-b.Y,a.Z-b.Z);
        }
        public static BenchCablePoint Scale(BenchCablePoint p,double factor)
        {
            return new BenchCablePoint(p.X*factor,p.Y*factor,p.Z*factor);
        }
        public static double Dot(BenchCablePoint a,BenchCablePoint b)
        {
            return a.X*b.X+a.Y*b.Y+a.Z*b.Z;
        }
        public static BenchCablePoint Cross(BenchCablePoint a,BenchCablePoint b)
        {
            return new BenchCablePoint(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
        }
        public static double Length(BenchCablePoint p)
        {
            return Math.Sqrt(Dot(p,p));
        }
        public static double Distance(BenchCablePoint a,BenchCablePoint b)
        {
            return Length(Subtract(a,b));
        }
        public static BenchCablePoint Unit(BenchCablePoint p)
        {
            double length=Length(p);
            if(!double.IsFinite(length)||length<1e-12)
                throw new ArgumentException("A cable direction needs a nonzero finite segment.");
            return Scale(p,1/length);
        }
        public static BenchCablePoint Interpolate(BenchCablePoint a,BenchCablePoint b,double fraction)
        {
            return Add(a,Scale(Subtract(b,a),fraction));
        }
        public static void ValidatePoint(BenchCablePoint p)
        {
            if(!double.IsFinite(p.X)||!double.IsFinite(p.Y)||!double.IsFinite(p.Z)
                ||Math.Abs(p.X)>10||Math.Abs(p.Y)>10||Math.Abs(p.Z)>10)
                throw new ArgumentException("Cable geometry needs finite coordinates within +/-10 metres.");
        }
        public static List<BenchCablePoint> Snapshot(IReadOnlyList<BenchCablePoint> points,int maximum=10000)
        {
            if(points==null||points.Count<2||points.Count>maximum)
                throw new ArgumentException("Cable geometry needs 2.."+maximum+" vertices.");
            var copy=new List<BenchCablePoint>(points.Count);
            foreach(var p in points)
            {
                ValidatePoint(p);
                copy.Add(p);
            }
            return copy;
        }
        public static double PolylineLength(IReadOnlyList<BenchCablePoint> points)
        {
            double length=0;
            for(int i=1;i<points.Count;i++)
                length+=Distance(points[i-1],points[i]);
            return length;
        }
        public static double Turn(BenchCablePoint before,BenchCablePoint vertex,BenchCablePoint after)
        {
            var incoming=Unit(Subtract(vertex,before));
            var outgoing=Unit(Subtract(after,vertex));
            return Math.Atan2(Length(Cross(incoming,outgoing)),Math.Clamp(Dot(incoming,outgoing),-1,1));
        }
        public static double Circumradius(BenchCablePoint a,BenchCablePoint b,BenchCablePoint c)
        {
            var u=Subtract(b,a);
            var v=Subtract(c,b);
            double la=Length(u),lb=Length(v);
            if(la<1e-12||lb<1e-12)
                return double.NaN;
            double twiceArea=Length(Cross(u,v));
            if(twiceArea<1e-12*la*lb)
                return Dot(u,v)>=0?double.PositiveInfinity:0;
            return la*lb*Distance(a,c)/(2*twiceArea);
        }
        public static List<BenchCablePoint> WithoutConsecutiveDuplicates(IReadOnlyList<BenchCablePoint> points)
        {
            var result=new List<BenchCablePoint>();
            foreach(var p in points)
            {
                if(result.Count==0||Distance(result[result.Count-1],p)>1e-12)
                    result.Add(p);
            }
            return result;
        }
    }
}
