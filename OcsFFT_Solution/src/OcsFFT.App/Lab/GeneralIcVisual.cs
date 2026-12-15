using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.App.Lab
{
    internal static class GeneralIcVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var model=part.Analog.GeneralIc;
            var package=part.Analog.Package;
            var state=new GeneralIcPhysicalSnapshot(part,run,sample);
            var group=new Model3DGroup();
            double l=package.Length,w=package.Width,h=package.Height;
            var dark=ColorMaterial(38,46,60);
            var silver=ColorMaterial(169,183,194);
            var copper=ColorMaterial(181,114,62);
            double fraction=Math.Clamp((state.Kelvin-model.V("minimumKelvin"))/(model.V("maximumKelvin")-model.V("minimumKelvin")),0,1);
            var die=ColorMaterial((byte)(65+175*fraction),(byte)(145-65*fraction),(byte)(195-125*fraction));
            Box(group,0,0,-h*.44,l,w,h*.12,dark);
            if(!cutaway) group.Children.Add(MoldedIcPackageVisual.Create(l,w,h,model.Function.ToString()));
            else
            {
                Box(group,0,0,-h*.20,l*.65,w*.60,h*.12,copper);
                Box(group,0,0,-h*.06,l*.42,w*.42,h*.16,die);
                int cells=PeripheralIcDefinition.IsPeripheral(model.Function)?0:model.Function==GeneralIcFunction.ShiftRegister8?8:1;
                for(int index=0;index<cells;index++)
                {
                    bool on=((state.CommittedDrivenWord>>index)&1)!=0;
                    double x=cells==1?0:l*.36*((double)index/(cells-1)-.5);
                    var indicator=sample==null?ColorMaterial(111,119,134):on?ColorMaterial(80,204,151):ColorMaterial(76,98,133);
                    Box(group,x,0,h*.07,l*(cells==1?.08:.025),w*.09,h*.05,indicator);
                }
                PeripheralIcVisual.Add(group,part,run,sample);
                PowerTransferVisual.Add(group,part,run,sample);
                foreach(var pin in state.Pins)
                    Rod(group,new Point3D(pin.Anchor.X,pin.Anchor.Y,pin.Anchor.Z),new Point3D(pin.Anchor.X*.32,0,h*.02),pin.Radius*.18,copper);
            }
            foreach(var pin in state.Pins)
            {
                Material indicator=silver;
                if(pin.RelativeVolts.HasValue&&state.Supply.HasValue&&state.Supply.Value>0)
                {
                    double voltageFraction=Math.Clamp(pin.RelativeVolts.Value/state.Supply.Value,0,1);
                    indicator=ColorMaterial((byte)(65+165*voltageFraction),(byte)(113+55*voltageFraction),(byte)(191-100*voltageFraction));
                }
                if(pin.RelativeVolts.HasValue&&PowerTransferDefinition.IsPowerTerminal(model.Function,pin.Pin))
                {
                    double signed=Math.Clamp(pin.RelativeVolts.Value/model.V("powerTerminalVolts"),-1,1);
                    indicator=signed>=0?ColorMaterial((byte)(100+145*signed),105,(byte)(140-80*signed)):ColorMaterial(85,(byte)(105-35*signed),(byte)(140-110*signed));
                }
                if(pin.Pin=="VSS") indicator=ColorMaterial(49,61,82);
                if(pin.Pin=="VDD") indicator=ColorMaterial(202,93,67);
                Box(group,pin.End.X,pin.End.Y,pin.End.Z,pin.Radius*2.6,pin.Radius*2.6,pin.Radius*2.6,indicator);
            }
            PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(-l*.40,-w*.25,h*.51,Math.Min(l,w)*.045,h*.025,20),silver);
            return group;
        }
        private static Material ColorMaterial(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static void Box(Model3DGroup group,double x,double y,double z,double l,double w,double h,Material material)
            => PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,l,w,h),material);
        private static void Rod(Model3DGroup group,Point3D start,Point3D end,double radius,Material material)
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
