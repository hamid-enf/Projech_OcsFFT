using System;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class InstrumentedAssemblyVisual
    {
        public static Model3DGroup Create(InstrumentedExperiment experiment,InstrumentedSample state,bool cutaway)
        {
            if(experiment==null) throw new ArgumentNullException(nameof(experiment));
            var package=experiment.Package;
            double l=package.Length,w=package.Width,h=package.Height;
            var assembly=new Model3DGroup();
            var metal=PotentiometerVisual.Material(Color.FromRgb(171,182,190));
            var copper=PotentiometerVisual.Material(Color.FromRgb(188,114,58));
            var gold=PotentiometerVisual.Material(Color.FromRgb(211,178,74));
            var silicon=PotentiometerVisual.Material(Color.FromRgb(72,82,108));
            var ceramic=PotentiometerVisual.Material(Color.FromRgb(218,209,187));
            var shell=cutaway?Transparent(45,53,70):PotentiometerVisual.Material(Color.FromRgb(41,49,63));
            double kelvin=state!=null&&state.Values.ContainsKey("temperature")?state["temperature"]:state!=null&&state.Values.ContainsKey("junction")&&experiment.Regulator!=null?state["junction"]:298.15;
            var thermal=PotentiometerVisual.Material(TemperatureColor(kelvin));
            if(experiment.Connector!=null)
            {
                package.RequireConnectorFit(experiment.Connector);
                double depth=state==null?0:state["depth"];
                double offset=package.MovingClearance*(1-depth/experiment.Model["fullEngagement"]);
                var fixedHalf=new Model3DGroup();
                var movingHalf=new Model3DGroup();
                movingHalf.Transform=new TranslateTransform3D(offset,0,0);
                Box(fixedHalf,-l*.26,0,0,l*.48,w,h,shell);
                Box(movingHalf,l*.26,0,0,l*.48,w,h,shell);
                Box(fixedHalf,-l*.26,0,-h*.47,l*.48,w,h*.06,ceramic);
                Box(movingHalf,l*.26,0,-h*.47,l*.48,w,h*.06,ceramic);
                for(int i=0;i<experiment.Connector.Paths.Count;i++)
                {
                    var a=package.Pins[i*2];
                    var b=package.Pins[i*2+1];
                    Lead(fixedHalf,a,metal,package.LeadDiameter);
                    Lead(movingHalf,b,metal,package.LeadDiameter);
                    double temperature=state==null?298.15:state[experiment.Connector.Paths[i].Id+".temperature"];
                    var contactMaterial=PotentiometerVisual.Material(TemperatureColor(temperature));
                    Rod(fixedHalf,new Point3D(a.X,a.Y,a.Z),new Point3D(l*.08,a.Y,0),package.LeadDiameter*.4,contactMaterial);
                    Rod(movingHalf,new Point3D(b.X,b.Y,b.Z),new Point3D(-l*.03,b.Y,0),package.LeadDiameter*.65,gold);
                    Box(movingHalf,l*.12,b.Y,0,l*.14,package.LeadDiameter*2,package.LeadDiameter*2,gold);
                }
                assembly.Children.Add(fixedHalf);
                assembly.Children.Add(movingHalf);
                return assembly;
            }
            if(experiment.Buck!=null)
            {
                if(state!=null) copper=PotentiometerVisual.Material(TemperatureColor(state["construction-temperature"]));
                foreach(var pin in package.Pins) Lead(assembly,pin,metal,package.LeadDiameter);
                Box(assembly,0,0,-h*.43,l,w,h*.12,PotentiometerVisual.Material(Color.FromRgb(36,104,69)));
                Box(assembly,-l*.24,0,-h*.25,l*.22,w*.38,h*.2,silicon);
                Box(assembly,l*.04,0,0,l*.28,w*.55,h*.6,PotentiometerVisual.Material(Color.FromRgb(59,64,70)));
                double radius=Math.Min(w*.22,h*.3),span=l*.25;
                var previous=new Point3D(-span*.5+l*.04,radius,0);
                for(int segment=1;segment<=256;segment++)
                {
                    double fraction=segment/256.0,angle=2*Math.PI*16*fraction;
                    var point=new Point3D(-span*.5+l*.04+span*fraction,radius*Math.Cos(angle),radius*Math.Sin(angle));
                    Rod(assembly,previous,point,package.LeadDiameter*.18,copper);
                    previous=point;
                }
                PotentiometerVisual.Add(assembly,PotentiometerVisual.Cylinder(l*.32,0,0,w*.18,h*.7,24),metal);
                Box(assembly,l*.32,0,h*.36,l*.12,w*.22,h*.03,ceramic);
                var vin=package.Pins.Single(p=>p.Id=="VIN");
                var output=package.Pins.Single(p=>p.Id=="VOUT");
                var ground=package.Pins.Single(p=>p.Id=="GND");
                var enable=package.Pins.Single(p=>p.Id=="EN");
                Rod(assembly,Anchor(vin),new Point3D(-l*.24,0,-h*.25),package.LeadDiameter*.5,copper);
                Rod(assembly,new Point3D(l*.18,0,-h*.25),Anchor(output),package.LeadDiameter*.5,copper);
                Rod(assembly,Anchor(ground),new Point3D(0,-w*.3,-h*.32),package.LeadDiameter*.6,copper);
                Rod(assembly,Anchor(enable),new Point3D(-l*.24,w*.1,-h*.25),package.LeadDiameter*.18,gold);
                if(state!=null)
                {
                    bool high=state["high-phase"]==1;
                    var active=PotentiometerVisual.Material(high?Color.FromRgb(227,171,60):Color.FromRgb(64,165,208));
                    Box(assembly,-l*.24,high?-w*.08:w*.08,-h*.1,l*.1,w*.1,h*.05,active);
                }
                return assembly;
            }
            foreach(var pin in package.Pins) Lead(assembly,pin,metal,package.LeadDiameter);
            if(experiment.Family==InstrumentedFamily.NtcThermistor)
                PotentiometerVisual.Add(assembly,Ellipsoid(l*.5,w*.5,h*.5),shell);
            else if(experiment.Photodiode!=null)
                PotentiometerVisual.Add(assembly,ApertureBody(l,w,h,package.WindowDiameter*.5),shell);
            else if(experiment.Amplifier!=null&&!cutaway)
                assembly.Children.Add(MoldedIcPackageVisual.Create(l,w,h,
                    experiment.Family==InstrumentedFamily.InstrumentationAmplifier?"INSTRUMENT AMP":"VOLTAGE AMP"));
            else Box(assembly,0,0,0,l,w,h,shell);
            if(experiment.Family!=InstrumentedFamily.NtcThermistor) Box(assembly,0,0,-h*.43,l*.85,w*.85,h*.1,ceramic);
            if(experiment.Temperature!=null)
            {
                if(experiment.Family==InstrumentedFamily.NtcThermistor)
                {
                    PotentiometerVisual.Add(assembly,PotentiometerVisual.Cylinder(0,0,0,Math.Min(l,w)*.28,h*.45,24),thermal);
                    Rod(assembly,Anchor(package.Pins[0]),new Point3D(-l*.15,0,0),package.LeadDiameter*.4,copper);
                    Rod(assembly,Anchor(package.Pins[1]),new Point3D(l*.15,0,0),package.LeadDiameter*.4,copper);
                }
                else
                {
                    Box(assembly,0,0,0,l*.65,w*.55,h*.15,ceramic);
                    int rows=10;
                    Point3D previous=new Point3D(-l*.27,-w*.22,h*.10);
                    Rod(assembly,Anchor(package.Pins[0]),previous,package.LeadDiameter*.22,metal);
                    for(int row=0;row<rows;row++)
                    {
                        double y=-w*.22+row*w*.44/(rows-1);
                        var start=new Point3D(row%2==0?-l*.27:l*.27,y,h*.10);
                        var end=new Point3D(-start.X,y,h*.10);
                        Rod(assembly,previous,start,package.LeadDiameter*.12,thermal);
                        Rod(assembly,start,end,package.LeadDiameter*.12,thermal);
                        previous=end;
                    }
                    Rod(assembly,previous,Anchor(package.Pins[1]),package.LeadDiameter*.22,metal);
                }
            }
            else if(experiment.Photodiode!=null)
            {
                double radius=package.WindowDiameter*.5;
                PotentiometerVisual.Add(assembly,PotentiometerVisual.Cylinder(0,0,h*.51,radius,h*.08,32),Transparent(111,168,210));
                Box(assembly,0,0,0,l*.4,w*.4,h*.12,silicon);
                var cathode=package.Pins.Single(p=>p.Id=="K");
                var anode=package.Pins.Single(p=>p.Id=="A");
                Rod(assembly,Anchor(cathode),new Point3D(l*.1,0,0),package.LeadDiameter*.25,gold);
                Rod(assembly,Anchor(anode),new Point3D(-l*.1,0,h*.1),package.LeadDiameter*.18,gold);
                Box(assembly,cathode.X*.85,cathode.Y,h*.52,l*.08,w*.12,h*.04,metal);
                if(state!=null&&state["incident"]>0)
                {
                    var light=PotentiometerVisual.Material(Color.FromRgb(245,213,77));
                    for(int i=-1;i<=1;i++)
                        Rod(assembly,new Point3D(i*radius*.5,0,h*1.2),new Point3D(i*radius*.5,0,h*.6),package.LeadDiameter*.2,light);
                }
            }
            else
            {
                Box(assembly,0,0,0,l*.45,w*.48,h*.15,experiment.Regulator!=null?thermal:silicon);
                foreach(var pin in package.Pins)
                {
                    double dieX=Math.Sign(pin.X)*l*.18;
                    double dieY=Math.Clamp(pin.Y,-w*.18,w*.18);
                    Rod(assembly,Anchor(pin),new Point3D(dieX,dieY,h*.1),package.LeadDiameter*.15,gold);
                }
                if(experiment.Hall!=null)
                {
                    Box(assembly,0,0,h*.12,l*.13,w*.13,h*.03,gold);
                    if(state!=null)
                    {
                        double sign=Math.Sign(state["field"]);
                        var field=PotentiometerVisual.Material(Color.FromRgb(71,182,205));
                        if(sign!=0) Rod(assembly,new Point3D(0,0,-sign*h),new Point3D(0,0,sign*h),package.LeadDiameter*.25,field);
                    }
                }
                if(experiment.Regulator!=null)
                {
                    Box(assembly,l*.3,0,-h*.3,l*.25,w*.7,h*.1,copper);
                    for(int strip=0;strip<4;strip++)
                        Box(assembly,l*.25,(strip-1.5)*w*.1,-h*.2,l*.3,w*.04,h*.06,copper);
                }
                if(experiment.Amplifier!=null)
                {
                    int channels=experiment.Family==InstrumentedFamily.InstrumentationAmplifier?3:1;
                    if(cutaway) assembly.Children.Add(EducationalIcArtworkVisual.Create(l,w,h,channels));
                }
            }
            var first=package.Pins[0];
            PotentiometerVisual.Add(assembly,PotentiometerVisual.Cylinder(first.X*.8,first.Y,h*.52,package.LeadDiameter,h*.03,12),metal);
            return assembly;
        }
        private static MeshGeometry3D Ellipsoid(double a,double b,double c)
        {
            var mesh=new MeshGeometry3D();
            const int latitudeCount=20,longitudeCount=32;
            for(int latitude=0;latitude<=latitudeCount;latitude++)
            {
                double polar=Math.PI*latitude/latitudeCount;
                for(int longitude=0;longitude<=longitudeCount;longitude++)
                {
                    double azimuth=2*Math.PI*longitude/longitudeCount;
                    mesh.Positions.Add(new Point3D(a*Math.Sin(polar)*Math.Cos(azimuth),b*Math.Sin(polar)*Math.Sin(azimuth),c*Math.Cos(polar)));
                }
            }
            for(int latitude=0;latitude<latitudeCount;latitude++)
                for(int longitude=0;longitude<longitudeCount;longitude++)
                {
                    int first=latitude*(longitudeCount+1)+longitude,second=first+longitudeCount+1;
                    foreach(int index in new[] {first,second,first+1,first+1,second,second+1}) mesh.TriangleIndices.Add(index);
                }
            return mesh;
        }
        private static MeshGeometry3D ApertureBody(double length,double width,double height,double radius)
        {
            var mesh=new MeshGeometry3D();
            const int sides=64;
            for(int side=0;side<sides;side++)
            {
                double a=2*Math.PI*side/sides,b=2*Math.PI*(side+1)/sides;
                double outerA=Math.Min(length*.5/Math.Max(1e-20,Math.Abs(Math.Cos(a))),width*.5/Math.Max(1e-20,Math.Abs(Math.Sin(a))));
                double outerB=Math.Min(length*.5/Math.Max(1e-20,Math.Abs(Math.Cos(b))),width*.5/Math.Max(1e-20,Math.Abs(Math.Sin(b))));
                var ia=new Point3D(radius*Math.Cos(a),radius*Math.Sin(a),-height*.5);
                var ib=new Point3D(radius*Math.Cos(b),radius*Math.Sin(b),-height*.5);
                var oa=new Point3D(outerA*Math.Cos(a),outerA*Math.Sin(a),-height*.5);
                var ob=new Point3D(outerB*Math.Cos(b),outerB*Math.Sin(b),-height*.5);
                var rise=new Vector3D(0,0,height);
                Quad(mesh,ia,ib,ib+rise,ia+rise);
                Quad(mesh,oa,ob,ob+rise,oa+rise);
                Quad(mesh,ia+rise,ib+rise,ob+rise,oa+rise);
                Quad(mesh,ia,ib,ob,oa);
            }
            return mesh;
        }
        private static void Quad(MeshGeometry3D mesh,Point3D a,Point3D b,Point3D c,Point3D d)
        {
            int index=mesh.Positions.Count;
            mesh.Positions.Add(a);
            mesh.Positions.Add(b);
            mesh.Positions.Add(c);
            mesh.Positions.Add(d);
            foreach(int offset in new[] {0,1,2,0,2,3}) mesh.TriangleIndices.Add(index+offset);
        }
        private static Color TemperatureColor(double kelvin)
        {
            InstrumentedInputs.Range(kelvin,100,1200,"Displayed accepted temperature");
            double fraction=Math.Clamp((kelvin-298.15)/150,0,1);
            return Color.FromRgb((byte)(96+150*fraction),(byte)(130-65*fraction),(byte)(153-100*fraction));
        }
        private static Material Transparent(byte r,byte g,byte b)
        {
            var material=new MaterialGroup();
            material.Children.Add(new DiffuseMaterial(new SolidColorBrush(Color.FromArgb(65,r,g,b))));
            material.Children.Add(new SpecularMaterial(new SolidColorBrush(Color.FromArgb(95,220,230,240)),50));
            return material;
        }
        private static Point3D Anchor(InstrumentedPin pin) => new Point3D(pin.X,pin.Y,pin.Z);
        private static void Lead(Model3DGroup group,InstrumentedPin pin,Material material,double diameter)
        {
            Rod(group,Anchor(pin),new Point3D(pin.EndX,pin.EndY,pin.EndZ),diameter*.5,material);
        }
        private static void Box(Model3DGroup group,double x,double y,double z,double l,double w,double h,Material material)
        {
            PotentiometerVisual.Add(group,PotentiometerVisual.Box(x,y,z,l,w,h),material);
        }
        private static void Rod(Model3DGroup group,Point3D a,Point3D b,double radius,Material material)
        {
            var axis=b-a;
            if(axis.Length<1e-12) return;
            double length=axis.Length;
            axis.Normalize();
            var mesh=PotentiometerVisual.Cylinder(0,0,length*.5,radius,length,8);
            var z=new Vector3D(0,0,1);
            var cross=Vector3D.CrossProduct(z,axis);
            var transform=new Transform3DGroup();
            if(cross.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(cross,Vector3D.AngleBetween(z,axis))));
            else if(axis.Z<0) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transform.Children.Add(new TranslateTransform3D(a.X,a.Y,a.Z));
            for(int i=0;i<mesh.Positions.Count;i++) mesh.Positions[i]=transform.Transform(mesh.Positions[i]);
            PotentiometerVisual.Add(group,mesh,material);
        }
    }
}
