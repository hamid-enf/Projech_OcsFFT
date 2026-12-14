using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class IncandescentLampVisual
    {
        public static Model3DGroup Create(LampPackage package,double kelvin,bool showEnvelope)
        {
            if(package==null||!double.IsFinite(kelvin)||kelvin<100||kelvin>5000) throw new ArgumentException("Explicit lamp package and bounded display temperature required.");
            var group=new Model3DGroup();
            var metal=PotentiometerVisual.Material(Color.FromRgb(155,163,171));
            var dark=PotentiometerVisual.Material(Color.FromRgb(44,47,53));
            var ceramic=PotentiometerVisual.Material(Color.FromRgb(177,172,152));
            double baseZ=-package.BulbHeight*.5-package.BaseHeight*.5;
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(0,0,baseZ,package.BaseRadius,package.BaseHeight,40),metal);
            for(int ring=0;ring<5;ring++)
                PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(0,0,baseZ+(ring/4.0-.5)*package.BaseHeight*.8,package.BaseRadius*1.035,package.BaseHeight*.07,40),dark);
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(0,0,baseZ-package.BaseHeight*.55,package.BaseRadius*.65,.0005,32),ceramic);
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(0,0,baseZ-package.BaseHeight*.63,package.BaseRadius*.35,.0003,24),metal);
            double filamentZ=package.BulbHeight*.12;
            foreach(int sign in new[] {-1,1})
            {
                double x=sign*package.FilamentSpan*.5;
                var start=new Point3D(x*.4,0,-package.BulbHeight*.5);
                var end=new Point3D(x,package.FilamentCoilRadius,filamentZ);
                PotentiometerVisual.Add(group,Rod(start,end,package.WireRadius*2),metal);
            }
            var filament=new MaterialGroup();
            var color=FilamentDisplayColor(kelvin);
            filament.Children.Add(new DiffuseMaterial(new SolidColorBrush(color)));
            double glow=Math.Clamp((kelvin-700)/2300,0,1);
            filament.Children.Add(new EmissiveMaterial(new SolidColorBrush(Color.FromArgb((byte)(glow*220),color.R,color.G,color.B))));
            const int samplesPerTurn=16;
            int samples=package.DisplayCoilTurns*samplesPerTurn;
            Point3D previous=Point(0);
            for(int sample=1;sample<=samples;sample++)
            {
                var point=Point((double)sample/samples);
                PotentiometerVisual.Add(group,Rod(previous,point,package.WireRadius),filament);
                previous=point;
            }
            Point3D Point(double fraction)
            {
                double angle=2*Math.PI*package.DisplayCoilTurns*fraction;
                return new Point3D((fraction-.5)*package.FilamentSpan,package.FilamentCoilRadius*Math.Cos(angle),filamentZ+package.FilamentCoilRadius*Math.Sin(angle));
            }
            if(showEnvelope)
            {
                var glass=new MaterialGroup();
                glass.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(28,155,194,218))));
                glass.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(80,225,240,250)),70));
                var mesh=new MeshGeometry3D();
                const int rings=20,sides=40;
                for(int ring=0;ring<rings;ring++)
                {
                    double a=-Math.PI*.5+Math.PI*ring/rings,b=-Math.PI*.5+Math.PI*(ring+1)/rings;
                    for(int side=0;side<sides;side++)
                    {
                        double c=2*Math.PI*side/sides,d=2*Math.PI*(side+1)/sides;
                        int index=mesh.Positions.Count;
                        foreach(var p in new[] {Sphere(a,c),Sphere(a,d),Sphere(b,d),Sphere(b,c)}) mesh.Positions.Add(p);
                        foreach(int offset in new[] {0,1,2,0,2,3}) mesh.TriangleIndices.Add(index+offset);
                    }
                }
                Point3D Sphere(double elevation,double azimuth)
                {
                    return new Point3D(package.BulbRadius*Math.Cos(elevation)*Math.Cos(azimuth),package.BulbRadius*Math.Cos(elevation)*Math.Sin(azimuth),package.BulbHeight*.5*Math.Sin(elevation));
                }
                PotentiometerVisual.Add(group,mesh,glass);
            }
            return group;
        }
        private static MeshGeometry3D Rod(Point3D a,Point3D b,double radius)
        {
            var axis=b-a;
            double length=axis.Length;
            var mesh=PotentiometerVisual.Cylinder(0,0,length*.5,radius,length,6);
            axis.Normalize();
            var z=new Vector3D(0,0,1);
            var cross=Vector3D.CrossProduct(z,axis);
            var transform=new Transform3DGroup();
            if(cross.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(cross,Vector3D.AngleBetween(z,axis))));
            else if(axis.Z<0) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transform.Children.Add(new TranslateTransform3D(a.X,a.Y,a.Z));
            for(int index=0;index<mesh.Positions.Count;index++) mesh.Positions[index]=transform.Transform(mesh.Positions[index]);
            return mesh;
        }
        private static Color FilamentDisplayColor(double kelvin)
        {
            // Display mapping only; physical radiation is computed independently by Planck's law.
            if(kelvin<700) return Color.FromRgb(72,64,57);
            double value=Math.Clamp((kelvin-700)/2800,0,1);
            return Color.FromRgb((byte)(110+145*Math.Sqrt(value)),(byte)(35+190*value),(byte)(18+135*value*value));
        }
    }
}
