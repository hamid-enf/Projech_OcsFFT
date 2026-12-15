using System;
using System.Collections.Generic;
using System.Linq;

namespace Enf.OcsFFT.Core.Lab.Domain
{
    public static class PhysicalAssemblyEdits
    {
        private static AssemblyComponent Copy(AssemblyComponent part,AssemblyPose pose,IEnumerable<KeyValuePair<string,string>> terminals)
        {
            return new AssemblyComponent(part.Id,part.Primitive,part.Value,part.SeriesOhms,part.Length,part.Width,part.Height,part.Instrumented,part.Coupled,part.Drive,part.Environment,pose,terminals,part.BodyMaterial,part.LeadMaterial,part.BodyEvidence,part.Analog,part.Infrastructure);
        }
        private static PhysicalAssemblyDocument Rebuild(PhysicalAssemblyDocument before,IEnumerable<AssemblyNode> nodes,IEnumerable<AssemblyComponent> parts)
        {
            return new PhysicalAssemblyDocument(before.Id,before.Step,before.Duration,nodes,parts);
        }
        private static AssemblyComponent Require(PhysicalAssemblyDocument document,string component)
        {
            return document.Components.SingleOrDefault(c=>c.Id==component)??throw new ArgumentException("No such stable assembly component: "+component);
        }
        public static PhysicalAssemblyDocument Move(PhysicalAssemblyDocument document,string component,AssemblyPose pose)
        {
            if(document==null||pose==null) throw new ArgumentNullException();
            var selected=Require(document,component);
            return Rebuild(document,document.Nodes,document.Components.Select(c=>ReferenceEquals(c,selected)?Copy(c,pose,c.Terminals):c));
        }
        public static PhysicalAssemblyDocument Rewire(PhysicalAssemblyDocument document,string component,string pin,string node)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var selected=Require(document,component);
            if(!selected.Terminals.ContainsKey(pin)||!document.Nodes.Any(n=>n.Id==node)) throw new ArgumentException("Existing explicit pin and target node required.");
            var mapping=selected.Terminals.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
            mapping[pin]=node;
            var parts=document.Components.Select(c=>ReferenceEquals(c,selected)?Copy(c,c.Pose,mapping):c).ToArray();
            var used=new HashSet<string>(parts.SelectMany(c=>c.Terminals.Values),StringComparer.Ordinal) {"0"};
            return Rebuild(document,document.Nodes.Where(n=>used.Contains(n.Id)),parts);
        }
        public static PhysicalAssemblyDocument SplitTerminal(PhysicalAssemblyDocument document,string component,string pin,string newNode,double initialVolts)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var selected=Require(document,component);
            if(!selected.Terminals.ContainsKey(pin)||document.Nodes.Any(n=>n.Id==newNode)) throw new ArgumentException("Existing terminal and distinct new node identity required.");
            var created=new AssemblyNode(newNode,initialVolts);
            var mapping=selected.Terminals.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
            mapping[pin]=newNode;
            var parts=document.Components.Select(c=>ReferenceEquals(c,selected)?Copy(c,c.Pose,mapping):c).ToArray();
            var used=new HashSet<string>(parts.SelectMany(c=>c.Terminals.Values),StringComparer.Ordinal) {"0"};
            return Rebuild(document,document.Nodes.Concat(new[] {created}).Where(n=>used.Contains(n.Id)),parts);
        }
        public static PhysicalAssemblyDocument MergeNodes(PhysicalAssemblyDocument document,string keep,string remove,double explicitInitialVolts)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            if(keep==remove||remove=="0"||!document.Nodes.Any(n=>n.Id==keep)||!document.Nodes.Any(n=>n.Id==remove)) throw new ArgumentException("Two distinct existing nodes required; reference node cannot be removed.");
            var replacement=new AssemblyNode(keep,explicitInitialVolts);
            var parts=document.Components.Select(c=>Copy(c,c.Pose,c.Terminals.Select(p=>new KeyValuePair<string,string>(p.Key,p.Value==remove?keep:p.Value)))).ToArray();
            var nodes=document.Nodes.Where(n=>n.Id!=remove).Select(n=>n.Id==keep?replacement:n);
            return Rebuild(document,nodes,parts);
        }
        public static PhysicalAssemblyDocument SetInitial(PhysicalAssemblyDocument document,string node,double initialVolts)
        {
            if(document==null||!document.Nodes.Any(n=>n.Id==node)) throw new ArgumentException("Existing node required.");
            var replacement=new AssemblyNode(node,initialVolts);
            return Rebuild(document,document.Nodes.Select(n=>n.Id==node?replacement:n),document.Components);
        }
        public static PhysicalAssemblyDocument Remove(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            Require(document,component);
            var parts=document.Components.Where(c=>c.Id!=component).ToArray();
            var used=new HashSet<string>(parts.SelectMany(c=>c.Terminals.Values),StringComparer.Ordinal) {"0"};
            return Rebuild(document,document.Nodes.Where(n=>used.Contains(n.Id)),parts);
        }
        public static PhysicalAssemblyDocument Add(PhysicalAssemblyDocument document,AssemblyComponent component,IEnumerable<AssemblyNode> newNodes)
        {
            if(document==null||component==null||newNodes==null) throw new ArgumentNullException();
            return Rebuild(document,document.Nodes.Concat(newNodes),document.Components.Concat(new[] {component}));
        }
    }
}
