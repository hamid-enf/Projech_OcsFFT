using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Parts
{
    public sealed class DiscreteNetworkNodeAudit
    {
        public string Node { get; }
        public bool IsPort { get; }
        public int Resistors { get; }
        public int Capacitors { get; }
        public int Inductors { get; }
        public int Degree => Resistors+Capacitors+Inductors;
        public bool HasDcPathToPort { get; }
        internal DiscreteNetworkNodeAudit(string node,bool port,int r,int c,int l,bool dc)
        { Node=node; IsPort=port; Resistors=r; Capacitors=c; Inductors=l; HasDcPathToPort=dc; }
    }
    /// <summary>Exact graph facts only. No node merging changes the saved
    /// topology, no degree/count is promoted to a model-order assertion.</summary>
    public sealed class DiscreteNetworkTopologyAudit
    {
        public IReadOnlyList<DiscreteNetworkNodeAudit> Nodes { get; }
        public IReadOnlyList<string> Warnings { get; }
        public IReadOnlyList<string> PortSeparatingBranches { get; }
        public int ResistorCount { get; }
        public int CapacitorCount { get; }
        public int InductorCount { get; }
        public bool DcPortsConnected { get; }
        public bool DcPortsShortedByInductors { get; }
        public int InductorConstraintCycles { get; }
        public int FloatingDcNodeCount { get; }
        public int IndependentGraphCycles { get; }
        private DiscreteNetworkTopologyAudit(DiscretePassiveNetwork topology)
        {
            if(topology==null) throw new ArgumentNullException(nameof(topology));
            var dc=Adjacency(topology,true,false,null);
            var inductors=Adjacency(topology,false,true,null);
            var dcA=Reach(topology.PortA,dc);
            var dcB=Reach(topology.PortB,dc);
            var shortA=Reach(topology.PortA,inductors);
            DcPortsConnected=dcA.Contains(topology.PortB);
            DcPortsShortedByInductors=shortA.Contains(topology.PortB);
            int r=0,c=0,l=0;
            foreach(var row in topology.Branches)
            {
                if(row.Kind==ElementKind.Resistor) r++;
                else if(row.Kind==ElementKind.Capacitor) c++;
                else l++;
            }
            ResistorCount=r; CapacitorCount=c; InductorCount=l;
            IndependentGraphCycles=topology.Branches.Count-topology.Nodes.Count+1;
            int components=0; var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach(string node in topology.Nodes)
            {
                if(seen.Contains(node)) continue;
                components++;
                foreach(string item in Reach(node,inductors)) seen.Add(item);
            }
            InductorConstraintCycles=l-topology.Nodes.Count+components;
            var nodeRows=new List<DiscreteNetworkNodeAudit>(); int floating=0;
            foreach(string node in topology.Nodes)
            {
                int nr=0,nc=0,nl=0;
                foreach(var row in topology.Branches)
                {
                    if(!Same(node,row.A)&&!Same(node,row.B)) continue;
                    if(row.Kind==ElementKind.Resistor) nr++;
                    else if(row.Kind==ElementKind.Capacitor) nc++;
                    else nl++;
                }
                bool port=Same(node,topology.PortA)||Same(node,topology.PortB);
                bool hasDc=dcA.Contains(node)||dcB.Contains(node);
                if(!hasDc) floating++;
                nodeRows.Add(new DiscreteNetworkNodeAudit(node,port,nr,nc,nl,hasDc));
            }
            FloatingDcNodeCount=floating;
            var separating=new List<string>();
            foreach(var row in topology.Branches)
            {
                var without=Adjacency(topology,false,false,row.Name);
                if(!Reach(topology.PortA,without).Contains(topology.PortB)) separating.Add(row.Name);
            }
            var warnings=new List<string>();
            if(!DcPortsConnected) warnings.Add("Ports are disconnected at exact DC when capacitors open; an isolated one-ampere DC test has no finite terminal voltage.");
            if(DcPortsShortedByInductors) warnings.Add("At exact DC an all-inductor path shorts the ports. A driven voltage constraint may conflict; nominal inductance is not a DC resistance.");
            if(floating>0) warnings.Add(floating.ToString(CultureInfo.InvariantCulture)+" internal nodes have no resistive/inductive DC path to either external port. A DC initialization may have undetermined voltages; no leakage/gmin is synthesized.");
            if(InductorConstraintCycles>0) warnings.Add(InductorConstraintCycles.ToString(CultureInfo.InvariantCulture)+" graph-independent all-inductor constraint cycles can leave individual DC currents undetermined. No current split is guessed.");
            foreach(var node in nodeRows)
                if(!node.IsPort&&node.Degree==1) warnings.Add("Internal leaf "+node.Node+" has only one incident branch. It is retained exactly; the importer never deletes a dangling storage/loss branch.");
            Nodes=new ReadOnlyCollection<DiscreteNetworkNodeAudit>(nodeRows);
            Warnings=warnings.AsReadOnly(); PortSeparatingBranches=separating.AsReadOnly();
        }
        public static DiscreteNetworkTopologyAudit Inspect(DiscretePassiveNetwork topology)
        { return new DiscreteNetworkTopologyAudit(topology); }
        private static bool Same(string a,string b) { return a.Equals(b,StringComparison.OrdinalIgnoreCase); }
        private static Dictionary<string,List<string>> Adjacency(DiscretePassiveNetwork topology,bool dc,bool onlyInductors,string omitted)
        {
            var result=new Dictionary<string,List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach(string node in topology.Nodes) result.Add(node,new List<string>());
            foreach(var row in topology.Branches)
            {
                if(Same(row.Name,omitted??"")) continue;
                if(dc&&row.Kind==ElementKind.Capacitor||onlyInductors&&row.Kind!=ElementKind.Inductor) continue;
                result[row.A].Add(row.B); result[row.B].Add(row.A);
            }
            return result;
        }
        private static HashSet<string> Reach(string start,Dictionary<string,List<string>> adjacency)
        {
            var visited=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {start};
            var queue=new Queue<string>(); queue.Enqueue(start);
            while(queue.Count>0)
            {
                string node=queue.Dequeue();
                foreach(string next in adjacency[node]) if(visited.Add(next)) queue.Enqueue(next);
            }
            return visited;
        }
        public string Describe()
        {
            var text=new StringBuilder("LITERAL TOPOLOGY STRUCTURAL AUDIT — graph facts, not measured validation\n");
            text.Append("R / C / L branch counts: ").Append(ResistorCount).Append(" / ").Append(CapacitorCount).Append(" / ").Append(InductorCount).AppendLine();
            text.Append("Independent graph cycles ").Append(IndependentGraphCycles).Append("; all-inductor cycles ").Append(InductorConstraintCycles).AppendLine();
            text.Append("DC ports connected ").Append(DcPortsConnected).Append("; all-inductor DC port short ").Append(DcPortsShortedByInductors).AppendLine();
            foreach(var node in Nodes)
                text.Append(node.Node).Append(node.IsPort?" [external port]":" [solver-only node]").Append("; degree ").Append(node.Degree)
                    .Append("; R/C/L ").Append(node.Resistors).Append('/').Append(node.Capacitors).Append('/').Append(node.Inductors)
                    .Append("; DC path to a port ").Append(node.HasDcPathToPort).AppendLine();
            text.Append("Branches whose individual removal disconnects the ports: ").AppendLine(PortSeparatingBranches.Count==0?"none":string.Join(", ",PortSeparatingBranches));
            foreach(string warning in Warnings) text.Append("CAUTION: ").AppendLine(warning);
            text.AppendLine("A graph cycle count is not the number of independent dynamic states. Capacitor loops, inductor cutsets and exact coefficient symmetries require the actual circuit equations. These observations neither add parasitics nor certify solvability after connection to an external circuit.");
            return text.ToString();
        }
    }
}
