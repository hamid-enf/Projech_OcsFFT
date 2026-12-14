using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class OpticalCouplerVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var m=part?.Analog?.OpticalCoupler??throw new ArgumentException("Independent actual four-pin optical construction required.");
            if(sample!=null&&run==null) throw new ArgumentException("Retained optical display requires authoritative run.");
            var p=part.Analog.Package;
            double l=p.Length,w=p.Width,h=p.Height;
            double led=sample==null?m.V("initialLedKelvin"):sample.State(run.Layout,part,OpticalCouplerModel.LedKelvin);
            double detector=sample==null?m.V("initialDetectorKelvin"):sample.State(run.Layout,part,OpticalCouplerModel.DetectorKelvin);
            double energy=sample==null?m.V("initialOpticalJoules"):sample.State(run.Layout,part,OpticalCouplerModel.PhotonEnergy);
            double brightness=Math.Clamp(energy/Math.Max(1e-20,m.V("photoScaleWatts")*m.V("opticalSeconds")),0,1);
            var group=new Model3DGroup();
            var housing=Material(36,42,55);
            var copper=Material(190,129,72);
            var barrier=Material(167,173,185);
            Box(group,0,0,-h*.43,l,w,h*.14,housing);
            if(!cutaway)
            {
                Box(group,0,0,0,l,w,h,housing);
                Box(group,0,0,h*.51,l*.42,w*.08,h*.015,Material(193,126,200));
            }
            else
            {
                Box(group,0,-w*.23,-h*.22,l*.76,w*.32,h*.12,copper);
                Box(group,0,w*.23,-h*.22,l*.76,w*.32,h*.12,copper);
                Box(group,0,0,-h*.14,l*.88,w*.10,h*.4,barrier);
                Box(group,0,-w*.22,-h*.06,l*.28,w*.18,h*.18,Thermal(led,m));
                Box(group,0,w*.22,-h*.06,l*.35,w*.19,h*.18,Thermal(detector,m));
                Box(group,0,-w*.22,h*.05,l*.14,w*.09,h*.025,Material((byte)(130+120*brightness),70,(byte)(125+110*brightness)));
                Box(group,0,w*.22,h*.05,l*.20,w*.12,h*.025,Material(79,131,181));
                for(int index=0;index<5;index++)
                {
                    double y=(-.13+index*.065)*w;
                    Box(group,0,y,h*.17,l*.055,w*.035,h*.025,Material((byte)(90+150*brightness),(byte)(65+125*brightness),(byte)(110+130*brightness)));
                }
                foreach(var pin in p.Pins)
                {
                    bool input=pin.Id=="A"||pin.Id=="K";
                    var start=new Point3D(0,input?-w*.22:w*.22,h*.03);
                    Bond(group,start,new Point3D(pin.Anchor.X*.8,pin.Anchor.Y*.8,0),h*.015,copper);
                    Bond(group,new Point3D(pin.Anchor.X*.8,pin.Anchor.Y*.8,0),new Point3D(pin.Anchor.X,pin.Anchor.Y,pin.Anchor.Z),h*.015,copper);
                }
            }
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(-l*.3,-w*.3,h*.52,Math.Min(l,w)*.045,h*.02,24),Material(235,217,171));
            return group;
        }
        private static Material Thermal(double kelvin,OpticalCouplerModel model)
        {
            double t=Math.Clamp((kelvin-model.V("minimumKelvin"))/(model.V("maximumKelvin")-model.V("minimumKelvin")),0,1);
            return Material((byte)(70+170*t),(byte)(170-100*t),(byte)(215-135*t));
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
