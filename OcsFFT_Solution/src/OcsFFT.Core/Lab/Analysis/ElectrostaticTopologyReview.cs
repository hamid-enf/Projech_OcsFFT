using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ElectrostaticNeighbor
    {
        public string Pin { get; }
        public string Node { get; }
        public string OtherComponent { get; }
        public string OtherPin { get; }
        public string Construction { get; }
        internal ElectrostaticNeighbor(string pin,string node,string other,string terminal,string construction)
        {
            Pin=pin;
            Node=node;
            OtherComponent=other;
            OtherPin=terminal;
            Construction=construction;
        }
    }
    public sealed class ElectrostaticTopologyReview
    {
        public string Component { get; }
        public IReadOnlyList<ElectrostaticNeighbor> Neighbors { get; }
        public IReadOnlyList<string> UnsharedPins { get; }
        public IReadOnlyList<string> Aliases { get; }
        public ElectrostaticTopologyReview(PhysicalAssemblyDocument document,string component)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var part=document.Components.Single(p=>p.Id==component);
            if(part.Analog?.Electrostatic==null) throw new ArgumentException("Independent actual electrostatic topology required.");
            Component=component;
            var rows=new List<ElectrostaticNeighbor>();
            var unshared=new List<string>();
            foreach(string pin in ElectrostaticModel.Pins)
            {
                string node=part.Node(pin);
                int count=0;
                foreach(var other in document.Components.Where(p=>p.Id!=component))
                    foreach(var terminal in other.Terminals.Where(t=>t.Value==node))
                    {
                        string construction=other.Primitive.HasValue?other.Primitive.Value.ToString():other.Analog!=null?other.Analog.Family.ToString():"Other physical construction";
                        rows.Add(new ElectrostaticNeighbor(pin,node,other.Id,terminal.Key,construction));
                        count++;
                    }
                if(count==0) unshared.Add(pin);
            }
            Neighbors=rows.AsReadOnly();
            UnsharedPins=unshared.AsReadOnly();
            Aliases=Array.AsReadOnly(ElectrostaticModel.Pins.GroupBy(part.Node).Where(g=>g.Count()>1).Select(g=>g.Key+": "+string.Join(" / ",g)).ToArray());
        }
        public string Describe()
        {
            var text=new StringBuilder(Component+" actual directly shared-node topology\n");
            foreach(var row in Neighbors) text.AppendLine(row.Pin+" -> "+row.Node+" -> "+row.OtherComponent+":"+row.OtherPin+" ["+row.Construction+"]");
            text.AppendLine("Pins without another directly attached component terminal: "+(UnsharedPins.Count==0?"none":string.Join(", ",UnsharedPins)));
            text.AppendLine("Aliased electrostatic pins: "+(Aliases.Count==0?"none":string.Join("; ",Aliases)));
            text.AppendLine("This inventory reports actual graph node identities, not geometric proximity, guessed wires or nominal recipe labels. Direct attachment is not reachability through other components, source stiffness, DC grounding, isolation or solvability proof. Unshared pins retain their internal leakage, dielectric and mechanical storage and may still have defined actual voltages. Shared pins can be intentionally shorted; no switch-routing inference silently rewires them. Both P and N participate; neither is silently grounded. Thermal reservoir contacts are prescribed boundary laws, not hidden electrical graph edges.");
            return text.ToString();
        }
        public string Csv()
        {
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("electrostatic_pin,node,other_component,other_pin,construction\n");
            foreach(var row in Neighbors) text.AppendLine(string.Join(",",Q(row.Pin),Q(row.Node),Q(row.OtherComponent),Q(row.OtherPin),Q(row.Construction)));
            return text.ToString();
        }
    }
}
