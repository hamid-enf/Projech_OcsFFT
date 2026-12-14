using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class InstrumentationActualWiring
    {
        public string Component { get; }
        public string GainNodeOne { get; }
        public string GainNodeTwo { get; }
        public bool GainPinsShareActualNode => GainNodeOne==GainNodeTwo;
        public IReadOnlyList<string> DirectExplicitGainResistors { get; }
        public IReadOnlyDictionary<string,IReadOnlyList<string>> ActualNodeAttachments { get; }
        public double? DirectResistorsOnlyParallelOhms { get; }
        public string Interpretation { get; }
        public InstrumentationActualWiring(PhysicalAssemblyDocument document,string componentId)
        {
            if(document==null) throw new ArgumentNullException(nameof(document));
            var component=document.Components.Single(c=>c.Id==componentId);
            if(component.Analog?.Instrumentation==null) throw new ArgumentException("Independent actual three-stage instrumentation wiring required.");
            Component=componentId;
            GainNodeOne=component.Node("RG1");
            GainNodeTwo=component.Node("RG2");
            var direct=new List<string>();
            double conductance=0;
            if(!GainPinsShareActualNode)
                foreach(var part in document.Components.Where(c=>c.Primitive==AssemblyPrimitive.Resistor))
                {
                    string a=part.Node("P"),b=part.Node("N");
                    bool across=a==GainNodeOne&&b==GainNodeTwo||a==GainNodeTwo&&b==GainNodeOne;
                    if(!across) continue;
                    if(part.Value==null||!part.Value.IsExact||part.Value.Unit!="ohm"||part.Value.Typ<=0) throw new ArgumentException("Exact independent explicit gain-branch resistance required; no selected typical substitution.");
                    direct.Add(part.Id);
                    conductance+=1/part.Value.Typ;
                }
            if(conductance>0) DirectResistorsOnlyParallelOhms=1/conductance;
            DirectExplicitGainResistors=direct.AsReadOnly();
            var attachments=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach(string pin in component.PinIds)
            {
                string node=component.Node(pin);
                var list=new List<string>();
                foreach(var other in document.Components)
                    foreach(string otherPin in other.PinIds)
                        if(other.Node(otherPin)==node&&(other.Id!=component.Id||otherPin!=pin)) list.Add(other.Id+":"+otherPin);
                attachments.Add(pin,list.AsReadOnly());
            }
            ActualNodeAttachments=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(attachments);
            Interpretation=GainPinsShareActualNode
                ?"RG1 and RG2 share the SAME actual electrical node. This is a real gain-port short, not an open resistor or a unity-gain preset. Actual finite stage compliance and external loading determine the trajectory."
                :direct.Count==0
                ?"No explicit primitive resistor directly spans the actual RG1/RG2 nodes. They may still connect through other components, board paths or nonlinear networks. No external gain resistance or unity-gain behavior is inferred from this absence."
                :"Listed primitive resistors directly span actual RG1/RG2 nodes. Their parallel-only resistance describes those branches alone, NOT the total connected gain network or a measured actual amplifier gain. Other real node attachments and infrastructure remain active.";
        }
        public string Describe()
        {
            var text=new StringBuilder("ACTUAL instrumentation terminal attachment inventory / "+Component+"\n");
            text.AppendLine("Actual RG1 node = "+GainNodeOne+"; actual RG2 node = "+GainNodeTwo);
            text.AppendLine(Interpretation);
            text.AppendLine("Explicit direct gain resistors: "+(DirectExplicitGainResistors.Count==0?"none":string.Join(", ",DirectExplicitGainResistors)));
            if(DirectResistorsOnlyParallelOhms.HasValue) text.AppendLine("Direct resistor branches ONLY parallel resistance = "+DirectResistorsOnlyParallelOhms.Value.ToString("G12",CultureInfo.InvariantCulture)+" ohm");
            foreach(var pin in ActualNodeAttachments)
                text.AppendLine(pin.Key+" shares its actual node with: "+(pin.Value.Count==0?"no other exposed component terminal (the graph node is still retained)":string.Join(", ",pin.Value)));
            text.AppendLine("This reads the authoritative compiled topology. It never searches screen proximity, fits an effective gain resistor, straps a reference pin, inserts an ideal supply or replaces finite source resistance. Derived infrastructure can contain internal branch paths beyond its exposed terminal names; inspect the common-network ledger for those actual paths.");
            return text.ToString();
        }
    }
}
