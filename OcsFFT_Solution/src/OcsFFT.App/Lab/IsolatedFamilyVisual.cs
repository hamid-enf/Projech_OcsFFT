using System;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class IsolatedFamilyVisual
    {
        public static Model3DGroup Create(IsolatedFamilyPackage package,RelayConstruction relay,double armaturePosition,bool contactsOperated,double ledAmps,bool fuseOpened,bool cutaway)
        {
            if(package==null||!double.IsFinite(armaturePosition)||!double.IsFinite(ledAmps)||ledAmps<0) throw new ArgumentException("Explicit bounded accepted physical visualization state required.");
            var result=new Model3DGroup();
            var metal=PotentiometerVisual.Material(Color.FromRgb(157,166,175));
            var dark=PotentiometerVisual.Material(Color.FromRgb(39,44,51));
            var copper=PotentiometerVisual.Material(Color.FromRgb(179,106,48));
            var plastic=PotentiometerVisual.Material(Color.FromRgb(48,65,80));
            var ceramic=PotentiometerVisual.Material(Color.FromRgb(184,174,147));
            double l=package.Length,w=package.Width,h=package.Height;
            foreach(var pin in package.Pins)
                PotentiometerVisual.Add(result,Rod(Point(pin.BodyAnchor),Point(pin.End),package.LeadDiameter*.5),metal);
            if(package.Style==IsolatedBodyStyle.RelayBox)
            {
                package.RequireRelayFit(relay);
                relay.RequirePosition(armaturePosition);
                PotentiometerVisual.Add(result,PotentiometerVisual.Box(0,0,-h*.45,l,w,h*.1),plastic);
                var stationary=new Model3DGroup();
                var moving=new Model3DGroup();
                double pole=-l*.12,coreThickness=l*.10,rest=relay.Value("restGap");
                PotentiometerVisual.Add(stationary,PotentiometerVisual.Box(pole-l*.20,0,0,l*.40,w*.25,h*.18),dark);
                PotentiometerVisual.Add(stationary,PotentiometerVisual.Box(pole-coreThickness*.5,0,h*.18,coreThickness,w*.6,h*.55),dark);
                PotentiometerVisual.Add(stationary,PotentiometerVisual.Box(-l*.28,0,-h*.20,l*.45,w*.65,h*.1),dark);
                double span=l*.27,radius=Math.Min(w*.24,h*.20);
                const int shownTurns=20,samples=shownTurns*16;
                var previous=new Point3D(pole-l*.37,radius,0);
                for(int i=1;i<=samples;i++)
                {
                    double fraction=(double)i/samples,angle=2*Math.PI*shownTurns*fraction;
                    var point=new Point3D(pole-l*.37+span*fraction,radius*Math.Cos(angle),radius*Math.Sin(angle));
                    PotentiometerVisual.Add(stationary,Rod(previous,point,Math.Min(package.LeadDiameter*.22,span/shownTurns*.3)),copper);
                    previous=point;
                }
                var coilStart=new Point3D(pole-l*.37,radius,0);
                var coilEnd=new Point3D(pole-l*.10,radius,0);
                PotentiometerVisual.Add(stationary,Rod(Point(package.Pins[0].BodyAnchor),coilStart,package.LeadDiameter*.35),copper);
                PotentiometerVisual.Add(stationary,Rod(Point(package.Pins[1].BodyAnchor),coilEnd,package.LeadDiameter*.35),copper);
                double armatureThickness=l*.045,armatureRestX=pole+rest+armatureThickness*.5;
                PotentiometerVisual.Add(moving,PotentiometerVisual.Box(armatureRestX,0,h*.16,armatureThickness,w*.6,h*.52),metal);
                moving.Transform=new TranslateTransform3D(-armaturePosition,0,0);
                double contactX=l*.29,zCommon=-h*.13,zNC=h*.03,zNO=h*.15;
                foreach(double z in new[] {zNC,zNO})
                    PotentiometerVisual.Add(stationary,PotentiometerVisual.Box(contactX+w*.09,w*.2,z,l*.1,w*.15,h*.025),metal);
                double contactZ=contactsOperated?zNO:zNC;
                PotentiometerVisual.Add(stationary,Rod(new Point3D(contactX-l*.16,w*.2,zCommon),new Point3D(contactX+w*.09,w*.2,contactZ),package.LeadDiameter*.35),copper);
                var commonAnchor=new Point3D(contactX-l*.16,w*.2,zCommon);
                var ncAnchor=new Point3D(contactX+w*.09,w*.2,zNC);
                var noAnchor=new Point3D(contactX+w*.09,w*.2,zNO);
                PotentiometerVisual.Add(stationary,Rod(Point(package.Pins[2].BodyAnchor),commonAnchor,package.LeadDiameter*.35),copper);
                PotentiometerVisual.Add(stationary,Rod(Point(package.Pins[3].BodyAnchor),ncAnchor,package.LeadDiameter*.35),metal);
                PotentiometerVisual.Add(stationary,Rod(Point(package.Pins[4].BodyAnchor),noAnchor,package.LeadDiameter*.35),metal);
                var springStart=new Point3D(l*.34,-w*.22,-h*.23);
                var springEnd=new Point3D(armatureRestX-armaturePosition,-w*.22,h*.13);
                var springAxis=springEnd-springStart;
                var last=springStart;
                for(int i=1;i<=100;i++)
                {
                    double f=i/100.0,angle=f*2*Math.PI*8;
                    var p=springStart+f*springAxis+new Vector3D(0,Math.Sin(angle)*w*.025,Math.Cos(angle)*w*.025);
                    PotentiometerVisual.Add(stationary,Rod(last,p,package.LeadDiameter*.12),metal);
                    last=p;
                }
                result.Children.Add(stationary);
                result.Children.Add(moving);
                if(!cutaway) PotentiometerVisual.Add(result,PotentiometerVisual.Box(0,0,0,l,w,h),Glass(32));
            }
            else if(package.Style==IsolatedBodyStyle.TabbedPower)
            {
                PotentiometerVisual.Add(result,PotentiometerVisual.Box(0,0,-h*.12,l,w,h*.76),dark);
                PotentiometerVisual.Add(result,PotentiometerVisual.Box(0,w*.18,h*.30,l*.92,w*.35,h*.40),metal);
                PotentiometerVisual.Add(result,PotentiometerVisual.Cylinder(-l*.32,-w*.51,-h*.22,l*.035,w*.025,16),ceramic);
                if(cutaway)
                {
                    PotentiometerVisual.Add(result,PotentiometerVisual.Box(0,-w*.52,-h*.12,l*.32,w*.04,h*.18),copper);
                    PotentiometerVisual.Add(result,PotentiometerVisual.Box(0,-w*.55,-h*.09,l*.18,w*.025,h*.1),plastic);
                }
            }
            else if(package.Style==IsolatedBodyStyle.DipFour)
            {
                if(!cutaway) PotentiometerVisual.Add(result,PotentiometerVisual.Box(0,0,0,l,w,h),plastic);
                else
                {
                    PotentiometerVisual.Add(result,PotentiometerVisual.Box(0,0,-h*.42,l,w,h*.16),plastic);
                    double level=Math.Clamp(ledAmps/.01,0,1);
                    var emitter=PotentiometerVisual.Material(Color.FromRgb((byte)(80+160*level),45,35));
                    PotentiometerVisual.Add(result,PotentiometerVisual.Box(0,-w*.23,0,l*.16,w*.24,h*.15),emitter);
                    PotentiometerVisual.Add(result,PotentiometerVisual.Box(0,w*.23,0,l*.2,w*.32,h*.1),dark);
                    foreach(int sign in new[] {-1,1})
                    {
                        PotentiometerVisual.Add(result,Rod(new Point3D(sign*l*.08,-w*.23,0),new Point3D(sign*l*.30,-w*.48,-h*.20),package.LeadDiameter*.12),metal);
                        PotentiometerVisual.Add(result,Rod(new Point3D(sign*l*.08,w*.23,0),new Point3D(sign*l*.30,w*.48,-h*.20),package.LeadDiameter*.12),metal);
                    }
                    PotentiometerVisual.Add(result,PotentiometerVisual.Box(0,0,0,l*.82,w*.03,h*.65),Glass(35));
                }
                PotentiometerVisual.Add(result,PotentiometerVisual.Cylinder(-l*.32,-w*.25,h*.51,l*.05,h*.015,16),ceramic);
            }
            else
            {
                var body=CylinderAlongX(l,w*.5,32);
                if(!cutaway) PotentiometerVisual.Add(result,body,Glass(package.Style==IsolatedBodyStyle.Cartridge?(byte)30:(byte)90));
                foreach(int sign in new[] {-1,1})
                {
                    var cap=CylinderAlongX(l*.16,w*.51,24);
                    Translate(cap,sign*l*.43,0,0);
                    PotentiometerVisual.Add(result,cap,metal);
                }
                if(package.Style==IsolatedBodyStyle.GlassAxial)
                {
                    PotentiometerVisual.Add(result,PotentiometerVisual.Box(0,0,0,l*.35,w*.25,h*.25),dark);
                    PotentiometerVisual.Add(result,Rod(new Point3D(-l*.5,0,0),new Point3D(l*.5,0,0),package.LeadDiameter*.28),metal);
                }
                else
                {
                    double gap=fuseOpened?l*.08:0;
                    PotentiometerVisual.Add(result,Rod(new Point3D(-l*.43,0,0),new Point3D(-gap,0,0),package.LeadDiameter*.18),copper);
                    PotentiometerVisual.Add(result,Rod(new Point3D(gap,0,0),new Point3D(l*.43,0,0),package.LeadDiameter*.18),copper);
                }
            }
            return result;
        }
        private static Point3D Point(IsolatedPackagePoint point) => new Point3D(point.X,point.Y,point.Z);
        private static Material Glass(byte alpha)
        {
            var group=new MaterialGroup();
            group.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(alpha,155,184,205))));
            group.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(70,220,235,250)),60));
            return group;
        }
        private static MeshGeometry3D CylinderAlongX(double length,double radius,int sides)
        {
            var mesh=PotentiometerVisual.Cylinder(0,0,0,radius,length,sides);
            var rotation=new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,1,0),90));
            for(int i=0;i<mesh.Positions.Count;i++) mesh.Positions[i]=rotation.Transform(mesh.Positions[i]);
            return mesh;
        }
        private static void Translate(MeshGeometry3D mesh,double x,double y,double z)
        {
            for(int i=0;i<mesh.Positions.Count;i++) mesh.Positions[i]+=new Vector3D(x,y,z);
        }
        private static MeshGeometry3D Rod(Point3D a,Point3D b,double radius)
        {
            var axis=b-a;
            if(axis.Length<1e-12) return new MeshGeometry3D();
            var mesh=PotentiometerVisual.Cylinder(0,0,axis.Length*.5,radius,axis.Length,6);
            axis.Normalize();
            var cross=Vector3D.CrossProduct(new Vector3D(0,0,1),axis);
            var transforms=new Transform3DGroup();
            if(cross.Length>1e-12) transforms.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(cross,Vector3D.AngleBetween(new Vector3D(0,0,1),axis))));
            else if(axis.Z<0) transforms.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transforms.Children.Add(new TranslateTransform3D(a.X,a.Y,a.Z));
            for(int i=0;i<mesh.Positions.Count;i++) mesh.Positions[i]=transforms.Transform(mesh.Positions[i]);
            return mesh;
        }
    }
}
