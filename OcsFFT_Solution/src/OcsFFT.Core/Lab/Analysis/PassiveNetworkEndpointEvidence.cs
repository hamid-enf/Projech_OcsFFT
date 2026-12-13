using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Parts;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class PassiveNetworkAcceptedBranch
    {
        public string NativeName { get; }
        public double ConfiguredSiValue { get; }
        public string Unit { get; }
        public TransientBranchState Accepted { get; }
        internal PassiveNetworkAcceptedBranch(DiscreteNetworkBranch row,TransientBranchState state)
        { NativeName=row.Name; ConfiguredSiValue=row.Value; Unit=row.Unit; Accepted=state; }
    }
    /// <summary>Compatibility of current literal topology with one accepted
    /// publication. Never a claim that an entire retained trajectory used this
    /// source revision: endpoint compatibility cannot establish that fact.</summary>
    public sealed class PassiveNetworkEndpointEvidence
    {
        public ComponentInstanceId Owner { get; }
        public string Identity { get; }
        public string CurrentSourceSha256 { get; }
        public double PhysicalSeconds { get; }
        public double TerminalVoltage { get; }
        public double CurrentIntoA { get; }
        public double CurrentIntoB { get; }
        public double TerminalPowerWatts { get; }
        public double BranchPowerWatts { get; }
        public double StoredEnergyJoules { get; }
        public double ResistorLossWatts { get; }
        public double MaximumKclResidualAmps { get; }
        public double MaximumVoltageLoopResidualVolts { get; }
        public IReadOnlyList<PassiveNetworkAcceptedBranch> Branches { get; }
        private PassiveNetworkEndpointEvidence(ComponentInstanceId owner,PartValue value,PassiveTerminalBinding binding,
            IList<LabElement> compiled,TransientResult publication)
        {
            var definition=value?.SourceDefinition;
            var topology=definition?.Network;
            if(owner.IsEmpty||topology==null||binding==null||compiled==null||publication?.Time==null||publication.Time.Length==0||publication.BranchStates==null||!publication.Ok)
                throw new ArgumentException("Native endpoint inspection needs a literal source binding, compiled inventory and a successful accepted publication.");
            definition.RequireUnmodifiedNetwork(value);
            if(binding.Owner!=owner||binding.Primitives.Count!=topology.Branches.Count)
                throw new ArgumentException("Native terminal ownership differs from the current topology.");
            double time=publication.Time[publication.Time.Length-1];
            if(!double.IsFinite(time)||time<0) throw new ArgumentException("Native endpoint publication has no finite nonnegative physical time.");
            var elements=new Dictionary<ComponentInstanceId,LabElement>();
            foreach(var e in compiled) if(e!=null&&!elements.TryAdd(e.Owner,e)) throw new ArgumentException("Duplicate compiled primitive identity.");
            var states=new Dictionary<ComponentInstanceId,TransientBranchState>();
            foreach(var state in publication.BranchStates)
                if(state==null||!states.TryAdd(state.Owner,state)) throw new ArgumentException("Null/duplicate accepted physical branch.");
            var nodes=new Dictionary<string,NetId>(StringComparer.OrdinalIgnoreCase)
                {{topology.PortA,binding.TerminalA},{topology.PortB,binding.TerminalB}};
            var rows=new List<PassiveNetworkAcceptedBranch>();
            var voltageEdges=new Dictionary<NetId,List<Tuple<NetId,double>>>();
            var currents=new Dictionary<NetId,double>();
            var currentScales=new Dictionary<NetId,double>();
            double branchPower=0,storage=0,loss=0,powerScale=1,voltageScale=1;
            for(int i=0;i<topology.Branches.Count;i++)
            {
                var row=topology.Branches[i]; var id=binding.Primitives[i];
                if(!elements.TryGetValue(id,out var e)||e.Kind!=row.Kind||e.Primary==null||e.Primary.Name!=row.Name
                    ||e.Primary.Unit!=row.Unit||e.Primary.Min!=row.Value||e.Primary.Typ!=row.Value||e.Primary.Max!=row.Value
                    ||e.Source!=null||e.SeriesResistance!=null||e.Magnetic!=null||e.PinCarrier!=null||e.RequiredStorageLaw!=null)
                    throw new ArgumentException("Compiled native primitive differs from its exact source branch: "+row.Name);
                BindNode(nodes,row.A,e.NetA); BindNode(nodes,row.B,e.NetB);
                if(!states.TryGetValue(id,out var accepted)||accepted.PhysicalSeconds!=time||accepted.TerminalA!=e.NetA||accepted.TerminalB!=e.NetB
                    ||accepted.Kind!=row.Kind||accepted.IsDiode||!accepted.IsCurrentDetermined)
                    throw new ArgumentException("Native branch is missing, undetermined or not this publication's physical endpoint: "+row.Name);
                bool isStorage=row.Kind!=ElementKind.Resistor;
                if(accepted.IsStorage!=isStorage||accepted.StorageDissipationWatts.HasValue)
                    throw new ArgumentException("Native literal storage/loss classification does not match the accepted branch.");
                double expectedEnergy=row.Kind==ElementKind.Capacitor?.5*row.Value*accepted.VoltageAminusB*accepted.VoltageAminusB:
                    row.Kind==ElementKind.Inductor?.5*row.Value*accepted.CurrentAtoBAmps*accepted.CurrentAtoBAmps:0;
                Close(accepted.StoredEnergyJoules,expectedEnergy,1e-18,"Native accepted storage differs from current literal branch law.");
                if(row.Kind==ElementKind.Resistor)
                {
                    Close(accepted.CurrentAtoBAmps,accepted.VoltageAminusB/row.Value,1e-14,"Native accepted resistor endpoint differs from current literal Ohm law.");
                    double heat=accepted.CurrentAtoBAmps*accepted.CurrentAtoBAmps*row.Value;
                    if(!double.IsFinite(heat)) throw new ArgumentException("Native accepted resistor heat arithmetic overflow.");
                    loss+=heat;
                }
                AddCurrent(currents,currentScales,e.NetA,accepted.CurrentAtoBAmps);
                AddCurrent(currents,currentScales,e.NetB,-accepted.CurrentAtoBAmps);
                AddEdge(voltageEdges,e.NetA,e.NetB,-accepted.VoltageAminusB);
                AddEdge(voltageEdges,e.NetB,e.NetA,accepted.VoltageAminusB);
                voltageScale=Math.Max(voltageScale,Math.Abs(accepted.VoltageAminusB));
                branchPower+=accepted.AbsorbedPowerWatts; powerScale+=Math.Abs(accepted.AbsorbedPowerWatts);
                storage+=accepted.StoredEnergyJoules; rows.Add(new PassiveNetworkAcceptedBranch(row,accepted));
            }
            var reverseNodes=new Dictionary<NetId,string>();
            foreach(var node in nodes)
            {
                if(reverseNodes.TryGetValue(node.Value,out string previous))
                {
                    bool previousPort=previous.Equals(topology.PortA,StringComparison.OrdinalIgnoreCase)||previous.Equals(topology.PortB,StringComparison.OrdinalIgnoreCase);
                    bool currentPort=node.Key.Equals(topology.PortA,StringComparison.OrdinalIgnoreCase)||node.Key.Equals(topology.PortB,StringComparison.OrdinalIgnoreCase);
                    if(!previousPort||!currentPort||binding.TerminalA!=binding.TerminalB)
                        throw new ArgumentException("Distinct native internal nodes were merged or connected to an external port; literal topology is no longer preserved.");
                }
                else reverseNodes.Add(node.Value,node.Key);
            }
            var potentials=new Dictionary<NetId,double> {{binding.TerminalB,0}};
            var queue=new Queue<NetId>(); queue.Enqueue(binding.TerminalB);
            double voltageResidual=0;
            while(queue.Count>0)
            {
                var node=queue.Dequeue();
                foreach(var edge in voltageEdges[node])
                {
                    double predicted=potentials[node]+edge.Item2;
                    if(!double.IsFinite(predicted)) throw new ArgumentException("Native accepted loop-potential arithmetic overflow.");
                    if(potentials.TryGetValue(edge.Item1,out double known)) voltageResidual=Math.Max(voltageResidual,Math.Abs(known-predicted));
                    else { potentials.Add(edge.Item1,predicted); queue.Enqueue(edge.Item1); }
                }
            }
            if(potentials.Count!=voltageEdges.Count||voltageResidual>1e-8*voltageScale)
                throw new ArgumentException("Native accepted branch voltages do not close on the current connected topology.");
            double kclResidual=0;
            foreach(var entry in currents)
            {
                if(entry.Key==binding.TerminalA||entry.Key==binding.TerminalB) continue;
                kclResidual=Math.Max(kclResidual,Math.Abs(entry.Value));
                if(Math.Abs(entry.Value)>1e-12+1e-8*currentScales[entry.Key]) throw new ArgumentException("Native internal accepted KCL does not close.");
            }
            double intoA=currents[binding.TerminalA],intoB=currents[binding.TerminalB];
            Close(intoA,-intoB,1e-12,"Native accepted port currents are not equal and opposite.");
            double voltage=potentials[binding.TerminalA];
            if(!elements.TryGetValue(owner,out var marker)||marker.Kind!=ElementKind.CurrentSource||marker.NetA!=binding.TerminalA
                ||marker.NetB!=binding.TerminalB||marker.Primary!=null||marker.Source?.Min!=0||marker.Source.Max!=0
                ||!states.TryGetValue(owner,out var readout)||readout.PhysicalSeconds!=time||readout.TerminalA!=binding.TerminalA
                ||readout.TerminalB!=binding.TerminalB||readout.CurrentAtoBAmps!=0||readout.IsStorage||readout.IsDiode||!readout.IsCurrentDetermined)
                throw new ArgumentException("Native owner marker is not the matching accepted zero-loading terminal readout.");
            Close(readout.VoltageAminusB,voltage,1e-12,"Native accepted owner voltage differs from reconstructed branch endpoint voltages.");
            double terminalPower=voltage*intoA;
            if(!double.IsFinite(branchPower)||!double.IsFinite(storage)||!double.IsFinite(loss)||!double.IsFinite(terminalPower)
                ||Math.Abs(branchPower-terminalPower)>1e-12+1e-8*Math.Max(powerScale,Math.Abs(terminalPower)))
                throw new ArgumentException("Native accepted terminal and branch instantaneous powers do not close.");
            Owner=owner; Identity=definition.Identity; CurrentSourceSha256=topology.SourceSha256; PhysicalSeconds=time;
            TerminalVoltage=voltage; CurrentIntoA=intoA; CurrentIntoB=intoB;
            TerminalPowerWatts=terminalPower; BranchPowerWatts=branchPower; StoredEnergyJoules=storage; ResistorLossWatts=loss;
            MaximumKclResidualAmps=kclResidual; MaximumVoltageLoopResidualVolts=voltageResidual;
            Branches=new ReadOnlyCollection<PassiveNetworkAcceptedBranch>(rows);
        }
        public static PassiveNetworkEndpointEvidence Inspect(ComponentInstanceId owner,PartValue value,PassiveTerminalBinding binding,IList<LabElement> compiled,TransientResult publication)
        { return new PassiveNetworkEndpointEvidence(owner,value,binding,compiled,publication); }
        private static void BindNode(Dictionary<string,NetId> nodes,string name,NetId id)
        {
            if(nodes.TryGetValue(name,out var previous)&&previous!=id) throw new ArgumentException("Native node-to-compiled-net mapping is inconsistent.");
            nodes[name]=id;
        }
        private static void AddCurrent(Dictionary<NetId,double> currents,Dictionary<NetId,double> scales,NetId node,double current)
        {
            currents.TryGetValue(node,out double previous); scales.TryGetValue(node,out double scale);
            currents[node]=previous+current; scales[node]=scale+Math.Abs(current);
            if(!double.IsFinite(currents[node])||!double.IsFinite(scales[node])) throw new ArgumentException("Native accepted current summation overflow.");
        }
        private static void AddEdge(Dictionary<NetId,List<Tuple<NetId,double>>> edges,NetId from,NetId to,double delta)
        {
            if(!edges.TryGetValue(from,out var list)) { list=new List<Tuple<NetId,double>>(); edges.Add(from,list); }
            list.Add(Tuple.Create(to,delta));
        }
        private static void Close(double actual,double expected,double floor,string message)
        {
            if(!double.IsFinite(expected)||Math.Abs(actual-expected)>floor+1e-8*Math.Max(Math.Abs(actual),Math.Abs(expected)))
                throw new ArgumentException(message);
        }
        public string Describe()
        {
            var text=new StringBuilder("ACCEPTED NATIVE BRANCH ENDPOINT · CURRENT-CONFIGURATION COMPATIBILITY AUDIT\n");
            text.AppendLine(Identity); text.Append("Current configured source byte SHA-256 ").AppendLine(CurrentSourceSha256);
            text.Append("Accepted endpoint ").Append(N(PhysicalSeconds)).Append(" s; owner ").Append(Owner).AppendLine();
            text.Append("Terminal A-B ").Append(N(TerminalVoltage)).Append(" V; into A ").Append(N(CurrentIntoA)).Append(" A; into B ").Append(N(CurrentIntoB)).AppendLine(" A");
            text.Append("Instantaneous terminal / branch power ").Append(N(TerminalPowerWatts)).Append(" / ").Append(N(BranchPowerWatts)).AppendLine(" W");
            text.Append("Instantaneous stored energy ").Append(N(StoredEnergyJoules)).Append(" J; resistor heat rate ").Append(N(ResistorLossWatts)).AppendLine(" W");
            text.Append("Maximum internal KCL residual ").Append(N(MaximumKclResidualAmps)).Append(" A; voltage loop residual ").Append(N(MaximumVoltageLoopResidualVolts)).AppendLine(" V");
            foreach(var row in Branches) text.Append(row.NativeName).Append(" · ").Append(row.Accepted.Kind).Append(" · ").Append(N(row.Accepted.VoltageAminusB)).Append(" V; ")
                .Append(N(row.Accepted.CurrentAtoBAmps)).Append(" A; ").Append(N(row.Accepted.AbsorbedPowerWatts)).Append(" W; ").Append(N(row.Accepted.StoredEnergyJoules)).AppendLine(" J");
            text.AppendLine("These are original accepted endpoint observables, not RMS/phasor preview values. Compatibility with the current literal topology does not certify unchanged coefficients over an earlier trajectory, original-step work balance, source authorship, temperature or ratings. No interval energy/heat integral is inferred from one endpoint.");
            return text.ToString();
        }
        public string Csv()
        {
            var text=new StringBuilder("current_source_sha256,time_s,owner,branch,kind,configured_si_value,unit,voltage_v,current_a,absorbed_power_w,stored_energy_j\r\n");
            foreach(var row in Branches) text.Append(CurrentSourceSha256).Append(',').Append(N(PhysicalSeconds)).Append(',').Append(CsvText(Owner.Value)).Append(',').Append(row.NativeName).Append(',')
                .Append(row.Accepted.Kind).Append(',').Append(N(row.ConfiguredSiValue)).Append(',').Append(row.Unit).Append(',').Append(N(row.Accepted.VoltageAminusB)).Append(',')
                .Append(N(row.Accepted.CurrentAtoBAmps)).Append(',').Append(N(row.Accepted.AbsorbedPowerWatts)).Append(',').Append(N(row.Accepted.StoredEnergyJoules)).Append("\r\n");
            return text.ToString();
        }
        private static string CsvText(string value) { return "\""+value.Replace("\"","\"\"")+"\""; }
        private static string N(double value) { return value.ToString("G17",CultureInfo.InvariantCulture); }
    }
}
