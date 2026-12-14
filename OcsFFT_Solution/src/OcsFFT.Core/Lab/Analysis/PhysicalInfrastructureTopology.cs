using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum PhysicalConnectivityView
    {
        AllDeclaredBranches,
        ResistiveAndInductive,
        ResistiveOnly,
        StorageOnly
    }
    public sealed class PhysicalTopologyIsland
    {
        public IReadOnlyList<string> Nodes { get; }
        public IReadOnlyList<string> Interfaces { get; }
        public int Branches { get; }
        public int StorageBranches { get; }
        public int ActiveBranches { get; }
        public bool HasMainInterface => Interfaces.Count>0;
        internal PhysicalTopologyIsland(AssemblyInfrastructure model,IEnumerable<string> nodeIds,IEnumerable<InfrastructureBranch> included)
        {
            var nodes=new HashSet<string>(nodeIds,StringComparer.Ordinal);
            Nodes=Array.AsReadOnly(nodes.OrderBy(n=>n,StringComparer.Ordinal).ToArray());
            Interfaces=Array.AsReadOnly(model.Nodes.Where(n=>nodes.Contains(n.Id)&&n.Pin!=null).Select(n=>n.Pin).ToArray());
            var branches=included.Where(b=>nodes.Contains(b.Positive)&&nodes.Contains(b.Negative)).ToArray();
            Branches=branches.Length;
            StorageBranches=branches.Count(b=>b.Kind==InfrastructureBranchKind.Capacitance||b.Kind==InfrastructureBranchKind.Inductance);
            ActiveBranches=branches.Count(b=>b.Kind==InfrastructureBranchKind.Supply||b.Kind==InfrastructureBranchKind.Generator);
        }
    }
    public sealed class PhysicalTopologyPath
    {
        public string From { get; }
        public string To { get; }
        public IReadOnlyList<string> Nodes { get; }
        public IReadOnlyList<InfrastructureBranch> Branches { get; }
        public bool Exists { get; }
        public double ResistanceSum { get; }
        public double InductanceSum { get; }
        public int CapacitanceBranches { get; }
        public int SourceBranches { get; }
        internal PhysicalTopologyPath(string from,string to,IEnumerable<string> nodes,IEnumerable<InfrastructureBranch> branches,bool exists)
        {
            From=from;
            To=to;
            Nodes=Array.AsReadOnly(nodes.ToArray());
            Branches=Array.AsReadOnly(branches.ToArray());
            Exists=exists;
            ResistanceSum=Branches.Where(b=>b.Kind==InfrastructureBranchKind.Resistance).Sum(b=>b.Value);
            InductanceSum=Branches.Where(b=>b.Kind==InfrastructureBranchKind.Inductance).Sum(b=>b.Value);
            CapacitanceBranches=Branches.Count(b=>b.Kind==InfrastructureBranchKind.Capacitance);
            SourceBranches=Branches.Count(b=>b.Kind==InfrastructureBranchKind.Supply||b.Kind==InfrastructureBranchKind.Generator);
        }
        public string Describe()
        {
            if(!Exists) return "No declared path in the selected branch-class view. This does not prove disconnection of the full main network through other placed components.";
            var text=new StringBuilder("One shortest-in-edge-count declared path, not an electrical equivalent or current-flow prediction:\n");
            text.AppendLine(string.Join(" → ",Nodes));
            foreach(var branch in Branches)
                text.Append(branch.Id).Append(" → ").Append(branch.Origin).Append(" | ").Append(branch.Kind).Append(" | ").AppendLine(branch.Value.ToString("G17",CultureInfo.InvariantCulture));
            text.Append("Path-only R sum: ").Append(ResistanceSum.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" ohm");
            text.Append("Path-only L sum: ").Append(InductanceSum.ToString("G17",CultureInfo.InvariantCulture)).AppendLine(" H");
            text.Append(CapacitanceBranches).Append(" capacitive branches; ").Append(SourceBranches).AppendLine(" source/regulator branches");
            text.AppendLine("Parallel paths, loads, drive, initial state and coupled dynamics remain in the actual nodal solve. These sums are not effective terminal impedance, DC operating-point proof, safety clearance or frequency response.");
            return text.ToString();
        }
    }
    public sealed class PhysicalInfrastructureTopology
    {
        private readonly AssemblyInfrastructure _model;
        public PhysicalConnectivityView View { get; }
        public IReadOnlyList<PhysicalTopologyIsland> Islands { get; }
        public IReadOnlyList<InfrastructureBranch> IncludedBranches { get; }
        private readonly Dictionary<string,List<InfrastructureBranch>> _adjacency;
        public PhysicalInfrastructureTopology(AssemblyInfrastructure model,PhysicalConnectivityView view)
        {
            _model=model??throw new ArgumentNullException(nameof(model));
            if(!Enum.IsDefined(view)) throw new ArgumentException("Explicit topology branch view required.");
            View=view;
            IncludedBranches=Array.AsReadOnly(model.Branches.Where(b=>Included(b.Kind,view)).ToArray());
            _adjacency=model.Nodes.ToDictionary(n=>n.Id,n=>new List<InfrastructureBranch>(),StringComparer.Ordinal);
            foreach(var branch in IncludedBranches)
            {
                _adjacency[branch.Positive].Add(branch);
                if(branch.Negative!=branch.Positive) _adjacency[branch.Negative].Add(branch);
            }
            var unvisited=new HashSet<string>(_adjacency.Keys,StringComparer.Ordinal);
            var islands=new List<PhysicalTopologyIsland>();
            while(unvisited.Count>0)
            {
                var seed=unvisited.OrderBy(n=>n,StringComparer.Ordinal).First();
                var visited=new HashSet<string>(StringComparer.Ordinal) {seed};
                var queue=new Queue<string>();
                queue.Enqueue(seed);
                unvisited.Remove(seed);
                while(queue.Count>0)
                {
                    string node=queue.Dequeue();
                    foreach(var branch in _adjacency[node])
                    {
                        string next=Other(branch,node);
                        if(!visited.Add(next)) continue;
                        unvisited.Remove(next);
                        queue.Enqueue(next);
                    }
                }
                islands.Add(new PhysicalTopologyIsland(model,visited,IncludedBranches));
            }
            Islands=islands.AsReadOnly();
        }
        private static bool Included(InfrastructureBranchKind kind,PhysicalConnectivityView view)
        {
            return view switch {
                PhysicalConnectivityView.AllDeclaredBranches=>true,
                PhysicalConnectivityView.ResistiveAndInductive=>kind==InfrastructureBranchKind.Resistance||kind==InfrastructureBranchKind.Inductance,
                PhysicalConnectivityView.ResistiveOnly=>kind==InfrastructureBranchKind.Resistance,
                PhysicalConnectivityView.StorageOnly=>kind==InfrastructureBranchKind.Capacitance||kind==InfrastructureBranchKind.Inductance,
                _=>throw new ArgumentException("Unknown physical connectivity view.")
            };
        }
        private static string Other(InfrastructureBranch branch,string node)
        {
            return branch.Positive==node?branch.Negative:branch.Positive;
        }
        public PhysicalTopologyPath Path(string from,string to)
        {
            if(!_adjacency.ContainsKey(from)||!_adjacency.ContainsKey(to))
                throw new ArgumentException("Path endpoints must be actual declared infrastructure node aliases, not guessed main nets or package pins.");
            var queue=new Queue<string>();
            var previous=new Dictionary<string,(string Node,InfrastructureBranch Branch)>(StringComparer.Ordinal);
            var visited=new HashSet<string>(StringComparer.Ordinal) {from};
            queue.Enqueue(from);
            while(queue.Count>0&&!visited.Contains(to))
            {
                string node=queue.Dequeue();
                foreach(var branch in _adjacency[node].OrderBy(b=>b.Id,StringComparer.Ordinal))
                {
                    string next=Other(branch,node);
                    if(!visited.Add(next)) continue;
                    previous.Add(next,(node,branch));
                    queue.Enqueue(next);
                }
            }
            if(!visited.Contains(to)) return new PhysicalTopologyPath(from,to,Array.Empty<string>(),Array.Empty<InfrastructureBranch>(),false);
            var nodes=new List<string> {to};
            var branches=new List<InfrastructureBranch>();
            string cursor=to;
            while(cursor!=from)
            {
                var step=previous[cursor];
                branches.Add(step.Branch);
                nodes.Add(step.Node);
                cursor=step.Node;
            }
            nodes.Reverse();
            branches.Reverse();
            return new PhysicalTopologyPath(from,to,nodes,branches,true);
        }
        public string Describe()
        {
            var text=new StringBuilder();
            text.Append("Declared branch view: ").Append(View).Append(" | ").Append(IncludedBranches.Count).Append(" / ").Append(_model.Branches.Count).Append(" branches | ").Append(Islands.Count).AppendLine(" graph islands");
            text.AppendLine("This is an undirected construction/topology review only. Source disabling, accepted trip state and capacitor DC blocking are not inferred from geometric graph membership. Main-component paths outside this one retained multiport are not included.");
            for(int index=0;index<Islands.Count;index++)
            {
                var island=Islands[index];
                text.Append("ISLAND ").Append(index+1).Append(" | ").Append(island.Nodes.Count).Append(" nodes | ").Append(island.Interfaces.Count).AppendLine(" main interfaces");
                foreach(string id in island.Nodes)
                {
                    var node=_model.Nodes.Single(n=>n.Id==id);
                    text.Append("  ").Append(id).Append(" → ").Append(node.Origin).Append(" | ").AppendLine(node.Pin??"internal unknown");
                }
                if(!island.HasMainInterface) text.AppendLine("  No direct main interface: inspect the full transient/reference constraints. This review does not add grounding or discard this island.");
            }
            return text.ToString();
        }
        public void WriteIncidence(TextWriter writer)
        {
            if(writer==null) throw new ArgumentNullException(nameof(writer));
            writer.WriteLine("branch,origin,kind,node,node_origin,interface_pin,oriented_incidence");
            foreach(var branch in IncludedBranches)
            {
                Write(branch,branch.Positive,1);
                Write(branch,branch.Negative,-1);
            }
            void Write(InfrastructureBranch branch,string id,int sign)
            {
                var node=_model.Nodes.Single(n=>n.Id==id);
                writer.WriteLine(string.Join(",",Q(branch.Id),Q(branch.Origin),branch.Kind,Q(id),Q(node.Origin),Q(node.Pin??""),sign.ToString(CultureInfo.InvariantCulture)));
            }
        }
        private static string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
    }
}
