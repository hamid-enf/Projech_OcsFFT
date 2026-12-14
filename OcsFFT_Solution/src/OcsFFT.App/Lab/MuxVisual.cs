using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class MuxVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var m=part?.Analog?.Multiplexer??throw new ArgumentException("Actual independent gate-charge multiplexer required.");
            if(sample!=null&&run==null) throw new ArgumentException("Actual retained mux display needs authoritative run.");
            var p=part.Analog.Package;
            double l=p.Length,w=p.Width,h=p.Height;
            double kelvin=sample==null?m.V("initialKelvin"):sample.State(run.Layout,part,AnalogMultiplexerModel.Temperature);
            var group=new Model3DGroup();
            var body=Material(35,43,59);
            var metal=Material(190,132,73);
            Box(group,0,0,-h*.43,l,w,h*.14,body);
            if(!cutaway)
            {
                Box(group,0,0,0,l,w,h,body);
                Box(group,0,0,h*.51,l*.46,w*.08,h*.015,Material(112,198,170));
            }
            else
            {
                Box(group,0,0,-h*.25,l*.82,w*.77,h*.13,metal);
                Box(group,0,0,-h*.1,l*.72,w*.64,h*.13,Material(67,82,107));
                double warm=Math.Clamp((kelvin-m.V("minimumKelvin"))/(m.V("maximumKelvin")-m.V("minimumKelvin")),0,1);
                Box(group,0,-w*.2,h*.02,l*.15,w*.12,h*.1,Material((byte)(70+160*warm),(byte)(173-100*warm),(byte)(218-130*warm)));
                var common=p.Pins.Single(pin=>pin.Id=="COM");
                for(int channel=0;channel<4;channel++)
                {
                    double gate=sample==null?m.V("initialGateVolts"):sample.State(run.Layout,part,AnalogMultiplexerModel.Gate(channel));
                    double weight=m.Weight(gate),x=(channel-1.5)*l*.17;
                    Box(group,x,0,h*.04,l*.12,w*.18,h*.09,Material((byte)(80+110*weight),(byte)(105+120*weight),140));
                    Box(group,x,-w*.11,h*.11,l*.09,w*.055,h*.025,Material(118,149,206));
                    var signal=p.Pins.Single(pin=>pin.Id=="X"+channel);
                    Bond(group,new Point3D(x,0,h*.1),new Point3D(signal.Anchor.X*.82,signal.Anchor.Y*.82,0),h*.012,metal);
                    Bond(group,new Point3D(x,w*.05,h*.11),new Point3D(common.Anchor.X*.82,common.Anchor.Y*.82,0),h*.012,metal);
                }
                foreach(var pin in p.Pins)
                    Bond(group,new Point3D(pin.Anchor.X,pin.Anchor.Y,pin.Anchor.Z),new Point3D(pin.Anchor.X*.82,pin.Anchor.Y*.82,0),h*.014,metal);
            }
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(-l*.34,-w*.3,h*.52,Math.Min(l,w)*.045,h*.02,24),Material(235,216,170));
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
