using System;
using System.Windows.Media.Media3D;
using System.Windows.Media;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        public ValueMap PartValues { get; set; }
        // Profile position and radius are normalized to the authoritative
        // footprint. Body extrema remain exact in metres; no lead relocation.
        private static MeshGeometry3D ProfileBody(Placement pose,double length,double radius,bool axial,double[,] profile)
        {
            const int segments=32; var mesh=new MeshGeometry3D();
            double c=Math.Cos(pose.RotationRadians),s=Math.Sin(pose.RotationRadians);
            int rings=profile.GetLength(0);
            var circle = TubeCircle(segments);
            mesh.Positions = new Point3DCollection(checked(rings * segments + 2));
            mesh.TriangleIndices = new Int32Collection(checked(Math.Max(0, rings - 1) * segments * 6 + segments * 6));
            for(int ring=0;ring<rings;ring++)
            {
                double along = profile[ring,0] * length;
                double ringRadius = profile[ring,1] * radius;
                for(int k=0;k<segments;k++)
                {
                    double u = ringRadius * circle.Cosines[k], v = ringRadius * circle.Sines[k];
                    mesh.Positions.Add(axial?new Point3D(pose.X+along*c-u*s,pose.Y+along*s+u*c,pose.Z+v)
                        :new Point3D(pose.X+u*c-v*s,pose.Y+u*s+v*c,pose.Z+along));
                }
            }
            for(int ring=0;ring<rings-1;ring++) for(int k=0;k<segments;k++)
            {
                int a=ring*segments+k,b=ring*segments+(k+1)%segments,d=a+segments,e=b+segments;
                mesh.TriangleIndices.Add(a); mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(d);
                mesh.TriangleIndices.Add(b); mesh.TriangleIndices.Add(e); mesh.TriangleIndices.Add(d);
            }
            for(int end=0;end<2;end++)
            {
                double along=profile[end==0?0:rings-1,0]*length; int centre=mesh.Positions.Count;
                mesh.Positions.Add(axial?new Point3D(pose.X+along*c,pose.Y+along*s,pose.Z):new Point3D(pose.X,pose.Y,pose.Z+along));
                int first=end==0?0:(rings-1)*segments;
                for(int k=0;k<segments;k++) { mesh.TriangleIndices.Add(centre); mesh.TriangleIndices.Add(first+k); mesh.TriangleIndices.Add(first+(k+1)%segments); }
            }
            return mesh;
        }
    }
}
