using System;
using System.Collections.Generic;
using System.Globalization;
using Enf.OcsFFT.Core.Lab.Domain;

namespace Enf.OcsFFT.Core.Lab.Solver
{
    public sealed partial class PassiveNetwork
    {
        private void AddLiteralSource(LabElement original,PartValue value)
        {
            var definition=value.SourceDefinition;
            definition.RequireUnmodifiedNetwork(value);
            var topology=definition.Network;
            if(original.Primary==null||original.Source!=null||original.SeriesResistance!=null||original.Magnetic!=null||original.RequiredStorageLaw!=null)
                throw new ArgumentException("Native passive source topology conflicts with an existing primitive extension.");
            if(value.Passive==null||value.Passive.Kind!=original.Kind)
                throw new ArgumentException("Native source nominal label has a different passive family from the placed primitive.");
            var nodes=new Dictionary<string,NetId>(StringComparer.OrdinalIgnoreCase)
            {
                {topology.PortA,original.NetA},
                {topology.PortB,original.NetB}
            };
            int ordinal=0;
            foreach(string node in topology.Nodes)
            {
                if(nodes.ContainsKey(node)) continue;
                // Use ordinal private names, never native punctuation or a
                // native node named 0 as an implicit circuit ground.
                nodes.Add(node,Node(original.Owner,"native.n"+(ordinal++).ToString(CultureInfo.InvariantCulture)));
            }
            var provenance=definition.NetworkProvenance();
            var owned=new List<ComponentInstanceId>();
            ordinal=0;
            foreach(var row in topology.Branches)
            {
                var p=ParameterSpec.Exact(row.Name,row.Unit,row.Value,provenance)
                    .ValidWithinFrequency(topology.MinimumFrequencyHz,topology.MaximumFrequencyHz);
                string suffix="native.e"+(ordinal++).ToString(CultureInfo.InvariantCulture);
                var id=new ComponentInstanceId(Prefix+original.Owner.Value+"."+suffix);
                Add(original.Owner,suffix,row.Kind,nodes[row.A],nodes[row.B],p);
                owned.Add(id);
            }
            TerminalBindings.Add(new PassiveTerminalBinding(original.Owner,original.NetA,original.NetB,owned));
            var readout=ParameterSpec.Exact("Iread","A",0,new Provenance(SourceKind.UserDefined,
                "Exact zero-current terminal-voltage readout; native passive topology owns all electrical branches"));
            Elements.Add(new LabElement(original.Owner,ElementKind.CurrentSource,original.NetA,original.NetB,null,readout));
        }
    }
}
