using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class BrushMotorVisual
    {
        public static Model3DGroup Create(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot sample,bool cutaway)
        {
            var construction=part?.Analog?.Motor??throw new ArgumentException("Actual independent motor/body construction required.");
            if(sample!=null&&run==null) throw new ArgumentException("Motor endpoint needs authoritative retained layout.");
            var body=construction.Body;
            var model=construction.Model;
            double theta=sample==null?model.V("initialAngle"):sample.State(run.Layout,part,BrushMotorModel.Angle);
            double temperature=sample==null?model.V("initialKelvin"):sample.State(run.Layout,part,BrushMotorModel.Temperature);
            double radius=body.V("diameter")*.5,length=body.V("length"),wall=body.V("wall");
            var group=new Model3DGroup();
            var steel=Material(102,116,132);
            var dark=Material(39,49,63);
            var silver=Material(184,195,205);
            var red=Material(179,67,58);
            var blue=Material(52,103,174);
            var insulator=Material(57,70,59);
            Cylinder(group,0,0,-length*.5+wall*.5,radius,wall,dark);
            Cylinder(group,0,0,length*.5-wall*.5,radius,wall,dark);
            if(!cutaway) Cylinder(group,0,0,0,radius,length,steel);
            else
            {
                Sector(group,radius-wall,radius,-length*.5+wall,length-2*wall,35,145,30,steel);
                Sector(group,radius-wall,radius,-length*.5+wall,length-2*wall,215,325,30,steel);
                double magnetR=radius-wall-body.V("magnetThickness");
                Sector(group,magnetR,radius-wall,-body.V("rotorLength")*.5,body.V("rotorLength"),-35,35,15,red);
                Sector(group,magnetR,radius-wall,-body.V("rotorLength")*.5,body.V("rotorLength"),145,215,15,blue);
            }
            double brushZ=-length*.5+wall+length*.12;
            double brushR=body.V("rotorRadius")*.65;
            Box(group,0,brushR,brushZ,body.V("shaftRadius")*2,body.V("rotorRadius")*.5,wall*2,dark);
            Box(group,0,-brushR,brushZ,body.V("shaftRadius")*2,body.V("rotorRadius")*.5,wall*2,dark);
            Cylinder(group,0,0,length*.5+wall,body.V("shaftRadius")*1.7,wall*2,insulator);
            var rotor=new Model3DGroup();
            double shaftLength=length+body.V("shaftReach");
            Cylinder(rotor,0,0,body.V("shaftReach")*.5,body.V("shaftRadius"),shaftLength,silver);
            double t=Math.Clamp((temperature-model.V("minimumKelvin"))/(model.V("maximumKelvin")-model.V("minimumKelvin")),0,1);
            var copper=Material((byte)(178+65*t),(byte)(119-45*t),(byte)(64-20*t));
            if(cutaway)
            {
                Cylinder(rotor,0,0,0,body.V("rotorRadius")*.70,body.V("rotorLength"),steel);
                int coils=(int)body.V("coilGroups");
                for(int index=0;index<coils;index++)
                {
                    double angle=index*360.0/coils;
                    Sector(rotor,body.V("rotorRadius")*.72,body.V("rotorRadius"),-body.V("rotorLength")*.5,
                        body.V("rotorLength"),angle+4,angle+360.0/coils-4,6,copper);
                }
                int bars=(int)body.V("commutatorBars");
                for(int index=0;index<bars;index++)
                {
                    double angle=index*360.0/bars;
                    Sector(rotor,body.V("shaftRadius")*1.3,brushR,-length*.5+wall,length*.20,angle+2,angle+360.0/bars-2,6,copper);
                }
            }
            double diskZ=length*.5+body.V("shaftReach")-body.V("loadThickness")*.5;
            Cylinder(rotor,0,0,diskZ,body.V("loadRadius"),body.V("loadThickness"),Material(117,130,148));
            Box(rotor,body.V("loadRadius")*.45,0,diskZ+body.V("loadThickness")*.55,
                body.V("loadRadius")*.8,body.V("shaftRadius")*.6,body.V("loadThickness")*.12,Material(239,195,74));
            rotor.Transform=new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),Math.IEEERemainder(theta,2*Math.PI)*180/Math.PI));
            group.Children.Add(rotor);
            foreach(var pin in construction.Body.Envelope().Pins)
            {
                Cylinder(group,pin.End.X,pin.End.Y,(pin.Anchor.Z+pin.End.Z)*.5,pin.Radius,Math.Abs(pin.Anchor.Z-pin.End.Z),silver);
                Box(group,pin.End.X,pin.End.Y,pin.End.Z,pin.Radius*3,pin.Radius*3,pin.Radius*2,pin.Id=="M+"?red:blue);
            }
            return group;
        }
        private static Material Material(byte r,byte g,byte b) => PotentiometerVisual.Material(Color.FromRgb(r,g,b));
        private static void Cylinder(Model3DGroup group,double x,double y,double z,double radius,double length,Material material)
            => PotentiometerVisual.Add(group,PotentiometerVisual.Cylinder(x,y,z,radius,length,36),material);
        private static void Box(Model3DGroup group,double x,double y,double z,double l,double w,double h,Material material)
            => PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,l,w,h),material);
        private static void Sector(Model3DGroup group,double inside,double outside,double z,double height,double startDegrees,double endDegrees,int segments,Material material)
        {
            var mesh=new MeshGeometry3D();
            Point3D P(double radius,double degrees,double vertical)
            {
                double a=degrees*Math.PI/180;
                return new Point3D(radius*Math.Cos(a),radius*Math.Sin(a),vertical);
            }
            void Quad(Point3D a,Point3D b,Point3D c,Point3D d)
            {
                int first=mesh.Positions.Count;
                mesh.Positions.Add(a);
                mesh.Positions.Add(b);
                mesh.Positions.Add(c);
                mesh.Positions.Add(d);
                foreach(int index in new[] {0,1,2,0,2,3}) mesh.TriangleIndices.Add(first+index);
            }
            for(int i=0;i<segments;i++)
            {
                double a=startDegrees+(endDegrees-startDegrees)*i/segments;
                double b=startDegrees+(endDegrees-startDegrees)*(i+1)/segments;
                Quad(P(outside,a,z),P(outside,b,z),P(outside,b,z+height),P(outside,a,z+height));
                Quad(P(inside,b,z),P(inside,a,z),P(inside,a,z+height),P(inside,b,z+height));
                Quad(P(inside,a,z+height),P(outside,a,z+height),P(outside,b,z+height),P(inside,b,z+height));
                Quad(P(inside,b,z),P(outside,b,z),P(outside,a,z),P(inside,a,z));
            }
            Quad(P(inside,startDegrees,z),P(outside,startDegrees,z),P(outside,startDegrees,z+height),P(inside,startDegrees,z+height));
            Quad(P(outside,endDegrees,z),P(inside,endDegrees,z),P(inside,endDegrees,z+height),P(outside,endDegrees,z+height));
            PotentiometerVisual.Add(group,mesh,material);
        }
    }
}
