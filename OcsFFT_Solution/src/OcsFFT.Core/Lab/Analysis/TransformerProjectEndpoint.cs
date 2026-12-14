using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.Solver;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class TransformerProjectTerminal
    {
        public string Pin { get; internal set; }
        public NetId ActualNet { get; internal set; }
        public double EnteringAssemblyAmps { get; internal set; }
        public double InductiveWindingAmps { get; internal set; }
        public int OtherPhysicalPinsOnSameNet { get; internal set; }
    }
    public sealed class TransformerProjectEndpoint
    {
        public double AcceptedSeconds { get; }
        public IReadOnlyList<TransformerProjectTerminal> Terminals { get; }
        public TransformerConstitutiveInspection Core { get; }
        public double TerminalElectricJoules { get; }
        public double TerminalCoreLossWatts { get; }
        public TransformerProjectEndpoint(CircuitGraph graph,ComponentInstance component,PartValue value,IList<LabElement> elements,TransientResult accepted)
        {
            if(value?.Magnetic?.Transformer==null) throw new ArgumentException("Retained project transformer construction required.");
            var binding=MagneticAssemblyBinding.Create(graph,component,value,elements);
            var magnetic=binding.Endpoint(accepted);
            int count=value.Magnetic.WindingCount;
            var construction=value.Magnetic.Transformer;
            var current=new double[count*2];
            var nets=new NetId[count*2];
            for(int winding=0;winding<count;winding++)
            {
                current[winding*2]=magnetic.Windings[winding].CurrentAmps;
                current[winding*2+1]=-magnetic.Windings[winding].CurrentAmps;
                nets[winding*2]=graph.NetOf(PinId.Of(component.Id,MagneticCircuitCompiler.Pin(winding,true)));
                nets[winding*2+1]=graph.NetOf(PinId.Of(component.Id,MagneticCircuitCompiler.Pin(winding,false)));
            }
            var states=accepted.BranchStates.ToDictionary(s=>s.Owner);
            var loss=states[TransformerTerminalNetwork.Id(component.Id,"core-loss")];
            Accumulate(current,0,1,loss.CurrentAtoBAmps);
            double electric=0;
            for(int winding=0;winding<count;winding++)
            {
                if(construction.Value(TransformerConstruction.Key(winding,"selfCapacitance"))>0)
                {
                    var cap=states[TransformerTerminalNetwork.Id(component.Id,"w"+(winding+1)+"-cap")];
                    Accumulate(current,winding*2,winding*2+1,cap.CurrentAtoBAmps);
                    electric+=cap.StoredEnergyJoules;
                }
                if(winding>0&&construction.Value("interwindingCapacitance")>0)
                {
                    var cap=states[TransformerTerminalNetwork.Id(component.Id,"inter-1-"+(winding+1))];
                    Accumulate(current,0,winding*2,cap.CurrentAtoBAmps);
                    electric+=cap.StoredEnergyJoules;
                }
            }
            if(Math.Abs(current.Sum())>1e-12+current.Sum(i=>Math.Abs(i))*1e-10) throw new InvalidOperationException("Full transformer external terminal current does not conserve.");
            var terminals=new List<TransformerProjectTerminal>();
            for(int pin=0;pin<count*2;pin++)
                terminals.Add(new TransformerProjectTerminal {
                    Pin=MagneticCircuitCompiler.Pin(pin/2,pin%2==0),ActualNet=nets[pin],EnteringAssemblyAmps=current[pin],
                    InductiveWindingAmps=magnetic.Windings[pin/2].CurrentAmps*(pin%2==0?1:-1),OtherPhysicalPinsOnSameNet=nets.Count(n=>n==nets[pin])-1
                });
            AcceptedSeconds=accepted.Time.Last();
            Terminals=terminals.AsReadOnly();
            Core=new TransformerConstitutiveInspection(value,magnetic.Windings.Select(w=>w.CurrentAmps).ToArray());
            TerminalElectricJoules=electric;
            TerminalCoreLossWatts=loss.AbsorbedPowerWatts;
        }
        private static void Accumulate(double[] currents,int a,int b,double current)
        {
            currents[a]+=current;
            currents[b]-=current;
        }
        public string Report()
        {
            var text=new StringBuilder("ACTUAL PROJECT TRANSFORMER EXTERNAL TERMINALS\n");
            text.Append("Accepted t=").Append(N(AcceptedSeconds)).AppendLine(" s; no separate fixture wiring substituted");
            foreach(var terminal in Terminals)
                text.Append(terminal.Pin).Append(" on ").Append(terminal.ActualNet.Value).Append(": entering full assembly ").Append(N(terminal.EnteringAssemblyAmps))
                    .Append(" A; inductive branch contribution ").Append(N(terminal.InductiveWindingAmps)).Append(" A; other transformer pins on same external net ")
                    .Append(terminal.OtherPhysicalPinsOnSameNet).AppendLine();
            text.Append("Terminal electric field ").Append(N(TerminalElectricJoules)).Append(" J; terminal core-loss shunt ").Append(N(TerminalCoreLossWatts)).AppendLine(" W");
            text.AppendLine("Full port currents include self/interwinding capacitive displacement and the primary terminal loss shunt. They generally differ from inductive winding currents. External aliases are reported, not reinterpreted as internal galvanic connections or isolation ratings.");
            text.Append(Core.Report());
            return text.ToString();
        }
        private static string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
    }
}
