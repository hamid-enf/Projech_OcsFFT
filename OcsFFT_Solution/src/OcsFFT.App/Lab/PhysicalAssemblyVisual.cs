using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Media3D;
using Enf.OcsFFT.Core.Lab.Analysis;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.App.Lab
{
    internal static class PhysicalAssemblyVisual
    {
        public static Model3DGroup Create(PhysicalAssemblyDocument document,PhysicalAssemblyRun run,PhysicalAssemblySnapshot state,bool cutaway,string selectedComponent)
        {
            if(document==null||run!=null&&!ReferenceEquals(run.Document,document)) throw new ArgumentException("Matching retained graph and physical construction required.");
            var result=new Model3DGroup();
            var endpoints=new Dictionary<string,List<Point3D>>(StringComparer.Ordinal);
            foreach(var part in document.Components)
            {
                if(part.Infrastructure?.PhysicalLeads.Count==0) continue;
                var body=Body(part,run,state,cutaway);
                var pose=new Transform3DGroup();
                pose.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(0,0,1),part.Pose.Degrees)));
                pose.Children.Add(new TranslateTransform3D(part.Pose.X,part.Pose.Y,part.Pose.Z));
                body.Transform=pose;
                result.Children.Add(body);
                if(part.Id==selectedComponent)
                {
                    var marker=PotentiometerVisual.Material(Color.FromRgb(243,199,63));
                    double s=part.Span*.55;
                    AddRod(result,new Point3D(part.Pose.X-s,part.Pose.Y-s,part.Pose.Z-.004),new Point3D(part.Pose.X+s,part.Pose.Y-s,part.Pose.Z-.004),.00025,marker);
                    AddRod(result,new Point3D(part.Pose.X-s,part.Pose.Y+s,part.Pose.Z-.004),new Point3D(part.Pose.X+s,part.Pose.Y+s,part.Pose.Z-.004),.00025,marker);
                }
                foreach(string pin in part.PinIds)
                {
                    double depth=part.Instrumented?.Connector==null?0:part.Drive.At(state?.Seconds??0);
                    var local=part.LocalEnd(pin,depth);
                    var world=pose.Transform(new Point3D(local.X,local.Y,local.Z));
                    string node=part.Node(pin);
                    if(!endpoints.TryGetValue(node,out var points)) endpoints.Add(node,points=new List<Point3D>());
                    points.Add(world);
                }
            }
            int colorIndex=0;
            foreach(var net in endpoints)
            {
                var points=net.Value;
                if(points.Count<2) continue;
                Color color=net.Key=="0"?Color.FromRgb(72,82,100):Palette(colorIndex++);
                var material=PotentiometerVisual.Material(color);
                double roof=points.Max(p=>p.Z)+.012+(colorIndex%5)*.001;
                var junction=new Point3D(points.Average(p=>p.X),points.Average(p=>p.Y),roof);
                foreach(var point in points)
                {
                    var raised=new Point3D(point.X,point.Y,roof);
                    AddRod(result,point,raised,.00018,material);
                    AddRod(result,raised,junction,.00018,material);
                }
            }
            return result;
        }
        internal static Model3DGroup Body(AssemblyComponent part,PhysicalAssemblyRun run,PhysicalAssemblySnapshot state,bool cutaway)
        {
            if(part.Infrastructure?.MutualFields.Count>0) return RetainedMutualFieldVisual.Create(part,state,cutaway);
            if(part.Infrastructure!=null) return part.Infrastructure.PhysicalLeads.Count==0?new Model3DGroup():Primitive(part);
            if(part.Primitive.HasValue) return Primitive(part);
            if(part.Analog!=null) return AssemblyAnalogVisual.Create(part,run,state,cutaway);
            if(part.Coupled!=null)
            {
                double position=state==null||part.Coupled.Relay==null?0:state.State(run.Layout,part,"position");
                bool operated=state!=null&&state.NextMemory.Get(part.Id+".operated")!=0;
                bool opened=state!=null&&state.NextMemory.Get(part.Id+".opened")!=0;
                double led=state?.Observation(part.Id,"led-current")??0;
                var coupledBody=part.Coupled.RelayContacts==null?IsolatedFamilyVisual.Create(part.Coupled.Package,part.Coupled.Relay,position,operated,led,opened,cutaway):RelayPressureContactVisual.Create(part,run,state,cutaway);
                if(cutaway&&part.Coupled.Dielectrics!=null) coupledBody.Children.Add(DielectricPackageVisual.Create(part,run,state));
                PackagePinMarkingVisual.Add(coupledBody,part.Coupled.Package);
                return coupledBody;
            }
            var e=part.Instrumented;
            var observations=new List<(string,double)>();
            double State(string key,double fallback) => state==null?fallback:state.State(run.Layout,part,key);
            if(e.Temperature!=null) observations.Add(("temperature",State("temperature",part.Environment.Before)));
            if(e.Photodiode!=null) observations.Add(("incident",part.Drive.At(state?.Seconds??0)));
            if(e.Hall!=null) observations.Add(("field",part.Drive.At(state?.Seconds??0)));
            if(e.Regulator!=null) observations.Add(("junction",State("junction",part.Environment.Before)));
            if(e.Connector!=null)
            {
                observations.Add(("depth",part.Drive.At(state?.Seconds??0)));
                foreach(var path in e.Connector.Paths) observations.Add((path.Id+".temperature",State(path.Id+".temperature",part.Environment.Before)));
            }
            if(e.Buck!=null)
            {
                observations.Add(("high-phase",state?.Observation(part.Id,"high-phase")??0));
                observations.Add(("construction-temperature",State("construction-temperature",part.Environment.Before)));
            }
            if(observations.Count==0) observations.Add(("display-state",0));
            var instrumentedVisual=InstrumentedAssemblyVisual.Create(e,
                new InstrumentedSample(state?.Seconds??0,"wired-assembly-endpoint",observations.ToArray()),cutaway);
            PackagePinMarkingVisual.Add(instrumentedVisual,e.Package);
            return instrumentedVisual;
        }
        private static Model3DGroup Primitive(AssemblyComponent part)
        {
            var group=new Model3DGroup();
            var metal=PotentiometerVisual.Material(Color.FromRgb(159,173,185));
            Color color=part.Primitive==AssemblyPrimitive.Resistor?Color.FromRgb(155,114,73):part.Primitive==AssemblyPrimitive.Capacitor?Color.FromRgb(54,113,153):part.Primitive==AssemblyPrimitive.Inductor?Color.FromRgb(132,94,49):Color.FromRgb(77,139,109);
            var body=PotentiometerVisual.Material(color);
            double l=part.Length,w=part.Width,h=part.Height;
            PotentiometerVisual.Add(group,PotentiometerVisual.Box(0,0,0,l,w,h),body);
            if(part.Infrastructure?.PhysicalLeads.Count>0)
            {
                foreach(var lead in part.Infrastructure.PhysicalLeads)
                {
                    var end=new Point3D(lead.X,lead.Y,lead.Z);
                    var start=new Point3D(Math.Clamp(lead.X,-l*.5,l*.5),Math.Clamp(lead.Y,-w*.5,w*.5),Math.Clamp(lead.Z,-h*.5,h*.5));
                    AddRod(group,start,end,lead.Radius,metal);
                }
            }
            else
            {
                AddRod(group,new Point3D(-l*.5-.004,0,0),new Point3D(-l*.5,0,0),.00025,metal);
                AddRod(group,new Point3D(l*.5,0,0),new Point3D(l*.5+.004,0,0),.00025,metal);
            }
            if(part.Primitive==AssemblyPrimitive.Inductor)
            {
                var previous=new Point3D(-l*.45,w*.35,0);
                for(int index=1;index<=192;index++)
                {
                    double fraction=index/192.0,angle=2*Math.PI*12*fraction;
                    var point=new Point3D(l*(fraction*.9-.45),w*.35*Math.Cos(angle),h*.6*Math.Sin(angle));
                    AddRod(group,previous,point,.00012,metal);
                    previous=point;
                }
            }
            if(part.Primitive==AssemblyPrimitive.Capacitor)
                PotentiometerVisual.Add(group,PotentiometerVisual.Box(-l*.3,0,h*.51,l*.1,w,h*.03),metal);
            return group;
        }
        public static double Span(PhysicalAssemblyDocument document)
        {
            return document.Components.Max(p=>2*(Math.Max(Math.Abs(p.Pose.X),Math.Max(Math.Abs(p.Pose.Y),Math.Abs(p.Pose.Z)))+p.Span))+.04;
        }
        private static Color Palette(int index)
        {
            var colors=new[] {Color.FromRgb(213,98,88),Color.FromRgb(82,162,208),Color.FromRgb(218,181,77),Color.FromRgb(109,184,141),Color.FromRgb(178,129,209)};
            return colors[index%colors.Length];
        }
        internal static void AddRod(Model3DGroup group,Point3D a,Point3D b,double radius,Material material)
        {
            var axis=b-a;
            if(axis.Length<1e-12) return;
            double length=axis.Length;
            axis.Normalize();
            var mesh=PotentiometerVisual.Cylinder(0,0,length*.5,radius,length,6);
            var transform=new Transform3DGroup();
            var z=new Vector3D(0,0,1);
            var cross=Vector3D.CrossProduct(z,axis);
            if(cross.Length>1e-12) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(cross,Vector3D.AngleBetween(z,axis))));
            else if(axis.Z<0) transform.Children.Add(new RotateTransform3D(new AxisAngleRotation3D(new Vector3D(1,0,0),180)));
            transform.Children.Add(new TranslateTransform3D(a.X,a.Y,a.Z));
            for(int index=0;index<mesh.Positions.Count;index++) mesh.Positions[index]=transform.Transform(mesh.Positions[index]);
            PotentiometerVisual.Add(group,mesh,material);
        }
    }
}
