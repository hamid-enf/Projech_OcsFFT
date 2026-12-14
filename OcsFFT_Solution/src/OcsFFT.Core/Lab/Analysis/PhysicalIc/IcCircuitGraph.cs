using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public enum IcCircuitElementKind { Resistor, Capacitor, BiasCurrent }
    public sealed class IcCircuitElement
    {
        public string Id { get; }
        public string From { get; }
        public string To { get; }
        public IcCircuitElementKind Kind { get; }
        public double Coefficient { get; }
        public double Volts { get; }
        public double OldVolts { get; }
        public double Amps { get; }
        public double Step { get; }
        public double TerminalWork => Step*Volts*Amps;
        public double HeatWork => Kind==IcCircuitElementKind.Capacitor?0:TerminalWork;
        public double FieldEnergy => Kind==IcCircuitElementKind.Capacitor?.5*Coefficient*Volts*Volts:0;
        public double PriorFieldEnergy => Kind==IcCircuitElementKind.Capacitor?.5*Coefficient*OldVolts*OldVolts:0;
        public double FieldIncrement => FieldEnergy-PriorFieldEnergy;
        public double Defect => Kind==IcCircuitElementKind.Capacitor?.5*Coefficient*(Volts-OldVolts)*(Volts-OldVolts):0;
        public double EnergyIdentity => TerminalWork-HeatWork-FieldIncrement-Defect;
        internal IcCircuitElement(string id,string from,string to,IcCircuitElementKind kind,double coefficient,double volts,double old,double amps,double step)
        {
            if(string.IsNullOrWhiteSpace(id)||string.IsNullOrWhiteSpace(from)||string.IsNullOrWhiteSpace(to)||from==to) throw new ArgumentException("Named distinct equivalent-circuit terminals required.");
            foreach(double value in new[] {coefficient,volts,old,amps,step})
                if(!double.IsFinite(value)) throw new ArgumentException("Finite retained circuit element values required.");
            if(!Enum.IsDefined(kind)||step<=0||coefficient<0) throw new ArgumentException("Supported actual equivalent-circuit element required.");
            if(kind==IcCircuitElementKind.Resistor&&coefficient<=0) throw new ArgumentException("Strictly positive finite resistor coefficient required.");
            Id=id;
            From=from;
            To=to;
            Kind=kind;
            Coefficient=coefficient;
            Volts=volts;
            OldVolts=old;
            Amps=amps;
            Step=step;
        }
    }
    public sealed class IcCircuitGraph
    {
        public string Component { get; }
        public GeneralIcFunction Function { get; }
        public int Endpoint { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public double Kelvin { get; }
        public int IntervalWord { get; }
        public bool IntervalEnabled { get; }
        public IReadOnlyList<string> Pins { get; }
        public IReadOnlyList<IcCircuitElement> Elements { get; }
        public IReadOnlyDictionary<string,double> Volts { get; }
        public IReadOnlyDictionary<string,double> ActualAmps { get; }
        public IReadOnlyDictionary<string,double> ReconstructedAmps { get; }
        public double MaximumPinResidual => Pins.Max(p=>Math.Abs(ActualAmps[p]-ReconstructedAmps[p]));
        public double ActualWork => Step*Pins.Sum(p=>Volts[p]*ActualAmps[p]);
        public double ElementWork => Elements.Sum(p=>p.TerminalWork);
        public double WorkDifference => ActualWork-ElementWork;
        public IcCircuitGraph(PhysicalAssemblyRun run,string component,int endpoint)
        {
            if(run==null||endpoint<1||endpoint>=run.Samples.Count) throw new ArgumentException("Actual accepted circuit-graph endpoint required, never initialization.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var m=part.Analog?.GeneralIc??throw new ArgumentException("Actual retained general-purpose IC required.");
            var interval=new GeneralIcInterval(run,component,endpoint);
            var point=run.Samples[endpoint];
            var previous=run.Samples[endpoint-1];
            if(!point.HasIntervalReceipt||point.Seconds<=previous.Seconds) throw new ArgumentException("Increasing accepted interval receipt required.");
            if(!double.IsFinite(interval.Kelvin)||interval.Kelvin<=0) throw new ArgumentException("Positive finite actual die temperature required.");
            Component=component;
            Function=m.Function;
            Endpoint=endpoint;
            Start=previous.Seconds;
            End=point.Seconds;
            Kelvin=interval.Kelvin;
            IntervalWord=interval.DrivenWord;
            IntervalEnabled=interval.IntervalEnabled;
            Pins=Array.AsReadOnly(m.Pins.ToArray());
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            double Old(string pin) => previous.NodeVolts[part.Node(pin)]-previous.NodeVolts[part.Node("VSS")];
            var elements=new List<IcCircuitElement>();
            foreach(var branch in interval.Branches)
                elements.Add(new IcCircuitElement(branch.Name,branch.From,branch.To,IcCircuitElementKind.Resistor,branch.Ohms,branch.Voltage,Old(branch.From)-Old(branch.To),branch.Amps,Step));
            foreach(string pin in Pins.Where(p=>p!="VSS"&&p!="VDD"))
            {
                double voltage=V(pin),old=Old(pin),c=m.V("pinCapacitance");
                elements.Add(new IcCircuitElement("field."+pin,pin,"VSS",IcCircuitElementKind.Capacitor,c,voltage,old,c*(voltage-old)/Step,Step));
            }
            elements.Add(new IcCircuitElement("bias","VDD","VSS",IcCircuitElementKind.BiasCurrent,interval.IdleAmps,V("VDD"),Old("VDD"),interval.IdleAmps,Step));
            if(elements.Select(p=>p.Id).Distinct(StringComparer.Ordinal).Count()!=elements.Count) throw new ArgumentException("Equivalent-circuit element identities must be unique.");
            var currents=Pins.ToDictionary(p=>p,p=>0.0,StringComparer.Ordinal);
            foreach(var element in elements)
            {
                currents[element.From]+=element.Amps;
                currents[element.To]-=element.Amps;
            }
            Elements=elements.AsReadOnly();
            Volts=new ReadOnlyDictionary<string,double>(Pins.ToDictionary(p=>p,V,StringComparer.Ordinal));
            ActualAmps=new ReadOnlyDictionary<string,double>(Pins.ToDictionary(p=>p,p=>point.TerminalCurrents[component+":"+p],StringComparer.Ordinal));
            ReconstructedAmps=new ReadOnlyDictionary<string,double>(currents);
        }
        public string Describe()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" / "+Function+" actual equivalent circuit at #"+Endpoint+"\n");
            text.AppendLine("Interval ["+N(Start)+", "+N(End)+"] s; USED word "+IntervalWord+"; enabled "+IntervalEnabled+"; junction "+N(Kelvin)+" K");
            foreach(var e in Elements) text.AppendLine(e.Id+" | "+e.Kind+" | "+e.From+" -> "+e.To+" | coefficient "+N(e.Coefficient)+" | "+N(e.Volts)+" V | "+N(e.Amps)+" A | "+N(e.TerminalWork)+" J");
            text.AppendLine("Maximum actual pin residual "+N(MaximumPinResidual)+" A; actual minus summed element work "+N(WorkDifference)+" J");
            text.AppendLine("This exposes the actual declared macro branches reconstructed by GeneralIcInterval. It is not a manufacturer transistor schematic or independent proof of that reconstruction. Resistor coefficient is ohm, capacitor coefficient F, bias coefficient A. The sampled interval word is not the newly committed word. Discrete decisions can change coefficients, but analog pin voltages and capacitor fields remain actual network unknowns. No omitted internal switching-charge energy is invented by this representation.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double v) => v.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("element,kind,from,to,coefficient,volts,amps,terminal_J,heat_J,field_increment_J,BE_defect_J,identity_J\n");
            foreach(var e in Elements) text.AppendLine(string.Join(",",e.Id,e.Kind,e.From,e.To,N(e.Coefficient),N(e.Volts),N(e.Amps),N(e.TerminalWork),N(e.HeatWork),N(e.FieldIncrement),N(e.Defect),N(e.EnergyIdentity)));
            return text.ToString();
        }
    }
}
