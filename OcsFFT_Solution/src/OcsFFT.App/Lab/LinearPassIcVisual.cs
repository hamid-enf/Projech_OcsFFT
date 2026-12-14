using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class LinearPassIcVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var model=part?.Analog?.LinearPass??throw new ArgumentException("Actual signed linear pass model required; package appearance is not an electrical profile.");
            var package=part.Analog.Package;
            if(sample!=null&&run==null) throw new ArgumentException("Actual thermal rendering requires its authoritative accepted layout.");
            double kelvin=sample==null?model.V("initialKelvin"):sample.State(run.Layout,part,LinearPassIcModel.TemperatureState);
            double l=package.Length,w=package.Width,h=package.Height;
            var group=new Model3DGroup();
            var dark=Material(36,43,54);
            var copper=Material(187,120,66);
            var metal=Material(170,181,192);
            var substrate=Material(79,90,106);
            double fraction=Math.Clamp((kelvin-model.V("minimumKelvin"))/(model.V("maximumKelvin")-model.V("minimumKelvin")),0,1);
            var thermal=Material((byte)(65+180*fraction),(byte)(150-75*fraction),(byte)(195-125*fraction));
            Box(group,0,0,-h*.43,l,w,h*.14,dark);
            if(cutaway)
            {
                Box(group,0,0,-h*.25,l*.65,w*.65,h*.14,copper);
                Box(group,0,0,-h*.12,l*.45,w*.45,h*.12,substrate);
                Box(group,0,0,0,l*.20,w*.25,h*.12,thermal);
                Box(group,-l*.19,0,0,l*.10,w*.16,h*.08,metal);
                foreach(var pin in package.Pins)
                {
                    var start=new Point3D(pin.Anchor.X,pin.Anchor.Y,pin.Anchor.Z);
                    var end=new Point3D(pin.Anchor.X*.35,0,h*.03);
                    Bond(group,start,end,Math.Min(pin.Radius*.25,h*.025),copper);
                }
            }
            else Box(group,0,0,0,l,w,h,dark);
            var first=package.Pins.First();
            double markerX=Math.Clamp(first.Anchor.X,-l*.42,l*.42);
            var marker=PotentiometerVisual.Cylinder(markerX,-w*.28,h*.505,Math.Min(l,w)*.045,h*.02,20);
            PotentiometerVisual.Add(group,marker,model.Polarity==LinearPassPolarity.Positive?Material(210,104,70):Material(89,141,211));
            return group;
        }
        private static Material Material(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static void Box(Model3DGroup group,double x,double y,double z,double length,double width,double height,Material material)
            => PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,length,width,height),material);
        private static void Bond(Model3DGroup group,Point3D start,Point3D end,double radius,Material material)
        {
            var direction=end-start;
            if(direction.Length<1e-12) return;
            double length=direction.Length;
            direction.Normalize();
            var bond=new Model3DGroup();
            PotentiometerVisual.Add(bond,PotentiometerVisual.Cylinder(0,0,0,radius,length,10),material);
            var transform=new Transform3DGroup();
            var axis=Vector3D.CrossProduct(new Vector3D(0,0,1),direction);
            if(axis.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,Math.Acos(Math.Clamp(direction.Z,-1,1))*180/Math.PI)));
            else if(direction.Z<0) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transform.Children.Add(new TranslateTransform3D((start.X+end.X)*.5,(start.Y+end.Y)*.5,(start.Z+end.Z)*.5));
            bond.Transform=transform;
            group.Children.Add(bond);
        }
    }
}
