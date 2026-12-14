using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class MovingCoilVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var m=part?.Analog?.MovingCoil??throw new ArgumentException("Independent moving-coil transducer required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual moving geometry requires authoritative run layout.");
            var p=part.Analog.Package;
            double radius=Math.Min(p.Length,p.Width)*.46,h=p.Height;
            double x=sample==null?m.V("initialPosition"):sample.State(run.Layout,part,MovingCoilModel.Position);
            double kelvin=sample==null?m.V("initialKelvin"):sample.State(run.Layout,part,MovingCoilModel.Temperature);
            double pressure=sample==null?m.V("initialPressure"):sample.State(run.Layout,part,MovingCoilModel.Pressure);
            var group=new Model3DGroup();
            var basket=Material(94,105,115);
            var magnet=Material(56,61,66);
            var cone=Material(75,79,85);
            double compression=Math.Clamp(pressure/m.V("maximumPressure"),-1,1);
            var cavityTint=Material((byte)(90+90*Math.Max(0,compression)),100,(byte)(110+90*Math.Max(0,-compression)));
            Ring(group,radius*.96,radius,-h*.08,h*.7,cavityTint,0,cutaway?Math.PI*1.5:2*Math.PI);
            Cylinder(group,0,0,-h*.35,radius*.38,h*.3,magnet);
            Cylinder(group,0,0,-h*.17,radius*.44,h*.06,basket);
            Ring(group,radius*.94,radius,h*.39,h*.06,basket,0,2*Math.PI);
            for(int spoke=0;spoke<8;spoke++)
            {
                double angle=spoke*Math.PI/4;
                double a=radius*.4,b=radius*.96;
                var start=new Point3D(a*Math.Cos(angle),a*Math.Sin(angle),-h*.13);
                var end=new Point3D(b*Math.Cos(angle),b*Math.Sin(angle),h*.38);
                Strut(group,start,end,radius*.028,basket);
            }
            var moving=new Model3DGroup();
            double endAngle=cutaway?Math.PI*1.5:2*Math.PI;
            Cone(moving,radius*.16,radius*.89,h*.02,h*.36,cone,endAngle);
            Ring(moving,radius*.88,radius*.96,h*.37,h*.035,Material(41,44,48),0,endAngle);
            double warmth=Math.Clamp((kelvin-m.V("minimumKelvin"))/(m.V("maximumKelvin")-m.V("minimumKelvin")),0,1);
            var coil=Material((byte)(150+100*warmth),(byte)(115-45*warmth),50);
            for(int turn=0;turn<7;turn++) Ring(moving,radius*.145,radius*.17,-h*.14+turn*h*.025,h*.018,coil,0,endAngle);
            Cylinder(moving,0,0,h*.04,radius*.155,h*.035,cone);
            moving.Transform=new TranslateTransform3D(0,0,x);
            group.Children.Add(moving);
            if(cutaway)
            {
                Cylinder(group,0,0,-h*.18,radius*.10,h*.25,Material(130,137,144));
                Ring(group,radius*.20,radius*.36,-h*.23,h*.09,magnet,0,Math.PI*1.5);
            }
            return group;
        }
        private static Material Material(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static void Cylinder(Model3DGroup group,double x,double y,double z,double radius,double height,Material material)
            => PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(x,y,z,radius,height,48),material);
        private static void Cone(Model3DGroup group,double inner,double outer,double innerZ,double outerZ,Material material,double end)
        {
            var mesh=new MeshGeometry3D();
            for(int i=0;i<=64;i++)
            {
                double angle=end*i/64;
                mesh.Positions.Add(new Point3D(inner*Math.Cos(angle),inner*Math.Sin(angle),innerZ));
                mesh.Positions.Add(new Point3D(outer*Math.Cos(angle),outer*Math.Sin(angle),outerZ));
                if(i==0) continue;
                int k=i*2;
                foreach(int index in new[] {k-2,k-1,k,k,k-1,k+1}) mesh.TriangleIndices.Add(index);
            }
            var model=new GeometryModel3D(mesh,material) {BackMaterial=material};
            group.Children.Add(model);
        }
        private static void Ring(Model3DGroup group,double inner,double outer,double z,double thickness,Material material,double start,double end)
        {
            var mesh=new MeshGeometry3D();
            for(int i=0;i<=64;i++)
            {
                double a=start+(end-start)*i/64;
                foreach(var coordinate in new[] {(inner,z-thickness*.5),(outer,z-thickness*.5),(inner,z+thickness*.5),(outer,z+thickness*.5)})
                    mesh.Positions.Add(new Point3D(coordinate.Item1*Math.Cos(a),coordinate.Item1*Math.Sin(a),coordinate.Item2));
                if(i==0) continue;
                int k=i*4;
                foreach(int index in new[] {k-4,k-3,k,k,k-3,k+1,k-2,k+2,k-1,k-1,k+2,k+3,k-4,k,k-2,k-2,k,k+2,k-3,k-1,k+1,k+1,k-1,k+3}) mesh.TriangleIndices.Add(index);
            }
            group.Children.Add(new GeometryModel3D(mesh,material) {BackMaterial=material});
        }
        private static void Strut(Model3DGroup group,Point3D start,Point3D end,double radius,Material material)
        {
            var direction=end-start;
            double length=direction.Length;
            direction.Normalize();
            var strut=new Model3DGroup();
            Cylinder(strut,0,0,0,radius,length,material);
            var transform=new Transform3DGroup();
            var axis=Vector3D.CrossProduct(new Vector3D(0,0,1),direction);
            if(axis.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,Math.Acos(Math.Clamp(direction.Z,-1,1))*180/Math.PI)));
            transform.Children.Add(new TranslateTransform3D((start.X+end.X)*.5,(start.Y+end.Y)*.5,(start.Z+end.Z)*.5));
            strut.Transform=transform;
            group.Children.Add(strut);
        }
    }
}
