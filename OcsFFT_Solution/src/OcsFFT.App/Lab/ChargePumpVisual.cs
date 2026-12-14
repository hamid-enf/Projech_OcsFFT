using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class ChargePumpVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var model=part?.Analog?.ChargePump??throw new ArgumentException("Actual independent pump/package required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual pump display requires authoritative retained trajectory.");
            var package=part.Analog.Package;
            double length=package.Length,width=package.Width,height=package.Height;
            double kelvin=sample==null?model.V("initialKelvin"):sample.State(run.Layout,part,ChargePumpModel.Temperature);
            ChargePumpPhase phase=sample!=null&&sample.HasIntervalReceipt?
                (ChargePumpPhase)(int)sample.Observation(part.Id,"charge-pump.phase"):ChargePumpPhase.Disabled;
            var group=new Model3DGroup();
            var dark=Material(34,43,58);
            var copper=Material(188,124,65);
            var silicon=Material(75,91,112);
            var active=Material(80,218,160);
            var inactive=Material(105,117,133);
            double warm=Math.Clamp((kelvin-model.V("minimumKelvin"))/(model.V("maximumKelvin")-model.V("minimumKelvin")),0,1);
            var thermal=Material((byte)(70+170*warm),(byte)(168-100*warm),(byte)(210-130*warm));
            Box(group,0,0,-height*.43,length,width,height*.14,dark);
            if(!cutaway)
            {
                Box(group,0,0,0,length,width,height,dark);
                Box(group,0,0,height*.51,length*.38,width*.08,height*.015,model.Mode==ChargePumpMode.Inverting?Material(112,165,222):Material(222,179,91));
            }
            else
            {
                Box(group,0,0,-height*.26,length*.82,width*.78,height*.12,copper);
                Box(group,0,0,-height*.12,length*.68,width*.63,height*.10,silicon);
                Box(group,0,0,0,length*.16,width*.18,height*.12,thermal);
                for(int index=0;index<model.Paths.Count;index++)
                {
                    var path=model.Paths[index];
                    double x=(index%2==0?-.23:.23)*length;
                    double y=(index<2?-.18:.18)*width;
                    Box(group,x,y,height*.04,length*.15,width*.19,height*.09,model.Active(path,phase)?active:inactive);
                    Box(group,x,y,height*.10,length*.07,width*.08,height*.02,copper);
                    var from=package.Pins.Single(p=>p.Id==path.From);
                    var to=package.Pins.Single(p=>p.Id==path.To);
                    Bond(group,new Point3D(x,y,height*.10),new Point3D(from.Anchor.X*.84,from.Anchor.Y*.84,from.Anchor.Z),height*.015,copper);
                    Bond(group,new Point3D(x,y,height*.10),new Point3D(to.Anchor.X*.84,to.Anchor.Y*.84,to.Anchor.Z),height*.015,copper);
                }
                foreach(var pin in package.Pins)
                    Bond(group,new Point3D(pin.Anchor.X,pin.Anchor.Y,pin.Anchor.Z),new Point3D(pin.Anchor.X*.84,pin.Anchor.Y*.84,0),height*.018,copper);
            }
            var first=package.Pins.First();
            var dot=PotentiometerVisual.Cylinder(Math.Clamp(first.Anchor.X,-length*.4,length*.4),-width*.3,height*.52,Math.Min(length,width)*.045,height*.02,24);
            PotentiometerVisual.Add(group,dot,Material(232,211,162));
            return group;
        }
        private static Material Material(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static void Box(Model3DGroup group,double x,double y,double z,double l,double w,double h,Material material)
            => PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,l,w,h),material);
        private static void Bond(Model3DGroup group,Point3D start,Point3D end,double radius,Material material)
        {
            var direction=end-start;
            if(direction.Length<1e-12) return;
            double length=direction.Length;
            direction.Normalize();
            var wire=new Model3DGroup();
            PotentiometerVisual.Add(wire,PotentiometerVisual.Cylinder(0,0,0,radius,length,10),material);
            var transform=new Transform3DGroup();
            var axis=Vector3D.CrossProduct(new Vector3D(0,0,1),direction);
            if(axis.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,Math.Acos(Math.Clamp(direction.Z,-1,1))*180/Math.PI)));
            else if(direction.Z<0) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transform.Children.Add(new TranslateTransform3D((start.X+end.X)*.5,(start.Y+end.Y)*.5,(start.Z+end.Z)*.5));
            wire.Transform=transform;
            group.Children.Add(wire);
        }
    }
}
