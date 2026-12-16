using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    /// <summary>Vertical prism with a rigid planar orientation; geometry only.</summary>
    public sealed class PlanarBodyBox
    {
        // Numerical allowance on planar SAT projections, in metres. This is
        // not a normalized sweep-fraction tolerance or a clearance margin.
        internal const double PlanarContactToleranceM=1e-12;
        public double X { get; }
        public double Y { get; }
        public double Z { get; }
        public double HalfLength { get; }
        public double HalfWidth { get; }
        public double HalfHeight { get; }
        public double Angle { get; }
        public string Role { get; }
        public PlanarBodyBox(double x,double y,double z,double halfLength,double halfWidth,
            double halfHeight,double angle,string role)
        {
            foreach(double value in new[] {x,y,z,halfLength,halfWidth,halfHeight,angle})
                if(!double.IsFinite(value)) throw new ArgumentException("Finite body prism geometry required.");
            if(Math.Abs(x)>2||Math.Abs(y)>2||Math.Abs(z)>2||
                halfLength<=0||halfWidth<=0||halfHeight<=0||
                halfLength>1||halfWidth>1||halfHeight>1)
                throw new ArgumentException("Body prism must have positive bounded half dimensions and bounded centre.");
            if(string.IsNullOrWhiteSpace(role)||role.Length>160)
                throw new ArgumentException("Explicit bounded body-prism role required.");
            double extentX=halfLength*Math.Abs(Math.Cos(angle))+halfWidth*Math.Abs(Math.Sin(angle));
            double extentY=halfLength*Math.Abs(Math.Sin(angle))+halfWidth*Math.Abs(Math.Cos(angle));
            if(Math.Abs(x)+extentX>2||Math.Abs(y)+extentY>2||Math.Abs(z)+halfHeight>2)
                throw new ArgumentException("Every body prism reporting bound must stay within the finite envelope domain.");
            X=x;
            Y=y;
            Z=z;
            HalfLength=halfLength;
            HalfWidth=halfWidth;
            HalfHeight=halfHeight;
            Angle=angle;
            Role=role;
        }
        public static PlanarBodyBox FromLocal(ProjectPhysicalEnvelope local,Placement pose,string role)
        {
            if(local==null) throw new ArgumentNullException(nameof(local));
            PhysicalMountGeometry.RequirePose(pose);
            double x=(local.MinX+local.MaxX)*.5;
            double y=(local.MinY+local.MaxY)*.5;
            double z=(local.MinZ+local.MaxZ)*.5;
            double cosine=Math.Cos(pose.RotationRadians);
            double sine=Math.Sin(pose.RotationRadians);
            return new PlanarBodyBox(pose.X+x*cosine-y*sine,pose.Y+x*sine+y*cosine,pose.Z+z,
                (local.MaxX-local.MinX)*.5,(local.MaxY-local.MinY)*.5,
                (local.MaxZ-local.MinZ)*.5,pose.RotationRadians,role);
        }
        public double RadiusOn(double axisX,double axisY)
        {
            if(!double.IsFinite(axisX)||!double.IsFinite(axisY))
                throw new ArgumentException("Finite projection axis required.");
            double norm=axisX*axisX+axisY*axisY;
            if(!double.IsFinite(norm)||Math.Abs(norm-1)>1e-8)
                throw new ArgumentException("Body projection axis must be a unit planar direction.");
            double cosine=Math.Cos(Angle);
            double sine=Math.Sin(Angle);
            return HalfLength*Math.Abs(cosine*axisX+sine*axisY)+
                HalfWidth*Math.Abs(-sine*axisX+cosine*axisY);
        }
        public bool Intersects(PlanarBodyBox other,double margin=0)
        {
            if(other==null) throw new ArgumentNullException(nameof(other));
            if(!double.IsFinite(margin)||margin<0||margin>.02)
                throw new ArgumentException("Body clearance margin must be 0..20 mm.");
            if(Math.Abs(Z-other.Z)>HalfHeight+other.HalfHeight+margin) return false;
            double cosine=Math.Cos(Angle),sine=Math.Sin(Angle);
            double otherCosine=Math.Cos(other.Angle),otherSine=Math.Sin(other.Angle);
            bool Separated(double ax,double ay)
            {
                double gap=Math.Abs((X-other.X)*ax+(Y-other.Y)*ay);
                return gap>RadiusOn(ax,ay)+other.RadiusOn(ax,ay)+margin+PlanarContactToleranceM;
            }
            return !Separated(cosine,sine)&&!Separated(-sine,cosine)&&
                !Separated(otherCosine,otherSine)&&!Separated(-otherSine,otherCosine);
        }
        public ProjectPhysicalEnvelope Aabb()
        {
            double cosine=Math.Abs(Math.Cos(Angle));
            double sine=Math.Abs(Math.Sin(Angle));
            double x=HalfLength*cosine+HalfWidth*sine;
            double y=HalfLength*sine+HalfWidth*cosine;
            return new ProjectPhysicalEnvelope(X-x,X+x,Y-y,Y+y,Z-HalfHeight,Z+HalfHeight);
        }
        public bool Contains(IsolatedPackagePoint point,double tolerance=0)
        {
            if(!double.IsFinite(tolerance)||tolerance<0||tolerance>.02)
                throw new ArgumentException("Bounded nonnegative point tolerance required.");
            double dx=point.X-X,dy=point.Y-Y;
            double cosine=Math.Cos(Angle),sine=Math.Sin(Angle);
            return Math.Abs(dx*cosine+dy*sine)<=HalfLength+tolerance&&
                Math.Abs(-dx*sine+dy*cosine)<=HalfWidth+tolerance&&
                Math.Abs(point.Z-Z)<=HalfHeight+tolerance;
        }
        public static ProjectPhysicalEnvelope Union(IEnumerable<PlanarBodyBox> boxes)
        {
            if(boxes==null) throw new ArgumentNullException(nameof(boxes));
            var array=boxes.Take(17).ToArray();
            if(array.Length==0||array.Length>16||array.Any(b=>b==null))
                throw new ArgumentException("A body set needs 1..16 explicit nonnull prisms.");
            var bounds=array.Select(b=>b.Aabb()).ToArray();
            return new ProjectPhysicalEnvelope(bounds.Min(b=>b.MinX),bounds.Max(b=>b.MaxX),
                bounds.Min(b=>b.MinY),bounds.Max(b=>b.MaxY),bounds.Min(b=>b.MinZ),bounds.Max(b=>b.MaxZ));
        }
    }
}
