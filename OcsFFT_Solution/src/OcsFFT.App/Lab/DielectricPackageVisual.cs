using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class DielectricPackageVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,string selectedPath=null)
        {
            var network=part?.Coupled?.Dielectrics??throw new ArgumentException("Actual separately retained dielectric geometry required.");
            var group=new Model3DGroup();
            var package=part.Coupled.Package;
            var gold=Material(195,158,70);
            var blue=Material(72,143,197);
            var copper=Material(183,108,66);
            foreach(var path in network.Paths)
            {
                if(selectedPath!=null&&path.Id!=selectedPath) continue;
                var geometry=path.Geometry;
                var first=geometry.Corners(true).Select(Point).ToArray();
                var second=geometry.Corners(false).Select(Point).ToArray();
                Plate(group,first,copper);
                Plate(group,second,blue);
                var plus=Point(geometry.PositiveCentre);
                var minus=Point(geometry.NegativeCentre);
                var plusAnchor=Point(package.Pins.Single(p=>p.Id==path.PositivePin).BodyAnchor);
                var minusAnchor=Point(package.Pins.Single(p=>p.Id==path.NegativePin).BodyAnchor);
                double radius=Math.Min(package.LeadDiameter*.14,geometry.Separation*.045);
                Rod(group,plusAnchor,plus,radius,gold);
                Rod(group,minusAnchor,minus,radius,gold);
                double fraction=0;
                bool accepted=sample?.HasIntervalReceipt==true&&run!=null;
                if(sample!=null&&run!=null)
                {
                    double kelvin=sample.State(run.Layout,part,path.TemperatureKey);
                    fraction=(kelvin-path.Value("minimumKelvin"))/(path.Value("maximumKelvin")-path.Value("minimumKelvin"));
                }
                var dielectric=new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(65,(byte)(74+Math.Clamp(fraction,0,1)*140),(byte)(156-Math.Clamp(fraction,0,1)*70),119)));
                for(int index=0;index<4;index++)
                {
                    int next=(index+1)%4;
                    Plate(group,new[] {first[index],first[next],second[next],second[index]},dielectric);
                }
                if(!accepted) continue;
                double voltage=sample.NodeVolts[part.Node(path.PositivePin)]-sample.NodeVolts[part.Node(path.NegativePin)];
                if(Math.Abs(voltage)<1e-12) continue;
                var direction=voltage>0?minus-plus:plus-minus;
                var origin=voltage>0?plus:minus;
                for(int segment=0;segment<5;segment++)
                {
                    double start=.08+segment*.17;
                    var a=origin+direction*start;
                    var b=origin+direction*(start+.075);
                    Rod(group,a,b,radius*.55,Material(218,200,99));
                }
                var arrowTip=origin+direction*.91;
                var arrowBase=origin+direction*.75;
                var tangent=first[1]-first[0];
                tangent.Normalize();
                double size=geometry.Separation*.08;
                Rod(group,arrowTip,arrowBase+tangent*size,radius*.65,gold);
                Rod(group,arrowTip,arrowBase-tangent*size,radius*.65,gold);
            }
            return group;
        }
        public static Model3DGroup IsolatedView(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,string selectedPath)
        {
            var group=Create(part,run,sample,selectedPath);
            var material=Material(139,151,165);
            foreach(var pin in part.Coupled.Package.Pins)
                Rod(group,Point(pin.BodyAnchor),Point(pin.End),part.Coupled.Package.LeadDiameter*.5,material);
            return group;
        }
        private static void Plate(Model3DGroup group,Point3D[] corners,Material material)
        {
            var mesh=new MeshGeometry3D();
            foreach(var point in corners) mesh.Positions.Add(point);
            foreach(int index in new[] {0,1,2,0,2,3}) mesh.TriangleIndices.Add(index);
            var model=new GeometryModel3D(mesh,material) {BackMaterial=material};
            group.Children.Add(model);
        }
        private static Point3D Point(IsolatedPackagePoint p) => new Point3D(p.X,p.Y,p.Z);
        private static Material Material(byte red,byte green,byte blue) => PotentiometerVisual.Material(Color.FromRgb(red,green,blue));
        private static void Rod(Model3DGroup group,Point3D start,Point3D end,double radius,Material material)
        {
            Vector3D direction=end-start;
            double length=direction.Length;
            if(length<1e-12) return;
            direction.Normalize();
            var rod=new Model3DGroup();
            PotentiometerVisual.Add(rod,PotentiometerVisual.Cylinder(0,0,0,radius,length,10),material);
            var axis=Vector3D.CrossProduct(new Vector3D(0,0,1),direction);
            double angle=Math.Acos(Math.Clamp(direction.Z,-1,1))*180/Math.PI;
            var transform=new Transform3DGroup();
            if(axis.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,angle)));
            else if(direction.Z<0) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transform.Children.Add(new TranslateTransform3D((start.X+end.X)*.5,(start.Y+end.Y)*.5,(start.Z+end.Z)*.5));
            rod.Transform=transform;
            group.Children.Add(rod);
        }
    }
}
