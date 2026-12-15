using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public sealed class ProjectPhysicalEnvelope
    {
        public double MinX { get; }
        public double MaxX { get; }
        public double MinY { get; }
        public double MaxY { get; }
        public double MinZ { get; }
        public double MaxZ { get; }
        public ProjectPhysicalEnvelope(double minX,double maxX,double minY,double maxY,double minZ,double maxZ)
        {
            foreach(double v in new[] {minX,maxX,minY,maxY,minZ,maxZ})
                if(!double.IsFinite(v)||Math.Abs(v)>2) throw new ArgumentException("Finite bounded physical envelope required.");
            if(minX>maxX||minY>maxY||minZ>maxZ) throw new ArgumentException("Ordered physical envelope bounds required.");
            MinX=minX;
            MaxX=maxX;
            MinY=minY;
            MaxY=maxY;
            MinZ=minZ;
            MaxZ=maxZ;
        }
        public static ProjectPhysicalEnvelope Create(ProjectPhysicalPart definition,Placement placement)
        {
            if(definition==null) throw new ArgumentNullException(nameof(definition));
            var c=definition.Construction();
            double length=c.Analog?.Package.Length??c.Instrumented?.Package.Length??c.Coupled?.Package.Length??c.Length;
            double width=c.Analog?.Package.Width??c.Instrumented?.Package.Width??c.Coupled?.Package.Width??c.Width;
            double height=c.Analog?.Package.Height??c.Instrumented?.Package.Height??c.Coupled?.Package.Height??c.Height;
            double minX=-length*.5,maxX=length*.5,minY=-width*.5,maxY=width*.5,minZ=-height*.5,maxZ=height*.5;
            if(c.Instrumented?.Connector!=null) maxX+=c.Instrumented.Package.MovingClearance;
            if(c.Analog?.Semiconductor!=null)
            {
                var p=c.Analog.Semiconductor.Package;
                maxZ=Math.Max(maxZ,p.HeightMetres*.5+p.TabHeightMetres*.8);
                minX=Math.Min(minX,-p.TabWidthMetres*.5);
                maxX=Math.Max(maxX,p.TabWidthMetres*.5);
                maxY=Math.Max(maxY,p.DepthMetres*.5+p.TabThicknessMetres);
            }
            if(c.Analog?.Switch!=null)
            {
                var p=c.Analog.Switch.Assembly.Physical;
                double actuator=Math.Max(p.ActuatorLength,p.ActuatorWidth);
                minX=Math.Min(minX,-actuator);
                maxX=Math.Max(maxX,actuator);
                minY=Math.Min(minY,-actuator);
                maxY=Math.Max(maxY,actuator);
                maxZ=Math.Max(maxZ,p.Height*.5+p.ActuatorHeight*2);
            }
            if(definition.Carrier!=null)
            {
                var carrier=definition.Carrier;
                minZ+=carrier.BodyLift;
                maxZ+=carrier.BodyLift;
                minZ=Math.Min(minZ,-DipBreakoutCarrier.BoardThickness*.5);
                minX=Math.Min(minX,-carrier.Length*.5);
                maxX=Math.Max(maxX,carrier.Length*.5);
                minY=Math.Min(minY,-carrier.Width*.5);
                maxY=Math.Max(maxY,carrier.Width*.5);
            }
            double cosine=Math.Cos(placement.RotationRadians),sine=Math.Sin(placement.RotationRadians);
            var points=new List<(double x,double y,double z)>();
            foreach(double x in new[] {minX,maxX})
                foreach(double y in new[] {minY,maxY})
                    foreach(double z in new[] {minZ,maxZ})
                        points.Add((placement.X+x*cosine-y*sine,placement.Y+x*sine+y*cosine,placement.Z+z));
            return new ProjectPhysicalEnvelope(points.Min(p=>p.x),points.Max(p=>p.x),points.Min(p=>p.y),points.Max(p=>p.y),points.Min(p=>p.z),points.Max(p=>p.z));
        }
        public bool Intersects(ProjectPhysicalEnvelope other,double margin=0)
        {
            if(other==null||!double.IsFinite(margin)||margin<0) throw new ArgumentException("Envelope and nonnegative margin required.");
            return MinX-margin<=other.MaxX&&MaxX+margin>=other.MinX&&MinY-margin<=other.MaxY&&MaxY+margin>=other.MinY&&MinZ-margin<=other.MaxZ&&MaxZ+margin>=other.MinZ;
        }
        public double Separation(ProjectPhysicalEnvelope other)
        {
            if(other==null) throw new ArgumentNullException(nameof(other));
            double x=Math.Max(0,Math.Max(MinX-other.MaxX,other.MinX-MaxX));
            double y=Math.Max(0,Math.Max(MinY-other.MaxY,other.MinY-MaxY));
            double z=Math.Max(0,Math.Max(MinZ-other.MaxZ,other.MinZ-MaxZ));
            return Math.Sqrt(x*x+y*y+z*z);
        }
        public BenchCableObstacle CableObstacle()
        {
            return new BenchCableObstacle {Left=MinX,Right=MaxX,Bottom=MinY,Top=MaxY,Height=MaxZ,Block=false};
        }
        public bool SegmentIntersects(IsolatedPackagePoint a,IsolatedPackagePoint b,double radius)
        {
            if(!double.IsFinite(radius)||radius<0||radius>.02) throw new ArgumentException("Bounded nonnegative conductor clearance radius required.");
            double low=0,high=1;
            bool Clip(double start,double delta,double min,double max)
            {
                if(Math.Abs(delta)<1e-15) return start>=min-radius&&start<=max+radius;
                double first=(min-radius-start)/delta,last=(max+radius-start)/delta;
                if(first>last) (first,last)=(last,first);
                low=Math.Max(low,first);
                high=Math.Min(high,last);
                return low<=high;
            }
            return Clip(a.X,b.X-a.X,MinX,MaxX)&&Clip(a.Y,b.Y-a.Y,MinY,MaxY)&&Clip(a.Z,b.Z-a.Z,MinZ,MaxZ);
        }
        public static string Inspect(LabProject project,double margin=.001)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            if(!double.IsFinite(margin)||margin<0) throw new ArgumentException("Envelope review needs a finite nonnegative margin.");
            var text=new StringBuilder("Main-project physical envelope review\n");
            text.AppendLine("Conservative transformed body/actuator AABBs, not manufacturer CAD collision, creepage, electrical breakdown or mechanical insertion qualification. Electrical topology is unchanged by this review.");
            var inventory=new List<(ComponentInstanceId id,ProjectPhysicalEnvelope box)>();
            foreach(var id in project.PhysicalParts.Ids)
            {
                if(!project.Placements.TryGet(id,out var pose)) throw new ArgumentException("Missing physical placement: "+id);
                var box=Create(project.PhysicalParts.Require(id),pose);
                inventory.Add((id,box));
                string N(double v) => v.ToString("G8",CultureInfo.InvariantCulture);
                text.Append(id).Append(" : X ").Append(N(box.MinX)).Append("..").Append(N(box.MaxX)).Append("; Y ").Append(N(box.MinY)).Append("..").Append(N(box.MaxY)).Append("; Z ").Append(N(box.MinZ)).Append("..").Append(N(box.MaxZ)).AppendLine(" m");
            }
            int warnings=0;
            for(int i=0;i<inventory.Count;i++)
                for(int j=i+1;j<inventory.Count;j++)
                    if(inventory[i].box.Intersects(inventory[j].box,margin))
                    {
                        warnings++;
                        text.Append("Possible body/actuator clearance conflict: ").Append(inventory[i].id).Append(" / ").AppendLine(inventory[j].id.ToString());
                    }
            text.Append("Conservative pair findings: ").AppendLine(warnings.ToString(CultureInfo.InvariantCulture));
            text.AppendLine("Board seating and wire-to-wire/conductor clearance remain separate checks. A clear AABB report is not a physical safety certificate.");
            return text.ToString();
        }
    }
}
