using System;
using System.Collections.Generic;
using System.Linq;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Semiconductors
{
    public sealed class DeviceNode
    {
        public string Id { get; }
        public DeviceWaveform Drive { get; }
        public bool IsDriven => Drive!=null;
        public DeviceNode(string id,DeviceWaveform drive=null)
        {
            DeviceRules.Id(id);
            Id=id;
            Drive=drive;
        }
    }
    public sealed class DevicePassiveBranch
    {
        public string Id { get; }
        public string A { get; }
        public string B { get; }
        public double ResistanceOhms { get; }
        public double CapacitanceFarads { get; }
        public Provenance Provenance { get; }
        public DevicePassiveBranch(string id,string a,string b,double resistanceOhms,double capacitanceFarads,Provenance provenance)
        {
            DeviceRules.Id(id);
            DeviceRules.Id(a);
            DeviceRules.Id(b);
            if(a==b) throw new ArgumentException("Passive branch needs distinct terminals.");
            DeviceRules.Range(resistanceOhms,"branch resistance",1e-6,1e15);
            DeviceRules.Range(capacitanceFarads,"parallel capacitance",0,1);
            Id=id;
            A=a;
            B=b;
            ResistanceOhms=resistanceOhms;
            CapacitanceFarads=capacitanceFarads;
            Provenance=provenance??throw new ArgumentNullException(nameof(provenance));
        }
    }
    public sealed class DevicePlacement
    {
        public string Id { get; }
        public DeviceDefinition Model { get; }
        public IReadOnlyList<string> Nodes { get; }
        public DevicePlacement(string id,DeviceDefinition model,IEnumerable<string> nodes)
        {
            DeviceRules.Id(id);
            var list=nodes?.ToList()??throw new ArgumentNullException(nameof(nodes));
            if(list.Count!=3) throw new ArgumentException("Exactly three explicit terminal bindings required.");
            foreach(string node in list) DeviceRules.Id(node);
            Id=id;
            Model=model??throw new ArgumentNullException(nameof(model));
            Nodes=list.AsReadOnly();
        }
    }
    public sealed class DeviceCircuit
    {
        public IReadOnlyList<DeviceNode> Nodes { get; }
        public IReadOnlyList<DevicePassiveBranch> Branches { get; }
        public IReadOnlyList<DevicePlacement> Devices { get; }
        internal IReadOnlyDictionary<string,int> NodeRows { get; }
        internal IReadOnlyDictionary<string,int> AuxiliaryRows { get; }
        public int Dimension { get; }
        public DeviceCircuit(IEnumerable<DeviceNode> nodes,IEnumerable<DevicePassiveBranch> branches,IEnumerable<DevicePlacement> devices)
        {
            var n=nodes?.ToList()??throw new ArgumentNullException(nameof(nodes));
            var b=branches?.ToList()??throw new ArgumentNullException(nameof(branches));
            var d=devices?.ToList()??throw new ArgumentNullException(nameof(devices));
            if(n.Count<2||n.Count>32||n.Any(x=>x==null)||n.Select(x=>x.Id).Distinct().Count()!=n.Count||!n.Any(x=>x.IsDriven))
                throw new ArgumentException("Circuit requires 2..32 unique nodes and an explicit driven voltage datum.");
            if(b.Count>64||b.Any(x=>x==null)||b.Select(x=>x.Id).Distinct().Count()!=b.Count)
                throw new ArgumentException("Circuit requires bounded distinct passive branches.");
            if(d.Count<1||d.Count>8||d.Any(x=>x==null)||d.Select(x=>x.Id).Distinct().Count()!=d.Count)
                throw new ArgumentException("Circuit requires 1..8 explicitly identified device placements.");
            var ids=n.Select(x=>x.Id).ToHashSet(StringComparer.Ordinal);
            foreach(var branch in b)
                if(!ids.Contains(branch.A)||!ids.Contains(branch.B)) throw new ArgumentException("Passive branch references a missing node: "+branch.Id);
            foreach(var device in d)
                if(device.Nodes.Any(x=>!ids.Contains(x))) throw new ArgumentException("Device terminal references a missing node: "+device.Id);
            var rows=new Dictionary<string,int>(StringComparer.Ordinal);
            int row=0;
            foreach(var node in n) rows.Add(node.Id,node.IsDriven?-1:row++);
            var auxiliary=new Dictionary<string,int>(StringComparer.Ordinal);
            foreach(var device in d)
            {
                auxiliary.Add(device.Id,row);
                row+=device.Model.AuxiliaryCount;
            }
            if(row<1||row>24) throw new ArgumentException("Connected device experiment requires 1..24 unknown voltages/carrier states.");
            Nodes=n.AsReadOnly();
            Branches=b.AsReadOnly();
            Devices=d.AsReadOnly();
            NodeRows=rows;
            AuxiliaryRows=auxiliary;
            Dimension=row;
            RequireAnchoredTopology();
        }
        private void RequireAnchoredTopology()
        {
            var reachable=Nodes.Where(n=>n.IsDriven).Select(n=>n.Id).ToHashSet(StringComparer.Ordinal);
            bool changed;
            do
            {
                int before=reachable.Count;
                foreach(var branch in Branches)
                    if(reachable.Contains(branch.A)||reachable.Contains(branch.B)) { reachable.Add(branch.A); reachable.Add(branch.B); }
                foreach(var device in Devices)
                    if(device.Nodes.Any(n=>reachable.Contains(n))) foreach(string node in device.Nodes) reachable.Add(node);
                changed=before!=reachable.Count;
            } while(changed);
            if(reachable.Count!=Nodes.Count) throw new ArgumentException("Circuit has a structurally unanchored island; no hidden grounding resistor inserted.");
        }
        internal double Voltage(string node,double[] unknowns,double time)
        {
            int row=NodeRows[node];
            return row>=0?unknowns[row]:Nodes.Single(n=>n.Id==node).Drive.At(time);
        }
        internal double[] DeviceVoltage(DevicePlacement device,double[] unknowns,double time)
        {
            return device.Nodes.Select(n=>Voltage(n,unknowns,time)).ToArray();
        }
        internal double[] Auxiliary(DevicePlacement device,double[] unknowns)
        {
            int start=AuxiliaryRows[device.Id];
            return Enumerable.Range(0,device.Model.AuxiliaryCount).Select(i=>unknowns[start+i]).ToArray();
        }
        public double NextBoundary(double time,double candidate)
        {
            double? nearest=null;
            // Include a knot only a few ulps beyond the arithmetic step end.
            // Otherwise the following iteration may attempt a sub-picosecond
            // roundoff sliver before that same knot. Never skip the knot.
            double roundoff=16*2.2204460492503131e-16*Math.Max(Math.Abs(time),Math.Abs(candidate));
            foreach(var node in Nodes.Where(n=>n.IsDriven))
            {
                double? boundary=node.Drive.NextBoundary(time,candidate+roundoff);
                if(boundary.HasValue && (!nearest.HasValue||boundary.Value<nearest.Value)) nearest=boundary.Value;
            }
            return nearest??candidate;
        }
    }
}
