using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Media3D;

namespace Enf.OcsFFT.App.Lab
{
    /// <summary>
    /// Bounded nearest-surface queries for production mesh evidence. Comparing
    /// only vertices incorrectly rejects a cylindrical exterior whose renderer
    /// changes the phase of its world-axis tessellation at a new heading.
    /// Triangle distances retain sensitivity to a displaced label or lead.
    /// </summary>
    internal sealed class PackageTriangleSurface
    {
        private sealed class Face
        {
            internal Point3D A,B,C;
            internal Rect3D Bounds;
            internal Point3D Centre;
        }
        private sealed class Node
        {
            internal Rect3D Bounds;
            internal Node Left,Right;
            internal Face[] Faces;
        }
        private readonly Node _root;
        internal PackageTriangleSurface(IReadOnlyList<Point3D> points,IReadOnlyList<int> indices)
        {
            if(points==null) throw new ArgumentNullException(nameof(points));
            if(indices==null) throw new ArgumentNullException(nameof(indices));
            if(indices.Count==0||indices.Count%3!=0)
                throw new ArgumentException("A complete actual triangle inventory is required.");
            foreach(var point in points)
                if(!Finite(point)) throw new ArgumentException("Surface vertices must be finite.");
            var faces=new List<Face>();
            for(int index=0;index<indices.Count;index+=3)
            {
                int ia=indices[index],ib=indices[index+1],ic=indices[index+2];
                if(ia<0||ib<0||ic<0||ia>=points.Count||ib>=points.Count||ic>=points.Count)
                    throw new ArgumentException("Surface index references an absent vertex.");
                var a=points[ia];var b=points[ib];var c=points[ic];
                var bounds=Rect3D.Empty;
                bounds.Union(a);bounds.Union(b);bounds.Union(c);
                faces.Add(new Face {A=a,B=b,C=c,Bounds=bounds,
                    Centre=new Point3D(a.X/3+b.X/3+c.X/3,a.Y/3+b.Y/3+c.Y/3,a.Z/3+b.Z/3+c.Z/3)});
            }
            _root=Build(faces.ToArray());
        }
        internal double Distance(Point3D point,double maximum)
        {
            if(!Finite(point)||!double.IsFinite(maximum)||maximum<0)
                throw new ArgumentException("Finite point and nonnegative bounded search distance required.");
            double best=maximum*maximum;
            bool found=false;
            Query(_root,point,ref best,ref found);
            return found?Math.Sqrt(best):double.PositiveInfinity;
        }
        private static bool Finite(Point3D p)=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&double.IsFinite(p.Z);
        private static Node Build(Face[] faces)
        {
            var bounds=Rect3D.Empty;
            foreach(var face in faces) bounds.Union(face.Bounds);
            var node=new Node {Bounds=bounds};
            if(faces.Length<=8)
            {
                node.Faces=faces;
                return node;
            }
            int axis=bounds.SizeX>=bounds.SizeY&&bounds.SizeX>=bounds.SizeZ?0:
                bounds.SizeY>=bounds.SizeZ?1:2;
            Array.Sort(faces,(a,b)=>Coordinate(a.Centre,axis).CompareTo(Coordinate(b.Centre,axis)));
            int middle=faces.Length/2;
            node.Left=Build(faces.Take(middle).ToArray());
            node.Right=Build(faces.Skip(middle).ToArray());
            return node;
        }
        private static double Coordinate(Point3D point,int axis)=>axis==0?point.X:axis==1?point.Y:point.Z;
        private static double BoxDistanceSquared(Rect3D bounds,Point3D point)
        {
            double x=Math.Max(bounds.X-point.X,Math.Max(0,point.X-(bounds.X+bounds.SizeX)));
            double y=Math.Max(bounds.Y-point.Y,Math.Max(0,point.Y-(bounds.Y+bounds.SizeY)));
            double z=Math.Max(bounds.Z-point.Z,Math.Max(0,point.Z-(bounds.Z+bounds.SizeZ)));
            return x*x+y*y+z*z;
        }
        private static void Query(Node node,Point3D point,ref double best,ref bool found)
        {
            if(BoxDistanceSquared(node.Bounds,point)>best) return;
            if(node.Faces!=null)
            {
                foreach(var face in node.Faces)
                {
                    if(BoxDistanceSquared(face.Bounds,point)>best) continue;
                    double distance=FaceDistanceSquared(point,face.A,face.B,face.C);
                    if(distance<=best) { best=distance;found=true; }
                }
                return;
            }
            double left=BoxDistanceSquared(node.Left.Bounds,point);
            double right=BoxDistanceSquared(node.Right.Bounds,point);
            if(left<=right)
            {
                Query(node.Left,point,ref best,ref found);
                Query(node.Right,point,ref best,ref found);
            }
            else
            {
                Query(node.Right,point,ref best,ref found);
                Query(node.Left,point,ref best,ref found);
            }
        }
        private static double FaceDistanceSquared(Point3D p,Point3D a,Point3D b,Point3D c)
        {
            var ab=b-a;var ac=c-a;
            var cross=Vector3D.CrossProduct(ab,ac);
            // Zero-area triangles do occur at sphere poles. Their segments
            // still contribute to the rendered boundary; never divide by zero.
            if(cross.LengthSquared<1e-30)
                return Math.Min(SegmentDistanceSquared(p,a,b),
                    Math.Min(SegmentDistanceSquared(p,b,c),SegmentDistanceSquared(p,c,a)));
            var ap=p-a;
            double d1=Vector3D.DotProduct(ab,ap),d2=Vector3D.DotProduct(ac,ap);
            if(d1<=0&&d2<=0) return ap.LengthSquared;
            var bp=p-b;
            double d3=Vector3D.DotProduct(ab,bp),d4=Vector3D.DotProduct(ac,bp);
            if(d3>=0&&d4<=d3) return bp.LengthSquared;
            double vc=d1*d4-d3*d2;
            if(vc<=0&&d1>=0&&d3<=0)
                return (p-(a+ab*(d1/(d1-d3)))).LengthSquared;
            var cp=p-c;
            double d5=Vector3D.DotProduct(ab,cp),d6=Vector3D.DotProduct(ac,cp);
            if(d6>=0&&d5<=d6) return cp.LengthSquared;
            double vb=d5*d2-d1*d6;
            if(vb<=0&&d2>=0&&d6<=0)
                return (p-(a+ac*(d2/(d2-d6)))).LengthSquared;
            double va=d3*d6-d5*d4;
            if(va<=0&&d4-d3>=0&&d5-d6>=0)
                return (p-(b+(c-b)*((d4-d3)/((d4-d3)+(d5-d6))))).LengthSquared;
            double denominator=1/(va+vb+vc);
            return (p-(a+ab*(vb*denominator)+ac*(vc*denominator))).LengthSquared;
        }
        private static double SegmentDistanceSquared(Point3D p,Point3D a,Point3D b)
        {
            var direction=b-a;
            if(direction.LengthSquared<1e-30) return (p-a).LengthSquared;
            double t=Math.Clamp(Vector3D.DotProduct(p-a,direction)/direction.LengthSquared,0,1);
            return (p-(a+direction*t)).LengthSquared;
        }
    }
}
