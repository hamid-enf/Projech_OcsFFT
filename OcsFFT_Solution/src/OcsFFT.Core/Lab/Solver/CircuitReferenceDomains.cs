using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    /// <summary>Gauge choice per disconnected constitutive network, never a
    /// physical ground connection. Every branch, including open-at-DC storage
    /// and current sources, belongs to the topology: a voltage-unconstrained
    /// subnetwork is NOT repaired by dropping additional KCL equations.</summary>
    public sealed class CircuitReferenceDomains
    {
        private readonly Dictionary<NetId,NetId> _datumByNet;
        private readonly HashSet<NetId> _datums;
        public NetId PrimaryDatum { get; }
        public IReadOnlyDictionary<NetId,NetId> DatumByNet { get; }
        public IReadOnlyList<NetId> Datums { get; }
        public int Count { get { return _datums.Count; } }
        private CircuitReferenceDomains(Dictionary<NetId,NetId> mapping,List<NetId> datums,NetId primary)
        {
            _datumByNet=mapping; _datums=new HashSet<NetId>(datums); PrimaryDatum=primary;
            DatumByNet=new ReadOnlyDictionary<NetId,NetId>(mapping); Datums=datums.AsReadOnly();
        }
        public bool IsDatum(NetId net) { return _datums.Contains(net); }
        public bool Contains(NetId net) { return _datumByNet.ContainsKey(net); }
        public bool SameDomain(NetId a,NetId b)
        {
            NetId da,db;
            return _datumByNet.TryGetValue(a,out da)&&_datumByNet.TryGetValue(b,out db)&&da==db;
        }
        public NetId DatumOf(NetId net)
        { NetId datum; return _datumByNet.TryGetValue(net,out datum)?datum:default(NetId); }
        public string Describe()
        {
            var text=new System.Text.StringBuilder();
            text.Append(Count).Append(" independent reference domain(s); numerical datums only, not earth bonds");
            foreach(var datum in Datums) text.Append(" · 0 V local to ").Append(datum);
            return text.ToString();
        }
        internal static CircuitReferenceDomains Create(CircuitGraph graph,IList<LabElement> elements,IList<DiodeElement> diodes)
        {
            var parent=new Dictionary<NetId,NetId>();
            void Add(NetId net)
            {
                if(net.IsEmpty||graph.Net(net)==null) throw new ArgumentException("Reference topology terminal is not a declared circuit net: "+net);
                if(!parent.ContainsKey(net)) parent.Add(net,net);
            }
            NetId Root(NetId net)
            {
                var root=net;
                while(parent[root]!=root) root=parent[root];
                while(parent[net]!=net) { var next=parent[net]; parent[net]=root; net=next; }
                return root;
            }
            void Join(NetId a,NetId b)
            {
                Add(a); Add(b); var ra=Root(a); var rb=Root(b);
                if(ra!=rb) { if(string.CompareOrdinal(ra.Value,rb.Value)<0) parent[rb]=ra; else parent[ra]=rb; }
            }
            Add(graph.Ground.Id);
            foreach(var element in elements) if(element!=null) Join(element.NetA,element.NetB);
            if(diodes!=null) foreach(var diode in diodes) if(diode!=null) Join(diode.Anode,diode.Cathode);
            foreach(var datum in graph.ExplicitSolverDatums) Add(datum);
            var nets=new List<NetId>(parent.Keys);
            nets.Sort((a,b)=>string.CompareOrdinal(a.Value,b.Value));
            var chosen=new Dictionary<NetId,NetId>();
            foreach(var datum in graph.ExplicitSolverDatums)
            {
                var root=Root(datum); NetId previous;
                if(chosen.TryGetValue(root,out previous)&&previous!=datum)
                    throw new ArgumentException("Conflicting explicit voltage datums in one connected domain: "+previous+" and "+datum+". Remove one marker; markers do not short nets together.");
                chosen[root]=datum;
            }
            var primaryRoot=Root(graph.Ground.Id);
            if(!chosen.ContainsKey(primaryRoot)) chosen.Add(primaryRoot,graph.Ground.Id);
            foreach(var datum in graph.PreferredSolverDatums) if(parent.ContainsKey(datum))
            { var root=Root(datum); if(!chosen.ContainsKey(root)) chosen.Add(root,datum); }
            foreach(var net in nets) { var root=Root(net); if(!chosen.ContainsKey(root)) chosen.Add(root,net); }
            var mapping=new Dictionary<NetId,NetId>(); var datums=new List<NetId>();
            foreach(var net in nets)
            {
                var datum=chosen[Root(net)]; mapping.Add(net,datum);
                if(!datums.Contains(datum)) datums.Add(datum);
            }
            return new CircuitReferenceDomains(mapping,datums,chosen[primaryRoot]);
        }
    }
}
