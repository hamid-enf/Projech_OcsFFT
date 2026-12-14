using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialBusNodeAttachment
    {
        public string Node { get; }
        public double InitialVolts { get; }
        public IReadOnlyList<string> Terminals { get; }
        public int LinkBusPins { get; }
        public int ResistorTerminals { get; }
        public int CapacitorTerminals { get; }
        public int InductorTerminals { get; }
        public int SourceTerminals { get; }
        internal DifferentialBusNodeAttachment(PhysicalAssemblyDocument document,AssemblyNode node)
        {
            Node=node.Id;
            InitialVolts=node.InitialVolts;
            var terminals=new List<string>();
            int bus=0,resistors=0,capacitors=0,inductors=0,sources=0;
            foreach(var part in document.Components)
                foreach(var terminal in part.Terminals.Where(p=>p.Value==node.Id))
                {
                    terminals.Add(part.Id+":"+terminal.Key);
                    if(part.Analog?.DifferentialLink!=null&&(terminal.Key=="A"||terminal.Key=="B")) bus++;
                    switch(part.Primitive)
                    {
                        case AssemblyPrimitive.Resistor: resistors++; break;
                        case AssemblyPrimitive.Capacitor: capacitors++; break;
                        case AssemblyPrimitive.Inductor: inductors++; break;
                        case AssemblyPrimitive.VoltageDriver: sources++; break;
                    }
                }
            Terminals=terminals.AsReadOnly();
            LinkBusPins=bus;
            ResistorTerminals=resistors;
            CapacitorTerminals=capacitors;
            InductorTerminals=inductors;
            SourceTerminals=sources;
        }
    }
    public sealed class DifferentialBusTopologyReview
    {
        public IReadOnlyList<DifferentialBusNodeAttachment> Nodes { get; }
        public IReadOnlyList<string> Warnings { get; }
        public int Links { get; }
        public int CrossRailResistors { get; }
        public int CrossRailCapacitors { get; }
        public DifferentialBusTopologyReview(PhysicalAssemblyDocument document)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var links=document.Components.Where(p=>p.Analog?.DifferentialLink!=null).ToArray();
            if(links.Length==0) throw new ArgumentException("At least one independent differential link required.");
            Links=links.Length;
            var busNodes=new HashSet<string>(links.SelectMany(p=>new[] {p.Node("A"),p.Node("B")}),StringComparer.Ordinal);
            var rows=document.Nodes.Where(n=>busNodes.Contains(n.Id)).Select(n=>new DifferentialBusNodeAttachment(document,n)).ToArray();
            var warnings=new List<string>();
            int resistors=0,capacitors=0;
            foreach(var part in document.Components.Where(p=>p.Primitive==AssemblyPrimitive.Resistor||p.Primitive==AssemblyPrimitive.Capacitor))
            {
                bool cross=links.Any(link=>(part.Node("P")==link.Node("A")&&part.Node("N")==link.Node("B"))||(part.Node("N")==link.Node("A")&&part.Node("P")==link.Node("B")));
                if(!cross) continue;
                if(part.Primitive==AssemblyPrimitive.Resistor) resistors++;
                else capacitors++;
            }
            foreach(var link in links)
            {
                if(link.Node("A")==link.Node("B")) warnings.Add(link.Id+": A and B are explicitly the same graph node; differential voltage is shorted, not silently corrected.");
                if(link.Node("VDD")==link.Node("VSS")) warnings.Add(link.Id+": supply and own return are the same node; power remains off by actual law.");
                if(link.Node("DE")==link.Node("REN")) warnings.Add(link.Id+": DE and active-low REN share an actual node; this is wiring, not an automatic half-duplex protocol.");
                if(link.Node("RO")==link.Node("D")) warnings.Add(link.Id+": RO feeds D by actual wiring; no loop stability or protocol assumption is inferred.");
                foreach(string pin in new[] {"D","DE","REN"})
                {
                    bool external=document.Components.Any(p=>p.Id!=link.Id&&p.Terminals.Values.Contains(link.Node(pin)));
                    if(!external) warnings.Add(link.Id+":"+pin+" has no external terminal attachment; only explicit internal leakage/storage determines its voltage.");
                }
            }
            foreach(var node in rows)
            {
                if(node.SourceTerminals>0) warnings.Add(node.Node+": an actual finite EMF source is attached to a bus node; it must remain in all source-work accounting.");
                if(node.Terminals.Count==1) warnings.Add(node.Node+": no external attachment at this link bus node; internal paths still remain explicit.");
            }
            if(links.Length<2) warnings.Add("Only one differential link is present; this is not evidence of multi-driver behavior.");
            if(resistors==0) warnings.Add("No resistor directly spans any link's A/B node pair. This does not prove an open cable: series-separated or differently wired loads require actual graph review.");
            CrossRailResistors=resistors;
            CrossRailCapacitors=capacitors;
            Nodes=Array.AsReadOnly(rows);
            Warnings=warnings.AsReadOnly();
        }
        public string Describe()
        {
            var text=new StringBuilder("Actual differential bus graph attachment inventory\n");
            text.AppendLine("Links "+Links+"; distinct link A/B nodes "+Nodes.Count+"; directly spanning A/B resistors "+CrossRailResistors+"; directly spanning A/B capacitors "+CrossRailCapacitors);
            foreach(var node in Nodes)
                text.AppendLine(node.Node+" | terminals "+string.Join("; ",node.Terminals)+" | R/C/L/source attachments "+node.ResistorTerminals+" / "+node.CapacitorTerminals+" / "+node.InductorTerminals+" / "+node.SourceTerminals);
            foreach(var warning in Warnings) text.AppendLine("Review: "+warning);
            text.AppendLine("This is an exact terminal-attachment inventory, not a protocol netlist recognizer. A directly spanning resistor is not automatically a correctly sized or physically located cable termination. Shared node identity proves an electrical connection; package proximity and graphical crossings do not. Conductors separated by explicit R/L components retain distinct nodes. This report neither inserts bias/termination nor silently joins apparently adjacent terminals.");
            return text.ToString();
        }
        public string Csv()
        {
            string Q(string value) => "\""+value.Replace("\"","\"\"")+"\"";
            var text=new StringBuilder("node,initial_V,link_bus_pins,resistor_terminals,capacitor_terminals,inductor_terminals,source_terminals,actual_attachments\n");
            foreach(var node in Nodes)
                text.AppendLine(string.Join(",",Q(node.Node),node.InitialVolts.ToString("G17",CultureInfo.InvariantCulture),node.LinkBusPins,node.ResistorTerminals,node.CapacitorTerminals,node.InductorTerminals,node.SourceTerminals,Q(string.Join(";",node.Terminals))));
            return text.ToString();
        }
    }
}
