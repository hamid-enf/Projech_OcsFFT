using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class FunctionalTerminalPlacement
    {
        public string Component { get; }
        public string Pin { get; }
        public string Node { get; }
        public IsolatedPackagePoint Anchor { get; }
        public IsolatedPackagePoint End { get; }
        public double? Radius { get; }
        public int NodeFanout { get; internal set; }
        internal FunctionalTerminalPlacement(AssemblyComponent part,string pin)
        {
            Component=part.Id;
            Pin=pin;
            Node=part.Node(pin);
            var local=part.LocalEnd(pin);
            End=part.Pose.Apply(local.X,local.Y,local.Z);
            var lead=part.Analog?.Package.Pins.Single(p=>p.Id==pin);
            if(lead!=null)
            {
                Anchor=part.Pose.Apply(lead.Anchor.X,lead.Anchor.Y,lead.Anchor.Z);
                Radius=lead.Radius;
            }
            else Anchor=End;
        }
    }
    public sealed class FunctionalLeadProximity
    {
        public FunctionalTerminalPlacement First { get; }
        public FunctionalTerminalPlacement Second { get; }
        public double CentreDistance { get; }
        public double? EndpointSurfaceGap { get; }
        public bool SameNode => First.Node==Second.Node;
        internal FunctionalLeadProximity(FunctionalTerminalPlacement a,FunctionalTerminalPlacement b)
        {
            First=a;
            Second=b;
            double x=a.End.X-b.End.X,y=a.End.Y-b.End.Y,z=a.End.Z-b.End.Z;
            CentreDistance=Math.Sqrt(x*x+y*y+z*z);
            if(a.Radius.HasValue&&b.Radius.HasValue) EndpointSurfaceGap=CentreDistance-a.Radius.Value-b.Radius.Value;
        }
    }
    public sealed class FunctionalWiringReview
    {
        public IReadOnlyList<FunctionalTerminalPlacement> Terminals { get; }
        public IReadOnlyList<FunctionalLeadProximity> NearestDifferentNodePairs { get; }
        public IReadOnlyList<string> OutputSharedNodes { get; }
        public IReadOnlyList<string> SingleTerminalNodes { get; }
        public int ExplicitUnitCount { get; }
        public int NamedTerminalCount { get; }
        public FunctionalWiringReview(PhysicalAssemblyDocument document)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var terminals=document.Components.SelectMany(p=>p.PinIds.Select(pin=>new FunctionalTerminalPlacement(p,pin))).ToArray();
            var byNode=terminals.GroupBy(p=>p.Node,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
            foreach(var pin in terminals) pin.NodeFanout=byNode[pin.Node].Length;
            Terminals=Array.AsReadOnly(terminals);
            NamedTerminalCount=terminals.Length;
            ExplicitUnitCount=document.Components.Count(p=>p.Analog!=null);
            SingleTerminalNodes=Array.AsReadOnly(byNode.Where(p=>p.Key!="0"&&p.Value.Length<2).Select(p=>p.Key).OrderBy(p=>p,StringComparer.Ordinal).ToArray());
            var outputs=new Dictionary<string,List<string>>(StringComparer.Ordinal);
            foreach(var part in document.Components.Where(p=>p.Analog?.GeneralIc!=null))
                foreach(string pin in part.Analog.GeneralIc.OutputPins)
                {
                    string node=part.Node(pin);
                    if(!outputs.TryGetValue(node,out var list)) outputs.Add(node,list=new List<string>());
                    list.Add(part.Id+":"+pin);
                }
            OutputSharedNodes=Array.AsReadOnly(outputs.Where(p=>p.Value.Count>1).Select(p=>p.Key+" <- "+string.Join(" / ",p.Value)).ToArray());
            var pairs=new List<FunctionalLeadProximity>();
            // The bounded top-neighbour list avoids retaining all pair objects for arbitrary imported graphs.
            foreach(var first in terminals.Where(p=>p.Radius.HasValue))
            {
                var nearest=terminals.Where(p=>p.Radius.HasValue&&p.Component!=first.Component&&p.Node!=first.Node)
                    .Select(p=>new FunctionalLeadProximity(first,p)).OrderBy(p=>p.CentreDistance).FirstOrDefault();
                if(nearest!=null&&string.CompareOrdinal(nearest.First.Component+":"+nearest.First.Pin,nearest.Second.Component+":"+nearest.Second.Pin)<0)
                    pairs.Add(nearest);
            }
            NearestDifferentNodePairs=Array.AsReadOnly(pairs.OrderBy(p=>p.CentreDistance).Take(24).ToArray());
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("Actual independent package / named pin / graph incidence inventory\n");
            text.AppendLine("Independently constructed analog bodies = "+ExplicitUnitCount+"; explicit terminals = "+NamedTerminalCount);
            foreach(var p in Terminals)
            {
                text.AppendLine(p.Component+":"+p.Pin+" -> "+p.Node+" (fanout "+p.NodeFanout+")");
                text.AppendLine("  world endpoint ("+N(p.End.X)+", "+N(p.End.Y)+", "+N(p.End.Z)+") m; radius "+(p.Radius.HasValue?N(p.Radius.Value)+" m":"Unavailable in this analog-lead adapter"));
            }
            foreach(string node in SingleTerminalNodes) text.AppendLine("Single explicit terminal node: "+node+"; structural warning, not an automatic open-circuit electrical failure.");
            foreach(string node in OutputSharedNodes) text.AppendLine("Shared output node: "+node+"; actual open-drain compatibility must be reviewed, not inferred from package or shared node alone.");
            foreach(var pair in NearestDifferentNodePairs)
                text.AppendLine("Neighbour endpoints "+pair.First.Component+":"+pair.First.Pin+" / "+pair.Second.Component+":"+pair.Second.Pin+" : centre "+N(pair.CentreDistance)+" m, endpoint-sphere gap "+(pair.EndpointSurfaceGap.HasValue?N(pair.EndpointSurfaceGap.Value)+" m":"Unavailable"));
            text.AppendLine("This is named-terminal educational geometry, not commercial physical pin numbering. Different unit bodies do not masquerade as one multiunit chip or share hidden thermal state. Endpoints and retained lead radii support local selection/editing; nearest endpoint spheres are NOT segment clearance, body collision, routed PCB copper, dielectric creepage or manufacturing/safety certification. Moving a body or lead never implicitly joins nodes. No wire crossing infers a connection.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,pin,node,world_end_x_m,world_end_y_m,world_end_z_m,lead_radius_m,node_fanout\n");
            foreach(var p in Terminals)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(p.Component),InstrumentationComplexSystem.Quote(p.Pin),InstrumentationComplexSystem.Quote(p.Node),
                    N(p.End.X),N(p.End.Y),N(p.End.Z),p.Radius.HasValue?N(p.Radius.Value):"",p.NodeFanout.ToString(CultureInfo.InvariantCulture)));
            return text.ToString();
        }
    }
}
