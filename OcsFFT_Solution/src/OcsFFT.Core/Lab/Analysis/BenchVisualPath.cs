using System;
using System.Collections.Generic;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public readonly struct BenchVisualPathSample
    {
        public WireRoutePoint Position { get; }
        public WireRoutePoint UnitTangent { get; }
        public int SegmentIndex { get; }
        internal BenchVisualPathSample(WireRoutePoint position,WireRoutePoint tangent,int segment)
        {
            Position=position;
            UnitTangent=tangent;
            SegmentIndex=segment;
        }
    }

    /// <summary>Immutable geometric arc-length lookup, not an electrical wire
    /// model. Used only to put a symbolic arrow on an already rendered cable.</summary>
    public sealed class BenchVisualPath
    {
        public const int MaximumVertices=4096;
        private readonly WireRoutePoint[] _points;
        private readonly double[] _distance;
        public int VertexCount { get { return _points.Length; } }
        public WireRoutePoint Start { get { return _points[0]; } }
        public WireRoutePoint End { get { return _points[_points.Length-1]; } }
        public double LengthMetres { get { return _distance[_distance.Length-1]; } }
        public BenchVisualPath(IEnumerable<WireRoutePoint> points)
        {
            if(points==null) throw new ArgumentNullException(nameof(points));
            var retained=new List<WireRoutePoint>();
            int received=0;
            foreach(var point in points)
            {
                if(++received>MaximumVertices) throw new ArgumentException("Electrical visual route exceeds bounded vertex inventory.");
                foreach(double coordinate in new[]{point.X,point.Y,point.Z})
                    if(!double.IsFinite(coordinate)||Math.Abs(coordinate)>100)
                        throw new ArgumentException("Electrical visual route must be finite and inside the 100 m rendering envelope.");
                if(retained.Count==0||!retained[retained.Count-1].Equals(point)) retained.Add(point);
            }
            if(retained.Count<2) throw new ArgumentException("An electrical arrow path needs two distinct points.");
            _points=retained.ToArray();
            _distance=new double[_points.Length];
            for(int index=1;index<_points.Length;index++)
            {
                var a=_points[index-1];
                var b=_points[index];
                double length=Norm(b.X-a.X,b.Y-a.Y,b.Z-a.Z);
                double next=_distance[index-1]+length;
                if(!double.IsFinite(next)||next<=_distance[index-1])
                    throw new ArgumentException("Electrical visual route contains an unrepresentable cumulative segment.");
                _distance[index]=next;
            }
        }
        public BenchVisualPathSample Sample(double fraction)
        {
            if(!double.IsFinite(fraction)||fraction<0||fraction>1)
                throw new ArgumentException("Electrical path fraction must be finite and within 0..1.");
            double requested=fraction*LengthMetres;
            int low=1,high=_points.Length-1;
            while(low<high)
            {
                int middle=low+(high-low)/2;
                if(_distance[middle]<requested) low=middle+1;
                else high=middle;
            }
            int index=low;
            double segmentLength=_distance[index]-_distance[index-1];
            double local=Math.Max(0,Math.Min(1,(requested-_distance[index-1])/segmentLength));
            var a=_points[index-1];
            var b=_points[index];
            double dx=b.X-a.X,dy=b.Y-a.Y,dz=b.Z-a.Z;
            double length=Norm(dx,dy,dz);
            var tangent=new WireRoutePoint(dx/length,dy/length,dz/length);
            // Preserve exact endpoint witnesses at fractions zero and one.
            var position=fraction==0?_points[0]:fraction==1?_points[_points.Length-1]
                :new WireRoutePoint(a.X+local*dx,a.Y+local*dy,a.Z+local*dz);
            return new BenchVisualPathSample(position,tangent,index-1);
        }
        public WireRoutePoint[] CopyVertices()
        {
            return (WireRoutePoint[])_points.Clone();
        }
        private static double Norm(double x,double y,double z)
        {
            double scale=Math.Max(Math.Abs(x),Math.Max(Math.Abs(y),Math.Abs(z)));
            if(scale==0) return 0;
            x/=scale;
            y/=scale;
            z/=scale;
            return scale*Math.Sqrt(x*x+y*y+z*z);
        }
    }
}
