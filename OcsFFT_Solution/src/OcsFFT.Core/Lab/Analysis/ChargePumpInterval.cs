using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.Domain;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class ChargePumpPathReceipt
    {
        public string Id { get; }
        public string From { get; }
        public string To { get; }
        public bool Active { get; }
        public double Volts { get; }
        public double Ohms { get; }
        public double Amps { get; }
        public double Heat => Volts*Amps;
        internal ChargePumpPathReceipt(ChargePumpPath path,ChargePumpModel model,ChargePumpPhase phase,double kelvin,Func<string,double> voltage)
        {
            Id=path.Id;
            From=path.From;
            To=path.To;
            Active=model.Active(path,phase);
            Volts=voltage(From)-voltage(To);
            Ohms=Active?model.V("onOhms")*(1+model.V("switchAlpha")*(kelvin-model.V("referenceKelvin"))):model.V("offOhms");
            Amps=Volts/Ohms;
        }
    }
    public sealed class ChargePumpInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public ChargePumpPhase Phase { get; }
        public double Kelvin { get; }
        public double Ambient { get; }
        public double Heat { get; }
        public double TerminalWork { get; }
        public double PinEnergyIncrement { get; }
        public double PinMethodDefect { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double PinStoredEnergy { get; }
        public double CapacitorTerminalWork { get; }
        public double MaximumPinResidual { get; }
        public double MaximumObservationResidual { get; }
        public double SumReconstructedPinCurrent { get; }
        public double ThermalClosure => Step*Heat-ThermalIncrement-AmbientWork;
        public double ElectricalClosure => TerminalWork-Step*Heat-PinEnergyIncrement-PinMethodDefect;
        public double CombinedClosure => TerminalWork-PinEnergyIncrement-PinMethodDefect-ThermalIncrement-AmbientWork;
        public IReadOnlyDictionary<string,double> ReconstructedPinCurrents { get; }
        public IReadOnlyList<ChargePumpPathReceipt> Paths { get; }
        public ChargePumpInterval(PhysicalAssemblyRun run,string component,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted pump interval required; no initialization power receipt is fabricated.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.ChargePump??throw new ArgumentException("Actual retained autonomous pump required.");
            var point=run.Samples[index];
            var previous=run.Samples[index-1];
            Component=component;
            Start=previous.Seconds;
            End=point.Seconds;
            Kelvin=point.State(run.Layout,part,ChargePumpModel.Temperature);
            double oldKelvin=previous.State(run.Layout,part,ChargePumpModel.Temperature);
            Ambient=part.Environment.At((Start+End)*.5);
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            double Old(string pin) => previous.NodeVolts[part.Node(pin)]-previous.NodeVolts[part.Node("VSS")];
            var memory=previous.NextMemory;
            Phase=ChargePumpHybrid.Phase(model,component,memory,(Start+End)*.5);
            var currents=ChargePumpModel.Pins.ToDictionary(pin=>pin,pin=>0.0,StringComparer.Ordinal);
            double heat=0,stored=0,priorStored=0,defect=0,capacitorWork=0,observation=0;
            void Pair(string from,string to,double amps)
            {
                currents[from]+=amps;
                currents[to]-=amps;
            }
            void Compare(string key,double reconstructed)
            {
                string full=component+".charge-pump."+key;
                if(!point.Observations.TryGetValue(full,out var actual)) throw new ArgumentException("Missing actual pump observation receipt: "+key);
                observation=Math.Max(observation,Math.Abs(actual.Value-reconstructed));
            }
            var paths=model.Paths.Select(path=>new ChargePumpPathReceipt(path,model,Phase,Kelvin,V)).ToArray();
            foreach(var path in paths)
            {
                Pair(path.From,path.To,path.Amps);
                heat+=path.Heat;
                Compare(path.Id+".volts",path.Volts);
                Compare(path.Id+".amps",path.Amps);
                Compare(path.Id+".ohms",path.Ohms);
                Compare(path.Id+".heat",path.Heat);
                Compare(path.Id+".active",path.Active?1:0);
            }
            void Resistor(string from,string to,double ohms,string name)
            {
                double volts=V(from)-V(to),amps=volts/ohms;
                Pair(from,to,amps);
                heat+=volts*amps;
                Compare(name+".volts",volts);
                Compare(name+".amps",amps);
                Compare(name+".ohms",ohms);
                Compare(name+".heat",volts*amps);
            }
            Resistor("EN","VSS",model.V("enableOhms"),"enable-leakage");
            Resistor("OUT","VSS",model.V("outputBleedOhms"),"output-leakage");
            Resistor("VDD","VSS",model.V("offSupplyOhms"),"supply-leakage");
            double bias=ChargePumpHybrid.Enabled(memory,component)&&!ChargePumpHybrid.Shutdown(memory,component)?model.V("idleAmps"):0;
            Pair("VDD","VSS",bias);
            heat+=V("VDD")*bias;
            foreach(string pin in ChargePumpModel.Pins.Where(p=>p!="VSS"&&p!="VDD"))
            {
                double volts=V(pin),old=Old(pin),c=model.V("pinFarads"),amps=c*(volts-old)/Step;
                Pair(pin,"VSS",amps);
                stored+=.5*c*volts*volts;
                priorStored+=.5*c*old*old;
                capacitorWork+=Step*volts*amps;
                defect+=.5*c*(volts-old)*(volts-old);
                Compare("pin."+pin+".charge",c*volts);
                Compare("pin."+pin+".displacement",amps);
            }
            Heat=heat;
            PinStoredEnergy=stored;
            PinEnergyIncrement=stored-priorStored;
            PinMethodDefect=defect;
            CapacitorTerminalWork=capacitorWork;
            ThermalIncrement=model.V("thermalCapacity")*(Kelvin-oldKelvin);
            AmbientWork=Step*model.V("ambientConductance")*(Kelvin-Ambient);
            TerminalWork=Step*ChargePumpModel.Pins.Sum(pin=>V(pin)*point.TerminalCurrents[component+":"+pin]);
            MaximumPinResidual=ChargePumpModel.Pins.Max(pin=>Math.Abs(currents[pin]-point.TerminalCurrents[component+":"+pin]));
            SumReconstructedPinCurrent=currents.Values.Sum();
            Compare("phase",(int)Phase);
            Compare("temperature",Kelvin);
            Compare("ambient",Ambient);
            Compare("heat",Heat);
            Compare("bias-current",bias);
            Compare("stored-pin-energy",PinStoredEnergy);
            Compare("pin-energy-increment",PinEnergyIncrement);
            Compare("pin-method-defect",PinMethodDefect);
            Compare("pin-capacitor-work",CapacitorTerminalWork);
            Compare("thermal-increment",ThermalIncrement);
            Compare("ambient-work",AmbientWork);
            Compare("thermal-closure",-ThermalClosure);
            MaximumObservationResidual=observation;
            Paths=Array.AsReadOnly(paths);
            ReconstructedPinCurrents=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(currents);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" actual accepted independent pump interval\n");
            text.AppendLine("["+N(Start)+", "+N(End)+"] s; interval-used phase "+Phase+"; actual junction "+N(Kelvin)+" K; prescribed ambient "+N(Ambient)+" K");
            foreach(var p in Paths)
                text.AppendLine(p.Id+" "+p.From+" -> "+p.To+" | active "+p.Active+" | "+N(p.Volts)+" V | "+N(p.Amps)+" A | "+N(p.Ohms)+" ohm | "+N(p.Heat)+" W");
            text.AppendLine("Actual total pin work "+N(TerminalWork)+" J; reconstructed device heat "+N(Heat)+" W; pin energy change/BE defect "+N(PinEnergyIncrement)+" / "+N(PinMethodDefect)+" J");
            text.AppendLine("Thermal increment/ambient export "+N(ThermalIncrement)+" / "+N(AmbientWork)+" J; electrical/thermal/combined closure "+N(ElectricalClosure)+" / "+N(ThermalClosure)+" / "+N(CombinedClosure)+" J");
            text.AppendLine("Maximum actual/reconstructed pin residual "+N(MaximumPinResidual)+" A; reconstructed pin sum "+N(SumReconstructedPinCurrent)+" A; maximum mixed-unit stored observation residual "+N(MaximumObservationResidual));
            text.AppendLine("External flying/input/output capacitor fields and ESR are not inside this IC receipt. Accepted phase uses prior committed hybrid state and interval midpoint; next endpoint bits are not substituted. UVLO/EN/thermal decisions are represented endpoint events, not exact analog crossing detection. Method defects are not device heat. No output efficiency or safe hardware exposure is inferred.");
            return text.ToString();
        }
        public string Csv()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder("component,start_s,end_s,phase,path,from,to,active,volts,amps,ohms,heat_W\n");
            foreach(var p in Paths)
                text.AppendLine(string.Join(",",InstrumentationComplexSystem.Quote(Component),N(Start),N(End),Phase.ToString(),p.Id,p.From,p.To,p.Active?"true":"false",N(p.Volts),N(p.Amps),N(p.Ohms),N(p.Heat)));
            return text.ToString();
        }
    }
}
