using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Semiconductors;

namespace Enf.OcsFFT.App.Lab
{
    internal static class AssemblyAnalogVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var a=part.Analog;
            if(a==null) throw new ArgumentException("Analog physical construction required.");
            var group=new Model3DGroup();
            if(a.Electrostatic!=null) group.Children.Add(ElectrostaticVisual.Create(part,run,sample,cutaway));
            else if(a.Piezoelectric!=null) group.Children.Add(PiezoelectricVisual.Create(part,run,sample,cutaway));
            else if(a.ElectrochemicalCell!=null) group.Children.Add(ElectrochemicalCellVisual.Create(part,run,sample,cutaway));
            else if(a.Photovoltaic!=null) group.Children.Add(PhotovoltaicVisual.Create(part,run,sample,cutaway));
            else if(a.ShuntReference!=null) group.Children.Add(ShuntReferenceVisual.Create(part,run,sample,cutaway));
            else if(a.MovingCoil!=null) group.Children.Add(MovingCoilVisual.Create(part,run,sample,cutaway));
            else if(a.Thermoelectric!=null) group.Children.Add(ThermoelectricVisual.Create(part,run,sample,cutaway));
            else if(a.WeightedDac!=null) group.Children.Add(WeightedDacVisual.Create(part,run,sample,cutaway));
            else if(a.TrackHold!=null) group.Children.Add(TrackHoldVisual.Create(part,run,sample,cutaway));
            else if(a.Multiplexer!=null) group.Children.Add(MuxVisual.Create(part,run,sample,cutaway));
            else if(a.OpticalCoupler!=null) group.Children.Add(OpticalCouplerVisual.Create(part,run,sample,cutaway));
            else if(a.DifferentialLink!=null) group.Children.Add(DifferentialLinkVisual.Create(part,run,sample,cutaway));
            else if(a.ChargePump!=null) group.Children.Add(ChargePumpVisual.Create(part,run,sample,cutaway));
            else if(a.Motor!=null) group.Children.Add(BrushMotorVisual.Create(part,run,sample,cutaway));
            else if(a.GeneralIc!=null) group.Children.Add(GeneralIcVisual.Create(part,run,sample,cutaway));
            else if(a.LinearPass!=null) group.Children.Add(LinearPassIcVisual.Create(part,run,sample,cutaway));
            else if(a.Instrumentation!=null) group.Children.Add(InstrumentationStageVisual.Create(part,run,sample,cutaway));
            else if(a.Semiconductor!=null) Device(group,a.Semiconductor.Package);
            else if(a.Switch!=null) Contact(group,a.Switch,sample?.Seconds??0,cutaway);
            else if(a.Transformer!=null)
            {
                var p=a.Package;
                var footprint=new PartFootprint(p.Id,FootprintStyle.Module,p.Length,p.Width,p.Height,p.Length*.8,.0006);
                group.Children.Add(TransformerVisualBuilder.Create(a.Transformer,footprint));
            }
            else if(a.Potentiometer!=null)
            {
                group.Children.Add(PotentiometerVisual.Create(a.PotentiometerBody,a.PotentiometerBody.Footprint(),a.Potentiometer.Position));
            }
            else if(a.Lamp!=null)
            {
                double kelvin=sample==null?part.Environment.Before:sample.State(run.Layout,part,"filament");
                group.Children.Add(IncandescentLampVisual.Create(a.LampBody,kelvin,!cutaway));
            }
            else if(a.Amplifier!=null||a.DigitalPot!=null) Amplifier(group,a.Package,cutaway);
            else throw new ArgumentException("No independent analog visual adapter available.");
            var silver=Material(173,184,193);
            foreach(var pin in a.Package.Pins)
            {
                if(a.Semiconductor==null&&a.Motor==null) Rod(group,Point(pin.Anchor),Point(pin.End),pin.Radius,silver);
                var color=pin.Id=="V+"||pin.Id=="P"?Material(197,70,57):pin.Id=="V-"||pin.Id=="N"?Material(51,66,83):Material(201,174,86);
                Box(group,pin.End.X,pin.End.Y,pin.End.Z,pin.Radius*2.6,pin.Radius*2.6,pin.Radius*2.6,color);
            }
            return group;
        }
        private static void Device(Model3DGroup g,DevicePhysicalPackage p)
        {
            var body=p.Material==DeviceBodyMaterial.Ceramic?Material(201,196,173):Material(39,44,52);
            var metal=Material(169,181,194);
            if(p.Style==DeviceBodyStyle.RoundedThroughHole)
            {
                int segments=40;
                var mesh=new MeshGeometry3D();
                for(int i=0;i<segments;i++)
                {
                    double a=Math.PI*i/segments,b=Math.PI*(i+1)/segments;
                    Point3D V(double angle,double z) => new Point3D(p.WidthMetres*.5*Math.Cos(angle),p.DepthMetres*(Math.Sin(angle)-.5),z);
                    Quad(mesh,V(a,-p.HeightMetres*.5),V(b,-p.HeightMetres*.5),V(b,p.HeightMetres*.5),V(a,p.HeightMetres*.5));
                    Quad(mesh,new Point3D(0,-p.DepthMetres*.5,p.HeightMetres*.5),V(a,p.HeightMetres*.5),V(b,p.HeightMetres*.5),new Point3D(0,-p.DepthMetres*.5,p.HeightMetres*.5));
                    Quad(mesh,new Point3D(0,-p.DepthMetres*.5,-p.HeightMetres*.5),V(b,-p.HeightMetres*.5),V(a,-p.HeightMetres*.5),new Point3D(0,-p.DepthMetres*.5,-p.HeightMetres*.5));
                }
                Quad(mesh,new Point3D(-p.WidthMetres*.5,-p.DepthMetres*.5,-p.HeightMetres*.5),new Point3D(p.WidthMetres*.5,-p.DepthMetres*.5,-p.HeightMetres*.5),new Point3D(p.WidthMetres*.5,-p.DepthMetres*.5,p.HeightMetres*.5),new Point3D(-p.WidthMetres*.5,-p.DepthMetres*.5,p.HeightMetres*.5));
                PotentiometerVisual.Add(g,mesh,body);
            }
            else Box(g,0,0,0,p.WidthMetres,p.DepthMetres,p.HeightMetres,body);
            if(p.Style==DeviceBodyStyle.PowerTab)
            {
                Box(g,0,p.DepthMetres*.5,p.HeightMetres*.5+p.TabHeightMetres*.3,p.TabWidthMetres,p.TabThicknessMetres,p.TabHeightMetres,metal);
                var tab=p.TabTerminalIndex.HasValue?Material(209,163,77):Material(103,116,128);
                Box(g,0,p.DepthMetres*.5+p.TabThicknessMetres*.6,p.HeightMetres*.5+p.TabHeightMetres*.45,p.TabWidthMetres*.2,p.TabThicknessMetres*.15,p.TabHeightMetres*.18,tab);
            }
            foreach(var pin in p.Pins)
            {
                var start=new Point3D(pin.Anchor.X,pin.Anchor.Y,pin.Anchor.Z);
                var end=new Point3D(pin.End.X,pin.End.Y,pin.End.Z);
                var along=end-start;
                along.Normalize();
                var reference=Math.Abs(along.X)<.8?new Vector3D(1,0,0):new Vector3D(0,1,0);
                var width=Vector3D.CrossProduct(along,reference);
                width.Normalize();
                var thickness=Vector3D.CrossProduct(along,width);
                width*=pin.WidthMetres*.5;
                thickness*=pin.ThicknessMetres*.5;
                var corners=new[] {start-width-thickness,start+width-thickness,start+width+thickness,start-width+thickness,end-width-thickness,end+width-thickness,end+width+thickness,end-width+thickness};
                var lead=new MeshGeometry3D();
                Quad(lead,corners[0],corners[3],corners[2],corners[1]);
                Quad(lead,corners[4],corners[5],corners[6],corners[7]);
                for(int edge=0;edge<4;edge++) Quad(lead,corners[edge],corners[(edge+1)%4],corners[(edge+1)%4+4],corners[edge+4]);
                PotentiometerVisual.Add(g,lead,metal);
            }
            Box(g,-p.WidthMetres*.3,-p.DepthMetres*.505,p.HeightMetres*.28,p.WidthMetres*.1,.00003,p.HeightMetres*.08,metal);
        }
        private static void Contact(Model3DGroup g,SwitchExperimentDocument document,double time,bool cutaway)
        {
            var p=document.Assembly.Physical;
            var snapshot=new SwitchGeometrySnapshot(p,document.Plan,time,true);
            var body=p.BodyMaterial==SwitchBodyMaterial.GlassEnvelope?PotentiometerVisual.Material(Color.FromArgb(70,131,193,211)):Material(43,49,58);
            var copper=Material(175,103,49);
            var gold=Material(213,176,83);
            var silver=Material(178,188,197);
            if(cutaway&&p.Style!=SwitchPackageStyle.GlassReed)
            {
                Box(g,0,0,-p.Height*.43,p.Length,p.Width,p.Height*.14,body);
                Box(g,0,p.Width*.43,0,p.Length,p.Width*.14,p.Height,body);
            }
            else if(p.Style==SwitchPackageStyle.GlassReed)
            {
                var shell=new Model3DGroup();
                PotentiometerVisual.Add(shell,PotentiometerVisual.Cylinder(0,0,0,p.Width*.5,p.Length,40),body);
                shell.Transform=new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,1,0),90));
                g.Children.Add(shell);
            }
            else
            {
                Box(g,0,0,0,p.Length,p.Width,p.Height,body);
                SwitchPackageFinishVisual.Add(g,p);
            }
            if(cutaway||p.Style==SwitchPackageStyle.GlassReed)
                foreach(var contact in snapshot.Contacts)
                {
                    Rod(g,Point(contact.Common),Point(contact.MovingContact),.00018,copper);
                    Box(g,contact.FixedContact.X,contact.FixedContact.Y,contact.FixedContact.Z,.0007,.0007,.0003,gold);
                    Box(g,contact.MovingContact.X,contact.MovingContact.Y,contact.MovingContact.Z,.00065,.00065,.00025,contact.Closed?gold:silver);
                }
            foreach(var actuator in snapshot.Actuators)
            {
                if(p.Style==SwitchPackageStyle.GlassReed) continue;
                var moving=new Model3DGroup();
                double length=p.Style==SwitchPackageStyle.DipBank?p.Length/snapshot.Actuators.Count*.65:p.ActuatorLength;
                var red=Material(163,48,48);
                if(p.Style==SwitchPackageStyle.Toggle)
                {
                    Rod(moving,new Point3D(0,0,-p.ActuatorHeight*.5),new Point3D(0,0,p.ActuatorHeight*.7),p.ActuatorWidth*.15,silver);
                    Box(moving,0,0,p.ActuatorHeight*.8,length*.45,p.ActuatorWidth*.6,p.ActuatorHeight*.5,red);
                }
                else if(p.Style==SwitchPackageStyle.Rotary)
                {
                    PotentiometerVisual.Add(moving,PotentiometerVisual.Cylinder(0,0,0,Math.Min(length,p.ActuatorWidth)*.5,p.ActuatorHeight,40),body);
                    Box(moving,length*.2,0,p.ActuatorHeight*.52,length*.45,p.ActuatorWidth*.12,p.ActuatorHeight*.06,silver);
                }
                else if(p.Style==SwitchPackageStyle.MicroLever||p.Style==SwitchPackageStyle.LimitLever)
                    Box(moving,length*.35,0,0,length*1.5,p.ActuatorWidth*.3,p.ActuatorHeight*.12,silver);
                else if(p.Style==SwitchPackageStyle.PushButton)
                {
                    PotentiometerVisual.Add(moving,PotentiometerVisual.Cylinder(0,0,0,
                        Math.Min(length,p.ActuatorWidth)*.48,p.ActuatorHeight,32),red);
                    PotentiometerVisual.Add(moving,PotentiometerVisual.Cylinder(0,0,p.ActuatorHeight*.49,
                        Math.Min(length,p.ActuatorWidth)*.42,p.ActuatorHeight*.035,32),Material(192,66,62));
                }
                else
                {
                    Box(moving,0,0,0,length,p.ActuatorWidth,p.ActuatorHeight,red);
                    for(int rib=-2;rib<=2;rib++)
                        Box(moving,rib*length*.12,0,p.ActuatorHeight*.505,
                            length*.035,p.ActuatorWidth*.7,p.ActuatorHeight*.035,silver);
                }
                var transform=new Transform3DGroup();
                var axis=p.Style==SwitchPackageStyle.Rotary?new Vector3D(0,0,1):new Vector3D(0,1,0);
                transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,actuator.AngleRadians*180/Math.PI)));
                transform.Children.Add(new TranslateTransform3D(actuator.Centre.X,actuator.Centre.Y,actuator.Centre.Z));
                moving.Transform=transform;
                g.Children.Add(moving);
            }
        }
        private static void Amplifier(Model3DGroup group,AssemblyAnalogEnvelope p,bool cutaway)
        {
            var body=Material(38,45,54);
            var ceramic=Material(173,167,142);
            var bond=Material(205,171,83);
            if(!cutaway) group.Children.Add(MoldedIcPackageVisual.Create(p.Length,p.Width,p.Height,"ANALOG IC"));
            else
            {
                Box(group,0,0,-p.Height*.4,p.Length,p.Width,p.Height*.2,body);
                group.Children.Add(EducationalIcArtworkVisual.Create(p.Length,p.Width,p.Height,1));
                foreach(var pin in p.Pins)
                    Rod(group,Point(pin.Anchor),new Point3D(pin.Anchor.X*.3,0,0),.00005,bond);
            }
            Box(group,-p.Length*.34,0,p.Height*.505,p.Length*.05,p.Width*.12,.00005,ceramic);
        }
        private static Material Material(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static Point3D Point(IsolatedPackagePoint p) => new Point3D(p.X,p.Y,p.Z);
        private static Point3D Point(SwitchPoint p) => new Point3D(p.X,p.Y,p.Z);
        private static void Box(Model3DGroup g,double x,double y,double z,double l,double w,double h,Material m)
        {
            PotentiometerVisual.Add(g,PotentiometerVisual.Box(x,y,z,l,w,h),m);
        }
        private static void Rod(Model3DGroup group,Point3D start,Point3D end,double radius,Material material)
        {
            var direction=end-start;
            double length=direction.Length;
            if(length<1e-12) return;
            direction.Normalize();
            var cylinder=new Model3DGroup();
            PotentiometerVisual.Add(cylinder,PotentiometerVisual.Cylinder(0,0,0,radius,length,12),material);
            var axis=Vector3D.CrossProduct(new Vector3D(0,0,1),direction);
            double angle=Math.Acos(Math.Clamp(direction.Z,-1,1))*180/Math.PI;
            var transform=new Transform3DGroup();
            if(axis.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,angle)));
            else if(direction.Z<0) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transform.Children.Add(new TranslateTransform3D((start.X+end.X)*.5,(start.Y+end.Y)*.5,(start.Z+end.Z)*.5));
            cylinder.Transform=transform;
            group.Children.Add(cylinder);
        }
        private static void Quad(MeshGeometry3D mesh,Point3D a,Point3D b,Point3D c,Point3D d)
        {
            int n=mesh.Positions.Count;
            foreach(var p in new[] {a,b,c,d}) mesh.Positions.Add(p);
            foreach(int i in new[] {0,1,2,0,2,3}) mesh.TriangleIndices.Add(n+i);
        }
    }
}
