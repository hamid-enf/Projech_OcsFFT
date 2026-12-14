using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Editing;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ProjectPhysicalNetReview
    {
        public NetId Id { get; }
        public bool IsDatum { get; }
        public IReadOnlyList<PinId> Pins { get; }
        public IReadOnlyList<ComponentInstanceId> Owners { get; }
        public int RouteCount { get; }
        public int VisibleGroups { get; }
        public double InitialVolts { get; }
        public ProjectPhysicalNetReview(LabProject project,Net net)
        {
            Id=net.Id;
            IsDatum=net.IsGround;
            Pins=Array.AsReadOnly(net.Pins.OrderBy(p=>p.ToString(),StringComparer.Ordinal).ToArray());
            Owners=Array.AsReadOnly(Pins.Select(p=>p.Owner).Distinct().OrderBy(p=>p.Value,StringComparer.Ordinal).ToArray());
            InitialVolts=project.PhysicalSettings.Initial(net.Id);
            var wires=project.WireRoutes.Routes.Where(r=>Pins.Contains(r.StartPin)&&Pins.Contains(r.EndPin)).ToArray();
            RouteCount=wires.Length;
            var unseen=new HashSet<PinId>(Pins);
            int groups=0;
            while(unseen.Count>0)
            {
                groups++;
                var queue=new Queue<PinId>();
                var first=unseen.OrderBy(p=>p.ToString(),StringComparer.Ordinal).First();
                unseen.Remove(first);
                queue.Enqueue(first);
                while(queue.Count>0)
                {
                    var pin=queue.Dequeue();
                    foreach(var route in wires)
                    {
                        PinId other=route.StartPin==pin?route.EndPin:route.EndPin==pin?route.StartPin:default(PinId);
                        if(!other.IsEmpty&&unseen.Remove(other)) queue.Enqueue(other);
                    }
                }
            }
            VisibleGroups=groups;
        }
    }
    public sealed class ProjectPhysicalRouteReview
    {
        public WireRouteId Id { get; }
        public NetId Net { get; }
        public double? EndpointDistance { get; }
        public double? AuthoredPolylineLength { get; }
        public bool ElectricalConnection { get; }
        public string Detail { get; }
        public ProjectPhysicalRouteReview(LabProject project,WireRoute route)
        {
            Id=route.Id;
            Net=project.Graph.NetOf(route.StartPin);
            ElectricalConnection=!Net.IsEmpty&&Net==project.Graph.NetOf(route.EndPin);
            try
            {
                var start=ProjectPhysicalHarness.Endpoint(project,route.StartPin);
                var end=ProjectPhysicalHarness.Endpoint(project,route.EndPin);
                EndpointDistance=ProjectPhysicalHarness.Distance(start,end);
                double length=0;
                var prior=start;
                foreach(var point in route.ControlPoints)
                {
                    var current=new IsolatedPackagePoint(point.X,point.Y,point.Z);
                    length+=ProjectPhysicalHarness.Distance(prior,current);
                    prior=current;
                }
                length+=ProjectPhysicalHarness.Distance(prior,end);
                AuthoredPolylineLength=length;
                Detail="Authored-control polyline only; automatic routed/smoothed length, conductor resistance, inductance and dielectric ratings are not inferred.";
            }
            catch(ArgumentException ex)
            {
                Detail="Physical endpoint unavailable: "+ex.Message;
            }
        }
    }
    public sealed class ProjectPhysicalTopology
    {
        public IReadOnlyList<ProjectPhysicalNetReview> Nets { get; }
        public IReadOnlyList<ProjectPhysicalRouteReview> Routes { get; }
        public IReadOnlyList<PinId> Disconnected { get; }
        public IReadOnlyList<string> Warnings { get; }
        public int ComponentCount { get; }
        private readonly LabProject _snapshot;
        private ProjectPhysicalTopology(LabProject snapshot)
        {
            _snapshot=snapshot;
            ComponentCount=snapshot.Graph.Components.Count;
            Nets=Array.AsReadOnly(snapshot.Graph.Nets.OrderBy(n=>n.Id.Value,StringComparer.Ordinal).Select(n=>new ProjectPhysicalNetReview(snapshot,n)).ToArray());
            Routes=Array.AsReadOnly(snapshot.WireRoutes.Routes.Select(r=>new ProjectPhysicalRouteReview(snapshot,r)).ToArray());
            var disconnected=new List<PinId>();
            var warnings=new List<string>();
            foreach(var component in snapshot.Graph.Components)
            {
                foreach(var terminal in component.Pins)
                {
                    var pin=PinId.Of(component.Id,terminal.Name);
                    if(snapshot.Graph.NetOf(pin).IsEmpty) disconnected.Add(pin);
                }
                if(!snapshot.PhysicalParts.TryGet(component.Id,out var retained)) continue;
                var c=retained.Construction();
                foreach(var group in component.Pins.GroupBy(p=>snapshot.Graph.NetOf(PinId.Of(component.Id,p.Name))))
                {
                    if(group.Key.IsEmpty||group.Count()<2) continue;
                    warnings.Add(component.Id+": terminals "+string.Join(", ",group.Select(p=>p.Name))+" share actual net "+group.Key+". This is an explicit short, not a pinout correction.");
                }
                if(c.Analog?.DigitalPot!=null)
                    CheckDistinctSupply(component,"VDD","VSS",warnings);
                if(c.Analog?.Amplifier!=null)
                    CheckDistinctSupply(component,"V+","V-",warnings);
                if(c.Analog?.Transformer!=null)
                {
                    for(int i=1;i<=c.Analog.Transformer.WindingCount;i++)
                    {
                        var a=snapshot.Graph.NetOf(PinId.Of(component.Id,"W"+i+"D"));
                        var b=snapshot.Graph.NetOf(PinId.Of(component.Id,"W"+i+"E"));
                        if(!a.IsEmpty&&a==b) warnings.Add(component.Id+": winding "+i+" is explicitly short-circuited; coupled winding current is still a state, never automatically removed.");
                    }
                }
            }
            foreach(var net in Nets)
            {
                if(net.Pins.Count==0) warnings.Add(net.Id+": empty main net; it is not automatically a physical terminal or a datum.");
                else if(net.Pins.Count==1) warnings.Add(net.Id+": one-terminal main net. An explicit dangling branch is not a connection to ground.");
                if(net.VisibleGroups>1) warnings.Add(net.Id+": graph connectivity is complete, but saved presentation routes leave "+net.VisibleGroups+" visible groups. Use explicit net-tree authoring to show it; geometry does not create connectivity.");
            }
            foreach(var route in Routes)
                if(!route.ElectricalConnection) warnings.Add(route.Id+": route endpoints are not backed by a shared actual main net.");
            Disconnected=Array.AsReadOnly(disconnected.ToArray());
            Warnings=Array.AsReadOnly(warnings.ToArray());
        }
        private void CheckDistinctSupply(ComponentInstance component,string positive,string negative,List<string> warnings)
        {
            var a=_snapshot.Graph.NetOf(PinId.Of(component.Id,positive));
            var b=_snapshot.Graph.NetOf(PinId.Of(component.Id,negative));
            if(!a.IsEmpty&&a==b) warnings.Add(component.Id+": both supply rails share net "+a+". No assumed external power supply will be added.");
        }
        public static ProjectPhysicalTopology Inspect(LabProject project)
        {
            return new ProjectPhysicalTopology(ProjectPhysicalEdits.Copy(project));
        }
        public IReadOnlyList<PinId> ConnectedTo(PinId pin)
        {
            var net=_snapshot.Graph.NetOf(pin);
            if(net.IsEmpty) return Array.Empty<PinId>();
            return Nets.Single(n=>n.Id==net).Pins.Where(p=>p!=pin).ToArray();
        }
        public IReadOnlyList<WireRouteId> VisiblePath(PinId start,PinId end)
        {
            if(start==end) return Array.Empty<WireRouteId>();
            var net=_snapshot.Graph.NetOf(start);
            if(net.IsEmpty||net!=_snapshot.Graph.NetOf(end)) throw new ArgumentException("Visible route path requires terminals already sharing an actual electrical net.");
            var routes=_snapshot.WireRoutes.Routes.Where(r=>_snapshot.Graph.NetOf(r.StartPin)==net&&_snapshot.Graph.NetOf(r.EndPin)==net).ToArray();
            var queue=new Queue<PinId>();
            var visited=new HashSet<PinId> {start};
            var parents=new Dictionary<PinId,(PinId parent,WireRouteId route)>();
            queue.Enqueue(start);
            while(queue.Count>0)
            {
                var current=queue.Dequeue();
                if(current==end) break;
                foreach(var route in routes)
                {
                    PinId other=route.StartPin==current?route.EndPin:route.EndPin==current?route.StartPin:default(PinId);
                    if(other.IsEmpty||!visited.Add(other)) continue;
                    parents.Add(other,(current,route.Id));
                    queue.Enqueue(other);
                }
            }
            if(!parents.ContainsKey(end)) throw new InvalidOperationException("Actual electrical connectivity exists, but no complete saved visible-route path joins these pins.");
            var path=new List<WireRouteId>();
            var cursor=end;
            while(cursor!=start)
            {
                var prior=parents[cursor];
                path.Add(prior.route);
                cursor=prior.parent;
            }
            path.Reverse();
            return path.AsReadOnly();
        }
        public string Describe()
        {
            var text=new StringBuilder("MAIN physical topology / presentation review\n");
            text.Append("Components: ").Append(ComponentCount).Append("; nets: ").Append(Nets.Count).Append("; routes: ").Append(Routes.Count).AppendLine();
            text.AppendLine("This report is graph incidence and saved presentation geometry only. Crossing bodies do not imply galvanic continuity; a transformer, optocoupler or relay is never treated as a resistor merely because it has several pins.");
            foreach(var net in Nets)
            {
                text.Append(net.Id).Append(net.IsDatum?" [explicit datum]":"").Append(" initial ").Append(N(net.InitialVolts)).AppendLine(" V");
                foreach(var pin in net.Pins) text.Append("  ").AppendLine(pin.ToString());
            }
            if(Disconnected.Count>0)
            {
                text.AppendLine("Disconnected actual terminals:");
                foreach(var pin in Disconnected) text.Append("  ").AppendLine(pin.ToString());
            }
            foreach(var warning in Warnings) text.Append("REVIEW: ").AppendLine(warning);
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("main_net,explicit_datum,initial_V,main_pin,visible_route_groups\n");
            foreach(var net in Nets)
            {
                if(net.Pins.Count==0) text.Append(Q(net.Id.Value)).Append(',').Append(net.IsDatum?"true":"false").Append(',').Append(N(net.InitialVolts)).Append(",,").Append(net.VisibleGroups).AppendLine();
                foreach(var pin in net.Pins)
                    text.Append(Q(net.Id.Value)).Append(',').Append(net.IsDatum?"true":"false").Append(',').Append(N(net.InitialVolts)).Append(',').Append(Q(pin.ToString())).Append(',').Append(net.VisibleGroups).AppendLine();
            }
            foreach(var pin in Disconnected) text.Append(",false,,").Append(Q(pin.ToString())).AppendLine(",0");
            return text.ToString();
        }
        public string RoutesCsv()
        {
            var text=new StringBuilder("route,main_net,backed_by_electrical_net,endpoint_chord_m,authored_control_polyline_m,scope\n");
            foreach(var route in Routes)
                text.Append(Q(route.Id.Value)).Append(',').Append(Q(route.Net.Value??"")).Append(',').Append(route.ElectricalConnection?"true":"false").Append(',')
                    .Append(route.EndpointDistance.HasValue?N(route.EndpointDistance.Value):"").Append(',')
                    .Append(route.AuthoredPolylineLength.HasValue?N(route.AuthoredPolylineLength.Value):"").Append(',').Append(Q(route.Detail)).AppendLine();
            return text.ToString();
        }
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
