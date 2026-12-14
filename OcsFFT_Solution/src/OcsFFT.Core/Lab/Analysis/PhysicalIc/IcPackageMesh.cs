using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class IcMeshTriangle
    {
        public int A { get; }
        public int B { get; }
        public int C { get; }
        public string Region { get; }
        internal IcMeshTriangle(int a,int b,int c,string region)
        {
            A=a;
            B=b;
            C=c;
            Region=region;
        }
    }
    public sealed class IcPackageMesh
    {
        public IReadOnlyList<IsolatedPackagePoint> Vertices { get; }
        public IReadOnlyList<IcMeshTriangle> Triangles { get; }
        public double SurfaceArea { get; }
        public double SignedVolume { get; }
        public IcPackageMesh(AssemblyAnalogEnvelope package,int radialSegments=16)
        {
            if(package==null||radialSegments<6||radialSegments>128) throw new ArgumentException("Actual package and bounded cylindrical mesh resolution required.");
            var vertices=new List<IsolatedPackagePoint>();
            var triangles=new List<IcMeshTriangle>();
            void Face(int a,int b,int c,string region) => triangles.Add(new IcMeshTriangle(a,b,c,region));
            double x=package.Length*.5,y=package.Width*.5,z=package.Height*.5;
            vertices.AddRange(new[] {
                new IsolatedPackagePoint(-x,-y,-z),new IsolatedPackagePoint(x,-y,-z),
                new IsolatedPackagePoint(x,y,-z),new IsolatedPackagePoint(-x,y,-z),
                new IsolatedPackagePoint(-x,-y,z),new IsolatedPackagePoint(x,-y,z),
                new IsolatedPackagePoint(x,y,z),new IsolatedPackagePoint(-x,y,z)
            });
            int[,] faces={{0,2,1},{0,3,2},{4,5,6},{4,6,7},{0,1,5},{0,5,4},{1,2,6},{1,6,5},{2,3,7},{2,7,6},{3,0,4},{3,4,7}};
            for(int i=0;i<faces.GetLength(0);i++) Face(faces[i,0],faces[i,1],faces[i,2],"body");
            foreach(var pin in package.Pins)
            {
                double dx=pin.End.X-pin.Anchor.X,dy=pin.End.Y-pin.Anchor.Y,dz=pin.End.Z-pin.Anchor.Z;
                double length=Math.Sqrt(dx*dx+dy*dy+dz*dz);
                var axis=(X:dx/length,Y:dy/length,Z:dz/length);
                var seed=Math.Abs(axis.Z)<.9?(X:0.0,Y:0.0,Z:1.0):(X:1.0,Y:0.0,Z:0.0);
                var u=Cross(seed,axis);
                double uLength=Math.Sqrt(Dot(u,u));
                u=(u.X/uLength,u.Y/uLength,u.Z/uLength);
                var v=Cross(axis,u);
                int start=vertices.Count;
                for(int side=0;side<2;side++)
                {
                    var center=side==0?pin.Anchor:pin.End;
                    for(int segment=0;segment<radialSegments;segment++)
                    {
                        double angle=2*Math.PI*segment/radialSegments;
                        double cu=pin.Radius*Math.Cos(angle),sv=pin.Radius*Math.Sin(angle);
                        vertices.Add(new IsolatedPackagePoint(center.X+cu*u.X+sv*v.X,center.Y+cu*u.Y+sv*v.Y,center.Z+cu*u.Z+sv*v.Z));
                    }
                }
                int firstCenter=vertices.Count;
                vertices.Add(pin.Anchor);
                int lastCenter=vertices.Count;
                vertices.Add(pin.End);
                for(int segment=0;segment<radialSegments;segment++)
                {
                    int next=(segment+1)%radialSegments;
                    int a=start+segment,b=start+next,c=start+radialSegments+segment,d=start+radialSegments+next;
                    Face(a,b,c,"lead."+pin.Id);
                    Face(b,d,c,"lead."+pin.Id);
                    Face(firstCenter,b,a,"lead."+pin.Id);
                    Face(lastCenter,c,d,"lead."+pin.Id);
                }
            }
            double area=0,volume=0;
            foreach(var triangle in triangles)
            {
                var a=vertices[triangle.A];
                var b=vertices[triangle.B];
                var c=vertices[triangle.C];
                var ab=(X:b.X-a.X,Y:b.Y-a.Y,Z:b.Z-a.Z);
                var ac=(X:c.X-a.X,Y:c.Y-a.Y,Z:c.Z-a.Z);
                var cross=Cross(ab,ac);
                area+=.5*Math.Sqrt(Dot(cross,cross));
                volume+=Dot((a.X,a.Y,a.Z),Cross((b.X,b.Y,b.Z),(c.X,c.Y,c.Z)))/6;
            }
            Vertices=vertices.AsReadOnly();
            Triangles=triangles.AsReadOnly();
            SurfaceArea=area;
            SignedVolume=volume;
        }
        public string Obj(AssemblyPose pose=null)
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("# Educational retained package mesh. Coordinates in metres; no manufacturer CAD claim.\n");
            foreach(var local in Vertices)
            {
                var p=pose==null?local:pose.Apply(local.X,local.Y,local.Z);
                text.AppendLine("v "+N(p.X)+" "+N(p.Y)+" "+N(p.Z));
            }
            string region=null;
            foreach(var triangle in Triangles)
            {
                if(region!=triangle.Region) {region=triangle.Region;text.AppendLine("g "+region);}
                text.AppendLine("f "+(triangle.A+1)+" "+(triangle.B+1)+" "+(triangle.C+1));
            }
            return text.ToString();
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            return "Actual retained body-box and straight-cylinder lead triangulation\nVertices "+Vertices.Count+"; triangles "+Triangles.Count+"; summed oriented shell volume "+N(SignedVolume)+" m^3; summed triangle surface "+N(SurfaceArea)+" m^2\nEach region is a separately closed shell. Overlaps between body and lead regions are NOT boolean-unioned, so summed shell volume/area must not be relabelled occupied union volume or exposed cooling area. Circular cross sections are inscribed polygon approximations with explicit resolution. No transistor die, molding detail, board pads or solder is inferred. OBJ uses metres and optional actual rigid pose, not a commercial footprint or manufacturing drawing.";
        }
        private static (double X,double Y,double Z) Cross((double X,double Y,double Z) a,(double X,double Y,double Z) b) => (a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);
        private static double Dot((double X,double Y,double Z) a,(double X,double Y,double Z) b) => a.X*b.X+a.Y*b.Y+a.Z*b.Z;
    }
}
