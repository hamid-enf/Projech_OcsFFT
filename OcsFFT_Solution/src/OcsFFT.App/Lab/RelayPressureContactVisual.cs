using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class RelayPressureContactVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway,bool contactsOnly=false)
        {
            var model=part?.Coupled?.RelayContacts??throw new ArgumentException("Actual retained pressure-contact relay geometry required.");
            var relay=part.Coupled.Relay;
            var package=part.Coupled.Package;
            var geometry=model.Geometry;
            model.RequireRelay(relay,package);
            var snapshot=new RelayContactGeometrySnapshot(part,run,sample);
            double x=snapshot.Position;
            double tc=snapshot.CoilKelvin;
            var group=new Model3DGroup();
            var copper=Material(183,111,58);
            var silver=Material(169,181,194);
            var dark=Material(37,44,55);
            var gold=Material(204,172,76);
            double l=package.Length,w=package.Width,h=package.Height;
            if(!contactsOnly)
            {
                Box(group,0,0,-h*.46,l,w,h*.08,dark);
                double radius=Math.Min(w,h)*.17,span=l*.3;
                Box(group,-l*.29,0,-h*.12,span,w*.18,h*.42,dark);
                Point3D previous=new Point3D(-l*.43,radius,0);
                int shownTurns=20;
                var coilColor=Temperature(model,tc);
                for(int index=1;index<=shownTurns*12;index++)
                {
                    double fraction=index/(double)(shownTurns*12),angle=fraction*shownTurns*2*Math.PI;
                    var point=new Point3D(-l*.43+span*fraction,radius*Math.Cos(angle),radius*Math.Sin(angle));
                    Rod(group,previous,point,package.LeadDiameter*.18,coilColor);
                    previous=point;
                }
                Rod(group,Point(package.Pins.Single(p=>p.Id=="coil+").BodyAnchor),new Point3D(-l*.43,radius,0),package.LeadDiameter*.35,copper);
                Rod(group,Point(package.Pins.Single(p=>p.Id=="coil-").BodyAnchor),new Point3D(-l*.13,radius,0),package.LeadDiameter*.35,copper);
                double rest=geometry.RestX-l*.10;
                Box(group,rest+x-l*.02,0,0,l*.04,w*.65,h*.50,silver);
                Box(group,rest+relay.Value("restGap")+l*.02,0,0,l*.04,w*.65,h*.50,dark);
                Rod(group,new Point3D(rest+x-l*.02,0,h*.21),new Point3D(geometry.RestX+x,0,geometry.Z),package.LeadDiameter*.22,silver);
                foreach(var pin in package.Pins) Rod(group,Point(pin.BodyAnchor),Point(pin.End),package.LeadDiameter*.5,silver);
            }
            foreach(var surface in snapshot.Surfaces)
            {
                bool normallyOpen=surface.Throw=="NO";
                var moving=Point(surface.MovingFace);
                var fixedPad=Point(surface.FixedFace);
                var leafAnchor=Point(surface.LeafAnchor);
                var contact=surface.Physics;
                Rod(group,leafAnchor,Point(surface.LeafBend),geometry.LeafRadius,copper);
                Rod(group,Point(surface.LeafBend),moving,geometry.LeafRadius,copper);
                var fixedTerminal=Point(package.Pins.Single(p=>p.Id==surface.Throw).BodyAnchor);
                Rod(group,fixedTerminal,fixedPad,package.LeadDiameter*.30,silver);
                Rod(group,Point(package.Pins.Single(p=>p.Id=="COM").BodyAnchor),leafAnchor,geometry.LeafRadius*1.5,copper);
                double side=normallyOpen?1:-1;
                Pad(group,new Point3D(fixedPad.X+side*geometry.PadThickness*.5,fixedPad.Y,fixedPad.Z),geometry.PadRadius,geometry.PadThickness,Temperature(model,contact.Temperature));
                Pad(group,new Point3D(moving.X-side*geometry.PadThickness*.5,moving.Y,moving.Z),geometry.PadRadius,geometry.PadThickness,contact.NormalForce>0?gold:silver);
                if(snapshot.HasAcceptedInterval)
                {
                    double bar=Math.Clamp(contact.NormalForce/model.Value("maximumNormalForce"),0,1)*h*.25;
                    if(bar>1e-12) Box(group,fixedPad.X,fixedPad.Y,geometry.Z+geometry.PadRadius+bar*.5,h*.025,h*.025,bar,gold);
                }
            }
            if(!cutaway&&!contactsOnly)
            {
                var glass=new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(42,82,113,141)));
                Box(group,0,0,0,l,w,h,glass);
            }
            return group;
        }
        private static void Pad(Model3DGroup group,Point3D centre,double radius,double thickness,Material material)
        {
            var pad=new Model3DGroup();
            PotentiometerVisual.Add(pad,PotentiometerVisual.Cylinder(0,0,0,radius,thickness,24),material);
            var transform=new Transform3DGroup();
            transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,1,0),90)));
            transform.Children.Add(new TranslateTransform3D(centre.X,centre.Y,centre.Z));
            pad.Transform=transform;
            group.Children.Add(pad);
        }
        private static Material Temperature(RelayContactPhysics model,double kelvin)
        {
            double fraction=Math.Clamp((kelvin-model.Value("minimumKelvin"))/(model.Value("maximumKelvin")-model.Value("minimumKelvin")),0,1);
            return Material((byte)(70+170*fraction),(byte)(158-82*fraction),(byte)(192-115*fraction));
        }
        private static Material Material(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static Point3D Point(IsolatedPackagePoint p) => new Point3D(p.X,p.Y,p.Z);
        private static void Box(Model3DGroup group,double x,double y,double z,double length,double width,double height,Material material)
            => PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,length,width,height),material);
        private static void Rod(Model3DGroup group,Point3D start,Point3D end,double radius,Material material)
        {
            Vector3D direction=end-start;
            double length=direction.Length;
            if(length<1e-12) return;
            direction.Normalize();
            var cylinder=new Model3DGroup();
            PotentiometerVisual.Add(cylinder,PotentiometerVisual.Cylinder(0,0,0,radius,length,10),material);
            var axis=Vector3D.CrossProduct(new Vector3D(0,0,1),direction);
            var transform=new Transform3DGroup();
            double angle=Math.Acos(Math.Clamp(direction.Z,-1,1))*180/Math.PI;
            if(axis.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(axis,angle)));
            else if(direction.Z<0) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transform.Children.Add(new TranslateTransform3D((start.X+end.X)*.5,(start.Y+end.Y)*.5,(start.Z+end.Z)*.5));
            cylinder.Transform=transform;
            group.Children.Add(cylinder);
        }
    }
}
