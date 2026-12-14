using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class OpticalCouplerAttachment
    {
        public string Pin { get; }
        public string Node { get; }
        public IReadOnlyList<string> ExternalTerminals { get; }
        internal OpticalCouplerAttachment(PhysicalAssemblyDocument document,AssemblyComponent device,string pin)
        {
            Pin=pin;
            Node=device.Node(pin);
            ExternalTerminals=Array.AsReadOnly(document.Components.Where(p=>p.Id!=device.Id).SelectMany(p=>p.Terminals.Where(t=>t.Value==Node).Select(t=>p.Id+":"+t.Key)).ToArray());
        }
    }
    public sealed class OpticalCouplerTopologyReview
    {
        public string Component { get; }
        public bool SharedReturnNode { get; }
        public bool HasExternalConductiveReturnPath { get; }
        public int UnclassifiedComponents { get; }
        public IReadOnlyList<string> ExternalReturnPath { get; }
        public IReadOnlyList<OpticalCouplerAttachment> Attachments { get; }
        public IReadOnlyList<string> Warnings { get; }
        public OpticalCouplerTopologyReview(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var device=document.Components.Single(p=>p.Id==component);
            if(device.Analog?.OpticalCoupler==null) throw new ArgumentException("Actual independently constructed optical device required.");
            Component=component;
            string input=device.Node("K"),output=device.Node("E");
            SharedReturnNode=input==output;
            var graph=document.Nodes.ToDictionary(n=>n.Id,n=>new List<(string node,string branch)>(),StringComparer.Ordinal);
            int unknown=0;
            foreach(var part in document.Components.Where(p=>p.Id!=device.Id))
            {
                if(part.Primitive is AssemblyPrimitive.Resistor or AssemblyPrimitive.VoltageDriver or AssemblyPrimitive.Inductor)
                {
                    string p=part.Node("P"),n=part.Node("N");
                    graph[p].Add((n,part.Id));
                    graph[n].Add((p,part.Id));
                }
                else if(part.Primitive!=AssemblyPrimitive.Capacitor) unknown++;
            }
            var queue=new Queue<string>();
            var seen=new HashSet<string>(StringComparer.Ordinal) {input};
            var parent=new Dictionary<string,(string previous,string branch)>(StringComparer.Ordinal);
            queue.Enqueue(input);
            while(queue.Count>0&&!seen.Contains(output))
            {
                string current=queue.Dequeue();
                foreach(var edge in graph[current])
                {
                    if(!seen.Add(edge.node)) continue;
                    parent.Add(edge.node,(current,edge.branch));
                    queue.Enqueue(edge.node);
                }
            }
            var path=new List<string>();
            if(seen.Contains(output)&&input!=output)
            {
                string current=output;
                while(current!=input)
                {
                    var edge=parent[current];
                    path.Add(edge.branch);
                    current=edge.previous;
                }
                path.Reverse();
            }
            HasExternalConductiveReturnPath=seen.Contains(output);
            UnclassifiedComponents=unknown;
            ExternalReturnPath=path.AsReadOnly();
            Attachments=Array.AsReadOnly(OpticalCouplerModel.Pins.Select(pin=>new OpticalCouplerAttachment(document,device,pin)).ToArray());
            var warnings=new List<string>();
            if(SharedReturnNode) warnings.Add("Actual K and E returns are the same graph node; no external electrical separation exists.");
            else if(HasExternalConductiveReturnPath) warnings.Add("An explicit external R/inductor/finite-source return path connects K to E; a large source resistance is still a conductive path.");
            else warnings.Add("No path through the classified external R/inductor/finite-source subgraph was found. This is not proof of safety isolation or absence of all electrical coupling.");
            if(unknown>0) warnings.Add("Other nonprimitive components were not collapsed into a DC graph: absence of a classified path must not be interpreted as disconnection.");
            if(device.Node("A")==device.Node("K")) warnings.Add("A and K are explicitly shorted by node identity; no forward LED terminal voltage can develop.");
            if(device.Node("C")==device.Node("E")) warnings.Add("C and E are explicitly shorted by node identity; photo-controlled conductance cannot develop an output voltage across that short.");
            foreach(var pin in Attachments.Where(p=>p.ExternalTerminals.Count==0)) warnings.Add(pin.Pin+" has no external attached terminal; its actual voltage follows internal finite paths/fields, not an inferred ideal rail.");
            Warnings=warnings.AsReadOnly();
        }
        public string Describe()
        {
            var text=new StringBuilder(Component+" actual four-pin optical topology / return-path inventory\n");
            foreach(var p in Attachments)
                text.AppendLine(p.Pin+" -> "+p.Node+" | actual external terminals: "+(p.ExternalTerminals.Count==0?"none":string.Join("; ",p.ExternalTerminals)));
            text.AppendLine("Shared K/E node "+SharedReturnNode+"; classified external conductive return path "+HasExternalConductiveReturnPath+"; unclassified nonprimitive components "+UnclassifiedComponents);
            if(ExternalReturnPath.Count>0) text.AppendLine("One actual shortest-in-edge-count external K-to-E path: "+string.Join(" -> ",ExternalReturnPath));
            foreach(string warning in Warnings) text.AppendLine("Review: "+warning);
            text.AppendLine("This is exact graph connectivity, not resistance estimation, current-path exclusivity or electromagnetic-field inference. Inductors count as DC conductive branches; capacitors do not, although their displacement current still matters dynamically. Actual finite EMF sources count with their real series resistance. The selected optical enclosure itself is excluded from this external path search, but its FOUR internal leakage/C barrier paths remain explicitly present in the electrical law: even an externally separated circuit is not ideal isolation. Package placement, lead proximity and graphical wire crossings never join nodes automatically. No creepage, dielectric withstand or CMTI rating is established.");
            return text.ToString();
        }
        public string Csv()
        {
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("pin,node,actual_external_attachments\n");
            foreach(var p in Attachments) text.AppendLine(string.Join(",",p.Pin,Q(p.Node),Q(string.Join(";",p.ExternalTerminals))));
            return text.ToString();
        }
    }
}
