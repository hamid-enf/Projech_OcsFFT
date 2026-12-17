using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Analysis;

namespace Enf.OcsFFT.Core.Lab.Editing
{
    public static class ProjectPhysicalEdits
    {
        public static LabProject Copy(LabProject project)
        {
            if(project==null) throw new ArgumentNullException(nameof(project));
            // VH-01: the FromJson(ToJson()) round-trip that used to run here
            // deep-copied the document and re-validated it by re-parsing — on
            // every drop, move and rotate. Clone is the same deep copy in
            // memory; ContentRefusalDetail runs the loader's content checks
            // and keeps the refusal contract of the old Ok gate (source and
            // physical-package problems still throw directly, as the save
            // path always has).
            string refusal=project.ContentRefusalDetail();
            if(refusal!=null)
                throw new ArgumentException("Main-project transactional copy refused: "+refusal);
            return project.Clone();
        }
        public static LabProject Add(LabProject before,ComponentInstanceId id,ProjectPhysicalPart part,Placement placement,string reference)
        {
            if(part==null) throw new ArgumentNullException(nameof(part));
            var next=Copy(before);
            if(next.Graph.Component(id)!=null) throw new ArgumentException("Main component identity already exists: "+id);
            next.Graph.AddComponent(id,part.Definition,reference);
            next.Graph.SetPins(id,part.Pins.Select((pin,index)=>new PinDefinition(pin,PinElectricalType.Passive,index+1)));
            next.Placements.Set(id,placement);
            next.PhysicalParts.Set(id,part);
            next.PhysicalParts.Validate(next.Graph,next.Values);
            return Finish(next);
        }
        public static LabProject Replace(LabProject before,ComponentInstanceId id,ProjectPhysicalPart replacement)
        {
            if(replacement==null) throw new ArgumentNullException(nameof(replacement));
            var next=Copy(before);
            var old=next.PhysicalParts.Require(id);
            if(old.Pins.Count!=replacement.Pins.Count||old.Pins.Any(pin=>!replacement.Pins.Contains(pin))) throw new ArgumentException("External pin identity cannot change during an in-place model edit.");
            var component=next.Graph.Component(id)??throw new ArgumentException("Missing main graph component.");
            component.Definition=replacement.Definition;
            next.PhysicalParts.Set(id,replacement);
            ResetChangedEndpointRoutes(before,next,id);
            next.PhysicalParts.Validate(next.Graph,next.Values);
            return Finish(next);
        }
        public static LabProject Move(LabProject before,ComponentInstanceId id,Placement placement)
        {
            var next=Copy(before);
            next.PhysicalParts.Require(id);
            if(next.BreadboardSeats.ContainsOwner(id)
                &&(!next.Placements.TryGet(id,out var current)||!current.Equals(placement)))
                throw new ArgumentException("Detach actual breadboard seats before free-space movement of a retained part.");
            next.Placements.Set(id,placement);
            ResetChangedEndpointRoutes(before,next,id);
            return Finish(next);
        }
        public static LabProject Remove(LabProject before,ComponentInstanceId id)
        {
            var next=Copy(before);
            next.PhysicalParts.Require(id);
            if(next.BreadboardSeats.Seats.Any(s=>s.Pin.Owner==id)) throw new ArgumentException("Detach actual physical seats before this edit; no hidden seat/copper changes are performed.");
            next.Graph.RemoveComponent(id);
            next.PhysicalParts.Remove(id);
            next.Placements.Remove(id);
            next.Breadboards.Unmount(id);
            foreach(var route in next.WireRoutes.Routes.Where(r=>r.StartPin.Owner==id||r.EndPin.Owner==id).ToArray()) next.WireRoutes.Remove(route.Id);
            foreach(var net in next.Graph.Nets.Where(n=>n.Pins.Count==0&&!n.IsGround).ToArray()) next.Graph.RemoveEmptyNet(net.Id);
            next.PhysicalSettings=next.PhysicalSettings.Prune(next.Graph);
            return Finish(next);
        }
        public static LabProject Connect(LabProject before,PinId pin,NetId node,bool create=false,bool ground=false)
        {
            var next=Copy(before);
            RequirePin(next,pin);
            if(next.Graph.Net(node)==null)
            {
                if(!create) throw new ArgumentException("Target main net does not exist.");
                next.Graph.AddNet(node,ground);
            }
            else if(ground&&!next.Graph.Net(node).IsGround) throw new ArgumentException("Existing net ground status must be edited explicitly.");
            if(next.Graph.NetOf(pin)==node) return next;
            RequireFreeTerminal(next,pin);
            RemoveTerminalRoutes(next,pin);
            next.Graph.Disconnect(pin);
            next.Graph.Connect(pin,node);
            return Finish(next);
        }
        public static LabProject Disconnect(LabProject before,PinId pin)
        {
            var next=Copy(before);
            RequirePin(next,pin);
            RequireFreeTerminal(next,pin);
            RemoveTerminalRoutes(next,pin);
            if(!next.Graph.Disconnect(pin)) throw new ArgumentException("Selected actual pin has no main-net connection.");
            return Finish(next);
        }
        public static LabProject SetDatum(LabProject before,NetId reference)
        {
            var next=Copy(before);
            if(next.Graph.Net(reference)==null) throw new ArgumentException("Datum must name an existing main net.");
            foreach(var net in next.Graph.Nets) net.IsGround=net.Id==reference;
            if(next.PhysicalSettings.Initial(reference)!=0) next.PhysicalSettings=next.PhysicalSettings.WithInitial(reference,0);
            return Finish(next);
        }
        public static LabProject SetSettings(LabProject before,ProjectPhysicalSettings settings)
        {
            var next=Copy(before);
            settings?.Validate(next.Graph);
            next.PhysicalSettings=settings??throw new ArgumentNullException(nameof(settings));
            return Finish(next);
        }
        public static LabProject ImportAssembly(PhysicalAssemblyDocument document)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            if(document.Components.Any(c=>c.Infrastructure!=null)) throw new ArgumentException("A compiled infrastructure assembly cannot replace the authoritative boards/equipment project. Reopen its main .ocslab document instead.");
            var next=new LabProject {Title="Imported physical network · "+document.Id};
            foreach(var node in document.Nodes) next.Graph.AddNet(new NetId("assembly."+node.Id),node.Id=="0");
            foreach(var part in document.Components)
            {
                var id=new ComponentInstanceId("assembly."+part.Id);
                var definition=new ProjectPhysicalPart("import."+part.FamilyName.ToLowerInvariant(),part.FamilyName,part);
                next.Graph.AddComponent(id,definition.Definition,part.Id);
                next.Graph.SetPins(id,part.PinIds.Select((pin,index)=>new PinDefinition(pin,PinElectricalType.Passive,index+1)));
                next.PhysicalParts.Set(id,definition);
                next.Placements.Set(id,new Placement(part.Pose.X,part.Pose.Y,part.Pose.Z,part.Pose.Degrees*Math.PI/180));
                foreach(var pin in part.PinIds) next.Graph.Connect(PinId.Of(id,pin),new NetId("assembly."+part.Node(pin)));
            }
            next.PhysicalSettings=new ProjectPhysicalSettings(document.Step,document.Duration,document.Nodes.Select(n=>new KeyValuePair<string,double>("assembly."+n.Id,n.InitialVolts)));
            return Finish(next);
        }
        private static void ResetChangedEndpointRoutes(LabProject before,LabProject after,ComponentInstanceId id)
        {
            var routes=after.WireRoutes.Routes.Where(r=>r.StartPin.Owner==id||r.EndPin.Owner==id).ToArray();
            if(routes.Length==0) return;
            var changed=new HashSet<PinId>();
            foreach(string name in after.PhysicalParts.Require(id).Pins)
            {
                var pin=PinId.Of(id,name);
                var oldEnd=ProjectPhysicalHarness.Endpoint(before,pin);
                var newEnd=ProjectPhysicalHarness.Endpoint(after,pin);
                if(oldEnd.X!=newEnd.X||oldEnd.Y!=newEnd.Y||oldEnd.Z!=newEnd.Z) changed.Add(pin);
            }
            foreach(var route in routes)
                if(changed.Contains(route.StartPin)||changed.Contains(route.EndPin))
                    after.WireRoutes.Set(route.WithControlPoints(Array.Empty<WireRoutePoint>()));
        }
        private static void RequirePin(LabProject project,PinId pin)
        {
            var owner=project.Graph.Component(pin.Owner);
            if(pin.IsEmpty||owner==null||!owner.HasPin(pin.PinName))
                throw new ArgumentException("Existing exact main-project terminal identity required.");
        }
        private static void RequireFreeTerminal(LabProject project,PinId pin)
        {
            if(project.BreadboardSeats.Contains(pin))
                throw new ArgumentException("Detach the actual breadboard seat before free-wire terminal reassignment.");
        }
        private static void RemoveTerminalRoutes(LabProject project,PinId pin)
        {
            foreach(var route in project.WireRoutes.Routes.Where(r=>r.StartPin.Equals(pin)||r.EndPin.Equals(pin)).ToArray()) project.WireRoutes.Remove(route.Id);
        }
        private static LabProject Finish(LabProject project)
        {
            project.State=null;
            project.Scope?.Invalidate();
            project.DcSupply?.InvalidateReadbacks();
            project.PhysicalParts.Validate(project.Graph,project.Values);
            project.PhysicalSettings.Validate(project.Graph);
            var invalidSeat=project.BreadboardSeats.Validate(project.Graph,project.Placements,project.Breadboards,
                project.Values,project.PhysicalParts).FirstOrDefault(problem=>!string.Equals(problem.Severity,"warning",StringComparison.Ordinal));
            if(invalidSeat!=null)
                throw new ArgumentException("Edited document would invalidate retained physical seating: "+invalidSeat.Object+"; "+invalidSeat.Detail);
            return project;
        }
    }
}
