using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;

namespace Enf.OcsFFT.App.Lab
{
    public sealed partial class LabScene3D
    {
        private void InstrumentShell(Point3D center,double width,double depth,double height,Material material,string id)
        {
            // Chamfered extrusion replaces the sharp six-face primitive.
            double x=width/2,y=depth/2,r=.006;
            double[] xx={-x+r,x-r,x,x,x-r,-x+r,-x,-x};
            double[] yy={-y,-y,-y+r,y-r,y,y,y-r,-y+r};
            var mesh=new MeshGeometry3D();
            for(int layer=0;layer<2;layer++) for(int i=0;i<8;i++)
                mesh.Positions.Add(new Point3D(center.X+xx[i],center.Y+yy[i],center.Z+(layer==0?-height/2:height/2)));
            for(int i=1;i<7;i++)
            {
                foreach(int n in new[]{0,i+1,i,8,8+i,8+i+1}) mesh.TriangleIndices.Add(n);
            }
            for(int i=0;i<8;i++)
            {
                int j=(i+1)%8;
                foreach(int n in new[]{i,j,8+j,i,8+j,8+i}) mesh.TriangleIndices.Add(n);
            }
            SupplyMesh(mesh,material,id);
            var trim=MakeMaterial(Color.FromRgb(119,137,154),Colors.White,92);
            var dark=MakeMaterial(Color.FromRgb(24,31,40),Color.FromRgb(85,95,104),14);
            var screw=MakeMaterial(Color.FromRgb(165,175,186),Colors.White,100);
            foreach(double sign in new[]{-1.0,1.0})
            {
                double sx=center.X+sign*(x-.008);
                SupplyBox(new Point3D(sx,center.Y-y-.002,center.Z),.004,.005,height*.7,trim,id);
                foreach(double z in new[]{center.Z-height*.34,center.Z+height*.34})
                {
                    SupplyMesh(Sphere(.00125,10,new Point3D(sx,center.Y-y-.005,z)),screw,id);
                    SupplyBox(new Point3D(sx,center.Y-y-.0062,z),.0014,.00025,.00025,dark,id);
                }
                // Two-part side grip and inset top rail give readable silhouettes.
                SupplyBox(new Point3D(center.X+sign*(x+.001),center.Y,center.Z+.006),.003,depth*.55,.009,dark,id);
                SupplyBox(new Point3D(center.X+sign*(x-.017),center.Y,center.Z+height/2+.0002),.003,depth*.69,.0006,trim,id);
            }
            // A presentation-only contact patch (not a physical shadow solver).
            var shadow=new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(65,5,10,17)));
            SupplyBox(new Point3D(center.X,center.Y,-.0112),width*.94,depth*.91,.0001,shadow,id);
        }
    }
}
