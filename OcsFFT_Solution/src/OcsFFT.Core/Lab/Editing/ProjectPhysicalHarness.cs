using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public sealed class ProjectPhysicalConnection
    {
        public PinId Pin { get; }
        public NetId Net { get; }
        public ProjectPhysicalConnection(PinId pin,NetId net)
        {
            if(pin.IsEmpty||net.IsEmpty) throw new ArgumentException("Explicit real terminal and destination main-net identities required.");
            Pin=pin;
            Net=net;
        }
    }
    public sealed class ProjectPhysicalHarnessPlan
    {
        public IReadOnlyList<ProjectPhysicalConnection> Connections { get; }
        public IReadOnlyList<NetId> CreateNets { get; }
        public IReadOnlyList<WireRoute> Routes { get; }
        public ProjectPhysicalHarnessPlan(IEnumerable<ProjectPhysicalConnection> connections,IEnumerable<NetId> createNets=null,IEnumerable<WireRoute> routes=null)
        {
            var list=Bounded(connections??throw new ArgumentNullException(nameof(connections)),256,"terminal assignments");
            var nets=Bounded(createNets??Array.Empty<NetId>(),64,"created nets");
            var wires=Bounded(routes??Array.Empty<WireRoute>(),256,"wire routes");
            if(list.Length<1||list.Length>256||list.Any(c=>c==null)||list.Select(c=>c.Pin).Distinct().Count()!=list.Length)
                throw new ArgumentException("One to 256 distinct explicit terminal assignments required; ambiguous last-write-wins harnesses are refused.");
            if(nets.Length>64||nets.Any(n=>n.IsEmpty)||nets.Distinct().Count()!=nets.Length)
                throw new ArgumentException("Distinct bounded newly created net inventory required.");
            if(wires.Length>256||wires.Any(w=>w==null)||wires.Select(w=>w.Id).Distinct().Count()!=wires.Length)
                throw new ArgumentException("Distinct bounded actual route inventory required.");
            Connections=Array.AsReadOnly(list);
            CreateNets=Array.AsReadOnly(nets);
            Routes=Array.AsReadOnly(wires);
        }
        private static T[] Bounded<T>(IEnumerable<T> source,int maximum,string inventory)
        {
            var result=new List<T>();
            foreach(var item in source)
            {
                if(result.Count==maximum) throw new ArgumentException("Harness exceeds bounded "+inventory+" inventory.");
                result.Add(item);
            }
            return result.ToArray();
        }
        public string Describe(LabProject source)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            var text=new StringBuilder("Explicit MAIN terminal harness preview\n");
            foreach(var net in CreateNets) text.Append("CREATE non-datum net ").AppendLine(net.Value);
            foreach(var connection in Connections)
            {
                var previous=source.Graph.NetOf(connection.Pin);
                text.Append(connection.Pin).Append(" : ").Append(previous.IsEmpty?"unconnected":previous.Value).Append(" → ").AppendLine(connection.Net.Value);
            }
            foreach(var wire in Routes) text.Append("ROUTE ").Append(wire.Id).Append(" : ").Append(wire.StartPin).Append(" ↔ ").AppendLine(wire.EndPin.ToString());
            text.AppendLine("This is explicit wiring, not automatic pin-number matching, fixture generation or an implicit ideal component. Existing terminal routes affected by rewiring are removed; unaffected routes and all constitutive records remain intact.");
            return text.ToString();
        }
    }
    public static class ProjectPhysicalHarness
    {
        public static LabProject Apply(LabProject source,IEnumerable<ProjectPhysicalConnection> connections)
        {
            return Apply(source,new ProjectPhysicalHarnessPlan(connections));
        }
        public static LabProject Apply(LabProject source,ProjectPhysicalHarnessPlan plan)
        {
            if(plan==null) throw new ArgumentNullException(nameof(plan));
            var next=ProjectPhysicalEdits.Copy(source);
            foreach(var net in plan.CreateNets)
            {
                if(next.Graph.Net(net)!=null) throw new ArgumentException("Harness creation would overwrite existing net: "+net);
                next.Graph.AddNet(net,false);
            }
            foreach(var item in plan.Connections)
            {
                RequirePin(next,item.Pin);
                if(next.Graph.Net(item.Net)==null) throw new ArgumentException("Harness destination was not explicitly declared: "+item.Net);
                if(next.BreadboardSeats.Seats.Any(s=>s.Pin.Equals(item.Pin))) throw new ArgumentException("Detach the actual breadboard seat before free-wire harness reassignment: "+item.Pin);
            }
            var changed=new HashSet<PinId>(plan.Connections.Where(c=>next.Graph.NetOf(c.Pin)!=c.Net).Select(c=>c.Pin));
            foreach(var route in next.WireRoutes.Routes.Where(r=>changed.Contains(r.StartPin)||changed.Contains(r.EndPin)).ToArray()) next.WireRoutes.Remove(route.Id);
            foreach(var item in plan.Connections)
            {
                if(next.Graph.NetOf(item.Pin)==item.Net) continue;
                next.Graph.Disconnect(item.Pin);
                next.Graph.Connect(item.Pin,item.Net);
            }
            foreach(var route in plan.Routes)
            {
                RequirePin(next,route.StartPin);
                RequirePin(next,route.EndPin);
                var a=next.Graph.NetOf(route.StartPin);
                var b=next.Graph.NetOf(route.EndPin);
                if(a.IsEmpty||a!=b) throw new ArgumentException("A route cannot create missing electrical connectivity: "+route.Id);
                next.WireRoutes.Add(route);
            }
            return Finish(next);
        }
        public static LabProject Merge(LabProject source,NetId destination,NetId absorbed,bool discardAbsorbedInitial=false)
        {
            var next=ProjectPhysicalEdits.Copy(source);
            if(destination==absorbed) throw new ArgumentException("Two distinct main nets required for explicit merge.");
            var keep=next.Graph.Net(destination)??throw new ArgumentException("Missing destination net.");
            var remove=next.Graph.Net(absorbed)??throw new ArgumentException("Missing absorbed net.");
            if(remove.IsGround&&!keep.IsGround) throw new ArgumentException("Merge would silently change the explicit datum. Select the datum net as destination instead.");
            double left=next.PhysicalSettings.Initial(destination);
            double right=next.PhysicalSettings.Initial(absorbed);
            if(left!=right&&!discardAbsorbedInitial) throw new ArgumentException("Merged nets have different initial potentials; explicitly authorize discarding the absorbed initial condition.");
            var seats=new HashSet<PinId>(next.BreadboardSeats.Seats.Select(s=>s.Pin));
            var pins=remove.Pins.ToArray();
            if(pins.Any(p=>seats.Contains(p))) throw new ArgumentException("Seat-backed copper nets cannot be merged through a free-wire operation.");
            foreach(var pin in pins)
            {
                next.Graph.Disconnect(pin);
                next.Graph.Connect(pin,destination);
            }
            remove.IsGround=false;
            if(!next.Graph.RemoveEmptyNet(absorbed)) throw new InvalidOperationException("Absorbed net could not be removed after explicit rewiring.");
            next.PhysicalSettings=next.PhysicalSettings.Prune(next.Graph);
            return Finish(next);
        }
        public static LabProject Split(LabProject source,NetId original,NetId created,IEnumerable<PinId> terminals)
        {
            var next=ProjectPhysicalEdits.Copy(source);
            var net=next.Graph.Net(original)??throw new ArgumentException("Existing source net required.");
            if(created.IsEmpty||next.Graph.Net(created)!=null) throw new ArgumentException("Split requires an unused explicit main-net identity.");
            var pins=terminals?.ToArray()??throw new ArgumentNullException(nameof(terminals));
            if(pins.Length==0||pins.Length>=net.Pins.Count||pins.Distinct().Count()!=pins.Length) throw new ArgumentException("A split moves a nonempty proper subset of the source terminals.");
            if(pins.Any(p=>next.Graph.NetOf(p)!=original)) throw new ArgumentException("Every split terminal must currently belong to the stated source net.");
            if(pins.Any(p=>next.BreadboardSeats.Seats.Any(s=>s.Pin.Equals(p)))) throw new ArgumentException("Physically seated contacts require their own contact-network operation, not a free-wire split.");
            if(pins.Any(p=>next.Graph.Component(p.Owner)?.Definition.Value=="reference.voltage")) throw new ArgumentException("Moving a reference marker through split is ambiguous. Disconnect/reassign its datum explicitly first.");
            next.Graph.AddNet(created,false);
            foreach(var pin in pins)
            {
                next.Graph.Disconnect(pin);
                next.Graph.Connect(pin,created);
            }
            foreach(var route in next.WireRoutes.Routes.ToArray())
            {
                var a=next.Graph.NetOf(route.StartPin);
                var b=next.Graph.NetOf(route.EndPin);
                if(a.IsEmpty||a!=b) next.WireRoutes.Remove(route.Id);
            }
            next.PhysicalSettings=next.PhysicalSettings.WithInitial(created,next.PhysicalSettings.Initial(original));
            return Finish(next);
        }
        public static LabProject Duplicate(LabProject source,ComponentInstanceId original,ComponentInstanceId created,Placement pose,string reference,bool retainConnections)
        {
            var part=source.PhysicalParts.Require(original);
            var next=ProjectPhysicalEdits.Add(source,created,part,pose,reference);
            if(retainConnections)
            {
                foreach(var name in part.Pins)
                {
                    var net=source.Graph.NetOf(PinId.Of(original,name));
                    if(!net.IsEmpty) next.Graph.Connect(PinId.Of(created,name),net);
                }
            }
            return Finish(next);
        }
        public static LabProject TransformGroup(LabProject source,IEnumerable<ComponentInstanceId> components,double translateX,double translateY,double translateZ,double rotationRadians,double pivotX,double pivotY)
        {
            var next=ProjectPhysicalEdits.Copy(source);
            var ids=components?.ToArray()??throw new ArgumentNullException(nameof(components));
            if(ids.Length==0||ids.Length>40||ids.Distinct().Count()!=ids.Length) throw new ArgumentException("Distinct nonempty bounded physical group required.");
            foreach(double value in new[] {translateX,translateY,translateZ,rotationRadians,pivotX,pivotY})
                if(!double.IsFinite(value)) throw new ArgumentException("Finite rigid group transformation required.");
            if(Math.Abs(rotationRadians)>Math.PI*2) throw new ArgumentException("Group rotation exceeds one full revolution.");
            var moved=new HashSet<ComponentInstanceId>(ids);
            foreach(var id in ids)
            {
                next.PhysicalParts.Require(id);
                if(next.BreadboardSeats.Seats.Any(s=>s.Pin.Owner==id)) throw new ArgumentException("Detach seated parts before rigid free-space group movement.");
                if(!next.Placements.TryGet(id,out var p)) throw new ArgumentException("Missing physical group pose: "+id);
                double x=p.X-pivotX;
                double y=p.Y-pivotY;
                double angle=NormalizeAngle(p.RotationRadians+rotationRadians);
                double px=pivotX+x*Math.Cos(rotationRadians)-y*Math.Sin(rotationRadians)+translateX;
                double py=pivotY+x*Math.Sin(rotationRadians)+y*Math.Cos(rotationRadians)+translateY;
                double pz=p.Z+translateZ;
                if(Math.Abs(px)>.45||Math.Abs(py)>.45||Math.Abs(pz)>.45) throw new ArgumentException("Group transformation exceeds supported workspace.");
                next.Placements.Set(id,new Placement(px,py,pz,angle));
            }
            foreach(var route in next.WireRoutes.Routes.ToArray())
            {
                bool a=moved.Contains(route.StartPin.Owner);
                bool b=moved.Contains(route.EndPin.Owner);
                if(!a&&!b) continue;
                if(a!=b)
                {
                    next.WireRoutes.Set(route.WithControlPoints(Array.Empty<WireRoutePoint>()));
                    continue;
                }
                var transformed=route.ControlPoints.Select(p=> {
                    double x=p.X-pivotX,y=p.Y-pivotY;
                    return new WireRoutePoint(pivotX+x*Math.Cos(rotationRadians)-y*Math.Sin(rotationRadians)+translateX,
                        pivotY+x*Math.Sin(rotationRadians)+y*Math.Cos(rotationRadians)+translateY,p.Z+translateZ);
                });
                next.WireRoutes.Set(route.WithControlPoints(transformed));
            }
            return Finish(next);
        }
        private static double NormalizeAngle(double angle)
        {
            double result=angle%(2*Math.PI);
            if(result>Math.PI) result-=2*Math.PI;
            if(result<-Math.PI) result+=2*Math.PI;
            return result;
        }
        public static ProjectPhysicalHarnessPlan Parse(LabProject source,string text,bool createMissing=false)
        {
            if(source==null) throw new ArgumentNullException(nameof(source));
            if(text==null||text.Length>65536) throw new ArgumentException("Bounded explicit harness text required.");
            var pins=new Dictionary<string,PinId>(StringComparer.Ordinal);
            foreach(var component in source.Graph.Components)
                foreach(var terminal in component.Pins)
                {
                    var pin=PinId.Of(component.Id,terminal.Name);
                    if(!pins.TryAdd(pin.ToString(),pin)) throw new ArgumentException("Ambiguous formatted main pin identity; use the actual pin selector instead.");
                }
            var edits=new List<ProjectPhysicalConnection>();
            var nets=new HashSet<NetId>();
            var rows=text.Replace("\r\n","\n").Replace("\r","\n").Split('\n');
            for(int i=0;i<rows.Length;i++)
            {
                string row=rows[i].Trim();
                if(row.Length==0||row.StartsWith("#",StringComparison.Ordinal)) continue;
                int equals=row.IndexOf('=');
                if(equals<=0||equals!=row.LastIndexOf('=')||equals==row.Length-1) throw new ArgumentException("Harness row "+(i+1)+" must contain exactly actual-pin = main-net.");
                string key=row.Substring(0,equals).Trim();
                string target=row.Substring(equals+1).Trim();
                if(!pins.TryGetValue(key,out var pin)) throw new ArgumentException("Unknown actual terminal on harness row "+(i+1)+": "+key);
                var net=new NetId(target);
                if(source.Graph.Net(net)==null)
                {
                    if(!createMissing) throw new ArgumentException("Unknown destination net on harness row "+(i+1)+"; enable explicit net creation if intended.");
                    nets.Add(net);
                }
                edits.Add(new ProjectPhysicalConnection(pin,net));
            }
            return new ProjectPhysicalHarnessPlan(edits,nets);
        }
        public static string Export(LabProject source)
        {
            var text=new StringBuilder("# Actual main terminal = actual main net; disconnected pins are not assigned\n");
            foreach(var component in source.Graph.Components.OrderBy(c=>c.Id.Value,StringComparer.Ordinal))
                foreach(var terminal in component.Pins)
                {
                    var pin=PinId.Of(component.Id,terminal.Name);
                    var net=source.Graph.NetOf(pin);
                    if(!net.IsEmpty) text.Append(pin).Append(" = ").AppendLine(net.Value);
                }
            return text.ToString();
        }
        public static LabProject RouteNet(LabProject source,NetId net,WireRoutingMode mode,uint color,double radius)
        {
            WireRoute.RequireAppearance(mode,color,radius);
            var next=ProjectPhysicalEdits.Copy(source);
            var node=next.Graph.Net(net)??throw new ArgumentException("Actual main net required for route authoring.");
            var pins=node.Pins.OrderBy(p=>p.ToString(),StringComparer.Ordinal).ToArray();
            if(pins.Length<2) throw new ArgumentException("Two or more actual connected terminals required to show a net tree.");
            foreach(var pin in pins)
            {
                RequirePin(next,pin);
                next.PhysicalParts.Require(pin.Owner);
            }
            var reached=new HashSet<PinId> {pins[0]};
            int serial=0;
            while(reached.Count<pins.Length)
            {
                PinId start=default(PinId),end=default(PinId);
                double shortest=double.PositiveInfinity;
                foreach(var a in reached.OrderBy(p=>p.ToString(),StringComparer.Ordinal))
                    foreach(var b in pins.Where(p=>!reached.Contains(p)))
                    {
                        double distance=Distance(Endpoint(next,a),Endpoint(next,b));
                        if(distance<shortest)
                        {
                            shortest=distance;
                            start=a;
                            end=b;
                        }
                    }
                if(start.IsEmpty||end.IsEmpty) throw new InvalidOperationException("Net routing tree could not find an actual terminal endpoint.");
                reached.Add(end);
                bool existing=next.WireRoutes.Routes.Any(r=>(r.StartPin==start&&r.EndPin==end)||(r.StartPin==end&&r.EndPin==start));
                if(existing) continue;
                string id;
                do { id="physical.tree."+(++serial).ToString(CultureInfo.InvariantCulture); }
                while(next.WireRoutes.Routes.Any(r=>r.Id.Value==id));
                next.WireRoutes.Add(new WireRoute(new WireRouteId(id),start,end,Array.Empty<WireRoutePoint>(),mode,color,radius));
            }
            return Finish(next);
        }
        public static IsolatedPackagePoint Endpoint(LabProject source,PinId pin)
        {
            RequirePin(source,pin);
            var c=source.PhysicalParts.Require(pin.Owner);
            if(!source.Placements.TryGet(pin.Owner,out var pose)) throw new ArgumentException("Actual physical placement required for endpoint.");
            var end=c.LocalEndpoint(pin.PinName);
            double cosine=Math.Cos(pose.RotationRadians),sine=Math.Sin(pose.RotationRadians);
            return new IsolatedPackagePoint(pose.X+end.X*cosine-end.Y*sine,pose.Y+end.X*sine+end.Y*cosine,pose.Z+end.Z);
        }
        public static double Distance(IsolatedPackagePoint a,IsolatedPackagePoint b)
        {
            double x=a.X-b.X,y=a.Y-b.Y,z=a.Z-b.Z;
            return Math.Sqrt(x*x+y*y+z*z);
        }
        private static void RequirePin(LabProject source,PinId pin)
        {
            var component=source.Graph.Component(pin.Owner)??throw new ArgumentException("Unknown main component: "+pin.Owner);
            if(!component.HasPin(pin.PinName)) throw new ArgumentException("Unknown actual main terminal: "+pin);
        }
        private static LabProject Finish(LabProject project)
        {
            project.State=null;
            project.Scope?.Invalidate();
            project.DcSupply?.InvalidateReadbacks();
            project.PhysicalParts.Validate(project.Graph,project.Values);
            project.PhysicalSettings.Validate(project.Graph);
            foreach(var problem in project.Graph.Validate().Where(p=>p.Severity=="error")) throw new ArgumentException(problem.Detail);
            return ProjectPhysicalEdits.Copy(project);
        }
    }
}
