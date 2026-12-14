using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class DifferentialLinkVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var model=part?.Analog?.DifferentialLink??throw new ArgumentException("Independent eight-pin differential link required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual link display requires retained trajectory.");
            var package=part.Analog.Package;
            double l=package.Length,w=package.Width,h=package.Height;
            double kelvin=sample==null?model.V("initialKelvin"):sample.State(run.Layout,part,DifferentialLinkModel.Temperature);
            double weight=sample==null?model.V("initialDrive"):sample.State(run.Layout,part,DifferentialLinkModel.Drive);
            bool enabled=sample!=null&&DifferentialLinkHybrid.Bit(sample.NextMemory,part.Id,"driver-enabled");
            bool received=sample==null?model.V("initialReceiver")!=0:DifferentialLinkHybrid.Bit(sample.NextMemory,part.Id,"receiver");
            var group=new Model3DGroup();
            var body=Material(32,43,60);
            var metal=Material(190,131,72);
            var die=Material(67,83,108);
            var dormant=Material(85,98,116);
            double heat=Math.Clamp((kelvin-model.V("minimumKelvin"))/(model.V("maximumKelvin")-model.V("minimumKelvin")),0,1);
            var thermal=Material((byte)(80+160*heat),(byte)(175-110*heat),(byte)(220-140*heat));
            Box(group,0,0,-h*.43,l,w,h*.14,body);
            if(!cutaway)
            {
                Box(group,0,0,0,l,w,h,body);
                Box(group,0,0,h*.51,l*.46,w*.08,h*.015,Material(95,177,210));
                Box(group,-l*.15,-w*.2,h*.52,l*.12,w*.08,h*.02,enabled?Material(94,215,151):dormant);
            }
            else
            {
                Box(group,0,0,-h*.26,l*.83,w*.78,h*.13,metal);
                Box(group,0,0,-h*.1,l*.72,w*.65,h*.13,die);
                Box(group,0,w*.19,0,l*.11,w*.13,h*.12,thermal);
                string[] terminals={"A","A","B","B"};
                for(int i=0;i<4;i++)
                {
                    bool high=i%2==0;
                    double x=(i<2?-.23:.23)*l,y=(high?.12:-.12)*w;
                    double fraction=enabled?((i==0||i==3)?1+weight:1-weight)*.5:0;
                    var color=Material((byte)(80+120*fraction),(byte)(105+120*fraction),125);
                    Box(group,x,y,h*.04,l*.15,w*.14,h*.09,color);
                    Box(group,x,y,h*.105,l*.07,w*.06,h*.025,metal);
                    var bus=package.Pins.Single(p=>p.Id==terminals[i]);
                    var rail=package.Pins.Single(p=>p.Id==(high?"VDD":"VSS"));
                    Bond(group,new Point3D(x,y,h*.11),new Point3D(bus.Anchor.X*.8,bus.Anchor.Y*.8,0),h*.012,metal);
                    Bond(group,new Point3D(x,y,h*.10),new Point3D(rail.Anchor.X*.8,rail.Anchor.Y*.8,0),h*.012,metal);
                }
                Box(group,0,-w*.18,h*.04,l*.17,w*.15,h*.1,received?Material(99,196,223):dormant);
                foreach(string pin in new[] {"A","B","RO","REN","DE","D"})
                {
                    var lead=package.Pins.Single(p=>p.Id==pin);
                    Bond(group,new Point3D(0,-w*.18,h*.08),new Point3D(lead.Anchor.X*.8,lead.Anchor.Y*.8,0),h*.009,metal);
                }
                foreach(var pin in package.Pins)
                    Bond(group,new Point3D(pin.Anchor.X,pin.Anchor.Y,pin.Anchor.Z),new Point3D(pin.Anchor.X*.8,pin.Anchor.Y*.8,0),h*.014,metal);
            }
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(-l*.34,-w*.29,h*.52,Math.Min(l,w)*.045,h*.02,24),Material(235,213,163));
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
