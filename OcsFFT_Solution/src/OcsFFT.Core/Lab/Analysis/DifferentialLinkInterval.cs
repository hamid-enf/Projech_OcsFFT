using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Enf.OcsFFT.Core.Lab.IntegratedCircuits;

namespace Enf.OcsFFT.Core.Lab.Analysis
{
    public sealed class DifferentialLinkPathReceipt
    {
        public string Name { get; }
        public string From { get; }
        public string To { get; }
        public double Volts { get; }
        public double Siemens { get; }
        public double Amps => Volts*Siemens;
        public double Heat => Volts*Amps;
        internal DifferentialLinkPathReceipt(string name,string from,string to,double siemens,Func<string,double> voltage)
        {
            Name=name;
            From=from;
            To=to;
            Siemens=siemens;
            Volts=voltage(from)-voltage(to);
        }
    }
    public sealed class DifferentialLinkInterval
    {
        public string Component { get; }
        public double Start { get; }
        public double End { get; }
        public double Step => End-Start;
        public bool DriverEnabled { get; }
        public bool ReceiverEnabled { get; }
        public bool ReceiverBit { get; }
        public double Weight { get; }
        public double Target { get; }
        public double WeightResidual { get; }
        public double Kelvin { get; }
        public double Ambient { get; }
        public double Differential { get; }
        public double CommonMode { get; }
        public double Heat { get; }
        public double TerminalWork { get; }
        public double PinEnergyIncrement { get; }
        public double PinMethodDefect { get; }
        public double ThermalIncrement { get; }
        public double AmbientWork { get; }
        public double PinStoredEnergy { get; }
        public double MaximumPinResidual { get; }
        public double MaximumObservationResidual { get; }
        public double SumReconstructedPinCurrent { get; }
        public double ThermalClosure => Step*Heat-ThermalIncrement-AmbientWork;
        public double ElectricalClosure => TerminalWork-Step*Heat-PinEnergyIncrement-PinMethodDefect;
        public double CombinedClosure => TerminalWork-PinEnergyIncrement-PinMethodDefect-ThermalIncrement-AmbientWork;
        public IReadOnlyDictionary<string,double> PinCurrents { get; }
        public IReadOnlyList<DifferentialLinkPathReceipt> Paths { get; }
        public DifferentialLinkInterval(PhysicalAssemblyRun run,string component,int index)
        {
            if(run==null||index<1||index>=run.Samples.Count) throw new ArgumentException("Actual accepted link interval required, not initialization.");
            var part=run.Document.Components.Single(p=>p.Id==component);
            var model=part.Analog?.DifferentialLink??throw new ArgumentException("Actual independent link required.");
            var point=run.Samples[index];
            var previous=run.Samples[index-1];
            Component=component;
            Start=previous.Seconds;
            End=point.Seconds;
            double V(string pin) => point.NodeVolts[part.Node(pin)]-point.NodeVolts[part.Node("VSS")];
            double Old(string pin) => previous.NodeVolts[part.Node(pin)]-previous.NodeVolts[part.Node("VSS")];
            var memory=previous.NextMemory;
            DriverEnabled=DifferentialLinkHybrid.Bit(memory,component,"driver-enabled");
            ReceiverEnabled=DifferentialLinkHybrid.Bit(memory,component,"receiver-enabled");
            ReceiverBit=DifferentialLinkHybrid.Bit(memory,component,"receiver");
            bool live=DifferentialLinkHybrid.Bit(memory,component,"powered")&&!DifferentialLinkHybrid.Bit(memory,component,"shutdown");
            Weight=point.State(run.Layout,part,DifferentialLinkModel.Drive);
            Kelvin=point.State(run.Layout,part,DifferentialLinkModel.Temperature);
            double oldWeight=previous.State(run.Layout,part,DifferentialLinkModel.Drive),oldKelvin=previous.State(run.Layout,part,DifferentialLinkModel.Temperature);
            Target=DifferentialLinkHybrid.Target(memory,component);
            WeightResidual=Weight-oldWeight-Step*model.WeightRate(Target,Weight);
            Differential=V("A")-V("B");
            CommonMode=(V("A")+V("B"))*.5;
            Ambient=part.Environment.At((Start+End)*.5);
            double u=Math.Clamp(Weight,-1,1),on=DriverEnabled?1/model.DriverResistance(Kelvin):0,off=1/model.V("offOhms");
            var paths=new List<DifferentialLinkPathReceipt>();
            var currents=DifferentialLinkModel.Pins.ToDictionary(pin=>pin,pin=>0.0,StringComparer.Ordinal);
            double heat=0,stored=0,oldStored=0,defect=0,capacitorWork=0,observation=0;
            void Compare(string key,double expected)
            {
                if(!point.Observations.TryGetValue(component+".differential-link."+key,out var actual)) throw new ArgumentException("Missing retained link receipt: "+key);
                observation=Math.Max(observation,Math.Abs(actual.Value-expected));
            }
            void Pair(string from,string to,double amps)
            {
                currents[from]+=amps;
                currents[to]-=amps;
            }
            void Branch(string name,string from,string to,double conductance)
            {
                var path=new DifferentialLinkPathReceipt(name,from,to,conductance,V);
                paths.Add(path);
                Pair(from,to,path.Amps);
                heat+=path.Heat;
                Compare(name+".volts",path.Volts);
                Compare(name+".amps",path.Amps);
                Compare(name+".siemens",path.Siemens);
                Compare(name+".heat",path.Heat);
            }
            Branch("driver.a-high","VDD","A",off+on*(1+u)*.5);
            Branch("driver.a-low","A","VSS",off+on*(1-u)*.5);
            Branch("driver.b-high","VDD","B",off+on*(1-u)*.5);
            Branch("driver.b-low","B","VSS",off+on*(1+u)*.5);
            Branch("receiver.high","VDD","RO",ReceiverEnabled&&ReceiverBit?1/model.V("receiverHighOhms"):off);
            Branch("receiver.low","RO","VSS",ReceiverEnabled&&!ReceiverBit?1/model.V("receiverLowOhms"):off);
            Branch("input.a","A","VSS",1/model.V("busInputOhms"));
            Branch("input.b","B","VSS",1/model.V("busInputOhms"));
            Branch("input.differential","A","B",1/model.V("differentialOhms"));
            foreach(string pin in new[] {"D","DE","REN"}) Branch("input."+pin,pin,"VSS",1/model.V("logicInputOhms"));
            Branch("supply.leakage","VDD","VSS",1/model.V("supplyLeakOhms"));
            double bias=live?model.V("idleAmps"):0;
            Pair("VDD","VSS",bias);
            heat+=V("VDD")*bias;
            void Capacitor(string name,string from,string to,double farads)
            {
                double volts=V(from)-V(to),old=Old(from)-Old(to),amps=farads*(volts-old)/Step;
                Pair(from,to,amps);
                stored+=.5*farads*volts*volts;
                oldStored+=.5*farads*old*old;
                defect+=.5*farads*(volts-old)*(volts-old);
                capacitorWork+=Step*volts*amps;
                Compare(name+".charge",farads*volts);
                Compare(name+".displacement",amps);
            }
            foreach(string pin in DifferentialLinkModel.Pins.Where(p=>p!="VDD"&&p!="VSS")) Capacitor("pin."+pin,pin,"VSS",model.V("pinFarads"));
            Capacitor("bus.differential","A","B",model.V("busDifferentialFarads"));
            Heat=heat;
            PinStoredEnergy=stored;
            PinEnergyIncrement=stored-oldStored;
            PinMethodDefect=defect;
            ThermalIncrement=model.V("thermalCapacity")*(Kelvin-oldKelvin);
            AmbientWork=Step*model.V("ambientConductance")*(Kelvin-Ambient);
            TerminalWork=Step*DifferentialLinkModel.Pins.Sum(pin=>V(pin)*point.TerminalCurrents[component+":"+pin]);
            MaximumPinResidual=DifferentialLinkModel.Pins.Max(pin=>Math.Abs(currents[pin]-point.TerminalCurrents[component+":"+pin]));
            SumReconstructedPinCurrent=currents.Values.Sum();
            Compare("weight",Weight);
            Compare("target",Target);
            Compare("driver-enabled",DriverEnabled?1:0);
            Compare("receiver-enabled",ReceiverEnabled?1:0);
            Compare("receiver-bit",ReceiverBit?1:0);
            Compare("temperature",Kelvin);
            Compare("ambient",Ambient);
            Compare("bias-current",bias);
            Compare("heat",Heat);
            Compare("pin-energy",PinStoredEnergy);
            Compare("pin-increment",PinEnergyIncrement);
            Compare("pin-defect",PinMethodDefect);
            Compare("capacitor-work",capacitorWork);
            Compare("thermal-increment",ThermalIncrement);
            Compare("ambient-work",AmbientWork);
            Compare("thermal-closure",-ThermalClosure);
            Compare("differential",Differential);
            Compare("common-mode",CommonMode);
            MaximumObservationResidual=observation;
            Paths=paths.AsReadOnly();
            PinCurrents=new System.Collections.ObjectModel.ReadOnlyDictionary<string,double>(currents);
        }
        public string Describe()
        {
            string N(double value) => value.ToString("G17",CultureInfo.InvariantCulture);
            var text=new StringBuilder(Component+" accepted independent differential link interval\n");
            text.AppendLine("["+N(Start)+", "+N(End)+"] s; interval-used driver/receiver/bit "+DriverEnabled+" / "+ReceiverEnabled+" / "+ReceiverBit);
            text.AppendLine("Conduction weight/target "+N(Weight)+" / "+N(Target)+"; implicit state residual "+N(WeightResidual));
            text.AppendLine("Actual A-B "+N(Differential)+" V; common mode to own VSS "+N(CommonMode)+" V; junction "+N(Kelvin)+" K");
            foreach(var path in Paths)
                text.AppendLine(path.Name+" | "+path.From+" -> "+path.To+" | "+N(path.Volts)+" V | "+N(path.Siemens)+" S | "+N(path.Amps)+" A | "+N(path.Heat)+" W");
            text.AppendLine("All-eight-pin work "+N(TerminalWork)+" J; actual internal heat "+N(Heat)+" W; field increment "+N(PinEnergyIncrement)+" J; numerical BE defect "+N(PinMethodDefect)+" J");
            text.AppendLine("Thermal increment "+N(ThermalIncrement)+" J; signed ambient export "+N(AmbientWork)+" J; electrical/thermal/combined closures "+N(ElectricalClosure)+" / "+N(ThermalClosure)+" / "+N(CombinedClosure)+" J");
            text.AppendLine("Pin reconstruction maximum "+N(MaximumPinResidual)+" A; pin sum "+N(SumReconstructedPinCurrent)+" A; mixed-unit observation residual "+N(MaximumObservationResidual));
            text.AppendLine("Conduction weight is not a bus-voltage command. Disabled driver leakage, both crossover rail paths, all internal pin fields and actual external loading remain explicit. Receiver bit here is interval-used memory; endpoint decisions apply to the next interval. No collision protection, waveform compliance or transistor-level qualification inferred.");
            return text.ToString();
        }
    }
}
