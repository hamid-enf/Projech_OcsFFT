using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class TrackHoldVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var m=part?.Analog?.TrackHold??throw new ArgumentException("Actual independent track/hold package required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual sample requires authoritative retained layout.");
            var package=part.Analog.Package;
            double l=package.Length,w=package.Width,h=package.Height;
            double gate=sample==null?m.V("initialGateVolts"):sample.State(run.Layout,part,TrackHoldModel.Gate);
            double absorption=sample==null?m.V("initialAbsorptionVolts"):sample.State(run.Layout,part,TrackHoldModel.Absorption);
            double kelvin=sample==null?m.V("initialKelvin"):sample.State(run.Layout,part,TrackHoldModel.Temperature);
            var group=new Model3DGroup();
            var body=Material(36,46,63);
            var copper=Material(180,126,76);
            Box(group,0,0,-h*.43,l,w,h*.14,body);
            if(!cutaway) Box(group,0,0,0,l,w,h,body);
            else
            {
                Box(group,0,0,-h*.25,l*.8,w*.75,h*.13,copper);
                double warm=Math.Clamp((kelvin-m.V("minimumKelvin"))/(m.V("maximumKelvin")-m.V("minimumKelvin")),0,1);
                Box(group,0,0,-h*.1,l*.7,w*.62,h*.13,Material((byte)(65+170*warm),(byte)(145-70*warm),(byte)(200-130*warm)));
                double weight=m.Weight(gate);
                Box(group,-l*.2,0,h*.04,l*.15,w*.12,h*.08,Material((byte)(75+110*weight),(byte)(105+125*weight),145));
                // Two broad hold-capacitor plates and a separate slow dielectric reservoir.
                var field=Material(109,157,217);
                Box(group,0,-w*.04,h*.08,l*.13,w*.04,h*.13,field);
                Box(group,0,w*.04,h*.08,l*.13,w*.04,h*.13,field);
                double da=Math.Clamp(Math.Abs(absorption)/m.V("maximumGateVolts"),0,1);
                Box(group,l*.19,-w*.14,h*.07,l*.08,w*.045,h*.09,Material((byte)(110+125*da),123,174));
                Box(group,l*.19,-w*.06,h*.07,l*.08,w*.045,h*.09,Material((byte)(110+125*da),123,174));
                Box(group,l*.13,0,h*.07,l*.075,w*.025,h*.035,Material(178,142,92));
                Box(group,l*.24,w*.13,h*.07,l*.13,w*.11,h*.08,Material(105,185,160));
                var input=package.Pins.Single(p=>p.Id=="IN");
                var hold=package.Pins.Single(p=>p.Id=="H");
                var output=package.Pins.Single(p=>p.Id=="OUT");
                Bond(group,new Point3D(input.Anchor.X,input.Anchor.Y,0),new Point3D(-l*.22,0,h*.1),h*.009,copper);
                Bond(group,new Point3D(-l*.12,0,h*.1),new Point3D(0,0,h*.12),h*.009,copper);
                Bond(group,new Point3D(0,0,h*.12),new Point3D(hold.Anchor.X,hold.Anchor.Y,0),h*.009,copper);
                Bond(group,new Point3D(l*.24,w*.13,h*.1),new Point3D(output.Anchor.X,output.Anchor.Y,0),h*.009,copper);
                foreach(var pin in package.Pins.Where(p=>p.Id=="VDD"||p.Id=="VSS"||p.Id=="TRACK"))
                    Bond(group,new Point3D(pin.Anchor.X,pin.Anchor.Y,0),new Point3D(-l*.1,-w*.15,h*.05),h*.009,copper);
            }
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(-l*.34,-w*.28,h*.52,Math.Min(l,w)*.045,h*.02,20),Material(230,213,170));
            return group;
        }
        private static Material Material(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static void Box(Model3DGroup group,double x,double y,double z,double l,double w,double h,Material material)
            => PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,l,w,h),material);
        private static void Bond(Model3DGroup group,Point3D start,Point3D finish,double radius,Material material)
        {
            var direction=finish-start;
            double length=direction.Length;
            if(length<1e-12) return;
            direction.Normalize();
            var rod=new Model3DGroup();
            PotentiometerVisual.Add(rod,PotentiometerVisual.Cylinder(0,0,0,radius,length,10),material);
            var transform=new Transform3DGroup();
            var axis=Vector3D.CrossProduct(new Vector3D(0,0,1),direction);
            if(axis.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,Math.Acos(Math.Clamp(direction.Z,-1,1))*180/Math.PI)));
            else if(direction.Z<0) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transform.Children.Add(new TranslateTransform3D((start.X+finish.X)*.5,(start.Y+finish.Y)*.5,(start.Z+finish.Z)*.5));
            rod.Transform=transform;
            group.Children.Add(rod);
        }
    }
}
