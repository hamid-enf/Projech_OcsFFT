using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class WeightedDacVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var m=part?.Analog?.WeightedDac??throw new ArgumentException("Independent weighted DAC required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual endpoint requires authoritative layout.");
            var p=part.Analog.Package;
            double l=p.Length,w=p.Width,h=p.Height;
            var group=new Model3DGroup();
            var body=Material(35,44,61);
            var metal=Material(185,131,77);
            Box(group,0,0,-h*.43,l,w,h*.14,body);
            if(!cutaway) Box(group,0,0,0,l,w,h,body);
            else
            {
                Box(group,0,0,-h*.25,l*.82,w*.77,h*.13,metal);
                double kelvin=sample==null?m.V("initialKelvin"):sample.State(run.Layout,part,WeightedDacModel.Temperature);
                double warm=Math.Clamp((kelvin-m.V("minimumKelvin"))/(m.V("maximumKelvin")-m.V("minimumKelvin")),0,1);
                Box(group,0,0,-h*.1,l*.73,w*.65,h*.13,Material((byte)(65+165*warm),(byte)(144-70*warm),(byte)(201-135*warm)));
                double Gate(int bit) => sample==null?m.V("initialGateVolts"):sample.State(run.Layout,part,WeightedDacModel.Gate(bit));
                var reference=p.Pins.Single(pin=>pin.Id=="VREF");
                var output=p.Pins.Single(pin=>pin.Id=="OUT");
                for(int bit=0;bit<4;bit++)
                {
                    double x=(bit-1.5)*l*.17,weight=m.Weight(Gate(bit));
                    Box(group,x,-w*.12,h*.06,l*.11,w*.08,h*.07,Material((byte)(75+120*weight),(byte)(95+130*weight),150));
                    int folds=8-bit*2;
                    for(int fold=0;fold<folds;fold++)
                    {
                        double y=w*(.01+fold*.018);
                        Box(group,x,y,h*.1,l*.09,w*.009,h*.018,Material(174,142,105));
                        if(fold+1<folds) Box(group,x+(fold%2==0?1:-1)*l*.045,y+w*.009,h*.1,l*.008,w*.018,h*.018,Material(174,142,105));
                    }
                    Bond(group,new Point3D(reference.Anchor.X,reference.Anchor.Y,0),new Point3D(x,-w*.02,h*.11),h*.008,metal);
                    Bond(group,new Point3D(x,w*.16,h*.11),new Point3D(output.Anchor.X,output.Anchor.Y,0),h*.008,metal);
                }
                double enable=m.Weight(Gate(4));
                Box(group,0,-w*.24,h*.07,l*.18,w*.07,h*.08,Material((byte)(95+100*enable),(byte)(100+120*enable),139));
                foreach(var pin in p.Pins.Where(pin=>pin.Id!="VREF"&&pin.Id!="OUT"))
                    Bond(group,new Point3D(pin.Anchor.X,pin.Anchor.Y,0),new Point3D(pin.Anchor.X*.7,-w*.18,h*.06),h*.008,metal);
            }
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(-l*.35,-w*.3,h*.52,Math.Min(l,w)*.045,h*.02,20),Material(232,215,173));
            return group;
        }
        private static Material Material(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static void Box(Model3DGroup group,double x,double y,double z,double l,double w,double h,Material material)
            => PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,l,w,h),material);
        private static void Bond(Model3DGroup group,Point3D start,Point3D end,double radius,Material material)
        {
            var direction=end-start;
            double length=direction.Length;
            if(length<1e-12) return;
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
